using System.Text.RegularExpressions;
using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Objects")]
public class LightBudgetTests
{
    struct Slots : LightBudget.ISlots
    {
        public LightBudget.Slot[] Items;
        public int Count => Items.Length;
        public LightBudget.Slot this[int i] { get => Items[i]; set => Items[i] = value; }
        public int[] Order;
        public int GetOrder(int i) => Order[i];
        public void SetOrder(int i, int v) => (Order ??= new int[Items.Length])[i] = v;
    }

    [Fact]
    public void TopKRankingMatchesRepeatedBestScans()
    {
        var rng = Rng.Stream(7, "light-topk-test");
        for (int trial = 0; trial < 400; trial++)
        {
            int n = 1 + (int)(rng.NextU32() % 120);
            var items = new LightBudget.Slot[n];
            for (int i = 0; i < n; i++)
            {
                uint r = rng.NextU32();
                var x = LightBudget.Slot.Fresh;
                x.Pixels = (r % 4) == 0 ? 50f * (1 + rng.NextU32() % 4) : rng.NextU32() % 2000;
                x.Importance = (r >> 3) % 5 == 0 ? 0f : 0.5f + (rng.NextU32() % 4) * 0.5f;
                x.Wanted = (byte)(rng.NextU32() % (Detail.LightEmissive + 1));
                x.Target = (byte)(rng.NextU32() % (Detail.LightEmissive + 1));
                x.Shadow = (r >> 6) % 3 == 0 ? 1f : (r >> 6) % 3 == 1 ? 0.5f : 0f;
                x.Real = Math.Max(x.Shadow, (r >> 9) % 2 == 0 ? 1f : 0f);
                x.Glow = (r >> 10) % 4 == 0 ? 0.3f : 0f;
                items[i] = x;
            }
            var caps = trial % 10 == 0 ? LightBudget.Caps.None : new LightBudget.Caps((int)(rng.NextU32() % 6), (int)(rng.NextU32() % 20), (int)(rng.NextU32() % 30));
            var fast = new Slots { Items = (LightBudget.Slot[])items.Clone() };
            var slow = (LightBudget.Slot[])items.Clone();
            for (int frame = 0; frame < 3; frame++)
            {
                var a = LightBudget.Rank(ref fast, caps);
                var b = ReferenceRank(slow, caps);
                Assert.Equal(b, a);
                Assert.Equal(slow, fast.Items);
                LightBudget.Step(ref fast, 0.1f);
                var ref2 = new Slots { Items = slow };
                LightBudget.Step(ref ref2, 0.1f);
            }
        }
    }

    const int Pending = 100;

    static LightBudget.Counts ReferenceRank(LightBudget.Slot[] slots, LightBudget.Caps caps)
    {
        int n = slots.Length, heldS = 0, heldR = 0, heldG = 0;
        for (int i = 0; i < n; i++)
        {
            slots[i].Previous = slots[i].Target;
            slots[i].Target = LightBudget.Unranked;
            if (slots[i].Shadow > 0f) heldS++;
            if (slots[i].Real > 0f) heldR++;
            if (slots[i].Glow > 0f) heldG++;
        }
        int casters = Math.Min(caps.Shadowed, caps.Real);
        int shadowed = ReferenceChoose(slots, Detail.LightShadowed, Detail.LightShadowed, casters);
        shadowed += ReferenceChoose(slots, Detail.LightShadowed, Detail.LightUnshadowed, casters - shadowed);
        ReferenceChoose(slots, Detail.LightUnshadowed, Detail.LightUnshadowed, Math.Max(caps.Real - shadowed, 0));
        ReferenceChoose(slots, Detail.LightGlow, Detail.LightGlow, caps.Glow);
        for (int i = 0; i < n; i++)
        {
            if (slots[i].Target == LightBudget.Unranked) slots[i].Target = Detail.LightEmissive;
            slots[i].Tier = (byte)(slots[i].Target == Detail.LightEmissive ? Detail.LightEmissive : Pending + slots[i].Target);
        }
        int freeS = Math.Max(caps.Shadowed - heldS, 0), freeR = Math.Max(caps.Real - heldR, 0), freeG = Math.Max(caps.Glow - heldG, 0);
        var c = new LightBudget.Counts();
        for (int t = Detail.LightShadowed; t < Detail.LightEmissive; t++)
        {
            while (true)
            {
                int best = ReferenceBest(slots, Pending + t, t, -1);
                if (best < 0) break;
                ref var b = ref slots[best];
                bool needS = t == Detail.LightShadowed && b.Shadow <= 0f;
                bool needR = t <= Detail.LightUnshadowed && b.Real <= 0f;
                bool needG = t == Detail.LightGlow && b.Glow <= 0f;
                if (needG && b.Target < Detail.LightGlow) b.Tier = Detail.LightEmissive;
                else if (needG && freeG <= 0 && b.Real >= 1f) b.Tier = Detail.LightUnshadowed;
                else if ((needS && freeS <= 0) || (needR && freeR <= 0) || (needG && freeG <= 0))
                    b.Tier = (byte)(t + 1 == Detail.LightEmissive ? Detail.LightEmissive : Pending + t + 1);
                else
                {
                    if (needS) freeS--;
                    if (needR) freeR--;
                    if (needG) freeG--;
                    b.Tier = (byte)t;
                }
            }
        }
        int leaving = slots.Count(x => x.Tier > Detail.LightUnshadowed && x.Real > 0f), waiting = slots.Count(x => x.Target <= Detail.LightUnshadowed && x.Tier > Detail.LightUnshadowed && x.Real <= 0f);
        foreach (int i in Enumerable.Range(0, n).Where(i => slots[i].Target == Detail.LightGlow && slots[i].Tier == Detail.LightUnshadowed)
            .OrderBy(i => slots[i].Pixels * slots[i].Importance * (slots[i].Previous <= Detail.LightGlow ? LightBudget.Stickiness : 1f)).ThenByDescending(i => i).Take(Math.Max(waiting - leaving, 0)).ToArray())
            slots[i].Tier = Detail.LightEmissive;
        foreach (var s in slots)
        {
            if (s.Tier == Detail.LightShadowed) c.Shadowed++;
            else if (s.Tier == Detail.LightUnshadowed) c.Unshadowed++;
            else if (s.Tier == Detail.LightGlow) c.Glow++;
            else c.Emissive++;
        }
        return c;
    }

