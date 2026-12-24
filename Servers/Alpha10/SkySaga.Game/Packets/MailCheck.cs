namespace SkySaga.Game.Packets;

public static class MailCheck
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        Mailbox.Check(connection);
        return true;
    }
}
