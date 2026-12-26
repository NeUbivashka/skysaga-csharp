using System.Linq;

namespace SkySaga.Game.Managers.World;

public readonly record struct Gait(float Climb, bool Swims);

public static class GroundPath
{
    private const int MaxNodes = 3000;
    private const float MaxDrop = 6f;
    private const float WadingDepth = 1f;
    private const float SwimmingDepth = 1f;
    private const float WalkStep = 0.4f;
    private const float SightStep = 0.25f;
    private const float DiagonalCost = 1.4142f;

    private static readonly (int X, int Z)[] Sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];
    private static readonly (int X, int Z)[] Corners = [(1, 1), (1, -1), (-1, 1), (-1, -1)];

    public static float? Footing(IMapChunkManager chunks, Vector3 position, Gait gait)
    {
        if (SpawnFinder.GroundBelow(chunks, position, gait.Climb) is not float ground)
            return null;

        var surface = ground;

        while (SpawnFinder.IsWaterAt(chunks, position with { Y = surface }))
            surface++;

        return surface - ground <= WadingDepth ? ground : gait.Swims ? surface - SwimmingDepth : null;
    }

    public static float? Step(IMapChunkManager chunks, Vector3 from, Vector3 next, Gait gait)
        => Footing(chunks, next, gait) is float ground && ground - from.Y <= gait.Climb && from.Y - ground <= MaxDrop
            && (!SpawnFinder.IsMagmaBelow(chunks, next with { Y = ground }) || SpawnFinder.IsMagmaBelow(chunks, from)) ? ground : null;

    public static bool IsSwimming(IMapChunkManager chunks, Vector3 position)
        => SpawnFinder.IsWaterAt(chunks, position) && !SpawnFinder.IsSolidAt(chunks, position with { Y = position.Y - WadingDepth });

    public static bool IsWalkable(IMapChunkManager chunks, Vector3 from, Vector3 to, Gait gait, float within)
    {
        var flat = new Vector3(to.X - from.X, 0f, to.Z - from.Z);
        var length = flat.Length();
        var position = from;

        if (length > 0.0001f)
        {
            var direction = flat / length;

            for (var walked = 0f; walked < length;)
            {
                if (Vector3.Distance(position, to) <= within)
                    return true;

                var step = MathF.Min(WalkStep, length - walked);
                var next = position + direction * step;

                if (Step(chunks, position, next, gait) is not float ground)
                    return false;

                position = next with { Y = ground };
                walked += WalkStep;
            }
        }

        return Vector3.Distance(position, to) <= MathF.Max(within, 1f);
    }

    public static bool CanSee(IMapChunkManager chunks, Vector3 from, Vector3 to)
    {
        var offset = to - from;
        var steps = (int)MathF.Ceiling(offset.Length() / SightStep);

        for (var i = 1; i < steps; i++)
            if (SpawnFinder.IsSolidAt(chunks, from + offset * ((float)i / steps)))
                return false;

        return true;
    }

    public static List<Vector3>? Find(IMapChunkManager chunks, Vector3 from, Vector3 to, Gait gait, float within, float radius)
    {
        var start = Cell(from);
        var open = new PriorityQueue<Vector3Int, float>();
        var costs = new Dictionary<Vector3Int, float> { [start] = 0f };
        var parents = new Dictionary<Vector3Int, Vector3Int>();
        var closed = new HashSet<Vector3Int>();
        var goal = MathF.Max(within, 1f);

        open.Enqueue(start, 0f);

        while (open.TryDequeue(out var cell, out _) && closed.Count < MaxNodes)
        {
            if (!closed.Add(cell))
                continue;

            var here = Centre(cell);

            if (Vector3.Distance(here, to) <= goal)
                return Trace(parents, start, cell);

            Span<bool> free = stackalloc bool[4];

            for (var i = 0; i < Sides.Length; i++)
                free[i] = Visit(cell, here, Sides[i], 1f);

            foreach (var corner in Corners)
                if (free[corner.X > 0 ? 0 : 1] && free[corner.Z > 0 ? 2 : 3])
                    Visit(cell, here, corner, DiagonalCost);
        }

        return null;

        bool Visit(Vector3Int cell, Vector3 here, (int X, int Z) side, float length)
        {
            var next = new Vector3(here.X + side.X, here.Y, here.Z + side.Z);

            if (Step(chunks, here, next, gait) is not float ground || SpawnFinder.IsSolidAt(chunks, next with { Y = MathF.Max(ground, here.Y) + 1f }))
                return false;

            var neighbour = Cell(next with { Y = ground });
            var cost = costs[cell] + length + MathF.Abs(ground - here.Y) * 0.5f;

            if (new Vector3(next.X - from.X, 0f, next.Z - from.Z).Length() > radius || closed.Contains(neighbour)
                || costs.TryGetValue(neighbour, out var known) && known <= cost)
                return true;

            costs[neighbour] = cost;
            parents[neighbour] = cell;
            open.Enqueue(neighbour, cost + Vector3.Distance(Centre(neighbour), to));
            return true;
        }
    }

    private static List<Vector3> Trace(Dictionary<Vector3Int, Vector3Int> parents, Vector3Int start, Vector3Int cell)
    {
        var path = new List<Vector3>();

        while (cell != start)
        {
            path.Add(Centre(cell));
            cell = parents[cell];
        }

        path.Reverse();
        return path;
    }

    private static Vector3Int Cell(Vector3 position)
        => new((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y + 0.01f), (int)MathF.Floor(position.Z));

    private static Vector3 Centre(Vector3Int cell) => new(cell.X + 0.5f, cell.Y, cell.Z + 0.5f);
}
