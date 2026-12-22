using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays a reveal (RevealRules.Plan) on the results stage, its camera and the players' cards, one beat after another:
/// the ghosts wait in a row in front of the dark podium; a spotlight roams the row, stops on the lowest place, and that
/// ghost goes in a poof and rises through its lit step as its card pops up; then the next; the last ones step forward
/// (left to right as they waited, onto the ground in front of the stand-off's steps: RevealRules.Front, so where they
/// stand says nothing of who won) and stand off under a roaming light each, their cards up under them, alike, scores
/// hidden (when close: TOO CLOSE TO CALL and every score counting up as one); then the winners burst onto the top step,
/// the rest a moment later, each card slides under its own step, every score shows, confetti, and
/// the camera pushes in on the winner and eases back to the group. At the Hold beat the awards fill in and done is called.
/// While it runs the reveal owns each ball (kinematic, placed every frame); Stop gives them back as they were, and the
/// camera's Animator. Each machine plays it from the same final scores, so nothing is sent online.
/// See docs/superpowers/specs/2026-12-20-results-stage-design.md
/// </summary>
public class ResultsReveal : MonoBehaviour
{
    /// <summary>Seconds the spotlight roams the waiting row at a reveal before it stops on the players</summary>
    public const float ROAM = 0.8f;

    /// <summary>A ghost's way to its step: it sinks out of the row, then rises up through its step</summary>
    public const float SINK = 0.2f, RISE = 0.3f;

    /// <summary>How far below the ground (and its step's top) a ghost is while it passes between them, in metres</summary>
    public const float UNDER = 3f;

    /// <summary>At the winner's beat the rest of the stand-off goes up this long after the winners</summary>
    public const float THEN_THE_REST = 0.3f;

    /// <summary>The stand-off's lights hold still on the finalists for its last this many seconds</summary>
    public const float LIGHTS_HOLD = 0.5f;

    /// <summary>At the winner's beat the camera is on (or going to) the Winner mark this long, getting there in PUSH_EASE</summary>
    public const float PUSH_IN = 0.6f;
    const float PUSH_EASE = 0.3f;

    /// <summary>
    /// At the stand-off the finalists glide out of the row to the ground in front of their front spots (RevealRules.Front)
    /// in this many seconds, so the cards can stand under them
    /// </summary>
    public const float STAND_OFF_GLIDE = 0.4f;

    /// <summary>At the winner's beat a finalist's card slides from under its front spot to under its own step in this many seconds</summary>
    public const float CARD_SLIDE = 0.3f;

    /// <summary>A close stand-off's scores stall at this share of the lowest one (ResultsAwardsView.CountUp)</summary>
    public const float COUNT_STALL = 0.9f;

    // The roaming lights' sweeps along the row, a second; slower when it's close
    const float SWEEPS = 1.4f;
    const float CLOSE_SWEEPS = 0.6f;
    static readonly Color POOF = new Color(1f, 0.85f, 0.45f);

    ResultsStage stage;
    Camera cam;
    ResultsAwardsView cards;
    RevealPlan plan;
    Func<int, Rigidbody> ballOf;
    Action<int> arrived;
    Action done;

    Animator camAnimator;
    bool animatorWas;
    // Each ball it holds, as it was: kinematic or not, and its colliders on or off (off while held, so passing under the
    // ground or through a step never sets off the water's respawn, nor bumps anyone)
    struct Held { public bool Kinematic; public Collider[] Colliders; public bool[] Enabled; }
    readonly Dictionary<Rigidbody, Held> held = new Dictionary<Rigidbody, Held>();

    int[] counting = new int[0];    // the players whose scores count up in a close stand-off (none: no count)
    string ticked = "";             // what their scores read when a tick last sounded (they all read the same)
    int[] row;          // each player's place in the waiting row
    RevealSpot[] front; // where each player stands forward in the stand-off (RevealRules.Front)
    float[] leaves;     // when each player leaves the row for its step (MaxValue: not yet)
    bool[] cardUp;      // whether each player's card is up
    bool[] gone;        // left the match: their ball is never touched again
    RevealBeat beat;    // the beat playing
    int next;           // the next beat to begin
    float clock;
    bool finished, stopped;

