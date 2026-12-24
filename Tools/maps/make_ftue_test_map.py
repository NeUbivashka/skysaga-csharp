import json
import os

from targets import GAME
OUT = os.path.join(GAME, "Data", "FtueOldCityTest.json")

SIZE_CHUNKS = (6, 4, 6)
TOP = 40
BASE = TOP - 6

DIRT = 0
GRASS = 81
STONE_YELLOW = 4
STONE_WHITE = 9
SAND_YELLOW = 24
STONE_GREY = 26
ROCK_BROWN = 27
WOOD = 5
WOOD_DARK = 32
WATER = 50
AIR = None


class Map:
    def __init__(self):
        self.voxels = {}
        self.entities = []

    def box(self, x0, x1, y0, y1, z0, z1, block):
        for x in range(min(x0, x1), max(x0, x1) + 1):
            for y in range(min(y0, y1), max(y0, y1) + 1):
                for z in range(min(z0, z1), max(z0, z1) + 1):
                    if block is AIR:
                        self.voxels.pop((x, y, z), None)
                    else:
                        self.voxels[(x, y, z)] = block

    def ground(self, x0, x1, z0, z1, surface, top=TOP):
        self.box(x0, x1, BASE, top - 2, z0, z1, ROCK_BROWN)
        self.box(x0, x1, top - 1, top - 1, z0, z1, DIRT if surface == GRASS else surface)
        self.box(x0, x1, top, top, z0, z1, surface)

    def walls(self, x0, x1, z0, z1, height, block, top=TOP):
        self.box(x0, x1, top + 1, top + height, z0, z0, block)
        self.box(x0, x1, top + 1, top + height, z1, z1, block)
        self.box(x0, x0, top + 1, top + height, z0, z1, block)
        self.box(x1, x1, top + 1, top + height, z0, z1, block)

    def opening(self, x0, x1, z0, z1, height=4, top=TOP):
        self.box(x0, x1, top + 1, top + height, z0, z1, AIR)

    def entity(self, name, x, z, y=TOP + 1, **extra):
        self.entities.append({"name": name, "x": x, "y": y, "z": z, **extra})

    def tree(self, x, z, seed, kind="ForestTree"):
        self.entity("Tree", x, z, treeType=kind, seed=seed)


def courtyard(m):
    m.ground(20, 58, 16, 56, STONE_YELLOW)
    m.box(24, 54, TOP, TOP, 20, 52, SAND_YELLOW)
    m.box(36, 42, TOP - 3, TOP, 33, 39, AIR)
    m.box(36, 42, TOP - 4, TOP - 4, 33, 39, STONE_GREY)
    m.walls(20, 58, 16, 56, 14, STONE_YELLOW)
    for x0 in (24, 33, 45):
        m.box(x0, x0 + 6, TOP + 5, TOP + 5, 17, 19, WOOD)
        m.box(x0, x0 + 6, TOP + 5, TOP + 5, 53, 55, WOOD)
    for z0 in (22, 34, 44):
        m.box(21, 23, TOP + 5, TOP + 5, z0, z0 + 6, WOOD)
        m.box(55, 57, TOP + 5, TOP + 5, z0, z0 + 6, WOOD)
    m.opening(35, 43, 56, 56, height=8)

    m.entity("Player", 39, 26, yaw=0)
    m.entity("OldCity_GladiatorSpawner_1", 39, 30, yaw=180)
    m.entity("OldCity_Trigger_CourtYard", 39, 50, bounds=[9, 4, 2])
    for x, z in ((26, 24), (52, 24), (26, 48), (52, 48)):
        m.entity("Barrel_A", x, z)
    m.entity("Crate_A", 27, 24)
    m.entity("Crate_A", 51, 48)


def street(m):
    m.ground(32, 46, 57, 104, STONE_YELLOW)
    m.box(35, 43, TOP, TOP, 57, 104, SAND_YELLOW)
    m.walls(32, 46, 57, 104, 12, STONE_YELLOW)
    m.opening(35, 43, 57, 57, height=8)
    for z in range(62, 100, 8):
        m.box(33, 33, TOP + 1, TOP + 9, z, z, WOOD_DARK)
        m.box(45, 45, TOP + 1, TOP + 9, z, z, WOOD_DARK)
    for step in range(4):
        m.box(33, 34, TOP + 1, TOP + 1 + step, 70 + step, 70 + step, STONE_WHITE)
    m.box(33, 45, TOP + 1, TOP + 6, 94, 98, STONE_GREY)
    m.box(36, 42, TOP + 7, TOP + 9, 95, 97, STONE_GREY)

    m.entity("OldCity_Trigger_ShieldBeam_Fall", 39, 80, bounds=[6, 4, 2])
    m.entity("OldCity_Trigger_InFrontOfBeam", 39, 90, bounds=[6, 4, 2])
    m.entity("PickupEntitySpawner", 41, 88)
    m.entity("Hub_Beam_OldCity", 39, 100, y=TOP + 10)
    m.entity("Barrel_A", 36, 66)
    m.entity("Crate_A", 42, 74)


