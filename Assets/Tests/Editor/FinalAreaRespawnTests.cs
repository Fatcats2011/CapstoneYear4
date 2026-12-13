using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DoA.Tests
{
    /// <summary>
    /// The golden round's first jump (the first ramp in Final Area/Ramps): a player who falls into its gap rises on the
    /// ramp's run-up, facing up the ramp, so driving the way they face makes the jump. Before, they rose 45 degrees off
    /// the ramp, took it on the slant and fell short at the landing's low south end, then rose on the same point again
    /// (playtest, 2026-12-11: "ghosts still get stuck on first jump"). Opens the golden-round scene in the editor, which
    /// takes a while
    /// </summary>
    public class FinalAreaRespawnTests
    {
        const string FINAL_SCENE = "Assets/Scenes/FinalAreaScene.unity";
        const float FACING = 10f;       // degrees a risen player may face off the ramp's line
        const float OFF_LINE = 3f;      // metres a rise point may sit beside the ramp's centre line
        const float RUN_UP_MIN = 15f;   // metres from the lip back to the rise point, at least: room to reach speed
        const float RUN_UP_MAX = 35f;   // and at most
        const float DROP = 10f;         // the furthest a risen player falls onto the ground

        Scene scene;

        [TearDown]
        public void TearDown()
        {
            if (scene.IsValid())
                EditorSceneManager.CloseScene(scene, true);
        }

        T Find<T>() where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                T found = root.GetComponentInChildren<T>(true);
                if (found != null)
                    return found;
            }
            Assert.Fail("no " + typeof(T).Name + " in the golden-round scene");
            return null;
        }

        // The first ramp's solid box: Final Area/Ramps/Ramp/Collider
        BoxCollider FirstRamp()
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "Ramp" && t.parent != null && t.parent.name == "Ramps")
                    {
                        Transform box = t.Find("Collider");
                        Assert.IsNotNull(box, "the first ramp has its Collider");
                        return box.GetComponent<BoxCollider>();
                    }
                }
            }
            Assert.Fail("no first ramp (Final Area/Ramps/Ramp) in the golden-round scene");
            return null;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        [Test]
        public void TheFirstJump_AFallThere_RisesOnItsRunUp_FacingUpTheRamp()
        {
            scene = EditorSceneManager.OpenScene(FINAL_SCENE, OpenSceneMode.Additive);
            Physics.SyncTransforms();
            BoxCollider ramp = FirstRamp();
            RespawnManager respawns = Find<RespawnManager>();

            // The ramp's slab: its long axis rises to the lip, its thin axis is the driving surface's normal
            Transform box = ramp.transform;
            Vector3 along = box.up.y >= 0f ? box.up : -box.up;
            Vector3 normal = box.forward.y >= 0f ? box.forward : -box.forward;
            Vector3 size = Vector3.Scale(ramp.size, box.lossyScale);
            Vector3 centre = box.TransformPoint(ramp.center);
            Vector3 lip = centre + along * (size.y / 2f) + normal * (size.z / 2f);
            Vector3 across = box.right * (size.x / 2f);
            Vector3 uphill = Flat(along).normalized;

            // Where players fall from: off the lip (middle and both ends) and off the ramp on the way up
            Vector3[] fallsFrom = { lip, lip + across * 0.7f, lip - across * 0.7f, lip - along * (size.y / 3f) };
            foreach (Vector3 lastGround in fallsFrom)
            {
                RespawnPoint point = respawns.GetRespawnPoint(lastGround);
                Assert.IsNotNull(point, "a rise point for a fall at " + lastGround);
                string name = point.name + " (for a fall at " + lastGround.ToString("0.0") + ")";

                float facingOff = Vector3.Angle(point.PlayerFacing * Vector3.forward, uphill);
                Assert.Less(facingOff, FACING, name + " faces up the ramp");

                Vector3 fromLip = Flat(point.PlayerSpawn - lip);
                float back = -Vector3.Dot(fromLip, uphill);
                float beside = Vector3.Cross(uphill, fromLip).magnitude;
                Assert.Less(beside, OFF_LINE, name + " is on the ramp's centre line");
                Assert.That(back, Is.InRange(RUN_UP_MIN, RUN_UP_MAX), name + " is on the run-up, metres back from the lip");

                Assert.IsTrue(Physics.Raycast(point.PlayerSpawn, Vector3.down, out RaycastHit ground, DROP, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore),
                    name + " has ground under it");
                foreach (RaycastHit hit in Physics.RaycastAll(point.PlayerSpawn, Vector3.down, ground.distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
                    Assert.AreNotEqual("Water", hit.collider.tag, name + " isn't over water");
                foreach (Vector3 spot in new[] { point.Order1Spawn, point.Order2Spawn })
                    Assert.IsTrue(Physics.Raycast(spot + Vector3.up, Vector3.down, DROP, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore),
                        name + "'s dropped orders land on ground");
            }
        }
    }
}
