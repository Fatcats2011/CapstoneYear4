using DG.Tweening;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.VFX;

/// <summary>
/// This class is for the order items in the game. It has simple methods for adding and dropping off orders, and contains the enum for the values of the orders.
/// </summary>
public class Order : MonoBehaviour
{
    [SerializeField] internal Constants.OrderValue value;
    public Constants.OrderValue Value { get { return value; } }

    // How many times this order has been stolen since it last spawned (every machine counts the steals it replays), and
    // what it is worth now: its price doubled for each (StealValueRules)
    private int steals;
    public int Steals { get { return steals; } }
    public int Worth { get { return isLode ? GoldRushRules.LODE_WORTH : StealValueRules.Worth(value, steals); } }

    // Gold Rush's Mother Lode: this order, for as long as it's out, looks and pays as one (MotherLode)
    private bool isLode;
    public bool IsLode { get { return isLode; } }
    /// <summary>The Mother Lode out now, if any. Every machine that replays its spawn knows</summary>
    internal static Order CurrentLode { get; private set; }

    /// <summary>The tier this order looks like: the Mother Lode looks golden, whatever pool it came from</summary>
    internal Constants.OrderValue Look { get { return isLode ? Constants.OrderValue.Golden : value; } }

    /// <summary>The seats already paid for stealing this order (StealValueRules.Pay): only the host's scores use it</summary>
    internal readonly HashSet<int> PaidThieves = new HashSet<int>();

    /// <summary>This order was stolen: it is worth more. Every machine that replays the steal calls this</summary>
    internal void CountSteal()
    {
        steals++;
        ApplyStealLook();
    }

    /// <summary>The order starts afresh (it spawns, or goes back to the pool): no steals, nobody paid for it</summary>
    internal void ResetSteals()
    {
        steals = 0;
        PaidThieves.Clear();
        ApplyStealLook();
    }

    /// <summary>The order's package icon, as the compass shows it (the scoreboard shows what each player holds)</summary>
    internal Sprite Icon
    {
        get { return possiblePackageTypes != null && possiblePackageTypes.Length > PackageType() ? possiblePackageTypes[PackageType()] : null; }
    }

    /// <summary>Whether it's been stolen, so it's worth more than its price (the golden order never is: it doesn't double)</summary>
    internal bool WorthMoreForSteals { get { return steals > 0 && value != Constants.OrderValue.Golden && !isLode; } }

    // The index of this order's tier in the per-tier tables (meshes, materials, scales, glows): Easy 0 to Golden 3
    private int PackageType()
    {
        switch (Look)
        {
            case Constants.OrderValue.Medium: return 1;
            case Constants.OrderValue.Hard: return 2;
            case Constants.OrderValue.Golden: return 3;
            default: return 0;
        }
    }

    // A stolen order looks larger the more it has been stolen (StealValueRules.Swell), so players can see it is worth more.
    // The golden order keeps its size: it doesn't double
    private void ApplyStealLook()
    {
        // An order destroyed with its scene can still be reset by a throw that was in flight: it has no look to change
        if (this == null)
            return;

        // ...and wears a "×2" stamp that doubles with each steal (WorthStamp)
        WorthStamp.Refresh(this, orderMeshObject != null ? orderMeshObject.transform : null);

        // ...and its beacon's price follows what it is worth now (before the early return: the golden order's reads nothing)
        if (beconIndicator != null)
            PriceTag.Refresh(this, beconIndicator);

        if (orderMeshObject == null || value == Constants.OrderValue.Golden)
            return;

        float size = meshScale[PackageType()] * (isLode ? GoldRushRules.LODE_SCALE : StealValueRules.Swell(steals));
        orderMeshObject.transform.localScale = new Vector3(size, size, size);
    }

    // While a stand-in flies in its place (Handovers), its package isn't drawn. Nothing else about the order changes
    private float unseenUntil;
    private bool Unseen { get { return Time.time < unseenUntil; } }

    /// <summary>Doesn't draw the package for this long, or until it's next sent out, picked up or dropped</summary>
    internal void HideFor(float seconds)
    {
        unseenUntil = Time.time + seconds;
        if (meshRenderer != null)
            meshRenderer.enabled = false;
    }

