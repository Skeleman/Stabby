using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Stabby.Content;
using Stabby.Viewer;
using Stabby.World;

namespace Stabby.Game.Editor
{
    public sealed class CreatureEditorWindow : EditorWindow
    {
        JsonText doc;
        string saved;
        int selected;
        string error;
        CreatureLibrary lib;
        MaterialLibrary materials;
        List<string> biomeIds;
        string[] partIds = Array.Empty<string>(), materialIds = Array.Empty<string>();
        CreaturePreview preview;
        Vector2 listScroll, fieldScroll;
        readonly HashSet<string> open = new HashSet<string> { "slots", "materials" };
        Func<JsonText> pending;
        double walkStart;

        [MenuItem("Stabby/Creature Editor")]
        static void Open() => GetWindow<CreatureEditorWindow>("Creatures");

        void OnEnable()
        {
            preview = new CreaturePreview();
            Reload();
        }

        void OnDisable()
        {
            preview?.Dispose();
            preview = null;
        }

        void Reload()
        {
            biomeIds = new List<string>();
            foreach (var d in ContentFiles.Biomes()) biomeIds.Add(d.Id);
            materials = ContentFiles.Materials(ContentFiles.MaterialsPath);
            var ids = new List<string>();
            foreach (var m in materials.Materials) ids.Add(m.Id);
            materialIds = ids.ToArray();
            saved = File.ReadAllText(ContentFiles.CreaturesPath);
            doc = JsonText.Parse(saved, ContentFiles.CreaturesPath);
            selected = Mathf.Clamp(selected, 0, Math.Max(Bodies.Items.Count - 1, 0));
            Rebuild();
        }

        JsonNode Bodies => doc.Root["bodies"];
        JsonNode Body => Bodies.Items.Count > 0 ? Bodies.Items[selected] : null;
        string BodyId => Body?["id"]?.Value;

        void Rebuild()
        {
            var ids = new List<string>();
            foreach (var p in doc.Root["parts"].Items) ids.Add(p["id"]?.Value ?? "");
            partIds = ids.ToArray();
            try
            {
                lib = ContentLoader.ParseCreatures(doc.Text, biomeIds, ContentFiles.CreaturesPath, materials);
                error = null;
            }
            catch (Exception e)
            {
                error = e.Message;
                return;
            }
            preview.Show(lib, BodyId);
            if (preview.Error != null) error = preview.Error;
        }

        void Update()
        {
            if (preview == null || !preview.Walk) return;
            preview.Phase = (float)((EditorApplication.timeSinceStartup - walkStart) * 0.9 % 1.0);
            Repaint();
        }

        void OnGUI()
        {
            if (doc == null) return;
            pending = null;
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawList();
                using (new EditorGUILayout.VerticalScope())
                {
                    DrawToolbar();
                    DrawPreview();
                    if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
                    fieldScroll = EditorGUILayout.BeginScrollView(fieldScroll);
                    if (Body != null)
                    {
                        DrawMembers(Body, BodyId);
                        DrawParts();
                    }
                    EditorGUILayout.EndScrollView();
                }
            }
            if (pending != null)
            {
                doc = pending();
                pending = null;
                selected = Mathf.Clamp(selected, 0, Math.Max(Bodies.Items.Count - 1, 0));
                Rebuild();
                Repaint();
            }
        }

