using System.Collections.Generic;
using Cinemachine;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Draws a timed mode (ModeMatch) on every machine. Kings Crown: a gold crown over its holder (or lying on the road) under a
/// tall beacon, on every compass, and its holder's boost recharges slower. Hot Potato: the cursed package over its holder,
/// large, purple, in pink flame, with the seconds to elimination on it, under a pink beacon and on every compass; players who are out hidden, with this machine's own
/// out players watching someone still in through that player's own camera (boost: the next one, named on screen).
/// Infection: infected ghosts in a colour nobody can pick, and a red ghost on every compass. Everything goes back when the
/// match ends. Made at launch; does nothing outside a timed mode
/// </summary>
public class ModeVisuals : MonoBehaviour
{
    const float ABOVE = 3.2f;
    const float POTATO_ABOVE = 2.7f;
    const float SPIN = 90f;
    const float CROWN_SCALE = 1.5f;
    const float BEACON_WIDTH = 5f, BEACON_HEIGHT = 90f;
    const float POTATO_SCALE = 1f;
    const float FLAME_SIZE = 2.6f;
    const float FLAME_FPS = 14f;
    const float NUMBER_ABOVE = 1.25f;
    const float NUMBER_SIZE = 11f;
    const float FLAME_BEHIND = 0.9f;  // towards the far side of the package, from each camera
    static readonly Color BEACON = new Color(1f, 0.82f, 0.25f, 0.45f);
    static readonly Color CURSED = new Color(0.26f, 0.02f, 0.55f, 1f);
    static readonly Color CURSED_GLOW = new Color(0.9f, 0.1f, 0.7f, 1f);
    static readonly Color CROWN_GOLD = new Color(1f, 0.74f, 0.1f, 1f);
    // The infected colour: white, all over. No ghost colour on offer is near it (purple, red, green, yellow, blue,
    // orange), and it stands out at night and without colour vision. It used to bleed red at the rim and in the
    // shading, and read as pink: hard to tell who was infected (playtest, 2026-12-11)
    static readonly Color INFECTED_BODY = new Color(1f, 1f, 1f, 1f);
    static readonly Color INFECTED_RIM = new Color(0.85f, 0.92f, 1f, 1f);
    static readonly Color INFECTED_SHADE = new Color(0.72f, 0.75f, 0.82f, 1f);
    static readonly Color JEWEL_RED = new Color(1f, 0.05f, 0.08f, 1f);

    static ModeVisuals instance;

    GameObject crown, potato, beacon, cursedBeacon;
    Transform potatoPulse;
    Light potatoLight;
    SpriteRenderer potatoFlame;
    TMP_Text fuseNumber;
    CompassMarker crownMarker, potatoMarker;
    bool crownOnCompass, potatoOnCompass;
    AudioSource sounds;
    float nextTick;
    int shownCrown = ModeMatch.NONE, shownPotato = ModeMatch.NONE, shownInfected, shownOut;

    // The moments' effects (ModeEffects). What was already so when this machine first saw the match gets none
    bool watching;
    int quietInfected, quietOut;
    Order shownLode;
    readonly Dictionary<int, float> dressAt = new Dictionary<int, float>(); // seats turning infected, and when (Time.time)

    // What changed on each seat, to put back
    readonly Dictionary<int, Material> ghostWas = new Dictionary<int, Material>();
    readonly Dictionary<Renderer, bool> hidden = new Dictionary<Renderer, bool>();
    readonly Dictionary<int, Spectating> spectators = new Dictionary<int, Spectating>();
    readonly Dictionary<int, GameObject> infectedMarkers = new Dictionary<int, GameObject>();
    readonly Dictionary<Material, Material> infectedCopies = new Dictionary<Material, Material>();
    Canvas spectateCanvas;

    class Spectating
    {
        public CinemachineVirtualCamera Camera;
        public Transform Follow, LookAt;
        public IDriveInput Input;
        public System.Action<bool> OnBoost;
        public int Watching = ModeMatch.NONE;
        public bool Next;
        public RectTransform Label;
        public TMP_Text Name;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Make()
    {
        if (instance != null)
            return;
        GameObject go = new GameObject("Mode Visuals");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<ModeVisuals>();
    }

    void Awake()
    {
        sounds = gameObject.AddComponent<AudioSource>();
        sounds.playOnAwake = false;
        ModeMatch.Changed += OnChanged;
        RenderPipelineManager.beginCameraRendering += FaceCamera;
    }

    void OnDestroy()
    {
        ModeMatch.Changed -= OnChanged;
        RenderPipelineManager.beginCameraRendering -= FaceCamera;
    }

    static Transform BallOf(int seat)
    {
        OrderHandler handler = OrderSync.HandlerIn(seat);
        BallDriving ball = handler != null ? handler.GetComponent<BallDriving>() : null;
        return ball != null && ball.Sphere != null ? ball.Sphere.transform : null;
    }

    /// <summary>
    /// What a seat steers (its Control, where its driving lives): the camera's follow for a player with no camera rig of
    /// its own (a CPU driver). Never the ball, which rolls: a camera locked to it spun round and round (playtest, 2026-12-18)
    /// </summary>
    internal static Transform SteeredOf(int seat)
    {
        OrderHandler handler = OrderSync.HandlerIn(seat);
        return handler != null ? handler.transform : null;
    }

    /// <summary>The point a player's own camera looks at (Camera Focus, on its Control), or the Control itself</summary>
    internal static Transform FocusOf(Transform steered)
    {
        if (steered == null)
            return null;
        Transform focus = steered.Find("Camera Focus");
        return focus != null ? focus : steered;
    }

    static GameObject PlayerOf(int seat)
    {
        if (PlayerInstantiate.Instance == null || seat < 0 || seat >= Constants.MAX_PLAYERS)
            return null;
        PlayerSlot slot = PlayerInstantiate.Instance.Roster[seat];
        return slot != null ? slot.Player : null;
    }

