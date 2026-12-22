using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// What a pickup and a drop-off look like. A pickup: the beam shoots up, a ring bursts along the ground, the package
/// tumbles onto the seat and three rings of light rise round the scooter as it drives off. A drop-off: the package arcs
/// over to the customer, hearts float up, and the customer goes in a puff of ghost smoke. Only a show: a stand-in package
/// flies while the order's own is unseen (Order.HideFor), and the order is carried, paid and erased exactly when it was.
/// OrderHandler starts them, which every machine runs, replayed online changes included; a steal or a drop doesn't.
/// Handover.shader does the light, the hearts and the smoke from their age, on the layer a boosting player's purple view
/// draws too. One object keeps a few, made before the first pickup and kept between scenes, like ClashRings
/// </summary>
public class Handovers : MonoBehaviour
{
    /// <summary>
    /// Seconds the package takes to the seat, to the customer, and how long the customer holds it before the smoke. The
    /// golden order's customer is gone 0.75 s after the drop-off (OrderGhost), so the smoke has to be there by then
    /// </summary>
    public const float LIFTS = 0.22f, TOSSES = 0.36f, HOLDS = 0.34f;

    /// <summary>Seconds each lasts, and how much larger the golden order's and the Mother Lode's are</summary>
    public const float PICKUP_LIFE = 0.95f, DROPOFF_LIFE = 1.4f, BIG = 1.5f;

    /// <summary>Shown at once: four players, each picking one up and dropping one off</summary>
    public const int POOL = 8;

    const float LIFT_ARC = 0.5f, TOSS_ARC = 2.2f; // how high it flies over the straight line, in metres
    const float OVER_HEAD = 1.15f, HELD_SIZE = 0.7f;
    const float SHRINKS = 0.12f;
    const float MOST_MOVE = 5f;  // a rider in one frame, in metres: more is a respawn
    const float OVERLAP = 0.04f; // the order's own package is back a frame before its stand-in goes: never neither
    const float UNSEEN = 5f;     // a delivered package, until it's an order again: online, the host's erase can be late

    static readonly int COLOUR = Shader.PropertyToID("_Colour"), AGE = Shader.PropertyToID("_Age"), FOOT = Shader.PropertyToID("_Foot"),
        RIDER = Shader.PropertyToID("_Rider"), SIZE = Shader.PropertyToID("_Size"), CALM = Shader.PropertyToID("_Calm"),
        CATCHES = Shader.PropertyToID("_Catches"), POOFS = Shader.PropertyToID("_Poofs"), FROM = Shader.PropertyToID("_From"),
        TO = Shader.PropertyToID("_To"), ALONG = Shader.PropertyToID("_Along"), SEED = Shader.PropertyToID("_Seed");

    static Handovers instance;

    sealed class Show
    {
        public MeshFilter parcelMesh, lightMesh;
        public MeshRenderer parcel, light;
        public MaterialPropertyBlock block;
        public bool pickup, calm;
        public bool alone;              // the smoke and hearts only, with no package (Poof)
        public Transform target, rider; // the order's own mesh, and the scooter
        public OrderGhost customer;
        public Vector3 from, to, at;    // where the package left, where it's going, and where the light is
        public Quaternion turned;
        public Vector3 size;
        public float age, life;
    }

    readonly Show[] shows = new Show[POOL];
    Mesh rings, poof;
    int next;

    /// <summary>Makes them if they aren't there yet, so the first pickup doesn't hitch</summary>
    public static Handovers Ready()
    {
        if (instance == null)
        {
            GameObject made = new GameObject("Handovers");
            if (Application.isPlaying)
                DontDestroyOnLoad(made);
            instance = made.AddComponent<Handovers>();
            instance.Make();
        }
        return instance;
    }

    /// <summary>A player has just picked this order up</summary>
    /// <param name="from">Where its package was drawn before</param>
    /// <param name="beam">Where its beam stood before</param>
    public static void PickedUp(Order order, OrderHandler player, Vector3 from, Vector3 beam)
    {
        if (order == null || player == null || order.orderMeshObject == null)
            return;
        Show show = Ready().Begin(order, from, beam, true);
        show.rider = player.transform;
        show.at = player.transform.position;
        order.HideFor(LIFTS - OVERLAP);
        Draw(show);
    }

