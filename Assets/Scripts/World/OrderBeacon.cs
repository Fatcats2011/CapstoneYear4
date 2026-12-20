using DG.Tweening;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.VFX;

/// <summary>
/// This class is for the beacon to indicate where an order is and where it needs to be delivered to
/// </summary>
public class OrderBeacon : MonoBehaviour
{
    internal Order order; // order the beacon is tracking
    private bool isPickup = true;
    public bool IsPickup { get { return isPickup; } }

    private Color color;

    [SerializeField] private CompassMarker compassMarker; // for the dropoff location on the compass marker
    public CompassMarker CompassMarker { get { return compassMarker; } }

    [SerializeField] private OrderGhost customer;

    [Header("Material Information")]
    [SerializeField] internal VisualEffect beaconFX;
    [Tooltip("The last element in the array is for dropoff beacons.")]
    [SerializeField][ColorUsage(true, true)] private Color[] mainColors;
    [Tooltip("The last element in the array is for dropoff beacons.")]
    [SerializeField][ColorUsage(true, true)] private Color[] subColors;
    private Color cachedMain, cachedSub;

    /// <summary>The beam's main colour at a drop-off (the last of mainColors; white with none set)</summary>
    internal Color DropoffMainColor { get { return mainColors != null && mainColors.Length > 0 ? mainColors[mainColors.Length - 1] : Color.white; } }

    /// <summary>The beam's second colour at a drop-off (the last of subColors; white with none set)</summary>
    internal Color DropoffSubColor { get { return subColors != null && subColors.Length > 0 ? subColors[subColors.Length - 1] : Color.white; } }

    /// <summary>The ghost waiting at the drop-off</summary>
    internal OrderGhost Customer { get { return customer; } }

    /// <summary>The flame on the ground under the beam</summary>
    internal MeshRenderer Flame { get { return dissolveRend; } }

    [Header("Flame Logic")]
    [SerializeField] private MeshRenderer dissolveRend;
    [SerializeField] private Color[] flameColors;
    [Tooltip("Height offset for the flame. Employ guess and check strategies to fine tune this number.")]
    [SerializeField] private float flameOffset = 0.06f;

    internal bool canInteract;

    private DropoffPin pin; // over the drop-off, for its carrier

    /// <summary>The pin over the drop-off (null until a player here has carried this package); tests</summary>
    internal DropoffPin Pin { get { return pin; } }

    /// <summary>The colour of this package's tier: its flame's at the pickup (at the drop-off the flame is the drop-off's blue)</summary>
    internal Color PackageColour { get; private set; } = Color.white;

    [SerializeField] private Transform flameChecker;

    /// <summary>
    /// This method initializes the beacon. It sets the order the beacon is tracking, sets the color, and the position.
    /// </summary>
    /// <param name="</param>
    public void InitBeacon(Order inOrder, int orderIndex)
    {
        canInteract = true;
        ToggleBeaconMesh(true);
        order = inOrder;
        this.transform.position = order.transform.position;

        // set the color of the dissolve
        switch(order.Look)
        {
            case Constants.OrderValue.Easy:
                dissolveRend.material.color = flameColors[0];
                beaconFX.SetVector4("MainColor", mainColors[0]);
                beaconFX.SetVector4("SubColor", subColors[0]);
                break;
            case Constants.OrderValue.Medium:
                dissolveRend.material.color = flameColors[1];
                beaconFX.SetVector4("MainColor", mainColors[1]);
                beaconFX.SetVector4("SubColor", subColors[1]);
                break;
            case Constants.OrderValue.Hard:
                dissolveRend.material.color = flameColors[2];
                beaconFX.SetVector4("MainColor", mainColors[2]);
                beaconFX.SetVector4("SubColor", subColors[2]);
                break;
            case Constants.OrderValue.Golden:
                dissolveRend.material.color = flameColors[3];
                beaconFX.SetVector4("MainColor", mainColors[3]);
                beaconFX.SetVector4("SubColor", subColors[3]);
                break;
            default:
                break;
        }

        PackageColour = dissolveRend.material.color;
        HidePin();
        cachedMain = beaconFX.GetVector4("MainColor");
        cachedSub = beaconFX.GetVector4("SubColor");
        beaconFX.gameObject.layer = 28;
        beaconFX.gameObject.SetActive(true);
        CheckFlamePosition();
    }

