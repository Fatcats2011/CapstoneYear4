using UnityEngine;

/// <summary>
/// A blue map pin with the package's picture, floating over the drop-off of the package a player here carries. Only they
/// see it (it's on their beam's layer), through buildings too: players couldn't tell which beam was their drop-off
/// (playtest, 2026-12-19). It keeps about the same size on screen however far it is, and fades out as they arrive. One
/// per beacon, made the first time it's needed
/// </summary>
public class DropoffPin : MonoBehaviour
{
    const string ART = "Effects/DropoffPin";
    /// <summary>The pin's height, as a share of how far it is (metres a metre), and its least and most (metres)</summary>
    internal const float SIZE_PER_METRE = 0.085f, SMALLEST = 2.2f, BIGGEST = 22f;
    /// <summary>How high over the ground its point floats (metres)</summary>
    const float OVER_GROUND = 4f;
    /// <summary>Gone this near (metres), and there in full this far</summary>
    internal const float GONE_AT = 9f, FULL_AT = 16f;
    const float ICON_HEIGHT = 0.4f;                 // the picture's height in the pin's (it's 1 unit tall)
    static readonly Vector3 ICON_AT = new Vector3(0f, 0.553f, 0f); // the disc's middle, up from the pin's point

    static Material material;

    SpriteRenderer pin, picture;
    Transform view; // the carrier's camera

    /// <summary>Whether it's up (tests)</summary>
    internal bool Showing => gameObject.activeSelf;

    /// <summary>Puts the pin over a drop-off for whoever carries the package, if their view is on this machine</summary>
    internal static DropoffPin Show(DropoffPin kept, OrderHandler carrier, Sprite package, Vector3 ground, int layer)
    {
        Camera eye = ViewOf(carrier);
        if (eye == null)
        {
            if (kept != null)
                kept.Hide();
            return kept;
        }

        DropoffPin shown = kept != null ? kept : Make();
        shown.view = eye.transform;
        shown.transform.position = ground + Vector3.up * OVER_GROUND;
        shown.gameObject.layer = shown.picture.gameObject.layer = layer;
        shown.picture.sprite = package;
        shown.picture.enabled = package != null;
        if (package != null)
            shown.picture.transform.localScale = Vector3.one * (ICON_HEIGHT / Mathf.Max(0.001f, Mathf.Max(package.bounds.size.x, package.bounds.size.y)));
        shown.gameObject.SetActive(true);
        shown.LateUpdate();
        return shown;
    }

    internal void Hide()
    {
        gameObject.SetActive(false);
    }

    /// <summary>The camera a scooter is seen through on this machine: null for a CPU driver or another machine's player</summary>
    internal static Camera ViewOf(OrderHandler carrier)
    {
        if (carrier == null || PlayerInstantiate.Instance == null)
            return null;
        foreach (PlayerSlot slot in PlayerInstantiate.Instance.Roster.LocalPlayers)
        {
            if (slot.IsBot || slot.Player == null || slot.Input == null || !carrier.transform.IsChildOf(slot.Player.transform))
                continue;
            PlayerCameraResizer resizer = slot.Input.GetComponent<PlayerCameraResizer>();
            return resizer != null ? resizer.PlayerReferenceCamera : null;
        }
        return null;
    }

    /// <summary>The pin's height in metres, from this far</summary>
    internal static float SizeAt(float distance)
    {
        return Mathf.Clamp(distance * SIZE_PER_METRE, SMALLEST, BIGGEST);
    }

    /// <summary>How solid it is, from this far: fading out as its carrier arrives</summary>
    internal static float AlphaAt(float distance)
    {
        return Mathf.InverseLerp(GONE_AT, FULL_AT, distance);
    }

    static DropoffPin Make()
    {
        // Out in the world, not under the beacon: a beacon goes to sleep with its order
        DropoffPin made = new GameObject("Drop-off Pin").AddComponent<DropoffPin>();
        made.pin = made.Part(made.transform, 0);
        made.pin.sprite = Resources.Load<Sprite>(ART);
        Transform holder = new GameObject("Package").transform;
        holder.SetParent(made.transform, false);
        holder.localPosition = ICON_AT;
        made.picture = made.Part(holder, 1);
        return made;
    }

    SpriteRenderer Part(Transform on, int order)
    {
        if (material == null)
            material = Resources.Load<Material>(ART);
        SpriteRenderer part = on.gameObject.AddComponent<SpriteRenderer>();
        part.sharedMaterial = material;
        part.sortingOrder = order;
        return part;
    }

    void LateUpdate()
    {
        if (view == null)
        {
            Hide(); // its player left
            return;
        }
        Vector3 away = transform.position - view.position;
        transform.rotation = view.rotation;
        transform.localScale = Vector3.one * SizeAt(away.magnitude);
        Color tint = new Color(1f, 1f, 1f, AlphaAt(new Vector2(away.x, away.z).magnitude));
        pin.color = picture.color = tint;
    }
}
