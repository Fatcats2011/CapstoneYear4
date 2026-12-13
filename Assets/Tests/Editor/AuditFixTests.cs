using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>The whole-game audit's fixes (2026-12-12) that pure rules can show</summary>
    public class AuditFixTests
    {
        [Test]
        public void HintNames_FollowTheDevice()
        {
            Assert.AreEqual(Loc.Get("button.south.key"), GlyphRules.HintName("south", GlyphStyle.Keyboard));
            Assert.AreEqual(Loc.Get("button.south.pad"), GlyphRules.HintName("south", GlyphStyle.Xbox));
            Assert.AreEqual(Loc.Get("button.north.pad"), GlyphRules.HintName("north", GlyphStyle.PlayStation));
            Assert.AreNotEqual(GlyphRules.HintName("north", GlyphStyle.Keyboard), GlyphRules.HintName("north", GlyphStyle.Xbox),
                "a keyboard player isn't told to press Y");
        }

        [Test]
        public void ResultsBack_ReadsLeave_OnAnOnlineGuest()
        {
            Assert.AreEqual("results.backtolobby", ResultsVoteView.BackKey(false, true));
            Assert.AreEqual("results.backtolobby", ResultsVoteView.BackKey(true, true), "the host");
            Assert.AreEqual("dispatch.leave", ResultsVoteView.BackKey(true, false), "a guest's B leaves for the title screen");
        }

        [Test]
        public void CameraEase_IsTheSameAtAnyFrameRate()
        {
            Assert.AreEqual(0.1f, OrbitalCamera.Ease(0.1f, 1f / 60f), 1e-5f, "unchanged at 60 fps");
            float twoFrames = 1f - (1f - 0.1f) * (1f - 0.1f);
            Assert.AreEqual(twoFrames, OrbitalCamera.Ease(0.1f, 1f / 30f), 1e-5f, "one 30 fps frame = two 60 fps frames");
            Assert.AreEqual(1f, OrbitalCamera.Ease(1f, 0.01f));
            Assert.AreEqual(0f, OrbitalCamera.Ease(0.1f, 0f), "a paused frame doesn't move");
        }

        [Test]
        public void CentreBoard_WaitsForTheCountdown()
        {
            Scoreboard.BoardLayout centre = new Scoreboard.BoardLayout { Anchor = new Vector2(0.5f, 0.5f) };
            Scoreboard.BoardLayout side = new Scoreboard.BoardLayout { Anchor = new Vector2(0.125f, 0.25f) };
            Assert.IsTrue(Scoreboard.UnderCountdown(centre, 10f, 10f), "GO! is up");
            Assert.IsFalse(Scoreboard.UnderCountdown(centre, 10f + Scoreboard.GO_CLEAR + 0.05f, 10f));
            Assert.IsFalse(Scoreboard.UnderCountdown(side, 10f, 10f), "a board at the side doesn't wait");
        }

        [Test]
        public void ResultCards_CloseUpBesideTheWinners()
        {
            // As the podium has them: 2nd left of the winner, 3rd right, 4th far off to the right
            float[] xs = { -23f, -360f, 312f, 765f };
            float[] halves = { 160f, 150f, 150f, 150f };
            ResultsAwardsView.Pack(xs, halves, i => true, -948f, 948f);
            Assert.AreEqual(-23f, xs[0], 0.01f, "the winner's card stays");
            Assert.AreEqual(-23f - 160f - ResultsAwardsView.CARD_GAP - 150f, xs[1], 0.01f);
            Assert.AreEqual(xs[2] + 300f + ResultsAwardsView.CARD_GAP, xs[3], 0.01f, "last place right beside 3rd");

            // A row that would run off the right moves back in
            float[] off = { 850f, 400f };
            ResultsAwardsView.Pack(off, new[] { 150f, 150f }, i => true, -948f, 948f);
            Assert.AreEqual(798f, off[0], 0.01f);
            Assert.AreEqual(798f - 322f, off[1], 0.01f);
        }

        [Test]
        public void PlaceEndings_AreLocalized()
        {
            Assert.AreEqual("hud.ordinal.1", NumberHandler.OrdinalKey(1));
            Assert.AreEqual("hud.ordinal.3", NumberHandler.OrdinalKey(3));
            Assert.AreEqual("hud.ordinal.other", NumberHandler.OrdinalKey(4));
            Assert.AreEqual("st", Loc.Get("hud.ordinal.1"));
        }
    }
}
