using System.Linq;
using SkySaga.Data;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.Player;

public static class HomeIslands
{
    public static HomeIslandDeed? Of(uint mapSpecCrc)
        => MapSpecCatalog.For(TemplateStore.DataDirectory).HomeIslands.FirstOrDefault(deed => Util.ComputeCrc32(deed.Spec.Name) == mapSpecCrc);

    public static bool Create(PlayerConnection connection, uint mapSpecCrc)
    {
        if (connection.CharacterId is not { } characterId || Of(mapSpecCrc) is not { } deed)
        {
            Console.WriteLine($"[HomeIslands] No home island for deed 0x{mapSpecCrc:X8}.");
            return false;
        }

        var island = WorldStore.AddHomeIsland(characterId, deed);

        if (connection.PlayerEntity.TryGetComponent<ClientIslandRestrictionComponent>(out var islands))
            islands.HomeIslandCount = (uint)GuildStore.HomeIslandCount(characterId);

        connection.SendAfterSync(new ExtraHomeIslandCreated { IslandUuid = island });
        Console.WriteLine($"[HomeIslands] {connection.CharacterName} owns the new island {deed.Name} {island} ({deed.Spec.Name}).");
        return true;
    }
}
