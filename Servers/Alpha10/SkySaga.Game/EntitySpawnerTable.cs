namespace SkySaga.Game;

public static class EntitySpawnerTable
{
    public sealed record Spawner(string Name, string Entity, bool SpawnsAtStart);

    private static readonly Lazy<Dictionary<string, Spawner>> Spawners = new(Load);

    private static Dictionary<string, Spawner> Load()
    {
        var map = new Dictionary<string, Spawner>(StringComparer.OrdinalIgnoreCase);
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "EntitySpawners.txt");

        if (!File.Exists(path))
            return map;

        foreach (var line in File.ReadLines(path))
            if (line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var name, var entity, var trigger])
                map[name] = new Spawner(name, entity, trigger == "start");

        return map;
    }

    public static bool TryGet(string name, out Spawner spawner) => Spawners.Value.TryGetValue(name, out spawner!);
}
