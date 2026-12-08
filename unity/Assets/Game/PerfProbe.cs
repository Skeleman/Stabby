#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

namespace Stabby.Game
{
    public sealed class PerfProbe : MonoBehaviour
    {
        public const string VsyncVariable = "STABBY_VSYNC";
        System.DateTime start;
        bool first, built, ready;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Application.isEditor) return;
            if (System.Environment.GetEnvironmentVariable(VsyncVariable) == "0")
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }
            var go = new GameObject(nameof(PerfProbe)) { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            var probe = go.AddComponent<PerfProbe>();
            probe.start = System.Diagnostics.Process.GetCurrentProcess().StartTime;
            Debug.Log($"[PerfProbe] scene loaded {probe.Since():F2} s, vsync {QualitySettings.vSyncCount}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {Screen.width}x{Screen.height}");
        }

        double Since() => (System.DateTime.Now - start).TotalSeconds;

        void Update()
        {
            if (!first) { first = true; Debug.Log($"[PerfProbe] first frame {Since():F2} s"); }
            if (!built && GameStatus.TerrainBuilt) { built = true; Debug.Log($"[PerfProbe] terrain built {Since():F2} s"); }
            if (!ready && GameStatus.WorldReady) { ready = true; Debug.Log($"[PerfProbe] playable {Since():F2} s, terrain behind {GameStatus.TerrainBehind}"); enabled = false; }
        }
    }
}
#endif
