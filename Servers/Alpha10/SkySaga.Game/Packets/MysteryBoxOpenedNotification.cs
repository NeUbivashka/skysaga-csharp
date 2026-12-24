namespace SkySaga.Game.Packets;

public class MysteryBoxOpenedNotification : ISerializablePacket
{
    public int BoxEntityId;
    public int OpenerEntityId;
    public string? PlayerName;
    public MysteryBoxPrize Prize = new();

    public BitStream Serialize()
    {
        var bitStream = new BitStream();
        bitStream.WritePacketId(PacketId.MysteryBoxOpenedNotification);

        InventoryItemRef.WriteUInt32(bitStream, (uint)BoxEntityId);
        InventoryItemRef.WriteUInt32(bitStream, (uint)OpenerEntityId);
        bitStream.WriteString(PlayerName);
        Prize.Encode(bitStream);

        return bitStream;
    }
}
