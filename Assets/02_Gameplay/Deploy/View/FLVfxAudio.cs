using System;
using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend
{
    /// <summary>
    /// VFX + audio facade for the Flow Legends rebuild. Call the Play*/Start*/Stop* methods from gameplay code
    /// (or call Bind(segment) to drive it from FLLevelSegment's public events).
    /// Prefabs: Assets/02_Gameplay/Res/VFX/FlowLegend/Prefabs (copied from the AssetRipper rip, original GUIDs).
    /// Clips:   Assets/02_Gameplay/Res/Audio/FlowLegend. Event map: Docs/FlowLegendReference/event_audio_map.csv.
    /// Numbers: Docs/FlowLegendReference/VFX_AUDIO_HOSE.md.
    ///
    /// The original water stream (LiquidSource + LiquidParticle + CameraLiquidRender metaball pass) is script-driven;
    /// those scripts were stripped from the copied prefabs. This class re-emits VFX_Liquid_Particle with the recovered
    /// LiquidSource / LiquidParticle logic (armeabi-v7a disasm, see Emit/TickLiquid), drawn with a per-sprite alpha
    /// threshold (liquidDropMaterial) instead of the unrecovered metaball composite.
    /// </summary>
    public class FLVfxAudio : MonoBehaviour
    {
        public static FLVfxAudio Instance { get; private set; }

        // ------------------------------------------------------------------ VFX prefabs
        [Header("VFX prefabs (Res/VFX/FlowLegend/Prefabs)")]
        public GameObject showerWater;          // VFX_Shower_Water        RECOVERED: Resources "VFX/InGame/VFX_" + "Shower_" + liquid
        public GameObject hoseLeakWater;        // VFX_Hose_Water          RECOVERED: "VFX/InGame/VFX_" + "Hose_" + liquid (open hose end)
        public GameObject pipeLeakWater;        // VFX_Pipe_Water          RECOVERED: "VFX/InGame/VFX_" + "Pipe_" + liquid (open pipe end)
        public GameObject finalBubbles;         // VFX_Final_Bubbles       RECOVERED: literal "Final_Bubbles"
        public GameObject pipeConnectWater;     // VFX_PipeConnect_Water   RECOVERED: "VFX/InGame/ConnectEffects/VFX_" + "PipeConnect_Water"
        public GameObject pipeConnectEmpty;     // VFX_PipeConnect_Empty   RECOVERED: LoadConnectEffect(None) when neither end IsPouring
        public GameObject connectPreview;       // VFX_Connector_Preview_Connection
        public GameObject connectorStar;        // VFX_ConnectorStar       RECOVERED: HoseConnectorTweener.VFXStarEffect
        public GameObject valveConnection;      // VFX_Valve_Connection
        public GameObject confettiSegment;      // VFX_UI_Confetti_00      RECOVERED path "VFX/Ui/VFX_"; segment use ESTIMATED
        public GameObject confettiLevel;        // VFX_UI_Confetti_01      level-result use ESTIMATED
        public GameObject fiesta;               // VFX_UI_Fiesta
        public GameObject liquidParticle;       // VFX_Liquid_Particle     RECOVERED: LiquidSource.particleSystemInfo.particle
        // ESTIMATED: metaball composite (CameraLiquidRender @0x105B814) not recovered; FlowLegend/LiquidDropCutout
        // thresholds each sprite at alpha ~0.5, which gives the MEASURED drop size (~0.65 u at scale 2) and crisp edge.
        public Material liquidDropMaterial;
        // Metaball pass (CameraLiquidRender port, FLLiquidComposite): drops accumulate into a field RT, thresholded over the
        // game view. When both are set the per-sprite cutout above is not used.
        public Material liquidFieldMaterial, liquidCompositeMaterial;
        // MEASURED vid2 frames 120-290: drop body colour (60, 218, 253) (ours was (44, 244, 255) with the 30% light mix)
        public Color liquidDropColor = new Color(60f / 255f, 218f / 255f, 253f / 255f, 1f);

        [Header("Placement")]
        public Camera vfxCamera;
        public Camera uiCamera;   // Gui_UIManager UICamera (renders layer UI)
        // MEASURED: confetti pieces in L1_j_level_completed_result_t38.6.png are ~0.55x the size our canvas mapping gives
        // (UIParticle's own scale value is not recovered).
        public float uiParticleSizeScale = 0.55f;
        public FLLevel level;     // LevelCompleted → PlayLevelWin (confetti + fiesta + win sounds)
        // ESTIMATED: the VFX_UI_* prefabs were authored in canvas pixels (root scale 100..200, UIParticle).
        // World scale = 2 * orthoSize / uiReferenceHeight maps them onto the gameplay ortho camera.
        public float uiReferenceHeight = 1920f;
        public float uiVfxDistance = 10f;
        public float uiVfxLifetime = 6f;        // ESTIMATED
        // RECOVERED: WaterEffectsManager.DelayBeforeDestroy = 3 (const)
        public float oneShotLifetime = 3f;
        // RECOVERED: HoseConnector.<TryConnect>b__76_0 @0x10D6FF8: Object.Destroy(go, 2.0f)
        public float connectEffectLifetime = 2f;

        // ------------------------------------------------------------------ liquid stream (LiquidSource)
        [Serializable]
        public struct LiquidStreamSettings
        {
            public float rate, speed, angleVariance, life, startScale, endScale, spawnRadius, additionalGravity;
        }

        [Header("LiquidSource (RECOVERED raw MB data, resources.assets)")]
        // RECOVERED: VFX_Shower_Water/root/VFX_Liquid  (pid 470923)
        public LiquidStreamSettings showerStream = new LiquidStreamSettings
            { rate = 60f, speed = 8f, angleVariance = 15f, life = 1.5f, startScale = 2.5f, endScale = 1f, spawnRadius = 0.1f, additionalGravity = 0f };
        // RECOVERED: VFX_Hose_Water/VFX_Liquid  (pid 486294)
        public LiquidStreamSettings hoseStream = new LiquidStreamSettings
            { rate = 60f, speed = 8f, angleVariance = 15f, life = 0.9f, startScale = 2f, endScale = 1f, spawnRadius = 0.1f, additionalGravity = 0f };
        // RECOVERED: VFX_Pipe_Water/VFX_Liquid  (pid 466446)
        public LiquidStreamSettings pipeStream = new LiquidStreamSettings
            { rate = 60f, speed = 8f, angleVariance = 15f, life = 0.9f, startScale = 2.5f, endScale = 1f, spawnRadius = 0.1f, additionalGravity = 0f };

        [Header("Data_Liquids liquidColors[Water] (RECOVERED resources.assets#413752)")]
        public Color liquidBase = new Color(0f, 0.8865156f, 1f, 1f);
        public Color liquidLight = new Color(0.5747152f, 0.990566f, 0.9724855f, 1f);
        public float liquidColorVariance = 0.1f;
        // ESTIMATED: Data_Liquids has no dark colour; LiquidParticle.mat default is black. Darkened base instead.
        public Color liquidDark = new Color(0f, 0.45f, 0.62f, 1f);

        // ------------------------------------------------------------------ audio
        [Header("Audio sources (created if empty)")]
        public AudioSource sfx;
        public AudioSource hoseLoopSource;
        public AudioSource waterLoopSource;
        public AudioSource musicSource;

        [Header("Hose clips")]
        public AudioClip hoseDragLoop;          // gofra_loop   (key "hose", loop, vol 1)          RECOVERED
        public AudioClip[] grabVoices;          // male_voice_small_reaction_gofra_take_02..08     RECOVERED keys
        [Range(0f, 1f)] public float grabVoiceChance = 0.35f;   // ESTIMATED
        public AudioClip hoseConnect;           // Pop          (key "pop")                        mapping ESTIMATED
        public AudioClip hoseCollision;         // gofra_collision (HoseKickedSoundConfig)
        public AudioClip hoseReturn;            // ESTIMATED: none in the table; left empty by default
        // RECOVERED: HoseSoundHandler.sensitivity = 0.05 (all hoses in P_1..P_3). Semantics ESTIMATED:
        // the drag loop plays while pointer speed (screen heights / s) exceeds this value, pauses otherwise.
        public float hoseSoundSensitivity = 0.05f;

        [Header("Water clips")]
        public AudioClip waterLoop;             // Water        (key "water", vol 0.7, loop)       RECOVERED
        public float waterLoopVolume = 0.7f;
        public AudioClip shower;                // Shower       (key "shower", vol 0.6, no loop)   RECOVERED
        public float showerVolume = 0.6f;
        public AudioClip[] pipeFilled;          // tube_full_up_01..05 (vol 0.7)                   RECOVERED keys
        public float pipeFilledVolume = 0.7f;
        public AudioClip waterDrip;             // water_drip
        public AudioClip valveClick;            // red_valve    (vol 0.6)                          RECOVERED
        public float valveVolume = 0.6f;

        [Header("Result / UI clips")]
        public AudioClip segmentWin;            // WinBells06 (UiKit clip, already used by FLHud)
        public AudioClip[] segmentStars;        // Star01..03 (keys star_01..03)                   mapping ESTIMATED
        public AudioClip confettiDrop;          // confetti_drop
        public AudioClip popupConfetti;         // popup_confetti_result
        public AudioClip perfect;               // popup_perfect (keys popup_perfect / result_popup_success)
        public AudioClip winMusic;              // music_win_result (loop)
        public AudioClip fail;                  // lose (keys lose / result_popup_lose)
        public AudioClip buttonClick;           // Click01 (UiSoundSettings.DefaultButton)          RECOVERED

        // ------------------------------------------------------------------ runtime state
        // front: shower stream drops, drawn by the metaball front band (over the girl); the others go behind the pipe art
        class Stream { public Transform emitter; public LiquidStreamSettings s; public float acc; public GameObject owner; public bool emitting, front; }
        class Particle
        {
            public GameObject go; public Rigidbody2D rb; public SpriteRenderer[] renderers; public Transform trail;
            public float life, infoLife, startScale, endScale, gravity;
            public bool front;
        }

        readonly List<Stream> _streams = new List<Stream>();
        readonly List<Particle> _live = new List<Particle>();
        readonly Stack<Particle> _free = new Stack<Particle>();
        readonly Dictionary<Transform, GameObject> _leaks = new Dictionary<Transform, GameObject>();
        readonly Dictionary<Transform, GameObject> _stars = new Dictionary<Transform, GameObject>();
        GameObject _preview, _shower;
        Transform _poolRoot;
        MaterialPropertyBlock _mpb;
        int _pipeFilledIndex;
        Vector2 _lastPointer; bool _hasPointer;
        static readonly int ColorId = Shader.PropertyToID("_Color"), ColorLightId = Shader.PropertyToID("_ColorLight"),
            ColorDarkId = Shader.PropertyToID("_ColorDark");

        void Awake()
        {
            Instance = this;
            _mpb = new MaterialPropertyBlock();
            if (!sfx) sfx = MakeSource("Sfx", false);
            if (!hoseLoopSource) hoseLoopSource = MakeSource("HoseLoop", true);
            if (!waterLoopSource) waterLoopSource = MakeSource("WaterLoop", true);
            if (!musicSource) musicSource = MakeSource("Music", true);
            _poolRoot = new GameObject("LiquidParticles").transform;   // world space, unscaled (LiquidContainer)
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        AudioSource MakeSource(string n, bool loop)
        {
            var go = new GameObject(n); go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.spatialBlend = 0f;   // RECOVERED: SoundConfig spatialBlend 0, priority 128
            return s;
        }

        Camera Cam => vfxCamera ? vfxCamera : Camera.main;

        // ================================================================== optional wiring
        FLLevelSegment _bound;

        /// <summary>Subscribe to a segment's public events (no edits to FLLevelSegment). If used, clear the
        /// segment's own connectGood/connectBad/hoseGrab/winClip to avoid double sounds.</summary>
        public void Bind(FLLevelSegment segment)
        {
            Unbind();
            _bound = segment;
            if (!segment) return;
            segment.HoseGrabbed += OnHoseGrabbed;
            segment.HoseConnected += OnHoseConnected;
            segment.HoseDropFailed += OnHoseDropFailed;
            segment.Completed += OnSegmentCompleted;
        }

        public void Unbind()
        {
            if (!_bound) return;
            _bound.HoseGrabbed -= OnHoseGrabbed;
            _bound.HoseConnected -= OnHoseConnected;
            _bound.HoseDropFailed -= OnHoseDropFailed;
            _bound.Completed -= OnSegmentCompleted;
            _bound = null;
        }

        void OnHoseGrabbed(FLCorrugatedHose h) => PlayGrab();
        // the connect FX is spawned by FLLevelSegment when the snap tween completes (single path, see PlayHoseConnect)
        void OnHoseConnected(FLCorrugatedHose h) { }
        void OnHoseDropFailed(FLCorrugatedHose h) => PlayHoseReturn();
        void OnSegmentCompleted() => PlaySegmentComplete(-1);

        // ================================================================== hose
        /// <summary>Finger takes a hose end: drag loop + occasional plumber reaction voice.</summary>
        public void PlayGrab()
        {
            if (hoseDragLoop && hoseLoopSource)
            {
                hoseLoopSource.clip = hoseDragLoop; hoseLoopSource.volume = 1f; hoseLoopSource.pitch = 1f;
                hoseLoopSource.Play(); hoseLoopSource.Pause();   // un-paused by UpdateHoseDrag when the finger moves
            }
            _hasPointer = false;
            if (grabVoices != null && grabVoices.Length > 0 && UnityEngine.Random.value < grabVoiceChance)
                OneShot(grabVoices[UnityEngine.Random.Range(0, grabVoices.Length)]);
        }

        /// <summary>Call every frame while dragging with the pointer screen position (Pointer.current.position).</summary>
        public void UpdateHoseDrag(Vector2 pointerScreen)
        {
            if (!hoseLoopSource || !hoseLoopSource.clip) return;
            if (!_hasPointer) { _lastPointer = pointerScreen; _hasPointer = true; return; }
            float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            float speed = (pointerScreen - _lastPointer).magnitude / Mathf.Max(1f, Screen.height) / dt;
            _lastPointer = pointerScreen;
            if (speed > hoseSoundSensitivity) { if (!hoseLoopSource.isPlaying) hoseLoopSource.UnPause(); }
            else if (hoseLoopSource.isPlaying) hoseLoopSource.Pause();
        }

        public void StopHoseDrag() { if (hoseLoopSource) hoseLoopSource.Stop(); _hasPointer = false; }

        /// <summary>Finger released over a coupler: the snap tween starts (sound/FX come in PlayHoseConnect).</summary>
        public void PlayHoseSnapStart() { StopHoseDrag(); HideConnectPreview(); }

        /// <summary>
        /// RECOVERED HoseConnector.<TryConnect>b__76_0 @0x10D6CF4 (runs on the connection tween's OnComplete):
        ///   prefab = LoadConnectEffect(anyPouring ? liquid : None)   (VFX_PipeConnect_Water / VFX_PipeConnect_Empty)
        ///   go = Object.Instantiate(prefab, movableConnector.transform.parent)  -> Connector_Hose_Movable/root, local pose kept
        ///   go.GetComponentInChildren&lt;ParticleSystem&gt;().Play(true); Object.Destroy(go, 2f)
        /// Pop sound at the same moment: mapping ESTIMATED.
        /// </summary>
        public GameObject PlayHoseConnect(Transform movableRoot, bool pouring)
        {
            StopHoseDrag();
            HideConnectPreview();
            OneShot(hoseConnect);
            var prefab = pouring || !pipeConnectEmpty ? pipeConnectWater : pipeConnectEmpty;
            if (!prefab || !movableRoot) return null;
            var go = Instantiate(prefab, movableRoot);
            PlayAll(go);
            Destroy(go, connectEffectLifetime);
            return go;
        }

        /// <summary>Hose released away from any target and tweens back to rest.</summary>
        public void PlayHoseReturn() { StopHoseDrag(); HideConnectPreview(); OneShot(hoseReturn); }

        /// <summary>Hose blocked by / kicked back from another hose (HoseToHoseCollisionHandler).</summary>
        public void PlayHoseCollision() => OneShot(hoseCollision);

        /// <summary>Ring shown on the nearest free coupler while dragging (HoseConnector.OnNearestConnectorChanged).</summary>
        public void ShowConnectPreview(Vector3 worldPos)
        {
            if (!connectPreview) return;
            if (!_preview) _preview = Instantiate(connectPreview);
            _preview.transform.position = worldPos;
            if (!_preview.activeSelf) _preview.SetActive(true);
            PlayAll(_preview);
        }

        public void HideConnectPreview() { if (_preview) _preview.SetActive(false); }

        /// <summary>HoseConnectorTweener.StartBlinkEffect: star sparkle on a coupler.</summary>
        public void StartConnectorStar(Transform coupler)
        {
            if (!connectorStar || !coupler || _stars.ContainsKey(coupler)) return;
            var go = Instantiate(connectorStar, coupler, false);
            _stars[coupler] = go; PlayAll(go);
        }

        public void StopConnectorStar(Transform coupler)
        {
            if (coupler && _stars.TryGetValue(coupler, out var go)) { if (go) Destroy(go); _stars.Remove(coupler); }
        }

        // ================================================================== water
        public void StartWaterLoop()
        {
            if (!waterLoop || !waterLoopSource || waterLoopSource.isPlaying) return;
            waterLoopSource.clip = waterLoop; waterLoopSource.volume = waterLoopVolume; waterLoopSource.Play();
        }

        public void StopWaterLoop() { if (waterLoopSource) waterLoopSource.Stop(); }

        /// <summary>A pipe/hose finished filling: cycles tube_full_up_01..05.</summary>
        public void PlayPipeFilled()
        {
            if (pipeFilled == null || pipeFilled.Length == 0) return;
            OneShot(pipeFilled[_pipeFilledIndex % pipeFilled.Length], pipeFilledVolume);
            _pipeFilledIndex++;
        }

        public void ResetPipeFilledSequence() => _pipeFilledIndex = 0;

        /// <summary>Final connector (shower head) gets water: spray particles + liquid stream + shower sound.</summary>
        public GameObject PlayShower(Transform outlet, Renderer head = null)
        {
            StopShower();
            OneShot(shower, showerVolume);
            if (!showerWater || !outlet) return null;
            // RECOVERED WaterEffectsManager.CreateWaterEffect @0x10EA848: Instantiate(prefab, ConnectorsTransform[connector]),
            // so the prefab sits at the outlet node's origin in its frame. P_1 outlet = Connector_Pipes (1), rot 180 deg Z:
            // the prefab's +Y (muzzle cone r 0.54 across the head width, VFX_Liquid 'left', root 0.43 along it) points DOWN.
            // The outlet node is hidden in the 2D build (an inactive parent would hide the FX), so the prefab takes its pose
            // (world scale 1 in P_1-P_3) under the head's active parent instead.
            _shower = Instantiate(showerWater, outlet.position, outlet.rotation, head ? head.transform.parent : null);
            // MEASURED (vid2 frames 326-338, owner review): the muzzle streaks start under the head; the head mesh covers their base.
            // In 2D that means the muzzle draws just behind the head sprite.
            var muzzle = FindChild(_shower.transform, "muzzle");
            if (muzzle && head)
            {
                var pr = muzzle.GetComponent<ParticleSystemRenderer>();
                if (pr) { pr.sortingLayerID = head.sortingLayerID; pr.sortingOrder = head.sortingOrder - 1; }
            }
            // water_spheres (one burst, world velocityOverLifetime y +10) spawns 4.61 u off the emission axis along the
            // root's local Y, i.e. off the view plane in 3D. MEASURED: vid2 frames 322-380 show no sphere burst at the
            // shower; drawn as flat sprites it bursts big cyan circles over the head. ESTIMATED: hidden in 3D by depth.
            var spheres = FindChild(_shower.transform, "water_spheres");
            if (spheres) spheres.gameObject.SetActive(false);
            PlayAll(_shower);
            AddStream(_shower, EmitterOf(_shower), showerStream, true);
            return _shower;
        }

        public void StopShower()
        {
            if (!_shower) return;
            RemoveStreams(_shower);
            StopAll(_shower);
            Destroy(_shower, oneShotLifetime);
            _shower = null;
        }

        /// <summary>Water leaking from an open (unconnected) hose end. Parent = the free coupler transform.</summary>
        public void StartHoseLeak(Transform openEnd) => StartLeak(openEnd, hoseLeakWater, hoseStream);

        /// <summary>Water leaking from an open pipe end.</summary>
        public void StartPipeLeak(Transform openEnd) => StartLeak(openEnd, pipeLeakWater, pipeStream);

        /// <summary>Plumber Rush: leak with a per-liquid prefab (vfx_leak_&lt;liquid&gt;); falls back to the water leak. The FL
        /// liquid stream runs only when the prefab's FLLeakFx2D asks for it (water).</summary>
        public void StartLeakFx(Transform openEnd, GameObject prefab, bool hose)
        {
            var s = hose ? hoseStream : pipeStream;
            if (!prefab) { StartLeak(openEnd, hose ? hoseLeakWater : pipeLeakWater, s); return; }
            var lf = prefab.GetComponent<FLLeakFx2D>();
            StartLeak(openEnd, prefab, s, !lf || lf.liquidStream, !hose);
        }

        public void StopLeak(Transform openEnd)
        {
            if (!openEnd || !_leaks.TryGetValue(openEnd, out var go)) return;
            _leaks.Remove(openEnd);
            if (!go) return;
            RemoveStreams(go); StopAll(go); Destroy(go, oneShotLifetime);
        }

        void StartLeak(Transform openEnd, GameObject prefab, LiquidStreamSettings s, bool stream = true, bool pipeMouth = false)
        {
            if (!openEnd || !prefab || _leaks.ContainsKey(openEnd)) return;
            var owner = TopSprite(openEnd);
            // Plumber Rush: the leak anchor is an empty child of the open mouth sprite (same fallback as FLLeakFx2D)
            if (!owner && openEnd.parent) owner = openEnd.parent.GetComponent<SpriteRenderer>();
            var go = Instantiate(prefab, openEnd, false);
            _leaks[openEnd] = go;
            if (go.TryGetComponent<FLLeakFx2D>(out var leak)) leak.OnSpawn(pipeMouth);
            // Like the shower muzzle: the burst draws just behind the open-end connector sprite, so the connector art
            // covers its base. Every sub-system keeps its prefab order relative to the others (top one = owner - 1).
            if (owner) SortBelow(go, owner);
            PlayAll(go);
            if (stream) AddStream(go, EmitterOf(go), s);
            OneShot(waterDrip);
        }

        public void PlayFinalBubbles(Vector3 worldPos) => SpawnOneShot(finalBubbles, worldPos, Quaternion.identity, -1f);

        public void PlayValve(Vector3 worldPos)
        {
            OneShot(valveClick, valveVolume);
            SpawnOneShot(valveConnection, worldPos, Quaternion.identity);
        }

        /// <summary>Generic: spawn a looping decoration (e.g. VFX_Bubbles_Water / VFX_Bubbles_Tank_*) under a parent.</summary>
        public GameObject SpawnLoop(GameObject prefab, Transform parent, Vector3 localPos)
        {
            if (!prefab) return null;
            var go = Instantiate(prefab, parent, false);
            go.transform.localPosition = localPos;
            PlayAll(go);
            return go;
        }

        // ================================================================== results / UI
        /// <summary>Segment done. starIndex 0..2 plays Star01..03 (ESTIMATED), -1 plays segmentWin only.</summary>
        public void PlaySegmentComplete(int starIndex)
        {
            StopWaterLoop();
            OneShot(segmentWin);
            if (starIndex >= 0 && segmentStars != null && starIndex < segmentStars.Length) OneShot(segmentStars[starIndex]);
        }

        public void PlayConfetti()
        {
            SpawnUi(confettiSegment);
            OneShot(confettiDrop);
        }

        public void PlayLevelWin()
        {
            StopWaterLoop(); StopShower();
            SpawnUi(confettiLevel);
            SpawnUi(fiesta);
            OneShot(popupConfetti);
            // popup_perfect belongs to the per-segment PERFECT card; FLLevelResult plays the result-screen sounds
            // (TotalLevelCompleted / WinBells06 / Coins02, recovered), so it is not repeated here.
            if (winMusic && musicSource) { musicSource.clip = winMusic; musicSource.Play(); }
        }

        public void StopMusic() { if (musicSource) musicSource.Stop(); }

        public void PlayFail() { StopWaterLoop(); StopHoseDrag(); OneShot(fail); }

        public void PlayButtonClick() => OneShot(buttonClick);

        // ================================================================== helpers
        public void OneShot(AudioClip c, float volume = 1f) { if (c && sfx) sfx.PlayOneShot(c, volume); }

        GameObject SpawnOneShot(GameObject prefab, Vector3 pos, Quaternion rot, float life = 0f)
        {
            if (!prefab) return null;
            var go = Instantiate(prefab, pos, rot);
            PlayAll(go);
            Destroy(go, life > 0f ? life : (life < 0f ? 8f : oneShotLifetime));
            return go;
        }

        GameObject SpawnUi(GameObject prefab)
        {
            // UI confetti/fiesta were authored for the Gui canvas: render them with the UI camera (layer UI) in front
            // of the Screen-Space-Camera canvas (planeDistance 200), otherwise the result screen hides them.
            var cam = uiCamera ? uiCamera : Cam;
            if (!prefab || !cam) return null;
            var root = new GameObject(prefab.name + "_World").transform;
            if (uiCamera) root.gameObject.layer = LayerOfMask(uiCamera.cullingMask);
            root.position = cam.transform.position + cam.transform.forward * uiVfxDistance;
            root.rotation = cam.transform.rotation;
            float s = cam.orthographic ? 2f * cam.orthographicSize / Mathf.Max(1f, uiReferenceHeight) : 0.01f;
            root.localScale = Vector3.one * s;
            var go = Instantiate(prefab, root, false);
            if (uiCamera) foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = root.gameObject.layer;
            // Emulate the stripped UIParticle (Coffee.UIExtensions): it draws the systems itself with the canvas scale,
            // so the authored renderers are disabled, some emitter roots have scale 0 and scaling is Local.
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps.transform.localScale == Vector3.zero) ps.transform.localScale = Vector3.one;
                var main = ps.main; main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.startSizeMultiplier *= uiParticleSizeScale;
                var pr = ps.GetComponent<ParticleSystemRenderer>();
                if (pr && pr.sharedMaterial) pr.enabled = true;
            }
            PlayAll(go);
            Destroy(root.gameObject, uiVfxLifetime);
            return go;
        }

        static int LayerOfMask(int mask)
        {
            for (int i = 0; i < 32; i++) if ((mask & (1 << i)) != 0) return i;
            return 5;
        }

        void Start()
        {
            if (level) level.LevelCompleted += PlayLevelWin;
            if (UseMetaball) FLLiquidComposite.Attach(Cam, liquidCompositeMaterial);
        }

        bool UseMetaball => liquidFieldMaterial && liquidCompositeMaterial;

        static void PlayAll(GameObject go)
        {
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.Clear(false);
                ps.Play(false);
            }
        }

        static void StopAll(GameObject go)
        {
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
                ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>Front-most enabled sprite under t (by sorting layer, then order): the connector art of an open end.</summary>
        static SpriteRenderer TopSprite(Transform t)
        {
            SpriteRenderer best = null;
            foreach (var r in t.GetComponentsInChildren<SpriteRenderer>(false))
            {
                if (!r.enabled) continue;
                if (!best) { best = r; continue; }
                int lv = SortingLayer.GetLayerValueFromID(r.sortingLayerID), bv = SortingLayer.GetLayerValueFromID(best.sortingLayerID);
                if (lv > bv || (lv == bv && r.sortingOrder > best.sortingOrder)) best = r;
            }
            return best;
        }

        static void SortBelow(GameObject go, Renderer owner)
        {
            var prs = go.GetComponentsInChildren<ParticleSystemRenderer>(true);
            int maxOff = int.MinValue;
            foreach (var pr in prs) maxOff = Mathf.Max(maxOff, pr.sortingOrder);
            foreach (var pr in prs)
            {
                pr.sortingLayerID = owner.sortingLayerID;
                pr.sortingOrder = owner.sortingOrder - 1 - (maxOff - pr.sortingOrder);
            }
        }

        static Transform EmitterOf(GameObject go)
        {
            var t = FindChild(go.transform, "VFX_Liquid");   // RECOVERED: LiquidSource lives on child "VFX_Liquid"
            return t != null ? t : go.transform;
        }

        static Transform FindChild(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindChild(t.GetChild(i), name); if (r) return r; }
            return null;
        }

        // ================================================================== liquid stream
        // RECOVERED (armeabi-v7a): LiquidSource.FixedUpdate @0x105FC84 / LiquidParticle.FixedUpdate @0x105E584 both run on
        // the original 60 Hz fixed step (m_FixedTimeStep 0.016667) and gate on Time.frameCount % _interval
        // (LiquidSource ctor @0x10606C8: 10, LiquidParticle ctor: 5). Our fixed step is 0.02, so the gating is replayed on
        // a virtual 60 Hz clock instead of copying frameCount: emission ends up at 3 particles/s for rate 60, and particle
        // life advances 1/60 per 5 frames -> real lifetime = info.life * 5 (0.9 -> 4.5 s).
        public bool useLiquidStream = true;
        const float OrigFixedStep = 1f / 60f;
        const int SourceInterval = 10, ParticleInterval = 5;
        // RECOVERED: LiquidParticle.Initialize @0x105EF40: rb.linearDamping = 1.3 for finite particles
        const float ParticleDamping = 1.3f;
        // RECOVERED: LiquidParticle ctor: maxTrailScale 5; UpdateTrail @0x105E758 lerp step 0.01, base 0.9
        const float MaxTrailScale = 5f, TrailLerp = 0.01f, TrailBase = 0.9f;
        float _clock; int _vframe;

        void AddStream(GameObject owner, Transform emitter, LiquidStreamSettings s, bool front = false)
        {
            if (!liquidParticle || !useLiquidStream) return;
            // RECOVERED LiquidSource.Play @0x10600C0: isEmitting only if the source is inside the camera viewport (0..1)
            bool inView = true;
            var cam = Cam;
            if (cam && emitter)
            {
                var v = cam.WorldToViewportPoint(emitter.position);
                inView = v.x >= 0f && v.x <= 1f && v.y >= 0f && v.y <= 1f;
            }
            _streams.Add(new Stream { owner = owner, emitter = emitter, s = s, emitting = inView, front = front });
        }

        void OnEnable() => FLLiquidComposite.FieldPass += OnLiquidFieldPass;
        void OnDisable() => FLLiquidComposite.FieldPass -= OnLiquidFieldPass;

        /// <summary>Metaball bands (FLLiquidComposite): pass 0 draws the back drops, 1 the front (shower) drops, 2 restores.</summary>
        void OnLiquidFieldPass(int pass)
        {
            foreach (var p in _live)
            {
                bool show = pass == 2 || (pass == 1) == p.front;
                foreach (var r in p.renderers)
                    if (r && r.name != "Volume") r.enabled = show;   // Volume stays off (CreateParticle)
            }
        }

        void RemoveStreams(GameObject owner) => _streams.RemoveAll(x => x.owner == owner);

        void Update()
        {
            _clock += Time.deltaTime;
            int guard = 0;
            while (_clock >= OrigFixedStep && guard++ < 12)
            {
                _clock -= OrigFixedStep;
                _vframe++;
                TickLiquid();
            }
            if (guard >= 12) _clock = 0f;
        }

        void TickLiquid()
        {
            if (_vframe % SourceInterval == 0)
                for (int i = _streams.Count - 1; i >= 0; i--)
                {
                    var st = _streams[i];
                    if (!st.owner || !st.emitter) { _streams.RemoveAt(i); continue; }
                    if (!st.emitting) continue;
                    // RECOVERED: acc += deltaTime; n = (int)floor(acc * rate) / 2; EmitParticle n times (each resets acc)
                    st.acc += OrigFixedStep;
                    int n = Mathf.FloorToInt(st.acc * st.s.rate) / 2;
                    for (int k = 0; k < n; k++) { Emit(st); st.acc = 0f; }
                }
            if (_vframe % ParticleInterval != 0) return;
            for (int i = _live.Count - 1; i >= 0; i--)
            {
                var p = _live[i];
                if (!p.go) { _live.RemoveAt(i); continue; }
                // RECOVERED LiquidParticle.FixedUpdate: t = life/info.life; scale = start + t^2 (end - start); life += dt
                float t = p.life / Mathf.Max(0.0001f, p.infoLife);
                float sc = p.startScale + t * t * (p.endScale - p.startScale);
                p.go.transform.localScale = new Vector3(sc, sc, 1f);
                UpdateTrail(p, sc);
                p.life += OrigFixedStep;
                if (p.life >= p.infoLife) { p.go.SetActive(false); _live.RemoveAt(i); _free.Push(p); }
            }
        }

        // RECOVERED LiquidParticle.UpdateTrail @0x105E758: trail faces -velocity (atan2), x-scale lerps by 0.01 towards
        // min(maxTrailScale, 0.9 + |v| / (scale + 0.01))
        static void UpdateTrail(Particle p, float scale)
        {
            if (!p.trail || !p.rb) return;
            Vector2 v = p.rb.linearVelocity;
            if (v.sqrMagnitude > 1e-8f)
                p.trail.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-v.y, -v.x) * Mathf.Rad2Deg);
            float target = Mathf.Min(MaxTrailScale, TrailBase + v.magnitude / (scale + 0.01f));
            var ls = p.trail.localScale;
            ls.x = Mathf.Lerp(ls.x, target, TrailLerp);
            p.trail.localScale = ls;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            foreach (var p in _live)
                if (p.rb && p.gravity != 0f) p.rb.linearVelocity += Vector2.down * (p.gravity * dt);
        }

        void Emit(Stream st)
        {
            var p = _free.Count > 0 ? _free.Pop() : CreateParticle();
            if (p == null) return;
            var e = st.emitter;
            // RECOVERED LiquidParticle.Emit @0x105EBE4:
            //   dir = source.rotation * Euler(0, 0, angleVariance * (0.5 - rand)) * Vector2.left   (source -X, +-av/2)
            //   pos = source.pos + spawnRadius * rand * (cos, sin)(2 PI rand); velocity = dir * speed
            Vector3 dir = e.rotation * (Quaternion.Euler(0f, 0f, st.s.angleVariance * (0.5f - UnityEngine.Random.value)) * Vector3.left);
            float r = st.s.spawnRadius * UnityEngine.Random.value, a = 2f * Mathf.PI * UnityEngine.Random.value;
            Vector3 pos = e.position + new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
            p.go.transform.SetPositionAndRotation(pos, Quaternion.identity);
            p.front = st.front;
            p.life = 0f; p.infoLife = st.s.life; p.startScale = st.s.startScale; p.endScale = st.s.endScale; p.gravity = st.s.additionalGravity;
            // RECOVERED LiquidParticle.Initialize: localScale = startScale (absolute)
            p.go.transform.localScale = new Vector3(p.startScale, p.startScale, 1f);
            if (p.trail) { p.trail.localScale = Vector3.one; p.trail.localRotation = Quaternion.identity; }
            p.go.SetActive(true);
            if (p.rb)
            {
                p.rb.linearDamping = ParticleDamping; p.rb.gravityScale = 1f;
                p.rb.position = pos;
                p.rb.linearVelocity = new Vector2(dir.x, dir.y) * st.s.speed; p.rb.angularVelocity = 0f;
            }
            ApplyColor(p);
            _live.Add(p);
        }

        Particle CreateParticle()
        {
            if (!liquidParticle) return null;
            if (!_poolRoot)
            {
                // RECOVERED: particles live in LevelSegment.LiquidContainer (world space); unscaled root at the origin
                _poolRoot = new GameObject("LiquidParticles").transform;
            }
            var go = Instantiate(liquidParticle, _poolRoot);
            var p = new Particle
            {
                go = go, rb = go.GetComponent<Rigidbody2D>(), renderers = go.GetComponentsInChildren<SpriteRenderer>(true),
                trail = go.transform.Find("Trail")
            };
            if (p.rb) p.rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            foreach (var sr in p.renderers)
            {
                if (!sr) continue;
                // ESTIMATED: the Volume sprite only feeds the (unrecovered) metaball pass; drawn alone it adds a soft halo
                if (sr.name == "Volume") { sr.enabled = false; continue; }
                if (UseMetaball) sr.sharedMaterial = liquidFieldMaterial;
                else if (liquidDropMaterial) sr.sharedMaterial = liquidDropMaterial;
            }
            return p;
        }

        void ApplyColor(Particle p)
        {
            float v = 1f + UnityEngine.Random.Range(-liquidColorVariance, liquidColorVariance);   // ESTIMATED variance rule
            var b = UseMetaball ? liquidDropColor : liquidBase;
            var c = new Color(Mathf.Clamp01(b.r * v), Mathf.Clamp01(b.g * v), Mathf.Clamp01(b.b * v), b.a);
            foreach (var r in p.renderers)
            {
                if (!r) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(ColorId, c);
                _mpb.SetColor(ColorLightId, liquidLight);
                _mpb.SetColor(ColorDarkId, liquidDark);
                r.SetPropertyBlock(_mpb);
            }
        }
    }

    /// <summary>
    /// RECOVERED: HoseTweenSettings (resources.assets pid 413657, referenced by Data_Hose.hoseTweenSettings).
    /// All 4-byte floats decoded from the raw MonoBehaviour (0 bytes left over), rounded to 5 decimals.
    /// Keyframes: (time, value, inTangent, outTangent, inWeight, outWeight); weightedMode = None for all keys.
    /// Pre/Post infinity = 2 (ClampForever, Unity default).
    /// </summary>
    public static class FLHoseTweenSettings
    {
        // [Header("Water stream behaviour")]
        public const float MovementDuration = 0.5f;
        public const float MovementDistance = 0.015f;
        // [Header("Dangle horizontal")]
        public const float DangleDuration = 7f;
        public const float DangleTargetValue = 0.55f;
        public const float DangleInertiaReduceCoeff = 11f;
        // [Header("Dangle vertical")]
        public const float VerticalDangleTargetValue = 0.3f;
        // [Header("Hit")]
        public const float HitTargetValue = 0.4f;
        public const float HitTweenDuration = 0.18f;

        // RECOVERED: HoseTweener consts
        public const float HalfAngle = 5f;
        public const float ConnectionDuration = 0.25f;

        static AnimationCurve Make(float[,] k)
        {
            var keys = new Keyframe[k.GetLength(0)];
            for (int i = 0; i < keys.Length; i++)
                keys[i] = new Keyframe(k[i, 0], k[i, 1], k[i, 2], k[i, 3], k[i, 4], k[i, 5]);
            return new AnimationCurve(keys);
        }

        public static AnimationCurve MovementCurve() => Make(new float[,]
        {
            { 0f, 0f, 0.19872f, 0.19872f, 0f, 0.20092f },
            { 0.26f, 1f, 0f, 0f, 0.33333f, 0.33333f },
            { 0.74f, -1f, 0.00679f, 0.00679f, 0.33333f, 0.88764f },
            { 1f, 0f, 0.55115f, 0.55115f, 0.21732f, 0f },
        });

        public static AnimationCurve DangleCurve() => Make(new float[,]
        {
            { -0.03793f, 0.00824f, -0.00868f, -0.00868f, 0f, 1f },
            { 0.85499f, 1.46992f, 0.004f, 0.004f, 0.33333f, 1f },
            { 1.48762f, 0.34585f, 0.00353f, 0.00353f, 0.33333f, 0.82363f },
            { 2.13421f, 1.19666f, 0.01299f, 0.01299f, 0.33333f, 0.33333f },
            { 2.66908f, 0.40473f, -0.01083f, -0.01083f, 0.33333f, 0.33333f },
            { 3.58017f, 1.14379f, -0.01883f, -0.01883f, 0.33333f, 1f },
            { 4.21729f, 0.45746f, -0.11766f, -0.11766f, 0.33333f, 0.33333f },
            { 4.98183f, 1.07749f, -0.00368f, -0.00368f, 0.33333f, 1f },
            { 5.64975f, 0.53223f, -0.12698f, -0.12698f, 0.33333f, 0.33333f },
            { 6.32896f, 1.02663f, -0.00944f, -0.00944f, 0.33333f, 0.99681f },
            { 6.89093f, 0.61597f, 0.01822f, 0.01822f, 0.33333f, 0.28776f },
            { 7.60182f, 0.96163f, -0.06881f, -0.06881f, 0.33333f, 0.59935f },
            { 8.37722f, 0.77858f, 0.00691f, 0.00691f, 0.33333f, 0.33333f },
            { 8.90238f, 0.93744f, 0.00031f, 0.00031f, 0.33333f, 1f },
            { 9.27096f, 0.91344f, -0.36729f, -0.36729f, 0.33333f, 0.33333f },
            { 9.62789f, 1.02177f, 0.74953f, 0.74953f, 0.33333f, 1f },
            { 9.71465f, 0.99154f, -0.00012f, -0.00012f, 1f, 1f },
            { 9.7684f, 1.00196f, -0.27377f, -0.27377f, 1f, 0f },
        });

        public static AnimationCurve DangleCurveVertical() => Make(new float[,]
        {
            { 0f, 0f, 0f, 0f, 0f, 0f },
            { 0.23189f, 1.00217f, 0f, 0f, 0.33333f, 0.33333f },
            { 0.40667f, -0.8035f, -0.00345f, -0.00345f, 0.33333f, 0.40173f },
            { 0.59958f, 0.4658f, 2.85521f, 2.85521f, 0.33333f, 0.33333f },
            { 0.7842f, -0.18773f, -2.81466f, -2.81466f, 0.33333f, 0.33333f },
            { 1f, 0f, 0f, 0f, 0f, 0f },
        });

        public static AnimationCurve HitAnimationCurve() => Make(new float[,]
        {
            { 0f, 0f, 2.26415f, 2.26415f, 0f, 0.05f },
            { 1f, 1f, 0.22349f, 0.22349f, 0.37032f, 0f },
        });
    }
}
