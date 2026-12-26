import gzip
import json
import math
import os
import uuid

from targets import GAME, GEODATA

RULES_OUT = os.path.join(GAME, "Data", "EndGame.json")

SIZE_CHUNKS = (9, 7, 9)
CENTRE_X, FLOOR_Y, START_Z = 144, 96, 8
WALL, CORRIDOR, CORRIDOR_HALF, CORRIDOR_HEIGHT = 3, 10, 3, 10
DOOR_HALF, DOOR_HEIGHT, DOOR_AT = 2, 8, 6
FINAL, ENTRANCE = 18, 16
LAMP_STEP, PILLAR_STEP = 10, 8
PIT_DEPTH = 6
STONE, ROCK, GROUND, LEAVES, METAL = 45, 16, 1, 118, 67
GENERIC = {STONE: "Stone_1", ROCK: "Rock_1", GROUND: "ExposedTopLayer", LEAVES: "Biome_2", METAL: "Metal_1"}
DOOR = "Door_Stone_Double_5x8_Checkpoint"
CRYSTAL = "Spawner_PortalRift_Rawbones"
LAMP, CEILING_LAMP, WALL_LAMP = "Light_BrazierPost_A", "Light_Stone_Ceiling_3x1x3", "Light_Stone_Wall_3x3x1"
PHASES = {"WaitingForPlayers": 90, "Begin": 5, "Failed": 15, "Complete": 300}
BOARD_NAMESPACE = uuid.UUID("5ca1ab1e-0000-4000-8000-00000000e9d0")
PREFIX = "EndGame_Finite_"


def spawner(params, creatures, x, z, y=0, crystal=False):
    return {"params": PREFIX + params, "list": "EndGame_" + creatures, "x": x, "y": y, "z": z, "crystal": crystal}


