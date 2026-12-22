using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>Where the loading screen's controls picture draws its leaders on the two pad pictures (Xbox-style and PlayStation)</summary>
    public class ControlsAnchorsTests
    {
        // docs/controls.md: Accelerate, Brake, Boost, Drift and Swap Camera go on the face buttons, shoulders, triggers, stick presses or d-pad; the sticks steer and look
        static readonly string[] PATHS =
        {
            "buttonSouth", "buttonEast", "buttonWest", "buttonNorth", "leftShoulder", "rightShoulder", "leftTrigger", "rightTrigger",
            "leftStickPress", "rightStickPress", "dpad/up", "dpad/down", "dpad/left", "dpad/right", "leftStick", "rightStick",
        };

        static readonly ControlsDevice[] PADS = { ControlsDevice.Controller, ControlsDevice.PlayStation };

        [Test]
        public void EveryControlThePictureLabels_HasAPoint_OnBothPads([ValueSource(nameof(PADS))] ControlsDevice pad)
        {
            foreach (string name in PATHS)
                Assert.IsTrue(ControlsAnchors.TryPoint(pad, "<Gamepad>/" + name, out _), pad + " " + name);
        }

        [Test]
        public void Points_AreInsideThePicture([ValueSource(nameof(PADS))] ControlsDevice pad)
        {
            foreach (string name in PATHS)
            {
                Assert.IsTrue(ControlsAnchors.TryPoint(pad, "<Gamepad>/" + name, out Vector2 p), name);
                Assert.IsTrue(p.x > 0f && p.x < 1f && p.y > 0f && p.y < 1f, pad + " " + name + " " + p);
            }
        }

        [Test]
        public void EveryPoint_LiesInsideOneControlShape([ValueSource(nameof(PADS))] ControlsDevice pad)
        {
            // A leader stops at its control's shape: a point outside every shape (or in two) would lead nowhere
            IReadOnlyList<(string name, Vector2 middle, Vector2 half, bool round)> shapes = ControlsAnchors.PadShapes(pad);
            foreach (string name in PATHS)
            {
                ControlsAnchors.TryPoint(pad, "<Gamepad>/" + name, out Vector2 p);
                int inside = 0;
                foreach ((string name, Vector2 middle, Vector2 half, bool round) shape in shapes)
                {
                    Vector2 d = p - shape.middle;
                    bool hit = shape.round
                        ? (d.x * d.x) / (shape.half.x * shape.half.x) + (d.y * d.y) / (shape.half.y * shape.half.y) <= 1f
                        : Mathf.Abs(d.x) <= shape.half.x && Mathf.Abs(d.y) <= shape.half.y;
                    if (hit)
                        inside++;
                }
                Assert.AreEqual(1, inside, pad + " " + name);
            }
        }

        [Test]
        public void TheShapes_DoNotOverlap([ValueSource(nameof(PADS))] ControlsDevice pad)
        {
            IReadOnlyList<(string name, Vector2 middle, Vector2 half, bool round)> shapes = ControlsAnchors.PadShapes(pad);
            for (int i = 0; i < shapes.Count; i++)
                for (int j = i + 1; j < shapes.Count; j++)
                {
                    Rect a = new Rect(shapes[i].middle - shapes[i].half, shapes[i].half * 2f);
                    Rect b = new Rect(shapes[j].middle - shapes[j].half, shapes[j].half * 2f);
                    // round shapes by their circles, else by their boxes
                    bool overlap = shapes[i].round && shapes[j].round
                        ? Vector2.Distance(shapes[i].middle, shapes[j].middle) < shapes[i].half.x + shapes[j].half.x
                        : a.Overlaps(b);
                    Assert.IsFalse(overlap, pad + " " + shapes[i].name + " and " + shapes[j].name);
                }
        }

        [Test]
        public void APathThePictureDoesNotDraw_IsRefused()
        {
            foreach (ControlsDevice pad in PADS)
            {
                Assert.IsFalse(ControlsAnchors.TryPoint(pad, "<Gamepad>/select", out _));
                Assert.IsFalse(ControlsAnchors.TryPoint(pad, null, out _));
                Assert.IsFalse(ControlsAnchors.TryPoint(pad, "", out _));
                Assert.IsFalse(ControlsAnchors.TryPoint(pad, "<Keyboard>/w", out _));
            }
        }

        [Test]
        public void TheKeyboard_HasNoPicture_AndNoPoints()
        {
            Assert.IsNull(ControlsAnchors.Picture(ControlsDevice.Keyboard));
            Assert.AreEqual(0, ControlsAnchors.PadShapes(ControlsDevice.Keyboard).Count);
            Assert.IsFalse(ControlsAnchors.TryPoint(ControlsDevice.Keyboard, "<Keyboard>/w", out _));
            Assert.IsFalse(ControlsAnchors.TryPoint(ControlsDevice.Keyboard, "<Gamepad>/buttonSouth", out _));
        }

        [Test]
        public void TheButtonsOfOnePicture_AreNotOnTopOfEachOther([ValueSource(nameof(PADS))] ControlsDevice pad)
        {
            for (int i = 0; i < PATHS.Length; i++)
                for (int j = i + 1; j < PATHS.Length; j++)
                {
                    string a = PATHS[i], b = PATHS[j];
                    if (a.Replace("Press", "") == b.Replace("Press", "")) // a stick press is its stick
                        continue;
                    ControlsAnchors.TryPoint(pad, "<Gamepad>/" + a, out Vector2 pa);
                    ControlsAnchors.TryPoint(pad, "<Gamepad>/" + b, out Vector2 pb);
                    Assert.Greater((pa - pb).magnitude, 0.03f, pad + " " + a + " and " + b);
                }
        }

        [Test]
        public void ThePlayStationPad_HasItsSticksLowAndLevel_AndItsDpadUpperLeft()
        {
            ControlsAnchors.TryPoint(ControlsDevice.PlayStation, "<Gamepad>/leftStick", out Vector2 left);
            ControlsAnchors.TryPoint(ControlsDevice.PlayStation, "<Gamepad>/rightStick", out Vector2 right);
            ControlsAnchors.TryPoint(ControlsDevice.PlayStation, "<Gamepad>/dpad/up", out Vector2 up);
            ControlsAnchors.TryPoint(ControlsDevice.PlayStation, "<Gamepad>/buttonNorth", out Vector2 north);
            Assert.AreEqual(left.y, right.y, 0.001f);
            Assert.AreEqual(0.5f, (left.x + right.x) * 0.5f, 0.01f);
            Assert.Greater(up.y, left.y);
            Assert.Less(up.x, left.x);
            Assert.Greater(north.y, right.y);
        }

        [Test]
        public void Icon_IsUnderLoadingIcons()
        {
            Assert.AreEqual("Loading/Icons/crown", ControlsAnchors.Icon("crown"));
        }

        [TestCase("crown"), TestCase("package"), TestCase("gold"), TestCase("clock"), TestCase("steal"), TestCase("infected"), TestCase("potato"),
         TestCase("points"), TestCase("speed"), TestCase("gravity"), TestCase("bounce"), TestCase("waves"), TestCase("bots"),
         TestCase("nosteals"), TestCase("nogolden")]
        public void EveryIcon_LoadsAsASprite(string name)
        {
            Assert.IsNotNull(Resources.Load<Sprite>(ControlsAnchors.Icon(name)), name);
        }

        [TestCase(ControlsAnchors.CONTROLLER), TestCase(ControlsAnchors.PLAYSTATION)]
        public void EveryPicture_LoadsAsASprite_AtItsDrawnSize(string path)
        {
            Sprite sprite = Resources.Load<Sprite>(path);
            Assert.IsNotNull(sprite, path);
            // tools/loading-controls-art.py measured the anchors on a 640 x 470 picture
            Assert.AreEqual(640f, sprite.rect.width, path);
            Assert.AreEqual(470f, sprite.rect.height, path);
        }
    }
}
