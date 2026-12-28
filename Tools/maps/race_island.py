import gzip
import json
import math
import os
import random

from targets import GAME

OUT = os.path.join(GAME, "Data", "RaceIslandDemo.json.gz")
CHUNKS = (6, 4, 6)
SIZE = 192
CX, CZ = 96, 92
LOW, GROUND, UPPER = 17, 26, 41
ROOF = UPPER + 8
SEA = 5

STONE_BLUE, STONE_YELLOW, WOOD_BROWN, STONE_WHITE = 2, 4, 5, 9
DIRT, STONE_CYAN, STONE_GREY, ROCK_BROWN, STONE_BROWN, WOOD_BLACK = 0, 21, 26, 27, 28, 32
STONE_PINK, GRASS_RED = 48, 84
HEXAPUS, SOAP, MAGMA, GLOWING_MUSHROOM, GLOWING_CRYSTAL = 133, 134, 135, 136, 137
GLASS_CYAN, GLASS_GREEN, GLASS_ORANGE, GLASS_RED = 140, 141, 144, 147

NORTH, EAST, SOUTH, WEST = 0, 90, 180, 270
STONE = ["Stone_White"] * 3
ORANGE = ["Stone_Orange", "Stone_Orange"]


class Island:
    """Coordinates are blocks east and north of the centre of the keep, as read from the minimap."""

    def __init__(self):
        self.blocks = {}
        self.entities = []
        self.random = random.Random(20170209)

    def put(self, e, y, n, block):
        key = (CX + e, y, CZ + n)
        if block is None:
            self.blocks.pop(key, None)
        else:
            self.blocks[key] = block

    def at(self, e, y, n):
        return self.blocks.get((CX + e, y, CZ + n))

    def box(self, e0, e1, y0, y1, n0, n1, block):
        for e in range(e0, e1 + 1):
            for y in range(y0, y1 + 1):
                for n in range(n0, n1 + 1):
                    self.put(e, y, n, block)

    def shell(self, e0, e1, y0, y1, n0, n1, block):
        self.box(e0, e1, y0, y1, n0, n0, block)
        self.box(e0, e1, y0, y1, n1, n1, block)
        self.box(e0, e0, y0, y1, n0, n1, block)
        self.box(e1, e1, y0, y1, n0, n1, block)

    def prop(self, name, e, y, n, yaw=0, **extra):
        self.entities.append({"name": name, "x": CX + e, "y": y, "z": CZ + n, "yaw": yaw, **extra})

    def stairs(self, cells, y, yaw):
        """Each row of cells is one block higher than the row before; the steps face the low side."""
        for row, line in enumerate(cells):
            for e, n in line:
                if row:
                    self.box(e, e, y, y + row - 1, n, n, STONE_WHITE)
                self.prop("Steps_Stone_A", e, y + row, n, yaw, materials=STONE)

    def band(self, e, y, n, yaw):
        self.put(e, y, n, STONE_WHITE)

    def word(self, text, e, y, n, yaw, **extra):
        for index, letter in enumerate(text):
            step = 2 * index - (len(text) - 1)
            self.prop("LogicNetwork_Output_3DLetters_A", e + step if yaw == SOUTH else e - step, y, n, yaw,
                      model=f"LogicNetwork_Output_3DLetters_{letter}", materials=["Stone_Cyan", "Stone_Cyan"], **extra)


def wobble(angle, seed):
    return 1.3 * math.sin(3 * angle + seed) + .9 * math.sin(7 * angle + 2 * seed) + .5 * math.sin(13 * angle + seed)


