namespace SkySaga.Game.Packets;

public static class BlueprintConstructionCompleteWithHardCurrency
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var projectorId) || !bitStream.ReadFullWidthUInt32(out _))
            return false;

        BlueprintConstruction.CompleteWithHardCurrency(connection, projectorId);

        return true;
    }
}
