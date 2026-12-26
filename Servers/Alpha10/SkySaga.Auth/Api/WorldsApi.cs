using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SkySaga.Data;
using SkySaga.Data.Entities;
using SkySaga.Auth.Services;

namespace SkySaga.Auth.Api;

public static class WorldsApi
{
    private static readonly object[] IslandMapSpec =
    [
        "Forest", 0, "Home_Island_Adventure", "Easy", "", WorldCatalog.DefaultSeed, "BiomePalette_Forest_HomeIsland",
        0, 0, 0, "Home_Island", 0, "Special", "HomeIsland_6x4x6", 0, "Home_Island_World", "NoEvent"
    ];

    private static object[] CardSpec(MapSpecInfo info, long seed)
    {
        object Name(int slot) => info.Searchable[slot].Length == 0 ? 0 : info.Searchable[slot];

        return
        [
            Name(0), Name(1), Name(2), Name(3), "", seed, Name(4), Name(5), Name(6), Name(7), Name(8), Name(9), Name(10), Name(11), Name(12),
            info.RootFeature, Name(13)
        ];
    }

    private const int MaxCards = 100;
    private static readonly string[] Activities = ["PVP", "Race", "PhotoLandmark", "PhotoPlayer"];

    public static void MapWorldsApi(this WebApplication app)
    {
        app.MapGet("/api/persistent-record/worlds/listforowner/{owner:guid}", ListForOwnerAsync);
        app.MapGet("/api/persistent-record/worlds/homeworldforowner/{owner:guid}", HomeWorldForOwnerAsync);
        app.MapPost("/api/persistent-record/worlds/getSpecific", GetSpecificAsync);
        app.MapPost("/api/persistent-record/worlds/multiGet", MultiGetAsync);
    }

    private static async Task<IResult> ListForOwnerAsync(Guid owner, HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory, GameData gameData)
    {
        await using var db = await factory.CreateDbContextAsync();

        if (await db.Guilds.AnyAsync(g => g.Id == owner))
        {
            var cards = new List<Dictionary<string, object?>>();

            foreach (var world in await db.Worlds.AsNoTracking().Where(w => w.OwnerGuildId == owner && w.PublishedOf == null).OrderBy(w => w.CreatedAt).ToListAsync())
                cards.Add(await CardAsync(db, gameData, world));

            return Results.Json(cards);
        }

        if (!await db.Characters.AnyAsync(c => c.Id == owner))
            return Results.Json(Array.Empty<object>());

        WorldCatalog.HomeIsland(db, gameData.Directory, owner);

        var owned = new List<Dictionary<string, object?>>();

        foreach (var island in await db.Worlds.AsNoTracking().Where(w => w.Kind == WorldKind.Island && w.OwnerCharacterId == owner && w.PublishedOf == null)
            .OrderBy(w => w.CreatedAt).ToListAsync())
            owned.Add(await CardAsync(db, gameData, island));

        if (await SocialApi.RequesterAsync(request, accounts) == owner)
            foreach (var studio in await db.Worlds.AsNoTracking()
                .Where(w => w.OwnerCharacterId == owner && db.BlueprintDrafts.Any(d => d.WorldId == w.Id && d.State != BlueprintDraftState.Destroyed))
                .OrderBy(w => w.CreatedAt).ToListAsync())
                owned.Add(await CardAsync(db, gameData, studio));

        return Results.Json(owned);
    }

    private static async Task<IResult> HomeWorldForOwnerAsync(Guid owner, IDbContextFactory<SkySagaDbContext> factory, GameData gameData)
    {
        await using var db = await factory.CreateDbContextAsync();

        return await db.Characters.AnyAsync(c => c.Id == owner)
            ? Results.Json(await CardAsync(db, gameData, WorldCatalog.HomeIsland(db, gameData.Directory, owner)))
            : Results.NotFound();
    }

