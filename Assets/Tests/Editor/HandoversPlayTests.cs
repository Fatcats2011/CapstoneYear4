using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using static DoA.Tests.TestHelpers;

namespace DoA.Tests
{
    /// <summary>
    /// In a real local match: player one drives through an order's beam and then its drop-off. The package flies to the
    /// seat and to the customer, with one of the two drawn in every frame, and the order is still paid and erased when it
    /// was. A steal shows neither. The second trip is a Mother Lode's, the golden look, with player two boosting behind for its purple view. What each camera sees is saved to
    /// Logs/handovers. No lambda captures a local (see BotDriverPlayTests)
    /// </summary>
    public class HandoversPlayTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        static readonly HouseRules NO_BOTS = new HouseRules(MatchLength.Normal, true, true, false);
        const int W = 960, H = 540;

        class Drive : IDriveInput
        {
            public float Steer => 0f;
            public float Accelerate { get; set; }
            public float Brake => 0f;
            public float CameraX => 0f;
            public float CameraY => 0f;
            public bool LookBehind => false;
#pragma warning disable 67
            public event System.Action<bool> DriftButton;
            public event System.Action<bool> BoostButton;
            public event System.Action<Vector2> EmotePad;
#pragma warning restore 67
            public bool Boosted { get; private set; }
            public void Boost()
            {
                Boosted = true;
                Accelerate = 1f;
                BoostButton?.Invoke(true);
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            HouseRules.Current = HouseRules.Playing = HouseRules.Normal;
            if (Application.isPlaying)
                yield return new ExitPlayMode();
            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            SceneFlow.Current = null;
        }

        [UnityTest]
        public IEnumerator PickingUpAndDroppingOff_AreShown()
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

