using SkySaga.Data.Entities;

namespace SkySaga.Game.Packets;

public class MapSpec
{
    private static readonly uint[] SearchableCounts = { 6, 25, 145, 4, 46, 46, 46, 46, 17, 6, 6, 32, 11, 4 };

    private const uint NonSearchableCount = 28;

    private const uint DifficultyMax = 3;

    private const uint MasteryLevelCountMax = 12;

    public uint[] Searchable = new uint[14];

    public string AdventureType = string.Empty;

    public uint Seed;

    public string FeatureName = string.Empty;

    public string NonSearchableName = string.Empty;

    public uint NonSearchableIndex;

    public List<MasteryLevel> MasteryLevels = [];

    public string Version = string.Empty;

    public readonly struct MasteryLevel(uint biomeId, uint level)
    {
        public uint BiomeId { get; } = biomeId;
        public uint Level { get; } = level;
    }

    public static MapSpec HomeIsland(uint seed)
    {
        var spec = new MapSpec
        {
            Searchable =
            [
                2,
                0,
                83,
                0,
                0,
                0,
                0,
                0,
                6,
                0,
                5,
                4,
                0,
                3,
            ],
            Seed = seed,
            FeatureName = "Home_Island_World",
        };

        spec.Searchable[PaletteSlot] = HomeIslandPaletteIndex;

        return spec;
    }

    public bool IsFtue => Searchable[2] == 79;

    public uint Palette => Searchable[PaletteSlot];

    public const uint HomeIslandMapSizeIndex = 4;

    public const uint BlueprintStudioMapSizeIndex = 1;

    public static MapSpec DestinationSelection(uint seed)
    {
        return new MapSpec
        {
            Searchable = [2, 0, 65, 0, 26, 0, 0, 0, 10, 0, 5, HomeIslandMapSizeIndex, 0, 3],
            Seed = seed,
            FeatureName = "CharacterSelect",
        };
    }

    public static MapSpec SocialHub(uint seed)
    {
        var spec = HomeIsland(seed);

        spec.Searchable[BiomeSlot] = SocialHubBiomeIndex;
        spec.Searchable[AdventureSlot] = SocialHubAdventureIndex;
        spec.Searchable[PaletteSlot] = SocialHubPaletteIndex;
        spec.Searchable[TimeOfDayPresetSlot] = SocialHubTimeOfDayPresetIndex;
        spec.FeatureName = "City_Social_Centre_Area";

        return spec;
    }

    public static MapSpec BuildOffArena(uint seed)
    {
        var spec = HomeIsland(seed);

        spec.Searchable[AdventureSlot] = BuildOffAdventureIndex;
        spec.FeatureName = "PVP_Build_Off_Arena_Terrain";

        return spec;
    }

    public static MapSpec TeamArena(uint seed, uint adventure)
    {
        var spec = HomeIsland(seed);

        spec.Searchable[AdventureSlot] = adventure;
        spec.FeatureName = "PvP_Map_3_Castle";

        return spec;
    }

    public static MapSpec For(WorldKind kind, uint seed) => kind switch
    {
        WorldKind.CharacterCreation => DestinationSelection(seed),
        WorldKind.Ftue => Ftue(seed),
        WorldKind.Hub => SocialHub(seed),
        WorldKind.Island => HomeIsland(seed),
        WorldKind.BuildOff => BuildOffArena(seed),
        WorldKind.TeamDeathmatch => TeamArena(seed, TeamDeathmatchAdventureIndex),
        WorldKind.CaptureTheFlag => TeamArena(seed, CaptureTheFlagAdventureIndex),
        _ => throw new NotSupportedException($"{kind} worlds have no map spec yet.")
    };

    private const int BiomeSlot = 0;

    private const int AdventureSlot = 2;

    private const int TimeOfDayPresetSlot = 8;

    private const uint SocialHubBiomeIndex = 5;

    private const uint SocialHubAdventureIndex = 110;

    private const uint BuildOffAdventureIndex = 116;

    private const uint TeamDeathmatchAdventureIndex = 129;

    private const uint CaptureTheFlagAdventureIndex = 118;

    private const uint SocialHubPaletteIndex = 43;

    private const uint SocialHubTimeOfDayPresetIndex = 11;

    private const int PaletteSlot = 4;

    private const uint FtuePaletteIndex = 29;

    private const uint HomeIslandPaletteIndex = 23;

    public const int MapSizeSlot = 11;

    private static readonly Dictionary<(int X, int Y, int Z), uint> MapSizeWireIndex = new()
    {
        [(10, 5, 10)] = 7,  [(10, 4, 14)] = 5,  [(10, 4, 8)] = 6,   [(11, 4, 13)] = 8,
        [(11, 4, 7)] = 9,   [(12, 4, 12)] = 10, [(13, 4, 11)] = 11, [(14, 4, 10)] = 12,
        [(16, 4, 8)] = 13,  [(17, 2, 17)] = 14, [(1, 1, 1)] = 15,   [(4, 4, 4)] = 16,
        [(4, 4, 8)] = 17,   [(5, 4, 7)] = 18,   [(6, 3, 6)] = 19,   [(6, 4, 6)] = 20,
        [(6, 6, 6)] = 21,   [(7, 4, 11)] = 22,  [(7, 4, 5)] = 23,   [(8, 4, 10)] = 24,
        [(8, 4, 16)] = 25,  [(8, 4, 4)] = 26,   [(9, 4, 9)] = 27,   [(9, 7, 9)] = 28,
        [(4, 4, 5)] = 3,    [(2, 2, 2)] = 30,
    };

