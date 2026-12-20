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

        // These tests seat their own drivers: no local CPU drivers fill the empty seats (LocalBots)
        static readonly HouseRules NO_BOTS = new HouseRules(MatchLength.Normal, true, true, false);

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            HouseRules.Current = HouseRules.Playing = HouseRules.Normal;
            BotLab.Set(null);
            BotDriver.UsePlanner = true;
            BotDriver.Strength = 1f;
            if (Application.isPlaying)
                yield return new ExitPlayMode();
            BotDriver.FollowRules();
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
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;

            // Into a match the quick way: a rematch skips the loading screen's A and the tutorial
            HouseRules.Current = NO_BOTS;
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
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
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
        internal static bool GiveOrder(OrderHandler player)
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
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            // The first pad joins on the title screen, the second in player select (OnlineSeatTests)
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

            // The courier only chases with no package free
            bot.Kind = BotKind.Courier;
            deadline = Time.realtimeSinceStartup + 30;
            while (!GiveOrder(carrier) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(GiveOrder(carrier), "player 2 carries an order again");
            float chasedFor = 0f, longest = 0f;
            deadline = Time.realtimeSinceStartup + WATCH;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool free = false;
                foreach (Order order in OrderManager.Instance.ActiveOrders)
                    free |= order != null && order.IsActive && order.CanPickup && order.PlayerHolding == null;
                // It chooses twice a second, so a package that appears ends its chase within that
                chasedFor = free && bot.Victim != null ? chasedFor + Time.deltaTime : 0f;
                longest = Mathf.Max(longest, chasedFor);
                yield return null;
            }
            Assert.Less(longest, 1f, "the courier doesn't steal with a package free");

            // Steals off: the thief only collects
            HouseRules.Playing = new HouseRules(MatchLength.Normal, false, true);
            bot.Kind = BotKind.Thief;
            // The courier may have been after someone: that chase ends as soon as it next chooses (not while it respawns)
            deadline = Time.realtimeSinceStartup + 15;
            while (bot.Victim != null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNull(bot.Victim, "the chase it was on ends");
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
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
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
            HouseRules.Current = NO_BOTS;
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
            IReadOnlyList<Vector3> line = bot.PlannerLine; // a U-turn just past the order is a bend too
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
            Assert.IsFalse(BotDriver.PlannerSwitch(new[] { "game.exe", "-botplanner", "0" }));
            Assert.IsTrue(BotDriver.PlannerSwitch(new[] { "game.exe", "-BotPlanner", "1" }));
            Assert.IsNull(BotDriver.PlannerSwitch(new[] { "game.exe" }), "without the switch, the match's rules");
            Assert.IsNull(BotDriver.PlannerSwitch(new[] { "game.exe", "-botplanner" }), "no value: the match's rules");
            Assert.AreEqual(0.5f, BotDriver.StrengthSwitch(new[] { "game.exe", "-botstrength", "0.5" }, 1f));
            Assert.AreEqual(1f, BotDriver.StrengthSwitch(new[] { "game.exe", "-botstrength", "3" }, 1f), "clamped to 1");
            Assert.AreEqual(1f, BotDriver.StrengthSwitch(new[] { "game.exe", "-botstrength", "0,5" }, 1f), "a comma is not read as a decimal point");
            Assert.AreEqual(1f, BotDriver.StrengthSwitch(new[] { "game.exe" }, 1f));
        }

        // Along a straight of its line the planner holds the throttle down, at any speed, and never brakes; and the scooter
        // gets up to (near) the model's top speed
        [UnityTest]
        public IEnumerator Planner_OnAStraight_ReachesTopSpeedHeldFlatOut()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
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
                if (LineTurnAhead(bot, 40f) < 12f && Vector3.Angle(along, facing) < 20f && !scooter.Drifting && !bot.HoldsDrift)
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
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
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

            // The side it pressed for is the side the game drifts on and the side the model is told (stick right: +1)
            Assert.AreEqual((int)bot.PressedSide, scooter.DriftDirection, "the game drifts on the side pressed for");
            Assert.AreEqual((int)bot.PressedSide, bot.ModelStateNow.DriftSide, "the model's DriftSide is the side pressed for (right is +1)");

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
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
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
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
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

        // ---- The planner's road check against the real map ----

        // Ground the scooter can stand on just under a spot (BallDriving's ground layers)
        static bool GroundUnder(Vector3 spot)
        {
            const int GROUND = (1 << 0) | (1 << 9) | (1 << 29);
            return Physics.Raycast(spot + Vector3.up * 1.5f, Vector3.down, 3f, GROUND, QueryTriggerInteraction.Ignore);
        }

        static NavMeshQueryFilter ScooterFilter()
        {
            Assert.IsTrue(BotDriver.ScooterAgent(out int agent), "the Scooter NavMesh");
            return new NavMeshQueryFilter { agentTypeID = agent, areaMask = NavMesh.AllAreas };
        }

        // The way into the road from an edge: the side with NavMesh and ground this far in, reached from the edge by road
        // (an edge's normal from FindClosestEdge may point either way); false with neither
        static bool Inward(NavMeshHit edge, NavMeshQueryFilter filter, float metres, out Vector3 inward, out Vector3 spot)
        {
            inward = new Vector3(edge.normal.x, 0f, edge.normal.z).normalized;
            spot = edge.position;
            for (int side = 0; side < 2; side++, inward = -inward)
            {
                if (NavMesh.SamplePosition(edge.position + inward * metres, out NavMeshHit hit, 1.5f, filter) && GroundUnder(hit.position)
                    && !NavMesh.Raycast(hit.position, edge.position + inward * 0.5f, out NavMeshHit _, filter))
                {
                    spot = hit.position;
                    return true;
                }
            }
            return false;
        }

        // Road edges from the NavMesh's own vertices that stand on real ground and pass the test, spread 30 m apart
        static List<NavMeshHit> EdgesWhere(NavMeshQueryFilter filter, System.Func<NavMeshHit, bool> wanted, int most)
        {
            List<NavMeshHit> edges = new List<NavMeshHit>();
            Vector3[] vertices = NavMesh.CalculateTriangulation().vertices;
            for (int i = 0; i < vertices.Length && edges.Count < most; i += 3)
            {
                if (!GroundUnder(vertices[i]) || !NavMesh.FindClosestEdge(vertices[i], out NavMeshHit edge, filter) || edge.distance > 10f
                    || !wanted(edge))
                    continue;
                bool near = false;
                foreach (NavMeshHit other in edges)
                    near |= Vector3.Distance(other.position, edge.position) < 30f;
                if (!near)
                    edges.Add(edge);
            }
            return edges;
        }

        // A wall from the road up: at 2 m (IsBuildingEdge), and at a scooter's height a metre to each side too. A tree is
        // solid at 2 m but no wall: the road check's ray passes its trunk. Nor the tutorial's leftovers under the map
        static bool IsWallEdge(NavMeshHit edge)
        {
            if (edge.position.y < -5f || !IsBuildingEdge(edge))
                return false;
            const int SOLID = (1 << 0) | (1 << 9) | (1 << 29);
            Vector3 outward = new Vector3(-edge.normal.x, 0f, -edge.normal.z).normalized;
            Vector3 along = Vector3.Cross(Vector3.up, outward);
            foreach (float side in new[] { -1f, 0f, 1f })
                if (!Physics.Raycast(edge.position - outward * 0.5f + along * side + Vector3.up * 0.6f, outward, 2.5f, SOLID, QueryTriggerInteraction.Ignore))
                    return false;
            return true;
        }

        static bool IsWaterEdge(NavMeshHit edge) => BotDriver.WaterPast(edge);

        // A building or fence: something standing just past the edge well above any kerb, at 2 m
        static bool IsBuildingEdge(NavMeshHit edge)
        {
            if (BotDriver.WaterPast(edge))
                return false;
            const int SOLID = (1 << 0) | (1 << 9) | (1 << 29);
            foreach (float side in new[] { 1f, -1f })
            {
                Vector3 outward = new Vector3(edge.normal.x, 0f, edge.normal.z).normalized * side;
                if (Physics.Raycast(edge.position - outward * 0.5f + Vector3.up * 2f, outward, 2.5f, SOLID, QueryTriggerInteraction.Ignore))
                    return true;
            }
            return false;
        }

        // What is at a road edge, for the report: WaterPast, the ground past it, and whether anything stands there
        static string EdgeReport(NavMeshHit edge, Vector3 inward)
        {
            const int SOLID = (1 << 0) | (1 << 9) | (1 << 29);
            string report = "edge " + edge.position.ToString("0.0") + " WaterPast " + BotDriver.WaterPast(edge) + " StopsAt " + BotDriver.StopsAt(edge);
            foreach (float past in new[] { 1f, 3f, 8f })
            {
                Vector3 spot = edge.position - inward * past;
                report += Physics.Raycast(spot + Vector3.up * 5f, Vector3.down, out RaycastHit ground, 40f, SOLID, QueryTriggerInteraction.Ignore)
                    ? "; ground " + past + " m past at y " + ground.point.y.ToString("0.0") + " (" + ground.collider.name + ", " + LayerMask.LayerToName(ground.collider.gameObject.layer) + ")"
                    : "; no ground " + past + " m past within 35 m down";
            }
            foreach (float height in new[] { 0.3f, 0.6f, 1.2f, 2f })
            {
                Vector3 from = edge.position + inward * 0.5f + Vector3.up * height;
                report += Physics.Raycast(from, -inward, out RaycastHit stop, 3f, ~0, QueryTriggerInteraction.Ignore)
                    ? "; at " + height + " m up " + stop.collider.name + " (" + LayerMask.LayerToName(stop.collider.gameObject.layer) + ") " + (stop.distance - 0.5f).ToString("0.0") + " m past"
                    : "; nothing at " + height + " m up within 2.5 m past";
            }
            return report;
        }

        // A bare BotDriver for its road check (it drives nothing)
        static BotDriver RoadChecker()
        {
            return new GameObject("road check").AddComponent<BotDriver>();
        }

        // The shore at (-75, 1, -24): the first run's planner drove at it at 25 m/s and kept finding plans. Now its edge is
        // an open edge, and a 25 m/s state heading straight at it from 8 m in either finds no plan (the old block drives) or
        // no chosen plan's path crosses the edge
        [UnityTest]
        public IEnumerator Road_ShoreTheFirstRunDroveAt_IsRuledOut()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
            yield return IntoMatch(1);
            NavMeshQueryFilter filter = ScooterFilter();
            Vector3 near = new Vector3(-75f, 1f, -24f);
            Assert.IsTrue(NavMesh.SamplePosition(near, out NavMeshHit onRoad, 5f, filter), "road near the shore");
            Assert.IsTrue(NavMesh.FindClosestEdge(onRoad.position, out NavMeshHit edge, filter), "its edge");
            Assert.IsTrue(Inward(edge, filter, 8f, out Vector3 inward, out Vector3 start), "road 8 m in from it");
            string report = EdgeReport(edge, inward);
            Debug.Log("Shore (-75, 1, -24): " + report);

            BotDriver checker = RoadChecker();
            System.Func<Vector3, Vector3, RoadHit> road = checker.RoadCheck;
            RoadHit across = road(start, edge.position - inward * 4f);
            report += "; the road check across it: " + across;

            BallDriving scooter = ScooterIn(0);
            ScooterTuning tuning = scooter.Tuning();
            BotBends bends = new BotBends(tuning, ScooterFit.Default);
            Vector3 alongShore = Vector3.Cross(Vector3.up, inward).normalized;
            List<Vector3> line = new List<Vector3>();
            for (float d = -10f; d <= 120f; d += 2f)
                line.Add(start + alongShore * d);
            Vector2 at = new Vector2(edge.position.x, edge.position.z), into = new Vector2(inward.x, inward.z);
            Vector2 heading = -into;
            ScooterState state = new ScooterState
            {
                Position = new Vector2(start.x, start.z),
                Velocity = heading * 25f,
                Heading = Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg,
                BoostRechargeLeft = 3f,
            };
            BotPlanner planner = new BotPlanner();
            bool found = planner.Plan(state, tuning, ScooterFit.Default, line, 5, 0f, bends, road, 1f, start.y);
            float least = float.MaxValue;
            int ruledOut = 0;
            for (int i = 0; i < planner.Candidates; i++)
                if (float.IsNaN(planner.ScoreOf(i)))
                    ruledOut++;
            report += "; " + planner.Candidates + " plans, " + ruledOut + " ruled out";
            string path = "";
            for (int k = 0; found && k <= planner.PathSteps; k++)
            {
                Vector2 p = planner.PathPoint(k);
                least = Mathf.Min(least, Vector2.Dot(p - at, into));
                if (k > 0)
                {
                    Vector2 q = planner.PathPoint(k - 1);
                    Vector3 from3 = new Vector3(q.x, start.y, q.y), to3 = new Vector3(p.x, start.y, p.y);
                    RoadHit step = road(from3, to3);
                    path += "{" + Vector2.Dot(p - at, into).ToString("0.0") + " m in, step " + step;
                    // why a step across the edge reads as it does
                    if (step != RoadHit.Clear && NavMesh.SamplePosition(from3, out NavMeshHit snapped, 3f, filter)
                        && NavMesh.Raycast(snapped.position, to3, out NavMeshHit met, filter))
                        path += " (start snapped " + snapped.distance.ToString("0.0") + " m, edge at " + met.position.ToString("0.0") + " normal "
                            + met.normal.ToString("0.00") + " WaterPast " + BotDriver.WaterPast(met) + " StopsAt " + BotDriver.StopsAt(met) + ")";
                    path += "} ";
                }
            }
            PlanShape shape = planner.Chosen;
            report += "; plan " + (found ? "found (drift " + shape.DriftSide + " at " + shape.DriftAt + " tier " + shape.ReleaseTier + ", opening " + shape.OpeningSteer
                + " for " + shape.OpeningFor + ", lift " + shape.LiftFor + ", boost " + shape.Boost + "), score " + planner.Score.ToString("0.0")
                + ", nearest the edge " + least.ToString("0.0") + " m in; path " + path : "none (the old block drives)");
            Debug.Log("Shore (-75, 1, -24): " + report);
            Object.Destroy(checker.gameObject);
            Assert.AreEqual(RoadHit.Water, across, "an open edge: " + report);
            Assert.IsTrue(!found || least > 0f, "no chosen plan crosses the edge: " + report);
        }

        // A building's wall is still a wall: a plan may graze it (a cost, not ruled out)
        [UnityTest]
        public IEnumerator Road_BuildingWall_StillAWall()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
            yield return IntoMatch(1);
            NavMeshQueryFilter filter = ScooterFilter();
            BotDriver checker = RoadChecker();
            List<NavMeshHit> walls = EdgesWhere(filter, IsWallEdge, 10);
            string seen = "";
            int checkedWalls = 0, asWalls = 0;
            foreach (NavMeshHit edge in walls)
            {
                if (!Inward(edge, filter, 4f, out Vector3 inward, out Vector3 spot))
                    continue;
                checkedWalls++;
                RoadHit hit = checker.RoadCheck(spot, edge.position - inward * 4f);
                if (hit == RoadHit.Wall)
                    asWalls++;
                seen += "[" + edge.position.ToString("0") + " " + hit + "] ";
            }
            Object.Destroy(checker.gameObject);
            Debug.Log("Building walls: " + seen);
            Assert.GreaterOrEqual(checkedWalls, 3, "building walls found: " + seen);
            Assert.AreEqual(checkedWalls, asWalls, "every one reads as a wall: " + seen);
        }

        // An open edge (not water, nothing standing past it) with no wall to stop the scooter
        static bool IsOpenEdge(NavMeshHit edge) => !BotDriver.WaterPast(edge) && !BotDriver.StopsAt(edge) && !IsBuildingEdge(edge);

        // A ball just past an open edge: a sphere with a Rigidbody (kinematic, so it stays put for the test)
        static GameObject BallAt(Vector3 spot, int layer, bool rigidbody)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.layer = layer;
            sphere.transform.position = spot;
            if (rigidbody)
                sphere.AddComponent<Rigidbody>().isKinematic = true;
            return sphere;
        }

        // A scooter (or anything else that moves) beside an open edge does not make it a wall: the edge is still ruled out
        [UnityTest]
        public IEnumerator Road_OpenEdge_WithAScooterBesideIt_IsStillRuledOut()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
            BotLab.Set(BotTrial.Hills + "=0"); // dry verges off: every open edge is ruled out
            yield return IntoMatch(1);
            NavMeshQueryFilter filter = ScooterFilter();
            BotDriver checker = RoadChecker();
            int ballLayer = ScooterIn(0).Sphere.layer;
            string seen = "";
            int tried = 0;
            foreach (NavMeshHit edge in EdgesWhere(filter, IsOpenEdge, 10))
            {
                if (!Inward(edge, filter, 4f, out Vector3 inward, out Vector3 spot))
                    continue;
                Vector3 to = edge.position - inward * 4f;
                // the ray from in on the road must meet this open edge
                if (!NavMesh.Raycast(spot, to, out NavMeshHit met, filter) || Vector3.Distance(met.position, edge.position) > 1f
                    || checker.RoadCheck(spot, to) != RoadHit.Water)
                    continue;
                // 1 m out past the edge the road check meets, at the ball's height
                Vector3 outward = new Vector3(-met.normal.x, 0f, -met.normal.z).normalized;
                Vector3 past = met.position + outward * 1f + Vector3.up * 0.6f;
                // a scooter's ball on its own layer, and a loose prop on the default layer: both have Rigidbodies
                GameObject scooterBall = BallAt(past, ballLayer, true);
                GameObject prop = BallAt(past + Vector3.up * 0.01f, 0, true);
                Physics.SyncTransforms();
                RoadHit withBalls = checker.RoadCheck(spot, to);
                bool stopsWithBalls = BotDriver.StopsAt(met);
                Object.DestroyImmediate(scooterBall);
                Object.DestroyImmediate(prop);
                // the same sphere with no Rigidbody (a bollard) is a wall: the test sees what it places
                GameObject bollard = BallAt(past, 0, false);
                Physics.SyncTransforms();
                bool stopsWithBollard = BotDriver.StopsAt(met);
                Object.DestroyImmediate(bollard);
                Physics.SyncTransforms();
                tried++;
                seen += "[" + edge.position.ToString("0") + " with balls " + withBalls + (stopsWithBalls ? " stops" : "") + ", bollard " + (stopsWithBollard ? "stops" : "does not stop") + "] ";
                Assert.AreEqual(RoadHit.Water, withBalls, "still ruled out with balls beside it: " + seen);
                Assert.IsTrue(stopsWithBollard, "a fixed post there is a wall: " + seen);
                if (tried >= 3)
                    break;
            }
            Object.Destroy(checker.gameObject);
            Debug.Log("Open edges with a ball beside them: " + seen);
            Assert.GreaterOrEqual(tried, 1, "open edges found: " + seen);
        }

        // Where EdgeAhead's water test says water, so does the planner's road check
        [UnityTest]
        public IEnumerator Road_AgreesWithEdgeAhead_OnWater()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
            yield return IntoMatch(1);
            NavMeshQueryFilter filter = ScooterFilter();
            BotDriver checker = RoadChecker();
            List<NavMeshHit> shores = EdgesWhere(filter, IsWaterEdge, 10);
            string seen = "";
            int checkedShores = 0, asWater = 0;
            foreach (NavMeshHit edge in shores)
            {
                if (!Inward(edge, filter, 4f, out Vector3 inward, out Vector3 spot))
                    continue;
                // the ray from in on the road must meet a water edge, as EdgeAhead's would
                if (!NavMesh.Raycast(spot, edge.position - inward * 4f, out NavMeshHit met, filter) || !BotDriver.WaterPast(met))
                    continue;
                checkedShores++;
                RoadHit hit = checker.RoadCheck(spot, edge.position - inward * 4f);
                if (hit == RoadHit.Water)
                    asWater++;
                seen += "[" + edge.position.ToString("0") + " " + hit + "] ";
            }
            Object.Destroy(checker.gameObject);
            Debug.Log("River banks: " + seen);
            Assert.GreaterOrEqual(checkedShores, 3, "river banks found: " + seen);
            Assert.AreEqual(checkedShores, asWater, "every one reads as water: " + seen);
        }

        // On the open road the planner drives; a thief then closing fast on a carrier who waits 4 m in from the river bank,
        // with the water just past its target, is driven by the old block, which slows for it
        [UnityTest]
        public IEnumerator Planner_BankSideTarget_LeftToTheOldBlock()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
            yield return IntoMatch(2);
            NavMeshQueryFilter filter = ScooterFilter();
            BallDriving scooter = ScooterIn(0);
            Rigidbody ball = Ball(scooter);
            BallDriving carrierScooter = ScooterIn(1);
            carrierScooter.DriveInput = new HeldDrive();
            Rigidbody carrierBall = Ball(carrierScooter);
            OrderHandler carrier = OrderSync.HandlerIn(1);
            Assert.IsNotNull(carrier, "player 2's handler");
            BotDriver bot = scooter.gameObject.AddComponent<BotDriver>();
            bot.Kind = BotKind.Thief;
            bot.Drive(scooter);
            yield return UntilPlannerDrives(bot, scooter, 30f);
            bool plannerFirst = bot.PlannerDriving && !bot.SlowingForTarget;
            Assert.IsTrue(plannerFirst, "the planner drives on the open road first");
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!GiveOrder(carrier) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(GiveOrder(carrier), "player 2 carries an order");

            // A bank with 30 m of straight road running in to it
            Vector3 bankSpot = Vector3.zero, runFrom = Vector3.zero, toBank = Vector3.zero;
            bool chosen = false;
            foreach (NavMeshHit edge in EdgesWhere(filter, IsWaterEdge, 40))
            {
                if (!Inward(edge, filter, 4f, out Vector3 inward, out Vector3 spot))
                    continue;
                foreach (float turn in new[] { 0f, 30f, -30f, 60f, -60f })
                {
                    Vector3 back = Quaternion.Euler(0f, turn, 0f) * inward;
                    if (!NavMesh.SamplePosition(spot + back * 30f, out NavMeshHit far, 1.5f, filter) || !GroundUnder(far.position)
                        || NavMesh.Raycast(far.position, spot, out NavMeshHit _, filter))
                        continue;
                    bankSpot = spot;
                    runFrom = far.position;
                    toBank = spot - far.position;
                    toBank.y = 0f;
                    toBank.Normalize();
                    chosen = true;
                    break;
                }
                if (chosen)
                    break;
            }
            Assert.IsTrue(chosen, "a bank with a straight run in to it");

            float lift = 0.5f;
            if (NavMesh.SamplePosition(ball.position, out NavMeshHit under, 5f, filter))
                lift = ball.position.y - under.position.y;
            ball.position = runFrom + Vector3.up * lift;
            ball.velocity = Vector3.zero;
            // the bot held at the start, settling, until it chases the carrier at the bank (at most a second: longer and
            // it would count itself stuck)
            for (float until = Time.time + 1f; Time.time < until && !(bot.Victim == carrier && bot.Line.Count >= 2 && Time.time > until - 0.5f);)
            {
                carrierBall.position = bankSpot + Vector3.up * lift;
                carrierBall.velocity = Vector3.zero;
                ball.position = new Vector3(runFrom.x, ball.position.y, runFrom.z);
                ball.velocity = new Vector3(0f, ball.velocity.y, 0f);
                scooter.transform.rotation = Quaternion.LookRotation(toBank, Vector3.up);
                yield return null;
            }
            Assert.AreEqual(carrier, bot.Victim, "it chases the carrier at the bank");

            // fast enough that the speed the target allows (about 39 m/s from 30 m) binds at once
            ball.velocity = toBank * 40f;
            bool slowed = false, plannerWhileSlowing = false;
            string trace = "";
            int frames = 0;
            for (float until = Time.time + 3f; Time.time < until;)
            {
                carrierBall.position = bankSpot + Vector3.up * lift;
                carrierBall.velocity = Vector3.zero;
                yield return null;
                if (bot.SlowingForTarget)
                {
                    slowed = true;
                    plannerWhileSlowing |= bot.PlannerDriving;
                }
                if (frames++ % 15 == 0 && trace.Length < 2500)
                    trace += "[" + Flat(scooter.transform.position - bankSpot).ToString("0") + " m " + FlatSpeed(ball).ToString("0") + " m/s"
                        + " target allows " + bot.TargetSpeedLimit.ToString("0") + (bot.Target != null ? " target " + Flat(bot.Target.Value - bankSpot).ToString("0") + " m off the bank spot" : " no target")
                        + (bot.PlannerDriving ? " planner" : " old") + (bot.SlowingForTarget ? " slowing" : "") + "] ";
                if (Flat(scooter.transform.position - bankSpot) < 3f)
                    break;
            }
            Assert.IsTrue(slowed, "it came to slow for the bank-side target: " + trace);
            Assert.IsFalse(plannerWhileSlowing, "the old block drove while it slowed for it: " + trace);
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        // With the switch off, the old block drives
        [UnityTest]
        public IEnumerator Planner_Off_OldBlockDrives()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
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
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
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
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
            yield return IntoMatch(1);
            BotDriver bot = BotOn(0);
            BallDriving scooter = ScooterIn(0);
            yield return UntilPlannerDrives(bot, scooter, 30f);
            // the first plans warm up: count from here
            long ticks = bot.PlanTicks;
            int plans = bot.Plans, checks = bot.PlanRoadChecks;
            int failedBefore = bot.FailedPlans;
            // a minute of its normal route: how often every plan is ruled out (the open-edge rule makes verges count)
            int frames = 0, forTarget = 0, byPlanner = 0;
            for (float until = Time.time + 60f; Time.time < until; frames++)
            {
                yield return null;
                if (bot.SlowingForTarget)
                    forTarget++;
                if (bot.PlannerDriving)
                    byPlanner++;
            }
            plans = bot.Plans - plans;
            int failed = bot.FailedPlans - failedBefore;
            Assert.Greater(plans, 50, "it planned");
            double milliseconds = (bot.PlanTicks - ticks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency / plans;
            float roadChecks = (float)(bot.PlanRoadChecks - checks) / plans;
            string cost = "BotDriver plan with the NavMesh road check: " + milliseconds.ToString("0.000") + " ms a call over " + plans
                + " plans, " + roadChecks.ToString("0") + " road checks a plan, " + failed + " found nothing ("
                + (100f * failed / plans).ToString("0.0") + "%); over 60 s the planner drove " + (100f * byPlanner / frames).ToString("0") + "% of frames, "
                + (100f * forTarget / frames).ToString("0") + "% were left to the old block for a target with the road ending past it";
            Debug.Log(cost);
            Assert.LessOrEqual(milliseconds, 3.0, cost);
        }

        // The last leg to a target with road running on past it is the planner's too (Task 7b), and it still gets there: in
        // a real match, a bot picks up an order with the planner driving some of its last legs
        [UnityTest]
        public IEnumerator Planner_LastLegToAnOpenTarget_PlannerDrives_AndPicksUp()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
            yield return IntoMatch(1);
            BotDriver bot = BotOn(0);
            BallDriving scooter = ScooterIn(0);
            OrderHandler handler = OrderSync.HandlerIn(0);
            yield return UntilPlannerDrives(bot, scooter, 30f);
            int lastLegFrames = 0, plannerLastLeg = 0, pickups = 0, held = handler.HeldCount;
            for (float until = Time.realtimeSinceStartup + 120f; Time.realtimeSinceStartup < until && (pickups < 2 || plannerLastLeg == 0); )
            {
                yield return null;
                if (bot.OnLastLeg)
                {
                    lastLegFrames++;
                    if (bot.PlannerDriving)
                        plannerLastLeg++;
                }
                if (handler.HeldCount > held)
                    pickups++;
                held = handler.HeldCount;
            }
            string seen = "last-leg frames " + lastLegFrames + ", the planner drove " + plannerLastLeg + ", pickups " + pickups;
            Debug.Log("Last leg: " + seen);
            Assert.Greater(plannerLastLeg, 0, "the planner drove the last leg: " + seen);
            Assert.GreaterOrEqual(pickups, 1, "it still picked up: " + seen);
        }

        /// <summary>
        /// The streets' widths where the bots drive (Task 7b): for every 20th moving bot sample of the match recordings named
        /// by DOA_WIDTHS (files separated by ';'), the Scooter NavMesh to either side, square to the way it was going, and
        /// what each edge is (W water, S a wall that stops it, O open). Writes the first file's name + ".widths.txt". The
        /// NavMesh stops the agent's radius short of a kerb or wall. Only runs with DOA_WIDTHS set
        /// </summary>
        [UnityTest]
        public IEnumerator Road_Widths_WhereTheBotsDrive()
        {
            string files = System.Environment.GetEnvironmentVariable("DOA_WIDTHS");
            if (string.IsNullOrEmpty(files))
                Assert.Ignore("set DOA_WIDTHS to bench match files to measure the streets");
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            BotDriver.UsePlanner = true; // the Hard drivers: Normal, the default, has no planner
            yield return IntoMatch(1);
            // the domain reloaded entering Play Mode: read the switch again
            files = System.Environment.GetEnvironmentVariable("DOA_WIDTHS");
            NavMeshQueryFilter filter = ScooterFilter();
            var text = new System.Text.StringBuilder("x z left right leftKind rightKind\n");
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            int n = 0;
            foreach (string file in files.Split(';'))
                foreach (string row in System.IO.File.ReadLines(file))
                {
                    string[] f = row.Split(',');
                    if (f[0] != "s" || f.Length < 9 || n++ % 20 != 0)
                        continue;
                    Vector3 p = new Vector3(float.Parse(f[4], culture), float.Parse(f[5], culture), float.Parse(f[6], culture));
                    Vector3 v = new Vector3(float.Parse(f[7], culture), 0f, float.Parse(f[8], culture));
                    if (v.magnitude < 8f || !NavMesh.SamplePosition(p, out NavMeshHit here, 2f, filter))
                        continue;
                    Vector3 right = Vector3.Cross(Vector3.up, v.normalized);
                    text.Append(here.position.x.ToString("0.0", culture)).Append(' ').Append(here.position.z.ToString("0.0", culture));
                    foreach (float side in new[] { -1f, 1f })
                    {
                        bool hit = NavMesh.Raycast(here.position, here.position + right * side * 40f, out NavMeshHit edge, filter);
                        text.Append(' ').Append(hit ? edge.distance.ToString("0.00", culture) : "40");
                    }
                    foreach (float side in new[] { -1f, 1f })
                    {
                        bool hit = NavMesh.Raycast(here.position, here.position + right * side * 40f, out NavMeshHit edge, filter);
                        text.Append(' ').Append(!hit ? "-" : BotDriver.WaterPast(edge) ? "W" : BotDriver.StopsAt(edge) ? "S" : "O");
                    }
                    text.Append('\n');
                }
            System.IO.File.WriteAllText(files.Split(';')[0] + ".widths.txt", text.ToString());
            Assert.Pass("written " + files.Split(';')[0] + ".widths.txt");
        }
    }
}
