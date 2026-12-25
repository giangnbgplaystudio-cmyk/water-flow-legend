using System.Collections.Generic;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// The two shadows the ref art has on the pipework:
    ///  - <see cref="AddDrop"/>: a drop shadow under every pipe / joint / cap, the sprite drawn once more as a flat
    ///    silhouette moved down in world space (WaterFlow/SpriteShadow2D) and sorted below all pipe art. It is a child
    ///    of the sprite it belongs to, so it turns with the joint and is switched with the element's state.
    ///  - <see cref="AddShade"/>: the little contact shadow a collar (pipe_mouth / flange / hose plug) throws on the
    ///    pipe running into it (Sprites/Pipe/Basic/pipe_shade.png), between one joint and the next.
    /// Both are named <see cref="Name"/> / <see cref="ShadeName"/> so the geometry passes of BoardView (obstacles,
    /// overlap and clearance checks, the liquid in the pipes) can skip them: they are paint, not pipe.
    /// </summary>
    public static class PipeShadow
    {
        public const string Name = "Shadow", ShadeName = "Shade";

        /// <summary>Hose shadow colour (TubeShader _ShadowColor, see the hose_*.mat): the pipes use the same one.
        /// MEASURED on the ref (demo_2, 1080 wide, pipes 54 px = the art 1:1): the darkest shadow pixel next to a pipe is
        /// 45 below the background of 254,234,227, which is this colour at a = 0.26.</summary>
        public static readonly Color DefaultColor = new Color(0.254902f, 0.309804f, 0.447059f, 0.22f);

        /// <summary>Part objects that cast a drop shadow: the pipework itself (not the liquid in it, not the knobs).</summary>
        static readonly HashSet<string> Casters = new HashSet<string>
        {
            "part_pipe_straight", "part_pipe_elbow", "part_pipe_elbow_short", "part_pipe_elbow_long",
            "part_pipe_mouth", "part_pipe_flange", "part_end_cap_x", ElementPart.Spout, ElementPart.SpoutCollar,
            "part_joint_t_body", "part_joint_t_short", "part_joint_t_long", "part_joint_cross_body", "part_joint_cross_long",
            "part_hose_plug_green", "part_hose_plug_purple",
            "part_mix_bulb_empty", "part_mix_bulb_one_liquid", "part_mix_bulb_mixed",
            "part_cross_floor_empty", "part_cross_floor_filled",
        };

        public static bool Is(Component c) => c && (c.name == Name || c.name == ShadeName);

        /// <summary>Object name without the " (1)" Unity adds to a second instance of the same part in one prefab.</summary>
        static string BaseName(string n)
        {
            int i = n.IndexOf(" (");
            return i > 0 ? n.Substring(0, i) : n;
        }

        /// <summary>
        /// Adds the drop shadow of every pipe sprite under <paramref name="root"/>. Call it LAST, after ShortenArms and
        /// after the PipeWater of the element: the shadow copies the sprite and the tiled size as they are then, and
        /// neither pass must see the shadow renderers.
        /// MEASURED on the ref (demo_2): the shadow is NOT a silhouette shoved downwards - it is the silhouette grown
        /// by <paramref name="grow"/> on EVERY side and dropped only a little, so a pipe shows ~0 px of it above,
        /// ~3 px either side and ~6 px below. The grow is done here (local scale about the art's own centre, which
        /// keeps a tiled pipe one tile high); the drop is world-space in the shader, so a turned part keeps it under.
        /// </summary>
        /// <param name="grow">How far (prefab units) the shadow sticks out past the art on every side.</param>
        public static void AddDrop(GameObject root, Material mat, Color color, int order, float grow)
        {
            if (!root || !mat) return;
            foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
                if (Casters.Contains(BaseName(sr.name))) AddDrop(sr, mat, color, order, grow);
        }

        /// <summary>Drop shadow of one sprite (the collars of a hose).</summary>
        public static void AddDrop(SpriteRenderer sr, Material mat, Color color, int order, float grow)
        {
            if (!mat || !sr || !sr.sprite || sr.transform.Find(Name)) return;
            var go = new GameObject(Name);
            go.transform.SetParent(sr.transform, false);
            go.layer = sr.gameObject.layer;
            var s = go.AddComponent<SpriteRenderer>();
            s.sprite = sr.sprite;
            s.drawMode = sr.drawMode;
            if (sr.drawMode != SpriteDrawMode.Simple) s.size = sr.size;
            s.flipX = sr.flipX; s.flipY = sr.flipY;
            s.sharedMaterial = mat;
            s.color = color;
            s.sortingLayerID = sr.sortingLayerID;
            s.sortingOrder = order;
            Grow(go.transform, sr, grow);
        }

        /// <summary>Scales the shadow so it sticks out <paramref name="grow"/> past the art on every side, about the
        /// art's own centre (the renderer scales about its pivot, which is off centre on most of the pipe parts).</summary>
        static void Grow(Transform t, SpriteRenderer src, float grow)
        {
            if (grow <= 0f) return;
            Vector2 size, centre;
            if (src.drawMode == SpriteDrawMode.Simple)
            {
                size = src.sprite.bounds.size;
                centre = src.sprite.bounds.center;
            }
            else
            {
                // tiled / sliced: the drawn rect is sr.size laid out around the sprite's pivot
                size = src.size;
                var r = src.sprite.rect;
                Vector2 pn = new Vector2(src.sprite.pivot.x / r.width, src.sprite.pivot.y / r.height);
                centre = new Vector2((0.5f - pn.x) * size.x, (0.5f - pn.y) * size.y);
            }
            if (size.x <= 1e-5f || size.y <= 1e-5f) return;
            var k = new Vector3((size.x + 2f * grow) / size.x, (size.y + 2f * grow) / size.y, 1f);
            t.localScale = k;
            t.localPosition = new Vector3(centre.x * (1f - k.x), centre.y * (1f - k.y), 0f);
        }

        /// <summary>
        /// Contact shadow beside a collar (<paramref name="collar"/>: its sprite, X along the pipe). It lies UNDER the collar:
        /// measured from the edge of the drawn art, <paramref name="reach"/> of it shows and the rest is tucked beneath,
        /// so there is never a gap between the two.
        /// </summary>
        /// <param name="side">-1 / +1: the end of the collar (along its X) it shows at. A port points +X out of its pipe: -1.</param>
        /// <param name="scale">Prefab units of the pipe art in units of the collar.</param>
        public static void AddShade(Transform collar, Sprite shade, float alpha, float reach, int side, float scale = 1f)
        {
            if (!collar || !shade) return;
            // a port without collar art (the mixing bulb's bare ports) has nothing to throw the shadow
            var sr = collar.GetComponent<SpriteRenderer>();
            if (!sr || !sr.sprite) return;
            var go = new GameObject(ShadeName);
            go.transform.SetParent(collar, false);
            go.layer = collar.gameObject.layer;
            var b = sr.sprite.bounds;
            float edge = side < 0 ? b.min.x : b.max.x;
            // z just in front of the pipe: with the same sorting order the nearer sprite is drawn last, so the shade
            // lands on top of the pipe AND of the liquid in it, but still under the collar (one order above).
            go.transform.localPosition = new Vector3(edge + side * (reach - shade.bounds.extents.x) * scale, b.center.y, -0.001f);
            go.transform.localScale = Vector3.one * scale;
            var s = go.AddComponent<SpriteRenderer>();
            s.sprite = shade; s.flipX = side > 0;
            s.color = new Color(1f, 1f, 1f, alpha);
            s.sortingLayerID = sr.sortingLayerID;
            s.sortingOrder = sr.sortingOrder - 1;
        }
    }
}
