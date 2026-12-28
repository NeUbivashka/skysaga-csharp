import json
import math
import os
import random
import re

from targets import GAME

OUT = os.path.join(GAME, "Data", "AdventureBuildings.json")
AIR, WALL, TRIM, WOOD, WOOD_2, BARK, LEAVES, GLASS, PATH, METAL = "Air", "Stone_1", "Stone_2", "Wood_1", "Wood_2", "Biome_1", "Biome_2", "Glass", "Path", "Metal_1"
IRON = "67"
SIDES = [(1, 0), (-1, 0), (0, 1), (0, -1)]
EAST, WEST, SOUTH, NORTH = 90, 270, 0, 180


def device_cells():
    cells = {}
    with open(os.path.join(GAME, "Data", "Devices.txt"), encoding="utf-8-sig") as f:
        for line in f:
            parts = line.split()
            if len(parts) >= 8 and ";" in parts[-1] or len(parts) >= 8 and re.fullmatch(r"-?\d+,-?\d+,-?\d+", parts[-1]):
                cells[parts[0]] = [tuple(map(int, cell.split(","))) for cell in parts[-1].split(";")]
    return cells


CELLS = device_cells()


def turned(cell, yaw):
    x, y, z = cell
    for _ in range(int(yaw) // 90 % 4):
        x, z = z, -x
    return x, y, z


def anchor(name, x, z, yaw):
    """The server turns a device about the middle of its cells, so an even width moves the first cell by one block on two of the four sides."""
    cells = CELLS.get(name) or [(0, 0, 0)]
    even = [(max(c[axis] for c in cells) - min(c[axis] for c in cells)) % 2 == 1 for axis in (0, 2)]
    turn = int(yaw) // 90 % 4
    if turn % 2:
        even.reverse()
    return x + (even[0] and turn in (2, 3)), z + (even[1] and turn in (1, 2))


class Building:
    """x and z from the middle, y 0 is the first block above the ground, y -1 the ground itself."""

    def __init__(self, name, radius_x, radius_z):
        self.name, self.radius = name, (radius_x, radius_z)
        self.blocks, self.props, self.ivy = {}, [], []
        self.spots = {"Chests": [], "Npcs": [], "Creatures": [], "Bosses": [], "PropSpots": []}
        self.nested, self.entrances = {}, {}

    def put(self, x, y, z, block):
        assert abs(x) <= self.radius[0] and abs(z) <= self.radius[1], (self.name, x, y, z)
        if block is None:
            self.blocks.pop((x, y, z), None)
        else:
            self.blocks[x, y, z] = block

    def box(self, x0, x1, y0, y1, z0, z1, block):
        for x in range(x0, x1 + 1):
            for y in range(y0, y1 + 1):
                for z in range(z0, z1 + 1):
                    self.put(x, y, z, block)

    def shell(self, x0, x1, y0, y1, z0, z1, block):
        for a, b, c, d in ((x0, x1, z0, z0), (x0, x1, z1, z1), (x0, x0, z0, z1), (x1, x1, z0, z1)):
            self.box(a, b, y0, y1, c, d, block)

    def gable(self, x0, x1, eave, z0, z1, roof, fill, inset=1):
        half = (z1 - z0 + 2) // 2
        for step in range(half):
            a, b, y = z0 + step, z1 - step, eave + step
            for z in {a, b}:
                self.box(x0, x1, y, y, z, z, roof)
            if a + 1 <= b - 1:
                for x in (x0 + inset, x1 - inset):
                    self.box(x, x, y, y, a + 1, b - 1, fill)
        return eave + half - 1

    def prop(self, name, x, y, z, yaw=0, materials=None):
        self.props.append((name, x, y, z, yaw, materials))

    def door(self, name, x, y, z, yaw):
        for cell in CELLS[name]:
            dx, dy, dz = turned(cell, yaw)
            self.put(x + dx, y + dy, z + dz, None)
        self.prop(name, x, y, z, yaw)

    def spot(self, kind, *places):
        self.spots[kind] += [list(place) for place in places]

    def grow_ivy(self, count, size, seed, blocks=(BARK,), above=1):
        rng = random.Random(seed)
        walls = [(x, y, z, side) for (x, y, z), block in sorted(self.blocks.items()) if block in blocks and y >= above
                 for side, (dx, dz) in enumerate(SIDES) if (x + dx, y, z + dz) not in self.blocks]
        used = set()
        for _ in range(count):
            x, y, z, side = rng.choice(walls)
            dx, dz = SIDES[side]
            steps = [(0, 1, 0), (0, -1, 0)] + ([(0, 0, 1), (0, 0, -1)] if dx else [(1, 0, 0), (-1, 0, 0)])
            parts, edge = [], [(x, y, z)]
            while edge and len(parts) < size:
                block = edge.pop(rng.randrange(len(edge)))
                if self.blocks.get(block) not in blocks or (block[0] + dx, block[1], block[2] + dz) in self.blocks or (block, side) in used or block[1] < above:
                    continue
                used.add((block, side))
                parts.append(block)
                edge += [(block[0] + a, block[1] + b, block[2] + c) for a, b, c in steps]
            if len(parts) >= 3:
                self.ivy.append({"Side": side, "Cells": [list(part) for part in parts]})

    def check(self):
        taken = {}
        for name, x, y, z, yaw, _ in self.props:
            for cell in CELLS.get(name, [(0, 0, 0)]):
                dx, dy, dz = turned(cell, yaw)
                at = (x + dx, y + dy, z + dz)
                if name.startswith("Rug_") and dy < 0:
                    continue
                block = self.blocks.get(at, AIR)
                if block != AIR:
                    print(f"  {self.name}: {name} at {(x, y, z)} inside {block} {at}")
                if name.startswith("Rug_"):
                    continue
                if at in taken:
                    print(f"  {self.name}: {name} at {(x, y, z)} meets {taken[at]} {at}")
                if at[1] < 0 and block != AIR:
                    print(f"  {self.name}: {name} at {(x, y, z)} is in the ground")
                taken[at] = name
        for kind, places in self.spots.items():
            for x, y, z, *_ in places:
                for up in range(2):
                    if self.blocks.get((x, y + up, z), AIR) != AIR or (x, y + up, z) in taken:
                        print(f"  {self.name}: {kind} {(x, y, z)} is blocked by {taken.get((x, y + up, z)) or self.blocks.get((x, y + up, z))}")
                if y > 0 and self.blocks.get((x, y - 1, z), AIR) == AIR:
                    print(f"  {self.name}: {kind} {(x, y, z)} hangs in the air")

    def data(self):
        self.check()
        runs = {}
        for (x, y, z), block in sorted(self.blocks.items(), key=lambda e: (e[1], e[0][1], e[0][2], e[0][0])):
            row = runs.setdefault(block, [])
            if row and row[-1][1:] == [x - 1, y, z]:
                row[-1][1] = x
            else:
                row.append([x, x, y, z])
        return {
            "RadiusX": self.radius[0], "RadiusZ": self.radius[1], "Height": max(y for _, y, _ in self.blocks) + 1,
            "Blocks": {block: [value for run in row for value in run] for block, row in runs.items()},
            "Props": [{"Name": n, "X": anchor(n, x, z, yaw)[0], "Y": y, "Z": anchor(n, x, z, yaw)[1], "Yaw": yaw, **({"Materials": m} if m else {})} for n, x, y, z, yaw, m in self.props],
            "Ivy": self.ivy, **self.spots, "Nested": self.nested, "Entrances": self.entrances, "Depth": max(0, -min(y for _, y, _ in self.blocks) - 1),
        }


def woodcutter_hut():
    """TdIvzz5E_m4 28:32: plank walls, a stepped roof of stone tiles, a porch in the corner with logs and water, a chimney wide enough to climb."""
    b = Building("FeatureGroup_Secondary_WoodcutterHut", 12, 10)
    b.box(-9, 9, -1, -1, -5, 5, WOOD)
    b.shell(-9, 9, 0, 4, -5, 5, WOOD)
    b.box(3, 9, 0, 4, 1, 5, None)
    b.box(3, 9, 0, 4, 1, 1, WOOD)
    b.box(3, 3, 0, 4, 1, 5, WOOD)
    for x, z in ((9, 5), (-9, -5), (-9, 5), (9, -5), (3, 5)):
        b.box(x, x, 0, 4, z, z, BARK)
    b.box(4, 9, 4, 4, 5, 5, WOOD)
    b.box(9, 9, 4, 4, 2, 5, WOOD)
    for x in (-5, -1, 3, 7):
        b.box(x, x, 4, 4, -4, 4 if x < 3 else 0, WOOD)
    b.gable(-10, 10, 4, -7, 7, WALL, WOOD)
    b.box(-9, -6, -1, -1, -2, 1, WALL)
    b.box(-9, -6, 0, 13, -2, 1, WALL)
    b.box(-8, -7, 0, 13, -1, 0, None)
    b.box(-6, -6, 0, 1, -1, 0, None)
    b.prop("Camp_Fire", -7, 0, 0)
    b.door("Door_Single_A", 6, 0, 1, SOUTH)
    for x in (-3, 1):
        b.door("Window_Shutter_B", x, 1, 5, SOUTH)
        b.door("Window_Shutter_B", x, 1, -5, NORTH)
    b.prop("Light_Lantern_Wall", 4, 2, 2, SOUTH)
    b.prop("Table_1x2_A", -1, 0, -3)
    b.prop("Chair_A", -3, 0, -3, EAST)
    b.prop("Chair_A", 1, 0, -3, WEST)
    b.prop("Bench_A", -2, 0, 4, NORTH)
    b.prop("Barrel_A", 8, 0, -4)
    b.prop("Crate_A", 7, 0, -4)
    b.prop("Bed_Rustic_A", 5, 0, -3)
    b.prop("Log_Pile_A", 8, 0, 4)
    b.prop("Trough_A", 11, 0, 3, EAST)
    b.prop("Tree_Stump_A", 6, 0, 8)
    b.prop("Log_Pile_A", 8, 0, 3)
    b.spot("Chests", (1, 0, 3, NORTH))
    b.spot("Creatures", (-1, 0, 0), (3, 0, -1), (6, 0, 6), (-3, 0, 8), (10, 0, 7), (0, 0, 8))
    b.spot("Npcs", (0, 0, 8))
    return b


def tavern_inn():
    """TdIvzz5E_m4 20:02 to 21:44, LTgUMEXfm8E 17:26 to 19:05: a white upper floor on posts over an open front, a hall two floors high with a bar, runners, flags and chandeliers."""
    b = Building("FeatureGroup_Secondary_Tavern_Inn", 18, 14)
    x0, x1, z0, z1, front = -14, 14, -11, 5, 10
    b.box(x0, x1, -1, -1, z0, z1, WALL)
    b.box(x0, x1, -1, -1, z1 + 1, front, WOOD)
    b.shell(x0, x1, 0, 6, z0, z1, TRIM)
    for x in range(x0, x1 + 1, 7):
        for z in (z0, z1, front):
            b.box(x, x, 0, 6, z, z, WOOD)
    for x in (x0, x1):
        b.box(x, x, 0, 6, -3, -3, WOOD)
        b.box(x, x, 6, 6, z0, front, WOOD)
    for z in (z0, z1):
        b.box(x0, x1, 6, 6, z, z, WOOD)
    b.box(x0 - 1, x1 + 1, 7, 7, z0 - 1, front + 1, WOOD)
    b.box(-8, 8, 7, 7, -7, 1, None)
    b.shell(x0 - 1, x1 + 1, 8, 13, z0 - 1, front + 1, TRIM)
    for x in range(x0 - 1, x1 + 2, 6):
        for z in (z0 - 1, front + 1):
            b.box(x, x, 8, 13, z, z, WOOD)
    for z in (z0 - 1, -5, 1, 6, front + 1):
        for x in (x0 - 1, x1 + 1):
            b.box(x, x, 8, 13, z, z, WOOD)
    b.shell(x0 - 1, x1 + 1, 13, 13, z0 - 1, front + 1, WOOD)
    ridge = b.gable(x0 - 2, x1 + 2, 14, z0 - 2, front + 2, WOOD, TRIM)
    b.box(x0 - 1, x1 + 1, 8, 13, 5, 5, WOOD)
    for x in range(-12, 13, 6):
        for z, yaw in ((front + 1, SOUTH), (z0 - 1, NORTH)):
            b.door("Window_Metal_2x3x1", x + (0 if yaw == SOUTH else -1), 9, z, yaw)
    for z, yaw, x in ((-2, WEST, x0 - 1), (8, WEST, x0 - 1), (-8, EAST, x1 + 1), (-2, EAST, x1 + 1), (8, EAST, x1 + 1)):
        b.door("Window_Metal_2x3x1", x, 9, z, yaw)
    for x in (-13, 1, 8):
        b.door("Window_Metal_2x3x1", x + 1, 2, z1, SOUTH)
    b.door("Door_Tudor_Double", -4, 0, z1, SOUTH)
    b.box(x0, x0, 0, 3, -8, -7, None)
    b.box(x0 - 4, x0 - 1, -1, -1, -10, -5, WALL)
    for z in (-10, -5):
        b.box(x0 - 4, x0 - 4, 0, 6, z, z, WOOD)
    b.box(x0 - 4, x0 - 1, 7, 7, -10, -5, WOOD)
    b.shell(x0 - 4, x0 - 1, 8, 12, -10, -5, TRIM)
    b.box(x0 - 3, x0 - 1, 8, 12, -9, -6, None)
    for z in (-10, -5):
        b.box(x0 - 4, x0 - 4, 8, 12, z, z, WOOD)
    b.box(x0 - 4, x0 - 1, 13, 13, -10, -5, WOOD)
    b.door("Window_Metal_2x3x1", x0 - 4, 9, -8, WEST)
    for z in (-9, -6):
        b.prop("Light_Lantern_Wall", x0 - 1, 3, z, WEST)
    for x in (-11, 4, 11):
        b.box(x, x, 0, 1, 8, 8, WALL)
        b.prop("Light_Brazier_A", x, 2, 8)
    for x in (-14, -7, 0, 7, 14):
        b.prop("Light_Lantern_Wall", x, 3, front + 1, SOUTH)
    b.prop("Bench_Tudor", -9, 0, 6)
    b.prop("Bench_Tudor", 8, 0, 6)
    b.prop("Barrel_A", 12, 0, 6)
    b.prop("Barrel_A", 13, 0, 6)
    b.prop("Crate_A", 13, 1, 6)

    for x0b, x1b in ((-8, -1), (4, 11)):
        b.box(x0b, x1b, 0, 0, -8, -8, WOOD)
    for x in (-8, -1, 4, 11):
        b.box(x, x, 0, 1, -8, -8, WOOD)
        b.prop("Light_Brazier_A", x, 2, -8)
    for x in (-7, -4, 5, 8):
        b.prop("Barrel_With_Tap", x, 0, -10)
        b.prop("Barrel_A", x + 1, 0, -10)
        b.prop("Shelf_A", x + 1, 2, -10)
        b.prop("Tableware_Metal", x + 1, 1, -8)
    for x in (-6, 6):
        b.prop("Bench_Tudor", x, 0, -7, NORTH)
    b.door("Door_Double_A", 1, 0, z0, NORTH)
    for x in (-1, 3):
        b.prop("Light_Lantern_Wall", x, 3, -10, SOUTH)
    for x in (-9, 9):
        for z in (-8, 2):
            b.box(x, x, 0, 6, z + (2 if z < 0 else 0), z + (2 if z < 0 else 0), WOOD)
    for x in (-5, 5):
        b.prop("Table_Tudor_2x2", x, 0, 0)
        for dz, yaw in ((-2, SOUTH), (1, NORTH)):
            b.prop("Bench_Tudor", x, 0, dz, yaw)
    b.prop("Table_Tudor_1x2", 11, 0, 1)
    b.prop("Chair_Tudor", 9, 0, 1, EAST)
    b.prop("Chair_Tudor", 12, 0, 1, WEST)
    b.prop("Light_Candle_Cluster_A", 11, 1, 1)
    for x in range(-6, 8, 3):
        b.prop("Rug_Runner_A", x, 0, -5)
        b.prop("Rug_Runner_A", x, 0, 3)
    for z in (-4, 2):
        b.prop("Rug_Large_A", 0, 0, z + (1 if z < 0 else -1))
    for x in (-4, 4):
        b.box(x, x, 13, 13, -7, 1, WOOD)
        b.prop("Light_Hanging_Chandelier_3x3x3", x, 12, -3)
    for x in range(-7, 8, 2):
        b.prop("Hanging_Bunting_Tudor_Flag", x, 6, 2, NORTH)
        b.prop("Hanging_Bunting_Tudor_Flag", x, 6, -8 if abs(x) > 6 else -7, SOUTH)
    for z, yaw in ((4, NORTH),):
        for x in (-6, 6):
            b.prop("Light_Lantern_Wall", x, 3, z, yaw)

    for step in range(8):
        b.box(-13, -12, step, step, 3 - step, 3 - step, WOOD)
    b.box(-13, -12, 7, 7, -4, 3, None)
    for z in range(-7, 2):
        for x in (-9, 9):
            b.prop("Fence_Panel_A", x, 8, z, EAST)
    for x in range(-9, 10):
        b.prop("Fence_Panel_A", x, 8, -8)
        b.prop("Fence_Panel_A", x, 8, 2)
    for x in (-10, -4, 3, 9):
        b.door("Door_Single_A", x, 8, 5, SOUTH)
        b.prop("Bed_Tudor", x, 8, 9, NORTH)
        b.prop("Light_Lantern_Wall", x + 1, 10, 4, NORTH)
    for x in (-7, 0, 6):
        b.box(x, x, 8, 13, 6, front, WOOD)
    for x in (-6, -3):
        b.prop("Wardrobe_Tudor", x, 8, -11)
    b.prop("Shelf_A", 4, 10, -11)
    b.prop("Table_Tudor_1x2", 5, 8, -11)
    b.prop("Pot_Cauldron_A", 7, 8, -11)
    b.spot("Chests", (1, 8, -10, SOUTH))
    b.spot("Creatures", (-2, 0, -3), (2, 0, -4), (6, 0, -5), (-7, 0, -4), (0, 0, 2), (-10, 0, -8))
    b.spot("Npcs", (0, 0, 12))
    return b


def tree_stump():
    """TdIvzz5E_m4 29:17 to 31:00: bark planks of different height, wide roots, ivy, a hollow inside with a campfire and the way down to the lair."""
    b = Building("FeatureGroup_Secondary_Tree_Stump", 24, 24)
    rng = random.Random(731)
    tall = {}
    for x in range(-22, 23):
        for z in range(-22, 23):
            angle = math.atan2(z, x)
            reach = 20.5 + 1.3 * math.sin(angle * 5) + 0.9 * math.sin(angle * 3 + 1)
            distance = math.hypot(x, z)
            if distance > reach:
                continue
            key = (int(angle * 60 / (2 * math.pi)), int(distance / 2.6))
            jag = tall.setdefault(key, rng.randint(-2, 2))
            rise = 25 * min(1.0, max(0.0, (reach - distance) / 13.5)) ** 0.92
            top = int(round(rise + jag * (0.5 if distance > 17 else 1.0)))
            if distance < 5:
                top = 19 + jag // 2
            for y in range(-1, max(top, 1)):
                hollow = math.hypot(distance, max(0, y - 2) * 1.35) < 11.5
                if not (hollow and 0 <= y <= 9):
                    b.put(x, y, z, BARK)
    for z in range(9, 24):
        for x in range(-2, 3):
            for y in range(0, 5 if abs(x) < 2 else 4):
                b.put(x, y, z, None)
    for turn, bend, length in ((0.4, 0.5, 9), (1.15, -0.5, 8), (2.2, 0.6, 9), (3.0, -0.6, 8), (3.9, 0.5, 9), (4.8, -0.4, 8), (5.6, 0.5, 9)):
        angle, x, z = turn, 14.5 * math.cos(turn), 14.5 * math.sin(turn)
        for step in range(length * 2):
            y = int(round(4.5 * math.cos(step / (length * 2) * math.pi / 2)))
            for dx in (0, 1):
                for dz in (0, 1):
                    at = int(round(x)) + dx, int(round(z)) + dz
                    if max(map(abs, at)) <= 23 and not (abs(at[0]) < 4 and at[1] > 8):
                        b.put(at[0], y, at[1], BARK)
                        b.put(at[0], max(y - 1, -1), at[1], BARK)
            angle += bend / length / 2
            x, z = x + 0.55 * math.cos(angle), z + 0.55 * math.sin(angle)
    for x in (-8, 8):
        b.box(x, x, 0, 8, -3, -3, WOOD)
    b.prop("Camp_Fire", 6, 0, 6)
    b.prop("Bone_Pile_A", -6, 0, 6)
    b.prop("Bone_Ribs_A", -4, 0, -8)
    b.prop("Mushroom_Field_A", 7, 0, -6)
    b.prop("Mushroom_Field_B", -8, 0, 4)
    b.spot("Npcs", (5, 0, 23))
    b.spot("Creatures", (0, 0, 8), (-6, 0, -5), (5, 0, -6))
    b.entrances["Connecting_Room_Lair_Top"] = [0, 0, 0, 1, 0]
    b.grow_ivy(70, 45, 7)
    return b


TITAN = "45"
TITAN_LAMP = ["Stone_Black", "Stone_Black", "Jewel_Blue"]
TITAN_WINDOW = ["Jewel_Blue", "Stone_Black"]


def titan_ruins_3():
    """QaYzwKY9kVE 0:32 to 1:22 and 4:34 to 5:16: a black monolith sunk into a grass hill; inside one long hall with blue lamps, slits, ivy and the shaft to the excavation."""
    b = Building("FeatureGroup_Overground_Titan_Ruins_3", 22, 26)
    rng = random.Random(303)
    for x in range(-20, 21):
        for z in range(-24, 25):
            edge = max((abs(x) - 9) / 11, (abs(z) - 17) / 7, 0)
            if edge >= 1:
                continue
            top = int(round((1 - edge) * 6)) + (1 if rng.random() < 0.15 else 0)
            stone = rng.random() < 0.18
            for y in range(0, top):
                b.put(x, y, z, TITAN if stone else "ExposedTopLayer" if y == top - 1 else "TopLayer")
    for y in range(0, 34):
        inset = y // 12
        x1, z1 = 9 - inset, 18 - inset
        for x in range(-x1, x1 + 1):
            for z in range(-z1, z1 + 1):
                wall = abs(x) > x1 - 3 or abs(z) > z1 - 3
                broken = y > 24 + 4 * math.sin(x * 0.7) + 5 * math.cos(z * 0.45)
                if (wall or y == 0 or y in (19, 20)) and not broken:
                    b.put(x, y, z, TITAN)
    b.box(-6, 6, 0, 2, -15, 15, TITAN)
    b.box(-6, 6, 3, 18, -15, 15, None)
    for z in (-10, -9, -3, -2, 4, 5, 11, 12):
        for x in (-6, 6):
            b.box(x, x, 3, 18, z, z, TITAN)
    b.box(-2, 2, 14, 20, -4, 0, None)
    b.box(-1, 1, 3, 11, 13, 19, None)
    b.box(-3, -2, 3, 12, 16, 19, TITAN)
    b.box(2, 3, 3, 12, 16, 19, TITAN)
    for step in range(5):
        z = 19 + step
        b.box(-3, 3, 3 - step, 14, z, z, None)
        if step < 4:
            b.box(-3, 3, 0, 2 - step, z, z, "ExposedTopLayer")
    for z in (8, -13):
        b.box(-1, 1, 2, 2, z - 1, z + 1, None)
        b.prop("Light_Stone_Floor_3x1x3", 0, 2, z, 0, TITAN_LAMP)
    for z in (8, 1, -6):
        for x, yaw in ((-6, EAST), (6, WEST)):
            b.box(x, x, 6, 8, z - 1, z + 1, None)
            b.prop("Light_Stone_Wall_3x3x1", x, 8, z, yaw, TITAN_LAMP)
    for z in (14, -12):
        for x, yaw in ((-7, WEST), (7, EAST)):
            for y in (5, 9):
                b.box(x, x, y, y + 1, z, z, None)
                b.prop("Window_Stone_Tall_A", x, y, z, yaw, TITAN_WINDOW)
    for x, z in ((-13, 14), (14, 3), (-12, -9)):
        b.box(x, x + 1, 0, 6, z, z + 1, TITAN)
    for x, z in ((18, 22), (-19, 20)):
        b.box(x, x + 1, 0, 1, z, z + 1, TITAN)
    b.spot("Npcs", (0, 3, 4, SOUTH))
    b.spot("Creatures", (0, 3, 0))
    b.entrances["Connecting_Room_ExcavationSite_Top"] = [0, 3, -4, 0, -1]
    b.grow_ivy(26, 30, 33, (TITAN,), 4)
    b.grow_ivy(30, 40, 34, (TITAN,), 1)
    return b


def cathedral(name, centre=True):
    """QaYzwKY9kVE 7:44 to 11:30: a terrace with stairs and a balustrade, a stepped tower over the front gate, an open hall with trees and candles, wings on both sides."""
    b = Building(name, 26, 28)
    floor = 3
    b.box(-24, 24, -1, floor - 1, -22, 20, WALL)
    b.box(-23, 23, floor - 1, floor - 1, -21, 19, "Path")
    for x in range(-24, 25):
        for z in (-22, 20):
            if not (z == 20 and abs(x) < 9):
                b.prop("Fence_Stone_A", x, floor, z)
    for z in range(-21, 20):
        for x in (-24, 24):
            b.prop("Fence_Stone_A", x, floor, z)
    for step in range(floor):
        b.box(-8, 8, 0, step, 23 - step, 23 - step, TRIM)
    for x in (-9, 9):
        b.box(x, x, 0, floor, 21, 24, TRIM)
    for x in (-3, 3):
        b.box(x, x, 0, floor, 21, 23, TRIM)

    b.shell(-11, 11, floor, floor + 12, -14, 14, WALL)
    b.box(-12, 12, floor + 12, floor + 12, -15, 15, TRIM)
    b.box(-10, 10, floor + 12, floor + 12, -13, 13, None)
    for z in range(-12, 13, 4):
        for x in (-12, -10, 10, 12):
            b.box(x, x, floor, floor + 11, z, z, TRIM)
            b.box(x, x, floor, floor, z - 1, z + 1, TRIM)
    for x in (-11, 11):
        b.box(x, x, floor, floor + 6, -2, 2, None)
        b.box(x, x, floor + 7, floor + 7, -3, 3, TRIM)

    for low, high, half in ((0, 13, 9), (14, 23, 7), (24, 31, 5), (32, 34, 3)):
        b.shell(-half, half, floor + low, floor + high, 12, 18 if half > 5 else 17, WALL)
        for x in (-half, half, -half + 3, half - 3):
            b.box(x, x, floor + low, floor + high, 18 if half > 5 else 17, 18 if half > 5 else 17, TRIM)
        b.box(-half, half, floor + high, floor + high, 12, 19 if half > 5 else 18, TRIM)
    b.box(-6, 6, floor, floor + 11, 12, 12, None)
    b.box(-8, 8, floor + 13, floor + 13, 13, 17, WOOD)
    for x in (-2, 2):
        b.box(x, x, floor + 10, floor + 31, 19, 19, TRIM)
    for y in range(floor + 14, floor + 30):
        b.box(-1, 1, y, y, 18 if y < floor + 24 else 17, 18 if y < floor + 24 else 17, TRIM if y % 5 == 0 else "Glass")
    b.box(-3, 3, floor, floor + 9, 18, 18, TRIM)
    b.box(-2, 2, floor, floor + 7, 18, 18, None)
    b.door("Door_Metal_Gate_Double", 0, floor, 18, SOUTH)
    for x in (-6, 6):
        b.box(x - 1, x + 1, floor + 2, floor + 4, 18, 18, None)
        b.prop("Light_Stone_Wall_3x3x1", x, floor + 4, 18, SOUTH)

    b.shell(-6, 6, floor, floor + 15, -20, -14, WALL)
    b.box(-5, 5, floor, floor + 9, -14, -14, None)
    for x in (-6, 6):
        b.box(x, x, floor, floor + 15, -13, -13, TRIM)
    for step in range(3):
        b.box(-3, 3, floor, floor + step, -13 - step, -13 - step, TRIM)
    b.box(-5, 5, floor, floor + 2, -19, -16, TRIM)
    b.box(-2, 2, floor + 9, floor + 13, -20, -20, "Glass")
    b.prop("Statue_Stone_A", 0, floor + 3, -18, SOUTH)
    for x in (-2, 2):
        b.prop("Light_CandleStick_Tall", x, floor + 3, -17)

    for side in (-1, 1):
        inner, outer = 13 * side, 21 * side
        x0, x1 = min(inner, outer), max(inner, outer)
        b.shell(x0, x1, floor, floor + 7, -8, 8, WALL)
        b.box(x0, x1, floor + 8, floor + 8, -9, 9, TRIM)
        b.box(x0 + 2, x1 - 2, floor + 8, floor + 8, -6, 6, None)
        for z in range(-8, 9, 4):
            for x in (x0, x1):
                b.box(x, x, floor, floor + 7, z, z, TRIM)
        b.box(inner, inner, floor, floor + 5, -2, 2, None)
        for z in (-8, 8):
            b.box(17 * side - 1, 17 * side + 1, floor, floor + 4, z, z, None)
        b.box(17 * side - 1, 17 * side + 1, floor - 1, floor - 1, -1, 1, None)
        b.prop("Light_Stone_Floor_3x1x3", 17 * side, floor - 1, 0)
        for z in (-5, 5):
            b.prop("Light_Candle_Cluster_A", 19 * side, floor, z)
            b.prop("Bone_Skull_A", 16 * side, floor, z - 1)
        b.prop("Shelf_A", 20 * side, floor + 2, -3 * side, WEST if side > 0 else EAST)
        b.spot("Chests", (19 * side, floor, 3 * side, WEST if side > 0 else EAST))
        b.box(17 * side - 1, 17 * side + 1, floor - 1, floor - 1, 13, 15, None)
        b.prop("Light_Stone_Floor_3x1x3", 17 * side, floor - 1, 14)

    if centre:
        for x, z in ((-7, -8), (7, -8), (-7, 2), (7, 2)):
            b.box(x - 1, x + 1, floor, floor, z - 1, z + 1, TRIM)
            b.put(x, floor, z, "TopLayer")
            b.box(x, x, floor + 1, floor + 6, z, z, BARK)
            for dx in range(-2, 3):
                for dz in range(-2, 3):
                    for y in range(floor + 5, floor + 10):
                        if abs(dx) + abs(dz) + abs(y - floor - 7) < 5 and (dx, dz) != (0, 0) or (dx, dz, y) == (0, 0, floor + 7):
                            b.put(x + dx, y, z + dz, LEAVES)
        for z in (-9, -5, -1, 3, 7):
            b.prop("Rug_Runner_A", 0, floor, z)
        for x, z in ((-3, -9), (3, -9), (-3, -3), (3, -3), (-3, 5), (3, 5), (-8, 7), (8, 7)):
            b.prop("Light_Candle_Cluster_A", x, floor, z)
        for x, z in ((-5, -5), (5, 6), (4, -11)):
            b.prop("Bone_Pile_A", x, floor, z)
        b.prop("Books_Stack_A", -4, floor, 8)
    b.spot("Creatures", (0, floor, 9), (-4, floor, 0), (4, floor, 1), (0, floor, -7), (16, floor, -5), (-16, floor, 5))
    b.spot("Npcs", (0, floor, 0))
    b.spot("PropSpots", (0, floor, -5))
    for nested in ("Titan_Collapsed_Dungeon_Cathederal_Middle_Pristine", "Titan_Collapsed_Dungeon_Cathederal_Middle_Portal_Underground"):
        b.nested[nested] = [0, floor, 0]
    b.grow_ivy(24, 22, 44, (WALL,), 4)
    return b


def cathedral_pristine():
    return cathedral("FeatureGroup_Secondary_Titan_Collapsed_Dungeon_Cathedral")


def library_tower():
    """QaYzwKY9kVE 12:16 to 13:48: the Scholar's Tower, a stone tower grown over with ivy, ladders between the floors, walls of slit shelves, boarded windows and a wooden lookout on top."""
    b = Building("FeatureGroup_Secondary_LibraryTower", 9, 9)
    r = 6
    b.box(-r, r, -1, -1, -r, r, "Path")
    b.shell(-r, r, 0, 23, -r, r, WALL)
    for x in (-r, r):
        for z in (-r, r):
            b.box(x, x, 0, 25, z, z, TRIM)
    for level in (7, 15, 23):
        b.box(-r, r, level, level, -r, r, WOOD)
        for z in (-r, r):
            b.box(-r, r, level, level, z, z, TRIM)
        for x in (-r, r):
            b.box(x, x, level, level, -r, r, TRIM)
    b.box(-r - 1, r + 1, 23, 23, -r - 1, r + 1, WOOD)
    for level in (0, 8, 16):
        b.box(-4, -4, level, level + 7, -5, -5, None)
        for y in range(level, level + 8):
            b.prop("Ladder_Wood", -4, y, -5, SOUTH)
        for z in (-2, 1, 4):
            b.prop("BookShelf_Tudor", 5, level, z, WEST)
        b.prop("Light_Torch_Wall_A" if "Light_Torch_Wall_A" in CELLS else "Light_Wall_Candle", 0, level + 3, -5, SOUTH)
        b.prop("Light_Candle_Cluster_A", -5, level, 5)
        b.prop("Rug_Large_A", 0, level, 0)
        b.prop("Books_Stack_A", 2, level, -4)
        for x in (-3, 0, 3):
            if level or x:
                b.door("Window_Boarded_1x1x1", x, level + 3, r, SOUTH)
        for z in (-2, 2):
            b.door("Window_Boarded_1x1x1", -r, level + 3, z, WEST)
    b.door("Door_Single_A", 1, 0, r, SOUTH)
    b.prop("Table_Tudor_1x2", 0, 8, 3)
    b.prop("Chair_Tudor", 0, 8, 1, SOUTH)
    b.prop("Scroll_Stand_1x2x1", 3, 16, -4)
    for x in range(-r - 1, r + 2):
        for z in (-r - 1, r + 1):
            b.prop("Fence_Panel_A", x, 24, z)
    for z in range(-r, r + 1):
        for x in (-r - 1, r + 1):
            b.prop("Fence_Panel_A", x, 24, z, EAST)
    for x in (-r, r):
        for z in (-r, r):
            b.box(x, x, 24, 27, z, z, WOOD)
    for layer in range(5):
        half = r + 2 - layer * 2
        if half >= 0:
            b.box(-half, half, 28 + layer, 28 + layer, -half, half, WOOD)
    b.box(-r + 1, r - 1, 28, 28, -r + 1, r - 1, None)
    b.spot("Chests", (0, 16, 4, NORTH))
    b.spot("Creatures", (2, 0, 2), (-2, 0, 2), (0, 8, -2), (-2, 16, 0), (2, 24, 0))
    b.spot("Npcs", (0, 0, 9))
    b.spot("PropSpots", (3, 0, 3))
    b.grow_ivy(34, 30, 45, (WALL,), 1)
    return b



class Room(Building):
    """x grows away from the stairs, the way in is at z -1 to 1 of the west wall; the server turns the room to the direction of the stairs."""

    def __init__(self, name, half, height, wall=WALL, floor="Path", ceiling=None):
        super().__init__(name, half + 1, half + 1)
        self.half, self.top, self.wall = half, height, wall
        r = half + 1
        self.box(-r, r, -1, -1, -r, r, floor)
        self.box(-r, r, 0, height - 1, -r, r, AIR)
        self.shell(-r, r, 0, height - 1, -r, r, wall)
        self.box(-r, r, height, height, -r, r, ceiling or wall)
        self.box(-r, -r, 0, 3, -1, 1, AIR)

    def pillar(self, x, z, block, foot=None):
        self.box(x, x, 0, self.top - 1, z, z, block)
        if foot:
            for dx, dz in SIDES:
                for y in (0, self.top - 1):
                    if max(abs(x + dx), abs(z + dz)) <= self.half:
                        self.put(x + dx, y, z + dz, foot)

    def tiles(self, one, two, size=2):
        for x in range(-self.half, self.half + 1):
            for z in range(-self.half, self.half + 1):
                self.put(x, -1, z, one if (x // size + z // size) % 2 else two)

    def beams(self, block, step=4):
        for x in range(-self.half + 2, self.half, step):
            self.box(x, x, self.top - 1, self.top - 1, -self.half, self.half, block)
            for z in (-self.half, self.half):
                self.box(x, x, 0, self.top - 1, z, z, block)

    def lamps(self, name, y, step=6, z_only=False):
        for along in range(-self.half + 3, self.half - 1, step):
            self.prop(name, along, y, -self.half, SOUTH)
            self.prop(name, along, y, self.half, NORTH)
            if not z_only and abs(along) > 2:
                self.prop(name, self.half, y, along, WEST)

    def cell_row(self, side, count=3):
        """Cells of the prison: walls of two blocks, a barred door in the middle of the front."""
        front, back = side * (self.half - 4), side * self.half
        low, high = min(front, back), max(front, back)
        width = (2 * self.half) // count
        for i in range(count):
            x0 = -self.half + i * width
            self.box(x0, x0 + width, 0, self.top - 1, front, front, self.wall)
            for x in (x0, x0 + width):
                if abs(x) < self.half:
                    self.box(x, x, 0, self.top - 1, low, high, self.wall)
            middle = x0 + width // 2
            self.door("Door_Jail_Single_A", middle, 0, front, NORTH if side > 0 else SOUTH)
            self.prop("Bone_Pile_A", middle, 0, side * (self.half - 3))
            self.prop("Bedroll_3x1x1", middle, 0, side * (self.half - 1))

    def finish(self):
        h = self.half
        self.spots["Creatures"] = self.spots["Creatures"] or [[3, 0, -4], [3, 0, 4], [0, 0, -3], [0, 0, 3], [-3, 0, -5], [-3, 0, 5]]
        self.spots["Bosses"] = self.spots["Bosses"] or [[2, 0, 0], [0, 0, 2]]
        self.spots["Npcs"] = self.spots["Npcs"] or [[2, 0, -2, WEST], [2, 0, 2, WEST]]
        self.spots["Chests"] = self.spots["Chests"] or [[h - 2, 0, 0, WEST], [h - 2, 0, 3, WEST]]
        self.spots["PropSpots"] = self.spots["PropSpots"] or [[x, 0, z] for x in (-h + 2, h - 3) for z in (-h + 2, h - 2)] + [[-1, 0, -h + 2], [-1, 0, h - 2]]
        return self

    def data(self):
        out = super().data()
        for prop, (name, x, _, z, yaw, _) in zip(out["Props"], self.props):
            prop["Turned"] = []
            for turn in range(4):
                tx, _, tz = turned((x, 0, z), turn * 90)
                prop["Turned"].append(list(anchor(name, tx, tz, (yaw + turn * 90) % 360)))
        return out


def end_chamber(name, wall=WALL, trim=TRIM, tiles=("Path", TRIM), light="Light_Brazier_A", ivy=0, seed=1):
    """The last room of an underground place. QaYzwKY9kVE 3:14 to 3:48 and APrnurC0Ksw 15:29 to 16:06: a wide dark hall with a chequered floor, a step at the far end, fire on both sides of the chest."""
    b = Room(name, 9, 8, wall)
    b.tiles(*tiles)
    for x in (-5, 0, 5):
        for z in (-6, 6):
            b.pillar(x, z, trim, trim)
    b.box(6, 9, 0, 0, -5, 5, trim)
    b.box(5, 5, -1, -1, -5, 5, trim)
    for z in (-4, 4):
        b.prop(light, 7, 1, z)
        b.prop(light, 9, 1, z)
    for x, z in ((-8, -8), (-8, 8), (4, -9), (4, 9)):
        b.prop(light, x, 0, z)
    b.spot("Chests", (8, 1, 0, WEST), (8, 1, 2, WEST))
    b.spot("Bosses", (3, 0, 0), (2, 0, 3), (2, 0, -3))
    if ivy:
        b.grow_ivy(ivy, 14, seed, (wall,), 1)
    return b


def excavation_boss():
    b = end_chamber("Underworld_ExcavationSite_Landmark_Room_Boss", ivy=8, seed=11)
    for x, z in ((-3, -8), (2, 8), (-7, 4)):
        b.prop("Bone_Pile_A", x, 0, z)
    b.prop("Crate_A", -8, 0, -5)
    b.prop("Crate_B", -8, 1, 5)
    return b.finish()


def lair_boss():
    b = end_chamber("Underworld_Lair_LandMark_Room_Boss", "Rock_1", "Rock_1", ("Rock_1", "TopLayer"))
    for x, z in ((-7, -5), (1, -8), (8, -8), (3, 8), (-3, 8)):
        b.prop("Bone_Pile_A", x, 0, z)
    b.prop("Bone_GiantSkull_A", -4, 0, 9)
    return b.finish()


def basement_boss():
    """BC6UOK621g8 8:54 to 11:24, the End Chamber of the Cellars: a planked wine cellar, dark panels with crosses under the ceiling, a floor in stripes of planks, stone and iron plates, rows of barrels."""
    half, top = 10, 8
    b = Room("Underworld_Basement_LandMark_Room_Boss", half, top, WOOD, WOOD, WOOD)
    r = half + 1
    for x in range(-half, half + 1):
        for z in range(-half, half + 1):
            if abs(z) in (3, 4):
                b.put(x, -1, z, TITAN if (x + 20) % 7 < 4 else IRON)
            elif abs(z) == 7:
                b.put(x, -1, z, IRON)
    b.box(7, half, -1, -1, -2, 2, TITAN)
    for along in range(-half, half + 1):
        framed = along % 4 == 0
        for x, z, dx, dz in ((along, -r, 0, 1), (along, r, 0, -1), (-r, along, 1, 0), (r, along, -1, 0)):
            if x == -r and abs(z) <= 2:
                continue
            b.put(x + dx, 4, z + dz, WOOD)
            for y in (5, 6, 7):
                if not framed and (y != 6 or along % 4 == 2):
                    b.put(x, y, z, WOOD_2)
            if framed and abs(along) < half:
                b.box(x + dx, x + dx, 0, top - 1, z + dz, z + dz, WOOD)
    for x in (-6, 0, 6):
        b.box(x, x, top - 1, top - 1, -half, half, WOOD)
        for z in (-6, 6):
            b.box(x, x, 0, top - 1, z, z, WOOD)
            for dx, dz in SIDES:
                b.put(x + dx, 0, z + dz, WOOD)
                b.put(x + dx, top - 2, z + dz, WOOD)
    b.box(3, 5, 0, 0, 8, half, WOOD)
    taken = {(x, z) for (x, y, z), block in b.blocks.items() if y == 0 and block not in (None, AIR)}
    standing = [(x, side * half) for side in (-1, 1) for x in (-9, -7, -6, -5, -3, -2, 1, 2, 5, 6, 7)] + [(x, side * 9) for side in (-1, 1) for x in (-6, -5, 1, 6)]
    standing += [(half, z) for z in (-9, -7, -6, 6, 7, 9)] + [(-9, 5), (-9, 6), (-9, -5), (-3, 5), (-4, 6), (3, -5), (3, -6)]
    for n, (x, z) in enumerate(standing):
        b.prop("Barrel_A", x, 1 if (x, z) in taken else 0, z)
    for x, z, yaw in ((-8, 8, SOUTH), (-3, 8, SOUTH), (8, 7, WEST), (-8, -8, SOUTH), (2, -8, SOUTH), (4, 5, EAST)):
        b.prop("Barrel_B", x, 0, z, yaw)
    for x, z in ((3, 10), (5, 9), (9, -9)):
        b.prop("Barrel_Large_A", x, 1 if (x, z) in taken else 0, z)
    for x, z in ((-7, 3), (2, 8), (8, -5), (-3, -8), (8, 4)):
        b.prop("Light_Candle_Cluster_A", x, 0, z)
    for x in (-6, 2, 6):
        for z, yaw in ((-9, SOUTH), (9, NORTH)):
            if x != 6 and (x, z) not in [(a, c) for a, c in standing]:
                b.prop("Light_Wall_Candle", x, 3, z + (1 if z > 0 else -1), yaw)
    b.spot("Chests", (9, 0, 0, WEST), (9, 0, 2, WEST))
    b.spot("Bosses", (3, 0, 0), (2, 0, 3), (2, 0, -3))
    b.spot("Creatures", (4, 0, -4), (4, 0, 4), (0, 0, -3), (0, 0, 3), (-3, 0, -4), (-3, 0, 3))
    b.spot("PropSpots", (-4, 0, 8), (-4, 0, -8), (4, 0, -8), (7, 0, 5), (-8, 0, 3), (-8, 0, -3))
    b.grow_ivy(9, 14, 31, (WOOD,), 2)
    return b.finish()


def crypt_boss():
    b = end_chamber("Underworld_ChurchCrypt_LandMark_Room_Boss", light="Light_Candle_Cluster_A")
    for x in (-7, -3, 2):
        for z in (-9, 9):
            b.prop("Sarcophagus_A", x, 0, z)
    return b.finish()


def prison_boss():
    b = end_chamber("Underworld_Imperial_Prison_BossRoom", tiles=(TRIM, "Metal_1"))
    for x in (-3, 2):
        b.prop("Bone_Pile_A", x, 0, -8)
    b.lamps("Light_Brazier_Wall_A", 3, 8, True)
    return b.finish()


def coliseum_boss():
    b = end_chamber("Underworld_Coliseum_Landmark_Room_Boss", tiles=("TopLayer", "TopLayer"))
    for z in (-9, 9):
        b.prop("Weapon_Secondary", -3, 0, z if z > 0 else z + 1)
    b.prop("Bone_Pile_A", -7, 0, -4)
    return b.finish()


def tomb_boss():
    b = end_chamber("Underworld_Tomb_BossRoom", light="Light_Oil_Lamp_Tall_A")
    for x in (-7, -3, 2):
        for z in (-9, 9):
            b.prop("Sarcophagus_B", x, 0, z)
    return b.finish()


def bazaar_boss():
    b = end_chamber("Underworld_Bazaar_LandMark_BossRoom", tiles=(TRIM, TRIM), light="Light_Oil_Lamp_Tall_A")
    for x in (-7, -3, 2):
        b.prop("Bookshelf_Desert", x, 0, -9, SOUTH)
        b.prop("Bookshelf_Desert", x, 0, 9, NORTH)
    for x in (-6, -2):
        b.prop("Rug_Large_A", x, 0, 0)
    return b.finish()


def hidden_city_boss():
    return end_chamber("Underworld_HiddenCity_BossRoom", light="Light_BrazierPost_A", tiles=(TRIM, "Metal_1")).finish()


def mine_boss():
    b = end_chamber("Underworld_Mine_BossRoom", "Rock_1", WOOD, ("Rock_1", "Rock_1"))
    for x in range(-7, 4):
        b.prop("Rail", x, 0, 9, EAST)
    b.prop("Mine_Cart_A", -8, 0, -3)
    b.prop("Crate_A", 2, 0, -8)
    return b.finish()


def overgrown_boss():
    b = end_chamber("Underworld_OvergrownRuins_LandMark_Room_Boss", tiles=("Path", "TopLayer"), light="Light_Brazier_A", ivy=30, seed=12)
    return b.finish()


def cell_block(name, seed):
    """BC6UOK621g8 20:28 to 21:25: green lit stone, wooden beams under the ceiling, cells with barred doors on both sides of a hall."""
    b = Room(name, 9, 6)
    b.tiles("Path", TRIM, 3)
    b.beams(WOOD, 6)
    b.cell_row(-1)
    b.cell_row(1)
    for x in (-3, 3):
        for z in (-4, 4):
            b.prop("Light_Wall_Candle", x, 3, z, SOUTH if z < 0 else NORTH)
    b.spot("Creatures", (-5, 0, 0), (0, 0, -2), (0, 0, 2), (5, 0, -1), (5, 0, 2), (-3, 0, 2))
    b.spot("Bosses", (4, 0, 0), (6, 0, 2))
    b.spot("Npcs", (0, 0, 2, NORTH), (0, 0, -2, SOUTH))
    b.spot("Chests", (8, 0, 2, WEST), (8, 0, -2, WEST))
    b.spot("PropSpots", (-7, 0, 3), (-7, 0, -3), (7, 0, 3), (7, 0, -3))
    return b


def prison_cells():
    return cell_block("Underworld_Imperial_Prison_LandMark_CellBlock", 1).finish()


def coliseum_cells():
    return cell_block("Underworld_Coliseum_LandMark_Room_Cells", 2).finish()


def coliseum_quest_cell():
    return cell_block("Underworld_Coliseum_Landmark_Room_Quest_Cell", 3).finish()


def fighting_pit():
    """BC6UOK621g8 22:43 to 23:00: a hall with a sunk floor, seats and candles around it."""
    b = Room("Underworld_Imperial_Prison_LandMark_FightingPit", 9, 7)
    b.beams(WOOD, 6)
    b.tiles("Metal_1", TRIM, 1)
    for z in (-8, 8):
        b.box(-8, 8, 0, 0, z, z + (1 if z > 0 else -1) * 1, WOOD)
        for x in range(-6, 7, 3):
            b.prop("Light_Candle_Cluster_A", x, 1, z + (1 if z > 0 else -1))
    for x in (-4, 4):
        for z in (-6, 6):
            b.pillar(x, z, TRIM, TRIM)
    b.prop("Bone_Pile_A", 1, 0, 5)
    return b.finish()


def workshop():
    b = Room("Underworld_Imperial_Prison_LandMark_Workshop", 7, 6)
    b.beams(WOOD, 5)
    b.lamps("Light_Wall_Candle", 3, 5, True)
    for x in (-3, 2):
        b.prop("Anvil_2x1x1", x, 0, -5)
        b.prop("Table_1x2_A", x, 0, 5)
        b.prop("Crate_A", x + 3, 0, 6)
    b.prop("Weapon_Secondary", 6, 0, 5)
    b.spot("Creatures", (3, 0, -3), (3, 0, 3), (0, 0, -3), (0, 0, 3))
    return b.finish()


def armoury():
    b = Room("Underworld_HiddenCity_LandMark_Armoury", 7, 6)
    b.tiles(TRIM, "Path")
    b.lamps("Light_Brazier_Wall_A", 3, 5, True)
    for x in (-4, 0, 4):
        b.prop("Weapon_Secondary", x, 0, -6)
        b.prop("Weapon_Secondary", x, 0, 7)
    for z in (-5, 5):
        b.prop("Table_1x2_A", 2, 0, z)
    return b.finish()


def mushroom_farm():
    b = Room("Underworld_HiddenCity_LandMark_MushroomFarm", 7, 6)
    rng = random.Random(21)
    for z0, z1 in ((-6, -3), (3, 6)):
        for x0 in (-6, 1):
            b.box(x0, x0 + 4, -1, -1, z0, z1, "TopLayer")
            for x in range(x0, x0 + 5):
                for z in range(z0, z1 + 1):
                    if rng.random() < 0.45:
                        b.prop(rng.choice(["Mushroom_Cave_A", "Mushroom_Cave_B"]), x, 0, z)
    b.lamps("Light_Lantern_Wall", 3, 5, True)
    b.spot("PropSpots", (-1, 0, -5), (-1, 0, 5), (6, 0, -2), (6, 0, 2))
    b.spot("Creatures", (-2, 0, 2), (2, 0, -2), (4, 0, 2))
    b.spot("Chests", (6, 0, 0, WEST))
    return b.finish()


def smelting_chamber():
    b = Room("Underworld_HiddenCity_LandMark_Smelting_Chamber", 8, 7)
    b.tiles("Metal_1", TRIM)
    b.lamps("Light_Brazier_Wall_A", 3, 5, True)
    for z in (-7, 7):
        for x in (-4, 1):
            b.box(x, x + 2, 0, 2, z, z + (1 if z > 0 else -1), TRIM)
            b.put(x + 1, 0, z, AIR)
            b.prop("Light_Brazier_A", x + 1, 0, z)
    for z in (-4, 4):
        b.prop("Anvil_2x1x1", 7, 0, z)
    return b.finish()


def cathedral_cave():
    """The Echoing Cavern of the mine."""
    b = Room("Underworld_Mine_LandMark_Cathedral_Cave", 10, 8, "Rock_1", "Rock_1")
    rng = random.Random(31)
    for x in range(-10, 11):
        for z in range(-10, 11):
            edge = max(abs(x), abs(z))
            drop = max(0, edge - 6) + rng.randrange(2) - (3 if abs(z) < 3 else 0)
            if drop > 0:
                b.box(x, x, 8 - min(drop, 3), 7, z, z, "Rock_1")
            if edge == 10 and abs(z) > 2 and rng.random() < 0.6:
                b.box(x, x, 0, rng.randrange(3), z, z, "Rock_1")
    for x in range(-9, 10):
        b.prop("Rail", x, 0, 9, EAST)
    for x, z in ((-6, -6), (5, -6), (5, 6), (-6, 6)):
        b.box(x, x, 0, 7, z, z, WOOD)
        b.prop("Light_Lantern_Wall", x, 3, z + (1 if z < 0 else -1), SOUTH if z < 0 else NORTH)
    b.prop("Crate_A", 7, 0, -7)
    return b.finish()


ROOMS = [excavation_boss, lair_boss, basement_boss, crypt_boss, prison_boss, coliseum_boss, tomb_boss, bazaar_boss, hidden_city_boss, mine_boss, overgrown_boss,
         prison_cells, coliseum_cells, coliseum_quest_cell, fighting_pit, workshop, armoury, mushroom_farm, smelting_chamber, cathedral_cave]


GLYPH = "7"


def titan_hall(b, seed, floor, half_x, half_z, hole, top):
    """The hall of the giants under a ruin: black walls with glyphs, blue lamps, a pale polished floor, fallen blocks as stairs up to the hole in the roof."""
    rng = random.Random(seed)
    hx0, hx1, hz0, hz1 = hole
    b.box(-half_x - 1, half_x + 1, floor - 1, -2, -half_z - 1, half_z + 1, TITAN)
    b.box(-half_x, half_x, floor - 1, floor - 1, -half_z, half_z, WALL)
    b.box(-half_x, half_x, floor, -3, -half_z, half_z, AIR)
    for (x, y, z), block in list(b.blocks.items()):
        if block == TITAN and floor <= y < -2 and rng.random() < 0.13:
            b.blocks[x, y, z] = GLYPH
    for x in range(-half_x, half_x + 1):
        for z in range(-half_z, half_z + 1):
            edge = min(half_x - abs(x), half_z - abs(z))
            drop = (3 if edge < 1 else 2 if edge < 3 else 1 if edge < 5 else 0) - rng.randrange(2)
            if drop > 0 and not (hx0 - 1 <= x <= hx1 + 1 and hz0 - 1 <= z <= hz1 + 1):
                b.box(x, x, -2 - drop, -3, z, z, TITAN)
    for px in (-half_x + 5, half_x - 5):
        for pz in range(-half_z + 5, half_z - 3, 10):
            for x in range(px - 1, px + 2):
                for z in range(pz - 1, pz + 2):
                    for y in range(floor, -2):
                        b.put(x, y, z, GLYPH if rng.random() < 0.16 else TITAN)
    b.box(hx0, hx1, -2, top, hz0, hz1, AIR)
    for step in range(-floor + top + 1):
        z = hz0 - (-floor - 3) + step
        if z > hz1:
            break
        for x in range(hx1 - 2, hx1 + 1):
            b.box(x, x, floor, floor + step, z, z, GLYPH if rng.random() < 0.12 else TITAN)
            for y in range(floor + step + 1, min(floor + step + 5, top + 1)):
                b.put(x, y, z, AIR)
    for z in range(-half_z + 3, half_z - 2, 6):
        for x, yaw in ((-half_x - 1, EAST), (half_x + 1, WEST)):
            if rng.random() < 0.85:
                b.box(x, x, floor + 1, floor + 3, z - 1, z + 1, None)
                b.prop("Light_Stone_Wall_3x3x1", x, floor + 3, z, yaw, TITAN_LAMP)
    for x, z in ((-3, half_z - 7), (-3, -half_z + 6), (-3, half_z // 2 - 6), (half_x - 4, half_z - 9), (-half_x + 3, -5)):
        b.box(x - 1, x + 1, floor - 1, floor - 1, z - 1, z + 1, None)
        b.prop("Light_Stone_Floor_3x1x3", x, floor - 1, z, 0, TITAN_LAMP)
    b.spot("Creatures", (-3, floor, -4), (-6, floor, 3), (-3, floor, 8), (2, floor, 11), (-7, floor, -9), (1, floor, 14))
    b.spot("Bosses", (-3, floor, 12))
    b.spot("Npcs", (-3, floor, 5, SOUTH))


def ring_of_stones(b, seed, inner, outer, count):
    rng = random.Random(seed)
    for _ in range(count):
        angle, far = rng.random() * 6.283, rng.uniform(inner, outer)
        x, z = int(math.cos(angle) * far), int(math.sin(angle) * far)
        size, high = rng.randrange(1, 4), rng.randrange(1, 5)
        block = TITAN if rng.random() < 0.6 else WALL
        for dx in range(size):
            for dz in range(size):
                for y in range(high):
                    if (x + dx, y, z + dz) not in b.blocks and max(abs(x + dx), abs(z + dz)) <= b.radius[0]:
                        b.put(x + dx, y, z + dz, GLYPH if block == TITAN and rng.random() < 0.25 else block)


def titan_temple():
    """QaYzwKY9kVE 15:26 to 17:20: a stepped pyramid of pale stone with a broken top, candles and blue lamps around the hole, below it the hall with the chest under a carved wall."""
    b = Building("FeatureGroup_Secondary_Titan_Collapsed_Dungeon_03", 24, 24)
    rng = random.Random(503)
    top = 5
    for step in range(3):
        half = 19 - step * 3
        for x in range(-half, half + 1):
            for z in range(-half, half + 1):
                corner = abs(x) + abs(z) > 2 * half - 4 - rng.randrange(3)
                if not corner:
                    b.box(x, x, step * 2, step * 2 + 1, z, z, WALL if rng.random() < 0.75 else TRIM)
    b.box(-20, 20, -1, -1, -20, 20, "TopLayer")
    for side in (-1, 1):
        for step in range(top + 1):
            z = side * (20 - step)
            b.box(-3, 3, 0, step, z, z, TRIM)
            b.box(-3, 3, step + 1, step + 4, z, z, AIR)
            for x in (-4, 4):
                b.box(x, x, 0, step + 1, z, z, WALL)
    titan_hall(b, 504, -14, 15, 20, (-5, 7, -5, 7), top + 1)
    for x, z in ((-7, -4), (-7, 3), (3, 9), (-2, -7), (9, -3)):
        b.prop("Light_Candle_Cluster_A", x, top + 1, z)
    for x, z in ((-9, -1), (0, 10)):
        b.box(x - 1, x + 1, top, top, z - 1, z + 1, None)
        b.prop("Light_Stone_Floor_3x1x3", x, top, z, 0, TITAN_LAMP)
    ring_of_stones(b, 505, 20, 22, 14)
    b.box(-6, 1, -14, -9, 21, 22, AIR)
    b.box(-6, 1, -15, -15, 21, 22, WALL)
    b.spot("Chests", (-3, -14, 21, NORTH))
    b.grow_ivy(26, 24, 506, (TITAN,), -13)
    return b


def titan_shrine():
    """QaYzwKY9kVE 17:30 to 23:00: a low round terrace sunk into the meadow with a hole in the middle, glyph blocks, below it a longer hall with a glyph pillar where Kras waits."""
    b = Building("FeatureGroup_Secondary_Titan_Collapsed_Dungeon_02", 24, 26)
    rng = random.Random(601)
    b.box(-20, 20, -1, -1, -20, 20, "TopLayer")
    for x in range(-18, 19):
        for z in range(-18, 19):
            far = math.hypot(x, z)
            if far <= 17.5:
                high = 1 if far > 13 else 2
                b.box(x, x, 0, high - 1, z, z, "ExposedTopLayer" if far > 13 else WALL if rng.random() < 0.7 else TRIM)
    titan_hall(b, 602, -14, 16, 23, (-5, 7, -5, 7), 2)
    b.box(-4, -2, -14, -4, 0, 2, GLYPH)
    b.spots["Creatures"][0] = [-3, -14, -4]
    b.spots["Npcs"][0] = [-3, -14, 6, SOUTH]
    for x, z in ((-7, -5), (9, 4), (-7, 6)):
        b.prop("Light_Candle_Cluster_A", x, 2, z)
    b.box(-10, -8, 1, 1, -1, 1, None)
    b.prop("Light_Stone_Floor_3x1x3", -9, 1, 0, 0, TITAN_LAMP)
    ring_of_stones(b, 603, 19, 22, 12)
    b.grow_ivy(30, 24, 604, (TITAN,), -13)
    return b


def cathedral_vault():
    """QaYzwKY9kVE 23:10 to 27:05: the cathedral as a ruin without a roof, a hole in the nave ("Vault Entrance"), a crypt with a barred door and a cracked cover, under it the hall of the giants."""
    b = cathedral("Titan_Collapsed_Dungeon_Cathedral_Top_03", False)
    rng = random.Random(701)
    floor = 3
    for (x, y, z) in list(b.blocks):
        if y > floor + 1:
            line = floor + 9 + 5 * math.sin(x * 0.35 + 1) + 5 * math.cos(z * 0.3) + (8 if z > 11 else 0) + rng.randrange(2)
            if y > line:
                b.blocks.pop((x, y, z))
    held = lambda p: any((p[1] + dx, p[2] + dy, p[3] + dz) in b.blocks for dx, dy, dz in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)))
    b.props = [p for p in b.props if p[2] <= floor + 1 or held(p)]
    b.ivy = []
    b.spots = {kind: [] for kind in b.spots}
    b.nested = {}
    b.box(-7, 7, -10, 2, -8, 8, WALL)
    b.box(-6, 6, -9, 0, -7, 7, AIR)
    b.box(-6, 6, -10, -10, -7, 7, TRIM)
    b.box(-3, 3, 1, 2, -3, 3, AIR)
    for step in range(11):
        z = -7 + step if step < 7 else 0
        b.box(4 if step < 4 else 3, 6, -9, -9 + step, -7 + step, -7 + step, TRIM)
    b.box(3, 6, 1, 6, -1, 3, AIR)
    for x, z in ((-6, -6), (-6, 6)):
        b.box(x, x, -9, 0, z, z, TRIM)
        b.prop("Light_Candle_Cluster_A", x + 1, -9, z)
    b.box(-2, 2, -9, -5, 8, 8, TITAN)
    b.box(-1, 1, -9, -6, 8, 8, GLYPH)
    lower = Building("hall", 26, 28)
    titan_hall(lower, 702, -11, 15, 20, (-4, 0, -1, 1), -2)
    shift = -10
    for (x, y, z), block in lower.blocks.items():
        if y + shift < -10 or y + shift == -10 and (x, y + shift, z) not in b.blocks:
            b.put(x, y + shift, z, block)
    for name, x, y, z, yaw, materials in lower.props:
        b.prop(name, x, y + shift, z, yaw, materials)
    for z in range(-3, 4):
        for x in range(-4, 1):
            b.box(x, x, -13, -10, z, z, AIR)
    b.box(-4, 0, -10, -10, -3, 3, TRIM)
    b.box(-4, 0, -12, -11, -3, 3, AIR)
    for cell in CELLS["Cracked_Cover_Stone_3x1x3"]:
        b.put(-2 + cell[0], -10 + cell[1], cell[2], None)
    b.prop("Cracked_Cover_Stone_3x1x3", -2, -10, 0)
    for step in range(11):
        b.box(-4, -2, -21, -21 + step, -9 + step, -9 + step, TITAN)
    b.spot("Creatures", *[[x, y + shift, z] for x, y, z in lower.spots["Creatures"][1:]])
    b.spot("Bosses", [-3, -21, 12])
    b.spot("Npcs", [-3, -21, 5, SOUTH])
    b.box(-6, 1, -21, -16, 21, 22, AIR)
    b.box(-6, 1, -22, -22, 21, 22, WALL)
    b.spot("Chests", (-3, -21, 21, NORTH))
    b.grow_ivy(40, 24, 703, (WALL,), 4)
    b.grow_ivy(20, 24, 704, (TITAN,), -20)
    return b


ROOF, DIRT = "Wood_2", "18"


def patch(b, seed, radius, block, y=-1):
    """Trodden ground with an uneven edge."""
    rng = random.Random(seed)
    for x in range(-b.radius[0], b.radius[0] + 1):
        for z in range(-b.radius[1], b.radius[1] + 1):
            if math.hypot(x, z) + rng.random() * 3 < radius and (x, y, z) not in b.blocks:
                b.put(x, y, z, block)


def hut(b, x0, x1, z0, z1, floor=0, high=4, wall=WOOD, frame=BARK, roof=ROOF, door=None):
    """A small house with corner posts and a stepped roof along x; door = (x, z, yaw)."""
    if floor:
        b.box(x0, x1, 0, floor - 1, z0, z1, wall)
    b.box(x0, x1, floor - 1, floor - 1, z0, z1, WOOD)
    b.shell(x0, x1, floor, floor + high - 1, z0, z1, wall)
    for x in (x0, x1):
        for z in (z0, z1):
            b.box(x, x, 0, floor + high - 1, z, z, frame)
    top = b.gable(x0 - 1, x1 + 1, floor + high, z0 - 1, z1 + 1, roof, wall)
    if door:
        b.door("Door_Single_A", door[0], floor, door[1], door[2])
    return top


def watch_tower(b, x0, z0, high=11, flags=True):
    """LTgUMEXfm8E 1:17: four posts on a stone foot, a railed platform and a tile roof, a green banner on the front."""
    x1, z1 = x0 + 4, z0 + 4
    b.box(x0, x1, 0, 1, z0, z1, WALL)
    b.box(x0 + 1, x1 - 1, 0, 1, z0 + 1, z1 - 1, None)
    b.box(x0 + 2, x0 + 2, 0, 1, z0, z0, None)
    for x in (x0, x1):
        for z in (z0, z1):
            b.box(x, x, 2, high + 3, z, z, BARK)
    for y in (5, high):
        b.shell(x0, x1, y, y, z0, z1, WOOD)
    b.box(x0, x1, high, high, z0, z1, WOOD)
    b.box(x0 + 1, x0 + 1, high, high, z1 - 1, z1 - 1, None)
    b.box(x0 + 1, x0 + 1, 0, high, z1, z1, BARK)
    for y in range(0, high + 1):
        b.prop("Ladder_Wood", x0 + 1, y, z1 - 1, NORTH)
    b.box(x0 - 1, x1 + 1, high + 4, high + 4, z0 - 1, z1 + 1, ROOF)
    b.box(x0, x1, high + 5, high + 5, z0, z1, ROOF)
    b.box(x0 + 1, x1 - 1, high + 6, high + 6, z0 + 1, z1 - 1, ROOF)
    for x in range(x0 + 1, x1):
        b.prop("Fence_Panel_A", x, high + 1, z0)
    if flags:
        b.prop("Hanging_Banner_A", x0 + 2, high - 1, z0 - 1, NORTH)


def palisade(b, seed, places, low=3, high=5):
    rng = random.Random(seed)
    for x, z in places:
        if (x, 0, z) not in b.blocks:
            b.box(x, x, 0, rng.randrange(low, high + 1) - 1, z, z, BARK)


def camp_yard(b, rich=True):
    for name, x, z, yaw in (("Cart_Wood", 9, -4, EAST), ("Barrel_A", 6, -7, 0), ("Barrel_A", 7, -7, 0), ("Crate_A", 6, -9, 0), ("Log_Pile_A", 10, 2, 0), ("Log_Pile_A", 11, 2, 0), ("Sack_A", 5, -8, 0)):
        b.prop(name, x, 0, z, yaw)
    b.prop("Camp_Fire", 6, 0, 5)
    for x, z, yaw in ((3, 5, EAST), (8, 5, WEST)):
        b.prop("Bench_A", x, 0, z, yaw)
    if rich:
        b.prop("Drying_Rack_A", -1, 0, 11, NORTH)
        b.prop("Pot_Cauldron_A", 8, 0, 8)


def explorers_camp(name):
    """LTgUMEXfm8E 1:16 to 1:32, 5:00 to 5:28 and 5:40: the camp where a mastery quest starts: a wooden house on a high foot, a watch tower, a cottage, banners, carts and a fire on brown ground, posts around it."""
    b = Building(name, 18, 18)
    b.box(-2, 2, -1, -1, -2, 2, GLYPH)
    patch(b, 11, 17, DIRT)
    hut(b, -15, -7, -8, 1, 3, 5, WOOD, BARK, ROOF)
    b.door("Door_Single_A", -7, 3, -4, EAST)
    for step in range(3):
        b.box(-6 + step, -6 + step, 0, 2 - step, -5, -3, WOOD)
    b.prop("Light_Lantern_Wall", -6, 5, -1, EAST)
    b.prop("Bed_Rustic_A", -12, 3, -6)
    b.prop("Table_1x2_A", -10, 3, -1)
    b.prop("Crate_A", -14, 3, 0)
    watch_tower(b, -9, 8)
    hut(b, 4, 14, 10, 16, 0, 4, TRIM, WOOD, ROOF)
    b.door("Door_Single_A", 8, 0, 10, NORTH)
    for x in (5, 11):
        b.door("Window_Shutter_B", x, 1, 10, NORTH)
    b.prop("Bed_Rustic_A", 12, 0, 13)
    b.prop("Table_1x2_A", 6, 0, 13)
    camp_yard(b)
    for x, z, yaw in ((-1, 13, SOUTH), (2, 15, SOUTH), (14, -2, EAST), (-3, -13, SOUTH), (5, -13, SOUTH)):
        b.prop("Social_FreeStanding_Banner_Explorer", x, 0, z, yaw)
    palisade(b, 12, [(x, z) for x in range(-16, 17) for z in (-16, 17) if abs(x) > 4] + [(x, z) for z in range(-15, 17) for x in (-17, 17) if abs(z) > 3])
    b.spot("Npcs", (1, 0, 9, NORTH), (-3, 0, 6, NORTH))
    b.spot("Creatures", (0, 0, 7), (4, 0, 1), (-3, 0, -9))
    b.spot("PropSpots", (3, 0, -5))
    return b


def arrival_camp():
    return explorers_camp("Player_Start_Point_1")


def built_camp():
    """The same people a little further out: tents, a watch tower and a fire inside a ring of posts. No sure picture in a video."""
    b = Building("FeatureGroup_Secondary_Built_Camp", 14, 14)
    patch(b, 21, 13, DIRT)
    for x, z, yaw in ((-8, -7, 0), (-8, 0, EAST), (0, -9, 0)):
        b.prop("Tent", x, 0, z, yaw)
    watch_tower(b, 6, 7, 9)
    b.prop("Camp_Fire", 1, 0, 1)
    for x, z, yaw in ((-3, 1, EAST), (4, 1, WEST)):
        b.prop("Bench_A", x, 0, z, yaw)
    for name, x, z in (("Crate_A", 8, -7), ("Crate_A", 9, -7), ("Barrel_A", 8, -6), ("Sack_A", 7, -8), ("Log_Pile_A", -9, 6), ("Log_Pile_A", -8, 6), ("Tree_Stump_A", -6, 6)):
        b.prop(name, x, 0, z)
    b.prop("Cart_Wood", 9, 0, -2, EAST)
    b.prop("Drying_Rack_A", -4, 0, 8, NORTH)
    for x, z in ((-4, 12), (4, 12)):
        b.box(x, x, 0, 6, z, z, BARK)
        b.prop("Hanging_Banner_A", x, 6, z + 1, SOUTH)
    palisade(b, 22, [(x, z) for x in range(-12, 13) for z in (-12, 12) if z < 0 or abs(x) > 4] + [(x, z) for z in range(-11, 12) for x in (-12, 12)], 2, 4)
    b.spot("Npcs", (0, 0, 5, SOUTH))
    b.spot("Creatures", (0, 0, 4), (-4, 0, -4), (4, 0, -4), (4, 0, 4), (-4, 0, 4))
    b.spot("PropSpots", (3, 0, 9))
    return b


def settled_camp():
    """QaYzwKY9kVE 11:40 to 11:58: huts of thick planks on posts above the path, one behind a barred iron door with a stack of logs and a chest; tents and a fire below."""
    b = Building("FeatureGroup_Secondary_Settled_Camp", 16, 14)
    patch(b, 31, 14, DIRT)
    hut(b, -12, -5, -8, -2, 4, 5, WOOD, BARK, ROOF)
    b.box(-11, -6, 0, 2, -7, -3, None)
    b.box(-12, -12, 0, 3, -7, -3, None)
    b.box(-5, -5, 0, 3, -7, -3, None)
    b.box(-11, -6, 0, 3, -8, -8, None)
    b.box(-11, -6, 0, 3, -2, -2, None)
    b.box(-12, -5, 3, 3, -8, 0, WOOD)
    b.door("Door_Metal_Gate_Single", -8, 4, -2, SOUTH)
    for step in range(4):
        b.box(-3 + step, -3 + step, 0, 3 - step, -1, 0, WOOD)
    b.box(-4, -4, 0, 3, -1, 0, WOOD)
    b.prop("Log_Pile_A", -11, 4, 0)
    b.prop("Log_Pile_A", -10, 4, 0)
    b.prop("Bed_Rustic_A", -10, 4, -5)
    hut(b, 6, 13, -9, -3, 0, 4, WOOD, BARK, ROOF, (9, -3, SOUTH))
    b.prop("Bed_Rustic_A", 11, 0, -6)
    b.prop("Crate_A", 7, 0, -7)
    for x, z in ((8, 6), (-9, 7)):
        b.prop("Tent", x, 0, z)
    b.prop("Camp_Fire", 0, 0, 6)
    b.prop("Bench_A", -3, 0, 6, EAST)
    b.prop("Bench_A", 3, 0, 6, WEST)
    b.prop("Cart_Wood", 13, 0, 3, EAST)
    b.prop("Barrel_A", 5, 0, -4)
    b.prop("Barrel_A", 4, 0, -4)
    b.spot("Chests", (-7, 4, -6, SOUTH))
    b.spot("Npcs", (1, 0, 9, SOUTH))
    b.spot("Creatures", (2, 0, 3), (-3, 0, 9), (5, 0, 9), (10, 0, 0), (-5, 0, 4))
    b.spot("PropSpots", (3, 0, 0))
    return b


def smithy(name="FeatureGroup_Secondary_BlacksmithHut"):
    """LTgUMEXfm8E 3:36 to 4:50: "Smithy", a hall open to the front with a furnace of stone in the middle, long counters, boarded and shuttered windows, a plank ceiling on beams, a timbered upper floor and a cellar under stone stairs with the chest."""
    b = Building(name, 14, 12)
    x0, x1, z0, z1 = -11, 11, -8, 8
    b.box(x0, x1, -1, -1, z0, z1, WALL)
    b.shell(x0, x1, 0, 5, z0, z1, WALL)
    b.box(-6, 6, 0, 4, z1, z1, None)
    for x in (-7, 0, 7):
        b.box(x, x, 0, 5, z1, z1, WOOD)
    for x in range(-7, 8, 7):
        b.box(x, x, 5, 5, z0 + 1, z1 - 1, WOOD)
        for z in (-3, 3):
            if x:
                b.box(x, x, 0, 4, z, z, WOOD)
    b.box(x0 - 1, x1 + 1, 6, 6, z0 - 1, z1 + 1, WOOD)
    b.shell(x0 - 1, x1 + 1, 7, 10, z0 - 1, z1 + 1, TRIM)
    for x in range(x0 - 1, x1 + 2, 6):
        for z in (z0 - 1, z1 + 1):
            b.box(x, x, 7, 10, z, z, WOOD)
    for z in range(z0 - 1, z1 + 2, 6):
        for x in (x0 - 1, x1 + 1):
            b.box(x, x, 7, 10, z, z, WOOD)
    b.gable(x0 - 2, x1 + 2, 11, z0 - 2, z1 + 2, ROOF, TRIM)
    for x in (-10, -4, 2, 8):
        for z, yaw in ((z1 + 1, SOUTH), (z0 - 1, NORTH)):
            b.door("Window_Metal_2x3x1", x, 7, z, yaw)
    b.box(-1, 2, 0, 24, -2, 1, WALL)
    b.box(0, 1, 5, 24, -1, 0, None)
    b.box(0, 1, 1, 2, 0, 1, None)
    b.box(0, 1, 0, 0, 0, 1, "73")
    b.prop("Anvil_2x1x1", 1, 0, 4)
    b.prop("Grindstone_A", -4, 0, 1)
    b.prop("Bucket_Metal", 4, 0, 1)
    b.prop("Trough_A", 4, 0, -1, EAST)
    for x in (-3, 4):
        b.prop("Counter_Tudor_5x1x1", x, 0, -5)
    b.prop("Counter_Tudor_5x1x1", 9, 0, 4, EAST)
    for x in (-5, 4):
        b.door("Window_Boarded_Large", x, 1, z0, NORTH)
        b.prop("Shelf_A", x + 2, 3, z0 + 1)
    for z in (-4, 4):
        b.door("Window_Shutter_B", x1, 1, z, EAST)
    b.door("Door_Single_A", 0, 0, z0, NORTH)
    for x in (-7, 7):
        b.prop("Light_Lantern_Wall", x, 3, z1 + 1, SOUTH)
        b.prop("Light_Lantern_Wall", x, 3, -2, SOUTH)
    b.box(-6, 6, -1, -1, z1 + 1, z1 + 2, "18")

    b.box(-12, 0, -8, -2, -8, 8, WALL)
    b.box(-11, -1, -7, -3, -7, 7, AIR)
    b.box(-11, -1, -8, -8, -7, 7, TRIM)
    for step in range(7):
        z = 6 - step
        b.box(-10, -9, -7, -2 - step, z, z, WALL)
        b.box(-10, -9, -1 - step, 3 - step if step > 1 else -1, z, z, AIR)
    for z in range(0, 7):
        b.box(-10, -9, 0, 4, z, z, None)
        b.prop("Fence_Panel_A", -8, 0, z, EAST)
    b.box(-10, -9, -2, -1, 0, 6, AIR)
    b.box(-10, -9, -2, -2, 6, 6, WALL)
    b.prop("Light_Candle_Cluster_A", -2, -7, 6)
    b.prop("Light_Candle_Cluster_A", -11, -7, -6)
    for x, z in ((-2, -6), (-3, -6), (-2, -5), (-5, 7), (-6, 7)):
        b.prop("Barrel_A", x, -7, z)
    b.prop("Crate_A", -11, -7, 2)
    b.prop("Bucket_Of_Ore", -2, -7, 0)

    for step in range(7):
        b.box(9, 10, step, step, -step, -step, WOOD)
    b.box(9, 10, 6, 6, -6, 0, None)
    b.box(9, 10, 6, 6, -6, -6, WOOD)
    b.box(9, 10, 5, 5, -5, 0, None)
    b.prop("Bed_Tudor", -8, 7, -5, NORTH)
    b.prop("Bed_Tudor", -5, 7, -5, NORTH)
    b.prop("Wardrobe_Tudor", 5, 7, -8)
    b.prop("Table_Tudor_1x2", 5, 7, 5)
    b.prop("Rug_Large_A", -5, 7, 3)
    for z in range(-6, 1):
        b.prop("Fence_Panel_A", 8, 7, z, EAST)
    b.spot("Chests", (-5, -7, -6, SOUTH), (-6, 7, 7, NORTH))
    b.spot("Npcs", (0, 0, 11, SOUTH))
    b.spot("Creatures", (-3, 0, 3), (4, 0, 3), (-5, 0, -2), (5, 0, -3), (4, 0, 6))
    b.spot("PropSpots", (3, 0, 11))
    b.grow_ivy(18, 26, 41, (WALL,), 1)
    b.grow_ivy(6, 14, 42, (TRIM,), 7)
    return b


def windmill(name="FeatureGroup_Secondary_Windmill"):
    """LTgUMEXfm8E 2:36 to 3:20: "Windmill", a tower of blue stone between wooden posts on a pale foot, steps to an iron gate, crossed sails in front of it; inside plank floors, ivy and an open top."""
    b = Building(name, 12, 12)
    foot, r = 2, 6
    b.box(-r - 1, r + 1, -1, foot - 1, -r - 1, r + 1, TRIM)
    for low, high, half in ((0, 6, 6), (7, 13, 5), (14, 18, 4)):
        for x in range(-half, half + 1):
            for z in range(-half, half + 1):
                if max(abs(x), abs(z)) == half and abs(x) + abs(z) < 2 * half - 1:
                    b.box(x, x, foot + low, foot + high, z, z, WALL)
                elif abs(x) + abs(z) == 2 * half - 1 or abs(x) + abs(z) == 2 * half - 2 and max(abs(x), abs(z)) < half:
                    b.box(x, x, foot + low, foot + high, z, z, BARK if abs(x) + abs(z) == 2 * half - 1 else WALL)
        inner = half - 1
        b.box(-inner, inner, foot + low - 1, foot + low - 1, -inner, inner, WOOD)
    for y in (8, 15):
        b.shell(-6 if y < 10 else -5, 6 if y < 10 else 5, foot + y - 2, foot + y - 2, -6 if y < 10 else -5, 6 if y < 10 else 5, WOOD)
    b.box(-4, -4, foot + 6, foot + 6, -3, -3, None)
    b.box(-3, -3, foot + 13, foot + 13, -2, -2, None)
    b.box(-4, -4, foot, foot + 6, -4, -4, WALL)
    b.box(-3, -3, foot + 7, foot + 13, -3, -3, WALL)
    for y in range(foot, foot + 7):
        b.prop("Ladder_Wood", -4, y, -3, SOUTH)
    for y in range(foot + 7, foot + 14):
        b.prop("Ladder_Wood", -3, y, -2, SOUTH)
    b.box(-1, 2, foot, foot + 3, r, r, None)
    b.door("Door_Metal_Gate_Double", 0, foot, r, SOUTH)
    for step in range(foot + 1):
        b.box(-3, 3, 0, foot - 1 - step, r + 2 + step, r + 2 + step, TRIM) if step < foot else None
    for x in (-3, 3):
        b.prop("Light_Lantern_Wall", x, foot + 2, r + 1, SOUTH)
    b.box(0, 0, foot + 13, foot + 13, 5, 8, BARK)
    for step in range(1, 11):
        for sx, sy in ((1, 1), (-1, 1), (1, -1), (-1, -1)):
            y = foot + 13 + sy * step
            if y >= foot + 4:
                b.put(sx * step, y, 8, BARK)
                if step > 3:
                    b.put(sx * step - sx, y, 8, TRIM)
                    b.put(sx * step - 2 * sx, y, 8, TRIM)
    b.put(0, foot + 13, 8, WOOD)
    b.prop("Sack_A", 3, foot, -3)
    b.prop("Sack_A", 4, foot, -2)
    b.prop("Hay_Bale_A", 3, foot, 3)
    b.prop("Barrel_A", -4, foot, 2)
    b.prop("Crate_A", 3, foot + 7, 1)
    b.prop("Bone_Pile_A", 1, foot + 7, 2)
    for y in (foot + 3, foot + 10):
        half = 6 if y < 9 else 5
        b.door("Window_Wood_2x3x1", 0, y, -half, NORTH)
    b.spot("Chests", (1, foot + 14, 2, NORTH), (2, foot + 7, -2, SOUTH))
    b.spot("Npcs", (0, 0, 11, SOUTH))
    b.spot("Creatures", (0, foot, 0), (1, foot + 7, 0), (6, 0, 10), (-6, 0, 10), (9, 0, 3))
    b.spot("PropSpots", (3, 0, 11))
    b.grow_ivy(26, 26, 51, (WALL,), 3)
    return b


def ruined(b, seed, line, spread, keep=0):
    """What fire and time left of a building: no walls above an uneven line, props without a hold gone, rubble around it."""
    rng = random.Random(seed)
    one, two = rng.random() * 6, rng.random() * 6
    for (x, y, z) in list(b.blocks):
        if y > keep and y > line + spread * math.sin(x * 0.4 + one) + spread * math.cos(z * 0.33 + two) + rng.randrange(2):
            b.blocks.pop((x, y, z))
    held = lambda p: any((p[1] + dx, p[2] + dy, p[3] + dz) in b.blocks for dx, dy, dz in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)))
    b.props = [p for p in b.props if (p[2] <= keep or held(p)) and not (p[2] > keep and p[0].startswith(("Bed", "Table", "Ladder", "Fence", "Rug", "Wardrobe", "Window", "Shelf")))]
    b.ivy = [vine for vine in b.ivy if all(tuple(cell) in b.blocks for cell in vine["Cells"])]
    for kind, places in b.spots.items():
        b.spots[kind] = [p for p in places if p[1] <= keep]
    taken = {(p[1] + c[0], p[2] + c[1], p[3] + c[2]) for p in b.props for c in (turned(cell, p[4]) for cell in CELLS.get(p[0], [(0, 0, 0)]))}
    spots = {(p[0] + dx, p[2] + dz) for places in b.spots.values() for p in places for dx in (-1, 0, 1) for dz in (-1, 0, 1)}
    for _ in range(26):
        x, z = rng.randrange(-b.radius[0] + 1, b.radius[0]), rng.randrange(-b.radius[1] + 1, b.radius[1])
        if (x, 0, z) not in b.blocks and (x, 0, z) not in taken and (x, z) not in spots and (x, -1, z) not in {k for k, v in b.blocks.items() if v == AIR}:
            taken.add((x, 0, z))
            b.prop(rng.choice(("Rubble_1x1x1_A", "Rubble_1x1x1_B", "Rubble_1x1x1_C", "Rubble_1x1x1_D")), x, 0, z)
    return b


def destroyed_smithy():
    return ruined(smithy("FeatureGroup_Secondary_Destroyed_BlacksmithHut"), 61, 4, 3)


def destroyed_windmill():
    return ruined(windmill("FeatureGroup_Secondary_Destroyed_Windmill"), 62, 9, 4, 2)


def ransacked_camp():
    """BC6UOK621g8 12:50 to 13:50: brown ground, broken carts, wheels, logs, smoke from a fire, stumps of the posts, shrubs at the edge where Barnaby hides."""
    b = Building("FeatureGroup_Secondary_Ransaked_Camp", 16, 16)
    rng = random.Random(71)
    patch(b, 72, 14, DIRT)
    for x0, z0 in ((-10, -8), (6, 5)):
        for x in range(x0, x0 + 7):
            for z in range(z0, z0 + 6):
                if x in (x0, x0 + 6) or z in (z0, z0 + 5):
                    high = rng.randrange(0, 5)
                    if high:
                        b.box(x, x, 0, high - 1, z, z, BARK if (x, z) in ((x0, z0), (x0 + 6, z0), (x0, z0 + 5), (x0 + 6, z0 + 5)) else WOOD)
                elif rng.random() < 0.5:
                    b.put(x, -1, z, WOOD)
    b.prop("Camp_Fire", 0, 0, 0)
    for name, x, z, yaw in (("Cart_Wood", 5, -6, EAST), ("Cart_A", -7, 6, 0), ("Wagon_Wheel_A", 2, -8, 0), ("Wagon_Wheel_A", -4, 9, EAST), ("Wagon_Wheel_A", 9, 0, 0), ("Tree_Log_A", -3, -4, 0),
                            ("Tree_Log_A", 4, 11, 0), ("Crate_A", 7, -7, 0), ("Barrel_A", -2, 5, 0), ("Log_Pile_A", -11, 2, 0), ("Sack_A", 1, -5, 0), ("Bone_Pile_A", 4, 3, 0), ("Shelter_Small_A", -9, -11, 0)):
        b.prop(name, x, 0, z, yaw)
    for _ in range(14):
        angle, far = rng.random() * 6.283, rng.uniform(12, 14)
        x, z = int(math.cos(angle) * far), int(math.sin(angle) * far)
        if (x, 0, z) not in b.blocks and not any(p[1] == x and p[3] == z for p in b.props) and math.hypot(x - 1, z + 13) > 2:
            b.prop(rng.choice(("Shrub_A", "Shrub_B", "Shrub_Fern_A")), x, 0, z)
    palisade(b, 73, [(x, z) for x in range(-15, 16) for z in (-15, 15) if rng.random() < 0.35 and abs(x) > 3] + [(x, z) for z in range(-14, 15) for x in (-15, 15) if rng.random() < 0.35], 1, 7)
    b.spot("Npcs", (1, 0, -13, SOUTH))
    b.spot("Creatures", (3, 0, -3), (-3, 0, 3), (0, 0, 8), (-5, 0, 0), (6, 0, 2))
    b.spot("PropSpots", (0, 0, 5))
    return b


def outline(cells):
    """The cells of an area that touch its outside."""
    return sorted((x, z) for x, z in cells if any((x + dx, z + dz) not in cells for dx in (-1, 0, 1) for dz in (-1, 0, 1)))


def graveyard():
    """fOX7zZI7uWM 1:43 to 2:41, plan from the map at 9:08: an angled iron fence with stone posts, a stone gate frame, slabs in the grass, statues and lamps, and the house over the stairs to the crypt."""
    b = Building("FeatureGroup_Secondary_Graveyard", 24, 26)
    rng = random.Random(801)
    ground = {(x, z) for x in range(-20, 10) for z in range(-24, 8)} | {(x, z) for x in range(-6, 22) for z in range(-6, 24)}
    for x, z in sorted(ground):
        b.put(x, -1, z, "TopLayer")
    for x0, z0, w, d in ((2, 14, 9, 9), (1, 6, 8, 8), (-3, -1, 9, 7), (-9, -8, 8, 7), (-12, -17, 6, 9), (-15, -3, 6, 5), (12, 5, 6, 6)):
        for x in range(x0, x0 + w):
            for z in range(z0, z0 + d):
                if (x, z) in ground and rng.random() < 0.8:
                    b.put(x, -1, z, PATH)
    edge = outline(ground)
    gate = 7
    corners = [(x, z) for x, z in edge if any((x + dx, z) in edge for dx in (1, -1)) and any((x, z + dz) in edge for dz in (1, -1))]
    posts = set(corners) | {(x, z) for x, z in edge if (x in (-20, -6, 9, 21) and (z + 24) % 7 == 0) or (z in (-24, -6, 7, 23) and (x + 20) % 7 == 0)}
    for x, z in edge:
        if z == 23 and abs(x - gate) <= 4:
            continue
        if (x, z) in posts:
            b.box(x, x, 0, 3, z, z, WALL)
            b.prop("Statue_Stone_A", x, 4, z, SOUTH)
        else:
            b.put(x, 0, z, TRIM)
            for y in range(1, 4):
                b.prop("Window_Jail_1x1x1", x, y, z, EAST if (x, z - 1) in edge or (x, z + 1) in edge else 0)
    for side in (-1, 1):
        x0, x1 = sorted((gate + side * 3, gate + side * 4))
        b.box(x0, x1, 0, 4, 22, 24, WALL)
        b.box(x0, x1, 0, 0, 22, 24, TRIM)
    b.box(gate - 5, gate + 5, 5, 5, 22, 24, TRIM)
    b.box(gate - 4, gate + 4, 6, 6, 22, 24, WALL)
    b.door("Door_Metal_Gate_Double", gate, 0, 23, SOUTH)

    x0, x1, z0, z1 = -8, 7, -23, -14
    b.box(x0, x1, -1, -1, z0, z1, TRIM)
    b.shell(x0, x1, 0, 5, z0, z1, WALL)
    for x in (x0, -3, 2, x1):
        for z in (z0, z1):
            b.box(x, x, 0, 5, z, z, TRIM)
    b.box(x0 - 1, x1 + 1, 6, 6, z0 - 1, z1 + 1, TRIM)
    b.box(x0, x1, 7, 7, z0, z1, WALL)
    middle = -18
    b.box(x0, x0, 0, 4, middle - 3, middle + 3, TRIM)
    b.box(x0, x0, 0, 3, middle - 2, middle + 2, None)
    b.door("Door_Metal_Gate_Double", x0, 0, middle, WEST)
    b.box(x1, x1, 2, 4, middle, middle, None)
    b.prop("Window_Metal_Tall_A", x1, 2, middle, EAST)
    for x in (-5, 0, 5):
        for z, yaw in ((z1, SOUTH), (z0, NORTH)):
            b.box(x, x, 2, 3, z, z, None)
            for y in (2, 3):
                b.prop("Window_Metal_A", x, y, z, yaw)
    for x in (-6, 0, 6):
        b.prop("Light_Wall_Candle", x, 3, z0 + 1, SOUTH)
        b.prop("Light_Wall_Candle", x, 3, z1 - 1, NORTH)
    b.entrances["Connecting_Room_Crypt_Top"] = [-3, 0, middle, 1, 0]

    for x, z in ((-16, -20), (-16, -12), (-13, -20), (-17, -2), (-11, 3), (16, -2), (17, 8), (17, 14), (12, 18), (-3, 15)):
        b.prop("Statue_Stone_B", x, 0, z, SOUTH)
    for x, z, high in ((-13, -9, 3), (13, 0, 3), (0, 10, 2), (-15, 5, 2), (18, 19, 3)):
        b.box(x, x + 1, 0, 0, z, z, WALL)
        b.box(x, x + 1, 1, high - 1, z, z, TRIM)
        b.prop("Cornice_Stone_A", x, high, z, SOUTH)
        b.prop("Cornice_Stone_A", x + 1, high, z, SOUTH)
    for x, z in ((-9, -10), (3, 3), (12, 12), (-5, 18), (19, 3), (-18, -9)):
        b.prop("Light_LampPost_A", x, 0, z)
    for x, z, yaw in ((-18, -5, EAST), (20, 8, WEST), (-5, 11, EAST), (0, 22, NORTH), (14, -5, SOUTH)):
        b.prop("Bench_Stone_A", x, 0, z, yaw)
    for x, z in ((-12, -1), (5, -3), (15, 11), (10, 4), (-3, 8)):
        b.box(x, x + rng.randrange(1, 3), 0, 0, z, z, WALL)
    for name, x, z, yaw in (("Cart_A", 0, -3, EAST), ("Wagon_Wheel_A", 11, 8, 0), ("Crate_A", 1, 1, 0), ("Light_GasLamp_A", 6, 1, 0), ("Light_GasLamp_A", -10, -4, 0), ("Bone_Pile_A", 14, 15, 0),
                            ("Bone_Pile_A", -14, -15, 0), ("Tree_Log_A", -16, 1, 0), ("Bone_Skull_A", 8, -1, 0)):
        b.prop(name, x, 0, z, yaw)
    held = {(p[1] + dx, p[3] + dz) for p in b.props for dx in (-1, 0, 1) for dz in (-1, 0, 1) if (dx, dz) == (0, 0) or p[0].startswith("Bench")} | {(x, z) for x, y, z in b.blocks if y == 0}
    for x, z in edge:
        for dx, dz in SIDES:
            at = (x + dx, z + dz)
            if at in ground and at not in held and at not in edge and rng.random() < 0.18 and abs(at[0] - gate) > 4:
                held.add(at)
                b.prop(rng.choice(("Shrub_A", "Shrub_B")), at[0], 0, at[1])
    b.spot("Creatures", (7, 0, 17), (4, 0, 8), (13, 0, 9), (-5, 0, 2), (-12, 0, -6))
    b.spot("Npcs", (7, 0, 14))
    b.spot("PropSpots", (7, 0, 11))
    b.grow_ivy(26, 14, 802, (WALL, TRIM), 0)
    return b


def titan_ruins_1():
    """fOX7zZI7uWM 9:34 to 11:10: black towers with ivy over a flat meadow, a slab with glyphs in front, a stone double door, one long hall with a lit line in the floor and the chest under a lamp at its end."""
    b = Building("FeatureGroup_Overground_Titan_Ruins_1", 20, 32)
    rng = random.Random(811)
    b.box(-19, 19, -1, -1, -31, 31, "TopLayer")
    for x in range(-13, 14):
        for z in range(-29, 19):
            wall = abs(x) > 9 or z < -26 or z > 15
            tower = abs(x) > 8 and ((z + 29) // 8) % 2 == 0
            high = (21 if tower else 15) + int(3 * math.sin(x * 0.8 + z * 0.5)) + rng.randrange(2)
            if wall:
                b.box(x, x, 0, high, z, z, TITAN)
    b.box(-9, 9, -1, -1, -26, 15, TITAN)
    for x in range(-9, 10):
        for z in range(-26, 16):
            open_sky = math.hypot((x - 1) / 4, (z + 12) / 7) < 1 + 0.2 * math.sin(x + z)
            if not open_sky:
                b.box(x, x, 14, 15, z, z, TITAN)
    for side in (-1, 1):
        x0, x1 = sorted((side * 6, side * 9))
        b.box(x0, x1, 0, 0, -26, 12, TITAN)
        for z in range(-22, 12, 7):
            x2, x3 = sorted((side * 6, side * 7))
            b.box(x2, x3, 1, 13, z, z + 1, TITAN)
            b.box(x2, x3, 5, 6, z, z + 1, GLYPH)
        for z in range(-18, 13, 7):
            b.box(side * 10, side * 10, 3, 5, z - 1, z + 1, None)
            b.prop("Light_Stone_Wall_3x3x1", side * 10, 5, z, WEST if side > 0 else EAST, TITAN_LAMP)
    for z in range(-20, 13):
        if z % 8 < 5 and rng.random() < 0.8:
            b.put(rng.choice((-1, 0, 0, 1)), -1, z, GLYPH)
    for z in (9, -1, -11):
        b.box(-3, 3, -1, -1, z - 3, z + 3, TITAN)
        b.box(-1, 1, -1, -1, z - 1, z + 1, None)
        b.prop("Light_Stone_Floor_3x1x3", 0, -1, z, 0, TITAN_LAMP)
    for step in range(3):
        b.box(-5 + step, 5 - step, step, step, -26, -20 - step, TITAN)
    b.box(-1, 1, 8, 10, -27, -27, None)
    b.prop("Light_Stone_Wall_3x3x1", 0, 10, -27, SOUTH, TITAN_LAMP)
    b.spot("Chests", (0, 3, -25, SOUTH))
    b.box(-4, 4, 0, 11, 16, 19, TITAN)
    b.box(-2, 2, 0, 7, 16, 19, None)
    b.door("Door_Stone_Double_5x8", 0, 0, 17, SOUTH)
    for x in (-4, 4):
        b.box(x, x, 3, 8, 19, 19, GLYPH)
    b.box(-13, 13, 0, 1, 19, 19, TITAN)
    b.box(-2, 2, 0, 1, 19, 19, None)
    for x, z, w, high in ((6, 26, 3, 7), (-12, 23, 4, 12), (15, 10, 4, 14), (-18, 4, 4, 10), (14, -18, 4, 9), (-18, -22, 3, 13), (13, 27, 3, 3)):
        for dx in range(w):
            for dz in range(2 if w == 3 else w):
                b.box(x + dx, x + dx, 0, high - rng.randrange(3), z + dz, z + dz, TITAN)
    for x, y in ((7, 2), (7, 3), (6, 4), (7, 4), (8, 5), (7, 5)):
        b.put(x, y, 27, GLYPH)
    b.box(-3, -1, -1, -1, 24, 26, None)
    b.prop("Light_Stone_Floor_3x1x3", -2, -1, 25, 0, TITAN_LAMP)
    b.spot("Creatures", (0, 0, 11), (-3, 0, 5), (3, 0, 0), (-2, 0, -7), (2, 0, -15))
    b.spot("Npcs", (0, 0, -16, SOUTH))
    b.spot("Bosses", (0, 0, -14))
    b.spot("PropSpots", (4, 0, 8))
    b.grow_ivy(60, 34, 812, (TITAN,), 1)
    return b


def crenels(b, cells, y, block=WALL):
    """A parapet over the cells, every other pair one block higher."""
    for x, z in cells:
        b.put(x, y, z, block)
        if (x + z) // 2 % 2 == 0:
            b.put(x, y + 1, z, block)


def ring(x0, x1, z0, z1):
    return [(x, z) for x in range(x0, x1 + 1) for z in range(z0, z1 + 1) if x in (x0, x1) or z in (z0, z1)]


def town_roof(b, x0, x1, z0, z1, y, high):
    """A hipped slate roof with a flat top."""
    for step in range(high):
        b.box(x0 + step, x1 - step, y + step, y + step, z0 + step, z1 - step, ROOF)
        if step + 1 < high:
            b.box(x0 + step + 1, x1 - step - 1, y + step, y + step, z0 + step + 1, z1 - step - 1, None)


def town_house(b, x0, x1, z0, z1, floor, eave, roof=8):
    """A stone foot with pale corners, planked upper walls between dark posts and a slate roof; one can stand on y floor."""
    b.box(x0, x1, 0, floor - 1, z0, z1, None)
    b.box(x0, x1, floor - 1, floor - 1, z0, z1, WOOD)
    b.shell(x0, x1, -1, floor + 3, z0, z1, WALL)
    b.shell(x0, x1, floor + 4, floor + 4, z0, z1, BARK)
    b.shell(x0, x1, floor + 5, eave - 1, z0, z1, TRIM)
    for x, z in ring(x0, x1, z0, z1):
        if (x - x0) % 6 == 0 and z in (z0, z1) or (z - z0) % 6 == 0 and x in (x0, x1):
            b.box(x, x, floor + 5, eave - 1, z, z, BARK)
    for x in (x0, x1):
        for z in (z0, z1):
            b.box(*sorted((x, x + (1 if x == x0 else -1))), 0, floor + 3, z, z, TRIM)
            b.box(x, x, 0, floor + 3, *sorted((z, z + (1 if z == z0 else -1))), TRIM)
    town_roof(b, x0 - 1, x1 + 1, z0 - 1, z1 + 1, eave, roof)


def castle_town():
    """BC6UOK621g8 2:06 to 5:46, plan from the map at 4:15: "Fortified Town". A drawbridge and a gatehouse in the east, two timbered halls with iron gates, a blue court, the round tower, the chequered hall, stairs up to the rampart of the keep, and the stairwell in the great hall that leads under the town."""
    b = Building("FeatureGroup_Overground_CastleTown", 73, 43)
    rng = random.Random(601)

    x0, x1, z0, z1 = -51, -5, -41, 5
    b.box(x0, x1, -1, -1, z0, z1, WALL)
    for depth in range(2):
        b.shell(x0 + depth, x1 - depth, 0, 8, z0 + depth, z1 - depth, WALL)
    b.box(x0, x1, 8, 8, z0, z1, WALL)
    b.box(x0, x1, 9, 12, z0, z0 + 5, WALL)
    b.box(x0, x0 + 5, 9, 12, z0, z1 - 7, WALL)
    b.box(-46, -10, 9, 12, -36, -35, WALL)
    for step in range(4):
        b.box(x0 + 2, x0 + 5, 9, 12 - step, z1 - 7 + step, z1 - 7 + step, WALL)
        b.box(x1 - 4, x1 - 2, 9, 12 - step, z0 + 6 + step, z0 + 6 + step, WALL)
    for x, z in ring(x0, x1, z0, z1):
        high = 13 if z <= z0 + 5 or x == x0 and z <= z1 - 7 else 9
        b.box(x, x, 8, high - 1, z, z, WALL)
        crenels(b, [(x, z)], high)
    for x in (x0, x1):
        for z in (z0, z1):
            b.box(x, x, 0, 7, z, z, TRIM)
    for at in range(-43, 0, 9):
        for x, z in ((x0, at + 2), (x1, at + 2), (at - 2, z0), (at - 2, z1)):
            b.box(x, x, 0, 7, z, z, TRIM)

    hx0, hx1, hz0, hz1 = -45, -11, -35, -1
    b.shell(hx0, hx1, 9, 20, hz0, hz1, WALL)
    b.box(hx0 + 1, hx1 - 1, 12, 12, hz0 + 1, hz1 - 1, WOOD)
    for x in (hx0, hx1):
        for z in (hz0, hz1):
            b.box(x, x, 9, 20, z, z, TRIM)
    for x in range(-39, -12, 8):
        for z, yaw in ((hz0, NORTH), (hz1, SOUTH)):
            if z == hz1 or x not in (-31, -23):
                b.door("Window_Metal_2x3x1", x, 16, z, yaw)
    for z in range(-31, -2, 7):
        for x, yaw in ((hx0, WEST), (hx1, EAST)):
            b.door("Window_Metal_2x3x1", x, 16, z, yaw)
    b.door("Door_Metal_Gate_Double", -28, 13, hz0, NORTH)
    town_roof(b, hx0 - 1, hx1 + 1, hz0 - 1, hz1 + 1, 21, 9)
    for x in (-37, -19):
        for z in (-26, -17):
            b.box(x, x, 13, 20, z, z, BARK)
    for z in (-26, -17):
        b.box(hx0 + 1, hx1 - 1, 20, 20, z, z, BARK)
    for gx in (-42, -17):
        for x in range(gx, gx + 5):
            for z in range(-31, -20):
                b.put(x, 12, z, None)
                b.put(x, 11, z, WALL)
                b.prop("Sewer_Grate_A", x, 12, z)
    b.box(-31, -25, 29, 36, -21, -15, TRIM)
    b.box(-30, -26, 30, 35, -20, -16, None)
    for x, z in ((-33, -18), (-23, -18), (-28, -23), (-28, -13)):
        b.box(x - (abs(x + 28) < 2), x + (abs(x + 28) < 2), 29, 36, z - (abs(z + 18) < 2), z + (abs(z + 18) < 2), TRIM)
    for x, z in ((-32, -18), (-24, -18), (-28, -22), (-28, -14)):
        b.box(x - (abs(x + 28) < 2), x + (abs(x + 28) < 2), 29, 36, z - (abs(z + 18) < 2), z + (abs(z + 18) < 2), TRIM)
    crenels(b, ring(-31, -25, -21, -15), 37, TRIM)

    sx0, sx1, sz0, sz1 = -37, -21, -13, -5
    b.shell(sx0, sx1, 0, 12, sz0, sz1, WALL)
    b.box(sx0 + 1, sx1 - 1, 8, 12, sz0 + 1, sz1 - 1, None)
    b.box(sx0 + 1, sx1 - 1, -1, -1, sz0 + 1, sz1 - 1, TRIM)
    b.box(-36, -28, 0, 5, -12, -10, WALL)
    b.box(-36, -32, 0, 5, -9, -6, WALL)
    for step in range(6):
        b.box(-22 - step, -22 - step, 0, 11 - step, -12, -10, WALL)
    for step in range(5):
        b.box(-31 + step, -31 + step, 0, 4 - step, -9, -6, WALL)
    for x in range(sx0, sx1 + 1):
        b.prop("Fence_Wood_A", x, 13, sz1)
        b.prop("Fence_Wood_A", x, 13, sz0)
    for z in range(sz0 + 1, sz1):
        b.prop("Fence_Wood_A", sx0, 13, z, EAST)
        if z > -10:
            b.prop("Fence_Wood_A", sx1, 13, z, EAST)
    for x, y in ((-34, 8), (-24, 3)):
        b.prop("Light_Wall_Candle", x, y, sz1 - 1, NORTH)
    b.entrances["Connecting_Room_Basement_Top"] = [-21, 0, -8, 1, 0]
    for name, x, z in (("Barrel_A", -43, -4), ("Barrel_B", -42, -4), ("Crate_A", -43, -5), ("Barrel_Large_A", -13, -4), ("Crate_A", -14, -4), ("Barrel_A", -13, -6), ("Tableware_Metal", -22, -31)):
        b.prop(name, x, 13, z)
    for x, z in ((-37, -25), (-19, -25), (-37, -16), (-19, -16)):
        b.prop("Light_Wall_Candle", x, 16, z, SOUTH)

    cx, cz = -38, 28
    for x in range(cx - 13, cx + 14):
        for z in range(cz - 13, cz + 14):
            far = math.hypot(x - cx, z - cz)
            if far > 13.4:
                continue
            b.put(x, -1, z, WALL)
            b.put(x, 2, z, WOOD)
            if far > 11.4:
                b.box(x, x, 0, 17, z, z, WALL)
                b.put(x, 8, z, TRIM)
            elif math.hypot(x - cx - 1, z - cz) > 6:
                b.put(x, 9, z, WOOD)
            b.put(x, 17, z, TRIM)
            if far > 12.4:
                crenels(b, [(x, z)], 18, TRIM)
    for low in (5, 12):
        b.box(cx - 1, cx + 1, low, low + 2, cz + 11, cz + 13, None)
        b.box(cx - 13, cx - 11, low, low + 2, cz - 1, cz + 1, None)
    for step in range(6):
        b.box(cx - 9 + step, cx - 9 + step, 3, 3 + step, cz - 7, cz - 6, WOOD)
    b.box(cx - 9, cx - 4, 9, 9, cz - 7, cz - 6, None)
    for step in range(3):
        b.box(cx - 7, cx + 3, 3, 3 + step, cz + 7 + step, cz + 7 + step, WOOD)
    for x in (cx - 5, cx + 3):
        b.prop("Bench_A", x, 3, cz + 2)
        b.prop("Bench_A", x, 3, cz + 4)
    b.prop("Table_1x2_A", cx, 3, cz - 3)
    b.prop("Light_CandleStick_Small", cx, 4, cz - 3)
    b.prop("Chest_Major_Wood", cx - 9, 3, cz + 1, EAST)
    b.prop("Chest_Major_Wood", cx + 9, 10, cz - 1, WEST)
    b.prop("Light_Hanging_Chandelier_3x3x3", cx + 1, 16, cz)
    for x, z, yaw in ((cx, cz - 11, SOUTH), (cx - 11, cz + 2, EAST), (cx, cz + 11, NORTH)):
        b.prop("Light_Wall_Candle", x + 3 * (z == cz + 11), 6, z - (z == cz + 11), yaw)

    b.box(-26, -7, -1, 2, 22, 34, WALL)
    for z in (22, 34):
        crenels(b, [(x, z) for x in range(-24, -6)], 3)
    b.box(-28, -24, 0, 9, 24, 32, WALL)
    b.box(-28, -24, 9, 9, 24, 32, TRIM)
    b.box(-24, -24, 0, 8, 24, 25, TRIM)
    b.box(-24, -24, 0, 8, 31, 32, TRIM)
    b.box(-29, -24, 3, 6, 26, 30, None)
    b.box(-29, -24, 2, 2, 26, 30, WOOD)
    b.door("Door_Metal_Gate_Double", -24, 3, 28, EAST)
    b.prop("Light_Wall_Candle", -23, 8, 28, EAST)
    for x, z in ((-20, 24), (-17, 23), (-12, 24), (-10, 33), (-18, 32), (-21, 33), (-14, 32), (-9, 24)):
        b.prop(rng.choice(("Shrub_A", "Shrub_B")), x, 3, z)

    ax0, ax1, az0, az1 = -6, 13, 12, 36
    town_house(b, ax0, ax1, az0, az1, 3, 13)
    b.box(ax0 + 1, ax1 - 1, 8, 8, az0 + 1, az1 - 1, WOOD)
    for z in (24, 32):
        b.box(ax0 + 1, ax1 - 1, 3, 7, z, z, TRIM)
        for x in (-3, 3, 9):
            b.box(x, x, 3, 7, z, z, BARK)
    b.box(-1, 1, 3, 5, 24, 24, None)
    b.box(6, 8, 3, 5, 32, 32, None)
    for x, yaw in ((ax0, WEST), (ax1, EAST)):
        b.box(x, x, 3, 7, 25, 25, TRIM)
        b.box(x, x, 3, 7, 31, 31, TRIM)
        b.door("Door_Metal_Gate_Double", x, 3, 28, yaw)
    for x in (-4, 2, 8):
        b.door("Window_Boarded_Large", x, 4, az0, NORTH)
        b.door("Window_Boarded_Large", x, 4, az1, SOUTH)
        for z, yaw in ((az0, NORTH), (az1, SOUTH)):
            b.door("Window_Wood_2x3x1", x, 9, z, yaw)
    for x, yaw in ((ax0, WEST), (ax1, EAST)):
        for z in (15, 21, 27):
            if x == ax0 or z == 15:
                b.door("Window_Wood_2x3x1", x, 9, z, yaw)
    for x in (-4, 4, 10):
        b.prop("Light_Wall_Candle", x, 6, 31, NORTH)
    for name, x, z in (("Crate_A", -4, 14), ("Crate_A", -4, 15), ("Barrel_A", -3, 14), ("Barrel_B", 11, 14), ("Barrel_A", 11, 34), ("Crate_A", 10, 34), ("Table_1x2_A", 4, 17), ("Books_Stack_A", 4, 34)):
        b.prop(name, x, 3, z)
    b.prop("Bed_Rustic_A", -3, 3, 20)
    b.prop("Light_Candle_Cluster_A", 11, 3, 22)
    b.prop("Light_Candle_Cluster_A", -4, 3, 34)
    for step in range(5):
        b.box(3 + step, 3 + step, 3, 3 + step, 22, 23, WOOD)
    b.box(3, 7, 8, 8, 22, 23, None)
    b.box(2, 6, 20, 26, 20, 24, WOOD)
    b.box(3, 5, 22, 25, 20, 24, None)
    b.box(2, 6, 22, 25, 21, 23, None)
    town_roof(b, 1, 7, 19, 25, 27, 4)
    b.box(4, 4, 31, 33, 22, 22, BARK)

    bx0, bx1, bz0, bz1 = 14, 42, 9, 37
    town_house(b, bx0, bx1, bz0, bz1, 3, 15)
    b.box(bx0, bx0, 3, 8, 24, 32, TRIM)
    b.box(bx0, bx0, 3, 6, 26, 30, None)
    b.box(bx0 + 1, bx1 - 1, 9, 9, bz0 + 1, bz0 + 7, WOOD)
    b.box(bx0 + 1, bx0 + 5, 9, 9, bz0 + 8, 23, WOOD)
    for x in range(bx0 + 6, bx1):
        b.prop("Fence_Wood_A", x, 10, bz0 + 7)
    for z in range(bz0 + 8, 24):
        b.prop("Fence_Wood_A", bx0 + 5, 10, z, EAST)
    for x in (20, 27, 34):
        b.box(x, x, 3, 8, bz0 + 7, bz0 + 7, BARK)
        b.box(x, x, 15, 15, bz0 + 1, bz1 - 1, BARK)
    for step in range(6):
        b.box(bx0 + 1, bx0 + 3, 3, 3 + step, 23 - step + 1, 23 - step + 1, WOOD)
    b.box(bx0 + 1, bx0 + 3, 9, 9, 19, 23, None)
    for z in (19, 20, 21, 22, 23):
        b.prop("Fence_Wood_A", bx0 + 4, 10, z, EAST)
    b.box(bx1, bx1, 3, 8, 21, 29, TRIM)
    b.door("Door_Metal_Gate_Double", bx1, 3, 25, EAST)
    for x in (18, 25, 32, 38):
        for z, yaw in ((bz0, NORTH), (bz1, SOUTH)):
            b.door("Window_Wood_2x3x1", x, 10, z, yaw)
            b.door("Window_Shutter_B", x, 4, z, yaw)
    for x in (22, 30, 38):
        b.prop("Hanging_Bunting_Tudor_Flag", x, 8, bz0 + 8, SOUTH)
        b.prop("Light_Wall_Candle", x, 6, bz1 - 1, NORTH)
    for x, z in ((21, 20), (27, 20), (33, 20)):
        b.prop("Table_Tudor_2x2", x, 3, z)
        b.prop("Bench_Tudor", x, 3, z + 3)
    b.prop("Light_Hanging_Chandelier_3x3x3", 27, 14, 24)
    for name, x, z in (("Barrel_Large_A", 16, 11), ("Barrel_Large_A", 17, 11), ("Barrel_With_Tap", 18, 11), ("Crate_A", 40, 11), ("Crate_A", 39, 11), ("Counter_Tudor_5x1x1", 30, 12), ("Barrel_A", 40, 35), ("Barrel_B", 39, 35), ("Crate_A", 16, 35)):
        b.prop(name, x, 3, z)
    b.prop("Bed_Tudor", 38, 10, 12, SOUTH)
    b.prop("Wardrobe_Tudor", 26, 10, 10)

    gx0, gx1, gz0, gz1 = 43, 54, 17, 33
    b.box(gx0, gx1, -1, 14, gz0, gz1, WALL)
    b.box(gx0, gx1, 15, 15, gz0 - 1, gz1 + 1, TRIM)
    b.box(gx0 + 1, gx1 - 1, 9, 13, gz0 + 1, gz1 - 1, None)
    b.box(gx0, gx1, 3, 7, 22, 28, None)
    b.box(gx0, gx1, 2, 2, 22, 28, WOOD)
    crenels(b, ring(gx0, gx1, gz0 - 1, gz1 + 1), 16, TRIM)
    for z in (gz0, gz0 + 1, gz1 - 1, gz1):
        b.box(gx1, gx1, 0, 14, z, z, TRIM)
    for z in (21, 29):
        b.box(gx1, gx1, 0, 8, z, z, TRIM)
    b.box(gx1, gx1, 8, 8, 21, 29, TRIM)
    b.box(gx1, gx1, 9, 14, 20, 30, TRIM)
    for z in (22, 24, 26, 28):
        b.box(gx1, gx1, 10, 12, z, z, None)
    b.box(gx1 - 1, gx1 - 1, 3, 7, 22, 22, WALL)
    b.box(gx1 - 1, gx1 - 1, 3, 7, 28, 28, WALL)
    b.door("Door_Metal_Gate_Double", gx1 - 1, 3, 25, EAST)
    b.box(gx1 - 1, gx1 - 1, 7, 7, 22, 28, WALL)
    for z in (21, 29):
        b.prop("Light_Wall_Candle", gx1 + 1, 5, z, EAST)
        b.prop("Light_Wall_Candle", 48, 6, z - (z == 21) * -1 - (z == 29), SOUTH if z == 21 else NORTH)
    b.box(55, 69, 2, 2, 22, 28, WOOD)
    b.box(66, 70, -1, 1, 21, 29, WALL)
    b.box(55, 56, -1, 1, 21, 29, WALL)
    for z in (21, 29):
        b.box(66, 70, 2, 3, z, z, TRIM)
    b.box(70, 70, 2, 2, 22, 28, WALL)
    b.box(71, 71, 0, 1, 22, 28, WALL)
    b.box(72, 72, 0, 0, 22, 28, WALL)
    for z in (22, 28):
        for step in range(6):
            b.prop("Link_Chain", 55 + step, 9 - step, z)

    qx0, qx1, qz0, qz1 = -43, -9, 6, 17
    for x in range(qx0, qx1 + 1):
        for z in range(qz0, qz1 + 1):
            inside = math.hypot(x - cx, z - cz) <= 13.4
            if inside:
                continue
            b.box(x, x, -1, 1, z, z, WALL)
            b.put(x, 2, z, TRIM if (x // 2 + z // 2) % 2 else PATH)
            if x in (qx0, qx1) or z in (qz0, qz1):
                b.box(x, x, 3, 9, z, z, WALL)
            if x <= -22:
                b.put(x, 10, z, ROOF)
                if qx0 < x < -23 and qz0 < z < qz1:
                    b.put(x, 11, z, ROOF)
    crenels(b, [(x, qz1) for x in range(-21, qx1 + 1)] + [(qx1, z) for z in range(qz0, qz1)], 10)
    for y in range(3, 7):
        for x in range(cx - 1, cx + 2):
            for z in range(15, 19):
                b.put(x, y, z, None)
    b.box(cx - 1, cx + 1, 2, 2, 15, 18, WOOD)
    b.box(-22, -22, 3, 9, qz0 + 1, qz1 - 1, WOOD)
    b.box(-22, -22, 3, 6, 10, 13, None)
    for step in range(6):
        b.box(-19 + step, -19 + step, 3, 3 + step, qz0 + 1, qz0 + 3, WALL)
    b.box(-13, qx1 - 1, 3, 8, qz0 + 1, qz0 + 3, WALL)
    b.box(-13, -10, 9, 11, z1 - 1, qz0, None)
    b.prop("Chest_Major_Wood", -11, 3, 14, WEST)
    for x, z in ((-33, 7), (-27, 7), (-25, 16)):
        b.prop("Light_Wall_Candle", x, 6, z, SOUTH if z == 7 else NORTH)
    for name, x, z in (("Table_1x2_A", -30, 9), ("Chair_A", -30, 10), ("Barrel_A", -41, 7), ("Crate_A", -40, 7), ("Shrub_A", -18, 15), ("Shrub_B", -16, 16), ("Shrub_A", -13, 16), ("Shrub_B", -20, 12)):
        b.prop(name, x, 3, z)

    b.box(-4, 13, 0, 8, -16, -1, WALL)
    b.box(-1, 10, 0, 5, -16, -1, None)
    b.box(-4, 13, -1, -1, -16, -1, WALL)
    for z in (-16, -1):
        crenels(b, [(x, z) for x in range(-4, 14)], 9)
        for x in (-4, -1, 10, 13):
            b.box(x, x, 0, 7, z, z, TRIM)
    b.box(x1, x1, 9, 11, -11, -6, None)
    town_house(b, 14, 33, -20, -1, 9, 18, 7)
    b.box(14, 14, 9, 12, -12, -5, TRIM)
    b.door("Door_Tudor_Double", 14, 9, -8, WEST)
    for x in (18, 23, 28):
        for z, yaw in ((-20, NORTH), (-1, SOUTH)):
            b.door("Window_Metal_2x3x1", x, 14, z, yaw)
    for z in (-16, -10, -4):
        b.door("Window_Metal_2x3x1", 33, 14, z, EAST)
    b.prop("Bed_Tudor", 30, 9, -17, SOUTH)
    b.prop("Table_Tudor_2x2", 23, 9, -10)
    b.prop("Chair_Tudor", 21, 9, -10)
    b.prop("BookShelf_Tudor", 20, 9, -19)
    b.prop("Rug_Large_A", 27, 9, -6)
    b.prop("Chest_Major_Cotton", 31, 9, -4, WEST)
    b.prop("Light_Hanging_Chandelier_3x3x3", 23, 17, -10)
    b.box(15, 32, 18, 18, -10, -10, BARK)

    b.box(-65, -52, -1, 12, -10, 2, WALL)
    crenels(b, [(x, z) for x, z in ring(-65, -52, -10, 2) if x != -52], 13)
    for x, z in ((-65, -10), (-65, 2)):
        b.box(x, x, 0, 12, z, z, TRIM)
    b.box(x0, x0, 13, 14, -9, -5, None)
    for x, z in ((-49, -2), (-48, -20), (-47, -30), (-12, 2), (-25, 3), (-40, 2), (-7, -14), (-8, -25), (-60, -8), (-62, 0)):
        high = 13 if z <= z0 + 5 or x <= x0 + 5 and z <= z1 - 7 else 9
        if (x, high, z) not in b.blocks:
            b.prop(rng.choice(("Shrub_A", "Shrub_B", "Light_Candle_Cluster_A")), x, high, z)
    for x, y, z, yaw in ((-20, 12, 0, SOUTH), (-36, 12, 0, SOUTH), (-10, 12, -8, EAST), (-10, 12, -20, EAST), (-46, 16, -12, WEST), (-46, 16, -26, WEST), (-33, 16, -36, NORTH), (-22, 16, -36, NORTH)):
        b.prop("Light_Wall_Candle", x, y, z, yaw)

    b.spot("Creatures", (27, 3, 29), (0, 3, 28), (-15, 3, 28), (-36, 3, 27), (-25, 9, 2))
    b.spot("PropSpots", (24, 3, 32))
    b.spot("Npcs", (36, 3, 32))
    b.grow_ivy(44, 26, 602, (WALL,), 0)
    return b


BUILDINGS = [woodcutter_hut, tavern_inn, tree_stump, titan_ruins_3, cathedral_pristine, library_tower, titan_temple, titan_shrine, cathedral_vault,
             arrival_camp, built_camp, settled_camp, smithy, windmill, destroyed_smithy, destroyed_windmill, ransacked_camp,
             graveyard, titan_ruins_1, castle_town]


def main():
    data = {}
    for make in BUILDINGS + ROOMS:
        building = make()
        data[building.name] = building.data()
        print(f"{building.name}: {len(building.blocks)} blocks, {len(building.props)} props, {data[building.name]['Height']} high")
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, separators=(",", ":"))
        f.write("\n")
    print(f"{os.path.getsize(OUT) // 1024} KB -> {OUT}")


if __name__ == "__main__":
    main()
