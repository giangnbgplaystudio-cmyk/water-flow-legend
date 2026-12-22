using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// The GD vocabulary of the Level Editor (UX spec §4.2): every Vietnamese term, enum translation, palette group and piece
    /// hint lives here so the UI, the messages and the guide say the same thing. Owner: S0 (frozen). Other slices READ it;
    /// a new term is requested from the S0 owner (or added at the end of a section with a comment naming the slice).
    /// </summary>
    public static class FLGlossary
    {
        // ------------------------------------------------------------------ terms (§4.2)
        public const string Level = "Level";
        public const string Tang = "Tầng";                         // one screen of a level (code: segment)
        public const string Manh = "Mảnh";                         // any placed piece
        public const string BangManh = "Bảng mảnh";                // palette
        public const string ThuocTinh = "Thuộc tính";              // context inspector
        public const string OngCung = "Ống cứng";                  // rigid pipe
        public const string OngMem = "Ống mềm";                    // hose
        public const string BonNuoc = "Bồn nước";                  // source tank
        public const string OngDich = "Ống đích";                  // final pipe (win when full)
        public const string DauRa = "Đầu ra";                      // free end of the ống đích, pours into the vòi sen
        public const string DauOng = "Đầu ống";                    // any pipe end (code: port)
        public const string DauCam = "Đầu cắm";                    // end with a hose socket (green dot; code: coupler)
        public const string KhopNoi = "Khớp nối";                  // two rigid ends joined (gap < 0.5)
        public const string Khe = "Khe";                           // gap of a joint, standard 0.33
        public const string GocOngMem = "Gốc ống mềm";             // hose root (must touch a pipe end)
        public const string DauKeo = "Đầu kéo";                    // hose free end (player drags it)
        public const string DoDaiLucTha = "Độ dài lúc thả";        // restLength
        public const string TamKeo = "Tầm kéo";                    // maxDragDistance
        public const string GocMoThem = "Góc mở thêm";             // boundAngle
        public const string VungVoiToi = "Vùng với tới";           // reach half-ring
        public const string BatDinh = "Bắt dính";                  // snap
        public const string Luoi = "Lưới";                         // grid
        public const string KhungManHinh = "Khung màn hình";       // camera frames
        public const string DiemDanhDau = "Điểm đánh dấu";         // markers
        public const string NenDangKhoa = "Nền (đang khoá)";       // PickBackdrop off
        public const string ViecCanLam = "Việc cần làm";           // checklist panel
        public const string PhaiSua = "Phải sửa";                  // Error
        public const string NenSua = "Nên sửa";                    // Warning
        public const string DeBiet = "Để biết";                    // Info
        public const string CachGiai = "Cách giải";                // minimal solution
        public const string ChoiThu = "Chơi thử";                  // test (2D build + Play)
        public const string LevelMau = "Level mẫu (khoá)";         // template level
        public const string ChinhRieng = "Chỉnh riêng từ bản gốc"; // overrides (advanced only)
        public const string NangCao = "Nâng cao";
        public const string ChiTiet = "Chi tiết";                  // the only place validator codes may appear
        public const string HienDuLieuKyThuat = "Hiện dữ liệu kỹ thuật";

        // ------------------------------------------------------------------ fixed UI sentences shared by several slices
        public const string UndoHint = "Ctrl+Z để hoàn tác";
        public const string LockedHint = "Level mẫu đang khoá: không sửa được. Bấm \"Tạo bản sao để sửa\" ở cửa sổ Level Editor.";
        public const string LockedShort = "Level mẫu đang khoá";
        public const string TemplateBanner = "Đây là level mẫu. Sửa trực tiếp sẽ làm mất bản gốc.";
        public const string MakeCopy = "Tạo bản sao để sửa";
        public const string UnlockAnyway = "Vẫn mở khoá để sửa";
        public const string BackToEdit = "Quay lại chỉnh sửa";
        public const string OtherSceneOpen = "Scene khác đang mở.";
        public const string NoLibrary = "Không tìm thấy bảng mảnh (Res/Data/FlowLegend/FLPieceLibrary.asset). Báo lập trình.";
        public const string Checking = "Đang kiểm tra...";
        public const string Saved = "Đã lưu";
        public const string Unsaved = "Chưa lưu";
        public const string GoToProblem = "Tới chỗ lỗi";
        public const string HowToFix = "Cách sửa";
        public const string PlayThisTang = "▶ CHƠI THỬ TẦNG NÀY";
        public const string PlayWholeLevel = "▶ CHƠI THỬ CẢ LEVEL";
        public const string ReportToProgrammer = "Báo lập trình, gửi kèm nội dung Console.";

        // ------------------------------------------------------------------ Bảng mảnh (S2 palette; moved here at integration)
        public const string PaletteTitle = "BẢNG MẢNH";
        public const string PaletteSearchPlaceholder = "Tìm mảnh (vd: cong, mềm, sen)...";
        public const string PaletteRecent = "Gần đây";
        public const string PaletteHave = "đã có";
        public const string PaletteFooterIdle = "Bấm một mảnh rồi bấm vào Scene để đặt. Hoặc kéo thả vào Scene.";
        public const string PaletteFooterNoSession = "Bấm \"" + BackToEdit + "\" ở trên để đặt mảnh.";
        public const string PaletteFooterNoLevel = "Chọn một level ở trên để bắt đầu đặt mảnh.";
        public const string PaletteFooterLocked = LockedShort + ": bấm \"" + MakeCopy + "\" ở trên để sửa.";
        public const string PaletteTipBig = "Ảnh to", PaletteTipSmall = "Ảnh nhỏ (xem được nhiều mảnh hơn)";
        public const string PaletteTipDecor = "Tường nền, sàn và phòng tắm đang khoá trong Scene (không bấm chọn được). " +
                                              "Bấm \"Nền đang khoá\" ở dòng trạng thái hoặc chuột phải trong Scene > Mở khoá nền để chọn được.";
        public const string PaletteTipCellAction = "Bấm: đặt bằng chuột (bấm lại hoặc Esc để thôi) · Kéo thả vào Scene.";
        public const string PaletteTipCellHave = "Đã có trong tầng này: bấm để chọn mảnh có sẵn (mỗi tầng chỉ cần 1).";
        public const string PaletteClearSearch = "Xoá ô tìm";
        public static string PaletteFooterPlacing(FLPieceDefinition d) =>
            $"Đang đặt: {PieceName(d)} — bấm vào Scene để đặt · R xoay · giữ Shift để đặt nhiều · Esc / chuột phải để thôi";
        public static string PaletteNoMatch(string s) => $"Không có mảnh nào khớp \"{s}\".";
        public static string PaletteHaveToast(FLPieceDefinition d) => $"{PieceName(d)} đã có trong tầng này: đã chọn mảnh có sẵn.";

        // ------------------------------------------------------------------ Scene tags (S5b gizmos; moved here at integration)
        public const string TagSource = "NGUỒN";
        public const string TagFinal = "ĐÍCH";
        public const string TagWillLink = "sẽ nối";
        public const string TagNotAttached = "chưa gắn";
        public const string TagMarginal = "sát giới hạn";
        public const string TagFrame916 = "Màn 9:16";
        public const string TagFrame9195 = "Màn dài 9:19.5";

        /// <summary>"Đang sửa: Level 3 · Tầng 2/3" (state line, Scene status bar).</summary>
        public static string EditingLine(FLLevelData level, int segIndex) =>
            level ? "ĐANG SỬA: " + FLFriendlyNames.Level(level) + " · " + FLFriendlyNames.Tang(segIndex, level.segments.Count) : "Chưa mở level nào";

        // ------------------------------------------------------------------ severities (buckets)
        public static string Bucket(FLSeverity s) => s == FLSeverity.Error ? PhaiSua : s == FLSeverity.Warning ? NenSua : DeBiet;

        public static string SegStateLabel(FLSegState s)
        {
            switch (s)
            {
                case FLSegState.Ok: return "Không có lỗi";
                case FLSegState.Warn: return "Có việc nên sửa";
                case FLSegState.Error: return "Có lỗi phải sửa";
                default: return "Chưa kiểm tra";
            }
        }

        // ------------------------------------------------------------------ enum translations
        public static string CameraMode(FLLevelSegment.OrthoSizeMode m)
        {
            switch (m)
            {
                case FLLevelSegment.OrthoSizeMode.Vertical: return "Theo chiều cao";
                case FLLevelSegment.OrthoSizeMode.Horizontal: return "Theo chiều rộng";
                case FLLevelSegment.OrthoSizeMode.Bounds: return "Theo 2 điểm";
                default: return m.ToString();
            }
        }

        public static readonly FLLevelSegment.OrthoSizeMode[] CameraModes =
            { FLLevelSegment.OrthoSizeMode.Vertical, FLLevelSegment.OrthoSizeMode.Horizontal, FLLevelSegment.OrthoSizeMode.Bounds };

        public static string Liquid(LiquidType t)
        {
            switch (t)
            {
                case LiquidType.None: return "Không có";
                case LiquidType.Water: return "Nước";
                case LiquidType.Acid: return "Axit";
                case LiquidType.Fire: return "Lửa";
                case LiquidType.Foam: return "Bọt";
                case LiquidType.Petrol: return "Xăng";
                case LiquidType.Waste: return "Nước thải";
                case LiquidType.Money: return "Tiền";
                default: return t.ToString();
            }
        }

        public static string[] LiquidLabels()
        {
            var v = (LiquidType[])Enum.GetValues(typeof(LiquidType));
            var l = new string[v.Length];
            for (int i = 0; i < v.Length; i++) l[i] = Liquid(v[i]);
            return l;
        }

        /// <summary>Plural-free category word ("Ống cứng", "Ống mềm", ...) for counts like "3 ống cứng, 1 ống mềm".</summary>
        public static string CategoryWord(FLPieceCategory c)
        {
            switch (c)
            {
                case FLPieceCategory.StraightPipe:
                case FLPieceCategory.AnglePipe:
                case FLPieceCategory.TPipe: return "ống cứng";
                case FLPieceCategory.Converter: return "trang trí";
                case FLPieceCategory.Source: return "bồn nước";
                case FLPieceCategory.Hose: return "ống mềm";
                case FLPieceCategory.Room: return "phòng tắm";
                case FLPieceCategory.Shower: return "vòi sen";
                case FLPieceCategory.Floor: return "sàn";
                case FLPieceCategory.Backdrop: return "nền";
                case FLPieceCategory.Character: return "nhân vật";
                default: return "điểm đánh dấu";
            }
        }

        // ------------------------------------------------------------------ palette groups (§4.7, UI-side mapping only)
        public sealed class PaletteGroup
        {
            public string title;
            public FLPieceCategory[] categories;
            public PaletteGroup(string t, params FLPieceCategory[] c) { title = t; categories = c; }
            public bool Contains(FLPieceCategory c) => Array.IndexOf(categories, c) >= 0;
        }

        /// <summary>Workflow order. Marker is in no group (managed from the tầng settings).</summary>
        public static readonly PaletteGroup[] PaletteGroups =
        {
            new PaletteGroup("Nước & đích", FLPieceCategory.Source, FLPieceCategory.Hose),
            new PaletteGroup("Ống cứng", FLPieceCategory.StraightPipe, FLPieceCategory.AnglePipe, FLPieceCategory.TPipe),
            new PaletteGroup("Phòng & nhân vật", FLPieceCategory.Room, FLPieceCategory.Shower, FLPieceCategory.Character),
            new PaletteGroup("Trang trí", FLPieceCategory.Backdrop, FLPieceCategory.Floor, FLPieceCategory.Converter),
        };

        /// <summary>Index into PaletteGroups, -1 = hidden (markers).</summary>
        public static int PaletteGroupOf(FLPieceCategory c)
        {
            for (int i = 0; i < PaletteGroups.Length; i++) if (PaletteGroups[i].Contains(c)) return i;
            return -1;
        }

        // ------------------------------------------------------------------ piece names and hints
        /// <summary>GD name of a piece type: displayName without the programmer note in brackets
        /// ("Bồn nước (nguồn)" -> "Bồn nước", "Ống mềm lớn (gắn bồn)" -> "Ống mềm lớn").</summary>
        public static string PieceName(FLPieceDefinition def)
        {
            if (!def) return "Mảnh hỏng";
            if (PieceNames.TryGetValue(def.id ?? "", out var n)) return n;
            string d = string.IsNullOrEmpty(def.displayName) ? def.id : def.displayName;
            int k = d.IndexOf(" (", StringComparison.Ordinal);
            return k > 0 && d.EndsWith(")") ? d.Substring(0, k) : d;
        }

        static readonly Dictionary<string, string> PieceNames = new Dictionary<string, string>
        {
            { "Tank_Water", "Bồn nước" },
            { "CorrugatedHose", "Ống mềm lớn" },
            { "Converter_Key_Vertical", "Ống chìa khoá" },
            { "GirlSpawnPoint", "Cô gái (điểm cũ)" },
            { "CameraBoundsMin", "Điểm khung dưới-trái" },
            { "CameraBoundsMax", "Điểm khung trên-phải" },
            { "TutorialTextRoot", "Chữ hướng dẫn" },
        };

        static readonly Dictionary<string, string> Hints = new Dictionary<string, string>
        {
            { "Tank_Water", "Bồn nước: nước chảy ra từ đây. Mỗi tầng cần 1 bồn." },
            { "CorrugatedHose", "Ống mềm lớn: người chơi kéo đầu kéo cắm vào đầu cắm xanh lá. Gốc phải chạm một đầu ống cứng (thường là miệng bồn)." },
            { "CorrugatedHose_Small", "Ống mềm nhỏ: người chơi kéo đầu ống này cắm vào đầu cắm xanh lá. Gốc phải chạm một đầu ống cứng." },
            { "Pipe_1x1_00", "Ống thẳng 1 ô. Bấm sát đầu ống khác: tự bắt dính." },
            { "Pipe_1x2_00", "Ống thẳng 2 ô. Bấm sát đầu ống khác: tự bắt dính." },
            { "Pipe_1x3_00", "Ống thẳng 3 ô. Bấm sát đầu ống khác: tự bắt dính." },
            { "Pipe_1x5_00", "Ống thẳng 5 ô. Bấm sát đầu ống khác: tự bắt dính." },
            { "Pipe_angle_1x1_00", "Ống cong nhỏ: đổi hướng nước 90°. R để xoay." },
            { "Pipe_angle_2x2_00", "Ống cong lớn: đổi hướng nước 90°. R để xoay." },
            { "Pipe_angle_2x2_01", "Ống cong lệch: đổi hướng và dời sang một bên. R để xoay." },
            { "Pipe_T_1x1x1_00", "Ống chữ T nhỏ: chia nước ra 2 hướng." },
            { "Pipe_T_1x2x1_00", "Ống chữ T lớn: chia nước ra 2 hướng." },
            { "Converter_Key_Vertical", "Ống chìa khoá: chỉ để trang trí." },
            { "Room_Bathroom_Thin", "Phòng tắm: cô gái đứng trong phòng, vòi sen ở trên." },
            { "Shower_00", "Vòi sen: đặt dưới đầu ra của ống đích (có nút đặt tự động)." },
            { "Floor_Basement", "Sàn tầng hầm: nền phía dưới, chỉ để trang trí." },
            { "Background", "Tường nền: phía sau mọi thứ. Mặc định khoá, không bấm chọn được." },
            { "PlumberSpawnPoint", "Thợ sửa ống: chỗ nhân vật thợ xuất hiện." },
            { "GirlTransform", "Cô gái: đặt trong phòng tắm (có nút đưa vào phòng)." },
        };

        /// <summary>One plain hint per piece type (palette tooltip). Falls back to the GD name.</summary>
        public static string PieceHint(string id)
        {
            if (!string.IsNullOrEmpty(id) && Hints.TryGetValue(id, out var h)) return h;
            return "Bấm rồi bấm vào Scene để đặt. Hoặc kéo thả vào Scene.";
        }

        // ------------------------------------------------------------------ banned words (acceptance A10)
        /// <summary>Words that must not appear in GD-facing UI text outside the "Chi tiết", "Nâng cao (lập trình)" and
        /// "Hiện dữ liệu kỹ thuật" areas. Matched as whole words; "Root" and "FL" case-sensitive, the rest case-insensitive.</summary>
        public static readonly string[] BannedWords = { "uid", "cổng", "port", "node", "segment", "đoạn", "ortho", "override", "piece library", "Root", "FL" };

        static readonly Regex CodeRx = new Regex(@"\b[EWI]\d{3}\b", RegexOptions.Compiled);

        /// <summary>Banned words found in <paramref name="text"/> (incl. validator codes such as W054). Empty = clean.</summary>
        public static List<string> FindBanned(string text)
        {
            var hits = new List<string>();
            if (string.IsNullOrEmpty(text)) return hits;
            foreach (var w in BannedWords)
            {
                bool cs = w == "Root" || w == "FL";
                var rx = new Regex(@"(?<![\p{L}\p{N}_])" + Regex.Escape(w) + @"(?![\p{L}\p{N}_])", cs ? RegexOptions.None : RegexOptions.IgnoreCase);
                if (rx.IsMatch(text)) hits.Add(w);
            }
            foreach (Match m in CodeRx.Matches(text)) hits.Add(m.Value);
            return hits;
        }
    }
}