    /// <summary>The colour of its light: the flame under its beam, its tier's</summary>
    internal Color LightColour { get { return beacon != null ? beacon.PackageColour : Color.white; } }

    /// <summary>The golden order and the Mother Lode: worth a bigger show</summary>
    internal bool IsBig { get { return Look == Constants.OrderValue.Golden; } }

    // This order's key, the same on every machine (OrderBook): online, an order change names its order by it
    internal int key;
    public int Key { get { return key; } }

    // The scene this order loaded with
    internal UnityEngine.SceneManagement.Scene homeScene;

    [Tooltip("Order will spawn at runtime. Use this for the tutorial orders.")]
    [SerializeField] private bool isActive = false;
    public bool IsActive { get { return isActive; } set { isActive = value; } }
    private bool stealActive = false;
    public bool StealActive { get { return stealActive; } set { stealActive = value; } }

    [Header("Mesh Information")]
    [Tooltip("Actual mesh of the order for rotation and swapping models.")]
    [SerializeField] internal GameObject orderMeshObject;
    private MeshRenderer meshRenderer;
    private MeshFilter meshFilter;
    [Tooltip("Scale of the mesh based on order difficulty.")]
    [SerializeField] internal float[] meshScale = new float[4];

    [Header("Order Information")]
    [SerializeField] private Transform pickup;
    [SerializeField] private Transform dropoff;
    // Gold Rush: the Mother Lode's pickup and drop-off for this trip, picked from the whole town (LodeRouteRules); none
    // otherwise, and again once it's erased (playtest, 2026-12-11)
    private Transform lodePickup, lodeDropoff;
    public Transform PickupPoint { get { return lodePickup != null ? lodePickup : pickup; } }
    public Transform DropoffPoint { get { return lodeDropoff != null ? lodeDropoff : dropoff; } }
    /// <summary>This order's own pickup and drop-off in the scene, whatever a Mother Lode trip uses</summary>
    internal Transform HomePickup { get { return pickup; } }
    internal Transform HomeDropoff { get { return dropoff; } }
    private Transform lastGrounded;
    public Transform LastGrounded { get { return lastGrounded; } set { lastGrounded = value;} }
    internal OrderHandler playerHolding = null;
    public OrderHandler PlayerHolding { get {  return playerHolding; } }
    private OrderHandler playerDropped; // for cooldown with losing an order
    public OrderHandler PlayerDropped { get {  return playerDropped; } }

    [Tooltip("Arrow that points to the dropoff.")]
    [SerializeField] internal GameObject arrow;

    [Tooltip("Time between a player dropping a package and being able to pick it back up again")]
    [SerializeField] private float pickupCooldown = 3;
    private bool canPickup = true; // if a player can pickup this order
    public bool CanPickup { get { return canPickup; } }

    [Tooltip("Reference to the beacon on this prefab")]
    [SerializeField] internal OrderBeacon beacon;

    [Tooltip("Reference to the compass marker component on this object")]
    public CompassMarker compassMarker;

    [Header("Order Movement When Holding")]
    [Tooltip("The amount of time it takes to rotate the order.")]
    [SerializeField] private float rotationDuration;
    [Tooltip("The amount the order will rotation per duration.")]
    [SerializeField] private Vector3 meshRotation;
    [Tooltip("How long it takes for the order to bob between positions.")]
    [SerializeField] private float bobbingDuration;
    [Tooltip("Bob offset of original order position.")]
    [SerializeField] private Vector3 bobPosition;

    // tweening
    private Tween floatyTween, bobbyTween;

