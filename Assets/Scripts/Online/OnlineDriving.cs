using UnityEngine;

/// <summary>
/// Online, every frame:
/// - This machine's scooter goes into its OnlineScooter.
/// - Every other machine's OnlineScooter moves that player's RemoteAvatar: its pose, plus its boost trail, skid marks,
///   drift sparks and rider, hidden while its owner's rider is (BallDriving.ShowRemote). It waits where it is until its
///   owner has shared a pose. Not during the results: each machine's reveal places every ball (ResultsReveal), and
///   every other machine's rider stands at rest (shown, on the ground, not boosting, drifting or phasing) from the
///   moment the results come, before any reveal takes its ball, whatever its owner shares. Following resumes with the
///   next state.
/// It runs after everything else. So it sends this machine's scooter as the frame left it, and shows the others after
/// Netcode moved their proxies. OnlineGame adds it. See docs/online.md
/// </summary>
[DefaultExecutionOrder(1000)]
public class OnlineDriving : MonoBehaviour
{
    /// <summary>How much of the gap the rider's shown speed closes each frame</summary>
    const float SPEED_SMOOTHING = 0.2f;

    /// <summary>The fastest speed the rider shows (a jump isn't speed)</summary>
    const float TOP_SPEED = 60f;

    /// <summary>How another machine's rider shows during the results: shown, on the ground, not boosting, drifting or phasing</summary>
    static readonly DriveFlags AT_REST = new DriveFlags(false, false, false, 0, true, false);

    OnlineSession session;

    public void Begin(OnlineSession onlineSession)
    {
        session = onlineSession;
    }

    void OnEnable()
    {
        if (GameManager.Instance != null)
            GameManager.Instance.StateApplied += OnStateApplied;
    }

    void OnDisable()
    {
        if (GameManager.Instance != null)
            GameManager.Instance.StateApplied -= OnStateApplied;
    }

    // The results: every other machine's rider at rest at once. StateApplied comes before OnSwapResults, so before any
    // reveal takes a ball (its collider off): a rider shown later would turn its ball's collider back on under the reveal.
    // A rider hidden for a respawn would otherwise stay hidden: its Respawn is off here (RemoteAvatar), and its owner's
    // shown-again pose comes after the results
    void OnStateApplied(GameState state)
    {
        if (state == GameState.Results)
            RestRemoteRiders();
    }

    void LateUpdate()
    {
        PlayerInstantiate players = PlayerInstantiate.Instance;
        if (session == null || players == null)
            return;

        // During the results each machine's reveal places every ball: another machine's pose moves nothing here then,
        // and its rider stays at rest
        GameManager game = GameManager.Instance;
        bool inResults = game != null && game.MainState == GameState.Results;

        foreach (OnlineScooter scooter in session.Scooters)
        {
            int seat = scooter.Seat;
            if (seat < 0 || seat >= Constants.MAX_PLAYERS)
                continue;

            PlayerSlot slot = players.Roster[seat];
            if (slot == null)
                continue; // nobody in that seat here yet (this machine's player may be moving into it)

            BallDriving driving = DrivingOf(seat, slot.Player);
            if (scooter.IsOwner)
            {
                if (slot.IsLocal || slot.IsBot)
                    scooter.Share(ScooterPose.Read(driving), driving.Flags);
            }
            else if (!slot.IsLocal && !slot.IsBot && inResults)
                Rest(scooter, driving);
            else if (!slot.IsLocal && !slot.IsBot && scooter.HasPose)
                Show(scooter, driving);
        }
    }

    // Every other machine's rider at rest, where it stands
    void RestRemoteRiders()
    {
        PlayerInstantiate players = PlayerInstantiate.Instance;
        if (session == null || players == null)
            return;

        foreach (OnlineScooter scooter in session.Scooters)
        {
            int seat = scooter.Seat;
            if (seat < 0 || seat >= Constants.MAX_PLAYERS)
                continue;

            PlayerSlot slot = players.Roster[seat];
            if (slot == null)
                continue;

            if (!scooter.IsOwner && !slot.IsLocal && !slot.IsBot)
                Rest(scooter, driving: DrivingOf(seat, slot.Player));
        }
    }

    // Another machine's rider at rest where it stands: shown, no wisp, no boost, drift or phase. Its ball isn't moved
    static void Rest(OnlineScooter scooter, BallDriving driving)
    {
        scooter.ShownSpeed = 0f;
        driving.ShowRemote(AT_REST, 0f);
    }

    // Each seat's BallDriving, and the player object it was found on: looked up again only when the seat's player changes
    readonly BallDriving[] drivings = new BallDriving[Constants.MAX_PLAYERS];
    readonly GameObject[] drivingOwners = new GameObject[Constants.MAX_PLAYERS];

    BallDriving DrivingOf(int seat, GameObject player)
    {
        if (drivingOwners[seat] != player || drivings[seat] == null)
        {
            drivings[seat] = player.GetComponentInChildren<BallDriving>(true);
            drivingOwners[seat] = player;
        }

        return drivings[seat];
    }

    // Another machine's scooter, where its owner has it, doing what it does
    static void Show(OnlineScooter scooter, BallDriving driving)
    {
        ScooterPose pose = scooter.Pose;

        // Another machine could send any pose: one no game could have is skipped, and the last good one stays
        if (!NetChecks.Sane(pose))
            return;
        float speed = 0f;
        if (scooter.Shown && Time.deltaTime > 0f)
            speed = Mathf.Min(Vector3.Distance(scooter.ShownBall, pose.Ball) / Time.deltaTime, TOP_SPEED);
        scooter.ShownSpeed = Mathf.Lerp(scooter.ShownSpeed, speed, SPEED_SMOOTHING);
        scooter.ShownBall = pose.Ball;
        scooter.Shown = true;

        ScooterPose.Apply(driving, pose);
        driving.ShowRemote(scooter.Flags, scooter.ShownSpeed);
    }
}
