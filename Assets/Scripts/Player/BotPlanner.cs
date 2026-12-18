using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>What the road is like along a stretch: clear, against a wall (or a drop that is not water), into water, or over dry
/// ground beside the road with no water near (only checks that allow it say so, BotTrial.Drift)</summary>
public enum RoadHit { Clear, Wall, Water, Verge }

/// <summary>
/// One plan's decision: whether and when to drift and on which side, when to let the drift go (on reaching a tier, judged from
/// the drift points as it rolls), an opening stick override, and the horn boost. Everything else (the stick through the drift,
/// counter-steering, the throttle) comes from BotPlanner's line-following tail as the plan rolls. Times are seconds from when
/// the plan was made
/// </summary>
public struct PlanShape
{
    /// <summary>A ReleaseTier that never lets go inside the horizon</summary>
    public const int NEVER = 4;

    /// <summary>0 = no drift (a drift held now is let go at once); else the side (-1 left, 1 right) to drift on, or keep drifting on</summary>
    public int DriftSide;
    /// <summary>When the drift button is pressed to start the drift (0 = now; ignored when already drifting on that side)</summary>
    public float DriftAt;
    /// <summary>The drift is let go once its points reach this tier (0 = at once); NEVER = held past the horizon</summary>
    public int ReleaseTier;
    /// <summary>The stick for the first OpeningFor seconds, in place of the tail's (OpeningFor 0: no override)</summary>
    public float OpeningSteer, OpeningFor;
    /// <summary>Seconds from now the throttle is lifted (to BotPlanner.DRIFT_LIFT in a drift, else off), whatever the bends say</summary>
    public float LiftFor;
    /// <summary>Never lifts for the bends ahead (BotTrial.Throttle): only LiftFor lifts</summary>
    public bool FlatOut;
    /// <summary>Press the horn boost now</summary>
    public bool Boost;

    /// <summary>The same decision as seen this many seconds after it was made</summary>
    public PlanShape Shifted(float seconds)
    {
        PlanShape p = this;
        p.DriftAt = Mathf.Max(0f, p.DriftAt - seconds);
        p.OpeningFor = Mathf.Max(0f, p.OpeningFor - seconds);
        p.LiftFor = Mathf.Max(0f, p.LiftFor - seconds);
        p.Boost = false;
        return p;
    }
}

/// <summary>
/// A CPU driver's look-ahead. Each plan is a short decision (PlanShape: drift or not, which side, when to let go, a swerve, a
/// lift, the horn) followed by a line-following tail, rolled through the scooter model (ScooterModel) about 1.5 s ahead; the plan that
/// gets furthest along the racing line, fast and pointed the right way, without heading into water, is taken. The tail aims at
/// a point on the line ahead; in a drift it holds the stick in, neutral or counter by whether the drift is turning too little,
/// about right or too much, so holding a drift round a bend, counter-steering and letting go on the exit come out of the
/// handling maths. Pure apart from the road check, which the driver supplies (the tests a corridor). Allocates nothing per plan.
/// The driver plays the chosen rollout's inputs back with Input(sincePlan) until it plans again.
///
/// Candidates (at most 31 with the carried one; MaxTier(strength) caps the tiers, no drift plans at MaxTier 0):
///   always:       no drift (a drift held now is let go), opening none / full left / full right ...... 3
///                 no drift, throttle lifted for 0.3 or 0.6 s ........................................ 2
///   not drifting: horn boost now (when ready) ........................................................ 1
///                 drift left or right, pressed at 0, 0.3 or 0.6 s, let go at tier 1, 2, 3 or never .. 2 x 3 x 4 = 24
///   drifting:     keep it, let go at tier 1, 2 or 3 (those above the tier it has) or never .......... up to 4
///   plus the decision carried from last time ................................................................ 1
/// So 31 not drifting with the horn ready, 10 drifting. The lifts let it slow sooner than the tail's bend-speed rule would.
/// With Throttle the ones that do not drift stay flat out but for the timed lifts, and one more lifts as the bend speeds say
/// </summary>
public sealed class BotPlanner
{
    /// <summary>The longest look ahead (seconds), its step, and the shortest look ahead (strength 0)</summary>
    public const float HORIZON = 1.5f, STEP = 0.05f, HORIZON_LEAST = 0.6f;
    /// <summary>How often (seconds) it re-plans at full strength and at none (slower reactions). Measured on the bench
    /// (Task 7b, 5 runs each, 59-85 fps): 0.15 s averaged 20.2 m/s (runs 19.8-20.9), 0.1 s 19.8 m/s (19.3-20.0); the
    /// difference is within the spread between identical runs (up to 1.3 m/s). 0.15 s is kept because at 0.1 s the lap test
    /// (ClosedLoop_Lap_BeatsOpenLoopBaseline, in Unity) runs 12.4 m off the line, out of its 7.4 m street; at 0.15 s 6.0 m.
    /// At 0.2 s the test bend with water outside runs into the water</summary>
    public const float REPLAN_FAST = 0.15f, REPLAN_SLOW = 0.3f;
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
    /// <summary>Per metre driven over a dry verge, and the most a plan is charged for it (Drifts)</summary>
    public const float W_VERGE = 0.5f, VERGE_MOST = 8f;
    /// <summary>For keeping the drift it is in, per point since its last tier (Drifts): so a drift that is nearly paid is not let go
    /// over a small difference</summary>
    public const float W_KEEP_DRIFT = 0.2f;
    /// <summary>For the carried decision, so it does not flicker between near-equal plans</summary>
    public const float KEEP_BONUS = 1f;

