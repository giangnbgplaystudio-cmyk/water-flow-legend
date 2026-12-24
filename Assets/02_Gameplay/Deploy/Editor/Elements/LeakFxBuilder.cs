using System.IO;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>
    /// Tia rò của 15 chất lỏng: mỗi chất một prefab vfx_leak_&lt;id&gt; (dùng chung cho đầu ống cứng và đầu vòi mềm),
    /// ghép từ các lớp hạt mô tả đúng tính chất của chất đó. Bảng mô tả: Docs/LeakFx.md.
    /// Mọi lớp nằm dưới "spray": +Y = hướng phun ra khỏi miệng ống, 1 đơn vị = bề rộng miệng ống (LeakFx.OnSpawn đặt lúc chạy).
    /// Chạy lại menu sẽ dựng lại cả 15 prefab (ghi đè chỉnh tay).
    /// </summary>
    public static class LeakFxBuilder
    {
        const string OutDir = GamePaths.Prefabs + "/FX/Leak";
        const string Src = GamePaths.Vfx + "/Prefabs/VFX_Hose_Water.prefab";
        const string TexDir = GamePaths.Vfx + "/Leak";

        static Transform _spray;
        static Material _mat;

        [MenuItem("Water Flow/Build Leak FX (15 liquids)")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(OutDir);
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:LiquidDefinition", new[] { ElementBuilder.LiquidDataDir }))
            {
                var liq = AssetDatabase.LoadAssetAtPath<LiquidDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (!liq || string.IsNullOrEmpty(liq.id)) continue;
                liq.leakFxPrefab = Build(liq);
                EditorUtility.SetDirty(liq);
                n++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[LeakFx] built " + n + " liquids");
        }

        /// <summary>Giọt văng to, tròn, rơi theo trọng lực.</summary>
        static void Drops(float rate, float s0, float s1, float speed, float angle, Color a, Color b, float gravity = 13f, string tex = "leak_water_blob")
        {
            var ps = Layer("drops", tex, rate, 0.9f, 1.2f, speed * 0.75f, speed * 1.15f, s0, s1, a, b, angle, 0.3f, -gravity);
            Size(ps, 0.7f, 1f, 0.6f);
        }

        /// <summary>Tia hạt li ti ở miệng ống, như "muzzle" của VFX_Hose_* trong Flow Legends: vài trăm hạt tròn mỗi giây, sống 0.2–0.3 s,
        /// kéo dài theo hướng bay.</summary>
        static void Muzzle(Color a, Color b, float rate = 220f, float size = 0.11f, float speed = 4f, float angle = 20f, float life = 0.28f)
        {
            var ps = Layer("muzzle", "leak_water_blob", rate, life * 0.65f, life, speed * 0.8f, speed * 1.1f, size * 0.7f, size * 1.2f, a, b, angle, 0.36f, 0f);
            var sh = ps.shape; sh.position = new Vector3(0f, 0f, 0.22f);   // đuôi hạt không đè lên miệng ống
            Fade(ps, 1f, 0.55f, 1f);
            Size(ps, 0.8f, 1f, 0.35f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.lengthScale = 1f; r.velocityScale = 0.035f;
        }

        /// <summary>Flat overlapping blobs that read as one mass: the same blobs twice (same seed), larger ones behind as the light rim.</summary>
        static void Mass(float rate, float s0, float s1, float speed, float gravity, float life, float angle, Color body, Color rim)
        {
            for (int k = 0; k < (rim == body ? 1 : 2); k++)
            {
                float grow = k == 0 && rim != body ? 1.22f : 1f;
                var ps = Layer(grow > 1f ? "mass_rim" : "mass", "leak_water_blob", rate, life * 0.75f, life, speed * 0.75f, speed * 1.1f,
                    s0 * grow, s1 * grow, grow > 1f ? rim : body, grow > 1f ? rim : body, angle, 0.24f, -gravity);
                ps.useAutoRandomSeed = false; ps.randomSeed = 7;
                Size(ps, 0.75f, 1f, 0f);
            }
        }

        static GameObject Build(LiquidDefinition liq)
        {
            var srcGo = AssetDatabase.LoadAssetAtPath<GameObject>(Src);
            if (!srcGo) { Debug.LogError("[LeakFx] missing " + Src); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(srcGo);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var lf = go.GetComponent<LeakFx>();
            var old = go.transform.Find("VFX_water_additional_particles");
            _mat = lf.spray.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            lf.liquidStream = false;
            Object.DestroyImmediate(old.gameObject);
            var stream = go.transform.Find("VFX_Liquid");
            if (stream) Object.DestroyImmediate(stream.gameObject);
            _spray = new GameObject("spray").transform;
            _spray.SetParent(go.transform, false);
            lf.aim = _spray;
            Layers(liq);
            lf.spray = _spray.GetChild(0).GetComponent<ParticleSystem>();
            string path = OutDir + "/vfx_leak_" + liq.id + ".prefab";
            go.name = Path.GetFileNameWithoutExtension(path);
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        // ------------------------------------------------------------------ 15 looks

        static void Layers(LiquidDefinition liq)
        {
            Color c = liq.color, light = Color.Lerp(c, Color.white, 0.4f), dark = Color.Lerp(c, Color.black, 0.3f);
            switch (liq.id)
            {
                // Công thức chung theo VFX_Hose_* của Flow Legends: Muzzle (hạt li ti dày ở miệng) + Mass (dòng chất lỏng) + Drops (giọt rơi),
                // khác nhau ở độ đặc, tốc độ, trọng lực. Màu theo ảnh ref của design.
                case "water":   // nước: sủi ngắn sát miệng, văng vài giọt to
                {
                    Color body = new Color(0.12f, 0.8f, 1f), rim = new Color(0.62f, 0.95f, 1f);
                    Drops(8f, 0.24f, 0.42f, 4.8f, 30f, new Color(0.2f, 0.85f, 1f), new Color(0.45f, 0.93f, 1f), 13f, "leak_water_drop");
                    Mass(48f, 0.45f, 0.7f, 3.7f, 6f, 0.42f, 20f, body, rim);
                    Mass(20f, 0.2f, 0.32f, 4f, 6f, 0.38f, 18f, Color.white, Color.white);
                    break;
                }
                case "gas":     // gas: hơi vàng phì mạnh, nở ra rồi tan, hạt vàng bay lên
                    Mass(34f, 0.5f, 0.9f, 4.4f, -2f, 0.62f, 19f, c, new Color(1f, 0.9f, 0.52f));
                    Mass(12f, 0.18f, 0.34f, 4.6f, -2f, 0.52f, 19f, new Color(1f, 0.94f, 0.66f), new Color(1f, 0.94f, 0.66f));
                    Muzzle(c, new Color(1f, 0.95f, 0.7f), 240f, 0.12f, 5f, 17f);
                    Motes(16f, 0.08f, 0.18f, c, light, 4f, 32f);
                    break;
                case "air":     // khí nén: luồng hạt trắng dài và nhanh, hơi xanh nhạt nở ra
                    Mass(34f, 0.42f, 0.8f, 5f, -1f, 0.58f, 18f, new Color(0.93f, 0.98f, 1f), new Color(0.66f, 0.85f, 0.98f));
                    Muzzle(Color.white, new Color(0.6f, 0.82f, 1f), 200f, 0.08f, 7.5f, 15f, 0.26f);
                    Motes(12f, 0.06f, 0.13f, Color.white, new Color(0.75f, 0.9f, 1f), 5.5f, 24f);
                    break;
                case "xang":    // xăng: tia loãng nhanh, váng óng nhiều màu ở miệng, giọt hổ phách
                    Drops(14f, 0.16f, 0.32f, 5.4f, 22f, c, new Color(0.93f, 0.6f, 0.2f));
                    Mass(44f, 0.36f, 0.58f, 4.2f, 7f, 0.42f, 15f, c, new Color(0.82f, 0.46f, 0.16f));
                    Muzzle(new Color(1f, 0.82f, 0.45f), c, 170f, 0.1f, 4.6f);
                    Sheen(70f);
                    break;
                case "oil":     // dầu: sánh, chậm, giọt nặng sẫm có ánh vàng
                    Drops(6f, 0.24f, 0.42f, 3f, 20f, dark, c, 11f);
                    Mass(40f, 0.5f, 0.74f, 2.6f, 5.5f, 0.6f, 11f, c, new Color(0.62f, 0.38f, 0.14f));
                    Mass(9f, 0.12f, 0.2f, 2.7f, 5.5f, 0.5f, 10f, new Color(0.95f, 0.75f, 0.35f), new Color(0.95f, 0.75f, 0.35f));
                    break;
                case "honey":   // mật ong: rất đặc, trào chậm thành khối, giọt to, lấp lánh
                    Drops(3f, 0.3f, 0.48f, 2f, 16f, c, light, 8f);
                    Mass(34f, 0.58f, 0.86f, 1.9f, 3.6f, 0.85f, 9f, c, new Color(1f, 0.83f, 0.35f));
                    Mass(7f, 0.12f, 0.22f, 2f, 3.6f, 0.7f, 10f, new Color(1f, 0.95f, 0.7f), new Color(1f, 0.95f, 0.7f));
                    Glints(4f, new Color(1f, 0.96f, 0.7f));
                    break;
                case "chocolate": // sô-cô-la: dày, chậm, giọt to
                    Drops(7f, 0.26f, 0.46f, 3f, 26f, c, dark, 10f);
                    Mass(40f, 0.56f, 0.82f, 2.4f, 5f, 0.62f, 13f, c, Color.Lerp(c, Color.white, 0.24f));
                    Mass(8f, 0.12f, 0.2f, 2.5f, 5f, 0.5f, 12f, new Color(0.8f, 0.58f, 0.48f), new Color(0.8f, 0.58f, 0.48f));
                    break;
                case "paint":   // sơn: đặc vừa, bắn tung toé nhiều giọt to nhỏ
                    Drops(20f, 0.12f, 0.42f, 4.8f, 48f, c, light);
                    Mass(44f, 0.48f, 0.74f, 3.2f, 6f, 0.48f, 19f, c, new Color(0.45f, 0.87f, 0.81f));
                    Muzzle(light, c, 70f, 0.12f, 3.6f, 30f);
                    break;
                case "milk":    // sữa: mịn, giọt trắng tròn
                    Drops(12f, 0.18f, 0.36f, 4.5f, 32f, Color.white, c);
                    Mass(48f, 0.45f, 0.7f, 3.5f, 6f, 0.44f, 19f, Color.white, new Color(0.95f, 0.87f, 0.76f));
                    Muzzle(Color.white, c, 90f, 0.1f, 3.9f);
                    break;
                case "hotwater": // nước sôi: sủi mạnh, hơi nước trắng bay lên
                    Mass(26f, 0.26f, 0.5f, 3.4f, -5f, 0.95f, 9f, new Color(1f, 1f, 1f), new Color(0.9f, 0.87f, 0.91f));
                    Drops(12f, 0.16f, 0.34f, 5f, 34f, c, light);
                    Mass(46f, 0.42f, 0.66f, 3.7f, 6f, 0.42f, 21f, c, new Color(1f, 0.72f, 0.74f));
                    Mass(16f, 0.16f, 0.28f, 4f, 6f, 0.38f, 20f, Color.white, Color.white);
                    Muzzle(Color.white, light, 110f, 0.1f, 4.4f);
                    break;
                case "cold":    // nước đá: nước xanh, đá vụn văng theo, hơi lạnh chìm xuống
                    Drops(7f, 0.16f, 0.32f, 4.6f, 32f, c, light);
                    Mass(44f, 0.42f, 0.66f, 3.6f, 6f, 0.42f, 20f, c, new Color(0.72f, 0.92f, 1f));
                    Ice(13f);
                    Muzzle(Color.white, light, 120f, 0.09f, 4.4f);
                    break;
                case "soda":    // soda: phun mạnh, sủi bọt ga li ti
                    Drops(9f, 0.14f, 0.28f, 5.6f, 26f, c, light);
                    Mass(48f, 0.4f, 0.62f, 4.4f, 6f, 0.4f, 17f, c, new Color(0.77f, 0.96f, 0.9f));
                    Muzzle(Color.white, light, 240f, 0.1f, 5.4f, 18f);
                    Bubbles(34f, 0.1f, 0.24f, Color.white, light, 5f, 38f, 0.7f);
                    break;
                case "soap":    // xà bông: bọt hồng đùn ra, bong bóng to nhỏ bay lên rồi vỡ
                    Mass(44f, 0.36f, 0.66f, 3f, 2.5f, 0.55f, 24f, c, new Color(1f, 0.78f, 0.88f));
                    Mass(22f, 0.16f, 0.32f, 3.3f, 2.5f, 0.48f, 24f, new Color(1f, 0.93f, 0.97f), new Color(1f, 0.93f, 0.97f));
                    Bubbles(9f, 0.32f, 0.7f, Color.white, light, 2.6f, 34f, 1.9f);
                    Bubbles(20f, 0.1f, 0.26f, Color.white, light, 3.8f, 46f, 1.1f);
                    break;
                case "fire":    // lửa: ngọn lớn, nhiều tàn, khói xám nâu mỏng
                    Smoke(new Color(0.25f, 0.13f, 0.1f, 0.6f), new Color(0.4f, 0.26f, 0.2f, 0.45f), 6f, 0.5f, 0.85f);
                    Flame("leak_flame", 32f, 1.4f, 2.1f, 0.56f);
                    Embers(22f);
                    break;
                case "foam":    // bọt đặc: từng cụm lớn trắng hồng rơi chậm
                    Goo("leak_foam", 24f, 0.9f, 1.45f, 2.4f, 7f, 1.25f, 14f, Color.white, Color.Lerp(c, Color.white, 0.6f));
                    Goo("leak_foam", 12f, 0.35f, 0.6f, 3.4f, 7f, 1.1f, 45f, Color.white, light);
                    break;
                default:
                    Goo("leak_drop", 40f, 0.4f, 0.7f, 4.5f, 12f, 1f, 10f, light, c);
                    break;
            }
        }

        // ------------------------------------------------------------------ layers

        /// <summary>Chất lỏng / bọt rơi: gravity = gia tốc rơi; blob dày thì liền dòng.</summary>
        static void Goo(string tex, float rate, float s0, float s1, float speed, float gravity, float life, float angle, Color a, Color b)
        {
            life *= 0.78f;
            var ps = Layer("goo", tex, rate * 1.25f, life * 0.8f, life, speed * 0.85f, speed * 1.1f, s0 * 0.85f, s1 * 0.85f, a, b, angle, 0.18f, -gravity * 0.8f);
            Fade(ps, 0f, 0.8f, 1f);
            Size(ps, 0.55f, 1f, 0.7f);
            Spin(ps, 90f);
        }

        static void Flame(string tex, float rate, float s0, float s1, float life)
        {
            var ps = Layer(tex == "leak_flame" ? "flame" : "flame_blue", tex, rate, life * 0.75f, life * 1.2f, 1.6f, 2.6f, s0, s1, Color.white, new Color(1f, 0.88f, 0.75f), 10f, 0.16f, 9f);
            var m = ps.main;
            m.startRotation = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);   // ngọn lửa luôn hướng lên
            Fade(ps, 0.4f, 0.75f, 1f);
            Size(ps, 0.7f, 1f, 0.25f);
        }

        static void Smoke(Color a, Color b, float rate, float s0, float s1)
        {
            var ps = Layer("smoke", "leak_smoke", rate, 1.0f, 1.6f, 1.2f, 2.2f, s0, s1, a, b, 16f, 0.2f, 3.2f);
            Fade(ps, 0f, 0.55f, 1f);
            Size(ps, 0.45f, 1f, 1.7f);
            Spin(ps, 60f);
            Wobble(ps, 0.6f);
        }

        static void Embers(float rate)
        {
            var ps = Layer("embers", "leak_blob", rate, 0.5f, 1.1f, 2.5f, 4.5f, 0.07f, 0.17f, new Color(1f, 0.9f, 0.35f), new Color(1f, 0.45f, 0.1f), 35f, 0.2f, 4f);
            Wobble(ps, 1.4f);
            Fade(ps, 0f, 0.6f, 1f);
        }

        static void Bubbles(float rate, float s0, float s1, Color a, Color b, float speed, float angle, float life)
        {
            var ps = Layer("bubbles", "leak_bubble", rate, life * 0.6f, life, speed * 0.6f, speed, s0, s1, a, b, angle, 0.25f, 1.5f);
            Drag(ps, 1.8f);
            Wobble(ps, 0.7f);
            Fade(ps, 0f, 0.95f, 1f);
            Size(ps, 0.4f, 1f, 1.15f);
        }

        /// <summary>Váng xăng óng ánh nhiều màu ngay miệng ống.</summary>
        static void Sheen(float rate)
        {
            var ps = Layer("sheen", "leak_blob", rate, 0.18f, 0.3f, 3f, 4.8f, 0.1f, 0.2f, Color.white, Color.white, 30f, 0.25f, -2f);
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.55f, 0.9f), 0f), new GradientColorKey(new Color(0.55f, 0.75f, 1f), 0.35f),
                    new GradientColorKey(new Color(0.55f, 1f, 0.85f), 0.65f), new GradientColorKey(new Color(1f, 0.95f, 0.5f), 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.9f, 1f) });
            var m = ps.main;
            m.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
            Size(ps, 1f, 0.7f, 0.1f);
        }

        /// <summary>Đá vụn văng theo nước.</summary>
        static void Ice(float rate)
        {
            var ps = Layer("ice", "leak_ice", rate, 0.7f, 1f, 3.4f, 5f, 0.18f, 0.38f, Color.white, Color.white, 32f, 0.25f, -13f);
            Spin(ps, 260f);
            Fade(ps, 1f, 0.8f, 1f);
        }

        /// <summary>Hạt nhỏ bay lượn theo luồng khí.</summary>
        static void Motes(float rate, float s0, float s1, Color a, Color b, float speed, float angle)
        {
            var ps = Layer("motes", "leak_water_blob", rate, 0.5f, 1f, speed * 0.6f, speed, s0, s1, a, b, angle, 0.3f, 1f);
            Drag(ps, 1.5f);
            Wobble(ps, 1.1f);
            Size(ps, 1f, 0.9f, 0f);
        }

        static void Glints(float rate, Color c)
        {
            var ps = Layer("glints", "leak_sparkle", rate, 0.3f, 0.5f, 0.6f, 2f, 0.5f, 0.9f, c, Color.white, 25f, 0.35f, -2f);
            Size(ps, 0f, 1f, 0f);
        }

        // ------------------------------------------------------------------ module helpers

        /// <summary>Lớp sau vẽ đè lên lớp trước. lift = gia tốc theo trục đứng của màn hình (âm = rơi).</summary>
        static ParticleSystem Layer(string name, string tex, float rate, float l0, float l1, float v0, float v1, float s0, float s1,
            Color a, Color b, float angle, float radius, float lift)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_spray, false);
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // cone phun theo +Z của hệ -> +Y của spray
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main;
            m.loop = true; m.playOnAwake = false; m.duration = 2f;
            m.scalingMode = ParticleSystemScalingMode.Hierarchy;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            m.startLifetime = new ParticleSystem.MinMaxCurve(l0, l1);
            m.startSpeed = new ParticleSystem.MinMaxCurve(v0, v1);
            m.startSize = new ParticleSystem.MinMaxCurve(s0, s1);
            m.startColor = new ParticleSystem.MinMaxGradient(a, b);
            m.maxParticles = Mathf.CeilToInt(rate * l1 * 1.3f) + 4;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = angle; sh.radius = radius; sh.radiusThickness = 1f;
            if (Mathf.Abs(lift) > 0.001f)
            {
                var f = ps.forceOverLifetime; f.enabled = true;
                f.space = ParticleSystemSimulationSpace.World; f.y = lift;
            }
            var ts = ps.textureSheetAnimation;
            ts.enabled = true; ts.mode = ParticleSystemAnimationMode.Sprites;
            ts.AddSprite(SpriteAt(TexDir + "/" + tex + ".png"));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortingOrder = _spray.childCount;
            r.minParticleSize = 0f; r.maxParticleSize = 1f;
            return ps;
        }

        static void Fade(ParticleSystem ps, float startAlpha, float holdUntil, float end)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(startAlpha, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(1f, holdUntil), new GradientAlphaKey(0f, end) });
            var c = ps.colorOverLifetime; c.enabled = true; c.color = new ParticleSystem.MinMaxGradient(g);
        }

        static void Size(ParticleSystem ps, float s, float mid, float e)
        {
            var z = ps.sizeOverLifetime; z.enabled = true;
            z.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, s), new Keyframe(0.35f, mid), new Keyframe(1f, e)));
        }

        static void Spin(ParticleSystem ps, float deg)
        {
            var m = ps.main; m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var r = ps.rotationOverLifetime; r.enabled = true;
            r.z = new ParticleSystem.MinMaxCurve(-deg * Mathf.Deg2Rad, deg * Mathf.Deg2Rad);
        }

        static void Wobble(ParticleSystem ps, float k)
        {
            var n = ps.noise; n.enabled = true;
            n.strength = new ParticleSystem.MinMaxCurve(k); n.frequency = 0.8f; n.scrollSpeed = new ParticleSystem.MinMaxCurve(0.6f);
        }

        static void Drag(ParticleSystem ps, float d)
        {
            var v = ps.limitVelocityOverLifetime; v.enabled = true;
            v.limit = 1000f; v.dampen = 0f; v.drag = d; v.multiplyDragByParticleSize = false; v.multiplyDragByParticleVelocity = false;
        }

        static Sprite SpriteAt(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti && (ti.textureType != TextureImporterType.Sprite || ti.spriteImportMode != SpriteImportMode.Single))
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.alphaIsTransparency = true;
                ti.spritePixelsPerUnit = 100;
                var s = new TextureImporterSettings();
                ti.ReadTextureSettings(s); s.spriteMeshType = SpriteMeshType.FullRect; ti.SetTextureSettings(s);
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
