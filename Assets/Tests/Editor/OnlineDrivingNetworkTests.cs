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
    /// Driving together, in the real menu scene on this computer (127.0.0.1).
    /// - This machine hosts with the game.
    /// - Another machine is a session without the game: its scooter moves only when the test shares a pose for it, as
    ///   its own OnlineDriving would.
    /// - Another machine's scooter stays put until its owner shares a pose, then goes where its owner has it, showing
    ///   what it does. This machine's scooter reaches the other machine.
    /// Enters Play Mode (about 20 s each). No lambda captures a local: after EnterPlayMode even assigning one throws
    /// </summary>
    public class OnlineDrivingNetworkTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        const string THIS_COMPUTER = "127.0.0.1";
        const ushort PORT = 7795;
        const string VERSION = "test";
        const float WAIT = 15f;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (Application.isPlaying)
                yield return new ExitPlayMode();

            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            GameAuthority.Role = NetworkRole.Offline;
            SceneFlow.Current = null;
            HouseRules.Current = HouseRules.Playing = HouseRules.Normal;
        }

        [UnityTest]
        public IEnumerator AnotherMachinesScooter_StaysPut_UntilItsOwnerSharesAPose_ThenFollowsIt()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            float deadline = Time.realtimeSinceStartup + 60;
            while (!AtTitleScreen() && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;

            OnlineSession host = OnlineSession.Create(VERSION);
            OnlineGame.Attach(host);
            Assert.IsTrue(host.HostDirect(THIS_COMPUTER, PORT), "hosting");
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            OnlineSession other = OnlineSession.Create(VERSION); // another machine: a session without the game
            other.JoinDirect(THIS_COMPUTER, PORT);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Slot(1) != null && ScooterInSeat(other, 1) != null) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(Slot(1), "their scooter is in seat 2");
            BallDriving shown = ScooterIn(1);
            Vector3 podium = shown.Sphere.transform.position;

            // Their machine hasn't shared a pose yet: their scooter stays on its podium, never at the world's origin
            float until = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < until)
                yield return null;
            Assert.Less(Vector3.Distance(podium, shown.Sphere.transform.position), 0.01f, "on its podium");

            // Their machine shares a pose every frame, as its OnlineDriving would: a tier-1 drift, off the podium
            OnlineScooter theirs = ScooterInSeat(other, 1);
            ScooterPose pose = new ScooterPose
            {
                Ball = podium + new Vector3(4, 0, 2),
                Heading = 90f,
                ModelPosition = podium + new Vector3(4, -0.9f, 2),
                ModelRotation = Quaternion.Euler(-15, 95, 0),
            };
            DriveFlags drifting = new DriveFlags(false, true, false, 1, true, false);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Vector3.Distance(pose.Ball, shown.Sphere.transform.position) < 0.05f && shown.Drifting)
                && Time.realtimeSinceStartup < deadline)
            {
                theirs.Share(pose, drifting);
                yield return null;
            }

            Assert.Less(Vector3.Distance(pose.Ball, shown.Sphere.transform.position), 0.05f, "the ball");
            Assert.Less(Vector3.Distance(pose.Ball - new Vector3(0, BallDriving.SCOOTER_BELOW_BALL, 0), shown.transform.position), 0.05f, "the scooter");
            Assert.AreEqual(90f, shown.transform.eulerAngles.y, 1f, "its heading");
            Assert.Less(Vector3.Distance(pose.ModelPosition, shown.ScooterModel.position), 0.05f, "the model");
            Assert.IsTrue(shown.Drifting, "what it's doing");

            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            other.Leave();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (host.PlayersIn > 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            host.Leave();
            yield return null;
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        [UnityTest]
        public IEnumerator ThisMachinesScooter_ReachesTheOtherMachine()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            float deadline = Time.realtimeSinceStartup + 60;
            while (!AtTitleScreen() && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;

            OnlineSession host = OnlineSession.Create(VERSION);
            OnlineGame.Attach(host);
            Assert.IsTrue(host.HostDirect(THIS_COMPUTER, PORT), "hosting");
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            OnlineSession other = OnlineSession.Create(VERSION); // another machine: a session without the game
            other.JoinDirect(THIS_COMPUTER, PORT);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (ScooterInSeat(other, 0) == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            BallDriving mine = ScooterIn(0);
            OnlineScooter onOther = ScooterInSeat(other, 0);

            // This machine shares its scooter every frame, and the other machine has it where it is
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(onOther.HasPose && Vector3.Distance(mine.Sphere.transform.position, onOther.Pose.Ball) < 0.05f)
                && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.IsTrue(onOther.HasPose, "this machine shares its scooter");
            Assert.Less(Vector3.Distance(mine.Sphere.transform.position, onOther.Pose.Ball), 0.05f, "where it is");
            Assert.AreEqual(mine.transform.eulerAngles.y, onOther.Pose.Heading, 1f, "its heading");
            Assert.Less(Vector3.Distance(mine.ScooterModel.position, onOther.Pose.ModelPosition), 0.05f, "its model");

            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            other.Leave();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (host.PlayersIn > 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            host.Leave();
            yield return null;
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        const ushort RESULTS_PORT = 7839;

        // During the results each machine's reveal places every ball: another machine's pose moves nothing here then,
        // and it does again once the state moves on
        [UnityTest]
        public IEnumerator Results_RemoteScootersStopFollowingTheirOwners()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            float deadline = Time.realtimeSinceStartup + 60;
            while (!AtTitleScreen() && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            HouseRules.Current = new HouseRules(MatchLength.Short, true, true, false); // no CPU drivers in the empty seats

            OnlineSession host = OnlineSession.Create(VERSION);
            OnlineGame.Attach(host);
            Assert.IsTrue(host.HostDirect(THIS_COMPUTER, RESULTS_PORT), "hosting");
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            OnlineSession other = OnlineSession.Create(VERSION); // another machine: a session without the game
            other.JoinDirect(THIS_COMPUTER, RESULTS_PORT);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Slot(1) != null && ScooterInSeat(other, 1) != null) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(Slot(1), "their scooter is in seat 2");
            BallDriving shown = ScooterIn(1);
            OnlineScooter theirs = ScooterInSeat(other, 1);
            Vector3 podium = shown.Sphere.transform.position;

            // The results: their machine shares a pose every frame, off the podium, and their scooter here stays put
            GameManager.Instance.ApplyGameState(GameState.Results);
            Vector3 away = podium + new Vector3(4, 0, 2);
            for (float until = Time.realtimeSinceStartup + 2f; Time.realtimeSinceStartup < until;)
            {
                ShareAt(theirs, away);
                yield return null;
            }
            Assert.Less(Vector3.Distance(podium, shown.Sphere.transform.position), 0.01f, "the results place it, not its owner");

            // The state moves on: it follows its owner again
            GameManager.Instance.ApplyGameState(GameState.PlayerSelect);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (Vector3.Distance(away, shown.Sphere.transform.position) > 0.05f && Time.realtimeSinceStartup < deadline)
            {
                ShareAt(theirs, away);
                yield return null;
            }
            Assert.Less(Vector3.Distance(away, shown.Sphere.transform.position), 0.05f, "where its owner has it");

            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            other.Leave();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (host.PlayersIn > 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            host.Leave();
            yield return null;
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }

        const ushort HIDDEN_PORT = 7843;

        // Their machine shares this pose and these flags, as its OnlineDriving would
        static void ShareWith(OnlineScooter scooter, Vector3 spot, DriveFlags flags)
        {
            scooter.Share(new ScooterPose { Ball = spot, Heading = 0, ModelPosition = spot, ModelRotation = Quaternion.identity }, flags);
        }

        // Their rider at rest, shown: no wisp, its ball's collider on, not boosting, drifting or phasing
        static void AssertAtRest(BallDriving shown, Respawn respawn, string when)
        {
            Assert.IsFalse(respawn.RiderHidden, "their rider shows " + when);
            Assert.IsFalse(respawn.deathWisp.enabled, "no wisp " + when);
            Assert.IsFalse(shown.Boosting, "not boosting " + when);
            Assert.IsFalse(shown.Drifting, "not drifting " + when);
            Assert.AreEqual(0, shown.DriftTier, "no drift sparks " + when);
            Assert.IsFalse(shown.Phasing, "not phasing " + when);
        }

        // Their rider was hidden (a fall in the water) when the results came: here it shows at once, at rest, whatever its
        // owner shares meanwhile (still hidden, or shown again), its ball where the results put it. The next state follows
        // its owner again: pose and every flag
        [UnityTest]
        public IEnumerator Results_AHiddenRider_ShowsAtRest_ThenFollowsItsOwnerAgain()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            LogCollector log = new LogCollector();
            float deadline = Time.realtimeSinceStartup + 60;
            while (!AtTitleScreen() && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            HouseRules.Current = new HouseRules(MatchLength.Short, true, true, false); // no CPU drivers in the empty seats

            OnlineSession host = OnlineSession.Create(VERSION);
            OnlineGame.Attach(host);
            Assert.IsTrue(host.HostDirect(THIS_COMPUTER, HIDDEN_PORT), "hosting");
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            OnlineSession other = OnlineSession.Create(VERSION); // another machine: a session without the game
            other.JoinDirect(THIS_COMPUTER, HIDDEN_PORT);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Slot(1) != null && ScooterInSeat(other, 1) != null) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(Slot(1), "their scooter is in seat 2");
            BallDriving shown = ScooterIn(1);
            OnlineScooter theirs = ScooterInSeat(other, 1);
            Respawn respawn = shown.Sphere.GetComponent<Respawn>();
            Collider collider = shown.Sphere.GetComponent<SphereCollider>();
            Vector3 podium = shown.Sphere.transform.position;

            // Their rider fell in the water mid-boost, through a building, drifting: hidden here, only its wisp showing
            DriveFlags fell = new DriveFlags(true, true, true, 2, false, true, true);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(respawn.RiderHidden && shown.Boosting && shown.Phasing) && Time.realtimeSinceStartup < deadline)
            {
                ShareWith(theirs, podium, fell);
                yield return null;
            }
            Assert.IsTrue(respawn.RiderHidden && shown.Boosting && shown.Phasing, "hidden, boosting and phasing, as its owner has it");
            Assert.IsTrue(respawn.deathWisp.enabled, "its wisp shows");

            // The results come before its owner shows it again: at once (before any reveal takes its ball) it shows, at rest
            GameManager.Instance.ApplyGameState(GameState.Results);
            AssertAtRest(shown, respawn, "as the results come");
            Assert.IsTrue(collider.enabled, "its ball's collider back on, as the reveal finds it");

            // Its owner's word never comes: it stays shown, at rest, its ball put
            Vector3 away = podium + new Vector3(4, 0, 2);
            for (float until = Time.realtimeSinceStartup + 1f; Time.realtimeSinceStartup < until;)
            {
                ShareWith(theirs, away, fell);
                yield return null;
            }
            AssertAtRest(shown, respawn, "while its owner still has it hidden");
            Assert.Less(Vector3.Distance(podium, shown.Sphere.transform.position), 0.01f, "the results place it, not its owner");

            // Its owner shows it again, drifting: still at rest here, its ball put
            DriveFlags drifting = new DriveFlags(false, true, false, 1, true, false);
            for (float until = Time.realtimeSinceStartup + 1f; Time.realtimeSinceStartup < until;)
            {
                ShareWith(theirs, away, drifting);
                yield return null;
            }
            AssertAtRest(shown, respawn, "once its owner shows it again");
            Assert.Less(Vector3.Distance(podium, shown.Sphere.transform.position), 0.01f, "still where the results put it");

            // The state moves on (a rematch): its pose and every flag follow its owner again
            GameManager.Instance.ApplyGameState(GameState.PlayerSelect);
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(Vector3.Distance(away, shown.Sphere.transform.position) < 0.05f && shown.Drifting && shown.DriftTier == 1)
                && Time.realtimeSinceStartup < deadline)
            {
                ShareWith(theirs, away, drifting);
                yield return null;
            }
            Assert.Less(Vector3.Distance(away, shown.Sphere.transform.position), 0.05f, "where its owner has it");
            Assert.IsTrue(shown.Drifting && shown.DriftTier == 1, "drifting, as its owner has it");
            deadline = Time.realtimeSinceStartup + WAIT;
            while (!(respawn.RiderHidden && shown.Boosting && shown.Phasing) && Time.realtimeSinceStartup < deadline)
            {
                ShareWith(theirs, away, fell);
                yield return null;
            }
            Assert.IsTrue(respawn.RiderHidden && shown.Boosting && shown.Phasing, "hidden, boosting and phasing again, as its owner has it");

            log.MachinesLeave(); // Windows may report a leaving machine's closed port: see LogCollector.CLOSED_PORT
            other.Leave();
            deadline = Time.realtimeSinceStartup + WAIT;
            while (host.PlayersIn > 1 && Time.realtimeSinceStartup < deadline)
                yield return null;
            host.Leave();
            yield return null;
            log.Dispose();
            Assert.IsEmpty(log.Problems, "Errors:\n\n" + string.Join("\n\n", log.Problems));
        }
    }
}
