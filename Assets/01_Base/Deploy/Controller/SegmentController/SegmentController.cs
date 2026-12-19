 using System;
using System.Collections;
using System.Collections.Generic;
using Gplay.Notifications;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Serialization;
using static AdsNewSegmentData;
using static ChallengeSegmentData;
using static SaleSegmentData;
using Random = UnityEngine.Random;

public class SegmentController : MonoBehaviour
{
    public static int CurrentSegment
    {
        get
        {
            return PlayerPrefs.GetInt(StringHelper.CURRENT_SEGMENT, 0);
        }
        set
        {
            PlayerPrefs.SetInt(StringHelper.CURRENT_SEGMENT, value);
        }
    }

    public List<SegmentData> segments;

    //Call by GameController or firebase InitDone
    public void Init()
    {
        for (int i = 0; i < segments.Count; i++)
        {
            int index = i;
            segments[index].Init(segments[index], index);
        }
    }

    public SegmentData GetCurrentSegment()
    {
        //  int idSegment = Mathf.Clamp(CurrentSegment, 0, segments.Count - 1);
        return segments[0];
    }

    public void CheckSegment()
    {
        //Logic to change segment
    }

    public void ConfigToJson()
    {
        for (int i = 0; i < segments.Count; i++)
        {
            int index = i;
            segments[i].ToJsonConfig();
        }
    }

#if UNITY_EDITOR
    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.P))
        {
            ConfigToJson();
        }
    }
#endif
}

[System.Serializable]
public class SegmentData
{
    public string nameSegment;

    public CoreGameData coreGameData;
    public ReviveData reviveData;
    public AdsSegmentData adsData;
    public SaleSegmentData saleData;
    public SaleVideoData saleVideoData;
    public ChallengeSegmentData challengeData;
    public SkillUserSegmentData skillUserData;
    public NotificationSegmentData notificationData;
    public MinigameConnectSegmentData minigameConnectSegmentData;
    public AdsNewSegmentData adsNewData;
    public AdsNativeSegmentData adsNativeData;
    public CollapseSegmentData adsCollapseData;
    public ChallengeGameplayData challengeModeData;



    public void Init(SegmentData dataDefault, int idSegment)
    {
        SegmentController.CurrentSegment = RemoteConfigController.GetIntConfig("current_segment", 0);
        coreGameData.InitSegment(dataDefault, idSegment);
        reviveData.InitSegment(dataDefault, idSegment);
        adsData.InitSegment(dataDefault, idSegment);
        saleData.InitSegment(dataDefault, idSegment);
        saleVideoData.InitSegment(dataDefault, idSegment);
        challengeData.InitSegment(dataDefault, idSegment);
        skillUserData.InitSegment(dataDefault, idSegment);
        notificationData.InitSegment(dataDefault, idSegment);
        minigameConnectSegmentData.InitSegment(dataDefault, idSegment);
        adsNewData.InitSegment(dataDefault, idSegment);
        adsNativeData.InitSegment(dataDefault, idSegment);
        adsCollapseData.InitSegment(dataDefault, idSegment);
        challengeModeData.InitSegment(dataDefault, idSegment);
    }

    public void ToJsonConfig()
    {
        Debug.Log(CoreGameData.Core_Game_Config + " " + coreGameData.ToJsonConfig());
        Debug.Log(ReviveData.Revive_Config + " " + reviveData.ToJsonConfig());
        Debug.Log(AdsSegmentData.Ads_Config + " " + adsData.ToJsonConfig());
        Debug.Log(SaleSegmentData.PACK_SCHEDULE_CONFIG + " " + saleData.ToJsonConfig());
        Debug.Log(SaleVideoData.Sale_Video_Config + " " + saleVideoData.ToJsonConfig());
        Debug.Log(ChallengeSegmentData.Challenge_Config + " " + challengeData.ToJsonConfig());
        Debug.Log(SkillUserSegmentData.Skill_Config + " " + skillUserData.ToJsonConfig());
        Debug.Log(NotificationSegmentData.NOTIFICATIONS_CONFIG + " " + notificationData.ToJsonConfig());
        Debug.Log(MinigameConnectSegmentData.MiniGameConnectConfig + " " + minigameConnectSegmentData.ToJsonConfig());
        Debug.Log(AdsNewSegmentData.Ads_New_Config + " " + adsNewData.ToJsonConfig());
        Debug.Log(AdsNativeSegmentData.Ads_Native_Config + " " + adsNativeData.ToJsonConfig());
        Debug.Log(CollapseSegmentData.Ads_Collapse_Config + " " + adsCollapseData.ToJsonConfig());
        Debug.Log(ChallengeGameplayData.CHALLENGE_MODE_CONFIG + " " + challengeModeData.ToJsonConfig());
    }
}

public abstract class BaseDataSegment
{
    public abstract void InitSegment(SegmentData data, int idSegment);

    public abstract string ToJsonConfig();
}

[System.Serializable]
public class CoreGameData : BaseDataSegment
{
    public const string Core_Game_Config = "core_game_config_segment";

    [System.Serializable]
    public class LoadGameConfig
    {
        public bool isComeHomeWhenEndLevel;//Ra home khi ấn continue ở popup win/lose
        [FormerlySerializedAs("typeSenceFirstOnOpenGame")] public int typeSceneFirstOnOpenGame;//Scene load đầu tiên khi mở game //0 Home Scene, 1 Game Play
    }

