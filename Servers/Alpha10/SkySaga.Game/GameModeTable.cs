namespace SkySaga.Game;

public static class GameModeTable
{
    private const double DefaultRespawnDelay = 10;

    private static readonly Lazy<Dictionary<string, (bool PlayersCanDamagePlayers, double RespawnDelay, double? SpectateDelay)>> Modes = new(Load);

    private static Dictionary<string, (bool PlayersCanDamagePlayers, double RespawnDelay, double? SpectateDelay)> Load()
    {
        var map = new Dictionary<string, (bool PlayersCanDamagePlayers, double RespawnDelay, double? SpectateDelay)>(StringComparer.OrdinalIgnoreCase);
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "GameModes.txt");

        if (!File.Exists(path))
            return map;

        foreach (var line in File.ReadLines(path))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length == 4)
                map[parts[0]] = (parts[1] == "1", double.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture),
                    parts[3] == "-" ? null : double.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture));
        }

        return map;
    }

    public static bool PlayersCanDamagePlayers(GameMode mode)
        => Modes.Value.GetValueOrDefault(PropertiesName(mode)).PlayersCanDamagePlayers;

    public static double RespawnDelay(GameMode mode)
        => Modes.Value.TryGetValue(PropertiesName(mode), out var properties) ? properties.RespawnDelay : DefaultRespawnDelay;

    public static double? SpectateDelay(GameMode mode)
        => Modes.Value.TryGetValue(PropertiesName(mode), out var properties) ? properties.SpectateDelay : null;

    private static string PropertiesName(GameMode mode)
        => "GameMode_" + (mode == GameMode.Social ? "SocialHub" : mode.ToString());
}
