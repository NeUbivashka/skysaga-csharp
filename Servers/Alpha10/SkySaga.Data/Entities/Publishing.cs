namespace SkySaga.Data.Entities;

public class PublishedIsland
{
    public Guid WorldId { get; set; }
    public Guid? CopyId { get; set; }
    public string Name { get; set; } = "";
    public short Activity { get; set; }
    public long[] Tags { get; set; } = [];
    public Guid[] Photos { get; set; } = [];
    public int PublishId { get; set; }
    public DateTimeOffset FirstPublishedAt { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
    public int Promotions { get; set; }
    public int RewardStage { get; set; }
    public int RewardProgress { get; set; }
    public int UnseenVisits { get; set; }
    public int UnseenLikes { get; set; }
    public bool Featured { get; set; }
}

public class IslandVisit
{
    public Guid WorldId { get; set; }
    public Guid CharacterId { get; set; }
    public DateOnly Day { get; set; }
    public DateTimeOffset VisitedAt { get; set; }
}

public class IslandLike
{
    public Guid WorldId { get; set; }
    public Guid CharacterId { get; set; }
    public DateTimeOffset LikedAt { get; set; }
    public bool Liked { get; set; }
    public bool Counted { get; set; }
}

public class IslandFavourite
{
    public Guid CharacterId { get; set; }
    public Guid WorldId { get; set; }
    public DateTimeOffset AddedAt { get; set; }
}

public class IslandEngagement
{
    public Guid WorldId { get; set; }
    public Guid CharacterId { get; set; }
    public bool Rewarded { get; set; }
    public DateTimeOffset EngagedAt { get; set; }
}
