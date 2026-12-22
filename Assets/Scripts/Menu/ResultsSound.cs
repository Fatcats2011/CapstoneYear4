using UnityEngine;

/// <summary>
/// The results show's sounds (ResultsStage.Cue hands each cue here). Three sources, all on the game's sound-effects
/// mixer group so the options' effects volume scales them like every other effect: one for the one-shots (cymbal,
/// cheers, spotlight, tick), one looping for the drum (the roll, or the slow beat, one at a time, ended with a short
/// fade) and one looping for the crowd's murmur, which runs under the whole show and dips under a cheer. Stop silences
/// everything at once. Built by ResultsStageSetup; a cue with no clip is silent
/// </summary>
public class ResultsSound : MonoBehaviour
{
    // Each cue's volume against its clip as made (tools/results-stage/build_sounds.sh), 0 to 1. The results music plays at
    // 0.1 of a clip that averages -12.6 dB. The murmur and the roll sit under it; an arrival's cheer and the spotlight are
    // clear but small; the cymbal and the big cheer are the loudest of the show, and music, cymbal, big cheer and murmur
    // together stay under full scale (ResultsStageTests checks the sum from the clips' own peaks)
    public const float DRUM_ROLL_VOLUME = 0.6f;
    public const float DRUM_SLOW_VOLUME = 0.4f;
    public const float CYMBAL_VOLUME = 0.45f;
    public const float MURMUR_VOLUME = 0.5f;
    public const float CHEER_VOLUME = 0.35f;
    public const float BIG_CHEER_VOLUME = 0.45f;
    public const float SPOTLIGHT_VOLUME = 0.35f;
    public const float TICK_VOLUME = 0.4f;

    /// <summary>The drum ends (or gives way to the other) over this many seconds, so it never clicks</summary>
    public const float DRUM_FADE = 0.12f;

    /// <summary>The score count-up ticks at most this many times a second, so a fast count does not buzz</summary>
    public const float MAX_TICKS_PER_SECOND = 12f;

    /// <summary>Under a cheer the murmur drops to this share of its volume, for this long (a big cheer's longer), and comes back</summary>
    public const float DUCK_SHARE = 0.4f;
    public const float CHEER_DUCK = 1.2f;
    public const float BIG_CHEER_DUCK = 3f;
    public const float DUCK_FADE = 0.15f;

    /// <summary>Which drum is sounding</summary>
    internal enum Drum { None, Roll, Slow }

    [Tooltip("The one-shots (not looping)")]
    [SerializeField] AudioSource shots;
    [Tooltip("The drum (looping)")]
    [SerializeField] AudioSource drum;
    [Tooltip("The murmur (looping)")]
    [SerializeField] AudioSource murmur;
    [Tooltip("The show's sounds, by ResultsCue (DrumStop makes none)")]
    [SerializeField] AudioClip[] clips;

    Drum sounding;        // the drum playing now, or fading out
    Drum next;            // what follows once the drum has faded: None (silence), or the other drum
    bool fading;          // whether the drum is fading out
    bool murmuring;       // whether the murmur is on
    float duckLeft;       // seconds of dip still to hold
    float duck = 1f;      // the murmur's share of its volume now
    float lastTick = float.NegativeInfinity;

    internal AudioSource Shots => shots;
    internal AudioSource DrumSource => drum;
    internal AudioSource MurmurSource => murmur;
    internal AudioClip[] Clips => clips;

    /// <summary>The drum sounding, or fading out</summary>
    internal Drum Sounding => sounding;

    /// <summary>How many drums are sounding: never more than one</summary>
    internal int DrumsPlaying => sounding != Drum.None ? 1 : 0;

    /// <summary>Whether the murmur is on</summary>
    internal bool Murmuring => murmuring;

    /// <summary>The murmur's volume right now, with any dip</summary>
    internal float MurmurNow => murmur != null ? murmur.volume : 0f;

    /// <summary>How many ticks have sounded, and how many were asked for (tests)</summary>
    internal int TicksPlayed { get; private set; }
    internal int TicksAsked { get; private set; }

    /// <summary>A cue's volume, 0 to 1</summary>
    public static float VolumeOf(ResultsCue cue)
    {
        switch (cue)
        {
            case ResultsCue.DrumRoll: return DRUM_ROLL_VOLUME;
            case ResultsCue.DrumSlow: return DRUM_SLOW_VOLUME;
            case ResultsCue.Cymbal: return CYMBAL_VOLUME;
            case ResultsCue.Murmur: return MURMUR_VOLUME;
            case ResultsCue.Cheer: return CHEER_VOLUME;
            case ResultsCue.BigCheer: return BIG_CHEER_VOLUME;
            case ResultsCue.Spotlight: return SPOTLIGHT_VOLUME;
            case ResultsCue.Tick: return TICK_VOLUME;
            default: return 0f;
        }
    }

