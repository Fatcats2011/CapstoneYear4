using UnityEngine;

/// <summary>
/// A boosting player goes straight through the other players: nobody stops them. On a player's ball (BallDriving adds
/// it): while either of two players boosts, their balls don't touch. They turn solid to each other again once the boost
/// is over and they're apart, so a boost that ends inside someone never shoves them out. Only the balls: the steal
/// trigger (OrderHandler) is its own collider, so boosting into someone still steals. Another machine's ball doesn't
/// run this, but this machine's balls pass through it by the boost its owner sends (BallDriving.ShowRemote)
/// </summary>
public class BoostThrough : MonoBehaviour
{
    /// <summary>The gap between two balls (metres) before they're solid to each other again</summary>
    public const float CLEAR = 0.1f;

    BallDriving driving;
    Collider ball;

    internal static BoostThrough AddTo(BallDriving driving)
    {
        if (driving == null || driving.Sphere == null)
            return null;
        BoostThrough through = driving.Sphere.GetComponent<BoostThrough>();
        if (through == null)
            through = driving.Sphere.AddComponent<BoostThrough>();
        through.driving = driving;
        through.ball = driving.Sphere.GetComponent<Collider>();
        return through;
    }

    void FixedUpdate()
    {
        PlayerInstantiate players = PlayerInstantiate.Instance;
        if (players == null || driving == null || ball == null)
            return;

        for (int i = 0; i < Constants.MAX_PLAYERS; i++)
        {
            OrderHandler other = OrderSync.HandlerIn(i);
            BallDriving rival = other != null ? other.GetComponent<BallDriving>() : null;
            if (rival == null || rival == driving || rival.Sphere == null)
                continue;
            Collider rivalBall = rival.Sphere.GetComponent<Collider>();
            if (rivalBall != null)
                Set(ball, rivalBall, driving.Boosting || rival.Boosting);
        }
    }

    /// <summary>Whether two balls pass through each other: while either boosts, and until they're apart again after it</summary>
    public static bool Passes(bool eitherBoosting, bool passing, float gap)
    {
        return eitherBoosting || passing && gap < CLEAR;
    }

    /// <summary>Makes two balls pass through each other, or solid again (Passes). Unity forgets it when a ball is
    /// switched off (a respawn), so what it holds now is read, never remembered here</summary>
    internal static void Set(Collider a, Collider b, bool eitherBoosting)
    {
        if (!a.enabled || !b.enabled || !a.gameObject.activeInHierarchy || !b.gameObject.activeInHierarchy)
            return;
        bool passing = Physics.GetIgnoreCollision(a, b);
        float gap = Vector3.Distance(a.bounds.center, b.bounds.center) - a.bounds.extents.x - b.bounds.extents.x;
        bool passes = Passes(eitherBoosting, passing, gap);
        if (passes != passing)
            Physics.IgnoreCollision(a, b, passes);
    }
}
