using System;
using System.Collections.Generic;

namespace WaterFlow
{
    // =====================================================================================================
    // Dữ liệu màn (JSON trong Assets/Resources/Levels/Level_{n}.txt).
    // Chỉ public field + [Serializable] + List của class: đọc được bằng UnityEngine.JsonUtility.FromJson<LevelData>.
    // Cấu trúc: Màn (LevelData) → Chặng / toà (BuildingData) → Tầng (FloorData) → Câu đố (PuzzleData).
    // Màn 1–4: 1 tầng, 2 lượt (2 câu đố trên cùng tầng). Từ màn 5: mỗi tầng 1 câu đố.
    // Thứ tự trong mảng = thứ tự chơi (giống thứ tự dòng Stage_Data: tầng n/n trước, tầng 1/n cuối).
    // Toạ độ: xem BoardGeometry (đơn vị ô = 1, gốc = góc dưới trái lưới, x phải, y lên).
    // =====================================================================================================

    [Serializable]
    public class LevelData
    {
        public int version = 1;
        /// <summary>Số màn (1..50).</summary>
        public int number;
        /// <summary>Tên màn tiếng Việt (Level_Curve_1_50 cột Tên).</summary>
        public string name = "";
        /// <summary>Độ khó: "Làm quen", "Vừa", "Khó", "Cực khó", "Trùm".</summary>
        public string difficulty = "";
        /// <summary>Bậc độ khó 0..4.</summary>
        public int tier;
        /// <summary>Cạnh lưới: 3 (màn 1–4) hoặc 4.</summary>
        public int gridSize;
        /// <summary>Thời gian màn (giây).</summary>
        public float timeSec;
        /// <summary>Còn ≥ số giây này khi thắng thì 3 sao (GDD: ceil(time × 0,5)).</summary>
        public float star3TimeLeft;
        /// <summary>Còn ≥ số giây này khi thắng thì 2 sao (GDD: ceil(time × 0,2)). Dưới: 1 sao.</summary>
        public float star2TimeLeft;
        public bool boss;
        public bool hasMix;
        public int buildingCount;
        public int floorCount;
        /// <summary>Tổng bước giải theo GDD (Level_Curve).</summary>
        public int gddTotalSteps;
        /// <summary>Tổng bước giải bộ giải của mình tìm được (cộng mọi câu đố).</summary>
        public int solverTotalSteps;
        public List<BuildingData> buildings = new List<BuildingData>();

        /// <summary>Cả màn chỉ có một màu vòi mềm: mọi vòi lấy màu <paramref name="color"/>, bỏ trống thì lấy màu đầu tiên đã chọn
        /// trong màn (chưa chọn màu nào: để trống, tức màu mặc định). Ống cứng không đổi.</summary>
        public void OneHoseColor(string color = "")
        {
            var soft = new List<HoseData>();
            foreach (var b in buildings) foreach (var f in b.floors) foreach (var p in f.puzzles) foreach (var h in p.hoses) if (!h.Rigid) soft.Add(h);
            if (string.IsNullOrEmpty(color)) color = soft.Find(h => !string.IsNullOrEmpty(h.color))?.color;
            if (!string.IsNullOrEmpty(color)) foreach (var h in soft) h.color = color;
        }
    }

    [Serializable]
    public class BuildingData
    {
        /// <summary>Chặng 1 hoặc 2.</summary>
        public int index;
        /// <summary>Theo thứ tự chơi.</summary>
        public List<FloorData> floors = new List<FloorData>();
    }

    [Serializable]
    public class FloorData
    {
        /// <summary>Tầng k trong "Tầng k/n".</summary>
        public int floor;
        /// <summary>n trong "Tầng k/n".</summary>
        public int floorCount;
        /// <summary>1 câu đố (từ màn 5) hoặc 2 lượt (màn 1–4).</summary>
        public List<PuzzleData> puzzles = new List<PuzzleData>();
    }

