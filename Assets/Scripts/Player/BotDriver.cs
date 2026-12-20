using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using Debug = UnityEngine.Debug;

/// <summary>
/// A CPU driver for one scooter (bots phase G1): it drives as a pad would (IDriveInput), towards what its personality
/// (Kind) scores best — a free order, or a rival to steal from, boosting into them when close — then to where its order
/// goes (BotTactics), along a path on the Scooter NavMesh (straight at it without one), boosting when lined up on a far
/// corner and backing out when stuck. The courier swerves from boosting rivals while it carries something.
/// Set it as the scooter's BallDriving.DriveInput. Only where the rules run: a client's scooters follow the host's.
/// Developers: F7 hands Player 1's scooter to a bot and back (BotAutopilot)
/// </summary>
public class BotDriver : MonoBehaviour, IDriveInput
{
    const float BOOST_HOLD = 0.2f;    // how long it holds boost, in seconds
    const float BOOST_EVERY = 2.5f;   // the least time between boosts
    const string AGENT = "Scooter";   // the NavMesh agent type the scenes bake for scooters (EDITOR-TODO.md, Bots)
    const float REPATH_EVERY = 0.5f;  // how often it asks for a fresh path, in seconds
    const float SNAP = 10f;           // how far off the NavMesh the scooter or its target may be, in metres
    const float RETARGET = 2f;        // a target this far from the path's end (metres) asks for a new path at once
    const int MAX_CORNERS = 64;
    const float ROAD_REACH = 40f;     // how far it looks for a road when it has no path, in metres
    const float WATER_LOOK = 1f;      // how far ahead it watches for a road ending in water, in seconds of travel
    const float WALL_LOOK = 0.35f;    // and in a wall, where a mistake only costs a bump
    const float WATER_SPEED = 12f;    // what it slows to near each (m/s)
    const float WALL_SPEED = 20f;
    const float SHORE_CLEAR = 8f;     // a spot to run to this far from a road's edge is clear of whatever's past it, in metres
    const float CORNER_CLOSE = 6f;    // this near where it's running to, it looks again at once, in metres
    static readonly float[] FLEE_TURNS = { 0f, 45f, -45f, 90f, -90f, 135f, -135f }; // degrees off straight away
    const float DROP_NEAR = 3f, DROP_FAR = 8f; // how far past the edge it looks for water, in metres
    const float DROP_ABOVE = 1.5f, DROP_DEPTH = 3f; // ground counts from this far above the road's level to this far below
    const float EDGE_SNAP = 3f;       // this close to the NavMesh it counts as on it, in metres
    const float EDGE_MIN_SPEED = 8f;  // slower than this (m/s) it can't run into a wall hard enough to matter
    const float WATER_LEAST_LOOK = 6f; // however slow, it watches this far ahead for water (metres): bots crawled off the river bank
    const float EDGE_BACK_IN = 8f;    // how far along and in from an edge it heads, in metres
    const int GIVE_UP_AFTER = 2;      // stuck this many times running, it chooses again
    const float ROAM_FAR = 50f;       // and one this much further off is worth half as much to be near
    const float ROAM_NEAR = 15f;      // with nothing to do, a rival this close is close enough
    const float OVERRUN = 15f;        // road ending this far past its target counts as an edge to stop short of, in metres
    const float TARGET_TURN = 120f;   // it brakes for such a target as for a corner this sharp
    const float ORDER_BARRED = 20f;   // how long it leaves an order alone after failing to reach it, in seconds
    const float JUMP_LOOK = 35f;      // the golden round: a lip this near, with road across a gap past it, is a jump (metres)
    const float JUMP_MIN = 6f, JUMP_MAX = 36f, JUMP_STEP = 3f; // how far past the lip it looks for the landing
    const float JUMP_RISE = 1.5f;     // a landing no higher than this above the lip can be reached
    const float JUMP_BOOST_ANGLE = 12f, JUMP_BOOST_SPEED = 12f; // lined up this well and this fast, it boosts off the lip
    const float PARTIAL_GIVE_UP = 10f; // a path that stops short of its order, this close to the stop (metres): it can't be got at
    const float DODGE_MOST = 6f;      // the most the courier's swerve moves its aim, in metres (more leaves the road)
    const float OFF_LINE = 4f;        // further than this from its line (metres) it has been knocked off it, and blends back
    const float RESPAWN_JUMP = 10f;   // moved this far (metres) in one frame: a respawn put it somewhere else
    const float LOOK_LEAST = 4f;      // the least it looks ahead on its line when the road won't let it see further, in metres
    const float DRIFT_SPAN = 16f;    // a bend's heading change is measured across this much line (metres): a smoothed corner is spread out
    const float BACK_ROOM = 8f;       // backing round needs this much road behind it, not water (metres)
    const float BOOST_WATER_CLEAR = 70f; // it boosts at no water this near ahead: a boost carries it 40 m and then it can't stop (metres)
    const float BACK_REST = 2f;       // after backing round it drives on for this long before it may again (seconds)
    const float TARGET_HANDOVER = 5f; // within this (m/s) of the speed its target allows, the old block drives, to slow for it
    const float HILL_SNAP = 5f;       // a road check's point off the NavMesh looks this far above and below too: the line cuts over humps (metres)
    const float VERGE_REACH = 3f;     // a plan may leave the road over dry ground by this much (metres)...
    const float VERGE_CLEAR = 10f, VERGE_SIDE = 8f; // ...with no water this near past it and to the far side of it
    const float VERGE_DROP = 1f;      // ground further below the road than this is a bank down to water, not a verge (metres)
    const float VERGE_LONGEST = 15f;  // the longest stretch judged for one (metres): longer, off the road is off the road
    const float VERGE_ROOM = 0.5f;    // and nothing standing this near to the way across it
    const float VERGE_STEP = 2f;      // looked for this often
    const float DELIVERED_WITHIN = 10f; // a package gone this near its drop-off was delivered, not stolen (metres)
    const float STOP_LOOK = 2f;       // a wall stops the scooter at an edge if something stands this near past it (metres)
    const float STOP_HEIGHT = 0.6f;   // looked for at about the ball's height above the road (metres)
    const float STOP_INSIDE = 0.5f;   // from this far inside the edge (metres)
    const int STOP_HITS = 8;          // the most colliders the wall test looks through for one that stays put
    const float DRIFT_WATER_CLEAR = 8f; // it starts no drift with water this near, ahead or to the side (metres)
    static readonly float[] DRIFT_WATER_TURNS = { 0f, 45f, -45f, 90f, -90f }; // degrees off the way it's going
    const float RUN_ON = 60f;         // the planner's line on the last leg runs on this far past the target (metres): a plan's reach
    const float PASS_NEAR = 6f, PASS_AWAY = 8f; // a target passed: came this near (metres), then got this much further off

    BallDriving driving;
    Rigidbody ballBody;
    readonly Dictionary<Order, float> barredOrders = new Dictionary<Order, float>(); // until when
    OrderHandler handler;
    BotStuck stuck = new BotStuck();
    readonly BotChase chase = new BotChase();
    readonly List<BotOption> options = new List<BotOption>();
    // The free orders' spots, and where each one's option is in options (Choose's contest check)
    readonly List<Vector3> orderSpots = new List<Vector3>();
    readonly List<int> orderOptions = new List<int>();
    readonly HashSet<int> freeKeys = new HashSet<int>();
    // The seat it claims under, kept: the roster has let go of it by the time the bot is destroyed
    int claimSeat = -1;
    // The round (its DrivingFrom) the shared claims were last cleared for, by whichever bot got there first
    static float clearedFor = float.NaN;
    readonly List<Component> targets = new List<Component>();     // each option's order, or its victim's OrderHandler
    readonly List<Transform> victimBalls = new List<Transform>(); // a steal's victim's scooter (null for an order)
    readonly List<Vector3> threats = new List<Vector3>();
    BotSituation situation;           // its own state as it last chose
    Component chosen;                 // the order or victim it's going for, else null: deliver, or nothing to do
    Transform victimBall;
    int victimSeat = -1;
    bool intercept, golden;           // the trials its seat plays with, with hills
    // The golden round (BotGoldenTactics)
    const float GOLDEN_LOOK_EVERY = 0.25f; // how often it looks at who is where on the course, in seconds
    const float GOLDEN_LEAD = 10f;    // the furthest ahead it meets the golden carrier, in seconds: there is one way to go
    const float EASE_ON = 60f;        // easing ahead of the carrier, it aims this far along the course (metres)
    const float WAIT_PAST = 45f, WAIT_NEAR = 12f; // it waits this far past the first jump's landing, within this of it (metres)
    const float SECOND_JUMP_SPEED = 36f; // without a horn ready, it takes the second jump only this fast (m/s)
    const float JUMP_SAVE_HORN = 100f; // this near a jump's run-up it keeps its horn for it (metres)
    const float FLIGHT = 4f;          // the longest it is taken to be in the air after a lip (seconds)
    static BotCourse course;          // worked out by whichever bot gets there first, and the round (its DrivingFrom) it is for
    static float courseFor = float.NaN, landingArc;
    GoldenRole role;
    Vector3? goldenSpot;
    float sinceGoldenLook, easeSpeed, jumpUntil;
    BotJump? routeJump;               // the jump on its way to its target, if any
    readonly NavMeshPath[] legs = new NavMeshPath[2];
    readonly List<Vector3> firstLeg = new List<Vector3>();
    // Chasing (BotIntercept): the way its victim is expected to go, how fast, and where on it they meet
    const float LOOK_EVERY = 0.2f;    // how often it works that out, in seconds
    const float CHASE_REPATH = 0.2f;  // and asks for a fresh path to it: the old one still leads along the victim's way
    const float CROSSING = 60f;       // meeting its victim's way at more than this (degrees), it goes straight over it...
    const float CROSSING_ROOM = 25f;  // ...with this much road there (metres), else it turns along it
    const float SIDE_NEAR = 30f, SIDE_MOST = 4f; // this near it, it moves across its line to the victim's side of the road, by this much (metres)
    const float STRIKE_FOLLOW = 0.25f; // it steers at its victim this long past when the hit was due (seconds)
    const float STRIKE_WATER = 45f;   // it strikes with no water this near ahead (metres)
    readonly List<Vector3> victimRoute = new List<Vector3>(), victimNext = new List<Vector3>();
    NavMeshPath victimPath;
    float sinceVictimLook, victimSpeed, meetIn, strikeSeen, strikeError, strikeAt, strikeUntil;
    bool strikePending;               // a strike is on, waiting for its drift to end
    Transform lookedAt;
    Rigidbody victimBody;
    Vector3 meetAt;
    float chaseLimit;
    int chosenWorth;                  // what it chose was worth, and how far away it was (BotStats)
    float chosenDistance;
    int heldBefore;
    // The trials its seat plays with (BotLab), read when its seat is known
    int trialSeat = -2;
    bool guards, picks, packs;
    readonly BotShield shield = new BotShield();
    float bankUntil;                  // it stole something: until then (Time.time) it goes nowhere but to the drop-off
    // The other seats' scooters, looked up every REPATH_EVERY (Rivals)
    struct Rival
    {
        public int Seat;
        public OrderHandler Handler;
        public BallDriving Ball;
        public Rigidbody Body;
    }
    readonly List<Rival> rivals = new List<Rival>();
    float nextRivals;
    bool inRound;
    float sinceChoice = REPATH_EVERY;
    readonly List<Vector3> corners = new List<Vector3>();
    readonly Vector3[] cornerBuffer = new Vector3[MAX_CORNERS];
    readonly List<Vector3> line = new List<Vector3>(); // the racing line through corners (BotLine), else the corners themselves
    bool lineSmooth;                  // whether line is smoothed (false: that left the road, so it's the raw corners)
    int nearest = -1;                 // the line point nearest the scooter
    float sinceUpset = BotLine.REJOIN_SECONDS; // since a bump, spin-out, respawn or running off its line (seconds)
    bool offLine;
    Vector3 lastPosition;
    bool hasLastPosition;
    float lateral;                    // how far right of its line it drives (metres; passing a rival)
    readonly List<Transform> rivalBalls = new List<Transform>();  // the other seats' scooters, looked up every REPATH_EVERY
    readonly List<Vector3> rivalPositions = new List<Vector3>();  // where the ones to pass are now
    float sinceRivals = REPATH_EVERY;
    bool driftHeld;
    float driftSide;
    float driftFor;                   // how long it has held the drift button (seconds)
    bool backing;                     // backing round towards an aim behind it, and for how long; then a rest
    float backedFor, backRest;
    NavMeshPath path;
    int corner;                       // which of corners it's steering at
    float sincePath = REPATH_EVERY;
    Vector3 pathTarget;
    // Looked up once. Agent type IDs can be any int, negative too, so whether one was found is kept apart
    static bool agentLooked, hasAgent;
    static int agentType;

    float steer, accelerate, brake;
    float boostHeld = -1f;

    /// <summary>The command-line switches the bot bench passes (tools/botbench.py): -botplanner 0|1, -botstrength 0..1</summary>
    public const string PLANNER_SWITCH = "-botplanner", STRENGTH_SWITCH = "-botstrength";

    /// <summary>
    /// Whether bots drive by the look-ahead planner (BotPlanner): the Hard CPU drivers (MATCH RULES, HouseRules.HardBots).
    /// False, the Normal ones: the older steering and pedal block, which brakes earlier, boosts less often and eases off
    /// ahead of the best human (BotSkill). The bench and tests force one: -botplanner, or setting it
    /// </summary>
    public static bool UsePlanner
    {
        get => forcedPlanner ?? HouseRules.Playing.HardBots;
        set => forcedPlanner = value;
    }
    static bool? forcedPlanner = PlannerSwitch(Environment.GetCommandLineArgs());

    /// <summary>Tests: back to the match's own difficulty</summary>
    internal static void FollowRules()
    {
        forcedPlanner = null;
    }

    /// <summary>The planner's strength, 0 to 1 (BotPlanner.Plan): every bot drives at 1 in the game (bots never ease off);
    /// lower only for tests and the bench, from -botstrength</summary>
    public static float Strength = StrengthSwitch(Environment.GetCommandLineArgs(), 1f);

    /// <summary>The planner's cost, in the profiler</summary>
    static readonly ProfilerMarker PlanMarker = new ProfilerMarker("BotDriver.Plan");
    /// <summary>The frame some bot last planned in: no two bots plan in the same frame</summary>
    static int plannedFrame = -1;
    /// <summary>Bend speed tables kept for the tunings in play (a package held changes the recharge, the golden order the
    /// force), so bots with different tunings do not rebuild one shared table in turn (about 15 ms each)</summary>
    const int BEND_TABLES = 4;
    static readonly BotBends[] bendTables = new BotBends[BEND_TABLES];
    static int nextBendTable;

    readonly BotPlanner planner = new BotPlanner();
    bool hills, drifts;               // the trials its seat plays with (BotLab), read as it plans
    Func<Vector3, Vector3, RoadHit> roadCheck; // made once: the planner calls it about 150 times a plan
    bool plannerStarted;
    float sincePlan;
    bool replanNow;
    bool sawDrift;                    // the game has started the drift since the button went down
    bool planBoost;                   // the plan asks for the horn this frame
    float wheelieUntil;               // when the last horn boost's wheelie ends (Time.time), for the model's state
    bool roadSampled;                 // the last road check's start, put on the NavMesh: the first check of every plan starts
    Vector3 roadFrom;                 // at the scooter, so it is looked up once a plan
    NavMeshHit roadStart;
    readonly List<Vector3> runOn = new List<Vector3>(); // the planner's line on the last leg (RunOn)
    BotStats.NoPlanWhy noPlanWhy;     // why PlanDrive last found no plan (BotStats), and whether its last plan found one
    bool planFound;
    Vector3 passTarget;               // the target a pass is watched for, the nearest it has come, and whether it was counted
    float passClosest = float.PositiveInfinity;
    bool passCounted;
    // The bench's plan dump (BotPlanDump, off in play): what last changed the drift button, what the dump last saw, and
    // until when plans are written after a press or release
    string driftWhy = "";
    bool dumpHeld, dumpDrifting;
    float dumpUntil;

