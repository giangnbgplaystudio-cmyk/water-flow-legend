using System;
using System.Collections.Generic;

namespace WaterFlow.EditorTools
{
    /// <summary>Một level trong bảng thiết kế.</summary>
    public sealed class LevelPlanEntry
    {
        public int number, tier;
        public string name = "", difficulty = "";
        /// <summary>buildings[b][i] = một câu đố, theo thứ tự chơi: "khách, khách | ống | tuỳ chọn".</summary>
        public string[][] buildings = new string[0][];
    }

    /// <summary>
    /// BẢNG THIẾT KẾ LEVEL 1–30. Sửa một dòng rồi chạy menu Water Flow/Generate Levels: vị trí, góc xoay, vòi do bộ sinh tự xếp và tự giải thử.
    /// Khách: tên prefab bỏ cust_ (cake, fishtank, teapot...). Đầu bịt tự thêm cho nhánh thừa, bồn / bình tự thêm theo chất khách cần.
    /// Ống: id trong PipeShapes; * = người chơi bấm xoay được, ~ = ống mồi không dùng tới.
    /// Tuỳ chọn: mid = một khách giữa tầng, tub2 = bồn 2 vòi, corner = một chất ở bình góc, locked = bình góc có van khoá,
    /// trap:chất = bình góc thừa đang mở, preN = N vòi cắm sẵn đúng, wrongN = N vòi cắm nhầm sẵn.
    /// </summary>
    public static class LevelPlan
    {
        static readonly string[] TierNames = { "Làm quen", "Vừa", "Khó", "Cực khó", "Trùm" };

