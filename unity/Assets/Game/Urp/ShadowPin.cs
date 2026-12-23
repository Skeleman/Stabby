using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game.Urp
{
    public sealed class ShadowPin : ScriptableRenderPass
    {
        struct Grid
        {
            public Matrix4x4 View, Projection;
            public double HalfTexels, ShiftX, ShiftY;

            public bool Turned(in Matrix4x4 view) => View.m20 != view.m20 || View.m21 != view.m21 || View.m22 != view.m22 || View.m00 != view.m00 || View.m01 != view.m01 || View.m02 != view.m02;

            public void At(Vector3 p, out double x, out double y)
            {
                x = (Projection.m00 * ((double)View.m00 * p.x + (double)View.m01 * p.y + (double)View.m02 * p.z + View.m03) + Projection.m03) * HalfTexels + ShiftX;
                y = (Projection.m11 * ((double)View.m10 * p.x + (double)View.m11 * p.y + (double)View.m12 * p.z + View.m13) + Projection.m13) * HalfTexels + ShiftY;
            }
        }

        static readonly Dictionary<Camera, ShadowPin> Passes = new Dictionary<Camera, ShadowPin>();

        public static float AheadM = 10f, AboveM = 8f;

        readonly Grid[] grids = new Grid[4];
        bool started;

        ShadowPin() => renderPassEvent = RenderPassEvent.BeforeRenderingShadows;

        public static void Enable()
        {
            Disable();
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        public static void Disable()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            Passes.Clear();
        }

        static void Enqueue(ScriptableRenderContext context, Camera cam)
        {
            if (cam.cameraType != CameraType.Game) return;
            if (!Passes.TryGetValue(cam, out var pass)) Passes.Add(cam, pass = new ShadowPin());
            cam.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            int index = frame.Get<UniversalLightData>().mainLightIndex;
            var shadows = frame.Get<UniversalShadowData>();
            if (index < 0 || !shadows.visibleLightsShadowCullingInfos.IsCreated) return;
            var slices = shadows.visibleLightsShadowCullingInfos[index].slices;
            if (!slices.IsCreated) return;
            for (int i = 0; i < slices.Length && i < grids.Length; i++)
            {
                var slice = slices[i];
                var now = new Grid { View = slice.viewMatrix, Projection = slice.projectionMatrix, HalfTexels = slice.resolution * 0.5 };
                ref var last = ref grids[i];
                if (started && last.Turned(now.View))
                {
                    var eye = frame.Get<UniversalCameraData>().camera.transform;
                    var anchor = eye.position + Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized * AheadM + Vector3.up * AboveM;
                    last.At(anchor, out double lx, out double ly);
                    now.At(anchor, out double nx, out double ny);
                    now.ShiftX = lx - nx - Math.Round(lx - nx);
                    now.ShiftY = ly - ny - Math.Round(ly - ny);
                }
                else (now.ShiftX, now.ShiftY) = (last.ShiftX, last.ShiftY);
                last = now;
                slice.projectionMatrix.m03 += (float)(now.ShiftX / now.HalfTexels);
                slice.projectionMatrix.m13 += (float)(now.ShiftY / now.HalfTexels);
                slice.shadowTransform.m03 += (float)(now.ShiftX / shadows.mainLightRenderTargetWidth);
                slice.shadowTransform.m13 += (float)(now.ShiftY / shadows.mainLightRenderTargetHeight);
                slices[i] = slice;
            }
            started = true;
        }
    }
}
