using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.VFX;

namespace DoA.Tests
{
    /// <summary>
    /// Playing the highlight reel (HighlightReel): stand-ins act out the recording under one full-screen camera while the
    /// real players are hidden, the reel ends after its last clip or on everyone's skip, and everything comes back as it
    /// was. The clock's walk through the clips (StartClock) and the director's checks (RunReel, Playable) are Edit Mode;
    /// the playback tests enter Play Mode in the menu scene with one player (about 10 s each), as LateCameraTests
    /// </summary>
    public class HighlightReelTests
    {
        const string MENU_SCENE = "Assets/Scenes/Alex Player Testing.unity";
        const double START_AT = 1000.0;

        static double now; // the game's clock, as the reel reads it in Play Mode
        static bool pressing; // every seat holds A

        // ---- The clock (Edit Mode) ----

        static ReelShot Shot(double cut, float speed = 1f)
        {
            return new ReelShot { Kind = ShotKind.HighWide, Cut = cut, Position = new Vector3(0, 20, 0), FramedMask = 1, Speed = speed };
        }

        static ReelClip Clip(double start, double end, params ReelShot[] shots)
        {
            return new ReelClip { Start = start, End = end, KeyTime = (start + end) / 2, SeatsMask = 1, Shots = shots };
        }

        static ReelList List(double startAt, params ReelClip[] clips)
        {
            var list = new ReelList { Clips = clips, StartAt = startAt };
            foreach (ReelClip clip in clips)
                list.Length += clip.RealLength;
            return list;
        }

        // Clip A: 10-14, slowed to half from 12 for 1.5 s of clip time (5.5 s real). Clip B: 20-23 (3 s)
        static ReelList SlowThenPlain()
        {
            return List(100, Clip(10, 14, Shot(10), Shot(12, 0.5f)), Clip(20, 23, Shot(20)));
        }

        [Test]
        public void ShowParcelLook_WithoutAnOrder_IsACubeInThePipelinesOwnMaterial_NotAPrimitivesPinkDefault()
        {
            GameObject package = new GameObject("Package", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                HighlightReel.ShowParcelLook(package.transform, package.GetComponent<MeshFilter>(), package.GetComponent<MeshRenderer>(), 2, null);

                Assert.IsNotNull(package.GetComponent<MeshFilter>().sharedMesh);
                var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
                if (pipeline != null)
                    Assert.AreSame(pipeline.defaultMaterial, package.GetComponent<MeshRenderer>().sharedMaterial);
            }
            finally
            {
                Object.DestroyImmediate(package);
            }
        }

        [Test]
        public void StartClock_BeforeTheStart_IsTheFirstClipsStart()
        {
            Assert.AreEqual(10.0, HighlightReel.StartClock(SlowThenPlain(), 99.0), 1e-6);
            Assert.AreEqual(10.0, HighlightReel.StartClock(SlowThenPlain(), 100.0), 1e-6);
        }

        [Test]
        public void StartClock_WalksTheClips_HonouringSlowShotsAndCuts()
        {
            ReelList list = SlowThenPlain();

            Assert.AreEqual(11.0, HighlightReel.StartClock(list, 101.0), 1e-6, "full speed at first");
            Assert.AreEqual(12.0, HighlightReel.StartClock(list, 102.0), 1e-6, "the peak cuts in");
            Assert.AreEqual(12.5, HighlightReel.StartClock(list, 103.0), 1e-6, "half speed through the peak");
            Assert.AreEqual(13.5, HighlightReel.StartClock(list, 105.0), 1e-6, "the peak's 1.5 s of clip time took 3 s");
            Assert.AreEqual(20.1, HighlightReel.StartClock(list, 105.6), 1e-4, "a hard cut to the next clip");
            Assert.AreEqual(22.5, HighlightReel.StartClock(list, 108.0), 1e-4);
        }

        [Test]
        public void StartClock_PastTheEnd_IsDone()
        {
            Assert.IsTrue(double.IsPositiveInfinity(HighlightReel.StartClock(SlowThenPlain(), 108.6)));
            Assert.IsTrue(double.IsPositiveInfinity(HighlightReel.StartClock(new ReelList { Clips = new ReelClip[0] }, 0)), "no clips: done");
        }

        [Test]
        public void StartClock_APeakCutShortByTheClipsEnd()
        {
            // Slowed from 12, but the clip ends at 12.5: 2 s at full speed, then 0.5 s of clip time at half (3 s real)
            ReelList list = List(0, Clip(10, 12.5, Shot(10), Shot(12, 0.5f)), Clip(20, 21, Shot(20)));

            Assert.AreEqual(12.25, HighlightReel.StartClock(list, 2.5), 1e-6);
            Assert.AreEqual(20.5, HighlightReel.StartClock(list, 3.5), 1e-4, "the second clip starts 3 s in");
        }

        [Test]
        public void Playable_TooLongWithPeaks_DropsThePeaks()
        {
            // Eight 3 s clips, each with a peak: 36 s, over the cap. Their first shots alone: 24 s
            var clips = new ReelClip[ReelList.MAX_CLIPS];
            for (int i = 0; i < clips.Length; i++)
                clips[i] = Clip(i * 10, i * 10 + 3, Shot(i * 10), Shot(i * 10 + 1, 0.5f));
            ReelList list = List(5, clips);
            Assert.IsFalse(NetChecks.Sane(list), "the test's reel is over the cap");

            ReelList playable = HighlightDirector.Playable(list);

            Assert.IsTrue(NetChecks.Sane(playable));
            Assert.AreEqual(clips.Length, playable.Clips.Length);
            Assert.AreEqual(24f, playable.Length, 1e-4);
            Assert.AreEqual(5.0, playable.StartAt);
            foreach (ReelClip clip in playable.Clips)
                Assert.AreEqual(1, clip.Shots.Length, "each clip keeps its first shot");
        }

        [Test]
        public void Playable_TooLongEvenWithoutPeaks_PlaysNothing()
        {
            var clips = new ReelClip[ReelList.MAX_CLIPS];
            for (int i = 0; i < clips.Length; i++)
                clips[i] = Clip(i * 10, i * 10 + 5, Shot(i * 10));
            ReelList playable = HighlightDirector.Playable(List(5, clips));

            Assert.AreEqual(0, playable.Clips.Length);
        }

