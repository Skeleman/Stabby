using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public interface IColumnSink
    {
        void Add(in ObjectColumn c);
    }

    public interface IColumnTemplates
    {
        ObjectColumn Column(int k);
        SolidBox Box(int k);
    }

    public struct ColumnVariant
    {
        public float Height, SlabDeep, RootRadius, RootCentre, RootThick;
        public int Start, Count, BoxStart, BoxCount;
    }

    public struct ColumnPart
    {
        public const int Local = 0, Log = 1, Post = 2, Slab = 3;

        public int Kind, Variant0;
        public bool Rooted;
        public float TrunkR, OffsetX, OffsetY, OffsetZ, ScaleX, ScaleY, ScaleZ;

        public ColumnPart(ObjectPart p, bool local) : this()
        {
            Kind = local ? Local : KindOf(p.Shape);
            TrunkR = ObjectPart.IsFoliage(p.Shape) ? Math.Max(ObjectFoliage.TrunkRadius * 1.25f, p.Form?.Trunk.Foot ?? 0) : 0;
            Rooted = p.Ends == ObjectPart.EndsRooted;
            OffsetX = p.OffsetX; OffsetY = p.OffsetY; OffsetZ = p.OffsetZ;
            ScaleX = p.ScaleX; ScaleY = p.ScaleY; ScaleZ = p.ScaleZ;
        }

        static int KindOf(int shape)
        {
            if (shape == ObjectPart.Log) return Log;
            if (shape == ObjectPart.RockSlab) return Slab;
            if (shape == ObjectPart.Rock || shape == ObjectPart.Stump || shape == ObjectPart.BasaltColumns || shape == ObjectPart.Crystals ||
                shape == ObjectPart.Dripstone || shape == ObjectPart.DripColumn || ObjectPart.IsFoliage(shape)) return Post;
            throw new InvalidOperationException($"shape {ObjectPart.ShapeNames[shape]} has no collision columns");
        }

        public readonly ColumnVariant Variant(float height, string id, int part, int variant)
        {
            var v = new ColumnVariant { Height = height };
            if (Kind == Slab) ObjectMeshes.SlabForm(ObjectMeshes.Key(id, part, variant), out _, out v.SlabDeep);
            if (Kind == Log && Rooted) ObjectMeshes.RootPlate(ObjectMeshes.Key(id, part, variant), out v.RootRadius, out v.RootCentre, out v.RootThick);
            return v;
        }

        public readonly void Expand<TTemplates, TSink>(in ObjectInstance o, in ColumnVariant v, bool contact, ref TTemplates templates, ref TSink sink)
            where TTemplates : struct, IColumnTemplates where TSink : struct, IColumnSink
        {
            float tall = ScaleY * o.Size * v.Height;
            if (Kind == Local)
            {
                float rs = Math.Min(ScaleX, ScaleZ) * o.Size;
                int k = 0;
                for (int box = 0; box < v.BoxCount; box++)
                {
                    var b = templates.Box(v.BoxStart + box);
                    for (; k < b.From; k++) sink.Add(Place(o, templates.Column(v.Start + k), rs));
                    k = b.To;
                    sink.Add(b.Place(o, OffsetX, OffsetY, OffsetZ, ScaleX, ScaleY, ScaleZ));
                }
                for (; k < v.Count; k++) sink.Add(Place(o, templates.Column(v.Start + k), rs));
            }
            else if (Kind == Slab)
            {
                float wide = ScaleX * o.Size, rad = 0.45f * Math.Min(v.SlabDeep * ScaleZ, ScaleX) * o.Size;
                int count = Math.Max(1, (int)Math.Ceiling(0.5f * wide / rad));
                ObjectField.Rotate(o, 0, 1, 0, out _, out float up, out _);
                float half = 0.5f * tall * Math.Abs(up);
                for (int k = 0; k < count; k++)
                {
                    float t = count > 1 ? (wide - 2f * rad) * ((float)k / (count - 1) - 0.5f) : 0f;
                    ObjectField.Rotate(o, OffsetX * o.Size + t, OffsetY * o.Size + 0.5f * tall, OffsetZ * o.Size, out float cx, out float cy, out float cz);
                    sink.Add(new ObjectColumn { X = cx + o.X, Z = cz + o.Z, R = rad, Bottom = cy + o.Y - half, Top = cy + o.Y + half });
                }
            }
            else if (Kind == Log)
            {
                ObjectField.Rotate(o, OffsetX * o.Size, (OffsetY + 0.5f * ScaleY) * o.Size, OffsetZ * o.Size, out float cx, out float cy, out float cz);
                cx += o.X; cy += o.Y; cz += o.Z;
                float len = ScaleX * o.Size, rad = 0.5f * Math.Max(ScaleY, ScaleZ) * o.Size;
                ObjectField.Rotate(o, 1, 0, 0, out float ux, out float uy, out float uz);
                int count = Math.Max(1, Math.Min(16, (int)Math.Ceiling(len / (2 * rad))));
                for (int k = 0; k < count; k++)
                {
                    float t = ((k + 0.5f) / count - 0.5f) * len;
                    float py = cy + uy * t;
                    sink.Add(new ObjectColumn { X = cx + ux * t, Z = cz + uz * t, R = rad, Bottom = py - rad, Top = py + rad });
                }
                if (Rooted)
                {
                    float rp = v.RootRadius, yc = v.RootCentre, thick = v.RootThick;
                    float t = -0.5f * len + (0.3f - 0.5f * thick) * rad;
                    ObjectField.Rotate(o, 0, 0, 1, out float wx, out float wy, out float wz);
                    for (int k = -1; k <= 1; k++)
                    {
                        float side = 0.55f * rp * rad * k;
                        float py = cy + uy * t + wy * side;
                        sink.Add(new ObjectColumn { X = cx + ux * t + wx * side, Z = cz + uz * t + wz * side, R = 0.35f * rp * rad, Bottom = py - rad, Top = py + (yc + 0.9f * rp) * rad });
                    }
                    if (contact)
                    {
                        ObjectMeshes.PitReach(rp, thick, out float pit, out float reach);
                        t = -0.5f * len + pit * rad;
                        for (int k = -1; k <= 1; k++)
                        {
                            float side = 0.4f * reach * rad * k;
                            float py = cy + uy * t + wy * side;
                            sink.Add(new ObjectColumn { X = cx + ux * t + wx * side, Z = cz + uz * t + wz * side, R = (k == 0 ? 0.6f : 0.45f) * reach * rad, Bottom = py - rad, Top = py - rad });
                        }
                    }
                }
            }
            else if (Kind == Post)
            {
                ObjectField.Rotate(o, OffsetX * o.Size, OffsetY * o.Size, OffsetZ * o.Size, out float cx, out float cy, out float cz);
                float rad = TrunkR > 0 ? TrunkR * Math.Min(ScaleX, ScaleZ) * o.Size : 0.5f * Math.Min(ScaleX, ScaleZ) * o.Size * (contact ? 1f : 0.85f);
                ObjectField.Rotate(o, 0, 1, 0, out _, out float up, out _);
                float foot = cy + o.Y;
                sink.Add(new ObjectColumn { X = cx + o.X, Z = cz + o.Z, R = rad, Bottom = up < 0 ? foot - tall : foot, Top = up < 0 ? foot : foot + tall });
            }
        }

        public readonly ObjectColumn Place(in ObjectInstance o, in ObjectColumn c, float rs)
        {
            ObjectField.Rotate(o, (OffsetX + c.X * ScaleX) * o.Size, (OffsetY + c.Bottom * ScaleY) * o.Size, (OffsetZ + c.Z * ScaleZ) * o.Size, out float cx, out float cy, out float cz);
            return new ObjectColumn { X = cx + o.X, Z = cz + o.Z, R = c.R * rs, Bottom = cy + o.Y, Top = cy + o.Y + (c.Top - c.Bottom) * ScaleY * o.Size };
        }
    }

    public struct ColumnList : IColumnSink
    {
        public List<ObjectColumn> List;
        public readonly void Add(in ObjectColumn c) => List.Add(c);
    }

    public struct ColumnArrays : IColumnTemplates
    {
        public ObjectColumn[] Columns;
        public SolidBox[] Boxes;
        public readonly ObjectColumn Column(int k) => Columns[k];
        public readonly SolidBox Box(int k) => Boxes[k];
    }
}
