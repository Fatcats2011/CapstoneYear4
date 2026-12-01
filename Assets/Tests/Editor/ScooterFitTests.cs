using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// Replays short clips of the person's own driving (Fixtures/ScooterClips.csv, cut by tools/make_clips.py) through
    /// ScooterModel and measures how far the model ends up from where the real scooter went. Proves ScooterFit.Default,
    /// and searches for it when DOA_FIT_SEARCH=1
    /// </summary>
    public class ScooterFitTests
    {
        /// <summary>One recorded sample: where the scooter was and what the driver asked for</summary>
        public struct ClipSample
        {
            /// <summary>Seconds since the match began (double: a float loses the tenths late in a match)</summary>
            public double Time;
            public Vector2 Position, Velocity;
            public float Heading;
            public ScooterInput Input;
        }

        /// <summary>A replay clip: its kind (straight, bend, drift_in...), the match file it came from, and its samples</summary>
        public class Clip
        {
            public string Kind, Source;
            public ClipSample[] Samples;
        }

        /// <summary>The horizons (seconds) the error table and the search look at</summary>
        static readonly float[] HORIZONS = { 0.5f, 1.0f, 1.5f };
        /// <summary>The fit's target at the trusted horizon (metres)</summary>
        const float MEDIAN_TARGET = 2f, WORST_TARGET = 4f;

        static List<Clip> clips;

        /// <summary>Every clip in the fixture, read once</summary>
        public static List<Clip> Clips()
        {
            if (clips == null)
                clips = Load(Path.Combine(Application.dataPath, "Tests", "Editor", "Fixtures", "ScooterClips.csv"));
            return clips;
        }

        /// <summary>Reads the fixture: "clip,kind,source" lines, each followed by the clip's raw "s" rows from a match file</summary>
        public static List<Clip> Load(string path)
        {
            var found = new List<Clip>();
            var samples = new List<ClipSample>();
            foreach (string line in File.ReadAllLines(path))
            {
                string[] f = line.Split(',');
                if (f[0] == "clip")
                {
                    if (found.Count > 0)
                        found[found.Count - 1].Samples = samples.ToArray();
                    samples.Clear();
                    found.Add(new Clip { Kind = f[1], Source = f[2] });
                }
                else if (f[0] == "s" && found.Count > 0)
                {
                    // s,time,seat,bot,x,y,z,vx,vz,heading,steer,accelerate,brake,boosting,drifting,grounded,...
                    samples.Add(new ClipSample
                    {
                        Time = double.Parse(f[1], CultureInfo.InvariantCulture),
                        Position = new Vector2(Num(f[4]), Num(f[6])),
                        Velocity = new Vector2(Num(f[7]), Num(f[8])),
                        Heading = Num(f[9]),
                        Input = new ScooterInput
                        {
                            Steer = Num(f[10]), Accelerate = Num(f[11]), Brake = Num(f[12]), Boost = f[13] == "1", Drift = f[14] == "1",
                        },
                    });
                }
            }
            if (found.Count > 0)
                found[found.Count - 1].Samples = samples.ToArray();
            return found;
        }

        static float Num(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        /// <summary>
        /// Starts the model at the clip's first sample (position, velocity, heading; no drift, no boost, model yaw 0), holds
        /// each sample's stick, pedals and drift and boost buttons (the recorded drifting and boosting flags) until the next
        /// sample, and returns the distance in metres between the model and the recording (interpolated) that many seconds in
        /// </summary>
        public static float ReplayError(Clip clip, in ScooterFit fit, float seconds)
        {
            return ReplayErrors(clip, fit, new[] { seconds })[0];
        }

        /// <summary>ReplayError at several horizons (in increasing order) in one pass</summary>
        public static float[] ReplayErrors(Clip clip, in ScooterFit fit, float[] seconds)
        {
            ScooterTuning tuning = ScooterTestTuning.Prefab();
            ClipSample[] rows = clip.Samples;
            ClipSample first = rows[0];
            var state = new ScooterState { Position = first.Position, Velocity = first.Velocity, Heading = first.Heading };
            var errors = new float[seconds.Length];
            double now = first.Time;
            int held = 0;
            for (int h = 0; h < seconds.Length; h++)
            {
                double target = first.Time + seconds[h];
                while (now < target - 1e-6)
                {
                    while (held + 1 < rows.Length && rows[held + 1].Time <= now + 1e-6)
                        held++;
                    double until = held + 1 < rows.Length ? Math.Min(rows[held + 1].Time, target) : target;
                    ScooterModel.Step(ref state, rows[held].Input, tuning, fit, (float)(until - now));
                    now = until;
                }
                errors[h] = Vector2.Distance(state.Position, RecordedAt(rows, target));
            }
            return errors;
        }

        /// <summary>The recorded position at a time, between the samples either side</summary>
        static Vector2 RecordedAt(ClipSample[] rows, double time)
        {
            for (int i = 0; i + 1 < rows.Length; i++)
            {
                if (rows[i + 1].Time >= time)
                {
                    float u = (float)((time - rows[i].Time) / (rows[i + 1].Time - rows[i].Time));
                    return Vector2.Lerp(rows[i].Position, rows[i + 1].Position, u);
                }
            }
            return rows[rows.Length - 1].Position;
        }

        /// <summary>Every clip's errors at the horizons: [clip][horizon]</summary>
        static float[][] Errors(List<Clip> all, in ScooterFit fit, float[] horizons)
        {
            var table = new float[all.Count][];
            for (int i = 0; i < all.Count; i++)
                table[i] = ReplayErrors(all[i], fit, horizons);
            return table;
        }

        static float Median(IEnumerable<float> values)
        {
            float[] v = values.OrderBy(x => x).ToArray();
            return v.Length % 2 == 1 ? v[v.Length / 2] : 0.5f * (v[v.Length / 2 - 1] + v[v.Length / 2]);
        }

        /// <summary>Median and worst at each horizon, overall and per clip kind, as text</summary>
        static string Table(List<Clip> all, float[][] errors)
        {
            var text = new StringBuilder();
            var kinds = new List<string> { "all" };
            kinds.AddRange(all.Select(c => c.Kind).Distinct());
            foreach (string kind in kinds)
            {
                int[] pick = Enumerable.Range(0, all.Count).Where(i => kind == "all" || all[i].Kind == kind).ToArray();
                text.AppendFormat(CultureInfo.InvariantCulture, "{0,-14} {1,2} clips", kind, pick.Length);
                for (int h = 0; h < HORIZONS.Length; h++)
                    text.AppendFormat(CultureInfo.InvariantCulture, " | {0:0.0}s median {1,5:0.00} worst {2,5:0.00}", HORIZONS[h],
                        Median(pick.Select(i => errors[i][h])), pick.Max(i => errors[i][h]));
                text.AppendLine();
            }
            return text.ToString();
        }

        [Test]
        public void Clips_EveryKindIsThere()
        {
            List<Clip> all = Clips();
            foreach (string kind in new[] { "straight", "bend", "drift_in", "drift_counter", "drift_boost", "horn_boost" })
                Assert.That(all.Count(c => c.Kind == kind), Is.GreaterThan(0), kind);
            Assert.That(all.All(c => c.Samples.Length == 30), "each clip is 30 samples (3 s)");
        }

        [Test]
        public void Replay_After1Point5Seconds_MedianWithin2m_WorstWithin4m()
        {
            List<Clip> all = Clips();
            float[] errors = all.Select(c => ReplayError(c, ScooterFit.Default, ScooterFit.TRUSTED_HORIZON)).ToArray();
            string table = Table(all, Errors(all, ScooterFit.Default, HORIZONS));
            Debug.Log("ScooterFit.Default replay errors:\n" + table);
            Assert.LessOrEqual(Median(errors), MEDIAN_TARGET, table);
            Assert.LessOrEqual(errors.Max(), WORST_TARGET, table);
        }

        [Test]
        public void Replay_ErrorConstants_MatchTheClips()
        {
            List<Clip> all = Clips();
            float[] errors = all.Select(c => ReplayError(c, ScooterFit.Default, ScooterFit.TRUSTED_HORIZON)).ToArray();
            Assert.AreEqual(ScooterFit.MEDIAN_ERROR, Median(errors), 0.01f);
            Assert.AreEqual(ScooterFit.WORST_ERROR, errors.Max(), 0.01f);
        }

        /// <summary>
        /// Coordinate search for ScooterFit (Friction stepped through its range, the rest searched at each step, then all
        /// refined together). Minimises the summed error at 0.5, 1.0 and 1.5 s over every clip. Writes the best
        /// fit and its error table to Logs/scooter-fit.txt (in the project the test runs in) and logs them. Slow-ish and only
        /// needed when the clips or the model change, so it runs only with DOA_FIT_SEARCH=1
        /// </summary>
        [Test]
        public void Search_PrintsBestFit()
        {
            if (Environment.GetEnvironmentVariable("DOA_FIT_SEARCH") != "1")
                Assert.Ignore("set DOA_FIT_SEARCH=1 to run the fit search");

            List<Clip> all = Clips();
            var knobs = new (string name, float low, float high, Func<ScooterFit, float> read, Func<ScooterFit, float, ScooterFit> write)[]
            {
                ("FacingLag", 0.02f, 0.3f, f => f.FacingLag, (f, v) => { f.FacingLag = v; return f; }),
                ("Grip", 0f, 20f, f => f.Grip, (f, v) => { f.Grip = v; return f; }),
                ("DriftGrip", 0f, 10f, f => f.DriftGrip, (f, v) => { f.DriftGrip = v; return f; }),
                ("DragScale", 0.6f, 1.4f, f => f.DragScale, (f, v) => { f.DragScale = v; return f; }),
                ("PushScale", 0.6f, 1.2f, f => f.PushScale, (f, v) => { f.PushScale = v; return f; }),
                ("Friction", 0f, 15f, f => f.Friction, (f, v) => { f.Friction = v; return f; }),
            };
            // Drag, push and friction trade off against each other, so a single coordinate search stalls wherever it starts:
            // Friction is stepped through its range a whole unit at a time with the rest searched at each, then all six are
            // refined from the best of those
            var others = knobs.Where(k => k.name != "Friction").ToArray();
            ScooterFit best = default;
            float bestCost = float.MaxValue;
            for (int friction = 0; friction <= 15; friction++)
            {
                var start = new ScooterFit { FacingLag = 0.16f, Grip = 10f, DriftGrip = 5f, DragScale = 1f, PushScale = 0.9f, Friction = friction };
                ScooterFit fit = CoordinateSearch(all, start, others, 4, out float cost);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    best = fit;
                }
            }
            best = CoordinateSearch(all, best, knobs, 5, out bestCost);

            float[][] errors = Errors(all, best, HORIZONS);
            int last = HORIZONS.Length - 1;
            var report = new StringBuilder();
            report.AppendLine("Scooter fit search, " + all.Count + " clips, summed error " + bestCost.ToString("0.00", CultureInfo.InvariantCulture));
            report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "FacingLag = {0:0.000}f, Grip = {1:0.000}f, DriftGrip = {2:0.000}f, DragScale = {3:0.000}f, PushScale = {4:0.000}f, Friction = {5:0.000}f",
                best.FacingLag, best.Grip, best.DriftGrip, best.DragScale, best.PushScale, best.Friction));
            report.AppendLine(string.Format(CultureInfo.InvariantCulture, "At 1.5 s: median {0:0.000} m, worst {1:0.000} m",
                Median(errors.Select(e => e[last])), errors.Max(e => e[last])));
            report.Append(Table(all, errors));
            report.AppendLine("Per clip (kind, source, first sample time, error at 0.5 / 1.0 / 1.5 s):");
            for (int i = 0; i < all.Count; i++)
                report.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-14} {1,-28} {2,8:0.00} {3,6:0.00} {4,6:0.00} {5,6:0.00}",
                    all[i].Kind, all[i].Source, all[i].Samples[0].Time, errors[i][0], errors[i][1], errors[i][2]));

            string logs = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs");
            Directory.CreateDirectory(logs);
            File.WriteAllText(Path.Combine(logs, "scooter-fit.txt"), report.ToString());
            Debug.Log(report.ToString());
        }

        /// <summary>Tries each knob in turn at 9 points across its range around the best so far, halving the ranges each round</summary>
        static ScooterFit CoordinateSearch(List<Clip> all, ScooterFit start,
            (string name, float low, float high, Func<ScooterFit, float> read, Func<ScooterFit, float, ScooterFit> write)[] knobs,
            int rounds, out float bestCost)
        {
            const int POINTS = 9;
            ScooterFit best = start;
            bestCost = Cost(all, best);
            for (int round = 0; round < rounds; round++)
            {
                foreach (var knob in knobs)
                {
                    float span = (knob.high - knob.low) / (1 << round);
                    float centre = knob.read(best);
                    for (int i = 0; i < POINTS; i++)
                    {
                        float v = Mathf.Clamp(centre - span / 2f + span * i / (POINTS - 1), knob.low, knob.high);
                        ScooterFit trial = knob.write(best, v);
                        float cost = Cost(all, trial);
                        if (cost < bestCost)
                        {
                            bestCost = cost;
                            best = trial;
                        }
                    }
                }
            }
            return best;
        }

        static float Cost(List<Clip> all, in ScooterFit fit)
        {
            float sum = 0f;
            foreach (Clip clip in all)
                foreach (float e in ReplayErrors(clip, fit, HORIZONS))
                    sum += e;
            return sum;
        }
    }
}
