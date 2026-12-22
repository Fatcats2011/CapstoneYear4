using UnityEngine;

/// <summary>
/// The results stage's standing crowd (ResultsStage): the players' own ghosts off their scooters, in two groups either
/// side of the podium, facing it. Each mood moves them about their resting pose: waiting they sway and bob; leaning in
/// they tip towards the stage and hold still; cheering they hop, higher and faster for the big cheer. The members also
/// take the mood with the ghost's own animations (PlayerAnimator's end-screen poses; it has no standing idle, so the
/// clap stands in for one): a slow clap waiting, hands held up near still leaning in, clapping in the cheer, the hooray
/// in the big cheer. Members are the crowd's own; guests are a scene's own characters standing with it (the mansion's
/// mayor and first lady, who keep their own animation): only their transforms are touched. Rest puts every one back
/// where it stood
/// </summary>
public class ResultsCrowd : MonoBehaviour
{
    // The ghost's poses: its animator's states, and the End Status each is held by (TitleActor's HOORAY and CLAP)
    const int CLAP = 3, HOORAY = 1;
    static readonly int CLAP_STATE = Animator.StringToHash("End Screen Clapping");
    static readonly int HOORAY_STATE = Animator.StringToHash("End Screen Hooray");

    // How fast each mood plays its pose: a slow clap waiting, nearly held leaning in, brisk in the cheer
    const float WAIT_CLAP_SPEED = 0.45f;
    const float LEAN_CLAP_SPEED = 0.08f;
    const float CHEER_CLAP_SPEED = 1.3f;
    const float HOORAY_SPEED = 1f;

    /// <summary>Seconds one pose blends into the next</summary>
    const float POSE_BLEND = 0.3f;

    /// <summary>Each member starts its clap this far (a share of the clip) after the one before, so they never clap as one</summary>
    const float POSE_STAGGER = 0.37f;

    // Waiting: a slow sway (degrees about the up axis) and bob (metres), each member at its own phase
    const float SWAY_DEGREES = 6f;
    const float SWAY_SPEED = 1.1f;
    const float BOB_HEIGHT = 0.08f;
    const float BOB_SPEED = 1.7f;

    // Leaning in: tipped towards the stage
    const float LEAN_DEGREES = 14f;

    // Cheering: hops (metres high, hops a second); the big cheer hops higher and faster
    const float HOP_HEIGHT = 0.35f;
    const float HOP_SPEED = 2.2f;
    const float BIG_HOP_HEIGHT = 0.7f;
    const float BIG_HOP_SPEED = 3f;

    /// <summary>How quickly one mood blends into the next (per second)</summary>
    const float BLEND_SPEED = 4f;

    [Tooltip("The crowd's own ghosts")]
    [SerializeField] Transform[] members;
    [Tooltip("A scene's own characters that stand with the crowd")]
    [SerializeField] Transform[] guests;

    CrowdMood mood = CrowdMood.Waiting;
    Transform[] everyone;
    Vector3[] restPositions;
    Quaternion[] restRotations;
    Vector3[] restLocalPositions;     // the same, as their own values: Rest puts back exactly these
    Quaternion[] restLocalRotations;
    Animator[] poses;                 // each member's ghost's animator (null: none)
    float lean, hop, hopSpeed = HOP_SPEED, sway = 1f; // the blended amount of each movement

    /// <summary>The mood the crowd is in</summary>
    public CrowdMood Mood => mood;

    /// <summary>The crowd's own ghosts and the scene's guests (tests)</summary>
    internal Transform[] Members => members;
    internal Transform[] Guests => guests;

    /// <summary>Puts the crowd in a mood: it blends into it over a moment</summary>
    public void Set(CrowdMood mood)
    {
        Remember();
        this.mood = mood;
        Pose(mood);
    }

