namespace SkySaga.Game.Packets;

public static class DeleteMail
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var mailId)) return false;

        Mailbox.Delete(connection, mailId);
        return true;
    }
}
