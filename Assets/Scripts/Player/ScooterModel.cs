using UnityEngine;

/// <summary>
/// The scooter's handling numbers as the look-ahead model needs them, read from BallDriving and MatchPhysics by
/// BallDriving.Tuning(). Plain values, so a planner can copy and tweak one
/// </summary>
public struct ScooterTuning
{
    public float AccelerationPower, SteeringPower, BoostingSteerModifier, BoostPower, BoostDuration, BoostRecharge;
    public float DriftTurnScalar, DriftTurnMinimum, DriftSidewaysScalar, DriftBoostThreshold, DriftBoostMode;
    public float DriftBoost1, DriftBoost2, DriftBoost3;
    /// <summary>The ball's drag (startingDrag) and its drag while boosting (boostingDrag)</summary>
    public float Drag, BoostingDrag;
    /// <summary>MatchPhysics.SpeedScale times the mode's engine (ModeForce): what the game scales the steering's top speed by</summary>
    public float SpeedScale;
    /// <summary>SpeedScale times the golden order's slowdown when carrying it, times the Mother Lode's when carrying that: what the game scales the force by</summary>
    public float ForceScale;
    /// <summary>MatchPhysics.TurnScale</summary>
    public float TurnScale;

    /// <summary>The speed the steering curve peaks around (the game's scaledVelocityMax): golden order and lode excluded, as in the game</summary>
    public float TopSpeed => AccelerationPower * SpeedScale * BallDriving.CSV_RATIO;
}

/// <summary>
/// How the model's slide and drag are fitted to the real scooter (Task 3 fits these from recorded drives). The numbers in
/// Default are placeholders until then
/// </summary>
public struct ScooterFit
{
    /// <summary>Seconds the model yaw takes to settle (the visible model lags the heading)</summary>
    public float FacingLag;
    /// <summary>Per second, how fast sideways speed across the push direction dies out while driving normally</summary>
    public float Grip;
    /// <summary>The same while drifting (the tyres let go)</summary>
    public float DriftGrip;
    /// <summary>Multiplies the ball's drag</summary>
    public float DragScale;

    public static readonly ScooterFit Default = new ScooterFit { FacingLag = 0.08f, Grip = 6f, DriftGrip = 3f, DragScale = 1f };
}

/// <summary>Where the scooter is and what it is doing. Y is ignored: Position and Velocity are (x, z)</summary>
public struct ScooterState
{
    public Vector2 Position, Velocity;
    /// <summary>Degrees; 0 faces +z and positive turns towards +x (Unity yaw)</summary>
    public float Heading;
    /// <summary>Degrees the visible model is turned off the heading; the push goes this way when driving normally</summary>
    public float ModelYaw;
    /// <summary>-1 or 1 while drifting, 0 when not</summary>
    public int DriftSide;
    /// <summary>A drift button press waiting for a stick direction (the game's callToDrift)</summary>
    public bool DriftWanted;
    /// <summary>Whether the drift button was down last sub-step, so a press can be told from a hold</summary>
    public bool DriftHeld;
    /// <summary>Seconds of horn boost left</summary>
    public float BoostLeft;
    /// <summary>Seconds of the boost's wheelie left: from the boost's start until its end-wheelie finishes, which outlasts the boost itself. The push follows the heading while it runs, and the recharge starts when it ends</summary>
    public float WheelieLeft;
    public float DriftPoints, BoostRechargeLeft;
}

/// <summary>What the driver asks for: stick -1..1, triggers 0..1, and the drift and boost buttons held down</summary>
public struct ScooterInput
{
    public float Steer, Accelerate, Brake;
    public bool Drift, Boost;
}

/// <summary>
/// A pure, fast copy of how the scooter (BallDriving) handles, to roll forward in the planner and try input plans. It
/// follows BallDriving.Update then FixedUpdate: drift rules, boost, steering by the speed curve, the push, then slide and
/// drag. Slide, drag and facing lag are fitted (ScooterFit); everything else is the game's own numbers
/// </summary>
public static class ScooterModel
{
    /// <summary>The longest sub-step (seconds): the game's physics step, the unit the boosts and drift points are tuned in</summary>
    public const float SUBSTEP = 0.02f;
    /// <summary>The throttle under which a drift ends (BallDriving drops the drift under it)</summary>
    public const float DRIFT_MIN_THROTTLE = 0.05f;
    /// <summary>The speed (m/s) under which a drift ends</summary>
    public const float DRIFT_MIN_SPEED = 6f;
    /// <summary>What a drift boost leaves of the speed before adding its push (BallDriving.FixedUpdate)</summary>
    public const float DRIFT_BOOST_KEEP = 0.65f;
    /// <summary>Extra decay per second at full brake: a stand-in for the ball's braking friction, not fitted yet</summary>
    public const float BRAKE_DECAY = 1.5f;
    /// <summary>The slowest speed (m/s) the game lets the ball coast to a stop from, with the throttle off</summary>
    const float STOP_SPEED = 1f;
    const float STOP_FORCE = 2f;
    /// <summary>The speed (m/s) above which drag stops doubling towards a standstill (BallDriving.Update)</summary>
    const float DRAG_RAMP_SPEED = 20f;