    // Each member's ghost into the mood's pose: blended from the pose it holds, or straight in, each at its own point
    // in the clip, when it holds none of the crowd's (just shown, its animator is back on its driving pose). Run every
    // frame too, so a ghost whose animator wasn't ready when the mood came catches up at once
    void Pose(CrowdMood mood)
    {
        bool hooray = mood == CrowdMood.BigCheer;
        int state = hooray ? HOORAY_STATE : CLAP_STATE;
        float speed = hooray ? HOORAY_SPEED : mood == CrowdMood.Cheer ? CHEER_CLAP_SPEED : mood == CrowdMood.LeanIn ? LEAN_CLAP_SPEED : WAIT_CLAP_SPEED;
        for (int i = 0; i < poses.Length; i++)
        {
            Animator animator = poses[i];
            if (animator == null || !animator.isActiveAndEnabled || !animator.isInitialized)
                continue;
            animator.SetInteger(HashReference._endStatusFloat, hooray ? HOORAY : CLAP);
            animator.speed = speed;
            int holding = animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
            if (holding != CLAP_STATE && holding != HOORAY_STATE)
                animator.Play(state, 0, i * POSE_STAGGER % 1f);
            else if (holding != state && !animator.IsInTransition(0))
                animator.CrossFadeInFixedTime(state, POSE_BLEND, 0);
        }
    }

    /// <summary>Everyone back where they stood, waiting</summary>
    public void Rest()
    {
        if (everyone == null)
            return;
        for (int i = 0; i < everyone.Length; i++)
            if (everyone[i] != null)
            {
                everyone[i].localPosition = restLocalPositions[i];
                everyone[i].localRotation = restLocalRotations[i];
            }
        mood = CrowdMood.Waiting;
        lean = hop = 0f;
        sway = 1f;
        Pose(mood);
    }

    // Where everyone stands before they first move
    void Remember()
    {
        if (everyone != null)
            return;
        int count = (members?.Length ?? 0) + (guests?.Length ?? 0);
        everyone = new Transform[count];
        restPositions = new Vector3[count];
        restRotations = new Quaternion[count];
        restLocalPositions = new Vector3[count];
        restLocalRotations = new Quaternion[count];
        poses = new Animator[members?.Length ?? 0];
        for (int i = 0; i < poses.Length; i++)
            poses[i] = members[i] != null ? members[i].GetComponentInChildren<Animator>(true) : null;
        int n = 0;
        foreach (Transform[] group in new[] { members, guests })
        {
            if (group == null)
                continue;
            foreach (Transform one in group)
            {
                everyone[n] = one;
                if (one != null)
                {
                    restPositions[n] = one.position;
                    restRotations[n] = one.rotation;
                    restLocalPositions[n] = one.localPosition;
                    restLocalRotations[n] = one.localRotation;
                }
                n++;
            }
        }
    }

    void Update()
    {
        Remember();
        Pose(mood);
        float blend = 1f - Mathf.Exp(-BLEND_SPEED * Time.deltaTime);
        bool cheering = mood == CrowdMood.Cheer || mood == CrowdMood.BigCheer;
        lean = Mathf.Lerp(lean, mood == CrowdMood.LeanIn ? 1f : 0f, blend);
        hop = Mathf.Lerp(hop, mood == CrowdMood.BigCheer ? BIG_HOP_HEIGHT : cheering ? HOP_HEIGHT : 0f, blend);
        hopSpeed = Mathf.Lerp(hopSpeed, mood == CrowdMood.BigCheer ? BIG_HOP_SPEED : HOP_SPEED, blend);
        sway = Mathf.Lerp(sway, mood == CrowdMood.Waiting ? 1f : 0f, blend);

        float time = Time.time;
        for (int i = 0; i < everyone.Length; i++)
        {
            Transform one = everyone[i];
            if (one == null)
                continue;
            float phase = i * 1.37f; // each at its own point in the cycle
            Vector3 towardsStage = transform.position - restPositions[i];
            towardsStage.y = 0f;
            Vector3 tipAxis = towardsStage.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, towardsStage.normalized) : Vector3.right;

            float up = Mathf.Sin(time * BOB_SPEED + phase) * BOB_HEIGHT * sway
                       + Mathf.Abs(Mathf.Sin(time * hopSpeed * Mathf.PI + phase)) * hop;
            Quaternion turn = Quaternion.AngleAxis(Mathf.Sin(time * SWAY_SPEED + phase) * SWAY_DEGREES * sway, Vector3.up)
                              * Quaternion.AngleAxis(LEAN_DEGREES * lean, tipAxis);
            one.SetPositionAndRotation(restPositions[i] + Vector3.up * up, turn * restRotations[i]);
        }
    }
}
