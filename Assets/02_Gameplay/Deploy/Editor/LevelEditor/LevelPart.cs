using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>
    /// Một loại mảnh chọn được trong Level Editor: dùng cho khay (thả mảnh mới) lẫn chỗ đổi loại mảnh đang chọn. Chỉ có loại
    /// mà luật chơi chạy được; khớp chữ thập, ống một chiều, van giữa ống... mới có hình nên không nằm ở đây.
    /// </summary>
    public sealed class LevelPart
    {
        public string label = "", kind = "", arg = "", valve = "";
        public bool rotatable;
        public int taps = 1;
        /// <summary>Hình trên nút (dưới GamePaths.Sprites): hình chính, hình con đè lên góc, mặt khách.</summary>
        string _icon, _badge, _face;
        /// <summary>Khách: chất cần.</summary>
        public string[] recipe = new string[0];

        const string Straight = "Pipe/Basic/pipe_straight.png", Elbow = "Pipe/Basic/pipe_elbow_short.png", Tee = "Pipe/Basic/joint_tee_short.png",
                     Knob = "Pipe/Mechanic/rotate_knob.png", Shut = "Pipe/Mechanic/valve_closed.png", Open = "Pipe/Mechanic/valve_open.png";

        static LevelPart Joint(string label, string shape, bool rot) => new LevelPart
        {
            label = label, kind = ElementKinds.Joint, arg = shape, rotatable = rot,
            _icon = shape == "I" ? Straight : shape == "L" ? Elbow : Tee, _badge = rot ? Knob : null,
        };

        static LevelPart Tank(string label, string kind, string liquid, string valve = "") => new LevelPart
        {
            label = label, kind = kind, arg = liquid, valve = valve,
            _icon = "Source/" + kind + "_" + liquid + ".png",
            _badge = valve == ElementIds.ValveLocked ? Shut : valve == ElementIds.ValveDecoy ? Open : null,
        };

        static LevelPart Tub(string label, int taps) => new LevelPart { label = label, kind = ElementKinds.Tub, taps = taps, _icon = "Source/tub_body.png" };

        public static readonly LevelPart Hose = new LevelPart { label = "Vòi mềm", _icon = "Hose/hose_green.png" };

        public static readonly LevelPart[]
            FixedPipes =
            {
                Joint("Thẳng", "I", false), Joint("Chữ L", "L", false), Joint("Chữ T", "T", false),
                new LevelPart { label = "Đầu bịt", kind = ElementKinds.Cap, _icon = "Pipe/Basic/end_cap.png" },
            },
            TurnPipes = { Joint("Thẳng xoay", "I", true), Joint("Chữ L xoay", "L", true), Joint("Chữ T xoay", "T", true) },
            Tubs = { Tub("Bồn 1 vòi", 1), Tub("Bồn 2 vòi", 2) },
            MidTanks =
            {
                Tank("Gas", ElementKinds.TankMid, ElementIds.Gas), Tank("Xăng", ElementKinds.TankMid, ElementIds.Xang),
                Tank("Xà bông", ElementKinds.TankMid, ElementIds.Soap),
            },
            CornerTanks = Corner("", ""),
            LockedTanks = Corner(ElementIds.ValveLocked, " van khoá"),
            DecoyTanks = Corner(ElementIds.ValveDecoy, " mồi, van mở"),
            TopCustomers = CustomersOf(ElementKinds.Customer),
            MidCustomers = CustomersOf(ElementKinds.CustomerMid);

        static LevelPart[] Corner(string valve, string suffix) => new[]
        {
            Tank("Gas" + suffix, ElementKinds.TankCorner, ElementIds.Gas, valve), Tank("Xăng" + suffix, ElementKinds.TankCorner, ElementIds.Xang, valve),
            Tank("Xà bông" + suffix, ElementKinds.TankCorner, ElementIds.Soap, valve),
        };

        /// <summary>Khách pha (2 chất) chỉ đứng ở khung trên.</summary>
        static LevelPart[] CustomersOf(string kind)
        {
            var l = new List<LevelPart>();
            foreach (var c in CustomerTable.All)
                if (kind == ElementKinds.Customer || c.recipe.Length == 1)
                    l.Add(new LevelPart
                    {
                        label = c.name, kind = kind, arg = c.id, recipe = c.recipe,
                        _icon = "Customer/" + c.id + "/body.png", _face = "Customer/" + c.id + "/face_waiting.png",
                    });
            return l.ToArray();
        }

        /// <summary>Các loại mà mảnh này đổi sang được (cùng chỗ đứng, cùng nhóm).</summary>
        public static LevelPart[] ChoicesFor(ElementData d)
        {
            switch (d.kind)
            {
                case ElementKinds.Joint:
                case ElementKinds.Cap: return Concat(FixedPipes, TurnPipes);
                case ElementKinds.Tub: return Tubs;
                case ElementKinds.TankMid: return MidTanks;
                case ElementKinds.TankCorner: return Concat(CornerTanks, LockedTanks, DecoyTanks);
                case ElementKinds.Customer: return TopCustomers;
                case ElementKinds.CustomerMid: return MidCustomers;
                default: return new LevelPart[0];
            }
        }

        static LevelPart[] Concat(params LevelPart[][] all)
        {
            var l = new List<LevelPart>();
            foreach (var a in all) l.AddRange(a);
            return l.ToArray();
        }

        // ------------------------------------------------------------------ dữ liệu

        public ElementData New()
        {
            var e = LevelEdit.NewElement(kind, arg, rotatable, taps);
            if (kind == ElementKinds.TankCorner) LevelEdit.SetValve(e, valve);
            return e;
        }

        public bool Is(ElementData d)
        {
            if (d.kind != kind) return false;
            switch (kind)
            {
                case ElementKinds.Joint: return d.shape == arg && d.rotatable == rotatable;
                case ElementKinds.Tub: return d.ports.Count == taps;
                case ElementKinds.TankMid: return d.liquid == arg;
                case ElementKinds.TankCorner: return d.liquid == arg && (d.valve ?? "") == valve;
                case ElementKinds.Customer:
                case ElementKinds.CustomerMid: return d.customerId == arg;
                default: return true;
            }
        }

        /// <summary>Đổi mảnh sang loại này, giữ vị trí và góc xoay.</summary>
        public void Apply(ElementData d)
        {
            switch (kind)
            {
                case ElementKinds.Joint: LevelEdit.SetJoint(d, arg, rotatable); break;
                case ElementKinds.Cap: LevelEdit.SetCap(d); break;
                case ElementKinds.Tub: LevelEdit.SetTub(d, taps); break;
                case ElementKinds.TankMid: d.liquid = arg; break;
                case ElementKinds.TankCorner: d.liquid = arg; LevelEdit.SetValve(d, valve); break;
                case ElementKinds.Customer:
                case ElementKinds.CustomerMid: LevelEdit.SetCustomer(d, arg); break;
            }
        }

        // ------------------------------------------------------------------ nút

        const float TileW = 84f, TileH = 78f;
        static GUIStyle s_label;
        static GUIStyle LabelStyle => s_label ?? (s_label = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { alignment = TextAnchor.UpperCenter });

        /// <summary>Lưới nút có hình, tự xuống dòng theo bề ngang. Trả về loại vừa bấm, null khi không bấm. current: mảnh để tô nút đang dùng.</summary>
        public static LevelPart Grid(float width, LevelPart[] parts, ElementData current = null)
        {
            int cols = Mathf.Max(1, (int)(width / TileW)), rows = (parts.Length + cols - 1) / cols;
            var area = GUILayoutUtility.GetRect(cols * TileW, rows * TileH, GUILayout.ExpandWidth(false));
            LevelPart hit = null;
            for (int i = 0; i < parts.Length; i++)
            {
                var r = new Rect(area.x + i % cols * TileW, area.y + i / cols * TileH, TileW - 3f, TileH - 3f);
                bool on = current != null && parts[i].Is(current);
                if (GUI.Toggle(r, on, GUIContent.none, GUI.skin.button) != on) hit = parts[i];
                parts[i].Draw(r, on);
            }
            return hit;
        }

        void Draw(Rect r, bool on)
        {
            if (Event.current.type != EventType.Repaint) return;
            var pic = new Rect(r.x + 8f, r.y + 5f, r.width - 16f, 40f);
            Texture(_icon, pic);
            if (_face != null) Texture(_face, new Rect(pic.center.x - 11f, pic.yMax - 24f, 22f, 22f));
            if (_badge != null) Texture(_badge, new Rect(pic.center.x + 6f, pic.yMax - 20f, 20f, 20f));
            for (int i = 0; i < recipe.Length; i++) Texture("UI/Liquid/" + recipe[i] + "_icon.png", new Rect(r.xMax - 18f, r.y + 3f + 17f * i, 16f, 16f));
            GUI.Label(new Rect(r.x + 1f, r.y + 46f, r.width - 2f, r.height - 46f), label, LabelStyle);
            if (!on) return;
            var c = new Color(1f, 0.8f, 0.1f);
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 2f), c); EditorGUI.DrawRect(new Rect(r.x, r.yMax - 2f, r.width, 2f), c);
            EditorGUI.DrawRect(new Rect(r.x, r.y, 2f, r.height), c); EditorGUI.DrawRect(new Rect(r.xMax - 2f, r.y, 2f, r.height), c);
        }

        static void Texture(string rel, Rect r)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(GamePaths.Sprites + "/" + rel);
            if (t) GUI.DrawTexture(r, t, ScaleMode.ScaleToFit, true);
        }
    }
}
