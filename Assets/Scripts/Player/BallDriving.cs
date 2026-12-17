#if (UNITY_EDITOR)
#define ENABLEDEBUGLOG
#endif

using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using UnityEngine.InputSystem;

/// <summary>
/// Version 3.0 of the vehicle controller. Drives by rolling a sphere collider around the world then simply matching the bike model to its position.
/// Drifting is slightly more complicated, and involves doing a bunch of math.
/// </summary>
public class BallDriving : MonoBehaviour
{
    internal const float STEERING_MODEL_ROTATION = 15.0f; //How far the model rotates when steering normally
    private const float DRIFTING_MODEL_ROTATION = 30.0f; //How far the model rotates when drifting
    private const float MODEL_TILT_MULTIPLIER = 0.5f; //How much the model tilts compared to rotates
    private const float DRIFTING_MODEL_TILT_MULTIPLIER = 0.8f; //How much again the model tilts compared to rotates when drifting (compounded with the regular one; stops the scooter from just leaning all the way over)
    private const float SPEED_DAMP = 0.1f; //Seconds: the speed the Animator sees eases to the real one over this
    private const float MODEL_ROTATION_TIME = 0.075f; //Seconds: the time constant the model eases into its rotation over (was a 0.2 per-frame factor at 60 fps)
    private const float DRIFT_HOP_AMOUNT = 0.25f; //How high the little pre-drift hop is
    private const float DRIFT_HOP_TIME = 0.4f; //How fast the little hop is in seconds
    /// <summary>Seconds each half of the boost wheelie takes (up, then back down); the wheelie, and so the push along the heading and the start of the recharge, lasts two of them from the boost's start</summary>
    internal const float WHEELIE_TIME = 0.8f * 1.6f;
    private const float WHEELIE_AMOUNT = 45f; //Degrees that the scooter rotates when doing a wheelie
    public const float SCOOTER_BELOW_BALL = 0.97f; //How far below its ball's centre the scooter sits (it follows the ball there)

    private const float GROUNDCHECK_DISTANCE = 1.3f; //How long the ray that checks for the ground is
    internal const float CSV_RATIO = 0.35f; //Don't touch
    private const float WATERCHECK_DISTANCE = 2f; // length of ray checking for respawning

    private const float BRAKE_CHECK_TIME = 0.08f;
    private const float RESTING_ANGULAR_DRAG = 0.1f;
    private const float FULLBRAKE_ANGULAR_DRAG = 15.0f;
    private const float RESTING_DYNAMIC_FRICTION = 0.4f;
    private const float FULLBRAKE_DYNAMIC_FRICTION = 5.0f;
    private const float RESTING_STATIC_FRICTION = 0.4f;
    private const float FULLBRAKE_STATIC_FRICTION = 5.0f;

    private IEnumerator boostActiveCoroutine;
    private IEnumerator boostCooldownCoroutine;
    private IEnumerator brakeCheckCoroutine;
    private IEnumerator endBoostCoroutine;
    private IEnumerator spinOutTimeCoroutine;
    private IEnumerator slowdownImmunityCoroutine;
    private IEnumerator coyoteTimeCoroutine;

    public delegate void BoostDelegate(); // boost event stuff for the trail
    public BoostDelegate OnBoostStart;

    [Header("Setup")]
    [Tooltip("Reference to the scooter model (specifically whatever empty is right above the first object with any actual mesh)")]
    [SerializeField] private Transform scooterModel;
    public Transform ScooterModel { get { return scooterModel; } }
    [Tooltip("Reference to the empty used for checking the scooter's normal to the ground")]
    [SerializeField] private Transform scooterNormal;
    public Transform ScooterNormal { get { return scooterNormal; } }
    [Tooltip("Reference to the movement sphere")]
    [SerializeField] internal GameObject sphere;
    public GameObject Sphere { get { return sphere; } }
    [Tooltip("An input manager class, from the correlated InputReceiver object")]
    [SerializeField] internal InputManager inp;
    private IDriveInput driveInput; // set when something other than this prefab's controller drives the scooter
    private bool listening; // from Start until the scooter is destroyed: drift and boost follow the driver's buttons
    [Tooltip("Reference to the order manager object")]
    [SerializeField] internal OrderHandler orderHandler;
    [Tooltip("Reference to the left slipstream trail")]
    [SerializeField] private TrailRenderer leftSlipstreamTrail;
    [Tooltip("Reference to the right slipstream trail")]
    [SerializeField] private TrailRenderer rightSlipstreamTrail;
    [Tooltip("Reference to the particles basket")]
    [SerializeField] internal Transform particleBasket;
    [Tooltip("Reference to the left-side sparks position")]
    [SerializeField] private Transform sparksPos1;
    [Tooltip("Reference to the right-side sparks position")]
    [SerializeField] private Transform sparksPos2;

    [Header("Speed Modifiers")]
    [Tooltip("An amorphous representation of how quickly the bike can accelerate")]
    [SerializeField] private float accelerationPower = 30.0f;
    [Tooltip("An amorphous representation of how quickly the bike can reverse")]
    [SerializeField] private float reversingPower = 10.0f;
    [Tooltip("The amount of drag while falling. Improves the feel of the physics")]
    [SerializeField] private float fallingDrag = 1.0f;
    [Tooltip("The amount of speed that a ground boost patch gives")]
    [SerializeField] private float groundBoostDefault = 160.0f;
    [Tooltip("The multiplier applied to speed when in a ground slow patch")]
    [SerializeField] private float slowPatchMultiplier = 0.75f;
    [Tooltip("The multiplier applied to speed when holding the golden order")]
    [SerializeField] private float goldenOrderMultiplier = 0.95f;

    [Header("Steering")]
    [Tooltip("The 'turning power'. A slightly abstract concept representing how well the scooter can turn. Higher values represent a tighter turning circle")]
    [SerializeField] private float steeringPower = 15.0f;
    [Tooltip("The 'turning power' when reversing.")]
    [SerializeField] private float reverseSteeringPower = 40.0f;

    [Header("Drifting")]
    [Tooltip("The multiplier applied to turning when drifting. Always above 1 or there'll be no difference. Use caution when messing with this")]
    [SerializeField] private float driftTurnScalar = 1.8f;
    [Tooltip("A scalar for how 'sidewaysey' the drifting is. Higher values are LESS sideways")]
    [SerializeField] private float driftSidewaysScalar = 3.0f;
    [Tooltip("The minimum multipler applied to drifting. It's hard to explain exactly what this is but you'll get a feel for it. ALWAYS KEEP IT LESS THAN DRIFTTURNSCALAR")]
    [SerializeField] private float driftTurnMinimum = 0.0f;
    [Tooltip("How many 'drift points' are needed to achieve the drift boost. A semi-arbitrary unit: the time part gains 2 points a second (scaled by 1 - driftBoostMode), the turning part 100 a second at full turn (scaled by driftBoostMode)")]
    [SerializeField] private float driftBoostThreshold = 100.0f;
    [Tooltip("How much time vs turning amount is factored into drift boost. 0 is full time, 1 is full turning amount")]
    [SerializeField] private float driftBoostMode = 0.0f;
    [Tooltip("The amount of speed granted by a first-tier successful drift")]
    [SerializeField] private float driftBoost1 = 5.0f;
    [Tooltip("The amount of speed granted by a second-tier successful drift")]
    [SerializeField] private float driftBoost2 = 10.0f;
    [Tooltip("The amount of speed granted by a second-tier successful drift")]
    [SerializeField] private float driftBoost3 = 15.0f;
    [Tooltip("Color for the sparks when at the first tier of drifting")]
    [SerializeField] private Color driftSparksTier1Color;
    [Tooltip("Color for the sparks when at the second tier of drifting")]
    [SerializeField] private Color driftSparksTier2Color;
    [Tooltip("Color for the sparks when at the third tier of drifting")]
    [SerializeField] private Color driftSparksTier3Color;
    [Tooltip("How long the player is immune to grass slowdowns after getting a drift boost")]
    [SerializeField] private float slowdownImmunityDuration;

    [Header("Boosting")]
    [Tooltip("The speed power of the boost")]
    [SerializeField] private float boostPower = 50.0f;
    [Tooltip("How long the boost lasts")]
    [SerializeField] private float boostDuration = 1.0f;
    [Tooltip("How long it takes to recharge the boost, starting after it finishes")]
    [SerializeField] private float boostRechargeTime = 3.0f;
    [Tooltip("How long it takes to recharge the boost when holding an order")]
    [SerializeField] private float handsFullBoostRechargeTime = 5.0f;
    [Tooltip("The amount of drag while boosting (Exercise caution when changing this; ask Will before playing with it too much)")]
    [SerializeField] private float boostingDrag = 1.0f;
    [Tooltip("A multipler applied to steering power while in a boost, which reduces your steering capability")]
    [SerializeField] private float boostingSteerModifier = 0.4f;
    [Tooltip("How hard a robbed player is thrown from the thief, and the most a bump pushes (a clash no longer throws anyone)")]
    [SerializeField] private float clashForce = 50.0f;
    [Tooltip("How many frames the scooter is prevented from falling when boosting")]
    [SerializeField] private int coyoteFrames = 10;
    public float ClashForce { get { return clashForce; } }

