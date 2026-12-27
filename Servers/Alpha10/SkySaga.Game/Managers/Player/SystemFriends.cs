using System.Linq;
using SkySaga.Data;

namespace SkySaga.Game.Managers.Player;

public static class SystemFriends
{
    private const string AcceptFriendRequest = "AcceptFriendRequest";

    public static void Entered(PlayerConnection connection)
    {
        connection.Send(new SetSystemCharacterMap
        {
            Entries = [.. SystemCharacters.All
                .OrderBy(character => character.Id.ToString(), StringComparer.Ordinal)
                .Select(character => new SetSystemCharacterMap.Entry { Key = character.Id.ToString(), ValueA = character.Key, ValueB = character.Name })]
        });

        Refresh(connection);
    }

    public static void Refresh(PlayerConnection connection)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientFriendsListComponent>(out var friends)
            || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        var accepted = Characters(jobRank.CompletedJobChallengeList);
        var invited = Characters(jobRank.ActiveJobChallengeList.Select(active => active.Name)).Except(accepted).ToArray();

        if (!accepted.SequenceEqual(friends.SystemCharacterFriendList))
            friends.SystemCharacterFriendList = accepted;

        if (!invited.SequenceEqual(friends.SystemCharacterFriendInviteList))
            friends.SystemCharacterFriendInviteList = invited;
    }

    public static void Accept(PlayerConnection connection, Guid? id)
    {
        if (id is not { } character || SystemCharacters.Find(character) is not { } system
            || !connection.PlayerEntity.TryGetComponent<ClientFriendsListComponent>(out var friends)
            || !friends.SystemCharacterFriendInviteList.Contains(character))
        {
            Console.WriteLine($"[Friends] {connection.CharacterName} accepted {id}, which is not an invitation");
            return;
        }

        Console.WriteLine($"[Friends] {connection.CharacterName} accepted {system.Name}");
        JobChallengeProgress.FriendRequestAccepted(connection, system.Key);
        Refresh(connection);
    }

    public static string? CharacterOf(JobChallengeInfo challenge)
        => challenge.Action == AcceptFriendRequest && challenge.Params.TryGetProperty("SystemCharacter", out var name) ? name.GetString() : null;

    private static Guid[] Characters(IEnumerable<string> challenges)
        => [.. challenges
            .Select(name => JobChallengeTable.TryGet(name, out var challenge) ? CharacterOf(challenge) : null)
            .Select(key => key is null ? null : SystemCharacters.Find(key))
            .OfType<SystemCharacter>()
            .Select(character => character.Id)
            .Distinct()];
}
