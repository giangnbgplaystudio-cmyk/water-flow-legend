using UnityEngine;

namespace WaterFlow
{
    /// <summary>Hose feel the designer tunes: Res/Data/HoseConfig.asset. Changes made during Play work at once.</summary>
    [CreateAssetMenu(fileName = "HoseConfig", menuName = "Water Flow/Hose Config")]
    public class HoseConfig : ScriptableObject
    {
        [Range(0.3f, 6f), Tooltip("Tầm hút của đầu vòi sang hai bên và phía sau miệng ống, tính bằng bề ngang ống (1 ô bàn = 5). Miệng ống trong tầm thì nhấp nháy, đầu vòi quay nhìn về nó, thả tay là cắm vào.")]
        public float snapRange = 1.5f;
        // MEASURED on a Flow Legends recording: the zone of a mouth is a box, 1.6 pipe widths to either side and 3 - 4 out in front
        [Range(0.3f, 6f), Tooltip("Tầm hút ở phía trước miệng ống (hướng ống mở ra), tính bằng bề ngang ống. Lớn hơn thì đầu vòi nhìn về khấc từ xa hơn.")]
        public float snapAhead = 3.2f;
        [Tooltip("Bật: lúc kéo vòi, mọi miệng ống vòi với tới đều nhấp nháy, kể cả ở xa. Tắt: chỉ miệng ống sẽ cắm vào nhấp nháy (như Flow Legends).")]
        public bool blinkFarPorts = false;
        // Flow Legends: WaterFlowController._drainSpeedModifier = 1.2
        [Range(0.2f, 5f), Tooltip("Tốc độ nước rút đi so với lúc chảy vào. Nhỏ hơn thì rút chậm hơn.")]
        public float drainSpeed = 1.2f;
    }
}
