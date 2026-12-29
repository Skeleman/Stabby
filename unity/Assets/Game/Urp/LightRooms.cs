using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game.Urp
{
    public sealed class LightRooms : ScriptableRenderPass
    {
        static readonly int MidId = Shader.PropertyToID("_StabbyLightRoomMid"), HalfId = Shader.PropertyToID("_StabbyLightRoomHalf");
        static readonly List<(Light light, Vector4 mid, Vector4 half)> Rooms = new List<(Light, Vector4, Vector4)>();
        static LightRooms pass;

        readonly Vector4[] mids = new Vector4[UniversalRenderPipeline.maxVisibleAdditionalLights], halves = new Vector4[UniversalRenderPipeline.maxVisibleAdditionalLights];
        bool any = true;

        LightRooms() => renderPassEvent = RenderPassEvent.BeforeRendering;

        public static void Enable()
        {
            Disable();
            pass = new LightRooms();
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        public static void Disable()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            Clear();
        }

        public static void Clear() => Rooms.Clear();

        public static void Add(Light light, Vector4 mid, Vector4 half) => Rooms.Add((light, mid, half));

        static void Enqueue(ScriptableRenderContext context, Camera cam) => cam.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            if (Rooms.Count == 0 && !any) return;
            var data = frame.Get<UniversalLightData>();
            var lights = data.visibleLights;
            Array.Clear(halves, 0, halves.Length);
            any = false;
            for (int i = 0, k = 0; Rooms.Count > 0 && i < lights.Length && k < halves.Length; i++)
            {
                if (i == data.mainLightIndex) continue;
                var light = lights[i].light;
                foreach (var room in Rooms)
                {
                    if (!ReferenceEquals(room.light, light)) continue;
                    mids[k] = room.mid;
                    halves[k] = room.half;
                    any = true;
                    break;
                }
                k++;
            }
            Shader.SetGlobalVectorArray(MidId, mids);
            Shader.SetGlobalVectorArray(HalfId, halves);
        }
    }
}