def land(island):
    def inside(e, n):
        if (e / (19.5 + wobble(math.atan2(n, e), 1))) ** 4 + (n / (18.5 + wobble(math.atan2(n, e), 2))) ** 4 <= 1:
            return True
        if math.hypot(e, n - 21.5) <= 9 + .4 * wobble(math.atan2(n - 21.5, e), 3):
            return True
        if -36 <= n <= -15 and abs(e) <= 16 + .5 * wobble(n / 5, 4):
            return True
        return (abs(e) / (18 + .5 * wobble(n / 4, 5))) ** 3 + (abs(n + 44) / (13.5 + .4 * wobble(e / 4, 6))) ** 3 <= 1

    cells = {(e, n) for e in range(-26, 27) for n in range(-62, 36) if inside(e, n)}
    depth = {cell: 0 for cell in cells if any((cell[0] + a, cell[1] + b) not in cells for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1)))}
    edge = list(depth)
    for cell in edge:
        for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            near = cell[0] + a, cell[1] + b
            if near in cells and near not in depth:
                depth[near] = depth[cell] + 1
                edge.append(near)
    for (e, n), d in depth.items():
        bottom = max(SEA + 1, int(GROUND - 5 - 2.1 * d - 1.5 * math.sin(e * .7) - 1.5 * math.cos(n * .6)))
        bottom = min(bottom, GROUND - 4)
        for y in range(bottom, GROUND):
            island.put(e, y, n, GRASS_RED if y == GROUND - 1 else DIRT if y > GROUND - 4 else ROCK_BROWN)
    return depth


def keep(island):
    island.box(-17, 17, GROUND - 1, GROUND - 1, -17, 17, STONE_BROWN)
    for inset in (0, 1):
        island.shell(-17 + inset, 17 - inset, GROUND, ROOF - 1, -17 + inset, 17 - inset, STONE_WHITE)
    island.box(-15, 15, GROUND, UPPER + 6, -15, 15, None)
    for e in (-17, 17):
        for n in (-17, 17):
            sign_e, sign_n = e // 17, n // 17
            island.box(min(e, e + sign_e), max(e, e + sign_e), GROUND, ROOF, min(n, n + sign_n), max(n, n + sign_n), STONE_BLUE)
    island.box(-19, 19, ROOF, ROOF, -19, 19, WOOD_BLACK)
    for step, size in enumerate((18, 15, 12, 9)):
        island.box(-size, size, ROOF + step + 1, ROOF + step + 1, -size, size, (STONE_GREY, STONE_BROWN)[step % 2])
    island.box(-6, 6, ROOF + 4, ROOF + 5, -6, 6, STONE_PINK)
    island.box(-5, 5, ROOF - 1, ROOF + 4, -5, 5, STONE_PINK)

    # Hall with the soap floor
    island.box(-15, 15, GROUND - 1, GROUND - 1, -11, 15, SOAP)
    island.shell(-15, 15, GROUND, GROUND + 1, -11, 15, WOOD_BROWN)
    for e in range(-4, 11):
        for n in range(10, 15):
            island.put(e, GROUND - 1, n, STONE_BROWN)
    island.box(-9, -4, GROUND - 1, GROUND - 1, 9, 14, STONE_BROWN)
    for e, n, yaw in ((-15, -6, EAST), (-15, 2, EAST), (15, -6, WEST), (15, 2, WEST)):
        opening = e + (1 if e > 0 else -1)
        island.box(min(e, opening + (1 if e > 0 else -1)), max(e, opening + (1 if e > 0 else -1)), GROUND + 5, GROUND + 9, n - 2, n + 2, None)
    for e in (-9, -5, 5, 9):
        island.prop("Hanging_Rough_Banner_A", e, GROUND + 5, -10, NORTH, materials=["Fabric_Orange", "Fabric_Orange"])

    # Upper floor
    island.box(-15, 15, UPPER - 1, UPPER - 1, -15, 15, STONE_WHITE)

    # Stairs of the hall: east along the north wall, then south to the upper floor
    island.stairs([[(-4 + row, n) for n in range(11, 15)] for row in range(5)], GROUND, WEST)
    island.box(1, 10, GROUND, GROUND + 4, 10, 14, STONE_WHITE)
    rows = [[(e, 9 - row) for e in range(6, 11)] for row in range(10)]
    island.stairs(rows, GROUND + 5, NORTH)
    for row, line in enumerate(rows):
        for e, n in line:
            for y in range(GROUND, GROUND + 5):
                island.put(e, y, n, STONE_WHITE)
    island.box(6, 10, UPPER - 1, UPPER - 1, 0, 4, None)
    for row in range(5):
        for level in range(0, row + 2, 1):
            island.prop("Fence_Stone_A", -4 + row, GROUND + level, 10, SOUTH, materials=["Stone_White"])
    for e in range(1, 6):
        for level in range(5, 7):
            island.prop("Fence_Stone_A", e, GROUND + level, 10, SOUTH, materials=["Stone_White"])
    for row in range(9):
        island.prop("Fence_Stone_A", 5, GROUND + 5 + row, 9 - row, WEST, materials=["Stone_White"])
        island.box(5, 5, GROUND, GROUND + 4 + row, 9 - row, 9 - row, STONE_WHITE)


