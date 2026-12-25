namespace SkySaga.Game.Packets;

public static class BlueprintConstructionConsumeDroppedItems
{
    private const int MaxRow = 0x200;
    private const int MaxSlot = 0xF9;

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var projectorId) || !bitStream.ReadFullWidthUInt32(out var inventoryId) || !bitStream.ReadInt32(MaxSlot, out var slot)
            || !bitStream.ReadItemAmount(out var amount) || !bitStream.ReadInt32(MaxRow, out var row))
            return false;

        BlueprintConstruction.Consume(connection, projectorId, inventoryId, slot, amount, row);

        return true;
    }
}
