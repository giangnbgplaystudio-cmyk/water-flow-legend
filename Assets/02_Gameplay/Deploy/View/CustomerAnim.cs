using Spine.Unity;
using UnityEngine;

namespace WaterFlow
{
    public enum CustomerMood { None, Idle, Win, Lose }

    /// <summary>Anim Spine của khách, nằm trên root của prefab cạnh ElementView. Bên art đặt tên anim mỗi khách một kiểu nên tên được chọn ở đây.
    /// Khách không có component này thì vẫn đổi hai tranh waiting / happy như thường.</summary>
    [DisallowMultipleComponent]
    public class CustomerAnim : MonoBehaviour
    {
        public SkeletonAnimation skeleton;

        [Header("Idle: đang chờ nước")]
        [SpineAnimation(dataField: nameof(skeleton))] public string idle = "";
        public bool idleLoop = true;
        [Header("Pre-win: nước đang đổ vào, chạy một lần rồi sang win (không có thì bỏ trống)")]
        [SpineAnimation(dataField: nameof(skeleton))] public string preWin = "";
        [Tooltip("Dài hơn mức này (giây) thì chạy nhanh lên cho vừa. Thẻ PERFECT đợi hết đoạn này.")]
        [Min(0.1f)] public float preWinTime = 1.5f;
        [Header("Win: đã có nước")]
        [SpineAnimation(dataField: nameof(skeleton))] public string win = "";
        public bool winLoop = true;
        [Header("Lose: hết giờ mà chưa có nước")]
        [SpineAnimation(dataField: nameof(skeleton))] public string lose = "";
        [Tooltip("Tắt: chạy một lần rồi đứng ở hình cuối.")]
        public bool loseLoop;

        [Tooltip("Giây chuyển từ anim này sang anim kia.")]
        [Min(0f)] public float mix = 0.15f;

        CustomerMood _mood;
        Spine.TrackEntry _fill;

        /// <summary>Đang chạy pre-win.</summary>
        public bool Filling => _fill != null && skeleton && skeleton.AnimationState != null && skeleton.AnimationState.GetCurrent(0) == _fill && !_fill.IsComplete;

        public string NameOf(CustomerMood m) => m == CustomerMood.Win ? win : m == CustomerMood.Lose ? lose : idle;
        public bool LoopOf(CustomerMood m) => m == CustomerMood.Win ? winLoop : m == CustomerMood.Lose ? loseLoop : idleLoop;

        void Start() { if (_mood == CustomerMood.None) Show(CustomerMood.Idle); }

        /// <summary>Đang ở anim đó rồi thì để chạy tiếp. Đã thua thì giữ anim thua tới khi màn được dựng lại. false = không có anim để chạy.</summary>
        public bool Show(CustomerMood mood)
        {
            if (mood == _mood || _mood == CustomerMood.Lose) return true;
            if (!skeleton) return false;
            skeleton.Initialize(false);
            if (!skeleton.valid) return false;
            string name = NameOf(mood);
            var anim = string.IsNullOrEmpty(name) ? null : skeleton.Skeleton.Data.FindAnimation(name);
            if (anim == null)
            {
                if (!string.IsNullOrEmpty(name)) Debug.LogWarning("[CustomerAnim] " + this.name + ": file Spine không có anim " + name, this);
                return false;   // giữ anim đang chạy
            }
            bool first = _mood == CustomerMood.None;
            _mood = mood;
            var fill = mood == CustomerMood.Win && !first && !string.IsNullOrEmpty(preWin) ? skeleton.Skeleton.Data.FindAnimation(preWin) : null;
            var entry = skeleton.AnimationState.SetAnimation(0, fill ?? anim, fill == null && LoopOf(mood));
            _fill = fill != null ? entry : null;
            if (fill != null)
            {
                entry.TimeScale = Mathf.Max(1f, fill.Duration / preWinTime);
                skeleton.AnimationState.AddAnimation(0, anim, LoopOf(mood), 0f).MixDuration = mix;
            }
            entry.MixDuration = first ? 0f : mix;
            if (first) { skeleton.Update(0f); skeleton.LateUpdate(); }   // khỏi lộ dáng gốc một khung hình
            return true;
        }

        /// <summary>null = đúng, khác null = sai ở đâu.</summary>
        public string Issue()
        {
            if (!skeleton || !skeleton.skeletonDataAsset) return "CustomerAnim chưa gắn file Spine";
            var data = skeleton.skeletonDataAsset.GetSkeletonData(true);
            if (data == null) return "file Spine " + skeleton.skeletonDataAsset.name + " không đọc được";
            if (string.IsNullOrEmpty(idle)) return "CustomerAnim chưa chọn anim idle";
            foreach (var n in new[] { idle, preWin, win, lose })
                if (!string.IsNullOrEmpty(n) && data.FindAnimation(n) == null) return "file Spine không có anim " + n;
            return null;
        }
    }
}
