using System.Linq;

namespace SkySaga.Game.Managers.World;

public sealed class LogicNetwork(WorldManager world, PlayerConnectionManager connections)
{
    public sealed record StoredWire(uint SourceNodeId, byte OutputPin, byte InputPin, uint? Material);

    public sealed class StoredNode
    {
        public uint? NodeId { get; set; }
        public bool On { get; set; }
        public List<StoredWire> Wires { get; set; } = [];
        public uint? Letter { get; set; }
    }

    private enum NodeKind
    {
        Input,
        Output,
        And,
        Or,
        Xor,
        Not,
        Relay,
        Delay,
        Latch,
        Toggle
    }

    private sealed class Node(Entity entity, ClientLogicComponent logic, StoredNode? stored)
    {
        public Entity Entity { get; } = entity;
        public ClientLogicComponent Logic { get; } = logic;
        public StoredNode? Stored { get; } = stored;
        public NodeKind Kind => (NodeKind)Logic.NodeType;
        public bool On { get; set; }
        public bool PreviousInput { get; set; }
        public DateTime? OffAt { get; set; }
        public float Countdown { get; } = entity.TryGetComponent<ClientLogicNodeDelayComponent>(out var delay) ? delay.CountdownTime : 0f;
    }

    private static readonly TimeSpan Step = TimeSpan.FromSeconds(1 / 12d);

    private const string CastingWand = "CastingWandInventoryItem";
    private const string PressurePadPrefix = "LogicNetwork_Input_PressurePad";
    private const string LetterDevice = "LogicNetwork_Output_3DLetters_A";
    private const string LetterPrefix = "LogicNetwork_Output_3DLetters_";
    private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
    private const int OutputsPerState = 32;
    private const int MaxWiresPerNode = 255;
    private const int MaxStepsPerTick = 12;
    private const float PadReach = 0.3f;
    private const float PadBelow = 0.1f;
    private const float PadAbove = 1.2f;

    private static readonly Dictionary<uint, char> LetterNodes = Letters.ToDictionary(letter => Util.ComputeCrc32(LetterPrefix + letter));

    private readonly Dictionary<int, Node> _nodes = [];
    private readonly HashSet<ulong> _synced = [];
    private readonly HashSet<(int Pad, int Player)> _standing = [];
    private bool[] _outputs = [];
    private uint _nextNodeId;
    private uint _nextOutputId;
    private DateTime? _lastStep;

    public void Reset(IEnumerable<StoredNode> stored)
    {
        _nodes.Clear();
        _synced.Clear();
        _outputs = [];
        _nextOutputId = 0;
        _lastStep = null;
        _nextNodeId = stored.Select(node => node.NodeId + 1 ?? 0).DefaultIfEmpty(0u).Max();
    }

    public void Register(Entity entity, StoredNode? stored)
    {
        if (!entity.TryGetComponent<ClientLogicComponent>(out var logic) || logic.IsInventoryLogicStore || _nodes.ContainsKey(entity.Id))
            return;

        var nodeId = stored?.NodeId ?? _nextNodeId++;

        if (stored is not null)
            stored.NodeId = nodeId;

        logic.NodeId = nodeId;
        logic.OutputBlockIds = [.. Enumerable.Range(0, logic.NumOutputPins).Select(_ => _nextOutputId++)];
        _nodes[entity.Id] = new Node(entity, logic, stored) { On = stored?.On ?? false };
        Array.Resize(ref _outputs, (int)_nextOutputId);
        _synced.Clear();

        if (stored?.Letter is { } letter && entity.TryGetComponent<ClientNodeComponent>(out var model))
            model.NodeCrc = letter;
    }