    void OnChanged()
    {
        ModeMatch match = ModeMatch.Current;
        if (match == null)
        {
            PutEverythingBack();
            return;
        }

        bool late = Watch(match);
        ShowPlayers(match);
        if (match.Mode == GameMode.KingsCrown && match.CrownSeat != shownCrown)
        {
            if (match.CrownSeat != ModeMatch.NONE)
            {
                Play("pickup");
                if (!late)
                    ModeEffects.Crowned(BallOf(match.CrownSeat), HeadOf(match.CrownSeat));
            }
            SetSlowBoost(shownCrown, false);
            SetSlowBoost(match.CrownSeat, true);
            shownCrown = match.CrownSeat;
        }
        shownPotato = match.PotatoSeat;
    }

    // The first sight of a match: who is infected or out already is shown with no effect. True that once
    bool Watch(ModeMatch match)
    {
        if (watching)
            return false;
        watching = true;
        quietInfected = match.Infected;
        quietOut = match.Out;
        return true;
    }

    static Transform HeadOf(int seat)
    {
        Transform torso = Find(PlayerOf(seat), "Torso");
        return torso != null ? torso.Find("Head") : null;
    }

    // Infected and out players. A seat whose player isn't here yet is tried again next frame
    void ShowPlayers(ModeMatch match)
    {
        Watch(match);
        if (match.Mode == GameMode.Infection && (match.Infected & ~shownInfected) != 0)
            ShowInfected(match);
        if (match.Mode == GameMode.HotPotato && (match.Out & match.Players & ~shownOut) != 0)
            ShowOut(match);
    }

    // Kings Crown: wearing the crown recharges the boost as carrying a package does. The machine that drives them does it
    static void SetSlowBoost(int seat, bool slow)
    {
        OrderHandler handler = OrderSync.HandlerIn(seat);
        BallDriving ball = handler != null ? handler.GetComponent<BallDriving>() : null;
        if (ball != null && !RemoteAvatar.IsRemote(handler))
            ball.SetBoostModifier(slow);
    }

    void Play(string key)
    {
        if (SoundManager.Instance != null)
            SoundManager.Instance.PlaySFX(key, sounds);
    }

    void LateUpdate()
    {
        ModeMatch match = ModeMatch.Current;
        // The highlight reel replays the round with stand-ins: the match's own crown, package and pillars wait until it's over
        bool reel = HighlightReel.Playing;
        // An out player's WATCHING label is on its own overlay canvas: under the wipe to the results it would sit on top,
        // naming the last player in (the winner) before the reveal (Scoreboard.UnderTheWipe)
        if (spectateCanvas != null)
        {
            bool labelsShow = !Scoreboard.UnderTheWipe();
            if (spectateCanvas.enabled != labelsShow)
                spectateCanvas.enabled = labelsShow;
        }
        bool crownShows = !reel && match != null && match.Mode == GameMode.KingsCrown;
        bool potatoShows = !reel && match != null && match.Mode == GameMode.HotPotato && match.PotatoSeat != ModeMatch.NONE;

        if (crownShows)
            ShowCrown(match);
        else if (crown != null)
            crown.SetActive(false);

        // Gold Rush's Mother Lode gets the same pillar of light, wherever it is
        Order lode = Order.CurrentLode;
        if (lode != shownLode)
        {
            // It has just appeared: one that's already carried (a late look) only shows
            if (lode != null && lode.PlayerHolding == null)
                ModeEffects.Strike(lode.PickupPoint.position, lode);
            shownLode = lode;
        }
        if (lode != null && !reel)
        {
            Show(ref beacon, MakeBeacon);
            beacon.transform.position = lode.transform.position + Vector3.up * ModeEffects.PillarDrop();
        }
        else if (beacon != null && !crownShows)
            beacon.SetActive(false);

        if (potatoShows)
            ShowPotato(match);
        else
        {
            HidePotato();
            BuffPotatoHolder(ModeMatch.NONE);
        }

        if (match != null)
            ShowPlayers(match);
        DressDue();
        if (match != null && match.Mode == GameMode.HotPotato)
        {
            KeepOut();
            Spectate(match);
        }
    }

    void ShowCrown(ModeMatch match)
    {
        Show(ref crown, MakeCrown);
        Vector3 at;
        if (WearCrown(match.CrownSeat))
            at = crown.transform.position;
        else
        {
            // On the road: big, spinning and bobbing, to be seen from afar
            crown.transform.localScale = Vector3.one * CROWN_SCALE;
            at = match.CrownSpot + Vector3.up * (0.5f + 0.25f * Mathf.Sin(Time.time * 2f));
            crown.transform.position = at;
            crown.transform.Rotate(0f, SPIN * Time.deltaTime, 0f, Space.World);
        }
        // Every frame: dropping packages (a fall in the water) puts a holder's recharge back to normal
        SetSlowBoost(match.CrownSeat, true);

        Show(ref beacon, MakeBeacon);
        beacon.transform.position = at;

        if (!crownOnCompass)
        {
            crownOnCompass = true;
            AddToCompasses(crownMarker);
        }
    }

    /// <summary>The crown on its holder's head, clearly wider than a hat (CROWN_HAT_WIDE heads), in place of their hat</summary>
    // Hat width was 1.15 and read too small; 1.7 is about 1.5 times that. The wider band sits higher so it clears the head
    internal const float CROWN_HAT_WIDE = 1.7f, CROWN_ON_HEAD = 0.2f;
    int hatHiddenSeat = ModeMatch.NONE;
    Renderer hiddenHat;

    // Worn by the seat's ghost: at their hat's spot, turned with their head, their own hat hidden meanwhile. False with
    // nobody holding it, or no ghost to wear it
    bool WearCrown(int seat)
    {
        GameObject player = PlayerOf(seat);
        Transform torso = Find(player, "Torso");
        Transform head = torso != null ? torso.Find("Head") : null;
        Transform hat = head != null ? head.Find("Hat Object") : null;
        if (seat == ModeMatch.NONE || head == null || torso == null)
        {
            ShowHat();
            return false;
        }

        if (hatHiddenSeat != seat)
        {
            ShowHat();
            hatHiddenSeat = seat;
            hiddenHat = hat != null ? hat.GetComponent<Renderer>() : null;
            if (hiddenHat != null && !hiddenHat.enabled)
                hiddenHat = null; // hatless: nothing to put back
            if (hiddenHat != null)
                hiddenHat.enabled = false;
        }

        return Crown(crown, head, ModeEffects.CrownDrop());
    }

