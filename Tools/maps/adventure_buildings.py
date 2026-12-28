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


BUILDINGS = [woodcutter_hut, tavern_inn, tree_stump]


def main():
    data = {}
    for make in BUILDINGS:
        building = make()
        data[building.name] = building.data()
        print(f"{building.name}: {len(building.blocks)} blocks, {len(building.props)} props, {data[building.name]['Height']} high")
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, separators=(",", ":"))
        f.write("\n")
    print(f"{os.path.getsize(OUT) // 1024} KB -> {OUT}")


if __name__ == "__main__":
    main()
