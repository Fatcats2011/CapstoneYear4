using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// A tear opens in a building's wall where a ghost boosts in and where it bursts out, in the ghost's colour. Everyone sees
/// it but the boosting player: their own cameras skip it, as they do the boost's sparks (BoostFlare). WallCrossing finds
/// the spots, and this shows a flat sheet there (SpiritTear.shader). Online each machine works it out for every scooter it
/// shows, so nothing is sent. A scooter with no view here (a CPU driver, another machine's player) hides it from no camera
/// </summary>
public class SpiritTears : MonoBehaviour
{
    /// <summary>How wide a tear is, going in and coming out, in metres (a ghost on its scooter is 2 high)</summary>
    public const float SIZE_IN = 3f, SIZE_OUT = 3.6f;

    /// <summary>Seconds a tear lasts, to open and to start closing</summary>
    public const float LIFE = 1.15f, OPENS = 0.12f, CLOSES = 0.3f;

    /// <summary>Tears a scooter can show at once (in and out of two buildings)</summary>
    public const int POOL = 4;

    // The sheet is wider than the tear drawn on it, which leaves room for its blobs and glow
    const float SHEET = 1.43f;
    const float OFF_WALL = 0.05f, LIFT = 0.35f;

    static readonly int INNER = Shader.PropertyToID("_Inner"), DEEP = Shader.PropertyToID("_Deep"), EDGE = Shader.PropertyToID("_Edge"),
        OPEN = Shader.PropertyToID("_Open"), AGE = Shader.PropertyToID("_Age"), SEED = Shader.PropertyToID("_Seed"), GROUND = Shader.PropertyToID("_GroundY");

    static Mesh sheet;
    static Material material;

    sealed class Tear
    {
        public MeshRenderer renderer;
        public float age = LIFE;
        public bool Showing { get { return renderer != null && age < LIFE; } }
    }

    readonly WallCrossing crossing = new WallCrossing();
    readonly Tear[] tears = new Tear[POOL];
    MaterialPropertyBlock block;
    BallDriving ball;
    BoostFlare flare;
    PlayerCameraResizer view;
    Renderer body;
    int next;
    bool hiding;

    /// <summary>Gives a scooter its tears, once</summary>
    public static void AttachTo(BallDriving driving)
    {
        if (driving != null && driving.GetComponent<SpiritTears>() == null)
            driving.gameObject.AddComponent<SpiritTears>();
    }

    internal void OnEnable()
    {
        ball = GetComponent<BallDriving>();
        flare = GetComponent<BoostFlare>();
        view = GetComponentInParent<PlayerCameraResizer>(true);
        crossing.Reset();
        for (int i = 0; i < POOL; i++)
        {
            if (tears[i] == null)
                tears[i] = new Tear();
            Make(tears[i]);
        }
        RenderPipelineManager.beginCameraRendering += HideFromOwner;
        RenderPipelineManager.endCameraRendering += ShowAgain;
    }

