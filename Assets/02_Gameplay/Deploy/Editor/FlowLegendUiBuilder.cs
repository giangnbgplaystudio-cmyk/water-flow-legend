using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem.UI;
using UnityEngine.EventSystems;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace FlowLegend.EditorTools
{
    /// <summary>
    /// Rebuilds the original UGUI screens (Docs/FlowLegendReference/exported/unity/ui/*.json, made by tools/pack_ui_for_unity.py)
    /// with exact RectTransforms, sprites (border/ppu/pivot), TMP text settings, layout groups and DynamicElement tweens.
    /// Canvas setup RECOVERED from Gui_UIManager: Screen Space Camera, plane 200, CanvasScaler 1242x2208 Expand,
    /// UI camera ortho 11.04, depth 3, clear Depth, culling mask UI.
    /// </summary>
    public static class FlowLegendUiBuilder
    {
        const string UiJsonDir = "Docs/FlowLegendReference/exported/unity/ui";
        const string SpriteSrc = "Docs/FlowLegendReference/exported/sprites";
        const string SpriteDir = "Assets/02_Gameplay/Res/Sprites/FlowLegend/UI";
        const string FontPath = "Assets/02_Gameplay/Res/Fonts/FlowLegend/NotoSans-Bold.ttf";
        const string FontAssetPath = "Assets/02_Gameplay/Res/Fonts/FlowLegend/NotoSans-Bold Merged SDF.asset";

        [Serializable] public class LG { public int[] padding; public int align; public float spacing; public bool expandW, expandH, ctrlW, ctrlH, scaleW, scaleH, reverse; }
        [Serializable] public class AnimData { public string type, join, ease, target; public float delay, duration, f; public bool inverted; public float[] v, c, curve; }
        [Serializable] public class Node
        {
            public string name; public int parent; public bool active; public int layer;
            public float[] anchorMin, anchorMax, anchoredPosition, sizeDelta, pivot, rot, scale; public float posZ;
            public bool hasImage, hasText, hasHLG, hasVLG, hasCSF, hasLE, hasCG, hasButton, hasCanvas;
            public string imgSprite; public float[] imgColor; public int imgType, imgFillMethod, imgFillOrigin; public bool imgPreserve, imgFillCenter, imgFillClockwise, imgRaycast, imgEnabled; public float imgFillAmount, imgPPUM;
            public string txt; public float[] txtColor, txtMargin; public float txtSize, txtMin, txtMax, txtCharSpacing, txtLineSpacing; public bool txtAuto, txtWrap, txtRaycast, txtEnabled; public int txtStyle, txtAlignH, txtAlignV;
            public LG lgH, lgV; public int csfH, csfV; public float[] le; public bool leIgnore; public int lePriority;
            public float cgAlpha; public bool cgInteractable, cgBlocks, cgIgnoreParent;
            public float[] btnColors; public float btnFade; public bool btnInteractable;
            public bool cvOverride; public int cvOrder;
            public AnimData[] anims; public float animStartDelay;
        }
        [Serializable] public class SpriteMeta { public string png, name; public float[] border, pivot; public float ppu; }
        [Serializable] public class Screen { public string name; public Node[] nodes; public SpriteMeta[] sprites; }

        static string Root => Path.GetDirectoryName(Application.dataPath);

        public static Screen LoadScreen(string name) =>
            JsonUtility.FromJson<Screen>(File.ReadAllText(Path.Combine(Root, UiJsonDir, name + ".json")));

        // ---------------- canvas root (Gui_UIManager) ----------------
        public static Canvas BuildUiRoot(out Camera uiCam)
        {
            var camGo = new GameObject("UICamera");
            uiCam = camGo.AddComponent<Camera>();
            uiCam.orthographic = true; uiCam.orthographicSize = 11.04f; uiCam.depth = 3;
            uiCam.clearFlags = CameraClearFlags.Depth; uiCam.cullingMask = 1 << 5;
            uiCam.nearClipPlane = 0.3f; uiCam.farClipPlane = 1000f;
            camGo.transform.position = new Vector3(0, 0, -1000);   // away from the level geometry
            var rootGo = new GameObject("Gui_UIManager", typeof(RectTransform));
            rootGo.layer = 5;
            var canvas = rootGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = uiCam; canvas.planeDistance = 200f;
            var scaler = rootGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1242, 2208);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100;
            rootGo.AddComponent<GraphicRaycaster>();
            if (!UnityEngine.Object.FindFirstObjectByType<EventSystem>())
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            return canvas;
        }

        // ---------------- assets ----------------
        static Dictionary<string, Sprite> ImportSprites(Screen s)
        {
            Directory.CreateDirectory(Path.Combine(Root, SpriteDir));
            var map = new Dictionary<string, Sprite>();
            foreach (var m in s.sprites)
            {
                string dst = $"{SpriteDir}/{m.png}";
                string src = Path.Combine(Root, SpriteSrc, m.png);
                if (!File.Exists(src)) { Debug.LogWarning("[FL UI] missing sprite " + m.png); continue; }
                if (!File.Exists(Path.Combine(Root, dst))) File.Copy(src, Path.Combine(Root, dst));
                AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport);
                var imp = (TextureImporter)AssetImporter.GetAtPath(dst);
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.spritePixelsPerUnit = m.ppu;
                imp.spriteBorder = new Vector4(m.border[0], m.border[1], m.border[2], m.border[3]);
                var st = new TextureImporterSettings(); imp.ReadTextureSettings(st);
                st.spriteAlignment = (int)SpriteAlignment.Custom; st.spritePivot = new Vector2(m.pivot[0], m.pivot[1]);
                st.spriteMeshType = SpriteMeshType.FullRect;
                imp.SetTextureSettings(st);
                imp.mipmapEnabled = false; imp.alphaIsTransparency = true;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
                map[m.png] = AssetDatabase.LoadAssetAtPath<Sprite>(dst);
            }
            return map;
        }

        /// <summary>NotoSans-Bold Merged SDF: point size 66, padding 5, SDFAA, 2048x2048 (RECOVERED face/atlas settings).</summary>
        public static TMP_FontAsset FontAsset()
        {
            var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            if (fa) return fa;
            var font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            fa = TMP_FontAsset.CreateFontAsset(font, 66, 5, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            fa.name = "NotoSans-Bold Merged SDF";
            AssetDatabase.CreateAsset(fa, FontAssetPath);
            fa.atlasTexture.name = fa.name + " Atlas"; AssetDatabase.AddObjectToAsset(fa.atlasTexture, fa);
            fa.material.name = fa.name + " Material"; AssetDatabase.AddObjectToAsset(fa.material, fa);
            AssetDatabase.SaveAssets();
            return fa;
        }

        static Color C4(float[] a, int i) => new Color(a[i * 4], a[i * 4 + 1], a[i * 4 + 2], a[i * 4 + 3]);
        static Color C(float[] a) => a == null || a.Length < 4 ? Color.white : new Color(a[0], a[1], a[2], a[3]);

        // ---------------- hierarchy ----------------
        public static GameObject[] Build(Screen s, Transform parent)
        {
            var sprites = ImportSprites(s);
            var font = FontAsset();
            var gos = new GameObject[s.nodes.Length];
            for (int i = 0; i < s.nodes.Length; i++)
            {
                var n = s.nodes[i];
                var go = new GameObject(n.name, typeof(RectTransform)) { layer = 5 };
                gos[i] = go;
                var rt = (RectTransform)go.transform;
                rt.SetParent(n.parent >= 0 ? gos[n.parent].transform : parent, false);
                rt.anchorMin = new Vector2(n.anchorMin[0], n.anchorMin[1]); rt.anchorMax = new Vector2(n.anchorMax[0], n.anchorMax[1]);
                rt.pivot = new Vector2(n.pivot[0], n.pivot[1]);
                rt.sizeDelta = new Vector2(n.sizeDelta[0], n.sizeDelta[1]);
                rt.anchoredPosition3D = new Vector3(n.anchoredPosition[0], n.anchoredPosition[1], n.posZ);
                rt.localRotation = new Quaternion(n.rot[0], n.rot[1], n.rot[2], n.rot[3]);
                rt.localScale = new Vector3(n.scale[0], n.scale[1], n.scale[2]);

                if (n.hasCanvas && n.parent >= 0) { var cv = go.AddComponent<Canvas>(); cv.overrideSorting = n.cvOverride; cv.sortingOrder = n.cvOrder; go.AddComponent<GraphicRaycaster>(); }
                if (n.hasImage)
                {
                    var img = go.AddComponent<Image>();
                    img.sprite = !string.IsNullOrEmpty(n.imgSprite) && sprites.TryGetValue(n.imgSprite, out var sp) ? sp : null;
                    img.color = C(n.imgColor); img.type = (Image.Type)n.imgType; img.preserveAspect = n.imgPreserve;
                    img.fillCenter = n.imgFillCenter; img.fillMethod = (Image.FillMethod)n.imgFillMethod; img.fillAmount = n.imgFillAmount;
                    img.fillClockwise = n.imgFillClockwise; img.fillOrigin = n.imgFillOrigin; img.pixelsPerUnitMultiplier = n.imgPPUM;
                    img.raycastTarget = n.imgRaycast; img.enabled = n.imgEnabled;
                }
                else if (n.hasText)
                {
                    var t = go.AddComponent<TextMeshProUGUI>();
                    t.font = font; t.text = n.txt; t.color = C(n.txtColor);
                    t.enableAutoSizing = n.txtAuto; t.fontSizeMin = n.txtMin; t.fontSizeMax = n.txtMax; t.fontSize = n.txtSize;
                    t.fontStyle = (FontStyles)n.txtStyle;
                    t.horizontalAlignment = (HorizontalAlignmentOptions)(1 << n.txtAlignH);
                    t.verticalAlignment = (VerticalAlignmentOptions)(0x100 << n.txtAlignV);
                    t.characterSpacing = n.txtCharSpacing; t.lineSpacing = n.txtLineSpacing;
                    t.textWrappingMode = n.txtWrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
                    if (n.txtMargin != null && n.txtMargin.Length == 4) t.margin = new Vector4(n.txtMargin[0], n.txtMargin[1], n.txtMargin[2], n.txtMargin[3]);
                    t.raycastTarget = n.txtRaycast; t.enabled = n.txtEnabled;
                }
                if (n.hasHLG) Layout(go.AddComponent<HorizontalLayoutGroup>(), n.lgH);
                if (n.hasVLG) Layout(go.AddComponent<VerticalLayoutGroup>(), n.lgV);
                if (n.hasCSF) { var f = go.AddComponent<ContentSizeFitter>(); f.horizontalFit = (ContentSizeFitter.FitMode)n.csfH; f.verticalFit = (ContentSizeFitter.FitMode)n.csfV; }
                if (n.hasLE)
                {
                    var le = go.AddComponent<LayoutElement>();
                    le.ignoreLayout = n.leIgnore; le.layoutPriority = n.lePriority;
                    le.minWidth = n.le[0]; le.minHeight = n.le[1]; le.preferredWidth = n.le[2]; le.preferredHeight = n.le[3]; le.flexibleWidth = n.le[4]; le.flexibleHeight = n.le[5];
                }
                if (n.hasCG) { var cg = go.AddComponent<CanvasGroup>(); cg.alpha = n.cgAlpha; cg.interactable = n.cgInteractable; cg.blocksRaycasts = n.cgBlocks; cg.ignoreParentGroups = n.cgIgnoreParent; }
                if (n.hasButton)
                {
                    var b = go.AddComponent<Button>();
                    var cb = b.colors;
                    if (n.btnColors != null && n.btnColors.Length == 20)
                    { cb.normalColor = C4(n.btnColors, 0); cb.highlightedColor = C4(n.btnColors, 1); cb.pressedColor = C4(n.btnColors, 2); cb.selectedColor = C4(n.btnColors, 3); cb.disabledColor = C4(n.btnColors, 4); }
                    cb.fadeDuration = n.btnFade; b.colors = cb; b.interactable = n.btnInteractable;
                    b.targetGraphic = go.GetComponent<Graphic>();
                }
                if (n.anims != null && n.anims.Length > 0)
                {
                    var de = go.AddComponent<FLDynamicElement>();
                    de.startDelay = n.animStartDelay;
                    de.anims = Array.ConvertAll(n.anims, a => new FLDynamicElement.Anim
                    {
                        type = a.type, delay = a.delay, duration = a.duration, ease = a.ease, inverted = a.inverted, f = a.f,
                        v = a.v != null && a.v.Length >= 3 ? new Vector3(a.v[0], a.v[1], a.v[2]) : Vector3.zero,
                        curve = Curve(a.curve)
                    });
                }
            }
            for (int i = 0; i < s.nodes.Length; i++) gos[i].SetActive(s.nodes[i].active);
            return gos;
        }

        static AnimationCurve Curve(float[] k)
        {
            if (k == null || k.Length < 4) return null;
            var keys = new Keyframe[k.Length / 4];
            for (int i = 0; i < keys.Length; i++) keys[i] = new Keyframe(k[i * 4], k[i * 4 + 1], k[i * 4 + 2], k[i * 4 + 3]);
            return new AnimationCurve(keys);
        }

        static void Layout(HorizontalOrVerticalLayoutGroup g, LG d)
        {
            if (d == null) return;
            g.padding = new RectOffset(d.padding[0], d.padding[1], d.padding[2], d.padding[3]);
            g.childAlignment = (TextAnchor)d.align; g.spacing = d.spacing;
            g.childForceExpandWidth = d.expandW; g.childForceExpandHeight = d.expandH;
            g.childControlWidth = d.ctrlW; g.childControlHeight = d.ctrlH;
            g.childScaleWidth = d.scaleW; g.childScaleHeight = d.scaleH; g.reverseArrangement = d.reverse;
        }

        public static GameObject Find(GameObject[] gos, Screen s, string name, int after = 0)
        {
            for (int i = after; i < gos.Length; i++) if (s.nodes[i].name == name) return gos[i];
            return null;
        }

        /// <summary>Builds Gui_Screens_InGame under a new UI root and wires FLHud to the level.</summary>
        public static FLHud BuildInGameHud(FLLevel level, AudioSource sfx)
        {
            var canvas = BuildUiRoot(out _);
            var s = LoadScreen("gui_screens_ingame");
            var gos = Build(s, canvas.transform);
            var hud = gos[0].AddComponent<FLHud>();
            hud.level = level;
            hud.levelText = Find(gos, s, "LevelName").GetComponent<TMP_Text>();
            var items = new List<FLHud.StageItem>();
            for (int i = 0; i < s.nodes.Length; i++)
                if (s.nodes[i].name.StartsWith("Gui_Common_Stage_Item"))
                    items.Add(new FLHud.StageItem { empty = Find(gos, s, "ImageEmpty", i), filled = Find(gos, s, "ImageFilled", i) });
            hud.stages = items.ToArray();
            hud.homeButton = Find(gos, s, "HomeButton").GetComponent<Button>();
            hud.resetButton = Find(gos, s, "ResetButton").GetComponent<Button>();
            var cheat = Find(gos, s, "Cheat_Next_Button"); if (cheat) cheat.SetActive(false);   // debug button, not shipped visibly
            int sr = Array.FindIndex(s.nodes, n => n.name == "Gui_Screens_InGame_SegmentResult");
            hud.segmentResult = gos[sr];
            hud.resultBackground = Find(gos, s, "Background", sr);
            hud.waterWinLabel = Find(gos, s, "ImageBubbleWin", sr);
            hud.winButtons = Find(gos, s, "Win", sr);
            hud.loseButtons = Find(gos, s, "Lose", sr);
            hud.continueButton = Find(gos, s, "ContinueButton", sr).GetComponent<Button>();
            // LocalizeStringEvent texts: the prefab holds the Russian source string; English build shows CONTINUE (capture L1_d).
            Find(gos, s, "ContinueText", sr).GetComponent<TMP_Text>().text = "CONTINUE";
            // capture L1_d: no stars on the segment PERFECT card (StarsHandler is used by the level result)
            Find(gos, s, "Stars", sr).SetActive(false);
            hud.roomWindow = Find(gos, s, "WindowRootSmall", sr);     // Back (white card) + ResultWater drips
            hud.roomMask = (RectTransform)Find(gos, s, "MaskSmall", sr).transform;   // 505x670 cut for the SegmentCamera view
            // ESTIMATED (capture L1_a): SegmentsProgressBar lays the stage items out at runtime to the right of the LEVEL text
            var stages = (RectTransform)Find(gos, s, "StagesList").transform;
            stages.anchoredPosition += new Vector2(126f, 0f);
            hud.sfx = sfx;
            return hud;
        }
    }
}
