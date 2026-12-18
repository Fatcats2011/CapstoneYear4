using Unity.Collections;

/// <summary>
/// The name each player shows online: their Steam name, cleaned to fit what's synced, or "Player 3" for their seat
/// when they have none. See docs/online.md
/// </summary>
public static class PlayerNames
{
    /// <summary>
    /// Options, GENERAL, PLAYER NAMES: off hides what floats over other players' ghosts that tells who they are (the Steam
    /// picture over a remote scooter, the highlight reel's name tags). Not the scoreboard, the results, or the colourblind
    /// badge (an accessibility aid). On by default; saved as the "playernames" line
    /// </summary>
    public static bool Floating { get; set; } = true;

    /// <summary>The name for a seat with no name of its own: seat 0 is "Player 1"</summary>
    public static string Fallback(int seat)
    {
        return Loc.Get("online.player", seat + 1);
    }

    /// <summary>
    /// Drops control, format and line-separator characters (IsHidden), trims a name, then cuts it to what a synced string holds (in UTF-8 bytes), never between the two halves of a
    /// character that is a surrogate pair. Null gives ""
    /// </summary>
    public static string Clean(string raw)
    {
        if (raw == null)
            return "";

        if (IsClean(raw))
            return raw;

        string trimmed = StripControls(raw).Trim();
        int bytes = 0;
        int end = 0;
        while (end < trimmed.Length)
        {
            // UTF-8 size by code unit: 1, 2 or 3 bytes, 4 for a surrogate pair, 3 for a lone surrogate (it encodes as U+FFFD)
            char c = trimmed[end];
            bool pair = char.IsHighSurrogate(c) && end + 1 < trimmed.Length && char.IsLowSurrogate(trimmed[end + 1]);
            int length = pair ? 2 : 1;
            int size = pair ? 4 : c < 0x80 ? 1 : c < 0x800 ? 2 : 3;
            if (bytes + size > FixedString32Bytes.UTF8MaxLengthInBytes)
                break;

            bytes += size;
            end += length;
        }
        return end == trimmed.Length ? trimmed : trimmed.Substring(0, end).Trim();
    }

    /// <summary>
    /// Whether a character is one another machine's text must not carry into a name, hint or log line: a control
    /// character, a format character (a right-to-left override, a zero-width space, a byte-order mark), or a line or
    /// paragraph separator (some log viewers break a line at those)
    /// </summary>
    internal static bool IsHidden(char c)
    {
        switch (char.GetUnicodeCategory(c))
        {
            case System.Globalization.UnicodeCategory.Control:
            case System.Globalization.UnicodeCategory.Format:
            case System.Globalization.UnicodeCategory.LineSeparator:
            case System.Globalization.UnicodeCategory.ParagraphSeparator:
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Whether Clean would hand the name back unchanged: nothing hidden, no space at either end, and it fits. One scan, no
    /// allocation, so a name that is already fine costs nothing each frame it is shown
    /// </summary>
    private static bool IsClean(string raw)
    {
        if (raw.Length == 0)
            return true;
        if (char.IsWhiteSpace(raw[0]) || char.IsWhiteSpace(raw[raw.Length - 1]))
            return false;

        int bytes = 0;
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (IsHidden(c))
                return false;

            bool pair = char.IsHighSurrogate(c) && i + 1 < raw.Length && char.IsLowSurrogate(raw[i + 1]);
            bytes += pair ? 4 : c < 0x80 ? 1 : c < 0x800 ? 2 : 3;
            if (bytes > FixedString32Bytes.UTF8MaxLengthInBytes)
                return false;
            if (pair)
                i++;
        }
        return true;
    }

    private static string StripControls(string raw)
    {
        System.Text.StringBuilder builder = new System.Text.StringBuilder(raw.Length);
        foreach (char c in raw)
        {
            if (!IsHidden(c))
                builder.Append(c);
        }
        return builder.ToString();
    }

    /// <summary>
    /// The name to show for a player: the synced one cleaned again (another machine's game may not have), or the seat's
    /// fallback when nothing is left
    /// </summary>
    public static string Shown(string synced, int seat)
    {
        string name = Clean(synced);
        return name.Length == 0 ? Fallback(seat) : name;
    }
}
