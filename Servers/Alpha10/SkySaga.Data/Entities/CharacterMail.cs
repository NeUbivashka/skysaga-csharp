namespace SkySaga.Data.Entities;

public class CharacterMail
{
    public Guid Id { get; set; }
    public Guid CharacterId { get; set; }
    public DateTimeOffset SentAt { get; set; }
    public required string Subject { get; set; }
    public required string Message { get; set; }
    public required string Sender { get; set; }
    public bool Localised { get; set; }
    public bool Read { get; set; }
    public bool AutoOpen { get; set; }
    public bool AutoDelete { get; set; }
    public short? RewardType { get; set; }
    public short BoostStatus { get; set; }
    public long BoostCost { get; set; }
    public bool ForceBoost { get; set; }
    public string? JobChallenge { get; set; }
    public Guid? IslandId { get; set; }
    public short RewardCount { get; set; }
    public short Slots { get; set; }
    public string Items { get; set; } = "[]";
}