    [System.Serializable]
    public class CoreGameConfig
    {
        public LoadGameConfig loadGameConfig;
        public LevelConfig levelConfig;
        public HealthConfig healthConfig;
        public BootsConfig bootsConfig;
        public DailyLoginData dailyLoginConfig;
        public StartChestData starChestConfig;
        public LevelChestData levelChestConfig;
        public RateConfig rateConfig;
    }

    [System.Serializable]
    public class LevelConfig
    {
        public int bonusIQ1Star;
        public int bonusIQ2Star;
        public int bonusIQ3Star;

        public int coinEndLevel;
    }

    [System.Serializable]
    public class HealthConfig
    {
        [FormerlySerializedAs("timeReFillHealth")] public int timeRefillHealth;//Thời gian hồi lại Health
        [FormerlySerializedAs("priceCoinReFillHeath")] public int priceCoinRefillHealth;//Giá coin để refill Health
        public bool isAddHealthVideo;//On/Off Add Health bằng video
        [FormerlySerializedAs("addHeathVideo")] public int addHealthVideo;//Số Health trả về khi xem 1 video
    }

    [System.Serializable]
    public class BootsConfig
    {
        [Tooltip("Cấu hình item gameplay. Tạo item mới: Tools > Base Project > Item > Item Manager.")]
        public List<BootsData> items = new List<BootsData>();




        /// <summary>Cấu hình item theo loại (danh sách 'items'). Null nếu chưa cấu hình.</summary>
        public BootsData GetBoot(GiftType type)
        {
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] != null && items[i].typeItem == type)
                        return items[i];
                }
            }

            return null;
        }
    }

    [System.Serializable]
    public class BootsData
    {
        [Tooltip("Loại item (dùng cho danh sách BootsConfig.items).")]
        public GiftType typeItem;
        [Tooltip("Tắt = ẩn nút, không dùng được (bật / tắt từ remote config).")]
        public bool isEnable = true;
        public int unlockLevel;
        public int price;
        public int packAmount;
        [Tooltip("Thông số tác dụng tuỳ item (ví dụ: số giây cộng thêm, số ô phá...). Đọc bằng ItemBase.GetWorkValue(index).")]
        public float[] workValue;

        [Header("Kích hoạt")]
        [Tooltip("> 0: item duy trì tác dụng trong x giây rồi tự EndItem(). 0 = dùng 1 lần (tức thì).")]
        public float durationActive;
        [Tooltip("Số giây chờ giữa 2 lần dùng. 0 = không chờ.")]
        public float cooldown;
        [Tooltip("Số lần dùng tối đa trong 1 level. 0 = không giới hạn.")]
        public int maxUsePerLevel;
        [Tooltip("Trừ 1 item mỗi lần kích hoạt thành công.")]
        public bool isConsumeOnActive = true;
        [Tooltip("Số lượng tặng lần đầu cài game.")]
        public int amountDefault;

        [Header("Mua bằng video")]

        public bool isOnVideoBuy;
        public int numItemAddBuyVideo;//Số item mua đc khi xem video
        public int cappingWatchVideoBuy;//Số lần tối đa xuất hiện liên tiếp Sugget xem Video
        public int spacingWatchVideoBuy;//Khoảng thời gian xuất hiện lại Sugget xem Video (Khi hết capping)
    }

    [System.Serializable]
    public class DailyLoginData
    {
        public int unlockLevel;
        public bool is_video_x_reward;
        public int num_x_reward;
    }

    [System.Serializable]
    public class StartChestData
    {
        [System.Serializable]
        public class ChestReward
        {
            public List<RewardRandom> rewardData;

            public RewardRandom GetReward()
            {
                float maxWeight = 0f;
                for (int i = 0; i < rewardData.Count; i++)
                {
                    maxWeight += rewardData[i].weight;
                }

                float randomNum = Random.Range(0f, maxWeight);
                float currentWeight = 0f;
                for (int i = 0; i < rewardData.Count; i++)
                {
                    int index = i;
                    currentWeight += rewardData[index].weight;
                    if (currentWeight > randomNum)
                        return rewardData[index];
                }

                return rewardData[0];
            }
        }

        public int unlockLevel;
        public int startRequirement;
        public List<ChestReward> rewards;

        public bool is_video_x_reward;
        public int num_x_reward;
    }

    [System.Serializable]
    public class LevelChestData
    {
        public int unlockLevel;
        public int levelSpacing;
        public List<StartChestData.ChestReward> rewards;

        public bool is_video_x_reward;
        public int num_x_reward;
    }

    [System.Serializable]
    public class RateConfig
    {
        public bool isActive;
        public int levelStartShow;
        public int levelMaxShow;
    }

    public CoreGameConfig config;

    public override void InitSegment(SegmentData data, int idSegment)
    {
        CoreGameConfig temp = default;




        if (!RemoteConfigController.GetJsonConfig(Core_Game_Config, out temp, true))
        {
            config = data.coreGameData.config;

        }
        else
        {
            config = temp;


        }
    }

    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }
}

[System.Serializable]
public class ReviveData : BaseDataSegment
{
    public const string Revive_Config = "revive_config_segment";

    [System.Serializable]
    public class ReviveDataConfig
    {
        public bool isOnVideoRevive;
        public int timeAddedReviveVideo;//Thời gian add khi revive video (Cho TH thua vì hết thời gian)
        public int cappingWatchVideoRevive;//Số lần tối đa xuất hiện liên tiếp Sugget xem Video Revive
        public int spacingWatchVideoRevive;//Khoảng thời gian xuất hiện lại Sugget xem Video Revive (Khi hết capping)
        public List<ReviveDataModel> reviveData;
    }

