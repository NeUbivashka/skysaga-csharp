namespace SkySaga.Game.Packets;

public static class LogicNetworkAlphaNumericChange
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var entityId))
            return false;

        if (!bitStream.ReadBit())
            return true;

        if (!bitStream.ReadFullWidthUInt32(out var nodeCrc))
            return false;

        connection.WorldManager.Logic.SetLetter(connection, (int)entityId, nodeCrc);
        return true;
    }
}
