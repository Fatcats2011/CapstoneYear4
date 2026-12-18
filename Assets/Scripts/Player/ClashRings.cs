using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Two boosting players hit each other: they go straight through (BoostThrough), and a shockwave races out along the road
/// from where they met, each half in one ghost's colour on the side it was heading, with a white flash and streaks of
/// both. Everyone sees it. Every machine shows it once per clash (OrderHandler.Hit in a local match, OnlineSteals online).
/// The ring lies on a sheet shaped to the ground (ClashGround), drawn by ClashRing.shader. ClashBurst.shader moves the
/// flash and the streaks by itself. Both are on the layer a boosting player's view draws over its purple (RenderInPhase):
/// anything else is painted over there, and the two players are always boosting. One object keeps a few of both, made before the first clash and kept between scenes
/// </summary>
public class ClashRings : MonoBehaviour
{
    /// <summary>
    /// Seconds the ring takes to reach its full size, until it starts to fade, and until it's gone. Its front has to stay
    /// ahead of the two players, at 22 m/s, or it's behind their cameras before they've seen it
    /// </summary>
    public const float GROWS = 0.7f, FADES = 0.6f, LIFE = 1.2f;

    /// <summary>RenderInPhase, which the normal view and a boosting player's both draw</summary>
    public const int LAYER = 28;

    /// <summary>Clashes shown at once: with four players, two pairs, and one more while an old one fades</summary>
    public const int POOL = 3;

    const float LIFT = 0.05f;

    static readonly int COLOUR_A = Shader.PropertyToID("_ColourA"), COLOUR_B = Shader.PropertyToID("_ColourB"), AXIS = Shader.PropertyToID("_Axis"),
        RADIUS = Shader.PropertyToID("_Radius"), FADE = Shader.PropertyToID("_Fade"), AGE = Shader.PropertyToID("_Age"),
        FLASH = Shader.PropertyToID("_Flash"), SEED = Shader.PropertyToID("_Seed");

    static ClashRings instance;

    sealed class Clash
    {
        public MeshRenderer ring, burst;
        public Mesh ground;
        public MaterialPropertyBlock block;
        public float age = LIFE;
    }

    readonly Clash[] clashes = new Clash[POOL];
    readonly Vector3[] points = new Vector3[ClashGround.POINTS];
    readonly float[] open = new float[ClashGround.POINTS];
    readonly Vector2[] shown = new Vector2[ClashGround.POINTS];
    Mesh streaks;
    int next;

    /// <summary>Makes the rings if they aren't there yet, so the first clash doesn't hitch</summary>
    public static ClashRings Ready()
    {
        if (instance == null)
        {
            GameObject made = new GameObject("Clash Rings");
            if (Application.isPlaying)
                DontDestroyOnLoad(made);
            instance = made.AddComponent<ClashRings>();
            instance.Make();
        }
        return instance;
    }

    /// <summary>Two boosting players hit each other: the ring, the flash and the streaks between them</summary>
    public static void Show(BallDriving a, BallDriving b)
    {
        if (a == null || b == null || a.Sphere == null || b.Sphere == null)
            return;
        Vector3 spotA = a.Sphere.transform.position, spotB = b.Sphere.transform.position;
        Ready().Show((spotA + spotB) / 2f, Axis(a.transform.forward, b.transform.forward, spotA, spotB),
            SpiritTears.ColourOf(SpiritTears.BodyOf(a.transform)), SpiritTears.ColourOf(SpiritTears.BodyOf(b.transform)));
    }

    /// <summary>
    /// The way player A's half faces, level: the way A heads, less the way B does. Heading much the same way, it's from B
    /// to A (the one in front gets the front half). Headings and not speeds: another machine's ball has none here
    /// </summary>
    public static Vector3 Axis(Vector3 forwardA, Vector3 forwardB, Vector3 spotA, Vector3 spotB)
    {
        Vector3 axis = Vector3.ProjectOnPlane(forwardA - forwardB, Vector3.up);
        if (axis.magnitude < 0.5f)
            axis = Vector3.ProjectOnPlane(spotA - spotB, Vector3.up);
        return axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector3.forward;
    }

    internal void Show(Vector3 spot, Vector3 axis, Color colourA, Color colourB)
    {
        Clash clash = clashes[next];
        next = (next + 1) % POOL;

        bool grounded = ClashGround.Drape(spot, points, open, out Vector3 middle);
        if (grounded)
        {
            for (int i = 0; i < points.Length; i++)
                shown[i] = new Vector2(open[i], 0f);
            clash.ground.vertices = points;
            clash.ground.uv = shown;
            clash.ground.RecalculateBounds();
            clash.ring.transform.position = middle + Vector3.up * LIFT;
        }
        clash.burst.transform.position = spot;

        clash.block.SetColor(COLOUR_A, colourA);
        clash.block.SetColor(COLOUR_B, colourB);
        clash.block.SetVector(AXIS, axis);
        clash.block.SetFloat(SEED, Random.value * 10f);
        clash.block.SetFloat(FLASH, Comfort.ReduceMotion ? 0f : 1f);
        clash.age = 0f;
        Draw(clash);
        clash.ring.gameObject.SetActive(grounded);
        clash.burst.gameObject.SetActive(true);
    }

    void Update()
    {
        Step(Time.deltaTime);
    }