    /// <summary>This order is about to be delivered: its package flies to its customer</summary>
    public static void DroppedOff(Order order)
    {
        if (order == null || order.orderMeshObject == null || order.beacon == null || order.beacon.Customer == null)
            return;
        Show show = Ready().Begin(order, order.orderMeshObject.transform.position, order.beacon.transform.position, false);
        show.customer = order.beacon.Customer;
        show.to = show.at = show.customer.CustomerPos;
        order.HideFor(UNSEEN);
        Draw(show);
    }

    /// <summary>
    /// The drop-off's happy puff of ghost smoke, its star and hearts, alone at a spot with no package (the results reveal:
    /// a ghost leaving the waiting row, and arriving on its step)
    /// </summary>
    public static void Poof(Vector3 at, Color colour)
    {
        Handovers made = Ready();
        Show show = made.shows[made.next];
        made.next = (made.next + 1) % POOL;
        show.pickup = false;
        show.alone = true;
        show.calm = Comfort.ReduceMotion;
        show.target = show.rider = null;
        show.customer = null;
        show.from = show.to = show.at = at;
        show.age = 0f;
        show.life = DROPOFF_LIFE;

        show.lightMesh.sharedMesh = made.poof;
        show.block.SetColor(COLOUR, colour);
        show.block.SetVector(FOOT, at);
        show.block.SetFloat(SIZE, 1f);
        show.block.SetFloat(CALM, show.calm ? 1f : 0f);
        show.block.SetFloat(CATCHES, 0f); // the star and the hearts at once,
        show.block.SetFloat(POOFS, 0f);   // ...and the smoke
        show.block.SetFloat(SEED, Random.value * 10f);
        show.block.SetVector(FROM, new Vector4(at.x, at.y, at.z, 0f));
        show.block.SetVector(TO, at);
        show.block.SetFloat(ALONG, 10f);  // no package, so no trail: it has long caught up
        show.light.gameObject.SetActive(true);
        show.parcel.gameObject.SetActive(false);
        Draw(show);
    }

    Show Begin(Order order, Vector3 from, Vector3 beam, bool pickup)
    {
        Show show = shows[next];
        next = (next + 1) % POOL;
        show.alone = false;

        Transform mesh = order.orderMeshObject.transform;
        MeshFilter shape = mesh.GetComponent<MeshFilter>();
        MeshRenderer look = mesh.GetComponent<MeshRenderer>();
        show.parcelMesh.sharedMesh = shape != null ? shape.sharedMesh : null;
        if (look != null)
            show.parcel.sharedMaterials = look.sharedMaterials;
        show.parcel.gameObject.layer = mesh.gameObject.layer;
        show.pickup = pickup;
        show.calm = Comfort.ReduceMotion;
        show.target = mesh;
        show.rider = null;
        show.customer = null;
        show.from = show.to = from;
        show.turned = mesh.rotation;
        show.size = mesh.lossyScale;
        show.age = 0f;
        show.life = pickup ? PICKUP_LIFE : DROPOFF_LIFE;

        show.lightMesh.sharedMesh = pickup ? rings : poof;
        show.block.SetColor(COLOUR, order.LightColour);
        show.block.SetVector(FOOT, Floor(beam));
        show.block.SetFloat(SIZE, order.IsBig ? BIG : 1f);
        show.block.SetFloat(CALM, show.calm ? 1f : 0f);
        show.block.SetFloat(CATCHES, TOSSES);
        show.block.SetFloat(POOFS, TOSSES + HOLDS);
        show.block.SetFloat(SEED, Random.value * 10f);
        show.light.gameObject.SetActive(true);
        show.parcel.gameObject.SetActive(true);
        return show;
    }

    // After the scooters, the customer and the order's own tweens have moved
    void LateUpdate()
    {
        Step(Time.deltaTime);
    }

    /// <summary>Moves everything showing on by this many seconds</summary>
    internal void Step(float seconds)
    {
        foreach (Show show in shows)
        {
            if (show == null || show.age >= show.life)
                continue;
            show.age += seconds;
            if (show.age >= show.life)
            {
                show.light.gameObject.SetActive(false);
                show.parcel.gameObject.SetActive(false);
                show.target = show.rider = null;
                show.customer = null;
                continue;
            }
            Draw(show);
        }
    }

