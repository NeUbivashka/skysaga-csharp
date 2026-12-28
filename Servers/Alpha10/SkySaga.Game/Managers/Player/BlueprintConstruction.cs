using System.Linq;

namespace SkySaga.Game.Managers.Player;

public static class BlueprintConstruction
{
    private const float ReachDistance = 12f;
    private const float PlayerHeight = 1.8f;

    private static readonly uint Coins = Util.ComputeCrc32("Coins");
    private static readonly uint HardCurrency = Util.ComputeCrc32("SkySagaHardCurrency");

    private sealed record Site(Entity Entity, BlueprintProject Project, BlueprintDataStoreComponent Store, Vector3Int Cell, int Quarters);

    private static Site? SiteOf(IWorldManager world, int projectorId)
        => world.EntityManager.TryGetEntity(projectorId, out var entity)
            && entity.TryGetComponent<BlueprintDataStoreComponent>(out var store) && store.Project is { } project
            && entity.TryGetComponent<TransformComponent>(out var transform)
            ? new Site(entity, project, store, ClientVoxelLinkComponent.WorldCell(transform.Position, transform.YawDegrees, new Vector3Int(0, 0, 0)), BlueprintGeometry.QuartersOf(transform.YawDegrees))
            : null;

    private static Site? Usable(PlayerConnection connection, uint projectorId, string request)
    {
        var world = connection.WorldManager;

        if (connection.IsPlayerInitialized && world.Projectors.Contains((int)projectorId) && SiteOf(world, (int)projectorId) is { } site
            && world.CanInteract(site.Entity, connection.CharacterId)
            && connection.PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects) && aspects.CanEditMap
            && Combat.PositionOf(connection.PlayerEntity) is { } position && Combat.PositionOf(site.Entity) is { } at && Vector3.Distance(position, at) <= ReachDistance)
            return site;

