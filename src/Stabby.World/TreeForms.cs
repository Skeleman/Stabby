using System;
using System.Collections.Generic;
using System.Globalization;

namespace Stabby.World
{
    public struct Band
    {
        public float Lo, Hi;
        public Band(float lo, float hi) { Lo = lo; Hi = hi; }
        public float Pick(ref Rng rng) => Hi > Lo ? rng.Range(Lo, Hi) : Lo;
    }

    public struct CountBand
    {
        public int Lo, Hi;
        public CountBand(int lo, int hi) { Lo = lo; Hi = hi; }
        public int Pick(ref Rng rng) => Hi > Lo ? rng.Range(Lo, Hi + 1) : Lo;
    }

    public abstract class TreeFields
    {
        public abstract bool Open(string name, bool present, bool required);
        public abstract void Close();
        protected abstract float[] Values(string name, float[] now);
        protected abstract List<float[]> Rows(string name, List<float[]> now);
        protected abstract string Word(string name, string now);
        protected abstract void Fault(string name, string need);

        bool Fits(string name, float[] a, int least, int most, float lo, float hi, bool whole)
        {
            bool fits = a != null && a.Length >= least && a.Length <= most;
            for (int k = 0; fits && k < a.Length; k++) fits = a[k] >= lo && a[k] <= hi && (!whole || a[k] == (int)a[k]);
            if (!fits) Fault(name, string.Format(CultureInfo.InvariantCulture, "needs {0} {1} from {2} to {3}", least == most ? least.ToString(CultureInfo.InvariantCulture) : least + " to " + most, whole ? "whole numbers" : "numbers", lo, hi));
            return fits;
        }

        bool Rises(string name, float[] a)
        {
            bool rises = a[0] <= a[a.Length - 1];
            if (!rises) Fault(name, "needs its low end first");
            return rises;
        }

        public void Number(string name, ref float v, float lo, float hi)
        {
            var a = Values(name, new[] { v });
            if (Fits(name, a, 1, 1, lo, hi, false)) v = a[0];
        }

        public void Climb(string name, ref float[] v, int count, float lo, float hi)
        {
            var a = Values(name, v);
            if (!Fits(name, a, count, count, lo, hi, false)) return;
            for (int k = 1; k < count; k++)
                if (a[k] < a[k - 1]) { Fault(name, "needs each value at least the one before"); return; }
            v = a;
        }

        public void Number(string name, ref int v, int lo, int hi)
        {
            var a = Values(name, new[] { (float)v });
            if (Fits(name, a, 1, 1, lo, hi, true)) v = (int)a[0];
        }

        public void Band(string name, ref Band v, float lo, float hi)
        {
            var a = Values(name, new[] { v.Lo, v.Hi });
            if (Fits(name, a, 1, 2, lo, hi, false) && Rises(name, a)) v = new Band(a[0], a[a.Length - 1]);
        }

        public void Band(string name, ref CountBand v, int lo, int hi)
        {
            var a = Values(name, new[] { (float)v.Lo, v.Hi });
            if (Fits(name, a, 1, 2, lo, hi, true) && Rises(name, a)) v = new CountBand((int)a[0], (int)a[a.Length - 1]);
        }

        public void Row(string name, ref float[] v, int least, int most, float lo, float hi)
        {
            var a = Values(name, v);
            if (Fits(name, a, least, most, lo, hi, false)) v = a;
        }

        public void Row(string name, ref int[] v, int least, int most, int lo, int hi)
        {
            var a = Values(name, Array.ConvertAll(v, x => (float)x));
            if (Fits(name, a, least, most, lo, hi, true)) v = Array.ConvertAll(a, x => (int)x);
        }

        public void Rows(string name, ref int[][] v, int rows, int least, int most, int lo, int hi)
        {
            var now = new List<float[]>();
            foreach (var r in v) now.Add(Array.ConvertAll(r, x => (float)x));
            var read = Rows(name, now);
            if (read == null || read.Count != rows) { Fault(name, "needs " + rows + " lists"); return; }
            var next = new int[rows][];
            for (int r = 0; r < rows; r++)
            {
                if (!Fits(name, read[r], least, most, lo, hi, true)) return;
                next[r] = Array.ConvertAll(read[r], x => (int)x);
            }
            v = next;
        }

