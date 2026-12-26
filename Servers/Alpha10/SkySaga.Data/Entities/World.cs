namespace SkySaga.Data.Entities;

public enum WorldKind
{
    CharacterCreation,
    Ftue,
    Hub,
    Island,
    Adventure,
    GuildIsland,
    BlueprintStudio,
    BuildOff,
    TeamDeathmatch,
    CaptureTheFlag,
    EndGame
}

public enum WorldAccess
{
    Owner,
    Friends,
    Guild,
    Everyone
}

public class World
{
    public Guid Id { get; set; }
    public WorldKind Kind { get; set; }
    public required string Template { get; set; }
    public string? TemplateVersion { get; set; }
    public int Seed { get; set; }
    public Guid? OwnerCharacterId { get; set; }
    public Guid? OwnerGuildId { get; set; }
    public Guid? PublishedOf { get; set; }
    public string? Name { get; set; }
    public string? MapSpec { get; set; }
    public WorldAccess VisitAccess { get; set; } = WorldAccess.Everyone;
    public WorldAccess BuildAccess { get; set; } = WorldAccess.Owner;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastVisitedAt { get; set; }
    public bool CaveDisplayPlaced { get; set; }
    public bool MailboxPlaced { get; set; }
}

public class MapTemplate
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public required byte[] Content { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class VoxelEdit
{
    public Guid WorldId { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public short Block { get; set; }
}

public enum OreVeinKind : short
{
    Keystone,
    Metal
}

public class OreVein
{
    public Guid WorldId { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public OreVeinKind Kind { get; set; }
    public long Material { get; set; }
}

public class PlacedDevice
{
    public long Id { get; set; }
    public Guid WorldId { get; set; }
    public long ItemCrc { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public Guid? OwnerCharacterId { get; set; }
    public long?[] Materials { get; set; } = [];
    public string Items { get; set; } = "[]";
    public byte Face { get; set; }
    public float Yaw { get; set; }
    public bool DoorOpen { get; set; }
    public string Logic { get; set; } = "{}";
    public Guid? ReferenceId { get; set; }
}

public class Checkpoint
{
    public Guid WorldId { get; set; }
    public Guid CharacterId { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
}

public class GameEvent
{
    public long Id { get; set; }
    public DateTimeOffset Time { get; set; }
    public required string Kind { get; set; }
    public Guid? CharacterId { get; set; }
    public Guid? WorldId { get; set; }
    public string? Data { get; set; }
}

public class LoadedWorld
{
    public Guid WorldId { get; set; }
    public WorldKind Kind { get; set; }
    public Guid? OwnerCharacterId { get; set; }
    public required string MapSpec { get; set; }
    public DateTimeOffset LoadedAt { get; set; }
}

public class RemovedMapDevice
{
    public Guid WorldId { get; set; }
    public long ItemCrc { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
}
