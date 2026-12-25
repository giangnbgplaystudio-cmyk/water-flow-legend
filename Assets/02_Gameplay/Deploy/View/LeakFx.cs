using DG.Tweening;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Leak extras, authored in VFX_Hose_Water / VFX_Pipe_Water and the vfx_leak_&lt;liquid&gt; prefabs: a red o_line glow
    /// around the open coupler (follows its sprite, blinks by alpha) and an optional "!" badge (showBadge, off). The prefab is spawned under the open end (VfxAudio.StartLeak); on Start
    /// this places glow and badge in world units around that end and starts their pulse; once <see cref="spray"/> stops
    /// emitting (leak stopped) both hide while the live particles finish.
    /// </summary>
    public class LeakFx : MonoBehaviour
    {
        public SpriteRenderer glow, badge;
        [Tooltip("Show the pulsing \"!\" badge beside the leaking end.")] public bool showBadge;
        [Tooltip("Show the pulsing red ring around the leaking end. Off: the ref art leaves the open end clean.")]
        public bool showGlow;
        [Tooltip("World scale of the glow / badge art (art PPU 140 -> demo scale).")] public float artScale = 140f / 50.73f;
        public Vector2 badgeOffset = new Vector2(0.55f, 0.45f);   // (side, out)
        [Tooltip("Main spray: when it stops emitting (leak stopped) glow and badge go at once; live particles finish.")]
        public ParticleSystem spray;
        [Tooltip("Per-liquid leaks: also run the metaball liquid stream (water only; its colour is global).")]
        public bool liquidStream = true;

        [Tooltip("One prefab for both open ends. Spray root and how far it moves along the axis at a rigid pipe mouth (pipe -0.2, hose -0.956).")]
        public Transform sprayRoot;
        public float pipeShift = 0.756f;

        [Tooltip("Root of the authored layers. +Y = out of the open end, 1 unit = width of the mouth.")]
        public Transform aim;

        void Awake() { if (badge) badge.enabled = showBadge; if (glow) glow.enabled = showGlow; }

        /// <summary>Called right after spawning, before the particles play.</summary>
        public void OnSpawn(bool pipeMouth)
        {
            if (pipeMouth && sprayRoot) sprayRoot.localPosition += new Vector3(pipeShift, 0f, 0f);
            var end = transform.parent;
            if (!aim || !end) return;
            var owner = TopSprite(end);
            if (!owner && end.parent) owner = end.parent.GetComponent<SpriteRenderer>();
            float width = owner && owner.sprite ? owner.sprite.bounds.size.y * Mathf.Abs(owner.transform.lossyScale.y) : 1f;
            Vector3 up = end.up; up.z = 0f;
            aim.SetPositionAndRotation(end.position + up.normalized * Rim(owner, end.position, up.normalized), Quaternion.Euler(0f, 0f, Mathf.Atan2(-up.x, up.y) * Mathf.Rad2Deg));
            SetWorldScale(aim, width);
            aim.localScale = Vector3.one * Mathf.Abs(aim.localScale.x);   // layers are tilted onto Z: keep the scale uniform
        }

        /// <summary>The same layers as the stream of a customer's spout: they start exactly at the anchor. width: world, of the opening.</summary>
        public void OnShower(float width)
        {
            var end = transform.parent;
            if (!aim || !end) return;
            Vector3 up = end.up;
            aim.SetPositionAndRotation(end.position, Quaternion.Euler(0f, 0f, Mathf.Atan2(-up.x, up.y) * Mathf.Rad2Deg));
            SetWorldScale(aim, width);
            aim.localScale = Vector3.one * Mathf.Abs(aim.localScale.x);
        }

        /// <summary>How far the outer edge of the collar art lies in front of <paramref name="from"/>: the liquid starts there,
        /// outside the opening, and not behind the collar where it would well up around its sides.</summary>
        static float Rim(SpriteRenderer collar, Vector3 from, Vector3 outward)
        {
            if (!collar || !collar.sprite) return 0f;
            var b = collar.sprite.bounds;
            var t = collar.transform;
            Vector3 half = Vector3.Scale(b.extents, new Vector3(1f, 1f, 0f));
            return Vector3.Dot(t.TransformPoint(b.center) - from, outward)
                + Mathf.Abs(Vector3.Dot(t.TransformVector(new Vector3(half.x, 0f)), outward)) + Mathf.Abs(Vector3.Dot(t.TransformVector(new Vector3(0f, half.y)), outward));
        }

        SpriteRenderer _owner;
        /// <summary>The hole of the glow is as big as the coupler; a little smaller here so its edge always lies on the coupler's
        /// dark outline and no background shows between them.</summary>
        const float GlowFit = 0.96f;

        /// <summary>Glow exactly around the coupler as it is drawn now (the coupler sways, turns and pulses).</summary>
        void FitGlow()
        {
            if (!glow || !_owner || !_owner.sprite) return;
            var ot = _owner.transform;
            glow.transform.rotation = ot.rotation;
            SetWorldScale(glow.transform, Mathf.Abs(ot.lossyScale.x) * GlowFit);
            glow.transform.position += ot.TransformPoint(_owner.sprite.bounds.center) - glow.transform.TransformPoint(glow.sprite.bounds.center);
        }

        void LateUpdate()
        {
            if (!showGlow) return;
            FitGlow();
            if (!spray || spray.isEmitting) return;
            if (glow) glow.enabled = false;
            if (badge) badge.enabled = false;
        }

        void Start()
        {
            var end = transform.parent;
            if (!end) return;
            var owner = TopSprite(end);
            // the leak anchor is an empty child of the open mouth sprite -> glow around that sprite
            if (!owner && end.parent) owner = end.parent.GetComponent<SpriteRenderer>();
            Vector3 up = end.up;
            Vector3 side = new Vector3(-up.y, up.x, 0f);
            if (side.y < 0f) side = -side;
            int layer = owner ? owner.sortingLayerID : 0, order = owner ? owner.sortingOrder : 0;

            if (showGlow && glow && glow.sprite && owner && owner.sprite)
            {
                _owner = owner;
                FitGlow();
                glow.sortingLayerID = layer; glow.sortingOrder = order + 1;
                glow.DOFade(0.35f, 0.35f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine).SetLink(gameObject);
            }
            if (showBadge && badge && badge.sprite)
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
