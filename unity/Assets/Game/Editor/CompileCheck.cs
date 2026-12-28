using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.Burst;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game.Editor
{
    static class CompileCheck
    {
        const double TimeoutSeconds = 600;
        static double start;
        static FieldInfo status;
        static MethodInfo done, compileKernel;

        public static void Run()
        {
            var asm = typeof(BurstCompiler).Assembly;
            status = asm.GetType("Unity.Burst.Editor.BurstLoader")?.GetField("EagerCompilationStatus", BindingFlags.Static | BindingFlags.NonPublic);
            done = typeof(BurstCompiler).GetMethod("IsCurrentCompilationDone", BindingFlags.Static | BindingFlags.NonPublic);
            compileKernel = typeof(ShaderUtil).GetMethod("CompileComputeShaderVariant", BindingFlags.Static | BindingFlags.NonPublic);
            if (status == null || done == null || compileKernel == null)
            {
                Debug.LogError("Stabby check: Burst eager-compile status or the compute kernel compile not found; Burst package or Unity changed");
                EditorApplication.Exit(2);
                return;
            }
            if ((TerrainViewSystem.CheckLevels() ?? TerrainViewSystem.CheckParts()) is string fault) Debug.LogError($"Stabby terrain error {fault}");
            CheckShaders();
            start = EditorApplication.timeSinceStartup;
            EditorApplication.update += Poll;
        }

        static void CheckShaders()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Shader t:ComputeShader", new[] { "Assets" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(ComputeShader)) { CheckKernels(path); continue; }
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (shader != null && ShaderUtil.ShaderHasError(shader)) Report(path, ShaderUtil.GetShaderMessages(shader));
            }
        }

        static void CheckKernels(string path)
        {
            var compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(path);
            int kernels = compute == null ? 0 : File.ReadLines(path).Count(l => l.StartsWith("#pragma kernel"));
            if (kernels == 0) Report(path, new ShaderMessage[0]);
            for (int k = 0; k < kernels; k++)
            {
                var info = (ShaderData.VariantCompileInfo)compileKernel.Invoke(null, new object[] { compute, k, new string[0], GraphicsDeviceType.Direct3D11, BuildTarget.StandaloneWindows64 });
                if (!info.Success) Report(path, info.Messages);
            }
        }

        static void Report(string path, ShaderMessage[] msgs)
        {
            var e = Array.Find(msgs, m => m.severity == ShaderCompilerMessageSeverity.Error);
            Debug.LogError($"Stabby shader error {path}: {(e.message == null ? "compile failed" : $"{e.file}({e.line}): {e.message}")}");
        }

        static void Poll()
        {
            double t = EditorApplication.timeSinceStartup - start;
            string s = status.GetValue(null).ToString();
            bool finished = s == "Completed" && (bool)done.Invoke(null, null);
            if (!finished && t < TimeoutSeconds) return;
            EditorApplication.update -= Poll;
            try { if (finished) ColumnCheck.Run(); }
            catch (Exception e) { Debug.LogError($"Stabby column error {e}"); }
            Debug.Log($"Stabby check: exit, Burst {s} after {t:F1} s");
            EditorApplication.Exit(finished ? 0 : 4);
        }
    }
}