    [Header("Slipstream")]
    [Tooltip("Maximum distance that two vehicles can be from each other to get slipstream")]
    [SerializeField] private float slipstreamDistance = 10.0f;
    [Tooltip("Minimum speed that BOTH vehicles need to be moving at to get slipstream")]
    [SerializeField] private float minimumSlipstreamSpeed = 10.0f;
    [Tooltip("How long in seconds slipstream needs to be maintained before getting the full boost")]
    [SerializeField] private float slipstreamTime = 1.5f;
    [Tooltip("The most amount of speed that the pre-boost slipstream grants")]
    [SerializeField] private float preBoostSlipstreamMax = 50.0f;
    [Tooltip("How much speed is granted from the slipstream boost")]
    [SerializeField] private float slipstreamBoostAmount = 300.0f;

    [Header("Animator Information")]
    [SerializeField] internal Animator playerAnimator;

    [Header("Speed Lines")]
    [SerializeField] float speedLineValue = 1;
    Material speedLinesMain;
    [SerializeField] Material[] potentialPlayerSpeedLineMaterials;

    [Header("Phasing Information")]
    [Tooltip("The type of visual to happen when boosting")]
    public PhaseType phaseType = PhaseType.OnlyInBuilding;
    [SerializeField] PlayerCameraResizer cameraResizer;
    [Tooltip("The player index is what allows only the certain player to phase")]
    public int playerIndex;
    [Tooltip("This is the reference to the horn phase indicator")]
    public PhaseIndicator phaseIndicator;
    [Tooltip("Toggle to check phase status")]
    [SerializeField] bool checkPhaseStatus = false;
    [SerializeField] GameObject[] phaseRaycastPositions;
    [Tooltip("Whether the current map is set up for phase testing; Will uses this for things dwai")]
    [SerializeField] bool phaseSetMap = true;
    [SerializeField] OrbitalCamera orbitalCamera;

    public enum PhaseType
    {
        OnlyInBuilding,
        AtAllTimes
    }

    private Gamepad pad;
    private Rumbler rumble;

    private Rigidbody sphereBody; //just reference to components of the sphere
    private Collider sphereCollider;
    public Collider SphereCollider { get { return sphereCollider; } }
    internal Respawn respawn; // used to update the respawn point when grounded
    public Respawn Respawn { get { return respawn; } }

    private float startingDrag;
    private PhysicMaterial pMat;

    private ParticleManipulator baseSpark, wideSpark, flare1Spark, flare2Spark, flare3Spark, longSpark;

    private float leftStick, leftTrig, rightTrig; //stick ranges from -1 to 1, triggers range from 0 to 1

    private float currentForce; //the amount of force to add to the speed on any given frame
    private float scaledVelocityMax; //a complicated variable derived from a bunch of testing and math which really just boils down to accelerationPower * 0.35
    internal float currentVelocity; //just shorthand for the sphere's current velocity magnitude
    public float CurrentVelocity { get { return currentVelocity; } }

    private float rotationAmount; //the amount to turn on any given frame

    internal bool reverseGear, forwardGear, grounded;
    public bool Grounded => grounded;
    private bool coyoteing = false;
    private bool hasCoyoted = false;
    private bool canDrive = true;
    private bool brakeChecking = false;
    private bool stopped = true;
    private float timeSpentChecking = 0.0f;

    internal bool spinningOut = false;
    private bool wheelying = false;

    private Tween wheelie;
    private Tween wheelieEnd;
    private Sequence mySeq;

    private bool callToDrift = false; //whether the controller should attempt to drift. only used if drift is called while the left stick is neutral
    internal bool drifting = false;
    public bool Drifting => drifting;
    internal int driftDirection; //-1 is drifting leftward, 1 is drifting rightward
    private bool driftBoostAchieved, firstFrameDriftBoostFlag = false;
    private float driftPoints = 0.0f;
    private float driftBoost = 0.0f;
    internal int driftTier = 0;
    private bool moveOnTransform = false;
    private bool isFrozen = false;

    private bool groundBoostFlag = false;
    private bool groundSlowFlag = false;
    private bool slowdownImmune = false;
    private float groundBoostAmount = 0;

    private MovingPlatform currentMovingPlatform;
    private int movingPlatformIndex; //a local copy of the index that the current moving platform recognizes this scooter as

    private bool boostInitialburst = false;
    internal bool boosting = false;
    public bool Boosting => boosting;
    private bool boostAble = true;
    public bool BoostAble { set { boostAble = value; } }
    public bool BoostReady => boostAble;

    // Read-only views of the drift, for the match recorder
    public int DriftDirection => driftDirection;
    public float DriftPoints => driftPoints;
    public int DriftTier => driftTier;
    /// <summary>The model's yaw relative to the control object, degrees; 0 is straight (the model rests at local yaw 90)</summary>
    public float ModelYaw => Mathf.DeltaAngle(90f, scooterModel.parent.localEulerAngles.y);
    private bool phasing = false;
    public bool Phasing => phasing;
    private float boostElapsedTime = 0f;
    public float BoostElapsedTime => boostElapsedTime;
    /// <summary>Whether the game state or a respawn holds the ball still (FreezeBall)</summary>
    internal bool Frozen => isFrozen;
    private float boostTimerMaxTime = 0f;
    public float BoostTimerMaxTime => boostTimerMaxTime;
    private float boostRechargeTimeSet;
    /// <summary>Whether the boost recharges slower than usual (carrying a package, or a longer tutorial recharge): the boost ring shows it</summary>
    public bool RechargeSlowed { get; private set; }

    private float slipstreamPortion = 0.0f;

    private float csv;

    private bool dirtyTerrainRespawn = false;
    public bool DirtyTerrainRespawn { get { return dirtyTerrainRespawn; } set { dirtyTerrainRespawn = value; } }

    private SoundPool soundPool; // for driving noises

    public bool insideBuilding = false;

    internal void OnEnable()
    {
        GameManager.Instance.OnSwapStartingCutscene += ResetBoost;
        GameManager.Instance.OnSwapGoldenCutscene += ResetBoost;
        GameManager.Instance.OnNewMatch += ResetBoost;

        GameManager.Instance.OnSwapStartingCutscene += FreezeBallForGameState;
        GameManager.Instance.OnSwapGoldenCutscene += FreezeBallForGameState;
        GameManager.Instance.OnSwapResults += FreezeBallForGameState;

        GameManager.Instance.OnSwapTutorial += UnfreezeBallForGameState;
        GameManager.Instance.OnSwapFinalPackage += UnfreezeBallForGameState;
    }

    internal void OnDisable()
    {
        GameManager.Instance.OnSwapStartingCutscene -= ResetBoost;
        GameManager.Instance.OnSwapGoldenCutscene -= ResetBoost;
        GameManager.Instance.OnNewMatch -= ResetBoost;

        GameManager.Instance.OnSwapGoldenCutscene -= FreezeBallForGameState;
        GameManager.Instance.OnSwapStartingCutscene -= FreezeBallForGameState;
        GameManager.Instance.OnSwapResults -= FreezeBallForGameState;

        GameManager.Instance.OnSwapTutorial -= UnfreezeBallForGameState;
        GameManager.Instance.OnSwapFinalPackage -= UnfreezeBallForGameState;
    }

    /// <summary>
    /// The control object turned by its share (t) of a turn, in degrees, and levelled out the same share. Each angle levels
    /// the short way: lerping the euler angles took a scooter pitched a few degrees up (x 357) back down through 270,
    /// tumbling it until it pushed at the sky
    /// </summary>
    internal static Quaternion LevelTurn(Vector3 euler, float turn, float t)
    {
        return Quaternion.Euler(Mathf.LerpAngle(euler.x, 0f, t), euler.y + turn * t, Mathf.LerpAngle(euler.z, 0f, t));
    }

    /// <summary>
    /// Freezes the ball when the game state takes control away from the player (cutscenes, results)
    /// </summary>
    private void FreezeBallForGameState()
    {
        FreezeBall(true);
    }

    /// <summary>
    /// Unfreezes the ball when the game state hands control back to the player
    /// </summary>
    private void UnfreezeBallForGameState()
    {
        FreezeBall(false);
    }

    /// <summary>
    /// Sends this player's rumble to another controller (after it takes over from a disconnected one)
    /// </summary>
    public void SetGamepad(Gamepad gamepad)
    {
        pad = gamepad;
        if (rumble != null)
            rumble.Pad = gamepad;
    }