    struct Timed { public float At; public Action Act; }
    readonly List<Timed> pending = new List<Timed>();

    float settleAt, settleLength, winnerAt;
    float standOffAt = float.MaxValue; // when the stand-off begins (MaxValue: there is none)
    // The stand-off's players (the Winner beat's), from the left of the row: each has the roaming light of its index,
    // so the lights move the same whoever wins
    int[] finalists = new int[0];

    /// <summary>Whether the Hold beat has begun</summary>
    public bool Done => finished;

    /// <summary>Seconds since the reveal began</summary>
    public float Clock => clock;

    /// <summary>What it plays</summary>
    internal RevealPlan Plan => plan;

    /// <summary>Each player's place in the waiting row, from the left (tests)</summary>
    internal int[] Row => row;

    /// <summary>
    /// Starts the reveal now (its Open beat at once). ballOf gives each finishing index's ball, null when that player is
    /// gone; arrived is called as each ghost lands on its step; done as the Hold beat begins
    /// </summary>
    public static ResultsReveal Run(ResultsStage stage, Camera camera, ResultsAwardsView cards, RevealPlan plan,
        Func<int, Rigidbody> ballOf, Action<int> arrived, Action done)
    {
        GameObject made = new GameObject("Results Reveal");
        made.transform.SetParent(stage.transform, false); // it goes with the stage's scene
        ResultsReveal reveal = made.AddComponent<ResultsReveal>();
        reveal.stage = stage;
        reveal.cam = camera;
        reveal.cards = cards;
        reveal.plan = plan;
        reveal.ballOf = ballOf;
        reveal.arrived = arrived;
        reveal.done = done;

        // The camera moves from mark to mark here, not by its old animation
        reveal.camAnimator = camera != null ? camera.GetComponent<Animator>() : null;
        if (reveal.camAnimator != null)
        {
            reveal.animatorWas = reveal.camAnimator.enabled;
            reveal.camAnimator.enabled = false;
        }

        int players = plan.Spots.Length;
        reveal.row = plan.Row != null && plan.Row.Length == players ? plan.Row : Identity(players);
        reveal.front = plan.Front != null && plan.Front.Length == players ? plan.Front : plan.Spots;
        reveal.leaves = new float[players];
        reveal.cardUp = new bool[players];
        reveal.gone = new bool[players];
        for (int i = 0; i < players; i++)
            reveal.leaves[i] = float.MaxValue;
        foreach (RevealBeat beat in plan.Beats)
        {
            if (beat.Kind == RevealBeatKind.Settle)
            {
                reveal.settleAt = beat.At;
                reveal.settleLength = beat.Length;
            }
            else if (beat.Kind == RevealBeatKind.StandOff)
                reveal.standOffAt = beat.At;
            else if (beat.Kind == RevealBeatKind.Winner)
            {
                reveal.winnerAt = beat.At;
                reveal.finalists = (int[])beat.Who.Clone();
            }
        }
        int[] along = reveal.row;
        Array.Sort(reveal.finalists, (a, b) => along[a].CompareTo(along[b]));

        reveal.Step(0f);
        return reveal;
    }

    // Where each player waits when a plan has no row: in finishing order (only a plan built by hand lacks one)
    static int[] Identity(int players)
    {
        int[] row = new int[players];
        for (int i = 0; i < players; i++)
            row[i] = i;
        return row;
    }

    void Update()
    {
        Step(Time.deltaTime);
    }

