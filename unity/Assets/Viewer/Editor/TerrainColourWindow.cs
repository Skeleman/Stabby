using System.Collections.Generic;
using System.Linq;
using Stabby.Game;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Stabby.Viewer.Editor
{
    public sealed class TerrainColourWindow : EditorWindow
    {
        int mode;
        bool armed = true;
        Vector2 scroll;
        string status = "";
        List<TerrainColour.Row> rows = new List<TerrainColour.Row>();
        List<TerrainColour.Swatch> swatches;
        readonly Dictionary<string, Color> edits = new Dictionary<string, Color>();
        TerrainColour.Live live;
        bool showSwatches = true, onlyFlagged;

        [MenuItem("Window/Stabby/Terrain Colour")]
        public static void Open() => GetWindow<TerrainColourWindow>("Terrain Colour");

        void OnEnable()
        {
            SceneView.duringSceneGui += OnScene;
            EditorApplication.playModeStateChanged += OnPlayMode;
            mode = TerrainColour.Current;
        }

        void OnDisable()
        {
            SceneView.duringSceneGui -= OnScene;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            TerrainColour.SetMode(0);
            GameViewProbe.Remove();
        }

        void OnPlayMode(PlayModeStateChange s)
        {
            live = null;
            swatches = null;
            if (s == PlayModeStateChange.EnteredPlayMode && mode != 0) TerrainColour.SetMode(mode);
        }

        void Refresh()
        {
            live = TerrainColour.FindLive();
            var defs = live?.Defs ?? ContentFiles.Biomes();
            var lib = live?.Lib ?? ContentFiles.Materials(ContentFiles.MaterialsPath);
            swatches = TerrainColour.Swatches(defs, lib, ContentFiles.BiomesPath, ContentFiles.MaterialsPath);
        }

        void OnGUI()
        {
            if (swatches == null) Refresh();
            var names = TerrainColour.Modes.Select(m => m.Group + "/" + m.Id + " " + m.Name).ToArray();
            int idx = System.Array.FindIndex(TerrainColour.Modes, m => m.Id == mode);
            int next = EditorGUILayout.Popup("Debug mode", Mathf.Max(0, idx), names);
            if (TerrainColour.Modes[next].Id != mode || idx < 0)
            {
                mode = TerrainColour.Modes[next].Id;
                TerrainColour.SetMode(mode, live);
            }
            EditorGUILayout.LabelField(TerrainColour.Find(mode).Source, EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                GrassViewSystem.Paused = GUILayout.Toggle(GrassViewSystem.Paused, "Hide grass", "Button");
                armed = GUILayout.Toggle(armed, "Probe on click", "Button");
                if (GUILayout.Button("Reload JSON")) { swatches = null; status = TerrainColour.Recolour(live); }
            }
            if (Application.isPlaying) GameViewProbe.Ensure(this, armed);
            EditorGUILayout.LabelField("Scene view: click terrain. Game view (play): Alt+click.", EditorStyles.miniLabel);
            if (status.Length > 0) EditorGUILayout.HelpBox(status, MessageType.None);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (mode == 1) DrawLegend();
            if (rows.Count > 0)
            {
                EditorGUILayout.LabelField("Probe", EditorStyles.boldLabel);
                foreach (var r in rows) DrawRow(r);
            }
            showSwatches = EditorGUILayout.Foldout(showSwatches, "Biome swatches (" + swatches.Count + ")", true);
            if (showSwatches)
            {
                onlyFlagged = EditorGUILayout.ToggleLeft("Only flagged", onlyFlagged);
                string root = null;
                foreach (var s in swatches)
                {
                    if (onlyFlagged && s.Flags.Count == 0) continue;
                    if (s.Root != root) { root = s.Root; EditorGUILayout.LabelField(root, EditorStyles.boldLabel); }
                    DrawSwatch(s);
                }
            }
            EditorGUILayout.EndScrollView();
        }

        void DrawLegend()
        {
            var defs = live?.Defs ?? ContentFiles.Biomes();
            var leg = TerrainColour.Legend(defs);
            for (int k = 0; k < Mathf.Min(leg.Length, defs.Count + 2); k++)
                DrawRow(new TerrainColour.Row(k + " " + TerrainColour.SlotName(defs, k), new Color(leg[k].x, leg[k].y, leg[k].z)));
        }

        static void DrawRow(TerrainColour.Row r)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var rect = GUILayoutUtility.GetRect(14, 14, GUILayout.Width(14));
                if (r.Swatch.HasValue) EditorGUI.DrawRect(rect, r.Swatch.Value);
                EditorGUILayout.SelectableLabel(r.Text, EditorStyles.miniLabel, GUILayout.Height(14));
            }
        }

        void DrawSwatch(TerrainColour.Swatch s)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (s.Path == null)
                {
                    GUILayout.Space(64);
                    EditorGUILayout.LabelField(s.Label, EditorStyles.miniLabel);
                }
                else
                {
                    if (!edits.TryGetValue(s.Key, out var c)) c = TerrainColour.Srgb(s.Rgb);
                    var nc = EditorGUILayout.ColorField(GUIContent.none, c, false, false, false, GUILayout.Width(40));
                    if (nc != c) edits[s.Key] = nc;
                    bool dirty = edits.ContainsKey(s.Key) && TerrainColour.Pack(edits[s.Key]) != s.Rgb;
                    using (new EditorGUI.DisabledScope(!dirty))
                        if (GUILayout.Button("Write", GUILayout.Width(44)))
                        {
                            status = TerrainColour.Write(s, edits[s.Key], live) ? "wrote " + TerrainColour.Hex(TerrainColour.Pack(edits[s.Key])) + " to " + System.IO.Path.GetFileName(s.Path) + "; " + TerrainColour.Recolour(live) + " (BakeKey changes)" : "write failed";
                            edits.Remove(s.Key);
                            swatches = null;
                            GUIUtility.ExitGUI();
                        }
                    if (GUILayout.Button("Ping", GUILayout.Width(36))) TerrainColour.Ping(s);
                    EditorGUILayout.LabelField(TerrainColour.Hex(s.Rgb) + " " + s.Label, EditorStyles.miniLabel);
                }
            }
            if (s.Flags.Count > 0)
            {
                var old = GUI.color;
                GUI.color = new Color(1f, 0.75f, 0.4f);
                EditorGUILayout.LabelField("      ! " + string.Join("; ", s.Flags), EditorStyles.miniLabel);
                GUI.color = old;
            }
        }

        void OnScene(SceneView sv)
        {
            if (!armed) return;
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
            if (e.type != EventType.MouseDown || e.button != 0 || e.alt) return;
            var px = HandleUtility.GUIPointToScreenPixelCoordinate(e.mousePosition);
            var cam = sv.camera;
            e.Use();
            EditorApplication.delayCall += () => RunProbe(cam, px);
        }

        public void RunProbe(Camera cam, Vector2 px)
        {
            if (cam == null) return;
            rows = TerrainColour.Probe(cam, px);
            live = TerrainColour.FindLive();
            Repaint();
            Focus();
        }

        static class GameViewProbe
        {
            static TerrainColourWindow owner;
            static int frame = -1;

            public static void Ensure(TerrainColourWindow w, bool on)
            {
                if (!on) { Remove(); return; }
                if (owner == null) RenderPipelineManager.beginContextRendering += Poll;
                owner = w;
            }

            public static void Remove()
            {
                if (owner != null) RenderPipelineManager.beginContextRendering -= Poll;
                owner = null;
            }

            static void Poll(ScriptableRenderContext ctx, List<Camera> cams)
            {
                if (owner == null || frame == Time.frameCount || !Application.isPlaying) return;
                frame = Time.frameCount;
                var mouse = Mouse.current;
                var kb = Keyboard.current;
                if (mouse == null || kb == null || !mouse.leftButton.wasPressedThisFrame || !(kb.leftAltKey.isPressed || kb.rightAltKey.isPressed)) return;
                var cam = Camera.main;
                if (cam == null) return;
                Vector2 px = mouse.position.ReadValue();
                px -= cam.pixelRect.position;
                var w = owner;
                EditorApplication.delayCall += () => w.RunProbe(cam, px);
            }
        }
    }
}
