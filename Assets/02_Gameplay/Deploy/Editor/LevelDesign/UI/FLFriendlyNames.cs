using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// B1: names a GD can match with what they see. Piece = "&lt;tên mảnh&gt; #&lt;n&gt;" (n = "(k)" suffix of the node name + 1,
    /// unique pieces without a number), end = "đầu trên / dưới / trái / phải" from the world outward of the end (hoses:
    /// "gốc" / "đầu kéo"), level = "Level 3 · Hầm nước", tầng = "Tầng 2/3". Owner: S0 (frozen signatures).
    /// </summary>
    public static class FLFriendlyNames
    {
        static readonly Regex Suffix = new Regex(@"^(.*) \((\d+)\)$", RegexOptions.Compiled);

        public static string Piece(FLSegmentData seg, string uid)
        {
            if (string.IsNullOrEmpty(uid)) return "(không có)";
            var p = seg?.Find(uid);
            return p != null ? Piece(p) : "(mảnh đã mất)";
        }

        /// <summary>"Ống thẳng 5 #4" for "Pipe_1x5_00 (3)", "Ống thẳng 5 #1" for "Pipe_1x5_00", "Vòi sen" for unique pieces.
        /// A node renamed by hand keeps its name in quotes: "Ống thẳng 5 "ống trái"".</summary>
        public static string Piece(FLPlacedPiece p)
        {
            if (p == null) return "(không có)";
            if (!p.piece) return string.IsNullOrEmpty(p.nodeName) ? "Mảnh hỏng" : "Mảnh hỏng \"" + p.nodeName + "\"";
            string name = FLGlossary.PieceName(p.piece);
            if (p.piece.uniqueName) return name;
            string baseName = string.IsNullOrEmpty(p.piece.defaultName) ? p.piece.id : p.piece.defaultName;
            string n = p.nodeName ?? "";
            if (n == baseName || n.Length == 0) return name + " #1";
            var m = Suffix.Match(n);
            if (m.Success && m.Groups[1].Value == baseName && int.TryParse(m.Groups[2].Value, out int k)) return name + " #" + (k + 1);
            return name + " \"" + n + "\"";
        }

        /// <summary>Direction word of an end from its world outward: "đầu trên", "đầu dưới", "đầu trái", "đầu phải"; hoses
        /// "gốc" / "đầu kéo". If two ends of the piece get the same word, "đầu số k" (k from 1) is used for both.</summary>
        public static string End(FLPlacedPiece p, int portIndex)
        {
            if (p == null || !p.piece || p.piece.ports == null || portIndex < 0 || portIndex >= p.piece.ports.Count)
                return "đầu số " + (portIndex + 1);
            var d = p.piece.ports[portIndex];
            if (d.isHoseFixed) return "gốc";
            if (d.isHoseFree) return "đầu kéo";
            var ports = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(p), null);
            if (ports == null || portIndex >= ports.Count) return "đầu số " + (portIndex + 1);
            string w = DirWord(ports[portIndex].outward);
            foreach (var o in ports)
                if (o.index != portIndex && !o.isHoseFixed && !o.isHoseFree && DirWord(o.outward) == w) return "đầu số " + (portIndex + 1);
            return "đầu " + w;
        }

        public static string End(FLSegmentData seg, string uid, int portIndex) => End(seg?.Find(uid), portIndex);

        /// <summary>"Ống thẳng 5 #4 (đầu trên)"; without a port just the piece.</summary>
        public static string PieceEnd(FLSegmentData seg, string uid, int portIndex) =>
            portIndex < 0 ? Piece(seg, uid) : Piece(seg, uid) + " (" + End(seg, uid, portIndex) + ")";

        /// <summary>"trên" / "dưới" / "trái" / "phải" from a direction (dominant axis).</summary>
        public static string DirWord(Vector2 outward)
        {
            if (outward.sqrMagnitude < 1e-8f) return "?";
            return Mathf.Abs(outward.y) >= Mathf.Abs(outward.x) ? (outward.y > 0 ? "trên" : "dưới") : (outward.x > 0 ? "phải" : "trái");
        }

        /// <summary>"Đầu ra ở bên phải" (menu items of the ống đích pick when there are several free ends).</summary>
        public static string OutletChoice(FLPlacedPiece p, int portIndex)
        {
            var ports = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(p), null);
            if (ports == null || portIndex < 0 || portIndex >= ports.Count) return "Đầu ra số " + (portIndex + 1);
            string w = DirWord(ports[portIndex].outward);
            return "Đầu ra ở bên " + w;
        }

        /// <summary>"Level 3 · Hầm nước"; "Level 3" when the name is empty or just "Level 3".</summary>
        public static string Level(FLLevelData l)
        {
            if (!l) return "(level đã mất)";
            string num = "Level " + l.levelNumber;
            string n = string.IsNullOrEmpty(l.displayName) ? "" : l.displayName.Trim();
            if (n.Length == 0 || n == num) return num;
            return num + " · " + n;
        }

        /// <summary>Dropdown row: "3 · Hầm nước" (+ " 🔒" for templates).</summary>
        public static string LevelShort(FLLevelData l)
        {
            if (!l) return "(level đã mất)";
            string n = string.IsNullOrEmpty(l.displayName) ? l.name : l.displayName;
            return l.levelNumber + " · " + n + (FLLevelEditSession.IsTemplate(l) ? " " + FLEditorColors.GlyphLock : "");
        }

        /// <summary>"Tầng 2/3" (index from 0). count &lt;= 0: "Tầng 2".</summary>
        public static string Tang(int index, int count) => count > 0 ? $"Tầng {index + 1}/{count}" : Tang(index);

        public static string Tang(int index) => index < 0 ? "Chưa có tầng" : $"Tầng {index + 1}";

        /// <summary>"3 mảnh (2 ống cứng, 1 ống mềm)" for multi-select headers.</summary>
        public static string Count(FLSegmentData seg, IEnumerable<string> uids)
        {
            var by = new Dictionary<string, int>();
            int total = 0;
            foreach (var u in uids)
            {
                var p = seg?.Find(u);
                if (p == null) continue;
                total++;
                string w = p.piece ? FLGlossary.CategoryWord(p.piece.category) : "mảnh hỏng";
                by[w] = by.TryGetValue(w, out int c) ? c + 1 : 1;
            }
            var parts = new List<string>();
            foreach (var kv in by) parts.Add(kv.Value + " " + kv.Key);
            return total + " mảnh" + (parts.Count > 1 ? " (" + string.Join(", ", parts) + ")" : "");
        }
    }
}
