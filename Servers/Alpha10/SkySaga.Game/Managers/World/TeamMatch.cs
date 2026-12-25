using System.Linq;

namespace SkySaga.Game.Managers.World;

public sealed class TeamMatch : WorldMatch
{
    private readonly record struct Hit(Fighter Attacker, DateTime At, uint? WeaponCrc);

    private sealed class Fighter(Guid character, uint team)
    {
        public Guid Character => character;
        public uint Team { get; set; } = team;
        public int EntityId { get; set; }
        public bool Announced { get; set; }
        public bool IsDead { get; set; }
        public uint Kills { get; set; }
        public uint Assists { get; set; }
        public uint Captures { get; set; }
        public uint Deaths { get; set; }
        public Guid? LastKilledBy { get; set; }
        public List<Hit> Hits { get; } = [];
        public Dictionary<uint, int>? Brought { get; set; }
    }

    private readonly IWorldManager _world;
    private readonly ClientPvPComponent _component;
    private readonly TeamGameInfo _rules;
    private readonly List<Fighter> _fighters;
    private const uint CapturePoints = 2;

    private readonly TeamFlags? _flags;
    private DateTime? _deadlineUtc;
    private int _rounds;
    private bool _isDecided;
    private bool _over;

    public override int EntityId { get; }

    public override int MinimumPlayers => _rules.MinimumPlayers;

    public override bool FallsAreDeadly => State == PvPGameState.InGame;

    public override bool MayRespawn => State < PvPGameState.RoundOver;

    public PvPGameState State => _component.GameState;

    private TeamMatch(IWorldManager world, TeamGameInfo rules, Entity entity, ClientPvPComponent component)
    {
        _world = world;
        _rules = rules;
        _component = component;
        _fighters = [.. (world.Info.Participants ?? []).Select((character, index) => new Fighter(character, (uint)index % TeamComponent.NoTeam))];
        EntityId = entity.Id;

        _component.GameState = PvPGameState.WaitingForPlayers;
        _component.RoundDuration = (uint)rules.RoundSeconds;
        _component.RoundWinningScore = (uint)rules.RoundScore;
        _component.MatchWinRoundPoints = (uint)rules.RoundsToWin;

        if (rules.Flags is { } flags && entity.TryGetComponent<ClientCtfComponent>(out var ctf))
            _flags = new TeamFlags(world, flags, ctf, character => Find(character)?.Team ?? TeamComponent.NoTeam, FlagStolen);
    }

    public static new TeamMatch? Create(IWorldManager world)
    {
        var rules = TeamGameRules.For(world.Info.GameMode);

        return world.EntityManager.TryCreateEntity(rules.Entity, out var entity) && entity.TryGetComponent<ClientPvPComponent>(out var component)
            ? new TeamMatch(world, rules, entity, component) : null;
    }

    private Fighter? Find(Guid? character) => _fighters.Find(fighter => fighter.Character == character);

    private Fighter? Find(int entityId) => _fighters.Find(fighter => fighter.EntityId == entityId);

    private TeamBase BaseOf(Fighter fighter) => _rules.Teams[Math.Min(fighter.Team, TeamComponent.Blue)];

    public override (Vector3 Position, float YawDegrees)? PointFor(Guid? character)
        => Find(character) is not { } fighter ? null
            : (BaseOf(fighter).SpawnPoint(_fighters.Where(other => other.Team == fighter.Team).ToList().IndexOf(fighter)), BaseOf(fighter).Yaw);

    public override bool IsBuildable(Vector3Int voxel)
        => !_rules.Teams.Any(team => team.Contains(new Vector3(voxel.X, voxel.Y, voxel.Z)));

    public override bool MayEdit(int entityId, Vector3Int voxel) => State == PvPGameState.InGame && IsBuildable(voxel);

    public override int ItemLimit(uint itemCrc) => _rules.ItemLimit(itemCrc);

    public override bool MayFight(int attackerId, int victimId)
        => State == PvPGameState.InGame && Find(attackerId) is { IsDead: false } attacker && Find(victimId) is { IsDead: false } victim && AreEnemies(attacker, victim);

    private static bool AreEnemies(Fighter one, Fighter other)
        => one.Team != other.Team && one.Team != TeamComponent.NoTeam && other.Team != TeamComponent.NoTeam;

