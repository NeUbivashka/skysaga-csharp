using System.Linq;

namespace SkySaga.Game.Managers.World;

public static partial class TerrainGenerator
{
    private const string LandmarkLight = "Light_Brazier_A";
    private const string QuestSpawnParams = "Quest_SpawnParams";
    private const string FactoryFeature = "Firework_Factory_Feature";
    private const string FactoryLandmark = "Firework_Factory_Landmark";
    private const string FactoryDevice = "Fireworks_Device";
    private const int FactoryOdds = 3;
    private const int SiteRadius = 12;
    private const int SiteBlend = 7;
    private const int PropCopies = 4;
    private const int SiteMargin = 6;
    private const int SiteDistance = 62;
    private const int SiteSpacing = 40;
    private const int SiteAttempts = 4000;
    private const int LandmarkHeight = 14;
    private const int NestedRadius = 4;
    private const int ArrivalRadius = 8;
    private const int EntranceDepth = 12;
    private const int EntranceLevel = 12;
    private const int StairStart = -4;
    private const int RoomRadius = 6;
    private const int RoomHeight = 6;
    private const int RoomStep = 16;

    private static readonly (int U, int V)[] NestedSpots = [(0, 0), (6, 0), (-6, 0), (0, 6), (0, -6)];
    private static readonly (int U, int V)[] ChestSpots = [(0, 4), (4, 0), (-4, 0), (0, -4), (3, 3), (-3, -3)];
    private static readonly (int U, int V)[] NpcSpots = [(2, -2), (-2, 2), (-2, -2)];
    private static readonly (int U, int V) DeviceSpot = (-3, 0);
    private static readonly (int U, int V)[] BossSpots = [(0, 1), (1, -1)];
    private static readonly (int U, int V)[] CreatureSpots = [(3, -3), (-3, 3), (1, 3), (-1, -3), (3, 1), (-3, -1), (1, -2), (-1, 2), (2, -4), (-2, 4), (-4, 2), (4, -2)];
    private static readonly (int U, int V)[] EntranceSpots = [(-3, 4), (2, -4), (3, 4), (-2, -4)];
    private static readonly (int U, int V)[] PropSpots = [(5, 2), (5, -2), (-5, 2), (-5, -2), (2, 5), (-2, 5), (2, -5), (-2, -5)];

    private sealed record Site(AdventureLandmark Landmark, int X, int Z, int Floor, int TurnU, int TurnV)
    {
        public (int X, int Z) At(int u, int v) => (X + u * TurnU - v * TurnV, Z + u * TurnV + v * TurnU);
    }

    private sealed partial class Map
    {
        private readonly List<Site> _sites = [];

        private bool OnSite(int x, int z, int margin)
            => _sites.Any(site => site.Landmark.Kind is not ("Arrival" or "Nested") && Math.Abs(x - site.X) <= SiteRadius + margin && Math.Abs(z - site.Z) <= SiteRadius + margin);

