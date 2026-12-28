import json
import os

from targets import BUNDLE, GAME, GEODATA
OUT = os.path.join(GAME, "Data", "CombatStats.txt")
ITEMS_OUT = os.path.join(GAME, "Data", "ItemCombatStats.json")
PERKS_OUT = os.path.join(GAME, "Data", "ItemPerks.json")
ITEM_STATS = ("WeaponLevel", "WeaponLevelModifier", "ArmourLevel", "ArmourLevelModifier",
              "KnockbackDistance", "KnockbackStrength", "KnockbackResistance", "BaseHealthRegenRate", "HealthRegenPauseTime")


def stat(properties, name):
    return properties.get("Stat", {}).get(name, {}).get("Value", 0) if properties else 0


def low_health(name, compare):
    left, right = compare["Value1"]["Terms"], compare["Value2"]["Terms"]
    value = left[0]["Value"]
    if (compare["Operator"] != "LessThanOrEqual" or len(left) != 1 or len(right) != 1 or value["EntityType"] != "SourceEntity"
            or value["EntityValue"]["EntityValueType"] != "HealthFraction" or right[0]["Value"]["ValueType"] != "Number"):
        raise ValueError(f"{name}: this comparison is not supported")
    return right[0]["Value"]["Number"]


def condition_tree(reference, conditions):
    name, invert = reference.get("Condition", ""), reference.get("Invert", False)
    if not name:
        return {"Test": "Always", "Invert": invert}
    entry = conditions.get(name)
    if not entry:
        return {"Test": "Never", "Invert": invert}
    test = entry["Test"]
    node = {"Test": test, "Invert": invert != entry.get("Invert", False)}
    if test in ("ConditionOrList", "ConditionAndList"):
        node["Of"] = [condition_tree(r["ConditionReference"], conditions)
                      for r in entry[test]["ConditionList"]["ConditionReferences"]]
    elif test == "GameModeIs":
        node["Value"] = entry[test]["GameMode"]
    elif test == "BiomeIs":
        node["Value"] = entry[test]["Biome"]
    elif test == "EntityHasTag":
        node["Value"] = entry[test]["Tag"]
        node["OfTarget"] = entry["EntityType"] == "TargetEntity"
    elif test == "PlayersNearby":
        node["Value"] = str(entry[test]["NumberOfPlayers"])
    elif test == "CompareValue":
        node["Test"] = "HealthFractionAtMost"
        node["Value"] = str(low_health(name, entry[test]))
    else:
        raise ValueError(f"{name}: test {test} is not supported")
    return node


def perk_changes(perk, effects, conditions, stats=ITEM_STATS):
    changes = []
    for reference in perk.get("Effects", []):
        effect = effects.get(reference["Effect"], {})
        change = effect.get("StatChange")
        if not change or change.get("Stat") not in stats:
            continue
        changes.append({
            "Stat": change["Stat"], "Operation": change["Operation"], "Value": change["Value"],
            "Final": bool(change.get("ApplyToCharacterFinalStat")),
            "Condition": condition_tree(effect.get("Condition", {}), conditions),
        })
    return changes


def item_changes(resource, perks, effects, conditions):
    return [change for entry in resource.get("PerkEntries", [])
            for change in perk_changes(perks.get(entry["Value"].lower(), {}), effects, conditions)]


def rolled_perks(geo, perks, effects, conditions):
    tables = {table["Name"]: table["Perks"] for table in geo["WeightedPerkTable"]}
    sets = {s["Name"]: [[{"Perk": p["Value"], "Weight": p["Weight"]} for p in tables[slot["PerkTable"]]] for slot in s["Slots"]]
            for s in geo["VariablePerkSet"]}
    items = {r["Name"]: [e["Set"] for e in r["VariablePerkEntries"]] for r in geo["Resources"] if r["VariablePerkEntries"]}
    names = {p["Perk"] for slots in sets.values() for slot in slots for p in slot}
    names |= {e["Value"] for loot in geo["LootLists"] for entry in loot["Entries"] for e in entry["Perks"]["PerkEntries"]}
    changes = {n: perk_changes(perks[n.lower()], effects, conditions, ITEM_STATS + ("Health",)) for n in sorted(names)}
    return {"Perks": changes, "Sets": sets, "Items": items}


