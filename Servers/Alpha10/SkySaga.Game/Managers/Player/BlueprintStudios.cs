using System.Linq;
using SkySaga.Data;
using SkySaga.Data.Entities;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.Player;

public static class BlueprintStudios
{
    public const string Scroll = "BlueprintStudioCreator";

    private const string CreatorEntity = "BlueprintCreator";
    private const int MaxNameLength = 64;
    private const uint GeneralFailure = 0;

    private static readonly uint StudioSpec = Util.ComputeCrc32(BlueprintRules.Data.StudioMapSpec);
    private const string MarksName = "CrafterCurrency";

    private static readonly uint Marks = Util.ComputeCrc32(MarksName);
    private static readonly TimeSpan RescanInterval = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan LeaveDelay = TimeSpan.FromSeconds(4);

    public static bool Teaches(uint mapSpecCrc) => mapSpecCrc == StudioSpec;

    public static bool Create(PlayerConnection connection, uint mapSpecCrc)
    {
        if (connection.CharacterId is not { } characterId || !Teaches(mapSpecCrc)
            || MapSpecCatalog.For(TemplateStore.DataDirectory).Find(BlueprintRules.Data.StudioMapSpec) is not { } spec
            || BlueprintStore.StudioCount(characterId) >= BlueprintRules.Data.MaximumStudios)
        {
            Console.WriteLine($"[Blueprints] {connection.CharacterName} may not create a studio from 0x{mapSpecCrc:X8}.");
            return false;
        }

        var studio = BlueprintStore.CreateStudio(characterId, spec, "");

        Guilds.Refresh(connection);
        connection.SendAfterSync(new ExtraBlueprintStudioCreated { StudioUuid = studio });
        Console.WriteLine($"[Blueprints] {connection.CharacterName} owns a new studio {studio}.");
        return true;
    }

    public static bool MayEdit(IWorldManager world, Vector3Int voxel)
        => !world.Info.IsStudio || BlueprintGeometry.IsBuildable(voxel) && CreatorOf(world) is { BlueprintUuid: null };

    private static ClientBlueprintCreatorComponent? CreatorOf(IWorldManager world)
        => world.EntityManager.Entities.FirstOrDefault(entity => entity.Name == CreatorEntity) is { } entity
            && entity.TryGetComponent<ClientBlueprintCreatorComponent>(out var creator) ? creator : null;

    public static void Prepare(IWorldManager world)
    {
        if (!world.Info.IsStudio || BlueprintStore.Draft(world.Info.Id) is not { } draft
            || world.EntityManager.Entities.FirstOrDefault(entity => entity.Name == CreatorEntity) is not { } entity
            || !entity.TryGetComponent<ClientBlueprintCreatorComponent>(out var creator))
            return;

        if (entity.TryGetComponent<ClientOwnerComponent>(out var owner))
            owner.Owner = world.Info.OwnerCharacterId;

        creator.BlueprintName = draft.Name;
        creator.BlueprintPhotoUuidList = draft.Photos;
        creator.BlueprintTagList = [.. draft.Tags.Select(tag => (uint)tag)];
        creator.AllowGenericProps = draft.AllowGenericProps;
        creator.BlueprintUuid = draft.State == BlueprintDraftState.Submitted ? draft.BlueprintId : null;
        creator.ScannedRevision = world.Revision;
        creator.Show(BlueprintCapture.Of(world));
    }

    public static void Reopened(PlayerConnection connection, Guid studioId)
    {
        if (connection.Server.Worlds.Loaded.FirstOrDefault(world => world.Info.Id == studioId) is { } studio && CreatorOf(studio.Manager) is { } creator)
            creator.BlueprintUuid = null;
    }

    public static void Tick(PlayerConnection connection)
    {
        var world = connection.WorldManager;

        if (!world.Info.IsStudio || CreatorOf(world) is not { } creator || creator.ScannedRevision == world.Revision || DateTime.UtcNow < creator.NextScanUtc)
            return;

        creator.NextScanUtc = DateTime.UtcNow + RescanInterval;
        creator.ScannedRevision = world.Revision;
        creator.Show(BlueprintCapture.Of(world));
    }

