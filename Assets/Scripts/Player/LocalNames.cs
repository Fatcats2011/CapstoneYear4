using System;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// The names local players spell in player select (playtest, 2026-12-19: the scoreboard couldn't tell them apart), kept
/// per player number in names.cfg next to settings.cfg ("seat1=RYAN"). Up to MAX letters, upper case. Offline only:
/// online, names are Steam's. A damaged line is skipped, so loading never throws
/// </summary>
public static class LocalNames
{
    public const string FILE_NAME = "names.cfg";
    public const int MAX = 5;
    /// <summary>What a pad's up and down step through, in order</summary>
    public const string LETTERS = " ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    static string[] names;
    static bool saves = true;

    static string[] Names
    {
        get
        {
            if (names == null)
            {
                names = new string[Constants.MAX_PLAYERS];
                Load();
            }
            return names;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        names = null;
        saves = true;
    }

    /// <summary>Tests: nobody has a name, and nothing is read or written</summary>
    public static void UseNoneSaved()
    {
        names = new string[Constants.MAX_PLAYERS];
        saves = false;
    }

    /// <summary>Upper case letters and digits (spaces between them kept), trimmed, MAX at most. Null gives ""</summary>
    public static string Clean(string raw)
    {
        if (raw == null)
            return "";
        StringBuilder kept = new StringBuilder();
        foreach (char c in raw.ToUpperInvariant())
        {
            if (char.IsLetterOrDigit(c) || c == ' ')
                kept.Append(c);
        }
        string name = kept.ToString().Trim();
        return name.Length > MAX ? name.Substring(0, MAX).TrimEnd() : name;
    }

    /// <summary>The letter after (by 1) or before (by -1) one, round LETTERS; one not in them steps to A</summary>
    public static char Step(char c, int by)
    {
        int at = LETTERS.IndexOf(c);
        if (at < 0)
            return 'A';
        int n = LETTERS.Length;
        return LETTERS[((at + by) % n + n) % n];
    }

    /// <summary>A player's (seat from 0) own name, or "" for none</summary>
    public static string Get(int seat)
    {
        return seat >= 0 && seat < Constants.MAX_PLAYERS ? Names[seat] ?? "" : "";
    }

    /// <summary>Gives a player (seat from 0) a name, cleaned, and saves; "" takes it away</summary>
    public static void Set(int seat, string name)
    {
        if (seat < 0 || seat >= Constants.MAX_PLAYERS)
            return;
        Names[seat] = Clean(name);
        Save();
    }

    /// <summary>The short stand-in where a row has room for little: "P2"</summary>
    public static string Short(int seat)
    {
        return "P" + (seat + 1);
    }

    public static string ToText()
    {
        StringBuilder text = new StringBuilder();
        for (int seat = 0; seat < Constants.MAX_PLAYERS; seat++)
        {
            if (Get(seat).Length > 0)
                text.Append("seat").Append(seat + 1).Append('=').Append(Get(seat)).Append('\n');
        }
        return text.ToString();
    }

    /// <summary>Reads names.cfg's text over the names held. Lines it doesn't know are dropped</summary>
    public static void Parse(string text)
    {
        string[] held = Names;
        foreach (string raw in (text ?? "").Split('\n'))
        {
            string line = raw.Trim();
            int equals = line.IndexOf('=');
            if (equals <= 4 || !line.StartsWith("seat") || !int.TryParse(line.Substring(4, equals - 4), out int number))
                continue;
            if (number >= 1 && number <= Constants.MAX_PLAYERS)
                held[number - 1] = Clean(line.Substring(equals + 1));
        }
    }

    static string FilePath => Path.Combine(Application.persistentDataPath, FILE_NAME);

    static void Load()
    {
        if (!saves)
            return;
        try
        {
            if (File.Exists(FilePath))
                Parse(File.ReadAllText(FilePath));
        }
        catch (Exception e) // unreadable: everyone starts with no name
        {
            Debug.LogWarning($"Could not load names from {FilePath}: {e.Message}");
        }
    }

    static void Save()
    {
        if (!saves)
            return;
        try
        {
            File.WriteAllText(FilePath, ToText());
        }
        catch (Exception e) // a full disk or read-only folder shouldn't break player select
        {
            Debug.LogWarning($"Could not save names to {FilePath}: {e.Message}");
        }
    }
}