def start(island):
    island.box(-15, 15, GROUND, UPPER - 2, -15, -12, STONE_WHITE)
    island.box(-5, 5, GROUND, GROUND + 7, -17, -13, None)
    island.box(-5, 5, GROUND - 1, GROUND - 1, -17, -13, STONE_BROWN)
    island.box(-2, 2, GROUND, GROUND + 3, -12, -11, None)
    island.box(-2, 2, GROUND - 1, GROUND - 1, -12, -11, STONE_WHITE)
    for sign in (-1, 1):
        for depth in (18, 19):
            for y in range(GROUND, GROUND + 9):
                island.put(sign * 6, y, -depth, STONE_BLUE)
                island.put(sign * 7, y, -depth, STONE_WHITE if y % 2 else STONE_CYAN)
        island.box(min(sign * 5, sign * 8), max(sign * 5, sign * 8), GROUND, GROUND, -19, -18, STONE_BLUE)
        island.box(min(sign * 4, sign * 5), max(sign * 4, sign * 5), GROUND + 7, GROUND + 8, -19, -18, STONE_BLUE)
        island.prop("Light_Hanging_Lantern", sign * 4, GROUND + 5, -13, SOUTH, materials=["Metal_Blue", "Jewel_Blue"])
    island.box(-8, 8, GROUND + 9, GROUND + 12, -19, -18, STONE_BLUE)
    island.box(-9, 9, GROUND + 13, GROUND + 13, -20, -18, STONE_BLUE)
    island.box(-5, 5, GROUND + 7, GROUND + 7, -16, -16, WOOD_BLACK)
    island.word("START", 0, GROUND + 10, -20, SOUTH)
    island.prop("RaceTimerStart", 0, GROUND, -17, SOUTH, node="raceStart", materials=["Metal_Purple", "Metal_White"])
    island.prop("LogicNetwork_Input_PressurePad_Large", 0, GROUND, -14, SOUTH, materials=ORANGE, node="startPad")
    island.prop("LogicNetwork_Output_Door", 0, GROUND, -12, SOUTH, materials=ORANGE, wiredFrom=["startPad"])
    island.box(0, 0, GROUND + 5, GROUND + 5, -13, -13, WOOD_BROWN)
    island.prop("Bone_Skull_A", 0, GROUND + 6, -13, SOUTH)
    for sign in (-1, 1):
        for y in (GROUND + 5, GROUND + 12):
            for e in (10, 14):
                island.box(min(sign * e, sign * (e + 1)), max(sign * e, sign * (e + 1)), y, y + 2, -17, -17, None)
                island.prop("Window_Metal_2x3x1", sign * e + (1 if sign > 0 else 0), y, -17, SOUTH, materials=["Jewel_Yellow", "Metal_Grey"])


