using System.Collections.Generic;

/// <summary>What one beat of the results reveal is</summary>
public enum RevealBeatKind { Open, Settle, Reveal, StandOff, Winner, Hold }

/// <summary>Where a player stands on the podium: Step 0 is the top; Slot 0 is the centre, 1 the left half, 2 the right half (the top step shared by a tie)</summary>
public struct RevealSpot { public int Step; public int Slot; }

/// <summary>One timed moment of the reveal. Who holds finishing indices (empty for Open, Settle and Hold)</summary>
public struct RevealBeat { public RevealBeatKind Kind; public float At; public float Length; public int[] Who; }

/// <summary>The whole reveal as a timed list of beats, plus where everyone stands</summary>
public sealed class RevealPlan
{
    public RevealBeat[] Beats;
    public RevealSpot[] Spots;
    public int[] StandOff;   // players whose reveal is held back for the last beats
    public int[] Winners;    // players in place 1
    public bool Close;       // too close to call, so the stand-off runs longer
    public float Length;     // the Hold beat's At
    public int[] Row;        // each player's spot in the waiting row, from the left (WaitingRow)
    public RevealSpot[] Front; // where each player stands forward in the stand-off (Front); the rest, their own spot
}

/// <summary>
/// Turns the final scores and places into the reveal: who stands where, who is held back for the stand-off, whether the
/// finish is close enough to stretch it, and when each beat happens. Pure, so every client works out the same reveal from
/// the same results and nothing extra is sent online. All inputs are in finishing order (index 0 best); places are
/// 1-based and tied players share one.
/// </summary>
public static class RevealRules
{
    public const float OPEN = 1.5f, SETTLE = 0.5f, REVEAL = 1.5f, STAND_OFF = 1.5f, CLOSE_EXTRA = 4f, WINNER = 1.5f;

    /// <summary>A lead of this share of the top score or less counts as too close to call</summary>
    public const float CLOSE_SHARE = 0.10f;

    /// <summary>Only the modes won on a running total can be close: Hot Potato and Infection are won by lasting, not by a margin</summary>
    public static bool ClosePossible(GameMode mode)
    {
        return mode == GameMode.Standard || mode == GameMode.GoldRush || mode == GameMode.KingsCrown;
    }

    /// <summary>Too close to call: a tie for first, or second within CLOSE_SHARE of first. Never when nobody scored</summary>
    public static bool Close(GameMode mode, int[] scores, int[] places)
    {
        if (!ClosePossible(mode) || scores.Length < 2 || places.Length < 2 || scores[0] <= 0) return false;
        return places[1] == 1 || scores[0] - scores[1] <= CLOSE_SHARE * scores[0];
    }

    /// <summary>Player i stands on step i; a tie for first shares the top step (left and right halves), further tied players take the next steps, and with two tied step 1 stays empty</summary>
    public static RevealSpot[] Spots(int[] places)
    {
        RevealSpot[] spots = new RevealSpot[places.Length];
        for (int i = 0; i < spots.Length; i++) spots[i] = new RevealSpot { Step = i, Slot = 0 };
        if (places.Length > 1 && places[1] == 1)
        {
            spots[0] = new RevealSpot { Step = 0, Slot = 1 };
            spots[1] = new RevealSpot { Step = 0, Slot = 2 };
            // Any further tied players take the next steps; everyone below the tie keeps step i
            for (int i = 2; i < spots.Length && places[i] == 1; i++) spots[i].Step = i - 1;
        }
        return spots;
    }

    /// <summary>Everyone in place 1, plus the next place when one player leads alone. Empty for a single player</summary>
    public static int[] StandOff(int[] places)
    {
        List<int> who = new List<int>();
        if (places.Length < 2) return who.ToArray();
        int winners = 0;
        for (int i = 0; i < places.Length; i++) if (places[i] == 1) winners++;
        int next = winners == 1 ? places[1] : -1;
        for (int i = 0; i < places.Length; i++)
            if (places[i] == 1 || places[i] == next) who.Add(i);
        return who.ToArray();
    }

    public static RevealPlan Plan(GameMode mode, int[] scores, int[] places)
    {
        int[] standOff = StandOff(places);
        List<int> winners = new List<int>();
        for (int i = 0; i < places.Length; i++) if (places[i] == 1) winners.Add(i);
        bool close = Close(mode, scores, places);

        List<RevealBeat> beats = new List<RevealBeat>();
        beats.Add(new RevealBeat { Kind = RevealBeatKind.Open, At = 0f, Length = OPEN, Who = new int[0] });
        beats.Add(new RevealBeat { Kind = RevealBeatKind.Settle, At = OPEN, Length = SETTLE, Who = new int[0] });
        float t = OPEN + SETTLE;

        // Everyone below the stand-off, one beat per place, last place first
        HashSet<int> held = new HashSet<int>(standOff);
        List<int> group = new List<int>();
        for (int i = places.Length - 1; i >= 0; i--)
        {
            if (held.Contains(i) || places[i] == 1) continue;
            if (group.Count > 0 && places[group[0]] != places[i]) t = AddReveal(beats, group, t);
            group.Add(i);
        }
        if (group.Count > 0) t = AddReveal(beats, group, t);

        if (standOff.Length > 0)
        {
            float length = STAND_OFF + (close ? CLOSE_EXTRA : 0f);
            beats.Add(new RevealBeat { Kind = RevealBeatKind.StandOff, At = t, Length = length, Who = standOff });
            t += length;
        }
        int[] winnerWho = standOff.Length > 0 ? standOff : winners.ToArray();
        beats.Add(new RevealBeat { Kind = RevealBeatKind.Winner, At = t, Length = WINNER, Who = winnerWho });
        t += WINNER;
        beats.Add(new RevealBeat { Kind = RevealBeatKind.Hold, At = t, Length = 0f, Who = new int[0] });

        RevealPlan plan = new RevealPlan
        {
            Beats = beats.ToArray(),
            Spots = Spots(places),
            StandOff = standOff,
            Winners = winners.ToArray(),
            Close = close,
            Length = t,
            Row = WaitingRow(scores, places),
        };
        plan.Front = Front(places, plan.Row);
        return plan;
    }

