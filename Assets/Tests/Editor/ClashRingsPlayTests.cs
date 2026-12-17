using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    /// In a real local match: two boosting players drive into each other. One shockwave, not one for each of them, in both
    /// their colours, and both their cameras draw it. Their views, and a rival's beside the street, are saved to
    /// Logs/clash-ring-match for a look. No lambda captures a local (see BotDriverPlayTests)
    /// </summary>
    public class ClashRingsPlayTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        static readonly HouseRules NO_BOTS = new HouseRules(MatchLength.Normal, true, true, false);

        // Full throttle straight ahead once it boosts, with a boost button
        class BoostButtonDrive : IDriveInput
        {
            public float Steer => 0f;
            public float Accelerate { get; private set; }
            public float Brake => 0f;
            public float CameraX => 0f;
            public float CameraY => 0f;
            public bool LookBehind => false;
#pragma warning disable 67
            public event System.Action<bool> DriftButton;
            public event System.Action<bool> BoostButton;
            public event System.Action<Vector2> EmotePad;
#pragma warning restore 67
            public void Press()
            {
                Accelerate = 1f;
                BoostButton?.Invoke(true);
            }
        }

        static readonly HashSet<Camera> drew = new HashSet<Camera>();

        static int Showing()
        {
            int showing = 0;
            foreach (MeshRenderer part in ClashRings.Ready().GetComponentsInChildren<MeshRenderer>())
                showing += part.name == "Clash Ring" && part.enabled ? 1 : 0;
            return showing;
        }

        static void Watch(ScriptableRenderContext context, Camera camera)
        {
            if (Showing() > 0)
                drew.Add(camera);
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
        public IEnumerator TwoBoostingPlayers_HitHeadOn_OneRingForBoth()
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

            // Facing each other on the street it starts on, 16 m apart
            Vector3 way = Vector3.ProjectOnPlane(one.transform.forward, Vector3.up).normalized;
            Vector3 start = one.Sphere.transform.position;
            Put(one, start, way);
            Put(two, start + way * 16f, -way);
            // Two of the colours hardest to see in a boosting player's purple view
            ScooterLook.ShowColour(one.transform.parent.gameObject, Colour("Ghost Color 1"));
            ScooterLook.ShowColour(two.transform.parent.gameObject, Colour("Ghost Color 5"));
            BoostButtonDrive first = new BoostButtonDrive(), second = new BoostButtonDrive();
            one.DriveInput = first;
            two.DriveInput = second;
            for (float until = Time.time + 1.5f; Time.time < until;) // their cameras come round behind them
                yield return null;

            // Batch mode draws no camera on the screen, but it does draw them to textures
            PlayerCameraResizer viewOne = one.GetComponentInParent<PlayerCameraResizer>(), viewTwo = two.GetComponentInParent<PlayerCameraResizer>();
            viewOne.referenceCam.targetTexture = new RenderTexture(W, H, 24);
            viewTwo.referenceCam.targetTexture = new RenderTexture(W, H, 24);
            Camera rival = Object.Instantiate(viewOne.referenceCam.gameObject).GetComponent<Camera>();
            foreach (Behaviour part in rival.GetComponents<Behaviour>())
                part.enabled = part is Camera || part is UnityEngine.Rendering.Universal.UniversalAdditionalCameraData;
            rival.targetTexture = new RenderTexture(W, H, 24);
            rival.fieldOfView = 60f;
            Vector3 meet = (one.Sphere.transform.position + two.Sphere.transform.position) / 2f;
            rival.transform.position = meet - way * 17f + Vector3.Cross(Vector3.up, way) * 5f + Vector3.up * 5.5f;
            rival.transform.LookAt(meet + Vector3.up);
            string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "clash-ring-match");
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            Time.captureDeltaTime = 1f / 30f;
            int frame = 0;
            drew.Clear();
            RenderPipelineManager.beginCameraRendering += Watch;

            first.Press();
            second.Press();
            Assert.IsTrue(one.Boosting && two.Boosting, "both boosting");

            int most = 0, rings = 0;
            bool was = false;
            Vector3 axis = Vector3.zero;
            Color colourA = Color.clear, colourB = Color.clear;
            string trace = "";
            for (float until = Time.time + 2f; Time.time < until;)
            {
                yield return null;
                int showing = Showing();
                most = Mathf.Max(most, showing);
                if (showing > 0 && !was)
                {
                    rings++;
                    trace += "ring with the two " + Vector3.Distance(one.Sphere.transform.position, two.Sphere.transform.position).ToString("0.0") + " m apart; ";
                    MaterialPropertyBlock block = new MaterialPropertyBlock();
                    foreach (MeshRenderer part in ClashRings.Ready().GetComponentsInChildren<MeshRenderer>())
                        part.GetPropertyBlock(block);
                    axis = block.GetVector("_Axis");
                    colourA = block.GetColor("_ColourA");
                    colourB = block.GetColor("_ColourB");
                }
                was = showing > 0;
                if (rings > 0 && frame <= 24)
                {
                    if (frame % 3 == 0)
                    {
                        Save(viewOne.referenceCam, Path.Combine(folder, "one_" + frame.ToString("00") + ".png"));
                        Save(viewTwo.referenceCam, Path.Combine(folder, "two_" + frame.ToString("00") + ".png"));
                        Save(rival, Path.Combine(folder, "rival_" + frame.ToString("00") + ".png"));
                    }
                    frame++;
                }
            }
            Time.captureDeltaTime = 0f;
            RenderPipelineManager.beginCameraRendering -= Watch;
            viewOne.referenceCam.targetTexture = viewTwo.referenceCam.targetTexture = null;
            trace += "ended " + Vector3.Distance(one.Sphere.transform.position, two.Sphere.transform.position).ToString("0.0") + " m apart, axis " + axis.ToString("0.00") + " way " + way.ToString("0.00");
            Debug.Log("ClashRings play test: " + trace);

            Assert.AreEqual(1, rings, "once: " + trace);
            Assert.AreEqual(1, most, "one for both: " + trace);
            Assert.Greater(Mathf.Abs(Vector3.Dot(axis, way)), 0.9f, "split across the street: " + trace);
            Assert.AreNotEqual(colourA, colourB, "a half each in their own colour");
            Assert.IsTrue(drew.Contains(viewOne.referenceCam), "player one's camera draws it");
            Assert.IsTrue(drew.Contains(viewTwo.referenceCam), "and player two's");
        }

        internal static PlayerColorInformationSO Colour(string material)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:PlayerColorInformationSO"))
            {
                PlayerColorInformationSO colour = AssetDatabase.LoadAssetAtPath<PlayerColorInformationSO>(AssetDatabase.GUIDToAssetPath(guid));
                if (colour.colorMaterial != null && colour.colorMaterial.name == material)
                    return colour;
            }
            return null;
        }

        const int W = 960, H = 540;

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
