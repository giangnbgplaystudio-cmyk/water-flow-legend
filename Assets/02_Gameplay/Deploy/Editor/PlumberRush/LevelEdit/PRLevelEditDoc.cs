using FlowLegend.PlumberRush.Model;
using UnityEngine;

namespace FlowLegend.PlumberRush.EditorTools
{
    /// <summary>Màn đang sửa trong Level Editor, giữ trong ScriptableObject để Ctrl+Z chạy và sống qua lần biên dịch lại.</summary>
    public class PRLevelEditDoc : ScriptableObject
    {
        public PRLevelData level;
    }
}
