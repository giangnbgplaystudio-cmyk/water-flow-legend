using System;
using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.PlumberRush
{
    /// <summary>Danh sách mọi PRElementDefinition. Tra theo id (không phân biệt hoa thường).</summary>
    [CreateAssetMenu(menuName = "FlowLegend/Plumber Rush/Element Library", fileName = "PRElementLibrary")]
    public class PRElementLibrary : ScriptableObject
    {
        public List<PRElementDefinition> elements = new List<PRElementDefinition>();

        public PRElementDefinition Find(string id)
        {
            if (string.IsNullOrEmpty(id) || elements == null) return null;
            foreach (var e in elements)
                if (e != null && string.Equals(e.id, id, StringComparison.OrdinalIgnoreCase))
                    return e;
            return null;
        }

        public List<PRElementDefinition> ByCategory(PRElementCategory category)
        {
            var list = new List<PRElementDefinition>();
            if (elements == null) return list;
            foreach (var e in elements)
                if (e != null && e.category == category) list.Add(e);
            return list;
        }
    }
}
