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
    readonly BotStuck stuck = new BotStuck();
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
    Component chosen;                 // the order or victim it's going for, else null: deliver, or nothing to do
    Transform victimBall;
    int victimSeat = -1;
    float chaseLimit;
    int chosenWorth;                  // what it chose was worth, and how far away it was (BotStats)
    float chosenDistance;
    int heldBefore;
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
    /// Whether bots drive by the look-ahead planner (BotPlanner); false: the old steering and pedal block. Kept until the
    /// playtest accepts the planner. Set at start-up from -botplanner, default on
    /// </summary>
    public static bool UsePlanner = PlannerSwitch(Environment.GetCommandLineArgs(), true);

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
    internal RoadHit RoadCheck(Vector3 from, Vector3 to) => Road(from, to);
    /// <summary>A road check in place of the NavMesh one (tests: every plan ruled out); null for the real one</summary>
    internal Func<Vector3, Vector3, RoadHit> RoadForTests;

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
        }
        inRound = true;

        // Something new in its hold: a steal when it was chasing, else a pickup (before choosing again forgets which)
        int held = handler != null ? handler.HeldCount : 0;
        if (held > heldBefore)
        {
            if (Victim != null)
                Stats.Stole();
            else
                Stats.PickedUp(chosenWorth, chosenDistance);
        }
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
        Target = PickTarget(position, dt);
        BotProfile profile = BotPersonality.For(Kind);

        if (Target == null)
        {
            corners.Clear();
            line.Clear();
            lateral = 0f;
            steer = accelerate = brake = 0f;
            ReleaseBoost(dt);
            ReleaseDrift();
            return;
        }

        sincePath += dt;
        if (sincePath >= REPATH_EVERY || (Target.Value - pathTarget).sqrMagnitude > RETARGET * RETARGET)
        {
            sincePath = 0f;
            pathTarget = Target.Value;
            FindPath(position, Target.Value);
        }
        corner = BotBrain.NextCorner(position, corners, corner);
        // A corner counts as reached from a few metres off, and paths hug the road's edge. If the straight line on to the
        // next one leaves the road (off a bridge, over the water), it isn't past the one it nearly reached yet
        if (corner > 1 && ScooterAgent(out int roadAgent) && NavMesh.SamplePosition(position, out NavMeshHit onRoad, EDGE_SNAP, Filter(roadAgent))
            && NavMesh.Raycast(onRoad.position, corners[corner], out NavMeshHit _, Filter(roadAgent)))
            corner--;
        // A complete path's last corner is the target pulled onto the NavMesh: the order itself is the better aim. A
        // partial path ends where the NavMesh does, nearest the target, so that's where it goes
        // A rival or a place to run to isn't: straight at it can mean straight over the water
        bool last = corner >= 0 && corner == corners.Count - 1 && path.status == NavMeshPathStatus.PathComplete
            && victimBall == null && ModeMatch.Current == null;

        Vector3 velocity = Velocity();
        float speed = new Vector2(velocity.x, velocity.z).magnitude;
        nearest = BotLine.Nearest(line, position, nearest);
        // Along its racing line: a point ahead on it, further the faster it goes and the better it drives
        bool onLine = corner >= 0 && !last && nearest >= 0;
        Aim = onLine ? LineAim(position, BotLine.LookDistance(speed, DriveSkill)) : Target.Value;
        if (profile.Dodges && handler != null && handler.HeldCount > 0)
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
        bool jumping = JumpAhead(position, out Vector3 landing);
        if (jumping)
            Aim = landing;

        // About to leave the road (water, a wall): off the pedals and turning back on to it
        bool edgeAhead = false, water = false;
        Vector3 awayFromEdge = position;
        if (!jumping)
            edgeAhead = EdgeAhead(position, velocity, speed, out awayFromEdge, out water);
        if (edgeAhead)
            Aim = awayFromEdge;

        // Room to pass a rival on its line, not at an edge or a jump, and never its victim or chase target: that one it rams
        float wanted = 0f;
        if (onLine && !jumping && !edgeAhead)
        {
            RivalsToPass(dt);
            wanted = BotLine.Avoid(position, driving.transform.forward, speed, rivalPositions);
        }
        lateral = BotLine.Offset(lateral, wanted, dt);

        // The bend speed is worked out only where it is used (the old block and its cruise boost), not on the planner's
        // frames; the target's limit (below) every frame, as the planner's hand-over needs it
        float bendSpeed = float.NaN;
        // Closing on a target with the road ending just past it (an order on a bank, a victim at the edge) once the speed
        // it allows comes within TARGET_HANDOVER of the speed: the old block, which slows for it, drives; the planner knows
        // nothing of the target. (Whenever TargetLimit is finite at all was tried first: the planner then drove 16% of a
        // minute's frames, as the limit is finite for most of the way to most targets; Task 6 fix round 1)
        float targetLimit = TargetLimit(position);
        TargetSpeedLimit = targetLimit;
        bool forTarget = UsePlanner && targetLimit <= speed + TARGET_HANDOVER;
        if (forTarget && !SlowingForTarget)
            planner.Drop();
        SlowingForTarget = forTarget;
        // The last leg to a target with the road running on past it (not on a bank: its limit is none): the planner drives
        // it too, along its line carried on straight past the target, so it drives through the target rather than easing
        // off for the line's end. A bank-side target's last leg stays the old block's
        bool lastLeg = UsePlanner && last && nearest >= 0 && float.IsPositiveInfinity(targetLimit);
        if (lastLeg != OnLastLeg)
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
        else if (UsePlanner && (onLine || lastLeg) && !jumping && !forTarget && PlanDrive(position, plannedBefore, dt))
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
            if (jumping)
            {
                accelerate = 1f;
                brake = 0f;
            }
        }

        // The planner works the drift button itself
        if (!planned)
            Drift(onLine && !jumping && !edgeAhead, speed, bearing, dt);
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
        bool plannerWanted = UsePlanner && (onLine || lastLeg) && !jumping && !forTarget && !stuck.Reversing && !backing;
        Stats.Frame(planned, forTarget, plannerWanted);
        if (plannerWanted && !planned)
            Stats.NoPlan(noPlanWhy);
        Stats.DrivenBy(planned ? lastLeg ? BotStats.PLANNER_LAST_LEG : 0 : UsePlanner && forTarget && onLine && !jumping ? 1 : stuck.Reversing || backing ? 6 : jumping ? 5
            : onLine ? 2 : corner >= 0 && last ? 3 : 4, speed, accelerate);

        // Chasing: a boost into the victim when close and lined up, whenever it can (the game's boost rules still apply)
        bool hit = false;
        if (victimBall != null)
        {
            Vector3 toVictim = victimBall.position - position;
            hit = BotTactics.BoostToHit(BotBrain.Bearing(driving.transform.forward, toVictim), new Vector2(toVictim.x, toVictim.z).magnitude, driving.Boosting);
        }
        sinceBoost += dt;
        // Its own boosts: lined up on a clear straight with no bend to slow for, not mid-drift, and fewer when it's weaker
        // The planner's own horn boost stands in for it on its frames
        bool cruise = false;
        // In a game mode it keeps its personality's own spacing (a fleeing crown holder must not get easier to catch)
        float boostEvery = ModeMatch.Current != null ? profile.BoostEvery : BotSkill.BoostEvery(profile.BoostEvery, DriveSkill);
        if (!planned && sinceBoost >= boostEvery && !driftHeld)
        {
            if (float.IsNaN(bendSpeed))
                bendSpeed = BotLine.BendSpeed(line, nearest, BotSkill.CornerSpeed(DriveSkill));
            float straight = StraightAhead(position, toAim, onLine && !edgeAhead);
            cruise = BotBrain.Boosts(bearing, straight) && BotBrain.BoostClear(straight, bendSpeed, speed) && !WaterAhead(position, BOOST_WATER_CLEAR);
        }
        // Its own boosts wait for water ahead to be passed; the planner's has had 70 m of road checked already
        bool ownBoost = hit || (jumping && Mathf.Abs(bearing) <= JUMP_BOOST_ANGLE && speed >= JUMP_BOOST_SPEED) || cruise;
        // Only a boost that's ready: pressing a charging one did nothing but drop the plan every 0.2 s
        if (UsesBoost && boostHeld < 0f && driving.BoostReady && !stuck.Reversing && ((ownBoost && !(edgeAhead && water)) || (planned && planBoost)))
        {
            boostHeld = 0f;
            sinceBoost = 0f;
            if (hit)
            {
                Stats.Tried();
                // A boost the plan did not ask for: the next plan starts afresh from where it takes the scooter
                planner.Drop();
                replanNow = true;
            }
            BoostButton?.Invoke(true);
        }
        ReleaseBoost(dt);
    }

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

        ScooterTuning tuning = driving.Tuning();
        BotBends bends = BendsFor(tuning);
        ScooterState now = ModelState(tuning);
        long started = Stopwatch.GetTimestamp();
        bool found;
        using (PlanMarker.Auto())
            found = planner.Plan(now, tuning, ScooterFit.Default, OnLastLeg ? RunOn() : line, nearest, lateral, bends, RoadForTests ?? roadCheck, Strength, RoadHeight());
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
        int n = line.Count;
        Vector3 along = n >= 2 ? line[n - 1] - line[n - 2] : Vector3.zero;
        along.y = 0f;
        if (along.sqrMagnitude < 1e-4f)
            return runOn;
        along.Normalize();
        for (float d = BotLine.SAMPLE; d <= RUN_ON + 0.001f; d += BotLine.SAMPLE)
            runOn.Add(line[n - 1] + along * d);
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

    // The height the planner's road checks are made at: the ball's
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
            roadSampled = NavMesh.SamplePosition(from, out roadStart, EDGE_SNAP, filter);
            if (!roadSampled)
            {
                BotPlanner.ExplainLastWater = false;
                return RoadHit.Water;
            }
        }
        if (!NavMesh.Raycast(roadStart.position, to, out NavMeshHit edge, filter))
            return RoadHit.Clear;
        if (WaterPast(edge))
        {
            BotPlanner.ExplainLastWater = true;
            return RoadHit.Water;
        }
        BotPlanner.ExplainLastWater = false;
        return StopsAt(edge) ? RoadHit.Wall : RoadHit.Water;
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
    internal static bool PlannerSwitch(string[] args, bool fallback)
    {
        string value = SwitchValue(args, PLANNER_SWITCH);
        if (value == null || !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int on))
            return fallback;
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

    // A path on the Scooter NavMesh from here to the target, into corners (left empty without one)
    void FindPath(Vector3 from, Vector3 to)
    {
        corners.Clear();
        line.Clear();
        nearest = -1;
        corner = 1;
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
        int count = path.GetCornersNonAlloc(cornerBuffer);
        for (int i = 0; i < count; i++)
            corners.Add(cornerBuffer[i]);
        BuildLine(filter);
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
            return ModeTarget(position);
        }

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
            return victimBall.position;
        Order held = handler != null ? handler.GetBestOrder() : null;
        if (held != null && held.DropoffPoint != null)
            return held.DropoffPoint.position;
        return Roam(position);
    }

    // Nothing to go for (every order taken, none due yet): it keeps moving, towards the nearest rival, so it's in the thick
    // of it when the next order appears rather than parked at the last drop-off
    Vector3? Roam(Vector3 position)
    {
        PlayerRoster roster = PlayerInstantiate.Instance != null ? PlayerInstantiate.Instance.Roster : null;
        if (roster == null || handler == null)
            return null;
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
    Vector3? ModeTarget(Vector3 position)
    {
        chosen = null;
        Victim = null;
        ModeGoal goal = BotModeTactics.Choose(ModeMatch.Current, OrderSync.SeatOf(handler), position, SeatBallPosition);
        victimSeat = goal.Chase;
        victimBall = SeatBall(goal.Chase);
        if (victimBall != null)
            return victimBall.position;
        return goal.Place != null ? RoadTowards(position, goal.Place.Value) : goal.Place;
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
                    Distance = Flat(order.transform.position - position)
                });
                targets.Add(order);
                victimBalls.Add(null);
            }
        }
        // A package taken or gone rolls afresh the next time it appears
        BotClaims.Sweep(freeKeys);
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
                options.Add(new BotOption
                {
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

        BotSituation situation = new BotSituation
        {
            Profile = BotPersonality.For(Kind),
            MyScore = myScore,
            LeaderScore = leader,
            Held = handler != null ? handler.HeldCount : 0,
            StealsOn = HouseRules.Playing.StealsOn
        };
        int pick = BotTactics.Choose(situation, options, chosen != null ? targets.IndexOf(chosen) : -1);
        chosen = pick >= 0 ? targets[pick] : null;
        victimBall = pick >= 0 ? victimBalls[pick] : null;
        chosenWorth = pick >= 0 ? options[pick].Worth : 0;
        chosenDistance = pick >= 0 ? options[pick].Distance : 0f;
        Victim = chosen as OrderHandler;
        victimSeat = Victim != null ? OrderSync.SeatOf(Victim) : -1;
        chaseLimit = BotTactics.ChaseSeconds(situation);
        ClaimPick(pick, mySeat, roster);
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
