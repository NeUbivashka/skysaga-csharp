import json
from random import Random
import os
import sys

from targets import GAME

OUT = os.path.join(GAME, "Data", "FtueOldCityStargazer.json")
WHITE = 9
STONE_GREY = 26
COLUMN = 62
ENTITY_CELL = 39
CRACKED_HEALTH = 40
BUNTING_PLACEHOLDER = 7
PLACEHOLDER = 6
STONE = ["Stone_White", "Stone_White", "Stone_White"]

# (x0, x1, y0, y1, z0, z1): cells that become empty
EMPTY = [
    (89, 90, 9, 13, 25, 26),
    (96, 105, 15, 15, 150, 154),
    (98, 105, 16, 18, 150, 156),
    (98, 103, 17, 17, 157, 157),
    (98, 102, 18, 18, 157, 157),
    (98, 99, 18, 18, 158, 158),
    (102, 102, 18, 18, 158, 159),
    (103, 103, 18, 18, 158, 158),
]
# (x0, x1, y0, y1, z0, z1, block, cracked)
FILL = [
    (97, 97, 15, 15, 156, 157, WHITE, False),
    (98, 98, 15, 15, 156, 157, WHITE, True),
    (99, 104, 15, 15, 155, 157, WHITE, True),
    (98, 100, 16, 16, 157, 158, WHITE, True),
    (101, 101, 16, 16, 157, 158, WHITE, False),
    (102, 102, 16, 16, 157, 158, WHITE, True),
    (103, 103, 16, 16, 157, 158, WHITE, False),
    (104, 104, 16, 16, 157, 158, WHITE, True),
    (98, 101, 17, 17, 158, 159, WHITE, False),
    (102, 105, 17, 17, 158, 159, WHITE, True),
    (98, 99, 18, 18, 159, 160, WHITE, True),
    (100, 101, 18, 18, 158, 159, WHITE, False),
    (102, 102, 18, 18, 160, 160, WHITE, False),
    (103, 103, 18, 18, 159, 160, WHITE, False),
    (104, 105, 18, 18, 159, 160, WHITE, True),
    # wooden columns of the street
    (103, 103, 14, 17, 120, 120, COLUMN, False),
    (91, 91, 14, 17, 120, 120, COLUMN, False),
    (106, 106, 11, 14, 119, 119, COLUMN, False),
    (106, 106, 11, 14, 111, 111, COLUMN, False),
    (103, 103, 12, 15, 110, 110, COLUMN, False),
    (101, 101, 12, 15, 109, 109, COLUMN, False),
    (101, 101, 12, 15, 103, 103, COLUMN, False),
    (105, 105, 13, 17, 94, 94, COLUMN, False),
    (107, 107, 14, 16, 93, 93, COLUMN, False),
    (92, 92, 14, 17, 93, 93, COLUMN, False),
    (92, 92, 10, 13, 84, 84, COLUMN, False),
    (92, 92, 20, 22, 101, 101, COLUMN, False),
    # beams of the burning house on the left
    (105, 110, 25, 25, 120, 120, 5, False),
    (105, 110, 23, 23, 120, 120, 5, False),
    (110, 110, 21, 25, 120, 120, 5, False),
    # broken stone on the right side
    (92, 92, 13, 14, 112, 112, STONE_GREY, True),
    (91, 91, 12, 13, 110, 110, STONE_GREY, True),
    (92, 93, 13, 13, 113, 114, STONE_GREY, True),
    (92, 92, 14, 14, 113, 113, STONE_GREY, True),
    # the posts of the start plaza
    (86, 86, 21, 30, 149, 149, COLUMN, False),
    (107, 108, 21, 25, 149, 149, COLUMN, False),
    (87, 87, 21, 23, 150, 150, COLUMN, False),
    # the start plaza: the walls behind the doors, the windows and the shops beside the crater
    (109, 109, 17, 17, 154, 155, STONE_GREY, False),
    (85, 85, 17, 17, 151, 152, STONE_GREY, False),
    (110, 110, 15, 18, 134, 140, STONE_GREY, False),
    (110, 110, 15, 17, 138, 139, STONE_GREY, True),
    (85, 85, 15, 18, 134, 139, STONE_GREY, False),
    (112, 112, 15, 18, 142, 148, STONE_GREY, False),
    (83, 83, 15, 18, 143, 148, STONE_GREY, False),
    (110, 110, 21, 23, 151, 155, STONE_GREY, False),
    (84, 84, 21, 24, 151, 155, STONE_GREY, False),
    (111, 111, 21, 21, 144, 146, WHITE, False),
    (111, 111, 23, 23, 144, 146, WHITE, False),
    (83, 83, 22, 24, 143, 147, WHITE, False),
    # pairs of columns on both sides of the gates
    (108, 108, 15, 18, 149, 149, COLUMN, False),
    (109, 109, 15, 18, 148, 148, COLUMN, False),
    (108, 108, 15, 18, 141, 141, COLUMN, False),
    (109, 109, 15, 18, 142, 142, COLUMN, False),
    (86, 86, 15, 18, 149, 149, COLUMN, False),
    (85, 85, 15, 18, 148, 148, COLUMN, False),
    (86, 86, 15, 18, 141, 141, COLUMN, False),
    (85, 85, 15, 18, 142, 142, COLUMN, False),
    # the upper steps of the wall behind the start
    (87, 92, 18, 21, 158, 160, WHITE, False),
    (87, 93, 22, 24, 160, 161, WHITE, False),
    (94, 95, 22, 23, 161, 161, WHITE, False),
    (96, 96, 22, 22, 161, 161, WHITE, False),
    (99, 107, 22, 23, 162, 162, WHITE, False),
    (100, 107, 24, 24, 163, 163, WHITE, False),
    (103, 103, 25, 25, 163, 163, WHITE, False),
    (105, 105, 25, 25, 163, 163, WHITE, False),
    (106, 107, 15, 21, 159, 160, WHITE, False),
    # the burning house above the left shop
    (88, 88, 21, 24, 137, 137, WHITE, False),
    (88, 88, 21, 24, 141, 141, WHITE, False),
    (87, 89, 25, 25, 137, 138, 5, False),
    (87, 89, 25, 25, 141, 141, 5, False),
    (86, 86, 21, 27, 142, 142, COLUMN, False),
    (109, 109, 21, 27, 148, 148, COLUMN, False),
    # the landing with the rail above the yard and the broken stones of the wall behind it (_vI7cVO9Rc8, 478 s)
    (102, 102, 11, 12, 110, 114, WHITE, False),
    (103, 103, 11, 12, 111, 114, WHITE, False),
    (107, 107, 11, 14, 111, 111, STONE_GREY, False),
    (106, 106, 15, 15, 115, 115, STONE_GREY, True),
    (107, 107, 14, 14, 116, 116, STONE_GREY, True),
    (107, 107, 13, 13, 115, 115, STONE_GREY, True),
    (107, 107, 11, 11, 116, 116, STONE_GREY, True),
    (106, 106, 17, 17, 115, 115, WHITE, True),
    (106, 106, 19, 19, 113, 114, WHITE, True),
    # the lower street (_vI7cVO9Rc8, 486, 502 and 598 s): the post with the sign, the broken stones of the ledge and of the floor
    (104, 104, 17, 21, 92, 92, COLUMN, False),
    (93, 93, 13, 13, 97, 97, STONE_GREY, True),
    (93, 93, 13, 13, 100, 100, STONE_GREY, True),
    (93, 93, 12, 12, 98, 99, STONE_GREY, True),
    (93, 93, 12, 12, 96, 96, STONE_GREY, True),
    (93, 93, 11, 11, 98, 98, STONE_GREY, True),
    (93, 93, 14, 14, 100, 100, WHITE, True),
    (90, 90, 15, 15, 101, 101, WHITE, True),
    (95, 98, 10, 10, 95, 99, WHITE, True),
    # the descent from the hall to the garden (_vI7cVO9Rc8, 683-687 s)
    (112, 112, 14, 14, 60, 61, WHITE, True),
    (111, 111, 14, 14, 62, 62, WHITE, True),
    (110, 110, 14, 14, 63, 63, WHITE, True),
    (110, 110, 14, 14, 59, 59, 5, False),
    (113, 113, 15, 15, 60, 60, WHITE, True),
    (113, 114, 15, 15, 61, 61, WHITE, True),
    (112, 114, 15, 15, 62, 62, WHITE, True),
    (111, 113, 15, 15, 63, 63, WHITE, True),
    (109, 110, 12, 12, 60, 60, WHITE, True),
    # broken floor tiles
    (92, 95, 12, 12, 113, 115, WHITE, True),
    (99, 102, 12, 12, 120, 123, WHITE, True),
    (93, 93, 12, 12, 119, 121, WHITE, True),
    (95, 99, 11, 11, 102, 106, WHITE, True),
]
# solid cells of the fallen tower: the model has no collision, the voxel "Entity" is solid and not drawn. One layer, stepped along
# the slanting face of the model. The client can still draw its white selection box on these cells
FALLEN_TOWER = [
    (94, 96, 10, 20, 84, 84),
    (97, 99, 10, 20, 85, 85),
    (100, 101, 10, 20, 84, 84),
    (102, 104, 10, 20, 83, 83),
]
PROPS = [
    {"name": "Rubble_1x1x1_B", "x": 97, "y": 15, "z": 155, "materials": STONE},
    {"name": "Rubble_1x1x1_C", "x": 97, "y": 16, "z": 157, "materials": STONE},
    {"name": "Rubble_1x1x1_A", "x": 100, "y": 17, "z": 157, "materials": STONE},
    {"name": "Rubble_1x1x1_A", "x": 101, "y": 17, "z": 157, "yaw": 90, "materials": STONE},
    {"name": "Rubble_1x1x1_D", "x": 103, "y": 17, "z": 157, "materials": STONE},
    {"name": "Rubble_1x1x1_B", "x": 104, "y": 18, "z": 158, "materials": STONE},
    {"name": "Barrel_A", "x": 102, "y": 15, "z": 154, "yaw": 75, "pitch": 90},
]

