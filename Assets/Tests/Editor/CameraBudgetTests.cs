using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// Which cameras need to render (CameraBudget): a player's view isn't drawn while a full-screen camera covers it (the
    /// cutscene and results cameras), and the menu preview camera only renders in player select, the one place its
    /// picture is shown. See docs/performance.md
    /// </summary>
    public class CameraBudgetTests
    {
        static readonly Rect Full = new Rect(0f, 0f, 1f, 1f);

        [Test]
        public void Covers_AFullScreenCameraDrawnOverThePlayers()
        {
            Assert.IsTrue(CameraBudget.Covers(false, Full, CameraClearFlags.Skybox, 20f), "the cutscene camera");
            Assert.IsTrue(CameraBudget.Covers(false, Full, CameraClearFlags.SolidColor, 100f), "the results camera");
        }

        [Test]
        public void Covers_NotAPlayersOwnCameraOrADepthOnlyOne()
        {
            Assert.IsFalse(CameraBudget.Covers(false, Full, CameraClearFlags.Skybox, 1f), "a player's main camera");
            Assert.IsFalse(CameraBudget.Covers(false, Full, CameraClearFlags.Depth, 20f), "draws over without clearing");
            Assert.IsFalse(CameraBudget.Covers(false, Full, CameraClearFlags.Nothing, 20f));
            Assert.IsFalse(CameraBudget.Covers(true, Full, CameraClearFlags.Skybox, 20f), "renders into a texture");
            Assert.IsFalse(CameraBudget.Covers(false, new Rect(0f, 0f, 0.5f, 1f), CameraClearFlags.Skybox, 20f), "half the screen");
        }

        [Test]
        public void TheBackdrop_IsTheCameraThatDrawsOnlyBlack()
        {
            Assert.IsTrue(CameraBudget.IsBackdrop(false, Full, CameraClearFlags.SolidColor, 0f, 0));
            Assert.IsFalse(CameraBudget.IsBackdrop(false, Full, CameraClearFlags.SolidColor, 0f, 1), "draws something");
            Assert.IsFalse(CameraBudget.IsBackdrop(false, Full, CameraClearFlags.SolidColor, 100f, 0), "over everything");
            Assert.IsFalse(CameraBudget.IsBackdrop(true, Full, CameraClearFlags.SolidColor, 0f, 0), "into a texture");
            Assert.IsFalse(CameraBudget.IsBackdrop(false, new Rect(0f, 0f, 0.5f, 0.5f), CameraClearFlags.SolidColor, 0f, 0), "a quarter");
        }

        [TestCase("Assets/Scenes/Design Scene(Main).unity")]
        [TestCase("Assets/Scenes/FinalAreaScene.unity")]
        public void EachMatchScene_HasOneBackdrop(string path)
        {
            UnityEngine.SceneManagement.Scene scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                int found = 0;
                foreach (GameObject root in scene.GetRootGameObjects())
                    foreach (Camera camera in root.GetComponentsInChildren<Camera>(true))
                        found += CameraBudget.IsBackdrop(camera.targetTexture != null, camera.rect, camera.clearFlags, camera.depth, camera.cullingMask) ? 1 : 0;
                Assert.AreEqual(1, found);
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
            }
        }

        // 3 players leave a quarter of the screen black: only then, or with a view off, is the backdrop needed
        [TestCase(1, false)]
        [TestCase(2, false)]
        [TestCase(3, true)]
        [TestCase(4, false)]
        public void TheBackdrop_IsDrawnOnlyWhereNoViewIs(int players, bool drawn)
        {
            System.Collections.Generic.List<GameObject> made = new System.Collections.Generic.List<GameObject>();
            System.Collections.Generic.List<PlayerCameraResizer> views = new System.Collections.Generic.List<PlayerCameraResizer>();
            try
            {
                Camera backdrop = new GameObject("Black Camera").AddComponent<Camera>();
                made.Add(backdrop.gameObject);
                backdrop.cullingMask = 0;
                backdrop.clearFlags = CameraClearFlags.SolidColor;
                backdrop.depth = 0f;
                for (int i = 0; i < players; i++)
                {
                    PlayerCameraResizer view = new GameObject("View " + i).AddComponent<PlayerCameraResizer>();
                    made.Add(view.gameObject);
                    view.referenceCam = view.gameObject.AddComponent<Camera>();
                    view.referenceCam.rect = players == 1 ? Full : players == 2 ? new Rect(i * 0.5f, 0f, 0.5f, 1f) : new Rect(i % 2 * 0.5f, i / 2 * 0.5f, 0.5f, 0.5f);
                    views.Add(view);
                }

                CameraBudget.ShowBackdrop(views);
                Assert.AreEqual(drawn, backdrop.enabled);

                views[0].referenceCam.enabled = false;
                CameraBudget.ShowBackdrop(views);
                Assert.IsTrue(backdrop.enabled, "back as soon as a view stops drawing");
            }
            finally
            {
                foreach (GameObject thing in made)
                    Object.DestroyImmediate(thing);
            }
        }

        [Test]
        public void PreviewShown_OnlyInPlayerSelect()
        {
            Assert.IsTrue(CameraBudget.PreviewShown(GameState.PlayerSelect));
            foreach (GameState state in new[] { GameState.Menu, GameState.Options, GameState.Credits, GameState.Loading,
                GameState.StartingCutscene, GameState.Tutorial, GameState.Begin, GameState.MainLoop, GameState.FinalPackage,
                GameState.Results, GameState.Paused })
                Assert.IsFalse(CameraBudget.PreviewShown(state), state.ToString());
        }
    }
}
