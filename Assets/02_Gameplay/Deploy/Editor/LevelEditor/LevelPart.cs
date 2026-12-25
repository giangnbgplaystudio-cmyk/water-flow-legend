using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>
    /// Một loại mảnh chọn được trong Level Editor: dùng cho khay (thả mảnh mới) lẫn chỗ đổi loại mảnh đang chọn. Ống lấy từ
    /// PipeShapes, bình từ TankShapes + LiquidTable, khách từ CustomerLibrary: thêm dòng ở đó là khay có thêm nút.
    /// </summary>
    public sealed class LevelPart
    {
        public string label = "", kind = "", arg = "", valve = "";
        public bool rotatable;
        /// <summary>Ống có van: lúc vào tầng van mở (van hai ngả: ngả thứ hai).</summary>
        public bool open;
        /// <summary>Bình treo: loại trong TankShapes.</summary>
        public string tank = "";
        /// <summary>Chụp hình nút từ prefab, thay cho _icon.</summary>
        bool _shot;
        public int taps = 1;
        /// <summary>Hình trên nút (dưới GamePaths.Sprites): hình chính, hình con đè lên góc, mặt khách.</summary>
        string _icon, _badge, _face;
        /// <summary>Khách: chất cần.</summary>
        public string[] recipe = new string[0];

        const string Straight = "Pipe/Basic/pipe_straight.png", Elbow = "Pipe/Basic/pipe_elbow_short.png", Tee = "Pipe/Basic/joint_tee_short.png",
                     Knob = "Pipe/Mechanic/rotate_knob.png", Shut = "Pipe/Mechanic/valve_closed.png", Open = "Pipe/Mechanic/valve_open.png";

        /// <summary>Các hình ống trong PipeShapes: ống đứng yên, ống bấm được, ống có van.</summary>
        static LevelPart[] Pipes(bool turn, bool valve)
        {
            var l = new List<LevelPart>();
            foreach (var s in PipeShapes.All)
            {
                if (s.valve != valve || string.IsNullOrEmpty(turn ? s.turnPrefab : s.fixedPrefab)) continue;
                bool basic = s.id == "I" || s.id == "L" || s.id == "T";
                foreach (bool open in valve ? new[] { false, true } : new[] { false })
                    l.Add(new LevelPart
                    {
                        label = s.label + (turn && !s.slide ? " xoay" : "") + (valve ? ", " + (open ? s.openLabel : s.shutLabel) : ""),
                        kind = ElementKinds.Joint, arg = s.id, rotatable = turn, open = open, _shot = !basic,
                        _icon = s.id == "I" ? Straight : s.id == "L" ? Elbow : Tee, _badge = turn ? Knob : null,
                    });
            }
            return l.ToArray();
        }

        /// <summary>Các loại bình treo (TankShapes) của một chất.</summary>
        static LevelPart[] Hanging(string liquid)
        {
            var l = new List<LevelPart>();
            foreach (var s in TankShapes.All)
                if (s.Holds(liquid)) l.Add(new LevelPart { label = s.label, kind = ElementKinds.Tank, tank = s.id, arg = liquid, _shot = true });
            return l.ToArray();
        }

        /// <summary>Mọi loại bình / bồn chứa một chất, cho khay chia theo chất.</summary>
        public static LevelPart[] SourcesOf(string liquid)
        {
            if (s_sources.TryGetValue(liquid, out var l)) return l;
            bool Has(LevelPart p) => p.arg == liquid;
            return s_sources[liquid] = Concat(liquid == ElementIds.Water ? Tubs : new LevelPart[0], Array.FindAll(MidTanks, Has),
                Array.FindAll(CornerTanks, Has), Array.FindAll(LockedTanks, Has), Array.FindAll(DecoyTanks, Has), Hanging(liquid));
        }

        static readonly Dictionary<string, LevelPart[]> s_sources = new Dictionary<string, LevelPart[]>();

        static LevelPart Tank(string label, string kind, string liquid, string valve = "") => new LevelPart
        {
            label = label, kind = kind, arg = liquid, valve = valve,
            _icon = TankArt.SpriteOf(liquid),
            _badge = valve == ElementIds.ValveLocked ? Shut : valve == ElementIds.ValveDecoy ? Open : null,
        };

        static LevelPart Tub(string label, int taps) => new LevelPart { label = label, kind = ElementKinds.Tub, taps = taps, _icon = "Source/Tub/tub_body.png" };

        const string HoseKind = "hose";

        /// <summary>Vòi mềm, mỗi màu một nút, và ống cứng nối; arg = HoseData.color.</summary>
        public static LevelPart[] Hoses => Concat(new[] { new LevelPart { label = "Ống nối (cứng)", kind = HoseKind, arg = HoseData.Pipe, _icon = "Pipe/Basic/pipe_straight.png" } }, SceneBoard.Elements.hoseColors.ConvertAll(c =>
            new LevelPart { label = "Vòi " + c.label, kind = HoseKind, arg = c.id, _icon = "Hose/hose_" + c.id + ".png" }).ToArray());
        public bool IsHose => kind == HoseKind;

        public static readonly LevelPart[]
            FixedPipes = Concat(Pipes(false, false), new[] { new LevelPart { label = "Đầu bịt", kind = ElementKinds.Cap, _icon = "Pipe/Basic/end_cap.png" } }),
            TurnPipes = Pipes(true, false),
            ValvePipes = Pipes(false, true),
            Tubs = { Tub("Bồn 1 vòi", 1), Tub("Bồn vòi ngang", 0), Tub("Bồn 2 vòi", 2) },
            MidTanks =
            {
                Tank("Bình giữa tầng gas", ElementKinds.TankMid, ElementIds.Gas), Tank("Bình giữa tầng xăng", ElementKinds.TankMid, ElementIds.Xang),
                Tank("Bình giữa tầng xà bông", ElementKinds.TankMid, ElementIds.Soap),
            },
            CornerTanks = Corner("", ""),
            LockedTanks = Corner(ElementIds.ValveLocked, ", van khoá"),
            DecoyTanks = Corner(ElementIds.ValveDecoy, " mồi");

        static LevelPart[] s_customers;
        public static LevelPart[] Customers => s_customers ?? (s_customers = AllCustomers());

        /// <summary>Danh sách khách vừa đổi: dựng lại các nút.</summary>
        public static void DropCustomers() { s_customers = null; s_byLevel = null; }

        static LevelPart[] Corner(string valve, string suffix) => new[]
        {
            Tank("Bình góc gas" + suffix, ElementKinds.TankCorner, ElementIds.Gas, valve), Tank("Bình góc xăng" + suffix, ElementKinds.TankCorner, ElementIds.Xang, valve),
            Tank("Bình góc xà bông" + suffix, ElementKinds.TankCorner, ElementIds.Soap, valve),
        };

        /// <summary>Khách xếp theo level (tên nhóm, khách); khách chưa xếp level ở cuối.</summary>
        public static List<(string title, LevelPart[] parts)> CustomersByLevel()
        {
            if (s_byLevel != null) return s_byLevel;
            var levels = new SortedSet<int>();
            foreach (var c in CustomerTable.All) if (c.level > 0) levels.Add(c.level);
            LevelPart[] In(int level) => Array.FindAll(Customers, p => Array.Find(CustomerTable.All, c => c.id == p.arg).level == level);
            var l = new List<(string, LevelPart[])>();
            foreach (int n in levels) l.Add(("Level " + n, In(n)));
            var rest = In(0);
            if (rest.Length > 0) l.Add(("Chưa xếp level (hình tạm)", rest));
            return s_byLevel = l;
        }

        static List<(string, LevelPart[])> s_byLevel;

        static LevelPart[] AllCustomers()
        {
            var l = new List<LevelPart>();
            foreach (var c in CustomerTable.All)
            {
                string dir = CustomerFolders.ArtDir(c).Substring(GamePaths.Sprites.Length + 1) + "/";
                bool art = c.HasArt;   // khách chưa có tranh: thân + mặt tạm
                l.Add(new LevelPart
                {
                    label = c.name, kind = ElementKinds.Customer, arg = c.id, recipe = c.recipe,
                    _icon = dir + (art ? "picture_waiting.png" : "body.png"), _face = art ? null : dir + "face_waiting.png",
                });
            }
            return l.ToArray();
        }

        /// <summary>Các loại mà mảnh này đổi sang được (cùng chỗ đứng, cùng nhóm).</summary>
        public static LevelPart[] ChoicesFor(ElementData d)
        {
            switch (d.kind)
            {
                case ElementKinds.Joint:
                case ElementKinds.Cap: return Concat(FixedPipes, TurnPipes, ValvePipes);
                case ElementKinds.Tub: return Tubs;
                case ElementKinds.TankMid: return MidTanks;
                case ElementKinds.Tank:
                    // cùng chất khác loại, rồi cùng loại khác chất
                    string now = string.IsNullOrEmpty(d.liquid) ? ElementIds.Water : d.liquid;
                    var l = new List<LevelPart>(Hanging(now));
                    foreach (var q in ElementIds.Liquids)
                    {
                        var same = q == now ? null : Array.Find(Hanging(q), x => x.tank == d.shape);
                        if (same == null) continue;
                        same.label = "Bình " + LevelEdit.LiquidName(q);
                        l.Add(same);
                    }
                    return l.ToArray();
                case ElementKinds.TankCorner: return Concat(CornerTanks, LockedTanks, DecoyTanks);
                case ElementKinds.Customer:
                case ElementKinds.CustomerMid: return Customers;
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
            var e = LevelEdit.NewElement(kind, kind == ElementKinds.Tank ? tank : arg, rotatable, taps);
            if (kind == ElementKinds.TankCorner) LevelEdit.SetValve(e, valve);
            else if (kind == ElementKinds.Joint || kind == ElementKinds.Tank) Apply(e);
            return e;
        }

        public bool Is(ElementData d)
        {
            if (d.kind != kind) return false;
            switch (kind)
            {
                case ElementKinds.Joint: return d.shape == arg && d.rotatable == rotatable && d.valveOpen == open;
                case ElementKinds.Tank: return d.liquid == arg && d.shape == tank;
                case ElementKinds.Tub: return (d.prefabId == ElementIds.TubSide ? 0 : d.ports.Count) == taps;
                case ElementKinds.TankMid: return d.liquid == arg;
                case ElementKinds.TankCorner: return d.liquid == arg && (d.valve ?? "") == valve;
                case ElementKinds.Customer: return d.customerId == arg;
                default: return true;
            }
        }

        /// <summary>Đổi mảnh sang loại này, giữ vị trí và góc xoay.</summary>
        public void Apply(ElementData d)
        {
            switch (kind)
            {
                case ElementKinds.Joint: LevelEdit.SetJoint(d, arg, rotatable, open); break;
                case ElementKinds.Tank: LevelEdit.SetTank(d, tank, arg); break;
                case ElementKinds.Cap: LevelEdit.SetCap(d); break;
                case ElementKinds.Tub: LevelEdit.SetTub(d, taps); break;
                case ElementKinds.TankMid: d.liquid = arg; break;
                case ElementKinds.TankCorner: d.liquid = arg; LevelEdit.SetValve(d, valve); break;
                case ElementKinds.Customer: LevelEdit.SetCustomer(d, arg); break;
            }
        }

        // ------------------------------------------------------------------ nút

        const float TileW = 84f, TileH = 78f;
        static GUIStyle s_label;
        static GUIStyle LabelStyle => s_label ?? (s_label = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { alignment = TextAnchor.UpperCenter });

        /// <summary>Lưới nút có hình, tự xuống dòng theo bề ngang. Trả về loại vừa bấm, null khi không bấm. current: mảnh để tô nút đang dùng.</summary>
        public static LevelPart Grid(float width, LevelPart[] parts, ElementData current = null) =>
            Grid(width, parts, x => current != null && x.Is(current));

        public static LevelPart Grid(float width, LevelPart[] parts, Predicate<LevelPart> isOn)
        {
            int cols = Mathf.Max(1, (int)(width / TileW)), rows = (parts.Length + cols - 1) / cols;
            var area = GUILayoutUtility.GetRect(cols * TileW, rows * TileH, GUILayout.ExpandWidth(false));
            LevelPart hit = null;
            for (int i = 0; i < parts.Length; i++)
            {
                var r = new Rect(area.x + i % cols * TileW, area.y + i / cols * TileH, TileW - 3f, TileH - 3f);
                bool on = isOn(parts[i]);
                if (GUI.Toggle(r, on, GUIContent.none, GUI.skin.button) != on) hit = parts[i];
                parts[i].Draw(r, on);
            }
            return hit;
        }

        ElementData _data;

        void Draw(Rect r, bool on)
        {
            if (Event.current.type != EventType.Repaint) return;
            var pic = new Rect(r.x + 8f, r.y + 5f, r.width - 16f, 40f);
            if (_shot) { var t = PartThumb.Get(_data ?? (_data = New())); if (t) GUI.DrawTexture(new Rect(r.x + 4f, r.y + 2f, r.width - 8f, 45f), t, ScaleMode.ScaleToFit, true); }
            else Texture(_icon, pic);
            if (_face != null) Texture(_face, new Rect(pic.center.x - 11f, pic.yMax - 24f, 22f, 22f));
            if (_badge != null && !_shot) Texture(_badge, new Rect(pic.center.x + 6f, pic.yMax - 20f, 20f, 20f));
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
