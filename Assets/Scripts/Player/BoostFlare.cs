using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// A boost leaves a trail of sparks that everyone sees but the boosting player: the others' views draw them, that
/// player's own cameras (and their phase camera) don't, so their screen stays clear. It's the game's own impact spark
/// burst (PeterSparker), dropped along the way while the scooter boosts, so no new art. Online it shows for another
/// machine's scooter too: its boost arrives with its flags (BallDriving.ShowRemote raises OnBoostStart). A scooter with no
/// view of its own here (a CPU driver, another machine's player) hides it from no camera. The cameras are told apart as
/// they render, not by layer: every layer a view draws is shared, and the per-player ones are drawn by their own player only
/// </summary>
public class BoostFlare : MonoBehaviour
{
    /// <summary>How much larger than a bump's sparks each burst is</summary>
    public const float BURST_SCALE = 1.25f;

    /// <summary>Seconds between bursts while boosting</summary>
    public const float BURST_EVERY = 0.15f;

    /// <summary>The most seconds a boost drops bursts for (a boost lasts about 1.6 s)</summary>
    public const float MAX_SECONDS = 2.5f;

    const float BURST_LIFE = 1.2f;

    BallDriving ball;
    PlayerCameraResizer view;
    readonly List<ParticleSystemRenderer> drawn = new List<ParticleSystemRenderer>();
    readonly List<ParticleSystemRenderer> hidden = new List<ParticleSystemRenderer>();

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

    void OnEnable()
    {
        ball = GetComponent<BallDriving>();
        view = GetComponentInParent<PlayerCameraResizer>(true);
        if (ball != null)
            ball.OnBoostStart += Begin;
        RenderPipelineManager.beginCameraRendering += HideFromOwner;
        RenderPipelineManager.endCameraRendering += ShowAgain;
    }

    void OnDisable()
    {
        if (ball != null)
            ball.OnBoostStart -= Begin;
        RenderPipelineManager.beginCameraRendering -= HideFromOwner;
        RenderPipelineManager.endCameraRendering -= ShowAgain;
        hidden.Clear();
    }

    void Begin()
    {
        if (isActiveAndEnabled)
            StartCoroutine(Drop());
    }

    IEnumerator Drop()
    {
        float since = 0f;
        do
        {
            if (ball != null && ball.Sphere != null)
                Burst(ball.Sphere.transform.position + Vector3.up * 0.4f);
            yield return new WaitForSeconds(BURST_EVERY);
            since += BURST_EVERY;
        }
        while (ball != null && ball.Boosting && since < MAX_SECONDS);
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
        drawn.RemoveAll(renderer => renderer == null);
        drawn.AddRange(burst.GetComponentsInChildren<ParticleSystemRenderer>(true));
        Destroy(burst, BURST_LIFE);
    }

    // Before each camera draws: the bursts are off for the boosting player's own cameras
    void HideFromOwner(ScriptableRenderContext context, Camera camera)
    {
        if (view == null || drawn.Count == 0 || !IsOwnCamera(camera, view.referenceCam, view.phaseCamera))
            return;

        foreach (ParticleSystemRenderer renderer in drawn)
        {
            if (renderer != null && renderer.enabled)
            {
                renderer.enabled = false;
                hidden.Add(renderer);
            }
        }
    }

    void ShowAgain(ScriptableRenderContext context, Camera camera)
    {
        if (hidden.Count == 0)
            return;

        foreach (ParticleSystemRenderer renderer in hidden)
        {
            if (renderer != null)
                renderer.enabled = true;
        }
        hidden.Clear();
    }
}
