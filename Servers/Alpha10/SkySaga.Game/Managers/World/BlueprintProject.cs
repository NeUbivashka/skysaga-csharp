using System.Collections.Concurrent;
using System.Linq;
using SkySaga.Data.Entities;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.World;

public sealed class BlueprintProject
{
    private const uint RowCountMax = 0x200;
    private const uint AmountMax = 0x8000;

    public sealed record Part(uint?[] Materials, int Count);

    public sealed record Row(uint ItemCrc, uint?[] Materials, bool AnyMaterials, int Required, List<Part> Parts)
    {
        public int Delivered => Parts.Sum(part => part.Count);

        public int Missing => Required - Delivered;

        public bool Accepts(uint itemCrc, uint?[] materials)
            => itemCrc == ItemCrc && (AnyMaterials || Known(materials).SequenceEqual(Known(Materials)));

        private static IEnumerable<uint?> Known(uint?[] materials) => materials.Reverse().SkipWhile(material => material is null).Reverse();
    }

    private static readonly ConcurrentDictionary<Guid, BlueprintProject> Loaded = new();

    public required Guid Id { get; init; }
    public required Guid BlueprintId { get; init; }
    public required BlueprintRecord Record { get; init; }
    public required BlueprintSource Source { get; init; }
    public required List<Row> Rows { get; init; }

    public bool IsComplete => Rows.All(row => row.Missing <= 0);

    public static BlueprintProject? Load(Guid? projectorId)
    {
        if (projectorId is not { } id)
            return null;

        if (Loaded.TryGetValue(id, out var loaded))
            return loaded;

        if (BlueprintStore.Projector(id) is not { } projector || BlueprintStore.Load(projector.BlueprintId) is not { } view)
        {
            Console.WriteLine($"[Blueprints] projector {id} has no blueprint.");
            return null;
        }

        var source = BlueprintSource.FromBytes(view.Blueprint.Source);
        var delivered = JsonSerializer.Deserialize<List<List<Part>>>(projector.Delivered) ?? [];

        return Loaded.GetOrAdd(id, new BlueprintProject
        {
            Id = id,
            BlueprintId = projector.BlueprintId,
            Record = view.Record,
            Source = source,
            Rows = RowsOf(source, view.Blueprint, delivered)
        });
    }

    private static List<Row> RowsOf(BlueprintSource source, Blueprint blueprint, List<List<Part>> delivered)
    {
        var index = 0;
        List<Part> Parts() => delivered.ElementAtOrDefault(index++) ?? [];

        return
        [
            .. source.Voxels.Select(layer => new Row(BlockCrcMapping.GetItemCrc(layer.Type) ?? 0,
                BlockCrcMapping.GetMaterial(layer.Type) is { } colour ? [colour] : [], false, layer.Positions.Count, Parts())),
            .. source.Props.Select(layer => new Row(layer.ItemCrc, layer.Materials, blueprint.AllowGenericProps, layer.Placements.Count, Parts()))
        ];
    }

    public static Guid Create(Guid blueprintId) => BlueprintStore.CreateProjector(blueprintId);

    public void Deliver(int row, uint?[] materials, int count)
    {
        var parts = Rows[row].Parts;

        if (parts.Count > 0 && parts[^1].Materials.SequenceEqual(materials))
            parts[^1] = parts[^1] with { Count = parts[^1].Count + count };
        else
            parts.Add(new Part(materials, count));

        BlueprintStore.SaveDelivered(Id, JsonSerializer.Serialize(Rows.Select(entry => entry.Parts)));
    }

    public void Consumed()
    {
        Loaded.TryRemove(Id, out _);
        BlueprintStore.DeleteProjector(Id);
    }

    public void EncodeAssigned(BitStream bitStream)
    {
        bitStream.WriteEscapedCount((uint)Rows.Count, RowCountMax);

        foreach (var row in Rows)
        {
            new InventoryItemRef { Kind = ItemTable.IndexOf(row.ItemCrc), Amounts = row.AnyMaterials ? [.. row.Materials.Select(_ => (uint?)null)] : [.. row.Materials] }.Encode(bitStream);
            bitStream.WriteRanged((uint)Math.Min(row.Required, AmountMax), AmountMax);
            bitStream.WriteRanged((uint)Math.Min(row.Delivered, AmountMax), AmountMax);
        }
    }

    public Vector3Int CellAt(Vector3Int projector, int quarters, Vector3Int cell) => projector + BlueprintGeometry.Rotate(cell - Record.Origin, quarters);

    public IEnumerable<Vector3Int> Area(Vector3Int projector, int quarters)
    {
        for (var y = 0; y < Record.Size.Y; y++)
            for (var z = 0; z < Record.Size.Z; z++)
                for (var x = 0; x < Record.Size.X; x++)
                    yield return CellAt(projector, quarters, new Vector3Int(x, y, z));
    }

    public List<(Vector3Int Position, byte Block)> Voxels(Vector3Int projector, int quarters)
        => [.. Source.Voxels.SelectMany((layer, row) => layer.Positions.Take(Rows[row].Delivered)
            .Select(position => (CellAt(projector, quarters, BlueprintGeometry.Unpack(position)), layer.Type)))];

    public List<WorldManager.PlacedDevice> Props(Vector3Int projector, int quarters, Guid? owner)
    {
        List<WorldManager.PlacedDevice> props = [];

        for (var i = 0; i < Source.Props.Count; i++)
        {
            var layer = Source.Props[i];
            var materials = Rows[Source.Voxels.Count + i].Parts.SelectMany(part => Enumerable.Repeat(part.Materials, part.Count));

            if (DeviceTable.TryGet(layer.ItemCrc, out var device))
                props.AddRange(layer.Placements.Zip(materials, (placement, used) => PropAt(device, layer.ItemCrc, placement, used, projector, quarters, owner)));
        }

        return props;
    }

    private WorldManager.PlacedDevice PropAt(DeviceInfo device, uint itemCrc, BlueprintSource.Placement placement, uint?[] materials, Vector3Int projector, int quarters, Guid? owner)
    {
        var againstWall = placement.AttachedFace != BlueprintSource.NoFace;
        var yaw = BlueprintGeometry.Turn(placement.Yaw, quarters);
        var origin = new Vector3(Record.Origin.X + 0.5f, Record.Origin.Y, Record.Origin.Z + 0.5f);
        var position = new Vector3(projector.X + 0.5f, projector.Y, projector.Z + 0.5f)
            + BlueprintGeometry.Rotate(new Vector3(placement.X, placement.Y, placement.Z) - origin, quarters);
        var anchor = position - DeviceTable.Origin(device, new Vector3Int(0, 0, 0), againstWall ? 0 : yaw);

        return new WorldManager.PlacedDevice(itemCrc, (int)MathF.Round(anchor.X), (int)MathF.Round(anchor.Y), (int)MathF.Round(anchor.Z), owner, materials,
            ClientDynamicPlaceAgainstWallComponent.Turn(placement.Face, quarters), yaw);
    }
}
