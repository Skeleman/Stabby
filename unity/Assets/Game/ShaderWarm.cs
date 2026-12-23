using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Shaders;

namespace Stabby.Game
{
    public sealed class ShaderWarm
    {
        const int SettleFrames = 3;
        const float AheadM = 1f, SizeM = 0.005f;
        readonly HashSet<Material> known = new HashSet<Material>();
        readonly HashSet<string> drawn = new HashSet<string>();
        readonly List<Material> plain = new List<Material>();
        readonly List<Entity> batched = new List<Entity>();
        readonly SortedSet<string> missed = new SortedSet<string>(StringComparer.Ordinal);
        Mesh mesh;
        BatchMeshID meshId;
        uint next = 1;
        int quiet, loading, late;
        float nextReport;

        public int Materials => known.Count;

        public bool Step(Unity.Entities.World view, Camera cam)
        {
            var graphics = view?.GetExistingSystemManaged<EntitiesGraphicsSystem>();
            if (graphics == null || !graphics.Enabled || cam == null) return true;
            if (mesh == null)
            {
                mesh = Corner();
                meshId = graphics.RegisterMesh(mesh);
            }
            var em = view.EntityManager;
            var budget = new FrameBudget(FrameBudget.WarmMaterials);
            quiet++;
            while (budget.Take(1) && Add(em, graphics)) quiet = 0;
            var at = Matrix4x4.TRS(cam.ViewportToWorldPoint(new Vector3(0f, 1f, AheadM)), cam.transform.rotation, Vector3.one);
            foreach (var e in batched) em.SetComponentData(e, new LocalToWorld { Value = at });
            foreach (var m in plain)
                Graphics.RenderMesh(new RenderParams(m) { worldBounds = new Bounds(at.GetPosition(), Vector3.one), shadowCastingMode = ShadowCastingMode.On, receiveShadows = true }, mesh, 0, at);
            return quiet >= SettleFrames;
        }

        bool Add(EntityManager em, EntitiesGraphicsSystem graphics)
        {
            var id = new BatchMaterialID { value = next };
            var m = graphics.GetMaterial(id);
            if (m != null)
            {
                next++;
                known.Add(m);
                var e = em.CreateEntity(typeof(LocalToWorld));
                RenderMeshUtility.AddComponents(e, em, new RenderMeshDescription(ShadowCastingMode.On), new MaterialMeshInfo(id, meshId));
                em.SetComponentData(e, new RenderBounds { Value = new AABB { Extents = 1f } });
                batched.Add(e);
                return true;
            }
            if (!GameStatus.TerrainBuilt) return false;
            foreach (var p in Ours())
            {
                if (!known.Add(p)) continue;
                plain.Add(p);
                return true;
            }
            return false;
        }

        public void End(Unity.Entities.World view)
        {
            if (mesh == null || view == null) return;
            foreach (var e in batched) view.EntityManager.DestroyEntity(e);
            batched.Clear();
            plain.Clear();
            view.GetExistingSystemManaged<EntitiesGraphicsSystem>().UnregisterMesh(meshId);
            UnityEngine.Object.Destroy(mesh);
            drawn.UnionWith(Ours().Select(Variant));
            GameStatus.Live["~shader warm-up"] = Coverage;
        }

        public void Watch()
        {
            float every = GraphicsSwitches.ReportSeconds, now = Time.realtimeSinceStartup;
            if (Application.isEditor || every <= 0f) return;
            if (!GameStatus.Live.ContainsKey("~shader programs")) GameStatus.Live["~shader programs"] = Programs;
            if (!GameStatus.WorldReady)
            {
                loading += Created();
                return;
            }
            late += Created();
            if (now < nextReport) return;
            nextReport = now + every;
            Debug.Log($"status at {now:F0} s\n{GameStatus.Report()}");
        }

        string Coverage()
        {
            var since = Ours().Select(Variant).Where(v => !drawn.Contains(v)).Distinct().ToArray();
            return $"shader warm-up: {known.Count} materials drawn while loading, {since.Length} new shader or keyword sets since world ready{Names(since)}";
        }

        string Programs() => $"shader programs created: {loading} while loading, {late} since world ready{Names(missed)}";

        static string Names(IEnumerable<string> names) => names.Any() ? ": " + string.Join(", ", names) : "";

        static IEnumerable<Material> Ours() =>
            Resources.FindObjectsOfTypeAll<Material>().Where(m => m.shader != null && m.shader.name.StartsWith("Stabby/", StringComparison.Ordinal));

        static string Variant(Material m) => string.Join(" ", m.shaderKeywords.OrderBy(k => k, StringComparer.Ordinal).Prepend(m.shader.name));

        int Created()
        {
            int count = (int)VariantsUploadedToGpuLastFrame.count;
            for (int i = 0; GameStatus.WorldReady && i < count; i++)
            {
                var made = VariantsUploadedToGpuLastFrame.GetUploadData((uint)i);
                if (made.shader != null) missed.Add($"{made.shader.name} {made.shader.FindPassTagValue((int)made.passIdentifier.SubshaderIndex, (int)made.passIdentifier.PassIndex, new ShaderTagId("LightMode")).name}");
            }
            return count;
        }

        static Mesh Corner()
        {
            var m = new Mesh
            {
                name = "Stabby shader warm-up",
                vertices = new[] { Vector3.zero, Vector3.right * SizeM, Vector3.down * SizeM },
                normals = new[] { Vector3.back, Vector3.back, Vector3.back },
                tangents = new Vector4[3],
                colors = new Color[3],
            };
            for (int k = 0; k < 8; k++) m.SetUVs(k, new Vector4[3]);
            m.triangles = new[] { 0, 1, 2, 0, 2, 1 };
            m.bounds = new Bounds(Vector3.zero, Vector3.one);
            return m;
        }
    }
}
