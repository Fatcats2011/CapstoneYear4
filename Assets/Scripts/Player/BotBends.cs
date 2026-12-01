using UnityEngine;

/// <summary>
/// How fast a bend of a given sharpness can be entered, worked out by rolling the scooter model (ScooterModel) through
/// bends of 30 to 180 degrees at a range of entry speeds, instead of from a hand-set corner speed. One table per tuning:
/// build a new one when Matches says the tuning has changed (a mutator, the golden order picked up or dropped)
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
            // a sharper bend is never taken faster than a gentler one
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

    // One way of driving a bend: brake for a while, then steer (or drift) full in until the heading is within lead degrees of
    // the exit's, then ease to hold it. Off a drift the throttle is the driver's own (BotBrain.Throttle, easing in a sharp turn);
    // a drift needs it full. counterAt > 0 steers out of the drift (full lock the other way) once this fraction of the turn is
    // done
    struct Plan
    {
        public float BrakeFor, Lead, CounterAt;
        public bool Drift;

        public Plan(float brakeFor, float lead, bool drift, float counterAt)
        {
            BrakeFor = brakeFor;
            Lead = lead;
            Drift = drift;
            CounterAt = counterAt;
        }
    }

    // steer full in; brake then steer; drift full in; drift in then counter
    static readonly Plan[] PLANS =
    {
        new Plan(0f, 0f, false, 0f), new Plan(0f, 20f, false, 0f),
        new Plan(0.4f, 0f, false, 0f), new Plan(0.8f, 0f, false, 0f),
        new Plan(0f, 0f, true, 0f), new Plan(0f, 20f, true, 0f),
        new Plan(0f, 0f, true, 0.5f), new Plan(0f, 15f, true, 0.6f),
    };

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
            if (Run(PLANS[i], turn, speed))
                return true;
        return false;
    }

    // Rolls one plan round a right-hand bend: whether it stays within ROAD_HALF_WIDTH of the line for HORIZON seconds and gets round
    bool Run(in Plan plan, float turn, float speed)
    {
        ScooterState s = new ScooterState { Velocity = new Vector2(0f, speed) };
        float radius = ARC / (turn * Mathf.Deg2Rad);
        int steps = Mathf.RoundToInt(HORIZON / ScooterModel.SUBSTEP);
        float furthest = 0f;
        for (int k = 0; k < steps; k++)
        {
            float t = k * ScooterModel.SUBSTEP;
            ScooterInput input = new ScooterInput { Accelerate = 1f };
            if (t < plan.BrakeFor)
            {
                input.Accelerate = 0f;
                input.Brake = 1f;
            }
            else if (s.Heading < turn - plan.Lead)
            {
                input.Drift = plan.Drift;
                if (!plan.Drift)
                    input.Accelerate = BotBrain.Throttle(turn - s.Heading);
                input.Steer = plan.CounterAt > 0f && s.Heading >= plan.CounterAt * turn ? -1f : 1f;
            }
            else
                input.Steer = Mathf.Clamp((turn - s.Heading) / EASE_DEGREES, -1f, 1f);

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