    [Serializable]
    public class PuzzleData
    {
        /// <summary>"L{màn}_B{chặng}_F{tầng}_T{lượt}".</summary>
        public string id = "";
        public int level;
        public int building;
        public int floor;
        public int floorCount;
        public int turn;
        /// <summary>Cạnh lưới (3 hoặc 4).</summary>
        public int gridSize;
        public int seed;
        /// <summary>Cột "Tình huống" của Stage_Data.</summary>
        public string situation = "";
        /// <summary>Thẻ FTUE (rỗng = không có thẻ).</summary>
        public string ftueText = "";
        /// <summary>Tên hình nền trong BackgroundLibrary, rỗng = nền mặc định.</summary>
        public string background = "";
        /// <summary>Kĩ sư: x, y = giữa hai chân (đơn vị bàn).</summary>
        public DecorData plumber = new DecorData();
        /// <summary>Dải sàn: y = mép trên (đơn vị bàn), luôn phủ hết bề ngang.</summary>
        public DecorData ground = new DecorData();
        public List<ElementData> elements = new List<ElementData>();
        public List<HoseData> hoses = new List<HoseData>();
        /// <summary>Bước giải theo GDD (Stage_Data).</summary>
        public StepCounts gddSteps = new StepCounts();
        /// <summary>Bước giải bộ giải tìm được (lời giải ngắn nhất bộ giải tìm ra, đã chạy lại trên engine).</summary>
        public StepCounts solverSteps = new StepCounts();
        /// <summary>Lời giải: chuỗi thao tác từ trạng thái đầu tới trạng thái xong.</summary>
        public List<ActionData> solution = new List<ActionData>();
        public CountsData gddCounts = new CountsData();
        public CountsData genCounts = new CountsData();
        /// <summary>Các chỗ lệch so với GDD (rỗng = khớp hết).</summary>
        public List<string> deviations = new List<string>();
    }

    /// <summary>Hình trang trí đặt trong màn, không ảnh hưởng luật chơi.</summary>
    [Serializable]
    public class DecorData
    {
        public const int Auto = 0, Placed = 1, Hidden = 2;
        /// <summary>0 = game tự xếp chỗ, 1 = đứng ở x / y, 2 = ẩn.</summary>
        public int mode;
        public float x;
        public float y;
        public float scale = 1f;
        public bool flip;
    }

    /// <summary>Cổng (miệng) của phần tử, tính ở rot = 0. Vị trí thật = tâm + xoay(dx, dy) theo rot (chiều kim đồng hồ).</summary>
    [Serializable]
    public class PortData
    {
        /// <summary>Hướng miệng ở rot 0: 0 = Đông (+x), 1 = Bắc (+y), 2 = Tây, 3 = Nam (Dir).</summary>
        public int dir;
        public float dx;
        public float dy;
        /// <summary>Khấc ở miệng này đã dời ra xa tâm (+) hay vào gần (−) chừng này ô so với hình gốc của mảnh, đặt tay trong Level Editor;
        /// dx / dy đã tính cả phần này. Đoạn ống thẳng tới khấc dài / ngắn theo (BoardView.FitArms).</summary>
        [OmitZero] public float slide;
    }

    /// <summary>LevelJsonWriter bỏ qua field này khi bằng 0 hoặc chuỗi rỗng (file level cũ không phải ghi lại).</summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class OmitZeroAttribute : Attribute { }

