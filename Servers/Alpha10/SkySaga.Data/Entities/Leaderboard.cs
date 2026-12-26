namespace SkySaga.Data.Entities;

public enum LeaderboardKind
{
    Race,
    PvP,
    EndGame
}

public class Leaderboard
{
    public Guid Id { get; set; }
    public Guid WorldId { get; set; }
    public LeaderboardKind Kind { get; set; }
    public bool Published { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class LeaderboardEntry
{
    public Guid LeaderboardId { get; set; }
    public Guid CharacterId { get; set; }
    public int Score { get; set; }
    public DateTimeOffset ScoredAt { get; set; }
}
