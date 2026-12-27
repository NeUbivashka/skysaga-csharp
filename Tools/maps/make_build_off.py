import gzip
import json
import math
import os

from make_blueprint_studio import CHEST, stock
from targets import GAME, GEODATA

MAP_OUT = os.path.join(GAME, "Data", "BuildOffArena.json.gz")
RULES_OUT = os.path.join(GAME, "Data", "BuildOff.json")
QUEUES_OUT = os.path.join(GAME, "Data", "GameQueues.json")

SIZE_CHUNKS = (12, 4, 12)
CENTRES = [(x, z) for z in (96, 288) for x in (64, 192, 320)]
RADIUS = 42
FLOOR_Y = 47
DEPTH = 14
HALF = 20
DIG_DEPTH = 3
SPAWN_Z, VISITOR_Z = -28, -23
CHEST_X, CHEST_Z, CHEST_STEP = (-20, -16, -12, -8, 8, 12, 16, 20), -25, 6
BANNER, BANNER_X, BANNER_Z = "Social_Freestanding_Banner_BuildOff_3x9x1", (-5, 5), -35
TOOL = "Tool_Explorer_Generic_Pickaxe_2/Metal_Black/Wood_Black"
CHALLENGE_ITEM = "Flag_A"
GRASS, SOIL, ROCK, FLOOR, BORDER = "Grass_Green", "Dirt", "Rock_Grey", "Stone_White", "Stone_Orange"
PLAYABLE = {"BuildOff", "TDM", "CTF", "EndGame_Forest", "EndGame_Desert", "EndGame_Jungle", "EndGame_Arctic"}
MASTERIES = {"EndGame_Forest": "Forest", "EndGame_Desert": "Desert", "EndGame_Jungle": "Jungle", "EndGame_Arctic": "Arctic"}


def shore(x, z):
    angle = math.atan2(z, x)
    return RADIUS + 3 * math.sin(3 * angle) + 2 * math.sin(7 * angle + 1) - math.hypot(x, z)


def surface(x, z):
    inside = -HALF <= x < HALF and -HALF <= z < HALF
    edge = -HALF - 1 <= x <= HALF and -HALF - 1 <= z <= HALF
    return FLOOR if inside else BORDER if edge else GRASS


def island():
    for x in range(-RADIUS - 6, RADIUS + 7):
        for z in range(-RADIUS - 6, RADIUS + 7):
            distance = shore(x, z)
            if distance < 0:
                continue
            thickness = 1 + round(DEPTH * min(1, distance / 40) ** 0.6)
            for y in range(FLOOR_Y - thickness + 1, FLOOR_Y + 1):
                yield x, y, z, surface(x, z) if y == FLOOR_Y else SOIL if y >= FLOOR_Y - 2 else ROCK


def voxel_index(geo, name):
    index = {v["Name"]: v["VoxelIndex"] for v in geo["Voxels"]}
    if name not in index:
        raise SystemExit(f"no voxel {name}: {sorted(n for n in index if n.split('_')[0] == name.split('_')[0])}")
    return index[name]


def write_map(geo):
    blocks = {name: voxel_index(geo, name) for name in (GRASS, SOIL, ROCK, FLOOR, BORDER)}
    shape = list(island())
    chests = stock(geo)
    chests[-1] += [TOOL, CHALLENGE_ITEM]
    voxels, entities = [], []
    for cx, cz in CENTRES:
        voxels += [{"x": cx + x, "y": y, "z": cz + z, "block": blocks[name], "meta": 0} for x, y, z, name in shape]
        for number, items in enumerate(chests):
            row, column = divmod(number, len(CHEST_X))
            entities.append({"name": CHEST, "x": cx + CHEST_X[column], "y": FLOOR_Y + 1, "z": cz + CHEST_Z - row * CHEST_STEP, "yaw": 180,
                             "unlimitedItems": True, "items": items})
        entities += [{"name": BANNER, "x": cx + x, "y": FLOOR_Y + 1, "z": cz + BANNER_Z, "yaw": 0} for x in BANNER_X]
    data = {
        "mapSizeChunks": dict(zip("xyz", SIZE_CHUNKS)),
        "biomeName": "Forest",
        "palette": "BiomePalette_Forest_Traditonal_PvP_Build_Off",
        "timeOfDayPreset": "MidDay_Fixed",
        "voxels": voxels,
        "entities": [{"name": "Player", "x": CENTRES[0][0], "y": FLOOR_Y + 1, "z": CENTRES[0][1] + SPAWN_Z, "yaw": 0}, *entities],
    }
    with open(MAP_OUT, "wb") as f:
        f.write(gzip.compress(json.dumps(data, separators=(",", ":")).encode(), mtime=0))
    print(f"{len(voxels)} voxels, {len(CENTRES)} plots with {len(chests)} chests of {sum(map(len, chests))} items -> {MAP_OUT}")


