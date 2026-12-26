namespace SkySaga.Game.Components;

public class ClientPlayerNarrativeComponent : Component
{
    private const uint NarrativesEscape = 0xFFFF;

    public List<string> NarrativesCompleted { get; set => SetIfChanged(ref field, value); } = [];

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals(nameof(NarrativesCompleted), StringComparison.OrdinalIgnoreCase))
            return false;

        List<uint> indices = [];

        foreach (var name in NarrativesCompleted)
            if (FtueScript.NarrativeWireIndex(name) is > 0 and var index)
                indices.Add((uint)index);

        bitStream.WriteEscapedCount((uint)indices.Count, NarrativesEscape);

        foreach (var index in indices)
            bitStream.WriteRanged(index, FtueScript.NarrativeWireMax);

        return true;
    }
}
