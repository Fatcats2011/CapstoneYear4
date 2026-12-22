using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// TEMPORARY playtest data logger. Remove after the playtest by deleting the folder Assets/Scripts/Temp/PlaytestLog
/// (nothing else refers to it). It listens to what the game already raises and, on the machine that runs the rules
/// (this PC offline, the host online), writes CSV files into PlaytestData in the game's data folder
/// (Application.persistentDataPath; on Windows %USERPROFILE%\AppData\LocalLow\&lt;company&gt;\&lt;game&gt;\PlaytestData):
/// - matches.csv: one row per match (rules played, who played, length, how it ended)
/// - players.csv: one row per seat per match (placement, score, money, deliveries, steals, boosts, distance, first boost)
/// - events.csv: one row per notable thing (deliver, steal, fall, bump, clash, boost) with seconds in and where
/// - positions.csv: every seat's position once a second, for heat maps (x and z are the map's ground plane)
/// - perf.csv: one row per match (average fps, 1% low, worst hitch) with the graphics settings and the PC's specs
/// - rules.csv: one row each time the host's match rules (mode and mutators) change in the menus
/// A match that is left before the results is still logged, as abandoned. Rows are appended; files are never cleared.
/// </summary>
public class PlaytestLog : MonoBehaviour
{
    const string FOLDER = "PlaytestData";
    const int SEATS = Constants.MAX_PLAYERS;
    const float SKIP_FRAMES_SECONDS = 2f; // the start of a match loads things: its hitches aren't the game's
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    class Seat
    {
        public bool Present, Bot, Local;
        public int[] Delivered = new int[4]; // Easy, Medium, Hard, Golden
        public int Steals, GoldenSteals, Robbed, Falls, Bumps, Clashes, Boosts;
        public float BoostSeconds, Metres;
        public int[] Money = new int[MoneyRules.SOURCES];
        public bool WasBoosting, HasPlace;
        public Vector3 LastPlace;

        // The boost ring: when the boost first filled, when it was first spent, and what the player was shown meanwhile
        public BoostRing Ring;
        public float LastWait; // the ring's seconds-full last frame (the boost zeroes it as it goes)
        public float FirstReady = -1f, FirstBoost = -1f, WaitAtFirstBoost = -1f, MaxWait;
        public bool PromptAtFirstBoost, HintAtFirstBoost;
    }

