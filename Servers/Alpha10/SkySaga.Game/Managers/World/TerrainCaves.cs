using System.Linq;

namespace SkySaga.Game.Managers.World;

public static partial class TerrainGenerator
{
    private const int KeystonesPerRoom = 3;
    private const string CaveLight = "Cave_Crystal_Clump_A_Lit";
    private const int MaxCaves = 4;
    private const int CaveAttempts = 6000;
    private const int CaveSpacing = 60;
    private const int EntranceUnevenness = 3;
    private const int CaveClearance = 30;
    private const int CaveMargin = 10;
    private const int CaveCover = 4;
    private const int CaveTop = 3;
    private const int CaveFloor = 7;
    private const int TunnelRadius = 2;
    private const int TunnelHeight = 5;
    private const int MaxTunnel = 46;
    private const int CaveRoomRadius = 8;
    private const int CaveRoomHeight = 7;
    private const int RoomApproach = CaveRoomRadius + 1;
    private const float TunnelSlope = 0.4f;

    private sealed record CaveRoom(int X, int Z, int Floor);

    private sealed record Cave(int X, int Z, List<Vector3> Path, List<CaveRoom> Rooms);

    private sealed partial class Map
    {
        private readonly List<Cave> _caves = [];
        private readonly Dictionary<int, (int Floor, int Top)> _carved = [];
        private readonly HashSet<int> _opened = [];

        private bool AtCave(int x, int z, int margin)
            => _caves.Any(cave => Near(x, z, cave.X, cave.Z, CaveMargin + margin)) || _opened.Contains(z * _sizeX + x);

        private bool IsCarved(int x, int y, int z) => _carved.TryGetValue(z * _sizeX + x, out var span) && y >= span.Floor && y < span.Top;

        public void PlaceCaves(Vector3Int arrival)
        {
            var random = new Random(_seed ^ 0x43415645);
            var spacing = JsonProperty("RoomDistance");
            var rooms = Tables.Value.GetProperty("CaveRooms").GetProperty(MapSettings.DifficultyOf(_spec)).GetInt32();

            for (var attempt = 0; attempt < CaveAttempts && _caves.Count < MaxCaves; attempt++)
            {
                var (x, z) = (random.Next(CaveMargin, _sizeX - CaveMargin), random.Next(CaveMargin, _sizeZ - CaveMargin));
                var height = HeightAt(x, z);

                if (height <= _beachLevel + BeachRise + 1 || height < CaveFloor + 8 || Near(x, z, arrival.X, arrival.Z, CaveClearance) || OnSite(x, z, CaveMargin) || Unevenness(x, z, 3) > EntranceUnevenness
                    || _caves.Any(cave => Near(x, z, cave.X, cave.Z, CaveSpacing)))
                    continue;

                if (Dig(x, z, random.NextSingle() * MathF.Tau, rooms, spacing) is { } found)
                {
                    _caves.Add(found);
                    Carve(found, random);
                }
            }

            foreach (var cave in _caves)
                Console.WriteLine($"[Terrain] cave entrance {cave.X} {HeightAt(cave.X, cave.Z)} {cave.Z}, rooms {string.Join(", ", cave.Rooms.Select(room => $"{room.X} {room.Floor} {room.Z}"))}");
        }

        private int JsonProperty(string name) => Tables.Value.GetProperty(name).GetInt32();

        private Cave? Dig(int startX, int startZ, float angle, int rooms, int spacing)
        {
            var path = new List<Vector3>();
            var found = new List<CaveRoom>();
            var (x, z, floor) = ((float)startX, (float)startZ, (float)HeightAt(startX, startZ));
            var (stepX, stepZ) = (MathF.Cos(angle), MathF.Sin(angle));
            var travelled = 0;

            while (found.Count < rooms)
            {
                path.Add(new Vector3(x, floor, z));

                var (cellX, cellZ, cellFloor) = ((int)MathF.Round(x), (int)MathF.Round(z), (int)MathF.Round(floor));

                if (cellX < CaveRoomRadius + 3 || cellZ < CaveRoomRadius + 3 || cellX >= _sizeX - CaveRoomRadius - 3 || cellZ >= _sizeZ - CaveRoomRadius - 3
                    || path.Count > 8 && OnSite(cellX, cellZ, TunnelRadius + 2) || HeightAt(cellX, cellZ) < cellFloor
                    || !Clear(cellX, cellZ, TunnelRadius + 3))
                    return null;

                var enough = found.Count == 0 ? path.Count > 8 : travelled >= CaveRoomRadius * 2 + spacing;

                var (roomX, roomZ) = ((int)MathF.Round(x + stepX * RoomApproach), (int)MathF.Round(z + stepZ * RoomApproach));

                if (enough && Covered(roomX, roomZ, cellFloor))
                {
                    for (var step = 1; step <= RoomApproach; step++)
                        path.Add(new Vector3(x + stepX * step, cellFloor, z + stepZ * step));

                    (x, z, floor) = (x + stepX * RoomApproach, z + stepZ * RoomApproach, cellFloor);
                    found.Add(new CaveRoom(roomX, roomZ, cellFloor));
                    travelled = 0;
                }
                else if (travelled > MaxTunnel)
                    return found.Count > 0 ? new Cave(startX, startZ, path, found) : null;

                x += stepX;
                z += stepZ;
                floor = found.Count > 0 && travelled < RoomApproach ? floor : MathF.Max(CaveFloor, floor - TunnelSlope);
                travelled++;
            }

            return new Cave(startX, startZ, path, found);
        }