    /// <summary>Moves every showing clash on by this many seconds</summary>
    internal void Step(float seconds)
    {
        foreach (Clash clash in clashes)
        {
            if (clash == null || clash.age >= LIFE)
                continue;
            clash.age += seconds;
            if (clash.age >= LIFE)
            {
                clash.ring.gameObject.SetActive(false);
                clash.burst.gameObject.SetActive(false);
                continue;
            }
            Draw(clash);
        }
    }

    static void Draw(Clash clash)
    {
        clash.block.SetFloat(RADIUS, Radius(clash.age));
        clash.block.SetFloat(FADE, Fade(clash.age));
        clash.block.SetFloat(AGE, clash.age);
        clash.ring.SetPropertyBlock(clash.block);
        clash.burst.SetPropertyBlock(clash.block);
    }

    /// <summary>How far out the ring is at an age, in metres: fast at first, then easing to its full size</summary>
    public static float Radius(float age)
    {
        float left = 1f - Mathf.Clamp01(age / GROWS);
        return ClashGround.RADIUS * (1f - left * left * left);
    }

    /// <summary>How strong the ring is at an age, from 1 to 0</summary>
    public static float Fade(float age)
    {
        return 1f - Mathf.Clamp01((age - FADES) / (LIFE - FADES));
    }

    void Make()
    {
        Material ringMaterial = Resources.Load<Material>("Effects/ClashRing"), burstMaterial = Resources.Load<Material>("Effects/ClashBurst");
        int[] triangles = Triangles();
        streaks = Streaks();
        for (int i = 0; i < POOL; i++)
        {
            Clash clash = new Clash { block = new MaterialPropertyBlock(), ground = new Mesh { name = "Clash Ring Ground", hideFlags = HideFlags.HideAndDontSave } };
            clash.ground.MarkDynamic();
            clash.ground.vertices = points;
            clash.ground.uv = shown;
            clash.ground.triangles = triangles;
            clash.ring = Part("Clash Ring", clash.ground, ringMaterial);
            clash.burst = Part("Clash Burst", streaks, burstMaterial);
            clashes[i] = clash;
        }
    }

    MeshRenderer Part(string partName, Mesh mesh, Material material)
    {
        GameObject part = new GameObject(partName) { layer = LAYER };
        part.SetActive(false);
        part.transform.SetParent(transform, false);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = part.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    void OnDestroy()
    {
        foreach (Clash clash in clashes)
        {
            if (clash != null)
                Discard(clash.ground);
        }
        Discard(streaks);
        if (instance == this)
            instance = null;
    }

    static void Discard(Object made)
    {
        if (made == null)
            return;
        if (Application.isPlaying)
            Destroy(made);
        else
            DestroyImmediate(made);
    }

    // The ground sheet's faces: a fan in the middle, then a strip for every step outwards
    static int[] Triangles()
    {
        int[] made = new int[ClashGround.SPOKES * (3 + (ClashGround.STEPS - 1) * 6)];
        int at = 0;
        for (int spoke = 0; spoke < ClashGround.SPOKES; spoke++)
        {
            int here = spoke * ClashGround.STEPS, beside = (spoke + 1) % ClashGround.SPOKES * ClashGround.STEPS;
            made[at++] = ClashGround.POINTS - 1;
            made[at++] = beside;
            made[at++] = here;
            for (int step = 0; step < ClashGround.STEPS - 1; step++)
            {
                made[at++] = here + step;
                made[at++] = beside + step;
                made[at++] = beside + step + 1;
                made[at++] = here + step;
                made[at++] = beside + step + 1;
                made[at++] = here + step + 1;
            }
        }
        return made;
    }

    const int STREAKS = 28;

    // The flash and the streaks: a quad each, which ClashBurst.shader places. Position: the way a streak flies (the flash:
    // none). uv: across and along the quad. uv2: how far it flies (0-1), and 1 for the flash
    static Mesh Streaks()
    {
        Vector3[] ways = new Vector3[(STREAKS + 1) * 4];
        Vector2[] corners = new Vector2[ways.Length], kinds = new Vector2[ways.Length];
        int[] triangles = new int[(STREAKS + 1) * 6];
        System.Random random = new System.Random(7); // the same streaks every time: each clash turns and colours them its own way
        for (int i = 0; i <= STREAKS; i++)
        {
            bool flash = i == STREAKS;
            float turn = (i + (float)random.NextDouble() * 0.6f) * Mathf.PI * 2f / STREAKS;
            Vector3 way = flash ? Vector3.zero : new Vector3(Mathf.Cos(turn), 0.15f + (float)random.NextDouble() * 0.7f, Mathf.Sin(turn));
            Vector2 kind = new Vector2(0.4f + (float)random.NextDouble() * 0.6f, flash ? 1f : 0f);
            for (int corner = 0; corner < 4; corner++)
            {
                ways[i * 4 + corner] = way;
                corners[i * 4 + corner] = new Vector2(corner % 2 * 2 - 1, corner / 2 * 2 - 1);
                kinds[i * 4 + corner] = kind;
            }
            int[] quad = { 0, 2, 1, 2, 3, 1 };
            for (int k = 0; k < 6; k++)
                triangles[i * 6 + k] = i * 4 + quad[k];
        }
        Mesh mesh = new Mesh { name = "Clash Streaks", hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = ways;
        mesh.uv = corners;
        mesh.uv2 = kinds;
        mesh.triangles = triangles;
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 40f); // the shader moves them this far
        return mesh;
    }
}
