using System.Linq;

namespace SkySaga.Game.Packets;

public static class NPCShopSell
{
    private const float SellMultiplier = 0.25f;

    private const float CoinsPerFactionCoin = 60f;
    private const float MaximumFactionCoins = 100f;
    private const string Coins = "Coins";

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var entityId)) return false;
        if (!InventoryItemRef.TryDecode(bitStream, out var offered)) return false;
        if (!bitStream.ReadFullWidthUInt32(out var quantity)) return false;
        if (!bitStream.ReadInt32(byte.MaxValue, out var durabilityPercent)) return false;
        if (!bitStream.ReadInt32(byte.MaxValue, out var slot)) return false;

        var entityManager = connection.WorldManager.EntityManager;

        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            || !connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet)
            || slot >= inventory.InventoryEntityList.Count
            || !entityManager.TryGetEntity(inventory.InventoryEntityList[slot], out var item)
            || !item.TryGetComponent<InventoryItemComponent>(out var component)
            || component.InventorySlotData.Name is not uint crc
            || ItemTable.IndexOf(crc) != offered.Kind
            || connection.WorldManager.Info.HasTemporaryInventory
            || quantity == 0
            || quantity > component.InventorySlotData.Count)
        {
            Console.WriteLine($"[Sell] entity {entityId} slot {slot} {ItemTable.NameOf(offered.Kind)} x{quantity} rejected");
            return true;
        }

        if (ValueOf(crc, component.TeachItemCrc) is not var (value, currency))
        {
            Console.WriteLine($"[Sell] {ItemTable.NameOf(offered.Kind)} cannot be sold");
            return true;
        }

        var condition = item.TryGetComponent<ClientDurabilityComponent>(out var durability) && durability.DurabilityMax > 0
            ? (int)(durability.Durability / (float)durability.DurabilityMax * 100f) * 0.01f
            : 1f;
        var price = value * condition * DurabilityTable.QualityOf(crc) * SellMultiplier;

        if (currency != Coins && price / CoinsPerFactionCoin >= 1f)
            price = Math.Min(price / CoinsPerFactionCoin, MaximumFactionCoins);
        else
            currency = Coins;

        var paid = (int)MathF.Floor(price * quantity);

        if (InventoryItems.Take(connection, connection.PlayerEntity.Id, slot, (int)quantity) is null)
            return true;

        wallet.Add(Util.ComputeCrc32(currency), paid);
        JobChallengeProgress.Sold(connection, crc, (int)quantity);
        JobChallengeProgress.Earned(connection, "NPCShop", currency, paid);

        Console.WriteLine($"[Sell] {quantity} x {ItemTable.NameOf(offered.Kind)} at {condition:P0} for {paid} {currency} (entity {entityId}, client says {durabilityPercent}%)");
        return true;
    }

    private static (int Value, string Currency)? ValueOf(uint itemCrc, uint? teaches)
    {
        if (teaches is { } taught)
            return RecipeVariantTable.TryGet(taught, out var variant) && RecipeTable.TryGetByVariant(variant.WireIndex, out var recipe)
                ? (recipe.Value, recipe.TradeInCurrency)
                : (EmoteTable.ValueOf(taught) ?? Medals.ValueOf(taught)) is { } price ? (price, Coins) : null;

        return ItemValueTable.TryGet(itemCrc, out var value) && value.IsSellable ? (value.Value, Coins) : null;
    }
}