    /// <summary>Rolls the state forward dt seconds, in sub-steps of exactly SUBSTEP and a shorter one for what is left</summary>
    public static void Step(ref ScooterState state, in ScooterInput input, in ScooterTuning tuning, in ScooterFit fit, float dt)
    {
        if (dt <= 0f)
            return;
        int whole = Mathf.FloorToInt(dt / SUBSTEP + 0.0001f);
        for (int i = 0; i < whole; i++)
            SubStep(ref state, input, tuning, fit, SUBSTEP);
        float rest = dt - whole * SUBSTEP;
        if (rest > 0.00001f)
            SubStep(ref state, input, tuning, fit, rest);
    }

    /// <summary>The drift boost tier (0..3) for the points: strictly above the threshold times 1, 2, 3, as BallDriving.Drift does</summary>
    public static int Tier(float driftPoints, float threshold)
    {
        if (driftPoints > threshold * 3f) return 3;
        if (driftPoints > threshold * 2f) return 2;
        if (driftPoints > threshold) return 1;
        return 0;
    }

    /// <summary>
    /// How hard a drift turns for this stick: the stick -1..1 mapped to the minimum..scalar (0.3..1.4 with the prefab's
    /// values) towards the side's own direction, so full in is the most and full out the least
    /// </summary>
    public static float DriftStrength(float steer, int side, in ScooterTuning tuning)
    {
        float low = side > 0 ? tuning.DriftTurnMinimum : tuning.DriftTurnScalar;
        float high = side > 0 ? tuning.DriftTurnScalar : tuning.DriftTurnMinimum;
        return RangeMutations.Map_Linear(steer, -1f, 1f, low, high);
    }

