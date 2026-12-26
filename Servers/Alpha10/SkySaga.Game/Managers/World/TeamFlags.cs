using System.Linq;

namespace SkySaga.Game.Managers.World;

public readonly record struct FlagCapture(uint Team, PlayerConnection? By, bool TakenFromBase);

public sealed class TeamFlags
{
    private const float RestHeight = 0.25f;
    private const float BaseHeight = 4f;
    private const float Reach = 6f;
    private const float ThrowDistance = 6f;
    private const float ThrowSpeed = 8f;
    private const float ThrowLift = 4f;
    private const float FallSpeed = 3f;
    private const float ThrowStep = 0.25f;
    private const float HandHeight = 1.5f;
    private const int GroundSearchDepth = 16;
    private const uint LeftHand = (uint)ClientEquippedItemComponent.Slot.LeftHand;
    private const uint RightHand = (uint)ClientEquippedItemComponent.Slot.RightHand;
    public const int CarrySlot = (int)ClientEquippedItemComponent.Slot.Device;

    private static readonly string[] Items = ["PVP_Flag_Red", "PVP_Flag_Blue"];
    private static readonly string[] Pickups = ["PVPFlagPickup_Red", "PVPFlagPickup_Blue"];

    private readonly record struct HeldItem(ushort Item, Guid? Uuid, uint?[]? Materials, uint? TeachItem, Guid? Detail, int? BlockId);

    private sealed class Flag(uint team, FlagSpot spot, ClientPvPBaseComponent zone)
    {
        public uint Team => team;
        public FlagSpot Spot => spot;
        public ClientPvPBaseComponent Zone => zone;
        public int ItemId { get; set; }
        public int PickupId { get; set; }
        public Guid? Carrier { get; set; }
        public int CarrierId { get; set; }
        public Guid? LastCarrier { get; set; }
        public HeldItem[] PreviousHands { get; set; } = [];
        public bool IsHome { get; set; }
        public bool TakenFromBase { get; set; }
        public Vector3 Position { get; set; }
        public DateTime? ReturnsAt { get; set; }
        public PvPFlagEvent LastEvent { get; set; } = PvPFlagEvent.Returned;
    }

    private readonly IWorldManager _world;
    private readonly FlagRules _rules;
    private readonly ClientCtfComponent _component;
    private readonly Func<Guid?, uint> _teamOf;
    private readonly Action<uint> _stolen;
    private readonly List<Flag> _flags = [];

    public TeamFlags(IWorldManager world, FlagRules rules, ClientCtfComponent component, Func<Guid?, uint> teamOf, Action<uint> stolen)
    {
        _world = world;
        _rules = rules;
        _component = component;
        _teamOf = teamOf;
        _stolen = stolen;
        component.FlagResetOnGroundTime = (byte)rules.ReturnFromGroundSeconds;
        component.FlagResetOnCaptureTime = (byte)rules.ReturnAfterCaptureSeconds;

        for (var team = TeamComponent.Red; team <= TeamComponent.Blue; team++)
        {
            var spot = rules.Spots[team];

            if (!world.EntityManager.TryCreateEntity("PVPBase", out var entity) || !entity.TryGetComponent<ClientPvPBaseComponent>(out var zone))
                throw new InvalidOperationException("The PVPBase template is missing.");

            zone.Dimensions = new Vector3Int(rules.ZoneSize, 1, rules.ZoneSize);

            if (entity.TryGetComponent<TeamComponent>(out var owner))
                owner.TeamIndex = team;

            if (entity.TryGetComponent<TransformComponent>(out var transform))
            {
                transform.Position = spot.Position;
                transform.YawDegrees = spot.Yaw;
            }

            var flag = new Flag(team, spot, zone);

            _flags.Add(flag);
            PutHome(flag, null);
        }

        Publish();
    }

    public bool IsCarriedBy(int entityId) => _flags.Exists(flag => flag.Carrier is not null && flag.CarrierId == entityId);

    public bool Assigned(PlayerConnection connection, Entity pickup, bool isRunning)
    {
        if (_flags.Find(flag => flag.PickupId == pickup.Id) is not { } flag || !pickup.TryGetComponent<ClientResourcePickupComponent>(out var component))
            return false;

        if (component.OwningEntity == 0 && isRunning && MayTake(connection, flag))
            component.OwningEntity = connection.PlayerEntity.Id;

        Console.WriteLine($"[TeamFlags] {connection.CharacterName} reaches for {Items[flag.Team]}: owner {component.OwningEntity}.");
        return true;
    }

