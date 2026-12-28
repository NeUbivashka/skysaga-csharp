using System.Linq;

namespace SkySaga.Game;

public static class EmoteTable
{
    private static readonly Lazy<List<(string Name, bool ForNewPlayers, int Value, string[] SensoryEvents)>> Emotes = new(Load);

    private static List<(string Name, bool ForNewPlayers, int Value, string[] SensoryEvents)> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "Emotes.txt");

        if (!File.Exists(path))
            return [];

        return [.. File.ReadLines(path)
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length == 4)
            .Select(parts => (parts[0], parts[1] == "1", int.Parse(parts[2]), parts[3] == "-" ? [] : parts[3].Split(',')))];
    }

    public static uint Max => (uint)Emotes.Value.Count;

    public static ushort IndexOf(uint nameCrc) => (ushort)(Emotes.Value.FindIndex(emote => Util.ComputeCrc32(emote.Name) == nameCrc) + 1);

    public static ushort IndexOf(string name)
    {
        var index = Emotes.Value.FindIndex(emote => emote.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return (ushort)(index + 1);
    }

    public static int? ValueOf(uint nameCrc) => IndexOf(nameCrc) is var index and > 0 ? Emotes.Value[index - 1].Value : null;

    public static string NameOf(ushort index) => index >= 1 && index <= Emotes.Value.Count ? Emotes.Value[index - 1].Name : "";

    public static string[] SensoryEventsOf(ushort index) => index >= 1 && index <= Emotes.Value.Count ? Emotes.Value[index - 1].SensoryEvents : [];

    public static IEnumerable<string> ForNewPlayers => Emotes.Value.Where(emote => emote.ForNewPlayers).Select(emote => emote.Name);
}