    /// <summary>
    /// The direction arrow over a carried package: ARROW_GAP metres over the top of the package as drawn (its bob, its
    /// swell, the Mother Lode). It rides the package's own bob and adds none (ARROW_BOB 0): the arrow, the package and
    /// the x2 stamp over it used to bob at three different paces (playtest, 2026-12-11), and before that the arrow
    /// drifted into the package (2026-11-25). Hidden while a ghost holds the package in its hands (GhostProps)
    /// </summary>
    internal const float ARROW_GAP = 0.35f, ARROW_BOB = 0f, ARROW_BOB_SECONDS = 2f;
    private Renderer[] arrowRenderers;
    private Quaternion initMeshRotation;
    /// <summary>How the package mesh is turned at rest, for other things drawn like packages (ModeVisuals); before Awake, as the scene has it</summary>
    internal Quaternion MeshRestRotation => meshRenderer != null ? initMeshRotation : orderMeshObject.transform.localRotation;

    [Header("Order Type Information")]
    [SerializeField] Sprite[] possiblePackageTypes;

    [Tooltip("The HDR color options for different tiers of order glow")]
    [SerializeField][ColorUsageAttribute(true, true)]private Color[] glowColors;

    [Tooltip("Ref to glow VFX")]
    [SerializeField] private VisualEffect glow;

    [Tooltip("Materials for different orders")]
    [SerializeField] private Material[] orderMaterials;

    [Tooltip("Different meshes of the package depending on the difficulty")]
    [SerializeField] private Mesh[] orderMesh;

    /// <summary>A tier's package look (Easy 0 to Golden 3), for other things drawn like packages (ModeVisuals)</summary>
    internal Material MaterialOf(int tier) => orderMaterials != null && tier < orderMaterials.Length ? orderMaterials[tier] : null;
    internal Mesh MeshOf(int tier) => orderMesh != null && tier < orderMesh.Length ? orderMesh[tier] : null;
    internal Sprite IconOf(int tier) => possiblePackageTypes != null && tier < possiblePackageTypes.Length ? possiblePackageTypes[tier] : null;

    [Header("Becon Indicator Info")]
    [SerializeField] BeconIndicator beconIndicator;

    private IEnumerator pickupCooldownCoroutine; // IEnumerator reference for pickupCooldown coroutine

    private Vector3 ogMeshPos;
    internal Quaternion ogMeshRot;

    private void Awake()
    {
        meshRenderer = orderMeshObject.GetComponent<MeshRenderer>();
        meshFilter = orderMeshObject.GetComponent<MeshFilter>();
        initMeshRotation = orderMeshObject.transform.localRotation;

        ogMeshPos = orderMeshObject.transform.position;
        ogMeshRot = orderMeshObject.transform.rotation;

        homeScene = gameObject.scene;
        key = OrderBook.KeyOf(this);
        OrderBook.Add(this);
    }

    private void OnDestroy()
    {
        OrderBook.Remove(this);
    }

    /// <summary>
    /// Takes this order off whatever carries it and back into the scene it loaded with, so it goes when that scene does.
    /// Scooters and the order manager outlive scenes (DontDestroyOnLoad), and an order under one would go along with it.
    /// If that scene is gone already, so is the order. Orders that go back to the pool or fall off a scooter come here
    /// </summary>
    public void ReturnHome()
    {
        transform.SetParent(null);
        if (homeScene.isLoaded)
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(gameObject, homeScene);
        else
            Destroy(gameObject);
    }

    private void Update()
    {
        meshRenderer.enabled = (isActive || stealActive) && !Unseen;
        glow.enabled = meshRenderer.enabled;

        beacon.gameObject.SetActive(isActive);
        
        if (playerHolding != null)
        {
            this.gameObject.transform.forward = -playerHolding.transform.right;
        }

        Vector3 newDir = DropoffPoint.position - arrow.transform.position;
        newDir = new Vector3(newDir.x, 0, newDir.z);
        arrow.transform.rotation = Tilted(Quaternion.LookRotation(newDir, Vector3.up), carrierView);
    }

    /// <summary>How far the arrow over a carried package leans from flat towards its carrier's camera, in degrees</summary>
    internal const float ARROW_TILT = 42f;
    private Camera carrierView; // the camera here that sees its carrier from behind; null for a CPU driver or another machine's player

