using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

/// <summary>
/// Developer tool: virtual controllers that join as extra players, so 2-4 player split-screen, controller disconnects
/// and 4-player performance can be tested with one real controller. Driven by HotKeys (DevTools: the editor, or a build launched with -devtools).
/// </summary>
public static class TestPlayers
{
    public const string PAD_NAME = "DoA Test Pad";

    static readonly List<Gamepad> pads = new List<Gamepad>();
    static bool removeOnQuitHooked;

    /// <summary>
    /// Test controllers added so far, oldest first (unplugged ones included)
    /// </summary>
    public static IReadOnlyList<Gamepad> Pads => pads;

    ///<summary>
    /// Plugs in a virtual controller and presses A on it, which joins it as the next player
    ///</summary>
    public static Gamepad Add()
    {
        if (!removeOnQuitHooked)
        {
            // Devices outlive Play Mode in the editor, so test controllers are removed when it ends
            Application.quitting += RemoveAll;
            removeOnQuitHooked = true;
        }

        BindingStore.UseNoneSaved(); // this PC's rebound controls (bindings.cfg) never reach a test player
        Gamepad pad = InputSystem.AddDevice<Gamepad>(PAD_NAME);
        pads.Add(pad);
        PressSouth(pad);
        return pad;
    }

    ///<summary>
    /// How long HoldSouthOnAll keeps A down: past a hold (HoldRule's online CLOCK IN and VOTE START, a cutscene skip)
    ///</summary>
    public const float HOLD_SECONDS = SkipHold.HOLD + 0.2f;

    ///<summary>
    /// Holds A on every plugged-in test controller for HOLD_SECONDS, then lets go: a tap's work, and a held prompt's too.
    /// Run it as a coroutine (HotKeys' F2)
    ///</summary>
    public static IEnumerator HoldSouthOnAll()
    {
        List<Gamepad> held = new List<Gamepad>();
        foreach (Gamepad pad in pads)
        {
            if (!pad.added)
                continue;
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.South));
            held.Add(pad);
        }
        yield return new WaitForSecondsRealtime(HOLD_SECONDS);
        foreach (Gamepad pad in held)
        {
            if (pad.added)
                InputSystem.QueueStateEvent(pad, new GamepadState());
        }
    }

    ///<summary>
    /// Unplugs the newest test controller, or plugs it back in if it's unplugged
    ///</summary>
    public static void ToggleNewest()
    {
        if (pads.Count == 0)
            return;

        Gamepad newest = pads[pads.Count - 1];
        if (newest.added)
            InputSystem.RemoveDevice(newest);
        else
            InputSystem.AddDevice(newest);
    }

    ///<summary>
    /// Unplugs and forgets every test controller
    ///</summary>
    public static void RemoveAll()
    {
        foreach (Gamepad pad in pads)
        {
            if (pad.added)
                InputSystem.RemoveDevice(pad);
        }
        pads.Clear();

        Application.quitting -= RemoveAll;
        removeOnQuitHooked = false;
    }

    ///<summary>
    /// Queues a press and release of A; the next input update sees a full button press
    ///</summary>
    static void PressSouth(Gamepad pad)
    {
        InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.South));
        InputSystem.QueueStateEvent(pad, new GamepadState());
    }
}