    /// <summary>Metres from the line it may end without cost</summary>
    public const float OFF_LINE_FREE = 3f;
    /// <summary>The straight run (metres, from where a horn boost starts) that must be free of water: a boost carries on well past
    /// the horizon (the old driver's 70 m rule)</summary>
    public const float BOOST_CLEAR = 70f;
    /// <summary>Most plans rolled in one go (the carried plan included)</summary>
    public const int MAX_CANDIDATES = 40;

    // The tail: how it follows the line
    /// <summary>It aims at the line this far ahead (metres) of the point it is nearest, plus AIM_TIME seconds at its speed, at most
    /// AIM_MOST metres (further, at speed it turns in early and cuts the inside of a bend)</summary>
    public const float AIM_BASE = 4f, AIM_TIME = 0.45f, AIM_MOST = 10f;
    /// <summary>AIM_MOST with Throttle: looking further along the line at speed it steers less and scrubs less off</summary>
    public const float AIM_FAR = 15f;
    /// <summary>Degrees between the heading and the heading wanted at which the stick is at full lock</summary>
    public const float LOCK_DEGREES = 25f;
    /// <summary>The ball keeps its sideways speed, so the heading wanted is past the aim by this share of the angle between
    /// where it is sliding and the aim</summary>
    public const float SLIDE_LEAD = 1f;
    /// <summary>Degrees either way of the drift's wanted heading in which the stick is neutral; beyond, full in or counter</summary>
    public const float DRIFT_BAND = 6f;
    /// <summary>The throttle while lifting for a bend in a drift (a drift ends under 0.05); off when not drifting</summary>
    public const float DRIFT_LIFT = 0.3f;
    /// <summary>A best plan ending slower than this (m/s) with this much line still ahead (metres) only coasts to a stop: every
    /// plan that drives on was ruled out, so the driver is told there is no plan</summary>
    public const float CRAWL_SPEED = 5f, CRAWL_ROAD = 20f;
    /// <summary>The opening stick override's length (seconds)</summary>
    public const float OPENING = 0.25f;

    /// <summary>When (seconds) a new drift may be pressed</summary>
    static readonly float[] DRIFT_STARTS = { 0f, 0.3f, 0.6f };
    /// <summary>How long (seconds) the lifting plans lift the throttle for, to slow for a bend sooner than the bend speeds ask</summary>
    static readonly float[] LIFTS = { 0.3f, 0.6f };
    /// <summary>The same with Throttle: a lift costs more speed than the bend rule thought, so they are short</summary>
    static readonly float[] SHORT_LIFTS = { 0.15f, 0.3f };
    /// <summary>The fastest a scooter could add speed in a plan (m/s), boosts included: sizes the stretch of line looked at</summary>
    const float WINDOW_SPEED_SPARE = 40f;
    /// <summary>Metres of line looked at beyond the furthest a plan could reach, its aim point included</summary>
    const float WINDOW_SPARE = 40f;
    /// <summary>Segments searched behind and ahead of the last one found when following a plan along the line (a step of 0.05 s
    /// at up to 50 m/s moves on about one)</summary>
    const int SEARCH_BACK = 2, SEARCH_AHEAD = 4;

    static readonly int MAX_STEPS = Mathf.CeilToInt(HORIZON / STEP - 0.001f);
    /// <summary>Steps of the chosen plan's inputs kept for Input: enough to last until the slowest re-plan, and one more</summary>
    static readonly int KEPT_STEPS = Mathf.CeilToInt(REPLAN_SLOW / STEP - 0.001f) + 1;

    readonly PlanShape[] shapes = new PlanShape[MAX_CANDIDATES];
    readonly float[] scores = new float[MAX_CANDIDATES];
    readonly int[] rolled = new int[MAX_CANDIDATES];
    readonly Vector2[] paths = new Vector2[MAX_CANDIDATES * (MAX_STEPS + 1)];
    readonly ScooterInput[] inputs = new ScooterInput[MAX_CANDIDATES * KEPT_STEPS];
    readonly Vector2[] carriedPath = new Vector2[MAX_STEPS + 1];
    readonly ScooterInput[] chosenInputs = new ScooterInput[KEPT_STEPS];
    int carriedSteps, chosenSteps;

