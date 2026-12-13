using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Every pad's shaking, in one place. Each pad has a voice (HapticVoice) that plays patterns over a held rumble
/// (HapticRules has every pattern and number); this writes the motors each frame, at the Rumble setting's strength
/// (Comfort.Level), and only when they change. It stops every pad when the game is paused, leaves the match (the results,
/// the lobby, the menus), loses focus, changes scene, or a pad goes. It also feels the moments this machine hears of by
/// seat: a delivery (ScoreFeedback), the river and the respawn (RespawnFeedback), the timed modes' lines (ModeFeedback),
/// and watches the clock for the 3, 2, 1, GO, the round's last ten seconds and the potato's fuse. Each goes to that
/// seat's Rumbler, which only shakes a pad on this machine (never a CPU driver's or another machine's player). Made at
/// launch and kept between scenes
/// </summary>
public class Haptics : MonoBehaviour
{
    // A pad's voice and the motors last written to it (negative: none yet)
    class PadVoice
    {
        public readonly HapticVoice Voice = new HapticVoice();
        public float Low = -1f, High = -1f;
    }

    static Haptics instance;
    static readonly Dictionary<Gamepad, PadVoice> voices = new Dictionary<Gamepad, PadVoice>();
    static readonly List<Gamepad> gone = new List<Gamepad>();
    static bool muted;

    /// <summary>The time patterns play by: real time, so a slowed or stopped game doesn't stretch a pulse</summary>
    internal static Func<float> Clock = () => Time.unscaledTime;

    // A motor change smaller than this isn't sent again
    const float WRITE_STEP = 0.005f;

