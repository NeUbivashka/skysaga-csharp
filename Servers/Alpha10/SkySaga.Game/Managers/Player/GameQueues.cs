using System.Linq;
using SkySaga.Data.Entities;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.Player;

public sealed class GameQueues(Server server)
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan AbsenceLimit = TimeSpan.FromMinutes(3);

    private sealed class Waiting(GameQueueInfo queue, Guid character, DateTime since)
    {
        public GameQueueInfo Queue => queue;
        public Guid Character => character;
        public DateTime Since => since;
        public DateTime SeenUtc { get; set; } = DateTime.UtcNow;
    }

    private sealed class Invite(GameQueueInfo queue, int minimum, DateTime expiresUtc, IEnumerable<(Guid Character, DateTime Since)> players, Guid? group, WorldInstance? target)
    {
        public Guid Id { get; } = Guid.NewGuid();
        public Guid Instance { get; } = target?.Info.Id ?? Guid.NewGuid();
        public WorldInstance? Target => target;
        public Guid? Group => group;
        public GameQueueInfo Queue => queue;
        public int Minimum => minimum;
        public bool IsGroup => group is not null;
        public DateTime ExpiresUtc => expiresUtc;
        public ulong ExpiresAt { get; } = RakNet.RakNet.GetTime() + (ulong)queue.InviteSeconds * 1000;
        public Dictionary<Guid, DateTime> Since { get; } = players.ToDictionary(player => player.Character, player => player.Since);
        public Dictionary<Guid, bool?> Answers { get; } = players.ToDictionary(player => player.Character, _ => (bool?)null);

        public int Accepted => Answers.Values.Count(answer => answer == true);
        public int Pending => Answers.Values.Count(answer => answer is null);
    }

    private readonly List<Waiting> _waiting = [];
    private readonly List<Invite> _invites = [];
    private readonly Dictionary<Guid, GameQueueInviteStatus> _loading = [];
    private DateTime _nextCheckUtc;

    private PlayerConnection? Online(Guid character)
        => server.Worlds.Loaded.SelectMany(world => world.Connections.GetAllConnections())
            .FirstOrDefault(connection => connection.CharacterId == character && connection.IsPlayerInitialized && !connection.HasLeftForAnotherWorld);

    private bool IsInvited(Guid character) => _loading.ContainsKey(character) || _invites.Any(invite => invite.Answers.TryGetValue(character, out var answer) && answer != false);

    private static bool IsPlaying(PlayerConnection connection) => connection.WorldManager.Match is not null;

    public void Entered(PlayerConnection connection)
    {
        if (connection.CharacterId is not { } character)
            return;

        _loading.Remove(character);
        Refresh(connection);
    }

    public void Refresh(PlayerConnection connection)
    {
        if (connection.CharacterId is not { } character || !connection.PlayerEntity.TryGetComponent<ClientGameQueueComponent>(out var component))
            return;

        var invite = _invites.Find(candidate => candidate.Answers.TryGetValue(character, out var answer) && answer != false);
        var onlineGroup = OnlineGroupLedBy(character).Count;

        component.GameQueueInviteStatus = _loading.TryGetValue(character, out var loading) ? loading
            : invite is null ? GameQueueInviteStatus.None
            : StatusOf(invite, GameQueueInviteState.Invited, accepted: invite.Answers[character] == true);
        component.GameQueuesJoined = [.. _waiting.Where(entry => entry.Character == character).Select(entry => entry.Queue.Crc)];
        component.GameQueuesAvailable = [.. GameQueueTable.All.Select(queue => new AvailableGameQueue(queue.Crc,
            !queue.Playable || IsPlaying(connection) || IsInvited(character) ? GameQueueAction.Disabled
                : !IsUnlocked(connection, queue) ? GameQueueAction.FeatureLocked
                : GameQueueAction.Available,
            !queue.GroupPlay || !queue.Playable ? GroupPlayState.Hidden
                : IsUnlocked(connection, queue) && onlineGroup >= queue.MinimumGroup && !IsPlaying(connection) && !IsInvited(character) ? GroupPlayState.Enabled
                : GroupPlayState.Disabled))];
    }

    private static bool IsUnlocked(PlayerConnection connection, GameQueueInfo queue)
        => queue.Condition is null || JobChallenges.Holds(connection, queue.Condition);

    private void Refresh(IEnumerable<Guid> characters)
    {
        foreach (var character in characters)
            if (Online(character) is { } connection)
                Refresh(connection);
    }

    private List<Guid> OnlineGroupLedBy(Guid character)
        => GroupStore.View(character) is { IsActive: true } view && view.Leader == character
            ? [.. view.Members.Select(member => member.Character).Where(member => Online(member) is { } online && !IsPlaying(online))]
            : [];

    private static GameQueueInviteStatus StatusOf(Invite invite, GameQueueInviteState state, bool accepted) => new()
    {
        Queue = invite.Queue.Crc,
        Invite = invite.Id,
        Instance = invite.Instance,
        ExpiresAt = state == GameQueueInviteState.Invited ? invite.ExpiresAt : null,
        Accepted = accepted,
        State = state
    };

    private void Refuse(PlayerConnection connection)
    {
        Refresh(connection);

        if (connection.PlayerEntity.TryGetComponent<ClientGameQueueComponent>(out var component))
            component.ResendQueues();
    }

    public void Join(PlayerConnection connection, GameQueueInfo queue)
    {
        if (!connection.IsPlayerInitialized || connection.CharacterId is not { } character || !queue.Playable || !IsUnlocked(connection, queue) || IsPlaying(connection) || IsInvited(character)
            || _waiting.Any(entry => entry.Queue == queue && entry.Character == character))
        {
            Refuse(connection);
            Console.WriteLine($"[Queues] {connection.CharacterName} may not join {queue.Name}.");
            return;
        }

        _waiting.Add(new Waiting(queue, character, DateTime.UtcNow));
        Refresh(connection);
        Console.WriteLine($"[Queues] {connection.CharacterName} joined {queue.Name}, {_waiting.Count(entry => entry.Queue == queue)} waiting.");
    }

    public void Leave(PlayerConnection connection, GameQueueInfo queue)
    {
        if (connection.CharacterId is not { } character || _waiting.RemoveAll(entry => entry.Queue == queue && entry.Character == character) == 0)
            return;

        Refresh(connection);
        Console.WriteLine($"[Queues] {connection.CharacterName} left {queue.Name}.");
    }

    public void PlayWithGroup(PlayerConnection connection, GameQueueInfo queue)
    {
        if (!connection.IsPlayerInitialized || connection.CharacterId is not { } leader || !queue.Playable || !queue.GroupPlay || !IsUnlocked(connection, queue) || IsPlaying(connection))
        {
            Refuse(connection);
            return;
        }

        var players = OnlineGroupLedBy(leader).Where(member => !IsInvited(member) && IsUnlocked(Online(member)!, queue)).Take(queue.Maximum).ToList();

        if (IsInvited(leader) || players.Count < queue.MinimumGroup)
        {
            Refuse(connection);
            Console.WriteLine($"[Queues] {connection.CharacterName} may not start {queue.Name} with {players.Count} group members.");
            return;
        }

        var now = DateTime.UtcNow;

        Send(queue, queue.MinimumGroup, [.. players.Select(player => (player, now))], leader);
    }

    private void Send(GameQueueInfo queue, int minimum, List<(Guid Character, DateTime Since)> players, Guid? leader = null, WorldInstance? target = null)
    {
        var invite = new Invite(queue, minimum, DateTime.UtcNow.AddSeconds(queue.InviteSeconds), players, leader is { } head ? GroupStore.View(head).Id : null, target);

        _invites.Add(invite);

        if (leader is { } starter)
            invite.Answers[starter] = true;
        else
            _waiting.RemoveAll(entry => entry.Queue == queue && invite.Answers.ContainsKey(entry.Character));

        Refresh(invite.Answers.Keys);
        Console.WriteLine($"[Queues] {queue.Name} invite {invite.Id} for {players.Count} players{(leader is null ? "" : " of one group")}.");
    }

    public void Respond(PlayerConnection connection, uint? queueCrc, bool accepted)
    {
        if (connection.CharacterId is not { } character
            || _invites.Find(candidate => candidate.Queue.Crc == queueCrc && candidate.Answers.TryGetValue(character, out var answer) && answer is null) is not { } invite)
        {
            Console.WriteLine($"[Queues] {connection.CharacterName} answered an invite that is not open.");
            return;
        }

        invite.Answers[character] = accepted;
        Refresh(connection);
        Console.WriteLine($"[Queues] {connection.CharacterName} {(accepted ? "accepted" : "declined")} {invite.Id}: {invite.Accepted} accepted, {invite.Pending} pending.");
    }

    public void Disconnected(PlayerConnection connection)
    {
        if (connection.HasLeftForAnotherWorld || connection.CharacterId is not { } character)
            return;

        _loading.Remove(character);
        _waiting.RemoveAll(entry => entry.Character == character);

        foreach (var invite in _invites.Where(invite => invite.Answers.ContainsKey(character)))
            invite.Answers[character] = false;
    }

    public void Tick()
    {
        var now = DateTime.UtcNow;

        if (now < _nextCheckUtc || _waiting.Count == 0 && _invites.Count == 0)
            return;

        _nextCheckUtc = now + CheckInterval;

        foreach (var entry in _waiting.Where(entry => Online(entry.Character) is not null))
            entry.SeenUtc = now;

        _waiting.RemoveAll(entry => now - entry.SeenUtc > AbsenceLimit);

        foreach (var queue in GameQueueTable.All)
            InviteWaiting(queue, now);

        foreach (var invite in _invites.ToList())
        {
            var closed = now >= invite.ExpiresUtc.AddSeconds(invite.Queue.GraceSeconds);

            if (closed || invite.Pending == 0)
                Start(invite);
        }
    }

    private void InviteWaiting(GameQueueInfo queue, DateTime now)
    {
        var ready = _waiting.Where(entry => entry.Queue == queue && !IsInvited(entry.Character) && Online(entry.Character) is { HasEnteredGameplay: true, HasPendingWorldTravel: false } connection
                && !IsPlaying(connection))
            .OrderBy(entry => entry.Since).ToList();

        foreach (var open in server.Worlds.Loaded.Where(world => world.Manager.Match is EndGameMatch { IsOpenToOthers: true } dungeon && dungeon.Queue == queue.Name).ToList())
        {
            var places = queue.Maximum - (open.Info.Participants?.Count ?? 0) - _invites.Where(invite => invite.Target == open).Sum(invite => invite.Accepted + invite.Pending);
            var guests = ready.Take(Math.Max(places, 0)).ToList();

            if (guests.Count == 0)
                continue;

            Send(queue, 1, [.. guests.Select(entry => (entry.Character, entry.Since))], target: open);
            ready.RemoveAll(guests.Contains);
        }

        if (ready.Count < queue.Minimum)
            return;

        var waited = (now - ready[0].Since).TotalSeconds;

        if (ready.Count >= queue.Maximum || ready.Count >= queue.Recommended && waited >= queue.RecommendedWaitSeconds || waited >= queue.MinimumWaitSeconds)
            Send(queue, queue.Minimum, [.. ready.Take(queue.Maximum).Select(entry => (entry.Character, entry.Since))]);
    }

    private void Fail(Invite invite)
    {
        _invites.Remove(invite);

        foreach (var (character, answer) in invite.Answers)
        {
            if (!invite.IsGroup && answer == true && Online(character) is { } connection)
            {
                _waiting.Add(new Waiting(invite.Queue, character, invite.Since[character]));
                connection.SendAfterSync(new GameQueueInviteFailed { Invite = StatusOf(invite, GameQueueInviteState.None, accepted: true) });
            }
        }

        Refresh(invite.Answers.Keys);
        Console.WriteLine($"[Queues] {invite.Queue.Name} invite {invite.Id} failed: {invite.Accepted} of {invite.Minimum} accepted.");
    }

    private void Start(Invite invite)
    {
        _invites.Remove(invite);

        var players = invite.Answers.Where(answer => answer.Value == true && Online(answer.Key) is not null).Select(answer => answer.Key).ToList();

        if (players.Count < invite.Minimum || invite.Target is { } target && target.Manager.Match is not EndGameMatch { IsOpenToOthers: true })
        {
            Fail(invite);
            return;
        }

        var match = invite.Target?.Info ?? WorldStore.Match(invite.Instance, invite.Queue, [.. players], invite.Group);

        if (invite.Target is not null)
            match.Admit(players);

        Refresh(invite.Answers.Keys.Except(players));
        Console.WriteLine($"[Queues] {invite.Queue.Name} invite {invite.Id} starts {match.Id} with {players.Count} players.");

        foreach (var player in players)
        {
            var connection = Online(player)!;

            _waiting.RemoveAll(entry => entry.Character == player);
            _loading[player] = StatusOf(invite, GameQueueInviteState.Loading, accepted: false);
            Refresh(connection);
            WorldTravel.Request(connection, player, invite.Queue.Name, _ => match);
        }
    }
}