    [Serializable]
    public class ElementData
    {
        /// <summary>= chỉ số trong PuzzleData.elements.</summary>
        public int id;
        /// <summary>ElementKinds: "joint", "cap", "tub", "tank_corner", "tank_mid", "tank" (bình 1–3 cửa ra), "customer" (khách). Level cũ còn "customer_mid" (khách giữa tầng).</summary>
        public string kind = "";
        /// <summary>Id phần tử trong ElementCatalog / ElementLibrary (tên prefab), vd "joint_l_rot", "cust_fishtank", "customer_mid".</summary>
        public string prefabId = "";
        /// <summary>Khách: id khách (cust_*), cả khách khung trên lẫn khách giữa tầng. Rỗng với phần tử khác.</summary>
        public string customerId = "";
        /// <summary>Khách pha: "customer_mix_badge". Rỗng nếu không phải khách pha.</summary>
        public string badgePrefabId = "";
        /// <summary>Khớp: "I", "L", "T"... (PipeShapes). Bình đặt trong lưới: "out1", "roof2"... (TankShapes). Rỗng với phần tử khác.</summary>
        public string shape = "";
        /// <summary>Khớp có nút vàng (chạm để xoay).</summary>
        public bool rotatable;
        /// <summary>Nguồn: id chất trong LiquidLibrary (ElementIds.Liquids). Rỗng với phần tử khác.</summary>
        public string liquid = "";
        /// <summary>Khách: chất cần (1 chất, hoặc 2 chất với khách pha).</summary>
        public List<string> recipe = new List<string>();
        /// <summary>Van của bình góc: "" (không van), "locked" (van khoá sẵn), "decoy" (bình mồi, van mở sẵn). Ống có van: "pipe".</summary>
        public string valve = "";
        /// <summary>Prefab van: "valve_lock" / "valve_open_decoy" / "".</summary>
        public string valvePrefabId = "";
        /// <summary>Trạng thái van lúc vào tầng.</summary>
        public bool valveOpen;
        /// <summary>Vị trí núm van (đơn vị bàn).</summary>
        public float valveX;
        public float valveY;
        /// <summary>Ô lưới (col từ trái, row từ dưới). -1 = ngoài lưới (bồn, bình góc, khách khung trên).</summary>
        public int col = -1;
        public int row = -1;
        /// <summary>Khách đặt tự do: bề ngang tranh (ô), x / y là tâm tranh. 0 = khách kiểu cũ, chỗ đứng cố định (khung trên hoặc giữa tầng).</summary>
        [OmitZero] public float width;
        /// <summary>Khách: khung đã chọn lại (tên hình trong ElementLibrary.customerFrames), rỗng = khung gốc bên art (CustomerEntry.artFrame).</summary>
        [OmitZero] public string frame = "";
        /// <summary>Khách đặt tự do: "shower" = ống vào đi xuống qua mép trên tranh, đầu vòi nằm trong tranh (miệng phải ở phía trên). "pipe" = nối vào ống vẽ sẵn trong tranh. Rỗng = đầu vòi ở mép tranh.</summary>
        [OmitZero] public string inlet = "";
        /// <summary>Khách: đầu vòi phun đã chọn (tên hình trong ElementLibrary.spouts), rỗng = theo chất khách cần.</summary>
        [OmitZero] public string spout = "";
        public const string Shower = "shower", InPicture = "pipe";
        /// <summary>Tranh đã vẽ sẵn ống và vòi bên trong: ống của màn chỉ nối tới mép tranh, đúng chỗ ống trong tranh chạm khung; không vẽ đầu phun, không phun.</summary>
        public bool HasOwnTap => inlet == InPicture;
        public bool HasShower => inlet == Shower && ports.Count > 0 && ports[0].dir == Dir.N;
        /// <summary>Khách khung trên kiểu cũ: thứ tự ô trong khung (0 = trái). -1 với phần tử khác.</summary>
        public int slot = -1;
        /// <summary>Tâm phần tử (đơn vị bàn).</summary>
        public float x;
        public float y;
        /// <summary>Góc xoay lúc vào tầng, số lần 90° theo chiều kim đồng hồ (0..3). Prefab: RotationRoot z = -90 × rot.</summary>
        public int rot;
        /// <summary>Góc xoay ở lời giải của bộ sinh màn.</summary>
        public int solvedRot;
        /// <summary>Khớp mồi: không nằm trên đường giải của bộ sinh.</summary>
        public bool decoy;
        public List<PortData> ports = new List<PortData>();
    }