        public void Choice(string name, ref int v, string[] names)
        {
            int k = Array.IndexOf(names, Word(name, v >= 0 && v < names.Length ? names[v] : ""));
            if (k < 0) Fault(name, "needs one of " + string.Join(", ", names));
            else v = k;
        }
    }

    public sealed class TreeProfile
    {
        public float[] Heights = Array.Empty<float>(), Widths = Array.Empty<float>();

        public void Visit(TreeFields f)
        {
            f.Row("heights", ref Heights, 2, 8, 0f, 1f);
            f.Row("widths", ref Widths, 2, 8, 0f, 2f);
        }

        public bool Rises()
        {
            bool rises = Heights.Length > 1 && Heights[0] == 0f && Heights[Heights.Length - 1] == 1f && Widths.Length == Heights.Length;
            for (int k = 1; rises && k < Heights.Length; k++) rises = Heights[k] > Heights[k - 1];
            return rises;
        }

        public float At(float u)
        {
            int k = 0;
            while (k < Heights.Length - 2 && u >= Heights[k + 1]) k++;
            return Widths[k] + (Widths[k + 1] - Widths[k]) * (u - Heights[k]) / (Heights[k + 1] - Heights[k]);
        }
    }

    public sealed class TreeCanopy
    {
        public float Bare, Level, Press, Sunk, Tips;

        public void Visit(TreeFields f)
        {
            f.Number("bare", ref Bare, 0f, 0.9f);
            f.Number("level", ref Level, 0.05f, 1.5f);
            f.Number("press", ref Press, 0.02f, 1f);
            f.Number("sunk", ref Sunk, 0f, 0.5f);
            f.Number("tips", ref Tips, 0f, 4f);
        }
    }

    public sealed class TreeTrunk
    {
        public Band Length, Vary, Curl;
        public int Points;
        public float Foot, Top, Pull, Sway;
        public TreeProfile Profile;

        public void Visit(TreeFields f)
        {
            f.Band("length", ref Length, 0.05f, 1.2f);
            f.Band("vary", ref Vary, 0.25f, 4f);
            f.Number("points", ref Points, 3, 16);
            f.Number("foot", ref Foot, 0.004f, 0.1f);
            f.Number("top", ref Top, 0.001f, 0.1f);
            f.Band("curl", ref Curl, 0f, 0.5f);
            f.Number("pull", ref Pull, -1f, 2f);
            f.Number("sway", ref Sway, 0f, 1f);
            if (f.Open("profile", Profile != null, false)) { (Profile = Profile ?? new TreeProfile()).Visit(f); f.Close(); }
        }
    }

    public sealed class TreeSwell
    {
        public float Height, Gain;

        public void Visit(TreeFields f)
        {
            f.Number("height", ref Height, 0.02f, 0.6f);
            f.Number("gain", ref Gain, 0f, 4f);
        }
    }

    public sealed class TreeFolds
    {
        public float Inner, Thick, Keep, Join;

        public void Visit(TreeFields f)
        {
            f.Number("inner", ref Inner, 0f, 1f);
            f.Number("thick", ref Thick, 0.05f, 1f);
            f.Number("keep", ref Keep, 0f, 1f);
            f.Number("join", ref Join, 0f, 1f);
        }
    }

    public sealed class TreeStilts
    {
        public CountBand Count;
        public Band From, Reach;
        public float Thick, Arch, Fork;

        public void Visit(TreeFields f)
        {
            f.Band("count", ref Count, 1, 24);
            f.Band("from", ref From, 0.02f, 0.8f);
            f.Band("reach", ref Reach, 0.02f, 0.5f);
            f.Number("thick", ref Thick, 0.001f, 0.05f);
            f.Number("arch", ref Arch, 0f, 1f);
            f.Number("fork", ref Fork, 0f, 1f);
        }
    }

    public sealed class TreeFins
    {
        public CountBand Count;
        public Band Height, Reach;
        public float Thick, Curve;