    private static (ClientBlueprintCreatorComponent Creator, BlueprintDraft Draft, Guid Character)? Editable(PlayerConnection connection, uint creatorId, string request)
    {
        var world = connection.WorldManager;

        if (connection.IsPlayerInitialized && connection.CharacterId is { } characterId && world.Info.IsStudio && world.Info.OwnerCharacterId == characterId
            && world.EntityManager.TryGetEntity((int)creatorId, out var entity) && entity.TryGetComponent<ClientBlueprintCreatorComponent>(out var creator)
            && BlueprintStore.Draft(world.Info.Id) is { State: BlueprintDraftState.Open } draft)
            return (creator, draft, characterId);

        Console.WriteLine($"[Blueprints] {request} by {connection.CharacterName} refused in {world.Info.Kind} {world.Info.Id}.");
        return null;
    }

    public static void SetName(PlayerConnection connection, uint creatorId, string name)
    {
        if (Editable(connection, creatorId, "name") is not { } studio)
            return;

        name = name.Trim();

        if (name.Length > MaxNameLength || name.Any(char.IsControl))
        {
            Console.WriteLine($"[Blueprints] bad name of {name.Length} characters refused.");
            return;
        }

        studio.Draft.Name = name;
        BlueprintStore.SaveDraft(studio.Draft);
        studio.Creator.BlueprintName = name;
        Console.WriteLine($"[Blueprints] draft {studio.Draft.WorldId} is named \"{name}\".");
    }

    public static void SetPhotos(PlayerConnection connection, uint creatorId, List<Guid> photos)
    {
        if (Editable(connection, creatorId, "photos") is not { } studio)
            return;

        studio.Draft.Photos = [.. PublishStore.PhotosOf(studio.Character, photos)];
        BlueprintStore.SaveDraft(studio.Draft);
        studio.Creator.BlueprintPhotoUuidList = studio.Draft.Photos;
        Console.WriteLine($"[Blueprints] draft {studio.Draft.WorldId} has {studio.Draft.Photos.Length} of {photos.Count} photos.");
    }

    public static void SetTags(PlayerConnection connection, uint creatorId, List<uint> tags)
    {
        if (Editable(connection, creatorId, "tags") is not { } studio)
            return;

        List<uint> known = [.. tags.Where(BlueprintRules.IsTag).Distinct()];
        studio.Draft.Tags = [.. known.Select(tag => (long)tag)];
        BlueprintStore.SaveDraft(studio.Draft);
        studio.Creator.BlueprintTagList = known;
        Console.WriteLine($"[Blueprints] draft {studio.Draft.WorldId} has {known.Count} of {tags.Count} tags.");
    }

    public static void SetAllowGenericProps(PlayerConnection connection, uint creatorId, bool allow)
    {
        if (Editable(connection, creatorId, "generic props") is not { } studio)
            return;

        studio.Draft.AllowGenericProps = allow;
        BlueprintStore.SaveDraft(studio.Draft);
        studio.Creator.AllowGenericProps = allow;
        Console.WriteLine($"[Blueprints] draft {studio.Draft.WorldId} allows props of any colour: {allow}.");
    }

    public static void Destroy(PlayerConnection connection, uint creatorId)
    {
        if (Editable(connection, creatorId, "destroy") is not { } studio)
        {
            if (CreatorOf(connection.WorldManager) is { } creator)
                creator.BlueprintDestructionFailureCount++;

            return;
        }

        studio.Draft.State = BlueprintDraftState.Destroyed;
        BlueprintStore.SaveDraft(studio.Draft);
        Guilds.Refresh(connection);
        SendEveryoneHome(connection, DateTime.UtcNow);
        Console.WriteLine($"[Blueprints] {connection.CharacterName} discarded the draft {studio.Draft.WorldId}.");
    }

    private static void SendEveryoneHome(PlayerConnection connection, DateTime due)
    {
        foreach (var player in connection.PlayerConnectionManager.GetAllConnections())
            player.ReturnHomeDueUtc = due;
    }

