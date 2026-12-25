using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SkySaga.Auth.Services;
using SkySaga.Data;
using SkySaga.Data.Entities;

namespace SkySaga.Auth.Api;

public static class PublishedIslandsApi
{
    private const string Route = "/api/persistent-record";
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;
    private const int LikeWeight = 3;

    private static readonly string[] IdFields = ["ids", "worlds", "worldIds", "ugcIds", "world", "id"];

    public static void MapPublishedIslandsApi(this WebApplication app)
    {
        app.MapPost($"{Route}/world/like", (HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory) => LikeAsync(request, accounts, factory, true));
        app.MapPost($"{Route}/world/unlike", (HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory) => LikeAsync(request, accounts, factory, false));
        app.MapPost($"{Route}/world/like/find/batch", LikeCountsAsync);
        app.MapPost($"{Route}/world/like/character/batch", LikedByCharacterAsync);
        app.MapPost($"{Route}/worlds/visits/multicount", VisitCountsAsync);

        app.MapPost($"{Route}/worlds/engagements/worlds", EngagementCountsAsync);
        app.MapPost($"{Route}/worlds/engagements/numberPromotions", PromotionsAsync);
        app.MapPost($"{Route}/worlds/engagements/engagement/multiavailable", RewardsAvailableAsync);

        app.MapPost($"{Route}/character/favourite/add", (HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory) => FavouriteAsync(request, accounts, factory, true));
        app.MapPost($"{Route}/character/favourite/delete", (HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory) => FavouriteAsync(request, accounts, factory, false));
        app.MapPost($"{Route}/character/favourite/find/batch", FavouritesBatchAsync);
        app.MapGet($"{Route}/character/favourite/findAll/{{character:guid}}", AllFavouritesAsync);

        app.MapPost($"{Route}/world/buildpermission/batch", WorldPermissionsAsync);
        app.MapPost($"{Route}/world/buildpermission/set", SetWorldPermissionAsync);
        app.MapPost($"{Route}/world/buildpermission/character/batch", CharacterPermissionsAsync);

        app.MapPost($"{Route}/curatedcontent/ugcbrowserworldcontent/_search", SearchAsync);
        app.MapPost($"{Route}/curatedcontent/dsscontent/_search", FeaturedAsync);
    }

    private static List<Guid> Ids(JsonElement body)
        => [.. IdFields.SelectMany(field => SocialApi.Uuids(body, field)).Distinct().Take(MaxPageSize)];

    private static IQueryable<PublishedIsland> Published(SkySagaDbContext db) => db.PublishedIslands.AsNoTracking().Where(i => i.CopyId != null);