BLUE = ["Fabric_Blue", "Fabric_Blue", "Fabric_Blue"]
YELLOW = ["Fabric_Yellow", "Fabric_Yellow", "Fabric_Yellow"]


def prop(name, x, y, z, yaw=None, pitch=None, materials=None):
    entry = {"name": name, "x": x, "y": y, "z": z}
    for key, value in (("yaw", yaw), ("pitch", pitch), ("materials", materials)):
        if value is not None:
            entry[key] = value
    return entry


# start plaza, both sides of the crater
PROPS += [prop("Crate_A", x, 15, 133) for x in (103, 104, 105, 106, 87, 88, 89, 90, 91)]
PROPS += [prop("Barrel_A", x, 16, 133) for x in (104, 105, 106, 107)]
PROPS += [prop("Crate_A", 106, 17, 133), prop("Barrel_A", 105, 17, 133), prop("Barrel_A", 107, 15, 133)]
PROPS += [prop("Barrel_A", 89, 16, 133, 60, 90), prop("Crate_A", 88, 16, 133), prop("Barrel_A", 87, 16, 133, 300, 90),
          prop("Barrel_A", 88, 17, 133), prop("Barrel_A", 88, 15, 139, 20, 90)]
PROPS += [prop("Barrel_A", 102, 13, 138, 60, 40), prop("Barrel_A", 92, 13, 136, 300, 40)]
PROPS += [prop("Hanging_Awning_Tudor_1x2x2", 103, 17, z, 270, None, YELLOW) for z in range(124, 127)]
PROPS += [prop("Light_Lantern_Wall", x, 16, 121, 0, None, ["Metal_Black", "Metal_Blue", "Jewel_Orange"]) for x in (103, 91)]
PROPS += [prop("Social_Sign_Large", 102, 21, 92, 270, None, ["Wood_Brown"] * 3), prop("Rubble_1x1x1_A", 93, 14, 94, 0, None, STONE)]
PROPS += [prop("Crate_A", 91, 14, 96), prop("Crate_A", 91, 15, 96), prop("Crate_A", 90, 14, 95), prop("Crate_A", 90, 15, 95), prop("Barrel_A", 90, 14, 97)]
PROPS += [prop("Fence_Wood_A", x, 13, z, None, None, ["Wood_Brown"] * 3) for x, z in ((102, 110), (102, 111), (102, 112), (102, 113), (102, 114), (103, 114))]
PROPS += [prop("Hanging_Awning_Tudor_1x1x1", 92, 23, z, 90, None, YELLOW) for z in range(113, 118)]
PROPS += [prop("Crate_A", 92, 14, 122), prop("Crate_A", 91, 14, 123), prop("Crate_A", 91, 14, 124),
          prop("Barrel_A", 91, 15, 123, 60, 90), prop("Barrel_A", 91, 15, 124), prop("Barrel_A", 92, 15, 122, 20, 90)]
PROPS += [prop("Crate_A", 106, 11, 118), prop("Barrel_A", 106, 11, 117, 0, 90), prop("Barrel_A", 106, 12, 118)]
PROPS += [prop("Barrel_A", 91, 12, 105), prop("Barrel_A", 90, 13, 105, 60, 90), prop("Crate_A", 90, 14, 105),
          prop("Barrel_A", 92, 12, 104, 30, 90), prop("Barrel_A", 91, 12, 104), prop("Crate_A", 90, 13, 104),
          prop("Crate_A", 91, 12, 103), prop("Crate_A", 91, 13, 103), prop("Crate_A", 91, 12, 102), prop("Barrel_A", 92, 12, 102)]