def upper(island):
    u = UPPER
    # The room at the head of the stairs, the east corridor and the north corridor around a solid core
    island.box(-15, 15, u, ROOF - 1, -15, 15, STONE_WHITE)
    island.box(1, 10, u, u + 5, -15, 4, None)
    island.box(11, 15, u, u + 5, -15, 10, None)
    island.box(-9, 15, u, u + 5, 6, 10, None)
    island.box(11, 11, u, u + 5, -8, 4, STONE_WHITE)
    island.box(-2, 2, u, u + 3, 11, 12, None)
    island.box(-2, 2, u, u + 5, 13, 17, None)
    island.box(1, 5, u - 1, u - 1, 0, 4, STONE_WHITE)
    for n in range(0, 5):
        island.prop("Fence_Stone_A", 5, u, n, WEST, materials=["Stone_White"])
    for e, n0, n1 in ((16, -12, -11), (16, -5, -4), (16, 2, 3)):
        island.box(e, e + 1, u + 1, u + 3, n0, n1, None)
        island.prop("Window_Metal_2x3x1", 17, u + 1, n1, WEST, materials=["Jewel_Yellow", "Metal_Grey"])
    for e in (3, 7, 12):
        island.box(e, e + 1, u + 1, u + 3, -17, -16, None)
        island.prop("Window_Metal_2x3x1", e + 1, u + 1, -17, NORTH, materials=["Jewel_Yellow", "Metal_Grey"])
    for n in (6, 9):
        island.box(-17, -10, u + 1, u + 3, n, n + 1, None)
        island.prop("Window_Metal_2x3x1", -11, u + 1, n + (0 if n == 6 else 0) + 1, WEST, materials=["Jewel_Yellow", "Metal_Grey"])
    patches = [(2, 4, -4, -2), (6, 9, -5, -3), (3, 5, -8, -6), (7, 10, -9, -7), (1, 3, -12, -10), (5, 8, -13, -11), (10, 12, -14, -11),
               (12, 13, -9, -6), (14, 15, -7, -4), (12, 14, -3, -1), (13, 15, 1, 3), (12, 13, 4, 6), (10, 11, 8, 10), (8, 9, 6, 7), (13, 14, 8, 9)]
    for e0, e1, n0, n1 in patches:
        for e in range(e0, e1 + 1):
            for n in range(n0, n1 + 1):
                if island.at(e, u, n) is None and island.at(e, u - 1, n) == STONE_WHITE:
                    island.put(e, u - 1, n, HEXAPUS)
    for e, n, yaw in ((15, -8, WEST), (15, -1, WEST), (12, -3, EAST), (8, 6, NORTH), (4, 6, NORTH)):
        island.prop("Hanging_Rough_Banner_A", e, u + 3, n, yaw, materials=["Fabric_Orange", "Fabric_Orange"])
    island.prop("Light_Hanging_Lantern", -5, u + 5, 8, SOUTH, materials=["Metal_Grey", "Jewel_White"])
    island.prop("Gramophone_1x2x1", 13, u, 10, SOUTH, materials=["Metal_Grey", "Metal_White", "Wax_White", "Wood_Brown"])
    island.prop("Rug_Runner_A", 6, u, 8, NORTH, materials=["Fabric_Blue", "Fabric_Yellow", "Fabric_Blue", "Fabric_Yellow"])
    island.prop("Rug_Runner_A", -6, u, 8, NORTH, materials=["Fabric_Blue", "Fabric_Yellow", "Fabric_Blue", "Fabric_Yellow"])
    island.prop("LogicNetwork_Input_PressurePad_Large", 0, u, 9, SOUTH, materials=ORANGE, node="upperPad")
    island.prop("LogicNetwork_Output_Door", 0, u, 11, SOUTH, materials=ORANGE, wiredFrom=["upperPad"])
    for e in (-4, 4):
        island.prop("Sign_Arrow_Wood", e, u + 2, 10, EAST if e < 0 else WEST, materials=["Wood_White", "Wood_White"])