    internal void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= HideFromOwner;
        RenderPipelineManager.endCameraRendering -= ShowAgain;
        hiding = false;
        foreach (Tear tear in tears)
        {
            tear.age = LIFE;
            if (tear.renderer != null)
                tear.renderer.gameObject.SetActive(false);
        }
    }

    void OnDestroy()
    {
        foreach (Tear tear in tears)
        {
            if (tear != null && tear.renderer != null)
                Destroy(tear.renderer.gameObject);
        }
    }

    void FixedUpdate()
    {
        if (ball == null || ball.Sphere == null)
            return;
        if (ball.Respawn != null && (ball.Respawn.IsRespawning || ball.Respawn.RiderHidden))
        {
            crossing.Reset();
            return;
        }
        if (crossing.Step(ball.Sphere.transform.position, ball.Boosting || ball.Phasing, out WallHit hit))
            Show(hit);
    }

    void Update()
    {
        Step(Time.deltaTime);
    }

    /// <summary>Opens a tear on a wall, in this ghost's colour, with a burst of sparks</summary>
    internal void Show(WallHit hit)
    {
        Tear tear = tears[next];
        next = (next + 1) % POOL;
        if (tear.renderer == null)
            Make(tear);

        float size = hit.leaving ? SIZE_OUT : SIZE_IN;
        Vector3 centre = WallCrossing.Centre(hit, size) + hit.up * LIFT;
        Transform at = tear.renderer.transform;
        at.SetPositionAndRotation(centre + hit.normal * OFF_WALL, Quaternion.LookRotation(-hit.normal, hit.up));
        at.localScale = Vector3.one * (size * SHEET);

        Colours(BodyColour(), out Color inner, out Color deep, out Color edge);
        if (block == null)
            block = new MaterialPropertyBlock();
        tear.renderer.GetPropertyBlock(block);
        block.SetColor(INNER, inner);
        block.SetColor(DEEP, deep);
        block.SetColor(EDGE, edge);
        block.SetFloat(SEED, Random.value * 10f);
        block.SetFloat(GROUND, hit.point.y - BallDriving.SCOOTER_BELOW_BALL);
        block.SetFloat(OPEN, 0f);
        block.SetFloat(AGE, 0f);
        tear.renderer.SetPropertyBlock(block);
        tear.age = 0f;
        tear.renderer.gameObject.SetActive(true);

        if (flare == null)
            flare = GetComponent<BoostFlare>();
        if (flare != null)
            flare.Burst(hit.point + hit.normal * 0.2f);
    }

    /// <summary>Moves every showing tear on by this many seconds</summary>
    internal void Step(float seconds)
    {
        foreach (Tear tear in tears)
        {
            if (tear == null || !tear.Showing)
                continue;
            tear.age += seconds;
            if (tear.age >= LIFE)
            {
                tear.renderer.gameObject.SetActive(false);
                continue;
            }
            tear.renderer.GetPropertyBlock(block);
            block.SetFloat(OPEN, Open(tear.age));
            block.SetFloat(AGE, tear.age);
            tear.renderer.SetPropertyBlock(block);
        }
    }

    /// <summary>How far open a tear is at an age: snaps open, holds, then closes</summary>
    public static float Open(float age)
    {
        if (age < OPENS)
            return 1f - Mathf.Pow(1f - Mathf.Clamp01(age / OPENS), 3f);
        return 1f - Mathf.Pow(Mathf.Clamp01((age - CLOSES) / (LIFE - CLOSES)), 1.4f);
    }

    /// <summary>A tear's colours from the ghost's: its own in the middle, nearly black around it, and a light edge</summary>
    public static void Colours(Color ghost, out Color inner, out Color deep, out Color edge)
    {
        ghost.a = 1f;
        inner = ghost;
        deep = Color.Lerp(new Color(0.05f, 0.02f, 0.1f), ghost, 0.18f);
        edge = Color.Lerp(ghost, Color.white, 0.5f);
    }

    // The body's colour as it is now: colourblind mode and Infection change its material
    Color BodyColour()
    {
        if (body == null)
            body = BodyOf(transform);
        return ColourOf(body);
    }

    /// <summary>The ghost's body, from the object its BallDriving is on</summary>
    internal static Renderer BodyOf(Transform control)
    {
        Transform ghost = control.parent != null ? control.parent.Find(ScooterLook.GHOST) : null;
        return ghost != null ? ghost.GetComponent<Renderer>() : null;
    }

    /// <summary>A ghost's colour as its body shows it now, and purple for one with no body</summary>
    internal static Color ColourOf(Renderer body)
    {
        Material skin = body != null ? body.sharedMaterial : null;
        return skin != null && skin.HasProperty(HashReference._baseColorProperty) ? skin.GetColor(HashReference._baseColorProperty) : new Color(0.53f, 0.22f, 0.77f);
    }

    static void Make(Tear tear)
    {
        if (tear.renderer != null)
            return;
        if (material == null)
            material = Resources.Load<Material>("Effects/SpiritTear");
        if (sheet == null)
        {
            sheet = new Mesh { name = "Spirit Tear Sheet", hideFlags = HideFlags.HideAndDontSave };
            sheet.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f), new Vector3(-.5f, .5f), new Vector3(.5f, .5f) };
            sheet.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            sheet.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        }

        // RenderInPhase: a rival who is boosting too sees it. Their purple view paints over every other layer
        GameObject made = new GameObject("Spirit Tear") { layer = ClashRings.LAYER };
        made.SetActive(false);
        if (Application.isPlaying)
            DontDestroyOnLoad(made); // the scooter outlives the lobby's scene, and so do its tears
        made.AddComponent<MeshFilter>().sharedMesh = sheet;
        tear.renderer = made.AddComponent<MeshRenderer>();
        tear.renderer.sharedMaterial = material;
        tear.renderer.shadowCastingMode = ShadowCastingMode.Off;
        tear.renderer.receiveShadows = false;
        tear.age = LIFE;
    }

    /// <summary>Before each camera draws: the boosting player's own cameras skip their tears</summary>
    internal void HideFromOwner(ScriptableRenderContext context, Camera camera)
    {
        if (view == null || !BoostFlare.IsOwnCamera(camera, view.referenceCam, view.phaseCamera))
            return;
        hiding = true;
        Enable(false);
    }

    internal void ShowAgain(ScriptableRenderContext context, Camera camera)
    {
        if (!hiding)
            return;
        hiding = false;
        Enable(true);
    }

    void Enable(bool on)
    {
        foreach (Tear tear in tears)
        {
            if (tear.Showing)
                tear.renderer.enabled = on;
        }
    }
}
