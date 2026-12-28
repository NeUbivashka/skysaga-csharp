using System.Linq;
using SkySaga.Game.Packets;

namespace SkySaga.Game.Managers.World;

public static class MapSettings
{
    private const int BiomeSlot = 0;
    private const int RegionSlot = 1;
    private const int AdventureSlot = 2;
    private const int DifficultySlot = 3;
    private const int PaletteSlot = 4;
    private const int TimeOfDayPresetSlot = 8;
    private const int TimeOfDayPresetListSlot = 9;
    private const string TerrainTypes = "TerrainTypes";

    private static readonly Lazy<Dictionary<(string Table, string Name), uint>> Names = new(Load);

    private static readonly Lazy<Dictionary<(string Table, uint Index), string>> NamesByIndex = new(()
        => Names.Value.Where(entry => !entry.Key.Table.StartsWith("Palette", StringComparison.Ordinal) && entry.Key.Table != TerrainTypes).ToDictionary(entry => (entry.Key.Table, entry.Value), entry => entry.Key.Name));

    private static readonly string[] Difficulties = ["Easy", "Medium", "Hard", "Noof"];

    private static Dictionary<(string Table, string Name), uint> Load()
    {
        var names = new Dictionary<(string Table, string Name), uint>();
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "MapSpecNames.txt");

        if (!File.Exists(path))
        {
            Console.WriteLine($"[MapSettings] {path} is missing, map settings are ignored.");
            return names;
        }

