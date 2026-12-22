using UnityEngine;

/// <summary>
/// The Bounce mutator (MATCH RULES): how hard a player's ball bounces off walls and other hard objects. The physics
/// material's own bounce (BallDriving, 0.3) is today's game and stays as it is; this adds to it or takes from it, along
/// the wall's normal, so a Normal match changes nothing. Ground (landings) and things that move (scooters, cans) are
/// left alone. BallDriving adds it to the ball
/// </summary>
public class WallBounce : MonoBehaviour
{
    /// <summary>The material's bounciness (BallDriving.pMat): the bounce Normal plays</summary>
    public const float BASE_BOUNCINESS = 0.3f;
    /// <summary>The bounciness a Low and a High match gives a wall hit: Low nearly deadens it, High throws the player back</summary>
    public const float LOW_BOUNCINESS = 0.05f, HIGH_BOUNCINESS = 0.75f;
    /// <summary>A surface this flat (the normal's y, up to) counts as a wall; flatter than that is ground or a ceiling</summary>
    public const float WALL_NORMAL_Y = 0.5f;
    /// <summary>Hits slower than this (m/s along the normal) are brushes: nothing is added</summary>
    public const float MIN_CLOSING = 2f;

    BallDriving driving;
    Rigidbody body;

    internal static WallBounce AddTo(BallDriving driving)
    {
        if (driving == null || driving.Sphere == null)
            return null;
        WallBounce bounce = driving.Sphere.GetComponent<WallBounce>();
        if (bounce == null)
            bounce = driving.Sphere.AddComponent<WallBounce>();
        bounce.driving = driving;
        bounce.body = driving.Sphere.GetComponent<Rigidbody>();
        return bounce;
    }

    /// <summary>The bounciness a level plays</summary>
    public static float Bounciness(BounceLevel level)
    {
        return level == BounceLevel.Low ? LOW_BOUNCINESS : level == BounceLevel.High ? HIGH_BOUNCINESS : BASE_BOUNCINESS;
    }

    /// <summary>
    /// The speed to add away from the surface (negative: take away) after a hit that closed at closing m/s along the normal,
    /// of a surface whose normal has this y. 0 for Normal, for ground and ceilings, and for brushes
    /// </summary>
    public static float Extra(BounceLevel level, float closing, float normalY)
    {
        if (level == BounceLevel.Normal || closing < MIN_CLOSING || Mathf.Abs(normalY) >= WALL_NORMAL_Y)
            return 0f;
        return (Bounciness(level) - BASE_BOUNCINESS) * closing;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (body == null || driving == null || collision.contactCount == 0 || MatchPhysics.Bounce == BounceLevel.Normal)
            return;
        // Another machine's ball follows its owner's: only the owner's machine bounces it
        if (RemoteAvatar.IsRemote(this) || driving.Phasing || body.isKinematic)
            return;
        // Light things knocked about (cans, bins) and other scooters aren't a wall
        Rigidbody hit = collision.rigidbody;
        if (hit != null && !hit.isKinematic)
            return;
        Transform parent = collision.collider.transform.parent;
        if (parent != null && parent.GetComponentInChildren<OrderHandler>(true) != null)
            return;

        ContactPoint contact = collision.GetContact(0);
        Vector3 away = contact.normal; // out of what was hit, towards this ball
        if (Vector3.Dot(body.position - contact.point, away) < 0f)
            away = -away;
        float closing = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, away));
        float extra = Extra(MatchPhysics.Bounce, closing, away.y);
        if (extra != 0f)
            body.AddForce(away * extra, ForceMode.VelocityChange);
    }
}