    /// <summary>Puts a crown on this head (a ghost's, or a highlight reel stand-in's), this far over it. False without a torso under the head</summary>
    internal static bool Crown(GameObject crown, Transform head, float over)
    {
        Transform torso = head != null ? head.parent : null;
        if (torso == null)
            return false;
        Transform hat = head.Find("Hat Object");
        float headSize = Vector3.Distance(torso.position, head.position);
        Vector3 spot = hat != null ? hat.position : head.position;
        crown.transform.position = spot + Vector3.up * (CROWN_ON_HEAD * headSize + over);
        crown.transform.localScale = Vector3.one * (CROWN_HAT_WIDE * headSize / (2f * CROWN_RADIUS));
        Vector3 facing = head.forward;
        facing.y = 0f;
        if (facing.sqrMagnitude > 1e-4f)
            crown.transform.rotation = Quaternion.LookRotation(facing);
        return true;
    }

    // The hat the crown covered comes back
    void ShowHat()
    {
        if (hiddenHat != null)
            hiddenHat.enabled = true;
        hiddenHat = null;
        hatHiddenSeat = ModeMatch.NONE;
    }

    // Whoever carries the beacon's object (the crown, the Mother Lode, the cursed package) doesn't see its pillar: it would fill their view
    static bool CarriesBeacon(int seat, Camera camera)
    {
        if (seat == ModeMatch.NONE || PlayerInstantiate.Instance == null || seat >= Constants.MAX_PLAYERS)
            return false;
        PlayerSlot slot = PlayerInstantiate.Instance.Roster[seat];
        if (slot == null)
            return false;
        // Every player sits under one shared holder, so it's that player's own branch (or its reference camera) that counts
        PlayerCameraResizer view = slot.Input != null ? slot.Input.GetComponent<PlayerCameraResizer>() : null;
        if (view != null && view.PlayerReferenceCamera == camera)
            return true;
        Transform own = slot.Input != null ? slot.Input.transform : null;
        return own != null && own != own.root && camera.transform.IsChildOf(own);
    }

    // The seat carrying the beacon's object now, or NONE
    static int BeaconCarrier()
    {
        ModeMatch match = ModeMatch.Current;
        if (match != null && match.Mode == GameMode.KingsCrown)
            return match.CrownSeat;
        Order lode = Order.CurrentLode;
        return lode != null && lode.PlayerHolding != null ? OrderSync.SeatOf(lode.PlayerHolding) : ModeMatch.NONE;
    }

    // Hot Potato: its holder drives faster and recharges boost quicker, to catch someone to pass it to. The machine that
    // drives them does it; every frame, as a fall's dropped packages reset the recharge
    int buffedSeat = ModeMatch.NONE;

    void BuffPotatoHolder(int seat)
    {
        if (buffedSeat != seat)
            SetPotatoBuff(buffedSeat, false);
        buffedSeat = seat;
        SetPotatoBuff(seat, true);
    }

    static void SetPotatoBuff(int seat, bool on)
    {
        OrderHandler handler = OrderSync.HandlerIn(seat);
        BallDriving ball = handler != null ? handler.GetComponent<BallDriving>() : null;
        if (ball == null || RemoteAvatar.IsRemote(handler))
            return;
        ball.ModeForce = on ? TimedModeRules.POTATO_FORCE : 1f;
        ball.SetModeRecharge(on ? TimedModeRules.POTATO_RECHARGE : 1f);
    }

    void ShowPotato(ModeMatch match)
    {
        BuffPotatoHolder(match.PotatoSeat);
        Transform holder = BallOf(match.PotatoSeat);
        float progress = TimedModeRules.FuseProgress(Time.time, match.FuseLit, match.FuseEnd);
        Show(ref potato, MakePotato);
        potato.SetActive(holder != null);
        if (holder != null)
            potato.transform.position = holder.position + Vector3.up * POTATO_ABOVE;

        // Who has it, seen from anywhere: a pink pillar out of the package, and the package on every compass
        // (playtest, 2026-12-11)
        Show(ref cursedBeacon, MakeCursedBeacon);
        cursedBeacon.SetActive(holder != null);
        if (holder != null)
            cursedBeacon.transform.position = potato.transform.position;
        if (!potatoOnCompass && potatoMarker != null)
        {
            potatoOnCompass = true;
            AddToCompasses(potatoMarker);
        }
        float beat = Mathf.PingPong(Time.time / TimedModeRules.TickInterval(progress), 1f);
        potatoPulse.localScale = Vector3.one * (POTATO_SCALE + 0.35f * beat * progress);
        potatoPulse.Rotate(0f, SPIN * (1f + 3f * progress) * Time.deltaTime, 0f, Space.World);
        if (potatoLight != null)
            potatoLight.intensity = 1.5f + 8f * progress * beat;

        Sprite[] frames = PurpleFlame.PinkFrames;
        potatoFlame.sprite = frames[Mathf.FloorToInt(Time.time * FLAME_FPS) % frames.Length];
        string seconds = TimedModeRules.FuseSeconds(Time.time, match.FuseEnd).ToString();
        if (fuseNumber.text != seconds)
            fuseNumber.text = seconds;

        if (Time.time >= nextTick)
        {
            Play("scroll");
            nextTick = Time.time + TimedModeRules.TickInterval(progress);
        }
    }

    // No potato held (between fuses, after an explosion, the match over): the package, its pillar and its compass mark go
    void HidePotato()
    {
        if (potato != null)
            potato.SetActive(false);
        if (cursedBeacon != null)
            cursedBeacon.SetActive(false);
        if (potatoOnCompass)
            RemoveFromCompasses(potatoMarker);
        potatoOnCompass = false;
    }

