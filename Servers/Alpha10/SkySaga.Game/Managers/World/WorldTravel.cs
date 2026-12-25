using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.World;

public static class WorldTravel
{
    public static bool Request(PlayerConnection connection, uint triggeringEntityId, string request, Func<Guid, WorldInfo?> destinationFor)
    {
        if (!connection.IsPlayerInitialized || connection.CharacterId is not { } characterId
            || triggeringEntityId != (uint)connection.PlayerEntity.Id && triggeringEntityId != (uint?)connection.WorldManager.Match?.EntityId)
        {
            Console.WriteLine($"[Travel] {request} from entity {triggeringEntityId} ignored: the connection has no player with that entity.");
            return true;
        }

        return Request(connection, characterId, request, destinationFor);
    }

    public static bool Request(PlayerConnection connection, Guid characterId, string request, Func<Guid, WorldInfo?> destinationFor)
    {
        if (connection.HasPendingWorldTravel) return true;

        var current = connection.WorldManager.Info;
        var destination = destinationFor(characterId);

        if (destination is null || !destination.CanVisit(characterId))
        {
            Console.WriteLine($"[Travel] {request}: {connection.CharacterName} may not go there from {current.Kind} {current.Id}.");
            return true;
        }

        if (destination.Id == current.Id)
            Console.WriteLine($"[Travel] {request}: {connection.CharacterName} is already in {current.Kind} {current.Id}; reloading it.");

        if (HasDepartureAnimation(current.Kind) && HasDepartureAnimation(destination.Kind)
            && connection.BeginAnimatedWorldTravel(characterId, destination))
            return true;

        Send(connection, characterId, destination);
        return true;
    }

    private static bool HasDepartureAnimation(SkySaga.Data.Entities.WorldKind kind)
        => kind is SkySaga.Data.Entities.WorldKind.Island or SkySaga.Data.Entities.WorldKind.GuildIsland or SkySaga.Data.Entities.WorldKind.Hub or SkySaga.Data.Entities.WorldKind.Adventure;

    public static void Send(PlayerConnection connection, Guid characterId, WorldInfo destination)
    {
        var world = connection.Server.Worlds.Open(destination);

        MysteryBoxes.Claim(connection);
        connection.SaveState();
        WorldStore.SetCurrentWorld(characterId, destination.Id);

        connection.HasLeftForAnotherWorld = true;
        Guilds.Travels(characterId);

        connection.Send(new TransferToServer
        {
            WorldUuid = destination.PublicId,
            ServerUuid = destination.Id,
            Host = connection.GameHost,
            Port = connection.Server.Port
        });

        connection.Send(new TeleportBegins { Spec = world.Manager.Definition.Spec });

        GameEvents.Record("player.travel", destination.Id, characterId,
            new { from = connection.WorldManager.Info.Kind.ToString(), to = destination.Kind.ToString() });

        Console.WriteLine($"[Travel] {connection.CharacterName} leaves {connection.WorldManager.Info.Kind} {connection.WorldManager.Info.Id} "
            + $"for {destination.Kind} {destination.Id} at {connection.GameHost}:{connection.Server.Port}.");
    }
}