    /// <summary>
    /// Where each player stands forward in the stand-off, so its card can stand under it without giving the result away:
    /// the stand-off's own spots, left to right along the podium, go to its players left to right in the waiting row.
    /// So it depends only on the row and on which spots the stand-off has, never on which finalist finishes where. Everyone
    /// else keeps its own spot
    /// </summary>
    public static RevealSpot[] Front(int[] places, int[] row)
    {
        RevealSpot[] spots = Spots(places);
        RevealSpot[] front = (RevealSpot[])spots.Clone();
        List<int> players = new List<int>(StandOff(places));
        List<RevealSpot> theirs = new List<RevealSpot>();
        foreach (int i in players)
            theirs.Add(spots[i]);
        theirs.Sort((a, b) => Along(a).CompareTo(Along(b)));
        players.Sort((a, b) => row[a].CompareTo(row[b]));
        for (int k = 0; k < players.Count; k++)
            front[players[k]] = theirs[k];
        return front;
    }

    /// <summary>The podium's steps from the audience's left: second, first, third, fourth (ResultsStageSetup builds them so)</summary>
    public static readonly int[] STEPS_FROM_LEFT = { 1, 0, 2, 3 };

    // A spot's place along the podium from the left: its step's column, then on a shared step its left half, then its right
    static int Along(RevealSpot spot)
    {
        int column = System.Array.IndexOf(STEPS_FROM_LEFT, spot.Step);
        if (column < 0)
            column = spot.Step;
        return column * 3 + (spot.Slot == 1 ? 0 : spot.Slot == 0 ? 1 : 2);
    }

    /// <summary>
    /// Each player's spot in the waiting row, from the left: shuffled by the final scores and places themselves, so every
    /// machine lines them up the same with nothing sent, yet the row doesn't read as the result. With three or more and not
    /// all tied, a row whose places run in order either way is turned until they don't (two players can't help it)
    /// </summary>
    public static int[] WaitingRow(int[] scores, int[] places)
    {
        int n = places.Length;
        uint hash = 2166136261u; // FNV-1a over the results, the shuffle's seed
        for (int i = 0; i < n; i++)
        {
            hash = (hash ^ (uint)(scores != null && i < scores.Length ? scores[i] : 0)) * 16777619u;
            hash = (hash ^ (uint)places[i]) * 16777619u;
        }
        uint state = hash == 0u ? 1u : hash;
        int[] along = new int[n]; // the players, left to right
        for (int i = 0; i < n; i++)
            along[i] = i;
        for (int i = n - 1; i > 0; i--)
        {
            state ^= state << 13; // xorshift32: the same on every machine
            state ^= state >> 17;
            state ^= state << 5;
            int other = (int)(state % (uint)(i + 1));
            int keep = along[i];
            along[i] = along[other];
            along[other] = keep;
        }
        for (int turn = 0; turn < n && n >= 3 && InOrder(along, places); turn++)
        {
            int last = along[n - 1];
            for (int k = n - 1; k > 0; k--)
                along[k] = along[k - 1];
            along[0] = last;
        }
        int[] row = new int[n];
        for (int k = 0; k < n; k++)
            row[along[k]] = k;
        return row;
    }

    // Whether places read along the row run in order, rising or falling (all tied counts: nothing to give away there)
    static bool InOrder(int[] along, int[] places)
    {
        bool rising = true, falling = true, allTied = true;
        for (int k = 1; k < along.Length; k++)
        {
            int before = places[along[k - 1]], now = places[along[k]];
            rising &= now >= before;
            falling &= now <= before;
            allTied &= now == before;
        }
        return !allTied && (rising || falling);
    }

    /// <summary>Adds one Reveal beat for a place group (ascending finishing order) and clears it. Returns the next beat time</summary>
    static float AddReveal(List<RevealBeat> beats, List<int> group, float t)
    {
        group.Sort();
        beats.Add(new RevealBeat { Kind = RevealBeatKind.Reveal, At = t, Length = REVEAL, Who = group.ToArray() });
        group.Clear();
        return t + REVEAL;
    }
}