    /// <summary>
    /// What this scooter is doing (online, its machine sends this with its pose)
    /// </summary>
    public DriveFlags Flags
    {
        get { return new DriveFlags(boosting, drifting, driftDirection > 0, driftTier, grounded, phasing, respawn != null && respawn.RiderHidden); }
    }

    /// <summary>
    /// Another machine's scooter (this script is off there, and drives nothing): shows what its owner's scooter is doing,
    /// so its boost trail, skid marks, drift sparks and rider behave as for a scooter driven here. It's hidden while its
    /// owner's rider is (a respawn). This machine's pedestrians, cans and slipstream feel it at its speed
    /// </summary>
    /// <param name="flags">What the owner's scooter is doing</param>
    /// <param name="speed">How fast it's going, in m/s</param>
    public void ShowRemote(DriveFlags flags, float speed)
    {
        FindSparks();

        // BallCollision (pedestrians), CanKicker (cans) and a slipstream behind it read it
        currentVelocity = speed;

        bool boostStarts = flags.Boosting && !boosting;
        boosting = flags.Boosting;
        drifting = flags.Drifting;
        grounded = flags.Grounded;
        phasing = flags.Phasing;

        int direction = flags.DriftRight ? 1 : -1;
        if (flags.DriftTier != driftTier || direction != driftDirection)
        {
            driftTier = flags.DriftTier;
            driftDirection = direction;
            DriftSparkSet(driftTier);
        }

        // The boost trail (TrailHandler) grows on each boost
        if (boostStarts)
            OnBoostStart?.Invoke();

        // Hidden while its owner's rider is (a respawn), and not in anyone's way
        if (respawn == null)
            respawn = sphere.GetComponent<Respawn>();
        respawn.ShowRemote(flags.Hidden);

        if (playerAnimator.isActiveAndEnabled)
            playerAnimator.SetFloat(HashReference._speedFloat, RangeMutations.Map_Linear(speed, 0, 30, 0, 10), SPEED_DAMP, Time.deltaTime);
    }

    /// <summary>
    /// The drift sparks, in the particle basket. Start finds them; another machine's scooter never starts
    /// </summary>
    private void FindSparks()
    {
        if (baseSpark != null)
            return;

        baseSpark = particleBasket.GetChild(0).GetComponent<ParticleManipulator>();
        wideSpark = particleBasket.GetChild(1).GetComponent<ParticleManipulator>();
        flare1Spark = particleBasket.GetChild(2).GetComponent<ParticleManipulator>();
        flare2Spark = particleBasket.GetChild(3).GetComponent<ParticleManipulator>();
        flare3Spark = particleBasket.GetChild(4).GetComponent<ParticleManipulator>();
        longSpark = particleBasket.GetChild(5).GetComponent<ParticleManipulator>();
    }

    /// <summary>
    /// Who drives this scooter: the controller on this machine unless something else is set. Can change at any time
    /// </summary>
    /// <summary>Whether a CPU driver drives this scooter (it earns no achievements for the PC's player)</summary>
    public bool DrivenByBot { get { return DriveInput is BotDriver; } }

    public IDriveInput DriveInput
    {
        get { return driveInput ?? inp; }
        set
        {
            if (listening)
                StopListening();
            driveInput = value;
            if (listening)
                StartListening();
        }
    }

    private void StartListening()
    {
        IDriveInput driver = DriveInput;
        if (driver == null)
            return;

        driver.DriftButton += DriftFlag;
        driver.BoostButton += BoostFlag;
    }

    private void StopListening()
    {
        IDriveInput driver = DriveInput;
        if (driver == null)
            return;

        driver.DriftButton -= DriftFlag;
        driver.BoostButton -= BoostFlag;
    }

    internal void OnDestroy()
    {
        if (listening)
            StopListening();
        listening = false;
    }

    /// <summary>
    /// Standard Start. Just used to get references, get initial values, and subscribe to events
    /// </summary>
    internal void Start()
    {
        pad = PlayerInstantiate.Instance.PlayerGamepads[playerIndex - 1];
        rumble = gameObject.GetComponent<Rumbler>();
        if (rumble == null)
            rumble = gameObject.AddComponent<Rumbler>(); // a host's CPU driver has no pad, so nothing shakes, but the calls still land
        rumble.Pad = pad;

        boostTimerMaxTime = boostDuration;
        boostElapsedTime = boostTimerMaxTime;
        boostRechargeTimeSet = boostRechargeTime;

        sphereBody = sphere.GetComponent<Rigidbody>();
        sphereCollider = sphere.GetComponent<Collider>();

        pMat = new PhysicMaterial();
        pMat.bounciness = 0.3f;
        pMat.staticFriction = RESTING_STATIC_FRICTION;
        pMat.dynamicFriction = RESTING_DYNAMIC_FRICTION;
        pMat.bounceCombine = PhysicMaterialCombine.Maximum;
        sphereCollider.material = pMat;

        startingDrag = sphereBody.drag;

        listening = true;
        StartListening(); // drift on the drift button, boost on the boost button

        scaledVelocityMax = accelerationPower * CSV_RATIO;

        respawn = sphere.GetComponent<Respawn>(); // get respawn component
        soundPool = GetComponent<SoundPool>();
        HapticImpacts.AddTo(this, rumble); // hits and landings in the pad
        WallBounce.AddTo(this); // the Bounce mutator: harder or softer wall hits
        BoostThrough.AddTo(this); // a boosting player goes through the others

        FindSparks();

        orderHandler.GotHit += SpinOut;
        orderHandler.Clash += BallClash;
    }

    /// <summary>
    /// Standard Update. Gets controls, updates variables, and manages many aspects of steering and speed
    /// </summary>
    private void Update()
    {
        if(DevTools.GetKeyDown(KeyCode.B))
            ResetBoost();

        transform.position = sphere.transform.position - new Vector3(0, SCOOTER_BELOW_BALL, 0); //makes the scooter follow the sphere

        //Assigns drag (written to the physics body only when it changes)
        float drag = startingDrag;
        if (forwardGear)
            drag = startingDrag * (1 + Mathf.Clamp(RangeMutations.Map_Linear(currentVelocity, 0, 20, 1, 0), 0, 1));
        if (!grounded)
            drag = fallingDrag;
        if (boosting && grounded)
            drag = boostingDrag;
        if (sphereBody.drag != drag)
            sphereBody.drag = drag;

        // The speed others read (slipstream, pedestrians, cans) follows the ball even while it can't be driven (a spin-out)
        currentVelocity = sphereBody.velocity.magnitude;
        if (!canDrive)
            return;

        IDriveInput driver = DriveInput;
        leftStick = driver.Steer;
        leftTrig = driver.Brake;
        rightTrig = driver.Accelerate;

        // checks for playing engine and brake sounds
        if (csv == 0)
            soundPool.StopDrivingSound();
        else
            soundPool.PlayDrivingSound();

        if (forwardGear && leftTrig == 1 && !drifting)
            soundPool.PlayBrakeSound();

        if (callToDrift && leftStick != 0)
            AssignDriftState();

        //Checks for whether the scooter has been still long enough to be considered stopped
        currentVelocity = sphereBody.velocity.magnitude;
        if (currentVelocity > 0.5f)
        {
            csv = currentForce / currentVelocity;
            stopped = false;
            StopBrakeCheck();
        }
        else if (!brakeChecking && !stopped)
        {
            brakeChecking = true;
            StartBrakeCheck();
        }

        //When stopped, changes gear based on trigger input
        if (stopped)
        {
            reverseGear = false;
            forwardGear = false;

            if (rightTrig > leftTrig)
            {
                forwardGear = true;
                reverseGear = false;
                stopped = false;
            }
            else if (leftTrig > rightTrig)
            {
                reverseGear = true;
                forwardGear = false;
                stopped = false;
            }
        }

        if (reverseGear)
        {
            currentForce = Mathf.Max((reversingPower * leftTrig) - (reversingPower * rightTrig), 0);
            sphereBody.angularDrag = RangeMutations.Map_Linear(rightTrig, 0, 1, RESTING_ANGULAR_DRAG, FULLBRAKE_ANGULAR_DRAG);
            pMat.dynamicFriction = RangeMutations.Map_Linear(rightTrig, 0, 1, RESTING_DYNAMIC_FRICTION, FULLBRAKE_DYNAMIC_FRICTION);
            pMat.staticFriction = RangeMutations.Map_Linear(rightTrig, 0, 1, RESTING_STATIC_FRICTION, FULLBRAKE_STATIC_FRICTION);
        }
        if (forwardGear) 
        {
            currentForce = Mathf.Max((accelerationPower * rightTrig) - (accelerationPower * leftTrig), 0);
            sphereBody.angularDrag = RangeMutations.Map_Linear(leftTrig, 0, 1, RESTING_ANGULAR_DRAG, FULLBRAKE_ANGULAR_DRAG);
            pMat.dynamicFriction = RangeMutations.Map_Linear(leftTrig, 0, 1, RESTING_DYNAMIC_FRICTION, FULLBRAKE_DYNAMIC_FRICTION);
            pMat.staticFriction = RangeMutations.Map_Linear(leftTrig, 0, 1, RESTING_STATIC_FRICTION, FULLBRAKE_STATIC_FRICTION);
        }

        if (boosting)
            currentForce = accelerationPower;

        float modelRotateAmount;
        if (drifting)
        {
            //Determines the actual rotation of the larger object
            rotationAmount = Drift();

            //Determines model rotation
            float driftTargetAmount = (driftDirection > 0) ? RangeMutations.Map_Linear(leftStick, -1, 1, 0.5f, driftTurnScalar) : RangeMutations.Map_Linear(leftStick, -1, 1, driftTurnScalar, 0.5f);
            modelRotateAmount = 90 + driftTargetAmount * driftDirection * DRIFTING_MODEL_ROTATION * RangeMutations.Map_SpeedToSteering(currentVelocity, scaledVelocityMax);
        }
        else if (reverseGear)
        {
            DriftDrop(); //only needed like 1% of the time but fixes a weird little collision behavior
            
            //Determines actual rotation
            rotationAmount = leftStick * reverseSteeringPower;
            rotationAmount *= -RangeMutations.Map_SpeedToSteering(currentVelocity, scaledVelocityMax);

            //Determines model rotation
            modelRotateAmount = 90 + (leftStick * STEERING_MODEL_ROTATION * RangeMutations.Map_SpeedToSteering(currentVelocity, scaledVelocityMax));
        }
        else
        {
            //Determines the actual rotation of the larger object
            rotationAmount = leftStick * steeringPower;
            rotationAmount *= RangeMutations.Map_SpeedToSteering(currentVelocity, scaledVelocityMax + (boosting ? boostPower * CSV_RATIO : 0)); //scales steering by speed (also prevents turning on the spot)
            rotationAmount *= boosting ? boostingSteerModifier : 1.0f; //reduces steering if boosting

            //Determines model rotation
            modelRotateAmount = 90 + (leftStick * STEERING_MODEL_ROTATION * RangeMutations.Map_SpeedToSteering(currentVelocity, scaledVelocityMax) * (boosting ? boostingSteerModifier : 1.0f));
        }

        //Applies model rotation
        Quaternion intendedRotation = Quaternion.Euler((modelRotateAmount - 90f) * MODEL_TILT_MULTIPLIER * (drifting ? DRIFTING_MODEL_TILT_MULTIPLIER : 1), modelRotateAmount, 0);
        Quaternion newRotation = Quaternion.Lerp(scooterModel.parent.localRotation, intendedRotation, 1f - Mathf.Exp(-Time.deltaTime / MODEL_ROTATION_TIME));
        scooterModel.parent.localRotation = newRotation;

        //Rotates the control object (faster under the Speed mutator, or the turns widen with the speed)
        transform.rotation = LevelTurn(transform.eulerAngles, rotationAmount * MatchPhysics.TurnScale, Time.deltaTime);

        ControlSpeedLines();

        // Updates player driving animations

        float speedValue = RangeMutations.Map_Linear(currentVelocity, 0, 30, 0, 10);
        playerAnimator.SetFloat(HashReference._speedFloat, speedValue, SPEED_DAMP, Time.deltaTime);
    }