def rotunda(island):
    middle = 21
    cells = [(e, n) for e in range(-9, 10) for n in range(middle - 9, middle + 10)]
    for e, n in cells:
        distance = math.hypot(e, n - middle)
        if distance <= 6.4:
            for y in range(LOW, UPPER + 8):
                if n >= 17 or y < GROUND - 1:
                    island.put(e, y, n, None)
            if island.at(e, LOW - 1, n) is None:
                island.box(e, e, LOW - 3, LOW - 1, n, n, ROCK_BROWN)
            island.put(e, LOW - 1, n, GLASS_GREEN if n < middle else STONE_WHITE)
            if n > 17:
                island.put(e, UPPER + 8, n, GLASS_GREEN)
        elif distance <= 7.4 and n > 17:
            quarter = GLASS_RED if e > 2 else GLASS_CYAN if e < -3 else GLASS_ORANGE
            for y in range(LOW - 3, UPPER):
                island.put(e, y, n, quarter if y >= LOW else ROCK_BROWN)
            for y in (LOW, UPPER):
                island.put(e, y, n, None)
                island.band(e, y, n, EAST if abs(e) > abs(n - middle) else SOUTH)
            island.put(e, UPPER + 8, n, GLASS_GREEN)
    # Glass platforms that go round the drop, three blocks lower each time
    platforms = (GLASS_ORANGE, GLASS_CYAN, GLASS_GREEN, GLASS_RED)
    for index in range(8):
        angle = math.radians(-90 + 65 * index)
        e, n = round(3.6 * math.cos(angle)), round(3.6 * math.sin(angle)) + middle
        y = UPPER - 1 - 3 * index
        for a in range(-1, 2):
            for b in range(-1, 2):
                if math.hypot(e + a, n + b - middle) <= 6.4:
                    island.put(e + a, y, n + b, platforms[index % 4])
        if index in (2, 4, 6):
            island.prop("Light_LampPost_A", e, y + 1, n, materials=["Metal_Red", "Wood_Red", "Jewel_White"])
    island.box(-2, 2, UPPER - 1, UPPER - 1, 13, 17, GLASS_ORANGE)


