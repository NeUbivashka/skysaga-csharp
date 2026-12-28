using System.Text.Json;

namespace SkySaga.Game;

public sealed record AdventureProp(string Name, int X, int Y, int Z, float Yaw, List<string>? Materials, List<int[]>? Turned);

public sealed record AdventureIvy(int Side, List<int[]> Cells);

public sealed record AdventureBuilding(
    int RadiusX,
    int RadiusZ,
    int Height,
    Dictionary<string, int[]> Blocks,
    List<AdventureProp> Props,
    List<AdventureIvy> Ivy,
    List<int[]> Chests,
    List<int[]> Npcs,
    List<int[]> Creatures,
    List<int[]> Bosses,
    List<int[]> PropSpots,
    Dictionary<string, int[]> Nested,
    Dictionary<string, int[]> Entrances,
    int Depth = 0);

public static class AdventureBuildingTable
{
    private static readonly Lazy<Dictionary<string, AdventureBuilding>> Data = new(Load);

    private static Dictionary<string, AdventureBuilding> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "AdventureBuildings.json");

        return File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, AdventureBuilding>>(File.ReadAllText(path))! : [];
    }

    public static AdventureBuilding? Of(string landmark) => Data.Value.GetValueOrDefault(landmark);
}