        public static readonly LevelPlanEntry[] All =
        {
            // ---- 1: thử đủ sáu loại van
            E(1, 0, "Nhà Mầm Xanh", B(
                "fishtank, plant | t_valve L | pre1",
                "fishtank | valve_corner valve_inline L | pre1",
                "plant | valve_diverter L I | pre1",
                "fishtank, cake | valve_linked valve_timer L | pre1")),
            E(2, 0, "Chung cư Hoa Sen", B(
                "plant | L* I",
                "hotpot, fishtank | L* I L",
                "motorbike, plant | L* L* I")),
            E(3, 0, "Toà Bình Minh", B(
                "bathtub, plant | T L* I",
                "fishtank, dog | L* I* L | locked",
                "cake, bathtub | L* I L* | mid pre1")),
            E(4, 0, "Nhà Gió Mát", B(
                "fishtank, plant | T* L*",
                "bathtub | T* I* L | tub2",
                "dishes, plant | L* I* L* | corner wrong1")),

            // ---- 5–10: ống một chiều, bầu pha, van đầu tiên
            E(5, 1, "Chung cư Hướng Dương", B(
                "fryer, fishtank | oneway L* I* L",
                "bathtub, oillamp | oneway oneway L* L* I | corner",
                "dishes, plant | T* oneway L* L I* | trap:gas pre1")),
            E(6, 1, "Toà Nắng Mai", B(
                "teapot | bulb L* L I | ",
                "bubblemachine, grill | bulb L* L* I*",
                "fireworks, fishtank | bulb L* I* L oneway | corner")),
            E(7, 1, "Nhà Cầu Vồng", B(
                "plant, cake | valve_inline L* I* L",
                "washer, fishtank | valve_inline valve_inline L* L* I",
                "hotpot, bathtub, plant | T* valve_inline L* L* I | mid pre1")),
            E(8, 1, "Chung cư Sông Xanh", B(
                "fishtank | l_wide* L* I",
                "motorbike, plant | l_wide* L* I* valve_inline",
                "dog, bathtub | l_wide* l_wide* L I | locked")),
            E(9, 1, "Toà Mây Trắng", B(
                "fishtank, plant | t_valve L* L* I",
                "cake, bathtub, plant | t_valve L* I* L | pre1",
                "bathtub, plant | t_valve T* L* I* | tub2",
                "grill, fishtank | t_valve valve_inline L* I* L")),
            E(10, 4, "Tháp Ngọc Bích", B(
                "dishes, fryer, cake | L* I* T* L* oneway I | locked",
                "fishtank, washer | t_valve L* L* I* l_wide*",
                "plant, bathtub | t_valve T* L* L* I | trap:xang"), B(
                "teapot, dog | bulb L* L* I* valve_inline",
                "fishtank, plant, hotpot | t_valve valve_inline L* L* I | wrong1",
                "motorbike, bathtub | valve_inline oneway T* L* I* L")),

            // ---- 11–20: chữ thập, cầu vượt, van góc, U, Z, van chia hướng, ống trượt, ống dài, L đôi
            E(11, 1, "Chung cư Phượng Hồng", B(
                "fishtank, plant | cross L* L* I",
                "bathtub, plant, cake | cross L* I* L",
                "dog, fishtank | cross valve_inline L* I* L")),
            E(12, 2, "Toà Trăng Rằm", B(
                "fishtank, cake | overpass L* L*",
                "oillamp, plant | overpass L* I* valve_inline",
                "washer, bathtub, plant | overpass T* L* L* | mid pre1")),
            E(13, 2, "Nhà Lá Me", B(
                "fishtank, grill | valve_corner L* L* I",
                "plant, bathtub | valve_corner t_valve L* I* L",
                "motorbike, fishtank | valve_corner valve_corner L* I* oneway | trap:gas")),
            E(14, 2, "Chung cư Bến Cảng", B(
                "fishtank | u* L* I",
                "hotpot, plant | u* L* I* valve_corner",
                "fishtank, bathtub | u* T* L* L* I",
                "dishes, plant | u* overpass L* I* | corner")),
            E(15, 2, "Toà Đồi Thông", B(
                "plant | valve_diverter L* I* L",
                "cake, fishtank | valve_diverter L* L* I* L",
                "teapot, oillamp | bulb valve_diverter L* L* I"), B(
                "bathtub, plant | valve_diverter t_valve L* L* I",
                "bubblemachine | bulb T~ L* L* I* valve_inline",
                "motorbike, dog, fishtank | valve_diverter valve_corner L* L* I* | locked")),
            E(16, 2, "Chung cư Sen Vàng", B(
                "fishtank | z* L* I",
                "fryer, plant | z* L* I* oneway",
                "bathtub, fishtank | z* t_valve L* L*",
                "dog, plant | z* valve_diverter L* I*")),
            E(17, 2, "Toà Thuỷ Tinh", B(
                "plant | slider* L* I",
                "cake, bathtub | slider* L* I* L",
                "fishtank, plant | slider* t_valve L* I",
                "washer, fishtank | slider* valve_inline L* L* | wrong1")),
            E(18, 2, "Nhà Ga Cũ", B(
                "fishtank | i_long* L* L*",
                "oillamp, bathtub | i_long* L* I* valve_corner",
                "plant, fishtank | i_long* T* L* L",
                "fireworks, plant | bulb i_long* L* L*")),
            E(19, 2, "Chung cư Hải Âu", B(
                "fishtank, hotpot | l_double* L* I",
                "dishes, bathtub | l_double* valve_inline L* I*",
                "plant, bathtub, fryer | l_double* T* L* I",
                "fishtank, cake | l_double* valve_diverter L* L* | trap:soap")),
            E(20, 4, "Tháp Hổ Phách", B(
                "plant, washer | t_valve valve_corner L* L* I* L | corner",
                "fishtank, motorbike | overpass valve_diverter L* L* I* | locked",
                "bathtub, plant, grill | cross valve_inline L* L* I*",
                "teapot, dog | bulb valve_corner l_wide* L* I*"), B(
                "dog, oillamp, washer | t_valve oneway L* L* I* | trap:gas",
                "fishtank, fryer | u* valve_corner valve_inline L* I*",
                "bathtub, dishes, hotpot | l_double* valve_diverter L* L*")),

            // ---- 21–30: van hẹn giờ, van liên động, rồi trộn mọi thứ
            E(21, 2, "Toà Gạch Đỏ", B(
                "fishtank | valve_timer L* L* I*",
                "cake, plant | valve_timer valve_inline L* L* I*",
                "bathtub, plant | valve_timer t_valve L* L* I")),
            E(22, 2, "Chung cư Cánh Diều", B(
                "plant | valve_linked L* L* I*",
                "motorbike, fishtank | valve_linked L* L* I* oneway",
                "fishtank, bathtub | valve_linked t_valve L* L* I",
                "dog, plant, cake | valve_linked valve_corner L* L* | mid pre1")),
            E(23, 2, "Toà Mùa Hạ", B(
                "fishtank, plant | cross valve_linked L* L* I*",
                "hotpot, bathtub | l_wide* valve_timer L* I* L",
                "bubblemachine, fryer | bulb valve_linked L* L* I*",
                "washer, plant | overpass valve_corner valve_inline L* I* | wrong1")),
            E(24, 2, "Nhà Hoa Giấy", B(
                "plant, bathtub | t_valve t_valve L* L* I* | ",
                "oillamp, fishtank | z* valve_diverter L* L*",
                "dishes, grill | valve_timer valve_corner L* I* oneway | locked",
                "teapot, motorbike | bulb valve_diverter valve_inline L* L*",
                "fishtank, plant | u* t_valve valve_corner L* I*")),
            E(25, 3, "Tháp Áp Lực", B(
                "fishtank, dog | valve_diverter valve_linked L* L* I*",
                "plant, bathtub, cake | cross valve_corner valve_inline L* L*",
                "fireworks, fishtank | bulb valve_linked oneway L* L* I*"), B(
                "fryer, plant | slider* valve_corner L* L*",
                "bathtub, fishtank | T* t_valve valve_timer L* L* | tub2",
                "washer, hotpot, plant | valve_diverter valve_corner L* L* I* | locked")),
            E(26, 3, "Chung cư Rừng Tràm", B(
                "fishtank, plant | t_valve valve_diverter valve_inline L* L* I*",
                "motorbike, bathtub | l_double* valve_corner valve_timer L* L*",
                "dog, cake, fishtank | overpass valve_linked L* L* I* | trap:xang")),
            E(27, 3, "Toà Biển Đêm", B(
                "bathtub, plant | cross t_valve L* L* I* oneway",
                "hotpot, dishes | valve_diverter valve_linked valve_corner L* L* I*",
                "bubblemachine, oillamp | bulb valve_timer valve_corner L* L*",
                "fishtank, grill | i_long* valve_diverter L* L*")),
            E(28, 3, "Nhà Tre Xanh", B(
                "plant, fryer | overpass valve_linked L* L* I*",
                "fishtank, bathtub, washer | t_valve valve_corner valve_diverter L* L* I | mid",
                "teapot, dog | bulb valve_linked valve_corner L* L* I*",
                "cake, fishtank | z* valve_timer L* I* | wrong1")),
            E(29, 3, "Chung cư Pha Lê", B(
                "fishtank, plant | t_valve t_valve valve_linked L* I*",
                "motorbike, dishes | l_double* valve_diverter valve_inline L* L* | corner",
                "bathtub, hotpot | u* valve_corner valve_corner L* I*",
                "fireworks, plant | bulb valve_diverter valve_timer L* L* I*")),
            E(30, 4, "Tháp San Hô", B(
                "fryer, motorbike, bathtub | T* valve_corner valve_linked L* L* I*",
                "fishtank, oillamp, dishes | valve_diverter valve_timer L* L* I* oneway | corner",
                "bathtub, plant, dog | cross valve_corner L* L* I* | locked",
                "teapot, washer | bulb valve_linked valve_inline L* L* I*"), B(
                "plant, grill | l_double* t_valve valve_corner L* L*",
                "hotpot, washer, fishtank | overpass valve_diverter L* L* I*",
                "bathtub, plant | cross t_valve valve_linked L* L* I* | trap:soap",
                "bubblemachine, cake | bulb valve_diverter valve_corner L* L* I* | wrong1")),
        };