    /// <summary>The reveal moves on by this many seconds: every beat and moment due begins, in order</summary>
    internal void Step(float deltaTime)
    {
        if (stopped)
            return;
        if (stage == null)
        {
            Stop();
            return;
        }
        clock += deltaTime;

        // The beats and the moments within them, in time order
        while (true)
        {
            float beatAt = next < plan.Beats.Length ? plan.Beats[next].At : float.MaxValue;
            int due = -1;
            for (int i = 0; i < pending.Count; i++)
            {
                if (due < 0 || pending[i].At < pending[due].At)
                    due = i;
            }
            float dueAt = due >= 0 ? pending[due].At : float.MaxValue;
            if (Mathf.Min(beatAt, dueAt) > clock)
                break;
            if (beatAt <= dueAt)
                Begin(plan.Beats[next++]);
            else
            {
                Action act = pending[due].Act;
                pending.RemoveAt(due);
                act();
            }
            if (stopped)
                return;
        }

        PlaceBalls();
        AimLights();
        Frame();
        TickCount();
    }

    // The count-up's tick: the cards' score is read, not the view told (every counting card shows the one number), and
    // a tick sounds whenever it reads differently than at the last (ResultsSound limits how fast they come)
    void TickCount()
    {
        if (counting.Length == 0 || !cards.Counting)
            return;
        // One card stands for all: Count writes the same number on every counted card
        string now = cards.Money(counting[0]);
        if (now == ticked)
            return;
        ticked = now;
        stage.Cue(ResultsCue.Tick);
    }

    void At(float time, Action act)
    {
        pending.Add(new Timed { At = time, Act = act });
    }

    void Begin(RevealBeat beat)
    {
        this.beat = beat;
        switch (beat.Kind)
        {
            case RevealBeatKind.Open:
                stage.Crowd(CrowdMood.Waiting);
                stage.Cue(ResultsCue.Murmur);
                stage.Cue(ResultsCue.DrumRoll);
                for (int step = 0; step < Constants.MAX_PLAYERS; step++)
                    stage.LightStep(step, false);
                break;

            case RevealBeatKind.Reveal:
            {
                int[] who = beat.Who;
                float leave = beat.At + ROAM;
                At(leave, () =>
                {
                    // Someone gone before their beat has none: no poof, no card (the time stays, so the length does)
                    bool anyone = false;
                    foreach (int i in who)
                    {
                        if (!Here(i))
                            continue;
                        anyone = true;
                        Leave(i, leave, false);
                        cards.Reveal(i, true);
                        cardUp[i] = true;
                    }
                    if (anyone)
                        stage.Cue(ResultsCue.Spotlight);
                });
                At(leave + SINK + RISE, () =>
                {
                    bool anyone = false;
                    foreach (int i in who)
                    {
                        anyone |= leaves[i] != float.MaxValue && Here(i);
                        Land(i);
                    }
                    if (anyone)
                    {
                        stage.Crowd(CrowdMood.Cheer);
                        stage.Cue(ResultsCue.Cheer);
                    }
                });
                break;
            }

            case RevealBeatKind.StandOff:
            {
                // It runs for those still here; a card already up stays up, one gone before it never comes
                List<int> here = Present(beat.Who);
                foreach (int i in here)
                {
                    if (!cardUp[i])
                        cards.Reveal(i, false);
                    cardUp[i] = true;
                }
                if (here.Count > 0)
                    stage.Crowd(CrowdMood.LeanIn);
                if (plan.Close && here.Count >= 2)
                {
                    // Every finalist still here counts the one number
                    cards.TooClose(true);
                    counting = here.ToArray();
                    cards.CountUp(counting, beat.Length, COUNT_STALL);
                    ticked = "";
                    stage.Cue(ResultsCue.DrumSlow);
                }
                break;
            }

            case RevealBeatKind.Winner:
            {
                stage.Cue(ResultsCue.DrumStop);
                cards.TooClose(false);
                cards.FinishCount();
                counting = new int[0];
                foreach (int i in beat.Who)
                {
                    if (cardUp[i])
                        cards.ShowScore(i);
                    else if (Here(i))
                    {
                        cards.Reveal(i, true);
                        cardUp[i] = true;
                    }
                }
                // The winners first, then the rest of the stand-off
                float at = beat.At;
                foreach (int i in beat.Who)
                {
                    bool won = IsWinner(i);
                    float leave = won ? at : at + THEN_THE_REST;
                    if (won)
                        Leave(i, leave, true);
                    else
                    {
                        int one = i;
                        At(leave, () => Leave(one, leave, false));
                    }
                    int lands = i;
                    At(leave + SINK + RISE, () => Land(lands));
                }
                stage.Confetti(true);
                stage.Crowd(CrowdMood.BigCheer);
                stage.Cue(ResultsCue.Cymbal);
                stage.Cue(ResultsCue.BigCheer);
                if (SoundManager.Instance != null)
                    SoundManager.Instance.PlayResultsTheme();
                break;
            }

            case RevealBeatKind.Hold:
                cards.AwardsHeld = false;
                finished = true;
                done?.Invoke();
                break;
        }
    }