    public void SetLetter(PlayerConnection connection, int entityId, uint nodeCrc)
    {
        if (!_nodes.TryGetValue(entityId, out var node)
            || node.Entity.Name != LetterDevice
            || !LetterNodes.TryGetValue(nodeCrc, out var letter)
            || !world.CanInteract(node.Entity, connection.CharacterId)
            || !node.Entity.TryGetComponent<ClientNodeComponent>(out var model))
            return;

        model.NodeCrc = nodeCrc;

        if (node.Stored is not null)
        {
            node.Stored.Letter = nodeCrc;
            world.SaveLogic();
        }

        Console.WriteLine($"[Logic] {node.Entity.Name}#{entityId} shows {letter}");
    }

    public void RestoreWires()
    {
        var byId = _nodes.Values.ToDictionary(node => node.Logic.NodeId);

        foreach (var node in _nodes.Values)
        {
            if (node.Stored is null)
                continue;

            List<LogicWire> wires = [];

            foreach (var wire in node.Stored.Wires)
            {
                if (!byId.TryGetValue(wire.SourceNodeId, out var source) || wire.OutputPin >= source.Logic.OutputBlockIds.Count)
                    continue;

                wires.Add(new LogicWire(source.Logic.OutputBlockIds[wire.OutputPin], wire.SourceNodeId, wire.OutputPin, wire.InputPin, wire.Material));
                source.Logic.HasOutputConnection = true;
            }

            node.Logic.InputConnectionList = wires;
        }

        for (var i = 0; i <= _nodes.Count; i++)
            if (!Advance(DateTime.UtcNow))
                break;
    }

    public void WireMap(IReadOnlyList<(Entity Entity, string? Node, List<string> WiredFrom)> devices)
    {
        foreach (var (entity, _, _) in devices)
            Register(entity, null);

        foreach (var (entity, name, wiredFrom) in devices)
        {
            if (!_nodes.TryGetValue(entity.Id, out var target))
                continue;

            List<LogicWire> wires = [];

            foreach (var (source, pin) in wiredFrom.Select((source, pin) => (source, pin)))
            {
                var found = devices.FirstOrDefault(device => device.Node == source).Entity;

                if (found is null || !_nodes.TryGetValue(found.Id, out var node) || node.Logic.OutputBlockIds.Count == 0)
                {
                    Console.WriteLine($"[Logic] {entity.Name} {name} has no map node {source}");
                    continue;
                }

                wires.Add(new LogicWire(node.Logic.OutputBlockIds[0], node.Logic.NodeId, 0, (byte)pin, null));
                node.Logic.HasOutputConnection = true;
            }

            target.Logic.InputConnectionList = wires;
        }
    }

    public void Remove(int entityId)
    {
        if (!_nodes.TryGetValue(entityId, out var node))
            return;

        foreach (var target in _nodes.Values.ToList())
            foreach (var wire in target.Logic.InputConnectionList.Where(wire => target == node || wire.SourceNodeId == node.Logic.NodeId).ToList())
                Disconnect(target, wire, 0);

        _nodes.Remove(entityId);

        foreach (var output in node.Logic.OutputBlockIds)
            _outputs[output] = false;
    }

    public bool IsDriven(Entity entity)
        => _nodes.TryGetValue(entity.Id, out var node) && node.Logic.InputConnectionList.Count > 0;

    public bool IsSwitch(Entity entity)
        => _nodes.TryGetValue(entity.Id, out var node)
            && node is { Kind: NodeKind.Input, Logic.NumInputPins: > 0 }
            && entity.TryGetComponent<ClientInteractionComponent>(out _);

    public void Toggle(Entity entity)
    {
        if (!_nodes.TryGetValue(entity.Id, out var node))
            return;

        node.On = !node.On;

        if (node.Stored is not null)
        {
            node.Stored.On = node.On;
            world.SaveLogic();
        }

        Console.WriteLine($"[Logic] {entity.Name}#{entity.Id} switched {(node.On ? "on" : "off")}");
    }

    public IEnumerable<Entity> Devices => _nodes.Values.Select(node => node.Entity);