        public void Visit(TreeFields f)
        {
            f.Band("count", ref Count, 2, 9);
            f.Band("height", ref Height, 0.02f, 0.4f);
            f.Band("reach", ref Reach, 0.02f, 0.3f);
            f.Number("thick", ref Thick, 0.001f, 0.05f);
            f.Number("curve", ref Curve, 0f, 1f);
        }
    }

    public sealed class TreeRoots
    {
        public CountBand Count;
        public float Spread;
        public Band Rise, Reach;
        public TreeSwell Swell;
        public TreeFolds Folds;
        public TreeStilts Stilts;
        public TreeFins Fins;

        public void Visit(TreeFields f)
        {
            f.Band("count", ref Count, 1, 16);
            f.Number("spread", ref Spread, 0.1f, 4f);
            f.Band("rise", ref Rise, 0.2f, 16f);
            f.Band("reach", ref Reach, 0.2f, 16f);
            if (f.Open("swell", Swell != null, false)) { (Swell = Swell ?? new TreeSwell()).Visit(f); f.Close(); }
            if (f.Open("folds", Folds != null, false)) { (Folds = Folds ?? new TreeFolds()).Visit(f); f.Close(); }
            if (f.Open("stilts", Stilts != null, false)) { (Stilts = Stilts ?? new TreeStilts()).Visit(f); f.Close(); }
            if (f.Open("fins", Fins != null, false)) { (Fins = Fins ?? new TreeFins()).Visit(f); f.Close(); }
        }
    }

    public sealed class TreeSplit
    {
        public CountBand Count, Clusters;
        public Band At, Fan, Rise, Length;
        public float Bare;

        public void Visit(TreeFields f)
        {
            f.Band("count", ref Count, 1, 6);
            f.Band("at", ref At, 0.05f, 1f);
            f.Band("fan", ref Fan, 0f, 0.5f);
            f.Band("rise", ref Rise, 0f, 4f);
            f.Band("length", ref Length, 0.05f, 1f);
            f.Number("bare", ref Bare, 0f, 0.9f);
            f.Band("clusters", ref Clusters, 1, 24);
        }
    }

    public sealed class TreeLeaders
    {
        public Band Lean, Widen, Gaps, Out, Length, Vary;
        public CountBand Count, Clusters;
        public float Extra, Foot, Twist, Pull, Size;
        public int Low;
        public TreeSplit Split;

        public void Visit(TreeFields f)
        {
            f.Band("count", ref Count, 1, 8);
            f.Number("extra", ref Extra, 0f, 1f);
            f.Band("lean", ref Lean, 0f, 1f);
            f.Band("widen", ref Widen, 0.1f, 3f);
            f.Band("out", ref Out, 0f, 3f);
            f.Band("length", ref Length, 0.05f, 1f);
            f.Band("vary", ref Vary, 0.25f, 4f);
            f.Number("foot", ref Foot, 0.002f, 0.1f);
            f.Number("twist", ref Twist, 0f, 4f);
            f.Number("pull", ref Pull, -2f, 2f);
            f.Band("gaps", ref Gaps, 0f, 0.9f);
            f.Band("clusters", ref Clusters, 1, 24);
            f.Number("size", ref Size, 0.1f, 2f);
            f.Number("low", ref Low, 0, 8);
            if (f.Open("split", Split != null, false)) { (Split = Split ?? new TreeSplit()).Visit(f); f.Close(); }
        }
    }

    public sealed class TreeShoulder
    {
        public float Out, Thick, Turn, Span, Join;

        public void Visit(TreeFields f)
        {
            f.Number("out", ref Out, 0f, 0.9f);
            f.Number("thick", ref Thick, 0.1f, 1f);
            f.Number("turn", ref Turn, 0f, 20f);
            f.Number("span", ref Span, 0f, 0.5f);
            f.Number("join", ref Join, 0f, 1f);
        }
    }

    public sealed class TreeArms
    {
        public int Points;
        public float Span, Thick, Turn, Blunt;
        public TreeProfile Profile = new TreeProfile();

