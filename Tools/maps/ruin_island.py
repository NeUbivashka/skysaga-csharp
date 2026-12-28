"""Data/RuinIsland*.json.gz: the archipelago with a ruined castle, the first home island of a new player."""
import gzip
import json
import math
import os
from random import Random

from targets import GAME

CHUNKS = (6, 4, 6)
WIDTH, HEIGHT, LENGTH = (c * 32 for c in CHUNKS)
EAST, GROUND, NORTH = 97, 42, 84
SOIL, GRASS, ROCK, SAND, STONE, WOOD, PATH = 201, 202, 203, 204, 205, 206, 207
GENERIC = {SOIL: "TopLayer", GRASS: "ExposedTopLayer", ROCK: "Rock_1", SAND: "CoastFloor", STONE: "Stone_2", WOOD: "Wood_1", PATH: "Path"}
VARIANTS = {"RuinIsland": ("ForestTree", "Ivy", ("Shrub_B", "Grass_Clump_Wild_B", "Grass_Clump_Wild_B"), "Shrub_B", "Forest_Rabbit"),
            "RuinIslandArctic": ("MountainTree", "Ivy_Arctic", ("Shrub_B",), "Shrub_B", "Arctic_Rabbit"),
            "RuinIslandDesert": ("DesertCactus", "Ivy_Desert", ("Shrub_CottonPlant_A",), "Shrub_CottonPlant_A", "Desert_Rabbit"),
            "RuinIslandJungle": ("PalmTree", "Ivy_Jungle", ("Shrub_Broadleaf_Plant_A", "Shrub_Fern_A"), "Shrub_Large_Flower_B", "Forest_Rabbit")}
COURT_TREE, COURT_TREE_SEED = (106, 104), 19
PLANTS, OPEN_GAP, WALL_PLANT = 55, .85, "Shrub_Fern_Large_A"
OUTLINE = ((-4, 9), (-6, 12), (-9, 16), (-11, 17), (-13, 19), (-14, 20), (-14, 22), (-15, 23), (-16, 23), (-16, 24), (-17, 25), (-18, 26), (-18, 27),
           (-18, 28), (-19, 33), (-19, 35), (-20, 37), (-20, 38), (-20, 39), (-20, 40), (-21, 40), (-21, 41), (-21, 41), (-21, 41), (-22, 41), (-22, 41),
           (-22, 41), (-22, 41), (-22, 41), (-22, 40), (-22, 40), (-22, 39), (-22, 38), (-22, 37), (-22, 35), (-21, 32), (-21, 29), (-20, 28), (-20, 28),
           (-20, 27), (-19, 27), (-18, 26), (-18, 26), (-18, 25), (-17, 24), (-17, 23), (-17, 22), (-16, 21), (-16, 20), (-15, 18), (-13, 17), (-10, 16),
           (-9, 15), (-8, 14), (-9, 13), (-10, 13), (-11, 13), (-11, 12), (-10, 12), (-10, 11), (-9, 10), (-8, 10), (-6, 9), (-3, 6))
OUTLINE_SOUTH = -8
# east, north, radius, height over the main island, trees, ruin (east, north, half width, height)
ISLETS = ((-42, 84, 21, 29, 11, (-39, 87, 4, 13)), (-53, 38, 19, 12, 12, (-57, 41, 4, 15)), (-58, 52, 7, 35, 2, None), (-70, 48, 7, 33, 2, None),
          (-73, 21, 10, 20, 3, (-73, 22, 2, 5)), (-58, 12, 5, 26, 1, None), (-53, -35, 7, -8, 1, None), (-63, -50, 9, -14, 2, None),
          (23, -60, 7, -10, 1, None), (36, -62, 10, -14, 2, (36, -60, 2, 3)), (69, 18, 12, -9, 2, None), (66, 35, 5, -3, 0, None),
          (43, 69, 7, 14, 1, None), (43, 80, 9, 27, 3, None), (30, 90, 10, 56, 2, None), (62, 84, 12, 17, 6, (60, 84, 3, 6)), (73, 69, 4, 28, 0, None),
          (5, -75, 6, -12, 0, None))
IVY_PARTS = {(1, 0, 0): (19, 25, 31), (-1, 0, 0): (20, 26, 32), (0, 0, 1): (21, 27, 33), (0, 0, -1): (22, 28, 34), (0, 1, 0): (23, 29, 35)}
MAILBOX = (3, 38)


