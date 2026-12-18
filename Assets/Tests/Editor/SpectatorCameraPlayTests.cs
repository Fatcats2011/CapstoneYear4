using System.Collections;
using System.Text;
using Cinemachine;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using static DoA.Tests.TestHelpers;

namespace DoA.Tests
{
    /// <summary>
    /// Hot Potato: an out player watching a CPU driver (which has no camera rig) follows what it steers, not its rolling
    /// ball, so the view turns only as the bot turns (it spun round and round: playtest, 2026-12-18). Enters Play Mode
    /// </summary>
    public class SpectatorCameraPlayTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (Application.isPlaying)
                yield return new ExitPlayMode();
            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            SceneFlow.Current = null;
            HouseRules.Current = HouseRules.Playing = HouseRules.Normal;
            ModeMatch.End();
            MatchPhysics.Reset();
        }

        [UnityTest]
        public IEnumerator WatchingACpuDriver_TurnsOnlyAsItSteers()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Alex Player Testing.unity");
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            HouseRules.Current = new HouseRules(MatchLength.Normal, true, true, true, GameMode.HotPotato, 3, 100, false, 2);
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 2 && Time.realtimeSinceStartup < deadline)
                yield return null;
            SceneFlow.Current.Rematch();
            deadline = Time.realtimeSinceStartup + 90;
            while (State() != GameState.Begin && Time.realtimeSinceStartup < deadline)
                yield return null;

            ModeMatch match = ModeMatch.Current;
            deadline = Time.realtimeSinceStartup + TimedModeRules.POTATO_DELAY + 8f;
            while (match.PotatoSeat != 0 && Time.realtimeSinceStartup < deadline)
            {
                if (match.PotatoSeat != ModeMatch.NONE)
                    match.Touch(match.PotatoSeat, 0, Time.time);
                yield return null;
            }
            Assert.AreEqual(0, match.PotatoSeat, "seat 0 holds it");
            match.BurnFuse(Time.time);
            for (int i = 0; i < 5; i++)
                yield return null;
            Assert.IsTrue(match.IsOut(0));
            // Seat 1 (an idle test player) out too: seat 0 then watches a CPU driver on the move
            deadline = Time.realtimeSinceStartup + 20f;
            while (match.PotatoSeat != 1 && Time.realtimeSinceStartup < deadline)
            {
                if (match.PotatoSeat != ModeMatch.NONE && match.PotatoSeat != 1)
                    match.Touch(match.PotatoSeat, 1, Time.time);
                yield return null;
            }
            match.BurnFuse(Time.time);
            for (int i = 0; i < 5; i++)
                yield return null;

            CinemachineVirtualCamera cam = PlayerInstantiate.Instance.Roster[0].Player.GetComponentInChildren<OrbitalCamera>(true).virtualCameraMain;
            StringBuilder log = new StringBuilder("WATCH players=" + match.Players + "\n");
            float lastCam = cam.State.FinalOrientation.eulerAngles.y, lastTarget = 0f, camTravel = 0f, targetTravel = 0f;
            Transform lastFollow = null;
            int switches = 0;
            float next = 0f;
            for (float until = Time.realtimeSinceStartup + 15f; Time.realtimeSinceStartup < until;)
            {
                yield return null;
                float camYaw = cam.State.FinalOrientation.eulerAngles.y;
                Transform follow = cam.Follow;
                float targetYaw = follow != null ? follow.eulerAngles.y : 0f;
                if (follow != lastFollow)
                {
                    switches++;
                    log.AppendLine("  follow -> " + (follow != null ? follow.root.name + "/" + follow.name : "null") + " at " + Time.time.ToString("F2"));
                    lastFollow = follow;
                    lastTarget = targetYaw;
                }
                camTravel += Mathf.Abs(Mathf.DeltaAngle(lastCam, camYaw));
                targetTravel += Mathf.Abs(Mathf.DeltaAngle(lastTarget, targetYaw));
                lastCam = camYaw;
                lastTarget = targetYaw;
                if (Time.time >= next)
                {
                    next = Time.time + 0.25f;
                    log.AppendLine("  t=" + Time.time.ToString("F2") + " cam=" + camYaw.ToString("F0") + " target=" + targetYaw.ToString("F0")
                        + " diff=" + Mathf.DeltaAngle(targetYaw, camYaw).ToString("F0") + " camTravel=" + camTravel.ToString("F0")
                        + " targetTravel=" + targetTravel.ToString("F0") + " out=" + match.Out);
                }
            }
            log.AppendLine("WATCH switches=" + switches + " camTravel=" + camTravel + " targetTravel=" + targetTravel);
            Debug.Log(log.ToString());
            Assert.IsNotNull(lastFollow, "watching someone");
            Assert.AreEqual("Control", lastFollow.name, "follows what the bot steers, not its ball\n" + log);
            Assert.Greater(targetTravel, 20f, "the bot drove about");
            Assert.LessOrEqual(camTravel, targetTravel * 1.5f + 90f, "the view turns only as the bot does\n" + log);
        }
    }
}
