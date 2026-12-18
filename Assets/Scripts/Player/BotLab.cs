using System;
using System.Collections.Generic;

/// <summary>A change to the bots being tried, one per experiment (BotLab)</summary>
public enum BotTrial
{
    /// <summary>The road check follows the road's height, so hills aren't read as water</summary>
    Hills,
    /// <summary>Dry verges may be driven, and drifts are held to their boost</summary>
    Drift,
    /// <summary>Flat out is always a choice, and lifts use the scooter's real slowing</summary>
    Throttle,
    /// <summary>Steadier, wider lines that carry on towards the next goal</summary>
    Line,
    /// <summary>Chases aim ahead of the victim and drive through it</summary>
    Intercept,
    /// <summary>Roles and jumps in the golden round</summary>
    Golden,
    /// <summary>Bots bank and protect what they carry</summary>
    Guard,
    /// <summary>Better choice of packages, rivals and personalities</summary>
    Choice,
    /// <summary>Better hunting and fleeing in the other modes</summary>
    Modes,
}

/// <summary>
/// Turns bot trials on for chosen seats, so one match holds new and old bots side by side (tools/botlab.py). The switch is
/// -botlab Name=seats,Name=seats with seats as digits: -botlab Hills=0123,Line=02. Without the switch every trial is on
/// </summary>
public static class BotLab
{
    public const string SWITCH = "-botlab";

    static Dictionary<BotTrial, string> seats = Read(Environment.GetCommandLineArgs());

    /// <summary>Whether this seat's bot plays with a trial</summary>
    public static bool On(BotTrial trial, int seat)
    {
        if (seats == null)
            return true;
        return seats.TryGetValue(trial, out string chosen) && seat >= 0 && seat <= 9 && chosen.IndexOf((char)('0' + seat)) >= 0;
    }

    /// <summary>Tests choose what is on: a switch's value, or null for every trial</summary>
    internal static void Set(string value)
    {
        seats = value == null ? null : Parse(value);
    }

    // Null: no switch, so everything is on
    static Dictionary<BotTrial, string> Read(string[] args)
    {
        int at = Array.FindIndex(args, arg => string.Equals(arg, SWITCH, StringComparison.OrdinalIgnoreCase));
        return at < 0 || at + 1 >= args.Length ? null : Parse(args[at + 1]);
    }

    internal static Dictionary<BotTrial, string> Parse(string value)
    {
        Dictionary<BotTrial, string> read = new Dictionary<BotTrial, string>();
        foreach (string part in value.Split(','))
        {
            string[] pair = part.Split('=');
            if (pair.Length == 2 && Enum.TryParse(pair[0], true, out BotTrial trial))
                read[trial] = pair[1];
        }
        return read;
    }
}
