using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// What each timed mode's deciding moment looks like. Hot Potato: the holder goes in an inked blast, their own hat thrown
/// up and a ghost of their own rising out of the smoke. Infection: the caught ghost's colour is pulled out of it in wisps,
/// and it turns the infected colour as the last of it goes. Kings Crown: a beam of light comes down on the new holder and
/// the crown floats down it. Gold Rush: the Mother Lode's pillar and package slam down, the road cracks with gold light
/// and nuggets bounce out. Only a show: who is out, infected, crowned or carrying is decided exactly when it was.
/// ModeVisuals starts them from what every machine already knows, so nothing is sent for them, and the highlight reel
/// starts them from its clips. ModeEffect.shader draws the light from its age, on the layer a boosting player's purple
/// view draws too. One object keeps a few, kept between scenes, like Handovers
/// See docs/superpowers/specs/2026-12-17-mode-effects-design.md
/// </summary>
public class ModeEffects : MonoBehaviour
{
    /// <summary>Seconds each lasts</summary>
    public const float BLAST_LIFE = 1.45f, DRAIN_LIFE = 0.85f, CROWN_LIFE = 1.3f, STRIKE_LIFE = 1.3f;

    /// <summary>Seconds until the caught ghost has lost its colour, the crown is on the head, and the pillar has landed</summary>
    public const float DRAINS = 0.27f, CROWN_FALLS = 0.33f, STRIKES = 0.2f;

    /// <summary>Metres the crown comes down, and the pillar</summary>
    public const float CROWN_FROM = 3.4f, STRIKE_FROM = 40f;

    /// <summary>Shown at once</summary>
    public const int POOL = 6;

    const float HAT_UP = 9.5f, HAT_FALLS = 11f, HAT_SPINS = 520f; // metres a second, metres a second squared, degrees a second
    const float GHOST_WAITS = 0.15f, GHOST_RISES = 3f, GHOST_FADES = 0.9f, GHOST_GONE = 0.4f;
    const float MOST_MOVE = 5f;  // a rider in one frame, in metres: more is a respawn
    const float OVERLAP = 0.04f; // the order's own package is back a frame before its stand-in goes: never neither

    static readonly Color PINK = Hex(0xff4fc4), ROSE = Hex(0xffc2ee), PURPLE = Hex(0x7a2cf0), SMOKE = Hex(0x8a44e8), DEEP = Hex(0x3a0f78),
        GOLD = Hex(0xffc928), PALE = Hex(0xfff3b0), AMBER = Hex(0xe08a00);

    static readonly int COLOUR = Shader.PropertyToID("_Colour"), LIGHT = Shader.PropertyToID("_Light"), DARK = Shader.PropertyToID("_Dark"),
        SMOKES = Shader.PropertyToID("_Smoke"), SHADE = Shader.PropertyToID("_Shade"), RING_COLOUR = Shader.PropertyToID("_RingColour"),
        RING_LIGHT = Shader.PropertyToID("_RingLight"), GLOW_COLOUR = Shader.PropertyToID("_GlowColour"), AT = Shader.PropertyToID("_At"),
        AGE = Shader.PropertyToID("_Age"), CALM = Shader.PropertyToID("_Calm"), SEED = Shader.PropertyToID("_Seed"),
        RING = Shader.PropertyToID("_Ring"), RING_AT = Shader.PropertyToID("_RingAt"), GLOW_AT = Shader.PropertyToID("_GlowAt"),
        GLOW_WHEN = Shader.PropertyToID("_GlowWhen");

    internal enum Kind { Blast, Drain, Crown, Strike }

    static ModeEffects instance;

    sealed class Show
    {
        public Kind kind;
        public MeshFilter lightMesh, hatMesh, ghostMesh, parcelMesh;
        public MeshRenderer light, hat, ghost, parcel;
        public Mesh baked;
        public MaterialPropertyBlock block;
        public Transform follow, head, beam;
        public Vector3 beamHome;
        public Vector3 at, rider, hatFrom, ghostFrom, parcelSize;
        public Quaternion hatTurned;
        public Vector3 hatSize;
        public float ghostSize;
        public bool calm, hasHat, hasGhost, hasParcel;
        public float age, life;
        public bool Live { get { return age < life; } }
    }

