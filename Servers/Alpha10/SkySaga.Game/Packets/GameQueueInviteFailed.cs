namespace SkySaga.Game.Packets;

public class GameQueueInviteFailed : ISerializablePacket
{
    public GameQueueInviteStatus Invite = GameQueueInviteStatus.None;

    public BitStream Serialize()
    {
        var bitStream = new BitStream();
        bitStream.WritePacketId(PacketId.GameQueueInviteFailed);

        Invite.Encode(bitStream);

        return bitStream;
    }
}
