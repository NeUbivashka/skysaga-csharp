using System.Linq;
using SkySaga.Data;
using SkySaga.Game.Database;

namespace SkySaga.Game;

public static class NpcShops
{
    private static readonly Dictionary<string, string[]> Stock = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HUB_NPC_Trader"] = ["Wooden_Log", "Metal_Ore", "Cotton", "Pelt", "Bamboo", "Vine", "Bone_Fragment", "Wax", "CrystalGem"],
    };

    private const string MysteryBoxShop = "HUB_NPC_MysteryBoxShop";
    private const int CoinsPerMark = 60;
    private const string GuildIslandShop = "HUB_NPC_GuildShop";

    private static readonly string[] MysteryBoxStock =
    [
        "MysteryBox_Wood", "MysteryBox_Stone", "MysteryBox_Metal", "MysteryBox_Fabric", "MysteryBox_Leather",
        "MysteryBox_Ichor", "MysteryBox_Resources", "MysteryBox_AnimalSpawner",
        "MysteryBox_Settler_Gear_1", "MysteryBox_Settler_Gear_2", "MysteryBox_Settler_Gear_3",
        "MysteryBox_Forest_Uncommon_Gear", "MysteryBox_Desert_Uncommon_Gear", "MysteryBox_Jungle_Uncommon_Gear", "MysteryBox_Arctic_Uncommon_Gear",
        "MysteryBox_Forest_Rare_Gear", "MysteryBox_Desert_Rare_Gear", "MysteryBox_Jungle_Rare_Gear", "MysteryBox_Arctic_Rare_Gear",
        "MysteryBox_Forest_4_Master", "MysteryBox_Desert_4_Master", "MysteryBox_Jungle_4_Master", "MysteryBox_Arctic_4_Master",
    ];

    public static void Fill(Entity entity)
    {
        if (!entity.TryGetComponent<ClientShopComponent>(out var shop))
            return;

        List<ClientShopComponent.ShopItem> items = entity.Name.Equals(GuildIslandShop, StringComparison.OrdinalIgnoreCase)
            ? [.. MapSpecCatalog.For(TemplateStore.DataDirectory).GuildIslands.Select(IslandDeed)]
            : entity.Name.Equals(MysteryBoxShop, StringComparison.OrdinalIgnoreCase)
            ? [.. MysteryBoxStock.Select(item => ShopItem(item, "CrafterCurrency", MarksFor(item)))]
            : Stock.TryGetValue(entity.Name, out var stock) ? [.. stock.Select(item => ShopItem(item, "Coins", PriceOf(item)))] : [];

        if (items.Count > 0)
            shop.ShopList = [new ClientShopComponent.Shop { Items = items }];
    }

    private static ClientShopComponent.ShopItem ShopItem(string item, string currency, uint price) => new()
    {
        Item = new ClientShopComponent.ItemStack(ItemRef(item), 1),
        Costs = [new ClientShopComponent.ItemStack(ItemRef(currency), price)],
    };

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

    private static uint MarksFor(string box)
        => MysteryBoxTable.TryGet(Util.ComputeCrc32(box), out var info) ? (uint)Math.Max(info.TotalValue / CoinsPerMark, 1) : 1;

    public static InventoryItemRef ItemRef(string name)
        => new()
        {
            Kind = ItemTable.IndexOf(name),
            Amounts = MaterialTable.TryGet(Util.ComputeCrc32(name), out var materials) ? [.. materials] : [],
            TeachItemCrc = ItemEntityTable.TryGet(Util.ComputeCrc32(name), out var own) ? own.TeachItemCrc : null,
        };

    private static uint PriceOf(string item)
        => ItemValueTable.TryGet(Util.ComputeCrc32(item), out var value) ? (uint)Math.Max(value.Value, 1) : 1;
}