    private bool MayTake(PlayerConnection connection, Flag flag)
        => !connection.IsDown
            && _teamOf(connection.CharacterId) is var team && team != TeamComponent.NoTeam && team != flag.Team
            && !IsCarriedBy(connection.PlayerEntity.Id)
            && Combat.PositionOf(connection.PlayerEntity) is { } position && Vector3.Distance(position, flag.Position) <= Reach;

    public bool Collected(PlayerConnection connection, Entity pickup, bool isRunning)
    {
        if (_flags.Find(flag => flag.PickupId == pickup.Id) is not { } flag || !pickup.TryGetComponent<ClientResourcePickupComponent>(out var component))
            return false;

        if (component.OwningEntity != connection.PlayerEntity.Id)
            return true;

        if (!isRunning || !MayTake(connection, flag) || !Hold(connection, flag))
        {
            component.OwningEntity = 0;
            return true;
        }

        RemovePickup(flag, connection.PlayerConnectionManager);
        flag.TakenFromBase = flag.IsHome;

        if (flag.IsHome)
            _stolen(flag.Team);

        flag.IsHome = false;
        flag.Carrier = connection.CharacterId;
        flag.LastCarrier = connection.CharacterId;
        flag.CarrierId = connection.PlayerEntity.Id;
        flag.ReturnsAt = null;
        flag.LastEvent = PvPFlagEvent.Taken;
        Publish();
        Console.WriteLine($"[TeamFlags] {connection.CharacterName} has {Items[flag.Team]}, from the base {flag.TakenFromBase}.");
        return true;
    }

