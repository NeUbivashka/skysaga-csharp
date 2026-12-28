import json
import os

from targets import GAME, GEODATA

NAMES_OUT = os.path.join(GAME, "Data", "JobChallenges.txt")
DATA_OUT = os.path.join(GAME, "Data", "JobChallenges.json")
CONDITIONS_OUT = os.path.join(GAME, "Data", "Conditions.json")
ITEM_COLOURS = {"QC_Decorator_03a": "Blue", "QC_Decorator_04a": "Purple", "QC_Decorator_05a": "Black"}
SIGILS_OUT = os.path.join(GAME, "Data", "SigilAwards.txt")

CONDITION_TESTS = {"JobChallengeComplete", "JobChallengeActive", "ConditionOrList", "ConditionAndList", "SigilLevel", "GameModeIs", "IsServerOwner", "IsOnPublishedIsland"}


def valid_difficulties(settings):
    valid = [name for name in ("Easy", "Medium", "Hard") if (settings.get(name) or {}).get("IsValid")]
    return [] if len(valid) == 3 else valid


def places(settings):
    return [place for place, key in (("Hub", "IsAllowedOnSocialHub"), ("Island", "IsAllowedOnHomeIsland"), ("OwnIsland", "IsAllowedOnOwnHomeIsland"),
                                     ("OwnIsland", "OnlyAllowedOnOwnHomeIsland"), ("Match", "IsAllowedInPvP")) if settings.get(key)]


def equipment(requirements):
    return [{"Location": entry["EquipLocation"], "Item": entry["ItemSpecFilter"]["ItemSpec"]["ItemSpec"]["Resource"]}
            for entry in requirements.get("EquipmentRequirementFilter", [])]


def coloured_item(c, params, geo):
    colour = ITEM_COLOURS.get(c["Name"])
    if not colour:
        return params
    table = next(t for t in geo["LootTables"] if t["Name"] == params["LootTable"])
    loot = next(l for l in geo["LootLists"] if l["Name"] == table["Entries"][0]["LootTableOrList"]["LootList"])
    item = loot["Entries"][0]["ItemSpec"]
    materials = {slot: {"MaterialOrDefault": {"Material": value["MaterialOrDefault"]["Material"].split("_")[0] + "_" + colour, "Type": "Specific"}} if value else {}
                 for slot, value in item["Materials"].items()}
    spec = {"Materials": materials, "Resource": item["Resource"]}
    return {**params, "ItemSpec": {"ItemSpec": {"ItemSpec": spec}, "SpecificItem": True, "TestForItem": True}}


