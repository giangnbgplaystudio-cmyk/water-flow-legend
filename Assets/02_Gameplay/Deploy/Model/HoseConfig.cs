using UnityEngine;

namespace WaterFlow
{
    /// <summary>Hose feel the designer tunes: Res/Data/HoseConfig.asset. Changes made during Play work at once.</summary>
    [CreateAssetMenu(fileName = "HoseConfig", menuName = "Water Flow/Hose Config")]
    public class HoseConfig : ScriptableObject
    {
        // Flow Legends: 2.1 - 2.5 pipe widths between the plug and its port, on boards with wider gaps
        [Range(0.3f, 6f), Tooltip("Tầm hút của đầu vòi, tính bằng bề ngang ống (1 ô bàn = 5). Miệng ống trong tầm này thì nhấp nháy, thả tay là cắm vào.")]
        public float snapRange = 1.5f;
        [Tooltip("Bật: lúc kéo vòi, mọi miệng ống vòi với tới đều nhấp nháy, kể cả ở xa. Tắt: chỉ miệng ống sẽ cắm vào nhấp nháy (như Flow Legends).")]
        public bool blinkFarPorts = false;
        // Flow Legends: WaterFlowController._drainSpeedModifier = 1.2
        [Range(0.2f, 5f), Tooltip("Tốc độ nước rút đi so với lúc chảy vào. Nhỏ hơn thì rút chậm hơn.")]
        public float drainSpeed = 1.2f;
    }
}