    /// <summary>
    /// A flat arrow's turn, leaned towards a camera: lying flat it was seen nearly edge on from behind the scooter, and which
    /// way it pointed was hard to tell on the diagonals (playtest, 2026-12-19). Flat without a camera
    /// </summary>
    internal static Quaternion Tilted(Quaternion flat, Camera view)
    {
        if (view == null)
            return flat;
        Vector3 right = view.transform.right;
        right.y = 0f;
        return right.sqrMagnitude < 0.001f ? flat : Quaternion.AngleAxis(-ARROW_TILT, right) * flat;
    }

    // After the package's tweens (and a ghost's hands) have moved it this frame: the arrow over it. Every machine works
    // this out from the package it draws, so online clients (who replay Pickup) see the same
    private void LateUpdate()
    {
        if (arrow == null || !arrow.activeSelf || meshRenderer == null)
            return;
        if (arrowRenderers == null)
            arrowRenderers = arrow.GetComponentsInChildren<Renderer>(true);

        bool inHands = Unseen || GhostProps.InHands(orderMeshObject.transform);
        foreach (Renderer part in arrowRenderers)
            if (part != null && part.enabled == inHands)
                part.enabled = !inHands;
        if (inHands)
            return;

        arrow.transform.position = ArrowSpot(meshRenderer.bounds, Time.time);
    }

    /// <summary>Where the arrow sits over a package drawn within these bounds (world), at a time: over its middle, above its top</summary>
    internal static Vector3 ArrowSpot(Bounds package, float time)
    {
        float bob = ARROW_BOB * 0.5f * (1f - Mathf.Cos(2f * Mathf.PI * time / ARROW_BOB_SECONDS));
        return new Vector3(package.center.x, package.max.y + ARROW_GAP + bob, package.center.z);
    }


    /// <summary>
    /// This method initializes this order to be ready for pickup. It also initializes the beacon for this order.
    /// </summary>
    /// <param name="lode">It's sent out as Gold Rush's Mother Lode</param>
    /// <param name="lodeFrom">The Mother Lode's pickup this trip (null: its own)</param>
    /// <param name="lodeTo">The Mother Lode's drop-off this trip (null: its own)</param>
    public void InitOrder(bool shouldAdd = true, bool lode = false, Transform lodeFrom = null, Transform lodeTo = null)
    {
        // Online, the host spawns orders: a client shows the host's spawn
        if (!OrderSync.MayChange)
            return;

        lodePickup = lode ? lodeFrom : null;
        lodeDropoff = lode ? lodeTo : null;
        using OrderSync.Scope change = OrderSync.Change(lode ? OrderChange.SpawnLode(key, shouldAdd, PickupPoint.position, DropoffPoint.position)
            : OrderChange.Spawn(key, shouldAdd));

        isLode = lode;
        if (lode)
            CurrentLode = this;
        ResetSteals();
        // Once: a tutorial order is set up twice (its lane, then the cutout's steal), and a second subscription outlived its
        // erase, erasing it again, inactive, when the main game ended
        OrderManager.Instance.OnMainGameFinishes -= EraseWhenSwappingToGold;
        OrderManager.Instance.OnMainGameFinishes += EraseWhenSwappingToGold;

        if (shouldAdd)
            OrderManager.Instance.AddOrder(this);
        
        isActive = true;
        unseenUntil = 0f;
        // A cutout's order leaves its hold (online, a replayed steal too)
        stealActive = false;
        arrow.SetActive(false);
        this.transform.position = PickupPoint.position;

        // Determines the pacakge type value based on the order type
        int packageType = PackageType();

        // set mesh based on package type
        meshRenderer.material = orderMaterials[packageType];
        meshFilter.mesh = orderMesh[packageType];
        float size = meshScale[packageType] * (isLode ? GoldRushRules.LODE_SCALE : 1f);
        orderMeshObject.transform.localScale = new Vector3(size, size, size);

        // beacon and compass marker information
        beacon.InitBeacon(this, packageType);
        compassMarker.icon = possiblePackageTypes[packageType];
        compassMarker.InitalizeCompassUIOnAllPlayers();
        beconIndicator.InitalizeBeconIndicator(Look);
        PriceTag.Refresh(this, beconIndicator);

        // glow up gurl
        glow.SetVector4("GlowColour", glowColors[packageType]);
    }
    
