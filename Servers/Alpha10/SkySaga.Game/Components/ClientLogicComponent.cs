namespace SkySaga.Game.Components;

public readonly record struct LogicWire(uint OutputId, uint SourceNodeId, byte OutputPin, byte InputPin, uint? Material);

public class ClientLogicComponent : Component
{
    public const uint NoNode = uint.MaxValue;

    private const uint OutputCountEscape = 8;
    private const uint WireCountEscape = 0x400;

    public uint NodeId { get; set => SetIfChanged(ref field, value); } = NoNode;

    public int NodeType { get; set; }

    public int NumInputPins { get; set; }

    public int NumOutputPins { get; set; }

    public bool IsInventoryLogicStore { get; set; }

    public float PulseTime { get; set; }

    public List<uint> OutputBlockIds { get; set => SetIfChanged(ref field, value); } = [];

    public List<LogicWire> InputConnectionList { get; set => SetIfChanged(ref field, value); } = [];

    public bool HasOutputConnection { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "nodeid":
                bitStream.WriteFullWidthUInt32(NodeId);
                return true;

            case "outputblockids":
                bitStream.WriteEscapedCount((uint)OutputBlockIds.Count, OutputCountEscape);

                foreach (var id in OutputBlockIds)
                    bitStream.WriteFullWidthUInt32(id);

                return true;

            case "inputconnectionlist":
                bitStream.WriteEscapedCount((uint)InputConnectionList.Count, WireCountEscape);

                foreach (var wire in InputConnectionList)
                {
                    bitStream.WriteFullWidthUInt32(wire.OutputId);
                    bitStream.WriteFullWidthUInt32(wire.SourceNodeId);
                    bitStream.Write(wire.OutputPin);
                    bitStream.Write(wire.InputPin);
                    InventoryItemRef.WriteOptionalUInt32(bitStream, wire.Material);
                }

                return true;

            case "hasoutputconnection":
                bitStream.Write(HasOutputConnection);
                return true;

            default:
                return false;
        }
    }
}