    readonly Show[] shows = new Show[POOL];
    readonly Mesh[] meshes = new Mesh[4];
    int next;

    /// <summary>Makes them if they aren't there yet, so the first one doesn't hitch</summary>
    public static ModeEffects Ready()
    {
        if (instance == null)
        {
            GameObject made = new GameObject("Mode Effects");
            if (Application.isPlaying)
                DontDestroyOnLoad(made);
            instance = made.AddComponent<ModeEffects>();
            instance.Make();
        }
        return instance;
    }

    /// <summary>Hot Potato: the cursed package has gone off on a player standing here</summary>
    /// <param name="ghost">Their ghost, to rise out of the smoke (not shown: none)</param>
    /// <param name="hat">Their hat, to be thrown (none, or not worn: none)</param>
    public static void Blast(Vector3 at, SkinnedMeshRenderer ghost, Renderer hat)
    {
        Show show = Ready().Begin(Kind.Blast, BLAST_LIFE, Floor(at), null);
        show.block.SetColor(COLOUR, PINK);
        show.block.SetColor(LIGHT, ROSE);
        show.block.SetColor(DARK, PURPLE);
        show.block.SetColor(SMOKES, SMOKE);
        show.block.SetColor(SHADE, DEEP);
        show.block.SetColor(RING_COLOUR, PURPLE);
        show.block.SetColor(RING_LIGHT, ROSE);
        show.block.SetColor(GLOW_COLOUR, ROSE);
        show.block.SetVector(RING, new Vector4(11f, 0.65f, 0f, 1.5f));
        show.block.SetFloat(RING_AT, 0f);
        show.block.SetVector(GLOW_AT, new Vector4(0f, 1.2f, 0f, 9f));
        show.block.SetVector(GLOW_WHEN, new Vector4(0f, 0.1f, 0f, 0f));

        MeshFilter hatShape = hat != null ? hat.GetComponent<MeshFilter>() : null;
        show.hasHat = !show.calm && hatShape != null && hatShape.sharedMesh != null && hat.enabled && hat.gameObject.activeInHierarchy;
        if (show.hasHat)
        {
            show.hatMesh.sharedMesh = hatShape.sharedMesh;
            show.hat.sharedMaterials = hat.sharedMaterials;
            show.hatFrom = hat.transform.position;
            show.hatTurned = hat.transform.rotation;
            show.hatSize = hat.transform.lossyScale;
        }
        show.hasGhost = ghost != null && ghost.sharedMesh != null;
        if (show.hasGhost)
        {
            ghost.BakeMesh(show.baked, true); // as it sat that moment, its size in the mesh
            show.baked.RecalculateBounds();
            show.ghost.sharedMaterials = ghost.sharedMaterials;
            show.ghostFrom = ghost.transform.position;
            show.ghost.transform.rotation = ghost.transform.rotation;
        }
        Draw(show);
    }

    /// <summary>Infection: this ghost has been caught, and wore this colour. It wears the infected one from DRAINS on</summary>
    public static void Drain(Transform follow, Color colour)
    {
        if (follow == null)
            return;
        Show show = Ready().Begin(Kind.Drain, DRAIN_LIFE, follow.position, follow);
        show.block.SetColor(COLOUR, colour);
        show.block.SetColor(LIGHT, Color.Lerp(colour, Color.white, 0.55f));
        show.block.SetColor(RING_COLOUR, Color.white);
        show.block.SetColor(RING_LIGHT, Color.Lerp(colour, Color.white, 0.7f));
        show.block.SetColor(GLOW_COLOUR, Color.white);
        show.block.SetVector(RING, new Vector4(4.2f, 0.5f, 1f, 0.7f));
        show.block.SetFloat(RING_AT, DRAINS);
        show.block.SetVector(GLOW_AT, new Vector4(0f, 1.3f, 0f, 2.3f));
        show.block.SetVector(GLOW_WHEN, new Vector4(DRAINS, 0.3f, DRAINS, 0f));
        Draw(show);
    }

