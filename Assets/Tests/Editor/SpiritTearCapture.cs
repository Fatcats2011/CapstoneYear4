using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DoA.Tests
{
    /// <summary>
    /// Not a check: pictures of the tear a boosting ghost leaves (SpiritTears) on the match scene's own buildings, to
    /// Logs/spirit-tear, for a look (run by name). Each building with an open street in front: going in and coming out, in
    /// a different ghost colour each, then one near a corner, one closing, and one as the boosting player's camera has it
    /// </summary>
    public class SpiritTearCapture
    {
        const string SCENE = "Assets/Scenes/Design Scene(Main).unity";
        const string AVATAR = "Assets/Prefabs/Player Prefabs/PlayerAvatar.prefab";
        const int W = 960, H = 540;

        // What a driving player's camera draws (Player - Cinemachine.prefab, drivingMask), without the phase view's layer
        const int DRIVING_MASK = 809501343 & ~(1 << 8);

        [Test, Explicit]
        public void SpiritTearCapture_FilmsTheWalls()
        {
            string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "spirit-tear");
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);

            EditorSceneManager.OpenScene(SCENE);
            Physics.SyncTransforms();
            List<WallHit> walls = OpenWalls();
            File.WriteAllLines(Path.Combine(folder, "walls.txt"), walls.Select(w => w.wall.name + " " + w.point + " faces " + w.normal));
            Assert.IsNotEmpty(walls, "a wall with a street in front");

            Material[] colours = AssetDatabase.FindAssets("t:PlayerColorInformationSO")
                .Select(g => AssetDatabase.LoadAssetAtPath<PlayerColorInformationSO>(AssetDatabase.GUIDToAssetPath(g)).colorMaterial).ToArray();

            GameObject avatar = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AVATAR));
            Renderer body = avatar.transform.Find(ScooterLook.GHOST).GetComponent<Renderer>();
            GameObject control = avatar.transform.Find("Control").gameObject;
            SpiritTears tears = control.AddComponent<SpiritTears>();
            tears.OnEnable();

            GameObject cameraObject = new GameObject("Capture Camera");
            Camera cam = cameraObject.AddComponent<Camera>();
            cam.fieldOfView = 60f;
            cam.farClipPlane = 600f;
            cam.cullingMask = DRIVING_MASK;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            cam.GetUniversalAdditionalCameraData().SetRenderer(1);
            RenderTexture target = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = target;

            for (int i = 0; i < Mathf.Min(8, walls.Count); i++)
            {
                WallHit hit = walls[i * walls.Count / Mathf.Min(8, walls.Count)];
                Material[] skin = body.sharedMaterials;
                skin[0] = colours[i % colours.Length];
                body.sharedMaterials = skin;
                string stem = i + "_" + hit.wall.name;

                // Going in: the scooter's back half still out
                hit.leaving = false;
                Place(avatar, hit, -0.2f, -hit.normal);
                tears.Show(hit);
                tears.Step(0.14f);
                Look(cam, hit, i % 2 == 0 ? 5f : -5f, 10f, 4.5f);
                Shoot(cam, target, Path.Combine(folder, stem + "_in.png"));
                if (i == 0)
                {
                    PlayerCameraResizer view = avatar.AddComponent<PlayerCameraResizer>();
                    view.referenceCam = cam;
                    tears.OnDisable();
                    tears.OnEnable();
                    tears.Show(hit);
                    tears.Step(0.14f);
                    Shoot(cam, target, Path.Combine(folder, stem + "_in_OWNER.png"));
                    Object.DestroyImmediate(view);
                    tears.OnDisable();
                    tears.OnEnable();
                    tears.Show(hit);
                    tears.Step(0.14f);
                }
                tears.Step(0.5f);
                avatar.transform.position += Vector3.down * 500f;
                Shoot(cam, target, Path.Combine(folder, stem + "_in_closing.png"));
                tears.Step(5f);

                hit.leaving = true;
                Place(avatar, hit, 1.6f, hit.normal);
                tears.Show(hit);
                tears.Step(0.14f);
                Shoot(cam, target, Path.Combine(folder, stem + "_out.png"));
                tears.Step(5f);
            }

            // Near a corner, and far down the street
            WallHit corner = walls[0];
            Vector3 along = Vector3.Cross(corner.up, corner.normal);
            corner.point = corner.wall.ClosestPoint(corner.point + along * 30f) - along * 0.3f;
            Place(avatar, corner, -0.2f, -corner.normal);
            tears.Show(corner);
            tears.Step(0.14f);
            Look(cam, corner, 4f, 10f, 4.5f);
            Shoot(cam, target, Path.Combine(folder, "corner.png"));
            tears.Step(5f);
            tears.OnDisable();
        }

        // Spots on the houses' walls with nothing in the way for 12 m in front, 1 m off the ground
        internal static List<WallHit> OpenWalls()
        {
            List<WallHit> found = new List<WallHit>();
            foreach (BoxCollider box in Object.FindObjectsOfType<BoxCollider>().Where(WallCrossing.IsBuilding).OrderBy(b => b.name).ThenBy(b => b.bounds.center.x))
            {
                foreach (Vector3 way in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                {
                    Vector3 from = box.bounds.center + way * 40f;
                    from.y = box.bounds.min.y + 1.5f;
                    if (!box.Raycast(new Ray(from, -way), out RaycastHit wall, 60f))
                        continue;
                    Vector3 street = wall.point + wall.normal * 12f;
                    if (!Physics.Raycast(street + Vector3.up * 3f, Vector3.down, out RaycastHit ground, 10f) || ground.collider.gameObject.layer == WallCrossing.LAYER)
                        continue;
                    Vector3 drive = ground.point + Vector3.up * BallDriving.SCOOTER_BELOW_BALL;
                    if (!Physics.SphereCast(drive, 0.5f, -wall.normal, out RaycastHit first, 14f, ~0, QueryTriggerInteraction.Ignore) || first.collider != box)
                        continue;
                    if (Physics.Raycast(drive + Vector3.up * 3f, wall.normal, 4f))
                        continue;
                    WallCrossing crossing = new WallCrossing();
                    for (float at = 0f; at < 14f; at += 0.5f)
                    {
                        if (crossing.Step(drive - wall.normal * at, true, out WallHit hit))
                        {
                            found.Add(hit);
                            break;
                        }
                    }
                }
            }
            return found;
        }

        static void Place(GameObject avatar, WallHit hit, float off, Vector3 facing)
        {
            avatar.transform.SetPositionAndRotation(hit.point + hit.normal * off + Vector3.down * BallDriving.SCOOTER_BELOW_BALL, Quaternion.LookRotation(facing, Vector3.up));
        }

        static void Look(Camera cam, WallHit hit, float side, float off, float up)
        {
            Vector3 along = Vector3.Cross(hit.up, hit.normal);
            cam.transform.position = hit.point + hit.normal * off + along * side + Vector3.up * up;
            cam.transform.LookAt(hit.point + Vector3.up * 0.6f);
        }

        static void Shoot(Camera cam, RenderTexture target, string path)
        {
            cam.Render();
            cam.Render();
            RenderTexture.active = target;
            Texture2D frame = new Texture2D(W, H, TextureFormat.RGB24, false);
            frame.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            frame.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(path, frame.EncodeToPNG());
            Object.DestroyImmediate(frame);
        }
    }
}
