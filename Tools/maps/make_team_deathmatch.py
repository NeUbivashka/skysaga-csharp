import gzip
import json
import math
import os

from action_lists import equipped_action_lists, list_entries
from make_build_off import voxel_index
from targets import GAME, GEODATA

MAP_OUT = os.path.join(GAME, "Data", "TeamDeathmatchArena.json.gz")
RULES_OUT = os.path.join(GAME, "Data", "TeamGames.json")

SIZE_CHUNKS = (10, 5, 10)
CENTRE = 160
FLOOR_Y = 47
DEPTH = 14
RADIUS_X, RADIUS_Z = 44, 66
BASE_HALF, BASE_NEAR, BASE_FAR, BASE_HEIGHT, WALL = 12, 38, 52, 3, 4
BASE_CLEAR = 12
GATES = ((-9, -6), (6, 9))
KEEP_HALF, KEEP_HEIGHT = 8, 5
RAMP_HALF = 2
PITS, PIT_RADIUS = (-27, 26), 7
COVER = ((-20, 24, 6, 1), (14, 24, 6, 1), (-4, 28, 8, 1), (-33, 16, 1, 6), (32, 16, 1, 6), (-14, 14, 3, 3), (11, 14, 3, 3))
COVER_HEIGHT = 3
SPAWN_COLUMNS = (-9, -7, -5, -2, 1, 4, 6, 8)
SPAWN_ROWS = (47, 44)
GRASS, SOIL, ROCK = "Grass_Green", "Dirt", "Rock_Grey"
PAVING, KEEP, COVER_BLOCK = "Stone_White", "Stone_Grey", "Stone_Brown"
TEAM_BLOCKS = ("Stone_Red", "Stone_Blue")
LIGHT = "Light_BrazierPost_A"
MODES = {"TDM": "TeamDeathmatch", "CTF": "CaptureTheFlag"}
FLAG_SPOT = (0, 42)
FLAG_ZONE = 5
PHASES = {"WaitingForPlayers": 60, "Preparing": 10, "CountdownThree": 1, "CountdownTwo": 1, "CountdownOne": 1, "RoundOver": 10, "MatchOver": 15}


def turned(x, z):
    return -1 - x, -1 - z


def shore(x, z):
    x, z = (x + 0.5) / RADIUS_X, (z + 0.5) / RADIUS_Z
    angle = math.atan2(z, x)
    edge = 1 + 0.05 * math.sin(4 * angle) + 0.03 * math.sin(10 * angle + 1)
    return (edge - math.hypot(x, z)) * RADIUS_X


def is_pit(x, z):
    return any(math.hypot(x - pit, z + 0.5) < PIT_RADIUS for pit in PITS)


def ground():
    for x in range(-RADIUS_X - 6, RADIUS_X + 6):
        for z in range(-RADIUS_Z - 8, RADIUS_Z + 8):
            distance = shore(x, z)
            if distance < 0 or is_pit(x, z):
                continue
            thickness = 1 + round(DEPTH * min(1, distance / 30) ** 0.6)
            path = abs(x + 0.5) < 3 or abs(z + 0.5) < 3
            for y in range(FLOOR_Y - thickness + 1, FLOOR_Y + 1):
                yield (x, y, z), PAVING if y == FLOOR_Y and path else GRASS if y == FLOOR_Y else SOIL if y >= FLOOR_Y - 2 else ROCK


def base(block):
    for x in range(-BASE_HALF, BASE_HALF):
        for z in range(BASE_NEAR, BASE_FAR):
            for y in range(1, BASE_HEIGHT + 1):
                yield (x, FLOOR_Y + y, z), block if y == BASE_HEIGHT else KEEP
            edge = x in (-BASE_HALF, BASE_HALF - 1) or z in (BASE_NEAR, BASE_FAR - 1)
            gate = z == BASE_NEAR and any(low <= x < high for low, high in GATES)
            if edge and not gate:
                height = WALL if z != BASE_NEAR else 1 + (x % 2)
                for y in range(1, height + 1):
                    yield (x, FLOOR_Y + BASE_HEIGHT + y, z), block if y == height else KEEP
    for low, high in GATES:
        for x in range(low, high):
            for step in range(1, BASE_HEIGHT):
                for y in range(1, BASE_HEIGHT - step + 1):
                    yield (x, FLOOR_Y + y, BASE_NEAR - step), KEEP


def keep_half():
    for x in range(-KEEP_HALF, KEEP_HALF):
        for z in range(0, KEEP_HALF):
            arch = abs(x + 0.5) < 2
            for y in range(1, KEEP_HEIGHT + 1):
                if not arch or y == KEEP_HEIGHT:
                    yield (x, FLOOR_Y + y, z), PAVING if y == KEEP_HEIGHT else KEEP
            if (z == KEEP_HALF - 1 or x in (-KEEP_HALF, KEEP_HALF - 1) and z >= RAMP_HALF) and (x + z) % 2 == 0:
                yield (x, FLOOR_Y + KEEP_HEIGHT + 1, z), KEEP
    for x in range(KEEP_HALF, KEEP_HALF + KEEP_HEIGHT - 1):
        for z in range(-RAMP_HALF, RAMP_HALF):
            for y in range(1, KEEP_HEIGHT - (x - KEEP_HALF)):
                yield (x, FLOOR_Y + y, z), KEEP


def cover():
    for left, near, width, depth in COVER:
        for x in range(left, left + width):
            for z in range(near, near + depth):
                for y in range(1, COVER_HEIGHT + 1 - (x + z) % 2):
                    yield (x, FLOOR_Y + y, z), COVER_BLOCK