    // What always faces each camera as that camera draws (split screen): the flame (behind the package from there), the
    // countdown, and the beacon, which only turns about its height
    void FaceCamera(ScriptableRenderContext context, Camera camera)
    {
        if (potato != null && potato.activeInHierarchy)
        {
            potatoFlame.transform.rotation = camera.transform.rotation;
            potatoFlame.transform.position = potato.transform.position + camera.transform.forward * FLAME_BEHIND;
            fuseNumber.transform.rotation = camera.transform.rotation;
        }
        FaceBeacon(beacon, BeaconCarrier(), camera);
        ModeMatch match = ModeMatch.Current;
        FaceBeacon(cursedBeacon, match != null ? match.PotatoSeat : ModeMatch.NONE, camera);
    }

    // A pillar turns about its height to face the camera; its carrier's own camera doesn't see it
    static void FaceBeacon(GameObject pillarObject, int carrier, Camera camera)
    {
        if (pillarObject == null || !pillarObject.activeInHierarchy)
            return;
        Vector3 toCamera = camera.transform.position - pillarObject.transform.position;
        toCamera.y = 0f;
        if (toCamera.sqrMagnitude > 0.01f)
            pillarObject.transform.rotation = Quaternion.LookRotation(-toCamera);
        SpriteRenderer pillar = pillarObject.GetComponent<SpriteRenderer>();
        bool seen = !CarriesBeacon(carrier, camera);
        if (pillar.enabled != seen)
            pillar.enabled = seen;
    }

    static GameObject Show(ref GameObject shown, System.Func<GameObject> make)
    {
        if (shown == null)
            shown = make();
        shown.SetActive(true);
        return shown;
    }

    // A package's look from the scene's orders (their materials are in the build), or a plain one
    internal static Order AnyOrder() => FindObjectOfType<Order>(true);

    /// <summary>The crown itself, standing on its base: the ring, its gold balls and its jewels and the light that makes it
    /// shine (the one in a ghost's hands too: GhostProps)</summary>
    internal static GameObject CrownModel(string name)
    {
        Order order = AnyOrder();
        Material gold = Matte(Glowing(order != null ? order.MaterialOf(3) : null, CROWN_GOLD, CROWN_GOLD * 0.35f, "Crown Gold"));
        GameObject root = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        root.GetComponent<MeshFilter>().sharedMesh = CrownMesh();
        if (gold != null)
            root.GetComponent<MeshRenderer>().sharedMaterial = gold;

        // A gold ball on each point, a red jewel under it
        Material jewel = Glowing(order != null ? order.MaterialOf(3) : null, JEWEL_RED, JEWEL_RED * 0.5f, "Crown Jewel");
        for (int i = 0; i < CROWN_POINTS; i++)
        {
            float angle = i * 360f / CROWN_POINTS;
            Part(PrimitiveType.Sphere, root.transform, Quaternion.Euler(0f, angle, 0f) * new Vector3(CROWN_RADIUS, CROWN_TIP, 0f), Vector3.one * 0.2f, Quaternion.identity, gold);
            Part(PrimitiveType.Sphere, root.transform, Quaternion.Euler(0f, angle, 0f) * new Vector3(CROWN_RADIUS + 0.04f, CROWN_BAND * 0.5f, 0f), Vector3.one * 0.17f, Quaternion.identity, jewel);
        }

        Light light = root.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.85f, 0.3f);
        light.range = 6f;
        light.intensity = 1.8f;
        light.shadows = LightShadows.None;
        return root;
    }

    GameObject MakeCrown()
    {
        GameObject root = CrownModel("Crown");
        DontDestroyOnLoad(root);
        root.transform.localScale = Vector3.one * CROWN_SCALE;

        crownMarker = root.AddComponent<CompassMarker>();
        crownMarker.icon = ModeIcons.Crown();
        return root;
    }

    internal const int CROWN_POINTS = 5;
    internal const float CROWN_RADIUS = 0.72f;
    internal const float CROWN_BAND = 0.36f; // the band's height, under the points
    internal const float CROWN_TIP = 0.95f;  // how high the points reach
    const int CROWN_STEPS_PER_POINT = 2;

    /// <summary>The crown's height at a turn round it (0 to 1): a band rising to CROWN_POINTS points</summary>
    internal static float CrownTop(float turn)
    {
        float along = Mathf.Repeat(turn * CROWN_POINTS, 1f);
        float dip = 1f - Mathf.Abs(along * 2f - 1f); // 0 on a point, 1 halfway between two
        return CROWN_BAND + (CROWN_TIP - CROWN_BAND) * (1f - dip);
    }

