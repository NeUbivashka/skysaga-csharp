namespace SkySaga.Game.Packets;

public class BlueprintSourceDataRequested : ISerializablePacket
{
    public Guid? BlueprintUuid;
    public bool Success;
    public BlueprintSource Source = BlueprintSource.Empty;

    public BitStream Serialize()
    {
        var bitStream = new BitStream();
        bitStream.WritePacketId(PacketId.BlueprintSourceDataRequested);

        bitStream.WriteClientUuid(BlueprintUuid);
        bitStream.Write(Success);
        Source.Encode(bitStream);

        return bitStream;
    }
}
