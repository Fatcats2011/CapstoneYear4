using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where each control sits on the loading screen's two pad pictures, for the leaders the picture draws to them, and the
/// shapes a leader may not cross. The numbers are printed by tools/loading-controls-art.py when it makes the pictures
/// (both 640 x 470): keep the two in step. The keyboard has no picture: its keys are drawn by code
/// </summary>
public static class ControlsAnchors
{
    public const string CONTROLLER = "Loading/Controls_Controller", PLAYSTATION = "Loading/Controls_PlayStation";

    const string GAMEPAD = "<Gamepad>/";

    // Controls_Controller.png: the pad of the old loading painting, cut out. The stick presses are the sticks themselves
    static readonly Dictionary<string, Vector2> XBOX = new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase)
    {
        { "leftStick", new Vector2(0.2484f, 0.6915f) },
        { "rightStick", new Vector2(0.6281f, 0.4883f) },
        { "dpad/up", new Vector2(0.3719f, 0.5447f) },
        { "dpad/down", new Vector2(0.3719f, 0.4000f) },
        { "dpad/left", new Vector2(0.3187f, 0.4723f) },
        { "dpad/right", new Vector2(0.4250f, 0.4723f) },
        { "buttonWest", new Vector2(0.6836f, 0.6883f) },
        { "buttonNorth", new Vector2(0.7500f, 0.7766f) },
        { "buttonEast", new Vector2(0.8164f, 0.6819f) },
        { "buttonSouth", new Vector2(0.7484f, 0.5979f) },
        { "leftTrigger", new Vector2(0.2266f, 0.9319f) },
        { "leftShoulder", new Vector2(0.3078f, 0.9170f) },
        { "rightTrigger", new Vector2(0.7703f, 0.9319f) },
        { "rightShoulder", new Vector2(0.6891f, 0.9170f) },
        { "leftStickPress", new Vector2(0.2484f, 0.6915f) },
        { "rightStickPress", new Vector2(0.6281f, 0.4883f) },
    };

    // Controls_PlayStation.png: its PlayStation twin
    static readonly Dictionary<string, Vector2> PS = new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase)
    {
        { "leftStick", new Vector2(0.3484f, 0.4532f) },
        { "rightStick", new Vector2(0.6484f, 0.4532f) },
        { "dpad/up", new Vector2(0.2172f, 0.7255f) },
        { "dpad/down", new Vector2(0.2172f, 0.5809f) },
        { "dpad/left", new Vector2(0.1641f, 0.6532f) },
        { "dpad/right", new Vector2(0.2703f, 0.6532f) },
        { "buttonNorth", new Vector2(0.7797f, 0.7489f) },
        { "buttonEast", new Vector2(0.8500f, 0.6532f) },
        { "buttonSouth", new Vector2(0.7797f, 0.5574f) },
        { "buttonWest", new Vector2(0.7094f, 0.6532f) },
        { "leftTrigger", new Vector2(0.2359f, 0.8979f) },
        { "leftShoulder", new Vector2(0.2375f, 0.8426f) },
        { "rightTrigger", new Vector2(0.7609f, 0.8979f) },
        { "rightShoulder", new Vector2(0.7594f, 0.8426f) },
        { "leftStickPress", new Vector2(0.3484f, 0.4532f) },
        { "rightStickPress", new Vector2(0.6484f, 0.4532f) },
    };

    // What a leader may not cross: each control's shape, 0..1 of the picture (a round one's middle and radius across and
    // up, or a box's middle and half size). The d-pad is one cross whichever arm is bound
    static readonly (string name, Vector2 middle, Vector2 half, bool round)[] XBOX_SHAPES =
    {
        ("leftStick", new Vector2(0.2484f, 0.6915f), new Vector2(0.0766f, 0.1043f), true),
        ("rightStick", new Vector2(0.6281f, 0.4883f), new Vector2(0.0766f, 0.1043f), true),
        ("dpad", new Vector2(0.3719f, 0.4723f), new Vector2(0.0813f, 0.1106f), true),
        ("buttonWest", new Vector2(0.6836f, 0.6883f), new Vector2(0.0352f, 0.0479f), true),
        ("buttonNorth", new Vector2(0.7500f, 0.7766f), new Vector2(0.0352f, 0.0479f), true),
        ("buttonEast", new Vector2(0.8164f, 0.6819f), new Vector2(0.0352f, 0.0479f), true),
        ("buttonSouth", new Vector2(0.7484f, 0.5979f), new Vector2(0.0352f, 0.0479f), true),
        ("guide", new Vector2(0.4984f, 0.7638f), new Vector2(0.0672f, 0.0915f), true),
        ("leftTrigger", new Vector2(0.2250f, 0.9287f), new Vector2(0.0297f, 0.0372f), false),
        ("leftShoulder", new Vector2(0.3023f, 0.9138f), new Vector2(0.0461f, 0.0160f), false),
        ("rightTrigger", new Vector2(0.7719f, 0.9287f), new Vector2(0.0297f, 0.0372f), false),
        ("rightShoulder", new Vector2(0.6945f, 0.9138f), new Vector2(0.0461f, 0.0160f), false),
    };

    static readonly (string name, Vector2 middle, Vector2 half, bool round)[] PS_SHAPES =
    {
        ("leftStick", new Vector2(0.3484f, 0.4532f), new Vector2(0.0766f, 0.1043f), true),
        ("rightStick", new Vector2(0.6484f, 0.4532f), new Vector2(0.0766f, 0.1043f), true),
        ("dpad", new Vector2(0.2172f, 0.6532f), new Vector2(0.0813f, 0.1106f), true),
        ("guide", new Vector2(0.4984f, 0.4064f), new Vector2(0.0564f, 0.0769f), true),
        ("touchpad", new Vector2(0.4984f, 0.6936f), new Vector2(0.1500f, 0.1043f), false),
        ("share", new Vector2(0.3141f, 0.7660f), new Vector2(0.0109f, 0.0277f), false),
        ("options", new Vector2(0.6828f, 0.7660f), new Vector2(0.0109f, 0.0277f), false),
        ("buttonNorth", new Vector2(0.7797f, 0.7489f), new Vector2(0.0352f, 0.0479f), true),
        ("buttonEast", new Vector2(0.8500f, 0.6532f), new Vector2(0.0352f, 0.0479f), true),
        ("buttonSouth", new Vector2(0.7797f, 0.5574f), new Vector2(0.0352f, 0.0479f), true),
        ("buttonWest", new Vector2(0.7094f, 0.6532f), new Vector2(0.0352f, 0.0479f), true),
        ("leftTrigger", new Vector2(0.2359f, 0.9011f), new Vector2(0.0688f, 0.0287f), false),
        ("leftShoulder", new Vector2(0.2375f, 0.8426f), new Vector2(0.0984f, 0.0234f), false),
        ("rightTrigger", new Vector2(0.7609f, 0.9011f), new Vector2(0.0688f, 0.0287f), false),
        ("rightShoulder", new Vector2(0.7594f, 0.8426f), new Vector2(0.0984f, 0.0234f), false),
    };

    /// <summary>The Resources path of a pad's picture (the keyboard has none: null)</summary>
    public static string Picture(ControlsDevice device)
    {
        return device == ControlsDevice.PlayStation ? PLAYSTATION : device == ControlsDevice.Controller ? CONTROLLER : null;
    }

    /// <summary>A pad picture's controls as shapes a leader may not cross (0..1 of the picture); none for the keyboard</summary>
    public static IReadOnlyList<(string name, Vector2 middle, Vector2 half, bool round)> PadShapes(ControlsDevice device)
    {
        return device == ControlsDevice.PlayStation ? PS_SHAPES
            : device == ControlsDevice.Controller ? XBOX_SHAPES
            : new (string, Vector2, Vector2, bool)[0];
    }

    /// <summary>Where a control sits on its pad picture, 0..1 from the bottom left; false for a path the picture doesn't draw (and every keyboard path)</summary>
    public static bool TryPoint(ControlsDevice device, string controlPath, out Vector2 point)
    {
        point = default;
        if (device == ControlsDevice.Keyboard || string.IsNullOrEmpty(controlPath)
            || !controlPath.StartsWith(GAMEPAD, StringComparison.OrdinalIgnoreCase))
            return false;
        return (device == ControlsDevice.PlayStation ? PS : XBOX).TryGetValue(controlPath.Substring(GAMEPAD.Length), out point);
    }

    /// <summary>The Resources path of a mode or modifier icon</summary>
    public static string Icon(string name)
    {
        return "Loading/Icons/" + name;
    }
}
