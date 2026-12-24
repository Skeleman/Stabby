using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class CreatureSegmentDef
    {
        public const int ToneBase = 0, ToneAccent = 1, ToneDark = 2;
        public static readonly string[] ToneNames = { "base", "accent", "dark" };

        public float Length, RadiusStart, RadiusEnd, Flatten = 1, Cap = 1;
        public int Tone;
        public float Belly, Rump, Tip;
        public float[] Idle = new float[3], Reach = new float[3], Push = new float[3], Lift = new float[3];
        public float[] RunReach = new float[3], RunPush = new float[3], RunLift = new float[3], Alert = new float[3], Graze = new float[3];
    }

    public sealed class CreaturePartDef
    {
        public const int Leg = 0, Neck = 1, Head = 2, Tail = 3, Ear = 4, Eye = 5, Rigid = 6, Tentacle = 7, Wing = 8, Torso = 9;
        public static readonly string[] RoleNames = { "leg", "neck", "head", "tail", "ear", "eye", "rigid", "tentacle", "wing" };
        public static readonly string[] CoveringNames = { "feather", "membrane" };
        public const int ChainMax = 16, WingMax = 4, Feather = 0, Membrane = 1;

        public string Id;
        public int Role;
        public List<CreatureSegmentDef> Segments = new List<CreatureSegmentDef>();
        public float CurlBias, CurlSwing, CurlSpeed, CurlWave, CurlRun;

        public void AddWing(int count, float span, float chordRoot, float chordTip, int covering, float thickness, int tone, float fold, float sweep, float open)
        {
            bool feather = covering == Feather;
            var none = new float[3];
            for (int i = 0; i < count; i++)
            {
                float a = (float)i / count, b = (float)(i + 1) / count;
                bool tip = i == count - 1;
                var folded = feather
                    ? (i == 0 ? new[] { 0, 85 * fold, -70 * fold } : new[] { 0, (i % 2 == 1 ? -165 : 165) * fold, 0 })
                    : (i == 0 ? new[] { 80 * fold, 0, 0 } : new[] { 10 * fold, 0, 0 });
                var spread = i == 0 ? new float[] { -8, -5, 0 } : new[] { 0, sweep, 0 };
                var alert = new float[3];
                for (int k = 0; k < 3; k++) alert[k] = folded[k] + (spread[k] - folded[k]) * open;
                Segments.Add(new CreatureSegmentDef
                {
                    Length = span / count, RadiusStart = 0.5f * (chordRoot + (chordTip - chordRoot) * a), RadiusEnd = 0.5f * (chordRoot + (chordTip - chordRoot) * b),
                    Flatten = thickness, Tone = tone, Cap = tip ? 1 : 0.3f, Tip = feather && tip ? 1 : 0,
                    Idle = folded, Reach = folded, Push = folded, Lift = none, Graze = folded, Alert = alert,
                    RunReach = spread, RunPush = spread, RunLift = none,
                });
            }
        }

        public void AddChain(int count, float length, float radiusStart, float radiusEnd, float flatten, int tone, float[] idle)
        {
            for (int i = 0; i < count; i++)
            {
                float a = (float)i / count, b = (float)(i + 1) / count;
                var pose = idle ?? new float[3];
                Segments.Add(new CreatureSegmentDef
                {
                    Length = length / count, RadiusStart = radiusStart + (radiusEnd - radiusStart) * a, RadiusEnd = radiusStart + (radiusEnd - radiusStart) * b,
                    Flatten = flatten, Tone = tone, Tip = i == count - 1 ? 1 : 0,
                    Idle = pose, Reach = pose, Push = pose, Lift = pose, RunReach = pose, RunPush = pose, RunLift = pose, Alert = pose, Graze = pose,
                });
            }
        }
    }

    public sealed class CreatureSlot
    {
        public string Part, Parent;
        public int Segment;
        public float[] Socket = new float[3], Direction = new float[3];
        public bool Mirror;
        public float Phase, MirrorPhase, RunPhase, RunMirrorPhase, Scale = 1;
        public bool Adult;
    }

    public sealed class CreatureTorsoDef
    {
        public float Length = 1, Radius = 0.2f, Taper = 1, Flatten = 1;
        public float Haunch, Waist, Hump;
        public float[] Socket = new float[3], Direction = new float[3];
    }

    public sealed class CreatureDef
    {
        public string Id, Name;
        public List<string> Biomes = new List<string>();
        public float Length = 1, Radius = 0.2f, Taper = 1, Flatten = 1;
        public float Haunch, Waist, Hump;
        public uint Base, Accent, Dark;
        public float SizeMin = 1, SizeMax = 1, WalkSpeed = 1, Jitter, MaxSlope = 30;
        public int HerdMin = 1, HerdMax = 1;
        public float HerdChance, YoungShare, YoungSize = 1;
        public float CoatShade = 0.12f, CoatWarm = 0.05f, AccentShade = 0.05f, DarkShade = 0.1f;
        public float AlertPixels = 25.7f, FleePixels = 46.8f, CalmPixels = 14.7f, RunSpeed = 6.5f, RunStride = 2.4f, Dart;
        public float SpawnPixels = 4.32f, FadePixels = 6.48f, ShadowPixels = 32.4f, IkPixels = 64.8f, AnimPixels = 10.8f, ThinkPixels = 10.8f, LowPixels = 32.4f, SkinPixels = 48.6f, ShadowCascadePixels = 64.8f;
        public CreatureDrives Drives = new CreatureDrives { Hunger = DriveDef.Of(240, 0.6f, 30), Thirst = DriveDef.Of(600, 0.7f, 20), Rest = DriveDef.Of(900, 0.8f, 60) };
        public List<CreatureSlot> Slots = new List<CreatureSlot>();
        public List<CreatureTorsoDef> Torso = new List<CreatureTorsoDef>();
        public string HandParent;
        public float[] HandSocket;

        public Detail.Rule Rule() => new Detail.Rule(new Detail.Thresholds(LowPixels, FadePixels, FadePixels), ShadowCascadePixels, ShadowPixels,
            new Detail.Thresholds(IkPixels, AnimPixels, AnimPixels), new Detail.Thresholds(Detail.Never, Detail.Never, Detail.Never));
    }

    public sealed class CreatureShape
    {
        public float Length, RadiusStart, RadiusEnd, Flatten = 1, Cap = 1;
        public int Tone;
        public float Belly, Rump, Tip;
        public float Haunch, Waist, Hump;
        public bool Trunk;
        public bool Sphere => Length <= 0;
    }

    public sealed class CreatureLibrary
    {
        public List<CreaturePartDef> Parts = new List<CreaturePartDef>();
        public List<CreatureDef> Bodies = new List<CreatureDef>();

        public void AddShadows(ref Detail.ShadowSpan span, float pixelsPerMetre, float quality)
        {
            foreach (var b in Bodies) span.Add(b.Length * b.SizeMax, b.Rule(), pixelsPerMetre, quality);
        }

        public CreaturePartDef Part(string id)
        {
            foreach (var p in Parts) if (p.Id == id) return p;
            return null;
        }

        public CreatureDef Body(string id)
        {
            foreach (var b in Bodies) if (b.Id == id) return b;
            return null;
        }

        public static List<string> Validate(CreatureLibrary lib, IReadOnlyList<string> biomeIds)
        {
            var errors = new List<string>();
            var ids = new HashSet<string>();
            foreach (var p in lib.Parts)
            {
                if (string.IsNullOrEmpty(p.Id) || !ids.Add(p.Id)) errors.Add("part id \"" + p.Id + "\" is empty or repeated");
                if (p.Role < 0) errors.Add(p.Id + ": unknown role");
                if (p.Segments.Count == 0) errors.Add(p.Id + ": needs at least one segment");
                if (p.Role == CreaturePartDef.Leg && p.Segments.Count < 2) errors.Add(p.Id + ": a leg needs two segments for its knee");
                if (p.Role == CreaturePartDef.Tentacle && p.Segments.Count < 3) errors.Add(p.Id + ": a tentacle needs three segments to curl");
                if (p.Role == CreaturePartDef.Wing && (p.Segments.Count < 2 || p.Segments.Count > CreaturePartDef.WingMax)) errors.Add(p.Id + ": a wing needs 2.." + CreaturePartDef.WingMax + " segments to fold");
                if (p.Segments.Count > CreaturePartDef.ChainMax) errors.Add(p.Id + ": more than " + CreaturePartDef.ChainMax + " segments");
                if (Math.Abs(p.CurlBias) > 1.6f || p.CurlSwing < 0 || p.CurlSwing > 1.6f || p.CurlSpeed < 0 || p.CurlSpeed > 30 || p.CurlWave < 0 || p.CurlWave > 3 || p.CurlRun < 0 || p.CurlRun > 1.6f)
                    errors.Add(p.Id + ": curl out of range (bias/swing/run within 90 degrees, speed 0..30, wave 0..3)");
                for (int i = 0; i < p.Segments.Count; i++)
                {
                    var s = p.Segments[i];
                    string at = p.Id + " segment " + i;
                    if (s.Length < 0 || s.Length > 3) errors.Add(at + ": length out of 0..3");
                    if (s.RadiusStart <= 0 || s.RadiusEnd <= 0 || s.RadiusStart > 1 || s.RadiusEnd > 1) errors.Add(at + ": radius out of (0, 1]");
                    if (s.Flatten <= 0 || s.Flatten > 3) errors.Add(at + ": flatten out of (0, 3]");
                    if (s.Cap <= 0 || s.Cap > 1) errors.Add(at + ": cap out of (0, 1]");
                    if (s.Tone < 0) errors.Add(at + ": unknown tone");
                    if (s.Belly < 0 || s.Belly > 1 || s.Rump < 0 || s.Rump > 1 || s.Tip < 0 || s.Tip > 1) errors.Add(at + ": belly/rump/tip out of 0..1");
                    if (s.Idle.Length != 3 || s.Reach.Length != 3 || s.Push.Length != 3 || s.Lift.Length != 3
                        || s.RunReach.Length != 3 || s.RunPush.Length != 3 || s.RunLift.Length != 3 || s.Alert.Length != 3 || s.Graze.Length != 3) errors.Add(at + ": poses need 3 angles");
                }
            }
            var bodyIds = new HashSet<string>();
            if (lib.Bodies.Count > CreaturePlan.MaxBodies) errors.Add("more than " + CreaturePlan.MaxBodies + " creature bodies");
            foreach (var b in lib.Bodies)
            {
                int bodyErrors = errors.Count;
                if (string.IsNullOrEmpty(b.Id) || !bodyIds.Add(b.Id)) errors.Add("body id \"" + b.Id + "\" is empty or repeated");
                foreach (var biome in b.Biomes)
                    if (biomeIds != null && !Contains(biomeIds, biome)) errors.Add(b.Id + ": unknown biome \"" + biome + "\"");
                CheckTrunk(errors, b.Id + ": body", b.Length, b.Radius, b.Taper, b.Flatten, b.Haunch, b.Waist, b.Hump);
                for (int t = 0; t < b.Torso.Count; t++)
                {
                    var td = b.Torso[t];
                    CheckTrunk(errors, b.Id + ": torso " + t, td.Length, td.Radius, td.Taper, td.Flatten, td.Haunch, td.Waist, td.Hump);
                    if (td.Socket.Length != 3 || td.Direction.Length != 3) errors.Add(b.Id + ": torso " + t + " socket/direction need 3 numbers");
                }
                if (b.SizeMin <= 0 || b.SizeMax < b.SizeMin) errors.Add(b.Id + ": size range is empty");
                if (b.HerdMin < 1 || b.HerdMax < b.HerdMin) errors.Add(b.Id + ": herd range is empty");
                if (b.HerdMax > CreaturePlan.MaxHerd) errors.Add(b.Id + ": herd above " + CreaturePlan.MaxHerd);
                if (b.HerdChance < 0 || b.HerdChance > 1) errors.Add(b.Id + ": herdChance out of 0..1");
                if (!(b.YoungShare >= 0 && b.YoungShare <= 0.5f)) errors.Add(b.Id + ": youngShare out of 0..0.5");
                if (!(b.YoungSize >= 0.3f && b.YoungSize <= 1)) errors.Add(b.Id + ": youngSize out of 0.3..1");
                if (!(b.SpawnPixels > 0 && b.SpawnPixels < b.FadePixels)) errors.Add(b.Id + ": spawnPixels must be positive and below fadePixels");
                if (b.WalkSpeed <= 0) errors.Add(b.Id + ": walkSpeed must be positive");
                if (!(b.MaxSlope >= 5 && b.MaxSlope <= 60)) errors.Add(b.Id + ": maxSlope out of 5..60 degrees");
                if (!(b.RunSpeed > b.WalkSpeed)) errors.Add(b.Id + ": runSpeed must be above walkSpeed");
                if (!(b.RunStride > 0)) errors.Add(b.Id + ": runStride must be positive");
                if (!(b.Dart >= 0 && b.Dart <= 60)) errors.Add(b.Id + ": dart out of 0..60 degrees");
                if (!(b.AlertPixels > 0 && b.FleePixels > b.AlertPixels)) errors.Add(b.Id + ": fleePixels must be above alertPixels");
                if (!(b.CalmPixels <= b.AlertPixels * (1f - Detail.Hysteresis))) errors.Add(b.Id + ": calmPixels must clear alertPixels by the hysteresis");
                if (!(b.CalmPixels > b.SpawnPixels)) errors.Add(b.Id + ": calmPixels must stay above spawnPixels");
                if (b.Jitter < 0 || b.Jitter > 0.25f) errors.Add(b.Id + ": jitter out of 0..0.25");
                if (!(b.CoatShade >= 0 && b.CoatShade <= 0.3f && b.AccentShade >= 0 && b.AccentShade <= 0.3f && b.DarkShade >= 0 && b.DarkShade <= 0.3f))
                    errors.Add(b.Id + ": coat shade out of 0..0.3");
                if (!(b.CoatWarm >= 0 && b.CoatWarm <= 0.15f)) errors.Add(b.Id + ": coat warm out of 0..0.15");
                if (!(b.FadePixels > 0 && b.AnimPixels > b.FadePixels && b.ShadowPixels > b.FadePixels && b.IkPixels > b.AnimPixels))
                    errors.Add(b.Id + ": detail pixels must rise fade < anim < ik and fade < shadow");
                if (!(b.ShadowCascadePixels >= b.ShadowPixels)) errors.Add(b.Id + ": shadowCascadePixels must not sit below shadowPixels");
                if (!(b.LowPixels >= 2 * b.FadePixels)) errors.Add(b.Id + ": lowPixels must be at least twice fadePixels");
                if (!(b.SkinPixels > b.LowPixels)) errors.Add(b.Id + ": skinPixels must be above lowPixels");
                if (!(b.ThinkPixels > b.SpawnPixels)) errors.Add(b.Id + ": thinkPixels must stay above spawnPixels");
                for (int d = 0; d < Drives.Count; d++)
                {
                    var drive = b.Drives[d];
                    if (!(drive.Fill >= 10 && drive.Fill <= 86400 && drive.Sate >= 1 && drive.Sate <= 3600)) errors.Add(b.Id + ": drive " + d + " fillSeconds or sateSeconds out of range");
                    if (!(drive.Threshold > Drives.Done && drive.Threshold < 1)) errors.Add(b.Id + ": drive " + d + " threshold out of (" + Drives.Done + ", 1)");
                }
                var seen = new List<string>();
                foreach (var s in b.Slots)
                {
                    var part = lib.Part(s.Part);
                    if (part == null) errors.Add(b.Id + ": slot names unknown part \"" + s.Part + "\"");
                    if (s.Parent != null && !seen.Contains(s.Parent)) errors.Add(b.Id + ": slot " + s.Part + " hangs from \"" + s.Parent + "\", not an earlier slot");
                    if (s.Socket.Length != 3 || s.Direction.Length != 3) errors.Add(b.Id + ": slot " + s.Part + " socket/direction need 3 numbers");
                    if (s.Scale <= 0) errors.Add(b.Id + ": slot " + s.Part + " scale must be positive");
                    if (s.Segment < 0 || s.Segment > b.Torso.Count) errors.Add(b.Id + ": slot " + s.Part + " segment out of 0.." + b.Torso.Count);
                    if (s.Segment != 0 && s.Parent != null) errors.Add(b.Id + ": slot " + s.Part + " names both a segment and a parent");
                    if (part != null && part.Role == CreaturePartDef.Leg && s.Parent != null) errors.Add(b.Id + ": leg " + s.Part + " must hang from the body");
                    seen.Add(s.Part);
                }
                if (b.HandParent != null && (!seen.Contains(b.HandParent) || b.HandSocket == null || b.HandSocket.Length != 3)) errors.Add(b.Id + ": hand must name a slot part and a 3-number socket");
                if (errors.Count == bodyErrors)
                {
                    var rig = CreatureBody.Assemble(b, lib, 1);
                    if (rig.Segments.Count > CreatureBody.SegmentCap || rig.Parts.Count > CreatureBody.PartCap)
                        errors.Add(b.Id + ": rig has " + rig.Segments.Count + " segments and " + rig.Parts.Count + " parts, above the animation caps " + CreatureBody.SegmentCap + "/" + CreatureBody.PartCap);
                }
            }
            return errors;
        }

        static void CheckTrunk(List<string> errors, string at, float length, float radius, float taper, float flatten, float haunch, float waist, float hump)
        {
            if (length <= 0 || radius <= 0 || taper <= 0 || flatten <= 0) errors.Add(at + " length, radius, taper and flatten must be positive");
            else if (length < 2 * radius * Math.Max(1, taper)) errors.Add(at + " shorter than its ends");
            if (haunch < 0 || haunch > 0.5f || waist < 0 || waist > 0.5f || hump < 0 || hump > 0.5f) errors.Add(at + " haunch, waist and hump out of 0..0.5");
        }

        static bool Contains(IReadOnlyList<string> list, string s)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == s) return true;
            return false;
        }
    }

    public sealed class CreaturePartInstance
    {
        public int Parent, Role, FirstSegment, SegmentCount;
        public float SocketX, SocketY, SocketZ;
        public float RestX, RestY, RestZ;
        public float Phase, RunPhase, Side;
        public float CurlBias, CurlSwing, CurlSpeed, CurlWave, CurlRun;
    }

    public sealed class CreatureSegmentInstance
    {
        public int Shape;
        public float Length, Radius, Flatten;
        public float[] Idle = new float[3], Reach = new float[3], Push = new float[3], Lift = new float[3];
        public float[] RunReach = new float[3], RunPush = new float[3], RunLift = new float[3], Alert = new float[3], Graze = new float[3];
    }

    public sealed class CreatureBody
    {
        public const float Radians = 0.017453292f;
        public const int SegmentCap = 64, PartCap = 32;

        public float Size, Length, RearRadius, FrontRadius, Flatten, WalkSpeed;
        public float[] Base = new float[3], Accent = new float[3], Dark = new float[3];
        public CreatureSegmentInstance Trunk;
        public List<CreaturePartInstance> Parts = new List<CreaturePartInstance>();
        public List<CreatureSegmentInstance> Segments = new List<CreatureSegmentInstance>();

        public static List<CreatureShape> Shapes(CreatureDef def, CreatureLibrary lib)
        {
            var shapes = new List<CreatureShape> { TorsoShape(def.Length, def.Radius, def.Taper, def.Flatten, def.Haunch, def.Waist, def.Hump) };
            foreach (var id in UsedParts(def))
                foreach (var s in lib.Part(id).Segments)
                    shapes.Add(new CreatureShape { Length = s.Length, RadiusStart = s.RadiusStart, RadiusEnd = s.RadiusEnd, Flatten = s.Flatten, Cap = s.Cap, Tone = s.Tone, Belly = s.Belly, Rump = s.Rump, Tip = s.Tip });
            foreach (var t in def.Torso) shapes.Add(TorsoShape(t.Length, t.Radius, t.Taper, t.Flatten, t.Haunch, t.Waist, t.Hump));
            return shapes;
        }

        static CreatureShape TorsoShape(float length, float radius, float taper, float flatten, float haunch, float waist, float hump)
        {
            float rear = radius * taper;
            return new CreatureShape { Length = Math.Max(0, length - rear - radius), RadiusStart = rear, RadiusEnd = radius, Flatten = flatten, Belly = 1, Rump = 1, Haunch = haunch, Waist = waist, Hump = hump, Trunk = true };
        }

        static List<string> UsedParts(CreatureDef def)
        {
            var used = new List<string>();
            foreach (var s in def.Slots) if (!used.Contains(s.Part)) used.Add(s.Part);
            return used;
        }

        static void Gait(CreatureDef def, ref Rng rng, out float size, out float thick, out float walk)
        {
            size = rng.Range(def.SizeMin, def.SizeMax);
            thick = 1 + rng.Range(-def.Jitter, def.Jitter);
            walk = def.WalkSpeed * (1 + rng.Range(-def.Jitter, def.Jitter));
        }

        public static float WalkSpeedFor(CreatureDef def, ulong seed)
        {
            var rng = Rng.Stream(seed, "creature-body");
            Gait(def, ref rng, out _, out _, out float walk);
            return walk;
        }

        public const float AdultAge = 1, YoungAgeMin = 0.15f, YoungAgeMax = 0.45f, YoungHead = 0.35f, YoungLeg = 0.3f, YoungNeck = 0.3f, AdultOnly = 0.05f;

        public static float Youth(float age) => age >= AdultAge ? 0 : Math.Min(1, (AdultAge - age) / (AdultAge - YoungAgeMin * 2));

        public static float AgeScale(CreatureDef def, float age) => 1 - (1 - def.YoungSize) * Youth(age);

        public static CreatureBody Assemble(CreatureDef def, CreatureLibrary lib, ulong seed, float age = AdultAge)
        {
            var rng = Rng.Stream(seed, "creature-body");
            var used = UsedParts(def);
            var firstShape = new int[used.Count];
            int nextShape = 1;
            for (int i = 0; i < used.Count; i++) { firstShape[i] = nextShape; nextShape += lib.Part(used[i]).Segments.Count; }

            Gait(def, ref rng, out float size, out float thick, out float walk);
            float youth = Youth(age);
            size *= AgeScale(def, age);
            var body = new CreatureBody
            {
                Size = size, Length = def.Length * size, RearRadius = def.Radius * def.Taper * size * thick, FrontRadius = def.Radius * size * thick,
                Flatten = def.Flatten, WalkSpeed = walk,
            };
            float shade = 1 + rng.Range(-def.CoatShade, def.CoatShade), warm = rng.Range(-def.CoatWarm, def.CoatWarm);
            Tint(def.Base, shade, warm, body.Base);
            Tint(def.Accent, 1 + rng.Range(-def.AccentShade, def.AccentShade), warm * 0.5f, body.Accent);
            Tint(def.Dark, 1 + rng.Range(-def.DarkShade, def.DarkShade), 0, body.Dark);
            body.Trunk = new CreatureSegmentInstance { Shape = 0, Length = Math.Max(0, body.Length - body.RearRadius - body.FrontRadius), Radius = size * thick, Flatten = def.Flatten };

            float half = body.Length * 0.5f;
            var torso = new int[def.Torso.Count];
            for (int t = 0; t < def.Torso.Count; t++)
            {
                var td = def.Torso[t];
                float sx = td.Socket[0], sy = td.Socket[1], sz = td.Socket[2];
                int parent = t == 0 ? -1 : torso[t - 1];
                if (t == 0) RootSocket(body.RearRadius, body.FrontRadius, def.Flatten, half, ref sx, ref sy, ref sz);
                else { var up = def.Torso[t - 1]; TorsoSocket(up, size * thick, up.Length * size, ref sx, ref sy, ref sz); }
                float lt = td.Length * size, rear = td.Radius * td.Taper * size * thick, front = td.Radius * size * thick;
                torso[t] = body.Parts.Count;
                body.Parts.Add(new CreaturePartInstance
                {
                    Parent = parent, Role = CreaturePartDef.Torso, FirstSegment = body.Segments.Count, SegmentCount = 1,
                    SocketX = sx, SocketY = sy, SocketZ = sz,
                    RestX = td.Direction[0] * Radians, RestY = td.Direction[1] * Radians, RestZ = td.Direction[2] * Radians, Side = 1,
                });
                body.Segments.Add(new CreatureSegmentInstance { Shape = nextShape + t, Length = Math.Max(0, lt - rear - front), Radius = size * thick, Flatten = td.Flatten });
            }
            var copies = new List<List<int>>();
            var grows = new float[def.Slots.Count];
            for (int si = 0; si < def.Slots.Count; si++)
            {
                var slot = def.Slots[si];
                var part = lib.Part(slot.Part);
                float stretch = 1 + rng.Range(-def.Jitter, def.Jitter);
                float inherited = 1;
                var parents = new List<int>();
                if (slot.Parent == null) parents.Add(slot.Segment == 0 ? -1 : torso[slot.Segment - 1]);
                else
                    for (int k = si - 1; k >= 0; k--)
                        if (def.Slots[k].Part == slot.Parent) { parents.AddRange(copies[k]); inherited = grows[k]; break; }
                float grow = part.Role == CreaturePartDef.Head ? inherited * (1 + YoungHead * youth) : inherited;
                grows[si] = grow;
                float scale = size * slot.Scale * grow * (slot.Adult && youth > 0 ? AdultOnly : 1);
                float reach = part.Role == CreaturePartDef.Leg ? 1 + YoungLeg * youth : part.Role == CreaturePartDef.Neck ? 1 - YoungNeck * youth : 1;
                var made = new List<int>();
                foreach (var parent in parents)
                {
                    bool onTrunk = parent < 0 || body.Parts[parent].Role == CreaturePartDef.Torso;
                    float parentSide = onTrunk ? 1 : body.Parts[parent].Side;
                    int sides = slot.Mirror && onTrunk ? 2 : 1;
                    for (int m = 0; m < sides; m++)
                    {
                        float side = onTrunk ? (m == 0 ? 1 : -1) : parentSide;
                        float sx = slot.Socket[0], sy = slot.Socket[1], sz = slot.Socket[2];
                        if (parent < 0) RootSocket(body.RearRadius, body.FrontRadius, def.Flatten, half, ref sx, ref sy, ref sz);
                        else if (onTrunk) { var td = def.Torso[slot.Segment - 1]; TorsoSocket(td, size * thick, td.Length * size, ref sx, ref sy, ref sz); }
                        else { float g = size * inherited; sx *= g; sy *= g; sz *= g; }
                        var inst = new CreaturePartInstance
                        {
                            Parent = parent, Role = part.Role, FirstSegment = body.Segments.Count, SegmentCount = part.Segments.Count,
                            SocketX = sx * side, SocketY = sy, SocketZ = sz,
                            RestX = slot.Direction[0] * Radians, RestY = slot.Direction[1] * Radians * side, RestZ = slot.Direction[2] * Radians * side,
                            Phase = Frac(slot.Phase + (side < 0 && slot.Mirror ? slot.MirrorPhase : 0)),
                            RunPhase = Frac(slot.RunPhase + (side < 0 && slot.Mirror ? slot.RunMirrorPhase : 0)), Side = side,
                            CurlBias = part.CurlBias, CurlSwing = part.CurlSwing, CurlSpeed = part.CurlSpeed, CurlWave = part.CurlWave, CurlRun = part.CurlRun,
                        };
                        int shape = firstShape[used.IndexOf(slot.Part)];
                        for (int j = 0; j < part.Segments.Count; j++)
                        {
                            var s = part.Segments[j];
                            var seg = new CreatureSegmentInstance { Shape = shape + j, Length = s.Length * scale * stretch * reach, Radius = scale, Flatten = s.Flatten };
                            Poses(seg, s, side);
                            body.Segments.Add(seg);
                        }
                        made.Add(body.Parts.Count);
                        body.Parts.Add(inst);
                        if (slot.Mirror && !onTrunk)
                        {
                            var twin = new CreaturePartInstance
                            {
                                Parent = parent, Role = inst.Role, FirstSegment = body.Segments.Count, SegmentCount = inst.SegmentCount,
                                SocketX = -inst.SocketX, SocketY = inst.SocketY, SocketZ = inst.SocketZ,
                                RestX = inst.RestX, RestY = -inst.RestY, RestZ = -inst.RestZ,
                                Phase = Frac(slot.Phase + slot.MirrorPhase), RunPhase = Frac(slot.RunPhase + slot.RunMirrorPhase), Side = -side,
                                CurlBias = part.CurlBias, CurlSwing = part.CurlSwing, CurlSpeed = part.CurlSpeed, CurlWave = part.CurlWave, CurlRun = part.CurlRun,
                            };
                            for (int j = 0; j < part.Segments.Count; j++)
                            {
                                var src = body.Segments[inst.FirstSegment + j];
                                var s = part.Segments[j];
                                var seg = new CreatureSegmentInstance { Shape = src.Shape, Length = src.Length, Radius = src.Radius, Flatten = src.Flatten };
                                Poses(seg, s, -side);
                                body.Segments.Add(seg);
                            }
                            made.Add(body.Parts.Count);
                            body.Parts.Add(twin);
                        }
                    }
                }
                copies.Add(made);
            }
            return body;
        }

        static void RootSocket(float rear, float front, float flatten, float half, ref float x, ref float y, ref float z)
        {
            float r = Lerp(rear, front, z * 0.5f + 0.5f);
            x *= r; y *= r * flatten; z *= half;
        }

        static void TorsoSocket(CreatureTorsoDef td, float thick, float length, ref float x, ref float y, ref float z)
        {
            float rear = td.Radius * td.Taper * thick, front = td.Radius * thick;
            float r = Lerp(rear, front, z * 0.5f + 0.5f);
            x *= r; y *= r * td.Flatten; z = z * length * 0.5f + front - length * 0.5f;
        }

        static void Poses(CreatureSegmentInstance seg, CreatureSegmentDef s, float side)
        {
            seg.Idle = Pose(s.Idle, side); seg.Reach = Pose(s.Reach, side); seg.Push = Pose(s.Push, side); seg.Lift = Pose(s.Lift, side);
            seg.RunReach = Pose(s.RunReach, side); seg.RunPush = Pose(s.RunPush, side); seg.RunLift = Pose(s.RunLift, side); seg.Alert = Pose(s.Alert, side); seg.Graze = Pose(s.Graze, side);
        }

        static float[] Pose(float[] deg, float side) => new[] { deg[0] * Radians, deg[1] * Radians * side, deg[2] * Radians * side };

        static void Tint(uint rgb, float shade, float warm, float[] into)
        {
            float r = ((rgb >> 16) & 255) / 255f, g = ((rgb >> 8) & 255) / 255f, b = (rgb & 255) / 255f;
            into[0] = Clamp01(r * shade * (1 + warm));
            into[1] = Clamp01(g * shade);
            into[2] = Clamp01(b * shade * (1 - warm));
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * t;
        static float Frac(float x) => x - (float)Math.Floor(x);
        static float Clamp01(float x) => x < 0 ? 0 : x > 1 ? 1 : x;
    }
    public struct CreatureSpawn
    {
        public int Id, Body;
        public float X, Z, Heading, WalkSpeed, Age;
        public int Lead;
        public ulong BodySeed, HerdSeed;
        public uint Seed;
        public HerdRoute Route;
        public HerdNeeds Needs;
    }

    public struct WorldWet : IWetCells, IHerdGround
    {
        public GeneratedWorld World;
        public int Read;

        public bool WetCell(int cell)
        {
            Count(ref Read);
            return CreaturePlan.Wet(World, cell);
        }

        [System.Diagnostics.Conditional("STABBY_COUNTERS")]
        static void Count(ref int read) => read++;

        public bool Blocked(float x, float z) => HerdMind.OffMap(World.Config.Size, World.Config.CellMeters, x, z, out int c) || CreaturePlan.Wet(World, c);

        public bool Crosses(float x0, float z0, float x1, float z1) => HerdMind.CrossesWet(ref this, World.Config.Size, World.Config.CellMeters, x0, z0, x1, z1);
    }

    public static class CreaturePlan
    {
        public const int Tries = 16, MaxHerd = 16, MaxBodies = 16;
        public const float SiteM = 180f, StepM = 11.25f;
        public const float HerdSpread = 4f, EdgeM = 4f, RiverCost = 30f;
        public const int PoolStride = 4;
        public const float PoolStandM = 0.75f, PoolRiseM = 1.5f, PoolDipM = 0.3f;
        static readonly float[] Eight = { 1f, 0f, 0.70710678f, 0.70710678f, 0f, 1f, -0.70710678f, 0.70710678f, -1f, 0f, -0.70710678f, -0.70710678f, 0f, -1f, 0.70710678f, -0.70710678f };
        public const float NeedM = 180f, BedM = 90f;
        public static int CellsFor(float meters, float cellMeters) => Math.Max(1, (int)Math.Ceiling(meters / cellMeters));

        public static float SpawnReach(CreatureDef def) => Detail.SimulationReach(def.Length, def.SpawnPixels);
        public static float ThinkReach(CreatureDef def) => Detail.SimulationReach(def.Length, def.ThinkPixels);

        public static float DespawnReach(CreatureDef def) => SpawnReach(def) / (1f - Detail.Hysteresis);

        public static int Step(float cellMeters) => WorldConfig.StrideFor(cellMeters, StepM);

        public static int SiteCells(float cellMeters)
        {
            int step = Step(cellMeters);
            return step * WorldConfig.StrideFor(cellMeters * step, SiteM);
        }

        public static int SitesAcross(int size, float cellMeters)
        {
            int span = SiteCells(cellMeters);
            return (size + span - 1) / span;
        }

        public static int SiteOf(int id) => id >> 8;

        public static int HerdOf(int id) => id >> 4;

        public static ulong HerdSeed(ulong root, int herd) => Rng.Stream(root ^ Rng.Mix((ulong)herd), "creature-herd").NextU64();

        public static CreatureWary Wary(CreatureDef def) =>
            new CreatureWary
            {
                Alert = Detail.SimulationReach(def.Length, def.AlertPixels), Flee = Detail.SimulationReach(def.Length, def.FleePixels),
                Calm = Detail.SimulationReach(def.Length, def.CalmPixels), RunRatio = def.RunSpeed / def.WalkSpeed,
                Look = def.RunSpeed * HerdMind.LookSeconds, Dart = def.Dart * (float)(Math.PI / 180),
            };

        public static bool Wet(GeneratedWorld w, int i) => w.Sea[i] || w.Water.Lake(i) >= 0 || w.Water.River(i);

        public static WaterGround Ground(GeneratedWorld w)
        {
            var wet = new byte[w.Sea.Length];
            for (int i = 0; i < wet.Length; i++) wet[i] = Wet(w, i) ? (byte)1 : (byte)0;
            return new WaterGround { Wet = wet, Size = w.Config.Size, CellMeters = w.Config.CellMeters };
        }

        public static ulong Root(GeneratedWorld w) => Rng.Stream(w.Config.Seed, "creatures").NextU64();

        public static List<CreatureSpawn> Build(GeneratedWorld w, CreatureLibrary lib) => Build(w, lib, out _);

        public static List<CreatureSpawn> Build(GeneratedWorld w, CreatureLibrary lib, out DrinkSpotList drinks)
        {
            var detail = new TerrainDetail(w);
            return Build(w, detail, lib, Pools(w, detail), out drinks);
        }

        public static List<CreatureSpawn> Build(GeneratedWorld w, TerrainDetail detail, CreatureLibrary lib, float[] pools, out DrinkSpotList drinks)
        {
            var plan = new PlanWork { W = w, Lib = lib, Pools = pools };
            var list = detail.View.Run(plan);
            drinks = plan.Drinks;
            return list;
        }

        sealed class PlanWork : INearWork<List<CreatureSpawn>>
        {
            public GeneratedWorld W;
            public CreatureLibrary Lib;
            public float[] Pools;
            public DrinkSpotList Drinks;

            public List<CreatureSpawn> Run<T>(T cells) where T : struct, INearCells => Build(W, cells, Lib, Pools, out Drinks);
        }

        public static List<CreatureSpawn> Build<T>(GeneratedWorld w, T cells, CreatureLibrary lib, float[] pools) where T : struct, INearCells => Build(w, cells, lib, pools, out _);

        public static List<CreatureSpawn> Build<T>(GeneratedWorld w, T cells, CreatureLibrary lib, float[] pools, out DrinkSpotList drinks) where T : struct, INearCells
        {
            ulong root = Root(w);
            int across = SitesAcross(w.Config.Size, w.Config.CellMeters);
            var held = Drinks(w, cells, lib, pools);
            var rows = new List<CreatureSpawn>[across * across];
            Workers.For(0, rows.Length, site => rows[site] = Rows(w, cells, lib, root, site, held));
            var list = new List<CreatureSpawn>();
            foreach (var row in rows) list.AddRange(row);
            drinks = held;
            return list;
        }

        static List<CreatureSpawn> Rows<T>(GeneratedWorld w, T cells, CreatureLibrary lib, ulong root, int site, DrinkSpotList drinks) where T : struct, INearCells
        {
            var rows = new List<CreatureSpawn>();
            Site(w, cells, lib, root, site, ref drinks, rows);
            return rows;
        }

        public static void Site<T, TS>(GeneratedWorld w, T cells, CreatureLibrary lib, ulong root, int site, ref TS drinks, List<CreatureSpawn> list) where T : struct, INearCells where TS : struct, IDrinkSpots
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            int span = SiteCells(cm), across = SitesAcross(n, cm);
            int sx = site % across * span, sz = site / across * span;
            int tries = 0;
            for (int b = 0; b < lib.Bodies.Count; b++)
            {
                var def = lib.Bodies[b];
                var rng = new Rng(Rng.Mix(root ^ (ulong)site * 0x9E3779B97F4A7C15UL ^ (ulong)(b + 1) * 0xC2B2AE3D27D4EB4FUL));
                if (rng.NextFloat() >= def.HerdChance) continue;
                int cell = -1;
                for (int t = 0; t < Tries && cell < 0; t++)
                {
                    tries++;
                    int x = sx + rng.Range(0, span), z = sz + rng.Range(0, span);
                    if (x < n && z < n && Habitable(w, cells, def, x, z)) cell = z * n + x;
                }
                if (cell < 0) continue;
                if (!DrinkNear(w, def, cell, ref drinks))
                {
                    var side = new Rng(Rng.Mix(root ^ (ulong)site * 0xD6E8FEB86659FD93UL ^ (ulong)(b + 1) * 0x9E3779B97F4A7C15UL));
                    for (int t = 0; t < Tries; t++)
                    {
                        tries++;
                        int x = sx + side.Range(0, span), z = sz + side.Range(0, span);
                        if (x < n && z < n && Habitable(w, cells, def, x, z) && DrinkNear(w, def, z * n + x, ref drinks)) { cell = z * n + x; break; }
                    }
                }
                float cx = (cell % n + 0.5f) * cm, cz = (cell / n + 0.5f) * cm;
                int count = rng.Range(def.HerdMin, def.HerdMax + 1);
                ulong herdSeed = HerdSeed(root, HerdOf(site << 8 | b << 4));
                float heading = rng.Range(0f, 6.2831853f);
                var route = Route(w, cells, def, herdSeed, cell, cx, cz);
                var needs = Needs(w, cells, def, cell, ref drinks);
                float grade = Footing.Grade(def.MaxSlope);
                int first = list.Count;
                for (int k = 0; k < count; k++)
                {
                    ulong seed = rng.NextU64();
                    float ox = rng.Range(-HerdSpread, HerdSpread), oz = rng.Range(-HerdSpread, HerdSpread);
                    for (int t = 0; t < 4 && Footing.SteepAt(cells, cx + ox, cz + oz, grade); t++) { ox *= 0.5f; oz *= 0.5f; }
                    if (Footing.SteepAt(cells, cx + ox, cz + oz, grade)) ox = oz = 0;
                    list.Add(new CreatureSpawn
                    {
                        Id = site << 8 | b << 4 | k, Body = b,
                        X = cx + ox, Z = cz + oz,
                        Heading = heading + rng.Range(-0.7f, 0.7f), BodySeed = seed, Seed = rng.NextU32() | 1u, HerdSeed = herdSeed,
                        WalkSpeed = CreatureBody.WalkSpeedFor(def, seed), Route = route, Needs = needs, Age = CreatureBody.AdultAge, Lead = -1,
                    });
                }
                Young(cells, def, herdSeed, cx, cz, grade, list, first);
            }
            Fallbacks.Add(Fallbacks.HomeTries, tries);
        }

        public const float YoungNearMin = 1.5f, YoungNearMax = 3f;

        static void Young<T>(T cells, CreatureDef def, ulong herdSeed, float cx, float cz, float grade, List<CreatureSpawn> list, int first) where T : struct, INearCells
        {
            if (def.YoungShare <= 0) return;
            var rng = Rng.Stream(herdSeed, "creature-young");
            int count = list.Count - first, adults = count;
            var young = new bool[count];
            for (int k = 1; k < count; k++)
                if (rng.NextFloat() < def.YoungShare && adults > 1) { young[k] = true; adults--; }
            var mothers = new List<int>();
            for (int k = 0; k < count; k++) if (!young[k]) mothers.Add(first + k);
            for (int k = 0; k < count; k++)
            {
                if (!young[k]) continue;
                var s = list[first + k];
                var lead = list[mothers[rng.Range(0, mothers.Count)]];
                float ux = rng.Range(-1f, 1f), uz = rng.Range(-1f, 1f), d = rng.Range(YoungNearMin, YoungNearMax);
                float len = (float)Math.Sqrt(ux * ux + uz * uz);
                if (len < 0.1f) { ux = 1; uz = 0; len = 1; }
                float ox = Clamp(lead.X - cx + ux / len * d, -HerdSpread, HerdSpread), oz = Clamp(lead.Z - cz + uz / len * d, -HerdSpread, HerdSpread);
                if (Footing.SteepAt(cells, cx + ox, cz + oz, grade)) { ox = lead.X - cx; oz = lead.Z - cz; }
                s.X = cx + ox; s.Z = cz + oz;
                s.Heading = lead.Heading + rng.Range(-0.4f, 0.4f);
                s.Age = rng.Range(CreatureBody.YoungAgeMin, CreatureBody.YoungAgeMax);
                s.Lead = lead.Id;
                list[first + k] = s;
            }
        }

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;

        public static HerdRoute Route<T>(GeneratedWorld w, T cells, CreatureDef def, ulong herdSeed, int cell, float cx, float cz) where T : struct, INearCells
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var rng = new Rng(Rng.Mix(herdSeed ^ 0x5851F42D4C957F2DUL));
            var route = new HerdRoute { Speed = def.WalkSpeed * HerdRoute.GrazeRatio, Dwell = rng.Range(HerdRoute.DwellMin, HerdRoute.DwellMax), Phase = rng.NextFloat() };
            route.Set(0, cx, cz);
            var wet = new WorldWet { World = w };
            int hx = cell % n, hz = cell / n, tries = 0, step = Step(cm);
            for (int k = 1; k < HerdRoute.Points; k++)
            {
                float px = route.X(k - 1), pz = route.Z(k - 1);
                route.Set(k, px, pz);
                for (int t = 0; t < Tries; t++)
                {
                    tries++;
                    int x = hx + rng.Range(-HerdRoute.Cells, HerdRoute.Cells + 1) * step, z = hz + rng.Range(-HerdRoute.Cells, HerdRoute.Cells + 1) * step;
                    float wx = (x + 0.5f) * cm, wz = (z + 0.5f) * cm;
                    if (wx == px && wz == pz || !Habitable(w, cells, def, x, z)) continue;
                    if (HerdMind.CrossesWet(ref wet, n, cm, px, pz, wx, wz)) continue;
                    if (k == HerdRoute.Points - 1 && HerdMind.CrossesWet(ref wet, n, cm, wx, wz, cx, cz)) continue;
                    route.Set(k, wx, wz);
                    break;
                }
            }
            int last = HerdRoute.Points - 1;
            if (HerdMind.CrossesWet(ref wet, n, cm, route.X(last), route.Z(last), cx, cz))
            {
                bool back = !HerdMind.CrossesWet(ref wet, n, cm, route.X1, route.Z1, cx, cz);
                for (int k = 1; k <= last; k++) route.Set(k, back ? route.X1 : cx, back ? route.Z1 : cz);
            }
            Fallbacks.Add(Fallbacks.RouteTries, tries);
            Fallbacks.Add(Fallbacks.RouteWetCells, wet.Read);
            return route;
        }

        public static float DrinkReach(float cellMeters) => (NeedM + cellMeters * Step(cellMeters)) * 1.4f;

        public static float RouteReach(float cellMeters) => (HerdRoute.Cells + 1) * cellMeters * Step(cellMeters) * 1.5f;

        public static float WantReach(float despawn, float cellMeters) => despawn + HerdSpread + RouteReach(cellMeters);

        public static void SiteRange(float at, float pad, float siteMeters, int across, out int from, out int to)
        {
            from = Math.Max(0, (int)((at - pad) / siteMeters));
            to = Math.Min(across - 1, (int)((at + pad) / siteMeters));
        }

        public static float[] Pools(GeneratedWorld w, TerrainDetail detail)
        {
            var edits = Features.Place(w, detail, out var caves, out var discoveries);
            var field = w.Objects != null && w.Biome != null ? new ObjectField(w, detail, edits, w.Objects, discoveries) : null;
            return Pools(field, CaveBrooks.Build(w, detail, edits, caves));
        }

        public static float[] Pools(ObjectField field, CaveBrook[] brooks)
        {
            var o = new List<float>();
            if (field != null)
                foreach (var p in field.LiquidPools())
                {
                    if (p.Kind != ObjectField.Spring && p.Kind != ObjectField.MudPot || p.Leaks || p.WetCount == 0) continue;
                    float edge = 0;
                    for (int j = 0; j < p.Nz; j++)
                        for (int i = 0; i < p.Nx; i++)
                        {
                            if (!p.Wet[j * p.Nx + i]) continue;
                            float dx = p.NodeX(i) - p.X, dz = p.NodeZ(j) - p.Z;
                            edge = Math.Max(edge, dx * dx + dz * dz);
                        }
                    o.Add(p.X); o.Add(p.Z); o.Add((float)Math.Sqrt(edge) + ObjectField.PoolStepM); o.Add(p.Level);
                }
            if (brooks != null)
                foreach (var b in brooks)
                {
                    if (b.End != CaveBrook.Spring || b.Points == null || b.Points.Length < CaveBrook.Stride) continue;
                    int last = b.Points.Length - CaveBrook.Stride;
                    o.Add(b.Points[last]); o.Add(b.Points[last + 2]); o.Add(b.Points[last + 3]); o.Add(b.Points[last + 1]);
                }
            return o.ToArray();
        }

        public static float[] PoolDiscs(IReadOnlyList<ObjectInstance> discoveries, ObjectLibrary objects, CaveBrook[] brooks)
        {
            var o = new List<float>();
            var local = new List<float>();
            for (int d = 0; discoveries != null && objects != null && d < discoveries.Count; d++)
            {
                var at = discoveries[d];
                var def = objects.Objects[at.Def];
                int kind = def.Placement.Discovery;
                if (kind != ObjectField.Spring && kind != ObjectField.MudPot) continue;
                local.Clear();
                ObjectField.LocalPools(kind, ObjectMeshes.Key(def.Id, 0, at.Variant), local);
                float u = Structures.SpringU * at.Size, reach = 0;
                for (int k = 0; k < local.Count; k += Structures.PoolStride)
                    reach = Math.Max(reach, (float)Math.Sqrt(local[k] * local[k] + local[k + 1] * local[k + 1]) * u + 1.41421356f * (FeatureEdit.OutlineMax * local[k + 3] * u + ObjectField.PoolPadM + ObjectField.PoolStepM));
                o.Add(at.X); o.Add(at.Z); o.Add(reach + ObjectField.PoolStepM + PoolStandM);
            }
            if (brooks != null)
                foreach (var b in brooks)
                {
                    if (b.End != CaveBrook.Spring || b.Points == null || b.Points.Length < CaveBrook.Stride) continue;
                    int last = b.Points.Length - CaveBrook.Stride;
                    o.Add(b.Points[last]); o.Add(b.Points[last + 2]); o.Add(b.Points[last + 3] + PoolStandM);
                }
            return o.ToArray();
        }

        public static float DrinkLimit(CreatureLibrary lib)
        {
            float top = 0;
            foreach (var def in lib.Bodies) top = Math.Max(top, Footing.Grade(def.MaxSlope));
            return 4 * Footing.FeelM * Footing.FeelM * top * top;
        }

        public static ulong DrinkKey(GeneratedWorld w) => Rng.Stream(w.Config.Seed, "drink-spots").NextU64();

        public static int SiteAt(GeneratedWorld w, float x, float z)
        {
            int n = w.Config.Size, span = SiteCells(w.Config.CellMeters);
            HerdMind.OffMap(n, w.Config.CellMeters, x, z, out int c);
            return c % n / span + c / n / span * SitesAcross(n, w.Config.CellMeters);
        }

        public static DrinkSpotList Drinks<T>(GeneratedWorld w, T cells, CreatureLibrary lib, float[] pools) where T : struct, INearCells
        {
            int n = w.Config.Size, across = SitesAcross(n, w.Config.CellMeters);
            float limit = DrinkLimit(lib);
            ulong key = DrinkKey(w);
            var per = new List<DrinkSpot>[across * across];
            Workers.For(0, per.Length, site => per[site] = SiteDrinks(w, cells, key, site, limit));
            var list = new DrinkSpotList { Start = new int[across * across + 1], Pools = pools ?? Array.Empty<float>() };
            var spots = new List<DrinkSpot>();
            var pooled = PoolSpots(w, cells, list.Pools, limit, key);
            var order = new long[pooled.Count];
            for (int k = 0; k < order.Length; k++) order[k] = ((long)SiteAt(w, pooled[k].X, pooled[k].Z) << 32) + k;
            Array.Sort(order);
            int next = 0;
            for (int site = 0; site < per.Length; site++)
            {
                list.Start[site] = spots.Count;
                for (; next < order.Length && order[next] >> 32 == site; next++) spots.Add(pooled[(int)(order[next] & 0xFFFFFFFF)]);
                spots.AddRange(per[site]);
            }
            list.Start[across * across] = spots.Count;
            list.Spots = spots.ToArray();
            return list;
        }

        internal static List<DrinkSpot> SiteDrinks<T>(GeneratedWorld w, T cells, ulong key, int site, float limit) where T : struct, INearCells
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            int step = Step(cm), span = SiteCells(cm), across = SitesAcross(n, cm);
            var spots = new List<DrinkSpot>();
            int sx = site % across * span, sz = site / across * span;
            int visited = 0, found = 0, samples = 0;
            List<long> edges = null;
            BankEdges(w, w.Water.LakeCells, true, sx, sz, span, step, ref edges, ref visited);
            BankEdges(w, w.Water.RiverCells, false, sx, sz, span, step, ref edges, ref visited);
            Fallbacks.Add(Fallbacks.DrinkCells, visited);
            if (edges == null) return spots;
            edges.Sort();
            var rng = new Rng(Rng.Mix(key ^ (ulong)(site + 1) * 0x9E3779B97F4A7C15UL));
            for (int e = 0; e < edges.Count; e++)
            {
                if (e > 0 && edges[e] == edges[e - 1]) continue;
                found++;
                int i = (int)(edges[e] >> 2), k = (int)(edges[e] & 3), x = i % n, z = i / n;
                int ex = k == 0 ? 1 : k == 1 ? -1 : 0, ez = k == 2 ? 1 : k == 3 ? -1 : 0;
                int j = i + ez * n + ex;
                float px = (x + 0.5f) * cm, pz = (z + 0.5f) * cm;
                float side = rng.Range(-0.3f, 0.3f) * cm, bx = px - ez * side, bz = pz + ex * side;
                float steep = float.MaxValue, qx = 0, qz = 0;
                for (float t = cm * 0.5f - 1; t >= cm * 0.5f - EdgeM && t > 0.01f - cm * 0.5f; t -= 0.5f)
                {
                    samples++;
                    float tx = bx + ex * t, tz = bz + ez * t, slope = Footing.SlopeSq(cells, tx, tz);
                    if (slope < steep) { steep = slope; qx = tx; qz = tz; }
                }
                if (!(steep <= limit)) continue;
                float rise = Math.Max(0, NearField.Sample(cells, qx, qz) - w.Surface(j));
                spots.Add(new DrinkSpot { X = qx, Z = qz, WaterX = ex, WaterZ = ez, Steep = steep, Cost = rise * 20 + (w.Water.Lake(j) >= 0 ? 0 : RiverCost) });
            }
            Fallbacks.Add(Fallbacks.BankEdges, found);
            Fallbacks.Add(Fallbacks.BankSamples, samples);
            return spots;
        }

        static void BankEdges(GeneratedWorld w, CellMap map, bool lake, int sx, int sz, int span, int step, ref List<long> edges, ref int visited)
        {
            int n = w.Config.Size;
            int x0 = Math.Max(0, sx - 1), z0 = Math.Max(0, sz - 1), x1 = Math.Min(n - 1, sx + span), z1 = Math.Min(n - 1, sz + span);
            int lx = Math.Max(1, sx), lz = Math.Max(1, sz), hx = Math.Min(n - 1, sx + span), hz = Math.Min(n - 1, sz + span);
            for (int bz = z0 >> CellMap.Shift; bz <= z1 >> CellMap.Shift; bz++)
                for (int bx = x0 >> CellMap.Shift; bx <= x1 >> CellMap.Shift; bx++)
                {
                    int bin = bz * map.Across + bx;
                    for (int e = map.Start[bin]; e < map.Start[bin + 1]; e++)
                    {
                        int jx = (bx << CellMap.Shift) + (map.Local[e] & CellMap.Mask), jz = (bz << CellMap.Shift) + (map.Local[e] >> CellMap.Shift);
                        if (jx < x0 || jx > x1 || jz < z0 || jz > z1) continue;
                        visited++;
                        int j = jz * n + jx;
                        if (w.Sea[j] || (lake && map.Value[e] < 0)) continue;
                        for (int k = 0; k < 4; k++)
                        {
                            int ex = k == 0 ? 1 : k == 1 ? -1 : 0, ez = k == 2 ? 1 : k == 3 ? -1 : 0;
                            int x = jx - ex, z = jz - ez;
                            if (x < lx || x >= hx || z < lz || z >= hz || (ex != 0 ? z : x) % step != 0) continue;
                            int i = z * n + x;
                            if (Wet(w, i)) continue;
                            (edges ??= new List<long>()).Add((long)i << 2 | (long)k);
                        }
                    }
                }
        }

        internal static List<DrinkSpot> PoolSpots<T>(GeneratedWorld w, T cells, float[] pools, float limit, ulong key) where T : struct, INearCells
        {
            var spots = new List<DrinkSpot>();
            float cm = w.Config.CellMeters, apart = cm * Step(cm);
            var rng = new Rng(Rng.Mix(key ^ 0xD1B54A32D192ED03UL));
            for (int k = 0; k < pools.Length; k += PoolStride)
            {
                int turn = rng.Range(0, 8);
                float steep = float.MaxValue, qx = 0, qz = 0, wx = 0, wz = 0, r = pools[k + 2] + PoolStandM;
                for (int d = 0; d < 8; d++)
                {
                    int e = (d + turn) % 8 * 2;
                    float ux = Eight[e], uz = Eight[e + 1], tx = pools[k] + ux * r, tz = pools[k + 1] + uz * r;
                    if (!PoolStand(w, cells, pools, k, tx, tz) || Bank(w, tx, tz, -ux, -uz)) continue;
                    float slope = Footing.SlopeSq(cells, tx, tz);
                    if (slope < steep) { steep = slope; qx = tx; qz = tz; wx = -ux; wz = -uz; }
                }
                if (!(steep <= limit)) continue;
                bool crowded = false;
                foreach (var s in spots) crowded |= (s.X - qx) * (s.X - qx) + (s.Z - qz) * (s.Z - qz) < apart * apart;
                if (crowded) continue;
                float rise = Math.Max(0, NearField.Sample(cells, qx, qz) - pools[k + 3]);
                spots.Add(new DrinkSpot { X = qx, Z = qz, WaterX = wx, WaterZ = wz, Steep = steep, Cost = rise * 20 + RiverCost });
            }
            return spots;
        }

        public static bool PoolStand<T>(GeneratedWorld w, T cells, float[] pools, int k, float x, float z) where T : struct, INearCells
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            if (HerdMind.OffMap(n, cm, x, z, out int c) || Wet(w, c)) return false;
            if (c % n == 0 || c / n == 0 || c % n == n - 1 || c / n == n - 1) return false;
            float rise = NearField.Sample(cells, x, z) - pools[k + 3];
            if (rise < -PoolDipM || rise > PoolRiseM) return false;
            for (int q = 0; q < pools.Length; q += PoolStride)
            {
                float dx = x - pools[q], dz = z - pools[q + 1];
                if (dx * dx + dz * dz < pools[q + 2] * pools[q + 2]) return false;
            }
            return true;
        }

        public static bool AtPool<T>(GeneratedWorld w, T cells, float[] pools, float x, float z, float waterX, float waterZ) where T : struct, INearCells
        {
            if (pools == null) return false;
            for (int k = 0; k < pools.Length; k += PoolStride)
            {
                float dx = pools[k] - x, dz = pools[k + 1] - z, d = (float)Math.Sqrt(dx * dx + dz * dz);
                if (d < 1e-3f || Math.Abs(d - pools[k + 2] - PoolStandM) > 0.01f || Math.Abs(dx / d - waterX) > 0.01f || Math.Abs(dz / d - waterZ) > 0.01f) continue;
                if (PoolStand(w, cells, pools, k, x, z)) return true;
            }
            return false;
        }

        public static bool Bank(GeneratedWorld w, float x, float z, float waterX, float waterZ)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            if (HerdMind.OffMap(n, cm, x, z, out int c) || Wet(w, c)) return false;
            int ex = (int)waterX, ez = (int)waterZ;
            if (ex != waterX || ez != waterZ || Math.Abs(ex) + Math.Abs(ez) != 1 || !Drinkable(w, c + ez * n + ex)) return false;
            float edge = ex != 0 ? (c % n + 0.5f + 0.5f * ex) * cm : (c / n + 0.5f + 0.5f * ez) * cm;
            return Math.Abs((ex != 0 ? x : z) - edge) <= EdgeM + 0.01f;
        }

        public static bool Drinkable(GeneratedWorld w, int i) => !w.Sea[i] && (w.Water.Lake(i) >= 0 || w.Water.River(i));

        public static bool Cover(GeneratedWorld w, int i)
        {
            var surface = w.Materials?.Surface;
            return surface == null || w.Biome == null || surface.CoatOf(w.BiomeIds[w.Biome[i]]) == 0;
        }

        static bool DrinkNear<TS>(GeneratedWorld w, CreatureDef def, int cell, ref TS drinks) where TS : struct, IDrinkSpots
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var wet = new WorldWet { World = w };
            bool near = DrinkSpotList.Nearest(ref drinks, ref wet, n, cm, (cell % n + 0.5f) * cm, (cell / n + 0.5f) * cm, Footing.Grade(def.MaxSlope), DrinkReach(cm), out _);
            Fallbacks.Add(Fallbacks.DrinkLookups);
            Fallbacks.Add(Fallbacks.DrinkWetCells, wet.Read);
            return near;
        }

        public static HerdNeeds Needs<T, TS>(GeneratedWorld w, T cells, CreatureDef def, int cell, ref TS drinks) where T : struct, INearCells where TS : struct, IDrinkSpots
        {
            int n = w.Config.Size, hx = cell % n, hz = cell / n;
            float cm = w.Config.CellMeters, cx = (hx + 0.5f) * cm, cz = (hz + 0.5f) * cm;
            float grade = Footing.Grade(def.MaxSlope);
            var wet = new WorldWet { World = w };
            var needs = new HerdNeeds();
            float graze = float.MaxValue, bed = float.MaxValue;
            int step = Step(cm), seen = 0, checks = 0;
            float sm = cm * step;
            int reachCells = CellsFor(NeedM, sm), bedCells = CellsFor(BedM, sm);
            var surface = w.Materials?.Surface;
            var cover = new bool[w.BiomeIds?.Length ?? 0];
            for (int b = 0; b < cover.Length; b++) cover[b] = surface == null || surface.CoatOf(w.BiomeIds[b]) == 0;
            for (int ring = 0; ring <= reachCells && !(ring > bedCells && ring * sm * ring * sm > graze); ring++)
                for (int dz = -ring; dz <= ring; dz++)
                    for (int dx = -ring; dx <= ring; dx += Math.Abs(dz) == ring ? 1 : 2 * ring)
                    {
                        int x = hx + dx * step, z = hz + dz * step;
                        if (x < step || z < step || x >= n - step || z >= n - step) continue;
                        int i = z * n + x;
                        seen++;
                        if (Wet(w, i)) continue;
                        float px = (x + 0.5f) * cm, pz = (z + 0.5f) * cm;
                        float far = (px - cx) * (px - cx) + (pz - cz) * (pz - cz);
                        bool near = Math.Abs(dx) <= bedCells && Math.Abs(dz) <= bedCells;
                        bool grazeHere = far < graze && (surface == null || w.Biome == null || cover[w.Biome[i]]);
                        float bedScore = float.MaxValue;
                        if (near)
                        {
                            float gx = cells.Height(i + step) - cells.Height(i - step), gz = cells.Height(i + step * n) - cells.Height(i - step * n);
                            bedScore = (gx * gx + gz * gz) / (sm * sm) * 1e6f + far;
                        }
                        if (!grazeHere && !(bedScore < bed)) continue;
                        checks++;
                        if (!Habitable(w, cells, def, x, z) || HerdMind.CrossesWet(ref wet, n, cm, cx, cz, px, pz)) continue;
                        if (grazeHere) { graze = far; needs.GrazeX = px; needs.GrazeZ = pz; needs.Has |= HerdNeeds.HasGraze; }
                        if (bedScore < bed) { bed = bedScore; needs.BedX = px; needs.BedZ = pz; needs.Has |= HerdNeeds.HasBed; }
                    }
            int lines = wet.Read;
            bool found = DrinkSpotList.Nearest(ref drinks, ref wet, n, cm, cx, cz, grade, DrinkReach(cm), out var d);
            Fallbacks.Add(Fallbacks.NeedCells, seen);
            Fallbacks.Add(Fallbacks.NeedChecks, checks);
            Fallbacks.Add(Fallbacks.NeedWetCells, lines);
            Fallbacks.Add(Fallbacks.DrinkLookups);
            Fallbacks.Add(Fallbacks.DrinkWetCells, wet.Read - lines);
            if (found)
            {
                needs.DrinkX = d.X; needs.DrinkZ = d.Z; needs.WaterX = d.WaterX; needs.WaterZ = d.WaterZ; needs.Has |= HerdNeeds.HasDrink;
            }
            return needs;
        }

        public static bool AtShore<T>(GeneratedWorld w, T cells, CreatureDef def, in HerdNeeds needs, float[] pools) where T : struct, INearCells =>
            (Bank(w, needs.DrinkX, needs.DrinkZ, needs.WaterX, needs.WaterZ) || AtPool(w, cells, pools, needs.DrinkX, needs.DrinkZ, needs.WaterX, needs.WaterZ)) && !Footing.SteepAt(cells, needs.DrinkX, needs.DrinkZ, Footing.Grade(def.MaxSlope));

        public static void MemberAt(in CreatureSpawn s, double t, out float x, out float z, out float heading)
        {
            s.Route.At(t, out x, out z, out heading);
            x += s.X - s.Route.X0;
            z += s.Z - s.Route.Z0;
        }

        public static bool Habitable<T>(GeneratedWorld w, T cells, CreatureDef def, int x, int z) where T : struct, INearCells
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            int step = Step(cm);
            if (x < step || z < step || x >= n - step || z >= n - step) return false;
            int i = z * n + x;
            if (Wet(w, i)) return false;
            if (w.Biome == null || !def.Biomes.Contains(w.BiomeIds[w.Biome[i]])) return false;
            float grade = Footing.Grade(def.MaxSlope), sm = cm * step;
            float gx = cells.Height(i + step) - cells.Height(i - step), gz = cells.Height(i + step * n) - cells.Height(i - step * n);
            return gx * gx + gz * gz <= 4 * grade * grade * sm * sm && !Footing.SteepAt(cells, (x + 0.5f) * cm, (z + 0.5f) * cm, grade);
        }
    }
}
