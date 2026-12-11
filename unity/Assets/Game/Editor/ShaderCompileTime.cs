using System;
using System.Diagnostics;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Stabby.Game.Editor
{
    static class ShaderCompileTime
    {
        public static void Run()
        {
            var names = Environment.GetEnvironmentVariable("STABBY_SHADERS") ?? "Stabby/VertexLit";
            var sets = (Environment.GetEnvironmentVariable("STABBY_KEYWORDS") ?? "").Split(';');
            var dump = Environment.GetEnvironmentVariable("STABBY_SHADER_DUMP");
            double.TryParse(Environment.GetEnvironmentVariable("STABBY_SHADER_BUDGET"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var budget);
            var failed = false;
            foreach (var name in names.Split(','))
            {
                var shader = Shader.Find(name);
                if (shader == null) { Debug.LogError("Shader not found " + name); failed = true; continue; }
                foreach (var m in typeof(ShaderUtil).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public))
                    if (m.Name == "GetVariantCount" && m.GetParameters().Length == 3) { var a = new object[] { shader, false, 0UL }; m.Invoke(null, a); Debug.Log("SHADERVARIANTS " + name + " " + a[2]); }
                var pass = ShaderUtil.GetShaderData(shader).GetSubshader(0).GetPass(0);
                foreach (var set in sets)
                {
                    var keywords = set.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    if (!string.IsNullOrEmpty(dump))
                    {
                        var pre = pass.PreprocessVariant(ShaderType.Fragment, keywords, ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64, true);
                        System.IO.File.WriteAllText(System.IO.Path.Combine(dump, name.Replace('/', '_') + ".hlsl"), pre.PreprocessedCode);
                    }
                    var sw = Stopwatch.StartNew();
                    var data = pass.CompileVariant(ShaderType.Fragment, keywords, ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64);
                    sw.Stop();
                    var bytes = Environment.GetEnvironmentVariable("STABBY_SHADER_BYTES");
                    if (!string.IsNullOrEmpty(bytes) && data.Success) System.IO.File.WriteAllBytes(System.IO.Path.Combine(bytes, name.Replace('/', '_') + ".dxbc"), data.ShaderData);
                    var s = sw.Elapsed.TotalSeconds;
                    var over = budget > 0 && s > budget;
                    failed |= !data.Success || over;
                    Debug.Log("SHADERTIME " + name + " pass=" + pass.Name + " stage=fragment keywords=" + (set.Length > 0 ? set : "-") + " " + s.ToString("F1") + "s ok=" + data.Success + (over ? " OVER " + budget + "s" : ""));
                }
            }
            EditorApplication.Exit(failed ? 1 : 0);
        }
    }
}