    /// <summary>
    /// This method changes the pickup beacon to a dropoff beacon.
    /// </summary>
    /// <param name="dropoff">Dropoff location</param>
    public void SetDropoff(Transform dropoff)
    {
        canInteract = true;
        this.transform.position = dropoff.position;
        this.transform.parent = OrderManager.Instance.transform;

        customer.transform.position = dropoff.position;
        customer.transform.parent = this.transform;
        customer.InitCustomer();
        
        isPickup = false;
        beaconFX.SetVector4("MainColor", mainColors[4]);
        beaconFX.SetVector4("SubColor", subColors[4]);
        Color blue = DropoffSubColor;
        dissolveRend.material.color = new Color(blue.r, blue.g, blue.b, 1f);

        compassMarker.RemoveCompassUIFromAllPlayers();

        // The mark shows this package's own icon and its price, so a carrier of two can tell the drop-offs apart
        compassMarker.icon = order.Icon != null ? order.Icon : compassMarker.icon;
        compassMarker.price = OrderFeedbackRules.PriceText(order.Value, order.IsLode, order.Worth);

        // Another machine's scooter has no compass here
        Compass compass = order.PlayerHolding.GetComponent<Compass>();
        if (compass != null)
            compass.AddCompassMarker(compassMarker);
        
        // NOTE: if camera layers change it'll fuck with beacon rendering
        beaconFX.gameObject.layer = order.PlayerHolding.transform.parent.GetComponentInChildren<SphereCollider>().gameObject.layer + 7;
        beaconFX.gameObject.SetActive(true);
        pin = DropoffPin.Show(pin, order.PlayerHolding, order.Icon, dropoff.position, beaconFX.gameObject.layer);

        CheckFlamePosition();
    }

    /// <summary>
    /// This method will set the beacon back to a pickup beacon in the event it is knocked out of the player's possession.
    /// </summary>
    public void ResetPickup()
    {
        OrderManager.Instance.ReparentOrder(order.gameObject);

        compassMarker.RemoveCompassUIFromAllPlayers();
        order.compassMarker.InitalizeCompassUIOnAllPlayers();
        beaconFX.SetVector4("MainColor", cachedMain);
        beaconFX.SetVector4("SubColor", cachedSub);
        dissolveRend.material.color = PackageColour;
        HidePin();

        customer.transform.parent = OrderManager.Instance.transform;
        this.transform.position = order.transform.position;
        this.transform.parent = order.transform;
        ToggleBeaconMesh(true);
        isPickup = true;
        order.RemovePlayerHolding();
        beaconFX.gameObject.layer = 28; // reset to render in phase layer
        beaconFX.gameObject.SetActive(true);

        CheckFlamePosition();
    }

    private void HidePin()
    {
        if (pin != null)
            pin.Hide();
    }

    private void OnDestroy()
    {
        if (pin != null)
            Destroy(pin.gameObject);
    }

    private void CheckFlamePosition()
    {
        dissolveRend.transform.gameObject.SetActive(false);
        dissolveRend.transform.localPosition = new Vector3(0, 1, 0); // hard coded value be careful
        int lm = 1 << 29; // default layer only
        RaycastHit hit;

        if (Physics.Raycast(dissolveRend.transform.position, Vector3.down, out hit, Mathf.Infinity, lm))
        {
            float diff = hit.distance;
            dissolveRend.transform.position -= diff * Vector3.up;
            dissolveRend.transform.localPosition += flameOffset * Vector3.up;
        }

        dissolveRend.transform.gameObject.SetActive(true);
    }

