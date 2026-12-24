namespace SkySaga.Game.Packets;

public static class StartOpeningMysteryBox
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var boxEntityId)) return false;

        MysteryBoxes.Open(connection, (int)boxEntityId);
        return true;
    }
}
