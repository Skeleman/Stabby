using UnityEditor;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const double CompileSayS = 30;

        static double compileFrom = -1, compileSaid;
        static bool compileAsync, compiled;

        static bool StartBench => string.IsNullOrEmpty(only);

        static bool Compiling(Camera cam)
        {
            if (compiled) return false;
            double now = EditorApplication.timeSinceStartup;
            if (compileFrom < 0)
            {
                compileFrom = compileSaid = now;
                compileAsync = ShaderUtil.allowAsyncCompilation;
                ShaderUtil.allowAsyncCompilation = true;
            }
            if (!ShaderUtil.anythingCompiling) Shot(cam, null, "compile");
            if (ShaderUtil.anythingCompiling)
            {
                if (now - compileSaid >= CompileSayS)
                {
                    compileSaid = now;
                    Debug.Log($"GameCapture: shaders compiling for {now - compileFrom:F0} s");
                }
                return true;
            }
            compiled = true;
            ShaderUtil.allowAsyncCompilation = compileAsync;
            GameStatus.Lines["~startup shaders"] = $"shaders compiled in {EditorApplication.timeSinceStartup - compileFrom:F1} s before the first picture";
            return false;
        }
    }
}
