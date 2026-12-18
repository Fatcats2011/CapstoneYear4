using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// A ghost waiting its turn to enter the lobby stays hidden as its entrance's first frame (GhostEmotes.Hold), then
    /// plays that very entrance: it isn't seen standing in its place first, then snapping away (playtest, 2026-12-18)
    /// </summary>
    public class EntranceHoldTests
    {
        readonly TestObjects objects = new TestObjects();

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        GhostEmotes NewGhost()
        {
            GameObject model = objects.NewGameObject("Ghost");
            Animator animator = model.AddComponent<Animator>();
            Transform armature = new GameObject("Armature.001").transform;
            armature.SetParent(model.transform);
            Transform torso = new GameObject("Torso").transform;
            torso.SetParent(armature);
            new GameObject("Head").transform.SetParent(torso);
            GhostEmotes emotes = GhostEmotes.On(animator, new System.Random(3));
            Assert.IsNotNull(emotes.Rig);
            return emotes;
        }

        [Test]
        public void Hold_HidesAtOnce_AndStaysHidden_UntilItsEntrancePlays()
        {
            GhostEmotes ghost = NewGhost();
            Assert.IsTrue(ghost.Hold(GhostAction.Materialise));
            Assert.IsTrue(ghost.Holding);
            Assert.AreEqual(1f, ghost.Shown.Fade, 1e-3f, "hidden the moment it's held");
            for (int i = 0; i < 40; i++)
                ghost.Step(0.05f);
            Assert.AreEqual(1f, ghost.Shown.Fade, 1e-3f, "still hidden two seconds on");
            Assert.IsNull(ghost.Playing);

            Assert.IsTrue(ghost.Play(GhostAction.Materialise));
            Assert.IsFalse(ghost.Holding);
            Assert.IsNotNull(ghost.Playing);
            Assert.AreEqual(GhostAction.Materialise, ghost.Playing.Action);
            ghost.Step(0f);
            Assert.AreEqual(1f, ghost.Shown.Fade, 1e-3f, "the entrance starts hidden too: no frame in its place between");
            for (int i = 0; i < 80; i++)
                ghost.Step(0.05f);
            Assert.IsNull(ghost.Playing, "played through");
            Assert.AreEqual(0f, ghost.Shown.Fade, 1e-3f, "and shows");
        }

        [Test]
        public void Hold_PlaysTheVersionItHeld()
        {
            // Several holds in a row: each one's version is the one that plays (not the next in the shuffle)
            GhostEmotes ghost = NewGhost();
            for (int round = 0; round < 6; round++)
            {
                ghost.Hold(GhostAction.Materialise);
                ghost.Step(0.05f);
                GhostPose held = ghost.Shown;
                ghost.Play(GhostAction.Materialise);
                Assert.AreEqual(held.Lift, ghost.Playing.At(0f, 1f).Lift, 1e-3f, "the version held is the one that plays");
                Assert.AreEqual(held.Tall, ghost.Playing.At(0f, 1f).Tall, 1e-3f);
                ghost.Stop();
            }
        }

        [Test]
        public void Unhold_ShowsTheGhostAgain()
        {
            GhostEmotes ghost = NewGhost();
            ghost.Hold(GhostAction.Materialise);
            ghost.Step(0.05f);
            ghost.Unhold();
            ghost.Step(0.05f);
            Assert.IsFalse(ghost.Holding);
            Assert.AreEqual(0f, ghost.Shown.Fade, 1e-3f);
        }

        [Test]
        public void Hold_OnlyForAnEntrance()
        {
            GhostEmotes ghost = NewGhost();
            Assert.IsFalse(ghost.Hold(GhostAction.Victory));
            Assert.IsFalse(ghost.Holding);
        }

        [Test]
        public void AnotherMove_EndsTheHold()
        {
            GhostEmotes ghost = NewGhost();
            ghost.Hold(GhostAction.Materialise);
            ghost.Play(GhostMoves.For(GhostAction.Victory)[0], 1f);
            Assert.IsFalse(ghost.Holding);
        }
    }
}