            OrderHandler hands = OrderSync.HandlerIn(0);
            BallDriving one = hands.GetComponent<BallDriving>();
            deadline = Time.realtimeSinceStartup + 40;
            while (one.Frozen && Time.realtimeSinceStartup < deadline)
                yield return null;
            string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "handovers");
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);

            BallDriving two = OrderSync.HandlerIn(1).GetComponent<BallDriving>();
            PlayerCameraResizer view = one.GetComponentInParent<PlayerCameraResizer>(), rival = two.GetComponentInParent<PlayerCameraResizer>();
            view.referenceCam.targetTexture = new RenderTexture(W, H, 24);
            rival.referenceCam.targetTexture = new RenderTexture(W, H, 24);
            Camera near = Extra(view.referenceCam, 60f);
            string[] rounds = { "pickup", "dropoff", "lodepickup", "lodedropoff" };

            Order order = null;
            deadline = Time.realtimeSinceStartup + 90;
            while (order == null && Time.realtimeSinceStartup < deadline)
            {
                for (float until = Time.time + 2f; Time.time < until;)
                    yield return null;
                order = Roomiest();
            }
            Assert.IsNotNull(order, "an order is out");

            MeshRenderer package = order.orderMeshObject.GetComponent<MeshRenderer>();
            int worth = order.Worth, before = hands.Score;
            for (int round = 0; round < rounds.Length; round++)
            {
                bool pickup = round % 2 == 0, lode = round > 1;
                if (round == 2)
                {
                    order.InitOrder(false, true);
                    Assert.IsTrue(order.IsLode, "the same order, sent out as a Mother Lode");
                    worth = order.Worth;
                    before = hands.Score;
                }
                Drive drive = new Drive();
                one.DriveInput = drive;
                Drive chase = new Drive();
                two.DriveInput = chase;
                Vector3 spot = pickup ? order.PickupPoint.position : order.DropoffPoint.position;
                Room(spot, out Vector3 way);
                Vector3 side = Vector3.Cross(Vector3.up, way);
                if (Physics.Raycast(spot + Vector3.up * 2f, side, 9f, ~0, QueryTriggerInteraction.Ignore))
                    side = -side;
                Put(one, Floor(spot - way * 18f) + Vector3.up, way);
                for (float until = Time.time + (lode ? 8f : 2f); Time.time < until;) // a boost to fill up
                    yield return null;
                near.transform.position = Floor(spot) + side * 7.8f - way * (pickup ? -1f : 1.5f) + Vector3.up * 2.7f;
                near.transform.LookAt(Floor(spot) + Vector3.up * 1.6f + way * (pickup ? 2f : 0.5f));
                Time.captureDeltaTime = 1f / 30f;
                drive.Accelerate = 1f;
                Rigidbody ball = one.Sphere.GetComponent<Rigidbody>();
                if (lode)
                    Put(two, Floor(spot - way * 25f + side * 1.5f) + Vector3.up, way);
                int since = -1, flew = 0, erased = -1;
                for (int frame = 0; frame < 200 && since < 45; frame++)
                {
                    ball.velocity = way * 15f + Vector3.up * Mathf.Min(0f, ball.velocity.y);
                    if (since < 0)
                        ball.position = new Vector3(spot.x, ball.position.y, spot.z) + way * Vector3.Dot(ball.position - spot, way);
                    if (lode)
                    {
                        Rigidbody chaser = two.Sphere.GetComponent<Rigidbody>();
                        chaser.velocity = ball.velocity;
                        chaser.position = ball.position - way * 7f + side * 1.5f;
                        if (!chase.Boosted && Vector3.Distance(Vector3.ProjectOnPlane(spot - ball.position, Vector3.up), Vector3.zero) < 8f)
                            chase.Boost();
                    }
                    yield return null;
                    if (since >= 0 || (pickup ? order.PlayerHolding == hands : hands.Score > before))
                        since++;
                    if (since >= 0)
                    {
                        bool standIn = StandIn() != null;
                        if (standIn)
                            flew++;
                        if (pickup)
                            Assert.IsTrue(standIn || package.enabled, "frame " + since + ": the package is always drawn");
                        else
                            Assert.IsFalse(package.enabled, "frame " + since + ": only the stand-in flies to the customer");
                        if (!pickup && erased < 0 && !order.IsActive)
                            erased = since;
                        view.referenceCam.rect = new Rect(0f, 0f, 1f, 1f);
                        Save(view.referenceCam, Path.Combine(folder, rounds[round] + "_" + since.ToString("000") + "_own.png"));
                        if (lode)
                        {
                            rival.referenceCam.rect = new Rect(0f, 0f, 1f, 1f);
                            Save(rival.referenceCam, Path.Combine(folder, rounds[round] + "_" + since.ToString("000") + "_rival.png"));
                        }
                        Save(near, Path.Combine(folder, rounds[round] + "_" + since.ToString("000") + "_near.png"));
                    }
                }
                Time.captureDeltaTime = 0f;
                Assert.GreaterOrEqual(since, 45, rounds[round] + " happened");
                Assert.That(flew, Is.InRange(5, 30), rounds[round] + ": frames the stand-in flew");
                Assert.IsNull(StandIn(), "and it's gone");
                if (round == 2)
                {
                    // A steal, and the steal back: neither is a pickup
                    OrderHandler thief = OrderSync.HandlerIn(1);
                    thief.TakeOrderFrom(hands, order);
                    Assert.AreSame(thief, order.PlayerHolding, "stolen");
                    Assert.AreEqual(0, Handovers.Ready().GetComponentsInChildren<MeshRenderer>().Length, "a steal shows no pickup");
                    yield return null;
                    Assert.IsTrue(package.enabled, "and never hides the package");
                    hands.TakeOrderFrom(thief, order);
                    Assert.AreSame(hands, order.PlayerHolding, "stolen back");
                    Assert.AreEqual(0, Handovers.Ready().GetComponentsInChildren<MeshRenderer>().Length);
                    before = hands.Score;
                }
                if (!pickup)
                {
                    Assert.AreEqual(before + worth, hands.Score, "paid, at once");
                    Assert.That(erased, Is.InRange(0, 10), "erased after the same quarter of a second");
                }
            }
            view.referenceCam.targetTexture = rival.referenceCam.targetTexture = null;
        }

        static MeshRenderer StandIn()
        {
            return Handovers.Ready().GetComponentsInChildren<MeshRenderer>().FirstOrDefault(IsPackage);
        }

        static bool IsPackage(MeshRenderer part) { return part.name == "Handover Package"; }

        // The order out now with the most open road through both its ends
        static Order Roomiest()
        {
            Order best = null;
            float room = 0f;
            foreach (Order order in Object.FindObjectsOfType<Order>())
            {
                if (!order.IsActive || order.PlayerHolding != null || !order.CanPickup || !order.beacon.canInteract || order.name.Contains("Tutorial"))
                    continue;
                float here = Mathf.Min(Room(order.PickupPoint.position, out _), Room(order.DropoffPoint.position, out _));
                if (here > room)
                {
                    room = here;
                    best = order;
                }
            }
            return best;
        }

        static Vector3 Floor(Vector3 at) { return Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 30f, 1 << 29) ? hit.point : at; }

        static float Room(Vector3 spot, out Vector3 way)
        {
            float most = -1f;
            way = Vector3.forward;
            for (int i = 0; i < 16; i++)
            {
                Vector3 tried = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward, from = Floor(spot) + Vector3.up * 1.6f;
                float back = Physics.SphereCast(from, 0.8f, -tried, out RaycastHit behind, 26f, ~0, QueryTriggerInteraction.Ignore) ? behind.distance : 26f;
                float on = Physics.SphereCast(from, 0.8f, tried, out RaycastHit ahead, 20f, ~0, QueryTriggerInteraction.Ignore) ? ahead.distance : 20f;
                if (Mathf.Min(back - 6f, on) > most)
                {
                    most = Mathf.Min(back - 6f, on);
                    way = tried;
                }
            }
            return most;
        }

        static Camera Extra(Camera like, float fieldOfView)
        {
            Camera made = Object.Instantiate(like.gameObject).GetComponent<Camera>();
            foreach (Behaviour part in made.GetComponents<Behaviour>())
                part.enabled = part is Camera || part is UniversalAdditionalCameraData;
            made.targetTexture = new RenderTexture(W, H, 24);
            made.rect = new Rect(0f, 0f, 1f, 1f);
            made.fieldOfView = fieldOfView;
            return made;
        }

        // What the camera last drew
        static void Save(Camera view, string path)
        {
            RenderTexture.active = view.targetTexture;
            Texture2D picture = new Texture2D(W, H, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            RenderTexture.active = null;
            File.WriteAllBytes(path, picture.EncodeToPNG());
            Object.Destroy(picture);
        }

        static void Put(BallDriving scooter, Vector3 at, Vector3 facing)
        {
            Rigidbody ball = scooter.Sphere.GetComponent<Rigidbody>();
            ball.velocity = Vector3.zero;
            ball.position = at;
            ball.transform.position = at;
            scooter.transform.SetPositionAndRotation(at + Vector3.down * BallDriving.SCOOTER_BELOW_BALL, Quaternion.LookRotation(facing, Vector3.up));
        }
    }
}