def lower(island):
    low = LOW
    island.box(-10, 10, low - 3, GROUND - 2, -48, 14, ROCK_BROWN)

    # Lava room
    island.box(-8, 8, low - 1, low - 1, 2, 14, STONE_WHITE)
    island.box(-8, 8, low, low + 6, 2, 14, None)
    island.shell(-9, 9, low - 1, low + 6, 1, 15, STONE_WHITE)
    island.box(-3, 3, low, low + 4, 15, 16, None)
    island.box(-3, 3, low - 1, low - 1, 15, 16, GLASS_GREEN)
    for e in range(-8, 9):
        for n in range(2, 15):
            if n >= 11 and (e + n // 3) % 3 == 0:
                island.put(e, low - 1, n, WOOD_BLACK)
    island.box(-8, 8, low - 2, low - 2, 2, 10, MAGMA)
    island.box(-8, 8, low - 1, low - 1, 2, 10, None)
    for e0, e1, n0, n1 in ((-2, 0, 8, 10), (-1, 1, 5, 6), (3, 5, 7, 8), (4, 6, 4, 5), (-5, -4, 6, 8), (0, 2, 2, 3), (-6, -4, 3, 4)):
        island.box(e0, e1, low - 1, low - 1, n0, n1, STONE_WHITE)
    for e, n in ((5, 8), (6, 4), (-5, 7)):
        island.put(e, low, n, GLOWING_CRYSTAL)
    for e, n, yaw in ((-8, 13, EAST), (8, 13, WEST), (-8, 5, EAST), (8, 5, WEST), (-4, 14, SOUTH), (4, 14, SOUTH)):
        island.prop("Light_Brazier_Wall_A", e, low + 3, n, yaw)

    # Cave
    for e in range(-9, 10):
        for n in range(-9, 2):
            edge = 8.3 + math.sin(n * 1.3) - (0 if e > 0 else .8)
            if abs(e) > edge:
                continue
            island.put(e, low - 1, n, GRASS_RED if e > 2 and math.sin(e * 1.7 + n) > -.3 else STONE_BROWN)
            top = low + 4 + round(.8 * math.sin(e * .9) + .7 * math.cos(n * 1.1))
            island.box(e, e, low, top, n, n, None)
    island.box(-3, 3, low, low + 4, 0, 1, None)
    island.box(-3, 3, low - 1, low - 1, 0, 1, STONE_WHITE)
    for e0, e1, height, n0, n1 in ((4, 5, 0, -7, -5), (6, 8, 1, -8, -4), (5, 8, 0, -2, 0), (-8, -7, 1, -6, -3)):
        island.box(e0, e1, low, low + height, n0, n1, ROCK_BROWN)
        island.box(e0, e1, low + height, low + height, n0, n1, GRASS_RED)
    for e, y, n in ((-8, 2, -1), (-8, 3, -1), (-7, 3, 0), (8, 3, -2), (7, 3, -9), (-6, 3, -8), (2, 5, -4), (3, 5, -4)):
        island.put(e, low + y, n, GLOWING_CRYSTAL)
    for e, y, n in ((-8, 2, -7), (-8, 3, -7), (-7, 3, -8), (-8, 1, -8), (-7, 2, -9)):
        island.put(e, low + y, n, GLOWING_MUSHROOM)
    for e, n in ((-5, -8), (-6, -6), (6, 0)):
        if island.at(e, low, n) is None:
            island.prop("Mushroom_Cave_A", e, low, n, materials=["Food_Red"])
    for e, y, n in ((4, 1, -6), (3, 0, -9), (-3, 0, -9), (6, 1, -1)):
        island.prop("Light_Lantern_Stone_A", e, low + y, n, materials=["Metal_Black", "Metal_Black", "Jewel_White"])
    for e, y, n in ((3, 0, -5), (3, 0, -2), (-5, 0, -2), (5, 1, -7)):
        island.prop("Barrel_A", e, low + y, n, 45 if e == -5 else 0)

    # Corridor under the plaza
    island.shell(-4, 4, low - 1, low + 5, -48, -9, STONE_WHITE)
    island.box(-3, 3, low, low + 4, -37, -9, None)
    island.box(-3, 3, low - 1, low - 1, -48, -9, STONE_WHITE)
    island.box(-3, 3, low + 5, low + 5, -37, -9, STONE_WHITE)
    island.box(-3, 3, low, low + 4, -29, -28, STONE_WHITE)
    island.box(-2, 2, low, low + 3, -29, -28, None)
    island.prop("LogicNetwork_Input_PressurePad_Large", 0, low, -26, SOUTH, materials=ORANGE, node="lowerPad")
    island.prop("LogicNetwork_Output_Door", 0, low, -28, SOUTH, materials=ORANGE, wiredFrom=["lowerPad"])
    island.prop("Sign_Arrow_Wood", -3, low + 2, -25, EAST, materials=["Wood_White", "Wood_White"])
    for e, n, yaw in ((-3, -20, EAST), (3, -20, WEST), (3, -33, WEST), (-3, -12, EAST)):
        island.prop("Light_Brazier_Wall_A", e, low + 3, n, yaw)


def finish(island):
    g = GROUND
    island.box(-9, 9, g - 1, g - 1, -51, -35, STONE_WHITE)
    for inset in (0, 1):
        island.shell(-9 + inset, 9 - inset, g, g + 9, -51 + inset, -35 - inset, STONE_WHITE)
    island.box(-7, 7, g, g + 8, -49, -37, None)
    island.box(-11, 11, g + 10, g + 10, -53, -33, WOOD_BLACK)
    for step in range(4):
        island.box(-10 + 2 * step, 10 - 2 * step, g + 11 + step, g + 11 + step, -52 + 2 * step, -34 - 2 * step, (STONE_GREY, STONE_BROWN)[step % 2])
    island.box(-7, 7, g + 9, g + 9, -49, -37, WOOD_BROWN)

    # The stairs come up through the floor and end at the south wall
    island.box(-2, 2, LOW, g + 1, -47, -38, None)
    island.stairs([[(e, -38 - row) for e in range(-2, 3)] for row in range(9)], LOW, NORTH)
    for n in range(-46, -40):
        for e in (-3, 3):
            island.band(e, g, n, EAST)

    island.box(-2, 2, g, g + 3, -36, -35, None)
    island.box(-7, 7, g, g + 4, -38, -38, None)
    island.prop("LogicNetwork_Output_Door", 0, g, -36, NORTH, materials=ORANGE, wiredFrom=["finishPad"])
    island.box(-3, 3, g, g, -38, -37, None)
    island.box(-2, 2, g - 1, g - 1, -39, -37, STONE_WHITE)
    for e in range(-3, 4):
        island.band(e, g, -40, SOUTH)
    island.prop("LogicNetwork_Input_PressurePad_Large", 0, g, -38, NORTH, materials=ORANGE, node="finishPad")
    island.prop("RaceTimerEnd", 0, g, -34, NORTH, node="raceEnd", materials=["Stone_Blue", "Stone_Blue"])
    island.word("END", 0, g + 6, -34, NORTH)
    for sign in (-1, 1):
        for y in range(g, g + 7):
            island.put(sign * 5, y, -34, STONE_BLUE)
            island.put(sign * 6, y, -34, STONE_WHITE if y % 2 else STONE_CYAN)
        island.prop("Hanging_Rough_Banner_A", sign * 5, g + 3, -37, SOUTH, materials=["Fabric_Orange", "Fabric_Orange"])
        island.prop("Hanging_Rough_Banner_A", sign * 5, g + 4, -49, NORTH, materials=["Fabric_Orange", "Fabric_Orange"])
        island.prop("Light_Brazier_Wall_A", sign * 7, g + 4, -43, WEST if sign > 0 else EAST)
        for n in (-41, -47):
            island.box(min(sign * 8, sign * 9), max(sign * 8, sign * 9), g + 2, g + 4, n, n + 1, None)
            island.prop("Window_Metal_2x3x1", sign * 9, g + 2, n + (1 if sign > 0 else 0), WEST if sign > 0 else EAST, materials=["Jewel_Yellow", "Metal_Grey"])


def mosaic(island, e, n):
    y = GROUND - 1
    for a in range(-1, 2):
        for b in range(-1, 2):
            island.put(e + a, y, n + b, STONE_YELLOW if a == b == 0 else STONE_WHITE)


def plaza(island):
    y = GROUND - 1
    island.box(-14, 14, y, y, -34, -18, STONE_BROWN)
    for a in range(-4, 5):
        for b in range(-4, 5):
            reach = abs(a) + abs(b)
            if max(abs(a), abs(b)) <= 4 and not (abs(a) >= 3 and abs(b) >= 3):
                rim = max(abs(a), abs(b)) == 4 or (abs(a) == 3 and abs(b) == 2) or (abs(a) == 2 and abs(b) == 3)
                island.put(a, y, -26 + b, STONE_WHITE if rim else STONE_YELLOW)
            elif reach == 6:
                island.put(a, y, -26 + b, STONE_CYAN)
    for e in (-10, 10):
        for n in (-30, -26, -22):
            mosaic(island, e, n)
    for e in (-6, 6):
        for n in (-31, -21):
            mosaic(island, e, n)
    island.box(-1, 1, y, y, -21, -20, STONE_WHITE)
    island.box(-1, 1, y, y, -33, -32, STONE_WHITE)

    for n in range(-34, -17):
        for e, yaw in ((-14, WEST), (14, EAST)):
            if e == 14 and -28 <= n <= -25:
                continue
            island.prop("Fence_Stone_A", e, GROUND, n, yaw, materials=["Stone_White"])
    island.prop("Leaderboard", -12, GROUND, -26, EAST, materials=["Wood_Brown", "Wood_Brown", "Fabric_White", "Metal_Grey"])
    for e, yaw in ((-8, EAST), (8, WEST)):
        island.prop("Crafting_Device", e, GROUND, -23, yaw, materials=["Metal_Grey", "Metal_Orange", "Metal_Grey"])
    for e in (-12, 12):
        for n, size in ((-20, 0), (-32, 0)):
            island.box(e - 1, e + 1, GROUND, GROUND, n - 1, n + 1, STONE_BLUE)
            island.put(e, GROUND, n, DIRT)
            for a, b in ((-1, 0), (1, 0), (0, -1), (0, 1)):
                island.put(e + a, GROUND, n + b, GRASS_RED)
                island.prop("Shrub_Large_Flower_A", e + a, GROUND + 1, n + b, materials=["Plant_Green", "Plant_Blue", "Plant_Blue"])
            island.prop("Tree", e, GROUND + 1, n, treeType="ForestTree", seed=11 + e + n, materials=["Wood_Brown", "Plant_Red"])
    island.prop("Airship_Dock", 15, GROUND, -26, EAST)
    island.prop("Airship", 19, GROUND, -26, WEST, tags=["Moored"])
    island.prop("Player", 5, GROUND, -27, WEST)


def nature(island, depth):
    for (e, n), d in depth.items():
        if island.at(e, GROUND, n) is not None or island.at(e, GROUND - 1, n) != GRASS_RED or d < 1:
            continue
        roll = island.random.random()
        if roll < .1:
            island.prop("Shrub_Large_Flower_A", e, GROUND, n, materials=["Plant_Green", "Plant_Red", "Plant_Red"])
        elif d == 3 and roll < .16 and n < -36:
            island.prop("Tree", e, GROUND, n, treeType="ForestTree", seed=abs(e * 31 + n), materials=["Wood_Brown", "Plant_Red"])
    for e, n in ((-12, -40), (12, -44), (-13, -47)):
        island.prop("Forest_Sheep", e, GROUND, n)


def islets(island):
    for e, n, top, height in ((-24, 44, GROUND + 2, 26), (2, 58, GROUND + 10, 30), (26, 43, GROUND + 4, 24)):
        for a in range(-7, 8):
            for b in range(-7, 8):
                distance = math.hypot(a, b)
                if distance > 6.8:
                    continue
                bottom = top - 3 - int((6.8 - distance) * 1.6 + 1.2 * math.sin(a * 1.9) + math.cos(b * 2.3))
                island.box(e + a, e + a, bottom, top - 1, n + b, n + b, GRASS_RED)
                island.box(e + a, e + a, bottom, top - 2, n + b, n + b, ROCK_BROWN)
                if 4.6 < distance <= 5.6:
                    island.box(e + a, e + a, top, top + height, n + b, n + b, STONE_WHITE)
                    for level in (top + 6, top + 14, top + 22):
                        if level < top + height and (a == 0 or b == 0):
                            island.box(e + a, e + a, level, level + 2, n + b, n + b, None)
                elif distance <= 4.6:
                    island.put(e + a, top + height - 3, n + b, STONE_WHITE)
                if 5.6 < distance <= 6.6:
                    island.put(e + a, top + height - 2, n + b, STONE_BLUE)
                    island.put(e + a, top + height - 1, n + b, STONE_BLUE)
                    if (a + b) % 2 == 0:
                        island.put(e + a, top + height, n + b, STONE_BLUE)


def build():
    island = Island()
    depth = land(island)
    keep(island)
    lower(island)
    upper(island)
    start(island)
    rotunda(island)
    finish(island)
    plaza(island)
    islets(island)
    nature(island, depth)
    island.entities.append({"name": "SeaLevel", "x": 0, "y": 0, "z": 0, "seaLevel": SEA, "seaFloorLevel": 0})
    return island


def main():
    island = build()
    data = {"mapSizeChunks": dict(zip("xyz", CHUNKS)), "biomeName": "Forest", "palette": "BiomePalette_Forest_Red",
            "voxels": [{"x": x, "y": y, "z": z, "block": b, "meta": 0} for (x, y, z), b in sorted(island.blocks.items())],
            "entities": island.entities}
    with open(OUT, "wb") as raw, gzip.GzipFile(fileobj=raw, mode="wb", mtime=0, filename="") as f:
        f.write(json.dumps(data, separators=(",", ":")).encode("utf-8"))
    print(len(island.blocks), "blocks", len(island.entities), "entities", os.path.getsize(OUT) // 1024, "KB")


if __name__ == "__main__":
    main()