    /// <summary>A ring whose top zigzags into points, outside and inside, flat-shaded</summary>
    internal static Mesh CrownMesh()
    {
        int steps = CROWN_POINTS * CROWN_STEPS_PER_POINT;
        List<Vector3> vertices = new List<Vector3>();
        List<int> triangles = new List<int>();
        const float INNER = 0.92f; // the inside wall's radius, of the outside's
        for (int i = 0; i < steps; i++)
        {
            float a0 = (float)i / steps, a1 = (float)(i + 1) / steps;
            Vector3 d0 = Quaternion.Euler(0f, a0 * 360f, 0f) * Vector3.right * CROWN_RADIUS;
            Vector3 d1 = Quaternion.Euler(0f, a1 * 360f, 0f) * Vector3.right * CROWN_RADIUS;
            Vector3 t0 = Vector3.up * CrownTop(a0), t1 = Vector3.up * CrownTop(a1);
            Quad(vertices, triangles, d0, d1, d1 + t1, d0 + t0);                                 // outside
            Quad(vertices, triangles, d1 * INNER, d0 * INNER, d0 * INNER + t0, d1 * INNER + t1); // inside
            Quad(vertices, triangles, d0 + t0, d1 + t1, d1 * INNER + t1, d0 * INNER + t0);       // the top edge
            Quad(vertices, triangles, d0 * INNER, d1 * INNER, d1, d0);                           // underneath
        }
        Mesh mesh = new Mesh { name = "Crown" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static void Quad(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int start = vertices.Count;
        vertices.Add(a);
        vertices.Add(b);
        vertices.Add(c);
        vertices.Add(d);
        triangles.Add(start);
        triangles.Add(start + 2);
        triangles.Add(start + 1);
        triangles.Add(start);
        triangles.Add(start + 3);
        triangles.Add(start + 2);
    }

    /// <summary>The share of BEACON_WIDTH the pillar is at a height (0 its foot, 1 its top): it funnels from the crown up to full width</summary>
    internal static float BeaconWidth(float up)
    {
        float rise = Mathf.Clamp01(up / BEACON_FUNNEL);
        return Mathf.Lerp(BEACON_FOOT, 1f, 1f - (1f - rise) * (1f - rise));
    }

    /// <summary>The pillar's width at its foot (a share of BEACON_WIDTH), and the share of its height it takes to open out</summary>
    internal const float BEACON_FOOT = 0.12f, BEACON_FUNNEL = 0.25f;

    GameObject MakeBeacon() => MakePillar("Crown Beacon", BEACON);

    // Hot Potato's pillar: the cursed package's pink glow, as see-through as the crown's
    GameObject MakeCursedBeacon() => MakePillar("Cursed Beacon", new Color(CURSED_GLOW.r, CURSED_GLOW.g, CURSED_GLOW.b, BEACON.a));

    // A tall pillar of light, funnelling out of what it marks, soft at its sides and fading upwards, seen from all over the town
    static GameObject MakePillar(string name, Color colour)
    {
        const int W = 64, H = 256;
        Color[] pixels = new Color[W * H];
        for (int y = 0; y < H; y++)
        {
            float up = (y + 0.5f) / H;
            float wide = BeaconWidth(up);
            for (int x = 0; x < W; x++)
            {
                float across = Mathf.Abs((x + 0.5f) / W * 2f - 1f) / wide;
                pixels[y * W + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - across * across) * (1f - up * up));
            }
        }
        Texture2D texture = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels(pixels);
        texture.Apply();
        GameObject root = new GameObject(name);
        DontDestroyOnLoad(root);
        SpriteRenderer sprite = root.AddComponent<SpriteRenderer>();
        sprite.sprite = Sprite.Create(texture, new Rect(0, 0, W, H), new Vector2(0.5f, 0f), W);
        sprite.color = colour;
        root.transform.localScale = new Vector3(BEACON_WIDTH, BEACON_HEIGHT / (H / (float)W), 1f);
        return root;
    }

    GameObject MakePotato()
    {
        Order order = AnyOrder();
        GameObject root = new GameObject("Cursed Package");
        DontDestroyOnLoad(root);
        GameObject pulse = new GameObject("Pulse");
        pulse.transform.SetParent(root.transform, false);
        potatoPulse = pulse.transform;

        // The large package, as an order draws it (its mesh is small and scaled up), in cursed purple
        Mesh mesh = order != null ? order.MeshOf(2) : null;
        if (mesh != null)
        {
            GameObject package = new GameObject("Package", typeof(MeshFilter), typeof(MeshRenderer));
            package.transform.SetParent(pulse.transform, false);
            // Lying as a package on the road does (its mesh is modelled on its side), its middle at the root
            Quaternion rest = order.MeshRestRotation;
            package.transform.localRotation = rest;
            package.transform.localScale = Vector3.one * order.meshScale[2];
            package.transform.localPosition = -(rest * mesh.bounds.center) * order.meshScale[2];
            package.GetComponent<MeshFilter>().sharedMesh = mesh;
            package.GetComponent<MeshRenderer>().sharedMaterial = Glowing(order.MaterialOf(2), CURSED, CURSED_GLOW * 0.12f, "Cursed Package");
        }
        else
        {
            Part(PrimitiveType.Cube, pulse.transform, Vector3.zero, Vector3.one, Quaternion.identity, null);
        }

        potatoFlame = new GameObject("Pink Flame").AddComponent<SpriteRenderer>();
        potatoFlame.transform.SetParent(root.transform, false);
        potatoFlame.sprite = PurpleFlame.PinkFrames[0];
        float side = potatoFlame.sprite.bounds.size.x;
        potatoFlame.transform.localScale = Vector3.one * (FLAME_SIZE / side);

        TextMeshPro number = new GameObject("Fuse Number").AddComponent<TextMeshPro>();
        number.transform.SetParent(root.transform, false);
        number.transform.localPosition = Vector3.up * NUMBER_ABOVE;
        TMP_FontAsset font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Bangers SDF");
        if (font != null)
            number.font = font;
        number.fontSize = NUMBER_SIZE;
        number.color = Color.white;
        number.alignment = TextAlignmentOptions.Center;
        number.enableWordWrapping = false;
        number.rectTransform.sizeDelta = new Vector2(6f, 3f);
        number.outlineColor = new Color32(40, 0, 50, 255);
        number.outlineWidth = 0.25f;
        number.sortingOrder = 5;
        fuseNumber = number;

        potatoMarker = root.AddComponent<CompassMarker>();
        potatoMarker.icon = ModeIcons.Cursed();

        potatoLight = root.AddComponent<Light>();
        potatoLight.type = LightType.Point;
        potatoLight.color = new Color(1f, 0.2f, 0.75f);
        potatoLight.range = 12f;
        return root;
    }

    // A copy of a package material, tinted and lit from within (null without one)
    internal static Material Glowing(Material original, Color colour, Color glow, string name)
    {
        if (original == null)
            return null;
        Material copy = new Material(original) { name = name };
        Colourblind.Tint(copy, "_BaseColor", colour);
        Colourblind.Tint(copy, "_Color", colour);
        Colourblind.Tint(copy, "_MainColor", colour);
        Colourblind.Tint(copy, "_HalfToneColor", Color.Lerp(colour, Color.white, 0.15f));
        Colourblind.Tint(copy, "_ShadowColor", colour * 0.6f);
        Colourblind.Tint(copy, "_RimColor", glow);
        if (copy.HasProperty("_EmissionColor"))
        {
            copy.EnableKeyword("_EMISSION");
            copy.SetColor("_EmissionColor", glow);
        }
        return copy;
    }

    // The golden order's look made dull for the crown: it caught every light and shone (playtest, 2026-11-25)
    static Material Matte(Material gold)
    {
        if (gold == null)
            return null;
        SetIf(gold, "_Smoothness", 0.15f);
        SetIf(gold, "_Glossiness", 0.15f);
        SetIf(gold, "_Metallic", 0f);
        SetIf(gold, "_EnvironmentReflections", 0f);
        SetIf(gold, "_GlossyReflections", 0f);
        SetIf(gold, "_RimPower", 0.75f);
        gold.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        gold.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
        gold.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        if (gold.HasProperty("_RimColor"))
            gold.SetColor("_RimColor", CROWN_GOLD * 0.18f);
        if (gold.HasProperty("_EmissionMap"))
            gold.SetTexture("_EmissionMap", null);
        if (gold.HasProperty("_EmissionColor"))
            gold.SetColor("_EmissionColor", CROWN_GOLD * 0.15f);
        return gold;
    }

    static void SetIf(Material material, string property, float value)
    {
        if (material.HasProperty(property))
            material.SetFloat(property, value);
    }

    static void Part(PrimitiveType type, Transform parent, Vector3 at, Vector3 scale, Quaternion rotation, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        if (Application.isPlaying)
            Destroy(part.GetComponent<Collider>());
        else
            DestroyImmediate(part.GetComponent<Collider>());
        part.transform.SetParent(parent, false);
        part.transform.localPosition = at;
        part.transform.localRotation = rotation;
        part.transform.localScale = scale;
        if (material != null)
            part.GetComponent<Renderer>().sharedMaterial = material;
    }

    static void AddToCompasses(CompassMarker marker)
    {
        if (PlayerInstantiate.Instance == null)
            return;
        foreach (PlayerSlot viewer in PlayerInstantiate.Instance.Roster.LocalPlayers)
        {
            Compass compass = viewer.Player != null ? viewer.Player.GetComponentInChildren<Compass>() : null;
            if (compass != null)
                compass.AddCompassMarker(marker);
        }
    }

    static void RemoveFromCompasses(CompassMarker marker)
    {
        if (PlayerInstantiate.Instance == null || marker == null)
            return;
        foreach (PlayerSlot viewer in PlayerInstantiate.Instance.Roster.LocalPlayers)
        {
            Compass compass = viewer.Player != null ? viewer.Player.GetComponentInChildren<Compass>() : null;
            if (compass != null)
                compass.RemoveCompassMarker(marker);
        }
    }

    // Infection: every infected ghost wears the infected colour, and shows on the compass as a red ghost
    void ShowInfected(ModeMatch match)
    {
        foreach (int seat in TimedModeRules.Seats(match.Infected & ~shownInfected))
        {
            SkinnedMeshRenderer ghost = GhostOf(seat);
            if (ghost == null)
                continue;
            if (!ghostWas.ContainsKey(seat))
                ghostWas[seat] = ghost.sharedMaterials[0];
            // Caught just now: the colour is pulled out of them first (ModeEffects), and they wear the infected one after
            if ((quietInfected & 1 << seat) == 0 && Application.isPlaying)
            {
                Transform ball = BallOf(seat);
                ModeEffects.Drain(ball != null ? ball : ghost.transform, SpiritTears.ColourOf(ghost));
                dressAt[seat] = Time.time + ModeEffects.DRAINS;
            }
            else
                Dress(seat, InfectedCopy(ghostWas[seat]));
            AddInfectedMarker(seat);
            Play("whoosh");
            shownInfected |= 1 << seat;
        }
    }

    readonly List<int> dressed = new List<int>();

    // The ghosts whose colour has drained wear the infected one
    void DressDue()
    {
        if (dressAt.Count == 0)
            return;
        dressed.Clear();
        foreach (KeyValuePair<int, float> due in dressAt)
        {
            if (Time.time >= due.Value)
                dressed.Add(due.Key);
        }
        foreach (int seat in dressed)
        {
            dressAt.Remove(seat);
            if (ghostWas.TryGetValue(seat, out Material was))
                Dress(seat, InfectedCopy(was));
        }
    }

    /// <summary>The seat's own colour while it's infected (null: it isn't), and the infected one for a colour: the highlight reel's stand-ins wear them</summary>
    internal static Material ColourBefore(int seat)
    {
        return instance != null && instance.ghostWas.TryGetValue(seat, out Material was) ? was : null;
    }

    internal static Material InfectedLook(Material original)
    {
        return instance != null ? instance.InfectedCopy(original) : null;
    }

    // In the same material as the ghost wore, its colours moved: the shader and its other settings stay
    Material InfectedCopy(Material original)
    {
        if (original == null)
            return null;
        if (!infectedCopies.TryGetValue(original, out Material copy) || copy == null)
        {
            copy = MakeInfected(original);
            infectedCopies[original] = copy;
        }
        return copy;
    }

    /// <summary>
    /// A new infected copy of a ghost material: white, with no halftone dots. The ghosts' dots drawn grey on the white
    /// made an infected ghost hard to read (playtest, 2026-12-18); the plain shading still gives it shape
    /// </summary>
    internal static Material MakeInfected(Material original)
    {
        Material copy = new Material(original) { name = "Infected" };
        Colourblind.Tint(copy, "_BaseColor", INFECTED_BODY);
        Colourblind.Tint(copy, "_MainColor", INFECTED_BODY);
        Colourblind.Tint(copy, "_HalfToneColor", INFECTED_SHADE);
        Colourblind.Tint(copy, "_RimColor", INFECTED_RIM);
        Colourblind.Tint(copy, "_ShadowColor", INFECTED_SHADE);
        if (copy.HasProperty("_HalfToneEnabled"))
            copy.SetFloat("_HalfToneEnabled", 0f);
        return copy;
    }

    void AddInfectedMarker(int seat)
    {
        Transform ball = BallOf(seat);
        if (ball == null || (infectedMarkers.TryGetValue(seat, out GameObject had) && had != null))
            return;
        GameObject holder = new GameObject("Infected Marker");
        holder.transform.SetParent(ball, false);
        CompassMarker marker = holder.AddComponent<CompassMarker>();
        marker.icon = ModeIcons.Infected();
        infectedMarkers[seat] = holder;
        AddToCompasses(marker);
    }

    static SkinnedMeshRenderer GhostOf(int seat)
    {
        Transform ghost = Find(PlayerOf(seat), "Player_Model");
        return ghost != null ? ghost.GetComponent<SkinnedMeshRenderer>() : null;
    }

    static void Dress(int seat, Material colour)
    {
        SkinnedMeshRenderer ghost = GhostOf(seat);
        if (ghost == null || colour == null)
            return;
        Material[] materials = ghost.sharedMaterials;
        materials[0] = colour;
        ghost.sharedMaterials = materials;
        foreach (string eyelid in new[] { "Eyelid Left", "Eyelid Right" })
        {
            Transform lid = Find(PlayerOf(seat), eyelid);
            if (lid != null && lid.GetComponent<MeshRenderer>() != null)
                lid.GetComponent<MeshRenderer>().sharedMaterial = colour;
        }
    }

    static Transform Find(GameObject root, string name)
    {
        if (root == null)
            return null;
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            if (child.name == name)
                return child;
        return null;
    }

    // Hot Potato: a player out disappears and stops (this machine's own players), and watches someone still in
    void ShowOut(ModeMatch match)
    {
        foreach (int seat in TimedModeRules.Seats(match.Out & match.Players & ~shownOut))
        {
            GameObject player = PlayerOf(seat);
            if (player == null)
                continue;
            Play("death");
            if ((quietOut & 1 << seat) == 0 && Application.isPlaying)
            {
                // Out just now: the blast, with their own hat, while it can still be copied
                Transform from = BallOf(seat), hat = Find(player, "Hat Object");
                ModeEffects.Blast(from != null ? from.position : player.transform.position,
                    hat != null ? hat.GetComponent<Renderer>() : null);
            }
            TakeOut(seat, player);
            OrderHandler handler = OrderSync.HandlerIn(seat);
            BallDriving ball = handler != null ? handler.GetComponent<BallDriving>() : null;
            if (ball != null && !RemoteAvatar.IsRemote(handler) && ball.GetComponent<BotDriver>() == null)
            {
                StartSpectating(seat, player);
                if (ControllerPrompts.Instance != null)
                    ControllerPrompts.Instance.ShowHint(Loc.Get("hotpotato.out"), 3f);
            }
            shownOut |= 1 << seat;
        }
    }

    // Unseen, stopped and not there to hit
    void TakeOut(int seat, GameObject player)
    {
        foreach (Renderer renderer in player.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer is ParticleSystemRenderer || IsViewPart(renderer))
                continue;
            if (!hidden.ContainsKey(renderer))
                hidden[renderer] = renderer.enabled;
            renderer.enabled = false;
        }
        OrderHandler handler = OrderSync.HandlerIn(seat);
        BallDriving ball = handler != null ? handler.GetComponent<BallDriving>() : null;
        if (ball != null && !RemoteAvatar.IsRemote(handler))
        {
            ball.FreezeBall(true);
            Rigidbody body = ball.Sphere != null ? ball.Sphere.GetComponent<Rigidbody>() : null;
            if (body != null)
                body.isKinematic = true;
        }
        foreach (Collider collider in player.GetComponentsInChildren<Collider>(true))
            if (!collider.isTrigger)
                collider.enabled = false;
    }