def challenge(c, geo):
    params = coloured_item(c, c.get(c["ActionName"] + "Params", {}), geo)
    condition = c.get("Condition") or {}
    unlocked = c.get("UnlockedBy") or {}
    time_of_day = c.get("TimeOfDay") or {}
    return {
        "Name": c["Name"],
        "Job": c.get("Job", ""),
        "Action": c["ActionName"],
        "Number": c.get("NumberRequired", 1),
        "Xp": (c.get("Awards") or {}).get("Experience", 0),
        "GrinderXp": (c.get("GrinderAwards") or {}).get("Experience", 0),
        "Dailies": bool(c.get("AvailableForDailies")),
        "Master": bool(c.get("IsMasterChallenge")),
        "AutoActivate": bool(c.get("AutoActivate")),
        "InQuestLog": bool(c.get("ShowInQuestLog")),
        "Reactivate": bool((c.get("Repeatability") or {}).get("CanBeReactivated")),
        "Condition": condition.get("Condition", ""),
        "ConditionInvert": bool(condition.get("Invert")),
        "Next": (c.get("Chain") or {}).get("NextChallengeInChain", ""),
        "HandInToNpc": c.get("HandInToNPC", ""),
        "Events": [e["Event"] for e in (c.get("ValidEvents") or {}).get("Values", [])],
        "EventsInvert": bool((c.get("ValidEvents") or {}).get("Invert")),
        "UnlockJob": unlocked.get("Job", ""),
        "UnlockRank": unlocked.get("JobRank", 0),
        "UnlockRankRange": unlocked.get("JobRankRange", 0),
        "UnlockChallenge": unlocked.get("JobChallengeRequired", ""),
        "LockChallenge": unlocked.get("JobChallengeRequiredToLock", ""),
        "UnlockCondition": (unlocked.get("UnlockCondition") or {}).get("Condition", ""),
        "UnlockConditionInvert": bool((unlocked.get("UnlockCondition") or {}).get("Invert")),
        "RecipeKnowledge": unlocked.get("RecipeKnowledgeRequired", ""),
        "AutoReactivates": bool(c.get("AutoReactivates")),
        "Equipment": equipment(c.get("EquipmentRequirements") or {}),
        "OnCompleted": [entry["ActionAlways"] for entry in (c.get("OnCompletedActions") or {}).get("AlwaysActions", [])],
        "OnActivated": [entry["ActionAlways"] for entry in (c.get("OnActivatedActions") or {}).get("AlwaysActions", [])],
        "Weight": c.get("RandomFrequencyWeighting", 0),
        "OnlyAtDay": bool(time_of_day.get("OnlyAtDay")),
        "OnlyAtNight": bool(time_of_day.get("OnlyAtNight")),
        "FriendsRequired": c.get("LocalFriendsRequired", 0),
        "CompleteWhenProgressReached": bool(c.get("CompleteWhenProgressReached")),
        "CanBeCancelled": bool(c.get("CanBeCancelled")),
        "LootTable": (c.get("Awards") or {}).get("LootTable", ""),
        "PutAwardsInInventory": bool(c.get("PutAwardsInInventory")),
        "MailReward": (c.get("Awards") or {}).get("MailReward", ""),
        "LearnRecipeVariant": (c.get("Awards") or {}).get("LearnRecipeVariant", ""),
        "Adventure": (c.get("BiomeSettings") or {}).get("Adventure", ""),
        "Biome": (c.get("BiomeSettings") or {}).get("Biome", ""),
        "AdventureType": (c.get("BiomeSettings") or {}).get("AdventureType", ""),
        "AdventureQuestType": c.get("AdventureQuestType", ""),
        "IsCommunityQuest": bool(c.get("IsCommunityQuest")),
        "IsHomeIslandQuest": bool(c.get("IsHomeIslandQuest")),
        "ValidDifficulties": valid_difficulties(c.get("ValidOnDifficulty") or {}),
        "ResetOnLeave": bool((c.get("ResetProgressWhen") or {}).get("PlayerLeavesBiome")),
        "ResetTo": (c.get("Chain") or {}).get("ChallengeToResetTo", ""),
        "OnlyOnOwnIsland": bool((c.get("BiomeSettings") or {}).get("OnlyAllowedOnOwnHomeIsland")),
        "Places": places(c.get("BiomeSettings") or {}),
        "ResetOnDeath": bool((c.get("ResetProgressWhen") or {}).get("PlayerDies")),
        "ResetOnDamage": bool((c.get("ResetProgressWhen") or {}).get("PlayerTakesDamage")),
        "ResetOnHeal": bool((c.get("ResetProgressWhen") or {}).get("PlayerHealsDamage")),
        "ResetOnKill": bool((c.get("ResetProgressWhen") or {}).get("PlayerKillsAnything")),
        "ResetOnReturnHome": bool((c.get("ResetProgressWhen") or {}).get("PlayerReturnsHome")),
        "ResetAfterSeconds": c.get("ResetProgressTimeLimitFromFirstProgressInSeconds") or 0,
        "Params": params,
    }


def condition(c, awards):
    test = c["Test"]
    result = {"Name": c["Name"], "Test": test if test in CONDITION_TESTS else "Unsupported", "Invert": bool(c.get("Invert"))}
    if test in ("JobChallengeComplete", "JobChallengeActive"):
        result["JobChallenge"] = c[test]["JobChallenge"]
    elif test in ("ConditionOrList", "ConditionAndList"):
        result["References"] = [{"Condition": r["ConditionReference"]["Condition"], "Invert": bool(r["ConditionReference"]["Invert"])}
                                for r in c[test]["ConditionList"]["ConditionReferences"]]
    elif test == "GameModeIs":
        result["GameMode"] = c[test]["GameMode"]
    elif test == "SigilLevel":
        result["SigilAwards"] = awards.get(c[test]["Sigil"], [])
        result["Level"] = c[test]["SigilLevel"]
    return result


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    challenges = sorted(geo["JobChallenges"], key=lambda c: c["Index"])
    with open(NAMES_OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(c["Name"] for c in challenges) + "\n")
    with open(DATA_OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump([challenge(c, geo) for c in challenges], f, separators=(",", ":"))
    sigil_awards = {}
    for c in challenges:
        if (c.get("Awards") or {}).get("EnableSigil"):
            sigil_awards.setdefault(c["Awards"]["EnableSigil"], []).append(c["Name"])
    with open(CONDITIONS_OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump([condition(c, sigil_awards) for c in geo["Conditions"]], f, separators=(",", ":"))
    sigils = {sigil["Name"]: sigil["Index"] + 1 for sigil in geo["PlayerSigils"]}
    awards = [(sigils[c["Awards"]["EnableSigil"]], c["Name"]) for c in challenges if (c.get("Awards") or {}).get("EnableSigil")]
    with open(SIGILS_OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(f"{index} {name}" for index, name in awards) + "\n")
    print(f"{len(challenges)} job challenges, {len(geo['Conditions'])} conditions")


if __name__ == "__main__":
    main()
