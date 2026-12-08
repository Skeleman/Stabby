using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Stabby.Content;
using Stabby.Game;
using Stabby.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Stabby.Viewer.Editor
{
    public static class TerrainColour
    {
        public const string Keyword = "STABBY_TERRAIN_DEBUG";

        public struct Mode
        {
            public int Id;
            public string Name, Group, Source;
        }

        public struct Row
        {
            public string Text;
            public Color? Swatch;
            public Row(string text, Color? swatch = null) { Text = text; Swatch = swatch; }
        }

        public sealed class Live
        {
            public GeneratedWorld Map;
            public List<BiomeDef> Defs;
            public MaterialLibrary Lib;
            public Ground Ground;
            public bool HasGround;
        }

        public sealed class Swatch
        {
            public string Root, Label, Path, AnchorKey, AnchorValue, ColourKey;
            public uint Rgb;
            public readonly List<string> Flags = new List<string>();
            public string Key => Path + "|" + AnchorKey + "|" + AnchorValue + "|" + ColourKey;
        }

        public static readonly Mode[] Modes =
        {
            new Mode { Id = 0, Name = "Off", Group = "Colour", Source = "debug keyword off, zero cost" },
            new Mode { Id = 1, Name = "Biome id", Group = "Colour", Source = "_StabbyBiome palette slot, legend colours" },
            new Mode { Id = 2, Name = "Coat weights", Group = "Colour", Source = "TmCoatAt: grass green, soil brown, sand yellow, snow white" },
            new Mode { Id = 3, Name = "Base coat (palette)", Group = "Colour", Source = "vertex tint: TerrainLook.Palette, bilinear per cell" },
            new Mode { Id = 5, Name = "Tone weight", Group = "Colour", Source = "TmTone alpha: mottle x noise (materials.json tones)" },
            new Mode { Id = 4, Name = "Toned coat", Group = "Colour", Source = "lerp(palette, tone rgb, tone weight)" },
            new Mode { Id = 12, Name = "Albedo before patch tone", Group = "Colour", Source = "after coats, rock, earth, overlays" },
            new Mode { Id = 6, Name = "Patch tone tf^2 (x0.5)", Group = "Colour", Source = "TmGroundPatch + tmLand + curvature" },
            new Mode { Id = 7, Name = "Ground patch R dry G worn B wet", Group = "Colour", Source = "TmGroundPatch" },
            new Mode { Id = 9, Name = "Silt", Group = "Colour", Source = "TmGrowth: (grass+soil) x (1 - growth)" },
            new Mode { Id = 8, Name = "Growth", Group = "Colour", Source = "TmGrowth" },
            new Mode { Id = 10, Name = "Wet", Group = "Colour", Source = "TmWet" },
            new Mode { Id = 11, Name = "Damp", Group = "Colour", Source = "TmWet" },
            new Mode { Id = 13, Name = "Final unlit albedo", Group = "Colour", Source = "after ContactGround (VertexLit)" },
            new Mode { Id = 20, Name = "Coat bump", Group = "Normals", Source = "TmCoatBump" },
            new Mode { Id = 21, Name = "Rock relief", Group = "Normals", Source = "TmRockRelief" },
            new Mode { Id = 22, Name = "Wall beds", Group = "Normals", Source = "TmGroove / TmChip / TmWallCrack" },
            new Mode { Id = 23, Name = "Micro", Group = "Normals", Source = "TmMicro" },
            new Mode { Id = 24, Name = "Earth bank", Group = "Normals", Source = "TmEarth" },
            new Mode { Id = 25, Name = "Final normal", Group = "Normals", Source = "TmEvaluate output" },
            new Mode { Id = 30, Name = "Rock mix", Group = "Masks", Source = "TmRock" },
            new Mode { Id = 31, Name = "Scree", Group = "Masks", Source = "TmEarth" },
            new Mode { Id = 32, Name = "Lichen", Group = "Masks", Source = "TmLichen" },
            new Mode { Id = 33, Name = "Litter cover", Group = "Masks", Source = "TmLitter" },
            new Mode { Id = 34, Name = "Litter moss", Group = "Masks", Source = "TmLitter" },
            new Mode { Id = 35, Name = "Stone cover", Group = "Masks", Source = "TmStoneCover" },
            new Mode { Id = 36, Name = "Stone moss", Group = "Masks", Source = "TmStoneCover" },
            new Mode { Id = 37, Name = "Pebbles", Group = "Masks", Source = "TmPebbles" },
            new Mode { Id = 38, Name = "Specks / grit", Group = "Masks", Source = "TmFleck" },
            new Mode { Id = 39, Name = "Swash", Group = "Masks", Source = "TmSwash" },
            new Mode { Id = 40, Name = "Snow", Group = "Masks", Source = "TmSnow, coat snow weight" },
            new Mode { Id = 41, Name = "Canopy", Group = "Masks", Source = "TmFloorCover" },
            new Mode { Id = 42, Name = "Floor cover", Group = "Masks", Source = "TmFloorCover" },
            new Mode { Id = 43, Name = "Octave fade (rungs 0/1/2)", Group = "Masks", Source = "OrgRungW (Organic.hlsl)" },
        };

        public static int Current { get; private set; }

        public static Mode Find(int id) => Modes.FirstOrDefault(m => m.Id == id);

        public static void SetMode(int id, Live live = null)
        {
            Current = id;
            if (id == 0) Shader.DisableKeyword(Keyword);
            else
            {
                Shader.SetGlobalVectorArray("_StabbyDebugColors", Legend(live?.Defs));
                Shader.SetGlobalFloat("_StabbyTerrainDebug", id);
                Shader.EnableKeyword(Keyword);
            }
            var cam = Camera.main;
            if (cam != null && cam.TryGetComponent<UniversalAdditionalCameraData>(out var add))
            {
                if (id != 0 && add.renderPostProcessing) { add.renderPostProcessing = false; postWasOn = true; }
                else if (id == 0 && postWasOn) { add.renderPostProcessing = true; postWasOn = false; }
            }
            SceneView.RepaintAll();
        }

        static bool postWasOn;

        public static Vector4[] Legend(IReadOnlyList<BiomeDef> defs)
        {
            var t = new Vector4[TerrainLook.PaletteMax];
            t[0] = new Vector4(0.95f, 0.9f, 0.6f, 1);
            t[1] = new Vector4(1, 0, 1, 1);
            for (int k = 2; k < t.Length; k++)
            {
                var c = Color.HSVToRGB(Mathf.Repeat((k - 2) * 0.618034f + 0.08f, 1f) * 0.72f, (k & 1) == 0 ? 0.75f : 0.5f, (k & 2) == 0 ? 0.95f : 0.65f);
                t[k] = new Vector4(c.r, c.g, c.b, 1);
            }
            return t;
        }

        public static string SlotName(IReadOnlyList<BiomeDef> defs, int slot) =>
            slot == 0 ? "sea sand" : slot == 1 ? "no biome (green fallback 0x8DAA5E)" : defs != null && slot - 2 < defs.Count ? defs[slot - 2].Id : "slot " + slot;

        public static Live FindLive()
        {
            foreach (var w in Unity.Entities.World.All)
            {
                var sys = w.GetExistingSystemManaged<ClientMapSystem>();
                if (sys?.Map == null || sys.Defs == null) continue;
                var live = new Live { Map = sys.Map, Defs = sys.Defs, Lib = sys.Materials };
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() == 1) { live.Ground = q.GetSingleton<Ground>(); live.HasGround = true; }
                return live;
            }
            return null;
        }

        public static string Hex(uint rgb) => "#" + rgb.ToString("x6");

        public static Color Srgb(uint rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        public static uint Pack(Color srgb) => (uint)Mathf.RoundToInt(Mathf.Clamp01(srgb.r) * 255) << 16 | (uint)Mathf.RoundToInt(Mathf.Clamp01(srgb.g) * 255) << 8 | (uint)Mathf.RoundToInt(Mathf.Clamp01(srgb.b) * 255);

        public static bool Green(Color srgb)
        {
            Color.RGBToHSV(srgb, out float h, out float s, out float v);
            return h > 0.17f && h < 0.45f && s > 0.18f && v > 0.08f;
        }

        public static string Describe(Color linear)
        {
            var s = new Color(Mathf.LinearToGammaSpace(linear.r), Mathf.LinearToGammaSpace(linear.g), Mathf.LinearToGammaSpace(linear.b));
            Color.RGBToHSV(s, out float h, out float sa, out float v);
            return string.Format(CultureInfo.InvariantCulture, "{0} lin {1:F3} {2:F3} {3:F3} hsv {4:F0} {5:F2} {6:F2}{7}", Hex(Pack(s)), linear.r, linear.g, linear.b, h * 360, sa, v, Green(s) ? " GREEN" : "");
        }

        public static List<Swatch> Swatches(IReadOnlyList<BiomeDef> defs, MaterialLibrary lib, string biomesPath, string materialsPath)
        {
            var list = new List<Swatch>();
            var sd = lib?.Surface;
            var coatUsers = new Dictionary<string, List<string>>();
            foreach (var d in defs)
            {
                var c = sd?.ToneOf(d.Id)?.Coat;
                if (string.IsNullOrEmpty(c)) continue;
                if (!coatUsers.TryGetValue(c, out var u)) coatUsers[c] = u = new List<string>();
                u.Add(d.Id);
            }
            foreach (var d in defs)
            {
                var tone = sd?.ToneOf(d.Id);
                var coat = lib?.Find(tone?.Coat ?? "");
                if (coat != null)
                {
                    var s = new Swatch { Root = d.Id, Label = "palette: coat " + coat.Id + " (base coat + grass blades)", Path = materialsPath, AnchorKey = "id", AnchorValue = coat.Id, ColourKey = "color", Rgb = coat.Color };
                    var others = coatUsers[coat.Id].Where(o => o != d.Id).ToList();
                    if (others.Count > 0) s.Flags.Add("coat shared with " + string.Join(", ", others));
                    if (!coat.Id.StartsWith(d.Id)) s.Flags.Add("coat named for another biome");
                    list.Add(s);
                }
                var b = new Swatch { Root = d.Id, Label = "biomes.json color", Path = biomesPath, AnchorKey = "id", AnchorValue = d.Id, ColourKey = "color", Rgb = d.Color };
                if (coat != null) b.Flags.Add(coat.Color == d.Color ? "duplicates coat colour; unused" : "shadowed by coat; unused by terrain");
                else b.Flags.Add("no tone coat: this is the palette colour");
                list.Add(b);
                var zones = new List<string> { d.Id };
                zones.AddRange(d.Variants.Select(v => d.Id + "/" + v.Id));
                foreach (var z in zones)
                {
                    var own = sd?.ToneOf(z);
                    var t = own ?? sd?.ToneOf(d.Id);
                    int kind = sd == null ? -1 : sd.CoatOf(z);
                    if (kind < 0 && sd != null) kind = sd.CoatOf(d.Id);
                    var kindName = kind < 0 ? "none -> grass channel" : SurfaceDetail.CoatKinds[kind];
                    if (t == null)
                    {
                        var n = new Swatch { Root = d.Id, Label = "zone " + z + ": no tone, coat kind " + kindName, Rgb = 0 };
                        n.Flags.Add("no tone");
                        if (kind < 0) n.Flags.Add("CoatOf < 0: grass fallback");
                        list.Add(n);
                        continue;
                    }
                    var s = new Swatch { Root = d.Id, Label = string.Format(CultureInfo.InvariantCulture, "zone {0}: tone mottle {1:F2}, coat kind {2}", z, t.Mottle, kindName), Path = materialsPath, AnchorKey = "biome", AnchorValue = t.Biome, ColourKey = "tone", Rgb = t.Tone };
                    if (own == null && z != d.Id) s.Flags.Add("inherits root tone");
                    if (z != d.Id && own != null && own.Coat != tone?.Coat) s.Flags.Add("variant coat " + own.Coat + " ignored by palette (root only)");
                    if (kind < 0) s.Flags.Add("CoatOf < 0: grass fallback");
                    list.Add(s);
                }
            }
            var byHex = new Dictionary<uint, HashSet<string>>();
            foreach (var s in list)
            {
                if (s.Path == null) continue;
                if (!byHex.TryGetValue(s.Rgb, out var r)) byHex[s.Rgb] = r = new HashSet<string>();
                r.Add(s.Root);
            }
            foreach (var s in list)
            {
                if (s.Path == null) continue;
                var others = byHex[s.Rgb].Where(o => o != s.Root).ToList();
                if (others.Count > 0) s.Flags.Add("same hex in " + string.Join(", ", others));
                if (Green(Srgb(s.Rgb))) s.Flags.Add("green");
            }
            return list;
        }

        public static int Line(Swatch s) => s.Path == null ? -1 : ColourEdit.Line(s.Path, s.AnchorKey, s.AnchorValue);

        public static void Ping(Swatch s)
        {
            if (s.Path == null) return;
            UnityEditorInternal.InternalEditorUtility.OpenFileAtLineExternal(s.Path, Mathf.Max(1, Line(s)));
        }

        public static bool Write(Swatch s, Color srgb, Live live)
        {
            if (s.Path == null || !ColourEdit.Write(s.Path, s.AnchorKey, s.AnchorValue, s.ColourKey, Hex(Pack(srgb)))) return false;
            Recolour(live);
            return true;
        }

        public static string Recolour(Live live)
        {
            if (live == null) return "no live map: JSON written, view refreshes on next load";
            var defs = ContentFiles.Biomes();
            var lib = ContentFiles.Materials(ContentFiles.MaterialsPath);
            if (defs.Count != live.Defs.Count || defs.Where((d, k) => d.Id != live.Defs[k].Id).Any()) return "biome list changed: restart to see it";
            var pal = TerrainLook.Palette(lib, defs);
            Shader.SetGlobalVectorArray("_StabbyBiomeColors", pal);
            var w = live.Map;
            int n = w.Config.Size;
            var tint = Shader.GetGlobalTexture("_StabbyBiomeTint");
            if (tint != null && tint.width == n)
            {
                var rgba = new byte[n * n * 4];
                for (int i = 0; i < n * n; i++)
                {
                    var p = pal[TerrainLook.PaletteSlot(w, i)];
                    rgba[4 * i] = (byte)Mathf.RoundToInt(Mathf.Clamp01(p.x) * 255);
                    rgba[4 * i + 1] = (byte)Mathf.RoundToInt(Mathf.Clamp01(p.y) * 255);
                    rgba[4 * i + 2] = (byte)Mathf.RoundToInt(Mathf.Clamp01(p.z) * 255);
                    rgba[4 * i + 3] = 255;
                }
                Upload(tint, rgba, n);
            }
            var tone = Shader.GetGlobalTexture("_StabbyTone");
            if (lib.Surface != null && tone != null && tone.width == n) Upload(tone, lib.Surface.ToneWeights(w), n);
            live.Defs = defs;
            live.Lib = lib;
            SceneView.RepaintAll();
            return "recoloured live view";
        }

        static void Upload(Texture dst, byte[] rgba, int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false, true);
            t.SetPixelData(rgba, 0);
            t.Apply(false);
            Graphics.CopyTexture(t, 0, 0, dst, 0, 0);
            Object.DestroyImmediate(t);
        }

        static readonly int[] ReadModes = { 1, 53, 52, 5, 54, 50, 51, 57, 55, 56, 58, 59, 13, 7, 20, 21, 22, 23, 24, 25, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43 };

        public static void Veils(bool on)
        {
            var scene = Object.FindFirstObjectByType<GameScene>();
            if (scene == null) return;
            foreach (var v in new[] { scene.WaterMaterial, scene.MistMaterial })
                if (v != null && v != scene.TerrainMaterial) v.SetShaderPassEnabled("UniversalForward", on);
        }

        public static Dictionary<int, Color> Read(Camera src, Vector2 px)
        {
            var reads = new Dictionary<int, Color>();
            int w = src.pixelWidth, h = src.pixelHeight, x = Mathf.Clamp((int)px.x, 0, w - 1), y = Mathf.Clamp((int)px.y, 0, h - 1);
            var go = new GameObject("TerrainColourProbe") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(src);
            cam.enabled = false;
            cam.cameraType = CameraType.Game;
            cam.rect = new Rect(0, 0, 1, 1);
            cam.allowHDR = true;
            cam.allowMSAA = false;
            var add = cam.GetUniversalAdditionalCameraData();
            add.renderPostProcessing = false;
            add.antialiasing = AntialiasingMode.None;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var one = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            cam.targetTexture = rt;
            bool grass = GrassViewSystem.Paused, on = Current != 0;
            GrassViewSystem.Paused = true;
            Veils(false);
            var prev = RenderTexture.active;
            Shader.EnableKeyword(Keyword);
            try
            {
                foreach (var m in ReadModes)
                {
                    Shader.SetGlobalFloat("_StabbyTerrainDebug", m);
                    cam.Render();
                    RenderTexture.active = rt;
                    one.ReadPixels(new Rect(x, y, 1, 1), 0, 0);
                    one.Apply(false);
                    reads[m] = one.GetPixel(0, 0);
                }
            }
            finally
            {
                RenderTexture.active = prev;
                GrassViewSystem.Paused = grass;
                Veils(true);
                Shader.SetGlobalFloat("_StabbyTerrainDebug", Current);
                if (!on) Shader.DisableKeyword(Keyword);
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(one);
                Object.DestroyImmediate(go);
            }
            return reads;
        }

        public static bool Hit(Live live, Ray ray, out Vector3 at)
        {
            at = default;
            if (live == null || !live.HasGround) return false;
            float prev = 0f;
            for (float t = 0.5f; t < 6000f; t += Mathf.Max(0.5f, t * 0.005f))
            {
                var p = ray.GetPoint(t);
                if (p.y <= live.Ground.HeightAt(p.x, p.z))
                {
                    float a = prev, b = t;
                    for (int k = 0; k < 24; k++)
                    {
                        float c = 0.5f * (a + b);
                        var q = ray.GetPoint(c);
                        if (q.y <= live.Ground.HeightAt(q.x, q.z)) b = c; else a = c;
                    }
                    at = ray.GetPoint(b);
                    return true;
                }
                prev = t;
            }
            return false;
        }

        public static List<Row> Probe(Camera src, Vector2 px)
        {
            var rows = new List<Row>();
            var live = FindLive();
            var reads = Read(src, px);
            var defs = live?.Defs;
            var ray = src.ScreenPointToRay(new Vector3(px.x + src.pixelRect.x, px.y + src.pixelRect.y, 0));
            rows.Add(new Row(string.Format(CultureInfo.InvariantCulture, "pixel {0:F0},{1:F0} of {2}x{3} ({4})", px.x, px.y, src.pixelWidth, src.pixelHeight, src.name)));
            if (Hit(live, ray, out var at)) Where(rows, live, at);
            else rows.Add(new Row(live == null ? "no live map (enter play mode for the CPU chain)" : "ray missed the ground heightfield"));
            var leg = Legend(defs);
            var r1 = reads[1];
            var s1 = new Color(Mathf.LinearToGammaSpace(r1.r), Mathf.LinearToGammaSpace(r1.g), Mathf.LinearToGammaSpace(r1.b));
            int slot = 0;
            float best = float.MaxValue;
            for (int k = 0; k < leg.Length; k++)
            {
                float d = (new Vector3(leg[k].x, leg[k].y, leg[k].z) - new Vector3(s1.r, s1.g, s1.b)).sqrMagnitude;
                if (d < best) { best = d; slot = k; }
            }
            rows.Add(new Row("GPU biome slot (nearest texel): " + slot + " " + SlotName(defs, slot) + (best > 0.01f ? " (not terrain?)" : "")));
            rows.Add(new Row("Colour chain (GPU readback, linear):"));
            Step(rows, "1 palette coat in", reads[53], "TerrainLook.Palette via _StabbyBiomeTint (bilinear)");
            Step(rows, "2 tone rgb", reads[52], "_StabbyTone (materials.json tones)");
            rows.Add(new Row(string.Format(CultureInfo.InvariantCulture, "   tone weight {0:F3} (TmTone: mottle x noise)", reads[51].g)));
            Step(rows, "3 toned coat", reads[54], "lerp(palette, tone, weight)");
            rows.Add(new Row(string.Format(CultureInfo.InvariantCulture, "4 coat weights grass {0:F2} soil {1:F2} sand {2:F2} snow {3:F2} (TmCoatAt)", reads[50].r, reads[50].g, reads[50].b, reads[51].r)));
            rows.Add(new Row(string.Format(CultureInfo.InvariantCulture, "   growth {0:F2} silt {1:F2} rock mix {2:F2} (TmGrowth, TmRock)", reads[51].b, reads[55].g, reads[55].b)));
            Step(rows, "5 albedo before patch", reads[57], "TmGrass/TmSoil/TmSand/TmSnow + overlays");
            rows.Add(new Row(string.Format(CultureInfo.InvariantCulture, "6 patch tone tf^2 {0:F3}; patch dry {1:F2} worn {2:F2} wet {3:F2} (TmGroundPatch)", reads[55].r, reads[7].r, reads[7].g, reads[7].b)));
            rows.Add(new Row(string.Format(CultureInfo.InvariantCulture, "7 wet {0:F2} damp {1:F2} (TmWet)", reads[56].r, reads[56].g)));
            Step(rows, "8 TmEvaluate albedo", reads[59], "TmOut.albedo");
            Step(rows, "9 final unlit albedo", reads[13], "after ContactGround");
            rows.Add(new Row(string.Format(CultureInfo.InvariantCulture, "Footprint fp {0:F4} m/px; octave rungs {1:F2} {2:F2} {3:F2} (OrgRungW)", reads[58].r, reads[43].r, reads[43].g, reads[43].b)));
            rows.Add(new Row("Layers (weight, function):"));
            foreach (var m in Modes)
            {
                if (m.Group != "Masks" || m.Id == 43) continue;
                float v = reads[m.Id].r;
                if (v > 0.002f) rows.Add(new Row(string.Format(CultureInfo.InvariantCulture, "   {0} {1:F2} ({2})", m.Name, v, m.Source)));
            }
            foreach (var m in Modes)
            {
                if (m.Group != "Normals") continue;
                var c = reads[m.Id];
                var nv = new Vector3(2 * c.r - 1, 2 * c.g - 1, 2 * c.b - 1);
                rows.Add(new Row(string.Format(CultureInfo.InvariantCulture, "   normal {0} {1:F2} {2:F2} {3:F2} tilt {4:F1} deg ({5})", m.Name, nv.x, nv.y, nv.z, Vector3.Angle(nv, Vector3.up), m.Source)));
            }
            return rows;
        }

        static void Step(List<Row> rows, string label, Color linear, string source)
        {
            var s = new Color(Mathf.LinearToGammaSpace(linear.r), Mathf.LinearToGammaSpace(linear.g), Mathf.LinearToGammaSpace(linear.b));
            rows.Add(new Row(label + " " + Describe(linear) + "  <- " + source, s));
        }

        static void Where(List<Row> rows, Live live, Vector3 at)
        {
            var w = live.Map;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            int cx = Mathf.Clamp((int)(at.x / cm), 0, n - 1), cz = Mathf.Clamp((int)(at.z / cm), 0, n - 1), i = cz * n + cx;
            int zone = BiomeBorder.Zone(w, at.x, at.z);
            string zid = zone >= 0 && zone < w.Zones.Length ? w.Zones[zone] : "(none)", root = Biomes.BiomeOf(zid);
            rows.Add(new Row(string.Format(CultureInfo.InvariantCulture, "world {0:F1} {1:F1} {2:F1} cell {3},{4}", at.x, at.y, at.z, cx, cz)));
            rows.Add(new Row("zone " + zid + " root " + root + (w.Sea[i] ? " (sea cell)" : "")));
            float fx = at.x / cm - 0.5f, fz = at.z / cm - 0.5f;
            int x0 = Mathf.FloorToInt(fx), z0 = Mathf.FloorToInt(fz);
            float tx = fx - x0, tz = fz - z0;
            var blend = new Dictionary<int, float>();
            for (int k = 0; k < 4; k++)
            {
                int qx = Mathf.Clamp(x0 + (k & 1), 0, n - 1), qz = Mathf.Clamp(z0 + (k >> 1), 0, n - 1);
                float wt = ((k & 1) == 1 ? tx : 1 - tx) * ((k >> 1) == 1 ? tz : 1 - tz);
                int s = TerrainLook.PaletteSlot(w, qz * n + qx);
                blend.TryGetValue(s, out float v);
                blend[s] = v + wt;
            }
            rows.Add(new Row("palette blend (4 corner cells, unwarped, approximate):"));
            var sd = live.Lib?.Surface;
            foreach (var kv in blend.OrderByDescending(e => e.Value))
            {
                string src;
                uint rgb;
                if (kv.Key == 0) { src = "TerrainLook.Sand"; rgb = Pack(new Color(TerrainLook.Sand.x, TerrainLook.Sand.y, TerrainLook.Sand.z)); }
                else if (kv.Key == 1) { src = "fallback 0x8DAA5E in TerrainLook.Palette"; rgb = 0x8DAA5E; }
                else
                {
                    var d = live.Defs[kv.Key - 2];
                    var coat = live.Lib?.Find(sd?.ToneOf(d.Id)?.Coat ?? "");
                    src = coat != null ? "materials.json id " + coat.Id + " color" : "biomes.json id " + d.Id + " color (no tone coat)";
                    rgb = coat != null ? coat.Color : d.Color;
                }
                rows.Add(new Row(string.Format(CultureInfo.InvariantCulture, "   {0:P0} {1} {2} <- {3}", kv.Value, SlotName(live.Defs, kv.Key), Hex(rgb), src), Srgb(rgb)));
            }
            if (sd == null) return;
            var t = sd.ToneOf(zid) ?? sd.ToneOf(root);
            rows.Add(t == null ? new Row("tone: none for " + zid) : new Row(string.Format(CultureInfo.InvariantCulture, "tone {0} mottle {1:F2} <- materials.json tones biome {2}{3}", Hex(t.Tone), t.Mottle, t.Biome, t.Biome != zid ? " (inherited)" : ""), Srgb(t.Tone)));
            int kind = sd.CoatOf(zid);
            if (kind < 0) kind = sd.CoatOf(root);
            rows.Add(new Row("coat kind " + (kind < 0 ? "none: CoatOf < 0, grass channel" : SurfaceDetail.CoatKinds[kind]) + (w.Sea[i] ? " (sea -> sand)" : "")));
        }
    }
}
