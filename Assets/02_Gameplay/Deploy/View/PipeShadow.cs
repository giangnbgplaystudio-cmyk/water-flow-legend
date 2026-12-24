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

        /// <summary>Hose shadow colour (TubeShader _ShadowColor, see the hose_*.mat): the pipes use the same one.</summary>
        public static readonly Color DefaultColor = new Color(0.254902f, 0.309804f, 0.447059f, 0.35f);

        /// <summary>Part objects that cast a drop shadow: the pipework itself (not the liquid in it, not the knobs).</summary>
        static readonly HashSet<string> Casters = new HashSet<string>
        {
            "part_pipe_straight", "part_pipe_elbow", "part_pipe_elbow_short",
            "part_pipe_mouth", "part_pipe_flange", "part_end_cap_x",
            "part_joint_t_body", "part_joint_t_short", "part_joint_cross_body",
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
        /// </summary>
        public static void AddDrop(GameObject root, Material mat, Color color, int order)
        {
            if (!root || !mat) return;
            foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (!sr.sprite || !Casters.Contains(BaseName(sr.name))) continue;
                if (sr.transform.Find(Name)) continue;   // already done (a rebuilt board reuses nothing, but be safe)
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
            }
        }

        /// <summary>
        /// Contact shadow on the pipe just inside a collar. <paramref name="mouth"/> is a port transform (+X points out
        /// of the pipe), so the shade sits at -X of it, over the pipe and under the collar.
        /// </summary>
        /// <param name="inset">Distance (prefab units) from the mouth pivot to the near edge of the shade.</param>
        public static SpriteRenderer AddShade(Transform mouth, Sprite shade, float alpha, float inset)
        {
            if (!mouth || !shade) return null;
            var old = mouth.Find(ShadeName);
            if (old) return old.GetComponent<SpriteRenderer>();
            // a port without collar art (the mixing bulb's bare ports) has nothing to throw the shadow
            var sr = mouth.GetComponent<SpriteRenderer>();
            if (!sr || !sr.sprite) return null;
            var go = new GameObject(ShadeName);
            go.transform.SetParent(mouth, false);
            go.layer = mouth.gameObject.layer;
            // z just in front of the pipe: with the same sorting order the nearer sprite is drawn last, so the shade
            // lands on top of the pipe AND of the liquid in it, but still under the collar (one order above).
            go.transform.localPosition = new Vector3(-(inset + shade.bounds.extents.x), 0f, -0.001f);
            var s = go.AddComponent<SpriteRenderer>();
            s.sprite = shade;
            s.color = new Color(1f, 1f, 1f, alpha);
            s.sortingLayerID = sr.sortingLayerID;
            s.sortingOrder = sr.sortingOrder - 1;
            return s;
        }
    }
}
