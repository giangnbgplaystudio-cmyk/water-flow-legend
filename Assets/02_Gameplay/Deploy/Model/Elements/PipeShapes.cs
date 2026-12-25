using System;
using System.Collections.Generic;

namespace WaterFlow
{
    /// <summary>
    /// BẢNG ỐNG. Thêm / sửa / xoá một loại ống = thêm / sửa / xoá một dòng ở đây (cách làm: Docs/ThemElement.md).
    /// Toạ độ miệng tính bằng ô, từ tâm mảnh, khi chưa xoay: đo ở prefab rồi chia đôi (2 đơn vị prefab = 1 ô).
    /// </summary>
    public static class PipeShapes
    {
        const float A = BoardGeometry.ArmLen, B = BoardGeometry.TurnArmLen;

        public static readonly PipeShape[] All =
        {
            // ---- ống thường
            new PipeShape { id = "I", label = "Thẳng", name = "Ống thẳng", fixedPrefab = "joint_i_fixed", turnPrefab = "joint_i_rot", trim = true,
                ports = WE(A), turnPorts = WE(B), open = L(0, 0) },
            new PipeShape { id = "L", label = "Chữ L", fixedPrefab = "joint_l_fixed", turnPrefab = "joint_l_rot", trim = true,
                ports = Ports(P(Dir.E, A, 0f), P(Dir.N, 0f, A)), turnPorts = Ports(P(Dir.E, B, 0f), P(Dir.N, 0f, B)), open = L(0, 0) },
            new PipeShape { id = "T", label = "Chữ T", fixedPrefab = "joint_t_fixed", turnPrefab = "joint_t_rot", trim = true,
                ports = Ports(P(Dir.W, -A, 0f), P(Dir.E, A, 0f), P(Dir.S, 0f, -A)),
                turnPorts = Ports(P(Dir.W, -B, 0f), P(Dir.E, B, 0f), P(Dir.S, 0f, -B)), open = L(0, 0, 0), mixPoint = true },
            new PipeShape { id = "i_mid", label = "Thẳng vừa", name = "Ống thẳng vừa", note = "ống thẳng đứng yên, tay dài: hai khấc nối không sát nhau", fixedPrefab = "joint_i_mid", trim = true,
                ports = WE(B), open = L(0, 0) },
            new PipeShape { id = "l_long", label = "L dài", name = "Ống L dài", note = "chữ L đứng yên, tay dài: hai khấc nối không sát nhau", fixedPrefab = "joint_l_long", trim = true,
                ports = Ports(P(Dir.E, B, 0f), P(Dir.N, 0f, B)), open = L(0, 0) },
            new PipeShape { id = "t_long", label = "T dài", name = "Ống T dài", note = "chữ T đứng yên, tay dài: các khấc nối không sát nhau", fixedPrefab = "joint_t_long", trim = true,
                ports = Ports(P(Dir.W, -B, 0f), P(Dir.E, B, 0f), P(Dir.S, 0f, -B)), open = L(0, 0, 0), mixPoint = true },
            new PipeShape { id = "cross", label = "Chữ thập", fixedPrefab = "joint_cross", trim = true,
                ports = Ports(P(Dir.W, -A, 0f), P(Dir.E, A, 0f), P(Dir.N, 0f, A), P(Dir.S, 0f, -A)), open = L(0, 0, 0, 0) },
            new PipeShape { id = "cross_long", label = "Thập dài", name = "Chữ thập dài", note = "chữ thập tay dài: các khấc nối không sát nhau", fixedPrefab = "joint_cross_long", trim = true,
                ports = Ports(P(Dir.W, -B, 0f), P(Dir.E, B, 0f), P(Dir.N, 0f, B), P(Dir.S, 0f, -B)), open = L(0, 0, 0, 0) },
            new PipeShape { id = "overpass", label = "Cầu vượt", note = "hai đường không thông nhau", fixedPrefab = "joint_overpass",
                ports = Ports(P(Dir.W, -0.42f, 0f), P(Dir.E, 0.42f, 0f), P(Dir.N, 0f, 0.42f), P(Dir.S, 0f, -0.42f)), open = L(0, 0, 2, 2), twoPipes = true },
            new PipeShape { id = "oneway", label = "Một chiều", name = "Ống một chiều", note = "nước chỉ đi theo mũi tên", fixedPrefab = "joint_oneway",
                ports = WE(0.42f), open = L(0, 1), oneWay = true },
            new PipeShape { id = "bulb", label = "Bầu pha", note = "chỗ trộn 2 chất cho khách pha, như chữ T", fixedPrefab = "mix_bulb",
                ports = Ports(P(Dir.N, -0.265f, 0.42f), P(Dir.N, 0.265f, 0.42f), P(Dir.S, 0f, -0.4f)), open = L(0, 0, 0), mixPoint = true, wetStates = new[] { "empty", "one_liquid", "mixed" } },

            // ---- ống to, chỉ có loại bấm được
            new PipeShape { id = "i_long", label = "Thẳng dài", name = "Ống thẳng dài", turnPrefab = "joint_i_long", ports = WE(0.75f), open = L(0, 0) },
            new PipeShape { id = "l_wide", label = "L rộng", name = "Ống L rộng", turnPrefab = "joint_l_wide",
                ports = Ports(P(Dir.E, 0.4f, -0.4f), P(Dir.N, -0.4f, 0.4f)), open = L(0, 0) },
            new PipeShape { id = "l_double", label = "L đôi", name = "Ống L đôi", note = "hai đường không thông nhau", turnPrefab = "joint_l_double",
                ports = Ports(P(Dir.E, 0.525f, -0.175f), P(Dir.N, -0.175f, 0.525f), P(Dir.W, -0.525f, 0.175f), P(Dir.S, 0.175f, -0.525f)), open = L(0, 0, 2, 2), twoPipes = true },
            new PipeShape { id = "u", label = "Chữ U", turnPrefab = "joint_u", ports = Ports(P(Dir.S, -0.5f, -0.3f), P(Dir.S, 0.5f, -0.3f)), open = L(0, 0) },
            new PipeShape { id = "z", label = "Chữ Z", turnPrefab = "joint_z", ports = Ports(P(Dir.W, -0.5f, 0.485f), P(Dir.E, 0.5f, -0.485f)), open = L(0, 0) },
            new PipeShape { id = "slider", label = "Trượt", name = "Ống trượt", note = "mỗi lần bấm dời nửa ô (giữa, phải, giữa, trái)", turnPrefab = "joint_slider",
                ports = WE(0.42f, 0.075f), open = L(0, 0), slide = true, restState = "middle" },

            // ---- ống có van
            new PipeShape { id = "valve_inline", label = "Van thẳng", fixedPrefab = "valve_inline", ports = WE(0.42f), open = L(0, 0), shut = L(0, 1), valve = true },
            new PipeShape { id = "valve_corner", label = "Van góc", fixedPrefab = "valve_corner",
                ports = Ports(P(Dir.E, 0.25f, -0.25f), P(Dir.N, -0.25f, 0.25f)), open = L(0, 0), shut = L(0, 1), valve = true },
            new PipeShape { id = "t_valve", label = "T có van", name = "Chữ T có van", note = "van chặn chân chữ T, đường ngang luôn thông", fixedPrefab = "joint_t_valve",
                ports = Tee(BoardGeometry.ValveLegLen), open = L(0, 0, 0), shut = L(0, 0, 2), valve = true, mixPoint = true },
            new PipeShape { id = "valve_timer", label = "Van hẹn giờ", note = "mở 10 giây rồi tự đóng", fixedPrefab = "valve_timer",
                ports = WE(0.42f), open = L(0, 0), shut = L(0, 1), valve = true, autoShutSec = 10f },
            new PipeShape { id = "valve_diverter", label = "Van chia hướng", note = "chân thông với một bên, bấm để đổi bên", fixedPrefab = "valve_diverter",
                ports = Tee(), shut = L(0, 1, 0), open = L(0, 1, 1), valve = true, twoWay = true, shutLabel = "trái", openLabel = "phải", shutState = "left", openState = "right" },
            new PipeShape { id = "valve_linked", label = "Van liên động", note = "mở đường này thì đường kia đóng", fixedPrefab = "valve_linked",
                ports = Ports(P(Dir.W, -0.42f, 0.25f), P(Dir.E, 0.42f, 0.25f), P(Dir.W, -0.42f, -0.25f), P(Dir.E, 0.42f, -0.25f)), twoPipes = true, secondBelow = true,
                shut = L(0, 0, 2, 3), open = L(0, 1, 2, 2), valve = true, twoWay = true, shutLabel = "trên mở", openLabel = "dưới mở", shutState = "top_open", openState = "bottom_open" },
        };