PROPS += [prop("Rubble_1x1x1_A", 94, 11, 99, 0, None, STONE), prop("Rubble_1x1x1_B", 94, 11, 95, 90, None, STONE)]
# fires and smoke that burn from the start; the smoke columns are a guess
PROPS += [prop("Effect_FTUE_Fire_Large", *cell) for cell in (
    (108, 26, 120), (109, 21, 121), (88, 25, 119), (108, 15, 137), (87, 21, 139), (91, 23, 88), (90, 16, 122))]
PROPS += [prop("Effect_FTUE_Fire", *cell) for cell in ((105, 20, 113), (90, 17, 103))]
PROPS += [prop("Effect_FTUE_Uplit_Smoke", *cell) for cell in ((108, 28, 120), (88, 27, 119))]
PROPS += [prop("FTUE_CityGuard_Fighter", 89, 25, 119, 270), {**prop("FTUE_Rawbone_Fighter", 87, 25, 119, 90), "spawnParams": "FTUE_Single_Rawbone"}]
PROPS += [prop("Barrel_A", 87, 15, 143, 40, 90)]
# the fight on the wooden dock of the left wing, a draw of Squad_FTUE_Rawbones_Fight
PROPS += [{**prop(name, x, 6, z, 270), "spawnParams": "FTUE_Single_Rawbone"}
          for name, x, z in (("Rawbone_Fighter_0", 140, 50), ("Rawbone_Pikeman_0", 142, 52), ("Rawbone_Pikeman_0", 142, 48))]
# the shop that burns beside the fallen tower
PROPS += [prop("Crate_A", 94, 10, 87), prop("Crate_A", 93, 10, 87), prop("Barrel_A", 93, 10, 89, 75, 90),
          prop("Barrel_A", 92, 10, 90, 20, 90), prop("Barrel_A", 92, 10, 88), prop("Barrel_A", 93, 10, 85),
          prop("Barrel_A", 92, 10, 86), prop("Crate_A", 93, 10, 86)]
# bunting across the street, the placeholder rows of the restored map (block 7); the last column lists the blue flags
for z, y, x0, x1, flags in ((86, 15, 93, 103, (102, 99, 96, 93)), (93, 16, 93, 106, (102, 98, 93)), (103, 17, 89, 99, (99, 96, 93, 89)),
                            (112, 18, 93, 105, (105, 101, 98, 93)), (120, 19, 93, 101, (101, 97, 93)), (128, 19, 93, 101, (101, 97, 93))):
    PROPS += [prop("Hanging_Bunting_Tudor_Flag" if x in flags else "Hanging_Bunting_Tudor", x, y, z, 0, None,
                   BLUE if x in flags else YELLOW) for x in range(x0, x1 + 1)]

# the fountain garden, measured on the shield shot (O4Xyy1steq8, 158 s) and the dialogue at the fountain (281 s)
GARDEN = (85, 112, 9, 40, 25, 58)
LAMP = ["Metal_Brown", "Wood_Brown", "Jewel_Orange"]
WOOD = 5
FILL += [
    # ruined arch behind the fountain, left pier
    (104, 105, 8, 15, 25, 25, WHITE, False),
    (100, 103, 8, 14, 25, 25, WHITE, False),
    (99, 99, 13, 14, 25, 25, WHITE, False),
    (98, 98, 14, 14, 25, 25, WHITE, False),
    (98, 100, 12, 12, 25, 25, 5, False),
    # right pier and the broken arch beside it
    (95, 95, 8, 14, 25, 25, WHITE, False),
    (94, 94, 8, 15, 25, 25, WHITE, False),
    (93, 93, 8, 14, 25, 25, WHITE, False),
    (92, 92, 8, 13, 25, 25, WHITE, False),
    (95, 96, 12, 12, 25, 25, 5, False),
    (90, 90, 14, 15, 25, 25, WHITE, False),
    (86, 89, 14, 15, 25, 25, WHITE, False),
    # pedestal of the lamp behind the fountain, a guess
    (101, 101, 9, 9, 33, 33, WHITE, False),
]


def tree(x, z, seed):
    return {"name": "Tree", "x": x, "y": 9, "z": z, "treeType": "ForestTree", "seed": seed}


# places are measured, the shapes of the crowns are random draws
PROPS += [tree(*t) for t in ((108, 42, 56), (107, 37, 6), (107, 29, 26), (88, 44, 3), (89, 40, 10), (89, 30, 40), (89, 56, 23))]
PROPS += [prop("Light_LampPost_A", x, 9, z, None, None, LAMP) for x, z in ((103, 47), (93, 47), (93, 37), (103, 37))]
PROPS += [prop("Light_LampPost_A", 101, 10, 33, None, None, LAMP), prop("Window_Shutter_A_Lit", 102, 13, 26, None, None, ["Wood_Brown", "Metal_Black", "Jewel_Orange"])]
PROPS += [prop("Crate_A", 87, 9, 45), prop("Barrel_A", 87, 9, 43, 90, 90), prop("Barrel_A", 87, 10, 43, 90, 90), prop("Crate_A", 87, 9, 42),
          prop("Barrel_A", 87, 9, 35, 90, 90), prop("Barrel_A", 87, 9, 36, 90, 90), prop("Barrel_A", 87, 10, 35, 90, 90), prop("Barrel_A", 87, 9, 34, 0, 90), prop("Crate_A", 87, 9, 37),
          prop("Barrel_A", 109, 9, 39, 0, 90), prop("Crate_A", 109, 9, 41), prop("Crate_A", 87, 9, 55), prop("Barrel_A", 90, 9, 55, 45, 90)]
PROPS += [prop("Shrub_A", x, 9, z) for x, z in ((89, 54), (92, 57), (89, 46), (108, 45), (88, 28), (106, 57))]
PROPS += [prop("Shrub_A", 104, 9, 57, None, None, ["Plant_Green", "Plant_Yellow"])]
PROPS += [prop("Light_Lantern_Wall", 87, 11, 54, 90, None, ["Metal_Black", "Metal_Blue", "Jewel_Orange"])]
# walls of the garden covered with ivy: side, range of x to look for the wall in, y, z; seen at 272-275 and 299-301 s, the gaps are random draws
IVY = [("+x", 84, 88, 9, 12, 52, 57), ("+x", 84, 88, 9, 12, 36, 41), ("+x", 84, 88, 9, 12, 28, 33),
       ("-x", 109, 113, 9, 13, 36, 46), ("-x", 109, 113, 13, 13, 47, 52), ("-x", 83, 87, 10, 11, 42, 43)]
