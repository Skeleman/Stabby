using System.Threading.Tasks;
using Stabby.Game.Urp;
using Stabby.Viewer;
using Stabby.World;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(TerrainViewSystem))]
    [UpdateBefore(typeof(ObjectViewSystem))]
    public partial class ShadowViewSystem : SystemBase
    {
        Task<(Detail.ShadowSpan, float, float)> spanTask;
        Detail.ShadowSpan unit;
        float texels, reach;
        public static Detail.ShadowMap Map;
        public static float TexelScale = 1f;
        static readonly int SplitId = Shader.PropertyToID("_StabbyShadowSplit"), TexelId = Shader.PropertyToID("_StabbyShadowTexelM");
        bool ready;
        public static float FarRange, ReachRange;
        public static bool FarShade = System.Environment.GetEnvironmentVariable("STABBY_FAR_SHADE") != "0";
        public static bool FarReach = System.Environment.GetEnvironmentVariable("STABBY_FAR_REACH") != "0";
        public float Range, Near, Capped;
        public Detail.Cascades Splits;

        protected override void OnCreate()
        {
            Map = default;
            ShadowPin.Enable();
            LightRooms.Enable();
            FarRange = 0;
            ReachRange = 0;
            spanTask = Workers.Run("shadow spans", () =>
            {
                var biomes = ContentFiles.Biomes();
                var span = new Detail.ShadowSpan();
                var objects = ContentFiles.Objects(biomes);
                objects.AddShadows(ref span, Detail.ReferencePixelsPerMetre, 1f);
                ContentFiles.Creatures(biomes).AddShadows(ref span, Detail.ReferencePixelsPerMetre, 1f);
                return (span, objects.Terrain.ShadowTexels, objects.FarShadeRange(Detail.ReferencePixelsPerMetre, 1f));
            });
        }

        protected override void OnUpdate()
        {
            if (!ready)
            {
                if (spanTask == null || !spanTask.IsCompleted) return;
                if (spanTask.IsFaulted) { GameStatus.Failure = spanTask.Exception.ToString(); spanTask = null; Enabled = false; return; }
                (unit, texels, reach) = spanTask.Result;
                spanTask = null;
                ready = true;
            }
            var cam = Camera.main;
            var asset = UniversalRenderPipeline.asset;
            if (cam == null || asset == null) return;
            if (GraphicsSwitches.ShadowsOff) GraphicsSwitches.Enforce(RenderSettings.sun);
            var view = DetailView.Refresh(cam);
            float scale = view.PixelsPerMetre / Detail.ReferencePixelsPerMetre * view.Quality;
            float range = Detail.SnapRange(unit.Range * scale, Range);
            if (range != Range)
            {
                Range = range;
                Near = unit.Near * scale;
                int res = asset.mainLightShadowmapResolution;
                Capped = FarShade ? Detail.CapRange(Near, Range, res / 2, view.PixelsPerMetre, cam.aspect, Detail.ShadowTexelBudgetPixels) : Range;
                Splits = Detail.CascadeSplits(Near, Range, Capped);
                FarRange = FarShade ? Range : 0;
                float outer = Detail.SnapRange(reach * scale, ReachRange);
                ReachRange = FarShade && FarReach && outer > Range * 1.25f ? outer : 0;
                asset.shadowDistance = Capped;
                if (FarShade) asset.cascadeBorder = Detail.Hysteresis;
                asset.shadowCascadeCount = Splits.Count;
                if (Splits.Count == 2) asset.cascade2Split = Splits.Split1;
                else if (Splits.Count == 3) asset.cascade3Split = new Vector2(Splits.Split1, Splits.Split2);
                else asset.cascade4Split = new Vector3(Splits.Split1, Splits.Split2, Splits.Split3);
            }
            Map = Build(asset, cam, view.PixelsPerMetre, texels * TexelScale);
            DetailView.SetShadows(Map);
            Shader.SetGlobalVector(SplitId, new Vector4(Map.Far0, Map.Far1, Map.Far2, Map.Range));
            Shader.SetGlobalVector(TexelId, new Vector4(Map.Texel0, Map.Texel1, Map.Texel2, Map.Texel3) * (Map.Texels / view.Quality));
        }

        protected override void OnDestroy()
        {
            ShadowPin.Disable();
            LightRooms.Disable();
        }

        static Detail.ShadowMap Build(UniversalRenderPipelineAsset asset, Camera cam, float ppm, float texels)
        {
            int count = asset.shadowCascadeCount;
            var c = new Detail.Cascades { Count = count };
            if (count == 2) c.Split1 = asset.cascade2Split;
            else if (count == 3) { c.Split1 = asset.cascade3Split.x; c.Split2 = asset.cascade3Split.y; }
            else if (count == 4) { c.Split1 = asset.cascade4Split.x; c.Split2 = asset.cascade4Split.y; c.Split3 = asset.cascade4Split.z; }
            int res = asset.mainLightShadowmapResolution;
            return Detail.ShadowMap.Build(c, asset.shadowDistance, count > 1 ? res / 2 : res, ppm, cam.aspect, texels);
        }

    }
}
