using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
#if UNITY_EDITOR || UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX || UNITY_WSA
using UnityEngine.InputSystem.Switch;
#endif
using UnityEngine.UI;

/// <summary>
/// Which family of button art a prompt shows
/// </summary>
public enum GlyphStyle
{
    Xbox,
    PlayStation,
    Nintendo,
    Keyboard,
}

/// <summary>
/// Options, GENERAL, BUTTON PROMPTS: Auto follows the device in use; Xbox and PlayStation show that pad art for every pad
/// (a keyboard still shows keys); Keyboard shows keys for every device. Saved as the "prompts" line
/// </summary>
public enum PromptMode
{
    Auto,
    Xbox,
    PlayStation,
    Keyboard,
}

/// <summary>
/// Picks button art by device: DualShock 4 and DualSense show PlayStation buttons, a Switch Pro controller Nintendo
/// ones, a keyboard (or mouse) keys, and anything else Xbox. A style with no art yet falls back to the Xbox sprite, so
/// a prompt looks as it always did until its art exists. Note: with Steam Input on, Steam hands the game a virtual
/// Xbox pad, so every controller shows Xbox buttons.
/// </summary>
public static class GlyphRules
{
    /// <summary>
    /// A face button's name for a written hint line, for the device in use: a pad's ("Y / Triangle"), or the keyboard
    /// key that does the same ("Tab"). face is north, east or south (strings button.face.pad / .key)
    /// </summary>
    public static string HintName(string face, GlyphStyle style)
    {
        return Loc.Get("button." + face + (style == GlyphStyle.Keyboard ? ".key" : ".pad"));
    }

    /// <summary>HintName for the device used last (LastDevice)</summary>
    public static string HintName(string face)
    {
        return HintName(face, StyleFor(LastDevice.Current));
    }

    static PromptMode mode;

    /// <summary>The BUTTON PROMPTS pick: every prompt's art follows it (StyleFor)</summary>
    public static PromptMode Mode
    {
        get => mode;
        set
        {
            if (mode == value)
                return;
            mode = value;
            ModeChanged?.Invoke();
        }
    }

    /// <summary>The pick changed: every prompt on screen shows its art again (ButtonGlyph, the page header)</summary>
    public static event Action ModeChanged;

    /// <summary>The art for a device under the pick made in Options</summary>
    public static GlyphStyle StyleFor(InputDevice device)
    {
        return StyleFor(device, mode);
    }

    /// <summary>
    /// The art for a device under a pick: Auto is the device's own; Keyboard is keys for all; Xbox and PlayStation replace
    /// any pad's art (a keyboard or mouse still shows keys; no device yet is a pad)
    /// </summary>
    public static GlyphStyle StyleFor(InputDevice device, PromptMode pick)
    {
        GlyphStyle own = OwnStyle(device);
        switch (pick)
        {
            case PromptMode.Keyboard:
                return GlyphStyle.Keyboard;
            case PromptMode.Xbox:
                return own == GlyphStyle.Keyboard ? own : GlyphStyle.Xbox;
            case PromptMode.PlayStation:
                return own == GlyphStyle.Keyboard ? own : GlyphStyle.PlayStation;
            default:
                return own;
        }
    }

    static GlyphStyle OwnStyle(InputDevice device)
    {
        switch (device)
        {
            case DualShockGamepad _:
                return GlyphStyle.PlayStation;
#if UNITY_EDITOR || UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX || UNITY_WSA
            // The Input System only ships the Switch Pro layout on these platforms (not Linux)
            case SwitchProControllerHID _:
                return GlyphStyle.Nintendo;
#endif
            case Keyboard _:
            case Mouse _:
                return GlyphStyle.Keyboard;
            default:
                return GlyphStyle.Xbox;
        }
    }

    internal static void ResetMode()
    {
        mode = PromptMode.Auto;
        ModeChanged = null;
    }

    public static Sprite Pick(GlyphStyle style, Sprite xbox, Sprite playStation, Sprite nintendo, Sprite keyboard)
    {
        Sprite chosen = style == GlyphStyle.PlayStation ? playStation
            : style == GlyphStyle.Nintendo ? nintendo
            : style == GlyphStyle.Keyboard ? keyboard
            : xbox;
        return chosen != null ? chosen : xbox;
    }
}

/// <summary>
/// The device shared prompts follow (the title screen, menus): the last one that drove an action, gamepads and
/// keyboard alike
/// </summary>
public static class LastDevice
{
    static bool listening;

