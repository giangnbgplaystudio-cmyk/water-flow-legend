using System;
using System.Collections.Generic;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>Danh sách mọi ElementDefinition. Tra theo id (không phân biệt hoa thường).</summary>
    [CreateAssetMenu(menuName = "Water Flow/Element Library", fileName = "ElementLibrary")]
    public class ElementLibrary : ScriptableObject
    {
        public List<ElementDefinition> elements = new List<ElementDefinition>();

        public ElementDefinition Find(string id)
        {
            if (string.IsNullOrEmpty(id) || elements == null) return null;
            foreach (var e in elements)
                if (e != null && string.Equals(e.id, id, StringComparison.OrdinalIgnoreCase))
                    return e;
            return null;
        }
    }
}
