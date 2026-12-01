using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.AI;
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
            BotDriver.UsePlanner = true;
            BotDriver.Strength = 1f;
            if (Application.isPlaying)
                yield return new ExitPlayMode();
            BotDriver.UsePlanner = true;
            BotDriver.Strength = 1f;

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

        // ---- The look-ahead planner (BotPlanner) driving the real scooter ----

        // Into a match with this many local players (1 or 2), the quick way, waiting for the first orders. The test enters
        // Play Mode first itself: only a test's own body may yield EnterPlayMode
        static IEnumerator IntoMatch(int players)
        {
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            if (players > 1)
            {
                TestPlayers.Add();
                deadline = Time.realtimeSinceStartup + 10;
                while (PlayerInstantiate.Instance.PlayerCount < 2 && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.AreEqual(2, PlayerInstantiate.Instance.PlayerCount, "two players in");
            }
            SceneFlow.Current.Rematch();
            deadline = Time.realtimeSinceStartup + LOADING;
            while (State() != GameState.Begin && State() != GameState.MainLoop && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(State() == GameState.Begin || State() == GameState.MainLoop, "in the match");
            deadline = Time.realtimeSinceStartup + 10;
            while (OrderManager.Instance.ActiveOrders.Count == 0 && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        static BotDriver BotOn(int seat)
        {
            BallDriving scooter = ScooterIn(seat);
            BotDriver bot = scooter.gameObject.AddComponent<BotDriver>();
            bot.Drive(scooter);
            return bot;
        }

        static Rigidbody Ball(BallDriving scooter) => scooter.Sphere.GetComponent<Rigidbody>();

        static float FlatSpeed(Rigidbody ball) => new Vector2(ball.velocity.x, ball.velocity.z).magnitude;

        // Waits until the planner drives on the ground at some speed (the countdown holds the scooter at first)
        static IEnumerator UntilPlannerDrives(BotDriver bot, BallDriving scooter, float seconds)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!(bot.PlannerDriving && !bot.PlannerInAir && scooter.Grounded && FlatSpeed(Ball(scooter)) > 8f)
                   && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        // The model's steady speed at full throttle on a straight, with the scooter's live tuning: its top speed driving
        static float ModelTopSpeed(BallDriving scooter)
        {
            ScooterTuning tuning = scooter.Tuning();
            ScooterState s = default;
            ScooterInput flatOut = new ScooterInput { Accelerate = 1f };
            for (int i = 0; i < 1000; i++)
                ScooterModel.Step(ref s, flatOut, tuning, ScooterFit.Default, ScooterModel.SUBSTEP);
            return s.Velocity.magnitude;
        }

        // The most the line turns (degrees) from the nearest point over the next metres
        static float LineTurnAhead(BotDriver bot, float metres)
        {
            IReadOnlyList<Vector3> line = bot.Line;
            int from = bot.LineNearest;
            if (from < 0 || from >= line.Count - 1)
                return 180f;
            Vector3 first = line[from + 1] - line[from];
            first.y = 0f;
            float run = 0f, most = 0f;
            for (int i = from; i < line.Count - 1 && run < metres; i++)
            {
                Vector3 segment = line[i + 1] - line[i];
                segment.y = 0f;
                if (segment.sqrMagnitude < 1e-6f)
                    continue;
                most = Mathf.Max(most, Vector3.Angle(first, segment));
                run += segment.magnitude;
            }
            return run >= metres ? most : 180f; // the line ends sooner: not a straight to judge
        }

        [Test]
        public void CommandLine_SetsPlannerAndStrength()
        {
            Assert.IsFalse(BotDriver.PlannerSwitch(new[] { "game.exe", "-botplanner", "0" }, true));
            Assert.IsTrue(BotDriver.PlannerSwitch(new[] { "game.exe", "-BotPlanner", "1" }, false));
            Assert.IsTrue(BotDriver.PlannerSwitch(new[] { "game.exe" }, true), "without the switch, the fallback");
            Assert.IsTrue(BotDriver.PlannerSwitch(new[] { "game.exe", "-botplanner" }, true), "no value: the fallback");
            Assert.AreEqual(0.5f, BotDriver.StrengthSwitch(new[] { "game.exe", "-botstrength", "0.5" }, 1f));
            Assert.AreEqual(1f, BotDriver.StrengthSwitch(new[] { "game.exe", "-botstrength", "3" }, 1f), "clamped to 1");
            Assert.AreEqual(1f, BotDriver.StrengthSwitch(new[] { "game.exe", "-botstrength", "0,5" }, 1f), "a comma is not read as a decimal point");
            Assert.AreEqual(1f, BotDriver.StrengthSwitch(new[] { "game.exe" }, 1f));
        }

        // Along a straight of its line, below the top speed, the planner holds the throttle down and never brakes, and the
        // scooter gets up to (near) the model's top speed
        [UnityTest]
        public IEnumerator Planner_OnAStraight_ReachesTopSpeedHeldFlatOut()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return IntoMatch(1);
            BotDriver bot = BotOn(0);
            BallDriving scooter = ScooterIn(0);
            Rigidbody ball = Ball(scooter);
            float top = ModelTopSpeed(scooter);
            yield return UntilPlannerDrives(bot, scooter, 30f);
            Assert.IsTrue(bot.PlannerDriving, "the planner drives");

            int planned = 0, straight = 0, flatOut = 0, braked = 0, frames = 0;
            float fastest = 0f;
            string lifts = "";
            float deadline = Time.realtimeSinceStartup + 45f;
            while (Time.realtimeSinceStartup < deadline && !(straight >= 60 && fastest >= 0.85f * top))
            {
                yield return null;
                frames++;
                if (!bot.PlannerDriving || bot.PlannerInAir || !scooter.Grounded || bot.LineNearest < 0 || bot.LineNearest >= bot.Line.Count - 1)
                    continue;
                planned++;
                IDriveInput input = bot;
                if (input.Brake > 0f)
                    braked++;
                float speed = FlatSpeed(ball);
                if (!scooter.Boosting)
                    fastest = Mathf.Max(fastest, speed);
                // a straight: the line turns under 12 degrees over the next 40 m, the scooter faces along it, no drift
                Vector3 along = bot.Line[bot.LineNearest + 1] - bot.Line[bot.LineNearest];
                along.y = 0f;
                Vector3 facing = scooter.transform.forward;
                facing.y = 0f;
                if (LineTurnAhead(bot, 40f) < 12f && Vector3.Angle(along, facing) < 20f && !scooter.Drifting && !bot.HoldsDrift
                    && speed < 0.85f * top)
                {
                    straight++;
                    if (input.Accelerate >= 1f)
                        flatOut++;
                    else if (lifts.Length < 400)
                        lifts += "[" + speed.ToString("0.0") + " m/s gas " + input.Accelerate.ToString("0.00") + "] ";
                }
            }
            string trace = "top " + top.ToString("0.0") + " m/s, fastest " + fastest.ToString("0.0") + ", " + planned + " planner frames of "
                + frames + ", " + straight + " on straights, " + flatOut + " flat out, " + braked + " braking; lifts " + lifts;
            Debug.Log("Planner on straights: " + trace);
            Assert.AreEqual(0, braked, "the planner never brakes: " + trace);
            Assert.GreaterOrEqual(straight, 30, "it drove some straights: " + trace);
            Assert.AreEqual(straight, flatOut, "flat out on every straight frame: " + trace);
            Assert.GreaterOrEqual(fastest, 0.85f * top, "up to (near) the top speed: " + trace);
        }

        // Records the frames the drift button changed in
        class DriftWatch
        {
            public int ReleasedAt = -1, Releases;
            public void On(bool down)
            {
                if (!down)
                {
                    ReleasedAt = Time.frameCount;
                    Releases++;
                }
            }
        }

        // Mid-drift the scooter is slowed under 6 m/s: the game drops the drift, and the bot lets the button up within two
        // frames (or its next press would only be a hold) and plans afresh from not drifting
        [UnityTest]
        public IEnumerator Planner_GameDroppedDrift_ReleasesButton()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return IntoMatch(1);
            BotDriver bot = BotOn(0);
            BallDriving scooter = ScooterIn(0);
            Rigidbody ball = Ball(scooter);
            DriftWatch watch = new DriftWatch();
            bot.DriftButton += watch.On;

            float deadline = Time.realtimeSinceStartup + 60f;
            while (!(bot.PlannerDriving && bot.HoldsDrift && scooter.Drifting && FlatSpeed(ball) > 10f) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(bot.PlannerDriving && bot.HoldsDrift && scooter.Drifting, "the planner drifts within a minute (" + bot.Plans + " plans)");

            int releasesBefore = watch.Releases;
            int dropped = -1;
            for (int i = 0; i < 10 && dropped < 0; i++)
            {
                Vector3 v = ball.velocity;
                ball.velocity = new Vector3(v.x, 0f, v.z).normalized * 3f + Vector3.up * v.y;
                yield return null;
                if (!scooter.Drifting)
                    dropped = Time.frameCount;
            }
            Assert.GreaterOrEqual(dropped, 0, "the game dropped the drift");
            yield return null;
            yield return null;
            Assert.Greater(watch.Releases, releasesBefore, "the drift button went up");
            Assert.LessOrEqual(watch.ReleasedAt - dropped, 2, "within two frames of the drop (dropped in frame " + dropped + ", released in " + watch.ReleasedAt + ")");

            // The plan made in the frame the button went up (after it went up) or the first one after
            deadline = Time.realtimeSinceStartup + 2f;
            while (bot.PlanFrame < watch.ReleasedAt && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.GreaterOrEqual(bot.PlanFrame, watch.ReleasedAt, "it planned again");
            Assert.AreEqual(0, bot.PlannedFrom.DriftSide, "the next plan starts from not drifting");
            Assert.IsFalse(bot.PlannedFrom.DriftHeld, "and with the button up");
        }

        // Thrown into the air, it holds the stick and throttle it last had and leaves the buttons alone
        [UnityTest]
        public IEnumerator Planner_InTheAir_HoldsItsLastStickAndThrottle()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return IntoMatch(1);
            BotDriver bot = BotOn(0);
            BallDriving scooter = ScooterIn(0);
            Rigidbody ball = Ball(scooter);
            yield return UntilPlannerDrives(bot, scooter, 30f);
            Assert.IsTrue(bot.PlannerDriving, "the planner drives");

            // A take-off: a little up and rising fast (lifted further in one frame, it would be off the road before the
            // game's ground check, a frame later, saw it leave)
            ball.position += Vector3.up * 1f;
            ball.velocity = new Vector3(ball.velocity.x, 9f, ball.velocity.z);
            IDriveInput input = bot;
            float lastSteer = input.Steer, lastGas = input.Accelerate;
            bool lastDrift = bot.HoldsDrift;
            int air = 0;
            string changes = "";
            float deadline = Time.realtimeSinceStartup + 4f;
            bool landed = false;
            string frames = "";
            while (Time.realtimeSinceStartup < deadline && !landed)
            {
                yield return null;
                if (frames.Length < 1500)
                    frames += "[y " + ball.position.y.ToString("0.0") + (scooter.Grounded ? " ground" : " air") + (bot.PlannerDriving ? " planner" : " old") + (bot.PlannerInAir ? " held" : "") + "] ";
                if (bot.PlannerInAir)
                {
                    air++;
                    Assert.IsTrue(bot.PlannerDriving, "the planner's frame");
                    if (input.Steer != lastSteer || input.Accelerate != lastGas || bot.HoldsDrift != lastDrift)
                        changes += "[steer " + lastSteer + " to " + input.Steer + ", gas " + lastGas + " to " + input.Accelerate + ", drift " + lastDrift + " to " + bot.HoldsDrift + "] ";
                    Assert.AreEqual(0f, input.Brake, "no brake in the air");
                }
                else if (air > 0)
                    landed = true;
                lastSteer = input.Steer;
                lastGas = input.Accelerate;
                lastDrift = bot.HoldsDrift;
            }
            Assert.GreaterOrEqual(air, 5, "it was in the air for some frames: " + frames);
            Assert.AreEqual("", changes, "nothing changed in the air");
        }

        // Every plan ruled out (here by a road check that calls everything water: on the real map no spot could be found
        // that rules out every plan for certain, see the Task 6 report): the planner does not drive that frame, the old
        // block (edge code and all) does until the next try, which waits ReplanEvery rather than coming every frame, and
        // with plans to be had again the planner drives again
        [UnityTest]
        public IEnumerator Planner_AllPlansRuledOut_EdgeCodeTakesOver()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return IntoMatch(1);
            BotDriver bot = BotOn(0);
            BallDriving scooter = ScooterIn(0);
            yield return UntilPlannerDrives(bot, scooter, 30f);
            Assert.IsTrue(bot.PlannerDriving, "the planner drives");

            bot.RoadForTests = AllWater;
            int failedBefore = bot.FailedPlans;
            float deadline = Time.realtimeSinceStartup + 5f;
            while (bot.FailedPlans == failedBefore && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.Greater(bot.FailedPlans, failedBefore, "a plan found nothing");
            Assert.IsFalse(bot.PlannerDriving, "the planner did not drive that frame");

            // Until the next try the old block drives; the tries come ReplanEvery apart
            List<float> tries = new List<float> { Time.time };
            int failed = bot.FailedPlans;
            bool plannerDrove = false;
            int frames = 0;
            for (float until = Time.time + 1f; Time.time < until; frames++)
            {
                yield return null;
                plannerDrove |= bot.PlannerDriving;
                if (bot.FailedPlans != failed)
                {
                    failed = bot.FailedPlans;
                    tries.Add(Time.time);
                }
            }
            Assert.IsFalse(plannerDrove, "the old block drove while every plan was ruled out");
            // ReplanEvery apart, and at once after an upset (the old block can run it off its line): not every frame
            string gaps = "";
            for (int i = 1; i < tries.Count; i++)
                gaps += (tries[i] - tries[i - 1]).ToString("0.000") + " ";
            Assert.GreaterOrEqual(tries.Count, 3, "it kept trying");
            Assert.LessOrEqual(tries.Count, 1f / BotPlanner.REPLAN_FAST + 5f, "a try every ReplanEvery, not every frame (" + frames + " frames; gaps " + gaps + ")");

            bot.RoadForTests = null;
            deadline = Time.realtimeSinceStartup + 5f;
            while (!bot.PlannerDriving && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(bot.PlannerDriving, "with plans to be had, the planner drives again");
        }

        static RoadHit AllWater(Vector3 from, Vector3 to) => RoadHit.Water;

        // With the switch off, the old block drives
        [UnityTest]
        public IEnumerator Planner_Off_OldBlockDrives()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return IntoMatch(1);
            BotDriver.UsePlanner = false;
            BotDriver bot = BotOn(0);
            BallDriving scooter = ScooterIn(0);
            Vector3 last = scooter.transform.position;
            float travelled = 0f;
            bool planner = false;
            float deadline = Time.realtimeSinceStartup + 12f;
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                planner |= bot.PlannerDriving;
                travelled += Vector3.Distance(last, scooter.transform.position);
                last = scooter.transform.position;
            }
            Assert.IsFalse(planner, "the planner never drove");
            Assert.AreEqual(0, bot.Plans, "nor planned");
            Assert.Greater(travelled, 20f, "the old block drove it");
        }

        // Two bots, both by the planner: never in the same frame
        [UnityTest]
        public IEnumerator Planner_TwoBots_NeverPlanInTheSameFrame()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return IntoMatch(2);
            BotDriver first = BotOn(0);
            BotDriver second = BotOn(1);
            HashSet<int> firstFrames = new HashSet<int>(), secondFrames = new HashSet<int>();
            float deadline = Time.realtimeSinceStartup + 15f;
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                if (first.PlanFrame >= 0)
                    firstFrames.Add(first.PlanFrame);
                if (second.PlanFrame >= 0)
                    secondFrames.Add(second.PlanFrame);
            }
            Assert.Greater(firstFrames.Count, 20, "the first bot planned (" + first.Plans + " plans)");
            Assert.Greater(secondFrames.Count, 20, "the second bot planned (" + second.Plans + " plans)");
            int shared = 0;
            foreach (int frame in firstFrames)
                if (secondFrames.Contains(frame))
                    shared++;
            Assert.AreEqual(0, shared, "frames both planned in, of " + firstFrames.Count + " and " + secondFrames.Count);
        }

        // What a plan costs with the real NavMesh road checks: at most 3 ms a call (one every 0.1 s: 0.3 ms a frame a bot)
        [UnityTest]
        public IEnumerator Planner_PlanCost_WithinBudget()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            yield return IntoMatch(1);
            BotDriver bot = BotOn(0);
            BallDriving scooter = ScooterIn(0);
            yield return UntilPlannerDrives(bot, scooter, 30f);
            // the first plans warm up: count from here
            long ticks = bot.PlanTicks;
            int plans = bot.Plans, checks = bot.PlanRoadChecks;
            float deadline = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < deadline)
                yield return null;
            plans = bot.Plans - plans;
            Assert.Greater(plans, 50, "it planned");
            double milliseconds = (bot.PlanTicks - ticks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency / plans;
            float roadChecks = (float)(bot.PlanRoadChecks - checks) / plans;
            string cost = "BotDriver plan with the NavMesh road check: " + milliseconds.ToString("0.000") + " ms a call over " + plans
                + " plans, " + roadChecks.ToString("0") + " road checks a plan, " + (bot.FailedPlans) + " found nothing";
            Debug.Log(cost);
            Assert.LessOrEqual(milliseconds, 3.0, cost);
        }
    }
}
