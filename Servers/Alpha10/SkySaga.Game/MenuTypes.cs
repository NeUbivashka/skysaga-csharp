namespace SkySaga.Game;

public static class MenuTypes
{
    private static readonly string[] Names =
    [
        "None", "BuildOffTakePhoto", "HUD", "ModelEditorHUD", "TooltipText",
        "TooltipItem", "TooltipRecipe", "TooltipSigil", "TooltipAdventure", "TooltipPhoto",
        "Crafting", "PauseMenu", "Leaderboards", "Backpack", "Chest",
        "ConfirmDialog", "ConfirmDropDestroyDialog", "BackpackAction", "DiscardItem", "Cursor",
        "CategorySelection", "TeleporterController", "TeleporterControllerConfirm", "CTFHud", "TDMHud",
        "BuildOffHUD", "BuildOffCountIn", "PVPTeamAssignment", "CTFPlayers", "TDMPlayers",
        "BuildOffPlayers", "BuildOffVote", "BuildOffVisit", "BuildOffAwards", "BuildOffResults",
        "BuildOffFinished", "BuildOffWaitingForPhotos", "BuildOffWaitingForVotes", "PVPResults", "PVPSpectator",
        "PVPCountIn", "DeathMessage", "NetworkError", "CampFire", "Chat Window",
        "CharacterCreate", "QuitGame", "Disconnected", "VersionNumber", "PhotoViewer",
        "Viewfinder", "ConfirmPhoto", "StackSplitting", "CharacterCustomisation", "PVPFlag",
        "Stamina", "MailBox", "ShareOnTwitter", "NPCShop", "NPCQuests",
        "PlayerCard", "SocialUI", "MessageOfTheDay", "OptionsHotkey", "Narrative",
        "NPCMysteryBox", "PortalFade", "RecipeTradeIn", "MiniMap", "LoadingScreen",
        "NotificationQueue", "DestinationSelectionHotkey", "BlueprintCreation", "BlueprintConstruction", "BlueprintConfirmationDialog",
        "BlueprintShop", "Guild", "GuildManagement", "GuildInviteDialog", "GameQueueInviteDialog",
        "GroupFollowDialog", "TimerHUD_Race", "TimerHUD_EndGame", "LogicNetworkPinSelect", "PopupMessageQueue",
        "QuestTracker", "QuestContinueChoice", "Cutscene", "GroupStatusHUD", "CurrencyConverter",
        "WalletAndXP", "GameQueueStatus", "Reticule", "DirectionalIndicator", "ImmobiliseWarning",
        "QuestLog", "GroupManagement", "HomeIslandEngagement", "LogicNetworkAlphaNumerics", "TeleportPending",
        "GlobalShop", "TooltipIsland", "TooltipBlueprint", "MultiplePurchaseDialog", "ConfirmGetHCDialog",
        "Vault", "FullScreenVideo", "OnScreenPrompt", "QuestDetails", "MailMessage",
        "Crafting_RecipePage", "IslandPublishingUI", "SoleSurvivorHud", "SoleSurvivorPlayers", "StartScreen",
        "FireworkLauncher", "NPCRepair", "CutsceneSequenceTransition", "MulticraftDialog", "InfoDialog",
        "UGCBrowserIslands", "UGCBrowserPhotos", "UGCBrowserBlueprints", "OverheadIcons", "MailIconHUD"
    ];

    public static uint WireMax => (uint)Names.Length;

    public static string Name(int menu) => menu >= 0 && menu < Names.Length ? Names[menu] : "Noof";
}
