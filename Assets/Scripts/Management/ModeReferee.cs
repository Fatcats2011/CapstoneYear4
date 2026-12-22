using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs a timed mode's ModeMatch inside the game on the authority (this PC offline, the host online): starts it as the
/// match begins (OrderManager.InitGame), hands it boosting hits (OrderHandler.StealFrom) and Hot Potato's touches (Touch), ticks it, pays the points, and
/// ends the round early once the mode is decided. The round itself is one "wave" as long as the Round Timer
/// (HouseRules.WavesPlayed / OrderManager.WaveLength), so its end, the highlight reel and the results come as usual
/// </summary>
public static class ModeReferee
{
    /// <summary>Authority, as the match begins: a fresh ModeMatch for a timed mode, or none</summary>
    public static void Begin(GameMode mode)
    {
        int players = 0;
        if (PlayerInstantiate.Instance != null)
        {
            foreach (PlayerSlot slot in PlayerInstantiate.Instance.Roster.Players)
                if (slot.Player != null)
                    players |= 1 << slot.Index;
        }
        ModeMatch.Happened -= PayCatch;
        ModeMatch.Happened += PayCatch;
        ModeMatch.Begin(mode, players, CrownSpot(), Time.time);
    }

    /// <summary>Where the crown lies at the start: a respawn point (they're all on the road), picked at random</summary>
    static Vector3 CrownSpot()
    {
        RespawnPoint[] points = RespawnManager.Instance != null ? RespawnManager.Instance.Points : null;
        if (points == null || points.Length == 0)
            return Vector3.zero;
        return points[Random.Range(0, points.Length)].transform.position + Vector3.up;
    }

    /// <summary>
    /// Authority: a player fell off the map or into the water and respawns (Respawn; online a client's, through
    /// OnlineRespawns). In Kings Crown the holder drops the crown, at the road's nearest respawn point to where they last
    /// stood, so it lies somewhere reachable
    /// </summary>
    public static void Fell(int seat, Vector3 lastGrounded)
    {
        ModeMatch match = ModeMatch.Current;
        if (match == null || match.Mode != GameMode.KingsCrown || match.CrownSeat != seat)
            return;
        RespawnPoint point = RespawnManager.Instance != null ? RespawnManager.Instance.NearestPoint(lastGrounded) : null;
        match.DropCrown(seat, (point != null ? point.PlayerSpawn : lastGrounded) + Vector3.up, Time.time);
    }

    /// <summary>
    /// Authority, as the clock hits 0:00: whether Kings Crown plays on in overtime (true: hold the clock). It starts when
    /// the crown's holder isn't leading, and ends the match once they lose the crown, lead, or 30 seconds pass
    /// (TimedModeRules). Everything else ends as usual (false)
    /// </summary>
    public static bool HoldsForOvertime(float now)
    {
        ModeMatch match = ModeMatch.Current;
        if (match == null || match.Mode != GameMode.KingsCrown)
            return false;
        bool leads = HolderLeads(match);
        if (!match.Overtime)
        {
            if (match.OvertimeSpent || !TimedModeRules.OvertimeStarts(match.Mode, match.CrownSeat, leads))
                return false;
            match.BeginOvertime(now);
            return true;
        }
        if (TimedModeRules.OvertimeEnds(match.CrownSeat, match.OvertimeHolder, leads, now - match.OvertimeStart))
        {
            match.EndOvertime();
            return false;
        }
        return true;
    }

    // The crown holder's points against everyone else's in the match
    static bool HolderLeads(ModeMatch match)
    {
        if (match.CrownSeat == ModeMatch.NONE)
            return false;
        List<int> others = new List<int>();
        foreach (int seat in TimedModeRules.Seats(match.Players))
            if (seat != match.CrownSeat)
                others.Add(ScoreOf(seat));
        return TimedModeRules.HolderLeads(ScoreOf(match.CrownSeat), others);
    }

    static int ScoreOf(int seat)
    {
        OrderHandler handler = OrderSync.HandlerIn(seat);
        return handler != null ? handler.Score : 0;
    }

    /// <summary>Authority: a boosting player hit another. True when the mode used the hit (no orders change hands)</summary>
    public static bool Strike(OrderHandler attacker, OrderHandler victim)
    {
        ModeMatch match = ModeMatch.Current;
        if (match == null)
            return false;
        return match.Strike(OrderSync.SeatOf(attacker), OrderSync.SeatOf(victim), Time.time);
    }

    /// <summary>
    /// Authority, Hot Potato: two players touched, boosting or not (OrderHandler; a client's through OnlineModes). The
    /// potato passes if either holds it, only while players drive. True when it moved
    /// </summary>
    public static bool Touch(OrderHandler a, OrderHandler b)
    {
        ModeMatch match = ModeMatch.Current;
        if (match == null || match.Mode != GameMode.HotPotato || a == null || b == null)
            return false;
        if (GameManager.Instance != null && !StealRules.Counts(GameManager.Instance.MainState))
            return false;
        return match.Touch(OrderSync.SeatOf(a), OrderSync.SeatOf(b), Time.time);
    }

    /// <summary>Authority, every frame the round runs. True when the mode is decided and the round should end now</summary>
    public static bool Tick()
    {
        ModeMatch match = ModeMatch.Current;
        if (match == null)
            return false;
        // Nothing happens before anyone can drive (the 3 s countdown): a crown lying on a start point was taken, and paid,
        // before the race began
        if (Time.time >= PlayerInstantiate.DrivingFrom)
            match.Tick(Time.time, Time.deltaTime, BallOf, AddScore);
        return match.IsOver;
    }

    static Vector3? BallOf(int seat)
    {
        OrderHandler handler = OrderSync.HandlerIn(seat);
        BallDriving ball = handler != null ? handler.GetComponent<BallDriving>() : null;
        if (ball == null || ball.Sphere == null)
            return null;
        return ball.Sphere.transform.position;
    }

    internal static void AddScore(int seat, int points)
    {
        OrderHandler handler = OrderSync.HandlerIn(seat);
        if (handler == null)
            return;
        handler.AddModePoints(points);
        if (ScoreManager.Instance != null)
            ScoreManager.Instance.UpdatePlacement();
    }

    static void PayCatch(ModeMoment moment)
    {
        int points = ModeMatch.CatchPoints(moment);
        if (points > 0 && GameAuthority.IsAuthority)
            AddScore(moment.Seat, points);
    }
}
