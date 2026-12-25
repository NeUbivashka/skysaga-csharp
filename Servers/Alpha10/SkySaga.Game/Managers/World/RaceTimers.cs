using System.Linq;
using SkySaga.Data.Entities;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.World;

public sealed class RaceTimers(WorldManager world, PlayerConnectionManager connections)
{
    private const string ManagerEntity = "RaceTimerManager";
    private const string StartGate = "RaceTimerStart";
    private const string EndGate = "RaceTimerEnd";
    private const string CheckpointGate = "RaceTimerCheckpoint";
    private const float GateHeight = 4f;
    private const float Below = 0.1f;
    private const float Reach = 0.3f;
    private const float LongestStep = 8f;

    private readonly Dictionary<Guid, Vector3> _positions = [];
    private ClientRaceTimerComponent? _timer;

    public bool IsComplete => world.Logic.Devices.Any(device => device.Name == StartGate) && world.Logic.Devices.Any(device => device.Name == EndGate);

    public void Spawn()
    {
        _positions.Clear();
        _timer = world.Info.IsIsland && world.EntityManager.TryCreateEntity(ManagerEntity, out var manager)
            && manager.TryGetComponent<ClientRaceTimerComponent>(out var timer) ? timer : null;
    }

    public void Tick()
    {
        if (_timer is null)
            return;

        var gates = world.Logic.Devices.Where(device => device.Name is StartGate or EndGate or CheckpointGate).ToList();
        var checkpoints = gates.Where(gate => gate.Name == CheckpointGate).Take(ClientRaceTimerComponent.MaxCheckpoints).Select(gate => gate.Id).ToHashSet();
        var isComplete = gates.Any(gate => gate.Name == StartGate) && gates.Any(gate => gate.Name == EndGate);

        _timer.NumOfCheckpoints = (byte)checkpoints.Count;

        if (isComplete)
            _timer.LeaderboardUuid ??= LeaderboardStore.Board(world.Info.PublicId, LeaderboardKind.Race, world.Info.IsCopy);

        var present = connections.GetAllConnections().Where(connection => connection is { IsPlayerInitialized: true, CharacterId: not null }).ToList();
        var characters = present.Select(connection => connection.CharacterId!.Value).ToHashSet();

        foreach (var gone in _positions.Keys.Where(character => !characters.Contains(character)).ToList())
            _positions.Remove(gone);

        var racers = _timer.CurrentRaceStartTimes.Where(racer => isComplete && characters.Contains(racer.Character)).ToArray();

        if (racers.Length != _timer.CurrentRaceStartTimes.Length)
            _timer.CurrentRaceStartTimes = racers;

        foreach (var connection in present)
            Follow(connection, connection.CharacterId!.Value, gates, checkpoints, isComplete);
    }

    private void Follow(PlayerConnection connection, Guid character, List<Entity> gates, HashSet<int> checkpoints, bool isComplete)
    {
        if (Combat.PositionOf(connection.PlayerEntity) is not { } position)
            return;

        var known = _positions.TryGetValue(character, out var previous);
        _positions[character] = position;

        if (!known || previous == position || connection.PlayerEntity.TryGetComponent<ClientHealthComponent>(out var health) && health.IsDead)
            return;

        var jumped = Vector3.Distance(previous, position) > LongestStep;

        foreach (var gate in gates.Select(gate => (Gate: gate, At: EntryOf(gate, previous, position, jumped)))
            .Where(entry => entry.At is not null).OrderBy(entry => entry.At).Select(entry => entry.Gate))
        {
            world.Logic.Pulse(gate, DateTime.UtcNow);

            if (isComplete)
                Passed(connection, character, gate, checkpoints);
        }
    }

    private static float? EntryOf(Entity gate, Vector3 from, Vector3 to, bool jumped)
    {
        if (BoundsOf(gate) is not var (min, max) || Contains(min, max, from))
            return null;

        return jumped ? Contains(min, max, to) ? 1f : null : Entry(min, max, from, to);
    }