    private bool Hold(PlayerConnection connection, Flag flag)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            || inventory.InventoryEntityList[CarrySlot] != 0
            || !connection.PlayerEntity.TryGetComponent<ClientEquippedItemComponent>(out var equipped)
            || !_world.EntityManager.TryGetEntity(flag.ItemId, out var item)
            || !item.TryGetComponent<InventoryItemComponent>(out var component))
            return false;

        List<int> list = [.. inventory.InventoryEntityList];
        list[CarrySlot] = flag.ItemId;
        inventory.InventoryEntityList = list;
        flag.PreviousHands = [HeldIn(equipped, LeftHand, connection.LeftHandBlockId), HeldIn(equipped, RightHand, connection.RightHandBlockId)];

        var uuid = Guid.TryParse(component.InventorySlotData.ItemUUID, out var parsed) ? parsed : (Guid?)null;
        var index = ItemTable.IndexOf(component.InventorySlotData.Name ?? 0);

        equipped.SetSlot(LeftHand, index, uuid, ResourcePickups.MaterialsOf(item));
        equipped.SetSlot(RightHand, index, uuid, ResourcePickups.MaterialsOf(item));
        connection.LeftHandBlockId = null;
        connection.RightHandBlockId = null;
        return true;
    }

    private static HeldItem HeldIn(ClientEquippedItemComponent equipped, uint hand, int? blockId)
        => new(equipped.EquippedItems[hand], equipped.EquippedItemUuids[hand], equipped.EquippedItemMaterials[hand], equipped.EquippedItemTeachItems[hand], equipped.EquippedItemDetails[hand], blockId);

    private bool IsOwned(ClientInventoryComponent inventory, HeldItem held)
        => ItemIdentity.SlotOf(_world.EntityManager, inventory, new InventoryItemRef
        {
            Kind = held.Item,
            Amounts = [.. held.Materials ?? []],
            TeachItemCrc = held.TeachItem,
            ItemUuid = held.Uuid,
            DetailUuid = held.Detail,
        }) >= 0;

    private void LetGo(PlayerConnection connection, Flag flag)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return;

        if (inventory.InventoryEntityList.Contains(flag.ItemId))
            inventory.InventoryEntityList = [.. inventory.InventoryEntityList.Select(id => id == flag.ItemId ? 0 : id)];

        if (!connection.PlayerEntity.TryGetComponent<ClientEquippedItemComponent>(out var equipped))
            return;

        for (var hand = LeftHand; hand <= RightHand && hand < flag.PreviousHands.Length; hand++)
        {
            var held = IsOwned(inventory, flag.PreviousHands[hand]) ? flag.PreviousHands[hand] : default;

            equipped.SetSlot(hand, held.Item, held.Uuid, held.Materials, held.TeachItem, held.Detail);

            if (hand == LeftHand)
                connection.LeftHandBlockId = held.BlockId;
            else
                connection.RightHandBlockId = held.BlockId;
        }

        flag.PreviousHands = [];
    }

    public bool Threw(PlayerConnection connection, int itemId, Vector3 aim)
    {
        if (CarriedItem(connection, itemId) is not { } flag || connection.IsDown)
            return false;

        var start = (Combat.PositionOf(connection.PlayerEntity) ?? flag.Position) + new Vector3(0, HandHeight, 0);
        var across = new Vector3(aim.X, 0, aim.Z);
        var step = across.LengthSquared() > 0 ? Vector3.Normalize(across) * ThrowStep : Vector3.Zero;
        var end = start;

        for (var travelled = ThrowStep; travelled <= ThrowDistance && IsFree(end + step); travelled += ThrowStep)
            end += step;

        Drop(flag, connection, start, end, new Vector3(step.X, 0, step.Z) / ThrowStep * ThrowSpeed + new Vector3(0, ThrowLift, 0));
        return true;
    }

    public bool Dropped(PlayerConnection connection, int itemId)
    {
        if (CarriedItem(connection, itemId) is not { } flag)
            return false;

        DropHere(flag, connection);
        return true;
    }

    public void Dropped(PlayerConnection connection)
    {
        foreach (var flag in _flags.Where(flag => flag.Carrier is not null && flag.CarrierId == connection.PlayerEntity.Id).ToList())
            DropHere(flag, connection);
    }

    private Flag? CarriedItem(PlayerConnection connection, int itemId)
        => _flags.Find(flag => flag.ItemId == itemId && flag.Carrier is not null && flag.CarrierId == connection.PlayerEntity.Id);

    private void DropHere(Flag flag, PlayerConnection connection)
    {
        var start = flag.Position + new Vector3(0, HandHeight, 0);

        Drop(flag, connection, start, start, new Vector3(0, ThrowLift / 2, 0));
    }

    private void Drop(Flag flag, PlayerConnection connection, Vector3 start, Vector3 end, Vector3 velocity)
    {
        LetGo(connection, flag);
        Drop(flag, connection.PlayerConnectionManager, start, end, velocity);
    }

    private void Drop(Flag flag, PlayerConnectionManager connections, Vector3 start, Vector3 end, Vector3 velocity)
    {
        flag.Carrier = null;
        flag.CarrierId = 0;

        if (GroundBelow(end) is not { } ground)
        {
            flag.LastEvent = PvPFlagEvent.Returned;
            PutHome(flag, connections);
            Publish();
            return;
        }

        flag.LastEvent = PvPFlagEvent.Dropped;
        flag.ReturnsAt = DateTime.UtcNow.AddSeconds(_rules.ReturnFromGroundSeconds);
        PlacePickup(flag, connections, new Vector3(end.X, ground + RestHeight, end.Z), start, velocity);
        Publish();
        Console.WriteLine($"[TeamFlags] {Items[flag.Team]} lies at {flag.Position}.");
    }

    private bool IsFree(Vector3 position) => Voxel(position) == WorldChunk.Air;

    private byte Voxel(Vector3 position)
        => RunActionListReceived.GetWorldVoxel(_world, new Vector3Int((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y), (int)MathF.Floor(position.Z)));

    private float? GroundBelow(Vector3 position)
    {
        for (var y = (int)MathF.Floor(position.Y); y >= Math.Max(0, position.Y - GroundSearchDepth); y--)
            if (Voxel(position with { Y = y }) != WorldChunk.Air)
                return y + 1;

        return null;
    }

    private void PutHome(Flag flag, PlayerConnectionManager? connections)
    {
        flag.IsHome = true;
        flag.Carrier = null;
        flag.CarrierId = 0;
        flag.ReturnsAt = null;
        PlacePickup(flag, connections, flag.Spot.Position + new Vector3(0, RestHeight, 0), null, Vector3.Zero);
    }

    private void PlacePickup(Flag flag, PlayerConnectionManager? connections, Vector3 target, Vector3? start, Vector3 velocity)
    {
        RemovePickup(flag, connections);

        if (!_world.EntityManager.TryGetEntity(flag.ItemId, out _))
        {
            var item = PlayerInitializer.CreateInventoryItem(_world.EntityManager, Util.ComputeCrc32(Items[flag.Team]), 1)
                ?? throw new InvalidOperationException($"{Items[flag.Team]} cannot be created.");

            flag.ItemId = item.Id;
            Announce(item, connections);
        }

        if (!_world.EntityManager.TryCreateEntity(Pickups[flag.Team], out var pickup) || !pickup.TryGetComponent<ClientResourcePickupComponent>(out var component))
            throw new InvalidOperationException($"The {Pickups[flag.Team]} template is missing.");

        component.InventoryItemEntity = flag.ItemId;
        component.StartPosition = start ?? Vector3.Zero;
        component.StartVelocity = velocity;
        component.TargetPosition = target;
        component.TargetVelocity = start is null ? Vector3.Zero : new Vector3(0, -FallSpeed, 0);

        if (pickup.TryGetComponent<TransformComponent>(out var transform))
            transform.Position = target;

        flag.PickupId = pickup.Id;
        flag.Position = target;
        Announce(pickup, connections);
    }

    private static void Announce(Entity entity, PlayerConnectionManager? connections)
        => connections?.BroadcastToAll(new EntityAdd { Id = entity.Id, NameHash = Util.ComputeCrc32(entity.Name), SyncData = entity.GetSyncData(newEntity: true) });

    private void RemovePickup(Flag flag, PlayerConnectionManager? connections)
    {
        if (flag.PickupId == 0)
            return;

        _world.EntityManager.RemoveEntity(flag.PickupId);
        connections?.BroadcastToAll(new EntityRemoved { Id = flag.PickupId });
        flag.PickupId = 0;
    }

    public void Reset(IReadOnlyList<PlayerConnection> present)
    {
        if (present.Count == 0)
            return;

        foreach (var flag in _flags)
        {
            if (present.FirstOrDefault(connection => connection.PlayerEntity.Id == flag.CarrierId) is { } carrier)
                LetGo(carrier, flag);

            flag.LastCarrier = null;
            flag.LastEvent = PvPFlagEvent.Returned;

            if (!flag.IsHome || PickupOf(flag)?.OwningEntity != 0)
                PutHome(flag, present[0].PlayerConnectionManager);
        }

        Publish();
    }

    private ClientResourcePickupComponent? PickupOf(Flag flag)
        => _world.EntityManager.TryGetEntity(flag.PickupId, out var pickup) && pickup.TryGetComponent<ClientResourcePickupComponent>(out var component) ? component : null;

    public List<FlagCapture> Tick(IReadOnlyList<PlayerConnection> present, DateTime now)
    {
        List<FlagCapture> captures = [];

        if (present.Count == 0)
            return captures;

        var connections = present[0].PlayerConnectionManager;

        foreach (var flag in _flags)
        {
            if (flag.Carrier is not null)
                Follow(flag, present.FirstOrDefault(connection => connection.PlayerEntity.Id == flag.CarrierId), connections);
            else if (PickupOf(flag) is { OwningEntity: not 0 } pickup && !present.Any(connection => connection.PlayerEntity.Id == pickup.OwningEntity && !connection.IsDown))
                pickup.OwningEntity = 0;

            if (flag.ReturnsAt <= now)
            {
                flag.LastEvent = PvPFlagEvent.Returned;
                PutHome(flag, connections);
                Console.WriteLine($"[TeamFlags] {Items[flag.Team]} is back in its base.");
            }
        }

        foreach (var flag in _flags)
        {
            var target = _flags.Find(other => other.Team != flag.Team)!;

            if (flag.IsHome || flag.LastEvent == PvPFlagEvent.Captured || !target.IsHome || !IsInZone(target, flag.Position))
                continue;

            var by = present.FirstOrDefault(connection => connection.CharacterId == flag.LastCarrier);

            if (flag.Carrier is not null && by is not null)
                LetGo(by, flag);

            RemovePickup(flag, connections);
            flag.Carrier = null;
            flag.CarrierId = 0;
            flag.LastEvent = PvPFlagEvent.Captured;
            flag.ReturnsAt = now.AddSeconds(_rules.ReturnAfterCaptureSeconds);
            captures.Add(new FlagCapture(target.Team, by, flag.TakenFromBase));
        }

        Publish();
        return captures;
    }

    private void Follow(Flag flag, PlayerConnection? carrier, PlayerConnectionManager connections)
    {
        if (carrier is null)
        {
            Drop(flag, connections, flag.Position, flag.Position, Vector3.Zero);
            return;
        }

        if (!carrier.IsDown && Combat.PositionOf(carrier.PlayerEntity) is { } position)
            flag.Position = position;

        if (carrier.IsDown || !carrier.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory) || inventory.InventoryEntityList[CarrySlot] != flag.ItemId)
            DropHere(flag, carrier);
    }

    private bool IsInZone(Flag home, Vector3 position)
    {
        var offset = position - home.Spot.Position;

        return MathF.Abs(offset.X) <= _rules.ZoneSize / 2f && MathF.Abs(offset.Z) <= _rules.ZoneSize / 2f && offset.Y > -1 && offset.Y < BaseHeight;
    }

    private void Publish()
    {
        _component.TeamFlagData = [.. _flags.Select(flag => new TeamFlagData(flag.ItemId, flag.CarrierId, flag.PickupId, flag.LastEvent))];

        foreach (var flag in _flags)
        {
            flag.Zone.OwnFlagInBase = flag.IsHome;
            flag.Zone.OppositeFlagInBase = _flags.Exists(other => other.Team != flag.Team && !other.IsHome && other.LastEvent != PvPFlagEvent.Captured && IsInZone(flag, other.Position));
        }
    }
}