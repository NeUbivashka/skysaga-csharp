using SkySaga.Data.Entities;

namespace SkySaga.Game.Managers.World;

public sealed record WorldInfo(
    Guid Id,
    WorldKind Kind,
    string Template,
    string? TemplateVersion,
    uint Seed,
    Guid? OwnerCharacterId,
    string? OwnerName,
    WorldAccess VisitAccess,
    WorldAccess BuildAccess,
    MapSpec? Spec = null,
    Guid? OwnerGuildId = null)
{
    public bool IsPersistent => Kind is WorldKind.Island or WorldKind.GuildIsland;

    public bool IsShared => Kind is WorldKind.Hub or WorldKind.Island or WorldKind.GuildIsland;

    public Guid? OwnerId => OwnerGuildId ?? OwnerCharacterId;

    public GameMode GameMode => Kind switch
    {
        WorldKind.Island => GameMode.HomeIsland,
        WorldKind.GuildIsland => GameMode.GuildIsland,
        WorldKind.Hub => GameMode.Social,
        _ => GameMode.Adventure
    };

    public bool CanVisit(Guid characterId) => Kind switch
    {
        WorldKind.Hub => true,
        WorldKind.Island or WorldKind.GuildIsland => Allows(VisitAccess, characterId),
        WorldKind.Adventure => OwnerCharacterId == characterId
            || OwnerCharacterId is { } owner && SkySaga.Game.Database.GroupStore.AreGrouped(owner, characterId),
        _ => OwnerCharacterId == characterId
    };

    public bool CanBuild(Guid characterId) => Kind switch
    {
        WorldKind.Hub or WorldKind.CharacterCreation => false,
        WorldKind.Island or WorldKind.GuildIsland => Allows(BuildAccess, characterId),
        _ => true
    };

    private bool Allows(WorldAccess access, Guid characterId)
        => characterId == OwnerCharacterId || access == WorldAccess.Everyone
            || access == WorldAccess.Guild && OwnerGuildId is { } guild && SkySaga.Game.Database.GuildStore.IsMember(guild, characterId);
}
