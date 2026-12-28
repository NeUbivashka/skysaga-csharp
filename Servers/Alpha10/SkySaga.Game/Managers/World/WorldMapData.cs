namespace SkySaga.Game.Managers.World;

public class WorldMapData
{
    public WorldMapSizeData MapSizeChunks { get; set; } = new();
    public string? BiomeName { get; set; }
    public string? Region { get; set; }
    public string? Palette { get; set; }
    public string? TimeOfDayPreset { get; set; }
    public string? TimeOfDayPresetList { get; set; }
    public Dictionary<byte, string>? GenericVoxels { get; set; }
    public List<WorldMapVoxelData> Voxels { get; set; } = [];
    public List<WorldMapEntityData>? Entities { get; set; }
}

public class WorldMapSizeData
{
    public int X { get; set; } = 4;
    public int Y { get; set; } = 4;
    public int Z { get; set; } = 4;
}

public class WorldMapVoxelData
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public byte Block { get; set; }
    public byte Meta { get; set; }
    public int? Health { get; set; }
}

public class WorldMapEntityData
{
    public string Name { get; set; } = string.Empty;
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public List<string>? Items { get; set; }
    public bool UnlimitedItems { get; set; }
    public string? MentalState { get; set; }
    public float? Yaw { get; set; }
    public float? Pitch { get; set; }
    public string? SpawnParams { get; set; }
    public string? TreeType { get; set; }
    public int? Seed { get; set; }
    public int? Length { get; set; }
    public string? Proximity { get; set; }
    public List<float>? Bounds { get; set; }
    public List<List<int>>? Cells { get; set; }
    public byte? CellBlock { get; set; }
    public string? OnlyIn { get; set; }
    public List<string>? Spawns { get; set; }
    public string? Landmark { get; set; }
    public int Below { get; set; }
    public string? LandmarkParent { get; set; }
    public string? LandmarkOf { get; set; }
    public string? Quest { get; set; }
    public string? Node { get; set; }
    public List<string>? WiredFrom { get; set; }
    public int? SeaLevel { get; set; }
    public int? SeaFloorLevel { get; set; }
    public List<string>? Materials { get; set; }
    public List<string>? Tags { get; set; }
    public string? Model { get; set; }
    public List<WorldMapSparsePartData>? SparseParts { get; set; }
}

public class WorldMapSparsePartData
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public byte Part { get; set; }
    public byte Facing { get; set; }
}
