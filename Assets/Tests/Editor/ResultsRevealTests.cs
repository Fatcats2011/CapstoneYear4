using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// The results reveal (ResultsReveal) on the stage's prefab in an empty scene, with stand-in balls and a camera, its
    /// clock driven by hand: each card comes up at its player's beat and not before, every ball ends on its step, a close
    /// finish says TOO CLOSE TO CALL only while the finalists stand off, tied winners go up together, done comes once at
    /// the Hold beat, a player who leaves mid-reveal is skipped, reduced motion keeps the length with no push-in, and
    /// Stop gives every ball back as it was
    /// </summary>
    public class ResultsRevealTests
    {
        const float TICK = 0.125f; // exact in binary, so the clock lands on the beats' times
        const float NEAR = 0.05f;

        readonly TestObjects objects = new TestObjects();
        ResultsStage stage;
        Camera camera;
        ResultsAwardsView cards;
        RectTransform canvas;
        Rigidbody[] balls;
        ResultsReveal reveal;
        readonly List<int> arrivals = new List<int>();
        readonly Dictionary<int, float> arrivedAt = new Dictionary<int, float>();
        int dones;
        float doneAt;
        bool reduceMotion;

        [SetUp]
        public void SetUp()
        {
            ResultsStageSetup.EnsureBuilt();
            reduceMotion = Comfort.ReduceMotion;
            Comfort.ReduceMotion = false;
            GameObject made = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ResultsStageSetup.PREFAB));
            objects.Keep(made);
            stage = made.GetComponent<ResultsStage>();
            stage.Open();

            camera = objects.NewGameObject("Results Camera").AddComponent<Camera>();
            camera.gameObject.AddComponent<Animator>();
            camera.fieldOfView = 50f;
            camera.aspect = 16f / 9f;
        }

        [TearDown]
        public void TearDown()
        {
            if (reveal != null)
                reveal.Stop();
            Comfort.ReduceMotion = reduceMotion;
            if (stage != null)
                stage.Close();
            objects.DestroyAll();
            foreach (Handovers shows in Object.FindObjectsOfType<Handovers>())
                Object.DestroyImmediate(shows.gameObject);
            arrivals.Clear();
            arrivedAt.Clear();
            dones = 0;
        }

        // The cards over a 1920 x 1080 canvas, one per player, prepared (filled, nothing shown) as the results do
        void Cards(int[] scores, int[] places)
        {
            canvas = objects.NewGameObject("Canvas").AddComponent<RectTransform>();
            canvas.sizeDelta = new Vector2(1920, 1080);
            RectTransform box = new GameObject("Placement Text", typeof(RectTransform)).GetComponent<RectTransform>();
            box.SetParent(canvas, false);
            TMP_Text[] marks = new TMP_Text[scores.Length];
            for (int i = 0; i < marks.Length; i++)
            {
                marks[i] = new GameObject("Score " + i, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
                marks[i].transform.SetParent(box, false);
            }
            cards = ResultsAwardsView.Build(box, marks);
            cards.AwardsHeld = true;
            for (int i = 0; i < scores.Length; i++)
                cards.Prepare(i, i, places[i], "P" + (i + 1), "$" + scores[i]);
        }

        // A ball per player, standing about where the match left it (ball 1 already kinematic, as a remote one is)
        void Balls(int count)
        {
            balls = new Rigidbody[count];
            for (int i = 0; i < count; i++)
            {
                GameObject ball = objects.NewGameObject("Ball " + i);
                ball.transform.position = new Vector3(40f + 5f * i, 2f, 7f);
                ball.AddComponent<SphereCollider>();
                balls[i] = ball.AddComponent<Rigidbody>();
                balls[i].isKinematic = i == 1;
            }
        }

        RevealPlan Start(int[] scores, int[] places, System.Func<int, Rigidbody> ballOf = null)
        {
            Cards(scores, places);
            Balls(scores.Length);
            RevealPlan plan = RevealRules.Plan(GameMode.Standard, scores, places);
            reveal = ResultsReveal.Run(stage, camera, cards, plan, ballOf ?? (i => balls[i]), Arrived, Done);
            return plan;
        }

        void Arrived(int player)
        {
            arrivals.Add(player);
            arrivedAt[player] = reveal.Clock;
        }

        void Done()
        {
            dones++;
            doneAt = reveal.Clock;
        }

        // The reveal's clock to this time, a TICK at a time (a shorter last one to land on it)
        void Until(float time, System.Action eachTick = null)
        {
            while (reveal.Clock < time - 1e-4f)
            {
                reveal.Step(Mathf.Min(TICK, time - reveal.Clock));
                eachTick?.Invoke();
            }
        }

        static RevealBeat BeatOf(RevealPlan plan, RevealBeatKind kind)
        {
            return plan.Beats.First(beat => beat.Kind == kind);
        }

        static readonly int[] FOUR_SCORES = { 975, 420, 135, 60 };
        static readonly int[] FOUR_PLACES = { 1, 2, 3, 4 };

        [Test]
        public void FourPlayers_EachCardAppearsAtItsBeat_AndNotBefore()
        {
            RevealPlan plan = Start(FOUR_SCORES, FOUR_PLACES);
            Assert.AreEqual(2f, plan.Beats.First(b => b.Kind == RevealBeatKind.Reveal).At, "fourth place's beat (the plan as the spec has it)");

            for (int i = 0; i < 4; i++)
                Assert.IsFalse(cards.CardOf(i).activeSelf, "no card up as the stage opens: " + i);
            Until(1.9f);
            Assert.IsFalse(cards.CardOf(3).activeSelf, "fourth place's card waits for its beat");
            Until(2.9f);
            Assert.IsTrue(cards.CardOf(3).activeSelf, "fourth place's card is up");
            Assert.AreEqual("$60", cards.Money(3), "with its score");
            Assert.IsFalse(cards.CardOf(2).activeSelf, "third place's card waits for its own beat");
            Until(4.4f);
            Assert.IsTrue(cards.CardOf(2).activeSelf, "third place's card is up");

            Until(4.9f);
            Assert.IsFalse(cards.CardOf(0).activeSelf, "the finalists' cards wait for the stand-off");
            Assert.IsFalse(cards.CardOf(1).activeSelf);
            Until(6.4f);
            Assert.IsTrue(cards.CardOf(0).activeSelf, "the finalists' cards are up in the stand-off");
            Assert.IsTrue(cards.CardOf(1).activeSelf);
            Assert.AreEqual("", cards.Money(0), "the winner's score is hidden until the winner's beat");
            Assert.AreEqual("", cards.Money(1), "the runner-up's too");
            Until(6.5f);
            Assert.AreEqual("$975", cards.Money(0), "both scores show with the winner");
            Assert.AreEqual("$420", cards.Money(1));
        }

        [Test]
        public void BallsEndOnTheirSpots()
        {
            RevealPlan plan = Start(FOUR_SCORES, FOUR_PLACES);
            for (int i = 0; i < 4; i++)
            {
                Vector3 at = balls[i].transform.position;
                Assert.IsTrue(Enumerable.Range(0, 4).Any(spot => Vector3.Distance(at, stage.WaitingSpot(spot, 4)) < NEAR), "everyone waits in the row first: " + i + " at " + at);
            }

            Until(plan.Length);

            for (int i = 0; i < 4; i++)
                Assert.Less(Vector3.Distance(balls[i].transform.position, stage.StepSpot(plan.Spots[i])), NEAR, "ball " + i + " on its step");
            Until(plan.Length + 3f);
            for (int i = 0; i < 4; i++)
                Assert.Less(Vector3.Distance(balls[i].transform.position, stage.StepSpot(plan.Spots[i])), NEAR, "ball " + i + " stays on its step");
        }

        [Test]
        public void Close_ShowsTooCloseOnlyDuringTheStandOff()
        {
            RevealPlan plan = Start(new[] { 500, 480, 100, 50 }, FOUR_PLACES);
            Assert.IsTrue(plan.Close, "a close finish");
            RevealBeat standOff = BeatOf(plan, RevealBeatKind.StandOff);
            RevealBeat winner = BeatOf(plan, RevealBeatKind.Winner);
            List<string> wrong = new List<string>();
            bool seen = false;
            Until(plan.Length + 1f, () =>
            {
                bool during = reveal.Clock >= standOff.At && reveal.Clock < winner.At;
                bool shown = cards.TooCloseText.gameObject.activeSelf;
                seen |= shown;
                if (shown != during)
                    wrong.Add(reveal.Clock.ToString("F3") + (shown ? " shown" : " hidden"));
                if (cards.Crowned(0) != reveal.Clock >= winner.At)
                    wrong.Add(reveal.Clock.ToString("F3") + (cards.Crowned(0) ? " the winner's gold edge gives it away" : " the winner's card not gold"));
            });
            Assert.IsTrue(seen, "it shows");
            Assert.IsEmpty(wrong, "TOO CLOSE TO CALL from the stand-off (" + standOff.At + ") to the winner (" + winner.At + ")");

            reveal.Stop();
            reveal = null;
            TearDown();
            SetUp();
            plan = Start(FOUR_SCORES, FOUR_PLACES);
            Assert.IsFalse(plan.Close);
            Until(plan.Length, () => Assert.IsFalse(cards.TooCloseText.gameObject.activeSelf, "never when it isn't close: " + reveal.Clock));
        }

        [Test]
        public void TieForFirst_BothGoUpTogether()
        {
            int[] places = { 1, 1, 3, 4 };
            RevealPlan plan = Start(new[] { 500, 500, 100, 50 }, places);
            RevealBeat winner = BeatOf(plan, RevealBeatKind.Winner);

            Until(winner.At);
            Assert.IsFalse(arrivals.Contains(0) || arrivals.Contains(1), "neither winner up before the winner's beat");
            Until(winner.At + ResultsReveal.SINK / 2f);
            Assert.AreEqual(balls[0].transform.position.y, balls[1].transform.position.y, 0.001f, "both leave the row together");
            Assert.Less(balls[0].transform.position.y, stage.WaitingSpot(0, 4).y - 0.1f, "and sink out of it");
            Until(plan.Length);

            Assert.AreEqual(arrivedAt[0], arrivedAt[1], 0.001f, "both land together");
            Assert.AreEqual(winner.At + ResultsReveal.SINK + ResultsReveal.RISE, arrivedAt[0], TICK, "as the winners do, at once");
            Assert.AreEqual(0, plan.Spots[0].Step);
            Assert.AreEqual(0, plan.Spots[1].Step);
            for (int i = 0; i < 2; i++)
                Assert.Less(Vector3.Distance(balls[i].transform.position, stage.StepSpot(plan.Spots[i])), NEAR, "winner " + i + " on the top step");
            Assert.Greater(Vector3.Distance(balls[0].transform.position, balls[1].transform.position), 1.4f, "side by side");
        }

        [Test]
        public void TieForFirst_EveryWinnersCardTurnsGold_AtTheWinnerBeat()
        {
            RevealPlan plan = Start(new[] { 500, 500, 100, 50 }, new[] { 1, 1, 3, 4 });
            RevealBeat winner = BeatOf(plan, RevealBeatKind.Winner);
            List<string> wrong = new List<string>();
            Until(plan.Length + 1f, () =>
            {
                bool due = reveal.Clock >= winner.At;
                for (int i = 0; i < 4; i++)
                {
                    bool gold = cards.Crowned(i), should = due && i < 2;
                    if (gold != should)
                        wrong.Add(reveal.Clock.ToString("F3") + " card " + i + (gold ? " gold" : " not gold"));
                }
            });
            Assert.IsEmpty(wrong, "both tied winners' cards gold from the winner's beat (" + winner.At + "), neither before, nobody else");
        }

        [Test]
        public void WaitingRow_TheSameOnEveryMachine_AndNotTheFinishingOrder()
        {
            Start(FOUR_SCORES, FOUR_PLACES);
            int[] first = (int[])reveal.Row.Clone();
            reveal.Stop();
            reveal = null;
            TearDown();
            SetUp();
            Start(FOUR_SCORES, FOUR_PLACES);
            CollectionAssert.AreEqual(first, reveal.Row, "the same scores, the same row");
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, first, "everyone has a spot");

            // Read along the row, left to right: the finishing order (either way) would give the result away
            int[] alongRow = Enumerable.Range(0, 4).OrderBy(player => first[player]).ToArray();
            bool rising = true, falling = true;
            for (int k = 1; k < 4; k++)
            {
                rising &= FOUR_PLACES[alongRow[k]] >= FOUR_PLACES[alongRow[k - 1]];
                falling &= FOUR_PLACES[alongRow[k]] <= FOUR_PLACES[alongRow[k - 1]];
            }
            Assert.IsFalse(rising || falling, "the row isn't the finishing order: " + string.Join(",", alongRow));
        }

        // The roaming spotlights lit now
        Light[] RoamLit()
        {
            return stage.GetComponentsInChildren<Light>(true).Where(l => l.name.StartsWith("Roam Light") && l.enabled && l.intensity > 0f).ToArray();
        }

        // Whether a lit roaming spotlight points at this ghost (its ball within half a metre of the light's line)
        bool LitOn(int player)
        {
            Vector3 at = balls[player].transform.position;
            return RoamLit().Any(l => Vector3.Cross(l.transform.forward, at - l.transform.position).magnitude < 0.5f
                                      && Vector3.Dot(l.transform.forward, at - l.transform.position) > 0f);
        }

        [TestCase(new[] { 500, 300, 300, 50 }, new[] { 1, 2, 2, 4 }, TestName = "ThreeWayStandOff_LoneWinner_TwoTiedSecond")]
        [TestCase(new[] { 400, 400, 400, 50 }, new[] { 1, 1, 1, 4 }, TestName = "ThreeWayStandOff_ThreeTiedFirst")]
        [TestCase(new[] { 400, 400, 400, 400 }, new[] { 1, 1, 1, 1 }, TestName = "FourWayStandOff_FourTiedFirst")]
        public void StandOff_EveryGhostHasItsOwnLight_ThenTheWinnersKeepTheirs(int[] scores, int[] places)
        {
            RevealPlan plan = Start(scores, places);
            RevealBeat standOff = BeatOf(plan, RevealBeatKind.StandOff);
            RevealBeat winner = BeatOf(plan, RevealBeatKind.Winner);
            CollectionAssert.AreEquivalent(standOff.Who, plan.StandOff);

            Until(winner.At - 0.05f); // the lights hold, each on its own ghost
            foreach (int player in standOff.Who)
                Assert.IsTrue(LitOn(player), "stand-off ghost " + player + " has a light on it");
            Assert.AreEqual(standOff.Who.Length, RoamLit().Length, "one light each");

            foreach (float after in new[] { 0.05f, winner.Length / 2f, winner.Length + 0.5f })
            {
                Until(winner.At + after);
                foreach (int player in standOff.Who)
                {
                    bool won = places[player] == 1;
                    Assert.AreEqual(won, LitOn(player), (won ? "winner " : "runner-up ") + player + (won ? " keeps its light" : "'s light goes out") + " at +" + after);
                }
                Assert.AreEqual(plan.Winners.Length, RoamLit().Length, "a light on each winner, no others, at +" + after);
            }
        }

        [Test]
        public void Done_OnlyAtHold_AndArrivedOncePerPlayer()
        {
            RevealPlan plan = Start(FOUR_SCORES, FOUR_PLACES);
            Until(plan.Length - 0.01f);
            Assert.IsFalse(reveal.Done);
            Assert.AreEqual(0, dones, "not done before the Hold beat");
            Assert.IsTrue(cards.AwardsHeld, "the awards wait");

            Until(plan.Length);
            Assert.IsTrue(reveal.Done);
            Assert.AreEqual(1, dones);
            Assert.AreEqual(plan.Length, doneAt, 0.001f);
            Assert.IsFalse(cards.AwardsHeld, "the awards fill in at the Hold beat");

            Until(plan.Length + 5f);
            Assert.AreEqual(1, dones, "done once");
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, arrivals, "each ghost arrives once");
            Assert.AreEqual(3, arrivals[0], "last place first");
            Assert.AreEqual(2, arrivals[1]);
            Assert.AreEqual(0, arrivals[2], "the winner before the runner-up");
        }

        [Test]
        public void ALeaverMidReveal_IsSkipped()
        {
            const int LEAVER = 2; // third place, revealed at 3.5 s
            RevealPlan plan = null;
            plan = Start(FOUR_SCORES, FOUR_PLACES, i => i == LEAVER && reveal != null && reveal.Clock >= 3f ? null : balls[i]);

            Until(3f);
            Object.DestroyImmediate(balls[LEAVER].gameObject); // their scooter goes with them
            Assert.DoesNotThrow(() => Until(plan.Length));

            Assert.IsTrue(reveal.Done, "the reveal ends");
            Assert.AreEqual(plan.Length, doneAt, 0.001f, "on time");
            Assert.AreEqual(1, dones);
            CollectionAssert.AreEquivalent(new[] { 0, 1, 3 }, arrivals, "the leaver never arrives");
            Assert.DoesNotThrow(() => reveal.Stop());
        }

        // A leaver online: the live lookup (ScoreManager's handlers) is rebuilt in seat order, one shorter, so every index
        // after theirs moves down one. The results hold each place's ball from the start (ResultsMenu.Held)
        List<Rigidbody> live;
        System.Func<int, Rigidbody> HeldBalls(int count)
        {
            live = balls.ToList();
            return ResultsMenu.Held(count, i => i < live.Count ? live[i] : null);
        }

        void LeaveAndShift(int leaver)
        {
            Object.DestroyImmediate(balls[leaver].gameObject); // their scooter goes with them
            live.RemoveAt(leaver);
        }

        [Test]
        public void ALeaverWhoShiftsTheLookup_EveryoneElseStillLandsOnTheirOwnStep()
        {
            const int LEAVER = 1; // second place, in the stand-off
            Cards(FOUR_SCORES, FOUR_PLACES);
            Balls(4);
            RevealPlan plan = RevealRules.Plan(GameMode.Standard, FOUR_SCORES, FOUR_PLACES);
            reveal = ResultsReveal.Run(stage, camera, cards, plan, HeldBalls(4), Arrived, Done);

            Until(1f);
            LeaveAndShift(LEAVER);
            List<string> wrong = new List<string>();
            Until(plan.Length + 1f, () =>
            {
                for (int a = 0; a < 4; a++)
                    for (int b = a + 1; b < 4; b++)
                        if (a != LEAVER && b != LEAVER && Vector3.Distance(balls[a].transform.position, balls[b].transform.position) < 0.5f)
                            wrong.Add(reveal.Clock.ToString("F3") + " balls " + a + " and " + b + " in one place");
            });

            Assert.IsTrue(reveal.Done, "the reveal ends");
            CollectionAssert.AreEquivalent(new[] { 0, 2, 3 }, arrivals, "everyone who stayed arrives, as themselves; the leaver never");
            foreach (int i in new[] { 0, 2, 3 })
                Assert.Less(Vector3.Distance(balls[i].transform.position, stage.StepSpot(plan.Spots[i])), NEAR, "place " + i + " on its own step");
            Assert.IsEmpty(wrong.Take(5), "no ball written to another's spot");
        }

        [Test]
        public void ALeaverBeforeTheirBeat_HasNoCardAndNoCount_AndACardAlreadyUpStays()
        {
            int[] scores = { 500, 480, 100, 50 }; // close: the stand-off counts 0 and 1 up together
            Cards(scores, FOUR_PLACES);
            Balls(4);
            RevealPlan plan = RevealRules.Plan(GameMode.Standard, scores, FOUR_PLACES);
            Assert.IsTrue(plan.Close);
            reveal = ResultsReveal.Run(stage, camera, cards, plan, HeldBalls(4), Arrived, Done);
            RevealBeat fourth = plan.Beats.First(b => b.Kind == RevealBeatKind.Reveal && b.Who.Contains(3));

            Until(fourth.At + ResultsReveal.ROAM + 0.2f);
            Assert.IsTrue(cards.CardOf(3).activeSelf, "fourth place's card is up");
            LeaveAndShift(3);  // after their beat: the card stays
            LeaveAndShift(1);  // before theirs (the stand-off): no card, no count
            bool counted = false, closeShown = false, leaverUp = false;
            Until(plan.Length + 1f, () =>
            {
                leaverUp |= cards.CardOf(1).activeSelf;
                closeShown |= cards.TooCloseText.gameObject.activeSelf;
                counted |= cards.Counting;
            });

            Assert.IsFalse(leaverUp, "the leaver's card never comes up");
            Assert.IsFalse(counted, "no score counts up against a leaver");
            Assert.IsFalse(closeShown, "nobody left to stand off against: no TOO CLOSE TO CALL");
            Assert.IsTrue(cards.CardOf(3).activeSelf, "a card already up when its player left stays up");
            Assert.IsTrue(cards.CardOf(0).activeSelf && cards.CardOf(2).activeSelf, "everyone else's is up");
            Assert.IsTrue(reveal.Done, "the reveal still ends");
            Assert.AreEqual(plan.Length, doneAt, 0.001f, "on time");
        }

        [Test]
        public void ReduceMotion_SameLengthNoPushIn()
        {
            RevealPlan plan = Start(FOUR_SCORES, FOUR_PLACES);
            Transform winnerMark = stage.Mark(StageShot.Winner);
            float nearest = float.MaxValue;
            Until(plan.Length + 1f, () => nearest = Mathf.Min(nearest, Vector3.Distance(camera.transform.position, winnerMark.position)));
            Assert.Less(nearest, 0.01f, "with motion on, the camera pushes in to the Winner mark");
            float normalDone = doneAt;
            List<Vector3> normalEnd = balls.Select(b => b.transform.position).ToList();

            reveal.Stop();
            reveal = null;
            TearDown();
            SetUp();
            Comfort.ReduceMotion = true;
            plan = Start(FOUR_SCORES, FOUR_PLACES);
            winnerMark = stage.Mark(StageShot.Winner);
            Transform group = stage.Mark(StageShot.Group);
            RevealBeat settle = BeatOf(plan, RevealBeatKind.Settle);
            nearest = float.MaxValue;
            List<string> moving = new List<string>();
            Until(plan.Length + 1f, () =>
            {
                nearest = Mathf.Min(nearest, Vector3.Distance(camera.transform.position, winnerMark.position));
                if (reveal.Clock > settle.At && Vector3.Distance(camera.transform.position, group.position) > 0.001f)
                    moving.Add(reveal.Clock.ToString("F3"));
            });

            Assert.Greater(nearest, 1f, "never at the Winner mark");
            Assert.IsEmpty(moving, "on the Group mark from the Settle beat, and staying");
            Assert.AreEqual(normalDone, doneAt, 0.001f, "done at the same time");
            for (int i = 0; i < balls.Length; i++)
                Assert.Less(Vector3.Distance(normalEnd[i], balls[i].transform.position), NEAR, "the same end: ball " + i);
        }

        [Test]
        public void Stop_RestoresEveryBall()
        {
            Cards(FOUR_SCORES, FOUR_PLACES);
            Balls(4);
            balls[2].GetComponent<Collider>().enabled = false; // one already off
            reveal = ResultsReveal.Run(stage, camera, cards, RevealRules.Plan(GameMode.Standard, FOUR_SCORES, FOUR_PLACES), i => balls[i], Arrived, Done);
            Animator animator = camera.GetComponent<Animator>();
            Assert.IsFalse(animator.enabled, "the camera's old animation is off while the reveal moves it");
            Until(4f);
            for (int i = 0; i < balls.Length; i++)
            {
                Assert.IsTrue(balls[i].isKinematic, "held still by the reveal: " + i);
                Assert.IsFalse(balls[i].GetComponent<Collider>().enabled, "touching nothing while it passes under the ground: " + i);
            }

            reveal.Stop();

            Assert.IsTrue(reveal == null, "the reveal is gone");
            for (int i = 0; i < balls.Length; i++)
            {
                Assert.AreEqual(i == 1, balls[i].isKinematic, "ball " + i + " back as it was");
                Assert.AreEqual(i != 2, balls[i].GetComponent<Collider>().enabled, "ball " + i + "'s collider back as it was");
            }
            Assert.IsTrue(animator.enabled, "the camera's animation back");
        }

        [Test]
        public void Stop_LeavesNoSoundPlaying()
        {
            Start(FOUR_SCORES, FOUR_PLACES);
            Until(2f);
            Assert.IsTrue(stage.Sound.Murmuring, "the murmur runs under the show");
            Assert.AreEqual(1, stage.Sound.DrumsPlaying, "and the roll");

            reveal.Stop();

            Assert.IsFalse(stage.Sound.Murmuring);
            Assert.AreEqual(0, stage.Sound.DrumsPlaying);
            foreach (AudioSource source in new[] { stage.Sound.Shots, stage.Sound.DrumSource, stage.Sound.MurmurSource })
                Assert.IsFalse(source.isPlaying, source.name);
        }

        [Test]
        public void CloseFinish_TicksWhileTheScoresCount_AndOnlyThen()
        {
            RevealPlan plan = Start(new[] { 500, 480, 100, 50 }, FOUR_PLACES);
            RevealBeat standOff = BeatOf(plan, RevealBeatKind.StandOff);
            RevealBeat winner = BeatOf(plan, RevealBeatKind.Winner);

            // Edit mode has no frames: the cards' and the sound's updates are driven here
            System.Action frame = () => { cards.Tick(TICK); stage.Sound.Advance(TICK); };
            Until(standOff.At - 0.01f, frame);
            Assert.AreEqual(0, stage.Sound.TicksAsked, "no ticks before the count starts");
            Until(winner.At - 0.01f, frame);
            int during = stage.Sound.TicksAsked;
            Assert.Greater(during, 5, "the count ticks as the scores climb");
            Assert.AreEqual(ResultsSound.Drum.Slow, stage.Sound.Sounding, "the slow beat under the stand-off");

            Until(plan.Length + 1f, frame);
            Assert.AreEqual(during, stage.Sound.TicksAsked, "none once the winner's beat has the real scores");
            Assert.AreEqual(0, stage.Sound.DrumsPlaying, "the drum stopped at the winner");
        }

        // The stand-off's shapes: two finalists (2, 3, 4 players), a lone winner with two tied second, ties for first
        static readonly object[] STAND_OFFS =
        {
            new object[] { new[] { 800, 200 }, new[] { 1, 2 } },
            new object[] { new[] { 800, 400, 100 }, new[] { 1, 2, 3 } },
            new object[] { new[] { 975, 420, 135, 60 }, new[] { 1, 2, 3, 4 } },
            new object[] { new[] { 500, 300, 300, 50 }, new[] { 1, 2, 2, 4 } },
            new object[] { new[] { 500, 500 }, new[] { 1, 1 } },
            new object[] { new[] { 500, 500, 100 }, new[] { 1, 1, 3 } },
            new object[] { new[] { 500, 500, 100, 50 }, new[] { 1, 1, 3, 4 } },
            new object[] { new[] { 400, 400, 400, 50 }, new[] { 1, 1, 1, 4 } },
            new object[] { new[] { 400, 400, 400, 400 }, new[] { 1, 1, 1, 1 } },
        };

        // The cards stand where the results put them: under the point the reveal gives, seen from the Group mark (ResultsMenu)
        void PlaceTheCards()
        {
            cards.PlaceUnder(i => stage.ViewportX(reveal.CardPoint(i), camera.aspect, camera.fieldOfView));
        }

        // Across the 1920-wide canvas: where a card stands, and where a point of the world shows from the Group mark
        float CardX(int player) => ResultsAwardsView.CanvasPoint(cards.CardOf(player).transform, Vector2.zero, canvas).x;
        float ScreenX(Vector3 point) => (stage.ViewportX(point, camera.aspect, camera.fieldOfView) - 0.5f) * 1920f;

        // What "matched at a glance" asks, as the clock is now: the cards that are up run left to right in their ghosts'
        // order, and each has its own ghost nearer than any other (unless the cards stand so close they give way to each
        // other: a four-way tie's steps are narrower than four cards)
        void UnderTheirOwnGhosts(List<string> wrong, string when, int skip = -1)
        {
            int[] up = Enumerable.Range(0, balls.Length).Where(i => i != skip && cards.CardOf(i).activeSelf).ToArray();
            string byCards = string.Join(",", up.OrderBy(CardX)), byGhosts = string.Join(",", up.OrderBy(i => ScreenX(balls[i].transform.position)));
            if (byCards != byGhosts)
                wrong.Add(reveal.Clock.ToString("F3") + " " + when + ": cards " + byCards + " from the left, their ghosts " + byGhosts);
            foreach (int i in up)
            {
                if (Overlapping(i))
                    continue;
                float x = CardX(i);
                float own = Mathf.Abs(ScreenX(balls[i].transform.position) - x);
                for (int other = 0; other < balls.Length; other++)
                    if (other != i && other != skip && Mathf.Abs(ScreenX(balls[other].transform.position) - x) <= own)
                        wrong.Add(reveal.Clock.ToString("F3") + " " + when + ": card " + i + " at " + x.ToString("F0") + " nearer ghost " + other + " (" + ScreenX(balls[other].transform.position).ToString("F0") + ") than its own (" + ScreenX(balls[i].transform.position).ToString("F0") + ")");
            }
        }

        [TestCaseSource(nameof(STAND_OFFS))]
        public void StandOff_EachCardStandsUnderItsOwnGhost_ThenUnderItsStep(int[] scores, int[] places)
        {
            RevealPlan plan = Start(scores, places);
            PlaceTheCards();
            RevealBeat standOff = BeatOf(plan, RevealBeatKind.StandOff);
            RevealBeat winner = BeatOf(plan, RevealBeatKind.Winner);
            float settled = winner.At + ResultsReveal.THEN_THE_REST + ResultsReveal.SINK + ResultsReveal.RISE + ResultsReveal.CARD_SLIDE;
            List<string> wrong = new List<string>();
            Until(plan.Length + 1f, () =>
            {
                cards.Tick(TICK);
                float clock = reveal.Clock;
                if (clock >= standOff.At + ResultsReveal.STAND_OFF_GLIDE && clock < winner.At)
                {
                    UnderTheirOwnGhosts(wrong, "stand-off");
                    foreach (int i in plan.StandOff)
                        if (Mathf.Abs(CardX(i) - ScreenX(stage.InFront(plan.Front[i]))) > 1f && !Overlapping(i))
                            wrong.Add(clock.ToString("F3") + " card " + i + " not at its front spot");
                }
                if (clock >= settled)
                {
                    UnderTheirOwnGhosts(wrong, "on the podium");
                    foreach (int i in plan.StandOff)
                        if (Mathf.Abs(CardX(i) - ScreenX(stage.StepSpot(plan.Spots[i]))) > 1f && !Overlapping(i))
                            wrong.Add(clock.ToString("F3") + " card " + i + " not under its step");
                }
            });
            Assert.IsEmpty(wrong.Take(8), "stand-off from " + standOff.At + ", winner at " + winner.At);
        }

        // Whether a card stands close enough to another that the two give way to each other (ResultsAwardsView.Spread)
        bool Overlapping(int player)
        {
            for (int other = 0; other < balls.Length; other++)
                if (other != player && cards.CardOf(other).activeSelf
                    && Mathf.Abs(CardX(other) - CardX(player)) < ResultsAwardsView.WIDTH * 1.07f + ResultsAwardsView.CARD_GAP + 2f)
                    return true;
            return false;
        }

        [TestCaseSource(nameof(STAND_OFFS))]
        public void StandOff_TheFinalistsGlideForward_WithinTheGlide(int[] scores, int[] places)
        {
            RevealPlan plan = Start(scores, places);
            RevealBeat standOff = BeatOf(plan, RevealBeatKind.StandOff);
            RevealBeat winner = BeatOf(plan, RevealBeatKind.Winner);
            Until(standOff.At);
            foreach (int i in plan.StandOff)
                Assert.Less(Vector3.Distance(balls[i].transform.position, stage.WaitingSpot(reveal.Row[i], balls.Length)), NEAR, "finalist " + i + " waits in the row until the stand-off");

            List<string> jumps = new List<string>();
            Vector3[] last = balls.Select(b => b.transform.position).ToArray();
            float most = 0f;
            foreach (int i in plan.StandOff)
                most = Mathf.Max(most, Vector3.Distance(last[i], stage.InFront(plan.Front[i])));
            Until(standOff.At + ResultsReveal.STAND_OFF_GLIDE, () =>
            {
                foreach (int i in plan.StandOff)
                {
                    Vector3 now = balls[i].transform.position;
                    // Eased over the glide: never more than twice the even pace in one tick
                    if (Vector3.Distance(now, last[i]) > 2f * most * TICK / ResultsReveal.STAND_OFF_GLIDE + 0.01f)
                        jumps.Add(reveal.Clock.ToString("F3") + " ghost " + i + " jumped " + Vector3.Distance(now, last[i]).ToString("F2"));
                    last[i] = now;
                }
            });
            Assert.IsEmpty(jumps, "no teleport");
            foreach (int i in plan.StandOff)
            {
                Vector3 front = stage.InFront(plan.Front[i]);
                Assert.Less(Vector3.Distance(balls[i].transform.position, front), NEAR, "finalist " + i + " in front of its front spot by the end of the glide");
                Assert.AreEqual(stage.WaitingSpot(0, balls.Length).y, front.y, 0.001f, "at the row's height");
            }
            Until(winner.At - 0.01f);
            foreach (int i in plan.StandOff)
                Assert.Less(Vector3.Distance(balls[i].transform.position, stage.InFront(plan.Front[i])), NEAR, "and stays there until the winner's beat: " + i);
        }

        // A plan for the same finish with the row's first two ghosts swapped: the one that waited where the winner waits now
        // finishes second (the scores and places as they were)
        static RevealPlan OtherFinalistWins(RevealPlan plan, int[] places)
        {
            int[] row = (int[])plan.Row.Clone();
            row[0] = plan.Row[1];
            row[1] = plan.Row[0];
            return new RevealPlan
            {
                Beats = plan.Beats, Spots = plan.Spots, StandOff = plan.StandOff, Winners = plan.Winners, Close = plan.Close,
                Length = plan.Length, Row = row, Front = RevealRules.Front(places, row),
            };
        }

        // Everything seen of the finalists, by where each waited in the row (not who they are): their ghosts, cards
        // (place, size, edge, frame, panel, score) and the lights, every tick up to the winner's beat
        List<string> Seen(RevealPlan plan, RevealBeat winner)
        {
            List<string> seen = new List<string>();
            Light[] lights = stage.GetComponentsInChildren<Light>(true).Where(l => l.name.StartsWith("Roam Light")).ToArray();
            Until(winner.At - 0.01f, () =>
            {
                cards.Tick(TICK);
                foreach (int i in plan.StandOff.OrderBy(i => reveal.Row[i]))
                {
                    Transform card = cards.CardOf(i).transform;
                    seen.Add(reveal.Clock.ToString("F3") + " row " + reveal.Row[i] + " ghost " + balls[i].transform.position.ToString("F3")
                        + " card " + (card.gameObject.activeSelf ? CardX(i).ToString("F1") + " scale " + card.localScale.x.ToString("F3") + " gold " + cards.Crowned(i)
                        + " frame " + cards.FrameColour(i) + " panel " + cards.PanelColour(i) + " score '" + cards.Money(i) + "'"
                        + " height " + cards.CardHeight(i).ToString("F1") + " rows " + cards.RowsShown(i) + " '" + cards.BreakdownText(i) + "'" : "down"));
                }
                foreach (Light light in lights)
                    seen.Add(reveal.Clock.ToString("F3") + " " + light.name + (light.enabled ? " on " + light.transform.forward.ToString("F3") : " off"));
            });
            return seen;
        }

        [TestCase(new[] { 975, 420, 135, 60 }, new[] { 1, 2, 3, 4 }, TestName = "StandOff_NothingTellsWhoWins_Ordinary")]
        [TestCase(new[] { 500, 480, 100, 50 }, new[] { 1, 2, 3, 4 }, TestName = "StandOff_NothingTellsWhoWins_Close")]
        [TestCase(new[] { 500, 480, 480, 50 }, new[] { 1, 2, 2, 4 }, TestName = "StandOff_NothingTellsWhoWins_TwoTiedSecond")]
        [TestCase(new[] { 500, 500, 100, 50 }, new[] { 1, 1, 3, 4 }, TestName = "StandOff_NothingTellsWhoWins_Tie")]
        public void StandOff_NothingTellsWhoWins(int[] scores, int[] places)
        {
            RevealPlan plan = Start(scores, places);
            PlaceTheCards();
            ShowMoney(scores);
            RevealBeat winner = BeatOf(plan, RevealBeatKind.Winner);
            List<string> first = Seen(plan, winner);

            reveal.Stop();
            reveal = null;
            TearDown();
            SetUp();
            Cards(scores, places);
            Balls(scores.Length);
            reveal = ResultsReveal.Run(stage, camera, cards, OtherFinalistWins(plan, places), i => balls[i], Arrived, Done);
            PlaceTheCards();
            ShowMoney(scores);
            List<string> second = Seen(reveal.Plan, winner);

            Assert.AreEqual(first.Count, second.Count);
            List<string> differ = new List<string>();
            for (int k = 0; k < first.Count; k++)
                if (first[k] != second[k])
                    differ.Add(first[k] + "  <>  " + second[k]);
            Assert.IsEmpty(differ.Take(6), "the same whichever of the finalists wins");

            // At the winner's beat every finalist's score shows, and with it where its money came from
            Until(winner.At + 0.01f, () => cards.Tick(TICK));
            foreach (int i in plan.StandOff)
            {
                Assert.AreEqual(MoneyRows(i), cards.RowsShown(i), "finalist " + i + "'s rows with its score");
                Assert.AreEqual(ResultsAwardsView.HEIGHT + BreakdownRules.ExtraHeight(MoneyRows(i)), cards.CardHeight(i), 0.01f, "and its height");
            }
        }

        // How many sources pay each player in ShowMoney: one more each, so every card's rows and height differ
        static int MoneyRows(int player) { return Mathf.Min(player + 1, MoneyRules.SOURCES); }

        // The awards arrive with where everyone's money came from, adding up to their scores: the board is in before the
        // stand-off, as at the end of a real match (MatchAwards picks it as the results start)
        void ShowMoney(int[] scores)
        {
            MatchStats stats = new MatchStats();
            int[] seats = Enumerable.Range(0, scores.Length).ToArray();
            AwardBoard board = AwardBoard.From(stats, seats);
            MoneySource[] sources = { MoneySource.Deliveries, MoneySource.Steals, MoneySource.Golden, MoneySource.Mode };
            foreach (int seat in seats)
            {
                int rows = MoneyRows(seat), left = scores[seat];
                for (int k = 0; k < rows; k++)
                {
                    int part = k == rows - 1 ? left : Mathf.Max(1, scores[seat] / (rows + 1));
                    board.SetMoney(seat, sources[k], part);
                    left -= part;
                }
            }
            cards.SetMode(GameMode.Standard);
            cards.Show(board, seats);
        }

        [Test]
        public void StandOff_ALeaver_IsSkipped_TheRestStandUnderTheirCards()
        {
            const int LEAVER = 1;
            int[] scores = { 400, 400, 400, 50 }, places = { 1, 1, 1, 4 };
            RevealPlan plan = null;
            RevealBeat standOff = default;
            plan = Start(scores, places, i => i == LEAVER && reveal != null && reveal.Clock >= standOff.At + 0.2f ? null : balls[i]);
            standOff = BeatOf(plan, RevealBeatKind.StandOff);
            PlaceTheCards();
            RevealBeat winner = BeatOf(plan, RevealBeatKind.Winner);

            Until(standOff.At + 0.2f, () => cards.Tick(TICK));
            Object.DestroyImmediate(balls[LEAVER].gameObject);
            List<string> wrong = new List<string>();
            Assert.DoesNotThrow(() => Until(plan.Length + 1f, () =>
            {
                cards.Tick(TICK);
                if (reveal.Clock >= standOff.At + ResultsReveal.STAND_OFF_GLIDE && reveal.Clock < winner.At)
                    UnderTheirOwnGhosts(wrong, "stand-off", LEAVER);
            }));
            Assert.IsEmpty(wrong.Take(5));
            Assert.IsTrue(reveal.Done, "the reveal ends");
            Assert.AreEqual(plan.Length, doneAt, TICK, "on time");
            CollectionAssert.AreEquivalent(new[] { 0, 2, 3 }, arrivals, "the leaver never arrives");
        }

        [Test]
        public void ResultsTwice_TheCardsStartWhereAFreshRevealPutsThem()
        {
            RevealPlan plan = Start(FOUR_SCORES, FOUR_PLACES);
            PlaceTheCards();
            RevealBeat standOff = BeatOf(plan, RevealBeatKind.StandOff);
            RevealBeat winner = BeatOf(plan, RevealBeatKind.Winner);
            float look = standOff.At + ResultsReveal.STAND_OFF_GLIDE + 0.25f;
            Until(look, () => cards.Tick(TICK));
            float[] fresh = plan.StandOff.Select(CardX).ToArray();
            Until(winner.At + 1f, () => cards.Tick(TICK)); // the cards have slid to their steps

            // As the results do the second time: the reveal stops, every card goes down and is filled again, a new one runs
            reveal.Stop();
            cards.Hide();
            for (int i = 0; i < FOUR_SCORES.Length; i++)
                cards.Prepare(i, i, FOUR_PLACES[i], "P" + (i + 1), "$" + FOUR_SCORES[i]);
            reveal = ResultsReveal.Run(stage, camera, cards, plan, i => balls[i], Arrived, Done);
            List<string> wrong = new List<string>();
            Until(look, () =>
            {
                cards.Tick(TICK);
                if (reveal.Clock >= standOff.At + ResultsReveal.STAND_OFF_GLIDE)
                    UnderTheirOwnGhosts(wrong, "again");
            });
            Assert.IsEmpty(wrong.Take(5));
            for (int k = 0; k < plan.StandOff.Length; k++)
                Assert.AreEqual(fresh[k], CardX(plan.StandOff[k]), 1f, "card " + plan.StandOff[k] + " where the first reveal had it");
        }

        [TestCase(new[] { 500, 480, 480, 50 }, new[] { 1, 2, 2, 4 }, TestName = "CloseStandOff_EveryFinalistCounts_TwoTiedSecond")]
        [TestCase(new[] { 500, 500, 500, 50 }, new[] { 1, 1, 1, 4 }, TestName = "CloseStandOff_EveryFinalistCounts_ThreeTied")]
        [TestCase(new[] { 500, 500, 500, 500 }, new[] { 1, 1, 1, 1 }, TestName = "CloseStandOff_EveryFinalistCounts_FourTied")]
        public void CloseStandOff_EveryFinalistCounts(int[] scores, int[] places)
        {
            RevealPlan plan = Start(scores, places);
            Assert.IsTrue(plan.Close);
            RevealBeat standOff = BeatOf(plan, RevealBeatKind.StandOff);
            RevealBeat winner = BeatOf(plan, RevealBeatKind.Winner);
            int lowest = plan.StandOff.Min(i => scores[i]);
            List<string> wrong = new List<string>();
            System.Action frame = () => { cards.Tick(TICK); stage.Sound.Advance(TICK); };
            Until(standOff.At + 1f, frame);
            Until(winner.At - 0.01f, () =>
            {
                frame();
                string shown = cards.Money(plan.StandOff[0]);
                foreach (int i in plan.StandOff)
                    if (cards.Money(i) != shown || shown == "" || shown == "$0")
                        wrong.Add(reveal.Clock.ToString("F3") + " card " + i + " reads '" + cards.Money(i) + "', card " + plan.StandOff[0] + " '" + shown + "'");
                if (int.Parse(shown.TrimStart('$')) > Mathf.FloorToInt(lowest * ResultsReveal.COUNT_STALL))
                    wrong.Add(reveal.Clock.ToString("F3") + " " + shown + " past the stall");
            });
            Assert.IsEmpty(wrong.Take(5), "every finalist counts the one number");
            Assert.Greater(stage.Sound.TicksAsked, 5, "and it ticks");
            Until(winner.At + 0.01f, frame);
            foreach (int i in plan.StandOff)
                Assert.AreEqual("$" + scores[i], cards.Money(i), "the real scores at the winner's beat");
        }
    }
}