    /// <summary>
    /// Sets mesh position so stealing doesn't make it rise.
    /// </summary>
    /// <param name="inPosition"></param>
    public void SetMeshPosition(Vector3 inPosition)
    {
        this.transform.position = inPosition;
        orderMeshObject.transform.parent = transform;
        orderMeshObject.transform.localPosition = -Vector3.up;
    }

    /// <summary>
    /// This method is called when the order is picked up by a player.
    /// </summary>
    public void Pickup(OrderHandler player)
    {
        playerHolding = player;
        unseenUntil = 0f;

        ResetMesh();
        arrow.SetActive(true);
        carrierView = DropoffPin.ViewOf(player);

        if (value == Constants.OrderValue.Golden)
        {
            playerHolding.HasGoldenOrder = true;
            Hints.Offer(HintKind.HoldGold, OrderSync.SeatOf(playerHolding));
        }
        playerDropped = null;
        beacon.SetDropoff(DropoffPoint);
        beacon.gameObject.SetActive(true);
        compassMarker.SwitchCompassUIForPlayers(true);

        floatyTween.Kill();
        bobbyTween.Kill();

        // start tweening (the arrow follows the package by itself: LateUpdate)
        floatyTween = orderMeshObject.transform.DOLocalRotate(meshRotation, rotationDuration, RotateMode.FastBeyond360)
            .SetLoops(-1, LoopType.Incremental)
            .SetRelative()
            .SetEase(Ease.Linear);
        bobbyTween = orderMeshObject.transform.DOLocalMove(bobPosition, bobbingDuration)
            .SetLoops(-1, LoopType.Yoyo)
            .SetRelative()
            .SetEase(Ease.InOutSine); // eased at the ends: the arrow and x2 stamp ride it, so all three bob as one

        beconIndicator.RemoveBeconIndicator();
    }

    /// <summary>
    /// Similar to pickup but for the cardboard cutout to hold the tutorial order.
    /// </summary>
    public void CardboardHold()
    {
        int packageType = 0;
        switch (value)
        {
            case Constants.OrderValue.Easy:
                packageType = 0;
                break;
            case Constants.OrderValue.Medium:
                packageType = 1;
                break;
            case Constants.OrderValue.Hard:
                packageType = 2;
                break;
            case Constants.OrderValue.Golden:
                packageType = 3;
                break;
        }

        // set mesh based on package type
        meshRenderer.material = orderMaterials[packageType];
        meshFilter.mesh = orderMesh[packageType];
        orderMeshObject.transform.localScale = new Vector3(meshScale[packageType], meshScale[packageType], meshScale[packageType]);
        stealActive = true;

        ResetMesh();

        beacon.gameObject.SetActive(false);

        // start tweening
        floatyTween = orderMeshObject.transform.DORotate(meshRotation, rotationDuration, RotateMode.FastBeyond360)
            .SetLoops(-1, LoopType.Incremental)
            .SetRelative()
            .SetEase(Ease.Linear);
        bobbyTween = orderMeshObject.transform.DOLocalMove(bobPosition, bobbingDuration)
            .SetLoops(-1, LoopType.Yoyo)
            .SetRelative()
            .SetEase(Ease.InOutSine); // eased at the ends: the arrow and x2 stamp ride it, so all three bob as one
    }

    /// <summary>
    /// How high a dropped order can fly before it falls back down
    /// </summary>
    public const float DROP_HEIGHT_MIN = 1f, DROP_HEIGHT_MAX = 10f;

    /// <summary>
    /// A random height for a dropped order to fly up to. Online the host picks it, so every machine shows the same drop
    /// </summary>
    public static float DropHeight()
    {
        return Random.Range(DROP_HEIGHT_MIN, DROP_HEIGHT_MAX);
    }

