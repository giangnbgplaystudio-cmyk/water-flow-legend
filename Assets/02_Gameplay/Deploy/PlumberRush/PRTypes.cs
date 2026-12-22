namespace FlowLegend.PlumberRush
{
    /// <summary>Nhóm phần tử Plumber Rush. Tên enum trùng tên thư mục Prefabs/PlumberRush/&lt;Category&gt; (sprite nằm theo nhóm art, xem Sprites/PlumberRush2D/README.md).</summary>
    public enum PRElementCategory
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
    public enum PRRulesStatus
    {
        Gdd = 0,
        Visual = 1,
    }
}
