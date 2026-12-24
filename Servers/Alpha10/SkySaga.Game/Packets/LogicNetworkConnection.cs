namespace SkySaga.Game.Packets;

public class LogicNetworkConnection
{
    private const uint PinMax = 0x10;

    public uint OutputId;
    public uint SourceEntityId;
    public uint OutputPin;
    public uint TargetEntityId;
    public uint InputPin;
    public uint? Material;

    public void Encode(BitStream bitStream)
    {
        InventoryItemRef.WriteUInt32(bitStream, OutputId);
        InventoryItemRef.WriteUInt32(bitStream, SourceEntityId);

        bitStream.WriteRanged(Math.Min(OutputPin, PinMax), PinMax);

        InventoryItemRef.WriteUInt32(bitStream, TargetEntityId);

        bitStream.WriteRanged(Math.Min(InputPin, PinMax), PinMax);

        InventoryItemRef.WriteOptionalUInt32(bitStream, Material);
    }

    public static bool TryDecode(BitStream bitStream, out LogicNetworkConnection result)
    {
        result = new LogicNetworkConnection();

        if (!bitStream.ReadFullWidthUInt32(out result.OutputId)
            || !bitStream.ReadFullWidthUInt32(out result.SourceEntityId)
            || !bitStream.ReadInt32(PinMax, out var outputPin)
            || !bitStream.ReadFullWidthUInt32(out result.TargetEntityId)
            || !bitStream.ReadInt32(PinMax, out var inputPin))
            return false;

        result.OutputPin = (uint)outputPin;
        result.InputPin = (uint)inputPin;

        if (bitStream.ReadBit())
        {
            if (!bitStream.ReadFullWidthUInt32(out var material))
                return false;

            result.Material = material;
        }

        return true;
    }
}
