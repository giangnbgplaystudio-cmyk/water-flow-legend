#if UNITY_EDITOR
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Một mảnh (ống, bình, bồn, khách) đang đặt trong tab Scene của Level Editor. Vị trí và góc xoay lấy từ transform
    /// (1 đơn vị = 1 ô, z = -90 × rot), phần còn lại nằm trong <see cref="data"/>. Chỉ có trong Editor, không vào bản build.
    /// </summary>
    [SelectionBase, DisallowMultipleComponent, AddComponentMenu("")]
    public class LevelPiece : MonoBehaviour
    {
        public ElementData data = new ElementData();

        /// <summary>Khách: đưa đúng chất này tới là xong (thắng khi mọi khách đều xong). Khách pha cần thêm chất thứ hai.</summary>
        public LiquidType Need => NeedAt(0);
        public LiquidType NeedMix => NeedAt(1);
        LiquidType NeedAt(int i) => data.recipe != null && i < data.recipe.Count ? LiquidTable.TypeOf(data.recipe[i]) : LiquidType.None;

        /// <summary>Scale của object Picture trong prefab khách (1 = tranh rộng một ô), không tính ống. File level: ElementData.width.</summary>
        public float PictureScale => data.width;

        /// <summary>Khách mở từ level kiểu cũ (khung trên / giữa tầng): dữ liệu gốc và chỗ đứng lúc mở. Chưa dời thì lưu lại y như gốc.
        /// oldCount: số khách trong khung trên lúc mở, 0 = khách giữa tầng.</summary>
        [HideInInspector] public ElementData old = new ElementData();
        [HideInInspector] public int oldCount;
        [HideInInspector] public Vector3 oldAt;   // x, y, bề ngang

        /// <summary>Cỡ prefab đang vẽ (1 = một ô), theo scale người dùng đặt ở root prefab; miệng ống xa tâm ra theo. Khách: miệng đứng yên.</summary>
        [System.NonSerialized] public float size;
        /// <summary>Mỗi miệng: khấc dời được (dưới nó là đoạn ống thẳng). Đặt lúc dựng hình (SceneBoard).</summary>
        [System.NonSerialized] public bool[] slidable;
        float MouthScale => size > 0f && !ElementKinds.IsCustomer(data.kind) ? size : 1f;

        public Vector2 Pos => transform.localPosition;
        public int Rot => Dir.Mod4(Mathf.RoundToInt(-transform.localEulerAngles.z / 90f));

        public Vector2 PortPos(int port)
        {
            var p = data.ports[port];
            return transform.localPosition + transform.localRotation * (new Vector3(p.dx, p.dy, 0f) * MouthScale);
        }

        /// <summary>Hướng miệng quay ra ngoài.</summary>
        public Vector2 PortDir(int port)
        {
            int d = data.ports[port].dir;
            return transform.localRotation * new Vector3(Dir.Dx(d), Dir.Dy(d), 0f);
        }
    }
}
#endif
