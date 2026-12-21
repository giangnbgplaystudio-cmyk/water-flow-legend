using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Shape that goes with a colour (§4.3: every meaning has a colour AND a shape or label, for colour-blind GDs).</summary>
    public enum FLShape { Outline, Dot, Ring, DottedRing, Cross, Triangle, Info, Line, DashedLine, HalfRing, Marker, Frame, DottedFrame, Tag }

    /// <summary>
    /// One colour, one meaning (UX spec §4.3) + the shared GUI styles, glyphs and shape helpers of the Level Editor.
    /// Used by gizmos (S5b), Scene overlays / legend (S5a), chips and top bar (S1), checklist icons (S4), palette (S2) and
    /// inspector (S3). Owner: S0 (frozen). Do not add a colour with a second meaning: add a new named entry instead.
    /// </summary>
    public static class FLEditorColors
    {
        static Color Hex(string hex, float a = 1f)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            c.a = a;
            return c;
        }

        // ------------------------------------------------------------------ palette (§4.3)
        /// <summary>Đang chọn: solid outline 2 px + handles. Selection ONLY.</summary>
        public static readonly Color Selected = Hex("#22D3EE");
        /// <summary>Bồn nước: outline + tag "NGUỒN".</summary>
        public static readonly Color Source = Hex("#3B82F6");
        /// <summary>Ống đích: outline + tag "ĐÍCH" + down arrow at the đầu ra.</summary>
        public static readonly Color Final = Hex("#A855F7");
        /// <summary>Đầu cắm trống / sẽ nối: solid dot (coupler), solid line + "sẽ nối" (snap preview while dragging).</summary>
        public static readonly Color Coupler = Hex("#22C55E");
        /// <summary>Ống mềm + vùng với tới: tube, translucent half-ring, ring on each reachable đầu cắm. Marginal = dotted.</summary>
        public static readonly Color Hose = Hex("#14B8A6");
        /// <summary>Fill of the reach half-ring (same meaning as Hose, translucent).</summary>
        public static readonly Color HoseFill = Hex("#14B8A6", 0.15f);
        /// <summary>Phải sửa: ✕ cross, thick outline, pin "!".</summary>
        public static readonly Color Error = Hex("#EF4444");
        /// <summary>Nên sửa: ▲ triangle, outline, pin "!", near-limit gap number.</summary>
        public static readonly Color Warning = Hex("#F59E0B");
        /// <summary>Để biết: (i).</summary>
        public static readonly Color Info = Hex("#94A3B8");
        /// <summary>Khớp nối bình thường: short light-grey line, no number.</summary>
        public static readonly Color Link = new Color(0.78f, 0.78f, 0.78f, 0.9f);
        /// <summary>Cách giải: white dashed arrows numbered 1, 2, 3.</summary>
        public static readonly Color Solution = Color.white;
        /// <summary>Đang đặt (ghost): white 60 %, dashed outline + đầu ống ticks.</summary>
        public static readonly Color Ghost = new Color(1f, 1f, 1f, 0.6f);
        /// <summary>Điểm đánh dấu: ring + cross + name.</summary>
        public static readonly Color Marker = Hex("#EC4899");
        /// <summary>Khung màn hình: solid "Màn 9:16", dotted "Màn dài 9:19.5".</summary>
        public static readonly Color Frame = Color.white;
        /// <summary>Hover: thin white outline + name tag (not a state colour, same white as Frame by design: neutral).</summary>
        public static readonly Color Hover = new Color(1f, 1f, 1f, 0.85f);
        /// <summary>Dirty dot "● Chưa lưu" (top bar). Orange = attention, same family as Warning by meaning.</summary>
        public static readonly Color Dirty = Warning;
        /// <summary>Background of tags / chips drawn over the Scene.</summary>
        public static readonly Color TagBack = new Color(0f, 0f, 0f, 0.65f);
        /// <summary>Dim layer of the onboarding coach marks.</summary>
        public static readonly Color Dim = new Color(0f, 0f, 0f, 0.55f);
        /// <summary>Palette "Chỉ cho tôi" flash border (2 s).</summary>
        public static readonly Color Flash = Warning;
        /// <summary>Neutral splitter / divider line of the window (no meaning; integration: was a private colour of S1).</summary>
        public static readonly Color Divider = new Color(0f, 0f, 0f, 0.35f);
        /// <summary>"Chấm trắng" handle of a selected ống mềm: drag = Độ dài lúc thả (§4.8, §4.12). White = a handle you drag.</summary>
        public static readonly Color HoseHandle = Color.white;
        /// <summary>Đang đặt: the piece being placed, in the Scene (ghost) AND on its palette cell. Same meaning as
        /// <see cref="Ghost"/> (white, drawn dashed), never the cyan of <see cref="Selected"/>.</summary>
        public static readonly Color Placing = Ghost;

        public static Color Severity(FLSeverity s) => s == FLSeverity.Error ? Error : s == FLSeverity.Warning ? Warning : Info;

        public static Color SegState(FLSegState s) =>
            s == FLSegState.Error ? Error : s == FLSegState.Warn ? Warning : s == FLSegState.Ok ? Coupler : Info;

        // ------------------------------------------------------------------ glyphs (text icons; same in chips, rows, legend)
        public const string GlyphOk = "✓", GlyphWarn = "▲", GlyphError = "✕", GlyphTodo = "○", GlyphCurrent = "▶", GlyphDot = "●",
                            GlyphInfo = "(i)", GlyphLock = "🔒", GlyphTarget = "🎯", GlyphUndo = "↶", GlyphRedo = "↷";

        public static string Glyph(FLSeverity s) => s == FLSeverity.Error ? GlyphError : s == FLSeverity.Warning ? GlyphWarn : GlyphInfo;

        public static string Glyph(FLSegState s) =>
            s == FLSegState.Error ? GlyphError : s == FLSegState.Warn ? GlyphWarn : s == FLSegState.Ok ? GlyphOk : GlyphTodo;

        // ------------------------------------------------------------------ shared GUI styles (lazy: EditorStyles needs a GUI context)
        static GUIStyle _big, _chip, _card, _step, _stepCurrent, _state, _title, _hint, _toast, _tag, _glyph;

        /// <summary>Big primary button (CHƠI THỬ, Tạo level).</summary>
        public static GUIStyle BigButton => _big ??= new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold, fixedHeight = 30, padding = new RectOffset(12, 12, 4, 4) };
        /// <summary>Small rounded chip (tầng chips, Lưới / Nền chips).</summary>
        public static GUIStyle Chip => _chip ??= new GUIStyle(EditorStyles.miniButton) { fontSize = 11, fixedHeight = 20, padding = new RectOffset(8, 8, 2, 2), richText = true };
        /// <summary>Card container (template banner, welcome card, coach card, dialogs inline).</summary>
        public static GUIStyle Card => _card ??= new GUIStyle(EditorStyles.helpBox) { padding = new RectOffset(10, 10, 8, 8), margin = new RectOffset(4, 4, 4, 4), richText = true, wordWrap = true, fontSize = 11 };
        /// <summary>Floating box drawn over other GUI (coach card, shortcut sheet, toasts): an opaque backing first, because
        /// helpBox is translucent and the content below showed through.</summary>
        public static void OverlayBox(Rect r, GUIStyle style)
        {
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(r, EditorGUIUtility.isProSkin ? new Color(0.22f, 0.22f, 0.22f, 1f) : new Color(0.80f, 0.80f, 0.80f, 1f));
            GUI.Box(r, GUIContent.none, style);
        }
        /// <summary>Checklist step row (normal).</summary>
        public static GUIStyle StepRow => _step ??= new GUIStyle(EditorStyles.label) { richText = true, wordWrap = true, padding = new RectOffset(4, 4, 2, 2) };
        /// <summary>Checklist step row of the current step (bold).</summary>
        public static GUIStyle StepRowCurrent => _stepCurrent ??= new GUIStyle(StepRow) { fontStyle = FontStyle.Bold };
        /// <summary>"ĐANG SỬA: Level 3 · Tầng 2/3" state line.</summary>
        public static GUIStyle StateLine => _state ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 12, richText = true, alignment = TextAnchor.MiddleLeft };
        /// <summary>Panel title ("BẢNG MẢNH", "THIẾT LẬP TẦNG 2", "ỐNG THẲNG 5  #3").</summary>
        public static GUIStyle Title => _title ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 12, richText = true };
        /// <summary>Grey hint line under a control.</summary>
        public static GUIStyle Hint => _hint ??= new GUIStyle(EditorStyles.wordWrappedMiniLabel) { richText = true, normal = { textColor = new Color(0.65f, 0.65f, 0.65f) } };
        /// <summary>Toast box (window bottom-right).</summary>
        public static GUIStyle Toast => _toast ??= new GUIStyle(EditorStyles.helpBox) { fontSize = 11, richText = true, wordWrap = true, padding = new RectOffset(10, 10, 6, 6) };
        /// <summary>Tag drawn in the Scene ("NGUỒN", "ĐÍCH", hover name).</summary>
        public static GUIStyle Tag => _tag ??= new GUIStyle(EditorStyles.whiteMiniLabel) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(4, 4, 1, 1) };
        /// <summary>Coloured glyph label (✓ ▲ ✕); set GUI.contentColor or use <see cref="DrawGlyph"/>.</summary>
        public static GUIStyle GlyphStyle => _glyph ??= new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 12 };

        // ------------------------------------------------------------------ GUI helpers (window / overlays)
        public static void DrawGlyph(Rect r, string glyph, Color c)
        {
            var old = GUI.contentColor;
            GUI.contentColor = c;
            GUI.Label(r, glyph, GlyphStyle);
            GUI.contentColor = old;
        }

        public static GUIContent SeverityContent(FLSeverity s, string text = null, string tooltip = null) =>
            new GUIContent((Glyph(s) + " " + (text ?? FLGlossary.Bucket(s))).Trim(), tooltip);

        /// <summary>Legend / chip swatch: the shape in its colour inside <paramref name="r"/> (GUI space, Repaint only).</summary>
        public static void DrawSwatch(Rect r, FLShape shape, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            Vector2 m = r.center;
            float s = Mathf.Min(r.width, r.height) * 0.4f;
            Handles.BeginGUI();
            var old = Handles.color;
            Handles.color = c;
            switch (shape)
            {
                case FLShape.Dot: Handles.DrawSolidDisc(m, Vector3.forward, s); break;
                case FLShape.Ring: Handles.DrawWireDisc(m, Vector3.forward, s); break;
                case FLShape.DottedRing: DottedCircleGui(m, s); break;
                case FLShape.Cross: Handles.DrawLine(m + new Vector2(-s, -s), m + new Vector2(s, s)); Handles.DrawLine(m + new Vector2(-s, s), m + new Vector2(s, -s)); break;
                case FLShape.Triangle: Handles.DrawAAConvexPolygon(m + new Vector2(0, -s), m + new Vector2(s, s), m + new Vector2(-s, s)); break;
                case FLShape.Line: Handles.DrawLine(m + new Vector2(-s * 1.5f, 0), m + new Vector2(s * 1.5f, 0)); break;
                case FLShape.DashedLine: Handles.DrawDottedLine(m + new Vector2(-s * 1.5f, 0), m + new Vector2(s * 1.5f, 0), 3f); break;
                case FLShape.HalfRing: Handles.DrawWireArc(m + new Vector2(0, s * 0.5f), Vector3.forward, Vector3.right, 180f, s); break;
                case FLShape.Marker: Handles.DrawWireDisc(m, Vector3.forward, s); Handles.DrawLine(m + new Vector2(-s, 0), m + new Vector2(s, 0)); Handles.DrawLine(m + new Vector2(0, -s), m + new Vector2(0, s)); break;
                case FLShape.DottedFrame: DottedRectGui(new Rect(m.x - s * 1.4f, m.y - s, s * 2.8f, s * 2f)); break;
                case FLShape.Info: Handles.DrawWireDisc(m, Vector3.forward, s); break;
                default: // Outline, Frame, Tag
                    var rr = new Rect(m.x - s * 1.4f, m.y - s, s * 2.8f, s * 2f);
                    Handles.DrawPolyLine(new Vector3(rr.xMin, rr.yMin), new Vector3(rr.xMax, rr.yMin), new Vector3(rr.xMax, rr.yMax), new Vector3(rr.xMin, rr.yMax), new Vector3(rr.xMin, rr.yMin));
                    break;
            }
            Handles.color = old;
            Handles.EndGUI();
        }

        static void DottedCircleGui(Vector2 c, float r)
        {
            const int n = 16;
            for (int i = 0; i < n; i += 2)
            {
                float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                Handles.DrawLine(c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r, c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r);
            }
        }

        static void DottedRectGui(Rect r)
        {
            Handles.DrawDottedLine(new Vector3(r.xMin, r.yMin), new Vector3(r.xMax, r.yMin), 2f);
            Handles.DrawDottedLine(new Vector3(r.xMax, r.yMin), new Vector3(r.xMax, r.yMax), 2f);
            Handles.DrawDottedLine(new Vector3(r.xMax, r.yMax), new Vector3(r.xMin, r.yMax), 2f);
            Handles.DrawDottedLine(new Vector3(r.xMin, r.yMax), new Vector3(r.xMin, r.yMin), 2f);
        }

        // ------------------------------------------------------------------ Scene (world-space Handles) helpers for gizmos
        /// <summary>✕ cross of world half-size <paramref name="size"/> (Phải sửa, gốc chưa gắn).</summary>
        public static void WorldCross(Vector3 p, float size, Color c, float thickness = 2f)
        {
            Handles.color = c;
            Handles.DrawLine(p + new Vector3(-size, -size), p + new Vector3(size, size), thickness);
            Handles.DrawLine(p + new Vector3(-size, size), p + new Vector3(size, -size), thickness);
        }

        /// <summary>▲ filled triangle (Nên sửa).</summary>
        public static void WorldTriangle(Vector3 p, float size, Color c)
        {
            Handles.color = c;
            Handles.DrawAAConvexPolygon(p + new Vector3(0, size), p + new Vector3(size, -size), p + new Vector3(-size, -size));
        }

        public static void WorldDot(Vector3 p, float r, Color c) { Handles.color = c; Handles.DrawSolidDisc(p, Vector3.forward, r); }
        public static void WorldRing(Vector3 p, float r, Color c, float thickness = 1.5f) { Handles.color = c; Handles.DrawWireDisc(p, Vector3.forward, r, thickness); }

        /// <summary>Dotted ring (marginal reach "sát giới hạn").</summary>
        public static void WorldDottedRing(Vector3 p, float r, Color c, int dashes = 24)
        {
            Handles.color = c;
            for (int i = 0; i < dashes * 2; i += 2)
            {
                float a0 = i * Mathf.PI / dashes, a1 = (i + 1) * Mathf.PI / dashes;
                Handles.DrawLine(p + new Vector3(Mathf.Cos(a0), Mathf.Sin(a0)) * r, p + new Vector3(Mathf.Cos(a1), Mathf.Sin(a1)) * r);
            }
        }

        /// <summary>Closed outline through world points (solid, or dashed when <paramref name="dashed"/>: ghost, 9:19.5 frame).</summary>
        public static void WorldOutline(Vector3[] pts, Color c, float thickness = 2f, bool dashed = false)
        {
            if (pts == null || pts.Length < 2) return;
            Handles.color = c;
            for (int i = 0; i < pts.Length; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % pts.Length];
                if (dashed) Handles.DrawDottedLine(a, b, 4f); else Handles.DrawLine(a, b, thickness);
            }
        }

        public static void WorldRect(Rect r, Color c, float thickness = 2f, bool dashed = false) =>
            WorldOutline(new[] { new Vector3(r.xMin, r.yMin), new Vector3(r.xMax, r.yMin), new Vector3(r.xMax, r.yMax), new Vector3(r.xMin, r.yMax) }, c, thickness, dashed);

        /// <summary>Arrow from a to b with an optional number label (solution 1, 2, 3; ĐÍCH down arrow).</summary>
        public static void WorldArrow(Vector3 a, Vector3 b, Color c, string label = null, bool dashed = false)
        {
            Handles.color = c;
            if (dashed) Handles.DrawDottedLine(a, b, 4f); else Handles.DrawLine(a, b, 2f);
            Vector3 d = b - a;
            if (d.sqrMagnitude > 1e-6f)
            {
                d.Normalize();
                float h = HandleUtility.GetHandleSize(b) * 0.12f;
                Vector3 n = new Vector3(-d.y, d.x, 0f);
                Handles.DrawAAConvexPolygon(b, b - d * h + n * h * 0.5f, b - d * h - n * h * 0.5f);
            }
            if (!string.IsNullOrEmpty(label)) WorldTag((a + b) * 0.5f, label, c);
        }

        /// <summary>Tag with a dark background at a world point ("NGUỒN", "ĐÍCH", "Ống thẳng 5 #3", "khe 0.33").</summary>
        public static void WorldTag(Vector3 p, string text, Color textColor)
        {
            if (string.IsNullOrEmpty(text)) return;
            Handles.BeginGUI();
            Vector2 g = HandleUtility.WorldToGUIPoint(p);
            var content = new GUIContent(text);
            Vector2 size = Tag.CalcSize(content);
            var r = new Rect(g.x - size.x * 0.5f, g.y - size.y - 4f, size.x, size.y);
            EditorGUI.DrawRect(r, TagBack);
            var old = Tag.normal.textColor;
            Tag.normal.textColor = textColor;
            GUI.Label(r, content, Tag);
            Tag.normal.textColor = old;
            Handles.EndGUI();
        }
    }
}
