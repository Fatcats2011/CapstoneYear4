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
    /// Bots phase G1, for real: a CPU driver given Player 1's scooter in a local match finds a path on the Scooter NavMesh
    /// to an order, follows it and picks the order up. Enters Play Mode and loads the game scene (a minute or two). No lambda captures a local: after EnterPlayMode
    /// even assigning one throws
    /// </summary>
    public class BotDriverPlayTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        const float LOADING = 90f;
        const float TO_PICK_UP = 90f;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            HouseRules.Playing = HouseRules.Normal;
            if (Application.isPlaying)
                yield return new ExitPlayMode();

            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            SceneFlow.Current = null;
        }

        // How it's driving, for the trace: speed, and what the bot presses
        static string Inputs(BallDriving scooter, BotDriver bot)
        {
            IDriveInput input = bot;
            Rigidbody ball = scooter.Sphere.GetComponent<Rigidbody>();
            Respawn respawn = scooter.respawn;
            return (respawn != null && respawn.IsRespawning ? " RESPAWNING" : "") + " speed " + ball.velocity.magnitude.ToString("0.0") + " steer " + input.Steer.ToString("0.0") + " gas " + input.Accelerate.ToString("0.0") + " brake " + input.Brake.ToString("0.0") + " fps " + (1f / Mathf.Max(Time.smoothDeltaTime, 1e-4f)).ToString("0") + " heading " + scooter.transform.eulerAngles.y.ToString("0");
        }

        // What stands between the scooter and where it's steering, for the trace
        static string Blocker(BallDriving scooter, BotDriver bot)
        {
            Vector3 from = scooter.transform.position + Vector3.up * 0.5f;
            Vector3 to = bot.Aim + Vector3.up * 0.5f;
            if (!Physics.Linecast(from, to, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
                return "";
            return " blocked " + hit.distance.ToString("0.0") + " m by " + hit.collider.name + " (" + LayerMask.LayerToName(hit.collider.gameObject.layer) + ", under " + (hit.collider.transform.parent != null ? hit.collider.transform.parent.name : "-") + ")";
        }

        [UnityTest]
        public IEnumerator ABot_DrivesToAnOrder_AndPicksItUp()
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

            // Into a match the quick way: a rematch skips the loading screen's A and the tutorial
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            SceneFlow.Current.Rematch();
            deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Begin && State() != GameState.MainLoop && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(State() == GameState.Begin || State() == GameState.MainLoop, "in the match");

            BallDriving scooter = PlayerInstantiate.Instance.Roster[0].Player.GetComponentInChildren<BallDriving>();
            BotDriver bot = scooter.gameObject.AddComponent<BotDriver>();
            bot.Drive(scooter);
            OrderHandler handler = OrderSync.HandlerIn(0);
            Vector3 start = scooter.transform.position;

            deadline = Time.realtimeSinceStartup + TO_PICK_UP;
            float travelled = 0f;
            float closest = float.MaxValue;
            Vector3 last = start;
            float nextTrace = 0f;
            string trace = "";
            bool pathed = false;
            while (handler.GetBestOrder() == null && Time.realtimeSinceStartup < deadline)
            {
                if (Time.realtimeSinceStartup > nextTrace)
                {
                    nextTrace = Time.realtimeSinceStartup + 1f;
                    trace += "[" + scooter.transform.position.ToString("0") + (bot.Target != null ? " to " + bot.Target.Value.ToString("0") : "") + " " + bot.PathReport + " state " + State() + Blocker(scooter, bot) + Inputs(scooter, bot) + "] ";
                }
                pathed |= bot.HasPath;
                travelled += Vector3.Distance(last, scooter.transform.position);
                last = scooter.transform.position;
                if (bot.Target != null)
                    closest = Mathf.Min(closest, Vector3.Distance(new Vector3(bot.Target.Value.x, 0, bot.Target.Value.z), new Vector3(last.x, 0, last.z)));
                yield return null;
            }

            string orders = "scooter y " + last.y.ToString("0") + "; orders: ";
            foreach (Order order in OrderManager.Instance.ActiveOrders)
                if (order != null)
                    orders += order.name + " act=" + order.IsActive + " pick=" + order.CanPickup + " y=" + order.transform.position.y.ToString("0") + " live=" + order.gameObject.activeInHierarchy + "; ";
            Debug.Log("[BOT] " + orders);
            Assert.IsNotNull(bot.Target, "it found something to do");
            Assert.IsTrue(pathed, "it found a path on the Scooter NavMesh");
            Assert.Greater(travelled, 10f, "it drove");
            Assert.IsNotNull(handler.GetBestOrder(), "it picked up an order (drove " + travelled.ToString("0") + " m, came within " + closest.ToString("0.0") + " m of its target, target height " + (bot.Target != null ? (bot.Target.Value.y - last.y).ToString("0.0") : "-") + ") " + orders + " TRACE " + trace);
        }

        // A stand-in driver that does nothing but hold the sticks and press drift when told: the spike for bots drifting
        class HeldDrive : IDriveInput
        {
            public float Steer { get; set; }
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
            public void Drift(bool pressed) => DriftButton?.Invoke(pressed);
        }

        [UnityTest]
        public IEnumerator ABot_HoldingDrift_DriftsThroughATurn()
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
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            SceneFlow.Current.Rematch();
            deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Begin && State() != GameState.MainLoop && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(State() == GameState.Begin || State() == GameState.MainLoop, "in the match");

            BallDriving scooter = PlayerInstantiate.Instance.Roster[0].Player.GetComponentInChildren<BallDriving>();
            HeldDrive stick = new HeldDrive { Steer = 1f, Accelerate = 1f };
            scooter.DriveInput = stick;

            // Full right at full throttle until it's moving (the countdown holds it), and a second more
            Rigidbody ball = scooter.Sphere.GetComponent<Rigidbody>();
            deadline = Time.realtimeSinceStartup + 30f;
            while (ball.velocity.magnitude < 8f && Time.realtimeSinceStartup < deadline)
                yield return null;
            float until = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < until)
                yield return null;
            Assert.IsFalse(scooter.Drifting, "not drifting before the button");
            string trace = "state " + State() + " speed at the press " + ball.velocity.magnitude.ToString("0.0") + " grounded " + scooter.Flags.Grounded + " boosting " + scooter.Flags.Boosting + " |";
            stick.Drift(true);
            until = Time.realtimeSinceStartup + 1f;
            bool drifted = false;
            while (Time.realtimeSinceStartup < until && !drifted)
            {
                drifted = scooter.Drifting;
                trace += " " + ball.velocity.magnitude.ToString("0.0") + (scooter.Flags.Grounded ? "g" : "a") + (scooter.Flags.Boosting ? "b" : "");
                yield return null;
            }
            Assert.IsTrue(drifted, "drifting within a second of the button: " + trace);
            stick.Drift(false);
            yield return null;
            yield return null;
            Assert.IsFalse(scooter.Drifting, "not drifting after the button is let go");
        }

        const float WATCH = 1.5f; // a bot chooses afresh every half second: three choices

        // Gives a player a free order to carry; false with none free
        static bool GiveOrder(OrderHandler player)
        {
            if (player.GetBestOrder() != null)
                return true;
            foreach (Order order in OrderManager.Instance.ActiveOrders)
            {
                if (order != null && order.IsActive && order.CanPickup && order.PlayerHolding == null)
                {
                    player.AddOrder(order);
                    return player.GetBestOrder() != null;
                }
            }
            return false;
        }

        // Personalities in a real match (one scene load for all four checks): Player 1 is the bot, Player 2 carries an
        // order. The thief chases the carrier; the courier doesn't; a thief whose victim lets go goes back to orders; with
        // steals off, the thief only collects
        [UnityTest]
        public IEnumerator Personalities_ChaseCarriers_OnlyAsTheirKindAndTheRulesAllow()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            // The first pad joins on the title screen, the second in player select (OnlineSeatTests)
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 2 && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(2, PlayerInstantiate.Instance.PlayerCount, "two players in");
            SceneFlow.Current.Rematch();
            deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Begin && State() != GameState.MainLoop && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(State() == GameState.Begin || State() == GameState.MainLoop, "in the match");
            deadline = Time.realtimeSinceStartup + 10;
            while (OrderManager.Instance.ActiveOrders.Count == 0 && Time.realtimeSinceStartup < deadline)
                yield return null;

            BallDriving scooter = PlayerInstantiate.Instance.Roster[0].Player.GetComponentInChildren<BallDriving>();
            BotDriver bot = scooter.gameObject.AddComponent<BotDriver>();
            bot.Kind = BotKind.Thief;
            bot.Drive(scooter);
            OrderHandler carrier = null;
            foreach (PlayerSlot slot in PlayerInstantiate.Instance.Roster.Players)
                if (slot.Index != 0 && slot.Player != null)
                    carrier = slot.Player.GetComponentInChildren<OrderHandler>(true);
            Assert.IsNotNull(carrier, "a second player in the match (" + PlayerInstantiate.Instance.PlayerCount + " players)");

            // The thief goes after the carrier (once an order is out to take: the first wave may not have spawned yet)
            deadline = Time.realtimeSinceStartup + 30;
            while (!GiveOrder(carrier) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(GiveOrder(carrier), "player 2 carries an order (" + OrderManager.Instance.ActiveOrders.Count + " orders out, state " + State() + ")");
            // Within reach: it doesn't chase someone too far off to catch (BotTactics.FURTHEST_STEAL)
            carrier.GetComponent<BallDriving>().Sphere.GetComponent<Rigidbody>().position = scooter.Sphere.transform.position + scooter.transform.forward * 20f;
            bool chased = false;
            deadline = Time.realtimeSinceStartup + WATCH;
            while (!chased && Time.realtimeSinceStartup < deadline)
            {
                chased = bot.Victim == carrier;
                yield return null;
            }
            Assert.IsTrue(chased, "the thief chases the carrier");

            // The carrier lets go: the thief goes back to orders
            carrier.ReleaseOrders();
            yield return new WaitForSeconds(1f);
            Assert.IsNull(bot.Victim, "nobody to rob");
            bool anyFree = false;
            foreach (Order order in OrderManager.Instance.ActiveOrders)
                anyFree |= order != null && order.IsActive && order.CanPickup && order.PlayerHolding == null;
            if (anyFree)
                Assert.IsNotNull(bot.Target, "it has an order to go for");

            // The courier never chases
            bot.Kind = BotKind.Courier;
            deadline = Time.realtimeSinceStartup + 30;
            while (!GiveOrder(carrier) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(GiveOrder(carrier), "player 2 carries an order again");
            chased = false;
            deadline = Time.realtimeSinceStartup + WATCH;
            while (Time.realtimeSinceStartup < deadline)
            {
                chased |= bot.Victim != null;
                yield return null;
            }
            Assert.IsFalse(chased, "the courier doesn't steal");

            // Steals off: the thief only collects
            HouseRules.Playing = new HouseRules(MatchLength.Normal, false, true);
            bot.Kind = BotKind.Thief;
            deadline = Time.realtimeSinceStartup + 30;
            while (!GiveOrder(carrier) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(GiveOrder(carrier), "player 2 still carries an order");
            chased = false;
            deadline = Time.realtimeSinceStartup + WATCH;
            while (Time.realtimeSinceStartup < deadline)
            {
                chased |= bot.Victim != null;
                yield return null;
            }
            Assert.IsFalse(chased, "no steals in a no-steals match");
        }

        // A rival stopped on the bot's line: it steers round with room (Task 5 of bot driving), and gets past
        [UnityTest]
        public IEnumerator Bots_PassARivalStoppedOnTheLine()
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
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 2 && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.AreEqual(2, PlayerInstantiate.Instance.PlayerCount, "two players in");
            SceneFlow.Current.Rematch();
            deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Begin && State() != GameState.MainLoop && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(State() == GameState.Begin || State() == GameState.MainLoop, "in the match");
            deadline = Time.realtimeSinceStartup + 10;
            while (OrderManager.Instance.ActiveOrders.Count == 0 && Time.realtimeSinceStartup < deadline)
                yield return null;

            BallDriving scooter = PlayerInstantiate.Instance.Roster[0].Player.GetComponentInChildren<BallDriving>();
            BotDriver bot = scooter.gameObject.AddComponent<BotDriver>();
            bot.Kind = BotKind.Courier;
            bot.Drive(scooter);
            BallDriving rival = null;
            foreach (PlayerSlot slot in PlayerInstantiate.Instance.Roster.Players)
                if (slot.Index != 0 && slot.Player != null)
                    rival = slot.Player.GetComponentInChildren<BallDriving>(true);
            Assert.IsNotNull(rival, "a second player in the match");
            rival.DriveInput = new HeldDrive();

            // First the rival stays on the bot's line 12 m of it ahead (moved as the bot's line changes, a new order, a new
            // path) until the bot has steered 1.5 m wide of it: that must come within 4 s of the bot moving, on a line with a
            // bend in it so the last corner (aimed straight at the order) isn't in play. Then the rival stays put and the bot
            // must get past it
            Rigidbody rivalBall = rival.Sphere.GetComponent<Rigidbody>();
            Rigidbody ball = scooter.Sphere.GetComponent<Rigidbody>();
            Vector3 rivalAt = rivalBall.position;
            bool placed = false;
            float widest = 0f, closest = float.MaxValue;
            float passedAt = -1f, widestAt = -1f, nextLook = 0f;
            string looks = "";
            float began = -1f;
            Vector3 direction = Vector3.forward;
            deadline = Time.realtimeSinceStartup + 70f;
            while (Time.realtimeSinceStartup < deadline && passedAt < 0f)
            {
                bool wide = widestAt >= 0f;
                if (!wide && bot.Line.Count >= 2 && bot.LineNearest >= 0 && bot.Corners >= 4)
                {
                    // Dead ahead of it, which is on its line wherever it follows the line (the window it looks in is 2.5 m
                    // wide, and a line that bends away from straight on would put the rival outside it)
                    float gap = Mathf.Max(6f, new Vector2(ball.velocity.x, ball.velocity.z).magnitude * 1.2f + 3f);
                    Vector3 heading = scooter.transform.forward;
                    heading.y = 0f;
                    Vector3 stop = scooter.transform.position + heading.normalized * gap;
                    float rest = 0f;
                    for (int i = bot.LineNearest + 1; i < bot.Line.Count; i++)
                        rest += Vector3.Distance(bot.Line[i - 1], bot.Line[i]);
                    // Well short of the line's end: the road beyond the rival is the bot's to drive, not its goal
                    if (rest >= gap + 12f)
                    {
                        rivalAt = stop + Vector3.up * 0.5f;
                        placed = true;
                    }
                }
                if (placed)
                {
                    rivalBall.position = rivalAt;
                    rivalBall.velocity = Vector3.zero;
                }
                if (placed && began < 0f && ball.velocity.magnitude >= 4f)
                    began = Time.realtimeSinceStartup;
                if (began >= 0f)
                {
                    widest = Mathf.Max(widest, Mathf.Abs(bot.Offset));
                    if (!wide && Mathf.Abs(bot.Offset) >= 1.5f)
                    {
                        widestAt = Time.realtimeSinceStartup - began;
                        Vector3 ahead = rivalAt - scooter.transform.position;
                        direction = new Vector3(ahead.x, 0f, ahead.z).normalized;
                    }
                    else if (!wide && Time.realtimeSinceStartup - began > 4f)
                        break;
                    Vector3 to = scooter.transform.position - rivalAt;
                    closest = Mathf.Min(closest, new Vector2(to.x, to.z).magnitude);
                    if (wide && Vector3.Dot(new Vector3(to.x, 0f, to.z), direction) > 3f)
                        passedAt = Time.realtimeSinceStartup - began;
                    if (Time.realtimeSinceStartup > nextLook)
                    {
                        nextLook = Time.realtimeSinceStartup + 0.5f;
                        looks += "[" + scooter.transform.position.ToString("0") + " rival " + rivalAt.ToString("0") + " " + bot.PathReport + " off " + bot.Offset.ToString("0.0")+ "] ";
                    }
                }
                yield return null;
            }
            string trace = "widest offset " + widest.ToString("0.0") + ", 1.5 m reached at " + widestAt.ToString("0.0") + " s, closest " + closest.ToString("0.0") + " m, passed at " + passedAt.ToString("0.0") + " s " + looks;
            Assert.GreaterOrEqual(widest, 1.5f, "it steers wide of the rival: " + trace);
            Assert.That(widestAt, Is.InRange(0f, 4f), "within 4 s of moving: " + trace);
            Assert.GreaterOrEqual(passedAt, 0f, "it got past the rival: " + trace);
        }
    }
}
