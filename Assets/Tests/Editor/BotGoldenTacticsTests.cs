using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace DoA.Tests
{
    /// <summary>
    /// The bots' golden round (BotGoldenTactics): who chases, who goes back to meet the carrier, who goes on ahead, and
    /// the course's two jumps, which must stay where the golden-round scene has them
    /// </summary>
    public class BotGoldenTacticsTests
    {
        const float LANDING = 300f;

        static GoldenRole Role(BotKind kind, bool free, float order, float me, GoldenRole before = GoldenRole.Fetch)
        {
            return BotGoldenTactics.Role(kind, free, order, me, LANDING, before);
        }

        [Test]
        public void FreeAtTheStart_OnlyTheCourierGoesOnAhead()
        {
            Assert.AreEqual(GoldenRole.Fetch, Role(BotKind.Thief, true, 40f, 0f));
            Assert.AreEqual(GoldenRole.Fetch, Role(BotKind.Hunter, true, 40f, 0f));
            Assert.AreEqual(GoldenRole.Post, Role(BotKind.Courier, true, 40f, 0f));
            Assert.AreEqual(GoldenRole.Fetch, Role(BotKind.Courier, true, 500f, 450f), "dropped later on, everyone goes for it");
        }

        [Test]
        public void Carried_BehindChases_FarAheadComesBack_JustAheadHoldsBack()
        {
            foreach (BotKind kind in new[] { BotKind.Thief, BotKind.Hunter, BotKind.Courier })
            {
                Assert.AreEqual(GoldenRole.Chase, Role(kind, false, 600f, 400f));
                Assert.AreEqual(GoldenRole.Meet, Role(kind, false, 600f, 800f));
                Assert.AreEqual(GoldenRole.Ease, Role(kind, false, 600f, 620f));
            }
            Assert.AreEqual(GoldenRole.Post, Role(BotKind.Courier, false, 600f, 700f), "the courier builds its lead first");
            Assert.AreEqual(GoldenRole.Meet, Role(BotKind.Courier, false, 600f, 700f, GoldenRole.Meet), "and once turned back it stays turned");
        }

        [Test]
        public void CarrierBeforeTheFirstJump_IsWaitedForPastIt()
        {
            Assert.AreEqual(GoldenRole.Wait, Role(BotKind.Thief, false, 100f, 400f));
            Assert.AreEqual(GoldenRole.Wait, Role(BotKind.Thief, true, 100f, 400f));
        }

        [Test]
        public void Course_TellsWhoIsAhead()
        {
            BotCourse course = new BotCourse(new List<Vector3> { Vector3.zero, new Vector3(0f, 5f, 100f), new Vector3(100f, 5f, 100f) });
            Assert.AreEqual(200f, course.Length, 0.01f);
            Assert.AreEqual(150f, course.Arc(new Vector3(50f, 0f, 108f)), 0.01f);
            Assert.That(Vector3.Distance(new Vector3(50f, 5f, 100f), course.At(150f)), Is.LessThan(0.01f));
            List<Vector3> rest = new List<Vector3>();
            course.Rest(120f, rest);
            Assert.AreEqual(1, rest.Count);
        }

        [Test]
        public void OnRunUp_LinedUpOnly()
        {
            BotJump jump = BotGoldenTactics.FirstJump;
            Vector3 along = jump.Lip - jump.RunUp;
            Vector3 middle = (jump.Lip + jump.RunUp) / 2f;
            Assert.IsTrue(jump.OnRunUp(middle, along));
            Assert.IsFalse(jump.OnRunUp(middle, -along), "facing back");
            Assert.IsFalse(jump.OnRunUp(middle + Vector3.forward * 14f, along), "beside it");
            Assert.IsFalse(jump.OnRunUp(jump.Landing, along), "past it");
        }

        [Test]
        public void Jumps_AreOnTheScenesRoad_WithAWayOnFromEachLanding()
        {
            Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/FinalAreaScene.unity", OpenSceneMode.Additive);
            try
            {
                Assert.IsTrue(BotDriver.ScooterAgent(out int agent));
                NavMeshQueryFilter filter = new NavMeshQueryFilter { agentTypeID = agent, areaMask = NavMesh.AllAreas };
                foreach (BotJump jump in new[] { BotGoldenTactics.FirstJump, BotGoldenTactics.SecondJump })
                {
                    Assert.IsTrue(NavMesh.SamplePosition(jump.RunUp, out NavMeshHit runUp, 4f, filter), "run-up " + jump.RunUp);
                    Assert.IsTrue(NavMesh.SamplePosition(jump.Landing, out NavMeshHit landing, 4f, filter), "landing " + jump.Landing);
                    Assert.IsTrue(NavMesh.Raycast(runUp.position, landing.position, out NavMeshHit _, filter), "no road straight over");
                }
                foreach (Vector3 post in BotGoldenTactics.Posts)
                    Assert.IsTrue(NavMesh.SamplePosition(post, out NavMeshHit _, 6f, filter), "post " + post);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
