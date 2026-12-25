namespace SkySaga.Game.Components;

public enum PvPGameState : uint
{
    None,
    WaitingForPlayers,
    Preparing,
    CountdownThree,
    CountdownTwo,
    CountdownOne,
    InGame,
    RoundOver,
    MatchOver
}

public class ClientPvPComponent : Component
{
    private const uint StateMax = 9;
    private const uint PlayersMax = 0x20;
    private const uint RoundsMax = 8;
    private const uint ScoreMax = 0xFFFF;
    private const uint SecondsMax = 0x34BC0;

    public PvPGameState GameState { get; set => SetIfChanged(ref field, value); }

    public uint RoundDuration { get; set => SetIfChanged(ref field, value); }

    public uint RoundClosedToNewPlayersBeforeEndingSeconds { get; set => SetIfChanged(ref field, value); }

    public ulong RoundEndTime { get; set => SetIfChanged(ref field, value); }

    public uint RoundsDrawn { get; set => SetIfChanged(ref field, value); }

    public uint RoundWinningScore { get; set => SetIfChanged(ref field, value); }

    public uint MatchWinRoundPoints { get; set => SetIfChanged(ref field, value); }

    public uint Team1Size { get; set => SetIfChanged(ref field, value); }

    public uint Team2Size { get; set => SetIfChanged(ref field, value); }

    public uint Team1NoofActivePlayers { get; set => SetIfChanged(ref field, value); }

    public uint Team2NoofActivePlayers { get; set => SetIfChanged(ref field, value); }

    public uint Team1Score { get; set => SetIfChanged(ref field, value); }

    public uint Team2Score { get; set => SetIfChanged(ref field, value); }

    public uint Team1RoundsWon { get; set => SetIfChanged(ref field, value); }

    public uint Team2RoundsWon { get; set => SetIfChanged(ref field, value); }

    public uint TotalKillsThisRound { get; set => SetIfChanged(ref field, value); }

    public uint TotalKillsThisMatch { get; set => SetIfChanged(ref field, value); }

    public uint NumTeam1FlagStolenThisRound { get; set => SetIfChanged(ref field, value); }

    public uint NumTeam1FlagStolenThisMatch { get; set => SetIfChanged(ref field, value); }

    public uint NumTeam2FlagStolenThisRound { get; set => SetIfChanged(ref field, value); }

    public uint NumTeam2FlagStolenThisMatch { get; set => SetIfChanged(ref field, value); }

    public Guid? MostRecentKill { get; set => SetIfChanged(ref field, value); }

    public bool GameModeClosing { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "gamestate":
                bitStream.WriteRanged((uint)GameState, StateMax);
                return true;

            case "roundduration":
                return Write(bitStream, RoundDuration, SecondsMax);

            case "roundclosedtonewplayersbeforeendingseconds":
                return Write(bitStream, RoundClosedToNewPlayersBeforeEndingSeconds, SecondsMax);

            case "roundendtime":
                bitStream.WriteUInt64(RoundEndTime);
                return true;

            case "roundsdrawn":
                return Write(bitStream, RoundsDrawn, RoundsMax);

            case "roundwinningscore":
                return Write(bitStream, RoundWinningScore, ScoreMax);

            case "matchwinroundpoints":
                return Write(bitStream, MatchWinRoundPoints, RoundsMax);

            case "team1size":
                return Write(bitStream, Team1Size, PlayersMax);

            case "team2size":
                return Write(bitStream, Team2Size, PlayersMax);

            case "team1noofactiveplayers":
                return Write(bitStream, Team1NoofActivePlayers, PlayersMax);

            case "team2noofactiveplayers":
                return Write(bitStream, Team2NoofActivePlayers, PlayersMax);

            case "team1score":
                return Write(bitStream, Team1Score, ScoreMax);

            case "team2score":
                return Write(bitStream, Team2Score, ScoreMax);

            case "team1roundswon":
                return Write(bitStream, Team1RoundsWon, RoundsMax);

            case "team2roundswon":
                return Write(bitStream, Team2RoundsWon, RoundsMax);

            case "totalkillsthisround":
                return Write(bitStream, TotalKillsThisRound, ScoreMax);

            case "totalkillsthismatch":
                return Write(bitStream, TotalKillsThisMatch, ScoreMax);

            case "numteam1flagstolenthisround":
                return Write(bitStream, NumTeam1FlagStolenThisRound, ScoreMax);

            case "numteam1flagstolenthismatch":
                return Write(bitStream, NumTeam1FlagStolenThisMatch, ScoreMax);

            case "numteam2flagstolenthisround":
                return Write(bitStream, NumTeam2FlagStolenThisRound, ScoreMax);

            case "numteam2flagstolenthismatch":
                return Write(bitStream, NumTeam2FlagStolenThisMatch, ScoreMax);

            case "mostrecentkill":
                bitStream.WriteClientUuid(MostRecentKill);
                return true;

            case "gamemodeclosing":
                bitStream.Write(GameModeClosing);
                return true;

            default:
                return false;
        }
    }

    private static bool Write(BitStream bitStream, uint value, uint maximum)
    {
        bitStream.WriteRanged(Math.Min(value, maximum), maximum);
        return true;
    }
}
