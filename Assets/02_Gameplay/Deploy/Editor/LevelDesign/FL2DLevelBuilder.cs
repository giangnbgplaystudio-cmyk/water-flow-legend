using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FlowLegend.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// Builds playable 2D scenes from level assets (FLLevelData) and the baked 2D piece prefabs (FLPieceDefinition.prefab2D,
    /// Res/Prefabs/FlowLegend/&lt;Category&gt;): one prefab copy per placed piece, posed from the expanded node data (FLLevelExpander), gameplay
    /// fields that differ per placement (liquid converter, hose settings, final connectors, colliders) written on top, then
    /// characters (Characters/FlowLegend/Prefab2D), scene services (camera, audio, VFX hub, HUD, tutorial, result) and the
    /// painter's order (FL2DSorter). No sprite bake, no 3D asset.
    /// </summary>
    public static class FL2DLevelBuilder
    {
        public const string GameScenePath = FLPaths.GamePlayScene;
        public const string Level1Path = FLLevelSceneBuilder.LevelsDir + "/Level_001_Original.asset";
        const string CharPrefabDir = FLPaths.CharacterPrefabs2DFL;
        const string AudioDir = FLPaths.AudioFL;
        const string VfxDir = FLPaths.VfxFL;
        const string LiquidDropMatPath = VfxDir + "/Materials/FL_LiquidDropCutout.mat";
        const string LiquidFieldMatPath = VfxDir + "/Materials/FL_LiquidField.mat";
        const string LiquidCompositeMatPath = VfxDir + "/Materials/FL_LiquidComposite.mat";
        const float BackWallZ = 50f;   // RECOVERED ThemeInfluencedObject BackWall literal 0x42480000 @0x111DB0C
        const int ThemeBackWall = 1;

        /// <summary>true: a placed piece is its prefab as authored (art, child poses, colliders); the level data only places the
        /// piece root and drives the nodes it explicitly controls (rotationNode, hose finish nodes, FLNodeOverride.setPose).
        /// false: legacy, every node's name / TRS and the template colliders are written from the definition.</summary>
        public static bool UsePrefabPose = true;

        [MenuItem("FlowLegend/Rebuild Level 1 Scene 2D")]
        public static void RebuildLevel1()
        {
            var level = AssetDatabase.LoadAssetAtPath<FLLevelData>(Level1Path);
            if (!level) { Debug.LogError("[FL2DLevelBuilder] missing " + Level1Path); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var errors = new List<string>();
            var log = BuildScene(level, null, GameScenePath, errors);
            if (errors.Count == 0) Debug.Log("[FL2DLevelBuilder] " + GameScenePath + "\n" + log);
            else Debug.LogError("[FL2DLevelBuilder] build failed\n" + log);
        }

        // ================================================================== scene

        /// <summary>New scene (Single) with the given segments of the level (null = all); saved to scenePath unless null.
        /// Errors are added to errors (scene not saved then). Returns the log.</summary>
        public static string BuildScene(FLLevelData level, int[] segmentIndices, string scenePath, List<string> errors)
        {
            var log = new List<string>();
            string levelName = level.name;   // the level asset can be unloaded during the build (UI builders reload assets)
            var idx = segmentIndices ?? Enumerable.Range(0, level.segments.Count).ToArray();
            var data = new List<(FLSegmentData seg, SegData sd, FLExpandMap map)>();
            foreach (var i in idx)
            {
                if (i < 0 || i >= level.segments.Count) { errors.Add($"segment index {i} out of range"); continue; }
                var l = new List<string>();
                var sd = FLLevelExpander.Expand(level.segments[i], out var map, l);
                if (sd == null) errors.AddRange(l); else data.Add((level.segments[i], sd, map));
            }
            if (data.Count == 0 && errors.Count == 0) errors.Add("no segment to build");
            if (errors.Count > 0) return string.Join("\n", errors);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = BuildCamera();
            BuildLight();
            var audioGo = new GameObject("Audio");
            var sfx = audioGo.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            var vfx = BuildVfxAudio(cam, sfx);
            var levelGo = new GameObject(string.IsNullOrEmpty(level.levelObjectName) ? "Level_1" : level.levelObjectName);
            var flLevel = levelGo.AddComponent<FLLevel>();
            flLevel.levelNumber = level.levelNumber;
            flLevel.nextSegmentDelay = level.nextSegmentDelay;
            var segs = new List<FLLevelSegment>();
            foreach (var (seg, sd, map) in data)
            {
                var root = BuildSegment(seg, sd, map, log, errors, out var ls, out _);
                if (!root) continue;
                root.transform.SetParent(levelGo.transform, false);
                ls.targetCamera = cam;
                ls.sfx = sfx;
                // hose / win sounds are played by FLVfxAudio and FLHud
                ls.connectGood = null; ls.connectBad = null; ls.hoseGrab = null; ls.winClip = null;
                SpawnCharacters(ls, sfx, log);
                SimulateStart(ls, log);
                segs.Add(ls);
                log.Add($"{sd.name}: pieces={seg.pieces.Count} nodes={sd.nodes.Length} pipes={sd.pipes.Length} hoses={sd.hoses.Length}");
            }
            if (errors.Count > 0) return string.Join("\n", log.Concat(errors));
            flLevel.segments = segs.ToArray();

            var layers = FL2DSorter.EnsureSortingLayers(log);
            int order = 0;
            foreach (var s in segs) AlignSeamClamps(s.transform);
            foreach (var s in segs) log.Add(FL2DSorter.Sort(s, layers, ref order));
            foreach (var s in segs) ApplyViewHelpers(s.gameObject);

            for (int i = 1; i < segs.Count; i++) segs[i].gameObject.SetActive(false);
            if (segs.Count > 0) segs[0].FitCamera();
            cam.cullingMask &= ~(1 << 5);   // UI layer is rendered by the UICamera (Gui_UIManager)
            var hud = FlowLegendUiBuilder.BuildInGameHud(flLevel, sfx);
            hud.segmentWinClip = LoadClip("WinBells06");
            FlowLegendResultTutorialBuilder.BuildTutorial(hud.transform.parent, flLevel);
            FlowLegendResultTutorialBuilder.BuildLevelResult(hud.transform.parent, flLevel);
            vfx.level = flLevel;
            var uiCamGo = GameObject.Find("UICamera");
            if (uiCamGo) vfx.uiCamera = uiCamGo.GetComponent<Camera>();
            vfx.uiReferenceHeight = 2208f;   // RECOVERED: Gui_UIManager CanvasScaler reference 1242x2208 (UI VFX authored in canvas px)
            if (!string.IsNullOrEmpty(scenePath))
            {
                FLLevelSceneBuilder.EnsureFolder(Path.GetDirectoryName(scenePath).Replace('\\', '/'));
                EditorSceneManager.SaveScene(scene, scenePath);
            }
            log.Insert(0, $"Built 2D level {levelName} ({segs.Count} segments)");
            return string.Join("\n", log);
        }

        /// <summary>FLSinusoidMask2D / FLVerticalShadow2D follow their transforms at runtime; refresh them for edit-mode views.</summary>
        public static void ApplyViewHelpers(GameObject root)
        {
            foreach (var m in root.GetComponentsInChildren<FLSinusoidMask2D>(true)) m.Apply();
            foreach (var v in root.GetComponentsInChildren<FLVerticalShadow2D>(true)) v.Apply();
        }

        // ================================================================== segment

        /// <summary>One segment in the active scene. gos[i] = GameObject of expanded node i. Null (errors added) when a
        /// placed piece has no 2D prefab.</summary>
        internal static GameObject BuildSegment(FLSegmentData seg, SegData sd, FLExpandMap map, List<string> log, List<string> errors,
                                                out FLLevelSegment level, out GameObject[] gos)
        {
            level = null;
            gos = new GameObject[sd.nodes.Length];
            gos[0] = new GameObject(sd.nodes[0].name);
            gos[1] = new GameObject(sd.nodes[1].name);
            gos[1].transform.SetParent(gos[0].transform, false);
            foreach (var p in seg.pieces)
            {
                var def = p.piece;
                if (!def || !def.prefab2D) { errors.Add($"{sd.name}: piece {p.nodeName} ({(def ? def.id : "null")}) has no 2D prefab"); continue; }
                int b = map.pieceBase[p.uid];
                var inst = (GameObject)Object.Instantiate(def.prefab2D);
                var pn = inst.GetComponent<FLPieceNodes>();
                if (!pn || pn.nodes.Length != def.nodes.Count) { errors.Add($"{def.id}: prefab2D node list does not match the definition"); Object.DestroyImmediate(inst); continue; }
                // a null entry = a node the art no longer needs (deleted shadow / baked part); the level data never references those
                for (int i = 0; i < pn.nodes.Length; i++) gos[b + i] = pn.nodes[i] ? pn.nodes[i].gameObject : null;
                Object.DestroyImmediate(pn);
                inst.transform.SetParent(gos[sd.nodes[b].parent].transform, false);
            }
            var built = gos;
            if (!gos[0] || !gos[1] || seg.pieces.Any(p => p.piece && p.piece.prefab2D && map.pieceBase.TryGetValue(p.uid, out int pb) && !built[pb]))
            {
                foreach (var g in gos) if (g && !g.transform.parent) Object.DestroyImmediate(g);
                if (gos[0]) Object.DestroyImmediate(gos[0]);
                return null;
            }

            // pose: the level data places each piece root and the nodes it explicitly drives; the rest keep the prefab's pose
            var driven = new HashSet<int> { 0, 1 };
            foreach (var p in seg.pieces)
            {
                if (!p.piece || !map.pieceBase.TryGetValue(p.uid, out int b)) continue;
                driven.Add(b);
                if (p.piece.rotationNode > 0) driven.Add(b + p.piece.rotationNode);
                if (p.piece.IsHose && p.piece.hose != null) { driven.Add(b + p.piece.hose.finishNode); driven.Add(b + p.piece.hose.finishDirectionNode); }
                if (p.overrides != null) foreach (var ov in p.overrides) if (ov != null && ov.setPose) driven.Add(b + ov.localNode);
            }
            for (int i = 0; i < sd.nodes.Length; i++)
            {
                if (!gos[i] || UsePrefabPose && !driven.Contains(i)) continue;
                var n = sd.nodes[i];
                var t = gos[i].transform;
                gos[i].name = n.name;
                t.localPosition = new Vector3(n.pos[0], n.pos[1], n.pos[2]);
                t.localRotation = new Quaternion(n.rot[0], n.rot[1], n.rot[2], n.rot[3]);
                t.localScale = new Vector3(n.scale[0], n.scale[1], n.scale[2]);
            }
            // ThemeInfluencedObject BackWall (Awake in the original): world z = 50
            if (sd.inlineThemes != null)
                foreach (var th in sd.inlineThemes)
                    if (th.type == ThemeBackWall && th.node >= 0 && th.node < gos.Length && gos[th.node])
                    {
                        var t = gos[th.node].transform; var wp = t.position;
                        t.position = new Vector3(wp.x, wp.y, BackWallZ);
                    }
            // colliders (BoxCollider2D per node: floor, puddles, water colliders): authored in the prefabs; legacy path writes the template's
            if (!UsePrefabPose && sd.inlineColliders != null)
                foreach (var c in sd.inlineColliders)
                {
                    if (c == null || c.node < 0 || c.node >= gos.Length) continue;
                    var go = gos[c.node];
                    go.layer = c.layer;
                    var bc = go.GetComponent<BoxCollider2D>() ?? go.AddComponent<BoxCollider2D>();
                    bc.offset = new Vector2(c.offset[0], c.offset[1]);
                    bc.size = new Vector2(c.size[0], c.size[1]);
                    bc.isTrigger = c.trigger != 0;
                    bc.enabled = c.enabled != 0;
                }

            // connectors
            var conns = new Dictionary<int, FLConnector>();
            foreach (var c in sd.connectors)
            {
                var fc = gos[c.node].GetComponent<FLConnector>() ?? gos[c.node].AddComponent<FLConnector>();
                fc.isPipeConnector = c.isPipeConnector; fc.isMovableConnector = c.isMovable; fc.isFinal = false;
                conns[c.node] = fc;
            }
            // pipes (component wiring is in the prefab; the converter is per placement)
            var pipes = new List<FLPipe>();
            foreach (var p in sd.pipes)
            {
                var fp = gos[p.node].GetComponent<FLPipe>();
                if (!fp) { errors.Add($"{sd.name}: no FLPipe on {gos[p.node].name}"); continue; }
                fp.liquidConverter = (LiquidType)p.liquidConverter;
                pipes.Add(fp);
            }
            // hoses (placement settings)
            var hoses = new List<FLCorrugatedHose>();
            foreach (var h in sd.hoses)
            {
                var fh = gos[h.node].GetComponent<FLCorrugatedHose>();
                if (!fh) { errors.Add($"{sd.name}: no FLCorrugatedHose on {gos[h.node].name}"); continue; }
                fh.minDragDistance = h.minDragDistance; fh.maxDragDistance = h.maxDragDistance; fh.minOffsetFromStart = h.minOffsetFromStart;
                fh.isLengthDynamic = h.isLengthDynamic; fh.dynamicLengthMultiplier = h.dynamicLengthMultiplier;
                fh.meshSegmentsCount = h.meshSegmentsCount; fh.nodesCount = h.nodesCount;
                fh.largeRadius = h.largeRadius; fh.smallRadius = h.smallRadius; fh.maxStartDirectionOffset = h.maxStartDirectionOffset;
                fh.splinePrecission = h.splinePrecission;
                fh.realToAverageLerpCoeff = h.realToAverageLerpCoeff; fh.inertiaCoeff = h.inertiaCoeff;
                if (sd.movement != null)
                    foreach (var mv in sd.movement) if (mv.node == h.lastPoint) { fh.returnTime = mv.returnTime; fh.boundAngle = mv.boundAngle; }
                hoses.Add(fh);
            }
            for (int i = 0; i < sd.nodes.Length; i++) if (gos[i]) gos[i].SetActive(sd.nodes[i].active);

            // level
            var gs = gos;
            level = gos[0].AddComponent<FLLevelSegment>();
            level.orthoSizeMode = (FLLevelSegment.OrthoSizeMode)sd.orthoSizeMode;
            level.cameraOrthosize = sd.cameraOrthosize;
            level.menuCameraOrthosizeOffset = sd.menuCameraOrthosizeOffset;
            level.cameraBounds = Array.ConvertAll(sd.cameraBoundsNodes ?? Array.Empty<int>(), k => gs[k].transform);
            level.tutorialTextRoot = sd.tutorialTextNode >= 0 ? gos[sd.tutorialTextNode].transform : null;
            level.startLiquidType = (LiquidType)sd.startLiquidType;
            level.finalConnectors = Array.ConvertAll(sd.finalConnectorNodes ?? Array.Empty<int>(), k => conns.TryGetValue(k, out var cc) ? cc : null);
            foreach (var f in level.finalConnectors) if (f) f.isFinal = true;
            level.pipes = pipes.ToArray();
            level.hoses = hoses.ToArray();
            return gos[0];
        }

        /// <summary>Runs FLLevelSegment.Start (ends, static links, RefreshConnectorVisuals) in the editor; camera pose
        /// restored. Connector visuals are only ever set there, so the saved scene (and any edit-mode view) starts in
        /// the state the runtime makes.</summary>
        internal static void SimulateStart(FLLevelSegment seg, List<string> log)
        {
            var cam = seg.targetCamera ? seg.targetCamera : Camera.main;
            var camPos = cam ? cam.transform.position : Vector3.zero;
            float camSize = cam ? cam.orthographicSize : 0f;
            var m = typeof(FLLevelSegment).GetMethod("Start", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            try
            {
                if (m != null) m.Invoke(seg, null);
                else log?.Add("WARNING: FLLevelSegment.Start not found: connector visuals left in their template state");
            }
            finally
            {
                if (cam) { cam.transform.position = camPos; cam.orthographicSize = camSize; }
            }
        }

        // ================================================================== characters

        /// <summary>Guy_Plumber at PlumberSpawnPoint, Girl_Brunette at GirlTransform (2D prefabs: states, emotions and
        /// sprite-queue materials baked in; the voice source is the scene's).</summary>
        static void SpawnCharacters(FLLevelSegment seg, AudioSource voice, List<string> log)
        {
            var director = seg.gameObject.AddComponent<FLSegmentCharacters>();
            foreach (var t in seg.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "PlumberSpawnPoint") director.plumber = MakeCharacter("Guy_Plumber", t, voice, log);
                else if (t.name == "GirlTransform") director.girl = MakeCharacter("Girl_Brunette", t, voice, log);
            }
            if (director.plumber) PlaceCharacterArt(director.plumber, seg.transform);
        }

        /// <summary>FLCharacterArt2D (Guy_Plumber man_1 / man_2): the hose start next to the character decides where the art
        /// stands - hands on the plain pipe beside the c_1 plate, pipe axis at hand height. Only the art node moves; the
        /// character root (colliders, spawn point) keeps its place.</summary>
        /// <summary>Two pieces meeting at a seam each bring a clamp ("Clamp" art child of their pipe-segment connector, centred
        /// on a 0.31 seam): when the real gap differs both would show, offset. Both clamps of a seam move to its middle so
        /// they draw as one. Only the art child moves; the connectors keep their place.</summary>
        internal static void AlignSeamClamps(Transform root)
        {
            // art centre (the clamp sprite's pivot sits off-centre, on the connector)
            Vector2 Centre(Transform t) { var r = t.GetComponent<SpriteRenderer>(); return r && r.sprite ? (Vector2)t.TransformPoint(r.sprite.bounds.center) : (Vector2)t.position; }
            var clamps = new List<Transform>();
            foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
                if (sr.name == "Clamp" && sr.transform.parent) { sr.transform.localPosition = Vector3.zero; clamps.Add(sr.transform); }
            var used = new HashSet<Transform>();
            foreach (var a in clamps)
            {
                if (used.Contains(a) || !a.gameObject.activeInHierarchy) continue;
                Transform best = null; float bd = 0.3f;
                foreach (var b in clamps)
                {
                    if (b == a || used.Contains(b) || !b.gameObject.activeInHierarchy) continue;
                    if (Vector2.Dot(a.parent.up, b.parent.up) > -0.9f) continue;
                    float d = Vector2.Distance(Centre(a), Centre(b));
                    if (d < bd) { bd = d; best = b; }
                }
                if (!best) continue;
                used.Add(a); used.Add(best);
                Vector3 half = (Vector3)((Centre(best) - Centre(a)) * 0.5f);
                a.position += half;
                best.position -= half;
                EditorUtility.SetDirty(a); EditorUtility.SetDirty(best);
            }
        }

        internal static void PlaceCharacterArt(FLCharacter c, Transform segRoot)
        {
            var art = c.GetComponentInChildren<FLCharacterArt2D>(true);
            if (!art || !art.visual) return;
            var feet = art.visual.position;
            float s = Mathf.Abs(art.visual.lossyScale.y) / Mathf.Max(1e-3f, Mathf.Abs(art.visual.localScale.y));   // parent scale
            float handsH = art.handsHeight * s, half = art.handsHalfWidth * s;
            foreach (var h in segRoot.GetComponentsInChildren<FLCorrugatedHose>(true))
            {
                if (!h.startConnectorMesh || !h.firstPoint || !h.firstDirection) continue;
                var c1 = h.startConnectorMesh.transform.position;
                if (Mathf.Abs(c1.x - feet.x) > half + 0.6f || Mathf.Abs(c1.y - feet.y) > handsH * 1.6f) continue;
                var wallOut = FLCorrugatedHose.ComputeWallOut(h.firstPoint, h.firstDirection);
                float side = Mathf.Abs(wallOut.x) > 0.5f ? Mathf.Sign(wallOut.x) : 1f;
                feet.x = c1.x - side * (half + 0.45f);
                feet.y = c1.y - handsH;
                break;
            }
            var delta = feet - art.visual.position;
            art.visual.position = feet;
            EditorUtility.SetDirty(art.visual);
            // the character's water collider follows its art
            var wc = c.transform.Find("Water_Collider");
            if (wc) { wc.position += delta; EditorUtility.SetDirty(wc); }
        }

        static FLCharacter MakeCharacter(string prefab, Transform at, AudioSource voice, List<string> log)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{CharPrefabDir}/{prefab}.prefab");
            if (!src) { log.Add("ERROR missing character prefab " + prefab); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, at);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            var c = go.GetComponent<FLCharacter>();
            if (c) c.voice = voice;
            return c;
        }

        // ================================================================== scene services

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

        /// <summary>Directional light of level0 (RECOVERED): the character hat / hair meshes use lit materials.</summary>
        static void BuildLight()
        {
            var go = new GameObject("Directional Light");
            go.transform.SetPositionAndRotation(new Vector3(0, 50, 0), new Quaternion(0.2199739f, 0.2907716f, -0.2787007f, 0.8884759f));
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional; l.color = Color.white; l.intensity = 1f; l.shadows = LightShadows.None;
        }

        static GameObject LoadVfx(string name)
        {
            foreach (var g in AssetDatabase.FindAssets(name + " t:Prefab", new[] { VfxDir }))
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                if (Path.GetFileNameWithoutExtension(p) == name) return AssetDatabase.LoadAssetAtPath<GameObject>(p);
            }
            Debug.LogWarning("[FL2DLevelBuilder] missing VFX prefab " + name);
            return null;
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
            v.hoseLeakWater = LoadVfx("VFX_Hose_Water_PR");   // PlumberRush copy of the original (colours, scale, glow + badge)
            v.pipeLeakWater = LoadVfx("VFX_Pipe_Water_PR");
            v.finalBubbles = LoadVfx("VFX_Final_Bubbles");
            v.pipeConnectWater = LoadVfx("VFX_PipeConnect_Water");
            v.pipeConnectEmpty = LoadVfx("VFX_PipeConnect_Empty");
            v.liquidDropMaterial = AssetDatabase.LoadAssetAtPath<Material>(LiquidDropMatPath);
            v.liquidFieldMaterial = AssetDatabase.LoadAssetAtPath<Material>(LiquidFieldMatPath);
            v.liquidCompositeMaterial = AssetDatabase.LoadAssetAtPath<Material>(LiquidCompositeMatPath);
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
    }
}
