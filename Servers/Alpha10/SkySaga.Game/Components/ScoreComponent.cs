namespace SkySaga.Game.Components;

public class ScoreComponent : Component
{
    public uint Deaths { get; set => SetIfChanged(ref field, value); }

    public uint Kills { get; set => SetIfChanged(ref field, value); }

    public uint Score { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "deaths":
                bitStream.WriteFullWidthUInt32(Deaths);
                return true;

            case "kills":
                bitStream.WriteFullWidthUInt32(Kills);
                return true;

            case "score":
                bitStream.WriteFullWidthUInt32(Score);
                return true;

            default:
                return false;
        }
    }
}
