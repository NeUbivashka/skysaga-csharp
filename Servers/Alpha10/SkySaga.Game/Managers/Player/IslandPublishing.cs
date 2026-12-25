using System.Linq;
using SkySaga.Data.Entities;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.Player;

public enum PublishAction
{
    Publish,
    Republish,
    Unpublish
}

public enum IslandActivity
{
    PVP,
    Race,
    PhotoLandmark,
    PhotoPlayer
}

public static class IslandPublishing
{
    private const int MaxNameLength = 64;
    private const uint KickedUnpublished = 0;

    private static readonly TimeSpan KickTimeout = TimeSpan.FromSeconds(15);

    private static PlayerConnection? Online(Server server, Guid characterId)
        => server.Worlds.Loaded.SelectMany(world => world.Connections.GetAllConnections())
            .FirstOrDefault(connection => connection.CharacterId == characterId && connection.IsPlayerInitialized && !connection.HasLeftForAnotherWorld);

    public static void Request(PlayerConnection connection, Guid? island, PublishSettings settings, PublishAction action)
    {
        var info = connection.WorldManager.Info;

        if (!connection.IsPlayerInitialized || connection.CharacterId is not { } characterId || island != info.PublicId
            || !Enum.IsDefined(action) || !(action == PublishAction.Unpublish ? info.MayUnpublish(characterId) : info.MayPublish(characterId)))
        {
            Refuse(connection, PublishWorldError.WorldInvalid, $"{action} of {island} from {info.Kind} {info.Id} is not allowed");
            return;
        }

        if (action == PublishAction.Unpublish)
            Unpublish(connection, info);
        else
            Publish(connection, characterId, info, settings);
    }

    private static void Refuse(PlayerConnection connection, PublishWorldError error, string reason)
    {
        connection.Send(new ReportPublishWorldError { Error = error });
        Console.WriteLine($"[Publishing] {connection.CharacterName} refused: {reason}");
    }

    private static void Publish(PlayerConnection connection, Guid characterId, WorldInfo info, PublishSettings settings)
    {
        var name = settings.Name.Trim();

        if (name.Length is 0 or > MaxNameLength || name.Any(char.IsControl) || settings.Activity > (int)IslandActivity.PhotoPlayer)
        {
            Refuse(connection, PublishWorldError.WorldInvalid, $"bad settings (name of {name.Length} characters, activity {settings.Activity})");
            return;
        }

        settings = settings with { Name = name, Tags = [.. settings.Tags.Distinct()], Photos = PublishStore.PhotosOf(characterId, settings.Photos) };
        connection.WorldManager.SaveLogic();

        var (published, previous, first) = PublishStore.Publish(info.Id, settings);

        if (previous is { } old && !IsLoaded(connection.Server, old))
            PublishStore.DeleteOutdatedCopies(old);

        connection.WorldManager.ShowPublishing(published);
        ShowLastPublished(connection, characterId);

        Console.WriteLine($"[Publishing] {connection.CharacterName} published {info.Kind} {info.Id} as \"{name}\" ({(IslandActivity)settings.Activity}, "
            + $"{settings.Tags.Count} tags, {settings.Photos.Count} photos), copy {published.CopyId}, previous {previous?.ToString() ?? "none"}.");

        if (first && info.Kind == WorldKind.Island)
            Mailbox.SendReward(connection, IslandPublishingTable.Data.FirstPublishMail, islandId: info.Id);

        IslandRewardTrack.Refresh(connection);
        JobChallengeProgress.Published(connection, ((IslandActivity)settings.Activity).ToString());
    }

