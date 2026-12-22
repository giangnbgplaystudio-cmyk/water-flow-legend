using System.Collections.Generic;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Hình nền dùng được trong màn; id = tên sprite, ghi ở PuzzleData.background. Danh sách do Level Editor tự cập nhật theo
    /// thư mục Sprites/Background, thêm nền mới chỉ cần thả PNG vào đó.
    /// </summary>
    public class BackgroundLibrary : ScriptableObject
    {
        [Tooltip("Hình đầu tiên là nền mặc định.")]
        public List<Sprite> sprites = new List<Sprite>();

        /// <summary>Id rỗng hoặc không còn hình: nền mặc định.</summary>
        public Sprite Find(string id)
        {
            foreach (var s in sprites) if (s && s.name == id) return s;
            foreach (var s in sprites) if (s) return s;
            return null;
        }
    }
}
