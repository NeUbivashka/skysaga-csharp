namespace SkySaga.Game.Packets;

public static class TakeMailAttachment
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var mailId)) return false;
        if (!bitStream.ReadClientUuid(out var itemId)) return false;

        Mailbox.ConfirmTaken(connection, mailId, itemId);
        return true;
    }
}