    // Whether a player is still here (their ball, taken on first sight; once gone, gone for good)
    bool Here(int player)
    {
        return Ball(player) != null;
    }

    // These players, without those gone
    List<int> Present(int[] players)
    {
        List<int> here = new List<int>();
        foreach (int i in players)
            if (Here(i))
                here.Add(i);
        return here;
    }

    bool IsWinner(int player)
    {
        return Array.IndexOf(plan.Winners, player) >= 0;
    }

    // A player leaves the row for its step (a poof where it stood), the step lit for it. Gone players are skipped
    void Leave(int player, float at, bool winner)
    {
        Rigidbody ball = Ball(player);
        if (ball == null)
            return;
        Handovers.Poof(Standing(player), POOF);
        leaves[player] = at;
        stage.LightStep(plan.Spots[player].Step, true, winner);
    }

    // A player has landed on its step: a poof there, and its acts begin
    void Land(int player)
    {
        Rigidbody ball = Ball(player);
        if (ball == null || leaves[player] == float.MaxValue)
            return;
        Handovers.Poof(stage.StepSpot(plan.Spots[player]), POOF);
        arrived?.Invoke(player);
    }

    // A player's ball, owned (kinematic) from the first time it's seen; null once they're gone, for good
    Rigidbody Ball(int player)
    {
        if (gone[player])
            return null;
        Rigidbody ball = ballOf != null ? ballOf(player) : null;
        if (ball == null)
        {
            gone[player] = true;
            return null;
        }
        if (!held.ContainsKey(ball))
        {
            Collider[] colliders = ball.GetComponents<Collider>();
            bool[] enabled = new bool[colliders.Length];
            for (int i = 0; i < colliders.Length; i++)
            {
                enabled[i] = colliders[i].enabled;
                colliders[i].enabled = false;
            }
            held[ball] = new Held { Kinematic = ball.isKinematic, Colliders = colliders, Enabled = enabled };
            ball.isKinematic = true;
            ball.transform.rotation = Quaternion.identity;
            // Its horns glow as softly as everyone's on the stage, even if it came after the stage opened
            stage.ToneDownHorns(ball.transform.parent != null ? ball.transform.parent.gameObject : ball.gameObject);
            // The scooter faces the audience (BallDriving turns the model; it follows the ball)
            BallDriving driving = ball.transform.parent != null ? ball.transform.parent.GetComponentInChildren<BallDriving>() : null;
            if (driving != null)
                driving.transform.rotation = stage.Facing;
        }
        return ball;
    }

    Vector3 WaitingSpot(int player)
    {
        return stage.WaitingSpot(row[player], row.Length);
    }

    bool IsFinalist(int player)
    {
        return Array.IndexOf(finalists, player) >= 0;
    }

    // Where a player stands before it leaves for its step: in the row, or once the stand-off begins (a finalist) gliding
    // forward to the ground in front of its front spot, eased, facing as the row does
    Vector3 Standing(int player)
    {
        if (clock < standOffAt || !IsFinalist(player))
            return WaitingSpot(player);
        return Vector3.Lerp(WaitingSpot(player), stage.InFront(front[player]), Ease((clock - standOffAt) / STAND_OFF_GLIDE));
    }

