using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using static DoA.Tests.TestHelpers;

namespace DoA.Tests
{
    /// <summary>
    /// In a real local match: a player boosting into a carrier ahead steals their order, isn't stopped by them, and the two
    /// are solid to each other again afterwards. No lambda captures a local (see BotDriverPlayTests)
    /// </summary>
    public class BoostThroughPlayTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        static readonly HouseRules NO_BOTS = new HouseRules(MatchLength.Normal, true, true, false);

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            HouseRules.Current = HouseRules.Playing = HouseRules.Normal;
            if (Application.isPlaying)
                yield return new ExitPlayMode();
            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            SceneFlow.Current = null;
        }

        // What a ball touched (the ground aside), for a failure's message
        class Touches : MonoBehaviour
        {
            public string Log = "";
            void OnCollisionEnter(Collision collision)
            {
                if (collision.GetContact(0).normal.y < 0.7f)
                    Log += " " + collision.collider.name + " (" + LayerMask.LayerToName(collision.collider.gameObject.layer) + ") under " + collision.collider.transform.root.name + " at " + collision.GetContact(0).point.ToString("0.0") + ";";
            }
        }

        // Full throttle, and a boost button to press
        class Throttle : IDriveInput
        {
            public float Steer => 0f;
            public float Accelerate => 1f;
            public float Brake => 0f;
            public float CameraX => 0f;
            public float CameraY => 0f;
            public bool LookBehind => false;
#pragma warning disable 67
            public event System.Action<bool> DriftButton;
            public event System.Action<bool> BoostButton;
            public event System.Action<Vector2> EmotePad;
#pragma warning restore 67
            public void Boost() => BoostButton?.Invoke(true);
        }

        [UnityTest]
        public IEnumerator BoostingIntoACarrier_StealsAndGoesThrough()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            HouseRules.Current = NO_BOTS;
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 2 && Time.realtimeSinceStartup < deadline)
                yield return null;
            SceneFlow.Current.Rematch();
            deadline = Time.realtimeSinceStartup + 90;
            while (State() != GameState.Begin && State() != GameState.MainLoop && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(State() == GameState.Begin || State() == GameState.MainLoop, "in the match");

            BallDriving thief = OrderSync.HandlerIn(0).GetComponent<BallDriving>();
            OrderHandler carrier = OrderSync.HandlerIn(1);
            BallDriving victim = carrier.GetComponent<BallDriving>();
            deadline = Time.realtimeSinceStartup + 40;
            while ((thief.Frozen || !BotDriverPlayTests.GiveOrder(carrier)) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(carrier.GetBestOrder(), "player 2 carries an order");

            // Driving for a moment first: the match has just let go of the scooters
            for (float until = Time.time + 1f; Time.time < until;)
                yield return null;

            Rigidbody ball = thief.Sphere.GetComponent<Rigidbody>();
            Collider own = thief.Sphere.GetComponent<Collider>(), theirs = victim.Sphere.GetComponent<Collider>();
            Assert.IsFalse(Physics.GetIgnoreCollision(own, theirs), "solid without a boost");

            // Placed dead ahead once the boost is at speed
            Touches touches = thief.Sphere.AddComponent<Touches>();
            string start = "boost from " + ball.position.ToString("0.0");
            Throttle pad = new Throttle();
            thief.DriveInput = pad;
            pad.Boost();
            deadline = Time.realtimeSinceStartup + 3;
            while (ball.velocity.magnitude < 20f && Time.realtimeSinceStartup < deadline)
            {
                yield return new WaitForFixedUpdate();
                start += " " + ball.velocity.magnitude.ToString("0") + (thief.Boosting ? "b" : "-") + (Physics.GetIgnoreLayerCollision(9, thief.Sphere.layer) ? "p" : "w");
            }
            float before = ball.velocity.magnitude;
            Vector3 way = Vector3.ProjectOnPlane(ball.velocity, Vector3.up).normalized;
            Assert.Greater(before, 19f, "up to speed: " + start + " touched:" + touches.Log);
            Assert.IsTrue(thief.Boosting, "still boosting");
            victim.Sphere.GetComponent<Rigidbody>().velocity = Vector3.zero;
            victim.Sphere.GetComponent<Rigidbody>().position = ball.position + way * 8f; // the scooter catches up with its ball before the thief gets there

            string trace = "ball at " + ball.position.ToString("0.0") + " way " + way.ToString("0.00") + ":";
            float slowest = before;
            bool passed = false;
            for (float until = Time.time + 0.7f, step = 0f; Time.time < until;)
            {
                yield return null;
                if (Time.fixedTime == step)
                    continue; // no physics this frame
                step = Time.fixedTime;
                slowest = Mathf.Min(slowest, Vector3.Dot(ball.velocity, way));
                passed |= carrier.GetBestOrder() == null && Physics.GetIgnoreCollision(own, theirs);
                trace += " " + ball.velocity.ToString("0") + (Physics.GetIgnoreCollision(own, theirs) ? "i" : "s") + (thief.Boosting ? "b" : "") + Vector3.Distance(ball.position, theirs.transform.position).ToString("0.0");
            }
            trace += " | " + start;
            Assert.IsTrue(passed, "stole while passing through: " + trace + " touched:" + touches.Log);
            Assert.Greater(slowest, before * 0.8f, "not stopped (from " + before.ToString("0.0") + " to " + slowest.ToString("0.0") + " m/s) " + trace + " touched:" + touches.Log);
            Assert.IsNull(carrier.GetBestOrder(), "and the order is stolen: " + trace + " touched:" + touches.Log);

            // Boost over and well apart
            deadline = Time.realtimeSinceStartup + 10;
            while (thief.Boosting && Time.realtimeSinceStartup < deadline)
                yield return null;
            victim.Sphere.GetComponent<Rigidbody>().position = ball.position + Vector3.up * 6f;
            for (float until = Time.time + 0.1f; Time.time < until;)
                yield return null;
            Assert.IsFalse(Physics.GetIgnoreCollision(own, theirs), "solid again");
        }
    }
}
