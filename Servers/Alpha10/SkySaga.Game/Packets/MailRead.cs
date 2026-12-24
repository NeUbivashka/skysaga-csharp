namespace SkySaga.Game.Packets;

public static class MailRead
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var mailId)) return false;

        Mailbox.MarkRead(connection, mailId);
        return true;
    }
}
