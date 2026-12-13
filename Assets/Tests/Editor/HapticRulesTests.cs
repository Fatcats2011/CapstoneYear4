using System;
using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>
    /// What players feel in their pads (HapticRules, HapticVoice): every pattern is short and in range, a stronger pulse
    /// cuts in and a weaker one never cuts it short, a drift's held rumble comes back after a pulse, repeats are spaced out,
    /// hits and landings scale, the Rumble setting's strength scales and reads old saves, and only a player here with a
    /// pad feels anything, in a match
    /// </summary>
    public class HapticRulesTests
    {
        RumbleLevel levelBefore;

        [SetUp]
        public void SetUp()
        {
            levelBefore = Comfort.Level;
        }

        [TearDown]
        public void TearDown()
        {
            Comfort.Level = levelBefore;
        }

        static HapticKind[] Kinds()
        {
            return (HapticKind[])Enum.GetValues(typeof(HapticKind));
        }

        // ---- The patterns ----

        [Test]
        public void EveryKind_ButNone_HasAShortPatternInRange()
        {
            foreach (HapticKind kind in Kinds())
            {
                HapticPattern pattern = HapticRules.Pattern(kind);
                if (kind == HapticKind.None)
                {
                    Assert.IsNull(pattern);
                    continue;
                }

                Assert.IsNotNull(pattern, kind.ToString());
                Assert.Greater(pattern.Steps.Length, 0, kind.ToString());
                Assert.That(pattern.Priority, Is.InRange(HapticRules.PRIORITY_TICK, HapticRules.PRIORITY_TOP), kind.ToString());
                Assert.GreaterOrEqual(pattern.MinGap, 0f, kind.ToString());
                Assert.That(pattern.Duration, Is.InRange(0.04f, 1.2f), kind + ": a moment, never a long buzz");
                bool felt = false;
                foreach (HapticStep step in pattern.Steps)
                {
                    Assert.That(step.Low, Is.InRange(0f, 1f), kind.ToString());
                    Assert.That(step.High, Is.InRange(0f, 1f), kind.ToString());
                    Assert.Greater(step.Seconds, 0f, kind.ToString());
                    felt |= step.Low > 0f || step.High > 0f;
                }
                Assert.IsTrue(felt, kind + " shakes something");
            }
        }

        // Knocking a bin or a can over is felt, very faintly: fainter than a scrape, under everything (playtest, 2026-12-11)
        [Test]
        public void AKick_IsFainterThanAScrape_AndUnderEverything()
        {
            HapticPattern kick = HapticRules.Pattern(HapticKind.Kick);
            HapticStep scrape = HapticRules.Pattern(HapticKind.Scrape).Steps[0];
            Assert.Less(kick.Steps[0].Low + kick.Steps[0].High, scrape.Low + scrape.High);
            Assert.AreEqual(HapticRules.PRIORITY_TICK, kick.Priority);
            Assert.Greater(kick.MinGap, 0f, "a run of cans is a few ticks, not a buzz");
        }

        [Test]
        public void TheBoost_IsPunchy_NotASecondLong()
        {
            Assert.LessOrEqual(HapticRules.Pattern(HapticKind.Boost).Duration, 0.4f);
        }

        [Test]
        public void ThePatternsCarriedOver_FeelAsBefore()
        {
            AssertFirstStep(HapticKind.DriftRelease, 0.3f, 0.65f, 0.3f);
            AssertFirstStep(HapticKind.PadBoost, 0.2f, 0.4f, 0.15f);
            AssertFirstStep(HapticKind.Warn, 0.3f, 0.5f, 0.15f);
            AssertFirstStep(HapticKind.Steal, 0.7f, 1f, 0.2f);
            AssertFirstStep(HapticKind.Robbed, 0.8f, 1f, 0.4f);
        }

        static void AssertFirstStep(HapticKind kind, float low, float high, float seconds)
        {
            HapticStep step = HapticRules.Pattern(kind).Steps[0];
            Assert.AreEqual(low, step.Low, 1e-4f, kind.ToString());
            Assert.AreEqual(high, step.High, 1e-4f, kind.ToString());
            Assert.AreEqual(seconds, step.Seconds, 1e-4f, kind.ToString());
        }

        [Test]
        public void TheOneHit_FeelsMoreThanTheOneWhoHit()
        {
            Assert.Greater(HapticRules.Pattern(HapticKind.BumpVictim).Priority, HapticRules.Pattern(HapticKind.Bump).Priority);
            Assert.Greater(HapticRules.Pattern(HapticKind.BumpVictim).Steps[0].Low, HapticRules.Pattern(HapticKind.Bump).Steps[0].Low);
            Assert.Greater(HapticRules.Pattern(HapticKind.Robbed).Priority, HapticRules.Pattern(HapticKind.Steal).Priority);
        }

        [Test]
        public void TheGoldenOrder_OutranksTheEverydayMoments()
        {
            int golden = HapticRules.Pattern(HapticKind.GoldenPickup).Priority;
            foreach (HapticKind kind in new[] { HapticKind.Pickup, HapticKind.Deliver, HapticKind.Boost, HapticKind.WallHit, HapticKind.Steal, HapticKind.Heartbeat })
                Assert.Greater(golden, HapticRules.Pattern(kind).Priority, kind.ToString());
        }

        [Test]
        public void Repeating_Moments_AreSpacedOut()
        {
            foreach (HapticKind kind in new[] { HapticKind.Scrape, HapticKind.WallHit, HapticKind.Bump, HapticKind.Land, HapticKind.Nugget, HapticKind.Heartbeat })
                Assert.Greater(HapticRules.Pattern(kind).MinGap, 0f, kind.ToString());
        }

        // ---- Sampling ----

        [Test]
        public void Sample_WalksTheSteps_ThenEnds()
        {
            HapticPattern deliver = HapticRules.Pattern(HapticKind.Deliver);
            Assert.IsTrue(HapticRules.Sample(deliver, 0.01f, 1f, out float low, out float high));
            Assert.AreEqual(0.25f, low, 1e-4f);
            Assert.AreEqual(0.6f, high, 1e-4f);
            Assert.IsTrue(HapticRules.Sample(deliver, 0.1f, 1f, out low, out high), "the gap between the beats");
            Assert.AreEqual(0f, low);
            Assert.IsTrue(HapticRules.Sample(deliver, 0.2f, 1f, out low, out high), "the second beat");
            Assert.AreEqual(0.85f, high, 1e-4f);
            Assert.IsFalse(HapticRules.Sample(deliver, deliver.Duration + 0.01f, 1f, out low, out high));
            Assert.AreEqual(0f, high);
        }

        [Test]
        public void Sample_Scales_AndNeverPassesFull()
        {
            HapticPattern thud = HapticRules.Pattern(HapticKind.WallHit);
            HapticRules.Sample(thud, 0f, 0.5f, out float low, out float high);
            Assert.AreEqual(0.4f, low, 1e-4f);
            HapticRules.Sample(thud, 0f, 3f, out low, out high);
            Assert.AreEqual(1f, low);
        }

        // ---- The voice: cut-in, hold, throttle ----

        [Test]
        public void AStrongerPulse_CutsIn_OverAWeakerOne()
        {
            HapticVoice voice = new HapticVoice();
            Assert.IsTrue(voice.Play(HapticKind.Pickup, 0f));
            Assert.IsTrue(voice.Play(HapticKind.Robbed, 0.02f));
            Assert.AreEqual(HapticKind.Robbed, voice.Playing);
        }

        [Test]
        public void AWeakerPulse_NeverCutsAStrongerOneShort()
        {
            HapticVoice voice = new HapticVoice();
            voice.Play(HapticKind.Robbed, 0f);
            Assert.IsFalse(voice.Play(HapticKind.Pickup, 0.1f));
            voice.Motors(0.1f, out float low, out float high);
            Assert.AreEqual(0.8f, low, 1e-4f, "still the robbed jolt");
            Assert.AreEqual(HapticKind.Robbed, voice.Playing);
        }

        [Test]
        public void AWeakerPulse_PlaysOnceTheStrongerOneIsOver()
        {
            HapticVoice voice = new HapticVoice();
            voice.Play(HapticKind.Robbed, 0f);
            Assert.IsTrue(voice.Play(HapticKind.Pickup, 0.5f));
        }

        [Test]
        public void TheSamePriority_TheNewerPlays()
        {
            HapticVoice voice = new HapticVoice();
            voice.Play(HapticKind.Boost, 0f);
            Assert.IsTrue(voice.Play(HapticKind.Deliver, 0.05f));
            Assert.AreEqual(HapticKind.Deliver, voice.Playing);
        }

        [Test]
        public void AHeldRumble_SitsUnderAPulse_AndComesBack()
        {
            HapticVoice voice = new HapticVoice();
            HapticRules.DriftHold(2, out float holdLow, out float holdHigh);
            voice.Hold(holdLow, holdHigh);

            voice.Play(HapticKind.Pickup, 0f);
            voice.Motors(0.01f, out float low, out float high);
            Assert.AreEqual(0.5f, high, 1e-4f, "the pulse over the hold");
            Assert.AreEqual(0.1f, low, 1e-4f, "each motor the stronger of the two");

            voice.Motors(1f, out low, out high);
            Assert.AreEqual(holdLow, low, 1e-4f);
            Assert.AreEqual(holdHigh, high, 1e-4f, "the hold back after the pulse");

            voice.EndHold();
            voice.Motors(1.1f, out low, out high);
            Assert.AreEqual(0f, low);
            Assert.AreEqual(0f, high);
            Assert.IsTrue(voice.Idle);
        }

        [Test]
        public void Stop_EndsThePulse_AndTheHold()
        {
            HapticVoice voice = new HapticVoice();
            voice.Hold(0.1f, 0.2f);
            voice.Play(HapticKind.Boost, 0f);
            voice.Stop();
            voice.Motors(0.01f, out float low, out float high);
            Assert.AreEqual(0f, low);
            Assert.AreEqual(0f, high);
            Assert.IsTrue(voice.Idle);
        }

        [Test]
        public void AKindStartedAgainTooSoon_IsDropped()
        {
            HapticVoice voice = new HapticVoice();
            float gap = HapticRules.Pattern(HapticKind.Scrape).MinGap;
            Assert.IsTrue(voice.Play(HapticKind.Scrape, 0f));
            Assert.IsFalse(voice.Play(HapticKind.Scrape, gap * 0.5f), "constant scraping doesn't buzz nonstop");
            Assert.IsTrue(voice.Play(HapticKind.Scrape, gap + 0.01f));
        }

        [Test]
        public void ACluster_OfNuggets_TicksAFewTimes_NotEveryOne()
        {
            HapticVoice voice = new HapticVoice();
            int played = 0;
            for (int i = 0; i < 20; i++)
                if (voice.Play(HapticKind.Nugget, i * 0.05f))
                    played++;
            Assert.That(played, Is.InRange(2, 5), "20 nuggets in a second");
        }

        [Test]
        public void AScaleOfNothing_PlaysNothing()
        {
            Assert.IsFalse(new HapticVoice().Play(HapticKind.WallHit, 0f, 0f));
            Assert.IsFalse(new HapticVoice().Play(HapticKind.None, 0f));
        }

        [Test]
        public void ThrottleAndCutIn_Rules()
        {
            Assert.IsFalse(HapticRules.Throttled(-1f, 0f, 1f), "never played");
            Assert.IsTrue(HapticRules.Throttled(1f, 1.2f, 0.3f));
            Assert.IsFalse(HapticRules.Throttled(1f, 1.35f, 0.3f));
            Assert.IsTrue(HapticRules.CutsIn(0, false, 9), "nothing playing");
            Assert.IsTrue(HapticRules.CutsIn(5, true, 5));
            Assert.IsFalse(HapticRules.CutsIn(4, true, 5));
        }

        // ---- The drift ----

        [Test]
        public void TheDriftHold_StepsUp_WithEachTier()
        {
            float lastLow = -1f, lastHigh = -1f;
            for (int tier = 0; tier <= 3; tier++)
            {
                HapticRules.DriftHold(tier, out float low, out float high);
                Assert.GreaterOrEqual(low, lastLow);
                Assert.Greater(high, lastHigh, "tier " + tier);
                Assert.Less(high, 0.3f, "a low hold, not a buzz");
                lastLow = low;
                lastHigh = high;
            }
            Assert.Less(HapticRules.DriftReleaseScale(1), HapticRules.DriftReleaseScale(3));
            Assert.AreEqual(1f, HapticRules.DriftReleaseScale(3));
        }

        // ---- Hits and landings ----

        [Test]
        public void HittingAWall_IsNothing_AScrape_OrAHit_ByTheSpeed()
        {
            Assert.AreEqual(HapticKind.None, HapticRules.WallKind(2f, 0f));
            Assert.AreEqual(HapticKind.Scrape, HapticRules.WallKind(6f, 0f));
            Assert.AreEqual(HapticKind.WallHit, HapticRules.WallKind(15f, 0f));
            Assert.AreEqual(HapticKind.None, HapticRules.WallKind(25f, 0.9f), "the ground is a landing, not a wall");
        }

        [Test]
        public void AHarderHit_FeelsHarder()
        {
            float light = HapticRules.WallScale(HapticKind.WallHit, HapticRules.THUD_SPEED);
            float mid = HapticRules.WallScale(HapticKind.WallHit, 20f);
            float full = HapticRules.WallScale(HapticKind.WallHit, 60f);
            Assert.AreEqual(HapticRules.MIN_SCALE, light, 1e-4f);
            Assert.Greater(mid, light);
            Assert.AreEqual(1f, full);
            Assert.AreEqual(0f, HapticRules.ImpactScale(1f, HapticRules.BUMP_SPEED, HapticRules.FULL_SPEED));
        }

        [Test]
        public void TheOneHit_IsTheOneWhoCameInSlower()
        {
            Assert.IsTrue(HapticRules.BumpVictim(0f, 20f), "standing still and rammed");
            Assert.IsFalse(HapticRules.BumpVictim(20f, 20f), "rammed into someone standing still");
            Assert.IsFalse(HapticRules.BumpVictim(10f, 20f), "a head-on: both hit");
            Assert.IsTrue(HapticRules.BumpVictim(-5f, 10f), "backing away and caught");
        }

        [Test]
        public void Landing_IsNothing_ATick_OrAThump_ByTheAirTime()
        {
            Assert.AreEqual(HapticKind.None, HapticRules.LandingKind(0.1f), "a bump in the road");
            Assert.AreEqual(HapticKind.HopTick, HapticRules.LandingKind(0.4f));
            Assert.AreEqual(HapticKind.Land, HapticRules.LandingKind(1f));
            Assert.Greater(HapticRules.LandingScale(1.5f, 0f), HapticRules.LandingScale(0.7f, 0f));
            Assert.Greater(HapticRules.LandingScale(0.7f, 18f), HapticRules.LandingScale(0.7f, 6f), "a faster fall lands harder");
            Assert.AreEqual(1f, HapticRules.LandingScale(5f, 40f));
        }

        [Test]
        public void AnOnlinePush_ScalesByItsForce()
        {
            Assert.AreEqual(0f, HapticRules.PushScale(0f, 50f));
            Assert.Greater(HapticRules.PushScale(50f, 50f), HapticRules.PushScale(10f, 50f));
            Assert.AreEqual(1f, HapticRules.PushScale(100f, 50f));
        }

        // ---- The setting ----

        [Test]
        public void TheStrengths_ScaleTheMotors_NeverPastFull()
        {
            Assert.AreEqual(0f, HapticRules.Motor(0.6f, RumbleLevel.Off));
            Assert.AreEqual(0.3f, HapticRules.Motor(0.6f, RumbleLevel.Low), 1e-4f);
            Assert.AreEqual(0.6f, HapticRules.Motor(0.6f, RumbleLevel.Normal), 1e-4f);
            Assert.AreEqual(0.84f, HapticRules.Motor(0.6f, RumbleLevel.Strong), 1e-4f);
            Assert.AreEqual(1f, HapticRules.Motor(0.9f, RumbleLevel.Strong));
        }

        [Test]
        public void Comfort_ScalesByTheLevel_AndItsOldSwitchStillWorks()
        {
            Comfort.Level = RumbleLevel.Strong;
            Assert.AreEqual(1f, Comfort.Motor(0.8f));
            Assert.IsTrue(Comfort.Rumble);
            Comfort.Rumble = false;
            Assert.AreEqual(RumbleLevel.Off, Comfort.Level);
            Comfort.Rumble = true;
            Assert.AreEqual(RumbleLevel.Normal, Comfort.Level);
        }

        [Test]
        public void AnOldSave_On_ReadsAsNormal_AndOff_AsOff()
        {
            GameSettings defaults = new GameSettings(5, 5, 1);
            GameSettings on = GameSettings.Parse("rumble=1", defaults);
            GameSettings off = GameSettings.Parse("rumble=0", defaults);
            Assert.AreEqual(RumbleLevel.Normal, HapticRules.LevelFromSaved(on.rumble, on.rumbleStrength));
            Assert.AreEqual(RumbleLevel.Off, HapticRules.LevelFromSaved(off.rumble, off.rumbleStrength));
            GameSettings fresh = GameSettings.Parse("", defaults);
            Assert.AreEqual(RumbleLevel.Normal, HapticRules.LevelFromSaved(fresh.rumble, fresh.rumbleStrength), "NORMAL by default");
        }

        [Test]
        public void EveryStrength_SavesAndReadsBack()
        {
            GameSettings defaults = new GameSettings(5, 5, 1);
            foreach (RumbleLevel level in new[] { RumbleLevel.Off, RumbleLevel.Low, RumbleLevel.Normal, RumbleLevel.Strong })
            {
                GameSettings saved = new GameSettings(5, 5, 1);
                saved.rumble = HapticRules.SavedRumble(level);
                saved.rumbleStrength = HapticRules.SavedStrength(level, (int)RumbleLevel.Strong);
                GameSettings loaded = GameSettings.Parse(saved.ToText(), defaults);
                Assert.AreEqual(level, HapticRules.LevelFromSaved(loaded.rumble, loaded.rumbleStrength), level.ToString());
                Assert.AreEqual(level == RumbleLevel.Off ? 0 : 1, loaded.rumble, "older builds read the rumble line");
            }
        }

        [Test]
        public void OffKeepsTheStrength_ForWhenItsBackOn()
        {
            Assert.AreEqual((int)RumbleLevel.Strong, HapticRules.SavedStrength(RumbleLevel.Off, (int)RumbleLevel.Strong));
            Assert.AreEqual((int)RumbleLevel.Low, HapticRules.SavedStrength(RumbleLevel.Low, (int)RumbleLevel.Strong));
        }

        [Test]
        public void ADamagedStrength_IsClamped()
        {
            GameSettings defaults = new GameSettings(5, 5, 1);
            Assert.AreEqual((int)RumbleLevel.Strong, GameSettings.Parse("rumblestrength=9", defaults).rumbleStrength);
            Assert.AreEqual((int)RumbleLevel.Low, GameSettings.Parse("rumblestrength=0", defaults).rumbleStrength, "OFF is the rumble line's");
            Assert.AreEqual(RumbleLevel.Normal, HapticRules.LevelFromSaved(1, 42));
        }

        [Test]
        public void EveryStrength_HasAWord()
        {
            Assert.AreEqual("word.off", HapticRules.LevelKey(RumbleLevel.Off));
            Assert.AreEqual("options.rumble.low", HapticRules.LevelKey(RumbleLevel.Low));
            Assert.AreEqual("options.rumble.normal", HapticRules.LevelKey(RumbleLevel.Normal));
            Assert.AreEqual("options.rumble.strong", HapticRules.LevelKey(RumbleLevel.Strong));
        }

        // ---- Whose pad, and when ----

        [Test]
        public void OnlyAPlayerHere_WithAPad_Feels()
        {
            Assert.IsTrue(HapticRules.Feels(true, false, false));
            Assert.IsFalse(HapticRules.Feels(false, false, false), "a keyboard player, or a seat with no pad");
            Assert.IsFalse(HapticRules.Feels(true, true, false), "a CPU driver");
            Assert.IsFalse(HapticRules.Feels(true, false, true), "another machine's player");
        }

        [Test]
        public void MatchMoments_OnlyInTheMatch_NotPaused()
        {
            Assert.IsTrue(HapticRules.MatchLive(GameState.Begin, false));
            Assert.IsTrue(HapticRules.MatchLive(GameState.Tutorial, false));
            Assert.IsTrue(HapticRules.MatchLive(GameState.FinalPackage, false));
            Assert.IsFalse(HapticRules.MatchLive(GameState.Begin, true), "paused");
            foreach (GameState state in new[] { GameState.Results, GameState.PlayerSelect, GameState.Menu, GameState.Loading, GameState.Paused, GameState.Default })
                Assert.IsFalse(HapticRules.MatchLive(state, false), state.ToString());
        }

        [Test]
        public void ATimedModesLine_FeelsRight_AndAPlayerOut_IsNotFelt()
        {
            Assert.AreEqual(HapticKind.CrownTaken, Haptics.ModeKind(ModeLineKind.CrownYours));
            Assert.AreEqual(HapticKind.CrownLost, Haptics.ModeKind(ModeLineKind.CrownTaken));
            Assert.AreEqual(HapticKind.Infected, Haptics.ModeKind(ModeLineKind.Infected));
            Assert.AreEqual(HapticKind.Caught, Haptics.ModeKind(ModeLineKind.Caught));
            Assert.AreEqual(HapticKind.PotatoYours, Haptics.ModeKind(ModeLineKind.PotatoYours));
            Assert.AreEqual(HapticKind.PotatoPassed, Haptics.ModeKind(ModeLineKind.PotatoPassed));
            Assert.AreEqual(HapticKind.None, Haptics.ModeKind(ModeLineKind.PlayerOut));
        }

        // ---- The clock ----

        [Test]
        public void TheCountdown_Beats321_ThenGo()
        {
            const float from = 10f, length = 3f;
            Assert.AreEqual(-1, HapticRules.CountdownBeat(from, length, 6.9f), "before it");
            Assert.AreEqual(3, HapticRules.CountdownBeat(from, length, 7f));
            Assert.AreEqual(3, HapticRules.CountdownBeat(from, length, 7.9f));
            Assert.AreEqual(2, HapticRules.CountdownBeat(from, length, 8.1f));
            Assert.AreEqual(1, HapticRules.CountdownBeat(from, length, 9.5f));
            Assert.AreEqual(0, HapticRules.CountdownBeat(from, length, 10f), "GO");
            Assert.AreEqual(0, HapticRules.CountdownBeat(from, length, 10.3f));
            Assert.AreEqual(-1, HapticRules.CountdownBeat(from, length, 10.6f), "after it");
        }

        [Test]
        public void TheLastTenSeconds_BeatOnceASecond()
        {
            Assert.IsFalse(HapticRules.HeartbeatCrossed(float.NaN, 9.5f), "a first look");
            Assert.IsFalse(HapticRules.HeartbeatCrossed(12.1f, 12f), "not yet");
            Assert.IsFalse(HapticRules.HeartbeatCrossed(9.6f, 9.5f), "the same second");
            Assert.IsTrue(HapticRules.HeartbeatCrossed(9.02f, 8.98f));
            Assert.IsTrue(HapticRules.HeartbeatCrossed(10.01f, 9.99f), "the first digit");
            Assert.IsFalse(HapticRules.HeartbeatCrossed(0.02f, 0f), "time's up: the end, not a beat");

            int beats = 0;
            float before = 12f;
            for (float now = 11.98f; now > 0f; now -= 0.02f)
            {
                if (HapticRules.HeartbeatCrossed(before, now))
                    beats++;
                before = now;
            }
            Assert.That(beats, Is.InRange(9, 10));
        }

        [Test]
        public void TheFuse_TicksInItsLastSeconds()
        {
            Assert.IsFalse(HapticRules.FuseCrossed(7, 6));
            Assert.IsTrue(HapticRules.FuseCrossed(6, 5));
            Assert.IsTrue(HapticRules.FuseCrossed(2, 1));
            Assert.IsFalse(HapticRules.FuseCrossed(1, 1), "the same second");
            Assert.IsFalse(HapticRules.FuseCrossed(1, 0), "it went off");
            Assert.IsTrue(HapticRules.FuseCrossed(-1, 3), "the potato lands with three left");
        }
    }
}