    // What the clock watch last saw: the countdown's beat, the round's clock (NaN: not running), the fuse and its holder
    int lastBeat = -1;
    float lastDrivingFrom = float.NaN;
    float lastClock = float.NaN;
    int lastFuse = -1;
    int fuseHolder = ModeMatch.NONE;
    GameState lastState = GameState.Default;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        voices.Clear();
        muted = false;
        Clock = () => Time.unscaledTime;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (instance != null)
            return;
        GameObject holder = new GameObject(nameof(Haptics));
        DontDestroyOnLoad(holder);
        instance = holder.AddComponent<Haptics>();
    }

    // ---- Playing on a pad ----

    /// <summary>Plays a kind's pattern on a pad, scaled. False when it doesn't (no pad, muted, the setting OFF, a stronger one playing, too soon)</summary>
    public static bool Play(Gamepad pad, HapticKind kind, float scale = 1f)
    {
        if (pad == null || muted || Comfort.Level == RumbleLevel.Off)
            return false;
        return VoiceOf(pad).Voice.Play(kind, Clock(), scale);
    }

    /// <summary>Holds a rumble on a pad under its pulses (a drift), until EndHold</summary>
    public static void Hold(Gamepad pad, float low, float high)
    {
        if (pad == null || muted || Comfort.Level == RumbleLevel.Off)
            return;
        VoiceOf(pad).Voice.Hold(low, high);
    }

    /// <summary>Lets a pad's held rumble go</summary>
    public static void EndHold(Gamepad pad)
    {
        if (pad != null && voices.TryGetValue(pad, out PadVoice voice))
            voice.Voice.EndHold();
    }

    /// <summary>A short pulse on the pad of whoever changed the Rumble setting, at its new strength</summary>
    public static void Sample(Gamepad pad)
    {
        Play(pad, HapticKind.Sample);
    }

    /// <summary>Stops every pad now: every pulse and held rumble, motors to 0</summary>
    public static void StopAll()
    {
        foreach (KeyValuePair<Gamepad, PadVoice> pair in voices)
        {
            pair.Value.Voice.Stop();
            Write(pair.Key, pair.Value, 0f, 0f);
        }
    }

    /// <summary>A moment for the player in a seat: their Rumbler plays it, if their pad shakes here</summary>
    public static void Feel(int seat, HapticKind kind, float scale = 1f)
    {
        OrderHandler handler = OrderSync.HandlerIn(seat);
        if (handler != null)
            Feel(handler, kind, scale);
    }

    /// <summary>A moment for the player a part of the scooter's control object belongs to (their OrderHandler, BallDriving)</summary>
    public static void Feel(Component part, HapticKind kind, float scale = 1f)
    {
        Rumbler rumbler = part != null ? part.GetComponent<Rumbler>() : null;
        if (rumbler != null)
            rumbler.Play(kind, scale);
    }

    static PadVoice VoiceOf(Gamepad pad)
    {
        if (!voices.TryGetValue(pad, out PadVoice voice))
        {
            voice = new PadVoice();
            voices[pad] = voice;
        }
        return voice;
    }

    static void Write(Gamepad pad, PadVoice voice, float low, float high)
    {
        if (Mathf.Abs(low - voice.Low) < WRITE_STEP && Mathf.Abs(high - voice.High) < WRITE_STEP)
            return;
        voice.Low = low;
        voice.High = high;
        if (pad.added)
            pad.SetMotorSpeeds(low, high);
    }

    // ---- Listening ----

    void Awake()
    {
        InputSystem.ResetHaptics(); // nothing left shaking from before the game started
    }

    void OnEnable()
    {
        ScoreFeedback.Gained += HearGain;
        RespawnFeedback.Fell += HearFell;
        RespawnFeedback.Back += HearBack;
        ModeFeedback.Said += HearMode;
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged += SceneChanged;
        InputSystem.onDeviceChange += DeviceChanged;
    }

    void OnDisable()
    {
        ScoreFeedback.Gained -= HearGain;
        RespawnFeedback.Fell -= HearFell;
        RespawnFeedback.Back -= HearBack;
        ModeFeedback.Said -= HearMode;
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= SceneChanged;
        InputSystem.onDeviceChange -= DeviceChanged;
        StopAll();
    }

    void OnApplicationQuit()
    {
        InputSystem.ResetHaptics();
    }

    void HearGain(int seat, GainReason reason, int amount, string stamp)
    {
        Feel(seat, reason == GainReason.Golden ? HapticKind.GoldenDeliver : reason == GainReason.Lode ? HapticKind.LodeDeliver : HapticKind.Deliver);
    }

    void HearFell(int seat)
    {
        Feel(seat, HapticKind.Splash);
    }

    void HearBack(int seat)
    {
        Feel(seat, HapticKind.Respawn);
    }

    void HearMode(ModeLine line)
    {
        HapticKind kind = ModeKind(line.Kind);
        if (line.Seat >= 0 && kind != HapticKind.None)
            Feel(line.Seat, kind);
    }

    /// <summary>What a timed mode's line feels like to the player it's for (a player out is news, not felt)</summary>
    internal static HapticKind ModeKind(ModeLineKind kind)
    {
        switch (kind)
        {
            case ModeLineKind.CrownYours: return HapticKind.CrownTaken;
            case ModeLineKind.CrownTaken: return HapticKind.CrownLost;
            case ModeLineKind.Infected: return HapticKind.Infected;
            case ModeLineKind.Caught: return HapticKind.Caught;
            case ModeLineKind.LastFree: return HapticKind.LastFree;
            case ModeLineKind.PotatoYours: return HapticKind.PotatoYours;
            case ModeLineKind.PotatoPassed: return HapticKind.PotatoPassed;
            default: return HapticKind.None;
        }
    }

    void SceneChanged(Scene from, Scene to)
    {
        StopAll();
    }

    void DeviceChanged(InputDevice device, InputDeviceChange change)
    {
        if (!(device is Gamepad pad))
            return;

        switch (change)
        {
            case InputDeviceChange.Removed:
            case InputDeviceChange.Disconnected:
                // Nothing plays on when it comes back
                voices.Remove(pad);
                break;
            case InputDeviceChange.Added:
            case InputDeviceChange.Reconnected:
                voices.Remove(pad);
                pad.ResetHaptics();
                break;
        }
    }

    // ---- Each frame ----

    void Update()
    {
        GameManager game = GameManager.Instance;
        GameState state = game != null ? game.MainState : GameState.Default;
        bool paused = state == GameState.Paused || (PlayerInstantiate.Instance != null && PlayerInstantiate.Instance.IsPaused);

        // Paused or in the background: every pad stops, and nothing new plays until it's back
        bool muteNow = paused || !Application.isFocused;
        if (muteNow && !muted)
            StopAll();
        muted = muteNow;

        // Out of the match (the results, the lobby, the menus): every pad stops
        if (state != lastState && HapticRules.MatchLive(lastState, false) && !HapticRules.MatchLive(state, false))
            StopAll();
        lastState = state;

        if (!muted && HapticRules.MatchLive(state, false))
            WatchClock();
        else
            ForgetClock();

        WriteMotors();
    }

    // The 3, 2, 1, GO; the round's last ten seconds; the potato's fuse
    void WatchClock()
    {
        float now = Time.time;

        float drivingFrom = PlayerInstantiate.DrivingFrom;
        if (drivingFrom != lastDrivingFrom)
        {
            lastDrivingFrom = drivingFrom;
            lastBeat = -1;
        }
        int beat = HapticRules.CountdownBeat(drivingFrom, PlayerInstantiate.DRIVE_COUNTDOWN, now);
        if (beat != lastBeat && beat >= 0)
            FeelEveryone(beat == 0 ? HapticKind.Go : HapticKind.Countdown);
        lastBeat = beat;

        OrderManager orders = OrderManager.Instance;
        ModeMatch match = ModeMatch.Current;
        bool potato = match != null && match.Mode == GameMode.HotPotato;
        if (orders != null && orders.GameStarted && orders.RoundRunning && !potato)
        {
            float clock = orders.GameTimer;
            if (HapticRules.HeartbeatCrossed(lastClock, clock))
                FeelEveryone(HapticKind.Heartbeat);
            lastClock = clock;
        }
        else
            lastClock = float.NaN;

        int holder = potato ? match.PotatoSeat : ModeMatch.NONE;
        if (holder != fuseHolder)
        {
            fuseHolder = holder;
            lastFuse = -1;
        }
        if (holder != ModeMatch.NONE)
        {
            int fuse = TimedModeRules.FuseSeconds(now, match.FuseEnd);
            if (HapticRules.FuseCrossed(lastFuse, fuse))
                Feel(holder, HapticKind.FuseTick);
            lastFuse = fuse;
        }
    }

    void ForgetClock()
    {
        lastBeat = -1;
        lastClock = float.NaN;
        lastFuse = -1;
        fuseHolder = ModeMatch.NONE;
    }

    // Every player on this machine (each Rumbler checks it has a pad)
    static void FeelEveryone(HapticKind kind)
    {
        PlayerInstantiate players = PlayerInstantiate.Instance;
        if (players == null)
            return;
        foreach (PlayerSlot slot in players.Roster.LocalPlayers)
        {
            Rumbler rumbler = slot.Player != null ? slot.Player.GetComponentInChildren<Rumbler>() : null;
            if (rumbler != null)
                rumbler.Play(kind);
        }
    }

    static void WriteMotors()
    {
        float now = Clock();
        RumbleLevel level = Comfort.Level;
        gone.Clear();
        foreach (KeyValuePair<Gamepad, PadVoice> pair in voices)
        {
            Gamepad pad = pair.Key;
            PadVoice voice = pair.Value;
            if (pad == null || !pad.added)
            {
                gone.Add(pad);
                continue;
            }

            float low = 0f, high = 0f;
            if (!muted)
            {
                voice.Voice.Motors(now, out low, out high);
                low = HapticRules.Motor(low, level);
                high = HapticRules.Motor(high, level);
            }
            Write(pad, voice, low, high);

            // A quiet pad with nothing to come is let go
            if (voice.Voice.Idle && voice.Low == 0f && voice.High == 0f)
                gone.Add(pad);
        }
        foreach (Gamepad pad in gone)
            voices.Remove(pad);
    }
}