    /// <summary>
    /// This method "throws" the order in the air and then reinits it once the DOTween is complete. Meant for stealing.
    /// </summary>
    public void Drop(Vector3 newPosition, float height)
    {
        canPickup = false;
        unseenUntil = 0f;
        ResetMesh();

        ReturnHome();
        orderMeshObject.transform.rotation = initMeshRotation;

        arrow.SetActive(false);
        transform.LookAt(Vector3.zero);
        
        beacon.ToggleBeaconMesh(false);

        transform.position = newPosition + height * transform.up;

        transform.DOMoveY(newPosition.y, pickupCooldown)
            .SetEase(Ease.OutBounce).OnComplete(() => ReInitOrder(newPosition));
        StartPickupCooldownCoroutine();


        beconIndicator.InitalizeBeconIndicator(Look);
        PriceTag.Refresh(this, beconIndicator);
    }

    /// <summary>
    /// Ends this order's move now, with what happens at its end: a drop's fall lands, a delivery's throw reaches the
    /// customer. A drop's pickup cooldown ends with its fall: ending later by itself, it would take the order off whoever
    /// has it by then. Online, a client does this before it replays the host's next change to this order
    /// </summary>
    public void FinishMoves()
    {
        DOTween.Complete(transform, true);

        if (pickupCooldownCoroutine != null)
        {
            StopCoroutine(pickupCooldownCoroutine);
            pickupCooldownCoroutine = null;
            canPickup = true;
            playerDropped = null;
        }
    }

    /// <summary>
    /// Resets the properties of the order so it can be picked up again.
    /// </summary>
    /// <param name="newPosition"></param>
    private void ReInitOrder(Vector3 newPosition)
    {
        if (value == Constants.OrderValue.Golden)
        {
            playerHolding.HasGoldenOrder = false;
        }

        playerDropped = playerHolding;
        beacon.ResetPickup();
        RemovePlayerHolding();
    }
    /// <summary>
    /// This method performs the first half of the delivery, basically just hands the order to the customer.
    /// </summary>
    public void DeliverOrder()
    {
        arrow.SetActive(false);
        if (value != Constants.OrderValue.Golden)
        {
            RemovePlayerHolding();
            // Off the scooter: the throw outlives it, so a player who leaves mid-throw doesn't take the order with them
            ReturnHome();
            beacon.ThrowOrder(0.25f); // hard coded value for throwing the order to a customer
        }
        else
        {
            EraseOrder(); // temp fix for dotween handoff bug
        }
    }

    /// <summary>
    /// This method fully erases the order so it's available in the pool.
    /// </summary>
    public void EraseOrder()
    {
        // Online, the host erases orders: a client shows the host's erase (its own delivery throw ends here, and waits)
        if (!OrderSync.MayChange)
            return;

        using OrderSync.Scope change = OrderSync.Change(OrderChange.Erase(key));

        ResetSteals();
        ResetMesh();

        orderMeshObject.transform.rotation = initMeshRotation;

        DOTween.Kill(transform);
        arrow.SetActive(false);
        
        // Removes the ui from all players
        compassMarker.RemoveCompassUIFromAllPlayers();

        beacon.CompassMarker.RemoveCompassUIFromAllPlayers();
        // Erased while carried (its holder left): the beacon is still a drop-off. Put out, it's a pickup again, or the
        // order came back where nobody could ever pick it up (a delivery has put it out already)
        if (!beacon.IsPickup)
            beacon.PutOut();

        OrderManager.Instance.IncrementCounters(value, -1);
        OrderManager.Instance.RemoveOrder(this);
        OrderManager.Instance.OnMainGameFinishes -= EraseWhenSwappingToGold;

        if (value == Constants.OrderValue.Golden)
        {
            if (playerHolding != null)
            {
                playerHolding.AwardGoldenBonus(OrderManager.Instance.FinalOrderValue); // delivering already added the base gold value
                playerHolding.HasGoldenOrder = false;
            }
            if (GameManager.Instance.MainState == GameState.FinalPackage) // gold order was legit delivered
            {
                OrderManager.Instance.GoldOrderDelivered(); // lets the OM know the golden order has been delivered
            }
        }
        
        if (playerHolding != null)
        {
            playerHolding.LoseOrder(this);
        }
        
        isActive = false;
        transform.position = pickup.position;

        if(value != Constants.OrderValue.Golden)
            OrderManager.Instance.ReparentOrder(gameObject);

        beconIndicator.RemoveBeconIndicator();

        isLode = false;
        lodePickup = lodeDropoff = null;
        if (CurrentLode == this)
            CurrentLode = null;
    }

