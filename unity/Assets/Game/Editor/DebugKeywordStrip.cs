using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game.Editor
{
    class DebugKeywordStrip : IPreprocessShaders
    {
        static readonly ShaderKeyword Debug = new ShaderKeyword("STABBY_TERRAIN_DEBUG");

        public int callbackOrder => 0;

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            for (var i = data.Count - 1; i >= 0; i--)
                if (data[i].shaderKeywordSet.IsEnabled(Debug)) data.RemoveAt(i);
        }
    }
}