    public static bool TryGetMapSize(uint wireIndex, out Vector3Int size)
    {
        foreach (var ((x, y, z), index) in MapSizeWireIndex)
            if (index == wireIndex)
            {
                size = new Vector3Int(x, y, z);
                return true;
            }

        size = default;
        return false;
    }

    public static bool TryGetMapSizeWireIndex(int x, int y, int z, out uint index)
        => MapSizeWireIndex.TryGetValue((x, y, z), out index);

    public static MapSpec Ftue(uint seed)
    {
        var searchable = new uint[]
        {
            2,
            0,
            79,
            0,
            0,
            0,
            0,
            0,
            0,
            4,
            5,
            7,
            0,
            3,
        };

        searchable[PaletteSlot] = FtuePaletteIndex;
        searchable[BiomeSlot] = SocialHubBiomeIndex;

        return new MapSpec
        {
            Searchable = searchable,
            Seed = seed,
            FeatureName = "FeatureGroup_Overground_FTUE_The_Old_City",
            AdventureType = "Adventure",
        };
    }

    public void Encode(BitStream bitStream)
    {
        for (var slot = 0; slot < 3; slot++)
            bitStream.WriteRangedIndex(Searchable[slot], SearchableCounts[slot]);

        bitStream.WriteRanged(Math.Min(Searchable[3], DifficultyMax), DifficultyMax);

        bitStream.WriteString(AdventureType);
        WriteUInt32(bitStream, Seed);

        for (var slot = 4; slot < 13; slot++)
            bitStream.WriteRangedIndex(Searchable[slot], SearchableCounts[slot]);

        bitStream.WriteString(FeatureName);
        bitStream.WriteRangedIndex(Searchable[13], SearchableCounts[13]);

        EncodeNonSearchable(bitStream);
        EncodeMasteryLevels(bitStream);

        bitStream.WriteString(Version);
    }

    public static bool TryDecode(BitStream bitStream, out MapSpec spec)
    {
        spec = new MapSpec();

        for (var slot = 0; slot < 3; slot++)
            if (!TryReadIndex(bitStream, slot, spec.Searchable)) return false;

        if (!bitStream.ReadInt32(DifficultyMax, out var difficulty)) return false;
        spec.Searchable[3] = (uint)difficulty;

        spec.AdventureType = bitStream.ReadString();
        if (!bitStream.ReadFullWidthUInt32(out spec.Seed)) return false;

        for (var slot = 4; slot < 13; slot++)
            if (!TryReadIndex(bitStream, slot, spec.Searchable)) return false;

        spec.FeatureName = bitStream.ReadString();
        if (!TryReadIndex(bitStream, 13, spec.Searchable)) return false;

        spec.NonSearchableName = bitStream.ReadString();
        if (!bitStream.ReadInt32(NonSearchableCount - 1, out var nonSearchable) || nonSearchable >= NonSearchableCount) return false;
        spec.NonSearchableIndex = (uint)nonSearchable;

        if (!bitStream.ReadEscapedCount(MasteryLevelCountMax, out var count) || count > SearchableCounts[0]) return false;

        var biomes = new uint[count];

        for (var i = 0; i < count; i++)
        {
            if (!bitStream.ReadInt32(SearchableCounts[0] - 1, out var biome) || biome >= SearchableCounts[0]) return false;
            biomes[i] = (uint)biome;
        }

        foreach (var biome in biomes)
        {
            if (!bitStream.ReadFullWidthUInt32(out var level)) return false;
            spec.MasteryLevels.Add(new MasteryLevel(biome, level));
        }

        spec.Version = bitStream.ReadString();
        return true;
    }

    private static bool TryReadIndex(BitStream bitStream, int slot, uint[] searchable)
    {
        var count = SearchableCounts[slot];

        if (!bitStream.ReadInt32(count - 1, out var value) || value >= count)
            return false;

        searchable[slot] = (uint)value;
        return true;
    }

    public override string ToString()
        => $"[{string.Join(',', Searchable)}] type '{AdventureType}' seed {Seed} feature '{FeatureName}' "
            + $"non-searchable '{NonSearchableName}' {NonSearchableIndex} mastery {MasteryLevels.Count} version '{Version}'";

    private void EncodeNonSearchable(BitStream bitStream)
    {
        bitStream.WriteString(NonSearchableName);
        bitStream.WriteRangedIndex(NonSearchableIndex, NonSearchableCount);
    }

    private void EncodeMasteryLevels(BitStream bitStream)
    {
        var count = (uint)MasteryLevels.Count;

        bitStream.WriteRanged(Math.Min(count, MasteryLevelCountMax), MasteryLevelCountMax);

        if (count >= MasteryLevelCountMax)
        {
            bitStream.Write1();
            WriteUInt32(bitStream, count);
        }

        foreach (var entry in MasteryLevels)
            bitStream.WriteRangedIndex(entry.BiomeId, SearchableCounts[0]);

        foreach (var entry in MasteryLevels)
            WriteUInt32(bitStream, entry.Level);
    }

    private static void WriteUInt32(BitStream bitStream, uint value)
    {
        var bytes = BitConverter.GetBytes(value);

        Array.Reverse(bytes);

        bitStream.WriteBits(bytes, 32, true);
    }
}
