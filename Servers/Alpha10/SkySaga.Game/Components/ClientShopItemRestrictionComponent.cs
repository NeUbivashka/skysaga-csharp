using System.Linq;

namespace SkySaga.Game.Components;

public sealed record ShopItemRestriction(uint ShopItemCrc, ulong DeadLine, uint PremiumLimit, uint NonPremiumLimit, uint Amount);

public class ClientShopItemRestrictionComponent : Component
{
    private const uint ListEscape = 8;
    private const uint AmountMax = 0x7F;

    public List<ShopItemRestriction> ShopItemRestrictionList { get; set => SetIfChanged(ref field, value); } = [];

    public uint RefreshIndex { get; set; }

    public uint AmountOf(uint shopItemCrc) => ShopItemRestrictionList.Find(entry => entry.ShopItemCrc == shopItemCrc)?.Amount ?? 0;

    public void AddAmount(uint shopItemCrc, uint amount)
        => ShopItemRestrictionList = [.. ShopItemRestrictionList.Select(entry => entry.ShopItemCrc == shopItemCrc
            ? entry with { Amount = Math.Min(entry.Amount + amount, AmountMax) }
            : entry)];

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals(nameof(ShopItemRestrictionList), StringComparison.OrdinalIgnoreCase))
            return false;

        bitStream.WriteEscapedCount((uint)ShopItemRestrictionList.Count, ListEscape);

        foreach (var entry in ShopItemRestrictionList)
        {
            InventoryItemRef.WriteOptionalUInt32(bitStream, entry.ShopItemCrc);
            bitStream.WriteUInt64(entry.DeadLine);
            bitStream.WriteRanged(Math.Min(entry.PremiumLimit, AmountMax), AmountMax);
            bitStream.WriteRanged(Math.Min(entry.NonPremiumLimit, AmountMax), AmountMax);
            bitStream.WriteRanged(Math.Min(entry.Amount, AmountMax), AmountMax);
        }

        return true;
    }
}
