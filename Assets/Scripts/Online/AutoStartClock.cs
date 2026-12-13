/// <summary>
/// Host: when an open lobby starts by itself (MatchRules.AutoStartAt), in server time.
/// - The count runs while the lobby is open and either full or a vote to start has passed (MatchRules.QueueCounting).
///   It runs from the moment that first became true, and a new player joining during it doesn't move it.
/// - If that stops being true (a vote lost, the lobby closed, leaving player select), the count is dropped: the next
///   time it holds, it runs from then.
/// - It also remembers when a machine last sat down for the first time, or the queue opened (Fill on, or back in player
///   select after a match), for the nudge to vote (MatchRules.NUDGE_AFTER).
/// Plain C#, so it's tested without a network. OnlineGame runs it. See docs/online.md
/// </summary>
public class AutoStartClock
{
    readonly System.Collections.Generic.HashSet<ulong> seen = new System.Collections.Generic.HashSet<ulong>(); // the machines that have sat down in this session
    bool counting;      // a count is running
    double countFrom;   // when it began
    bool wasOpen;       // last frame the lobby was open (a queue) and in player select

    /// <summary>
    /// When the latest machine first sat down in this session, or the queue last opened, whichever came later (NaN =
    /// nobody yet)
    /// </summary>
    public double LastArrivalAt { get; private set; } = double.NaN;

    /// <summary>
    /// A machine's player sat down. machine is who it is for the whole session (OnlineSession.MachineOf): only its
    /// first seat counts as an arrival, and it doesn't move the countdown
    /// </summary>
    public void Seated(ulong machine, double now)
    {
        if (seen.Add(machine))
            LastArrivalAt = now;
    }

    /// <summary>
    /// Every frame: when the lobby starts by itself, or 0 when it doesn't
    /// </summary>
    /// <param name="open">Whether the lobby is open to anyone (Fill) and the host is in player select</param>
    /// <param name="seatsTaken">How many seats are taken</param>
    /// <param name="votes">How many of those players have voted to start</param>
    public double StartAt(bool open, int seatsTaken, int votes, double now)
    {
        // The queue opening (Fill on, or back in player select after a match) is a fresh start for the nudge
        if (open && !wasOpen)
            LastArrivalAt = now;
        wasOpen = open;

        if (!open || !MatchRules.QueueCounting(seatsTaken, votes))
        {
            counting = false;
            return 0;
        }

        if (!counting)
        {
            counting = true;
            countFrom = now;
        }
        return MatchRules.AutoStartAt(countFrom);
    }

    /// <summary>
    /// The session ended: the next one's server time starts again, and every machine is new to it
    /// </summary>
    public void Reset()
    {
        seen.Clear();
        counting = false;
        wasOpen = false;
        LastArrivalAt = double.NaN;
    }
}