    /// <summary>Whether the planner drove this frame (on the ground, or holding its last inputs in the air); tests</summary>
    internal bool PlannerDriving { get; private set; }
    /// <summary>Whether this frame it held its last stick and throttle in the air; tests</summary>
    internal bool PlannerInAir { get; private set; }
    /// <summary>The frame it last planned in, how many plans it has made and how many found nothing, the state the last one
    /// started from, and the time all its plans took (Stopwatch ticks); tests</summary>
    internal int PlanFrame { get; private set; } = -1;
    internal int Plans { get; private set; }
    internal int FailedPlans { get; private set; }
    internal ScooterState PlannedFrom { get; private set; }
    internal long PlanTicks { get; private set; }
    internal int PlanRoadChecks { get; private set; }
    /// <summary>Whether it holds the drift button down now, and the side it pressed it for; tests</summary>
    internal bool HoldsDrift => driftHeld;
    internal float PressedSide => driftSide;
    /// <summary>Whether it is on the last leg to a target with road running on past it, where the planner may drive; tests</summary>
    internal bool OnLastLeg { get; private set; }
    /// <summary>Whether the old block drives this frame to slow for a target with the road ending past it; tests</summary>
    internal bool SlowingForTarget { get; private set; }
    internal float TargetSpeedLimit { get; private set; }
    /// <summary>The scooter as the model sees it now (tests)</summary>
    internal ScooterState ModelStateNow => ModelState(driving.Tuning());
    /// <summary>The planner's road check (tests)</summary>
    internal RoadHit RoadCheck(Vector3 from, Vector3 to)
    {
        ReadTrials();
        return Road(from, to);
    }
    /// <summary>A road check in place of the NavMesh one (tests: every plan ruled out); null for the real one</summary>
    internal Func<Vector3, Vector3, RoadHit> RoadForTests;

    // The bot trials its seat plays with (BotLab), read as each round starts
    bool lineTrial;

    // The Line trial: a line kept while it still serves, carried on through the target to the next likely goal
    const float NEXT_GOAL_WITHIN = 150f;  // it looks for the goal after this one from this near its target (metres)
    const float PASSED_REPATH = 0.15f;    // past the end of its line with the target still there: a new one this soon (seconds)
    const float CRAWL = 8f;               // slower than this (m/s) the planner never coasts
    const float ARRIVES_AT = 20f;         // the speed it is taken to pass its target at, for the way on (m/s)
    BotRoute route = new BotRoute(), onward = new BotRoute();
    readonly List<Vector3> allCorners = new List<Vector3>(), allLine = new List<Vector3>();
    readonly List<Vector3> beyond = new List<Vector3>(); // the line on from the target, its first point the target's; empty without one
    readonly List<int> cornerAt = new List<int>();       // where on the line each corner is
    Vector3? nextGoal;
    bool keptLine;                    // its line is one of these, not FindPath's
    bool roaming;                     // nothing to do: its target is a rival's scooter, which moves

    /// <summary>Whether it boosts at all (tests, and a bot level that never does)</summary>
    internal bool UsesBoost = true;
    float sinceBoost = BOOST_EVERY;

    /// <summary>Online bots: it drives only while a round is on (not in the tutorial, a cutscene or the results)</summary>
    internal bool OnlyInRound;

    public event Action<bool> BoostButton;
    public event Action<bool> DriftButton;
#pragma warning disable 67 // a bot doesn't emote (yet): there for IDriveInput
    public event Action<Vector2> EmotePad;
#pragma warning restore 67

    float IDriveInput.Steer => steer;
    float IDriveInput.Accelerate => accelerate;
    float IDriveInput.Brake => brake;
    float IDriveInput.CameraX => 0f;
    float IDriveInput.CameraY => 0f;
    bool IDriveInput.LookBehind => false;

    /// <summary>Its personality (online bots: by seat, OnlineGame). The courier, the mildest, until told</summary>
    public BotKind Kind { get; set; } = BotKind.Courier;

    /// <summary>How this round has gone (online bots log it as the round ends)</summary>
    internal BotStats Stats { get; private set; } = new BotStats();

    /// <summary>Who it's chasing to steal from now, else null (tests)</summary>
    public OrderHandler Victim { get; private set; }

    /// <summary>The seat it's chasing now, to steal from or in a game mode, else -1 (MatchRecorder)</summary>
    internal int ChaseSeat => victimBall != null ? victimSeat : -1;

    /// <summary>Where it's heading now (tests, gizmos); null with nothing to do</summary>
    public Vector3? Target { get; private set; }

    /// <summary>How well it drives this frame, 0 to 1 (BotSkill, from its score against the best human's): cornering speed, look-ahead, boosts</summary>
    public float Skill { get; private set; } = BotSkill.BASE;

    /// <summary>What it steers at: a point ahead on its racing line to Target, or Target itself without a path or near it</summary>
    public Vector3 Aim { get; private set; }

    /// <summary>Whether it has a path on the NavMesh to Target, rather than driving straight at it</summary>
    public bool HasPath => corners.Count > 0;

    /// <summary>How far right of its line it is steering (metres), to pass a rival; tests</summary>
    internal float Offset => lateral;

    /// <summary>Its racing line and the point on it nearest the scooter (-1 with none); tests</summary>
    internal IReadOnlyList<Vector3> Line => line;
    internal int LineNearest => nearest;
    /// <summary>The line the planner drives: on through the target towards the next goal when it knows one; tests</summary>
    internal IReadOnlyList<Vector3> PlannerLine => OnLastLeg || beyond.Count > 0 ? RunOn() : line;
    internal int Corners => corners.Count;

    /// <summary>Its path, for tests and the log: complete or partial, the corners, which one it's steering at</summary>
    internal string PathReport => HasPath ? path.status + " " + corners.Count + " corners (" + (lineSmooth ? "smooth" : "raw") + " line), at " + corner + " " + Aim.ToString("0") : "no path";

    /// <summary>Takes over a scooter</summary>
    public void Drive(BallDriving scooter)
    {
        // Already driving one: let go of it cleanly first (a held drift, the old handler's hits)
        if (driving != null)
            ReleaseDrift();
        if (handler != null)
            handler.GotHit -= Upset;
        driving = scooter;
        handler = scooter.GetComponentInParent<OrderHandler>();
        if (handler == null)
            handler = scooter.transform.root.GetComponentInChildren<OrderHandler>();
        scooter.DriveInput = this;
        FeatSync.Sank -= OnFell;
        FeatSync.Sank += OnFell;
        if (handler != null)
        {
            handler.GotHit -= Upset;
            handler.GotHit += Upset;
        }
    }

    /// <summary>Hands the scooter back to its pad</summary>
    public void Release()
    {
        // The roster has let go of the seat by the time it is destroyed: use the one it kept
        if (claimSeat >= 0)
            BotClaims.ReleaseSeat(claimSeat);
        ReleaseDrift();
        if (driving != null && ReferenceEquals(driving.DriveInput, this))
            driving.DriveInput = null;
        driving = null;
        FeatSync.Sank -= OnFell;
        if (handler != null)
            handler.GotHit -= Upset;
    }

    void OnDestroy()
    {
        Release();
    }

    void Update()
    {
        if (driving == null)
            return;
        bool plannedBefore = PlannerDriving;
        PlannerDriving = PlannerInAir = false;

        if (OnlyInRound && !InRound() && !WarmingUp())
        {
            if (inRound)
            {
                // The round is over: how it played, for the log
                Debug.Log(Stats.Line(Kind, OrderSync.SeatOf(handler)));
                if (UsePlanner)
                    Debug.Log(Stats.PlannerLine(OrderSync.SeatOf(handler)));
                Debug.Log(Stats.DrivenByLine(OrderSync.SeatOf(handler)));
                if (BotPlanDump.On)
                    BotPlanDump.Flush();
                Stats = new BotStats();
                inRound = false;
            }
            Forget();
            Target = null;
            DropLine();
            routeJump = null; // a golden-round jump kept its horn saved near the run-up in a rematch's main round
            corners.Clear();
            line.Clear();
            lateral = 0f;
            steer = accelerate = brake = 0f;
            // Nothing carries into the next round: no backing round, and no false respawn from where it stood
            backing = false;
            backedFor = backRest = 0f;
            sinceUpset = BotLine.REJOIN_SECONDS;
            hasLastPosition = false;
            planner.Drop();
            plannerStarted = false;
            ReleaseBoost(Time.deltaTime);
            ReleaseDrift();
            return;
        }
        // Steam's features reset FeatSync as they start: it listens again each round
        if (!inRound)
        {
            FeatSync.Sank -= OnFell;
            FeatSync.Sank += OnFell;
            // A new round: the contest rolls, races and hounds start afresh
            if (!Mathf.Approximately(clearedFor, PlayerInstantiate.DrivingFrom))
            {
                clearedFor = PlayerInstantiate.DrivingFrom;
                BotClaims.Clear();
            }
            ReadTrials();
            stuck = new BotStuck(); // it may have pushed at its frozen scooter since the cutscene
        }
        inRound = true;

        // Something new in its hold: a steal when it was chasing, else a pickup (before choosing again forgets which)
        int held = handler != null ? handler.HeldCount : 0;
        if (held > heldBefore)
        {
            if (Victim != null)
            {
                Stats.Stole();
                bankUntil = Time.time + BANK_SECONDS;
            }
            else
                Stats.PickedUp(chosenWorth, chosenDistance);
        }
        // Delivered (it's at its target): what next, at once; it made for the nearest rival until the next look. Robbed, it
        // takes its usual moment, or two bots trade one package back and forth, doubling it each time
        else if (lineTrial && held < heldBefore && Victim == null && Target != null && Flat(Target.Value - driving.transform.position) < DELIVERED_WITHIN)
            sinceChoice = REPATH_EVERY;
        heldBefore = held;

        Vector3 position = driving.transform.position;
        float dt = Time.deltaTime;
        // Somewhere else all at once: it respawned
        if (hasLastPosition && Flat(position - lastPosition) > RESPAWN_JUMP)
        {
            Upset();
            sincePath = REPATH_EVERY; // its line starts where it was: a fresh one at once
        }
        lastPosition = position;
        hasLastPosition = true;
        sinceUpset += dt;
        ReadTrials();
        Target = PickTarget(position, dt);
        BotProfile profile = BotPersonality.For(Kind);

        if (Target == null)
        {
            DropLine();
            corners.Clear();
            line.Clear();
            lateral = 0f;
            steer = accelerate = brake = 0f;
            ReleaseBoost(dt);
            ReleaseDrift();
            return;
        }

        sincePath += dt;
        bool leading = intercept && victimBall != null;
        // Not in the air off a jump: the nearest road may still be the one it left
        bool flying = routeJump != null && !driving.Grounded && Time.time < jumpUntil;
        // The golden round's way goes over its jumps, which a kept line knows nothing of
        if (lineTrial && victimBall == null && ModeMatch.Current == null && !roaming && !(golden && GoldenRound()))
            KeepLine(position, Velocity(), Target.Value);
        else if (!flying && (sincePath >= (leading ? CHASE_REPATH : REPATH_EVERY) || (!leading && (Target.Value - pathTarget).sqrMagnitude > RETARGET * RETARGET)))
        {
            sincePath = 0f;
            pathTarget = Target.Value;
            FindPath(position, Target.Value);
            if (leading)
                RunOnVictim();
        }
        corner = BotBrain.NextCorner(position, corners, corner);
        // A corner counts as reached from a few metres off, and paths hug the road's edge. If the straight line on to the
        // next one leaves the road (off a bridge, over the water), it isn't past the one it nearly reached yet
        // A kept line knows which corners are behind it
        if (keptLine)
            corner = CornerAhead(position);
        else if (corner > 1 && ScooterAgent(out int roadAgent) && NavMesh.SamplePosition(position, out NavMeshHit onRoad, EDGE_SNAP, Filter(roadAgent))
            && NavMesh.Raycast(onRoad.position, corners[corner], out NavMeshHit _, Filter(roadAgent)))
            corner--;
        // A complete path's last corner is the target pulled onto the NavMesh: the order itself is the better aim. A
        // partial path ends where the NavMesh does, nearest the target, so that's where it goes
        // A rival or a place to run to isn't: straight at it can mean straight over the water. The crown on the road is: bots
        // lifted off 15 m short of it, stopped, backed up and tried again, whole matches long (bench, 2026-12-17)
        bool last = corner >= 0 && corner == corners.Count - 1 && path.status == NavMeshPathStatus.PathComplete
            && victimBall == null && (ModeMatch.Current == null || toCrown);

        Vector3 velocity = Velocity();
        float speed = new Vector2(velocity.x, velocity.z).magnitude;
        nearest = BotLine.Nearest(line, position, nearest);
        // Along its racing line: a point ahead on it, further the faster it goes and the better it drives
        bool onLine = corner >= 0 && !last && nearest >= 0;
        Aim = onLine ? LineAim(position, BotLine.LookDistance(speed, DriveSkill)) : Target.Value;
        bool shielding = Threatened(position, velocity, profile, dt);
        if (shield.Awake)
            Aim += Vector3.ClampMagnitude(BotTactics.Dodge(position, Aim, threats) - Aim, DODGE_MOST);
        else if (!guards && profile.Dodges && handler != null && handler.HeldCount > 0)
            Aim += Vector3.ClampMagnitude(BotTactics.Dodge(position, Aim, BoostingRivals()) - Aim, DODGE_MOST);

        // Off the road with no path (thrown clear, a respawn): back to the nearest road before anything else
        // A path stopping short of its order, and it's nearly at the stop: over water, or off the road
        // The golden order is all there is to go for in its round: straight at it from there
        if (chosen is Order partly && corners.Count > 0 && path.status == NavMeshPathStatus.PathPartial
            && Flat(corners[corners.Count - 1] - position) < PARTIAL_GIVE_UP)
        {
            if (partly.Value == Constants.OrderValue.Golden)
                Aim = Target.Value;
            else
                GiveUp();
        }

        if (corner < 0 && ToRoad(position, out Vector3 road))
            Aim = road;

        // The golden round's gaps: the road stops at a lip with more road across from it. Lined up on the landing, flat out
        // and boosting off the lip, without the water caution that braked bots to a crawl there (playtest, 2026-11-25)
        bool jumping = golden && GoldenRound() ? OnRouteJump(position, out Vector3 landing) || (routeJump == null && JumpAhead(position, out landing)) : JumpAhead(position, out landing);
        if (jumping)
            Aim = landing;

        // About to leave the road (water, a wall): off the pedals and turning back on to it
        // A boost into its victim is steered at where the victim will be, as a person would
        bool striking = leading && (driving.Boosting || strikePending) && Time.time < strikeUntil && !jumping;
        if (striking)
            Aim = victimBall.position + VictimVelocity(victimBall.position) * Mathf.Clamp(strikeAt - Time.time, 0f, 1f);
        bool edgeAhead = false, water = false;
        Vector3 awayFromEdge = position;
        if (!jumping)
            edgeAhead = EdgeAhead(position, velocity, speed, out awayFromEdge, out water);
        if (striking && edgeAhead && !water)
            edgeAhead = false; // a boost goes through walls
        if (striking && edgeAhead)
            striking = false;
        if (edgeAhead)
            Aim = awayFromEdge;

        // Room to pass a rival on its line, not at an edge or a jump, and never its victim or chase target: that one it rams
        float wanted = 0f;
        if (onLine && !jumping && !edgeAhead)
        {
            RivalsToPass(dt);
            wanted = BotLine.Avoid(position, driving.transform.forward, speed, rivalPositions);
            if (leading && wanted == 0f && Flat(victimBall.position - position) < SIDE_NEAR)
                wanted = Mathf.Clamp(BotIntercept.SideOf(line, nearest, victimBall.position), -SIDE_MOST, SIDE_MOST);
            // A rival coming at it: over to the other side of the road
            if (shield.Awake && threats.Count > 0)
                wanted = Vector3.Dot(threats[0] - position, driving.transform.right) >= 0f ? -DODGE_SIDE : DODGE_SIDE;
        }
        lateral = BotLine.Offset(lateral, wanted, dt);

        // The bend speed is worked out only where it is used (the old block and its cruise boost), not on the planner's
        // frames; the target's limit (below) every frame, as the planner's hand-over needs it
        float bendSpeed = float.NaN;
        // Closing on a target with the road ending just past it (an order on a bank, a victim at the edge) once the speed
        // it allows comes within TARGET_HANDOVER of the speed: the old block, which slows for it, drives; the planner knows
        // nothing of the target. (Whenever TargetLimit is finite at all was tried first: the planner then drove 16% of a
        // minute's frames, as the limit is finite for most of the way to most targets; Task 6 fix round 1)
        // A line that carries on through the target bends on the road past it, and a victim on the move is driven through:
        // nothing to slow for
        float targetLimit = beyond.Count > 0 || (leading && victimSpeed > BotIntercept.STANDING) ? float.PositiveInfinity : TargetLimit(position);
        // Just ahead of the golden carrier it holds back for it, whatever it's heading for
        if (role == GoldenRole.Ease && golden && GoldenRound() && victimBall == null && chosen == null)
            targetLimit = Mathf.Min(targetLimit, easeSpeed);
        TargetSpeedLimit = targetLimit;
        bool forTarget = UsePlanner && targetLimit <= speed + TARGET_HANDOVER;
        if (forTarget && !SlowingForTarget)
            planner.Drop();
        SlowingForTarget = forTarget;
        // The last leg to a target with the road running on past it (not on a bank: its limit is none): the planner drives
        // it too, along its line carried on straight past the target, so it drives through the target rather than easing
        // off for the line's end. A bank-side target's last leg stays the old block's
        bool lastLeg = UsePlanner && last && nearest >= 0 && float.IsPositiveInfinity(targetLimit);
        if (lastLeg != OnLastLeg && beyond.Count == 0)
            planner.Drop();
        OnLastLeg = lastLeg;
        WatchPass(position, last);

        Vector3 toAim = Aim - position;
        float bearing = BotBrain.Bearing(driving.transform.forward, toAim);
        bool planned = false;
        if (stuck.Tick(position, dt))
        {
            // Backing out: reverse with the wheel the other way
            steer = -BotBrain.Steer(driving.transform.forward, toAim);
            accelerate = 0f;
            brake = 1f;
            // Still stuck after backing out: what it went for can't be got at from here, for now
            if (stuck.Repeats >= GIVE_UP_AFTER)
                GiveUp();
        }
        else if (BackRound(position, speed, bearing, dt))
        {
            // Turning round from a standstill: back round with the wheel the other way, as when stuck
            steer = -BotBrain.Steer(driving.transform.forward, toAim);
            accelerate = 0f;
            brake = 1f;
        }
        // The look-ahead planner drives along its line; off the road, without a usable line, or with every plan ruled out,
        // the block below (the edge code and all) drives this frame
        else if (UsePlanner && (onLine || lastLeg) && !jumping && !striking && !forTarget && PlanDrive(position, plannedBefore, dt))
            planned = true;
        else
        {
            // As fast as the line's bends ahead allow for its skill, and no faster than an edge or its target allow
            bendSpeed = BotLine.BendSpeed(line, nearest, BotSkill.CornerSpeed(DriveSkill));
            float limit = Mathf.Min(bendSpeed, targetLimit);
            if (edgeAhead)
                limit = Mathf.Min(limit, water ? WATER_SPEED : WALL_SPEED);

            steer = BotBrain.Steer(driving.transform.forward, toAim);
            BotBrain.Pedals(speed, limit, bearing, out accelerate, out brake);
            // Mid-boost the brake barely bites and wastes the boost: it only lifts, unless water is ahead (bench,
            // 2026-12-01: braking while boosting was over a third of all braking)
            if (driving.Boosting && !(edgeAhead && water))
                brake = 0f;
            if (jumping || striking)
            {
                accelerate = 1f;
                brake = 0f;
            }
        }

        // The planner works the drift button itself
        if (!planned)
            Drift(onLine && !jumping && !striking && !edgeAhead, speed, bearing, dt);
        // Whether the game has started the drift since the button went down (a drift the game drops is told from a press
        // still waiting for one)
        sawDrift = driftHeld && (sawDrift || driving.Drifting);
        PlannerDriving = planned;
        if (BotPlanDump.On && (driftHeld != dumpHeld || driving.Drifting != dumpDrifting))
        {
            BotPlanDump.Event(OrderSync.SeatOf(handler), driftHeld != dumpHeld ? driftWhy : "game", driftHeld, driving.Drifting, driving.DriftPoints, planned);
            dumpHeld = driftHeld;
            dumpDrifting = driving.Drifting;
            dumpUntil = Time.time + BotPlanDump.AFTER;
        }
        bool plannerWanted = UsePlanner && (onLine || lastLeg) && !jumping && !striking && !forTarget && !stuck.Reversing && !backing;
        Stats.Frame(planned, forTarget, plannerWanted);
        if (plannerWanted && !planned)
            Stats.NoPlan(noPlanWhy);
        Stats.DrivenBy(planned ? lastLeg ? BotStats.PLANNER_LAST_LEG : 0 : UsePlanner && forTarget && onLine && !jumping ? 1 : stuck.Reversing || backing ? 6 : jumping ? 5
            : onLine ? 2 : corner >= 0 && last ? 3 : 4, speed, accelerate);

        // Chasing: a boost into the victim when close and lined up, whenever it can (the game's boost rules still apply)
        bool hit = false;
        if (leading && victimBall != null) // giving up, stuck, drops it mid-frame
            hit = StrikeNow(position, dt);
        else if (victimBall != null)
        {
            Vector3 toVictim = victimBall.position - position;
            hit = BotTactics.BoostToHit(BotBrain.Bearing(driving.transform.forward, toVictim), new Vector2(toVictim.x, toVictim.z).magnitude, driving.Boosting);
        }
        sinceBoost += dt;
        // A rival about to hit it: a boost of its own makes it a clash, and it keeps what it holds
        bool parry = !hit && shielding && driving.BoostReady && !driving.Boosting && !WaterAhead(position, BOOST_WATER_CLEAR);
        if (shielding && !parry && !hit)
            Stats.Unparried(!driving.BoostReady || driving.Boosting);
        bool mayPress = UsesBoost && boostHeld < 0f && driving.BoostReady && !stuck.Reversing;
        bool waterJustAhead = edgeAhead && water;

        // Its own boosts: lined up on a clear straight with no bend to slow for, not mid-drift, and fewer when it's weaker.
        // The planner's own horn boost stands in for it on its frames. (Saving the horn for strikes and shields was tried:
        // no gain; bench, 2026-12-17)
        bool cruise = false;
        // In a game mode a Hard bot keeps its personality's own spacing (a fleeing crown holder must not get easier to catch)
        float boostEvery = ModeMatch.Current != null ? UsePlanner ? profile.BoostEvery : profile.BoostEvery * BotSkill.NORMAL_MODE_SPACING
            : BotSkill.BoostEvery(profile.BoostEvery, DriveSkill);
        if (!planned && sinceBoost >= boostEvery && !driftHeld && !SavesHorn(position))
        {
            if (float.IsNaN(bendSpeed))
                bendSpeed = BotLine.BendSpeed(line, nearest, BotSkill.CornerSpeed(DriveSkill));
            float straight = StraightAhead(position, toAim, onLine && !edgeAhead);
            cruise = BotBrain.Boosts(bearing, straight) && BotBrain.BoostClear(straight, bendSpeed, speed) && !WaterAhead(position, BOOST_WATER_CLEAR);
        }
        // Its own boosts wait for water ahead to be passed; the planner's has had 70 m of road checked already
        bool ownBoost = hit || parry || (jumping && Mathf.Abs(bearing) <= JUMP_BOOST_ANGLE && speed >= JUMP_BOOST_SPEED) || cruise;
        bool press = mayPress && ((ownBoost && !waterJustAhead) || (planned && planBoost));
        if (press)
        {
            boostHeld = 0f;
            sinceBoost = 0f;
            if (parry)
            {
                shield.Answered();
                Stats.Parried();
            }
            if (hit || parry)
            {
                if (hit)
                    Stats.Tried();
                // A boost the plan did not ask for: the next plan starts afresh from where it takes the scooter
                planner.Drop();
                replanNow = true;
            }
            BoostButton?.Invoke(true);
        }
        ReleaseBoost(dt);
    }

