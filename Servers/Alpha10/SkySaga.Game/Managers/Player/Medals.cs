using System.Linq;
using SkySaga.Data;
using SkySaga.Data.Entities;

namespace SkySaga.Game.Managers.Player;

public static class Medals
{
    public const string Scroll = "Scroll_PlayerSigil";

    private const string OthersIslandPhoto = "PhotoOthersIsland";
    private const string BuildOff = "SettlerPVPComplete";
    private const string EngagementMilestone = "UltimateCreator";
    private const string EngagementReward = "ConnoisseurTourist";

    private static readonly string DataDirectory = Path.Combine(AppContext.BaseDirectory, "Data");

    public static string? NameOf(uint crc) => PlayerSigils.NameOf(DataDirectory, name => Util.ComputeCrc32(name) == crc);

    public static int? ValueOf(uint crc) => NameOf(crc) is { } name ? (int?)PlayerSigils.ValueOf(DataDirectory, name) : null;

    public static bool Award(PlayerConnection connection, string name)
    {
        if (PlayerSigils.IndexOf(DataDirectory, name) is not { } index
            || !connection.PlayerEntity.TryGetComponent<ClientPlayernameComponent>(out var playername)
            || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || playername.OwnedSigils.Any(owned => owned.Index == index))
            return false;

        playername.LearnedSigils = [.. playername.LearnedSigils, name];
        playername.RefreshSigils(jobRank.CompletedJobChallengeList);
        connection.SaveState();
        Console.WriteLine($"[Medal] {connection.CharacterName} gets {name}");
        return true;
    }

    public static void PhotoTaken(PlayerConnection connection)
    {
        if (connection.CharacterId is { } character && connection.WorldManager.Info is { Kind: WorldKind.Island } island && !island.IsOwnedBy(character))
            Award(connection, OthersIslandPhoto);
    }

    public static void BuildOffCompleted(PlayerConnection connection) => Award(connection, BuildOff);

    public static void MilestoneReached(PlayerConnection connection) => Award(connection, EngagementMilestone);

    public static void EngagementRewarded(PlayerConnection connection) => Award(connection, EngagementReward);
}