IVY_PARTS = {"+x": (19, 25, 31), "-x": (20, 26, 32)}
IVY_GAPS = 0.12
# torn ivy on the floor beside the tree (_vI7cVO9Rc8, 692.5-693.5 s): the places are measured to about one cell, the outline is a guess
IVY_FLOOR = [(94, 8, 55), (95, 8, 55), (94, 8, 56), (95, 8, 56), (96, 8, 56), (95, 8, 57), (96, 8, 57),
             (89, 8, 60), (90, 8, 59), (90, 8, 60), (91, 8, 59), (91, 8, 60), (91, 8, 61), (92, 8, 60), (93, 8, 60)]
IVY_FLOOR_PARTS = (23, 29, 35)
CRACKED_CELLS = [(86, 9, 51), (86, 9, 48), (86, 10, 48), (86, 9, 47), (86, 9, 46),
                 (110, 9, 51), (110, 9, 50), (110, 10, 50), (110, 9, 48), (110, 9, 47), (110, 10, 47),
                 (84, 9, 50), (84, 9, 46), (84, 9, 45), (84, 10, 45), (84, 13, 50), (84, 13, 48)]
PROPS += [prop("Steps_Stone_A", x, 9, 48, 0, None, STONE) for x in range(96, 101)]
# sky of the shield shot: directions are measured, distances are guesses
# PFX_Fireball throws one ball in about 30 s, the video has one from each place every 7-9 s: three emitters in each place
PROPS += [prop("Effect_FTUE_Fireball", x, y, 1, 112, 0) for x, y in ((103, 22), (90, 18)) for _ in range(3)]
PROPS += [prop("Effect_FTUE_Fire", 107, 27, 1), prop("Effect_FTUE_Uplit_Smoke", 100, 15, 2)]
PROPS += [prop("Effect_FTUE_Cinders", *cell) for cell in ((98, 14, 32), (98, 16, 100), (97, 18, 140))]
# the storage room and the hall above it (O4Xyy1steq8, 251-263 s): the lamps, the door, the columns and the piles are measured,
# the exact cell of small props is read from single frames
FILL += [
    (112, 112, 10, 15, 90, 90, COLUMN, False),
    (112, 112, 10, 15, 86, 86, COLUMN, False),
    (110, 112, 17, 17, 75, 77, 5, False),
    (108, 108, 18, 20, 70, 70, COLUMN, False),
    (114, 114, 18, 20, 70, 70, COLUMN, False),
    (114, 114, 14, 17, 86, 86, COLUMN, False),
    (114, 114, 14, 17, 90, 90, COLUMN, False),
    (117, 117, 13, 13, 89, 89, WHITE, False),
    (117, 117, 14, 20, 89, 89, COLUMN, False),
]
EMPTY += [(84, 84, 9, 10, 53, 53), (107, 107, 18, 21, 70, 70), (115, 115, 18, 21, 70, 70), (115, 115, 18, 18, 71, 71), (117, 117, 18, 18, 72, 72), (105, 105, 19, 19, 72, 72)]
FILL += [
]


def node(entry, name=None, wired=None):
    return {**entry, **({"node": name} if name else {}), **({"wiredFrom": wired} if wired else {})}


LUMO_STONE = ["Stone_White", "Stone_White"]
LAMP_STONE = ["Stone_Orange", "Stone_Orange"]
# the pad sets a latch: the door stays open and the lamps stay lit after the player leaves the pad; the cell of the latch is a guess
PROPS += [node(prop("LogicNetwork_Logic_Latch", 111, 17, 76), "latch", ["pad"])]
PROPS += [node(prop("LogicNetwork_Output_Lamp", 111, 17, z, None, None, LAMP_STONE), None, ["latch"]) for z in range(70, 74)]
PROPS += [node(prop("LogicNetwork_Output_Door", 111, 18, 69, 0, None, LUMO_STONE), None, ["latch"])]
FIRE_LANTERN = ["Metal_Black", "Wax_Orange"]
# every wooden column is a stack of pillar pieces with a base and a capital, the brackets carry the beams
PROPS += [prop("Pillar_Jungle_Lizard_Wood", x, y, z, None, None, ["Wood_Brown"] * 3)
          for x0, x1, y0, y1, z0, z1, block, _ in FILL if block == COLUMN
          for x in range(x0, x1 + 1) for y in range(y0, y1 + 1) for z in range(z0, z1 + 1)]
FILL = [box for box in FILL if box[6] != COLUMN]
PROPS += [prop("Cornice_Wood_C", x, y, z, yaw, None, ["Wood_Brown"]) for x, y, z, yaw in (
    (115, 21, 70, 90), (107, 21, 70, 270), (119, 20, 74, 0), (119, 20, 77, 180),
    # the street (_vI7cVO9Rc8, 468.6, 478 and 486 s)
    (103, 17, 121, 0), (102, 18, 120, 270), (92, 18, 120, 90), (91, 17, 119, 90), (91, 17, 111, 90), (92, 22, 117, 90),
    (106, 15, 119, 270), (106, 15, 111, 270), (106, 14, 118, 180), (106, 14, 112, 0),
    (102, 16, 109, 90), (100, 16, 109, 270), (101, 16, 110, 0), (101, 16, 108, 180), (102, 16, 110, 270), (103, 16, 111, 0),
    (104, 18, 94, 270), (105, 18, 95, 0), (105, 18, 93, 180),
    (102, 16, 103, 90), (100, 16, 103, 270), (101, 16, 104, 0), (101, 16, 102, 180))]
PROPS += [prop("Crate_A", x, 10, z) for x, z in ((111, 91), (110, 91), (111, 90), (110, 90), (110, 85))]
PROPS += [prop("Barrel_A", 110, 10, 84, 60, 90), prop("Barrel_A", 111, 11, 84, 270, 90), prop("Crate_A", 111, 12, 84),
          prop("Rubble_1x1x1_A", 111, 11, 85, 0, None, STONE), prop("Rubble_1x1x1_C", 110, 11, 84, 90, None, STONE)]
# the corner of the storage room where the bomb goes off (x_CcT5lJmg4, 284-287 s; O4Xyy1steq8, 250.2 s), the fire burns on the crate
SACK = ["Fabric_White"]
PROPS += [prop("Crate_A", 107, 10, 83), prop("Barrel_A", 108, 11, 83), prop("Barrel_A", 110, 11, 83, 90, 90), prop("Barrel_A", 106, 11, 83, 0, 90),
          prop("Barrel_A", 105, 11, 83), prop("Barrel_A", 105, 12, 83), prop("Crate_A", 107, 13, 81), prop("Barrel_A", 110, 13, 80),
          prop("Rubble_1x1x1_A", 109, 11, 83, 0, None, STONE), prop("Rubble_1x1x1_B", 109, 12, 83, 90, None, STONE),
          prop("Rubble_1x1x1_C", 108, 11, 82, 180, None, STONE), prop("Rubble_1x1x1_D", 108, 12, 82, 0, None, STONE), prop("Sack_A", 106, 13, 81)]
