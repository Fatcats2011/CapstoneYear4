using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>What the road is like along a stretch: clear, against a wall (or a drop that is not water), or into water</summary>
public enum RoadHit { Clear, Wall, Water }

/// <summary>
/// One input plan over the planner's horizon: a stick that may switch once and then centre, a drift button held until a release time, the
/// pedals, and the horn boost button. Times are seconds from when the plan was made
/// </summary>
public struct PlanShape
{
    /// <summary>The stick before SwitchAt seconds, and from then on (infinity: never switches)</summary>
    public float SteerA, SteerB, SwitchAt;
    /// <summary>From this time (seconds) the stick is centred, whatever SteerA and SteerB say (infinity: never)</summary>
    public float CentreAt;
    /// <summary>0 = no drift; else the side (-1 left, 1 right) the drift button is held for</summary>
    public int DriftSide;
    /// <summary>When the drift button is let go (seconds); infinity = held past the horizon</summary>
    public float ReleaseAt;
    public float Accelerate, Brake;
    public bool Boost;

    /// <summary>What the plan asks for t seconds after it was made</summary>
    public ScooterInput At(float t)
    {
        return new ScooterInput
        {
            Steer = t >= CentreAt ? 0f : t < SwitchAt ? SteerA : SteerB,
            Accelerate = Accelerate,
            Brake = Brake,
            Drift = DriftSide != 0 && t < ReleaseAt,
            Boost = Boost,
        };
    }

    /// <summary>The same plan as seen this many seconds after it was made: its switches and release that much sooner</summary>
    public PlanShape Shifted(float seconds)
    {
        PlanShape p = this;
        p.SwitchAt -= seconds;
        p.CentreAt -= seconds;
        p.ReleaseAt -= seconds;
        return p;
    }
}

/// <summary>
/// A CPU driver's look-ahead: rolls a set of input plans (steering, lifting, drifting and releasing, horn boost) through the
/// scooter model (ScooterModel) about 1.5 s ahead and takes the one that gets furthest along the racing line, fast and
/// pointed the right way, without heading into water. Drifting through bends, holding a drift for its boost and
/// counter-steering come out of the handling maths, not hand-written rules. Pure apart from the road check, which the
/// driver supplies (the tests a corridor). Allocates nothing per plan
/// </summary>
public sealed class BotPlanner
{
    /// <summary>The longest look ahead (seconds), its step, and the shortest look ahead (strength 0)</summary>
    public const float HORIZON = 1.5f, STEP = 0.05f, HORIZON_LEAST = 0.6f;
    /// <summary>How often (seconds) it re-plans at full strength and at none (slower reactions)</summary>
    public const float REPLAN_FAST = 0.1f, REPLAN_SLOW = 0.3f;
    /// <summary>How often (seconds of a plan) the road along it is checked</summary>
    public const float ROAD_CHECK_EVERY = 0.3f;
    /// <summary>Metres off the carried plan's predicted path past which the scooter is taken to have been knocked or moved,
    /// so the carried plan is dropped</summary>
    public const float JUMPED = 3f;

    // Scoring weights, in metres of progress along the line (starting values; Task 7 tunes them on the bench)
    /// <summary>Per m/s of end speed along the line</summary>
    public const float W_END_SPEED = 0.5f;
    /// <summary>Per drift point banked (up to the allowed tier's threshold) when still drifting at the end, so holding a drift
    /// is worth something before it pays out</summary>
    public const float W_CHARGE = 0.1f;
    /// <summary>Per m/s over the speed the bends beyond the horizon allow</summary>
    public const float W_OVERSPEED = 2f;
    /// <summary>Per degree the scooter ends facing off the line's heading</summary>
    public const float W_HEADING = 0.05f;
    /// <summary>Per metre ended further than OFF_LINE_FREE from the line</summary>
    public const float W_OFF_LINE = 0.5f;
    /// <summary>Once, for a plan whose path meets a wall</summary>
    public const float WALL_COST = 30f;
    /// <summary>For the carried plan, so it does not flicker between near-equal plans</summary>
    public const float KEEP_BONUS = 1f;