        private bool Clear(int x, int z, int radius)
            => !_caves.Any(cave => cave.Rooms.Any(room => Near(x, z, room.X, room.Z, CaveRoomRadius + radius + 3)) || cave.Path.Any(point => Near(x, z, (int)point.X, (int)point.Z, radius + TunnelRadius)));

        private bool Covered(int x, int z, int floor)
        {
            if (x < CaveRoomRadius + 3 || z < CaveRoomRadius + 3 || x >= _sizeX - CaveRoomRadius - 3 || z >= _sizeZ - CaveRoomRadius - 3
                || OnSite(x, z, CaveRoomRadius + 2) || !Clear(x, z, CaveRoomRadius))
                return false;

            for (var dz = -CaveRoomRadius - 2; dz <= CaveRoomRadius + 2; dz += 2)
                for (var dx = -CaveRoomRadius - 2; dx <= CaveRoomRadius + 2; dx += 2)
                    if (HeightAt(x + dx, z + dz) < floor + CaveRoomHeight + CaveCover)
                        return false;

            return true;
        }

        private void Carve(Cave cave, Random random)
        {
            void Open(int x, int z, int floor, int top)
            {
                var (index, height) = (z * _sizeX + x, HeightAt(x, z));

                if (height <= floor)
                    return;

                if (height - top < CaveTop)
                {
                    top = height;
                    _opened.Add(index);
                }

                _carved[index] = _carved.TryGetValue(index, out var span) ? (Math.Min(span.Floor, floor), Math.Max(span.Top, top)) : (floor, top);
            }

            var tunnel = new Dictionary<(int X, int Z), (float Distance, int Floor)>();

            foreach (var point in cave.Path)
                for (var dz = -TunnelRadius; dz <= TunnelRadius; dz++)
                    for (var dx = -TunnelRadius; dx <= TunnelRadius; dx++)
                    {
                        var cell = ((int)MathF.Round(point.X) + dx, (int)MathF.Round(point.Z) + dz);
                        var distance = Vector2.Distance(new Vector2(cell.Item1, cell.Item2), new Vector2(point.X, point.Z));

                        if (distance <= TunnelRadius + 0.3f && (!tunnel.TryGetValue(cell, out var nearest) || distance < nearest.Distance))
                            tunnel[cell] = (distance, (int)MathF.Round(point.Y));
                    }

            foreach (var ((x, z), (distance, floor)) in tunnel)
                Open(x, z, floor, floor + TunnelHeight - (distance > TunnelRadius - 0.5f ? 1 : 0));

            foreach (var room in cave.Rooms)
            {
                var (wave, phase) = (random.Next(2, 5), random.NextSingle() * MathF.Tau);

                for (var dz = -CaveRoomRadius; dz <= CaveRoomRadius; dz++)
                    for (var dx = -CaveRoomRadius; dx <= CaveRoomRadius; dx++)
                    {
                        var edge = CaveRoomRadius - 1f + MathF.Sin(MathF.Atan2(dz, dx) * wave + phase);
                        var part = MathF.Sqrt(dx * dx + dz * dz) / edge;

                        if (part < 1f)
                            Open(room.X + dx, room.Z + dz, room.Floor, room.Floor + Math.Max(3, (int)MathF.Round(CaveRoomHeight * MathF.Sqrt(1f - part * part))));
                    }
            }
        }

        private void CutCaves(byte?[] column, int x, int z)
        {
            if (_carved.TryGetValue(z * _sizeX + x, out var span))
                for (var y = span.Floor; y < span.Top; y++)
                    column[y] = WorldChunk.Air;
        }

