using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace DoA.Tests
{
    /// <summary>
    /// Not a check: films the ghost's parcel moves holding every kind of package (each tier, a swollen stolen one, the
    /// Mother Lode) and the driving moves, to Logs/ghost-parcels for a look (run by name). One sheet per move, package
    /// and camera: rest, then 10, 30, 50, 70 and 90 percent of the move. Cameras: "behindzoom" (the in-game camera's spot
    /// at FOV 18) and "front3q". parcels.csv logs, per frame, the package's size against its size on the rack (1 = the
    /// same), whether either hand is inside its box, and how far its box is clear of the ghost's body capsule
    /// (GhostProps.Body, BODY_RADIUS), in U
    /// </summary>
    public class GhostParcelCapture
    {
        const string AVATAR = "Assets/Prefabs/Player Prefabs/PlayerAvatar.prefab";
        const string ORDER = "Assets/Prefabs/Packages/Order.prefab";
        const int W = 400, H = 300;
        static readonly float[] SHARES = { .1f, .3f, .5f, .7f, .9f };

        /// <summary>The packages filmed: a name, the tier's mesh (0 easy to 3 golden) and its size on top of the tier's</summary>
        static readonly (string name, int tier, float size)[] PACKAGES =
        {
            ("easy", 0, 1f), ("medium", 1, 1f), ("hard", 2, 1f), ("golden", 3, 1f), ("swollen", 2, 1.6f), ("lode", 3, 2.5f)
        };

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            if (Application.isPlaying)
                yield return new ExitPlayMode();
            EditorSceneManager.playModeStartScene = null;
        }

        [UnityTest, Explicit]
        public IEnumerator GhostParcelCapture_FilmsTheParcelAndDrivingMoves()
        {
            EditorSceneManager.playModeStartScene = null;
            yield return new EnterPlayMode();
            Time.timeScale = 0f;
            yield return Film();
        }

        static IEnumerator Film()
        {
            LogAssert.ignoreFailingMessages = true;
            string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "ghost-parcels");
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);

            GameObject lightObject = new GameObject("Capture Sun");
            Light sun = lightObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.2f;
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.55f, .55f, .6f);
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(10f, 1f, 10f);
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            ground.GetComponent<Renderer>().sharedMaterial = new Material(lit) { color = new Color(.5f, .5f, .5f) };

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AVATAR);
            TitleActor actor = TitleActor.Create(prefab, null, "Capture Ghost");
            PlayerHatInformationSO hat = AssetDatabase.FindAssets("t:PlayerHatInformationSO")
                .Select(g => AssetDatabase.LoadAssetAtPath<PlayerHatInformationSO>(AssetDatabase.GUIDToAssetPath(g)))
                .First(h => h.displayHat);
            PlayerColorInformationSO colour = AssetDatabase.FindAssets("t:PlayerColorInformationSO")
                .Select(g => AssetDatabase.LoadAssetAtPath<PlayerColorInformationSO>(AssetDatabase.GUIDToAssetPath(g))).First();
            CompanyInformation company = AssetDatabase.FindAssets("t:CompanyInformation")
                .Select(g => AssetDatabase.LoadAssetAtPath<CompanyInformation>(AssetDatabase.GUIDToAssetPath(g))).First();
            actor.Wear(hat, colour, company);

            Animator animator = actor.Model.Find("Scooter/" + ScooterLook.MODEL + "/Player Model").GetComponent<Animator>();
            GhostEmotes emotes = GhostEmotes.On(animator, new System.Random(1));
            emotes.enabled = false;
            foreach (SkinnedMeshRenderer skin in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                skin.forceMatrixRecalculationPerRender = true;

            GameObject cameraObject = new GameObject("Capture Camera");
            cameraObject.tag = "MainCamera";
            Camera cam = cameraObject.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.12f, .16f, .24f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            RenderTexture target = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = target;
            Texture2D frame = new Texture2D(W, H, TextureFormat.RGBA32, false);
            Vector3 behind = new Vector3(0f, 6.3f, -9.7f), behindAim = new Vector3(0f, 1.6f, 0f);
            Vector3 frontAim = new Vector3(0f, 1.6f, 0f);
            Vector3 front = new Vector3(-0.5f, 0.35f, 0.8f).normalized * 7f + frontAim;

            yield return null;
            yield return null;
            yield return null;

            Transform[] all = animator.GetComponentsInChildren<Transform>(true);
            Vector3[] positions = all.Select(t => t.localPosition).ToArray(), scales = all.Select(t => t.localScale).ToArray();
            Quaternion[] rotations = all.Select(t => t.localRotation).ToArray();
            animator.Update(0f);
            GhostRig rig = emotes.Rig;
            StringBuilder csv = new StringBuilder("move,package,frame,share,size_vs_rack,left_in_box,right_in_box,clear_of_body_U,box_half_U\n");
            StringBuilder info = new StringBuilder();
            info.AppendLine("U " + rig.U.ToString("F3") + " m; hands at rest " + Vector3.Distance(rig.HandLeft.position, rig.HandRight.position).ToString("F3")
                + " m apart; head " + rig.Head.position.ToString("F2") + ", torso " + rig.Torso.position.ToString("F2"));

            List<GhostMove> moves = GhostMoves.All.Where(m => m.HoldsParcel).ToList();
            foreach (var kind in PACKAGES)
            {
                Transform package = Package(actor, kind.tier, kind.size);
                Vector3 rackSize = package.lossyScale;
                Bounds box = package.GetComponent<MeshFilter>().sharedMesh.bounds;
                info.AppendLine(kind.name + ": box half " + Vector3.Scale(box.extents, Abs(rackSize)).ToString("F2") + " m on the rack ("
                    + (Vector3.Scale(box.extents, Abs(rackSize)).magnitude / rig.U).ToString("F2") + " U diagonal)");
                emotes.Carry = new GhostEmoteCapture.Carried { mesh = package };
                int index = 0;
                foreach (GhostMove move in moves)
                {
                    index++;
                    string stem = "p" + index.ToString("0") + "_" + move.Name.Replace(' ', '_') + "_" + kind.name;
                    foreach (string view in new[] { "behindzoom", "front3q" })
                    {
                        bool frontView = view == "front3q";
                        cam.fieldOfView = frontView ? 40f : 18f;
                        Texture2D strip = new Texture2D(W * 6, H, TextureFormat.RGBA32, false);
                        emotes.Stop();
                        Reset(all, positions, rotations, scales);
                        animator.Update(0f);
                        Shoot(cam, actor, frontView ? front : behind, frontView ? frontAim : behindAim, target, frame, strip, 0);
                        emotes.Play(move, 1f);
                        float time = 0f;
                        for (int i = 0; i < SHARES.Length; i++)
                        {
                            float goal = SHARES[i] * move.Length;
                            while (time < goal - 1e-4f)
                            {
                                float dt = Mathf.Min(1f / 60f, goal - time);
                                animator.Update(dt);
                                emotes.Step(dt);
                                time += dt;
                            }
                            if (!frontView)
                                csv.AppendLine(Measure(move.Name, kind.name, i + 1, SHARES[i], emotes, package, rackSize, box));
                            Shoot(cam, actor, frontView ? front : behind, frontView ? frontAim : behindAim, target, frame, strip, i + 1);
                        }
                        File.WriteAllBytes(Path.Combine(folder, stem + "_" + view + ".png"), strip.EncodeToPNG());
                        Object.Destroy(strip);
                        emotes.Stop();
                        yield return null;
                    }
                }
                emotes.Carry = null;
                Object.Destroy(package.parent.gameObject);
                yield return null;
            }

            // The driving moves (the ones that play by themselves while driving), carrying a medium package so the ones
            // that look at it have one
            Transform medium = Package(actor, 1, 1f);
            emotes.Carry = new GhostEmoteCapture.Carried { mesh = medium };
            int d = 0;
            foreach (GhostMove move in GhostMoves.All.Where(m => DRIVING.Contains(m.Action) || m.Name == "Hold On").ToList())
            {
                d++;
                string stem = "d" + d.ToString("00") + "_" + move.Action + "_" + move.Name.Replace(' ', '_');
                foreach (string view in new[] { "behind", "behindzoom", "front3q" })
                {
                    bool frontView = view == "front3q";
                    cam.fieldOfView = frontView ? 40f : view == "behindzoom" ? 18f : 60f;
                    Texture2D strip = new Texture2D(W * 6, H, TextureFormat.RGBA32, false);
                    emotes.Stop();
                    Reset(all, positions, rotations, scales);
                    animator.Update(0f);
                    Shoot(cam, actor, frontView ? front : behind, frontView ? frontAim : behindAim, target, frame, strip, 0);
                    emotes.Play(move, 1f);
                    float time = 0f;
                    for (int i = 0; i < SHARES.Length; i++)
                    {
                        float goal = SHARES[i] * move.Length;
                        while (time < goal - 1e-4f)
                        {
                            float dt = Mathf.Min(1f / 60f, goal - time);
                            animator.Update(dt);
                            emotes.Step(dt);
                            time += dt;
                        }
                        Shoot(cam, actor, frontView ? front : behind, frontView ? frontAim : behindAim, target, frame, strip, i + 1);
                    }
                    File.WriteAllBytes(Path.Combine(folder, stem + "_" + view + ".png"), strip.EncodeToPNG());
                    Object.Destroy(strip);
                    emotes.Stop();
                    yield return null;
                }
            }

            File.WriteAllText(Path.Combine(folder, "parcels.csv"), csv.ToString());
            File.WriteAllText(Path.Combine(folder, "info.txt"), info.ToString());
            Object.Destroy(frame);
            Object.Destroy(target);
            yield return null;
        }

        /// <summary>The actions that play by themselves while driving, filmed after the parcel moves (and the Wheee's Hold On)</summary>
        static readonly HashSet<GhostAction> DRIVING = new HashSet<GhostAction>(System.Enum.GetValues(typeof(GhostAction))
            .Cast<GhostAction>().Where(a => (int)a > (int)GhostAction.WallBump));

        static Vector3 Abs(Vector3 v)
        {
            return new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        }

        static void Reset(Transform[] all, Vector3[] positions, Quaternion[] rotations, Vector3[] scales)
        {
            for (int i = 0; i < all.Length; i++)
            {
                all[i].localPosition = positions[i];
                all[i].localRotation = rotations[i];
                all[i].localScale = scales[i];
            }
        }

        // One frame's numbers: the package's size against the rack's, whether a hand is inside its box, its clearance
        static string Measure(string move, string package, int frameIndex, float share, GhostEmotes emotes, Transform mesh,
            Vector3 rackSize, Bounds box)
        {
            GhostRig rig = emotes.Rig;
            float u = rig.U;
            float size = mesh.lossyScale.x / rackSize.x;
            bool left = Inside(mesh, box, rig.HandLeft.position), right = Inside(mesh, box, rig.HandRight.position);
            Vector3 half = Vector3.Scale(box.extents, Abs(mesh.lossyScale));
            Vector3 centre = mesh.TransformPoint(box.center);
            emotes.Props.Body(out Vector3 bottom, out Vector3 top);
            Vector3 spine = GhostProps.Closest(bottom, top, centre);
            Vector3 off = centre - spine;
            float reach = off.sqrMagnitude > 1e-8f ? GhostProps.Support(mesh.rotation, half, off.normalized) : 0f;
            float clear = (off.magnitude - reach) / u - GhostProps.BODY_RADIUS;
            return move + "," + package + "," + frameIndex + "," + share.ToString("F1") + "," + size.ToString("F3") + "," + left + ","
                + right + "," + clear.ToString("F2") + "," + (Mathf.Max(half.x, Mathf.Max(half.y, half.z)) / u).ToString("F2");
        }

        static bool Inside(Transform mesh, Bounds box, Vector3 point)
        {
            Vector3 local = mesh.InverseTransformPoint(point) - box.center;
            return Mathf.Abs(local.x) < box.extents.x && Mathf.Abs(local.y) < box.extents.y && Mathf.Abs(local.z) < box.extents.z;
        }

        // A package of a tier (Order.prefab's mesh, material, size and turn), one down under its root as
        // Order.SetMeshPosition puts it, at the first order slot, as GhostEmoteCapture.Package; size: on top of the tier's
        static Transform Package(TitleActor actor, int tier, float size)
        {
            Order prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ORDER).GetComponent<Order>();
            GameObject root = new GameObject("Capture Order");
            root.transform.localScale = prefab.transform.localScale;
            GameObject mesh = new GameObject("Order Mesh", typeof(MeshFilter), typeof(MeshRenderer));
            mesh.GetComponent<MeshFilter>().sharedMesh = prefab.MeshOf(tier);
            mesh.GetComponent<MeshRenderer>().sharedMaterial = prefab.MaterialOf(tier);
            mesh.transform.SetParent(root.transform, false);
            mesh.transform.localRotation = prefab.orderMeshObject.transform.localRotation;
            mesh.transform.localScale = Vector3.one * prefab.meshScale[tier] * size;
            mesh.transform.localPosition = -Vector3.up;
            OrderHandler handler = actor.GetComponentInChildren<OrderHandler>(true);
            Transform at = (Transform)new SerializedObject(handler).FindProperty(GhostEmoteCapture.FIRST).objectReferenceValue;
            root.transform.SetPositionAndRotation(at.position, actor.transform.rotation);
            root.transform.SetParent(at, true);
            return mesh.transform;
        }

        static void Shoot(Camera cam, TitleActor actor, Vector3 at, Vector3 aim, RenderTexture target, Texture2D frame, Texture2D sheet, int slot)
        {
            cam.transform.position = actor.transform.TransformPoint(at);
            cam.transform.rotation = Quaternion.LookRotation(actor.transform.TransformPoint(aim) - cam.transform.position, Vector3.up);
            cam.Render();
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = target;
            frame.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            frame.Apply();
            RenderTexture.active = before;
            sheet.SetPixels(slot * W, 0, W, H, frame.GetPixels());
        }
    }
}