PROPS += [prop("Crate_A", 105, 10, 91), prop("Crate_A", 106, 10, 91), prop("Barrel_A", 105, 10, 90, 0, 90), prop("Barrel_A", 106, 11, 91, 90, 90)]
# doors, windows and steps of the street (O4Xyy1steq8, 207-214 s): the openings are Stargazer's, the kinds are read from the frames
LEFT, RIGHT = 270, 90
LIT, BARS = ["Wood_Brown", "Metal_Black", "Jewel_Orange"], ["Metal_Black"] * 3
IRON = ["Wood_Brown", "Metal_Black", "Metal_Black"]
PROPS += [prop("Door_Tudor_Single", x, y, z, yaw, None, IRON) for x, y, z, yaw in ((104, 14, 123, LEFT), (107, 11, 114, LEFT), (89, 14, 107, RIGHT))]
PROPS += [prop("Door_Tudor_Double", 107, 14, 97, LEFT), prop("Light_Hanging_Lantern", 105, 18, 96, None, None, ["Metal_Black", "Jewel_Orange"])]
PROPS += [prop("Crate_A", 103, 14, 125), prop("Crate_A", 103, 14, 126)]
PROPS += [prop("Window_Shutter_A_Lit", x, y, z, yaw, None, LIT) for x, y, z, yaw in (
    (104, 15, 125, LEFT), (104, 15, 126, LEFT), (106, 18, 115, LEFT), (107, 12, 117, LEFT), (90, 21, 106, RIGHT), (89, 15, 104, RIGHT),
    (90, 15, 122, RIGHT), (90, 15, 123, RIGHT), (91, 20, 114, RIGHT), (91, 20, 115, RIGHT), (91, 20, 116, RIGHT),
    (92, 21, 95, RIGHT), (92, 21, 96, RIGHT), (92, 21, 98, RIGHT), (92, 21, 99, RIGHT))]
PROPS += [prop("Hanging_Awning_Tudor_1x1x1", 106, 14, 117, LEFT, None, YELLOW)]
PROPS += [prop("Window_Jail_1x1x1", 91, y, z, RIGHT, None, BARS[:2]) for y, z in (
    (13, 116), (14, 115), (14, 116), (14, 117), (15, 114), (15, 115), (15, 116), (16, 115), (17, 113))]
PROPS += [prop("Hanging_Awning_Tudor_1x2x2", x, y, z, yaw, None, YELLOW) for x, y, z, yaw in (
    (90, 17, 104, RIGHT), (91, 23, 106, RIGHT))]
PROPS += [prop("Light_Lantern_Wall", 106, 13, 112, LEFT, None, ["Metal_Black", "Metal_Blue", "Jewel_Orange"]),
          prop("Light_Lantern_Wall", 106, 17, 100, LEFT, None, ["Metal_Black", "Metal_Blue", "Jewel_Orange"])]
PROPS += [prop("Steps_Stone_A", x, y, z, 270, None, ["Stone_Grey"] * 3) for x, y in ((105, 11), (106, 12), (107, 13)) for z in range(94, 102)]
# houses of the start plaza (_vI7cVO9Rc8, 372-425 s): two shops with a counter, two barred gates, two shops beside the crater
RED_LIT = ["Wood_Brown", "Metal_Black", "Jewel_Red"]
WALL_LANTERN = ["Metal_Black", "Metal_Blue", "Jewel_Orange"]
for x, yaw, first in ((107, LEFT, 151), (107, LEFT, 135), (88, RIGHT, 151), (88, RIGHT, 136)):
    PROPS += [prop("Hanging_Awning_Tudor_1x2x2", x, 19, first + i, yaw, None, YELLOW if i % 2 else BLUE) for i in range(5)]
PROPS += [prop("Counter_Tudor_5x1x1", 105, 15, 153, LEFT), prop("Counter_Tudor_5x1x1", 89, 15, 153, RIGHT)]
PROPS += [prop("Social_Ware_" + kind, x, 16, z, yaw) for kind, x, z, yaw in (
    ("Apples", 105, 155, LEFT), ("Apples", 105, 154, LEFT), ("Apples", 105, 153, LEFT), ("Pumpkins", 105, 151, LEFT),
    ("Mushrooms", 89, 151, RIGHT), ("Pumpkins", 89, 152, RIGHT), ("Pumpkins", 89, 153, RIGHT), ("Pumpkins", 89, 154, RIGHT))]
PROPS += [prop("Window_Shutter_A_Lit", x, 16, z, yaw, None, LIT) for x, z, yaw in (
    (109, 154, LEFT), (109, 155, LEFT), (85, 151, RIGHT), (85, 152, RIGHT))]
PROPS += [prop("Door_Tudor_Single", 109, 15, 152, LEFT, None, IRON), prop("Door_Tudor_Single", 85, 15, 154, RIGHT, None, IRON)]
PROPS += [prop("Light_Lantern_Wall", x, 17, z, yaw, None, WALL_LANTERN) for x, z, yaw in (
    (107, 150, LEFT), (88, 156, RIGHT), (87, 140, RIGHT))]
PROPS += [prop("Window_Jail_1x1x1", 111, y, z, LEFT, None, BARS[:2]) for y in range(15, 18) for z in range(143, 148)]
PROPS += [prop("Window_Jail_1x1x1", 111, 18, z, LEFT, None, BARS[:2]) for z in range(144, 147)]
PROPS += [prop("Window_Jail_1x1x1", 84, y, z, RIGHT, None, BARS[:2]) for y, z in (
    (16, 145), (16, 146), (16, 147), (17, 145), (17, 146), (17, 147), (18, 144), (18, 145), (18, 146))]
# the balconies above
PROPS += [prop("Window_Shutter_A_Lit", x, 22, z, yaw, None, RED_LIT) for x, yaw in ((111, LEFT), (83, RIGHT)) for z in range(144, 147)]
PROPS += [prop("Fence_Wood_A", x, 21, z, None, None, ["Wood_Brown"] * 3) for x in (108, 86) for z in range(142, 149)]
PROPS += [prop("Barrel_A", 109, 21, 142), prop("Barrel_A", 106, 21, 155), prop("Crate_A", 106, 21, 150),
          prop("Barrel_A", 89, 21, 141), prop("Barrel_A", 89, 21, 137), prop("Barrel_A", 88, 21, 151), prop("Crate_A", 88, 21, 156)]
