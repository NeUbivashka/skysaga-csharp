namespace SkySaga.Game.Components;

public class ClientPvPBaseComponent : Component
{
    private const int DimensionMax = 10;

    public Vector3Int Dimensions { get; set => SetIfChanged(ref field, value); } = new(1, 1, 1);

    public bool OwnFlagInBase { get; set => SetIfChanged(ref field, value); }

    public bool OppositeFlagInBase { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "dimensions":
                WriteDimension(bitStream, Dimensions.X);
                WriteDimension(bitStream, Dimensions.Y);
                WriteDimension(bitStream, Dimensions.Z);
                return true;

            case "ownflaginbase":
                bitStream.Write(OwnFlagInBase);
                return true;

            case "oppositeflaginbase":
                bitStream.Write(OppositeFlagInBase);
                return true;

            default:
                return false;
        }
    }

    private static void WriteDimension(BitStream bitStream, int value)
        => bitStream.WriteRanged((uint)(Math.Clamp(value, 1, DimensionMax) - 1), DimensionMax - 1);
}