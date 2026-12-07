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
    public static partial class GameCapture
    {
        public static void CreatureEditorShots()
        {
            int code = 0;
            try
            {
                string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "out", "creature-editor"));
                Directory.CreateDirectory(dir);
                var biomes = new List<string>();
                foreach (var b in ContentFiles.Biomes()) biomes.Add(b.Id);
                var mats = ContentFiles.Materials(ContentFiles.MaterialsPath);
                var doc = JsonText.Parse(File.ReadAllText(ContentFiles.CreaturesPath), ContentFiles.CreaturesPath);
                using (var preview = new CreaturePreview())
                {
                    Shoot(preview, doc, biomes, mats, Path.Combine(dir, "before.png"));
                    JsonNode deer = null;
                    foreach (var b in doc.Root["bodies"].Items) if (b["id"]?.Value == "deer") deer = b;
                    doc = doc.SetNumber(deer["length"], 1.5f);
                    foreach (var b in doc.Root["bodies"].Items) if (b["id"]?.Value == "deer") deer = b;
                    doc = doc.SetString(deer["materials"]["base"], "agouti-fur");
                    Shoot(preview, doc, biomes, mats, Path.Combine(dir, "after.png"));
                    preview.Walk = true;
                    preview.Phase = 0.3f;
                    preview.Yaw = 210;
                    Shoot(preview, doc, biomes, mats, Path.Combine(dir, "walk.png"));
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        static void Shoot(CreaturePreview preview, JsonText doc, List<string> biomes, MaterialLibrary mats, string path)
        {
            var lib = ContentLoader.ParseCreatures(doc.Text, biomes, ContentFiles.CreaturesPath, mats);
            preview.Show(lib, "deer");
            if (preview.Error != null) throw new InvalidOperationException(preview.Error);
            var tex = preview.Capture(768, 512);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Debug.Log("creature editor shot " + path + " length " + preview.Def.Length);
        }
    }
}
