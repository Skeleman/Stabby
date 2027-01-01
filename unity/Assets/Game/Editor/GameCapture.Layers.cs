using System.Collections.Generic;
using System.IO;
using Stabby.Viewer.Editor;
using Stabby.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float LayersHour = 15f, LayersEyeM = 6f;
        static readonly float LayersPatchM = float.TryParse(System.Environment.GetEnvironmentVariable("STABBY_LAYERS_M"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lm) && lm > 0 ? lm : 1f;
        static readonly int LayersPx = int.TryParse(System.Environment.GetEnvironmentVariable("STABBY_LAYERS_PX"), out var lp) && lp >= 64 ? lp : 2048;
        static readonly (string name, int mode, bool srgb)[] LayerModes = { ("albedo", System.Environment.GetEnvironmentVariable("STABBY_LAYERS_UNGRADED") == "1" ? 57 : 59, true), ("normal", 25, false), ("roughness", 60, false), ("ao", 61, false) };
        static readonly string[] LayerOrder = { "albedo", "normal", "height", "roughness", "ao" };
        static readonly string LayersSet = System.Environment.GetEnvironmentVariable("STABBY_LAYERS_SET");
        static readonly float LayersMinY = float.TryParse(System.Environment.GetEnvironmentVariable("STABBY_LAYERS_MIN_Y"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ly) ? ly : 6f;

        sealed class LayerSpot
        {
            public string Name, From = "";
            public Vector3 Target, Normal;
            public float Metres = LayersPatchM, Slab;
            public bool Bark;
            public System.Action Before, After;

            public static implicit operator LayerSpot((string name, Vector3 target, Vector3 normal) s) => new LayerSpot { Name = s.name, Target = s.target, Normal = s.normal };
        }

        [MenuItem("Stabby/Export material layers")]
        static void ExportLayersMenu()
        {
            SessionState.SetBool("StabbyLayersExport", true);
            Run();
        }

        static System.Collections.IEnumerator LayersTour(Camera cam, string shotDir)
        {
            GameStatus.HoldCamera = true;
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../out/layers"));
            Directory.CreateDirectory(outDir);
            Ground ground = default;
            GeneratedWorld map = null;
            MaterialLibrary lib = null;
            foreach (var w in Unity.Entities.World.All)
            {
                var s = w.GetExistingSystemManaged<ClientMapSystem>();
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (s?.Map == null || s.Materials?.Surface == null || q.CalculateEntityCount() != 1) continue;
                map = s.Map;
                lib = s.Materials;
                ground = q.GetSingleton<Ground>();
                break;
            }
            if (map == null) { GameStatus.Lines["~layers"] = GameStatus.Failure = "layers: no map"; yield break; }
            for (var w = ShowHour(LayersHour); w.MoveNext();) yield return null;
            var spots = LayerSpots(ground, map, lib);
            if (BoardAsked("")) for (var w = BoardSpots(ground, map, lib, spots); w.MoveNext();) yield return null;
            GrassViewSystem.Paused = true;
            bool post = false;
            cam.TryGetComponent<UniversalAdditionalCameraData>(out var add);
            if (add != null) { post = add.renderPostProcessing; add.renderPostProcessing = false; }
            bool ortho = cam.orthographic;
            float size = cam.orthographicSize, near = cam.nearClipPlane, far = cam.farClipPlane;
            cam.orthographic = true;
            Shader.EnableKeyword(TerrainColour.Keyword);
            var files = new List<string>();
            var frames = new List<string>();
            foreach (var spot in spots)
            {
                var (name, target, normal) = (spot.Name, spot.Target, spot.Normal);
                bool board = Boarded(name);
                cam.orthographicSize = spot.Metres / 2;
                cam.nearClipPlane = spot.Slab > 0 ? LayersEyeM - spot.Slab : 0.3f;
                cam.farClipPlane = spot.Slab > 0 ? LayersEyeM + spot.Slab : 4 * LayersEyeM;
                Shader.SetGlobalFloat("_StabbyFoliageOff", spot.Bark ? 0 : 1);
                spot.Before?.Invoke();
                var eye = target + normal * LayersEyeM;
                var up = Mathf.Abs(normal.y) > 0.9f ? Vector3.forward : Vector3.up;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(-normal, up));
                frames.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} {1:F5} {2:F5} {3:F5} {4:F5} {5:F5} {6:F5} {7:F5} {8:F5} {9:F5} {10:F2} {11:F2} {12:F2}", name, cam.transform.right.x, cam.transform.right.y, cam.transform.right.z, cam.transform.up.x, cam.transform.up.y, cam.transform.up.z, normal.x, normal.y, normal.z, target.x, target.y, target.z));
                frames[frames.Count - 1] += " " + spot.Metres.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + spot.From;
                LayerForce(lib, name, target.y);
                Shader.SetGlobalFloat("_StabbyTerrainDebug", board ? 0 : 59);
                for (var w = Settle(240); w.MoveNext();) yield return null;
                foreach (var (layer, mode, srgb) in LayerModes)
                {
                    if (spot.Bark && layer == "roughness") continue;
                    Shader.SetGlobalFloat("_StabbyTerrainDebug", board ? 0 : mode);
                    Shader.SetGlobalFloat("_StabbySurfaceDebug", board ? 1 + System.Array.FindIndex(LayerModes, l => l.name == layer) : 0);
                    for (var w = Settle(4); w.MoveNext();) yield return null;
                    var px = LayerRender(cam, srgb);
                    string path = Path.Combine(outDir, name + "-" + layer + ".png");
                    LayerWrite(path, px, srgb);
                    files.Add(path);
                    if (layer != "normal") continue;
                    var h = LayerHeight(px, normal, cam.transform.right, cam.transform.up, spot.Metres, out float lo, out float hi);
                    string hp = Path.Combine(outDir, name + "-height.png");
                    LayerWrite(hp, h, false);
                    files.Add(hp);
                    files.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "  {0}-height range {1:F4} m to {2:F4} m (0 to 1 grey), relief integrated from the shader normal", name, lo, hi));
                }
                spot.After?.Invoke();
            }
            if (boardRoot != null) Object.Destroy(boardRoot);
            Shader.SetGlobalFloat("_StabbySurfaceDebug", 0);
            Shader.SetGlobalVector("_StabbyTmForce", Vector4.zero);
            Shader.SetGlobalFloat("_StabbyTmProbe", 0);
            string framesPath = Path.Combine(outDir, "frames.txt");
            if (File.Exists(framesPath)) frames.InsertRange(0, System.Array.FindAll(File.ReadAllLines(framesPath), l => l != "" && !spots.Exists(s => s.Name.Split('.')[0] == l.Split(' ', '.')[0])));
            File.WriteAllText(framesPath, string.Join("\n", frames) + "\n");
            Shader.SetGlobalFloat("_StabbyTerrainDebug", 0);
            Shader.DisableKeyword(TerrainColour.Keyword);
            Shader.SetGlobalFloat("_StabbyFoliageOff", 0);
            GrassViewSystem.Paused = false;
            if (add != null) add.renderPostProcessing = post;
            cam.orthographic = ortho;
            cam.orthographicSize = size;
            cam.nearClipPlane = near;
            cam.farClipPlane = far;
            string list = "layers: " + spots.Count + " patches at " + LayersPx + " px, " + files.Count + " files\n" + string.Join("\n", files);
            GameStatus.Lines["~layers"] = list;
            Debug.Log(list);
            SessionState.SetBool("StabbyLayersExport", false);
        }

        static Color[] LayerRender(Camera cam, bool srgb)
        {
            GameStatus.ToolFrame = Time.frameCount;
            var rt = new RenderTexture(LayersPx, LayersPx, 24, srgb ? RenderTextureFormat.ARGB32 : RenderTextureFormat.ARGBFloat, srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(LayersPx, LayersPx, srgb ? TextureFormat.RGBA32 : TextureFormat.RGBAFloat, false, !srgb);
            tex.ReadPixels(new Rect(0, 0, LayersPx, LayersPx), 0, 0);
            var px = tex.GetPixels();
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            return px;
        }

        static void LayerWrite(string path, Color[] px, bool srgb)
        {
            var tex = new Texture2D(LayersPx, LayersPx, TextureFormat.RGB24, false, !srgb);
            var bytes = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++) bytes[i] = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(px[i].r) * 255), (byte)Mathf.RoundToInt(Mathf.Clamp01(px[i].g) * 255), (byte)Mathf.RoundToInt(Mathf.Clamp01(px[i].b) * 255), 255);
            tex.SetPixels32(bytes);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        static Color[] LayerHeight(Color[] normalPx, Vector3 face, Vector3 right, Vector3 up, float metres, out float lo, out float hi)
        {
            int n = LayersPx;
            float d = metres / n;
            var re = new float[2][];
            var im = new float[2][];
            for (int k = 0; k < 2; k++) { re[k] = new float[n * n]; im[k] = new float[n * n]; }
            double mx = 0, my = 0;
            for (int i = 0; i < n * n; i++)
            {
                var c = normalPx[i];
                var v = new Vector3(2 * c.r - 1, 2 * c.g - 1, 2 * c.b - 1);
                float nf = Mathf.Max(0.2f, Vector3.Dot(v, face));
                re[0][i] = -Vector3.Dot(v, right) / nf;
                re[1][i] = -Vector3.Dot(v, up) / nf;
                mx += re[0][i];
                my += re[1][i];
            }
            mx /= n * n;
            my /= n * n;
            for (int i = 0; i < n * n; i++) { re[0][i] -= (float)mx; re[1][i] -= (float)my; }
            Fft2(re[0], im[0], n, false);
            Fft2(re[1], im[1], n, false);
            var hr = new float[n * n];
            var hi2 = new float[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    float kx = 2 * Mathf.PI * (x <= n / 2 ? x : x - n) / (n * d), ky = 2 * Mathf.PI * (y <= n / 2 ? y : y - n) / (n * d), k2 = kx * kx + ky * ky;
                    if (k2 == 0) continue;
                    float ar = kx * re[0][i] + ky * re[1][i], ai = kx * im[0][i] + ky * im[1][i];
                    hr[i] = ai / k2;
                    hi2[i] = -ar / k2;
                }
            Fft2(hr, hi2, n, true);
            lo = float.MaxValue;
            hi = float.MinValue;
            for (int i = 0; i < n * n; i++) { lo = Mathf.Min(lo, hr[i]); hi = Mathf.Max(hi, hr[i]); }
            var o = new Color[n * n];
            float span = Mathf.Max(hi - lo, 1e-9f);
            for (int i = 0; i < n * n; i++) { float g = (hr[i] - lo) / span; o[i] = new Color(g, g, g, 1); }
            return o;
        }

        static void Fft2(float[] re, float[] im, int n, bool inverse)
        {
            var r = new float[n];
            var m = new float[n];
            for (int pass = 0; pass < 2; pass++)
                for (int a = 0; a < n; a++)
                {
                    for (int b = 0; b < n; b++) { int i = pass == 0 ? a * n + b : b * n + a; r[b] = re[i]; m[b] = im[i]; }
                    Fft1(r, m, inverse);
                    for (int b = 0; b < n; b++) { int i = pass == 0 ? a * n + b : b * n + a; re[i] = r[b]; im[i] = m[b]; }
                }
            if (inverse) for (int i = 0; i < n * n; i++) { re[i] /= n * n; im[i] /= n * n; }
        }

        static void Fft1(float[] re, float[] im, bool inverse)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = 2 * System.Math.PI / len * (inverse ? 1 : -1);
                double wr = System.Math.Cos(ang), wi = System.Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = i + k + len / 2;
                        double xr = re[b] * cr - im[b] * ci, xi = re[b] * ci + im[b] * cr;
                        re[b] = (float)(re[a] - xr);
                        im[b] = (float)(im[a] - xi);
                        re[a] = (float)(re[a] + xr);
                        im[a] = (float)(im[a] + xi);
                        double t = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = t;
                    }
                }
            }
        }

        static List<LayerSpot> LayerSpots(Ground ground, GeneratedWorld map, MaterialLibrary lib)
        {
            if (!string.IsNullOrEmpty(LayersSet)) return LayerSetSpots(ground, map, lib, System.Array.FindAll(LayersSet.Split(','), s => !Boarded(s)));
            var spots = new List<LayerSpot>();
            int n = map.Config.Size;
            float cm = map.Config.CellMeters;
            var seen = new HashSet<int>();
            bool cliff = false;
            float mid = n * cm / 2;
            var order = new List<int>();
            for (int z = 8; z < n - 8; z += 2)
                for (int x = 8; x < n - 8; x += 2) order.Add(z * n + x);
            order.Sort((a, b) => ((new Vector2(a % n * cm - mid, a / n * cm - mid)).sqrMagnitude).CompareTo((new Vector2(b % n * cm - mid, b / n * cm - mid)).sqrMagnitude));
            foreach (int i in order)
            {
                int x = i % n, z = i / n;
                if (map.Sea[i] || map.HeightOf(i) < 6f) continue;
                float gx = (map.HeightOf(i + 1) - map.HeightOf(i - 1)) / (2 * cm), gz = (map.HeightOf(i + n) - map.HeightOf(i - n)) / (2 * cm), s = Mathf.Sqrt(gx * gx + gz * gz);
                var p = new Vector3(x * cm, 0, z * cm);
                p.y = ground.HeightAt(p.x, p.z);
                if (!cliff && s > 2.2f)
                {
                    var nrm = new Vector3(-gx, 1, -gz).normalized;
                    var eye = p + nrm * LayersEyeM;
                    if (nrm.y < 0.4f && eye.y > ground.HeightAt(eye.x, eye.z) + 1f) { spots.Add(("cliff", p, nrm)); cliff = true; }
                }
                else if (s < 0.04f && spots.Count < 4 && map.Biome != null && map.Biome[i] >= 0 && seen.Add(map.Biome[i]) && lib.Surface.CoatOf(map.BiomeIds[map.Biome[i]]) >= 0)
                    spots.Add(("ground-" + map.BiomeIds[map.Biome[i]], p, Vector3.up));
                if (cliff && spots.Count >= 4) break;
            }
            return spots;
        }

        static void LayerForce(MaterialLibrary lib, string spot, float y)
        {
            string name = spot.StartsWith("rock-") ? spot.Substring(5).Split('-')[0] : null;
            int kind = name == null ? -1 : System.Array.IndexOf(MaterialLibrary.RockKindIds, name);
            Shader.SetGlobalFloat("_StabbyTmProbe", kind < 0 ? 0 : 4);
            if (kind < 0) { Shader.SetGlobalVector("_StabbyTmForce", Vector4.zero); return; }
            var beds = lib.Geology.BedBands(Stabby.Viewer.TerrainLook.BandStepM);
            var bands = System.Array.ConvertAll(beds, b => lib.Geology.Beds[b].Stratum);
            int best = -1, bestLen = 0;
            for (int k = 0; k < bands.Length; k++)
            {
                if (lib.Strata[bands[k]].Rock != name || (k > 0 && lib.Strata[bands[k - 1]].Rock == name)) continue;
                int e = k;
                while (e + 1 < bands.Length && lib.Strata[bands[e + 1]].Rock == name) e++;
                if (e - k + 1 > bestLen) { bestLen = e - k + 1; best = k; }
            }
            float level = best < 0 ? 0 : (best + bestLen * 0.5f) * Stabby.Viewer.TerrainLook.BandStepM;
            var c = Stabby.Viewer.TerrainLook.ToLinear(Stabby.Viewer.TerrainLook.Unpack(lib.RockMaterial((RockKind)kind).Color));
            Shader.SetGlobalVector("_StabbyTmForce", new Vector4(1, level - y, RockPatterns.Slots(lib)[kind] + 1, best < 0 ? 0 : 1));
            Shader.SetGlobalVector("_StabbyTmForceCol", new Vector4(c.x, c.y, c.z, 1));
        }

        static List<LayerSpot> LayerSetSpots(Ground ground, GeneratedWorld map, MaterialLibrary lib, string[] names)
        {
            var spots = new List<LayerSpot>();
            if (names.Length == 0) return spots;
            int n = map.Config.Size;
            float cm = map.Config.CellMeters, mid = n * cm / 2;
            var rock = RockMass.Of(map);
            var table = lib.GroundTable();
            var order = new List<int>();
            for (int z = 8; z < n - 8; z++)
                for (int x = 8; x < n - 8; x++) order.Add(z * n + x);
            order.Sort((a, b) => ((new Vector2(a % n * cm - mid, a / n * cm - mid)).sqrMagnitude).CompareTo((new Vector2(b % n * cm - mid, b / n * cm - mid)).sqrMagnitude));
            var edited = new bool[n * n];
            ref var eb = ref ground.Blob.Value;
            for (int k = 0; k < eb.Edits.Length; k++)
            {
                var e = eb.Edits[k];
                if (e.Kind != FeatureEdit.Carve && e.Shape != FeatureEdit.Overhang && e.Shape != FeatureEdit.Bridge) continue;
                int x0 = Mathf.Max(0, (int)((e.MinX - 4) / cm)), x1 = Mathf.Min(n - 1, (int)((e.MaxX + 4) / cm)), z0 = Mathf.Max(0, (int)((e.MinZ - 4) / cm)), z1 = Mathf.Min(n - 1, (int)((e.MaxZ + 4) / cm));
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++) edited[z * n + x] = true;
            }
            foreach (var name in names)
            {
                int kind = System.Array.IndexOf(MaterialLibrary.RockKindIds, name), gi = kind >= 0 ? -1 : table.FindIndex(m => m.Id == name);
                var picked = new List<int>();
                int cSteep = 0, cKind = 0, cStrata = 0;
                for (int pass = 0; pass < (kind >= 0 ? 3 : 2) && picked.Count < (kind >= 0 ? 3 : 1) && (pass < 2 || picked.Count == 0); pass++)
                {
                    float maxY = pass == 0 ? 0.4f : pass == 1 ? 0.5f : 0.7f, minDot = pass == 0 ? 0.95f : pass == 1 ? 0.85f : 0.5f;
                    int bestI = -1;
                    float bestS = float.MaxValue;
                    Vector3 bestP = default, bestN = default;
                    foreach (int i in order)
                    {
                        if (picked.Count >= (kind >= 0 ? 3 : 1)) break;
                        if (map.Sea[i] || map.HeightOf(i) < LayersMinY) continue;
                        int x = i % n, z = i / n;
                        bool near = false;
                        foreach (int q in picked) near |= Mathf.Abs(q % n - x) < 64 && Mathf.Abs(q / n - z) < 64;
                        if (near) continue;
                        float gx = (map.HeightOf(i + 1) - map.HeightOf(i - 1)) / (2 * cm), gz = (map.HeightOf(i + n) - map.HeightOf(i - n)) / (2 * cm), s = Mathf.Sqrt(gx * gx + gz * gz);
                        var p = new Vector3(x * cm, 0, z * cm);
                        p.y = ground.HeightAt(p.x, p.z);
                        string tag = picked.Count == 0 ? "" : "-" + (picked.Count + 1);
                        if (kind >= 0)
                        {
                            if (s < 2.2f) continue;
                            var nrm = new Vector3(-gx, 1, -gz).normalized;
                            var eye = p + nrm * LayersEyeM;
                            if (nrm.y >= maxY || eye.y <= ground.HeightAt(eye.x, eye.z) + 1f) continue;
                            cSteep++;
                            if (edited[i] || rock.RockAt(i, p.y) != (RockKind)kind || rock.RockAt(i, p.y - 3) != (RockKind)kind || rock.RockAt(i, p.y + 3) != (RockKind)kind) continue;
                            cKind++;
                            cStrata++;
                            bool even = true;
                            for (int dz = -1; dz <= 1 && even; dz++)
                                for (int dx = -1; dx <= 1 && even; dx++)
                                {
                                    int j = i + dz * n + dx;
                                    float hx = (map.HeightOf(j + 1) - map.HeightOf(j - 1)) / (2 * cm), hz = (map.HeightOf(j + n) - map.HeightOf(j - n)) / (2 * cm);
                                    var nj = new Vector3(-hx, 1, -hz).normalized;
                                    even = !map.Sea[j] && nj.y < maxY && Vector3.Dot(nj, nrm) > minDot;
                                }
                            if (!even) continue;
                            spots.Add(("rock-" + name + tag, p, nrm));
                            picked.Add(i);
                            continue;
                        }
                        if (gi < 0 || map.Ground == null || s > (pass == 0 ? 0.12f : 2f)) continue;
                        int span = pass == 0 ? 2 : 1;
                        bool all = true;
                        for (int dz = -span; dz <= span && all; dz++)
                            for (int dx = -span; dx <= span && all; dx++) all = map.Ground[i + dz * n + dx] == gi;
                        if (!all) continue;
                        if (pass == 1)
                        {
                            if (s < bestS) { bestS = s; bestI = i; bestP = p; bestN = new Vector3(-gx, 1, -gz).normalized; }
                            continue;
                        }
                        spots.Add(("ground-" + name, p, Vector3.up));
                        Debug.Log($"layers ground-{name} at {p.x:F0},{p.y:F1},{p.z:F0}");
                        picked.Add(i);
                    }
                    if (bestI >= 0) { spots.Add(("ground-" + name, bestP, bestN)); picked.Add(bestI); }
                }
                if (picked.Count == 0) Debug.LogWarning("layers: no spot for " + name + " (steep " + cSteep + ", kind " + cKind + ", strata " + cStrata + ", cells " + (gi < 0 || map.Ground == null ? 0 : System.Array.FindAll(map.Ground.Dense(), g => g == gi).Length) + ")");
            }
            return spots;
        }
    }
}