    /// <summary>
    /// Standard FixedUpdate. Handles the actual movement.
    /// </summary>
    private void FixedUpdate()
    {
        if (!canDrive)
            return;

        float totalForce = currentForce;

        //Adds the boost from a successful drift
        if (driftBoostAchieved)
        {
            sphereBody.velocity *= 0.65f;
            soundPool.PlayMiniBoost();
            int releasedTier = driftTier;
            switch (driftTier)
            {
                case 1:
                    driftBoost = driftBoost1;
                    break;
                case 2:
                    driftBoost = driftBoost2;
                    break;
                case 3:
                    driftBoost = driftBoost3;
                    break;
            }
            totalForce += driftBoost;
            driftTier = 0;
            driftBoostAchieved = false;
            firstFrameDriftBoostFlag = true;
            StartSlowdownImmunity();
            rumble.EndHold();
            rumble.Play(HapticKind.DriftRelease, HapticRules.DriftReleaseScale(releasedTier));
            moveOnTransform = true;
        }

        //Adds the boost from rocket boosting
        if (boostInitialburst)
        {
            totalForce += boostPower;
            boostInitialburst = false;
        }

        //Adds the boost from slipstream
        SetSlipstreamTrails(leftSlipstreamTrail.time - Time.fixedDeltaTime);
        totalForce += Slipstream(); //most of the time Slipstream just returns 0

        //Adds the boost from ground boosts
        if (groundBoostFlag)
        {
            totalForce += groundBoostAmount;
            groundBoostFlag = false;
        }

        //Applies slow from grass patches
        if (groundSlowFlag && !boosting && !slowdownImmune)
        {
            totalForce *= slowPatchMultiplier;
            groundSlowFlag = false;
        }

        //Applies slow from holding the golden order
        if (orderHandler.HasGoldenOrder)
            totalForce *= goldenOrderMultiplier;

        //Applies slow from carrying Gold Rush's Mother Lode
        if (orderHandler.CarryingLode)
            totalForce *= GoldRushRules.LODE_CARRY_FORCE;

        //The Speed mutator (MATCH RULES): everyone's force, and the top speed steering scales by
        totalForce *= MatchPhysics.SpeedScale * ModeForce;
        scaledVelocityMax = accelerationPower * MatchPhysics.SpeedScale * ModeForce * CSV_RATIO;

        //force ranges from 0 to about ~45-46 at the highest

        //Adds the force to move forward
        if (grounded)
        {
            if (respawn != null)
                respawn.LastGroundedPos = sphere.transform.position;

            if (forwardGear)
            {
                if (drifting)
                    sphereBody.AddForce((driftDirection == 1 ? ((driftSidewaysScalar * transform.forward) - transform.right).normalized : ((driftSidewaysScalar * transform.forward) + transform.right).normalized) * totalForce, ForceMode.Acceleration);
                else if (wheelying || moveOnTransform)
                {
                    sphereBody.AddForce(transform.forward * totalForce, ForceMode.Acceleration);
                    moveOnTransform = false;
                }
                else
                    sphereBody.AddForce(-scooterModel.transform.right * totalForce, ForceMode.Acceleration);
            }
            else if (reverseGear)
                sphereBody.AddForce(scooterModel.transform.right * totalForce, ForceMode.Acceleration);
        }
        else if (wheelying || firstFrameDriftBoostFlag) //allows boosting in mid-air. bit of a weird implementation; possibly refactor in the future.
        {
            sphereBody.AddForce(transform.forward * totalForce, ForceMode.Acceleration);
            firstFrameDriftBoostFlag = false;
        }

        //Clamping to make it easier to come to a complete stop
        if (sphereBody.velocity.magnitude < 1 && currentForce < 2)
            sphereBody.velocity = new Vector3(0, sphereBody.velocity.y, 0);

        if (sphereBody.velocity.magnitude < 6 || rightTrig < 0.05f)
            DriftDrop();

        // Enables raycasting for boosting while in a phase
        if (phaseSetMap)
        {
            int layerMask = 1 << 9;
            RaycastHit hit1, hit2;

            // First raycast
            bool hit1Success = Physics.Raycast(phaseRaycastPositions[0].transform.position, transform.TransformDirection(Vector3.down), out hit1, Mathf.Infinity, layerMask);
            // Second raycast
            bool hit2Success = Physics.Raycast(phaseRaycastPositions[1].transform.position, transform.TransformDirection(Vector3.down), out hit2, Mathf.Infinity, layerMask);

            if (hit1Success == false && hit2Success == false && checkPhaseStatus)
            {
                #if ENABLEDEBUGLOG
                    Debug.DrawRay(phaseRaycastPositions[0].transform.position, transform.TransformDirection(Vector3.down) * 200, Color.white);
                    Debug.DrawRay(phaseRaycastPositions[1].transform.position, transform.TransformDirection(Vector3.down) * 200, Color.white);
                #endif

                phasing = false;
                ToggleCollision(false);
                checkPhaseStatus = false;
                insideBuilding = false;

                if(phaseType == PhaseType.OnlyInBuilding)
                    SwapRendering(false);

                soundPool.StopPhaseSound();
            }
            // Check if either raycast hit
            else if (hit1Success == false && hit2Success == false && insideBuilding == true)
            {
                insideBuilding = false;

                if (phaseType == PhaseType.OnlyInBuilding)
                    SwapRendering(false);
            }
            else if (hit1Success == true && hit2Success == true && insideBuilding == false && boosting)
            {
                if (phaseType == PhaseType.OnlyInBuilding)
                    SwapRendering(true);

                insideBuilding = true;

                Debug.DrawRay(phaseRaycastPositions[0].transform.position, transform.TransformDirection(Vector3.down) * 200, Color.red);
                Debug.DrawRay(phaseRaycastPositions[1].transform.position, transform.TransformDirection(Vector3.down) * 200, Color.red);

                phasing = true;
                soundPool.PlayPhaseSound();
            }
        }

        GroundCheck();
    }

