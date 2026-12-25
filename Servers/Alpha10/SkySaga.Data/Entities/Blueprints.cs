namespace SkySaga.Data.Entities;

public enum BlueprintDraftState
{
    Open,
    Submitted,
    Destroyed
}

public class BlueprintDraft
{
    public Guid WorldId { get; set; }
    public Guid BlueprintId { get; set; }
    public BlueprintDraftState State { get; set; }
    public string Name { get; set; } = "";
    public Guid[] Photos { get; set; } = [];
    public long[] Tags { get; set; } = [];
    public bool AllowGenericProps { get; set; }
}

public class Blueprint
{
    public Guid Id { get; set; }
    public Guid? DraftWorldId { get; set; }
    public Guid CreatorId { get; set; }
    public string Name { get; set; } = "";
    public Guid[] Photos { get; set; } = [];
    public long[] Tags { get; set; } = [];
    public bool AllowGenericProps { get; set; }
    public int VoxelTypeCount { get; set; }
    public int VoxelCount { get; set; }
    public int PropTypeCount { get; set; }
    public int PropCount { get; set; }
    public int SizeX { get; set; }
    public int SizeY { get; set; }
    public int SizeZ { get; set; }
    public int OriginX { get; set; }
    public int OriginY { get; set; }
    public int OriginZ { get; set; }
    public int RetailCost { get; set; }
    public int SubmissionCost { get; set; }
    public int Commission { get; set; }
    public int Sales { get; set; }
    public int UnclaimedSales { get; set; }

    public const int SalesPerReward = 25;
    public bool Listed { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public byte[] Source { get; set; } = [];
}

public class BlueprintProjector
{
    public Guid Id { get; set; }
    public Guid BlueprintId { get; set; }
    public string Delivered { get; set; } = "[]";
    public DateTimeOffset CreatedAt { get; set; }
}

public class BlueprintLike
{
    public Guid BlueprintId { get; set; }
    public Guid CharacterId { get; set; }
    public DateTimeOffset LikedAt { get; set; }
}
