namespace SkySaga.Data.Entities;

public class PlayerGroup
{
    public Guid Id { get; set; }
    public Guid LeaderId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<PlayerGroupMember> Members { get; set; } = [];
    public List<PlayerGroupInvite> Invites { get; set; } = [];
}

public class PlayerGroupMember
{
    public Guid CharacterId { get; set; }
    public Guid GroupId { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
    public Character? Character { get; set; }
}

public class PlayerGroupInvite
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public Guid RecipientId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
