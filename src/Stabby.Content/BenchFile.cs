#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Stabby.World;

namespace Stabby.Content
{
    public sealed class BenchView
    {
        public const float WalkEyeM = 1.6f;

        public string Name;
        public float[] Eye, LookAt, Walk;
        public float Heading, Down, Up, Hour, Moon;
        public List<string> Off, Keywords;

        internal static BenchView Read(Json j)
        {
            var v = new BenchView
            {
                Name = j.String("name", null),
                Eye = j.Floats("eye", null),
                LookAt = j.Floats("lookAt", null),
                Walk = j.Floats("walk", null),
                Heading = j.Float("heading", 0),
                Down = j.Float("down", 0),
                Up = j.Float("up", WalkEyeM),
                Hour = j.Float("hour", 12),
                Moon = j.Float("moon", SkyDef.FullMoon),
                Off = j.Strings("off", new List<string>()) ?? new List<string>(),
                Keywords = j.Strings("keywords", new List<string>()) ?? new List<string>()
            };
            j.End();
            return v;
        }

        internal string Fault()
        {
            if (string.IsNullOrEmpty(Name) || !Name.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_')) return "needs a name of letters, digits, - and _";
            if (Walk != null ? Eye != null || LookAt != null : Eye == null || LookAt == null) return "needs either eye and lookAt or walk";
            if (Walk != null && Walk.Length != 2) return "walk is [x, z] in metres";
            if (Eye != null && (Eye.Length != 3 || LookAt.Length != 3)) return "eye and lookAt are [x, y, z] in metres";
            if (Eye != null && Eye.SequenceEqual(LookAt)) return "looks at its own eye";
            if (Hour < 0 || Hour >= 24) return "hour is from 0 up to 24";
            if (Moon < 0 || Moon > 1) return "moon is from 0 to 1";
            return null;
        }
    }

    public sealed class BenchFile
    {
        public float WarmUp, SettleSeconds, LoadSeconds;
        public int Frames, Repeats;
        public List<BenchView> Views;

        public static BenchFile Parse(string source, string name)
        {
            var j = Json.Parse(source, name);
            var f = new BenchFile
            {
                WarmUp = j.Float("warmUpSeconds", 3),
                SettleSeconds = j.Float("settleSeconds", 60),
                LoadSeconds = j.Float("loadSeconds", 300),
                Frames = j.Int("frames", 300),
                Repeats = j.Int("repeats", 1),
                Views = j.Objects("views", true).Select(BenchView.Read).ToList()
            };
            j.End();
            if (f.Views.Count == 0) throw new InvalidDataException(name + ": has no views");
            if (f.Frames < 1 || f.Repeats < 1) throw new InvalidDataException(name + ": frames and repeats are at least 1");
            if (f.WarmUp < 0 || f.SettleSeconds < 0 || f.LoadSeconds <= 0) throw new InvalidDataException(name + ": seconds are never negative");
            for (int i = 0; i < f.Views.Count; i++)
                if (f.Views[i].Fault() is string fault) throw new InvalidDataException(name + ": view " + (i + 1) + " '" + f.Views[i].Name + "' " + fault);
            if (f.Views.GroupBy(v => v.Name).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new InvalidDataException(name + ": two views are named '" + twice.Key + "'");
            return f;
        }
    }

    public sealed class BenchBuild
    {
        public const string File = "bench-build.json";
        public string Commit = "";
        public List<string> Trials = new List<string>();

        public static BenchBuild Parse(string source, string name)
        {
            var j = Json.Parse(source, name);
            var b = new BenchBuild { Commit = j.String("commit", ""), Trials = j.Strings("trials", new List<string>()) };
            j.End();
            return b;
        }

        public override string ToString()
        {
            var w = new JsonWriter();
            w.BeginObject().Key("commit").Value(Commit).Key("trials").BeginArray();
            foreach (var t in Trials) w.Item().Value(t);
            return w.EndArray().EndObject().ToString();
        }
    }
}
#endif
