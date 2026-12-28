using System.Linq;

namespace SkySaga.Game.Managers.World;

public static class TreeGrowth
{
    public const byte TreeVoxel = 19;

    private const byte PlusX = 0, MinusX = 1, PlusZ = 2, MinusZ = 3, Up = 4, Down = 5, Same = 6;
    private const int VineStraightDown = 23, VineEnd = 30, VineMinLength = 6, VineMaxLength = 7;

    private static readonly Vector3Int[] Offsets =
        [new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1), new(0, 1, 0), new(0, -1, 0), new(0, 0, 0), new(0, 1, 0)];

    private static readonly Dictionary<int, byte[]> JunctionArms = new()
    {
        [3] = [MinusZ],
        [4] = [PlusZ, MinusZ],
        [5] = [PlusX, MinusZ],
        [6] = [MinusX, PlusZ, MinusZ],
        [7] = [PlusX, MinusX, PlusZ, MinusZ]
    };

    private const int BaseMesh0 = 0, BaseMesh1 = 1, TrunkMesh = 2, TopMesh = 8, BranchMesh = 9, BranchEndMesh = 10,
        LeavesTopMesh = 12, LeavesMidMesh = 13, LeavesMidBMesh = 14, LeavesBranchMesh = 15;

    private const int FirstJunctionMesh = 3, JunctionMeshes = 5;
    private const int ForestMinHeight = 6, ForestMaxHeight = 20, SmallTree = 9, LowestBranch = 2, HighestLowestBranch = 5, MountainMinHeight = 7, MountainMaxHeight = 15;
    private const int PalmMinHeight = 5, PalmMaxHeight = 13, BambooMinHeight = 6, BambooMaxHeight = 14;
    private const int BranchChance = 8, RingChance = 45, SideChance = 27;

    public readonly record struct Placed(TreePart Part, Vector3Int Block);

    public static List<Placed> Grow(TreeTypeInfo type, Random random, int room = int.MaxValue, int? length = null) => type.Name switch
    {
        "PalmTree" => GrowPalm(type, random),
        "BambooTree" => GrowBamboo(type, random),
        "DesertCactus" => GrowCactus(type, random),
        "Vine" => GrowVine(type, random, length ?? random.Next(VineMinLength, VineMaxLength + 1)),
        "ForestTree" => GrowForest(type, random, room),
        "MountainTree" => GrowMountain(type, random, room),
        _ => []
    };

    private static List<Placed> GrowVine(TreeTypeInfo type, Random random, int length)
    {
        var builder = new Builder(type, random);
        var parent = -1;

        for (var i = 0; i < length - 1; i++)
            parent = builder.Add(type.Parts[VineStraightDown], parent, parent < 0 ? Same : Down);

        builder.Add(type.Parts[VineEnd], parent, Down);

        return builder.Parts;
    }

    private sealed class Builder(TreeTypeInfo type, Random random)
    {
        public readonly List<Placed> Parts = [];

        public int Add(TreePartInfo info, int parent, byte direction, bool decoration = false)
        {
            var block = parent < 0 ? new Vector3Int(0, 0, 0) : Parts[parent].Block + Offsets[direction];
            Parts.Add(new Placed(new TreePart(info.Id, direction, parent, 0, decoration, TreeVoxel), block));
            return Parts.Count - 1;
        }

        public List<TreePartInfo> Named(string mesh)
            => [.. type.Parts.Values.Where(part => part.MeshName.Equals(mesh, StringComparison.OrdinalIgnoreCase)).OrderBy(part => part.Id)];

        public List<TreePartInfo> Prefixed(string prefix)
            => [.. type.Parts.Values.Where(part => part.MeshName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).OrderBy(part => part.Id)];

        public TreePartInfo? Pick(List<TreePartInfo> options) => options.Count == 0 ? null : options[random.Next(options.Count)];

        public TreePartInfo? OfMesh(int mesh) => Pick([.. type.Parts.Values.Where(part => part.Mesh == mesh).OrderBy(part => part.Id)]);

        private TreePartInfo? Facing(int mesh, byte direction)
            => type.Parts.Values.Where(part => part.Mesh == mesh).OrderBy(part => part.Id).FirstOrDefault(part => Pointing(part) == direction);

        public void Crown(int trunk)
        {
            if (OfMesh(TopMesh) is not { } top)
                return;

            var current = Add(top, trunk, Up);

            if (OfMesh(LeavesTopMesh) is { } leaves)
                Add(leaves, current, Same, true);
        }

        public void Branch(int junction, byte direction, int length)
        {
            var current = junction;

            for (var step = 1; step < length && Facing(BranchMesh, direction) is { } section; step++)
                current = Add(section, current, direction);

            if (Facing(BranchEndMesh, direction) is not { } end)
                return;

            current = Add(end, current, direction);

            if (Facing(LeavesBranchMesh, direction) is { } cluster)
                Add(cluster, current, Same, true);
        }

        public void Frond(int top, string mesh, float yaw)
        {
            if (Named(mesh).FirstOrDefault(part => part.Rotation.Y == yaw) is { } frond)
                Add(frond, top, Same, true);
        }
    }

    private static List<Placed> GrowPalm(TreeTypeInfo type, Random random)
    {
        var tree = new Builder(type, random);

        if (tree.Pick(tree.Prefixed("ScatterPalmTreeBase")) is not { } basePart || tree.Pick(tree.Named("ScatterPalmTreeMid")) is not { } mid)
            return tree.Parts;

        var current = tree.Add(basePart, -1, 0);

        for (int level = 0, height = random.Next(PalmMinHeight, PalmMaxHeight + 1); level < height; level++)
            current = tree.Add(mid, current, Up);

        if (tree.Pick(tree.Prefixed("ScatterPalmTreeTop")) is { } top)
            current = tree.Add(top, current, Up);

        var (corner, straight) = random.Next(2) == 0 ? ('A', 'B') : ('C', 'D');

        foreach (var yaw in new[] { 0f, 90f, 180f, -90f })
        {
            tree.Frond(current, $"ScatterPalmTreeLeaf{corner}{"AB"[random.Next(2)]}", yaw);
            tree.Frond(current, $"ScatterPalmTreeLeaf{straight}{"AB"[random.Next(2)]}", yaw);
        }

        return tree.Parts;
    }

    private static List<Placed> GrowBamboo(TreeTypeInfo type, Random random)
    {
        var tree = new Builder(type, random);
        var yaw = new[] { 0f, 90f, 180f, -90f }[random.Next(4)];

        TreePartInfo? Facing(string mesh) => tree.Named(mesh).FirstOrDefault(part => part.Rotation.Y == yaw);

        if (Facing("ScatterBambooTreeBase") is not { } basePart || Facing("ScatterBambooTreeMid") is not { } mid)
            return tree.Parts;

        var current = tree.Add(basePart, -1, 0);
        var rings = tree.Prefixed("ScatterBambooTreeLeafMid");

        for (int level = 0, height = random.Next(BambooMinHeight, BambooMaxHeight + 1); level < height; level++)
        {
            current = tree.Add(mid, current, Up);

            if (level > 1 && level % 2 == 0 && tree.Pick(rings) is { } ring)
                tree.Add(ring, current, Same, true);
        }

        if (Facing("ScatterBambooTreeTop") is { } top)
            current = tree.Add(top, current, Up);

        var crown = "AB"[random.Next(2)];

        foreach (var segment in "ABC")
            tree.Frond(current, $"ScatterBambooTreeLeaf{crown}{segment}", yaw);

        return tree.Parts;
    }

    private static List<Placed> GrowCactus(TreeTypeInfo type, Random random)
    {
        var tree = new Builder(type, random);

        if (tree.Pick(tree.Named("ScatterDesertCactusTreeTrunk")) is not { } trunk)
            return tree.Parts;

        var junctions = tree.Named("ScatterDesertCactusTreeBranchJunction");
        var corners = tree.Named("ScatterDesertCactusTreeBranchCorner");
        var upright = tree.Named("ScatterDesertCactusTreeBranch").Where(part => part.Rotation.X == 0 && part.Rotation.Z == 0).ToList();
        var height = 4 + random.Next(4);
        var armLevel = 1 + random.Next(Math.Max(1, height - 3));
        var current = tree.Add(trunk, -1, 0);

        for (var level = 1; level < height; level++)
        {
            if (level == armLevel && tree.Pick(junctions) is { } junction)
            {
                current = tree.Add(junction, current, Up);
                var arm = Turn(Direction(-MathF.Sin(junction.Rotation.Z * MathF.PI / 180f), 0f), junction.Rotation.Y);
                var outward = Opposite(arm);

                if (corners.FirstOrDefault(corner => Turn(PlusX, corner.Rotation.Y) == outward) is { } corner)
                {
                    var branch = tree.Add(corner, current, arm);

                    for (int step = 0, length = 1 + random.Next(2); step < length && tree.Pick(upright) is { } piece; step++)
                        branch = tree.Add(piece, branch, Up);

                    if (tree.Pick(tree.Named("ScatterDesertCactusTreeFlower")) is { } flower)
                        tree.Add(flower, branch, Same, true);
                }

                continue;
            }

            current = tree.Add(trunk, current, Up);
        }

        if (tree.Pick(tree.Named("ScatterDesertCactusTreeLeavesTop")) is { } cap)
            tree.Add(cap, current, Same, true);

        return tree.Parts;
    }

    private static byte Opposite(byte direction) => direction switch
    {
        PlusX => MinusX,
        MinusX => PlusX,
        PlusZ => MinusZ,
        MinusZ => PlusZ,
        _ => direction
    };

    private static List<Placed> GrowMountain(TreeTypeInfo type, Random random, int room)
    {
        var tree = new Builder(type, random);

        if (tree.OfMesh(BaseMesh0) is not { } basePart || tree.OfMesh(BaseMesh1) is not { } neck || tree.OfMesh(TrunkMesh) is not { } trunk)
            return tree.Parts;

        var current = tree.Add(basePart, -1, 0);
        var height = Height(random, MountainMinHeight, MountainMaxHeight, room);
        var bare = 1 + random.Next(Math.Max(1, height / 4));

        for (var level = 1; level < height; level++)
        {
            current = tree.Add(level == 1 ? neck : trunk, current, Up);

            if (level > bare && tree.OfMesh(level % 2 == 0 ? LeavesMidMesh : LeavesMidBMesh) is { } ring)
                tree.Add(ring, current, Same, true);
        }

        tree.Crown(current);

        return tree.Parts;
    }

    private static List<Placed> GrowForest(TreeTypeInfo type, Random random, int room)
    {
        var tree = new Builder(type, random);

        if (tree.OfMesh(BaseMesh0) is not { } basePart || tree.OfMesh(BaseMesh1) is not { } neck || tree.OfMesh(TrunkMesh) is not { } trunk)
            return tree.Parts;

        var current = tree.Add(basePart, -1, 0);
        var height = Height(random, ForestMinHeight, ForestMaxHeight, room);
        var bare = height < SmallTree ? 1 + random.Next(2) : random.Next(LowestBranch, HighestLowestBranch + 1);
        var isGap = true;

        for (var level = 1; level < height; level++)
        {
            var isUnderCrown = level == height - 1;
            var roll = random.Next(100);

            if (level > bare && !isUnderCrown && roll < BranchChance && tree.OfMesh(FirstJunctionMesh + random.Next(JunctionMeshes)) is { } junction)
            {
                current = tree.Add(junction, current, Up);
                isGap = false;

                foreach (var arm in Arms(junction))
                    tree.Branch(current, arm, level < height / 2 ? 1 + random.Next(2) : 1);

                continue;
            }

            current = tree.Add(level == 1 ? neck : trunk, current, Up);

            if (level <= bare)
                continue;

            var leaves = isUnderCrown || isGap || roll < BranchChance + RingChance ? LeavesMidMesh
                : roll < BranchChance + RingChance + SideChance ? LeavesMidBMesh
                : -1;

            isGap = leaves < 0;

            if (!isGap && tree.OfMesh(leaves) is { } ring)
                tree.Add(ring, current, Same, true);
        }

        tree.Crown(current);

        return tree.Parts;
    }

    private static int Height(Random random, int least, int most, int room) => Math.Min((random.Next(least, most + 1) + random.Next(least, most + 1)) / 2, Math.Max(room - 1, 2));

    public static Vector3Int Offset(byte direction) => Offsets[direction];

    private static byte[] Arms(TreePartInfo junction)
        => JunctionArms.TryGetValue(junction.Mesh, out var arms) ? [.. arms.Select(arm => Turn(arm, junction.Rotation.Y))] : [];

    private static byte Pointing(TreePartInfo part)
    {
        if (part.Mesh is BranchMesh or BranchEndMesh)
        {
            var x = part.Rotation.X * MathF.PI / 180f;
            var z = part.Rotation.Z * MathF.PI / 180f;
            return Direction(-MathF.Sin(z) * MathF.Cos(x), MathF.Sin(x));
        }

        return Turn(PlusX, part.Rotation.Y);
    }

    private static byte Turn(byte direction, float yawDegrees)
    {
        var offset = Offsets[direction];
        var yaw = yawDegrees * MathF.PI / 180f;
        return Direction(offset.X * MathF.Cos(yaw) + offset.Z * MathF.Sin(yaw), -offset.X * MathF.Sin(yaw) + offset.Z * MathF.Cos(yaw));
    }

    private static byte Direction(float x, float z)
        => MathF.Abs(x) >= MathF.Abs(z) ? (x >= 0 ? PlusX : MinusX) : (z >= 0 ? PlusZ : MinusZ);
}
