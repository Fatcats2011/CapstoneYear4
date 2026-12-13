using UnityEngine;

/// <summary>
/// On a player's ball: what its hits and landings feel like in their pad (HapticRules has the numbers). Hitting a wall or
/// scenery: a scrape or a thud by the impact speed. Running into another scooter: a bump by the closing speed, more for
/// the one who was hit; boosting into someone is a steal or a clash instead, felt there (BallDriving). Landing: a tick
/// after a hop, a thump after real airtime, by the air time and fall speed. BallDriving adds it; the Rumbler decides
/// whether the pad shakes, so a CPU driver's or another machine's ball does nothing
/// </summary>
public class HapticImpacts : MonoBehaviour
{
    BallDriving driving;
    Rumbler rumbler;
    Rigidbody body;

    // The ball's velocity at the last physics step (a collision's own step has already changed it)
    Vector3 lastVelocity;
    // Seconds off the ground, and the fastest it was falling meanwhile (metres a second, down)
    float airTime;
    float fallSpeed;
    bool wasGrounded = true;

    /// <summary>Gives a scooter's ball its hits and landings</summary>
    internal static HapticImpacts AddTo(BallDriving driving, Rumbler rumbler)
    {
        if (driving == null || driving.Sphere == null)
            return null;
        HapticImpacts impacts = driving.Sphere.GetComponent<HapticImpacts>();
        if (impacts == null)
            impacts = driving.Sphere.AddComponent<HapticImpacts>();
        impacts.driving = driving;
        impacts.rumbler = rumbler;
        impacts.body = driving.Sphere.GetComponent<Rigidbody>();
        return impacts;
    }

    bool Feels => driving != null && rumbler != null && rumbler.Feels;

    void FixedUpdate()
    {
        if (!Feels || body == null)
            return;

        // Frozen (a cutscene, a respawn) or hidden: no flight to land from
        if (driving.Frozen || driving.Respawn != null && (driving.Respawn.IsRespawning || driving.Respawn.RiderHidden))
        {
            airTime = 0f;
            fallSpeed = 0f;
            wasGrounded = true;
            lastVelocity = body.velocity;
            return;
        }

        bool grounded = driving.Grounded;
        if (!grounded)
        {
            airTime += Time.fixedDeltaTime;
            fallSpeed = Mathf.Max(fallSpeed, -body.velocity.y);
        }
        else if (!wasGrounded)
        {
            HapticKind kind = HapticRules.LandingKind(airTime);
            if (kind != HapticKind.None)
                rumbler.Play(kind, kind == HapticKind.Land ? HapticRules.LandingScale(airTime, fallSpeed) : 1f);
            airTime = 0f;
            fallSpeed = 0f;
        }
        wasGrounded = grounded;
        lastVelocity = body.velocity;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (collision.contactCount == 0 || !Feels || driving.Phasing)
            return;

        Vector3 normal = collision.GetContact(0).normal; // out of what was hit, towards this ball
        float closing = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal));
        Collider other = collision.collider;

        // Another scooter (found as the cardboard cutout finds one: CutoutHandler)
        Transform parent = other.transform.parent;
        OrderHandler scooter = parent != null ? parent.GetComponentInChildren<OrderHandler>(true) : null;
        if (scooter != null)
        {
            // Boosting into someone is a steal or a clash: felt there
            if (driving.Boosting || scooter.IsBoosting)
                return;
            float scale = HapticRules.ImpactScale(closing, HapticRules.BUMP_SPEED, HapticRules.FULL_SPEED);
            if (scale <= 0f)
                return;
            float ownApproach = Vector3.Dot(lastVelocity, -normal);
            rumbler.Play(HapticRules.BumpVictim(ownApproach, closing) ? HapticKind.BumpVictim : HapticKind.Bump, scale);
            return;
        }

        // Light things knocked about (cans, bins, pedestrians' props) aren't a wall: a very faint kick
        Rigidbody hitBody = collision.rigidbody;
        if (hitBody != null && !hitBody.isKinematic)
        {
            rumbler.Play(HapticKind.Kick);
            return;
        }

        HapticKind kind = HapticRules.WallKind(closing, normal.y);
        if (kind != HapticKind.None)
            rumbler.Play(kind, HapticRules.WallScale(kind, closing));
    }
}
