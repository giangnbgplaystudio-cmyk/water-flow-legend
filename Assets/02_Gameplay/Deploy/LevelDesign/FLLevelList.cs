namespace FlowLegend.LevelDesign
{
    [UnityEngine.CreateAssetMenu(menuName = "FlowLegend/Level List", fileName = "FLLevelList")]
    public class FLLevelList : UnityEngine.ScriptableObject
    {
        public System.Collections.Generic.List<FLLevelData> levels = new System.Collections.Generic.List<FLLevelData>();
    }
}