    private static void Unpublish(PlayerConnection connection, WorldInfo info)
    {
        if (PublishStore.Unpublish(info.PublicId) is not { } copy)
        {
            Refuse(connection, PublishWorldError.WorldInvalid, $"{info.PublicId} is not published");
            return;
        }

        foreach (var visitor in connection.Server.Worlds.Loaded.Where(world => world.Info.PublishedOf == info.PublicId)
            .SelectMany(world => world.Connections.GetAllConnections()).Where(visitor => !visitor.HasLeftForAnotherWorld).ToList())
        {
            visitor.ReturnHomeDueUtc = DateTime.UtcNow + KickTimeout;
            visitor.Send(new PlayerKicked { Reason = KickedUnpublished });
        }

        if (!IsLoaded(connection.Server, copy))
            PublishStore.DeleteOutdatedCopies(copy);

        connection.Server.Worlds.Loaded.FirstOrDefault(world => world.Info.Id == info.PublicId)?.Manager.ShowPublishing(PublishStore.Load(info.PublicId));
        IslandRewardTrack.Refresh(connection);
        Console.WriteLine($"[Publishing] {connection.CharacterName} unpublished {info.Kind} {info.PublicId}.");
    }

    private static bool IsLoaded(Server server, Guid worldId) => server.Worlds.Loaded.Any(world => world.Info.Id == worldId);

    public static bool KickConfirmed(PlayerConnection connection)
    {
        if (connection.ReturnHomeDueUtc is null || connection.CharacterId is not { } characterId)
            return true;

        connection.ReturnHomeDueUtc = null;
        return connection.HasLeftForAnotherWorld || WorldTravel.Request(connection, characterId, nameof(PlayerKicked), WorldStore.HomeIsland);
    }

    public static void Entered(PlayerConnection connection)
    {
        if (connection.CharacterId is not { } characterId)
            return;

        ShowLastPublished(connection, characterId);
        IslandRewardTrack.Refresh(connection);

        var info = connection.WorldManager.Info;

        if (info.PublishedOf is not { } island || info.IsOwnedBy(characterId))
            return;

        if (PublishStore.AddVisit(island, characterId, info.Kind == WorldKind.Island))
        {
            Console.WriteLine($"[Publishing] {connection.CharacterName} visits {island}, first time today.");
            Inform(connection.Server, info.OwnerCharacterId);
        }

        IslandEngagements.Entered(connection, characterId, island);
    }

    public static void GameplayStarted(PlayerConnection connection)
    {
        if (connection.CharacterId is { } characterId)
            Inform(connection.Server, characterId);
    }

    private static void Inform(Server server, Guid? ownerId)
    {
        if (ownerId is not { } owner || Online(server, owner) is not { HasEnteredGameplay: true } connection)
            return;

        var unseen = PublishStore.TakeUnseen(owner);

        if (unseen is { Visits: 0, Likes: 0 })
            return;

        Count(connection, owner, unseen);
        IslandRewardTrack.Refresh(connection);
    }

    public static void CountExisting(PlayerConnection connection)
    {
        if (connection.CharacterId is { } characterId)
            Count(connection, characterId, new UnseenIslandEvents(0, 0));
    }

    private static void Count(PlayerConnection connection, Guid owner, UnseenIslandEvents unseen)
    {
        var (visits, likes) = PublishStore.Totals(owner);
        JobChallengeProgress.IslandCount(connection, JobChallengeProgress.IslandVisits, unseen.Visits, visits);
        JobChallengeProgress.IslandCount(connection, JobChallengeProgress.IslandLikes, unseen.Likes, likes);
    }

    public static void Liked(PlayerConnection connection, Guid? island)
    {
        if (island is not { } id || connection.CharacterId is not { } characterId || connection.Server.Worlds.Find(id) is not { } world
            || !PublishStore.CountLike(id, characterId))
            return;

        Console.WriteLine($"[Publishing] {connection.CharacterName} likes {id}.");
        JobChallengeProgress.LikedIsland(connection, world.IsOwnedBy(characterId),
            world.OwnerCharacterId is { } owner && PublishStore.AreFriends(characterId, owner));

        Inform(connection.Server, world.OwnerCharacterId);
    }

    private static void ShowLastPublished(PlayerConnection connection, Guid characterId)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects)
            || PublishStore.OwnedBy(characterId).Where(island => island.CopyId is not null).MaxBy(island => island.PublishedAt) is not { } last)
            return;

        aspects.LastPublishedIslandUuid = last.WorldId;
        aspects.LastPublishedIslandTime = (ulong)last.PublishedAt.ToUnixTimeSeconds();
    }
}
