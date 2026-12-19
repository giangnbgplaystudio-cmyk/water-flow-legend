using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

public class FactoryGeneric<TKeyType, TData> where TKeyType : Enum where TData : DataWithOption<TKeyType>
{
    private static readonly Dictionary<TKeyType, Type> registeredModules;

    static FactoryGeneric()
    {
        var dataTypes = Assembly.GetAssembly(typeof(TData)).GetTypes()
            .Where(e => e.IsClass && !e.IsAbstract && e.IsSubclassOf(typeof(TData)));

        registeredModules = new Dictionary<TKeyType, Type>();

        foreach (var type in dataTypes)
        {
            var data = (TData) Activator.CreateInstance(type);
            if (data != null)
            {
                if (!registeredModules.ContainsKey(data.type))
                    registeredModules.Add(data.type, type);
                else
                {
                    Debug.LogError("The same key: " + data.type + "\nRight: " + registeredModules[data.type] +
                                   "\n!!!Wrong: " + type);
                }
            }
        }
    }

    public static TData Get(TKeyType type) {
        if (registeredModules.ContainsKey(type))
        {
            var data = (TData) Activator.CreateInstance(registeredModules[type]);

            if (data.type != null)
            {
                return data;
            }
        }
        
        return null;
    }
}
