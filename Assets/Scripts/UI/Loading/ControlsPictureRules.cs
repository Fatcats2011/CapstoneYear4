using System.Collections.Generic;

/// <summary>The loading screen's controls pictures: an Xbox-style pad (every pad but a PlayStation one), a PlayStation pad, the keyboard</summary>
public enum ControlsDevice { Controller, Keyboard, PlayStation }

/// <summary>Which controls picture the loading screen draws, and whose bindings it shows</summary>
public static class ControlsPictureRules
{
    public const float SWITCH_SECONDS = 8f;
    public const float SWITCH_SECONDS_ONLINE = 4f;

    // The order the pictures take turns in
    static readonly ControlsDevice[] ORDER = { ControlsDevice.Controller, ControlsDevice.PlayStation, ControlsDevice.Keyboard };

    /// <summary>
    /// A player's picture: the keyboard's for the keyboard scheme, else their pad's by the button art the game shows them
    /// (GlyphRules.StyleFor, as their button prompts): PlayStation art the PlayStation pad, any other the Xbox-style one
    /// </summary>
    public static ControlsDevice DeviceOf(string scheme, GlyphStyle style)
    {
        if (IsKeyboard(scheme))
            return ControlsDevice.Keyboard;
        return style == GlyphStyle.PlayStation ? ControlsDevice.PlayStation : ControlsDevice.Controller;
    }

    /// <summary>The pictures for the devices in use on this machine (its local human players'): each once, Xbox-style pad, PlayStation pad, keyboard</summary>
    public static List<ControlsDevice> Devices(IEnumerable<ControlsDevice> used)
    {
        HashSet<ControlsDevice> seen = used != null ? new HashSet<ControlsDevice>(used) : new HashSet<ControlsDevice>();
        List<ControlsDevice> devices = new List<ControlsDevice>();
        foreach (ControlsDevice device in ORDER)
            if (seen.Contains(device))
                devices.Add(device);
        if (devices.Count == 0)
            devices.Add(ControlsDevice.Controller);
        return devices;
    }

    /// <summary>The picture showing after seconds on screen: each picture in turn</summary>
    public static ControlsDevice Showing(List<ControlsDevice> devices, float seconds, bool online)
    {
        if (devices == null || devices.Count == 0)
            return ControlsDevice.Controller;
        if (devices.Count == 1 || seconds < 0f)
            return devices[0];
        float step = online ? SWITCH_SECONDS_ONLINE : SWITCH_SECONDS;
        return devices[(int)(seconds / step) % devices.Count];
    }

    /// <summary>The seat (0-based) whose own bindings a picture shows, or -1 for the default controls</summary>
    public static int OwnBindingsSeat(ControlsDevice device, IReadOnlyList<(int seat, ControlsDevice device)> localPlayers)
    {
        int found = -1, count = 0;
        if (localPlayers != null)
            for (int i = 0; i < localPlayers.Count; i++)
            {
                if (localPlayers[i].device != device)
                    continue;
                found = localPlayers[i].seat;
                count++;
            }
        // One keyboard exists, so its picture is always that player's; a pad picture is one player's only when they are its only player
        return count == 1 ? found : -1;
    }

    static bool IsKeyboard(string scheme)
    {
        return scheme == KeyboardControls.SCHEME;
    }
}
