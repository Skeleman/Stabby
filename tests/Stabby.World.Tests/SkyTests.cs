using System.Text.Json;
using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Sky")]
public class SkyTests
{
    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly SkyDef Sky = ContentLoader.LoadSky(Root);

    [Fact]
    public void SkyContentMatchesSchema()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "schemas", "sky.schema.json")));
        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "sky.json")));
        void Same(JsonElement s, JsonElement d)
        {
            var names = d.EnumerateObject().Select(p => p.Name).ToList();
            Assert.Empty(s.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).Except(names));
            Assert.Empty(names.Except(s.GetProperty("properties").EnumerateObject().Select(p => p.Name)));
        }
        var top = schema.RootElement;
        Same(top, data.RootElement);
        Assert.Equal(ContentLoader.SkySchemaVersion, top.GetProperty("properties").GetProperty("schemaVersion").GetProperty("const").GetInt32());
        var orbit = top.GetProperty("$defs").GetProperty("orbit");
        Same(orbit, data.RootElement.GetProperty("sun"));
        Same(orbit, data.RootElement.GetProperty("moon"));
        var stop = top.GetProperty("properties").GetProperty("stops").GetProperty("items");
        foreach (var s in data.RootElement.GetProperty("stops").EnumerateArray()) Same(stop, s);
        var layer = top.GetProperty("properties").GetProperty("clouds").GetProperty("items");
        foreach (var c in data.RootElement.GetProperty("clouds").EnumerateArray()) Same(layer, c);
        Assert.Equal(data.RootElement.GetProperty("clouds").GetArrayLength(), Sky.Clouds.Count);
        Assert.NotNull(Sky.Cumulus);
        Assert.NotNull(Sky.Layer(CloudDef.Cirrus));
        Assert.NotNull(Sky.Layer(CloudDef.Stratus));
        var weather = data.RootElement.GetProperty("weather");
        Assert.Equal(weather.GetProperty("overcastSun").GetSingle(), Sky.Weather.OvercastSun);
        Same(top.GetProperty("properties").GetProperty("weather"), weather);
        Same(top.GetProperty("$defs").GetProperty("precip"), weather.GetProperty("rain"));
        Same(top.GetProperty("$defs").GetProperty("precip"), weather.GetProperty("snow"));
        Assert.Equal(weather.GetProperty("rain").GetProperty("count").GetInt32(), Sky.Weather.Rain.Count);
        Assert.Equal(data.RootElement.GetProperty("stops").GetArrayLength(), Sky.Stops.Count);
    }

    [Fact]
    public void MiddayMatchesTheFixedSun()
    {
        var s = Sky.At(12);
        double e = 38 * Math.PI / 180, y = 140 * Math.PI / 180;
        Assert.False(s.Moon);
        Assert.Equal(Math.Sin(y) * Math.Cos(e), s.DirX, 4);
        Assert.Equal(-Math.Sin(e), s.DirY, 4);
        Assert.Equal(Math.Cos(y) * Math.Cos(e), s.DirZ, 4);
        Assert.Equal(0.8f, s.Intensity, 5);
        Assert.Equal(0.62f, s.Sky.R, 5);
        Assert.Equal(0.62f * 0.45f, s.AmbientSky.R, 5);
        Assert.Equal(0.88f, s.Light.B, 5);
        SkyDef.Toward(Sky.Sun, 12 - Sky.Sun.HourOffset, out float x, out float up, out float z);
        string F(float v) => v.ToString("F5", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains($"float3 NoonSun = float3({F(x)}, {F(up)}, {F(z)});", File.ReadAllText(Path.Combine(Root, "..", "unity", "Assets", "Viewer", "Shaders", "Common.hlsl")));
    }

    [Fact]
    public void NightHandsTheLightToTheMoon()
    {
        var night = Sky.At(0);
        Assert.True(night.Moon);
        Assert.True(night.SunHeight < Sky.MoonSwitchHeight);
        Assert.True(night.MoonHeight > 0);
        Assert.True(night.DirY < 0);
        Assert.True(night.Intensity > 0 && night.Intensity < Sky.At(12).Intensity);
        Assert.True(night.Sky.R + night.Sky.G + night.Sky.B < 0.3f);
        for (float h = 0; h < 24; h += 0.05f)
        {
            var s = Sky.At(h);
            Assert.True(s.Intensity >= 0);
            Assert.True(s.Moon == s.SunHeight <= Sky.MoonSwitchHeight);
        }
    }

    [Fact]
    public void LightFadesThroughTheSwitch()
    {
        float prev = Sky.At(16).Intensity;
        for (float h = 16.01f; h < 21; h += 0.01f)
        {
            var s = Sky.At(h);
            Assert.True(Math.Abs(s.Intensity - prev) < 0.02f, $"jump at {h}: {prev} -> {s.Intensity}");
            prev = s.Intensity;
        }
    }

    [Fact]
    public void HourFollowsTheClock()
    {
        Assert.Equal(Sky.StartHour, Sky.Hour(0), 4);
        Assert.Equal((Sky.StartHour + 6) % 24, Sky.Hour(Sky.DayLengthS / 4), 3);
        Assert.Equal(Sky.StartHour, Sky.Hour(Sky.DayLengthS * 3), 3);
        Assert.InRange(Sky.Hour(-1), 0, 24);
    }

    [Fact]
    public void IlluminationFollowsThePhase()
    {
        Assert.Equal(0f, SkyDef.Illumination(0), 5);
        Assert.Equal(0.5f, SkyDef.Illumination(0.25f), 5);
        Assert.Equal(1f, SkyDef.Illumination(SkyDef.FullMoon), 5);
        Assert.Equal(0.5f, SkyDef.Illumination(0.75f), 5);
        float prev = -1;
        for (float p = 0; p <= SkyDef.FullMoon; p += 0.01f)
        {
            float i = SkyDef.Illumination(p);
            Assert.True(i >= prev - 1e-6f);
            Assert.Equal(i, SkyDef.Illumination(1 - p), 5);
            prev = i;
        }
        Assert.Equal(Sky.MoonStartPhase, Sky.Phase(0), 5);
        Assert.Equal(Sky.MoonStartPhase, Sky.Phase(Sky.DayLengthS * Sky.MoonCycleDays), 4);
        Assert.InRange(Sky.Phase(-1), 0, 1);
        Assert.True(Sky.MoonCycleDays >= 4);
    }

    [Fact]
    public void FullMoonIsTheDefaultNight()
    {
        var full = Sky.At(0, SkyDef.FullMoon);
        var plain = Sky.At(0);
        Assert.Equal(plain.Intensity, full.Intensity, 6);
        Assert.Equal(plain.AmbientSky.B, full.AmbientSky.B, 6);
        Assert.Equal(1f, full.Illumination, 5);
    }

    static float OnLevelGround(float hour, float phase)
    {
        var s = Sky.At(hour, phase);
        float Bright(Rgb c) => 0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B;
        return Bright(s.AmbientSky) + Bright(s.Light) * s.Intensity * Math.Max(0, -s.DirY);
    }

    [Fact]
    public void DuskNeverDipsBelowTheNightThatFollows()
    {
        foreach (float phase in new[] { 0f, 0.25f, SkyDef.FullMoon })
        {
            float midnight = OnLevelGround(24, phase);
            for (float h = 17; h < 24; h += 0.1f)
                Assert.True(OnLevelGround(h, phase) > 0.9f * midnight, $"hour {h:F1} phase {phase}: {OnLevelGround(h, phase):F3} under midnight {midnight:F3}");
        }
        Assert.True(OnLevelGround(19, 0) > 0.2f * OnLevelGround(18, 0));
    }

    [Fact]
    public void NewMoonNightsAreTheDarkest()
    {
        var full = Sky.At(0, SkyDef.FullMoon);
        var dark = Sky.At(0, 0);
        Assert.Equal(full.Intensity * Sky.NewMoonLight, dark.Intensity, 5);
        Assert.True(dark.Intensity < 0.01f);
        Assert.True(dark.AmbientSky.R + dark.AmbientSky.G + dark.AmbientSky.B < 0.09f);
        Assert.True(dark.Sky.R + dark.Sky.G + dark.Sky.B < 0.09f);
        Assert.True(dark.Sky.B > 0);
        Assert.True(full.Intensity > 5 * dark.Intensity);
        var noon = Sky.At(12, 0);
        Assert.Equal(Sky.At(12).Intensity, noon.Intensity, 6);
        Assert.Equal(Sky.At(12).Sky.R, noon.Sky.R, 6);
        for (float h = 0; h < 24; h += 0.05f)
            Assert.True(Sky.At(h, 0).Intensity <= Sky.At(h, SkyDef.FullMoon).Intensity + 1e-6f);
    }

    [Fact]
    public void NightSkyStaysDarkAndDuskGlowsTowardTheSun()
    {
        var full = Sky.At(0, SkyDef.FullMoon);
        var dark = Sky.At(0, 0);
        Assert.True(dark.Zenith.R + dark.Zenith.G + dark.Zenith.B < 0.04f);
        Assert.Equal(0f, dark.MoonGlow, 6);
        Assert.True(full.MoonGlow > 0 && full.MoonGlow <= Sky.MoonGlow);
        Assert.True(full.Stars < dark.Stars && dark.Stars <= Sky.StarBrightness);
        Assert.True(full.Zenith.B < full.Sky.B);
        Assert.Equal(0f, Sky.At(12).Stars, 6);
        Assert.Equal(0f, Sky.At(12).MoonGlow, 6);
        Assert.Equal(-full.MoonX, full.DirX, 5);
        Assert.Equal(-Sky.At(12).SunY, Sky.At(12).DirY, 5);
        var dusk = Sky.At(18.15f);
        Assert.True(dusk.Glow.R > dusk.Glow.B && dusk.Glow.R > Sky.At(12).Glow.R);
    }

    [Theory]
    [InlineData("\"stops\": []")]
    [InlineData("\"stops\": [{\"sunHeight\": 0.5, \"sky\": [1,1,1], \"ambientSky\": [1,1,1], \"ambientGround\": [1,1,1], \"sun\": [1,1,1], \"sunIntensity\": 1}, {\"sunHeight\": 0.6, \"sky\": [1,1,1], \"ambientSky\": [1,1,1], \"ambientGround\": [1,1,1], \"sun\": [1,1,1], \"sunIntensity\": 0}]")]
    [InlineData("\"stops\": [{\"sunHeight\": 0.5, \"sky\": [1,1], \"ambientSky\": [1,1,1], \"ambientGround\": [1,1,1], \"sun\": [1,1,1], \"sunIntensity\": 1}, {\"sunHeight\": -0.6, \"sky\": [1,1,1], \"ambientSky\": [1,1,1], \"ambientGround\": [1,1,1], \"sun\": [1,1,1], \"sunIntensity\": 0}]")]
    [InlineData("\"stops\": [{\"sunHeight\": 0.5, \"sky\": [1,1,1], \"ambientSky\": [1,1,1], \"ambientGround\": [1,1,1], \"sun\": [1,1,1], \"sunIntensity\": 1}, {\"sunHeight\": -0.6, \"sky\": [1,1,1], \"ambientSky\": [1,1,1], \"ambientGround\": [1,1,1], \"sun\": [1,1,1], \"sunIntensity\": 1}]")]
    [InlineData("\"clouds\": [" + Cumulus + ", \"density\": 9}], " + GoodStops)]
    [InlineData("\"clouds\": [" + Cumulus + ", \"density\": 1}, " + Cirrus + ", \"density\": 1, \"heightM\": 2000}], " + GoodStops)]
    [InlineData("\"clouds\": [" + Cumulus + ", \"density\": 1}, " + Cumulus + ", \"density\": 1}], " + GoodStops)]
    [InlineData("\"clouds\": [" + Cumulus + ", \"density\": 1}, " + HighStratus + "}], " + GoodStops)]
    [InlineData("\"clouds\": [" + Cirrus + ", \"density\": 1, \"heightM\": 9000}], " + GoodStops)]
    [InlineData("\"clouds\": [" + Cumulus + ", \"density\": 1, \"fogBandM\": 100}], " + GoodStops)]
    [InlineData("\"clouds\": [" + Cumulus + ", \"density\": 1}, " + Stratus + ", \"fogBandM\": 900}], " + GoodStops)]
    [InlineData("\"clouds\": [" + Cumulus + ", \"density\": 1, \"veilScaleM\": 40000}], " + GoodStops)]
    [InlineData("\"clouds\": [" + Cumulus + ", \"density\": 1}, " + Cirrus + ", \"density\": 0.5, \"heightM\": 9000, \"veilScaleM\": 500}], " + GoodStops)]
    [InlineData("\"clouds\": [{\"kind\": \"nimbus\", \"density\": 1, \"heightM\": 1800, \"thicknessM\": 700, \"scaleM\": 3000, \"windDirDeg\": 0, \"windSpeedMs\": 5, \"churn\": 1, \"coverClear\": 0.2, \"coverOvercast\": 0.9}], " + GoodStops)]
    [InlineData("\"clouds\": {\"density\": 1, \"heightM\": 1800, \"thicknessM\": 700, \"scaleM\": 3000, \"windDirDeg\": 0, \"windSpeedMs\": 5, \"churn\": 1}, " + GoodStops)]
    [InlineData("\"noClouds\": 0, " + GoodStops)]
    [InlineData("\"weather\": {\"spellS\": 900, \"coverMin\": 0.9, \"coverMax\": 0.2, \"wetFrom\": 0.6, \"snowBelowC\": 0.5, \"sleetBandC\": 1.5, \"minPx\": 1.5, \"overcastSun\": 0.3, \"overcastSky\": 0.65, " + GoodLooks + "}, " + GoodStops)]
    [InlineData("\"weather\": {\"spellS\": 900, \"coverMin\": 0.2, \"coverMax\": 0.9, \"wetFrom\": 0.6, \"snowBelowC\": 0.5, \"sleetBandC\": 1.5, " + GoodLooks + "}, " + GoodStops)]
    [InlineData("\"weather\": {\"spellS\": 900, \"coverMin\": 0.2, \"coverMax\": 0.9, \"wetFrom\": 0.6, \"snowBelowC\": 0.5, \"sleetBandC\": 1.5, \"minPx\": 1.5, \"rain\": {\"count\": 10, \"fallMs\": 8, \"lengthM\": 0.5, \"widthM\": 0.01, \"swayM\": 0, \"alpha\": 2, \"color\": [1,1,1]}, \"snow\": {\"count\": 10, \"fallMs\": 1, \"lengthM\": 0.03, \"widthM\": 0.03, \"swayM\": 0.4, \"alpha\": 0.8, \"color\": [1,1,1]}}, " + GoodStops)]
    [InlineData("\"noWeather\": 0, " + GoodStops)]
    public void BadSkyIsRejected(string stops)
    {
        if (!stops.Contains("\"weather\"") && !stops.Contains("\"noWeather\"")) stops = GoodWeather + stops;
        stops = stops.Replace("\"noWeather\": 0, ", "");
        if (!stops.Contains("\"clouds\"") && !stops.Contains("\"noClouds\"")) stops = GoodClouds + stops;
        stops = stops.Replace("\"noClouds\": 0, ", "");
        var json = "{\"schemaVersion\": 2, \"dayLengthS\": 600, \"startHour\": 9, " +
            "\"sun\": {\"noonElevationDeg\": 38, \"noonAzimuthDeg\": 320, \"hourOffset\": 0}, " +
            "\"moon\": {\"noonElevationDeg\": 50, \"noonAzimuthDeg\": 20, \"hourOffset\": 12}, " +
            "\"moonColor\": [0.6, 0.7, 1], \"moonIntensity\": 0.2, \"moonSwitchHeight\": -0.06, \"moonFadeHeight\": 0.1, " +
            "\"moonCycleDays\": 8, \"moonStartPhase\": 0.5, \"newMoonLight\": 0.03, \"newMoonAmbient\": 0.2, \"moonGlow\": 0.02, \"starBrightness\": 0.01, " +
            stops.Replace("\"ambientSky\"", "\"zenith\": [0.3,0.4,0.6], \"glow\": [0,0,0], \"ambientSky\"") + "}";
        Assert.Throws<InvalidDataException>(() => ContentLoader.ParseSky(json, "sky.json"));
    }

    const string Cumulus = "{\"kind\": \"cumulus\", \"thicknessM\": 700, \"scaleM\": 3000, \"windDirDeg\": 0, \"windSpeedMs\": 5, \"churn\": 1, \"coverClear\": 0.2, \"coverOvercast\": 0.9, \"heightM\": 1800";
    const string Cirrus = "{\"kind\": \"cirrus\", \"thicknessM\": 300, \"scaleM\": 9000, \"windDirDeg\": 270, \"windSpeedMs\": 20, \"churn\": 0.5, \"coverClear\": 0.6, \"coverOvercast\": 0.2";
    const string HighStratus = "{\"kind\": \"stratus\", \"density\": 1, \"heightM\": 3500, \"thicknessM\": 400, \"scaleM\": 5000, \"windDirDeg\": 0, \"windSpeedMs\": 5, \"churn\": 0.4, \"coverClear\": 0, \"coverOvercast\": 0.9";
    const string Stratus = "{\"kind\": \"stratus\", \"density\": 1, \"heightM\": 1200, \"thicknessM\": 400, \"scaleM\": 5000, \"windDirDeg\": 0, \"windSpeedMs\": 5, \"churn\": 0.4, \"coverClear\": 0, \"coverOvercast\": 0.9";
    const string GoodClouds = "\"clouds\": [" + Cumulus + ", \"density\": 1}, " + Cirrus + ", \"density\": 0.5, \"heightM\": 9000}], ";
    const string GoodLooks = "\"rain\": {\"count\": 10, \"fallMs\": 8, \"lengthM\": 0.5, \"widthM\": 0.01, \"swayM\": 0, \"alpha\": 0.3, \"color\": [1,1,1]}, \"snow\": {\"count\": 10, \"fallMs\": 1, \"lengthM\": 0.03, \"widthM\": 0.03, \"swayM\": 0.4, \"alpha\": 0.8, \"color\": [1,1,1]}";
    const string GoodWeather = "\"weather\": {\"spellS\": 900, \"coverMin\": 0.2, \"coverMax\": 0.9, \"wetFrom\": 0.6, \"snowBelowC\": 0.5, \"sleetBandC\": 1.5, \"minPx\": 1.5, \"overcastSun\": 0.3, \"overcastSky\": 0.65, " + GoodLooks + "}, ";
    const string GoodStops = "\"stops\": [{\"sunHeight\": 0.5, \"sky\": [1,1,1], \"ambientSky\": [1,1,1], \"ambientGround\": [1,1,1], \"sun\": [1,1,1], \"sunIntensity\": 1}, {\"sunHeight\": -0.06, \"sky\": [1,1,1], \"ambientSky\": [1,1,1], \"ambientGround\": [1,1,1], \"sun\": [1,1,1], \"sunIntensity\": 0}]";

    [Fact]
    public void GoodSkyWithCloudsLoads()
    {
        var json = "{\"schemaVersion\": 2, \"dayLengthS\": 600, \"startHour\": 9, " +
            "\"sun\": {\"noonElevationDeg\": 38, \"noonAzimuthDeg\": 320, \"hourOffset\": 0}, " +
            "\"moon\": {\"noonElevationDeg\": 50, \"noonAzimuthDeg\": 20, \"hourOffset\": 12}, " +
            "\"moonColor\": [0.6, 0.7, 1], \"moonIntensity\": 0.2, \"moonSwitchHeight\": -0.06, \"moonFadeHeight\": 0.1, " +
            "\"moonCycleDays\": 8, \"moonStartPhase\": 0.5, \"newMoonLight\": 0.03, \"newMoonAmbient\": 0.2, \"moonGlow\": 0.02, \"starBrightness\": 0.01, " +
            GoodClouds + GoodWeather + GoodStops.Replace("\"ambientSky\"", "\"zenith\": [0.3,0.4,0.6], \"glow\": [0,0,0], \"ambientSky\"") + "}";
        var sky = ContentLoader.ParseSky(json, "sky.json");
        Assert.Equal(0.65f, sky.Weather.OvercastSky);
        Assert.Equal(9000f, sky.Layer(CloudDef.Cirrus).HeightM);
        Assert.Equal(1800f, sky.Cumulus.HeightM);
    }

    [Fact]
    public void WeatherIsSharedSmoothAndInRange()
    {
        var w = Sky.Weather;
        int wet = 0, dry = 0;
        for (double t = 0; t < 200000; t += 37)
        {
            w.At(3, t, out float c, out float p);
            w.At(3, t, out float c2, out float p2);
            Assert.Equal(c, c2);
            Assert.Equal(p, p2);
            Assert.InRange(c, w.CoverMin, w.CoverMax);
            Assert.InRange(p, 0f, 1f);
            w.At(3, t + 1, out float c1, out float p1);
            Assert.True(Math.Abs(c1 - c) < 0.01f && Math.Abs(p1 - p) < 0.02f, $"jump at {t}");
            if (p > 0.05f) wet++; else dry++;
        }
        Assert.True(wet > 100 && dry > wet, $"wet {wet} dry {dry}");
        int differ = 0;
        for (double t = 0; t < 20000; t += 450)
        {
            w.At(3, t, out float a, out _);
            w.At(4, t, out float b, out _);
            if (Math.Abs(a - b) > 0.01f) differ++;
        }
        Assert.True(differ > 20);
    }

    [Fact]
    public void WindRisesWithStormAndDriftsSmoothly()
    {
        var w = Sky.Weather;
        var d = new WindDef();
        w.Wind(3, 0, d, w.CoverMin, 0, out _, out float calm, out float calmGust, out _);
        w.Wind(3, 0, d, w.CoverMax, 1, out _, out float storm, out float stormGust, out _);
        Assert.True(storm > 3 * calm && stormGust > 3 * calmGust);
        for (double t = 0; t < 100000; t += 53)
        {
            w.At(3, t, out float c, out float p);
            w.At(3, t + 1, out float c1, out float p1);
            w.Wind(3, t, d, c, p, out float a, out float s, out _, out _);
            w.Wind(3, t + 1, d, c1, p1, out float a1, out float s1, out _, out _);
            Assert.InRange(a, d.DirectionDeg - d.DriftDeg, d.DirectionDeg + d.DriftDeg);
            Assert.True(Math.Abs(a1 - a) < 0.1f && Math.Abs(s1 - s) < 0.02f, $"jump at {t}");
        }
    }

    [Fact]
    public void OvercastFollowsCoverAndRain()
    {
        var w = Sky.Weather;
        Assert.Equal(0f, w.Overcast(w.CoverMin, 0));
        Assert.Equal(1f, w.Overcast(w.CoverMax, 1));
        Assert.Equal(0.5f, w.Overcast(w.CoverMax, 0));
        Assert.Equal(0.8f, w.Overcast(w.CoverMin, 0.8f));
        for (float c = w.CoverMin; c < w.CoverMax; c += 0.01f) Assert.True(w.Overcast(c + 0.01f, 0) >= w.Overcast(c, 0));
    }

    [Fact]
    public void SnowWhereColdRainWhereWarm()
    {
        var w = Sky.Weather;
        Assert.Equal(1f, w.SnowFraction(w.SnowBelowC - w.SleetBandC - 1));
        Assert.Equal(0f, w.SnowFraction(w.SnowBelowC + w.SleetBandC + 1));
        Assert.Equal(0.5f, w.SnowFraction(w.SnowBelowC), 4);
        var c = new WorldConfig();
        Assert.Equal(c.SeaLevelTempC, ClimateField.TemperatureAt(c, -5));
        Assert.True(w.SnowFraction(ClimateField.TemperatureAt(c, 0)) == 0 && w.SnowFraction(ClimateField.TemperatureAt(c, 900)) == 1);
        var belts = new ClimateBelts(c, Enumerable.Repeat(true, c.Size * c.Size).ToArray());
        float span = c.Size * c.CellMeters / 64;
        var at = Enumerable.Range(0, 4096).Select(i => belts.At((i % 64 + 0.5f) * span, (i / 64 + 0.5f) * span)).OrderBy(v => v).ToArray();
        Assert.InRange(at[205], -0.05f, 0.05f);
        Assert.InRange(at[3890], 0.95f, 1.05f);
        Assert.True(ClimateBelts.WarmerC(0) < 0 && ClimateBelts.WarmerC(1) > 15, $"ends {ClimateBelts.WarmerC(0)} and {ClimateBelts.WarmerC(1)}");
        Assert.True(ClimateBelts.RainFactor(0) == 1 && ClimateBelts.RainFactor(0.63f) < 0.3f && ClimateBelts.RainFactor(1.05f) > 1.5f);
    }

    [Fact]
    public void CloudsDriftDownwindAndWrapSmoothly()
    {
        var c = Sky.Cumulus;
        c.Drift(0, out float x0, out float z0, out _, out _);
        Assert.Equal(0f, x0);
        Assert.Equal(0f, z0);
        float P = CloudDef.NoisePeriod;
        c.Drift(100, out float x, out float z, out float cx, out _);
        double a = c.WindDirDeg * Math.PI / 180, d = 100.0 * c.WindSpeedMs / c.ScaleM;
        Assert.Equal(Math.Sin(a) * d, x > P / 2 ? x - P : x, 4);
        Assert.Equal(Math.Cos(a) * d, z > P / 2 ? z - P : z, 4);
        Assert.Equal(Math.Sin(a) * d * c.Churn, cx > P / 2 ? cx - P : cx, 3);
        c.Drift(1e7, out float px, out float pz, out _, out _);
        for (double t = 1e7 + 0.5; t < 1e7 + 1000; t += 0.5)
        {
            c.Drift(t, out float nx, out float nz, out _, out _);
            Assert.InRange(nx, 0, P);
            Assert.InRange(nz, 0, P);
            float sx = Math.Abs(nx - px), sz = Math.Abs(nz - pz);
            Assert.True(Math.Min(sx, P - sx) < 0.01f && Math.Min(sz, P - sz) < 0.01f, $"jump at {t}");
            (px, pz) = (nx, nz);
        }
        var ci = Sky.Layer(CloudDef.Cirrus);
        ci.Stream(100, out float along, out float churn);
        Assert.Equal(100.0 * ci.WindSpeedMs / ci.ScaleM, along, 4);
        Assert.Equal(100.0 * ci.WindSpeedMs / ci.ScaleM * ci.Churn, churn, 3);
        ci.Stream(1e9, out along, out _);
        Assert.InRange(along, 0, P);
    }

    [Fact]
    public void WeatherPicksEachLayersCover()
    {
        var w = Sky.Weather;
        var cu = Sky.Cumulus;
        var ci = Sky.Layer(CloudDef.Cirrus);
        Assert.Equal(cu.CoverClear, cu.Cover(w, w.CoverMin), 5);
        Assert.Equal(cu.CoverOvercast, cu.Cover(w, w.CoverMax), 5);
        Assert.Equal(cu.CoverClear, cu.Cover(w, 0), 5);
        var st = Sky.Layer(CloudDef.Stratus);
        Assert.InRange(st.FogBandM, 60, 150);
        Assert.True(ci.VeilScaleM > ci.ScaleM && ci.VeilFloor > 0, "cirrus should cover the sky in broad veils wider than its strands");
        Assert.True(st.Cover(w, w.CoverMin) <= 0.05f && st.Cover(w, w.CoverMax) >= 0.5f, "stratus should be absent when clear and a deck when overcast");
        Assert.Equal(ci.CoverClear, ci.Cover(w, w.CoverMin), 5);
        Assert.Equal(ci.CoverOvercast, ci.Cover(w, w.CoverMax), 5);
        for (float c = w.CoverMin; c < w.CoverMax; c += 0.01f)
        {
            Assert.True(cu.Cover(w, c + 0.01f) >= cu.Cover(w, c));
            Assert.True(ci.Cover(w, c + 0.01f) <= ci.Cover(w, c));
        }
        Assert.Equal(0.45f, cu.Cover(w, 0.45f), 4);
    }
}