        public void Visit(TreeFields f)
        {
            f.Number("points", ref Points, 3, 16);
            f.Number("span", ref Span, 0f, 1f);
            f.Number("thick", ref Thick, 0.1f, 1.2f);
            f.Number("turn", ref Turn, 0f, 20f);
            f.Number("blunt", ref Blunt, 0f, 0.9f);
            if (f.Open("profile", true, true)) { Profile.Visit(f); f.Close(); }
        }
    }

    public sealed class TreeScaffolds
    {
        public Band Lean, Gaps, Wide, Rise, Length;
        public CountBand Count, Forks, ForkClusters, Clusters;
        public float From, Size, Crest;
        public int Stubs;
        public TreeShoulder Shoulder;
        public TreeArms Arms;

        public void Visit(TreeFields f)
        {
            f.Band("count", ref Count, 1, 12);
            f.Number("from", ref From, 0.05f, 0.95f);
            f.Band("lean", ref Lean, 0f, 1f);
            f.Band("wide", ref Wide, 0.1f, 3f);
            f.Band("rise", ref Rise, -1f, 4f);
            f.Band("length", ref Length, 0.05f, 1f);
            f.Band("forks", ref Forks, 0, 6);
            f.Band("forkClusters", ref ForkClusters, 1, 24);
            f.Band("gaps", ref Gaps, 0f, 0.9f);
            f.Band("clusters", ref Clusters, 1, 24);
            f.Number("size", ref Size, 0.1f, 2f);
            f.Number("crest", ref Crest, 0f, 1f);
            f.Number("stubs", ref Stubs, 0, 24);
            if (f.Open("shoulder", Shoulder != null, false)) { (Shoulder = Shoulder ?? new TreeShoulder()).Visit(f); f.Close(); }
            if (f.Open("arms", Arms != null, false)) { (Arms = Arms ?? new TreeArms()).Visit(f); f.Close(); }
        }
    }

    public sealed class TreeBole
    {
        public float From, Gain, Dead;
        public CountBand Stubs;

        public void Visit(TreeFields f)
        {
            f.Number("from", ref From, 0.05f, 0.9f);
            f.Number("gain", ref Gain, 0f, 4f);
            f.Number("dead", ref Dead, 0f, 1f);
            f.Band("stubs", ref Stubs, 0, 24);
        }
    }

    public sealed class TreeSpire
    {
        public float Leafy, Rise;

        public void Visit(TreeFields f)
        {
            f.Number("leafy", ref Leafy, 0f, 20f);
            f.Number("rise", ref Rise, 0f, 0.2f);
        }
    }

    public sealed class TreeHull
    {
        public float[] Width = Array.Empty<float>();
        public int Rings, Sides;
        public float Top, Ao;

        public void Visit(TreeFields f)
        {
            f.Climb("width", ref Width, ObjectFoliage.Levels, 0.1f, 1.5f);
            f.Number("rings", ref Rings, 3, 12);
            f.Number("sides", ref Sides, 3, 8);
            f.Number("top", ref Top, 0.5f, 1.2f);
            f.Number("ao", ref Ao, 0f, 1f);
        }
    }

    public sealed class TreeWhorls
    {
        public Band Lean, Gaps, Sag, Crown, Vary, Start, Dead, Tier, Rise;
        public CountBand Count, Each;
        public float Foot, Skip, RiseUp, Dip;
        public float[] Heights = Array.Empty<float>(), Widths = Array.Empty<float>();
        public TreeBole Bole;
        public TreeSpire Spire;
        public TreeHull Hull;

