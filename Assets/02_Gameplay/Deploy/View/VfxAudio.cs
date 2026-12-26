using System;
using System.Collections.Generic;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Every effect and sound of the board: hose drag / connect, leaks, valve, water loop, confetti. Call the Play* / Start* /
    /// Stop* methods. Prefabs: Res/VFX/Prefabs, leaks: Res/Prefabs/FX/Leak, clips: Res/Audio.
    /// Where the numbers come from: Docs/FlowLegendReference/VFX_AUDIO_HOSE.md.
    /// The drops of a leak are VFX_Liquid_Particle bodies emitted here (LiquidSource / LiquidParticle port, see Emit and
    /// TickLiquid) and merged into blobs by LiquidComposite.
    /// </summary>
    public class VfxAudio : MonoBehaviour
    {
        public static VfxAudio Instance { get; private set; }

        // ------------------------------------------------------------------ VFX prefabs
        [Header("VFX prefabs (Res/VFX/Prefabs)")]
        public GameObject hoseLeakWater;        // VFX_Hose_Water          RECOVERED: "VFX/InGame/VFX_" + "Hose_" + liquid (open hose end)
        public GameObject pipeLeakWater;        // VFX_Pipe_Water          RECOVERED: "VFX/InGame/VFX_" + "Pipe_" + liquid (open pipe end)
        public GameObject pipeConnectWater;     // VFX_PipeConnect_Water   RECOVERED: "VFX/InGame/ConnectEffects/VFX_" + "PipeConnect_Water"
        public GameObject pipeConnectEmpty;     // VFX_PipeConnect_Empty   RECOVERED: LoadConnectEffect(None) when neither end IsPouring
        public GameObject connectorStar;        // VFX_ConnectorStar       RECOVERED: HoseConnectorTweener.VFXStarEffect
        public GameObject valveConnection;      // VFX_Valve_Connection
        public GameObject confettiClear;        // VFX_UI_Confetti_00      RECOVERED path "VFX/Ui/VFX_"; use ESTIMATED
        public GameObject liquidParticle;       // VFX_Liquid_Particle     RECOVERED: LiquidSource.particleSystemInfo.particle
        // Metaball pass (CameraLiquidRender port, LiquidComposite): drops accumulate into a field RT, thresholded over the
        // game view.
        public Material liquidFieldMaterial, liquidCompositeMaterial;
        // MEASURED vid2 frames 120-290: drop body colour (60, 218, 253) (ours was (44, 244, 255) with the 30% light mix)
        public Color liquidDropColor = new Color(60f / 255f, 218f / 255f, 253f / 255f, 1f);

        [Header("Placement")]
        public Camera vfxCamera;
        public Camera uiCamera;   // Gui_UIManager UICamera (renders layer UI)
        // MEASURED: confetti pieces in L1_j_level_completed_result_t38.6.png are ~0.55x the size our canvas mapping gives
        // (UIParticle's own scale value is not recovered).
        public float uiParticleSizeScale = 0.55f;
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
        // RECOVERED: VFX_Hose_Water/VFX_Liquid  (pid 486294)
        public LiquidStreamSettings hoseStream = new LiquidStreamSettings
            { rate = 60f, speed = 8f, angleVariance = 15f, life = 0.9f, startScale = 2f, endScale = 1f, spawnRadius = 0.1f, additionalGravity = 0f };
        // RECOVERED: VFX_Pipe_Water/VFX_Liquid  (pid 466446)
        public LiquidStreamSettings pipeStream = new LiquidStreamSettings
            { rate = 60f, speed = 8f, angleVariance = 15f, life = 0.9f, startScale = 2.5f, endScale = 1f, spawnRadius = 0.1f, additionalGravity = 0f };

        public float liquidColorVariance = 0.1f;

        // ------------------------------------------------------------------ audio
        [Header("Audio sources (created if empty)")]
        public AudioSource sfx;
        public AudioSource hoseLoopSource;
        public AudioSource waterLoopSource;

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
        public AudioClip[] pipeFilled;          // tube_full_up_01..05 (vol 0.7)                   RECOVERED keys
        public float pipeFilledVolume = 0.7f;
        public AudioClip waterDrip;             // water_drip
        public AudioClip shower;                // Shower       (key "shower", vol 0.6, no loop)   RECOVERED: final ShowerConnector fills
        public float showerVolume = 0.6f;
        public AudioClip valveClick;            // red_valve    (vol 0.6)                          RECOVERED
        public float valveVolume = 0.6f;

        [Header("Result / UI clips")]
        public AudioClip puzzleWin;             // WinBells06 (UiKit clip)
        public AudioClip confettiDrop;          // confetti_drop

        // ------------------------------------------------------------------ runtime state
        class Stream { public Transform emitter; public LiquidStreamSettings s; public float acc; public GameObject owner; public bool emitting; }
        class Particle
        {
            public GameObject go; public Rigidbody2D rb; public SpriteRenderer[] renderers; public Transform trail;
            public GameObject owner;   // the leak that emitted it
            public float life, infoLife, startScale, endScale, gravity;
        }

        readonly List<Stream> _streams = new List<Stream>();
        readonly List<Particle> _live = new List<Particle>();
        readonly Stack<Particle> _free = new Stack<Particle>();
        readonly Dictionary<Transform, GameObject> _leaks = new Dictionary<Transform, GameObject>();
        Transform _poolRoot;
        MaterialPropertyBlock _mpb;
        int _pipeFilledIndex;
        Vector2 _lastPointer; bool _hasPointer;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        void Awake()
        {
            Instance = this;
            _mpb = new MaterialPropertyBlock();
            if (!sfx) sfx = MakeSource("Sfx", false);
            if (!hoseLoopSource) hoseLoopSource = MakeSource("HoseLoop", true);
            if (!waterLoopSource) waterLoopSource = MakeSource("WaterLoop", true);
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
        public void PlayHoseSnapStart() => StopHoseDrag();

        /// <summary>
        /// RECOVERED HoseConnector.<TryConnect>b__76_0 @0x10D6CF4 (runs on the connection tween's OnComplete):
        ///   prefab = LoadConnectEffect(anyPouring ? liquid : None)   (VFX_PipeConnect_Water / VFX_PipeConnect_Empty)
        ///   go = Object.Instantiate(prefab, movableConnector.transform.parent)  -> Connector_Hose_Movable/root, local pose kept
        ///   go.GetComponentInChildren&lt;ParticleSystem&gt;().Play(true); Object.Destroy(go, 2f)
        /// Pop sound at the same moment: mapping ESTIMATED.
        /// tint: the liquid whose colours the drops take, null = the prefab's own (water).
        /// </summary>
        public GameObject PlayHoseConnect(Transform movableRoot, Vector3 junction, float scale, bool pouring, LiquidDefinition tint = null)
        {
            StopHoseDrag();
            OneShot(hoseConnect);
            var prefab = pouring || !pipeConnectEmpty ? pipeConnectWater : pipeConnectEmpty;
            if (!prefab || !movableRoot) return null;
            var go = Instantiate(prefab, movableRoot);
            Vector3 ps = movableRoot.lossyScale;   // the coupler may be stretched: the effect must stay round
            go.transform.localScale = new Vector3(scale / Mathf.Max(1e-4f, Mathf.Abs(ps.x)), scale / Mathf.Max(1e-4f, Mathf.Abs(ps.y)), scale / Mathf.Max(1e-4f, Mathf.Abs(ps.z)));
            var burst = go.GetComponentInChildren<ParticleSystem>();
            Vector3 d = junction - (burst ? burst.transform.position : go.transform.position); d.z = 0f;
            go.transform.position += d;   // the burst is centred where the two caps touch
            FollowScale(go);
            // Both connect prefabs carry the same water_* layers: a dry joint must show only the shockwave
            // (1_Blast / 3_Radial_Wave / white sparks), never drops of liquid that is not there.
            foreach (var drops in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (!drops.name.StartsWith("water_")) continue;
                if (!pouring) { drops.gameObject.SetActive(false); continue; }
                if (!tint) continue;
                var main = drops.main;
                main.startColor = new ParticleSystem.MinMaxGradient(tint.color, Color.Lerp(tint.color, Color.white, 0.25f));
            }
            PlayAll(go);
            Destroy(go, connectEffectLifetime);
            return go;
        }

        /// <summary>The effects are authored at hose scale 1 with particles that ignore their parents' scale: make sizes, speeds
        /// and gravity follow the scale of the hose they hang on.</summary>
        public static void FollowScale(GameObject go)
        {
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.gravityModifierMultiplier *= Mathf.Abs(go.transform.lossyScale.x);
            }
        }

        /// <summary>Hose released away from any target and tweens back to rest.</summary>
        public void PlayHoseReturn() { StopHoseDrag(); OneShot(hoseReturn); }

        /// <summary>Hose blocked by / kicked back from another hose (HoseToHoseCollisionHandler).</summary>
        public void PlayHoseCollision() => OneShot(hoseCollision);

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

        /// <summary>Leak with a per-liquid prefab (vfx_leak_&lt;liquid&gt;) at an open end; falls back to the water leak. The
        /// liquid stream runs only when the prefab's LeakFx asks for it (water).</summary>
        public void StartLeakFx(Transform openEnd, GameObject prefab, bool hose)
        {
            var s = hose ? hoseStream : pipeStream;
            if (!prefab) { StartLeak(openEnd, hose ? hoseLeakWater : pipeLeakWater, s); return; }
            var lf = prefab.GetComponent<LeakFx>();
            StartLeak(openEnd, prefab, s, !lf || lf.liquidStream, !hose);
        }

        /// <summary>Liquid pours out of a customer's spout into the picture, as long as the customer is fed (original: VFX_Shower_&lt;liquid&gt;
        /// at the final ShowerConnector). Same particles as the leak of that liquid; StopLeak ends it. tip: +Y = out of the spout.
        /// order: sorting order of the top layer.</summary>
        /// <param name="box">World box the drops stay in (ShowerClip), zero size = anywhere.</param>
        public void StartShower(Transform tip, GameObject prefab, float width, SpriteRenderer spout, int order, Rect box = default)
        {
            if (!tip || !prefab || _leaks.ContainsKey(tip)) return;
            var go = Instantiate(prefab, tip, false);
            _leaks[tip] = go;
            if (box.width > 0f && box.height > 0f) go.AddComponent<ShowerClip>().box = box;
            if (go.TryGetComponent<LeakFx>(out var fx)) fx.OnShower(width);
            SortUnder(go, spout.sortingLayerID, order);
            PlayAll(go);
            OneShot(shower, showerVolume);
        }

        /// <param name="quick">What is already in the air goes too, within about a tenth of a second (a hose is about to plug in);
        /// otherwise it falls to its end.</param>
        public void StopLeak(Transform openEnd, bool quick = false)
        {
            if (!openEnd || !_leaks.TryGetValue(openEnd, out var go)) return;
            _leaks.Remove(openEnd);
            if (!go) return;
            RemoveStreams(go); StopAll(go); Destroy(go, oneShotLifetime);
            if (!quick) return;
            foreach (var p in _live) if (p.owner == go) p.life = Mathf.Max(p.life, p.infoLife - OrigFixedStep);
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                int n = ps.particleCount;
                if (n == 0) continue;
                if (_cut.Length < n) _cut = new ParticleSystem.Particle[n * 2];
                n = ps.GetParticles(_cut);
                for (int i = 0; i < n; i++) _cut[i].remainingLifetime = Mathf.Min(_cut[i].remainingLifetime, UnityEngine.Random.Range(0.03f, 0.1f));
                ps.SetParticles(_cut, n);
            }
        }

        ParticleSystem.Particle[] _cut = new ParticleSystem.Particle[64];

        void StartLeak(Transform openEnd, GameObject prefab, LiquidStreamSettings s, bool stream = true, bool pipeMouth = false)
        {
            if (!openEnd || !prefab || _leaks.ContainsKey(openEnd)) return;
            var owner = TopSprite(openEnd);
            // the leak anchor is an empty child of the open mouth sprite (same fallback as LeakFx)
            if (!owner && openEnd.parent) owner = openEnd.parent.GetComponent<SpriteRenderer>();
            var go = Instantiate(prefab, openEnd, false);
            _leaks[openEnd] = go;
            if (go.TryGetComponent<LeakFx>(out var leak)) leak.OnSpawn(pipeMouth);
            // The burst draws just behind the open-end connector sprite, so the connector art
            // covers its base. Every sub-system keeps its prefab order relative to the others (top one = owner - 1).
            if (owner) SortUnder(go, owner.sortingLayerID, owner.sortingOrder - 1);
            PlayAll(go);
            if (stream) AddStream(go, EmitterOf(go), s);
            OneShot(waterDrip);
        }


        public void PlayValve(Vector3 worldPos)
        {
            OneShot(valveClick, valveVolume);
            SpawnOneShot(valveConnection, worldPos, Quaternion.identity);
        }

        // ================================================================== results / UI
        /// <summary>All customers of a puzzle are fed.</summary>
        public void PlayPuzzleComplete()
        {
            StopWaterLoop();
            OneShot(puzzleWin);
        }

        public void PlayConfetti()
        {
            SpawnUi(confettiClear);
            OneShot(confettiDrop);
        }

        // ================================================================== helpers
        public void OneShot(AudioClip c, float volume = 1f) { if (c && sfx) sfx.PlayOneShot(c, volume); }

        GameObject SpawnOneShot(GameObject prefab, Vector3 pos, Quaternion rot)
        {
            if (!prefab) return null;
            var go = Instantiate(prefab, pos, rot);
            PlayAll(go);
            Destroy(go, oneShotLifetime);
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
            if (liquidFieldMaterial && liquidCompositeMaterial) LiquidComposite.Attach(Cam, liquidCompositeMaterial);
        }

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

        static void SortUnder(GameObject go, int layer, int top)
        {
            var prs = go.GetComponentsInChildren<ParticleSystemRenderer>(true);
            int maxOff = int.MinValue;
            foreach (var pr in prs) maxOff = Mathf.Max(maxOff, pr.sortingOrder);
            foreach (var pr in prs)
            {
                pr.sortingLayerID = layer;
                pr.sortingOrder = top - (maxOff - pr.sortingOrder);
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

        void AddStream(GameObject owner, Transform emitter, LiquidStreamSettings s)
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
            _streams.Add(new Stream { owner = owner, emitter = emitter, s = s, emitting = inView });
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
            p.owner = st.owner; p.life = 0f; p.infoLife = st.s.life; p.startScale = st.s.startScale; p.endScale = st.s.endScale; p.gravity = st.s.additionalGravity;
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
                // particles live in world space; unscaled root at the origin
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
                sr.sharedMaterial = liquidFieldMaterial;
            }
            return p;
        }

        void ApplyColor(Particle p)
        {
            float v = 1f + UnityEngine.Random.Range(-liquidColorVariance, liquidColorVariance);   // ESTIMATED variance rule
            var b = liquidDropColor;
            var c = new Color(Mathf.Clamp01(b.r * v), Mathf.Clamp01(b.g * v), Mathf.Clamp01(b.b * v), b.a);
            foreach (var r in p.renderers)
            {
                if (!r) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(ColorId, c);
                r.SetPropertyBlock(_mpb);
            }
        }
    }
}
