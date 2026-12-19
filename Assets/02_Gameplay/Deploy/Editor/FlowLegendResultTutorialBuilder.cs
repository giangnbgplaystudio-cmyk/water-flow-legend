using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace FlowLegend.EditorTools
{
    /// <summary>
    /// Builds Gui_Screens_LevelResult (FLLevelResult) and the level-1 tutorial (TutorAnnouncer + TutorFinger, FLTutorial)
    /// from the packed UI JSON (Docs/FlowLegendReference/exported/unity/ui) using FlowLegendUiBuilder.LoadScreen/Build.
    /// Call after FlowLegendUiBuilder.BuildInGameHud with the HUD's canvas (hud.transform.parent).
    /// </summary>
    public static class FlowLegendResultTutorialBuilder
    {
        const string AudioDir = "Assets/02_Gameplay/Res/Audio/FlowLegend";
        const string AudioSrc = "Docs/FlowLegendReference/exported/audio";
        static string Root => Path.GetDirectoryName(Application.dataPath);

        // ---------------- level result ----------------
        public static void BuildLevelResult(Transform uiCanvas, FLLevel level)
        {
            var holder = Holder("LevelResult", uiCanvas);
            var s = FlowLegendUiBuilder.LoadScreen("gui_screens_levelresult");
            var gos = FlowLegendUiBuilder.Build(s, holder);
            var root = gos[0];

            var r = holder.gameObject.AddComponent<FLLevelResult>();
            r.level = level;
            r.screenRoot = root;
            r.screenGroup = root.GetComponent<CanvasGroup>();
            var hud = uiCanvas.GetComponentInChildren<FLHud>(true);
            r.hideOnShow = hud ? new[] { hud.gameObject } : new GameObject[0];
            r.sfx = hud && hud.sfx ? hud.sfx : Object.FindFirstObjectByType<AudioSource>();

            // header: text set at runtime; LevelResultScreen animates it with headerScaleCurve, so drop the prefab's
            // own LocalMove DynamicElement (not referenced by the screen's DynamicElementsSequence - ESTIMATED)
            var header = Go(gos, s, "Background/HeaderContainer/Gui_Common_HeaderTitleRound/Label");
            if (header)
            {
                r.headerText = (RectTransform)header.transform;
                r.headerLabel = header.GetComponent<TMP_Text>();
                var de = header.GetComponent<FLDynamicElement>();
                if (de) Object.DestroyImmediate(de);
            }
            r.rewardsContainer = Rt(Go(gos, s, "Foreground/Configurations"));

            var stars = new List<FLLevelResult.Star>();
            for (int n = 1; n <= 3; n++)
                stars.Add(new FLLevelResult.Star
                {
                    back = Get<Image>(Go(gos, s, $"Stars/Star{n}/StarBack")),
                    icon = Get<Image>(Go(gos, s, $"Stars/Star{n}/StarIcon"))
                });
            r.stars = stars.ToArray();

            r.coinsRewardedButtonObject = Go(gos, s, "CoinsRewardButtonRoot/CompositeRewardVideoButton");
            r.coinsRewardButtonGroup = Get<CanvasGroup>(Go(gos, s, "Win/CoinsRewardButtonRoot"));
            r.moneyRewardMultiplierLabel = Get<TMP_Text>(Go(gos, s, "ButtonMainPillReward/GameObject/CoinsMultiplierLabel"));
            r.rewardButton = Get<Button>(Go(gos, s, "CompositeRewardVideoButton/ButtonMainPillReward"));
            r.skipButtonObject = Go(gos, s, "CompositeRewardVideoButton/ButtonSecondary");
            r.skipButton = Get<Button>(r.skipButtonObject);
            r.skipGroup = Get<CanvasGroup>(r.skipButtonObject);
            r.hiddenButtons = NonNull(
                Go(gos, s, "CompositeRewardVideoButton/ButtonMainPill"),
                Go(gos, s, "CompositeRewardVideoButton/CompositeSkipButton"),
                Go(gos, s, "ButtonMainPillReward/ComponentContainer/ComponentButtonLoader"));
            // LocalizeStringEvent texts (prefab holds placeholders): en table "No, thanks" / "CONTINUE"
            SetText(Go(gos, s, "ButtonSecondary/Label"), "No, thanks");
            SetText(Go(gos, s, "CompositeSkipButton/GameObject/Label"), "CONTINUE");
            SetText(Go(gos, s, "ContinueButton/ReplayText"), "CONTINUE");

            r.moneyRewardComponent = Go(gos, s, "Configurations/BucksConfiguration");
            r.moneyRewardLabel = Get<TMP_Text>(Go(gos, s, "BucksConfiguration/RewardRoot/RewardAmount"));
            r.flightSource = Rt(Go(gos, s, "BucksConfiguration/RewardRoot/BucksIcon"));
            r.moneyText = Get<TMP_Text>(Go(gos, s, "Money_widget/Money_text"));
            r.moneyIcon = Rt(Go(gos, s, "Money_widget/Money_icon"));
            r.flyingMoneyPrefab = Go(gos, s, "Money_widget/Flying Money");

            r.fireworks = Clip("TotalLevelCompleted");
            r.confettiDropSound = Clip("WinBells06");
            r.coinsClip = Clip("Coins02");
            r.starClips = new[] { Clip("Star01"), Clip("Star02"), Clip("Star03") };

            root.SetActive(false);   // shown by FLLevelResult.Show on FLLevel.LevelCompleted (plays its FLDynamicElements)
            holder.SetAsLastSibling();
            EditorUtility.SetDirty(r);
        }

        // ---------------- tutorial ----------------
        public static void BuildTutorial(Transform uiCanvas, FLLevel level)
        {
            var holder = Holder("Tutorial", uiCanvas);
            var a = FlowLegendUiBuilder.LoadScreen("tutorannouncer");
            var ag = FlowLegendUiBuilder.Build(a, holder);
            var f = FlowLegendUiBuilder.LoadScreen("tutorfinger");
            var fg = FlowLegendUiBuilder.Build(f, holder);

            var t = holder.gameObject.AddComponent<FLTutorial>();
            t.level = level;
            t.canvas = uiCanvas.GetComponent<Canvas>() ? uiCanvas.GetComponent<Canvas>() : uiCanvas.GetComponentInParent<Canvas>();
            t.announcer = (RectTransform)ag[0].transform;
            t.announcerLabel = Get<TMP_Text>(FlowLegendUiBuilder.Find(ag, a, "Text"));
            t.finger = fg[0].GetComponent<Image>();
            ag[0].SetActive(false);
            fg[0].SetActive(false);
            EditorUtility.SetDirty(t);
        }

        // ---------------- helpers ----------------
        static RectTransform Holder(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            return rt;
        }

        /// <summary>First node whose name chain ends with the '/'-separated path (names repeat a lot in this prefab).</summary>
        static GameObject Go(GameObject[] gos, FlowLegendUiBuilder.Screen s, string path)
        {
            var parts = path.Split('/');
            for (int i = 0; i < s.nodes.Length; i++)
            {
                if (s.nodes[i].name != parts[parts.Length - 1]) continue;
                int j = i, k = parts.Length - 1;
                while (k >= 0 && j >= 0 && s.nodes[j].name == parts[k]) { j = s.nodes[j].parent; k--; }
                if (k < 0) return gos[i];
            }
            Debug.LogWarning($"[FL ResultTutorial] node not found: {s.name}/{path}");
            return null;
        }

        static T Get<T>(GameObject go) where T : Component => go ? go.GetComponent<T>() : null;
        static RectTransform Rt(GameObject go) => go ? go.transform as RectTransform : null;
        static void SetText(GameObject go, string text) { var t = Get<TMP_Text>(go); if (t) t.text = text; }

        static GameObject[] NonNull(params GameObject[] items)
        {
            var l = new List<GameObject>();
            foreach (var g in items) if (g) l.Add(g);
            return l.ToArray();
        }

        /// <summary>Loads Res/Audio/FlowLegend/&lt;name&gt;.wav, copying it from exported/audio/&lt;name&gt;__pid.wav if missing.</summary>
        static AudioClip Clip(string name)
        {
            string dst = $"{AudioDir}/{name}.wav";
            string dstFull = Path.Combine(Root, dst);
            if (!File.Exists(dstFull))
            {
                string src = Path.Combine(Root, AudioSrc);
                var found = Directory.Exists(src) ? Directory.GetFiles(src, name + "__*.wav") : new string[0];
                if (found.Length == 0) { Debug.LogWarning("[FL ResultTutorial] missing audio " + name); return null; }
                Directory.CreateDirectory(Path.GetDirectoryName(dstFull));
                File.Copy(found[0], dstFull);
                AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport);
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(dst);
        }
    }
}
