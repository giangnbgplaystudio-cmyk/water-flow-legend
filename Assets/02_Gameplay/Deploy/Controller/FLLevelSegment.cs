using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FlowLegend
{
    /// <summary>
    /// Port of LevelSegment / LevelSegmentBase serialized data + the runtime role of WaterFlowController/PipesController.
    /// Camera (Bounds mode), final connectors and all pipe/hose data are RECOVERED from the segment prefab.
    /// Flow timing is RECOVERED (WaterFlowController.FillPipe / OnFilled / CheckFinalConnector, see UpdateFlow); the
    /// per-frame time-budget carry across joints and the drain modifier are ESTIMATED.
    /// </summary>
    public class FLLevelSegment : MonoBehaviour
    {
        public enum OrthoSizeMode { Vertical = 0, Horizontal = 1, Bounds = 2 }

        [Header("LevelSegmentBase (RECOVERED)")]
        public OrthoSizeMode orthoSizeMode = OrthoSizeMode.Bounds;
        public float cameraOrthosize = 20f;
        public Transform[] cameraBounds;
        public float menuCameraOrthosizeOffset = 5f;
        public Transform tutorialTextRoot;
        public FLConnector[] finalConnectors;
        public LiquidType startLiquidType;
        [Header("Content")]
        public FLPipe[] pipes;
        public FLCorrugatedHose[] hoses;
        public Camera targetCamera;
        [Header("Audio")]
        public AudioSource sfx;
        public AudioClip connectGood, connectBad, hoseGrab, winClip;

        public event Action Completed;
        public event Action<FLCorrugatedHose> HoseGrabbed, HoseConnected, HoseDropFailed;
        public bool IsCompleted { get; private set; }

        readonly List<FLEnd> _allEnds = new List<FLEnd>();
        /// <summary>Every pipe end in runtime order (filled by Start). Read-only view for the level editor.</summary>
        public IReadOnlyList<FLEnd> AllEnds => _allEnds;

        /// <summary>Where a hose's movable connector must be to snap onto e (coupler front).</summary>
        public static Vector3 HoseSnapPoint(FLEnd e) => e.position + e.Outward * FLConstants.HoseConnectGap;

        /// <summary>Unlinked pipe (not hose) end whose coupler is shown: a hose target (before reservations).</summary>
        public static bool IsOpenCoupler(FLEnd e) =>
            !e.pipe.isHose && e.linked == null && e.hoseVisual && e.hoseVisual.gameObject.activeInHierarchy;
        FLCorrugatedHose _drag;
        Vector3 _dragTarget, _lastTouch;

        void Start()
        {
            if (!targetCamera) targetCamera = Camera.main;
            FitCamera();
            foreach (var p in pipes) p.BuildEnds();
            foreach (var p in pipes) _allEnds.AddRange(p.ends);
            foreach (var fc in finalConnectors) if (fc && fc.end != null) fc.end.IsFinal = true;
            foreach (var h in hoses) SetupHose(h);
            LinkStaticEnds();
            RefreshConnectorVisuals();
        }

        // ---------------- camera fit ----------------
        /// <summary>Gui_UIManager CanvasScaler reference resolution (Expand). The segment layouts are designed for it.</summary>
        public const float ReferenceWidth = 1242f, ReferenceHeight = 2208f;
        /// <summary>MEASURED: bottom of the in-game HUD (Level_Info pill; Home/Reset end higher) below the top of the
        /// SafeArea node, in canvas units at the reference resolution.</summary>
        public static float HudTopCanvasUnits = 229f;
        /// <summary>Extra world-space margin kept around the gameplay content by the framing pass.</summary>
        public const float ContentPadding = 0.3f;

        int _fitW, _fitH; Rect _fitSafe; float _fitAspect;

        /// <summary>
        /// RECOVERED LevelSegmentBase.get_CameraOrthosize / get_CameraTargetPosition (r = Screen.height / Screen.width):
        /// Vertical: cameraOrthosize; Horizontal: r * cameraOrthosize * 0.5 (cameraOrthosize = the full visible width);
        /// Bounds: centre of the 2 nodes, r * dx / 2 when r > dy / dx else dy / 2.
        /// Then a framing pass (NOT in the original, which crops on tall/notched screens): everything that is fully inside
        /// the reference-resolution frame stays on screen, below the HUD and inside Screen.safeArea, by zooming out
        /// and/or moving the camera vertically. It is a no-op where the original framing already fits (16:9..19.5:9 phones
        /// for most segments).
        /// </summary>
        public void FitCamera()
        {
            if (!targetCamera) return;
            float aspect = targetCamera.aspect;
            BaseFit(aspect, out float ortho, out Vector2 centre);
            BaseFit(ReferenceWidth / ReferenceHeight, out float refOrtho, out Vector2 refCentre);
            float refHalfW = refOrtho * ReferenceWidth / ReferenceHeight;
            var design = Rect.MinMaxRect(refCentre.x - refHalfW, refCentre.y - refOrtho, refCentre.x + refHalfW, refCentre.y + refOrtho);
            var safe = FLSafeArea.Normalized;
            if (TryGetContentRect(design, out var content))
                SolveFraming(content, aspect, TopReserve(aspect, safe), Mathf.Clamp01(safe.yMin), ref ortho, ref centre);
            targetCamera.orthographicSize = ortho;
            var cp = targetCamera.transform.position;
            targetCamera.transform.position = new Vector3(centre.x, centre.y, cp.z);
            _fitW = Screen.width; _fitH = Screen.height; _fitSafe = safe; _fitAspect = aspect;
        }

        void BaseFit(float aspect, out float ortho, out Vector2 centre)
        {
            float r = 1f / Mathf.Max(0.0001f, aspect);
            if (orthoSizeMode == OrthoSizeMode.Bounds && cameraBounds != null && cameraBounds.Length >= 2 && cameraBounds[0] && cameraBounds[1])
            {
                Vector3 a = cameraBounds[0].position, b = cameraBounds[1].position;
                float dx = Mathf.Max(0.0001f, Mathf.Abs(b.x - a.x)), dy = Mathf.Abs(b.y - a.y);
                ortho = r > dy / dx ? r * dx * 0.5f : dy * 0.5f;
                centre = (a + b) * 0.5f;
                return;
            }
            ortho = orthoSizeMode == OrthoSizeMode.Horizontal ? r * cameraOrthosize * 0.5f : cameraOrthosize;
            // the original keeps the camera's start position (0,0); every segment root sits there, so use the root
            centre = transform.position;
        }

        /// <summary>Screen fraction covered from the top by the notch inset plus the HUD band (CanvasScaler Expand).</summary>
        public static float TopReserve(float aspect, Rect safeNormalized)
        {
            float scalePerHeight = Mathf.Min(aspect / ReferenceWidth, 1f / ReferenceHeight);   // canvas scale / screen height
            return Mathf.Clamp01(1f - safeNormalized.yMax) + HudTopCanvasUnits * scalePerHeight * Mathf.Clamp01(safeNormalized.height);
        }

        /// <summary>Union of the renderers lying fully inside the reference frame (pipes, hoses, couplers, tank, room,
        /// plumber, ...). Backgrounds, floors and decor pipes running off the frame are not fully inside and are skipped,
        /// as are particles/trails/lines.</summary>
        bool TryGetContentRect(Rect design, out Rect content)
        {
            content = default;
            bool any = false;
            float xMin = 0, yMin = 0, xMax = 0, yMax = 0;
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (r.name.StartsWith("Background") || r.name.StartsWith("Floor")) continue;
                var b = r.bounds;
                if (b.size.x <= 0f && b.size.y <= 0f) continue;
                if (b.min.x < design.xMin || b.max.x > design.xMax || b.min.y < design.yMin || b.max.y > design.yMax) continue;
                if (!any) { xMin = b.min.x; yMin = b.min.y; xMax = b.max.x; yMax = b.max.y; any = true; }
                else { xMin = Mathf.Min(xMin, b.min.x); yMin = Mathf.Min(yMin, b.min.y); xMax = Mathf.Max(xMax, b.max.x); yMax = Mathf.Max(yMax, b.max.y); }
            }
            if (!any) return false;
            // pad, but never beyond the reference frame (so the reference resolution itself is never zoomed out)
            content = Rect.MinMaxRect(Mathf.Max(design.xMin, xMin - ContentPadding), Mathf.Max(design.yMin, yMin - ContentPadding),
                                      Mathf.Min(design.xMax, xMax + ContentPadding), Mathf.Min(design.yMax, yMax + ContentPadding));
            return true;
        }

        /// <summary>Smallest change of (ortho, centre.y) so content fits horizontally and between the bottom inset and the
        /// top reserve. Never zooms in, never moves the camera horizontally.</summary>
        public static void SolveFraming(Rect content, float aspect, float topFrac, float bottomFrac, ref float ortho, ref Vector2 centre)
        {
            float halfW = Mathf.Max(centre.x - content.xMin, content.xMax - centre.x);
            ortho = Mathf.Max(ortho, halfW / Mathf.Max(0.0001f, aspect));
            float usable = Mathf.Max(0.2f, 1f - topFrac - bottomFrac);
            ortho = Mathf.Max(ortho, content.height / (2f * usable));
            float lo = content.yMax - ortho * (1f - 2f * topFrac);     // lowest centre keeping the content top below the HUD
            float hi = content.yMin + ortho * (1f - 2f * bottomFrac);  // highest centre keeping the content bottom above the inset
            centre.y = lo <= hi ? Mathf.Clamp(centre.y, lo, hi) : (lo + hi) * 0.5f;
        }

        /// <summary>Refit when the screen/safe area changes mid-segment (rotation, foldables, window resize).</summary>
        void LateUpdate()
        {
            if (!targetCamera) return;
            if (_fitW != Screen.width || _fitH != Screen.height || _fitSafe != FLSafeArea.Normalized || !Mathf.Approximately(_fitAspect, targetCamera.aspect))
                FitCamera();
        }

        void SetupHose(FLCorrugatedHose h)
        {
            var p = h.pipe;
            foreach (var e in p.ends)
            {
                bool movable = e.connectors.Exists(c => c.isMovableConnector);
                if (movable) h.freeEnd = e; else h.fixedEnd = e;
            }
        }

        void LinkStaticEnds()
        {
            foreach (var a in _allEnds)
            {
                if (a.linked != null || a.pipe.isHose) continue;
                foreach (var b in _allEnds)
                {
                    if (b == a || b.pipe == a.pipe || b.linked != null || b.pipe.isHose) continue;
                    if (Vector2.Distance(a.position, b.position) < FLConstants.PipeLinkDistance) { a.linked = b; b.linked = a; break; }
                }
            }
            foreach (var h in hoses)
            {
                if (h.fixedEnd == null) continue;
                FLEnd best = null; float bd = FLConstants.HoseFixedLinkDistance;
                foreach (var e in _allEnds)
                {
                    if (e.pipe.isHose || e.linked != null) continue;
                    float d = Vector2.Distance(e.position, h.fixedEnd.position);
                    if (d < bd) { bd = d; best = e; }
                }
                if (best != null) { best.linked = h.fixedEnd; h.fixedEnd.linked = best; }
            }
        }

        /// <summary>
        /// The pipe's own coupler at e is hidden in favour of the hose's start cap, but the 2D start cap (baked sprite,
        /// pivot on its back face) stops ~0.35 u before the pipe end, so the pipe body ended in a gap. Slide the cap along
        /// the hose axis until its front face reaches the hidden coupler's inner face (which overlaps the pipe body),
        /// as the original 3D coupler ran over the pipe end. Called once per joint, while the coupler is still visible.
        /// </summary>
        readonly HashSet<FLEnd> _alignedCaps = new HashSet<FLEnd>();

        void AlignHoseStartCap(FLEnd e)
        {
            if (!_alignedCaps.Add(e)) return;
            FLCorrugatedHose h = null;
            foreach (var x in hoses) if (x && x.pipe == e.linked.pipe) { h = x; break; }
            if (!h || !(h.startConnectorMesh is SpriteRenderer capSr) || !capSr.sprite) return;
            SpriteRenderer coupler = null;
            foreach (var r in e.hoseVisual.GetComponentsInChildren<SpriteRenderer>(true))
                if (r.sprite && !r.name.EndsWith("_Shadow") && (!coupler || r.sortingOrder > coupler.sortingOrder)) coupler = r;
            if (!coupler) return;
            var cap = capSr.transform;
            Vector2 d = (Vector2)e.hoseVisual.position - (Vector2)cap.position;
            if (d.sqrMagnitude < 1e-6f) return;
            d.Normalize();
            float shift = Far(coupler, d) - Far(capSr, d);
            if (shift > 0f && shift < 1f) cap.position += (Vector3)(d * shift);
        }

        /// <summary>Furthest extent of a sprite's quad along unit axis d (sprite geometry, valid while inactive).</summary>
        static float Far(SpriteRenderer r, Vector2 d)
        {
            var b = r.sprite.bounds; var m = r.transform.localToWorldMatrix;
            float best = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, 0f);
                best = Mathf.Max(best, Vector2.Dot(m.MultiplyPoint3x4(c), d));
            }
            return best;
        }

        void RefreshConnectorVisuals()
        {
            foreach (var e in _allEnds)
            {
                if (e.pipe.isHose) continue;
                bool pipeToPipe = e.linked != null && !e.linked.pipe.isHose;
                // reference L1_a: a pipe end feeding a hose's fixed start shows only the hose's (connected, silver) coupler
                bool hoseStart = e.linked != null && e.linked.pipe.isHose;
                // RECOVERED (Segment_P_1 data): the shower head carries a ShowerConnector (a PipeConnector), so the pipe
                // outlet under it is a pipe-to-pipe joint: Connector_Pipes (1) on, green Connector_Hose (1) coupler off.
                if (e == ShowerOutletEnd()) pipeToPipe = true;
                if (hoseStart && e.hoseVisual) AlignHoseStartCap(e);
                if (e.hoseVisual) e.hoseVisual.gameObject.SetActive(!pipeToPipe && !hoseStart);
                if (e.pipeVisual) e.pipeVisual.gameObject.SetActive(pipeToPipe);
            }
        }

        // ---------------- input (HoseMovementHandler) ----------------
        void Update()
        {
            HandleInput();
            UpdateFlow(Time.deltaTime);
        }

        Vector3 PointerWorld(Vector2 screen)
        {
            var w = targetCamera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -targetCamera.transform.position.z));
            w.z = 0f; return w;
        }

        void HandleInput()
        {
            var pointer = Pointer.current;
            if (pointer == null || !targetCamera || IsCompleted) return;
            Vector3 w = PointerWorld(pointer.position.ReadValue());
            if (pointer.press.wasPressedThisFrame)
            {
                float best = FLConstants.HoseGrabDistance;
                foreach (var h in hoses)
                {
                    float d = Vector2.Distance(h.movableConnector.position, w);
                    if (d < best) { best = d; _drag = h; }
                }
                if (_drag)
                {
                    Disconnect(_drag);
                    _drag.dragging = true;
                    // RECOVERED OnFingerTouch @0x10DD3E0: lastTouch = touch + hoseRight (forces the first TryDrag through),
                    // lastDragPosition = current end position; then TryDrag runs once.
                    _lastTouch = w - _drag.WallOut;
                    _dragTarget = _drag.lastPoint.position;
                    TryDrag(w);
                    Play(hoseGrab);
                    if (FLVfxAudio.Instance) FLVfxAudio.Instance.PlayGrab();
                    HoseGrabbed?.Invoke(_drag);
                }
            }
            if (_drag && pointer.press.isPressed)
            {
                TryDrag(w);   // bounded target; the end follows it in FixedUpdate
                UpdateNearestBlink(_drag);
                if (FLVfxAudio.Instance) FLVfxAudio.Instance.UpdateHoseDrag(pointer.position.ReadValue());
            }
            if (_drag && pointer.press.wasReleasedThisFrame)
            {
                ReleaseHose(_drag);
                _drag = null;
            }
        }

        /// <summary>RECOVERED HoseMovementHandler.TryDrag @0x10DD710: ignore finger moves under 0.1; target = finger +
        /// (0,2.5) (WorldOffset); if it moved more than 0.05 from the end, lastDragPosition = root + BoundPosition(target - root).</summary>
        void TryDrag(Vector3 w)
        {
            if (((Vector2)(w - _lastTouch)).magnitude < FLConstants.DragTouchDeadZone) return;
            Vector3 tgt = _drag.DragOffsetTarget(w);
            if (((Vector2)(tgt - _drag.lastPoint.position)).magnitude <= FLConstants.DragMinTargetMove) return;
            _lastTouch = w;
            _dragTarget = _drag.BoundDragTarget(w);
        }

        /// <summary>RECOVERED HoseMovementHandler.FixedUpdate @0x10DC274: pos += (lastDragPosition - pos) * 0.22 per fixed step.</summary>
        void FixedUpdate()
        {
            if (!_drag || !_drag.dragging) return;
            Vector3 p = _drag.lastPoint.position;
            Vector3 t = new Vector3(_dragTarget.x, _dragTarget.y, p.z);
            if (((Vector2)(t - p)).sqrMagnitude < Mathf.Epsilon) return;
            _drag.SetFree(p + (t - p) * FLConstants.FingerFollowCoeff);
        }

        void ReleaseHose(FLCorrugatedHose h)
        {
            h.dragging = false;
            if (h.freeEnd != null) h.freeEnd.position = h.movableConnector.position;
            var target = FindSnapTarget(h);
            if (target != null) { Connect(h, target); return; }
            // RECOVERED HoseConnector.Return @0x10D5138 -> StopBlinkEffect
            StopNearestBlink(h);
            h.ReturnToRest(); Play(connectBad);
            if (FLVfxAudio.Instance) FLVfxAudio.Instance.PlayHoseReturn();
            HoseDropFailed?.Invoke(h);
        }

        /// <summary>Test/replay hook: grab hose h (as a finger press on its free end would).</summary>
        public void GrabHose(FLCorrugatedHose h)
        {
            Disconnect(h);
            h.dragging = true;
            HoseGrabbed?.Invoke(h);
        }

        /// <summary>Test/replay hook: move a grabbed hose's free end (one finger-drag frame, no follow smoothing).</summary>
        public void DragHoseTo(FLCorrugatedHose h, Vector3 world)
        {
            h.SetFree(world);
            UpdateNearestBlink(h);
        }

        /// <summary>Test/replay hook: release a grabbed hose where it is (finger up).</summary>
        public bool ReleaseHoseForTest(FLCorrugatedHose h) { ReleaseHose(h); return h.IsSnapping; }

        /// <summary>Test/replay hook: drop hose h's free end at a world position, exactly as a finger release would.</summary>
        public bool DropHoseAt(FLCorrugatedHose h, Vector3 world)
        {
            Disconnect(h);
            h.SetFree(world);
            UpdateNearestBlink(h);
            ReleaseHose(h);
            return h.IsSnapping;
        }

        // ---------------- connector blink (HoseConnector.FixedUpdate @0x10D4648) ----------------
        // RECOVERED: while the movable connector moves, nearest = GetNearestConnector(candidates) (@0x10D4D6C: closest
        // free connector to the moving one whose distance from StartTransformPosition is <= MaxAvailableLength). On change
        // the old nearest stops blinking and the new one starts; the moving connector blinks while a nearest exists.
        // InvokeConnected stops both (@0x10D6700). StartTransformPosition / MaxAvailableLength = hose root / MaxReach (ESTIMATED).
        readonly Dictionary<FLCorrugatedHose, FLEnd> _nearest = new Dictionary<FLCorrugatedHose, FLEnd>();

        FLConnectorBlink BlinkOf(FLEnd e)
        {
            if (e == null || !e.hoseVisual) return null;
            Renderer r = null;
            foreach (var x in e.hoseVisual.GetComponentsInChildren<Renderer>(true))
                if (x.name == "Mesh") { r = x; break; }
            if (!r) r = e.hoseVisual.GetComponentInChildren<Renderer>(true);
            return FLConnectorBlink.On(r, FLVfxAudio.Instance ? FLVfxAudio.Instance.connectorStar : null);
        }

        FLConnectorBlink BlinkOf(FLCorrugatedHose h) =>
            h && h.movableConnectorMesh ? FLConnectorBlink.On(h.movableConnectorMesh, FLVfxAudio.Instance ? FLVfxAudio.Instance.connectorStar : null) : null;

        void UpdateNearestBlink(FLCorrugatedHose h)
        {
            FLEnd best = null; float bd = float.MaxValue;
            Vector3 p = h.movableConnector.position;
            Vector3 root = h.transform.position;
            float reach = h.MaxReach;
            foreach (var e in _allEnds)
            {
                if (!IsFreeTarget(e, h)) continue;
                float d = Vector2.Distance(e.position, p);
                if (d < bd) { bd = d; best = e; }
            }
            if (best != null && Vector2.Distance(root, best.position) > reach) best = null;
            _nearest.TryGetValue(h, out var old);
            if (old != best)
            {
                var ob = BlinkOf(old); if (ob) ob.StopBlink();
                var nb = BlinkOf(best); if (nb) nb.StartBlink();
                _nearest[h] = best;
            }
            var own = BlinkOf(h);
            if (own) { if (best != null) { if (!own.IsBlinking) own.StartBlink(); } else own.StopBlink(); }
        }

        void StopNearestBlink(FLCorrugatedHose h, FLEnd also = null)
        {
            if (_nearest.TryGetValue(h, out var old)) { var ob = BlinkOf(old); if (ob) ob.StopBlink(); _nearest.Remove(h); }
            var ab = BlinkOf(also); if (ab) ab.StopBlink();
            var own = BlinkOf(h); if (own) own.StopBlink();
        }

        bool IsFreeTarget(FLEnd e, FLCorrugatedHose h)
        {
            if (e.pipe == h.pipe || !IsOpenCoupler(e)) return false;
            // a coupler another hose is already snapping to is taken (fixes two hoses landing on one coupler)
            return !_snapReserved.TryGetValue(e, out var owner) || owner == h;
        }

        /// <summary>Free pipe ends a hose can be connected to (world positions of the coupler front).</summary>
        public List<Vector3> FreeHoseTargets()
        {
            var l = new List<Vector3>();
            foreach (var e in _allEnds)
                if (IsOpenCoupler(e)) l.Add(HoseSnapPoint(e));
            return l;
        }

        FLEnd FindSnapTarget(FLCorrugatedHose h)
        {
            FLEnd best = null; float bd = FLConstants.HoseSnapDistance;
            Vector3 p = h.movableConnector.position;
            foreach (var e in _allEnds)
            {
                if (!IsFreeTarget(e, h)) continue;
                float d = Vector2.Distance(HoseSnapPoint(e), p);
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }

        // coupler -> hose currently snapping onto it (the link itself is only made when the snap tween completes)
        readonly Dictionary<FLEnd, FLCorrugatedHose> _snapReserved = new Dictionary<FLEnd, FLCorrugatedHose>();
        readonly List<FLEnd> _tmpEnds = new List<FLEnd>();

        void ReleaseReservation(FLCorrugatedHose h)
        {
            _tmpEnds.Clear();
            foreach (var kv in _snapReserved) if (kv.Value == h) _tmpEnds.Add(kv.Key);
            foreach (var e in _tmpEnds) _snapReserved.Remove(e);
        }

        void Connect(FLCorrugatedHose h, FLEnd target)
        {
            var fx = FLVfxAudio.Instance;
            if (fx) fx.PlayHoseSnapStart();
            Play(connectGood);
            ReleaseReservation(h);
            _snapReserved[target] = h;
            // RECOVERED: HoseConnector.TryConnect hands the link to the connection tween; IsConnected, the connect FX
            // (<TryConnect>b__76_0) and WaterFlowController.OnConnected (TryRemoveWater) all run on its OnComplete, so
            // the open end keeps pouring during the hover/plunge (MEASURED vid2 frames 282-296).
            Transform root = h.movableConnector && h.movableConnector.childCount > 0 ? h.movableConnector.GetChild(0) : h.movableConnector;
            h.SnapTo(target, () =>
            {
                if (_snapReserved.TryGetValue(target, out var owner) && owner == h) _snapReserved.Remove(target);
                if (target.linked != null || h.freeEnd == null)
                {
                    // lost the coupler (should not happen with the reservation): go back instead of sitting on it unlinked
                    StopNearestBlink(h);
                    h.ReturnToRest();
                    return;
                }
                // RECOVERED: Water effect if either connector IsPouring (= has a live water effect: our open-end leak),
                // VFX_PipeConnect_Empty otherwise. Read before the link stops the leak.
                bool pouring = (h.movableConnector && _leaking.Contains(h.movableConnector))
                               || (target.hoseVisual && _leaking.Contains(target.hoseVisual));
                h.freeEnd.linked = target; target.linked = h.freeEnd;
                // RECOVERED HoseConnector.InvokeConnected @0x10D6700: StopBlinkEffect on both connectors
                StopNearestBlink(h, target);
                if (FLVfxAudio.Instance) FLVfxAudio.Instance.PlayHoseConnect(root, pouring);
                HoseConnected?.Invoke(h);
            });
        }

        void Disconnect(FLCorrugatedHose h)
        {
            ReleaseReservation(h);
            if (h.freeEnd?.linked != null) { h.freeEnd.linked.linked = null; h.freeEnd.linked = null; }
        }

        // ---------------- flow (WaterFlowController) ----------------
        // RECOVERED: FillPipe @0x10EBEF8 runs a linear tween over duration = Length / waterSpeed (FLPipe.FillDuration);
        // OnFilled @0x10EC7D8 starts every linked neighbour that has no input yet, so the chain is strictly serial.
        // Time budget (deviation, keeps the front speed constant): each pipe reached spends the part of the frame its
        // input left over; a pipe that fills passes (fill - 1) * duration on to every outlet (each T branch gets the
        // same rest), a full pipe passes the whole budget. The original loses the rest of the frame at each joint
        // (next tween starts next frame); the previous port gave the next pipe a full extra dt.
        readonly HashSet<FLPipe> _reached = new HashSet<FLPipe>();
        readonly Queue<(FLPipe pipe, float budget)> _queue = new Queue<(FLPipe, float)>();

        // RECOVERED: CheckFinalConnector @0x10ED70C awaits FinishLevelCooldown @0x10EDBDC (Time.unscaledDeltaTime timer +
        // Task.Yield, up to _finalConnectorCheckDelay) before FinishSegment. Value not recovered: MEASURED vid2 frames
        // 322 (last pipe full) -> 325 (shower) = 0.1 s.
        const float FinalConnectorCheckDelay = 0.1f;
        float _finishTimer = -1f;   // < 0: no final connector full; else unscaled seconds since it filled

        void UpdateFlow(float dt)
        {
            _reached.Clear(); _queue.Clear();
            foreach (var p in pipes)
                if (p.IsSource) { p.fill = 1f; p.inputEnd = p.ends.Count > 0 ? p.ends[0] : null; p.liquid = p.liquidConverter; _reached.Add(p); _queue.Enqueue((p, dt)); }
            while (_queue.Count > 0)
            {
                var (p, budget) = _queue.Dequeue();   // only sources and full pipes are queued
                foreach (var e in p.ends)
                {
                    if (e == p.inputEnd && !p.IsSource) continue;
                    var n = e.linked; if (n == null) continue;
                    var q = n.pipe;
                    if (_reached.Contains(q)) continue;
                    // FillPipe fixes the duration once: new input (fill restarts from 0), or a fill resuming over a drain
                    if (q.inputEnd != n) { q.inputEnd = n; q.fill = 0f; q.flowDuration = q.FillDuration; }
                    else if (q.draining || q.flowDuration <= 0f) q.flowDuration = q.FillDuration;
                    q.liquid = q.liquidConverter != LiquidType.None ? q.liquidConverter : p.liquid;
                    _reached.Add(q);
                    q.fill += budget / q.flowDuration;
                    if (q.fill < 1f) continue;
                    float rest = (q.fill - 1f) * q.flowDuration;
                    q.fill = 1f;
                    _queue.Enqueue((q, rest));
                }
            }
            foreach (var p in pipes)
            {
                bool drain = !_reached.Contains(p) && p.fill > 0f;
                // DrainPipe @0x10EBFAC: the duration is fixed when the drain starts (a hose keeps the length it had then)
                if (drain && (!p.draining || p.flowDuration <= 0f)) p.flowDuration = p.FillDuration;
                p.draining = drain;
                if (p.draining)
                {
                    p.fill = Mathf.Max(0f, p.fill - dt / p.flowDuration);
                    if (p.fill <= 0f) p.inputEnd = null;
                }
                p.ApplyView();
                if (!p.IsSource) p.UpdateEffects(_reached.Contains(p));   // FillPipe/DrainPipe bubble effect (FLPipe)
            }
            UpdateFlowFx();
            if (!IsCompleted)
            {
                bool full = false;
                foreach (var fc in finalConnectors)
                {
                    if (!fc || fc.pipe == null) continue;
                    if (_reached.Contains(fc.pipe) && fc.pipe.fill >= 1f) { full = true; break; }
                }
                // ESTIMATED: the cooldown restarts if the final pipe stops being full before it ends
                if (!full) _finishTimer = -1f;
                else
                {
                    _finishTimer = _finishTimer < 0f ? 0f : _finishTimer + Time.unscaledDeltaTime;
                    if (_finishTimer >= FinalConnectorCheckDelay) Complete();
                }
            }
        }

        // ---------------- flow feedback (VFX / audio, see Docs/FlowLegendReference/VFX_AUDIO_HOSE.md) ----------------
        readonly HashSet<FLPipe> _full = new HashSet<FLPipe>();
        readonly HashSet<Transform> _leaking = new HashSet<Transform>();
        readonly HashSet<Transform> _leakNow = new HashSet<Transform>();
        readonly List<Transform> _leakGone = new List<Transform>();

        void UpdateFlowFx()
        {
            var fx = FLVfxAudio.Instance;
            if (!fx) return;
            bool anyFlow = false;
            _leakNow.Clear();
            foreach (var p in pipes)
            {
                if (p.IsSource) continue;
                if (p.fill > 0f) anyFlow = true;
                bool full = p.fill >= 1f && _reached.Contains(p);
                if (full && _full.Add(p)) fx.PlayPipeFilled();          // RECOVERED keys tube_full_up_01..05
                else if (!full) _full.Remove(p);
                if (!full || IsCompleted) continue;
                // open outlet of a full pipe/hose sprays (RECOVERED: VFX_Hose_/VFX_Pipe_ + liquid)
                if (p.isHose)
                {
                    FLCorrugatedHose h = null;
                    foreach (var x in hoses) if (x && x.pipe == p) { h = x; break; }
                    // RECOVERED: WaterFlowController keeps the hose effect while dragging (TryRemoveWater only on
                    // OnConnected / OnDrained); MEASURED vid2 frames 120-215 spray during the drag.
                    if (h && h.freeEnd != null && h.freeEnd.linked == null && h.movableConnector)
                        _leakNow.Add(h.movableConnector);
                }
                else
                    foreach (var e in p.ends)
                        if (e != p.inputEnd && e.linked == null && !e.IsFinal && e.hoseVisual && e.hoseVisual.gameObject.activeInHierarchy)
                            _leakNow.Add(e.hoseVisual);
            }
            foreach (var t in _leakNow)
                if (_leaking.Add(t))
                {
                    if (t.GetComponentInParent<FLCorrugatedHose>()) fx.StartHoseLeak(t); else fx.StartPipeLeak(t);
                }
            _leakGone.Clear();
            foreach (var t in _leaking) if (!_leakNow.Contains(t)) _leakGone.Add(t);
            foreach (var t in _leakGone) { _leaking.Remove(t); fx.StopLeak(t); }
            if (anyFlow) fx.StartWaterLoop();
        }

        void OnDisable()
        {
            var fx = FLVfxAudio.Instance;
            if (!fx) return;
            foreach (var t in _leaking) fx.StopLeak(t);
            _leaking.Clear();
            fx.StopShower(); fx.StopWaterLoop(); fx.ResetPipeFilledSequence();
        }

        void Complete()
        {
            IsCompleted = true;
            Play(winClip);
            var fx = FLVfxAudio.Instance;
            if (fx)
            {
                foreach (var t in _leaking) fx.StopLeak(t);
                _leaking.Clear();
                // RECOVERED WaterEffectsManager.CreateWaterEffect @0x10EA848: Object.Instantiate(prefab, parent) with
                // parent = pipe.ConnectorsTransform[connector], i.e. the final pipe's outlet node under the shower head
                // (P_1: Pipe_angle_2x2_01/root/Connector_Pipes (1), rot 180 deg Z, 0.16 u under the head pivot).
                Renderer head = null;
                foreach (var r in GetComponentsInChildren<Renderer>())
                    if (r.name == "Shower" && r.gameObject.activeInHierarchy) { head = r; break; }
                fx.PlayShower(ShowerOutlet(head), head);
            }
            Completed?.Invoke();
        }

        /// <summary>The final pipe's open end nearest the shower head (its Connector_Pipes / Connector_Hose node).</summary>
        Transform ShowerOutlet(Renderer head)
        {
            var e = ShowerOutletEnd();
            return e == null ? null : (e.pipeVisual ? e.pipeVisual : e.hoseVisual);
        }

        FLEnd _showerOutlet; bool _showerOutletDone;
        FLEnd ShowerOutletEnd()
        {
            if (_showerOutletDone) return _showerOutlet;
            _showerOutletDone = true;
            Transform head = null;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r.name == "Shower") { head = r.transform; break; }
            if (!head) return null;
            float bd = float.MaxValue;
            foreach (var fc in finalConnectors)
            {
                if (!fc || fc.end == null || !fc.end.pipe) continue;
                foreach (var e in fc.end.pipe.ends)
                {
                    if (e == fc.end || e.linked != null) continue;
                    float d = Vector2.Distance(e.position, head.position);
                    if (d < bd) { bd = d; _showerOutlet = e; }
                }
            }
            return _showerOutlet;
        }

        void Play(AudioClip c) { if (c && sfx) sfx.PlayOneShot(c); }
    }
}
