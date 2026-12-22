using DG.Tweening;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Port of LogThrower.Pipes.CorrugatedHose + ElasticRopeController (serialized values RECOVERED).
    /// Rendering: a flat camera-facing ribbon along the spline (WaterFlow/Hose2D, TubeShader's ring layout), see Setup2D.
    /// Spline (RECOVERED pipeline, ElasticRopeController.Update @0x1054E7C): 8 rope nodes -> Uniform (equal arc length)
    /// -> LerpLines(realToAverageLerpCoeff) -> one degree-(n-1) Bernstein curve sampled at SplinePrecission points.
    /// Node placement: ends + direction nodes RECOVERED (ArrangeNodesBySpline @0x10537CC), middle node targets ESTIMATED.
    ///
    /// Hose feel (HoseTweener / HoseMovementHandler port; the numbers are in HoseSettings, how they are used is ESTIMATED):
    ///  - SnapTo: hover + plunge sequence of CreateConnectionTween (RECOVERED, see SnapTo).
    ///  - ReturnToRest: free end tweens back over HoseMovementHandler.returnTime (CreateReturnSequence).
    ///  - Free (not dragged, not connected): the end swings about the fixed start like a pendulum, see StepSway.
    /// The swing is an additive offset on lastPoint, removed again at the next LateUpdate, so the base position owned
    /// by SetFree / SnapTo / ReturnToRest is never drifted.
    /// </summary>
    public class CorrugatedHose : MonoBehaviour
    {
        [Header("CorrugatedHose (RECOVERED)")]
        public float maxDragDistance = 6f, minOffsetFromStart = 1.2f;
        public bool isLengthDynamic = true;
        public float dynamicLengthMultiplier = 0.45f;
        [Header("ElasticRopeController (RECOVERED)")]
        public int meshSegmentsCount = 210;
        public Transform firstPoint, firstDirection, lastPoint, lastDirection;
        public int nodesCount = 8;
        public float largeRadius = 0.7f, smallRadius = 0.5f;
        public int splinePrecission = 30;
        [Header("HoseMovementHandler (RECOVERED)")]
        public float returnTime = 0.6f;   // RECOVERED: serialized returnTime on every hose in P_1..P_3
        [Header("ElasticRopeController rope (RECOVERED per hose)")]
        public float realToAverageLerpCoeff = 0.7f;   // 0.7 main hose, 1.0 small hoses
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
        // RECOVERED HoseMovementHandler.boundAngle (serialized, 0 on every hose of P_1..P_3): the plug is dragged only in the
        // half plane in front of the fixed end
        public float boundAngle = 0f;

        // ---- set by the board view
        /// <summary>Multiplies the world-space feel offsets (snap hover / plunge, trail): scale of this hose on the board.</summary>
        [System.NonSerialized] public float feelScale = 1f;
        /// <summary>Liquid in the hose: visible part 0..1 from the fixed start, or from the free end when reversed.</summary>
        [System.NonSerialized] public bool showLiquid;
        [System.NonSerialized] public float liquidFill;
        [System.NonSerialized] public bool liquidReverse;
        [System.NonSerialized] public Color liquidCore, liquidBorder;
        // ESTIMATED: the tip (following the trailing node) may not face more than this away from the start->tip chord,
        // otherwise the tube folds back into its own cap when the drag reverses
        const float MaxTipFacingFromChord = 90f;
        // RECOVERED: ArrangeNodesBySpline @0x10537CC: off = clamp(0.25 |First - Last|, 0.001, 1.2); first handle turned
        // 0.5 of the way, last handle 0.3 of the way towards the chord; cubic handles 0.5 / 0.25 x chord length
        const float NodeOffsetK = 0.25f, NodeOffsetMin = 0.001f, NodeOffsetMax = 1.2f;
        // Ours: how much further the handle of an end pointing away from the other end reaches out (0 = as the original)
        const float TurnBackReach = 1f;
        const float FirstHandleTurn = 0.5f, LastHandleTurn = 0.3f, CubicK1 = 0.5f, CubicK2 = 0.25f;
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
        const float DragTrail = 0.8f, DragTurnRate = 14f;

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

        [System.NonSerialized] public bool dragging;
        Vector3 _restLocal; Quaternion _restRot;
        MeshRenderer _mr; MaterialPropertyBlock _mpb; Mesh _mesh;
        readonly Vector4[] _pts = new Vector4[40];
        static readonly int PositionsId = Shader.PropertyToID("_Positions"), StepsId = Shader.PropertyToID("_StepsCount"),
            WaterStartId = Shader.PropertyToID("_WaterStart"), WaterEndId = Shader.PropertyToID("_WaterEnd"),
            WaterColorId = Shader.PropertyToID("_WaterColor"), WaterBorderId = Shader.PropertyToID("_WaterBorderColor"),
            FillingId = Shader.PropertyToID("_IsFilling");

        // tween state (HoseTweener.HoseTweenState: Returning / Connecting)
        Tween _returnTween, _snapTween;
        bool _returning, _snapping, _connected;
        Vector3 _returnFrom; float _returnE;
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
        // rope state
        Vector3[] _nodes, _target, _inertia, _ord, _line;
        Vector3[] _prevNodes, _draw;   // nodes before the last rope step, and the interpolated nodes that are drawn
        readonly Vector3[] _cubic = new Vector3[16];
        bool _nodesInit;
        float _ropeClock;
        float[,] _bern; int _bernN, _bernPrec;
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
            // geometry half width: widest ring + outline + one AA margin (the silhouette itself is cut per pixel)
            _halfWidth2D = Mathf.Max(largeRadius, smallRadius) + Mathf.Max(0f, outline) + 0.03f;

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
                _shadowMr.sharedMaterial = mat;
                ConfigureFlat(_shadowMr, shadowSortingLayerName2D, shadowSortingOrder2D);
                _shadowMpb = new MaterialPropertyBlock();
                _shadowMpb.SetFloat(Hose2DShadowId, 1f);
                _shadowMr.SetPropertyBlock(_shadowMpb);
            }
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
                    bool moved = false;
                    for (int v = 0; v < 2; v++)
                    {
                        float sv = Vector3.Dot(_v2d[2 * k + v], ax);
                        if (sv > hi) { _v2d[2 * k + v] -= ax * (sv - hi); moved = true; }
                    }
                    if (!moved) break;
                }
            }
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

        public void SetFree(Vector3 worldPos)
        {
            // SetFree writes an absolute position, so the old offset is simply forgotten (not subtracted)
            ForgetOffset();
            Kill(ref _snapTween); _snapping = false;
            Kill(ref _returnTween); _returning = false;
            _connected = false;
            Vector3 root = transform.position;
            var d = BoundPosition(worldPos - root);
            Vector3 p = root + d; p.z = lastPoint.position.z;
            lastPoint.position = p;
            ShowMovableCoupler();
        }

        /// <summary>
        /// RECOVERED HoseMovementHandler.BoundPosition @0x10DE560 (v relative to hoseStartRootPosition, z dropped):
        /// e1/e2 = Euler(0,0,+-boundAngle) * -hoseRightVector; if v is behind both (dot &lt; 0) it is projected onto the
        /// edge it is closest to; if |v| &lt; min it is pushed out along -hoseRightVector by sqrt(min^2 - |v|^2); finally
        /// ClampMagnitude(v, min, max). min = minOffsetFromStart (minMaxDragDistance.x). max: ESTIMATED (rest reach +
        /// maxDragDistance; the original's MaxDragDistance setter for dynamic length is not decoded).
        /// </summary>
        Vector3 BoundPosition(Vector3 v)
        {
            v.z = 0f;
            Vector3 wallOut = WallOut();   // the joint may have turned since the last drag
            Vector3 e1 = Quaternion.Euler(0f, 0f, boundAngle) * wallOut;
            Vector3 e2 = Quaternion.Euler(0f, 0f, -boundAngle) * wallOut;
            float d1 = Vector3.Dot(e1, v), d2 = Vector3.Dot(e2, v);
            // beside / behind the outlet the hose has to turn round: keep the plug further out there
            float turn = v.sqrMagnitude > 1e-6f ? Vector2.Angle(wallOut, v) : 0f;
            float min = minOffsetFromStart * Mathf.Lerp(1f, 2f, Mathf.InverseLerp(40f, 130f, turn)), max = Mathf.Max(min, maxDragDistance);   // RECOVERED: outer radius = maxDragDistance around the root
            if (d1 < 0f && d2 < 0f)   // behind the fixed end: project onto the 180° boundary line
            {
                Vector3 n = Vector3.Cross(d1 > d2 ? e1 : e2, Vector3.back);
                float nn = n.sqrMagnitude;
                v = nn < Mathf.Epsilon ? Vector3.zero : n * (Vector3.Dot(n, v) / nn);
                float pm = v.magnitude;   // push forward to the min radius only after a projection (as in the original)
                if (pm < min) v += wallOut * Mathf.Sqrt(min * min - pm * pm);
            }
            float m = v.magnitude;   // Utils.Vector3Util.ClampMagnitude(v, min, max) @0x108A558
            if (m > max) v *= max / m;
            else if (m < min) v = m > 1e-6f ? v * (min / m) : wallOut * min;
            return v;
        }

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
            _returnFrom = lastPoint.localPosition;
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
            Vector3 hoverL = par ? par.InverseTransformPoint(hover) : hover;
            Vector3 finL = par ? par.InverseTransformPoint(fin) : fin;
            Quaternion toLR = par ? Quaternion.Inverse(par.rotation) * toRot : toRot;
            Vector3 dirL = new Vector3(-FollowMaxDistance, 0f, 0f);   // parent.InverseTransformDirection(up) * MaxDistance

            _snapping = true;
            var seq = DOTween.Sequence();
            seq.Append(lastPoint.DOLocalMove(hoverL, SnapHoverDuration).SetEase(SnapEase));
            seq.Join(lastPoint.DOLocalRotateQuaternion(toLR, SnapHoverDuration).SetEase(SnapEase));
            seq.Join(lastDirection.DOLocalMove(dirL, SnapHoverDuration).SetEase(SnapEase));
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
            bool pouring = showLiquid && liquidFill >= 1f && !liquidReverse;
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

        void LateUpdate()
        {
            // take last frame's additive offset back out (SetFree already discarded it if it ran this frame)
            ClearOffset();
            Transform par = lastPoint.parent;

            if (_returning)
            {
                // _returnE is the eased 0..1 progress driven by the return tween
                // to the straight pose; it drops to its rest from there
                float s = ToStraight() * Mathf.Rad2Deg;
                Vector3 first = firstPoint.position, to = first + Quaternion.Euler(0f, 0f, s) * (RestWorld - first);
                to.z = RestWorld.z;
                lastPoint.localPosition = Vector3.LerpUnclamped(_returnFrom, par ? par.InverseTransformPoint(to) : to, _returnE);
                lastPoint.localRotation = Quaternion.Slerp(lastPoint.localRotation, Quaternion.Euler(0f, 0f, s * TurnPerSway()) * _restRot, _returnE);
                lastDirection.localPosition = Vector3.LerpUnclamped(_returnDirFrom, _restDirLocal, _returnE);
            }
            if (dragging) UpdateFollowingNode();
            else _trailValid = false;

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
            if (!_trailValid) { _trail = lastDirection.position; _trailValid = true; }
            Vector3 back = _trail - tip; back.z = 0f;
            if (back.sqrMagnitude < 1e-8f) back = -lastPoint.right;
            Vector3 face = -back.normalized;
            Vector3 chord = tip - firstPoint.position; chord.z = 0f;
            if (chord.sqrMagnitude > 1e-4f)
            {
                float a = Vector3.SignedAngle(chord, face, Vector3.forward);
                // the shorter the hose, the straighter the plug has to point away from the fixed end, or the hose folds
                float max = Mathf.Lerp(20f, MaxTipFacingFromChord, Mathf.InverseLerp(1f, 3f, chord.magnitude / Mathf.Max(0.01f, minOffsetFromStart)));
                if (Mathf.Abs(a) > max)
                    face = Quaternion.Euler(0f, 0f, Mathf.Sign(a) * max) * chord.normalized;
            }
            float ang = Mathf.Atan2(face.y, face.x) * Mathf.Rad2Deg;
            lastPoint.rotation = Quaternion.Slerp(lastPoint.rotation, Quaternion.Euler(0f, 0f, ang), 1f - Mathf.Exp(-DragTurnRate * Time.deltaTime));
            lastDirection.localPosition = new Vector3(-FollowMaxDistance, 0f, 0f);
            _trail = tip - face * (DragTrail * feelScale);
            _trail.z = tip.z;
        }

        void EnsureRopeBuffers(int n, int prec)
        {
            if (_nodes == null || _nodes.Length != n)
            {
                _nodes = new Vector3[n]; _target = new Vector3[n]; _inertia = new Vector3[n];
                _ord = new Vector3[n]; _line = new Vector3[n]; _nodesInit = false;
                _prevNodes = new Vector3[n]; _draw = new Vector3[n];
            }
            if (_bern != null && _bernN == n && _bernPrec == prec) return;
            // RECOVERED Bezier.PrepareMullers @0x105AC6C: m[k, j] = C(n-1, k) t^k (1-t)^(n-1-k), t = j / (prec - 1)
            _bern = new float[n, prec]; _bernN = n; _bernPrec = prec;
            for (int j = 0; j < prec; j++)
            {
                double t = j / (double)(prec - 1);
                for (int k = 0; k < n; k++)
                    _bern[k, j] = (float)(Binom(n - 1, k) * System.Math.Pow(t, k) * System.Math.Pow(1 - t, n - 1 - k));
            }
        }

        static double Binom(int n, int k)
        {
            double r = 1;
            for (int i = 1; i <= k; i++) r = r * (n - k + i) / i;
            return r;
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

        static Vector3 Cubic(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }

        /// <summary>
        /// RECOVERED ElasticRopeController.ArrangeNodesBySpline @0x10537CC (one fixed step). Ends = First/Last; nodes 1 and
        /// n-2 = ends + dir * off; nodes 2 and n-3 = those + their handle turned 0.5 / 0.3 of the signed angle towards
        /// the chord A = node[n-2] - node[1] (Euler(0,0,..) * handle); those four are written to position AND target.
        /// Middle targets (3 .. n-4) = GetCubicSpline(P0 = node[2], P1 = node[2] + 0.5 L (node[2] - node[1]),
        /// P2 = node[n-4].position + 0.25 L (node[n-3] - node[n-2]), P3 = node[n-3], n-4 points), L = |node[2]-node[n-3]|.
        /// </summary>
        static void HandleNodes(Vector3 first, Vector3 last, Vector3 dF, Vector3 dL, float z,
            out Vector3 n1, out Vector3 n2, out Vector3 nm2, out Vector3 nm3)
        {
            float off = Mathf.Clamp(NodeOffsetK * Vector3.Distance(first, last), NodeOffsetMin, NodeOffsetMax);
            // an end that points away from the other one swings out wider, or the hose folds at its mouth
            Vector3 chord = (last - first).normalized;
            Vector3 hF = dF * (off * (1f + TurnBackReach * Mathf.Max(0f, -Vector3.Dot(dF, chord))));
            Vector3 hL = dL * (off * (1f + TurnBackReach * Mathf.Max(0f, Vector3.Dot(dL, chord))));
            n1 = first + hF; nm2 = last + hL;
            Vector3 A = nm2 - n1;
            Vector3 h1 = Quaternion.Euler(0f, 0f, Vector3.SignedAngle(hF, A, Vector3.forward) * FirstHandleTurn) * hF;
            Vector3 h2 = Quaternion.Euler(0f, 0f, Vector3.SignedAngle(hL, -A, Vector3.forward) * LastHandleTurn) * hL;
            n2 = n1 + h1; nm3 = nm2 + h2;
            n1.z = nm2.z = n2.z = nm3.z = z;
        }

        void ArrangeNodes(Vector3 first, Vector3 last, Vector3 dF, Vector3 dL, float z, int n)
            => ArrangeNodes(_nodes, _target, _cubic, first, last, dF, dL, z, n);

        static void ArrangeNodes(Vector3[] nodes, Vector3[] target, Vector3[] cubic,
            Vector3 first, Vector3 last, Vector3 dF, Vector3 dL, float z, int n)
        {
            target[0] = first; target[n - 1] = last;
            HandleNodes(first, last, dF, dL, z, out var n1, out var n2, out var nm2, out var nm3);
            target[1] = nodes[1] = n1; target[n - 2] = nodes[n - 2] = nm2;
            target[2] = nodes[2] = n2; target[n - 3] = nodes[n - 3] = nm3;
            if (n < 7) return;
            float L = Vector3.Distance(n2, nm3);
            Vector3 p1 = n2 + CubicK1 * L * (n2 - n1);
            Vector3 p2 = nodes[n - 4] + CubicK2 * L * (nm3 - nm2);
            int cnt = Mathf.Min(n - 4, cubic.Length);
            for (int j = 0; j < cnt; j++) cubic[j] = Cubic(n2, p1, p2, nm3, cnt > 1 ? j / (float)(cnt - 1) : 0f);
            for (int i = 3; i < n - 3; i++) { var t = cubic[i - 2]; t.z = z; target[i] = t; }
        }

        /// <summary>
        /// Settled spline (no sway, no inertia) this hose would draw with its free end at <paramref name="last"/> and the
        /// plug pointing along <paramref name="plugDir"/> (rest pose: lastDirection sits behind the plug, so dL = -plugDir).
        /// Same steps as UpdateSpline at steady state; does not touch the live rope. Used by the board view to pick rest poses.
        /// </summary>
        public void PredictSpline(Vector3 last, Vector3 plugDir, System.Collections.Generic.List<Vector3> outPts)
        {
            Vector3 dF = firstDirection.position - firstPoint.position;
            PredictRope(firstPoint.position, last, dF, -plugDir, Mathf.Max(4, nodesCount), Mathf.Clamp(splinePrecission, 2, 40),
                realToAverageLerpCoeff, outPts);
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

        /// <summary>
        /// Settled rope between two ends (world units: NodeOffsetMax is absolute), start tangent dF (out of the fixed end),
        /// dL = direction from the free end to its lastDirection node (behind the plug). Pure function of the rope rules,
        /// shared with the level generator's hose clash check.
        /// </summary>
        public static void PredictRope(Vector3 first, Vector3 last, Vector3 dF, Vector3 dL, int n, int steps, float lerpCoeff,
            System.Collections.Generic.List<Vector3> outPts)
        {
            outPts.Clear();
            n = Mathf.Max(4, n); steps = Mathf.Clamp(steps, 2, 40);
            float z = Mathf.Max(first.z, last.z); first.z = z; last.z = z;
            dF.z = 0f; dF = dF.sqrMagnitude > 1e-8f ? dF.normalized : Vector3.right;
            dL.z = 0f; dL = dL.sqrMagnitude > 1e-8f ? dL.normalized : Vector3.left;
            var nodes = new Vector3[n]; var target = new Vector3[n]; var ord = new Vector3[n]; var cubic = new Vector3[16];
            for (int i = 0; i < n; i++) nodes[i] = Vector3.Lerp(first, last, i / (float)(n - 1));
            for (int it = 0; it < 12; it++)
            {
                ArrangeNodes(nodes, target, cubic, first, last, dF, dL, z, n);
                for (int i = 0; i < n; i++) nodes[i] = target[i];
            }
            Uniform(nodes, ord);
            float lc = Mathf.Clamp01(lerpCoeff);
            for (int i = 0; i < n; i++) nodes[i] = nodes[i] + lc * (ord[i] - nodes[i]);
            for (int j = 0; j < steps; j++)
            {
                double t = j / (double)(steps - 1);
                Vector3 p = Vector3.zero;
                for (int q = 0; q < n; q++)
                    p += (float)(Binom(n - 1, q) * System.Math.Pow(t, q) * System.Math.Pow(1 - t, n - 1 - q)) * nodes[q];
                outPts.Add(p);
            }
        }

        /// <summary>Most a middle node may trail its place on the curve (x the distance between the two ends): beyond that a
        /// short hose folds over itself.</summary>
        const float MaxNodeLag = 0.12f;
        Vector3 _carryPos; Quaternion _carryRot; bool _carryValid;

        /// <summary>The body turns and moves with the fixed end (joint rotation); only the free end's own motion makes it trail.</summary>
        void CarryNodes(int n)
        {
            Vector3 pos = firstPoint.position; Quaternion rot = firstPoint.rotation;
            Quaternion turn = rot * Quaternion.Inverse(_carryRot);
            if (_carryValid && (pos != _carryPos || Quaternion.Angle(turn, Quaternion.identity) > 0.01f))
                for (int i = 1; i < n - 1; i++)
                {
                    _nodes[i] = pos + turn * (_nodes[i] - _carryPos);
                    _prevNodes[i] = pos + turn * (_prevNodes[i] - _carryPos);
                    _inertia[i] = turn * _inertia[i];
                }
            _carryPos = pos; _carryRot = rot; _carryValid = true;
        }

        void UpdateSpline()
        {
            var meshT = _mr.transform;
            int n = Mathf.Max(4, nodesCount);
            int steps = Mathf.Clamp(splinePrecission, 2, 40);
            EnsureRopeBuffers(n, steps);
            // RECOVERED (Update @0x1054F28): every node flattened to zPlane = max(FirstPoint.z, LastPoint.z)
            Vector3 first = firstPoint.position, last = lastPoint.position;
            float z = Mathf.Max(first.z, last.z);
            first.z = z; last.z = z;
            Vector3 dF = firstDirection.position - firstPoint.position; dF.z = 0f;
            dF = dF.sqrMagnitude > 1e-8f ? dF.normalized : Vector3.right;
            Vector3 dL = lastDirection.position - lastPoint.position; dL.z = 0f;
            dL = dL.sqrMagnitude > 1e-8f ? dL.normalized : Vector3.left;
            // RECOVERED ElasticRopeController.FixedUpdate -> UpdateSelf: ArrangeNodesBySpline + ApplyPrecalculations per
            // node, on the original 50 Hz fixed step (replayed on a virtual clock so our frame rate does not matter).
            if (!_nodesInit)
            {
                for (int i = 0; i < n; i++) _nodes[i] = Vector3.Lerp(first, last, i / (float)(n - 1));
                for (int it = 0; it < 3; it++)
                {
                    ArrangeNodes(first, last, dF, dL, z, n);
                    for (int i = 0; i < n; i++) { _nodes[i] = _target[i]; _inertia[i] = Vector3.zero; }
                }
                _nodesInit = true; _ropeClock = 0f;
                System.Array.Copy(_nodes, _prevNodes, n);
            }
            CarryNodes(n);
            float maxLag = MaxNodeLag * Vector3.Distance(first, last);
            _ropeClock += Mathf.Max(0f, Time.deltaTime);
            int guard = 0;
            while (_ropeClock >= RopeStep && guard++ < 8)
            {
                _ropeClock -= RopeStep;
                System.Array.Copy(_nodes, _prevNodes, n);
                ArrangeNodes(first, last, dF, dL, z, n);
                for (int i = 1; i < n - 1; i++)
                {
                    Vector3 v = _inertia[i] + (_target[i] - _nodes[i]) * RopeSpring;
                    Vector3 p = _nodes[i] + v; p.z = z;
                    Vector3 lag = p - _target[i];
                    if (lag.sqrMagnitude > maxLag * maxLag) { p = _target[i] + lag.normalized * maxLag; v = p - _nodes[i]; }
                    _nodes[i] = p;
                    _inertia[i] = v * inertiaCoeff;
                }
            }
            if (guard >= 8) _ropeClock = 0f;
            _nodes[0] = first; _nodes[n - 1] = last;
            // Render interpolation (ESTIMATED): inertial nodes are drawn between the last two 50 Hz steps; the ends
            // follow the live pose and the four handle nodes (no inertia, pure functions of the ends) are rebuilt from it,
            // so the tip never lags the finger more than the step physics itself.
            float alpha = Mathf.Clamp01(_ropeClock / RopeStep);
            for (int i = 1; i < n - 1; i++) _draw[i] = Vector3.LerpUnclamped(_prevNodes[i], _nodes[i], alpha);
            _draw[0] = first; _draw[n - 1] = last;
            HandleNodes(first, last, dF, dL, z, out _draw[1], out _draw[2], out _draw[n - 2], out _draw[n - 3]);
            // RECOVERED: ord = Uniform(pre); line = LerpLines(pre, ord, clamp01(realToAverageLerpCoeff))
            Uniform(_draw, _ord);
            float lc = Mathf.Clamp01(realToAverageLerpCoeff);
            for (int i = 0; i < n; i++) _line[i] = _draw[i] + lc * (_ord[i] - _draw[i]);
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
                for (int q = 0; q < n; q++) p += _bern[q, j] * _line[q];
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
            if (showLiquid)
            {
                float f = Mathf.Clamp01(liquidFill);
                _mpb.SetFloat(WaterStartId, liquidReverse ? Mathf.Lerp(LiquidEnd, LiquidStart, f) : LiquidStart);
                _mpb.SetFloat(WaterEndId, liquidReverse ? LiquidEnd : Mathf.Lerp(LiquidStart, LiquidEnd, f));
                _mpb.SetColor(WaterColorId, liquidCore);
                _mpb.SetColor(WaterBorderId, liquidBorder);
                _mpb.SetInt(FillingId, f > 0f && f < 1f ? 1 : 0);
            }
            else
            {
                _mpb.SetFloat(WaterStartId, LiquidStart);
                _mpb.SetFloat(WaterEndId, LiquidStart);
                _mpb.SetInt(FillingId, 0);
            }
            _mr.SetPropertyBlock(_mpb);
            SplineLength = len;
            if (_particleSystems != null) foreach (var ps in _particleSystems) if (ps) ps.Tick();
        }
    }
}