        public void PlaceLandmarks(AdventurePlan? plan, Vector3Int arrival)
        {
            if (plan is null)
                return;

            var from = (arrival.X, arrival.Z);

            foreach (var landmark in plan.Landmarks)
            {
                if (landmark.Kind == "Arrival")
                {
                    _sites.Add(new Site(landmark, arrival.X, arrival.Z, arrival.Y, 1, 0));
                    continue;
                }

                if (landmark.Kind == "Nested")
                {
                    var owner = _sites.First(site => site.Landmark.Name == landmark.Parent);
                    var (u, v) = NestedSpots[_sites.Count(site => site.Landmark.Kind == "Nested" && site.Landmark.Parent == landmark.Parent) % NestedSpots.Length];
                    _sites.Add(new Site(landmark, owner.X + u, owner.Z + v, owner.Floor, 1, 0));
                    continue;
                }

                if (landmark.Kind == "Room")
                {
                    var entrance = _sites.First(site => site.Landmark.Name == landmark.Parent);
                    var depth = Depth(entrance.Floor);
                    var rooms = _sites.Count(site => site.Landmark.Kind == "Room" && site.Landmark.Parent == landmark.Parent);
                    var (roomX, roomZ) = entrance.At(depth + RoomRadius - 2 + rooms * RoomStep, 0);
                    _sites.Add(new Site(landmark, roomX, roomZ, entrance.Floor - depth, entrance.TurnU, entrance.TurnV));
                    continue;
                }

                var isEntrance = landmark.Kind == "Entrance";
                var count = isEntrance ? plan.Landmarks.Count(other => other.Kind == "Room" && other.Parent == landmark.Name) : 0;
                var (x, z, turnU, turnV) = FindSite(from, arrival, isEntrance ? EntranceDepth + count * RoomStep : 0);
                var level = Math.Max(HeightAt(x, z), Math.Max(_seaLevel + 2, isEntrance ? EntranceLevel : 2));

                Flatten(x, z, level);
                _sites.Add(new Site(landmark, x, z, level, turnU, turnV));
                from = (x, z);
            }
        }

        public void PlaceQuestVendors(Vector3Int arrival)
        {
            foreach (var vendor in QuestVendorTable.Vendors)
            {
                if (vendor.Camps.Find(camp => _sites.TrueForAll(site => site.Landmark.Name != camp.Landmark)) is not { } camp)
                    continue;

                var (x, z, _, _) = FindSite((arrival.X, arrival.Z), arrival, 0);
                var level = Math.Max(HeightAt(x, z), Math.Max(_seaLevel + 2, 2));

                Flatten(x, z, level);
                _sites.Add(new Site(new AdventureLandmark(camp.Landmark, "Surface", null, camp.Style, [], [vendor.Entity], [], [], [], 0) { Devices = vendor.Devices }, x, z, level, 1, 0));
            }
        }

        public void PlaceFireworksFactory(Vector3Int arrival, int worldSeed)
        {
            if (new Random(worldSeed).Next(FactoryOdds) != 0 || _sites.Exists(site => site.Landmark.Name == FactoryLandmark))
                return;

            var (x, z, _, _) = FindSite((arrival.X, arrival.Z), arrival, 0);
            var level = Math.Max(HeightAt(x, z), Math.Max(_seaLevel + 2, 2));

            Flatten(x, z, level);
            _sites.Add(new Site(new AdventureLandmark(FactoryFeature, "Surface", null, "Factory", [], [], [], [], [], 0), x, z, level, 1, 0));
            _sites.Add(new Site(new AdventureLandmark(FactoryLandmark, "Nested", FactoryFeature, "", [], [], [], [], [LandmarkLight], 0) { Devices = [FactoryDevice] }, x, z, level, 1, 0));
        }

        private static int Depth(int level) => Math.Clamp(level - 3, 8, EntranceDepth);

