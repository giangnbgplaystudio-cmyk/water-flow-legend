using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FlowLegend.EditorTools
{
    /// <summary>
    /// Pre-renders pieces of the 3D Flow Legends scene into sprite pixels, exactly as the main orthographic camera shows
    /// them (FlowLegend2DLevelBuilder drives it).
    ///
    /// How a piece ("target" = one renderer submesh with its material, all forward passes) is rendered:
    ///  1. clear colour + depth + stencil,
    ///  2. draw every "context" piece the 3D camera draws BEFORE the target (same materials/passes) so depth and stencil
    ///     hold exactly what they hold in the 3D frame when the target is drawn,
    ///  3. clear colour only (depth/stencil kept), draw the target.
    /// So the sprite contains only the target's pixels, already cut by whatever hid it in 3D (stencil holes, rooms in
    /// front, shadows behind walls, ...). Step 3 runs twice, on black and on white: alpha = 1 - (white - black),
    /// colour = black / alpha (exact for alpha blending and opaque passes, no dark halo). 2x2 supersampling.
    ///
    /// Sprite space: a "frame" (the transform that will hold the SpriteRenderer). Sprite-local xy of a world point w is
    /// A^-1 (w.xy - t), A = the frame's xy block, t = its position: the camera looks along world +z, so this is the
    /// projection the SpriteRenderer reproduces. Depth is the main camera's view z with its near/far planes, so the 3D
    /// clip planes and depth tests are identical.
    ///
    /// The y-flip / depth convention of the platform is measured once (Calibrate) instead of being assumed.
    /// </summary>
    public static class FLSpriteBaker
    {
        public const int SuperSample = 2;
        public const int TilePx = 1024;        // output pixels per render tile (RT = TilePx * SuperSample)

        public struct DrawItem
        {
            public Renderer renderer; public Material material; public int submesh; public int[] passes;
        }

        /// <summary>Sprite-local frame. A = local xy -> world xy (columns = images of local x / y), t = origin.</summary>
        public struct Frame
        {
            public Vector2 t;
            public float a00, a01, a10, a11;
            public float i00, i01, i10, i11;

            public float Det => a00 * a11 - a01 * a10;
            public bool Mirrored => Det < 0f;
            public float AxisX => new Vector2(a00, a10).magnitude;
            public float AxisY => new Vector2(a01, a11).magnitude;
            /// <summary>|det| / (|ax| |ay|): 1 = the frame's xy plane faces the camera without shear.</summary>
            public float Orthogonality => AxisX < 1e-6f || AxisY < 1e-6f ? 0f : Mathf.Abs(Det) / (AxisX * AxisY);

            public static Frame From(Matrix4x4 m)
            {
                var f = new Frame { t = new Vector2(m.m03, m.m13), a00 = m.m00, a01 = m.m01, a10 = m.m10, a11 = m.m11 };
                float d = f.Det;
                if (Mathf.Abs(d) < 1e-12f) d = 1e-12f;
                f.i00 = f.a11 / d; f.i01 = -f.a01 / d; f.i10 = -f.a10 / d; f.i11 = f.a00 / d;
                return f;
            }

            public static Frame WorldAt(Vector3 p) => From(Matrix4x4.Translate(new Vector3(p.x, p.y, 0f)));

            public Vector2 ToLocal(Vector2 w)
            {
                var d = w - t;
                return new Vector2(i00 * d.x + i01 * d.y, i10 * d.x + i11 * d.y);
            }
        }

        static Matrix4x4 s_view;
        static float s_near, s_far;
        static Vector4 s_lightDir = new Vector4(0, 0, -1, 0);
        static Color s_lightCol = Color.white;
        static int s_mode;            // 0 = engine converts the GL projection, 1 = pass GL.GetGPUProjectionMatrix
        static bool s_flipY, s_invert, s_ready;
        static Material s_solid, s_param;
        static readonly Dictionary<long, RenderTexture> s_rts = new Dictionary<long, RenderTexture>();
        static Texture2D s_read32, s_readF;

        public static Material SolidMaterial => s_solid;

        public static bool Begin(Camera cam, Light light, List<string> log)
        {
            s_ready = false;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                log.Add("ERROR: no graphics device (batchmode -nographics?): sprites cannot be baked");
                return false;
            }
            if (Quaternion.Angle(cam.transform.rotation, Quaternion.identity) > 0.01f)
                log.Add("WARNING: main camera is rotated; the baker assumes it looks along world +z");
            s_view = cam.worldToCameraMatrix;
            s_near = cam.nearClipPlane; s_far = cam.farClipPlane;
            if (light && light.type == LightType.Directional)
            {
                var f = -light.transform.forward;
                s_lightDir = new Vector4(f.x, f.y, f.z, 0f);
                s_lightCol = light.color * light.intensity;
            }
            var solid = Shader.Find("Hidden/FlowLegend/BakeSolid");
            var param = Shader.Find("Hidden/FlowLegend/BakeWaterParam");
            if (!solid || !param) { log.Add("ERROR: Hidden/FlowLegend/BakeSolid or BakeWaterParam shader missing"); return false; }
            s_solid = new Material(solid) { hideFlags = HideFlags.HideAndDontSave };
            s_param = new Material(param) { hideFlags = HideFlags.HideAndDontSave };
            s_ready = Calibrate(log);
            return s_ready;
        }

        public static void End()
        {
            foreach (var rt in s_rts.Values) if (rt) { rt.Release(); Object.DestroyImmediate(rt); }
            s_rts.Clear();
            if (s_read32) Object.DestroyImmediate(s_read32);
            if (s_readF) Object.DestroyImmediate(s_readF);
            if (s_solid) Object.DestroyImmediate(s_solid);
            if (s_param) Object.DestroyImmediate(s_param);
            RenderTexture.active = null;
            s_ready = false;
        }

        /// <summary>Distance along the camera axis (what the built-in renderer sorts transparent objects by).</summary>
        public static float ViewDistance(Vector3 world) => -s_view.MultiplyPoint(world).z;

        /// <summary>Forward passes the built-in forward renderer draws for this material, in pass order.</summary>
        public static int[] ForwardPasses(Material m)
        {
            var l = new List<int>();
            var sh = m ? m.shader : null;
            if (!sh) return l.ToArray();
            var tag = new ShaderTagId("LightMode");
            for (int p = 0; p < sh.passCount; p++)
            {
                var lm = sh.FindPassTagValue(p, tag).name;
                // LightMode tag values come back as written in the shader ("ForwardBase", "FORWARDBASE", ...): compare case-insensitively
                if (string.IsNullOrEmpty(lm) || string.Equals(lm, "Always", System.StringComparison.OrdinalIgnoreCase)
                    || string.Equals(lm, "ForwardBase", System.StringComparison.OrdinalIgnoreCase)
                    || string.Equals(lm, "SRPDefaultUnlit", System.StringComparison.OrdinalIgnoreCase)) l.Add(p);
            }
            return l.ToArray();
        }

        public static Material WaterParamMaterial(Material water)
        {
            var m = new Material(s_param) { hideFlags = HideFlags.HideAndDontSave };
            if (water.HasProperty("_MainTex"))
            {
                m.SetTextureScale("_MainTex", water.GetTextureScale("_MainTex"));
                m.SetTextureOffset("_MainTex", water.GetTextureOffset("_MainTex"));
            }
            if (water.HasProperty("_CoreThikness")) m.SetFloat("_CoreThikness", water.GetFloat("_CoreThikness"));
            if (water.HasProperty("_OutlineRange_Pipe")) m.SetFloat("_OutlineRange_Pipe", water.GetFloat("_OutlineRange_Pipe"));
            return m;
        }

        // ------------------------------------------------------------------ rendering core

        static Matrix4x4 Projection(Frame f, Rect lr)
        {
            var q = Matrix4x4.zero;
            q.m00 = f.i00; q.m01 = f.i01; q.m03 = -(f.i00 * f.t.x + f.i01 * f.t.y);
            q.m10 = f.i10; q.m11 = f.i11; q.m13 = -(f.i10 * f.t.x + f.i11 * f.t.y);
            q.SetRow(2, s_view.GetRow(2));   // view-space z, as the main camera
            q.m33 = 1f;
            var o = Matrix4x4.Ortho(lr.xMin, lr.xMax, lr.yMin, lr.yMax, s_near, s_far);
            var p = o * q * s_view.inverse;
            return s_mode == 1 ? GL.GetGPUProjectionMatrix(p, true) : p;
        }

        static RenderTexture RT(int w, int h, bool hdr)
        {
            long key = ((long)w << 32) | ((long)h << 1) | (hdr ? 1L : 0L);
            if (s_rts.TryGetValue(key, out var rt) && rt) return rt;
            rt = new RenderTexture(w, h, 24, hdr ? RenderTextureFormat.ARGBFloat : RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                antiAliasing = 1, useMipMap = false, autoGenerateMips = false, filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };
            rt.Create();
            s_rts[key] = rt;
            return rt;
        }

        static void Draw(CommandBuffer cmd, List<DrawItem> items)
        {
            if (items == null) return;
            foreach (var d in items)
            {
                if (!d.renderer || !d.material || d.passes == null) continue;
                foreach (var p in d.passes) cmd.DrawRenderer(d.renderer, d.material, d.submesh, p);
            }
        }

        static void Execute(RenderTexture rt, Matrix4x4 proj, List<DrawItem> ctx, List<DrawItem> target, Color bg, bool mirrored,
                            System.Action<CommandBuffer> custom = null)
        {
            var cmd = new CommandBuffer { name = "FLSpriteBaker" };
            cmd.SetRenderTarget(rt);
            cmd.ClearRenderTarget(true, true, bg, 1f, 0);
            cmd.SetViewProjectionMatrices(s_view, proj);
            cmd.SetInvertCulling(s_invert ^ mirrored);
            cmd.SetGlobalVector("_WorldSpaceLightPos0", s_lightDir);
            cmd.SetGlobalColor("_LightColor0", s_lightCol);
            if (ctx != null && ctx.Count > 0)
            {
                Draw(cmd, ctx);
                cmd.ClearRenderTarget(RTClearFlags.Color, bg, 1f, 0);
            }
            Draw(cmd, target);
            custom?.Invoke(cmd);
            cmd.SetInvertCulling(false);
            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Release();
        }

        static Color32[] Read32(RenderTexture rt)
        {
            if (!s_read32 || s_read32.width != rt.width || s_read32.height != rt.height)
            {
                if (s_read32) Object.DestroyImmediate(s_read32);
                s_read32 = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave };
            }
            RenderTexture.active = rt;
            s_read32.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            RenderTexture.active = null;
            return s_read32.GetPixels32();
        }

        static Color[] ReadF(RenderTexture rt)
        {
            if (!s_readF || s_readF.width != rt.width || s_readF.height != rt.height)
            {
                if (s_readF) Object.DestroyImmediate(s_readF);
                s_readF = new Texture2D(rt.width, rt.height, TextureFormat.RGBAFloat, false, true) { hideFlags = HideFlags.HideAndDontSave };
            }
            RenderTexture.active = rt;
            s_readF.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            RenderTexture.active = null;
            return s_readF.GetPixels();
        }

        /// <summary>Index into a read-back RT row-major buffer, image row y counted from the bottom.</summary>
        static int Idx(int x, int y, int w, int h) => (s_flipY ? h - 1 - y : y) * w + x;

        static Rect TileRect(int px0, int py0, int tx, int ty, int tw, int th, float ppu) =>
            Rect.MinMaxRect((px0 + tx) / ppu, (py0 + ty) / ppu, (px0 + tx + tw) / ppu, (py0 + ty + th) / ppu);

        /// <summary>
        /// Renders target over context into a W x H straight-alpha image whose pixel (0,0) is local (px0, py0) / ppu.
        /// </summary>
        public static Color32[] RenderRGBA(Frame f, int px0, int py0, int W, int H, float ppu, List<DrawItem> ctx, List<DrawItem> target)
        {
            var img = new Color32[W * H];
            int ss = SuperSample, n = ss * ss;
            for (int ty = 0; ty < H; ty += TilePx)
            for (int tx = 0; tx < W; tx += TilePx)
            {
                int tw = Mathf.Min(TilePx, W - tx), th = Mathf.Min(TilePx, H - ty);
                int rw = tw * ss, rh = th * ss;
                var rt = RT(rw, rh, false);
                var proj = Projection(f, TileRect(px0, py0, tx, ty, tw, th, ppu));
                Execute(rt, proj, ctx, target, Color.black, f.Mirrored);
                var b = Read32(rt);
                Execute(rt, proj, ctx, target, Color.white, f.Mirrored);
                var w = Read32(rt);
                for (int y = 0; y < th; y++)
                for (int x = 0; x < tw; x++)
                {
                    float sr = 0, sg = 0, sb = 0, sa = 0;
                    for (int sy = 0; sy < ss; sy++)
                    for (int sx = 0; sx < ss; sx++)
                    {
                        int i = Idx(x * ss + sx, y * ss + sy, rw, rh);
                        var cb = b[i]; var cw = w[i];
                        float a = 1f - ((cw.r - cb.r) + (cw.g - cb.g) + (cw.b - cb.b)) / (3f * 255f);
                        sa += Mathf.Clamp01(a);
                        sr += cb.r; sg += cb.g; sb += cb.b;
                    }
                    float A = sa / n;
                    var o = new Color32(0, 0, 0, 0);
                    if (A > 0.5f / 255f)
                    {
                        float k = 1f / (n * A);
                        o = new Color32((byte)Mathf.Clamp(Mathf.RoundToInt(sr * k), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(sg * k), 0, 255),
                                        (byte)Mathf.Clamp(Mathf.RoundToInt(sb * k), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(A * 255f), 0, 255));
                    }
                    img[(ty + y) * W + tx + x] = o;
                }
            }
            return img;
        }

        /// <summary>Coverage (0..1) of target drawn flat white over context (visibility masks).</summary>
        public static float[] RenderCoverage(Frame f, int px0, int py0, int W, int H, float ppu, List<DrawItem> ctx, List<DrawItem> target)
        {
            var img = new float[W * H];
            int ss = SuperSample, n = ss * ss;
            for (int ty = 0; ty < H; ty += TilePx)
            for (int tx = 0; tx < W; tx += TilePx)
            {
                int tw = Mathf.Min(TilePx, W - tx), th = Mathf.Min(TilePx, H - ty);
                int rw = tw * ss, rh = th * ss;
                var rt = RT(rw, rh, false);
                Execute(rt, Projection(f, TileRect(px0, py0, tx, ty, tw, th, ppu)), ctx, target, Color.black, f.Mirrored);
                var b = Read32(rt);
                for (int y = 0; y < th; y++)
                for (int x = 0; x < tw; x++)
                {
                    float s = 0;
                    for (int sy = 0; sy < ss; sy++)
                    for (int sx = 0; sx < ss; sx++) s += b[Idx(x * ss + sx, y * ss + sy, rw, rh)].r / 255f;
                    img[(ty + y) * W + tx + x] = s / n;
                }
            }
            return img;
        }

        /// <summary>
        /// Water param bake: target drawn with Hidden/FlowLegend/BakeWaterParam. Returns per pixel (u, v, border, 1|0)
        /// (dilated 2 px into uncovered pixels) and the anti-aliased coverage.
        /// </summary>
        public static void RenderWaterParam(Frame f, int px0, int py0, int W, int H, float ppu, List<DrawItem> ctx, List<DrawItem> target,
                                            out Color[] param, out float[] coverage)
        {
            param = new Color[W * H];
            coverage = new float[W * H];
            int ss = SuperSample, n = ss * ss;
            for (int ty = 0; ty < H; ty += TilePx)
            for (int tx = 0; tx < W; tx += TilePx)
            {
                int tw = Mathf.Min(TilePx, W - tx), th = Mathf.Min(TilePx, H - ty);
                int rw = tw * ss, rh = th * ss;
                var rt = RT(rw, rh, true);
                Execute(rt, Projection(f, TileRect(px0, py0, tx, ty, tw, th, ppu)), ctx, target, new Color(0, 0, 0, 0), f.Mirrored);
                var b = ReadF(rt);
                for (int y = 0; y < th; y++)
                for (int x = 0; x < tw; x++)
                {
                    int cnt = 0, borderVotes = 0; Color pick = default;
                    for (int sy = 0; sy < ss; sy++)
                    for (int sx = 0; sx < ss; sx++)
                    {
                        var c = b[Idx(x * ss + sx, y * ss + sy, rw, rh)];
                        if (c.a < 0.5f) continue;
                        if (cnt == 0) pick = c;
                        cnt++;
                        if (c.b > 0.5f) borderVotes++;
                    }
                    int o = (ty + y) * W + tx + x;
                    coverage[o] = cnt / (float)n;
                    param[o] = cnt == 0 ? new Color(0, 0, 0, 0) : new Color(pick.r, pick.g, borderVotes * 2 >= cnt ? 1f : 0f, 1f);
                }
            }
            Dilate(param, W, H, 2);
        }

        static void Dilate(Color[] p, int W, int H, int iterations)
        {
            var src = new Color[p.Length];
            for (int it = 0; it < iterations; it++)
            {
                System.Array.Copy(p, src, p.Length);
                for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    if (src[i].a >= 0.5f) continue;
                    for (int dy = -1; dy <= 1 && p[i].a < 0.5f; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                        var c = src[ny * W + nx];
                        if (c.a >= 0.5f) { p[i] = c; break; }
                    }
                }
            }
        }

        // ------------------------------------------------------------------ calibration

        /// <summary>
        /// Draws a near red quad (top-left) then a far green quad (top half, ZTest LEqual) and reads them back, trying
        /// {engine projection, GPU projection} x {culling, inverted culling} until red sits left of green with the
        /// near quad winning the depth test. Records whether the read-back is upside down.
        /// </summary>
        static bool Calibrate(List<string> log)
        {
            var camPos = s_view.inverse.GetColumn(3);
            float zn = camPos.z + Mathf.Clamp(10f, s_near + 0.5f, s_far * 0.4f), zf = camPos.z + Mathf.Clamp(20f, s_near + 1f, s_far * 0.8f);
            var near = Quad(0f, 0.5f, 0.5f, 1f, zn);
            var far = Quad(0f, 0.5f, 1f, 1f, zf);
            var red = new MaterialPropertyBlock(); red.SetColor("_Color", Color.red);
            var green = new MaterialPropertyBlock(); green.SetColor("_Color", Color.green);
            var f = Frame.From(Matrix4x4.identity);
            var lr = new Rect(0, 0, 1, 1);
            const int S = 32;
            bool ok = false;
            for (int mode = 0; mode < 2 && !ok; mode++)
            for (int inv = 0; inv < 2 && !ok; inv++)
            {
                s_mode = mode; s_invert = inv == 1; s_flipY = false;
                var rt = RT(S, S, false);
                Execute(rt, Projection(f, lr), null, null, Color.black, false, cmd =>
                {
                    cmd.DrawMesh(near, Matrix4x4.identity, s_solid, 0, 0, red);
                    cmd.DrawMesh(far, Matrix4x4.identity, s_solid, 0, 0, green);
                });
                var px = Read32(rt);
                Color32 P(int x, int y) => px[y * S + x];
                bool Red(Color32 c) => c.r > 200 && c.g < 60 && c.b < 60;
                bool Green(Color32 c) => c.g > 200 && c.r < 60 && c.b < 60;
                bool Black(Color32 c) => c.r < 40 && c.g < 40 && c.b < 40;
                if (Red(P(8, 24)) && Green(P(24, 24)) && Black(P(8, 8)) && Black(P(24, 8))) { ok = true; s_flipY = false; }
                else if (Red(P(8, 8)) && Green(P(24, 8)) && Black(P(8, 24)) && Black(P(24, 24))) { ok = true; s_flipY = true; }
            }
            Object.DestroyImmediate(near); Object.DestroyImmediate(far);
            if (!ok)
            {
                s_mode = 0; s_invert = false; s_flipY = false;
                log.Add("ERROR: sprite baker calibration failed (projection / depth / culling convention not recognised)");
                return false;
            }
            log.Add($"baker calibration: projection mode {s_mode}, invert culling {s_invert}, flipped read-back {s_flipY}");
            return true;
        }

        static Mesh Quad(float x0, float y0, float x1, float y1, float z)
        {
            var m = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            m.vertices = new[] { new Vector3(x0, y0, z), new Vector3(x0, y1, z), new Vector3(x1, y1, z), new Vector3(x1, y0, z) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };   // clockwise as seen by a camera looking along +z = front face
            m.RecalculateBounds();
            return m;
        }
    }
}