    const float BANK_SECONDS = 10f;   // how long after a steal it thinks of nothing but the drop-off
    const float DODGE_SIDE = 3f;      // how far to the side of its line it swerves from a rival about to hit it (metres)

    // Every other seat's scooter
    List<Rival> Rivals()
    {
        if (Time.time < nextRivals && nextRivals - Time.time <= REPATH_EVERY)
            return rivals;
        nextRivals = Time.time + REPATH_EVERY;
        rivals.Clear();
        PlayerRoster roster = PlayerInstantiate.Instance != null ? PlayerInstantiate.Instance.Roster : null;
        if (roster == null)
            return rivals;
        foreach (PlayerSlot slot in roster.Players)
        {
            OrderHandler other = slot.Player != null ? slot.Player.GetComponentInChildren<OrderHandler>(true) : null;
            BallDriving ball = slot.Player != null ? slot.Player.GetComponentInChildren<BallDriving>(true) : null;
            if (other != null && other != handler && ball != null && ball != driving)
                rivals.Add(new Rival { Seat = slot.Index, Handler = other, Ball = ball, Body = ball.Sphere != null ? ball.Sphere.GetComponent<Rigidbody>() : null });
        }
        return rivals;
    }

    // How a rival moves: its ball's velocity, or, moved by position (an online player's), worked out from that
    static Vector3 MotionOf(Rival rival)
    {
        return rival.Body != null && !rival.Body.isKinematic ? rival.Body.velocity
            : BotClaims.VelocityOf(rival.Seat, rival.Ball.transform.position, Time.time);
    }

    // Whether it would boost now to parry a rival about to take what it has: a package, or in a game mode the crown or its
    // freedom (it runs from them). The rivals coming at it are left in threats
    bool Threatened(Vector3 position, Vector3 velocity, BotProfile profile, float dt)
    {
        bool running = ModeMatch.Current != null;
        if (running ? !packs || runsFrom == 0 : !guards || handler == null || handler.HeldCount == 0 || !HouseRules.Playing.StealsOn)
            return shield.Tick(false, profile, dt, Roll);
        threats.Clear();
        foreach (Rival rival in Rivals())
        {
            if (rival.Ball == null || rival.Handler == null || (running ? (runsFrom & 1 << rival.Seat) == 0 : rival.Handler.HeldCount >= 2))
                continue;
            Vector3 at = rival.Ball.transform.position;
            if (BotTactics.Threatens(position, velocity, at, MotionOf(rival), rival.Handler.IsBoosting))
                threats.Add(at);
        }
        bool known = shield.Facing;
        bool answer = shield.Tick(threats.Count > 0, profile, dt, Roll);
        if (shield.Facing && !known)
            Stats.Threatened();
        return answer;
    }

    static readonly Func<float> Roll = () => UnityEngine.Random.value;

    // Where on its line it steers: the look-ahead point, set off sideways to pass a rival. Just knocked off the line (a
    // bump, a spin-out, a respawn, run wide), it blends back over a second from straight on rather than snapping round
    Vector3 LineAim(Vector3 position, float look)
    {
        // The straight on to the look-ahead point must stay on the road, as the line does: on a bend beside the water the
        // chord cuts over it, so it looks less far ahead there (bench, 2026-12-01: bots drove off on the chord)
        NavMeshHit here = default;
        bool onRoad = ScooterAgent(out int agent) && NavMesh.SamplePosition(position, out here, EDGE_SNAP, Filter(agent));
        NavMeshQueryFilter filter = onRoad ? Filter(agent) : default;
        if (onRoad)
        {
            while (look > LOOK_LEAST && NavMesh.Raycast(here.position, BotLine.LookAhead(line, nearest, look), out NavMeshHit _, filter))
                look = Mathf.Max(LOOK_LEAST, look * 0.5f);
        }
        Vector3 onLine = BotLine.LookAhead(line, nearest, look);
        if (lateral != 0f)
        {
            Vector3 along = BotLine.LookAhead(line, nearest, look + BotLine.SAMPLE) - onLine;
            along.y = 0f;
            if (along.sqrMagnitude < 1e-4f)
                along = new Vector3(onLine.x - position.x, 0f, onLine.z - position.z);
            if (along.sqrMagnitude > 1e-4f)
            {
                // Set off along the line's right-hand normal there, by as much as stays on the road
                Vector3 right = Vector3.Cross(Vector3.up, along.normalized);
                float room = lateral;
                while (Mathf.Abs(room) > 0.25f && (!onRoad || NavMesh.Raycast(here.position, onLine + right * room, out NavMeshHit _, filter)))
                    room *= 0.5f;
                if (Mathf.Abs(room) > 0.25f)
                    onLine += right * room;
            }
        }

        // Running off it counts once, as it goes: a line it can't get near (a path from off the road) still steers it
        bool off = Flat(line[nearest] - position) > OFF_LINE;
        if (off && !offLine)
            Upset();
        offLine = off;

        Vector3 forward = driving.transform.forward;
        forward.y = 0f;
        Vector3 straightOn = position + forward.normalized * look;
        // Straight on only where that's still road: off it, or with the road ending ahead, straight back to the line
        // Facing away from the line (spun round): straight on leads away, so it aims at the line at once
        float weight = BotLine.RejoinWeight(sinceUpset, forward, BotLine.LookAhead(line, nearest, BotLine.SAMPLE) - line[nearest]);
        if (weight < 1f && (!onRoad || NavMesh.Raycast(here.position, straightOn, out NavMeshHit _, filter)))
            weight = 1f;
        return Vector3.Lerp(straightOn, onLine, weight);
    }

    // Where the rivals it could pass are now: every other seat's scooter but its steal victim's or its chase target's. The
    // scooters are looked up every REPATH_EVERY, their positions every frame
    void RivalsToPass(float dt)
    {
        sinceRivals += dt;
        if (sinceRivals >= REPATH_EVERY)
        {
            sinceRivals = 0f;
            rivalBalls.Clear();
            PlayerRoster roster = PlayerInstantiate.Instance != null ? PlayerInstantiate.Instance.Roster : null;
            int mySeat = OrderSync.SeatOf(handler);
            if (roster != null)
            {
                foreach (PlayerSlot slot in roster.Players)
                {
                    BallDriving ball = slot.Player != null && slot.Index != mySeat ? slot.Player.GetComponentInChildren<BallDriving>(true) : null;
                    if (ball != null && ball != driving)
                        rivalBalls.Add(ball.transform);
                }
            }
        }
        rivalPositions.Clear();
        foreach (Transform ball in rivalBalls)
        {
            // A scooter that's gone is dropped at the next lookup (Unity's == calls it null)
            if (ball != null && ball != victimBall)
                rivalPositions.Add(ball.position);
        }
    }

    // Turning round from a standstill (a respawn facing away from its way on), it backs round, as a person would, rather
    // than making a forward U-turn whose circle is wider than a bridge (bench, 2026-12-01: a bot respawned at the city
    // bridge's north end facing north looped into the river beside it eleven times). Only with road behind it, not water
    bool BackRound(Vector3 position, float speed, float bearing, float dt)
    {
        backRest = Mathf.Max(0f, backRest - dt);
        bool wants = backing || (backRest <= 0f && speed < BotBrain.BACK_TURN_SPEED && Mathf.Abs(bearing) >= BotBrain.BACK_TURN_START);
        bool hold = wants && BotBrain.BacksRound(backing, speed, bearing, backedFor, RoomBehind(position));
        if (backing && !hold)
            backRest = BACK_REST;
        backedFor = hold ? backedFor + dt : 0f;
        backing = hold;
        return hold;
    }

    // Whether there's road behind it to back on to: no edge within BACK_ROOM metres, or one with ground past it (a wall)
    bool RoomBehind(Vector3 position)
    {
        if (!ScooterAgent(out int agent))
            return false;
        NavMeshQueryFilter filter = Filter(agent);
        Vector3 back = -driving.transform.forward;
        back.y = 0f;
        if (back.sqrMagnitude < 1e-4f || !NavMesh.SamplePosition(position, out NavMeshHit here, EDGE_SNAP, filter))
            return false;
        return !NavMesh.Raycast(here.position, here.position + back.normalized * BACK_ROOM, out NavMeshHit edge, filter) || !WaterPast(edge);
    }

    // Knocked off its line (a bump, a spin-out, a respawn): it blends back on to it
    void Upset()
    {
        sinceUpset = 0f;
        // The planner's carried plan no longer fits where it is: a fresh one at once
        planner.Drop();
        replanNow = true;
    }

    /// <summary>How well the old block drives: the score-gap skill, or with the planner on (bots never ease off) the best of it</summary>
    float DriveSkill => UsePlanner ? BotSkill.HIGH : Skill;

