using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using static DoA.Tests.TestHelpers;

namespace DoA.Tests
{
    /// <summary>
    /// In a real local match: a player boosting through a house tears it once going in and once coming out, the other
    /// player's camera draws that and their own never does. No lambda captures a local (see BotDriverPlayTests)
    /// </summary>
    public class SpiritTearsPlayTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        static readonly HouseRules NO_BOTS = new HouseRules(MatchLength.Normal, true, true, false);

        // Full throttle straight ahead, with a boost button
        class BoostButtonDrive : IDriveInput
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
            public void Press() => BoostButton?.Invoke(true);
        }

        // What each camera drew, read as it starts to draw (after SpiritTears has hidden the sheets from their owner)
        static readonly HashSet<Camera> drew = new HashSet<Camera>();
        static readonly HashSet<Camera> seen = new HashSet<Camera>();
        static readonly HashSet<Transform> opened = new HashSet<Transform>();
        static readonly List<MeshRenderer> sheets = new List<MeshRenderer>();

        static void Watch(ScriptableRenderContext context, Camera camera)
        {
            seen.Add(camera);
            foreach (MeshRenderer sheet in sheets)
            {
                if (sheet != null && sheet.gameObject.activeSelf && sheet.enabled)
                    drew.Add(camera);
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            RenderPipelineManager.beginCameraRendering -= Watch;
            HouseRules.Current = HouseRules.Playing = HouseRules.Normal;
            if (Application.isPlaying)
                yield return new ExitPlayMode();
            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            SceneFlow.Current = null;
        }

        [UnityTest]
        public IEnumerator BoostingThroughAHouse_TearsItForTheOthersOnly()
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

            BallDriving ghost = OrderSync.HandlerIn(0).GetComponent<BallDriving>();
            BallDriving rival = OrderSync.HandlerIn(1).GetComponent<BallDriving>();
            deadline = Time.realtimeSinceStartup + 40;
            while (ghost.Frozen && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(ghost.GetComponent<SpiritTears>(), "TrailHandler gives every scooter its tears");

            // On the street in front of a house, facing it; the rival beside, facing it too
            List<WallHit> walls = SpiritTearCapture.OpenWalls();
            deadline = Time.realtimeSinceStartup + 20;
            while (!walls.Exists(IsHouse) && Time.realtimeSinceStartup < deadline)
            {
                yield return new WaitForSeconds(0.5f);
                walls = SpiritTearCapture.OpenWalls(); // the town can still be loading
            }
            WallHit wall = walls.Find(IsHouse);
            Assert.IsNotNull(wall.wall, "a house with an open street in front");
            Put(ghost, wall.point + wall.normal * 11f, -wall.normal);
            BoostButtonDrive button = new BoostButtonDrive();
            ghost.DriveInput = button;
            Put(rival, wall.point + wall.normal * 10f + Vector3.Cross(wall.up, wall.normal) * 5f, -wall.normal);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();

            PlayerCameraResizer own = ghost.GetComponentInParent<PlayerCameraResizer>(), other = rival.GetComponentInParent<PlayerCameraResizer>();
            // Batch mode draws no camera on the screen, but it does draw them to textures
            RenderTexture ownPicture = new RenderTexture(960, 540, 24), otherPicture = new RenderTexture(960, 540, 24);
            own.referenceCam.targetTexture = ownPicture;
            other.referenceCam.targetTexture = otherPicture;
            string folder = System.IO.Path.Combine(System.IO.Directory.GetParent(Application.dataPath).FullName, "Logs", "spirit-tear-live");
            System.IO.Directory.CreateDirectory(folder);
            int frame = 0;
            float nextPicture = 0f;

            seen.Clear();
            sheets.Clear();
            drew.Clear();
            opened.Clear();
            foreach (MeshRenderer sheet in Object.FindObjectsOfType<MeshRenderer>(true))
            {
                if (sheet.name == "Spirit Tear")
                    sheets.Add(sheet);
            }
            Assert.AreEqual(2 * SpiritTears.POOL, sheets.Count, "both scooters' sheets are ready");
            RenderPipelineManager.beginCameraRendering += Watch;

            // Steady steps: on a busy machine one slow frame can cross a whole house, and phasing is looked for once a frame
            Time.captureDeltaTime = 1f / 30f;
            button.Press();
            Assert.IsTrue(ghost.Boosting, "boosting");
            string trace = wall.wall.name + " at " + wall.point.ToString("0.0") + ": ";
            bool wasInside = false;
            deadline = Time.realtimeSinceStartup + 60;
            float began = Time.time;
            while (Time.realtimeSinceStartup < deadline && Time.time < began + 8f && (ghost.Boosting || ghost.Phasing || Time.time < began + 1f))
            {
                yield return null;
                wasInside |= ghost.Phasing;
                if (opened.Count > 0 && frame < 16 && Time.time > nextPicture)
                {
                    // For a look (Logs/spirit-tear-live)
                    nextPicture = Time.time + 0.08f;
                    Save(otherPicture, System.IO.Path.Combine(folder, "rival_" + frame.ToString("00") + ".png"));
                    Save(ownPicture, System.IO.Path.Combine(folder, "own_" + frame.ToString("00") + ".png"));
                    frame++;
                }
                foreach (MeshRenderer sheet in sheets)
                {
                    if (sheet.gameObject.activeSelf && opened.Add(sheet.transform))
                        trace += "tear " + sheet.transform.position.ToString("0.0") + " x" + sheet.transform.localScale.x.ToString("0.0") + " with the ghost at " + ghost.Sphere.transform.position.ToString("0.0") + "; ";
                }
            }
            Time.captureDeltaTime = 0f;
            RenderPipelineManager.beginCameraRendering -= Watch;
            own.referenceCam.targetTexture = null;
            other.referenceCam.targetTexture = null;
            Debug.Log("SpiritTears play test: " + trace);

            Assert.IsTrue(wasInside, "it went through: " + trace);
            Assert.GreaterOrEqual(opened.Count, 2, "in and out: " + trace);
            Assert.AreEqual(0, opened.Count % 2, "a way out for each way in: " + trace);

            Assert.IsTrue(seen.Contains(own.referenceCam) && seen.Contains(other.referenceCam), "both players' cameras draw");
            Assert.IsTrue(drew.Contains(other.referenceCam), "the rival's camera draws it");
            Assert.IsFalse(drew.Contains(own.referenceCam), "the ghost's own doesn't");
            Assert.IsFalse(drew.Contains(own.phaseCamera), "nor its phase camera");
        }

        static void Save(RenderTexture picture, string path)
        {
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = picture;
            Texture2D copy = new Texture2D(picture.width, picture.height, TextureFormat.RGB24, false);
            copy.ReadPixels(new Rect(0, 0, picture.width, picture.height), 0, 0);
            RenderTexture.active = before;
            System.IO.File.WriteAllBytes(path, copy.EncodeToPNG());
            Object.Destroy(copy);
        }

        static bool IsHouse(WallHit wall) { return wall.wall.name.StartsWith("Generic_0"); }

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
