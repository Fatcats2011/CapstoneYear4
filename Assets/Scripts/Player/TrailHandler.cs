using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// This class handles the trail renders for boosting and eventually drifting.
/// </summary>
public class TrailHandler : MonoBehaviour
{
    private BallDriving ball;
    [Tooltip("Whatever trails you want enabled during the boost.")]
    [SerializeField] private TrailRenderer[] boostTrails;
    private float[] trailTime;

    [Tooltip("Speed at which the boost trails shrink and grow.")]
    [SerializeField] private float boostTrailMulitplier = 1f;

    /// <summary>The first boost trail's material (the highlight reel's stand-ins trail with it), or null</summary>
    internal Material BoostTrailMaterial
    {
        get { return boostTrails != null && boostTrails.Length > 0 && boostTrails[0] != null ? boostTrails[0].sharedMaterial : null; }
    }

    // Start is called before the first frame update
    void Start()
    {
        ball = GetComponent<BallDriving>();
        trailTime = new float[boostTrails.Length];
        for(int i=0;i<boostTrails.Length; i++)
        {
            trailTime[i] = boostTrails[i].time;
            boostTrails[i].time = 0;
            boostTrails[i].gameObject.SetActive(false);
        }
        ball.OnBoostStart += GrowBoostTrail;
        BoostFlare.AttachTo(ball); // the wisps round it while boosting, which the boosting player's own view doesn't draw
        SpiritTears.AttachTo(ball); // the walls it boosts through tear open, for everyone else
        ClashRings.Ready(); // the shockwave where two boosting players hit each other, made before the first one
        Handovers.Ready(); // what a pickup and a drop-off look like, too
        ModeEffects.Ready(); // and a timed mode's blast, drain, crown light and gold strike
    }

    /// <summary>
    /// This method will start the coroutine to grow the boost trail.
    /// </summary>
    public void GrowBoostTrail()
    {
        for(int i=0;i<boostTrails.Length; i++)
        {
            StartCoroutine(LerpBoost(boostTrails[i], trailTime[i]));
        }
    }

    /// <summary>
    /// This coroutine will grow and shrink the trail.
    /// </summary>
    /// <param name="trail">Trail to be grown and shrunk</param>
    /// <param name="maxTime">Maximum time value to the grown to</param>
    /// <returns></returns>
    private IEnumerator LerpBoost(TrailRenderer trail, float maxTime)
    {
        trail.gameObject.SetActive(true);
        float startTime = trail.time;
        float elapsedTime = 0;
        while (trail.time < maxTime)
        {
            trail.time = Mathf.Lerp(startTime, maxTime, elapsedTime);
            elapsedTime += Time.deltaTime * boostTrailMulitplier;
            yield return null;
        }
        elapsedTime = 0;
        while(ball.Boosting)
        {
            yield return null;
        }

        while(trail.time > 0)
        {
            trail.time = Mathf.Lerp(maxTime, startTime, elapsedTime);
            elapsedTime += Time.deltaTime * boostTrailMulitplier;
            yield return null;
        }
        trail.gameObject.SetActive(false);
    }
}
