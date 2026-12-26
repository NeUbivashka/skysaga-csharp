import gzip
import json
import os

from make_adventure_quests import ENTITIES, Plan
from make_dungeons import CEILING_LAMP, CORRIDOR, GENERIC, LAMP, METAL, ROCK, SIZE_CHUNKS, START_Z, STONE, WALL, Dungeon
from targets import GAME, GEODATA

ADVENTURE = "AQ_Forest_Mastery_10"
OUT = os.path.join(GAME, "Data", f"Adventure_{ADVENTURE}.json.gz")
ROOT = "Dungeon_Titan_Dungeon"
ROOM = "Underworld_Titan_Dungeon_LandMark_Room_"
BOSS = "Forest_Rawbone_Kras_Ascended"
CREATURE_SET = "CreatureSet_Rawbones"
SPAWN_PARAMS = "GenericFeatureSpawner"
PASSAGE_HALF, PASSAGE_HEIGHT = 3, 10
ENTRANCE = (11, 16, 10)
PILLARS = (11, 24, 18)
THRONE = (19, 32, 26)
TRIALS = (11, 24, 16)
JUDGEMENT = (11, 48, 16)


class TitanDungeon(Dungeon):
    def __init__(self, creatures):
        super().__init__()
        self.creatures, self.passages, self.placed, self.room_name = creatures, [], 0, None
        self.z = START_Z

    def begin(self, name, size):
        half, length, height = size
        self.shell(half, self.z, length, height)
        self.room_name = name
        self.entities.append({"name": "Landmark_FeatureGroup", "x": self.x, "y": self.y, "z": self.z + length // 2, "landmark": name,
                              "landmarkParent": ROOT, "bounds": [half + 1, height, length // 2 + 1]})

    def passage(self, length):
        self.z += length
        self.shell(PASSAGE_HALF, self.z, CORRIDOR, PASSAGE_HEIGHT)
        self.passages.append((self.x, self.y, self.z))
        self.z += CORRIDOR

    def open_passages(self):
        for self.x, self.y, z in self.passages:
            for x in range(-PASSAGE_HALF, PASSAGE_HALF + 1):
                for y in range(PASSAGE_HEIGHT):
                    for dz in range(-WALL, CORRIDOR + WALL):
                        self.clear(x, y, z + dz)
            for x in (-PASSAGE_HALF, PASSAGE_HALF):
                for y in range(PASSAGE_HEIGHT):
                    self.set(x, y, z + CORRIDOR // 2, METAL if y in (0, PASSAGE_HEIGHT - 1) else ROCK)

    def guard(self, x, y, dz, name=None):
        name = name or self.creatures[self.placed % len(self.creatures)]
        self.placed += 1
        self.put(name, x, y, self.z + dz, 180, landmarkOf=self.room_name, spawnParams=SPAWN_PARAMS)

    def box(self, xs, ys, zs, block):
        for x in xs:
            for y in ys:
                for dz in zs:
                    self.set(x, y, self.z + dz, block)

    def stairs(self, xs, first, count, rise=1):
        for step in range(count):
            self.box(xs, range(step * rise + rise), [first + step], ROCK)

    def lamp(self, *spots):
        for x, y, dz in spots:
            self.put(LAMP, x, y, self.z + dz)

    def ceiling(self, height, *depths):
        for dz in depths:
            self.put(CEILING_LAMP, 0, height - 1, self.z + dz)

    def build(self):
        half, length, height = ENTRANCE
        self.shell(half, self.z, length, height)
        self.put("Player", 0, 0, self.z + 5)
        self.entities.append({"name": "Landmark_FeatureGroup", "x": self.x, "y": self.y, "z": self.z + 5, "landmark": "Player_Start_Point_1", "bounds": [half, height, 5]})
        self.lamp((-9, 0, 2), (9, 0, 2), (-9, 0, 13), (9, 0, 13))
        self.ceiling(height, 8)
        for x in (-9, 9):
            self.put("Chest_Minor_Food_Titan", x, 0, self.z + 7, 90 if x < 0 else -90)
        self.passage(length)
        self.entities.append({"name": "Landmark_FeatureGroup", "x": self.x - 4, "y": self.y, "z": self.z + 78, "landmark": ROOT, "bounds": [32, 48, 82]})

        half, length, height = PILLARS
        self.begin(ROOM + "1", PILLARS)
        left = range(-half, -half + 7)
        self.stairs(left, 7, 8)
        self.box(left, range(8), range(15, length), STONE)
        for x in (-1, 5, 10):
            for dz in (6, 13, 20):
                self.box((x, x + 1) if x < 10 else (x,), range(height), (dz, dz + 1), ROCK)
                self.box((x, x + 1) if x < 10 else (x,), (0, height - 1), (dz, dz + 1), METAL)
        self.lamp((-4 + 1, 0, 1), (8, 0, 17), (3, 0, 22), (-half, 8, 16))
        self.ceiling(height, 11)
        for spot in ((3, 0, 9), (7, 0, 14), (2, 0, 17), (-8, 8, 18)):
            self.guard(*spot)
        self.put("Chest_Major_Food_Titan", 8, 0, self.z + 21, 180, landmarkOf=self.room_name)
        self.x, self.y = self.x - 8, self.y + 8
        self.passage(length)

        half, length, height = THRONE
        self.begin(ROOM + "2", THRONE)
        for side in (-1, 1):
            wing = [side * x for x in range(half - 6, half + 1)]
            self.stairs(wing, 5, 16)
            self.box(wing, range(16), range(21, length), STONE)
        self.box(range(-12, 13), range(14, 16), range(23, length), STONE)
        self.stairs(range(-5, 6), 17, 3)
        self.box(range(-5, 6), range(3), range(20, 26), STONE)
        self.box(range(-2, 3), range(3, 5), range(23, 25), ROCK)
        self.box(range(-2, 3), range(3, 10), (25,), ROCK)
        self.box((-2, 2), range(5, 7), (23, 24), METAL)
        self.lamp((-7, 0, 16), (7, 0, 16), (-10, 0, 3), (10, 0, 3), (-4, 3, 21), (4, 3, 21), (-10, 16, 30), (10, 16, 30))
        self.ceiling(height, 8, 20)
        for spot in ((-6, 0, 9), (6, 0, 9), (0, 0, 13), (-9, 0, 22), (9, 0, 22), (-6, 16, 27), (6, 16, 27)):
            self.guard(*spot)
        self.put("Chest_Major_Components_Titan", 0, 0, self.z + 29, 180, landmarkOf=self.room_name)
        self.y += 16
        self.passage(length)

        half, length, height = TRIALS
        self.begin(ROOM + "3", TRIALS)
        for dz, gap in ((5, -8), (10, 6), (15, -2)):
            for x in range(-half, half + 1):
                if not gap <= x <= gap + 2:
                    for depth in (0, 1):
                        self.put("Spike_Trap_Titan", x, 0, self.z + dz + depth)
        self.lamp((-half, 0, 2), (half, 0, 2), (-half, 0, 21), (half, 0, 21))
        self.ceiling(height, 12)
        for spot in ((6, 0, 8), (-5, 0, 13), (3, 0, 19), (-3, 0, 20)):
            self.guard(*spot)
        self.put("Chest_Major_Bomb_Titan", -9, 0, self.z + 19, 90, landmarkOf=self.room_name)
        self.passage(length)

        half, length, height = JUDGEMENT
        self.y -= 8
        self.begin(ROOM + "Boss", (half, length, height + 8))
        self.box(range(-half, half + 1), range(8), range(6), STONE)
        for step in range(8):
            self.box(range(-half, half + 1), range(7 - step), [6 + step], ROCK)
        for side in (-1, 1):
            for dz in (20, 28, 36):
                self.box([side * 9, side * 10], range(height + 8), (dz, dz + 1), ROCK)
        self.box(range(-5, 6), (0,), range(38, 46), STONE)
        self.lamp((-9, 8, 3), (9, 8, 3), (-half, 0, 16), (half, 0, 16), (-half, 0, 32), (half, 0, 32), (-7, 0, 44), (7, 0, 44))
        self.ceiling(height + 8, 12, 24, 36)
        self.guard(0, 0, 32, BOSS)
        for spot in ((-6, 0, 24), (6, 0, 24)):
            self.guard(*spot)
        self.put("Chest_Adventure_End", 0, 1, self.z + 43, 180, landmarkOf=self.room_name)
        end = self.z + length + WALL
        self.open_passages()
        return end


def main():
    with open(GEODATA, encoding="utf-8-sig") as f:
        geo = json.load(f)
    with open(ENTITIES, encoding="utf-8-sig") as f:
        entities = {entry["Name"]: entry for entry in next(iter(json.load(f).values()))}
    tables = {name: {entry["Name"]: entry for entry in geo[name]} for name in ("CreatureLists", "CreatureSets")}
    creatures = Plan(tables, entities, {"Name": ADVENTURE}).creatures(CREATURE_SET)
    dungeon = TitanDungeon(creatures)
    end = dungeon.build()
    top = max(y for _, y, _ in dungeon.voxels)
    if end > SIZE_CHUNKS[2] * 32 or top >= SIZE_CHUNKS[1] * 32:
        raise SystemExit(f"the dungeon needs {end} x {top} voxels")
    data = {
        "mapSizeChunks": dict(zip("xyz", SIZE_CHUNKS)),
        "genericVoxels": GENERIC,
        "voxels": [{"x": x, "y": y, "z": z, "block": block, "meta": 0} for (x, y, z), block in dungeon.voxels.items()],
        "entities": dungeon.entities,
    }
    with open(OUT, "wb") as f:
        f.write(gzip.compress(json.dumps(data, separators=(",", ":")).encode(), mtime=0))
    print(f"{len(dungeon.voxels)} voxels, {len(dungeon.entities)} entities, creatures {creatures}, ends at z {end}, top {top} -> {OUT}")


if __name__ == "__main__":
    main()