    // A player who went out mid-respawn comes back when the respawn ends: out again
    void KeepOut()
    {
        foreach (int seat in TimedModeRules.Seats(shownOut))
        {
            OrderHandler handler = OrderSync.HandlerIn(seat);
            BallDriving ball = handler != null ? handler.GetComponent<BallDriving>() : null;
            Collider collider = ball != null && ball.Sphere != null ? ball.Sphere.GetComponent<Collider>() : null;
            if (collider != null && collider.enabled && !RemoteAvatar.IsRemote(handler))
                TakeOut(seat, PlayerOf(seat));
        }
    }

    // The view's own parts (HUD canvases are UI, not renderers; the camera rig has none) stay as they are
    static bool IsViewPart(Renderer renderer) => renderer.GetComponentInParent<Canvas>() != null;

    void StartSpectating(int seat, GameObject player)
    {
        OrbitalCamera orbit = player.GetComponentInChildren<OrbitalCamera>(true);
        if (orbit == null || orbit.virtualCameraMain == null || spectators.ContainsKey(seat))
            return;
        Spectating watch = new Spectating
        {
            Camera = orbit.virtualCameraMain,
            Follow = orbit.virtualCameraMain.Follow,
            LookAt = orbit.virtualCameraMain.LookAt,
            Input = orbit.DriveInput,
        };
        watch.OnBoost = pressed => { if (pressed) watch.Next = true; };
        if (watch.Input != null)
            watch.Input.BoostButton += watch.OnBoost;
        MakeLabel(watch, seat);
        spectators[seat] = watch;
    }

