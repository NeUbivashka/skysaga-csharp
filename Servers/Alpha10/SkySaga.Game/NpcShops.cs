using System.Linq;
using SkySaga.Data;
using SkySaga.Game.Database;
using SkySaga.Game.Managers.Player;

namespace SkySaga.Game;

public static class NpcShops
{
    private const string GuildIslandShop = "HUB_NPC_GuildShop";

    public static void Fill(Entity entity)
    {
        if (!entity.TryGetComponent<ClientShopComponent>(out var shop))
            return;

        var now = DateTime.UtcNow;
        var stock = entity.Name.Equals(GuildIslandShop, StringComparison.OrdinalIgnoreCase)
            ? new ClientShopComponent.Shop
            {
                Items = [.. MapSpecCatalog.For(TemplateStore.DataDirectory).GuildIslands.Select(IslandDeed)],
                Timestamp = ShopTable.NextRefresh(now)
            }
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

    private static ClientShopComponent.ShopItem IslandDeed(MapSpecInfo spec)
    {
        var deed = ItemRef(TeacherItems.IslandDeed);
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
