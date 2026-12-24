using System.Linq;

namespace SkySaga.Game;

public record RewardMailInfo(
    string Name,
    string Subject,
    string Message,
    string Sender,
    string LootTable,
    string Type,
    bool AutoOpen,
    bool AutoDelete,
    bool ForcePlayerToBoost,
    uint BoostCost,
    string OverrideCondition,
    bool OverrideInvert,
    string OverrideMail);

public static class RewardMailTable
{
    private static readonly Lazy<Dictionary<string, RewardMailInfo>> Mails = new(Load);

    private static Dictionary<string, RewardMailInfo> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "RewardMails.json");

        if (!File.Exists(path))
            return [];

        return (JsonSerializer.Deserialize<List<RewardMailInfo>>(File.ReadAllText(path)) ?? [])
            .ToDictionary(mail => mail.Name, StringComparer.OrdinalIgnoreCase);
    }

    public static IEnumerable<string> Names => Mails.Value.Keys;

    public static RewardMailInfo? Resolve(string name, Func<string, bool> isComplete, Func<string, bool> isActive)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        while (visited.Add(name) && Mails.Value.TryGetValue(name, out var mail))
        {
            if (mail.OverrideMail.Length == 0 || mail.OverrideCondition.Length == 0
                || !ConditionTable.Holds(mail.OverrideCondition, mail.OverrideInvert, isComplete, isActive))
                return mail;

            name = mail.OverrideMail;
        }

        return null;
    }
}
