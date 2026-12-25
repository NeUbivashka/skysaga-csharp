using System.Linq;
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
    Guid? OwnerGuildId = null,
    Guid? PublishedOf = null,
    IReadOnlyList<Guid>? Participants = null)
{
    public bool IsIsland => Kind is WorldKind.Island or WorldKind.GuildIsland;

    public bool IsCopy => PublishedOf is not null;

    public bool IsStudio => Kind == WorldKind.BlueprintStudio;

    public bool IsMatch => Kind is WorldKind.BuildOff or WorldKind.TeamDeathmatch or WorldKind.CaptureTheFlag;

    public bool HasTemporaryInventory => IsStudio || IsMatch;

    public bool HasFreeCrafting => IsStudio || Kind == WorldKind.BuildOff;

    public bool HasSavedState => IsIsland || IsStudio;

    public bool IsPersistent => HasSavedState && !IsCopy;

    public Guid PublicId => PublishedOf ?? Id;

    public bool IsShared => Kind is WorldKind.Hub or WorldKind.Island or WorldKind.GuildIsland or WorldKind.BlueprintStudio;

    public Guid? OwnerId => OwnerGuildId ?? OwnerCharacterId;

    public GameMode GameMode => Kind switch
    {
        WorldKind.Island => GameMode.HomeIsland,
        WorldKind.GuildIsland => GameMode.GuildIsland,
        WorldKind.BlueprintStudio => GameMode.BlueprintStudio,
        WorldKind.Hub => GameMode.Social,
        WorldKind.BuildOff => GameMode.BuildOff,
        WorldKind.TeamDeathmatch => GameMode.TDM,
        WorldKind.CaptureTheFlag => GameMode.CTF,
        _ => GameMode.Adventure
    };

    public bool CanVisit(Guid characterId) => IsCopy || (Kind switch
    {
        WorldKind.Hub => true,
        WorldKind.Island or WorldKind.GuildIsland => Allows(VisitAccess, characterId),
        WorldKind.Adventure => OwnerCharacterId == characterId
            || OwnerCharacterId is { } owner && SkySaga.Game.Database.GroupStore.AreGrouped(owner, characterId),
        WorldKind.BlueprintStudio => OwnerCharacterId == characterId || SkySaga.Game.Database.WorldStore.FriendsCanBuild(this, characterId),
        WorldKind.BuildOff or WorldKind.TeamDeathmatch or WorldKind.CaptureTheFlag => Participants is not null && Participants.Contains(characterId),
        _ => OwnerCharacterId == characterId
    });

    public bool CanBuild(Guid characterId) => !IsCopy && (Kind switch
    {
        WorldKind.Hub or WorldKind.CharacterCreation => false,
        WorldKind.Island or WorldKind.GuildIsland => Allows(BuildAccess, characterId),
        WorldKind.BlueprintStudio => OwnerCharacterId == characterId,
        _ => true
    });

    public bool IsOwnedBy(Guid characterId)
        => characterId == OwnerCharacterId || OwnerGuildId is { } guild && SkySaga.Game.Database.GuildStore.IsMember(guild, characterId);

    public bool MayPublish(Guid characterId)
        => IsIsland && !IsCopy && IsLedBy(characterId);

    public bool MayUnpublish(Guid characterId) => IsIsland && IsLedBy(characterId);

    private bool IsLedBy(Guid characterId)
        => characterId == OwnerCharacterId || OwnerGuildId is { } guild && SkySaga.Game.Database.GuildStore.Load(guild)?.Leader == characterId;

    private bool Allows(WorldAccess access, Guid characterId)
        => characterId == OwnerCharacterId || access == WorldAccess.Everyone
            || access == WorldAccess.Guild && OwnerGuildId is { } guild && SkySaga.Game.Database.GuildStore.IsMember(guild, characterId);
}
