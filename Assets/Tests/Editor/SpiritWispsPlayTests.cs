using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using static DoA.Tests.TestHelpers;

namespace DoA.Tests
{
    /// <summary>
    /// In a real local match: player one boosts past player two. The wisps come with the boost and go after it,
    /// player two's camera draws it and player one's doesn't. Then both boost, for player two's purple view. What each
    /// sees is saved to Logs/spirit-wisps, with a camera ahead, one beside and one 45 m off. No lambda captures a local
    /// (see BotDriverPlayTests)
    /// </summary>
    public class SpiritWispsPlayTests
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
            public void Boost()
            {
                Accelerate = 1f;
                BoostButton?.Invoke(true);
            }
        }

        static SpiritWisps watched;
        static readonly HashSet<Camera> drew = new HashSet<Camera>(), skipped = new HashSet<Camera>();

        // After BoostFlare's own hiding: it subscribed first
        static void Watch(ScriptableRenderContext context, Camera camera)
        {
            if (watched != null && watched.Showing)
                (watched.Renderer.enabled ? drew : skipped).Add(camera);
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
        public IEnumerator ABoost_ShowsToTheRival_NotForTheBooster()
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

            BallDriving one = OrderSync.HandlerIn(0).GetComponent<BallDriving>(), two = OrderSync.HandlerIn(1).GetComponent<BallDriving>();
            deadline = Time.realtimeSinceStartup + 40;
            while ((one.Frozen || two.Frozen) && Time.realtimeSinceStartup < deadline)
                yield return null;
            for (float until = Time.time + 1f; Time.time < until;)
                yield return null;

            string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "spirit-wisps");
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);

            Vector3 way = Vector3.ProjectOnPlane(one.transform.forward, Vector3.up).normalized, side = Vector3.Cross(Vector3.up, way);
            Vector3 start = one.Sphere.transform.position;
            ScooterLook.ShowColour(two.transform.parent.gameObject, ClashRingsPlayTests.Colour("Ghost Color 3"));
            PlayerCameraResizer viewOne = one.GetComponentInParent<PlayerCameraResizer>(), viewTwo = two.GetComponentInParent<PlayerCameraResizer>();
            viewOne.referenceCam.targetTexture = new RenderTexture(W, H, 24);
            viewTwo.referenceCam.targetTexture = new RenderTexture(W, H, 24);
            Camera ahead = Extra(viewOne.referenceCam), beside = Extra(viewOne.referenceCam), far = Extra(viewOne.referenceCam);
            SpiritWisps wispsOne = one.GetComponentInChildren<SpiritWisps>(true), wispsTwo = two.GetComponentInChildren<SpiritWisps>(true);
            Assert.IsNotNull(wispsOne);
            Assert.IsFalse(wispsOne.Showing, "out before the boost");

            // Player one boosts past player two; then two boosts past one's side, with one boosting too
            string[] rounds = { "past", "both" };
            for (int round = 0; round < rounds.Length; round++)
            {
                Drive first = new Drive(), second = new Drive();
                one.DriveInput = first;
                two.DriveInput = second;
                deadline = Time.realtimeSinceStartup + 30;
                while ((one.Boosting || two.Boosting || one.BoostElapsedTime < one.BoostTimerMaxTime || two.BoostElapsedTime < two.BoostTimerMaxTime) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Put(one, start + (round == 0 ? Vector3.zero : way * 5f), way);
                Put(two, start + side * 2.5f + (round == 0 ? way * 5f : Vector3.zero), way);
                for (float until = Time.time + 1.5f; Time.time < until;)
                    yield return null;

                watched = wispsOne;
                drew.Clear();
                skipped.Clear();
                RenderPipelineManager.beginCameraRendering += Watch;
                Time.captureDeltaTime = 1f / 30f;
                first.Boost();
                if (round == 1)
                    second.Boost();
                Assert.IsTrue(one.Boosting, "boosting");

                bool shown = false;
                for (int frame = 0; frame <= 45; frame++)
                {
                    yield return null;
                    shown |= wispsOne.Showing;
                    Vector3 ghost = one.transform.position;
                    Aim(ahead, ghost + way * 12f + side * 3f + Vector3.up * 5f, ghost + Vector3.up);
                    Aim(beside, ghost + side * 9f + way * 2f + Vector3.up * 3f, ghost + Vector3.up);
                    Aim(far, ghost - way * 45f + side * 4f + Vector3.up * 6.3f, ghost + Vector3.up * 2f);
                    if (frame % 5 != 0)
                        continue;
                    string stem = Path.Combine(folder, rounds[round] + "_" + frame.ToString("00") + "_");
                    Save(viewOne.referenceCam, stem + "one.png");
                    Save(viewTwo.referenceCam, stem + "two.png");
                    Save(ahead, stem + "ahead.png");
                    Save(beside, stem + "beside.png");
                    Save(far, stem + "far.png");
                }
                Time.captureDeltaTime = 0f;
                RenderPipelineManager.beginCameraRendering -= Watch;

                Assert.IsTrue(shown, "it shows");
                Assert.IsTrue(drew.Contains(viewTwo.referenceCam), rounds[round] + ": the rival's camera draws it");
                Assert.IsFalse(drew.Contains(viewOne.referenceCam), rounds[round] + ": the booster's doesn't");
                Assert.IsTrue(skipped.Contains(viewOne.referenceCam), rounds[round] + ": because it's hidden there");

                first.Accelerate = second.Accelerate = 0f;
                deadline = Time.realtimeSinceStartup + 10;
                while (one.Boosting && Time.realtimeSinceStartup < deadline)
                    yield return null;
                for (float until = Time.time + SpiritWisps.CLOSES + 0.2f; Time.time < until;)
                    yield return null;
                Assert.IsFalse(wispsOne.Showing, "out after the boost");
            }
            viewOne.referenceCam.targetTexture = viewTwo.referenceCam.targetTexture = null;
        }

        static Camera Extra(Camera like)
        {
            Camera made = Object.Instantiate(like.gameObject).GetComponent<Camera>();
            foreach (Behaviour part in made.GetComponents<Behaviour>())
                part.enabled = part is Camera || part is UniversalAdditionalCameraData;
            made.targetTexture = new RenderTexture(W, H, 24);
            made.rect = new Rect(0f, 0f, 1f, 1f);
            made.fieldOfView = 60f;
            return made;
        }

        static void Aim(Camera camera, Vector3 from, Vector3 at)
        {
            camera.transform.position = from;
            camera.transform.LookAt(at);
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