    // The planner's turn (the caller has ruled out backing out, backing round and a jump, and has a line): plans every
    // ReplanEvery (at once after an upset), one bot a frame, and plays the chosen plan's inputs back in between. In the air
    // it holds its last stick and throttle and leaves the buttons as they are. False when the old block should drive this
    // frame: off the road, no plan yet, or every plan ruled out
    bool PlanDrive(Vector3 position, bool plannedBefore, float dt)
    {
        sincePlan += dt;
        planBoost = false;
        if (!driving.Grounded)
        {
            PlannerInAir = plannedBefore;
            noPlanWhy = BotStats.NoPlanWhy.InTheAir;
            return plannedBefore;
        }
        if (!ScooterAgent(out int agent) || !NavMesh.SamplePosition(position, out NavMeshHit _, EDGE_SNAP, Filter(agent)))
        {
            noPlanWhy = BotStats.NoPlanWhy.OffTheNavMesh;
            return false;
        }

        // The game dropped the drift (too slow, the throttle lifted, a knock): let the button up, or the next press would
        // only be a hold, and plan afresh from not drifting
        if (driftHeld && sawDrift && !driving.Drifting)
        {
            driftHeld = false;
            sawDrift = false;
            driftWhy = "gamedrop";
            DriftButton?.Invoke(false);
            planner.Drop();
            replanNow = true;
        }

        float every = planner.ReplanEvery(Strength);
        if (!plannerStarted)
        {
            // Bots by seat plan a quarter of the gap apart
            plannerStarted = true;
            sincePlan = every - Mathf.Max(0, OrderSync.SeatOf(handler)) * every / 4f;
            replanNow = false;
        }
        if ((replanNow || sincePlan >= every) && plannedFrame != Time.frameCount)
            Plan();
        if (!planner.HasPlan)
        {
            // its last plan found none (no candidates: no line ahead to plan along), or its plan was dropped (an upset, the
            // game dropping a drift) and another bot planned this frame
            noPlanWhy = planFound ? BotStats.NoPlanWhy.Waiting
                : planner.Candidates == 0 ? BotStats.NoPlanWhy.NoLineAhead : BotStats.NoPlanWhy.AllRuledOut;
            return false;
        }

        ScooterInput input = planner.Input(sincePlan);
        // Every plan that drives on was ruled out or met a wall, and what is left is to roll to a stop: it stood there until
        // it counted as stuck. The old block turns or backs out of it
        if (lineTrial && input.Accelerate < 0.05f && PlannedFrom.Velocity.magnitude < CRAWL)
        {
            planner.Drop();
            planFound = true;
            noPlanWhy = BotStats.NoPlanWhy.Waiting;
            return false;
        }
        // The game takes a drift's side from the stick it read last frame when the button goes down: a press with the
        // stick just moved across to the other side would drift the wrong way, so that press waits a frame for the game
        // to read the new stick (0 is fine: the game then waits for the stick itself)
        float stickBefore = steer;
        bool pressTooSoon = input.Drift && !driftHeld && stickBefore != 0f && Mathf.Sign(stickBefore) != Mathf.Sign(input.Steer);
        steer = input.Steer;
        accelerate = input.Accelerate;
        brake = 0f; // the model's brake is unfitted: the planner never brakes
        if (input.Drift != driftHeld && !pressTooSoon)
        {
            driftHeld = input.Drift;
            if (driftHeld)
                driftSide = Mathf.Sign(input.Steer);
            driftWhy = "plan";
            DriftButton?.Invoke(driftHeld);
        }
        planBoost = input.Boost;
        return true;
    }

    // Which trials its seat plays with
    void ReadTrials()
    {
        int seat = OrderSync.SeatOf(handler);
        if (seat == trialSeat)
            return;
        trialSeat = seat;
        guards = BotLab.On(BotTrial.Guard, seat);
        picks = BotLab.On(BotTrial.Choice, seat);
        packs = BotLab.On(BotTrial.Modes, seat);
        lineTrial = BotLab.On(BotTrial.Line, seat);
        planner.Hills = hills = BotLab.On(BotTrial.Hills, seat);
        planner.Throttle = BotLab.On(BotTrial.Throttle, seat);
        planner.Drifts = drifts = BotLab.On(BotTrial.Drift, seat);
        intercept = BotLab.On(BotTrial.Intercept, seat);
        golden = BotLab.On(BotTrial.Golden, seat);
    }

    // One plan from the scooter as it is now
    void Plan()
    {
        plannedFrame = Time.frameCount;
        PlanFrame = plannedFrame;
        sincePlan = 0f;
        replanNow = false;
        if (roadCheck == null)
            roadCheck = Road;
        roadSampled = false;
        ReadTrials();

        ScooterTuning tuning = driving.Tuning();
        BotBends bends = BendsFor(tuning);
        ScooterState now = ModelState(tuning);
        List<Vector3> along = OnLastLeg || beyond.Count > 0 ? RunOn() : line;
        planner.Gate = null;
        if (beyond.Count > 0)
        {
            // through the order or the drop-off, not just past it: near enough for its trigger, wherever off the road it is
            planner.Gate = new Vector2(Target.Value.x, Target.Value.z);
            planner.GateReach = Mathf.Clamp(Flat(line[line.Count - 1] - Target.Value) + 1f, 2.5f, 4f);
        }
        // Near its victim the horn is for the hit: the plans aren't offered it
        if (now.BoostLeft <= 0f && now.WheelieLeft <= 0f && SavesHorn(driving.transform.position))
            now.BoostRechargeLeft = Mathf.Max(now.BoostRechargeLeft, BotPlanner.HORIZON + BotPlanner.STEP);
        long started = Stopwatch.GetTimestamp();
        bool found;
        using (PlanMarker.Auto())
            found = planner.Plan(now, tuning, ScooterFit.Default, along, nearest, lateral, bends, RoadForTests ?? roadCheck, Strength, RoadHeight());
        long took = Stopwatch.GetTimestamp() - started;
        PlanTicks += took;
        PlanRoadChecks += planner.RoadChecks;
        Plans++;
        PlannedFrom = now;
        planFound = found;
        if (!found)
            FailedPlans++;
        Stats.Planned(found, took);
        if (found)
        {
            // the drift decisions, for the bench's log: kept or let go (and whether every plan keeping it was ruled out)
            bool keepAlive = false;
            float bestKeep = float.NegativeInfinity;
            int ruled = 0;
            for (int i = 0; i < planner.Candidates; i++)
            {
                bool nan = float.IsNaN(planner.ScoreOf(i));
                if (nan)
                    ruled++;
                if (now.DriftSide != 0 && planner.ShapeOf(i).DriftSide == now.DriftSide && !nan)
                {
                    keepAlive = true;
                    bestKeep = Mathf.Max(bestKeep, planner.ScoreOf(i));
                }
            }
            Stats.Candidates(planner.Candidates, ruled);
            PlanShape chose = planner.Chosen;
            Stats.Decided(now.DriftSide != 0, chose.DriftSide == now.DriftSide, !keepAlive, chose.DriftSide != 0 && chose.DriftAt <= 0f);
            if (now.DriftSide != 0 && chose.DriftSide != now.DriftSide && keepAlive)
                Stats.LetGoBy(planner.Score - bestKeep);
        }
        if (BotPlanDump.On && (now.DriftSide != 0 || driftHeld || (found && planner.Chosen.DriftSide != 0) || Time.time < dumpUntil))
        {
            BotPlanDump.Plan(OrderSync.SeatOf(handler), planner, now, found, lateral, driftHeld, sawDrift, driving.Drifting, Strength);
            if (now.DriftSide != 0 || (found && planner.Chosen.DriftSide != 0 && planner.Chosen.DriftAt <= 0f))
                dumpUntil = Time.time + BotPlanDump.AFTER;
        }
    }

    // Its line carried on straight past its end (the target) for RUN_ON metres, a point every BotLine.SAMPLE: the planner's
    // line on the last leg. Built into one list kept for it
    List<Vector3> RunOn()
    {
        runOn.Clear();
        runOn.AddRange(line);
        for (int i = 1; i < beyond.Count; i++)
            runOn.Add(beyond[i]);
        int n = runOn.Count;
        Vector3 along = n >= 2 ? runOn[n - 1] - runOn[n - 2] : Vector3.zero;
        along.y = 0f;
        if (along.sqrMagnitude < 1e-4f)
            return runOn;
        along.Normalize();
        for (float d = BotLine.SAMPLE; d <= RUN_ON + 0.001f; d += BotLine.SAMPLE)
            runOn.Add(runOn[n - 1] + along * d);
        return runOn;
    }

    // Counts a target passed on the last leg: it came within PASS_NEAR of it and then got PASS_AWAY further off without
    // reaching it (a new target, a pickup or a delivery starts the watch again)
    void WatchPass(Vector3 position, bool last)
    {
        if (Target == null)
            return;
        if ((Target.Value - passTarget).sqrMagnitude > RETARGET * RETARGET)
        {
            passTarget = Target.Value;
            passClosest = float.PositiveInfinity;
            passCounted = false;
        }
        if (!last)
            return;
        float distance = Flat(Target.Value - position);
        passClosest = Mathf.Min(passClosest, distance);
        if (!passCounted && passClosest < PASS_NEAR && distance > passClosest + PASS_AWAY)
        {
            passCounted = true;
            Stats.PassedTarget();
        }
    }

    // The scooter as the model (ScooterModel) sees it: where the ball is and how it moves, the heading, the drift and the boost
    ScooterState ModelState(in ScooterTuning tuning)
    {
        Vector3 at = driving.Sphere != null ? driving.Sphere.transform.position : driving.transform.position;
        Vector3 velocity = Velocity();
        bool drifting = driving.Drifting;
        ScooterState s = new ScooterState
        {
            Position = new Vector2(at.x, at.z),
            Velocity = new Vector2(velocity.x, velocity.z),
            Heading = driving.transform.eulerAngles.y,
            ModelYaw = driving.ModelYaw,
            DriftSide = drifting ? driving.DriftDirection : 0,
            DriftPoints = drifting ? driving.DriftPoints : 0f,
            DriftHeld = driftHeld,
            // pressed and not yet drifting: the game keeps the press until the stick picks a side
            DriftWanted = driftHeld && !drifting && !sawDrift,
        };

        // The horn: its time left while it runs, then the end-wheelie (the model's WheelieLeft outlasts the boost by the
        // wheelie's two tweens), then the recharge. The game's own timer is the recharge's elapsed time
        float wheelieAfter = Mathf.Max(0f, 2f * BallDriving.WHEELIE_TIME - tuning.BoostDuration);
        if (driving.Boosting)
        {
            s.BoostLeft = driving.BoostElapsedTime;
            s.WheelieLeft = s.BoostLeft + wheelieAfter;
            wheelieUntil = Time.time + s.WheelieLeft;
        }
        else if (!driving.BoostReady)
        {
            s.WheelieLeft = Mathf.Max(0f, wheelieUntil - Time.time);
            // not ready yet however the timer reads: at least a step left, so the plan does not count on the horn
            s.BoostRechargeLeft = s.WheelieLeft > 0f ? tuning.BoostRecharge
                : Mathf.Max(BotPlanner.STEP, driving.BoostTimerMaxTime - driving.BoostElapsedTime);
        }
        return s;
    }

    // The height the planner's road checks start from: the ball's
    float RoadHeight()
    {
        return driving.Sphere != null ? driving.Sphere.transform.position.y : driving.transform.position.y;
    }

    // The planner's road check. Where the road runs on to the end, Clear. At an edge (the same NavMesh ray as EdgeAhead):
    // Wall only where something would physically stop the scooter (a building, a fence: a collider within STOP_LOOK past
    // the edge at the ball's height). Every other edge, water by WaterPast's test or not (a bank, a verge, a drop, shallow
    // water), is RoadHit.Water: "an open edge the scooter would leave the road through". Off the road there it has no
    // path and the planner never brakes, so such a plan is ruled out rather than charged like a wall. A start off the
    // NavMesh rules the plan out too: the plan has already left the road, and past the edge the model cannot follow it
    // (through an open edge it is gone; into a wall it would have bounced). A wall it only grazes, the check's end
    // widened past the edge but its points still on the road, stays a cost. (Returning Wall here let a plan run on
    // through an open edge once an earlier check had read it as a wall: Task 6 fix round 1, the shore at -75, 1, -24)
    RoadHit Road(Vector3 from, Vector3 to)
    {
        if (!ScooterAgent(out int agent))
            return RoadHit.Clear;
        NavMeshQueryFilter filter = Filter(agent);
        if (!roadSampled || from != roadFrom)
        {
            roadFrom = from;
            roadSampled = OnRoad(from, out roadStart, filter);
        }
        if (!roadSampled)
        {
            BotPlanner.ExplainLastWater = false;
            return RoadHit.Water;
        }
        if (!NavMesh.Raycast(roadStart.position, to, out NavMeshHit edge, filter))
            return RoadHit.Clear;
        // The edge at the road's own height, or the ground past it is looked for too high or too low on a hill
        if (hills && OnRoad(edge.position, out NavMeshHit level, filter))
            edge.position = new Vector3(edge.position.x, level.position.y, edge.position.z);
        if (WaterPast(edge))
        {
            BotPlanner.ExplainLastWater = true;
            return RoadHit.Water;
        }
        BotPlanner.ExplainLastWater = false;
        if (StopsAt(edge))
            return RoadHit.Wall;
        return drifts ? PastEdge(edge.position, to, filter) : RoadHit.Water;
    }

    // What lies between the road's edge and this spot past it: Verge for dry ground all the way and for VERGE_CLEAR past it,
    // the road no further than VERGE_REACH from its end, with no water to the far side of that. Wall where something stands
    // in the way, else Water
    RoadHit PastEdge(Vector3 edge, Vector3 to, NavMeshQueryFilter filter)
    {
        Vector3 way = new Vector3(to.x - edge.x, 0f, to.z - edge.z);
        float length = way.magnitude;
        if (length > VERGE_LONGEST)
            return RoadHit.Water; // the horn's long check: a boost stays on the road
        way = length > 0.01f ? way / length : Vector3.zero;
        Vector3 end = edge;
        if (!DryAlong(edge, way, length, edge.y - VERGE_DROP, ref end))
            return RoadHit.Water;
        if (Blocked(edge, end))
            return RoadHit.Wall;
        Vector3 far = end;
        if (!NavMesh.SamplePosition(end, out NavMeshHit road, VERGE_REACH, filter) || !DryAlong(end, way, VERGE_CLEAR, edge.y - VERGE_DROP, ref far))
            return RoadHit.Water;
        Vector3 off = new Vector3(end.x - road.position.x, 0f, end.z - road.position.z);
        far = end;
        return off.sqrMagnitude < 0.01f || DryAlong(end, off.normalized, VERGE_SIDE, edge.y - VERGE_DROP, ref far) ? RoadHit.Verge : RoadHit.Water;
    }

    // Whether there is ground all the way along here, none of it below lowest; end is moved to the ground at the far end
    static bool DryAlong(Vector3 from, Vector3 way, float length, float lowest, ref Vector3 end)
    {
        for (float d = VERGE_STEP; d < length; d += VERGE_STEP)
            if (!GroundAt(from + way * d, lowest, ref end))
                return false;
        return GroundAt(from + way * length, lowest, ref end);
    }

    // Whether there is ground to drive on under this spot, near the height of the last found (at, then moved to it) and not
    // below lowest
    static bool GroundAt(Vector3 spot, float lowest, ref Vector3 at)
    {
        const int GROUND = (1 << 0) | (1 << 9) | (1 << 29);
        if (!Physics.Raycast(new Vector3(spot.x, at.y + DROP_ABOVE, spot.z), Vector3.down, out RaycastHit ground, DROP_ABOVE + DROP_DEPTH, GROUND, QueryTriggerInteraction.Ignore)
            || ground.point.y < lowest)
            return false;
        at = ground.point;
        return true;
    }

    // Whether something that stays put stands between two spots on a verge, just above the ball's middle (clear of the ground)
    static bool Blocked(Vector3 from, Vector3 to)
    {
        const int SOLID = (1 << 0) | (1 << 9) | (1 << 29);
        Vector3 start = from + Vector3.up * (STOP_HEIGHT + VERGE_ROOM), way = to - from;
        float length = way.magnitude;
        if (length < 0.01f)
            return false;
        int hits = Physics.SphereCastNonAlloc(start, VERGE_ROOM, way / length, stopHits, length, SOLID, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits; i++)
            if (stopHits[i].rigidbody == null)
                return true;
        return false;
    }

    // The road at this point, within EDGE_SNAP. On a hill (the trial) it may be further above or below than that
    bool OnRoad(Vector3 point, out NavMeshHit road, NavMeshQueryFilter filter)
    {
        return NavMesh.SamplePosition(point, out road, EDGE_SNAP, filter)
            || (hills && (NavMesh.SamplePosition(point + Vector3.down * HILL_SNAP, out road, EDGE_SNAP, filter)
                || NavMesh.SamplePosition(point + Vector3.up * HILL_SNAP, out road, EDGE_SNAP, filter)));
    }

    static readonly RaycastHit[] stopHits = new RaycastHit[STOP_HITS];

