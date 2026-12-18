using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using static DoA.Tests.TestHelpers;

namespace DoA.Tests
{
    /// <summary>
    /// Each timed mode's effect (ModeEffects) in a real local match: three players, one driven through an open spot with a
    /// rival beside or behind, the mode's moment made to happen there. Checks the effect starts and what it holds back (the
    /// infected colour, the crown, the pillar and its package) arrives when it should, and saves each frame from the player's
    /// own camera and one standing nearby to Logs/modeeffects, with data.txt, to look at.
    /// </summary>
    public class ModeEffectsPlayTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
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
            public bool Boosted { get; private set; }
            public void Boost()
            {
                Boosted = true;
                Accelerate = 1f;
                BoostButton?.Invoke(true);
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            ModeEffects.Clear();
            ModeMatch.End();
            HouseRules.Current = HouseRules.Playing = HouseRules.Normal;
            if (Application.isPlaying)
                yield return new ExitPlayMode();
            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            SceneFlow.Current = null;
        }

        [UnityTest]
        public IEnumerator ModeEffects_HotPotato_TheHolderGoesInABlast()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            yield return Film(GameMode.HotPotato, "blast");
        }
        [UnityTest]
        public IEnumerator ModeEffects_Infection_TheColourDrainsBeforeTheGhostTurns()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            yield return Film(GameMode.Infection, "drain");
        }
        [UnityTest]
        public IEnumerator ModeEffects_KingsCrown_TheCrownComesDownTheBeam()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            yield return Film(GameMode.KingsCrown, "crown");
        }
        [UnityTest]
        public IEnumerator ModeEffects_GoldRush_TheMotherLodeSlamsDown()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            yield return Film(GameMode.GoldRush, "strike");
        }

        static SkinnedMeshRenderer body;
        static Material was;

        static readonly System.Reflection.BindingFlags ANY = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
        static void Give(int seat, ModeMomentKind kind, int from)
        {
            typeof(ModeMatch).GetMethod("Give", ANY).Invoke(ModeMatch.Current, new object[] { seat, Time.time, kind, from });
        }
        static GameObject Part(string field)
        {
            object visuals = typeof(ModeVisuals).GetField("instance", ANY).GetValue(null);
            return typeof(ModeVisuals).GetField(field, ANY).GetValue(visuals) as GameObject;
        }

        static IEnumerator Film(GameMode mode, string name)
        {
            float deadline = Time.realtimeSinceStartup + 60;
            while (State() != GameState.Menu && Time.realtimeSinceStartup < deadline) yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 1 && Time.realtimeSinceStartup < deadline) yield return null;
            HouseRules.Current = new HouseRules(MatchLength.Long, true, true, false, mode, 3, 100, false, 5);
            GameManager.Instance.SetGameState(GameState.PlayerSelect);
            TestPlayers.Add();
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.PlayerCount < 3 && Time.realtimeSinceStartup < deadline) yield return null;
            SceneFlow.Current.Rematch();
            deadline = Time.realtimeSinceStartup + 90;
            while (State() != GameState.Begin && State() != GameState.MainLoop && Time.realtimeSinceStartup < deadline) yield return null;
            BallDriving one = OrderSync.HandlerIn(0).GetComponent<BallDriving>(), two = OrderSync.HandlerIn(1).GetComponent<BallDriving>();
            deadline = Time.realtimeSinceStartup + 40;
            while (one.Frozen && Time.realtimeSinceStartup < deadline) yield return null;
            for (float until = Time.time + 3f; Time.time < until;) yield return null;

            string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "modeeffects", name);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            ScooterLook.ShowColour(one.transform.parent.gameObject, ClashRingsPlayTests.Colour("Ghost Color 3"));
            ScooterLook.ShowHat(one.transform.parent.gameObject, AssetDatabase.LoadAssetAtPath<PlayerHatInformationSO>("Assets/Scriptable Ojects/Player Hats/BucketHat.asset"));

            Order order = null; float room = 0f;
            foreach (Order o in Object.FindObjectsOfType<Order>(true))
            {
                if (o.name.Contains("Tutorial") || o.HomePickup == null || o.PlayerHolding != null) continue;
                bool pad = false;
                foreach (BoostPadUpdate p in Object.FindObjectsOfType<BoostPadUpdate>()) pad |= Vector3.Distance(p.transform.position, o.HomePickup.position) < 35f;
                foreach (Booster p in Object.FindObjectsOfType<Booster>()) pad |= Vector3.Distance(p.transform.position, o.HomePickup.position) < 35f;
                if (pad) continue;
                float here = Room(o.HomePickup.position, out _);
                if (here > room) { room = here; order = o; }
            }
            Assert.IsNotNull(order, "a spot");
            Vector3 spot = order.HomePickup.position;
            Room(spot, out Vector3 way);
            Vector3 side = Vector3.Cross(Vector3.up, way);
            if (Clear(spot, -side) > Clear(spot, side)) side = -side;
            Debug.Log("MODEEFFECTS " + name + " " + order.name + " room " + room + " side " + Clear(spot, side));

            bool strike = mode == GameMode.GoldRush;
            foreach (Order o in Object.FindObjectsOfType<Order>())
                if (strike && o.IsActive && o.PlayerHolding == null && (o == order || Vector3.Distance(o.PickupPoint.position, spot) < 40f)) o.EraseOrder();
            if (!strike)
            {
                int seed = 0;
                do { ModeMatch.End(); ModeMatch.Begin(mode, 7, new Vector3(0f, -500f, 0f), Time.time, new System.Random(seed++)); }
                while (mode == GameMode.Infection && ModeMatch.Current.FirstHunter != 1);
                yield return null;
                if (mode == GameMode.KingsCrown) Give(1, ModeMomentKind.CrownTaken, ModeMatch.NONE);
                if (mode == GameMode.HotPotato) { Give(0, ModeMomentKind.PotatoPassed, 1); ModeMatch.Current.BurnFuse(Time.time + 30f); }
            }
            PlayerCameraResizer view = (mode == GameMode.HotPotato ? two : one).GetComponentInParent<PlayerCameraResizer>();
            view.referenceCam.targetTexture = new RenderTexture(W, H, 24);
            Camera near = Extra(view.referenceCam, 60f);
            foreach (SkinnedMeshRenderer r in one.transform.parent.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name == "Player_Model") body = r;
            was = body.sharedMaterials[0];
            ModeEffects.Kind kind = mode == GameMode.HotPotato ? ModeEffects.Kind.Blast : mode == GameMode.Infection ? ModeEffects.Kind.Drain : mode == GameMode.KingsCrown ? ModeEffects.Kind.Crown : ModeEffects.Kind.Strike;
            MeshRenderer package = order.orderMeshObject.GetComponent<MeshRenderer>();
            bool ghostRose = false, hatFlew = false, heldBack = false;
            float start = strike ? 46f : 18f, other = mode == GameMode.HotPotato ? -9f : 0.5f, beside = mode == GameMode.HotPotato ? 1.2f : 2.6f;
            Vector3 at = Floor(spot);
            Put(one, Floor(spot - way * Mathf.Min(start, 25f)) + Vector3.up, way);
            Put(two, Floor(spot - way * (Mathf.Min(start, 25f) - other) - side * beside) + Vector3.up, way);
            for (float until = Time.time + 2f; Time.time < until;) yield return null;
            float off = mode == GameMode.HotPotato ? 11f : strike ? 11f : 7.5f;
            off = Mathf.Min(off, Clear(spot, side) - 0.6f);
            near.transform.position = at + side * off + way * (strike ? -5f : 5.5f) + Vector3.up * 2.9f;
            near.transform.LookAt(at + Vector3.up * (strike ? 3f : 1.7f) + way * (strike || mode == GameMode.HotPotato ? 1f : 3.5f));
            Drive a = new Drive { Accelerate = 1f }, b = new Drive { Accelerate = strike ? 0f : 1f };
            one.DriveInput = a;
            two.DriveInput = b;
            Assert.AreEqual(0, ModeEffects.Showing(kind), "nothing before the moment: the match was set up without one");
            Time.captureDeltaTime = 1f / 30f;
            Rigidbody first = one.Sphere.GetComponent<Rigidbody>(), second = two.Sphere.GetComponent<Rigidbody>();
            int since = -1; bool fired = false;
            for (int frame = 0; frame < 220 && since < 66; frame++)
            {
                float along = Vector3.Dot(first.position - spot, way);
                if (!fired && along > (strike ? -19f : 0f))
                {
                    fired = true;
                    if (mode == GameMode.HotPotato) ModeMatch.Current.BurnFuse(Time.time);
                    else if (strike) order.InitOrder(true, true);
                    else Assert.IsTrue(mode == GameMode.Infection ? ModeMatch.Current.Strike(1, 0, Time.time + 60f) : ModeMatch.Current.Strike(0, 1, Time.time + 60f));
                }
                if (mode != GameMode.HotPotato || since < 0)
                {
                    float speed = strike && along > -7f ? 3f : 14f;
                    first.velocity = way * speed + Vector3.up * Mathf.Min(0f, first.velocity.y);
                    first.position = new Vector3(spot.x, first.position.y, spot.z) + way * along;
                }
                if (!strike)
                {
                    if (mode == GameMode.HotPotato && since >= 0) second.velocity = way * 14f + Vector3.up * Mathf.Min(0f, second.velocity.y);
                    else
                    {
                        Vector3 to = first.position + way * other - side * beside;
                        second.velocity = first.velocity;
                        second.position = new Vector3(to.x, second.position.y, to.z);
                    }
                }
                yield return null;
                if (since >= 0 || (fired && (mode == GameMode.HotPotato ? ModeMatch.Current.IsOut(0) : true))) since++;
                view.referenceCam.rect = new Rect(0f, 0f, 1f, 1f);
                Vector3 crown = mode == GameMode.KingsCrown && Part("crown") != null ? Part("crown").transform.position : at;
                string stem = Path.Combine(folder, frame.ToString("000"));
                Save(view.referenceCam, stem + "_own.png");
                Save(near, stem + "_near.png");
                File.AppendAllText(Path.Combine(folder, "data.txt"), string.Join("|", frame, since, V(at), V(one.transform.position), V(two.transform.position), V(crown), Cam(view.referenceCam), Cam(near)) + "\n");
                float seconds = since / 30f;
                if (since >= 1 && seconds < 0.8f)
                    Assert.AreEqual(1, ModeEffects.Showing(kind), "the effect is showing " + seconds + " s after the moment");
                if (since > 60)
                    Assert.AreEqual(0, ModeEffects.Showing(kind), "and over by 2 s");
                if (mode == GameMode.HotPotato && since >= 0)
                {
                    ghostRose |= GameObject.Find("Mode Effect Ghost") != null;
                    hatFlew |= GameObject.Find("Mode Effect Hat") != null;
                }
                if (mode == GameMode.Infection && since >= 1)
                {
                    if (seconds < ModeEffects.DRAINS - 0.07f) { Assert.AreSame(was, body.sharedMaterials[0], "its own colour while it drains (" + seconds + " s)"); heldBack = true; }
                    if (seconds > ModeEffects.DRAINS + 0.1f) Assert.AreNotSame(was, body.sharedMaterials[0], "infected once it has drained (" + seconds + " s)");
                }
                if (mode == GameMode.KingsCrown && since >= 1)
                {
                    if (seconds < 0.15f) { Assert.Greater(ModeEffects.CrownDrop(), 0.3f, "the crown is on its way down"); heldBack = true; }
                    if (seconds > ModeEffects.CROWN_FALLS + 0.05f) Assert.AreEqual(0f, ModeEffects.CrownDrop(), "and on the head");
                }
                if (strike && since >= 1)
                {
                    if (seconds < ModeEffects.STRIKES - 0.1f) { Assert.Greater(ModeEffects.PillarDrop(), 5f, "the pillar is on its way down"); Assert.IsFalse(package.enabled, "its own package waits for the one falling"); heldBack = true; }
                    if (seconds > ModeEffects.STRIKES + 0.1f && seconds < 0.7f) { Assert.AreEqual(0f, ModeEffects.PillarDrop(), "the pillar has landed"); Assert.IsTrue(package.enabled, "and the package is the order's own again (active " + order.IsActive + ", lode " + (Order.CurrentLode == order) + ")"); }
                }
            }
            Time.captureDeltaTime = 0f;
            view.referenceCam.targetTexture = null;
            Assert.GreaterOrEqual(since, 60);
            if (mode == GameMode.HotPotato) { Assert.IsTrue(ghostRose, "a ghost of their own rose out of the smoke"); Assert.IsTrue(hatFlew, "and their own hat was thrown"); }
            else Assert.IsTrue(heldBack, "what the effect holds back was checked");
        }

        static float Clear(Vector3 spot, Vector3 way)
        {
            return Physics.SphereCast(Floor(spot) + Vector3.up * 2.4f, 0.5f, way, out RaycastHit hit, 14f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : 14f;
        }
        static string V(Vector3 v) { return System.FormattableString.Invariant($"{v.x:0.000},{v.y:0.000},{v.z:0.000}"); }
        static string Cam(Camera c) { return V(c.transform.position) + "," + V(c.transform.right) + "," + V(c.transform.up) + "," + V(c.transform.forward) + "," + c.fieldOfView.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }

        static Vector3 Floor(Vector3 at) { return Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 30f, 1 << 29) ? hit.point : at; }

        static float Room(Vector3 spot, out Vector3 way)
        {
            float most = -1f;
            way = Vector3.forward;
            for (int i = 0; i < 16; i++)
            {
                Vector3 tried = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward, from = Floor(spot) + Vector3.up * 1.6f;
                float back = Physics.SphereCast(from, 0.8f, -tried, out RaycastHit behind, 26f, ~0, QueryTriggerInteraction.Ignore) ? behind.distance : 26f;
                float on = Physics.SphereCast(from, 0.8f, tried, out RaycastHit ahead, 20f, ~0, QueryTriggerInteraction.Ignore) ? ahead.distance : 20f;
                if (Mathf.Min(back - 6f, on) > most)
                {
                    most = Mathf.Min(back - 6f, on);
                    way = tried;
                }
            }
            return most;
        }

        static Camera Extra(Camera like, float fieldOfView)
        {
            Camera made = Object.Instantiate(like.gameObject).GetComponent<Camera>();
            foreach (Behaviour part in made.GetComponents<Behaviour>())
                part.enabled = part is Camera || part is UniversalAdditionalCameraData;
            made.targetTexture = new RenderTexture(W, H, 24);
            made.rect = new Rect(0f, 0f, 1f, 1f);
            made.fieldOfView = fieldOfView;
            return made;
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
