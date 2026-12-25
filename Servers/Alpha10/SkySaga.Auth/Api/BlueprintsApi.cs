using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SkySaga.Auth.Services;
using SkySaga.Data;
using SkySaga.Data.Entities;

namespace SkySaga.Auth.Api;

public static class BlueprintsApi
{
    private const string Route = "/api/persistent-record";
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;
    private const int LikeWeight = 3;

    public static void MapBlueprintsApi(this WebApplication app)
    {
        app.MapPost($"{Route}/curatedcontent/ugcbrowserblueprintcontent/_search", SearchAsync);
        app.MapPost($"{Route}/blueprints/_submittedBy", SubmittedByAsync);
        app.MapPost($"{Route}/blueprints/_like", (HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory) => LikeAsync(request, accounts, factory, true));
        app.MapPost($"{Route}/blueprints/_unlike", (HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory) => LikeAsync(request, accounts, factory, false));
        app.MapPost($"{Route}/blueprints/bulk/_doesLike", LikedByCharacterAsync);
    }

    private static List<long> Tags(JsonElement body)
        => body.ValueKind == JsonValueKind.Object && body.TryGetProperty("tagCrcs", out var tags) && tags.ValueKind == JsonValueKind.Array
            ? [.. tags.EnumerateArray().Where(tag => tag.ValueKind == JsonValueKind.Number && tag.TryGetInt64(out _)).Select(tag => (long)(uint)tag.GetInt64()).Distinct()]
            : [];

    private static async Task<IResult> SearchAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var body = await SocialApi.BodyAsync(request);
        var first = Math.Max(0, SocialApi.Number(body, "first") ?? 0);
        var pageSize = Math.Clamp(SocialApi.Number(body, "pageSize") ?? DefaultPageSize, 0, MaxPageSize);
        var name = (SocialApi.Text(body, "nameSearch") ?? "").Trim().ToLower();
        var owner = (SocialApi.Text(body, "ownerNameSearch") ?? "").Trim().ToLower();
        var sort = SocialApi.Text(body, "sort") ?? "hotness";
        var week = DateTimeOffset.UtcNow.AddDays(-7);

        await using var db = await factory.CreateDbContextAsync();
        var blueprints = db.Blueprints.AsNoTracking().Where(b => b.Listed);

        foreach (var tag in Tags(body))
            blueprints = blueprints.Where(b => b.Tags.Contains(tag));

        if (name.Length > 0)
            blueprints = blueprints.Where(b => b.Name.ToLower().Contains(name));

        if (owner.Length > 0)
            blueprints = blueprints.Where(b => db.Characters.Any(c => c.Id == b.CreatorId && c.Name.ToLower().Contains(owner)));

        var total = await blueprints.CountAsync();
        var ordered = sort.ToLowerInvariant() switch
        {
            "likes" => blueprints.OrderByDescending(b => db.BlueprintLikes.Count(l => l.BlueprintId == b.Id)),
            "price" => blueprints.OrderBy(b => b.RetailCost),
            _ => blueprints.OrderByDescending(b => b.Sales + LikeWeight * db.BlueprintLikes.Count(l => l.BlueprintId == b.Id && l.LikedAt > week))
        };

        var found = await ordered.ThenByDescending(b => b.CreatedAt).ThenBy(b => b.Id).Skip(first).Take(pageSize).Select(b => new
        {
            b.Id, b.CreatorId, b.Name, b.Photos, b.Tags, b.RetailCost, b.SizeX, b.SizeY, b.SizeZ, b.CreatedAt,
            Author = db.Characters.Where(c => c.Id == b.CreatorId).Select(c => c.Name).SingleOrDefault(),
            Likes = db.BlueprintLikes.Count(l => l.BlueprintId == b.Id)
        }).ToListAsync();

        var photoIds = found.SelectMany(b => b.Photos).Distinct().ToList();
        var photos = new Dictionary<Guid, object>();

        foreach (var photo in await db.Photos.AsNoTracking().Where(p => photoIds.Contains(p.Id) && p.UploadedAt != null).ToListAsync())
            photos[photo.Id] = await PhotosApi.RecordAsync(db, photo, request);

        Console.WriteLine($"[Blueprints] search sort {sort}, name '{name}', owner '{owner}', {Tags(body).Count} tags: {found.Count} of {total}");

