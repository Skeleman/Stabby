using Stabby.Viewer;
using Stabby.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game
{
    public struct WakeCandidate
    {
        public float4 At, Motion, Gain;
        public float Pixels;
        public Entity Source;
    }

    public struct WakePoint
    {
        public float3 Pos;
        public float2 Dir;
        public float Speed, Along, Time, Strength, Life;
    }

    public struct WakeTrail
    {
        public FixedList4096Bytes<WakePoint> Points;
        public float3 Last;
        public float2 Dir;
        public float Along, Seen, Life, Wet;
        public bool Live;
    }

    public struct WakeRule
    {
        public float FadePixels, FullPixels, Ring, V, Normal, RefSpeed, RefSize, SpeedExp, SizeExp, MaxGain, SmoothS, Life, Spacing, Length, CreatureMin;
        public int Points;
        public float4 Idle;
        public float IdlePeriod;

        public static WakeRule From(WakeDef d) => new WakeRule
        {
            FadePixels = d.FadePixels, FullPixels = d.FullPixels, Ring = d.RingAmplitude, V = d.VAmplitude, Normal = d.NormalStrength, RefSpeed = d.RefSpeedMps, RefSize = d.RefSizeM,
            SpeedExp = d.SpeedExponent, SizeExp = d.SizeExponent, MaxGain = d.MaxGain, SmoothS = d.SpeedSmoothS,
            Life = d.TrailLifeS, Spacing = d.TrailSpacingM, Length = d.TrailLengthM, CreatureMin = d.CreatureMinGain, Points = math.min(d.TrailPoints, WakeEmitterSystem.TrailCap - 1),
            Idle = new float4(d.IdleAmplitudeM, d.IdleWidthM, d.IdleWavelengthM, d.IdleReachM), IdlePeriod = d.IdlePeriodS,
        };

        public void Record(ref WakeTrail tr, float3 pos, float2 vel, float strength, float now)
        {
            float step = math.distance(pos.xz, tr.Last.xz);
            if (!tr.Live || step > WakeEmitterSystem.JumpM || now - tr.Seen > Life)
            {
                tr.Points.Clear();
                tr.Along = 0f;
                tr.Wet = float.MinValue;
            }
            else tr.Along += step;
            tr.Live = true;
            tr.Last = pos;
            tr.Seen = now;
            while (tr.Points.Length > 0 && now - tr.Points[0].Time > tr.Points[0].Life) tr.Points.RemoveAt(0);
            if (tr.Points.Length == 0 && tr.Along > 1000f) tr.Along = 0f;
            float speed = math.length(vel);
            if (speed < 0.08f) return;
            tr.Dir = vel / speed;
            tr.Life = LifeAt(speed);
            float spacing = math.max(Spacing, speed * tr.Life / math.max(Points - 1, 1));
            if (tr.Points.Length > 0 && tr.Along - tr.Points[tr.Points.Length - 1].Along < spacing) return;
            if (tr.Points.Length >= Points) tr.Points.RemoveAt(0);
            tr.Points.Add(new WakePoint { Pos = pos, Dir = tr.Dir, Speed = speed, Along = tr.Along, Time = now, Strength = strength, Life = tr.Life });
        }

        public bool Shows(ref WakeTrail tr, bool wet, float now)
        {
            if (wet) tr.Wet = now;
            return now - tr.Wet <= 3f * Life;
        }

        public float LifeAt(float speed) => math.clamp(Length / math.max(speed, 0.1f), Life, 3f * Life);

        public float Weight(DetailView view, float sizeM, float3 at, out float px)
        {
            px = view.ScreenSize(sizeM, at);
            float q = math.max(view.Quality, 0.1f);
            return Detail.Crossfade(px, FadePixels / q, FullPixels / q);
        }

        public float4 Gain(float speed, float sizeM, float floor = 1f)
        {
            float size = math.pow(math.max(sizeM, 0.01f) / RefSize, SizeExp);
            float pace = math.pow(math.max(speed, 0f) / RefSpeed, SpeedExp);
            float v = math.clamp(size * pace, speed > 0.08f ? floor : 1f, MaxGain);
            return new float4(Ring * math.clamp(size, 1f, MaxGain), V * v, 1f + (Normal - 1f) * math.saturate(v - 1f), 0f);
        }
    }

    [BurstCompile]
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(CreatureAnimSystem))]
    public partial struct WakeEmitterSystem : ISystem
    {
        public const int Cap = 16, Stride = 5, TrailCap = 32, PointStride = 3;
        public const float PlayerRadius = 0.6f, PlayerHeight = 3f, TeleportSpeed = 20f, JumpM = 4f;

        public NativeList<float4> Shown, ShownPoints;
        public int Published;
        public WakeRule Rule;

        NativeList<float4> back, backPoints;
        NativeList<WakeCandidate> candidates;
        NativeHashMap<Entity, float4> last;
        NativeHashMap<Entity, WakeTrail> trails;
        JobHandle running;
        bool scheduled;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            Shown = new NativeList<float4>(Stride * Cap, Allocator.Persistent);
            back = new NativeList<float4>(Stride * Cap, Allocator.Persistent);
            ShownPoints = new NativeList<float4>(PointStride * TrailCap * Cap, Allocator.Persistent);
            backPoints = new NativeList<float4>(PointStride * TrailCap * Cap, Allocator.Persistent);
            trails = new NativeHashMap<Entity, WakeTrail>(16, Allocator.Persistent);
            candidates = new NativeList<WakeCandidate>(64, Allocator.Persistent);
            last = new NativeHashMap<Entity, float4>(8, Allocator.Persistent);
            state.RequireForUpdate<Ground>();
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            JobPoll.Teardown(running);
            Shown.Dispose();
            back.Dispose();
            ShownPoints.Dispose();
            backPoints.Dispose();
            trails.Dispose();
            candidates.Dispose();
            last.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (scheduled)
            {
                if (!JobPoll.Done(running)) return;
                scheduled = false;
                (Shown, back) = (back, Shown);
                (ShownPoints, backPoints) = (backPoints, ShownPoints);
                Published++;
            }
            if (Rule.FullPixels <= 0f) return;
            var view = DetailView.Current;
            var ground = SystemAPI.GetSingleton<Ground>();
            float dt = SystemAPI.Time.DeltaTime, now = (float)SystemAPI.Time.ElapsedTime;
            candidates.Clear();
            var h = new CreatureWakeJob { Ground = ground, View = view, Rule = Rule, Now = now, Trails = trails, Out = candidates }.Schedule(state.Dependency);
            h = new PlayerWakeJob { Ground = ground, View = view, Rule = Rule, Dt = dt, Now = now, Last = last, Trails = trails, Out = candidates }.Schedule(h);
            running = new PickWakesJob { In = candidates, Trails = trails, Now = now, Life = 3f * Rule.Life, Out = back, Points = backPoints }.Schedule(h);
            state.Dependency = running;
            scheduled = true;
        }

        [BurstCompile]
        partial struct CreatureWakeJob : IJobEntity
        {
            public Ground Ground;
            public DetailView View;
            public WakeRule Rule;
            public float Now;
            public NativeHashMap<Entity, WakeTrail> Trails;
            public NativeList<WakeCandidate> Out;

            void Execute(Entity e, in CreatureRoot c)
            {
                if (!c.Visible) return;
                var sc = c.Scale;
                float bed = Ground.HeightAt(c.Position.x, c.Position.z);
                var at = new float3(c.Position.x, bed + sc.Stand, c.Position.z);
                float size = math.max(sc.Length, sc.Stand);
                float w = Rule.Weight(View, size, at, out float px);
                if (w <= 0f) return;
                math.sincos(c.Heading, out float s, out float co);
                float speed = c.Move * c.WalkSpeed;
                var gain = Rule.Gain(speed, size, Rule.CreatureMin);
                Trails.TryGetValue(e, out var tr);
                Rule.Record(ref tr, new float3(c.Position.x, bed, c.Position.z), new float2(s, co) * speed, gain.y, Now);
                bool shows = Rule.Shows(ref tr, Ground.Touches(c.Position.x, c.Position.z, bed, math.max(0.3f, sc.Stand)), Now);
                Trails[e] = tr;
                if (!shows) return;
                Out.Add(new WakeCandidate
                {
                    At = new float4(c.Position.x, bed, c.Position.z, math.max(0.15f, 0.3f * sc.Length)),
                    Motion = new float4(s * speed, co * speed, math.max(0.3f, sc.Stand), w),
                    Gain = gain,
                    Pixels = px,
                    Source = e,
                });
            }
        }

        [BurstCompile]
        [WithAll(typeof(Player))]
        partial struct PlayerWakeJob : IJobEntity
        {
            public Ground Ground;
            public DetailView View;
            public WakeRule Rule;
            public float Dt, Now;
            public NativeHashMap<Entity, float4> Last;
            public NativeHashMap<Entity, WakeTrail> Trails;
            public NativeList<WakeCandidate> Out;

            void Execute(Entity e, in LocalTransform t)
            {
                var pos = t.Position;
                float2 v = 0f;
                if (Last.TryGetValue(e, out var was) && Dt > 0f)
                {
                    var raw = (pos.xz - was.xy) / Dt;
                    if (math.length(raw) > TeleportSpeed) raw = 0f;
                    float k = Rule.SmoothS > 0f ? 1f - math.exp(-Dt / Rule.SmoothS) : 1f;
                    v = math.lerp(was.zw, raw, k);
                }
                Last[e] = new float4(pos.xz, v);
                float w = Rule.Weight(View, PlayerHeight, pos + new float3(0f, 0.5f * PlayerHeight, 0f), out float px);
                if (w <= 0f) return;
                var gain = Rule.Gain(math.length(v), PlayerHeight);
                Trails.TryGetValue(e, out var tr);
                Rule.Record(ref tr, pos, v, gain.y, Now);
                bool shows = Rule.Shows(ref tr, Ground.Touches(pos.x, pos.z, pos.y, PlayerHeight), Now);
                Trails[e] = tr;
                if (!shows) return;
                Out.Add(new WakeCandidate
                {
                    At = new float4(pos, PlayerRadius),
                    Motion = new float4(v.x, v.y, PlayerHeight, w),
                    Gain = gain,
                    Pixels = px,
                    Source = e,
                });
            }
        }

        [BurstCompile]
        struct PickWakesJob : IJob
        {
            public NativeList<WakeCandidate> In;
            public NativeHashMap<Entity, WakeTrail> Trails;
            public float Now, Life;
            public NativeList<float4> Out, Points;

            public void Execute()
            {
                Out.Clear();
                Points.Clear();
                if (Trails.Count > 0)
                {
                    var keys = Trails.GetKeyArray(Allocator.Temp);
                    for (int k = 0; k < keys.Length; k++)
                        if (Now - Trails[keys[k]].Seen > 2f * Life) Trails.Remove(keys[k]);
                    keys.Dispose();
                }
                int n = math.min(In.Length, Cap);
                for (int k = 0; k < n; k++)
                {
                    int best = k;
                    for (int j = k + 1; j < In.Length; j++)
                        if (In[j].Pixels > In[best].Pixels) best = j;
                    var c = In[best];
                    In[best] = In[k];
                    In[k] = c;
                    Out.Add(c.At);
                    Out.Add(c.Motion);
                    Out.Add(c.Gain);
                    Trail(c);
                }
            }

            void Trail(in WakeCandidate c)
            {
                int start = Points.Length / PointStride, count = 0;
                float2 lo = c.At.xz, hi = c.At.xz;
                float along = 0f, oldest = 0f;
                if (Trails.TryGetValue(c.Source, out var tr) && tr.Points.Length > 0)
                {
                    along = tr.Along;
                    oldest = tr.Points[0].Along;
                    int n = tr.Points.Length;
                    for (int i = 0; i < n; i++)
                    {
                        var p = tr.Points[i];
                        float back = i > 0 ? p.Along - tr.Points[i - 1].Along : 0f;
                        float fwd = (i + 1 < n ? tr.Points[i + 1].Along : tr.Along) - p.Along;
                        Emit(p.Pos, Now - p.Time, p.Dir, back, fwd, p.Along, p.Speed, p.Strength, p.Life);
                        lo = math.min(lo, p.Pos.xz);
                        hi = math.max(hi, p.Pos.xz);
                        count++;
                    }
                    var head = tr.Points[n - 1];
                    float gap = tr.Along - head.Along;
                    if (gap > 1e-3f)
                    {
                        float speed = math.length(c.Motion.xy);
                        Emit(c.At.xyz, 0f, tr.Dir, gap, 0f, tr.Along, math.max(speed, head.Speed * 0.5f), speed > 0.08f ? c.Gain.y : head.Strength, head.Life);
                        count++;
                    }
                }
                float margin = c.At.w * 3f + 4f + 0.4f * (along - oldest);
                Out.Add(new float4(0.5f * (lo + hi), 0.5f * math.length(hi - lo) + margin, along));
                Out.Add(new float4(start, count, 0f, 0f));
            }

            void Emit(float3 pos, float age, float2 dir, float back, float fwd, float along, float speed, float strength, float life)
            {
                Points.Add(new float4(pos, age));
                Points.Add(new float4(dir, back, fwd));
                Points.Add(new float4(along, speed, strength, life));
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(WakeEmitterSystem))]
    public partial class WakePresenterSystem : SystemBase
    {
        static readonly int WakesId = Shader.PropertyToID("_StabbyWakes"), CountId = Shader.PropertyToID("_StabbyWakeCount");
        static readonly int PointsId = Shader.PropertyToID("_StabbyWakePoints"), IdleId = Shader.PropertyToID("_StabbyWakeIdle"), TrailId = Shader.PropertyToID("_StabbyWakeTrail");
        SystemHandle emitter;
        GraphicsBuffer buffer, points;
        int uploaded = -1;
        public int Count;

        protected override void OnCreate()
        {
            emitter = World.GetOrCreateSystem<WakeEmitterSystem>();
            if (World.Name != GameSettings.ViewClient)
            {
                World.Unmanaged.ResolveSystemStateRef(emitter).Enabled = false;
                Enabled = false;
                return;
            }
            var rule = WakeRule.From(ContentFiles.Materials(ContentFiles.MaterialsPath).Wakes);
            World.Unmanaged.GetUnsafeSystemRef<WakeEmitterSystem>(emitter).Rule = rule;
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, WakeEmitterSystem.Stride * WakeEmitterSystem.Cap, 16);
            points = new GraphicsBuffer(GraphicsBuffer.Target.Structured, WakeEmitterSystem.PointStride * WakeEmitterSystem.TrailCap * WakeEmitterSystem.Cap, 16);
            Shader.SetGlobalBuffer(WakesId, buffer);
            Shader.SetGlobalBuffer(PointsId, points);
            Shader.SetGlobalVector(IdleId, rule.Idle);
            Shader.SetGlobalVector(TrailId, new Vector4(rule.IdlePeriod, rule.Life, 0f, 0f));
            Shader.SetGlobalInt(CountId, 0);
        }

        protected override void OnDestroy()
        {
            if (buffer == null) return;
            Shader.SetGlobalInt(CountId, 0);
            buffer.Release();
            points.Release();
        }

        protected override void OnUpdate()
        {
            ref var e = ref World.Unmanaged.GetUnsafeSystemRef<WakeEmitterSystem>(emitter);
            if (e.Published == uploaded) return;
            uploaded = e.Published;
            Count = e.Shown.Length / WakeEmitterSystem.Stride;
            if (Count > 0) buffer.SetData(e.Shown.AsArray(), 0, 0, e.Shown.Length);
            if (e.ShownPoints.Length > 0) points.SetData(e.ShownPoints.AsArray(), 0, 0, e.ShownPoints.Length);
            Shader.SetGlobalBuffer(WakesId, buffer);
            Shader.SetGlobalBuffer(PointsId, points);
            Shader.SetGlobalInt(CountId, Count);
        }
    }
}
