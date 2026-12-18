using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// What everyone sees of a boost but the boosting player, whose own view stays clear: the wisps racing round its ghost
/// (SpiritWisps), and the sparks where it goes through a wall (SpiritTears asks for those). The player's own cameras, and
/// their phase camera, skip both. Online it shows for another machine's scooter too: its boost arrives with its flags
/// (BallDriving.ShowRemote). A scooter with no view of its own here (a CPU driver, another machine's player) hides it from
/// no camera. The cameras are told apart as they render, not by layer: every layer a view draws is shared, and the
/// per-player ones are drawn by their own player only
/// </summary>
public class BoostFlare : MonoBehaviour
{
    /// <summary>How much larger than a bump's sparks each burst is</summary>
    public const float BURST_SCALE = 1.25f;

    const float BURST_LIFE = 1.2f;

    BallDriving ball;
    PlayerCameraResizer view;
    SpiritWisps wisps;
    Renderer body;
    readonly List<ParticleSystemRenderer> drawn = new List<ParticleSystemRenderer>();
    readonly List<Renderer> hidden = new List<Renderer>();

    /// <summary>Gives a scooter its flare, once</summary>
    public static void AttachTo(BallDriving driving)
    {
        if (driving != null && driving.GetComponent<BoostFlare>() == null)
            driving.gameObject.AddComponent<BoostFlare>();
    }

    /// <summary>Whether a camera is one of a view's own: its main camera, or the phase camera that takes over while phasing</summary>
    public static bool IsOwnCamera(Camera camera, Camera main, Camera phase)
    {
        return camera != null && (camera == main || camera == phase);
    }

    internal void OnEnable()
    {
        ball = GetComponent<BallDriving>();
        view = GetComponentInParent<PlayerCameraResizer>(true);
        if (wisps == null)
            wisps = SpiritWisps.Make(transform);
        RenderPipelineManager.beginCameraRendering += HideFromOwner;
        RenderPipelineManager.endCameraRendering += ShowAgain;
    }

    internal void OnDisable()
    {
        if (wisps != null)
            wisps.PutOut();
        RenderPipelineManager.beginCameraRendering -= HideFromOwner;
        RenderPipelineManager.endCameraRendering -= ShowAgain;
        hidden.Clear();
    }

    // After the scooter has moved (BallDriving.Update)
    internal void LateUpdate()
    {
        if (ball == null || wisps == null)
            return;
        // Hidden in the water, or held still by a respawn or the end of the round: no wisps left behind
        if (ball.Frozen || (ball.Respawn != null && ball.Respawn.RiderHidden))
        {
            wisps.PutOut();
            return;
        }
        if (!ball.Boosting && !wisps.Showing)
            return;
        if (body == null)
            body = SpiritTears.BodyOf(transform);
        wisps.Show(transform.position, transform.forward, SpiritTears.ColourOf(body), ball.Boosting, Time.deltaTime);
    }

    /// <summary>One burst of sparks at a spot, which this player's own cameras don't draw (a wall they go through: SpiritTears)</summary>
    internal void Burst(Vector3 at)
    {
        PeterSparker sparker = PeterSparker.Instance;
        GameObject template = sparker != null ? sparker.ImpactTemplate : null;
        if (template == null)
            return;

        GameObject burst = Instantiate(template, at, Quaternion.identity);
        PeterSparker.ScaleBurst(burst, BURST_SCALE);
        // RenderInPhase, as the tear it comes with: a boosting rival's purple view paints over every other layer
        foreach (Transform part in burst.GetComponentsInChildren<Transform>(true))
            part.gameObject.layer = ClashRings.LAYER;
        drawn.RemoveAll(renderer => renderer == null);
        drawn.AddRange(burst.GetComponentsInChildren<ParticleSystemRenderer>(true));
        Destroy(burst, BURST_LIFE);
    }

    // Before each camera draws: the wisps and the sparks are off for the boosting player's own cameras
    internal void HideFromOwner(ScriptableRenderContext context, Camera camera)
    {
        if (view == null || !IsOwnCamera(camera, view.referenceCam, view.phaseCamera))
            return;

        if (wisps != null && wisps.Showing)
            Hide(wisps.Renderer);
        foreach (ParticleSystemRenderer renderer in drawn)
            Hide(renderer);
    }

    void Hide(Renderer renderer)
    {
        if (renderer == null || !renderer.enabled)
            return;
        renderer.enabled = false;
        hidden.Add(renderer);
    }

    internal void ShowAgain(ScriptableRenderContext context, Camera camera)
    {
        if (hidden.Count == 0)
            return;

        foreach (Renderer renderer in hidden)
        {
            if (renderer != null)
                renderer.enabled = true;
        }
        hidden.Clear();
    }
}
