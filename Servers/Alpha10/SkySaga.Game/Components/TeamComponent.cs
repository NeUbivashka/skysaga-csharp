namespace SkySaga.Game.Components;

public class TeamComponent : Component
{
    public const uint Red = 0;
    public const uint Blue = 1;
    public const uint NoTeam = 2;

    public uint TeamIndex { get; set => SetIfChanged(ref field, value); } = NoTeam;

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals(nameof(TeamIndex), StringComparison.OrdinalIgnoreCase))
            return false;

        bitStream.WriteRanged(TeamIndex, NoTeam);
        return true;
    }
}
