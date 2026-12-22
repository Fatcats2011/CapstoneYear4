using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>A camera position on the results stage (ResultsStage.Mark)</summary>
public enum StageShot { Wide, Reveal, Winner, Group }

/// <summary>How the results crowd behaves (ResultsCrowd)</summary>
public enum CrowdMood { Waiting, LeanIn, Cheer, BigCheer }

/// <summary>A sound of the results show (ResultsStage.Cue): silent until its clip is chosen</summary>
public enum ResultsCue { DrumRoll, DrumSlow, DrumStop, Cymbal, Murmur, Cheer, BigCheer, Spotlight, Tick }

/// <summary>
/// The results stage in a scene: the wooden awards podium (second, first, third and fourth from the audience's left), the
/// banner with the title, a spotlight and beam per step, a roaming spotlight per player, a light on the crowd, the standing
/// crowd, confetti, the spots the players stand on and wait on, and the camera marks. Everything seen stays hidden
/// during play: Open shows it behind the results' wipe, darkens the surroundings (the volume here and the renderers in
/// dimWhenOpen) and quiets the area (wandering pedestrians, moving platforms, order beacons); Close undoes all of it.
/// The stage's own axes: +z runs from the audience to the back, +x is the audience's right. Built by
/// ResultsStageSetup (DoA/Setup/Results Stage), one prefab placed in each match scene.
/// See docs/superpowers/specs/2026-12-20-results-stage-design.md
/// </summary>
public class ResultsStage : MonoBehaviour
{
    /// <summary>A player's ball's radius (PlayerAvatar's Ball Of Fun): its centre rests this far above what it stands on</summary>
    public const float BALL_RADIUS = 1f;

    /// <summary>Two players sharing the top step stand this far either side of its middle</summary>
    public const float TIE_SPREAD = 1.15f;

    /// <summary>The players waiting in front of the podium stand this far apart</summary>
    public const float WAIT_SPACING = 3.2f;

    // The step lights: warm, the winner's brighter and golden. The beams' brightness is the shader's _Intensity
    const float STEP_INTENSITY = 140f;
    const float WINNER_INTENSITY = 420f;
    const float BEAM_BRIGHTNESS = 0.22f;
    const float WINNER_BEAM_BRIGHTNESS = 0.5f;
    static readonly Color STEP_COLOUR = new Color(1f, 0.84f, 0.62f);
    static readonly Color WINNER_COLOUR = new Color(1f, 0.78f, 0.32f);

    // The roaming spotlights at full brightness
    const float ROAM_INTENSITY = 260f;
    const float ROAM_BEAM_BRIGHTNESS = 0.3f;

    /// <summary>The dimmed renderers' glow, as a share of their material's</summary>
    public const float DIM_EMISSION = 0.2f;

    /// <summary>
    /// The ghosts' horns' glow while open, as a share of their own: as bright as in a match, under the darkened exposure
    /// and the bloom they flared into blobs over the faces (Ryan, 2026-12-20)
    /// </summary>
    public const float HORN_GLOW = 0.33f;

    /// <summary>...and never brighter than this (the scene's guests wear the horns' material as made, far brighter than a player's)</summary>
    public const float HORN_PEAK = 2.5f;

    /// <summary>The horns' material (PhaseIndicator gives each player a copy of it, with the same name)</summary>
    public const string HORN_MATERIAL = "PlayerHorn";

    // Confetti: a burst for the winner, then a light drift while the results last
    const int CONFETTI_BURST = 260;
    const float CONFETTI_DRIFT = 9f;

    static readonly int EMISSION = Shader.PropertyToID("_EmissionColor");
    static readonly int BEAM_INTENSITY = Shader.PropertyToID("_Intensity");
    static readonly int BEAM_COLOUR = Shader.PropertyToID("_Color");