    public bool IsSignalled(Entity entity)
        => _nodes.TryGetValue(entity.Id, out var node) && Enumerable.Range(0, node.Logic.NumInputPins).Any(pin => Input(node, pin));

    public void SetActive(Entity entity, bool active)
    {
        if (_nodes.TryGetValue(entity.Id, out var node))
            node.On = active;
    }

    public void Pulse(Entity entity, DateTime now)
    {
        if (!_nodes.TryGetValue(entity.Id, out var node))
            return;

        (node.On, node.OffAt) = (true, now + TimeSpan.FromSeconds(node.Logic.PulseTime));
        Console.WriteLine($"[Logic] {entity.Name}#{entity.Id} pulses for {node.Logic.PulseTime:0.##} s");
    }

    public void AddWire(PlayerConnection connection, LogicNetworkConnection request, uint reason)
    {
        if (!TryResolve(connection, request, out var source, out var target))
            return;

        var wires = target.Logic.InputConnectionList;

        if (wires.Count >= MaxWiresPerNode
            || wires.Any(wire => wire.SourceNodeId == source.Logic.NodeId && wire.OutputPin == request.OutputPin && wire.InputPin == request.InputPin))
            return;

        var added = new LogicWire(source.Logic.OutputBlockIds[(int)request.OutputPin], source.Logic.NodeId, (byte)request.OutputPin, (byte)request.InputPin, request.Material);

        target.Logic.InputConnectionList = [.. wires, added];
        source.Logic.HasOutputConnection = true;
        connections.BroadcastToAll(new AddLogicNetworkConnection { Connection = ToPacket(source, target, added), Reason = reason });
        Store(target);

        if (source.Entity.Name != CastingWand && target.Entity.Name != CastingWand)
            Player.JobChallengeProgress.Wired(connection, source.Entity.Name, target.Entity.Name);

        Console.WriteLine($"[Logic] wired {source.Entity.Name}#{source.Entity.Id}:{added.OutputPin} to {target.Entity.Name}#{target.Entity.Id}:{added.InputPin}");
    }

    public void RemoveWire(PlayerConnection connection, LogicNetworkConnection request, uint reason)
    {
        if (!TryResolve(connection, request, out var source, out var target))
            return;

        foreach (var wire in target.Logic.InputConnectionList
            .Where(wire => wire.SourceNodeId == source.Logic.NodeId && wire.OutputPin == request.OutputPin && wire.InputPin == request.InputPin).ToList())
            Disconnect(target, wire, reason);
    }

    public void Tick(DateTime now)
    {
        foreach (var entity in world.EntityManager.Entities.Where(entity => entity.Name == CastingWand && !_nodes.ContainsKey(entity.Id)).ToList())
            Register(entity, null);

        foreach (var id in _nodes.Keys.Where(id => !world.EntityManager.TryGetEntity(id, out _)).ToList())
            Remove(id);

        if (_nodes.Count == 0)
            return;

        _lastStep ??= now;

        var steps = (int)Math.Min((now - _lastStep.Value) / Step, MaxStepsPerTick);

        if (now - _lastStep.Value > Step * MaxStepsPerTick)
            _lastStep = now;
        else
            _lastStep += Step * steps;

        var changed = false;

        if (steps > 0)
            UpdatePads();

        for (var i = 0; i < steps; i++)
            changed |= Advance(now);

        if (steps > 0)
            DriveDoors();

        Synchronize(changed);
    }