    static void Draw(Show show)
    {
        if (show.pickup)
            DrawPickup(show);
        else if (!show.alone)
            DrawDropoff(show);
        show.light.transform.position = show.at;
        show.block.SetVector(RIDER, show.at);
        show.block.SetFloat(AGE, show.age);
        show.light.SetPropertyBlock(show.block);
    }

    static void DrawPickup(Show show)
    {
        if (show.rider != null && Vector3.Distance(show.rider.position, show.at) < MOST_MOVE)
            show.at = show.rider.position;

        float along = show.age / LIFTS;
        if (show.target != null)
            show.to = show.target.position;
        along = along < 1f ? 1f - (1f - along) * (1f - along) : along;
        Trail(show, show.to, along, LIFT_ARC);
        bool flying = show.age < LIFTS && show.target != null;
        if (show.parcel.gameObject.activeSelf != flying)
            show.parcel.gameObject.SetActive(flying);
        if (!flying)
            return;
        Place(show, Arc(show.from, show.to, along, LIFT_ARC), along, Quaternion.Slerp(show.turned, show.target.rotation, along), 1f);
    }

    static void DrawDropoff(Show show)
    {
        // The customer can still drift until it stands; it's gone before the smoke is
        if (show.customer != null && show.customer.gameObject.activeInHierarchy && Vector3.Distance(show.customer.CustomerPos, show.at) < MOST_MOVE)
            show.to = show.at = show.customer.CustomerPos;

        Vector3 overHead = show.to + Vector3.up * OVER_HEAD;
        Trail(show, overHead, show.age / TOSSES, TOSS_ARC);
        float held = show.age - TOSSES, gone = Mathf.Clamp01((held - HOLDS) / SHRINKS);
        if (gone >= 1f)
        {
            if (show.parcel.gameObject.activeSelf)
                show.parcel.gameObject.SetActive(false);
            return;
        }
        float along = Mathf.Clamp01(show.age / TOSSES);
        Vector3 spot = Arc(show.from, overHead, along, TOSS_ARC);
        if (held > 0f && !show.calm)
            spot += Vector3.up * 0.25f * Mathf.Abs(Mathf.Sin(held * 14f));
        Place(show, spot, along, show.turned, Mathf.Lerp(1f, HELD_SIZE, along) * (1f - gone));
    }

    // The light the package trails, on its own way: it runs on past the end (more than 1), where the trail catches up
    static void Trail(Show show, Vector3 to, float along, float height)
    {
        show.block.SetVector(FROM, new Vector4(show.from.x, show.from.y, show.from.z, height));
        show.block.SetVector(TO, to);
        show.block.SetFloat(ALONG, along);
    }

