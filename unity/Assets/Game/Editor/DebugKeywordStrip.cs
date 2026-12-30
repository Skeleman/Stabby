using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game.Editor
{
    class DebugKeywordStrip : IPreprocessShaders
    {
        static readonly ShaderKeyword Debug = new ShaderKeyword("STABBY_TERRAIN_DEBUG"), Dots = new ShaderKeyword("DOTS_INSTANCING_ON");

        internal static readonly string[] Trials = Environment.GetEnvironmentVariable("STABBY_DEV") == "1" ? (Environment.GetEnvironmentVariable("STABBY_TRIALS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
        internal static readonly SortedDictionary<string, int> Kept = new SortedDictionary<string, int>(StringComparer.Ordinal);

        public int callbackOrder => 0;

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            var ground = shader.name == "Stabby/VertexLit";
            var trials = shader.keywordSpace.keywordNames.Where(k => k.StartsWith(Bench.TrialPrefix, StringComparison.Ordinal)).Select(k => (Name: k, Keyword: new ShaderKeyword(shader, k))).ToArray();
            for (var i = data.Count - 1; i >= 0; i--)
            {
                var on = data[i].shaderKeywordSet;
                if (on.IsEnabled(Debug) || ground && !on.IsEnabled(Dots) || trials.Any(t => on.IsEnabled(t.Keyword) && !Trials.Contains(t.Name))) data.RemoveAt(i);
                else foreach (var t in trials) if (on.IsEnabled(t.Keyword)) Kept[t.Name] = Kept.GetValueOrDefault(t.Name) + 1;
            }
        }
    }
}