def storage_room(m):
    m.ground(47, 72, 76, 94, WOOD)
    m.walls(46, 72, 75, 95, 7, STONE_WHITE)
    m.box(46, 72, TOP + 8, TOP + 8, 75, 95, WOOD_DARK)
    m.opening(46, 46, 83, 85, height=4)
    m.opening(45, 45, 83, 85, height=4)
    m.box(60, 60, TOP + 1, TOP + 7, 76, 94, STONE_WHITE)
    m.opening(60, 60, 84, 84, height=3)

    m.entity("OldCity_Trigger_EnterStorageRoom", 49, 84, bounds=[2, 4, 2])
    m.entity("Collapsed_Doorway", 60, 84, yaw=90)
    for x, z in ((50, 92), (54, 92), (57, 78)):
        m.entity("Crate_A", x, z)
    m.entity("Barrel_A", 58, 92)
    m.entity("Trigger_Generic", 62, 84, proximity="OldCity_Trigger_EnterRoom", bounds=[1, 4, 4])
    m.entity("LogicNetwork_Input_PressurePad_Large", 66, 84, bounds=[2, 2, 2])
    m.opening(72, 72, 83, 85, height=4)
    m.entity("LogicNetwork_Output_Door", 72, 84, yaw=90)
    m.entity("Trigger_Generic", 75, 84, proximity="OldCity_Trigger_ExitRoom", bounds=[1, 4, 3])


def garden(m):
    m.ground(73, 124, 64, 112, GRASS)
    m.box(73, 124, TOP, TOP, 86, 90, SAND_YELLOW)
    m.box(96, 102, TOP, TOP, 64, 112, SAND_YELLOW)
    m.box(93, 105, TOP + 1, TOP + 1, 82, 94, STONE_WHITE)
    m.box(96, 102, TOP + 2, TOP + 2, 85, 91, STONE_WHITE)
    m.box(98, 100, TOP + 2, TOP + 2, 87, 89, WATER)
    for x, z, seed in ((80, 70, 3), (86, 104, 5), (114, 70, 7), (118, 104, 11), (80, 100, 13), (112, 96, 17)):
        m.tree(x, z, seed)

    m.entity("OldCity_Fountain_Checkpoint", 99, 82, y=TOP + 2)
    m.entity("OldCity_GladiatorSpawner_2", 99, 86, y=TOP + 3, yaw=270)
    m.entity("FTUE_CityGuard_Fighter", 106, 88, yaw=270)
    for x, z in ((94, 81), (104, 81), (94, 95), (104, 95)):
        m.entity("Bench_Stone_A", x, z, y=TOP + 2)


def left_wing(m):
    m.ground(92, 106, 113, 127, WOOD)
    m.walls(91, 107, 113, 127, 6, STONE_YELLOW)
    m.opening(96, 102, 113, 113, height=5)
    m.opening(97, 101, 127, 127, height=5)
    m.box(103, 106, TOP + 1, TOP + 3, 120, 126, STONE_YELLOW)
    m.box(104, 106, TOP + 4, TOP + 4, 122, 125, STONE_YELLOW)

    m.ground(92, 106, 137, 156, WOOD)
    m.walls(91, 107, 137, 156, 7, STONE_WHITE)
    m.opening(97, 101, 137, 137, height=5)
    m.opening(97, 101, 156, 156, height=5)

    m.ground(88, 112, 157, 176, WOOD)

    m.entity("OldCity_LeftWing_Checkpoint", 99, 116)
    m.entity("OldCity_PuzzleStonePile", 104, 123)
    m.entity("OldCity_PuzzleBridge", 99, 132, y=TOP, bounds=[3, 2, 5])
    m.entity("OldCity_Trigger_CrossBridge", 99, 139, bounds=[5, 4, 2])
    m.entity("HUB_NPC_Crafter_OldCity", 99, 150, yaw=180)
    m.entity("FTUE_Rawbone_Rogue", 95, 145, yaw=90)
    m.entity("FTUE_Rawbone_Fighter", 103, 145, yaw=270)
    m.entity("Airship", 100, 168, y=TOP + 3)


def right_wing(m):
    m.ground(126, 134, 85, 91, STONE_YELLOW)
    m.ground(135, 168, 70, 108, STONE_YELLOW)
    m.walls(134, 169, 69, 109, 10, STONE_YELLOW)
    m.opening(134, 134, 85, 91, height=5)
    m.opening(169, 169, 82, 94, height=6)
    m.box(150, 156, TOP + 1, TOP + 1, 72, 76, STONE_WHITE)

    m.ground(170, 171, 85, 91, WOOD)
    m.ground(172, 186, 76, 100, WOOD)
    m.box(174, 184, TOP + 1, TOP + 3, 98, 100, WOOD_DARK)
    m.box(174, 184, TOP + 1, TOP + 3, 76, 78, WOOD_DARK)

    m.entity("OldCity_Trigger_Jump", 130, 88, bounds=[2, 4, 3])
    m.entity("OldCity_RightWing_Checkpoint", 138, 88)
    m.entity("HUB_NPC_Explorer_OldCity", 160, 88, yaw=270)
    m.entity("FTUE_Rawbone_Rogue", 154, 82, yaw=90)
    m.entity("FTUE_Rawbone_Rogue", 154, 94, yaw=90)
    m.entity("FTUE_Rawbone_Fighter", 150, 88, yaw=90)
    m.entity("FTUE_Rawbone_Archer", 164, 100, yaw=180)
    m.entity("Barrel_A", 176, 88)
    m.entity("Crate_A", 180, 84)


def main():
    m = Map()
    courtyard(m)
    street(m)
    storage_room(m)
    garden(m)
    left_wing(m)
    right_wing(m)

    data = {
        "mapSizeChunks": dict(zip("xyz", SIZE_CHUNKS)),
        "biomeName": "Forest",
        "gameMode": 1,
        "voxels": [{"x": x, "y": y, "z": z, "block": block, "meta": 0} for (x, y, z), block in sorted(m.voxels.items())],
        "entities": m.entities,
    }
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, separators=(",", ":"))
    print(f"{len(m.voxels)} voxels, {len(m.entities)} entities -> {OUT}")


if __name__ == "__main__":
    main()
