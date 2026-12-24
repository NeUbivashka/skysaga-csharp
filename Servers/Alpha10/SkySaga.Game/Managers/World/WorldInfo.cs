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
    MapSpec? Spec = null)
{
    public bool IsPersistent => Kind == WorldKind.Island;

    public bool IsShared => Kind is WorldKind.Hub or WorldKind.Island;

    public GameMode GameMode => Kind switch
    {
        WorldKind.Island => GameMode.HomeIsland,
        WorldKind.Hub => GameMode.Social,
        _ => GameMode.Adventure
    };

    public bool CanVisit(Guid characterId) => Kind switch
    {
        WorldKind.Hub => true,
        WorldKind.Island => Allows(VisitAccess, characterId),
        WorldKind.Adventure => OwnerCharacterId == characterId
            || OwnerCharacterId is { } owner && SkySaga.Game.Database.GroupStore.AreGrouped(owner, characterId),
        _ => OwnerCharacterId == characterId
    };

    public bool CanBuild(Guid characterId) => Kind switch
    {
        WorldKind.Hub or WorldKind.CharacterCreation => false,
        WorldKind.Island => Allows(BuildAccess, characterId),
        _ => true
    };

    private bool Allows(WorldAccess access, Guid characterId)
        => characterId == OwnerCharacterId || access == WorldAccess.Everyone;
}
