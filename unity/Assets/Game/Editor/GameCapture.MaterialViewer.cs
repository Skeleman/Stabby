using System.Collections.Generic;
using System.IO;
using System.Linq;
using Stabby.Viewer;
using Stabby.Viewer.Editor;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const int MvW = 1600, MvH = 900, MvPanel = 760, MvFont = 12, MvLine = 15;

        static System.Collections.IEnumerator MaterialViewerTour(Camera cam, string dir)
        {
            var live = TerrainColour.FindLive();
            if (live == null || !live.HasGround) { GameStatus.Lines["~materialviewer"] = GameStatus.Failure = "materialviewer: no map"; yield break; }
            var pick = BankSpot(live.Map, live.Ground, out int at, out _);
            if (pick == null) { GameStatus.Lines["~materialviewer"] = GameStatus.Failure = "materialviewer: no river bank"; yield break; }
            BankPose(pick, at, out var eye, out var look, out var mid);
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            for (var w = ShowHour(15.5f); w.MoveNext();) yield return null;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
            for (var w = Settle(240); w.MoveNext();) yield return null;
            MvShot(cam, null, "warmup", 0, new List<TerrainColour.Row>());
            var defs = live.Defs;
            var legend = TerrainColour.Legend(defs);
            var legendRows = Enumerable.Range(0, defs.Count + 2).Select(k => new TerrainColour.Row(k + " " + TerrainColour.SlotName(defs, k), new Color(legend[k].x, legend[k].y, legend[k].z))).ToList();
            foreach (var (name, mode) in new[] { ("mv-biome", 1), ("mv-coats", 2), ("mv-base", 3), ("mv-final", 13), ("mv-normals", 25), ("mv-mask", 35), ("mv-fade", 43) })
                MvShot(cam, dir, name, mode, mode == 1 ? legendRows : new List<TerrainColour.Row>());
            var bank = mid + (look - mid) * 0.6f;
            bank.y = live.Ground.HeightAt(bank.x, bank.z);
            var px = MvGreenPixel(cam, live, bank, mid.y + 0.3f);
            var rt = new RenderTexture(MvW, MvH, 24);
            cam.targetTexture = rt;
            var rows = TerrainColour.Probe(cam, px);
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            GameStatus.Lines["~materialviewer"] = "materialviewer: probe at " + px + "\n" + string.Join("\n", rows.Select(r => r.Text));
            MvShot(cam, dir, "mv-probe", 0, rows, px);
            var flagged = TerrainColour.Swatches(defs, live.Lib, ContentFiles.BiomesPath, ContentFiles.MaterialsPath)
                .Where(s => s.Flags.Count > 0)
                .SelectMany(s => new[] { new TerrainColour.Row(s.Root + ": " + (s.Path == null ? "" : TerrainColour.Hex(s.Rgb) + " ") + s.Label, s.Path == null ? (Color?)null : TerrainColour.Srgb(s.Rgb)), new TerrainColour.Row("    ! " + string.Join("; ", s.Flags)) })
                .ToList();
            MvShot(cam, dir, "mv-swatch", 0, flagged);
            TerrainColour.SetMode(0);
        }

        static Vector2 MvGreenPixel(Camera cam, TerrainColour.Live live, Vector3 target, float dry)
        {
            TerrainColour.SetMode(13);
            TerrainColour.Veils(false);
            var rt = new RenderTexture(MvW, MvH, 24);
            cam.targetTexture = rt;
            var near = cam.WorldToScreenPoint(target);
            cam.Render();
            var rays = new List<(int x, int y, Ray r)>();
            RenderTexture.active = rt;
            var tex = new Texture2D(MvW, MvH, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, MvW, MvH), 0, 0);
            RenderTexture.active = null;
            var px = tex.GetPixels32();
            for (int y = 8; y < MvH - 8; y += 6)
                for (int x = 8; x < MvW - 8; x += 6)
                    if (TerrainColour.Green(px[y * MvW + x])) rays.Add((x, y, cam.ScreenPointToRay(new Vector3(x, y, 0))));
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            TerrainColour.Veils(true);
            TerrainColour.SetMode(0);
            Vector2 best = new Vector2(near.x, near.y);
            float bd = float.MaxValue;
            foreach (var (x, y, r) in rays)
            {
                if (!TerrainColour.Hit(live, r, out var at) || at.y < dry) continue;
                float d = (at - target).sqrMagnitude;
                if (d < bd) { bd = d; best = new Vector2(x, y); }
            }
            return best;
        }

        static void MvShot(Camera cam, string dir, string name, int mode, List<TerrainColour.Row> extra, Vector2? marker = null)
        {
            RequirePinnedTime("capture " + name);
            GameStatus.ToolFrame = Time.frameCount;
            TerrainColour.SetMode(mode);
            var view = new RenderTexture(MvW, MvH, 24);
            cam.targetTexture = view;
            cam.Render();
            cam.targetTexture = null;
            var all = new RenderTexture(MvW + MvPanel, MvH, 0);
            Graphics.CopyTexture(view, 0, 0, 0, 0, MvW, MvH, all, 0, 0, 0, 0);
            var m = TerrainColour.Find(mode);
            var rows = new List<TerrainColour.Row> { new TerrainColour.Row("Window/Stabby/Terrain Colour"), new TerrainColour.Row("Debug mode: " + m.Group + " / " + m.Id + " " + m.Name), new TerrainColour.Row(m.Source), new TerrainColour.Row("") };
            rows.AddRange(extra);
            MvPanelDraw(all, rows, marker);
            if (dir != null)
            {
                RenderTexture.active = all;
                var tex = new Texture2D(all.width, all.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, all.width, all.height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            RenderTexture.active = null;
            Object.DestroyImmediate(view);
            Object.DestroyImmediate(all);
            TerrainColour.SetMode(0);
        }

        static Material mvFlat;

        static void MvPanelDraw(RenderTexture rt, List<TerrainColour.Row> rows, Vector2? marker)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            font.RequestCharactersInTexture(string.Concat(rows.Select(r => r.Text)) + "0123456789", MvFont);
            if (mvFlat == null) mvFlat = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
            RenderTexture.active = rt;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, rt.width, 0, rt.height);
            mvFlat.SetPass(0);
            GL.Begin(GL.QUADS);
            MvQuad(MvW, 0, rt.width, MvH, new Color(0.16f, 0.16f, 0.16f));
            float y = MvH - 8 - MvLine;
            foreach (var r in rows)
            {
                if (y < 0) break;
                if (r.Swatch.HasValue) MvQuad(MvW + 8, y, MvW + 20, y + 12, r.Swatch.Value);
                y -= MvLine;
            }
            if (marker.HasValue)
            {
                var p = marker.Value;
                MvQuad(p.x - 12, p.y - 1, p.x - 3, p.y + 1, Color.magenta);
                MvQuad(p.x + 3, p.y - 1, p.x + 12, p.y + 1, Color.magenta);
                MvQuad(p.x - 1, p.y - 12, p.x + 1, p.y - 3, Color.magenta);
                MvQuad(p.x - 1, p.y + 3, p.x + 1, p.y + 12, Color.magenta);
            }
            GL.End();
            font.material.SetPass(0);
            GL.Begin(GL.QUADS);
            GL.Color(new Color(0.9f, 0.9f, 0.9f));
            y = MvH - 8 - MvLine;
            foreach (var r in rows)
            {
                if (y < 0) break;
                float x = MvW + 26;
                foreach (var ch in r.Text)
                {
                    if (!font.GetCharacterInfo(ch, out var ci, MvFont)) continue;
                    if (x + ci.advance > rt.width - 4) break;
                    GL.TexCoord(ci.uvBottomLeft); GL.Vertex3(x + ci.minX, y + 2 + ci.minY, 0);
                    GL.TexCoord(ci.uvTopLeft); GL.Vertex3(x + ci.minX, y + 2 + ci.maxY, 0);
                    GL.TexCoord(ci.uvTopRight); GL.Vertex3(x + ci.maxX, y + 2 + ci.maxY, 0);
                    GL.TexCoord(ci.uvBottomRight); GL.Vertex3(x + ci.maxX, y + 2 + ci.minY, 0);
                    x += ci.advance;
                }
                y -= MvLine;
            }
            GL.End();
            GL.PopMatrix();
            RenderTexture.active = null;
        }

        static void MvQuad(float x0, float y0, float x1, float y1, Color c)
        {
            GL.Color(c);
            GL.Vertex3(x0, y0, 0);
            GL.Vertex3(x0, y1, 0);
            GL.Vertex3(x1, y1, 0);
            GL.Vertex3(x1, y0, 0);
        }
    }
}
