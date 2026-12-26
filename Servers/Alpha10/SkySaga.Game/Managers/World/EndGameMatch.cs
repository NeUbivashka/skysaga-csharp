using System.Linq;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.World;

public sealed class EndGameMatch : WorldMatch
{
    private const string GameModeEntity = "EndGame";
    private const int DoorClearance = 4;
    private const int CheckpointBeforeDoor = 4;
    private const int SpawnColumns = 3;

    private sealed class Hero
    {
        public required Dictionary<uint, int> Brought { get; init; }
        public bool IsDead { get; set; }
    }

    private readonly IWorldManager _world;
    private readonly DungeonInfo _dungeon;
    private readonly ClientEndGameComponent _component;
    private readonly Dictionary<Guid, Hero> _heroes = [];
    private readonly Entity?[] _doors;
    private readonly List<DungeonSpawnPoint> _spawners = [];
    private int _openDoors;
    private DateTime? _deadlineUtc;
    private bool _over;

    public override int EntityId { get; }

    public override int MinimumPlayers => EndGameTable.MinimumPlayers;

    public override double? CraftingSeconds => EndGameTable.CraftingSeconds;

    public override bool FallsAreDeadly => State == EndGameState.InGame;

    public EndGameState State => _component.CurrentState;

    public string Queue => _dungeon.Queue;

    public string Quest => _dungeon.Quest;

    public bool IsOpenToOthers { get; private set; }

    private EndGameMatch(IWorldManager world, DungeonInfo dungeon, Entity entity, ClientEndGameComponent component)
    {
        _world = world;
        _dungeon = dungeon;
        _component = component;
        EntityId = entity.Id;
        _component.LeaderboardUuid = LeaderboardStore.DungeonBoard(dungeon);
        _doors = [.. dungeon.Doors.Select(DoorAt)];

        foreach (var door in _doors)
            SetSeal(door, interaction => interaction.ArbitrarilySealed = true);

        foreach (var board in world.EntityManager.Entities)
            if (board.TryGetComponent<LeaderboardComponent>(out var leaderboard))
                (leaderboard.LeaderboardDisplay, leaderboard.PresetUuid) = (Util.ComputeCrc32(dungeon.Display), _component.LeaderboardUuid);
    }

    public static new EndGameMatch? Create(IWorldManager world)
        => EndGameTable.ForTemplate(world.Info.Template) is { } dungeon
            && world.EntityManager.TryCreateEntity(GameModeEntity, out var entity) && entity.TryGetComponent<ClientEndGameComponent>(out var component)
            ? new EndGameMatch(world, dungeon, entity, component) : null;

    private Entity? DoorAt(int[] cell)
        => _world.EntityManager.Entities.FirstOrDefault(entity => entity.TryGetComponent<ClientDoorComponent>(out _)
            && entity.TryGetComponent<TransformComponent>(out var transform)
            && Vector3.Distance(transform.Position, new Vector3(cell[0] + 0.5f, cell[1], cell[2] + 0.5f)) < 1f);

    private static void SetSeal(Entity? door, Action<ClientInteractionComponent> change)
    {
        if (door is not null && door.TryGetComponent<ClientInteractionComponent>(out var interaction))
            change(interaction);
    }

    public override (Vector3 Position, float YawDegrees)? PointFor(Guid? character)
    {
        var place = Math.Max(IndexOf(character), 0);
        var (x, y, z) = _openDoors > 1
            ? (_dungeon.Doors[_openDoors - 1][0], _dungeon.Doors[_openDoors - 1][1], _dungeon.Doors[_openDoors - 1][2] - CheckpointBeforeDoor)
            : (_dungeon.Start[0], _dungeon.Start[1], _dungeon.Start[2]);

        return (new Vector3(x + (place % SpawnColumns - 1) * 2 + 0.5f, y, z - place / SpawnColumns * 2 + 0.5f), 0f);
    }

    private int IndexOf(Guid? character) => character is { } id && _world.Info.Participants is { } participants ? participants.ToList().IndexOf(id) : -1;

