namespace SkySaga.Game.Components;

public class MysteryCraftingPropertiesComponent : Component
{
    private const string StatList = "MysteryCraftingStatList";
    private const uint StatMax = 11;
    private const uint NumberMax = 0x80000;
    private const uint ColourMax = 16;

    public Guid? Reference { get; set => SetIfChanged(ref field, value, StatList); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (Reference is not { } reference || !parameterName.Equals(StatList, StringComparison.OrdinalIgnoreCase))
            return false;

        var stats = MysteryCrafting.Unpack(reference);

        bitStream.WriteEscapedCount((uint)stats.Length, StatMax);

        for (var i = 0; i < stats.Length; i++)
        {
            bitStream.WriteRanged((uint)i, StatMax);
            bitStream.WriteRanged((uint)(stats[i].Number - MysteryCrafting.NumberUnset), NumberMax);
            bitStream.WriteRanged(stats[i].Colour, ColourMax);
        }

        return true;
    }
}