    [Tooltip("Everything seen: shown by Open, hidden by Close")]
    [SerializeField] GameObject show;
    [Tooltip("Each step's top, at its middle, by place (0: first)")]
    [SerializeField] Transform[] stepTops;
    [Tooltip("The middle of the waiting row in front of the podium, on the ground")]
    [SerializeField] Transform waitingRow;
    [Tooltip("The camera marks, by StageShot")]
    [SerializeField] Transform[] marks;
    [Tooltip("Each step's spotlight and its beam, by place")]
    [SerializeField] Light[] stepLights;
    [SerializeField] Renderer[] stepBeams;
    [Tooltip("The roaming spotlights (one per player) and their beams")]
    [SerializeField] Light[] roamLights;
    [SerializeField] Renderer[] roamBeams;
    [SerializeField] Light crowdWash;
    [SerializeField] ResultsCrowd crowd;
    [SerializeField] ParticleSystem confetti;
    [Tooltip("The show's sounds (ResultsSound: its sources, clips and volumes)")]
    [SerializeField] ResultsSound sound;
    [Tooltip("The banner's two lines")]
    [SerializeField] TMP_Text title;
    [SerializeField] TMP_Text mode;
    [Tooltip("Darkens the surroundings while open (exposure down, vignette): weight 1 open, 0 closed")]
    [SerializeField] Volume volume;
    [Tooltip("Glowing things nearby dimmed while open (the mansion's windows)")]
    [SerializeField] Renderer[] dimWhenOpen;
    [Tooltip("Which build of ResultsStageSetup made this (it rebuilds an older one)")]
    [SerializeField] int built;

    bool open;
    readonly List<GameObject> hidden = new List<GameObject>();  // what Open hid, to show again
    readonly List<Behaviour> stopped = new List<Behaviour>();   // what Open switched off, to switch on again
    readonly List<MaterialPropertyBlock> savedBlocks = new List<MaterialPropertyBlock>(); // dimWhenOpen's, before (null: none)
    struct Horn { public Renderer Renderer; public int Slot; public MaterialPropertyBlock Before; }
    readonly List<Horn> horns = new List<Horn>();                 // every horn toned down, with its slot's block before (null: none)
    static readonly List<Material> slots = new List<Material>();  // reused while looking for horns
    readonly List<Quaternion> roamAims = new List<Quaternion>();  // the roaming lights' aim before Open
    readonly List<Vector3> roamSizes = new List<Vector3>();       // their beams' size before Open
    static MaterialPropertyBlock beamBlock;                       // reused: the lights change every frame of the show

    /// <summary>The stage in the loaded scenes (null: none)</summary>
    public static ResultsStage InScene { get; private set; }

    /// <summary>Whether the stage is showing (Open, until Close)</summary>
    public bool IsOpen => open;

    /// <summary>The ResultsStageSetup build that made this</summary>
    internal int Built => built;

    /// <summary>The renderers dimmed while open (tests)</summary>
    internal Renderer[] DimWhenOpen => dimWhenOpen;

    /// <summary>The volume that darkens the surroundings (tests)</summary>
    internal Volume Darkening => volume;

    /// <summary>The banner's lines (tests)</summary>
    internal TMP_Text TitleText => title;
    internal TMP_Text ModeText => mode;

    /// <summary>The show's sounds (tests)</summary>
    internal ResultsSound Sound => sound;

    /// <summary>The crowd (tests)</summary>
    internal ResultsCrowd CrowdView => crowd;

    /// <summary>How a ghost on the stage faces: towards the audience</summary>
    public Quaternion Facing => Quaternion.LookRotation(-transform.forward, Vector3.up);

    void OnEnable()
    {
        InScene = this;
    }

    void OnDisable()
    {
        if (open)
            Close();
        if (InScene == this)
            InScene = null;
    }

    /// <summary>Shows the stage and crowd, darkens the surroundings and quiets the area. Once until Close</summary>
    public void Open()
    {
        if (open)
            return;
        open = true;

        roamAims.Clear();
        roamSizes.Clear();
        for (int light = 0; light < roamLights.Length; light++)
        {
            roamAims.Add(roamLights[light] != null ? roamLights[light].transform.localRotation : Quaternion.identity);
            roamSizes.Add(light < roamBeams.Length && roamBeams[light] != null ? roamBeams[light].transform.localScale : Vector3.one);
        }

        show.SetActive(true);
        if (volume != null)
            volume.weight = 1f;
        Dim();
        Quiet();

        for (int step = 0; step < stepLights.Length; step++)
            LightStep(step, false);
        for (int light = 0; light < roamLights.Length; light++)
            Roam(light, transform.position, 0f);
        if (crowdWash != null)
            crowdWash.enabled = true; // the crowd's light, on while the stage is open
        Crowd(CrowdMood.Waiting);
    }