        private string[] CaveCreatures(Random random)
        {
            if (CreaturesOf(_spec, CaveCreatureSlot) is { } chosen)
                return chosen;

            var difficulty = MapSettings.DifficultyOf(_spec);
            var sets = Table("CaveCreatures", _biome).EnumerateArray()
                .Where(set => set.GetProperty("Difficulties").GetArrayLength() == 0 || set.GetProperty("Difficulties").EnumerateArray().Any(value => value.GetString() == difficulty)).ToArray();

            return sets.Length == 0 ? [] : [.. sets[random.Next(sets.Length)].GetProperty("Creatures").EnumerateArray().Select(name => name.GetString()!)];
        }

        private IEnumerable<WorldMapEntityData> CaveEntities()
        {
            var random = new Random(_seed ^ 0x524F4F4D);

            foreach (var cave in _caves)
            {
                var creatures = CaveCreatures(random);

                foreach (var room in cave.Rooms)
                {
                    var taken = new List<(int X, int Z)>();

                    WorldMapEntityData? Put(string name, int nearest, int farthest)
                    {
                        for (var attempt = 0; attempt < 60; attempt++)
                        {
                            var (dx, dz) = (random.Next(-farthest, farthest + 1), random.Next(-farthest, farthest + 1));
                            var (x, z) = (room.X + dx, room.Z + dz);

                            if (dx * dx + dz * dz < nearest * nearest || dx * dx + dz * dz > farthest * farthest || taken.Any(spot => Near(x, z, spot.X, spot.Z, 2))
                                || !_carved.TryGetValue(z * _sizeX + x, out var span) || span.Floor != room.Floor || span.Top < room.Floor + 3
                                || cave.Path.Any(point => Near(x, z, (int)MathF.Round(point.X), (int)MathF.Round(point.Z), 2)))
                                continue;

                            taken.Add((x, z));
                            return new WorldMapEntityData { Name = name, X = x, Y = room.Floor, Z = z, Yaw = MathF.Atan2(-dx, -dz) * 180f / MathF.PI };
                        }

                        return null;
                    }

                    var last = room == cave.Rooms[^1];
                    var kinds = Enumerable.Repeat((CaveLight, 4, 6), 3)
                        .Append(("Cave_Crystal_Clump_A", 4, 6))
                        .Concat(Enumerable.Range(0, 3).Select(_ => (random.Next(2) == 0 ? "Mushroom_Cave_A" : "Mushroom_Cave_B", 3, 6)))
                        .Concat(creatures.Length == 0 ? [] : Enumerable.Range(0, PackSize).Select(member => (creatures[member % creatures.Length], 0, 4)));

                    if (last)
                        kinds = kinds.Prepend(($"Chest_Major_{ChestKinds[random.Next(ChestKinds.Length)]}", 3, 5));

                    foreach (var (name, nearest, farthest) in kinds)
                        if (Put(name, nearest, farthest) is { } entity)
                            yield return entity;

                    foreach (var vein in WallVeins(room, random))
                        yield return vein;

                    foreach (var vein in KeystoneVeins(room, random))
                        yield return vein;
                }
            }
        }

        private IEnumerable<WorldMapEntityData> WallVeins(CaveRoom room, Random random)
        {
            var frequencies = MetalFrequencies();

            for (var vein = 0; vein < 2; vein++)
                if (WallBlock(room, room.Floor + 1 + vein, random) is { } block)
                    yield return new WorldMapEntityData { Name = OreEntity, X = block.X, Y = block.Y, Z = block.Z, Materials = [Metals[MetalTier(frequencies, random)]] };
        }

        private IEnumerable<WorldMapEntityData> KeystoneVeins(CaveRoom room, Random random)
        {
            var material = MapSettings.BiomeOf(_spec);
            var used = new HashSet<Vector3Int>();

            for (var vein = 0; vein < KeystonesPerRoom; vein++)
                if (WallBlock(room, room.Floor + 1 + vein % 2, random) is { } block && used.Add(block))
                    yield return new WorldMapEntityData { Name = KeystoneEntity, X = block.X, Y = block.Y, Z = block.Z, Materials = [material] };
        }

        private Vector3Int? WallBlock(CaveRoom room, int y, Random random)
        {
            var angle = random.NextSingle() * MathF.Tau;

            for (var step = 3f; step < CaveRoomRadius + 4; step += 0.5f)
            {
                var (x, z) = (room.X + (int)MathF.Round(MathF.Cos(angle) * step), room.Z + (int)MathF.Round(MathF.Sin(angle) * step));

                if (IsCarved(x, y, z))
                    continue;

                return HeightAt(x, z) - 3 > y ? new Vector3Int(x, y, z) : null;
            }

            return null;
        }
    }
}
