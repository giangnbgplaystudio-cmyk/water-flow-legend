using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BaseProject.Core.Feature;

public class HomeController : Singleton<HomeController>
{
    public HomeScene homeScene;
    public PageController pageController;
    public DailyLoginController dailyLoginController;
    public SuggetPopupHomeController suggetPopupHomeController;
    [HideInInspector] public bool isInited;
    public ChallengeHomeController challengeHomeController;
    public MiniGameController miniGameController;
    public EventSaleViewBase eventBaseView;
    public HomeThemeController themeController;
    protected override void OnAwake()
    {
        GameController.Instance.currentScene = SceneType.MainHome;
        CheckHealth();
    }

    private void Start()
    {
        suggetPopupHomeController.Init();
        challengeHomeController.Init();
        eventBaseView.AwakeHomeSetup();
        themeController.Init();
        homeScene.Init();
        pageController.Init();

        if (GameController.IsFeatureOn(FeatureId.SalePack))
            GameController.Instance.packController.CheckShowPopupSaleHome();
        if (GameController.IsFeatureOn(FeatureId.VideoPack))
            GameController.Instance.videoPackController.CheckShowPopupSaleHome();
        dailyLoginController.Init();
        isInited = true;
        if (IsShowRate())
        {
            suggetPopupHomeController.RegisterSuggetPopupShow();
            suggetPopupHomeController.AddActionShow(new SuggetPopupHomeController.SuggetPopupData()
            {
                actionShow = () =>
                {
                    DialogueRate.Setup(true).Show();
                },
                priovity = SuggetPopupHomeController.PriovitySugget.Important
            }
             );
        }

        if (IsShowChristmasEvent() && TimeManager.CaculateTime(UserEventProfile.LastTimeOpenMinigame, UnbiasedTime.Instance.Now()) >= GameController.Instance.segmentController.GetCurrentSegment().minigameConnectSegmentData.config.time_delay_show)
        {
                suggetPopupHomeController.RegisterSuggetPopupShow();
                suggetPopupHomeController.AddActionShow(new SuggetPopupHomeController.SuggetPopupData()
                    {
                        actionShow = () =>
                        {
                            if (miniGameController != null) miniGameController.OpenMiniGameBox();
                        },
                        priovity = SuggetPopupHomeController.PriovitySugget.Normal
                    }
                );
            
        }
        /// GameController.Instance.packController.CheckShowPopupSaleHome();

        //AdsManager.DestroyBanner();
       // AdsManager.ShowBanner();

        suggetPopupHomeController.CheckStartShowSugget();

       // GameController.Instance.musicManager.PlayBGMusicHome();

        GamePlayController.isHasBeenWinLevel = false;

        if (!GameController.isFirstLoadLevel)
        {
            //AdsManager.DestroyBanner();
            AdsManager.ShowBanner();
            GameController.isFirstLoadLevel = true;

            //isBannerShow = true;
        }
        if (miniGameController != null) miniGameController.Init();
        // GameController.Instance.segmentController.ConfigToJson();
    }

    public void CheckHealth()
    {
        if (UseProfile.IsRefillHealth || UseProfile.Health < GiftDatabase.DefaultItem[GiftType.Health])
        {
            var timeRefill = UseProfile.TimeLastOverHealth.AddSeconds(GameController.Instance.segmentController.GetCurrentSegment().coreGameData.config.healthConfig.timeRefillHealth);
            //var coolDownTime = TimeManager.CaculateTime(timeRefill, UnbiasedTime.Instance.Now());
            if (UnbiasedTime.Instance.Now() > timeRefill)
            {
                UseProfile.Health = GiftDatabase.DefaultItem[GiftType.Health];//Reload
                UseProfile.IsRefillHealth = false;
                return;
            }
        }

    }


    public void OnLeftHome()
    {
        if (GameController.IsFeatureOn(FeatureId.Challenge))
            GameController.Instance.challengeController.OnLeftHome();
        if (GameController.IsFeatureOn(FeatureId.EventSale))
            GameController.Instance.eventSaleController.OnLeftHome();
    }

    public void OnDestroy()
    {
        OnLeftHome();
    }

    public bool IsShowRate()
    {
        if (!UseProfile.CanShowRate)
            return false;


        int X = UseProfile.CurrentLevel - 1;
        var rateConfig = GameController.Instance.segmentController.GetCurrentSegment().coreGameData.config.rateConfig;

        if (!rateConfig.isActive)
            return false;
        if (X < rateConfig.levelStartShow)
            return false;
        if (X == rateConfig.levelStartShow || (X <= rateConfig.levelMaxShow && X % 10 == 1))
        {
            if (UseProfile.LevelShowedRate != X)
            {
                UseProfile.LevelShowedRate = X;
                return true;
            }
        }
        return false;
    }
    public bool IsShowChristmasEvent()
    {
        var config = GameController.Instance.segmentController.GetCurrentSegment().minigameConnectSegmentData
            .config;
      
        if (TimeManager.CaculateTime2(UnbiasedTime.Instance.Now(), config.start_date)> 0 ||
            TimeManager.CaculateTime2(UnbiasedTime.Instance.Now(), config.end_date) < 0)
            return false;
        if (!config.IsActive || !(UseProfile.CurrentLevel >= config.min_level))
            return false;
        return true;
    }
}
