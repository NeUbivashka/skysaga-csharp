namespace SkySaga.Game.Components;

public sealed record Racer(Guid Character, ulong StartedAt, int[] Checkpoints);

public class ClientRaceTimerComponent : Component
{
    public const int MaxRacers = 0x24;
    public const int MaxCheckpoints = 0x80;

    private const uint CheckpointListEscape = 0x400;

    public Racer[] CurrentRaceStartTimes { get; set => SetIfChanged(ref field, value); } = [];

    public Guid? LeaderboardUuid { get; set => SetIfChanged(ref field, value); }

    public byte NumOfCheckpoints { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "currentracestarttimes":
                bitStream.WriteEscapedCount((uint)CurrentRaceStartTimes.Length, MaxRacers);

                foreach (var racer in CurrentRaceStartTimes)
                {
                    bitStream.WriteClientUuid(racer.Character);
                    bitStream.WriteUInt64(racer.StartedAt);
                    bitStream.WriteEscapedCount((uint)racer.Checkpoints.Length, CheckpointListEscape);

                    foreach (var checkpoint in racer.Checkpoints)
                        bitStream.WriteFullWidthUInt32((uint)checkpoint);
                }

                return true;

            case "leaderboarduuid":
                bitStream.WriteClientUuid(LeaderboardUuid);
                return true;

            case "numofcheckpoints":
                bitStream.WriteRanged(Math.Min(NumOfCheckpoints, (uint)MaxCheckpoints), MaxCheckpoints);
                return true;

            default:
                return false;
        }
    }
}
