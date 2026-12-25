using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>
    /// Thay art: designer ghi đè PNG cùng tên trong Sprites (xem README.md ở đó), .meta giữ nguyên
    /// (PPU 140, pivot, 9-slice) nên prefab đổi ngay. Khi đổi kích thước canvas / pivot, hoặc đổi PNG là nguồn của ảnh tự sinh trong Pipe/Basic (*_short, *_long, *_fill),
    /// chạy menu này: sinh lại các ảnh đó rồi dựng lại part + element prefab tại chỗ (giữ GUID).
    /// </summary>
    public static class ArtRefresh
    {
        const string Root = GamePaths.Sprites + "/";
        const string CutTag = "Cut:";
        const string ReportPath = "Temp/ArtRefresh.txt";

        /// <summary>Mảnh cắt từ PNG nguồn (ống ngắn cho khớp của màn).
        /// rect tính bằng px từ góc TRÊN-TRÁI của PNG nguồn (đã xoay), quá mép ảnh thì lặp lại hàng px ở mép (ống dài thêm); rot = số lần xoay 90° ngược chiều kim đồng hồ.</summary>
        struct Cut
        {
            public string src, dst;
            public int rot, x, y, w, h; // w/h <= 0: lấy hết
        }

        static readonly Cut[] Cuts =
        {
            // cút ngắn cho khớp L của màn: cả khúc cong, 2 nhánh dài ArmLen (81.5 px từ giao điểm đường tâm)
            new Cut { src = "Pipe/Basic/pipe_elbow.png", dst = "Pipe/Basic/pipe_elbow_short.png", x = 42, y = 0, w = 110, h = 108 },
            // thân T ngắn cho khớp T của màn: 3 nhánh dài ArmLen (82 px từ giao điểm đường tâm)
            new Cut { src = "Pipe/Basic/joint_tee.png", dst = "Pipe/Basic/joint_tee_short.png", x = 11, y = 0, w = 164, h = 109 },
            // cút và thân T của khớp xoay: nhánh dài TurnArmLen (140 px), quá mép ảnh thì kéo dài ống
            new Cut { src = "Pipe/Basic/pipe_elbow.png", dst = "Pipe/Basic/pipe_elbow_long.png", x = -17, y = 0, w = 169, h = 167 },
            new Cut { src = "Pipe/Basic/joint_tee.png", dst = "Pipe/Basic/joint_tee_long.png", x = -47, y = 0, w = 280, h = 167 },
            new Cut { src = "Pipe/Basic/joint_cross.png", dst = "Pipe/Basic/joint_cross_long.png", x = -48, y = -42, w = 280, h = 280 },
        };

        /// <summary>Đầu ống hở của từng ảnh (W/E/N/S). Ảnh export thường mờ dần thành trong suốt ở vài px cuối, ghép 2 mảnh sẽ
        /// lộ nền thành một vạch ngang ống, nên các px đó được thay bằng hàng px đặc gần nhất.</summary>
        static readonly string[,] OpenEnds =
        {
            { "Pipe/Basic/pipe_straight.png", "WE" }, { "Pipe/Basic/pipe_elbow.png", "WS" },
            { "Pipe/Basic/joint_tee.png", "WES" }, { "Pipe/Basic/joint_cross.png", "WENS" },
            { "Pipe/Basic/pipe_straight_fill.png", "WE" }, { "Pipe/Basic/pipe_elbow_fill.png", "WS" },
            { "Pipe/Basic/joint_cross_fill.png", "WENS" },
        };

        [MenuItem("Water Flow/Refresh Art (after replacing sprites)", false, 300)]
        public static void RefreshMenu()
        {
            var log = Refresh();
            File.WriteAllText(ReportPath, log);
            Debug.Log(log);
        }

        /// <summary>Sinh lại ảnh *_short, *_long, *_fill trong Pipe/Basic rồi dựng lại element (ElementBuilder.Build). Trả về log.</summary>
        public static string Refresh()
        {
            var sb = new StringBuilder();
            sb.AppendLine("[Elements] Refresh Art " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            for (int i = 0; i < OpenEnds.GetLength(0); i++)
            {
                try { if (SealEnds(OpenEnds[i, 0], OpenEnds[i, 1])) sb.AppendLine("  sealed pipe ends: " + OpenEnds[i, 0]); }
                catch (Exception e) { sb.AppendLine("  ! seal " + OpenEnds[i, 0] + " failed: " + e.Message); }
            }
            int written = 0;
            foreach (var c in Cuts)
            {
                try
                {
                    if (MakeCut(c, out var msg)) written++;
                    sb.AppendLine("  cut " + c.dst + ": " + msg);
                }
                catch (Exception e) { sb.AppendLine("  ! cut " + c.dst + " failed: " + e.Message); }
            }
            var build = new StringBuilder();
            ElementBuilder.Build(build);
            sb.AppendLine("  cuts regenerated: " + written + "/" + Cuts.Length);
            sb.Append(build);
            sb.AppendLine("  validate: " + ElementBuilder.Validate(out int problems).Trim().Replace("\n", "\n    "));
            sb.AppendLine("  validate problems: " + problems);
            AssetDatabase.SaveAssets();
            return sb.ToString();
        }

        /// <summary>Làm đặc các đầu ống hở. False = ảnh đã đặc sẵn (không ghi lại file).</summary>
        static bool SealEnds(string rel, string ends)
        {
            var path = Root + rel;
            if (!File.Exists(path)) return false;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                tex.LoadImage(File.ReadAllBytes(path));
                int w = tex.width, h = tex.height;
                var px = tex.GetPixels32();   // hàng 0 = đáy
                byte top = 0;
                foreach (var c in px) if (c.a > top) top = c.a;
                bool changed = false;
                foreach (char end in ends)
                {
                    bool cols = end == 'W' || end == 'E';
                    int lines = cols ? w : h, across = cols ? h : w;
                    // line 0 = mép ngoài của đầu ống
                    int At(int line, int i) => end == 'W' ? i * w + line : end == 'E' ? i * w + w - 1 - line : end == 'S' ? line * w + i : (h - 1 - line) * w + i;
                    int solid = -1;
                    for (int l = 0; l < lines && solid < 0; l++)
                        for (int i = 0; i < across; i++) if (px[At(l, i)].a >= top - 2) { solid = l; break; }
                    if (solid <= 0 || solid + 3 >= lines) continue;   // 0 = đã đặc tới mép
                    for (int l = 0; l < solid + 3; l++)
                        for (int i = 0; i < across; i++) px[At(l, i)] = px[At(solid + 3, i)];
                    changed = true;
                }
                if (!changed) return false;
                tex.SetPixels32(px);
                tex.Apply();
                File.WriteAllBytes(Path.GetFullPath(path), tex.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(tex); }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return true;
        }

        static bool MakeCut(Cut c, out string msg)
        {
            var src = Root + c.src;
            var dst = Root + c.dst;
            if (!File.Exists(src)) { msg = "source missing (" + src + ")"; return false; }
            var srcBytes = File.ReadAllBytes(src);
            var tag = CutTag + Md5(srcBytes) + ":" + c.rot + ":" + c.x + "," + c.y + "," + c.w + "," + c.h;
            if (File.Exists(dst) && AssetImporter.GetAtPath(dst) is TextureImporter old && old.userData == tag)
            {
                msg = "up to date";
                return false;
            }

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(srcBytes);
            int w = tex.width, h = tex.height;
            var px = TopDown(tex.GetPixels32(), w, h);
            UnityEngine.Object.DestroyImmediate(tex);

            for (int k = 0; k < ((c.rot % 4) + 4) % 4; k++) px = RotCcw(px, ref w, ref h);

            int cw = c.w > 0 ? c.w : w - c.x, ch = c.h > 0 ? c.h : h - c.y;
            if (c.x >= w || c.x + cw <= 0 || c.y + ch <= 0 || c.y >= h)
            {
                msg = "! cut rect " + c.x + "," + c.y + " " + cw + "x" + ch + " is outside the " + w + "x" + h +
                      " source: the source canvas changed, update Cuts in ArtRefresh.cs";
                return false;
            }
            var outPx = new Color32[cw * ch];
            for (int y = 0; y < ch; y++)
            for (int x = 0; x < cw; x++)
                outPx[y * cw + x] = px[Mathf.Clamp(c.y + y, 0, h - 1) * w + Mathf.Clamp(c.x + x, 0, w - 1)];

            var o = new Texture2D(cw, ch, TextureFormat.RGBA32, false);
            o.SetPixels32(BottomUp(outPx, cw, ch));
            o.Apply();
            File.WriteAllBytes(Path.GetFullPath(dst), o.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(o);
            AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(dst) is TextureImporter ti)
            {
                ti.userData = tag;
                ti.SaveAndReimport();
            }
            msg = "written " + cw + "x" + ch;
            return true;
        }

        /// <summary>Unity: hàng 0 = đáy ảnh. Đổi sang hàng 0 = đỉnh ảnh (như toạ độ px trong Photoshop).</summary>
        static Color32[] TopDown(Color32[] p, int w, int h)
        {
            var r = new Color32[p.Length];
            for (int y = 0; y < h; y++) Array.Copy(p, (h - 1 - y) * w, r, y * w, w);
            return r;
        }

        static Color32[] BottomUp(Color32[] p, int w, int h) => TopDown(p, w, h);

        /// <summary>Xoay 90° ngược chiều kim đồng hồ (ảnh hàng 0 = đỉnh): out[i, j] = in[j, w-1-i].</summary>
        static Color32[] RotCcw(Color32[] p, ref int w, ref int h)
        {
            int nw = h, nh = w;
            var r = new Color32[p.Length];
            for (int i = 0; i < nh; i++)
            for (int j = 0; j < nw; j++)
                r[i * nw + j] = p[j * w + (w - 1 - i)];
            w = nw;
            h = nh;
            return r;
        }

        static string Md5(byte[] data)
        {
            using (var md5 = MD5.Create())
                return BitConverter.ToString(md5.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }
    }
}
