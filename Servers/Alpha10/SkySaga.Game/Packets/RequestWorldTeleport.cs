using SkySaga.Game.Database;

namespace SkySaga.Game.Packets;

public static class RequestWorldTeleport
{
    private const uint ReasonMax = 0x11;
    private const uint VersionMax = 3;

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var worldId)) return false;
        if (!bitStream.ReadFullWidthUInt32(out var triggeringEntityId)) return false;
        if (!bitStream.ReadInt32(ReasonMax, out var reason)) return false;
        if (!bitStream.ReadInt32(VersionMax, out var version)) return false;
        if (!bitStream.ReadInt32(1, out var rewardPromised)) return false;

        Console.WriteLine($"[Travel] {connection.CharacterName} asks for {worldId} (reason {reason}, version {version}, reward promised {rewardPromised})");

        return WorldTravel.Request(connection, triggeringEntityId, nameof(RequestWorldTeleport), characterId =>
        {
            if (worldId is not { } id)
                return null;

            if (version == 0)
                return connection.Server.Worlds.Find(id);

            if (PublishStore.Load(id)?.CopyId is not { } copy)
                return null;

            if (rewardPromised != 0)
                IslandEngagements.Promise(characterId, id);

            return connection.Server.Worlds.Find(copy);
        });
    }
}
