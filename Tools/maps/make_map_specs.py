import json
import os

from targets import GAME, GEODATA
OUT = os.path.join(GAME, "Data", "MapSpecs.txt")
TITLES = {"Empty": "Wilderness", "Ruins": "Ruins", "Bedrock": "Bedrock", "LumoLand": "LumoLand"}
BIOMES = {"Mountain": "Ice"}
TEMPLATES = {"Empty": "FlatIsland", "LumoLand": "FlatIsland", "Bedrock": "MinimalIsland", "Ruins": "RuinIsland"}

RUIN_BIOMES = {"Forest": "", "Mountain": "Arctic", "Desert": "Desert", "Jungle": "Jungle"}
FIRST_ISLAND = "MapSpec_Home_Island_Ruin_Adventure_Forest"


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    adventures = {a["Name"]: a for a in geo["Adventures"]}
    home_palettes = {b["Name"]: b["HomeIslandPalette"] for b in geo["Biomes"] if b.get("HomeIslandPalette")}
    rows = []
    for entry in sorted(geo["MapSpecs"], key=lambda e: e["Index"]):
        spec = entry["Data"]
        adventure = adventures.get(spec["Adventure"])
        if adventure is None:
            continue
        time_of_day = spec["TimeOfDay"] if spec["TimeOfDay"]["TimeOfDayPreset"] or spec["TimeOfDay"]["TimeOfDayPresetList"] else adventure["TimeOfDay"]
        is_built_home = adventure.get("WorldType") == "HomeIsland" and "_Flat_" not in spec["Adventure"]
        palette = home_palettes.get(spec["Biome"], spec["Palette"]) if is_built_home else spec["Palette"]
        fields = [
            entry["Name"], entry["TotalValue"], adventure["RootFeature"],
            spec["Biome"], spec["Region"], spec["Adventure"], spec["Difficulty"], palette,
            spec["FeatureCreatureSet"], spec["TerrainCreatureSet"], spec["CaveCreatureSet"],
            time_of_day["TimeOfDayPreset"], time_of_day["TimeOfDayPresetList"],
            spec["MapSizeCategory"], spec["MapSize"], spec["TerrainGenerator"], spec["ActiveEvent"],
        ]
        rows.append(" ".join(str(field) or "-" for field in fields))
    initial = [f"InitialGuildIsland {biome['Name']} {biome['InitialGuildIsland']}" for biome in geo["Biomes"] if biome.get("InitialGuildIsland")]
    for entry in sorted(geo["MapSpecs"], key=lambda e: e["Index"]):
        spec = entry["Data"]
        adventure = adventures.get(spec["Adventure"], {})
        title = adventure.get("InitialHomeIslandTitle")
        if adventure.get("WorldType") == "HomeIsland" and entry["Name"].startswith("MapSpec_Home_Island_") and title in TEMPLATES:
            template = TEMPLATES[title] + (RUIN_BIOMES[spec["Biome"]] if title == "Ruins" else "")
            initial.append(f"HomeIslandDeed {entry['Name']} {template} {BIOMES.get(spec['Biome'], spec['Biome'])} {TITLES[title]}")
    initial.append(f"InitialHomeIsland {FIRST_ISLAND}")
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(rows + initial) + "\n")
    print(f"{len(rows)} map specs, {len(initial)} island rows -> {OUT}")


if __name__ == "__main__":
    main()
