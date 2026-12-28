"""Data/Adventure_FTUE_Adventure.json.gz: the island "Forgotten Ruins" of the second half of the tutorial."""
import gzip
import json
import math
import os
from random import Random

from targets import GAME

OUT = os.path.join(GAME, "Data", "Adventure_FTUE_Adventure.json.gz")
CHUNKS = (4, 4, 5)
WIDTH, HEIGHT, LENGTH = (c * 32 for c in CHUNKS)
SEA = 5
BEACH, ROAD, COURT, HALL, INNER = 7, 13, 16, 19, 21
CELLAR = 13
DIRT, GRASS, STONE, BARK, ROCK, SAND, PATH, CLAY = 0, 1, 9, 13, 56, 85, 18, 29
WOOD, WOOD_GREEN, THATCH, GLYPH, BEDROCK = 5, 59, 11, 7, 37
STEPS_1, STEPS_2, HALL_START = 75, 97, 104
COAST = [(0, 18, 56), (3, 16, 60), (10, 10, 66), (18, 7, 70), (26, 6, 90), (36, 6, 90), (50, 7, 86), (58, 8, 92), (67, 11, 98),
         (76, 15, 92), (84, 24, 84), (92, 31, 82), (106, 33, 84), (112, 30, 90), (120, 28, 95), (134, 30, 97), (143, 31, 99),
         (150, 31, 108), (157, 33, 112), (159, 33, 112)]
TRAIL = [(77, 28), (70, 36), (62, 46), (58, 56), (57, 74), (57, 158)]
TOWERS = [(39, 121, 10, 39, 0), (20, 122, 7, 28, 0), (37, 103, 5, 26, 0), (18, 95, 13, 33, 1), (94, 14, 11, 31, 1), (74, 40, 3, 21, 0)]
ARRIVAL = (77, 28)
GATHERER = (54, 145)
SPIT = (91, 67)
IVY_PARTS = {(1, 0, 0): (19, 25, 31), (-1, 0, 0): (20, 26, 32), (0, 0, 1): (21, 27, 33), (0, 0, -1): (22, 28, 34), (0, 1, 0): (23, 29, 35)}


def between(z, side):
    for (z0, *a), (z1, *b) in zip(COAST, COAST[1:]):
        if z0 <= z <= z1:
            return a[side] + (b[side] - a[side]) * (z - z0) / (z1 - z0)
    return COAST[-1][side + 1]


def from_trail(x, z):
    best = 999.0
    for (ax, az), (bx, bz) in zip(TRAIL, TRAIL[1:]):
        dx, dz = bx - ax, bz - az
        t = max(0, min(1, ((x - ax) * dx + (z - az) * dz) / (dx * dx + dz * dz)))
        best = min(best, math.hypot(x - ax - t * dx, z - az - t * dz))
    return best


class Island:
    def __init__(self):
        self.random = Random("Forgotten Ruins")
        self.blocks = {}
        self.entities = []
        self.levels = {}
        self.walls = []
        self.soft = [[self.random.random() for _ in range(48)] for _ in range(48)]

    def noise(self, x, z, scale=5.0):
        fx, fz = x / scale, z / scale
        ix, iz = int(fx), int(fz)
        a, b = fx - ix, fz - iz
        g = self.soft
        row = lambda r: g[r % 48][ix % 48] * (1 - a) + g[r % 48][(ix + 1) % 48] * a
        return row(iz) * (1 - b) + row(iz + 1) * b

    def put(self, x, y, z, block):
        if 0 <= x < WIDTH and 0 <= y < HEIGHT and 0 <= z < LENGTH:
            if block is None:
                self.blocks.pop((x, y, z), None)
            else:
                self.blocks[x, y, z] = block

    def box(self, x0, x1, y0, y1, z0, z1, block):
        for x in range(x0, x1 + 1):
            for y in range(y0, y1 + 1):
                for z in range(z0, z1 + 1):
                    self.put(x, y, z, block)

    def prop(self, name, x, y, z, yaw=0, **extra):
        self.entities.append({"name": name, "x": x, "y": y, "z": z, "yaw": yaw, **extra})

    def feet(self, x, z):
        return self.levels.get((x, z), 0)

    def wall(self, x0, x1, z0, z1, base, top, ruin=4, block=STONE):
        """A wall with a broken top edge."""
        for x in range(x0, x1 + 1):
            for z in range(z0, z1 + 1):
                crest = top - int(self.noise(x * 2 + 7, z * 2 + 3, 3.0) * (ruin + 1))
                for y in range(base, crest + 1):
                    self.put(x, y, z, block)
                    self.walls.append((x, y, z))

    def pillar(self, x, z, base, top):
        """Three blocks wide with a foot and, when it is whole, a capital."""
        self.box(x - 2, x + 2, base, base, z - 2, z + 2, STONE)
        self.box(x - 1, x + 1, base + 1, top, z - 1, z + 1, STONE)
        if top - base >= 14:
            self.box(x - 2, x + 2, top - 1, top, z - 2, z + 2, STONE)
        self.walls += [(x + a, y, z + b) for a in (-1, 0, 1) for b in (-1, 0, 1) for y in range(base + 1, top)]