        [Test]
        public void Playable_OverTheReelCapOnlyWithPeaks_DropsThePeaks()
        {
            // Four 4 s clips, each with a half-speed peak adding 1.5 s: 22 s to play, which every machine accepts but the spec's 20 s doesn't
            var clips = new ReelClip[4];
            for (int i = 0; i < clips.Length; i++)
                clips[i] = Clip(i * 10, i * 10 + 4, Shot(i * 10), Shot(i * 10 + 1, 0.5f));
            ReelList list = List(5, clips);
            Assert.IsTrue(NetChecks.Sane(list), "a list the machines accept");
            Assert.Greater(list.Length, HighlightRules.MAX_REEL, "but longer than the reel may play");

            ReelList playable = HighlightDirector.Playable(list);

            Assert.IsTrue(NetChecks.Sane(playable));
            Assert.LessOrEqual(playable.Length, HighlightRules.MAX_REEL);
            Assert.AreEqual(16f, playable.Length, 1e-4);
            Assert.AreEqual(clips.Length, playable.Clips.Length);
            foreach (ReelClip clip in playable.Clips)
                Assert.AreEqual(1, clip.Shots.Length, "no peak shots");
        }

        [Test]
        public void Playable_OverTheReelCap_DropsOtherPeaksFirst_KeepsTheStealsSlowMotion()
        {
            // Four 4 s clips, each with a half-speed peak adding 1.5 s: 22 s. The first is a steal's: dropping the other
            // three peaks plays it in 17.5 s
            var clips = new ReelClip[4];
            for (int i = 0; i < clips.Length; i++)
                clips[i] = Clip(i * 10, i * 10 + 4, Shot(i * 10), Shot(i * 10 + 1, 0.5f));
            clips[0].Stolen = true;
            ReelList list = List(5, clips);
            Assert.Greater(list.Length, HighlightRules.MAX_REEL);

            ReelList playable = HighlightDirector.Playable(list);

            Assert.IsTrue(NetChecks.Sane(playable));
            Assert.AreEqual(17.5f, playable.Length, 1e-4);
            Assert.AreEqual(2, playable.Clips[0].Shots.Length, "the steal keeps its slow motion");
            Assert.AreEqual(0.5f, playable.Clips[0].Shots[1].Speed);
            for (int i = 1; i < clips.Length; i++)
                Assert.AreEqual(1, playable.Clips[i].Shots.Length, "clip " + i + "'s peak goes");
        }

        [Test]
        public void Playable_FirstShotsOnly_StillKeepsTheStealsSlowMotion()
        {
            // Eight 3 s clips with a peak and a full-speed cut-away each; one a steal's. Without the other peaks: 25.5 s,
            // over the reel's cap: down to the first shots, and the steal's slow motion (25.5 s still: every machine takes it)
            var clips = new ReelClip[ReelList.MAX_CLIPS];
            for (int i = 0; i < clips.Length; i++)
                clips[i] = Clip(i * 10, i * 10 + 3, Shot(i * 10), Shot(i * 10 + 0.5), Shot(i * 10 + 1, 0.5f));
            clips[2].Stolen = true;

            ReelList playable = HighlightDirector.Playable(List(5, clips));

            Assert.IsTrue(NetChecks.Sane(playable));
            Assert.AreEqual(25.5f, playable.Length, 1e-4);
            Assert.AreEqual(2, playable.Clips[2].Shots.Length, "the steal's first shot and its slow motion");
            Assert.AreEqual(0.5f, playable.Clips[2].Shots[1].Speed);
            Assert.AreEqual(1, playable.Clips[3].Shots.Length);
        }

        [Test]
        public void ADirectorMadeReel_OfSteals_PlaysWithinTheReel_AndEveryMachineTakesIt()
        {
            // Twelve steals between four seats, 10 s apart, filmed by the director: each picked clip slows down on its
            // steal, and the whole reel plays within MAX_REEL as made, peaks and all
            ReelRecording recording = StealRecording();
            var moments = new List<Moment>();
            for (int i = 0; i < 12; i++)
            {
                double time = 10 + i * 10;
                moments.Add(new Moment { Kind = MomentKind.Steal, Time = time, Seat = i % 4, Other = (i + 1) % 4, TimeLeft = 200f - (float)time, Place = new Vector3((float)time * 2f, 0f, 3f) });
            }
            List<Clip> clips = HighlightRules.Pick(HighlightRules.Clips(moments), new[] { 0, 1, 2, 3 });
            ReelList list = ReelList.From(clips, new ShotDirector(recording, (a, b) => true), 500);

            Assert.IsTrue(NetChecks.Sane(list));
            Assert.LessOrEqual(list.Length, HighlightRules.MAX_REEL + 1e-4);
            Assert.AreEqual(list, HighlightDirector.Playable(list), "nothing to strip");
            foreach (ReelClip clip in list.Clips)
            {
                Assert.IsTrue(clip.Stolen);
                Assert.AreEqual(Caption.Theft, clip.Caption);
                Assert.IsTrue(System.Array.Exists(clip.Shots, shot => shot.Speed == ShotDirector.PEAK_SPEED), "slows down on the steal");
            }
        }

        // Four seats driving along x at 2 m/s from 0 to 140 s, side by side 3 m apart
        static ReelRecording StealRecording()
        {
            var recording = new ReelRecording(3000);
            for (int i = 0; i <= 2800; i++)
            {
                for (int seat = 0; seat < 4; seat++)
                {
                    Vector3 ball = new Vector3(i / 20f * 2f, 0f, seat * 3f);
                    recording.Add(seat, new ReelSample { Time = i / 20.0, Pose = new ScooterPose { Ball = ball, Heading = 90f, ModelPosition = ball, ModelRotation = Quaternion.identity } });
                }
            }
            return recording;
        }

        // ---- The drop-off marker (Edit Mode) ----

        const string ORDER = "Assets/Prefabs/Packages/Order.prefab";