    private void UpdatePads()
    {
        var pads = _nodes.Values.Where(node => node.Entity.Name.StartsWith(PressurePadPrefix, StringComparison.Ordinal)).ToList();

        if (pads.Count == 0)
            return;

        var bodies = connections.GetAllConnections()
            .Where(connection => connection.IsPlayerInitialized)
            .Select(connection => connection.PlayerEntity)
            .Concat(world.EntityManager.Entities.Where(entity => entity.TryGetComponent<ClientEnemyAiComponent>(out _)))
            .Where(body => !body.TryGetComponent<ClientHealthComponent>(out var health) || !health.IsDead)
            .Select(Combat.PositionOf)
            .OfType<Vector3>()
            .ToList();

        foreach (var pad in pads)
        {
            var pressed = PadCells(pad.Entity).Any(cell => bodies.Any(body => IsOn(cell, body)));

            if (pressed != pad.On)
                Console.WriteLine($"[Logic] {pad.Entity.Name}#{pad.Entity.Id} {(pressed ? "pressed" : "released")}");

            pad.On = pressed;

            if (!pad.Logic.HasOutputConnection)
                continue;

            foreach (var connection in connections.GetAllConnections().Where(connection => connection.IsPlayerInitialized).ToList())
            {
                var standing = Combat.PositionOf(connection.PlayerEntity) is Vector3 body && PadCells(pad.Entity).Any(cell => IsOn(cell, body));

                if (!standing)
                    _standing.Remove((pad.Entity.Id, connection.PlayerEntity.Id));
                else if (_standing.Add((pad.Entity.Id, connection.PlayerEntity.Id)))
                    Player.JobChallengeProgress.Simple(connection, "LogicNetworkTriggerPressurePad");
            }
        }
    }

    private static List<Vector3Int> PadCells(Entity pad)
        => pad.TryGetComponent<ClientVoxelLinkComponent>(out var voxels) && pad.TryGetComponent<TransformComponent>(out var transform)
            ? [.. voxels.GetWorldVoxels(transform.Position, transform.YawDegrees).Select(voxel => voxel.Position)]
            : [];

    private static bool IsOn(Vector3Int cell, Vector3 body)
        => body.X >= cell.X - PadReach && body.X <= cell.X + 1 + PadReach
            && body.Z >= cell.Z - PadReach && body.Z <= cell.Z + 1 + PadReach
            && body.Y >= cell.Y - PadBelow && body.Y <= cell.Y + PadAbove;

    private bool Input(Node node, int pin)
        => node.Logic.InputConnectionList.Any(wire => wire.InputPin == pin && _outputs[wire.OutputId]);

    private bool Advance(DateTime now)
    {
        var next = (bool[])_outputs.Clone();

        foreach (var node in _nodes.Values)
        {
            if (node.Logic.OutputBlockIds.Count == 0)
                continue;

            var value = Evaluate(node, now);

            foreach (var output in node.Logic.OutputBlockIds)
                next[output] = value;
        }

        var changed = !next.AsSpan().SequenceEqual(_outputs);
        _outputs = next;
        return changed;
    }

    private bool Evaluate(Node node, DateTime now)
    {
        switch (node.Kind)
        {
            case NodeKind.Input:
                if (node.OffAt is { } pulseEnd && now >= pulseEnd)
                    (node.On, node.OffAt) = (false, null);

                return node.On;

            case NodeKind.Output:
                return node.On;

            case NodeKind.And:
                return Input(node, 0) && Input(node, 1);

            case NodeKind.Or:
                return Input(node, 0) || Input(node, 1);

            case NodeKind.Xor:
                return Input(node, 0) ^ Input(node, 1);

            case NodeKind.Not:
                return !Input(node, 0);

            case NodeKind.Relay:
                return Input(node, 0);

            case NodeKind.Delay:
                if (Input(node, 0))
                    (node.On, node.OffAt) = (true, null);
                else if (node.On && node.OffAt is null)
                    node.OffAt = now + TimeSpan.FromSeconds(node.Countdown);
                else if (node.On && now > node.OffAt)
                    (node.On, node.OffAt) = (false, null);

                return node.On;

            case NodeKind.Latch:
                node.On = (node.On || Input(node, 0)) && !Input(node, 1);
                return node.On;

            case NodeKind.Toggle:
                var input = Input(node, 0);

                if (input && !node.PreviousInput)
                    node.On = !node.On;

                node.PreviousInput = input;
                return node.On;

            default:
                return false;
        }
    }