    /// <summary>
    /// This method erases the golden order without it being "delivered": nobody gets its bonus, and the golden round
    /// doesn't end. Used when the game leaves the golden round, and when a player holding it leaves (online)
    /// </summary>
    public void EraseGoldWithoutDelivering()
    {
        // Online, the host erases orders: a client shows the host's erase
        if (!OrderSync.MayChange)
            return;

        using OrderSync.Scope change = OrderSync.Change(OrderChange.EraseGold(key));

        beacon.PutOut(); // not EraseBeacon: erasing the order there delivers it, which ends the golden round
        DOTween.Kill(transform); // a fall still landing stops: its landing would make it a pickup again
        arrow.SetActive(false);
        beconIndicator.RemoveBeconIndicator();
        OrderManager.Instance.FinalOrderValue = (int)Constants.OrderValue.Golden;
        if (value == Constants.OrderValue.Golden)
        {
            if (playerHolding != null)
            {
                playerHolding.HasGoldenOrder = false;
                playerHolding.LoseOrder(this);
                RemovePlayerHolding();
            }
            compassMarker.RemoveCompassUIFromAllPlayers();
            OrderManager.Instance.IncrementCounters(value, -1);
            OrderManager.Instance.RemoveOrder(this);
            isActive = false;
        }
        transform.position = pickup.position;
    }

    /// <summary>
    /// Erases order when the game swaps to the final order sequence. Doesn't erase gold order.
    /// </summary>
    private void EraseWhenSwappingToGold()
    {
        if (value == Constants.OrderValue.Golden)
            return;

        EraseOrder();
    }

    /// <summary>
    /// This method removes the beacon compass marker from the UI of playerHolding then sets playerHolding to null.
    /// </summary>
    public void RemovePlayerHolding()
    {
        ResetMesh();

        if (playerHolding != null)
        {
            // The golden order slows whoever holds it: no longer, once it leaves them (a steal takes it)
            if (value == Constants.OrderValue.Golden)
                playerHolding.HasGoldenOrder = false;

            // Removes the ui from all players
            compassMarker.RemoveCompassUIFromAllPlayers();
            // Another machine's scooter has no compass here
            Compass compass = playerHolding.GetComponent<Compass>();
            if (compass != null)
                compass.RemoveCompassMarker(beacon.CompassMarker);
        }
        playerHolding = null;
    }

    /// <summary>
    /// Resets the DOTween animations for the order.
    /// </summary>
    private void ResetMesh()
    {
        floatyTween.Kill();
        bobbyTween.Kill();

        arrow.transform.localPosition = Vector3.zero;

        orderMeshObject.transform.position = orderMeshObject.transform.position;
        orderMeshObject.transform.rotation = ogMeshRot;//Quaternion.Euler(-90, 0, 180);//ogMesh.localRotation;
    }

    private void StartPickupCooldownCoroutine()
    {
        if(pickupCooldownCoroutine == null)
        {
            pickupCooldownCoroutine = PickupCooldown();
            StartCoroutine(pickupCooldownCoroutine);
        }
    }

    private void StopPickupCountdownCoroutine()
    {
        beacon.ResetPickup();
        if (pickupCooldownCoroutine != null)
        {
            StopCoroutine(pickupCooldownCoroutine);
            pickupCooldownCoroutine = null;
        }
    }

    /// <summary>
    /// Coroutine that runs every time an order is knocked out of a player's possession. Will make the order ungrabbable for a predetermined time.
    /// </summary>
    /// <returns></returns>
    private IEnumerator PickupCooldown()
    {
        canPickup = false;
        yield return new WaitForSeconds(pickupCooldown);
        canPickup = true;
        playerDropped = null;
        StopPickupCountdownCoroutine();
    }
}
