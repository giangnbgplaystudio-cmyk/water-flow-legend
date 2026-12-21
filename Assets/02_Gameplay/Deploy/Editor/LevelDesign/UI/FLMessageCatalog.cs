using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>A validator message rendered for the GD (UX spec §5). Code + raw text only in <see cref="details"/> ("Chi tiết").</summary>
    public sealed class FLFriendlyMessage
    {
        public FLSeverity severity;
        public string title, fix;
        /// <summary>Buttons in order; "Tới chỗ lỗi" first when the message has a piece or a position. Null run = not offered.</summary>
        public List<(string label, Action run)> actions = new List<(string label, Action run)>();
        public FLValidationMessage raw;
        /// <summary>Catalog key ("W080:missing_shower" or "W054").</summary>
        public string key;
        /// <summary>Action ids of the catalog entry (FLFixActions.*), incl. ones that could not be offered here.</summary>
        public string[] actionIds = Array.Empty<string>();
        /// <summary>Not a row: shown in the summary line (I032).</summary>
        public bool summaryOnly;
        /// <summary>Only with "Hiện dữ liệu kỹ thuật" (I091).</summary>
        public bool technicalOnly;
        /// <summary>"Mã: W054 · Mảnh: Pipe_1x2_00 (1) [p2_101] đầu 1 · Khác: ... · Văn bản gốc: ..." for "▸ Chi tiết".</summary>
        public string details;
    }

    /// <summary>One catalog row. Title / fix are templates: {piece} {end} {End} {pieceFull} {other} {otherEnd} {otherFull}
    /// {gap} {name} {k} {tech} {n} {m} {raw} (see FLMessageCatalog.Fill).</summary>
    public sealed class FLMessageEntry
    {
        public string code, kind, title, fix;
        public string[] actions;
        public bool summaryOnly, technicalOnly;
        public string Key => string.IsNullOrEmpty(kind) ? code : code + ":" + kind;
    }

    /// <summary>
    /// Validator message catalog (UX spec §5): one entry per code / kind of FLLevelValidator, with the plain Vietnamese title,
    /// the "Cách sửa" text and the fix-action ids. Owner S4.
    /// Rule: a new validator code or kind (S6) needs an entry here in the same change; <see cref="MissingKeys()"/> fails otherwise
    /// (editor test FLMessageCatalogTests).
    /// Wording rules: glossary terms only (FLGlossary), names through FLFriendlyNames, no banned word (FLGlossary.FindBanned),
    /// every title says WHAT is wrong in the GD's words, every fix says WHAT TO DO (a button name when there is one).
    /// </summary>
    public static class FLMessageCatalog
    {
        static FLMessageEntry E(string code, string kind, string title, string fix, params string[] actions) =>
            new FLMessageEntry { code = code, kind = kind ?? "", title = title, fix = fix, actions = actions ?? Array.Empty<string>() };

        const string Frame = FLFixActions.Frame;

        static readonly FLMessageEntry[] _entries =
        {
            // ---------------- data checks (E001-E003)
            E("E001", "", "Mảnh {tech} bị hỏng: loại mảnh này không còn trong Bảng mảnh.",
                "Bấm Xoá mảnh hỏng rồi đặt lại mảnh từ Bảng mảnh. Nếu nhiều mảnh cùng bị thì báo lập trình.", Frame, FLFixActions.DeleteBroken),
            E("E002", FLLevelValidator.KindDupUid, "Dữ liệu tầng bị trùng mã mảnh ({piece}).",
                "Bấm Sửa giúp. Nếu vẫn còn lỗi thì báo lập trình.", FLFixActions.RepairUids),
            E("E002", FLLevelValidator.KindOrderMismatch, "Danh sách thứ tự ống bị lệch so với các mảnh trong tầng.",
                "Bấm Sửa giúp.", FLFixActions.SyncOrders),
            E("E002", "", "Dữ liệu tầng bị lệch.", "Bấm Sửa giúp. Nếu vẫn còn lỗi thì báo lập trình.", FLFixActions.SyncOrders),
            E("E003", FLLevelValidator.KindRefFinal, "Ống đích trỏ tới một mảnh không còn nữa.",
                "Bấm Sửa giúp để bỏ chỗ trỏ hỏng, rồi chọn lại ống đích: bấm Chọn ống đích rồi bấm vào ống cuối đường nước.", FLFixActions.CleanRefs, FLFixActions.PickFinal),
            E("E003", FLLevelValidator.KindRefCamera, "Khung màn hình \"theo 2 điểm\" bị mất điểm.",
                "Bấm Sửa giúp để bỏ điểm đã mất, rồi bấm Tạo 2 điểm khung và kéo 2 điểm hồng tới góc khung.", FLFixActions.CleanRefs, FLFixActions.MakeBounds),
            E("E003", FLLevelValidator.KindRefTutorial, "Chữ hướng dẫn trỏ tới một điểm không còn nữa.",
                "Bấm Bỏ chữ hướng dẫn, rồi bật lại \"Hiện chữ hướng dẫn\" trong Thiết lập tầng nếu cần.", FLFixActions.ClearTutorial),
            E("E003", FLLevelValidator.KindRefOverride, "Một mảnh lấy từ bản gốc có chỉnh riêng bị hỏng.",
                "Báo lập trình.", Frame),
            E("E003", FLLevelValidator.KindBuildFailed, "Không kiểm tra được tầng này (lỗi khi dựng thử).",
                FLGlossary.ReportToProgrammer, FLFixActions.OpenConsole),
            E("E003", FLLevelValidator.KindRefSegment, "Không mở được tầng này: dữ liệu tầng bị hỏng.",
                FLGlossary.ReportToProgrammer, FLFixActions.OpenConsole),
            E("E003", FLLevelValidator.KindDataOther, "Dữ liệu tầng bị hỏng nên không kiểm tra được.",
                FLGlossary.ReportToProgrammer, FLFixActions.OpenConsole),
            E("E003", "", "Dữ liệu tầng bị hỏng nên không kiểm tra được.", FLGlossary.ReportToProgrammer, FLFixActions.OpenConsole),

            // ---------------- camera (E090)
            E("E090", "", "Khung màn hình \"theo 2 điểm\" chưa có đủ 2 điểm.",
                "Bấm Tạo 2 điểm khung rồi kéo 2 điểm hồng tới góc khung.", FLFixActions.MakeBounds),

            // ---------------- scene pieces (W080, W082, I083, I091)
            E("W080", FLLevelValidator.KindMissingShower, "Tầng chưa có Vòi sen.",
                "Bấm Đặt giúp: vòi sen được đặt dưới đầu ra của ống đích (cần chọn ống đích trước).", FLFixActions.PlaceShower),
            E("W080", FLLevelValidator.KindMissingRoom, "Tầng chưa có Phòng tắm.",
                "Bấm Đặt giúp: phòng tắm được đặt cùng vòi sen, dưới đầu ra của ống đích (cần chọn ống đích trước).", FLFixActions.PlaceShower),
            E("W080", FLLevelValidator.KindMissingFloor, "Tầng chưa có Sàn.",
                "Đặt \"Sàn tầng hầm\" từ nhóm Trang trí của Bảng mảnh.", FLFixActions.ShowMe + ":Floor_Basement"),
            E("W080", "", "Tầng còn thiếu một mảnh cảnh (vòi sen, phòng tắm hoặc sàn).",
                "Đặt mảnh còn thiếu từ Bảng mảnh.", FLFixActions.PlaceShower),
            E("W082", FLLevelValidator.KindMissingPlumber, "Tầng chưa có Thợ sửa ống.",
                "Đặt \"Thợ sửa ống\" từ nhóm \"Phòng & nhân vật\" của Bảng mảnh.", FLFixActions.ShowMe + ":PlumberSpawnPoint"),
            E("W082", FLLevelValidator.KindMissingGirl, "Tầng chưa có Cô gái.",
                "Bấm Đặt giúp: cô gái được đưa vào đứng trong Phòng tắm.", FLFixActions.PlaceGirl),
            E("W082", "", "Tầng còn thiếu nhân vật.",
                "Đặt nhân vật từ nhóm \"Phòng & nhân vật\" của Bảng mảnh.", FLFixActions.ShowMe + ":PlumberSpawnPoint"),
            E("I083", "", "Cô gái dùng điểm đặt kiểu cũ của bản gốc.",
                "Không cần sửa ở level gốc. Level mới: dùng mảnh \"Cô gái\".", Frame),
            E("I091", "", "{piece} có {k} chỉnh riêng từ bản gốc.",
                "Bình thường với mảnh chép từ level gốc.", Frame),

            // ---------------- water source / ống đích (E010-E012)
            E("E010", "", "Tầng chưa có Bồn nước. Nước chảy ra từ bồn.",
                "Bấm Chỉ cho tôi, rồi đặt Bồn nước (nhóm \"Nước & đích\") vào Scene.", FLFixActions.ShowMe + ":Tank_Water"),
            E("E011", "", "Chưa chọn Ống đích: ống mà khi đầy nước là thắng.",
                "Bấm Chọn ống đích rồi bấm vào ống cuối đường nước (hoặc chọn ống đó và bấm " + FLEditorColors.GlyphTarget + " Đặt làm ống đích).", FLFixActions.PickFinal),
            E("E012", "", "Ống đích đang là một ống mềm. Ống đích phải là ống cứng.",
                "Bấm Chọn ống đích rồi bấm vào ống cứng ở cuối đường nước.", Frame, FLFixActions.PickFinal),

            // ---------------- ống mềm (E020, W021)
            E("E020", "", "{piece} chưa gắn vào ống nào: gốc của nó phải chạm một đầu ống cứng.",
                "Kéo ống mềm tới đầu ống cứng tới khi thấy đường xanh \"sẽ nối\", rồi thả.", Frame),
            E("W021", "", "{piece} bị lệch hướng so với đầu ống nó gắn vào.",
                "Bấm Bắt dính lại, hoặc kéo ống mềm ra rồi thả lại vào đầu ống để nó tự xoay đúng.", Frame, FLFixActions.Resnap),

            // ---------------- cách giải (E030, E031, I032, I033, W034)
            E("E030", "", "Không có cách nào đưa nước tới Ống đích.",
                "Bấm Hiện vùng với tới: mỗi ống mềm cần với tới một đầu cắm xanh lá trên đường nước. Dời đầu cắm vào vùng, tăng Tầm kéo hoặc thêm ống.", FLFixActions.ShowReach),
            E("E031", "", "Tầng tự thắng ngay, người chơi không cần làm gì (nước chảy thẳng tới ống đích).",
                "Ngắt đường ống cứng giữa bồn nước và ống đích để người chơi phải dùng ống mềm.", Frame),
            E("I032", "", "Giải được {n} cách · cần {m} ống mềm", "", FLFixActions.ShowSolution),
            E("I033", "", "{piece} không dùng trong cách giải nào (thừa).",
                "Có thể xoá, hoặc giữ lại làm bẫy cho người chơi.", Frame),
            E("W034", "", "Có quá nhiều cách nối nên máy chưa thử hết: số cách giải có thể chưa đúng.",
                "Bớt ống mềm, hoặc bớt đầu cắm trong vùng với tới."),

            // ---------------- vùng với tới (W040, I041, W042)
            E("W040", "", "{piece} không với tới đầu cắm nào.",
                "Kéo vòng xanh ngọc để tăng Tầm kéo, hoặc dời ống mềm / đầu cắm lại gần nhau.", Frame, FLFixActions.ShowReach),
            E("I041", "", "{piece} chỉ vừa đủ với tới {otherFull}.",
                "Người chơi có thể khó cắm. Dời lại gần thêm một chút nếu muốn dễ hơn.", Frame),
            E("W042", "", "Để cắm {piece}, người chơi phải kéo ngón tay ra ngoài màn hình.",
                "Dời đầu cắm hoặc ống mềm vào trong khung màn hình (khung trắng).", Frame),

            // ---------------- đầu ống và khớp nối (W050-W054)
            E("W050", "", "{piece} có {end} bị hở trong màn hình: nước sẽ phun ra ở đây.",
                "Nối thêm ống vào đầu này, hoặc để một ống mềm với tới nó.", Frame),
            E("I051", "", "{piece} có {end} hở nhưng nằm ngoài màn hình (thường là trang trí).",
                "Không cần sửa nếu cố ý.", Frame),
            E("W052", "", "Khớp nối giữa {piece} và {other} có khe {gap} (chuẩn 0.33, nên trong khoảng 0.1 – 0.45).",
                "Bấm Bắt dính lại, hoặc kéo một mảnh ra rồi thả lại.", Frame, FLFixActions.Resnap),
            E("W053", "", "{End} của {piece} chạm tới 2 đầu ống khác cùng lúc: game có thể nối nhầm.",
                "Dời các mảnh để mỗi đầu ống chỉ chạm đúng một đầu khác.", Frame),
            E("W054", "", "{pieceFull} và {otherFull} sát nhau nhưng KHÔNG nối (khe {gap}, cần dưới 0.5).",
                "Bấm Bắt dính lại, hoặc kéo một mảnh lại gần tới khi thấy \"sẽ nối\".", Frame, FLFixActions.Resnap),

            // ---------------- chỗ đặt mảnh (W060, W061)
            E("W060", "", "{piece} chồng lên {other}.", "Dời một mảnh ra chỗ khác.", Frame),
            E("W061", "", "{piece} nằm ngoài màn hình (người chơi không thấy).", "Không cần sửa nếu là trang trí.", Frame),

            // ---------------- level / vòi sen (W070, I081)
            E("W070", "", "Hai tầng cùng tên \"{name}\".", "Bấm Đổi tên tự động, hoặc đổi tên một tầng.", FLFixActions.RenameAuto),
            E("I081", "", "Vòi sen chưa nằm dưới đầu ra của Ống đích.", "Bấm Đặt giúp: vòi sen và phòng tắm dời tới dưới đầu ra.", Frame, FLFixActions.PlaceShower),
        };

        static Dictionary<string, FLMessageEntry> _byKey;
        static Dictionary<string, FLMessageEntry> ByKey
        {
            get
            {
                if (_byKey != null) return _byKey;
                _byKey = new Dictionary<string, FLMessageEntry>();
                foreach (var e in _entries)
                {
                    if (e.code == "I032") e.summaryOnly = true;
                    if (e.code == "I091") e.technicalOnly = true;
                    _byKey[e.Key] = e;
                }
                return _byKey;
            }
        }

        public static IReadOnlyList<FLMessageEntry> Entries => _entries;

        public static string Key(FLValidationMessage m) => m == null ? "" : string.IsNullOrEmpty(m.kind) ? m.code : m.code + ":" + m.kind;

        /// <summary>Exact "code:kind", else the code alone, else null.</summary>
        public static FLMessageEntry Find(string code, string kind)
        {
            if (string.IsNullOrEmpty(code)) return null;
            if (!string.IsNullOrEmpty(kind) && ByKey.TryGetValue(code + ":" + kind, out var e)) return e;
            return ByKey.TryGetValue(code, out e) ? e : null;
        }

        /// <summary>Friendly rendering of a message of tầng <paramref name="seg"/>. Fix buttons are only offered when
        /// <paramref name="seg"/> is the open tầng (FLLevelEditSession.Segment); "Mở Console" always. "Tới chỗ lỗi" is added
        /// first for every message with a piece or a position (acceptance A4), even when the entry does not list it.</summary>
        public static FLFriendlyMessage Describe(FLSegmentData seg, FLValidationMessage m)
        {
            var f = new FLFriendlyMessage { raw = m, severity = m != null ? m.severity : FLSeverity.Info, key = Key(m) };
            if (m == null) { f.title = ""; f.fix = ""; return f; }
            var e = Find(m.code, m.kind);
            string[] ids;
            if (e == null)
            {
                f.title = m.text;
                f.fix = FLGlossary.ReportToProgrammer;
                ids = new[] { Frame };
            }
            else
            {
                f.title = Fill(e.title, seg, m);
                f.fix = Fill(e.fix, seg, m);
                ids = e.actions;
                f.summaryOnly = e.summaryOnly;
                f.technicalOnly = e.technicalOnly;
            }
            bool locatable = !string.IsNullOrEmpty(m.pieceUid) || m.hasPosition;
            if (locatable && Array.IndexOf(ids, Frame) < 0)
            {
                var l = new List<string> { Frame };
                l.AddRange(ids);
                ids = l.ToArray();
            }
            f.actionIds = ids;
            foreach (var id in f.actionIds)
            {
                var run = FLFixActions.Create(id, seg, m);
                if (run != null) f.actions.Add((FLFixActions.Label(id), run));
            }
            f.details = Details(seg, m);
            return f;
        }

        /// <summary>Title only (FLLevelTestRunner describe callback, whole-level summary).</summary>
        public static string Title(FLSegmentData seg, FLValidationMessage m)
        {
            if (m == null) return "";
            var e = Find(m.code, m.kind);
            return e != null ? Fill(e.title, seg, m) : m.text;
        }

        /// <summary>"Cách sửa" text only.</summary>
        public static string Fix(FLSegmentData seg, FLValidationMessage m)
        {
            if (m == null) return "";
            var e = Find(m.code, m.kind);
            return e != null ? Fill(e.fix, seg, m) : FLGlossary.ReportToProgrammer;
        }

        static readonly Regex Num = new Regex(@"-?\d+(?:\.\d+)?", RegexOptions.Compiled);

        static string Fill(string t, FLSegmentData seg, FLValidationMessage m)
        {
            if (string.IsNullOrEmpty(t) || t.IndexOf('{') < 0) return t;
            string P(string key, Func<string> v) => t.Contains(key) ? v() : null;
            var nums = Num.Matches(m.text ?? "");
            string NumAt(int i) => i < nums.Count ? nums[i].Value : "?";
            var map = new Dictionary<string, string>
            {
                { "{pieceFull}", P("{pieceFull}", () => FLFriendlyNames.PieceEnd(seg, m.pieceUid, m.portIndex)) },
                { "{otherFull}", P("{otherFull}", () => FLFriendlyNames.PieceEnd(seg, m.otherPieceUid, m.otherPortIndex)) },
                { "{otherEnd}", P("{otherEnd}", () => FLFriendlyNames.End(seg, m.otherPieceUid, m.otherPortIndex)) },
                { "{piece}", P("{piece}", () => FLFriendlyNames.Piece(seg, m.pieceUid)) },
                { "{end}", P("{end}", () => FLFriendlyNames.End(seg, m.pieceUid, m.portIndex)) },
                { "{End}", P("{End}", () => Cap(FLFriendlyNames.End(seg, m.pieceUid, m.portIndex))) },
                { "{other}", P("{other}", () => FLFriendlyNames.Piece(seg, m.otherPieceUid)) },
                // W052 "Khe nối 0.47 sát ...", W054 "... (khe 0.62)": the first number of the raw text is the gap
                { "{gap}", P("{gap}", () => NumAt(0)) },
                // I032 "Giải được: n cách, cần tối thiểu m ống mềm." (n = minimalSolutionCount, m = minHosesNeeded)
                { "{n}", P("{n}", () => NumAt(0)) },
                { "{m}", P("{m}", () => NumAt(1)) },
                { "{k}", P("{k}", () => { var p = seg?.Find(m.pieceUid); return p?.overrides != null ? p.overrides.Count.ToString(CultureInfo.InvariantCulture) : NumAt(0); }) },
                { "{tech}", P("{tech}", () => { var p = seg?.Find(m.pieceUid); return p != null && !string.IsNullOrEmpty(p.nodeName) ? "\"" + p.nodeName + "\"" : ""; }) },
                { "{name}", P("{name}", () => { const string pre = "Tên đoạn trùng: "; var s = m.text ?? ""; return s.StartsWith(pre) ? s.Substring(pre.Length).TrimEnd('.') : s; }) },
                { "{raw}", P("{raw}", () => m.text) },
            };
            foreach (var kv in map) if (kv.Value != null) t = t.Replace(kv.Key, kv.Value);
            return t.Replace("  ", " ");
        }

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

        static string Details(FLSegmentData seg, FLValidationMessage m)
        {
            string Piece(string uid, int port)
            {
                var p = seg?.Find(uid);
                string n = p != null ? p.nodeName : uid;
                return $"{n} [{uid}]" + (port >= 0 ? " đầu " + port : "");
            }
            var parts = new List<string> { "Mã: " + m.code + (string.IsNullOrEmpty(m.kind) ? "" : " (" + m.kind + ")") };
            if (!string.IsNullOrEmpty(m.pieceUid)) parts.Add("Mảnh: " + Piece(m.pieceUid, m.portIndex));
            if (!string.IsNullOrEmpty(m.otherPieceUid)) parts.Add("Khác: " + Piece(m.otherPieceUid, m.otherPortIndex));
            if (m.hasPosition) parts.Add("Vị trí: " + m.position.x.ToString("0.##", CultureInfo.InvariantCulture) + ", " + m.position.y.ToString("0.##", CultureInfo.InvariantCulture));
            parts.Add("Văn bản gốc: " + m.text);
            return string.Join(" · ", parts);
        }

        // ------------------------------------------------------------------ completeness check (acceptance A3)

        /// <summary>kind -> code of every FLLevelValidator.Kind* constant.</summary>
        public static readonly Dictionary<string, string> KindCodes = new Dictionary<string, string>
        {
            { FLLevelValidator.KindRefSegment, "E003" }, { FLLevelValidator.KindBuildFailed, "E003" }, { FLLevelValidator.KindDataOther, "E003" },
            { FLLevelValidator.KindRefFinal, "E003" }, { FLLevelValidator.KindRefCamera, "E003" }, { FLLevelValidator.KindRefTutorial, "E003" },
            { FLLevelValidator.KindRefOverride, "E003" }, { FLLevelValidator.KindDupUid, "E002" }, { FLLevelValidator.KindOrderMismatch, "E002" },
            { FLLevelValidator.KindMissingShower, "W080" }, { FLLevelValidator.KindMissingRoom, "W080" }, { FLLevelValidator.KindMissingFloor, "W080" },
            { FLLevelValidator.KindMissingPlumber, "W082" }, { FLLevelValidator.KindMissingGirl, "W082" },
        };

        public const string ValidatorPath = "Assets/02_Gameplay/Deploy/Editor/LevelDesign/FLLevelValidator.cs";
        static readonly Regex MsgCode = new Regex(@"Msg\([^;]*?FLSeverity\.\w+\s*,\s*""([EWI]\d{3})""", RegexOptions.Compiled);

        /// <summary>Keys the catalog lacks: every code used in a Msg( call of the validator source, every Kind* constant of
        /// FLLevelValidator (as code:kind), and every Kind constant missing from KindCodes. Empty = complete.</summary>
        public static List<string> MissingKeys(string validatorSource)
        {
            var missing = new List<string>();
            foreach (Match mm in MsgCode.Matches(validatorSource ?? ""))
            {
                string code = mm.Groups[1].Value;
                if (!ByKey.ContainsKey(code) && !missing.Contains(code)) missing.Add(code);
            }
            foreach (var fi in typeof(FLLevelValidator).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (!fi.IsLiteral || !fi.Name.StartsWith("Kind") || fi.FieldType != typeof(string)) continue;
                string kind = (string)fi.GetRawConstantValue();
                if (!KindCodes.TryGetValue(kind, out var code)) { missing.Add("?:" + kind + " (KindCodes)"); continue; }
                if (!ByKey.ContainsKey(code + ":" + kind)) missing.Add(code + ":" + kind);
            }
            return missing;
        }

        public static List<string> MissingKeys()
        {
            string full = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", ValidatorPath);
            return MissingKeys(File.Exists(full) ? File.ReadAllText(full) : "");
        }

        [MenuItem("FlowLegend/Level Editor/Nâng cao/Kiểm tra danh mục thông báo (lập trình)", false, 205)]
        static void CheckMenu()
        {
            var miss = MissingKeys();
            if (miss.Count == 0) Debug.Log($"[FLMessageCatalog] OK: {_entries.Length} entries cover every validator code and kind.");
            else Debug.LogError("[FLMessageCatalog] missing entries: " + string.Join(", ", miss));
        }
    }

    /// <summary>
    /// Fix actions of the catalog (ids are frozen; labels / bodies owned by S4). Create returns null when the action cannot run
    /// here (tầng not open, nothing to frame, no ống đích...), so the button is simply not shown. Every data fix is one
    /// Mutate (one Undo step) followed by a toast with FLGlossary.UndoHint. Actions that edit (or start editing) are blocked
    /// while the open level is a locked template (FLLevelEditSession.GuardLocked, acceptance A7).
    /// </summary>
    public static class FLFixActions
    {
        public const string Frame = "frame", DeleteBroken = "delete_broken", RepairUids = "repair_uids", SyncOrders = "sync_orders",
                            PickFinal = "pick_final", MakeBounds = "make_bounds", ClearTutorial = "clear_tutorial", OpenConsole = "open_console",
                            ShowMe = "show_me", ShowReach = "show_reach", ShowSolution = "show_solution", Resnap = "resnap",
                            RenameAuto = "rename_auto", PlaceShower = "place_shower", PlaceGirl = "place_girl",
                            CleanRefs = "clean_refs";   // integration addition: E003 dead references -> FLLevelEdit.CleanDeadRefs

        /// <summary>Every base id (editor test: labels are GD text).</summary>
        public static readonly string[] All =
            { Frame, DeleteBroken, RepairUids, SyncOrders, PickFinal, MakeBounds, ClearTutorial, OpenConsole, ShowMe, ShowReach, ShowSolution, Resnap, RenameAuto, PlaceShower, PlaceGirl, CleanRefs };

        /// <summary>Base id of "show_me:Tank_Water" etc.</summary>
        public static string BaseId(string id) { int k = id?.IndexOf(':') ?? -1; return k >= 0 ? id.Substring(0, k) : id; }
        public static string Arg(string id) { int k = id?.IndexOf(':') ?? -1; return k >= 0 ? id.Substring(k + 1) : ""; }

        public static string Label(string id)
        {
            switch (BaseId(id))
            {
                case Frame: return FLGlossary.GoToProblem;
                case DeleteBroken: return "Xoá mảnh hỏng";
                case RepairUids: case SyncOrders: case CleanRefs: return "Sửa giúp";
                case PickFinal: return FLEditorColors.GlyphTarget + " Chọn ống đích";
                case MakeBounds: return "Tạo 2 điểm khung";
                case ClearTutorial: return "Bỏ chữ hướng dẫn";
                case OpenConsole: return "Mở Console";
                case ShowMe: return "Chỉ cho tôi";
                case ShowReach: return "Hiện vùng với tới";
                case ShowSolution: return "Xem cách giải";
                case Resnap: return "Bắt dính lại";
                case RenameAuto: return "Đổi tên tự động";
                case PlaceShower: case PlaceGirl: return "Đặt giúp";
                default: return id;
            }
        }

        /// <summary>True for actions that only look (no data change, no edit mode): allowed on a locked template.</summary>
        public static bool IsReadOnly(string id)
        {
            string b = BaseId(id);
            return b == Frame || b == OpenConsole || b == ShowReach || b == ShowSolution;
        }

        /// <summary>One Undo step + toast. <paramref name="op"/> returns false when nothing could be done: the toast then says
        /// <paramref name="nothing"/> instead (no "Ctrl+Z" hint).</summary>
        static void Fix(string undo, Func<FLSegmentData, bool> op, string done, string nothing)
        {
            bool ok = false;
            FLLevelEditSession.Mutate(undo, s => ok = op(s));
            if (ok) FLLevelEditorUtil.Toast(done + " · " + FLGlossary.UndoHint);
            else if (!string.IsNullOrEmpty(nothing)) FLLevelEditorUtil.Toast(nothing);
        }

        static Action Guarded(Action a) => a == null ? null : () => { if (!FLLevelEditSession.GuardLocked()) a(); };

        public static Action Create(string id, FLSegmentData seg, FLValidationMessage m)
        {
            var a = CreateRaw(id, seg, m);
            return IsReadOnly(id) ? a : Guarded(a);
        }

        static Action CreateRaw(string id, FLSegmentData seg, FLValidationMessage m)
        {
            string b = BaseId(id);
            if (b == OpenConsole) return () => EditorApplication.ExecuteMenuItem("Window/General/Console");
            bool open = seg != null && FLLevelEditSession.IsOpen && FLLevelEditSession.Segment == seg;
            if (!open || m == null) return null;
            var lib = FLLevelEditSession.Library;
            string uid = m.pieceUid;
            switch (b)
            {
                case Frame:
                    if (string.IsNullOrEmpty(uid) && !m.hasPosition) return null;
                    return () => FLLevelEditorUtil.FrameMessage(m);
                case DeleteBroken:
                    if (string.IsNullOrEmpty(uid)) return null;
                    return () => Fix("Xoá mảnh hỏng", s => { bool had = s.Find(uid) != null; FLLevelEdit.RemovePiece(s, uid); return had; },
                        "Đã xoá mảnh hỏng", "Mảnh hỏng đã không còn trong tầng.");
                case RepairUids:
                    return () => Fix("Sửa mã mảnh", s => FLLevelEdit.RepairUids(s) > 0, "Đã sửa dữ liệu tầng", "Không có gì cần sửa. Nếu vẫn còn lỗi thì báo lập trình.");
                case SyncOrders:
                    return () => Fix("Đồng bộ thứ tự ống", s => { FLLevelEdit.SyncOrders(s); return true; }, "Đã sửa thứ tự ống", "");
                case PickFinal:
                    return FLLevelEditTool.BeginPickFinal;
                case MakeBounds:
                    if (!lib) return null;
                    return () => Fix("Tạo 2 điểm khung", s =>
                    {
                        int before = s.cameraBounds.Count;
                        FLLevelEdit.EnsureCameraBoundsMarkers(s, lib);
                        return s.cameraBounds.Count != before || before >= 2;
                    }, "Đã tạo 2 điểm khung: kéo 2 điểm hồng tới góc khung", "Không tạo được điểm khung. " + FLGlossary.ReportToProgrammer);
                case ClearTutorial:
                    return () => Fix("Bỏ chữ hướng dẫn", FLLevelEdit.ClearTutorialText, "Đã bỏ chữ hướng dẫn", "Không còn chữ hướng dẫn nào để bỏ.");
                case CleanRefs:
                    return () => Fix("Sửa chỗ trỏ hỏng", s => FLLevelEdit.CleanDeadRefs(s) > 0, "Đã bỏ các chỗ trỏ tới mảnh không còn",
                        "Không còn chỗ trỏ hỏng nào. Nếu vẫn còn lỗi thì báo lập trình.");
                case ShowMe:
                {
                    string pid = Arg(id);
                    var def = lib ? lib.Get(pid) : null;
                    if (!def) return null;
                    return () => { FLEditorHooks.FlashPaletteItem(pid); FLLevelEditTool.BeginPlacing(def); };
                }
                case ShowReach:
                    return () => { FLLevelGizmos.ShowAllHoseReach = true; SceneView.RepaintAll(); };
                case ShowSolution:
                    return () => { FLLevelGizmos.ShowSolution = true; SceneView.RepaintAll(); };
                case Resnap:
                    if (string.IsNullOrEmpty(uid)) return null;
                    // a joint message (W052 / W054, W021 with its pipe) snaps the pair onto each other; no partner: the piece alone
                    string other = m.otherPieceUid;
                    return () => Fix("Bắt dính lại", s => FLLevelEdit.ResnapJoint(s, uid, other), "Đã bắt dính lại " + FLFriendlyNames.Piece(seg, uid),
                        "Không có đầu ống nào đủ gần để bắt dính. Kéo mảnh lại gần tới khi thấy \"sẽ nối\".");
                case RenameAuto:
                {
                    var level = FLLevelEditSession.Level;
                    int si = m.segmentIndex;
                    if (!level || si < 0 || si >= level.segments.Count) return null;
                    return () =>
                    {
                        string renamed = null;
                        FLLevelEditSession.MutateLevel(level, "Đổi tên tầng", l => renamed = FLLevelEdit.RenameSegmentAuto(l, si));
                        if (renamed != null) FLLevelEditorUtil.Toast($"Đã đổi tên {FLFriendlyNames.Tang(si)} thành \"{renamed}\" · {FLGlossary.UndoHint}");
                        else FLLevelEditorUtil.Toast("Tên tầng này đã không còn trùng.");
                    };
                }
                case PlaceShower:
                {
                    if (!lib || !FinalOutlet(seg, out _, out _)) return null;   // no ống đích yet: the button is not offered
                    return () => Fix("Đặt vòi sen", s => FLLevelEdit.PlaceShowerAuto(s, lib),
                        "Đã đặt vòi sen và phòng tắm dưới đầu ra của ống đích", "Chưa tìm thấy đầu ra của ống đích. Chọn lại ống đích trước.");
                }
                case PlaceGirl:
                    if (!lib) return null;
                    return () => Fix("Đặt cô gái", s => FLLevelEdit.PlaceGirlInRoom(s, lib), "Đã đưa cô gái vào phòng tắm",
                        "Chưa đặt được cô gái: tầng cần có Phòng tắm trước (Đặt giúp vòi sen sẽ đặt cả phòng tắm).");
                default:
                    return null;
            }
        }

        /// <summary>Piece + port of the ống đích's đầu ra: the port that owns the final connector node, else the only free end.
        /// Delegates to the backend (FLLevelEdit.FinalOutlet), so every panel resolves the same đầu ra.</summary>
        public static bool FinalOutlet(FLSegmentData seg, out string uid, out int port)
        {
            try { return FLLevelEdit.FinalOutlet(seg, out uid, out port); }
            catch (Exception e) { FLLevelEditorUtil.LogOnce(e); uid = null; port = -1; return false; }
        }
    }
}