    /// <summary>
    /// Undoes all of Open: the stage hidden, the surroundings as they were, everything quieted running again. Safe while
    /// the scene unloads (OnDisable): anything already destroyed is skipped, and nothing in an unloading scene is shown
    /// </summary>
    public void Close()
    {
        if (!open)
            return;
        open = false;

        if (confetti != null)
            confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (sound != null)
            sound.Stop();
        for (int step = 0; step < stepLights.Length; step++)
            LightStep(step, false);
        for (int light = 0; light < roamLights.Length; light++)
        {
            Roam(light, transform.position, 0f);
            if (light < roamAims.Count && roamLights[light] != null)
                roamLights[light].transform.localRotation = roamAims[light];
            if (light < roamSizes.Count && light < roamBeams.Length && roamBeams[light] != null)
                roamBeams[light].transform.localScale = roamSizes[light];
        }
        if (crowdWash != null)
            crowdWash.enabled = false;
        if (crowd != null)
            crowd.Rest();

        Undim();
        foreach (GameObject thing in hidden)
            if (thing != null && thing.scene.isLoaded)
                thing.SetActive(true);
        hidden.Clear();
        foreach (Behaviour behaviour in stopped)
            if (behaviour != null)
                behaviour.enabled = true;
        stopped.Clear();

        if (volume != null)
            volume.weight = 0f;
        if (show != null)
            show.SetActive(false);
    }

    // The glowing renderers dimmed with a property block over their own (kept, to put back)
    void Dim()
    {
        savedBlocks.Clear();
        foreach (Renderer renderer in dimWhenOpen)
        {
            if (renderer == null)
            {
                savedBlocks.Add(null);
                continue;
            }
            MaterialPropertyBlock before = null;
            if (renderer.HasPropertyBlock())
            {
                before = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(before);
            }
            savedBlocks.Add(before);

            MaterialPropertyBlock dim = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(dim);
            dim.SetColor(EMISSION, GlowOf(renderer) * DIM_EMISSION);
            renderer.SetPropertyBlock(dim);
        }
        DimHorns();
    }

    // Every ghost's horns there are as the stage opens (the players', the crowd's, the guests'): their slot's glow, as its
    // material has it now, at HORN_GLOW, in a block of the slot's own over whatever block it had (kept, to put back)
    void DimHorns()
    {
        horns.Clear();
        // Everything drawn now, and the crowd's guests, who may still be hidden with the scene's results objects
        HashSet<Renderer> ghosts = new HashSet<Renderer>(FindObjectsOfType<Renderer>());
        if (crowd != null)
            foreach (Transform[] group in new[] { crowd.Members, crowd.Guests })
                if (group != null)
                    foreach (Transform one in group)
                        if (one != null)
                            ghosts.UnionWith(one.GetComponentsInChildren<Renderer>(true));
        foreach (Renderer renderer in ghosts)
            DimHorn(renderer);
        slots.Clear();
    }

    /// <summary>
    /// Tones down the horns of a ghost that reaches the stage after it opened (one placed late, as an online player's can
    /// be): as Open does, put back by Close. Nothing while closed, nor twice for the same horn
    /// </summary>
    public void ToneDownHorns(GameObject ghost)
    {
        if (!open || ghost == null)
            return;
        foreach (Renderer renderer in ghost.GetComponentsInChildren<Renderer>(true))
            DimHorn(renderer);
        slots.Clear();
    }

    void DimHorn(Renderer renderer)
    {
        renderer.GetSharedMaterials(slots);
        for (int slot = 0; slot < slots.Count; slot++)
        {
            Material material = slots[slot];
            if (material == null || !material.name.StartsWith(HORN_MATERIAL) || !material.HasProperty(EMISSION) || Toned(renderer, slot))
                continue;
            MaterialPropertyBlock before = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(before, slot);
            MaterialPropertyBlock dim = new MaterialPropertyBlock();
            if (!before.isEmpty)
                renderer.GetPropertyBlock(dim, slot);
            else if (renderer.HasPropertyBlock())
                renderer.GetPropertyBlock(dim); // a slot's own block stands in for the renderer's: keep what that carries
            dim.SetColor(EMISSION, TonedHorn(material.GetColor(EMISSION)));
            renderer.SetPropertyBlock(dim, slot);
            horns.Add(new Horn { Renderer = renderer, Slot = slot, Before = before.isEmpty ? null : before });
        }
    }

