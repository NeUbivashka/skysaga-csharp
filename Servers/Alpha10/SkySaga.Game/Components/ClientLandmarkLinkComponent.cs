namespace SkySaga.Game.Components;

public class ClientLandmarkLinkComponent : Component
{
    public int LandmarkEntityId { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals(nameof(LandmarkEntityId), StringComparison.OrdinalIgnoreCase))
            return false;

        bitStream.WriteFullWidthUInt32((uint)LandmarkEntityId);
        return true;
    }
}
