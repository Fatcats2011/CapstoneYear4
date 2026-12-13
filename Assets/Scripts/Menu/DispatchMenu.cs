/// <summary>
/// The buttons a player has in Dispatch (online player select)
/// </summary>
public enum DispatchButton { South, East, West, North, Pad, LeftShoulder, RightShoulder }

/// <summary>
/// What a Dispatch button press does
/// </summary>
public enum DispatchAction { None, OpenSliders, CloseSliders, Scroll, Ready, CloseAndReady, Unready, Leave, Invite, Find, CancelFind, Vote, Unvote, StopLooking }

/// <summary>
/// Dispatch's button rules: X opens the customization sliders, which stay closed until then. While they are open, the d-pad
/// scrolls them and B closes them before it does anything else. In an open lobby (the matchmaking queue) A votes to start
/// or takes the vote back, leaving the sliders as they are, until the queue's start has passed: then A readies again, so a
/// player who backed out of the all-ready countdown can clock back in. B takes a vote back (it never leaves while voted). A lone host's search (no queue yet) has nothing for
/// A to do. The left shoulder stops the looking for players, unless the player is ready; a friends only lobby readies on A.
/// The right shoulder does nothing. Pure logic: MenuInteractions does what Press returns
/// </summary>
public class DispatchMenu
{
    /// <summary>
    /// Whether the sliders are open
    /// </summary>
    public bool Open { get; private set; }

    /// <summary>
    /// What a press does for a player who is (not) ready, while a search for a match is (not) running, in an open lobby
    /// (the queue) or not, who has (not) voted to start, and whether the queue's start has passed (started: the shared
    /// start is set with no time left). Updates Open. X opens or closes the sliders whatever the vote, and only readying
    /// blocks it
    /// </summary>
    public DispatchAction Press(DispatchButton button, bool readied, bool searching = false, bool queue = false, bool voted = false,
        bool started = false)
    {
        switch (button)
        {
            case DispatchButton.West:
                if (Open)
                {
                    Open = false;
                    return DispatchAction.CloseSliders;
                }
                // No customizing while ready
                if (readied)
                    return DispatchAction.None;
                Open = true;
                return DispatchAction.OpenSliders;

            case DispatchButton.Pad:
                return Open ? DispatchAction.Scroll : DispatchAction.None;

            case DispatchButton.East:
                // A vote to start is taken back before B does anything else, a search included (playtest, 2026-12-12: B
                // during a vote sent the player to the menu). Open sliders still close first
                if (queue && !started && voted && !readied && !Open)
                    return DispatchAction.Unvote;
                if (searching)
                    return DispatchAction.CancelFind;
                if (Open)
                {
                    Open = false;
                    return DispatchAction.CloseSliders;
                }
                return readied ? DispatchAction.Unready : DispatchAction.Leave;

            case DispatchButton.South:
                if (readied)
                    return DispatchAction.None;
                // A vote leaves the sliders open: the player can keep customizing while they wait
                if (queue && !started)
                    return voted ? DispatchAction.Unvote : DispatchAction.Vote;
                // A lone host's search: there's no queue to vote in yet, and nothing to ready for
                if (searching && !queue)
                    return DispatchAction.None;
                if (Open)
                {
                    Open = false;
                    return DispatchAction.CloseAndReady;
                }
                return DispatchAction.Ready;

            case DispatchButton.North:
                return DispatchAction.Invite;

            case DispatchButton.LeftShoulder:
                // A ready player's countdown runs on: nothing stops the looking under it
                if (readied)
                    return DispatchAction.None;
                if (searching || queue)
                    return DispatchAction.StopLooking;
                return DispatchAction.Find;
        }
        return DispatchAction.None;
    }

    /// <summary>
    /// What Press would do, leaving the sliders as they are (a held button asks again each frame)
    /// </summary>
    public DispatchAction Peek(DispatchButton button, bool readied, bool searching = false, bool queue = false, bool voted = false,
        bool started = false)
    {
        bool open = Open;
        DispatchAction action = Press(button, readied, searching, queue, voted, started);
        Open = open;
        return action;
    }

    /// <summary>
    /// Closes the sliders
    /// </summary>
    public void Reset()
    {
        Open = false;
    }
}