        private (int X, int Z, int TurnU, int TurnV) FindSite((int X, int Z) from, Vector3Int arrival, int tunnel)
        {
            var best = (Score: float.MaxValue, X: _sizeX / 2, Z: _sizeZ / 2, TurnU: 1, TurnV: 0);
            (int U, int V)[] turns = tunnel == 0 ? [(1, 0)] : [(1, 0), (0, 1), (-1, 0), (0, -1)];

            for (var attempt = 0; attempt < SiteAttempts; attempt++)
            {
                var margin = SiteRadius + 4;
                var (x, z) = (_random.Next(margin, _sizeX - margin), _random.Next(margin, _sizeZ - margin));
                var crowd = _sites.Where(site => site.Landmark.Kind is not ("Nested" or "Arrival")).Select(site => (site.X, site.Z)).Append((arrival.X, arrival.Z))
                    .Sum(other => Math.Max(0f, SiteSpacing - MathF.Sqrt((x - other.Item1) * (x - other.Item1) + (z - other.Item2) * (z - other.Item2))));
                var distance = MathF.Sqrt((x - from.X) * (x - from.X) + (z - from.Z) * (z - from.Z));
                var score = crowd * 50f + Math.Abs(distance - SiteDistance);

                if (score >= best.Score)
                    continue;

                var (low, high) = (int.MaxValue, 0);

                for (var dz = -SiteRadius; dz <= SiteRadius; dz += 4)
                    for (var dx = -SiteRadius; dx <= SiteRadius; dx += 4)
                    {
                        var height = HeightAt(x + dx, z + dz);
                        (low, high) = (Math.Min(low, height), Math.Max(high, height));
                    }

                score += (high - low) * 6f + (low <= _seaLevel + 1 ? 400f : 0f) + (high > _sizeY - LandmarkHeight - 4 ? 400f : 0f);

                foreach (var (turnU, turnV) in turns)
                {
                    var exposed = 0f;

                    for (var step = 0; step < tunnel; step += 4)
                        for (var side = -RoomRadius; side <= RoomRadius; side += RoomRadius)
                        {
                            var (tunnelX, tunnelZ) = (x + step * turnU - side * turnV, z + step * turnV + side * turnU);

                            if (tunnelX < 8 || tunnelZ < 8 || tunnelX >= _sizeX - 8 || tunnelZ >= _sizeZ - 8)
                                exposed += 1000f;
                            else if (HeightAt(tunnelX, tunnelZ) < HeightAt(x, z) - 3)
                                exposed += 20f;
                        }

                    if (score + exposed < best.Score)
                        best = (score + exposed, x, z, turnU, turnV);
                }
            }

            return (best.X, best.Z, best.TurnU, best.TurnV);
        }

        private void Flatten(int centreX, int centreZ, int level)
        {
            for (var dz = -SiteRadius - SiteBlend; dz <= SiteRadius + SiteBlend; dz++)
                for (var dx = -SiteRadius - SiteBlend; dx <= SiteRadius + SiteBlend; dx++)
                {
                    var (x, z) = (centreX + dx, centreZ + dz);

                    if (x < 0 || z < 0 || x >= _sizeX || z >= _sizeZ)
                        continue;

                    var outside = Math.Max(Math.Abs(dx), Math.Abs(dz)) - SiteRadius;
                    var index = z * _sizeX + x;

                    if (outside <= 0)
                        _height[index] = level;
                    else if (_height[index] > 0)
                        _height[index] = (int)MathF.Round(level + (_height[index] - level) * (outside / (float)(SiteBlend + 1)));
                }
        }

