using System.Linq;

namespace SkySaga.Game.Managers.World;

public sealed class WorldInstance : IDisposable
{
    private static readonly TimeSpan AutosaveInterval = TimeSpan.FromSeconds(15);

    private DateTime _lastAutosaveUtc = DateTime.UtcNow;

    public WorldInfo Info { get; }
    public PlayerConnectionManager Connections { get; } = new();
    public WorldManager Manager { get; }
    public PlayerInitializer PlayerInitializer { get; }
    public AiManager Ai { get; }
    public ChatCommands Commands { get; }
    public DateTime EmptySince { get; private set; } = DateTime.UtcNow;

    public WorldInstance(WorldInfo info)
    {
        Info = info;
        Manager = new WorldManager(info, Connections);
        PlayerInitializer = new PlayerInitializer(Manager);
        Ai = new AiManager(Manager, Connections);
        Commands = new ChatCommands(Manager, Connections);
    }

    public bool WasVisited { get; private set; }

    public bool IsEmpty => !Connections.GetAllConnections().Any();

    public void Join(PlayerConnection connection)
    {
        if (IsEmpty)
            Manager.RestoreOreVeins();

        WasVisited = true;
        Connections.AddConnection(connection.Guid.g, connection);
    }

    public void Leave(PlayerConnection connection)
    {
        Connections.RemoveConnection(connection.Guid.g);

        if (IsEmpty)
            EmptySince = DateTime.UtcNow;
    }

    public void Tick()
    {
        Manager.ReloadChangedTemplate();

        if (IsEmpty)
            return;

        Ai.Tick();
        Manager.RegenerateVoxels(DateTime.UtcNow);
        Manager.Logic.Tick(DateTime.UtcNow);
        Manager.Races.Tick();
        Ai.Devices.Tick(DateTime.UtcNow);
        Manager.Match?.Tick(Connections.GetAllConnections());
        SyncEntities();
        Connections.FlushRemovedAfterSync();

        foreach (var connection in Connections.GetAllConnections().ToList())
            connection.Tick();

        Autosave();
    }

    public void SyncBeforeEntering(PlayerConnection entering)
        => SyncEntities(entering, [.. Manager.InventoryFirst([entering.PlayerEntity]).Select(entity => entity.Id)]);

    private void SyncEntities(PlayerConnection? entering = null, HashSet<int>? skipped = null)
    {
        var receivers = Connections.GetAllConnections().Where(connection => connection.IsPlayerInitialized && connection != entering).ToList();
        var owners = receivers.ToDictionary(connection => connection.PlayerEntity.Id);

        foreach (var entity in Manager.EntityManager.Entities)
        {
            if (!entity.SyncRequired || skipped?.Contains(entity.Id) == true)
                continue;

            if (!owners.TryGetValue(entity.Id, out var owner))
            {
                Send(receivers, new EntitySync
                {
                    Id = entity.Id,
                    SyncData = entity.GetSyncData(newEntity: false, forOthers: true)
                });
                continue;
            }

            owner.Send(new EntitySync { Id = entity.Id, SyncData = entity.GetSyncData(newEntity: false, clearDirty: false) });
            Send(receivers.Where(connection => connection != owner), new EntitySync
            {
                Id = entity.Id,
                SyncData = entity.GetSyncData(newEntity: false, includeOwnerOnly: false, forOthers: true)
            });
        }
    }

    private static void Send(IEnumerable<PlayerConnection> receivers, EntitySync sync)
    {
        foreach (var receiver in receivers)
            receiver.Send(sync);
    }

    private void Autosave()
    {
        var now = DateTime.UtcNow;

        if (now - _lastAutosaveUtc < AutosaveInterval)
            return;

        _lastAutosaveUtc = now;

        foreach (var connection in Connections.GetAllConnections())
            connection.SaveState();
    }

    public void Dispose()
    {
        Manager.Dispose();
    }
}
