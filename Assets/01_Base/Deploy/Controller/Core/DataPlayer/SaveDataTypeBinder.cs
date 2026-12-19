using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using UnityEngine;

public sealed class SaveDataTypeBinder : ISerializationBinder
{
    public static readonly SaveDataTypeBinder Instance = new SaveDataTypeBinder();

    private static readonly DefaultSerializationBinder Inner = new DefaultSerializationBinder();

    private static readonly string[] AllowedAssemblies =
    {
        "Assembly-CSharp",
        "mscorlib",
        "System.Private.CoreLib",
        "System.Collections",
        "netstandard",
    };

    private static readonly string[] AllowedFrameworkTypes =
    {
        "System.Collections.Generic.List`1",
        "System.Collections.Generic.Dictionary`2",
        "System.Collections.Generic.HashSet`1",
        "System.Collections.Generic.KeyValuePair`2",
        "System.String",
        "System.Int32",
        "System.Int64",
        "System.Single",
        "System.Double",
        "System.Boolean",
        "System.Object[]",
    };

    private SaveDataTypeBinder() { }

    public Type BindToType(string assemblyName, string typeName)
    {
        if (!IsAllowed(assemblyName, typeName))
            throw new JsonSerializationException(
                $"[SaveData] Từ chối type ngoài whitelist khi đọc save: '{typeName}' ({assemblyName}).");

        return Inner.BindToType(assemblyName, typeName);
    }

    public void BindToName(Type serializedType, out string assemblyName, out string typeName)
        => Inner.BindToName(serializedType, out assemblyName, out typeName);

    private static bool IsAllowed(string assemblyName, string typeName)
    {
        if (string.IsNullOrEmpty(typeName)) return false;

        foreach (var assembly in ExtractAssemblies(assemblyName, typeName))
            if (!IsAllowedAssembly(assembly))
                return false;

        if (IsGameAssembly(assemblyName)) return true;

        foreach (var allowed in AllowedFrameworkTypes)
            if (typeName.StartsWith(allowed, StringComparison.Ordinal))
                return true;

        return false;
    }

    private static IEnumerable<string> ExtractAssemblies(string assemblyName, string typeName)
    {
        yield return assemblyName;

        int i = 0;
        while (true)
        {
            int open = typeName.IndexOf("[[", i, StringComparison.Ordinal);
            if (open < 0) yield break;

            int close = typeName.IndexOf(']', open + 2);
            if (close < 0) yield break;

            string arg = typeName.Substring(open + 2, close - open - 2);
            int comma = arg.IndexOf(',');
            if (comma >= 0) yield return arg.Substring(comma + 1).Trim();

            i = close + 1;
        }
    }

    private static bool IsAllowedAssembly(string assemblyName)
    {
        if (string.IsNullOrEmpty(assemblyName)) return false;

        foreach (var allowed in AllowedAssemblies)
            if (assemblyName.StartsWith(allowed, StringComparison.Ordinal))
                return true;

        Debug.LogWarning($"[SaveData] Assembly lạ trong save: '{assemblyName}'.");
        return false;
    }

    private static bool IsGameAssembly(string assemblyName)
        => !string.IsNullOrEmpty(assemblyName)
           && assemblyName.StartsWith("Assembly-CSharp", StringComparison.Ordinal);
}
