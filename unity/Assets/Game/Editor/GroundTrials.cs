using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static class GroundTrials
    {
        const string Ground = "Stabby/VertexLit", Prefix = "STABBY_TRIAL_";
        public static readonly string[] Names = { "lamps", "border", "shade" };

        public static string Set(string trial, bool on)
        {
            if (Array.IndexOf(Names, trial) < 0) return "no trial " + trial + "; one of " + string.Join(", ", Names);
            string word = Prefix + trial.ToUpperInvariant();
            bool rock = trial == "shade";
            int changed = 0, seen = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m.shader == null || m.shader.name != Ground) continue;
                seen++;
                bool want = on && !(rock && (m.IsKeywordEnabled("STABBY_TERRAIN_BARE") || m.IsKeywordEnabled("STABBY_TERRAIN_ROCKLESS")));
                if (m.IsKeywordEnabled(word) == want) continue;
                bool dirty = EditorUtility.IsDirty(m);
                if (want) m.EnableKeyword(word); else m.DisableKeyword(word);
                if (!dirty) EditorUtility.ClearDirty(m);
                changed++;
            }
            return $"{word} {(on ? "on" : "off")}: {changed} of {seen} ground materials changed; on now: {On()}";
        }

        public static string Only(string trial)
        {
            foreach (var name in Names) if (name != trial) Set(name, false);
            return string.IsNullOrEmpty(trial) ? "all trials off; on now: " + On() : Set(trial, true);
        }

        static string On()
        {
            var on = Names.Where(n => Resources.FindObjectsOfTypeAll<Material>().Any(m => m.shader != null && m.shader.name == Ground && m.IsKeywordEnabled(Prefix + n.ToUpperInvariant())));
            string all = string.Join(", ", on);
            return all == "" ? "none" : all;
        }
    }
}
