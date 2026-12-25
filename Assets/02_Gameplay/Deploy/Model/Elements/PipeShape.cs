using System;

namespace WaterFlow
{
    /// <summary>
    /// Một loại ống. Mọi chỗ khác (luật, bộ giải, hình trong game, khay Level Editor) chỉ đọc các field này, không hỏi tên loại.
    /// </summary>
    public sealed class PipeShape
    {
        // ---- tên
        /// <summary>Id ghi trong file level (ElementData.shape). Đã có level dùng thì đừng đổi.</summary>
        public string id = "";
        /// <summary>Chữ trên nút; tên đầy đủ khi đứng trong câu (rỗng = label); một dòng giải thích dưới khay (rỗng = không cần).</summary>
        public string label = "", name = "", note = "";

        // ---- prefab
        /// <summary>Id prefab ống đứng yên / ống người chơi bấm được. Rỗng = không có loại đó.</summary>
        public string fixedPrefab = "", turnPrefab = "";
        /// <summary>Art dài hơn một ô: cắt bớt đầu ống cho vừa.</summary>
        public bool trim;

        // ---- miệng và nhánh
        public PortData[] ports = new PortData[0];
        /// <summary>Miệng của loại bấm được, khi nhánh dài khác loại đứng yên. null = như ports.</summary>
        public PortData[] turnPorts;
        public PortData[] PortsOf(bool rotatable) => rotatable && turnPorts != null ? turnPorts : ports;
        /// <summary>open[p] = nhánh của miệng p, ghi bằng số của miệng nhỏ nhất thông với nó: hai miệng cùng số thì thông nhau.
        /// shut: như vậy, khi van đóng (van hai ngả: khi ở ngả thứ nhất).</summary>
        public int[] open = new int[0], shut = new int[0];
        /// <summary>Hai đường ống riêng trong một mảnh: miệng 0, 1 và miệng 2, 3. Hình của đường thứ hai là các sprite order từ 10 trở lên,
        /// hoặc nằm dưới tâm prefab nếu secondBelow.</summary>
        public bool twoPipes, secondBelow;

        // ---- cách chơi
        /// <summary>Nước chỉ đi từ miệng 0 sang miệng 1.</summary>
        public bool oneWay;
        /// <summary>Bấm thì trượt ngang thay vì xoay.</summary>
        public bool slide;
        /// <summary>Hai chất được gặp nhau ở đây (khi cả ba miệng thông nhau).</summary>
        public bool mixPoint;
        public bool valve;
        /// <summary>Van lúc nào cũng thông một ngả, bấm là đổi ngả.</summary>
        public bool twoWay;
        /// <summary>Van mở được bấy nhiêu giây rồi tự đóng; 0 = không tự đóng.</summary>
        public float autoShutSec;
        /// <summary>Chữ trên nút cho hai trạng thái van.</summary>
        public string shutLabel = "đóng", openLabel = "mở";

        // ---- tên state trong prefab (ElementView)
        public string shutState = "locked", openState = "open";
        /// <summary>State luôn bật; rỗng = để theo prefab.</summary>
        public string restState = "";
        /// <summary>State theo nước bên trong: khô, một chất, hai chất. null = không có.</summary>
        public string[] wetStates;

        public int[] Lanes(bool valveOpen) => valve && !valveOpen ? shut : open;
        /// <summary>Đường ống (hình) mà miệng p thuộc về.</summary>
        public int PipeOf(int p) => twoPipes ? p / 2 : 0;
        public string FullName => name.Length > 0 ? name : label;
        /// <summary>State của prefab khi van mở / đóng; null = không phải đổi.</summary>
        public string StateOf(bool valveOpen) => valve ? (valveOpen ? openState : shutState) : restState.Length > 0 ? restState : null;
    }

    /// <summary>Một loại bình đặt tự do trong lưới, cửa ra hướng xuống.</summary>
    public sealed class TankShape
    {
        /// <summary>Id ghi trong file level (ElementData.shape).</summary>
        public string id = "", label = "";
        /// <summary>Id prefab; {0} = id chất.</summary>
        public string prefab = "";
        /// <summary>Chỉ chứa đúng chất này; rỗng = chất nào cũng có.</summary>
        public string liquid = "";
        public PortData[] ports = new PortData[0];

        public bool Holds(string l) => liquid.Length == 0 || liquid == l;
        public string PrefabOf(string l) => string.Format(prefab, l);
    }

    public sealed class LiquidEntry { public LiquidType type; public string id = "", name = ""; }

    /// <summary>Một khách trong CustomerLibrary.</summary>
    [Serializable]
    public sealed class CustomerEntry
    {
        public string name = "", id = "";
        public string[] recipe = new string[0];
        /// <summary>Tranh: cao / ngang.</summary>
        public float aspect = BoardGeometry.CustomerAspect;
        /// <summary>Level của khách = folder level_N chứa ảnh và prefab. 0 = chưa xếp level (hình tạm).</summary>
        public int level;
        /// <summary>Khung GỐC theo ảnh bên art đưa (tên hình trong Sprites/Customer/Frame), cũng là khung trong prefab. Đổi khung trong Level
        /// Editor không đụng tới dòng này. Rỗng = khách không có khung (đứng trên bệ) hoặc hình tạm.</summary>
        public string artFrame = "";
        /// <summary>Khách tự nhận từ folder, chưa ai xác nhận khung gốc: artFrame mới là khung tạm.</summary>
        public bool frameGuessed;

        /// <summary>Có tranh picture_*.png trong folder level_N, không phải thân + mặt tạm.</summary>
        public bool HasArt => level > 0;

        /// <summary>Folder level của khách trong Prefabs/Customers (ảnh: Sprites/Customer/level_N/N.M).</summary>
        public string Folder => level > 0 ? "level_" + level + "/" : "";
    }
}