    [System.Serializable]
    public class ReviveDataModel
    {
        public int numCoinReviveAddTime;
        public int numCoinReviveOutSpace;
        public int lightningRewardAmount;
        public int timeAddedRevive;//Thời gian add khi revive dùng coin (Cho TH thua vì hết thời gian)
    }

    public ReviveDataConfig config;

    public override void InitSegment(SegmentData data, int idSegment)
    {
        ReviveDataConfig temp = default;
        if (!RemoteConfigController.GetJsonConfig(Revive_Config, out temp))
        {
            config = data.reviveData.config;
        }
        else
        {
            config = temp;
        }
    }

    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }
}

[System.Serializable]
public class AdsSegmentData : BaseDataSegment
{
    public const string Ads_Config = "ads_config";

    [System.Serializable]
    public class AdsDataConfig
    {
        public BannerAds banner;
        public InterstitialsAds interstitials;
        public RewardedAds reward;
    }

    [System.Serializable]
    public class AdsBase
    {
        public int minimumLevel;
    }

    [System.Serializable]
    public class BannerAds : AdsBase
    {

    }    

    [System.Serializable]
    public class InterstitialsAds : AdsBase
    {
        public int minimumInterval;//Khoảng thời gian giữa 2 lần hiện inter

        public bool showAfterDefeat;//On/Off Hiện inter khi thua
        public bool showAfterQuit;//On/Off Hiện inter khi ấn quit 

        public bool showOnAppResume;//On/Off Hiện inter khi ấn resume 
        public int appResumedThreshold;//Tỉ lệ số lượng requirement đã tìm đc khi ấn resume thoả mãn để hiện inter

        public bool showBeforeLevel;//On/Off Hiện inter khi ấn next level or replay level
    }


    [System.Serializable]
    public class RewardedAds : AdsBase
    {
        public bool isRewardedGetMoreLivesEnabled;//On/Off Xem video để lấy Health

        public bool isRewardedStoreEnabled;//On/Off Xem video để lấy Coin trong Shop
        public bool limitRVStoreEnabled;//On/Off Limit lần xem video để lấy Coin trong Shop
        public int maximumRVStorePerDay;//Số lần tối đa xem video để lấy Coin trong shop trong ngày
        public int amountRV;//Số coin trả về sau khi xem video
    }


    public AdsDataConfig config;

    public override void InitSegment(SegmentData data, int idSegment)
    {
        AdsDataConfig temp = default;
        if (!RemoteConfigController.GetJsonConfig(Ads_Config, out temp))
        {
            config = data.adsData.config;
        }
        else
        {
            config = temp;
        }
    }

    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }
}

[System.Serializable]
public class AdsNewSegmentData : BaseDataSegment
{
    public const string Ads_New_Config = "ads_new_config";

    [System.Serializable]
    public class AdsNewDataConfig
    {
        public BannerMrec mrec;
        [FormerlySerializedAs("duppInter")] public DuplicateInter duplicateInter;
    }

    [System.Serializable]
    public class AdsNewBase
    {
        public int minimumLevel;
    }

    [System.Serializable]
    public class BannerMrec : AdsNewBase
    {
        public bool isActive = false;
        [ShowIf("isActive", true)] public bool activeLoading = true;
        [ShowIf("isActive", true)] public bool activeWin = false;
        [ShowIf("isActive", true)] public bool fakeBannerMrec = false;

        public enum MrecType
        {
            Loading = 0,
            Win = 1,
            Fake = 2,
            None
        }
        public bool CheckActive(MrecType type)
        {
            if (isActive)
            {
                if (UseProfile.CurrentLevel<= minimumLevel)
                {
                    return false;
                }
                switch (type)
                {
                    case MrecType.Loading: return activeLoading;
                    case MrecType.Win: return activeWin;
                    case MrecType.Fake: return fakeBannerMrec;
                    default: return isActive;
                }
            }else return false;
              
        }
    }
    [System.Serializable]
    public class DuplicateInter : AdsNewBase
    {
        public bool isActive = true;
        public float delayShow = 15;
    }

    public AdsNewDataConfig config;

    public override void InitSegment(SegmentData data, int idSegment)
    {
        AdsNewDataConfig temp = default;
        if (!RemoteConfigController.GetJsonConfig(Ads_New_Config, out temp))
        {
            config = data.adsNewData.config;
        }
        else
        {
            config = temp;
        }
    }

    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }
}

[System.Serializable]
public class AdsNativeSegmentData : BaseDataSegment
{
    public const string Ads_Native_Config = "ads_native_config";

    [System.Serializable]
    public class AdsNativeDataConfig
    {
        public AdsNativeBase bannerN = new AdsNativeBase();
        public AdsNativeBase interN = new AdsNativeBase();
        public AdsNativeBase rewardN = new AdsNativeBase();
    }

    [System.Serializable]
    public class AdsNativeBase
    {
        public int minimumLevel = 0;
        public bool isActive = true;
        public float delayShow = 15;

        public bool IsActive()
        {
            Debug.Log($"{UseProfile.CurrentLevel} - {minimumLevel} - {UseProfile.CurrentLevel > minimumLevel && isActive}");
            if (UseProfile.CurrentLevel > minimumLevel && isActive)
                return true;

            return false;
        }
    }

     public AdsNativeDataConfig config;

    public override void InitSegment(SegmentData data, int idSegment)
    {
        AdsNativeDataConfig temp = default;
        if (!RemoteConfigController.GetJsonConfig(Ads_Native_Config, out temp))
        {
            config = data.adsNativeData.config;
        }
        else
        {
            config = temp;
        }
    }

    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }
}


