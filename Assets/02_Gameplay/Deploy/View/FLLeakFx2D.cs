using DG.Tweening;
using UnityEngine;

namespace FlowLegend
{
    /// <summary>
    /// PlumberRush leak extras, authored in VFX_Hose_Water_PR / VFX_Pipe_Water_PR (copies of the original leak VFX: muzzle
    /// streaks, drops, puddles - recoloured to the demo cyan / white and scaled to the new pipe width): a red o_line glow
    /// around the open coupler and a "!" badge. The prefab is spawned under the open end (FLVfxAudio.StartLeak); on Start
    /// this places glow and badge in world units around that end and starts their pulse; once <see cref="spray"/> stops
    /// emitting (leak stopped) both hide while the live particles finish.
    /// </summary>
    public class FLLeakFx2D : MonoBehaviour
    {
        public SpriteRenderer glow, badge;
        [Tooltip("World scale of the glow / badge art (art PPU 140 -> demo scale).")] public float artScale = 140f / 50.73f;
        public Vector2 badgeOffset = new Vector2(0.55f, 0.45f);   // (side, out)
        [Tooltip("Main spray: when it stops emitting (leak stopped) glow and badge go at once; live particles finish.")]
        public ParticleSystem spray;
        [Tooltip("Plumber Rush per-liquid leaks: also run the FL metaball liquid stream (water only; its colour is global).")]
        public bool liquidStream = true;
        [Tooltip("Plumber Rush: leak archetype this prefab was built from (water / gas / xang / soap).")]
        public string archetype = "water";

        void LateUpdate()
        {
            if (!spray || spray.isEmitting) return;
            if (glow) glow.enabled = false;
            if (badge) badge.enabled = false;
        }

        void Start()
        {
            var end = transform.parent;
            if (!end) return;
            var owner = TopSprite(end);
            // Plumber Rush: the leak anchor is an empty child of the open mouth sprite -> glow around that sprite
            if (!owner && end.parent) owner = end.parent.GetComponent<SpriteRenderer>();
            Vector3 up = end.up;
            Vector3 side = new Vector3(-up.y, up.x, 0f);
            if (side.y < 0f) side = -side;
            int layer = owner ? owner.sortingLayerID : 0, order = owner ? owner.sortingOrder : 0;

            if (glow && glow.sprite && owner && owner.sprite)
            {
                var ot = owner.transform;
                glow.transform.SetPositionAndRotation(ot.TransformPoint(owner.sprite.bounds.center - glow.sprite.bounds.center), ot.rotation);
                SetWorldScale(glow.transform, Mathf.Abs(ot.lossyScale.x));
                glow.sortingLayerID = layer; glow.sortingOrder = order + 1;
                glow.transform.DOScale(glow.transform.localScale * 1.08f, 0.35f).SetLoops(-1, LoopType.Yoyo).SetLink(gameObject);
            }
            if (badge && badge.sprite)
            {
                badge.transform.SetPositionAndRotation(end.position + up * badgeOffset.y + side * badgeOffset.x + Vector3.back * 0.01f, Quaternion.identity);
                SetWorldScale(badge.transform, artScale * 1.1f);
                badge.sortingLayerID = layer; badge.sortingOrder = order + 3;
                badge.transform.DOScale(badge.transform.localScale * 1.15f, 0.3f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine).SetLink(gameObject);
            }
        }

        static Vector3 WorldToLocal(Transform t, float world)
        {
            var p = t.parent ? t.parent.lossyScale : Vector3.one;
            return new Vector3(world / Mathf.Max(1e-4f, Mathf.Abs(p.x)), world / Mathf.Max(1e-4f, Mathf.Abs(p.y)), 1f);
        }

        static void SetWorldScale(Transform t, float world) => t.localScale = WorldToLocal(t, world);

        SpriteRenderer TopSprite(Transform t)
        {
            SpriteRenderer best = null;
            foreach (var r in t.GetComponentsInChildren<SpriteRenderer>(false))
            {
                if (!r.enabled || r.transform.IsChildOf(transform)) continue;
                if (!best) { best = r; continue; }
                int lv = SortingLayer.GetLayerValueFromID(r.sortingLayerID), bv = SortingLayer.GetLayerValueFromID(best.sortingLayerID);
                if (lv > bv || (lv == bv && r.sortingOrder > best.sortingOrder)) best = r;
            }
            return best;
        }
    }
}
