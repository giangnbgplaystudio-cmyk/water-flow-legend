using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.PlumberRush.EditorTools
{
    /// <summary>
    /// Thay art Plumber Rush: designer ghi đè PNG cùng tên trong Sprites/PlumberRush2D (xem README.md ở đó), .meta giữ nguyên
    /// (PPU 140, pivot, 9-slice) nên prefab đổi ngay. Khi đổi kích thước canvas / pivot, hoặc đổi PNG là nguồn của _Generated/,
    /// chạy menu này: sinh lại _Generated/ (mảnh cắt + dải màu chất) rồi dựng lại part + element prefab tại chỗ (giữ GUID).
    /// </summary>
    public static class PRArtRefresh
    {
        const string Root = FLPaths.SpritesPR + "/";
        const string CutTag = "PRCut:";
        const string ReportPath = "Temp/PR_ArtRefresh.txt";

        /// <summary>Mảnh cắt từ PNG nguồn cho các piece Flow Legend reskin (Res/Prefabs/FlowLegend/Pipes...).
        /// rect tính bằng px từ góc TRÊN-TRÁI của PNG nguồn (đã xoay); rot = số lần xoay 90° ngược chiều kim đồng hồ.</summary>
        struct Cut
        {
            public string src, dst;
            public int rot, x, y, w, h; // w/h <= 0: lấy hết
        }

        static readonly Cut[] Cuts =
        {
            // đai ống c nằm ngang, đặt trên mối nối 2 ống thẳng
            new Cut { src = "Pipe/Basic/pipe_clamp.png", dst = "_Generated/pipe_clamp_seam.png", rot = 1 },
            // góc trên-phải của cút d_2 (phần cong), 68 x 66 px
            new Cut { src = "Pipe/Basic/pipe_elbow.png", dst = "_Generated/pipe_elbow_corner.png", x = 84, y = 0, w = 68, h = 66 },
            // phần giữa thanh ngang của T d_4 (chỗ chia nhánh), 91 x 71 px
            new Cut { src = "Pipe/Basic/joint_tee.png", dst = "_Generated/joint_tee_core.png", x = 47, y = 0, w = 91, h = 71 },
        };

        [MenuItem("FlowLegend/Plumber Rush/Refresh Art (after replacing sprites)", false, 300)]
        public static void RefreshMenu()
        {
            var log = Refresh();
            File.WriteAllText(ReportPath, log);
            Debug.Log(log);
        }

        /// <summary>Sinh lại _Generated/ rồi dựng lại element (PRElementBuilder.Build). Trả về log.</summary>
        public static string Refresh()
        {
            var sb = new StringBuilder();
            sb.AppendLine("[PlumberRush] Refresh Art " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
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
            PRElementBuilder.Build(build);
            sb.AppendLine("  cuts regenerated: " + written + "/" + Cuts.Length);
            sb.Append(build);
            sb.AppendLine("  validate: " + PRElementBuilder.Validate(out int problems).Trim().Replace("\n", "\n    "));
            sb.AppendLine("  validate problems: " + problems);
            AssetDatabase.SaveAssets();
            return sb.ToString();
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
            if (c.x < 0 || c.y < 0 || c.x + cw > w || c.y + ch > h)
            {
                msg = "! cut rect " + c.x + "," + c.y + " " + cw + "x" + ch + " is outside the " + w + "x" + h +
                      " source: the source canvas changed, update Cuts in PRArtRefresh.cs";
                return false;
            }
            var outPx = new Color32[cw * ch];
            for (int y = 0; y < ch; y++)
            for (int x = 0; x < cw; x++)
                outPx[y * cw + x] = px[(c.y + y) * w + c.x + x];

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