        public void Visit(TreeFields f)
        {
            f.Band("count", ref Count, 2, 40);
            f.Band("each", ref Each, 1, 12);
            f.Band("start", ref Start, 0.01f, 0.9f);
            f.Band("crown", ref Crown, 0.02f, 1f);
            f.Band("vary", ref Vary, 0.25f, 4f);
            f.Row("heights", ref Heights, 2, 8, 0f, 1f);
            f.Row("widths", ref Widths, 2, 8, 0f, 2f);
            f.Band("tier", ref Tier, 0.1f, 2f);
            f.Band("lean", ref Lean, 0f, 1f);
            f.Number("foot", ref Foot, 0.002f, 0.1f);
            f.Band("rise", ref Rise, -2f, 4f);
            f.Number("riseUp", ref RiseUp, -2f, 4f);
            f.Number("dip", ref Dip, -2f, 2f);
            f.Band("sag", ref Sag, 0f, 4f);
            f.Band("gaps", ref Gaps, 0f, 0.9f);
            f.Number("skip", ref Skip, 0f, 1f);
            f.Band("dead", ref Dead, 0f, 0.6f);
            if (f.Open("bole", Bole != null, false)) { (Bole = Bole ?? new TreeBole()).Visit(f); f.Close(); }
            if (f.Open("spire", Spire != null, false)) { (Spire = Spire ?? new TreeSpire()).Visit(f); f.Close(); }
            if (f.Open("hull", Hull != null, false)) { (Hull = Hull ?? new TreeHull()).Visit(f); f.Close(); }
        }
    }

    public sealed class TreeBlade
    {
        public int Cell;
        public float Width, From, Fold;
        public int[] Rows = Array.Empty<int>();
        public float[] Keep = Array.Empty<float>();

        public void Visit(TreeFields f)
        {
            f.Choice("cell", ref Cell, LeafCells.Names);
            f.Number("width", ref Width, 0.02f, 2f);
            f.Number("from", ref From, 0f, 0.95f);
            f.Number("fold", ref Fold, 0f, 0.9f);
            f.Row("rows", ref Rows, ObjectFoliage.Levels, ObjectFoliage.Levels, 1, 8);
            f.Row("keep", ref Keep, ObjectFoliage.Levels, ObjectFoliage.Levels, 0f, 1f);
        }
    }

    public sealed class TreeRosette
    {
        public CountBand Count;
        public Band Apart, Rise, Length, Pull;
        public float Foot, Sunk, Curl;
        public int Points;
        public TreeBlade Blade;

        public void Visit(TreeFields f)
        {
            f.Band("count", ref Count, 1, 60);
            f.Band("apart", ref Apart, 0f, 0.5f);
            f.Band("rise", ref Rise, -2f, 20f);
            f.Band("length", ref Length, 0.02f, 1f);
            f.Band("pull", ref Pull, -4f, 4f);
            f.Number("foot", ref Foot, 0.001f, 0.1f);
            f.Number("sunk", ref Sunk, 0f, 0.5f);
            f.Number("curl", ref Curl, 0f, 0.5f);
            f.Number("points", ref Points, 2, 12);
            if (f.Open("blade", Blade != null, false)) { (Blade = Blade ?? new TreeBlade()).Visit(f); f.Close(); }
        }
    }

    public sealed class TreeStems
    {
        public CountBand Count;
        public Band Apart, Lean, Size;

        public void Visit(TreeFields f)
        {
            f.Band("count", ref Count, 1, 6);
            f.Band("apart", ref Apart, 0f, 0.3f);
            f.Band("lean", ref Lean, 0f, 1f);
            f.Band("size", ref Size, 0.3f, 1f);
        }
    }

    public sealed class TreeStrands
    {
        public CountBand Count;
        public Band Length, Out;
        public float From, Least, Fall, Foot, Leafy;

        public void Visit(TreeFields f)
        {
            f.Band("count", ref Count, 1, 200);
            f.Number("from", ref From, 0f, 0.95f);
            f.Band("length", ref Length, 0.02f, 1f);
            f.Number("least", ref Least, 0f, 0.9f);
            f.Band("out", ref Out, 0f, 2f);
            f.Number("fall", ref Fall, 0f, 40f);
            f.Number("foot", ref Foot, 0.001f, 0.02f);
            f.Number("leafy", ref Leafy, 0f, 4f);
        }
    }

    public sealed class TreeWind
    {
        public Band Lean, Sweep;

        public void Visit(TreeFields f)
        {
            f.Band("lean", ref Lean, 0f, 1f);
            f.Band("sweep", ref Sweep, 0f, 1f);
        }
    }

