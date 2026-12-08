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
        static string[] Keywords => (Environment.GetEnvironmentVariable("STABBY_KEYWORDS") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

        public static void Run()
        {
            var names = Environment.GetEnvironmentVariable("STABBY_SHADERS") ?? "Stabby/VertexLit";
            foreach (var name in names.Split(','))
            {
                var shader = Shader.Find(name);
                if (shader == null) { Debug.LogError("Shader not found " + name); continue; }
                var pass = ShaderUtil.GetShaderData(shader).GetSubshader(0).GetPass(0);
                var sw = Stopwatch.StartNew();
                var data = pass.CompileVariant(ShaderType.Fragment, Keywords, ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64);
                sw.Stop();
                Debug.Log("SHADERTIME " + name + " " + sw.Elapsed.TotalSeconds.ToString("F1") + "s ok=" + data.Success);
            }
            EditorApplication.Exit(0);
        }
    }
}
