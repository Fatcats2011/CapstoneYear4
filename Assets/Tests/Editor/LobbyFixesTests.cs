using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// The lobby playtest fixes (2026-12-12): turning the scooter, the ultrawide lobby, local play starting fresh
    /// </summary>
    public class LobbyFixesTests
    {
        [Test]
        public void Spin_InsideTheDeadZone_DoesNothing() => Assert.AreEqual(0f, LobbySpin.Degrees(0.1f, 1f));

        [Test]
        public void Spin_FullLean_TurnsTheFullSpeed()
        {
            Assert.AreEqual(LobbySpin.DEGREES_PER_SECOND * 0.5f, LobbySpin.Degrees(1f, 0.5f), 0.001f);
            Assert.AreEqual(-LobbySpin.DEGREES_PER_SECOND * 0.5f, LobbySpin.Degrees(-3f, 0.5f), 0.001f, "summed devices are capped");
        }

        [Test]
        public void Spin_LeftRight_FreeOnlyWhereTheyDoNotScrollTheSliders()
        {
            Assert.IsFalse(LobbySpin.LeftRightFree(false, false, false), "offline the sliders are always there");
            Assert.IsTrue(LobbySpin.LeftRightFree(true, false, false), "online, sliders closed");
            Assert.IsFalse(LobbySpin.LeftRightFree(true, false, true), "online, sliders open");
            Assert.IsFalse(LobbySpin.LeftRightFree(true, true, false), "between sessions");
        }

        [Test]
        public void LobbyWidth_SixteenNine_IsAsAuthored()
        {
            Assert.AreEqual(Vector2.one, LobbyWidth.Spread(new Vector2(1920f, 1080f)));
            Assert.AreEqual(Vector2.one, LobbyWidth.Spread(new Vector2(1500f, 900f)));
        }

        [TestCase(2520f)]
        [TestCase(3840f)]
        public void LobbyWidth_Ultrawide_SpreadsTheQuartersToTheCanvasEdges(float width)
        {
            GameObject root = new GameObject("lobby");
            try
            {
                RectTransform left = Rect(root.transform, "Player 1 Background", -480f, 960f);
                RectTransform right = Rect(root.transform, "Player 2 Background", 480f, 960f);
                RectTransform cam = Rect(root.transform, "Player 2 Cam", 480f, 1920f);
                RectTransform divider = Rect(root.transform, "Dividor X", 0f, 1920f);

                LobbyWidth fit = new LobbyWidth();
                fit.Apply(root.transform, new Vector2(width, 1080f));

                Assert.AreEqual(-width / 2f, left.anchoredPosition.x - left.sizeDelta.x / 2f, 0.01f, "left edge");
                Assert.AreEqual(width / 2f, right.anchoredPosition.x + right.sizeDelta.x / 2f, 0.01f, "right edge");
                Assert.AreEqual(1920f, cam.sizeDelta.x, "the preview keeps its shape");
                Assert.AreEqual(480f * width / 1920f, cam.anchoredPosition.x, 0.01f);
                Assert.AreEqual(width, divider.sizeDelta.x, 0.01f);
                Assert.AreEqual(0f, divider.anchoredPosition.x, 0.01f);

                fit.Apply(root.transform, new Vector2(1920f, 1080f)); // back to 16:9
                Assert.AreEqual(-480f, left.anchoredPosition.x, 0.01f);
                Assert.AreEqual(960f, left.sizeDelta.x, 0.01f);

                // A taller screen (4:3): the backgrounds grow down, the preview and the line across don't
                fit.Apply(root.transform, new Vector2(1920f, 1440f));
                Assert.AreEqual(100f * 1440f / 1080f, left.sizeDelta.y, 0.01f);
                Assert.AreEqual(960f, left.sizeDelta.x, 0.01f);
                Assert.AreEqual(100f, cam.sizeDelta.y);
                Assert.AreEqual(100f, divider.sizeDelta.y);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static RectTransform Rect(Transform parent, string name, float x, float width)
        {
            RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x, 0f);
            rect.sizeDelta = new Vector2(width, 100f);
            return rect;
        }

        [Test]
        public void LocalPlay_StartsFresh_APlayerLeftInSeatTwoMovesDown()
        {
            Assert.IsTrue(CouchSeats.NeedsCompacting(new List<int> { 1 }), "P2 after an online seat 2");
            Assert.IsTrue(CouchSeats.NeedsCompacting(new List<int> { 0, 2 }));
            Assert.IsFalse(CouchSeats.NeedsCompacting(new List<int> { 0 }));
            Assert.IsFalse(CouchSeats.NeedsCompacting(new List<int> { 0, 1, 2 }));
            Assert.IsFalse(CouchSeats.NeedsCompacting(new List<int>()));
        }

        [Test]
        public void Backdrop_RoomUp_HidesAtOnceOutsidePlayMode()
        {
            GameObject board = new GameObject("board");
            GameObject backdrop = new GameObject("backdrop", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            try
            {
                var comp = board.AddComponent<DispatchBoard>();
                typeof(DispatchBoard).GetField("backdrop", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .SetValue(comp, backdrop);
                comp.ShowBackdrop(true);
                Assert.IsFalse(backdrop.activeSelf);
                comp.ShowBackdrop(false);
                Assert.IsTrue(backdrop.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(board);
                Object.DestroyImmediate(backdrop);
            }
        }
    }
}