    /// <summary>Whether something that stays put would stop the scooter at this road edge: a collider on the ground layers
    /// just past it, at the ball's height, with no Rigidbody (a scooter's ball, a can, anything that moves or can be
    /// knocked away is not a wall: judged by it, an open bank would read as a wall because a rival stood beside it).
    /// Triggers are ignored. Tests read it to tell a wall from an open edge</summary>
    internal static bool StopsAt(NavMeshHit edge)
    {
        const int SOLID = (1 << 0) | (1 << 9) | (1 << 29);
        Vector3 outward = new Vector3(-edge.normal.x, 0f, -edge.normal.z);
        if (outward.sqrMagnitude < 1e-4f)
            return true; // no way across to look along: left a wall, as before
        outward.Normalize();
        Vector3 start = edge.position - outward * STOP_INSIDE + Vector3.up * STOP_HEIGHT;
        int hits = Physics.RaycastNonAlloc(start, outward, stopHits, STOP_LOOK + STOP_INSIDE, SOLID, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits; i++)
            if (stopHits[i].rigidbody == null)
                return true;
        return false;
    }

    // The bend speed table for this tuning, built when none kept fits
    static BotBends BendsFor(in ScooterTuning tuning)
    {
        for (int i = 0; i < BEND_TABLES; i++)
            if (bendTables[i] != null && bendTables[i].Matches(tuning))
                return bendTables[i];
        BotBends made = new BotBends(tuning, ScooterFit.Default);
        Debug.Log("Bots: bend speed table rebuilt for a new tuning (" + made.StepsUsed + " model steps)");
        bendTables[nextBendTable] = made;
        nextBendTable = (nextBendTable + 1) % BEND_TABLES;
        return made;
    }

