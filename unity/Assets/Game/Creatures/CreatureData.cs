using Stabby.World;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Rendering;

namespace Stabby.Game
{
    public struct CreaturePartRig
    {
        public int Parent, Role, First, Count;
        public quaternion Rest;
        public float4 Curl;
        public float Phase, RunPhase, Side, Flap;
    }

    public struct CreatureSegmentRig
    {
        public float3 Idle, Forward, Back, Lift, RunForward, RunBack, RunLift, Alert, Graze;
    }

    public struct CreatureRig
    {
        public float RunRatio;
        public float FadePx, AnimPx, IkPx, LowPx, SkinPx;
        public Detail.Rule Rule;
        public BlobArray<CreaturePartRig> Parts;
        public BlobArray<CreatureSegmentRig> Segments;
        public BlobArray<quaternion> RestRot;
    }

    public struct CreatureFit
    {
        public BlobArray<float> Lengths;
        public BlobArray<float4> Sockets;
        public BlobArray<float3> RestPos;
    }

    public struct CreatureScale
    {
        public float Length, Rear, Stand, Stride, RunStride, Fore, Hind, Track;
    }

    public struct CreatureRetier : IComponentData, IEnableableComponent
    {
    }

    public static class CreatureTier
    {
        public static bool Blending(float px, float low, bool built) => !Detail.Holds(px, 2f * low, !built);
    }

    public struct CreatureRoot : IComponentData
    {
        public BlobAssetReference<CreatureRig> Rig;
        public BlobAssetReference<CreatureFit> Fit;
        public CreatureScale Scale;
        public Entity Ghost;
        public float3 Position;
        public float Heading, Pitch, Move, Alert, Down, WalkSpeed, Phase, Clock, Sink, Wake;
        public bool Visible, Shadow, HighOn, LowOn, WantHigh, WantLow, Skin;
        public Detail.Decision Decision;
        public float4 Fade;
    }

    public struct CreatureState : IComponentData
    {
        [GhostField] public int Id;
        [GhostField] public int Body;
        [GhostField] public ulong BodySeed;
        [GhostField] public uint Seed;
        [GhostField(Quantization = 1000)] public float WalkSpeed;
        [GhostField(Quantization = 100, Smoothing = SmoothingAction.Interpolate)] public float2 Position;
        [GhostField(Quantization = 1000, Smoothing = SmoothingAction.Interpolate)] public float Heading;
        [GhostField(Quantization = 1000, Smoothing = SmoothingAction.Interpolate)] public float Move;
        [GhostField(Quantization = 100, Smoothing = SmoothingAction.Interpolate)] public float Alert;
        [GhostField] public byte Act;
        [GhostField(Quantization = 100)] public float Age;
    }

    public struct CreatureBrain : IComponentData
    {
        public float2 Home, Offset;
        public float2 Push, Spot, Water;
        public float Timer, Turn, Debt, Seek;
        public int Herd, Lead;
        public Random Random;
        public DriveLevels Levels;
        public byte Want;
        public bool Walking, Placed;
        public Detour Detour;
    }

    public struct CreaturePrefab : IComponentData
    {
        public Entity Value;
    }

    public struct CreatureSpawnRow
    {
        public int Id, Body;
        public float2 At;
        public float Heading, WalkSpeed, Age;
        public int Lead;
        public ulong BodySeed, HerdSeed;
        public uint Seed;
        public HerdRoute Route;
        public HerdNeeds Needs;
    }

    public struct CreaturePlanData
    {
        public int Across;
        public float SiteMeters, WantReach;
        public BlobArray<int> Sites;
        public BlobArray<byte> State;
        public BlobArray<int> SiteStart;
        public BlobArray<CreatureSpawnRow> Spawns;
        public BlobArray<float2> Reach;
        public BlobArray<float> Think, Length, Grade;
        public BlobArray<CreatureWary> Wary;
        public BlobArray<CreatureDrives> Drives;
        public int Size, Span;
        public float CellMeters;
        public BlobArray<ulong> Wet;
        public float DrinkReach;
        public BlobArray<int> DrinkStart;
        public BlobArray<DrinkSpot> Drinks;
    }

    public struct CreatureGround : IHerdGround, IWetCells, IDrinkSpots, IHeldSites
    {
        public BlobAssetReference<CreaturePlanData> Plan;
        public Ground.NearCells Cells;
        public float Grade;
        int last;