[System.Serializable]
public class SaleSegmentData : BaseDataSegment
{
    public const string Sale_Config = "sale_config";

    [System.Serializable]
    public class SaleDataConfig : FuncOnlineConfig
    {
        public bool AllWeek = true;
        [Header("Weekdays")]
        [HideIf("AllWeek", true)] public bool Monday;
        [HideIf("AllWeek", true)] public bool Tuesday;
        [HideIf("AllWeek", true)] public bool Wednesday;
        [HideIf("AllWeek", true)] public bool Thursday;
        [HideIf("AllWeek", true)] public bool Friday;
        [HideIf("AllWeek", true)] public bool Saturday;
        [HideIf("AllWeek", true)] public bool Sunday;

        public float salePercent;

        [FormerlySerializedAs("parmaExtral")] public float[] paramExtra;

        public bool IsPackReady()
        {
            if (AllWeek) return true;
            DayOfWeek dayActive = TimeManager.ParseTimeStartDay(UnbiasedTime.Instance.Now()).DayOfWeek;
            switch (dayActive)
            {
                case DayOfWeek.Monday:
                    if (Monday)
                    {
                        return true;
                    }
                    break;
                case DayOfWeek.Tuesday:
                    if (Tuesday)
                    {
                        return true;
                    }
                    break;
                case DayOfWeek.Wednesday:
                    if (Wednesday)
                    {
                        return true;
                    }
                    break;
                case DayOfWeek.Thursday:
                    if (Thursday)
                    {
                        return true;
                    }
                    break;
                case DayOfWeek.Friday:
                    if (Friday)
                    {
                        return true;
                    }
                    break;
                case DayOfWeek.Saturday:
                    if (Saturday)
                    {
                        return true;
                    }
                    break;
                case DayOfWeek.Sunday:
                    if (Sunday)
                    {
                        return true;
                    }
                    break;
                default: break;
            }
            return false;
        }
    }
    /// <summary>Kiểu thời gian hiển thị của 1 lần xuất hiện gói.</summary>
    public enum PackDurationType
    {
        Forever = 0,            // Không mất (tới khi mua hết / không còn đủ điều kiện)
        Duration = 1,           // Hiện durationSeconds giây rồi mất (ví dụ 5 - 10 phút)
        UntilEndOfDay = 2,      // Hết ngày (00:00 hôm sau)
        UntilEndOfWeek = 3,     // Hết tuần (00:00 thứ Hai)
        UntilEndOfActiveDays = 4 // Hết chuỗi ngày được phép liên tiếp (ví dụ T7 + CN -> 00:00 thứ Hai)
    }

    /// <summary>
    /// Lịch xuất hiện của 1 gói IAP (segment / remote config). Thông số gói (quà, giá, điều kiện mua...) ở SalePackDatabase.
    /// </summary>
    [System.Serializable]
    public class PackScheduleConfig
    {
        public TypePackIAP typePack;
        [Tooltip("Tắt = gói không xuất hiện.")]
        public bool isActive = true;
        [Tooltip("Level bắt đầu xuất hiện.")]
        public int levelUnlock;

        [Header("Thời gian xuất hiện")]
        public PackDurationType durationType = PackDurationType.Forever;
        [Tooltip("Số giây hiện mỗi lần (chỉ dùng với Duration).")]
        public long durationSeconds = 600;
        [Tooltip("Số giây chờ sau khi hết 1 lần xuất hiện mới được xuất hiện lại. 0 = xuất hiện lại ngay khi đủ điều kiện.")]
        public long intervalReappearSeconds;
        [Tooltip("Khoảng cách tối thiểu giữa 2 lần tự bật popup gợi ý ở Home (giây).")]
        public long intervalSuggestSeconds = 1800;

        [Header("Ngày / khoảng thời gian")]
        public bool isAllWeek = true;
        [HideIf("isAllWeek", true)] public bool monday;
        [HideIf("isAllWeek", true)] public bool tuesday;
        [HideIf("isAllWeek", true)] public bool wednesday;
        [HideIf("isAllWeek", true)] public bool thursday;
        [HideIf("isAllWeek", true)] public bool friday;
        [HideIf("isAllWeek", true)] public bool saturday;
        [HideIf("isAllWeek", true)] public bool sunday;
        [Tooltip("Để trống = không giới hạn. Định dạng yyyy-MM-dd HH:mm")]
        public string timeStart = "";
        [Tooltip("Để trống = không giới hạn. Định dạng yyyy-MM-dd HH:mm")]
        public string timeEnd = "";

        public bool IsDayAllowed(DateTime time)
        {
            if (isAllWeek)
                return true;
            switch (time.DayOfWeek)
            {
                case DayOfWeek.Monday: return monday;
                case DayOfWeek.Tuesday: return tuesday;
                case DayOfWeek.Wednesday: return wednesday;
                case DayOfWeek.Thursday: return thursday;
                case DayOfWeek.Friday: return friday;
                case DayOfWeek.Saturday: return saturday;
                case DayOfWeek.Sunday: return sunday;
            }
            return false;
        }

        public bool TryGetTimeStart(out DateTime time) => _TryParseTime(timeStart, out time);
        public bool TryGetTimeEnd(out DateTime time) => _TryParseTime(timeEnd, out time);

        public bool IsInTimeWindow(DateTime now)
        {
            if (TryGetTimeStart(out var _start) && now < _start)
                return false;
            if (TryGetTimeEnd(out var _end) && now >= _end)
                return false;
            return true;
        }

