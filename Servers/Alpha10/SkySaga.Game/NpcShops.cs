using System.Linq;

namespace SkySaga.Game;

public static class NpcShops
{
    private static readonly Dictionary<string, string[]> Stock = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HUB_NPC_Trader"] = ["Wooden_Log", "Metal_Ore", "Cotton", "Pelt", "Bamboo", "Vine", "Bone_Fragment", "Wax", "CrystalGem"],
    };

    public static void Fill(Entity entity)
    {
        if (!Stock.TryGetValue(entity.Name, out var items) || !entity.TryGetComponent<ClientShopComponent>(out var shop))
            return;

        shop.ShopList =
        [
            new ClientShopComponent.Shop
            {
                Items = [.. items.Select(item => new ClientShopComponent.ShopItem
                {
                    Item = new ClientShopComponent.ItemStack(ItemRef(item), 1),
                    Costs = [new ClientShopComponent.ItemStack(ItemRef("Coins"), PriceOf(item))],
                })],
            },
        ];
    }

    public static InventoryItemRef ItemRef(string name)
        => new()
        {
            Kind = ItemTable.IndexOf(name),
            Amounts = MaterialTable.TryGet(Util.ComputeCrc32(name), out var materials) ? [.. materials] : [],
        };

    private static uint PriceOf(string item)
        => ItemValueTable.TryGet(Util.ComputeCrc32(item), out var value) ? (uint)Math.Max(value.Value, 1) : 1;
}