    /// <summary>Kings Crown: this seat has just taken the crown. The crown itself comes down by CrownDrop</summary>
    /// <param name="follow">The ground under them</param>
    /// <param name="head">Where the crown lands</param>
    public static void Crowned(Transform follow, Transform head)
    {
        if (follow == null)
            return;
        ModeEffects effects = Ready();
        foreach (Show old in effects.shows)
        {
            if (old.Live && old.kind == Kind.Crown)
                effects.End(old); // one crown, one beam
        }
        Show show = effects.Begin(Kind.Crown, CROWN_LIFE, follow.position, follow);
        show.head = head;
        show.block.SetColor(COLOUR, GOLD);
        show.block.SetColor(LIGHT, PALE);
        show.block.SetColor(GLOW_COLOUR, Color.white);
        show.block.SetVector(GLOW_WHEN, new Vector4(CROWN_FALLS, 0.2f, 0f, 0f));
        Draw(show);
    }

    /// <summary>Metres over the head the crown is now, on its way down (0: it's on)</summary>
    public static float CrownDrop()
    {
        if (instance == null)
            return 0f;
        foreach (Show show in instance.shows)
        {
            if (show.Live && show.kind == Kind.Crown)
                return CROWN_FROM * Mathf.Pow(1f - Mathf.Clamp01(show.age / CROWN_FALLS), 3f);
        }
        return 0f;
    }

    /// <summary>Gold Rush: a Mother Lode has just appeared here. Its pillar comes down by PillarDrop</summary>
    /// <param name="lode">Its order, whose package falls with the pillar (none: only the light)</param>
    public static void Strike(Vector3 at, Order lode)
    {
        Show show = Ready().Begin(Kind.Strike, STRIKE_LIFE, Floor(at), null);
        show.block.SetColor(COLOUR, GOLD);
        show.block.SetColor(LIGHT, PALE);
        show.block.SetColor(DARK, AMBER);
        show.block.SetColor(RING_COLOUR, GOLD);
        show.block.SetColor(RING_LIGHT, Color.white);
        show.block.SetColor(GLOW_COLOUR, PALE);
        show.block.SetVector(RING, new Vector4(8.5f, 0.6f, 1.5f, 1.3f));
        show.block.SetFloat(RING_AT, STRIKES);
        show.block.SetVector(GLOW_AT, new Vector4(0f, 1f, 0f, 8f));
        show.block.SetVector(GLOW_WHEN, new Vector4(STRIKES, 0.1f, 0f, 0f));

        Transform mesh = lode != null && lode.orderMeshObject != null ? lode.orderMeshObject.transform : null;
        MeshFilter shape = mesh != null ? mesh.GetComponent<MeshFilter>() : null;
        MeshRenderer look = mesh != null ? mesh.GetComponent<MeshRenderer>() : null;
        show.hasParcel = shape != null && shape.sharedMesh != null && look != null;
        if (show.hasParcel)
        {
            show.parcelMesh.sharedMesh = shape.sharedMesh;
            show.parcel.sharedMaterials = look.sharedMaterials;
            show.follow = mesh;
            show.parcelSize = mesh.lossyScale;
            lode.HideFor(STRIKES);
        }
        // The order's own beam comes down with the pillar
        show.beam = lode != null && lode.beacon != null ? lode.beacon.transform : null;
        if (show.beam != null)
            show.beamHome = show.beam.localPosition;
        Draw(show);
    }

