using System.IO;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>
    /// Bình có art thật: part thân bình (tank_&lt;chất&gt;.png, bình rỗng) có thêm 2 con cùng khổ canvas:
    /// Liquid (tank_&lt;chất&gt;_fill.png, material Liquid/tank_&lt;chất&gt;.mat vẽ nước động) và Label (tank_&lt;chất&gt;_label.png, tem dán đè lên nước).
    /// Chất chưa có file _fill thì thân bình giữ nguyên một sprite.
    /// </summary>
    internal static class TankArt
    {
        public const string Liquid = "Liquid", Label = "Label";

        static string Png(string id, string suffix = "") => ElementBuilder.SpriteRoot + "/" + SpriteOf(id, suffix);

        /// <summary>Source/TankGas/tank_gas.png, tính từ thư mục Sprites; folder trùng tên với Prefabs/Sources.</summary>
        public static string SpriteOf(string id, string suffix = "") => "Source/Tank" + ElementBuilder.Pascal(id) + "/tank_" + id + suffix + ".png";
        static string MaterialPath(string id) => ElementBuilder.SpriteRoot + "/Liquid/tank_" + id + ".mat";

        /// <summary>"TankBody_gas" / "CornerTankBody_gas" / "MidTankBody_gas" → "gas" khi chất đó có art thật, không thì null.</summary>
        public static string IdOf(string partId)
        {
            int at = partId.IndexOf("TankBody_", System.StringComparison.Ordinal);
            if (at < 0) return null;
            string id = partId.Substring(at + "TankBody_".Length);
            return File.Exists(Png(id, "_fill")) ? id : null;
        }

        public static void Dress(GameObject body, string id)
        {
            var sr = body.GetComponent<SpriteRenderer>();
            Child(sr, Liquid, Import(id, "_fill", sr.sprite), 1).sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(id));
            Child(sr, Label, Import(id, "_label", sr.sprite), 2);
        }

        static SpriteRenderer Child(SpriteRenderer body, string name, Sprite sprite, int above)
        {
            var t = body.transform.Find(name);
            if (!t) { t = new GameObject(name).transform; t.SetParent(body.transform, false); }
            var sr = t.GetComponent<SpriteRenderer>();
            if (!sr) sr = t.gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingLayerID = body.sortingLayerID; sr.sortingOrder = body.sortingOrder + above;
            return sr;
        }

        /// <summary>Cùng PPU và pivot với thân bình; _fill là dữ liệu cho shader nên không nén, giữ nguyên RGB ngoài vùng alpha.</summary>
        static Sprite Import(string id, string suffix, Sprite body)
        {
            string path = Png(id, suffix);
            if (!File.Exists(path)) return null;
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            bool data = suffix == "_fill";
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            var pivot = new Vector2(body.pivot.x / body.rect.width, body.pivot.y / body.rect.height);
            if (ti.textureType != TextureImporterType.Sprite || s.spritePixelsPerUnit != body.pixelsPerUnit || Vector2.Distance(s.spritePivot, pivot) > 1e-4f
                || s.spriteMeshType != SpriteMeshType.FullRect || ti.alphaIsTransparency == data)
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.ReadTextureSettings(s);
                s.spriteMode = (int)SpriteImportMode.Single;
                s.spritePixelsPerUnit = body.pixelsPerUnit;
                s.spriteAlignment = (int)SpriteAlignment.Custom; s.spritePivot = pivot;
                s.spriteMeshType = SpriteMeshType.FullRect;
                s.mipmapEnabled = false; s.alphaIsTransparency = !data;
                ti.SetTextureSettings(s);
                if (data) ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
