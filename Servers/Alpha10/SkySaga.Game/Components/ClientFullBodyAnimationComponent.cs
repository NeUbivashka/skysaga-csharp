namespace SkySaga.Game.Components;

public readonly record struct FullBodyAnimation(byte Animation, uint EntityId, byte Mode, bool Flag);

public class ClientFullBodyAnimationComponent : Component
{
    public const uint AnimationMax = 10;
    public const uint ModeMax = 4;

    private const string Parameter = "SetAnimationData";

    public FullBodyAnimation? Current { get; private set; }

    public void Play(FullBodyAnimation animation)
    {
        Current = animation;
        ChangedForOthers(Parameter);
    }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals(Parameter, StringComparison.OrdinalIgnoreCase) || Current is not { } animation)
            return false;

        bitStream.WriteRanged(animation.Animation, AnimationMax);
        bitStream.WriteFullWidthUInt32(animation.EntityId);
        bitStream.WriteRanged(animation.Mode, ModeMax);
        bitStream.Write(animation.Flag);

        return true;
    }
}
