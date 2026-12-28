import json
import math
import os
import re

from targets import GAME, GEODATA

OUT = os.path.join(GAME, "Data", "AdventureQuests.json")
ENTITIES = os.path.join(GAME, "Data", "Entities.json")
ROOT_FEATURE = "Adventure_Terrain"
FINALS = {
    "AQ_Forest_Mastery_10": {},
    "AQ_Jungle_Mastery_10": {
        "FeatureGroup_Overground_Satsu_Village_Island": ("Village", ["Jungle_Lizard_WardrakeTakara_BOSS_3"]),
        "FeatureGroup_Overground_Satsu_Village": ("Fort", ["Jungle_Lizard_WardrakeHokkush_BOSS_3", "Jungle_Lizard_Brute_BOSS_3"]),
    },
}
FINAL_CREATURES = "CreatureSet_Jungle_LizardPeople"
TITAN_DUNGEON = "Dungeon_Titan_Dungeon"
ARRIVAL = "Player_Start_Point_1"
MAX_CREATURE_KINDS = 6
GUARDS = 5
GUARDS_IN_ROOM = 3
GUARDS_WITH_BOSS = 3
MAX_GUARDS = 12
KILLS_PER_GUARD = 2
PHOTO_LANDMARKS = ("FeatureGroup_Secondary_WoodcutterHut", "FeatureGroup_Secondary_Tavern_Inn", "FeatureGroup_Secondary_Graveyard")

CHESTS = {
    "Chest_Adventure_End": "Chest_Adventure_End",
    "Chest_Feature_End": "Chest_Big",
    "Chest_Large_Empty": "Chest_Big",
    "Chest_Titan": "Chest_EndGame",
    "Chest_Generic_Minor_Wood": "Chest_Minor_Wood",
    "Chest_Generic_Minor_Stone": "Chest_Minor_Stone",
    "Chest_Generic_Minor_Pelt": "Chest_Minor_Pelt",
    "Chest_Generic_Minor_Wax": "Chest_Minor_Wax",
    "Chest_Generic_Major_Wood": "Chest_Major_Wood",
}

STYLES = [
    ("Village", ("Village", "Town", "Hut", "Inn", "Mansion", "Villa", "House", "Building")),
    ("Fort", ("Fort", "Castle", "Tower", "Outpost", "Barracks", "Palace", "Base")),
    ("Camp", ("Camp", "Oasis", "Crater", "Cave", "Caravan", "Stump", "Quarry", "Mine", "Airship", "Ship", "Floating")),
]


def get(value, *path):
    for key in path:
        value = value.get(key) if isinstance(value, dict) else None
    return value


def style_of(name):
    return next((style for style, words in STYLES if any(word in name for word in words)), "Ruin")


def nested(name, landmarks):
    if name.startswith(("Underworld_", "Connecting_Room_")) or name == ARRIVAL:
        return None
    if name.startswith("FeatureGroup_"):
        return None
    words = set(name.replace("Cathederal", "Cathedral").split("_"))
    owners = [entry for entry in landmarks if entry["Kind"] == "Surface"]
    return max(enumerate(owners), key=lambda pair: (len(words & set(pair[1]["Name"].split("_"))), pair[0]))[1] if owners else None


TUTORIAL = "FTUE_Adventure"


