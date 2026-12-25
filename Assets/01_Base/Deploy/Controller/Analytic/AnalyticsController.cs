using UnityEngine;

/// <summary>
/// Kept for the Base code that calls it. Firebase, AppsFlyer and Falcon were removed: analytics go through Voodoo's
/// TinySauce (level start / end are sent by LevelController).
/// </summary>
public class AnalyticsController : MonoBehaviour
{
}

public enum ActionClick
{
    None = 0,
    Play = 1,
    Rate = 2,
    Share = 3,
    Policy = 4,
    Feedback = 5,
    Term = 6,
    NoAds = 10,
    Settings = 11,
    ReplayLevel = 12,
    SkipLevel = 13,
    Return = 14,
    BuyStand = 15
}

public enum ActionWatchVideo
{
    None = 0,
    Skip_level = 1,
    Return = 2,
    BuyStand = 3,
    BuyExtral = 4,
    ClaimSkin = 5,
    BuyTurnMiniGame = 6,
    ResetShop = 7,
    SkipQuest = 8,
    SkipAllQuest = 9,
    ClaimGem = 10
}

public enum ActionShowInter
{
    None = 0,
    Skip_level = 1,
    Return = 2,
    BuyStand = 3,

    EndGame = 4,
    Click_Setting = 5,
    Click_Replay = 6
}