def with_perks(properties, perk_names, perks, effects):
    stats = {name: value.get("Value", 0) for name, value in properties.get("Stat", {}).items()}
    picked = [effects.get(e["Effect"], {}) for name in perk_names
              for e in perks.get(name.lower(), {}).get("Effects", [])]
    changes = [e.get("StatChange") for e in picked if not e.get("Condition", {}).get("Condition")]
    changes = [c for c in changes if c and c.get("Stat") in stats]
    for operation in ("Add", "Multiply", "Override"):
        for change in changes:
            if change["Operation"] != operation:
                continue
            if operation == "Add":
                stats[change["Stat"]] += change["Value"]
            elif operation == "Multiply":
                stats[change["Stat"]] *= change["Value"]
            else:
                stats[change["Stat"]] = change["Value"]
    return {"Stat": {name: {"Value": value} for name, value in stats.items()}}


def levels(properties):
    weapon = stat(properties, "WeaponLevel") + stat(properties, "WeaponLevelModifier")
    armour = stat(properties, "ArmourLevel") + stat(properties, "ArmourLevelModifier")
    return weapon, armour


def knockback(properties):
    return tuple(stat(properties, name) for name in ("KnockbackDistance", "KnockbackStrength", "KnockbackResistance"))


def row(kind, name, health, properties):
    weapon, armour = levels(properties)
    distance, strength, resistance = knockback(properties)
    creature = stat(properties, "CreatureLevel") + stat(properties, "CreatureLevelModifier")
    return f"{kind} {name} {health:g} {weapon:g} {armour:g} {distance:g} {strength:g} {resistance:g} {creature:g}"


def main():
    with open(os.path.join(BUNDLE, "GeoData.json"), encoding="utf-8") as f:
        geo = json.load(f)
    with open(os.path.join(BUNDLE, "Entities.json"), encoding="utf-8") as f:
        entities = next(iter(json.load(f).values()))
    properties = {p["Name"].lower(): p for p in geo["PhysicalProperties"]}
    perks = {p["Name"].lower(): p for p in geo["Perks"]}
    effects = {e["Name"]: e for e in geo["PerkEffects"]}
    rows = []
    for entity in entities:
        components = entity.get("client", {}).get("components", {})
        if "clienthealthcomponent" not in components and not {"proximitycomponent", "clientlogiccomponent"} <= set(components):
            continue
        name = entity["parameters"].get("physicalproperties", {}).get("value")
        entity_properties = properties.get(name.lower()) if name else None
        if not entity_properties:
            continue
        inherent = entity["parameters"].get("inherentperklist", {}).get("value") or []
        entity_properties = with_perks(entity_properties, inherent, perks, effects)
        rows.append(row("Entity", entity["Name"], stat(entity_properties, "Health"), entity_properties))
    conditions = {c["Name"]: c for c in geo["Conditions"]}
    items = {}
    for resource in geo["Resources"]:
        resource_properties = properties.get(resource.get("PhysicalProperties", "").lower())
        stats = {name: stat(resource_properties, name) for name in ITEM_STATS if stat(resource_properties, name)}
        changes = item_changes(resource, perks, effects, conditions) if resource_properties else []
        if stats or changes:
            items[resource["Name"]] = {"Stats": stats, "Changes": changes}
    with open(ITEMS_OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("{\n" + ",\n".join(f"{json.dumps(name)}: {json.dumps(items[name], separators=(',', ':'))}"
                                   for name in sorted(items)) + "\n}\n")
    print(f"{len(items)} items -> {ITEMS_OUT}")
    rolled = rolled_perks(geo, perks, effects, conditions)
    with open(PERKS_OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("{\n" + ",\n".join(
            f"{json.dumps(part)}: {{\n" + ",\n".join(f"{json.dumps(k)}: {json.dumps(v, separators=(',', ':'))}" for k, v in rolled[part].items()) + "\n}"
            for part in rolled) + "\n}\n")
    print(f"{len(rolled['Items'])} items with rolled perks -> {PERKS_OUT}")
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(sorted(rows)) + "\n")
    print(f"{len(rows)} rows -> {OUT}")


if __name__ == "__main__":
    main()
