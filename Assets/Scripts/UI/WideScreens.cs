using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Screens that aren't 16:9. The menus and HUDs are laid out for 1920 x 1080, so a canvas scales to whichever side of its
/// view is tight: to the height in a wider view (an ultrawide, or half the screen in two-player split-screen), to the width
/// in a narrower one (a 16:10 laptop, the Steam Deck, 4:3). Otherwise what's near the other two edges falls off. Each canvas
/// goes by its own view. A 16:9 view has the canvas's own setting. Made at launch; looks again now and then, as canvases
/// come with scenes and players and the window changes
/// </summary>
public class WideScreens : MonoBehaviour
{
    const float SIXTEEN_NINE = 16f / 9f;
    const float LOOK_EVERY = 1f; // seconds, unscaled

    // The canvases fitted now, and the setting each had
    static readonly Dictionary<CanvasScaler, float> authored = new Dictionary<CanvasScaler, float>();
    static readonly List<CanvasScaler> gone = new List<CanvasScaler>();

    float nextLook;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        GameObject go = new GameObject(nameof(WideScreens));
        DontDestroyOnLoad(go);
        go.AddComponent<WideScreens>();
    }

    /// <summary>Whether a view this size fits its canvases to the height</summary>
    internal static bool FitsHeight(float width, float height)
    {
        return height > 0f && width / height > SIXTEEN_NINE + 0.01f;
    }

    /// <summary>Whether a view this size fits its canvases to the width</summary>
    internal static bool FitsWidth(float width, float height)
    {
        return height > 0f && width / height < SIXTEEN_NINE - 0.01f;
    }

    // Two players' views are twice as wide as the screen's own shape, whatever that is
    static bool MayNeedFitting()
    {
        return authored.Count > 0 || FitsHeight(Screen.width, Screen.height) || FitsWidth(Screen.width, Screen.height)
            || (PlayerInstantiate.Instance != null && PlayerInstantiate.Instance.Roster.LocalCount == 2);
    }

    void Update()
    {
        if (Time.unscaledTime < nextLook)
            return;
        nextLook = Time.unscaledTime + LOOK_EVERY;
        if (MayNeedFitting())
            FitAll();
    }

    // The size of what a canvas draws into: its camera's part of the screen, or the whole screen. Worked out, not read from
    // the canvas or camera: those keep their last size while off, so the pause menu opened in the shape it had before
    static Vector2 ViewOf(Canvas canvas)
    {
        Vector2 screen = new Vector2(Screen.width, Screen.height);
        Camera eye = canvas != null && canvas.renderMode == RenderMode.ScreenSpaceCamera ? canvas.worldCamera : null;
        if (eye == null)
            return screen;
        if (eye.targetTexture != null)
            screen = new Vector2(eye.targetTexture.width, eye.targetTexture.height);
        return Vector2.Scale(eye.rect.size, screen);
    }

    /// <summary>Every scaled canvas up now: fitted to its view's tight side, or back to its own setting at 16:9</summary>
    internal static void FitAll()
    {
        gone.Clear();
        foreach (CanvasScaler scaler in authored.Keys)
            if (scaler == null)
                gone.Add(scaler);
        foreach (CanvasScaler scaler in gone)
            authored.Remove(scaler);

        foreach (CanvasScaler scaler in FindObjectsOfType<CanvasScaler>(true))
        {
            if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize)
                continue;
            Canvas canvas = scaler.GetComponent<Canvas>();
            Vector2 view = ViewOf(canvas);
            bool tall = FitsWidth(view.x, view.y);
            if (tall || FitsHeight(view.x, view.y))
            {
                if (!authored.ContainsKey(scaler))
                    authored[scaler] = scaler.matchWidthOrHeight;
                scaler.matchWidthOrHeight = tall ? 0f : 1f;
            }
            else if (authored.TryGetValue(scaler, out float own))
            {
                scaler.matchWidthOrHeight = own;
                authored.Remove(scaler);
            }
        }
    }
}
