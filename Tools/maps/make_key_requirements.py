import json
import os

from targets import BUNDLE, GAME, GEODATA

OUT = os.path.join(GAME, "Data", "KeyRequirements.json")


def key_item(entry):
    spec = entry["ItemSpec"]["ItemSpec"]
    material = spec.get("Materials", {}).get("Primary", {}).get("MaterialOrDefault", {}).get("Material") or None
    return {"Item": spec["Resource"], "Material": material, "Count": entry["Quantity"], "Consumed": entry["Consumed"]}


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    with open(os.path.join(BUNDLE, "Entities.json"), encoding="utf-8") as f:
        entities = json.load(f)["Entities"]
    names = {entry["Name"].lower(): entry["Name"] for entry in geo["KeyRequirements"]}
    locks = {e["Name"]: e.get("parameters", {}).get("keyrequirementcrc", {}).get("value") for e in entities}
    data = {
        "Requirements": {entry["Name"]: {"Scope": entry["Scope"], "Items": [key_item(item) for item in entry["KeyItems"]]} for entry in geo["KeyRequirements"]},
        "Entities": {entity: names[lock.lower()] for entity, lock in locks.items() if isinstance(lock, str) and lock},
    }
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, indent=1)
    print(f"{len(data['Requirements'])} requirements, {data['Entities']} -> {OUT}")


if __name__ == "__main__":
    main()