    AudioClip ClipOf(ResultsCue cue)
    {
        int index = (int)cue;
        return clips != null && index < clips.Length ? clips[index] : null;
    }

    void Update()
    {
        Advance(Time.unscaledDeltaTime);
    }

    void OnDisable()
    {
        Stop();
    }

    /// <summary>Plays a cue (a stage's Cue)</summary>
    public void Play(ResultsCue cue)
    {
        Play(cue, Time.unscaledTime);
    }

    internal void Play(ResultsCue cue, float now)
    {
        switch (cue)
        {
            case ResultsCue.Murmur:
                StartMurmur();
                break;
            case ResultsCue.DrumRoll:
                SwitchDrum(Drum.Roll);
                break;
            case ResultsCue.DrumSlow:
                SwitchDrum(Drum.Slow);
                break;
            case ResultsCue.DrumStop:
                SwitchDrum(Drum.None);
                break;
            case ResultsCue.Cheer:
                Shot(cue);
                Dip(CHEER_DUCK);
                break;
            case ResultsCue.BigCheer:
                Shot(cue);
                Dip(BIG_CHEER_DUCK);
                break;
            case ResultsCue.Tick:
                TicksAsked++;
                if (now - lastTick < 1f / MAX_TICKS_PER_SECOND)
                    break;
                lastTick = now;
                if (Shot(cue))
                    TicksPlayed++;
                break;
            default:
                Shot(cue);
                break;
        }
    }

    // A one-shot at its volume: whether there was a clip to play
    bool Shot(ResultsCue cue)
    {
        AudioClip clip = ClipOf(cue);
        if (shots == null || clip == null)
            return false;
        shots.PlayOneShot(clip, VolumeOf(cue));
        return true;
    }

    void StartMurmur()
    {
        AudioClip clip = ClipOf(ResultsCue.Murmur);
        if (murmur == null || clip == null || murmuring)
            return;
        murmuring = true;
        murmur.clip = clip;
        murmur.volume = MURMUR_VOLUME * duck;
        murmur.Play();
    }

    // The murmur dips for this long under a cheer (a later cheer's dip never cuts an earlier one's short)
    void Dip(float seconds)
    {
        duckLeft = Mathf.Max(duckLeft, seconds);
    }

    // The drum becomes this one (None: silence). The sounding drum fades out first; with nothing sounding it starts at once
    void SwitchDrum(Drum to)
    {
        if (to == Drum.None)
        {
            if (sounding == Drum.None)
                return;
            fading = true;
            next = Drum.None;
            return;
        }
        if (sounding == Drum.None)
        {
            StartDrum(to);
            return;
        }
        if (sounding == to && !fading)
            return;
        fading = true;
        next = to;
    }

    void StartDrum(Drum which)
    {
        AudioClip clip = ClipOf(which == Drum.Roll ? ResultsCue.DrumRoll : ResultsCue.DrumSlow);
        fading = false;
        next = Drum.None;
        if (drum == null || clip == null)
        {
            sounding = Drum.None;
            return;
        }
        sounding = which;
        drum.clip = clip;
        drum.volume = VolumeOf(which == Drum.Roll ? ResultsCue.DrumRoll : ResultsCue.DrumSlow);
        drum.Play();
    }

    /// <summary>The sound moves on by this many seconds: the drum's fade, the murmur's dip</summary>
    internal void Advance(float seconds)
    {
        if (fading && drum != null)
        {
            float full = VolumeOf(sounding == Drum.Roll ? ResultsCue.DrumRoll : ResultsCue.DrumSlow);
            drum.volume = Mathf.Max(0f, drum.volume - full * seconds / DRUM_FADE);
            if (drum.volume <= 0f)
            {
                drum.Stop();
                Drum then = next;
                sounding = Drum.None;
                fading = false;
                next = Drum.None;
                if (then != Drum.None)
                    StartDrum(then);
            }
        }

        if (murmuring && murmur != null)
        {
            duckLeft = Mathf.Max(0f, duckLeft - seconds);
            float target = duckLeft > 0f ? DUCK_SHARE : 1f;
            duck = Mathf.MoveTowards(duck, target, (1f - DUCK_SHARE) * seconds / DUCK_FADE);
            murmur.volume = MURMUR_VOLUME * duck;
        }
    }

    /// <summary>Silences everything at once: every loop and every one-shot</summary>
    public void Stop()
    {
        if (shots != null)
            shots.Stop();
        if (drum != null)
            drum.Stop();
        if (murmur != null)
        {
            murmur.Stop();
            murmur.volume = MURMUR_VOLUME;
        }
        sounding = next = Drum.None;
        fading = murmuring = false;
        duckLeft = 0f;
        duck = 1f;
    }
}