    public sealed class TreeFarLeaves
    {
        public int Cell;

        public void Visit(TreeFields f) => f.Choice("cell", ref Cell, LeafCells.Names);
    }

    public sealed class TreeTubes
    {
        public int[] Step = Array.Empty<int>(), Roots = Array.Empty<int>();

        public void Visit(TreeFields f)
        {
            f.Row("step", ref Step, ObjectFoliage.Levels, ObjectFoliage.Levels, 1, 8);
            f.Row("roots", ref Roots, ObjectFoliage.Levels, ObjectFoliage.Levels, 0, 1);
        }
    }

    public sealed class TreeFold
    {
        public float Back;

        public void Visit(TreeFields f)
        {
            f.Number("back", ref Back, 0f, 0.95f);
        }
    }

    public sealed class TreeTaper
    {
        public float From, Least;

        public void Visit(TreeFields f)
        {
            f.Number("from", ref From, 0f, 0.95f);
            f.Number("least", ref Least, 0.1f, 1f);
        }

        public float At(float u) => u <= From ? 1f : 1f - (1f - Least) * Math.Min(1f, (u - From) / (1f - From));
    }

    public sealed class TreeLeaves
    {
        public int Cell;
        public TreeFarLeaves Far;
        public TreeTubes Tubes;
        public TreeFold Fold;
        public TreeTaper Taper;
        public float Card, Width, Along, Lift, Jitter, From, AoLow;
        public int[] Cards = Array.Empty<int>();
        public int[][] Sides = Array.Empty<int[]>();

        public void Visit(TreeFields f)
        {
            f.Choice("cell", ref Cell, LeafCells.Names);
            f.Number("card", ref Card, 0.01f, 0.4f);
            f.Number("width", ref Width, 0.2f, 3f);
            f.Number("along", ref Along, 0f, 1f);
            f.Number("lift", ref Lift, -2f, 2f);
            f.Number("jitter", ref Jitter, 0f, 2f);
            f.Number("from", ref From, 0f, 0.95f);
            f.Number("aoLow", ref AoLow, 0f, 1f);
            f.Row("cards", ref Cards, ObjectFoliage.Levels, ObjectFoliage.Levels, 0, 6000);
            f.Rows("sides", ref Sides, ObjectFoliage.Levels, 1, 6, 0, 8);
            if (f.Open("far", Far != null, false)) { (Far = Far ?? new TreeFarLeaves()).Visit(f); f.Close(); }
            if (f.Open("tubes", Tubes != null, false)) { (Tubes = Tubes ?? new TreeTubes()).Visit(f); f.Close(); }
            if (f.Open("fold", Fold != null, false)) { (Fold = Fold ?? new TreeFold()).Visit(f); f.Close(); }
            if (f.Open("taper", Taper != null, false)) { (Taper = Taper ?? new TreeTaper()).Visit(f); f.Close(); }
        }

        public int CellAt(int lod) => Far != null && lod == ObjectFoliage.Levels - 1 ? Far.Cell : Cell;
    }

    public sealed class TreeForm
    {
        public const int FurrowedBark = 0, FlakyBark = 1;
        public static readonly string[] Barks = { "furrowed", "flaky" };

        public string Id = "";
        public int Bark;
        public float Spread, ShelterReach, ShelterHeight;
        public TreeTrunk Trunk = new TreeTrunk();
        public TreeRoots Roots = new TreeRoots();
        public TreeLeaders Leaders;
        public TreeScaffolds Scaffolds;
        public TreeWhorls Whorls;
        public TreeRosette Rosette;
        public TreeStems Stems;
        public TreeStrands Strands;
        public TreeWind Wind;
        public TreeCanopy Canopy;
        public TreeLeaves Leaves = new TreeLeaves();