        private static bool _TryParseTime(string text, out DateTime time)
        {
            time = default;
            return !string.IsNullOrWhiteSpace(text)
                && DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out time);
        }
    }

    /// <summary>Bọc danh sách lịch gói để đọc từ remote config (key PACK_SCHEDULE_CONFIG).</summary>
    [System.Serializable]
    public class PackScheduleConfigList
    {
        public List<PackScheduleConfig> packs = new List<PackScheduleConfig>();
    }

    [System.Serializable]
    public class EndlessSale : FuncOnlineConfig
    {
        public EventSaleType gameTheme;
        [HideInInspector]
        public DateTime start;
        [HideInInspector]
        public DateTime end;
        public string startDate = "2025/1/1 00:00:00";
        public string endDate = "2025/12/31 00:00:00";
        public List<EndlessReward> rewardData;
        public List<PercentSpawnItem> percentSpawnItems;
        [Tooltip("Item thu thập rơi trong level (CollectItemBase).")]
        public CollectItemConfig collectItem = new CollectItemConfig();

        public int GetNumItemSpawn()
        {
            float maxWeight = 0f;
            for (int i = 0; i < percentSpawnItems.Count; i++)
            {
                maxWeight += percentSpawnItems[i].weight;
            }

            float randomNum = Random.Range(0f, maxWeight);
            float currentWeight = 0f;
            for (int i = 0; i < percentSpawnItems.Count; i++)
            {
                int index = i;
                currentWeight += percentSpawnItems[index].weight;
                if (currentWeight > randomNum)
                    return percentSpawnItems[index].numItemSpawn;
            }

            return percentSpawnItems[0].numItemSpawn;
        }

        public EndlessReward GetReward()
        {
            float maxWeight = 0f;
            for (int i = 0; i < rewardData.Count; i++)
            {
                foreach (var item in rewardData[i].rewardData)
                {
                    maxWeight += item.weight;
                }

            }

            float randomNum = Random.Range(0f, maxWeight);
            float currentWeight = 0f;
            for (int i = 0; i < rewardData.Count; i++)
            {
                int index = i;
                foreach (var item in rewardData[index].rewardData)
                {
                    currentWeight += item.weight;
                }
                if (currentWeight > randomNum)
                    return rewardData[index];
            }

            return rewardData[0];
        }
    }

    [System.Serializable]
    public class EndlessSaleConfig
    {
        public EndlessSale halloweenSale;
        public EndlessSale XmasSale;
        public EndlessSale NewYearSale;
    }


    public const string PACK_SCHEDULE_CONFIG = "pack_schedule_config";

    [Tooltip("Lịch xuất hiện các gói IAP: active, level, thời gian hiện, interval. Thông số gói ở SalePackDatabase.")]
    public List<PackScheduleConfig> packSchedules = new List<PackScheduleConfig>();
    public EndlessSaleConfig endlessSaleConfig;

    public override void InitSegment(SegmentData data, int idSegment)
    {
        // Lịch gói: remote (nếu có và không rỗng) -> mặc định trong prefab
        packSchedules = data.saleData.packSchedules;
        if (RemoteConfigController.GetJsonConfig(PACK_SCHEDULE_CONFIG, out PackScheduleConfigList _remote)
            && _remote != null && _remote.packs != null && _remote.packs.Count > 0)
            packSchedules = _remote.packs;
        endlessSaleConfig = data.saleData.endlessSaleConfig;
    }

    /// <summary>Lịch xuất hiện của gói. Null nếu segment chưa cấu hình gói này.</summary>
    public PackScheduleConfig GetPackSchedule(TypePackIAP typePack)
    {
        if (packSchedules == null)
            return null;
        for (int i = 0; i < packSchedules.Count; i++)
            if (packSchedules[i] != null && packSchedules[i].typePack == typePack)
                return packSchedules[i];
        return null;
    }

    public EndlessSale GetEndlessConfig(EventSaleType typePackIAP)
    {
        switch (typePackIAP)
        {
            case EventSaleType.Halloween:
                return endlessSaleConfig.halloweenSale;
            case EventSaleType.Noel:
                return endlessSaleConfig.XmasSale;
            case EventSaleType.NewYearEve:
                return endlessSaleConfig.NewYearSale;
        }

        return endlessSaleConfig.NewYearSale;
    }

    public EndlessSale GetEndLessActive()
    {
        if (endlessSaleConfig.halloweenSale.IsActive)
        {
            DateTime.TryParse(this.endlessSaleConfig.halloweenSale.startDate, out this.endlessSaleConfig.halloweenSale.start);
            DateTime.TryParse(this.endlessSaleConfig.halloweenSale.endDate, out this.endlessSaleConfig.halloweenSale.end);
            return endlessSaleConfig.halloweenSale;
        }
        else if (endlessSaleConfig.XmasSale.IsActive)
        {
            DateTime.TryParse(this.endlessSaleConfig.XmasSale.startDate, out this.endlessSaleConfig.XmasSale.start);
            DateTime.TryParse(this.endlessSaleConfig.XmasSale.endDate, out this.endlessSaleConfig.XmasSale.end);
            return endlessSaleConfig.XmasSale;
        }
        else if (endlessSaleConfig.NewYearSale.IsActive)
        {
            DateTime.TryParse(this.endlessSaleConfig.NewYearSale.startDate, out this.endlessSaleConfig.NewYearSale.start);
            DateTime.TryParse(this.endlessSaleConfig.NewYearSale.endDate, out this.endlessSaleConfig.NewYearSale.end);
            return endlessSaleConfig.NewYearSale;
        }
        else
            return null;
    }

    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(new PackScheduleConfigList { packs = packSchedules });
    }
}