    static int ReferenceChoose(LightBudget.Slot[] slots, int tier, int wanted, int picks)
    {
        int taken = 0;
        while (taken < picks)
        {
            int best = ReferenceBest(slots, LightBudget.Unranked, tier, wanted);
            if (best < 0) break;
            slots[best].Target = (byte)tier;
            taken++;
        }
        return taken;
    }

    static int ReferenceBest(LightBudget.Slot[] slots, int mark, int tier, int wanted)
    {
        int best = -1;
        float top = -1f;
        for (int i = 0; i < slots.Length; i++)
        {
            var s = slots[i];
            if (wanted >= 0 ? s.Target != mark || s.Wanted > wanted : s.Tier != mark) continue;
            float score = s.Pixels * s.Importance * (s.Previous <= tier ? LightBudget.Stickiness : 1f);
            if (score > top) { top = score; best = i; }
        }
        return best;
    }

    static Slots Make(int n, float importance = 1f)
    {
        var s = new Slots { Items = new LightBudget.Slot[n] };
        for (int i = 0; i < n; i++)
        {
            var x = LightBudget.Slot.Fresh;
            x.Pixels = 1000f - i * 10f;
            x.Importance = importance;
            x.Wanted = Detail.LightShadowed;
            s.Items[i] = x;
        }
        return s;
    }

    static LightBudget.Counts Run(ref Slots s, in LightBudget.Caps caps, int frames, float dt = 1f / 60f)
    {
        var c = default(LightBudget.Counts);
        for (int f = 0; f < frames; f++)
        {
            LightBudget.Rank(ref s, caps);
            c = LightBudget.Step(ref s, dt);
            Assert.True(c.CastingShadow <= caps.Shadowed);
            Assert.True(c.Lit <= caps.Real);
            Assert.True(c.Glowing <= caps.Glow);
        }
        return c;
    }

    [Fact]
    public void CapsHoldAndLightsStepDownInsteadOfVanishing()
    {
        var s = Make(40);
        var caps = new LightBudget.Caps(2, 12, 16);
        var c = Run(ref s, caps, 120);
        Assert.Equal(2, c.Shadowed);
        Assert.Equal(12, c.Unshadowed);
        Assert.Equal(16, c.Glow);
        Assert.Equal(10, c.Emissive);
        Assert.Equal(new byte[] { 0, 0, 1 }, new[] { s.Items[0].Tier, s.Items[1].Tier, s.Items[2].Tier });
        Assert.Equal(Detail.LightGlow, s.Items[14].Tier);
        Assert.Equal(Detail.LightEmissive, s.Items[39].Tier);
        Assert.Equal(1f, s.Items[0].ShadowWeight);
        Assert.Equal(1f, s.Items[13].RealWeight);
        Assert.Equal(0f, s.Items[13].ShadowWeight);
        var aid = Make(41);
        aid.Items[40].Free = true;
        aid.Items[40].Pixels = 5000f;
        Assert.Equal(c, Run(ref aid, caps, 120));
        Assert.Equal(s.Items, aid.Items[..40]);
        Assert.Equal(Detail.LightUnshadowed, aid.Items[40].Tier);
        Assert.Equal((1f, 0f), (aid.Items[40].RealWeight, aid.Items[40].ShadowWeight));
    }

