namespace SkySaga.Game.Packets;

public static class BlueprintConstructionComplete
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var projectorId))
            return false;

        BlueprintConstruction.Complete(connection, projectorId);

        return true;
    }
}
