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
        /// <summary>The horizons (seconds) the held-out check reports, for the brief's fallback horizons</summary>
        static readonly float[] HELD_OUT_HORIZONS = { 0.5f, 0.8f, 1.0f, 1.2f, 1.5f };
        /// <summary>The fit's target at the trusted horizon (metres)</summary>
        const float MEDIAN_TARGET = 2f, WORST_TARGET = 4f;
        /// <summary>The kind make_clips.py gives clips whose drift release paid a different tier from the charge it estimated
        /// at 10 samples a second: the replay cannot reproduce them, so they stay out of the fit and the gate</summary>
        const string RELEASE_MISMATCH = "release_mismatch";
        /// <summary>The kind make_clips.py gives every other window that releases a drift with no knock and is not already a
        /// fit clip: measured for RELEASE_ERROR only</summary>
        const string RELEASE_EXTRA = "release_extra";

        static List<Clip> clips;

        /// <summary>Every clip in the fixture, read once</summary>
        public static List<Clip> Clips()
        {
            if (clips == null)
                clips = Load(Path.Combine(Application.dataPath, "Tests", "Editor", "Fixtures", "ScooterClips.csv"));
            return clips;
        }

        /// <summary>The clips the fit, its gate and the held-out check use: every kind but the measurement-only ones</summary>
        public static List<Clip> FitClips() => Clips().Where(c => c.Kind != RELEASE_MISMATCH && c.Kind != RELEASE_EXTRA).ToList();

        /// <summary>Every clip that releases a drift (fit clips and measurement-only ones): what RELEASE_ERROR covers</summary>
        public static List<Clip> ReleaseClips() => Clips().Where(ReleasesADrift).ToList();

        /// <summary>Whether a drift ends inside the clip (the recorded drifting flag falls)</summary>
        public static bool ReleasesADrift(Clip clip)
        {
            for (int i = 1; i < clip.Samples.Length; i++)
                if (clip.Samples[i - 1].Input.Drift && !clip.Samples[i].Input.Drift)
                    return true;
            return false;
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
        static string Table(List<Clip> all, float[][] errors) => Table(all, errors, HORIZONS);

        static string Table(List<Clip> all, float[][] errors, float[] horizons)
        {
            var text = new StringBuilder();
            var kinds = new List<string> { "all" };
            kinds.AddRange(all.Select(c => c.Kind).Distinct());
            foreach (string kind in kinds)
            {
                int[] pick = Enumerable.Range(0, all.Count).Where(i => kind == "all" || all[i].Kind == kind).ToArray();
                text.AppendFormat(CultureInfo.InvariantCulture, "{0,-14} {1,2} clips", kind, pick.Length);
                for (int h = 0; h < horizons.Length; h++)
                    text.AppendFormat(CultureInfo.InvariantCulture, " | {0:0.0}s median {1,5:0.00} worst {2,5:0.00}", horizons[h],
                        Median(pick.Select(i => errors[i][h])), pick.Max(i => errors[i][h]));
                text.AppendLine();
            }
            return text.ToString();
        }

        [Test]
        public void Clips_EveryKindIsThere()
        {
            // the counts make_clips.py cut from today's recordings: fewer means clips were lost
            var least = new Dictionary<string, int>
            {
                { "straight", 8 }, { "bend", 8 }, { "drift_in", 2 }, { "drift_counter", 8 }, { "drift_boost", 8 }, { "horn_boost", 4 },
                { RELEASE_MISMATCH, 6 }, { RELEASE_EXTRA, 49 },
            };
            List<Clip> all = Clips();
            foreach (var kind in least)
                Assert.That(all.Count(c => c.Kind == kind.Key), Is.GreaterThanOrEqualTo(kind.Value), kind.Key);
            Assert.That(all.All(c => c.Samples.Length == 30), "each clip is 30 samples (3 s)");
        }

        [Test]
        public void Replay_After1Point5Seconds_MedianWithin2m_WorstWithin4m()
        {
            List<Clip> all = FitClips();
            float[] errors = all.Select(c => ReplayError(c, ScooterFit.Default, ScooterFit.TRUSTED_HORIZON)).ToArray();
            string table = Table(all, Errors(all, ScooterFit.Default, HORIZONS));
            Debug.Log("ScooterFit.Default replay errors:\n" + table);
            Assert.LessOrEqual(Median(errors), MEDIAN_TARGET, table);
            Assert.LessOrEqual(errors.Max(), WORST_TARGET, table);
        }

        /// <summary>
        /// MEDIAN_ERROR and WORST_ERROR are the larger of the in-sample error and the held-out error (Search_HeldOutByMatch:
        /// each clip measured by a fit that never saw its match). The in-sample error is measured here; the held-out one is
        /// recorded as HELD_OUT_MEDIAN and HELD_OUT_WORST
        /// </summary>
        [Test]
        public void Replay_ErrorConstants_AreTheWorseOfInSampleAndHeldOut()
        {
            List<Clip> all = FitClips();
            float[] errors = all.Select(c => ReplayError(c, ScooterFit.Default, ScooterFit.TRUSTED_HORIZON)).ToArray();
            Assert.AreEqual(Mathf.Max(Median(errors), HELD_OUT_MEDIAN), ScooterFit.MEDIAN_ERROR, 0.01f);
            Assert.AreEqual(Mathf.Max(errors.Max(), HELD_OUT_WORST), ScooterFit.WORST_ERROR, 0.01f);
        }

        /// <summary>
        /// Search_HeldOutByMatch's median and worst error at TRUSTED_HORIZON (metres), copied by hand from its last run (it is
        /// too slow for every test run). To refresh: DOA_FIT_SEARCH=1 bash tools/run-tests.sh Search_HeldOutByMatch, then
        /// read the "all" line of the held-out table in the mirror's Logs/scooter-fit.txt (or the Unity log)
        /// </summary>
        const float HELD_OUT_MEDIAN = 0.87f, HELD_OUT_WORST = 3.26f;

        [Test]
        public void Replay_ReleaseErrorConstant_IsTheWorstReleaseClip()
        {
            List<Clip> releasing = ReleaseClips();
            float worst = releasing.Max(c => ReplayError(c, ScooterFit.Default, ScooterFit.TRUSTED_HORIZON));
            Assert.AreEqual(Mathf.Max(worst, ScooterFit.WORST_ERROR), ScooterFit.RELEASE_ERROR, 0.01f, releasing.Count + " clips release a drift");
        }

        /// <summary>
        /// The fit on clips cut from somewhere else (tools/make_clips.py --bots --out FILE, from the bot bench's matches: the
        /// game at the bench's frame rate), named by DOA_CLIPS=FILE. Writes the error table of the fit's kinds and of the
        /// release windows to FILE.errors.txt and the log, and holds the fit's kinds to the same median and worst as the
        /// fixture. Only runs with DOA_CLIPS set
        /// </summary>
        [Test]
        public void Replay_OtherClips_MedianWithin2m_WorstWithin4m()
        {
            string path = Environment.GetEnvironmentVariable("DOA_CLIPS");
            if (string.IsNullOrEmpty(path))
                Assert.Ignore("set DOA_CLIPS to a clip file to measure the fit on it");
            List<Clip> all = Load(path);
            List<Clip> fit = all.Where(c => c.Kind != RELEASE_MISMATCH && c.Kind != RELEASE_EXTRA).ToList();
            List<Clip> releasing = all.Where(ReleasesADrift).ToList();
            float[] errors = fit.Select(c => ReplayError(c, ScooterFit.Default, ScooterFit.TRUSTED_HORIZON)).ToArray();
            string table = "fit kinds:\n" + Table(fit, Errors(fit, ScooterFit.Default, HORIZONS))
                + "every clip releasing a drift:\n" + Table(releasing, Errors(releasing, ScooterFit.Default, HORIZONS))
                + "per fit clip at " + ScooterFit.TRUSTED_HORIZON + " s:\n"
                + string.Join("\n", fit.Select((c, i) => c.Kind + " " + c.Source + " " + c.Samples[0].Time.ToString("0.0", CultureInfo.InvariantCulture)
                    + " " + errors[i].ToString("0.00", CultureInfo.InvariantCulture))) + "\n";
            File.WriteAllText(path + ".errors.txt", table);
            Debug.Log("Replay errors on " + path + ":\n" + table);
            Assert.LessOrEqual(Median(errors), MEDIAN_TARGET, table);
            Assert.LessOrEqual(errors.Max(), WORST_TARGET, table);
        }

        /// <summary>
        /// Searches for ScooterFit over every fit clip (FitSearch) and writes the best fit and its error table to
        /// Logs/scooter-fit.txt (in the project the test runs in, appended) and the log. Only needed when the clips or the
        /// model change, so it runs only with DOA_FIT_SEARCH=1
        /// </summary>
        [Test]
        public void Search_PrintsBestFit()
        {
            if (Environment.GetEnvironmentVariable("DOA_FIT_SEARCH") != "1")
                Assert.Ignore("set DOA_FIT_SEARCH=1 to run the fit search");

            List<Clip> all = FitClips();
            ScooterFit best = FitSearch(all, out float bestCost);
            float[][] errors = Errors(all, best, HORIZONS);
            int last = HORIZONS.Length - 1;
            var report = new StringBuilder();
            report.AppendLine("== Scooter fit search, " + all.Count + " clips, summed error " + bestCost.ToString("0.00", CultureInfo.InvariantCulture));
            report.AppendLine(Describe(best));
            report.AppendLine(string.Format(CultureInfo.InvariantCulture, "At 1.5 s: median {0:0.000} m, worst {1:0.000} m",
                Median(errors.Select(e => e[last])), errors.Max(e => e[last])));
            report.Append(Table(all, errors));
            report.AppendLine("Per clip (kind, source, first sample time, error at 0.5 / 1.0 / 1.5 s):");
            for (int i = 0; i < all.Count; i++)
                report.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-14} {1,-28} {2,8:0.00} {3,6:0.00} {4,6:0.00} {5,6:0.00}",
                    all[i].Kind, all[i].Source, all[i].Samples[0].Time, errors[i][0], errors[i][1], errors[i][2]));
            List<Clip> releasing = ReleaseClips();
            float[][] released = Errors(releasing, best, HELD_OUT_HORIZONS);
            report.AppendLine("Clips releasing a drift (" + releasing.Count + ": fit clips, release_extra and release_mismatch):");
            report.Append(Table(releasing, released, HELD_OUT_HORIZONS));
            int at = HELD_OUT_HORIZONS.Length - 1;
            float[] sorted = released.Select(e => e[at]).OrderBy(x => x).ToArray();
            report.AppendLine(string.Format(CultureInfo.InvariantCulture, "At 1.5 s: count {0}, median {1:0.000}, 90th percentile {2:0.000}, worst {3:0.000} m",
                sorted.Length, Median(sorted), sorted[(int)(0.9f * (sorted.Length - 1))], sorted[sorted.Length - 1]));
            foreach (int i in Enumerable.Range(0, releasing.Count).OrderByDescending(i => released[i][at]).Take(3))
                report.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0,-16} {1,-28} {2,8:0.00} {3,6:0.000} m",
                    releasing[i].Kind, releasing[i].Source, releasing[i].Samples[0].Time, released[i][at]));
            Write(report.ToString());
        }

        /// <summary>
        /// Leave-one-match-out: for each match file in turn, fits on the clips from every other match and measures the fit on
        /// that match's clips, so every clip is measured by a fit that never saw it. Writes the held-out table (at 0.5, 0.8,
        /// 1.0, 1.2 and 1.5 s) to Logs/scooter-fit.txt and the log. Runs only with DOA_FIT_SEARCH=1
        /// </summary>
        [Test]
        public void Search_HeldOutByMatch()
        {
            if (Environment.GetEnvironmentVariable("DOA_FIT_SEARCH") != "1")
                Assert.Ignore("set DOA_FIT_SEARCH=1 to run the held-out check");

            List<Clip> all = FitClips();
            var held = new float[all.Count][];
            var report = new StringBuilder();
            report.AppendLine("== Held out by match, " + all.Count + " clips");
            foreach (string source in all.Select(c => c.Source).Distinct())
            {
                List<Clip> train = all.Where(c => c.Source != source).ToList();
                ScooterFit fit = FitSearch(train, out _);
                int count = 0;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].Source != source)
                        continue;
                    held[i] = ReplayErrors(all[i], fit, HELD_OUT_HORIZONS);
                    count++;
                }
                report.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-28} {1,2} clips held out; fit on {2}: {3}",
                    source, count, train.Count, Describe(fit)));
            }
            report.Append(Table(all, held, HELD_OUT_HORIZONS));
            report.AppendLine("Per clip (kind, source, first sample time, held-out error at 0.5 / 0.8 / 1.0 / 1.2 / 1.5 s):");
            for (int i = 0; i < all.Count; i++)
                report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "{0,-14} {1,-28} {2,8:0.00} {3,6:0.00} {4,6:0.00} {5,6:0.00} {6,6:0.00} {7,6:0.00}",
                    all[i].Kind, all[i].Source, all[i].Samples[0].Time, held[i][0], held[i][1], held[i][2], held[i][3], held[i][4]));
            Write(report.ToString());
        }

        static string Describe(in ScooterFit f)
        {
            return string.Format(CultureInfo.InvariantCulture,
                "FacingLag = {0:0.000}f, Grip = {1:0.000}f, DriftGrip = {2:0.000}f, DragScale = {3:0.000}f, PushScale = {4:0.000}f, Friction = {5:0.000}f",
                f.FacingLag, f.Grip, f.DriftGrip, f.DragScale, f.PushScale, f.Friction);
        }

        /// <summary>Appends to Logs/scooter-fit.txt in the project the test runs in, and logs</summary>
        static void Write(string text)
        {
            string logs = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs");
            Directory.CreateDirectory(logs);
            File.AppendAllText(Path.Combine(logs, "scooter-fit.txt"), text);
            Debug.Log(text);
        }

        static readonly (string name, float low, float high, Func<ScooterFit, float> read, Func<ScooterFit, float, ScooterFit> write)[] KNOBS =
        {
            ("FacingLag", 0.02f, 0.3f, f => f.FacingLag, (f, v) => { f.FacingLag = v; return f; }),
            ("Grip", 0f, 20f, f => f.Grip, (f, v) => { f.Grip = v; return f; }),
            ("DriftGrip", 0f, 10f, f => f.DriftGrip, (f, v) => { f.DriftGrip = v; return f; }),
            ("DragScale", 0.6f, 1.4f, f => f.DragScale, (f, v) => { f.DragScale = v; return f; }),
            ("PushScale", 0.6f, 1.2f, f => f.PushScale, (f, v) => { f.PushScale = v; return f; }),
            ("Friction", 0f, 15f, f => f.Friction, (f, v) => { f.Friction = v; return f; }),
        };

        /// <summary>
        /// The best ScooterFit for these clips, minimising the summed error at 0.5, 1.0 and 1.5 s. Drag, push and friction
        /// trade off against each other, so a single coordinate search stalls wherever it starts: Friction is stepped through
        /// its range a whole unit at a time with the rest searched at each, then all six are refined from the best of those
        /// </summary>
        static ScooterFit FitSearch(List<Clip> all, out float bestCost)
        {
            var others = KNOBS.Where(k => k.name != "Friction").ToArray();
            ScooterFit best = default;
            bestCost = float.MaxValue;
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
            return CoordinateSearch(all, best, KNOBS, 5, out bestCost);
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