[System.Serializable]
public class SaleVideoData : BaseDataSegment
{
    public const string Sale_Video_Config = "sale_video_config";


    [System.Serializable]
    public class VideoDataConfig : SaleDataConfig
    {
        [System.Serializable]
        public class RewardsVideoData
        {
            public List<RewardRandom> rewardData;

            public RewardRandom GetReward()
            {
                float maxWeight = 0f;
                for (int i = 0; i < rewardData.Count; i++)
                {
                    maxWeight += rewardData[i].weight;
                }

                float randomNum = Random.Range(0f, maxWeight);
                float currentWeight = 0f;
                for (int i = 0; i < rewardData.Count; i++)
                {
                    int index = i;
                    currentWeight += rewardData[index].weight;
                    if (currentWeight > randomNum)
                        return rewardData[index];
                }

                return rewardData[0];
            }
        }

        public List<RewardsVideoData> rewards;
    }

    [System.Serializable]
    public class SaleVideoConfig
    {
        //Sale client
        public VideoDataConfig videoGirl;
        public VideoDataConfig xCoinWinLevel;
    }

    public SaleVideoConfig config;

    public override void InitSegment(SegmentData data, int idSegment)
    {
        SaleVideoConfig temp = default;
        if (!RemoteConfigController.GetJsonConfig(Sale_Video_Config, out temp))
        {
            config = data.saleVideoData.config;
        }
        else
        {
            config = temp;
        }
    }

    public VideoDataConfig GetSaleConfig(TypePackVideo typePacVideo)
    {
        switch (typePacVideo)
        {
            case TypePackVideo.VideoGirl:
                return config.videoGirl;
            case TypePackVideo.VideoXCoinWinGame:
                return config.xCoinWinLevel;
        }

        return config.videoGirl;
    }

    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }
}

[System.Serializable]
public class ChallengeSegmentData : BaseDataSegment
{
    public const string Challenge_Config = "challenge_config";

    [System.Serializable]
    public class ChallengeReward
    {
        public int numItemRequire;//Item require cộng dồn//VD: Mốc 1 = 30, mốc 2 = mốc 1 + 10, mốc 3 = mốc 1 + mốc 2 + 10
        public List<RewardRandom> rewardData;

        public RewardRandom GetReward()
        {
            float maxWeight = 0f;
            for (int i = 0; i < rewardData.Count; i++)
            {
                maxWeight += rewardData[i].weight;
            }

            float randomNum = Random.Range(0f, maxWeight);
            float currentWeight = 0f;
            for (int i = 0; i < rewardData.Count; i++)
            {
                int index = i;
                currentWeight += rewardData[index].weight;
                if (currentWeight > randomNum)
                    return rewardData[index];
            }

            return rewardData[0];
        }
    }

    [System.Serializable]
    public class PercentSpawnItem
    {
        public int numItemSpawn;
        public int weight;
    }

    [System.Serializable]
    public class ChallengeConfigData : FuncOnlineConfig
    {
        public List<ChallengeReward> rewards;
        public List<PercentSpawnItem> percentSpawnItems;
        [FormerlySerializedAs("parmaExtral")] public float[] paramExtra;
        public int timeLife;
        [Tooltip("Item thu thập rơi trong level (CollectItemBase).")]
        public CollectItemConfig collectItem = new CollectItemConfig();

        public int GetNumItemSpawn()
        {
            float maxWeight = 0f;
            for (int i = 0; i < percentSpawnItems.Count; i++)
            {
                maxWeight += percentSpawnItems[i].weight;
            }

            float randomNum = Random.Range(0f, maxWeight);
            float currentWeight = 0f;
            for (int i = 0; i < percentSpawnItems.Count; i++)
            {
                int index = i;
                currentWeight += percentSpawnItems[index].weight;
                if (currentWeight > randomNum)
                    return percentSpawnItems[index].numItemSpawn;
            }

            return percentSpawnItems[0].numItemSpawn;
        }
    }

    [System.Serializable]
    public class ChallengeConfig
    {
        public ChallengeConfigData weeklyChallenge;
        public ChallengeConfigData coinChallenge;
        [FormerlySerializedAs("diamodChallenge")] public ChallengeConfigData diamondChallenge;
        public ChallengeConfigData royalPass;
        public ChallengeConfigData raceSpaceChallenge;
    }

    public ChallengeConfig config;


    public ChallengeConfigData GetChallengeConfig(ChallengeType type)
    {
        switch (type)
        {
            case ChallengeType.WeeklyChallenge:
                return config.weeklyChallenge;
            case ChallengeType.RoyalPass:
                return config.royalPass;
            case ChallengeType.CoinChallenge:
                return config.coinChallenge;
            case ChallengeType.DiamodChallenge:
                return config.diamondChallenge;
            case ChallengeType.RaceSpaceChallenge:
                return config.raceSpaceChallenge;
        }

        return config.weeklyChallenge;
    }

    public override void InitSegment(SegmentData data, int idSegment)
    {
        ChallengeConfig temp = default;
        if (!RemoteConfigController.GetJsonConfig(Challenge_Config, out temp))
        {
            config = data.challengeData.config;
        }
        else
        {
            config = temp;
        }
    }

    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }
}

