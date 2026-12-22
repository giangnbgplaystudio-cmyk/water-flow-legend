using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.PlumberRush.EditorTools
{
    /// <summary>
    /// Builds one leak FX prefab per liquid (all 15 PRLiquidDefinition assets) from the FL leak modules
    /// (VFX_Pipe_Water_PR / VFX_Hose_Water_PR: muzzle streaks, drops, puddles, impact, red glow + "!" badge), restyled
    /// by archetype — water (cyan splashy drops + FL liquid stream), gas (no drops: translucent rising vapour puffs with a
    /// noise shimmer), xăng (thick amber stream, heavy oily drops with a dark rim, glossy puddle), soap (pink / lavender
    /// stream, round bubbles floating up, foam puddle) — and wires PRLiquidDefinition.leakFxPrefab / leakFxHosePrefab.
    /// The other 11 liquids take the nearest archetype (<see cref="Archetype"/>), coloured with their own SO colours.
    /// </summary>
    public static class PRLeakFxBuilder
    {
        const string OutDir = "Assets/02_Gameplay/Res/Prefabs/PlumberRush/FX/Leak";
        const string SrcPipe = "Assets/02_Gameplay/Res/VFX/FlowLegend/Prefabs/VFX_Pipe_Water_PR.prefab";
        const string SrcHose = "Assets/02_Gameplay/Res/VFX/FlowLegend/Prefabs/VFX_Hose_Water_PR.prefab";
        const string LiquidDir = "Assets/02_Gameplay/Res/Data/PlumberRush/Liquids";
        const string TexDir = "Assets/02_Gameplay/Res/VFX/PlumberRush/Leak";
        const string FLSprites = "Assets/02_Gameplay/Res/VFX/FlowLegend/Sprites";

        /// <summary>liquid id → archetype (water / gas / xang / soap). Documented in Docs/PlumberRush_LeakFx.md.</summary>
        public static readonly Dictionary<string, string> Archetype = new Dictionary<string, string>
        {
            { "water", "water" }, { "hotwater", "water" }, { "milk", "water" },
            { "gas", "gas" }, { "air", "gas" }, { "fire", "gas" }, { "cold", "gas" },
            { "xang", "xang" }, { "oil", "xang" }, { "honey", "xang" }, { "chocolate", "xang" }, { "paint", "xang" },
            { "soap", "soap" }, { "foam", "soap" }, { "soda", "soap" },
        };

        // GD looks of the four archetype liquids (their SO colours are icon colours, not leak colours)
        static readonly Color GasLight = new Color(0.86f, 0.91f, 0.98f), GasDark = new Color(0.66f, 0.74f, 0.86f);
        static readonly Color XangLight = new Color(1f, 0.74f, 0.22f), XangDark = new Color(0.78f, 0.42f, 0.05f);
        static readonly Color SoapLight = new Color(1f, 0.72f, 0.9f), SoapDark = new Color(0.76f, 0.66f, 0.98f);

        static Sprite _oilDrop, _oilPuddle, _vapour, _foam, _bubble;

        [MenuItem("FlowLegend/Plumber Rush/Build Leak FX (15 liquids)")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(OutDir);
            _oilDrop = SpriteAt(TexDir + "/PR_Leak_OilDrop.png");
            _oilPuddle = SpriteAt(TexDir + "/PR_Leak_OilPuddle.png");
            _vapour = SpriteAt(TexDir + "/PR_Leak_VapourPuff.png");
            _foam = SpriteAt(TexDir + "/PR_Leak_FoamPuddle.png");
            _bubble = AssetDatabase.LoadAssetAtPath<Sprite>(FLSprites + "/bubble.asset");
            var log = new System.Text.StringBuilder();
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:PRLiquidDefinition", new[] { LiquidDir }))
            {
                var liq = AssetDatabase.LoadAssetAtPath<PRLiquidDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (!liq || string.IsNullOrEmpty(liq.id)) continue;
                string arch = Archetype.TryGetValue(liq.id, out var a) ? a : "water";
                liq.leakFxPrefab = Build(liq, arch, SrcPipe, OutDir + "/VFX_Leak_" + liq.id + ".prefab");
                liq.leakFxHosePrefab = Build(liq, arch, SrcHose, OutDir + "/VFX_Leak_" + liq.id + "_Hose.prefab");
                EditorUtility.SetDirty(liq);
                log.AppendLine(liq.id + " -> " + arch);
                n++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[PR LeakFx] built " + n + " liquids x 2 (pipe / hose)\n" + log);
        }

        static Sprite SpriteAt(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti && (ti.textureType != TextureImporterType.Sprite || ti.spriteImportMode != SpriteImportMode.Single))
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = false;
                ti.spritePixelsPerUnit = 100;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static GameObject Build(PRLiquidDefinition liq, string arch, string src, string outPath)
        {
            var srcGo = AssetDatabase.LoadAssetAtPath<GameObject>(src);
            if (!srcGo) { Debug.LogError("[PR LeakFx] missing " + src); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(srcGo);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = Path.GetFileNameWithoutExtension(outPath);
            bool isArch = liq.id == arch;
            Color light, dark;
            switch (arch)
            {
                case "gas": light = isArch ? GasLight : Color.Lerp(GasLight, liq.color, 0.65f); dark = isArch ? GasDark : Color.Lerp(GasDark, liq.colorDark, 0.65f); break;
                case "xang": light = isArch ? XangLight : Lighten(liq.color, 0.15f); dark = isArch ? XangDark : Darken(liq.color, 0.35f); break;
                case "soap": light = isArch ? SoapLight : Lighten(liq.color, 0.25f); dark = isArch ? SoapDark : liq.color; break;
                default: light = Lighten(liq.color, 0.3f); dark = liq.color; break;
            }
            var lf = go.GetComponent<FLLeakFx2D>();
            if (lf) { lf.archetype = arch; lf.liquidStream = liq.id == "water"; }
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                string nm = ps.name;
                switch (arch)
                {
                    case "water": if (liq.id != "water") WaterLike(ps, nm, light, dark); break;
                    case "gas": Gas(ps, nm, light, dark); break;
                    case "xang": Xang(ps, nm, light, dark); break;
                    case "soap": Soap(ps, nm, light, dark); break;
                }
            }
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, outPath);
            Object.DestroyImmediate(go);
            return prefab;
        }

        static Color Lighten(Color c, float t) => Color.Lerp(c, Color.white, t);
        static Color Darken(Color c, float t) => Color.Lerp(c, Color.black, t);

        static float MaxAlpha(ParticleSystem.MinMaxGradient g)
        {
            switch (g.mode)
            {
                case ParticleSystemGradientMode.Color: return g.color.a;
                case ParticleSystemGradientMode.TwoColors: return Mathf.Max(g.colorMin.a, g.colorMax.a);
                default: return 1f;
            }
        }

        static void Tint(ParticleSystem ps, Color a, Color b, float alphaMul = 1f)
        {
            var m = ps.main;
            float al = MaxAlpha(m.startColor) * alphaMul;
            a.a = al; b.a = al;
            m.startColor = new ParticleSystem.MinMaxGradient(a, b);
        }

        static void SetSprite(ParticleSystem ps, Sprite s)
        {
            if (!s) return;
            var ts = ps.textureSheetAnimation;
            ts.enabled = true;
            ts.mode = ParticleSystemAnimationMode.Sprites;
            while (ts.spriteCount > 0) ts.RemoveSprite(0);
            ts.AddSprite(s);
            ts.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            ts.startFrame = new ParticleSystem.MinMaxCurve(0f);
        }

        static void Billboard(ParticleSystem ps)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (r) r.renderMode = ParticleSystemRenderMode.Billboard;
        }

        // NB: the PR copies of the FL leak keep water_drops / water_drops (1) / impact switched off (the FL metaball liquid
        // stream draws the water); every non-water look switches the modules it needs back on. A module is muted by its
        // emission only: deactivating VFX_water_additional_particles would also switch off root/muzzle (the spray that
        // keeps the glow + badge alive).
        static void Mute(ParticleSystem ps) { var em = ps.emission; em.enabled = false; }

        static void On(ParticleSystem ps)
        {
            ps.gameObject.SetActive(true);
            var em = ps.emission; em.enabled = true;
        }

        static ParticleSystem Child(ParticleSystem ps, string name)
        {
            foreach (var c in ps.GetComponentsInChildren<ParticleSystem>(true)) if (c != ps && c.name == name) return c;
            return null;
        }

        static void Rate(ParticleSystem ps, float r) { var em = ps.emission; em.rateOverTime = new ParticleSystem.MinMaxCurve(r); }

        // ---------------------------------------------------------------- water family (milk, hot water): no metaball
        // stream (its colour is global), so the FL drops + puddles come back, tinted
        static void WaterLike(ParticleSystem ps, string nm, Color light, Color dark)
        {
            var m = ps.main;
            if (nm == "muzzle") { m.startSizeMultiplier *= 1.8f; Tint(ps, light, dark); }
            else if (nm == "water_drops (1)") { On(ps); Rate(ps, 14f); Tint(ps, light, dark); }
            else if (nm == "puddles" && ps.transform.parent && ps.transform.parent.name == "water_drops (1)") { On(ps); Tint(ps, light, dark); }
            else Tint(ps, light, dark);
        }

        // ---------------------------------------------------------------- gas: vapour, no drops
        static void Gas(ParticleSystem ps, string nm, Color light, Color dark)
        {
            if (nm != "muzzle") { Mute(ps); return; }
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.3f, 1.9f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.7f, 1.3f);
            m.startSize = new ParticleSystem.MinMaxCurve(1.0f, 1.6f);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m.gravityModifier = new ParticleSystem.MinMaxCurve(-0.08f);
            m.maxParticles = Mathf.Max(m.maxParticles, 60);
            Rate(ps, 16f);
            var c1 = light; var c2 = dark; c1.a = 0.8f; c2.a = 0.65f;
            m.startColor = new ParticleSystem.MinMaxGradient(c1, c2);
            Billboard(ps);
            SetSprite(ps, _vapour);
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.55f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(1f, 1.7f)));
            var rol = ps.rotationOverLifetime; rol.enabled = true;
            rol.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var nz = ps.noise; nz.enabled = true;   // heat shimmer
            nz.strength = new ParticleSystem.MinMaxCurve(0.3f); nz.frequency = 1.4f; nz.scrollSpeed = new ParticleSystem.MinMaxCurve(0.8f);
            nz.damping = true;
        }

        // ---------------------------------------------------------------- xăng: thick amber stream, oily drops, glossy puddle
        static void Xang(ParticleSystem ps, string nm, Color light, Color dark)
        {
            var m = ps.main;
            if (nm == "muzzle")
            {
                m.startSizeMultiplier *= 3f;          // thick stream
                m.startSpeedMultiplier *= 0.7f;
                Tint(ps, light, dark);
            }
            else if (nm == "water_drops")
            {
                On(ps); Rate(ps, 16f);
                m.startSizeMultiplier *= 1.6f;
                m.startSpeedMultiplier *= 0.6f;
                m.gravityModifierMultiplier *= 1.6f;   // heavier than water
                Tint(ps, light, Color.Lerp(light, dark, 0.5f));
                SetSprite(ps, _oilDrop);
                Billboard(ps);                         // round drop: the dark rim + gloss stay visible
            }
            else if (nm == "puddles" && ps.transform.parent && ps.transform.parent.name == "water_drops")
            {
                On(ps);
                m.startSizeMultiplier *= 1.1f;
                Tint(ps, light, dark);
                SetSprite(ps, _oilPuddle);
            }
            else Tint(ps, light, dark);
        }

        // ---------------------------------------------------------------- soap: pink stream, floating bubbles, foam
        static void Soap(ParticleSystem ps, string nm, Color light, Color dark)
        {
            var m = ps.main;
            if (nm == "muzzle") { m.startSizeMultiplier *= 2f; Tint(ps, light, dark); }
            else if (nm == "water_drops")
            {
                // drops become round bubbles that float up
                On(ps); Rate(ps, 12f);
                m.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.4f);
                m.startSpeedMultiplier *= 0.12f;
                m.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.5f);
                m.gravityModifier = new ParticleSystem.MinMaxCurve(-0.05f);
                Tint(ps, Color.white, Lighten(light, 0.4f), 0.95f);
                SetSprite(ps, _bubble);
                Billboard(ps);
                var nz = ps.noise; nz.enabled = true; nz.strength = new ParticleSystem.MinMaxCurve(0.25f); nz.frequency = 1.1f; nz.damping = true;
                var sol = ps.sizeOverLifetime; sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.3f, 1f), new Keyframe(1f, 1.15f)));
                var sub = Child(ps, "puddles"); if (sub) sub.gameObject.SetActive(false);   // bubbles leave no puddle
            }
            else if (nm == "water_drops (1)") { On(ps); Rate(ps, 8f); m.startSizeMultiplier *= 0.85f; Tint(ps, light, dark); }
            else if (nm == "puddles" && ps.transform.parent && ps.transform.parent.name == "water_drops (1)")
            {
                On(ps);
                Tint(ps, Color.white, Lighten(light, 0.5f));
                SetSprite(ps, _foam);
            }
            else if (nm != "puddles") Tint(ps, light, dark);
        }
    }
}
