using UnityEngine;

/// <summary>
/// The sound of another player depositing a package worth a big multiple of its price. A package's multiple is
/// 2 to the power of its steals (the stamp's "×2", "×4"...), so "big" is ×4 and up: stolen twice or more. The golden
/// order and the Mother Lode never multiply. Nothing new is played: the normal deposit sound, pitched down so it
/// is heavy, with the golden deposit's chime over it that climbs a step for each further steal, and a short echo. It is
/// quieter than a normal deposit. Every machine plays it for every deposit but its own player's: a split-screen
/// machine plays it once, for all the players on it (OrderHandler calls it as a delivery is shown)
/// </summary>
public static class BigDeposit
{
    /// <summary>The fewest steals that make a deposit big: 2, or a ×4 package</summary>
    public const int MIN_STEALS = 2;

    /// <summary>The deep layer's pitch: the normal deposit sound, down</summary>
    public const float DEEP_PITCH = 0.75f;

    /// <summary>The chime's pitch at the first big tier (×4), and how far each further steal raises it</summary>
    public const float CHIME_PITCH = 0.9f;
    public const float CHIME_STEP = 0.1f;
    public const float CHIME_MAX_PITCH = 1.3f;

    /// <summary>How loud each layer plays against its own clip's set volume: together under one normal deposit</summary>
    public const float DEEP_VOLUME = 0.5f;
    public const float CHIME_VOLUME = 0.3f;

    const float ECHO_DELAY_MS = 160f;
    const float ECHO_DECAY = 0.35f;

    /// <summary>The package's multiple of its price after some steals: ×1, ×2, ×4...</summary>
    public static int Multiple(int steals)
    {
        return 1 << Mathf.Clamp(steals, 0, StealValueRules.MAX_COUNTED_STEALS);
    }

    /// <summary>Whether a deposit of an order is big: stolen enough times, and of a kind that multiplies</summary>
    public static bool IsBig(Constants.OrderValue tier, bool isLode, int steals)
    {
        return !isLode && tier != Constants.OrderValue.Golden && steals >= MIN_STEALS;
    }

    /// <summary>The chime's pitch for a big deposit: a step higher for each steal past the first big tier</summary>
    public static float ChimePitch(int steals)
    {
        return Mathf.Min(CHIME_MAX_PITCH, CHIME_PITCH + CHIME_STEP * Mathf.Max(0, steals - MIN_STEALS));
    }

    /// <summary>
    /// Whether this machine plays it for a deposit by a seat: only when somebody here other than the depositor can hear
    /// it. A player's own deposit already plays the normal sound, and a machine whose only player deposited has no one else
    /// </summary>
    public static bool Heard(int depositorSeat, int[] localSeats)
    {
        if (localSeats == null)
            return false;

        foreach (int seat in localSeats)
        {
            if (seat != depositorSeat)
                return true;
        }
        return false;
    }

    /// <summary>Plays the sound for a deposit on this machine, if it is big and anyone here other than the depositor can hear it</summary>
    public static void Play(Order order, int depositorSeat)
    {
        if (order == null || !IsBig(order.Value, order.IsLode, order.Steals))
            return;

        PlayerInstantiate players = PlayerInstantiate.Instance;
        if (players == null)
            return;

        System.Collections.Generic.List<int> locals = new System.Collections.Generic.List<int>();
        foreach (PlayerSlot slot in players.Roster.LocalPlayers)
            locals.Add(slot.Index);
        if (!Heard(depositorSeat, locals.ToArray()))
            return;

        SoundManager sounds = SoundManager.Instance;
        AudioObject deep = sounds != null ? sounds.GetSFX("dropoff") : null;
        AudioObject chime = sounds != null ? sounds.GetSFX("final_dropoff") : null;
        if (deep == null || deep.clip == null)
            return;

        Layer(sounds, deep.clip, deep.volume * DEEP_VOLUME, DEEP_PITCH, true);
        if (chime != null && chime.clip != null)
            Layer(sounds, chime.clip, chime.volume * CHIME_VOLUME, ChimePitch(order.Steals), true);
    }

    // One layer: a source of its own that echoes, and goes when its sound and echo are done
    static void Layer(SoundManager sounds, AudioClip clip, float volume, float pitch, bool echo)
    {
        GameObject prefab = sounds.AudioSourcePrefab;
        if (prefab == null)
            return;

        GameObject holder = Object.Instantiate(prefab);
        holder.name = "BigDepositSound";
        AudioSource source = holder.GetComponent<AudioSource>();
        sounds.SwitchSource(ref source, "SFX");
        source.spatialBlend = 0f;
        source.loop = false;
        source.clip = clip;
        source.volume = Mathf.Clamp01(volume);
        source.pitch = pitch;

        if (echo)
        {
            AudioEchoFilter filter = holder.AddComponent<AudioEchoFilter>();
            filter.delay = ECHO_DELAY_MS;
            filter.decayRatio = ECHO_DECAY;
            filter.dryMix = 1f;
            filter.wetMix = 0.6f;
        }

        holder.SetActive(true);
        source.Play();
        Object.Destroy(holder, clip.length / Mathf.Max(0.1f, pitch) + 1.5f);
    }
}
