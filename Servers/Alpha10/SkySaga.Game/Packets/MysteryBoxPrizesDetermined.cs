namespace SkySaga.Game.Packets;

public class MysteryBoxPrizesDetermined : ISerializablePacket
{
    private const uint PrizeListEscape = 8;
    private const uint DelayMax = 0x3C00;
    private const uint DelayUnitsPerSecond = 256;

    public int BoxEntityId;
    public List<MysteryBoxPrize> Prizes = [];
    public uint DelayMilliseconds;
    public int OpenerEntityId;

    public BitStream Serialize()
    {
        var bitStream = new BitStream();
        bitStream.WritePacketId(PacketId.MysteryBoxPrizesDetermined);

        InventoryItemRef.WriteUInt32(bitStream, (uint)BoxEntityId);
        bitStream.WriteEscapedCount((uint)Prizes.Count, PrizeListEscape);

        foreach (var prize in Prizes)
            prize.Encode(bitStream);

        bitStream.WriteRanged(Math.Min(DelayMilliseconds * DelayUnitsPerSecond / 1000, DelayMax), DelayMax);
        InventoryItemRef.WriteUInt32(bitStream, (uint)OpenerEntityId);

        return bitStream;
    }
}
