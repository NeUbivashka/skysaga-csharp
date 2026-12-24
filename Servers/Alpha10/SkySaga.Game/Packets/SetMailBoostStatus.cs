namespace SkySaga.Game.Packets;

public static class SetMailBoostStatus
{
    private const uint BoostStatusMax = 4;

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var mailId)) return false;
        if (!bitStream.ReadInt32(BoostStatusMax, out var status)) return false;

        Mailbox.SetBoost(connection, mailId, (MailBoostStatus)status);
        return true;
    }
}