ROOMS = {
    "Landmark_1": (15, 40, 14, "pillars", [
        spawner("Room1_Spawner1", "Room1_RawboneSummoner", 0, 12),
        spawner("Room1_Spawner2_Middle", "Room1_RawboneSummoner", 0, 27)]),
    "Landmark_2": (11, 32, 18, "steps", [
        spawner("Room2_Spawner1", "Room2_BipedBeastmasters", 0, 9),
        spawner("Room2_Spawner2", "Room2_BipedBeastmasters", 0, 17, 1),
        spawner("Room2_Spawner3", "Room2_BipedBeastmasterBOSSES", 0, 26, 2)]),
    "Landmark_3": (19, 56, 18, "pit", [
        spawner("Room3_Spawner1", "Room3_Entrance", 0, 7),
        spawner("Room3_Spawner2_Archers", "Room3_Sides_Archers", -16, 24, 4),
        spawner("Room3_Spawner2_Archers", "Room3_Sides_Archers", 16, 24, 4),
        spawner("Room3_Spawner3_Ambush", "Room3_Sides_ArcherBackup", 0, 40),
        spawner("Room3_Spawner7_Drowners", "Room3_Pit_Beasts", -7, 25, -PIT_DEPTH),
        spawner("Room3_Spawner7_Drowners", "Room3_Pit_Beasts", 7, 25, -PIT_DEPTH),
        spawner("Room3_Spawner4", "Room3_Exit_BOSSES", 0, 49)]),
    "Landmark_8": (11, 48, 18, "pillars", [
        spawner("Room8_Spawner_Scarabs", "Room8_Scarabs", 0, 10),
        spawner("Room8_Spawner_Scarabs", "Room8_Scarabs", 0, 24),
        spawner("Room8_Spawner_Scarabs", "Room8_Scarabs", 0, 38),
        spawner("Room8_Spawner_Spitters", "Room8_Spitters", -8, 30),
        spawner("Room8_Spawner_Spitters", "Room8_Spitters", 8, 30)]),
    "Landmark_9": (11, 40, 14, "pillars", [
        spawner("Room9_Spawner_SpittingPlants", "Room9_SpittingPlants", -8, 12),
        spawner("Room9_Spawner_SpittingPlants", "Room9_SpittingPlants", 8, 12),
        spawner("Room9_Spawner_Raptor_Boss", "Room9_Raptor_Boss", 0, 15),
        spawner("Room9_Spawner_Colossaur_Boss", "Room9_Colossaur_Boss", 0, 32)]),
    "Landmark_12": (19, 48, 14, "pillars", [
        spawner("RoomBoss_Spawner5", "Room8_Scarabs", 0, 10),
        spawner("RoomBoss_Spawner2", "RoomBoss_Spawner2", -10, 26, crystal=True),
        spawner("RoomBoss_Spawner2", "RoomBoss_Spawner2", 10, 38, crystal=True)]),
    "Landmark_13": (19, 32, 24, "steps", [
        spawner("Spawner_3", "Room3_Sides_ArcherBackup", 0, 16, 1),
        spawner("RoomBoss_Spawner4", "RoomBoss_Entrance_BOSS", 0, 26, 2)]),
    "Landmark_UGC": (11, 24, 20, "pillars", [
        spawner("Room3_Spawner1", "Room3_Entrance", 0, 10),
        spawner("Room3_Spawner1", "Room3_Entrance", 0, 18)]),
    "Landmark_7": (11, 24, 24, "steps", [
        spawner("Spawner_3", "Room3_Sides_ArcherBackup", 0, 12, 1)]),
    "Landmark_Boss": (11, 48, 22, "boss", [
        spawner("RoomBoss_Spawner4", "RoomBoss_Entrance_BOSS", 0, 9),
        spawner("RoomBoss_Spawner5", "RoomBoss_Spawner5", 0, 17),
        spawner("RoomBoss_Spawner3_Archers", "RoomBoss_Spawner3_Archers", -9, 30, 4),
        spawner("RoomBoss_Spawner3_Archers", "RoomBoss_Spawner3_Archers", 9, 30, 4),
        spawner("RoomBoss_Spawner2", "RoomBoss_Spawner2", -6, 25, crystal=True),
        spawner("RoomBoss_Spawner2", "RoomBoss_Spawner2", 6, 38, crystal=True),
        spawner("RoomBoss_Spawner1_Boss", "RoomBoss_Spawner1_Boss", 0, 41)]),
    "Landmark_Boss_Hive": (23, 40, 16, "pillars", [
        spawner("RoomHive_Spawner2", "RoomHive_Spawner2", -12, 14),
        spawner("RoomHive_Spawner2", "RoomHive_Spawner2", 12, 14),
        spawner("RoomHive_Spawner1_Boss", "RoomHive_Spawner1_Boss", 0, 30)]),
}

DUNGEONS = {
    "Forest": ("Forest", "BiomePalette_Forest_Traditonal_EndGame", "MapSpec_EndGame_ForestAdventure", ["Landmark_1", "Landmark_2", "Landmark_3", "Landmark_Boss"]),
    "Desert": ("Desert", "BiomePalette_Desert_Traditional_EndGame", "MapSpec_EndGame_DesertAdventure", ["Landmark_12", "Landmark_8", "Landmark_3", "Landmark_Boss_Hive"]),
    "Jungle": ("Jungle", "BiomePalette_Jungle_Traditional_EndGame", "MapSpec_EndGame_JungleAdventure", ["Landmark_1", "Landmark_13", "Landmark_9", "Landmark_Boss"]),
    "Mountain": ("Mountain", "BiomePalette_Arctic_Traditional_EndGame", "MapSpec_EndGame_ArcticAdventure", ["Landmark_UGC", "Landmark_2", "Landmark_7", "Landmark_Boss"]),
}


def overgrown(x, y, z):
    return math.sin(x * 0.61 + 1.3) + math.sin(y * 0.83 + z * 0.21) + math.sin(z * 0.47 + x * 0.17)


