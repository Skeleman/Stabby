using System;
using System.Reflection;
using Unity.Burst;
using UnityEditor;
using UnityEngine;

namespace Stabby.Game.Editor
{
    static class CompileCheck
    {
        const double TimeoutSeconds = 600;
        static double start;
        static FieldInfo status;
        static MethodInfo done;

        public static void Run()
        {
            var asm = typeof(BurstCompiler).Assembly;
            status = asm.GetType("Unity.Burst.Editor.BurstLoader")?.GetField("EagerCompilationStatus", BindingFlags.Static | BindingFlags.NonPublic);
            done = typeof(BurstCompiler).GetMethod("IsCurrentCompilationDone", BindingFlags.Static | BindingFlags.NonPublic);
            if (status == null || done == null)
            {
                Debug.LogError("Stabby check: Burst eager-compile status not found; Burst package changed");
                EditorApplication.Exit(2);
                return;
            }
            start = EditorApplication.timeSinceStartup;
            EditorApplication.update += Poll;
        }

        static void Poll()
        {
            double t = EditorApplication.timeSinceStartup - start;
            string s = status.GetValue(null).ToString();
            bool finished = s == "Completed" && (bool)done.Invoke(null, null);
            if (!finished && t < TimeoutSeconds) return;
            EditorApplication.update -= Poll;
            Debug.Log($"Stabby check: exit, Burst {s} after {t:F1} s");
            EditorApplication.Exit(finished ? 0 : 4);
        }
    }
}