    // The stretch of line a plan can reach, moved sideways by the lateral offset: points, arc length from nearest, and the
    // bend speed at each point and the turn it is worked out from
    Vector2[] window = new Vector2[64];
    float[] windowArc = new float[64];
    float[] windowY = new float[64];
    float[] windowBend = new float[64];
    float[] windowTurn = new float[64];
    int windowStart, windowCount, nearestInWindow;

    // How hard the scooter slows with the throttle off: slowFixed + slowDrag x speed, more under 20 m/s (Throttle)
    float slowFixed, slowDrag;

    BotBends bendsFor;
    Func<float, float> speedAtBend;

    PlanShape chosen;

    /// <summary>One plan's score split by term (diagnostics, Explain): progress along the line, end speed, unpaid drift charge,
    /// heading, off the line, the wall cost and the cost of ending too fast for the bends ahead (each as it adds to the score:
    /// costs negative); the step it was ruled out at (-1 when not; the horizon's steps for the horn's 70 m check)</summary>
    public struct PlanTerms
    {
        public float Progress, Speed, Charge, Heading, OffLine, Wall, Overspeed;
        public int RuledAt;
        /// <summary>The first step a check met a wall (-1 none); for a plan ruled out, whether the check that did it was the
        /// release's wider one, and what the same stretch gave with no widening at all</summary>
        public int WallAt;
        public bool RuledWide, RuledByWater;
        public RoadHit RuledBare;
        public ScooterState End;
    }

    /// <summary>Diagnostics for the bench (Task 7b): when on, Plan keeps every plan's terms (TermsOf), rolled states
    /// (StateOf) and every step's inputs (StepInputOf). Off in play: it costs time and memory</summary>
    public static bool Explain;
    PlanTerms[] terms;
    ScooterState[] states;
    ScooterInput[] stepInputs;
    bool explainWide, explainWater;
    /// <summary>Diagnostics: the road check sets this, for a Water it returns, to whether it was real water (not an open dry edge)</summary>
    public static bool ExplainLastWater;

    /// <summary>Plan i's terms (Explain only)</summary>
    public PlanTerms TermsOf(int i) => terms[i];
    /// <summary>Plan i's state after k steps, 0 the start (Explain only; up to StepsOf(i))</summary>
    public ScooterState StateOf(int i, int k) => states[i * (MAX_STEPS + 1) + k];
    /// <summary>The inputs plan i asked for in step k (Explain only; up to StepsOf(i) - 1)</summary>
    public ScooterInput StepInputOf(int i, int k) => stepInputs[i * MAX_STEPS + k];
    /// <summary>The window of line the last plan was scored on: points, their bend speeds (diagnostics)</summary>
    public int WindowCount => windowCount;
    public Vector2 WindowPoint(int k) => window[k];
    public float WindowBendSpeed(int k) => windowBend[k];

    /// <summary>BotTrial.Hills: road checks are made at the line's height where the plan has got to, not all at the ball's, and
    /// coasting to a stop on open road is no plan</summary>
    public bool Hills;
    /// <summary>BotTrial.Throttle: flat out is always a choice, bend limits use the scooter's real slowing, and it aims further
    /// ahead at speed (AIM_FAR)</summary>
    public bool Throttle;
    /// <summary>BotTrial.Drift: dry verges cost rather than rule out, a drift is held to its boost, none starts too slow to last</summary>
    public bool Drifts;

    /// <summary>A spot the plans should run through (an order, a drop-off) and how near counts (metres); the driver sets it before
    /// Plan, null for none. A plan that goes past it further off costs MISS_COST: the order would need a second try</summary>
    public Vector2? Gate;
    public float GateReach = 2.5f;
    /// <summary>Once, for a plan that passes the gate without going through it</summary>
    public const float MISS_COST = 15f;
    float gateArc = float.NaN;

    public bool HasPlan { get; private set; }
    /// <summary>The chosen plan's score</summary>
    public float Score { get; private set; }
    /// <summary>How many plans were rolled last time (tests, profiling)</summary>
    public int Candidates { get; private set; }
    /// <summary>How many road checks the last Plan asked for (profiling)</summary>
    public int RoadChecks { get; private set; }
    /// <summary>Whether the last plan chosen was the decision carried from before</summary>
    public bool KeptCarried { get; private set; }
    /// <summary>The horizon (seconds) the last plan was rolled over</summary>
    public float Horizon { get; private set; }
    /// <summary>The chosen decision</summary>
    public PlanShape Chosen => chosen;
    /// <summary>Plan i of the last Candidates rolled (the carried one first when kept), and its score: NaN when ruled out, and
    /// for a plan that scored no better than an earlier one before its bend-speed cost, that higher score, the cost left out
    /// (tests, tuning)</summary>
    public PlanShape ShapeOf(int i) => shapes[i];
    public float ScoreOf(int i) => scores[i];
    /// <summary>The inputs plan i asked for in its step k (k under KeptSteps), whatever was chosen (tests)</summary>
    public ScooterInput InputOf(int i, int k) => inputs[i * KEPT_STEPS + k];
    public static int KeptSteps => KEPT_STEPS;
    /// <summary>The chosen plan's predicted positions, one a step from now (0) to the horizon (PathSteps)</summary>
    public int PathSteps => HasPlan ? carriedSteps : 0;
    public Vector2 PathPoint(int k) => carriedPath[k];
    /// <summary>Plan i's rolled positions, one a step (tests): up to where it was ruled out for one that was</summary>
    public Vector2 PathPointOf(int i, int k) => paths[i * (MAX_STEPS + 1) + k];
    /// <summary>How many steps plan i was rolled (its path has one more point): fewer than the horizon's when ruled out</summary>
    public int StepsOf(int i) => rolled[i];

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

