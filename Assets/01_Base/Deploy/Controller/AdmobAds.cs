using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Ads provider without an ad SDK: AdMob and AppLovin MAX were removed, the game only ships Voodoo's TinySauce (which has no ads).
/// Everything goes through AdsManager; put the SDK calls back here if ads return.
/// </summary>
public class AdmobAds : MonoBehaviour
{
    public void Init() { }

    public bool IsLoadedVideoReward() => false;

    public void ShowVideoReward(UnityAction actionReward, UnityAction actionNotLoadedVideo, UnityAction actionClose,
        ActionWatchVideo actionType, string level, string adWhere = "")
    {
        actionNotLoadedVideo?.Invoke();
        actionClose?.Invoke();
    }

    public bool ShowInterstitial(bool isShowImmediatly = false, string actionWatchLog = "other",
        UnityAction actionIniterClose = null, string level = null)
    {
        actionIniterClose?.Invoke();
        return false;
    }

    public void ShowBanner() { }
    public void DestroyBanner() { }
    public void ShowBannerCollap() { }
    public void HideBannerCollap() { }
    public void ShowMRec() { }
    public void HideMRec() { }
    public bool IsCanShowMrec() => false;
}