PROPS += [prop("Hanging_Awning_Tudor_1x1x1", 107, 24, z, LEFT, None, YELLOW) for z in range(151, 156)]
PROPS += [prop("Hanging_Awning_Tudor_1x1x1", 107, 30, z, LEFT, None, YELLOW) for z in (154, 155)]
PROPS += [prop("Hanging_Awning_Tudor_1x1x1", 87, 24, z, RIGHT, None, YELLOW) for z in range(151, 156)]
# inside the burning shop on the right and in the shop on the left
PROPS += [prop("Crate_A", 107, 15, 139), prop("Crate_A", 107, 16, 139), prop("Books_Stack_A", 107, 17, 139, 20, None, ["Fabric_Red", "Wood_White"]),
          prop("Crate_A", 108, 15, 138), prop("Barrel_A", 108, 16, 138), prop("Crate_A", 108, 15, 135), prop("Barrel_A", 109, 15, 136, 30, 90),
          prop("Hanging_Herbs_A", 109, 18, 138), prop("Hanging_Herbs_A", 109, 18, 136)]
PROPS += [prop("Crate_A", 87, 15, z) for z in (135, 136, 138, 139)] + [prop("Barrel_A", 87, 16, 135), prop("Barrel_A", 87, 16, 138, 0, 90)]
# the barrels and the stones beside the descent (_vI7cVO9Rc8, 683-687 s), the flowers of the garden
PROPS += [prop("Barrel_A", 113, 16, 60, 20)]
PROPS += [prop("Barrel_A", 106, 16, 66, 30, 90), prop("Barrel_A", 105, 17, 66, 30, 90), prop("Barrel_A", 106, 17, 67, 300, 90)]
PROPS += [prop("Rubble_1x1x1_" + kind, x, y, z, yaw, None, STONE) for kind, x, y, z, yaw in (
    ("A", 104, 16, 62, 0), ("C", 104, 16, 63, 90), ("B", 104, 17, 64, 0), ("D", 105, 16, 65, 180), ("B", 105, 14, 64, 90),
    ("A", 110, 13, 60, 90), ("C", 110, 13, 61, 0), ("D", 109, 14, 62, 0))]
PROPS += [prop("Grass_Clump_Wild_A", x, 9, 56) for x in (105, 103)]
PROPS += [prop("Grass_Clump_Wild_B", 106, 9, 55)]
# half steps: from the storage room to the landing and from the landing to the hall
PROPS += [prop("Steps_Stone_A", x, y, z, 270, None, STONE) for x, y in ((112, 10), (113, 11), (114, 12)) for z in (87, 88, 89)]
PROPS += [prop("Steps_Stone_A", x, y, z, 0, None, STONE) for y, z in ((13, 85), (14, 84), (15, 83), (16, 82)) for x in (115, 116, 117)]
PROPS += [prop("Light_Lantern_A", 117, 13, 88, None, None, ["Metal_Black", "Wax_Blue"])]
PROPS += [prop("Light_Lantern_A", 106, 18, 71, None, None, FIRE_LANTERN)]
# broken stone on both sides of the door
PROPS += [prop("Rubble_1x1x1_" + kind, x, y, z, yaw, None, STONE) for kind, x, y, z, yaw in (
    ("A", 106, 18, 70, 0), ("B", 105, 18, 70, 90), ("C", 105, 18, 71, 0), ("D", 105, 19, 70, 180), ("A", 105, 18, 72, 270),
    ("A", 116, 18, 70, 90), ("B", 117, 18, 70, 0), ("C", 117, 19, 70, 90), ("D", 117, 18, 71, 180), ("B", 116, 18, 71, 270))]
PROPS += [prop("Barrel_A", 116, 18, 72, 180, 90), prop("Crate_A", 117, 18, 73), prop("Crate_A", 117, 18, 74),
          prop("Crate_A", 105, 18, 74), prop("Crate_A", 105, 19, 74), prop("Barrel_A", 105, 18, 73, 90, 90)]
# the railing and the awning of the gallery on the right side of the hall
PROPS += [prop("Fence_Wood_A", 103, 18, z, None, None, ["Wood_Brown"] * 3) for z in range(74, 81)]
PROPS += [prop("Hanging_Awning_Tudor_1x2x2", 102, 21, z, 270, None, YELLOW) for z in range(74, 81)]
# the long table with a blue cloth, benches, books and a brazier at the left wall
PROPS += [prop("Table_Tudor_2x2", 117, 18, z, 0, None, ["Wood_Brown", "Wood_Brown", "Fabric_Blue"]) for z in (77, 79)]
PROPS += [prop("Books_Stack_A", x, y, z, yaw, None, ["Fabric_Blue", "Wood_White"]) for x, y, z, yaw in (
    (114, 18, 81, 0), (115, 18, 81, 90), (115, 19, 81, 0), (117, 19, 79, 90))]
PROPS += [prop("Light_Lantern_A", 116, 19, 78, None, None, FIRE_LANTERN), prop("Bench_Tudor", 115, 18, 76, 90)]
# the dock of the explorer (O4Xyy1steq8, 317 s, 368-393 s): the landing is at x 118, the room of Peregrine starts at x 144
BURLAP = ["Fabric_Brown"]
ROPE = ["Fabric_White", "Wood_White"]
PROPS += [prop("Fence_Rope_A", x, 6, 44, None, None, ROPE) for x in range(121, 144)]
PROPS += [prop("Boat_Upsidedown", 123, 6, 46, 0, None, ["Wood_Brown", "Wood_Brown", "Metal_Grey"]),
          prop("Boat_Upsidedown", 128, 6, 54, 0, None, ["Wood_Brown", "Wood_Brown", "Metal_Grey"])]
PROPS += [prop("Crate_A", x, y, z) for x, y, z in (
    (124, 6, 54), (125, 6, 54), (125, 7, 54), (130, 6, 45), (131, 6, 45), (132, 6, 45),
    (140, 6, 54), (140, 7, 54), (140, 8, 54), (143, 6, 54), (143, 7, 54), (143, 6, 45), (144, 6, 45))]