        public int Count => Plan.Value.Sites.Length;

        public int Site(int slot) => Plan.Value.Sites[slot];

        public ulong WetWord(int word) => Plan.Value.Wet[word];

        public int Slot(int site)
        {
            int slot = HeldSites.Slot(ref this, site, last);
            if (slot >= 0) last = slot;
            return slot;
        }

        public bool WetCell(int cell)
        {
            ref var p = ref Plan.Value;
            int hint = last;
            bool wet = HeldSites.Wet(ref this, p.Size, p.Span, p.Across, cell, ref hint);
            last = hint;
            return wet;
        }

        public int Held(int site)
        {
            int slot = Slot(site);
            return slot < 0 ? 0 : Plan.Value.DrinkStart[slot + 1] - Plan.Value.DrinkStart[slot];
        }

        public DrinkSpot Spot(int site, int k) => Plan.Value.Drinks[Plan.Value.DrinkStart[Slot(site)] + k];

        public bool Blocked(float x, float z)
        {
            ref var p = ref Plan.Value;
            return HerdMind.OffMap(p.Size, p.CellMeters, x, z, out int c) || WetCell(c);
        }

        public bool Crosses(float x0, float z0, float x1, float z1)
        {
            ref var p = ref Plan.Value;
            return HerdMind.CrossesWet(ref this, p.Size, p.CellMeters, x0, z0, x1, z1) || Footing.SteepStep(Cells, x0, z0, x1, z1, Grade);
        }
    }

    public struct CreatureHerd
    {
        public HerdMind Mind;
        public HerdRoute Route;
        public HerdNeeds Needs;
        public float2 Shift, Centre;
        public int Body;
        public bool Rehome;
    }

    public struct CreatureFreeze : IComponentData { }

    public struct CreaturePlanBlob : IComponentData
    {
        public BlobAssetReference<CreaturePlanData> Value;
    }

    public struct CreaturePresenter : IComponentData
    {
        public int Index;
    }

    public struct CreatureClaimed : IComponentData { }

    public struct CreaturePresented : ICleanupComponentData
    {
        public Entity Root;
        public BlobAssetReference<CreatureFit> Fit;
    }

    public struct CreatureLink : IBufferElementData
    {
        public Entity Value;
        public float3 Scale;
        public int Mesh;
    }

    public struct CreatureFur : IComponentData
    {
        public float4 Base, Accent, Dark;
    }

    public struct CreatureTally : IComponentData
    {
        public int Links, Groups, Segments, Parts;
        public bool Instanced;
    }

    public struct CreatureGpu
    {
        public float3x4 Bone;
        public float4 Fade;
        public int Fur, Group, Pad0, Pad1;
    }

    public struct CreaturePart
    {
        public float4 Fade;
        public int Bone, Fur, Group, Skin;
    }

    public struct CreatureFrustum
    {
        public float4 P0, P1, P2, P3, P4, P5;
        public bool On;

        public bool Outside(float3 p, float r) =>
            On && (math.dot(P0.xyz, p) + P0.w < -r || math.dot(P1.xyz, p) + P1.w < -r || math.dot(P2.xyz, p) + P2.w < -r ||
                   math.dot(P3.xyz, p) + P3.w < -r || math.dot(P4.xyz, p) + P4.w < -r || math.dot(P5.xyz, p) + P5.w < -r);
    }

    public static class CreaturePath
    {
        public static readonly bool Instanced = System.Environment.GetEnvironmentVariable("STABBY_CREATURE_PATH") != "entities";
    }

    [MaterialProperty("_FurBase")]
    public struct CreatureFurBase : IComponentData { public float4 Value; }

    [MaterialProperty("_FurAccent")]
    public struct CreatureFurAccent : IComponentData { public float4 Value; }

    [MaterialProperty("_FurDark")]
    public struct CreatureFurDark : IComponentData { public float4 Value; }

    public struct CreatureView
    {
        public int Override, Show, Rigid;
        public float Move, Phase, Run, Alert, Down;

        sealed class Key { }
        static readonly SharedStatic<CreatureView> Shared = SharedStatic<CreatureView>.GetOrCreate<CreatureView, Key>();

        public static CreatureView Current { get => Shared.Data; set => Shared.Data = value; }
    }
}
