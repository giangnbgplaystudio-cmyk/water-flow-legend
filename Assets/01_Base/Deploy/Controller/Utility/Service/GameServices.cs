using TigerForge;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UniRx;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections.Specialized;
using Newtonsoft.Json;
//using Facebook.Unity;
using System.Text;
//using com.adjust.sdk;
#if UNITY_IOS
using UnityEngine.iOS;
#endif

public class GameServices : SingletonClass<GameServices>, IService
{
    #region Events and Delegates
    #endregion

    #region Variables



    private static Texture2D _defaultAvatar;
    public static Texture2D defaultAvatar
    {
        get
        {
            if (_defaultAvatar == null)
                _defaultAvatar = Resources.Load("avatar") as Texture2D;
            return _defaultAvatar;
        }
    }

    private static Texture2D defaultFlag
    {
        get
        {
            return Resources.Load("flag") as Texture2D;
        }
    }



    public static readonly ReactiveProperty<Texture2D> MyAvatar = new ReactiveProperty<Texture2D>();

    private static Texture2D _myflag;
    public static Texture2D MyFlag
    {
        get { return _myflag == null ? defaultFlag : _myflag; }
    }


    public static Subject<bool> InternetSubject = new Subject<bool>();

    public Subject<int> OnDataChange = new Subject<int>();


    #endregion

    #region Properties

    #endregion

    #region Unity Method

    public void Init()
    {
        var internetObservable = Observable.Interval(TimeSpan.FromSeconds(1), Scheduler.MainThreadIgnoreTimeScale)
             .Select(_ => IntenetAvaiable);

        internetObservable.DistinctUntilChanged().Subscribe(_ =>
        {
            InternetSubject.OnNext(_);
        });


        internetObservable.Where(haveInternet => haveInternet)
                    .Take(1)
                    .ObserveOnMainThread()
                    .Subscribe(_ => GameController.SetUserProperties());

        // InitFacebook();
        InitializeAdjust();
#if UNITY_IOS
        

        RequestIDFAiOS();
#endif


        //fbManager.GetAllFriendsSuccessAction += GenerateFriendList;
        //fbManager.LogoutObservable()
        //         .CatchIgnore()
        //         .Subscribe(_ =>
        //         {
        //             MyAvatar.Value = defaultAvatar;
        //         });
        //fbManager.FirstInit();
        //LoadMyAvatar(UseProfile.FacebookID);
    }

    private void RequestIDFAiOS()
    {
        //Adjust.requestTrackingAuthorizationWithCompletionHandler(status => {
        //});
    }

    public static bool _isLoadAvatarDone;

    #endregion



    public bool IntenetAvaiable
    {
        get { return Application.internetReachability != NetworkReachability.NotReachable; }
    }

    public void InitFacebook()
    {
        //// Include Facebook namespace
        //if (!FB.IsInitialized)
        //{
        //    // Initialize the Facebook SDK
        //    FB.Init(InitCallback, OnHideUnity);
        //}
        //else
        //{
        //    // Already initialized, signal an app activation App Event
        //    FB.ActivateApp();
        //}
        // Awake function from Unity's MonoBehavior

    }

    private void InitCallback()
    {
        //if (FB.IsInitialized)
        //{
        //    // Signal an app activation App Event
        //    FB.ActivateApp();
        //    // Continue with Facebook SDK
        //    // ...
        //}
        //else
        //{
        //    Debug.Log("Failed to Initialize the Facebook SDK");
        //}
    }

    private void OnHideUnity(bool isGameShown)
    {

    }



    public void LoadMyAvatar(string facebookId = "")
    {
        if (RemoteConfigController.GetBoolConfig("load_avatar_by_id", true))
        {
            if (!string.IsNullOrEmpty(facebookId))
            {
                var _url = Uri.EscapeUriString(string.Format("https://graph.facebook.com/{0}/picture?type=large", facebookId));
                UseProfile.AvatarLink = _url;
            }
        }

        string avatarURL = UseProfile.AvatarLink;
        if (!string.IsNullOrEmpty(avatarURL))
            Context.DownloadOrCache(avatarURL, true)
                .CatchIgnore()
                .Subscribe(_ =>
                {
                    MyAvatar.Value = _;
                    _isLoadAvatarDone = true;
                    EventManager.EmitEvent(EventName.LOAD_AVATAR_SUCCESS);
                });

    }

    public void LoadMyFlag()
    {
        if (_myflag != null) return;
        var url = Uri.EscapeUriString(string.Format(RemoteConfigController.GetStringConfig("flag_url", Config.FLAG_API), Context.CountryCode));
        Context.DownloadOrCache(url, isLoadAvatar: false)
            .CatchIgnore()
            .Subscribe(_ =>
            {
                if (_ != null)
                    _myflag = _;
            });
    }

    private void InitializeAdjust()
    {
        //        AdjustEnvironment environment = AdjustEnvironment.Production;


        //        AdjustConfig config = new AdjustConfig(Config.ADJUST_APP_TOKEN, environment, true);
        //#if ENV_PROD
        //        config.setLogLevel(AdjustLogLevel.Suppress);
        //#else
        //        config.setLogLevel(AdjustLogLevel.Info);
        //#endif
        //        Adjust.start(config);
    }

}
