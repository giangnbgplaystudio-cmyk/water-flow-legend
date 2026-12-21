namespace FlowLegend.PlumberRush
{
    /// <summary>Nhóm phần tử Plumber Rush. Tên enum trùng tên thư mục Prefabs2D/&lt;Category&gt; và Sprites/PlumberRush2D/&lt;Category&gt;.</summary>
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