    /// <summary>
    /// Standard LateUpdate. Corrects model stuff when boosting
    /// </summary>
    private void LateUpdate()
    {
        if (wheelying)
            scooterModel.parent.parent.localEulerAngles = new Vector3(scooterModel.parent.parent.localEulerAngles.x, 0, 0);
    }

    /// <summary>
    /// Times how long the player has stood still, and marks them as stopped after a certain threshold
    /// </summary>
    /// <returns>Boilerplate IEnumerator</returns>
    private IEnumerator BrakeCheck()
    {
        timeSpentChecking = 0.0f;

        while (timeSpentChecking < BRAKE_CHECK_TIME)
        {
            timeSpentChecking += Time.deltaTime;
            yield return null;
        }

        stopped = true;
        brakeChecking = false;
    }

    /// <summary>
    /// Used a short raycast to check whether there's a driveable surface beneath the scooter, as well as find its slope
    /// Flags grounded if there's a surface, and matches the scooter to its angle if so
    /// </summary>
    private void GroundCheck()
    {
        int lm = (1 << 0) | (1 << 9) | (1 << 29);//513; //layers 0 and 9
        RaycastHit hit, waterHit;

        if (Physics.Raycast(scooterNormal.transform.position, Vector3.down, out hit, GROUNDCHECK_DISTANCE, lm))
            grounded = true;
        else
            grounded = false;

        if (grounded)
        {
            StopCoyoteTime();
            hasCoyoted = false;

            scooterNormal.up = Vector3.Lerp(scooterNormal.up, hit.normal, Time.fixedDeltaTime * 10.0f);
            scooterNormal.Rotate(0, transform.eulerAngles.y, 0);

            // CompareTag: reading .tag makes a new string every physics step
            Collider ground = hit.collider;
            string groundTag = ground.CompareTag("Speed") ? "Speed" : ground.CompareTag("TouchGrass") ? "TouchGrass"
                : ground.CompareTag("MovingPlatform") ? "MovingPlatform" : null;
            switch (groundTag)
            {
                case "Speed":
                    groundBoostFlag = true;
                    // One moment per crossing, for the player driving here: a CPU driver has no camera, and another
                    // machine's scooter doesn't run this at all (RemoteAvatar turns BallDriving off)
                    if (TouchPad(Time.time) && orbitalCamera != null)
                    {
                        PadJolt();
                        if (soundPool != null)
                            soundPool.PlayFeedback(FeedbackSounds.PAD, DrivingFeedbackRules.Pitch(currentVelocity));
                    }
                    try
                    {
                        groundBoostAmount = hit.collider.gameObject.GetComponent<Booster>().SpeedBoostAmount;
                    }
                    catch (System.NullReferenceException e) //indicates the booster has no Booster script, and should just use the default value
                    {
                        groundBoostAmount = groundBoostDefault;
                    }
                    break;

                case "TouchGrass":
                    groundSlowFlag = true;
                    break;

                case "MovingPlatform":
                    if (currentMovingPlatform == null)
                    {
                        currentMovingPlatform = hit.collider.gameObject.GetComponent<MovingPlatform>();
                        movingPlatformIndex = currentMovingPlatform != null ? currentMovingPlatform.AddToScooterList(this) : -1;
                        if (movingPlatformIndex == -1)
                            currentMovingPlatform = null; // full (or not a platform): it doesn't carry this scooter
                    }
                    break;
            }

            // Off the platform onto anything else (road, a speed pad, grass): it stops carrying the scooter
            if (currentMovingPlatform != null && groundTag != "MovingPlatform")
                LeavePlatform();
        }
        else if (!coyoteing && !hasCoyoted && boosting && coyoteTimeCoroutine == null)
        {
            StartCoyoteTime();
        }

        if (!dirtyTerrainRespawn)
        {
            if (Physics.Raycast(scooterNormal.transform.position, Vector3.down, out waterHit, WATERCHECK_DISTANCE))
            {
                if (waterHit.collider.CompareTag("Water"))
                {
                    respawn.StartRespawnCoroutine();
                    dirtyTerrainRespawn = true;
                    if (!DrivenByBot) // a bot's fall isn't this PC's player's
                        FeatSync.Fall();
                }
            }
        }
    }

    private IEnumerator CoyoteTime()
    {
        coyoteing = true;
        hasCoyoted = true;
        int framesElapsed = 0;

        while (framesElapsed < coyoteFrames)
        {
            sphereBody.velocity = new Vector3(sphereBody.velocity.x, Mathf.Max(0f, sphereBody.velocity.y), sphereBody.velocity.z);

            framesElapsed++;

            yield return null;
        }

        StopCoyoteTime();
    }

    /// <summary>
    /// Receives input as an event. Flags callToDrift and drifting depending on circumstance. Applies the boost if applicable
    /// </summary>
    /// <param name="WestFaceState">The state of the west face button, passed by the event</param>
    private void DriftFlag(bool WestFaceState)
    {
        if (WestFaceState)
        {
            if (leftStick != 0)
                AssignDriftState();
            else
                callToDrift = true; //can't drift without a selected direction, so it stows the request until a direction is selected
        }
        else
        {
            if (driftTier > 0)
                driftBoostAchieved = true;

            DriftDrop(false);
        }
    }

    /// <summary>
    /// Sets drifting to true and assings its direction based on the left stick.
    /// </summary>
    private void AssignDriftState()
    {
        if (!boosting && !reverseGear && grounded)
        {
            callToDrift = false;
            drifting = true;

            driftDirection = leftStick < 0 ? -1 : 1;

            //Does a little hop does a little jump does a little skip
            scooterModel.parent.DOComplete();
            scooterModel.parent.DOPunchPosition(transform.up * DRIFT_HOP_AMOUNT, DRIFT_HOP_TIME, 5, 0);
        }
        else
            callToDrift = true;
    }

    /// <summary>
    /// The function that actually handles drift. 
    /// Scales the user input to be from 0 to driftTurnScalar instead of -1 to 1, enhancing the turning circle but restricting its direction
    /// </summary>
    /// <returns>A rotation amount</returns>
    private float Drift()
    {
        float scaledInput = RangeMutations.Map_Linear(leftStick, -1, 1, driftDirection > 0 ? driftTurnMinimum : driftTurnScalar, driftDirection > 0 ? driftTurnScalar : driftTurnMinimum);
        driftPoints += (2 * Time.deltaTime * (1 - driftBoostMode)) + (Time.deltaTime * scaledInput * driftBoostMode) * 100.0f;

        if (driftPoints > driftBoostThreshold) 
        {
            driftTier = 1;
            DriftSparkSet(1);
            soundPool.PlayDriftSpark(0);
        }
        if (driftPoints > (driftBoostThreshold * 2))
        {
            driftTier = 2;
            DriftSparkSet(2);
        }
        if (driftPoints > (driftBoostThreshold * 3))
        {
            driftTier = 3;
            DriftSparkSet(3);
        }

        // A low held rumble, a step up with each tier, until the drift ends (the release pulse: FixedUpdate)
        HapticRules.DriftHold(driftTier, out float holdLow, out float holdHigh);
        rumble.Hold(holdLow, holdHigh);

        return steeringPower * driftDirection * scaledInput * RangeMutations.Map_SpeedToSteering(currentVelocity, scaledVelocityMax); //scales steering by speed (also prevents turning on the spot)
    }

    /// <summary>
    /// Ends drifting; can work with or without boost.
    /// </summary>
    /// <param name="dirty">Whether the drop is dirty</param>
    public void DriftDrop(bool dirty = true)
    {
        soundPool.StopDriftSpark();

        drifting = false;
        callToDrift = false;
        driftPoints = 0;
        driftTier = dirty ? 0 : driftTier;

        DriftSparkSet(0);
        if (rumble != null)
            rumble.EndHold();
    }

