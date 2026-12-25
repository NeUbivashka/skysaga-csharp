namespace SkySaga.Game.Components;

public class LeaderboardComponent : Component
{
    public uint? LeaderboardDisplay { get; set => SetIfChanged(ref field, value); }

    public Guid? PresetUuid { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "leaderboarddisplay":
                bitStream.Write(LeaderboardDisplay is not null);

                if (LeaderboardDisplay is { } display)
                    bitStream.WriteFullWidthUInt32(display);

                return true;

            case "presetuuid":
                bitStream.WriteClientUuid(PresetUuid);
                return true;

            default:
                return false;
        }
    }
}
