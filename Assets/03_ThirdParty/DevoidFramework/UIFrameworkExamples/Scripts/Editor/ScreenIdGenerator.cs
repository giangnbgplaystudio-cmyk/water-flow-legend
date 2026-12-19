using System.CodeDom;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace deVoid.UIFramework.Editor
{
    public class ScreenIdProcessor : AssetPostprocessor
    {
        private const string UIIdScriptFolder = "Assets/_Project/Game/Core/Launcher/Screen/ScreenIds";
        private const string ScreenIdScriptName = "ScreenIds";
        private const string ScreenIdScriptNamespace = "Game.Runtime";

        [MenuItem("Assets/Create/deVoid UI/Re-generate UI ScreenIds")]
        public static void RegenerateScreenIdsAndRefresh()
        {
            RegenerateScreenIds(true);
        }

        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
            string[] movedAssets, string[] movedFromAssetPaths)
        {
            // bool shouldRegenerate = false;
            //
            // foreach (string str in importedAssets)
            // {
            //     if (IsScreenPrefabInResources(str))
            //     {
            //         shouldRegenerate = true;
            //         break;
            //     }
            // }
            //
            // if (!shouldRegenerate)
            // {
            //     foreach (string str in deletedAssets)
            //     {
            //         if (IsScreenPrefabInResources(str))
            //         {
            //             shouldRegenerate = true;
            //             break;
            //         }
            //     }
            // }
            //
            // if (!shouldRegenerate)
            // {
            //     for (int i = 0; i < movedAssets.Length; i++)
            //     {
            //         if (IsScreenPrefabInResources(movedAssets[i]) || IsScreenPrefabInResources(movedFromAssetPaths[i]))
            //         {
            //             shouldRegenerate = true;
            //             break;
            //         }
            //     }
            // }
            //
            // if (shouldRegenerate)
            // {
            //     RegenerateScreenIds(true);
            // }
        }

        private static bool IsScreenPrefabInResources(string path)
        {
            if (!path.Contains("/Resources/")) return false;
            if (!path.EndsWith(".prefab")) return false;
            return true;
        }

        public static void RegenerateScreenIds(bool refreshAssetDatabase)
        {
            Dictionary<string, string> screenIds = new Dictionary<string, string>();

            string[] allResourcesFolders = Directory.GetDirectories("Assets", "Resources", SearchOption.AllDirectories);

            foreach (string resourcesFolder in allResourcesFolders)
            {
                string normalizedPath = resourcesFolder.Replace("\\", "/");
                var assets = AssetDatabase.FindAssets("t:prefab", new[] { normalizedPath });

                foreach (var asset in assets)
                {
                    string path = AssetDatabase.GUIDToAssetPath(asset);
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);

                    if (go == null) continue;

                    var screenController = go.GetComponent<IUIScreenController>();
                    if (screenController == null) continue;

                    var screenId = go.name;
                    var constantName = FormatConstantName(screenId);

                    if (screenIds.ContainsKey(constantName))
                    {
                        Debug.LogError(
                            string.Format(
                                "[ScreenIdGenerator] Duplicate constant name: {0} for prefab: {1}! Locations: (1){2}, (2){3}",
                                constantName, screenId, screenIds[constantName], path));
                    }
                    else
                    {
                        screenIds.Add(constantName, screenId);
                        Debug.Log(string.Format("[ScreenIdGenerator] Found screen: {0} (Constant: {1}) at {2}", screenId, constantName, path));
                    }
                }
            }

            var scripts = AssetDatabase.FindAssets(string.Format("t:script {0}", ScreenIdScriptName),
                new[] { UIIdScriptFolder });
            if (scripts.Length > 0)
            {
                string filePath = AssetDatabase.GUIDToAssetPath(scripts[0]);
                WriteIdClass(screenIds, filePath);
                if (refreshAssetDatabase)
                {
                    AssetDatabase.Refresh();
                }

                Debug.Log(string.Format("[ScreenIdGenerator] Generated {0} screen IDs", screenIds.Count));
            }
            else
            {
                Debug.LogError(
                    "[ScreenIdGenerator] Could not find ScreenIds script file! Create the file and try again.");
            }
        }

        private static void WriteIdClass(Dictionary<string, string> screenIds, string filePath)
        {
            var targetUnit = new CodeCompileUnit();
            var codeNamespace = new CodeNamespace(ScreenIdScriptNamespace);
            var targetClass = new CodeTypeDeclaration(ScreenIdScriptName)
            {
                IsClass = true,
                IsPartial = true,
                TypeAttributes = TypeAttributes.Public | TypeAttributes.NestedPrivate
            };

            codeNamespace.Types.Add(targetClass);
            targetUnit.Namespaces.Add(codeNamespace);

            foreach (var kvp in screenIds)
            {
                var idField = new CodeMemberField(typeof(string), kvp.Key)
                {
                    Attributes = MemberAttributes.Public | MemberAttributes.Const,
                    InitExpression = new CodePrimitiveExpression(kvp.Value)
                };

                targetClass.Members.Add(idField);
            }

            GenerateCSharpCode(targetUnit, filePath);
        }

        private static string FormatConstantName(string prefabName)
        {
            // Remove "screen_" or "Screen_" prefix
            string name = prefabName;
            if (name.StartsWith("screen_", System.StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(7);
            }

            // Replace spaces/dashes with underscores
            name = name.Replace(" ", "_").Replace("-", "_");

            // Convert snake_case or similar to PascalCase
            string[] parts = name.Split(new[] { '_' }, System.StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length > 0)
                {
                    parts[i] = char.ToUpper(parts[i][0]) + parts[i].Substring(1);
                }
            }

            return string.Join(string.Empty, parts);
        }

        private static void GenerateCSharpCode(CodeCompileUnit targetUnit, string fileName)
        {
            var provider = CodeDomProvider.CreateProvider("CSharp");
            var options = new CodeGeneratorOptions();
            options.BracingStyle = "C"; // Better for Unity style

            using (var sourceWriter = new StreamWriter(fileName))
            {
                provider.GenerateCodeFromCompileUnit(targetUnit, sourceWriter, options);
            }
        }
    }
}