PROPS += [prop("Barrel_A", x, y, 55, 0, 90) for x in (133, 134, 137, 138) for y in (6, 7)]
PROPS += [prop("Barrel_A", 141, 6, 54), prop("Barrel_A", 141, 7, 54), prop("Barrel_A", 139, 6, 54), prop("Barrel_A", 139, 7, 54, 0, 90), prop("Barrel_Large_A", 131, 7, 45, 90, 90), prop("Barrel_Large_A", 143, 7, 45, 90, 90)]
PROPS += [prop("PvP_Barricade_Wood_A", 143, 6, 53, 270), prop("PvP_Barricade_Wood_A", 143, 6, 46, 270)]
PROPS += [prop("Sack_A", x, 6, z, yaw, None, BURLAP) for x, z, yaw in ((144, 53, 0), (142, 54, 90), (144, 51, 200))]
PROPS += [prop("Sack_A", x, 9, 55, yaw, None, BURLAP) for x, yaw in ((142, 0), (143, 120))]
PROPS += [prop("Barrel_A", 146, 6, 51, 90, 90), prop("Barrel_A", 147, 6, 52, 90, 90), prop("Barrel_A", 150, 6, 51, 60, 90), prop("Barrel_A", 151, 6, 51)]
PROPS += [prop("Window_Jail_1x1x1", x, y, 53, 180, None, BARS[:2]) for x in (147, 148, 149) for y in (7, 8)]
PROPS += [prop("Effect_FTUE_Fire", *cell) for cell in ((143, 13, 55), (126, 13, 56), (146, 17, 52))]
# the dock of the settler (O4Xyy1steq8, 306.6 s): the room of Merrimeek ends at x 52, the gap of the bridge starts at x 63
PROPS += [prop("Fence_Rope_A", x, 9, 44, None, None, ["Fabric_White", "Wood_Orange"]) for x in [*range(54, 62), *range(74, 85)]]
PROPS += [prop("Crate_A", x, y, z) for x, y, z in ((56, 9, 54), (57, 9, 53), (58, 9, 53), (62, 10, 54), (83, 9, 53))]
PROPS += [prop("Barrel_A", 56, 10, 54, 90, 90), prop("Barrel_A", 84, 10, 52), prop("Barrel_A", 84, 9, 51)]
# the gate of the settler's dock (_vI7cVO9Rc8, 859.5 s), the cells are measured in the frame
PROPS += [prop("Effect_FTUE_Fire", 76, 9, 57), prop("Crate_A", 84, 9, 52), prop("Crate_A", 84, 9, 53), prop("Crate_A", 84, 10, 50)]
PROPS += [prop("Pillar_Jungle_Lizard_Wood", 60, 9, 45, None, None, ["Wood_Orange"] * 3)]
PROPS += [prop("Rubble_1x1x1_" + kind, x, y, z, yaw, None, STONE) for kind, x, y, z, yaw in (
    ("A", 54, 9, 54, 0), ("C", 59, 9, 54, 90), ("D", 62, 9, 54, 0), ("B", 48, 9, 56, 0), ("B", 52, 9, 53, 180))]
# the room of Merrimeek and the fight outside it (_vI7cVO9Rc8, 920-925 s): the floor, the lift and the exact cells outside are guesses, the gap at z 42 keeps the fighters out of the room
EMPTY += [(43, 56, 5, 8, 42, 42)]
FILL += [(45, 53, 8, 8, 45, 45, COLUMN, False), (45, 53, 8, 8, 35, 41, COLUMN, False), (45, 56, 17, 17, 33, 40, 5, False)]
PROPS += [prop("Barrel_A", 52, 9, 47, 90, 90), prop("Barrel_A", 47, 9, 52, 90, 90), prop("Barrel_A", 48, 9, 52, 90, 90), prop("Barrel_A", 51, 9, 45)]
PROPS += [prop("Rubble_1x1x1_" + kind, x, y, z, yaw, None, STONE) for kind, x, y, z, yaw in (
    ("A", 50, 9, 45, 0), ("C", 49, 9, 45, 90), ("B", 48, 10, 45, 0), ("D", 47, 10, 45, 180), ("A", 48, 10, 44, 90),
    ("B", 52, 10, 45, 0), ("C", 49, 9, 54, 0), ("A", 48, 10, 55, 90))]
PROPS += [prop("Crate_A", 48, 9, 57), prop("Crate_A", 49, 9, 58), prop("Barrel_A", 48, 10, 57), prop("Barrel_A", 49, 10, 58, 90, 90)]
PROPS += [prop("Effect_FTUE_Fire_Large", 50, 9, 58), prop("Effect_FTUE_Fire_Large", 50, 9, 35), prop("Effect_FTUE_Fire", 52, 15, 49)]
PROPS += [prop("Link_Chain", x, y, z) for x, z in ((50, 38), (47, 39)) for y in range(9, 17)]
PROPS += [prop("FTUE_CityGuard_Fighter", 49, 9, 40, 180), {**prop("FTUE_Rawbone_Fighter", 49, 9, 37, 0), "spawnParams": "FTUE_Single_Rawbone"},
          prop("FTUE_CityGuard_Fighter", 52, 9, 39, 180), {**prop("FTUE_Rawbone_Fighter", 52, 9, 36, 0), "spawnParams": "FTUE_Single_Rawbone"}]
CRACKED_CELLS += [(47, 9, 45), (52, 9, 52), (52, 10, 52), (52, 11, 52), (47, 9, 55), (48, 9, 55)]
# the wall beside the collapsed doorway (_vI7cVO9Rc8, 648 s), the stairs and the wall beside the door above them (600 s), the pier of the street (500 s)
CRACKED_CELLS += [(104, 11, 89), (104, 12, 89), (104, 12, 90), (104, 13, 90), (104, 10, 85), (104, 11, 85), (103, 9, 87), (102, 9, 87), (102, 9, 86),
                  (106, 13, 97), (106, 13, 98), (107, 15, 94), (107, 16, 94),
                  (103, 12, 103), (103, 12, 104), (103, 13, 104), (103, 13, 103)]
# the blue awning behind the sign (_vI7cVO9Rc8, 500 s)
PROPS += [prop("Hanging_Awning_Tudor_1x2x2", 103, 18, z, 270, None, BLUE) for z in range(89, 92)]
# purple lightning strikes the top of the fountain every 8-12 s in the shield shot, one emitter strikes about half as often
PROPS += [prop("Effect_FTUE_Lightning", 97, 15, 42) for _ in range(2)]


# the ruined keep that hangs behind the wall of the start plaza (_vI7cVO9Rc8, 350.8, 375.6 and 384-386 s): towers with a lit
# window and a banner every 8 cells, pairs of dark windows between them; its width and its top are a guess
KEEP_Z, KEEP_TOP, KEEP_X, KEEP_STEP, KEEP_FIRST = 161, 39, range(74, 123), 8, 78
KEEP_UNDER_BANNER = {-2: 28, -1: 25, 0: 24, 1: 27, 2: 29}


