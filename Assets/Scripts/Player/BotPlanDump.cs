using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// The bench's look inside the planner (Task 7b): with -botplandump &lt;file&gt; on the command line, every bot writes, for
/// the plans around its drifts, the state it planned from and every plan it rolled (decision, score by term, where it
/// ended, its state a few steps in), and each change of its drift button and why. Off in play (no switch, no file, and
/// BotPlanner.Explain stays off). Stops at MAX_BYTES
/// </summary>
public static class BotPlanDump
{
    /// <summary>The command-line switch, followed by the file to write</summary>
    public const string SWITCH = "-botplandump";
    /// <summary>The most it writes (bytes), so a long bench cannot fill the disk</summary>
    const long MAX_BYTES = 150L * 1024 * 1024;
    /// <summary>Plans after a drift press or release are written for this long (seconds) even when not drifting</summary>
    public const float AFTER = 0.6f;

    static StreamWriter writer;
    static bool looked;
    static readonly StringBuilder line = new StringBuilder(8192);

    /// <summary>Whether the dump is on (opens the file the first time it is asked)</summary>
    public static bool On
    {
        get
        {
            if (!looked)
            {
                looked = true;
                string[] args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length - 1; i++)
                    if (string.Equals(args[i], SWITCH, StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            writer = new StreamWriter(args[i + 1], false, new UTF8Encoding(false), 1 << 16);
                            BotPlanner.Explain = true;
                            Application.quitting += Flush;
                        }
                        catch (Exception e)
                        {
                            Debug.LogWarning("Bots: no plan dump (" + e.Message + ")");
                        }
                        break;
                    }
            }
            return writer != null;
        }
    }

    static StringBuilder Start(char kind, int seat)
    {
        line.Clear();
        line.Append(kind).Append(' ').Append(F(Time.time)).Append(' ').Append(Time.frameCount).Append(' ').Append(seat);
        return line;
    }

    static void End()
    {
        if (writer == null)
            return;
        writer.WriteLine(line.ToString());
        if (writer.BaseStream.Length > MAX_BYTES)
        {
            writer.Dispose();
            writer = null;
            BotPlanner.Explain = false;
        }
    }

    static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    static void State(StringBuilder b, in ScooterState s)
    {
        b.Append(' ').Append(F(s.Position.x)).Append(' ').Append(F(s.Position.y)).Append(' ').Append(F(s.Velocity.x)).Append(' ')
            .Append(F(s.Velocity.y)).Append(' ').Append(F(s.Heading)).Append(' ').Append(F(s.ModelYaw)).Append(' ').Append(s.DriftSide)
            .Append(' ').Append(F(s.DriftPoints)).Append(' ').Append(s.DriftHeld ? 1 : 0).Append(' ').Append(s.DriftWanted ? 1 : 0)
            .Append(' ').Append(F(s.BoostLeft)).Append(' ').Append(F(s.WheelieLeft)).Append(' ').Append(F(s.BoostRechargeLeft));
    }

    /// <summary>
    /// One plan: P (the state planned from, found or not, the chosen plan, lateral, the window's points and bend speeds),
    /// then a C line per plan rolled
    /// </summary>
    public static void Plan(int seat, BotPlanner planner, in ScooterState now, bool found, float lateral, bool driftHeld,
                            bool sawDrift, bool drifting, float strength)
    {
        StringBuilder b = Start('P', seat);
        State(b, now);
        b.Append(" | ").Append(found ? 1 : 0).Append(' ').Append(planner.Candidates).Append(' ').Append(found ? planner.KeptCarried ? 1 : 0 : 0)
            .Append(' ').Append(F(found ? planner.Score : float.NaN)).Append(' ').Append(F(lateral)).Append(' ').Append(driftHeld ? 1 : 0)
            .Append(' ').Append(sawDrift ? 1 : 0).Append(' ').Append(drifting ? 1 : 0).Append(' ').Append(F(strength)).Append(" | W");
        for (int k = 0; k < planner.WindowCount; k++)
            b.Append(' ').Append(F(planner.WindowPoint(k).x)).Append(' ').Append(F(planner.WindowPoint(k).y)).Append(' ').Append(F(planner.WindowBendSpeed(k)));
        End();

        int chosen = -1;
        for (int i = 0; i < planner.Candidates; i++)
        {
            PlanShape p = planner.ShapeOf(i);
            BotPlanner.PlanTerms t = planner.TermsOf(i);
            b = Start('C', seat);
            b.Append(' ').Append(i).Append(' ').Append(p.DriftSide).Append(' ').Append(F(p.DriftAt)).Append(' ').Append(p.ReleaseTier)
                .Append(' ').Append(F(p.OpeningSteer)).Append(' ').Append(F(p.OpeningFor)).Append(' ').Append(F(p.LiftFor)).Append(' ')
                .Append(p.Boost ? 1 : 0).Append(" | ").Append(F(planner.ScoreOf(i))).Append(' ').Append(F(t.Progress)).Append(' ').Append(F(t.Speed))
                .Append(' ').Append(F(t.Charge)).Append(' ').Append(F(t.Heading)).Append(' ').Append(F(t.OffLine)).Append(' ').Append(F(t.Wall))
                .Append(' ').Append(F(t.Overspeed)).Append(' ').Append(t.RuledAt).Append(' ').Append(planner.StepsOf(i)).Append(' ').Append(t.WallAt).Append(' ')
                .Append(t.RuledWide ? 1 : 0).Append(' ').Append((int)t.RuledBare).Append(' ').Append(t.RuledByWater ? 1 : 0).Append(" |");
            State(b, t.End);
            // its state 1 to 6 steps in (0.05 to 0.3 s), and the inputs of its first 8 steps
            b.Append(" | S");
            for (int k = 1; k <= 6 && k <= planner.StepsOf(i); k++)
                State(b, planner.StateOf(i, k));
            b.Append(" | I");
            for (int k = 0; k < 8 && k < planner.StepsOf(i); k++)
            {
                ScooterInput x = planner.StepInputOf(i, k);
                b.Append(' ').Append(F(x.Steer)).Append(' ').Append(F(x.Accelerate)).Append(' ').Append(x.Drift ? 1 : 0);
            }
            End();
        }
    }

    /// <summary>A change of the drift button, or the game's drift, and why: E time frame seat what held drifting points</summary>
    public static void Event(int seat, string what, bool held, bool drifting, float points, bool planned)
    {
        StringBuilder b = Start('E', seat);
        b.Append(' ').Append(what).Append(' ').Append(held ? 1 : 0).Append(' ').Append(drifting ? 1 : 0).Append(' ').Append(F(points))
            .Append(' ').Append(planned ? 1 : 0);
        End();
    }

    /// <summary>Flushes what is written (the round's end)</summary>
    public static void Flush()
    {
        writer?.Flush();
    }
}
