using System;
using System.Globalization;
using System.IO;
using System.Text;
using Stabby.World;
using UnityEditor;
using UnityEngine;

namespace Stabby.Viewer.Editor
{
    static class NoiseTextureExport
    {
        public static void Run()
        {
            int code = 0;
            try
            {
                string dir = Environment.GetEnvironmentVariable("STABBY_NOISE_OUT");
                if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../out/noise"));
                Directory.CreateDirectory(dir);
                var log = new StringBuilder();
                Write(dir, "gradient", NoiseTextures.Gradient(), log);
                Write(dir, "value", NoiseTextures.Value(), log);
                File.WriteAllText(Path.Combine(dir, "ranges.txt"), log.ToString());
                Debug.Log("Stabby noise export: " + dir + "\n" + log);
            }
            catch (Exception e)
            {
                Debug.LogError("Stabby noise export failed: " + e);
                code = 1;
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        [MenuItem("Stabby/Export Noise Textures")]
        static void Menu() => Run();

        static void Write(string dir, string name, float[] f, StringBuilder log)
        {
            int n = NoiseTextures.Side;
            var lo = new float[3];
            var hi = new float[3];
            for (int c = 0; c < 3; c++) { lo[c] = float.MaxValue; hi[c] = float.MinValue; }
            for (int i = 0; i < n * n; i++)
                for (int c = 0; c < 3; c++) { lo[c] = Mathf.Min(lo[c], f[i * 4 + c]); hi[c] = Mathf.Max(hi[c], f[i * 4 + c]); }
            var rgb = new Texture2D(n, n, TextureFormat.RGB24, false, true);
            var grey = new Texture2D(n, n, TextureFormat.R8, false, true);
            var px = new Color32[n * n];
            var gp = new byte[n * n];
            for (int i = 0; i < n * n; i++)
            {
                byte r = Byte(f[i * 4], lo[0], hi[0]);
                px[i] = new Color32(r, Byte(f[i * 4 + 1], lo[1], hi[1]), Byte(f[i * 4 + 2], lo[2], hi[2]), 255);
                gp[i] = r;
            }
            rgb.SetPixels32(px);
            grey.SetPixelData(gp, 0);
            File.WriteAllBytes(Path.Combine(dir, name + "-rgb.png"), rgb.EncodeToPNG());
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), grey.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(rgb);
            UnityEngine.Object.DestroyImmediate(grey);
            for (int c = 0; c < 3; c++) log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} {1} {2:F4} {3:F4}", name, "vxy"[c], lo[c], hi[c]));
        }

        static byte Byte(float v, float lo, float hi) => (byte)Mathf.RoundToInt(Mathf.Clamp01((v - lo) / Mathf.Max(hi - lo, 1e-6f)) * 255);
    }
}