def land(island):
    inside = {(x, z) for z in range(LENGTH) for x in range(WIDTH)
              if between(z, 0) + 3 * (island.noise(z, 9) - .5) <= x <= between(z, 1) + 3 * (island.noise(z, 40) - .5)}
    distance = {}
    edge = [(x, z) for x, z in inside if any((x + a, z + b) not in inside for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1)))
            and 0 < x < WIDTH - 1 and 0 < z < LENGTH - 1]
    for c in edge:
        distance[c] = 0
    while edge:
        following = []
        for x, z in edge:
            for c in ((x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1)):
                if c in inside and c not in distance:
                    distance[c] = distance[x, z] + 1
                    following.append(c)
        edge = following
    for x, z in inside:
        d = distance.get((x, z), 20)
        plateau = ROAD if z < STEPS_1 else COURT if z < STEPS_2 else HALL
        if x > 78 and z > 104:
            plateau = 11
        shore = 6 if z < 100 or x > 60 else 3
        level = BEACH if d < shore else min(plateau, BEACH + 2 * (1 + int((d - shore + 2 * island.noise(x, z)) // 3)))
        if abs(x - SPIT[0]) < 9 and abs(z - SPIT[1]) < 9:
            level = min(level, 9)
        trail = from_trail(x, z)
        if trail < 6 and level < plateau and x < 79:
            level = plateau
        island.levels[x, z] = level
        for y in range(level):
            top = level - 1
            island.put(x, y, z, BEDROCK if y == 0 else SAND if level == BEACH else GRASS if y == top else DIRT if y > top - 5 else ROCK)
        if level > BEACH and z < HALL_START:
            width = 4.5 + 3 * island.noise(x + 50, z, 4.0)
            if trail < width:
                slab = island.noise(x + 20, z + 80, 3.0)
                island.put(x, level - 1, z, STONE if slab > .66 else PATH if slab > .2 or trail < 3 else GRASS)


def steps(island, x0, x1, z, low, rise):
    """Rows of step props that go up to +z."""
    for row in range(rise):
        for x in range(x0, x1 + 1):
            for y in range(low, low + row):
                island.put(x, y, z + row, STONE)
            cut(island, x, x, low + row, low + rise + 8, z + row, z + row)
            island.prop("Steps_Stone_A", x, low + row, z + row, 180, materials=["Stone_White"] * 3)
            island.levels[x, z + row] = 0
    for side in (x0 - 3, x1 + 1):
        island.box(side, side + 2, low, low + rise + 1, z - 1, z + rise, STONE)


def cut(island, x0, x1, y0, y1, z0, z1):
    island.box(x0, x1, y0, y1, z0, z1, None)


def towers(island):
    for cx, cz, reach, top, white in TOWERS:
        for x in range(cx - reach - 1, cx + reach + 2):
            for z in range(cz - reach - 1, cz + reach + 2):
                away = math.hypot(x - cx, z - cz)
                if away > reach + .4 or not (0 <= x < WIDTH and 0 <= z < LENGTH):
                    continue
                crest = top + int(3 * island.noise(x + 11, z + 5, 4.0))
                ruin = white and island.noise(x, z, 4.0) > .55
                for y in range(0, crest + (5 if ruin else 0)):
                    rim = away > reach - 2
                    island.put(x, y, z, STONE if rim or ruin else GRASS if y == crest - 1 else ROCK)
                    if rim and y > SEA:
                        island.walls.append((x, y, z))
                island.levels[x, z] = 0


def arrival(island):
    x, z = ARRIVAL
    island.box(x - 6, x + 6, ROAD - 1, ROAD - 1, z - 6, z + 6, GLYPH)
    for a in range(-6, 7):
        for b in range(-6, 7):
            island.levels[x + a, z + b] = 0
    cut(island, x - 6, x + 6, ROAD, ROAD + 24, z - 6, z + 6)
    island.box(x - 3, x + 3, ROAD, ROAD, z - 3, z + 3, GLYPH)
    cut(island, x - 1, x + 1, ROAD, ROAD, z - 1, z + 1)
    island.prop("Light_Stone_Floor_3x1x3", x, ROAD, z, 0, materials=["Stone_Blue", "Stone_Blue", "Jewel_Blue"])
    island.prop("Player", x, ROAD + 1, z, 318)
    island.wall(x + 6, x + 8, z - 4, z + 3, ROAD - 4, ROAD + 9, 5)
    island.wall(x - 3, x + 3, z - 8, z - 7, ROAD - 6, ROAD + 11, 6)
    island.wall(x + 5, x + 7, z + 6, z + 8, ROAD - 2, ROAD + 7, 3)
    island.pillar(x - 7, z - 6, ROAD, ROAD + 10)
    island.pillar(x + 7, z - 8, ROAD - 5, ROAD + 15)


def road(island):
    steps(island, 53, 62, STEPS_1, ROAD, COURT - ROAD)
    steps(island, 53, 62, STEPS_2, COURT, HALL - COURT)
    for x0, x1, z0, z1, base, top in ((44, 50, 51, 53, ROAD, ROAD + 7), (44, 46, 54, 57, ROAD, ROAD + 5), (64, 69, 55, 57, ROAD, ROAD + 4),
                                      (66, 68, 62, 66, ROAD, ROAD + 3), (47, 49, 63, 67, ROAD, ROAD + 6), (66, 74, 74, 76, ROAD, ROAD + 4),
                                      (50, 52, 40, 42, ROAD, ROAD + 6)):
        island.wall(x0, x1, z0, z1, base, top, 3)
    for z, left, right in ((69, 12, 8), (82, 14, 11), (90, 9, 15), (100, 15, 12)):
        base = ROAD if z < STEPS_1 else COURT if z < STEPS_2 else HALL
        island.pillar(49, z, base, base + left)
        island.pillar(66, z, base, base + right)
    for x, z in ((51, 86), (64, 86), (51, 94), (64, 94), (64, 71)):
        base = ROAD if z < STEPS_1 else COURT
        island.box(x - 1, x + 1, base, base + 2, z - 1, z + 1, STONE)


def hall(island):
    for x in range(38, 77):
        for z in range(HALL_START, 158):
            level = INNER if z >= 131 and x < 74 else HALL
            west = 48 if z < 131 else 39
            if x < west or x > 76 - (3 * island.noise(x, z) if z < 150 else 0) or island.feet(x, z) == 0:
                continue
            for y in range(island.feet(x, z), level):
                island.put(x, y, z, ROCK)
            patch = island.noise(x + 90, z + 13, 4.0)
            island.put(x, level - 1, z, GRASS if patch > .74 and level == HALL else STONE)
            island.levels[x, z] = level
    steps(island, 50, 63, 129, HALL, INNER - HALL)
    for x in range(48, 74):
        if not 47 <= x <= 66:
            island.box(x, x, HALL, INNER - 1, 129, 130, STONE)
    island.wall(44, 51, 107, 109, HALL, HALL + 17, 4)
    island.wall(63, 71, 107, 109, HALL, HALL + 17, 5)
    island.box(52, 53, HALL + 11, HALL + 14, 107, 109, STONE)
    for x, z, tall in ((52, 115, 17), (68, 117, 11), (69, 125, 17), (52, 125, 17), (42, 134, 17), (42, 143, 17), (42, 152, 13), (66, 134, 17), (61, 154, 17), (46, 154, 17)):
        base = HALL if z < 131 else INNER
        island.pillar(x, z, base, base + tall)
    island.wall(40, 74, 157, 158, CELLAR, INNER + 13, 5)
    island.wall(38, 39, 131, 156, CELLAR, INNER + 9, 7)
    for x, y, z in ((57, INNER + 3, 155), (49, INNER + 3, 155)):
        island.put(x, y - 1, z + 1, STONE)
        island.prop("Light_Lantern_A", x, y, z + 1, materials=["Metal_Black", "Wax_Orange"])
    for x, z, size in ((47, 112, 2), (71, 112, 3), (72, 120, 2), (55, 135, 1)):
        base = HALL if z < 131 else INNER
        island.wall(x, x + size, z, z + size, base, base + size, 1)
    x, z = GATHERER
    island.prop("NPC_Gatherer", x, INNER, z, 180)
    island.prop("Social_FreeStanding_Banner_Settler", x + 3, INNER, z + 1, 180)
    island.prop("Cart_A", x + 6, INNER, z + 1, 90)
    island.prop("Cart_B", 63, INNER, 135, 200)
    for name, dx, dz in (("Barrel_Large_A", 4, -2), ("Barrel_A", 3, 3), ("Crate_A", -3, 2), ("Crate_A", -4, 1), ("Sack_A", -2, 1), ("Sack_A", 1, 2)):
        island.prop(name, x + dx, INNER, z + dz, 30 * dx)
    island.prop("Bone_Skull_A", 71, HALL, 122, 250)


def barn(island):
    y = INNER
    island.box(64, 73, y - 1, y - 1, 141, 153, THATCH)
    island.box(64, 66, y - 1, y - 1, 145, 148, WOOD)
    island.wall(74, 75, 140, 154, y - 6, y + 8, 2)
    island.wall(66, 73, 154, 154, y, y + 7, 1)
    island.wall(68, 73, 140, 140, y, y + 5, 2)
    for z in (140, 154):
        island.box(64, 64, y, y + 6, z, z, WOOD)
    island.box(64, 64, y + 6, y + 6, 140, 154, WOOD)
    for step, x in enumerate(range(63, 75)):
        island.box(x, x, y + 7 + step // 3, y + 7 + step // 3, 139, 155, WOOD_GREEN)
    for z in (144, 147, 150):
        island.prop("Scarecrow_A", 69, y, z, 270)
    for x in (72, 73):
        for z in range(142, 154):
            for h in range(3 if x == 73 else 2):
                if island.random.random() < .82:
                    island.prop("Hay_Bale_A" if island.random.random() < .75 else "Hay_Bale_B", x, y + h, z, 90)
    for x, z in ((66, 153), (67, 153), (68, 153), (69, 153), (70, 153)):
        island.prop("Hay_Bale_A", x, y, z, 0)
        island.prop("Hay_Bale_A", x, y + 1, z, 0)
    for x, h, z in ((71, 0, 141), (71, 1, 141), (70, 0, 141), (65, 0, 153)):
        island.prop("Barrel_A" if h else "Crate_A", x, y + h, z)
    island.put(65, y, 141, STONE)
    island.prop("Light_Lantern_A", 65, y + 1, 141, materials=["Metal_Black", "Wax_Orange"])


def cellar(island):
    top = INNER - 2
    island.box(43, 67, CELLAR - 1, INNER - 2, 132, 156, STONE)
    cut(island, 45, 65, CELLAR, top, 134, 154)
    for x0, x1, z0, z1 in ((45, 46, 134, 150), (45, 65, 134, 135)):
        island.box(x0, x1, CELLAR, CELLAR, z0, z1, STONE)
    for x, z in ((49, 139), (59, 139), (49, 147), (59, 147)):
        island.box(x, x, CELLAR, top, z, z, STONE)
        island.walls += [(x, y, z) for y in range(CELLAR, top)]
    cut(island, 53, 55, CELLAR - 1, CELLAR - 1, 142, 144)
    island.box(53, 55, CELLAR - 2, CELLAR - 2, 142, 144, STONE)
    island.prop("Light_Stone_Floor_3x1x3", 54, CELLAR - 1, 143, 0, materials=["Stone_White", "Stone_White", "Jewel_Green"])
    rise = INNER - CELLAR
    x0 = 48
    cut(island, x0, x0 + rise - 1, CELLAR, INNER - 1, 151, 154)
    for i in range(rise):
        for z in range(151, 155):
            for y in range(CELLAR, CELLAR + i):
                island.put(x0 + i, y, z, STONE)
            island.prop("Steps_Stone_A", x0 + i, CELLAR + i, z, 270, materials=["Stone_White"] * 3)
            island.levels[x0 + i, z] = 0
    for x in (47, 64):
        island.put(x, CELLAR + 1, 137, STONE)
        island.put(x, CELLAR, 137, STONE)
        island.prop("Light_Lantern_A", x, CELLAR + 2, 137, materials=["Metal_Black", "Wax_Orange"])
    for z0, z1, x0, x1, high in ((139, 144, 66, 72, 4), (137, 143, 72, 79, 5), (135, 141, 79, 92, 6)):
        for x in range(x0, x1 + 1):
            for z in range(z0 - 2, z1 + 3):
                for y in range(CELLAR - 1, CELLAR + high + 2):
                    if (x, y, z) in island.blocks and x > 67:
                        island.put(x, y, z, ROCK)
        cut(island, x0, x1, CELLAR, CELLAR + high - 1, z0, z1)
        for x in range(x0, x1 + 1):
            for z in range(z0, z1 + 1):
                if island.noise(x, z + 30, 3.0) > .55:
                    island.put(x, CELLAR + high - 1, z, ROCK if (x, CELLAR + high, z) in island.blocks else None)
    island.put(69, CELLAR, 144, ROCK)
    island.prop("Light_Lantern_A", 69, CELLAR + 1, 144, materials=["Metal_Black", "Wax_Orange"])
    veins = [(x, y, z) for x in range(70, 86) for y in range(CELLAR, CELLAR + 4) for z in range(133, 147)
             if island.blocks.get((x, y, z)) == ROCK and ((x, y, z - 1) not in island.blocks or (x, y, z + 1) not in island.blocks)]
    seams = [v for v in veins if island.noise(v[0] * 2 + v[1] * 3, v[1] * 4 + v[2], 3.0) > .5]
    for x, y, z in sorted(seams or veins)[:26]:
        island.prop("SparseTreeMetalOre", x, y, z, materials=["Metal_Grey"])
    print(len(veins), "rock faces", len(seams), "seams")


def nature(island):
    random = island.random
    taken = []

    def free(x, z, gap):
        return all(math.hypot(x - a, z - b) >= gap for a, b in taken)

    def tree(x, z):
        taken.append((x, z))
        island.prop("Tree", x, island.feet(x, z), z, treeType="ForestTree", seed=random.randrange(1, 1000))

    spots = [(x, z) for x, z in island.levels if island.feet(x, z) > BEACH and 3 < x < 124 and 3 < z < 156 and from_trail(x, z) > 9]
    random.shuffle(spots)
    for x, z in spots:
        forest = x < 50 and z < 96
        if z > 104 and 36 < x < 78 or (x, island.feet(x, z), z) in island.blocks:
            continue
        if len(taken) < 78 and free(x, z, 4.5 if forest else 9):
            tree(x, z)
    trees = list(taken)
    for x, z in spots:
        if any((x + a, island.feet(x, z), z + b) in island.blocks for a in (0, 1) for b in (0, 1)) or not free(x, z, 2.2) or z > 104 and 36 < x < 78:
            continue
        taken.append((x, z))
        kind = random.choice(["Shrub_A", "Shrub_Fern_A", "Grass_Clump_Green_A", "Grass_Clump_Green_A", "Grass_Clump_Wild_A", "Grass_Clump_Wild_B"])
        island.prop(kind, x, island.feet(x, z), z, random.randrange(360))
        if len(taken) - len(trees) >= 170:
            break
    for x, z in ((55, 118), (64, 113), (70, 128), (49, 137), (62, 121)):
        island.prop(random.choice(["Shrub_Fern_A", "Grass_Clump_Wild_A"]), x, island.feet(x, z), z)
    for x, z in ((66, 61), (51, 57), (62, 79), (51, 90), (64, 101), (52, 104)):
        if island.feet(x, z):
            island.prop("Light_Lantern_A", x, island.feet(x, z), z, materials=["Metal_Black", "Wax_Orange"])
    rocks = [(82, 121), (85, 126), (88, 122), (91, 128), (84, 132), (94, 125), (87, 134), (93, 133), (80, 129), (97, 149)]
    for x, z in rocks:
        base = island.feet(x, z)
        for a in range(2):
            for b in range(2):
                island.box(x + a, x + a, base, base + random.randrange(2), z + b, z + b, STONE)
    for name, spots in (("Forest_Chicken", ((71, 35), (69, 32), (61, 60), (56, 70), (57, 91), (60, 112), (57, 121))),
                        ("Forest_Rabbit", ((66, 42), (54, 64), (59, 126), (50, 139))),
                        ("Forest_Sheep", ((44, 78), (42, 88), (46, 97), (59, 139)))):
        for x, z in spots:
            island.prop(name, x, island.feet(x, z) or INNER, z, random.randrange(360))


def ivy(island):
    parts = {}
    covered = set(island.walls)
    for x, y, z in sorted(covered):
        if (x, y, z) not in island.blocks:
            continue
        for (dx, dy, dz), kinds in IVY_PARTS.items():
            if (x + dx, y + dy, z + dz) in island.blocks:
                continue
            thick = island.noise(x * 1.3 + z * 1.7 + 200, y * 1.5 + 9, 4.0)
            if thick > .62 and island.random.random() < .8:
                parts[x, y, z] = island.random.choice(kinds)
                break
    for (x, z), level in island.levels.items():
        if HALL_START <= z < 157 and 39 <= x <= 76 and level in (HALL, INNER) and island.blocks.get((x, level - 1, z)) == STONE \
                and (x, level, z) not in island.blocks and island.noise(x + 60, z + 160, 5.0) > .63 and from_trail(x, z) > 2:
            parts[x, level - 1, z] = island.random.choice(IVY_PARTS[0, 1, 0])
    groups = {}
    for (x, y, z), part in parts.items():
        groups.setdefault((x // 32, y // 32, z // 32), []).append({"x": x, "y": y, "z": z, "part": part, "facing": 0})
    for group in groups.values():
        first = group[0]
        island.entities.append({"name": "SparseTreeIvy", "x": first["x"], "y": first["y"], "z": first["z"], "treeType": "Ivy",
                                "materials": ["Plant_Green"], "sparseParts": group})
    print(len(parts), "ivy parts in", len(groups))


def build():
    island = Island()
    land(island)
    hall(island)
    towers(island)
    road(island)
    arrival(island)
    cellar(island)
    barn(island)
    nature(island)
    ivy(island)
    island.entities.append({"name": "Landmark_FeatureGroup", "x": 54, "y": 4, "z": 129, "landmark": "FeatureGroup_Overground_Glade_Ruins", "bounds": [28, 60, 30]})
    island.entities.append({"name": "SeaLevel", "x": 0, "y": 0, "z": 0, "seaLevel": SEA, "seaFloorLevel": 0})
    return island


def main():
    island = build()
    data = {"mapSizeChunks": dict(zip("xyz", CHUNKS)), "biomeName": "Forest", "palette": "BiomePalette_Forest_HomeIsland",
            "timeOfDayPreset": "MidMorning_Fixed",
            "voxels": [{"x": x, "y": y, "z": z, "block": b, "meta": 0} for (x, y, z), b in sorted(island.blocks.items())],
            "entities": island.entities}
    with open(OUT, "wb") as raw, gzip.GzipFile(fileobj=raw, mode="wb", mtime=0, filename="") as f:
        f.write(json.dumps(data, separators=(",", ":")).encode("utf-8"))
    print(len(island.blocks), "blocks", len(island.entities), "entities", os.path.getsize(OUT) // 1024, "KB")


if __name__ == "__main__":
    main()
