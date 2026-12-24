using System.Linq;

namespace SkySaga.Game;

public sealed record RepairCost(uint Coins, IReadOnlyDictionary<uint, int> Items)
{
    private const float RepairMultiplier = 4f;
    private const float RepairItemCountReductionFactor = 0.1f;
    private const uint RandomMultiplier = 0x343FD;
    private const uint RandomIncrement = 0x269EC3;

    private static readonly uint[] PaidInKindTags = [Util.ComputeCrc32("BiomeDrop"), Util.ComputeCrc32("TemperingPowder")];

    private static readonly Lazy<Dictionary<string, RecipeInfo>> RecipesByOutput = new(() =>
        RecipeTable.All.GroupBy(recipe => recipe.Output, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase));

    public static RepairCost? For(uint itemCrc, uint durability, uint durabilityMax)
    {
        var missing = durabilityMax == 0 ? 0f : 1f - durability / (float)durabilityMax;

        if (missing <= 1.1920929e-7f || !RecipesByOutput.Value.TryGetValue(ItemTable.NameOf(ItemTable.IndexOf(itemCrc)), out var recipe))
            return null;

        List<(uint Item, int Quantity)> left = [.. recipe.MaterialInputs.OfType<RecipeInput>().Concat(recipe.ExtraInputs)
            .Select(input => (Util.ComputeCrc32(input.Resource), input.Quantity))];

        var total = left.Sum(input => input.Quantity);
        var count = (int)MathF.Ceiling(total * missing);
        var reduction = (int)MathF.Ceiling(total * RepairItemCountReductionFactor);

        count = Math.Min(Math.Max(reduction < count ? count - reduction : count, 1), total);

        var random = Util.ComputeCrc32(recipe.Name);
        var coins = 0f;
        Dictionary<uint, int> items = [];

        for (; count > 0 && left.Count > 0; count--)
        {
            random = unchecked(random * RandomMultiplier + RandomIncrement);

            var index = (int)((random >> 16 & 0x7FFF) % (uint)left.Count);
            var (item, quantity) = left[index];

            if (ItemTagTable.TryGet(item, out var tags) && tags.Any(PaidInKindTags.Contains))
                items[item] = items.GetValueOrDefault(item) + 1;
            else
                coins += (ItemValueTable.TryGet(item, out var value) ? value.Value : 0) * RepairMultiplier;

            if (quantity == 1)
                left.RemoveAt(index);
            else
                left[index] = (item, quantity - 1);
        }

        return new RepairCost((uint)coins, items);
    }
}