    readonly Seat[] seats = new Seat[SEATS];
    readonly List<float> frames = new List<float>();
    readonly List<string> positionRows = new List<string>();
    GameManager watched;
    bool listening, inMatch, wasOnline;
    float matchStart, matchSeconds, sampleTimer;
    DateTime startedAt;
    int matchNumber;
    string matchId;
    HouseRules rules, lastRules;
    bool haveRules;
    GameState lastState = GameState.Default;
    bool goldenReached;
    string folder;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<PlaytestLog>() != null)
            return;
        GameObject holder = new GameObject(nameof(PlaytestLog));
        DontDestroyOnLoad(holder);
        holder.AddComponent<PlaytestLog>();
    }

    void Awake()
    {
        folder = Path.Combine(Application.persistentDataPath, FOLDER);
        try { Directory.CreateDirectory(folder); }
        catch (Exception e) { Debug.LogWarning("PlaytestLog: no folder: " + e.Message); enabled = false; return; }
        Debug.Log("PlaytestLog writing to " + folder);
        Listen(true);
    }

    void OnDestroy()
    {
        Listen(false);
        Watch(null);
        if (inMatch)
            Finish(false);
    }

    void OnApplicationQuit()
    {
        if (inMatch)
            Finish(false);
    }

    void Listen(bool on)
    {
        if (on == listening)
            return;
        listening = on;
        if (on)
        {
            FeatSync.Delivered += OnDelivered;
            FeatSync.Stole += OnStole;
            FeatSync.Robbed += OnRobbed;
            FeatSync.Sank += OnSank;
            FeatSync.Bumped += OnBumped;
            FeatSync.Struck += OnStruck;
            MoneySync.Earned += OnEarned;
        }
        else
        {
            FeatSync.Delivered -= OnDelivered;
            FeatSync.Stole -= OnStole;
            FeatSync.Robbed -= OnRobbed;
            FeatSync.Sank -= OnSank;
            FeatSync.Bumped -= OnBumped;
            FeatSync.Struck -= OnStruck;
            MoneySync.Earned -= OnEarned;
        }
    }

    void Update()
    {
        if (GameManager.Instance != watched)
            Watch(GameManager.Instance);
        WatchRules();
        if (inMatch)
            Sample(Time.deltaTime, Time.unscaledDeltaTime);
    }

    void Watch(GameManager manager)
    {
        if (watched != null)
            watched.StateApplied -= OnState;
        watched = manager;
        if (watched != null)
            watched.StateApplied += OnState;
    }

    static bool IsDriving(GameState state)
    {
        return state == GameState.Begin || state == GameState.MainLoop || state == GameState.FinalPackage;
    }

    void OnState(GameState state)
    {
        lastState = state;

        if (state == GameState.Begin && !inMatch && GameAuthority.IsAuthority)
            BeginMatch();
        else if (state == GameState.FinalPackage || state == GameState.GoldenCutscene)
            goldenReached = true;
        else if (state == GameState.Results && inMatch)
            Finish(true);
        else if (inMatch && (state == GameState.Menu || state == GameState.PlayerSelect))
            Finish(false); // left before the results. Not Loading: the golden round is a load, and with no golden round the results follow the match (Begin to Results)
    }

    // The host's rules in the menus: one row each time they change (and the first time they are seen)
    void WatchRules()
    {
        HouseRules now = HouseRules.Current;
        if (haveRules && now.Equals(lastRules))
            return;

        string changed = haveRules ? ChangedRules(lastRules, now) : "initial";
        haveRules = true;
        lastRules = now;
        Append("rules.csv",
            "date_time,state,changed,mode,waves,length,speed_pct,steals,golden,bots,low_gravity,high_gravity,bounce,round_minutes,tutorial",
            Row(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Inv), lastState, changed, now.Mode, now.Waves, now.Length,
                now.SpeedPercent, now.Steals, now.GoldenOrder, now.Bots, now.LowGravity, now.HighGravity, now.Bounce,
                now.RoundMinutes, now.Tutorial));
    }

    static string ChangedRules(HouseRules a, HouseRules b)
    {
        List<string> parts = new List<string>();
        if (a.Mode != b.Mode) parts.Add("mode " + a.Mode + ">" + b.Mode);
        if (a.Waves != b.Waves) parts.Add("waves " + a.Waves + ">" + b.Waves);
        if (a.Length != b.Length) parts.Add("length " + a.Length + ">" + b.Length);
        if (a.SpeedPercent != b.SpeedPercent) parts.Add("speed " + a.SpeedPercent + ">" + b.SpeedPercent);
        if (a.Steals != b.Steals) parts.Add("steals " + b.Steals);
        if (a.GoldenOrder != b.GoldenOrder) parts.Add("golden " + b.GoldenOrder);
        if (a.Bots != b.Bots) parts.Add("bots " + b.Bots);
        if (a.LowGravity != b.LowGravity) parts.Add("low gravity " + b.LowGravity);
        if (a.HighGravity != b.HighGravity) parts.Add("high gravity " + b.HighGravity);
        if (a.Bounce != b.Bounce) parts.Add("bounce " + a.Bounce + ">" + b.Bounce);
        if (a.RoundMinutes != b.RoundMinutes) parts.Add("round " + a.RoundMinutes + ">" + b.RoundMinutes);
        if (a.Tutorial != b.Tutorial) parts.Add("tutorial " + b.Tutorial);
        return string.Join("; ", parts);
    }

    void BeginMatch()
    {
        inMatch = true;
        goldenReached = false;
        matchNumber++;
        startedAt = DateTime.Now;
        matchStart = Time.realtimeSinceStartup;
        matchSeconds = 0f;
        sampleTimer = 0f;
        frames.Clear();
        positionRows.Clear();
        matchId = startedAt.ToString("yyyyMMdd-HHmmss", Inv);
        wasOnline = GameAuthority.IsOnline;

        for (int i = 0; i < SEATS; i++)
            seats[i] = new Seat();
        if (PlayerInstantiate.Instance != null)
        {
            foreach (PlayerSlot slot in PlayerInstantiate.Instance.Roster.Players)
            {
                if (slot.Index < 0 || slot.Index >= SEATS)
                    continue;
                Seat seat = seats[slot.Index];
                seat.Present = true;
                seat.Local = slot.IsLocal;
                seat.Bot = slot.IsBot;
            }
        }
    }

    // Per frame: seconds in the match, frame times, boosts, distance driven, and a position a second
    void Sample(float dt, float unscaledDt)
    {
        matchSeconds = Time.realtimeSinceStartup - matchStart;
        bool driving = IsDriving(lastState);
        if (driving && matchSeconds > SKIP_FRAMES_SECONDS)
            frames.Add(unscaledDt);

        bool sampleNow = false;
        if (driving)
        {
            sampleTimer += dt;
            if (sampleTimer >= 1f)
            {
                sampleTimer -= 1f;
                sampleNow = true;
            }
        }

        for (int i = 0; i < SEATS; i++)
        {
            Seat seat = seats[i];
            OrderHandler handler = OrderSync.HandlerIn(i);
            if (seat == null || handler == null)
                continue;

            if (!seat.Present)
            {
                seat.Present = true; // a seat the roster missed (online remote)
                seat.Bot = handler.ball != null && handler.ball.DrivenByBot;
            }
            else if (handler.ball != null && handler.ball.DrivenByBot)
                seat.Bot = true;

            if (!driving)
            {
                seat.HasPlace = false;
                seat.WasBoosting = false;
                continue;
            }

            if (seat.Ring == null && handler.transform.parent != null)
                seat.Ring = handler.transform.parent.GetComponentInChildren<BoostRing>(true);
            float wait = seat.Ring != null ? seat.Ring.TimeFull : 0f;
            if (wait > 0f && seat.FirstReady < 0f)
                seat.FirstReady = matchSeconds;
            if (wait > seat.MaxWait)
                seat.MaxWait = wait;

            bool boosting = handler.IsBoosting;
            if (boosting && !seat.WasBoosting)
                BoostStarted(i, seat);
            if (boosting)
                seat.BoostSeconds += dt;
            seat.WasBoosting = boosting;
            seat.LastWait = wait;

            Vector3 place = handler.transform.position;
            if (seat.HasPlace && dt > 0f)
            {
                float metres = new Vector2(place.x - seat.LastPlace.x, place.z - seat.LastPlace.z).magnitude;
                if (metres <= 80f * dt) // a faster jump is a respawn
                    seat.Metres += metres;
            }
            seat.LastPlace = place;
            seat.HasPlace = true;

            if (sampleNow)
                positionRows.Add(Row(matchId, F(matchSeconds, "0"), "P" + (i + 1), seat.Bot ? "bot" : "human",
                    F(place.x, "0.0"), F(place.y, "0.0"), F(place.z, "0.0")));
        }
    }

    // A boost began: what the player had been shown while it waited full (the ring zeroed it this frame, so last frame's)
    void BoostStarted(int index, Seat seat)
    {
        seat.Boosts++;
        float wait = seat.LastWait;
        bool prompt = BoostRingRules.ShowPrompt(BoostPrompts.WithPeopleOnline(), BoostPrompts.OnlineMatches, seat.Bot, wait);
        bool hint = !seat.Bot && BoostRingRules.OfferIdleHint(wait);
        if (seat.FirstBoost < 0f)
        {
            seat.FirstBoost = matchSeconds;
            seat.WaitAtFirstBoost = wait;
            seat.PromptAtFirstBoost = prompt;
            seat.HintAtFirstBoost = hint;
        }
        if (GameAuthority.IsAuthority && lastState != GameState.Tutorial)
            LogEvent(index, "boost", "waited=" + F(wait, "0.0") + "s prompt=" + prompt + " hint=" + hint);
    }

    Seat SeatOf(int index)
    {
        return inMatch && index >= 0 && index < SEATS ? seats[index] : null;
    }

    void OnDelivered(int seat, Constants.OrderValue value)
    {
        Seat s = SeatOf(seat);
        if (s == null || !Counts()) return;
        int tier = value == Constants.OrderValue.Easy ? 0 : value == Constants.OrderValue.Medium ? 1
            : value == Constants.OrderValue.Hard ? 2 : 3; // Golden
        s.Delivered[tier]++;
        LogEvent(seat, "deliver", value.ToString());
    }

    void OnStole(int seat, bool golden)
    {
        Seat s = SeatOf(seat);
        if (s == null || !Counts()) return;
        s.Steals++;
        if (golden) s.GoldenSteals++;
        LogEvent(seat, golden ? "steal_golden" : "steal", "");
    }

    void OnRobbed(int seat)
    {
        Seat s = SeatOf(seat);
        if (s == null || !Counts()) return;
        s.Robbed++;
        LogEvent(seat, "robbed", "");
    }

    void OnSank(int seat)
    {
        Seat s = SeatOf(seat);
        if (s == null || !Counts()) return;
        s.Falls++;
        LogEvent(seat, "fell_in_water", "");
    }

    void OnBumped(int bumper, int victim, float strength)
    {
        Seat s = SeatOf(bumper);
        if (s == null || !Counts()) return;
        s.Bumps++;
        LogEvent(bumper, "bump", "victim=P" + (victim + 1) + " strength=" + F(strength, "0.00"));
    }

    void OnStruck(int attacker, int victim, bool steal, bool golden)
    {
        if (steal || !Counts()) return;
        Seat a = SeatOf(attacker), v = SeatOf(victim);
        if (a != null) a.Clashes++;
        if (v != null) v.Clashes++;
        LogEvent(attacker, "clash", "with=P" + (victim + 1));
    }

    void OnEarned(int seat, MoneySource source, int amount)
    {
        Seat s = SeatOf(seat);
        if (s == null || amount <= 0) return;
        s.Money[(int)source] += amount;
    }

    // Only the machine that runs the rules, and not the tutorial
    bool Counts()
    {
        return GameAuthority.IsAuthority && lastState != GameState.Tutorial;
    }

    void LogEvent(int seat, string what, string detail)
    {
        OrderHandler handler = OrderSync.HandlerIn(seat);
        Vector3 at = handler != null ? handler.transform.position : Vector3.zero;
        Append("events.csv", "match_id,seconds,seat,event,detail,x,z",
            Row(matchId, F(matchSeconds, "0.0"), "P" + (seat + 1), what, detail, F(at.x, "0.0"), F(at.z, "0.0")));
    }

    void Finish(bool reachedResults)
    {
        inMatch = false;
        rules = HouseRules.Playing; // read here: at the Begin state the game has not set this match's rules yet

        // Placement by final money: ties share a place
        int[] score = new int[SEATS];
        for (int i = 0; i < SEATS; i++)
        {
            OrderHandler handler = OrderSync.HandlerIn(i);
            Seat s = seats[i];
            score[i] = handler != null ? handler.Score : s != null ? Sum(s.Money) : 0;
        }

        int players = 0, bots = 0, humans = 0, localHumans = 0;
        for (int i = 0; i < SEATS; i++)
        {
            if (seats[i] == null || !seats[i].Present) continue;
            players++;
            if (seats[i].Bot) bots++;
            else
            {
                humans++;
                if (seats[i].Local) localHumans++;
            }
        }

        string ended = reachedResults ? "results" : "abandoned";
        Append("matches.csv",
            "match_id,date_time,match_number,build,online,mode,waves,length,speed_pct,steals_rule,golden_rule,low_gravity,high_gravity,bounce,round_minutes,players,humans,bots,local_humans,seconds,reached_golden,ended,cpu_drivers",
            Row(matchId, startedAt.ToString("yyyy-MM-dd HH:mm:ss", Inv), matchNumber, Application.version,
                wasOnline, rules.Mode, rules.WavesPlayed, rules.Length, rules.SpeedPercent, rules.StealsOn, rules.GoldenOn,
                rules.LowGravity, rules.HighGravity, rules.Bounce, rules.RoundMinutes, players, humans, bots, localHumans,
                F(matchSeconds, "0"), goldenReached, ended, rules.HardBots ? "Hard" : "Normal"));

        for (int i = 0; i < SEATS; i++)
        {
            Seat s = seats[i];
            if (s == null || !s.Present) continue;
            int place = 1;
            for (int o = 0; o < SEATS; o++)
                if (o != i && seats[o] != null && seats[o].Present && score[o] > score[i])
                    place++;
            Append("players.csv",
                "match_id,match_number,seat,kind,local,place,score,money_deliveries,money_steals,money_golden,money_mode,easy,medium,hard,golden,steals,golden_steals,robbed,falls,bumps,clashes,boosts,boost_seconds,metres,first_ready_s,first_boost_s,wait_at_first_boost_s,prompt_at_first_boost,hint_at_first_boost,max_boost_wait_s,ended",
                Row(matchId, matchNumber, "P" + (i + 1), s.Bot ? "bot" : "human", s.Local, place, score[i],
                    s.Money[0], s.Money[1], s.Money[2], s.Money[3],
                    s.Delivered[0], s.Delivered[1], s.Delivered[2], s.Delivered[3],
                    s.Steals, s.GoldenSteals, s.Robbed, s.Falls, s.Bumps, s.Clashes, s.Boosts,
                    F(s.BoostSeconds, "0.0"), F(s.Metres, "0"),
                    F(s.FirstReady, "0.0"), F(s.FirstBoost, "0.0"), F(s.WaitAtFirstBoost, "0.0"),
                    s.FirstBoost >= 0f ? s.PromptAtFirstBoost.ToString() : "", s.FirstBoost >= 0f ? s.HintAtFirstBoost.ToString() : "",
                    F(s.MaxWait, "0.0"), ended));
        }

        WritePositions();
        WritePerf(players, localHumans);
    }

    void WritePositions()
    {
        if (positionRows.Count == 0)
            return;
        try
        {
            string path = Path.Combine(folder, "positions.csv");
            bool fresh = !File.Exists(path);
            using (StreamWriter writer = new StreamWriter(path, true, new UTF8Encoding(false)))
            {
                if (fresh) writer.WriteLine("match_id,seconds,seat,kind,x,y,z");
                foreach (string row in positionRows)
                    writer.WriteLine(row);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("PlaytestLog: could not write positions.csv: " + e.Message);
        }
        positionRows.Clear();
    }

    // Frame rate over the driven part of the match, with the settings and the PC it ran on
    void WritePerf(int players, int localHumans)
    {
        if (frames.Count < 30)
            return;

        float total = 0f, worst = 0f;
        int over50 = 0, over100 = 0;
        foreach (float f in frames)
        {
            total += f;
            if (f > worst) worst = f;
            if (f > 0.05f) over50++;
            if (f > 0.1f) over100++;
        }
        float avgFps = frames.Count / Mathf.Max(total, 0.0001f);

        // 1% low: the frame rate of the slowest hundredth of the frames
        List<float> sorted = new List<float>(frames);
        sorted.Sort();
        int tail = Mathf.Max(1, sorted.Count / 100);
        float tailTotal = 0f;
        for (int i = sorted.Count - tail; i < sorted.Count; i++)
            tailTotal += sorted[i];
        float low1 = tail / Mathf.Max(tailTotal, 0.0001f);

        int quality = QualitySettings.GetQualityLevel();
        string qualityName = quality >= 0 && quality < QualitySettings.names.Length ? QualitySettings.names[quality] : quality.ToString();
        Append("perf.csv",
            "match_id,frames,avg_fps,low1pct_fps,worst_hitch_ms,frames_over_50ms,frames_over_100ms,players,local_humans,resolution,fullscreen,refresh_hz,vsync,target_fps,quality,msaa,gpu,graphics_api,vram_mb,cpu,cpu_threads,ram_mb,os,platform",
            Row(matchId, frames.Count, F(avgFps, "0.0"), F(low1, "0.0"), F(worst * 1000f, "0"), over50, over100, players, localHumans,
                Screen.width + "x" + Screen.height, Screen.fullScreenMode, F((float)Screen.currentResolution.refreshRateRatio.value, "0"),
                QualitySettings.vSyncCount, Application.targetFrameRate, qualityName, QualitySettings.antiAliasing,
                SystemInfo.graphicsDeviceName, SystemInfo.graphicsDeviceType, SystemInfo.graphicsMemorySize,
                SystemInfo.processorType, SystemInfo.processorCount, SystemInfo.systemMemorySize,
                SystemInfo.operatingSystem, Application.platform));
        frames.Clear();
    }

    static string F(float value, string format)
    {
        return value.ToString(format, Inv);
    }

    static int Sum(int[] values)
    {
        int total = 0;
        foreach (int v in values) total += v;
        return total;
    }

    static string Row(params object[] cells)
    {
        StringBuilder row = new StringBuilder();
        for (int i = 0; i < cells.Length; i++)
        {
            if (i > 0) row.Append(',');
            string cell = Convert.ToString(cells[i], Inv) ?? "";
            if (cell.IndexOfAny(new[] { ',', '"', '\n' }) >= 0)
                cell = "\"" + cell.Replace("\"", "\"\"") + "\"";
            row.Append(cell);
        }
        return row.ToString();
    }

    void Append(string file, string header, string row)
    {
        try
        {
            string path = Path.Combine(folder, file);
            bool fresh = !File.Exists(path);
            using (StreamWriter writer = new StreamWriter(path, true, new UTF8Encoding(false)))
            {
                if (fresh) writer.WriteLine(header);
                writer.WriteLine(row);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("PlaytestLog: could not write " + file + ": " + e.Message);
        }
    }
}
