import json
import os

from targets import GAME, GEODATA
OUT = os.path.join(GAME, "Data", "IslandPublishing.json")


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    rewards = geo["GlobalConstantsRewards"][0]
    promotions = rewards["HomeIslandPromotionsSettings"]
    track = next(c for c in geo["JobChallenges"] if c["Name"] == rewards["PublishedIslandRewardTrack"])
    settings = track["RewardTrackSettings"]
    data = {
        "FirstPublishMail": rewards["PublishedIslandMailReward"],
        "ViewpointEntity": rewards["PublishedIslandViewpointEntity"],
        "RewardPromisedSeconds": rewards["EngagementRewardPromisedTimeSeconds"],
        "PromotionCost": promotions["HardCurrencyCost"],
        "PromotionCount": promotions["NumberOfPromotions"],
        "PromoterItem": promotions["HomeIslandPromoterResource"],
        "RewardTrack": track["Name"],
        "ProgressForOneHardCurrency": settings["ProgressForOneHardCurrency"],
        "RepeatFinalStage": settings["RepeatFinalStage"],
        "Stages": [{"Required": s["NumberRequired"], "Mail": s["MailReward"]} for s in settings["Stages"]],
    }
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, indent=1)
        f.write("\n")
    print(f"{len(data['Stages'])} stages -> {OUT}")


if __name__ == "__main__":
    main()