    /// <summary>
    /// The chosen plan's inputs this long (seconds) after Plan, as its rollout asked for them; past the kept steps (REPLAN_SLOW
    /// and one step) the last of them. Nothing pressed with no plan
    /// </summary>
    public ScooterInput Input(float sincePlan)
    {
        if (!HasPlan || chosenSteps == 0)
            return default;
        int k = Mathf.Clamp(Mathf.FloorToInt(sincePlan / STEP + 0.0001f), 0, chosenSteps - 1);
        return chosenInputs[k];
    }

    /// <summary>Forgets the carried plan</summary>
    public void Drop()
    {
        HasPlan = false;
    }

    /// <summary>
    /// Chooses a plan from the real state. line is the racing line and nearest its point nearest the scooter; lateral moves it
    /// sideways (metres, positive right) to pass a rival. road(from, to) says what lies between two points, the first at height
    /// roadY and the rest at the line's height there (all at roadY without Hills):
    /// water rules a plan out, a wall costs WALL_COST. strength (0..1) sets the horizon, the drift plans and the tier it waits
    /// for. False (and HasPlan false) when the line is too short or every plan is ruled out
    /// </summary>
    public bool Plan(in ScooterState now, in ScooterTuning tuning, in ScooterFit fit, IReadOnlyList<Vector3> line, int nearest,
                     float lateral, BotBends bends, Func<Vector3, Vector3, RoadHit> road, float strength, float roadY)
    {
        strength = Mathf.Clamp01(strength);
        Candidates = 0;
        RoadChecks = 0;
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
        slowFixed = fit.Friction;
        slowDrag = tuning.Drag * fit.DragScale;
        BuildWindow(line, nearest, lateral, now.Velocity.magnitude, Horizon);
        int maxTier = MaxTier(strength);

        // the decision carried from last time, moved on by the time since, unless the scooter is no longer where it predicted
        if (Explain && terms == null)
        {
            terms = new PlanTerms[MAX_CANDIDATES];
            states = new ScooterState[MAX_CANDIDATES * (MAX_STEPS + 1)];
            stepInputs = new ScooterInput[MAX_CANDIDATES * MAX_STEPS];
        }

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
        count = AddFresh(count, now, maxTier, tuning.DriftBoostThreshold);
        Candidates = count;

        int best = -1, bestEnd = 0;
        float bestScore = float.NegativeInfinity, bestSpeed = 0f;
        for (int i = 0; i < count; i++)
        {
            float endSpeed;
            int endIndex;
            float score = Roll(i, steps, now, tuning, fit, road, maxTier, roadY, out endSpeed, out endIndex);
            if (!float.IsNaN(score) && carried && i == 0)
                score += KEEP_BONUS;
            // past the last tier there is nothing more to earn: holding on would only put off the boost
            if (Drifts && now.DriftSide != 0 && shapes[i].DriftSide == now.DriftSide && ScooterModel.Tier(now.DriftPoints, tuning.DriftBoostThreshold) < 3)
                score += W_KEEP_DRIFT * (now.DriftPoints - ScooterModel.Tier(now.DriftPoints, tuning.DriftBoostThreshold) * tuning.DriftBoostThreshold);
            if (Explain)
                terms[i].Overspeed = float.IsNaN(score) ? 0f : -W_OVERSPEED * Mathf.Max(0f, endSpeed - BendSpeedAt(endIndex));
            // ending too fast only costs: a plan already no better than the best so far needs no bend speed
            if (score > bestScore)
                score -= W_OVERSPEED * Mathf.Max(0f, endSpeed - BendSpeedAt(endIndex));
            scores[i] = score;
            if (score > bestScore)
            {
                bestScore = score;
                best = i;
                bestSpeed = endSpeed;
                bestEnd = endIndex;
            }
        }

        bool crawls = Hills && best >= 0 && bestSpeed < CRAWL_SPEED
            && windowArc[windowCount - 1] - windowArc[bestEnd - windowStart] > CRAWL_ROAD;
        if (best < 0 || crawls)
        {
            Drop();
            return false;
        }
        chosen = shapes[best];
        Score = bestScore;
        KeptCarried = carried && best == 0;
        Array.Copy(paths, best * (MAX_STEPS + 1), carriedPath, 0, steps + 1);
        carriedSteps = steps;
        chosenSteps = Mathf.Min(steps, KEPT_STEPS);
        Array.Copy(inputs, best * KEPT_STEPS, chosenInputs, 0, chosenSteps);
        HasPlan = true;
        return true;
    }

