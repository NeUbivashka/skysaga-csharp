import json
import os

from targets import GAME, GEODATA
OUT = os.path.join(GAME, "Data", "BlueprintRules.json")
MODE = "GameMode_BlueprintStudio"
SLOTS = ("Primary", "Secondary", "Tertiary", "Quaternary")


def specs(geo, loadout):
    lists = {entry["Name"]: entry for entry in geo["InventoryLoadOutLists"]}
    for part in next(entry for entry in geo["InventoryLoadOuts"] if entry["Name"] == loadout)["Entries"]:
        for entry in lists[part["InventoryLoadOutList"]]["Entries"]:
            spec = entry["ItemSpec"]
            materials = [spec["Materials"].get(slot, {}).get("MaterialOrDefault", {}).get("Material") or None for slot in SLOTS]
            yield {"item": spec["Resource"], "materials": materials}


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    rules = geo["GlobalConstantsBlueprints"][0]
    settings = next(m for m in geo["GameModeProperties"] if m["Name"] == MODE)["GameplaySettings"]
    keep = {spec["item"] for spec in specs(geo, settings["ItemsToKeep"])}
    keep |= {r["Name"] for r in geo["Resources"] if settings["ResourceTypeToKeep"] in r}
    studio, cost, validation = rules["Studio"], rules["Studio"]["RetailCost"], rules["Studio"]["Validation"]
    data = {
        "maximumStudios": studio["MaximumStudios"],
        "commissionMultiplier": studio["Commission"]["RetailMultiplier"],
        "retailBase": cost["BaseValue"],
        "retailPropMultiplier": cost["PropMultiplier"],
        "retailSizeMultiplier": cost["SizeMultiplier"],
        "retailVoxelMultiplier": cost["VoxelMultiplier"],
        "maximumPropCount": validation["MaximumPropCount"],
        "maximumRetailCost": validation["MaximumRetailCost"],
        "minimumPropCount": validation["MinVoxelsOrProps"]["PropCount"],
        "minimumVoxelCount": validation["MinVoxelsOrProps"]["VoxelCount"],
        "purchaseMarkup": rules["Construction"]["PurchaseMarkupMultiplier"],
        "softToHardCurrency": rules["Shop"]["BlueprintSoftToHardCurrencyConversion"],
        "studioItem": rules["Shop"]["BlueprintStudioItemSpec"]["Resource"],
        "studioMapSpec": rules["Shop"]["BlueprintStudioItemSpec"]["TeachItem"]["MapSpec"],
        "projectorItem": rules["Shop"]["BlueprintConstructorItemSpec"]["Resource"],
        "projectorArea": rules["Construction"]["ConstructorAreaBlueprint"],
        "craftingSeconds": settings["MaximumCraftingTimeInSeconds"],
        "keepItems": sorted(keep),
        "addItems": list(specs(geo, settings["ItemsToAdd"])),
        "tags": [tag["Name"] for tag in geo["BlueprintTags"]],
    }
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, indent=1)
        f.write("\n")
    print(f"{len(keep)} kept items, {data['addItems']} added -> {OUT}")


if __name__ == "__main__":
    main()
