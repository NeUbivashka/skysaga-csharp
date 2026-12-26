namespace SkySaga.Game.Components;

public class CustomBoundsComponent : Component
{
    private const int HorizontalLimit = 0x10000;
    private const int VerticalLimit = 0x3FC0;
    private const float FixedPointScale = 64f;

    public Vector3 BoundsMin { get; set => SetIfChanged(ref field, value); }

    public Vector3 BoundsMax { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (parameterName.Equals(nameof(BoundsMin), StringComparison.OrdinalIgnoreCase))
            Write(bitStream, BoundsMin);
        else if (parameterName.Equals(nameof(BoundsMax), StringComparison.OrdinalIgnoreCase))
            Write(bitStream, BoundsMax);
        else
            return false;

        return true;
    }

    private static void Write(BitStream bitStream, Vector3 value)
    {
        WriteFixed(bitStream, value.X, HorizontalLimit);
        WriteFixed(bitStream, value.Y, VerticalLimit);
        WriteFixed(bitStream, value.Z, HorizontalLimit);
    }

    private static void WriteFixed(BitStream bitStream, float value, int limit)
        => bitStream.WriteRanged((uint)(Math.Clamp((int)MathF.Round(value * FixedPointScale), -limit, limit) + limit), (uint)limit * 2);
}
