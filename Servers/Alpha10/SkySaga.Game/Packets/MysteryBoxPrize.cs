namespace SkySaga.Game.Packets;

public class MysteryBoxPrize
{
    private const uint CrcListEscape = 8;

    public InventoryItemRef Item = new();
    public uint Quantity;
    public byte Percent = 100;
    public List<uint?> Crcs = [];

    public void Encode(BitStream bitStream)
    {
        Item.Encode(bitStream);
        InventoryItemRef.WriteUInt32(bitStream, Quantity);
        bitStream.WriteBits([Percent], 8, true);
        bitStream.WriteEscapedCount((uint)Crcs.Count, CrcListEscape);

        foreach (var crc in Crcs)
            InventoryItemRef.WriteOptionalUInt32(bitStream, crc);
    }
}
