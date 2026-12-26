namespace SkySaga.Game.Components;

public enum EndGameState : uint
{
    WaitingForPlayers,
    Begin,
    InGame,
    Failed,
    Complete
}

public class ClientEndGameComponent : Component
{
    private const uint StateMax = 5;

    public EndGameState CurrentState { get; set => SetIfChanged(ref field, value); }

    public Guid? LeaderboardUuid { get; set => SetIfChanged(ref field, value); }

    public ulong RunStartTime { get; set => SetIfChanged(ref field, value); }

    public ulong RunEndTime { get; set => SetIfChanged(ref field, value); }

    public ulong TimerExpiryTime { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "currentstate":
                bitStream.WriteRanged((uint)CurrentState, StateMax);
                return true;

            case "leaderboarduuid":
                bitStream.WriteClientUuid(LeaderboardUuid);
                return true;

            case "runstarttime":
                bitStream.WriteUInt64(RunStartTime);
                return true;

            case "runendtime":
                bitStream.WriteUInt64(RunEndTime);
                return true;

            case "timerexpirytime":
                bitStream.WriteUInt64(TimerExpiryTime);
                return true;

            default:
                return false;
        }
    }
}
