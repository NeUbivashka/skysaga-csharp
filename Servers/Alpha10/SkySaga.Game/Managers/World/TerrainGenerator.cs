using System.Linq;

namespace SkySaga.Game.Managers.World;

public static partial class TerrainGenerator
{
    public const string RootFeature = "Adventure_Terrain";
    public const string FlyingFeature = "FeatureGroup_Overground_Satsu_Village_Island";
    public const string OreEntity = "SparseTreeMetalOre";
    public const string KeystoneEntity = "SparseTreeKeystoneOre";

    private const string FlyingGenerator = "Jungle_Island_NoSea";
    private const int TerrainCreatureSlot = 6;
    private const int CaveCreatureSlot = 7;
    private const int ChunkSize = 32;
    private const float CoastSlope = 14f;
    private const float BeachWidth = 7f;
    private const int BeachRise = 2;
    private const int SkyBeachLevel = 5;
    private const float SeaBedSlope = 0.25f;
    private const float CoastNoise = 0.12f;
    private const float CoastRadius = 0.88f;
    private const int VoronoiCell = 14;
    private const float NoiseGain = 1.6f;
    private const int PadRadius = 5;
    private const int ArrivalClearance = 14;
    private const int CreatureClearance = 40;
    private const int CreatureSpacing = 34;
    private const int MaxPacks = 14;
    private const int PackSize = 3;
    private const int UltraRareChance = 10;
    private const int UltraRareSeed = 0x60B1;
    private const string UltraRareSpawnParams = "GenericFeatureSpawner_NoRespawn";
    private const int MaxTrees = 1500;
    private const int TreeRoom = 5;
    private const int MaxVeins = 60;
    private const int MaxExposedVeins = 40;
    private const int VeinAttempts = 40000;
    private const int VeinSpacing = 12;
    private const int VeinLength = 3;
    private const int MaxMajorChests = 6;
    private const int MaxMinorChests = 8;
    private const int ChestSpacing = 24;
    private const int ChestRoom = 4;
    private const int GuardDistance = 7;
    private const int GoldenChestChance = 25;