    public override bool IsBuildable(Vector3Int voxel)
        => State == EndGameState.InGame
            && _dungeon.Rooms.Take(_openDoors).Any(room => room.Contains(new Vector3(voxel.X, voxel.Y, voxel.Z)))
            && !_dungeon.Doors.Any(door => Math.Abs(voxel.Z - door[2]) <= DoorClearance);

    public override bool MayEdit(int entityId, Vector3Int voxel)
        => IsBuildable(voxel) && (_world.ChunkManager.GetVoxel(voxel) == WorldChunk.Air || _world.ChunkManager.HasEdit(voxel));

    public override bool MayDestroy(Entity device) => State == EndGameState.InGame && _spawners.Exists(spawner => spawner.IsCrystal(device));

    public override int ItemLimit(uint itemCrc) => int.MaxValue;

    public override void Entered(PlayerConnection connection)
    {
        if (connection.CharacterId is not { } character)
            return;

        if (!_heroes.ContainsKey(character))
            _heroes[character] = new Hero { Brought = GainedItems.Count(connection) };

        if (connection.PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects))
        {
            aspects.CanEditMap = true;
            aspects.CanCreateDevices = true;
            aspects.CanDamageDevices = false;
        }

        if (_over)
            connection.ReturnHomeDueUtc = DateTime.UtcNow;
    }

    public bool OpenToOthers(PlayerConnection connection)
    {
        if (State != EndGameState.WaitingForPlayers || connection.CharacterId is not { } character || _world.Definition.GroupLock is not { } group
            || GroupStore.View(character) is not { IsActive: true } view || view.Id != group || view.Leader != character)
            return false;

        IsOpenToOthers = true;
        Console.WriteLine($"[Dungeon] {connection.CharacterName} opens {Queue} {_world.Info.Id} to other players.");
        return true;
    }

    public override void Tick(IEnumerable<PlayerConnection> connections)
    {
        if (_over)
            return;

        var now = DateTime.UtcNow;
        List<PlayerConnection> present = [.. connections.Where(connection => connection.IsPlayerInitialized && !connection.HasLeftForAnotherWorld)];
        List<PlayerConnection> entered = [.. present.Where(connection => connection.HasEnteredGameplay)];

        if (entered.Count == 0)
            return;

        if (_deadlineUtc is not { } deadline)
        {
            Enter(EndGameState.WaitingForPlayers, entered, now);
            return;
        }

        switch (State)
        {
            case EndGameState.WaitingForPlayers:
                Wait(entered, now >= deadline, now);
                break;
            case EndGameState.Begin when entered.Count < MinimumPlayers:
                Enter(EndGameState.WaitingForPlayers, entered, now);
                break;
            case EndGameState.Begin when now >= deadline:
                _component.RunStartTime = RakNet.RakNet.GetTime();
                Enter(EndGameState.InGame, entered, now);
                OpenNextDoor(entered);
                break;
            case EndGameState.InGame:
                Play(present, entered, now);
                break;
            case EndGameState.Failed or EndGameState.Complete when now >= deadline:
                Close(present, now);
                break;
        }
    }

    private void Wait(List<PlayerConnection> entered, bool expired, DateTime now)
    {
        var expected = _world.Info.Participants?.Count ?? 0;
        var isFull = GameQueueTable.Find(Util.ComputeCrc32(Queue)) is { } queue && entered.Count >= queue.Maximum;
        var isReady = entered.Count >= MinimumPlayers && (IsOpenToOthers ? isFull || expired : entered.Count >= expected || expired);

        if (isReady)
        {
            IsOpenToOthers = false;
            Enter(EndGameState.Begin, entered, now);
        }
        else if (expired && IsOpenToOthers)
            SetDeadline(EndGameState.WaitingForPlayers, now);
        else if (expired)
            Enter(EndGameState.Failed, entered, now);
    }

    private void SetDeadline(EndGameState state, DateTime now)
    {
        var seconds = state == EndGameState.InGame ? 0 : EndGameTable.SecondsOf(state);

        _deadlineUtc = now.AddSeconds(seconds);
        _component.TimerExpiryTime = state == EndGameState.InGame ? 0 : RakNet.RakNet.GetTime() + (ulong)(seconds * 1000);
    }

    private void Enter(EndGameState state, List<PlayerConnection> entered, DateTime now)
    {
        SetDeadline(state, now);
        _component.CurrentState = state;
        Console.WriteLine($"[Dungeon] {Queue} {_world.Info.Id}: {state} with {entered.Count} of {_world.Info.Participants?.Count} players.");
    }

    private void Play(List<PlayerConnection> present, List<PlayerConnection> entered, DateTime now)
    {
        CountDeaths(present);

        List<Vector3> positions = [.. entered.Where(connection => !connection.IsDown).Select(connection => Combat.PositionOf(connection.PlayerEntity)).OfType<Vector3>()];

        foreach (var spawner in _spawners)
            spawner.Tick(entered[0].Ai, positions, now);

        if (_openDoors <= _dungeon.Rooms.Count)
        {
            if (_spawners.TrueForAll(spawner => spawner.IsCleared))
                OpenNextDoor(entered);

            return;
        }

        if (positions.Exists(_dungeon.Finish.Contains))
            Complete(entered, now);
    }

    private void OpenNextDoor(List<PlayerConnection> entered)
    {
        var door = _doors[_openDoors];

        SetSeal(door, interaction => (interaction.Sealed, interaction.ArbitrarilySealed, interaction.Enabled) = (false, false, false));

        if (_openDoors + 1 < _doors.Length)
            SetSeal(_doors[_openDoors + 1], interaction => (interaction.Sealed, interaction.ArbitrarilySealed) = (true, false));

        if (door is not null)
            _world.SetDoorOpen(door, true, save: false);

        _spawners.Clear();
        _openDoors++;

        if (_openDoors <= _dungeon.Rooms.Count)
            _spawners.AddRange(_dungeon.Rooms[_openDoors - 1].Spawners.Select(spawner => new DungeonSpawnPoint(_world, spawner)));

        foreach (var connection in entered)
            connection.SendAfterSync(new SealedDoorOpenedNotification());

        Console.WriteLine($"[Dungeon] {Queue} {_world.Info.Id}: door {_openDoors} of {_doors.Length} opens to "
            + $"{(_openDoors <= _dungeon.Rooms.Count ? _dungeon.Rooms[_openDoors - 1].Name : "the last chamber")}.");
    }

    private void CountDeaths(List<PlayerConnection> present)
    {
        foreach (var connection in present)
        {
            if (connection.CharacterId is not { } character || !_heroes.TryGetValue(character, out var hero) || connection.IsDown == hero.IsDead)
                continue;

            hero.IsDead = connection.IsDown;

            if (hero.IsDead)
                GainedItems.Lose(connection, hero.Brought);
        }
    }

    private void Complete(List<PlayerConnection> entered, DateTime now)
    {
        _component.RunEndTime = RakNet.RakNet.GetTime();
        Enter(EndGameState.Complete, entered, now);

        var milliseconds = (int)Math.Min(_component.RunEndTime - _component.RunStartTime, int.MaxValue);

        foreach (var connection in entered)
        {
            JobChallengeProgress.DungeonCompleted(connection);

            if (_component.LeaderboardUuid is { } board && connection.CharacterId is { } character)
            {
                var (_, improved) = LeaderboardStore.SubmitTime(board, character, milliseconds);
                Console.WriteLine($"[Dungeon] {connection.CharacterName} finishes {Queue} in {milliseconds} ms{(improved ? ", a new best time" : "")}.");
            }
        }
    }

    private void Close(List<PlayerConnection> present, DateTime now)
    {
        _over = true;

        foreach (var connection in present)
            connection.ReturnHomeDueUtc = now;

        Console.WriteLine($"[Dungeon] {Queue} {_world.Info.Id} is over.");
    }
}