        // ------------------------------------------------------------------ cách viết tắt cho bảng

        static PortData P(int dir, float dx, float dy) => new PortData { dir = dir, dx = dx, dy = dy };
        static PortData[] Ports(params PortData[] p) => p;
        /// <summary>Hai miệng Tây, Đông.</summary>
        static PortData[] WE(float len, float y = 0f) => Ports(P(Dir.W, -len, y), P(Dir.E, len, y));
        /// <summary>Chữ T dài: Tây, Đông, chân hướng Nam.</summary>
        static PortData[] Tee(float leg = 0.445f) => Ports(P(Dir.W, -0.33f, 0f), P(Dir.E, 0.33f, 0f), P(Dir.S, 0f, -leg));
        static int[] L(params int[] l) => l;

        // ------------------------------------------------------------------ tra bảng

        /// <summary>Ống trượt: mỗi nấc lệch ngang bao nhiêu ô. Bấm lần lượt: giữa, phải, giữa, trái.</summary>
        public const float SlideStep = 0.5f;
        public static float SlideOf(int rot) { int r = Dir.Mod4(rot); return r == 1 ? SlideStep : r == 3 ? -SlideStep : 0f; }

        static readonly Dictionary<string, PipeShape> s_byId = Index();
        static Dictionary<string, PipeShape> Index()
        {
            var d = new Dictionary<string, PipeShape>();
            foreach (var s in All) d.Add(s.id, s);
            return d;
        }

        /// <summary>null khi phần tử không phải ống (hoặc loại không còn trong bảng).</summary>
        public static PipeShape Of(ElementData e) => e.kind == ElementKinds.Joint && s_byId.TryGetValue(e.shape ?? "", out var s) ? s : null;

        public static PipeShape Get(string id) => s_byId.TryGetValue(id ?? "", out var s) ? s : throw new ArgumentException("Không có ống loại " + id + " trong PipeShapes");

        static readonly string[] s_slides = Array.ConvertAll(Array.FindAll(All, s => s.slide), s => s.id);
        /// <summary>Ống trượt: rot là nấc trượt, không phải góc. (Bộ giải gọi rất nhiều nên không tra từ điển.)</summary>
        public static bool Slides(string shape) { foreach (var s in s_slides) if (s == shape) return true; return false; }
    }
}