        public void BuildLandmarks(IMapChunkManager chunks)
        {
            if (_sites.Count == 0)
                return;

            var (stone, trim, wood, roof, path) = (Block("Stone_1"), Block("Stone_2"), Block("Wood_1"), Block("Wood_2"), Block("Path"));

            void Put(int x, int y, int z, byte block)
            {
                if (x >= 0 && y >= 0 && z >= 0 && x < _sizeX && y < _sizeY && z < _sizeZ)
                    chunks.GetOrCreateChunk(new Vector3Int(x / ChunkSize, y / ChunkSize, z / ChunkSize)).SetVoxel(x % ChunkSize, y % ChunkSize, z % ChunkSize, block);
            }

            void Fill(Site site, int fromU, int toU, int fromV, int toV, int fromY, int toY, byte block)
            {
                for (var u = fromU; u <= toU; u++)
                    for (var v = fromV; v <= toV; v++)
                    {
                        var (x, z) = site.At(u, v);

                        for (var y = fromY; y <= toY; y++)
                            Put(x, y, z, block);
                    }
            }

            foreach (var site in _sites)
            {
                var floor = site.Floor;

                switch (site.Landmark.Kind)
                {
                    case "Entrance":
                        Fill(site, -7, 7, -7, 7, floor - 1, floor - 1, stone);
                        Ring(site, 7, 2, trim, Fill);
                        break;

                    case "Surface" when site.Landmark.Style == "Fort":
                        Fill(site, -9, 9, -9, 9, floor - 1, floor - 1, path);
                        Ring(site, 9, 5, stone, Fill);

                        foreach (var (u, v) in new[] { (9, 9), (9, -9), (-9, 9), (-9, -9) })
                            Fill(site, u - 1, u + 1, v - 1, v + 1, floor, floor + 7, trim);

                        break;

                    case "Surface" when site.Landmark.Style == "Village":
                        Fill(site, -10, 10, -10, 10, floor - 1, floor - 1, path);

                        foreach (var (u, v) in new[] { (8, 8), (8, -8), (-8, 8), (-8, -8) })
                        {
                            Fill(site, u - 2, u + 2, v - 2, v + 2, floor, floor + 2, wood);
                            Fill(site, u - 1, u + 1, v - 1, v + 1, floor, floor + 2, WorldChunk.Air);
                            Fill(site, u - Math.Sign(u) * 2, u - Math.Sign(u) * 2, v, v, floor, floor + 1, WorldChunk.Air);

                            for (var layer = 0; layer < 3; layer++)
                                Fill(site, u - 3 + layer, u + 3 - layer, v - 3 + layer, v + 3 - layer, floor + 3 + layer, floor + 3 + layer, roof);
                        }

                        break;

                    case "Surface" when site.Landmark.Style == "Camp":
                        for (var post = -9; post <= 9; post += 3)
                            foreach (var (u, v) in new[] { (post, 9), (post, -9), (9, post), (-9, post) })
                                if (post != 0)
                                    Fill(site, u, u, v, v, floor, floor + 1, wood);

                        foreach (var (u, v) in new[] { (-6, 7), (6, -7) })
                            for (var layer = 0; layer < 3; layer++)
                                foreach (var side in new[] { -1, 1 })
                                    Fill(site, u - 2, u + 2, v + side * (2 - layer), v + side * (2 - layer), floor + layer, floor + layer, roof);

                        break;

                    case "Surface" when site.Landmark.Style == "Factory":
                        Fill(site, -8, 8, -8, 8, floor - 1, floor - 1, stone);
                        Ring(site, 7, 2, stone, Fill);

                        foreach (var (u, v) in new[] { (7, 7), (7, -7), (-7, 7), (-7, -7) })
                            Fill(site, u, u, v, v, floor + 2, floor + 5, trim);

                        for (var layer = 0; layer < 4; layer++)
                            Fill(site, -8 + layer * 2, 8 - layer * 2, -8, 8, floor + 6 + layer, floor + 6 + layer, roof);

                        Fill(site, -6, -5, -6, -5, floor, floor + 12, trim);
                        break;

                    case "Surface":
                        Fill(site, -9, 9, -9, 9, floor - 1, floor - 1, stone);
                        Ring(site, 8, 1, stone, Fill);

                        foreach (var (u, v) in new[] { (8, 8), (8, -8), (-8, 8), (-8, -8), (8, 4), (8, -4), (-8, 4), (-8, -4), (4, 8), (-4, 8), (4, -8), (-4, -8) })
                            Fill(site, u, u, v, v, floor, floor + _random.Next(2, 7), trim);

                        break;
                }
            }

            foreach (var entrance in _sites.Where(site => site.Landmark.Kind == "Entrance"))
            {
                var rooms = _sites.Where(site => site.Landmark.Kind == "Room" && site.Landmark.Parent == entrance.Landmark.Name).ToList();
                var depth = Depth(entrance.Floor);
                var floor = entrance.Floor - depth;

                if (rooms.Count == 0)
                    continue;

                for (var step = 0; step < depth; step++)
                {
                    var stand = entrance.Floor - 1 - step;
                    Fill(entrance, StairStart + step, StairStart + step, -2, 2, stand - 1, Math.Min(stand + 5, entrance.Floor - 1), stone);
                }

                foreach (var room in rooms)
                    Fill(room, -RoomRadius - 1, RoomRadius + 1, -RoomRadius - 1, RoomRadius + 1, floor - 1, floor + RoomHeight, stone);

                var end = StairStart + depth;
                Fill(entrance, end, end + (rooms.Count - 1) * RoomStep + 2, -2, 2, floor - 1, floor + 4, stone);

                foreach (var room in rooms)
                    Fill(room, -RoomRadius, RoomRadius, -RoomRadius, RoomRadius, floor, floor + RoomHeight - 1, WorldChunk.Air);

                Fill(entrance, end, end + (rooms.Count - 1) * RoomStep + 2, -1, 1, floor, floor + 3, WorldChunk.Air);

                for (var step = 0; step < depth; step++)
                {
                    var stand = entrance.Floor - 1 - step;
                    Fill(entrance, StairStart + step, StairStart + step, -1, 1, stand, stand + 4, WorldChunk.Air);
                }
            }
        }

