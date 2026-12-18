using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Brings the Options screen's car-lift picture to life (2026-12-13). Sits on the picture's Image ("Options Canvas/Selector
/// Ghost Image"); on Awake it hides that Image and stacks the picture's layers in its place, pixel for pixel: the lift and
/// scooter, the yellow ghost and its wrench, the green ghost and its eyes, the stand pieces in front of the ghosts, and the
/// green ghost's arm (it holds the leg from in front). Then it moves them by OptionsLiftRules, on unscaled time so a paused
/// game doesn't stop it. Reduce motion holds everyone still. Without its sprites it leaves the flat picture alone
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class OptionsLiftShow : MonoBehaviour
{
    [SerializeField] internal Sprite liftBack;
    [SerializeField] internal Sprite yellowBody;
    [SerializeField] internal Sprite yellowWrench;
    [SerializeField] internal Sprite greenBody;
    [SerializeField] internal Sprite greenEyes;
    [SerializeField] internal Sprite liftFront;
    [SerializeField] internal Sprite greenArm;

    RectTransform yellowRig, wrenchRig, greenRig, eyesRig, armRig;
    float startedAt;

    /// <summary>Whether the layers are up (the flat picture is hidden)</summary>
    public bool Built { get; private set; }

    void Awake()
    {
        Build();
    }

    void OnEnable()
    {
        startedAt = Time.unscaledTime;
    }

    void Update()
    {
        if (!Built)
            return;
        Apply(Comfort.ReduceMotion ? OptionsLiftRules.Rest : OptionsLiftRules.At(Time.unscaledTime - startedAt));
    }

    /// <summary>Stacks the layers under this object (once); false when a sprite is missing</summary>
    public bool Build()
    {
        if (Built)
            return true;
        if (liftBack == null || yellowBody == null || yellowWrench == null || greenBody == null || greenEyes == null
            || liftFront == null || greenArm == null)
            return false;

        Image flat = GetComponent<Image>();
        Transform root = transform;
        Layer("Lift Back", liftBack, root, flat);
        yellowRig = Rig("Yellow Ghost", root, OptionsLiftRules.WRENCH_PIVOT);
        Layer("Yellow Body", yellowBody, yellowRig, flat);
        wrenchRig = Rig("Wrench", yellowRig, OptionsLiftRules.WRENCH_PIVOT);
        Layer("Yellow Wrench", yellowWrench, wrenchRig, flat);
        greenRig = Rig("Green Ghost", root, OptionsLiftRules.GREEN_PIVOT);
        Layer("Green Body", greenBody, greenRig, flat);
        eyesRig = Rig("Eyes", greenRig, OptionsLiftRules.EYES_PIVOT);
        Layer("Green Eyes", greenEyes, eyesRig, flat);
        Layer("Lift Front", liftFront, root, flat);
        armRig = Rig("Green Arm", root, OptionsLiftRules.GREEN_PIVOT);
        Layer("Green Arm", greenArm, armRig, flat);
        if (flat != null)
            flat.enabled = false;
        Built = true;
        return true;
    }

    /// <summary>Puts every layer at a pose</summary>
    public void Apply(OptionsLiftRules.Pose pose)
    {
        float unit = ((RectTransform)transform).rect.width / OptionsLiftRules.ART_WIDTH;
        yellowRig.anchoredPosition = new Vector2(0f, pose.yellowUp * unit);
        wrenchRig.localRotation = Quaternion.Euler(0f, 0f, pose.wrenchDegrees);
        Vector2 green = new Vector2(pose.greenX * unit, pose.greenUp * unit);
        Quaternion lean = Quaternion.Euler(0f, 0f, pose.greenDegrees);
        greenRig.anchoredPosition = green;
        greenRig.localRotation = lean;
        armRig.anchoredPosition = green;
        armRig.localRotation = lean;
        eyesRig.localScale = new Vector3(1f, pose.eyesOpen, 1f);
    }

    /// <summary>An empty layer group the size of the picture, turning and scaling about an art point</summary>
    static RectTransform Rig(string name, Transform parent, Vector2 pivotPx)
    {
        RectTransform rig = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rig.gameObject.layer = parent.gameObject.layer;
        rig.SetParent(parent, false);
        Stretch(rig);
        rig.pivot = OptionsLiftRules.Pivot(pivotPx);
        rig.anchoredPosition = Vector2.zero;
        return rig;
    }

    static void Layer(string name, Sprite sprite, Transform parent, Image like)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.layer = parent.gameObject.layer;
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Stretch(rect);
        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        if (like != null)
        {
            image.color = like.color;
            image.material = like.material == like.defaultMaterial ? null : like.material;
            image.preserveAspect = like.preserveAspect;
            image.maskable = like.maskable;
        }
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
    }
}