    private static readonly Lazy<JsonElement> Tables = new(()
        => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Data", "Terrain.json"))).RootElement);

    private static readonly Dictionary<string, string[]> BiomeTrees = new()
    {
        ["Desert"] = ["DesertCactus"],
        ["Forest"] = ["ForestTree"],
        ["Jungle"] = ["BambooTree", "BambooTree", "BambooTree", CoastTree],
        ["Mountain"] = ["MountainTree"],
    };

    private const string CoastTree = "PalmTree";
    private const int CoastTreeRise = 3;

    private static readonly string[] ChestKinds = ["Cotton", "Gunpowder", "Knots", "Metal", "Pelt", "Sand", "Stone", "Wax", "Wood"];

    private static readonly string[] Metals = ["Metal_1", "Metal_2", "Metal_3"];

    public static bool IsMetalSlot(string name) => Metals.Contains(name);

    public sealed record Result(Vector3Int SizeChunks, List<WorldMapEntityData> Entities, int Blocks);

    public static bool Applies(WorldInfo world, MapSpec spec)
        => world.Kind == SkySaga.Data.Entities.WorldKind.Adventure && spec.FeatureName is RootFeature or FlyingFeature
            && Tables.Value.GetProperty("Biomes").TryGetProperty(MapSettings.BiomeOf(spec), out _);

    public static Result Build(IMapChunkManager chunks, MapSpec spec, int worldSeed, IReadOnlyList<string> creatures)
    {
        var size = MapSpec.TryGetMapSize(spec.Searchable[MapSpec.MapSizeSlot], out var listed) ? listed : new Vector3Int(9, 4, 9);
        var map = new Map(spec, size, worldSeed);

        map.Shape();
        var arrival = map.LevelArrival();
        map.PlaceLandmarks(AdventureQuestTable.PlanOf(MapSettings.AdventureOf(spec)), arrival);
        map.PlaceQuestVendors(arrival);
        map.PlaceFireworksFactory(arrival, worldSeed);
        map.PlaceCaves(arrival);
        map.PlaceGiants(arrival);
        map.PlacePaths(arrival);
        var blocks = map.Fill(chunks);
        map.BuildLandmarks(chunks);
        map.BuildGiants(chunks);

        return new Result(size, [.. map.Entities(chunks, arrival, CreaturesOf(spec, TerrainCreatureSlot) ?? creatures)], blocks);
    }

    public static List<string>? PaletteMaterials(MapSpec spec, string? name, int seed)
    {
        if (name is null || !Tables.Value.GetProperty("SceneryMaterials").TryGetProperty(name, out var categories)
            || !Tables.Value.GetProperty("PaletteMaterials").TryGetProperty(spec.Palette.ToString(), out var palette))
            return null;

        var used = new Dictionary<string, int>();
        var materials = new List<string>();
        var slots = categories.EnumerateArray().Select(value => value.GetString()!).ToList();
        var random = new Random(seed);

        foreach (var category in slots)
        {
            var index = used.GetValueOrDefault(category);
            var colour = index == 1 && slots.Count(slot => slot == category) == 2 && random.Next(3) > 0 ? 2 : Math.Min(index, 2);
            materials.Add(palette.GetProperty(category)[colour].GetString()!);
            used[category] = index + 1;
        }

        return materials;
    }

    public static int HashCode(int x, int y, int z) => (x * 73856093) ^ (y * 19349663) ^ (z * 83492791);

    public static string? MaterialOf(MapSpec spec, string category, int index)
        => Tables.Value.GetProperty("PaletteMaterials").TryGetProperty(spec.Palette.ToString(), out var palette)
            && palette.TryGetProperty(category, out var materials) && materials[index].GetString() is { Length: > 0 } name ? name : null;

    private static string[]? CreaturesOf(MapSpec spec, int slot)
        => MapSettings.CreatureSetOf(spec, slot) is { } set && Tables.Value.GetProperty("CreatureSets").TryGetProperty(set, out var biomes) && biomes.TryGetProperty(MapSettings.BiomeOf(spec), out var names)
                && names.GetArrayLength() > 0
            ? [.. names.EnumerateArray().Select(name => name.GetString()!)] : null;

    private sealed partial class Map
    {
        private readonly MapSpec _spec;
        private readonly int _sizeX, _sizeY, _sizeZ, _seed;
        private readonly string _biome;
        private readonly JsonElement _generator, _base;
        private readonly int _seaLevel, _beachLevel;
        private readonly int[] _height;
        private readonly byte[] _topography;
        private readonly string[] _selected = new string[2];
        private readonly Random _random;
        private readonly List<(int X, int Z)> _trees = [], _packs = [];
        private readonly Dictionary<string, Noise> _noises = [];
        private readonly Dictionary<string, byte> _blocks = [];

        public Map(MapSpec spec, Vector3Int size, int seed)
        {
            (_spec, _seed, _random) = (spec, seed, new Random(seed));
            (_sizeX, _sizeY, _sizeZ) = (size.X * ChunkSize, size.Y * ChunkSize, size.Z * ChunkSize);
            _biome = MapSettings.BiomeOf(spec);
            _height = new int[_sizeX * _sizeZ];
            _topography = new byte[_height.Length];

            var biome = Table("Biomes", _biome);
            var name = MapSettings.TerrainGeneratorOf(spec) is { Length: > 0 } chosen ? chosen : spec.FeatureName == FlyingFeature ? FlyingGenerator : biome.GetProperty("TerrainGenerators")[0].GetProperty("Value").GetString()!;

            _generator = Table("TerrainGenerators", name);
            _base = Table("TerrainBases", Text(_generator, "TerrainBase"));
            _seaLevel = _base.GetProperty("OverrideBiomeSeaLevel").GetBoolean() ? _base.GetProperty("SeaLevel").GetInt32() : biome.GetProperty("SeaLevel").GetInt32();
            _beachLevel = _seaLevel > 0 ? _seaLevel : SkyBeachLevel;
        }

        private static JsonElement Table(string table, string name) => Tables.Value.GetProperty(table).GetProperty(name);

        private static string Text(JsonElement element, string name) => element.TryGetProperty(name, out var value) ? value.GetString() ?? "" : "";

        private static float Number(JsonElement element, string name, float missing = 0f) => element.TryGetProperty(name, out var value) ? value.GetSingle() : missing;

        private static bool Flag(JsonElement element, string name) => element.TryGetProperty(name, out var value) && value.GetBoolean();

        private Noise NoiseOf(string name)
        {
            if (_noises.TryGetValue(name, out var noise))
                return noise;

            var module = Table("NoiseModules", name);

            if (module.TryGetProperty("Remap", out var remap) && Text(module, "ModuleType") == "Remap")
                noise = NoiseOf(Text(remap, "Module")) with { Min = Number(remap, "Min"), Max = Number(remap, "Max") };
            else
            {
                var source = module.GetProperty("NoiseGenerator");
                noise = new Noise(Perlin.Permutation(_seed ^ (int)Util.ComputeCrc32(name)), Number(source, "Frequency"), source.GetProperty("Octaves").GetInt32(), -1f, 1f);
            }

            return _noises[name] = noise;
        }

        private byte Block(string slot)
        {
            if (!_blocks.TryGetValue(slot, out var block))
                _blocks[slot] = block = MapSettings.PaletteVoxel(_spec, slot) ?? MapSettings.PaletteVoxel(_spec, "Rock_1") ?? SkySaga.Data.InitialOreVeins.Block;

            return block;
        }

        public void Shape()
        {
            var island = Table("IslandGenerators", Text(_generator.GetProperty("IslandShapeHeightMap"), "IslandGenerator"));
            var shape = NoiseOf(Text(island, "ShapeModule"));
            var elevation = NoiseOf(Text(island, "ElevationNoise"));
            var selection = Text(_generator, "TopographySelectionNoise") is { Length: > 0 } selector ? NoiseOf(selector) : null;
            var topographies = SelectTopographies();
            var heights = topographies.Select(TopographyHeights).ToArray();
            var falloffs = topographies.Select(topography => NoiseOf(Text(topography, "BlendFalloffNoise"))).ToArray();
            var baseHeight = _base.GetProperty("BaseHeight").GetInt32();
            var threshold = selection is null ? 0f : Median(selection);

            var coast = new float[_height.Length];

            Parallel.For(0, _sizeZ, z =>
            {
                for (var x = 0; x < _sizeX; x++)
                {
                    var u = 2f * x / (_sizeX - 1) - 1f;
                    var v = 2f * z / (_sizeZ - 1) - 1f;
                    var radius = MathF.Pow(u * u * u * u + v * v * v * v, 0.25f);
                    var edge = Math.Min(Math.Min(x, _sizeX - 1 - x), Math.Min(z, _sizeZ - 1 - z));
                    coast[z * _sizeX + x] = Math.Min((CoastRadius + shape.At(x, z) * CoastNoise - radius) * Math.Min(_sizeX, _sizeZ) / 2f, edge - 3f);
                }
            });

            coast = Blur(Blur(Blur(coast)));

            Parallel.For(0, _sizeZ, z =>
            {
                for (var x = 0; x < _sizeX; x++)
                {
                    var index = z * _sizeX + x;

                    if (coast[index] <= 0f)
                    {
                        if (_seaLevel > 0)
                            _height[index] = Math.Max((int)MathF.Round(_beachLevel - BeachRise + coast[index] * SeaBedSlope), 1);

                        continue;
                    }

                    var blend = 0f;

                    if (selection is not null)
                    {
                        var falloff = Math.Max(Math.Min(falloffs[0].At(x, z), falloffs[1].At(x, z)), 0.0001f);
                        blend = Math.Clamp((selection.At(x, z) - threshold) / falloff + 0.5f, 0f, 1f);
                        blend = blend * blend * (3f - 2f * blend);
                    }

                    var height = baseHeight + heights[0][index] + (heights[1][index] - heights[0][index]) * blend;
                    var beach = _beachLevel - BeachRise + 2f * BeachRise * Math.Min(coast[index] / BeachWidth, 1f);
                    var slope = Math.Clamp((coast[index] - BeachWidth) / (CoastSlope * elevation.At(x, z)), 0f, 1f);
                    slope = slope * slope * (3f - 2f * slope);
                    _height[index] = Math.Clamp((int)MathF.Round(beach + (height - beach) * slope), 1, _sizeY - 12);
                    _topography[index] = (byte)(blend < 0.5f ? 0 : 1);
                }
            });
        }

        private float Median(Noise noise)
        {
            var samples = new List<float>();

            for (var z = 0; z < _sizeZ; z += 16)
                for (var x = 0; x < _sizeX; x += 16)
                    samples.Add(noise.At(x, z));

            samples.Sort();
            return samples[samples.Count / 2];
        }

        private JsonElement[] SelectTopographies()
        {
            var options = _generator.GetProperty("Topographies").EnumerateArray().Select(entry => (Name: Text(entry, "Value"), Weight: Number(entry, "SelectionWeighting", 1f))).ToList();
            var random = new Random(_seed);

            for (var i = 0; i < _selected.Length; i++)
            {
                var roll = random.NextSingle() * options.Sum(option => option.Weight);
                var pick = 0;

                while (pick < options.Count - 1 && (roll -= options[pick].Weight) >= 0f)
                    pick++;

                _selected[i] = options[pick].Name;

                if (options.Count > 1)
                    options.RemoveAt(pick);
            }

            return [.. _selected.Select(name => Table("Topographies", name))];
        }

        private float[] TopographyHeights(JsonElement topography)
        {
            var source = topography.GetProperty("HeightMap");
            var noise = NoiseOf(Text(source, "NoiseModule"));

            if (Flag(source, "RemapHeight"))
                noise = noise with { Min = Number(source.GetProperty("Remap"), "Min"), Max = Number(source.GetProperty("Remap"), "Max") };

            var voronoi = Flag(source, "ApplyVoronoiBrush") || Flag(_generator, "ApplyVoronoiBrushToTopographyHeightMap");
            var heights = new float[_height.Length];

            Parallel.For(0, _sizeZ, z =>
            {
                for (var x = 0; x < _sizeX; x++)
                {
                    var (sampleX, sampleZ) = voronoi ? CellCentre(x, z) : (x, z);
                    heights[z * _sizeX + x] = noise.At(sampleX, sampleZ);
                }
            });

            return Flag(source, "ApplyBlur") ? Blur(Blur(heights)) : heights;
        }

        private (int X, int Z) CellCentre(int x, int z)
        {
            var (cellX, cellZ) = (x / VoronoiCell, z / VoronoiCell);
            (int X, int Z) best = default;
            var nearest = int.MaxValue;

            for (var dz = -1; dz <= 1; dz++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    var hash = (uint)HashCell(cellX + dx, cellZ + dz);
                    var centreX = (cellX + dx) * VoronoiCell + (int)(hash % VoronoiCell);
                    var centreZ = (cellZ + dz) * VoronoiCell + (int)(hash / VoronoiCell % VoronoiCell);
                    var distance = (centreX - x) * (centreX - x) + (centreZ - z) * (centreZ - z);

                    if (distance < nearest)
                        (nearest, best) = (distance, (centreX, centreZ));
                }

            return best;
        }

        private int HashCell(int x, int z)
        {
            unchecked
            {
                var hash = x * 374761393 + z * 668265263 + _seed * 1274126177;
                hash = (hash ^ (hash >>> 13)) * 1274126177;
                return hash ^ (hash >>> 16);
            }
        }

        private float[] Blur(float[] source)
        {
            var result = new float[source.Length];

            for (var z = 0; z < _sizeZ; z++)
                for (var x = 0; x < _sizeX; x++)
                {
                    var (sum, count) = (0f, 0);

                    for (var dz = -1; dz <= 1; dz++)
                        for (var dx = -1; dx <= 1; dx++)
                            if (x + dx >= 0 && x + dx < _sizeX && z + dz >= 0 && z + dz < _sizeZ)
                                (sum, count) = (sum + source[(z + dz) * _sizeX + x + dx], count + 1);

                    result[z * _sizeX + x] = sum / count;
                }

            return result;
        }

        private int HeightAt(int x, int z) => x < 0 || z < 0 || x >= _sizeX || z >= _sizeZ ? 0 : _height[z * _sizeX + x];

        private int Unevenness(int x, int z, int radius)
        {
            var (low, high) = (int.MaxValue, 0);

            for (var dz = -radius; dz <= radius; dz++)
                for (var dx = -radius; dx <= radius; dx++)
                {
                    var height = HeightAt(x + dx, z + dz);
                    (low, high) = (Math.Min(low, height), Math.Max(high, height));
                }

            return low <= _seaLevel + 1 ? int.MaxValue : high - low;
        }

        public Vector3Int LevelArrival()
        {
            var best = (Score: float.MaxValue, X: _sizeX / 2, Z: _sizeZ / 2);

            for (var z = PadRadius + 1; z < _sizeZ - PadRadius - 1; z += 3)
                for (var x = PadRadius + 1; x < _sizeX - PadRadius - 1; x += 3)
                {
                    var uneven = Unevenness(x, z, PadRadius);

                    if (uneven == int.MaxValue)
                        continue;

                    var edge = Math.Min(Math.Min(x, _sizeX - 1 - x), Math.Min(z, _sizeZ - 1 - z));
                    var score = uneven * 40f + edge + (uint)HashCell(x, z) % 24;

                    if (score < best.Score)
                        best = (score, x, z);
                }

            var level = HeightAt(best.X, best.Z);

            for (var dz = -PadRadius; dz <= PadRadius; dz++)
                for (var dx = -PadRadius; dx <= PadRadius; dx++)
                    _height[(best.Z + dz) * _sizeX + best.X + dx] = level;

            return new Vector3Int(best.X, level, best.Z);
        }

        public int Fill(IMapChunkManager chunks)
        {
            var strata = Table("StrataGenerators", Text(_generator, "StrataGenerator")).GetProperty("Strata").EnumerateArray()
                .Select(stratum => new Stratum(BoundOf(stratum.GetProperty("LimitY"), "Min"), BoundOf(stratum.GetProperty("LimitY"), "Max"), Block(Text(stratum, "GenericVoxelType")))).ToArray();
            var topLayers = Table("TopLayerGenerators", Text(_generator, "TopLayerGenerator")).GetProperty("TopLayers").EnumerateArray().Select(TopLayerOf).ToArray();
            var ground = new Ground(Block("CoastFloor"), Block("Bedrock"), Block("Rock_1"), Block("Path"),
                new Bound(Number(_base, "BedrockHeight"), OptionalNoise(_base, "BedrockHeightNoise"), Number(_base, "BedrockNoiseScale", 1f)));
            var grid = new WorldChunk[_sizeX / ChunkSize, _sizeY / ChunkSize, _sizeZ / ChunkSize];

            for (var x = 0; x < grid.GetLength(0); x++)
                for (var y = 0; y < grid.GetLength(1); y++)
                    for (var z = 0; z < grid.GetLength(2); z++)
                        grid[x, y, z] = chunks.GetOrCreateChunk(new Vector3Int(x, y, z));

            Parallel.For(0, _sizeZ, z =>
            {
                var column = new byte?[_sizeY];

                for (var x = 0; x < _sizeX; x++)
                {
                    var height = HeightAt(x, z);

                    if (height == 0)
                        continue;

                    FillColumn(column, x, z, height, strata, topLayers, ground);
                    CutCaves(column, x, z);

                    for (var y = height; y <= _seaLevel; y++)
                        column[y] = WorldManager.WaterVoxel;

                    for (var y = 0; y < Math.Max(height, _seaLevel + 1); y++)
                        grid[x / ChunkSize, y / ChunkSize, z / ChunkSize].SetVoxel(x % ChunkSize, y % ChunkSize, z % ChunkSize, column[y] ?? ground.Rock);
                }
            });

            return _height.Sum();
        }

        private Noise? OptionalNoise(JsonElement owner, string name) => Text(owner, name) is { Length: > 0 } noise ? NoiseOf(noise) : null;

        private Bound BoundOf(JsonElement limit, string name)
            => new(Number(limit, name), OptionalNoise(limit, name + "Noise"), Number(limit, name + "NoiseScale", 1f));

        private TopLayer TopLayerOf(JsonElement layer)
        {
            var limited = Flag(layer, "UseLimitY") && layer.TryGetProperty("LimitY", out _);
            var selected = Flag(layer, "UseSelectionNoise") && layer.TryGetProperty("SelectionNoise", out _);

            return new TopLayer(
                limited ? BoundOf(layer.GetProperty("LimitY"), "Min") : null,
                limited ? BoundOf(layer.GetProperty("LimitY"), "Max") : null,
                selected ? OptionalNoise(layer.GetProperty("SelectionNoise"), "Noise") : null,
                selected ? Number(layer.GetProperty("SelectionNoise"), "Threshold") : 0f,
                [.. layer.GetProperty("VoxelLayers").EnumerateArray().Select(voxels => (BoundOf(voxels, "Depth"), Block(Text(voxels, "GenericVoxelType"))))]);
        }

        private void FillColumn(byte?[] column, int x, int z, int height, Stratum[] strata, TopLayer[] topLayers, Ground ground)
        {
            Array.Clear(column);

            foreach (var stratum in strata)
                for (var y = Math.Clamp((int)(stratum.Min.At(x, z) * height), 0, height); y < Math.Clamp((int)MathF.Ceiling(stratum.Max.At(x, z) * height), 0, height); y++)
                    column[y] = stratum.Block;

            FillGaps(column, height, ground.Rock);

            var top = height;
            var surface = height - 1;

            if (surface <= _beachLevel + BeachRise)
                column[--top] = ground.Coast;
            else
                foreach (var layer in topLayers)
                {
                    if (layer.Min is not null && surface < layer.Min.At(x, z) || layer.Max is not null && surface > layer.Max.At(x, z)
                        || layer.Selection is not null && layer.Selection.At(x, z) < layer.Threshold)
                        continue;

                    foreach (var (thickness, block) in layer.Voxels)
                        for (var depth = (int)MathF.Round(thickness.At(x, z)); depth > 0 && top > 0; depth--)
                            column[--top] = block;
                }

            if (_path.Contains(z * _sizeX + x))
                column[height - 1] = ground.Path;

            for (var y = Math.Clamp((int)MathF.Round(ground.BedrockHeight.At(x, z)), 1, Math.Max(height - 1, 1)) - 1; y >= 0; y--)
                column[y] = ground.Bedrock;
        }

        private static void FillGaps(byte?[] column, int height, byte rock)
        {
            byte? above = rock;

            for (var y = height - 1; y >= 0; y--)
                above = column[y] ??= above;
        }

        public IEnumerable<WorldMapEntityData> Entities(IMapChunkManager chunks, Vector3Int arrival, IReadOnlyList<string> creatures)
        {
            yield return new WorldMapEntityData { Name = "SeaLevel", SeaLevel = _seaLevel, SeaFloorLevel = 0 };
            yield return new WorldMapEntityData { Name = "Airship", X = arrival.X, Y = arrival.Y, Z = arrival.Z, Yaw = _arrivalYaw };

            var placed = Trees(arrival).Concat(Creatures(arrival, creatures)).Concat(UltraRareCreature(arrival, creatures)).Concat(Chests(arrival)).Concat(Veins()).Concat(LandmarkEntities()).Concat(_growth).ToList();

            foreach (var entity in placed.Concat(CliffIvy(chunks, placed)).Concat(CaveEntities()).Concat(Plants(arrival, placed)))
            {
                if (entity.Materials is null or { Count: 0 })
                    entity.Materials = PaletteMaterials(_spec, entity.Name, HashCode(entity.X, entity.Y, entity.Z));

                yield return entity;
            }
        }

        private string PaletteMaterial(string category, int index) => MaterialOf(_spec, category, index) ?? $"{category}_Green";

        private static bool Near(int x, int z, int otherX, int otherZ, int distance)
            => (x - otherX) * (x - otherX) + (z - otherZ) * (z - otherZ) < distance * distance;

        private IEnumerable<WorldMapEntityData> Trees(Vector3Int arrival)
        {
            var types = BiomeTrees.GetValueOrDefault(_biome) ?? [];

            if (types.Length == 0)
                yield break;

            foreach (var kind in new[] { "TreeSpread", "TreeClumped" })
                for (var attempt = 0; attempt < _height.Length / 4 && _trees.Count < MaxTrees; attempt++)
                {
                    var (x, z) = (_random.Next(TreeRoom, _sizeX - TreeRoom), _random.Next(TreeRoom, _sizeZ - TreeRoom));
                    var placer = Table("Topographies", _selected[_topography[z * _sizeX + x]]).GetProperty("SpawnPointPlacers").GetProperty("SpawnPointPlacers")
                        .EnumerateArray().FirstOrDefault(entry => Text(entry, "Type") == kind);

                    if (placer.ValueKind != JsonValueKind.Object || Near(x, z, arrival.X, arrival.Z, ArrivalClearance) || Unevenness(x, z, 1) > 2
                        || HeightAt(x, z) + 20 > _sizeY || OnSite(x, z, SiteMargin) || AtCave(x, z, 0) || AtGiant(x, z, 4) || OnPath(x, z, 1))
                        continue;

                    if (Flag(placer, "UseSelectionNoise") && placer.TryGetProperty("SelectionNoise", out var noise)
                        && NoiseOf(Text(noise, "Noise")).At(x, z) < Number(noise, "Threshold"))
                        continue;

                    var separation = (int)Number(placer, "Separation");

                    if (_trees.Any(spot => Near(x, z, spot.X, spot.Z, separation)))
                        continue;

                    _trees.Add((x, z));
                    yield return new WorldMapEntityData { Name = "Tree", X = x, Y = HeightAt(x, z), Z = z, TreeType = TreeTypeAt(x, z, types), Seed = _random.Next(1, 100000) };
                }
        }

        private string TreeTypeAt(int x, int z, string[] types)
            => _biome == "Jungle" && HeightAt(x, z) <= _beachLevel + BeachRise + CoastTreeRise ? CoastTree : types[_random.Next(types.Length)];

        private IEnumerable<WorldMapEntityData> Creatures(Vector3Int arrival, IReadOnlyList<string> creatures)
        {
            for (var attempt = 0; attempt < 4000 && _packs.Count < MaxPacks && creatures.Count > 0; attempt++)
            {
                var (x, z) = (_random.Next(8, _sizeX - 8), _random.Next(8, _sizeZ - 8));

                if (Near(x, z, arrival.X, arrival.Z, CreatureClearance) || OnSite(x, z, SiteMargin) || AtCave(x, z, 0) || AtGiant(x, z, 5) || Unevenness(x, z, 3) > 2 || _packs.Any(pack => Near(x, z, pack.X, pack.Z, CreatureSpacing)))
                    continue;

                _packs.Add((x, z));
                var name = creatures[(_packs.Count - 1) % creatures.Count];

                for (var member = 0; member < PackSize; member++)
                {
                    var (memberX, memberZ) = (x + member * 2 - 2, z + _random.Next(-2, 3));
                    yield return new WorldMapEntityData { Name = name, X = memberX, Y = HeightAt(memberX, memberZ), Z = memberZ };
                }
            }
        }

        private IEnumerable<WorldMapEntityData> UltraRareCreature(Vector3Int arrival, IReadOnlyList<string> creatures)
        {
            var random = new Random(_seed ^ UltraRareSeed);

            if (creatures.Count == 0 || random.Next(100) >= UltraRareChance
                || !Tables.Value.GetProperty("UltraRareCreatures").TryGetProperty(_biome, out var names) || names.GetArrayLength() == 0)
                yield break;

            for (var attempt = 0; attempt < 4000; attempt++)
            {
                var (x, z) = (random.Next(8, _sizeX - 8), random.Next(8, _sizeZ - 8));

                if (HeightAt(x, z) <= _seaLevel || Near(x, z, arrival.X, arrival.Z, CreatureClearance) || OnSite(x, z, SiteMargin) || AtCave(x, z, 0) || AtGiant(x, z, 5)
                    || Unevenness(x, z, 3) > 2 || _packs.Any(pack => Near(x, z, pack.X, pack.Z, CreatureSpacing / 2)))
                    continue;

                yield return new WorldMapEntityData
                {
                    Name = names[random.Next(names.GetArrayLength())].GetString()!, X = x, Y = HeightAt(x, z), Z = z, SpawnParams = UltraRareSpawnParams
                };
                yield break;
            }
        }

        private IEnumerable<WorldMapEntityData> Chests(Vector3Int arrival)
        {
            var chests = new List<(int X, int Z)>();

            bool Fits(int x, int z, int spacing)
                => x > ChestRoom && z > ChestRoom && x < _sizeX - ChestRoom && z < _sizeZ - ChestRoom
                    && HeightAt(x, z) > _seaLevel && !AtGiant(x, z, 4) && Unevenness(x, z, 1) == 0
                    && !Near(x, z, arrival.X, arrival.Z, ArrivalClearance) && !OnSite(x, z, 2) && !AtCave(x, z, 0) && !OnPath(x, z, 1)
                    && !_trees.Any(tree => Near(x, z, tree.X, tree.Z, ChestRoom))
                    && !chests.Any(chest => Near(x, z, chest.X, chest.Z, spacing));

            WorldMapEntityData Place(string name, int x, int z)
            {
                chests.Add((x, z));
                return new WorldMapEntityData { Name = name, X = x, Y = HeightAt(x, z), Z = z };
            }

            string Kind() => ChestKinds[_random.Next(ChestKinds.Length)];

            var golden = _random.Next(100) < GoldenChestChance;

            foreach (var pack in _packs.OrderByDescending(pack => Math.Pow(pack.X - arrival.X, 2) + Math.Pow(pack.Z - arrival.Z, 2)))
            {
                if (chests.Count > MaxMajorChests - _caves.Count)
                    break;

                var spots = (from dx in Enumerable.Range(-GuardDistance, GuardDistance * 2 + 1)
                             from dz in Enumerable.Range(-GuardDistance, GuardDistance * 2 + 1)
                             where !Near(dx, dz, 0, 0, GuardDistance - 3) && Fits(pack.X + dx, pack.Z + dz, ChestSpacing)
                             select (X: pack.X + dx, Z: pack.Z + dz)).ToArray();

                if (spots.Length == 0)
                    continue;

                var (x, z) = spots[_random.Next(spots.Length)];
                yield return Place(chests.Count == 0 ? "Chest_Big" : chests.Count == 1 && golden ? "Chest_Golden" : $"Chest_Major_{Kind()}", x, z);
            }

            var minor = 0;

            for (var attempt = 0; attempt < 4000 && minor < MaxMinorChests; attempt++)
            {
                var (x, z) = (_random.Next(ChestRoom, _sizeX - ChestRoom), _random.Next(ChestRoom, _sizeZ - ChestRoom));

                if (!Fits(x, z, ChestSpacing) || _packs.Any(pack => Near(x, z, pack.X, pack.Z, GuardDistance)))
                    continue;

                minor++;
                yield return Place($"Chest_Minor_{Kind()}", x, z);
            }
        }

        private int[] MetalFrequencies()
            => [.. Tables.Value.GetProperty("MaterialFrequencies").GetProperty(MapSettings.DifficultyOf(_spec)).EnumerateArray().Select(value => value.GetInt32())];

        private static int MetalTier(int[] frequencies, Random random)
        {
            var roll = random.Next(frequencies.Sum());
            return roll < frequencies[0] ? 0 : roll < frequencies[0] + frequencies[1] ? 1 : 2;
        }

        private IEnumerable<WorldMapEntityData> Veins()
        {
            var frequencies = MetalFrequencies();
            var veins = new List<(int X, int Z)>();

            for (var attempt = 0; attempt < VeinAttempts && veins.Count < MaxVeins; attempt++)
            {
                var exposed = veins.Count < MaxExposedVeins && attempt < VeinAttempts / 2;
                var (x, z) = (_random.Next(2, _sizeX - 2), _random.Next(2, _sizeZ - 2 - VeinLength));
                var height = HeightAt(x, z);
                var open = HeightAt(x - 1, z);

                if (height < 14 || OnSite(x, z, 2) || exposed && height - open < 6 || veins.Any(vein => Near(x, z, vein.X, vein.Z, VeinSpacing)))
                    continue;

                var y = _random.Next(exposed ? Math.Clamp(open, 8, height - 5) : 6, height - 4);
                var tier = MetalTier(frequencies, _random);
                veins.Add((x, z));

                for (var step = 0; step < VeinLength; step++)
                    if (!IsCarved(x, y, z + step) && HeightAt(x, z + step) - 4 > y && (!exposed || HeightAt(x - 1, z + step) <= y))
                        yield return new WorldMapEntityData { Name = OreEntity, X = x, Y = y, Z = z + step, Materials = [Metals[tier]] };
            }
        }
    }

    private sealed record Bound(float Value, Noise? Noise, float Scale)
    {
        public float At(int x, int z) => Noise is null ? Value : Value + Noise.At(x, z) * Scale;
    }

    private sealed record Stratum(Bound Min, Bound Max, byte Block);

    private sealed record TopLayer(Bound? Min, Bound? Max, Noise? Selection, float Threshold, (Bound Thickness, byte Block)[] Voxels);

    private sealed record Ground(byte Coast, byte Bedrock, byte Rock, byte Path, Bound BedrockHeight);

    private sealed record Noise(int[] Permutation, float Frequency, int Octaves, float Min, float Max)
    {
        public float At(int x, int z)
        {
            var (sum, amplitude, total, frequency) = (0f, 1f, 0f, Frequency);

            for (var octave = 0; octave < Octaves; octave++)
            {
                sum += Perlin.At(Permutation, x * frequency + octave * 37.7f, z * frequency + octave * 91.3f) * amplitude;
                total += amplitude;
                amplitude *= 0.5f;
                frequency *= 2f;
            }

            var value = Math.Clamp(sum / total * NoiseGain, -1f, 1f);
            return Min + (value + 1f) / 2f * (Max - Min);
        }
    }

    private static class Perlin
    {
        public static int[] Permutation(int seed)
        {
            var values = Enumerable.Range(0, 256).ToArray();
            new Random(seed).Shuffle(values);
            return [.. values, .. values];
        }

        public static float At(int[] permutation, float x, float z)
        {
            var (cellX, cellZ) = ((int)MathF.Floor(x), (int)MathF.Floor(z));
            var (dx, dz) = (x - cellX, z - cellZ);
            var (u, v) = (Fade(dx), Fade(dz));

            float Corner(int offsetX, int offsetZ)
                => Gradient(permutation[permutation[(cellX + offsetX) & 255] + ((cellZ + offsetZ) & 255)], dx - offsetX, dz - offsetZ);

            var near = Corner(0, 0) + (Corner(1, 0) - Corner(0, 0)) * u;
            var far = Corner(0, 1) + (Corner(1, 1) - Corner(0, 1)) * u;
            return near + (far - near) * v;
        }

        private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        private static float Gradient(int hash, float x, float z) => (hash & 7) switch
        {
            0 => x + z,
            1 => x - z,
            2 => z - x,
            3 => -x - z,
            4 => x * 1.414f,
            5 => -x * 1.414f,
            6 => z * 1.414f,
            _ => -z * 1.414f
        };
    }
}