    private static async Task<IResult> LikeAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory, bool liked)
    {
        var id = Ids(await SocialApi.BodyAsync(request)).FirstOrDefault();

        if (await SocialApi.RequesterAsync(request, accounts) is not { } me)
            return SocialApi.Refuse(StatusCodes.Status401Unauthorized, "No game session");

        await using var db = await factory.CreateDbContextAsync();

        if (!await db.PublishedIslands.AnyAsync(i => i.WorldId == id && (i.CopyId != null || !liked)))
            return SocialApi.Refuse(StatusCodes.Status404NotFound, "Island not published");

        var now = DateTimeOffset.UtcNow;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO island_likes (world_id, character_id, liked_at, liked, counted) VALUES ({id}, {me}, {now}, {liked}, false)
            ON CONFLICT (world_id, character_id) DO UPDATE SET liked = excluded.liked
            """);

        Console.WriteLine($"[Islands] {me} {(liked ? "likes" : "unlikes")} {id}");
        return Results.Json(new { result = new { } });
    }

    private static async Task<IResult> LikeCountsAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var ids = Ids(await SocialApi.BodyAsync(request));

        await using var db = await factory.CreateDbContextAsync();
        var counts = await db.IslandLikes.Where(l => l.Liked && ids.Contains(l.WorldId)).GroupBy(l => l.WorldId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count);

        return Counts(ids, counts);
    }

    private static async Task<IResult> VisitCountsAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var ids = Ids(await SocialApi.BodyAsync(request));

        await using var db = await factory.CreateDbContextAsync();
        var counts = await db.IslandVisits.Where(v => ids.Contains(v.WorldId)).GroupBy(v => v.WorldId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count);

        return Counts(ids, counts);
    }

    private static IResult Counts(List<Guid> ids, Dictionary<Guid, int> counts)
        => Results.Json(new { result = ids.Select(id => new { id = id.ToString(), count = counts.GetValueOrDefault(id) }) });

    private static async Task<IResult> LikedByCharacterAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
    {
        var ids = Ids(await SocialApi.BodyAsync(request));
        var me = await SocialApi.RequesterAsync(request, accounts);

        await using var db = await factory.CreateDbContextAsync();
        var liked = await db.IslandLikes.Where(l => l.Liked && l.CharacterId == me && ids.Contains(l.WorldId)).Select(l => l.WorldId).ToListAsync();

        return Results.Text($"{{\"result\":[{string.Join(",", liked.Select(id => $"{{\"{id}\"}},1"))}]}}", "application/json");
    }

    private static async Task<IResult> EngagementCountsAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var ids = Ids(await SocialApi.BodyAsync(request));

        await using var db = await factory.CreateDbContextAsync();
        var counts = await db.IslandEngagements.Where(e => ids.Contains(e.WorldId)).GroupBy(e => e.WorldId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count);

        return Results.Json(new { result = new { worlds = ids.ToDictionary(id => id.ToString(), id => new { engagements = counts.GetValueOrDefault(id) }) } });
    }

    private static async Task<IResult> PromotionsAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var ids = Ids(await SocialApi.BodyAsync(request));

        await using var db = await factory.CreateDbContextAsync();
        var promotions = await db.PublishedIslands.Where(i => ids.Contains(i.WorldId)).ToDictionaryAsync(i => i.WorldId, i => i.Promotions);

        return Results.Json(new { result = new { promotions = ids.ToDictionary(id => id.ToString(), id => promotions.GetValueOrDefault(id)) } });
    }

    private static async Task<IResult> RewardsAvailableAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
    {
        var ids = Ids(await SocialApi.BodyAsync(request));
        var me = await SocialApi.RequesterAsync(request, accounts);

        await using var db = await factory.CreateDbContextAsync();
        var available = await Published(db)
            .Where(i => ids.Contains(i.WorldId) && i.Promotions > 0
                && !db.IslandEngagements.Any(e => e.WorldId == i.WorldId && e.CharacterId == me && e.Rewarded)
                && !db.Worlds.Any(w => w.Id == i.WorldId
                    && (w.OwnerCharacterId == me || db.GuildMembers.Any(m => m.GuildId == w.OwnerGuildId && m.CharacterId == me))))
            .Select(i => i.WorldId).ToListAsync();

        return Results.Json(new { result = new { ugcIds = available.Select(id => id.ToString()) } });
    }

    private static async Task<IResult> FavouriteAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory, bool add)
    {
        var id = Ids(await SocialApi.BodyAsync(request)).FirstOrDefault();

        if (await SocialApi.RequesterAsync(request, accounts) is not { } me)
            return SocialApi.Refuse(StatusCodes.Status401Unauthorized, "No game session");

        await using var db = await factory.CreateDbContextAsync();

        if (!add)
            await db.IslandFavourites.Where(f => f.CharacterId == me && f.WorldId == id).ExecuteDeleteAsync();
        else if (await db.Worlds.AnyAsync(w => w.Id == id && w.PublishedOf == null && (w.Kind == WorldKind.Island || w.Kind == WorldKind.GuildIsland)))
        {
            var now = DateTimeOffset.UtcNow;
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO island_favourites (character_id, world_id, added_at) VALUES ({me}, {id}, {now}) ON CONFLICT DO NOTHING");
        }
        else
            return SocialApi.Refuse(StatusCodes.Status404NotFound, "Island not found");

        Console.WriteLine($"[Islands] {me} {(add ? "adds" : "removes")} favourite {id}");
        return Results.Json(new { result = new { } });
    }

    private static async Task<IResult> FavouritesBatchAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
    {
        var ids = Ids(await SocialApi.BodyAsync(request));
        var me = await SocialApi.RequesterAsync(request, accounts);

        await using var db = await factory.CreateDbContextAsync();
        var favourites = await db.IslandFavourites.Where(f => f.CharacterId == me && ids.Contains(f.WorldId)).Select(f => f.WorldId).ToListAsync();

        return Results.Json(new { result = ids.Select(id => new { world = id.ToString(), favourite = favourites.Contains(id) }) });
    }

    private static async Task<IResult> AllFavouritesAsync(Guid character, HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
    {
        if (await SocialApi.RequesterAsync(request, accounts) != character)
            return SocialApi.Refuse(StatusCodes.Status403Forbidden, "Not your character");

        await using var db = await factory.CreateDbContextAsync();
        var favourites = await db.IslandFavourites.Where(f => f.CharacterId == character).OrderByDescending(f => f.AddedAt).Select(f => f.WorldId).ToListAsync();

        return Results.Json(new { result = favourites.Select(id => id.ToString()) });
    }

    private static async Task<IResult> WorldPermissionsAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var ids = Ids(await SocialApi.BodyAsync(request));

        await using var db = await factory.CreateDbContextAsync();
        var open = await db.Worlds.Where(w => ids.Contains(w.Id) && (w.BuildAccess == WorldAccess.Everyone || w.BuildAccess == WorldAccess.Friends)).Select(w => w.Id).ToListAsync();

        return Results.Json(new { result = ids.ToDictionary(id => id.ToString(), open.Contains) });
    }

    private static async Task<IResult> SetWorldPermissionAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
    {
        var body = await SocialApi.BodyAsync(request);
        var id = Ids(body).FirstOrDefault();

        if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("canBuild", out var flag) || flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return SocialApi.Refuse(StatusCodes.Status400BadRequest, "No canBuild");

        var canBuild = flag.GetBoolean();

        if (await SocialApi.RequesterAsync(request, accounts) is not { } me)
            return SocialApi.Refuse(StatusCodes.Status401Unauthorized, "No game session");

        await using var db = await factory.CreateDbContextAsync();
        var changed = await db.Worlds.Where(w => w.Id == id && (w.Kind == WorldKind.Island || w.Kind == WorldKind.BlueprintStudio) && w.PublishedOf == null && w.OwnerCharacterId == me)
            .ExecuteUpdateAsync(update => update.SetProperty(w => w.BuildAccess, canBuild ? WorldAccess.Friends : WorldAccess.Owner));

        if (changed == 0)
            return SocialApi.Refuse(StatusCodes.Status403Forbidden, "Not your island");

        Console.WriteLine($"[Islands] {me} {(canBuild ? "lets friends" : "no longer lets friends")} build on {id}");
        return Results.Json(new { result = new { } });
    }

    private static async Task<IResult> CharacterPermissionsAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
    {
        var ids = Ids(await SocialApi.BodyAsync(request));
        var me = await SocialApi.RequesterAsync(request, accounts);

        await using var db = await factory.CreateDbContextAsync();
        var worlds = await db.Worlds.AsNoTracking().Where(w => ids.Contains(w.Id)).Select(w => new
        {
            w.Id,
            Open = w.BuildAccess == WorldAccess.Everyone || w.BuildAccess == WorldAccess.Friends,
            Character = w.OwnerCharacterId == me
                || w.BuildAccess == WorldAccess.Everyone
                || w.BuildAccess == WorldAccess.Friends && db.Friendships.Any(f => f.CharacterId == w.OwnerCharacterId && f.FriendId == me)
                || w.BuildAccess == WorldAccess.Guild && db.GuildMembers.Any(m => m.GuildId == w.OwnerGuildId && m.CharacterId == me)
                || db.BuildPermissions.Any(p => p.OwnerId == w.OwnerCharacterId && p.GranteeId == me)
        }).ToListAsync();

        return Results.Json(new { result = worlds.Select(w => new { world = w.Id.ToString(), worldPermission = w.Open, characterPermission = w.Character }) });
    }

    private static async Task<IResult> SearchAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var body = await SocialApi.BodyAsync(request);
        var first = Math.Max(0, SocialApi.Number(body, "first") ?? 0);
        var pageSize = Math.Clamp(SocialApi.Number(body, "pageSize") ?? DefaultPageSize, 0, MaxPageSize);
        var promotedCount = Math.Clamp(SocialApi.Number(body, "promotedCount") ?? 0, 0, MaxPageSize);
        var sort = SocialApi.Text(body, "sort") ?? "hotness";
        var name = (SocialApi.Text(body, "nameSearch") ?? "").Trim().ToLower();
        var owner = (SocialApi.Text(body, "ownerNameSearch") ?? "").Trim().ToLower();
        var now = DateTimeOffset.UtcNow;
        var day = now.AddDays(-1);
        var week = now.AddDays(-7);

        await using var db = await factory.CreateDbContextAsync();
        var islands = Published(db);

        if (name.Length > 0)
            islands = islands.Where(i => i.Name.ToLower().Contains(name));

        if (owner.Length > 0)
            islands = islands.Where(i => db.Worlds.Any(w => w.Id == i.WorldId
                && (db.Characters.Any(c => c.Id == w.OwnerCharacterId && c.Name.ToLower().Contains(owner))
                    || db.Guilds.Any(g => g.Id == w.OwnerGuildId && g.Name.ToLower().Contains(owner)))));

        var total = await islands.CountAsync();
        var ordered = sort.ToLowerInvariant() switch
        {
            "likes" => islands.OrderByDescending(i => db.IslandLikes.Count(l => l.WorldId == i.WorldId && l.Liked)),
            "visits" => islands.OrderByDescending(i => db.IslandVisits.Count(v => v.WorldId == i.WorldId)),
            "onedaylikes" => islands.OrderByDescending(i => db.IslandLikes.Count(l => l.WorldId == i.WorldId && l.Liked && l.LikedAt > day)),
            "onedayvisits" => islands.OrderByDescending(i => db.IslandVisits.Count(v => v.WorldId == i.WorldId && v.VisitedAt > day)),
            "sevendaylikes" => islands.OrderByDescending(i => db.IslandLikes.Count(l => l.WorldId == i.WorldId && l.Liked && l.LikedAt > week)),
            "sevendayvisits" => islands.OrderByDescending(i => db.IslandVisits.Count(v => v.WorldId == i.WorldId && v.VisitedAt > week)),
            _ => islands.OrderByDescending(i => db.IslandVisits.Count(v => v.WorldId == i.WorldId && v.VisitedAt > week)
                + LikeWeight * db.IslandLikes.Count(l => l.WorldId == i.WorldId && l.Liked && l.LikedAt > week))
        };

        var hot = await ordered.ThenByDescending(i => i.PublishedAt).ThenBy(i => i.WorldId).Skip(first).Take(pageSize)
            .Select(i => new { i.WorldId, i.Photos }).ToListAsync();
        var promoted = await islands.Where(i => i.Promotions > 0).OrderBy(_ => EF.Functions.Random()).Take(promotedCount)
            .Select(i => new { i.WorldId, i.Photos }).ToListAsync();

        Console.WriteLine($"[Islands] search sort {sort}, name '{name}', owner '{owner}': {hot.Count} of {total}, {promoted.Count} promoted");

        var photoIds = hot.Concat(promoted).SelectMany(i => i.Photos).Distinct().ToList();
        var photos = new Dictionary<Guid, object>();

        foreach (var photo in await db.Photos.AsNoTracking().Where(p => photoIds.Contains(p.Id) && p.UploadedAt != null).ToListAsync())
            photos[photo.Id] = await PhotosApi.RecordAsync(db, photo, request);

        object Entry(Guid id, Guid[] thumbnails) => new { id = id.ToString(), thumbnails = thumbnails.Where(photos.ContainsKey).Select(photo => photos[photo]) };

        return Results.Json(new
        {
            result = new
            {
                totalHotWorldCount = total,
                hotUgcWorlds = hot.Select(i => Entry(i.WorldId, i.Photos)),
                promotedUgcWorlds = promoted.Select(i => Entry(i.WorldId, i.Photos))
            }
        });
    }

    private static async Task<IResult> FeaturedAsync(IDbContextFactory<SkySagaDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();
        var featured = await Published(db).Where(i => i.Featured).OrderByDescending(i => i.PublishedAt).Take(MaxPageSize).Select(i => i.WorldId).ToListAsync();

        return Results.Json(new { result = new { worlds = featured.Select(id => new { id = id.ToString() }) } });
    }
}
