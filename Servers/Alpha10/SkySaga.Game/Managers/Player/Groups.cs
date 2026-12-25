using System.Linq;
using SkySaga.Game.Database;
using SkySaga.Game.Packets;

namespace SkySaga.Game.Managers.Player;

public enum GroupNotice : uint
{
    InviteReceived = 1,
    InviteAccepted = 2,
    InviteDeclined = 3,
    MemberLeft = 4,
    LeaderMoved = 6,
    MemberDead = 7,
    MemberNeedsHelp = 8,
    MemberNormal = 9
}

public static class Groups
{
    private static readonly TimeSpan NoticeDuration = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PresenceDelay = TimeSpan.FromSeconds(1);

    private static PlayerConnection? Online(Server server, Guid characterId)
        => server.Worlds.Loaded.SelectMany(world => world.Connections.GetAllConnections())
            .FirstOrDefault(connection => connection.CharacterId == characterId && connection.IsPlayerInitialized);

    public static void Refresh(Server server, IEnumerable<Guid> characters)
    {
        foreach (var characterId in characters.Distinct().ToList())
            if (Online(server, characterId) is { } connection)
                Refresh(connection);
    }

    public static void Refresh(PlayerConnection connection)
    {
        if (connection.CharacterId is not { } characterId || !connection.PlayerEntity.TryGetComponent<ClientGroupComponent>(out var component))
            return;

        var view = GroupStore.View(characterId);

        component.GroupUuid = view.Id;
        component.GroupIsActive = view.IsActive;
        component.GroupLeaderUuid = view.Leader;
        component.GroupMemberList = view.Members;
        component.GroupOutgoingInvites = view.OutgoingInvites;
        component.GroupIncomingInvites = connection.HasEnteredGameplay ? view.IncomingInvites : [];
        component.GroupLocalCharacterUuidList = [.. view.Members
            .Select(member => Online(connection.Server, member.Character))
            .Where(member => member is { GroupPresenceDueUtc: null } && member.World == connection.World)
            .Select(member => new LocalGroupMember(member!.CharacterId!.Value, (uint)member.PlayerEntity.Id))];
        connection.Server.Queues.Refresh(connection);
    }

    private static void RefreshGroupOf(Server server, Guid characterId)
        => Refresh(server, GroupStore.View(characterId).Members.Select(member => member.Character).Append(characterId));

    private static void Notify(Server server, Guid recipient, GroupNotice notice, Guid subject, Guid? groupId)
    {
        Online(server, recipient)?.Send(new GroupNotification { Kind = (uint)notice, CharacterUuid = subject, GroupUuid = groupId });
        Console.WriteLine($"[Groups] {notice} of {subject} sent to {recipient}.");
    }

    private static void NotifyOthers(Server server, Guid subject, GroupNotice notice)
    {
        var view = GroupStore.View(subject);

        if (!view.IsActive)
            return;

        foreach (var member in view.Members.Where(member => member.Character != subject))
            Notify(server, member.Character, notice, subject, view.Id);
    }

    public static void Invite(PlayerConnection connection, Guid recipient)
    {
        if (connection.CharacterId is not { } inviter)
            return;

        if (GroupStore.Invite(inviter, recipient) is { } problem)
        {
            Console.WriteLine($"[Groups] {connection.CharacterName} could not invite {recipient}: {problem}.");
            return;
        }

        Refresh(connection.Server, [inviter, recipient]);
        Notify(connection.Server, recipient, GroupNotice.InviteReceived, inviter, GroupStore.View(inviter).Id);
        Console.WriteLine($"[Groups] {connection.CharacterName} invited {recipient}.");
    }

    public static void Accept(PlayerConnection connection, Guid inviteId)
    {
        if (connection.CharacterId is not { } characterId)
            return;

        if (GroupStore.Accept(characterId, inviteId) is not { } affected)
        {
            Console.WriteLine($"[Groups] {connection.CharacterName} may not accept invite {inviteId}.");
            return;
        }

        Refresh(connection.Server, affected);
        RefreshGroupOf(connection.Server, characterId);
        NotifyOthers(connection.Server, characterId, GroupNotice.InviteAccepted);
        Console.WriteLine($"[Groups] {connection.CharacterName} joined group {GroupStore.View(characterId).Id}.");
    }

