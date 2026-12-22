namespace WaterFlow
{
    /// <summary>Nhóm phần tử. Tên enum trùng tên thư mục Prefabs/&lt;Category&gt; (sprite nằm theo nhóm art, xem Sprites/README.md).</summary>
    public enum ElementCategory
    {
        Joints = 0,
        Hoses = 1,
        Sources = 2,
        Valves = 3,
        Customers = 4,
        Floors = 5,
        FX = 6,
    }

    /// <summary>Gdd = GDD đã có luật (cần logic). Visual = mới có hình, chưa có luật.</summary>
    public enum RulesStatus
    {
        Gdd = 0,
        Visual = 1,
    }
}