    /// <summary>Metres from the line it may end without cost</summary>
    public const float OFF_LINE_FREE = 3f;
    /// <summary>The straight run (metres, from where a horn boost starts) that must be free of water: a boost carries on well past
    /// the horizon (the old driver's 70 m rule)</summary>
    public const float BOOST_CLEAR = 70f;
    /// <summary>Most plans rolled in one go (the carried plan included)</summary>
    public const int MAX_CANDIDATES = 40;

    /// <summary>Seconds into a drift at which the "in then counter" plans switch the stick to counter-steer</summary>
    const float COUNTER_AT = 0.5f;
    /// <summary>Release times (seconds) tried when not yet drifting, and when already drifting. Fewer are kept under full
    /// strength, and any at or past the horizon becomes a release on its last step</summary>
    static readonly float[] RELEASES_NEW = { 0.6f, 1.0f, 1.6f };
    static readonly float[] RELEASES_DRIFTING = { 0.3f, 0.6f, 1.0f };
    static readonly float[] STEERS = { -1f, -0.5f, 0f, 0.5f, 1f };
    static readonly float[] BOOST_STEERS = { -0.5f, 0f, 0.5f };
    /// <summary>Sticks held for NUDGE_FOR seconds then centred: a held stick turns the scooter round in a second or so, so
    /// small corrections (holding the line, moving over to pass) need a stick that lets go</summary>
    static readonly float[] NUDGES = { -1f, -0.5f, 0.5f, 1f };
    static readonly float[] NUDGE_FOR = { 0.3f, 0.15f, 0.15f, 0.3f };
    /// <summary>Seconds some plans hold full lock out of the drift after a release, to catch the slide, before centring</summary>
    const float CATCH_FOR = 0.3f;
    /// <summary>The fastest a scooter could add speed in a plan (m/s), boosts included: sizes the stretch of line looked at</summary>
    const float WINDOW_SPEED_SPARE = 40f;
    /// <summary>Metres of line looked at beyond the furthest a plan could reach</summary>
    const float WINDOW_SPARE = 10f;

    static readonly int MAX_STEPS = Mathf.CeilToInt(HORIZON / STEP - 0.001f);

    readonly PlanShape[] shapes = new PlanShape[MAX_CANDIDATES];
    readonly float[] scores = new float[MAX_CANDIDATES];
    readonly Vector2[] paths = new Vector2[MAX_CANDIDATES * (MAX_STEPS + 1)];
    readonly Vector2[] carriedPath = new Vector2[MAX_STEPS + 1];
    int carriedSteps;

    // The stretch of line a plan can reach, moved sideways by the lateral offset: points, arc length from nearest, and the
    // bend speed at each point (worked out when first asked, NaN until then)
    Vector2[] window = new Vector2[64];
    float[] windowArc = new float[64];
    float[] windowBend = new float[64];
    int windowStart, windowCount, nearestInWindow;
    /// <summary>Segments searched behind and ahead of the last one found, when finding the line point nearest a plan's
    /// position: a check every 0.3 s at up to 50 m/s moves on about 8 segments</summary>
    const int SEARCH_BACK = 3, SEARCH_AHEAD = 15;

    BotBends bendsFor;
    Func<float, float> speedAtBend;

    PlanShape chosen;

    public bool HasPlan { get; private set; }
    /// <summary>The chosen plan's score</summary>
    public float Score { get; private set; }
    /// <summary>How many plans were rolled last time (tests, profiling)</summary>
    public int Candidates { get; private set; }
    /// <summary>Whether the last plan chosen was the one carried from before</summary>
    public bool KeptCarried { get; private set; }
    /// <summary>The horizon (seconds) the last plan was rolled over</summary>
    public float Horizon { get; private set; }
    /// <summary>The chosen plan</summary>
    public PlanShape Chosen => chosen;
    /// <summary>Plan i of the last Candidates rolled (the carried one first when kept), and its score: NaN when ruled out, and
    /// for a plan that scored no better than an earlier one before its bend-speed cost, that higher score, the cost left out
    /// (tests, tuning)</summary>
    public PlanShape ShapeOf(int i) => shapes[i];
    public float ScoreOf(int i) => scores[i];

    /// <summary>How often (seconds) to re-plan: REPLAN_SLOW at strength 0 to REPLAN_FAST at 1</summary>
    public float ReplanEvery(float strength)
    {
        return Mathf.Lerp(REPLAN_SLOW, REPLAN_FAST, strength);
    }

