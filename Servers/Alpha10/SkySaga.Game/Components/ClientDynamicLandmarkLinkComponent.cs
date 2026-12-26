namespace SkySaga.Game.Components;

public class ClientDynamicLandmarkLinkComponent : Component
{
    private const uint ListEscape = 0x400;

    public int[] LandmarkEntityIdList { get; set => SetIfChanged(ref field, value); } = [];

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals(nameof(LandmarkEntityIdList), StringComparison.OrdinalIgnoreCase))
            return false;

        bitStream.WriteEscapedCount((uint)LandmarkEntityIdList.Length, ListEscape);

        foreach (var entity in LandmarkEntityIdList)
            bitStream.WriteFullWidthUInt32((uint)entity);

        return true;
    }
}
