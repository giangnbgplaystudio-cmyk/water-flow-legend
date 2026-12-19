namespace deVoid.UIFramework
{
    /// <summary>
    /// Defines to which para-layer
    /// the panel is going to be parented to.
    /// Mapping priority → layer không còn config bằng list: mỗi para-layer tự khai báo
    /// priority nó chứa qua UIParaLayer (Host = Panel + PanelPriority).
    /// </summary>
    public enum PanelPriority {
        None = 0,
        Prioritary = 1,
        Tutorial = 2,
        Blocker = 3,
    }
}
