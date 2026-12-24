using System;
using System.Collections.Generic;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>Một màu vòi mềm. Thêm màu: thêm dòng vào ElementLibrary.hoseColors, khay Level Editor tự có thêm nút.</summary>
    [Serializable]
    public class HoseColor
    {
        /// <summary>Ghi trong file màn (HoseData.color); hình thân vòi là Sprites/Hose/hose_(id).png.</summary>
        public string id = "";
        public string label = "";
        /// <summary>Màu nét thân vòi trong tab Scene của Level Editor.</summary>
        public Color line = Color.white;
        /// <summary>Vòi trong trận: variant của hose_rope.</summary>
        public GameObject prefab;
    }

    /// <summary>Danh sách mọi ElementDefinition. Tra theo id (không phân biệt hoa thường).</summary>
    [CreateAssetMenu(menuName = "Water Flow/Element Library", fileName = "ElementLibrary")]
    public class ElementLibrary : ScriptableObject
    {
        public List<ElementDefinition> elements = new List<ElementDefinition>();
        public List<HoseColor> hoseColors = new List<HoseColor>();
        [Tooltip("Khung tranh khách chọn được. Level Editor tự cập nhật theo thư mục Sprites/Customer/Frame.")]
        public List<Sprite> customerFrames = new List<Sprite>();

        [Tooltip("Đầu vòi phun chỗ khách nhận nước (Sprites/Customer/Spout): vẽ đầu phun lên trên, pivot = giữa đáy.")]
        public List<Sprite> spouts = new List<Sprite>();

        /// <summary>Đầu vòi của một khách: loại chọn trong Level Editor, chưa chọn thì theo chất khách cần.</summary>
        public Sprite SpoutOf(ElementData d)
        {
            var own = string.IsNullOrEmpty(d.spout) ? null : spouts.Find(s => s && s.name == d.spout);
            if (own) return own;
            string liquid = d.recipe != null && d.recipe.Count > 0 ? d.recipe[0] : "";
            string id = liquid == ElementIds.Water ? "spout_5" : liquid == ElementIds.Gas ? "spout_2" : liquid == ElementIds.Soap ? "spout_6" : "spout_1";
            return spouts.Find(s => s && s.name == id);
        }

        public Sprite Frame(string id) => string.IsNullOrEmpty(id) ? null : customerFrames.Find(s => s && s.name == id);

        /// <summary>Màu của một vòi. Vòi không chọn màu: tím khi cắm sẵn, xanh lá khi còn rời.</summary>
        public HoseColor ColorOf(string color, bool preplugged)
        {
            var c = string.IsNullOrEmpty(color) ? null : hoseColors.Find(x => x.id == color);
            return c ?? hoseColors.Find(x => x.id == (preplugged ? "purple" : "green"));
        }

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
