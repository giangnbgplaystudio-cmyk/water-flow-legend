using System;
using System.Collections.Generic;

namespace WaterFlow
{
    /// <summary>State (hình đang hiện) của một prefab phần tử. Prefab lưu bằng SỐ: thêm state mới thì ghi số mới, không đổi số cũ.
    /// Id chữ trong bảng ống, manifest và tên object là tên này viết thường có gạch dưới (OpenLeaking = "open_leaking").</summary>
    public enum ElementState
    {
        None = 0,
        Default = 1,
        Waiting = 2,
        Happy = 3,
        Empty = 4,
        Filled = 5,
        Wet = 6,
        OneLiquid = 7,
        TwoLiquids = 8,
        Mixed = 9,
        Locked = 10,
        Open = 11,
        OpenLeaking = 12,
        Left = 13,
        Right = 14,
        Middle = 15,
        TopOpen = 16,
        BottomOpen = 17,
        Horizontal = 18,
        Vertical = 19,
        HorizontalOnly = 20,
        Forward = 21,
        Reverse = 22,
        Idle = 23,
        WaitingOne = 24,
        Done = 25,
        Gas = 26,
        Petrol = 27,
        Soap = 28,
        /// <summary>Khách nhận nhầm chất.</summary>
        Wrong = 29,
    }

    public static class ElementStates
    {
        static readonly Dictionary<string, ElementState> s_byId = Build();

        static Dictionary<string, ElementState> Build()
        {
            var d = new Dictionary<string, ElementState>(StringComparer.OrdinalIgnoreCase);
            foreach (ElementState s in Enum.GetValues(typeof(ElementState))) if (s != ElementState.None) d[IdOf(s)] = s;
            return d;
        }

        /// <summary>"open_leaking" → OpenLeaking. Id lạ hoặc rỗng = None.</summary>
        public static ElementState Of(string id) => !string.IsNullOrEmpty(id) && s_byId.TryGetValue(id, out var s) ? s : ElementState.None;

        /// <summary>OpenLeaking → "open_leaking", None → "".</summary>
        public static string IdOf(ElementState state)
        {
            if (state == ElementState.None) return "";
            if (state == ElementState.Petrol) return ElementIds.Xang;   // id chất trong file level
            var sb = new System.Text.StringBuilder();
            foreach (char c in state.ToString())
            {
                if (char.IsUpper(c) && sb.Length > 0) sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }
    }
}