    /// <summary>
    /// The point of the world a player's card stands under now (ResultsMenu places the cards by it): a finalist's under
    /// its front spot from the stand-off, sliding to its own step at the winner's beat (CARD_SLIDE); everyone else's
    /// under its own step
    /// </summary>
    public Vector3 CardPoint(int player)
    {
        Vector3 step = stage.StepSpot(plan.Spots[player]);
        if (clock < standOffAt || !IsFinalist(player))
            return step;
        Vector3 forward = stage.InFront(front[player]);
        return clock < winnerAt ? forward : Vector3.Lerp(forward, step, Ease((clock - winnerAt) / CARD_SLIDE));
    }

    // Where a player's ball is now: in the row (or forward of it in the stand-off), sinking out of it, rising through its
    // step, or on it
    internal Vector3 PositionOf(int player)
    {
        float t = clock - leaves[player];
        Vector3 down = stage.transform.up * UNDER;
        if (t < 0f)
            return Standing(player);
        if (t < SINK)
        {
            Vector3 stood = Standing(player);
            return Vector3.Lerp(stood, stood - down, Ease(t / SINK));
        }
        Vector3 step = stage.StepSpot(plan.Spots[player]);
        if (t < SINK + RISE)
            return Vector3.Lerp(step - down, step, 1f - (1f - (t - SINK) / RISE) * (1f - (t - SINK) / RISE));
        return step;
    }

    void PlaceBalls()
    {
        for (int i = 0; i < row.Length; i++)
        {
            Rigidbody ball = Ball(i);
            if (ball != null)
                ball.transform.position = PositionOf(i);
        }
    }

    // The roaming spotlights: two along the row at a reveal; in the stand-off one per ghost, swinging across them and then
    // each holding on its own; from the winner's beat on, the winners' lights stay on and follow them up (a tie: every
    // light stays on), the rest go out (spec: "the lights snap to one ghost")
    void AimLights()
    {
        float into = clock - beat.At;
        bool[] lit = new bool[stage.RoamCount];
        if (beat.Kind == RevealBeatKind.Reveal && into < ROAM + SINK)
        {
            for (int light = 0; light < 2 && light < beat.Who.Length && light < lit.Length; light++)
            {
                if (!Here(beat.Who[light]))
                    continue; // no light roams onto someone gone
                Vector3 target = WaitingSpot(beat.Who[light]);
                Vector3 sweep = Sweep(into * SWEEPS + light * 0.5f);
                stage.Roam(light, Vector3.Lerp(sweep, target, Ease(Mathf.InverseLerp(ROAM * 0.45f, ROAM, into))), 1f);
                lit[light] = true;
            }
        }
        else if (beat.Kind == RevealBeatKind.StandOff && finalists.Length >= 2)
        {
            List<int> here = Present(finalists); // from the left of the row
            float still = Ease(Mathf.InverseLerp(beat.Length - LIGHTS_HOLD - 0.3f, beat.Length - LIGHTS_HOLD, into));
            float rate = plan.Close ? CLOSE_SWEEPS : SWEEPS;
            for (int light = 0; light < finalists.Length && light < lit.Length; light++)
            {
                if (!Here(finalists[light]))
                    continue; // a light each for those still here
                // Each swings across the finalists where they stand now (stepping forward), out of step with the others;
                // at the end each holds on its own one
                float along = 0.5f - 0.5f * Mathf.Cos((into * rate + (float)light / finalists.Length) * Mathf.PI * 2f);
                Vector3 swing = Vector3.Lerp(PositionOf(here[0]), PositionOf(here[here.Count - 1]), along);
                stage.Roam(light, Vector3.Lerp(swing, PositionOf(finalists[light]), still), 1f);
                lit[light] = true;
            }
        }
        else if (beat.Kind == RevealBeatKind.Winner || beat.Kind == RevealBeatKind.Hold)
        {
            // The stand-off's lights, each still on its own ghost: a winner's stays and follows it up
            for (int light = 0; light < finalists.Length && light < lit.Length; light++)
            {
                int player = finalists[light];
                if (!IsWinner(player) || gone[player])
                    continue;
                stage.Roam(light, PositionOf(player), 1f);
                lit[light] = true;
            }
        }
        for (int light = 0; light < lit.Length; light++)
            if (!lit[light])
                stage.Roam(light, stage.transform.position, 0f);
    }