    static void SubStep(ref ScooterState s, in ScooterInput input, in ScooterTuning t, in ScooterFit fit, float h)
    {
        float speed = s.Velocity.magnitude;
        bool boosting = s.BoostLeft > 0f;
        bool payBoost = false;
        int payTier = 0;

        // 1. Start, keep or end the drift
        if (!input.Drift)
        {
            if (s.DriftSide != 0)
            {
                payTier = Tier(s.DriftPoints, t.DriftBoostThreshold);
                payBoost = payTier > 0;
                s.DriftSide = 0;
                s.DriftPoints = 0f;
            }
            s.DriftWanted = false;
        }
        else if (s.DriftSide == 0)
        {
            if (!s.DriftHeld)
                s.DriftWanted = true;
            if (s.DriftWanted && input.Steer != 0f && !boosting)
            {
                s.DriftSide = input.Steer < 0f ? -1 : 1;
                s.DriftWanted = false;
            }
        }
        s.DriftHeld = input.Drift;

        // 2. Start a horn boost if asked and allowed; count the boost and its recharge down
        bool burst = false;
        if (input.Boost && !boosting && s.WheelieLeft <= 0f && s.BoostRechargeLeft <= 0f && s.DriftSide == 0 && !s.DriftWanted)
        {
            s.BoostLeft = t.BoostDuration;
            // BoostActive tweens the wheelie up then down (WHEELIE_TIME each), and EndBoost waits for the down tween
            s.WheelieLeft = Mathf.Max(t.BoostDuration, 2f * BallDriving.WHEELIE_TIME);
            boosting = true;
            burst = true;
        }
        if (s.BoostLeft > 0f)
        {
            s.BoostLeft -= h;
            if (s.BoostLeft <= 0f)
                s.BoostLeft = 0f;
        }
        // the recharge starts only once the end-wheelie has finished (EndBoost, then BoostCooldown)
        if (s.WheelieLeft > 0f)
        {
            s.WheelieLeft -= h;
            if (s.WheelieLeft <= 0f)
            {
                s.WheelieLeft = 0f;
                s.BoostRechargeLeft = t.BoostRecharge;
            }
        }
        else if (s.BoostRechargeLeft > 0f)
            s.BoostRechargeLeft = Mathf.Max(0f, s.BoostRechargeLeft - h);

        // A drift boost cuts the speed and adds its push before the steering reads the speed, so the result does not depend
        // on how the time was split into sub-steps (the game does it in the physics step just after the turn: one step's lag)
        if (payBoost)
        {
            float payRad = s.Heading * Mathf.Deg2Rad;
            float boost = payTier == 3 ? t.DriftBoost3 : payTier == 2 ? t.DriftBoost2 : t.DriftBoost1;
            s.Velocity *= DRIFT_BOOST_KEEP;
            s.Velocity += new Vector2(Mathf.Sin(payRad), Mathf.Cos(payRad)) * (boost * SUBSTEP * t.ForceScale);
            speed = s.Velocity.magnitude;
        }

        bool drifting = s.DriftSide != 0;
        float top = t.TopSpeed;

        // 3. Turn the heading
        float rotation;
        if (drifting)
        {
            float strength = DriftStrength(input.Steer, s.DriftSide, t);
            rotation = t.SteeringPower * s.DriftSide * strength * RangeMutations.Map_SpeedToSteering(speed, top);
            s.DriftPoints += (2f * (1f - t.DriftBoostMode) + strength * t.DriftBoostMode * 100f) * h;
        }
        else
        {
            rotation = input.Steer * t.SteeringPower
                * RangeMutations.Map_SpeedToSteering(speed, top + (boosting ? t.BoostPower * BallDriving.CSV_RATIO : 0f))
                * (boosting ? t.BoostingSteerModifier : 1f);
        }
        s.Heading += rotation * t.TurnScale * h;

        // 4. The visible model turns off the heading, and the push follows it
        float yawTarget = input.Steer * BallDriving.STEERING_MODEL_ROTATION * RangeMutations.Map_SpeedToSteering(speed, top)
            * (boosting ? t.BoostingSteerModifier : 1f);
        s.ModelYaw = fit.FacingLag > 0f ? s.ModelYaw + (yawTarget - s.ModelYaw) * (1f - Mathf.Exp(-h / fit.FacingLag)) : yawTarget;

        // 5. The push
        float throttle = boosting ? 1f : Mathf.Max(input.Accelerate - input.Brake, 0f);
        float force = t.AccelerationPower * throttle;
        float headRad = s.Heading * Mathf.Deg2Rad;
        Vector2 forward = new Vector2(Mathf.Sin(headRad), Mathf.Cos(headRad));
        Vector2 right = new Vector2(Mathf.Cos(headRad), -Mathf.Sin(headRad));

        Vector2 dir;
        if (drifting)
            dir = (t.DriftSidewaysScalar * forward - s.DriftSide * right).normalized;
        else if (payBoost || s.WheelieLeft > 0f) // the game pushes along the heading in a drift boost and throughout the wheelie
            dir = forward;
        else
        {
            float pushRad = (s.Heading + s.ModelYaw) * Mathf.Deg2Rad;
            dir = new Vector2(Mathf.Sin(pushRad), Mathf.Cos(pushRad));
        }

        // a drift boost and the boost burst are one physics step's push each, whatever the sub-step's length
        if (burst)
            s.Velocity += dir * (t.BoostPower * SUBSTEP * t.ForceScale);
        s.Velocity += dir * (force * t.ForceScale * h);

        // 6. Slide across the push direction, then drag
        float along = Vector2.Dot(s.Velocity, dir);
        Vector2 across = s.Velocity - dir * along;
        across *= Mathf.Exp(-(drifting ? fit.DriftGrip : fit.Grip) * h);
        s.Velocity = dir * along + across;

        float after = s.Velocity.magnitude;
        float drag = boosting
            ? t.BoostingDrag * fit.DragScale
            : t.Drag * fit.DragScale * (1f + Mathf.Clamp01(1f - after / DRAG_RAMP_SPEED));
        drag += input.Brake * BRAKE_DECAY;
        s.Velocity *= Mathf.Exp(-drag * h);

        // the game lets the ball settle to a stop when it is slow and barely pushed
        if (s.Velocity.magnitude < STOP_SPEED && t.AccelerationPower * throttle < STOP_FORCE)
            s.Velocity = Vector2.zero;

        // a drift ends, with no boost, when the ball is slow or the throttle is lifted (BallDriving.FixedUpdate)
        if (s.Velocity.magnitude < DRIFT_MIN_SPEED || input.Accelerate < DRIFT_MIN_THROTTLE)
        {
            s.DriftSide = 0;
            s.DriftPoints = 0f;
            s.DriftWanted = false;
        }

        // 7. Advance
        s.Position += s.Velocity * h;
    }
}
