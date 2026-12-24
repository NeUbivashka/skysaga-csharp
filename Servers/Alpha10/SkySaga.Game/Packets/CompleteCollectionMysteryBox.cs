namespace SkySaga.Game.Packets;

public static class CompleteCollectionMysteryBox
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var boxEntityId)) return false;

        MysteryBoxes.Collect(connection, (int)boxEntityId);
        return true;
    }
}