    public override void Hurt(int attackerId, int victimId, uint? weaponCrc)
    {
        if (Find(attackerId) is { } attacker && Find(victimId) is { } victim)
            victim.Hits.Add(new Hit(attacker, DateTime.UtcNow, weaponCrc));
    }

    public override bool PickupAssigned(PlayerConnection connection, Entity pickup) => _flags?.Assigned(connection, pickup, State == PvPGameState.InGame) == true;

    public override bool PickupCollected(PlayerConnection connection, Entity pickup) => _flags?.Collected(connection, pickup, State == PvPGameState.InGame) == true;

    public override bool ItemThrown(PlayerConnection connection, uint actionListId, int itemId, Vector3 aim)
        => actionListId == _rules.Flags?.ThrowActionList && _flags?.Threw(connection, itemId, aim) == true;

    public override bool HandsAreBusy(PlayerConnection connection) => _flags?.IsCarriedBy(connection.PlayerEntity.Id) == true;

    public override bool ItemDropped(PlayerConnection connection, int slot)
        => _flags is not null && connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            && slot >= 0 && slot < inventory.InventoryEntityList.Count && _flags.Dropped(connection, inventory.InventoryEntityList[slot]);

    public override void Entered(PlayerConnection connection)
    {
        if (Find(connection.CharacterId) is not { } fighter)
            return;

        fighter.EntityId = connection.PlayerEntity.Id;
        fighter.IsDead = false;
        fighter.Brought = ItemCounts(connection);
        Show(fighter, connection);

        if (connection.PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects))
        {
            aspects.CanEditMap = true;
            aspects.CanCreateDevices = false;
            aspects.CanDamageDevices = true;
        }

