using System.Linq;

namespace SkySaga.Game.Components;

public record KnownRecipe(ushort Recipe, IReadOnlyList<ushort> Variants);

public class RecipeBookComponent : Component
{
    private const uint RecipeListEscape = 1000;
    private const uint VariantListEscape = 0x1E;
    private const uint ScrollsUsedMax = 1000;

    public List<KnownRecipe> RecipeList { get; set => SetIfChanged(ref field, value); } = [];

    public int NumberOfRecipeScrollsUsed { get; set => SetIfChanged(ref field, value); }

    public bool Knows(ushort recipe, ushort variant) => RecipeList.Exists(entry => entry.Recipe == recipe && entry.Variants.Contains(variant));

    public bool Knows(ushort recipe) => RecipeList.Exists(entry => entry.Recipe == recipe);

    public bool Learn(ushort recipe, IReadOnlyList<ushort> variants)
    {
        var known = RecipeList.Find(entry => entry.Recipe == recipe);

        if (known is not null && variants.All(known.Variants.Contains))
            return false;

        RecipeList = known is null
            ? [.. RecipeList, new KnownRecipe(recipe, variants)]
            : [.. RecipeList.Select(entry => entry == known ? new KnownRecipe(recipe, [.. entry.Variants.Union(variants).Order()]) : entry)];

        return true;
    }

    public List<string> Names()
        => [.. RecipeList.SelectMany(entry => !RecipeTable.TryGetByWireIndex(entry.Recipe, out var recipe) ? []
            : recipe.Variants.All(entry.Variants.Contains) ? [recipe.Name]
            : entry.Variants.Select(RecipeVariantTable.NameOf).OfType<string>())];

    public void Restore(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            if (RecipeTable.TryGetByName(name, out var recipe))
                Learn(recipe.WireIndex, recipe.Variants);
            else if (RecipeVariantTable.TryGet(Util.ComputeCrc32(name), out var variant) && RecipeTable.TryGetByVariant(variant.WireIndex, out var parent))
                Learn(parent.WireIndex, [variant.WireIndex]);
        }
    }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (parameterName.Equals(nameof(RecipeList), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteEscapedCount((uint)RecipeList.Count, RecipeListEscape);

            foreach (var entry in RecipeList)
            {
                bitStream.WriteRangedIndex(entry.Recipe, RecipeTable.RecipeTableCount);
                bitStream.WriteEscapedCount((uint)entry.Variants.Count, VariantListEscape);

                foreach (var variant in entry.Variants)
                    bitStream.WriteRangedIndex(variant, RecipeTable.VariantTableCount);
            }

            return true;
        }

        if (parameterName.Equals(nameof(NumberOfRecipeScrollsUsed), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteRanged((uint)Math.Clamp(NumberOfRecipeScrollsUsed, 0, (int)ScrollsUsedMax), ScrollsUsedMax);
            return true;
        }

        return false;
    }
}
