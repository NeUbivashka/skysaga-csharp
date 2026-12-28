import json
import math
import os
import random
import re

from targets import GAME

OUT = os.path.join(GAME, "Data", "AdventureBuildings.json")
AIR, WALL, TRIM, WOOD, WOOD_2, BARK, LEAVES, GLASS, PATH, METAL = "Air", "Stone_1", "Stone_2", "Wood_1", "Wood_2", "Biome_1", "Biome_2", "Glass", "Path", "Metal_1"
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
                if at[1] < 0:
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
            "Ivy": self.ivy, **self.spots, "Nested": self.nested, "Entrances": self.entrances,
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
    b = end_chamber("Underworld_Basement_LandMark_Room_Boss", light="Light_Brazier_A")
    for x in (-8, -4, 2):
        b.prop("Barrel_A", x, 0, 9)
        b.prop("Crate_A", x, 0, -9)
        b.prop("Crate_B", x + 1, 1, -9)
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

BUILDINGS = [woodcutter_hut, tavern_inn, tree_stump, titan_ruins_3, cathedral_pristine, library_tower]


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
