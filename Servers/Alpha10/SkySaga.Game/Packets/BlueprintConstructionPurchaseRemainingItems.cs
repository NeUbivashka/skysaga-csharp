namespace SkySaga.Game.Packets;

public static class BlueprintConstructionPurchaseRemainingItems
{
    private const int MaxRow = 0x200;

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var projectorId) || !bitStream.ReadFullWidthUInt32(out _) || !bitStream.ReadInt32(MaxRow, out var row))
            return false;

        BlueprintConstruction.PurchaseRow(connection, projectorId, row);

        return true;
    }
}
