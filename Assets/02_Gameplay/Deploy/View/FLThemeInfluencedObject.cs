using UnityEngine;

namespace FlowLegend
{
    /// <summary>ThemeInfo_1 (resources.assets pid 413787) — the theme a new player gets on level 1
    /// (Data_Themes.themesUnlockOrder = [1,2,3,4,5], RECOVERED). Full table: exported/unity/themes/themeinfos.json.</summary>
    public static class FLTheme
    {
        public static readonly Color HoseColor = new Color(0f, 0.462745f, 0.007843f, 1f);
        public static readonly Color HoseSecondColor = new Color(0.298039f, 0.992157f, 0.184314f, 1f);
        public static readonly Color HoseOutlineColor = new Color(0.015686f, 0.282353f, 0.019608f, 1f);
        public static readonly Color HoseShadowColor = new Color(0.25490198f, 0.30980393f, 0.44705883f, 1f);
        public static readonly Color PipeShadowColor = new Color(0.25490198f, 0.30980393f, 0.44705883f, 1f);
        public const float BackWallZ = 50f;   // RECOVERED literal 0x42480000 @0x111DB0C
    }

    /// <summary>
    /// Port of ThemeInfluencedObject.SetThemeValues (@0x111D8D4). Theme 1 swaps in the same materials the prefabs already
    /// carry (Background_Basement_1, PlumberAtlas_Theme_1, PlumberAtlas_Theme_Specular_1, wall_bathroom_texture_6), so only
    /// the runtime colour / offset / position changes are applied here. Hose colours are set on the shared material
    /// (builder bakes them, as the original writes them onto TubeMaterial's sharedMaterial).
    /// Property ids from the ctor @0x111F3E4: PipeShadowColorId = _OutlineColor, PipeShadowOffsetId = _OutlineRange.
    /// </summary>
    public class FLThemeInfluencedObject : MonoBehaviour
    {
        public enum Type
        {
            None = 0, BackWall = 1, WallBricks = 2, Floor = 3, Bathroom = 4, Hose = 5, Connector = 6, Pipe = 7, SpecialRoom = 8,
            UniversalShadowItem = 9, PipeConnector = 10, Valve = 11, SpecialPipeShadow = 12, ChangeableItem = 18
        }

        public Type type;
        public bool isNoMaterial;

        static readonly int OutlineColor = Shader.PropertyToID("_OutlineColor");
        static readonly int OutlineRange = Shader.PropertyToID("_OutlineRange");
        static readonly int ShadowColor = Shader.PropertyToID("_ShadowColor");

        void Awake() => Apply();

        public void Apply()
        {
            if (type == Type.BackWall)
            {
                var p = transform.position;
                transform.position = new Vector3(p.x, p.y, FLTheme.BackWallZ);
            }
            if (isNoMaterial || type == Type.Hose || type == Type.ChangeableItem || type == Type.WallBricks) return;

            var r = GetComponent<Renderer>();
            if (!r) return;
            var mpb = new MaterialPropertyBlock();
            int n = r.sharedMaterials.Length;
            // per-material-index blocks: FLPipe.ApplyView later reads its index block back and keeps these values
            for (int i = 0; i < n; i++)
            {
                r.GetPropertyBlock(mpb, i);
                mpb.SetColor(OutlineColor, FLTheme.PipeShadowColor);
                if (type == Type.Floor) mpb.SetFloat(OutlineRange, 0f);                       // floor casts no shadow
                if (type == Type.Pipe || type == Type.SpecialPipeShadow) mpb.SetColor(ShadowColor, FLTheme.PipeShadowColor); // PipeFlowViewHandler.SetShadowColor
                r.SetPropertyBlock(mpb, i);
            }
        }
    }
}