    /// <summary>Metres over its spot the Mother Lode's pillar is now, on its way down (0: it has landed)</summary>
    public static float PillarDrop()
    {
        if (instance == null)
            return 0f;
        foreach (Show show in instance.shows)
        {
            if (show.Live && show.kind == Kind.Strike && show.age < STRIKES)
                return STRIKE_FROM * (1f - show.age / STRIKES);
        }
        return 0f;
    }

    /// <summary>Ends everything showing (a cut in the highlight reel, the match put away)</summary>
    public static void Clear()
    {
        if (instance == null)
            return;
        foreach (Show show in instance.shows)
        {
            if (show.Live)
                instance.End(show);
        }
    }

    /// <summary>How many are showing now</summary>
    internal static int Showing(Kind kind)
    {
        int count = 0;
        if (instance != null)
        {
            foreach (Show show in instance.shows)
                count += show.Live && show.kind == kind ? 1 : 0;
        }
        return count;
    }

    Show Begin(Kind kind, float life, Vector3 at, Transform follow)
    {
        Show show = shows[next];
        next = (next + 1) % POOL;
        if (show.Live)
            End(show);

        show.kind = kind;
        show.life = life;
        show.age = 0f;
        show.at = show.rider = at;
        show.follow = follow;
        show.head = show.beam = null;
        show.calm = Comfort.ReduceMotion;
        show.hasHat = show.hasGhost = show.hasParcel = false;
        show.lightMesh.sharedMesh = meshes[(int)kind];
        show.block.Clear();
        show.block.SetFloat(CALM, show.calm ? 1f : 0f);
        show.block.SetFloat(SEED, Random.value * 6.28f);
        show.light.gameObject.SetActive(true);
        return show;
    }

    void End(Show show)
    {
        show.age = show.life;
        if (show.beam != null)
            show.beam.localPosition = show.beamHome;
        show.follow = show.head = show.beam = null;
        foreach (MeshRenderer part in new[] { show.light, show.hat, show.ghost, show.parcel })
        {
            if (part.gameObject.activeSelf)
                part.gameObject.SetActive(false);
        }
    }