    bool Toned(Renderer renderer, int slot)
    {
        foreach (Horn horn in horns)
            if (horn.Renderer == renderer && horn.Slot == slot)
                return true;
        return false;
    }

    /// <summary>A horn's glow while open: HORN_GLOW of its own, at most HORN_PEAK (same hue)</summary>
    public static Color TonedHorn(Color glow)
    {
        Color toned = glow * HORN_GLOW;
        float peak = toned.maxColorComponent;
        return peak > HORN_PEAK ? toned * (HORN_PEAK / peak) : toned;
    }

    void Undim()
    {
        for (int i = 0; i < dimWhenOpen.Length && i < savedBlocks.Count; i++)
            if (dimWhenOpen[i] != null)
                dimWhenOpen[i].SetPropertyBlock(savedBlocks[i]);
        savedBlocks.Clear();
        foreach (Horn horn in horns)
            if (horn.Renderer != null)
                horn.Renderer.SetPropertyBlock(horn.Before, horn.Slot);
        horns.Clear();
    }

    // A renderer's glow: its first material that glows
    static Color GlowOf(Renderer renderer)
    {
        foreach (Material material in renderer.sharedMaterials)
            if (material != null && material.HasProperty(EMISSION) && material.IsKeywordEnabled("_EMISSION"))
                return material.GetColor(EMISSION);
        return Color.black;
    }

    // Everything that would wander through the results or point at the match: wandering pedestrians (spawned by every
    // CivilianManager, or placed), moving platforms (they carry scooters), order beacons
    void Quiet()
    {
        foreach (CivilianAgent walker in FindObjectsOfType<CivilianAgent>())
            Hide(walker.gameObject);
        foreach (OrderBeacon beacon in FindObjectsOfType<OrderBeacon>())
            Hide(beacon.gameObject);
        foreach (MovingPlatform platform in FindObjectsOfType<MovingPlatform>())
        {
            if (!platform.enabled)
                continue;
            platform.enabled = false;
            stopped.Add(platform);
        }
    }

    void Hide(GameObject thing)
    {
        if (!thing.activeSelf || thing.transform.IsChildOf(transform))
            return;
        thing.SetActive(false);
        hidden.Add(thing);
    }

    /// <summary>Where a ball's centre rests on a spot of the podium</summary>
    public Vector3 StepSpot(RevealSpot spot)
    {
        Transform top = stepTops[Mathf.Clamp(spot.Step, 0, stepTops.Length - 1)];
        float across = spot.Slot == 1 ? -TIE_SPREAD : spot.Slot == 2 ? TIE_SPREAD : 0f;
        return top.position + transform.up * BALL_RADIUS + transform.right * across;
    }

    /// <summary>Where a ball's centre rests in the row of players waiting in front of the podium, centred for the count</summary>
    public Vector3 WaitingSpot(int index, int count)
    {
        float across = (index - (count - 1) * 0.5f) * WAIT_SPACING;
        return waitingRow.position + transform.right * across + transform.up * BALL_RADIUS;
    }

    /// <summary>
    /// Where a ball's centre rests on the ground in front of a spot of the podium: the spot's place along the podium, at
    /// the waiting row's depth and height (the stand-off's finalists stand here)
    /// </summary>
    public Vector3 InFront(RevealSpot spot)
    {
        float across = Vector3.Dot(StepSpot(spot) - waitingRow.position, transform.right);
        return waitingRow.position + transform.right * across + transform.up * BALL_RADIUS;
    }

    /// <summary>A camera position (its transform is the camera's pose)</summary>
    public Transform Mark(StageShot shot)
    {
        return marks[(int)shot];
    }

    /// <summary>A step's spotlight and beam on or off; the winner's is brighter and golden</summary>
    public void LightStep(int step, bool on, bool winner = false)
    {
        if (step < 0 || step >= stepLights.Length)
            return;
        Light light = stepLights[step];
        if (light != null)
        {
            light.enabled = on;
            light.intensity = winner ? WINNER_INTENSITY : STEP_INTENSITY;
            light.color = winner ? WINNER_COLOUR : STEP_COLOUR;
        }
        if (step < stepBeams.Length)
            Beam(stepBeams[step], on ? (winner ? WINNER_BEAM_BRIGHTNESS : BEAM_BRIGHTNESS) : 0f, winner ? WINNER_COLOUR : STEP_COLOUR);
    }

    /// <summary>How many roaming spotlights there are (one per player)</summary>
    public int RoamCount => roamLights != null ? roamLights.Length : 0;

