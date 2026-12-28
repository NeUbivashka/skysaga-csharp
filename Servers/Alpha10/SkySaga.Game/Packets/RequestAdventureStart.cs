using SkySaga.Data.Entities;
using SkySaga.Game.Database;

namespace SkySaga.Game.Packets;

public static class RequestAdventureStart
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!MapSpec.TryDecode(bitStream, out var requested)) return false;
        if (!bitStream.ReadFullWidthUInt32(out var entityId)) return false;
        if (!bitStream.ReadInt32(1, out var flag)) return false;

        Console.WriteLine($"[Travel] {connection.CharacterName} asks to start an adventure {requested} (entity {entityId}, flag {flag})");

        if (!connection.IsPlayerInitialized || connection.CharacterId is not { } characterId)
            return true;

        if (connection.HasPendingWorldTravel)
            return true;

        if (AdventureRotation.Offered(requested) is not { } spec)
        {
            Console.WriteLine($"[Travel] {connection.CharacterName} asked for an adventure that is not on offer.");
            return true;
        }

        if (!AdventureCosts.TryPay(connection, spec.NonSearchableIndex))
        {
            Console.WriteLine($"[Travel] {connection.CharacterName} cannot pay for the adventure.");
            return true;
        }

        GameEvents.Record("adventure.start", connection.WorldManager.Info.Id, characterId,
            new { adventure = Managers.World.MapSettings.AdventureOf(spec) ?? spec.Searchable[2].ToString(), difficulty = spec.Searchable[3] });

        return WorldTravel.Request(connection, characterId, nameof(RequestAdventureStart),
            owner => WorldStore.Instance(WorldKind.Adventure, owner, spec));
    }
}
