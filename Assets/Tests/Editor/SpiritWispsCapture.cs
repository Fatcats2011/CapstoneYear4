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
    /// Not a check: pictures of the wisps round a boosting ghost (SpiritWisps), to Logs/spirit-wisps-colours, for a look
    /// (run by name). Every ghost colour on the match scene's own street, from beside, behind, ahead and 45 m off, and the
    /// potato's pink flame next to it (PurpleFlame.PinkFrames, as ModeVisuals shows it)
    /// </summary>
    public class SpiritWispsCapture
    {
        const string SCENE = "Assets/Scenes/Design Scene(Main).unity";
        const string AVATAR = "Assets/Prefabs/Player Prefabs/PlayerAvatar.prefab";
        const int W = 640, H = 360;
        static readonly Vector3 STREET = new Vector3(54.6f, 1.04f, -131.5f);

        [Test, Explicit]
        public void SpiritWispsCapture_FilmsEveryColour()
        {
            string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "spirit-wisps-colours");
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            EditorSceneManager.OpenScene(SCENE);
            Physics.SyncTransforms();

            Camera cam = new GameObject("Capture Camera").AddComponent<Camera>();
            cam.farClipPlane = 600f;
            cam.cullingMask = 809501343 & ~(1 << 8); // Player - Cinemachine.prefab's, without the phase view's layer
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            cam.GetUniversalAdditionalCameraData().SetRenderer(1);
            RenderTexture target = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = target;

            GameObject ghost = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AVATAR));
            foreach (Collider part in ghost.GetComponentsInChildren<Collider>())
                part.enabled = false;
            Vector3 way = Enumerable.Range(0, 12).Select(i => Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward)
                .OrderByDescending(w => Mathf.Min(Room(w), Room(-w))).First(), side = Vector3.Cross(Vector3.up, way);
            ghost.transform.SetPositionAndRotation(STREET, Quaternion.LookRotation(way));
            SpiritWisps wisps = SpiritWisps.Make(null);

            SpriteRenderer potato = new GameObject("Potato Flame").AddComponent<SpriteRenderer>();
            potato.sprite = PurpleFlame.PinkFrames[3];
            potato.transform.localScale = Vector3.one * (2.6f / potato.sprite.bounds.size.x);

            PlayerColorInformationSO[] colours = AssetDatabase.FindAssets("t:PlayerColorInformationSO")
                .Select(g => AssetDatabase.LoadAssetAtPath<PlayerColorInformationSO>(AssetDatabase.GUIDToAssetPath(g)))
                .GroupBy(c => c.colorMaterial.name).Select(g => g.First()).OrderBy(c => c.colorMaterial.name).ToArray();
            foreach (PlayerColorInformationSO colour in colours)
            {
                ScooterLook.ShowColour(ghost, colour);
                Color own = colour.colorMaterial.GetColor("_BaseColor");
                for (int frame = 0; frame < 60; frame++)
                    wisps.Show(STREET - way * (22f / 60f * (59 - frame)), way, own, true, 1f / 60f);
                string stem = Path.Combine(folder, colour.colorMaterial.name.Replace(" ", "") + "_");
                potato.gameObject.SetActive(false);
                Shoot(cam, target, STREET + side * 7f + Vector3.up * 3f, stem + "beside.png");
                Shoot(cam, target, STREET - way * 9.7f + Vector3.up * 6.3f + side * 2f, stem + "behind.png");
                Shoot(cam, target, STREET + way * 9f + Vector3.up * 4f + side * 2f, stem + "ahead.png");
                Shoot(cam, target, STREET - way * 45f + Vector3.up * 6.3f, stem + "far.png");
                potato.gameObject.SetActive(true);
                Vector3 eye = STREET - way * 9.7f + Vector3.up * 6.3f + side * 2f;
                potato.transform.position = STREET + side * 4f + Vector3.up * 1.5f;
                potato.transform.rotation = Quaternion.LookRotation(potato.transform.position - eye);
                Shoot(cam, target, eye, stem + "potato.png");
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene); // nothing of it is there when a play test starts
        }

        static float Room(Vector3 way) { return Physics.SphereCast(STREET + Vector3.up * 3f, 1f, way, out RaycastHit hit, 50f) ? hit.distance : 50f; }

        static void Shoot(Camera cam, RenderTexture target, Vector3 from, string path)
        {
            cam.fieldOfView = 60f;
            cam.transform.position = from;
            cam.transform.LookAt(STREET + Vector3.up * 1.5f);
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
