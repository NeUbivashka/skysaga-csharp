namespace SkySaga.Data.Entities;

public class Guild
{
    public Guid Id { get; set; }
    public Guid LeaderId { get; set; }
    public required string Name { get; set; }
    public required string Tag { get; set; }
    public string Description { get; set; } = "";
    public int MemberLimit { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<GuildMember> Members { get; set; } = [];
    public List<GuildInvite> Invites { get; set; } = [];
}

public class GuildMember
{
    public Guid CharacterId { get; set; }
    public Guid GuildId { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
    public Character? Character { get; set; }
}

public class GuildInvite
{
    public Guid Id { get; set; }
    public Guid GuildId { get; set; }
    public Guid InviterId { get; set; }
    public Guid RecipientId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
