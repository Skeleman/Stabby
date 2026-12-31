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

        static string[] Off => (Arg("off", "STABBY_OFF") ?? "").Split(',');

        public static bool Listed(string layer) => System.Array.IndexOf(Off, layer) >= 0;

        static readonly System.Collections.Generic.Dictionary<string, string> ShaderLayers = new System.Collections.Generic.Dictionary<string, string>
        {
            ["strata"] = "_StabbyWallStrataOff", ["clouds"] = "_StabbyCloudsOff", ["impostors"] = "_StabbyImpostorOff", ["water"] = "_StabbyWaterOff", ["terrain"] = "_StabbyTerrainOff", ["detail"] = "_StabbyDetailOff",
            ["foliage"] = "_StabbyFoliageOff", ["wind"] = "_StabbyFoliageWindOff", ["limb"] = "_StabbyFoliageLimbOff", ["foliageshadow"] = "_StabbyFoliageShadowOff", ["shadowclip"] = "_StabbyFoliageShadowClipOff",
            ["bark"] = "_StabbyFoliageBarkOff", ["moss"] = "_StabbyFoliageMossOff", ["lichen"] = "_StabbyFoliageLichenOff", ["leafdetail"] = "_StabbyFoliageLeafDetailOff", ["leafcards"] = "_StabbyFoliageLeafOff",
        };

        public static bool Layer(string layer, bool off)
        {
            if (ShaderLayers.TryGetValue(layer, out string value))
            {
                Shader.SetGlobalFloat(value, off ? 1 : 0);
                return true;
            }
            switch (layer)
            {
                case "relief": Shader.SetGlobalFloat("_StabbyTmProbe", off ? 2 | 4 | 32768 : 0); return true;
                case "terrainflat": Shader.SetGlobalFloat("_StabbyTerrainOff", off ? 2 : 0); return true;
                case "grass": GrassViewSystem.Paused = off; return true;
                case "farlamps": FarLampTextures.Off = off; return true;
                case "deckfog": CloudMap.DeckFogOff = off; return true;
                case "smallshadow": DetailView.SmallShadowRadius = off ? 1f : 0f; return true;
                case "impearly": DetailView.ImpostorScale = off ? 2f : 1f; return true;
                case "objects": ObjectInstances.Drawing = !off; return true;
                case "castreach": ObjectInstances.CastReach = !off; return true;
                case "casttier": ObjectInstances.CastTiers = !off; return true;
                case "terraincast": TerrainViewSystem.Casting = !off; return true;
                case "priming": Prime(!off); return true;
                default: return false;
            }
        }

        static void Prime(bool on)
        {
            if (on)
            {
                if (primed != null) primed.depthPrimingMode = priming;
                primed = null;
                return;
            }
            var asset = UniversalRenderPipeline.asset;
            if (asset == null || primed != null) return;
            foreach (var data in asset.rendererDataList)
                if (data is UniversalRendererData d && d.depthPrimingMode != DepthPrimingMode.Disabled)
                {
                    (primed, priming) = (d, d.depthPrimingMode);
                    d.depthPrimingMode = DepthPrimingMode.Disabled;
                    Debug.Log($"Depth priming off, was {priming}");
                    return;
                }
        }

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
            foreach (string layer in Off) Layer(layer, true);
            ObjectsLast = Listed("objectsfirst");
            HiddenKinds = (Arg("hide-kinds", "STABBY_HIDE_KINDS") ?? "").Split(',', System.StringSplitOptions.RemoveEmptyEntries);
            if (Arg("pass-times", "STABBY_PASS_TIMES") == "1") PassTimes.Begin();
            GroundOnce.Mode = Arg("ground", "STABBY_GROUND") switch { "off" => GroundMode.Off, "all" => GroundMode.All, _ => GroundMode.Split };
            if (!hooked) { hooked = true; Application.quitting += Restore; }
            Debug.Log($"Display {Screen.width}x{Screen.height} {Screen.fullScreenMode} at {Screen.currentResolution.refreshRateRatio.value:F0} Hz, vsync {QualitySettings.vSyncCount}, quality {level.Id}, render scale {scale:F2}, ground {GroundOnce.Mode}");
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
            Prime(true);
            var asset = UniversalRenderPipeline.asset;
            if (asset == null) return;
            if (renderScale != null) { asset.renderScale = renderScale.Value; asset.upscalingFilter = filter.Value; renderScale = null; }
            if (shadowRes != null) { asset.mainLightShadowmapResolution = shadowRes.Value; shadowRes = null; }
        }
    }
}
