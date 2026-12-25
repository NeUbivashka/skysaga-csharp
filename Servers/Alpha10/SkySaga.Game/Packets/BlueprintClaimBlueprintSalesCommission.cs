namespace SkySaga.Game.Packets;

public static class BlueprintClaimBlueprintSalesCommission
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var blueprint) || !bitStream.ReadFullWidthUInt32(out _))
            return false;

        BlueprintShop.Claim(connection, blueprint);

        return true;
    }
}
