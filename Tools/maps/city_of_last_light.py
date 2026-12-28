import json
import os
import re

from adventure_buildings import CELLS as DEVICE_CELLS, anchor, turned
from targets import GAME

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.environ.get("CITY_OUT") or os.path.join(GAME, "Data", "SocialHub.json")
CHUNKS = (10, 5, 10)
SIZE = 320
CELLS = 256
PLAN_X, PLAN_Z = 29, 287
GROUND = 48
DIRT, GRASS, STONE_BLUE, WOOD, STONE_WHITE, BARK, LEAVES_GREEN, WOOD_WHITE = 0, 1, 2, 5, 9, 13, 14, 15
ROCK_BLUE, DIRT_PATH, STONE_PURPLE, STONE_CYAN, STONE_RED, STONE_GREY, CLAY = 16, 18, 20, 21, 23, 26, 29
WOOD_BLACK, STONE_BLACK, METAL_YELLOW, METAL_BLUE, WOOD_BLUE, WOOD_GREEN, WOOD_RED = 32, 45, 38, 47, 57, 59, 65
WATER, GLYPH = 50, 7
LEAVES_LIME, GLASS_YELLOW, GLASS_ORANGE, GLASS_BLACK = 118, 149, 144, 150
SURFACE = {
    "a": GRASS, "b": GRASS, "j": GRASS, "c": STONE_BLUE, "d": STONE_WHITE, "e": STONE_BLUE,
    "f": DIRT_PATH, "g": STONE_WHITE, "h": STONE_CYAN, "i": DIRT_PATH, "k": STONE_WHITE, "l": STONE_RED, "?": STONE_BLUE,
}


def load_plan():
    text = open(os.path.join(HERE, "city", "plan.txt")).read()
    text = text[text.index("]]") + 2:].splitlines()[0].split("\\n")[0].strip()
    rows = []
    for encoded in text.split(";"):
        rows.append("".join(c * int(n or 1) for c, n in re.findall(r"(\D)(\d*)", encoded)))
    return rows


class City:
    def __init__(self):
        self.blocks = {}
        self.entities = []
        self.offset = (0, 0)

    def has(self, x, y, z):
        return (x + self.offset[0], y, z + self.offset[1]) in self.blocks

    def moved(self, dx, dz, *parts):
        self.offset = (dx, dz)
        for part in parts:
            part(self)
        self.offset = (0, 0)

    def put(self, x, y, z, block):
        x, z = x + self.offset[0], z + self.offset[1]
        if 0 <= x < SIZE and 0 <= y < CHUNKS[1] * 32 and 0 <= z < SIZE:
            if block is None:
                self.blocks.pop((x, y, z), None)
            else:
                self.blocks[x, y, z] = block

    def prop(self, name, x, y, z, yaw=0, **extra):
        self.entities.append({"name": name, "x": x + self.offset[0], "y": y, "z": z + self.offset[1], "yaw": yaw, **extra})

    def box(self, x0, x1, y0, y1, z0, z1, block):
        for x in range(x0, x1 + 1):
            for y in range(y0, y1 + 1):
                for z in range(z0, z1 + 1):
                    self.put(x, y, z, block)

    def shell(self, x0, x1, y0, y1, z0, z1, block):
        self.box(x0, x1, y0, y1, z0, z0, block)
        self.box(x0, x1, y0, y1, z1, z1, block)
        self.box(x0, x0, y0, y1, z0, z1, block)
        self.box(x1, x1, y0, y1, z0, z1, block)

    def gable(self, x0, x1, eave, z0, z1, roof, fill, posts, post=WOOD_BLACK, inset=1):
        """Roof with the ridge along x. The gable walls stand `inset` blocks inside the edge."""
        half = (z1 - z0 + 1) // 2
        for step in range(half + (z1 - z0 + 1) % 2):
            a, b, y = z0 + step, z1 - step, eave + step
            self.box(x0, x1, y, y, a, a, roof)
            self.box(x0, x1, y, y, b, b, roof)
            if a + 1 <= b - 1:
                for x in (x0 + inset, x1 - inset):
                    for z in range(a + 1, b):
                        self.put(x, y, z, post if (z - z0) in posts or step == 0 else fill)

    def windows(self, axis, at, y0, y1, positions, width, glass=GLASS_YELLOW):
        for p in positions:
            for q in range(p, p + width):
                for y in range(y0, y1 + 1):
                    self.put(*((at, y, q) if axis == "x" else (q, y, at)), glass)


def region(cx, cz):
    if cx < 82 and cz > 145:
        return "peak"
    if cx < 66 and cz < 79:
        return "forest"
    if cx < 93 and cz < 60:
        return "steps"
    if cz > 172:
        return "keep"
    if cx > 157 and cz > 136:
        return "gladiator"
    if cz < 97:
        return "explorer" if not (cz < 66 and (cx < 121 or cx > 136)) else "lobes"
    if cx < 98:
        return "settler"
    return "plaza"