def write_rules(geo):
    constants = geo["GlobalConstants"][0]["BuildOff"]
    mode = next(m for m in geo["GameModeProperties"] if m["Name"] == "GameMode_BuildOff")["GameplaySettings"]
    keep = next(m for m in geo["InventoryLoadOuts"] if m["Name"] == mode["ItemsToKeep"])["Entries"]
    lists = {entry["Name"]: entry["Entries"] for entry in geo["InventoryLoadOutLists"]}
    rewards = {r["Name"]: r for r in geo["BuildOffRewardSets"]}
    data = {
        "Stages": {name: stage["DurationInSeconds"] for name, stage in constants["Stages"].items()},
        "MinimumPlayers": mode["MinUsersRequiredToPlay"],
        "CraftingSeconds": mode["MaximumCraftingTimeInSeconds"],
        "KeepItems": sorted({item["ItemSpec"]["Resource"] for entry in keep for item in lists[entry["InventoryLoadOutList"]]}),
        "Topics": [{"Name": t["Name"], "RewardSet": t["RewardSet"]} for t in geo["BuildOffTopics"]],
        "RewardSets": {name: {"Consolation": r["ConsolationPrize"], "Places": [{"LootTable": p["LootTable"], "Xp": p["XP"]} for p in r["RewardLoot"]]}
                       for name, r in rewards.items()},
        "Plots": [{
            "Spawn": [x, FLOOR_Y + 1, z + SPAWN_Z],
            "Visitor": [x, FLOOR_Y + 1, z + VISITOR_Z],
            "Min": [x - HALF, FLOOR_Y - DIG_DEPTH + 1, z - HALF],
            "Max": [x + HALF, SIZE_CHUNKS[1] * 32, z + HALF],
        } for x, z in CENTRES],
    }
    with open(RULES_OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, indent=1)
    print(f"{len(data['Topics'])} topics, {len(data['Plots'])} plots -> {RULES_OUT}")


def write_queues(geo):
    queues = [{
        "Name": q["Name"],
        "Minimum": q["MinPlayerCount"],
        "Recommended": q["RecommendedPlayerCount"],
        "Maximum": q["MaxPlayerCount"],
        "MinimumWaitSeconds": q["MinTimeoutSeconds"],
        "RecommendedWaitSeconds": q["RecommendedTimeoutSeconds"],
        "InviteSeconds": q["InviteTimeoutSeconds"],
        "GraceSeconds": q["InviteTimeoutGraceSeconds"],
        "GroupPlay": q["GroupPlayEnabled"],
        "MinimumGroup": q.get("MinimumGroupPlaySize", q["MinPlayerCount"]),
        "Playable": q["Name"] in PLAYABLE,
        **({"Condition": f"Condition_QC_{MASTERIES[q['Name']]}Mastery_Complete"} if q["Name"] in MASTERIES else {}),
        **({"Condition": "Condition_FTUE_Unlock_Buildoff"} if q["Name"] == "BuildOff" else {}),
    } for q in geo["GameQueueEncatchments"]]
    with open(QUEUES_OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(queues, f, indent=1)
    print(f"{len(queues)} queues -> {QUEUES_OUT}")


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    write_map(geo)
    write_rules(geo)
    write_queues(geo)


if __name__ == "__main__":
    main()
