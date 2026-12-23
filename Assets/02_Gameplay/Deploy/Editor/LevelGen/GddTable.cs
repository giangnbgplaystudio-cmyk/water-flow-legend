using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace WaterFlow.EditorTools
{
    /// <summary>Đọc giá trị (đã tính sẵn) của một sheet trong file .xlsx. Thuần C# (System.IO.Compression + System.Xml).</summary>
    public static class XlsxReader
    {
        /// <summary>Các dòng của sheet, mỗi dòng là mảng ô (theo cột A, B, ...). Ô trống = "".</summary>
        public static List<string[]> ReadSheet(string xlsxPath, string sheetName)
        {
            using (var fs = new FileStream(xlsxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                var shared = new List<string>();
                var ss = zip.GetEntry("xl/sharedStrings.xml");
                if (ss != null)
                {
                    var doc = Load(ss);
                    foreach (XmlNode si in doc.GetElementsByTagName("si")) shared.Add(InnerText(si));
                }
                var wb = Load(zip.GetEntry("xl/workbook.xml"));
                string rid = null;
                foreach (XmlNode sh in wb.GetElementsByTagName("sheet"))
                    if (Attr(sh, "name") == sheetName)
                        foreach (XmlAttribute a in sh.Attributes) if (a.LocalName == "id") rid = a.Value;
                if (rid == null) throw new Exception("Không có sheet " + sheetName);
                var rels = Load(zip.GetEntry("xl/_rels/workbook.xml.rels"));
                string target = null;
                foreach (XmlNode r in rels.GetElementsByTagName("Relationship"))
                    if (Attr(r, "Id") == rid) target = Attr(r, "Target");
                if (target == null) throw new Exception("Không thấy file của sheet " + sheetName);
                target = target.TrimStart('/');
                if (!target.StartsWith("xl/")) target = "xl/" + target;
                var sheet = Load(zip.GetEntry(target));
                var rows = new List<string[]>();
                foreach (XmlNode row in sheet.GetElementsByTagName("row"))
                {
                    int rIdx = int.Parse(Attr(row, "r"), CultureInfo.InvariantCulture) - 1;
                    var cells = new List<string>();
                    foreach (XmlNode c in row.ChildNodes)
                    {
                        if (c.LocalName != "c") continue;
                        int col = ColIndex(Attr(c, "r"));
                        string t = Attr(c, "t");
                        string v = "";
                        foreach (XmlNode ch in c.ChildNodes)
                        {
                            if (ch.LocalName == "v") v = ch.InnerText;
                            else if (ch.LocalName == "is") v = InnerText(ch);
                        }
                        if (t == "s" && v.Length > 0) v = shared[int.Parse(v, CultureInfo.InvariantCulture)];
                        while (cells.Count <= col) cells.Add("");
                        cells[col] = v;
                    }
                    while (rows.Count < rIdx) rows.Add(new string[0]);
                    rows.Add(cells.ToArray());
                }
                return rows;
            }
        }

        static XmlDocument Load(ZipArchiveEntry e)
        {
            var doc = new XmlDocument();
            using (var s = e.Open()) doc.Load(s);
            return doc;
        }

        static string Attr(XmlNode n, string name)
        {
            var a = n.Attributes?[name];
            return a?.Value ?? "";
        }

        static string InnerText(XmlNode si)
        {
            // <si><t>..</t></si> hoặc rich text <si><r><t>..</t></r>...</si>; bỏ <rPh> (phiên âm)
            var sb = new StringBuilder();
            foreach (XmlNode t in si.ChildNodes)
            {
                if (t.LocalName == "t") sb.Append(t.InnerText);
                else if (t.LocalName == "r") foreach (XmlNode x in t.ChildNodes) if (x.LocalName == "t") sb.Append(x.InnerText);
            }
            return sb.ToString();
        }

        static int ColIndex(string cellRef)
        {
            int c = 0;
            foreach (char ch in cellRef)
            {
                if (ch < 'A' || ch > 'Z') break;
                c = c * 26 + (ch - 'A' + 1);
            }
            return c - 1;
        }
    }

    /// <summary>Một dòng Level_Curve_1_50.</summary>
    public sealed class GddLevelRow
    {
        public int level;
        public string name = "", difficulty = "";
        public int tier, buildings, floors, steps;
        public float timeSec;
        public float star3, star2;
        public bool boss, mix;
    }

    /// <summary>Một dòng Stage_Data (một câu đố).</summary>
    public sealed class GddStageRow
    {
        public int level, building, floor, floorCount, turn;
        public string situation = "", customersText = "";
        public int customers;
        public int needWater, needGas, needXang, needSoap;
        public int srcWater, srcGas, srcXang, srcSoap;
        public int lRot, iRot, tRot, jFixed, caps, hoses, preplugged;
        public int corner, locked, decoy, midTanks, midCustomers, tub2, mix;
        public int stepRotate, stepPlug, stepUnplug, stepValve, stepTotal;
        public string ftue = "";
        public int wrongPreplugged;
        /// <summary>Thứ tự dòng trong sheet (0 = dòng dữ liệu đầu tiên).</summary>
        public int order;

        // ---- dòng của LevelPlan (GDD để trống)
        /// <summary>Ống của câu đố: "L* T valve_corner I~" (* = bấm được, ~ = mồi). Rỗng = đếm theo các cột ở trên.</summary>
        public string pipes = "";
        public bool Plan => pipes.Length > 0;
        /// <summary>Cạnh lưới, 0 = theo LevelRules.</summary>
        public int grid;

        public int Need(int liquidIdx) => liquidIdx == 0 ? needWater : liquidIdx == 1 ? needGas : liquidIdx == 2 ? needXang : needSoap;
        public int Src(int liquidIdx) => liquidIdx == 0 ? srcWater : liquidIdx == 1 ? srcGas : liquidIdx == 2 ? srcXang : srcSoap;
        public string Key => "L" + level + "_B" + building + "_F" + floor + "_T" + turn;
    }

    /// <summary>Bảng GDD đọc từ Assets/GDD/Plumber-Rush-Master-Design.xlsx.</summary>
    public sealed class GddTable
    {
        public readonly List<GddLevelRow> Levels = new List<GddLevelRow>();
        public readonly List<GddStageRow> Stages = new List<GddStageRow>();

        public static GddTable Load(string xlsxPath)
        {
            var t = new GddTable();
            var lc = XlsxReader.ReadSheet(xlsxPath, "Level_Curve_1_50");
            for (int i = 1; i < lc.Count; i++)
            {
                var r = lc[i];
                if (r.Length < 7 || I(r, 0) <= 0) continue;
                t.Levels.Add(new GddLevelRow
                {
                    level = I(r, 0), name = S(r, 1), difficulty = S(r, 2), tier = I(r, 3), buildings = I(r, 4), floors = I(r, 5),
                    timeSec = F(r, 6), steps = I(r, 7), star3 = F(r, 13), star2 = F(r, 14),
                    boss = S(r, 15).Trim().Length > 0, mix = S(r, 16).Trim().Length > 0,
                });
            }
            var sd = XlsxReader.ReadSheet(xlsxPath, "Stage_Data");
            int order = 0;
            for (int i = 1; i < sd.Count; i++)
            {
                var r = sd[i];
                if (r.Length < 34 || I(r, 0) <= 0) continue;
                ParseFloor(S(r, 2), out int fl, out int fc);
                t.Stages.Add(new GddStageRow
                {
                    order = order++,
                    level = I(r, 0), building = I(r, 1), floor = fl, floorCount = fc, turn = I(r, 3),
                    situation = S(r, 4), customersText = S(r, 5), customers = I(r, 6),
                    needWater = I(r, 7), needGas = I(r, 8), needXang = I(r, 9), needSoap = I(r, 10),
                    srcWater = I(r, 11), srcGas = I(r, 12), srcXang = I(r, 13), srcSoap = I(r, 14),
                    lRot = I(r, 15), iRot = I(r, 16), tRot = I(r, 17), jFixed = I(r, 18), caps = I(r, 19),
                    hoses = I(r, 20), preplugged = I(r, 21), corner = I(r, 22), locked = I(r, 23), decoy = I(r, 24),
                    midTanks = I(r, 25), midCustomers = I(r, 26), tub2 = I(r, 27), mix = I(r, 28),
                    stepRotate = I(r, 29), stepPlug = I(r, 30), stepUnplug = I(r, 31), stepValve = I(r, 32), stepTotal = I(r, 33),
                    ftue = S(r, 34), wrongPreplugged = I(r, 38),
                });
            }
            return t;
        }

        public GddLevelRow Level(int n)
        {
            foreach (var l in Levels) if (l.level == n) return l;
            return null;
        }

        public List<GddStageRow> StagesOf(int level)
        {
            var l = new List<GddStageRow>();
            foreach (var s in Stages) if (s.level == level) l.Add(s);
            return l;
        }

        static void ParseFloor(string s, out int floor, out int count)
        {
            // "Tầng 3/4"
            floor = 1; count = 1;
            int slash = s.IndexOf('/');
            if (slash < 0) return;
            int i = slash - 1;
            while (i >= 0 && char.IsDigit(s[i])) i--;
            int.TryParse(s.Substring(i + 1, slash - i - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out floor);
            int j = slash + 1;
            while (j < s.Length && char.IsDigit(s[j])) j++;
            int.TryParse(s.Substring(slash + 1, j - slash - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out count);
        }

        static string S(string[] r, int i) => i < r.Length && r[i] != null ? r[i] : "";

        static float F(string[] r, int i)
        {
            double.TryParse(S(r, i), NumberStyles.Float, CultureInfo.InvariantCulture, out double d);
            return (float)d;
        }

        static int I(string[] r, int i) => (int)Math.Round(F(r, i));
    }
}