    [Serializable]
    public class HoseData
    {
        /// <summary>= chỉ số trong PuzzleData.hoses.</summary>
        public int id;
        /// <summary>"hose_spring" hoặc "hose_spring_preplugged".</summary>
        public string prefabId = "";
        /// <summary>Đầu gắn chặt: phần tử + chỉ số cổng. Ống quay theo khi khớp này xoay.</summary>
        public int anchorElement;
        public int anchorPort;
        /// <summary>Đầu có mắt lúc vào tầng: phần tử + cổng đang cắm, -1 = chưa cắm.</summary>
        public int plugElement = -1;
        public int plugPort = -1;
        /// <summary>Độ dài riêng của ống (đơn vị bàn); luật chơi dùng <see cref="Reach"/>.</summary>
        public float reach;
        /// <summary>Độ dài L: đầu mắt cắm được vào mọi cổng trống cách cổng neo ≤ Reach mà thân vòi không phải gập lại (PuzzleBoard.Reaches).</summary>
        public float Reach => maxLength > 0f ? maxLength : Math.Max(reach, LevelRules.MinHoseReach);
        /// <summary>Đặt tay trong Level Editor (ô, khoảng cách hai đầu vòi), 0 = tự động. Ngắn nhất = lúc nghỉ, kéo cũng không gần
        /// hơn; dài nhất = kéo ra tới đó, cắm được tới đó, thay cho <see cref="reach"/>.</summary>
        [OmitZero] public float minLength, maxLength;
        /// <summary>Đầu mắt chưa cắm nằm cách cổng neo chừng này (ô).</summary>
        public float RestLength => minLength > 0f ? minLength : Math.Min(BoardGeometry.EyeRestLen, Math.Max(0.2f, reach * 0.5f));
        public bool preplugged;
        /// <summary>Id trong ElementLibrary.hoseColors, "" = xanh lá; cả màn một màu (<see cref="LevelData.OneHoseColor"/>). Chỉ là hình, không ảnh hưởng luật chơi, trừ <see cref="Pipe"/>.</summary>
        [OmitZero] public string color = "";
        /// <summary>color = "pipe": ống cứng nối thẳng hai miệng đối diện nhau, luôn cắm sẵn, người chơi không rút được.</summary>
        public const string Pipe = "pipe";
        public bool Rigid => color == Pipe;
        /// <summary>Ống cắm nhầm sẵn (bẫy: phải rút / đổi chỗ).</summary>
        public bool wrongPreplug;
        /// <summary>Đầu mắt ở lời giải của bộ sinh màn (-1 = ống không dùng).</summary>
        public int solvedPlugElement = -1;
        public int solvedPlugPort = -1;
    }

    [Serializable]
    public class StepCounts
    {
        public int rotate;
        public int plug;
        public int unplug;
        public int valve;
        public int total;
    }

    /// <summary>Một thao tác. type: "rotate" (element), "plug" (hose → element/port), "unplug" (hose), "valve" (element).</summary>
    [Serializable]
    public class ActionData
    {
        public string type = "";
        public int element = -1;
        public int hose = -1;
        public int port = -1;
    }

    /// <summary>Số đếm theo cột Stage_Data (dùng để so GDD với màn sinh ra).</summary>
    [Serializable]
    public class CountsData
    {
        public int customers;
        public int needWater;
        public int needGas;
        public int needXang;
        public int needSoap;
        public int srcWater;
        public int srcGas;
        public int srcXang;
        public int srcSoap;
        public int jointLRot;
        public int jointIRot;
        public int jointTRot;
        public int jointFixed;
        public int caps;
        public int hoses;
        public int preplugged;
        public int cornerTanks;
        public int lockedValves;
        public int decoyTanks;
        public int midTanks;
        public int midCustomers;
        public int tub2;
        public int mixCustomers;
        public int wrongPreplugged;
    }
}
