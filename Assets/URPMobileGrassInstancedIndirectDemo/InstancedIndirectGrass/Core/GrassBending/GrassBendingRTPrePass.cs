using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;

public class GrassBendingRTPrePass : ScriptableRendererFeature
{
    class CustomRenderPass : ScriptableRenderPass
    {
        static readonly int _GrassBendingRT_pid = Shader.PropertyToID("_GrassBendingRT");
        RTHandle _GrassBendingRT_handle;
        ShaderTagId GrassBending_stid = new ShaderTagId("GrassBending");

        class PassData
        {
            internal RendererListHandle rendererListHandle;
            internal TextureHandle grassBendingRT;
            internal Matrix4x4 viewMatrix;
            internal Matrix4x4 projectionMatrix;
            internal Matrix4x4 cameraViewMatrix;
            internal Matrix4x4 cameraProjectionMatrix;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (!InstancedIndirectGrassRenderer.instance)
            {
                Debug.LogWarning("InstancedIndirectGrassRenderer not found, abort GrassBendingRTPrePass's Execute");
                return;
            }

            UniversalRenderingData universalRenderingData = frameData.Get<UniversalRenderingData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            UniversalLightData lightData = frameData.Get<UniversalLightData>();

            //create RT descriptor
            RenderTextureDescriptor rtDesc = new RenderTextureDescriptor(512, 512, RenderTextureFormat.R8, 0);
            TextureHandle grassBendingRT = UniversalRenderer.CreateRenderGraphTexture(renderGraph, rtDesc, "_GrassBendingRT", false);
            
            //create depth texture
            RenderTextureDescriptor depthDesc = new RenderTextureDescriptor(512, 512, RenderTextureFormat.Depth, 16);
            TextureHandle depthTexture = UniversalRenderer.CreateRenderGraphTexture(renderGraph, depthDesc, "_GrassBendingDepth", false);

            //make a new view matrix that is the same as an imaginary camera above grass center 1 units and looking at grass(bird view)
            Matrix4x4 viewMatrix = Matrix4x4.TRS(InstancedIndirectGrassRenderer.instance.transform.position + new Vector3(0, 1, 0), Quaternion.LookRotation(-Vector3.up), new Vector3(1, 1, -1)).inverse;
            float sizeX = InstancedIndirectGrassRenderer.instance.transform.localScale.x;
            float sizeZ = InstancedIndirectGrassRenderer.instance.transform.localScale.z;
            Matrix4x4 projectionMatrix = Matrix4x4.Ortho(-sizeX, sizeX, -sizeZ, sizeZ, 0.5f, 1.5f);

            //setup renderer list
            RendererListParams rendererListParams = new RendererListParams(universalRenderingData.cullResults, new DrawingSettings(GrassBending_stid, new SortingSettings(cameraData.camera) { criteria = SortingCriteria.CommonTransparent }), new FilteringSettings(RenderQueueRange.all));
            RendererListHandle rendererListHandle = renderGraph.CreateRendererList(rendererListParams);

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Grass Bending RT Pass", out var passData))
            {
                passData.rendererListHandle = rendererListHandle;
                passData.grassBendingRT = grassBendingRT;
                passData.viewMatrix = viewMatrix;
                passData.projectionMatrix = projectionMatrix;
                passData.cameraViewMatrix = cameraData.camera.worldToCameraMatrix;
                passData.cameraProjectionMatrix = cameraData.camera.projectionMatrix;

                builder.UseRendererList(rendererListHandle);
                builder.SetRenderAttachment(grassBendingRT, 0);
                builder.SetRenderAttachmentDepth(depthTexture);
                builder.SetGlobalTextureAfterPass(grassBendingRT, _GrassBendingRT_pid);

                builder.AllowPassCulling(false);

                builder.SetRenderFunc((PassData data, RasterGraphContext context) =>
                {
                    context.cmd.ClearRenderTarget(true, true, Color.white);
                    
                    //set custom view and projection matrices
                    context.cmd.SetViewProjectionMatrices(data.viewMatrix, data.projectionMatrix);
                    context.cmd.DrawRendererList(data.rendererListHandle);
                    
                    //restore camera matrices
                    context.cmd.SetViewProjectionMatrices(data.cameraViewMatrix, data.cameraProjectionMatrix);
                });
            }
        }
    }

    CustomRenderPass m_ScriptablePass;

    public override void Create()
    {
        m_ScriptablePass = new CustomRenderPass();
        m_ScriptablePass.renderPassEvent = RenderPassEvent.AfterRenderingPrePasses;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        renderer.EnqueuePass(m_ScriptablePass);
    }
}