    // Who they're watching, low in the middle of this player's own view
    void MakeLabel(Spectating watch, int seat)
    {
        if (spectateCanvas == null)
        {
            GameObject holder = new GameObject("Spectating", typeof(RectTransform));
            DontDestroyOnLoad(holder);
            spectateCanvas = GameCard.Canvas(holder, ModeInfoBox.SORTING_ORDER);
        }
        RectTransform box = GameCard.Box(spectateCanvas.transform, "Watching " + (seat + 1), out RectTransform content);
        Rect view = ViewOf(seat);
        box.anchorMin = box.anchorMax = new Vector2(view.x + view.width / 2f, view.y + view.height * 0.15f);
        box.pivot = new Vector2(0.5f, 0f);
        box.anchoredPosition = Vector2.zero;
        watch.Label = box;
        watch.Name = GameCard.Words(content, "Name", 40f, GameCard.GOLD);
        watch.Name.richText = false; // names are other players' text
        // The player's own boost button and NEXT PLAYER, not the word BOOST (playtest, 2026-12-11)
        GameObject next = ButtonPrompt.Build(content, "Switch", ButtonArtSet.Results().glyphs[0], watch.Name.font, 40f, 26f);
        next.GetComponentInChildren<TMPro.TextMeshProUGUI>().text = Loc.Get("spectate.next");
        PlayerSlot slot = PlayerInstantiate.Instance != null ? PlayerInstantiate.Instance.Roster[seat] : null;
        ButtonGlyph glyph = next.GetComponentInChildren<ButtonGlyph>();
        if (glyph != null && slot != null && slot.Input != null)
            glyph.Follow(slot.Input);
    }