    /// <summary>The highest drift tier it waits for at this strength: 0 below 0.25, 1 below 0.5, 2 below 0.8, else 3</summary>
    public static int MaxTier(float strength)
    {
        if (strength < 0.25f) return 0;
        if (strength < 0.5f) return 1;
        if (strength < 0.8f) return 2;
        return 3;
    }

    /// <summary>The chosen plan's inputs this long (seconds) after Plan; nothing pressed with no plan</summary>
    public ScooterInput Input(float sincePlan)
    {
        return HasPlan ? chosen.At(sincePlan) : default;
    }

    /// <summary>Forgets the carried plan</summary>
    public void Drop()
    {
        HasPlan = false;
    }

    /// <summary>
    /// Chooses a plan from the real state. line is the racing line and nearest its point nearest the scooter; lateral moves it
    /// sideways (metres, positive right) to pass a rival. road(from, to) says what lies between two points at height roadY:
    /// water rules a plan out, a wall costs WALL_COST. strength (0..1) sets the horizon, the drift plans and the tier it waits
    /// for. False (and HasPlan false) when the line is too short or every plan is ruled out
    /// </summary>
    public bool Plan(in ScooterState now, in ScooterTuning tuning, in ScooterFit fit, IReadOnlyList<Vector3> line, int nearest,
                     float lateral, BotBends bends, Func<Vector3, Vector3, RoadHit> road, float strength, float roadY)
    {
        strength = Mathf.Clamp01(strength);
        Candidates = 0;
        KeptCarried = false;
        if (line == null || line.Count < 2 || nearest < 0 || nearest >= line.Count - 1 || bends == null || road == null)
        {
            Drop();
            return false;
        }
        if (bendsFor != bends)
        {
            bendsFor = bends;
            speedAtBend = bends.SpeedAt;
        }

        float horizon = Mathf.Lerp(HORIZON_LEAST, Mathf.Min(HORIZON, ScooterFit.TRUSTED_HORIZON), strength);
        int steps = Mathf.Max(1, Mathf.RoundToInt(horizon / STEP));
        Horizon = steps * STEP;
        BuildWindow(line, nearest, lateral, now.Velocity.magnitude, Horizon);

        // the plan carried from last time, moved on by the time since, unless the scooter is no longer where it predicted
        int count = 0;
        bool carried = false;
        if (HasPlan)
        {
            float elapsed, off = OffCarriedPath(now.Position, out elapsed);
            if (off < JUMPED)
            {
                shapes[count++] = chosen.Shifted(elapsed);
                carried = true;
            }
        }
        count = AddFresh(count, now, strength, Horizon);
        Candidates = count;

        int best = -1;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            float endSpeed;
            int endIndex;
            float score = Roll(i, steps, now, tuning, fit, road, strength, roadY, out endSpeed, out endIndex);
            if (!float.IsNaN(score) && carried && i == 0)
                score += KEEP_BONUS;
            // ending too fast only costs: a plan already no better than the best so far needs no bend speed
            if (score > bestScore)
                score -= W_OVERSPEED * Mathf.Max(0f, endSpeed - BendSpeedAt(line, endIndex));
            scores[i] = score;
            if (score > bestScore)
            {
                bestScore = score;
                best = i;
            }
        }

