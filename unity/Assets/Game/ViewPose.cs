using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Stabby.Game
{
    public struct ViewPose
    {
        const string Pinned = "1", Picked = "rule", OnGround = "ground";
        static readonly string[] Fields = { "x", "y", "z", "qx", "qy", "qz", "qw" };

        public string Name;
        public bool Rule, OverGround;
        public Vector3 At;
        public Quaternion Rotation;

        public static ViewPose Of(string name, bool rule, Ground ground, Transform eye)
        {
            var p = eye.position;
            return new ViewPose { Name = name, Rule = rule, OverGround = true, At = new Vector3(p.x, p.y - ground.HeightAt(p.x, p.z), p.z), Rotation = eye.rotation };
        }

        public static bool Parse(string line, out ViewPose pose, out string bad)
        {
            pose = default;
            bad = null;
            var p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != 9 || (p[1] != Pinned && p[1] != Picked)) return false;
            bool over = p[3].StartsWith(OnGround, StringComparison.Ordinal);
            var f = new float[Fields.Length];
            for (int i = 0; i < f.Length; i++)
            {
                string word = p[i + 2], number = over && i == 1 ? word.Substring(OnGround.Length) : word;
                if (float.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out f[i]) && !float.IsNaN(f[i]) && !float.IsInfinity(f[i])) continue;
                bad = $"pose {p[0]}: {Fields[i]} is '{word}', not a finite number" + (i == 1 ? $"; write {OnGround}+3 for 3 m above the ground" : "");
                return false;
            }
            pose = new ViewPose { Name = p[0], Rule = p[1] == Picked, OverGround = over, At = new Vector3(f[0], f[1], f[2]), Rotation = new Quaternion(f[3], f[4], f[5], f[6]) };
            return true;
        }

        public static List<ViewPose> Read(string path, out string bad)
        {
            bad = null;
            var list = new List<ViewPose>();
            if (!File.Exists(path)) return list;
            var lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                if (Parse(lines[i], out var pose, out bad)) list.Add(pose);
                else if (bad != null) { bad = $"{Path.GetFileName(path)} line {i + 1}, {bad}"; break; }
            }
            return list;
        }

        public static string Blocked(Ground ground, Vector3 eye)
            => ground.Open(eye) ? null : $"the eye at {eye.x:F1},{eye.y:F1},{eye.z:F1} is inside the ground or rock; the ground there is at {ground.HeightAt(eye.x, eye.z):F1} m";

        public Vector3 Eye(Ground ground) => OverGround ? new Vector3(At.x, ground.HeightAt(At.x, At.z) + At.y, At.z) : At;

        public override string ToString()
        {
            static string N(float v) => v.ToString("R", CultureInfo.InvariantCulture);
            string y = OverGround ? OnGround + (At.y < 0 ? "" : "+") + N(At.y) : N(At.y);
            return $"{Name} {(Rule ? Picked : Pinned)} {N(At.x)} {y} {N(At.z)} {N(Rotation.x)} {N(Rotation.y)} {N(Rotation.z)} {N(Rotation.w)}";
        }
    }
}