    public static InputDevice Current { get; private set; }
    public static event Action<InputDevice> Changed;

    /// <summary>
    /// Starts following action presses (idempotent)
    /// </summary>
    public static void Listen()
    {
        if (listening)
            return;
        listening = true;
        InputSystem.onActionChange += OnActionChange;
    }

    static void OnActionChange(object action, InputActionChange change)
    {
        if (change == InputActionChange.ActionPerformed && action is InputAction performed)
            Use(performed.activeControl?.device);
    }

    /// <summary>
    /// Makes a device the current one (also used by tests)
    /// </summary>
    public static void Use(InputDevice device)
    {
        if (device == null || device == Current)
            return;
        Current = device;
        Changed?.Invoke(device);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Current = null;
        Changed = null;
        GlyphRules.ResetMode();
        if (listening)
            InputSystem.onActionChange -= OnActionChange;
        listening = false;
    }
}

/// <summary>
/// A button prompt's Image that swaps its sprite to match the controller: inside a player's hierarchy (a PlayerInput
/// above it) it follows that player's device, otherwise the last device used. Leave a style's sprite empty until its
/// art exists; the Image keeps the Xbox sprite meanwhile.
/// </summary>
[RequireComponent(typeof(Image))]
public class ButtonGlyph : MonoBehaviour
{
    [Tooltip("The Xbox button (what the Image shows today); also the fallback for a style with no art")]
    [SerializeField] internal Sprite xbox;
    [SerializeField] internal Sprite playStation;
    [SerializeField] internal Sprite nintendo;
    [SerializeField] internal Sprite keyboard;
    [Tooltip("How big the keyboard's key shows next to a pad's button (1 = the same)")]
    [SerializeField] internal float keyboardScale = 1f;

    Image image;
    PlayerInput player;
    PlayerInput followed;   // a player this prompt follows though it isn't in their hierarchy (Follow)

    public GlyphStyle Shown { get; private set; }

    Image Image
    {
        get
        {
            if (image == null)
            {
                image = GetComponent<Image>();
                if (xbox == null)
                    xbox = image.sprite;
            }
            return image;
        }
    }

    void OnEnable()
    {
        player = followed != null ? followed : GetComponentInParent<PlayerInput>();
        if (player != null)
        {
            player.onControlsChanged += OnControlsChanged;
            Show(player.devices.Count > 0 ? player.devices[0] : null);
        }
        else
        {
            LastDevice.Listen();
            LastDevice.Changed += Show;
            Show(LastDevice.Current);
        }
        GlyphRules.ModeChanged += Refresh; // BUTTON PROMPTS changed in Options
    }

    void OnDisable()
    {
        if (player != null)
            player.onControlsChanged -= OnControlsChanged;
        LastDevice.Changed -= Show;
        GlyphRules.ModeChanged -= Refresh;
    }

    /// <summary>
    /// Follows one player's device though the prompt isn't in their hierarchy (a screen overlay over their view: the
    /// spectator's NEXT PLAYER)
    /// </summary>
    internal void Follow(PlayerInput input)
    {
        if (input == null)
            return;
        bool on = isActiveAndEnabled;
        if (on)
            OnDisable();
        followed = input;
        if (on)
            OnEnable();
    }

    /// <summary>Shows the device in use again: its art was just set (ButtonGlyphs)</summary>
    internal void Refresh()
    {
        if (player != null)
            Show(player.devices.Count > 0 ? player.devices[0] : null);
        else
            Show(LastDevice.Current);
    }

    void OnControlsChanged(PlayerInput changed)
    {
        Show(changed.devices.Count > 0 ? changed.devices[0] : null);
    }

    internal void Show(InputDevice device)
    {
        Image shownOn = Image;
        Shown = GlyphRules.StyleFor(device);
        shownOn.sprite = GlyphRules.Pick(Shown, xbox, playStation, nintendo, keyboard);
        float scale = Shown == GlyphStyle.Keyboard ? keyboardScale : 1f;
        if (transform.localScale.x != scale)
            transform.localScale = new Vector3(scale, scale, 1);

        // A prompt laid out by its button's width (a LayoutElement): a wide key pushes the word along, a round button
        // leaves no gap
        LayoutElement size = GetComponent<LayoutElement>();
        if (size != null && size.preferredHeight > 0 && shownOn.sprite != null && shownOn.sprite.rect.height > 0)
            size.preferredWidth = size.preferredHeight * shownOn.sprite.rect.width / shownOn.sprite.rect.height;
    }
}