        if (_over)
            connection.ReturnHomeDueUtc = DateTime.UtcNow;
    }

    private static void Show(Fighter fighter, PlayerConnection connection)
    {
        if (connection.PlayerEntity.TryGetComponent<TeamComponent>(out var team))
            team.TeamIndex = fighter.Team;

        if (connection.PlayerEntity.TryGetComponent<ScoreComponent>(out var score))
        {
            score.Kills = fighter.Kills;
            score.Deaths = fighter.Deaths;
            score.Score = fighter.Kills + fighter.Assists + fighter.Captures * CapturePoints;
        }
    }

    public override void Tick(IEnumerable<PlayerConnection> connections)
    {
        if (_over)
            return;

        var now = DateTime.UtcNow;
        List<(Fighter Fighter, PlayerConnection Connection)> present = [.. connections
            .Where(connection => connection.IsPlayerInitialized && !connection.HasLeftForAnotherWorld)
            .Select(connection => (Find(connection.CharacterId)!, connection))
            .Where(player => player.Item1 is not null)];

        foreach (var (fighter, connection) in present.Where(player => !player.Fighter.Announced && player.Connection.HasEnteredGameplay))
        {
            fighter.Announced = true;
            connection.PlayerConnectionManager.BroadcastToAll(new PlayerJoinedPvP { PlayerName = connection.CharacterName ?? "", Kind = _world.Info.GameMode == GameMode.CTF ? PvPGameKind.CaptureTheFlag : PvPGameKind.TeamDeathmatch });
        }

        CountDeaths(present, now);
        ShowTeams(present);

        if (_deadlineUtc is not { } deadline)
        {
            if (present.Any(player => player.Connection.HasEnteredGameplay))
                SetDeadline(PvPGameState.WaitingForPlayers, now);

            return;
        }

        if (State is > PvPGameState.WaitingForPlayers and < PvPGameState.MatchOver && !_isDecided && Forfeit(present))
        {
            Finish(present, now);
            return;
        }

        if (State is >= PvPGameState.Preparing and < PvPGameState.InGame)
            KeepInBases(present);

        if (State == PvPGameState.InGame && _flags is not null)
            foreach (var capture in _flags.Tick([.. present.Select(player => player.Connection)], now))
                Captured(capture);

        var expired = now >= deadline;

        switch (State)
        {
            case PvPGameState.WaitingForPlayers when present.Count(player => player.Connection.HasEnteredGameplay) == _fighters.Count:
            case PvPGameState.WaitingForPlayers when expired && present.Count >= Math.Max(_rules.MinimumPlayers, 2):
                _fighters.RemoveAll(fighter => !present.Exists(player => player.Fighter == fighter));
                Prepare(present, now);
                break;
            case PvPGameState.WaitingForPlayers when expired:
                Close(present, now);
                break;
            case PvPGameState.Preparing or PvPGameState.CountdownThree or PvPGameState.CountdownTwo when expired:
                Enter(State + 1, present, now);
                break;
            case PvPGameState.CountdownOne when expired:
                Enter(PvPGameState.InGame, present, now);
                break;
            case PvPGameState.InGame when _component.Team1Score >= _rules.RoundScore || _component.Team2Score >= _rules.RoundScore:
                EndRound(present, now, "Score");
                break;
            case PvPGameState.InGame when expired:
                EndRound(present, now, "Time");
                break;
            case PvPGameState.RoundOver when expired && _isDecided:
                Finish(present, now);
                break;
            case PvPGameState.RoundOver when expired:
                Prepare(present, now);
                break;
            case PvPGameState.MatchOver when expired:
                Close(present, now);
                break;
        }
    }

    private void FlagStolen(uint team)
    {
        if (team == TeamComponent.Red)
        {
            _component.NumTeam1FlagStolenThisRound++;
            _component.NumTeam1FlagStolenThisMatch++;
        }
        else
        {
            _component.NumTeam2FlagStolenThisRound++;
            _component.NumTeam2FlagStolenThisMatch++;
        }
    }

    private void Captured(FlagCapture capture)
    {
        if (capture.Team == TeamComponent.Red)
            _component.Team1Score++;
        else
            _component.Team2Score++;

        if (capture.By is { } hero && Find(hero.CharacterId) is { } fighter)
        {
            fighter.Captures++;
            Show(fighter, hero);
            JobChallengeProgress.FlagCaptured(hero, capture.TakenFromBase, Math.Max(_component.Team1Score, _component.Team2Score) >= _rules.RoundScore);
        }

        Console.WriteLine($"[TeamMatch] {capture.By?.CharacterName ?? "nobody"} captures a flag for team {capture.Team}, score {_component.Team1Score}:{_component.Team2Score}.");
    }

    private void SetDeadline(PvPGameState state, DateTime now)
    {
        var seconds = state == PvPGameState.InGame ? _rules.RoundSeconds : _rules.Phases[state.ToString()];

        _deadlineUtc = now.AddSeconds(seconds);
        _component.RoundEndTime = RakNet.RakNet.GetTime() + (ulong)(seconds * 1000);
    }

    private void Enter(PvPGameState state, List<(Fighter Fighter, PlayerConnection Connection)> present, DateTime now)
    {
        SetDeadline(state, now);
        _component.GameState = state;
        Console.WriteLine($"[TeamMatch] {_world.Info.Id} round {_rounds}: {state} with {present.Count} of {_fighters.Count} players, "
            + $"score {_component.Team1Score}:{_component.Team2Score}, rounds {_component.Team1RoundsWon}:{_component.Team2RoundsWon}.");
    }

    private void Prepare(List<(Fighter Fighter, PlayerConnection Connection)> present, DateTime now)
    {
        Balance(present);
        _rounds++;
        _component.Team1Score = 0;
        _component.Team2Score = 0;
        _component.TotalKillsThisRound = 0;
        _component.NumTeam1FlagStolenThisRound = 0;
        _component.NumTeam2FlagStolenThisRound = 0;
        _component.MostRecentKill = null;
        _flags?.Reset([.. present.Select(player => player.Connection)]);

        foreach (var (fighter, connection) in present)
        {
            fighter.IsDead = false;
            fighter.Hits.Clear();
            fighter.LastKilledBy = null;
            Show(fighter, connection);
            connection.Respawn();
        }

        Enter(PvPGameState.Preparing, present, now);
    }

    private void Balance(List<(Fighter Fighter, PlayerConnection Connection)> present)
    {
        while (present.Count > 0)
        {
            var red = present.Count(player => player.Fighter.Team == TeamComponent.Red);
            var blue = present.Count(player => player.Fighter.Team == TeamComponent.Blue);
            var smaller = red <= blue ? TeamComponent.Red : TeamComponent.Blue;
            var next = present.FindLast(player => player.Fighter.Team == TeamComponent.NoTeam);

            if (next.Fighter is null && Math.Abs(red - blue) > 1)
                next = present.FindLast(player => player.Fighter.Team != smaller);

            if (next.Fighter is null)
                return;

            ChangeTeam(next.Fighter, next.Connection, smaller);
        }
    }

    private void ChangeTeam(Fighter fighter, PlayerConnection connection, uint team)
    {
        connection.PlayerConnectionManager.BroadcastToAll(new PvPPlayerChangedTeam { PlayerName = connection.CharacterName ?? "", FromTeam = fighter.Team, ToTeam = team });
        Console.WriteLine($"[TeamMatch] {connection.CharacterName} changes from team {fighter.Team} to {team}.");
        fighter.Team = team;
        fighter.Hits.Clear();
        Show(fighter, connection);
    }

    public void JoinTeam(PlayerConnection connection, uint team)
    {
        if (Find(connection.CharacterId) is not { } fighter || fighter.Team == team || State >= PvPGameState.RoundOver)
            return;

        var others = _fighters.Where(other => other != fighter).ToList();

        if (team != TeamComponent.NoTeam && others.Count(other => other.Team == team) > others.Count(other => other.Team != team && other.Team != TeamComponent.NoTeam))
        {
            Console.WriteLine($"[TeamMatch] {connection.CharacterName} may not join team {team}: it has more players.");
            return;
        }

        ChangeTeam(fighter, connection, team);

        if (!fighter.IsDead)
            connection.Respawn();
    }

    private void KeepInBases(List<(Fighter Fighter, PlayerConnection Connection)> present)
    {
        foreach (var (fighter, connection) in present)
            if (Combat.PositionOf(connection.PlayerEntity) is { } position && !BaseOf(fighter).Contains(position) && PointFor(fighter.Character) is var (point, yaw))
                connection.Teleport(point, yaw);
    }

    private void ShowTeams(List<(Fighter Fighter, PlayerConnection Connection)> present)
    {
        _component.Team1Size = (uint)_fighters.Count(fighter => fighter.Team == TeamComponent.Red);
        _component.Team2Size = (uint)_fighters.Count(fighter => fighter.Team == TeamComponent.Blue);
        _component.Team1NoofActivePlayers = (uint)present.Count(player => player.Fighter.Team == TeamComponent.Red);
        _component.Team2NoofActivePlayers = (uint)present.Count(player => player.Fighter.Team == TeamComponent.Blue);
    }

    private void CountDeaths(List<(Fighter Fighter, PlayerConnection Connection)> present, DateTime now)
    {
        foreach (var (fighter, connection) in present)
        {
            if (!connection.PlayerEntity.TryGetComponent<ClientHealthComponent>(out var health) || connection.IsDown == fighter.IsDead)
                continue;

            fighter.IsDead = connection.IsDown;

            if (fighter.IsDead && State == PvPGameState.InGame)
                Died(fighter, connection, health, present, now);
        }
    }

    private void Died(Fighter victim, PlayerConnection connection, ClientHealthComponent health, List<(Fighter Fighter, PlayerConnection Connection)> present, DateTime now)
    {
        Hit? last = victim.Hits.Count > 0 ? victim.Hits[^1] : null;
        var struckDown = Find(health.LastKilledById) is { } striker && striker != victim;
        var killer = last is { } hit && AreEnemies(hit.Attacker, victim) && (struckDown || (now - hit.At).TotalSeconds <= _rules.KnockOffSeconds) ? hit.Attacker : null;
        var helpers = victim.Hits.Where(entry => (now - entry.At).TotalSeconds <= _rules.KillAssistSeconds && entry.Attacker != killer && AreEnemies(entry.Attacker, victim))
            .Select(entry => entry.Attacker).Distinct().ToList();

        var carriedFlag = _flags?.IsCarriedBy(connection.PlayerEntity.Id) == true;

        _flags?.Dropped(connection);
        victim.Deaths++;

        if (killer is not null)
        {
            killer.Kills++;
            _component.TotalKillsThisRound++;
            _component.TotalKillsThisMatch++;
            _component.MostRecentKill = killer.Character;

            if (_flags is null && killer.Team == TeamComponent.Red)
                _component.Team1Score++;
            else if (_flags is null)
                _component.Team2Score++;

            foreach (var helper in helpers)
                helper.Assists++;

            var kill = new PlayerKill(connection.CharacterName ?? "", last!.Value.WeaponCrc, !struckDown, _component.TotalKillsThisRound == 1, killer.LastKilledBy == victim.Character, carriedFlag);

            foreach (var (fighter, other) in present.Where(player => player.Fighter == killer || helpers.Contains(player.Fighter)))
            {
                Show(fighter, other);
                JobChallengeProgress.PlayerKilled(other, kill, isAssist: fighter != killer);
            }
        }

        victim.LastKilledBy = killer?.Character;
        victim.Hits.Clear();
        Show(victim, connection);
        JobChallengeProgress.Died(connection);
        LoseGainedItems(victim, connection);
        Console.WriteLine($"[TeamMatch] {connection.CharacterName} dies, killer {killer?.Character.ToString() ?? "none"}, {helpers.Count} assists, score {_component.Team1Score}:{_component.Team2Score}.");
    }

    private bool Forfeit(List<(Fighter Fighter, PlayerConnection Connection)> present)
    {
        var red = present.Exists(player => player.Fighter.Team == TeamComponent.Red);
        var blue = present.Exists(player => player.Fighter.Team == TeamComponent.Blue);

        if (present.Count == 0 || red && blue || present.Exists(player => player.Fighter.Team == TeamComponent.NoTeam))
            return false;

        if (red)
            _component.Team1RoundsWon = (uint)_rules.RoundsToWin;
        else
            _component.Team2RoundsWon = (uint)_rules.RoundsToWin;

        return _isDecided = true;
    }

    private static uint Leader(uint red, uint blue) => red == blue ? TeamComponent.NoTeam : red > blue ? TeamComponent.Red : TeamComponent.Blue;

    private void EndRound(List<(Fighter Fighter, PlayerConnection Connection)> present, DateTime now, string method)
    {
        var winner = Leader(_component.Team1Score, _component.Team2Score);

        if (winner == TeamComponent.Red)
            _component.Team1RoundsWon++;
        else if (winner == TeamComponent.Blue)
            _component.Team2RoundsWon++;
        else
            _component.RoundsDrawn++;

        _isDecided = Math.Max(_component.Team1RoundsWon, _component.Team2RoundsWon) >= _rules.RoundsToWin || _rounds >= _rules.MaximumRounds;

        foreach (var (fighter, connection) in present)
        {
            if (fighter.Character == _component.MostRecentKill)
                JobChallengeProgress.LastKill(connection, "Round");

            JobChallengeProgress.TeamGameEnded(connection, "Round", _world.Info.GameMode.ToString(), fighter.Team == winner ? method : null);
        }

        Enter(PvPGameState.RoundOver, present, now);
    }

    private void Finish(List<(Fighter Fighter, PlayerConnection Connection)> present, DateTime now)
    {
        var winner = Leader(_component.Team1RoundsWon, _component.Team2RoundsWon);

        foreach (var (fighter, connection) in present)
            JobChallengeProgress.TeamGameEnded(connection, "Match", _world.Info.GameMode.ToString(), fighter.Team == winner ? "Score" : null);

        _component.GameModeClosing = true;
        Enter(PvPGameState.MatchOver, present, now);
    }

    private void Close(List<(Fighter Fighter, PlayerConnection Connection)> present, DateTime now)
    {
        _over = true;

        foreach (var (_, connection) in present)
            connection.ReturnHomeDueUtc = now;

        Console.WriteLine($"[TeamMatch] {_world.Info.Id} is over.");
    }

    private Dictionary<uint, int> ItemCounts(PlayerConnection connection)
        => Items(connection).GroupBy(item => item.Crc).ToDictionary(group => group.Key, group => group.Sum(item => item.Count));

    private List<(int Slot, uint Crc, int Count)> Items(PlayerConnection connection)
        => !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory) ? []
            : [.. inventory.InventoryEntityList.Select((id, slot) => _world.EntityManager.TryGetEntity(id, out var entity)
                    && entity.TryGetComponent<InventoryItemComponent>(out var item) && item.InventorySlotData.Name is { } crc ? (slot, crc, item.InventorySlotData.Count) : (slot, 0u, 0))
                .Where(item => item.Item3 > 0)];

    private void LoseGainedItems(Fighter fighter, PlayerConnection connection)
    {
        if (fighter.Brought is not { } brought)
            return;

        foreach (var kind in Items(connection).GroupBy(item => item.Crc))
        {
            var surplus = kind.Sum(item => item.Count) - brought.GetValueOrDefault(kind.Key);

            foreach (var (slot, _, count) in kind.Reverse().TakeWhile(_ => surplus > 0))
                if (InventoryItems.Take(connection, connection.PlayerEntity.Id, slot, Math.Min(surplus, count)) is { } taken)
                    surplus -= taken.Count;
        }
    }
}
