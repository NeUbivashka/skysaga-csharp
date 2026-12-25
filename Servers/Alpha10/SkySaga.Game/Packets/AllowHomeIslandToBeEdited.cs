using System.Linq;
using SkySaga.Game.Database;

namespace SkySaga.Game.Packets;

public static class AllowHomeIslandToBeEdited
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var island) || !bitStream.ReadInt32(1, out var allow))
            return false;

        if (connection.CharacterId is not { } owner || connection.Server.Worlds.Loaded.FirstOrDefault(w => w.Info.Id == island) is not { } world
            || world.Info.IsCopy || world.Info.OwnerCharacterId != owner)
            return true;

        Console.WriteLine($"[Build] {connection.CharacterName} {(allow == 1 ? "allows" : "forbids")} friends to build on {island}");

        foreach (var guest in world.Connections.GetAllConnections().Where(c => c.IsPlayerInitialized && c.CharacterId is not null && c.CharacterId != owner))
        {
            if (!guest.PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects))
                continue;

            var canBuild = WorldStore.CanBuild(world.Info, guest.CharacterId!.Value);

            aspects.CanEditMap = canBuild;
            aspects.CanCreateDevices = canBuild;
            aspects.CanDamageDevices = canBuild;

            Console.WriteLine($"[Build] {guest.CharacterName} can build on {world.Info.Id}: {canBuild}");
        }

        return true;
    }
}