        if (best < 0)
        {
            Drop();
            return false;
        }
        chosen = shapes[best];
        Score = bestScore;
        KeptCarried = carried && best == 0;
        Array.Copy(paths, best * (MAX_STEPS + 1), carriedPath, 0, steps + 1);
        carriedSteps = steps;
        HasPlan = true;
        return true;
    }

    // The fresh candidates, after any carried one. Always: five sticks flat out and four nudges (a stick then centred), which
    // let go of any drift at once. Not drifting: full lock lifted, and (drift allowed) for each side a drift started with the
    // stick in then held in, neutral, counter or in-then-counter, or released at a few times; with the horn charged, three
    // boosts. Drifting: that side only, held (in, neutral, counter, in-then-counter) or released later from in or counter,
    // centred after or first catching the slide
    int AddFresh(int count, in ScooterState now, float strength, float horizon)
    {
        int maxTier = MaxTier(strength);
        int side = now.DriftSide;
        float never = float.PositiveInfinity;

        // a drift held now is let go at once by these (the plan's button is up)
        for (int i = 0; i < STEERS.Length; i++)
            shapes[count++] = Steer(STEERS[i], 1f);
        for (int i = 0; i < NUDGES.Length; i++)
        {
            PlanShape p = Steer(NUDGES[i], 1f);
            p.CentreAt = NUDGE_FOR[i];
            shapes[count++] = p;
        }
        if (side == 0)
        {
            shapes[count++] = Steer(-1f, 0f);
            shapes[count++] = Steer(1f, 0f);
        }

        if (maxTier > 0)
        {
            if (side == 0)
            {
                for (int d = -1; d <= 1; d += 2)
                {
                    // the press needs the stick off-centre to start the drift, so every drift plan starts with it in
                    shapes[count++] = Drift(d, d, never, d, never);
                    shapes[count++] = Drift(d, d, STEP, 0f, never);
                    shapes[count++] = Drift(d, d, STEP, -d, never);
                    shapes[count++] = Drift(d, d, COUNTER_AT, -d, never);
                    count = AddReleases(count, RELEASES_NEW, strength, horizon, d, d, 0f, 0f);
                }
            }
            else
            {
                shapes[count++] = Drift(side, side, never, side, never);
                shapes[count++] = Drift(side, 0f, never, 0f, never);
                shapes[count++] = Drift(side, -side, never, -side, never);
                shapes[count++] = Drift(side, side, COUNTER_AT, -side, never);
                // released later, from in or counter, then centred or first catching the slide (full lock out of the drift)
                for (int s = -1; s <= 1; s += 2)
                {
                    count = AddReleases(count, RELEASES_DRIFTING, strength, horizon, side, s * side, 0f, 0f);
                    count = AddReleases(count, RELEASES_DRIFTING, strength, horizon, side, s * side, -side, CATCH_FOR);
                }
            }
        }

        bool hornReady = now.BoostLeft <= 0f && now.WheelieLeft <= 0f && now.BoostRechargeLeft <= 0f && side == 0 && !now.DriftWanted;
        if (hornReady)
        {
            for (int i = 0; i < BOOST_STEERS.Length; i++)
            {
                PlanShape p = Steer(BOOST_STEERS[i], 1f);
                p.Boost = true;
                shapes[count++] = p;
            }
        }
        return count;
    }

    // Drift plans released at the first few of these times (more with strength), the stick at stick through the drift, at after
    // for afterFor seconds from the release, then centred
    int AddReleases(int count, float[] times, float strength, float horizon, int side, float stick, float after, float afterFor)
    {
        int keep = Mathf.Clamp(Mathf.CeilToInt(times.Length * strength), 1, times.Length);
        float last = -1f;
        for (int i = 0; i < keep; i++)
        {
            float at = Mathf.Min(times[i], horizon - STEP);
            if (at <= last + 0.001f)
                continue;
            last = at;
            PlanShape p = Drift(side, stick, at, after, at);
            p.CentreAt = at + afterFor;
            shapes[count++] = p;
        }
        return count;
    }

    static PlanShape Steer(float steer, float accelerate)
    {
        return new PlanShape
        {
            SteerA = steer, SteerB = steer, SwitchAt = float.PositiveInfinity, CentreAt = float.PositiveInfinity,
            ReleaseAt = float.PositiveInfinity,
            Accelerate = accelerate,
        };
    }

    static PlanShape Drift(int side, float steerA, float switchAt, float steerB, float releaseAt)
    {
        return new PlanShape
        {
            SteerA = steerA, SteerB = steerB, SwitchAt = switchAt, CentreAt = float.PositiveInfinity, DriftSide = side,
            ReleaseAt = releaseAt, Accelerate = 1f,
        };
    }

    // Rolls plan i and scores it, all but the cost of ending too fast for the bends ahead (the dearest part to work out, so
    // left to the caller for plans that could still win): NaN when it is ruled out (water). Out: the end speed and the line
    // index the end is nearest
    float Roll(int i, int steps, in ScooterState now, in ScooterTuning tuning, in ScooterFit fit,
               Func<Vector3, Vector3, RoadHit> road, float strength, float roadY, out float endSpeed, out int endIndex)
    {
        PlanShape shape = shapes[i];
        ScooterState s = now;
        int row = i * (MAX_STEPS + 1);
        paths[row] = s.Position;
        Vector2 checkedTo = s.Position;
        float nextCheck = ROAD_CHECK_EVERY;
        float travelled = 0f;
        bool wall = false, released = false;
        int hint = nearestInWindow;
        endSpeed = 0f;
        endIndex = windowStart;

        for (int k = 0; k < steps; k++)
        {
            ScooterInput input = shape.At(k * STEP);
            int sideBefore = s.DriftSide;
            Vector2 before = s.Position;
            ScooterModel.Step(ref s, input, tuning, fit, STEP);
            if (sideBefore != 0 && s.DriftSide == 0 && !input.Drift)
                released = true;
            travelled += (s.Position - before).magnitude;
            paths[row + k + 1] = s.Position;

            float t = (k + 1) * STEP;
            if (t >= nextCheck - 0.001f || k == steps - 1)
            {
                RoadHit hit = Check(road, checkedTo, s.Position, s.Velocity, t, released, roadY, ref hint);
                if (hit == RoadHit.Water)
                    return float.NaN;
                wall |= hit == RoadHit.Wall;
                checkedTo = s.Position;
                nextCheck += ROAD_CHECK_EVERY;
            }
        }

        // a horn boost carries on well past the horizon: its straight run must be free of water
        if (shape.Boost && travelled < BOOST_CLEAR && s.Velocity.sqrMagnitude > 1e-4f)
        {
            Vector2 on = s.Position + s.Velocity.normalized * (BOOST_CLEAR - travelled);
            if (road(Ground(s.Position, roadY), Ground(on, roadY)) == RoadHit.Water)
                return float.NaN;
        }

        float arc, off;
        Vector2 tangent;
        Project(s.Position, ref hint, out arc, out off, out endIndex, out tangent);
        endSpeed = s.Velocity.magnitude;

        float score = arc + W_END_SPEED * Vector2.Dot(s.Velocity, tangent);
        if (s.DriftSide != 0)
            score += W_CHARGE * Mathf.Min(s.DriftPoints, MaxTier(strength) * tuning.DriftBoostThreshold);
        float lineHeading = Mathf.Atan2(tangent.x, tangent.y) * Mathf.Rad2Deg;
        score -= W_HEADING * Mathf.Abs(Mathf.DeltaAngle(s.Heading, lineHeading));
        score -= W_OFF_LINE * Mathf.Max(0f, off - OFF_LINE_FREE);
        if (wall)
            score -= WALL_COST;
        return score;
    }

    // The road check from the last checked point to this one, the end widened away from the line by the model's error by
    // then: its median error, or for water after a drift release (the boost's landing is less sure) its release error
    RoadHit Check(Func<Vector3, Vector3, RoadHit> road, Vector2 from, Vector2 to, Vector2 velocity, float t, bool released,
                  float roadY, ref int hint)
    {
        float arc, off;
        int index;
        Vector2 tangent;
        Vector2 nearestPoint = Project(to, ref hint, out arc, out off, out index, out tangent);
        Vector2 outward = to - nearestPoint;
        if (outward.sqrMagnitude > 1e-4f)
            outward.Normalize();
        else
        {
            // on the line: widen towards the side it is moving to
            Vector2 right = new Vector2(tangent.y, -tangent.x);
            outward = Vector2.Dot(velocity, right) >= 0f ? right : -right;
        }

        // the model's error grows over its trusted horizon, whatever this plan's own horizon
        float grown = t / ScooterFit.TRUSTED_HORIZON;
        Vector3 start = Ground(from, roadY);
        Vector3 end = Ground(to + outward * (ScooterFit.MEDIAN_ERROR * grown), roadY);
        if (!released)
            return road(start, end);

        RoadHit wide = road(start, Ground(to + outward * (ScooterFit.RELEASE_ERROR * grown), roadY));
        if (wide != RoadHit.Wall)
            return wide;
        // the wider margin is for water only: a wall is judged at the median margin
        return road(start, end);
    }

    static Vector3 Ground(Vector2 p, float y)
    {
        return new Vector3(p.x, y, p.y);
    }

    // The line from two points before nearest to as far as a plan could reach, moved sideways by lateral, with arc lengths
    // measured from nearest
    void BuildWindow(IReadOnlyList<Vector3> line, int nearest, float lateral, float speed, float horizon)
    {
        windowStart = Mathf.Max(0, nearest - 2);
        nearestInWindow = nearest - windowStart;
        float reach = (speed + WINDOW_SPEED_SPARE) * horizon + WINDOW_SPARE;
        int n = 0;
        float arc = 0f, arcAtNearest = 0f;
        Vector2 previous = Vector2.zero;
        for (int i = windowStart; i < line.Count; i++)
        {
            if (n == window.Length)
                Grow();
            Vector2 p = Flat(line[i]);
            Vector2 ahead = Flat(line[Mathf.Min(i + 1, line.Count - 1)]) - Flat(line[Mathf.Max(i - 1, 0)]);
            if (ahead.sqrMagnitude > 1e-8f)
            {
                ahead.Normalize();
                p += new Vector2(ahead.y, -ahead.x) * lateral;
            }
            if (n > 0)
                arc += (p - previous).magnitude;
            if (i == nearest)
                arcAtNearest = arc;
            window[n] = p;
            windowArc[n] = arc;
            windowBend[n] = float.NaN;
            previous = p;
            n++;
            if (i > nearest && arc - arcAtNearest > reach)
                break;
        }
        windowCount = n;
        for (int k = 0; k < n; k++)
            windowArc[k] -= arcAtNearest;
    }

    void Grow()
    {
        Array.Resize(ref window, window.Length * 2);
        Array.Resize(ref windowArc, windowArc.Length * 2);
        Array.Resize(ref windowBend, windowBend.Length * 2);
    }

    // The point on the window's line nearest p, searched from SEARCH_BACK segments before hint to SEARCH_AHEAD after it (hint
    // is then moved to the segment found): its arc length, the distance to it, the line index of the nearer end of its
    // segment, and the segment's direction
    Vector2 Project(Vector2 p, ref int hint, out float arc, out float off, out int index, out Vector2 tangent)
    {
        float best = float.MaxValue;
        arc = 0f;
        index = windowStart;
        tangent = Vector2.up;
        Vector2 point = window[0];
        int from = Mathf.Max(0, hint - SEARCH_BACK), to = Mathf.Min(windowCount - 2, hint + SEARCH_AHEAD);
        int found = hint;
        for (int k = from; k <= to; k++)
        {
            Vector2 a = window[k], ab = window[k + 1] - a;
            float length2 = ab.sqrMagnitude;
            float u = length2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / length2) : 0f;
            Vector2 q = a + ab * u;
            float d = (p - q).sqrMagnitude;
            if (d < best)
            {
                best = d;
                point = q;
                found = k;
                arc = Mathf.Lerp(windowArc[k], windowArc[k + 1], u);
                index = windowStart + k + (u > 0.5f ? 1 : 0);
                if (length2 > 1e-8f)
                    tangent = ab / Mathf.Sqrt(length2);
            }
        }
        hint = found;
        off = Mathf.Sqrt(best);
        return point;
    }

    // The fastest the bends ahead of this line point allow (BotLine.BendSpeed with the model's bend speeds), each window point
    // worked out once a plan
    float BendSpeedAt(IReadOnlyList<Vector3> line, int index)
    {
        int k = index - windowStart;
        if (k < 0 || k >= windowCount)
            return BotLine.BendSpeed(line, index, speedAtBend);
        if (float.IsNaN(windowBend[k]))
            windowBend[k] = BotLine.BendSpeed(line, index, speedAtBend);
        return windowBend[k];
    }

    // How far (metres) the position is from the carried plan's predicted path, and how far along it (seconds) it is
    float OffCarriedPath(Vector2 p, out float elapsed)
    {
        float best = float.MaxValue;
        elapsed = 0f;
        for (int k = 0; k < carriedSteps; k++)
        {
            Vector2 a = carriedPath[k], ab = carriedPath[k + 1] - a;
            float length2 = ab.sqrMagnitude;
            float u = length2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / length2) : 0f;
            float d = (p - (a + ab * u)).sqrMagnitude;
            if (d < best)
            {
                best = d;
                elapsed = (k + u) * STEP;
            }
        }
        return Mathf.Sqrt(best);
    }

    static Vector2 Flat(Vector3 v)
    {
        return new Vector2(v.x, v.z);
    }
}
