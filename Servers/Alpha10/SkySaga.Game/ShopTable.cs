using System.Linq;
using System.Text.Json;
using SkySaga.Game.Managers.Player;

namespace SkySaga.Game;

public static class ShopTable
{
    public const string GlobalShop = "GlobalShop";
    public const string PlayerShop = "Player";

    private const uint ExpensiveCoins = 1000;

    private static readonly uint Coins = Util.ComputeCrc32("Coins");

    private sealed record CostInfo(string Item, uint Quantity, bool AnyMaterial = false);

    private sealed record ItemInfo(string Item, List<CostInfo> Costs, uint Quantity = 1, string? Teach = null, List<string>? Materials = null,
        List<CostInfo>? Alternate = null, uint Limit = 0, uint PremiumLimit = 0);

    private sealed record ShopInfo(List<ItemInfo>? Items, List<ItemInfo>? Pool, int Pick = 0, int Promoted = 0, byte SalePercent = 0);

    public readonly record struct Limit(uint ItemCrc, uint Normal, uint Premium);

    private static readonly Lazy<Dictionary<string, ShopInfo>> Shops = new(Load);

    private static readonly Lazy<List<Limit>> LimitList = new(() => [.. Shops.Value
        .SelectMany(shop => (shop.Value.Items ?? []).Concat(shop.Value.Pool ?? []).Where(item => item.Limit > 0)
            .Select(item => new Limit(IdOf(shop.Key, item), item.Limit, item.PremiumLimit)))]);

    public static IReadOnlyList<Limit> Limits => LimitList.Value;

    private static Dictionary<string, ShopInfo> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "Shops.json");

        if (!File.Exists(path))
        {
            Console.WriteLine($"[ShopTable] {path} is missing: the shops are empty.");
            return [];
        }

        var shops = JsonSerializer.Deserialize<Dictionary<string, ShopInfo>>(File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];

        foreach (var name in shops.Values.SelectMany(shop => (shop.Items ?? []).Concat(shop.Pool ?? [])).Select(item => item.Item).Distinct())
            if (ItemTable.IndexOf(name) == 0)
                Console.WriteLine($"[ShopTable] unknown item {name}");

        return new(shops, StringComparer.OrdinalIgnoreCase);
    }

    public static ClientShopComponent.Shop? Create(string name, DateTime utcNow)
    {
        if (!Shops.Value.TryGetValue(name, out var shop))
            return null;

        List<ClientShopComponent.ShopItem> items = [];

        if (shop.Pool is { Count: > 0 } pool && shop.Pick > 0)
        {
            var random = new Random(unchecked((int)(Util.ComputeCrc32(name) + JobChallenges.RefreshIndex(utcNow) * 7919)));
            List<ItemInfo> offers = [.. pool];

            for (var i = 0; i < shop.Pick && offers.Count > 0; i++)
            {
                var index = random.Next(offers.Count);
                var promoted = i < shop.Promoted;
                items.Add(ToShopItem(name, offers[index], promoted, promoted ? shop.SalePercent : (byte)0));
                offers.RemoveAt(index);
            }
        }

        items.AddRange((shop.Items ?? []).Select(item => ToShopItem(name, item, false, 0)));

        return new ClientShopComponent.Shop
        {
            Items = items,
            Timestamp = NextRefresh(utcNow)
        };
    }

    public static ulong NextRefresh(DateTime utcNow)
        => RakNet.RakNet.GetTime() + (ulong)(utcNow.Date.AddDays(1) - utcNow).TotalMilliseconds;

    private static uint IdOf(string shop, ItemInfo item) => Util.ComputeCrc32($"{shop}/{item.Item}/{item.Teach}");

    private static ClientShopComponent.ShopItem ToShopItem(string shop, ItemInfo info, bool promoted, byte salePercent)
    {
        var item = NpcShops.ItemRef(info.Item);

        if (info.Materials is not null)
            item.Amounts = [.. info.Materials.Select(material => (uint?)Util.ComputeCrc32(material))];

        if (info.Teach is not null)
            item.TeachItemCrc = Util.ComputeCrc32(info.Teach);

        var fullCosts = info.Costs.Select(cost => ToStack(cost, 0)).ToList();
        var costs = salePercent > 0 ? [.. info.Costs.Select(cost => ToStack(cost, salePercent))] : fullCosts;

        return new ClientShopComponent.ShopItem
        {
            Id = info.Limit > 0 ? IdOf(shop, info) : null,
            Item = new ClientShopComponent.ItemStack(item, info.Quantity),
            Costs = costs,
            AlternateCosts = [.. (info.Alternate ?? []).Select(cost => ToStack(cost, salePercent))],
            PreSaleCosts = salePercent > 0 ? fullCosts : [],
            SalePercent = salePercent,
            IsExpensive = costs.Any(cost => Util.ComputeCrc32(ItemTable.NameOf(cost.Item.Kind)) == Coins && cost.Quantity >= ExpensiveCoins),
            IsPromoted = promoted
        };
    }

    private static ClientShopComponent.ItemStack ToStack(CostInfo cost, byte salePercent)
    {
        var item = NpcShops.ItemRef(cost.Item);

        if (cost.AnyMaterial)
            item.Amounts = [];

        return new ClientShopComponent.ItemStack(item, Math.Max(cost.Quantity * (100u - salePercent) / 100, 1));
    }
}