    public static void Reject(PlayerConnection connection, Guid inviteId)
    {
        if (connection.CharacterId is not { } characterId || GroupStore.Reject(characterId, inviteId) is not { } leader)
            return;

        Refresh(connection.Server, [characterId, leader]);
        Notify(connection.Server, leader, GroupNotice.InviteDeclined, characterId, GroupStore.View(leader).Id);
        Console.WriteLine($"[Groups] {connection.CharacterName} declined an invite from {leader}.");
    }

    public static void Leave(PlayerConnection connection)
    {
        if (connection.CharacterId is { } characterId)
            Remove(connection.Server, characterId);
    }

    public static void Kick(PlayerConnection connection, Guid characterId)
    {
        if (connection.CharacterId is not { } leader)
            return;

        if (GroupStore.CancelInvite(leader, characterId))
        {
            Refresh(connection.Server, [leader, characterId]);
            return;
        }

        var view = GroupStore.View(leader);

        if (view.Leader != leader || view.Members.All(member => member.Character != characterId))
        {
            Console.WriteLine($"[Groups] {connection.CharacterName} may not kick {characterId}.");
            return;
        }

        Remove(connection.Server, characterId);
    }

    private static void Remove(Server server, Guid characterId)
    {
        var groupId = GroupStore.View(characterId).Id;
        var affected = GroupStore.Remove(characterId);

        Refresh(server, affected);

        foreach (var member in affected.Where(member => member != characterId))
            Notify(server, member, GroupNotice.MemberLeft, characterId, groupId);

        Console.WriteLine($"[Groups] {characterId} left group {groupId}.");
    }

    public static void FollowLeader(PlayerConnection connection)
    {
        if (connection.CharacterId is not { } characterId || GroupStore.View(characterId) is not { IsActive: true, Leader: { } leader }
            || leader == characterId || Online(connection.Server, leader)?.World is not { } world || world == connection.World)
            return;

        WorldTravel.Request(connection, characterId, nameof(FollowLeader), _ => world.Info);
    }

    public static void Entered(PlayerConnection connection)
    {
        if (connection.CharacterId is not { } characterId)
            return;

        RefreshGroupOf(connection.Server, characterId);

        var view = GroupStore.View(characterId);

        if (view.IsActive && view.Leader == characterId)
            foreach (var member in view.Members.Where(member => member.Character != characterId))
                if (Online(connection.Server, member.Character) is { } other && other.World != connection.World
                    && connection.WorldManager.Info.CanVisit(member.Character))
                    Notify(connection.Server, member.Character, GroupNotice.LeaderMoved, characterId, view.Id);
    }

    public static void GameplayStarted(PlayerConnection connection)
    {
        connection.HasEnteredGameplay = true;
        Refresh(connection);
    }

    public static void Left(PlayerConnection connection)
    {
        if (connection.CharacterId is { } characterId)
            Refresh(connection.Server, GroupStore.View(characterId).Members.Select(member => member.Character).Where(member => member != characterId));
    }

    public static void HealthStateChanged(PlayerConnection connection, bool dead)
    {
        if (connection.CharacterId is not { } characterId)
            return;

        var now = DateTime.UtcNow;

        if (dead)
            connection.GroupNoticeShownUtc = now;

        var shownUntil = connection.GroupNoticeShownUtc + NoticeDuration;

        connection.GroupPresenceDueUtc = dead ? DateTime.MaxValue : (shownUntil > now ? shownUntil : now) + PresenceDelay;
        NotifyOthers(connection.Server, characterId, dead ? GroupNotice.MemberDead : GroupNotice.MemberNormal);
        RefreshGroupOf(connection.Server, characterId);
    }

    public static void Tick(PlayerConnection connection)
    {
        if (connection.GroupPresenceDueUtc is not { } due || DateTime.UtcNow < due || connection.CharacterId is not { } characterId)
            return;

        connection.GroupPresenceDueUtc = null;
        RefreshGroupOf(connection.Server, characterId);
    }
}