class Archipelago:
    def __init__(self, tree, ivy, plants, flower, creature):
        self.random = Random("Forest Ruins")
        self.tree, self.ivy, self.plants, self.flower, self.creature = tree, ivy, plants, flower, creature
        self.blocks = {}
        self.entities = []
        self.walls = []
        self.grid = [[self.random.random() for _ in range(64)] for _ in range(64)]
        self.main = {(e, OUTLINE_SOUTH + i) for i, (west, east) in enumerate(OUTLINE) for e in range(west, east + 1)}

    def noise(self, a, b, scale=4.0):
        fa, fb = a / scale + 100, b / scale + 100
        ia, ib = int(fa), int(fb)
        ta, tb = fa - ia, fb - ib
        row = lambda r: self.grid[r % 64][ia % 64] * (1 - ta) + self.grid[r % 64][(ia + 1) % 64] * ta
        return row(ib) * (1 - tb) + row(ib + 1) * tb

    def put(self, e, h, n, block):
        x, y, z = e + EAST, h + GROUND, n + NORTH
        if 0 <= x < WIDTH and 0 <= y < HEIGHT and 0 <= z < LENGTH:
            if block is None:
                self.blocks.pop((x, y, z), None)
            else:
                self.blocks[x, y, z] = block

    def at(self, e, h, n):
        return self.blocks.get((e + EAST, h + GROUND, n + NORTH))

    def box(self, e0, e1, h0, h1, n0, n1, block):
        for e in range(e0, e1 + 1):
            for h in range(h0, h1 + 1):
                for n in range(n0, n1 + 1):
                    self.put(e, h, n, block)

    def wall(self, e, n, top, base=0):
        for h in range(base, top + 1):
            self.put(e, h, n, STONE)
            self.walls.append((e, h, n))

    def prop(self, name, e, h, n, yaw=0, **extra):
        self.entities.append({"name": name, "x": e + EAST, "y": h + GROUND, "z": n + NORTH, "yaw": yaw, **extra})

    def rubble(self, e, h, n):
        self.prop("Rubble_1x1x1_" + self.random.choice("ABCD"), e, h, n, self.random.choice((0, 90, 180, 270)), materials=["Stone_White"] * 3)

    def grow(self, e, h, n):
        seed = self.random.randrange(1, 1000)
        self.prop("Tree", e, h, n, treeType=self.tree, seed=COURT_TREE_SEED if (e + EAST, n + NORTH) == COURT_TREE else seed)


def land(island, cells, height):
    """Grass and soil on a cone of rock that hangs down below."""
    depth = {c: 1 for c in cells if any((c[0] + a, c[1] + b) not in cells for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1)))}
    edge = list(depth)
    while edge:
        following = []
        for e, n in edge:
            for c in ((e + 1, n), (e - 1, n), (e, n + 1), (e, n - 1)):
                if c in cells and c not in depth:
                    depth[c] = depth[e, n] + 1
                    following.append(c)
        edge = following
    for (e, n), d in depth.items():
        bottom = 2 + int(1.45 * d + 1.5 * island.noise(e, n, 3.0))
        for h in range(1, bottom + 1):
            island.put(e, height - h, n, GRASS if h == 1 else SOIL if h <= 4 else ROCK)
    return depth


