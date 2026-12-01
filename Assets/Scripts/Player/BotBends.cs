using UnityEngine;

/// <summary>
/// How fast a bend of a given sharpness can be entered, worked out by rolling the scooter model (ScooterModel) through
/// bends of 30 to 180 degrees at a range of entry speeds, instead of from a hand-set corner speed. One table per tuning:
/// build a new one when Matches says the tuning has changed (a mutator, the golden order picked up or dropped).
/// The limit, plainly: a speed "makes the bend" if some plan a driver could use (steering, drifting, lifting or easing the
/// throttle) stays within ROAD_HALF_WIDTH of an 8 m arc's line. Lifting is allowed; braking is not, because the model's brake
/// (ScooterModel.BRAKE_DECAY) is unfitted. So the speeds assume a 5 m half-width road and an 8 m arc, and are the planner's
/// guess for bends beyond its horizon: its own rollouts decide what happens inside it
/// </summary>
public sealed class BotBends
{
    /// <summary>A "road of normal width": the plan may run this far (metres) wide of the bend's line, no further</summary>
    public const float ROAD_HALF_WIDTH = 5f;
    /// <summary>The bend's turn, in degrees, for each table entry</summary>
    public static readonly float[] TURNS = { 30f, 60f, 90f, 120f, 150f, 180f };

    /// <summary>The length (metres) of the arc a bend turns over, as BotLine measures a bend across BEND_WINDOW</summary>
    public const float ARC = 8f;
    /// <summary>How long (seconds) each try is rolled</summary>
    public const float HORIZON = 3f;
    /// <summary>To make a bend it must also get round it: the nearest point of the line has to reach this far (metres) past the arc's end,
    /// or stopping dead short of the bend would count</summary>
    public const float PAST_BEND = 6f;
    /// <summary>The slowest entry speed (m/s) tried: a bend that cannot be made at this is given this</summary>
    public const float SLOWEST = 6f;
    /// <summary>The fastest entry speed tried, as a multiple of the top speed</summary>
    public const float FASTEST_TOP = 2f;
    /// <summary>Halvings of the speed range: the speed is found to within (range / 2^this), about 0.03 m/s</summary>
    const int BISECTIONS = 10;
    /// <summary>The degrees off the exit heading at which the stick eases from full to none, once round</summary>
    const float EASE_DEGREES = 10f;

    readonly ScooterTuning tuning;
    readonly ScooterFit fit;
    readonly float[] speeds = new float[6];
    readonly float fastest;

    /// <summary>How many model steps (0.02 s each) building the table took</summary>
    public int StepsUsed { get; private set; }

    public BotBends(in ScooterTuning tuning, in ScooterFit fit)
    {
        this.tuning = tuning;
        this.fit = fit;
        fastest = tuning.TopSpeed * FASTEST_TOP;
        float limit = fastest;
        for (int i = 0; i < TURNS.Length; i++)
        {
            // the search is a little noisy (plans pass and fail at neighbouring speeds): clamp each entry to the one before, so a
            // sharper bend is never given a higher speed than a gentler one
            limit = Mathf.Min(limit, Solve(TURNS[i], limit));
            speeds[i] = limit;
        }
    }

    /// <summary>Whether this table was built for this tuning: false when any tuning field differs, so build a new one</summary>
    public bool Matches(in ScooterTuning other)
    {
        return tuning.SameAs(other);
    }

    /// <summary>
    /// The highest entry speed (m/s) that makes a bend of this many degrees (either way), interpolated between the table's
    /// turns. Under 30 degrees it is never below the top speed; the gentler, the higher, up to FASTEST_TOP times it
    /// </summary>
    public float SpeedAt(float turnDegrees)
    {
        float turn = Mathf.Abs(turnDegrees);
        if (turn < TURNS[0])
            return Mathf.Max(tuning.TopSpeed, Mathf.Lerp(fastest, speeds[0], turn / TURNS[0]));
        for (int i = 1; i < TURNS.Length; i++)
            if (turn <= TURNS[i])
                return Mathf.Lerp(speeds[i - 1], speeds[i], (turn - TURNS[i - 1]) / (TURNS[i] - TURNS[i - 1]));
        return speeds[speeds.Length - 1];
    }

    // One way of driving a bend. The stick is full in from SteerAfter seconds until the heading is within Lead degrees of the exit's,
    // then it eases to hold it. The throttle is LiftLevel for the first LiftFor seconds (lifting before and through the turn),
    // else full. A drift ends under 0.05 throttle, so a drift's lift is partial. CounterAt > 0 steers out of the drift (full
    // lock the other way) once that fraction of the turn is done. Never brakes: the model's brake is unfitted
    struct Plan
    {
        public float SteerAfter, LiftFor, LiftLevel, Lead, CounterAt;
        public bool Drift;

        public Plan(float steerAfter, float liftFor, float liftLevel, float lead, bool drift, float counterAt)
        {
            SteerAfter = steerAfter;
            LiftFor = liftFor;
            LiftLevel = liftLevel;
            Lead = lead;
            Drift = drift;
            CounterAt = counterAt;
        }
    }