def arena():
    voxels = dict(ground())
    for team, block in enumerate(TEAM_BLOCKS):
        for part in (base(block), keep_half(), cover()):
            for (x, y, z), name in part:
                if team:
                    x, z = turned(x, z)
                voxels[x, y, z] = name
    return voxels


def base_entities(team):
    floor = FLOOR_Y + BASE_HEIGHT + 1
    places = [(LIGHT, x, z) for x in (-BASE_HALF + 1, BASE_HALF - 2) for z in (BASE_NEAR + 1, BASE_FAR - 2)]
    for name, x, z in places:
        if team:
            x, z = turned(x, z)
        yield {"name": name, "x": CENTRE + x, "y": floor, "z": CENTRE + z, "yaw": 0 if team else 180}


def team_base(team):
    spawns = [(x, z) for z in SPAWN_ROWS for x in sorted(SPAWN_COLUMNS, key=abs)]
    low, high = (-BASE_HALF, BASE_NEAR), (BASE_HALF, BASE_FAR)
    if team:
        spawns = [turned(x, z) for x, z in spawns]
        low, high = (-BASE_HALF, -BASE_FAR), (BASE_HALF, -BASE_NEAR)
    floor = FLOOR_Y + BASE_HEIGHT + 1
    return {
        "Min": [CENTRE + low[0], FLOOR_Y, CENTRE + low[1]],
        "Max": [CENTRE + high[0], floor + BASE_CLEAR, CENTRE + high[1]],
        "Yaw": 0 if team else 180,
        "Spawns": [[CENTRE + x, floor, CENTRE + z] for x, z in spawns],
    }


def write_map(geo):
    voxels = arena()
    blocks = {name: voxel_index(geo, name) for name in sorted(set(voxels.values()))}
    start = team_base(0)["Spawns"][0]
    data = {
        "mapSizeChunks": dict(zip("xyz", SIZE_CHUNKS)),
        "biomeName": "Forest",
        "palette": "BiomePalette_Forest_Traditonal_PvP_Build_Off",
        "timeOfDayPreset": "MidDay_Fixed",
        "voxels": [{"x": CENTRE + x, "y": y, "z": CENTRE + z, "block": blocks[name], "meta": 0} for (x, y, z), name in voxels.items()],
        "entities": [{"name": "Player", **dict(zip("xyz", start)), "yaw": 180}, *base_entities(0), *base_entities(1)],
    }
    with open(MAP_OUT, "wb") as f:
        f.write(gzip.compress(json.dumps(data, separators=(",", ":")).encode(), mtime=0))
    print(f"{len(voxels)} voxels -> {MAP_OUT}")


def item_limits(geo, name):
    lists = {entry["Name"]: entry["Entries"] for entry in geo["InventoryLoadOutLists"]}
    load_out = next(m for m in geo["InventoryLoadOuts"] if m["Name"] == name)
    return {item["ItemSpec"]["Resource"]: item["Quantity"] for entry in load_out["Entries"] for item in lists[entry["InventoryLoadOutList"]]}


def flag_rules(geo, entity):
    throw = next(number for number, _, action, actions in equipped_action_lists(geo)
                 if action["Name"] == "ThrowUsedItemAsPickup" and list_entries(actions, ("AlwaysActions", "ActionAlways")))
    x, z = FLAG_SPOT
    floor = FLOOR_Y + BASE_HEIGHT + 1
    spots = [(x, z), turned(x, z)]
    return {
        "ZoneSize": FLAG_ZONE,
        "ReturnFromGroundSeconds": entity["flagresetongroundtime"]["value"],
        "ReturnAfterCaptureSeconds": entity["flagresetoncapturetime"]["value"],
        "ThrowActionList": throw,
        "Spots": [{"Voxel": [CENTRE + x, floor, CENTRE + z], "Yaw": 0 if team else 180} for team, (x, z) in enumerate(spots)],
    }


def mode_rules(geo, mode, entity_name, entity):
    xp = geo["GlobalConstants"][0]["XPValues"]
    settings = next(m for m in geo["GameModeProperties"] if m["Name"] == f"GameMode_{mode}")["GameplaySettings"]
    rounds = entity["matchwinroundpoints"]["value"]
    rules = {
        "Entity": entity_name,
        "MinimumPlayers": settings["MinUsersRequiredToPlay"],
        "RoundSeconds": entity["roundduration"]["value"],
        "RoundScore": entity["roundwinningscore"]["value"],
        "RoundsToWin": rounds,
        "MaximumRounds": 2 * rounds - 1,
        "KillAssistSeconds": xp["KillAssistTimeWindow"],
        "KnockOffSeconds": xp["KnockOffEdgeTimeWindow"],
        "Phases": PHASES,
        "LimitItems": item_limits(geo, settings["ItemsToLimit"]),
        "Teams": [team_base(0), team_base(1)],
    }
    if "flagresetongroundtime" in entity:
        rules["Flags"] = flag_rules(geo, entity)
    return rules


def write_rules(geo):
    with open(os.path.join(GAME, "Data", "Entities.json"), encoding="utf-8-sig") as f:
        entities = {e["Name"]: e["parameters"] for e in json.load(f)["Entities"]}
    data = {mode: mode_rules(geo, mode, name, entities[name]) for mode, name in MODES.items()}
    with open(RULES_OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, indent=1)
    print(f"{', '.join(data)} -> {RULES_OUT}")


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    write_map(geo)
    write_rules(geo)


if __name__ == "__main__":
    main()