    /// <summary>
    /// Sets the sparks when drifting, aligns them to the correct angle
    /// </summary>
    /// <param name="tier">Which drift tier applies. 0 is no tier.</param>
    private void DriftSparkSet(int tier)
    {
        if (driftDirection > 0)
        {
            particleBasket.position = sparksPos2.position;
            particleBasket.localEulerAngles = new Vector3(0, 160, 0);
        }
        else
        {
            particleBasket.position = sparksPos1.position;
            particleBasket.localEulerAngles = new Vector3(0, 20, 0);
        }

        switch (tier) 
        {
            case 0:
                baseSpark.gameObject.SetActive(false);
                wideSpark.gameObject.SetActive(false);
                flare1Spark.gameObject.SetActive(false);
                longSpark.gameObject.SetActive(false);
                flare2Spark.gameObject.SetActive(false);
                flare3Spark.gameObject.SetActive(false);
                break;

            case 1:
                baseSpark.gameObject.SetActive(true);
                wideSpark.gameObject.SetActive(true);
                flare1Spark.gameObject.SetActive(true);

                baseSpark.StartColor = driftSparksTier1Color;
                wideSpark.StartColor = driftSparksTier1Color;
                flare1Spark.StartColor = driftSparksTier1Color;
                break;

            case 2:
                baseSpark.gameObject.SetActive(true);
                wideSpark.gameObject.SetActive(true);
                flare1Spark.gameObject.SetActive(true);
                longSpark.gameObject.SetActive(true);
                flare2Spark.gameObject.SetActive(true);

                baseSpark.StartColor = driftSparksTier2Color;
                wideSpark.StartColor = driftSparksTier2Color;
                flare1Spark.StartColor = driftSparksTier2Color;
                longSpark.StartColor = driftSparksTier2Color;
                flare2Spark.StartColor = driftSparksTier2Color;
                break;

            case 3:
                baseSpark.gameObject.SetActive(true);
                wideSpark.gameObject.SetActive(true);
                flare1Spark.gameObject.SetActive(true);
                longSpark.gameObject.SetActive(true);
                flare2Spark.gameObject.SetActive(true);
                flare3Spark.gameObject.SetActive(true);

                baseSpark.StartColor = driftSparksTier3Color;
                wideSpark.StartColor = driftSparksTier3Color;
                flare1Spark.StartColor = driftSparksTier3Color;
                longSpark.StartColor = driftSparksTier3Color;
                flare2Spark.StartColor = driftSparksTier3Color;
                flare3Spark.StartColor = driftSparksTier3Color; 
                break;
        }
    }

    /// <summary>
    /// Simple timer for how long the player is immune to grass slowdowns after getting a drift boost
    /// </summary>
    /// <returns>Boilerplate IEnumerator</returns>
    private IEnumerator SlowdownImmunity()
    {
        slowdownImmune = true;
        yield return new WaitForSeconds(slowdownImmunityDuration);
        slowdownImmune = false;
    }

    /// <summary>
    /// Receives input as an event. Calls for a boost to be activated if possible
    /// </summary>
    /// <param name="WestFaceState">The state of the south face button, passed by the event</param>
    private void BoostFlag(bool SouthFaceState)
    {
        // Only the press boosts: the button's release (InputManager sends it too, and bots let go 0.2 s after a press)
        // must not, or a press made while the boost charged fired late, on letting go once it was ready
        if (!SouthFaceState)
            return;
        if (boostAble && !callToDrift && !drifting && !reverseGear && !spinningOut && !isFrozen) //& by Tally Hall
        {
            StartBoostActive();
            OnBoostStart?.Invoke();

            rumble.Play(HapticKind.Boost);
            soundPool.PlayBoostActivate();
        }
    }

    /// <summary>
    /// Initializes all aspects of boost, starts the wheelie, calls on recharge, then calls on the end steps
    /// </summary>
    /// <returns>Boilerplate IEnumerator</returns>
    private IEnumerator BoostActive()
    {
        boosting = true;
        boostAble = false;
        boostInitialburst = true;
        DriftDrop();

        stopped = false;
        reverseGear = false;
        forwardGear = true;

        ToggleCollision(true);

        if (phaseType == PhaseType.AtAllTimes)
            SwapRendering(true);

        //~~~~~~~~~Wheelie~~~~~~~~~~~
        scooterModel.parent.parent.DOComplete();
        scooterModel.parent.parent.localEulerAngles = Vector3.zero;
        wheelie = scooterModel.parent.parent.DORotate(new Vector3(-WHEELIE_AMOUNT, 0, 0), WHEELIE_TIME, RotateMode.LocalAxisAdd);
        wheelie.SetEase(Ease.OutQuint);
        wheelie.SetRelative(true);
        wheelieEnd = scooterModel.parent.parent.DORotate(new Vector3(WHEELIE_AMOUNT, 0, 0), WHEELIE_TIME, RotateMode.LocalAxisAdd);
        wheelieEnd.SetEase(Ease.OutBounce);
        wheelieEnd.SetRelative(true);
        mySeq = DOTween.Sequence();
        mySeq.Append(wheelie);
        mySeq.Append(wheelieEnd);
        wheelying = true;
        //~~~~~~~~EndWheelie~~~~~~~~~~

        boostElapsedTime = boostDuration;
        boostTimerMaxTime = boostDuration;
        while (boostElapsedTime > 0)
        {
            boostElapsedTime -= Time.deltaTime;
            boostElapsedTime = Mathf.Max(boostElapsedTime, 0f);
            yield return null;
        }


        // After glow depletion is complete, proceed with the rest of the boost logic
        StartEndBoost(wheelie, wheelieEnd);
        StopBoostActive();
    }

    /// <summary>
    /// Ends a boost. Stops phasing, finishes the wheelie, corrects all positions, starts the cooldown
    /// </summary>
    /// <param name="wheelie">Reference to the tween for the wheelie</param>
    /// <param name="wheelieEnd">Reference to the tween for the end of the wheelie</param>
    /// <returns>Boilerplate IEnumerator</returns>
    private IEnumerator EndBoost(Tween wheelie = null, Tween wheelieEnd = null)
    {
        // Toggles to check phase status
        checkPhaseStatus = true;

        yield return new WaitForFixedUpdate();

        while (phasing)
            yield return new WaitForSeconds(0.1f);

        boosting = false;

        if (phaseType == PhaseType.AtAllTimes)
            SwapRendering(false);

        if (wheelie != null && wheelieEnd != null) 
        {
            wheelie.Complete();

            yield return wheelieEnd.WaitForCompletion();

            scooterModel.parent.parent.localEulerAngles = Vector3.zero;
            wheelying = false;
        }

        StartBoostCooldown();
        StopEndBoost();
    }

    private void StartBoostCooldown()
    {
        boostCooldownCoroutine = BoostCooldown();
        StartCoroutine(boostCooldownCoroutine);
    }

    /// <summary>
    /// Waits for the recharge duration then enables boosting again
    /// </summary>
    /// <returns>IEnumerator boilerplate</returns>
    private IEnumerator BoostCooldown()
    {
        KillWheelie();

        boostElapsedTime = 0f;
        boostTimerMaxTime = boostRechargeTime;

        while (boostElapsedTime < boostTimerMaxTime)
        {
            boostElapsedTime += Time.deltaTime;
            boostElapsedTime = Mathf.Min(boostElapsedTime, boostTimerMaxTime);
            yield return null;
        }

        boostAble = true;
        StopBoostCooldown();
    }

    /// <summary>
    /// Instantly recharges boost; used for scene transition or debug
    /// </summary>
    private void ResetBoost()
    {
        StopBoostCooldown();
        StopBoostActive();
        StopEndBoost();

        KillWheelie();

        boostElapsedTime = boostTimerMaxTime;

        if (phaseType == PhaseType.AtAllTimes)
            SwapRendering(false);

        boostAble = true;
        boosting = false;
        wheelying = false;
        checkPhaseStatus = true;
    }

    private void KillWheelie()
    {
        wheelie.Complete();
        wheelieEnd.Complete();
        mySeq.Complete();
        scooterModel.parent.parent.localEulerAngles = Vector3.zero;
    }

    /// <summary>
    /// Sets collision layers for boost phasing
    /// </summary>
    /// <param name="toggle">Whether to phase or not</param>
    private void ToggleCollision(bool toggle)
    {
        switch (playerIndex)
        {
            case 1:
                Physics.IgnoreLayerCollision(9, 10, toggle);
                break;
            case 2:
                Physics.IgnoreLayerCollision(9, 11, toggle);
                break;
            case 3:
                Physics.IgnoreLayerCollision(9, 12, toggle);
                break;
            case 4:
                Physics.IgnoreLayerCollision(9, 13, toggle);
                break;
        }
    }

