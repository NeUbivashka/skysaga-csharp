using System.Linq;
using Microsoft.EntityFrameworkCore;
using SkySaga.Data;
using SkySaga.Data.Entities;

namespace SkySaga.Game.Database;

public sealed record BlueprintView(Blueprint Blueprint, string? AuthorName, int Likes)
{
    public BlueprintRecord Record => BlueprintRecord.Of(Blueprint, AuthorName, Likes);
}

public static class BlueprintStore
{
    public static BlueprintDraft? Draft(Guid worldId)
    {
        using var context = GameDatabase.Context();
        return context.BlueprintDrafts.AsNoTracking().SingleOrDefault(d => d.WorldId == worldId);
    }

    public static int StudioCount(Guid characterId)
    {
        using var context = GameDatabase.Context();
        return context.BlueprintDrafts.Count(d => d.State == BlueprintDraftState.Open && context.Worlds.Any(w => w.Id == d.WorldId && w.OwnerCharacterId == characterId));
    }

    public static Guid CreateStudio(Guid characterId, MapSpecInfo spec, string name)
        => GameDatabase.Run(async context =>
        {
            var studio = WorldCatalog.BlueprintStudio(context, TemplateStore.DataDirectory, characterId, spec, name);
            await context.SaveChangesAsync();
            return studio.Id;
        });

    public static void SaveDraft(BlueprintDraft draft)
        => GameDatabase.Run(async context =>
        {
            context.BlueprintDrafts.Update(draft);
            return await context.SaveChangesAsync();
        });

    public static void Submit(BlueprintDraft draft, Blueprint blueprint)
        => GameDatabase.Run(async context =>
        {
            context.BlueprintDrafts.Update(draft);
            context.Blueprints.Add(blueprint);
            return await context.SaveChangesAsync();
        });

    public static void Ensure(Blueprint blueprint)
    {
        using var context = GameDatabase.Context();

        if (context.Blueprints.SingleOrDefault(b => b.Id == blueprint.Id) is { } stored)
            context.Entry(stored).CurrentValues.SetValues(blueprint);
        else
            context.Blueprints.Add(blueprint);

        context.SaveChanges();
    }

    public static BlueprintView? Load(Guid blueprintId)
    {
        using var context = GameDatabase.Context();

        return context.Blueprints.AsNoTracking().SingleOrDefault(b => b.Id == blueprintId) is { } blueprint
            ? new BlueprintView(blueprint, context.Characters.Where(c => c.Id == blueprint.CreatorId).Select(c => c.Name).SingleOrDefault(),
                context.BlueprintLikes.Count(l => l.BlueprintId == blueprintId))
            : null;
    }

    public static Guid? Revoke(Guid blueprintId, Guid characterId)
        => GameDatabase.Run(async context =>
        {
            if (await context.Blueprints.SingleOrDefaultAsync(b => b.Id == blueprintId && b.CreatorId == characterId && b.Listed) is not { DraftWorldId: { } worldId } blueprint
                || await context.BlueprintDrafts.SingleOrDefaultAsync(d => d.WorldId == worldId) is not { State: BlueprintDraftState.Submitted } draft)
                return (Guid?)null;

            blueprint.Listed = false;
            blueprint.DraftWorldId = null;
            draft.State = BlueprintDraftState.Open;
            draft.BlueprintId = Guid.NewGuid();
            await context.SaveChangesAsync();
            return worldId;
        });

    public static bool AddSale(Guid blueprintId)
        => GameDatabase.Run(async context => await context.Blueprints.Where(b => b.Id == blueprintId && b.Listed)
            .ExecuteUpdateAsync(update => update.SetProperty(b => b.Sales, b => b.Sales + 1).SetProperty(b => b.UnclaimedSales, b => b.UnclaimedSales + 1)) != 0);

    public static int TakeReward(Guid blueprintId, Guid characterId)
        => GameDatabase.Run(async context =>
        {
            if (await context.Blueprints.SingleOrDefaultAsync(b => b.Id == blueprintId && b.CreatorId == characterId) is not { UnclaimedSales: >= Blueprint.SalesPerReward } blueprint)
                return 0;

            blueprint.UnclaimedSales -= Blueprint.SalesPerReward;
            await context.SaveChangesAsync();
            return Blueprint.SalesPerReward;
        });

    public static BlueprintProjector? Projector(Guid id)
    {
        using var context = GameDatabase.Context();
        return context.BlueprintProjectors.AsNoTracking().SingleOrDefault(p => p.Id == id);
    }

    public static Guid CreateProjector(Guid blueprintId)
        => GameDatabase.Run(async context =>
        {
            var projector = new BlueprintProjector { Id = Guid.NewGuid(), BlueprintId = blueprintId, CreatedAt = DateTimeOffset.UtcNow };
            context.BlueprintProjectors.Add(projector);
            await context.SaveChangesAsync();
            return projector.Id;
        });

    public static void SaveDelivered(Guid id, string delivered)
        => GameDatabase.Enqueue(context => context.BlueprintProjectors.Where(p => p.Id == id).ExecuteUpdateAsync(update => update.SetProperty(p => p.Delivered, delivered)));

    public static void DeleteProjector(Guid id)
        => GameDatabase.Enqueue(context => context.BlueprintProjectors.Where(p => p.Id == id).ExecuteDeleteAsync());

    public static void DeleteDestroyedStudios(Guid? worldId = null)
    {
        using var context = GameDatabase.Context();
        var deleted = context.Worlds
            .Where(w => (worldId == null || w.Id == worldId) && context.BlueprintDrafts.Any(d => d.WorldId == w.Id && d.State == BlueprintDraftState.Destroyed))
            .ExecuteDelete();

        if (deleted > 0)
            Console.WriteLine($"[Blueprints] {deleted} discarded drafts deleted.");
    }
}