class Plan:
    def __init__(self, geo, entities, adventure):
        self.geo, self.entities, self.adventure = geo, entities, adventure
        self.landmarks, self.last, self.waiting = [], None, []
        self.biome = adventure["Name"].split("_")[1]
        self.biome = {"Arctic": "Mountain"}.get(self.biome, self.biome)

    def find(self, name):
        entry = next((entry for entry in self.landmarks if entry["Name"] == name), None)
        if entry:
            return entry
        kind, parent = "Surface", None
        if name == ARRIVAL:
            kind = "Arrival"
        elif name.startswith("Underworld_Titan_Dungeon_"):
            kind, parent = "Room", TITAN_DUNGEON
        elif name.startswith("Underworld_"):
            kind = "Room"
            entrance = next((other for other in reversed(self.landmarks) if other["Kind"] == "Entrance"), None)
            parent = (entrance or self.find("Connecting_Room_" + name.split("_")[1] + "_Top"))["Name"]
        elif name.startswith("Connecting_Room_") and name.endswith("_Top"):
            kind = "Entrance"
        elif (owner := nested(name, self.landmarks)) is not None:
            kind, parent = "Nested", owner["Name"]
        entry = {"Name": name, "Kind": kind, "Parent": parent, "Style": style_of(name),
                 "Chests": [], "Npcs": [], "Creatures": [], "Bosses": [], "Props": [], "Guards": 0}
        self.landmarks.append(entry)
        return entry

    def creatures(self, creature_set):
        names, seen = [], set()

        def allowed(filters):
            for key, wanted in (("ValidBiomes", "Biome"), ("ValidTimeOfDays", "TimeOfDay"), ("ValidEvents", "Event")):
                values = [value.get(wanted) for value in filters[key]["Values"]]
                if not values:
                    continue
                if key != "ValidBiomes":
                    return bool(filters[key]["Invert"])
                if (self.biome in values) == bool(filters[key]["Invert"]):
                    return False
            return True

        def expand(name):
            if name in seen:
                return
            seen.add(name)
            for entry in self.geo["CreatureLists"].get(name, {}).get("CreatureListEntries", []):
                if not allowed(entry["Filter"]):
                    continue
                if entry.get("SubList"):
                    expand(entry["SubList"])
                creature = entry.get("Name")
                if creature in self.entities and "BOSS" not in creature and creature not in names:
                    names.append(creature)

        for entry in self.geo["CreatureSets"][creature_set]["CreatureSetTypes"]["Creatures"]["CreatureSetEntries"]:
            if allowed(entry["Filter"]):
                expand(entry["CreatureList"])
        return names[:MAX_CREATURE_KINDS]

    def tags(self, name):
        return [tag.lower() for tag in get(self.entities, name, "parameters", "taglist", "value") or []]

    def victims(self, check, landmark):
        where = get(check, "EntityFromLandmark", "BelongsToLandmark")
        entry = self.find(where) if where else landmark or self.find(ARRIVAL)
        boss = get(check, "EntityFilter", "SpecificEntity")
        if boss and any(boss in other["Bosses"] for other in self.landmarks):
            return
        if boss:
            if boss not in self.entities:
                raise ValueError(f"{self.adventure['Name']}: no entity {boss}")
            if boss not in entry["Bosses"]:
                entry["Bosses"].append(boss)
            return
        tag = (get(check, "EntityFilter", "EntityWithTag") or "").lower()
        if not tag:
            return
        pool = entry["Creatures"] if where else [name for other in self.landmarks for name in other["Creatures"]]
        if any(tag in self.tags(name) for name in pool):
            return
        if tag == "boss" and entry["Bosses"]:
            return
        native = {"Mountain": "Arctic"}.get(self.biome, self.biome)
        found = [name for name in self.entities if tag in self.tags(name) and "aicreature" in self.tags(name)
                 and "BOSS" not in name.upper() and (name.startswith(native) or name.lower().startswith(tag))]
        if tag == "boss":
            entry["Bosses"] = [name for name in self.entities if name.startswith(native) and name.endswith("_BOSS_2")][-1:]
            return
        if not found:
            entry["Props"] = ["Crate_A", "Crate_B"] if tag == "genericstorageprop" else []
            if not entry["Props"]:
                raise ValueError(f"{self.adventure['Name']}: nothing has the tag {tag}")
            return
        if entry["Kind"] == "Arrival":
            entry = next((other for other in self.landmarks if other["Kind"] == "Surface" and not other["Npcs"]), None) or self.find("FeatureGroup_Secondary_Ransaked_Camp")
        entry["Creatures"] = found[:3] + entry["Creatures"][:3]

    def guard(self, check, landmark, kills):
        site = landmark or next((entry for entry in self.landmarks if entry["Creatures"]), None)
        if not site or not site["Creatures"] or get(check, "EntityFilter", "SpecificEntity"):
            return
        tag = (get(check, "EntityFilter", "EntityWithTag") or "").lower()
        wanted = sum(not tag or tag in self.tags(name) for name in site["Creatures"])
        if wanted:
            site["Guards"] = max(site["Guards"], math.ceil(kills / KILLS_PER_GUARD * len(site["Creatures"]) / wanted))

    def npc(self, entity, landmark):
        if entity and entity in self.entities and not any(entity in entry["Npcs"] for entry in self.landmarks):
            (landmark or self.find(ARRIVAL))["Npcs"].append(entity)

    def chest(self, quest, check, features):
        where = get(check, "ChestInLandmark", "BelongsToLandmark")
        entry = self.find(where) if where else self.last or self.find(ARRIVAL)
        wanted = next((CHESTS[feature] for feature in features if feature in CHESTS), None)
        entity = wanted or ("Chest_Big" if check.get("ChestTag") in ("LargeChest", "QuestChest") else "Chest_Minor_Wood")
        entry["Chests"].append({"Entity": entity, "Quest": quest})

    def step(self, name):
        quest = self.geo["JobChallenges"][name]
        features = [feature.get("Feature", "") for feature in get(quest, "MapGenerationData", "RequiredFeatures") or []]
        params = quest.get(quest["ActionName"] + "Params") or {}
        action = quest["ActionName"]
        target = None

        if action == "DiscoverLandmark":
            where = get(params, "LandmarkCheck", "BelongsToLandmark")
            target = self.find(where) if where else None
        elif action == "TakePhoto":
            where = get(params, "LandmarkPhotoParams", "LandmarkCheck", "BelongsToLandmark")
            target = self.find(where) if where else None
        elif action == "Kill":
            where = get(params, "KillCheckParams", "EntityFromLandmark", "BelongsToLandmark")
            target = self.find(where) if where else None
        elif action == "Possess":
            for check in (get(params, "DropInChests", "ChestCheck", "ChestInLandmark"), get(params, "DropFromKills", "KillCheck", "EntityFromLandmark")):
                if get(check, "BelongsToLandmark"):
                    target = self.find(check["BelongsToLandmark"])

        for feature in features:
            if feature.startswith("FeatureGroup_"):
                target = self.find(feature)

        if target:
            self.last = target

        if action == "FindChest" and not target:
            where = get(params, "ChestCheck", "ChestInLandmark", "BelongsToLandmark")
            target = self.find(where) if where else None

        creature_set = get(quest, "MapGenerationData", "FeatureOverrides", "CreatureSet")
        if creature_set and target:
            target["Creatures"] = self.creatures(creature_set) or target["Creatures"]

        if action == "Kill":
            self.victims(params["KillCheckParams"], target)
            self.guard(params["KillCheckParams"], target, quest.get("NumberRequired", 1))
        elif action == "FindChest":
            self.chest(name, params["ChestCheck"], features)
        elif action == "Possess":
            if get(params, "DropFromKills", "NumberToDrop"):
                self.waiting.append((quest, target))
            if get(params, "DropInChests", "NumberToDrop"):
                self.chest(name, params["DropInChests"]["ChestCheck"], features)
        elif action == "CompleteNarrative":
            narrative_list = get(params, "EntityNarrativeListData", "NarrativeListParams", "NarrativeList")
            if narrative_list:
                self.npc(get(self.geo["NarrativeLists"], narrative_list, "SpeakerParams", "EntityData", "Entity"), self.last)

        for feature in features:
            if feature.startswith("QUEST_NPC_"):
                plain = re.sub(r"_Spawner$", "", feature)
                names = (plain, plain.replace("_Step_", "_"), re.sub(r"_Step_\d+", "", plain))
                self.npc(next((name for name in names if name in self.entities), None), self.last)
        self.npc(quest.get("HandInToNPC"), self.last)

    def walk(self, name, seen):
        while name in self.geo["JobChallenges"] and name not in seen:
            seen.add(name)
            self.step(name)
            quest = self.geo["JobChallenges"][name]
            for child in get(quest, "CompleteQuestParams", "SpecificQuests") or []:
                self.walk(child["Quest"], seen)
            name = get(quest, "Chain", "NextChallengeInChain")

    def build(self):
        seen = set()
        for name, (style, bosses) in FINALS.get(self.adventure["Name"], {}).items():
            self.find(name).update(Style=style, Bosses=list(bosses), Creatures=self.creatures(FINAL_CREATURES), Guards=GUARDS)
        self.walk(self.adventure["PrimaryAdventureQuest"], seen)
        for quest, landmark in self.waiting:
            drop = quest["PossessParams"]["DropFromKills"]
            self.victims(drop["KillCheck"], landmark)
            self.guard(drop["KillCheck"], landmark, quest.get("NumberRequired", 1) / drop["NumberToDrop"] * 100 / drop["PercentChanceToDrop"])
        for feature in self.adventure.get("RequiredFeatures") or []:
            name = get(feature, "FeatureOrFeatureList", "Feature") or ""
            if name.startswith("FeatureGroup_"):
                self.find(name)
        photos = max((self.geo["JobChallenges"][name].get("NumberRequired", 1) for name in seen
                      if get(self.geo["JobChallenges"][name], "TakePhotoParams", "LandmarkPhotoParams")), default=0)
        for name in PHOTO_LANDMARKS:
            if len([entry for entry in self.landmarks if entry["Kind"] != "Arrival"]) < photos:
                self.find(name)
        for entry in self.landmarks:
            usual = GUARDS_IN_ROOM if entry["Kind"] == "Room" else GUARDS_WITH_BOSS if entry["Bosses"] else GUARDS
            entry["Guards"] = 0 if not entry["Creatures"] else 1 if entry["Kind"] == "Nested" else min(max(entry["Guards"], usual), MAX_GUARDS)
        return {"Quest": self.adventure["PrimaryAdventureQuest"], "Steps": sorted(seen), "Landmarks": self.landmarks}, seen


