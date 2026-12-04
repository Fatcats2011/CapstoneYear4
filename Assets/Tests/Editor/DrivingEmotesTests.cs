using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DoA.Tests
{
    /// <summary>
    /// The driving moves, the ones that come by themselves while a ghost just drives: when (DrivingEmoteRules), what each
    /// player's PlayerEmotes asks for as it is polled (Tick) and on which side, and that GhostEmotes turns a move to the
    /// side asked for. Players are made as PlayerEmotesTests makes them; chances are pinned with a roll that always comes
    /// up (or never does)
    /// </summary>
    public class DrivingEmotesTests
    {
        const float DT = 0.1f;

        readonly TestObjects objects = new TestObjects();
        static bool matchOn;

        static bool Match() { return matchOn; }

        /// <summary>A random whose every roll is the same number: 0 comes up under any chance, 0.999 under none</summary>
        sealed class Rolls : System.Random
        {
            readonly double value;
            public Rolls(double value) { this.value = value; }
            protected override double Sample() { return value; }
            public override double NextDouble() { return value; }
            public override int Next(int maxValue) { return 0; }
        }

        [SetUp]
        public void SetUp()
        {
            matchOn = true;
            PlayerEmotes.MatchOn = Match;
            PlayerInstantiate.instance = objects.Add<PlayerInstantiate>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (PlayerEmotes player in Object.FindObjectsOfType<PlayerEmotes>(true))
                player.OnDisable();
            PlayerEmotes.MatchOn = null;
            HouseRules.Playing = HouseRules.Normal;
            PlayerInstantiate.instance = null;
            objects.DestroyAll();
        }

        // A player in the next free seat, on the ground at a place, facing +z, with their emotes on; every chance comes up
        PlayerEmotes NewPlayer(string name, Vector3 at, double roll = 0.0)
        {
            GameObject player = objects.NewGameObject(name);
            PlayerInstantiate.Instance.Roster.JoinLocal(player.AddComponent<PlayerInput>());
            GameObject control = new GameObject("Control");
            control.transform.SetParent(player.transform);
            OrderHandler handler = control.AddComponent<OrderHandler>();
            handler.ball = control.AddComponent<BallDriving>();
            handler.ball.grounded = true;
            control.transform.position = at;
            PlayerEmotes emotes = PlayerEmotes.Attach(player);
            emotes.Random = new Rolls(roll);
            emotes.OnEnable(); // Edit Mode: nothing switches it on
            return emotes;
        }

        static void Hold(PlayerEmotes player, Constants.OrderValue value = Constants.OrderValue.Easy)
        {
            Order order = player.Handler.gameObject.AddComponent<Order>();
            order.value = value;
            player.Handler.order1 = order;
        }

        // Drives it forward at a speed for a while, turning at a rate (degrees a second, + its right)
        static void Drive(PlayerEmotes player, float speed, float seconds, float turn = 0f)
        {
            Transform t = player.Handler.transform;
            for (float time = 0f; time < seconds - 1e-4f; time += DT)
            {
                t.rotation = Quaternion.AngleAxis(turn * DT, Vector3.up) * t.rotation;
                t.position += t.forward * (speed * DT);
                player.Tick(DT);
            }
        }

        // Several players driven at once, each at its own velocity (no turning), for a number of frames
        static void DriveAll(int frames, params (PlayerEmotes player, Vector3 velocity)[] players)
        {
            for (int i = 0; i < frames; i++)
            {
                foreach (var p in players)
                    p.player.Handler.transform.position += p.velocity * DT;
                foreach (var p in players)
                    p.player.Tick(DT);
            }
        }

        // ---- DrivingEmoteRules ----

        [Test]
        public void YawRate_PlusTurningRight_FlatPerSecond()
        {
            Vector3 right = Quaternion.AngleAxis(10f, Vector3.up) * Vector3.forward;
            Assert.AreEqual(100f, DrivingEmoteRules.YawRate(Vector3.forward, right, 0.1f), 1e-3f, "10 degrees right in 0.1 s");
            Assert.AreEqual(-100f, DrivingEmoteRules.YawRate(right, Vector3.forward, 0.1f), 1e-3f, "back left");
            Assert.AreEqual(100f, DrivingEmoteRules.YawRate(Vector3.forward + Vector3.up, right, 0.1f), 1e-3f, "height ignored");
            Assert.AreEqual(0f, DrivingEmoteRules.YawRate(Vector3.forward, right, 0f), "no time");
            Assert.AreEqual(0f, DrivingEmoteRules.YawRate(Vector3.up, right, 0.1f), "no heading");
        }

        [Test]
        public void TurnSide_HardTurnsOnly_ADriftItsOwnWay_NothingSlow()
        {
            Assert.AreEqual(1, DrivingEmoteRules.TurnSide(DrivingEmoteRules.TURN_RATE, 10f, false, false));
            Assert.AreEqual(-1, DrivingEmoteRules.TurnSide(-DrivingEmoteRules.TURN_RATE, 10f, false, false));
            Assert.AreEqual(0, DrivingEmoteRules.TurnSide(DrivingEmoteRules.TURN_RATE - 1f, 10f, false, false), "a gentle bend");
            Assert.AreEqual(-1, DrivingEmoteRules.TurnSide(30f, 10f, true, false), "a left drift, whatever the heading does");
            Assert.AreEqual(1, DrivingEmoteRules.TurnSide(0f, 10f, true, true), "a right drift");
            Assert.AreEqual(0, DrivingEmoteRules.TurnSide(200f, DrivingEmoteRules.MOVING_SPEED - 0.1f, true, true), "too slow");
        }

        [Test]
        public void StraightSteadyDriving_TheirLines()
        {
            Assert.IsTrue(DrivingEmoteRules.Straight(DrivingEmoteRules.STRAIGHT_RATE - 1f, DrivingEmoteRules.CRUISE_SPEED));
            Assert.IsFalse(DrivingEmoteRules.Straight(DrivingEmoteRules.STRAIGHT_RATE, DrivingEmoteRules.CRUISE_SPEED), "bending");
            Assert.IsFalse(DrivingEmoteRules.Straight(0f, DrivingEmoteRules.CRUISE_SPEED - 0.1f), "too slow to cruise");
            Assert.IsTrue(DrivingEmoteRules.Steady(DrivingEmoteRules.TURN_RATE - 1f, false));
            Assert.IsFalse(DrivingEmoteRules.Steady(-DrivingEmoteRules.TURN_RATE, false), "turning hard");
            Assert.IsFalse(DrivingEmoteRules.Steady(0f, true), "boosting");
            Assert.IsTrue(DrivingEmoteRules.Driving(DrivingEmoteRules.MOVING_SPEED, true));
            Assert.IsFalse(DrivingEmoteRules.Driving(DrivingEmoteRules.MOVING_SPEED, false), "in the air");
            Assert.IsFalse(DrivingEmoteRules.Driving(DrivingEmoteRules.MOVING_SPEED - 0.1f, true), "crawling");
        }

        [Test]
        public void ForAndDue_AtTheFirstMoment_ThenEverySoOften_OrOnce()
        {
            Assert.AreEqual(0.3f, DrivingEmoteRules.For(0.2f, true, 0.1f), 1e-6f);
            Assert.AreEqual(0f, DrivingEmoteRules.For(5f, false, 0.1f));

            Assert.IsFalse(DrivingEmoteRules.Due(2.3f, 2.4f, 2.5f, 6f));
            Assert.IsTrue(DrivingEmoteRules.Due(2.4f, 2.5f, 2.5f, 6f), "the first");
            Assert.IsFalse(DrivingEmoteRules.Due(2.5f, 8.4f, 2.5f, 6f) && DrivingEmoteRules.Due(2.5f, 2.6f, 2.5f, 6f), "not between");
            Assert.IsTrue(DrivingEmoteRules.Due(8.4f, 8.5f, 2.5f, 6f), "the next, 6 s on");
            Assert.IsTrue(DrivingEmoteRules.Due(0.3f, 0.4f, 0.35f, 0f), "once");
            Assert.IsFalse(DrivingEmoteRules.Due(0.4f, 99f, 0.35f, 0f), "and never again");
            Assert.IsTrue(DrivingEmoteRules.Due(0f, 0.4f, 0.35f, 0f), "from the start in one frame");
        }

        [Test]
        public void Roll_UnderTheChance()
        {
            Assert.IsTrue(DrivingEmoteRules.Roll(0.0, 0.4f));
            Assert.IsTrue(DrivingEmoteRules.Roll(0.39, 0.4f));
            Assert.IsFalse(DrivingEmoteRules.Roll(0.41, 0.4f));
            Assert.IsFalse(DrivingEmoteRules.Roll(0.0, 0f), "never at no chance");
        }

        [Test]
        public void Landed_OnTheGroundAfterLongEnoughInTheAir()
        {
            Assert.IsTrue(DrivingEmoteRules.Landed(DrivingEmoteRules.LAND_AIR, true));
            Assert.IsFalse(DrivingEmoteRules.Landed(DrivingEmoteRules.LAND_AIR - 0.01f, true), "a hop");
            Assert.IsFalse(DrivingEmoteRules.Landed(2f, false), "still flying");
        }

        [Test]
        public void SideOfBesideSameWay_Flat()
        {
            Assert.AreEqual(1, DrivingEmoteRules.SideOf(Vector3.forward, new Vector3(2f, 5f, -3f)), "to its right, behind and above");
            Assert.AreEqual(-1, DrivingEmoteRules.SideOf(Vector3.forward, new Vector3(-1f, 0f, 4f)), "to its left, ahead");
            Assert.AreEqual(0, DrivingEmoteRules.SideOf(Vector3.forward, new Vector3(0f, 0f, -4f)), "dead behind");
            Assert.AreEqual(1, DrivingEmoteRules.SideOf(Vector3.right, new Vector3(0f, 0f, -1f)), "facing +x, -z is its right");

            Assert.IsTrue(DrivingEmoteRules.Beside(Vector3.forward, new Vector3(3f, 0f, 1f)));
            Assert.IsTrue(DrivingEmoteRules.Beside(Vector3.forward, new Vector3(-3f, 0f, -1.5f)));
            Assert.IsFalse(DrivingEmoteRules.Beside(Vector3.forward, new Vector3(1f, 0f, 3f)), "ahead");
            Assert.IsFalse(DrivingEmoteRules.Beside(Vector3.forward, new Vector3(1f, 0f, -3f)), "behind");

            Assert.IsTrue(DrivingEmoteRules.SameWay(new Vector3(0f, 0f, 10f), new Vector3(3f, 0f, 9f)));
            Assert.IsFalse(DrivingEmoteRules.SameWay(new Vector3(0f, 0f, 10f), new Vector3(0f, 0f, -10f)), "head on");
            Assert.IsFalse(DrivingEmoteRules.SameWay(new Vector3(0f, 0f, 10f), new Vector3(0f, 0f, 2f)), "one crawling");
        }

        [Test]
        public void NearMiss_PassedItsNearestCloseAndFast()
        {
            Assert.IsTrue(DrivingEmoteRules.NearMiss(true, false, DrivingEmoteRules.NEAR_MISS_METRES, DrivingEmoteRules.NEAR_MISS_SPEED));
            Assert.IsFalse(DrivingEmoteRules.NearMiss(true, true, 1f, 20f), "still closing in");
            Assert.IsFalse(DrivingEmoteRules.NearMiss(false, false, 1f, 20f), "never was");
            Assert.IsFalse(DrivingEmoteRules.NearMiss(true, false, DrivingEmoteRules.NEAR_MISS_METRES + 0.1f, 20f), "a wide berth");
            Assert.IsFalse(DrivingEmoteRules.NearMiss(true, false, 1f, DrivingEmoteRules.NEAR_MISS_SPEED - 0.1f), "a slow brush");
        }

        [Test]
        public void Free_AfterAQuietSpell_OrCuttingIntoACalmerDrivingMove()
        {
            Assert.IsTrue(DrivingEmoteRules.Free(GhostAction.Cruise, DrivingEmoteRules.QUIET_SECONDS, null));
            Assert.IsFalse(DrivingEmoteRules.Free(GhostAction.Cruise, DrivingEmoteRules.QUIET_SECONDS - 0.1f, null), "too soon");
            Assert.IsTrue(DrivingEmoteRules.Free(GhostAction.TurnLean, 0f, GhostAction.Cruise), "a lean cuts into a cruise");
            Assert.IsTrue(DrivingEmoteRules.Free(GhostAction.LookBack, 0f, GhostAction.ParcelCheck));
            Assert.IsFalse(DrivingEmoteRules.Free(GhostAction.Cruise, 99f, GhostAction.TurnLean), "not into a lean");
            Assert.IsFalse(DrivingEmoteRules.Free(GhostAction.TurnLean, 99f, GhostAction.Bored), "nor into any other emote");
            Assert.IsFalse(DrivingEmoteRules.Free(GhostAction.TurnLean, 99f, GhostAction.WallBump));
        }

        [Test]
        public void Ambient_TheFiveThatWaitForQuiet()
        {
            GhostAction[] ambient = { GhostAction.TurnLean, GhostAction.LookBack, GhostAction.SideGlance, GhostAction.Cruise, GhostAction.ParcelCheck };
            foreach (GhostAction action in System.Enum.GetValues(typeof(GhostAction)))
            {
                Assert.AreEqual(System.Array.IndexOf(ambient, action) >= 0, DrivingEmoteRules.Ambient(action), action.ToString());
                if (DrivingEmoteRules.Ambient(action))
                    Assert.Less(GhostEmoteRules.Priority(action), GhostEmoteRules.Priority(GhostAction.Bored), action + " under every emote");
            }
            Assert.Greater(GhostEmoteRules.Priority(GhostAction.Landing), GhostEmoteRules.Priority(GhostAction.Wheee), "a landing ends a Wheee");
            Assert.Less(GhostEmoteRules.Priority(GhostAction.Landing), GhostEmoteRules.Priority(GhostAction.WallBump));
            Assert.Less(GhostEmoteRules.Priority(GhostAction.NearMiss), GhostEmoteRules.Priority(GhostAction.HoldYourHat), "not into a boost's");
        }

        // ---- PlayerEmotes: the poll ----

        [Test]
        public void Tick_LongFastStraight_CruiseAtTwoAndAHalfSeconds_NotBefore_ThenEverySix()
        {
            // Its measured speed takes a few frames to pass CRUISE_SPEED from a standing start: the straight counts from then
            PlayerEmotes player = NewPlayer("Player 1", Vector3.zero);
            Drive(player, 20f, 2.4f);
            Assert.AreEqual(0, player.AskCount, "2.4 s");
            Drive(player, 20f, 0.8f);
            Assert.AreEqual(GhostAction.Cruise, player.Asked);
            Assert.AreEqual(1, player.AskCount);
            Drive(player, 20f, 5f);
            Assert.AreEqual(1, player.AskCount, "not again within 6 s");
            Drive(player, 20f, 1.2f);
            Assert.AreEqual(2, player.AskCount, "6 s on");
        }

        [Test]
        public void Tick_ChanceNeverComesUp_NoDrivingMoves()
        {
            PlayerEmotes player = NewPlayer("Player 1", Vector3.zero, 0.999);
            Drive(player, 20f, 20f);
            Drive(player, 12f, 3f, 120f);
            Assert.AreEqual(0, player.AskCount);
        }

        [Test]
        public void Tick_Boosting_NoCruise_SlowNoCruise()
        {
            PlayerEmotes player = NewPlayer("Player 1", Vector3.zero);
            player.Handler.ball.boosting = true;
            Drive(player, 20f, 4f);
            Assert.AreEqual(0, player.AskCount, "boosting");

            PlayerEmotes slow = NewPlayer("Player 2", new Vector3(100f, 0f, 0f));
            Drive(slow, DrivingEmoteRules.CRUISE_SPEED - 3f, 10f);
            Assert.AreEqual(0, slow.AskCount, "too slow to cruise");
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void Tick_HardTurn_LeansIntoItsSide_OnceAQuietSpellHasPassed(float way)
        {
            PlayerEmotes player = NewPlayer("Player 1", Vector3.zero);
            // A quiet spell first, too slow to cruise
            Drive(player, 12f, DrivingEmoteRules.QUIET_SECONDS + 0.2f);
            Assert.AreEqual(0, player.AskCount);
            Drive(player, 12f, 0.7f, way * 120f);
            Assert.AreEqual(GhostAction.TurnLean, player.Asked);
            Assert.AreEqual(way, player.AskedSide, "into the turn");
            Assert.Greater(way * player.YawRate, DrivingEmoteRules.TURN_RATE);
            Drive(player, 12f, 2f, way * 120f);
            Assert.AreEqual(1, player.AskCount, "once a turn");
        }

        [Test]
        public void Tick_HardTurnTooSoon_NoLean()
        {
            PlayerEmotes player = NewPlayer("Player 1", Vector3.zero);
            Drive(player, 12f, 1f);
            Drive(player, 12f, 1f, 120f);
            Assert.AreEqual(0, player.AskCount, "nothing has been quiet long enough");
        }

        [Test]
        public void Tick_Drifting_LeansTheDriftsWay()
        {
            PlayerEmotes player = NewPlayer("Player 1", Vector3.zero);
            Drive(player, 12f, DrivingEmoteRules.QUIET_SECONDS + 0.2f);
            player.Handler.ball.drifting = true;
            player.Handler.ball.driftDirection = -1;
            Drive(player, 12f, 0.5f, 20f);
            Assert.AreEqual(GhostAction.TurnLean, player.Asked);
            Assert.AreEqual(-1f, player.AskedSide, "its left: the drift's way");
        }

        [Test]
        public void Tick_LandingAfterAJumpWhileDriving()
        {
            PlayerEmotes player = NewPlayer("Player 1", Vector3.zero);
            Drive(player, 12f, 0.5f);
            player.Handler.ball.grounded = false;
            Drive(player, 12f, 0.6f);
            Assert.AreEqual(0, player.AskCount, "in the air (no rise: no Wheee)");
            player.Handler.ball.grounded = true;
            Drive(player, 12f, DT);
            Assert.AreEqual(GhostAction.Landing, player.Asked);

            // A short hop doesn't
            player.Handler.ball.grounded = false;
            Drive(player, 12f, 0.3f);
            player.Handler.ball.grounded = true;
            Drive(player, 12f, DT);
            Assert.AreEqual(1, player.AskCount, "a hop");
        }

        [TestCase(2f, 1f)]
        [TestCase(-2f, -1f)]
        public void Tick_RivalBehind_HoldingNothing_LooksBackOverThatShoulder(float x, float side)
        {
            PlayerEmotes player = NewPlayer("Player 1", Vector3.zero);
            PlayerEmotes rival = NewPlayer("Player 2", new Vector3(x, 0f, -8f), 0.999);
            // Its first moment (0.8 s) comes before a quiet spell has passed: the next, 5 s on, plays
            DriveAll(20, (player, new Vector3(0f, 0f, 10f)), (rival, new Vector3(0f, 0f, 10f)));
            Assert.AreEqual(0, player.AskCount, "not before a quiet spell");
            DriveAll(44, (player, new Vector3(0f, 0f, 10f)), (rival, new Vector3(0f, 0f, 10f)));
            Assert.AreEqual(GhostAction.LookBack, player.Asked);
            Assert.AreEqual(side, player.AskedSide, "over the shoulder it is behind");
            Assert.AreEqual(0, rival.AskCount, "the rival's rolls never come up");
        }

        [Test]
        public void Tick_RivalBehind_Carrying_NoLookBack()
        {
            PlayerEmotes player = NewPlayer("Player 1", Vector3.zero);
            PlayerEmotes rival = NewPlayer("Player 2", new Vector3(0f, 0f, -11f), 0.999);
            Hold(player);
            DriveAll(40, (player, new Vector3(0f, 0f, 10f)), (rival, new Vector3(0f, 0f, 10f)));
            Assert.AreEqual(0, player.AskedFor(GhostAction.LookBack), "a carrier's looks are SideEye's");
            Assert.AreEqual(GhostAction.SideEye, player.Asked);
        }

        [TestCase(-3f, -1f)]
        [TestCase(3f, 1f)]
        public void Tick_RivalAlongsideGoingTheSameWay_GlancesAtThem(float x, float side)
        {
            PlayerEmotes player = NewPlayer("Player 1", Vector3.zero);
            PlayerEmotes rival = NewPlayer("Player 2", new Vector3(x, 0f, 0.5f), 0.999);
            // Its first moment comes before a quiet spell has passed: the next, 4 s on, plays
            DriveAll(55, (player, new Vector3(0f, 0f, 10f)), (rival, new Vector3(0f, 0f, 10f)));
            Assert.AreEqual(GhostAction.SideGlance, player.Asked);
            Assert.AreEqual(side, player.AskedSide, "towards the rival");
        }

        [Test]
        public void Tick_NearMiss_FlinchesAtTheSideItPassedOn()
        {
            PlayerEmotes player = NewPlayer("Player 1", Vector3.zero);
            // Head on, 1.5 m to its right, 20 m/s against each other: they pass at half a second
            PlayerEmotes rival = NewPlayer("Player 2", new Vector3(1.5f, 0f, 10f), 0.999);
            rival.Handler.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            DriveAll(16, (player, new Vector3(0f, 0f, 10f)), (rival, new Vector3(0f, 0f, -10f)));
            Assert.AreEqual(GhostAction.NearMiss, player.Asked);
            Assert.AreEqual(1f, player.AskedSide, "its right");
            Assert.AreEqual(1, player.AskedFor(GhostAction.NearMiss), "once");
        }

        [Test]
        public void Tick_CarryingAlone_ChecksTheParcelAtFour_ThenEveryEight_NotTheGoldenOne()
        {
            PlayerEmotes player = NewPlayer("Player 1", Vector3.zero);
            Hold(player);
            Drive(player, 12f, 3.9f);
            Assert.AreEqual(0, player.AskCount);
            Drive(player, 12f, 0.2f);
            Assert.AreEqual(GhostAction.ParcelCheck, player.Asked);
            Drive(player, 12f, 8f);
            Assert.AreEqual(2, player.AskedFor(GhostAction.ParcelCheck));

            PlayerEmotes golden = NewPlayer("Player 2", new Vector3(100f, 0f, 0f));
            Hold(golden, Constants.OrderValue.Golden);
            Drive(golden, 12f, 10f);
            Assert.AreEqual(0, golden.AskedFor(GhostAction.ParcelCheck), "TreasureHold is the golden order's");
        }

        [Test]
        public void Tick_OutsideAMatch_NoDrivingMoves()
        {
            PlayerEmotes player = NewPlayer("Player 1", Vector3.zero);
            matchOn = false;
            Drive(player, 20f, 10f);
            Drive(player, 12f, 2f, 120f);
            Assert.AreEqual(0, player.AskCount);
        }

        // ---- GhostEmotes: the side asked for ----

        [TestCase(1f)]
        [TestCase(-1f)]
        public void Play_WithASide_TurnsThatWay(float way)
        {
            Animator animator = Ghost();
            GhostEmotes emotes = GhostEmotes.On(animator, new System.Random(3));
            GhostRig rig = emotes.Rig;
            Vector3 right = rig.Right;
            foreach (GhostMove move in GhostMoves.For(GhostAction.TurnLean))
            {
                emotes.Stop();
                Assert.IsTrue(emotes.Play(GhostAction.TurnLean, 1f, way), "plays");
                emotes.Step(emotes.Playing.Length * 0.6f);
                float lean = Vector3.Dot(rig.Head.position - rig.Torso.position, right);
                Assert.Greater(way * lean, 0.05f * rig.U, emotes.Playing.Name + " leans its way");
                emotes.Stop();
                SetCooldown(emotes, GhostAction.TurnLean);
            }
        }

        static void SetCooldown(GhostEmotes emotes, GhostAction action)
        {
            float[] cooldowns = (float[])typeof(GhostEmotes).GetField("cooldowns",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(emotes);
            cooldowns[(int)action] = 0f;
        }

        // A ghost's Animator over the bones the rig looks for (as GhostPropsTests makes one)
        Animator Ghost()
        {
            GameObject model = objects.NewGameObject("Player Model");
            Animator animator = model.AddComponent<Animator>();
            Transform armature = new GameObject("Armature.001").transform;
            armature.SetParent(model.transform, false);
            Transform torso = Bone("Torso", armature, new Vector3(0f, 1f, 0f));
            Bone("Head", torso, new Vector3(0f, 1f, 0f));
            Bone("Hand.Left", torso, new Vector3(-0.6f, 0.2f, 0.5f));
            Bone("Hand.Right", torso, new Vector3(0.6f, 0.2f, 0.5f));
            return animator;
        }

        static Transform Bone(string name, Transform parent, Vector3 at)
        {
            Transform bone = new GameObject(name).transform;
            bone.SetParent(parent, false);
            bone.localPosition = at;
            return bone;
        }
    }
}