    // One whole tumble on the way, so it lands the way up it left (Reduce motion: none)
    static void Place(Show show, Vector3 spot, float along, Quaternion turned, float size)
    {
        Vector3 way = Vector3.ProjectOnPlane(show.to - show.from, Vector3.up);
        Vector3 axis = way.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, way.normalized) : Vector3.right;
        show.parcel.transform.SetPositionAndRotation(spot, show.calm ? turned : Quaternion.AngleAxis(360f * along, axis) * turned);
        show.parcel.transform.localScale = show.size * size;
    }

    /// <summary>A way from one spot to another that rises over the straight line by this much in the middle</summary>
    internal static Vector3 Arc(Vector3 from, Vector3 to, float along, float height)
    {
        return Vector3.Lerp(from, to, along) + Vector3.up * (height * Mathf.Sin(Mathf.PI * along));
    }

    static Vector3 Floor(Vector3 spot)
    {
        return Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 30f, 1 << 29, QueryTriggerInteraction.Ignore) ? hit.point : spot;
    }

    void Make()
    {
        Material material = Resources.Load<Material>("Effects/Handover");
        rings = Rings();
        poof = Poof();
        for (int i = 0; i < POOL; i++)
        {
            Show show = new Show { block = new MaterialPropertyBlock() };
            show.light = Part("Handover Light", out show.lightMesh);
            show.light.gameObject.layer = ClashRings.LAYER;
            show.light.sharedMaterial = material;
            show.parcel = Part("Handover Package", out show.parcelMesh);
            shows[i] = show;
        }
    }

    MeshRenderer Part(string partName, out MeshFilter mesh)
    {
        GameObject part = new GameObject(partName);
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
        foreach (Mesh made in new[] { rings, poof })
        {
            if (made == null)
                continue;
            if (Application.isPlaying)
                Destroy(made);
            else
                DestroyImmediate(made);
        }
        if (instance == this)
            instance = null;
    }

    // What Handover.shader calls each part
    const int BEAM = 0, GROUND_RING = 1, RISING_RING = 2, SPARK = 3, STAR = 4, HEART = 5, INK = 6, SMOKE = 7, TRAIL = 8;
    const int TRAILS = 16;

    static Mesh Rings()
    {
        Parts parts = new Parts(3);
        for (int i = TRAILS - 1; i >= 0; i--)
            parts.Quad(TRAIL, i / (float)TRAILS);
        parts.Ring(GROUND_RING, 0);
        parts.Quad(BEAM, 0);
        for (int i = 0; i < 3; i++)
            parts.Ring(RISING_RING, i);
        for (int i = 0; i < 12; i++)
            parts.Quad(SPARK, i);
        return parts.Build("Handover Rings");
    }

    static Mesh Poof()
    {
        const int PUFFS = 14;
        Parts parts = new Parts(11);
        for (int i = TRAILS - 1; i >= 0; i--)
            parts.Quad(TRAIL, i / (float)TRAILS);
        parts.Quad(STAR, 0);
        // The ink round the smoke first, then the smoke over all of it: one outline round the whole puff
        Vector3[] puffs = new Vector3[PUFFS];
        for (int i = 0; i < PUFFS; i++)
            puffs[i] = parts.Any();
        for (int i = 0; i < PUFFS; i++)
            parts.Quad(INK, i / (float)PUFFS, puffs[i]);
        for (int i = 0; i < PUFFS; i++)
            parts.Quad(SMOKE, i / (float)PUFFS, puffs[i]);
        for (int i = 0; i < 5; i++)
            parts.Quad(HEART, i);
        return parts.Build("Handover Poof");
    }

    /// <summary>
    /// Builds a mesh that only numbers its parts, for the shader to place. Position: three random numbers of the part's own.
    /// uv: its corner (-1 to 1; a ring: round it, 0 to 1, and across its band). uv2: what it is, and which one
    /// </summary>
    internal sealed class Parts
    {
        const int SIDES = 40;
        readonly List<Vector3> randoms = new List<Vector3>();
        readonly List<Vector2> corners = new List<Vector2>(), kinds = new List<Vector2>();
        readonly List<int> triangles = new List<int>();
        readonly System.Random random;

        public Parts(int seed) { random = new System.Random(seed); } // the same every time: each show turns them its own way

        public Vector3 Any() { return new Vector3((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble()); }

        public void Quad(int kind, float number) { Quad(kind, number, Any()); }

        public void Quad(int kind, float number, Vector3 own)
        {
            int first = randoms.Count;
            for (int i = 0; i < 4; i++)
                Corner(own, new Vector2(i % 2 * 2 - 1, i / 2 * 2 - 1), kind, number);
            Faces(first);
        }

        public void Ring(int kind, float number)
        {
            int first = randoms.Count;
            for (int i = 0; i <= SIDES; i++)
            {
                Corner(Vector3.zero, new Vector2(i / (float)SIDES, -1f), kind, number);
                Corner(Vector3.zero, new Vector2(i / (float)SIDES, 1f), kind, number);
            }
            for (int i = 0; i < SIDES; i++)
                Faces(first + i * 2);
        }

        void Corner(Vector3 own, Vector2 corner, int kind, float number)
        {
            randoms.Add(own);
            corners.Add(corner);
            kinds.Add(new Vector2(kind, number));
        }

        void Faces(int first)
        {
            foreach (int corner in new[] { 0, 2, 1, 2, 3, 1 })
                triangles.Add(first + corner);
        }

        public Mesh Build(string meshName)
        {
            Mesh made = new Mesh { name = meshName, hideFlags = HideFlags.HideAndDontSave };
            made.SetVertices(randoms);
            made.SetUVs(0, corners);
            made.SetUVs(1, kinds);
            made.SetTriangles(triangles, 0);
            made.bounds = new Bounds(Vector3.zero, Vector3.one * 80f); // the shader places them round the scooter, the beam and the customer
            return made;
        }
    }
}
