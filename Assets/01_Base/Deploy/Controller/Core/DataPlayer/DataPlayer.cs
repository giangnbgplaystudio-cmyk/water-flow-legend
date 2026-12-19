using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json;
using UnityEngine;

public abstract class DataPlayer : CacheFactoryGenericString<DataPlayerBase>
{
    private const string ALL_DATA = "ALL_DATA";

    public static bool IsNewPlayer;

    public new static void Init()
    {
        var dataTypes = Assembly.GetAssembly(typeof(DataPlayerBase)).GetTypes()
            .Where(e => e.IsClass && !e.IsAbstract && e.IsSubclassOf(typeof(DataPlayerBase)));

        registeredModules = new Dictionary<string, DataPlayerBase>();
        typeDict = new Dictionary<Type, string>();
        foreach (var type in dataTypes)
        {
            try
            {
                var data = (DataPlayerBase)Activator.CreateInstance(type);
                if (data != null)
                {
                    data.OnInitSaveLoadEvent();
                    if (!registeredModules.ContainsKey(data.type))
                    { 
                        registeredModules.Add(data.type, data);
                        typeDict.Add(type, data.type);
                    }
                    else
                    {
                        registeredModules[data.type].OnRemoveSaveLoadEvent();
                        registeredModules.Remove(data.type);
                        registeredModules.Add(data.type, data);
                        Debug.LogError("The same key: " + data.type + "\nRight: " + registeredModules[data.type] +
                                       "\nWrong: " + type);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError(type + ": " + e.Message);
            }
        }
    }

    public static void ReInit()
    {
        foreach (var item in typeDict)
        {
            var data = (DataPlayerBase)Activator.CreateInstance(item.Key);
            if (data != null)
            {
                data.OnInitSaveLoadEvent();
                if (!registeredModules.ContainsKey(data.type))
                {
                    registeredModules.Add(data.type, data);
                    typeDict.Add(item.Key, data.type);
                }
                else
                {
                    registeredModules[data.type].OnRemoveSaveLoadEvent();
                    registeredModules.Remove(data.type);
                    registeredModules.Add(data.type, data);
                    Debug.LogError("The same key: " + data.type + "\nRight: " + registeredModules[data.type] +
                                   "\nWrong: " + item.Key);
                }
            }
        }
    }

    public static void CheatClearData()
    {
        foreach (var type in typeDict)
        {
            var data = (DataPlayerBase)Activator.CreateInstance(type.Key);
            if (data != null)
            {
                data.OnInitSaveLoadEvent();
                if (!registeredModules.ContainsKey(data.type))
                {
                    registeredModules.Add(data.type, data);
                }
                else
                {
                    registeredModules[data.type].OnRemoveSaveLoadEvent();
                    registeredModules.Remove(data.type);
                    registeredModules.Add(data.type, data);
                    Debug.LogError("The same key: " + data.type + "\nRight: " + registeredModules[data.type] +
                                   "\nWrong: " + type);
                }
            }
        }
    }

    public static void ClearData()
    {
        var dict = GetRegisteredModules();
        foreach (var playerData in dict)
        {
            playerData.Value.OnRemoveSaveLoadEvent();
        }

        dict.Clear();

        CheatClearData();
    }

    public static void ClearAllData()
    {
        foreach (var sav in GetRegisteredModules())
        {
            var module = GetModule(sav.Key);
            if (module != null)
            {
                module = null;
            }
        }

        PlayerPrefs.DeleteAll();
        PlayerPrefs.Save();
    }

    public static void ReloadAllData()
    {
        foreach (var sav in GetRegisteredModules())
        {
            var module = GetModule(sav.Key);
            if (module != null)
            {
                module.Load();
            }
        }

        PlayerPrefs.Save();
    }

    public static void UpdateAllDataToSave()
    {
    }

    public static string GetAllData()
    {
        UpdateAllDataToSave();
        return PlayerPrefs.GetString(ALL_DATA);
    }

    public static void SetAllData(string data)
    {
        PlayerPrefs.SetString(ALL_DATA, data);
    }

    public static void LoadDataFromServer()
    {
    }

    public static Dictionary<string, string> ConvertToDataDict(string dataJson)
    {
        return JsonConvert.DeserializeObject<Dictionary<string, string>>(dataJson, DataPlayerBase.LoadSettings);
    }

    public static DataPlayerBase GetDataFromJson(Dictionary<string, string> allDataDict, string type)
    {
        foreach (var _data in allDataDict)
        {
            var jsonData = _data.Value;

            string dataPlayer =
                _data.Key.ToString();
            if (dataPlayer != type)
            {
                continue;
            }

            if (jsonData == "") continue;
        }

        return null;
    }

    public static string GetJson()
    {
        Dictionary<string, string> data = new Dictionary<string, string>();
        var resgisteredModules = GetRegisteredModules();
        foreach (var _data in resgisteredModules)
        {
        }

        var json = JsonConvert.SerializeObject(data, DataPlayerBase.SaveSettings);
        PlayerPrefs.SetString(ALL_DATA, json);
        return json;
    }

    public static void SetJson(string json)
    {
        PlayerPrefs.SetString(ALL_DATA, json);
        LoadDataFromServer();
    }

    public static void SaveAllData()
    {
        var allData = GetRegisteredModules();
        foreach (var data in allData)
        {
            data.Value?.Save();
        }
    }

    public static void LoadAllData()
    {
        var allData = GetRegisteredModules();
        foreach (var data in allData)
        {
            data.Value?.Load();
        }
    }

    public static void SaveData(string type)
    {
        GetModule(type).Save();
    }
}

public abstract class DataBase
{
}

public abstract class DataPlayerBaseGeneric<T> : DataPlayerBase
{
    [JsonProperty("database")] public T dataBase;

    protected T Data
    {
        get
        {
            if (dataBase == null)
            {
                Debug.LogWarning($"[{type}] dataBase chưa nạp lúc bị đọc — nạp bù. " +
                                 "Có ai đó gọi GetModule trước DataPlayer.Init().");
                Load();
            }
            return dataBase;
        }
    }

    public override string GetDataJson()
    {
        return JsonConvert.SerializeObject(dataBase, SaveSettings);
    }

    public override void SynchronizeData(string data)
    {
        PlayerPrefs.SetString(type.ToString(), data);
        try
        {
            this.dataBase = JsonConvert.DeserializeObject<T>(data, LoadSettings);
        }
        catch (Exception e)
        {
            Debug.LogError($"[{type}] Đồng bộ data hỏng: {e.Message}");
        }

        AfterSynchroData();
    }

    protected virtual void AfterSynchroData()
    {
    }

    protected virtual void InitData()
    {
        dataBase = Activator.CreateInstance<T>();
        SetupDefaultData();
        Save();
    }

    protected virtual void SetupDefaultData()
    {
    }

    public override void Load()
    {
        try
        {
        dataBase = JsonConvert.DeserializeObject<T>(PlayerPrefs.GetString(type.ToString()), LoadSettings);
        }
        catch (Exception e)
        {
            Debug.LogError($"[{type}] Đọc save hỏng, sẽ khởi tạo lại từ đầu: {e.Message}");
        }

        if (dataBase == null)
        {
            InitData();
        }

        AfterLoad();
    }

    protected virtual void AfterLoad()
    {
    }

    public override void Save()
    {
        PlayerPrefs.SetString(type.ToString(), JsonConvert.SerializeObject(dataBase, SaveSettings));
    }

    public override void Clear()
    {
        PlayerPrefs.DeleteKey(type);
        InitData();
    }
}

public abstract class DataPlayerBase : DataWithOptionString
{
    private static JsonSerializerSettings _saveSettings;
    private static JsonSerializerSettings _loadSettings;

    public static JsonSerializerSettings SaveSettings
        => _saveSettings ??= new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.None
        };

    public static JsonSerializerSettings LoadSettings
        => _loadSettings ??= new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.All,
            SerializationBinder = SaveDataTypeBinder.Instance
        };

    public DataPlayerBase()
    {
        type = this.GetType().ToString();
    }

    public override void OnRegistered() => OnInitSaveLoadEvent();

    public abstract void SynchronizeData(string data);

    public abstract string GetDataJson();

    public abstract void Save();

    public abstract void Load();

    public abstract void Clear();

    protected virtual void StartListening()
    {
    }

    protected virtual void StopListening()
    {
    }

    private void InitEvent()
    {
        StartListening();
    }

    private void RemoveEvent()
    {
        StopListening();
    }

    public void OnInitSaveLoadEvent()
    {
        RemoveEvent();
        Load();
        InitEvent();
    }

    public void OnRemoveSaveLoadEvent()
    {
        RemoveEvent();
    }
}