        void DrawList()
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(170)))
            {
                listScroll = EditorGUILayout.BeginScrollView(listScroll);
                var items = Bodies.Items;
                for (int i = 0; i < items.Count; i++)
                {
                    string id = items[i]["id"]?.Value ?? "?";
                    var style = i == selected ? EditorStyles.toolbarButton : EditorStyles.label;
                    if (GUILayout.Button(id, style) && i != selected)
                    {
                        selected = i;
                        Rebuild();
                    }
                }
                EditorGUILayout.EndScrollView();
                if (GUILayout.Button("Duplicate species") && Body != null)
                {
                    int at = selected;
                    string id = BodyId;
                    pending = () =>
                    {
                        var d = doc.Duplicate(Bodies, at);
                        var copy = d.Root["bodies"].Items[at + 1];
                        d = d.SetString(copy["id"], Unique(d, id + "-copy"));
                        selected = at + 1;
                        return d;
                    };
                }
            }
        }

        static string Unique(JsonText d, string id)
        {
            var used = new HashSet<string>();
            foreach (var b in d.Root["bodies"].Items) used.Add(b["id"]?.Value);
            string name = id;
            for (int k = 2; used.Contains(name); k++) name = id + k;
            return name;
        }

        void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                bool dirty = doc.Text != saved;
                using (new EditorGUI.DisabledScope(!dirty || error != null))
                    if (GUILayout.Button(dirty ? "Save *" : "Save", EditorStyles.toolbarButton, GUILayout.Width(60)))
                    {
                        File.WriteAllText(ContentFiles.CreaturesPath, doc.Text);
                        saved = doc.Text;
                    }
                using (new EditorGUI.DisabledScope(!dirty))
                    if (GUILayout.Button("Revert", EditorStyles.toolbarButton, GUILayout.Width(60))) Reload();
                GUILayout.Space(12);
                bool walk = GUILayout.Toggle(preview.Walk, "Walk", EditorStyles.toolbarButton, GUILayout.Width(50));
                if (walk != preview.Walk)
                {
                    preview.Walk = walk;
                    walkStart = EditorApplication.timeSinceStartup;
                    preview.Phase = 0;
                }
                GUILayout.Label("Seed", GUILayout.Width(32));
                int seed = EditorGUILayout.IntField((int)preview.Seed, EditorStyles.toolbarTextField, GUILayout.Width(50));
                if (seed != (int)preview.Seed && seed >= 0)
                {
                    preview.Seed = (ulong)seed;
                    Rebuild();
                }
                GUILayout.FlexibleSpace();
            }
        }

        void DrawPreview()
        {
            var r = GUILayoutUtility.GetRect(200, 340, GUILayout.ExpandWidth(true));
            var e = Event.current;
            if (r.Contains(e.mousePosition))
            {
                if (e.type == EventType.MouseDrag)
                {
                    preview.Yaw += e.delta.x * 0.5f;
                    preview.Pitch = Mathf.Clamp(preview.Pitch + e.delta.y * 0.5f, -80, 80);
                    e.Use();
                    Repaint();
                }
                else if (e.type == EventType.ScrollWheel)
                {
                    preview.Zoom = Mathf.Clamp(preview.Zoom * (1 - e.delta.y * 0.04f), 0.2f, 6);
                    e.Use();
                    Repaint();
                }
            }
            if (preview.Ready) preview.Draw(r);
            else EditorGUI.DrawRect(r, new Color(0.2f, 0.2f, 0.22f));
        }

        void DrawParts()
        {
            var used = new List<string>();
            var slots = Body["slots"];
            if (slots == null) return;
            foreach (var s in slots.Items)
            {
                string p = s["part"]?.Value;
                if (p != null && !used.Contains(p)) used.Add(p);
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Parts used (shared by every species that slots them)", EditorStyles.boldLabel);
            foreach (var id in used)
            {
                var parts = doc.Root["parts"].Items;
                for (int i = 0; i < parts.Count; i++)
                    if (parts[i]["id"]?.Value == id) DrawNode(parts[i], id, "part:" + id, doc.Root["parts"], i);
            }
        }

        void DrawMembers(JsonNode map, string path)
        {
            for (int i = 0; i < map.Items.Count; i++)
            {
                var m = map.Items[i];
                DrawNode(m, m.Key, path + "/" + m.Key, map, i);
            }
        }

        void DrawNode(JsonNode n, string label, string path, JsonNode parent, int index)
        {
            switch (n.Kind)
            {
                case JsonKind.Number:
                    {
                        float v = EditorGUILayout.FloatField(label, n.Number);
                        if (v != n.Number) Edit(t => t.SetNumber(Find(t, path), v));
                        break;
                    }
                case JsonKind.Bool:
                    {
                        bool v = EditorGUILayout.Toggle(label, n.Flag);
                        if (v != n.Flag) Edit(t => t.Replace(Find(t, path), v ? "true" : "false"));
                        break;
                    }
                case JsonKind.Text:
                    DrawText(n, label, path, parent);
                    break;
                case JsonKind.List:
                    if (IsVector(n)) DrawVector(n, label, path);
                    else DrawList(n, label, path);
                    break;
                case JsonKind.Map:
                    if (Fold(path, label))
                    {
                        EditorGUI.indentLevel++;
                        DrawMembers(n, path);
                        EditorGUI.indentLevel--;
                    }
                    break;
                default:
                    EditorGUILayout.LabelField(label, n.Raw);
                    break;
            }
        }

        void DrawText(JsonNode n, string label, string path, JsonNode parent)
        {
            string[] choices = null;
            if (label == "part" || label == "parent") choices = partIds;
            else if (parent.Key == "materials") choices = materialIds;
            if (choices != null)
            {
                int at = Array.IndexOf(choices, n.Value);
                var shown = at >= 0 ? choices : Prepend(n.Value, choices);
                int pick = EditorGUILayout.Popup(label, at >= 0 ? at : 0, shown);
                string v = shown[pick];
                if (v != n.Value) Edit(t => t.SetString(Find(t, path), v));
                return;
            }
            string s = EditorGUILayout.DelayedTextField(label, n.Value);
            if (s != n.Value) Edit(t => t.SetString(Find(t, path), s));
        }

        static string[] Prepend(string v, string[] rest)
        {
            var a = new string[rest.Length + 1];
            a[0] = v;
            Array.Copy(rest, 0, a, 1, rest.Length);
            return a;
        }

        static bool IsVector(JsonNode n)
        {
            if (n.Items.Count == 0 || n.Items.Count > 4) return false;
            foreach (var i in n.Items) if (i.Kind != JsonKind.Number) return false;
            return true;
        }

        void DrawVector(JsonNode n, string label, string path)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(label);
                int indent = EditorGUI.indentLevel;
                EditorGUI.indentLevel = 0;
                for (int i = 0; i < n.Items.Count; i++)
                {
                    int k = i;
                    float v = EditorGUILayout.FloatField(n.Items[i].Number, GUILayout.MinWidth(40));
                    if (v != n.Items[i].Number) Edit(t => t.SetNumber(Find(t, path).Items[k], v));
                }
                EditorGUI.indentLevel = indent;
            }
        }

        void DrawList(JsonNode n, string label, string path)
        {
            if (!Fold(path, label + " (" + n.Items.Count + ")")) return;
            EditorGUI.indentLevel++;
            for (int i = 0; i < n.Items.Count; i++)
            {
                var item = n.Items[i];
                string itemPath = path + "#" + i;
                string name = item.Kind == JsonKind.Map ? item["part"]?.Value ?? item["id"]?.Value ?? "#" + i : "#" + i;
                if (item.Kind == JsonKind.Map)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        bool expanded = Fold(itemPath, i + ": " + name);
                        int k = i;
                        if (GUILayout.Button("Dup", EditorStyles.miniButtonLeft, GUILayout.Width(40))) Edit(t => t.Duplicate(Find(t, path), k));
                        if (GUILayout.Button("Remove", EditorStyles.miniButtonRight, GUILayout.Width(56))) Edit(t => t.Remove(Find(t, path), k));
                        if (!expanded) continue;
                    }
                    EditorGUI.indentLevel++;
                    DrawMembers(item, itemPath);
                    EditorGUI.indentLevel--;
                }
                else DrawNode(item, name, itemPath, n, i);
            }
            EditorGUI.indentLevel--;
        }

        bool Fold(string path, string label)
        {
            string key = path.Substring(path.LastIndexOf('/') + 1);
            bool was = open.Contains(path) || open.Contains(key);
            bool now = EditorGUILayout.Foldout(was, label, true);
            if (now != was)
            {
                open.Remove(key);
                if (now) open.Add(path);
                else open.Remove(path);
            }
            return now;
        }

        void Edit(Func<JsonText, JsonText> f)
        {
            if (pending != null) return;
            var t = doc;
            pending = () => f(t);
        }

        JsonNode Find(JsonText t, string path)
        {
            JsonNode n;
            string rest;
            if (path.StartsWith("part:", StringComparison.Ordinal))
            {
                int slash = path.IndexOf('/');
                string id = slash < 0 ? path.Substring(5) : path.Substring(5, slash - 5);
                n = null;
                foreach (var p in t.Root["parts"].Items) if (p["id"]?.Value == id) n = p;
                rest = slash < 0 ? "" : path.Substring(slash);
            }
            else
            {
                n = t.Root["bodies"].Items[selected];
                rest = path.Substring(BodyId.Length);
            }
            foreach (var step in rest.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var bits = step.Split('#');
                n = n[bits[0]];
                for (int b = 1; b < bits.Length; b++) n = n.Items[int.Parse(bits[b], System.Globalization.CultureInfo.InvariantCulture)];
            }
            return n;
        }
    }
}