        Console.WriteLine($"[Blueprints] {request} by {connection.CharacterName} at {projectorId} refused.");
        return null;
    }

    public static void Tick(PlayerConnection connection)
    {
        foreach (var id in connection.WorldManager.Projectors)
            if (SiteOf(connection.WorldManager, id) is { } site)
                IsAreaEmpty(connection, site);
    }

    private static bool IsAreaEmpty(PlayerConnection connection, Site site)
    {
        var world = connection.WorldManager;

        if (!site.Entity.TryGetComponent<ClientBlueprintConstructorComponent>(out var constructor)
            || !world.EntityManager.TryGetEntity(constructor.BlueprintAreaEntity, out var areaEntity)
            || !areaEntity.TryGetComponent<ClientBlueprintConstructorAreaComponent>(out var area))
            return false;

        if (area.ScannedRevision != world.Revision)
        {
            area.ScannedRevision = world.Revision;
            area.WorldEmpty = world.IsAreaEmpty(site.Project.Area(site.Cell, site.Quarters));
        }

        return area.AreaEmpty = area.WorldEmpty && !connection.PlayerConnectionManager.GetAllConnections().Any(other => other.IsPlayerInitialized && StandsIn(site, other));
    }

    private static bool StandsIn(Site site, PlayerConnection player)
    {
        if (Combat.PositionOf(player.PlayerEntity) is not { } position)
            return false;

        var a = site.Project.CellAt(site.Cell, site.Quarters, new Vector3Int(0, 0, 0));
        var b = site.Project.CellAt(site.Cell, site.Quarters, site.Project.Record.Size - new Vector3Int(1, 1, 1));

        return position.X >= Math.Min(a.X, b.X) && position.X < Math.Max(a.X, b.X) + 1
            && position.Z >= Math.Min(a.Z, b.Z) && position.Z < Math.Max(a.Z, b.Z) + 1
            && position.Y + PlayerHeight > Math.Min(a.Y, b.Y) && position.Y < Math.Max(a.Y, b.Y) + 1;
    }

    public static void Consume(PlayerConnection connection, uint projectorId, uint inventoryId, int slot, int amount, int row)
    {
        if (Usable(connection, projectorId, "delivery") is not { } site || inventoryId != connection.PlayerEntity.Id || row >= site.Project.Rows.Count || amount <= 0
            || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory) || slot >= inventory.InventoryEntityList.Count
            || !connection.WorldManager.EntityManager.TryGetEntity(inventory.InventoryEntityList[slot], out var item)
            || !item.TryGetComponent<InventoryItemComponent>(out var component) || component.InventorySlotData.Name is not { } crc)
            return;

        var wanted = site.Project.Rows[row];
        var materials = ResourcePickups.MaterialsOf(item);

        if (wanted.Missing <= 0 || !wanted.Accepts(crc, materials)
            || InventoryItems.Take(connection, connection.PlayerEntity.Id, slot, Math.Min(amount, wanted.Missing)) is not { } taken)
        {
            Console.WriteLine($"[Blueprints] {ItemTable.NameOf(ItemTable.IndexOf(crc))} [{string.Join(',', materials)}] refused for row {row}: {ItemTable.NameOf(ItemTable.IndexOf(wanted.ItemCrc))} [{string.Join(',', wanted.Materials)}] {wanted.Delivered}/{wanted.Required}");
            return;
        }

        site.Project.Deliver(row, materials, taken.Count);
        site.Store.DeliveryChanged();
        connection.SaveState();
        Console.WriteLine($"[Blueprints] {connection.CharacterName} delivered {taken.Count} x {ItemTable.NameOf(ItemTable.IndexOf(crc))}: {wanted.Delivered}/{wanted.Required}");
    }

    public static void PurchaseRow(PlayerConnection connection, uint projectorId, int row)
    {
        if (Usable(connection, projectorId, "purchase") is not { } site || row >= site.Project.Rows.Count || TutorialBlueprint.IsProjector(site.Entity)
            || !connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet))
            return;

        var wanted = site.Project.Rows[row];
        var count = wanted.Missing;
        var price = BlueprintRules.PurchasePrice(wanted.ItemCrc, count);

        if (count <= 0 || price <= 0 || wallet.Balance(Coins) < price)
        {
            Console.WriteLine($"[Blueprints] row {row} not bought: {count} missing, price {price}, balance {wallet.Balance(Coins)}");
            return;
        }

        wallet.Add(Coins, -(int)price);
        site.Project.Deliver(row, wanted.Materials, count);
        site.Store.DeliveryChanged();
        connection.SaveState();
        Console.WriteLine($"[Blueprints] {connection.CharacterName} bought {count} x {ItemTable.NameOf(ItemTable.IndexOf(wanted.ItemCrc))} for {price}");
    }

    public static void CompleteWithHardCurrency(PlayerConnection connection, uint projectorId)
    {
        if (Usable(connection, projectorId, "completion with hard currency") is not { } site || !connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet))
            return;

        var missing = site.Project.Rows.Select((row, index) => (Row: row, Index: index)).Where(entry => entry.Row.Missing > 0).ToList();
        var prices = missing.Select(entry => BlueprintRules.PurchasePrice(entry.Row.ItemCrc, entry.Row.Missing)).ToList();
        var price = BlueprintRules.HardCurrencyPrice(prices.Sum() + UnknownRecipesValue(connection, site.Project));

        if (prices.Contains(0) || wallet.Balance(HardCurrency) < price || !IsAreaEmpty(connection, site))
        {
            Console.WriteLine($"[Blueprints] {connection.CharacterName} may not complete {projectorId} for {price} hard currency");
            return;
        }

        foreach (var entry in missing)
            site.Project.Deliver(entry.Index, entry.Row.Materials, entry.Row.Missing);

        wallet.Add(HardCurrency, -price);
        Build(connection, site);
    }

    private static long UnknownRecipesValue(PlayerConnection connection, BlueprintProject project)
        => connection.PlayerEntity.TryGetComponent<RecipeBookComponent>(out var book)
            ? project.Source.Props.Select(layer => RecipeTable.TryGetByOutput(layer.ItemCrc, out var recipe) && !book.Knows(recipe.WireIndex) ? recipe : null)
                .OfType<RecipeInfo>().DistinctBy(recipe => recipe.WireIndex).Sum(recipe => (long)recipe.Value)
            : 0;

    public static void Complete(PlayerConnection connection, uint projectorId)
    {
        if (Usable(connection, projectorId, "completion") is not { } site)
            return;

        if (site.Project.Rows.All(row => row.Delivered == 0) || TutorialBlueprint.IsProjector(site.Entity) && !site.Project.IsComplete || !IsAreaEmpty(connection, site))
        {
            Console.WriteLine($"[Blueprints] {projectorId} not built: nothing delivered or the area is taken.");
            return;
        }

        Build(connection, site);
    }

    private static void Build(PlayerConnection connection, Site site)
    {
        var world = connection.WorldManager;
        var owner = site.Entity.TryGetComponent<ClientOwnerComponent>(out var component) ? component.Owner : null;
        var complete = site.Project.IsComplete;
        var voxels = site.Project.Voxels(site.Cell, site.Quarters);
        var props = site.Project.Props(site.Cell, site.Quarters, owner);

        foreach (var id in world.RemoveDevice(site.Entity, placedOnly: true, out _))
            connection.PlayerConnectionManager.BroadcastToAll(new EntityRemoved { Id = id });

        site.Project.Consumed();
        world.ChunkManager.SetVoxels(voxels);

        foreach (var entity in world.AddDevices(props))
            connection.PlayerConnectionManager.BroadcastToAll(new EntityAdd { Id = entity.Id, NameHash = Util.ComputeCrc32(entity.Name), SyncData = entity.GetSyncData(newEntity: true) });

        connection.SaveState();

        if (complete)
            JobChallengeProgress.Simple(connection, "BlueprintComplete");

        Console.WriteLine($"[Blueprints] {connection.CharacterName} built {site.Project.BlueprintId} at {site.Cell}, turned {site.Quarters}: {voxels.Count} voxels, {props.Count} props, complete {complete}");
    }
}
