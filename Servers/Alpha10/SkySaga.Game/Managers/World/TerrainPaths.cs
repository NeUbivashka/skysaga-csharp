using System.Linq;

namespace SkySaga.Game.Managers.World;

public static partial class TerrainGenerator
{
    private const float PathWander = 1.4f;
    private const float PathWanderScale = 0.06f;
    private const float PathClimb = 6f;
    private const float PathCliff = 60f;
    private const float PathSolid = 1.5f;
    private const float PathFrayed = 3.1f;
    private const float PathClearing = 6.5f;
    private const int ArrivalView = 14;

    private static readonly (int X, int Z)[] PathSteps = [(1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, 1), (-1, -1), (1, -1)];

    private sealed partial class Map
    {
        private readonly HashSet<int> _path = [];
        private float _arrivalYaw;

        private bool OnPath(int x, int z, int margin)
        {
            for (var dz = -margin; dz <= margin; dz++)
                for (var dx = -margin; dx <= margin; dx++)
                    if (_path.Contains((z + dz) * _sizeX + x + dx))
                        return true;

            return false;
        }

        public void PlacePaths(Vector3Int arrival)
        {
            var wander = Perlin.Permutation(_seed ^ 0x50415448);
            var blocked = new bool[_height.Length];
            var route = new HashSet<int> { arrival.Z * _sizeX + arrival.X };
            var sites = _sites.Where(site => site.Landmark.Kind is "Surface" or "Entrance").Select(site => (site.X, site.Z))
                .OrderBy(site => (site.X - arrival.X) * (site.X - arrival.X) + (site.Z - arrival.Z) * (site.Z - arrival.Z)).ToList();

            for (var cell = 0; cell < blocked.Length; cell++)
                blocked[cell] = _height[cell] <= _seaLevel;

            foreach (var giant in _giants)
            {
                var reach = (int)MathF.Ceiling(giant.Radius) + 3;

                for (var z = Math.Max(0, giant.Z - reach); z <= Math.Min(_sizeZ - 1, giant.Z + reach); z++)
                    for (var x = Math.Max(0, giant.X - reach); x <= Math.Min(_sizeX - 1, giant.X + reach); x++)
                        blocked[z * _sizeX + x] |= Near(x, z, giant.X, giant.Z, reach);
            }

            foreach (var (x, z) in sites)
            {
                var path = FindPath(route, z * _sizeX + x, wander, blocked);

                if (route.Count == 1 && path.Count > 1)
                {
                    var ahead = path[^Math.Min(ArrivalView, path.Count)];
                    var angle = MathF.Atan2(ahead % _sizeX - arrival.X, ahead / _sizeX - arrival.Z) * 180f / MathF.PI;
                    _arrivalYaw = MathF.Round(angle / 90f) * 90f;
                    FaceArrival((((int)_arrivalYaw / 90) + 4) % 4);
                }

                route.UnionWith(path);

                Pave(x, z, PathClearing - 2f, PathClearing);
            }

            if (sites.Count > 0)
                foreach (var cell in route)
                    Pave(cell % _sizeX, cell / _sizeX, PathSolid, PathFrayed);
        }

        private void Pave(int centreX, int centreZ, float solid, float frayed)
        {
            var reach = (int)MathF.Ceiling(frayed);

            for (var dz = -reach; dz <= reach; dz++)
                for (var dx = -reach; dx <= reach; dx++)
                {
                    var (x, z) = (centreX + dx, centreZ + dz);
                    var distance = MathF.Sqrt(dx * dx + dz * dz);
                    var fray = (uint)HashCell(x, z) % 100 / 100f;

                    if (distance <= solid + fray * fray * (frayed - solid) && HeightAt(x, z) - 1 > _beachLevel)
                        _path.Add(z * _sizeX + x);
                }
        }

        private List<int> FindPath(HashSet<int> from, int target, int[] wander, bool[] blocked)
        {
            var cost = new float[_height.Length];
            var previous = new int[_height.Length];
            var closed = new bool[_height.Length];
            var (targetX, targetZ) = (target % _sizeX, target / _sizeX);
            var open = new PriorityQueue<int, float>();

            float Left(int x, int z) => MathF.Sqrt((x - targetX) * (x - targetX) + (z - targetZ) * (z - targetZ));

            Array.Fill(cost, float.MaxValue);
            Array.Fill(previous, -1);

            foreach (var cell in from)
            {
                cost[cell] = 0f;
                open.Enqueue(cell, Left(cell % _sizeX, cell / _sizeX));
            }

            while (open.TryDequeue(out var cell, out _) && cell != target)
            {
                if (closed[cell])
                    continue;

                closed[cell] = true;

                var (x, z) = (cell % _sizeX, cell / _sizeX);

                foreach (var (dx, dz) in PathSteps)
                {
                    var (nextX, nextZ) = (x + dx, z + dz);

                    if (nextX < 0 || nextZ < 0 || nextX >= _sizeX || nextZ >= _sizeZ || blocked[nextZ * _sizeX + nextX])
                        continue;

                    var next = nextZ * _sizeX + nextX;
                    var climb = Math.Abs(_height[next] - _height[cell]);
                    var step = (dx != 0 && dz != 0 ? 1.41f : 1f) * (1f + PathWander * (1f + Perlin.At(wander, nextX * PathWanderScale, nextZ * PathWanderScale)));
                    var total = cost[cell] + step + (climb > 1 ? PathCliff * climb : PathClimb * climb);

                    if (total >= cost[next])
                        continue;

                    cost[next] = total;
                    previous[next] = cell;
                    open.Enqueue(next, total + Left(nextX, nextZ));
                }
            }

            var path = new List<int>();

            if (previous[target] < 0)
                return path;

            for (var cell = target; cell >= 0; cell = previous[cell])
                path.Add(cell);

            return path;
        }
    }
}
