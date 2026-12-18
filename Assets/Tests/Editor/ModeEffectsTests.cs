using System.Collections;
using System.Linq;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace DoA.Tests
{
    /// <summary>Each timed mode's effect (ModeEffects) on bare objects: when each ends, how the crown and the pillar come
    /// down, what Reduce motion leaves out, and how the highlight reel is told which to play and plays it. Real matches:
    /// ModeEffectsPlayTests</summary>
    public class ModeEffectsTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        readonly TestObjects objects = new TestObjects();
        bool reduceMotion;
        static double now;

        [SetUp]
        public void SetUp() { reduceMotion = Comfort.ReduceMotion; Comfort.ReduceMotion = false; }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Comfort.ReduceMotion = reduceMotion;
            if (Application.isPlaying)
                yield return new ExitPlayMode();
            else
                Object.DestroyImmediate(ModeEffects.Ready().gameObject);
            objects.DestroyAll();
            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
        }

        static Renderer Part(string name)
        {
            return ModeEffects.Ready().GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.name == name);
        }

        // A hat a player is wearing
        Renderer Hat()
        {
            GameObject hat = GameObject.CreatePrimitive(PrimitiveType.Cube);
            objects.Keep(hat);
            hat.transform.position = new Vector3(3f, 2f, 1f);
            return hat.GetComponent<Renderer>();
        }

        [Test]
        public void EachEffect_ShowsForItsLife_ThenIsGone()
        {
            Transform rider = objects.NewGameObject("Rider").transform;
            ModeEffects.Blast(Vector3.zero, null, null);
            ModeEffects.Drain(rider, Color.green);
            ModeEffects.Crowned(rider, null);
            ModeEffects.Strike(Vector3.one, null);
            foreach (ModeEffects.Kind kind in System.Enum.GetValues(typeof(ModeEffects.Kind)))
                Assert.AreEqual(1, ModeEffects.Showing(kind), kind + " shows");

            ModeEffects.Ready().Step(ModeEffects.DRAIN_LIFE + 0.01f);
            Assert.AreEqual(0, ModeEffects.Showing(ModeEffects.Kind.Drain), "the drain is the shortest");
            Assert.AreEqual(1, ModeEffects.Showing(ModeEffects.Kind.Blast));
            ModeEffects.Ready().Step(1f);
            foreach (ModeEffects.Kind kind in System.Enum.GetValues(typeof(ModeEffects.Kind)))
                Assert.AreEqual(0, ModeEffects.Showing(kind), kind + " is over");
            Assert.IsNull(Part("Mode Effect Light"), "nothing is left drawn");
        }

        [Test]
        public void MoreThanThePool_TheOldestGoes_AndClearEndsAll()
        {
            for (int i = 0; i < ModeEffects.POOL + 3; i++)
                ModeEffects.Blast(Vector3.right * i, null, null);
            Assert.AreEqual(ModeEffects.POOL, ModeEffects.Showing(ModeEffects.Kind.Blast));
            ModeEffects.Clear();
            Assert.AreEqual(0, ModeEffects.Showing(ModeEffects.Kind.Blast));
        }

        [Test]
        public void Blast_ThrowsTheWornHat_NotWithReduceMotion_NorAHatNotWorn()
        {
            Renderer hat = Hat();
            ModeEffects.Blast(Vector3.zero, null, hat);
            Renderer thrown = Part("Mode Effect Hat");
            Assert.IsNotNull(thrown, "the hat is thrown");
            Assert.AreSame(hat.GetComponent<MeshFilter>().sharedMesh, thrown.GetComponent<MeshFilter>().sharedMesh, "their own hat");
            Assert.Less(Vector3.Distance(hat.transform.position, thrown.transform.position), 0.01f, "from their head");
            ModeEffects.Ready().Step(0.4f);
            Assert.Greater(Part("Mode Effect Hat").transform.position.y, hat.transform.position.y + 2f, "up it goes");
            Assert.AreEqual(ClashRings.LAYER, thrown.gameObject.layer, "a boosting player sees it too");

            ModeEffects.Clear();
            hat.enabled = false;
            ModeEffects.Blast(Vector3.zero, null, hat);
            Assert.IsNull(Part("Mode Effect Hat"), "no hat worn: none thrown");

            ModeEffects.Clear();
            hat.enabled = true;
            Comfort.ReduceMotion = true;
            ModeEffects.Blast(Vector3.zero, null, hat);
            Assert.IsNull(Part("Mode Effect Hat"), "Reduce motion: no flying hat");
            Assert.IsNotNull(Part("Mode Effect Light"), "the blast itself still shows");
        }

        [Test]
        public void Crown_ComesDownOverTheHead_AndASecondTakingEndsTheFirstBeam()
        {
            Transform rider = objects.NewGameObject("Rider").transform, other = objects.NewGameObject("Other").transform;
            Assert.AreEqual(0f, ModeEffects.CrownDrop(), "nothing taken: the crown sits on the head");
            ModeEffects.Crowned(rider, null);
            Assert.AreEqual(ModeEffects.CROWN_FROM, ModeEffects.CrownDrop(), 1e-4f);
            ModeEffects.Ready().Step(ModeEffects.CROWN_FALLS * 0.5f);
            Assert.That(ModeEffects.CrownDrop(), Is.GreaterThan(0f).And.LessThan(ModeEffects.CROWN_FROM * 0.5f), "fast at first, settling");
            ModeEffects.Ready().Step(ModeEffects.CROWN_FALLS * 0.5f + 0.01f);
            Assert.AreEqual(0f, ModeEffects.CrownDrop(), "on the head");

            ModeEffects.Crowned(other, null);
            Assert.AreEqual(1, ModeEffects.Showing(ModeEffects.Kind.Crown), "one crown, one beam");
            Assert.AreEqual(ModeEffects.CROWN_FROM, ModeEffects.CrownDrop(), 1e-4f, "and it comes down again");
        }

        [Test]
        public void Strike_ThePillarAndThePackageComeDownTogether()
        {
            Order lode = objects.Add<Order>();
            GameObject mesh = new GameObject("Package", typeof(MeshFilter), typeof(MeshRenderer));
            mesh.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            mesh.transform.SetParent(lode.transform);
            mesh.transform.position = new Vector3(5f, 1f, 5f);
            lode.orderMeshObject = mesh;

            Assert.AreEqual(0f, ModeEffects.PillarDrop());
            ModeEffects.Strike(new Vector3(5f, 0f, 5f), lode);
            Assert.AreEqual(ModeEffects.STRIKE_FROM, ModeEffects.PillarDrop(), 1e-3f);
            Assert.AreEqual(1f + ModeEffects.STRIKE_FROM, Part("Mode Effect Package").transform.position.y, 1e-3f, "the package starts as high as the pillar");
            ModeEffects.Ready().Step(ModeEffects.STRIKES * 0.5f);
            Assert.AreEqual(ModeEffects.STRIKE_FROM * 0.5f, ModeEffects.PillarDrop(), 1e-3f);
            Assert.AreEqual(1f + ModeEffects.STRIKE_FROM * 0.5f, Part("Mode Effect Package").transform.position.y, 1e-3f);
            ModeEffects.Ready().Step(ModeEffects.STRIKES * 0.5f + 0.06f);
            Assert.AreEqual(0f, ModeEffects.PillarDrop(), "landed");
            Assert.IsNull(Part("Mode Effect Package"), "and the order's own package is the one there");
            Assert.AreEqual(1, ModeEffects.Showing(ModeEffects.Kind.Strike), "the ring, the cracks and the nuggets go on");
        }

        // ---- The highlight reel ----

        [Test]
        public void AClipsKeyMoment_NamesItsEffect_AndWhoItIsOn()
        {
            Moment M(MomentKind kind, int seat, int other) { return new Moment { Kind = kind, Time = 10, Seat = seat, Other = other, TimeLeft = 60f }; }
            Clip caught = HighlightRules.Clips(new[] { M(MomentKind.Infected, 1, 2) })[0];
            Assert.AreEqual(2, caught.KeySeat, "whoever was caught, not the hunter");
            Assert.AreEqual(ReelEffect.Drain, ReelClip.EffectOf(caught.KeyKind, caught.KeySeat));
            Clip crowned = HighlightRules.Clips(new[] { M(MomentKind.CrownTaken, 3, 0) })[0];
            Assert.AreEqual(3, crowned.KeySeat, "the new holder");
            Assert.AreEqual(ReelEffect.Crown, ReelClip.EffectOf(crowned.KeyKind, crowned.KeySeat));
            Clip out_ = HighlightRules.Clips(new[] { M(MomentKind.PotatoExploded, 1, -1) })[0];
            Assert.AreEqual(ReelEffect.Blast, ReelClip.EffectOf(out_.KeyKind, out_.KeySeat));
            Assert.AreEqual(ReelEffect.None, ReelClip.EffectOf(MomentKind.Steal, 0), "nothing for the everyday moments");
            Assert.AreEqual(ReelEffect.None, ReelClip.EffectOf(MomentKind.CrownTaken, -1), "nor without a player");
        }

        [Test]
        public void AClipsEffect_ReachesEveryMachine()
        {
            ReelClip clip = new ReelClip { Start = 1, End = 3, KeyTime = 2, SeatsMask = 4, Effect = ReelEffect.Drain, EffectSeat = 2, Shots = new[] { new ReelShot { Cut = 1, Speed = 1 } } };
            ReelList sent = new ReelList { StartAt = 5, Length = 2, Clips = new[] { clip } }, received;
            using (FastBufferWriter writer = new FastBufferWriter(1024, Allocator.Temp))
            {
                writer.WriteNetworkSerializable(sent);
                using (FastBufferReader reader = new FastBufferReader(writer, Allocator.Temp))
                    reader.ReadNetworkSerializable(out received);
            }
            Assert.AreEqual(ReelEffect.Drain, received.Clips[0].Effect);
            Assert.AreEqual(2, received.Clips[0].EffectSeat);
            Assert.AreEqual(sent, received);
            sent.Clips[0].Effect = ReelEffect.Crown;
            Assert.AreNotEqual(sent, received, "a different effect is a different reel");
        }

        static ReelRecording Recording()
        {
            var recording = new ReelRecording(400);
            for (int i = 0; i <= 200; i++)
            {
                double time = 100 + i / 20.0;
                Vector3 ball = new Vector3((float)(time - 100) * 10, 1, 50);
                recording.Add(0, new ReelSample
                {
                    Time = time,
                    Pose = new ScooterPose { Ball = ball, Heading = 90, ModelPosition = ball - new Vector3(0, 0.5f, 0), ModelRotation = Quaternion.Euler(0, 90, 0) },
                    Flags = new DriveFlags(false, false, false, 0, true, false),
                });
            }
            return recording;
        }

        static ReelClip Clip(double start, ReelEffect effect)
        {
            return new ReelClip
            {
                Start = start, End = start + 2, KeyTime = start + 1, SeatsMask = 1, Caption = Caption.Crown, TimeLeftAtStart = 30, Effect = effect, EffectSeat = 0,
                Shots = new[] { new ReelShot { Kind = ShotKind.HighWide, Cut = start, Position = new Vector3(20, 20, 20), FramedMask = 1, Speed = 1 } },
            };
        }

        [UnityTest]
        public IEnumerator TheReel_PlaysEachClipsEffect_AsItsKeyMomentPasses()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while ((GameManager.Instance == null || GameManager.Instance.MainState != GameState.Menu) && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.Roster[0] == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return null;

            // Three clips of the one player, 2 s each: crowned, caught, blown up, each a second in
            ReelList list = new ReelList { StartAt = 1000, Clips = new[] { Clip(101, ReelEffect.Crown), Clip(104, ReelEffect.Drain), Clip(107, ReelEffect.Blast) } };
            foreach (ReelClip clip in list.Clips)
                list.Length += clip.RealLength;
            now = 1000.5;
            HighlightReel reel = HighlightReel.Play(list, Recording(), true);
            reel.Now = () => now;
            yield return null;
            Transform standIn = reel.StandIn(0);
            Assert.IsNotNull(standIn, "the player has a stand-in");
            Renderer ghost = standIn.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Player_Model");
            Material own = ghost.sharedMaterial;
            Assert.AreEqual(0, ModeEffects.Showing(ModeEffects.Kind.Crown), "nothing before the key moment");
            Assert.IsNull(GameObject.Find("Reel Crown"), "and no crown yet");

            now = 1001.1;
            yield return null;
            Assert.AreEqual(1, ModeEffects.Showing(ModeEffects.Kind.Crown), "the light comes down as the crown is taken");
            GameObject crown = GameObject.Find("Reel Crown");
            Assert.IsNotNull(crown, "with the crown itself");
            Assert.Greater(crown.transform.position.y, standIn.position.y + 1.5f, "on its way down");
            now = 1001.8;
            for (float until = Time.realtimeSinceStartup + 3f; ModeEffects.CrownDrop() > 0f && Time.realtimeSinceStartup < until;) // the effect runs in real time
                yield return null;
            yield return null;
            Assert.Less(Vector3.Distance(crown.transform.position, standIn.position), 3f, "on the stand-in's head");

            now = 1002.5; // the second clip, before the catch
            yield return null;
            Assert.AreEqual(0, ModeEffects.Showing(ModeEffects.Kind.Crown), "a cut ends the last clip's effect");
            Assert.IsFalse(crown.activeSelf, "and takes the crown off");
            Assert.AreSame(own, ghost.sharedMaterial, "their own colour before they're caught");
            now = 1003.05;
            yield return null;
            Assert.AreEqual(1, ModeEffects.Showing(ModeEffects.Kind.Drain), "the colour drains as they're caught");
            Assert.AreSame(own, ghost.sharedMaterial, "still theirs while it does");
            now = 1003.5;
            yield return null;
            Assert.AreNotSame(own, ghost.sharedMaterial, "infected once it has");

            now = 1004.5; // the third clip, before the blast
            yield return null;
            Assert.AreSame(own, ghost.sharedMaterial, "the next clip starts in their own colour again");
            Assert.IsTrue(standIn.gameObject.activeSelf);
            now = 1005.1;
            yield return null;
            Assert.AreEqual(1, ModeEffects.Showing(ModeEffects.Kind.Blast), "the blast as the package goes off");
            Assert.IsFalse(standIn.gameObject.activeSelf, "and they're gone");
            Assert.IsNotNull(GameObject.Find("Mode Effect Light"));

            reel.End();
            yield return null;
            Assert.AreEqual(0, ModeEffects.Showing(ModeEffects.Kind.Blast), "the reel's end takes its effects with it");
        }
    }
}