        static LevelPlanEntry E(int n, int tier, string name, params string[][] buildings) =>
            new LevelPlanEntry { number = n, tier = tier, name = name, difficulty = TierNames[tier], buildings = buildings };
        static string[] B(params string[] puzzles) => puzzles;

        public static LevelPlanEntry Find(int level) => Array.Find(All, e => e.number == level);

        /// <summary>Thời gian = số bước × giây mỗi bước theo độ khó, tròn 5 giây.</summary>
        public static float TimeFor(int tier, int steps)
        {
            float[] perStep = { 8f, 5f, 4.2f, 3.8f, 3.8f };
            return Math.Max(90f, (float)Math.Ceiling((steps * perStep[tier] + 20f) / 5f) * 5f);
        }

        /// <summary>Các câu đố của level, theo thứ tự chơi. Level 1–4: các lượt trên một tầng; từ level 5: mỗi câu một tầng, chơi từ tầng trên xuống.</summary>
        public static List<GddStageRow> RowsOf(int level)
        {
            var l = new List<GddStageRow>();
            var e = Find(level);
            if (e == null) return l;
            for (int b = 0; b < e.buildings.Length; b++)
                for (int i = 0; i < e.buildings[b].Length; i++)
                {
                    var r = Row(e.buildings[b][i]);
                    bool turns = level <= 4;
                    int n = e.buildings[b].Length;
                    r.level = level; r.building = b + 1; r.order = l.Count;
                    r.floor = turns ? 1 : n - i; r.floorCount = turns ? 1 : n; r.turn = turns ? i + 1 : 1;
                    l.Add(r);
                }
            return l;
        }