    /// <summary>
    /// Increases speed slowly while behind another vehicle and facing in approximately the same direction. 
    /// After a certain amount of time tailing them like that, grants a further burst of speed
    /// </summary>
    /// <returns>How much speed should be added based on current slipstream status</returns>
    private float Slipstream()
    {
        BallDriving caddy = null;
        bool slipstreamRaysAligned = false;
        bool caddySpeedMet = false;
        bool selfSpeedMet = currentVelocity > minimumSlipstreamSpeed;

        int lm = 128; //layer 7
        RaycastHit hit;

        Debug.DrawRay(transform.position + Vector3.up, scooterNormal.forward * slipstreamDistance, Color.green);
        if (Physics.Raycast(transform.position + Vector3.up, scooterNormal.forward, out hit, slipstreamDistance, lm)) //checks forward ray
        {
            caddy = hit.collider.gameObject.GetComponent<BallDriving>();
            caddySpeedMet = caddy.CurrentVelocity > minimumSlipstreamSpeed;

            RaycastHit secondHit;

            if (Physics.Raycast(caddy.transform.position + Vector3.up, -caddy.ScooterNormal.forward, out secondHit, slipstreamDistance, lm)) //checks reciprocal ray
                slipstreamRaysAligned = true;
        }

        //Updates slipstream time. Decreases at twice the speed it increases
        if (slipstreamRaysAligned && caddySpeedMet && selfSpeedMet)
            slipstreamPortion += Time.fixedDeltaTime;
        else
            slipstreamPortion -= (Time.fixedDeltaTime * 2.0f);
        slipstreamPortion = Mathf.Clamp(slipstreamPortion, 0.0f, slipstreamTime);

        float slipStreamScalar = RangeMutations.Map_Linear(slipstreamPortion, 0.0f, slipstreamTime, 0.0f, 1.0f);

        //Returns a certain amount of speed based on the current amount of slipstream
        if (slipstreamPortion == slipstreamTime)
        {
            slipstreamPortion = 0.0f;
            if (caddy != null) caddy.SetSlipstreamTrails(0.0f);
            return slipstreamBoostAmount;
        }
        else
        {
            if (caddy != null) caddy.SetSlipstreamTrails(slipStreamScalar - 0.2f);
            return slipStreamScalar * preBoostSlipstreamMax;
        }
    }

    /// <summary>
    /// Sets the length of the slipstream indication trails. Called by a *different* player
    /// </summary>
    /// <param name="trailAmount">How long the trail should go</param>
    public void SetSlipstreamTrails(float trailAmount)
    {
        leftSlipstreamTrail.time = trailAmount;
        rightSlipstreamTrail.time = trailAmount;
    }

    /// <summary>
    /// Starts a spinout when called. Meant to be invoked by events from OrderHandler
    /// </summary>
    private void SpinOut()
    {
        if (!spinningOut)
        {
            canDrive = false;
            spinningOut = true;
            DriftDrop();
            StartSpinOutTime();
        }
    }

    /// <summary>
    /// Spins the model. Uses the outBack easing function to overshoot slightly, then correct.
    /// Simultaneously rocks the model side to side. Once done, returns the ability to drive.
    /// </summary>
    /// <returns>IEnumerator boilerplate</returns>
    // This scooter is off its moving platform: the platform stops carrying it
    void LeavePlatform()
    {
        if (currentMovingPlatform != null && movingPlatformIndex >= 0)
            currentMovingPlatform.RemoveFromScooterList(movingPlatformIndex);
        currentMovingPlatform = null;
        movingPlatformIndex = -1;
    }

    private IEnumerator SpinOutTime()
    {
        scooterModel.parent.DOComplete(); //make sure nothing's in the wrong place
        float tweenTime = 1.0f;

        Tween spinning = scooterModel.parent.DORotate(new Vector3(scooterModel.parent.rotation.x, 360, scooterModel.parent.rotation.z), tweenTime, RotateMode.LocalAxisAdd);
        spinning.SetEase(Ease.OutBack); //an easing function which dictates a steep climb, slight overshoot, then gradual correction

        Tween rocking = scooterModel.DOShakeRotation(tweenTime, new Vector3(10, 0, 0), 10, 90, true, ShakeRandomnessMode.Harmonic); //rocks the scooter around its long axis

        yield return spinning.WaitForCompletion();

        // Driving comes back only if nothing else holds it (the results freeze, a respawn)
        canDrive = !isFrozen && (respawn == null || !respawn.IsRespawning);
        spinningOut = false;
        scooterModel.parent.localEulerAngles = new Vector3(scooterModel.rotation.x, 90, scooterModel.rotation.z); //prevents the model from misaligning
    }

    /// <summary>
    /// Both were boosting: they go through each other (BoostThrough), and the pad feels it. The clash bursts between them
    /// </summary>
    /// <param name="opponent">The other person in the collision</param>
    private void BallClash(OrderHandler opponent)
    {
        if (phasing)
            return;

        if (rumble != null)
            rumble.Play(HapticKind.Clash);
    }

    /// <summary>
    /// Bounces the player off in the opposite direction of a given point
    /// </summary>
    /// <param name="oppositePoint">The point to move away from</param>
    /// <param name="force">The force of the bounce</param>
    /// <param name="spark">Optional parameter for whether the bounce generates sparks. Defaults to true</param>
    public void BounceOff(Vector3 oppositePoint, float force, bool spark = true)
    {
        Vector3 difference = (sphereBody.position - oppositePoint).normalized;
        difference.y = 0.15f;
        difference.Normalize();

        sphereBody.AddForce(difference * force, ForceMode.Impulse);
        PeterSparker.Instance.CreateImpactFromCollider(sphereCollider, oppositePoint);
    }

    /// <summary>
    /// Online: another machine's player bumped this one (OnlineBumps): pushed away from them, as hard as the host says.
    /// </summary>
    public void PushFrom(Vector3 bumperPosition, float force)
    {
        Vector3 away = sphereBody.position - bumperPosition;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f)
            return;