def height(kind, x, z):
    """`x` and `z` are the coordinates of the first plan: 1.25 blocks per cell."""
    if kind == "peak":
        if (x - 48) ** 2 + (z - 86) ** 2 < 100:
            return 101
        return 89 + (x // 9 * 5 + z // 7 * 3) % 3 if z > 70 and x < 88 else 62 + min(20, max(0, z - 50))
    if kind == "forest":
        crest = 8 - abs(z - 274) + (x // 5 * 3) % 5
        if crest > 0 and x < 66:
            return min(89, 74 + crest * 3)
        return 72 if z < 268 else max(56, 72 - (z - 268) // 3)
    if kind == "settler":
        return GROUND + 10
    if kind == "plaza":
        return GROUND + (max(0, min(10, (146 - x) // 2)) if 150 <= z <= 176 and x < 147 else 0)
    if kind == "keep":
        return 60 + max(0, min(10, (x - 150) // 2))
    return {"steps": 60, "gladiator": 58, "explorer": 55, "lobes": 52}[kind]


def terrain(city, plan):
    land = {}
    for z in range(SIZE):
        for x in range(SIZE):
            cx, cz = x - PLAN_X, PLAN_Z - z
            if not (0 <= cx < CELLS and 0 <= cz < CELLS):
                continue
            letter = plan[cz][cx]
            if letter == "_" and not (66 <= cx <= 157 and 60 <= cz <= 156 and enclosed(plan, cx, cz)):
                continue
            land[x, z] = (height(region(cx, cz), cx * 5 // 4, 319 - cz * 5 // 4), SURFACE.get(letter, STONE_BLUE))
    edge = {}
    front = [p for p in land if any((p[0] + dx, p[1] + dz) not in land for dx, dz in SIDES)]
    distance = 1
    while front:
        for p in front:
            edge[p] = distance
        front = list({(x + dx, z + dz) for x, z in front for dx, dz in SIDES
                      if (x + dx, z + dz) in land and (x + dx, z + dz) not in edge})
        distance += 1
    bottom = {}
    for (x, z), (top, _) in land.items():
        ragged = ((x // 3 * 7919) ^ (z // 3 * 104729)) % 5
        bottom[x, z] = max(2, top - 5 - ragged - int(edge[x, z] * 1.2) if edge[x, z] < 26 else top - 36 - ragged)
    for (x, z), (top, surface) in land.items():
        low = min([top - 2] + [land[q][0] + 1 for q in neighbours(x, z) if q in land] + [bottom[q] - 1 for q in neighbours(x, z) if q in land and False])
        side = any(q not in land for q in neighbours(x, z))
        high = max([bottom[x, z] + 1] + [bottom[q] for q in neighbours(x, z) if q in land])
        city.put(x, top, z, surface)
        for y in range(bottom[x, z], top):
            if side or y >= low - 1 or y <= high:
                city.put(x, y, z, DIRT if y > top - 3 and surface == GRASS else STONE_BLUE if surface != GRASS and y > top - 8 else ROCK_BLUE)
    return land


SIDES = ((1, 0), (-1, 0), (0, 1), (0, -1))


def neighbours(x, z):
    return [(x + dx, z + dz) for dx, dz in SIDES]


def enclosed(plan, cx, cz):
    """Dark roofs came out of the minimap as void; a void cell with land on both sides is land."""
    row = plan[cz]
    column = [plan[z][cx] for z in range(CELLS)]
    return any(c != "_" for c in row[66:cx]) and any(c != "_" for c in row[cx + 1:160]) \
        and any(c != "_" for c in column[40:cz]) and any(c != "_" for c in column[cz + 1:158])


def settler_hall(city):
    y = 54
    city.box(100, 145, y, 66, 147, 179, None)
    city.box(100, 145, y - 1, y - 1, 147, 179, STONE_BLUE)
    city.shell(101, 143, y, 67, 148, 178, STONE_WHITE)
    city.shell(101, 145, 68, 81, 148, 178, WOOD_RED)
    city.box(99, 148, 67, 67, 146, 180, WOOD_WHITE)
    city.box(102, 144, 67, 67, 149, 177, WOOD)
    city.windows("x", 145, 78, 79, [149, 152, 155, 158, 166, 169, 172, 175], 2)
    city.windows("x", 145, 71, 72, [149, 175], 2)
    city.windows("x", 145, 74, 75, [149, 175], 2)
    city.windows("x", 145, 72, 73, [159, 162, 165], 2, GLASS_BLACK)
    for step in range(14):
        a = step if step < 5 else 5 + (step - 5) // 3
        city.shell(100 + step, 146 - step, 81 + step, 81 + step, 146 + a, 180 - a, CLAY)
        if a > 0:
            city.shell(101 + step, 145 - step, 81 + step, 81 + step, 147 + a, 179 - a, CLAY)
    for step in range(12):
        city.box(134, 146 - max(0, step - 8), 81 + step, 81 + step, 151 + step, 175 - step, WOOD_GREEN if step % 11 else CLAY)
        city.box(134, 147, 82 + step, 82 + step, 150 + step, 151 + step, CLAY)
        city.box(134, 147, 82 + step, 82 + step, 175 - step, 176 - step, CLAY)
    city.shell(147, 147, 82, 88, 159, 167, STONE_WHITE)
    city.box(148, 148, 83, 87, 160, 166, WOOD_BLACK)
    city.box(148, 148, 82, 82, 159, 167, STONE_WHITE)
    city.box(148, 148, 88, 88, 159, 167, STONE_WHITE)
    city.box(148, 148, 82, 88, 159, 159, STONE_WHITE)
    city.box(148, 148, 82, 88, 167, 167, STONE_WHITE)
    city.box(148, 148, 83, 87, 162, 164, STONE_WHITE)
    city.shell(104, 131, 94, 101, 153, 173, WOOD_BLACK)
    city.box(131, 131, 95, 99, 155, 171, None)
    for z in (154, 163, 172):
        city.box(131, 131, 95, 99, z, z, WOOD_WHITE)
    city.box(131, 131, 100, 101, 154, 172, WOOD_WHITE)
    for step in range(6):
        city.shell(101 + step, 134 - step, 102 + step, 102 + step, 150 + step, 176 - step, CLAY)
        city.shell(102 + step, 133 - step, 102 + step, 102 + step, 151 + step, 175 - step, CLAY)
    city.shell(112, 124, 108, 108, 156, 170, WOOD_BLACK)


def settler_inside(city):
    """Settler Plaza. The beam stands at (113, 164), the hall floor is y 52, the landing at the doors y 53, the balcony y 57."""
    floor, cx, cz = 52, 113, 164
    x0, x1, z0, z1 = 77, 142, 140, 187
    city.box(x0 - 1, x1, floor - 3, 66, z0 - 1, z1 + 1, None)
    city.box(103, 141, 67, 80, 150, 176, None)
    city.box(x0 - 1, x1, floor - 4, floor, z0 - 1, z1 + 1, STONE_BLUE)
    city.shell(x0 - 1, x1 + 1, floor + 1, 66, z0 - 1, z1 + 1, WOOD)
    city.box(143, 143, floor + 1, 66, 148, 178, STONE_WHITE)
    for middle in (158, 169):
        city.box(143, 143, 54, 57, middle - 2, middle + 2, None)
    city.box(x0 - 1, 102, 67, 67, z0 - 1, z1 + 1, WOOD_BLACK)
    city.box(103, 142, 67, 67, z0 - 1, 149, WOOD_BLACK)
    city.box(103, 142, 67, 67, 177, z1 + 1, WOOD_BLACK)
    for step in range(3):
        city.shell(x0 - 2 + step, 103, 68 + step, 68 + step, z0 - 2 + step, z1 + 2 - step, CLAY)
        for a, b in ((z0 - 2 + step, 147), (179, z1 + 2 - step)):
            city.box(103, 143, 68 + step, 68 + step, a, b, CLAY)
    hall_shaft(city)
    landing(city, floor)
    pond(city, floor, cx, cz)
    platform(city, floor)
    for z in (148, 179):
        for x in (100, 126):
            city.box(x, x + 1, floor + 1, 66, z, z + 1, WOOD_BLACK)
    for side in (-1, 1):
        terrace(city, floor, cx, cz, side)
        for front in (False, True):
            garden(city, floor, cz, side, front)
    balcony(city, floor, x0, z0, z1)


def hall_shaft(city):
    for z, inner in ((149, 150), (177, 176)):
        city.box(103, 142, 62, 80, z, z, WOOD_BLACK)
        for x in range(106, 140, 5):
            for y in (69, 75):
                city.prop("Paperscreen_2x3x1", x, y, inner, 0 if z == 149 else 180, materials=["Wood_Black", "Fabric_White"])
    city.box(102, 102, 66, 80, 149, 177, WOOD_BLACK)
    for z in range(153, 176, 5):
        for y in (69, 75):
            city.prop("Paperscreen_2x3x1", 103, y, z, 90, materials=["Wood_Black", "Fabric_White"])
    for x in (104, 122):
        for z in (154, 173):
            city.box(x, x, 80, 80, 150, 176, WOOD)
            for y in range(73, 80):
                city.prop("Link_Chain", x, y, z)
            city.prop("Light_Hanging_Jungle_Lizard_3x3x3", x, 72, z)


def landing(city, floor):
    """Brown floor inside the doors with half steps down to the hall."""
    city.box(134, 142, floor + 1, floor + 1, 154, 173, DIRT_PATH)
    for z in range(154, 174):
        city.prop("Steps_Stone_A", 133, floor + 1, z, 270)
    for z in (153, 174):
        city.box(131, 142, floor + 1, 66, z, z, STONE_CYAN)
        city.box(130, 131, floor + 1, 66, z - 1, z + 1, WOOD_BLACK)
    city.prop("Billboard_6x4x1", 137, 59, 154, 0)
    city.prop("Billboard_6x4x1", 137, 59, 173, 180)
    city.prop("Social_Wall_Banner_Settler", 132, 62, 154, 0)
    city.prop("Social_Wall_Banner_Settler", 132, 62, 173, 180)
    city.prop("Billboard_3x2x1", 142, 58, 164, 270)
    for z in (155, 161, 166, 172):
        city.put(142, floor + 2, z, STONE_CYAN)
        city.prop("Light_Table_Jungle_Lizard", 142, floor + 3, z)
    city.prop("Mailbox", 129, floor + 1, 172, 270)
    for x, z in ((126, 161), (126, 166), (130, 161), (130, 166)):
        city.box(x, x, floor - 1, floor, z, z, None)
        city.prop("Light_Stone_Floor_1x1x1", x, floor - 1, z)


def pond(city, floor, cx, cz):
    """Twenty blocks wide with cut corners. A stone rim, purple walls, water one block below the floor."""
    def inside(x, z, reach):
        dx, dz = max(x - cx + 1, cx - x), max(z - cz + 1, cz - z)
        return max(dx, dz) <= reach and min(dx, dz) <= reach - 2 or max(dx, dz) <= reach - 2
    for x in range(cx - 10, cx + 10):
        for z in range(cz - 10, cz + 10):
            if not inside(x, z, 10):
                continue
            wet = inside(x, z, 9)
            city.put(x, floor, z, None if wet else STONE_WHITE)
            city.put(x, floor - 1, z, WATER if wet else STONE_PURPLE)
            city.put(x, floor - 2, z, STONE_PURPLE)
    glyph_ring(city, cx, cz, 5, floor - 2, floor + 1)
    for reach, low, high in ((4, 73, 74), (5, 75, 78), (6, 77, 80), (4, 79, 81)):
        glyph_ring(city, cx, cz, reach, low, high)
    city.prop("Hub_Beam", cx, floor - 8, cz)
    for x, z in ((105, 157), (107, 171), (119, 156), (120, 172), (104, 168), (116, 171)):
        city.prop("River_Lily_Flower_A", x, floor, z, materials=["Plant_Green", "Plant_Purple"])
    for x, z in ((106, 159), (105, 162), (107, 156), (105, 170), (109, 172), (118, 158), (121, 158), (118, 171), (121, 169), (110, 156), (115, 156)):
        city.prop("River_Lily_Pad_A", x, floor, z)


def glyph_ring(city, cx, cz, reach, low, high):
    """Stepped octagon of glyph blocks around the beam, open for three blocks around the middle."""
    for x in range(cx - reach, cx + reach):
        for z in range(cz - reach, cz + reach):
            near, far = sorted((max(x - cx + 1, cx - x), max(z - cz + 1, cz - z)))
            if near + far <= reach + 2 and far >= 3 and near + far > 4:
                city.box(x, x, low, high, z, z, GLYPH)


def platform(city, floor):
    """Wooden stage of Mermesh, six wide, two half-step pairs up from x 125."""
    city.box(118, 122, floor - 2, floor + 2, 161, 166, WOOD)
    city.box(123, 124, floor - 1, floor, 161, 166, STONE_BLUE)
    city.box(123, 123, floor + 1, floor + 1, 161, 166, WOOD)
    for z in range(161, 167):
        city.prop("Steps_Wood_A", 124, floor + 1, z, 90)
        city.prop("Steps_Wood_A", 123, floor + 2, z, 90)
    for z in (161, 166):
        city.prop("Light_Table_Jungle_Lizard", 121, floor + 3, z)
    for z in (159, 168):
        city.prop("Social_FreeStanding_Banner_Settler", 122, floor + 1, z, 90 if z == 159 else 270, materials=["Metal_Yellow"])
    city.prop("HUB_NPC_Crafter", 119, floor + 3, 164, 90)


def terrace(city, floor, cx, cz, side):
    """Shops one block above the hall on both sides: suppliers at +z with green lamps, red front at -z."""
    def at(s):
        return cz + s if side > 0 else cz - 1 - s
    north = side > 0
    for s in range(13, 24):
        city.box(101, 124, floor + 1, floor + 1, at(s), at(s), STONE_BLUE if north else DIRT_PATH)
    yaw = 180 if north else 0
    for x in range(101, 125):
        if x in (101, 108, 117, 124):
            city.put(x, floor + 1, at(12), STONE_BLUE)
            city.prop("Light_Table_Jungle_Lizard", x, floor + 2, at(12))
        else:
            city.prop("Steps_Stone_A", x, floor + 1, at(12), yaw)
    lamp = ["Wood_Green", "Plant_Green", "Plant_Green"] if north else ["Wood_Red", "Fabric_Red", "Fabric_Red"]
    for x in range(102, 113 if north else 125, 3):
        city.prop("Light_Hanging_Jungle_Lizard_1x2x1", x, floor + 8, at(14), materials=lamp)
    a, b = sorted((at(13), at(22)))
    city.box(101, 124, floor + 9, floor + 9, a, b, WOOD_BLACK if north else WOOD_RED)
    if north:
        city.box(113, 124, floor + 2, floor + 2, at(18), at(23), WOOD)
        for x in range(113, 125):
            city.prop("Steps_Wood_A", x, floor + 2, at(17), yaw)
        for x in range(115, 125, 2):
            city.prop("Paperscreen_2x3x1", x, floor + 3, at(22), yaw, materials=["Wood_Black", "Fabric_White"])
        city.prop("Crafting_Device", 118, floor + 3, at(20), yaw)
        city.box(112, 112, floor + 2, floor + 8, at(23), at(23), WOOD_BLACK)
        shop(city, 103, 111, floor + 2, at, yaw, "HUB_NPC_CrafterShop", 107)
    else:
        for x in range(101, 125):
            city.prop("Hanging_Bunting_Tudor_Flag", x, floor + 8, at(13), yaw, materials=["Fabric_Red", "Fabric_Red", "Wood_Red"])
        for step in range(3):
            city.box(101, 124, floor + 10 + step, floor + 10 + step, at(12 + step), at(12 + step), STONE_RED)
        for x in (101, 112, 124):
            city.box(x, x, floor + 2, floor + 8, at(13), at(13), WOOD_RED)
        city.box(101, 124, floor + 2, floor + 8, at(23), at(23), WOOD_RED)
        shop(city, 102, 110, floor + 2, at, yaw, "HUB_NPC_FabricShop", 106)
        shop(city, 114, 122, floor + 2, at, yaw, "HUB_NPC_FurnitureRecipeShop", 118)


def shop(city, x0, x1, feet, at, yaw, npc, npc_x):
    for x in range(x0, x1 + 1):
        if abs(x - npc_x) > 1:
            city.prop("Table_1x1_A", x, feet, at(17))
    for x in range(x0 + 2, x1 + 1, 3):
        city.prop("Shelf_A", x, feet + 2, at(22), yaw)
    for x in range(x0 + 1, x1 + 1, 2):
        city.prop("Books_Shelf_A", x, feet + 3, at(22), yaw, materials=[("Fabric_Red", "Fabric_Green")[x // 2 % 2], "Wood_Brown"])
        city.prop("BookShelf_Tudor" if x % 4 < 2 else "Scroll_Holder_A", x, feet, at(21), yaw)
    for x in (x0, x1):
        city.box(x, x, feet, feet + 3, at(15), at(15), WOOD_BLACK)
        city.prop("Social_Sign_A", x, feet + 3, at(14), yaw)
    city.prop("Parcel_A", x0 + 1, feet, at(16))
    city.prop("Light_Table_Jungle_Lizard", x1, feet + 1, at(17))
    city.prop(npc, npc_x, feet, at(19), yaw)


def garden(city, floor, cz, side, front):
    """Raised grass corners with bamboo, flowers and a rail."""
    x0, x1 = (126, 130) if front else (96, 99)
    a, b = sorted((cz + 12, cz + 23)) if side > 0 else sorted((cz - 13, cz - 24))
    if not front and side < 0:
        return
    city.box(x0, x1, floor + 1, floor + 1, a, b, STONE_BLUE)
    city.box(x0 + 1, x1 - 1, floor + 1, floor + 1, a + 1, b - 1, GRASS)
    edge = a if side > 0 else b
    for x in range(x0, x1 + 1):
        city.prop("Fence_Wood_A", x, floor + 2, edge)
    for i, z in enumerate(range(a + 2, b, 3)):
        city.prop("Shrub_Large_Flower_A" if i % 2 else "River_Lily_Flower_A", x0 + 1 + i % 2, floor + 2, z,
                  materials=["Plant_Green", "Plant_Red", "Plant_Red"] if i % 2 else ["Plant_Green", "Plant_Purple"])
    for i, z in enumerate((a + 3, a + 6)):
        city.prop("Tree", x1 - 1 - i, floor + 2, z, treeType="BambooTree", seed=5 + i + a)
    city.prop("Social_Wall_Banner_Settler", (x0 + x1) // 2, 61, 188 - 1 if side > 0 else 140, 180 if side > 0 else 0)


def balcony(city, floor, x0, z0, z1):
    """Upper shops at the back, five blocks above the hall. Wide stairs in the middle, Vari and the beast trader at -z, Kamcha at +z."""
    top, near, far = floor + 5, 150, 177
    city.box(x0, 95, floor + 1, top, z0, z1, STONE_CYAN)
    city.box(x0, 95, top + 1, 66, z0, near, WOOD)
    city.box(x0, 95, top + 1, 66, far, z1, WOOD)
    city.box(96, 101, floor + 1, floor + 1, near, far, WOOD)
    for z in range(near, far + 1):
        city.prop("Steps_Stone_A", 102, floor + 1, z, 90)
    for z in (near + 1, far - 1):
        city.put(102, floor + 1, z, STONE_BLUE)
        city.prop("Light_Table_Jungle_Lizard", 102, floor + 2, z)
    for step in range(4):
        x = 99 - step
        for z in range(161, 170):
            city.box(x, x, floor + 1, floor + 1 + step, z, z, STONE_BLUE)
            city.prop("Steps_Stone_A", x, floor + 2 + step, z, 90)
    for side, z in ((-1, 160), (1, 170)):
        city.box(95, 98, floor + 1, top + 1, z, z, STONE_WHITE)
        city.prop("Light_Table_Jungle_Lizard", 96, top + 2, z)
        kiosk = z + side * 3
        city.box(97, 98, floor + 2, floor + 2, kiosk - 1, kiosk + 1, WOOD)
        city.box(97, 97, floor + 3, floor + 5, kiosk - 1, kiosk + 1, WOOD)
        city.box(96, 98, floor + 6, floor + 6, kiosk - 2, kiosk + 2, WOOD_BLACK)
        city.prop("Light_Stone_Wall_3x3x1", 98, floor + 4, kiosk, 90)
    for z in range(near + 1, far):
        if 160 <= z <= 170:
            continue
        if z in (155, 175):
            city.box(95, 95, top + 1, top + 1, z, z, STONE_WHITE)
            city.prop("Light_Table_Jungle_Lizard", 95, top + 2, z)
        else:
            city.prop("Fence_Jungle_Lizard_Stone", 95, top + 1, z)
    for z in (near + 1, 159, 171, far - 1):
        city.box(95, 95, top + 5, 66, z, z, WOOD_BLACK)
        city.box(x0, 95, 65, 65, z, z, WOOD_BLACK)
    city.box(x0, 79, top + 1, top + 1, 159, 170, STONE_BLUE)
    for z in range(159, 171):
        city.prop("Steps_Stone_A", 80, top + 1, z, 90)
        city.prop("Hanging_Bunting_Tudor_Flag", 84, top + 7, z, 90, materials=["Fabric_Red", "Fabric_Red", "Wood_Red"])
    city.prop("BuildOffGate_Open", 78, top + 2, 164, 90)
    for z in range(161, 167):
        for y in range(top + 2, top + 8):
            city.put(76, y, z, METAL_YELLOW if (z + y) % 2 else WOOD_BLUE)
    for z in (159, 170):
        city.prop("Social_Wall_Banner_Settler", 77, top + 7, z, 90)
    for z in (161, 168):
        city.put(86, top + 1, z, STONE_BLACK)
        city.prop("Light_Lantern_Jungle_Lizard_B", 86, top + 2, z, materials=["Wood_Brown", "Metal_Yellow", "Wood_White"])
    upper_shop(city, top, 86, 94, near + 1, 1, "HUB_NPC_BlueprintShop", "Scroll_Holder_A")
    upper_shop(city, top, 79, 84, near + 1, 1, "HUB_NPC_Beastmaster", None)
    upper_shop(city, top, 82, 92, far - 1, -1, "HUB_NPC_InteractivePropSeller", None)


def upper_shop(city, top, x0, x1, wall, inward, npc, goods):
    """Shop against the wall `wall` of the balcony, open towards the middle of the hall."""
    def at(n):
        return wall + inward * n
    face, middle = 0 if inward > 0 else 180, (x0 + x1) // 2
    a, b = sorted((at(0), at(5)))
    city.box(x0, x1, top, top, a, b, WOOD)
    for x in (x0, x1):
        city.box(x, x, top + 1, top + 6, at(6), at(6), WOOD_RED)
        city.prop("Social_Sign_A", x, top + 5, at(7), face)
    city.box(x0, x1, top + 7, top + 7, a, b, WOOD_WHITE)
    for x in range(x0, x1 + 1):
        city.prop("Hanging_Awning_Tudor_1x2x2", x, top + 7, at(7), face, materials=["Fabric_White", "Wood_Brown"])
    if npc.endswith("Beastmaster"):
        for x, up in ((x0, 1), (x0, 2), (x0 + 1, 1)):
            city.prop("Hay_Bale_A", x, top + up, at(1), face)
        city.prop("Hay_Bale_B", x1, top + 1, at(4), face)
        city.prop("CustomSpawner_Cage_Wolf", x1 - 1, top + 1, at(1), face)
        city.prop("Barrel_A", x0, top + 1, at(3))
        city.prop("Light_Table_Jungle_Lizard", x1, top + 1, at(6))
        city.prop(npc, middle, top + 1, at(4), face)
        return
    for x in range(x0 + 1, x1):
        city.prop("Table_1x1_A", x, top + 1, at(5))
        if goods and (x - x0) % 2 == 0:
            for up in (1, 3):
                city.prop(goods, x, top + up, at(1), face)
    if not goods:
        a, b = sorted((at(0), at(0)))
        city.box(x0, x1, top + 1, top + 6, a, b, STONE_CYAN)
        city.prop("Billboard_6x4x1", middle, top + 5, at(1), face)
    city.prop("Light_Table_Jungle_Lizard", x1 - 1, top + 2, at(5))
    for x in (x0 + 1, x1 - 1):
        city.put(x, top + 1, at(7), GLYPH)
    city.prop(npc, middle, top + 1, at(3), face)


def settler_front(city):
    """Forecourt of the settler hall: floor at y 49, two flights of five blocks up to the doors at y 54, two gate pillars."""
    floor = 49
    city.box(144, 154, floor + 1, 66, 146, 194, None)
    city.box(144, 154, GROUND - 1, floor, 146, 194, STONE_BLUE)
    city.box(155, 158, floor + 1, 66, 156, 172, None)
    city.box(155, 157, GROUND, floor, 156, 172, STONE_BLUE)
    city.box(158, 158, GROUND, GROUND, 156, 172, STONE_BLUE)
    for z in range(156, 173):
        city.prop("Steps_Stone_A", 158, floor, z, 90)
    city.box(144, 146, floor, 53, 148, 180, STONE_BLUE)
    for middle in (158, 169):
        city.prop("Door_Double_A", 143, 54, middle, 90, materials=["Wood_Brown", "Metal_Grey", "Metal_Yellow"])
        city.box(143, 143, 54, 57, middle - 2, middle + 2, None)
        city.box(144, 144, 58, 58, middle - 2, middle + 2, WOOD)
        city.box(144, 144, 59, 61, middle - 2, middle + 2, WOOD_BLACK)
        for step in range(4):
            x = 150 - step
            for z in range(middle - 2, middle + 3):
                city.box(x, x, floor, floor + step, z, z, STONE_BLUE)
                city.prop("Steps_Stone_A", x, floor + 1 + step, z, 90)
        for z in (middle - 3, middle + 3):
            city.put(145, 54, z, STONE_CYAN)
            city.prop("Light_Table_Jungle_Lizard", 145, 55, z)
    for z in range(148, 180):
        if any(abs(z - middle) <= 2 for middle in (158, 169)):
            continue
        for step in range(4):
            city.box(150 - step, 150 - step, floor, floor + step, z, z, STONE_BLUE)
            city.prop("Sloped_Stone_Dec_Mid", 150 - step, floor + 1 + step, z, 90)
        city.put(151, floor + 1, z, STONE_BLUE)
        city.prop("Sloped_Stone_Dec_End", 151, floor + 1, z, 90)
    for z in (152, 154, 163, 164, 173, 175):
        city.prop("Post_Metal_A", 144, 54, z) if z in (163, 164) else None
    for z in (154, 162, 165, 173):
        city.box(145, 145, 54, 66, z, z, WOOD_BLACK)
        city.prop("Social_Wall_Banner_Settler", 146, 58, z, 90)
    for z0 in (150, 174):
        city.box(146, 149, floor, 57, z0, z0 + 3, STONE_BLUE)
        city.box(145, 150, 58, 58, z0 - 1, z0 + 4, STONE_WHITE)
        city.box(146, 149, 59, 61, z0, z0 + 3, STONE_WHITE)
        city.box(147, 148, 62, 63, z0 + 1, z0 + 2, STONE_BLUE)
        city.prop("Social_Wall_Banner_Settler", 150, 52, z0 + 1, 90)
        lantern_table(city, 153, floor + 1, z0 if z0 > 160 else z0 + 3)
        lantern_table(city, 153, floor + 1, z0 + 3 if z0 > 160 else z0)
    parapet(city, 173, 176)
    parapet(city, 147, 155)


def pond_wall(city):
    """Outside of the hall above the lotus pond: blue stone with two lit lattice windows."""
    city.box(144, 144, 50, 66, 138, 147, STONE_BLUE)
    city.box(101, 143, 53, 66, 138, 138, STONE_BLUE)
    for y in (58, 61):
        lattice_window(city, 145, y, 143, 90)


def lattice_window(city, x, y, z, yaw):
    city.prop("Window_Shutter_B_LIT", x, y, z, yaw, materials=["Wood_Black", "Metal_Grey", "Fabric_Yellow"])


def lantern_table(city, x, y, z):
    city.put(x, y, z, STONE_CYAN)
    city.prop("Light_Table_Jungle_Lizard", x, y + 1, z)


def parapet(city, z0, z1):
    """Stone wall with a rail between the forecourt and the lawn, scroll posts and lanterns at its foot."""
    city.box(155, 155, GROUND - 1, 50, z0, z1, STONE_BLUE)
    for z in range(z0, z1 + 1):
        city.prop("Fence_Jungle_Lizard_Stone", 155, 51, z)
    near, step = (z0, 1) if z0 > 160 else (z1, -1)
    for offset, kind in ((3, "lantern"), (6, "scroll"), (9, "lantern"), (12, "scroll")):
        z = near + step * offset
        if not z0 <= z <= z1:
            continue
        if kind == "lantern":
            lantern(city, 156, GROUND, z)
        else:
            city.box(156, 156, GROUND, GROUND + 1, z, z, STONE_GREY)
            city.prop("Sloped_Stone_Dec_End", 156, GROUND + 2, z, 90, materials=["Stone_Grey"])


def explorer_gate(city):
    """Terrace at y 51 with the gate of the explorer hall, its middle at x 160."""
    middle, terrace = 160, 50
    city.box(150, 171, terrace + 1, 80, 186, 204, None)
    city.box(150, 171, GROUND - 1, terrace, 189, 204, STONE_BLUE)
    city.box(150, 171, terrace, terrace, 189, 200, STONE_CYAN)
    city.box(157, 163, GROUND, terrace, 186, 188, None)
    for step in range(3):
        for x in range(157, 164):
            city.box(x, x, GROUND - 1, GROUND - 1 + step, 186 + step, 186 + step, STONE_BLUE)
            city.prop("Steps_Stone_A", x, GROUND + step, 186 + step, 180)
    for step in range(2):
        for x in range(middle - 2, middle + 3):
            city.box(x, x, terrace, terrace + step, 198 + step, 198 + step, STONE_BLUE)
            city.prop("Steps_Stone_A", x, terrace + 1 + step, 198 + step, 180)
        for x in (middle - 3, middle + 3):
            city.box(x, x, terrace + 1, terrace + 2, 198, 199, STONE_CYAN)
    for x in (middle - 3, middle + 3):
        city.prop("Sloped_Stone_Dec_End", x, terrace + 3, 198, 180)
    for x in range(150, 171):
        if abs(x - middle) <= 3:
            continue
        for step in range(3):
            city.box(x, x, terrace + 1, terrace + 1 + step, 198 + step, 200, GRASS)
        city.box(x, x, terrace + 1, 57, 202, 202, WOOD_BLACK if (x - middle) % 5 == 0 else STONE_BLUE)
        city.box(x, x, 58, 60, 202, 202, WOOD_BLACK if (x - middle) % 5 == 0 else WOOD_WHITE)
    city.box(middle - 2, middle + 2, terrace + 1, 52, 200, 204, STONE_BLUE)
    for x in (middle - 4, middle - 3, middle + 3, middle + 4):
        city.box(x, x, terrace + 1, 57, 201, 202, STONE_WHITE)
    for row, half in enumerate((4, 3, 2, 1)):
        city.box(middle - half, middle + half, 57 + row, 57 + row, 201, 202, STONE_WHITE)
        for x in (middle - half - 1, middle + half + 1):
            city.box(x, x, 57 + row, 57 + row, 200, 202, WOOD_GREEN)
    city.box(middle - 1, middle + 1, 61, 61, 200, 202, WOOD_GREEN)
    city.box(middle, middle, 61, 63, 200, 200, WOOD)
    city.prop("Hanging_WallDecoration_Stone_A", middle, 59, 200, 180, materials=["Stone_White"])
    city.prop("Door_Double_A", middle, 53, 202, 180, materials=["Wood_Brown", "Metal_Grey", "Metal_Yellow"])
    city.box(middle - 2, middle + 2, 53, 56, 201, 202, None)
    for x in (middle - 3, middle + 3):
        city.prop("Light_Wall_Oil_Lamp", x, 56, 200, 180)
    for x in (middle - 5, middle + 5):
        city.prop("Social_FreeStanding_Banner_Explorer", x, terrace + 1, 196, 180)
    for x in (152, 168):
        city.prop("Shrub_Large_Flower_A", x, terrace + 3, 199, materials=["Plant_Green", "Plant_Orange", "Plant_Orange"])
        lantern(city, x, terrace + 1, 196)
    city.gable(148, 173, 61, 200, 207, WOOD_GREEN, WOOD_WHITE, (4,), inset=2)
    city.box(172, 182, 59, 65, 203, 203, WOOD)
    city.prop("Billboard_6x4x1", 175, 58, 202, 180)


def explorer_court(city):
    """Open court behind the explorer gate: sunken lawn, a hall with two shops on each side, Peregrine's platform at the back."""
    middle, floor = 160, 52
    city.box(149, 171, floor - 1, 60, 203, 231, None)
    city.box(149, 171, floor, 90, 208, 231, None)
    city.box(149, 171, floor - 4, floor - 2, 203, 245, STONE_BLUE)
    city.box(149, 171, floor - 1, floor, 203, 231, GRASS)
    city.box(middle - 3, middle + 3, floor, floor, 203, 207, STONE_BLUE)
    city.box(154, 166, floor, floor, 211, 225, None)
    city.box(154, 166, floor - 1, floor - 1, 211, 211, STONE_BLUE)
    for x in range(156, 165):
        for z in range(213, 222):
            ring = max(abs(x - middle), abs(z - 217))
            if ring == 4 or ring <= 2:
                city.put(x, floor - 1, z, STONE_WHITE)
    for z in range(211, 226):
        city.prop("Steps_Stone_A", 154, floor, z, 90)
        city.prop("Steps_Stone_A", 166, floor, z, 270)
    for x in range(155, 166):
        city.prop("Steps_Stone_A", x, floor, 211, 0)
        if abs(x - middle) > 3:
            city.prop("Steps_Stone_A", x, floor, 225, 180)
    for x in (153, 167):
        for z in (210, 226):
            city.put(x, floor, z, STONE_WHITE)
    city.box(middle - 2, middle + 2, floor + 1, 57, 203, 205, None)
    city.box(149, 171, floor + 1, 58, 205, 206, STONE_BLUE)
    city.box(149, 171, 59, 60, 205, 206, WOOD)
    city.box(149, 171, 61, 64, 206, 206, WOOD_WHITE)
    city.box(middle - 4, middle + 4, floor + 1, 58, 205, 206, WOOD_BLACK)
    city.box(middle - 2, middle + 2, floor + 1, 57, 205, 206, None)
    city.box(middle - 3, middle + 3, floor, floor, 205, 206, STONE_BLUE)
    for x in (middle - 4, middle + 4):
        city.prop("Light_Wall_Oil_Lamp", x, 56, 207, 0)
    for x in (153, 167):
        city.prop("Billboard_6x4x1", x, 57, 207, 0)
        city.prop("Bench_Tudor", x, floor + 1, 207, 0, materials=["Wood_Brown", "Fabric_Green"])
    city.prop("Mailbox", 164, floor + 1, 208, 0)
    city.prop("Shrub_Large_Flower_A", 156, floor + 1, 208, materials=["Plant_Green", "Plant_Pink", "Plant_Pink"])
    for side in (-1, 1):
        explorer_shops(city, middle, floor, side)
    peregrine_platform(city, middle, floor)


def explorer_shops(city, middle, floor, side):
    """Hall beside the court, open to it at z 210..221. Looks along x; `at(n)` counts blocks from the court wall outwards."""
    def at(n):
        return middle + side * (11 + n)
    yaw = 270 if side > 0 else 90
    def box(a, b, y0, y1, z0, z1, block):
        x0, x1 = sorted((at(a), at(b)))
        city.box(x0, x1, y0, y1, z0, z1, block)
    box(0, 22, floor - 3, floor - 1, 205, 230, STONE_BLUE)
    box(0, 22, floor, floor, 205, 230, WOOD)
    box(1, 21, floor + 1, 62, 206, 229, None)
    box(0, 0, floor + 1, 58, 206, 230, STONE_BLUE)
    box(0, 0, 59, 60, 206, 230, WOOD)
    box(0, 0, 61, 64, 206, 230, WOOD_WHITE)
    box(22, 22, floor + 1, 62, 205, 230, WOOD_BLACK)
    for z in (205, 230):
        box(0, 22, floor + 1, 62, z, z, WOOD)
    box(0, 22, 63, 63, 205, 230, WOOD_BLACK)
    for step in range(9):
        box(step - 2, step - 2, 65 + step, 65 + step, 204, 231, WOOD_GREEN)
        box(24 - step, 24 - step, 65 + step, 65 + step, 204, 231, WOOD_GREEN)
        for z in (206, 229):
            box(step - 1, 23 - step, 65 + step, 65 + step, z, z, WOOD_WHITE)
    box(7, 15, 74, 74, 204, 231, WOOD_GREEN)
    box(0, 22, 64, 64, 205, 230, WOOD)
    box(0, 0, floor + 1, 57, 210, 221, None)
    for z in (209, 222):
        box(0, 0, floor + 1, 58, z, z, WOOD)
        lamp_x = at(-2)
        city.put(lamp_x, floor + 1, z, STONE_WHITE)
        city.prop("Light_LampPost_A", lamp_x, floor + 2, z)
        city.prop("Shrub_Fern_A", at(-1), floor + 1, z + (2 if z > 215 else -2))
    for z in range(208, 224):
        city.prop("Hanging_Awning_Tudor_1x2x2", at(-1), 58, z, yaw, materials=["Fabric_Green", "Wood_Brown"])
    city.prop("Billboard_6x4x1", at(-1), 57, 226, yaw)
    for n in range(0, 12, 4):
        box(n + 4, n + 4, 61, 62, 206, 229, WOOD)
    for n, z in ((7, 213), (7, 218), (13, 215)):
        city.box(at(n), at(n), 60, 61, z, z, STONE_GREY)
        city.prop("Light_Hanging_Chandelier_A", at(n), 59, z, materials=["Metal_Yellow"])
    box(17, 21, floor + 1, floor + 1, 211, 220, WOOD)
    for z in range(211, 221):
        city.prop("Steps_Wood_A", at(16), floor + 1, z, yaw)
    if side > 0:
        booth(city, at, floor, 226, -1, yaw, "HUB_NPC_ExplorerShop", ["Rack_Tool_A", "Rack_Weapon_A"], "Social_Sign_C")
        booth(city, at, floor, 209, 1, yaw, "HUB_NPC_RepairShop", ["Rack_Tool_A", "Shelf_A"], "Social_Sign_B")
    else:
        booth(city, at, floor, 226, -1, yaw, "HUB_NPC_KeystoneShop", ["Scroll_Holder_A", "BookShelf_Tudor"], "Social_Sign_D")
        booth(city, at, floor, 209, 1, yaw, "HUB_NPC_FoodShop", ["Barrel_With_Tap", "Barrel_A"], "Social_Sign_A")


def booth(city, at, floor, z, inward, yaw, npc, goods, sign):
    """Counter along the hall in front of the keeper at `z`; `inward` points to the middle of the hall."""
    face = 0 if inward > 0 else 180
    counter, back = z + 2 * inward, z - 3 * inward if inward < 0 else z - 2
    for n in range(5, 14):
        if abs(n - 9) > 1:
            city.prop("Table_1x1_A", at(n), floor + 1, counter)
        city.prop("Hanging_Awning_Tudor_1x2x2", at(n), 58, z + inward, face, materials=["Fabric_White", "Wood_Brown"])
    for i, n in enumerate(range(5, 14, 2)):
        city.prop(goods[i % 2], at(n), floor + 1, back, face)
    for n in (4, 14):
        city.box(at(n), at(n), floor + 1, 60, z + inward, z + inward, WOOD)
    city.prop(sign, at(4), 57, z + 2 * inward, face)
    city.prop("Light_CandleStick_Small", at(6), floor + 2, counter)
    city.prop("Parcel_A", at(12), floor + 2, counter)
    city.prop("Crate_A", at(3), floor + 1, z)
    city.prop(npc, at(9), floor + 1, z, face)


def peregrine_platform(city, middle, floor):
    city.box(middle - 3, middle + 3, floor, floor + 1, 226, 231, STONE_BLUE)
    for x in range(middle - 3, middle + 4):
        city.box(x, x, floor - 1, floor - 1, 224, 225, STONE_BLUE)
        city.box(x, x, floor, floor, 225, 225, STONE_BLUE)
        city.prop("Steps_Stone_A", x, floor, 224, 180)
        city.prop("Steps_Stone_A", x, floor + 1, 225, 180)
    for x in (middle - 4, middle + 4):
        city.box(x, x, floor, floor, 224, 224, STONE_CYAN)
        city.prop("Light_LampPost_A", x, floor + 1, 224)
        city.box(x, x, floor + 1, floor + 1, 225, 231, STONE_WHITE)
        city.prop("Sloped_Stone_Dec_End", x, floor + 2, 230, 0, materials=["Stone_Grey"])
    for x in (middle - 3, middle + 3):
        city.prop("Social_FreeStanding_Banner_Explorer", x, floor + 2, 226, 180)
    for x in range(middle - 2, middle + 3):
        city.prop("Fence_Wood_A", x, floor + 2, 231)
    for x in (149, 150, 154, 166, 170, 171):
        city.box(x, x, floor + 1, 58, 230, 231, STONE_WHITE)
    for x in (151, 169):
        city.box(x, x, 57, 58, 230, 231, STONE_WHITE)
    city.box(149, 171, 59, 59, 228, 231, WOOD)
    city.box(149, 171, 60, 61, 229, 230, STONE_WHITE)
    city.box(149, 171, 62, 62, 228, 231, WOOD)
    for step in range(3):
        city.box(149, 171, 63 + step, 63 + step, 227 + step, 227 + step, WOOD_GREEN)
        city.box(149, 171, 63 + step, 63 + step, 232 - step, 232 - step, WOOD_GREEN)
    for x in (middle - 3, middle + 3):
        city.box(x, x, 62, 64, 227, 227, WOOD)
    city.prop("HUB_NPC_Explorer", middle, floor + 2, 228, 180)


def explorer_shrine(city):
    """Street and overgrown garden behind the halls: glyph towers, candles, white lamp pillars, Kentigern in front of his stone."""
    middle, floor = 160, 52
    for z in range(232, 267):
        half = 13 if z < 256 else 13 - (z - 256)
        for x in range(middle - half, middle + half + 1):
            depth = 4 + min(12, half - abs(x - middle)) + (x // 3 * 5 + z // 3 * 3) % 3
            city.box(x, x, floor - depth, floor - 1, z, z, ROCK_BLUE)
            lawn = 238 <= z <= 252 and 3 <= abs(x - middle) <= 9 or abs(x - middle) > 11
            city.put(x, floor, z, GRASS if lawn and (x * 7 + z * 5) % 23 else STONE_BLUE)
            for y in range(floor + 1, 80):
                city.put(x, y, z, None)
    for x, z in ((157, 241), (163, 240), (158, 244), (162, 247), (155, 241), (165, 237)):
        city.put(x, floor, z, GLYPH)
    city.box(157, 163, floor + 1, floor + 2, 251, 256, STONE_BLUE)
    for x in range(157, 164):
        city.box(x, x, floor, floor, 249, 250, STONE_BLUE)
        city.box(x, x, floor + 1, floor + 1, 250, 250, STONE_BLUE)
        city.prop("Steps_Stone_A", x, floor + 1, 249, 180)
        city.prop("Steps_Stone_A", x, floor + 2, 250, 180)
    city.box(158, 162, floor + 3, 66, 254, 256, GLYPH)
    city.box(159, 161, 67, 67, 254, 256, GLYPH)
    city.put(156, floor + 1, 251, GLYPH)
    for sign in (-1, 1):
        for step in range(3):
            for n in range(5, 10):
                x = middle + sign * n
                city.box(x, x, floor + 1, floor + step + 1, 252 + step, 256, STONE_BLUE)
        for n, z in ((4, 246), (8, 250), (8, 241), (4, 237)):
            city.prop("Light_CandleStick_Tall", middle + sign * n, floor + 1, z)
        for n, z in ((7, 240), (9, 246)):
            city.prop("River_Lily_Flower_A", middle + sign * n, floor + 1, z, materials=["Plant_Green", "Plant_Purple"])
        for z in (236, 240):
            x = middle + sign * 11
            city.box(x - 1, x + 1, floor + 1, floor + 1, z - 1, z + 1, STONE_CYAN)
            city.box(x, x, floor + 2, 57, z, z, STONE_WHITE)
            city.box(x - 1, x + 1, 58, 58, z - 1, z + 1, WOOD_GREEN)
            city.prop("Light_Stone_Wall_3x3x1", x - sign, floor + 4, z, 264 if sign > 0 else 90)
        for n, z, top in ((12, 250, 74), (9, 259, 70), (12, 241, 66)):
            x = middle + sign * n
            city.box(x - 1, x + 1, floor + 1, top - (sign + 1) * 2, z - 1, z + 1, GLYPH)
        city.prop("Tree", middle + sign * 8, floor + 1, 237, treeType="ForestTree", seed=40 + sign)
        city.prop("Tree", middle + sign * 10, floor + 1, 254 + sign, treeType="ForestTree", seed=50 + sign)
    city.prop("HUB_NPC_ExpertQuests", middle, floor + 3, 252, 180)


def explorer_house(city, x0, x1, z0, z1, floor, eave, posts, door):
    city.box(x0, x1, floor - 1, floor - 1, z0, z1, STONE_BLUE)
    city.shell(x0, x1, floor, eave - 1, z0, z1, BARK)
    for z in (z0, z1):
        city.box(x1, x1, floor, eave - 1, z, z, WOOD_BLACK)
    city.gable(x0 - 2, x1 + 2, eave, z0 - 2, z1 + 2, WOOD_GREEN, WOOD_WHITE, posts, inset=2)
    if door:
        middle = (z0 + z1) // 2
        city.box(x1, x1, floor, floor + 5, middle - 1, middle + 1, None)
        city.windows("x", x1, floor + 3, floor + 5, [z0 + 2, z1 - 5], 4, GLASS_BLACK)


def explorer_houses(city):
    city.box(143, 151, 59, 78, 219, 226, STONE_WHITE)
    city.box(144, 150, 79, 86, 220, 225, STONE_WHITE)
    explorer_house(city, 172, 195, 204, 221, 56, 66, (6, 10, 11, 15), True)


def explorer_terraces(city):
    """Grass steps with a white wall between the wooden path and the near house of the explorers."""
    for x in range(172, 202):
        for z in range(195, 204):
            if city.has(x, GROUND, z) or city.has(x, GROUND - 1, z) or x < 198:
                top = GROUND + min(3, (z - 195) // 2)
                for y in range(top + 1, 66):
                    city.put(x, y, z, None)
                city.box(x, x, GROUND - 4, top - 1, z, z, DIRT)
                city.put(x, top, z, STONE_WHITE if z == 201 else GRASS)
        city.box(x, x, GROUND + 4, GROUND + 4, 201, 201, STONE_WHITE)
    city.box(172, 195, 51, 58, 203, 203, STONE_BLACK)
    city.box(172, 195, 59, 65, 203, 203, STONE_BLUE)
    for x in range(174, 195, 4):
        city.box(x, x, 60, 63, 203, 203, GLASS_YELLOW)
    city.prop("Social_Wall_Banner_Explorer", 194, 57, 202, 180)
    for x, z, color in ((178, 196, "Plant_Purple"), (184, 196, "Plant_Orange"), (190, 197, "Plant_Purple"), (174, 197, "Plant_Orange")):
        city.prop("River_Lily_Flower_A" if color == "Plant_Purple" else "Shrub_Large_Flower_A", x, GROUND + 1, z, materials=["Plant_Green", color, color][:2 if color == "Plant_Purple" else 3])
    for x in (175, 187):
        lantern(city, x, GROUND, 194)


def supply_shop(city):
    city.shell(182, 191, 59, 78, 190, 199, STONE_BLUE)
    for y in (61, 66, 72, 75):
        city.shell(182, 192, y, y, 190, 199, STONE_WHITE)
    city.windows("x", 191, 68, 70, [191, 195], 3)
    city.box(182, 191, 79, 79, 190, 199, STONE_BLUE)
    for z in range(190, 200, 2):
        city.put(191, 80, z, STONE_BLUE)
        city.put(182, 80, z, STONE_BLUE)


def gladiator_house(city):
    city.box(203, 222, 57, 57, 130, 147, STONE_BLUE)
    city.shell(203, 222, 58, 68, 130, 147, BARK)
    for x, z in ((203, 130), (203, 147), (222, 130), (222, 147), (212, 147), (203, 138)):
        city.box(x, x, 58, 68, z, z, WOOD_BLACK)
    for z in (132, 136, 140, 144):
        lattice_window(city, 202, 64, z, 270)
        lattice_window(city, 223, 64, z, 90)
    for x in (206, 210, 214, 219):
        lattice_window(city, x, 64, 148, 0)
    city.gable(201, 224, 69, 128, 147, WOOD, WOOD_WHITE, (4, 9, 10, 15), inset=1)
    city.box(223, 223, 72, 75, 136, 139, WOOD_BLACK)
    city.box(223, 223, 73, 74, 137, 138, GLASS_BLACK)
    for step in range(7):
        city.box(203 + step, 203 + step, 69 + step, 69 + step, 124, 136, WOOD)
        city.box(216 - step, 216 - step, 69 + step, 69 + step, 124, 136, WOOD)
    city.shell(204, 215, 58, 69, 125, 130, BARK)
    city.box(208, 213, 58, 80, 141, 144, STONE_WHITE)
    city.box(207, 214, 81, 82, 140, 145, STONE_WHITE)
    city.box(209, 212, 83, 86, 141, 144, CLAY)


def gladiator_road(city):
    """Road at feet height 56 from the top of the stairs to the gladiator house, whose hall is open to the west."""
    city.box(184, 202, 50, 54, 130, 141, STONE_BLUE)
    city.box(184, 202, 55, 55, 130, 141, STONE_GREY)
    city.box(184, 202, 56, 64, 131, 140, None)
    for x in range(184, 201):
        for z in (130, 141):
            city.prop("Fence_Jungle_Lizard_Stone", x, 56, z)
    for x in (188, 196):
        for z in (131, 140):
            lantern(city, x, 56, z)
    for step in range(2):
        for z in range(134, 138):
            city.box(201 + step, 201 + step, 56, 56 + step, z, z, STONE_BLUE)
            city.prop("Steps_Stone_A", 201 + step, 57 + step, z, 270)
    city.box(203, 222, 57, 57, 130, 147, WOOD)
    city.box(204, 221, 58, 68, 131, 146, None)
    city.box(203, 203, 58, 62, 134, 137, None)
    for z in (132, 139):
        city.prop("Social_Wall_Banner_Fighter", 202, 64, z, 270)
    for x in (208, 217):
        for z in (131, 146):
            city.box(x, x, 58, 68, z, z, WOOD_BLACK)
        city.prop("Light_Hanging_Chandelier_A", x, 66, 138, materials=["Metal_Yellow"])
        city.put(x, 67, 138, WOOD_BLACK)
        city.put(x, 68, 138, WOOD_BLACK)
    for i, z in enumerate(range(133, 145, 2)):
        city.prop("Rack_Weapon_A" if i % 2 else "Rack_Tool_A", 221, 58, z, 270)
    for x in range(206, 211):
        city.prop("Table_1x1_A", x, 58, 143)
        city.prop("Table_1x1_A", x + 7, 58, 143)
    for npc, x, z, yaw in (("HUB_NPC_Gladiator", 218, 137, 270), ("HUB_NPC_GladiatorShop", 208, 145, 180),
                           ("HUB_NPC_RareItemShop", 215, 145, 180), ("HUB_NPC_JungleMasteryQuest", 214, 133, 0)):
        city.prop(npc, x, 58, z, yaw)


def residents(city):
    """Traders whose place is not seen in the videos, on free ground near the plaza."""
    for npc, x, y, z, yaw in (("HUB_NPC_GuildManager", 148, 50, 183, 90), ("HUB_NPC_GuildShop", 148, 50, 187, 90),
                              ("HUB_NPC_PlayerTitleShop", 148, 50, 191, 90), ("HUB_NPC_PropSeller", 183, 48, 187, 180),
                              ("HUB_NPC_Trader", 189, 48, 187, 180), ("HUB_NPC_CommunityQuests", 177, 49, 176, 270),
                              ("HUB_NPC_LoreInfo", 153, 53, 235, 90)):
        city.prop(npc, x, y, z, yaw)
        if yaw == 90 and y == 50:
            for side in (-1, 0, 1):
                city.prop("Hanging_Awning_Tudor_1x2x2", 145, 54, z + side, 90, materials=["Fabric_Purple", "Wood_Brown"])
            city.prop("Crate_B", 146, 50, z + 2, 90)
        if npc == "HUB_NPC_CommunityQuests":
            city.prop("Crate_A", x, y - 1, z)
        if npc in ("HUB_NPC_PropSeller", "HUB_NPC_Trader"):
            city.prop("Crate_A", x - 2, y, z + 1)
            city.prop("Barrel_A", x + 2, y, z + 1)


def lantern(city, x, y, z):
    city.put(x, y, z, STONE_WHITE)
    city.prop("Light_Lantern_Jungle_Lizard_B", x, y + 1, z, materials=["Wood_Brown", "Metal_Yellow", "Wood_White"])


def hull_half_width(x):
    if x < 190:
        return max(1, int((x - 181) * 1.1))
    return 10 - max(0, (x - 206) // 2)


def island_ship(city):
    """The moored ship of Murad: x 182 to 213 with a boom to x 222, deck floor at y 53, envelope above."""
    middle, deck = 172, 53
    layers = [(deck, 0, WOOD), (51, 1, WOOD_BLACK), (50, 1, WOOD_BLACK)] \
        + [(y, 2, METAL_BLUE) for y in range(46, 50)] + [(45, 4, WOOD_BLACK), (44, 4, WOOD_BLACK), (43, 6, METAL_BLUE)]
    outline = {}
    for x in range(182, 214):
        half = hull_half_width(x)
        for z in range(middle - half, middle + half + 1):
            outline[x, z] = True
    for y, inset, block in layers:
        for x, z in outline:
            if all((x + dx * inset, z + dz * inset) in outline for dx, dz in SIDES):
                city.put(x, y, z, block)
    for x, z in outline:
        if any(q not in outline for q in neighbours(x, z)):
            city.put(x, deck, z, METAL_YELLOW)
            city.put(x, deck - 1, z, METAL_YELLOW)
            if not (197 <= x <= 199 and z > middle):
                along_x = (x, z + 1) not in outline or (x, z - 1) not in outline
                city.prop("Fence_Metal_A", x, deck + 1, z, 90 if along_x else 0, materials=["Metal_Blue"])
    for x in range(184, 212):
        city.put(x, deck, middle, METAL_YELLOW)
    for x, z in ((187, 178), (189, 180), (191, 182)):
        city.prop("Rope_Sandbags_A", x, deck - 2, z)
    cabin(city, 188, 201, 168, 179, deck)
    city.box(214, 222, deck, deck, 171, 172, WOOD)
    city.prop("Social_Ship_Wheel", 205, deck + 1, middle, 270)
    envelope(city, 185, 213, 73, 172)
    for x in (187, 202, 211):
        for z in (166, 178):
            for y in range(deck + 1, 65):
                if (x, y, z) not in city.blocks:
                    city.prop("Link_Chain", x, y, z)


def cabin(city, x0, x1, z0, z1, deck):
    top = deck + 7
    city.box(x0, x1, deck + 1, top, z0, z0, WOOD)
    city.box(x1, x1, deck + 1, top, z0, z1, WOOD)
    for x in (x0, (x0 + x1) // 2, x1):
        city.box(x, x, deck + 1, top, z1, z1, WOOD_BLACK)
    city.box(x0, x0, deck + 1, top, z0, z0, WOOD_BLACK)
    for step in range(3):
        city.box(x0 - 1 + step, x1 + 1 - step, top + 1 + step, top + 1 + step, z0 - 1 + step, z1 + 1 - step, WOOD_BLUE)
        city.shell(x0 - 1 + step, x1 + 1 - step, top + 1 + step, top + 1 + step, z0 - 1 + step, z1 + 1 - step,
                   METAL_YELLOW if step == 0 else WOOD_BLUE)
    for x in range(x0 + 1, x1 - 1, 2):
        cabinet = x > x0 + 6
        if cabinet:
            city.prop("Scroll_Holder_A", x, deck + 1, z0 + 1, 0)
        city.prop("Books_Shelf_A", x, deck + 3, z0 + 1, 0, materials=[("Fabric_Red", "Fabric_Blue")[x // 2 % 2], "Fabric_Yellow"])
        city.prop("Books_Shelf_A", x, deck + 5, z0 + 1, 0, materials=[("Fabric_Green", "Fabric_Red")[x // 2 % 2], "Fabric_Yellow"])
    for x in range(x0 + 2, x1 - 1, 3):
        if x <= x0 + 5:
            city.prop("Shelf_A", x, deck + 2, z0 + 1, 0)
        city.prop("Shelf_A", x, deck + 4, z0 + 1, 0)
    for x, z in ((x0 + 1, z1), (x1 - 2, z1)):
        city.prop("Crate_A", x, deck + 1, z + 1, 0)
        city.prop("Social_Sign_Large", x, deck + 4, z, 0)
        city.prop("Barrel_A", x + 2, deck + 1, z + 1)
    city.prop("Books_Stack_A", x1 - 1, deck + 1, z0 + 2)
    city.prop("Barrel_A", x1 - 2, deck + 1, z1 - 3)
    city.prop("Paperscreen_1x1x1", x1 - 2, deck + 2, z1 - 3, 0)
    city.prop("Light_Hanging_Jungle_Lizard_1x2x1", (x0 + x1) // 2, top, (z0 + z1) // 2)


def envelope(city, x0, x1, middle_y, middle_z):
    """Octagonal balloon with golden ribs. The open front shows a golden cross."""
    for x in range(x0, x1 + 1):
        shrink = max(0, x - (x1 - 6)) // 2
        reach = 9 - shrink
        for dz in range(-reach, reach + 1):
            for dy in range(-reach, reach + 1):
                if abs(dz) + abs(dy) > reach + reach * 5 // 9:
                    continue
                rim = max(abs(dz), abs(dy)) == reach or abs(dz) + abs(dy) == reach + reach * 5 // 9
                if rim or x == x1:
                    city.put(x, middle_y + dy, middle_z + dz, METAL_YELLOW if (x - x0) % 9 == 0 else WOOD_BLUE)
                elif x == x0 + 2:
                    city.put(x, middle_y + dy, middle_z + dz, METAL_YELLOW if 0 in (dz, dy) else METAL_BLUE)


def dock(city):
    """Lower level between the plinth of Harana and the abyss: ground at y 47, plinth at y 48."""
    ground = GROUND - 1
    for x in range(150, 200):
        for z in range(146, 188):
            if (x, GROUND, z) not in city.blocks:
                continue
            if x > 176 and z < 182:
                for y in range(0, GROUND + 14):
                    city.put(x, y, z, None)
            elif x > 166 or z > 170:
                surface = WOOD if 171 <= x <= 176 or x > 176 and z <= 188 else GRASS
                for y in range(GROUND, GROUND + 14):
                    city.put(x, y, z, None)
                city.put(x, ground, z, surface)
    city.box(150, 165, GROUND, GROUND, 157, 170, STONE_GREY)
    for x in range(156, 166):
        for z, yaw in ((171, 0), (156, 180)):
            city.put(x, ground, z, STONE_GREY)
            city.put(x, GROUND, z, None)
            city.prop("Steps_Stone_A", x, GROUND, z, yaw)
    for z in range(157, 171):
        city.put(166, ground, z, STONE_GREY)
        city.put(166, GROUND, z, None)
        city.prop("Steps_Stone_A", 166, GROUND, z, 90)
    for x, z in ((166, 171), (166, 156)):
        lantern(city, x, GROUND, z)
    city.box(171, 175, ground, ground, 146, 188, WOOD)
    city.box(176, 203, ground, ground, 182, 188, WOOD)
    for z in range(160, 168):
        city.prop("Steps_Wood_A", 175, GROUND, z, 270)
    city.box(176, 183, GROUND - 2, GROUND, 160, 167, WOOD)
    city.box(176, 180, GROUND - 2, ground, 148, 159, WOOD)
    city.box(177, 179, GROUND - 2, ground, 168, 181, WOOD)
    for z in (152, 159, 168, 180):
        lantern(city, 175, GROUND, z)
    for x, z in ((185, 188), (193, 188)):
        lantern(city, x, GROUND, z)
    city.prop("River_Lily_Flower_A", 168, GROUND, 167, materials=["Plant_Green", "Plant_Purple"])
    city.prop("River_Lily_Flower_A", 168, GROUND, 160, materials=["Plant_Green", "Plant_Purple"])
    city.prop("River_Lily_Flower_A", 166, GROUND, 150, materials=["Plant_Green", "Plant_Purple"])
    city.prop("Shrub_Large_Flower_A", 168, GROUND, 176, materials=["Plant_Green", "Plant_Orange", "Plant_Orange"])
    for z in (161, 166):
        city.prop("Airship_Dock", 183, GROUND + 1, z, 90)
    city.prop("Airship", 185, GROUND + 1, 160, 270, tags=["Moored"])
    for z in (152, 157):
        city.prop("Boat_Upsidedown", 177, GROUND, z, 90)
    for x, y, z, name in ((177, 48, 170, "Crate_A"), (178, 48, 171, "Crate_B"), (177, 49, 170, "Crate_B"),
                          (177, 48, 172, "Parcel_A"), (178, 48, 179, "Boat_Vertical"), (177, 48, 178, "Barrel_A"),
                          (178, 48, 178, "Barrel_B"), (177, 49, 178, "Crate_A"), (178, 49, 178, "Barrel_A"),
                          (173, 48, 184, "Lobster_Pot_Small_A"), (174, 48, 186, "Crate_A")):
        city.prop(name, x, y, z)
    for z in range(148, 160):
        city.prop("Fence_Rope_A", 180, GROUND, z, 90)
    for z in range(168, 182):
        city.prop("Fence_Rope_A", 179, GROUND, z, 90)
    for x in range(195, 204):
        city.prop("Fence_Rope_A", x, GROUND, 188)
    for step in range(6):
        for z in range(182, 186):
            city.box(191 + step, 196, GROUND + step, GROUND + step, z, z, WOOD)
            city.put(191 + step, GROUND + step, z, None)
            city.prop("Steps_Wood_A", 191 + step, GROUND + step, z, 270)
    city.box(197, 199, GROUND, 53, 182, 185, WOOD)


def lamp_shop(city):
    """Treasure Amber Shrine: open stage with paper lamps between the stairs to the gladiators and the wooden stairs, front at z 147."""
    x0, x1, z0, z1, middle = 162, 174, 136, 147, 168
    floor, back = GROUND + 1, z0 + 3
    city.box(155, 182, GROUND, GROUND + 14, z0 - 2, z1 + 1, None)
    city.box(x0, x1, GROUND - 1, GROUND, z0, z1 - 1, STONE_BLACK)
    for x in range(x0 + 1, x1):
        city.prop("Steps_Stone_A", x, GROUND, z1, 0, materials=["Stone_Black"])
    city.box(x0, x1, floor, floor + 5, back - 1, back, STONE_BLACK)
    city.box(x0, x1, floor + 4, floor + 5, back + 1, back + 1, STONE_BLACK)
    for x in (x0, x1):
        city.box(x, x, floor, floor + 5, z0, back + 1, WOOD_BLACK)
    city.box(x0, x1, floor + 6, floor + 6, z0, z1, WOOD_BLACK)
    city.box(x0, x1, floor + 7, floor + 7, z1, z1, WOOD_BLACK)
    city.box(x0 + 1, x1 - 1, floor + 6, floor + 6, back + 1, z1 - 1, STONE_PURPLE)
    stripes = ["Stone_Black", "Stone_White"]
    for x, z, high in ((middle - 5, z1 - 1, 6), (middle + 5, z1 - 1, 6), (middle - 2, back + 1, 4), (middle + 2, back + 1, 4)):
        for y in range(high):
            city.prop("Pillar_Stone_Desert", x, floor + y, z, 0, materials=stripes)
    for x in (middle - 4, middle + 4):
        city.prop("Pillar_Stone_Desert", x, floor, back + 1, 0, materials=stripes)
        city.prop("Statue_Stone_B", x, floor + 1, back + 1, 0, materials=["Stone_Grey"])
    city.box(middle - 1, middle + 1, floor + 1, floor + 3, back, back, None)
    city.prop("Light_Stone_Wall_3x3x1", middle, floor + 3, back, 0, materials=["Stone_Black", "Stone_Black", "Jewel_Blue"])
    city.prop("HUB_NPC_MysteryBoxShop", middle, floor, z1 - 4, 0)
    for x in range(x0, x1 + 1, 3):
        city.prop("Light_Hanging_Jungle_Lizard_1x2x1", x, floor + 5, z1 + 1, materials=["Metal_Grey", "Fabric_Pink", "Fabric_Pink"])
        city.put(x, floor + 6, z1 + 1, WOOD_BLACK)
    for x in (x0 - 1, x1 + 1):
        city.prop("Social_Sign_Large_B", x, floor + 3, z1 + 1, 0, materials=["Wood_Purple", "Metal_Grey", "Metal_Grey"])
    for x, seed in ((168, 11), (179, 23), (150, 37)):
        city.prop("Tree", x, GROUND + 10, 130 if x > 150 else 128, treeType="ForestTree", seed=seed, materials=["Wood_Brown", "Plant_Red"])


def gladiator_stairs(city):
    """Stone stairs from the lawn up to the road of the gladiators (feet at y 56), wooden ones beside the shop."""
    for step in range(8):
        z = 149 - step
        for x in range(156, 162):
            city.box(x, x, GROUND - 1, GROUND - 1 + step, z, z, STONE_BLUE)
            city.prop("Steps_Stone_A", x, GROUND + step, z, 0)
    city.box(156, 161, GROUND, 55, 126, 141, STONE_BLUE)
    city.box(147, 155, GROUND, 55, 126, 142, STONE_BLUE)
    city.box(153, 155, GROUND, 55, 143, 146, STONE_GREY)
    for x in range(153, 156):
        city.prop("Fence_Jungle_Lizard_Stone", x, 56, 146)
    for z in range(143, 146):
        city.prop("Fence_Jungle_Lizard_Stone", 153, 56, z)
    lantern(city, 155, 56, 143)
    lantern(city, 156, 56, 140)
    city.box(145, 152, 48, 49, 143, 149, STONE_WHITE)
    city.box(146, 151, 49, 49, 144, 148, None)
    for x, z in ((147, 145), (149, 147), (150, 145), (148, 148)):
        city.prop("River_Lily_Flower_A", x, 49, z)
    for x, z in ((148, 146), (151, 147), (146, 147)):
        city.prop("River_Lily_Pad_A", x, 49, z)
    for step in range(10):
        z = 146 - step
        for x in range(177, 181):
            city.put(x, GROUND - 1 + step, z, WOOD_BLACK)
            city.prop("Steps_Wood_A", x, GROUND + step, z, 0)


def upper_garden(city, land):
    """Park at the top of the stairs: teal square, lotus pond that falls into the pond of the lawn, red trees, billboards."""
    for (x, z) in land:
        if 126 <= x <= 202 and z <= 141 and land[x, z][0] < 58 and not (x < 128 and z > 138) and not (161 <= x <= 176 and z >= 135):
            if (x, 56, z) in city.blocks or x > 176 and any((x, y, z) in city.blocks for y in range(GROUND + 2, 56)):
                continue
            for y in range(GROUND - 1, 53):
                city.put(x, y, z, ROCK_BLUE)
            city.box(x, x, 53, 54, z, z, DIRT)
            city.put(x, 55, z, GRASS)

    def wet(x, z):
        return 134 <= x <= 150 and 130 <= z <= 141 and x + z > 266 and (x - 151) ** 2 + (z - 128) ** 2 > 12 \
            or 134 <= x <= 142 and 112 <= z < 130 and abs(x - 138) <= 3 + (z // 3) % 2 or 143 <= x <= 146 and 126 <= z < 130

    for (x, z) in land:
        if wet(x, z):
            city.box(x, x, 53, 53, z, z, STONE_BLUE)
            city.box(x, x, 54, 55, z, z, WATER)
            for dx, dz in SIDES:
                if (x + dx, z + dz) not in land:
                    city.box(x + dx, x + dx, 30, 55, z + dz, z + dz, WATER)
    city.box(146, 150, 49, 55, 142, 142, WATER)
    city.box(152, 164, 55, 55, 136, 141, STONE_CYAN)
    city.box(154, 156, 55, 55, 138, 139, GRASS)
    city.box(150, 180, 53, 57, 120, 133, STONE_BLUE)
    for x in range(150, 181):
        for z in range(120, 134):
            if not 155 <= x <= 162 or z < 130:
                city.box(x, x, 56, 56, z, z, DIRT)
                city.put(x, 57, z, GRASS)
    for step in range(2):
        z = 135 - step
        city.box(150, 180, 55, 55 + step, z, z, DIRT)
        city.box(155, 161, 55, 55 + step, z, z, STONE_BLUE)
        for x in range(150, 181):
            if not 155 <= x <= 161:
                city.put(x, 55 + step, z, GRASS)
            else:
                city.prop("Steps_Stone_A", x, 56 + step, z, 0)
    for x in (154, 162):
        city.put(x, 56, 135, DIRT)
        lantern(city, x, 57, 135)
    city.prop("Billboard_6x4x1", 158, 60, 131, 0)
    city.prop("Barrel_With_Tap", 154, 58, 131, 0)
    city.prop("Crate_A", 162, 58, 131, 0)
    for x, z in ((148, 133), (146, 136), (141, 138), (149, 137), (139, 133), (144, 131), (138, 124), (140, 119)):
        city.prop("River_Lily_Flower_A", x, 55, z, materials=["Plant_Green", "Plant_Purple"])
    for x, z in ((147, 132), (144, 134), (148, 138), (143, 137), (140, 136), (145, 139), (149, 135), (141, 132), (137, 135), (139, 128), (137, 121), (147, 140)):
        city.prop("River_Lily_Pad_A", x, 55, z)
    for x, z in ((151, 130), (150, 128), (149, 127), (148, 126), (147, 125), (151, 127), (133, 131), (143, 124), (144, 122), (133, 126)):
        city.prop("Shrub_Large_Flower_A", x, 56, z, materials=["Plant_Green", "Plant_Purple", "Plant_Purple"])
    lantern(city, 151, 56, 139)
    for x, z, seed in ((131, 128, 61), (130, 133, 62), (131, 138, 63), (166, 131, 65),
                                (177, 124, 66), (174, 123, 67), (182, 127, 68), (167, 123, 70)):
        if (x, z) in land:
            feet = next(level for level in range(64, 50, -1) if (x, level - 1, z) in city.blocks)
            city.prop("Tree", x, feet, z, treeType="ForestTree", seed=seed)
    for x, y, z in ((165, 56, 137), (164, 58, 133), (167, 58, 132), (166, 56, 139), (152, 58, 132)):
        city.prop("Shrub_Large_Flower_A", x, y, z, materials=["Plant_Green", "Plant_Orange", "Plant_Orange"])
    city.prop("Billboard_6x4x1", 172, 60, 132, 0)
    for x in (170, 174):
        city.prop("Light_CandleStick_Small", x, 62, 132)


def brick_house(city, x0, x1, z0, z1, base, eave):
    """Flat brick hall of the guild island: the minimap shows a red roof with a light rim."""
    city.shell(x0, x1, base, eave, z0, z1, STONE_RED)
    for level in (base + 8, base + 16, eave):
        if level <= eave:
            city.shell(x0 - 1, x1 + 1, level, level, z0 - 1, z1 + 1, STONE_WHITE)
    city.box(x0, x1, eave, eave, z0, z1, STONE_RED)
    for x in range(x0 - 1, x1 + 2, 2):
        for z in (z0 - 1, z1 + 1):
            city.put(x, eave + 1, z, STONE_WHITE)
    for z in range(z0 - 1, z1 + 2, 2):
        for x in (x0 - 1, x1 + 1):
            city.put(x, eave + 1, z, STONE_WHITE)
    for low in range(base + 3, eave - 5, 8):
        city.windows("x", x0, low, low + 3, range(z0 + 4, z1 - 4, 6), 2)
        city.windows("x", x1, low, low + 3, range(z0 + 4, z1 - 4, 6), 2)
        city.windows("z", z0, low, low + 3, range(x0 + 4, x1 - 4, 6), 2)
        city.windows("z", z1, low, low + 3, range(x0 + 4, x1 - 4, 6), 2)


def guild_island(city):
    """Halls that are only seen from afar, and the stone gate with the red banner beyond the lotus pond."""
    brick_house(city, 143, 165, 46, 59, 61, 83)
    city.box(129, 144, 56, 70, 112, 114, STONE_BLUE)
    city.box(133, 139, 56, 66, 112, 114, None)
    city.box(128, 145, 71, 71, 111, 115, STONE_BLUE)
    city.box(134, 138, 61, 61, 109, 114, WATER)
    city.box(134, 138, 40, 61, 115, 115, WATER)
    city.prop("Social_Wall_Banner_Fighter", 142, 67, 115, 0)
    for x, z, seed in ((126, 108, 81), (147, 109, 82), (124, 100, 83), (118, 93, 84), (130, 96, 85), (150, 72, 86), (170, 66, 87), (176, 78, 88)):
        feet = next((level for level in range(76, 56, -1) if (x, level - 1, z) in city.blocks), None)
        if feet:
            city.prop("Tree", x, feet, z, treeType="ForestTree", seed=seed)


def harana_tent(city):
    city.box(159, 159, GROUND + 1, GROUND + 4, 164, 164, WOOD)
    city.box(159, 161, GROUND + 5, GROUND + 5, 164, 164, WOOD)
    for x in (159, 160, 161):
        city.prop("Hanging_Awning_Tudor_1x2x2", x, GROUND + 4, 163, 180, materials=["Fabric_White", "Wood_Brown"])
        city.prop("Hanging_Awning_Tudor_1x2x2", x, GROUND + 4, 165, 0, materials=["Fabric_White", "Wood_Brown"])
    for x, y, z, name, yaw in ((160, 49, 162, "Chest_Generic_Minor", 90), (159, 49, 162, "Books_Stack_A", 90), (159, 50, 162, "Books_Stack_A", 0),
                               (159, 49, 165, "Crate_A", 90), (159, 50, 165, "Crate_A", 90), (159, 49, 166, "Crate_A", 90),
                               (159, 50, 166, "Crate_A", 90), (160, 49, 166, "Books_Stack_A", 45), (160, 50, 166, "Light_CandleStick_Small", 0)):
        city.prop(name, x, y, z, yaw, **({"materials": ["Metal_Yellow", "Fabric_Blue"]} if name.startswith("Chest") else {}))


def gladiator_hall(city):
    y = 71
    city.shell(168, 197, y, 99, 72, 93, STONE_RED)
    for z in (72, 73, 74, 91, 92, 93):
        city.box(198, 198, y, 99, z, z, STONE_RED)
        city.box(199, 199, y, y + 2, z, z, STONE_WHITE)
    for level in (84, 89, 96):
        city.box(198, 198, level, level, 76, 89, STONE_WHITE)
        city.box(169, 196, level, level, 94, 94, STONE_WHITE)
    city.windows("x", 197, 90, 95, [78, 85], 3)
    for x in (177, 179, 186, 188):
        city.box(x, x, 90, 91, 93, 93, GLASS_ORANGE)
        city.box(x, x, 93, 94, 93, 93, GLASS_ORANGE)
    city.box(187, 189, 81, 85, 93, 93, STONE_WHITE)
    city.box(188, 188, 82, 84, 93, 93, GLASS_ORANGE)
    city.box(179, 183, 72, 79, 93, 93, STONE_WHITE)
    city.box(181, 181, 74, 77, 93, 93, GLASS_ORANGE)
    city.prop("Social_Wall_Banner_Fighter", 198, 91, 82, 90)
    city.box(197, 197, y, y + 7, 78, 80, GLASS_BLACK)
    city.box(197, 197, y, y + 7, 85, 87, GLASS_BLACK)
    city.box(168, 199, 100, 100, 71, 94, STONE_WHITE)
    for dz in range(-12, 13):
        rise = int((144.5 - dz * dz) ** 0.5) if abs(dz) <= 12 else 0
        last = int((144.5 - (abs(dz) + 1) ** 2) ** 0.5) if abs(dz) < 12 else 0
        for up in range(min(rise, last), rise + 1):
            city.box(167, 199, 101 + up, 101 + up, 83 + dz if dz < 0 else 82 + dz, 83 + dz if dz < 0 else 82 + dz, WOOD_BLACK)
        for up in range(rise):
            z = 83 + dz if dz < 0 else 82 + dz
            disc = dz * dz + (up - 6) ** 2
            for x in (168, 197):
                city.put(x, 101 + up, z, STONE_WHITE if disc <= 16 else STONE_RED)
    city.box(147, 152, 71, 118, 60, 67, STONE_WHITE)
    city.box(148, 151, 119, 121, 61, 66, CLAY)


def gladiator_keep(city):
    city.shell(146, 171, 59, 106, 78, 101, STONE_RED)
    for level in (77, 95, 101, 106):
        city.shell(145, 172, level, level, 77, 102, STONE_WHITE)
    for x0, z0 in ((165, 76), (165, 86), (165, 95), (145, 76), (145, 95)):
        city.box(x0, x0 + 7, 59, 113, z0, z0 + 7, STONE_RED)
        for x in range(x0, x0 + 8, 2):
            for z in (z0, z0 + 7):
                city.put(x, 114, z, STONE_RED)
        for z in range(z0, z0 + 8, 2):
            for x in (x0, x0 + 7):
                city.put(x, 114, z, STONE_RED)
    city.box(147, 170, 105, 105, 79, 100, STONE_RED)
    city.windows("x", 172, 97, 101, [94, 96], 1)


def gladiator_front(city):
    """Unfinished front of the gladiator keep behind the billboard: two brick pillars with a banded wall between them."""
    city.box(154, 161, 56, 71, 121, 124, STONE_BLACK)
    for level in (62, 65, 68, 71):
        city.box(154, 161, level, level, 121, 125, STONE_BLUE)
    for x in (151, 162):
        city.box(x, x + 2, 56, 72, 121, 126, STONE_RED)
        for level in (62, 68, 72):
            city.shell(x - 1, x + 3, level, level, 120, 127, STONE_WHITE)
    for x in (152, 163):
        city.prop("Social_Wall_Banner_Fighter", x, 66, 127, 0)


def guild_tower(city):
    """Brick tower with battlements above the lotus pond, its lit window looks at the plaza."""
    city.shell(127, 139, 60, 84, 98, 110, STONE_RED)
    for level in (71, 83):
        city.shell(126, 140, level, level, 97, 111, STONE_WHITE)
    city.box(127, 139, 84, 84, 98, 110, STONE_RED)
    for x in range(126, 141):
        for z in (97, 111):
            city.box(x, x, 84, 85 if x // 2 % 2 else 87, z, z, STONE_WHITE)
    for z in range(97, 112):
        for x in (126, 140):
            city.box(x, x, 84, 85 if z // 2 % 2 else 87, z, z, STONE_WHITE)
    city.box(131, 136, 73, 80, 110, 110, STONE_WHITE)
    city.box(133, 134, 74, 78, 110, 110, GLASS_YELLOW)
    city.prop("Social_Square_Banner_Fighter", 130, 108, 101, 0)


def tower(city):
    cx, cz = 41, 229
    for y in range(73, 122):
        radius = 6 if y < 84 else min(11, 6 + (y - 84)) if y < 95 else 9 if y < 105 else max(0, 9 - (y - 105) * 9 // 16)
        for x in range(cx - 11, cx + 12):
            for z in range(cz - 11, cz + 12):
                square = (x - cx) ** 2 + (z - cz) ** 2
                if square <= radius * radius + 1 and square >= (radius - 2) ** 2 - 1:
                    city.put(x, y, z, CLAY if y >= 105 else WOOD_BLUE if 88 <= y < 100 and (x + z) % 7 < 2 else WOOD_WHITE if y > 95 else STONE_BLUE)


def far_trees(city, land):
    """Conifers on the hills and side islands, as in the view from the airship; the exact places are not known."""
    for x in range(30, 285, 9):
        for z in range(33, 285, 9):
            px, pz = x + (z * 7) % 5 - 2, z + (x * 5) % 5 - 2
            kind = region(px - PLAN_X, PLAN_Z - pz)
            if (px, pz) not in land or kind not in ("peak", "forest", "steps", "lobes", "keep") or (px * 31 + pz * 17) % 5 > 2:
                continue
            top = land[px, pz][0]
            if land[px, pz][1] != GRASS or any(city.has(px + dx, top + up, pz + dz) for dx in range(-3, 4) for dz in range(-3, 4) for up in (2, 6)):
                continue
            if any(abs(e["x"] - px) < 5 and abs(e["z"] - pz) < 5 for e in city.entities):
                continue
            city.prop("Tree", px, top + 1, pz, treeType="ForestTree", seed=px * 300 + pz)


LANDMARKS = (("City_Social_GuildHall_Settler", 82, 136, 50, 80, 140, 184, None),
             ("City_Social_Beam_Area", 103, 123, 50, 80, 154, 174, "City_Social_GuildHall_Settler"),
             ("City_Social_GuildHall_Explorer_Centre", 124, 196, 50, 80, 197, 222, None),
             ("City_Social_Wooded_Area_Monument", 146, 174, 50, 80, 226, 258, None),
             ("City_Social_Ship_IslandVendor", 184, 212, 52, 70, 162, 182, None),
             ("City_Social_Ship_CommunityQuest", 175, 180, 47, 56, 171, 178, None),
             ("City_Social_Treasure_Amber", 162, 174, 48, 56, 138, 148, None),
             ("City_Social_Guilds", 144, 153, 48, 58, 181, 193, None))


def landmarks(city):
    """Named areas; the names come from GeoData, the limits are the buildings, which hall garden is the monument is a guess."""
    for name, x0, x1, y0, y1, z0, z1, parent in LANDMARKS:
        extra = {"landmarkParent": parent} if parent else {}
        city.prop("Landmark_FeatureGroup", (x0 + x1) // 2, y0, (z0 + z1) // 2, landmark=name,
                  bounds=[(x1 - x0) / 2 + 0.5, y1 - y0, (z1 - z0) / 2 + 0.5], **extra)


def crafting_devices(city):
    """Places of the gear icons on the minimap of the videos; the one beside Pellam stands in the hall already."""
    for x, z, low, yaw in ((72, 166, 54, 90), (93, 171, 54, 270), (93, 159, 54, 270), (150, 231, 52, 0), (170, 231, 52, 0),
                           (178, 174, 47, 270), (184, 139, 54, 0), (207, 115, 54, 0), (228, 130, 54, 270), (211, 148, 54, 180), (208, 81, 54, 0)):
        feet = next((y for y in range(low, 80) if city.has(x, y - 1, z) and not any(city.has(x, y + i, z) for i in range(3))), None)
        if feet:
            city.prop("Crafting_Device", x, feet, z, yaw)
        else:
            print("no floor for the crafting device at", x, z)


def build():
    plan = load_plan()
    city = City()
    land = terrain(city, plan)
    settler_hall(city)
    settler_inside(city)
    city.moved(0, -9, explorer_houses, explorer_terraces)
    city.moved(-7, 0, gladiator_house)
    dock(city)
    city.box(149, 166, GROUND, GROUND + 8, 150, 155, None)
    city.box(149, 166, GROUND - 1, GROUND - 1, 150, 155, GRASS)
    for x in range(149, 176):
        for z in range(147, 150):
            if city.has(x, GROUND, z) and not city.has(x, GROUND + 1, z) and not 156 <= x <= 161 and (z > 147 or x < 156):
                city.put(x, GROUND, z, None)
                city.put(x, GROUND - 1, z, GRASS)
    for x, z in ((152, 153), (153, 153), (160, 151), (161, 152)):
        city.put(x, GROUND - 1, z, STONE_CYAN)
    settler_front(city)
    city.moved(0, -9, explorer_gate, explorer_court, explorer_shrine)
    harana_tent(city)
    lamp_shop(city)
    gladiator_stairs(city)
    island_ship(city)
    gladiator_hall(city)
    city.moved(-25, 0, gladiator_keep)
    gladiator_front(city)
    city.moved(6, 0, guild_tower)
    tower(city)
    upper_garden(city, land)
    pond_wall(city)
    guild_island(city)
    city.moved(-7, 0, gladiator_road)
    residents(city)
    crafting_devices(city)
    landmarks(city)
    far_trees(city, land)
    city.entities += [
        {"name": "Player", "x": 172, "y": GROUND + 1, "z": 172, "yaw": 270},
        {"name": "Airship", "x": 181, "y": GROUND + 1, "z": 165, "yaw": 270, "tags": ["AnimSequenceEntity"]},
    ]
    city.prop("HUB_NPC_RecipeBuyerShop", 161, GROUND + 1, 163, 90)
    city.prop("HUB_NPC_IslandDeedShop", 194, 54, 170, 0)
    tidy(city)
    return city.blocks, city.entities


def prop_cells(entity, x=0, y=0, z=0):
    name, yaw = entity["name"], round(entity.get("yaw", 0) / 90) * 90
    shift = anchor(name, 0, 0, yaw)
    for cell in DEVICE_CELLS[name]:
        dx, dy, dz = turned(cell, yaw)
        yield entity["x"] + dx - shift[0] + x, entity["y"] + dy + y, entity["z"] + dz - shift[1] + z


def tidy(city):
    """Two things in one cell flicker in the client. Slopes and steps replace the block of their cell,
    everything else moves to the nearest free cells that keep it on its wall or floor."""
    ramps = ("Steps_", "Sloped_")
    loose = ("Billboard", "River_Lily_Pad", "Link_Chain", "Light_Hanging")
    solid = lambda cell: cell in city.blocks and city.blocks[cell] != WATER
    known = [e for e in city.entities if e["name"] in DEVICE_CELLS]
    used, dropped = {}, []
    for entity in known:
        for cell in prop_cells(entity):
            used.setdefault(cell, []).append(entity)
    persons = [e for e in city.entities if e["name"].startswith("HUB_NPC") or e["name"] == "ReturnTeleporter"]
    for person in persons:
        for up in (0, 1):
            used.setdefault((person["x"], person["y"] + up, person["z"]), []).append(person)
    beside = {(p["x"] + x, p["y"] + y, p["z"] + z) for p in persons for x in (-1, 0, 1) for y in (0, 1) for z in (-1, 0, 1)}
    for entity in known:
        if not entity["name"].startswith(ramps):
            continue
        cell = next(prop_cells(entity))
        above = (cell[0], cell[1] + 1, cell[2])
        twin = any(other is not entity and other["name"].startswith(ramps) and other not in dropped for other in used[cell])
        if solid(cell) and (above in used or solid(above)) or twin:
            dropped.append(entity)
            print("dropped", entity["name"], cell, "twin" if twin else [o["name"] for o in used.get(above, [])] or "block above")
            used[cell].remove(entity)
        elif solid(cell):
            del city.blocks[cell]
    moves = sorted(((x, y, z) for x in range(-4, 5) for y in range(-2, 5) for z in range(-4, 5)),
                   key=lambda m: (abs(m[0]) + abs(m[1]) + abs(m[2]), m[1] < 0, m))
    for entity in known:
        if entity["name"].startswith(ramps + loose) or entity in dropped:
            continue
        hangs = any(word in entity["name"] for word in ("Banner", "Hanging", "Paperscreen", "Social_Sign", "Wall", "Window", "Sandbags", "Airship", "Rail", "Shelf", "Curtain"))
        cells = list(prop_cells(entity))
        if not any(solid(c) or any(o is not entity and not o["name"].startswith(loose) for o in used[c]) for c in cells) \
                and (hangs or any((a, b - 1, c) in city.blocks or (a, b - 1, c) in used and (a, b - 1, c) not in cells for a, b, c in cells)):
            continue
        front = {0: (0, 1), 90: (1, 0), 180: (0, -1), 270: (-1, 0)}[round(entity.get("yaw", 0) / 90) * 90 % 360]
        for x, y, z in sorted(moves, key=lambda m: (abs(m[0]) + abs(m[1]) + abs(m[2]), -(m[0] * front[0] + m[2] * front[1]))):
            target = list(prop_cells(entity, x, y, z))
            if any(solid(c) or c in beside or any(o is not entity and not o["name"].startswith(loose) for o in used.get(c, [])) for c in target):
                continue
            inside = set(target)
            near = max(sum(solid((a + i, b + j, c + k)) and (a + i, b + j, c + k) not in inside for a, b, c in target)
                       for i, j, k in (((1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, 1, 0)) if hangs else ((0, -1, 0),)))
            faces = len({(a, c) for a, b, c in target})
            if near >= max(1, min(faces, len(target) // 2)):
                break
        else:
            print("no free place", entity)
            continue
        print("moved", entity["name"], (entity["x"], entity["y"], entity["z"]), (x, y, z))
        for cell in cells:
            used[cell].remove(entity)
        entity["x"], entity["y"], entity["z"] = entity["x"] + x, entity["y"] + y, entity["z"] + z
        for cell in target:
            used.setdefault(cell, []).append(entity)
    city.entities = [e for e in city.entities if not any(e is d for d in dropped)]
    print("dropped", len(dropped), "steps")


def main():
    blocks, entities = build()
    data = {
        "mapSizeChunks": dict(zip("xyz", CHUNKS)), "biomeName": "Forest", "gameMode": 1,
        "voxels": [{"x": x, "y": y, "z": z, "block": b, "meta": 0} for (x, y, z), b in sorted(blocks.items())],
        "entities": entities,
    }
    with open(OUT, "w", encoding="utf-8") as f:
        json.dump(data, f, separators=(",", ":"))
    print(len(blocks), "blocks", len(entities), "entities", OUT)


if __name__ == "__main__":
    main()
