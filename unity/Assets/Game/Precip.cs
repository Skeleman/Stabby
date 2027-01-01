using Stabby.World;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Stabby.Game
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(DayNightSystem))]
    public partial class PrecipSystem : SystemBase
    {
        static readonly int CoverId = Shader.PropertyToID("_StabbyCloudCover"), SheetCoverId = Shader.PropertyToID("_StabbySheetCover");
        static readonly int WeatherId = Shader.PropertyToID("_StabbyWeather"), RainId = Shader.PropertyToID("_StabbyRain"), SnowId = Shader.PropertyToID("_StabbySnow");
        static readonly int RainLookId = Shader.PropertyToID("_StabbyRainLook"), SnowLookId = Shader.PropertyToID("_StabbySnowLook"), RainShiftId = Shader.PropertyToID("_StabbyRainShift");
        static readonly int SnowShiftId = Shader.PropertyToID("_StabbySnowShift"), BoxId = Shader.PropertyToID("_StabbyPrecipBox");
        static readonly int WindId = Shader.PropertyToID("_StabbyWind"), GustId = Shader.PropertyToID("_StabbyGust");
        static readonly int RainColorId = Shader.PropertyToID("_StabbyRainColor"), SnowColorId = Shader.PropertyToID("_StabbySnowColor"), NightId = Shader.PropertyToID("_StabbyRainNight");
        public static float? PinnedPrecip, PinnedSnow, PinnedCover;
        public static float Cover, Precip, Snow, TemperatureC, WindDeg, WindStrength, WindGust, WindMs;
        public static int Drawn;
        Material material;
        WorldConfig config;
        Warmth warmth;

        protected override void OnCreate()
        {
            if (World.Name != GameSettings.ViewClient) { Enabled = false; return; }
            config = MapGen.Config(GameSettings.ActiveSeed);
            warmth = new Warmth(config);
        }

        protected override void OnDestroy()
        {
            if (material != null) Object.Destroy(material);
            Shader.SetGlobalVector(WeatherId, Vector4.zero);
            Shader.SetGlobalVector(CoverId, Vector4.zero);
            Shader.SetGlobalVector(SheetCoverId, Vector4.zero);
        }

        protected override void OnUpdate()
        {
            Drawn = 0;
            var sky = DayNightSystem.Loaded;
            var cam = Camera.main;
            if (sky == null || cam == null || !SystemAPI.TryGetSingleton(out Ground ground)) return;
            var w = sky.Weather;
            double clock = DayNightSystem.DrawnClock;
            w.At(ground.Blob.Value.Seed, clock, out Cover, out Precip);
            if (PinnedPrecip.HasValue) { Precip = PinnedPrecip.Value; Cover = math.max(Cover, math.lerp(Cover, w.CoverMax, Precip)); }
            if (PinnedCover.HasValue) Cover = PinnedCover.Value;
            Vector3 eye = cam.transform.position;
            TemperatureC = ClimateField.TemperatureAt(config, eye.y, warmth.At(eye.x, eye.z));
            Snow = PinnedSnow ?? w.SnowFraction(TemperatureC);
            Shader.SetGlobalVector(WeatherId, new Vector4(Cover, Precip, Snow, TemperatureC));
            var ci = sky.Layer(CloudDef.Cirrus);
            var st = sky.Layer(CloudDef.Stratus);
            Shader.SetGlobalVector(CoverId, new Vector4(sky.Cumulus.Cover(w, Cover), 0, 0, 0));
            Shader.SetGlobalVector(SheetCoverId, new Vector4(ci != null ? ci.Cover(w, Cover) : 0, ci != null ? ci.Density : 0, st != null ? st.Cover(w, Cover) : 0, st != null ? st.Density : 0));
            var lib = World.GetExistingSystemManaged<ObjectColumnsSystem>()?.Library;
            Vector3 gust = Vector3.zero;
            if (lib != null)
            {
                var wd = lib.Foliage.Wind;
                w.Wind(ground.Blob.Value.Seed, clock, wd, Cover, Precip, out WindDeg, out WindStrength, out WindGust, out WindMs);
                float a = WindDeg * Mathf.Deg2Rad, b = wd.DirectionDeg * Mathf.Deg2Rad;
                Shader.SetGlobalVector(WindId, new Vector4(Mathf.Cos(a), Mathf.Sin(a), WindStrength, wd.SwayHz));
                Shader.SetGlobalVector(GustId, new Vector4(1f / wd.GustScaleM, Mathf.Cos(b) * wd.GustSpeed, WindGust, Mathf.Sin(b) * wd.GustSpeed));
                gust = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * WindMs;
            }
            int count = (int)(math.lerp(w.Rain.Count, w.Snow.Count, Snow) * Precip);
            if (material == null)
            {
                var shader = Shader.Find("Stabby/Precip");
                if (shader == null) { GameStatus.Failure = "Stabby/Precip shader missing"; Enabled = false; return; }
                material = new Material(shader) { name = "Stabby precipitation" };
            }
            if (count <= 0) return;
            float ppm = Detail.PixelsPerMetreAt(cam.fieldOfView);
            float rainBox = 2 * Detail.Reach(math.sqrt(w.Rain.LengthM * w.Rain.WidthM), w.MinPx, ppm);
            float snowBox = 2 * Detail.Reach(math.sqrt(w.Snow.LengthM * w.Snow.WidthM), w.MinPx, ppm);
            var rainVel = gust + Vector3.down * w.Rain.FallMs;
            var snowVel = gust * 0.5f + Vector3.down * w.Snow.FallMs;
            Shader.SetGlobalVector(RainId, new Vector4(rainVel.x, rainVel.y, rainVel.z, rainBox));
            Shader.SetGlobalVector(SnowId, new Vector4(snowVel.x, snowVel.y, snowVel.z, snowBox));
            Shader.SetGlobalVector(RainShiftId, Shift(rainVel, rainBox, clock));
            Shader.SetGlobalVector(SnowShiftId, Shift(snowVel, snowBox, clock));
            Shader.SetGlobalVector(RainLookId, Look(w.Rain));
            Shader.SetGlobalVector(SnowLookId, Look(w.Snow));
            Shader.SetGlobalVector(BoxId, new Vector4(Snow, w.Snow.SwayM, w.MinPx, Mathf.Clamp01(DayNightSystem.Shown.Intensity)));
            Shader.SetGlobalColor(RainColorId, new Color(w.Rain.Color.R, w.Rain.Color.G, w.Rain.Color.B, w.Rain.Alpha).linear);
            Shader.SetGlobalVector(NightId, Night(sky, DayNightSystem.Shown));
            Shader.SetGlobalColor(SnowColorId, new Color(w.Snow.Color.R, w.Snow.Color.G, w.Snow.Color.B, w.Snow.Alpha).linear);
            var rp = new RenderParams(material)
            {
                worldBounds = new Bounds(eye, Vector3.one * math.max(rainBox, snowBox)),
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows = false,
                motionVectorMode = MotionVectorGenerationMode.ForceNoMotion,
            };
            Graphics.RenderPrimitives(rp, MeshTopology.Triangles, 6, count);
            Drawn = count;
        }

        static Vector4 Night(SkyDef sky, SkyState s)
        {
            float o = sky.Weather.Overcast(Cover, Precip), dark = Mathf.Clamp01((sky.MoonSwitchHeight - s.SunHeight) / sky.MoonFadeHeight);
            var moon = s.Moon ? new Color(s.Light.R, s.Light.G, s.Light.B).linear * (s.Intensity * Mathf.Lerp(1, sky.Weather.OvercastSun, o)) : Color.black;
            return new Vector4(moon.r, moon.g, moon.b, dark);
        }

        static Vector4 Look(PrecipLook p) => new Vector4(p.LengthM, p.WidthM, 0, 0);

        static Vector4 Shift(Vector3 vel, float box, double clock)
        {
            double x = vel.x * clock / box, y = vel.y * clock / box, z = vel.z * clock / box;
            return new Vector4((float)(x - System.Math.Floor(x)), (float)(y - System.Math.Floor(y)), (float)(z - System.Math.Floor(z)), 0);
        }
    }
}