        sphereBody.AddForce(away.normalized * force, ForceMode.Impulse);
        // This player was the one hit: they feel it, by how hard (their own ball felt the touch as a bump: HapticImpacts)
        if (rumble != null)
            rumble.Play(HapticKind.BumpVictim, HapticRules.PushScale(force, clashForce));
    }

    // A steal's camera kick, harder for the player who was robbed (the pad's shakes are HapticRules': Steal, Robbed)
    const float STEAL_KICK = 3f;
    const float ROBBED_KICK = 6f;

    /// <summary>
    /// This player stole an order, or was robbed of one: their pad shakes and their camera kicks (StealCallout). Rumble
    /// and Reduce motion switch them off (Comfort). A player with no pad or camera here feels nothing
    /// </summary>
    public void StealJolt(bool robbed)
    {
        if (rumble != null)
            rumble.Play(robbed ? HapticKind.Robbed : HapticKind.Steal);
        if (orbitalCamera != null)
            orbitalCamera.Kick(Comfort.Kick(robbed ? ROBBED_KICK : STEAL_KICK));
    }

    // The last time the scooter touched a boost pad, and when its latest crossing began (negative: never)
    float lastPadTouch = -1f;
    float padCrossedAt = -1f;

    /// <summary>
    /// The scooter touched a boost pad at this time. True when that began a new crossing (DrivingFeedbackRules), which
    /// starts the speed line burst; false for every physics step after it while the scooter stays on pads
    /// </summary>
    internal bool TouchPad(float now)
    {
        bool crossing = DrivingFeedbackRules.NewCrossing(lastPadTouch, now);
        lastPadTouch = now;
        if (crossing)
            padCrossedAt = now;
        return crossing;
    }

    /// <summary>Whether a boost pad crossing began lately enough for the speed lines to be at boost strength</summary>
    internal bool PadBursting(float now)
    {
        return DrivingFeedbackRules.Bursting(padCrossedAt, now);
    }

    /// <summary>The scooter crossed a boost pad: one short, light shake of the pad. Rumble off, or no rumbler: nothing</summary>
    public void PadJolt()
    {
        if (rumble != null)
            rumble.Play(HapticKind.PadBoost);
    }

    /// <summary>A rival is boosting straight at this player (RivalWarning): a short, light shake of their pad. Nothing without a rumbler</summary>
    public void WarnJolt()
    {
        if (rumble != null)
            rumble.Play(HapticKind.Warn);
    }

    /// <summary>
    /// Changes speed line value based on speed and boosting state
    /// </summary>
    private void ControlSpeedLines()
    {
        if (boosting)
        {
            speedLineValue = 0.8f;
            SetSpeedLines(speedLineValue);

            if (orbitalCamera != null)
                orbitalCamera.BoostFOV(orbitalCamera.maxFOV);
        }
        else
        {
            float clampedSpeedLineValue = RangeMutations.Map_Linear(currentVelocity, 23, 30, 1, 0.85f);
            clampedSpeedLineValue = Mathf.Clamp(clampedSpeedLineValue, 0.85f, 1f);

            // A CPU driver has no view to widen
            if (orbitalCamera != null)
            {
                float clampedFOVValue = RangeMutations.Map_Linear(currentVelocity, 30, 40, 60f, orbitalCamera.maxFOV);
                clampedFOVValue = Mathf.Clamp(clampedFOVValue, 60f, orbitalCamera.maxFOV);

                // Reduce motion keeps the view as it is at any speed (Comfort)
                orbitalCamera.passInFOV = Comfort.TargetFov(true, clampedFOVValue, 60f);
            }

            // Just over a boost pad the lines show at boost strength, though the view stays as the speed has it
            speedLineValue = PadBursting(Time.time) ? 0.8f : clampedSpeedLineValue;
            SetSpeedLines(speedLineValue);
        }
    }

    static readonly int SpeedLinesRemap = Shader.PropertyToID("_SpeedLinesRemap");
    float shownSpeedLines = float.NaN;

    // The view swaps what it draws while phasing; a CPU driver has no view
    void SwapRendering(bool phasing)
    {
        if (cameraResizer != null)
            cameraResizer.SwapCameraRendering(phasing);
    }

    // The speed lines' strength, written to their material only when it changes (every frame otherwise)
    void SetSpeedLines(float value)
    {
        value = Comfort.SpeedLines(value); // none with Reduce motion on
        if (value == shownSpeedLines)
            return;

        shownSpeedLines = value;
        if (speedLinesMain != null) // a CPU driver has no view
            speedLinesMain.SetFloat(SpeedLinesRemap, value);
    }

    /// <summary>
    /// Freezes the ball's rigidbody and prevents it from driving
    /// </summary>
    /// <param name="toFreeze">True for freeze, False for unfreeze</param>
    /// <param name="resetBoost">True to reset boost as part of freezing/unfreezing</param>
    /// <param name="freezeY">True to freeze Y for the results freezeframe</param>
    public void FreezeBall(bool toFreeze, bool resetBoost = true, bool freezeY = false)
    {


        if (sphereBody == null)
            return;

        DriftDrop(true);
        driftTier = 0;
        sphereBody.velocity = Vector3.zero;
        sphereBody.angularVelocity = Vector3.zero;

        canDrive = !toFreeze;

        sphereBody.constraints = toFreeze ? RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ : RigidbodyConstraints.None;

        if (freezeY && toFreeze)
            sphereBody.constraints = RigidbodyConstraints.FreezePositionY;

        isFrozen = toFreeze;

        if (resetBoost)
        {
            ResetBoost();
        }
        else if (boostActiveCoroutine != null || endBoostCoroutine != null)
        {
            StopBoostActive();
            StopEndBoost();

            KillWheelie();
            checkPhaseStatus = true;
            boosting = false;
            wheelying = false;
            if (phaseType == PhaseType.AtAllTimes)
                SwapRendering(false);
            
            StartBoostCooldown();
        }


    }

    /// <summary>
    /// Automatically starts a boost. Used for results freezeframe.
    /// </summary>
    public void AutoBoost()
    {
        FreezeBall(false);
        StartBoostActive();
    }

    /// <summary>
    /// Sets the speed lines material for the player, which allows us to change during gameplay
    /// </summary>
    public void SetSpeedLinesMaterial(int playerIndex)
    {
        speedLinesMain = potentialPlayerSpeedLineMaterials[playerIndex - 1];
        shownSpeedLines = Comfort.SpeedLines(speedLineValue); // a new material: SetSpeedLines writes changes from here
        speedLinesMain.SetFloat(SpeedLinesRemap, shownSpeedLines);
    }

    /// <summary>A mode's extra engine for this scooter (Hot Potato's holder: TimedModeRules.POTATO_FORCE), 1 otherwise</summary>
    internal float ModeForce = 1f;

    /// <summary>
    /// This scooter's handling as the look-ahead model (ScooterModel) needs it: the serialized values, the match's speed and
    /// turn scales, and the golden order and Mother Lode slowdowns as they are right now. Safe to call every frame.
    /// Drag reads 0 before Start() has run (startingDrag is taken from the ball there). BoostRecharge is the live
    /// boostRechargeTime, which SetBoostModifier already swaps for the hands-full time while an order is held
    /// </summary>
    public ScooterTuning Tuning()
    {
        float speedScale = MatchPhysics.SpeedScale * ModeForce;
        float forceScale = speedScale;
        if (orderHandler != null)
        {
            if (orderHandler.HasGoldenOrder)
                forceScale *= goldenOrderMultiplier;
            if (orderHandler.CarryingLode)
                forceScale *= GoldRushRules.LODE_CARRY_FORCE;
        }

        return new ScooterTuning
        {
            AccelerationPower = accelerationPower,
            SteeringPower = steeringPower,
            BoostingSteerModifier = boostingSteerModifier,
            BoostPower = boostPower,
            BoostDuration = boostDuration,
            BoostRecharge = boostRechargeTime,
            DriftTurnScalar = driftTurnScalar,
            DriftTurnMinimum = driftTurnMinimum,
            DriftSidewaysScalar = driftSidewaysScalar,
            DriftBoostThreshold = driftBoostThreshold,
            DriftBoostMode = driftBoostMode,
            DriftBoost1 = driftBoost1,
            DriftBoost2 = driftBoost2,
            DriftBoost3 = driftBoost3,
            Drag = startingDrag,
            BoostingDrag = boostingDrag,
            SpeedScale = speedScale,
            ForceScale = forceScale,
            TurnScale = MatchPhysics.TurnScale,
        };
    }

    /// <summary>
    /// A mode's boost recharge for this scooter: the usual time times share (Hot Potato's holder recharges faster), or the
    /// usual time again with 1. Re-applied every frame by ModeVisuals, as dropping packages resets it
    /// </summary>
    internal void SetModeRecharge(float share)
    {
        float currentElapsedTimeRatio = boostElapsedTime / boostTimerMaxTime;
        boostRechargeTime = boostRechargeTimeSet * share;
        RechargeSlowed = share > 1f;
        SetBoostRatio(currentElapsedTimeRatio);
    }

    /// <summary>
    /// Sets the boost modifier based on whether or not the player is holding something.
    /// </summary>
    /// <param name="holdingPackage">Status of the player's inventory</param>
    public void SetBoostModifier(bool holdingPackage)
    {
        float currentElapsedTimeRatio = boostElapsedTime / boostTimerMaxTime;
        boostRechargeTime = holdingPackage ? handsFullBoostRechargeTime : boostRechargeTimeSet;
        RechargeSlowed = holdingPackage;
        SetBoostRatio(currentElapsedTimeRatio);
    }

    /// <summary>
    /// Sets the boost modifier to a set value. Will add that value if add is true.
    /// </summary>
    /// <param name="mod">Modifier value</param>
    public void HardCodeBoostModifier(float mod)
    {
        float currentElapsedTimeRatio = boostElapsedTime / boostTimerMaxTime;
        boostRechargeTime = mod;
        RechargeSlowed = mod > boostRechargeTimeSet;
        SetBoostRatio(currentElapsedTimeRatio);
    }

    private void SetBoostRatio(float ratio)
    {
        if (!boosting)
        {
            boostTimerMaxTime = boostRechargeTime;
            boostElapsedTime = ratio * boostTimerMaxTime;
        }
    }

    private void StartBoostActive()
    {
        boostActiveCoroutine = BoostActive();
        StartCoroutine(boostActiveCoroutine);
    }
    private void StopBoostActive()
    {
        if (boostActiveCoroutine != null)
        {
            StopCoroutine(boostActiveCoroutine);
            boostActiveCoroutine = null;
        }
    }

    private void StopBoostCooldown()
    {
        if (boostCooldownCoroutine != null)
        {
            StopCoroutine(boostCooldownCoroutine);
            boostCooldownCoroutine = null;
        }
    }

    private void StartEndBoost(Tween wheelie = null, Tween wheelieEnd = null)
    {
        Tween w = wheelie == null ? null : wheelie;
        Tween wE = wheelieEnd == null ? null : wheelieEnd;

        endBoostCoroutine = EndBoost(w, wE);
        StartCoroutine(endBoostCoroutine);
    }
    private void StopEndBoost()
    {
        if (endBoostCoroutine != null)
        {
            StopCoroutine(endBoostCoroutine);
            endBoostCoroutine = null;
        }
    }

    private void StartSpinOutTime()
    {
        spinOutTimeCoroutine = SpinOutTime();
        StartCoroutine(spinOutTimeCoroutine);
    }
    private void StartBrakeCheck()
    {
        brakeCheckCoroutine = BrakeCheck();
        StartCoroutine(brakeCheckCoroutine);
    }
    private void StopBrakeCheck()
    {
        if (brakeCheckCoroutine != null)
        {
            StopCoroutine(brakeCheckCoroutine);
            brakeCheckCoroutine = null;
        }
        brakeChecking = false;
    }

    private void StartSlowdownImmunity()
    {
        StopSlowdownImmunity();
        slowdownImmunityCoroutine = SlowdownImmunity();
        StartCoroutine(slowdownImmunityCoroutine);
    }
    private void StopSlowdownImmunity()
    {
        if (slowdownImmunityCoroutine != null)
        {
            StopCoroutine(slowdownImmunityCoroutine);
            slowdownImmunityCoroutine = null;
        }
    }

    private void StartCoyoteTime()
    {
        StopCoyoteTime();
        coyoteTimeCoroutine = CoyoteTime();
        StartCoroutine(coyoteTimeCoroutine);
    }
    private void StopCoyoteTime()
    {
        if (coyoteTimeCoroutine != null)
        {
            StopCoroutine(coyoteTimeCoroutine);
            coyoteTimeCoroutine = null;
            coyoteing = false;
        }
    }
}