    private void DriveDoors()
    {
        foreach (var node in _nodes.Values.Where(node => node.Kind == NodeKind.Output && node.Logic.InputConnectionList.Count > 0))
        {
            var open = Input(node, 0);

            if (node.Entity.TryGetComponent<ClientDoorComponent>(out var door) && door.DoorOpen != open && world.SetDoorOpen(node.Entity, open, save: false))
                Console.WriteLine($"[Logic] {node.Entity.Name}#{node.Entity.Id} {(open ? "opened" : "closed")}");
        }
    }

    private void Synchronize(bool changed)
    {
        SyncLogicNetwork? packet = null;

        foreach (var connection in connections.GetAllConnections().Where(connection => connection.IsPlayerInitialized).ToList())
            if (_synced.Add(connection.Guid.g) || changed)
                connection.Send(packet ??= BuildSync());
    }

    private SyncLogicNetwork BuildSync()
    {
        var states = new ulong[(_outputs.Length + OutputsPerState - 1) / OutputsPerState];

        for (var i = 0; i < _outputs.Length; i++)
            if (_outputs[i])
                states[i / OutputsPerState] |= 3UL << (i % OutputsPerState * 2);

        return new SyncLogicNetwork { Timestamp = RakNet.RakNet.GetTime(), OutputCount = (uint)_outputs.Length, States = [.. states] };
    }

    private bool TryResolve(PlayerConnection connection, LogicNetworkConnection request, out Node source, out Node target)
    {
        target = null!;

        return _nodes.TryGetValue((int)request.SourceEntityId, out source!)
            && _nodes.TryGetValue((int)request.TargetEntityId, out target!)
            && request.OutputPin < source.Logic.OutputBlockIds.Count
            && request.InputPin < target.Logic.NumInputPins
            && CanEdit(connection, source)
            && CanEdit(connection, target);
    }

    private static bool CanEdit(PlayerConnection connection, Node node)
        => node.Entity.Name == CastingWand
            ? connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory) && inventory.InventoryEntityList.Contains(node.Entity.Id)
            : ExecuteEntityAction.CanPickUp(connection, node.Entity);

    private void Disconnect(Node target, LogicWire wire, uint reason)
    {
        target.Logic.InputConnectionList = [.. target.Logic.InputConnectionList.Where(other => other != wire)];

        if (_nodes.Values.FirstOrDefault(node => node.Logic.NodeId == wire.SourceNodeId) is { } source)
        {
            source.Logic.HasOutputConnection = _nodes.Values.Any(node => node.Logic.InputConnectionList.Any(other => other.SourceNodeId == wire.SourceNodeId));
            connections.BroadcastToAll(new RemoveLogicNetworkConnection { Connection = ToPacket(source, target, wire), Reason = reason });
        }

        Store(target);

        Console.WriteLine($"[Logic] unwired output {wire.OutputId} from {target.Entity.Name}#{target.Entity.Id}:{wire.InputPin}");
    }

    private void Store(Node node)
    {
        if (node.Stored is null)
            return;

        var saved = _nodes.Values.Where(other => other.Stored is not null).Select(other => other.Logic.NodeId).ToHashSet();

        node.Stored.Wires = [.. node.Logic.InputConnectionList
            .Where(wire => saved.Contains(wire.SourceNodeId))
            .Select(wire => new StoredWire(wire.SourceNodeId, wire.OutputPin, wire.InputPin, wire.Material))];
        world.SaveLogic();
    }

    private static LogicNetworkConnection ToPacket(Node source, Node target, LogicWire wire) => new()
    {
        OutputId = wire.OutputId,
        SourceEntityId = (uint)source.Entity.Id,
        OutputPin = wire.OutputPin,
        TargetEntityId = (uint)target.Entity.Id,
        InputPin = wire.InputPin,
        Material = wire.Material
    };
}