    private static async Task<IResult> GetSpecificAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory, GameData gameData)
    {
        using var body = await JsonDocument.ParseAsync(request.Body);
        var root = body.RootElement;
        var text = root.TryGetProperty("uuid", out var direct) ? direct.GetString()
            : root.TryGetProperty("params", out var parameters) && parameters.TryGetProperty("uuid", out var nested) ? nested.GetString()
            : null;

        await using var db = await factory.CreateDbContextAsync();

        var worldId = Guid.TryParse(text, out var parsed) ? parsed : Guid.Empty;
        var world = await FindAsync(db, worldId)
            ?? new World { Id = worldId, Kind = WorldKind.CharacterCreation, Template = "", Seed = WorldCatalog.DefaultSeed };

        var card = await CardAsync(db, gameData, world);
        var result = new Dictionary<string, object?>(card) { ["result"] = card };

        return Results.Json(result);
    }

    private static async Task<IResult> MultiGetAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory, GameData gameData)
    {
        var ids = SocialApi.Uuids(await SocialApi.BodyAsync(request), "ids");
        var cards = new List<Dictionary<string, object?>>();

        await using var db = await factory.CreateDbContextAsync();

        foreach (var id in ids.Distinct().Take(MaxCards))
            if (await FindAsync(db, id) is { } world)
                cards.Add(await CardAsync(db, gameData, world));

        return Results.Json(new { result = cards });
    }

    private static async Task<World?> FindAsync(SkySagaDbContext db, Guid worldId)
        => await db.Worlds.AsNoTracking().SingleOrDefaultAsync(w => w.Id == worldId) is { } world
            ? world.PublishedOf is { } original ? await db.Worlds.AsNoTracking().SingleOrDefaultAsync(w => w.Id == original) : world
            : null;

    private static async Task<Dictionary<string, object?>> CardAsync(SkySagaDbContext db, GameData gameData, World world)
    {
        var ownerName = world.OwnerCharacterId is { } owner
            ? await db.Characters.Where(c => c.Id == owner).Select(c => c.Name).SingleOrDefaultAsync()
            : world.OwnerGuildId is { } guild
                ? await db.Guilds.Where(g => g.Id == guild).Select(g => g.Name).SingleOrDefaultAsync()
                : null;

        var definedSpec = MapSpecCatalog.For(gameData.Directory).Find(world.MapSpec) is { } info ? CardSpec(info, world.Seed) : IslandMapSpec;
        var loadedSpec = await db.LoadedWorlds.AsNoTracking().Where(w => w.WorldId == world.Id).Select(w => w.MapSpec).SingleOrDefaultAsync();
        object mapSpec = loadedSpec is null
            ? new object[] { definedSpec.Select((value, index) => index == 5 ? world.Seed : value).ToArray(), new object[] { "", 0 }, Array.Empty<object>(), "" }
            : JsonDocument.Parse(loadedSpec).RootElement;

        var published = await db.PublishedIslands.AsNoTracking().SingleOrDefaultAsync(i => i.WorldId == world.Id);

        var draft = world.Kind == WorldKind.BlueprintStudio ? await db.BlueprintDrafts.AsNoTracking().SingleOrDefaultAsync(d => d.WorldId == world.Id) : null;

        var card = new Dictionary<string, object?>
        {
            ["uuid"] = world.Id.ToString(),
            ["mapSpec"] = mapSpec,
            ["owner"] = (world.OwnerGuildId ?? world.OwnerCharacterId)?.ToString() ?? "",
            ["ownerName"] = ownerName ?? "",
            ["ownerType"] = world.OwnerGuildId is null ? "C" : "G",
            ["name"] = (published?.CopyId is null ? world.Name : published.Name) ?? world.Kind switch
            {
                WorldKind.Hub => "The City of Last Light",
                WorldKind.Island => WorldCatalog.HomeIslandName,
                _ => ""
            },
            ["created"] = world.CreatedAt.ToUnixTimeMilliseconds(),
            ["updated"] = (published?.PublishedAt ?? world.LastVisitedAt ?? world.CreatedAt).ToUnixTimeMilliseconds(),
            ["homeWorld"] = world.Kind == WorldKind.Island,
            ["published"] = published?.CopyId is not null,
            ["publishId"] = published?.PublishId ?? 0,
            ["likes"] = await db.IslandLikes.CountAsync(l => l.WorldId == world.Id && l.Liked),
            ["visits"] = await db.IslandVisits.CountAsync(v => v.WorldId == world.Id),
            ["photoIds"] = published?.Photos.Select(id => id.ToString()).ToArray() ?? [],
            ["engagement"] = Activities.ElementAtOrDefault(published?.Activity ?? 3) ?? Activities[3],
            ["tagCrcs"] = published?.Tags.Select(tag => (int)(uint)tag).ToArray() ?? []
        };

        if (draft is not null)
        {
            card["blueprint"] = true;
            card["submitted"] = draft.State == BlueprintDraftState.Submitted;
            card["studioName"] = draft.Name;
            card["photoIds"] = draft.Photos.Select(id => id.ToString()).ToArray();
        }

        return card;
    }
}