    public static void Submit(PlayerConnection connection, uint creatorId)
    {
        if (Editable(connection, creatorId, "submit") is not { } studio || !connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet))
        {
            if (CreatorOf(connection.WorldManager) is { } creator)
                Fail(creator, "not the open draft of this player");

            return;
        }

        var capture = BlueprintCapture.Of(connection.WorldManager);
        var cost = BlueprintRules.SubmissionCost(capture.RetailCost);
        var funds = wallet.Balance(Marks);

        studio.Creator.ScannedRevision = connection.WorldManager.Revision;
        studio.Creator.Show(capture);

        if (Validate(studio.Draft, capture, cost, funds) is { } reason)
        {
            Fail(studio.Creator, reason);
            return;
        }

        var blueprint = new Blueprint
        {
            Id = studio.Draft.BlueprintId,
            DraftWorldId = studio.Draft.WorldId,
            CreatorId = studio.Character,
            Name = studio.Draft.Name,
            Photos = studio.Draft.Photos,
            Tags = studio.Draft.Tags,
            AllowGenericProps = studio.Draft.AllowGenericProps,
            VoxelTypeCount = capture.Source.Voxels.Count,
            VoxelCount = capture.VoxelCount,
            PropTypeCount = capture.Source.Props.Count,
            PropCount = capture.PropCount,
            SizeX = capture.Size.X,
            SizeY = capture.Size.Y,
            SizeZ = capture.Size.Z,
            OriginX = capture.Origin.X,
            OriginY = capture.Origin.Y,
            OriginZ = capture.Origin.Z,
            RetailCost = capture.RetailCost,
            SubmissionCost = cost,
            Commission = BlueprintRules.Commission(capture.RetailCost),
            Listed = true,
            CreatedAt = DateTimeOffset.UtcNow,
            Source = capture.Source.ToBytes()
        };

        studio.Draft.State = BlueprintDraftState.Submitted;
        BlueprintStore.Submit(studio.Draft, blueprint);
        wallet.Add(Marks, -cost);
        studio.Creator.BlueprintUuid = blueprint.Id;

        Mailbox.SendItem(connection, "BLUEPRINT_CREATION_SUBMIT_MAILED_TITLE", "BLUEPRINT_CREATION_SUBMIT_MAILED_BODY",
            Util.ComputeCrc32(BlueprintRules.Data.ProjectorItem), 1, referenceId: BlueprintProject.Create(blueprint.Id));
        connection.SaveState();
        Guilds.Refresh(connection);
        JobChallengeProgress.Spent(connection, "BlueprintSubmission", MarksName, cost);
        connection.SendAfterSync(new BlueprintSubmissionNotification { Message = blueprint.Name });
        SendEveryoneHome(connection, DateTime.UtcNow + LeaveDelay);

        Console.WriteLine($"[Blueprints] {connection.CharacterName} submitted {blueprint.Id} \"{blueprint.Name}\": {blueprint.VoxelCount} voxels of {blueprint.VoxelTypeCount} types, "
            + $"{blueprint.PropCount} props of {blueprint.PropTypeCount} types, size {capture.Size}, retail {blueprint.RetailCost}, paid {cost}.");
    }

    private static void Fail(ClientBlueprintCreatorComponent creator, string reason)
    {
        creator.FailureType = GeneralFailure;
        creator.BlueprintSubmissionFailureCount++;
        Console.WriteLine($"[Blueprints] submission refused: {reason}.");
    }

    private static string? Validate(BlueprintDraft draft, BlueprintCapture capture, int cost, int funds)
    {
        var rules = BlueprintRules.Data;

        return draft.Name.Length == 0 ? "no name"
            : draft.Photos.Length == 0 ? "no photo"
            : draft.Tags.Length == 0 ? "no tag"
            : !capture.IsValid || capture.VoxelCount < rules.MinimumVoxelCount && capture.PropCount < rules.MinimumPropCount ? "too few voxels and props"
            : capture.PropCount > rules.MaximumPropCount ? $"{capture.PropCount} props"
            : capture.RetailCost > rules.MaximumRetailCost ? $"retail cost {capture.RetailCost}"
            : funds < cost ? $"costs {cost}, has {funds}"
            : null;
    }
}