    // A point along the whole waiting row, back and forth (0, 1, 2...: one end, the other, back)
    Vector3 Sweep(float sweeps)
    {
        float along = 0.5f - 0.5f * Mathf.Cos(sweeps * Mathf.PI);
        Vector3 left = stage.WaitingSpot(0, row.Length), right = stage.WaitingSpot(row.Length - 1, row.Length);
        if (row.Length < 2)
        {
            left -= stage.transform.right * ResultsStage.WAIT_SPACING;
            right += stage.transform.right * ResultsStage.WAIT_SPACING;
        }
        return Vector3.Lerp(left, right, along);
    }

    // The camera: wide while the stage opens, then the reveal shot, a push-in on the winner, and back to the group.
    // With reduced motion it cuts from wide to the group as the reveal settles, and stays
    void Frame()
    {
        if (cam == null)
            return;
        Transform wide = stage.Mark(StageShot.Wide), reveal = stage.Mark(StageShot.Reveal);
        Transform winner = stage.Mark(StageShot.Winner), group = stage.Mark(StageShot.Group);
        if (Comfort.ReduceMotion)
        {
            Put(clock < settleAt ? wide : group);
            return;
        }
        if (clock < settleAt)
            Put(wide);
        else if (clock < settleAt + settleLength)
            Blend(wide, reveal, (clock - settleAt) / settleLength);
        else if (clock < winnerAt)
            Put(reveal);
        else if (clock < winnerAt + PUSH_EASE)
            Blend(reveal, winner, (clock - winnerAt) / PUSH_EASE);
        else if (clock < winnerAt + PUSH_IN)
            Put(winner);
        else if (clock < plan.Length)
            Blend(winner, group, (clock - winnerAt - PUSH_IN) / Mathf.Max(0.01f, plan.Length - winnerAt - PUSH_IN));
        else
            Put(group);
    }

    void Put(Transform mark)
    {
        cam.transform.SetPositionAndRotation(mark.position, mark.rotation);
    }

    void Blend(Transform from, Transform to, float along)
    {
        float t = Ease(along);
        cam.transform.SetPositionAndRotation(Vector3.Lerp(from.position, to.position, t), Quaternion.Slerp(from.rotation, to.rotation, t));
    }

    static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    /// <summary>Ends the reveal now: every ball it held goes back to how it was (kinematic or not, its colliders), and the camera's Animator</summary>
    public void Stop()
    {
        if (stopped)
            return;
        GiveBack();
        if (Application.isPlaying)
            Destroy(gameObject);
        else
            DestroyImmediate(gameObject);
    }

    void GiveBack()
    {
        stopped = true;
        foreach (KeyValuePair<Rigidbody, Held> ball in held)
        {
            if (ball.Key == null)
                continue;
            ball.Key.isKinematic = ball.Value.Kinematic;
            for (int i = 0; i < ball.Value.Colliders.Length; i++)
            {
                if (ball.Value.Colliders[i] != null)
                    ball.Value.Colliders[i].enabled = ball.Value.Enabled[i];
            }
        }
        held.Clear();
        pending.Clear();
        counting = new int[0];
        if (stage != null && stage.Sound != null)
            stage.Sound.Stop(); // nothing it started goes on sounding
        if (camAnimator != null)
            camAnimator.enabled = animatorWas;
    }

    // Gone with its scene (a rematch's load, the lobby): the balls live on, so they go back as they were
    void OnDestroy()
    {
        if (!stopped)
            GiveBack();
    }
}