        foreach (var line in File.ReadLines(path))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length == 3)
                names[(parts[0], parts[1])] = uint.Parse(parts[2]);
        }

        return names;
    }

    public static string? AdventureTemplate(string dataDirectory, MapSpec spec)
    {
        var region = Names.Value.FirstOrDefault(entry => entry.Key.Table == "Regions" && entry.Value == spec.Searchable[RegionSlot]).Key.Name;

        return new[] { AdventureOf(spec), region }.OfType<string>().Select(name => "Adventure_" + name).FirstOrDefault(template =>
        {
            var path = Path.Combine(dataDirectory, template + ".json");
            return File.Exists(path) || File.Exists(path + ".gz");
        });
    }

    public static void Apply(MapSpec spec, WorldMapData map)
    {
        if (map.BiomeName is not null)
        {
            Set(spec, BiomeSlot, "Biomes", map.BiomeName);
            spec.Searchable[RegionSlot] = 0;
        }

        Set(spec, RegionSlot, "Regions", map.Region);
        Set(spec, PaletteSlot, "BiomePalettes", map.Palette);

        if (map.TimeOfDayPreset is not null || map.TimeOfDayPresetList is not null)
        {
            spec.Searchable[TimeOfDayPresetSlot] = 0;
            spec.Searchable[TimeOfDayPresetListSlot] = 0;
        }

        Set(spec, TimeOfDayPresetSlot, "TimeOfDayPresets", map.TimeOfDayPreset);
        Set(spec, TimeOfDayPresetListSlot, "TimeOfDayPresetLists", map.TimeOfDayPresetList);
    }

    public static MapSpec SpecOf(SkySaga.Data.MapSpecInfo info, uint seed)
    {
        var spec = new MapSpec { Seed = seed, FeatureName = info.RootFeature };

        string[] tables =
        [
            "Biomes", "Regions", "Adventures", "", "BiomePalettes", "CreatureSets", "CreatureSets", "CreatureSets", "TimeOfDayPresets",
            "TimeOfDayPresetLists", "MapSizeCategories", "MapSizes", "TerrainGenerators", "Events"
        ];

        for (var slot = 0; slot < tables.Length; slot++)
            if (slot == DifficultySlot)
                spec.Searchable[slot] = (uint)Math.Max(Array.IndexOf(Difficulties, info.Searchable[slot]), 0);
            else if (info.Searchable[slot].Length > 0)
                Set(spec, slot, tables[slot], info.Searchable[slot]);

        return spec;
    }

    public static string DifficultyOf(MapSpec spec) => Difficulties[Math.Min(spec.Searchable[DifficultySlot], 2)];

    public static string? NameOf(string table, MapSpec spec, int slot)
        => spec.Searchable[slot] == 0 ? null : NamesByIndex.Value.GetValueOrDefault((table, spec.Searchable[slot]));

    public static string? AdventureOf(MapSpec spec) => NamesByIndex.Value.GetValueOrDefault(("Adventures", spec.Searchable[AdventureSlot]));

    public static string? CreatureSetOf(MapSpec spec, int slot)
        => spec.Searchable[slot] == 0 ? null : NamesByIndex.Value.GetValueOrDefault(("CreatureSets", spec.Searchable[slot]));

    public static string TerrainGeneratorOf(MapSpec spec)
        => NamesByIndex.Value.GetValueOrDefault(("TerrainGenerators", spec.Searchable[12])) ?? "";

    public static byte? PaletteVoxel(MapSpec spec, string slot)
        => Names.Value.TryGetValue(($"Palette{spec.Palette}", slot), out var voxel) ? (byte)voxel : null;

    public static TerrainType TerrainTypeOf(MapSpec spec)
        => AdventureOf(spec) is { } adventure && Names.Value.TryGetValue((TerrainTypes, adventure), out var terrain) ? (TerrainType)terrain : TerrainType.Sky;

    public static string PaletteOf(MapSpec spec)
        => NamesByIndex.Value.GetValueOrDefault(("BiomePalettes", spec.Palette)) ?? "";

    public static string MapSizeOf(MapSpec spec)
        => NamesByIndex.Value.GetValueOrDefault(("MapSizes", spec.Searchable[MapSpec.MapSizeSlot])) ?? "";

    public static string BiomeOf(MapSpec spec)
        => NamesByIndex.Value.GetValueOrDefault(("Biomes", spec.Searchable[BiomeSlot])) ?? "";

    public static LootPlace LootPlaceOf(IWorldManager world, string? biome = null)
    {
        var spec = world.Definition.Spec;

        return world.Info.IsAdventure
            ? new(biome ?? BiomeOf(spec), AdventureOf(spec), DifficultyOf(spec), world.Info.IsDungeon ? "EndGame" : "Adventure")
            : new(biome ?? BiomeOf(spec));
    }

    public static List<uint> MapSizesOf(uint category)
        => NamesByIndex.Value.GetValueOrDefault(("MapSizeCategories", category)) is { } name
            ? [.. Names.Value.Where(entry => entry.Key.Table == $"MapSizes{name}").Select(entry => entry.Value).Order()] : [];

    public static string ToJson(MapSpec spec)
    {
        object Name(string table, int slot)
            => spec.Searchable[slot] == 0 ? 0 : NamesByIndex.Value.GetValueOrDefault((table, spec.Searchable[slot])) ?? (object)0;

        object[] named =
        [
            Name("Biomes", 0), Name("Regions", 1), Name("Adventures", 2), Difficulties[Math.Min(spec.Searchable[3], 3)], spec.AdventureType, spec.Seed,
            Name("BiomePalettes", 4), Name("CreatureSets", 5), Name("CreatureSets", 6), Name("CreatureSets", 7), Name("TimeOfDayPresets", 8),
            Name("TimeOfDayPresetLists", 9), Name("MapSizeCategories", 10), Name("MapSizes", 11), Name("TerrainGenerators", 12), spec.FeatureName,
            Name("Events", 13)
        ];

        object[] cost = [spec.NonSearchableName, NamesByIndex.Value.GetValueOrDefault(("AdventureCosts", spec.NonSearchableIndex)) ?? (object)0];

        return System.Text.Json.JsonSerializer.Serialize(new object[] { named, cost, Array.Empty<object>(), spec.Version });
    }

    private static readonly int[] WoodFrequencies = [10, 5, 1];

    public static (uint Wood, uint Leaves, uint Flower) TreeMaterials(MapSpec spec, int seed)
    {
        var roll = new Random(~seed).Next(WoodFrequencies.Sum());
        var kind = 0;

        while (roll >= WoodFrequencies[kind])
            roll -= WoodFrequencies[kind++];

        uint? BlockMaterial(string slot)
            => Names.Value.TryGetValue(($"Palette{spec.Palette}", slot), out var voxel) ? BlockCrcMapping.GetMaterial((int)voxel) : null;

        return (Util.ComputeCrc32(TerrainGenerator.MaterialOf(spec, "Wood", kind) ?? "Wood_Brown"),
            BlockMaterial("Biome_2") ?? Util.ComputeCrc32("Plant_Green"),
            Names.Value.TryGetValue(($"Palette{spec.Palette}", "Plant_1"), out var flower) ? flower : Util.ComputeCrc32("Plant_Pink"));
    }

    public static Dictionary<byte, byte> GenericBlocks(MapSpec spec, WorldMapData map)
    {
        var blocks = new Dictionary<byte, byte>();

        foreach (var (block, slot) in map.GenericVoxels ?? [])
        {
            if (Names.Value.TryGetValue(($"Palette{spec.Palette}", slot), out var voxel))
                blocks[block] = (byte)voxel;
            else
            {
                blocks[block] = 0;
                Console.WriteLine($"[MapSettings] Palette {spec.Palette} has no voxel for '{slot}', block {block} becomes dirt.");
            }
        }

        return blocks;
    }

    private static void Set(MapSpec spec, int slot, string table, string? name)
    {
        if (name is null)
            return;

        if (Names.Value.TryGetValue((table, name), out var index))
            spec.Searchable[slot] = index;
        else
            Console.WriteLine($"[MapSettings] Unknown {table} entry '{name}' in the map, the card's value stays.");
    }
}