    // The fresh decisions, after any carried one (see the table in the class summary)
    int AddFresh(int count, in ScooterState now, int maxTier, float threshold)
    {
        int side = now.DriftSide;
        shapes[count++] = Decision(0, 0f, 0, 0f, 0f);
        shapes[count++] = Decision(0, 0f, 0, -1f, OPENING);
        shapes[count++] = Decision(0, 0f, 0, 1f, OPENING);
        float[] lifts = Throttle ? SHORT_LIFTS : LIFTS;
        for (int l = 0; l < lifts.Length; l++)
        {
            PlanShape lift = Decision(0, 0f, 0, 0f, 0f);
            lift.LiftFor = lifts[l];
            shapes[count++] = lift;
        }
        // (with no bend in reach it would be the first one again)
        if (Throttle && !float.IsPositiveInfinity(windowBend[nearestInWindow]))
        {
            PlanShape eased = Decision(0, 0f, 0, 0f, 0f);
            eased.FlatOut = false;
            shapes[count++] = eased;
        }

        if (side == 0)
        {
            bool hornReady = now.BoostLeft <= 0f && now.WheelieLeft <= 0f && now.BoostRechargeLeft <= 0f && !now.DriftWanted;
            if (hornReady)
            {
                PlanShape boost = Decision(0, 0f, 0, 0f, 0f);
                boost.Boost = true;
                shapes[count++] = boost;
            }
            // under the game's least speed a drift pressed now would be dropped at once (Drifts)
            bool tooSlow = Drifts && now.Velocity.magnitude < ScooterModel.DRIFT_MIN_SPEED;
            if (maxTier > 0)
                for (int d = -1; d <= 1; d += 2)
                    for (int a = tooSlow ? 1 : 0; a < DRIFT_STARTS.Length; a++)
                    {
                        for (int tier = 1; tier <= maxTier; tier++)
                            shapes[count++] = Decision(d, DRIFT_STARTS[a], tier, 0f, 0f);
                        shapes[count++] = Decision(d, DRIFT_STARTS[a], PlanShape.NEVER, 0f, 0f);
                    }
        }
        else if (maxTier > 0)
        {
            // tiers it already has would let go at once: the same as "let go now"
            int has = ScooterModel.Tier(now.DriftPoints, threshold);
            for (int tier = has + 1; tier <= maxTier; tier++)
                shapes[count++] = Decision(side, 0f, tier, 0f, 0f);
            shapes[count++] = Decision(side, 0f, PlanShape.NEVER, 0f, 0f);
        }
        return count;
    }

    PlanShape Decision(int side, float at, int releaseTier, float opening, float openingFor)
    {
        return new PlanShape { DriftSide = side, DriftAt = at, ReleaseTier = releaseTier, OpeningSteer = opening, OpeningFor = openingFor, FlatOut = Throttle && side == 0 };
    }

