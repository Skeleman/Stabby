using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Stabby.World;

namespace Stabby.Game.Editor
{
    public sealed class CreaturePreview : IDisposable
    {
        public float Yaw = 145, Pitch = 14, Zoom = 1, Phase;
        public bool Walk;
        public ulong Seed;
        public string Error { get; private set; }
        public CreatureDef Def => def;
        public CreatureBody Body => body;

        PreviewRenderUtility util;
        Material mat;
        MaterialPropertyBlock block;
        readonly List<Mesh> meshes = new List<Mesh>();
        CreatureBuildSystem.Kit kit;
        CreatureDef def;
        CreatureBody body;
        BlobAssetReference<CreatureRig> rig;
        BlobAssetReference<CreatureFit> fit;
        CreatureScale scale;
        int first;

        public bool Ready => kit != null;

        public void Show(CreatureLibrary lib, string id)
        {
            int b = lib.Bodies.FindIndex(d => d.Id == id);
            if (b < 0)
            {
                Error = "no body " + id;
                return;
            }
            CreatureBuildSystem.Kit next = null;
            try
            {
                next = CreatureBuildSystem.MakeKit(lib);
                var d = lib.Bodies[b];
                var bd = CreatureBody.Assemble(d, lib, Seed);
                var r = CreatureBuildSystem.Rig(d, CreatureBody.Assemble(d, lib, 0));
                var f = CreatureBuildSystem.Fit(ref r.Value, d, bd, false, out var sc);
                Release();
                kit = next;
                def = d;
                body = bd;
                rig = r;
                fit = f;
                scale = sc;
                first = kit.First[b];
                int last = b + 1 < kit.First.Length ? kit.First[b + 1] : kit.Shapes.Count;
                for (int s = first; s < last; s++) meshes.Add(Upload(kit.Verts[s], kit.Index[s]));
                Error = null;
            }
            catch (Exception e)
            {
                if (next != null && next != kit) next.Dispose();
                Error = e.Message;
            }
        }

        static Mesh Upload(float[] verts, ushort[] index)
        {
            var m = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            int count = verts.Length / CreatureMesh.Stride;
            m.SetVertexBufferParams(count, CreatureBuildSystem.Layout);
            m.SetVertexBufferData(verts, 0, 0, verts.Length);
            m.SetIndexBufferParams(index.Length, IndexFormat.UInt16);
            m.SetIndexBufferData(index, 0, 0, index.Length);
            m.subMeshCount = 1;
            m.SetSubMesh(0, new SubMeshDescriptor(0, index.Length));
            m.RecalculateBounds();
            return m;
        }

        void Setup()
        {
            if (util != null) return;
            util = new PreviewRenderUtility();
            util.camera.fieldOfView = 30;
            util.camera.nearClipPlane = 0.02f;
            util.camera.farClipPlane = 200;
            util.camera.clearFlags = CameraClearFlags.SolidColor;
            util.camera.backgroundColor = new Color(0.36f, 0.4f, 0.44f);
            util.lights[0].intensity = 1.3f;
            util.lights[0].color = new Color(1f, 0.96f, 0.9f);
            util.lights[0].transform.rotation = Quaternion.Euler(42, 120, 0);
            util.lights[1].intensity = 0.4f;
            util.ambientColor = new Color(0.3f, 0.32f, 0.36f);
            mat = new Material(Shader.Find("Stabby/Creature")) { hideFlags = HideFlags.HideAndDontSave };
            block = new MaterialPropertyBlock();
        }

        public void Draw(Rect r)
        {
            if (Event.current.type != EventType.Repaint || !Ready) return;
            Setup();
            util.BeginPreview(r, GUIStyle.none);
            Render();
            util.EndAndDrawPreview(r);
        }

        public Texture2D Capture(int w, int h)
        {
            Setup();
            util.BeginStaticPreview(new Rect(0, 0, w, h));
            if (Ready) Render();
            return util.EndStaticPreview();
        }

        void Render()
        {
            float len = math.max(body.Length, 0.2f);
            float3 target = new float3(0, 0.7f * scale.Stand, 0);
            var look = Quaternion.Euler(Pitch, Yaw, 0);
            float dist = math.max(len, 1.6f * scale.Stand) * 2.6f / math.max(Zoom, 0.05f);
            util.camera.transform.rotation = look;
            util.camera.transform.position = (Vector3)target - look * Vector3.forward * dist;

            float move = Walk ? 1 : 0;
            float run = CreaturePose.Run(ref rig.Value, move);
            float bob = scale.Stand * (move * 0.02f * math.cos(4 * math.PI * Phase) + run * 0.07f * math.sin(2 * math.PI * Phase));
            float rock = run * 0.12f * math.cos(2 * math.PI * Phase);
            var rootPos = new float3(0, scale.Stand + bob, 0);
            var rootRot = quaternion.RotateX(rock);

            int segs = rig.Value.Segments.Length;
            var pos = new NativeArray<float3>(segs, Allocator.Temp);
            var rot = new NativeArray<quaternion>(segs, Allocator.Temp);
            var end = new NativeArray<float3>(rig.Value.Parts.Length, Allocator.Temp);
            var endRot = new NativeArray<quaternion>(rig.Value.Parts.Length, Allocator.Temp);
            if (Walk)
                CreaturePose.Solve(ref rig.Value, ref fit.Value, rootPos, rootRot, Phase, move, run, 0, 0, Phase, 1, pos, rot, end, endRot);
            else
                for (int s = 0; s < segs; s++)
                {
                    pos[s] = rootPos + math.mul(rootRot, fit.Value.RestPos[s]);
                    rot[s] = math.mul(rootRot, rig.Value.RestRot[s]);
                }

            block.Clear();
            block.SetVector("_Fade", new Vector4(1, 1, 0, 0.5f * scale.Stand));
            block.SetVector("_FurBase", (Vector4)CreatureBuildSystem.Linear(body.Base));
            block.SetVector("_FurAccent", (Vector4)CreatureBuildSystem.Linear(body.Accent));
            block.SetVector("_FurDark", (Vector4)CreatureBuildSystem.Linear(body.Dark));
            block.SetVector("_StabbySky", new Color(0.55f, 0.66f, 0.82f).linear * 0.45f);
            block.SetVector("_StabbyGround", new Color(0.14f, 0.14f, 0.13f).linear);

            var trunkScale = CreatureBuildSystem.TrunkScale(body, kit.Shapes[first]);
            util.DrawMesh(meshes[0], Matrix4x4.TRS(CreaturePose.TrunkAt(scale, rootPos, rootRot), rootRot, trunkScale), mat, 0, block);
            for (int j = 0; j < math.min(segs, body.Segments.Count); j++)
            {
                var seg = body.Segments[j];
                var s = CreatureBuildSystem.SegmentScale(seg, kit.Shapes[first + seg.Shape]);
                util.DrawMesh(meshes[seg.Shape], Matrix4x4.TRS(pos[j], rot[j], s), mat, 0, block);
            }
            pos.Dispose();
            rot.Dispose();
            end.Dispose();
            endRot.Dispose();
            util.Render(true);
        }

        void Release()
        {
            foreach (var m in meshes) UnityEngine.Object.DestroyImmediate(m);
            meshes.Clear();
            if (rig.IsCreated) rig.Dispose();
            if (fit.IsCreated) fit.Dispose();
            rig = default;
            fit = default;
            kit?.Dispose();
            kit = null;
        }

        public void Dispose()
        {
            Release();
            util?.Cleanup();
            util = null;
            if (mat != null) UnityEngine.Object.DestroyImmediate(mat);
            mat = null;
        }
    }
}
