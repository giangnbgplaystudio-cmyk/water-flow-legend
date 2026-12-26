using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// On the stream out of a customer's spout (VfxAudio.StartShower): its drops stay inside the customer. A drop that leaves the
    /// box is gone at once, and one that has fallen past the middle of the box goes out within a moment: the liquid lands in the
    /// picture and does not rain through it onto the shelf and the pipes below (Flow Legends keeps it inside the frame).
    /// </summary>
    public class ShowerClip : MonoBehaviour
    {
        /// <summary>World box of the customer (frame inside, or the picture).</summary>
        public Rect box;
        /// <summary>Seconds a drop still lives once it is below the middle of the box.</summary>
        const float LandTime = 0.08f;

        ParticleSystem[] _systems;
        ParticleSystem.Particle[] _buf = new ParticleSystem.Particle[64];

        void LateUpdate()
        {
            _systems ??= GetComponentsInChildren<ParticleSystem>(true);
            float middle = box.center.y;
            foreach (var ps in _systems)
            {
                int n = ps ? ps.particleCount : 0;
                if (n == 0) continue;
                if (_buf.Length < n) _buf = new ParticleSystem.Particle[n * 2];
                n = ps.GetParticles(_buf);
                var main = ps.main;
                var space = main.simulationSpace == ParticleSystemSimulationSpace.World ? null
                    : main.simulationSpace == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : ps.transform;
                bool changed = false;
                for (int i = 0; i < n; i++)
                {
                    Vector2 p = space ? space.TransformPoint(_buf[i].position) : _buf[i].position;
                    float left = _buf[i].remainingLifetime, want = left;
                    if (!box.Contains(p)) want = 0f;
                    else if (p.y < middle) want = Mathf.Min(left, LandTime);
                    if (want < left) { _buf[i].remainingLifetime = want; changed = true; }
                }
                if (changed) ps.SetParticles(_buf, n);
            }
        }
    }
}
