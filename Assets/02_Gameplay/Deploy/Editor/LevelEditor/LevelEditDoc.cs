using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>Màn đang sửa trong Level Editor, giữ trong ScriptableObject để Ctrl+Z chạy và sống qua lần biên dịch lại.</summary>
    public class LevelEditDoc : ScriptableObject
    {
        public LevelData level;
    }
}
