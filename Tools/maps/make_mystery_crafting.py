import json
import os

from targets import GAME, GEODATA

OUT = os.path.join(GAME, "Data", "MysteryCrafting.json")
RECIPE = "Build_Firecracker"

STATS = ("ProjectileSpinFactor", "NumOnDeathEffects", "OnDeathEffectColour", "OnDeathEffectScale", "TrailEffectColour",
         "OnDeathEffectPattern", "TrailEffectScale", "OnDeathEffectSoundIndex", "TrailEffectSoundIndex",
         "PrimaryResourceColour", "SecondaryResourceColour")
COLOURS = ("None", "Black", "Blue", "Brown", "Cyan", "Green", "Grey", "Lime", "Orange", "Pink", "Purple", "Red", "White",
           "Yellow", "PVP_Red", "PVP_Blue")
MAPS = {"Rarity": "RarityMap", "PrimaryColour": "PrimaryColourMap"}


def stat(name, prop):
    source, output = prop["InputType"], prop["Output"]
    is_colour = output["OutputType"] == "Colour"
    mapping = prop[MAPS[source]]["Mapping"] if source in MAPS else {}
    row = {
        "Name": name,
        "Input": source,
        "Slots": [int(slot["Slot"]) - 1 for slot in prop["InputOperation"]["CraftingSlot"]],
        "Pick": prop["InputOperation"]["OperationType"],
        "IsColour": is_colour,
        "Map": {key: COLOURS.index(value["Colour"]) if is_colour else value["Number"] for key, value in mapping.items()},
    }
    if not is_colour:
        operations = output["Operations"]
        assert not operations["ReverseLerp"]
        clamp = operations.get("ClampProperties") if operations["Clamp"] else None
        row.update(Multiply=operations["Multiplication"], Add=operations["Addition"],
                   Min=clamp["Min"] if clamp else None, Max=clamp["Max"] if clamp else None)
    return row


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    recipe = next(r for r in geo["Recipes"] if r["Name"] == RECIPE)
    tag = next(extra["RequiredTag"] for extra in recipe["ExtraInputs"] if extra.get("RequiredTag"))
    properties = {p["Name"]: p for p in geo["MysteryCraftingProperty"]}
    mappings = geo["MysteryCraftingComponentData"][0]["MysteryCraftingStatMapping"]["StatMappings"]
    data = {
        "Output": recipe["Output"]["Resource"],
        "Stats": [stat(name, properties[mappings[name]["Mapping"]]) for name in STATS],
        "Ingredients": {r["Name"]: {"Value": r["TotalValue"], "Rarity": r["RarityLevel"]} for r in geo["Resources"]
                        if any(value["Value"] == tag for value in r["TagList"]["Values"])},
        "MaterialColours": {m["Name"]: m["Colour"] for m in geo["Materials"]},
    }
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, indent=1)
        f.write("\n")
    print(f"{len(data['Stats'])} stats, {len(data['Ingredients'])} ingredients -> {OUT}")


if __name__ == "__main__":
    main()
