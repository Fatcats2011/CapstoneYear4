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
    /// Not a check: pictures of the shockwave where two boosting players hit each other (ClashRings) on the match scene's
    /// own ground, to Logs/clash-ring, for a look (run by name). A level street, a kerb, a dock's edge and beside a house,
    /// each as one of the two players would have it without a boosting player's purple view (ClashRingsPlayTests films that one)
    /// and as a rival nearby does
    /// </summary>
    public class ClashRingCapture
    {
        const string SCENE = "Assets/Scenes/Design Scene(Main).unity";
        const string AVATAR = "Assets/Prefabs/Player Prefabs/PlayerAvatar.prefab";
        const int W = 960, H = 540;
        const int DRIVING_MASK = 809501343 & ~(1 << 8); // Player - Cinemachine.prefab's, without the phase view's layer
        const float BOOST_SPEED = 22f;
        static readonly float[] AGES = { 0.05f, 0.15f, 0.3f, 0.55f };

        [Test, Explicit]
        public void ClashRingCapture_FilmsTheStreets()
        {
            string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "clash-ring");
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);

            EditorSceneManager.OpenScene(SCENE);
            Physics.SyncTransforms();
            Dictionary<string, Vector3> places = Places();
            File.WriteAllLines(Path.Combine(folder, "places.txt"), places.Select(p => p.Key + " " + p.Value));

            Material[] colours = AssetDatabase.FindAssets("t:PlayerColorInformationSO")
                .Select(g => AssetDatabase.LoadAssetAtPath<PlayerColorInformationSO>(AssetDatabase.GUIDToAssetPath(g)).colorMaterial).ToArray();
            GameObject[] ghosts = { NewGhost(colours[0]), NewGhost(colours[2]) };

            Camera cam = new GameObject("Capture Camera").AddComponent<Camera>();
            cam.farClipPlane = 600f;
            cam.cullingMask = DRIVING_MASK;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            cam.GetUniversalAdditionalCameraData().SetRenderer(1);
            RenderTexture target = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = target;

            ClashRings rings = ClashRings.Ready();
            foreach (KeyValuePair<string, Vector3> place in places)
            {
                Vector3 spot = place.Value + Vector3.up * BallDriving.SCOOTER_BELOW_BALL;
                Vector3 way = OpenWay(spot), side = Vector3.Cross(Vector3.up, way);
                Color a = SpiritTears.ColourOf(SpiritTears.BodyOf(ghosts[0].transform.Find("Control"))), b = SpiritTears.ColourOf(SpiritTears.BodyOf(ghosts[1].transform.Find("Control")));
                rings.Show(spot, way, a, b);
                Vector3 rival = ClearView(place.Value);
                float age = 0f;
                foreach (float at in AGES)
                {
                    rings.Step(at - age);
                    age = at;
                    Vector3 on = way * (BOOST_SPEED * at);
                    ghosts[0].transform.SetPositionAndRotation(place.Value + on - side * 0.4f, Quaternion.LookRotation(way));
                    ghosts[1].transform.SetPositionAndRotation(place.Value - on + side * 0.4f, Quaternion.LookRotation(-way));

                    string stem = Path.Combine(folder, place.Key + "_" + (at * 100f).ToString("00"));
                    cam.fieldOfView = 75f;
                    cam.transform.position = ghosts[0].transform.position - way * 9.7f + Vector3.up * 6.3f;
                    cam.transform.LookAt(ghosts[0].transform.position + Vector3.up * 4.8f);
                    Shoot(cam, target, stem + "_player.png");

                    cam.fieldOfView = 60f;
                    cam.transform.position = rival;
                    cam.transform.LookAt(place.Value + Vector3.up * 1f);
                    Shoot(cam, target, stem + "_rival.png");
                }
                rings.Step(5f);
            }
            Object.DestroyImmediate(rings.gameObject);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene); // or its ghosts are still there when a play test starts
        }

        static GameObject NewGhost(Material colour)
        {
            GameObject avatar = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AVATAR));
            foreach (Collider part in avatar.GetComponentsInChildren<Collider>())
                part.enabled = false;
            Renderer body = avatar.transform.Find(ScooterLook.GHOST).GetComponent<Renderer>();
            Material[] skin = body.sharedMaterials;
            skin[0] = colour;
            body.sharedMaterials = skin;
            return avatar;
        }

        // A place of each kind, by what the ring's sheet makes of it
        static Dictionary<string, Vector3> Places()
        {
            Dictionary<string, Vector3> found = new Dictionary<string, Vector3>();
            Vector3[] points = new Vector3[ClashGround.POINTS];
            float[] open = new float[ClashGround.POINTS];
            System.Random random = new System.Random(3);
            for (int i = 0; i < 6000 && found.Count < 5; i++)
            {
                Vector3 from = new Vector3((float)random.NextDouble() * 280f - 140f, 12f, (float)random.NextDouble() * 280f - 140f);
                if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, 14f) || hit.collider.gameObject.layer != 29 || hit.point.y < 0f
                    || Physics.CheckSphere(hit.point + Vector3.up * 1.8f, 1.5f)
                    || !ClashGround.Drape(hit.point + Vector3.up, points, open, out Vector3 _))
                    continue;
                float shown = open.Average(), low = points.Where((p, k) => open[k] == 1f).Min(p => p.y), high = points.Where((p, k) => open[k] == 1f).Max(p => p.y);
                bool house = Physics.CheckSphere(hit.point + Vector3.up * 2f, 6f, 1 << WallCrossing.LAYER);
                string kind = shown == 1f && high - low < 0.02f ? "level"
                    : shown > 0.98f && high - low > 0.12f && high - low < 0.5f ? "kerb"
                    : shown == 1f && high - low > 1.5f ? "slope"
                    : shown > 0.5f && shown < 0.85f && house ? "house"
                    : shown > 0.5f && shown < 0.85f && !house ? "edge" : null;
                if (kind != null && !found.ContainsKey(kind))
                    found[kind] = hit.point;
            }
            return found;
        }

        // The way with the most room both ahead and behind
        static Vector3 OpenWay(Vector3 spot)
        {
            return Enumerable.Range(0, 12).Select(i => Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward)
                .OrderByDescending(w => Mathf.Min(Room(spot, w), Room(spot, -w) * 1.5f)).First();
        }

        // 17 m away at the game camera's height, where the least is in the way
        static Vector3 ClearView(Vector3 ground)
        {
            return Enumerable.Range(0, 24).Select(i => ground + Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward * 16f + Vector3.up * 6.3f)
                .OrderByDescending(at => Enumerable.Range(0, 12).Count(k => !Physics.Linecast(at, ground + Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward * 7f + Vector3.up * 0.5f))
                    - (Physics.CheckSphere(at, 2f) ? 20 : 0)).First();
        }

        static float Room(Vector3 spot, Vector3 way) { return Physics.SphereCast(spot + Vector3.up * 2f, 1f, way, out RaycastHit hit, 25f) ? hit.distance : 25f; }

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
