using System;
using System.Collections.Generic;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>Danh sách mọi chất lỏng. Tra theo id (không phân biệt hoa thường).</summary>
    [CreateAssetMenu(menuName = "Water Flow/Liquid Library", fileName = "LiquidLibrary")]
    public class LiquidLibrary : ScriptableObject
    {
        public List<LiquidDefinition> liquids = new List<LiquidDefinition>();

        public LiquidDefinition Find(string id)
        {
            if (string.IsNullOrEmpty(id) || liquids == null) return null;
            foreach (var l in liquids)
                if (l != null && string.Equals(l.id, id, StringComparison.OrdinalIgnoreCase))
                    return l;
            return null;
        }
    }
}