    void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += ForCamera;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= ForCamera;
    }

    // The blast's ghost shrinks away for a camera driving right through it: it never hides the road
    void ForCamera(ScriptableRenderContext context, Camera camera)
    {
        foreach (Show show in shows)
        {
            if (show == null || !show.Live || show.kind != Kind.Blast || !show.ghost.gameObject.activeSelf)
                continue;
            float away = Vector3.Distance(camera.transform.position, show.ghost.transform.position + Vector3.up);
            show.ghost.transform.localScale = Vector3.one * Mathf.Max(0.001f, show.ghostSize * Mathf.SmoothStep(0f, 1f, (away - 4f) / 4.5f));
        }
    }

    // After the scooters, the crown and the order's own tweens have moved
    void LateUpdate()
    {
        Step(Time.deltaTime);
    }

    /// <summary>Moves everything showing on by this many seconds</summary>
    internal void Step(float seconds)
    {
        foreach (Show show in shows)
        {
            if (show == null || !show.Live)
                continue;
            show.age += seconds;
            if (!show.Live)
            {
                End(show);
                continue;
            }
            Draw(show);
        }
    }

    static void Draw(Show show)
    {
        switch (show.kind)
        {
            case Kind.Blast: DrawBlast(show); break;
            case Kind.Strike: DrawStrike(show); break;
            default:
                // On the ground under them, wherever they've driven to (not across a respawn)
                if (show.follow != null && Vector3.Distance(show.follow.position, show.rider) < MOST_MOVE)
                {
                    show.rider = show.follow.position;
                    show.at = Floor(show.rider);
                }
                if (show.kind == Kind.Crown)
                {
                    Vector3 over = show.head != null ? show.head.position - show.at : Vector3.up * 1.9f;
                    show.block.SetVector(GLOW_AT, new Vector4(over.x, over.y + 0.3f, over.z, 1.3f));
                }
                break;
        }
        show.light.transform.position = show.at;
        show.block.SetVector(AT, show.at);
        show.block.SetFloat(AGE, show.age);
        show.light.SetPropertyBlock(show.block);
    }

    // The hat goes up spinning and comes back down; the ghost waits for the smoke, rises out of it swaying, and shrinks away
    static void DrawBlast(Show show)
    {
        float fall = HAT_UP * show.age - HAT_FALLS * 0.5f * show.age * show.age;
        bool hat = show.hasHat && fall > -1f;
        if (show.hat.gameObject.activeSelf != hat)
            show.hat.gameObject.SetActive(hat);
        if (hat)
        {
            Transform thrown = show.hat.transform;
            thrown.position = show.hatFrom + new Vector3(0.8f * show.age, fall, 0.6f * show.age);
            thrown.rotation = Quaternion.AngleAxis(HAT_SPINS * show.age, new Vector3(0.9f, 0.2f, 0.4f).normalized) * show.hatTurned;
            thrown.localScale = show.hatSize;
        }

        float risen = show.age - GHOST_WAITS;
        bool ghost = show.hasGhost && risen > 0f;
        if (show.ghost.gameObject.activeSelf != ghost)
            show.ghost.gameObject.SetActive(ghost);
        if (ghost)
        {
            Transform rising = show.ghost.transform;
            float sway = show.calm ? 0f : Mathf.Sin(risen * 6f);
            rising.position = show.ghostFrom + Vector3.up * (GHOST_RISES * risen) + rising.right * (0.35f * sway);
            show.ghostSize = Spring(risen * 4f) * (1f - Mathf.Clamp01((risen - GHOST_FADES) / GHOST_GONE));
            rising.localScale = Vector3.one * Mathf.Max(0.001f, show.ghostSize);
        }
    }

    // The package comes down with the pillar; the order's own is drawn from just before it lands
    static void DrawStrike(Show show)
    {
        float over = STRIKE_FROM * Mathf.Max(0f, 1f - show.age / STRIKES);
        if (show.beam != null)
        {
            show.beam.localPosition = show.beamHome;
            if (over > 0f)
                show.beam.position += Vector3.up * over;
            else
                show.beam = null;
        }
        bool falling = show.hasParcel && show.age < STRIKES + OVERLAP && show.follow != null;
        if (show.parcel.gameObject.activeSelf != falling)
            show.parcel.gameObject.SetActive(falling);
        if (!falling)
            return;
        Transform parcel = show.parcel.transform;
        parcel.SetPositionAndRotation(show.follow.position + Vector3.up * over, show.follow.rotation);
        parcel.localScale = show.parcelSize;
    }

    static float Spring(float t)
    {
        t = Mathf.Clamp01(t) - 1f;
        return 1f + 2.7f * t * t * t + 1.7f * t * t;
    }

    static Vector3 Floor(Vector3 spot)
    {
        return Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 30f, 1 << 29, QueryTriggerInteraction.Ignore) ? hit.point : spot;
    }

    static Color Hex(int rgb)
    {
        return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
    }

    void Make()
    {
        Material material = Resources.Load<Material>("Effects/ModeEffect");
        meshes[(int)Kind.Blast] = BlastMesh();
        meshes[(int)Kind.Drain] = DrainMesh();
        meshes[(int)Kind.Crown] = CrownMesh();
        meshes[(int)Kind.Strike] = StrikeMesh();
        for (int i = 0; i < POOL; i++)
        {
            Show show = new Show { block = new MaterialPropertyBlock(), life = 0f };
            show.baked = new Mesh { name = "Blast Ghost", hideFlags = HideFlags.HideAndDontSave };
            show.light = Part("Mode Effect Light", out show.lightMesh);
            show.light.sharedMaterial = material;
            show.hat = Part("Mode Effect Hat", out show.hatMesh);
            show.ghost = Part("Mode Effect Ghost", out show.ghostMesh);
            show.ghostMesh.sharedMesh = show.baked;
            show.parcel = Part("Mode Effect Package", out show.parcelMesh);
            shows[i] = show;
        }
    }

    // On the layer a boosting player's purple view draws too
    MeshRenderer Part(string partName, out MeshFilter mesh)
    {
        GameObject part = new GameObject(partName) { layer = ClashRings.LAYER };
        part.SetActive(false);
        part.transform.SetParent(transform, false);
        mesh = part.AddComponent<MeshFilter>();
        MeshRenderer renderer = part.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    void OnDestroy()
    {
        foreach (Mesh made in meshes)
            Scrap(made);
        foreach (Show show in shows)
        {
            if (show != null)
                Scrap(show.baked);
        }
        if (instance == this)
            instance = null;
    }

    static void Scrap(Mesh made)
    {
        if (made == null)
            return;
        if (Application.isPlaying)
            Destroy(made);
        else
            DestroyImmediate(made);
    }

    // What ModeEffect.shader calls each part. Drawn in the order they're added: the last is on top
    const int GROUND_RING = 0, STAR = 1, INK = 2, PUFF = 3, SPARK = 4, WISP = 5, BODY_RING = 6, GLOW = 7, BEAM = 8, RAYS = 9, DISC = 10,
        MOTE = 11, CRACK = 12, NUGGET = 13;

    static Mesh BlastMesh()
    {
        const int PUFFS = 15;
        Handovers.Parts parts = new Handovers.Parts(21);
        parts.Quad(GLOW, 0);
        parts.Ring(GROUND_RING, 0);
        parts.Ring(GROUND_RING, 1);
        // The ink round the smoke first, then the smoke over all of it: one outline round the whole cloud
        Vector3[] puffs = new Vector3[PUFFS];
        for (int i = 0; i < PUFFS; i++)
            puffs[i] = new Vector3(i, parts.Any().x, 0f);
        for (int i = 0; i < PUFFS; i++)
            parts.Quad(INK, i, puffs[i]);
        for (int i = 0; i < PUFFS; i++)
            parts.Quad(PUFF, i, puffs[i]);
        for (int i = 0; i < 4; i++)
            parts.Quad(STAR, i);
        for (int i = 0; i < 14; i++)
            for (int dab = 4; dab >= 0; dab--)
                parts.Quad(SPARK, i, new Vector3(i, dab, 0f));
        return parts.Build("Mode Effect Blast");
    }

    static Mesh DrainMesh()
    {
        Handovers.Parts parts = new Handovers.Parts(22);
        parts.Quad(GLOW, 0);
        parts.Ring(GROUND_RING, 0);
        parts.Ring(GROUND_RING, 1);
        for (int i = 0; i < 5; i++)
            parts.Ring(BODY_RING, i);
        for (int i = 0; i < 14; i++)
            for (int dab = 13; dab >= 0; dab--)
                parts.Quad(WISP, i, new Vector3(i, dab, 0f));
        return parts.Build("Mode Effect Drain");
    }

    static Mesh CrownMesh()
    {
        Handovers.Parts parts = new Handovers.Parts(23);
        parts.Quad(DISC, 0);
        parts.Quad(BEAM, 0);
        parts.Quad(RAYS, 0);
        for (int i = 0; i < 12; i++)
            parts.Quad(MOTE, i);
        parts.Quad(GLOW, 0);
        return parts.Build("Mode Effect Crown");
    }

    static Mesh StrikeMesh()
    {
        Handovers.Parts parts = new Handovers.Parts(24);
        parts.Quad(GLOW, 0);
        for (int line = 0; line < 2; line++) // the amber of every crack, then the pale line down each
            for (int i = 0; i < 9; i++)
                for (int piece = 0; piece < 5; piece++)
                    parts.Quad(CRACK, i, new Vector3(i, piece, line));
        parts.Ring(GROUND_RING, 0);
        parts.Ring(GROUND_RING, 1);
        for (int i = 0; i < 11; i++)
            parts.Quad(NUGGET, i);
        return parts.Build("Mode Effect Strike");
    }
}