    [Fact]
    public void ImportanceScalesTheRankingAndScreenSizeLimitsTheTier()
    {
        var s = Make(6);
        s.Items[5].Importance = 10f;
        s.Items[0].Wanted = Detail.LightGlow;
        LightBudget.Rank(ref s, new LightBudget.Caps(1, 1, 8));
        Assert.Equal(Detail.LightShadowed, s.Items[5].Tier);
        Assert.Equal(Detail.LightGlow, s.Items[0].Tier);
        Assert.Equal(Detail.LightUnshadowed, s.Items[1].Tier);
        var free = Make(4);
        for (int i = 0; i < 4; i++) free.Items[i].Wanted = Detail.LightUnshadowed;
        free.Items[1].Wanted = Detail.LightGlow;
        Run(ref free, new LightBudget.Caps(2, 12, 8), 120);
        Assert.Equal(new[] { Detail.LightShadowed, Detail.LightGlow, Detail.LightShadowed, Detail.LightUnshadowed }, free.Items.Select(x => (int)x.Tier));
        free.Items[3].Wanted = Detail.LightShadowed;
        Run(ref free, new LightBudget.Caps(2, 12, 8), 120);
        Assert.Equal(new[] { Detail.LightShadowed, Detail.LightGlow, Detail.LightUnshadowed, Detail.LightShadowed }, free.Items.Select(x => (int)x.Tier));
        var sky = new SkyDef { Stops = { new SkyStop { SunHeight = 0.35f, SunIntensity = 0.8f }, new SkyStop { SunHeight = -0.06f } } };
        float noon = sky.SunShare(new SkyState { Intensity = 0.8f }), moonlit = sky.SunShare(new SkyState { Intensity = 0.18f, Moon = true });
        var f = Make(3);
        LightBudget.Fade(ref f.Items[0], LightBudget.Flame(noon, 0f));
        LightBudget.Fade(ref f.Items[1], LightBudget.Flame(noon, 1f));
        LightBudget.Fade(ref f.Items[2], LightBudget.Flame(moonlit, 0f));
        Run(ref f, new LightBudget.Caps(1, 1, 8), 120);
        Assert.Equal(0f, LightBudget.Flame(noon, 0f));
        Assert.Equal(Detail.LightEmissive, f.Items[0].Tier);
        Assert.Equal(0f, f.Items[0].RealWeight + f.Items[0].GlowWeight);
        Assert.Equal(Detail.LightShadowed, f.Items[1].Tier);
        Assert.Equal(1f, f.Items[1].Importance * f.Items[1].RealWeight);
        Assert.Equal(Detail.LightUnshadowed, f.Items[2].Tier);
        Assert.Equal(1f, f.Items[2].Importance * f.Items[2].RealWeight);
        foreach (var (sun, gap, real) in new[] { (1f, 12f, false), (1f, LightBudget.DoorReachM + 0.01f, false), (1f, LightBudget.DoorReachM - 0.01f, true), (1f, 0f, true), (0f, 12f, true), (0f, 0f, true) })
        {
            var room = Make(3);
            for (int i = 1; i < 3; i++) room.Items[i].Wanted = Detail.LightUnshadowed;
            for (int i = 0; i < 120; i++)
            {
                room.Items[0].Wanted = Detail.LightShadowed;
                LightBudget.FromOutside(ref room.Items[0], sun, gap);
                Run(ref room, new LightBudget.Caps(1, 1, 8), 1);
            }
            Assert.Equal(real ? Detail.LightShadowed : Detail.LightGlow, room.Items[0].Tier);
            Assert.Equal(real ? 1f : 0f, room.Items[0].ShadowWeight);
            Assert.Equal(real ? Detail.LightUnshadowed : Detail.LightShadowed, room.Items[1].Tier);
            Assert.Equal(real ? Detail.LightGlow : Detail.LightUnshadowed, room.Items[2].Tier);
        }
        string root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
        var lib = ContentLoader.LoadObjects(root, ContentLoader.LoadBiomes(root).Select(b => b.Id).ToList());
        var rooms = Daylight.Templates(lib.Objects, PartShapes.Of(lib), out var starts, out _);
        var styles = new HashSet<int>();
        int key = 0;
        float most = 0f, least = float.MaxValue;
        var hlsl = File.ReadAllText(Path.Combine(root, "..", "unity", "Assets", "Viewer", "Shaders", "LocalLights.hlsl"));
        float Shader(string name) => float.Parse(Regex.Match(hlsl, $@"#define {name} ([\d.]+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        float wall = Shader("LOCAL_DOOR_WALL_M"), soft = Shader("LOCAL_DOOR_SOFT_M"), edge = Shader("LOCAL_ROOM_EDGE_M");
        Assert.Contains("float2 leave = (h.xz + LOCAL_DOOR_WALL_M - lamp.xz * sign(d.xz)) / max(abs(d.xz), 1e-4);", hlsl);
        Assert.Contains("float2 in2 = float2(a.w - distance(q.xz, a.xy), b.w - distance(q.xz, b.xy));", hlsl);
        Assert.Contains("float2 open = saturate(0.5 + min(in2, float2(a.z, b.z) - q.y) / LOCAL_DOOR_SOFT_M);", hlsl);
        Assert.Contains("return max(open.x, open.y) * saturate(1 + (q.y + h.y) / LOCAL_DOOR_SOFT_M);", hlsl);
        Assert.Contains("float2 over = abs(d.xy) - h.xz, face = over.x < over.y ? float2(0, sign(d.y)) : float2(sign(d.x), 0);", hlsl);
        Assert.Contains("float3 to = float3(d.x, 0.5 * (d.z - h.y), d.y) - p;", hlsl);
        Assert.Contains("float area = 2 * d.w * (d.z + h.y), d2 = dot(to, to), near = rsqrt(max(d2, 1e-4)), past = -dot(face, to.xz);", hlsl);
        Assert.Contains("float beam = LOCAL_DOOR_BEAM * lerp(LOCAL_DOOR_SLANT, 1, saturate(past * near)) * area / max(area + d2, 1e-4);", hlsl);
        Assert.Contains("return saturate(past / LOCAL_DOOR_SOFT_M) * beam * saturate((dot(n, to) * near + wrap) / (1 + wrap));", hlsl);
        Assert.Contains("[branch] if (within <= 0 && held.x + held.y > 0)", hlsl);
        Assert.Contains("(1 / (1 + 0.1 * dot(far, far)) + at.w)", File.ReadAllText(Path.Combine(root, "..", "unity", "Assets", "Viewer", "Shaders", "CaveSky.hlsl")));
        Assert.Equal(1f / (1f + 0.1f * 9f) + 2f, Daylight.Held(9f, 2f), 5);
        Assert.Equal(Shader("LOCAL_DOOR_BEAM"), Daylight.From(new RoomOpening { Nz = 1f, Area = 1f }, 0f, 0f, 0f), 5);
        Assert.Equal(0.5f * Shader("LOCAL_DOOR_BEAM") * Shader("LOCAL_DOOR_SLANT"), Daylight.From(new RoomOpening { Nz = 1f, Area = 1f }, 1f, 0f, 0f), 5);
        int spills = 0, behind = 0;
        foreach (var def in lib.Objects)
            for (int v = 0; v < Math.Max(1, def.Variants); v++, key++)
                for (int p = 0; p < def.Parts.Count; p++)
                {
                    var part = def.Parts[p];
                    if (!Structures.HasTemplate(part.Shape) || starts[key] == starts[key + 1]) continue;
                    var l = Structures.Layout(part.Shape, ObjectMeshes.Key(def.Id, p, v));
                    foreach (float size in new[] { def.Placement.SizeMinM, def.Placement.SizeMaxM })
                        foreach (var lamp in l.Lights.Where(x => x.Indoor != 0))
                        {
                            string at = $"{def.Id}/{v} at {size:F2}";
                            (float X, float Y, float Z) Put(float x, float y, float z) => (size * (part.OffsetX + part.ScaleX * x), size * (part.OffsetY + part.ScaleY * y), size * (part.OffsetZ + part.ScaleZ * z));
                            var (lx, ly, lz) = Put(lamp.X, lamp.Y, lamp.Z);
                            var o = new ObjectInstance { Qw = 1, Size = size, Variant = v };
                            int r = Enumerable.Range(starts[key], starts[key + 1] - starts[key]).FirstOrDefault(k => Daylight.Place(rooms[k], o).GapM(lx, ly, lz) <= 0f, -1);
                            Assert.True(r >= 0, $"{at}: a lamp outside every room");
                            var home = Daylight.Place(rooms[r], o);
                            home.Into(lx, ly, lz, out float fx, out float fy, out float fz);
                            var doors = Daylight.Doors(def, v, r - starts[key], rooms[r], fx, fy, fz);
                            var street = Structures.OuterDoors(part.Shape, ObjectMeshes.Key(def.Id, p, v)).Where(q => q.RoomA == r - starts[key]).ToArray();
                            Assert.True(doors.Count <= 2, $"{at}: {doors.Count} doors to the street in one room");
                            float k1 = home.Scale, hx = k1 * home.Hx, hy = k1 * home.Hy, hz = k1 * home.Hz;
                            fx *= k1; fy *= k1; fz *= k1;
                            float Spill(float wx, float wy, float wz)
                            {
                                home.Into(wx, wy, wz, out float px, out float py, out float pz);
                                px *= k1; py *= k1; pz *= k1;
                                if (Math.Abs(px) < hx + edge && Math.Abs(py) < hy + edge && Math.Abs(pz) < hz + edge) return 1f;
                                float dx = px - fx, dy = py - fy, dz = pz - fz;
                                float t = Math.Min((hx + wall - fx * Math.Sign(dx)) / Math.Max(Math.Abs(dx), 1e-4f), (hz + wall - fz * Math.Sign(dz)) / Math.Max(Math.Abs(dz), 1e-4f));
                                float qx = fx + t * dx, qy = fy + t * dy, qz = fz + t * dz, open = 0f;
                                foreach (var d in doors)
                                    open = Math.Max(open, Math.Clamp(0.5f + Math.Min(k1 * d.HalfW - MathF.Sqrt((qx - k1 * d.X) * (qx - k1 * d.X) + (qz - k1 * d.Z) * (qz - k1 * d.Z)), k1 * d.Top - qy) / soft, 0f, 1f));
                                return open * Math.Clamp(1f + (qy + hy) / soft, 0f, 1f);
                            }
                            float Fill(float px, float py, float pz, float nx, float ny, float nz)
                            {
                                float sum = 0f;
                                foreach (var d in doors)
                                {
                                    bool alongX = home.AlongX(d.X, d.Z);
                                    var o = new RoomOpening { X = k1 * d.X, Y = k1 * d.MidY(home), Z = k1 * d.Z, Nx = alongX ? 0f : Math.Sign(d.X), Nz = alongX ? Math.Sign(d.Z) : 0f, Area = 2f * k1 * k1 * d.HalfW * (d.Top + home.Hy) };
                                    float dx = o.X - px, dy = o.Y - py, dz = o.Z - pz, past = -dx * o.Nx - dz * o.Nz;
                                    sum += Math.Clamp(past / soft, 0f, 1f) * Daylight.From(o, px, py, pz) * Math.Clamp((nx * dx + ny * dy + nz * dz) / MathF.Sqrt(dx * dx + dy * dy + dz * dz), 0f, 1f);
                                }
                                return sum;
                            }
                            foreach (var d in doors)
                            {
                                bool alongX = home.AlongX(d.X, d.Z);
                                float face = Math.Sign(alongX ? d.Z : d.X), side = k1 * (alongX ? d.X : d.Z), away = k1 * Math.Abs(alongX ? d.Z : d.X), mid = k1 * d.MidY(home), half = k1 * d.HalfW;
                                float At(float to, float y, float reach, float ny, float outward) => alongX ? Fill(side + to, y, face * (away + reach), 0f, ny, face * outward) : Fill(face * (away + reach), y, side + to, face * outward, ny, 0f);
                                if (doors.Count == 1)
                                    for (float to = -3f; to <= 3f; to += 0.25f)
                                    {
                                        foreach (float y in new[] { -hy, mid, hy }) Assert.True(At(to, y, -0.01f, 1f, 0f) + At(to, y, -1f, 1f, 0f) == 0f, $"{at}: the room's light behind the wall of its door");
                                        Assert.True(At(to, mid + 1.5f, 0.01f, 0f, 1f) == 0f, $"{at}: the room's light on the wall over its door");
                                    }
                                Assert.True(At(0f, -hy, 1f, 1f, 0f) > 2f * At(0f, -hy, 3f, 1f, 0f), $"{at}: the light from the door does not fade");
                                Assert.True(At(0f, -hy, 1f, 1f, 0f) > 0.05f, $"{at}: {At(0f, -hy, 1f, 1f, 0f):F3} of the room's light 1 m before its door");
                                if (MathF.Sqrt((fx - k1 * d.X) * (fx - k1 * d.X) + (fz - k1 * d.Z) * (fz - k1 * d.Z)) > 5f) continue;
                                behind++;
                                float ex = home.Cos * (alongX ? d.X : d.X + face * 12f / k1) - home.Sin * (alongX ? d.Z + face * 12f / k1 : d.Z), ez = home.Sin * (alongX ? d.X : d.X + face * 12f / k1) + home.Cos * (alongX ? d.Z + face * 12f / k1 : d.Z);
                                var seen = home;
                                seen.X -= lx; seen.Y -= ly; seen.Z -= lz;
                                float eyeX = seen.X + k1 * ex, eyeZ = seen.Z + k1 * ez, range = 7f, open = LightBudget.Doorway(seen, d, range, eyeX, 0f, eyeZ);
                                Assert.True(open > LightBudget.Indoor(range, MathF.Sqrt(eyeX * eyeX + eyeZ * eyeZ)), $"{at}: a lit open door 12 m ahead scores {open:F2}, like a lamp behind walls");
                                Assert.Equal(0f, LightBudget.Doorway(seen, d, range, 2f * seen.X - eyeX, 0f, 2f * seen.Z - eyeZ));
                                Assert.Equal(0f, LightBudget.Doorway(seen, default, range, eyeX, 0f, eyeZ));
                            }
                            foreach (var d in l.Portals.Where(x => x.Kind == Structures.PortalDoor))
                            {
                                var (x, sill, z) = Put(d.X, d.Y - NoiseTextures.FromHalf(d.HalfH), d.Z);
                                float eye = sill + 1.6f, nx = MathF.Cos(MathF.PI / 8 * d.Facing), nz = MathF.Sin(MathF.PI / 8 * d.Facing);
                                float step = home.GapM(x, eye, z);
                                if (step > 1f) continue;
                                styles.Add(part.Shape);
                                float wide = size * part.ScaleX * NoiseTextures.FromHalf(d.HalfW), tall = 2f * size * part.ScaleY * NoiseTextures.FromHalf(d.HalfH), lampAway = (lx - x) * nx + (lz - z) * nz, lampSide = (lz - z) * nx - (lx - x) * nz;
                                float deep = home.GapM(x, ly, z);
                                Assert.True(Math.Abs(deep - wall) < 0.02f, $"{at}: a door {deep:F2} m out of the room box");
                                float Past(float to, float up, float reach)
                                {
                                    float t = 1f + reach / MathF.Sqrt(lampAway * lampAway + (to - lampSide) * (to - lampSide));
                                    return Spill(lx + t * (x - to * nz - lx), ly + t * (sill + up - ly), lz + t * (z + to * nx - lz));
                                }
                                bool Clear(float to)
                                {
                                    foreach (float into in new[] { -deep, deep })
                                        if (Math.Abs(to + (lampSide - to) * into / lampAway) > wide) return false;
                                    foreach (var leaf in Structures.OpenLeaves(part.Shape, ObjectMeshes.Key(def.Id, p, v)))
                                    {
                                        var (hingeX, _, hingeZ) = Put(leaf.hx, 0f, leaf.hz);
                                        var (endX, _, endZ) = Put(leaf.ex, 0f, leaf.ez);
                                        float Over(float ax, float az, float bx, float bz, float cx, float cz) => (bx - ax) * (cz - az) - (bz - az) * (cx - ax);
                                        float tx = x - to * nz, tz = z + to * nx;
                                        if (Over(lx, lz, tx, tz, hingeX, hingeZ) * Over(lx, lz, tx, tz, endX, endZ) < 0f && Over(hingeX, hingeZ, endX, endZ, lx, lz) * Over(hingeX, hingeZ, endX, endZ, tx, tz) < 0f) return false;
                                    }
                                    return true;
                                }
                                bool passes = false;
                                foreach (float reach in street.Any(q => q.X == d.X && q.Z == d.Z) ? new[] { 0.5f, 1.5f, 3f } : Array.Empty<float>())
                                {
                                    for (float to = -wide - 0.5f; to <= wide + 0.5f; to += 0.05f)
                                    {
                                        int clear = Enumerable.Range(-8, 17).Count(i => Clear(to + 0.125f * i * (soft + 0.02f * Math.Abs((lampSide - to) / lampAway))));
                                        float lit = Past(to, 0f, reach);
                                        Assert.True(clear < 17 || lit > 0.9f, $"{at}: dark ground {reach} m before the open door, {to:F2} m from its middle");
                                        Assert.True(clear > 0 || lit == 0f, $"{at}: light through the wall or the door leaf {to:F2} m from the middle of the door, {reach} m past it");
                                        passes |= clear == 17;
                                    }
                                    Assert.True(Past(0f, tall + 2f * soft, reach) == 0f, $"{at}: light through the wall over the door");
                                }
                                if (passes) spills++;
                                bool Lit(float gap, byte target)
                                {
                                    var one = LightBudget.Slot.Fresh;
                                    one.Wanted = Detail.LightShadowed;
                                    one.Target = target;
                                    LightBudget.FromOutside(ref one, 1f, gap);
                                    return one.Wanted <= Detail.LightUnshadowed;
                                }
                                float by = Walk.Radius + 0.25f * size * part.ScaleX * l.RoomUnit, past = Math.Max(home.GapM(x + by * nx, eye, z + by * nz), home.GapM(x - by * nx, eye, z - by * nz));
                                Assert.True(Lit(step, Detail.LightEmissive), $"{at}: unlit on the doorstep, {step:F2} m from the room");
                                Assert.False(Lit(past, Detail.LightShadowed), $"{at}: lit for a passer-by {past:F2} m from the room");
                                least = Math.Min(least, past); most = Math.Max(most, step);
                            }
                        }
                }
        Assert.True(spills >= 200, $"{spills} street doors before a lamp");
        Assert.True(behind >= 150, $"{behind} street doors with a lamp close behind");
        Assert.True(styles.Count >= 4, $"doors of {styles.Count} building shapes, step {most} past {least}");
    }

    [Fact]
    public void HeldTiersAreStickyAgainstSmallReshuffles()
    {
        var s = Make(2);
        var caps = new LightBudget.Caps(1, 0, 4);
        Run(ref s, caps, 60);
        Assert.Equal(Detail.LightShadowed, s.Items[0].Tier);
        s.Items[1].Pixels = s.Items[0].Pixels * 1.1f;
        Run(ref s, caps, 60);
        Assert.Equal(Detail.LightShadowed, s.Items[0].Tier);
        s.Items[1].Pixels = s.Items[0].Pixels * 1.3f;
        Run(ref s, caps, 1);
        Assert.Equal(Detail.LightShadowed, s.Items[1].Target);
        Assert.Equal(Detail.LightGlow, s.Items[1].Tier);
        Assert.Equal(Detail.LightGlow, s.Items[0].Tier);
        Run(ref s, caps, 60);
        Assert.Equal(Detail.LightShadowed, s.Items[1].Tier);
    }

    [Fact]
    public void SwapsCrossfadeAndNeverExceedTheCapMidFade()
    {
        var s = Make(2);
        var caps = new LightBudget.Caps(0, 1, 4);
        Run(ref s, caps, 60);
        Assert.Equal(Detail.LightUnshadowed, s.Items[0].Tier);
        s.Items[1].Pixels = s.Items[0].Pixels * 3f;
        float lastReal = s.Items[0].RealWeight, lastGlow = s.Items[0].GlowWeight;
        for (int f = 0; f < 120; f++)
        {
            Run(ref s, caps, 1);
            float real = s.Items[0].RealWeight, glow = s.Items[0].GlowWeight;
            Assert.True(lastReal - real <= 0.05f && real <= lastReal);
            Assert.True(glow - lastGlow <= 0.05f && glow >= lastGlow);
            Assert.All(s.Items, x => Assert.Equal(1f, x.RealWeight + LightBudget.Spill(x, x.Pixels, 0f), 5));
            lastReal = real;
            lastGlow = glow;
        }
        Assert.Equal(Detail.LightGlow, s.Items[0].Tier);
        Assert.Equal(Detail.LightUnshadowed, s.Items[1].Tier);
        Assert.Equal(1f, s.Items[1].RealWeight);
        Assert.Equal(0f, s.Items[0].RealWeight);
        float dark = s.Items[0].Pixels;
        Assert.Equal((1f, 0f, 0f), (LightBudget.Spill(s.Items[0], dark, LightBudget.SpillSunFull), LightBudget.Spill(s.Items[0], dark, LightBudget.SpillSunOut), LightBudget.Spill(s.Items[0], dark / LightBudget.SpillShare, 0f)));
        Assert.InRange(LightBudget.Spill(s.Items[0], dark / 0.75f, 0f), 0.4f, 0.6f);
        var near = Make(20);
        near.Items[19].Wanted = Detail.LightEmissive;
        caps = new LightBudget.Caps(2, 12, 48);
        Run(ref near, caps, 120);
        near.Items[19].Pixels = 5000f;
        near.Items[19].Wanted = Detail.LightShadowed;
        for (int f = 0; f < 120; f++)
        {
            Run(ref near, caps, 1);
            Assert.Equal(0f, near.Items[19].Glow);
            if (Array.TrueForAll(near.Items, x => x.Settled)) Assert.Equal(1f, near.Items[19].ShadowWeight);
        }
        Assert.All(near.Items, x => Assert.True(x.Settled));
        Assert.Equal(1f, near.Items[19].RealWeight);
        Assert.Equal(1f, near.Items[19].ShadowWeight);
        foreach (int fires in new[] { 1, 3 })
        {
            var town = Make(62 + fires);
            for (int i = 0; i < fires; i++) (town.Items[i].Wanted, town.Items[i].Pixels) = (Detail.LightGlow, 5000f - i);
            Run(ref town, caps, 120);
            Assert.Equal((14, 48), (town.Items.Count(x => x.Real >= 1f), town.Items.Count(x => x.Glow >= 1f)));
            for (int i = 0; i < fires; i++) town.Items[i].Wanted = Detail.LightShadowed;
            for (int f = 0; f < 180; f++)
            {
                var old = (LightBudget.Slot[])town.Items.Clone();
                Run(ref town, caps, 1);
                for (int i = 0; i < town.Items.Length; i++)
                {
                    var (x, y) = (old[i], town.Items[i]);
                    Assert.True(Math.Abs(x.RealWeight - y.RealWeight) <= 0.05f && Math.Abs(x.GlowWeight - y.GlowWeight) <= 0.05f, $"light {i} jumped at frame {f}");
                    if (i < fires) Assert.True(y.RealWeight >= x.RealWeight && y.RealWeight + y.GlowWeight >= 0.95f, $"fire {i} dimmed at frame {f}");
                    else if (i < 14) Assert.Equal(1f, y.Real);
                }
            }
            Assert.All(town.Items, x => Assert.True(x.Settled));
            for (int i = 0; i < town.Items.Length; i++) Assert.Equal(i < 2 ? Detail.LightShadowed : i < 14 ? Detail.LightUnshadowed : i < 62 ? Detail.LightGlow : Detail.LightEmissive, town.Items[i].Tier);
        }
        var walk = Make(61);
        for (int i = 1; i < 61; i++) (walk.Items[i].Wanted, walk.Items[i].Pixels) = (Detail.LightGlow, 200f - i);
        float was = 0f, step = 1.5f / 60f / Detail.CrossfadeSeconds + 1e-4f;
        int turns = 0, before = 0;
        for (int f = 0; f < 1600; f++)
        {
            float away = f < 800 ? Math.Max(15f - f * 0.025f, 1f) : Math.Min(1f + (f - 800) * 0.025f, 15f);
            walk.Items[0].Pixels = 5000f / away;
            walk.Items[0].Wanted = Detail.LightShadowed;
            LightBudget.FromOutside(ref walk.Items[0], 1f, away - 7f);
            Run(ref walk, new LightBudget.Caps(2, 12, 48), 1);
            float real = walk.Items[0].RealWeight;
            if (f > 60) Assert.InRange(real + walk.Items[0].GlowWeight, 0.95f, 1.05f);
            Assert.True(Math.Abs(real - was) <= step, $"{away:F2} m: {was:F3} to {real:F3}");
            int turn = Math.Sign(real - was);
            if (turn != 0 && turn != before) { turns++; before = turn; }
            was = real;
            if (f == 0 || f == 1599) Assert.Equal(0f, real);
            if (f == 700) Assert.Equal(1f, real);
        }
        Assert.Equal(2, turns);
    }

    [Fact]
    public void NoCapsLeavesEveryLightAtItsScreenSizeTier()
    {
        var s = Make(40);
        var c = Run(ref s, LightBudget.Caps.None, 2);
        Assert.Equal(40, c.Shadowed);
        var street = Make(2);
        street.Items[1] = street.Items[0];
        street.Items[0].Importance *= LightBudget.Indoor(6f, 12f);
        Run(ref street, new LightBudget.Caps(0, 1, 4), 2);
        Assert.Equal(Detail.LightUnshadowed, street.Items[1].Tier);
        Assert.Equal(1f, LightBudget.Indoor(6f, 5f));
        Assert.Equal(0.25f, LightBudget.Indoor(6f, 12f), 5);
        var house = new RoomLight { Hx = 3f, Hy = 1.4f, Hz = 3f, Cos = 1f, Scale = 1f };
        var door = new RoomDoor { Z = 3.14f, Top = 0.6f, HalfW = 0.4f };
        var row = Make(2);
        row.Items[1] = row.Items[0];
        row.Items[0].Importance *= LightBudget.Indoor(7f, 15f);
        row.Items[1].Importance *= Math.Max(LightBudget.Indoor(7f, 15f), LightBudget.Doorway(house, door, 7f, 0f, 0f, 15f));
        Run(ref row, new LightBudget.Caps(0, 1, 4), 2);
        Assert.Equal(Detail.LightUnshadowed, row.Items[1].Tier);
        Assert.Equal(1, row.Items.Count(x => x.Tier == Detail.LightUnshadowed));
        var a = Make(40);
        var b = Make(40);
        Run(ref a, new LightBudget.Caps(2, 12, 16), 30);
        Run(ref b, new LightBudget.Caps(2, 12, 16), 30);
        Assert.Equal(a.Items, b.Items);
    }
}
