namespace SkySaga.Game.Components;

public class NPCNarrativeComponent : Component
{
    public string? NarrativeListCRC { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (NarrativeListCRC is null || !parameterName.Equals(nameof(NarrativeListCRC), StringComparison.OrdinalIgnoreCase))
            return false;

        InventoryItemRef.WriteOptionalUInt32(bitStream, Util.ComputeCrc32(NarrativeListCRC));
        return true;
    }
}