def resource(challenge):
    return get(challenge, "PossessParams", "ItemSpec", "ItemSpec", "ItemSpec", "Resource")


ENTRANCES = {"Crypt": "ChurchCrypt", "FightingPit": "Coliseum", "HiddenCity": "Hidden_City", "ImperialPrison": "Imperial_Prison", "SunkenTemple": "Sunken_Temple"}


def entrance_names(landmarks, adventures):
    names = {}
    for landmark in (landmark for plan in adventures.values() for landmark in plan["Landmarks"]):
        name = landmark["Name"]
        if name not in landmarks and name.startswith("Connecting_Room_") and name.endswith("_Top"):
            place = name[len("Connecting_Room_"):-len("_Top")]
            names[name] = f"Dungeon_{ENTRANCES.get(place, place)}"
            assert names[name] in landmarks, name
    return dict(sorted(names.items()))


def main():
    with open(GEODATA, encoding="utf-8-sig") as f:
        geo = json.load(f)
    with open(ENTITIES, encoding="utf-8-sig") as f:
        entities = {entry["Name"]: entry for entry in next(iter(json.load(f).values()))}

    landmarks = [entry["Name"] for entry in sorted(geo["SharedLandmarkDatas"], key=lambda entry: entry["Index"])]
    tables = {name: {entry["Name"]: entry for entry in geo[name]}
              for name in ("JobChallenges", "CreatureLists", "CreatureSets", "NarrativeLists")}
    adventures, quests = {}, set()

    for adventure in sorted(geo["Adventures"], key=lambda entry: entry["Name"]):
        if adventure.get("RootFeature") != ROOT_FEATURE and adventure["Name"] not in FINALS or not adventure["Name"].startswith("AQ_") or not adventure.get("PrimaryAdventureQuest"):
            continue
        if adventure["PrimaryAdventureQuest"] not in tables["JobChallenges"]:
            continue
        adventures[adventure["Name"]], seen = Plan(tables, entities, adventure).build()
        quests |= seen

    tutorial = next(entry for entry in geo["Adventures"] if entry["Name"] == TUTORIAL)
    plan = Plan(tables, entities, tutorial)
    tutorial_steps = set()
    plan.walk(tutorial["PrimaryAdventureQuest"], tutorial_steps)
    adventures[TUTORIAL] = {"Quest": tutorial["PrimaryAdventureQuest"], "Steps": sorted(tutorial_steps), "Landmarks": []}

    others = {resource(challenge) for name, challenge in tables["JobChallenges"].items() if name not in quests}
    items = sorted({item for name in quests if (item := resource(tables["JobChallenges"][name])) and item.startswith("Quest_Item_")} - others)
    completion = {entry["Name"]: entry["XPForCompletingAdventure"] for entry in geo["Biomes"]}

    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump({"SharedLandmarks": landmarks, "EntranceNames": entrance_names(landmarks, adventures), "CompletionXp": completion, "Challenges": sorted(name for name in tables["JobChallenges"] if name.startswith("AQ_") or name in tutorial_steps), "QuestItems": items,
                   "Adventures": adventures}, f, separators=(",", ":"))

    print(f"{len(adventures)} adventures, {len(quests)} quest steps, {sum(len(plan['Landmarks']) for plan in adventures.values())} landmarks, "
          f"{len(items)} quest items -> {OUT}")


if __name__ == "__main__":
    main()
