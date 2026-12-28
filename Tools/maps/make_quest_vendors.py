import json
import os
import re
from collections import Counter

from targets import GAME, GEODATA

OUT = os.path.join(GAME, "Data", "QuestVendors.json")

CAMPS = {
    "Blacksmith": [("FeatureGroup_Secondary_BlacksmithHut", "Village")],
    "Builder": [("FeatureGroup_Secondary_Logging_Site", "Camp"), ("FeatureGroup_Secondary_Built_Camp", "Camp")],
    "Gatherer": [("FeatureGroup_Secondary_Orchard", "Camp"), ("FeatureGroup_Secondary_Settled_Camp", "Camp")],
    "Miner": [("FeatureGroup_Secondary_Small_Mine", "Camp"), ("FeatureGroup_Secondary_Cave_Mouth", "Camp")],
    "Hunter": [("FeatureGroup_Secondary_HunterHut", "Village"), ("FeatureGroup_Secondary_HunterCamp", "Camp")],
    "Scout": [("FeatureGroup_Secondary_LookoutTower", "Camp"), ("FeatureGroup_Secondary_Ranger_tower", "Camp")],
    "TravellingVendor": [("FeatureGroup_Secondary_FloatingTradingPost", "Camp"), ("FeatureGroup_Secondary_DeadCaravan", "Camp")],
}
ADVENTURES = {"Gatherer_FTUE": "FTUE_Adventure"}
SLOTS = ("Primary", "Secondary", "Tertiary", "Quaternary")
CRAFTING_DEVICE = "Crafting_Device"


def biomes(name, conditions, invert=False):
    condition = conditions[name]
    if condition["Test"] == "BiomeIs":
        if condition["Invert"] != invert:
            raise ValueError(f"{name}: inverted biome")
        return [condition["BiomeIs"]["Biome"]]
    if condition["Test"] != "ConditionOrList":
        raise ValueError(f"{name}: {condition['Test']} is not a biome test")
    references = condition["ConditionOrList"]["ConditionList"]["ConditionReferences"]
    return [biome for entry in references for biome in biomes(entry["ConditionReference"]["Condition"], conditions, entry["ConditionReference"]["Invert"])]


def specs(value):
    if isinstance(value, dict):
        if "Materials" in value and value.get("Resource"):
            yield value
        for child in value.values():
            yield from specs(child)
    elif isinstance(value, list):
        for child in value:
            yield from specs(child)


def main():
    with open(GEODATA, encoding="utf-8-sig") as f:
        geo = json.load(f)
    with open(os.path.join(GAME, "Data", "Entities.json"), encoding="utf-8-sig") as f:
        entities = next(iter(json.load(f).values()))

    challenges = {entry["Name"]: entry for entry in geo["JobChallenges"]}
    conditions = {entry["Name"]: entry for entry in geo["Conditions"]}
    resources = {entry["Name"]: entry for entry in geo["Resources"]}
    shared = {entry["Name"] for entry in geo["SharedLandmarkDatas"]}
    npcs = {(entry["parameters"].get("questvendorcomponentdata") or {}).get("value", ""): entry["Name"]
            for entry in entities if entry["Name"].startswith("NPC_") and isinstance(entry.get("parameters"), dict)}
    npcs = {str(key).lower(): value for key, value in npcs.items() if key}

    vendors, quest_biomes, names = [], {}, set()
    for entry in geo["QuestVendorComponentData"]:
        if entry["Name"] not in CAMPS and entry["Name"] not in ADVENTURES:
            continue
        camps = CAMPS.get(entry["Name"], [])
        for camp, _ in camps:
            if camp not in shared:
                raise ValueError(f"no landmark {camp}")
        quests = [quest["Quest"] for quest in entry["Quests"] if quest["Quest"] in challenges]
        job = Counter(challenges[name]["Job"] for name in quests).most_common(1)[0][0]
        quests = [name for name in quests if challenges[name]["Job"] == job]
        for name in quests:
            condition = (challenges[name].get("ValidationCondition") or {}).get("Condition")
            if condition:
                quest_biomes[name] = biomes(condition, conditions)
            while name in challenges and name not in names:
                names.add(name)
                name = (challenges[name].get("Chain") or {}).get("NextChallengeInChain")
        for name in (f"Complete_{entry['Name']}", f"CollectReward_{entry['Name']}"):
            if name in challenges:
                names.add(name)
        vendors.append({
            "Name": entry["Name"],
            "Entity": npcs[entry["Type"].lower()],
            "Adventure": ADVENTURES.get(entry["Name"]),
            "Counts": {count["MapSizeCategory"]: count["Value"] for count in entry["NumQuestForAdventureSize"]},
            "StartsByItself": all(challenges[name]["ActionName"] == "CompleteNarrative" for name in quests),
            "Quests": quests,
            "Camps": [{"Landmark": camp, "Style": style} for camp, style in camps],
            "Devices": [CRAFTING_DEVICE] if any(challenges[name]["ActionName"] == "Craft" for name in quests) else [],
        })

    categories = {}
    for challenge in challenges.values():
        for spec in specs(challenge.get(challenge["ActionName"] + "Params") or {}):
            slots = [((spec["Materials"].get(slot) or {}).get("MaterialOrDefault") or {}).get("Type") or "" for slot in SLOTS]
            if any(re.fullmatch(r"Biome\d", kind) for kind in slots) and spec["Resource"] in resources:
                own = resources[spec["Resource"]]["MaterialCategories"]
                categories[spec["Resource"]] = [own[slot]["Category"] for slot in SLOTS]

    wanted = {category for slots in categories.values() for category in slots if category}
    palettes = {}
    for palette in geo["BiomePalettes"]:
        info = palette["Materials"]["DefaultMaterialInfo"]
        palettes[palette["Name"]] = {category: [info[category][f"Material{tier}"] for tier in (1, 2, 3)] for category in sorted(wanted) if category in info}

    others = {spec for name, challenge in challenges.items() if name not in names and not name.startswith("AQ_")
              for spec in [s["Resource"] for s in specs(challenge.get(challenge["ActionName"] + "Params") or {})]}
    items = sorted({spec["Resource"] for name in names for spec in specs(challenges[name].get(challenges[name]["ActionName"] + "Params") or {})
                    if spec["Resource"].startswith("Quest_Item_")} - others)

    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump({"Vendors": vendors, "Challenges": sorted(names), "QuestBiomes": quest_biomes, "QuestItems": items,
                   "MapSizes": {size["Name"]: size["Category"] for size in geo["MapSizes"]},
                   "EmoteTags": {emote["Name"]: [tag["Value"] for tag in emote["Tags"]["Values"]] for emote in geo["Emotes"] if emote["Tags"]["Values"]},
                   "MaterialCategories": categories, "Palettes": palettes}, f, separators=(",", ":"))

    print(f"{len(vendors)} vendors, {len(names)} challenges, {len(items)} quest items, {len(categories)} items with realm materials, {len(palettes)} palettes -> {OUT}")


if __name__ == "__main__":
    main()