    /// <summary>-botplanner's value: 0 turns the planner off, anything else on; the fallback without it</summary>
    internal static bool? PlannerSwitch(string[] args)
    {
        string value = SwitchValue(args, PLANNER_SWITCH);
        if (value == null || !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int on))
            return null;
        return on != 0;
    }

    /// <summary>-botstrength's value, clamped to 0..1 (read the same on any language setting); the fallback without it</summary>
    internal static float StrengthSwitch(string[] args, float fallback)
    {
        string value = SwitchValue(args, STRENGTH_SWITCH);
        if (value == null || !float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float strength))
            return fallback;
        return Mathf.Clamp01(strength);
    }

    // The word after a switch on the command line, else null
    static string SwitchValue(string[] args, string name)
    {
        if (args == null)
            return null;
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        return null;
    }

    // Holds the drift button through a sharp bend on its line and lets go on the exit, for the drift boost. It starts only
    // when already steering the bend's way (the game sets the drift's side as it starts), and lets go if it swings past its aim
    // An edge or a jump ahead, or off its line, it lets go of a held drift at once: the edge code brakes and turns away
    void Drift(bool may, float speed, float bearing, float dt)
    {
        float bend = 0f, bendDistance = float.PositiveInfinity;
        if (may)
            BendAhead(out bend, out bendDistance);
        driftFor = driftHeld ? driftFor + dt : 0f;
        bool hold = BotBrain.DriftHold(driftHeld, speed, bend, bendDistance, bearing, driving.Boosting, stuck.Reversing, driving.Grounded, driftFor, !may);
        if (hold && !driftHeld && (!may || Mathf.Abs(steer) < 0.05f || Mathf.Sign(steer) != Mathf.Sign(bend)))
            hold = false;
        // A drift swings wide: none beside the water (bench, 2026-12-01: drifts from 11 m/s on the river road ended in it)
        if (hold && !driftHeld && WaterNear())
            hold = false;
        if (hold && driftHeld && Mathf.Abs(bearing) >= BotBrain.DRIFT_KEEP && Mathf.Sign(bearing) != driftSide)
            hold = false;
        if (hold == driftHeld)
            return;
        driftHeld = hold;
        if (hold)
            driftSide = Mathf.Sign(bend);
        driftWhy = "block";
        DriftButton?.Invoke(hold);
    }

    // Whether the road the way it faces ends in water within reach (metres): the bench's boosted falls ran into the river
    bool WaterAhead(Vector3 position, float reach)
    {
        if (!ScooterAgent(out int agent))
            return false;
        NavMeshQueryFilter filter = Filter(agent);
        Vector3 facing = driving.transform.forward;
        facing.y = 0f;
        return facing.sqrMagnitude > 1e-4f && NavMesh.SamplePosition(position, out NavMeshHit here, EDGE_SNAP, filter)
            && NavMesh.Raycast(here.position, here.position + facing.normalized * reach, out NavMeshHit edge, filter) && WaterPast(edge);
    }

    // Whether the road ends in water within DRIFT_WATER_CLEAR ahead or to either side of the way it's going
    bool WaterNear()
    {
        if (!ScooterAgent(out int agent))
            return false;
        NavMeshQueryFilter filter = Filter(agent);
        Vector3 position = driving.transform.position;
        if (!NavMesh.SamplePosition(position, out NavMeshHit here, EDGE_SNAP, filter))
            return false;
        Vector3 way = Velocity();
        way.y = 0f;
        if (way.sqrMagnitude < 1f)
            way = driving.transform.forward;
        way.y = 0f;
        if (way.sqrMagnitude < 1e-4f)
            return false;
        way.Normalize();
        foreach (float turn in DRIFT_WATER_TURNS)
        {
            Vector3 to = here.position + Quaternion.Euler(0f, turn, 0f) * way * DRIFT_WATER_CLEAR;
            if (NavMesh.Raycast(here.position, to, out NavMeshHit edge, filter) && WaterPast(edge))
                return true;
        }
        return false;
    }

    void ReleaseDrift()
    {
        if (!driftHeld)
            return;
        driftHeld = false;
        driftWhy = "release";
        DriftButton?.Invoke(false);
    }

    // The sharpest bend on its line starting within BotBrain.DRIFT_NEAR metres: its heading change (degrees, positive
    // right) across DRIFT_SPAN metres of line, and how far ahead it starts
    void BendAhead(out float turn, out float distance)
    {
        turn = 0f;
        distance = float.PositiveInfinity;
        if (nearest < 0 || line.Count < 3)
            return;
        for (float d = 0f; d <= BotBrain.DRIFT_NEAR; d += BotLine.SAMPLE)
        {
            Vector3 headIn = BotLine.LookAhead(line, nearest, d + BotLine.SAMPLE) - BotLine.LookAhead(line, nearest, d);
            Vector3 headOut = BotLine.LookAhead(line, nearest, d + DRIFT_SPAN + BotLine.SAMPLE) - BotLine.LookAhead(line, nearest, d + DRIFT_SPAN);
            float t = BotBrain.Bearing(headIn, headOut);
            if (Mathf.Abs(t) > Mathf.Abs(turn))
            {
                turn = t;
                distance = d;
            }
        }
    }

    Vector3 jumpLanding;
    bool hasJump;
    float nextJumpLook;

    // In the golden round, whether its path stops at a lip near here with road again across a gap: then where to land.
    // Looked for along the path's last stretch, then towards the target. Never in the main round: the city's river has
    // road across it too, and no ramp
    bool JumpAhead(Vector3 position, out Vector3 landing)
    {
        landing = position;
        GameManager game = GameManager.Instance;
        if (game == null || game.MainState != GameState.FinalPackage || Target == null || path == null || corners.Count == 0
            || path.status != NavMeshPathStatus.PathPartial || !ScooterAgent(out int agent))
            return false;
        Vector3 lip = corners[corners.Count - 1];
        if (Flat(lip - position) > JUMP_LOOK)
            return false;
        if (Time.time < nextJumpLook)
        {
            landing = jumpLanding;
            return hasJump;
        }
        nextJumpLook = Time.time + REPATH_EVERY;
        hasJump = false;
        Vector3 before = corners.Count >= 2 ? corners[corners.Count - 2] : position;
        NavMeshQueryFilter filter = Filter(agent);
        foreach (Vector3 way in new[] { lip - before, Target.Value - lip })
        {
            Vector3 dir = new Vector3(way.x, 0f, way.z);
            if (dir.sqrMagnitude < 1f)
                continue;
            dir.Normalize();
            for (float d = JUMP_MIN; d <= JUMP_MAX && !hasJump; d += JUMP_STEP)
            {
                // Road there, not above the lip, and not joined to it by road: across a gap
                if (NavMesh.SamplePosition(lip + dir * d, out NavMeshHit across, JUMP_STEP, filter)
                    && across.position.y <= lip.y + JUMP_RISE && Flat(across.position - lip) >= JUMP_MIN - 1f
                    && NavMesh.Raycast(lip, across.position, out NavMeshHit _, filter))
                {
                    jumpLanding = across.position;
                    hasJump = true;
                }
            }
            if (hasJump)
                break;
        }
        landing = jumpLanding;
        return hasJump;
    }

    Vector3 Velocity()
    {
        if (ballBody == null && driving.Sphere != null)
            ballBody = driving.Sphere.GetComponent<Rigidbody>();
        return ballBody != null ? ballBody.velocity : Vector3.zero;
    }

    NavMeshQueryFilter Filter(int agent) => new NavMeshQueryFilter { agentTypeID = agent, areaMask = NavMesh.AllAreas };

    // The nearest road when it's off the NavMesh, within reach of a thrown scooter. False on the road, or with none near
    bool ToRoad(Vector3 position, out Vector3 road)
    {
        road = position;
        if (!ScooterAgent(out int agent) || !NavMesh.SamplePosition(position, out NavMeshHit near, ROAD_REACH, Filter(agent)))
            return false;
        road = near.position;
        return near.distance > EDGE_SNAP; // on the road already: it keeps its aim
    }

    // Whether where it's going soon leaves the NavMesh: then a point back in from the edge, on its way to what it aims at.
    // Water is watched for from far off, and at any speed (bench, 2026-12-01: most falls were bots crawling off the river
    // bank at 6 to 12 m/s); a wall only costs a bump, so it keeps its speed until close, and below EDGE_MIN_SPEED ignores it
    bool EdgeAhead(Vector3 position, Vector3 velocity, float speed, out Vector3 away, out bool water)
    {
        away = position;
        water = false;
        if (!ScooterAgent(out int agent))
            return false;
        NavMeshQueryFilter filter = Filter(agent);
        if (!NavMesh.SamplePosition(position, out NavMeshHit here, EDGE_SNAP, filter))
            return false;

        // The way it's moving, or facing when it barely is
        Vector3 heading = speed >= 1f ? new Vector3(velocity.x, 0f, velocity.z) / speed : driving.transform.forward;
        heading.y = 0f;
        if (heading.sqrMagnitude < 1e-4f)
            return false;
        Vector3 ahead = here.position + heading.normalized * Mathf.Max(speed * WATER_LOOK, WATER_LEAST_LOOK);
        if (!NavMesh.Raycast(here.position, ahead, out NavMeshHit edge, filter))
            return false;
        water = WaterPast(edge);
        if (!water && (speed < EDGE_MIN_SPEED || edge.distance > speed * WALL_LOOK))
            return false;

        // Already steering clear of it: the path handles this
        Vector3 toAim = Aim - position;
        toAim.y = 0f;
        if (Vector3.Dot(toAim, edge.normal) > 0f && Vector3.Dot(toAim.normalized, new Vector3(velocity.x, 0f, velocity.z).normalized) < 0.7f)
            return false;

        // Along the edge towards the aim, and in from it
        Vector3 along = Vector3.Cross(edge.normal, Vector3.up);
        if (Vector3.Dot(along, toAim) < 0f)
            along = -along;
        away = edge.position + edge.normal * EDGE_BACK_IN + along * EDGE_BACK_IN;
        return true;
    }

    // Whether the road's edge here gives on to water or a drop: no ground to drive on just past it, by the scooter's own
    // idea of ground (BallDriving.GroundCheck). A wall stands on ground, so it isn't one
    internal static bool WaterPast(NavMeshHit edge)
    {
        return NoGround(edge.position - edge.normal * DROP_NEAR) || NoGround(edge.position - edge.normal * DROP_FAR);
    }

    static bool NoGround(Vector3 spot)
    {
        const int GROUND = (1 << 0) | (1 << 9) | (1 << 29);
        return !Physics.Raycast(spot + Vector3.up * DROP_ABOVE, Vector3.down, out RaycastHit _, DROP_ABOVE + DROP_DEPTH, GROUND, QueryTriggerInteraction.Ignore);
    }

    // How fast it should go for its target: flat out, unless the road ends just past it (an order on a river bank), where
    // it comes in slowly enough to stop rather than sailing over it into the water
    float TargetLimit(Vector3 position)
    {
        if (Target == null || !ScooterAgent(out int agent))
            return float.PositiveInfinity;
        Vector3 toTarget = Target.Value - position;
        toTarget.y = 0f;
        float distance = toTarget.magnitude;
        if (distance < 0.5f)
            return float.PositiveInfinity;
        NavMeshQueryFilter filter = Filter(agent);
        if (!NavMesh.SamplePosition(Target.Value, out NavMeshHit at, SNAP, filter))
            return float.PositiveInfinity;
        Vector3 past = at.position + toTarget / distance * OVERRUN;
        return NavMesh.Raycast(at.position, past, out NavMeshHit _, filter) ? BotBrain.SpeedFor(distance, TARGET_TURN) : float.PositiveInfinity;
    }

    // It fell going for something: that's out of bounds for a while, or it tries the same way again and again
    void OnFell(int seat)
    {
        if (handler != null && seat == OrderSync.SeatOf(handler))
        {
            GiveUp();
            Upset();
            sincePath = REPATH_EVERY;
        }
    }

    // What it went for can't be got at from here, for now
    void GiveUp()
    {
        if (chosen is Order order)
        {
            if (order.Value != Constants.OrderValue.Golden)
                barredOrders[order] = Time.time + ORDER_BARRED;
        }
        else if (victimSeat >= 0)
            chase.Bar(victimSeat);
        Forget();
    }

    bool Barred(Order order) => barredOrders.TryGetValue(order, out float until) && Time.time < until;

    // How far it can run straight on from here: along its line until that bends more than gently (or to the aim, off the
    // line), and never beyond where the NavMesh ends the way it's facing
    float StraightAhead(Vector3 position, Vector3 toAim, bool alongLine)
    {
        float straight = alongLine ? LineStraight() : new Vector2(toAim.x, toAim.z).magnitude;
        if (!ScooterAgent(out int agent))
            return straight;
        NavMeshQueryFilter filter = Filter(agent);
        if (!NavMesh.SamplePosition(position, out NavMeshHit here, EDGE_SNAP, filter))
            return 0f;
        Vector3 facing = driving.transform.forward;
        facing.y = 0f;
        Vector3 boostEnd = here.position + facing.normalized * BotBrain.BOOST_DISTANCE;
        if (NavMesh.Raycast(here.position, boostEnd, out NavMeshHit edge, filter))
            straight = Mathf.Min(straight, Vector3.Distance(here.position, edge.position));
        return straight;
    }

    // How far its line runs on from the nearest point before it has turned more than BotBrain.GENTLE_TURN degrees
    float LineStraight()
    {
        Vector3 heading = Vector3.zero;
        float run = 0f;
        for (int i = Mathf.Max(nearest, 0); i < line.Count - 1 && run < BotLine.BRAKE_SPAN; i++)
        {
            Vector3 segment = line[i + 1] - line[i];
            segment.y = 0f;
            if (segment.sqrMagnitude < 1e-6f)
                continue;
            if (heading == Vector3.zero)
                heading = segment;
            else if (Vector3.Angle(heading, segment) > BotBrain.GENTLE_TURN)
                break;
            run += segment.magnitude;
        }
        return run;
    }

    // While the people are in the tutorial: in their own area, with orders that aren't a bot's to take
    static bool WarmingUp()
    {
        GameManager game = GameManager.Instance;
        return game != null && WarmingUp(game.MainState, Time.time, PlayerInstantiate.DrivingFrom);
    }

    /// <summary>
    /// Whether a bot warms up: it laps the city while the people do the tutorial, once the 3, 2, 1 is over. They stood
    /// where they started until everyone finished it, and looked broken (playtest, 2026-12-16). Not a round: no orders, no
    /// steals, and nothing recorded (InRound)
    /// </summary>
    internal static bool WarmingUp(GameState state, float now, float drivingFrom)
    {
        return state == GameState.Tutorial && now >= drivingFrom;
    }

    /// <summary>A warm-up leg is at least this long (metres), and done this near its end</summary>
    internal const float WARM_UP_LEG = 60f, WARM_UP_NEAR = 15f;

    /// <summary>A warm-up leg not driven by then (seconds) is dropped for another: its end can't be reached</summary>
    const float WARM_UP_GIVE_UP = 20f;

    Vector3? warmUp;
    float warmUpFrom;

    // From respawn point to respawn point round the city, picked at random. It chases nobody and holds nothing
    Vector3? WarmUpTarget(Vector3 position)
    {
        Forget();
        RespawnPoint[] points = RespawnManager.Instance != null ? RespawnManager.Instance.Points : null;
        if (points == null || points.Length == 0)
            return null;
        if (warmUp == null || Flat(warmUp.Value - position) < WARM_UP_NEAR || Time.time > warmUpFrom + WARM_UP_GIVE_UP)
        {
            int from = UnityEngine.Random.Range(0, points.Length);
            for (int i = 0; i < points.Length; i++)
            {
                RespawnPoint point = points[(from + i) % points.Length];
                if (point == null || Flat(point.PlayerSpawn - position) < WARM_UP_LEG)
                    continue;
                warmUp = point.PlayerSpawn;
                warmUpFrom = Time.time;
                break;
            }
        }
        return warmUp;
    }

    static bool InRound()
    {
        GameManager game = GameManager.Instance;
        return game != null && InRound(game.MainState, Time.time, PlayerInstantiate.DrivingFrom);
    }

    /// <summary>
    /// Whether a bot drives: in the round's states, and once the players' 3, 2, 1 has handed them their controls (the
    /// golden round's start). Bots set off before it ended (playtest, 2026-10-31)
    /// </summary>
    internal static bool InRound(GameState state, float now, float drivingFrom)
    {
        return (state == GameState.Begin || state == GameState.MainLoop || state == GameState.FinalPackage) && now >= drivingFrom;
    }

    void ReleaseBoost(float dt)
    {
        if (boostHeld < 0f)
            return;
        boostHeld += dt;
        if (boostHeld >= BOOST_HOLD)
        {
            boostHeld = -1f;
            BoostButton?.Invoke(false);
        }
    }

    // The Line trial's path and line: kept while the target is the same and the scooter still follows it, so it does not
    // weave between lines made twice a second; a new target that is the goal it carried on towards takes over that stretch
    void KeepLine(Vector3 position, Vector3 velocity, Vector3 target)
    {
        bool moved = (target - pathTarget).sqrMagnitude > RETARGET * RETARGET;
        bool atEnd = keptLine && nearest >= line.Count - 1;
        if (!moved && sincePath < (atEnd ? PASSED_REPATH : REPATH_EVERY))
            return;
        sincePath = 0f;
        if (!ScooterAgent(out int agent))
        {
            FindPath(position, target);
            pathTarget = target;
            return;
        }
        NavMeshQueryFilter filter = Filter(agent);
        if (!moved && keptLine && route.Complete && !stuck.Reversing && !backing && BotLine.StillGood(line, nearest, position, velocity))
        {
            // The line serves: only where it goes on to may have changed
            Vector3? next = Flat(target - position) < NEXT_GOAL_WITHIN ? NextGoal(target) : null;
            if (next != null ? nextGoal == null || (next.Value - nextGoal.Value).sqrMagnitude > RETARGET * RETARGET : nextGoal != null)
                CarryOn(next, filter);
            return;
        }

        bool takeOver = moved && nextGoal != null && beyond.Count > 1 && (target - nextGoal.Value).sqrMagnitude <= RETARGET * RETARGET
            && BotLine.StillGood(beyond, BotLine.Nearest(beyond, position, 0), position, velocity);
        pathTarget = target;
        if (takeOver)
            (route, onward) = (onward, route);
        else if (!NavMesh.SamplePosition(position, out NavMeshHit start, ROAD_REACH, filter)
            || (!NavMesh.SamplePosition(target, out NavMeshHit end, SNAP, filter) && !NavMesh.SamplePosition(target, out end, ROAD_REACH, filter))
            || !route.Find(start.position, velocity, end.position, filter) || !route.Complete)
        {
            // No way there, or only part of one (a jump, an order over water): as before
            FindPath(position, target);
            return;
        }
        path = route.Path;
        corners.Clear();
        corners.AddRange(route.Corners);
        nearest = 0;
        offLine = false;
        keptLine = true;
        CarryOn(Flat(target - position) < NEXT_GOAL_WITHIN ? NextGoal(target) : null, filter);
    }

    // Makes the line through the route's corners and, with a next goal, on through the target towards it
    void CarryOn(Vector3? next, NavMeshQueryFilter filter)
    {
        nextGoal = next;
        onward.Clear();
        beyond.Clear();
        int n = corners.Count;
        if (next != null && n >= 2 && NavMesh.SamplePosition(next.Value, out NavMeshHit goal, SNAP, filter))
        {
            Vector3 arriving = corners[n - 1] - corners[n - 2];
            arriving.y = 0f;
            onward.Find(corners[n - 1], arriving.normalized * ARRIVES_AT, goal.position, filter);
        }
        allCorners.Clear();
        allCorners.AddRange(corners);
        bool on = onward.Complete && onward.Corners.Count >= 2;
        if (on)
            for (int i = 1; i < onward.Corners.Count; i++)
                allCorners.Add(onward.Corners[i]);
        // Its bends opened up over the road's width, if that stays on the road; else smoothed (BuildLine), else straight
        // between the corners
        int through = on ? n - 1 : -1;
        Func<Vector3, Vector3, bool> clear = (a, b) => !NavMesh.Raycast(a, b, out NavMeshHit _, filter);
        Vector3 way = nearest == 0 ? Velocity() : Vector3.zero;
        BotLine.Straight(allCorners, allLine, cornerAt);
        BotLine.Ease(allLine, way.magnitude >= BotRoute.MOVING ? way : Vector3.zero, on ? cornerAt[through] : -1,
            (a, b) => NavMesh.Raycast(a, b, out NavMeshHit edge, filter) ? edge.distance : Flat(b - a));
        lineSmooth = BotLine.OnRoad(allLine, clear);
        if (!lineSmooth)
        {
            BotLine.Build(allCorners, allLine, through, cornerAt);
            lineSmooth = BotLine.OnRoad(allLine, clear);
        }
        if (!lineSmooth)
            BotLine.Straight(allCorners, allLine, cornerAt);
        int end = cornerAt[n - 1];
        line.Clear();
        for (int i = 0; i <= end; i++)
            line.Add(allLine[i]);
        if (on)
            for (int i = end; i < allLine.Count; i++)
                beyond.Add(allLine[i]);
        // its points may be spaced a little differently from the line it had: looked for either side
        nearest = BotLine.Nearest(line, driving.transform.position, Mathf.Max(0, nearest - 15));
    }

    // The corner after the point of a kept line it is nearest
    int CornerAhead(Vector3 position)
    {
        nearest = BotLine.Nearest(line, position, nearest);
        int i = Mathf.Min(1, corners.Count - 1);
        while (i < corners.Count - 1 && cornerAt[i] <= nearest)
            i++;
        return i;
    }

    // Where it will most likely go once it has what is at this target: with a package picked up, its drop-off (the dearer
    // one's of two); with one dropped off, the other's, or the free order it would choose from there. Null with none
    Vector3? NextGoal(Vector3 target)
    {
        if (handler == null)
            return null;
        Order held = HeldFirst(target);
        if (chosen is Order order)
        {
            Order first = held != null && held.Worth >= order.Worth ? held : order;
            return first.DropoffPoint != null ? first.DropoffPoint.position : (Vector3?)null;
        }
        if (held == null)
            return null;
        Order other = handler.order1 == held ? handler.order2 : handler.order1;
        if (other != null)
            return other.DropoffPoint != null ? other.DropoffPoint.position : (Vector3?)null;
        BotSituation empty = situation;
        empty.Held = 0;
        Vector3? best = null;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < options.Count; i++)
        {
            if (options[i].Kind != BotOptionKind.Order || targets[i] == null || !FreeToTake((Order)targets[i]))
                continue;
            BotOption option = options[i];
            Vector3 spot = targets[i].transform.position;
            option.Distance = Flat(spot - target);
            float score = BotTactics.Score(empty, option);
            if (nextGoal != null && score > 0f && (spot - nextGoal.Value).sqrMagnitude < 1f)
                score *= BotTactics.STICKY;
            if (score > bestScore)
            {
                bestScore = score;
                best = spot;
            }
        }
        return best;
    }

    // Forgets a kept line and where it carried on to
    void DropLine()
    {
        keptLine = false;
        nextGoal = null;
        beyond.Clear();
    }

    // A path on the Scooter NavMesh from here to the target, into corners (left empty without one)
    void FindPath(Vector3 from, Vector3 to)
    {
        DropLine();
        corners.Clear();
        line.Clear();
        nearest = -1;
        corner = 1;
        routeJump = null;
        if (!ScooterAgent(out int agent))
            return;
        NavMeshQueryFilter filter = new NavMeshQueryFilter { agentTypeID = agent, areaMask = NavMesh.AllAreas };
        // Near it first; a target further off the road (a door set back, an order on a verge) still gets the nearest road to it
        if (!NavMesh.SamplePosition(from, out NavMeshHit start, ROAD_REACH, filter)
            || (!NavMesh.SamplePosition(to, out NavMeshHit end, SNAP, filter) && !NavMesh.SamplePosition(to, out end, ROAD_REACH, filter)))
            return;
        if (path == null)
            path = new NavMeshPath();
        // A partial path still gets it closer (a target across water, or off the mesh)
        if (!NavMesh.CalculatePath(start.position, end.position, filter, path) || path.status == NavMeshPathStatus.PathInvalid)
            return;
        if (golden && GoldenRound() && (JumpRoute(BotGoldenTactics.FirstJump, start.position, end.position, filter, path.status == NavMeshPathStatus.PathPartial)
            || JumpRoute(BotGoldenTactics.SecondJump, start.position, end.position, filter, TakesSecond(from, to))))
            return;
        int count = path.GetCornersNonAlloc(cornerBuffer);
        for (int i = 0; i < count; i++)
            corners.Add(cornerBuffer[i]);
        BuildLine(filter);
    }

    // A path over a jump: to its run-up and lip, straight across, and on from the landing. False when either leg isn't there
    bool JumpRoute(in BotJump jump, Vector3 from, Vector3 to, NavMeshQueryFilter filter, bool wanted)
    {
        if (!wanted)
            return false;
        if (legs[0] == null)
        {
            legs[0] = new NavMeshPath();
            legs[1] = new NavMeshPath();
        }
        // Straight up the ramp: the second one isn't on the NavMesh
        bool onIt = jump.OnRunUp(from, jump.Lip - jump.RunUp);
        if ((!onIt && !Leg(legs[0], from, jump.RunUp, filter)) || !Leg(legs[1], jump.Landing, to, filter))
            return false;

        int count = 0;
        if (onIt)
            corners.Add(from);
        else
            count = legs[0].GetCornersNonAlloc(cornerBuffer);
        for (int i = 0; i < count; i++)
            corners.Add(cornerBuffer[i]);
        corners.Add(jump.Lip);
        BuildLine(filter);
        firstLeg.Clear();
        firstLeg.AddRange(line);
        Vector3 lip = line[line.Count - 1];

        corners.Clear();
        count = legs[1].GetCornersNonAlloc(cornerBuffer);
        for (int i = 0; i < count; i++)
            corners.Add(cornerBuffer[i]);
        BuildLine(filter);
        int steps = Mathf.Max(1, Mathf.CeilToInt(Flat(line[0] - lip) / BotLine.SAMPLE));
        for (int step = 1; step < steps; step++)
            firstLeg.Add(Vector3.Lerp(lip, line[0], (float)step / steps));
        line.InsertRange(0, firstLeg);
        // its corners: the lip, then the second leg's, so the last one is still the target
        corners.Insert(0, lip);
        corners.Insert(0, from);
        (path, legs[1]) = (legs[1], path);
        routeJump = jump;
        return true;
    }

    static bool Leg(NavMeshPath leg, Vector3 from, Vector3 to, NavMeshQueryFilter filter)
    {
        return NavMesh.SamplePosition(from, out NavMeshHit a, SNAP, filter) && NavMesh.SamplePosition(to, out NavMeshHit b, SNAP, filter)
            && NavMesh.CalculatePath(a.position, b.position, filter, leg) && leg.status == NavMeshPathStatus.PathComplete;
    }

    // The second jump has a way round: it's taken with a horn ready, or fast enough without, by a driver short of it
    // going somewhere past it
    bool TakesSecond(Vector3 from, Vector3 to)
    {
        BotCourse way = Course(from);
        BotJump jump = BotGoldenTactics.SecondJump;
        if (way == null || way.Arc(to) < way.Arc(jump.Landing) || way.Arc(from) > way.Arc(jump.Lip))
            return false;
        Vector3 velocity = Velocity();
        return driving.BoostReady || driving.Boosting || new Vector2(velocity.x, velocity.z).magnitude >= SECOND_JUMP_SPEED;
    }

    // Whether it's on the run-up of the jump its path takes, or in the air off it: then flat out at the landing
    bool OnRouteJump(Vector3 position, out Vector3 landing)
    {
        landing = position;
        if (routeJump == null)
            return false;
        landing = routeJump.Value.Landing;
        if (routeJump.Value.OnRunUp(position, driving.transform.forward))
        {
            jumpUntil = Time.time + FLIGHT;
            return true;
        }
        return !driving.Grounded && Time.time < jumpUntil;
    }

    // The racing line through the path's corners (BotLine), unless that leaves the road somewhere (a narrow bridge, a
    // bend beside the water): then the corners themselves, which the NavMesh keeps on it, at the same spacing
    void BuildLine(NavMeshQueryFilter filter)
    {
        BotLine.Build(corners, line);
        lineSmooth = BotLine.OnRoad(line, (a, b) => !NavMesh.Raycast(a, b, out NavMeshHit _, filter));
        if (!lineSmooth)
        {
            line.Clear();
            line.Add(corners[0]);
            for (int i = 1; i < corners.Count; i++)
            {
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(corners[i - 1], corners[i]) / BotLine.SAMPLE));
                for (int step = 1; step <= steps; step++)
                    line.Add(Vector3.Lerp(corners[i - 1], corners[i], (float)step / steps));
            }
        }
        nearest = 0;
        offLine = false;
    }

    internal static bool ScooterAgent(out int id)
    {
        if (!agentLooked)
        {
            agentLooked = true;
            for (int i = 0; i < NavMesh.GetSettingsCount() && !hasAgent; i++)
            {
                agentType = NavMesh.GetSettingsByIndex(i).agentTypeID;
                hasAgent = NavMesh.GetSettingsNameFromID(agentType) == AGENT;
            }
            if (!hasAgent)
                Debug.LogWarning("Bots: no NavMesh agent type called " + AGENT + ", so bots drive straight at their targets");
        }
        id = agentType;
        return hasAgent;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        for (int i = 1; i < corners.Count; i++)
            Gizmos.DrawLine(corners[i - 1], corners[i]);
        Gizmos.color = lineSmooth ? Color.green : Color.yellow;
        for (int i = 1; i < line.Count; i++)
            Gizmos.DrawLine(line[i - 1], line[i]);
    }

    // What it goes for, chosen afresh every REPATH_EVERY and at once when that's gone (taken, delivered, dropped) or a
    // chase runs out: a free order, a victim's scooter, else where its best held order goes
    Vector3? PickTarget(Vector3 position, float dt)
    {
        if (WarmingUp())
            return WarmUpTarget(position);
        roaming = false;
        if (warmUp != null)
        {
            warmUp = null;
            Stats = new BotStats(); // the round's own figures
        }

        // Kings Crown, Infection, Hot Potato: no orders, the mode's own goal (BotModeTactics)
        if (ModeMatch.Current != null)
        {
            // Choose never runs here: its skill is read on the same beat
            sinceChoice += dt;
            if (sinceChoice >= REPATH_EVERY)
            {
                sinceChoice = 0f;
                Skill = SkillNow();
            }
            return ModeTarget(position, dt);
        }

        if (golden && GoldenRound() && Course(position) != null)
            return GoldenTarget(position, dt);

        chase.Advance(dt);
        sinceChoice += dt;
        // ReferenceEquals: a destroyed order or player is gone too (Unity's == calls it null)
        if (sinceChoice >= REPATH_EVERY || (!ReferenceEquals(chosen, null) && !StillThere(chosen)))
            Choose(position);
        if (chase.Tick(victimSeat, chaseLimit, dt))
            Choose(position); // the victim is barred for a while now

        if (chosen is Order order)
            return order.transform.position;
        if (victimBall != null)
            return intercept ? MeetVictim(position, dt) : victimBall.position;
        Order held = HeldFirst(position);
        if (held != null && held.DropoffPoint != null)
            return held.DropoffPoint.position;
        roaming = true;
        return Roam(position);
    }

    // Where it meets its victim: on the way the victim is expected to go, as soon as it can be there too (BotIntercept)
    Vector3 MeetVictim(Vector3 position, float dt)
    {
        sinceVictimLook += dt;
        if (victimBall != lookedAt || sinceVictimLook >= LOOK_EVERY)
        {
            if (victimBall != lookedAt)
            {
                strikeSeen = 0f;
                strikePending = false;
                strikeError = AimError();
                BallDriving ball = victimBall.GetComponent<BallDriving>();
                victimBody = ball != null && ball.Sphere != null ? ball.Sphere.GetComponent<Rigidbody>() : null;
            }
            sinceVictimLook = 0f;
            lookedAt = victimBall;
            LookAtVictim(position);
        }
        return meetAt;
    }

    void LookAtVictim(Vector3 position)
    {
        Vector3 at = victimBall.position;
        Vector3 velocity = VictimVelocity(at);
        victimSpeed = velocity.magnitude;
        VictimWay(at, velocity);
        Vector3 mine = Velocity();
        meetIn = BotIntercept.MeetTime(position, new Vector2(mine.x, mine.z).magnitude, victimRoute, victimSpeed,
            golden && GoldenRound() ? GOLDEN_LEAD : BotIntercept.LONGEST);
        meetAt = BotIntercept.Along(victimRoute, victimSpeed * meetIn, out int _);
    }

    // The way its victim is expected to go: to where its package goes, else straight on as far as the road does
    void VictimWay(Vector3 at, Vector3 velocity)
    {
        victimRoute.Clear();
        victimRoute.Add(at);
        if (golden && GoldenRound() && course != null)
        {
            course.Rest(course.Arc(at) + 6f, victimRoute);
            return;
        }
        if (!ScooterAgent(out int agent))
        {
            victimRoute.Add(at + velocity * BotIntercept.LONGEST);
            return;
        }
        NavMeshQueryFilter filter = Filter(agent);
        Order carried = Victim != null ? Victim.GetBestOrder() : null;
        if (!NavMesh.SamplePosition(at, out NavMeshHit from, SNAP, filter))
            return;
        if (carried != null && carried.DropoffPoint != null && NavMesh.SamplePosition(carried.DropoffPoint.position, out NavMeshHit to, ROAD_REACH, filter))
        {
            if (victimPath == null)
                victimPath = new NavMeshPath();
            if (NavMesh.CalculatePath(from.position, to.position, filter, victimPath))
            {
                int count = victimPath.GetCornersNonAlloc(cornerBuffer);
                for (int i = 1; i < count; i++)
                    victimRoute.Add(cornerBuffer[i]);
                if (count > 1 && !BotIntercept.OffRoute(velocity, BotIntercept.Along(victimRoute, 8f, out int _) - at))
                    return;
            }
        }
        victimRoute.Clear();
        victimRoute.Add(at);
        if (velocity.magnitude <= BotIntercept.STANDING)
            return;
        Vector3 ahead = from.position + velocity * BotIntercept.LONGEST;
        victimRoute.Add(NavMesh.Raycast(from.position, ahead, out NavMeshHit edge, filter) ? edge.position : ahead);
    }

    // Its line carries on past the meeting along the victim's way, or straight over it when it crosses with road there, so
    // it drives through the victim at full speed rather than easing off for the line's end
    void RunOnVictim()
    {
        if (line.Count < 2 || !ScooterAgent(out int agent))
            return;
        NavMeshQueryFilter filter = Filter(agent);
        Vector3 end = line[line.Count - 1];
        Vector3 into = end - line[Mathf.Max(0, line.Count - 4)];
        into.y = 0f;
        float from = victimSpeed * meetIn;
        Vector3 way = BotIntercept.Along(victimRoute, from + 8f, out int _) - BotIntercept.Along(victimRoute, from, out int _);
        way.y = 0f;
        float across = way.sqrMagnitude < 1f ? 180f : Vector3.Angle(into, way);
        bool straight = into.sqrMagnitude > 1e-4f && across > CROSSING;
        if (straight)
        {
            into.Normalize();
            float room = NavMesh.Raycast(end, end + into * RUN_ON, out NavMeshHit edge, filter) ? Flat(edge.position - end) : RUN_ON;
            if (room >= CROSSING_ROOM || across > 180f - CROSSING) // head on, its way is back the way this one came
            {
                for (float d = BotLine.SAMPLE; d <= room; d += BotLine.SAMPLE)
                    line.Add(end + into * d);
                return;
            }
        }
        Vector3 last = end;
        for (float d = BotLine.SAMPLE; d <= RUN_ON; d += BotLine.SAMPLE)
        {
            Vector3 next = BotIntercept.Along(victimRoute, from + d, out int _);
            if (Flat(next - last) < 0.1f)
                return; // the end of its way
            line.Add(next);
            last = next;
        }
    }

    // Whether it presses the horn for a hit now: the boost runs into the victim where it will be, seen for as long as its
    // reaction takes and judged by an aim that's a little out (by personality)
    bool StrikeNow(Vector3 position, float dt)
    {
        if (strikePending)
        {
            // The drift is let go: the press, once the game has ended it
            if (driving.Drifting && Time.time < strikeUntil)
                return false;
            strikePending = false;
            return driving.BoostReady && !driving.Drifting && Flat(victimBall.position - position) <= BotIntercept.STRIKE_DISTANCE;
        }
        if (!driving.BoostReady || driving.Boosting || !driving.Grounded || Flat(victimBall.position - position) > BotIntercept.STRIKE_DISTANCE
            || (Victim != null && Victim.IsBoosting)
            || !BotIntercept.Strikes(StrikeState(), driving.Tuning(), FromNow(), victimSpeed, strikeError, out float hitIn)
            || WaterAhead(position, STRIKE_WATER))
        {
            strikeSeen = 0f;
            return false;
        }
        strikeSeen += dt;
        if (strikeSeen < BotIntercept.Reaction(Kind))
            return false;
        strikeSeen = 0f;
        strikeError = AimError();
        strikeAt = Time.time + hitIn;
        strikeUntil = strikeAt + STRIKE_FOLLOW;
        // The horn does nothing in a drift: that goes first
        strikePending = driftHeld || driving.Drifting;
        if (strikePending)
            ReleaseDrift();
        return !strikePending;
    }

    // Itself as a strike starts: out of its drift
    ScooterState StrikeState()
    {
        ScooterState now = ModelState(driving.Tuning());
        now.DriftSide = 0;
        now.DriftPoints = 0f;
        now.DriftHeld = now.DriftWanted = false;
        return now;
    }

    // The next second of the victim's way for a hit: straight on from where it is this frame, as it's moving (its road
    // route says where it will be in four seconds, but not which side of the road it's on now)
    List<Vector3> FromNow()
    {
        Vector3 at = victimBall.position;
        victimNext.Clear();
        victimNext.Add(at);
        victimNext.Add(at + VictimVelocity(at) * 2f);
        return victimNext;
    }

    // An online scooter's Rigidbody is kinematic and never has a velocity: that one goes by how far it moved
    Vector3 VictimVelocity(Vector3 at)
    {
        Vector3 velocity = victimBody != null && !victimBody.isKinematic ? victimBody.velocity : BotClaims.VelocityOf(victimSeat, at, Time.time);
        velocity.y = 0f;
        return velocity;
    }

    float AimError()
    {
        float most = BotIntercept.AimError(Kind);
        return UnityEngine.Random.Range(-most, most);
    }

    // Whether it keeps its horn for a hit on the victim near it
    bool SavesHorn(Vector3 position)
    {
        // and for a jump it's coming up to
        return (intercept && victimBall != null && Flat(victimBall.position - position) <= BotIntercept.SAVE_HORN)
            || (routeJump != null && Flat(routeJump.Value.RunUp - position) <= JUMP_SAVE_HORN);
    }

    static bool GoldenRound()
    {
        GameManager game = GameManager.Instance;
        return game != null && game.MainState == GameState.FinalPackage;
    }

    static Order GoldenOrder()
    {
        if (OrderManager.Instance != null)
            foreach (Order order in OrderManager.Instance.ActiveOrders)
                if (order != null && order.Value == Constants.OrderValue.Golden && order.DropoffPoint != null)
                    return order;
        return null;
    }

    // The golden round's way from where the first bot to ask stands (the start) to the drop-off, over both jumps. Null
    // while there's no golden order
    static BotCourse Course(Vector3 from)
    {
        if (courseFor == PlayerInstantiate.DrivingFrom)
            return course;
        Order order = GoldenOrder();
        if (order == null || !ScooterAgent(out int agent))
            return null;
        courseFor = PlayerInstantiate.DrivingFrom;
        course = null;
        NavMeshQueryFilter filter = new NavMeshQueryFilter { agentTypeID = agent, areaMask = NavMesh.AllAreas };
        BotJump one = BotGoldenTactics.FirstJump, two = BotGoldenTactics.SecondJump;
        List<Vector3> points = new List<Vector3>();
        NavMeshPath leg = new NavMeshPath();
        foreach ((Vector3 a, Vector3 b) in new[] { (from, one.RunUp), (one.Landing, two.RunUp), (two.Landing, order.DropoffPoint.position) })
        {
            if (!Leg(leg, a, b, filter))
            {
                // Straight on there: it only tells who's ahead of whom
                Debug.LogWarning("Bots: no way along the golden course from " + a + " to " + b);
                points.Add(a);
                points.Add(b);
                continue;
            }
            points.AddRange(leg.corners);
        }
        course = new BotCourse(points);
        landingArc = course.Arc(one.Landing);
        return course;
    }

    // The golden round: the drop-off when it has the order, else its role's goal (BotGoldenTactics)
    Vector3? GoldenTarget(Vector3 position, float dt)
    {
        sinceGoldenLook += dt;
        if (sinceGoldenLook >= GOLDEN_LOOK_EVERY || (chosen != null && !StillThere(chosen)))
        {
            sinceGoldenLook = 0f;
            Skill = SkillNow();
            LookAtGolden(position);
        }
        if (victimBall != null)
            return intercept ? MeetVictim(position, dt) : victimBall.position;
        return goldenSpot;
    }

    void LookAtGolden(Vector3 position)
    {
        chosen = null;
        victimBall = null;
        Victim = null;
        victimSeat = -1;
        Order order = GoldenOrder();
        if (order == null)
        {
            goldenSpot = null;
            return;
        }
        OrderHandler holder = order.PlayerHolding;
        if (holder == handler)
        {
            goldenSpot = order.DropoffPoint.position;
            role = GoldenRole.Fetch;
            return;
        }
        BallDriving ball = holder != null ? holder.GetComponent<BallDriving>() : null;
        float myArc = course.Arc(position), orderArc = course.Arc(ball != null ? ball.transform.position : order.transform.position);
        role = BotGoldenTactics.Role(Kind, ball == null, orderArc, myArc, landingArc, role);
        switch (role)
        {
            case GoldenRole.Fetch:
                goldenSpot = order.transform.position;
                if (FreeToTake(order))
                {
                    chosen = order;
                    chosenWorth = order.Worth;
                    chosenDistance = Flat(order.transform.position - position);
                }
                break;
            case GoldenRole.Chase:
            case GoldenRole.Meet:
                chosen = Victim = holder;
                victimBall = ball.transform;
                victimSeat = OrderSync.SeatOf(holder);
                break;
            case GoldenRole.Ease:
                Vector3 velocity = BotClaims.VelocityOf(OrderSync.SeatOf(holder), ball.transform.position, Time.time);
                easeSpeed = Mathf.Max(BotGoldenTactics.EASE_LEAST, new Vector2(velocity.x, velocity.z).magnitude * BotGoldenTactics.EASE);
                goldenSpot = course.At(myArc + EASE_ON);
                break;
            case GoldenRole.Post:
                goldenSpot = course.At(BotGoldenTactics.PostFor(course, myArc));
                break;
            case GoldenRole.Wait:
                Vector3 spot = course.At(landingArc + WAIT_PAST);
                goldenSpot = Flat(spot - position) > WAIT_NEAR ? spot : (Vector3?)null;
                break;
        }
    }

    // The package it holds that it drops off first; null with none
    Order HeldFirst(Vector3 position)
    {
        return handler == null ? null : picks ? FirstDrop(position) : handler.GetBestOrder();
    }

    // Which package it drops off first: holding two, the order of drops that gets the worth home soonest
    Order FirstDrop(Vector3 position)
    {
        Order a = handler.order1, b = handler.order2;
        if (a == null || b == null || a.DropoffPoint == null || b.DropoffPoint == null)
            return handler.GetBestOrder();
        Vector3 toA = a.DropoffPoint.position, toB = b.DropoffPoint.position;
        return BotTactics.DropFirst(a.Worth, Flat(toA - position), b.Worth, Flat(toB - position), Flat(toB - toA)) ? a : b;
    }

    // With nothing to go for, the rival worth most to be near: the biggest package for the way there, else none
    Vector3? RichestCarrier(Vector3 position)
    {
        Vector3? richest = null;
        float best = 0f;
        foreach (Rival rival in Rivals())
        {
            Order carried = rival.Handler != null && rival.Ball != null ? rival.Handler.GetBestOrder() : null;
            if (carried == null || chase.Barred(rival.Seat))
                continue;
            float worth = carried.Worth / (Flat(rival.Ball.transform.position - position) + ROAM_FAR);
            if (worth > best)
            {
                best = worth;
                richest = rival.Ball.transform.position;
            }
        }
        return richest;
    }

    // Nothing to go for (every order taken, none due yet): it keeps moving, towards the nearest rival, so it's in the thick
    // of it when the next order appears rather than parked at the last drop-off
    Vector3? Roam(Vector3 position)
    {
        PlayerRoster roster = PlayerInstantiate.Instance != null ? PlayerInstantiate.Instance.Roster : null;
        if (roster == null || handler == null)
            return null;
        Vector3? richest = picks ? RichestCarrier(position) : null;
        if (richest != null)
            return richest;
        Vector3? nearest = null;
        float best = float.MaxValue;
        foreach (PlayerSlot slot in roster.Players)
        {
            BallDriving ball = slot.Player != null ? slot.Player.GetComponentInChildren<BallDriving>(true) : null;
            if (ball == null || ball == driving)
                continue;
            float distance = Flat(ball.transform.position - position);
            if (distance > ROAM_NEAR && distance < best)
            {
                best = distance;
                nearest = ball.transform.position;
            }
        }
        return nearest;
    }

    // A timed mode's goal: a seat to chase and boost into, or a place to drive to
    Vector3? ModeTarget(Vector3 position, float dt)
    {
        chosen = null;
        Victim = null;
        ModeGoal goal = packs ? BotModeTactics.ChooseAsPack(ModeMatch.Current, OrderSync.SeatOf(handler), position, BallOfSeat, VelocityOfSeat, BotInSeat)
            : BotModeTactics.Choose(ModeMatch.Current, OrderSync.SeatOf(handler), position, SeatBallPosition);
        victimSeat = goal.Chase;
        victimBall = SeatBall(goal.Chase);
        runsFrom = goal.RunsFrom;
        toCrown = packs && victimBall == null && runsFrom == 0 && goal.Place != null;
        if (victimBall != null)
        {
            // Where it meets it: the way to cut it off is in that already
            if (intercept)
                return MeetVictim(position, dt);
            return goal.Place != null && ScooterAgent(out int agent) && NavMesh.SamplePosition(goal.Place.Value, out NavMeshHit cutOff, CUT_OFF_SNAP, Filter(agent))
                ? cutOff.position : victimBall.position;
        }
        if (runsFrom != 0 && RunFrom(position) is Vector3 road)
            return road;
        // The crown on the road: straight to it. (RoadTowards moves a spot beside the water, so one on a bridge was never reached)
        if (toCrown)
            return goal.Place;
        return goal.Place != null ? RoadTowards(position, goal.Place.Value) : goal.Place;
    }

    const float CUT_OFF_SNAP = 25f;   // a cut-off point this far off the road is moved on to it, in metres
    const float RUN_LEG = 110f;       // how far off the spots are it may run to, in metres
    const float RUN_LEFT = 45f;       // it looks for the next one with this much of the road left
    const float RUN_KEEP = 2.5f;      // it stays with a road this long (seconds)...
    const float RUN_LOOK_EVERY = 0.5f; // ...unless a chaser cuts it off, which it looks for this often
    const float RUN_WORSE = 0.5f;     // a road with less lead than this (seconds) is cut off
    const float RUN_STAY = 0.4f;      // the road it's on counts this much better (seconds), so it doesn't dither
    const int RUN_WAYS = 12;          // spots looked at, all round

    // made once: the mode's goal is asked for every frame
    static readonly Func<int, Vector3?> BallOfSeat = SeatBallPosition;
    static readonly Func<int, Vector3> VelocityOfSeat = SeatVelocity;
    static readonly Func<int, bool> BotInSeat = SeatIsBot;
    bool toCrown;                     // Kings Crown: its target is the crown on the road
    int runsFrom;                     // a mode: the seats it runs from (a mask), else 0
    Vector3? runTo;
    float nextRunLook, keepRunUntil;
    NavMeshPath runPath;
    readonly List<Vector3> runCorners = new List<Vector3>();
    readonly List<Vector3> chasers = new List<Vector3>(), chaserMotion = new List<Vector3>();

    // Running from chasers along the roads: of spots all round, the one whose road keeps the most lead on all of them
    // (BotModeTactics.Lead). Null without one: then straight away from the nearest, as before
    Vector3? RunFrom(Vector3 position)
    {
        if (!ScooterAgent(out int agent))
            return null;
        // Nowhere found counts too: it looked again every frame, twelve paths each time
        if (Time.time < nextRunLook && nextRunLook - Time.time <= RUN_LOOK_EVERY)
            return runTo;
        nextRunLook = Time.time + RUN_LOOK_EVERY;
        chasers.Clear();
        chaserMotion.Clear();
        foreach (Rival rival in Rivals())
        {
            if (rival.Ball == null || (runsFrom & 1 << rival.Seat) == 0)
                continue;
            chasers.Add(rival.Ball.transform.position);
            chaserMotion.Add(MotionOf(rival));
        }
        NavMeshQueryFilter filter = Filter(agent);
        if (!NavMesh.SamplePosition(position, out NavMeshHit here, ROAD_REACH, filter))
            return null;
        Vector3 facing = Velocity();
        if (Flat(facing) < 3f)
            facing = driving.transform.forward;

        float best = float.NegativeInfinity;
        if (runTo != null)
        {
            float lead = RunLead(here.position, runTo.Value, facing, filter, out float left);
            if (left < RUN_LEFT)
                runTo = null;
            else if (lead >= RUN_WORSE && Time.time < keepRunUntil)
                return runTo;
            else
                best = lead + RUN_STAY;
        }
        Vector3? found = runTo;
        for (int i = 0; i < RUN_WAYS; i++)
        {
            Vector3 spot = position + Quaternion.Euler(0f, 360f / RUN_WAYS * i, 0f) * Vector3.forward * RUN_LEG;
            if (!NavMesh.SamplePosition(spot, out NavMeshHit road, CUT_OFF_SNAP, filter))
                continue;
            float lead = RunLead(here.position, road.position, facing, filter, out float _);
            if (lead > best)
            {
                best = lead;
                found = road.position;
            }
        }
        keepRunUntil = Time.time + RUN_KEEP;
        return runTo = found;
    }

    float RunLead(Vector3 from, Vector3 to, Vector3 facing, NavMeshQueryFilter filter, out float length)
    {
        length = 0f;
        if (runPath == null)
            runPath = new NavMeshPath();
        if (!NavMesh.CalculatePath(from, to, filter, runPath) || runPath.status != NavMeshPathStatus.PathComplete)
            return float.NegativeInfinity;
        runCorners.Clear();
        int count = runPath.GetCornersNonAlloc(cornerBuffer);
        for (int i = 0; i < count; i++)
        {
            runCorners.Add(cornerBuffer[i]);
            if (i > 0)
                length += Flat(cornerBuffer[i] - cornerBuffer[i - 1]);
        }
        return BotModeTactics.Lead(runCorners, facing, chasers, chaserMotion);
    }

    static Vector3 SeatVelocity(int seat)
    {
        Transform ball = SeatBall(seat);
        if (ball == null)
            return Vector3.zero;
        BallDriving scooter = ball.GetComponent<BallDriving>();
        Rigidbody body = scooter.Sphere != null ? scooter.Sphere.GetComponent<Rigidbody>() : null;
        return body != null && !body.isKinematic ? body.velocity : BotClaims.VelocityOf(seat, ball.position, Time.time);
    }

    static bool SeatIsBot(int seat)
    {
        Transform ball = SeatBall(seat);
        return ball != null && ball.GetComponent<BallDriving>().DriveInput is BotDriver;
    }

    Vector3 fleeTo;
    float nextFleeLook;
    bool fleeing;

    // Running from someone picks a spot without looking, and straight away from a chaser ends at the coast: the road nearest
    // it, or, when that's beside the water, the nearest way round that isn't. Crown spots on the road come out as they went in
    Vector3 RoadTowards(Vector3 position, Vector3 place)
    {
        if (!ScooterAgent(out int agent))
            return place;
        if (fleeing && Time.time < nextFleeLook && (fleeTo - position).sqrMagnitude > CORNER_CLOSE * CORNER_CLOSE)
            return fleeTo;
        nextFleeLook = Time.time + REPATH_EVERY;
        fleeing = true;
        NavMeshQueryFilter filter = Filter(agent);
        Vector3 away = place - position;
        Vector3 first = place;
        bool found = false;
        foreach (float turn in FLEE_TURNS)
        {
            Vector3 spot = position + Quaternion.Euler(0f, turn, 0f) * away;
            if (!NavMesh.SamplePosition(spot, out NavMeshHit road, turn == 0f ? ROAD_REACH : SNAP, filter))
                continue;
            if (!found)
            {
                first = road.position;
                found = true;
            }
            if (!NavMesh.FindClosestEdge(road.position, out NavMeshHit edge, filter) || edge.distance >= SHORE_CLEAR || !WaterPast(edge))
                return fleeTo = road.position;
        }
        return fleeTo = first;
    }

    static Transform SeatBall(int seat)
    {
        OrderHandler other = OrderSync.HandlerIn(seat);
        BallDriving ball = other != null ? other.GetComponent<BallDriving>() : null;
        return ball != null ? ball.transform : null;
    }

    static Vector3? SeatBallPosition(int seat)
    {
        Transform ball = SeatBall(seat);
        return ball != null ? ball.position : (Vector3?)null;
    }

    // Whether what it went for is still there to have
    static bool StillThere(Component target)
    {
        if (target == null)
            return false;
        if (target is Order order)
            return FreeToTake(order);
        return ((OrderHandler)target).GetBestOrder() != null;
    }

    static bool FreeToTake(Order order)
    {
        return order != null && order.IsActive && order.CanPickup && order.PlayerHolding == null;
    }

    // Scores every free order and every rival carrying one (BotTactics) and takes the best
    void Choose(Vector3 position)
    {
        sinceChoice = 0f;
        options.Clear();
        targets.Clear();
        victimBalls.Clear();

        int mySeat = OrderSync.SeatOf(handler);
        if (mySeat >= 0)
            claimSeat = mySeat;
        int myScore = handler != null ? handler.Score : 0;
        int leader = myScore;
        PlayerRoster roster = PlayerInstantiate.Instance != null ? PlayerInstantiate.Instance.Roster : null;
        if (roster != null)
        {
            foreach (PlayerSlot slot in roster.Players)
            {
                OrderHandler other = slot.Player != null ? slot.Player.GetComponentInChildren<OrderHandler>(true) : null;
                if (other != null)
                    leader = Mathf.Max(leader, other.Score);
            }
        }
        Skill = SkillNow();

        // What it holds and where that goes: what turning aside costs
        Order mine = handler != null ? handler.GetBestOrder() : null;
        Vector3 myDrop = mine != null && mine.DropoffPoint != null ? mine.DropoffPoint.position : position;

        OrderManager orders = OrderManager.Instance;
        orderSpots.Clear();
        orderOptions.Clear();
        freeKeys.Clear();
        if (orders != null)
        {
            foreach (Order order in orders.ActiveOrders)
            {
                if (FreeToTake(order))
                    freeKeys.Add(order.Key);
                if (!FreeToTake(order) || Barred(order))
                    continue;
                orderSpots.Add(order.transform.position);
                orderOptions.Add(options.Count);
                options.Add(new BotOption
                {
                    Kind = BotOptionKind.Order,
                    Worth = order.Worth,
                    Golden = order.Value == Constants.OrderValue.Golden || order.IsLode,
                    Distance = Flat(order.transform.position - position),
                    Haul = order.DropoffPoint != null ? Flat(order.DropoffPoint.position - order.transform.position) : 0f,
                    ToMyDrop = Flat(myDrop - order.transform.position)
                });
                targets.Add(order);
                victimBalls.Add(null);
            }
        }
        // A package taken or gone rolls afresh the next time it appears
        BotClaims.Sweep(freeKeys);
        if (picks)
            MarkBeaten(mySeat);
        MarkContested(position, mySeat, roster);

        if (roster != null)
        {
            foreach (PlayerSlot slot in roster.Players)
            {
                if (slot.Index == mySeat || slot.Player == null || chase.Barred(slot.Index))
                    continue;
                OrderHandler other = slot.Player.GetComponentInChildren<OrderHandler>(true);
                BallDriving ball = slot.Player.GetComponentInChildren<BallDriving>(true);
                Order best = other != null ? other.GetBestOrder() : null;
                if (best == null || ball == null || other == handler)
                    continue;
                Rival rival = new Rival { Seat = slot.Index, Ball = ball, Body = ball.Sphere != null ? ball.Sphere.GetComponent<Rigidbody>() : null };
                options.Add(new BotOption
                {
                    Haul = best.DropoffPoint != null ? Flat(best.DropoffPoint.position - ball.transform.position) : 0f,
                    ToMyDrop = Flat(myDrop - ball.transform.position),
                    StolenWorth = best.Value == Constants.OrderValue.Golden || best.IsLode ? best.Worth : best.Worth * 2,
                    Closing = BotTactics.Closing(ball.transform.position - position, MotionOf(rival), BotModeTactics.HUNT_PACE),
                    Kind = BotOptionKind.Steal,
                    Worth = best.Worth,
                    Golden = best.Value == Constants.OrderValue.Golden || best.IsLode,
                    Distance = Flat(ball.transform.position - position),
                    VictimLeads = other.Score >= leader,
                    VictimBoosting = other.IsBoosting,
                    VictimHuman = !slot.IsBot,
                    Hounded = !slot.IsBot && BotClaims.HoundedByOther(slot.Index, mySeat)
                });
                targets.Add(other);
                victimBalls.Add(ball.transform);
            }
        }

        situation = new BotSituation
        {
            Profile = BotPersonality.For(Kind),
            MyScore = myScore,
            LeaderScore = leader,
            Held = handler != null ? handler.HeldCount : 0,
            StealsOn = HouseRules.Playing.StealsOn,
            Guards = guards,
            HeldWorth = mine != null ? mine.Worth : 0,
            DropDistance = Flat(myDrop - position),
            Banking = Time.time < bankUntil,
            TimeLeft = TimeLeft(),
            ByRate = picks,
            HornIn = driving.BoostReady ? 0f : Mathf.Max(0f, driving.BoostTimerMaxTime - driving.BoostElapsedTime),
            NothingFree = orderSpots.Count == 0
        };
        int pick = BotTactics.Choose(situation, options, chosen != null ? targets.IndexOf(chosen) : -1);
        chosen = pick >= 0 ? targets[pick] : null;
        victimBall = pick >= 0 ? victimBalls[pick] : null;
        chosenWorth = pick >= 0 ? options[pick].Worth : 0;
        chosenDistance = pick >= 0 ? options[pick].Distance : 0f;
        Victim = chosen as OrderHandler;
        victimSeat = Victim != null ? OrderSync.SeatOf(Victim) : -1;
        chaseLimit = BotTactics.ChaseSeconds(situation);
        if (picks)
            chaseLimit = Mathf.Max(chaseLimit, LEAST_CHASE); // every personality steals now and then
        ClaimPick(pick, mySeat, roster);
    }

    const float LEAST_CHASE = 3f;     // a chase lasts at least this long, whoever chases (seconds)

    // Seconds left in the main round; no clock in the golden one
    static float TimeLeft()
    {
        OrderManager orders = OrderManager.Instance;
        bool main = GameManager.Instance != null && GameManager.Instance.MainState == GameState.Begin;
        return main && orders != null && !orders.FinalOrderActive && orders.GameTimer > 0f ? orders.GameTimer : float.PositiveInfinity;
    }

    // The packages another bot will clearly reach first
    void MarkBeaten(int mySeat)
    {
        foreach (int index in orderOptions)
        {
            BotOption option = options[index];
            option.Beaten = BotClaims.BeatenTo(((Order)targets[index]).Key, mySeat, Time.time + option.Distance / BotTactics.PACE);
            options[index] = option;
        }
    }

    // The orders a human is making for: HumanHeading; Full when two other bots race for it already; Contested when this bot
    // is pushed to race them to it (the contest is open, it has room and can get there first, or nearly)
    void MarkContested(Vector3 position, int mySeat, PlayerRoster roster)
    {
        if (roster == null || orderSpots.Count == 0 || mySeat < 0)
            return;
        foreach (PlayerSlot slot in roster.Players)
        {
            if (slot.IsBot || slot.Index == mySeat || slot.Player == null)
                continue;
            BallDriving ball = slot.Player.GetComponentInChildren<BallDriving>(true);
            if (ball == null)
                continue;
            // Moved by position: an online human scooter is kinematic, so its Rigidbody never has a velocity
            Vector3 humanPosition = ball.transform.position;
            int heading = BotContest.HeadingFor(humanPosition, BotClaims.VelocityOf(slot.Index, humanPosition, Time.time), orderSpots);
            if (heading < 0)
                continue;
            int index = orderOptions[heading];
            Order order = (Order)targets[index];
            BotOption option = options[index];
            bool open = BotClaims.ContestOpen(order.Key, () => UnityEngine.Random.value);
            bool canContest = BotContest.CanContest(option.Distance, Flat(orderSpots[heading] - humanPosition));
            options[index] = BotClaims.MarkHeading(option, order.Key, mySeat, open, canContest);
        }
    }

    // Takes up the places the pick calls for (racing for a package a human is heading for, contested or not; hounding a
    // human) and gives up the rest. A scooter with no seat claims nothing
    void ClaimPick(int pick, int mySeat, PlayerRoster roster)
    {
        if (mySeat < 0)
            return;
        BotClaims.Leave(mySeat);
        BotClaims.Unhound(mySeat);
        if (pick < 0)
            return;
        if (BotClaims.ClaimsPlace(options[pick]) && targets[pick] is Order order)
            BotClaims.Join(order.Key, mySeat);
        if (targets[pick] is Order going)
            BotClaims.GoFor(mySeat, going.Key, Time.time + options[pick].Distance / BotTactics.PACE);
        if (options[pick].VictimHuman && victimSeat >= 0)
            BotClaims.Hound(mySeat, victimSeat);
    }

    // How well it drives: easing off ahead of the best human (a seat that isn't a bot), sharper behind; none seated, the base
    float SkillNow()
    {
        int myScore = handler != null ? handler.Score : 0;
        int bestHuman = 0;
        bool anyHuman = false;
        PlayerRoster roster = PlayerInstantiate.Instance != null ? PlayerInstantiate.Instance.Roster : null;
        if (roster != null)
        {
            foreach (PlayerSlot slot in roster.Players)
            {
                if (slot.IsBot || slot.Player == null)
                    continue;
                OrderHandler other = slot.Player.GetComponentInChildren<OrderHandler>(true);
                if (other == null)
                    continue;
                bestHuman = anyHuman ? Mathf.Max(bestHuman, other.Score) : other.Score;
                anyHuman = true;
            }
        }
        return BotSkill.For(myScore, bestHuman, anyHuman);
    }

    // Nothing chosen, nobody chased (out of the round)
    void Forget()
    {
        if (claimSeat >= 0)
        {
            BotClaims.Leave(claimSeat);
            BotClaims.Unhound(claimSeat);
        }
        chosen = null;
        victimBall = null;
        Victim = null;
        victimSeat = -1;
        sinceChoice = REPATH_EVERY;
    }

    // Where the rivals boosting now are (the courier swerves from them)
    List<Vector3> BoostingRivals()
    {
        threats.Clear();
        if (PlayerInstantiate.Instance == null)
            return threats;
        foreach (PlayerSlot slot in PlayerInstantiate.Instance.Roster.Players)
        {
            if (slot.Player == null)
                continue;
            OrderHandler other = slot.Player.GetComponentInChildren<OrderHandler>(true);
            BallDriving ball = slot.Player.GetComponentInChildren<BallDriving>(true);
            if (other != null && other != handler && ball != null && other.IsBoosting)
                threats.Add(ball.transform.position);
        }
        return threats;
    }

    static float Flat(Vector3 v)
    {
        return new Vector2(v.x, v.z).magnitude;
    }
}
