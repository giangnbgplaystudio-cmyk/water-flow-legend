using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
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

    /// <summary>Một câu đố cho bộ sinh: từ GddTable hoặc LevelPlan.</summary>
    public sealed class GddStageRow
    {
        public int level, building, floor, floorCount, turn;
        public string situation = "", customersText = "";
        public int customers;
        public int needWater, needGas, needXang, needSoap;
        public int srcWater, srcGas, srcXang, srcSoap;
        public int preplugged;
        public int corner, locked, decoy, midTanks, midCustomers, tub2, mix;
        /// <summary>Tổng số nấc xoay lệch lúc đầu.</summary>
        public int stepRotate;
        public int wrongPreplugged;
        /// <summary>Thứ tự trong bảng, từ 0.</summary>
        public int order;

        /// <summary>Ống của câu đố: "L* T valve_corner I~" (* = bấm được, ~ = mồi).</summary>
        public string pipes = "";
        /// <summary>Cạnh lưới, 0 = theo LevelRules.</summary>
        public int grid;

        public int Need(int liquidIdx) => liquidIdx == 0 ? needWater : liquidIdx == 1 ? needGas : liquidIdx == 2 ? needXang : needSoap;
        public int Src(int liquidIdx) => liquidIdx == 0 ? srcWater : liquidIdx == 1 ? srcGas : liquidIdx == 2 ? srcXang : srcSoap;
        public string Key => "L" + level + "_B" + building + "_F" + floor + "_T" + turn;
    }

    /// <summary>
    /// GDD "flow master.xlsx", sheet <see cref="Sheet"/>: mỗi dòng một khách, gom theo màn · toà · tầng · lượt thành câu đố cho bộ sinh.
    /// File chỉ tả khách, chất và cơ chế bằng chữ, không có số ống: ống suy ra từ cơ chế, thêm một ống L bấm xoay cho mỗi khách.
    /// Khách chưa có trong CustomerLibrary được thay bằng khách khác cần đúng chất đó.
    /// </summary>
    public sealed class GddTable
    {
        public const string Sheet = "Tình huống 40 màn v13";
        const int ColLevel = 0, ColPlace = 1, ColCustomer = 2, ColLiquid = 5, ColMechanics = 14;

        public readonly List<GddStageRow> Stages = new List<GddStageRow>();
        /// <summary>Tầng chưa đọc được (chất hoặc cơ chế chưa có trong bảng này): "L8_B1_F1_T1: lý do".</summary>
        public readonly List<string> Skipped = new List<string>();

        sealed class Floor
        {
            public GddStageRow row;
            public string mechanics;
            public readonly List<string> names = new List<string>();
            public readonly List<string[]> recipes = new List<string[]>();
            public int mid;
        }

        public static GddTable Load(string xlsxPath)
        {
            var floors = new List<Floor>();
            foreach (var r in XlsxReader.ReadSheet(xlsxPath, Sheet))
            {
                // "Xuất hiện 1 lần:\nC1·T2·L1 khung trên"; không có L = một lượt
                var at = Regex.Match(S(r, ColPlace), @"C(\d+)·T(\d+)(?:·L(\d+))?");
                if (!at.Success || !double.TryParse(S(r, ColLevel), NumberStyles.Float, CultureInfo.InvariantCulture, out double level)) continue;
                var row = new GddStageRow
                {
                    level = (int)level, building = int.Parse(at.Groups[1].Value), floor = int.Parse(at.Groups[2].Value),
                    turn = at.Groups[3].Success ? int.Parse(at.Groups[3].Value) : 1,
                };
                var f = floors.Find(x => x.row.Key == row.Key);
                if (f == null) floors.Add(f = new Floor { row = row, mechanics = S(r, ColMechanics) });
                f.names.Add(S(r, ColCustomer).Trim());
                f.recipes.Add(Array.ConvertAll(S(r, ColLiquid).Trim().Split('\n'), LiquidOf));
                if (S(r, ColPlace).Contains("giữa tầng")) f.mid++;
            }
            var t = new GddTable();
            foreach (var f in floors)
            {
                foreach (var o in floors)
                    if (o.row.level == f.row.level && o.row.building == f.row.building) f.row.floorCount = Math.Max(f.row.floorCount, o.row.floor);
                string why = Fill(f);
                if (why.Length > 0) { t.Skipped.Add(f.row.Key + ": " + why); continue; }
                f.row.order = t.Stages.Count;
                t.Stages.Add(f.row);
            }
            return t;
        }

        /// <summary>"Gas (lửa) — Bình gas trong suốt" → gas. Chất bộ sinh chưa có → "".</summary>
        static string LiquidOf(string cell)
        {
            if (cell.StartsWith("Nước —", StringComparison.Ordinal)) return ElementIds.Water;
            if (cell.StartsWith("Gas (lửa) —", StringComparison.Ordinal)) return ElementIds.Gas;
            if (cell.StartsWith("Xăng/dầu —", StringComparison.Ordinal)) return ElementIds.Xang;
            if (cell.StartsWith("Xà bông —", StringComparison.Ordinal)) return ElementIds.Soap;
            return "";
        }

        /// <summary>Điền khách, nguồn, ống của một tầng. Trả về lý do nếu bộ sinh chưa làm được tầng này.</summary>
        static string Fill(Floor f)
        {
            var r = f.row;
            string[] lq = { ElementIds.Water, ElementIds.Gas, ElementIds.Xang, ElementIds.Soap };
            var need = new int[4];
            var used = new List<string>();
            for (int i = 0; i < f.names.Count; i++)
            {
                var recipe = f.recipes[i];
                foreach (string l in recipe)
                {
                    if (l.Length == 0) return "chất chưa có của khách " + f.names[i];
                    need[Array.IndexOf(lq, l)]++;
                }
                var c = CustomerTable.Find(f.names[i]);
                if (c == null || !SameRecipe(c.recipe, recipe) || used.Contains(c.name))
                    c = Array.Find(CustomerTable.All, x => SameRecipe(x.recipe, recipe) && !used.Contains(x.name));
                if (c == null) return "không có khách nào cần đúng chất như " + f.names[i];
                used.Add(c.name);
                if (recipe.Length > 1) r.mix++;
            }
            r.situation = string.Join(", ", f.names);
            r.customersText = string.Join("·", used);
            r.customers = used.Count;
            r.midCustomers = f.mid;
            r.needWater = need[0]; r.needGas = need[1]; r.needXang = need[2]; r.needSoap = need[3];
            var src = Array.ConvertAll(need, n => Math.Min(n, 1));

            bool midTank = false, spareBranch = false;
            var pipes = new List<string>();
            foreach (string m in f.mechanics.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries))
                switch (m.Trim())
                {
                    case "1 nguồn chia 2 khách":
                    case "pha 2 chất ở khớp chữ T":
                    case "3 khách":
                    case "khách giữa tầng (cắm thẳng vào đồ vật)": break;   // đã có trong danh sách khách
                    case "bình đặt giữa tầng": midTank = true; break;
                    case "bồn 2 vòi": r.tub2 = 1; break;
                    case "nhánh thừa phải bịt": spareBranch = true; break;
                    case "van khoá": r.corner = r.locked = 1; break;
                    case "bình mồi đang rỉ": r.corner = r.decoy = 1; break;
                    case "ống cắm nhầm sẵn": r.preplugged = r.wrongPreplugged = 1; break;
                    case "khớp mồi": pipes.Add("I~"); break;
                    default: return "cơ chế chưa có: " + m;
                }
            if (r.locked + r.decoy > 1) return "cần 2 bình góc";

            // chất ngoài nước ở bình góc nếu GDD không nói "bình đặt giữa tầng"
            int tanks = src[1] + src[2] + src[3];
            if (tanks > 0 && !midTank) r.corner = 1;
            if (r.locked > 0 && tanks == 0) return "van khoá nhưng không có bình";
            r.midTanks = r.corner > 0 && r.decoy == 0 ? tanks - 1 : tanks;
            if (r.decoy > 0)
            {
                int spare = Array.FindIndex(src, 1, n => n == 0);
                if (spare < 0) return "không còn chất cho bình mồi";
                src[spare] = 1;
            }
            r.srcWater = src[0]; r.srcGas = src[1]; r.srcXang = src[2]; r.srcSoap = src[3];

            // chữ T: mỗi chỗ pha một cái, mỗi khách thứ hai trên cùng một nguồn một cái (bồn 2 vòi bớt một), thêm một cho nhánh thừa
            int tees = r.mix + (spareBranch ? 1 : 0);
            for (int l = 0; l < 4; l++)
            {
                int alone = f.recipes.FindAll(x => x.Length == 1 && x[0] == lq[l]).Count;
                tees += Math.Max(0, alone - (l == 0 && r.tub2 > 0 ? 2 : 1));
            }
            for (int i = 0; i < tees; i++) pipes.Add("T");

            // câu đầu tiên của game: trong hình mọi ống đã cắm sẵn, chỉ còn một đầu phải kéo
            bool first = r.level == 1 && r.turn == 1;
            if (first) { pipes.Add("L"); r.preplugged = 1; }
            else for (int i = 0; i < r.customers; i++) { pipes.Add("L*"); r.stepRotate++; }
            r.pipes = string.Join(" ", pipes);
            return "";
        }

        static bool SameRecipe(string[] a, string[] b) => a.Length == b.Length && Array.TrueForAll(a, x => Array.IndexOf(b, x) >= 0);

        static string S(string[] r, int i) => i < r.Length && r[i] != null ? r[i] : "";
    }
}
