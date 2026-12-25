using System.Collections.Generic;
using UnityEngine;
using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using Newtonsoft.Json;
using PlayFab.ClientModels;
using PlayFab;
using UnityEngine.Events;

public class RemoteConfigController : MonoBehaviour
{
    #region Variables

    //private static bool LoadedConfig;
    //private static bool LoadingConfig;
    private static Dictionary<string, string> playfabConfig = new Dictionary<string, string>();

    #endregion Variables

    #region Public Methods

    public static bool isFetchDone = true;

    // There is no remote config service any more (Firebase was removed): callers get their own defaults.
    public static string GetStringConfig(string key, string defaultValue) => defaultValue;
    public static bool GetBoolConfig(string key, bool defaultValue) => defaultValue;
    public static float GetFloatConfig(string key, float defaultValue) => defaultValue;
    public static int GetIntConfig(string key, int defaultValue) => defaultValue;

    public static bool GetJsonConfig<T>(string key, out T result, bool debug = false)
    {
        result = default;
        return false;
    }

    public static bool PlayfabJsonConfig<T>(string key, out T result)
    {
        string input;
        if (!playfabConfig.ContainsKey(key) ||
            string.IsNullOrEmpty(input = playfabConfig[key]))
        {
            result = default;
            return false;

        }

        try
        {
            result = JsonConvert.DeserializeObject<T>(input);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"GetJsonConfig {typeof(T)} , key {key}, exception: {ex.Message}");
            result = default;
            return false;
        }
    }

    public static string PlayfabStringConfig(string key, string defaultValue)
    {
        return playfabConfig.ContainsKey(key) ? playfabConfig[key] : defaultValue;
    }

    public static int PlayfabIntConfig(string key, int defaultVal)
    {
        try
        {
            return playfabConfig.ContainsKey(key) ? int.Parse(playfabConfig[key]) : defaultVal;
        }
        catch (Exception)
        {
            return defaultVal;
        }
    }

    public static float PlayfabFloatConfig(string key, float defaultVal)
    {
        try
        {
            return playfabConfig.ContainsKey(key) ? float.Parse(playfabConfig[key], CultureInfo.InvariantCulture) : defaultVal;
        }
        catch (Exception)
        {
            return defaultVal;
        }
    }

    public static bool PlayfabBoolConfig(string key, bool defaultVal)
    {
        try
        {
            return playfabConfig.ContainsKey(key) ? int.Parse(playfabConfig[key]) == 1 : defaultVal;
        }
        catch (Exception)
        {
            return defaultVal;
        }
    }

    public static bool GetRocketJsonConfig<T>(string key, out T result)
    {
        string input;
        if (!playfabConfig.ContainsKey(key) ||
            string.IsNullOrEmpty(input = playfabConfig[key]))
        {
            result = default;
            return false;
        }

        try
        {
            result = JsonConvert.DeserializeObject<T>(input);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"GetJsonConfig {typeof(T)} , key {key}, exception: {ex.Message}");
            result = default;
            return false;
        }
    }

    #endregion Public Methods

    #region Private Methods

    public static void OnLoadConfig(Dictionary<string, string> Data)
    {
        //if (Data != null)
        //{
        //    playfabConfig = Data;
        //    MessageBroker.Default.Publish(new ReloadPlayfabConfig());
        //    RocketObservable.RocketConfigReload.OnNext(Unit.Default);
        //    //PlayerPrefs.SetString("CONFIG_CACHED", JsonUtility.ToJson(Data));
        //}
        //MzU.ConfigOnlineServer(GetIntConfig("Photon_Server", 2));
    }

    #endregion Private Methods
    public static void GetPlayFabConfig<T>(string nameConfig, UnityAction<T> success, UnityAction<PlayFabError> error, int indexStore)
    {
        var request = new GetStoreItemsRequest() { CatalogVersion = nameConfig, StoreId = Config.StoreIDPlayFab };
        PlayFabClientAPI.GetStoreItems(request,
           (s) =>
           {
               var data = JsonConvert.DeserializeObject<T>(s.Store[indexStore].CustomData.ToString());
#if LOG_VERBOSE
               Debug.Log("PlayFab Config:".Color(ColorDefine.Purple) +"\n"+s.Store[indexStore].CustomData.ToString());
#endif
               if (data != null)
                   success?.Invoke(data);

           },
            (e) => error?.Invoke(e));
    }
}


