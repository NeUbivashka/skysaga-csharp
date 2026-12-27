using System.Linq;
using System.Numerics;

namespace SkySaga.Game;

public static class JoinedModels
{
    private sealed record Rules(Dictionary<string, string[]> Models, string? Slope, List<(string StepType, string Model, string Other, int Step)> Variations);

    private static readonly (int X, int Z)[] Sides = [(0, 1), (1, 0), (0, -1), (-1, 0)];

    private static readonly Lazy<Dictionary<string, Rules>> Table = new(Load);

    private static Dictionary<string, Rules> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "JoinedModels.txt");

        if (!File.Exists(path))
            return [];

        return File.ReadLines(path)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length >= 3)
            .GroupBy(parts => parts[0], StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => new Rules(
                group.Where(parts => parts[1].StartsWith("NextTo")).ToDictionary(parts => parts[1], parts => parts[2..]),
                group.FirstOrDefault(parts => parts[1] == "Slope")?[2],
                [.. group.Where(parts => parts[1].EndsWith("Step")).Select(parts => (parts[1], parts[2], parts[3], int.Parse(parts[4])))]),
                StringComparer.OrdinalIgnoreCase);
    }

    public static void Refresh(IEnumerable<Entity> entities, Action<Entity, float> setYaw)
    {
        var joined = entities
            .Where(entity => Table.Value.ContainsKey(entity.Name) && entity.TryGetComponent<TransformComponent>(out _))
            .Select(entity => (Entity: entity, Cell: CellOf(entity)))
            .ToList();

        var cells = joined.Select(entry => (entry.Entity.Name.ToLowerInvariant(), entry.Cell)).ToHashSet();

        foreach (var (entity, cell) in joined)
        {
            var (model, yaw) = ModelFor(entity.Name, cell, other => cells.Contains((entity.Name.ToLowerInvariant(), other)));

            if (entity.TryGetComponent<ClientNodeComponent>(out var node))
                node.NodeCrc = Util.ComputeCrc32(model);

            if (yaw is float turned && entity.TryGetComponent<TransformComponent>(out var transform) && transform.YawDegrees != turned)
                setYaw(entity, turned);
        }
    }

    private static Vector3Int CellOf(Entity entity)
    {
        entity.TryGetComponent<TransformComponent>(out var transform);
        return new Vector3Int((int)MathF.Floor(transform!.Position.X), (int)MathF.Floor(transform.Position.Y + 0.01f), (int)MathF.Floor(transform.Position.Z));
    }

    private static (string Model, float? Yaw) ModelFor(string name, Vector3Int cell, Func<Vector3Int, bool> isJoined)
    {
        var rules = Table.Value[name];

        bool At((int X, int Z) side, int y) => isJoined(new Vector3Int(cell.X + side.X, cell.Y + y, cell.Z + side.Z));

        if (rules.Slope is { } slope && Sides.Where(side => At(side, 1)).ToList() is { Count: > 0 } higher)
            return (slope, YawTo(higher[0]));

        var sides = Sides.Where(side => At(side, 0) || rules.Slope is not null && At(side, -1)).ToList();
        var straight = sides.Count == 2 && sides[0].X == -sides[1].X && sides[0].Z == -sides[1].Z;

        var (rule, yaw) = sides.Count switch
        {
            1 => ("NextTo1", YawTo(sides[0])),
            2 when straight => ("NextTo2StraightLine", YawTo(sides[0])),
            2 => ("NextTo2RightAngle", YawTo(Sides.First(side => sides.Contains(side) && sides.Contains((-side.Z, side.X))))),
            3 => ("NextTo3", YawTo(Sides.Where(side => !sides.Contains(side)).Select(side => (-side.X, -side.Z)).First())),
            4 => ("NextTo4", 0f),
            _ => ("NextToNone", (float?)null)
        };

        if (!rules.Models.TryGetValue(rule, out var models))
            (models, yaw) = (rules.Models["NextToNone"], null);

        var above = At((0, 0), 1);
        var below = At((0, 0), -1);
        var model = models.Length == 1 || !above && !below ? models[0] : above && below ? models[3] : above ? models[1] : models[2];

        foreach (var (stepType, original, other, step) in rules.Variations)
            if (model == original && (stepType == "YStep" ? cell.Y : cell.X + cell.Z) % step == 0)
                return (other, yaw);

        return (model, yaw);
    }

    private static float YawTo((int X, int Z) side) => MathF.Atan2(side.X, side.Z) * 180f / MathF.PI;
}
