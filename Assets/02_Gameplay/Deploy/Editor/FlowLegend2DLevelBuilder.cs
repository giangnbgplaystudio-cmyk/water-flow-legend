using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace FlowLegend.EditorTools
{
    /// <summary>
    /// "FlowLegend/Rebuild Level 1 Scene 2D": builds the 3D level with FlowLegendLevelBuilder (unchanged, not saved over
    /// GamePlay.unity), converts it in place to sprites and saves Assets/02_Gameplay/Res/Scenes/GamePlay2D.unity.
    /// Gameplay components (FLLevelSegment, FLPipe, FLCorrugatedHose, FLConnector, FLVfxAudio ...) are kept as they are:
    /// only the renderers change.
    ///
    ///  - Every static MeshRenderer submesh is pre-rendered by FLSpriteBaker exactly as the 3D camera draws it (theme
    ///    applied, depth/stencil of everything drawn before it, outline + vertical-shadow passes) into a PNG sprite whose
    ///    pivot is the object's origin, shown by a SpriteRenderer (FlowLegend/Sprite2D) on the same transform.
    ///  - Pipe water (Custom/WaterFlowShader) becomes a sprite + an EXR of the mesh UV per pixel; FlowLegend/PipeWater2D
    ///    runs the original fragment program on it, FLPipe drives it with the same properties (FLPipe.render2D).
    ///  - Animated liquid (Playgendary_Texture_Sinusoid) stays a mesh (FlowLegend/Sinusoid2D) clipped by a baked
    ///    visibility mask. Characters (skinned + animated) stay meshes, put into the sprite sorting.
    ///  - Draw order: sorting order = the 3D draw order (render queue, then camera distance, back to front for
    ///    transparent). Toggled or moving pieces (pipe connectors, hoses + caps, characters, particles) are inserted
    ///    where their camera depth puts them. Sorting layers Background / Pipes / Water / Hose / Characters (under
    ///    Default) / FX (over Default) are assigned monotonically along that order, so they never contradict it.
    /// </summary>
    public static class FlowLegend2DLevelBuilder
    {
        const string Res = "Assets/02_Gameplay/Res";
        public const string ScenePath2D = Res + "/Scenes/GamePlay2D.unity";
        public const string SpriteRoot = Res + "/Sprites/FlowLegend2D";
        const string MatDir = SpriteRoot + "/Materials";
        const float RefW = 1242f, RefH = 2208f;   // Gui_UIManager CanvasScaler reference (portrait)
        const float PpuQuality = 1.5f;            // sprite pixels per screen pixel at 1242x2208
        const int MaxRenderPx = 4096;
        const int OrderStep = 10;                 // sorting-order spacing (room for "just above" items, e.g. pipe bubbles)

        public static readonly string[] LayersBelowDefault = { "Background", "Pipes", "Water", "Hose", "Characters" };
        public static readonly string[] LayersAboveDefault = { "FX" };
        enum Cat { Background = 0, Pipes = 1, Water = 2, Hose = 3, Characters = 4 }
        enum Kind { Static, Water, Animated, Stencil }

        [MenuItem("FlowLegend/Rebuild Level 1 Scene 2D")]
        public static void BuildDefault2D() => Build2D(FlowLegendLevelBuilder.Level1Segments);

        public static string Build2D(params string[] segments)
        {
            var log = new List<string>();
            FlowLegendLevelBuilder.BuildSceneAt(null, segments);   // same 3D build, GamePlay.unity untouched
            return Build2DFromBuilt(ScenePath2D, (seg, i) => SpriteRoot + "/" + Sanitize(seg.name), log);
        }

        /// <summary>Converts the 3D level already built in the active scene (FlowLegendLevelBuilder) to sprites and saves it
        /// to scenePath2D (null = not saved). spriteDir(segment, index) = sprite folder of each segment (deleted + recreated).
        /// Returns the log; on failure the scene is not saved and the log starts with the error.</summary>
        internal static string Build2DFromBuilt(string scenePath2D, Func<FLLevelSegment, int, string> spriteDir, List<string> log)
        {
            log ??= new List<string>();
            var scene = SceneManager.GetActiveScene();
            var layers = EnsureSortingLayers(log);
            bool ok;
            try { ok = ConvertScene(layers, log, spriteDir); }
            finally { FLSpriteBaker.End(); EditorUtility.ClearProgressBar(); }
            if (!ok)
            {
                var e = string.Join("\n", log);
                Debug.LogError($"[FlowLegend2DLevelBuilder] conversion failed, {(string.IsNullOrEmpty(scenePath2D) ? "scene" : Path.GetFileName(scenePath2D))} not written\n" + e);
                return e;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!string.IsNullOrEmpty(scenePath2D)) EditorSceneManager.SaveScene(scene, scenePath2D);
            AssetDatabase.SaveAssets();
            var s = string.Join("\n", log);
            Debug.Log("[FlowLegend2DLevelBuilder] " + s);
            return s;
        }

        /// <summary>Level editor: FLLevelSegment.Start in the editor (ends, static links, connector visuals), camera restored.</summary>
        internal static void SimulateStartPublic(FLLevelSegment seg, List<string> log) => SimulateStart(seg, log ?? new List<string>());
        /// <summary>Folder-name sanitizer used for the legacy sprite folders.</summary>
        internal static string SanitizeName(string s) => Sanitize(s);

        // ================================================================== sorting layers

        /// <summary>Background..Characters below Default, FX above it: runtime renderers created without a sorting
        /// layer (hose bubbles, drops, spawned VFX) land on Default = over the level, under FX. Stable ids (name hash).</summary>
        public static Dictionary<string, int> EnsureSortingLayers(List<string> log)
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var arr = tm.FindProperty("m_SortingLayers");
            var cur = new List<(string name, uint id, bool locked)>();
            for (int i = 0; i < arr.arraySize; i++)
            {
                var e = arr.GetArrayElementAtIndex(i);
                var lk = e.FindPropertyRelative("locked");
                bool locked = lk != null && (lk.propertyType == SerializedPropertyType.Boolean ? lk.boolValue : lk.intValue != 0);
                cur.Add((e.FindPropertyRelative("name").stringValue, e.FindPropertyRelative("uniqueID").uintValue, locked));
            }
            var mine = new HashSet<string>(LayersBelowDefault.Concat(LayersAboveDefault)) { "Default" };
            var used = new HashSet<uint>(cur.Select(c => c.id));
            (string, uint, bool) Get(string n)
            {
                foreach (var c in cur) if (c.name == n) return c;
                uint id = Fnv(n);
                while (id == 0 || used.Contains(id)) id++;
                used.Add(id);
                return (n, id, false);
            }
            var want = new List<(string name, uint id, bool locked)>();
            foreach (var n in LayersBelowDefault) want.Add(Get(n));
            want.Add(Get("Default"));
            foreach (var c in cur) if (!mine.Contains(c.name)) want.Add(c);
            foreach (var n in LayersAboveDefault) want.Add(Get(n));
            bool same = want.Count == cur.Count && want.Zip(cur, (a, b) => a.name == b.name && a.id == b.id).All(x => x);
            if (!same)
            {
                arr.arraySize = want.Count;
                for (int i = 0; i < want.Count; i++)
                {
                    var e = arr.GetArrayElementAtIndex(i);
                    e.FindPropertyRelative("name").stringValue = want[i].name;
                    e.FindPropertyRelative("uniqueID").uintValue = want[i].id;
                    var lk = e.FindPropertyRelative("locked");
                    if (lk != null) { if (lk.propertyType == SerializedPropertyType.Boolean) lk.boolValue = want[i].locked; else lk.intValue = want[i].locked ? 1 : 0; }
                }
                tm.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                log.Add("sorting layers: " + string.Join(" < ", want.Select(w => w.name)));
            }
            var map = new Dictionary<string, int>();
            foreach (var w in want) map[w.name] = unchecked((int)w.id);
            return map;
        }

        static uint Fnv(string s)
        {
            uint h = 2166136261;
            foreach (char c in s) { h ^= c; h *= 16777619; }
            return h;
        }

        // ================================================================== data

        class FrameInfo
        {
            public FLSpriteBaker.Frame frame;
            public Transform host;       // transform the sprites go on (renderer itself, or a camera-facing child)
            public bool onRenderer;      // host == renderer transform
            public bool used;
        }

        class Unit
        {
            public Renderer r;
            public int matIndex, submesh, queue, hier;
            public Material src, draw;   // source material / theme-applied material used for the bake
            public Kind kind;
            public float dist;           // camera distance of the renderer bounds centre
            public Bounds wb;            // world bounds grown by the shader offsets (outline, shadow, inflation)
            public bool active, context, bakeWithContext;
            public FLCorrugatedHose hose;   // non-null: part of a hose (caps): moves, no context
            public Transform connRoot;      // non-null: pipe connector visual (toggled at Start)
            public FLPipe pipe;
            public Cat cat;
            // output
            public string path, paramPath;
            public Texture2D paramTex;
            public Vector2 pivot;
            public float ppu;
            public Rect maskWorldRect;
            public Renderer output;      // SpriteRenderer / kept MeshRenderer
            // hose caps: the vertical-shadow pass is baked apart (silhouette, no offset) and shown by a child sprite that
            // FLVerticalShadow2D keeps at cap position + world offset, sorted at the shadow's own depth (3D: z + _OutlineRange_Z)
            public string shadowPath;
            public Vector2 shadowPivot, shadowOffset;
            public float shadowPpu, shadowDepthZ;
            public SpriteRenderer shadowOutput;
        }

        class PItem
        {
            public float dist; public Rect rect; public Cat cat;
            public Action<int, int> apply;   // (sorting layer id, order)
            public string name;
        }

        class Ctx
        {
            public Dictionary<string, int> layers;
            public List<string> log;
            public float ppu;
            public int cullingMask = ~0;
            public int order;   // running sorting order across segments
            public Func<FLLevelSegment, int, string> spriteDir;   // sprite folder per segment (index = FLLevel.segments index)
            public Material sprite2D, nothing;
            public readonly Dictionary<Material, Material> water2D = new Dictionary<Material, Material>();
            public readonly Dictionary<Material, Material> charMats = new Dictionary<Material, Material>();
            public readonly Dictionary<(Renderer, int, Material), Material> themed = new Dictionary<(Renderer, int, Material), Material>();
            public readonly Dictionary<Material, int[]> passes = new Dictionary<Material, int[]>();
            public readonly List<Object> temp = new List<Object>();
            public int baked, written, deduped, empty;
        }

        // ================================================================== conversion

        static bool ConvertScene(Dictionary<string, int> layers, List<string> log, Func<FLLevelSegment, int, string> spriteDir)
        {
            var level = Object.FindFirstObjectByType<FLLevel>(FindObjectsInactive.Include);
            var camGo = GameObject.Find("Camera_main");
            var cam = camGo ? camGo.GetComponent<Camera>() : Camera.main;
            var light = Object.FindFirstObjectByType<Light>();
            if (!level || !cam) { log.Add("ERROR: FLLevel / Camera_main not found"); return false; }
            if (!FLSpriteBaker.Begin(cam, light, log)) return false;

            EnsureFolder(MatDir);
            var c = new Ctx { layers = layers, log = log, cullingMask = cam.cullingMask, spriteDir = spriteDir };
            c.sprite2D = MaterialAsset(MatDir + "/FL_Sprite2D.mat", "FlowLegend/Sprite2D", log);
            c.nothing = MaterialAsset(MatDir + "/FL_Nothing2D.mat", "Hidden/FlowLegend/Nothing2D", log);
            if (!c.sprite2D || !c.nothing) return false;

            var segs = level.segments;
            var wasActive = segs.Select(s => s && s.gameObject.activeSelf).ToArray();
            c.ppu = ComputePpu(cam, segs);
            log.Add($"sprite density {c.ppu} px/unit (1242x2208 screen x {PpuQuality})");
            try
            {
                for (int k = 0; k < segs.Length; k++)
                {
                    if (!segs[k]) continue;
                    for (int j = 0; j < segs.Length; j++) if (segs[j]) segs[j].gameObject.SetActive(j == k);
                    ConvertSegment(segs[k], k, c);
                }
            }
            finally
            {
                for (int j = 0; j < segs.Length; j++) if (segs[j]) segs[j].gameObject.SetActive(wasActive[j]);
                foreach (var o in c.temp) if (o) Object.DestroyImmediate(o);
            }
            if (segs.Length > 0 && segs[0]) segs[0].FitCamera();
            log.Insert(0, $"2D level: units baked {c.baked}, sprites written {c.written}, deduplicated {c.deduped}, empty (hidden/stencil) {c.empty}");
            return true;
        }

        static float ComputePpu(Camera cam, FLLevelSegment[] segs)
        {
            float dens = 0f;
            cam.aspect = RefW / RefH;
            foreach (var s in segs)
            {
                if (!s) continue;
                s.FitCamera();
                dens = Mathf.Max(dens, RefH / (2f * Mathf.Max(0.01f, cam.orthographicSize)));
            }
            cam.ResetAspect();
            if (dens <= 0f) dens = 60f;
            return Mathf.Ceil(dens * PpuQuality / 5f) * 5f;
        }

        static void ConvertSegment(FLLevelSegment seg, int index, Ctx c)
        {
            var log = c.log;
            var root = seg.transform;
            string dir = c.spriteDir != null ? c.spriteDir(seg, index) : SpriteRoot + "/" + Sanitize(seg.name);
            if (AssetDatabase.IsValidFolder(dir)) AssetDatabase.DeleteAsset(dir);
            EnsureFolder(dir);

            // theme first: BackWall z = 50 and the per-renderer shadow colours (FLThemeInfluencedObject.Awake at runtime)
            foreach (var tio in root.GetComponentsInChildren<FLThemeInfluencedObject>(true)) tio.Apply();
            // connector visuals as FLLevelSegment.Start leaves them (they never change after Start), so the active ones
            // can cut depth into the pieces drawn after them exactly as in 3D (e.g. pipe-core shadows under joints)
            SimulateStart(seg, log);

            // ---------------- collect
            var units = new List<Unit>();
            var dynamicRenderers = new List<Renderer>();   // characters + other skinned meshes
            var particles = new List<ParticleSystemRenderer>();
            var allRenderers = root.GetComponentsInChildren<Renderer>(true);
            for (int h = 0; h < allRenderers.Length; h++)
            {
                var r = allRenderers[h];
                if (r is ParticleSystemRenderer pr) { if (!r.GetComponentInParent<FLCharacter>(true)) particles.Add(pr); continue; }
                if (r.GetComponentInParent<FLCharacter>(true) || r is SkinnedMeshRenderer) { dynamicRenderers.Add(r); continue; }
                if (!(r is MeshRenderer)) continue;
                if ((c.cullingMask & (1 << r.gameObject.layer)) == 0) continue;   // the 3D camera never draws it
                var mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh) continue;
                // runtime-generated meshes (text etc.) are not static art: keep them, sort them like characters
                if (!EditorUtility.IsPersistent(mf.sharedMesh)) { dynamicRenderers.Add(r); continue; }
                var mats = r.sharedMaterials;
                int subCount = mf.sharedMesh.subMeshCount;
                var hose = r.GetComponentInParent<FLCorrugatedHose>(true);
                var pipe = r.GetComponentInParent<FLPipe>(true);
                var connRoot = hose ? null : ConnectorRoot(r.transform, root);
                bool active = r.gameObject.activeInHierarchy && r.enabled;
                for (int m = 0; m < mats.Length; m++)
                {
                    var mat = mats[m];
                    if (!mat || !mat.shader || subCount == 0) continue;
                    var drawSrc = mat;
                    // the fixed start coupler is always shown with Data_Hose.atlassForConnected (FLCorrugatedHose.Awake)
                    if (hose && r == hose.startConnectorMesh && hose.connectedMaterial) drawSrc = hose.connectedMaterial;
                    var u = new Unit
                    {
                        r = r, matIndex = m, submesh = Mathf.Min(m, subCount - 1), src = mat, queue = drawSrc.renderQueue, hier = h,
                        draw = Themed(c, r, m, drawSrc), active = active, hose = hose, connRoot = connRoot, pipe = pipe,
                        dist = FLSpriteBaker.ViewDistance(r.bounds.center)
                    };
                    string sh = mat.shader.name;
                    u.kind = sh == "Custom/WaterFlowShader" ? Kind.Water
                           : sh == "Playgendary/Playgendary_Texture_Sinusoid" ? Kind.Animated
                           : sh == "Playgendary/Stencil_Hole_Pipes" ? Kind.Stencil : Kind.Static;
                    u.wb = r.bounds;
                    float margin = 0.25f + ShaderOffset(u.draw) * Mathf.Max(1f, MaxAbs(r.transform.lossyScale));
                    u.wb.Expand(new Vector3(margin * 2f, margin * 2f, 0f));
                    // moving pieces never cut holes into others and get no context; connectors are in their
                    // post-Start state (SimulateStart), so the active ones are static context like any other piece
                    u.context = active && !hose;
                    u.bakeWithContext = !hose;
                    u.cat = hose ? Cat.Hose
                          : u.kind == Kind.Water || u.kind == Kind.Animated ? Cat.Water
                          : (pipe && !pipe.isHose) || connRoot ? Cat.Pipes : Cat.Background;
                    units.Add(u);
                }
            }

            // ---------------- 3D draw order (built-in forward: queue, then front-to-back opaque / back-to-front transparent)
            units.Sort((a, b) =>
            {
                int q = a.queue.CompareTo(b.queue);
                if (q != 0) return q;
                if (Mathf.Abs(a.dist - b.dist) > 1e-4f) return a.queue <= 2500 ? a.dist.CompareTo(b.dist) : b.dist.CompareTo(a.dist);
                q = a.hier.CompareTo(b.hier);
                return q != 0 ? q : a.matIndex.CompareTo(b.matIndex);
            });

            // ---------------- bake
            var frames = new Dictionary<Renderer, FrameInfo>();
            var hashes = new Dictionary<string, string>();
            int idx = 0;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u.kind == Kind.Stencil) { c.empty++; continue; }   // only writes stencil: context for the pipes
                EditorUtility.DisplayProgressBar("FlowLegend 2D", $"{seg.name}: {u.r.name} ({i + 1}/{units.Count})", (float)i / units.Count);
                var ctx = new List<FLSpriteBaker.DrawItem>();
                for (int j = 0; j < i; j++)
                {
                    var p = units[j];
                    if (!p.context || !Overlap2D(p.wb, u.wb)) continue;
                    // moving pieces (hose caps): only the opaque backdrop (Background_Basement, q<=2500), whose depth is the
                    // same wherever the cap goes: it hides their z-pushed vertical shadow exactly as in 3D
                    if (u.bakeWithContext || (p.queue <= 2500 && p.kind == Kind.Static && IsBackdrop(p.wb, c)))
                        ctx.Add(Item(c, p.r, p.draw, p.submesh));
                }
                var restore = MakeVisible(u.r, root);
                try
                {
                    BakeUnit(u, ctx, frames, hashes, dir, ref idx, c);
                    c.baked++;
                }
                finally { restore(); }
            }

            // ---------------- import
            ImportBaked(units, c);

            // ---------------- replace renderers
            var byRenderer = units.GroupBy(u => u.r).ToList();
            foreach (var g in byRenderer) ReplaceRenderer(g.Key, g.OrderBy(u => units.IndexOf(u)).ToList(), frames, c);
            foreach (var f in frames.Values) if (!f.onRenderer && !f.used && f.host) Object.DestroyImmediate(f.host.gameObject);

            // ---------------- painter's order
            Sort2D(seg, units, dynamicRenderers, particles, c);
        }

        /// <summary>Runs FLLevelSegment.Start (ends, static links, RefreshConnectorVisuals) in the editor; camera pose restored.
        /// Connector active states are only ever set there, so the baked scene starts in the same state the runtime makes.</summary>
        static void SimulateStart(FLLevelSegment seg, List<string> log)
        {
            var cam = seg.targetCamera ? seg.targetCamera : Camera.main;
            var camPos = cam ? cam.transform.position : Vector3.zero;
            float camSize = cam ? cam.orthographicSize : 0f;
            var m = typeof(FLLevelSegment).GetMethod("Start", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            try
            {
                if (m != null) m.Invoke(seg, null);
                else log.Add("WARNING: FLLevelSegment.Start not found: connector visuals baked in their build state");
            }
            finally
            {
                if (cam) { cam.transform.position = camPos; cam.orthographicSize = camSize; }
            }
        }

        static Transform ConnectorRoot(Transform t, Transform stop)
        {
            Transform found = null;
            for (var x = t; x && x != stop; x = x.parent)
                if (x.name.StartsWith("Connector_Hose") || x.name.StartsWith("Connector_Pipes")) found = x;
            return found;
        }

        static float MaxAbs(Vector3 v) => Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>Largest xy vertex offset a shader applies (outline / shadow / inflation ranges; *_Z ones are depth).</summary>
        static float ShaderOffset(Material m)
        {
            float o = 0f;
            var sh = m.shader;
            for (int i = 0; i < sh.GetPropertyCount(); i++)
            {
                var t = sh.GetPropertyType(i);
                if (t != UnityEngine.Rendering.ShaderPropertyType.Float && t != UnityEngine.Rendering.ShaderPropertyType.Range) continue;
                var n = sh.GetPropertyName(i);
                if (!n.Contains("Range") || n.EndsWith("_Z") || n.EndsWith("_z")) continue;
                o = Mathf.Max(o, Mathf.Abs(m.GetFloat(n)));
            }
            return o;
        }

        /// <summary>A full-screen backdrop (Background_Basement): at least the height of the segment view.</summary>
        static bool IsBackdrop(Bounds b, Ctx c)
        {
            var cam = Camera.main;
            float h = cam ? cam.orthographicSize * 2f : 30f;
            return b.size.y >= h * 0.9f && b.size.x >= h * 0.45f;
        }

        static bool Overlap2D(Bounds a, Bounds b) =>
            a.min.x <= b.max.x && b.min.x <= a.max.x && a.min.y <= b.max.y && b.min.y <= a.max.y;

        static Rect Rect2D(Bounds b) => Rect.MinMaxRect(b.min.x, b.min.y, b.max.x, b.max.y);

        static FLSpriteBaker.DrawItem Item(Ctx c, Renderer r, Material m, int sub)
        {
            if (!c.passes.TryGetValue(m, out var p))
            {
                c.passes[m] = p = FLSpriteBaker.ForwardPasses(m);
                if (p.Length == 0) c.log.Add($"WARNING: material {m.name} ({m.shader.name}) has no forward pass: baked empty");
            }
            return new FLSpriteBaker.DrawItem { renderer = r, material = m, submesh = sub, passes = p };
        }

        /// <summary>FLThemeInfluencedObject.Apply values baked into a material copy (the original writes them through
        /// per-index MaterialPropertyBlocks at runtime).</summary>
        static Material Themed(Ctx c, Renderer r, int index, Material m)
        {
            var tio = r.GetComponent<FLThemeInfluencedObject>();
            if (!tio || tio.isNoMaterial || tio.type == FLThemeInfluencedObject.Type.Hose || tio.type == FLThemeInfluencedObject.Type.ChangeableItem
                || tio.type == FLThemeInfluencedObject.Type.WallBricks) return m;
            var key = (r, index, m);
            if (c.themed.TryGetValue(key, out var t)) return t;
            t = new Material(m) { hideFlags = HideFlags.HideAndDontSave, name = m.name + "_Themed" };
            if (t.HasProperty("_OutlineColor")) t.SetColor("_OutlineColor", FLTheme.PipeShadowColor);
            if (tio.type == FLThemeInfluencedObject.Type.Floor && t.HasProperty("_OutlineRange")) t.SetFloat("_OutlineRange", 0f);
            if ((tio.type == FLThemeInfluencedObject.Type.Pipe || tio.type == FLThemeInfluencedObject.Type.SpecialPipeShadow) && t.HasProperty("_ShadowColor"))
                t.SetColor("_ShadowColor", FLTheme.PipeShadowColor);
            c.themed[key] = t;
            c.temp.Add(t);
            return t;
        }

        /// <summary>Activates the renderer (and its inactive parents up to the segment root) for the bake.</summary>
        static Action MakeVisible(Renderer r, Transform stop)
        {
            var changed = new List<GameObject>();
            for (var t = r.transform; t && t != stop.parent; t = t.parent)
                if (!t.gameObject.activeSelf) { t.gameObject.SetActive(true); changed.Add(t.gameObject); }
            bool en = r.enabled;
            r.enabled = true;
            return () =>
            {
                if (r) r.enabled = en;
                for (int i = changed.Count - 1; i >= 0; i--) if (changed[i]) changed[i].SetActive(false);
            };
        }

        /// <summary>
        /// Sprite frame of a renderer: the renderer transform itself when its xy plane faces the camera (any z rotation,
        /// scale or mirror; runtime z-rotation / scale tweens then stay exact), else a child that faces the camera.
        /// </summary>
        static FrameInfo FrameOf(Renderer r, Dictionary<Renderer, FrameInfo> frames)
        {
            if (frames.TryGetValue(r, out var fi)) return fi;
            var t = r.transform;
            var f = FLSpriteBaker.Frame.From(t.localToWorldMatrix);
            if (f.Orthogonality >= 0.9f && Mathf.Min(f.AxisX, f.AxisY) > 1e-3f)
                fi = new FrameInfo { frame = f, host = t, onRenderer = true };
            else
            {
                var go = new GameObject(r.name);
                go.layer = r.gameObject.layer;
                var ct = go.transform;
                ct.SetParent(t, false);
                // world pose = translation only: local = parent^-1 * T(p)
                var l = t.worldToLocalMatrix * Matrix4x4.Translate(t.position);
                ct.localPosition = Vector3.zero;
                ct.localRotation = l.rotation;
                ct.localScale = l.lossyScale;
                var fc = FLSpriteBaker.Frame.From(ct.localToWorldMatrix);
                if (fc.Orthogonality < 0.9f || Mathf.Min(fc.AxisX, fc.AxisY) < 1e-3f)
                {
                    // sheared parent: fall back to a world-aligned sibling-like pose (static objects only)
                    ct.SetParent(t.parent, false);
                    ct.position = t.position; ct.rotation = Quaternion.identity; ct.localScale = Vector3.one;
                    ct.SetParent(t, true);
                    fc = FLSpriteBaker.Frame.From(ct.localToWorldMatrix);
                }
                fi = new FrameInfo { frame = fc, host = ct, onRenderer = false };
            }
            frames[r] = fi;
            return fi;
        }

        static void BakeUnit(Unit u, List<FLSpriteBaker.DrawItem> ctx, Dictionary<Renderer, FrameInfo> frames, Dictionary<string, string> hashes,
                             string dir, ref int idx, Ctx c)
        {
            FLSpriteBaker.Frame f;
            if (u.kind == Kind.Animated) f = FLSpriteBaker.Frame.WorldAt(u.r.transform.position);   // mask in world xy
            else f = FrameOf(u.r, frames).frame;

            // local rect of the grown bounds (+ the origin, so the pivot is inside the sprite)
            var wb = u.wb;
            Vector2 lmin = Vector2.zero, lmax = Vector2.zero;
            foreach (var w in new[] { new Vector2(wb.min.x, wb.min.y), new Vector2(wb.min.x, wb.max.y), new Vector2(wb.max.x, wb.min.y), new Vector2(wb.max.x, wb.max.y) })
            {
                var l = f.ToLocal(w);
                lmin = Vector2.Min(lmin, l); lmax = Vector2.Max(lmax, l);
            }
            float ppu = c.ppu * Mathf.Max(f.AxisX, f.AxisY);   // >= c.ppu screen px per sprite px along both axes
            float ext = Mathf.Max(lmax.x - lmin.x, lmax.y - lmin.y) * ppu + 4;
            if (ext > MaxRenderPx) ppu *= MaxRenderPx / ext;
            int px0 = Mathf.FloorToInt(lmin.x * ppu) - 1, py0 = Mathf.FloorToInt(lmin.y * ppu) - 1;
            int W = Mathf.CeilToInt(lmax.x * ppu) + 1 - px0, H = Mathf.CeilToInt(lmax.y * ppu) + 1 - py0;
            int ox = -px0, oy = -py0;   // pixel of the local origin

            string baseName = $"{Sanitize(u.r.name)}_{idx++:D3}_{u.matIndex}";
            var target = new List<FLSpriteBaker.DrawItem>();
            if (u.kind == Kind.Water)
            {
                var pm = FLSpriteBaker.WaterParamMaterial(u.src);
                c.temp.Add(pm);
                target.Add(new FLSpriteBaker.DrawItem { renderer = u.r, material = pm, submesh = u.submesh, passes = new[] { 0 } });
                FLSpriteBaker.RenderWaterParam(f, px0, py0, W, H, ppu, ctx, target, out var param, out var cov);
                if (!Crop(i => cov[i] > 0f, W, H, ox, oy, out var cr)) { c.empty++; return; }
                FLLiquidColors.Get(LiquidType.Water, out var border, out var core);
                var rgba = new Color32[cr.width * cr.height];
                var prm = new Color[cr.width * cr.height];
                for (int y = 0; y < cr.height; y++)
                for (int x = 0; x < cr.width; x++)
                {
                    int s = (cr.y + y) * W + cr.x + x, d = y * cr.width + x;
                    prm[d] = param[s];
                    Color col = param[s].b > 0.5f ? border : core;
                    rgba[d] = new Color32((byte)(col.r * 255), (byte)(col.g * 255), (byte)(col.b * 255), (byte)Mathf.RoundToInt(cov[s] * 255f));
                }
                u.path = $"{dir}/{baseName}_water.png";
                u.paramPath = $"{dir}/{baseName}_water_param.exr";
                WritePng(u.path, rgba, cr.width, cr.height);
                var t = new Texture2D(cr.width, cr.height, TextureFormat.RGBAFloat, false, true);
                t.SetPixels(prm); t.Apply(false);
                File.WriteAllBytes(Abs(u.paramPath), t.EncodeToEXR(Texture2D.EXRFlags.OutputAsFloat));
                Object.DestroyImmediate(t);
                SetPivot(u, cr, ox, oy, ppu);
                c.written += 2;
                return;
            }
            if (u.kind == Kind.Animated)
            {
                target.Add(new FLSpriteBaker.DrawItem { renderer = u.r, material = FLSpriteBaker.SolidMaterial, submesh = u.submesh, passes = new[] { 0 } });
                var cov = FLSpriteBaker.RenderCoverage(f, px0, py0, W, H, ppu, ctx, target);
                var rgba = new Color32[W * H];
                bool any = false;
                for (int i = 0; i < rgba.Length; i++) { byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(cov[i]) * 255f); rgba[i] = new Color32(255, 255, 255, a); any |= a > 0; }
                if (!any) { c.empty++; return; }
                u.path = $"{dir}/{baseName}_mask.png";
                WritePng(u.path, rgba, W, H);
                u.maskWorldRect = new Rect(f.t.x + px0 / ppu, f.t.y + py0 / ppu, W / ppu, H / ppu);
                u.ppu = ppu;
                c.written++;
                return;
            }
            var item = Item(c, u.r, u.draw, u.submesh);
            if (u.hose && IsVerticalShadowShader(u.draw) && item.passes.Length == 2)
            {
                // cap: main pass only; the world-space vertical shadow (pass 0) must not rotate with the dragged cap
                item.passes = new[] { 1 };
                BakeCapShadow(u, f, px0, py0, W, H, ppu, ox, oy, dir, baseName, c);
            }
            target.Add(item);
            var img = FLSpriteBaker.RenderRGBA(f, px0, py0, W, H, ppu, ctx, target);
            if (!Crop(i => img[i].a > 0, W, H, ox, oy, out var r2)) { c.empty++; return; }
            var outPx = new Color32[r2.width * r2.height];
            for (int y = 0; y < r2.height; y++) Array.Copy(img, (r2.y + y) * W + r2.x, outPx, y * r2.width, r2.width);
            SetPivot(u, r2, ox, oy, ppu);
            string key = Hash(outPx, r2.width, r2.height, u.pivot, ppu);
            if (hashes.TryGetValue(key, out var existing)) { u.path = existing; c.deduped++; return; }
            u.path = $"{dir}/{baseName}.png";
            hashes[key] = u.path;
            WritePng(u.path, outPx, r2.width, r2.height);
            c.written++;
        }

        static bool IsVerticalShadowShader(Material m) => m && m.shader && m.shader.name == "Playgendary/Unlit_Outline_VerticalShadows";

        /// <summary>Unlit_Outline_VerticalShadows pass 0 = the mesh in _OutlineColor at world pos + (0, _OutlineRange,
        /// _OutlineRange_Z). Baked with the offsets zeroed (= the cap silhouette in the cap frame, shadow colour); the
        /// offset is re-applied in world space at runtime, so the shadow always falls straight down like in 3D.</summary>
        static void BakeCapShadow(Unit u, FLSpriteBaker.Frame f, int px0, int py0, int W, int H, float ppu, int ox, int oy,
                                  string dir, string baseName, Ctx c)
        {
            var m = new Material(u.draw) { hideFlags = HideFlags.HideAndDontSave, name = u.draw.name + "_ShadowSilhouette" };
            c.temp.Add(m);
            u.shadowOffset = new Vector2(0f, u.draw.GetFloat("_OutlineRange"));
            u.shadowDepthZ = u.draw.GetFloat("_OutlineRange_Z");
            m.SetFloat("_OutlineRange", 0f);
            m.SetFloat("_OutlineRange_Z", 0f);
            var tgt = new List<FLSpriteBaker.DrawItem> { new FLSpriteBaker.DrawItem { renderer = u.r, material = m, submesh = u.submesh, passes = new[] { 0 } } };
            var img = FLSpriteBaker.RenderRGBA(f, px0, py0, W, H, ppu, new List<FLSpriteBaker.DrawItem>(), tgt);
            if (!Crop(i => img[i].a > 0, W, H, ox, oy, out var cr)) { c.log.Add($"{u.r.name}: cap shadow baked empty"); return; }
            var px = new Color32[cr.width * cr.height];
            for (int y = 0; y < cr.height; y++) Array.Copy(img, (cr.y + y) * W + cr.x, px, y * cr.width, cr.width);
            u.shadowPivot = new Vector2((ox - cr.x) / (float)cr.width, (oy - cr.y) / (float)cr.height);
            u.shadowPpu = ppu;
            u.shadowPath = $"{dir}/{baseName}_shadow.png";
            WritePng(u.shadowPath, px, cr.width, cr.height);
            c.written++;
        }

        static void SetPivot(Unit u, RectInt cr, int ox, int oy, float ppu)
        {
            u.pivot = new Vector2((ox - cr.x) / (float)cr.width, (oy - cr.y) / (float)cr.height);
            u.ppu = ppu;
        }

        /// <summary>Tight bounding box of covered pixels, grown by 1 px and to contain the origin pixel.</summary>
        static bool Crop(Func<int, bool> covered, int W, int H, int ox, int oy, out RectInt r)
        {
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                if (covered(y * W + x)) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            r = default;
            if (x1 < 0) return false;
            x0 = Mathf.Max(0, Mathf.Min(x0 - 1, ox)); y0 = Mathf.Max(0, Mathf.Min(y0 - 1, oy));
            x1 = Mathf.Min(W - 1, Mathf.Max(x1 + 1, ox)); y1 = Mathf.Min(H - 1, Mathf.Max(y1 + 1, oy));
            r = new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
            return true;
        }

        static string Hash(Color32[] px, int w, int h, Vector2 pivot, float ppu)
        {
            var bytes = new byte[px.Length * 4];
            for (int i = 0; i < px.Length; i++) { bytes[i * 4] = px[i].r; bytes[i * 4 + 1] = px[i].g; bytes[i * 4 + 2] = px[i].b; bytes[i * 4 + 3] = px[i].a; }
            using (var md5 = System.Security.Cryptography.MD5.Create())
                return $"{w}x{h}_{pivot.x:F5}_{pivot.y:F5}_{ppu:F3}_" + BitConverter.ToString(md5.ComputeHash(bytes));
        }

        static void WritePng(string assetPath, Color32[] px, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            t.SetPixels32(px); t.Apply(false);
            File.WriteAllBytes(Abs(assetPath), t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        static string Abs(string assetPath) => Path.Combine(Path.GetDirectoryName(Application.dataPath), assetPath);

        static string Sanitize(string s)
        {
            var sb = new StringBuilder();
            foreach (var ch in s) sb.Append(char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_');
            return sb.ToString();
        }

        // ================================================================== import

        static void ImportBaked(List<Unit> units, Ctx c)
        {
            var paths = new HashSet<string>();
            var shadowOf = new Dictionary<string, Unit>();
            foreach (var u in units)
            {
                if (u.path != null) paths.Add(u.path);
                if (u.paramPath != null) paths.Add(u.paramPath);
                if (u.shadowPath != null) { paths.Add(u.shadowPath); shadowOf[u.shadowPath] = u; }
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var spriteOf = new Dictionary<string, Unit>();
            foreach (var u in units) if (u.path != null && !spriteOf.ContainsKey(u.path)) spriteOf[u.path] = u;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var p in paths)
                {
                    var imp = AssetImporter.GetAtPath(p) as TextureImporter;
                    if (!imp) { c.log.Add("not imported: " + p); continue; }
                    var u = spriteOf.TryGetValue(p, out var su) ? su : null;
                    if (p.EndsWith(".exr")) ConfigureParam(imp);
                    else if (shadowOf.TryGetValue(p, out var shu)) ConfigureSprite(imp, shu.shadowPivot, shu.shadowPpu);
                    else if (u == null) { c.log.Add("no unit for " + p); continue; }
                    else if (u.kind == Kind.Animated) ConfigureMask(imp);
                    else ConfigureSprite(imp, u.pivot, u.ppu);
                    imp.SaveAndReimport();
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            foreach (var u in units)
                if (u.paramPath != null) u.paramTex = AssetDatabase.LoadAssetAtPath<Texture2D>(u.paramPath);
        }

        static void ConfigureSprite(TextureImporter imp, Vector2 pivot, float ppu)
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            var st = new TextureImporterSettings();
            imp.ReadTextureSettings(st);
            st.spriteAlignment = (int)SpriteAlignment.Custom;
            st.spritePivot = pivot;
            st.spritePixelsPerUnit = ppu;
            st.spriteMeshType = SpriteMeshType.FullRect;
            st.spriteExtrude = 0;
            st.spriteGenerateFallbackPhysicsShape = false;
            st.alphaIsTransparency = true;   // dilates colour into transparent texels: no dark fringe when filtering
            st.mipmapEnabled = false;
            st.filterMode = FilterMode.Bilinear;
            st.wrapMode = TextureWrapMode.Clamp;
            st.npotScale = TextureImporterNPOTScale.None;
            st.sRGBTexture = true;
            st.readable = false;
            imp.SetTextureSettings(st);
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.maxTextureSize = 8192;
        }

        static void ConfigureMask(TextureImporter imp)
        {
            imp.textureType = TextureImporterType.Default;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = false;
            imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Bilinear;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.maxTextureSize = 8192;
        }

        static void ConfigureParam(TextureImporter imp)
        {
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = false;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = false;
            imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Point;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.maxTextureSize = 8192;
            // "Uncompressed" alone imports the EXR as RGBA32 on Android (8-bit UV = stepped fill front): force half floats
            foreach (var platform in new[] { "Standalone", "Android", "iPhone" })
            {
                var ps = imp.GetPlatformTextureSettings(platform);
                ps.overridden = true;
                ps.format = TextureImporterFormat.RGBAHalf;
                ps.maxTextureSize = 8192;
                ps.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SetPlatformTextureSettings(ps);
            }
        }

        // ================================================================== renderer replacement

        static void ReplaceRenderer(Renderer r, List<Unit> us, Dictionary<Renderer, FrameInfo> frames, Ctx c)
        {
            if (!r) return;
            bool keepMesh = us.Any(u => u.kind == Kind.Animated && u.path != null);
            bool enabled = r.enabled;
            var go = r.gameObject;
            string name = r.name;
            FrameInfo fi = frames.TryGetValue(r, out var f0) ? f0 : null;
            var outs = us.Where(u => u.path != null && u.kind != Kind.Animated).ToList();

            var hose = us[0].hose;
            // decide references before the MeshRenderer is destroyed (a destroyed object compares equal to null)
            bool isStartCap = hose && hose.startConnectorMesh == r, isMovableCap = hose && hose.movableConnectorMesh == r;
            var waterOf = new HashSet<Unit>(us.Where(u => u.kind == Kind.Water && u.pipe && u.pipe.waterRenderer == r && u.pipe.waterMaterialIndex == u.matIndex));
            var tio = go.GetComponent<FLThemeInfluencedObject>();
            if (tio && tio.type != FLThemeInfluencedObject.Type.Hose) Object.DestroyImmediate(tio);   // baked in

            if (keepMesh)
            {
                // kept for the animated liquid: every other slot draws nothing (its look is in sprites)
                var mats = r.sharedMaterials;
                foreach (var u in us)
                {
                    if (u.kind == Kind.Animated && u.path != null) mats[u.matIndex] = Sinusoid2DMaterial(u, c);
                    else mats[u.matIndex] = c.nothing;
                }
                r.sharedMaterials = mats;
                foreach (var u in us) if (u.kind == Kind.Animated && u.path != null) u.output = r;
            }
            else
            {
                Object.DestroyImmediate(r);
                var mf = go.GetComponent<MeshFilter>();
                if (mf) Object.DestroyImmediate(mf);
            }

            bool hostFree = !keepMesh && fi != null && fi.onRenderer;
            int k = 0;
            foreach (var u in outs)
            {
                GameObject at;
                Transform hostT = fi != null ? fi.host : go.transform;
                if (u.kind == Kind.Water) at = Child(hostT, name + "_Water");
                else if (hostFree) { at = go; hostFree = false; }
                else if (fi != null && !fi.onRenderer && !fi.used) at = fi.host.gameObject;
                else at = Child(hostT, k == 0 ? name : name + "_" + k);
                if (fi != null) fi.used = true;
                k++;
                var sr = at.AddComponent<SpriteRenderer>();
                sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(u.path);
                if (!sr.sprite) c.log.Add("sprite missing after import: " + u.path);
                sr.sharedMaterial = u.kind == Kind.Water ? Water2DMaterial(u.src, c) : c.sprite2D;
                sr.enabled = enabled;
                sr.drawMode = SpriteDrawMode.Simple;
                u.output = sr;
                if (u.shadowPath != null)
                {
                    var sgo = Child(at.transform, name + "_Shadow");
                    var ssr = sgo.AddComponent<SpriteRenderer>();
                    ssr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(u.shadowPath);
                    if (!ssr.sprite) c.log.Add("shadow sprite missing after import: " + u.shadowPath);
                    ssr.sharedMaterial = c.sprite2D;
                    ssr.enabled = enabled;
                    var vs = sgo.AddComponent<FLVerticalShadow2D>();
                    vs.source = sr;
                    vs.worldOffset = u.shadowOffset;
                    vs.Apply();
                    u.shadowOutput = ssr;
                }
                if (waterOf.Contains(u))
                {
                    u.pipe.waterRenderer = sr;
                    u.pipe.waterMaterialIndex = 0;
                    u.pipe.render2D = true;
                    u.pipe.waterParamTex = u.paramTex;
                    EditorUtility.SetDirty(u.pipe);
                }
            }

            if (hose)
            {
                var first = outs.Count > 0 ? outs[0].output : null;
                if (isStartCap) hose.startConnectorMesh = first;
                if (isMovableCap) hose.movableConnectorMesh = first;
                EditorUtility.SetDirty(hose);
            }
        }

        static GameObject Child(Transform parent, string name)
        {
            var g = new GameObject(name) { layer = parent.gameObject.layer };
            g.transform.SetParent(parent, false);
            return g;
        }

        // ================================================================== materials

        static Material MaterialAsset(string path, string shader, List<string> log)
        {
            var sh = Shader.Find(shader);
            if (!sh) { log.Add("ERROR: shader missing " + shader); return null; }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void CopyMatching(Material src, Material dst, params string[] skip)
        {
            var sh = dst.shader;
            for (int i = 0; i < sh.GetPropertyCount(); i++)
            {
                var n = sh.GetPropertyName(i);
                if (Array.IndexOf(skip, n) >= 0 || !src.HasProperty(n)) continue;
                switch (sh.GetPropertyType(i))
                {
                    case UnityEngine.Rendering.ShaderPropertyType.Color: dst.SetColor(n, src.GetColor(n)); break;
                    case UnityEngine.Rendering.ShaderPropertyType.Vector: dst.SetVector(n, src.GetVector(n)); break;
                    case UnityEngine.Rendering.ShaderPropertyType.Float:
                    case UnityEngine.Rendering.ShaderPropertyType.Range: dst.SetFloat(n, src.GetFloat(n)); break;
                    case UnityEngine.Rendering.ShaderPropertyType.Int: dst.SetInteger(n, src.GetInteger(n)); break;
                    case UnityEngine.Rendering.ShaderPropertyType.Texture:
                        dst.SetTexture(n, src.GetTexture(n));
                        dst.SetTextureScale(n, src.GetTextureScale(n));
                        dst.SetTextureOffset(n, src.GetTextureOffset(n));
                        break;
                }
            }
        }

        static Material Water2DMaterial(Material src, Ctx c)
        {
            if (c.water2D.TryGetValue(src, out var m)) return m;
            m = MaterialAsset($"{MatDir}/FL_PipeWater2D_{Sanitize(src.name)}.mat", "FlowLegend/PipeWater2D", c.log);
            if (m)
            {
                CopyMatching(src, m, "_MainTex");
                EditorUtility.SetDirty(m);
            }
            c.water2D[src] = m;
            return m;
        }

        static Material Sinusoid2DMaterial(Unit u, Ctx c)
        {
            var m = MaterialAsset($"{MatDir}/FL_Sinusoid2D_{Path.GetFileName(Path.GetDirectoryName(u.path))}_{Path.GetFileNameWithoutExtension(u.path)}.mat",
                                  "FlowLegend/Sinusoid2D", c.log);
            if (!m) return c.nothing;
            CopyMatching(u.src, m);
            m.shaderKeywords = u.src.shaderKeywords;
            m.SetTexture("_Mask2D", AssetDatabase.LoadAssetAtPath<Texture2D>(u.path));
            var wr = u.maskWorldRect;
            m.SetVector("_Mask2DRect", new Vector4(wr.x, wr.y, wr.width, wr.height));
            m.renderQueue = 3000;   // sort with the sprites (sorting layer / order only apply inside one queue)
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material CharacterMaterial(Material src, Ctx c)
        {
            if (!src) return src;
            if (src.renderQueue > 2500 && src.renderQueue <= 3000) return src;
            if (c.charMats.TryGetValue(src, out var m)) return m;
            EnsureFolder(MatDir + "/Characters");
            string path = $"{MatDir}/Characters/{Sanitize(src.name)}_2D.mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
            else { m.shader = src.shader; m.CopyPropertiesFromMaterial(src); }
            m.shaderKeywords = src.shaderKeywords;
            m.renderQueue = 3000;
            EditorUtility.SetDirty(m);
            c.charMats[src] = m;
            return m;
        }

        // ================================================================== painter's order

        static void Sort2D(FLLevelSegment seg, List<Unit> units, List<Renderer> dynamicRenderers, List<ParticleSystemRenderer> particles, Ctx c)
        {
            var list = new List<PItem>();
            // static pieces: exactly the 3D draw order
            foreach (var u in units)
            {
                // active connectors are in their post-Start state (SimulateStart) and baked as context: their 3D queue
                // order is exact (e.g. q2999 joints under the q3000/3001 pipe bodies, whose depth-cut keeps the rings on top)
                if (u.output == null || u.hose || (u.connRoot && !u.active)) continue;
                list.Add(UnitItem(u, c));
            }
            // inactive connector visuals (hidden by RefreshConnectorVisuals): one block per connector node
            foreach (var g in units.Where(u => u.output != null && u.connRoot && !u.hose && !u.active).GroupBy(u => u.connRoot))
            {
                var items = g.Select(u => UnitItem(u, c)).ToList();
                Insert(list, items, g.Average(u => u.dist), Union(g.Select(u => Rect2D(u.wb))));
            }
            // particles already in the scene (tank bubbles)
            foreach (var pr in particles)
            {
                if (!pr) continue;
                var p = pr.transform.position;
                var pipe = pr.GetComponentInParent<FLPipe>(true);
                var it = new PItem
                {
                    name = pr.name, cat = pipe && !pipe.isHose ? Cat.Water : Cat.Background, dist = FLSpriteBaker.ViewDistance(p),
                    apply = (l, o) => { pr.sortingLayerID = l; pr.sortingOrder = o; EditorUtility.SetDirty(pr); }
                };
                Insert(list, new List<PItem> { it }, it.dist, new Rect(p.x - 2f, p.y - 2f, 4f, 4f));
            }
            // hoses: tube (lane A Hose2D mesh) + its caps, at the depth of the tube's front surface
            foreach (var h in seg.hoses)
            {
                if (!h) continue;
                var items = new List<PItem> { HoseItem(h, c) };
                var parts = units.Where(u => u.output != null && u.hose == h).ToList();
                // caps over the tube end (3D: transparent caps drawn after the opaque tube, nearer -> on top)
                items.AddRange(parts.Select(u => UnitItem(u, c)));
                Vector3 a = h.firstPoint ? h.firstPoint.position : h.transform.position, b = h.lastPoint ? h.lastPoint.position : a;
                var front = new Vector3(h.transform.position.x, h.transform.position.y, (a.z + b.z) * 0.5f - h.largeRadius);
                float reach = h.maxDragDistance + h.largeRadius + 2.5f;
                var rect = new Rect(h.transform.position.x - reach, h.transform.position.y - reach, reach * 2f, reach * 2f);
                foreach (var u in parts) rect = Union(new[] { rect, Rect2D(u.wb) });
                Insert(list, items, FLSpriteBaker.ViewDistance(front), rect);
                // TubeShader pass 1: vertical shadow at z + _ShadowRangeZ (6), visible only where nothing nearer was drawn
                float shZ = h.material && h.material.HasProperty("_ShadowRangeZ") ? h.material.GetFloat("_ShadowRangeZ") : 6f;
                var sh = new PItem { name = h.name + " shadow", cat = Cat.Background, apply = (l, o) => SetHoseSorting(h, true, l, o, c) };
                Insert(list, new List<PItem> { sh }, FLSpriteBaker.ViewDistance(front + new Vector3(0f, 0f, h.largeRadius + shZ)), rect);
                // cap vertical shadows (Unlit_Outline_VerticalShadows pass 0 at z + _OutlineRange_Z): under anything nearer
                foreach (var u in parts.Where(p => p.shadowOutput))
                {
                    var so = u.shadowOutput;
                    var cp = u.r ? u.r.bounds.center : (Vector3)so.transform.position;
                    var csh = new PItem
                    {
                        name = so.name, cat = Cat.Background,
                        apply = (l, o) => { so.sortingLayerID = l; so.sortingOrder = o; EditorUtility.SetDirty(so); }
                    };
                    Insert(list, new List<PItem> { csh }, FLSpriteBaker.ViewDistance(cp + new Vector3(0f, 0f, u.shadowDepthZ)), rect);
                }
                WireHose(h, parts, c);
            }
            // characters and any other skinned mesh: block per FLCharacter (inner order = their 3D order)
            foreach (var g in dynamicRenderers.Where(r => r).GroupBy(r => (Object)r.GetComponentInParent<FLCharacter>(true) ?? r))
            {
                var rs = g.ToList();
                var sorted = rs.OrderBy(r => r.sharedMaterial ? r.sharedMaterial.renderQueue : 2000)
                               .ThenByDescending(r => FLSpriteBaker.ViewDistance(r.bounds.center)).ToList();
                var items = new List<PItem>();
                foreach (var r in sorted)
                {
                    var rr = r;
                    rr.sharedMaterials = rr.sharedMaterials.Select(m => CharacterMaterial(m, c)).ToArray();
                    items.Add(new PItem
                    {
                        name = rr.name, cat = Cat.Characters, dist = FLSpriteBaker.ViewDistance(rr.bounds.center),
                        apply = (l, o) => { rr.sortingLayerID = l; rr.sortingOrder = o; EditorUtility.SetDirty(rr); }
                    });
                }
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                Insert(list, items, FLSpriteBaker.ViewDistance(b.center), Rect2D(b));
            }

            // monotonic layers along the order, orders spaced OrderStep apart
            int cat = 0;
            var counts = new int[LayersBelowDefault.Length];
            foreach (var it in list)
            {
                cat = Mathf.Max(cat, (int)it.cat);
                counts[cat]++;
                c.order += OrderStep;
                it.apply(c.layers[LayersBelowDefault[cat]], c.order);
            }
            c.log.Add($"{seg.name}: {list.Count} sorted items, layers " +
                      string.Join(", ", LayersBelowDefault.Select((n, i) => $"{n} {counts[i]}")) + $", last order {c.order}");
            c.order += 100;   // gap between segments
        }

        static PItem UnitItem(Unit u, Ctx c)
        {
            var it = new PItem { name = u.r ? u.r.name : "?", cat = u.cat, dist = u.dist, rect = Rect2D(u.wb) };
            var o = u.output;
            var pipe = u.kind == Kind.Water ? u.pipe : null;
            it.apply = (l, ord) =>
            {
                if (o) { o.sortingLayerID = l; o.sortingOrder = ord; EditorUtility.SetDirty(o); }
                if (pipe && pipe.waterRenderer == o)
                {
                    pipe.fxSortingLayerId = l; pipe.fxSortingOrder = ord + 1;   // PipeMaskInfo.effect bubbles over the water
                    EditorUtility.SetDirty(pipe);
                }
            };
            return it;
        }

        static PItem HoseItem(FLCorrugatedHose h, Ctx c) => new PItem
        {
            name = h.name, cat = Cat.Hose, apply = (l, o) => SetHoseSorting(h, false, l, o, c)
        };

        /// <summary>Lane A names first (sortingLayerName2D / sortingOrder2D, shadow*), then the planned contract names.</summary>
        static void SetHoseSorting(FLCorrugatedHose h, bool shadow, int layerId, int order, Ctx c)
        {
            var so = new SerializedObject(h);
            if (shadow)
            {
                SetFirst(so, new[] { "shadowSortingLayerName2D", "hoseShadowSortingLayer" }, layerId, LayerName(c, layerId), c.log);
                SetFirst(so, new[] { "shadowSortingOrder2D", "hoseShadowSortingOrder" }, order, null, c.log);
            }
            else
            {
                SetFirst(so, new[] { "sortingLayerName2D", "hoseSortingLayer" }, layerId, LayerName(c, layerId), c.log);
                SetFirst(so, new[] { "sortingOrder2D", "hoseSortingOrder" }, order, null, c.log);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(h);
        }

        static string LayerName(Ctx c, int id)
        {
            foreach (var kv in c.layers) if (kv.Value == id) return kv.Key;
            return "Default";
        }

        /// <summary>Lane A fields of FLCorrugatedHose, written by name; a missing field is logged, never fatal.</summary>
        static void WireHose(FLCorrugatedHose h, List<Unit> parts, Ctx c)
        {
            var tube = h.material;   // TubeMaterial stays the 3D/source material (theme colours baked into it)
            Material m2d = null;
            var sh = Shader.Find("FlowLegend/Hose2D");
            if (!sh) c.log.Add($"{h.name}: shader FlowLegend/Hose2D missing - hose 2D material not created");
            else if (tube)
            {
                string path = $"{MatDir}/Hose2D_{Sanitize(tube.name)}.mat";
                m2d = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m2d) { m2d = new Material(sh); AssetDatabase.CreateAsset(m2d, path); }
                m2d.shader = sh;
                CopyMatching(tube, m2d);   // _Color1/_Color2/_OutlineColor/_ShadowColor, ranges
                m2d.renderQueue = 3000;    // sorting layer / order only apply inside one queue
                EditorUtility.SetDirty(m2d);
            }
            // the cap sprites already hold the connected / default look; a 3D material swap would break the sprite
            h.connectedMaterial = null;
            EditorUtility.SetDirty(h);
            var so = new SerializedObject(h);
            SetFirst(so, new[] { "render2D" }, 1, null, c.log);
            var sr = h.startConnectorMesh as SpriteRenderer;
            var mr = h.movableConnectorMesh as SpriteRenderer;
            if (m2d)
            {
                if (so.FindProperty("material2D") != null) SetRef(so, "material2D", m2d, c.log);
                else { so.ApplyModifiedPropertiesWithoutUndo(); h.material = m2d; so.Update(); }   // contract: hose material = Hose2D
            }
            // start cap = connected look (baked with connectedMaterial), movable cap = default look
            SetFirstRef(so, new[] { "connectedSprite", "startConnectorSprite" }, sr ? sr.sprite : null, c.log);
            if (so.FindProperty("movableConnectorSprite") != null) SetRef(so, "movableConnectorSprite", mr ? mr.sprite : null, c.log);
            so.ApplyModifiedPropertiesWithoutUndo();
            if (!sr || !mr) c.log.Add($"{h.name}: cap sprite missing (start {(bool)sr}, movable {(bool)mr})");
        }

        static void SetFirst(SerializedObject so, string[] fields, int value, string asString, List<string> log)
        {
            foreach (var f in fields) if (so.FindProperty(f) != null) { SetProp(so, f, value, asString, log); return; }
            log.Add($"{so.targetObject.name}: none of FLCorrugatedHose.{string.Join("/", fields)} exists (lane A) - skipped");
        }

        static void SetFirstRef(SerializedObject so, string[] fields, Object value, List<string> log)
        {
            foreach (var f in fields) if (so.FindProperty(f) != null) { SetRef(so, f, value, log); return; }
            log.Add($"{so.targetObject.name}: none of FLCorrugatedHose.{string.Join("/", fields)} exists (lane A) - skipped");
        }

        static void SetProp(SerializedObject so, string field, int value, string asString, List<string> log)
        {
            var p = so.FindProperty(field);
            if (p == null) { log.Add($"{so.targetObject.name}: FLCorrugatedHose.{field} not found (lane A) - skipped"); return; }
            switch (p.propertyType)
            {
                case SerializedPropertyType.Boolean: p.boolValue = value != 0; break;
                case SerializedPropertyType.Integer: case SerializedPropertyType.LayerMask: p.intValue = value; break;
                case SerializedPropertyType.String: p.stringValue = asString ?? value.ToString(); break;
                default: log.Add($"FLCorrugatedHose.{field}: unexpected type {p.propertyType}"); break;
            }
        }

        static void SetRef(SerializedObject so, string field, Object value, List<string> log)
        {
            var p = so.FindProperty(field);
            if (p == null) { log.Add($"{so.targetObject.name}: FLCorrugatedHose.{field} not found (lane A) - skipped"); return; }
            if (p.propertyType == SerializedPropertyType.ObjectReference) p.objectReferenceValue = value;
            else log.Add($"FLCorrugatedHose.{field}: not an object reference ({p.propertyType})");
        }

        /// <summary>
        /// Inserts a block where its camera depth agrees best with the overlapping items already ordered: cost = items
        /// in front of it (nearer) left before it + items behind it left after it. Ties go last (drawn on top).
        /// </summary>
        static void Insert(List<PItem> list, List<PItem> block, float dist, Rect rect)
        {
            if (block.Count == 0) return;
            const float eps = 0.05f;
            foreach (var b in block) { if (b.dist == 0f) b.dist = dist; if (b.rect.width <= 0f) b.rect = rect; }
            int n = list.Count;
            var front = new int[n + 1];   // prefix: overlapping nearer items in [0, i)
            var behind = new int[n + 1];  // suffix: overlapping farther items in [i, n)
            for (int i = 0; i < n; i++)
            {
                bool ov = list[i].rect.Overlaps(rect);
                front[i + 1] = front[i] + (ov && list[i].dist < dist - eps ? 1 : 0);
            }
            for (int i = n - 1; i >= 0; i--)
            {
                bool ov = list[i].rect.Overlaps(rect);
                behind[i] = behind[i + 1] + (ov && list[i].dist > dist + eps ? 1 : 0);
            }
            int best = n, bestCost = int.MaxValue;
            for (int i = 0; i <= n; i++)
            {
                int cost = front[i] + behind[i];
                if (cost <= bestCost) { bestCost = cost; best = i; }
            }
            list.InsertRange(best, block);
        }

        static Rect Union(IEnumerable<Rect> rs)
        {
            bool any = false; Rect u = default;
            foreach (var r in rs) { if (!any) { u = r; any = true; } else u = Rect.MinMaxRect(Mathf.Min(u.xMin, r.xMin), Mathf.Min(u.yMin, r.yMin), Mathf.Max(u.xMax, r.xMax), Mathf.Max(u.yMax, r.yMax)); }
            return u;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
