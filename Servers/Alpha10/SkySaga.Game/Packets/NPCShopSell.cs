using System.Linq;

namespace SkySaga.Game.Packets;

public static class NPCShopSell
{
    private const float SellMultiplier = 0.25f;

    private static readonly uint Coins = Util.ComputeCrc32("Coins");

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

        if (!ItemValueTable.TryGet(crc, out var value) || !value.IsSellable)
        {
            Console.WriteLine($"[Sell] {ItemTable.NameOf(offered.Kind)} cannot be sold");
            return true;
        }

        var condition = item.TryGetComponent<ClientDurabilityComponent>(out var durability) && durability.DurabilityMax > 0
            ? (int)(durability.Durability / (float)durability.DurabilityMax * 100f) * 0.01f
            : 1f;
        var price = value.Value * condition * DurabilityTable.QualityOf(crc) * SellMultiplier;
        var coins = (int)MathF.Round(price * quantity, MidpointRounding.ToEven);

        if (InventoryItems.Take(connection, connection.PlayerEntity.Id, slot, (int)quantity) is null)
            return true;

        wallet.Add(Coins, coins);
        JobChallengeProgress.Sold(connection, crc, (int)quantity);
        JobChallengeProgress.Earned(connection, "NPCShop", "Coins", coins);

        Console.WriteLine($"[Sell] {quantity} x {ItemTable.NameOf(offered.Kind)} at {condition:P0} for {coins} coins (entity {entityId}, client says {durabilityPercent}%)");
        return true;
    }
}
