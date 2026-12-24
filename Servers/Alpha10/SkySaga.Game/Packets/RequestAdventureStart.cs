using SkySaga.Data.Entities;
using SkySaga.Game.Database;

namespace SkySaga.Game.Packets;

public static class RequestAdventureStart
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!MapSpec.TryDecode(bitStream, out var spec)) return false;
        if (!bitStream.ReadFullWidthUInt32(out var entityId)) return false;
        if (!bitStream.ReadInt32(1, out var flag)) return false;

        Console.WriteLine($"[Travel] {connection.CharacterName} asks to start an adventure {spec} (entity {entityId}, flag {flag})");

        if (!connection.IsPlayerInitialized || connection.CharacterId is not { } characterId)
            return true;

        if (connection.HasPendingWorldTravel)
            return true;

        if (!AdventureCosts.TryPay(connection, AdventureRotation.CostOf(spec.Searchable[2]) ?? spec.NonSearchableIndex))
        {
            Console.WriteLine($"[Travel] {connection.CharacterName} cannot pay for the adventure.");
            return true;
        }

        GameEvents.Record("adventure.start", connection.WorldManager.Info.Id, characterId,
            new { adventure = AdventureRotation.NameOf(spec.Searchable[2]) ?? spec.Searchable[2].ToString(), difficulty = spec.Searchable[3] });

        return WorldTravel.Request(connection, characterId, nameof(RequestAdventureStart),
            owner => WorldStore.Instance(WorldKind.Adventure, owner, spec));
    }
}