        static GddStageRow Row(string text)
        {
            var part = text.Split('|');
            var r = new GddStageRow { pipes = part[1].Trim() };
            var need = new int[4];
            var names = new List<string>();
            foreach (string c in part[0].Split(','))
            {
                var cu = Array.Find(CustomerTable.All, x => x.id == "cust_" + c.Trim());
                if (cu == null) throw new Exception("LevelPlan: khách lạ " + c);
                names.Add(cu.name);
                foreach (string q in cu.recipe) need[Array.IndexOf(ElementIds.Liquids, q)]++;
                if (cu.recipe.Length > 1) r.mix++;
            }
            r.customers = names.Count;
            r.customersText = string.Join("·", names);
            r.situation = string.Join(", ", names);
            r.needWater = need[0]; r.needGas = need[1]; r.needXang = need[2]; r.needSoap = need[3];
            var src = new int[4];
            for (int i = 0; i < 4; i++) src[i] = need[i] > 0 ? 1 : 0;
            r.midTanks = src[1] + src[2] + src[3];
            foreach (string o in (part.Length > 2 ? part[2] : "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (o == "mid") r.midCustomers = 1;
                else if (o == "tub2") r.tub2 = 1;
                else if (o == "corner") { r.corner = 1; r.midTanks--; }
                else if (o == "locked") { r.corner = r.locked = 1; r.midTanks--; }
                else if (o.StartsWith("trap:")) { r.corner = r.decoy = 1; src[Array.IndexOf(ElementIds.Liquids, o.Substring(5))] = 1; }
                else if (o.StartsWith("pre")) r.preplugged += o[3] - '0';
                else if (o.StartsWith("wrong")) { r.wrongPreplugged = o[5] - '0'; r.preplugged += r.wrongPreplugged; }
                else throw new Exception("LevelPlan: tuỳ chọn lạ " + o);
            }
            r.srcWater = src[0]; r.srcGas = src[1]; r.srcXang = src[2]; r.srcSoap = src[3];
            foreach (char ch in r.pipes) if (ch == '*') r.stepRotate++;
            r.stepRotate = (int)Math.Ceiling(r.stepRotate * 1.7f);
            return r;
        }
    }
}
