using Stabby.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game
{
    public static class GraphicsSwitches
    {
        public static bool ShadowsOff { get; private set; }
        public static float ReportSeconds { get; private set; }
        public static float RenderScale => UniversalRenderPipeline.asset != null ? UniversalRenderPipeline.asset.renderScale : 1f;
        static float? renderScale;
        static int? shadowRes, vsync;
        static UpscalingFilterSelection? filter;
        static UniversalRendererData primed;
        static DepthPrimingMode priming;
        static bool hooked;
        public static bool ObjectsLast { get; private set; }
        public static string[] HiddenKinds { get; private set; } = System.Array.Empty<string>();

        public static string Arg(string name, string variable)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "-stabby-" + name) return args[i + 1];
            return System.Environment.GetEnvironmentVariable(variable);
        }

        public static bool Listed(string layer) => System.Array.IndexOf((Arg("off", "STABBY_OFF") ?? "").Split(','), layer) >= 0;

        public static void Apply(Stabby.World.QualityLevel level)
        {
            Restore();
            var asset = UniversalRenderPipeline.asset;
            float scale = level.RenderScale;
            if (float.TryParse(Arg("render-scale", "STABBY_RENDER_SCALE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0) scale = Mathf.Clamp(s, 0.25f, 2f);
            if (asset != null && scale != 1f)
            {
                renderScale = asset.renderScale;
                filter = asset.upscalingFilter;
                asset.renderScale = scale;
                asset.upscalingFilter = scale < 1f ? UpscalingFilterSelection.FSR : UpscalingFilterSelection.Auto;
            }
            if (asset != null && level.ShadowScale < 1f)
            {
                shadowRes = asset.mainLightShadowmapResolution;
                asset.mainLightShadowmapResolution = Mathf.Max(256, Mathf.ClosestPowerOfTwo((int)(shadowRes.Value * level.ShadowScale)));
            }
            if (int.TryParse(Arg("vsync", "STABBY_VSYNC"), out int sync) && sync >= 0 && sync <= 4)
            {
                vsync = QualitySettings.vSyncCount;
                QualitySettings.vSyncCount = sync;
            }
            ShadowsOff = Arg("shadows", "STABBY_SHADOWS") == "off";
            ReportSeconds = float.TryParse(Arg("report", "STABBY_REPORT"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var every) ? every : 0f;
            bool Off(string layer) => Listed(layer);
            if (Off("detail")) Shader.SetGlobalFloat("_StabbyDetailOff", 1);
            if (Off("relief")) Shader.SetGlobalFloat("_StabbyTmProbe", 2 | 4 | 32768);
            if (Off("foliage")) Shader.SetGlobalFloat("_StabbyFoliageOff", 1);
            if (Off("clouds")) Shader.SetGlobalFloat("_StabbyCloudsOff", 1);
            if (Off("water")) Shader.SetGlobalFloat("_StabbyWaterOff", 1);
            if (Off("strata")) Shader.SetGlobalFloat("_StabbyWallStrataOff", 1);
            if (Off("casttier")) ObjectInstances.CastTiers = false;
            if (Off("grass")) GrassViewSystem.Paused = true;
            if (Off("castreach")) ObjectInstances.CastReach = false;
            if (Off("objects")) ObjectInstances.Drawing = false;
            if (Off("priming") && asset != null)
                foreach (var data in asset.rendererDataList)
                    if (data is UniversalRendererData d && d.depthPrimingMode != DepthPrimingMode.Disabled)
                    {
                        (primed, priming) = (d, d.depthPrimingMode);
                        d.depthPrimingMode = DepthPrimingMode.Disabled;
                        Debug.Log($"Depth priming off, was {priming}");
                        break;
                    }
            ObjectsLast = Off("objectsfirst");
            HiddenKinds = (Arg("hide-kinds", "STABBY_HIDE_KINDS") ?? "").Split(',', System.StringSplitOptions.RemoveEmptyEntries);
            if (Arg("pass-times", "STABBY_PASS_TIMES") == "1") PassTimes.Begin();
            if (!hooked) { hooked = true; Application.quitting += Restore; }
            Debug.Log($"Display {Screen.width}x{Screen.height} {Screen.fullScreenMode} at {Screen.currentResolution.refreshRateRatio.value:F0} Hz, vsync {QualitySettings.vSyncCount}, quality {level.Id}, render scale {scale:F2}");
        }

        public static void Enforce(Light sun)
        {
            if (!ShadowsOff || sun == null || sun.shadows == LightShadows.None) return;
            sun.shadows = LightShadows.None;
            TerrainViewSystem.Casting = false;
        }

        static void Restore()
        {
            if (vsync != null) { QualitySettings.vSyncCount = vsync.Value; vsync = null; }
            if (primed != null) { primed.depthPrimingMode = priming; primed = null; }
            var asset = UniversalRenderPipeline.asset;
            if (asset == null) return;
            if (renderScale != null) { asset.renderScale = renderScale.Value; asset.upscalingFilter = filter.Value; renderScale = null; }
            if (shadowRes != null) { asset.mainLightShadowmapResolution = shadowRes.Value; shadowRes = null; }
        }
    }
}