        return Results.Json(new
        {
            result = new
            {
                totalHotBlueprintCount = total,
                hotUgcBlueprints = found.Select(b => new
                {
                    ownerId = b.CreatorId.ToString(),
                    ownerName = b.Author ?? "",
                    id = b.Id.ToString(),
                    name = b.Name,
                    likes = b.Likes,
                    price = b.RetailCost,
                    width = b.SizeX,
                    height = b.SizeY,
                    depth = b.SizeZ,
                    photoId = b.Photos.Select(id => id.ToString()).FirstOrDefault() ?? "",
                    tagCrcs = b.Tags.Select(tag => (int)(uint)tag),
                    creationDate = b.CreatedAt.ToUnixTimeMilliseconds(),
                    thumbnails = b.Photos.Where(photos.ContainsKey).Select(photo => photos[photo])
                })
            }
        });
    }

    private static async Task<IResult> SubmittedByAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
    {
        var body = await SocialApi.BodyAsync(request);
        var from = Math.Max(0, SocialApi.Number(body, "fromIndex") ?? 0);
        var pageSize = Math.Clamp(SocialApi.Number(body, "pageSize") ?? DefaultPageSize, 0, MaxPageSize);
        var creator = SocialApi.Uuids(body, "characterId").FirstOrDefault();

        if (await SocialApi.RequesterAsync(request, accounts) != creator)
            return SocialApi.Refuse(StatusCodes.Status403Forbidden, "Not your character");

        await using var db = await factory.CreateDbContextAsync();
        var submitted = db.Blueprints.AsNoTracking().Where(b => b.CreatorId == creator && (b.Listed || b.UnclaimedSales >= Blueprint.SalesPerReward));
        var total = await submitted.CountAsync();
        var name = await db.Characters.Where(c => c.Id == creator).Select(c => c.Name).SingleOrDefaultAsync();
        var page = await submitted.OrderByDescending(b => b.CreatedAt).ThenBy(b => b.Id).Skip(from).Take(pageSize).Select(b => new
        {
            creatorId = b.CreatorId.ToString(),
            creatorName = name ?? "",
            id = b.Id.ToString(),
            name = b.Name,
            voxelTypeCount = b.VoxelTypeCount,
            voxelCount = b.VoxelCount,
            propTypeCount = b.PropTypeCount,
            propCount = b.PropCount,
            allowGenericProps = b.AllowGenericProps,
            likes = db.BlueprintLikes.Count(l => l.BlueprintId == b.Id),
            listingCost = b.SubmissionCost,
            retailCost = b.RetailCost,
            commission = b.Commission,
            sales = b.Sales,
            unclaimedSales = b.UnclaimedSales,
            width = b.SizeX,
            height = b.SizeY,
            depth = b.SizeZ,
            photoIds = b.Photos,
            tags = b.Tags,
            originX = b.OriginX,
            originY = b.OriginY,
            originZ = b.OriginZ,
            created = b.CreatedAt
        }).ToListAsync();

        Console.WriteLine($"[Blueprints] submitted by {creator}: {page.Count} of {total}");

        return Results.Json(new
        {
            result = new
            {
                total,
                fromIndex = from,
                blueprints = page.Select(b => new
                {
                    b.creatorId, b.creatorName, b.id, b.name, b.voxelTypeCount, b.voxelCount, b.propTypeCount, b.propCount, b.allowGenericProps, b.likes,
                    b.listingCost, b.retailCost, b.commission, b.sales, b.unclaimedSales, b.width, b.height, b.depth,
                    photoIds = b.photoIds.Select(id => id.ToString()),
                    tagCrcs = b.tags.Select(tag => (int)(uint)tag),
                    b.originX, b.originY, b.originZ,
                    created = b.created.ToUnixTimeMilliseconds()
                })
            }
        });
    }

    private static async Task<IResult> LikeAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory, bool liked)
    {
        var id = SocialApi.Uuids(await SocialApi.BodyAsync(request), "blueprintId").FirstOrDefault();

        if (await SocialApi.RequesterAsync(request, accounts) is not { } me)
            return SocialApi.Refuse(StatusCodes.Status401Unauthorized, "No game session");

        await using var db = await factory.CreateDbContextAsync();

        if (!await db.Blueprints.AnyAsync(b => b.Id == id && (b.Listed || !liked)))
            return SocialApi.Refuse(StatusCodes.Status404NotFound, "Blueprint not for sale");

        if (liked)
        {
            var now = DateTimeOffset.UtcNow;
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO blueprint_likes (blueprint_id, character_id, liked_at) VALUES ({id}, {me}, {now}) ON CONFLICT DO NOTHING");
        }
        else
        {
            await db.BlueprintLikes.Where(l => l.BlueprintId == id && l.CharacterId == me).ExecuteDeleteAsync();
        }

        Console.WriteLine($"[Blueprints] {me} {(liked ? "likes" : "unlikes")} {id}");
        return Results.Json(new { result = new { } });
    }

    private static async Task<IResult> LikedByCharacterAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
    {
        var ids = SocialApi.Uuids(await SocialApi.BodyAsync(request), "blueprintIds").Distinct().Take(MaxPageSize).ToList();
        var me = await SocialApi.RequesterAsync(request, accounts);

        await using var db = await factory.CreateDbContextAsync();
        var liked = await db.BlueprintLikes.Where(l => l.CharacterId == me && ids.Contains(l.BlueprintId)).Select(l => l.BlueprintId).ToListAsync();

        return Results.Json(new { result = liked.ToDictionary(id => id.ToString(), _ => true) });
    }
}
