using System.Globalization;
using System.Linq;

namespace SkySaga.Game;

public readonly record struct CancelRule(string[] Tags, bool OnlyWhileCharging, string? Condition);

public sealed record AttackEffect(bool HitsDodging, bool KnockbackRecovery, CancelRule[] Cancels);

public readonly record struct EquippedAttack(string? EntityAction, float KnockbackDistance, float KnockbackStrength, float KnockbackPitch, float KnockbackYaw,
    float MissTime, string? VulnerablePerk);

public static class AttackEffectTable
{
    private sealed class Data
    {
        public readonly Dictionary<string, AttackEffect> Attacks = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, EquippedAttack> Equipped = new(StringComparer.OrdinalIgnoreCase);
        public (string Perk, float Seconds) AttackedRecovery;
        public (float Distance, float Strength) MinBlockKnockback;
    }

    private static readonly Lazy<Data> Table = new(Load);

    public static readonly AttackEffect None = new(false, true, []);

    public static (string Perk, float Seconds) AttackedRecovery => Table.Value.AttackedRecovery;

    public static (float Distance, float Strength) MinBlockKnockback => Table.Value.MinBlockKnockback;

    public static AttackEffect Get(string? entityAction)
        => entityAction is not null && Table.Value.Attacks.TryGetValue(entityAction, out var effect) ? effect : None;

    public static EquippedAttack GetEquipped(string equippedAction) => Table.Value.Equipped.GetValueOrDefault(equippedAction);

    private static Data Load()
    {
        var data = new Data();

        foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Data", "AttackEffects.txt")))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            switch (parts)
            {
                case ["attackedrecovery", var perk, var seconds]:
                    data.AttackedRecovery = (perk, Number(seconds));
                    break;
                case ["minblockknockback", var distance, var strength]:
                    data.MinBlockKnockback = (Number(distance), Number(strength));
                    break;
                case ["attack", var name, var dodging, var recovery, ..]:
                    data.Attacks[name] = new AttackEffect(dodging == "1", recovery == "1",
                        [.. parts[4..].Where(rule => rule != "-").Select(rule => rule.Split(':')).Select(rule =>
                            new CancelRule(rule[0].Split(','), rule[1] == "CancelIfInChargePhase", rule[2] == "-" ? null : rule[2]))]);
                    break;
                case ["equipped", var action, var entityAction, var push, var power, var pitch, var yaw, var miss, var vulnerable]:
                    data.Equipped[action] = new EquippedAttack(entityAction == "-" ? null : entityAction, Number(push), Number(power), Number(pitch), Number(yaw),
                        Number(miss), vulnerable == "-" ? null : vulnerable);
                    break;
            }
        }

        return data;
    }

    private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
}
