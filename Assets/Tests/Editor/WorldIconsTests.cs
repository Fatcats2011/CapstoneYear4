using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DoA.Tests
{
    /// <summary>
    /// Everything the icon camera sees (the arrows over the other players, the orders' packages) is on the screen, through
    /// walls and just the same, with no icon camera drawing it: the HUD's camera does (WorldIcons)
    /// </summary>
    public class WorldIconsTests
    {
        const int SIZE = 128;
        readonly TestObjects objects = new TestObjects();
        RenderTexture screen;
        Texture2D picture;

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
            Object.DestroyImmediate(screen);
            Object.DestroyImmediate(picture);
        }

        Camera View(string name, int mask, CameraRenderType type)
        {
            Camera camera = objects.NewGameObject(name).AddComponent<Camera>();
            camera.cullingMask = mask;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.aspect = 1f;
            camera.GetUniversalAdditionalCameraData().renderType = type;
            return camera;
        }


        static void Call(object on, string method)
        {
            on.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(on, null);
        }

        [TestCase(1)] // a player's renderers in the URP asset: the main one, and the one while phasing
        [TestCase(5)]
        public void EveryIcon_IsDrawnByTheHud_ThroughAWall(int renderer)
        {
            const int ICONS = 24;
            screen = new RenderTexture(SIZE, SIZE, 24);
            picture = new Texture2D(SIZE, SIZE, TextureFormat.RGB24, false);
            Camera view = View("View", 1, CameraRenderType.Base), eye = View("Eye", 1 << ICONS, CameraRenderType.Overlay), hud = View("Hud", 1 << 5, CameraRenderType.Overlay);
            view.targetTexture = screen;
            view.GetUniversalAdditionalCameraData().SetRenderer(renderer);
            view.GetUniversalAdditionalCameraData().cameraStack.Add(eye);
            view.GetUniversalAdditionalCameraData().cameraStack.Add(hud);
            foreach (Camera camera in new[] { view, eye })
                camera.transform.position = new Vector3(0f, 6000f, 0f);
            hud.transform.position = new Vector3(500f, 7000f, 0f); // the HUD's camera stays somewhere of its own

            GameObject wall = objects.NewGameObject("Wall");
            wall.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            wall.AddComponent<MeshRenderer>().sharedMaterial = UnityEditor.AssetDatabase.GetBuiltinExtraResource<Material>("Default-Material.mat");
            wall.transform.position = new Vector3(0f, 6000f, 5f);
            wall.transform.localScale = new Vector3(50f, 50f, 1f);

            // Anything on the icon camera's layers: a far icon, and a nearer one over half of it
            Icon("Far", ICONS, 10f, 0f, Color.green);
            Icon("Near", ICONS, 9f, 2f, Color.red);

            GameObject player = objects.NewGameObject("Player");
            WorldIcons.Attach(player, eye, hud, view);
            WorldIcons icons = player.GetComponent<WorldIcons>();
            Call(icons, "OnEnable");
            try
            {
                Color[] before = Picture(view);
                icons.LateUpdate();
                Color[] after = Picture(view);

                Assert.IsFalse(eye.enabled, "no camera of its own");
                Color far = before[SIZE * SIZE / 2 + SIZE / 2 - 8], near = before[SIZE * SIZE / 2 + SIZE / 2 + 8];
                Assert.Greater(far.g, far.r + 0.3f, "the icon camera drew the far one: " + far);
                Assert.Greater(near.r, near.g + 0.3f, "and the near one over it: " + near);
                for (int x = SIZE / 2 - 15; x < SIZE / 2 + 40; x++) // across both icons: the wall round them has the view's own grain
                {
                    Color was = before[SIZE * SIZE / 2 + x], now = after[SIZE * SIZE / 2 + x];
                    Assert.Less(Mathf.Abs(now.r - was.r) + Mathf.Abs(now.g - was.g) + Mathf.Abs(now.b - was.b), 0.02f, "the same at " + x + ": " + was + " became " + now);
                }
            }
            finally
            {
                Call(icons, "OnDisable");
            }
        }

        void Icon(string name, int layer, float away, float aside, Color colour)
        {
            SpriteRenderer icon = objects.NewGameObject(name).AddComponent<SpriteRenderer>();
            icon.transform.position = new Vector3(aside, 6000f, away);
            icon.gameObject.layer = layer;
            icon.color = colour;
            icon.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 1f);
        }

        Color[] Picture(Camera view)
        {
            view.Render();
            RenderTexture was = RenderTexture.active;
            RenderTexture.active = screen;
            picture.ReadPixels(new Rect(0, 0, SIZE, SIZE), 0, 0);
            RenderTexture.active = was;
            return picture.GetPixels();
        }
    }
}