def keep(voxels):
    random = Random(3)
    for x in KEEP_X:
        offset = (x - KEEP_FIRST + 4) % KEEP_STEP - 4
        tower = abs(offset) <= 2
        front = KEEP_Z if tower else KEEP_Z + 1
        bottom = KEEP_UNDER_BANNER[offset] if tower else 30 + random.randrange(2)
        for y in range(bottom, (KEEP_TOP if tower and offset % 2 == 0 else KEEP_TOP - 1) + 1):
            window = offset == 0 and y == 35 or offset in (-4, 3) and y == 34
            z = front + 1 if window else front
            voxels[(x, y, z)] = {"x": x, "y": y, "z": z, "block": STONE_GREY if window else WHITE, "meta": 0}


PROPS += [prop("Window_Shutter_A_Lit", x, 35, KEEP_Z, 180, None, RED_LIT) for x in range(KEEP_FIRST, 122, KEEP_STEP)]
# the banner of the video is PVP_Banner_Blue, client 36731 draws its cloth purple; the settlers' banner is the nearest one
PROPS += [prop("Social_Wall_Banner_Settler", x, 32, KEEP_Z - 1, 180) for x in (94, 102)]
PROPS += [prop("Cornice_Stone_C", x + side, 32, KEEP_Z - 1, 180, None, ["Stone_White"]) for x in (94, 102) for side in (-2, 1)]
PROPS += [prop("Social_Sign_A", 106, 17, 156, 180), prop("Social_Sign_A", 90, 17, 156, 180)]
# front cells of the wall behind the start that are broken: (x, y)
FRONT_CRACKED = [(x, 15) for x in range(90, 97)] + [(x, 16) for x in (86, 87, 88, 90, 91, 94, 99, 100, 101, 102, 103, 104)] + [
    (87, 17), (88, 17), (91, 17), (92, 17), (94, 17), (95, 17), (96, 17), (88, 18), (91, 18), (94, 18), (88, 19), (91, 19),
    (88, 20), (90, 21), (91, 21), (94, 20), (100, 20), (102, 19), (103, 19), (103, 20), (104, 20)]


def cells(x0, x1, y0, y1, z0, z1):
    return [(x, y, z) for x in range(x0, x1 + 1) for y in range(y0, y1 + 1) for z in range(z0, z1 + 1)]


def ivy(voxels):
    random = Random(1)
    parts = []
    for side, x0, x1, y0, y1, z0, z1 in IVY:
        for y in range(y0, y1 + 1):
            for z in range(z0, z1 + 1):
                xs = range(x1, x0 - 1, -1) if side == "+x" else range(x0, x1 + 1)
                x = next((x for x in xs if voxels.get((x, y, z), {}).get("block") == WHITE), None)
                if x is not None and random.random() >= IVY_GAPS:
                    parts.append({"x": x, "y": y, "z": z, "part": random.choice(IVY_PARTS[side]), "facing": 0})
    parts += [{"x": x, "y": y, "z": z, "part": random.choice(IVY_FLOOR_PARTS), "facing": 0} for x, y, z in IVY_FLOOR if (x, y, z) in voxels]
    return {"name": "SparseTreeIvy", "x": parts[0]["x"], "y": parts[0]["y"], "z": parts[0]["z"], "treeType": "Ivy",
            "materials": ["Plant_Green"], "sparseParts": parts}


def main():
    path = sys.argv[1] if len(sys.argv) > 1 else OUT
    with open(path, encoding="utf-8-sig") as f:
        world = json.load(f)
    voxels = {(v["x"], v["y"], v["z"]): v for v in world["voxels"]}
    for box in EMPTY:
        for cell in cells(*box):
            voxels.pop(cell, None)
    for cell in [cell for cell, voxel in voxels.items() if voxel["block"] == BUNTING_PLACEHOLDER and cell[2] > 90]:
        voxels.pop(cell)
    x0, x1, y0, y1, z0, z1 = GARDEN
    for cell in [cell for cell, voxel in voxels.items() if voxel["block"] in (PLACEHOLDER, 35, 39)
                 and x0 <= cell[0] <= x1 and y0 <= cell[1] <= y1 and z0 <= cell[2] <= z1]:
        voxels.pop(cell)
    for entity in world["entities"]:
        if entity["name"] == "Fountain_Tudor_5x5x5":
            entity["materials"] = STONE
        if entity["name"] == "Door_Double_A":
            entity["name"] = "Door_Tudor_Double"
        if entity["name"] == "LogicNetwork_Input_PressurePad_Large":
            entity["y"] = 18
        if entity["name"] == "Light_Lantern_A" and entity["z"] < 60:
            entity["materials"] = FIRE_LANTERN
        if entity["name"] == "Light_Lantern_Wall" and entity["z"] < 60:
            entity["materials"] = ["Metal_Black", "Metal_Blue", "Jewel_Orange"]
    for prop_entry in PROPS:
        voxels.pop((prop_entry["x"], prop_entry["y"], prop_entry["z"]), None)
    for cell in [cell for cell, voxel in voxels.items() if voxel["block"] == PLACEHOLDER and cell[2] > 80]:
        voxels.pop(cell)
    # what is left of the placeholders on the docks and beside them is drawn as broken stone, a guess
    for voxel in voxels.values():
        if voxel["block"] == PLACEHOLDER:
            voxel["block"], voxel["health"] = WHITE, CRACKED_HEALTH
    for *box, block, cracked in FILL:
        for i, (x, y, z) in enumerate(cells(*box)):
            voxels[(x, y, z)] = {"x": x, "y": y, "z": z, "block": block, "meta": 0}
            if cracked:
                voxels[(x, y, z)]["health"] = CRACKED_HEALTH
    for cell in CRACKED_CELLS:
        voxels[cell]["health"] = CRACKED_HEALTH
    keep(voxels)
    for x, y in FRONT_CRACKED:
        cell = next(((x, y, z) for z in range(152, 166) if voxels.get((x, y, z), {}).get("block") == WHITE), None)
        if cell:
            voxels[cell]["health"] = CRACKED_HEALTH
    PROPS.append(ivy(voxels))
    world["entities"] = [e for e in world["entities"] if e["name"] != "SparseTreeIvy"]
    taken = {(p["x"], p["y"], p["z"]) for p in PROPS}
    for cell in [cell for cell, voxel in voxels.items() if voxel["block"] == ENTITY_CELL]:
        voxels.pop(cell)
    for box in FALLEN_TOWER:
        for x, y, z in cells(*box):
            if (x, y, z) not in voxels and (x, y, z) not in taken:
                voxels[(x, y, z)] = {"x": x, "y": y, "z": z, "block": ENTITY_CELL, "meta": 0}
    world["entities"] = [e for e in world["entities"] if e not in PROPS] + PROPS
    world["voxels"] = list(voxels.values())
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(world, f, separators=(",", ":"))
        f.write("\n")
    print(len(voxels), "voxels,", len(PROPS), "props ->", path)


if __name__ == "__main__":
    main()