    private void Passed(PlayerConnection connection, Guid character, Entity gate, HashSet<int> checkpoints)
    {
        var racers = _timer!.CurrentRaceStartTimes;
        var racer = racers.FirstOrDefault(racer => racer.Character == character);
        var others = racers.Where(other => other != racer);

        switch (gate.Name)
        {
            case StartGate when racer is not null || racers.Length < ClientRaceTimerComponent.MaxRacers:
                _timer.CurrentRaceStartTimes = [.. others, new Racer(character, RakNet.RakNet.GetTime(), [])];
                Console.WriteLine($"[Race] {connection.CharacterName} starts, {checkpoints.Count} checkpoints.");
                break;

            case CheckpointGate when racer is not null && checkpoints.Contains(gate.Id) && !racer.Checkpoints.Contains(gate.Id):
                _timer.CurrentRaceStartTimes = [.. others, racer with { Checkpoints = [.. racer.Checkpoints, gate.Id] }];
                Console.WriteLine($"[Race] {connection.CharacterName} passes checkpoint {gate.Id}.");
                break;

            case EndGate when racer is not null && checkpoints.All(racer.Checkpoints.Contains):
                Finish(connection, character, (int)Math.Min(RakNet.RakNet.GetTime() - racer.StartedAt, int.MaxValue));
                _timer.CurrentRaceStartTimes = [.. others];
                break;
        }
    }

    private void Finish(PlayerConnection connection, Guid character, int milliseconds)
    {
        var (first, improved) = LeaderboardStore.SubmitTime(_timer!.LeaderboardUuid!.Value, character, milliseconds);

        Console.WriteLine($"[Race] {connection.CharacterName} finishes in {milliseconds} ms{(improved ? ", own record" : "")}.");
        connection.Send(new EndRace { RaceUuid = character, Result = milliseconds });
        JobChallengeProgress.RaceCompleted(connection);

        if (first && world.Info is { IsCopy: true, OwnerCharacterId: { } owner } && owner != character
            && connection.Server.Worlds.Loaded.SelectMany(loaded => loaded.Connections.GetAllConnections())
                .FirstOrDefault(other => other.CharacterId == owner && other.IsPlayerInitialized && !other.HasLeftForAnotherWorld) is { } online)
            JobChallengeProgress.Simple(online, "RaceLeaderboardEntries");
    }

    private static (Vector3 Min, Vector3 Max)? BoundsOf(Entity gate)
    {
        if (!gate.TryGetComponent<ClientVoxelLinkComponent>(out var voxels) || !gate.TryGetComponent<TransformComponent>(out var transform))
            return null;

        var cells = voxels.GetWorldVoxels(transform.Position, transform.YawDegrees).Select(voxel => voxel.Position).ToList();

        return cells.Count == 0 ? null
            : (new Vector3(cells.Min(cell => cell.X) - Reach, cells.Min(cell => cell.Y) - Below, cells.Min(cell => cell.Z) - Reach),
                new Vector3(cells.Max(cell => cell.X) + 1 + Reach, cells.Min(cell => cell.Y) + GateHeight, cells.Max(cell => cell.Z) + 1 + Reach));
    }

    private static bool Contains(Vector3 min, Vector3 max, Vector3 point)
        => point.X >= min.X && point.X <= max.X && point.Y >= min.Y && point.Y <= max.Y && point.Z >= min.Z && point.Z <= max.Z;

    private static float? Entry(Vector3 min, Vector3 max, Vector3 from, Vector3 to)
    {
        var (enter, leave) = (0f, 1f);

        foreach (var (low, high, start, end) in new[] { (min.X, max.X, from.X, to.X), (min.Y, max.Y, from.Y, to.Y), (min.Z, max.Z, from.Z, to.Z) })
        {
            var step = end - start;

            if (step == 0f)
            {
                if (start < low || start > high)
                    return null;

                continue;
            }

            var (near, far) = ((low - start) / step, (high - start) / step);
            enter = Math.Max(enter, Math.Min(near, far));
            leave = Math.Min(leave, Math.Max(near, far));
        }

        return enter <= leave ? enter : null;
    }
}
