using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The spirit wisps round a boosting ghost, in its own colour: three lights racing round the scooter, each leaving a
/// ribbon that twists away behind along the way it came. SpiritWisps.shader does the spiral from a small mesh; this drags
/// the path it winds round behind the scooter (from how it moves, so a replayed ghost and another machine's need nothing
/// else) and says how far open it is. BoostFlare has one for each scooter, HighlightReel one for each stand-in
/// </summary>
public class SpiritWisps : MonoBehaviour
{
    /// <summary>Seconds it takes to open (past its full size, then settling) and to close</summary>
    public const float OPENS = 0.12f, SETTLES = 0.15f, CLOSES = 0.25f;

    const float OVERSHOOT = 0.25f;
    const float SLOW_SPIN = 0.3f; // with Reduce motion
    const float MOST_MOVE = 5f;   // in one frame, in metres: more is a respawn or a cut
    const int KNOTS = 8;          // SpiritWisps.shader's, too
    const float GAP = 1f;         // between two knots, in metres: the ribbons are (KNOTS - 1) * GAP long

    static readonly int COLOUR = Shader.PropertyToID("_Colour"), PATH = Shader.PropertyToID("_Path"),
        STRENGTH = Shader.PropertyToID("_Strength"), CLOCK = Shader.PropertyToID("_Clock");

    static Material material;
    static Mesh mesh;

    readonly Vector4[] path = new Vector4[KNOTS]; // from the scooter backwards
    MeshRenderer drawn;
    MaterialPropertyBlock block;
    float on, off = CLOSES, clock;

    /// <summary>The way the ribbons leave the scooter: back along the way it came</summary>
    internal Vector3 Back { get { return ((Vector3)(path[1] - path[0])).normalized; } }

    /// <summary>Where the ribbons end</summary>
    internal Vector3 End { get { return path[KNOTS - 1]; } }

    /// <summary>Whether any of it shows</summary>
    public bool Showing { get { return drawn != null && drawn.gameObject.activeSelf; } }

    internal Renderer Renderer { get { return drawn; } }

    /// <summary>A set of wisps, not showing, under this object</summary>
    public static SpiritWisps Make(Transform parent)
    {
        if (material == null)
            material = Resources.Load<Material>("Effects/SpiritWisps");
        if (mesh == null)
            mesh = Shape();

        GameObject made = new GameObject("Spirit Wisps") { layer = ClashRings.LAYER }; // or a boosting rival's purple view paints over it
        made.SetActive(false);
        made.transform.SetParent(parent, false);
        made.AddComponent<MeshFilter>().sharedMesh = mesh;
        SpiritWisps wisps = made.AddComponent<SpiritWisps>();
        wisps.drawn = made.AddComponent<MeshRenderer>();
        wisps.drawn.sharedMaterial = material;
        wisps.drawn.shadowCastingMode = ShadowCastingMode.Off;
        wisps.drawn.receiveShadows = false;
        wisps.block = new MaterialPropertyBlock();
        wisps.clock = Random.value * 10f; // no two spin in step
        return wisps;
    }

    /// <summary>Once a frame, boosting or not: where the ghost is now, and whether it boosts</summary>
    /// <param name="spot">The foot of the scooter</param>
    /// <param name="facing">The way it faces, for a scooter that hasn't moved yet</param>
    public void Show(Vector3 spot, Vector3 facing, Color colour, bool boosting, float seconds)
    {
        if (boosting && off > 0f)
        {
            // From nothing, or closing after the last boost: open again from there
            on = OPENS * Mathf.Clamp01(1f - off / CLOSES);
            if (!Showing)
            {
                for (int i = 0; i < KNOTS; i++)
                    path[i] = spot - facing * (0.02f * i);
            }
            off = 0f;
        }
        else if (boosting)
            on += seconds;
        else
            off += seconds;

        float strength = Strength(on, off);
        bool shows = boosting || strength > 0f;
        if (drawn.gameObject.activeSelf != shows)
            drawn.gameObject.SetActive(shows);
        if (!shows)
            return;

        Drag(spot);
        clock += seconds * (Comfort.ReduceMotion ? SLOW_SPIN : 1f);
        transform.SetPositionAndRotation(spot, Quaternion.identity);
        block.SetColor(COLOUR, colour);
        block.SetVectorArray(PATH, path);
        block.SetFloat(STRENGTH, strength);
        block.SetFloat(CLOCK, clock);
        drawn.SetPropertyBlock(block);
    }

    // The path follows like a rope: each knot is pulled along once the one before it is further off than the gap
    void Drag(Vector3 spot)
    {
        Vector4 moved = (Vector4)spot - path[0];
        if (moved.magnitude > MOST_MOVE)
        {
            for (int i = 0; i < KNOTS; i++)
                path[i] += moved;
            return;
        }
        path[0] = spot;
        for (int i = 1; i < KNOTS; i++)
            path[i] = path[i - 1] + (Vector4)Vector3.ClampMagnitude(path[i] - path[i - 1], GAP);
    }

    /// <summary>Gone at once, with nothing left to close (a fall in the water, a cut)</summary>
    public void PutOut()
    {
        on = 0f;
        off = CLOSES;
        if (Showing)
            drawn.gameObject.SetActive(false);
    }

    /// <summary>How open it is, 1 at its full size, so long after it began and so long after it stopped (0: it hasn't)</summary>
    public static float Strength(float on, float off)
    {
        float up = Mathf.Clamp01(on / OPENS);
        if (!Comfort.ReduceMotion)
            up += OVERSHOOT * Mathf.Sin(Mathf.PI * Mathf.Clamp01(on / (OPENS + SETTLES)));
        return up * Mathf.Clamp01(1f - off / CLOSES);
    }

    const int WISPS = 3, JOINTS = 36;

    // For each wisp a strip for its ribbon, then a square for its light, on top. uv: across (-1 to 1), and along (0-1) or
    // up the square (-1 to 1). uv2: which wisp, and 1 for the square. The shader places it all
    static Mesh Shape()
    {
        int each = JOINTS * 2 + 4, points = WISPS * each;
        Vector2[] corners = new Vector2[points], kinds = new Vector2[points];
        int[] triangles = new int[WISPS * JOINTS * 6];
        int at = 0;
        for (int wisp = 0; wisp < WISPS; wisp++)
        {
            int first = wisp * each;
            for (int i = 0; i < each; i++)
            {
                bool square = i >= JOINTS * 2;
                corners[first + i] = new Vector2(i % 2 * 2 - 1, square ? i / 2 % 2 * 2 - 1 : i / 2 / (JOINTS - 1f));
                kinds[first + i] = new Vector2(wisp, square ? 1f : 0f);
            }
            for (int joint = 0; joint <= JOINTS; joint++)
            {
                if (joint == JOINTS - 1)
                    continue; // the ribbon's end and the square aren't joined
                foreach (int corner in new[] { 0, 2, 1, 2, 3, 1 })
                    triangles[at++] = first + joint * 2 + corner;
            }
        }
        Mesh made = new Mesh { name = "Spirit Wisps", hideFlags = HideFlags.HideAndDontSave };
        made.vertices = new Vector3[points];
        made.uv = corners;
        made.uv2 = kinds;
        made.triangles = triangles;
        made.bounds = new Bounds(Vector3.up, Vector3.one * 20f); // the shader moves them this far
        return made;
    }
}
