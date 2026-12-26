namespace SkySaga.Game.Components;

public class ClientLookAtComponent : Component
{
    private const uint LookAtModeMax = 5;

    public const uint ModeBody = 0;
    public const uint ModeEntity = 1;

    public uint LookAtMode { get; set => SetIfChanged(ref field, value); }
    public int LookAtEntityId { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (parameterName.Equals(nameof(LookAtMode), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteRanged(LookAtMode, LookAtModeMax);
            return true;
        }

        if (parameterName.Equals(nameof(LookAtEntityId), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteFullWidthUInt32((uint)LookAtEntityId);
            return true;
        }

        return false;
    }
}