    // Rolls plan i, its decision then the tail, and scores it, all but the cost of ending too fast for the bends ahead (the
    // dearest part to work out, so left to the caller for plans that could still win): NaN when it is ruled out (water). Out:
    // the end speed and the line index the end is nearest
    float Roll(int i, int steps, in ScooterState now, in ScooterTuning tuning, in ScooterFit fit,
               Func<Vector3, Vector3, RoadHit> road, int maxTier, float roadY, out float endSpeed, out int endIndex)
    {
        PlanShape shape = shapes[i];
        ScooterState s = now;
        int row = i * (MAX_STEPS + 1);
        paths[row] = s.Position;
        Vector2 checkedTo = s.Position;
        float nextCheck = ROAD_CHECK_EVERY;
        float checkedY = roadY;
        float travelled = 0f;
        float verge = 0f;
        bool wall = false, released = false, letGo = false;
        int hint = nearestInWindow;
        endSpeed = 0f;
        endIndex = windowStart;
        if (Explain)
        {
            terms[i] = new PlanTerms { RuledAt = -1, WallAt = -1 };
            states[row] = s;
        }

        for (int k = 0; k < steps; k++)
        {
            float t = k * STEP;
            ScooterInput input = Tail(s, shape, t, tuning, ref hint, ref letGo);
            if (k < KEPT_STEPS)
                inputs[i * KEPT_STEPS + k] = input;
            if (Explain)
                stepInputs[i * MAX_STEPS + k] = input;
            int sideBefore = s.DriftSide;
            Vector2 before = s.Position;
            ScooterModel.Step(ref s, input, tuning, fit, STEP);
            if (sideBefore != 0 && s.DriftSide == 0 && !input.Drift)
                released = true;
            travelled += (s.Position - before).magnitude;
            paths[row + k + 1] = s.Position;
            rolled[i] = k + 1;
            if (Explain)
                states[row + k + 1] = s;

            float tEnd = (k + 1) * STEP;
            if (tEnd >= nextCheck - 0.001f || k == steps - 1)
            {
                float fromY = checkedY;
                RoadHit hit = Check(road, checkedTo, s.Position, s.Velocity, tEnd, released, ref checkedY, ref hint);
                if (hit == RoadHit.Water)
                {
                    if (Explain)
                    {
                        terms[i].RuledAt = k + 1;
                        terms[i].RuledWide = explainWide;
                        terms[i].RuledByWater = explainWater;
                        terms[i].RuledBare = road(Ground(checkedTo, fromY), Ground(s.Position, checkedY));
                    }
                    return float.NaN;
                }
                if (Explain && hit == RoadHit.Wall && terms[i].WallAt < 0)
                    terms[i].WallAt = k + 1;
                wall |= hit == RoadHit.Wall;
                if (hit == RoadHit.Verge)
                    verge += (s.Position - checkedTo).magnitude;
                checkedTo = s.Position;
                nextCheck += ROAD_CHECK_EVERY;
            }
        }

        // a horn boost carries on well past the horizon: its straight run must be free of water
        if (shape.Boost && travelled < BOOST_CLEAR && s.Velocity.sqrMagnitude > 1e-4f)
        {
            Vector2 on = s.Position + s.Velocity.normalized * (BOOST_CLEAR - travelled);
            RoadChecks++;
            RoadHit far = road(Ground(s.Position, checkedY), Ground(on, checkedY));
            if (far == RoadHit.Water || far == RoadHit.Verge)
            {
                if (Explain)
                    terms[i].RuledAt = steps;
                return float.NaN;
            }
        }

        float arc, off;
        Vector2 tangent;
        Project(s.Position, ref hint, out arc, out off, out endIndex, out tangent);
        endSpeed = s.Velocity.magnitude;

        float score = arc + W_END_SPEED * Vector2.Dot(s.Velocity, tangent);
        if (s.DriftSide != 0)
            score += W_CHARGE * Mathf.Min(s.DriftPoints, maxTier * tuning.DriftBoostThreshold);
        score -= W_HEADING * Mathf.Abs(Mathf.DeltaAngle(s.Heading, Angle(tangent)));
        score -= W_OFF_LINE * Mathf.Max(0f, off - OFF_LINE_FREE);
        if (wall)
            score -= WALL_COST;
        score -= Mathf.Min(W_VERGE * verge, VERGE_MOST);

        if (arc > gateArc && MissesGate(row, steps)) // gateArc is NaN without a gate ahead: never
            score -= MISS_COST;
        if (Explain)
        {
            terms[i].Progress = arc;
            terms[i].Speed = W_END_SPEED * Vector2.Dot(s.Velocity, tangent);
            terms[i].Charge = s.DriftSide != 0 ? W_CHARGE * Mathf.Min(s.DriftPoints, maxTier * tuning.DriftBoostThreshold) : 0f;
            terms[i].Heading = -W_HEADING * Mathf.Abs(Mathf.DeltaAngle(s.Heading, Angle(tangent)));
            terms[i].OffLine = -W_OFF_LINE * Mathf.Max(0f, off - OFF_LINE_FREE);
            terms[i].Wall = wall ? -WALL_COST : 0f;
            terms[i].End = s;
        }
        return score;
    }

