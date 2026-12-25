using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace WaterFlow
{
    /// <summary>
    /// Pointer input (new Input System: mouse + touch via Pointer.current). Press on a hose eye = drag it (valid ports
    /// glow), release = snap to the nearest valid port the plug is close to (engine Plug) or back to rest (Unplug if it
    /// was plugged). A tap (no drag) on a valve wheel toggles it, on a rotatable joint's knob rotates it. Radii are the GDD
    /// screen radii (units of a 400-wide screen). <see cref="Feed"/> is the single entry point (device or test driver).
    /// </summary>
    public class BoardInput : MonoBehaviour
    {
        public LevelController controller;
        public Camera cam;
        [Tooltip("Grab radius around a hose eye (units of a 400-wide screen).")] public float grabRadiusScreen = 52f;
        [Tooltip("Pointer travel (px on a 1080 wide screen) above which a press is no longer a tap.")] public float tapSlopPx = 48f;
        [Tooltip("Read Pointer.current each frame. Off while a test driver feeds events.")] public bool readDevice = true;

        /// <summary>Debug: what the last press / release did.</summary>
        public string LastEvent = "";
        int _drag = -1;
        bool _pressed, _overUi;
        Vector2 _downPos;
        bool _moved;

        BoardView Board => controller ? controller.board : null;
        float ScreenUnit => Board ? Board.ScreenWorldWidth / LevelRules.ScreenWidthUnits : 0.05f;

        /// <summary>Pixels of this screen per pixel of the 1080 wide base screen.</summary>
        float PxScale => cam ? cam.pixelWidth / 1080f : 1f;

        void Update()
        {
            if (!readDevice) return;
            var p = Pointer.current;
            if (p == null) return;
            Vector2 pos = p.position.ReadValue();
            if (p.press.wasPressedThisFrame) Feed(pos, true, false);
            else if (p.press.isPressed) Feed(pos, true, true);
            else if (p.press.wasReleasedThisFrame || _pressed) Feed(pos, false, false);
        }

        /// <summary>pressed: pointer is down this frame; held: it was already down last frame.</summary>
        public void Feed(Vector2 screen, bool pressed, bool held)
        {
            if (!cam) cam = Camera.main;
            if (pressed && !held) Down(screen);
            else if (pressed && held) Move(screen);
            else if (_pressed) Up(screen);
        }

        Vector3 World(Vector2 s)
        {
            var w = cam.ScreenToWorldPoint(new Vector3(s.x, s.y, -cam.transform.position.z));
            w.z = 0f;
            return w;
        }

        void Down(Vector2 s)
        {
            _pressed = true; _downPos = s; _moved = false;
            _overUi = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            if (controller && controller.hud && controller.hud.CardVisible) { controller.hud.TryDismissCard(); _overUi = true; return; }
            if (_overUi || !controller || controller.Phase != GamePhase.Playing || !Board) return;
            int h = Board.PickHoseEye(World(s), grabRadiusScreen * ScreenUnit);
            LastEvent = "down " + (h >= 0 ? "eye h" + h : "no hose");
            _pending = h;   // the drag starts once the finger moves: a tap on a knob next to a resting eye still rotates
        }

        int _pending = -1;
        [Tooltip("Pointer travel (px on a 1080 wide screen) that turns a press on a hose eye into a drag.")] public float dragStartPx = 16f;

        void Move(Vector2 s)
        {
            if (!_pressed) { Down(s); return; }
            if ((s - _downPos).magnitude > tapSlopPx * PxScale) _moved = true;
            if (_drag < 0 && _pending >= 0 && Board && controller.Phase == GamePhase.Playing && (s - _downPos).magnitude > dragStartPx * PxScale)
            {
                _drag = _pending; _pending = -1;
                Board.BeginDrag(_drag);
                LastEvent += " | drag h" + _drag;
                if (VfxAudio.Instance) VfxAudio.Instance.PlayGrab();
            }
            if (_drag < 0 || !Board) return;
            if (controller.Phase != GamePhase.Playing) { CancelDrag(); return; }
            Board.DragTo(_drag, World(s));
            if (VfxAudio.Instance) VfxAudio.Instance.UpdateHoseDrag(s);
        }

        void Up(Vector2 s)
        {
            _pressed = false;
            _pending = -1;
            if (_overUi) { _overUi = false; return; }
            if (!controller || !Board) return;
            Vector3 w = World(s);
            if (_drag >= 0)
            {
                int h = _drag; _drag = -1;
                if (VfxAudio.Instance) VfxAudio.Instance.StopHoseDrag();
                bool snap = Board.FindSnap(h, out int e, out int p);
                LastEvent += " | up h" + h + (snap ? " snap e" + e + ":p" + p : " no snap") + " eye" + (Vector2)Board.EyeWorld(h) + " finger" + (Vector2)w;
                Board.EndDrag(h);
                var st = controller.Engine.State;
                if (snap)
                {
                    if (st.eyeElement[h] == e && st.eyePort[h] == p) Board.Refresh(true);   // dropped back on its own port
                    else controller.TryPlug(h, e, p);
                }
                else if (st.eyeElement[h] >= 0)
                {
                    controller.TryUnplug(h);
                    if (VfxAudio.Instance) VfxAudio.Instance.PlayHoseReturn();
                }
                else
                {
                    Board.Refresh(true);
                    if (VfxAudio.Instance) VfxAudio.Instance.PlayHoseReturn();
                }
                return;
            }
            if (_moved || controller.Phase != GamePhase.Playing) { LastEvent += " | up moved=" + _moved + " " + controller.Phase; return; }
            int v = Board.PickValve(w, LevelRules.ValveTapRadiusScreen * ScreenUnit * 1.6f);
            if (v >= 0) { LastEvent += " | tap valve e" + v; controller.TryValve(v); return; }
            int j = Board.PickJoint(w, LevelRules.JointTapRadiusScreen * ScreenUnit * 1.6f);
            LastEvent += " | tap joint " + j;
            if (j >= 0) controller.TryRotate(j);
        }

        public void CancelDrag()
        {
            if (_drag < 0) return;
            int h = _drag; _drag = -1;
            if (Board) { Board.EndDrag(h); Board.Refresh(true); }
        }
    }
}
