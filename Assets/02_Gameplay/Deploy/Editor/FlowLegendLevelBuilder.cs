using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FlowLegend.EditorTools
{
    /// <summary>
    /// Rebuilds Flow Legends level segments 1:1 from the APK extraction
    /// (Docs/FlowLegendReference/exported/unity, produced by Docs/FlowLegendReference/tools/pack_for_unity.py).
    /// Textures keep original filter/wrap/mip settings, meshes keep every channel (normal, colour, uv0..uv4, submeshes),
    /// materials keep original shader names / property values / render queues / keywords, hierarchy keeps exact TRS.
    /// </summary>
    public static class FlowLegendLevelBuilder
    {
        const string ExportDir = "Docs/FlowLegendReference/exported";
        const string ResRoot = "Assets/02_Gameplay/Res";
        const string TexDir = ResRoot + "/Textures/FlowLegend";
        const string MeshDir = ResRoot + "/Models/FlowLegend";
        const string MatDir = ResRoot + "/Materials/FlowLegend";
        const string AudioDir = ResRoot + "/Audio/FlowLegend";
        const string ScenePath = ResRoot + "/Scenes/GamePlay.unity";
        const int ConnectedAtlasPid = 901;

        // ---------- JsonUtility data ----------
        [Serializable] class TexProp { public string name; public int tex; public float sx, sy, ox, oy; }
        [Serializable] class ColProp { public string name; public float r, g, b, a; }
        [Serializable] class FProp { public string name; public float v; }
        [Serializable] class IProp { public string name; public int v; }
        [Serializable] class MatData { public int pid; public string name, shader; public int queue; public string[] keywords; public TexProp[] tex; public ColProp[] colors; public FProp[] floats; public IProp[] ints; }
        [Serializable] class TexData { public int pid; public string name, png; public int filter, wrapU, wrapV, mips, colorSpace, aniso; }
        [Serializable] class WaveData { public int pid, gradientTex; public float speed, frequency; }
        [Serializable] class AssetsData { public MatData[] materials; public TexData[] textures; public WaveData[] waves; }
        [Serializable] class NodeData { public string name; public int parent; public bool active; public int layer; public float[] pos, rot, scale; public string mesh; public bool hasRenderer, rendererEnabled; public int[] mats; public string[] scripts; }
        [Serializable] class MaskData { public int[] connectorNodes; public int maskTex; public string effect; }
        [Serializable] class PipeData { public int node; public bool isHose; public float pipeLength; public int liquidConverter; public int[] connectionNodes; public MaskData[] masks; public int waveSettings; }
        [Serializable] class HoseData { public int node; public float minDragDistance, maxDragDistance, minOffsetFromStart; public bool isLengthDynamic; public float dynamicLengthMultiplier; public int meshSegmentsCount, firstPoint, firstDirection, lastPoint, lastDirection, nodesCount; public float stepLength, inertiaCoeff, largeRadius, smallRadius, realToAverageLerpCoeff, blowLerpCoeff, maxStartDirectionOffset; public int splinePrecission, material; }
        [Serializable] class ConnData { public int node; public bool isPipeConnector, isMovable; }
        [Serializable] class MoveData { public int node; public float returnTime, boundAngle; }
        [Serializable] class SegData { public string name; public NodeData[] nodes; public PipeData[] pipes; public HoseData[] hoses; public ConnData[] connectors; public MoveData[] movement; public int[] finalConnectorNodes, cameraBoundsNodes, firstConnectorNodes; public int orthoSizeMode, tutorialTextNode, startLiquidType; public float cameraOrthosize, menuCameraOrthosizeOffset; }
        [Serializable] class ThemeObj { public int node, type; public bool isNoMaterial; }
        [Serializable] class ThemeObjects { public ThemeObj[] objects; }
        [Serializable] class SubData { public int[] idx; }
        [Serializable] class MeshData { public string name; public int pid; public float[] pos, normal, color, uv0, uv1, uv2, uv3, uv4; public SubData[] subs; }

        static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
        static T Load<T>(string rel) => JsonUtility.FromJson<T>(File.ReadAllText(Path.Combine(ProjectRoot, ExportDir, rel)));

        // Data_Levels: Level1 (Bathroom_1) = Segment_P_1, Segment_P_2, Segment_P_3 (RECOVERED)
        static readonly string[] Level1 = { "segment_p_1", "segment_p_2", "segment_p_3" };

        [MenuItem("FlowLegend/Rebuild Level 1 Scene (Segment_P_1..P_3)")]
        public static void BuildDefault() => BuildScene(Level1);

        public static string BuildScene(params string[] segments)
        {
            var log = new List<string>();
            var assets = Load<AssetsData>("unity/assets.json");
            foreach (var d in new[] { TexDir, MeshDir, MatDir }) Directory.CreateDirectory(Path.Combine(ProjectRoot, d));

            // Data_Hose.atlassForConnected (RECOVERED pid 901) is not referenced by any segment material: import it with the
            // same importer settings as the other 128px palette atlases (Plumber_Atlas / Atlas_theme_1: point, clamp, sRGB).
            var extra = new List<TexData>(assets.textures)
            {
                new TexData { pid = ConnectedAtlasPid, name = "Atlas_connected", png = "Atlas_connected__901.png", filter = 0, wrapU = 1, wrapV = 1, mips = 1, colorSpace = 1, aniso = 1 }
            };
            assets.textures = extra.ToArray();
            var tex = ImportTextures(assets, log);
            var mats = BuildMaterials(assets, tex, log);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = BuildCamera();
            BuildLight();
            var audioGo = new GameObject("Audio");
            var sfx = audioGo.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            var vfx = BuildVfxAudio(cam, sfx);
            var levelGo = new GameObject("Level_1");
            var flLevel = levelGo.AddComponent<FLLevel>();
            var segs = new List<FLLevelSegment>();
            foreach (var name in segments)
            {
                var seg = Load<SegData>($"unity/segments/{name}.json");
                var meshes = BuildMeshes(seg, log);
                var root = BuildSegment(seg, assets, tex, mats, meshes, log, out var level);
                root.transform.SetParent(levelGo.transform, false);
                level.targetCamera = cam;
                level.sfx = sfx;
                // hose sounds are played by FLVfxAudio (RECOVERED sound keys; popmp_* are pump-level sounds)
                level.connectGood = null;
                level.connectBad = null;
                level.hoseGrab = null;
                level.winClip = null;   // FLHud plays WinBells06 with the segment card
                FlowLegendCharacterBuilder.Spawn(level, sfx);
                segs.Add(level);
                log.Add($"{seg.name}: nodes={seg.nodes.Length} pipes={seg.pipes.Length} hoses={seg.hoses.Length} meshes={meshes.Count}");
            }
            flLevel.segments = segs.ToArray();
            for (int i = 1; i < segs.Count; i++) segs[i].gameObject.SetActive(false);
            segs[0].FitCamera();
            cam.cullingMask &= ~(1 << 5);   // UI layer is rendered by the UICamera (Gui_UIManager)
            var hud = FlowLegendUiBuilder.BuildInGameHud(flLevel, sfx);
            hud.segmentWinClip = LoadClip("WinBells06");
            FlowLegendResultTutorialBuilder.BuildTutorial(hud.transform.parent, flLevel);
            FlowLegendResultTutorialBuilder.BuildLevelResult(hud.transform.parent, flLevel);
            vfx.level = flLevel;
            var uiCamGo = GameObject.Find("UICamera");
            if (uiCamGo) vfx.uiCamera = uiCamGo.GetComponent<Camera>();
            vfx.uiReferenceHeight = 2208f;   // RECOVERED: Gui_UIManager CanvasScaler reference 1242x2208 (UI VFX authored in canvas px)
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            log.Insert(0, $"Built level ({segments.Length} segments) mats={mats.Count} tex={tex.Count}");
            var s = string.Join("\n", log);
            Debug.Log("[FlowLegendLevelBuilder] " + s);
            return s;
        }

        /// <summary>Renders the main camera at a portrait reference aspect (same 9:16 as the reference captures).</summary>
        public static string RenderPng(string path, int w = 540, int h = 960)
        {
            var cam = Camera.main;
            var seg = UnityEngine.Object.FindFirstObjectByType<FLLevelSegment>();
            var rt = new RenderTexture(w, h, 24);
            var cams = new List<Camera>(Camera.allCameras);
            cams.Sort((a, b) => a.depth.CompareTo(b.depth));
            foreach (var c in cams) { c.targetTexture = rt; c.aspect = (float)w / h; }
            if (seg) seg.FitCamera();
            Canvas.ForceUpdateCanvases();
            foreach (var c in cams) c.Render();
            RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            foreach (var c in cams) { c.targetTexture = null; c.ResetAspect(); }
            RenderTexture.active = null;
            UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(t);
            return path;
        }

        const string VfxDir = ResRoot + "/VFX/FlowLegend";

        static GameObject LoadVfx(string name)
        {
            foreach (var g in AssetDatabase.FindAssets(name + " t:Prefab", new[] { VfxDir }))
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                if (Path.GetFileNameWithoutExtension(p) == name) return AssetDatabase.LoadAssetAtPath<GameObject>(p);
            }
            Debug.LogWarning("[FlowLegendLevelBuilder] missing VFX prefab " + name);
            return null;
        }

        /// <summary>
        /// HoseParticleSystem x3 on each hose's VFX_Bubbles_Hose (reverse = false) and VFX_Bubbles_Hose_Reverse (reverse = true).
        /// Infos RECOVERED from the segment prefab (Docs/FlowLegendReference/VFX_AUDIO_HOSE.md "Hose particles"):
        /// bubble 10/0.25/0.4/0.5, scene1_balloon_POP_core 10/0.055/0.37/0.5, scene1_balloon_POP_core 10/0.07/0.3/0.45 + trail.
        /// </summary>
        static void AddHoseParticles(GameObject hose, List<string> log)
        {
            var bubble = AssetDatabase.LoadAssetAtPath<Sprite>(VfxDir + "/Sprites/bubble.asset");
            var core = AssetDatabase.LoadAssetAtPath<Sprite>(VfxDir + "/Sprites/scene1_balloon_POP_core.asset");
            var trailMat = AssetDatabase.LoadAssetAtPath<Material>(VfxDir + "/Materials/empty_alpha_blended.mat");
            if (!bubble || !core || !trailMat) log.Add("hose particle assets missing (bubble / scene1_balloon_POP_core / empty_alpha_blended)");
            int n = 0;
            foreach (var t in hose.GetComponentsInChildren<Transform>(true))
            {
                bool fwd = t.name == "VFX_Bubbles_Hose", rev = t.name == "VFX_Bubbles_Hose_Reverse";
                if (!fwd && !rev) continue;
                void Add(Sprite sp, float scale, float opacity, float radius, bool trail)
                {
                    var ps = t.gameObject.AddComponent<FLHoseParticleSystem>();
                    ps.particleSystemInfo = new FLHoseParticleSystem.Info
                    {
                        sprite = sp, rate = 10f, scale = scale, opacity = opacity, spawnRadius = radius,
                        haveTrail = trail, trailMaterial = trail ? trailMat : null, reverse = rev
                    };
                }
                Add(bubble, 0.25f, 0.4f, 0.5f, false);
                Add(core, 0.055f, 0.37f, 0.5f, false);
                Add(core, 0.07f, 0.3f, 0.45f, true);
                n++;
            }
            if (n != 2) log.Add($"{hose.name}: expected VFX_Bubbles_Hose + _Reverse, found {n}");
        }

        static AudioClip[] LoadClips(params string[] names)
        {
            var l = new List<AudioClip>();
            foreach (var n in names) { var c = LoadClip(n); if (c) l.Add(c); }
            return l.ToArray();
        }

        /// <summary>VFX + sound-event hub (mapping: Docs/FlowLegendReference/event_audio_map.csv, VFX_AUDIO_HOSE.md).</summary>
        static FLVfxAudio BuildVfxAudio(Camera cam, AudioSource sfx)
        {
            var go = new GameObject("VfxAudio");
            var v = go.AddComponent<FLVfxAudio>();
            v.vfxCamera = cam;
            v.sfx = sfx;
            v.showerWater = LoadVfx("VFX_Shower_Water");
            v.hoseLeakWater = LoadVfx("VFX_Hose_Water");
            v.pipeLeakWater = LoadVfx("VFX_Pipe_Water");
            v.finalBubbles = LoadVfx("VFX_Final_Bubbles");
            v.pipeConnectWater = LoadVfx("VFX_PipeConnect_Water");
            v.pipeConnectEmpty = LoadVfx("VFX_PipeConnect_Empty");
            v.liquidDropMaterial = LiquidDropMaterial();
            v.liquidFieldMaterial = LiquidMaterial(LiquidFieldMatPath, "FlowLegend/LiquidField");
            v.liquidCompositeMaterial = LiquidMaterial(LiquidCompositeMatPath, "Hidden/FlowLegend/LiquidComposite");
            if (v.liquidCompositeMaterial) v.liquidCompositeMaterial.SetFloat("_Threshold", 0.8f);   // MEASURED drop size, see shader
            v.connectPreview = LoadVfx("VFX_Connector_Preview_Connection");
            v.connectorStar = LoadVfx("VFX_ConnectorStar");
            v.valveConnection = LoadVfx("VFX_Valve_Connection");
            v.confettiSegment = LoadVfx("VFX_UI_Confetti_00");
            v.confettiLevel = LoadVfx("VFX_UI_Confetti_01");
            v.fiesta = LoadVfx("VFX_UI_Fiesta");
            v.liquidParticle = LoadVfx("VFX_Liquid_Particle");
            v.hoseDragLoop = LoadClip("gofra_loop");
            v.grabVoices = LoadClips("male_voice_small_reaction_gofra_take_02", "male_voice_small_reaction_gofra_take_03",
                "male_voice_small_reaction_gofra_take_04", "male_voice_small_reaction_gofra_take_05",
                "male_voice_small_reaction_gofra_take_06", "male_voice_small_reaction_gofra_take_07",
                "male_voice_small_reaction_gofra_take_08");
            v.hoseConnect = LoadClip("Pop");
            v.hoseCollision = LoadClip("gofra_collision");
            v.waterLoop = LoadClip("Water");
            v.shower = LoadClip("Shower");
            v.pipeFilled = LoadClips("tube_full_up_01", "tube_full_up_02", "tube_full_up_03", "tube_full_up_04", "tube_full_up_05");
            v.waterDrip = LoadClip("water_drip");
            v.valveClick = LoadClip("red_valve");
            v.segmentWin = LoadClip("WinBells06");
            v.segmentStars = LoadClips("Star01", "Star02", "Star03");
            v.confettiDrop = LoadClip("confetti_drop");
            v.popupConfetti = LoadClip("popup_confetti_result");
            v.perfect = LoadClip("popup_perfect");
            v.winMusic = LoadClip("music_win_result");
            v.fail = LoadClip("lose");
            v.buttonClick = LoadClip("Click01");
            return v;
        }

        const string LiquidDropMatPath = VfxDir + "/Materials/FL_LiquidDropCutout.mat";
        const string LiquidFieldMatPath = VfxDir + "/Materials/FL_LiquidField.mat";
        const string LiquidCompositeMatPath = VfxDir + "/Materials/FL_LiquidComposite.mat";

        /// <summary>Metaball pass materials (CameraLiquidRender port: field accumulation + threshold composite).</summary>
        static Material LiquidMaterial(string path, string shader)
        {
            var sh = Shader.Find(shader);
            if (!sh) { Debug.LogWarning("[FlowLegendLevelBuilder] shader missing: " + shader); return null; }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Threshold material for the LiquidSource drops (ESTIMATED stand-in for the metaball composite).</summary>
        static Material LiquidDropMaterial()
        {
            var sh = Shader.Find("FlowLegend/LiquidDropCutout");
            if (!sh) { Debug.LogWarning("[FlowLegendLevelBuilder] FlowLegend/LiquidDropCutout shader missing"); return null; }
            var m = AssetDatabase.LoadAssetAtPath<Material>(LiquidDropMatPath);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, LiquidDropMatPath); }
            m.shader = sh;
            // RECOVERED Data_Liquids liquidColors[Water] base / light
            m.SetColor("_Color", new Color(0f, 0.8865156f, 1f, 1f));
            m.SetColor("_ColorLight", new Color(0.5747152f, 0.990566f, 0.9724855f, 1f));
            EditorUtility.SetDirty(m);
            return m;
        }

        [Serializable] class ColData { public string path, name; public int layer, enabled, trigger; public float[] offset, size; }
        [Serializable] class ColList { public ColData[] colliders; }

        /// <summary>
        /// RECOVERED per segment from the ripped Resources/prefabs/segments/Segment_P_*.prefab BoxCollider2Ds
        /// (extracted to exported/unity/segments/segment_p_*_colliders.json, matched by hierarchy path):
        ///  Floor_Basement*/Root/Collider          layer 0 -> LiquidParticles land on the floor
        ///  Floor_Basement*/Root/Collider_Puddles  layer 8 -> VFX water_drops collide (collidesWith = layer 8), puddles sub-emitter
        ///  */Water_Collider*                      layer 0 -> drops bounce off pipes / rooms
        /// </summary>
        static int AddSegmentColliders(SegData seg, GameObject[] gos, List<string> log)
        {
            var src = Path.Combine(ProjectRoot, ExportDir, $"unity/segments/{seg.name.ToLowerInvariant()}_colliders.json");
            if (!File.Exists(src)) { log.Add("no collider table " + src); return 0; }
            var list = JsonUtility.FromJson<ColList>(File.ReadAllText(src));
            var byPath = new Dictionary<string, ColData>();
            foreach (var c in list.colliders) if (!byPath.ContainsKey(c.path)) byPath[c.path] = c;
            int n = 0;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < seg.nodes.Length; i++)
            {
                var nd = seg.nodes[i];
                if (nd.name != "Collider" && nd.name != "Collider_Puddles" && !nd.name.StartsWith("Water_Collider")) continue;
                sb.Clear();
                for (int k = i; k >= 0; k = seg.nodes[k].parent) sb.Insert(0, k == i ? seg.nodes[k].name : seg.nodes[k].name + "/");
                if (!byPath.TryGetValue(sb.ToString(), out var c)) continue;
                var go = gos[i];
                go.layer = c.layer;
                var bc = go.GetComponent<BoxCollider2D>();
                if (!bc) bc = go.AddComponent<BoxCollider2D>();
                bc.offset = new Vector2(c.offset[0], c.offset[1]);
                bc.size = new Vector2(c.size[0], c.size[1]);
                bc.isTrigger = c.trigger != 0;
                bc.enabled = c.enabled != 0;
                n++;
            }
            return n;
        }

        static AudioClip LoadClip(string name)
        {
            foreach (var g in AssetDatabase.FindAssets(name + " t:AudioClip", new[] { AudioDir }))
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                if (Path.GetFileNameWithoutExtension(p) == name) return AssetDatabase.LoadAssetAtPath<AudioClip>(p);
            }
            return null;
        }

        // ---------- textures ----------
        static Dictionary<int, Texture2D> ImportTextures(AssetsData a, List<string> log)
        {
            var map = new Dictionary<int, Texture2D>();
            foreach (var t in a.textures)
            {
                string src = Path.Combine(ProjectRoot, ExportDir, "textures", t.png);
                string dst = $"{TexDir}/{t.png}";
                if (!File.Exists(src)) { log.Add("missing texture " + t.png); continue; }
                if (!File.Exists(Path.Combine(ProjectRoot, dst))) File.Copy(src, Path.Combine(ProjectRoot, dst));
                AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport);
                var imp = (TextureImporter)AssetImporter.GetAtPath(dst);
                imp.textureType = TextureImporterType.Default;
                imp.npotScale = TextureImporterNPOTScale.None;
                imp.mipmapEnabled = t.mips > 1;
                imp.filterMode = (FilterMode)Mathf.Clamp(t.filter, 0, 2);
                imp.anisoLevel = t.aniso;
                imp.wrapModeU = (TextureWrapMode)t.wrapU;
                imp.wrapModeV = (TextureWrapMode)t.wrapV;
                imp.sRGBTexture = t.colorSpace == 1;
                imp.alphaIsTransparency = false;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.maxTextureSize = 4096;
                imp.SaveAndReimport();
                map[t.pid] = AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
            }
            return map;
        }

        // ---------- materials ----------
        static Dictionary<int, Material> BuildMaterials(AssetsData a, Dictionary<int, Texture2D> tex, List<string> log)
        {
            var map = new Dictionary<int, Material>();
            foreach (var m in a.materials)
            {
                var sh = Shader.Find(m.shader);
                if (!sh) { log.Add($"shader not ported: {m.shader} ({m.name})"); sh = Shader.Find("Unlit/Texture"); }
                string path = $"{MatDir}/{m.name}__{m.pid}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!mat) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
                mat.shader = sh;
                foreach (var tp in m.tex)
                {
                    if (!mat.HasProperty(tp.name)) continue;
                    mat.SetTexture(tp.name, tp.tex != 0 && tex.TryGetValue(tp.tex, out var t) ? t : null);
                    mat.SetTextureScale(tp.name, new Vector2(tp.sx, tp.sy));
                    mat.SetTextureOffset(tp.name, new Vector2(tp.ox, tp.oy));
                }
                foreach (var c in m.colors) if (mat.HasProperty(c.name)) mat.SetColor(c.name, new Color(c.r, c.g, c.b, c.a));
                foreach (var f in m.floats) if (mat.HasProperty(f.name)) mat.SetFloat(f.name, f.v);
                foreach (var i in m.ints) if (mat.HasProperty(i.name)) mat.SetInteger(i.name, i.v);
                mat.shaderKeywords = Array.Empty<string>();
                foreach (var k in m.keywords) mat.EnableKeyword(k);
                if (m.shader == "Playgendary/Stencil_Hole_Pipes") mat.SetInt("_StencilRef", 3);
                mat.renderQueue = m.queue;   // -1 = from shader, as in the original
                ApplyThemeToSharedMaterial(m.name, mat, log);
                EditorUtility.SetDirty(mat);
                map[m.pid] = mat;
            }
            return map;
        }

        const string NoiseTexPath = TexDir + "/Noise__sharedassets0_8.png";

        /// <summary>Shared-material parts of ThemeInfluencedObject (theme 1) + assets missing from the segment export.</summary>
        static void ApplyThemeToSharedMaterial(string name, Material mat, List<string> log)
        {
            if (name == "TubeMaterial")
            {
                // Hose (type 5) writes these onto the shared material (@0x111E4AC)
                mat.SetColor("_Color1", FLTheme.HoseColor);
                mat.SetColor("_Color2", FLTheme.HoseSecondColor);
                mat.SetColor("_OutlineColor", FLTheme.HoseOutlineColor);
                mat.SetColor("_ShadowColor", FLTheme.HoseShadowColor);
            }
            else if (name == "Tank_Water" && mat.HasProperty("_NoiseTex"))
            {
                // RECOVERED: Tank_Water._NoiseTex = "Noise" (sharedassets0.assets pid 8, 256², bilinear, repeat, no mips, sRGB)
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(NoiseTexPath);
                if (t) mat.SetTexture("_NoiseTex", t); else log.Add("missing " + NoiseTexPath);
            }
        }

        /// <summary>HoseConnectorTweener: a connected coupler renders with Data_Hose.atlassForConnected as _MainTex.</summary>
        static Material ConnectedVariant(Material src, Dictionary<int, Texture2D> tex)
        {
            string path = $"{MatDir}/{src.name}_Connected.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
            else m.CopyPropertiesFromMaterial(src);
            m.shader = src.shader; m.renderQueue = src.renderQueue;
            if (tex.TryGetValue(ConnectedAtlasPid, out var t)) m.SetTexture("_MainTex", t);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ---------- meshes ----------
        static Dictionary<string, Mesh> BuildMeshes(SegData seg, List<string> log)
        {
            var map = new Dictionary<string, Mesh>();
            foreach (var n in seg.nodes)
            {
                if (string.IsNullOrEmpty(n.mesh) || map.ContainsKey(n.mesh)) continue;
                string src = Path.Combine(ProjectRoot, ExportDir, "unity/meshes", n.mesh + ".json");
                if (!File.Exists(src)) { log.Add("missing mesh " + n.mesh); continue; }
                var d = JsonUtility.FromJson<MeshData>(File.ReadAllText(src));
                string path = $"{MeshDir}/{n.mesh}.asset";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                bool create = !mesh;
                if (create) mesh = new Mesh();
                mesh.Clear();
                mesh.name = d.name;
                int vc = d.pos.Length / 3;
                mesh.indexFormat = vc > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.SetVertices(V3(d.pos));
                // exported normal stream is xyz+pad (4 floats/vertex) for most meshes; the shaders inflate along these
                // UNnormalized normals (pipe girth, outline hulls), so copy them as-is
                if (d.normal != null && vc > 0 && d.normal.Length >= vc * 3)
                {
                    int st = d.normal.Length / vc;
                    var nl = new List<Vector3>(vc);
                    for (int i = 0; i < vc; i++) nl.Add(new Vector3(d.normal[i * st], d.normal[i * st + 1], d.normal[i * st + 2]));
                    mesh.SetNormals(nl);
                }
                if (d.color != null && d.color.Length == vc * 4) mesh.SetColors(C4(d.color));
                SetUV(mesh, 0, d.uv0, vc); SetUV(mesh, 1, d.uv1, vc); SetUV(mesh, 2, d.uv2, vc); SetUV(mesh, 3, d.uv3, vc); SetUV(mesh, 4, d.uv4, vc);
                mesh.subMeshCount = d.subs.Length;
                for (int i = 0; i < d.subs.Length; i++) mesh.SetTriangles(d.subs[i].idx, i, false);
                mesh.RecalculateBounds();
                if (create) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
                map[n.mesh] = mesh;
            }
            return map;
        }

        static List<Vector3> V3(float[] f) { var l = new List<Vector3>(f.Length / 3); for (int i = 0; i + 2 < f.Length; i += 3) l.Add(new Vector3(f[i], f[i + 1], f[i + 2])); return l; }
        static List<Color> C4(float[] f) { var l = new List<Color>(f.Length / 4); for (int i = 0; i + 3 < f.Length; i += 4) l.Add(new Color(f[i], f[i + 1], f[i + 2], f[i + 3])); return l; }
        static void SetUV(Mesh m, int ch, float[] f, int vc)
        {
            if (f == null || f.Length == 0) return;
            int dim = f.Length / vc;
            if (dim == 2) { var l = new List<Vector2>(vc); for (int i = 0; i < vc; i++) l.Add(new Vector2(f[i * 2], f[i * 2 + 1])); m.SetUVs(ch, l); }
            else if (dim == 3) { var l = new List<Vector3>(vc); for (int i = 0; i < vc; i++) l.Add(new Vector3(f[i * 3], f[i * 3 + 1], f[i * 3 + 2])); m.SetUVs(ch, l); }
            else if (dim == 4) { var l = new List<Vector4>(vc); for (int i = 0; i < vc; i++) l.Add(new Vector4(f[i * 4], f[i * 4 + 1], f[i * 4 + 2], f[i * 4 + 3])); m.SetUVs(ch, l); }
        }

        // ---------- scene objects (level0, RECOVERED) ----------
        static Camera BuildCamera()
        {
            var go = new GameObject("Camera_main") { tag = "MainCamera" };
            go.transform.position = new Vector3(0, 0, -20);
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true; cam.orthographicSize = 20f;
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 1000f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05098f, 0.87451f, 1f, 1f);
            cam.depth = 1;
            go.AddComponent<AudioListener>();
            return cam;
        }

        static void BuildLight()
        {
            var go = new GameObject("Directional Light");
            go.transform.SetPositionAndRotation(new Vector3(0, 50, 0), new Quaternion(0.2199739f, 0.2907716f, -0.2787007f, 0.8884759f));
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional; l.color = Color.white; l.intensity = 1f; l.shadows = LightShadows.None;
        }

        // ---------- segment hierarchy ----------
        static GameObject BuildSegment(SegData seg, AssetsData assets, Dictionary<int, Texture2D> tex, Dictionary<int, Material> mats,
                                       Dictionary<string, Mesh> meshes, List<string> log, out FLLevelSegment level)
        {
            var gos = new GameObject[seg.nodes.Length];
            for (int i = 0; i < seg.nodes.Length; i++)
            {
                var n = seg.nodes[i];
                var go = new GameObject(n.name);
                gos[i] = go;
                if (n.parent >= 0) go.transform.SetParent(gos[n.parent].transform, false);
                go.transform.localPosition = new Vector3(n.pos[0], n.pos[1], n.pos[2]);
                go.transform.localRotation = new Quaternion(n.rot[0], n.rot[1], n.rot[2], n.rot[3]);
                go.transform.localScale = new Vector3(n.scale[0], n.scale[1], n.scale[2]);
                if (!string.IsNullOrEmpty(n.mesh) && meshes.TryGetValue(n.mesh, out var mesh))
                {
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    if (n.hasRenderer)
                    {
                        var r = go.AddComponent<MeshRenderer>();
                        var list = new Material[n.mats.Length];
                        for (int k = 0; k < list.Length; k++) list[k] = mats.TryGetValue(n.mats[k], out var mm) ? mm : null;
                        r.sharedMaterials = list;
                        r.enabled = n.rendererEnabled;
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        r.receiveShadows = false;
                        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    }
                }
            }
            // particle nodes cut out of the segment prefab (RECOVERED: Segment_P_* VFX_Bubbles_Water/Tank_Left/Tank_Right)
            for (int i = 0; i < seg.nodes.Length; i++)
            {
                var nm = seg.nodes[i].name;
                if (nm != "VFX_Bubbles_Water" && nm != "VFX_Bubbles_Tank_Left" && nm != "VFX_Bubbles_Tank_Right") continue;
                var pf = LoadVfx(nm);
                if (!pf) continue;
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(pf, gos[i].transform);
                inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity; inst.transform.localScale = Vector3.one;
            }
            // ThemeInfluencedObject per node (RECOVERED: type/isNoMaterial decoded from each component, tools/theme/*.py)
            var themePath = Path.Combine(ProjectRoot, ExportDir, $"unity/themes/{seg.name.ToLowerInvariant()}_theme.json");
            if (File.Exists(themePath))
            {
                var th = JsonUtility.FromJson<ThemeObjects>(File.ReadAllText(themePath));
                foreach (var o in th.objects)
                {
                    if (o.node < 0 || o.node >= gos.Length) continue;
                    var tio = gos[o.node].AddComponent<FLThemeInfluencedObject>();
                    tio.type = (FLThemeInfluencedObject.Type)o.type; tio.isNoMaterial = o.isNoMaterial;
                }
            }
            else log.Add("no theme table for " + seg.name);
            int floorColliders = AddSegmentColliders(seg, gos, log);
            if (floorColliders == 0) log.Add(seg.name + ": no segment colliders");
            for (int i = 0; i < seg.nodes.Length; i++) gos[i].SetActive(seg.nodes[i].active);

            // connectors
            var conns = new Dictionary<int, FLConnector>();
            foreach (var c in seg.connectors)
            {
                var fc = gos[c.node].AddComponent<FLConnector>();
                fc.isPipeConnector = c.isPipeConnector; fc.isMovableConnector = c.isMovable;
                conns[c.node] = fc;
            }
            // pipes
            var waves = new Dictionary<int, WaveData>();
            foreach (var w in assets.waves) waves[w.pid] = w;
            var pipes = new List<FLPipe>();
            var pipeByNode = new Dictionary<int, FLPipe>();
            foreach (var p in seg.pipes)
            {
                var fp = gos[p.node].AddComponent<FLPipe>();
                fp.pipeLength = p.pipeLength; fp.liquidConverter = (LiquidType)p.liquidConverter; fp.isHose = p.isHose;
                fp.conections = Array.ConvertAll(p.connectionNodes, k => k >= 0 ? gos[k].transform : null);
                fp.masks = Array.ConvertAll(p.masks, m => new FLPipe.MaskInfo
                {
                    connectors = Array.ConvertAll(m.connectorNodes, k => k >= 0 && conns.TryGetValue(k, out var cc) ? cc : null),
                    maskTex = m.maskTex != 0 && tex.TryGetValue(m.maskTex, out var mt) ? mt : null,
                    // PipeMaskInfo.effect = VFX_Bubbles_*_Pipe_* prefab root ParticleSystem (RECOVERED, tools/export_pipe_effects.py)
                    effect = string.IsNullOrEmpty(m.effect) ? null : LoadVfx(m.effect)?.GetComponent<ParticleSystem>()
                });
                if (p.waveSettings != 0 && waves.TryGetValue(p.waveSettings, out var wv))
                {
                    fp.waveGradient = tex.TryGetValue(wv.gradientTex, out var gt) ? gt : null;
                    fp.waveSpeed = wv.speed; fp.waveFrequency = wv.frequency;
                }
                foreach (var r in gos[p.node].GetComponentsInChildren<MeshRenderer>(true))
                {
                    var sm = r.sharedMaterials;
                    for (int k = 0; k < sm.Length; k++)
                        if (sm[k] && sm[k].shader && sm[k].shader.name == "Custom/WaterFlowShader") { fp.waterRenderer = r; fp.waterMaterialIndex = k; }
                    if (fp.waterRenderer) break;
                }
                pipes.Add(fp); pipeByNode[p.node] = fp;
            }
            // hoses
            var hoses = new List<FLCorrugatedHose>();
            foreach (var h in seg.hoses)
            {
                var go = gos[h.node];
                go.SetActive(false); // configure before Awake runs in edit-time instantiation
                var fh = go.AddComponent<FLCorrugatedHose>();
                fh.minDragDistance = h.minDragDistance; fh.maxDragDistance = h.maxDragDistance; fh.minOffsetFromStart = h.minOffsetFromStart;
                fh.isLengthDynamic = h.isLengthDynamic; fh.dynamicLengthMultiplier = h.dynamicLengthMultiplier;
                fh.meshSegmentsCount = h.meshSegmentsCount; fh.nodesCount = h.nodesCount;
                fh.firstPoint = gos[h.firstPoint].transform; fh.firstDirection = gos[h.firstDirection].transform;
                fh.lastPoint = gos[h.lastPoint].transform; fh.lastDirection = gos[h.lastDirection].transform;
                fh.largeRadius = h.largeRadius; fh.smallRadius = h.smallRadius; fh.maxStartDirectionOffset = h.maxStartDirectionOffset;
                fh.splinePrecission = h.splinePrecission;
                fh.realToAverageLerpCoeff = h.realToAverageLerpCoeff; fh.inertiaCoeff = h.inertiaCoeff;
                fh.material = mats.TryGetValue(h.material, out var hm) ? hm : null;
                fh.pipe = pipeByNode[h.node];
                foreach (var t in fh.lastPoint.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Connector_Hose_Movable") fh.movableConnector = t;
                // HoseConnectorMesh "Mesh" renderers (Connector_Default_Static at Start, Connector_Default_Movable at Finish)
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.transform.parent == null) continue;
                    if (r.transform.parent.name == "Connector_Default_Static") fh.startConnectorMesh = r;
                    else if (r.transform.parent.name == "Connector_Default_Movable") fh.movableConnectorMesh = r;
                }
                if (fh.startConnectorMesh && fh.startConnectorMesh.sharedMaterial)
                    fh.connectedMaterial = ConnectedVariant(fh.startConnectorMesh.sharedMaterial, tex);
                if (seg.movement != null)
                    foreach (var mv in seg.movement) if (mv.node == h.lastPoint) { fh.returnTime = mv.returnTime; fh.boundAngle = mv.boundAngle; }
                AddHoseParticles(go, log);
                go.SetActive(seg.nodes[h.node].active);
                hoses.Add(fh);
            }
            // level
            level = gos[0].AddComponent<FLLevelSegment>();
            level.orthoSizeMode = (FLLevelSegment.OrthoSizeMode)seg.orthoSizeMode;
            level.cameraOrthosize = seg.cameraOrthosize;
            level.menuCameraOrthosizeOffset = seg.menuCameraOrthosizeOffset;
            level.cameraBounds = Array.ConvertAll(seg.cameraBoundsNodes ?? Array.Empty<int>(), k => gos[k].transform);
            level.tutorialTextRoot = seg.tutorialTextNode >= 0 ? gos[seg.tutorialTextNode].transform : null;
            level.startLiquidType = (LiquidType)seg.startLiquidType;
            level.finalConnectors = Array.ConvertAll(seg.finalConnectorNodes ?? Array.Empty<int>(), k => conns.TryGetValue(k, out var cc) ? cc : null);
            foreach (var f in level.finalConnectors) if (f) f.isFinal = true;
            level.pipes = pipes.ToArray();
            level.hoses = hoses.ToArray();
            return gos[0];
        }
    }
}
