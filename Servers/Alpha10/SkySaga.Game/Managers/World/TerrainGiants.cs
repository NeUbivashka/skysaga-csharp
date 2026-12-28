using System.Linq;

namespace SkySaga.Game.Managers.World;

public static partial class TerrainGenerator
{
    private const string VineTree = "Vine";
    private const string IvyEntity = "SparseTreeIvy";
    private const int MaxGiants = 260;
    private const int GiantSpacing = 11;
    private const int SmallGiantSpacing = 7;
    private const int GiantChance = 55;
    private const int GiantRoom = 12;
    private const int FlareHeight = 4;
    private const int ShortestVine = 5;
    private const int LongestVine = 24;
    private const int IvyChance = 60;
    private const int MaxCliffIvy = 80;
    private const int FirstIvyPart = 19;
    private const int IvyMeshes = 3;
    private const int IvySides = 6;

    private static readonly Dictionary<string, string> BiomeIvy = new()
    {
        ["Desert"] = "Ivy_Desert",
        ["Forest"] = "Ivy",
        ["Jungle"] = "Ivy_Jungle",
        ["Mountain"] = "Ivy_Arctic",
    };

    private static readonly Vector3Int[] Sides = [new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1)];

    private sealed record Giant(int X, int Z, int Ground, float Radius);

    private sealed partial class Map
    {
        private readonly List<Giant> _giants = [];
        private readonly Dictionary<Vector3Int, bool> _giantBlocks = [];
        private readonly List<WorldMapEntityData> _growth = [];

        private bool AtGiant(int x, int z, int margin) => _giants.Any(giant => Near(x, z, giant.X, giant.Z, (int)MathF.Ceiling(giant.Radius) + margin));

        public void PlaceGiants(Vector3Int arrival)
        {
            if (_biome != "Jungle")
                return;

            var random = new Random(_seed ^ 0x4749414E);

            for (var attempt = 0; attempt < _height.Length / 4 && _giants.Count < MaxGiants; attempt++)
            {
                var (x, z) = (random.Next(GiantRoom, _sizeX - GiantRoom), random.Next(GiantRoom, _sizeZ - GiantRoom));
                var isGiant = random.Next(100) < GiantChance;
                var spacing = isGiant ? GiantSpacing : SmallGiantSpacing;
                var ground = HeightAt(x, z);

                if (ground - 1 <= _beachLevel + BeachRise || Near(x, z, arrival.X, arrival.Z, ArrivalClearance + 4) || Unevenness(x, z, 2) > 2
                    || OnSite(x, z, SiteMargin) || AtCave(x, z, 5) || AtGiant(x, z, spacing))
                    continue;

                var giant = new Giant(x, z, ground, isGiant ? 1.9f + random.NextSingle() * 1.5f : 0.8f + random.NextSingle() * 0.7f);
                var height = Math.Min(isGiant ? random.Next(18, 29) : random.Next(9, 15), _sizeY - ground - 4);

                _giants.Add(giant);
                GrowTrunk(giant, height);
                GrowCanopies(giant, height, isGiant, arrival, random);
            }
        }

        private void GrowTrunk(Giant giant, int height)
        {
            var reach = (int)MathF.Ceiling(giant.Radius * 1.8f) + 1;

            for (var dz = -reach; dz <= reach; dz++)
                for (var dx = -reach; dx <= reach; dx++)
                {
                    var (x, z) = (giant.X + dx, giant.Z + dz);
                    var distance = MathF.Sqrt(dx * dx + dz * dz) - ((uint)HashCell(x, z) % 100) * 0.006f;

                    for (var y = Math.Min(HeightAt(x, z), giant.Ground); y < giant.Ground + height; y++)
                    {
                        var flare = Math.Max(0f, 1f - Math.Max(y - giant.Ground, 0) / (float)FlareHeight) * giant.Radius * 0.7f;

                        if (distance <= giant.Radius + flare)
                            _giantBlocks[new Vector3Int(x, y, z)] = true;
                    }
                }
        }

        private void GrowCanopies(Giant giant, int height, bool isGiant, Vector3Int arrival, Random random)
        {
            var top = giant.Ground + height;
            Canopy(giant.X, top - 2, giant.Z, isGiant ? random.Next(6, 9) : random.Next(4, 6), isGiant ? 4 : 3, arrival);

            var count = isGiant ? random.Next(3, 6) : random.Next(0, 3);
            var turn = random.NextSingle() * MathF.Tau;

            for (var i = 0; i < count; i++)
            {
                var angle = turn + MathF.Tau * i / count + random.NextSingle() * 0.6f;
                var length = giant.Radius + (isGiant ? random.Next(3, 7) : random.Next(2, 4));
                var level = giant.Ground + (int)(height * (0.5f + 0.35f * random.NextSingle()));
                var (endX, endZ) = (giant.X, giant.Z);

                for (var step = 0f; step <= length; step += 0.5f)
                {
                    (endX, endZ) = (giant.X + (int)MathF.Round(MathF.Cos(angle) * step), giant.Z + (int)MathF.Round(MathF.Sin(angle) * step));
                    var y = level + (int)(step / 3f);

                    if (y > HeightAt(endX, endZ) + 3)
                        _giantBlocks[new Vector3Int(endX, y, endZ)] = true;
                }

                var radius = isGiant ? random.Next(3, 6) : random.Next(2, 4);
                var canopy = level + (int)(length / 3f);
                Canopy(endX, canopy, endZ, radius, 2, arrival);

                if (random.Next(100) < (isGiant ? 45 : 15))
                    HangVine(endX + random.Next(1, radius) * (random.Next(2) * 2 - 1), canopy - 1, endZ + random.Next(-1, 2), random);
            }

            if (random.Next(100) < IvyChance)
                TrunkIvy(giant, height, random);
        }

        private void Canopy(int centreX, int level, int centreZ, int radius, int thickness, Vector3Int arrival)
        {
            for (var layer = 0; layer < thickness; layer++)
            {
                var reach = radius - (layer == 0 ? 0.6f : (layer - 1) * 1.7f);

                for (var dz = -radius; dz <= radius; dz++)
                    for (var dx = -radius; dx <= radius; dx++)
                    {
                        var (x, z) = (centreX + dx, centreZ + dz);
                        var ragged = ((uint)HashCell(x + layer * 31, z) % 100) * 0.022f;

                        if (MathF.Sqrt(dx * dx + dz * dz) + ragged > reach || x < 1 || z < 1 || x >= _sizeX - 1 || z >= _sizeZ - 1
                            || level + layer >= _sizeY || level + layer < HeightAt(x, z) + 4 || OnSite(x, z, 1) || Near(x, z, arrival.X, arrival.Z, ArrivalClearance))
                            continue;

                        _giantBlocks.TryAdd(new Vector3Int(x, level + layer, z), false);
                    }
            }
        }

        private void HangVine(int x, int top, int z, Random random)
        {
            while (_giantBlocks.ContainsKey(new Vector3Int(x, top, z)))
                top--;

            if (!_giantBlocks.ContainsKey(new Vector3Int(x, top + 1, z)))
                return;

            var length = Math.Min(top - HeightAt(x, z) - random.Next(0, 4), LongestVine);

            for (var step = 0; step < length; step++)
                if (_giantBlocks.ContainsKey(new Vector3Int(x, top - step, z)))
                    length = step - 1;

            if (length >= ShortestVine)
                _growth.Add(new WorldMapEntityData { Name = "Tree", TreeType = VineTree, X = x, Y = top, Z = z, Seed = random.Next(1, 100000), Length = length, Materials = [PaletteMaterial("Plant", 1)] });
        }

        private void TrunkIvy(Giant giant, int height, Random random)
        {
            var side = random.Next(Sides.Length);
            var start = new Vector3Int(giant.X, giant.Ground + random.Next(FlareHeight, Math.Max(FlareHeight + 1, height * 2 / 3)), giant.Z);

            while (IsBark(start + Sides[side]))
                start += Sides[side];

            AddIvy(start, side, 10 + random.Next(20), IsBark, block => _giantBlocks.ContainsKey(block), random);
        }

        private bool IsBark(Vector3Int block) => _giantBlocks.TryGetValue(block, out var isBark) && isBark;

        private void AddIvy(Vector3Int start, int side, int size, Func<Vector3Int, bool> holds, Func<Vector3Int, bool> covers, Random random)
        {
            Vector3Int[] steps = Sides[side].X != 0 ? [new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1)] : [new(0, 1, 0), new(0, -1, 0), new(1, 0, 0), new(-1, 0, 0)];
            var parts = new HashSet<Vector3Int>();
            var edge = new List<Vector3Int> { start };

            while (edge.Count > 0 && parts.Count < size)
            {
                var index = random.Next(edge.Count);
                var block = edge[index];
                edge.RemoveAt(index);

                if (!holds(block) || covers(block + Sides[side]) || !parts.Add(block))
                    continue;

                edge.AddRange(steps.Select(step => block + step).Where(next => !parts.Contains(next)));
            }

            if (parts.Count < 3)
                return;

            _growth.Add(Ivy([start, .. parts.Where(part => part != start)], side, random));
        }

        private WorldMapEntityData Ivy(List<Vector3Int> blocks, int side, Random random) => new()
        {
            Name = IvyEntity,
            TreeType = BiomeIvy[_biome],
            X = blocks[0].X,
            Y = blocks[0].Y,
            Z = blocks[0].Z,
            Materials = [PaletteMaterial("Plant", 0)],
            SparseParts = [.. blocks.Select(block => new WorldMapSparsePartData
            {
                X = block.X, Y = block.Y, Z = block.Z, Part = (byte)(FirstIvyPart + random.Next(IvyMeshes) * IvySides + side)
            })]
        };

        public void BuildGiants(IMapChunkManager chunks)
        {
            var (bark, leaves) = (Block("Biome_1"), Block("Biome_2"));

            foreach (var (block, isBark) in _giantBlocks)
                chunks.GetOrCreateChunk(new Vector3Int(block.X / ChunkSize, block.Y / ChunkSize, block.Z / ChunkSize))
                    .SetVoxel(block.X % ChunkSize, block.Y % ChunkSize, block.Z % ChunkSize, isBark ? bark : leaves);
        }

        private IEnumerable<WorldMapEntityData> CliffIvy(IMapChunkManager chunks, List<WorldMapEntityData> placed)
        {
            if (!BiomeIvy.ContainsKey(_biome))
                return [];

            var random = new Random(_seed ^ 0x495659);
            var rocks = new[] { "Rock_1", "Rock_2", "Rock_3", "Stone_1", "Stone_2", "Stone_3" }.Select(Block).ToHashSet();
            var veins = placed.Where(entity => entity.Name is OreEntity or KeystoneEntity).Select(entity => (entity.X, entity.Y, entity.Z)).ToList();
            var first = _growth.Count;

            bool Holds(Vector3Int block)
                => block.Y > _seaLevel && block.Y < HeightAt(block.X, block.Z) && !IsCarved(block.X, block.Y, block.Z)
                    && rocks.Contains(chunks.GetVoxel(block)) && !veins.Any(vein => Math.Abs(vein.Y - block.Y) < 5 && Near(vein.X, vein.Z, block.X, block.Z, 4));

            bool Covers(Vector3Int block) => block.Y < HeightAt(block.X, block.Z);

            for (var attempt = 0; attempt < _height.Length / 4 && _growth.Count - first < MaxCliffIvy; attempt++)
            {
                var (x, z) = (random.Next(2, _sizeX - 2), random.Next(2, _sizeZ - 2));
                var side = random.Next(Sides.Length);
                var (height, below) = (HeightAt(x, z), HeightAt(x + Sides[side].X, z + Sides[side].Z));

                if (height - below < 3 || height <= _seaLevel || OnSite(x, z, 2))
                    continue;

                AddIvy(new Vector3Int(x, random.Next(Math.Max(below, _seaLevel + 1), height), z), side, 6 + random.Next(16), Holds, Covers, random);
            }

            return _growth.Skip(first);
        }
    }
}
