import json
import os

from targets import BUNDLE, GAME, GEODATA
OUT = os.path.join(GAME, "Data", "LootTables.txt")


FILTERS = {"ValidBiomes": ("Biome", "biome"), "ValidAdventures": ("Adventure", "adventure"),
           "ValidDifficulties": ("Difficulty", "difficulty"), "ValidWorldTypes": ("WorldType", "world")}


def places(entry):
    fields = []
    for key, (value, field) in FILTERS.items():
        values = entry["Filter"][key]
        names = [v[value] for v in values["Values"]]
        if names:
            fields.append(f"{field}={'!' if values['Invert'] else ''}{','.join(names)}")
    return ";".join(fields) or "-"


DEFAULT_BOOST = 2
SLOTS = ("Primary", "Secondary", "Tertiary", "Quaternary")


def materials(spec):
    specs = spec.get("Materials", {})
    fields = []
    for slot in SLOTS:
        spec = specs.get(slot, {}).get("MaterialOrDefault", {})
        if spec.get("Type") == "Specific" and spec.get("Material"):
            fields.append(spec["Material"])
        elif spec.get("Type") == "Entity":
            fields.append("@entity")
        else:
            fields.append("-")
    return " ".join(fields)


TEACH_KEYS = ("RecipeVariant", "MysteryBoxSpec", "Emote", "PlayerSigil", "MapSpec", "Adventure", "Job")


def teach(spec):
    item = spec.get("TeachItem") or {}
    name = next((item[key] for key in TEACH_KEYS if item.get(key)), None)
    return f" teach {name}" if name else ""


def perks(entry):
    names = [e["Value"] for e in entry["Perks"]["PerkEntries"]]
    return f" perks {','.join(names)}" if names else ""


def boosted(entry):
    if entry["UseDefaultBoost"]:
        return ""
    spec = entry["BoostedItemSpec"]["ItemSpec"]
    return f" boosted {spec['Resource']} {entry['BoostedQuantity']} {materials(spec)}{teach(spec)}"


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    lines = [f"boost {r['Name']} {r['DefaultBoost']['QuantityMultiplier']:g}" for r in geo["Resources"]
             if r.get("DefaultBoost", {}).get("QuantityMultiplier", DEFAULT_BOOST) != DEFAULT_BOOST]
    for reward in geo["DestructionRewardComponentData"]:
        for hit in reward["HitLootTables"]:
            lines.append(f"hitloot {reward['Name']} {hit['LootTable']} {reward['HitLootTotalDropCount']}")
    for table in geo["LootTables"]:
        lines.append(f"table {table['Name']}")
        for entry in table["Entries"]:
            ref = entry["LootTableOrList"]
            kind, name = ("list", ref["LootList"]) if ref["LootList"] else ("table", ref["LootTable"])
            if not name:
                continue
            lines.append(f"  {kind} {name} {entry['Quantity']} {entry['SpawnPercentage']:g} {places(entry)}")
    for loot_list in geo["LootLists"]:
        lines.append(f"list {loot_list['Name']} {'all' if loot_list['AddAllValidItems'] else 'pick'}")
        for entry in loot_list["Entries"]:
            resource = entry["ItemSpec"].get("Resource")
            if not resource:
                continue
            lines.append(f"  item {resource} {entry['Quantity']} {entry.get('Frequency', 1):g} {places(entry)} {materials(entry['ItemSpec'])}{perks(entry)}{teach(entry['ItemSpec'])}{boosted(entry)}")
    for material in geo["Materials"]:
        if material.get("Category") == "Meat":
            lines.append(f"meat {material['Name']}")
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    print(f"{len(geo['LootTables'])} tables, {len(geo['LootLists'])} lists -> {OUT}")


if __name__ == "__main__":
    main()
