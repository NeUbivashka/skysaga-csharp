namespace SkySaga.Game.Components;

public class ClientNodeComponent : Component
{
    public uint? NodeCrc { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (NodeCrc is null || !parameterName.Equals(nameof(NodeCrc), StringComparison.OrdinalIgnoreCase))
            return false;

        InventoryItemRef.WriteOptionalUInt32(bitStream, NodeCrc);
        return true;
    }
}
