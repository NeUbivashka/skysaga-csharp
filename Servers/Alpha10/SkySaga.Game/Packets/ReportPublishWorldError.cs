namespace SkySaga.Game.Packets;

public enum PublishWorldError : uint
{
    Generic,
    WorldInvalid,
    WorldNameProfane
}

public class ReportPublishWorldError : ISerializablePacket
{
    public PublishWorldError Error;

    public BitStream Serialize()
    {
        var bitStream = new BitStream();
        bitStream.WritePacketId(PacketId.ReportPublishWorldError);

        InventoryItemRef.WriteUInt32(bitStream, (uint)Error);

        return bitStream;
    }
}
