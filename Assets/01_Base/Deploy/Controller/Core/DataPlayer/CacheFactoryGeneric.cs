using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

public class DataWithOption<KeyCollection> where KeyCollection : Enum
{
    [JsonProperty("type")] public KeyCollection type;
}

public class DataWithOptionString
{
    [JsonProperty("type")] public string type;

    public virtual void OnRegistered() { }
}

public class CacheFactoryGenericString<TData> where TData : DataWithOptionString
{
    protected static Dictionary<string, TData> registeredModules;
    protected static Dictionary<Type, string> typeDict;

    public static void Init()
    {
        var dataTypes = Assembly.GetAssembly(typeof(TData)).GetTypes()
            .Where(e => e.IsClass && !e.IsAbstract && e.IsSubclassOf(typeof(TData)));

        registeredModules = new Dictionary<string, TData>();
        typeDict = new Dictionary<Type, string>();
        foreach (var type in dataTypes)
        {
            var data = (TData)Activator.CreateInstance(type);
            if (data != null)
            {
                if (!registeredModules.ContainsKey(data.type))
                {
                    registeredModules.Add(data.type, data);
                    typeDict.Add(type, data.type);
                    data.OnRegistered();
                }
            }
        }
    }

    private static void ValidInit()
    {
        if (typeDict == null)
        {
            Init();
        }
    }

    public static Dictionary<string, TData> GetRegisteredModules()
    {
        return registeredModules;
    }

    public static T GetModule<T>() where T : TData
    {
        ValidInit();
        var type = typeof(T);
        if (typeDict.TryGetValue(type, out var key) && registeredModules.TryGetValue(key, out var module))
        {
            return (T)module;
        }
        return null;
    }

    public static TData GetModule(string type)
    {
        ValidInit();

        if (registeredModules.TryGetValue(type, out var module))
        {
            return module;
        }

        return null;
    }
}

public class CacheFactoryGeneric<TKeyType, TData> where TKeyType : Enum where TData : DataWithOption<TKeyType>
{
    protected static Dictionary<TKeyType, TData> registeredModules;
    protected static Dictionary<Type, TKeyType> typeDict;

    public static void Init()
    {
        var dataTypes = Assembly.GetAssembly(typeof(TData)).GetTypes()
            .Where(e => e.IsClass && !e.IsAbstract && e.IsSubclassOf(typeof(TData)));

        registeredModules = new Dictionary<TKeyType, TData>();
        typeDict = new Dictionary<Type, TKeyType>();
        foreach (var type in dataTypes)
        {
            var data = (TData)Activator.CreateInstance(type);
            if (data != null)
            {
                if (!registeredModules.ContainsKey(data.type))
                {
                    registeredModules.Add(data.type, data);
                    typeDict.Add(type, data.type);
                }
            }
        }
    }

    private static void ValidInit()
    {
        if (typeDict == null)
        {
            Init();
        }
    }

    public static Dictionary<TKeyType, TData> GetRegisteredModules()
    {
        return registeredModules;
    }

    public static T GetModule<T>() where T : TData
    {
        var type = typeof(T);

        ValidInit();

        if (typeDict.TryGetValue(type, out var key) && registeredModules.TryGetValue(key, out var module))
        {
            return (T)module;
        }
        return null;
    }

    public static TData GetModule(TKeyType type)
    {
        ValidInit();

        if (registeredModules.TryGetValue(type, out var module))
        {
            return module;
        }

        return null;
    }
}
