import json
import math
import os

from targets import GAME, GEODATA

OUT = os.path.join(GAME, "Data", "Shops.json")

COINS, MARKS, GLADIATOR, KEYSTONES = "Coins", "CrafterCurrency", "GladiatorCurrency", "SkySagaHardCurrency"
FURNITURE_SCROLL, DESIGN_TYPES = "Furniture", ("Clothing", "Tool", "InteractableDevice", "LogicNetworkDevice", "VoxelProp")

MYSTERY_BOXES = [
    "MysteryBox_Wood", "MysteryBox_Stone", "MysteryBox_Metal", "MysteryBox_Fabric", "MysteryBox_Leather",
    "MysteryBox_Ichor", "MysteryBox_Resources", "MysteryBox_AnimalSpawner",
    "MysteryBox_Settler_Gear_1", "MysteryBox_Settler_Gear_2", "MysteryBox_Settler_Gear_3",
    "MysteryBox_Forest_Uncommon_Gear", "MysteryBox_Desert_Uncommon_Gear", "MysteryBox_Jungle_Uncommon_Gear", "MysteryBox_Arctic_Uncommon_Gear",
    "MysteryBox_Forest_Rare_Gear", "MysteryBox_Desert_Rare_Gear", "MysteryBox_Jungle_Rare_Gear", "MysteryBox_Arctic_Rare_Gear",
    "MysteryBox_Forest_4_Master", "MysteryBox_Desert_4_Master", "MysteryBox_Jungle_4_Master", "MysteryBox_Arctic_4_Master",
]


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)

    economy = geo["GlobalConstantsEconomy"][0]
    rates = {COINS: 1, MARKS: economy["KnotsPerFactionCoin"], GLADIATOR: economy["KnotsPerFactionCoin"], KEYSTONES: economy["KnotsPerSkySagaHardCurrency"]}
    resources = {r["Name"]: r for r in geo["Resources"]}
    recipes = {r["Name"]: r for r in geo["Recipes"]}
    boxes = {b["MysteryBoxResource"]: b for b in geo["MysteryBoxSpecs"]}

    def price(value, currency):
        return {"item": currency, "quantity": max(math.ceil(value / rates[currency]), 1)}

    def entry(name, currency=COINS, quantity=1, value=None, **extra):
        value = resources[name]["TotalValue"] if value is None else value
        return {"item": name, **({"quantity": quantity} if quantity > 1 else {}), "costs": [price(value * quantity, currency)], **extra}

    def select(accept):
        return sorted((r for r in resources.values() if r["TotalValue"] > 0 and not r["Requirements"].get("Sigil") and accept(r)),
                      key=lambda r: (r["TotalValue"], r["Name"]))

    def scrolls(types, currency):
        found = {}
        for variant in sorted(geo["RecipeVariants"], key=lambda v: (v.get("RecipeTier") != "Basic", v["Index"])):
            recipe = recipes[variant["Recipe"]]
            output = resources.get((recipe.get("Output") or {}).get("Resource"), {})
            if (variant.get("RecipeTier") and not variant.get("SelectRandomTier") and not variant.get("PickCurrentPalette")
                    and recipe["CanEverBeLearned"] and not recipe["MakeAvailableToNewPlayers"] and recipe["TotalValue"] > 0
                    and output.get("ObjectType") in types and not output["Requirements"].get("Sigil")):
                found.setdefault(recipe["Name"], entry("Recipe_Teacher", currency, value=recipe["TotalValue"], teach=variant["Name"]))
        return list(found.values())

    fabrics = [m["Name"] for m in geo["Materials"] if m["Name"].startswith("Fabric_")]
    props = select(lambda r: r["ObjectType"] == "Furniture" and r["IsSellable"] and not r["HardCurrencyOnly"])
    devices = select(lambda r: not r["HardCurrencyOnly"] and "Mob_Spawner" not in r["Name"]
                     and (r["ObjectType"] == "LogicNetworkDevice" or r["Name"].startswith("RaceTimer") or r["Name"] == "Leaderboard"))
    cages = select(lambda r: "Mob_Spawner" in r["Name"])
    costumes = select(lambda r: r["ObjectType"] == "Clothing" and r["Requirements"].get("Job") == "Crafter" and r["TotalValue"] >= 5000)
    emotes = [e for e in geo["Emotes"] if not e["MakeAvailableToNewPlayers"] and not e["IsOnlyUsableByPremiumPlayers"] and e["TotalValue"] > 0]
    keystones = [r for r in select(lambda r: r["ObjectType"] == "PortalStone") if r["Name"].count("_") == 2]
    designs = scrolls(DESIGN_TYPES, MARKS)

    shops = {
        "HUB_NPC_Trader": {"items": [entry(n) for n in ("Wooden_Log", "Metal_Ore", "Cotton", "Pelt", "Bamboo", "Vine", "Bone_Fragment", "Wax", "CrystalGem")]},
        "HUB_NPC_MysteryBoxShop": {"items": [entry(n, MARKS, value=math.floor(boxes[n]["TotalValue"] / rates[MARKS]) * rates[MARKS]) for n in MYSTERY_BOXES]},
        "HUB_NPC_FabricShop": {"items": [entry(n, materials=[m]) for n in ("Cotton", "Wool") for m in fabrics]},
        "HUB_NPC_FoodShop": {"items": [entry(r["Name"]) for r in select(lambda r: any(t["Value"] == "Food" for t in r["TagList"]["Values"]) or r["Name"] == "Juice_Bottle")]},
        "HUB_NPC_FurnitureRecipeShop": {"pick": 10, "pool": scrolls((FURNITURE_SCROLL,), COINS)},
        "HUB_NPC_CrafterShop": {"pick": 10, "pool": designs},
        "HUB_NPC_ExplorerShop": {"items": [entry(r["Name"], MARKS) for r in select(lambda r: r["ObjectType"] == "Clothing" and r["Requirements"].get("Job") == "Explorer"
                                                                                  or r["Name"] == "Firecracker" or r["Name"].startswith(("Weapon_Explorer_Generic_Bomb", "Tool_Explorer_Generic_Pickaxe")))]},
        "HUB_NPC_GladiatorShop": {"items": [entry(r["Name"], GLADIATOR) for r in select(lambda r: r["Requirements"].get("Job") == "Gladiator")]},
        "HUB_NPC_InteractivePropSeller": {"items": [entry(r["Name"]) for r in devices]},
        "HUB_NPC_PropSeller": {"pick": 12, "pool": [entry(r["Name"]) for r in props]},
        "HUB_NPC_Beastmaster": {"items": [entry(r["Name"], KEYSTONES if r["HardCurrencyOnly"] else COINS) for r in cages]},
        "HUB_NPC_KeystoneShop": {"items": [entry(r["Name"]) for r in keystones]},
        "HUB_NPC_RareItemShop": {"pick": 6, "pool": [entry(r["Name"], limit=3, premiumLimit=6) for r in select(
            lambda r: r["Name"].startswith("BiomeDrop_") or r["Name"] in ("Keystone_Component_1", "Catalyst_Metal_Weapon", "Gunpowder", "VoxGem", "Tiger_Pelt"))]},
        "NPC_Travelling_Vendor": {"pick": 6, "pool": designs},
        "GlobalShop": {
            "items": [entry("Tool_Explorer_Generic_Pickaxe_1"), entry("Tool_Explorer_Generic_Torch", quantity=10), entry("Camp_Fire"), entry("Apple", quantity=5)]
            + [entry("Emote_Teacher", KEYSTONES, value=e["TotalValue"], teach=e["Name"], alternate=[price(e["TotalValue"], COINS)]) for e in emotes],
            "pick": 6, "promoted": 1, "salePercent": 25, "pool": [entry(r["Name"], KEYSTONES) for r in costumes],
        },
        "Player": {"items": [{"item": KEYSTONES, "costs": [{"item": "Keystone_Fragment", "quantity": 5, "anyMaterial": True}], "limit": 5, "premiumLimit": 10}]},
    }

    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("{\n" + ",\n".join(f"  {json.dumps(name)}: " + "{\n" + ",\n".join(
            f"    {json.dumps(key)}: " + ("[\n" + ",\n".join(f"      {json.dumps(item)}" for item in value) + "\n    ]" if isinstance(value, list) else json.dumps(value))
            for key, value in shop.items()) + "\n  }" for name, shop in shops.items()) + "\n}\n")

    for name, shop in shops.items():
        print(name, len(shop.get("items", [])), "fixed,", shop.get("pick", 0), "of", len(shop.get("pool", [])))


if __name__ == "__main__":
    main()
