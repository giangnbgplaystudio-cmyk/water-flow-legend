#if UNITY_EDITOR
using System.IO;
using FlowLegend.EditorTools;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace FlowLegend.PlumberRush.EditorTools
{
    /// <summary>
    /// Installs Plumber Rush into the main GamePlay scene (FLPaths.GamePlayScene, the scene the Loading scene opens):
    /// the FL level (Level_1) and FL tutorial are deactivated (kept in the scene, not run), the background is moved out
    /// of the FL level, FLHud is kept only for the safe area (driveLevel = false), and the PR runtime (PRGameController +
    /// PRBoardView + PRInput + PRAutoplay + PRHud on the existing HUD) is added. The level played is the game progress
    /// (UseProfile.CurrentLevel). Re-runnable: everything this builder added is removed and rebuilt first.
    /// Also builds the two PR hose prefabs (variants of the FL CorrugatedHose_Small without FLPipe: green / purple skin).
    /// Menus: Install PR into GamePlay, Autoplay All, Input Probe (levels 1, 5), Run Rules Tests.
    /// </summary>
    public static class PRSceneBuilder
    {
        const string HoseSrc = FLPaths.PrefabsFL + "/Hoses/CorrugatedHose_Small.prefab";
        const string HoseGreen = FLPaths.PrefabsPR + "/Hoses/hose_rope_green.prefab";
        const string HosePurple = FLPaths.PrefabsPR + "/Hoses/hose_rope_purple.prefab";
        const string PurpleMat = FLPaths.MaterialsPR + "/Hose2D_PR_Purple.mat";
        static readonly string[] AddedUi = { "PRTimer", "PRTitle", "PRCard", "PROops", "PRClear", "PRLose" };

        [MenuItem("FlowLegend/Plumber Rush/Install PR into GamePlay")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[PR] stop Play first"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildHosePrefabs();
            var scene = EditorSceneManager.OpenScene(FLPaths.GamePlayScene, OpenSceneMode.Single);

            // previous install
            foreach (var r in scene.GetRootGameObjects()) if (r.name == "PlumberRush") Object.DestroyImmediate(r);
            var inGame = GameObject.Find("Gui_UIManager/Gui_Screens_InGame");
            if (!inGame) { Debug.LogError("[PR] Gui_UIManager/Gui_Screens_InGame not found"); return; }
            var oldHud = inGame.GetComponent<PRHud>();
            if (oldHud) Object.DestroyImmediate(oldHud);
            var safe = inGame.transform.Find("SafeArea");
            foreach (var n in AddedUi)
            {
                var t1 = safe.Find(n); if (t1) Object.DestroyImmediate(t1.gameObject);
                var t2 = inGame.transform.Find(n); if (t2) Object.DestroyImmediate(t2.gameObject);
            }

            // FL level playback off (kept in the scene, inactive), background stays
            var lvl = GameObject.Find("Level_1");
            if (lvl)
            {
                var bg = lvl.transform.Find("Segment_P_1/Root/Background");
                if (bg) { bg.SetParent(null, true); bg.name = "Background"; bg.SetSiblingIndex(lvl.transform.GetSiblingIndex()); }
                lvl.SetActive(false);
            }
            var tut = GameObject.Find("Gui_UIManager/Tutorial");
            if (tut) tut.SetActive(false);
            var flHud = inGame.GetComponent<FLHud>();
            if (flHud) { flHud.driveLevel = false; flHud.level = null; EditorUtility.SetDirty(flHud); }
            var vfx = Object.FindFirstObjectByType<FLVfxAudio>();
            if (vfx) { vfx.level = null; EditorUtility.SetDirty(vfx); }
            var res = Object.FindFirstObjectByType<FLLevelResult>(FindObjectsInactive.Include);
            if (res) { res.level = null; EditorUtility.SetDirty(res); }

            // HUD
            var levelName = safe.Find("SegmentsProgressBar/Level_Info/Level_Info_Root/LevelNameRoot/LevelName").GetComponent<TMP_Text>();
            var hud = inGame.AddComponent<PRHud>();
            hud.levelText = levelName;
            hud.stagesList = safe.Find("SegmentsProgressBar/Level_Info/Level_Info_Root/SegmentsRoot/StagesList");
            hud.undoButton = safe.Find("ResetButton").GetComponent<Button>();
            hud.homeButton = safe.Find("HomeButton").GetComponent<Button>();
            var font = levelName.font;

            // ref HUD (2026-12): level badge top-left (the game has no Home: GameFlowConfig.isUseHome = 0), timer top-centre,
            // undo top-right, one-line title under the timer; the customer frame starts at 11% of the screen.
            hud.homeButton.gameObject.SetActive(false);
            var segBar = safe.Find("SegmentsProgressBar") as RectTransform;
            if (segBar)
            {
                float w = segBar.rect.width;   // stretched in the FL HUD: keep its width as a fixed size
                segBar.anchorMin = segBar.anchorMax = new Vector2(0f, 1f); segBar.pivot = new Vector2(0f, 1f);
                segBar.sizeDelta = new Vector2(w > 10f ? w : 440f, segBar.sizeDelta.y);
                segBar.localScale = Vector3.one * 0.62f;
                segBar.anchoredPosition = new Vector2(30f, -40f);
                EditorUtility.SetDirty(segBar);
            }
            var timeSprite = AssetDatabase.LoadAssetAtPath<Sprite>(FLPaths.SpritesPR + "/UI/timer_badge.png");
            var timer = NewUI("PRTimer", safe, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(270f, 100f));
            var timg = timer.gameObject.AddComponent<Image>(); timg.sprite = timeSprite; timg.raycastTarget = false;
            var ttxt = NewText("Time", timer, font, 54f, new Color(0.24f, 0.16f, 0.45f));
            Stretch(ttxt.rectTransform, new Vector2(0.36f, 0.08f), new Vector2(0.97f, 0.92f));
            ttxt.text = "00:00";
            hud.timerText = ttxt;
            var title = NewText("PRTitle", safe, font, 40f, new Color(0.24f, 0.16f, 0.45f));
            var trt = title.rectTransform;
            trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 1f); trt.pivot = new Vector2(0.5f, 1f);
            trt.anchoredPosition = new Vector2(0f, -152f); trt.sizeDelta = new Vector2(760f, 56f);
            title.enableAutoSizing = true; title.fontSizeMin = 24f; title.fontSizeMax = 40f;
            title.text = "Tầng 1/1";
            hud.titleText = title;

            var panelSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            // FTUE card
            var card = NewUI("PRCard", inGame.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Stretch(card, Vector2.zero, Vector2.one);
            var cbg = card.gameObject.AddComponent<Image>(); cbg.color = new Color(0f, 0f, 0f, 0.55f);
            hud.cardButton = card.gameObject.AddComponent<Button>(); hud.cardButton.transition = Selectable.Transition.None;
            var cpanel = NewUI("Panel", card, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(900f, 420f));
            var cpi = cpanel.gameObject.AddComponent<Image>(); cpi.sprite = panelSprite; cpi.type = Image.Type.Sliced; cpi.color = new Color(1f, 0.97f, 0.88f); cpi.raycastTarget = false;
            var ctext = NewText("Text", cpanel, font, 64f, new Color(0.24f, 0.16f, 0.45f));
            Stretch(ctext.rectTransform, new Vector2(0.05f, 0.3f), new Vector2(0.95f, 0.95f));
            hud.cardText = ctext; hud.cardRoot = card.gameObject;
            var chint = NewText("Hint", cpanel, font, 36f, new Color(0.45f, 0.4f, 0.6f));
            Stretch(chint.rectTransform, new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.28f));
            chint.text = "Chạm để tiếp tục";
            // Oops
            var oops = NewUI("PROops", inGame.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 250f), new Vector2(1000f, 300f));
            var otext = NewText("Text", oops, font, 140f, new Color(0.95f, 0.2f, 0.2f));
            Stretch(otext.rectTransform, Vector2.zero, Vector2.one);
            otext.outlineWidth = 0.2f; otext.outlineColor = Color.white;
            otext.text = "Oops!";
            hud.oopsRoot = oops.gameObject; hud.oopsText = otext;
            // floor clear
            var clr = NewUI("PRClear", inGame.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 200f), new Vector2(820f, 250f));
            var clrImg = clr.gameObject.AddComponent<Image>(); clrImg.sprite = panelSprite; clrImg.type = Image.Type.Sliced; clrImg.color = new Color(1f, 0.97f, 0.88f, 0.96f); clrImg.raycastTarget = false;
            var clrText = NewText("Text", clr, font, 72f, new Color(0.15f, 0.55f, 0.2f));
            Stretch(clrText.rectTransform, new Vector2(0.04f, 0.4f), new Vector2(0.96f, 0.95f));
            var barBg = NewUI("BarBg", clr, new Vector2(0.5f, 0f), new Vector2(0f, 45f), new Vector2(700f, 44f));
            var bbi = barBg.gameObject.AddComponent<Image>(); bbi.sprite = panelSprite; bbi.type = Image.Type.Sliced; bbi.color = new Color(0.8f, 0.78f, 0.9f); bbi.raycastTarget = false;
            var bar = NewUI("Fill", barBg, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Stretch(bar, new Vector2(0.01f, 0.1f), new Vector2(0.99f, 0.9f));
            var fill = bar.gameObject.AddComponent<Image>(); fill.color = new Color(0.3f, 0.8f, 0.3f); fill.raycastTarget = false;
            fill.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.fillAmount = 0f;
            hud.clearRoot = clr.gameObject; hud.clearText = clrText; hud.clearFill = fill;
            // time out
            var lose = NewUI("PRLose", inGame.transform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Stretch(lose, Vector2.zero, Vector2.one);
            var lbg = lose.gameObject.AddComponent<Image>(); lbg.color = new Color(0f, 0f, 0f, 0.6f);
            var lpanel = NewUI("Panel", lose, new Vector2(0.5f, 0.5f), new Vector2(0f, 100f), new Vector2(860f, 560f));
            var lpi = lpanel.gameObject.AddComponent<Image>(); lpi.sprite = panelSprite; lpi.type = Image.Type.Sliced; lpi.color = new Color(1f, 0.97f, 0.88f);
            var ltext = NewText("Text", lpanel, font, 90f, new Color(0.85f, 0.25f, 0.25f));
            Stretch(ltext.rectTransform, new Vector2(0.05f, 0.5f), new Vector2(0.95f, 0.95f));
            ltext.text = "Hết giờ!";
            var retry = Object.Instantiate(hud.undoButton.gameObject, lpanel);
            retry.name = "RetryButton";
            var rrt = (RectTransform)retry.transform;
            rrt.anchorMin = rrt.anchorMax = new Vector2(0.5f, 0.25f); rrt.pivot = new Vector2(0.5f, 0.5f); rrt.anchoredPosition = Vector2.zero;
            hud.retryButton = retry.GetComponent<Button>();
            hud.loseRoot = lose.gameObject;
            card.SetAsLastSibling(); lose.SetAsLastSibling();

            // runtime
            var root = new GameObject("PlumberRush");
            var ctrl = root.AddComponent<PRGameController>();
            var boardGo = new GameObject("Board");
            boardGo.transform.SetParent(root.transform, false);
            var board = boardGo.AddComponent<PRBoardView>();
            board.elementLibrary = AssetDatabase.LoadAssetAtPath<PRElementLibrary>(FLPaths.DataPR + "/PRElementLibrary.asset");
            board.liquidLibrary = AssetDatabase.LoadAssetAtPath<PRLiquidLibrary>(FLPaths.DataPR + "/PRLiquidLibrary.asset");
            board.hoseGreenPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HoseGreen);
            board.hosePurplePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HosePurple);
            board.socketHighlightPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FLPaths.PrefabsPR + "/Parts/Hose/part_socket_highlight.prefab");
            board.plumberPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FLPaths.PrefabsPR + "/Parts/Character/part_plumber.prefab");
            board.floorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FLPaths.PrefabsPR + "/Parts/Floor/part_floor.prefab");
            board.cam = Camera.main;
            ctrl.board = board;
            ctrl.hud = hud;
            ctrl.result = res;
            ctrl.oopsFxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FLPaths.PrefabsPR + "/FX/fx_oops.prefab");
            var input = root.AddComponent<PRInput>();
            input.controller = ctrl; input.cam = Camera.main;
            var auto = root.AddComponent<PRAutoplay>();
            auto.controller = ctrl; auto.input = input;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[PR] installed into " + FLPaths.GamePlayScene);
        }

        static RectTransform NewUI(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, anchor.y >= 1f ? 1f : 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = min; rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
        }

        static TextMeshProUGUI NewText(string name, Transform parent, TMP_FontAsset font, float size, Color c)
        {
            var rt = NewUI(name, parent, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400f, 100f));
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font) t.font = font;
            t.fontSize = size;
            t.enableAutoSizing = true; t.fontSizeMin = size * 0.45f; t.fontSizeMax = size;
            t.color = c;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            return t;
        }

        // ------------------------------------------------------------------ hose prefabs

        public static void BuildHosePrefabs()
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(HoseSrc);
            if (!src) { Debug.LogError("[PR] missing " + HoseSrc); return; }
            var srcHose = src.GetComponent<FLCorrugatedHose>();
            var purple = AssetDatabase.LoadAssetAtPath<Material>(PurpleMat);
            if (!purple)
            {
                purple = new Material(srcHose.material2D) { name = "Hose2D_PR_Purple" };
                AssetDatabase.CreateAsset(purple, PurpleMat);
            }
            var x1 = AssetDatabase.LoadAssetAtPath<Texture2D>(FLPaths.SpritesPR + "/Hose/hose_purple.png");
            if (x1 && purple.HasProperty("_SkinTex")) purple.SetTexture("_SkinTex", x1);
            if (purple.HasProperty("_SkinOn")) purple.SetFloat("_SkinOn", 1f);
            purple.SetColor("_OutlineColor", new Color(0.27f, 0.14f, 0.45f));
            purple.SetColor("_Color1", new Color(0.42f, 0.24f, 0.72f));
            purple.SetColor("_Color2", new Color(0.72f, 0.55f, 0.98f));
            EditorUtility.SetDirty(purple);
            var o3 = AssetDatabase.LoadAssetAtPath<Sprite>(FLPaths.SpritesPR + "/Hose/plug_purple.png");
            MakeHose(src, HoseGreen, null, null);
            MakeHose(src, HosePurple, purple, o3);
            AssetDatabase.SaveAssets();
        }

        static void MakeHose(GameObject src, string path, Material mat, Sprite plug)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            try
            {
                var h = inst.GetComponent<FLCorrugatedHose>();
                h.pipe = null;
                foreach (var c in inst.GetComponents<FLPipe>()) Object.DestroyImmediate(c);
                foreach (var c in inst.GetComponents<FlowLegend.LevelDesign.FLPieceNodes>()) Object.DestroyImmediate(c);
                if (mat) h.material2D = mat;
                if (plug && h.movableConnectorMesh is SpriteRenderer msr) msr.sprite = plug;
                inst.name = Path.GetFileNameWithoutExtension(path);
                PrefabUtility.SaveAsPrefabAsset(inst, path);
            }
            finally { Object.DestroyImmediate(inst); }
        }

        // ------------------------------------------------------------------ debug menus

        [MenuItem("FlowLegend/Plumber Rush/Autoplay All (levels 1-30)")]
        public static void AutoplayAll() => RunRequest("all");

        [MenuItem("FlowLegend/Plumber Rush/Clearance Check (levels 1-30)")]
        public static void ClearanceCheck() => RunRequest("clearance");

        [MenuItem("FlowLegend/Plumber Rush/Overlap Check - all states (levels 1-30)")]
        public static void OverlapCheck() => RunRequest("overlap");

        [MenuItem("FlowLegend/Plumber Rush/Input Probe (levels 1, 5)")]
        public static void InputProbe() => RunRequest("input:1,5");

        static void RunRequest(string req)
        {
            PlayerPrefs.SetString(PRAutoplay.RequestKey, req);
            PlayerPrefs.Save();
            FlowLegendSceneSwitcher.Open(FLPaths.GamePlayScene, true);
        }

        [MenuItem("FlowLegend/Plumber Rush/Run Rules Tests (EditMode)")]
        public static void RunRulesTests()
        {
            var api = ScriptableObject.CreateInstance<UnityEditor.TestTools.TestRunner.Api.TestRunnerApi>();
            api.RegisterCallbacks(new TestCb());
            api.Execute(new UnityEditor.TestTools.TestRunner.Api.ExecutionSettings(new UnityEditor.TestTools.TestRunner.Api.Filter
            {
                testMode = UnityEditor.TestTools.TestRunner.Api.TestMode.EditMode,
                groupNames = new[] { "PRRulesTests", "PRLevelEditTests" }
            }));
        }

        class TestCb : UnityEditor.TestTools.TestRunner.Api.ICallbacks
        {
            public void RunStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor t) { }
            public void TestStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor t) { }
            public void TestFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor r) { }
            public void RunFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor r)
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("PRRulesTests: pass " + r.PassCount + ", fail " + r.FailCount + ", skip " + r.SkipCount);
                Walk(r, sb);
                File.WriteAllText("Temp/PR_RulesTests.txt", sb.ToString());
                Debug.Log(sb.ToString());
            }

            static void Walk(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor r, System.Text.StringBuilder sb)
            {
                if (!r.HasChildren) { sb.AppendLine(r.TestStatus + "  " + r.Test.Name + (string.IsNullOrEmpty(r.Message) ? "" : "  " + r.Message)); return; }
                foreach (var c in r.Children) Walk(c, sb);
            }
        }
    }
}
#endif