        [Test]
        public void DropOffMarker_CopiesTheGamesBeacon_AsADropOff_WithoutItsScripts()
        {
            GameObject order = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ORDER));
            GameObject parent = new GameObject("Reel");
            try
            {
                OrderBeacon beacon = order.GetComponent<Order>().beacon;
                Assert.IsNotNull(beacon, "the order has its beacon");

                GameObject marker = HighlightReel.BuildDropOffMarker(beacon, parent.transform);

                Assert.IsNotNull(marker);
                Assert.AreSame(parent.transform, marker.transform.parent);
                Assert.IsTrue(marker.activeInHierarchy);
                VisualEffect beam = marker.GetComponentInChildren<VisualEffect>(true);
                Assert.IsNotNull(beam, "the beam is copied");
                Assert.IsTrue(beam.enabled && beam.gameObject.activeInHierarchy, "and on");
                Assert.AreNotSame(beacon.beaconFX, beam);
                if (beam.HasVector4("MainColor"))
                {
                    Assert.AreEqual((Vector4)beacon.DropoffMainColor, beam.GetVector4("MainColor"), "the drop-off's colour");
                    Assert.AreEqual((Vector4)beacon.DropoffSubColor, beam.GetVector4("SubColor"));
                }
                foreach (MonoBehaviour script in marker.GetComponentsInChildren<MonoBehaviour>(true))
                    Assert.Fail("a script is left on the marker: " + script.GetType().Name);
                Assert.IsEmpty(marker.GetComponentsInChildren<Collider>(true), "nothing to drive into");
                Assert.IsNotNull(beacon.Customer, "the order's beacon has its customer");
                Transform customer = System.Array.Find(marker.GetComponentsInChildren<Transform>(true), part => part.name == beacon.Customer.name);
                Assert.IsNotNull(customer, "the customer waits there too");
                Assert.IsTrue(customer.gameObject.activeInHierarchy);
                Assert.AreEqual(marker.transform.position, customer.position, "on the spot");
                Assert.IsTrue(beacon.beaconFX != null && beacon.GetComponent<OrderBeacon>() != null, "the beacon itself is left alone");
            }
            finally
            {
                Object.DestroyImmediate(parent);
                Object.DestroyImmediate(order);
            }
        }

        [Test]
        public void DropOffMarker_NoBeacon_IsAGlowingColumn()
        {
            GameObject parent = new GameObject("Reel");
            var made = new List<Material>();
            try
            {
                GameObject marker = HighlightReel.BuildDropOffMarker(null, parent.transform, made);

                Assert.IsNotNull(marker);
                Assert.AreSame(parent.transform, marker.transform.parent);
                Renderer column = marker.GetComponentInChildren<Renderer>(true);
                Assert.IsNotNull(column, "something to see");
                Assert.Greater(column.bounds.size.y, 3f, "a tall column");
                Assert.IsEmpty(marker.GetComponentsInChildren<Collider>(true));
                Assert.AreEqual(1, made.Count, "its glow, for the reel to destroy");
                Assert.AreSame(made[0], column.sharedMaterial);
            }
            finally
            {
                Object.DestroyImmediate(parent);
                foreach (Material material in made)
                    Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void Playable_WithinTheReelCap_IsLeftAlone()
        {
            ReelList list = List(5, Clip(0, 4, Shot(0), Shot(1, 0.5f)), Clip(10, 14, Shot(10), Shot(11, 0.5f)));

            ReelList playable = HighlightDirector.Playable(list);

            Assert.AreEqual(list, playable);
            Assert.AreEqual(2, playable.Clips[0].Shots.Length, "the peaks stay");
        }

        [Test]
        public void RealLength_AgreesWithPlayback_OnADirectorMadeList()
        {
            // Two seats driving along x at 2 m/s from 0 to 10 s; every shot clear. Big clips get a slow peak shot: one
            // with all of its slow stretch, one cut short by the clip's end
            var recording = new ReelRecording(400);
            for (int i = 0; i <= 200; i++)
            {
                for (int seat = 0; seat < 2; seat++)
                {
                    Vector3 ball = new Vector3(i / 20f * 2f, 0f, seat * 3f);
                    recording.Add(seat, new ReelSample { Time = i / 20.0, Pose = new ScooterPose { Ball = ball, Heading = 90f, ModelPosition = ball, ModelRotation = Quaternion.identity } });
                }
            }
            var clips = new List<Clip>
            {
                new Clip { Start = 2, End = 6, KeyTime = 4, Score = 20, SeatsMask = 0b11, KeyPlace = new Vector3(8, 0, 1.5f) },
                new Clip { Start = 6.5, End = 8.5, KeyTime = 8, Score = 20, SeatsMask = 0b11, KeyPlace = new Vector3(16, 0, 1.5f) },
            };
            ReelList list = ReelList.From(clips, new ShotDirector(recording, (a, b) => true), 50);
            Assert.IsTrue(System.Array.TrueForAll(list.Clips, clip => clip.Shots.Length == 2 && clip.Shots[1].Speed < 1f), "each clip has a peak");

            Assert.IsFalse(double.IsPositiveInfinity(HighlightReel.StartClock(list, 50 + list.Length - 0.001)), "still playing just before Length");
            Assert.AreEqual(8.5, HighlightReel.StartClock(list, 50 + list.Length - 0.0001), 1e-3, "at the last clip's end");
            Assert.IsTrue(double.IsPositiveInfinity(HighlightReel.StartClock(list, 50 + list.Length + 0.001)), "done just after Length");
        }

        // The reel list the director played, through a seam (a static: no lambda over a test's locals)
        static ReelList edited;

        static HighlightReel NoteList(ReelList list, ReelRecording recording, bool decides)
        {
            edited = list;
            return null;
        }

        [Test]
        public void RunReel_AMomentJustBeforeTimeUp_GetsAClipThatEndsWithTheRecording()
        {
            // Both seats recorded from 100 to 110 (the round's end); a steal at 109.5 would get a clip to 111
            ReelRecording recording = Recording();
            GameObject holder = new GameObject("Director");
            try
            {
                HighlightDirector director = holder.AddComponent<HighlightDirector>();
                director.Recording = recording;
                director.RoundEnd = 110.0;
                director.Moments.Add(new Moment { Kind = MomentKind.Steal, Time = 109.5, Seat = 0, Other = 1, TimeLeft = 0.5f, Place = new Vector3(100, 1, 50) });
                edited = default;
                director.PlayReel = NoteList;

                director.RunReel().MoveNext();

                Assert.IsNotNull(edited.Clips, "a list was made");
                Assert.AreEqual(1, edited.Clips.Length, "and it is playable");
                ReelClip clip = edited.Clips[0];
                Assert.LessOrEqual(clip.End, 110.0, "the clip ends with the round");
                Assert.GreaterOrEqual(clip.End - clip.Start, HighlightRules.MIN_CLIP - 1e-6, "still long enough");
                Assert.GreaterOrEqual(clip.Start, recording.First(0), "and not before the recording");
                Assert.GreaterOrEqual(clip.KeyTime, clip.Start);
                Assert.LessOrEqual(clip.KeyTime, clip.End);
                Assert.IsTrue(NetChecks.Sane(edited));
                for (int seat = 0; seat < 2; seat++)
                    Assert.IsTrue(recording.TryGet(seat, clip.End, out ReelSample sample) && !sample.Flags.Hidden, "a stand-in shows at the clip's end (seat " + seat + ")");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void RunReel_NoMoments_YieldsAtOnce()
        {
            GameObject holder = new GameObject("Director");
            try
            {
                HighlightDirector director = holder.AddComponent<HighlightDirector>();
                director.Recording = new ReelRecording(10);

                Assert.IsFalse(director.RunReel().MoveNext(), "nothing to show: no reel, not even a frame");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        // ---- The camera's framing (Edit Mode) ----

        const float FRAME = 1f / 60f;

        // A scooter passing 10 m from the camera at 10 m/s turns the view by at most 10/10 rad/s, 0.955 degrees a
        // 60 fps frame. A steady camera follows it with a little to spare and adds no shake of its own
        const float MOST_TURN = 1.2f;

        // Seat 0 driving along +x at 10 m/s from 0 to 10 s at 20 Hz, its ball bouncing 0.3 m up then down each sample
        static ReelRecording Bouncing()
        {
            var recording = new ReelRecording(400);
            for (int i = 0; i <= 200; i++)
            {
                double time = i / 20.0;
                Vector3 ball = new Vector3((float)time * 10f, i % 2 == 0 ? 1.3f : 0.7f, 0f);
                recording.Add(0, new ReelSample { Time = time, Pose = new ScooterPose { Ball = ball, Heading = 90f, ModelPosition = ball, ModelRotation = Quaternion.identity } });
            }
            return recording;
        }

        // A camera 10 m to the side of x = 50, which the scooter passes 5 s in
        static ReelShot Beside()
        {
            return new ReelShot { Kind = ShotKind.Low, Cut = 1, Position = new Vector3(50f, 1.8f, 10f), FramedMask = 1, Speed = 1 };
        }

        // Plays a shot from 1 s to 9 s at 60 fps: the most the camera turned between two frames (degrees), and whether it stayed put
        static float MostTurn(ReelShot shot, ReelRecording recording, out bool stayed)
        {
            var framing = new HighlightReel.Framing();
            float most = 0f;
            stayed = true;
            Vector3 place = Vector3.zero;
            Quaternion last = Quaternion.identity;
            for (int frame = 0; frame <= 480; frame++)
            {
                HighlightReel.Frame(ref framing, shot, recording, 1, 1.0 + frame / 60.0, frame == 0, FRAME);
                if (frame == 0)
                    place = framing.Position;
                else
                {
                    stayed &= framing.Position == place;
                    most = Mathf.Max(most, Quaternion.Angle(last, framing.Rotation));
                }
                last = framing.Rotation;
            }
            return most;
        }

        [Test]
        public void Frame_ABouncingScooterPassing_TheCameraTurnsSmoothly()
        {
            float most = MostTurn(Beside(), Bouncing(), out bool stayed);

            Assert.IsTrue(stayed, "the camera stays where the shot put it");
            Assert.LessOrEqual(most, MOST_TURN, "no more than " + MOST_TURN + " degrees a frame, the bounce smoothed out");
        }

        [Test]
        public void Frame_AMovingKind_StaysWhereItCutIn()
        {
            var shot = new ReelShot { Kind = ShotKind.Behind, Cut = 1, Subject = 0, Offset = new Vector3(0, 3, -7), FramedMask = 1, Speed = 1 };
            ReelRecording recording = Bouncing();

            MostTurn(shot, recording, out bool stayed);

            Assert.IsTrue(stayed, "it no longer rides its subject's bouncing ball");
        }

        [Test]
        public void Frame_ACut_SnapsTheAim_ThenItFollowsSmoothly_HorizonLevel()
        {
            ReelRecording recording = Bouncing();
            var framing = new HighlightReel.Framing();
            for (int frame = 0; frame < 60; frame++)
                HighlightReel.Frame(ref framing, Beside(), recording, 1, 1.0 + frame / 60.0, frame == 0, FRAME);

            ReelShot next = new ReelShot { Kind = ShotKind.HighWide, Cut = 2, Position = new Vector3(20f, 18f, -25f), FramedMask = 1, Speed = 1 };
            HighlightReel.Frame(ref framing, next, recording, 1, 2.0, true, FRAME);

            Assert.IsTrue(recording.TryGet(0, 2.0, out ReelSample sample));
            Assert.Less(Vector3.Distance(sample.Pose.Ball, framing.Aim), 1e-4f, "a cut aims straight at the action");
            Vector3 look = framing.Rotation * Vector3.forward;
            Assert.Less(Vector3.Angle(sample.Pose.Ball - next.Position, look), 0.01f);
            Assert.AreEqual(next.Position, framing.Position);

            HighlightReel.Frame(ref framing, next, recording, 1, 2.0 + 1 / 60.0, false, FRAME);
            Assert.IsTrue(recording.TryGet(0, 2.0 + 1 / 60.0, out sample));
            Assert.Greater(Vector3.Distance(sample.Pose.Ball, framing.Aim), 0.01f, "between cuts the aim eases after it");
            Assert.AreEqual(0f, (framing.Rotation * Vector3.right).y, 1e-5f, "no roll: the horizon stays level");
        }

        // ---- Playback (Play Mode) ----

        // Two seats driving along x from 100 to 110 at 10 m/s, at 20 samples a second
        static ReelRecording Recording()
        {
            var recording = new ReelRecording(400);
            for (int seat = 0; seat < 2; seat++)
            {
                for (int i = 0; i <= 200; i++)
                {
                    double time = 100 + i / 20.0;
                    Vector3 ball = new Vector3(seat * 5 + (float)(time - 100) * 10, 1, 50);
                    recording.Add(seat, new ReelSample
                    {
                        Time = time,
                        Pose = new ScooterPose { Ball = ball, Heading = 90, ModelPosition = ball - new Vector3(0, 0.5f, 0), ModelRotation = Quaternion.Euler(0, 90, 0) },
                        Flags = new DriveFlags(i % 40 < 20, false, false, 0, true, false),
                        Carrying = (byte)(seat == 0 ? (int)Constants.OrderValue.Hard + 1 : 0),
                    });
                }
            }
            return recording;
        }

        // A static wide shot of both, then one riding behind seat 1
        static ReelList TwoClips()
        {
            ReelClip wide = new ReelClip
            {
                Start = 101, End = 103, KeyTime = 102, SeatsMask = 0b11, Caption = Caption.Theft, TimeLeftAtStart = 30,
                Shots = new[] { new ReelShot { Kind = ShotKind.HighWide, Cut = 101, Position = new Vector3(20, 20, 20), FramedMask = 0b11, Speed = 1 } },
            };
            ReelClip behind = new ReelClip
            {
                Start = 105, End = 107, KeyTime = 106, SeatsMask = 0b10, Caption = Caption.Water, TimeLeftAtStart = 25,
                Shots = new[] { new ReelShot { Kind = ShotKind.Behind, Cut = 105, Subject = 1, Offset = new Vector3(0, 3, -7), FramedMask = 0b10, Speed = 1 } },
            };
            return List(START_AT, wide, behind);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (Application.isPlaying)
                yield return new ExitPlayMode();

            EditorSceneManager.playModeStartScene = null;
            TestPlayers.RemoveAll();
            GameAuthority.Role = NetworkRole.Offline;
        }

        // Play Mode starts in the menu (the test yields EnterPlayMode itself: an Edit Mode test can't from a nested one)
        static EnterPlayMode InTheMenu()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MENU_SCENE);
            return new EnterPlayMode();
        }

        // Then a player joins (the title screen lets only player 1 in): seat 1 is recorded, but has no one to copy
        static IEnumerator OnePlayer()
        {
            LogAssert.ignoreFailingMessages = true;
            float deadline = Time.realtimeSinceStartup + 60;
            while ((GameManager.Instance == null || GameManager.Instance.MainState != GameState.Menu) && Time.realtimeSinceStartup < deadline)
                yield return null;
            TestPlayers.Add();
            deadline = Time.realtimeSinceStartup + 10;
            while (PlayerInstantiate.Instance.Roster[0] == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(PlayerInstantiate.Instance.Roster[0], "a player joined");
            yield return null;
        }

        static HighlightReel Play()
        {
            now = START_AT + 0.5;
            pressing = false;
            HighlightReel reel = HighlightReel.Play(TwoClips(), Recording(), true);
            reel.Now = () => now;
            reel.Skipper.Pressed = seat => pressing;
            return reel;
        }

        // Every renderer and canvas under the roster's players, and whether it's on
        static Dictionary<Behaviour, bool> CanvasesNow()
        {
            var state = new Dictionary<Behaviour, bool>();
            foreach (PlayerSlot slot in PlayerInstantiate.Instance.Roster.Players)
            {
                foreach (Canvas canvas in slot.Player.GetComponentsInChildren<Canvas>(true))
                    state[canvas] = canvas.enabled;
            }
            return state;
        }

        static Dictionary<Renderer, bool> RenderersNow()
        {
            var state = new Dictionary<Renderer, bool>();
            foreach (PlayerSlot slot in PlayerInstantiate.Instance.Roster.Players)
            {
                foreach (Renderer renderer in slot.Player.GetComponentsInChildren<Renderer>(true))
                    state[renderer] = renderer.enabled;
            }
            return state;
        }

        static void AssertRestored(Dictionary<Renderer, bool> renderers, Dictionary<Behaviour, bool> canvases)
        {
            foreach (KeyValuePair<Renderer, bool> before in renderers)
            {
                if (before.Key != null)
                    Assert.AreEqual(before.Value, before.Key.enabled, before.Key.name + " is back as it was");
            }
            foreach (KeyValuePair<Behaviour, bool> before in canvases)
            {
                if (before.Key != null)
                    Assert.AreEqual(before.Value, before.Key.enabled, before.Key.name + " is back as it was");
            }
        }

        [UnityTest]
        public IEnumerator Play_CoversThePlayersAndHidesTheirRenderers()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            Dictionary<Renderer, bool> before = RenderersNow();
            Assert.IsTrue(before.ContainsValue(true), "the players are drawn in the menu");

            Play();
            yield return null;
            yield return null;

            Assert.IsTrue(CameraBudget.CoveredNow(), "the reel's camera covers the players' views");
            foreach (KeyValuePair<Renderer, bool> renderer in before)
                Assert.IsFalse(renderer.Key.enabled, renderer.Key.name + " is hidden");
        }

        // The renderers switched on under a model, leaving out trails: the reel strips the player's and adds its own boost trail
        static int Drawn(Transform model)
        {
            int drawn = 0;
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.enabled && !(renderer is TrailRenderer))
                    drawn++;
            }
            return drawn;
        }

        // The hat, from the scooter model
        static readonly string HAT_IN_MODEL = ScooterLook.HAT.Substring(ScooterLook.MODEL.Length + 1);

        [UnityTest]
        public IEnumerator Play_StandInLooksLikeThePlayer_GhostColourAndHat()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            Transform avatar = HighlightReel.Avatar(PlayerInstantiate.Instance.Roster[0]);
            Transform live = avatar != null ? avatar.Find(ScooterLook.MODEL) : null;
            Assert.IsNotNull(live, "the player has a scooter model");
            int liveDrawn = Drawn(live);
            Assert.Greater(liveDrawn, 0, "the player is drawn in the menu");
            Transform liveHat = live.Find(HAT_IN_MODEL);
            Assert.IsNotNull(liveHat, "the player's model has its hat slot");
            bool hatWorn = liveHat.gameObject.activeSelf;

            HighlightReel reel = Play();
            yield return null;
            yield return null;

            Transform standIn = reel.StandIn(0);
            Assert.IsNotNull(standIn, "the player has a stand-in");
            Assert.IsTrue(standIn.gameObject.activeInHierarchy, "and it shows half a second in");
            Assert.Greater(Drawn(standIn), 0, "the stand-in is drawn, not only its parcel");
            Assert.AreEqual(liveDrawn, Drawn(standIn), "drawn as the player's own model was before the reel");
            Transform hat = standIn.Find(HAT_IN_MODEL);
            Assert.IsNotNull(hat, "the stand-in has the hat slot");
            Assert.AreEqual(hatWorn, hat.gameObject.activeSelf, "the hat is worn (or not) as the player's is");
            reel.End();
        }

        [UnityTest]
        public IEnumerator Play_StandInGhost_DrawnEvenWhenTheLiveGhostWasOffAtTheCopy()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            Transform avatar = HighlightReel.Avatar(PlayerInstantiate.Instance.Roster[0]);
            SkinnedMeshRenderer liveGhost = avatar.Find(ScooterLook.GHOST).GetComponent<SkinnedMeshRenderer>();
            bool was = liveGhost.enabled, wasForced = liveGhost.forceRenderingOff;
            liveGhost.enabled = false;            // a ghost out, respawning or faded away as the reel starts
            liveGhost.forceRenderingOff = true;

            HighlightReel reel = Play();
            yield return null;
            yield return null;
            liveGhost.enabled = was;
            liveGhost.forceRenderingOff = wasForced;

            Transform standIn = reel.StandIn(0);
            Assert.IsNotNull(standIn);
            Transform ghost = standIn.Find(ScooterLook.GHOST.Substring(ScooterLook.MODEL.Length + 1));
            Assert.IsNotNull(ghost, "the stand-in has the ghost");
            SkinnedMeshRenderer skin = ghost.GetComponent<SkinnedMeshRenderer>();
            Assert.IsNotNull(skin, "the ghost is a skinned mesh");
            Assert.IsTrue(ghost.gameObject.activeInHierarchy, "on");
            Assert.IsTrue(skin.enabled, "its renderer is on");
            Assert.IsFalse(skin.forceRenderingOff, "and not forced off");
            Assert.IsTrue(skin.updateWhenOffscreen, "and not culled for want of an Animator keeping its bounds");
            Assert.IsNotNull(skin.sharedMesh);
            Assert.Greater(skin.sharedMesh.bounds.size.magnitude, 0.1f, "a ghost of some size");
            Assert.Greater(skin.transform.lossyScale.x, 0.01f, "at its size, not shrunk away");
            Assert.Greater(Vector3.Dot(standIn.lossyScale, Vector3.one), 0.01f);
            reel.End();
        }

        [UnityTest]
        public IEnumerator Play_StandInsFollowTheRecording()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightReel reel = Play();
            ReelRecording recording = Recording();
            yield return null;
            yield return null;

            Assert.AreEqual(101.5, reel.Clock, 1e-6, "half a second into the reel");
            Assert.IsTrue(recording.TryGet(0, 101.5, out ReelSample sample));
            Transform standIn = reel.StandIn(0);
            Assert.IsNotNull(standIn, "the player has a stand-in");
            Assert.IsTrue(standIn.gameObject.activeInHierarchy);
            Assert.Less(Vector3.Distance(sample.Pose.ModelPosition, standIn.position), 0.01f, "it's where it was recorded");
            Assert.IsNull(reel.StandIn(1), "no player in seat 1 to copy");

            now = START_AT + 2.5; // 0.5 s into the second clip: a Behind shot, held where it cut in behind seat 1
            yield return null;
            Assert.AreEqual(105.5, reel.Clock, 1e-6, "a hard cut to the second clip");
            Assert.IsTrue(recording.TryGet(1, 105.0, out ReelSample subject));
            Vector3 expected = subject.Pose.Ball + Quaternion.Euler(0, subject.Pose.Heading, 0) * new Vector3(0, 3, -7);
            Assert.AreEqual(0, reel.Camera.cullingMask & 1 << LayerMask.NameToLayer("Phase"), "no boxes round the buildings (a boosting player's view only)");
            Assert.Less(Vector3.Distance(expected, reel.Camera.transform.position), 0.01f, "the camera sits behind its subject's place at the cut");
            now = START_AT + 3.0;
            yield return null;
            Assert.Less(Vector3.Distance(expected, reel.Camera.transform.position), 0.01f, "and stays there: it doesn't ride along");
        }

        [UnityTest]
        public IEnumerator Play_EndsAfterTheLastClip_AndRestoresEverything()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            Dictionary<Renderer, bool> renderers = RenderersNow();
            Dictionary<Behaviour, bool> canvases = CanvasesNow();
            HighlightReel reel = Play();
            yield return null;
            Assert.IsFalse(reel.Done);

            now = START_AT + 4.1;
            yield return null;
            yield return null;

            Assert.IsTrue(reel.Done, "done after the last clip");
            Assert.IsTrue(reel == null, "the reel is gone");
            Assert.IsFalse(CameraBudget.CoveredNow(), "the players' views are back");
            AssertRestored(renderers, canvases);
        }

        [UnityTest]
        public IEnumerator Skip_AllSeatsVote_EndsEarly()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightReel reel = Play();

            // A fresh press once the prompt shows: both players hold A
            float wait = Time.realtimeSinceStartup + SkipHold.SHOW_AFTER + 0.3f;
            while (Time.realtimeSinceStartup < wait)
                yield return null;
            pressing = true;
            float deadline = Time.realtimeSinceStartup + 3f;
            while (reel != null && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.IsTrue(reel.Done, "everyone voted: the reel ended");
            Assert.Less(reel.Clock, 103.0, "early: still in the first clip");
        }

        [UnityTest]
        public IEnumerator End_Twice_IsHarmless()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            Dictionary<Renderer, bool> renderers = RenderersNow();
            Dictionary<Behaviour, bool> canvases = CanvasesNow();
            HighlightReel reel = Play();
            yield return null;

            reel.End();
            Assert.DoesNotThrow(reel.End);
            yield return null;

            Assert.IsTrue(reel == null);
            AssertRestored(renderers, canvases);
        }

        [UnityTest]
        public IEnumerator End_AfterARosterSeatLeft_DoesNotThrow()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            Dictionary<Renderer, bool> renderers = RenderersNow();
            Dictionary<Behaviour, bool> canvases = CanvasesNow();
            HighlightReel reel = Play();
            yield return null;

            Object.Destroy(PlayerInstantiate.Instance.Roster[0].Player);
            yield return null;
            yield return null;

            Assert.DoesNotThrow(reel.End);
            yield return null;
            Assert.IsTrue(reel == null);
            AssertRestored(renderers, canvases); // nothing left of the player's to restore, and nothing thrown
        }
        // The reel the director started, and the loads it asked for (statics: an iterator's lambdas can't share its locals safely)
        static HighlightReel played;
        static int loads;

        static HighlightReel PlayAndKeep(ReelList list, ReelRecording recording, bool decides)
        {
            played = HighlightReel.Play(list, recording, decides);
            return played;
        }

        static void CountLoad() { loads++; }

        // The director with a steal by seat 0 on seat 1 at 105, in the recording, and its reel started through a seam
        static HighlightDirector DirectorWithAMoment()
        {
            HighlightDirector director = HighlightDirector.Instance;
            Assert.IsNotNull(director, "the director made on launch");
            director.Recording = Recording();
            director.Moments.Clear();
            director.Moments.Add(new Moment { Kind = MomentKind.Steal, Time = 105, Seat = 0, Other = 1, TimeLeft = 20, Place = new Vector3(55, 1, 50) });
            return director;
        }

        [UnityTest]
        public IEnumerator RunReel_PlayThrows_FinishesAndRestoresThePlayers()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            Dictionary<Renderer, bool> renderers = RenderersNow();
            Dictionary<Behaviour, bool> canvases = CanvasesNow();
            HighlightDirector director = DirectorWithAMoment();
            director.PlayReel = (list, recording, decides) => HighlightReel.Play(list, null, decides); // throws once the players are hidden
            LogAssert.Expect(LogType.Exception, new Regex("NullReferenceException"));

            IEnumerator run = director.RunReel();
            Assert.IsFalse(run.MoveNext(), "no reel: RunReel ends at once, so the load follows");
            Assert.IsFalse(director.ReelCutShort);
            yield return null;

            Assert.IsNull(GameObject.Find("Highlight Reel"), "the half-built reel is gone");
            AssertRestored(renderers, canvases);
        }

        static double ThrowingClock() { throw new System.InvalidOperationException("clock broke"); }

        [UnityTest]
        public IEnumerator Playback_ThrowsInAFrame_LogsEndsAndRestoresThePlayers()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            Dictionary<Renderer, bool> renderers = RenderersNow();
            Dictionary<Behaviour, bool> canvases = CanvasesNow();
            HighlightReel reel = Play();
            yield return null;
            Assert.IsFalse(reel.Done);
            reel.Now = ThrowingClock;
            LogAssert.Expect(LogType.Exception, new Regex("InvalidOperationException"));

            yield return null;
            yield return null;

            Assert.IsTrue(reel == null, "the reel ended itself, so RunReel's wait is over");
            AssertRestored(renderers, canvases);
            Assert.IsFalse(CameraBudget.CoveredNow(), "the players' views are back");
        }

        [UnityTest]
        public IEnumerator ReelThen_ReelDestroyedByAnotherScene_DoesNotLoad()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            Dictionary<Renderer, bool> renderers = RenderersNow();
            Dictionary<Behaviour, bool> canvases = CanvasesNow();
            HighlightDirector director = DirectorWithAMoment();
            played = null;
            loads = 0;
            director.PlayReel = PlayAndKeep;
            director.StartCoroutine(director.ReelThen(CountLoad));
            Assert.IsNotNull(played, "a reel plays");
            yield return null;

            Object.Destroy(played.gameObject); // as a scene load would
            yield return null;
            yield return null;

            Assert.IsTrue(director.ReelCutShort);
            Assert.AreEqual(0, loads, "the game moved on elsewhere: no golden round load");
            AssertRestored(renderers, canvases);
        }

        [UnityTest]
        public IEnumerator ReelThen_ReelEnds_Loads()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightDirector director = DirectorWithAMoment();
            played = null;
            loads = 0;
            director.PlayReel = PlayAndKeep;
            director.StartCoroutine(director.ReelThen(CountLoad));
            yield return null;

            played.End(); // as a skip would
            yield return null;
            yield return null;

            Assert.IsFalse(director.ReelCutShort);
            Assert.AreEqual(1, loads, "the golden round loads after the reel");
        }

        [UnityTest]
        public IEnumerator Play_HidesThePlayersLightsAndDecals_AndRestoresThem()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            var before = new Dictionary<Behaviour, bool>();
            foreach (PlayerSlot slot in PlayerInstantiate.Instance.Roster.Players)
            {
                foreach (Light light in slot.Player.GetComponentsInChildren<Light>(true))
                    before[light] = light.enabled;
                foreach (UnityEngine.Rendering.Universal.DecalProjector decal in slot.Player.GetComponentsInChildren<UnityEngine.Rendering.Universal.DecalProjector>(true))
                    before[decal] = decal.enabled;
            }
            Assert.IsTrue(before.ContainsValue(true), "the player has a headlight or logo on");

            HighlightReel reel = Play();
            yield return null;
            foreach (Behaviour part in before.Keys)
                Assert.IsFalse(part.enabled, part.name + " is off during the reel");

            reel.End();
            yield return null;
            foreach (KeyValuePair<Behaviour, bool> part in before)
                Assert.AreEqual(part.Value, part.Key.enabled, part.Key.name + " is back as it was");
        }

        // ---- A reel shared and heard ----

        static readonly System.Collections.Generic.List<ReelList> shared = new System.Collections.Generic.List<ReelList>();
        static ReelList playedList;

        static void Share(ReelList list) { shared.Add(list); }

        static HighlightReel PlayAndNote(ReelList list, ReelRecording recording, bool decides)
        {
            playedList = list;
            playedDecides = decides;
            sharedBeforePlay = shared.Count;
            return PlayAndKeep(list, recording, decides);
        }

        static int sharedBeforePlay;
        static bool playedDecides;
        static bool inTheRound;

        static bool InTheRound() { return inTheRound; }

        [UnityTest]
        public IEnumerator RunReel_SharesTheListItPlays_BeforePlayingIt()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightDirector director = DirectorWithAMoment();
            shared.Clear();
            HighlightSync.Reset();
            HighlightSync.Shared += Share;
            played = null;
            director.PlayReel = PlayAndNote;

            director.RunReel().MoveNext();
            HighlightSync.Reset();

            Assert.IsNotNull(played, "a reel plays");
            Assert.AreEqual(1, shared.Count, "the list was shared once");
            Assert.AreEqual(1, sharedBeforePlay, "and before the reel started");
            Assert.AreEqual(playedList, shared[0], "the list that plays");
            played.End();
        }

        static HighlightDirector ClientWithARecording()
        {
            HighlightDirector director = HighlightDirector.Instance;
            director.Recording = Recording();
            director.InMainRound = InTheRound;
            played = null;
            director.PlayReel = PlayAndNote;
            GameAuthority.Role = NetworkRole.Client;
            return director;
        }

        static ReelList StartingIn(double seconds)
        {
            ReelList list = TwoClips();
            list.StartAt = HighlightDirector.Now() + seconds;
            return list;
        }

        [UnityTest]
        public IEnumerator Client_ArrivedList_InTheMainRound_PlaysWithoutDeciding()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightDirector director = ClientWithARecording();
            inTheRound = true;

            director.OnReelArrived(StartingIn(5));

            Assert.IsNotNull(played, "the reel plays");
            Assert.AreEqual(StartingIn(5).Clips.Length, playedList.Clips.Length);
            Assert.IsFalse(playedDecides, "a client's skip vote only goes to the host");
            played.End();
            GameAuthority.Role = NetworkRole.Offline;
        }

        static bool reelAtTheResults; // whether a reel was on screen when the results' own listeners heard the state

        static void NoteTheReel() { reelAtTheResults = HighlightReel.Playing; }

        // With no golden round there's no scene load to end a client's reel: the host's results end it, before the results'
        // own listeners (ResultsMenu's wipe) hear the state. GameManager's real order: StateApplied, then OnSwapResults
        [UnityTest]
        public IEnumerator Client_ResultsWhileTheReelPlays_EndsTheReel()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightDirector director = ClientWithARecording();
            inTheRound = true;
            director.OnReelArrived(StartingIn(5));
            Assert.IsTrue(HighlightReel.Playing, "the host's reel plays here");

            reelAtTheResults = true;
            GameManager.Instance.OnSwapResults += NoteTheReel;
            GameManager.Instance.ApplyGameState(GameState.Results); // the host's state, as OnlineGame applies it
            GameManager.Instance.OnSwapResults -= NoteTheReel;

            Assert.IsFalse(reelAtTheResults, "the reel had ended before the results' listeners ran");
            Assert.IsTrue(played.Done, "it ended");
            Assert.IsFalse(HighlightReel.Playing);
            GameAuthority.Role = NetworkRole.Offline;
        }

        [UnityTest]
        public IEnumerator Client_ArrivedList_OutsideTheMainRound_IsIgnored()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightDirector director = ClientWithARecording();
            inTheRound = false;

            director.OnReelArrived(StartingIn(5));

            Assert.IsNull(played);
            GameAuthority.Role = NetworkRole.Offline;
        }

        [UnityTest]
        public IEnumerator Client_ArrivedList_AlreadyOver_PlaysNothing()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightDirector director = ClientWithARecording();
            inTheRound = true;
            ReelList list = TwoClips();

            director.OnReelArrived(StartingIn(-(list.Length + 5)));

            Assert.IsNull(played);
            GameAuthority.Role = NetworkRole.Offline;
        }

        [UnityTest]
        public IEnumerator Host_ArrivedList_IsIgnored()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightDirector director = ClientWithARecording();
            GameAuthority.Role = NetworkRole.Host;
            inTheRound = true;

            director.OnReelArrived(StartingIn(5));

            Assert.IsNull(played);
            GameAuthority.Role = NetworkRole.Offline;
        }

        [UnityTest]
        public IEnumerator Client_ArrivedList_StartingFarAhead_PlaysNothing()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightDirector director = ClientWithARecording();
            inTheRound = true;

            director.OnReelArrived(StartingIn(HighlightDirector.MAX_LEAD + 60));

            Assert.IsNull(played);
            GameAuthority.Role = NetworkRole.Offline;
        }

        [UnityTest]
        public IEnumerator Client_SecondListInTheRound_PlaysNothing_EvenAfterTheFirstIsDone()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightDirector director = ClientWithARecording();
            inTheRound = true;

            director.OnReelArrived(StartingIn(5));
            Assert.IsNotNull(played);
            played.End();
            yield return null;
            played = null;
            director.OnReelArrived(StartingIn(5));
            Assert.IsNull(played, "one reel a round");

            director.OnStateApplied(GameState.Begin); // the next round's waves
            director.OnReelArrived(StartingIn(5));
            Assert.IsNotNull(played, "a new round plays again");
            played.End();
            GameAuthority.Role = NetworkRole.Offline;
        }

        [UnityTest]
        public IEnumerator Arrive_ReachesTheClientsDirector()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightDirector director = ClientWithARecording();
            director.End(); // as a fresh launch: the tests above may have reset the seam's listeners
            director.Begin();
            inTheRound = true;

            HighlightSync.Arrive(StartingIn(5));

            Assert.IsNotNull(played, "HighlightSync.Arrive plays the reel");
            played.End();
            GameAuthority.Role = NetworkRole.Offline;
        }

        [UnityTest]
        public IEnumerator Client_TwoListsArrive_OnlyTheFirstPlays()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightDirector director = ClientWithARecording();
            inTheRound = true;

            director.OnReelArrived(StartingIn(5));
            HighlightReel first = played;
            played = null;
            director.OnReelArrived(StartingIn(5));

            Assert.IsNotNull(first);
            Assert.IsNull(played, "a reel already plays");
            first.End();
            GameAuthority.Role = NetworkRole.Offline;
        }

        static readonly Vector3 DROP_OFF = new Vector3(112f, 0.5f, 56f);

        [UnityTest]
        public IEnumerator Play_ADeliveryClip_ShowsItsDropOff_OnlyInThatClip()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            ReelList list = TwoClips();
            list.Clips[0].HasDropOff = true;
            list.Clips[0].DropOff = DROP_OFF;
            now = START_AT + 0.5;
            pressing = false;
            HighlightReel reel = HighlightReel.Play(list, Recording(), true);
            reel.Now = () => now;
            reel.Skipper.Pressed = seat => pressing;
            yield return null;

            GameObject marker = reel.DropOffMarker;
            Assert.IsNotNull(marker, "a clip has a drop-off: the reel has its marker");
            Assert.IsTrue(marker.activeInHierarchy, "shown in the delivery's clip");
            Assert.Less(Vector3.Distance(DROP_OFF, marker.transform.position), 0.01f, "on the drop-off spot");
            Assert.IsTrue(marker.transform.IsChildOf(reel.transform), "part of the reel");

            now = START_AT + 2.5; // the second clip: no delivery
            yield return null;
            Assert.IsFalse(marker.activeInHierarchy, "hidden in a clip without a delivery");

            now = START_AT + 4.1;
            yield return null;
            yield return null;
            Assert.IsTrue(reel == null, "the reel is gone");
            Assert.IsTrue(marker == null, "and the marker with it");
        }

        [UnityTest]
        public IEnumerator Play_NoClipWithADropOff_NoMarker()
        {
            yield return InTheMenu();
            yield return OnePlayer();
            HighlightReel reel = Play();
            yield return null;

            Assert.IsNull(reel.DropOffMarker);
            reel.End();
        }
    }
}