        public void Visit(TreeFields f)
        {
            f.Choice("bark", ref Bark, Barks);
            f.Number("spread", ref Spread, 0.05f, 2f);
            f.Number("shelterReach", ref ShelterReach, 0.05f, 0.5f);
            f.Number("shelterHeight", ref ShelterHeight, 0.05f, 1f);
            if (f.Open("trunk", true, true)) { Trunk.Visit(f); f.Close(); }
            if (f.Open("roots", true, true)) { Roots.Visit(f); f.Close(); }
            if (f.Open("leaders", Leaders != null, false)) { (Leaders = Leaders ?? new TreeLeaders()).Visit(f); f.Close(); }
            if (f.Open("scaffolds", Scaffolds != null, false)) { (Scaffolds = Scaffolds ?? new TreeScaffolds()).Visit(f); f.Close(); }
            if (f.Open("whorls", Whorls != null, false)) { (Whorls = Whorls ?? new TreeWhorls()).Visit(f); f.Close(); }
            if (f.Open("rosette", Rosette != null, false)) { (Rosette = Rosette ?? new TreeRosette()).Visit(f); f.Close(); }
            if (f.Open("stems", Stems != null, false)) { (Stems = Stems ?? new TreeStems()).Visit(f); f.Close(); }
            if (f.Open("strands", Strands != null, false)) { (Strands = Strands ?? new TreeStrands()).Visit(f); f.Close(); }
            if (f.Open("wind", Wind != null, false)) { (Wind = Wind ?? new TreeWind()).Visit(f); f.Close(); }
            if (f.Open("canopy", Canopy != null, false)) { (Canopy = Canopy ?? new TreeCanopy()).Visit(f); f.Close(); }
            if (f.Open("leaves", true, true)) { Leaves.Visit(f); f.Close(); }
        }

        public void Validate(List<string> errors)
        {
            if (string.IsNullOrEmpty(Id)) errors.Add("tree form without id");
            if ((Leaders != null ? 1 : 0) + (Scaffolds != null ? 1 : 0) + (Whorls != null ? 1 : 0) + (Rosette != null ? 1 : 0) != 1) errors.Add("tree form " + Id + ": needs exactly one of leaders, scaffolds, whorls and rosette");
            if (Leaders != null && Leaders.Split != null && Canopy == null) errors.Add("tree form " + Id + ": leaders.split needs a canopy to grow up to");
            if (Scaffolds != null && Scaffolds.Arms != null && !Scaffolds.Arms.Profile.Rises()) errors.Add("tree form " + Id + ": scaffolds.arms.profile.heights must rise from 0 to 1, with one width each");
            for (int k = 1; k < Leaves.Cards.Length; k++)
                if (Leaves.Cards[k] > Leaves.Cards[k - 1]) errors.Add("tree form " + Id + ": leaves.cards must not grow with distance");
            if (Trunk.Profile != null && !Trunk.Profile.Rises()) errors.Add("tree form " + Id + ": trunk.profile.heights must rise from 0 to 1, with one width each");
            if (Whorls == null) return;
            var h = Whorls.Heights;
            bool rises = h.Length > 1 && h[0] == 0f && h[h.Length - 1] == 1f && Whorls.Widths.Length == h.Length;
            for (int k = 1; rises && k < h.Length; k++) rises = h[k] > h[k - 1];
            if (!rises) errors.Add("tree form " + Id + ": whorls.heights must rise from 0 to 1, with one width each");
        }

        public ulong Print()
        {
            var p = new Printer();
            Visit(p);
            return p.Hash;
        }

        sealed class Printer : TreeFields
        {
            public ulong Hash = 0x9E3779B97F4A7C15UL;

            void Mix(uint v) => Hash = Rng.Mix(Hash ^ v);

            public override bool Open(string name, bool present, bool required)
            {
                Mix(present ? 1u : 0u);
                return present;
            }

            public override void Close() { }

            protected override float[] Values(string name, float[] now)
            {
                Mix((uint)now.Length);
                foreach (float v in now) Mix((uint)BitConverter.SingleToInt32Bits(v));
                return now;
            }

            protected override List<float[]> Rows(string name, List<float[]> now)
            {
                Mix((uint)now.Count);
                foreach (var row in now) Values(name, row);
                return now;
            }

            protected override string Word(string name, string now)
            {
                foreach (char c in now) Mix(c);
                return now;
            }

            protected override void Fault(string name, string need) { }
        }
    }
}
