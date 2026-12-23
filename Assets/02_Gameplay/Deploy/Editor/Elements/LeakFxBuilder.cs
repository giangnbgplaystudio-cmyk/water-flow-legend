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

        static ParticleSystem Drops(float rate, float s0, float s1, float speed, float angle)
        {
            var ps = Layer("drops", "leak_water_drop", rate, 0.9f, 1.2f, speed * 0.75f, speed * 1.15f, s0, s1,
                new Color(0.2f, 0.85f, 1f), new Color(0.45f, 0.93f, 1f), angle, 0.3f, -13f);
            Size(ps, 0.7f, 1f, 0.6f);
            return ps;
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
                case "water":   // nước: sủi ngắn sát miệng, văng vài giọt to
                {
                    Color body = new Color(0.12f, 0.8f, 1f), rim = new Color(0.62f, 0.95f, 1f);
                    Drops(8f, 0.24f, 0.42f, 4.8f, 30f);
                    Mass(48f, 0.45f, 0.7f, 3.7f, 6f, 0.42f, 20f, body, rim);
                    Mass(20f, 0.2f, 0.32f, 4f, 6f, 0.38f, 18f, Color.white, Color.white);
                    break;
                }
                case "gas":     // khí cháy: gốc lửa xanh, ngọn vàng cam, khói đen cuộn lên
                    Smoke(new Color(0.05f, 0.04f, 0.05f, 0.95f), new Color(0.2f, 0.17f, 0.17f, 0.9f), 17f, 0.7f, 1.15f);
                    Flame("leak_flame", 26f, 1.05f, 1.65f, 0.52f);
                    Flame("leak_flame_blue", 16f, 0.6f, 0.85f, 0.28f);
                    Embers(9f);
                    break;
                case "fire":    // lửa: ngọn lớn, nhiều tàn, khói xám nâu mỏng
                    Smoke(new Color(0.25f, 0.13f, 0.1f, 0.6f), new Color(0.4f, 0.26f, 0.2f, 0.45f), 6f, 0.5f, 0.85f);
                    Flame("leak_flame", 32f, 1.4f, 2.1f, 0.56f);
                    Embers(22f);
                    break;
                case "soap":    // xà bông: phun bọt, bong bóng bay lên rồi vỡ
                    Goo("leak_foam", 26f, 0.45f, 0.8f, 4.2f, 9f, 0.9f, 22f, Color.white, light);
                    Bubbles(16f, 0.35f, 0.95f, Color.white, new Color(0.86f, 0.8f, 1f), 1.6f, 38f, 2.4f);
                    Bubbles(18f, 0.15f, 0.3f, Color.white, light, 2.6f, 50f, 1.2f);
                    break;
                case "foam":    // bọt đặc: từng cụm lớn trắng hồng rơi chậm
                    Goo("leak_foam", 24f, 0.9f, 1.45f, 2.4f, 7f, 1.25f, 14f, Color.white, Color.Lerp(c, Color.white, 0.6f));
                    Goo("leak_foam", 12f, 0.35f, 0.6f, 3.4f, 7f, 1.1f, 45f, Color.white, light);
                    break;
                case "xang":    // xăng: tia vàng nâu loãng, váng óng nhiều màu ở miệng, hơi xăng
                    Smoke(new Color(1f, 0.93f, 0.75f, 0.28f), new Color(0.95f, 0.85f, 0.95f, 0.22f), 6f, 0.6f, 1.0f);
                    Goo("leak_drop", 75f, 0.4f, 0.65f, 5.2f, 13f, 1.0f, 9f, new Color(1f, 0.8f, 0.36f), new Color(0.8f, 0.5f, 0.16f));
                    Sheen(26f);
                    Bubbles(7f, 0.15f, 0.32f, new Color(1f, 0.95f, 0.7f), new Color(0.75f, 1f, 0.9f), 2.4f, 45f, 1.1f);
                    break;
                case "oil":     // dầu ăn: dòng sánh bóng, giọt to đều
                    Goo("leak_drop", 38f, 0.55f, 0.85f, 2.6f, 9f, 1.15f, 4f, light, c);
                    Goo("leak_drop", 6f, 0.25f, 0.4f, 3.4f, 10f, 1.1f, 28f, light, dark);
                    Glints(5f, new Color(1f, 1f, 0.85f));
                    break;
                case "honey":   // mật ong: rất đặc, kéo sợi chậm, lấp lánh
                    Goo("leak_drop", 34f, 0.7f, 1.0f, 0.9f, 3.4f, 1.7f, 3f, c, light);
                    Bubbles(3f, 0.16f, 0.28f, new Color(1f, 0.93f, 0.7f), Color.white, 0.8f, 20f, 1.2f);
                    Glints(7f, new Color(1f, 0.96f, 0.7f));
                    break;
                case "chocolate": // sô-cô-la: dòng dày, vón cục, giọt sẫm
                    Goo("leak_drop", 34f, 0.75f, 1.1f, 1.7f, 5.5f, 1.4f, 5f, c, light);
                    Goo("leak_drop", 9f, 0.3f, 0.5f, 2.8f, 7f, 1.2f, 30f, dark, Color.Lerp(c, Color.black, 0.5f));
                    break;
                case "paint":   // sơn: bắn tung toé nhiều sắc độ
                    Goo("leak_drop", 28f, 0.55f, 0.95f, 3.6f, 10f, 1.0f, 12f, c, light);
                    Goo("leak_drop", 26f, 0.18f, 0.42f, 5.4f, 11f, 0.95f, 55f, light, dark);
                    break;
                case "milk":    // sữa: dòng trắng kem mịn, giọt văng
                    Goo("leak_drop", 46f, 0.5f, 0.8f, 4.2f, 12f, 1.0f, 6f, Color.white, c);
                    Goo("leak_drop", 14f, 0.18f, 0.34f, 5f, 12f, 0.9f, 40f, Color.white, c);
                    break;
                case "hotwater": // nước nóng: tia nước bốc hơi trắng
                    Goo("leak_drop", 75f, 0.4f, 0.68f, 5f, 13f, 0.95f, 12f, light, c);
                    Smoke(new Color(1f, 1f, 1f, 0.75f), new Color(1f, 0.93f, 0.95f, 0.55f), 12f, 0.6f, 1.2f);
                    Bubbles(8f, 0.14f, 0.28f, Color.white, light, 3f, 40f, 0.7f);
                    break;
                case "soda":    // nước ngọt có ga: phun mạnh, sủi li ti
                    Goo("leak_drop", 80f, 0.35f, 0.62f, 6.4f, 13f, 0.95f, 16f, light, c);
                    Bubbles(38f, 0.12f, 0.3f, Color.white, light, 4f, 50f, 0.8f);
                    break;
                case "air":     // khí nén: vệt gió nhanh, cụm hơi trong
                    Wind(20f);
                    Puffs(12f, new Color(1f, 1f, 1f, 0.55f), new Color(0.8f, 0.9f, 1f, 0.4f), 4.2f, 0.4f);
                    break;
                case "cold":    // hơi lạnh: sương trắng xanh chìm xuống, bông tuyết
                    Puffs(15f, new Color(0.93f, 0.97f, 1f, 0.75f), new Color(0.68f, 0.8f, 1f, 0.6f), 2.2f, -1.2f);
                    Snow(16f);
                    Glints(6f, Color.white);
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

        static void Puffs(float rate, Color a, Color b, float speed, float lift)
        {
            var ps = Layer("puffs", "leak_smoke", rate, 0.8f, 1.4f, speed * 0.7f, speed, 0.55f, 0.95f, a, b, 20f, 0.2f, lift);
            Drag(ps, 1.6f);
            Fade(ps, 0f, 0.5f, 1f);
            Size(ps, 0.4f, 1f, 1.7f);
            Spin(ps, 50f);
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
            var ps = Layer("sheen", "leak_blob", rate, 0.18f, 0.34f, 2.5f, 4.5f, 0.3f, 0.55f, Color.white, Color.white, 30f, 0.25f, -2f);
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.55f, 0.9f), 0f), new GradientColorKey(new Color(0.55f, 0.75f, 1f), 0.35f),
                    new GradientColorKey(new Color(0.55f, 1f, 0.85f), 0.65f), new GradientColorKey(new Color(1f, 0.95f, 0.5f), 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.9f, 1f) });
            var m = ps.main;
            m.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
            Size(ps, 1f, 0.7f, 0.1f);
        }

        static void Glints(float rate, Color c)
        {
            var ps = Layer("glints", "leak_sparkle", rate, 0.3f, 0.5f, 0.6f, 2f, 0.5f, 0.9f, c, Color.white, 25f, 0.35f, -2f);
            Size(ps, 0f, 1f, 0f);
        }

        static void Snow(float rate)
        {
            var ps = Layer("snow", "leak_snow", rate, 1.0f, 1.7f, 1.8f, 3.4f, 0.24f, 0.5f, Color.white, new Color(0.82f, 0.91f, 1f), 38f, 0.25f, -2.2f);
            Drag(ps, 1.2f);
            Wobble(ps, 0.7f);
            Spin(ps, 120f);
            Fade(ps, 0f, 0.7f, 1f);
        }

        static void Wind(float rate)
        {
            var ps = Layer("wind", "leak_wind", rate, 0.25f, 0.42f, 7f, 11f, 0.28f, 0.42f, new Color(1f, 1f, 1f, 0.95f), new Color(0.8f, 0.92f, 1f, 0.8f), 11f, 0.4f, 0f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.lengthScale = 5f; r.velocityScale = 0f;
            Fade(ps, 0f, 0.5f, 1f);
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