[System.Serializable]
public class SkillUserSegmentData : BaseDataSegment
{
    public const string Skill_Config = "skill_config";

    [System.Serializable]
    public class SkillUserConfig
    {
        public bool isActive;
        public int level_start;
        public SkillUserController.SkillUserData[] datas;
    }

    public SkillUserConfig config;

    public override void InitSegment(SegmentData data, int idSegment)
    {
        SkillUserConfig temp = default;
        if (!RemoteConfigController.GetJsonConfig(Skill_Config, out temp))
        {
            config = data.skillUserData.config;
        }
        else
        {
            config = temp;
        }
    }

    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }
}


/// <summary>
/// Cấu hình item thu thập (rơi trong level) của 1 event / challenge.
/// Số item mỗi level vẫn lấy theo percentSpawnItems của event / challenge đó.
/// </summary>
[System.Serializable]
public class CollectItemConfig
{
    [Tooltip("Tắt = không rơi item thu thập trong level.")]
    public bool isEnable = true;
    [Tooltip("Số item ở đúng level mở khoá (level hướng dẫn).")]
    public int numItemTutorial = 3;
    [Tooltip("Giới hạn số item mỗi level. 0 = không giới hạn.")]
    public int maxItemPerLevel;
    [Tooltip("Số điểm cộng cho mỗi item nhặt được.")]
    public int scorePerItem = 1;
    [Tooltip("Đang có item này (thời hạn) thì mỗi item nhặt được x2. None = dùng mặc định của loại item.")]
    public GiftType typeItemBoostX2 = GiftType.None;
    [Tooltip("Thua level vẫn cộng số item đã nhặt vào tiến độ.")]
    public bool isKeepWhenLose;
    [Tooltip("Hệ số nhân khi cộng vào tiến độ lúc thắng.")]
    public float multiplyOnWin = 1f;
    [Tooltip("Thông số tuỳ loại item (đọc bằng CollectItemBase.GetWorkValue).")]
    public float[] workValue;
}

[System.Serializable]
public class FuncOnlineConfig
{
    [HideInInspector] public int version;
    [HideInInspector] public int version_accept;

    public bool is_active;
    [HideInInspector] public string time_start;
    [HideInInspector] public string time_end;
    public int level_unlock;
    public int time_delay_show;

    public virtual bool IsActive { get { return is_active; } }

    [HideInInspector] public System.DateTime start_date;
    [HideInInspector] public System.DateTime end_date;
    [HideInInspector] public string str_start_date;
    [HideInInspector] public string str_end_date;

    public bool is_video_x_reward;
    public int num_x_reward;
}

[Serializable]
public class NotificationSegmentData : BaseDataSegment
{
    [Serializable]
    public class NotificationConfig
    {
        public bool isActive;
        public int comeBackSeconds;
    }
    public const string NOTIFICATIONS_CONFIG = "notifications_config";

    [FormerlySerializedAs("notificationConfig")] public NotificationConfig config;
    public override void InitSegment(SegmentData data, int idSegment)
    {
        NotificationConfig temp = default;
        if (!RemoteConfigController.GetJsonConfig(NOTIFICATIONS_CONFIG, out temp))
        {
            config = data.notificationData.config;
        }
        else
        {
            config = temp;
        }
    }
    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }
}
[Serializable]
public class MinigameConnectSegmentData : BaseDataSegment
{
    public const string MiniGameConnectConfig = "minigame_connect_config";


    public MiniGameConfig config;

    public override void InitSegment(SegmentData data, int idSegment)
    {
        MiniGameConfig temp = default;
        if (!RemoteConfigController.GetJsonConfig(MiniGameConnectConfig, out temp))
        {
            config = data.minigameConnectSegmentData.config;
            DateTime.TryParse(this.config.str_start_date, out this.config.start_date);
            DateTime.TryParse(this.config.str_end_date, out this.config.end_date);
        }
        else
        {
            config = temp;
        }
    }
    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }
}

[System.Serializable]
public class ChallengeGameplayData : BaseDataSegment
{
    public const string CHALLENGE_MODE_CONFIG = "challenge_mode_config";

    public ChallengeGameplayConfig config;

    [Serializable]
    public class ChallengeGameplayConfig
    {
        public bool isActive = true;
        public int levelStart = 15;
    }


    public override void InitSegment(SegmentData data, int idSegment)
    {
        ChallengeGameplayConfig temp = default;
        if (!RemoteConfigController.GetJsonConfig(CHALLENGE_MODE_CONFIG, out temp))
        {
            config = data.challengeModeData.config;
        }
        else
        {
            config = temp;
        }
    }
    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }
}

[Serializable]
public class CollapseSegmentData : BaseDataSegment
{
    public const string Ads_Collapse_Config = "ads_collap_config";

    [System.Serializable]
    public class AdsCollapData
    {
        public AdsBase collap;
    }

    [System.Serializable]
    public class AdsBase
    {
        public bool isActive = true;
        public int minimumLevel = 0;
        public int minimumInterval = 10;//Khoảng thời gian giữa 2 lần hiện

        public bool IsActive()
        {
            if (UseProfile.CurrentLevel > minimumLevel && isActive)
            {
                return true;
            }

            return false;
        }
    }

    public AdsCollapData config;

    public override void InitSegment(SegmentData data, int idSegment)
    {
        AdsCollapData temp = default;
        if (!RemoteConfigController.GetJsonConfig(Ads_Collapse_Config, out temp))
        {
            config = data.adsCollapseData.config;
        }
        else
        {
            config = temp;
        }
    }

    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }

}