    static readonly Plan[] PLANS =
    {
        new Plan(0f, 0f, 1f, 0f, false, 0f),     // steer full in, flat out
        new Plan(0f, 0f, 1f, 20f, false, 0f),    // the same, easing off the stick 20 degrees early
        new Plan(0f, 0.5f, 0f, 0f, false, 0f),   // steer in with the throttle off for 0.5 s
        new Plan(0f, 1f, 0f, 0f, false, 0f),     // ... off for 1 s
        new Plan(0f, 1f, 0.3f, 0f, false, 0f),   // ... eased to 0.3 for 1 s
        new Plan(0.3f, 0.3f, 0f, 0f, false, 0f), // lift off for 0.3 s on the straight, then steer in
        new Plan(0f, 0f, 1f, 0f, true, 0f),      // drift full in
        new Plan(0f, 0f, 1f, 20f, true, 0f),     // drift in, letting go 20 degrees early
        new Plan(0f, 1f, 0.3f, 0f, true, 0f),    // drift in with the throttle eased to 0.3 for 1 s
        new Plan(0f, 0f, 1f, 0f, true, 0.5f),    // drift in then counter-steer from half way
        new Plan(0f, 1f, 0.3f, 15f, true, 0.6f), // drift in eased to 0.3 for 1 s, counter from 0.6, let go 15 early
    };

    /// <summary>How many schedules are tried</summary>
    public static int PlanCount => PLANS.Length;

    /// <summary>What schedule i asks for t seconds in, at this heading (degrees) in a bend of this many degrees</summary>
    public static ScooterInput PlanInput(int i, float t, float heading, float turn)
    {
        Plan plan = PLANS[i];
        ScooterInput input = new ScooterInput { Accelerate = t < plan.LiftFor ? plan.LiftLevel : 1f };
        if (t >= plan.SteerAfter && heading < turn - plan.Lead)
        {
            input.Drift = plan.Drift;
            input.Steer = plan.CounterAt > 0f && heading >= plan.CounterAt * turn ? -1f : 1f;
        }
        else if (t >= plan.SteerAfter)
            input.Steer = Mathf.Clamp((turn - heading) / EASE_DEGREES, -1f, 1f);
        return input;
    }

    // The highest entry speed under ceiling that some plan makes the bend at, by bisection
    float Solve(float turn, float ceiling)
    {
        if (Makes(turn, ceiling))
            return ceiling;
        float low = SLOWEST, high = ceiling;
        if (!Makes(turn, low))
            return low;
        for (int i = 0; i < BISECTIONS; i++)
        {
            float mid = (low + high) * 0.5f;
            if (Makes(turn, mid))
                low = mid;
            else
                high = mid;
        }
        return low;
    }

    bool Makes(float turn, float speed)
    {
        for (int i = 0; i < PLANS.Length; i++)
            if (Run(i, turn, speed))
                return true;
        return false;
    }

    // Rolls one plan round a right-hand bend: whether it stays within ROAD_HALF_WIDTH of the line for HORIZON seconds and gets round
    bool Run(int plan, float turn, float speed)
    {
        ScooterState s = new ScooterState { Velocity = new Vector2(0f, speed) };
        float radius = ARC / (turn * Mathf.Deg2Rad);
        int steps = Mathf.RoundToInt(HORIZON / ScooterModel.SUBSTEP);
        float furthest = 0f;
        for (int k = 0; k < steps; k++)
        {
            float t = k * ScooterModel.SUBSTEP;
            ScooterInput input = PlanInput(plan, t, s.Heading, turn);

            ScooterModel.Step(ref s, input, tuning, fit, ScooterModel.SUBSTEP);
            StepsUsed++;

            float along;
            if (Distance(s.Position, turn, radius, out along) > ROAD_HALF_WIDTH)
                return false;
            furthest = Mathf.Max(furthest, along);
        }
        return furthest >= ARC + PAST_BEND;
    }

    // How far (metres) the point is from the bend's line, and how far along the line (from the start of the arc, negative before
    // it) its nearest point is. The line: straight in along +z to the origin, an arc of ARC metres turning right (towards +x)
    // through turn degrees, then straight out
    static float Distance(Vector2 p, float turn, float radius, out float along)
    {
        float turnRad = turn * Mathf.Deg2Rad;

        // the way in
        float best, bestAlong;
        if (p.y <= 0f)
        {
            best = Mathf.Abs(p.x);
            bestAlong = p.y;
        }
        else
        {
            best = p.magnitude;
            bestAlong = 0f;
        }

        // the arc, about the centre (radius, 0)
        Vector2 w = p - new Vector2(radius, 0f);
        float phi = Mathf.Atan2(w.y, -w.x);
        if (phi >= 0f && phi <= turnRad)
        {
            float d = Mathf.Abs(w.magnitude - radius);
            if (d < best)
            {
                best = d;
                bestAlong = phi * radius;
            }
        }

        // the way out
        Vector2 end = new Vector2(radius * (1f - Mathf.Cos(turnRad)), radius * Mathf.Sin(turnRad));
        Vector2 dir = new Vector2(Mathf.Sin(turnRad), Mathf.Cos(turnRad));
        Vector2 r = p - end;
        float t = Vector2.Dot(r, dir);
        float dOut = t >= 0f ? Mathf.Abs(r.x * dir.y - r.y * dir.x) : r.magnitude;
        if (dOut < best)
        {
            best = dOut;
            bestAlong = ARC + Mathf.Max(t, 0f);
        }

        along = bestAlong;
        return best;
    }
}