    /// <summary>Points one of the roaming spotlights (0 to RoamCount - 1) at a place, at a brightness from 0 (off) to 1</summary>
    public void Roam(int light, Vector3 at, float brightness)
    {
        if (light < 0 || light >= roamLights.Length)
            return;
        Light spot = roamLights[light];
        Renderer beam = light < roamBeams.Length ? roamBeams[light] : null;
        bool on = brightness > 0f;
        if (spot != null)
        {
            spot.enabled = on;
            spot.intensity = ROAM_INTENSITY * brightness;
            if (on)
            {
                spot.transform.rotation = Quaternion.LookRotation(at - spot.transform.position, Vector3.up);
                Stretch(beam, Vector3.Distance(spot.transform.position, at), spot.spotAngle);
            }
        }
        Beam(beam, ROAM_BEAM_BRIGHTNESS * brightness, STEP_COLOUR);
    }

    /// <summary>Sizes a beam (a one metre cone along its light) to reach a distance, as wide as its light's cone</summary>
    internal static void Stretch(Renderer beam, float length, float spotAngle)
    {
        if (beam == null)
            return;
        float across = 2f * length * Mathf.Tan(spotAngle * 0.5f * Mathf.Deg2Rad);
        beam.transform.localScale = new Vector3(across, length, across);
    }

    // A beam's brightness and colour, in a property block; off, it is hidden with no block (as built)
    static void Beam(Renderer beam, float brightness, Color colour)
    {
        if (beam == null)
            return;
        bool on = brightness > 0f;
        beam.enabled = on;
        if (!on)
        {
            if (beam.HasPropertyBlock())
                beam.SetPropertyBlock(null);
            return;
        }
        if (beamBlock == null)
            beamBlock = new MaterialPropertyBlock();
        beam.GetPropertyBlock(beamBlock);
        beamBlock.SetFloat(BEAM_INTENSITY, brightness);
        beamBlock.SetColor(BEAM_COLOUR, colour);
        beam.SetPropertyBlock(beamBlock);
    }

    /// <summary>The crowd's mood</summary>
    public void Crowd(CrowdMood mood)
    {
        if (crowd != null)
            crowd.Set(mood);
    }

    /// <summary>Starts the confetti's light drift over the stage, with a burst first when asked (never with reduced motion)</summary>
    public void Confetti(bool burst)
    {
        if (confetti == null)
            return;
        ParticleSystem.EmissionModule emission = confetti.emission;
        emission.rateOverTime = CONFETTI_DRIFT;
        if (!confetti.isPlaying)
            confetti.Play();
        if (burst && !Comfort.ReduceMotion)
            confetti.Emit(CONFETTI_BURST);
    }

    /// <summary>
    /// Plays a sound of the show (ResultsSound): the drum roll and the murmur loop, the slow beat takes the roll's place,
    /// DrumStop ends the drum, the rest sound once. Silent while a clip is unset. Close stops them all
    /// </summary>
    public void Cue(ResultsCue cue)
    {
        if (sound != null)
            sound.Play(cue);
    }

    /// <summary>The banner's two lines: the title, and the mode's name small beneath it, each shrunk to fit the cloth</summary>
    public void SetTitle(string title, string mode)
    {
        if (this.title != null)
            this.title.text = title;
        if (this.mode != null)
            this.mode.text = mode;
    }

    /// <summary>
    /// Where a spot's player shows across the screen (0 left, 1 right) seen from the Group mark, for a screen of an
    /// aspect (width over height) and a vertical field of view in degrees. From the mark, not the live camera, so the
    /// cards can be placed before the camera gets there
    /// </summary>
    public float ViewportX(RevealSpot spot, float aspect, float fieldOfView)
    {
        return ViewportX(StepSpot(spot), aspect, fieldOfView);
    }

    /// <summary>Where a point of the world shows across the screen (0 left, 1 right) seen from the Group mark (as ViewportX of a spot)</summary>
    public float ViewportX(Vector3 point, float aspect, float fieldOfView)
    {
        Transform group = Mark(StageShot.Group);
        Vector3 seen = group.InverseTransformPoint(point);
        if (seen.z <= 0.01f)
            return 0.5f;
        float halfWidth = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) * aspect;
        return 0.5f + 0.5f * (seen.x / seen.z) / halfWidth;
    }
}
