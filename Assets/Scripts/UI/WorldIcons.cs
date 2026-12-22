using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// One player's icons in the world (the arrows over the other players, the orders' packages and their prices), drawn by
/// that view's HUD camera, under the HUD, exactly as the icon camera sees them: everything on its layers. The icon camera
/// drew them itself: a whole camera a player, for a few sprites (docs/performance.md). It still aims them, and draws them
/// only while the HUD's camera doesn't draw
/// </summary>
[DefaultExecutionOrder(1001)] // after PlayerCameraResizer has turned this frame's cameras on and off
public class WorldIcons : MonoBehaviour
{
    class IconPass : ScriptableRenderPass
    {
        static readonly int EYE_POSITION = Shader.PropertyToID("_WorldSpaceCameraPos"); // the prices' text reads it
        static readonly List<ShaderTagId> SHADERS = new List<ShaderTagId>
        {
            new ShaderTagId("SRPDefaultUnlit"), new ShaderTagId("UniversalForward"), new ShaderTagId("UniversalForwardOnly")
        };

        public Camera Eye;
        public CullingResults Seen;

        public IconPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingOpaques; // over the view, under the HUD
            profilingSampler = new ProfilingSampler(nameof(WorldIcons));
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            ref CameraData hud = ref renderingData.cameraData;
            Matrix4x4 projection = GL.GetGPUProjectionMatrix(Eye.projectionMatrix, hud.IsCameraProjectionMatrixFlipped());

            CommandBuffer cmd = CommandBufferPool.Get();
            using (new ProfilingScope(cmd, profilingSampler))
            {
                RenderingUtils.SetViewAndProjectionMatrices(cmd, Eye.worldToCameraMatrix, projection, false);
                cmd.SetGlobalVector(EYE_POSITION, Eye.transform.position);
                context.ExecuteCommandBuffer(cmd);
                cmd.Clear();

                DrawingSettings drawing = new DrawingSettings(SHADERS[0], new SortingSettings(Eye) { criteria = SortingCriteria.CommonTransparent });
                for (int i = 1; i < SHADERS.Count; i++)
                    drawing.SetShaderPassName(i, SHADERS[i]);
                FilteringSettings all = new FilteringSettings(RenderQueueRange.all, Eye.cullingMask);
                context.DrawRenderers(Seen, ref drawing, ref all);

                RenderingUtils.SetViewAndProjectionMatrices(cmd, hud.GetViewMatrix(), hud.GetGPUProjectionMatrix(), false);
                cmd.SetGlobalVector(EYE_POSITION, hud.worldSpaceCameraPos);
            }
            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }
    }

    Camera eye, hud, view;
    IconPass pass;

    /// <summary>Has a view's HUD camera draw its icons, as its icon camera (the eye) sees them</summary>
    public static void Attach(GameObject player, Camera eye, Camera hud, Camera view)
    {
        if (eye == null || hud == null || view == null)
            return;
        WorldIcons icons = player.GetComponent<WorldIcons>();
        if (icons == null)
            icons = player.AddComponent<WorldIcons>();
        icons.eye = eye;
        icons.hud = hud;
        icons.view = view;
    }

    void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += Draw;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= Draw;
        if (eye != null)
            eye.enabled = true;
    }

    /// <summary>Whether the icon camera has to draw the icons itself: the HUD's camera isn't drawing over the view</summary>
    public static bool NeedsItsCamera(bool viewDraws, bool hudDraws)
    {
        return !(viewDraws && hudDraws);
    }

    internal void LateUpdate()
    {
        if (eye == null || hud == null || view == null)
            return;
        bool own = NeedsItsCamera(view.isActiveAndEnabled, hud.isActiveAndEnabled);
        if (eye.enabled != own)
            eye.enabled = own;
    }

    void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (camera != hud || eye == null || eye.enabled || !eye.TryGetCullingParameters(out ScriptableCullingParameters culling))
            return;

        culling.cullingOptions = CullingOptions.None; // no lights, shadows or occlusion for icons
        if (pass == null)
            pass = new IconPass();
        pass.Eye = eye;
        pass.Seen = context.Cull(ref culling);
        camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
    }
}