def castle(island):
    box, wall, noise = island.box, island.wall, island.noise

    def tower(e0, n0, top, merlons, ruin=0.0):
        for e in range(e0, e0 + 9):
            for n in range(n0, n0 + 9):
                if e in (e0, e0 + 8) or n in (n0, n0 + 8):
                    crest = top + (2 if merlons and (e - e0 + n - n0) % 4 < 2 else 0)
                    wall(e, n, crest - int(ruin * noise(e * 1.3, n * 1.3, 3.0)))
                else:
                    island.put(e, -1, n, STONE)

    def board(e, h, n, yaw):
        """A boarded opening two blocks wide and three high."""
        along = ((-1, 0), (0, 0)) if yaw in (0, 180) else ((0, -1), (0, 0))
        for a, b in along:
            box(e + a, e + a, h, h + 2, n + b, n + b, None)
        island.prop("Window_Boarded_Large", e, h, n, yaw, materials=["Wood_Brown"] * 3)

    tower(-13, 31, 23, True)
    for h in (6, 11, 16, 21):
        box(-12, -6, h, h, 32, 38, STONE)
    for h in (1, 13, 18):
        board(-6, h, 31, 0)
    for e, h in ((-6, 8), (-11, 12)):
        island.put(e, h, 31, None)
    board(-5, 1, 35, 90)
    board(-5, 9, 35, 90)
    island.put(-5, 13, 34, None)
    box(-13, -13, 9, 11, 35, 36, None)

    tower(10, 31, 18, True, 6)
    for h in (6, 11):
        box(11, 17, h, h, 32, 38, STONE)
    box(15, 18, 13, 22, 36, 39, None)
    board(10, 1, 34, 90)
    box(8, 9, 0, 0, 33, 35, STONE)
    box(9, 9, 0, 0, 32, 36, STONE)
    island.put(12, 12, 31, None)

    tower(-14, 8, 8, True, 1)
    box(-13, -7, 7, 7, 9, 15, STONE)
    board(-6, 1, 12, 90)
    board(-9, 1, 8, 0)
    tower(10, 7, 6, False, 0)
    for e in range(10, 19):
        for n in range(7, 16):
            if e in (10, 18) or n in (7, 15):
                if n > 10 or e > 15:
                    wall(e, n, 8 + int(2.5 * noise(e, n, 2.0)) - (5 if e > 14 and n < 12 else 0))
                if e > 14 and n < 12:
                    box(e, e, 4, 12, n, n, None)
    board(13, 1, 7, 0)
    for e in range(11, 18):
        for n in range(8, 15):
            if noise(e, n, 3.0) > .5:
                island.put(e, 4, n, STONE)

    for step, n in enumerate(range(0, 8)):
        for e in (-11, -10):
            wall(e, n, max(0, step - 1 + (e == -10)))
        for e in (14, 15):
            wall(e, n, max(0, min(5, step - 2 + (e == 14))))
    for step, n in enumerate(range(17, 31)):
        for e in (-10, -9):
            wall(e, n, int(1 + step * .62 + (e == -10)))
        for e in (13, 14):
            wall(e, n, int(1 + step * .62 + (e == 14)))
    for e, top in ((-8, 5), (-7, 3)):
        wall(e, 27, top)
        wall(e, 26, top - 2)
    for e, n in ((-6, 25), (-9, 16), (12, 28), (12, 25), (9, 30)):
        wall(e, n, 1)

    for e in range(-4, 11):
        centre = 2 <= e <= 4
        for n in (40, 41):
            wall(e, n, 4 if centre else 6 + (noise(e * 2, 5, 2.0) > .55) - (e in (1, 5)))
    for e, h0, h1 in ((-3, 3, 5), (-2, 3, 5), (-1, 0, 3), (7, 3, 5), (9, 0, 3)):
        box(e, e, h0, h1, 40, 40, None)
    for e in (0, 1, 5, 6):
        wall(e, 39, 6 + (e in (0, 6)))
    for e, h, n in ((3, 5, 40), (3, 5, 41), (0, 8, 39), (6, 8, 39), (4, 5, 41), (-2, 0, 38), (-1, 0, 39), (-2, 1, 38), (7, 0, 38), (7, 1, 38), (8, 0, 38)):
        island.rubble(e, h, n)
    for e, n in ((-4, 28), (-5, 26), (-12, 3), (-12, 1), (-9, 5), (16, 3), (13, 2), (17, 5), (9, 11), (9, 12), (12, 23), (11, 20), (-4, 12), (18, 30), (-14, 22), (-12, 22)):
        island.rubble(e, 0, n)
        if island.random.random() < .4:
            island.rubble(e, 1, n)
    for e, n in ((-11, 0), (14, 0), (-10, 2), (15, 3)):
        top = max(h for (a, h, b) in island.walls if (a, b) == (e, n))
        island.rubble(e, top + 1, n)


def ground(island):
    for e, n in island.main:
        court = -12 < e < 18 and 9 <= n < 40
        strip = -1 < e < 4 and 5 < n < 24 or -1 <= e < 8 and n > 34
        patch = island.noise(e + 30, n + 70, 3.5)
        if court and not strip and patch > .3 or strip and patch > .8 or not court and patch > .86 and -18 < e < 20:
            island.put(e, -1, n, STONE)
        elif -8 <= e <= -1 and 3 <= n <= 8 and island.noise(e, n + 11, 3.0) > .42:
            island.put(e, -1, n, SOIL)


def plants(island, depth):
    taken = [(3, 2), (0, 0), (5, 4), (1, 5), (3, 8), MAILBOX]
    free = lambda e, n, gap: all(math.hypot(e - a, n - b) >= gap for a, b in taken) and island.at(e, 0, n) is None and island.at(e, -1, n) is not None

    for e, n in ((9, 20), (24, 14), (32, 18), (35, 12), (28, 23), (37, 20), (22, 5), (-4, 50), (9, 47), (-8, 46), (-17, 20), (-17, 28), (22, 33), (-15, 8)):
        taken.append((e, n))
        island.grow(e, 0, n)
    for e, n in ((0, 38), (6, 37), (-3, 37), (-2, 13), (5, 13), (12, 30)):
        island.prop(island.flower, e, 0, n, island.random.randrange(4) * 90)
        taken.append((e, n))
    cells = sorted((e, n) for (e, n), d in depth.items() if d > 1 and not (-5 <= e <= 9 and 0 <= n <= 10))
    island.random.shuffle(cells)
    grown = 0
    for e, n in cells:
        if grown < PLANTS and free(e, n, 1.6) and all(island.at(e + a, 0, n + b) is None for a in (-1, 0, 1) for b in (-1, 0, 1)):
            by_wall = any(island.at(e + a, 0, n + b) is not None for a in range(-2, 3) for b in range(-2, 3))
            if not by_wall and island.random.random() < OPEN_GAP:
                continue
            kind = WALL_PLANT if by_wall and island.tree == "ForestTree" else island.random.choice(island.plants)
            island.prop(kind, e, 0, n, island.random.randrange(360))
            taken.append((e, n))
            grown += 1