#region Chưa dùng — comment lại (không còn code nào đọc tới; cần dùng thì bỏ comment và nối lại vào SegmentData)
/*
// SegmentData (field + dòng trong Init / ToJsonConfig):
public SuggestBuyerInGameSegmentData suggestBuyerInGameSegmentData;
public SuggestBuyItemSegmentData suggestBuyItemSegmentData;
suggestBuyerInGameSegmentData.InitSegment(dataDefault, idSegment);
suggestBuyItemSegmentData.InitSegment(dataDefault, idSegment);
Debug.Log(SuggestBuyerInGameSegmentData.SUGGEST_BUYER_CONFIG + " " + suggestBuyerInGameSegmentData.ToJsonConfig());
Debug.Log(SuggestBuyItemSegmentData.SUGGEST_BUY_ITEM_CONFIG + " " + suggestBuyItemSegmentData.ToJsonConfig());

// CoreGameData.LoadGameConfig:
public int typeSceneFirstOnInstall;//Scene load đầu tiên khi mở game sau khi install //0 Story, 1 Game Play, 2 Mini Game - 1

// CoreGameData.BootsConfig (item Bird Sort cũ, GetBoot đọc qua switch):
[Header("-----------------------Legacy BirdSort (chuyển dần sang 'items')--------------------------")]
public BootsData addTime_BirdSort;
public BootsData blockBrand_BirdSort;
public BootsData return_BirdSort;
public BootsData suggest_BirdSort;
public BootsData ice_BirdSort;
public BootsData shuffle_BirdSort;
public BootsData breakTheRule_BirdSort;
public BootsData addBrand_BirdSort;

// CoreGameData.BootsConfig.GetBoot — nhánh switch cho item Bird Sort cũ:
switch (type)
{
case GiftType.AddTimeItem_BirdSort:
return addTime_BirdSort;
case GiftType.BlockBrand_BirdSort:
return blockBrand_BirdSort;
case GiftType.ReturnItem_BirdSort:
return return_BirdSort;
case GiftType.SuggetItem_BirdSort:
return suggest_BirdSort;
case GiftType.IceItem_BirdSort:
return ice_BirdSort;
case GiftType.ShuffleItem_BirdSort:
return shuffle_BirdSort;
case GiftType.BreakTheRule_BirdSort:
return breakTheRule_BirdSort;
case GiftType.AddBrandItem_BirdSort:
return addBrand_BirdSort;
default:
return null;
}

// SaleSegmentData.SaleDataConfig:
public long lifeTime = -1;

// 2 lớp gợi ý mua (key remote giữ nguyên "sugget_buyer_config", "sugget_buy_item_config"):
[Serializable]
public class SuggestBuyerInGameSegmentData : BaseDataSegment
{
    public enum TypePlaceSuggest
    {
        StartLevel = 0,
        EndLevel = 1,
        OnPopup = 2
    }

    [Serializable]
    public class SuggestBuyerInGameConfigModel
    {
        public bool is_active;//Bật tắt suggest
        public int level_unlock;//level bắt đầu có luồng suggest
        public List<int> suggests;//id các tính năng khai thác suggest
        public int space_level_show_suggest;//Cách x level suggest 1 lần (x = 1 => 1 level 1 lần)
        public int num_suggest_in_day;//Số lần suggest trong 1 ngày
    }

    [Serializable]
    public class SuggestBuyerInGameConfig
    {
        public SuggestBuyerInGameConfigModel suggestStartLevel;
        public SuggestBuyerInGameConfigModel suggestEndLevel;
        public SuggestBuyerInGameConfigModel suggestOnPopup;

        public SuggestBuyerInGameConfigModel GetConfigType(TypePlaceSuggest type)
        {
            switch (type)
            {
                case TypePlaceSuggest.StartLevel:
                    return suggestStartLevel;
                case TypePlaceSuggest.EndLevel:
                    return suggestEndLevel;
                case TypePlaceSuggest.OnPopup:
                    return suggestOnPopup;
                default:
                    return suggestStartLevel;
            }
        }
    }
    public const string SUGGEST_BUYER_CONFIG = "sugget_buyer_config";

    public SuggestBuyerInGameConfig config;
    public override void InitSegment(SegmentData data, int idSegment)
    {
        SuggestBuyerInGameConfig temp = default;
        if (!RemoteConfigController.GetJsonConfig(SUGGEST_BUYER_CONFIG, out temp))
        {
            config = data.suggestBuyerInGameSegmentData.config;
        }
        else
        {
            config = temp;
        }
    }
    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }
}

[Serializable]
public class SuggestBuyItemSegmentData : BaseDataSegment
{
    public const string SUGGEST_BUY_ITEM_CONFIG = "sugget_buy_item_config";

    [Serializable]
    public class SuggestBuyItemConfig
    {
        public int amountItem;//Số item thu đc khi xem 1 video hoặc mua bằng coin

        public bool isHasBuyVideo;
        public bool isHasBuyCoin;
        public float percentDiscount;//% Giảm giá coin
    }

    public SuggestBuyItemConfig config;

    public override void InitSegment(SegmentData data, int idSegment)
    {
        SuggestBuyItemConfig temp = default;
        if (!RemoteConfigController.GetJsonConfig(SUGGEST_BUY_ITEM_CONFIG, out temp))
        {
            config = data.suggestBuyItemSegmentData.config;
        }
        else
        {
            config = temp;
        }
    }
    public override string ToJsonConfig()
    {
        return JsonUtility.ToJson(config);
    }
}
*/
#endregion
