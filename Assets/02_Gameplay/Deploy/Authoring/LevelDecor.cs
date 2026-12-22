#if UNITY_EDITOR
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Kĩ sư hoặc sàn trong tab Scene của Level Editor. Transform là chỗ đứng: kĩ sư = giữa hai chân, sàn = giữa mép trên.
    /// Chưa ai kéo thì tự đứng theo bồn như trong game. Chỉ có trong Editor, không vào bản build.
    /// </summary>
    [SelectionBase, DisallowMultipleComponent, AddComponentMenu("")]
    public class LevelDecor : MonoBehaviour
    {
        public bool isFloor;
        /// <summary>false = đang ở chỗ tự động.</summary>
        public bool placed;
        /// <summary>Chỗ tự động lần gần nhất; transform khác đi là người dùng vừa kéo.</summary>
        public Vector3 autoPos, autoScale = Vector3.one;
    }
}
#endif
