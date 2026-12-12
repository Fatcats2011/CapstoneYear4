using UnityEngine;

/// <summary>
/// Kings Crown, Infection and Hot Potato online. The host runs ModeMatch (ModeReferee) and shares every change
/// (OnlineMatch.ShareMode, a whole snapshot each time); a client shows the latest snapshot once its version moves on,
/// counting the fuse down on its own clock. Scores travel as always (OnlineOrders). Hot Potato's touches: a client asks
/// the host (PotatoSync, OnlineMatch.AskPotatoTouch), which checks them with its own view and passes the potato
/// (ModeReferee.Touch); the pass reaches everyone in the next snapshot. OnlineGame adds it next to OnlineCues
/// </summary>
public class OnlineModes : MonoBehaviour
{
    OnlineSession session;
    OnlineMatch listening; // the match whose clients' touches the host hears
    int shownVersion;

    public void Begin(OnlineSession onlineSession)
    {
        session = onlineSession;
        ModeMatch.Changed += Share;
        PotatoSync.Asked += OnTouched;
        session.MatchSpawned += OnMatchSpawned;
        if (session.Match != null)
            OnMatchSpawned(session.Match);
    }

    // The events are static: an ended session never keeps listening
    void OnDestroy()
    {
        ModeMatch.Changed -= Share;
        PotatoSync.Asked -= OnTouched;
        if (session != null)
            session.MatchSpawned -= OnMatchSpawned;
        StopListening();
    }

    void OnMatchSpawned(OnlineMatch match)
    {
        StopListening();
        listening = match;
        shownVersion = 0; // as new (0: nothing shared yet), so a new host's first snapshot is never taken for the last host's
        match.PotatoTouchAsked += JudgeTouchFor;
    }

    void StopListening()
    {
        if (listening != null)
            listening.PotatoTouchAsked -= JudgeTouchFor;
        listening = null;
    }

    // This machine's player touched another: a client asks the host, and the host judges it at once
    void OnTouched(int seat, int other)
    {
        OnlineMatch match = session != null ? session.Match : null;
        if (match == null)
            return;
        if (match.IsServer)
            JudgeTouch(seat, other);
        else
            match.AskPotatoTouch(seat, other);
    }

    // Host: only a player's own machine may say it touched someone
    void JudgeTouchFor(ulong machine, int seat, int other)
    {
        if (session.Owns(machine, seat))
            JudgeTouch(seat, other);
    }

    // Host: as for a steal, the two must be within reach on the host and neither respawning (StealRules.REACH)
    void JudgeTouch(int seat, int other)
    {
        OrderHandler a = OrderSync.HandlerIn(seat);
        OrderHandler b = OrderSync.HandlerIn(other);
        if (a == null || b == null || a == b)
            return;
        BallDriving ballA = a.GetComponent<BallDriving>(), ballB = b.GetComponent<BallDriving>();
        if (ballA == null || ballB == null || ballA.Sphere == null || ballB.Sphere == null
            || Respawning(ballA) || Respawning(ballB)
            || Vector3.Distance(ballA.Sphere.transform.position, ballB.Sphere.transform.position) > StealRules.REACH)
            return;
        ModeReferee.Touch(a, b);
    }

    // A player respawning: this machine's own for the whole respawn, another machine's while its rider is hidden
    static bool Respawning(BallDriving ball)
    {
        Respawn respawn = ball.Sphere.GetComponent<Respawn>();
        return respawn != null && (respawn.IsRespawning || respawn.RiderHidden);
    }

    // Host: every change goes out; no match (the menus, the results) goes out as Standard, so a client's ends too
    void Share()
    {
        OnlineMatch match = session != null ? session.Match : null;
        if (match == null || !match.IsServer)
            return;
        ModeMatch current = ModeMatch.Current;
        match.ShareMode(current != null ? current.Snapshot(Time.time) : default);
    }

    void Update()
    {
        OnlineMatch match = session != null ? session.Match : null;
        if (match == null || match.IsServer || match.ModeVersion == shownVersion)
            return;
        shownVersion = match.ModeVersion;
        ModeMatch.Show(match.ModeShared, Time.time);
    }
}