    /// <summary>
    /// Sets the mesh renderer of the beacon to true or false. Used for hiding the beacon during a drop animation.
    /// </summary>
    /// <param name="status">Enabled property of the mesh renderer</param>
    public void ToggleBeaconMesh(bool status)
    {
        canInteract = status;
        dissolveRend.enabled = status;
        beaconFX.enabled = status;
        if (!status)
            HidePin(); // delivered, dropped or stolen
    }

    /// <summary>
    /// This method is the first half of the process to reset the beacon. It "throws" the order to the customer for them to catch.
    /// </summary>
    public void ThrowOrder(float throwTime)
    {
        ToggleBeaconMesh(false);
        gameObject.layer = 0;

        customer.transform.parent = OrderManager.Instance.transform;
        customer.DeliveredOrder();
        order.transform.DOMove(customer.CustomerPos, throwTime).OnComplete(() => { EraseBeacon(); });
    }

    /// <summary>
    /// This method is the second half of the process to reset the beacon. It is called when the customer "catches" the order.
    /// </summary>
    public void EraseBeacon()
    {
        PutOut();

        if (order != null)
        {
            order.EraseOrder();
        }
    }

    /// <summary>
    /// The beacon goes out, ready to mark a pickup again, and its customer goes home. Its order isn't touched: EraseBeacon
    /// erases it too
    /// </summary>
    public void PutOut()
    {
        gameObject.GetComponent<CompassMarker>().RemoveCompassUIFromAllPlayers();

        customer.transform.parent = OrderManager.Instance.transform; // the beacon moves on without them
        customer.ThankYouComeAgain();
        ToggleBeaconMesh(false);
        gameObject.layer = 0;
        isPickup = true;
    }

    /// <summary>
    /// Will execute whenever something enters the beacon's light.
    /// </summary>
    /// <param name="other"></param>
    internal void OnTriggerStay(Collider other)
    {
        // Online, only the host decides pickups and deliveries
        if (!GameAuthority.IsAuthority)
            return;

        if (!canInteract || !order.CanPickup)
            return;

        OrderHandler orderHandler = BallHandler(other);
        if (orderHandler != null)
        {
            if (isPickup)
            {
                if (orderHandler.CanTakeOrder)
                {
                    canInteract = false;
                    orderHandler.AddOrder(order); // add the order if the beacon is a pickup beacon
                }
            }
            else
            {
                if (order.PlayerHolding == orderHandler)
                {
                    canInteract = false;
                    orderHandler.DeliverOrder(order); // deliver the order if the beacon is a dropoff beacon
                }
            }
        }
    }

    /// <summary>
    /// Whether a collider is a scooter's ball. Every scooter counts, another machine's too: beacons only act on the host
    /// (online), which decides every scooter's pickups and deliveries
    /// </summary>
    public static bool IsPlayersBall(Collider other)
    {
        return IsBall(other);
    }

    // What each collider that has touched a beacon is: a scooter's ball (with its order handler), or not. Its name is
    // read once, not every physics step
    private static readonly Dictionary<Collider, OrderHandler> ballHandlers = new Dictionary<Collider, OrderHandler>();
    private static readonly HashSet<Collider> notBalls = new HashSet<Collider>();

    private static bool IsBall(Collider other)
    {
        if (notBalls.Contains(other))
            return false;
        if (ballHandlers.ContainsKey(other))
            return true;

        // Scenes come and go: don't hold on to the colliders of old ones
        if (notBalls.Count > 256)
            notBalls.Clear();

        if (other.name != "Ball Of Fun")
        {
            notBalls.Add(other);
            return false;
        }

        ballHandlers[other] = null;
        return true;
    }

    /// <summary>
    /// The order handler of the scooter whose ball a collider is, or null when it isn't a scooter's ball
    /// </summary>
    private static OrderHandler BallHandler(Collider other)
    {
        if (!IsBall(other))
            return null;

        ballHandlers.TryGetValue(other, out OrderHandler handler);
        if (handler == null)
        {
            if (ballHandlers.Count > 64)
                ballHandlers.Clear();

            handler = other.transform.parent.GetComponentInChildren<OrderHandler>();
            ballHandlers[other] = handler;
        }

        return handler;
    }
}
