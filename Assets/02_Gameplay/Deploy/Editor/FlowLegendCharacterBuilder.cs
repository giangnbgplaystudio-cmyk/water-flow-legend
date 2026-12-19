using System;
using System.Collections.Generic;
using System.IO;
using FlowLegend;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.EditorTools
{
    /// <summary>Spawns Guy_Plumber at PlumberSpawnPoint and Girl_Brunette at GirlTransform and fills FLCharacter from
    /// exported/unity/characters/{states,emotions}_*.json (RECOVERED Data_*States / *_EmotionsSettings).</summary>
    public static class FlowLegendCharacterBuilder
    {
        const string CharDir = "Assets/02_Gameplay/Res/Characters/FlowLegend";
        const string AudioDir = "Assets/02_Gameplay/Res/Audio/FlowLegend";
        const string ExportDir = "Docs/FlowLegendReference/exported/unity/characters";

        [Serializable] class StatesFile { public FLCharacter.StateData[] states; }
        [Serializable] class EmoRow { public string emotion, brows, mouth, pupil, eyelid, eyeball; }
        [Serializable] class EmoFile { public EmoRow[] entries; }

        static string Root => Path.GetDirectoryName(Application.dataPath);
        static T Load<T>(string f) => JsonUtility.FromJson<T>(File.ReadAllText(Path.Combine(Root, ExportDir, f)));

        public static void Spawn(FLLevelSegment seg, AudioSource voice)
        {
            var director = seg.gameObject.AddComponent<FLSegmentCharacters>();
            foreach (var t in seg.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "PlumberSpawnPoint") director.plumber = Make("Guy_Plumber", "plumber", t, voice);
                else if (t.name == "GirlTransform") director.girl = Make("Girl_Brunette", "girl", t, voice);
            }
        }

        static FLCharacter Make(string prefab, string who, Transform at, AudioSource voice)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{CharDir}/Prefab/{prefab}.prefab");
            if (!src) { Debug.LogError("Missing character prefab " + prefab); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, at);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            // strip Missing Script components left by the original game scripts
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);

            var c = go.AddComponent<FLCharacter>();
            c.animator = go.GetComponentInChildren<Animator>(true);
            var eyes = new List<SkinnedMeshRenderer>();
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var sh = r.sharedMaterial ? r.sharedMaterial.shader.name : "";
                if (sh == "Playgendary/Unlit_Face_Eyes") eyes.Add(r);
                else if (r.name.StartsWith("Brows")) c.brows = r;
                else if (r.name == "Mouth") c.mouth = r;
            }
            c.eyes = eyes.ToArray();
            c.states = Load<StatesFile>($"states_{who}.json").states;
            var emo = Load<EmoFile>($"emotions_{who}.json").entries;
            c.emotions = Array.ConvertAll(emo, e => new FLCharacter.Emotion
            {
                emotion = e.emotion, brows = Tex(e.brows), mouth = Tex(e.mouth),
                pupil = Tex(e.pupil), eyelid = Tex(e.eyelid), eyeball = Tex(e.eyeball)
            });
            c.voice = voice;
            var clips = new List<AudioClip>();
            foreach (var s in c.states)
                foreach (var n in Concat(s.sounds, s.afterSounds))
                {
                    var p = $"{AudioDir}/{n}.wav";
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
                    if (clip && !clips.Contains(clip)) clips.Add(clip);
                }
            c.voiceClips = clips.ToArray();
            return c;
        }

        static IEnumerable<string> Concat(string[] a, string[] b)
        {
            if (a != null) foreach (var x in a) yield return x;
            if (b != null) foreach (var x in b) yield return x;
        }

        static Texture Tex(string name) =>
            string.IsNullOrEmpty(name) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>($"{CharDir}/Texture2D/{name}.png");
    }
}
