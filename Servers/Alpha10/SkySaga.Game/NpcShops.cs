using System.Linq;
using SkySaga.Data;
using SkySaga.Game.Database;
using SkySaga.Game.Managers.Player;

namespace SkySaga.Game;

public static class NpcShops
{
    private const string GuildIslandShop = "HUB_NPC_GuildShop";
    private const string HomeIslandShop = "HUB_NPC_IslandDeedShop";

    public static void Fill(Entity entity)
    {
        if (!entity.TryGetComponent<ClientShopComponent>(out var shop))
            return;

        var now = DateTime.UtcNow;
        var islands = MapSpecCatalog.For(TemplateStore.DataDirectory);
        var stock = entity.Name.Equals(GuildIslandShop, StringComparison.OrdinalIgnoreCase) ? Deeds(TeacherItems.GuildIslandDeed, islands.GuildIslands, now)
            : entity.Name.Equals(HomeIslandShop, StringComparison.OrdinalIgnoreCase) ? Deeds(TeacherItems.HomeIslandDeed, islands.HomeIslands.Select(deed => deed.Spec), now)
            : ShopTable.Create(entity.Name, now);

        shop.RefreshIndex = JobChallenges.RefreshIndex(now);

        if (stock is { Items.Count: > 0 })
            shop.ShopList = [stock];
    }

    public static void FillPlayer(ClientShopComponent shop)
    {
        var now = DateTime.UtcNow;

        shop.RefreshIndex = JobChallenges.RefreshIndex(now);
        shop.ShopList = [ShopTable.Create(ShopTable.GlobalShop, now) ?? new(), ShopTable.Create(ShopTable.PlayerShop, now) ?? new()];
    }

    public static void RefreshIfDue(Entity entity, uint today)
    {
        if (!entity.TryGetComponent<ClientShopComponent>(out var shop) || shop.ShopList.Count == 0 || shop.RefreshIndex == today)
            return;

        if (entity.Name.Equals("Player", StringComparison.OrdinalIgnoreCase))
            FillPlayer(shop);
        else
            Fill(entity);
    }

    private static ClientShopComponent.Shop Deeds(string item, IEnumerable<MapSpecInfo> specs, DateTime now)
        => new() { Items = [.. specs.Select(spec => IslandDeed(item, spec))], Timestamp = ShopTable.NextRefresh(now) };

    private static ClientShopComponent.ShopItem IslandDeed(string item, MapSpecInfo spec)
    {
        var deed = ItemRef(item);
        deed.TeachItemCrc = Util.ComputeCrc32(spec.Name);

        return new()
        {
            Item = new ClientShopComponent.ItemStack(deed, 1),
            Costs = [new ClientShopComponent.ItemStack(ItemRef("Coins"), (uint)spec.TotalValue)],
        };
    }

    public static InventoryItemRef ItemRef(string name)
        => new()
        {
            Kind = ItemTable.IndexOf(name),
            Amounts = MaterialTable.TryGet(Util.ComputeCrc32(name), out var materials) ? [.. materials] : [],
            TeachItemCrc = ItemEntityTable.TryGet(Util.ComputeCrc32(name), out var own) ? own.TeachItemCrc : null,
        };
}