    // The part of the screen a seat's view has
    static Rect ViewOf(int seat)
    {
        PlayerSlot slot = PlayerInstantiate.Instance != null ? PlayerInstantiate.Instance.Roster[seat] : null;
        PlayerCameraResizer resizer = slot != null && slot.Input != null ? slot.Input.GetComponent<PlayerCameraResizer>() : null;
        return resizer != null && resizer.PlayerReferenceCamera != null ? resizer.PlayerReferenceCamera.rect : new Rect(0f, 0f, 1f, 1f);
    }

    void Spectate(ModeMatch match)
    {
        foreach (Spectating watch in spectators.Values)
        {
            bool lost = watch.Watching == ModeMatch.NONE || match.IsOut(watch.Watching) || BallOf(watch.Watching) == null;
            if (!lost && !watch.Next)
                continue;
            watch.Watching = NextIn(match, watch.Watching);
            watch.Next = false;
            Watch(watch);
        }
    }

    // Their camera rides behind the player watched, framed as that player's own view is
    static void Watch(Spectating watch)
    {
        GameObject player = PlayerOf(watch.Watching);
        OrbitalCamera orbit = player != null ? player.GetComponentInChildren<OrbitalCamera>(true) : null;
        Transform steered = SteeredOf(watch.Watching);
        Transform follow = orbit != null && orbit.virtualCameraMain != null && orbit.virtualCameraMain.Follow != null ? orbit.virtualCameraMain.Follow : steered;
        Transform lookAt = orbit != null && orbit.virtualCameraMain != null && orbit.virtualCameraMain.LookAt != null ? orbit.virtualCameraMain.LookAt : FocusOf(steered);
        if (follow != null && watch.Camera != null)
        {
            watch.Camera.Follow = follow;
            watch.Camera.LookAt = lookAt;
        }
        if (watch.Name != null)
            watch.Name.text = watch.Watching == ModeMatch.NONE ? "" : Loc.Get("spectate.watching", Scoreboard.ShownName(watch.Watching));
    }

    /// <summary>Who an out player watches next: the next seat round from the last that's still in, or NONE</summary>
    internal static int NextIn(int players, int outMask, int after, System.Func<int, bool> there)
    {
        for (int step = 1; step <= Constants.MAX_PLAYERS; step++)
        {
            int seat = ((after < 0 ? -1 : after) + step + Constants.MAX_PLAYERS) % Constants.MAX_PLAYERS;
            if ((players & 1 << seat) != 0 && (outMask & 1 << seat) == 0 && there(seat))
                return seat;
        }
        return ModeMatch.NONE;
    }

    static int NextIn(ModeMatch match, int after) => NextIn(match.Players, match.Out, after, seat => BallOf(seat) != null);

    void PutEverythingBack()
    {
        watching = false;
        quietInfected = quietOut = 0;
        dressAt.Clear();
        foreach (KeyValuePair<int, Material> was in ghostWas)
            Dress(was.Key, was.Value);
        ghostWas.Clear();

        foreach (GameObject marker in infectedMarkers.Values)
        {
            if (marker != null)
            {
                RemoveFromCompasses(marker.GetComponent<CompassMarker>());
                Destroy(marker);
            }
        }
        infectedMarkers.Clear();

        foreach (KeyValuePair<Renderer, bool> was in hidden)
            if (was.Key != null)
                was.Key.enabled = was.Value;
        hidden.Clear();

        for (int seat = 0; seat < Constants.MAX_PLAYERS; seat++)
        {
            if ((shownOut & 1 << seat) == 0)
                continue;
            GameObject player = PlayerOf(seat);
            if (player != null)
                foreach (Collider collider in player.GetComponentsInChildren<Collider>(true))
                    collider.enabled = true;
            OrderHandler handler = OrderSync.HandlerIn(seat);
            BallDriving ball = handler != null ? handler.GetComponent<BallDriving>() : null;
            if (ball != null && !RemoteAvatar.IsRemote(handler))
            {
                Rigidbody body = ball.Sphere != null ? ball.Sphere.GetComponent<Rigidbody>() : null;
                if (body != null)
                    body.isKinematic = false;
                ball.FreezeBall(false);
            }
        }

        foreach (Spectating watch in spectators.Values)
        {
            if (watch.Input != null)
                watch.Input.BoostButton -= watch.OnBoost;
            if (watch.Camera != null)
            {
                watch.Camera.Follow = watch.Follow;
                watch.Camera.LookAt = watch.LookAt;
            }
            if (watch.Label != null)
                Destroy(watch.Label.gameObject);
        }
        spectators.Clear();

        SetSlowBoost(shownCrown, false);
        BuffPotatoHolder(ModeMatch.NONE);
        ShowHat();
        if (crownOnCompass)
            RemoveFromCompasses(crownMarker);
        crownOnCompass = false;
        if (crown != null)
            crown.SetActive(false);
        if (beacon != null)
            beacon.SetActive(false);
        HidePotato();
        shownCrown = shownPotato = ModeMatch.NONE;
        shownInfected = shownOut = 0;
    }
}