    // Whether the path rolled into this row never comes within GateReach of the gate
    bool MissesGate(int row, int steps)
    {
        for (int k = 0; k < steps; k++)
        {
            Vector2 a = paths[row + k], ab = paths[row + k + 1] - a;
            float length2 = ab.sqrMagnitude;
            float u = length2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(Gate.Value - a, ab) / length2) : 0f;
            if ((a + ab * u - Gate.Value).sqrMagnitude <= GateReach * GateReach)
                return false;
        }
        return true;
    }

    // What the plan asks for t seconds in, from the state it has rolled to: the decision's drift button, opening and horn, and
    // the tail's stick and throttle. letGo turns true (and stays) once the planned drift is let go or has ended
    ScooterInput Tail(in ScooterState s, in PlanShape plan, float t, in ScooterTuning tuning, ref int hint, ref bool letGo)
    {
        float speed = s.Velocity.magnitude;
        float arc, off;
        int index;
        Vector2 tangent;
        Project(s.Position, ref hint, out arc, out off, out index, out tangent);
        Vector2 aim = PointAt(arc + Mathf.Min(AIM_BASE + AIM_TIME * speed, Throttle ? AIM_FAR : AIM_MOST), hint) - s.Position;

        // the heading wanted: at the aim, and past it by the angle the slide is off it, to swing the sliding ball round
        float aimAngle = aim.sqrMagnitude > 1e-4f ? Angle(aim) : Angle(tangent);
        float slideAngle = speed > 1f ? Angle(s.Velocity) : s.Heading;
        float wanted = aimAngle + SLIDE_LEAD * Mathf.Clamp(Mathf.DeltaAngle(slideAngle, aimAngle), -45f, 45f);

        // the drift button
        bool onPlannedSide = plan.DriftSide != 0 && s.DriftSide == plan.DriftSide;
        if (onPlannedSide && ScooterModel.Tier(s.DriftPoints, tuning.DriftBoostThreshold) >= plan.ReleaseTier)
            letGo = true;
        if (plan.DriftSide != 0 && s.DriftSide == 0 && t > plan.DriftAt && s.DriftHeld)
            letGo = true; // the drift it pressed for has ended (or never started): no second press
        bool drift = plan.DriftSide != 0 && !letGo && t >= plan.DriftAt && (s.DriftSide == plan.DriftSide || s.DriftSide == 0);
        bool pressing = drift && s.DriftSide == 0;
        if (pressing && s.DriftHeld && !s.DriftWanted)
            drift = false; // the button is still down from before: let it up so this step's press counts next step

        float steer;
        if (pressing)
            steer = plan.DriftSide; // a drift starts on a press with the stick off-centre, on the stick's side
        else if (t < plan.OpeningFor)
            steer = plan.OpeningSteer;
        else if (s.DriftSide != 0 && drift)
        {
            // the drift pushes off its heading towards the outside: the heading wanted is the push wanted plus that angle
            float pushOff = Mathf.Atan2(1f, tuning.DriftSidewaysScalar) * Mathf.Rad2Deg;
            float more = s.DriftSide * Mathf.DeltaAngle(s.Heading, wanted + s.DriftSide * pushOff);
            steer = more > DRIFT_BAND ? s.DriftSide : more < -DRIFT_BAND ? -s.DriftSide : 0f;
        }
        else
            steer = Mathf.Clamp(Mathf.DeltaAngle(s.Heading, wanted) / LOCK_DEGREES, -1f, 1f);

        // full throttle, lifted while faster than the bends ahead of where it has got to allow; never the brake
        float accelerate = 1f;
        if (t < plan.LiftFor || (!plan.FlatOut && speed > BendSpeedAt(index)))
            accelerate = s.DriftSide != 0 && drift ? DRIFT_LIFT : 0f;

        return new ScooterInput { Steer = steer, Accelerate = accelerate, Drift = drift, Boost = plan.Boost && t < STEP };
    }

    // The road check from the last checked point to this one, the end widened away from the line by the model's error by
    // then: its median error, or for water after a drift release (the boost's landing is less sure) its release error.
    // checkedY is the height of the last checked point, then of this one
    RoadHit Check(Func<Vector3, Vector3, RoadHit> road, Vector2 from, Vector2 to, Vector2 velocity, float t, bool released,
                  ref float checkedY, ref int hint)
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

        Vector3 start = Ground(from, checkedY);
        if (Hills)
            checkedY = HeightAt(arc, hint);
        float roadY = checkedY;
        Vector3 end = Ground(to + outward * Margin(t, false), roadY);
        RoadChecks++;
        explainWide = false;
        if (!released)
        {
            RoadHit hit = road(start, end);
            explainWater = ExplainLastWater;
            return hit == RoadHit.Verge ? OnVerge(road, start, to, roadY) : hit;
        }

        RoadHit wide = road(start, Ground(to + outward * Margin(t, true), roadY));
        if (Explain)
        {
            explainWater = ExplainLastWater;
            explainWide = wide == RoadHit.Water && road(start, end) != RoadHit.Water;
        }
        if (wide == RoadHit.Verge)
            return OnVerge(road, start, to, roadY);
        if (wide != RoadHit.Wall)
            return wide;
        // the wider margin is for water only: a wall is judged at the median margin
        RoadChecks++;
        RoadHit narrow = road(start, end);
        return narrow == RoadHit.Verge ? OnVerge(road, start, to, roadY) : narrow;
    }

    // A widened check met a dry verge: whether the plan itself goes over it, not just its margin
    RoadHit OnVerge(Func<Vector3, Vector3, RoadHit> road, Vector3 start, Vector2 to, float y)
    {
        RoadChecks++;
        return road(start, Ground(to, y));
    }

    /// <summary>
    /// How far (metres) a road check widens a plan's point t seconds in: the model's median error, or after a drift release its
    /// release error, times t / ScooterFit.TRUSTED_HORIZON. The errors were measured at TRUSTED_HORIZON (1.5 s), so an error
    /// t seconds in scales by t / 1.5 whatever the plan's own horizon: a weaker driver's shorter look ahead does not make the
    /// model less sure of where it will be after the same time
    /// </summary>
    public static float Margin(float t, bool afterRelease)
    {
        return (afterRelease ? ScooterFit.RELEASE_ERROR : ScooterFit.MEDIAN_ERROR) * t / ScooterFit.TRUSTED_HORIZON;
    }

    static Vector3 Ground(Vector2 p, float y)
    {
        return new Vector3(p.x, y, p.y);
    }

    static float Angle(Vector2 v)
    {
        return Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg;
    }

    // The line from two points before nearest to as far as a plan could reach and aim, moved sideways by lateral, with arc
    // lengths measured from nearest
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
            windowY[n] = line[i].y;
            windowArc[n] = arc;
            previous = p;
            n++;
            if (i > nearest && arc - arcAtNearest > reach)
                break;
        }
        windowCount = n;
        for (int k = 0; k < n; k++)
            windowArc[k] -= arcAtNearest;
        gateArc = float.NaN;
        if (Gate != null)
        {
            // where on the line the gate is: its first point within reach's nearest, if still ahead
            float nearestGate = (GateReach + 2f) * (GateReach + 2f);
            for (int k = nearestInWindow; k < n; k++)
            {
                float d = (window[k] - Gate.Value).sqrMagnitude;
                if (d < nearestGate)
                {
                    nearestGate = d;
                    gateArc = windowArc[k];
                }
                else if (!float.IsNaN(gateArc))
                    break;
            }
            if (gateArc <= 0f)
                gateArc = float.NaN;
        }
        BuildBendSpeeds();
    }

    void Grow()
    {
        Array.Resize(ref window, window.Length * 2);
        Array.Resize(ref windowArc, windowArc.Length * 2);
        Array.Resize(ref windowY, windowY.Length * 2);
        Array.Resize(ref windowBend, windowBend.Length * 2);
        Array.Resize(ref windowTurn, windowTurn.Length * 2);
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

    // The window's point at this arc length, walking on from segment from; the last point past the end
    Vector2 PointAt(float arc, int from)
    {
        int k = Mathf.Max(0, from);
        while (k + 1 < windowCount && windowArc[k + 1] < arc)
            k++;
        if (k + 1 >= windowCount)
            return window[windowCount - 1];
        float length = windowArc[k + 1] - windowArc[k];
        return length > 1e-6f ? Vector2.Lerp(window[k], window[k + 1], (arc - windowArc[k]) / length) : window[k + 1];
    }

    // The line's height at this arc length, on segment k
    float HeightAt(float arc, int k)
    {
        if (k + 1 >= windowCount)
            return windowY[windowCount - 1];
        float length = windowArc[k + 1] - windowArc[k];
        return length > 1e-6f ? Mathf.Lerp(windowY[k], windowY[k + 1], (arc - windowArc[k]) / length) : windowY[k];
    }

    // The fastest (m/s) the bends ahead of this line point allow, from the window's own bend speeds; past the window, none
    float BendSpeedAt(int index)
    {
        int k = index - windowStart;
        return k >= 0 && k < windowCount ? windowBend[k] : float.PositiveInfinity;
    }

    // Each window point's bend speed: the lowest BotBrain.SpeedFor (with the model's bend speeds) over the bends from it to
    // the window's end. A bend's turn at a point is the change in the line's direction from BotBends.ARC / 2 metres before it
    // to as far after: the turn BotBends.SpeedAt is worked out for (an arc of that length). BotLine.BendSpeed is not used: it
    // measures the angle between the two halves' chords, half the turn over its window, so it would call a 90 degree bend
    // over 15 m gentle
    void BuildBendSpeeds()
    {
        float half = BotBends.ARC * 0.5f;
        int back = 0, ahead = 0;
        for (int k = 0; k < windowCount; k++)
        {
            while (back + 1 < k && windowArc[k] - windowArc[back + 1] >= half)
                back++;
            if (ahead < k)
                ahead = k;
            while (ahead + 1 < windowCount - 1 && windowArc[ahead] - windowArc[k] < half)
                ahead++;
            float turn = 0f;
            if (back < k && ahead + 1 < windowCount)
                turn = Mathf.Abs(Mathf.DeltaAngle(Angle(window[back + 1] - window[back]), Angle(window[ahead + 1] - window[ahead])));
            windowTurn[k] = turn;
        }
        // SpeedFor is sqrt(atBend^2 + 2 SLOWING distance): the lowest over the bends ahead is a running minimum from the end
        float least = float.PositiveInfinity;
        for (int k = windowCount - 1; k >= 0; k--)
        {
            if (Throttle)
            {
                // least is the speed itself here, worked back a segment at a time with the real slowing
                if (k + 1 < windowCount && !float.IsPositiveInfinity(least))
                    least += Slowing(least) / Mathf.Max(least, 1f) * (windowArc[k + 1] - windowArc[k]);
                if (windowTurn[k] > BotBrain.GENTLE_TURN)
                    least = Mathf.Min(least, speedAtBend(windowTurn[k]));
                windowBend[k] = least;
                continue;
            }
            if (windowTurn[k] > BotBrain.GENTLE_TURN)
            {
                float at = speedAtBend(windowTurn[k]);
                least = Mathf.Min(least, at * at + 2f * BotBrain.SLOWING * windowArc[k]);
            }
            windowBend[k] = float.IsPositiveInfinity(least) ? least : Mathf.Sqrt(Mathf.Max(0f, least - 2f * BotBrain.SLOWING * windowArc[k]));
        }
    }

    // How hard (m/s2) the scooter slows at this speed with the throttle off, as ScooterModel's friction and drag do
    float Slowing(float speed)
    {
        return slowFixed + slowDrag * speed * (1f + Mathf.Clamp01(1f - speed / 20f));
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
