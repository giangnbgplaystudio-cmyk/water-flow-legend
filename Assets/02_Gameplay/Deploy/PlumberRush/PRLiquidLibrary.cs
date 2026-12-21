using System;
using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.PlumberRush
{
    /// <summary>Danh sách mọi chất lỏng Plumber Rush. Tra theo id (không phân biệt hoa thường).</summary>
    [CreateAssetMenu(menuName = "FlowLegend/Plumber Rush/Liquid Library", fileName = "PRLiquidLibrary")]
    public class PRLiquidLibrary : ScriptableObject
    {
        public List<PRLiquidDefinition> liquids = new List<PRLiquidDefinition>();

        public PRLiquidDefinition Find(string id)
        {
            if (string.IsNullOrEmpty(id) || liquids == null) return null;
            foreach (var l in liquids)
                if (l != null && string.Equals(l.id, id, StringComparison.OrdinalIgnoreCase))
                    return l;
            return null;
        }
    }
}
