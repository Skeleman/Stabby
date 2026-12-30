using System.Globalization;
using System.Threading.Tasks;
using Stabby.Viewer;
using Stabby.World;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Stabby.Game
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(ShadowViewSystem))]
    public partial class DayNightSystem : SystemBase
    {
        public const float StepSeconds = 0.1f;
        public const string HourVariable = "STABBY_HOUR", PhaseVariable = "STABBY_MOON";
        const double FallbackTickRate = 60;
        const float ScrubHoursPerSecond = 2f;

        public static double Clock, DrawnClock;
        public static float? PinnedHour, PinnedPhase;
        public static Quaternion? LightOverride;
        public static float ShownHour = float.NaN;
        public static bool ShownPinned;
        public static SkyState Shown;
        public static SkyDef Loaded;

        static readonly int SkyId = Shader.PropertyToID("_StabbySky"), RoomDayId = Shader.PropertyToID("_StabbyRoomDay"), GroundId = Shader.PropertyToID("_StabbyGround"), ClockId = Shader.PropertyToID("_StabbyClock");
        static readonly int ZenithId = Shader.PropertyToID("_StabbyZenith"), HorizonId = Shader.PropertyToID("_StabbyHorizon"), GlowId = Shader.PropertyToID("_StabbyGlow");
        static readonly int SunDirId = Shader.PropertyToID("_StabbySunDir"), SunTintId = Shader.PropertyToID("_StabbySunTint");
        static readonly int MoonDirId = Shader.PropertyToID("_StabbyMoonDir"), MoonTintId = Shader.PropertyToID("_StabbyMoonTint"), StarsId = Shader.PropertyToID("_StabbyStars");
        static readonly int CloudShapeId = Shader.PropertyToID("_StabbyCloudShape"), CloudDriftId = Shader.PropertyToID("_StabbyCloudDrift"), TimePinId = Shader.PropertyToID("_StabbyTimePin");
        static readonly int CloudLightId = Shader.PropertyToID("_StabbyCloudLight"), CloudLightDirId = Shader.PropertyToID("_StabbyCloudLightDir");
        static readonly int SheetShapeId = Shader.PropertyToID("_StabbySheetShape"), SheetDriftId = Shader.PropertyToID("_StabbySheetDrift");
        static readonly int CirrusVeilId = Shader.PropertyToID("_StabbyCirrusVeil");
        static readonly Vector4[] sheetShape = new Vector4[2], sheetDrift = new Vector4[2];

        Task<SkyDef> load;
        SkyDef sky;
        Light light;
        Material skyMaterial;
        float stepAt = float.MinValue;
        bool linePinnedHour, linePinnedPhase;

        protected override void OnCreate()
        {
            if (World.Name != GameSettings.ViewClient) { Enabled = false; return; }
            LightOverride = null;
            ShownHour = float.NaN;
            ShownPinned = false;
            string pin = System.Environment.GetEnvironmentVariable(HourVariable);
            PinnedHour = float.TryParse(pin, NumberStyles.Float, CultureInfo.InvariantCulture, out float h) ? h : (float?)null;
            string moon = System.Environment.GetEnvironmentVariable(PhaseVariable);
            PinnedPhase = float.TryParse(moon, NumberStyles.Float, CultureInfo.InvariantCulture, out float p) ? p : (float?)null;
            load = Workers.Run("sky file", ContentFiles.Sky);
        }

        protected override void OnUpdate()
        {
            Clock = SharedClock();
            SurfaceBake.Tick();
            Shader.SetGlobalFloat(ClockId, (float)(Clock % 3600.0));
            if (sky == null)
            {
                if (load == null || !load.IsCompleted) return;
                if (load.IsFaulted) { GameStatus.Failure = load.Exception.ToString(); load = null; Enabled = false; return; }
                sky = load.Result;
                Loaded = sky;
                load = null;
                var shader = Shader.Find("Stabby/Sky");
                if (shader != null) { skyMaterial = new Material(shader) { hideFlags = HideFlags.DontSave }; RenderSettings.skybox = skyMaterial; CloudMap.Enable(); CloudHalf.Enable(); }
            }
            Scrub();
            var pin = Shader.GetGlobalVector(TimePinId);
            double at = pin.x > 0 ? pin.y : Clock;
            DrawnClock = at;
            sky.Cumulus.Drift(at, out float cx, out float cz, out float chx, out float chz);
            Shader.SetGlobalVector(CloudDriftId, new Vector4(cx, cz, chx, chz));
            for (int k = 0; k < sheetDrift.Length; k++)
            {
                var sheet = sky.Layer(CloudDef.Sheets[k]);
                float along = 0, churn = 0;
                if (sheet != null) sheet.Stream(at, out along, out churn);
                sheetDrift[k] = new Vector4(along, churn, sheet != null ? sheet.FogBandM : 0, 0);
            }
            Shader.SetGlobalVectorArray(SheetDriftId, sheetDrift);
            if (SystemAPI.TryGetSingleton<Ground>(out var ground)) CloudMap.SetGround(ground);
            if (light == null)
            {
                light = RenderSettings.sun != null ? RenderSettings.sun : System.Array.Find(Object.FindObjectsByType<Light>(), l => l.type == LightType.Directional);
                if (light == null) return;
            }
            float now = UnityEngine.Time.time;
            if (now - stepAt < StepSeconds) return;
            stepAt = math.floor(now / StepSeconds) * StepSeconds;
            float hour = PinnedHour.HasValue ? Wrap(PinnedHour.Value) : sky.Hour(Clock);
            float phase = PinnedPhase.HasValue ? PinnedPhase.Value - math.floor(PinnedPhase.Value) : sky.Phase(Clock);
            Apply(sky.At(hour, phase));
            ShownPinned = PinnedHour.HasValue && PinnedPhase.HasValue;
        }

        double SharedClock()
        {
            if (!SystemAPI.TryGetSingleton(out NetworkTime time) || !time.ServerTick.IsValid) return UnityEngine.Time.timeAsDouble;
            double rate = SystemAPI.TryGetSingleton(out ClientServerTickRate tr) && tr.SimulationTickRate > 0 ? tr.SimulationTickRate : FallbackTickRate;
            return (time.ServerTick.TickIndexForValidTick + (double)time.ServerTickFraction) / rate;
        }

        Quaternion Facing(SkyState s)
        {
            var path = s.Moon ? sky.Moon : sky.Sun;
            SkyDef.Toward(path, 12 - path.HourOffset, out float nx, out float ny, out float nz);
            SkyDef.Toward(path, 18 - path.HourOffset, out float wx, out float wy, out float wz);
            return Quaternion.LookRotation(new Vector3(s.DirX, s.DirY, s.DirZ), Vector3.Cross(new Vector3(nx, ny, nz), new Vector3(wx, wy, wz)));
        }

        void Apply(SkyState s)
        {
            light.transform.rotation = LightOverride ?? Facing(s);
            light.color = new Color(s.Light.R, s.Light.G, s.Light.B);
            var w = sky.Weather;
            float o = w.Overcast(PrecipSystem.Cover, PrecipSystem.Precip);
            float sunScale = Mathf.Lerp(1, w.OvercastSun, o), skyScale = Mathf.Lerp(1, w.OvercastSky, o);
            light.intensity = s.Intensity * sunScale;
            var skyColor = Grey(s.Sky, o, skyScale);
            var cam = Camera.main;
            if (cam != null)
            {
                cam.backgroundColor = skyColor;
                if (skyMaterial != null && cam.clearFlags != CameraClearFlags.Skybox) cam.clearFlags = CameraClearFlags.Skybox;
            }
            if (skyMaterial != null && RenderSettings.skybox != skyMaterial) RenderSettings.skybox = skyMaterial;
            RenderSettings.fogColor = skyColor;
            Shader.SetGlobalColor(HorizonId, new Color(skyColor.r, skyColor.g, skyColor.b, skyMaterial != null ? 1 : 0).linear);
            Shader.SetGlobalColor(ZenithId, Grey(s.Zenith, o, skyScale).linear);
            Shader.SetGlobalColor(GlowId, (new Color(s.Glow.R, s.Glow.G, s.Glow.B) * sunScale).linear);
            Shader.SetGlobalVector(SunDirId, new Vector4(s.SunX, s.SunY, s.SunZ, 0));
            Shader.SetGlobalColor(SunTintId, s.Moon ? Color.black : (new Color(s.Light.R, s.Light.G, s.Light.B) * sunScale).linear);
            Shader.SetGlobalVector(MoonDirId, new Vector4(s.MoonX, s.MoonY, s.MoonZ, s.MoonGlow));
            Shader.SetGlobalColor(MoonTintId, new Color(sky.MoonColor.R, sky.MoonColor.G, sky.MoonColor.B).linear);
            Shader.SetGlobalFloat(StarsId, s.Stars);
            Shader.SetGlobalColor(SkyId, Grey(s.AmbientSky, o, skyScale).linear);
            Shader.SetGlobalColor(GroundId, (new Color(s.AmbientGround.R, s.AmbientGround.G, s.AmbientGround.B) * skyScale).linear);
            var c = sky.Cumulus;
            var lit = new Color(s.Light.R, s.Light.G, s.Light.B).linear * s.Intensity * sunScale;
            Shader.SetGlobalVector(RoomDayId, s.Moon ? Vector4.zero : (Vector4)(0.8f * skyColor.linear + 0.48f * lit) * Mathf.SmoothStep(0, 1, s.SunHeight / 0.25f));
            Shader.SetGlobalVector(CloudShapeId, new Vector4(c.HeightM, c.ThicknessM, 1f / c.ScaleM, 0));
            Shader.SetGlobalVector(CloudLightId, new Vector4(lit.r, lit.g, lit.b, c.Density));
            for (int k = 0; k < sheetShape.Length; k++)
            {
                var sh = sky.Layer(CloudDef.Sheets[k]);
                float wind = sh != null ? sh.WindDirDeg * Mathf.Deg2Rad : 0;
                sheetShape[k] = sh != null ? new Vector4(sh.HeightM, 1f / sh.ScaleM, math.sin(wind), math.cos(wind)) : Vector4.zero;
            }
            Shader.SetGlobalVectorArray(SheetShapeId, sheetShape);
            var ci = sky.Layer(CloudDef.Cirrus);
            Shader.SetGlobalVector(CirrusVeilId, ci != null && ci.VeilScaleM > 0 ? new Vector4(ci.ScaleM / ci.VeilScaleM, ci.VeilFloor, 0, 0) : new Vector4(1, 0, 0, 0));
            Shader.SetGlobalVector(CloudLightDirId, s.Moon ? new Vector4(s.MoonX, s.MoonY, s.MoonZ, 0) : new Vector4(s.SunX, s.SunY, s.SunZ, 0));
            Shown = s;
            ShownHour = s.Hour;
            (linePinnedHour, linePinnedPhase) = (PinnedHour.HasValue, PinnedPhase.HasValue);
            if (!GameStatus.Live.ContainsKey("sky")) GameStatus.Live["sky"] = Status;
        }

        string Status()
        {
            var s = Shown;
            return $"sky hour {s.Hour:F2}{(linePinnedHour ? " pinned" : "")}, moon phase {s.Phase:F2} lit {s.Illumination:F2}{(linePinnedPhase ? " pinned" : "")}, {(s.Moon ? "moon" : "sun")} {s.Intensity:F2}, sun height {s.SunHeight:F2}";
        }

        protected override void OnDestroy()
        {
            if (sky != null && GameStatus.Live.Remove("sky")) GameStatus.Lines["sky"] = Status();
            if (Loaded == sky) Loaded = null;
            CloudMap.Disable();
            CloudHalf.Disable();
            SurfaceBake.Teardown();
        }

        void Scrub()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (DebugKeys.HourPin.Down(kb)) { PinnedHour = PinnedHour.HasValue ? (float?)null : sky.Hour(Clock); stepAt = float.MinValue; }
            if (DebugKeys.Noon.Down(kb)) { PinnedHour = 12f; stepAt = float.MinValue; }
            float dir = (DebugKeys.HourFwd.Held(kb) ? 1 : 0) - (DebugKeys.HourBack.Held(kb) ? 1 : 0);
            if (dir == 0) return;
            PinnedHour = Wrap((PinnedHour ?? sky.Hour(Clock)) + dir * ScrubHoursPerSecond * UnityEngine.Time.unscaledDeltaTime);
        }

        static Color Grey(Rgb c, float overcast, float scale)
        {
            var v = new Color(c.R, c.G, c.B);
            return Color.Lerp(v, Color.white * v.grayscale, overcast * 0.7f) * scale;
        }

        static float Wrap(float h) => h - math.floor(h / 24f) * 24f;
    }
}