def islet(island, east, north, radius, height, trees, ruin):
    cells = {(e, n) for e in range(east - radius - 2, east + radius + 3) for n in range(north - radius - 2, north + radius + 3)
             if math.hypot(e - east, n - north) <= radius + 2 * (island.noise(e, n) - .5)}
    depth = land(island, cells, height)
    blocked = set()
    if ruin:
        e0, n0, half, top = ruin
        for e in range(e0 - half, e0 + half + 1):
            for n in range(n0 - half, n0 + half + 1):
                blocked |= {(e + a, n + b) for a in (-1, 0, 1) for b in (-1, 0, 1)}
                if abs(e - e0) == half or abs(n - n0) == half:
                    for h in range(top - int(top * .6 * island.noise(e * 1.2, n * 1.2, 3.0)) + 1):
                        if not (h % 5 in (2, 3) and (e, n) in ((e0, n0 - half), (e0 + half, n0))):
                            island.put(e, height + h, n, STONE)
                elif top > 5:
                    island.put(e, height - 1, n, PATH)
    inside = sorted(c for c in depth if depth[c] > 2 and c not in blocked)
    island.random.shuffle(inside)
    grown = []
    for e, n in inside:
        if len(grown) < trees and all(math.hypot(e - a, n - b) >= 5 for a, b in grown):
            grown.append((e, n))
            island.grow(e, height, n)
    rim = sorted(c for c in depth if depth[c] == 3)
    for e, n in island.random.sample(rim, min(len(rim), radius // 6)):
        lowest = min(h for h in range(height - 40, height) if island.at(e, h, n) is not None)
        for h in range(lowest - island.random.randint(5, 12), lowest):
            island.put(e, h, n, WOOD)


def ivy(island):
    groups = {}
    count = 0
    for e, h, n in sorted(set(island.walls)):
        if island.at(e, h, n) is None:
            continue
        for (de, dh, dn), kinds in IVY_PARTS.items():
            if island.at(e + de, h + dh, n + dn) is not None:
                continue
            pillar = n == 39 and e in (0, 1, 5, 6) or n >= 31 and e in (-5, 10) and h > 6
            if island.noise(e * 1.3 + n * 1.7 + 200, h * 1.2 + 9, 4.0) > (.2 if pillar and n == 39 else .5 if pillar else .45 if n < 8 else .68) and island.random.random() < .85:
                x, y, z = e + EAST, h + GROUND, n + NORTH
                groups.setdefault((x // 32, y // 32, z // 32), []).append({"x": x, "y": y, "z": z, "part": island.random.choice(kinds), "facing": 0})
                count += 1
                break
    for group in groups.values():
        first = group[0]
        island.entities.append({"name": "SparseTreeIvy", "x": first["x"], "y": first["y"], "z": first["z"], "treeType": island.ivy,
                                "sparseParts": group})
    return count


def build(name):
    island = Archipelago(*VARIANTS[name])
    for spot in ISLETS:
        islet(island, *spot)
    depth = land(island, island.main, 0)
    ground(island)
    castle(island)
    plants(island, depth)
    count = ivy(island)
    for e, n in ((-6, 5), (-3, 10), (22, 16)):
        island.prop(island.creature, e, 0, n, island.random.randrange(360))
    island.prop("Mailbox", MAILBOX[0], 0, MAILBOX[1], 180)
    island.entities.append({"name": "Airship", "x": 2 + EAST, "y": GROUND, "z": 1 + NORTH})
    island.entities.append({"name": "SeaLevel", "x": 0, "y": 0, "z": 0, "seaLevel": 0, "seaFloorLevel": 0})
    print(name, len(island.blocks), "blocks", len(island.entities), "entities", count, "ivy parts")
    return island


def main():
    for name in VARIANTS:
        island = build(name)
        data = {"mapSizeChunks": dict(zip("xyz", CHUNKS)), "gameMode": 1, "genericVoxels": GENERIC,
                "voxels": [{"x": x, "y": y, "z": z, "block": b, "meta": 0} for (x, y, z), b in sorted(island.blocks.items())],
                "entities": island.entities}
        with open(os.path.join(GAME, "Data", name + ".json.gz"), "wb") as f:
            f.write(gzip.compress(json.dumps(data, separators=(",", ":")).encode(), mtime=0))


if __name__ == "__main__":
    main()
