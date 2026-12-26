using DG.Tweening;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Port of LogThrower.Pipes.CorrugatedHose + ElasticRopeController (serialized values RECOVERED).
    /// Rendering: a flat camera-facing ribbon along the spline (WaterFlow/Hose2D, TubeShader's ring layout), see Setup2D.
    /// Spline: rope nodes along HosePath (bends no tighter than the art can take), the body trailing like the original's
    /// ElasticRopeNode -> Uniform (equal arc length) -> cubic B-spline. The original's own node placement folds on our board,
    /// where hoses turn round within a cell.
    ///
    /// Hose feel (HoseTweener / HoseMovementHandler port; the numbers are in HoseSettings, how they are used is ESTIMATED):
    ///  - SnapTo: hover + plunge sequence of CreateConnectionTween (RECOVERED, see SnapTo).
    ///  - ReturnToRest: free end tweens back over HoseMovementHandler.returnTime (CreateReturnSequence).
    ///  - Free (not dragged, not connected): the end swings about the fixed start like a pendulum, see StepSway.
    /// The swing is an additive offset on lastPoint, removed again at the next LateUpdate, so the base position owned
    /// by DragTowards / SnapTo / ReturnToRest is never drifted.
    /// </summary>
    public class CorrugatedHose : MonoBehaviour
    {
        [Header("CorrugatedHose (RECOVERED)")]
        public float minOffsetFromStart = 1.2f;
        public bool isLengthDynamic = true;
        public float dynamicLengthMultiplier = 0.45f;
        [Header("ElasticRopeController (RECOVERED)")]
        public int meshSegmentsCount = 210;
        public Transform firstPoint, firstDirection, lastPoint, lastDirection;
        public float largeRadius = 0.7f, smallRadius = 0.5f;
        [Header("HoseMovementHandler (RECOVERED)")]
        public float returnTime = 0.6f;   // RECOVERED: serialized returnTime on every hose in P_1..P_3
        [Header("ElasticRopeController rope (RECOVERED per hose)")]
        public float inertiaCoeff = 0.9f;
        [Header("Runtime")]
        public Transform movableConnector;   // Connector_Hose_Movable
        [Header("HoseConnectorTweener")]
        public Renderer startConnectorMesh, movableConnectorMesh;   // cap SpriteRenderers
        [Tooltip("Sprite the fixed start cap shows (connected look: Data_Hose.atlassForConnected baked in)")]
        public Sprite connectedSprite;

        [Header("Ribbon")]
        [Tooltip("WaterFlow/Hose2D material (hose_green / hose_purple), set in the hose prefabs.")]
        public Material material2D;
        public string sortingLayerName2D = "Default";
        public int sortingOrder2D;
        [Tooltip("Drop shadow (TubeShader pass 1) as a second renderer, sorted on its own so it can go under pipes.")]
        public bool shadow2D = true;
        [Tooltip("The ribbon runs this far (mesh units) past the fixed start / the free end, under the end pieces (c_1 / o_2).")]
        public float startExtend2D, endExtend2D;
        [Tooltip("If set, the first ring is drawn at this point (the fixed plate's centre), so the body runs under the plate.")]
        public Transform startAnchor2D;
        public string shadowSortingLayerName2D = "Default";
        public int shadowSortingOrder2D = -1;

        // RECOVERED: ElasticRopeController.Update @0x10550D4: _VisiblePart = clamp01(splineLength / 50)
        const float VisiblePartLength = 50f;
        // RECOVERED: LiquidTubeController.SetLiquidToStart / SetLiquidToEnd (GetStartEndValues @0x1069BAC)
        const float LiquidStart = -0.06f, LiquidEnd = 1.06f;
        static readonly int VisiblePartId = Shader.PropertyToID("_VisiblePart");

        // ---- hose feel numbers ----
        // RECOVERED HoseTweener.CreateConnectionTween @0x10DF17C: DOMove(targetOffset, ConnectionDuration 0.25) joined with
        // FollowingNode.CreateDirectionFacingSequence(nodeDir, 0.25), AppendInterval(0.1), DOMove(target, 0.2).
        // No SetEase in the body and an empty DOTweenSettings -> DOTween default OutQuad.
        const float SnapHoverDuration = HoseSettings.ConnectionDuration, SnapWait = 0.1f, SnapPlungeDuration = 0.2f;
        const Ease SnapEase = Ease.OutQuad;
        // RECOVERED HoseMovementHandler.Connector_OnConnectionAttempt @0x10DEC98:
        //   target = T + 2 (d + h) up, targetOffset = target + up * offsetBeforeConnect
        //   h = HoseData.connectorDefaultHeight 0.35 (shouldUseCustomHeight false everywhere), offsetBeforeConnect 2.5,
        //   d = |movable - Finish| = FollowingNode.MaxDistance 0.3 after a drag
        const float ConnectorDefaultHeight = 0.35f, FollowMaxDistance = 0.3f;
        // ---- set by the board view
        /// <summary>Multiplies the world-space feel offsets (snap hover / plunge, trail): scale of this hose on the board.</summary>
        [System.NonSerialized] public float feelScale = 1f;
        /// <summary>World distance to the fixed end the dragged plug never goes below (HoseData.minLength), 0 = none.</summary>
        [System.NonSerialized] public float minLength;
        /// <summary>Liquid in the hose: visible part 0..1 from the fixed start, or from the free end when reversed.</summary>
        [System.NonSerialized] public bool showLiquid;
        [System.NonSerialized] public float liquidFill;
        /// <summary>Draining: the first part of the way (0..1 from the inlet) that is empty again.</summary>
        [System.NonSerialized] public float liquidTail;
        [System.NonSerialized] public bool liquidReverse;
        [System.NonSerialized] public Color liquidCore, liquidBorder;
        /// <summary>LiquidDefinition.Look and the texture of its bubbles (_ItemTex of the liquid material).</summary>
        [System.NonSerialized] public Vector4 liquidLook;
        [System.NonSerialized] public Texture liquidItems;
        // rope nodes, and samples of the drawn curve (the shader takes 40 at most)
        const int Nodes = 14, Steps = 40;
        // RECOVERED ElasticRopeNode.ApplyPrecalculations @0x10544D4: v = inertia + 0.15 (target - pos); pos += v;
        // inertia = v * InertiaCoeff. Runs from ElasticRopeController.FixedUpdate. RECOVERED step: the original never sets
        // Time.fixedDeltaTime (no caller of set_fixedDeltaTime in libil2cpp.so) and its TimeManager.asset Fixed Timestep is
        // 0.02 s, so the rope stepped at 50 Hz. Replayed on a virtual clock; the drawn nodes are interpolated between the
        // last two steps (ESTIMATED, smoothness only: adds at most one step of visual lag, the step physics is unchanged).
        const float RopeSpring = 0.15f, RopeStep = 0.02f;
        const Ease ReturnEase = Ease.OutQuad;   // MEASURED (clip 34.0-34.6 s): remaining distance = (1 - t)^2 over 0.6 s
        // Swing of the free end, MEASURED on the original's level 1 (zDGemUQXF3M, 18-24 s, a hose lying on its side): the
        // plug moves only across the hose, never along it (+-0.2 px), period 1.06 s, first swing ~2 deg to each side,
        // down to a fifth after 4.2 s. The hose keeps its length.
        const float SwayOmega = 5.93f, SwayDamping = 0.065f;
        // A hose standing up swings slower (43-47 s: 2.6 s a swing). It dies down to a full stop, dry or pouring.
        const float SwayOmegaUp = 2.4f;
        // first swing of a hose lying on its side when a puzzle opens (one standing or hanging starts still), limit: radians
        const float SwayStart = 0.045f, SwayMax = 0.12f;
        // Water reaching the open end pushes a hose on its side out straight, then lets it drop (26-28 s); one standing up
        // is thrown to one side by this much
        const float PushTime = 0.5f, KickUp = 0.07f;
        // a rest this close to straight (degrees) is the hose's own droop: it is pulled back straight first, then drops
        const float NaturalDroop = 15f;
        // Water running through a connected hose, MEASURED at 68-70 s: the middle moves from side to side, both ends stay,
        // 2 swings a second, 0.055 x the hose's width to each side, most at 0.6 of the way to the plug, as long as it runs
        const float FlowHz = 2f, FlowWidth = 0.055f, FlowSkew = 1.4f, FlowMaxOfLength = 0.03f, FlowFade = 0.4f;
        // share of a speed change of the rest point (return, joint turning) that throws the end: tuned by eye
        const float SwayInertia = 0.12f;
        // drag: the plug turns after the finger; the link is longer than MaxDistance so a trembling finger does not shake it
        const float DragTrail = 0.8f, DragTurnRate = 30f, AimTurnRate = 14f;

        /// <summary>Spline points in world space + their summed length (ElasticRopeController.splinePoints / splineLength).</summary>
        public readonly System.Collections.Generic.List<Vector3> SplineWorld = new System.Collections.Generic.List<Vector3>(40);
        public float SplineLength { get; private set; }
        /// <summary>
        /// RECOVERED CorrugatedHose.get_Length @0x10DA478: isLengthDynamic ? dynamicLengthMultiplier * elasticRope.splineLength
        /// (+0x78, mesh-local like SplineLength) : pipeLength. The board view reads it for the fill / drain time.
        /// 1 until the first spline is built.
        /// </summary>
        public float FlowLength => isLengthDynamic && SplineLength > 0f ? dynamicLengthMultiplier * SplineLength : 1f;
        HoseParticleSystem[] _particleSystems;

        [Header("Picked up (selected)")]
        [Tooltip("Extra outline width (mesh units) while the hose is held, so the picked hose is outlined.")]
        public float selectedOutline = 0.07f;
        [Tooltip("Outline colour while the hose is held.")]
        public Color selectedOutlineColor = new Color(1f, 1f, 1f, 1f);

        /// <summary>Contact shadow the two collars throw on the body: how far it shows (mesh units) and how dark. Drawn by the
        /// hose shader, so it bends with the hose and ends where the hose does.</summary>
        [System.NonSerialized] public float shadeReach, shadeAlpha;
        const float ShadeSoft = 0.1f;   // mesh units over which it fades out
        float _shadeFrom, _shadeTo;   // uv.x at which the shadow of the fixed / the free collar ends
        static readonly int CollarShadeId = Shader.PropertyToID("_CollarShade"), CoreRadiusId = Shader.PropertyToID("_CoreRadius");

        /// <summary>Half width of the liquid as it is drawn, in world units (Hose2D.shader: 0.85 of _CoreRadius).</summary>
        public float CoreHalfWorld => (material2D ? material2D.GetFloat(CoreRadiusId) : 0.35f) * 0.85f * Mathf.Abs(transform.lossyScale.x);

        [System.NonSerialized] public bool dragging;
        /// <summary>Set while dragging: the world facing (degrees) the plug turns to, NaN = follow the finger as usual.</summary>
        [System.NonSerialized] public float aimAngle = float.NaN;
        bool _selected;
        float _outline2D = 0.1f; Color _outlineColor2D = Color.black;

        /// <summary>Picked up by the finger: the ribbon is drawn with a wider, lighter outline.</summary>
        public void SetSelected(bool on) => _selected = on;

        Vector3 _restLocal; Quaternion _restRot;
        MeshRenderer _mr; MaterialPropertyBlock _mpb; Mesh _mesh;
        readonly Vector4[] _pts = new Vector4[40];
        static readonly int PositionsId = Shader.PropertyToID("_Positions"), StepsId = Shader.PropertyToID("_StepsCount"),
            WaterStartId = Shader.PropertyToID("_WaterStart"), WaterEndId = Shader.PropertyToID("_WaterEnd"),
            WaterColorId = Shader.PropertyToID("_WaterColor"), WaterBorderId = Shader.PropertyToID("_WaterBorderColor"),
            LookId = Shader.PropertyToID("_Look"), ItemTexId = Shader.PropertyToID("_ItemTex"), FlowId = Shader.PropertyToID("_Flow"),
            FillingId = Shader.PropertyToID("_IsFilling");

        // tween state (HoseTweener.HoseTweenState: Returning / Connecting)
        Tween _returnTween, _snapTween;
        bool _returning, _snapping, _connected;
        PlugPose _returnFrom; float _returnE;
        float _sway, _swayVel, _swayPhase;     // angle of the free end about the fixed start (rad), its speed, phase
        float _push, _pushFrom, _flow;         // water pushing the free end straight (s left, from), flow wobble 0..1
        bool _wasPouring;
        bool _swayInit, _baseValid;
        Vector3 _basePrev, _baseVel;           // end without the swing, last frame
        Vector3 _restDirLocal, _returnDirFrom;
        Vector3 _trail; bool _trailValid;      // FollowingNode (FinishDirection) world position while dragging
        Sprite _movableSprite;
        // 2D ribbon state
        MeshRenderer _shadowMr; MaterialPropertyBlock _shadowMpb;
        Vector3[] _v2d; Vector2[] _uv2d0, _uv2d1;
        readonly Vector2[] _segDir = new Vector2[40], _tanS = new Vector2[40];
        readonly float[] _segLen = new float[40], _kapS = new float[40];
        float _halfWidth2D, _shadowRange2D;
        static readonly int Hose2DShadowId = Shader.PropertyToID("_Hose2DShadow");
        static readonly int OutlineRangeId = Shader.PropertyToID("_OutlineRange"),
            OutlineColorId = Shader.PropertyToID("_OutlineColor");
        static readonly int StencilRefId = Shader.PropertyToID("_StencilRef"),
            StencilMaskId = Shader.PropertyToID("_StencilMask"),
            StencilCompId = Shader.PropertyToID("_StencilComp"),
            StencilOpId = Shader.PropertyToID("_StencilOp");
        // rope state
        Vector3[] _place, _ord;                // nodes on the path, and evenly spaced as drawn
        Vector3 _mid, _prevMid, _inertia;      // the middle of the hose trails its place on the path; one rope step ago; its speed
        Vector3 _lastPlace;
        HosePath _path; float _newWay;   // the way the hose runs now; 1 -> 0 after it changed
        float _side;                     // side (sign of the angle) the plug is held on while the finger is behind the fixed end
        bool _midValid;
        float _ropeClock;
        static float[,] s_curve;   // weight of node k at sample j
        Vector3 _applied;           // swing offset in lastPoint.localPosition since the last LateUpdate (parent space: the joint may turn)
        float _appliedTurn;         // and the plug's turn with it (degrees)

        public Vector3 RestPosition => lastPoint.parent.TransformPoint(_restLocal);
        public bool IsSnapping => _snapping;
        public bool IsReturning => _returning;

        /// <summary>Move the rest pose (world); a free hose eases there with the return tween.</summary>
        public void SetRestWorld(Vector3 pos, Quaternion rot, bool animate)
        {
            var par = lastPoint.parent;
            pos.z = lastPoint.position.z;
            _restLocal = par ? par.InverseTransformPoint(pos) : pos;
            _restRot = par ? Quaternion.Inverse(par.rotation) * rot : rot;
            if (_connected || _snapping || dragging) return;
            if (animate) ReturnToRest(); else ResetToRestInstant();
        }

        /// <summary>World rest pose (where the free end returns to).</summary>
        public Vector3 RestWorld => lastPoint.parent ? lastPoint.parent.TransformPoint(_restLocal) : _restLocal;
        public Quaternion RestRotWorld => lastPoint.parent ? lastPoint.parent.rotation * _restRot : _restRot;

        void Awake()
        {
            _restLocal = lastPoint.localPosition; _restRot = lastPoint.localRotation;
            _restDirLocal = lastDirection.localPosition;
            // RECOVERED CorrugatedHose.Awake @0x10D9F70 -> HoseMovementHandler.Initialize: hoseStartRootPosition =
            // hose root position, hoseRightVector = FixedConnector transform axis that points into the wall the start
            // is mounted on (Connector_Hose.up in our hierarchy; which getter the original calls is read from geometry).
            if (movableConnectorMesh is SpriteRenderer msr) _movableSprite = msr.sprite;
            var go = new GameObject("HoseMesh");
            go.transform.SetParent(transform, false);
            go.layer = gameObject.layer;
            _mpb = new MaterialPropertyBlock();
            Setup2D(go);
            // fixed start is always plugged into its pipe -> connected look
            if (startConnectorMesh is SpriteRenderer ssr && connectedSprite) ssr.sprite = connectedSprite;
            // HoseFlowViewHandler.AwakeSetup @0x106A1F4: GetComponentsInChildren<HoseParticleSystem>() -> Initialize(rope)
            _particleSystems = GetComponentsInChildren<HoseParticleSystem>();
            foreach (var ps in _particleSystems) ps.Initialize(this);
        }

        /// <summary>
        /// HoseFlowViewHandler.FillPipe @0x1068D88: reverse = IsReverse(input) (@0x10692B4: input is the movable
        /// HoseConnector); every HoseParticleSystem with info.reverse == reverse starts emitting (inlined Play).
        /// </summary>
        public void OnFillStart(bool reverse)
        {
            if (_particleSystems == null) return;
            foreach (var ps in _particleSystems) if (ps) ps.Play(reverse);
        }

        /// <summary>HoseFlowViewHandler.DrainPipe @0x106A930: kill every system's emit loop (both directions).</summary>
        public void OnDrainStart()
        {
            if (_particleSystems == null) return;
            foreach (var ps in _particleSystems) if (ps) ps.Stop();
        }

        void OnDestroy()
        {
            Kill(ref _returnTween); Kill(ref _snapTween);
            // runtime-built mesh is not owned by any asset: free it with the hose (levels are rebuilt often)
            if (_mesh) Destroy(_mesh);
        }

        // IsActive guard: a reference left over after DOTween.KillAll / a scene clear must not be killed again
        static void Kill(ref Tween t) { if (t != null) { if (t.IsActive()) t.Kill(); t = null; } }


        // ---------------------------------------------------------------- ribbon

        /// <summary>
        /// One camera-facing ribbon with one vertex pair per TubeMesh ring (2P+1 rings: x = i/P and i/P + 0.33/P,
        /// radius largeRadius / smallRadius alternating per i), placed with TubeShader's exact TubeFrame mapping so ribs,
        /// fill and bubbles line up with the original tube. Hose2D.shader draws outline / skin / core / shadow per pixel.
        /// The ribbon is sorted like a sprite (sortingLayerName2D / sortingOrder2D); the shadow is a second renderer.
        /// </summary>
        void Setup2D(GameObject go)
        {
            Material mat = material2D;
            if (!mat) Debug.LogError("[CorrugatedHose] material2D (WaterFlow/Hose2D) not set", this);
            float outline = mat && mat.HasProperty("_OutlineRange") ? mat.GetFloat("_OutlineRange") : 0.1f;
            _shadowRange2D = mat && mat.HasProperty("_ShadowRange") ? mat.GetFloat("_ShadowRange") : 0.5f;
            float shadowGrow = mat && mat.HasProperty("_ShadowGrow") ? mat.GetFloat("_ShadowGrow") : 0f;
            // geometry half width: widest ring + outline + one AA margin (the silhouette itself is cut per pixel).
            // The shadow is the outline hull grown by _ShadowGrow, so the ribbon has to carry that too or it is clipped.
            _outline2D = outline;
            _outlineColor2D = mat && mat.HasProperty("_OutlineColor") ? mat.GetColor("_OutlineColor") : Color.black;
            // the picked-up hose widens the outline: the ribbon has to carry that too or the highlight is clipped
            outline += Mathf.Max(0f, selectedOutline);
            _halfWidth2D = Mathf.Max(largeRadius, smallRadius) + Mathf.Max(0f, outline) + Mathf.Max(0f, shadowGrow) + 0.03f;

            int p = Mathf.Max(1, meshSegmentsCount);
            int rings = 2 * p + 1;   // TubeMesh rings 0..2P (the last ring 2P+1 has no triangles in the original)
            _v2d = new Vector3[rings * 2]; _uv2d0 = new Vector2[rings * 2]; _uv2d1 = new Vector2[rings * 2];
            var tri = new int[(rings - 1) * 6];
            for (int k = 1, t = 0; k < rings; k++)
            {
                int a = 2 * (k - 1), b = a + 1, c = 2 * k, d = c + 1;
                tri[t++] = a; tri[t++] = b; tri[t++] = c;
                tri[t++] = b; tri[t++] = d; tri[t++] = c;
            }
            var m = _mesh = new Mesh { name = "HoseRibbon2D" };
            m.MarkDynamic();
            if (_v2d.Length > 65535) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.vertices = _v2d; m.uv = _uv2d0; m.uv2 = _uv2d1; m.triangles = tri;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 200f);

            go.AddComponent<MeshFilter>().sharedMesh = m;
            _mr = go.AddComponent<MeshRenderer>();
            _mr.sharedMaterial = mat;
            ConfigureFlat(_mr, sortingLayerName2D, sortingOrder2D);

            if (shadow2D)
            {
                var sgo = new GameObject("HoseMeshShadow");
                sgo.transform.SetParent(transform, false);   // same local space as HoseMesh (both identity under the hose)
                sgo.layer = gameObject.layer;
                sgo.AddComponent<MeshFilter>().sharedMesh = m;
                _shadowMr = sgo.AddComponent<MeshRenderer>();
                _shadowMr.sharedMaterial = ShadowMaterial(mat);
                ConfigureFlat(_shadowMr, shadowSortingLayerName2D, shadowSortingOrder2D);
                _shadowMpb = new MaterialPropertyBlock();
                _shadowMpb.SetFloat(Hose2DShadowId, 1f);
                _shadowMr.SetPropertyBlock(_shadowMpb);
            }
        }

        // The shadow needs the shader's stencil guard (one bit, first fragment wins) so hose and pipe shadows
        // that overlap at a joint do not alpha-compound into a dark blob. Stencil state is read from the MATERIAL,
        // never from a property block, so the shadow cannot share the hose's material: one variant per source
        // material, cached, keeps that to a handful of materials for the whole board.
        static readonly System.Collections.Generic.Dictionary<Material, Material> ShadowMats =
            new System.Collections.Generic.Dictionary<Material, Material>();

        static Material ShadowMaterial(Material src)
        {
            if (!src) return null;
            if (ShadowMats.TryGetValue(src, out var sm) && sm) return sm;
            sm = new Material(src) { name = src.name + " (shadow)", hideFlags = HideFlags.DontSave };
            sm.SetFloat(Hose2DShadowId, 1f);
            sm.SetFloat(StencilRefId, 128f);     // bit 7 only: UI masks use the low bits
            sm.SetFloat(StencilMaskId, 128f);
            sm.SetFloat(StencilCompId, 6f);      // NotEqual
            sm.SetFloat(StencilOpId, 2f);        // Replace
            ShadowMats[src] = sm;
            return sm;
        }

        static void ConfigureFlat(MeshRenderer r, string layer, int order)
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            if (!string.IsNullOrEmpty(layer)) r.sortingLayerName = layer;
            r.sortingOrder = order;
        }

        /// <summary>Live sorting change (e.g. a dragged hose drawn above the others).</summary>
        public void SetSorting2D(string layer, int order, int shadowOrder)
        {
            sortingLayerName2D = layer; sortingOrder2D = order; shadowSortingOrder2D = shadowOrder;
            if (_mr) ConfigureFlat(_mr, layer, order);
            if (_shadowMr) ConfigureFlat(_shadowMr, shadowSortingLayerName2D, shadowOrder);
        }

        /// <summary>
        /// Rebuilds the ribbon from _pts (mesh-local spline samples, the same array TubeShader receives).
        /// Ring placement = TubeFrame: t = sat(1 - (1 - x) / vp), segment i0 = int((steps - 1 - 0.001) t), linear in it.
        /// Unlike TubeFrame's per-segment angle, the ribbon normal is the blend of averaged sample tangents (no kinks).
        /// Robustness: zero-length segments borrow a neighbour's direction; the inner side of a bend is limited to 0.9 of
        /// the local curvature radius, and never steps backwards along the previous ring's tangent, so no triangle flips
        /// when the end is dragged close to the root. A clamped side keeps uv 0/1 (its profile is squeezed, not cut).
        /// </summary>
        void Build2DMesh(float len, int steps)
        {
            if (_v2d == null || steps < 2) return;
            int segs = steps - 1;
            // segment directions; degenerate ones borrow the nearest valid direction
            int firstValid = -1;
            for (int j = 0; j < segs; j++)
            {
                Vector2 d = (Vector2)(_pts[j + 1] - _pts[j]);
                float l = d.magnitude;
                _segLen[j] = l;
                if (l > 1e-5f) { _segDir[j] = d / l; if (firstValid < 0) firstValid = j; }
                else _segDir[j] = Vector2.zero;
            }
            if (firstValid < 0) { for (int j = 0; j < segs; j++) _segDir[j] = Vector2.right; firstValid = 0; }
            for (int j = 0; j < firstValid; j++) _segDir[j] = _segDir[firstValid];
            for (int j = firstValid + 1; j < segs; j++) if (_segDir[j] == Vector2.zero) _segDir[j] = _segDir[j - 1];
            // sample tangents (averaged) + signed curvature (turn angle / mean segment length)
            for (int j = 0; j < steps; j++)
            {
                if (j == 0) { _tanS[j] = _segDir[0]; continue; }
                if (j == steps - 1) { _tanS[j] = _segDir[segs - 1]; continue; }
                Vector2 a = _segDir[j - 1], b = _segDir[j];
                Vector2 s = a + b;
                _tanS[j] = s.sqrMagnitude > 1e-6f ? s.normalized : b;
                float ds = 0.5f * (_segLen[j - 1] + _segLen[j]);
                float ang = Vector2.SignedAngle(a, b) * Mathf.Deg2Rad;
                _kapS[j] = ds > 1e-5f ? ang / ds : 0f;
            }
            _kapS[0] = steps > 2 ? _kapS[1] : 0f;
            _kapS[steps - 1] = steps > 2 ? _kapS[steps - 2] : 0f;

            int p = Mathf.Max(1, meshSegmentsCount);
            int rings = _v2d.Length / 2;
            float step = 1f / p, pairGap = step * 0.33f;
            float vp = Mathf.Clamp01(len / VisiblePartLength);
            float stepsF = segs - 0.001f;
            float H = _halfWidth2D;
            Vector3 prevL = default, prevR = default; Vector2 prevT = Vector2.right;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue, zc = 0f;
            for (int k = 0; k < rings; k++)
            {
                int i = k >> 1;
                float x = step * i + ((k & 1) != 0 ? pairGap : 0f);
                float radius = (i & 1) == 0 ? largeRadius : smallRadius;
                float t = vp > 1e-6f ? Mathf.Clamp01(1f - (1f - x) / vp) : (x >= 1f ? 1f : 0f);
                float f = stepsF * t;
                int i0 = Mathf.Min((int)f, segs - 1);
                float fr = f - i0;
                Vector3 c = Vector3.LerpUnclamped(_pts[i0], _pts[i0 + 1], fr);
                Vector2 T = Vector2.LerpUnclamped(_tanS[i0], _tanS[i0 + 1], fr);
                T = T.sqrMagnitude > 1e-8f ? T.normalized : _segDir[i0];
                float kap = Mathf.LerpUnclamped(_kapS[i0], _kapS[i0 + 1], fr);
                Vector3 n = new Vector3(-T.y, T.x, 0f);   // TubeFrame's +vertex.y direction (-sin, cos)
                float hL = H, hR = H;                      // L = +n side (uv.y 1), R = -n side (uv.y 0)
                if (kap > 1e-4f) hL = Mathf.Min(hL, 0.9f / kap);       // left turn: +n side is inside the bend
                else if (kap < -1e-4f) hR = Mathf.Min(hR, 0.9f / -kap);
                if (k > 0)
                {
                    hL = NoBacktrack(c, n, hL, prevL, prevT);
                    hR = NoBacktrack(c, -n, hR, prevR, prevT);
                }
                Vector3 vL = c + n * hL, vR = c - n * hR;
                _v2d[2 * k] = vR; _v2d[2 * k + 1] = vL;
                _uv2d0[2 * k] = new Vector2(t, 0f); _uv2d0[2 * k + 1] = new Vector2(t, 1f);
                var rh = new Vector2(radius, H);
                _uv2d1[2 * k] = rh; _uv2d1[2 * k + 1] = rh;
                prevL = vL; prevR = vR; prevT = T;
                minX = Mathf.Min(minX, Mathf.Min(vL.x, vR.x)); maxX = Mathf.Max(maxX, Mathf.Max(vL.x, vR.x));
                minY = Mathf.Min(minY, Mathf.Min(vL.y, vR.y)); maxY = Mathf.Max(maxY, Mathf.Max(vL.y, vR.y));
                zc = c.z;
            }
            if (startAnchor2D && len > 1e-4f)
            {
                // skin: the start ring moves to the fixed plate's centre (hidden under it), whatever the start tangent
                Vector3 a = transform.InverseTransformPoint(startAnchor2D.position);
                Vector3 off = new Vector3(a.x - _v2d[0].x * 0.5f - _v2d[1].x * 0.5f, a.y - _v2d[0].y * 0.5f - _v2d[1].y * 0.5f, 0f);
                if (Vector2.Dot(off, _tanS[0]) < 0f)
                {
                    _v2d[0] += off; _v2d[1] += off;
                    float ds = off.magnitude / len;
                    _uv2d0[0].x -= ds; _uv2d0[1].x -= ds;
                    float ex = off.magnitude;
                    minX -= ex; minY -= ex; maxX += ex; maxY += ex;
                }
                if (startConnectorMesh)
                {
                    // a hose that leaves at an angle has slanted rings: no corner of them comes out behind the collar
                    Vector3 cax = transform.InverseTransformVector(startConnectorMesh.transform.right); cax.z = 0f; cax.Normalize();
                    if (Vector2.Dot(cax, _tanS[0]) < 0f) cax = -cax;   // collar axis, towards the hose
                    for (int k = 0; k < rings; k++)
                    {
                        if (_uv2d0[2 * k].x * len > _halfWidth2D) break;   // the body itself may well turn back past the collar
                        bool moved = false;
                        for (int v = 0; v < 2; v++)
                        {
                            float behind = Vector2.Dot(_v2d[2 * k + v] - a, cax);
                            if (behind < 0f) { _v2d[2 * k + v] -= cax * behind; moved = true; }
                        }
                        if (!moved && k > 0) break;
                    }
                }
            }
            else if (startExtend2D > 0f && len > 1e-4f)
            {
                Vector3 t0 = (Vector3)_tanS[0];
                _v2d[0] -= t0 * startExtend2D; _v2d[1] -= t0 * startExtend2D;
                _uv2d0[0].x -= startExtend2D / len; _uv2d0[1].x -= startExtend2D / len;
                minX -= startExtend2D; minY -= startExtend2D; maxX += startExtend2D; maxY += startExtend2D;
            }
            _endTan = _tanS[steps - 1];
            if (endExtend2D > 0f && len > 1e-4f)
            {
                // skin: push the first / last ring out along the end tangents so the ribbon reaches under c_1 / o_2
                int last = rings - 1;
                Vector3 t1 = (Vector3)_tanS[steps - 1];
                _v2d[2 * last] += t1 * endExtend2D; _v2d[2 * last + 1] += t1 * endExtend2D;
                float de = endExtend2D / len, ex = endExtend2D;
                _uv2d0[2 * last].x += de; _uv2d0[2 * last + 1].x += de;
                minX -= ex; minY -= ex; maxX += ex; maxY += ex;
            }
            if (len > 1e-4f && PlugSpan(out Vector3 ax, out float sMin, out float sMax))
            {
                // skin: the ribbon's end ring must sit inside the o_2 plug's footprint along the hose axis, in every
                // state (rest, drag, connected, leak) - never poke out past the plug nor leave a gap before it
                int last = rings - 1;
                float lo = sMin + PlugEndMargin * (sMax - sMin), hi = sMax - PlugEndMargin * (sMax - sMin);
                Vector3 ce = (_v2d[2 * last] + _v2d[2 * last + 1]) * 0.5f;
                float se = Vector3.Dot(ce, ax), d = Mathf.Clamp(se, lo, hi) - se;
                if (Mathf.Abs(d) > 1e-5f)
                {
                    _v2d[2 * last] += ax * d; _v2d[2 * last + 1] += ax * d;
                    _uv2d0[2 * last].x += d / len; _uv2d0[2 * last + 1].x += d / len;
                    float ex = Mathf.Abs(d);
                    minX -= ex; minY -= ex; maxX += ex; maxY += ex;
                }
                // earlier rings never stick out past the plug's far edge either
                for (int k = last - 1; k > 0; k--)
                {
                    if ((1f - _uv2d0[2 * k].x) * len > _halfWidth2D) break;
                    bool moved = false;
                    for (int v = 0; v < 2; v++)
                    {
                        float sv = Vector3.Dot(_v2d[2 * k + v], ax);
                        if (sv > hi) { _v2d[2 * k + v] -= ax * (sv - hi); moved = true; }
                    }
                    if (!moved) break;
                }
            }
            _shadeFrom = ShadeEnd(startConnectorMesh, 0, 1, _tanS[0]);
            _shadeTo = ShadeEnd(movableConnectorMesh, rings - 1, -1, -_endTan);
            _mesh.SetVertices(_v2d);
            _mesh.SetUVs(0, _uv2d0);
            _mesh.SetUVs(1, _uv2d1);
            // the shadow renderer shares the mesh and draws it _ShadowRange lower: include that in the bounds
            minY -= Mathf.Abs(_shadowRange2D);
            _mesh.bounds = new Bounds(new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, zc),
                new Vector3(maxX - minX + 0.1f, maxY - minY + 0.1f, 1f));
        }

        /// <summary>Fraction of the plug's length kept between the ribbon's end ring and either plug edge.</summary>
        public const float PlugEndMargin = 0.2f;

        /// <summary>uv.x at which the contact shadow of a collar ends: shadeReach along the drawn body from the collar's edge.
        /// Measured on the rings, because uv.x is not spaced evenly along a bent hose.</summary>
        float ShadeEnd(Renderer collar, int k, int step, Vector2 inward)
        {
            int rings = _v2d.Length / 2;
            float none = step > 0 ? -1f : 2f;
            if (shadeReach <= 0f || !(collar is SpriteRenderer sr) || !sr.enabled || !sr.sprite) return none;
            Vector3 Mid(int i) => (_v2d[2 * i] + _v2d[2 * i + 1]) * 0.5f;
            var b = sr.sprite.bounds;
            Vector2 c = transform.InverseTransformPoint(sr.transform.TransformPoint(b.center));
            Vector2 half = transform.InverseTransformVector(sr.transform.TransformVector(new Vector3(b.extents.x, 0f, 0f)));
            if (Vector2.Dot(half, inward) < 0f) half = -half;   // towards the body
            Vector2 axis = half.normalized;
            float left = shadeReach, edge = Vector2.Dot(c + half, axis);
            for (; k + step >= 0 && k + step < rings; k += step)
            {
                Vector2 p = Mid(k), q = Mid(k + step);
                float from = Vector2.Dot(p, axis), to = Vector2.Dot(q, axis), t = 0f;
                if (left == shadeReach && from < edge)   // still under the collar
                {
                    if (to <= edge) continue;
                    t = (edge - from) / (to - from);
                }
                float d = (q - p).magnitude * (1f - t);
                if (d >= left) return Mathf.Lerp(_uv2d0[2 * k].x, _uv2d0[2 * (k + step)].x, t + (1f - t) * left / Mathf.Max(d, 1e-5f));
                left -= d;
            }
            return none;
        }

        /// <summary>Hose-local end axis (last tangent) and the o_2 plug sprite's extent projected on it. False when
        /// there is no visible sprite plug (hidden cap).</summary>
        bool PlugSpan(out Vector3 ax, out float sMin, out float sMax)
        {
            ax = default; sMin = sMax = 0f;
            if (!(movableConnectorMesh is SpriteRenderer sr) || !sr.enabled || !sr.sprite || _v2d == null) return false;
            ax = ((Vector3)EndTangent()).normalized;
            if (ax.sqrMagnitude < 0.5f) return false;
            Bounds b = sr.sprite.bounds;
            sMin = float.MaxValue; sMax = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 lp = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, 0f);
                Vector3 hp = transform.InverseTransformPoint(sr.transform.TransformPoint(lp));
                hp.z = 0f;
                float s = Vector3.Dot(hp, ax);
                sMin = Mathf.Min(sMin, s); sMax = Mathf.Max(sMax, s);
            }
            return true;
        }

        Vector2 _endTan = Vector2.right;
        Vector2 EndTangent() => _endTan;

        /// <summary>Largest h &lt;= want so the side vertex c + dir h does not move backwards along prevT from prev.</summary>
        static float NoBacktrack(Vector3 c, Vector3 dir, float want, Vector3 prev, Vector2 prevT)
        {
            Vector2 pt = prevT;
            float a = Vector2.Dot((Vector2)(c - prev), pt);
            float b = Vector2.Dot((Vector2)dir, pt);
            if (a + b * want >= -1e-5f) return want;
            if (b < -1e-6f) return Mathf.Clamp(-a / b, 0f, want);
            return want;   // the centre itself went backwards (degenerate spline): leave the side as is
        }

        /// <summary>Remove the additive idle offset before somebody else takes over lastPoint.</summary>
        void ClearOffset()
        {
            lastPoint.localPosition -= _applied;
            lastPoint.localRotation = Quaternion.Euler(0f, 0f, -_appliedTurn) * lastPoint.localRotation;
            ForgetOffset();
        }

        /// <summary>The seen pose, swing included, becomes the pose.</summary>
        void ForgetOffset() { _applied = Vector3.zero; _appliedTurn = 0f; }

        /// <summary>
        /// Moves the dragged plug the share k of the way to a world position. It stays in front of the fixed end (RECOVERED
        /// HoseMovementHandler.boundAngle 0) and swings round it: angle and distance move separately, so a finger behind the
        /// fixed end holds the plug still beside it. Beside the fixed end it keeps further out, the hose has to turn round there.
        /// </summary>
        public void DragTowards(Vector3 worldPos, float k)
        {
            // an absolute position: the swing offset is simply forgotten (not subtracted)
            ForgetOffset();
            Kill(ref _snapTween); _snapping = false;
            Kill(ref _returnTween); _returning = false;
            _connected = false;
            Vector3 root = firstPoint.position, wallOut = WallOut();
            Vector2 to = worldPos - root, now = lastPoint.position - root;
            float a = Vector2.SignedAngle(wallOut, to), at = Vector2.SignedAngle(wallOut, now), far = to.magnitude;
            if (Mathf.Abs(a) <= 90f || _side == 0f) _side = Mathf.Sign(Mathf.Abs(a) > 90f ? at : a);
            if (Mathf.Abs(a) > 90f)
            {
                if (Mathf.Abs(a) < 150f) _side = Mathf.Sign(a);   // straight behind: it stays on the side it is
                far *= Mathf.Abs(Mathf.Sin(a * Mathf.Deg2Rad));
                a = 90f * _side;
            }
            float turn = Mathf.Min(Mathf.Abs(a - at) * k, MaxSwing * Time.deltaTime);
            a = Mathf.MoveTowards(at, a, turn);
            float min = minOffsetFromStart * Mathf.Lerp(1f, BesideOffset, Mathf.SmoothStep(0f, 1f, Mathf.Abs(a) / 90f));
            float r = Mathf.Max(Mathf.Max(min, minLength), Mathf.Lerp(now.magnitude, far, k));
            Vector3 p = root + Quaternion.Euler(0f, 0f, a) * wallOut * r; p.z = lastPoint.position.z;
            lastPoint.position = p;
            ShowMovableCoupler();
        }

        /// <summary>The plug beside the fixed end keeps this much more distance than one straight in front.</summary>
        const float BesideOffset = 1.7f;
        /// <summary>Fastest the plug swings round the fixed end (degrees a second).</summary>
        const float MaxSwing = 540f;

        /// <summary>-hoseRightVector from the fixed start (CorrugatedHose.Awake, see there).</summary>
        Vector3 WallOut()
        {
            var fixedConn = firstPoint ? firstPoint.Find("Connector_Hose") : null;
            Vector3 into = fixedConn ? fixedConn.up : firstPoint.position - firstDirection.position;
            into.z = 0f;
            return into.sqrMagnitude > 1e-6f ? -into.normalized : Vector3.right;
        }

        /// <summary>HoseTweener.CreateReturnSequence(returnTime, startPosition, ...): free end back to its rest node.</summary>
        public void ReturnToRest()
        {
            ForgetOffset();   // start from where the plug is seen
            Kill(ref _snapTween); _snapping = false;
            Kill(ref _returnTween);
            _connected = false;
            _returnFrom = PoseOf(lastPoint.position, lastPoint.position - lastDirection.position, _path);
            _returnDirFrom = lastDirection.localPosition;
            _trailValid = false;
            _returnE = 0f; _returning = true;
            ShowMovableCoupler();
            _returnTween = DOTween.To(() => _returnE, x => _returnE = x, 1f, Mathf.Max(0.01f, returnTime))
                .SetEase(ReturnEase)
                .OnComplete(() =>
                {
                    _returnTween = null; _returning = false;
                    ForgetOffset();   // the pose below has no swing in it
                    lastPoint.localPosition = _restLocal; lastPoint.localRotation = _restRot;
                    lastDirection.localPosition = _restDirLocal;
                    _sway = ToStraight(); _swayVel = 0f; _push = 0f; _swayInit = true; _baseValid = false;   // drops from straight
                });
        }

        /// <summary>
        /// RECOVERED HoseMovementHandler.Connector_OnConnectionAttempt @0x10DEC98 + HoseTweener.CreateConnectionTween
        /// @0x10DF17C: Finish hovers at target + hover up (0.25 s; 2.5 in the original, FollowingNode turns to face -up at MaxDistance 0.3),
        /// waits 0.1 s, plunges to target = T + 2 (0.3 + 0.35) up = T + 1.3 up (0.2 s). The movable coupler root ends at
        /// T + 1.6 up: its cap (Mesh at y -0.29) meets the pipe cap flush, both stay visible (MEASURED vid2 286-330).
        /// target: up = out of the mouth. onConnected = the tween's OnComplete (connect FX).
        /// </summary>
        public void SnapTo(Transform target, float hoverDistance, System.Action onConnected = null)
        {
            ForgetOffset();   // start from where the plug is seen
            Kill(ref _returnTween); _returning = false;
            Kill(ref _snapTween);
            _connected = true;
            _trailValid = false;

            Vector3 up = target.up; up.z = 0f;
            up = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
            float ang = Mathf.Atan2(-up.y, -up.x) * Mathf.Rad2Deg;
            Quaternion toRot = Quaternion.Euler(0, 0, ang);   // Finish +x = -up (nodeDir)
            Vector3 T = target.position;
            Vector3 fin = T + up * (2f * (FollowMaxDistance + ConnectorDefaultHeight) * feelScale);
            fin.z = lastPoint.position.z;   // original writes z = 0 (hose plane); keep our hose plane
            Vector3 hover = fin + up * hoverDistance;

            Transform par = lastPoint.parent;
            Vector3 finL = par ? par.InverseTransformPoint(fin) : fin;
            Vector3 dirL = new Vector3(-FollowMaxDistance, 0f, 0f);   // parent.InverseTransformDirection(up) * MaxDistance

            _snapping = true;
            var seq = DOTween.Sequence();
            PlugPose from = PoseOf(lastPoint.position, lastPoint.position - lastDirection.position, _path), goal = PoseOf(hover, -up, _path);
            Vector3 dirFrom = lastDirection.localPosition;
            seq.Append(DOVirtual.Float(0f, 1f, SnapHoverDuration, e =>
            {
                lastDirection.localPosition = Vector3.LerpUnclamped(dirFrom, dirL, e);
                Swing(from, goal, e, e, hover.z);
            }).SetEase(SnapEase));
            seq.AppendInterval(SnapWait);
            seq.Append(lastPoint.DOLocalMove(finL, SnapPlungeDuration).SetEase(SnapEase));
            seq.OnComplete(() =>
            {
                _snapTween = null; _snapping = false;
                // exact final pose, recomputed from the target so a moved segment cannot leave it off by a hair
                Vector3 T2 = target.position;
                Vector3 f2 = T2 + up * (2f * (FollowMaxDistance + ConnectorDefaultHeight) * feelScale); f2.z = lastPoint.position.z;
                lastPoint.SetPositionAndRotation(f2, toRot);
                lastDirection.localPosition = dirL;
                // Both caps stay visible and green (MEASURED vid2 286-330). The darker "connected" tint + blink after
                // landing (HoseConnectorTweener.Tweener_OnMaterialSet) is not decoded: the cap keeps its material.
                onConnected?.Invoke();
            });
            _snapTween = seq;
        }

        /// <summary>Final pose of <see cref="SnapTo"/> without the tween (level start / undo). Connected state, no idle sway.</summary>
        public void SnapToInstant(Transform target)
        {
            ClearOffset();
            Kill(ref _returnTween); _returning = false;
            Kill(ref _snapTween); _snapping = false;
            _connected = true;
            _trailValid = false;
            Vector3 up = target.up; up.z = 0f;
            up = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
            Quaternion toRot = Quaternion.Euler(0, 0, Mathf.Atan2(-up.y, -up.x) * Mathf.Rad2Deg);
            Vector3 T = target.position;
            Vector3 fin = T + up * (2f * (FollowMaxDistance + ConnectorDefaultHeight) * feelScale); fin.z = lastPoint.position.z;
            lastPoint.SetPositionAndRotation(fin, toRot);
            lastDirection.localPosition = new Vector3(-FollowMaxDistance, 0f, 0f);
            ShowMovableCoupler();
        }

        /// <summary>Back to the rest pose at once (no tween).</summary>
        public void ResetToRestInstant()
        {
            ClearOffset();
            Kill(ref _returnTween); _returning = false;
            Kill(ref _snapTween); _snapping = false;
            _connected = false;
            _trailValid = false;
            lastPoint.localPosition = _restLocal; lastPoint.localRotation = _restRot;
            lastDirection.localPosition = _restDirLocal;
            ShowMovableCoupler();
        }

        void ShowMovableCoupler()
        {
            if (!movableConnectorMesh) return;
            movableConnectorMesh.enabled = true;
            if (_movableSprite && movableConnectorMesh is SpriteRenderer msr) msr.sprite = _movableSprite;
        }

        /// <summary>
        /// One frame of the pendulum: the free end swings about the fixed start at a constant distance, slowly dying down.
        /// Its joint turning throws it the other way, water reaching the open end pushes it. Returns the offset of the end.
        /// </summary>
        Vector3 StepSway(bool free, float dt)
        {
            Vector3 pos = lastPoint.position, arm = pos - firstPoint.position; arm.z = 0f;
            float len = arm.magnitude;
            Vector3 vel = _baseValid && dt > 1e-5f ? (pos - _basePrev) / dt : Vector3.zero, dv = vel - _baseVel;
            if (!_baseValid) dv = Vector3.zero;
            _basePrev = pos; _baseVel = vel; _baseValid = true;
            if (!free || len < 1e-3f) { _sway = _swayVel = _push = 0f; _swayInit = true; return Vector3.zero; }
            float up = Mathf.Max(0f, Outward().y), side = 1f - up * up;
            float omega = Mathf.Lerp(SwayOmegaUp, SwayOmega, side);
            if (!_swayInit)
            {
                _swayInit = true;
                _swayPhase = Random.value * 6.2832f;   // hoses do not swing in step
                float start = SwayStart * Mathf.Abs(Outward().x);
                _sway = start * Mathf.Cos(_swayPhase); _swayVel = start * omega * Mathf.Sin(_swayPhase);
            }
            bool pouring = showLiquid && liquidFill >= 1f && liquidTail <= 0f && !liquidReverse;
            if (pouring && !_wasPouring)
            {
                if (ToStraight() != 0f) { _push = PushTime; _pushFrom = _sway; }
                else _swayVel += (_swayPhase > 3.1416f ? 1f : -1f) * KickUp * omega;
            }
            _wasPouring = pouring;
            if (_push > 0f)
            {
                _push -= dt;
                float left = Mathf.Clamp01(_push / PushTime);
                _sway = Mathf.Lerp(ToStraight(), _pushFrom, left * left); _swayVel = 0f;
                return Quaternion.Euler(0f, 0f, _sway * Mathf.Rad2Deg) * arm - arm;
            }
            _swayVel -= SwayInertia * (arm.x * dv.y - arm.y * dv.x) / (len * len);
            const int sub = 4;
            float h = Mathf.Min(dt, 0.05f) / sub;
            for (int i = 0; i < sub; i++)
            {
                _swayVel += (-omega * omega * _sway - 2f * SwayDamping * omega * _swayVel) * h;
                _sway += _swayVel * h;
            }
            float max = Mathf.Max(SwayMax, Mathf.Abs(ToStraight()));
            if (Mathf.Abs(_sway) > max) { _sway = Mathf.Sign(_sway) * max; if (_sway * _swayVel > 0f) _swayVel = 0f; }
            return Quaternion.Euler(0f, 0f, _sway * Mathf.Rad2Deg) * arm - arm;
        }

        /// <summary>World direction straight out of the fixed end.</summary>
        Vector2 Outward() => ((Vector2)(firstDirection.position - firstPoint.position)).normalized;

        /// <summary>Swing angle (rad) at which the resting hose is straight; 0 when its rest is bent for another reason.</summary>
        float ToStraight()
        {
            float droop = Vector2.SignedAngle(Outward(), RestWorld - firstPoint.position);
            return Mathf.Abs(droop) > 1f && Mathf.Abs(droop) <= NaturalDroop ? -droop * Mathf.Deg2Rad : 0f;
        }

        /// <summary>The hose bends as one arc, so the plug turns about twice as far as the end moves round.</summary>
        float TurnPerSway()
        {
            float s = ToStraight();
            if (s == 0f) return 2f;
            return Mathf.Clamp(-Vector2.SignedAngle(Outward(), RestRotWorld * Vector3.right) * Mathf.Deg2Rad / s, 0.5f, 3f);
        }

        /// <summary>Free end seen from the fixed end, in degrees off straight out: where it is, how far, and how far the hose has
        /// turned on the way to it. A return and a connection blend these, so the plug swings back round the way it came and the hose unrolls;
        /// on a straight line it would pass close by the fixed end and the hose would curl up and fold.</summary>
        struct PlugPose { public float angle, far, turned; }

        PlugPose PoseOf(Vector3 last, Vector2 facing, HosePath now)
        {
            Vector2 first = firstPoint.position, outward = Outward(), arm = (Vector2)last - first;
            var path = HosePath.Find(first, last, outward, facing, PipeWidth, now);
            float a = Vector2.SignedAngle(outward, arm);
            if (Mathf.Abs(a) > 120f && a * path.turn1 < 0f) a += 360f * path.turn1;   // behind the fixed end, reached round the other side
            return new PlugPose { angle = a, far = arm.magnitude, turned = path.Turned * Mathf.Rad2Deg };
        }

        /// <summary>Puts the plug the share e of the way round (shorter: of the way in) from one pose to another.</summary>
        void Swing(PlugPose from, PlugPose to, float e, float shorter, float z)
        {
            float tip = Vector2.SignedAngle(Vector2.right, -lastDirection.localPosition);   // the plug's facing in its own frame
            float outward = Vector2.SignedAngle(Vector2.right, Outward());
            Vector3 p = firstPoint.position + Quaternion.Euler(0f, 0f, outward + Mathf.LerpUnclamped(from.angle, to.angle, e)) * Vector3.right
                        * Mathf.LerpUnclamped(from.far, to.far, shorter);
            p.z = z;
            lastPoint.SetPositionAndRotation(p, Quaternion.Euler(0f, 0f, outward + Mathf.LerpUnclamped(from.turned, to.turned, e) - tip));
        }

        void LateUpdate()
        {
            // take last frame's additive offset back out (DragTowards already discarded it if it ran this frame)
            ClearOffset();
            Transform par = lastPoint.parent;

            if (_returning)
            {
                // _returnE is the eased 0..1 progress driven by the return tween
                // to the straight pose; it drops to its rest from there
                float s = ToStraight() * Mathf.Rad2Deg;
                Vector3 first = firstPoint.position, to = first + Quaternion.Euler(0f, 0f, s) * (RestWorld - first);
                to.z = RestWorld.z;
                Quaternion rot = Quaternion.Euler(0f, 0f, s * TurnPerSway()) * RestRotWorld;
                lastDirection.localPosition = Vector3.LerpUnclamped(_returnDirFrom, _restDirLocal, _returnE);
                Swing(_returnFrom, PoseOf(to, rot * -_restDirLocal, default), _returnE, _returnE * _returnE, to.z);   // round first, then shorter
            }
            if (dragging) UpdateFollowingNode();
            else { _trailValid = false; _side = 0f; }

            Vector3 offset = StepSway(!dragging && !_connected && !_snapping && !_returning, Time.deltaTime);
            _applied = par ? par.InverseTransformVector(offset) : offset;
            _appliedTurn = _sway * Mathf.Rad2Deg * TurnPerSway();
            lastPoint.localPosition += _applied;
            lastPoint.localRotation = Quaternion.Euler(0f, 0f, _appliedTurn) * lastPoint.localRotation;
            _flow = Mathf.MoveTowards(_flow, _connected && !_snapping && showLiquid && liquidFill > 0f ? 1f : 0f, Time.deltaTime / FlowFade);
            UpdateSpline();
        }

        /// <summary>
        /// FollowingNode (FinishDirection) while dragging: trails the dragged Finish at MaxDistance 0.3 (RECOVERED), the
        /// tip turns to face away from it. The trailing rule (node pulled
        /// along like a rope link) and the chord bound are ESTIMATED readings of UpdatePosition @0x10578D8.
        /// </summary>
        void UpdateFollowingNode()
        {
            Vector3 tip = lastPoint.position;
            if (!_trailValid) { _trail = lastDirection.position; _trailValid = true; _faceSlack = 180f; }
            // In reach of a port the plug already points INTO it (the pose SnapTo will finish in), instead of turning
            // after the finger: the arc bound is skipped so it really aims there, however the finger comes at it.
            if (!float.IsNaN(aimAngle))
            {
                float aim = Mathf.LerpAngle(lastPoint.eulerAngles.z, aimAngle, 1f - Mathf.Exp(-AimTurnRate * Time.deltaTime));
                lastPoint.rotation = Quaternion.Euler(0f, 0f, aim);
                lastDirection.localPosition = new Vector3(-FollowMaxDistance, 0f, 0f);
                _trail = tip - (Quaternion.Euler(0f, 0f, aim) * Vector3.right) * (DragTrail * feelScale);
                _trail.z = tip.z;
                _faceSlack = 180f;
                return;
            }
            // No port in reach: the plug faces the way the hose arrives when it leaves the fixed end in one round bend and then runs
            // straight to the plug (inside that bend: one tighter bend all the way). It depends only on where the plug is, not on how
            // it got there, so a fast drag cannot leave it turned against the body, which then had to loop round or fold.
            Vector2 wall = WallOut(), chord = (Vector2)(tip - firstPoint.position);
            float outAngle = Mathf.Atan2(wall.y, wall.x) * Mathf.Rad2Deg, want = outAngle;
            if (chord.sqrMagnitude > 1e-6f)
            {
                float x = Vector2.Dot(chord, wall), y = wall.x * chord.y - wall.y * chord.x, sgn = y < 0f ? -1f : 1f, r = DragBend * PipeWidth;
                float cx = x, cy = Mathf.Abs(y) - r, d = Mathf.Sqrt(cx * cx + cy * cy);
                float turn = d > r ? Mathf.Atan2(cy, cx) + Mathf.Asin(r / d) : 2f * Mathf.Atan2(Mathf.Abs(y), x);
                want = outAngle + sgn * Mathf.Clamp(turn * Mathf.Rad2Deg, 0f, MostFaceTurn);
            }
            _faceSlack = Mathf.MoveTowards(_faceSlack, FaceSlack, FaceSlackRate * Time.deltaTime);
            float ang = Mathf.LerpAngle(lastPoint.eulerAngles.z, want, 1f - Mathf.Exp(-DragTurnRate * Time.deltaTime));
            ang = want + Mathf.Clamp(Mathf.DeltaAngle(want, ang), -_faceSlack, _faceSlack);
            lastPoint.rotation = Quaternion.Euler(0f, 0f, ang);
            lastDirection.localPosition = new Vector3(-FollowMaxDistance, 0f, 0f);
            _trail = tip - (Quaternion.Euler(0f, 0f, ang) * Vector3.right) * (DragTrail * feelScale);
            _trail.z = tip.z;
        }

        /// <summary>Radius (pipe widths) of the bend out of the fixed end the dragged plug's facing is worked out for.</summary>
        const float DragBend = 1.5f;
        /// <summary>Most the dragged plug turns off straight out of the fixed end (degrees): beside it, it does not hook back in.</summary>
        const float MostFaceTurn = 150f;
        /// <summary>Most the dragged plug may be turned off that facing (degrees); right after it is picked up or leaves a port's
        /// zone it may be further off and closes in at FaceSlackRate degrees a second, so it never jumps.</summary>
        const float FaceSlack = 12f, FaceSlackRate = 700f;
        float _faceSlack = 180f;

        /// <summary>Clamped uniform cubic B-spline over the nodes: starts and ends in the first / last node, along the line to the next.</summary>
        static float[,] Curve()
        {
            if (s_curve != null) return s_curve;
            var w = new float[Nodes, Steps];
            float Knot(int i) => Mathf.Clamp(i - 3, 0, Nodes - 3);
            var b = new float[Nodes + 3];
            for (int j = 0; j < Steps; j++)
            {
                float u = Mathf.Min(j / (Steps - 1f), 0.99999f) * (Nodes - 3);
                for (int i = 0; i < b.Length; i++) b[i] = u >= Knot(i) && u < Knot(i + 1) ? 1f : 0f;
                for (int q = 1; q <= 3; q++)
                    for (int i = 0; i < b.Length - q; i++)
                    {
                        float l = Knot(i + q) - Knot(i), r = Knot(i + q + 1) - Knot(i + 1);
                        b[i] = (l > 0f ? (u - Knot(i)) / l * b[i] : 0f) + (r > 0f ? (Knot(i + q + 1) - u) / r * b[i + 1] : 0f);
                    }
                for (int k = 0; k < Nodes; k++) w[k, j] = b[k];
            }
            return s_curve = w;
        }

        /// <summary>RECOVERED ElasticRopeController.Uniform @0x10555D0: same count, ends kept, equal arc-length spacing.</summary>
        static void Uniform(Vector3[] pre, Vector3[] ord)
        {
            int n = pre.Length;
            float total = 0f;
            for (int i = 1; i < n; i++) total += Vector3.Distance(pre[i], pre[i - 1]);
            ord[0] = pre[0]; ord[n - 1] = pre[n - 1];
            if (total < 1e-6f) { for (int i = 1; i < n - 1; i++) ord[i] = pre[i]; return; }
            float seg = total / (n - 1);
            int s = 1; float acc = 0f, cur = Vector3.Distance(pre[0], pre[1]);
            for (int i = 1; i < n - 1; i++)
            {
                float want = seg * i;
                while (acc + cur < want && s < n - 1) { acc += cur; s++; cur = Vector3.Distance(pre[s - 1], pre[s]); }
                float t = cur > 1e-6f ? (want - acc) / cur : 0f;
                ord[i] = Vector3.Lerp(pre[s - 1], pre[s], Mathf.Clamp01(t));
            }
        }

        /// <summary>
        /// Settled spline (no sway, no inertia) this hose would draw with its free end at <paramref name="last"/> and the
        /// plug pointing along <paramref name="plugDir"/> (rest pose: lastDirection sits behind the plug, so dL = -plugDir).
        /// Same steps as UpdateSpline at steady state; does not touch the live rope. Used by the board view to pick rest poses.
        /// </summary>
        public void PredictSpline(Vector3 last, Vector3 plugDir, System.Collections.Generic.List<Vector3> outPts)
        {
            Vector3 dF = firstDirection.position - firstPoint.position;
            PredictRope(firstPoint.position, last, dF, plugDir, PipeWidth, outPts);
        }

        /// <summary>Settled spline of this hose once <see cref="SnapTo"/> onto <paramref name="target"/> has landed.</summary>
        public void PredictConnectedSpline(Transform target, System.Collections.Generic.List<Vector3> outPts)
        {
            Vector3 up = target.up; up.z = 0f;
            up = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
            Vector3 T = target.position;
            Vector3 fin = T + up * (2f * (FollowMaxDistance + ConnectorDefaultHeight) * feelScale); fin.z = lastPoint.position.z;
            PredictSpline(fin, -up, outPts);
        }

        /// <summary>One pipe width in world units: feelScale is the hose art's scale, drawn at 2.76 for pipes of 0.4.</summary>
        float PipeWidth => 2.76f * 0.4f * feelScale;

        /// <summary>
        /// Settled rope between two ends: out of the fixed end along dirOut, into the plug along plugDir. pipe = one pipe width in
        /// the same units; fine = every sample the game draws, else half of them. Shared with the level generator's hose clash check.
        /// </summary>
        public static void PredictRope(Vector3 first, Vector3 last, Vector2 dirOut, Vector2 plugDir, float pipe,
            System.Collections.Generic.List<Vector3> outPts, bool fine = false)
        {
            outPts.Clear();
            var path = HosePath.Find(first, last, dirOut, plugDir, pipe, default);
            float z = Mathf.Max(first.z, last.z);
            for (int i = 0; i < Nodes; i++) s_nodes[i] = path.Point(i / (Nodes - 1f));
            var w = Curve();
            int count = fine ? Steps : Steps / 2;
            for (int i = 0; i < count; i++)
            {
                int j = i * (Steps - 1) / (count - 1);
                Vector3 p = Vector3.zero;
                for (int k = 0; k < Nodes; k++) p += w[k, j] * s_nodes[k];
                p.z = z;
                outPts.Add(p);
            }
        }
        static readonly Vector3[] s_nodes = new Vector3[Nodes];

        /// <summary>Most the middle may trail its place on the path (x the distance between the two ends): beyond that a
        /// short hose folds over itself.</summary>
        const float MaxLag = 0.12f;
        /// <summary>Seconds the hose may take to swing over when it goes another way round.</summary>
        const float NewWayTime = 0.35f;
        Vector3 _carryPos; Quaternion _carryRot; bool _carryValid;

        /// <summary>The body turns and moves with the fixed end (joint rotation); only the free end's own motion makes it trail.</summary>
        void CarryMiddle()
        {
            Vector3 pos = firstPoint.position; Quaternion rot = firstPoint.rotation;
            Quaternion turn = rot * Quaternion.Inverse(_carryRot);
            if (_carryValid && (pos != _carryPos || Quaternion.Angle(turn, Quaternion.identity) > 0.01f))
            {
                _mid = pos + turn * (_mid - _carryPos);
                _prevMid = pos + turn * (_prevMid - _carryPos);
                _inertia = turn * _inertia;
            }
            _carryPos = pos; _carryRot = rot; _carryValid = true;
        }

        void UpdateSpline()
        {
            var meshT = _mr.transform;
            const int n = Nodes, steps = Steps;
            if (_ord == null) { _place = new Vector3[n]; _ord = new Vector3[n]; }
            var curve = Curve();
            // RECOVERED (Update @0x1054F28): every node flattened to zPlane = max(FirstPoint.z, LastPoint.z)
            Vector3 first = firstPoint.position, last = lastPoint.position;
            float z = Mathf.Max(first.z, last.z);
            first.z = z; last.z = z;
            Vector3 dF = firstDirection.position - firstPoint.position; dF.z = 0f;
            dF = dF.sqrMagnitude > 1e-8f ? dF.normalized : Vector3.right;
            Vector3 dL = lastDirection.position - lastPoint.position; dL.z = 0f;
            dL = dL.sqrMagnitude > 1e-8f ? dL.normalized : Vector3.left;
            var path = HosePath.Find(first, last, dF, -dL, PipeWidth, _path);
            bool turned = _midValid && !path.SameWay(_path);
            _path = path;
            _newWay = Mathf.MoveTowards(_newWay, 0f, Time.deltaTime / NewWayTime);
            for (int i = 0; i < n; i++) { Vector3 p = path.Point(i / (n - 1f)); p.z = z; _place[i] = p; }
            // The body trails its place on the path on the original's 50 Hz fixed step (RECOVERED ElasticRopeNode /
            // ElasticRopeController.FixedUpdate), replayed on a virtual clock so our frame rate does not matter. The original lets
            // every node trail for itself; ours is one movement for the whole body, or a short hose bunches up into folds.
            Vector3 place = path.Point(0.5f); place.z = z;
            // another way round: it swings over to the other side instead of jumping, as far as its middle really jumped
            if (turned) _newWay = Mathf.Max(_newWay, Mathf.Clamp01(((Vector2)(place - _lastPlace)).magnitude / (4f * PipeWidth)));
            _lastPlace = place;
            if (!_midValid) { _mid = _prevMid = place; _inertia = Vector3.zero; _midValid = true; _ropeClock = 0f; }
            CarryMiddle();
            float maxLag = MaxLag * Vector3.Distance(first, last) + _newWay * 4f * PipeWidth;
            _ropeClock += Mathf.Max(0f, Time.deltaTime);
            int guard = 0;
            while (_ropeClock >= RopeStep && guard++ < 8)
            {
                _ropeClock -= RopeStep;
                _prevMid = _mid;
                Vector3 v = _inertia + (place - _mid) * RopeSpring;
                Vector3 p = place + Vector3.ClampMagnitude(_mid + v - place, maxLag);
                p.z = z;
                _inertia = (p - _mid) * inertiaCoeff;
                _mid = p;
            }
            if (guard >= 8) _ropeClock = 0f;
            // Drawn between the last two 50 Hz steps, most in the middle, not at all at both ends: they follow the live pose
            Vector3 trail = Vector3.LerpUnclamped(_prevMid, _mid, Mathf.Clamp01(_ropeClock / RopeStep)) - place;
            trail = Vector3.ClampMagnitude(trail, maxLag);
            for (int i = 0; i < n; i++)
            {
                float free = Mathf.Sin(Mathf.PI * i / (n - 1f));
                _place[i] += trail * (free * free);
            }
            Uniform(_place, _ord);   // RECOVERED
            Vector3 wobble = Vector3.zero;
            if (_flow > 0f)
            {
                float scale = Mathf.Abs(meshT.lossyScale.x);
                float amp = Mathf.Min(FlowWidth * 2f * largeRadius, FlowMaxOfLength * SplineLength) * scale * Mathf.SmoothStep(0f, 1f, _flow);
                Vector2 chord = ((Vector2)(last - first)).normalized;
                wobble = new Vector3(-chord.y, chord.x, 0f) * (amp * Mathf.Sin(Time.time * FlowHz * 6.2832f + _swayPhase));
            }
            float len = 0f;
            SplineWorld.Clear();
            for (int j = 0; j < steps; j++)
            {
                Vector3 p = Vector3.zero;
                for (int q = 0; q < n; q++) p += curve[q, j] * _ord[q];
                if (_flow > 0f) p += wobble * Mathf.Sin(Mathf.PI * Mathf.Pow(j / (float)(steps - 1), FlowSkew));
                SplineWorld.Add(p);
                Vector3 l = meshT.InverseTransformPoint(p);
                _pts[j] = new Vector4(l.x, l.y, l.z, 0f);
                if (j > 0) len += Vector4.Distance(_pts[j], _pts[j - 1]);
            }
            Build2DMesh(len, steps);
            WriteMaterial(len, steps);
        }

        void WriteMaterial(float len, int steps)
        {
            _mr.GetPropertyBlock(_mpb);
            _mpb.SetVectorArray(PositionsId, _pts);
            _mpb.SetInt(StepsId, steps);
            // RECOVERED (@0x10550D4): _VisiblePart = clamp01(splineLength / 50); the template's x in [1-vp, 1] is unrolled
            _mpb.SetFloat(VisiblePartId, Mathf.Clamp01(len / VisiblePartLength));
            _mpb.SetFloat(OutlineRangeId, _outline2D + (_selected ? Mathf.Max(0f, selectedOutline) : 0f));
            _mpb.SetColor(OutlineColorId, _selected ? selectedOutlineColor : _outlineColor2D);
            if (showLiquid)
            {
                float f = Mathf.Clamp01(liquidFill), g = Mathf.Clamp01(liquidTail);
                _mpb.SetFloat(WaterStartId, liquidReverse ? Mathf.Lerp(LiquidEnd, LiquidStart, f) : Mathf.Lerp(LiquidStart, LiquidEnd, g));
                _mpb.SetFloat(WaterEndId, liquidReverse ? Mathf.Lerp(LiquidEnd, LiquidStart, g) : Mathf.Lerp(LiquidStart, LiquidEnd, f));
                _mpb.SetColor(WaterColorId, liquidCore);
                _mpb.SetColor(WaterBorderId, liquidBorder);
                _mpb.SetVector(LookId, liquidItems ? liquidLook : Vector4.zero);
                if (liquidItems) _mpb.SetTexture(ItemTexId, liquidItems);
                _mpb.SetFloat(FlowId, liquidReverse ? -1f : 1f);
                _mpb.SetInt(FillingId, (f > 0f && f < 1f) || g > 0f ? 1 : 0);
            }
            else
            {
                _mpb.SetFloat(WaterStartId, LiquidStart);
                _mpb.SetFloat(WaterEndId, LiquidStart);
                _mpb.SetInt(FillingId, 0);
            }
            _mpb.SetVector(CollarShadeId, new Vector4(_shadeFrom, _shadeTo, ShadeSoft / Mathf.Max(len, 0.01f), shadeAlpha));
            _mr.SetPropertyBlock(_mpb);
            if (_shadowMr)
            {
                _shadowMpb.SetFloat(VisiblePartId, Mathf.Clamp01(len / VisiblePartLength));   // its shape is the skin's
                _shadowMr.SetPropertyBlock(_shadowMpb);
            }
            SplineLength = len;
            if (_particleSystems != null) foreach (var ps in _particleSystems) if (ps) ps.Tick();
        }
    }
}