class Creatures:
    PLACE = {"ValidDifficulties": "Hard", "ValidWorldTypes": "EndGame"}

    def __init__(self, geo):
        self.lists = {entry["Name"]: entry for entry in geo["CreatureLists"]}

    def allowed(self, entry, biome):
        place = {**self.PLACE, "ValidBiomes": biome, "ValidAdventures": f"EndGame_Adventure_{biome}"}
        for key, value in place.items():
            names = [next(iter(item.values())) for item in entry["Filter"][key]["Values"]]
            if names and (value in names) == entry["Filter"][key]["Invert"]:
                return False
        return True

    def squads(self, name, biome, weight=1):
        creatures = self.lists[name]
        entries = [entry for entry in creatures["CreatureListEntries"] if self.allowed(entry, biome)]
        if creatures["Category"] == "Group":
            members = [entry["Name"] for entry in entries for _ in range(round(entry["SpawnFrequency"]))]
            return [{"Weight": weight, "Members": members}]
        found = []
        for entry in entries:
            share = weight * entry["SpawnFrequency"]
            found += self.squads(entry["SubList"], biome, share) if entry.get("SubList") else [{"Weight": share, "Members": [entry["Name"]]}]
        return found


class Dungeon:
    def __init__(self):
        self.voxels, self.entities, self.corridors = {}, [], []
        self.x, self.y = CENTRE_X, FLOOR_Y

    def set(self, x, y, z, block):
        self.voxels[self.x + x, self.y + y, z] = block

    def clear(self, x, y, z):
        self.voxels.pop((self.x + x, self.y + y, z), None)

    def put(self, name, x, y, z, yaw=0, **extra):
        self.entities.append({"name": name, "x": self.x + x, "y": self.y + y, "z": z, "yaw": yaw, **extra})
        return [self.x + x, self.y + y, z]

    def shell(self, half, z, length, height):
        for x in range(-half - WALL, half + WALL + 1):
            for dz in range(-WALL, length + WALL):
                for y in range(-WALL, height + WALL):
                    inside = abs(x) <= half and 0 <= dz < length
                    if inside and 0 <= y < height:
                        self.clear(x, y, z + dz)
                    elif (self.x + x, self.y + y, z + dz) not in self.voxels:
                        self.set(x, y, z + dz, self.facing(x, y, z + dz, half, height))

    @staticmethod
    def facing(x, y, z, half, height):
        if y < 0:
            return GROUND if overgrown(x, 0, z) > (1.1 if abs(x) > half * 0.6 else 1.9) else STONE
        if y >= height:
            return LEAVES if overgrown(x, y, z) > 2.1 else STONE
        if overgrown(x, y, z) > (1.0 if y >= height * 2 / 3 or y < 2 else 1.7):
            return LEAVES
        return METAL if y == height - 2 and z % 6 == 0 else STONE

    def corridor(self, z):
        self.shell(CORRIDOR_HALF, z, CORRIDOR, CORRIDOR_HEIGHT)
        self.corridors.append(z)
        return self.put(DOOR, 0, 0, z + DOOR_AT)

    def open_corridors(self):
        for z in self.corridors:
            for x in range(-CORRIDOR_HALF, CORRIDOR_HALF + 1):
                for y in range(CORRIDOR_HEIGHT):
                    for dz in range(-WALL, CORRIDOR + WALL):
                        self.clear(x, y, z + dz)
                    if abs(x) > DOOR_HALF or y >= DOOR_HEIGHT:
                        self.set(x, y, z + DOOR_AT, METAL if y == DOOR_HEIGHT else STONE)

    def lamps(self, half, z, length, height):
        for dz in range(5, length - 2, LAMP_STEP):
            for x in (-half, half):
                if (self.x + x, self.y, z + dz) not in self.voxels:
                    self.put(LAMP, x, 0, z + dz)
            self.put(CEILING_LAMP, 0, height - 1, z + dz)
        for x in (-7, 7):
            if all((self.x + x + side, self.y + y, z + length - 1) not in self.voxels for side in (-1, 0, 1) for y in (4, 5, 6)):
                self.put(WALL_LAMP, x, 4, z + length - 1, 180)

    def pillars(self, half, z, length, height):
        for dz in range(PILLAR_STEP, length - 4, PILLAR_STEP):
            for side in (-1, 1):
                for x in range(half * 2 // 3 - 1, half * 2 // 3 + 1):
                    for depth in range(2):
                        for y in range(height):
                            self.set(side * x, y, z + dz + depth, METAL if y in (0, height - 1) else ROCK)

    def steps(self, half, z, length, height):
        for level, start in ((0, length * 2 // 5), (1, length * 3 // 5)):
            for x in range(-half, half + 1):
                for dz in range(start, length):
                    if level == 0 or dz < length - 1:
                        self.set(x, level, z + dz, ROCK if dz == start else STONE)
        for x in range(-half, half + 1):
            self.clear(x, 1, z + length - 2)

    def ledges(self, half, z, length):
        for side in (-1, 1):
            for x in range(half - 4, half + 1):
                for dz in range(12, length - 12):
                    for y in range(4):
                        self.set(side * x, y, z + dz, ROCK if y == 3 else STONE)
            for step in range(4):
                for x in range(half - 4, half + 1):
                    for y in range(4 - step - 1):
                        self.set(side * x, y, z + 11 - step, STONE)

    def pit(self, half, z, length, height):
        self.ledges(half, z, length)
        for x in range(-half + 7, half - 6):
            for dz in range(18, 33):
                if abs(x) <= 2:
                    continue
                for y in range(-PIT_DEPTH - WALL, 0):
                    self.set(x, y, z + dz, GROUND)
                for y in range(-PIT_DEPTH, 0):
                    self.clear(x, y, z + dz)
        for x in (*range(-half + 6, half - 5), -2, 2):
            for dz in range(17, 34):
                for y in range(-PIT_DEPTH - WALL, -WALL):
                    if abs(x) in (2, half - 6) or dz in (17, 33):
                        self.set(x, y, z + dz, ROCK)
        for side in (-1, 1):
            for step in range(PIT_DEPTH):
                for x in range(3, 6):
                    for y in range(-PIT_DEPTH, -step - 1):
                        self.set(side * x, y, z + 32 - step, ROCK)

    def boss(self, half, z, length, height):
        for side in (-1, 1):
            for x in range(half - 2, half + 1):
                for dz in range(24, 37):
                    for y in range(4):
                        self.set(side * x, y, z + dz, ROCK if y == 3 else STONE)

    def room(self, name, creatures, biome, z):
        half, length, height, style, spawners = ROOMS[name]
        self.shell(half, z, length, height)
        getattr(self, style)(half, z, length, height)
        self.lamps(half, z, length, height)
        found = []
        for entry in spawners:
            squads = creatures.squads(entry["list"], biome)
            if not squads:
                continue
            at = [self.x + entry["x"], self.y + entry["y"], z + entry["z"]]
            if entry["crystal"]:
                self.put(CRYSTAL, entry["x"], entry["y"], z + entry["z"])
            found.append({"Params": entry["params"], "At": at, "Crystal": CRYSTAL if entry["crystal"] else None,
                          "Squads": squads})
        depth = PIT_DEPTH if style == "pit" else 0
        return {"Name": name, "Min": [self.x - half, self.y - depth, z], "Max": [self.x + half + 1, self.y + height, z + length], "Spawners": found}


def minmax(value):
    if value["Type"] == "MinMax":
        return [value["MinMax"]["Min"], value["MinMax"]["Max"]]
    return [value["Value"]] * 2


def build(geo, biome):
    name, palette, map_spec, plan = DUNGEONS[biome]
    creatures, dungeon = Creatures(geo), Dungeon()
    z = START_Z
    dungeon.shell(6, z, ENTRANCE, 10)
    start = [CENTRE_X, FLOOR_Y, z + 5]
    dungeon.put("Player", 0, 0, z + 5)
    dungeon.put("Leaderboard_EndGame", -5, 0, z + 9, 90)
    for x in (-4, 4):
        dungeon.put(LAMP, x, 0, z + 2)
        dungeon.put("Chest_Minor_Food_Titan", x, 0, z + 5, 90 if x < 0 else -90)
    dungeon.put(CEILING_LAMP, 0, 9, z + 9)
    z += ENTRANCE
    rooms, doors = [], []
    for room in plan:
        doors.append(dungeon.corridor(z))
        z += CORRIDOR
        rooms.append(dungeon.room(room, creatures, name, z))
        z += rooms[-1]["Max"][2] - rooms[-1]["Min"][2]
    doors.append(dungeon.corridor(z))
    z += CORRIDOR
    dungeon.shell(11, z, FINAL, 18)
    for step in range(3):
        for x in range(-6 + step, 7 - step):
            for dz in range(7 + step, FINAL - 2):
                dungeon.set(x, step, z + dz, ROCK if dz == 7 + step else STONE)
    dungeon.put("Chest_EndGame", 0, 3, z + 12, 180)
    for x in (-9, 9):
        dungeon.put(LAMP, x, 0, z + 4)
        dungeon.put(LAMP, x, 0, z + 14)
    dungeon.put("Chest_Adventure_End", -8, 0, z + 9, 90)
    dungeon.put(CEILING_LAMP, 0, 17, z + 6)
    dungeon.open_corridors()
    finish = {"Min": [CENTRE_X - 11, FLOOR_Y, z], "Max": [CENTRE_X + 12, FLOOR_Y + 18, z + FINAL]}
    end = z + FINAL + WALL
    if end > SIZE_CHUNKS[2] * 32:
        raise SystemExit(f"{biome} needs {end} voxels")
    data = {
        "mapSizeChunks": dict(zip("xyz", SIZE_CHUNKS)),
        "biomeName": name,
        "palette": palette,
        "timeOfDayPreset": "EndGame",
        "genericVoxels": GENERIC,
        "voxels": [{"x": x, "y": y, "z": vz, "block": block, "meta": 0} for (x, y, vz), block in dungeon.voxels.items()],
        "entities": dungeon.entities,
    }
    template = f"Dungeon_{biome}"
    with open(os.path.join(GAME, "Data", template + ".json.gz"), "wb") as f:
        f.write(gzip.compress(json.dumps(data, separators=(",", ":")).encode(), mtime=0))
    print(f"{template}: {len(dungeon.voxels)} voxels, {len(dungeon.entities)} entities, ends at z {end}")
    realm = "Arctic" if biome == "Mountain" else biome
    return {
        "Queue": f"EndGame_{realm}",
        "Template": template,
        "MapSpec": map_spec,
        "Quest": f"EndGameObjective_{realm}",
        "Board": str(uuid.uuid5(BOARD_NAMESPACE, biome)),
        "Display": f"AdventureRotation_EndGame_{biome}",
        "Start": start,
        "Doors": doors,
        "Rooms": rooms,
        "Finish": finish,
    }


def spawn_rules(geo):
    rules = {}
    for spawn in geo["SpawnParams"]:
        if not spawn["Name"].startswith(PREFIX):
            continue
        rules[spawn["Name"]] = {
            "Total": spawn["FiniteParams"]["MaxToSpawn"] if spawn["IsFinite"] else 0,
            "AtOnce": round(minmax(spawn["NumberToSpawn"])[1]),
            "Delay": minmax(spawn["RespawnDelay"]),
            "AfterAllDead": spawn["RespawnStyle"] == "AfterAllDead",
            "PlayerRange": spawn["SpawnRangeToPlayer"] if spawn["SpawnWithinPlayerRange"] else 0,
            "Scatter": spawn["MaxDistanceFromSpawnPosition"],
        }
    return rules


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    mode = next(m for m in geo["GameModeProperties"] if m["Name"] == "GameMode_EndGame")["GameplaySettings"]
    rules = {
        "MinimumPlayers": mode["MinUsersRequiredToPlay"],
        "CraftingSeconds": mode["MaximumCraftingTimeInSeconds"],
        "Phases": PHASES,
        "SpawnParams": spawn_rules(geo),
        "Dungeons": [build(geo, biome) for biome in DUNGEONS],
    }
    with open(RULES_OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(rules, f, indent=1)
    print(f"rules -> {RULES_OUT}")


if __name__ == "__main__":
    main()