        private static void Ring(Site site, int radius, int height, byte block, Action<Site, int, int, int, int, int, int, byte> fill)
        {
            for (var along = -radius; along <= radius; along++)
            {
                if (Math.Abs(along) <= 1)
                    continue;

                var top = site.Floor + height - 1 + (height > 2 && along % 2 == 0 ? 1 : 0);

                foreach (var (u, v) in new[] { (along, radius), (along, -radius), (radius, along), (-radius, along) })
                    fill(site, u, u, v, v, site.Floor, top, block);
            }
        }

        private IEnumerable<WorldMapEntityData> LandmarkEntities()
        {
            foreach (var site in _sites)
            {
                var landmark = site.Landmark;
                var radius = landmark.Kind switch { "Nested" => NestedRadius, "Arrival" => ArrivalRadius, "Room" => RoomRadius + 1, _ => SiteRadius };

                yield return new WorldMapEntityData
                {
                    Name = Landmarks.EntityName,
                    X = site.X,
                    Y = site.Floor,
                    Z = site.Z,
                    Landmark = landmark.Name,
                    LandmarkParent = landmark.Parent,
                    Bounds = [radius, landmark.Kind == "Room" ? RoomHeight : LandmarkHeight, radius]
                };

                WorldMapEntityData At(string name, (int U, int V) spot, string? quest = null)
                {
                    var (x, z) = site.At(spot.U, spot.V);
                    return new WorldMapEntityData { Name = name, X = x, Y = site.Floor, Z = z, LandmarkOf = landmark.Name, Quest = quest, SpawnParams = QuestSpawnParams };
                }

                for (var i = 0; i < landmark.Chests.Count; i++)
                    yield return At(landmark.Chests[i].Entity, ChestSpots[i % ChestSpots.Length], landmark.Chests[i].Quest);

                for (var i = 0; i < landmark.Npcs.Count; i++)
                    yield return At(landmark.Npcs[i], landmark.Kind == "Arrival" ? (4, 4 - i * 2) : NpcSpots[i % NpcSpots.Length]);

                for (var i = 0; i < landmark.Bosses.Count; i++)
                    yield return At(landmark.Bosses[i], BossSpots[i % BossSpots.Length]);

                for (var i = 0; i < landmark.Props.Count * PropCopies; i++)
                    yield return At(landmark.Props[i % landmark.Props.Count], PropSpots[i % PropSpots.Length]);

                foreach (var device in landmark.Devices)
                    yield return At(device, DeviceSpot);

                var spots = landmark.Kind == "Entrance" ? EntranceSpots : CreatureSpots;

                for (var i = 0; i < landmark.Guards; i++)
                    yield return At(landmark.Creatures[i % landmark.Creatures.Count], spots[i % spots.Length]);

                if (landmark.Kind == "Room")
                    foreach (var spot in new[] { (5, 5), (5, -5), (-5, 5), (-5, -5) })
                        yield return At(LandmarkLight, spot);
            }
        }
    }
}
