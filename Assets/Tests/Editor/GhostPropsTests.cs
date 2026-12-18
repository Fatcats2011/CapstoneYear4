using System.Linq;
using DG.Tweening;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// Props in a ghost's hands (GhostProps): the carried order's package goes to the hands during a parcel move and back
    /// exactly as it was (position, turn, size, parent, its tweens), at its own size all the way (never shrunk), the hands
    /// on its sides and its box out of the body; nothing when nothing is carried; an order that leaves
    /// mid-move is let go, not put back on this scooter; the crown shows during the crown moves and hides on Stop and
    /// OnDisable. Also which finishing places play the last place's emotes. Edit Mode: steps are driven by hand
    /// </summary>
    public class GhostPropsTests
    {
        const float DT = 0.05f;

        readonly TestObjects objects = new TestObjects();

        [TearDown]
        public void TearDown()
        {
            foreach (Order order in Object.FindObjectsOfType<Order>(true))
                if (order.orderMeshObject != null)
                    DOTween.Kill(order.orderMeshObject.transform);
            objects.DestroyAll();
        }

        sealed class Player
        {
            public OrderHandler handler;
            public PlayerEmotes player;
            public GhostEmotes emotes;
            public Transform rack;
        }

        // A player as PlayerEmotes finds one: an OrderHandler with a ball, and the ghost's Animator over the bones the
        // rig looks for, the hands out in front of the body
        Player NewPlayer()
        {
            GameObject top = objects.NewGameObject("Player");
            GameObject control = new GameObject("Control");
            control.transform.SetParent(top.transform);
            OrderHandler handler = control.AddComponent<OrderHandler>();
            handler.ball = control.AddComponent<BallDriving>();

            GameObject model = new GameObject("Player Model");
            model.transform.SetParent(control.transform, false);
            Animator animator = model.AddComponent<Animator>();
            Transform armature = new GameObject("Armature.001").transform;
            armature.SetParent(model.transform, false);
            Transform torso = Bone("Torso", armature, new Vector3(0f, 1f, 0f));
            Bone("Head", torso, new Vector3(0f, 1f, 0f));
            Bone("Hand.Left", torso, new Vector3(-0.6f, 0.2f, 0.5f));
            Bone("Hand.Right", torso, new Vector3(0.6f, 0.2f, 0.5f));
            handler.ball.playerAnimator = animator;

            Transform rack = new GameObject("Order 1 Position").transform;
            rack.SetParent(control.transform, false);
            rack.localPosition = new Vector3(0f, 1.5f, -1.5f);
            rack.localScale = Vector3.one * 0.8f;

            PlayerEmotes player = PlayerEmotes.Attach(top);
            Assert.IsNotNull(player.Emotes, "the ghost has emotes");
            Assert.IsNotNull(player.Emotes.Rig.HandLeft, "the rig found the hands");
            return new Player { handler = handler, player = player, emotes = player.Emotes, rack = rack };
        }

        static Transform Bone(string name, Transform parent, Vector3 at)
        {
            Transform bone = new GameObject(name).transform;
            bone.SetParent(parent, false);
            bone.localPosition = at;
            return bone;
        }

        // An order the player picked up, as OrderHandler holds one: on the rack, its package floating and bobbing
        // (the tweens Order.Pickup starts)
        Order Give(Player p)
        {
            Order order = objects.Add<Order>();
            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mesh.name = "Order Mesh";
            mesh.transform.localScale = Vector3.one * 0.7f;
            mesh.transform.localRotation = Quaternion.Euler(-90f, 0f, 180f);
            order.orderMeshObject = mesh;
            order.IsActive = true;
            order.playerHolding = p.handler;
            p.handler.order1 = order;
            order.transform.parent = p.rack;
            order.SetMeshPosition(p.rack.position);
            mesh.transform.DOLocalRotate(new Vector3(0f, 90f, 0f), 2f, RotateMode.FastBeyond360)
                .SetLoops(-1, LoopType.Incremental).SetRelative().SetEase(Ease.Linear);
            mesh.transform.DOLocalMove(new Vector3(0f, 0.2f, 0f), 1f).SetLoops(-1, LoopType.Yoyo).SetRelative().SetEase(Ease.Linear);
            return order;
        }

        static GhostMove Move(string name)
        {
            return GhostMoves.All.First(m => m.Name == name);
        }

        static void Run(GhostEmotes emotes, float seconds)
        {
            for (float t = 0f; t < seconds - 1e-4f; t += DT)
                emotes.Step(DT);
        }

        static bool Playing(Transform mesh)
        {
            var tweens = DOTween.TweensByTarget(mesh);
            return tweens != null && tweens.Count == 2 && tweens.All(t => t.IsActive() && t.IsPlaying());
        }

        static bool Paused(Transform mesh)
        {
            var tweens = DOTween.TweensByTarget(mesh);
            return tweens != null && tweens.Count == 2 && tweens.All(t => t.IsActive() && !t.IsPlaying());
        }

        static Vector3 Hands(GhostEmotes emotes)
        {
            return (emotes.Rig.HandLeft.position + emotes.Rig.HandRight.position) * 0.5f;
        }

        // Where a held cube package's middle belongs for a hold point: there, or pushed out of the ghost's body capsule
        static Vector3 HeldAt(GhostEmotes emotes, Vector3 hold, Transform mesh)
        {
            emotes.Props.Body(out Vector3 bottom, out Vector3 top);
            GhostRig rig = emotes.Rig;
            return GhostProps.Clear(hold, mesh.rotation, mesh.lossyScale * 0.5f, bottom, top, GhostProps.BODY_RADIUS * rig.U,
                rig.Forward + rig.Up);
        }

        // Whether a held cube package's box stays out of the ghost's body capsule (as GhostProps measures it)
        static void AssertOutOfTheBody(GhostEmotes emotes, Transform mesh, string message)
        {
            emotes.Props.Body(out Vector3 bottom, out Vector3 top);
            Vector3 spine = GhostProps.Closest(bottom, top, mesh.position);
            Vector3 off = mesh.position - spine;
            Assert.Greater(off.magnitude, 1e-3f, message + ": off the spine");
            float reach = GhostProps.Support(mesh.rotation, mesh.lossyScale * 0.5f, off.normalized);
            Assert.GreaterOrEqual(off.magnitude + 1e-3f, GhostProps.BODY_RADIUS * emotes.Rig.U + reach, message);
        }

        // Whether neither hand sinks into a held cube package's box (the spun one's right hand is under it: only the left)
        static void AssertHandsOutside(GhostEmotes emotes, Transform mesh, bool spun, string message)
        {
            GhostRig rig = emotes.Rig;
            Vector3 half = mesh.lossyScale * 0.5f;
            float pad = GhostProps.HAND_PAD * rig.U - 1e-3f;
            Assert.IsFalse(GhostProps.Inside(rig.HandLeft.position, mesh.position, mesh.rotation, half, pad), message + ": the left hand");
            if (!spun)
                Assert.IsFalse(GhostProps.Inside(rig.HandRight.position, mesh.position, mesh.rotation, half, pad), message + ": the right hand");
        }

        [Test]
        public void ParcelMoves_AreMarked()
        {
            string[] parcels = { "Parcel Shake", "Parcel Spin", "Parcel Overhead", "Parcel Hug", "Presenting", "Parcel Clutch" };
            foreach (GhostMove move in GhostMoves.All)
            {
                bool parcel = parcels.Contains(move.Name);
                Assert.AreEqual(parcel, move.HoldsParcel, move.Name);
                bool crown = move.Name == "Crown Overhead" || move.Name == "Polish";
                Assert.AreEqual(crown, move.HoldsCrown, move.Name);
            }
            Assert.AreEqual(GhostProp.ParcelSpin, Move("Parcel Spin").Prop);
            Assert.AreEqual(GhostProp.CrownLeft, Move("Polish").Prop);
            Assert.AreEqual(.15f, Move("Crown Overhead").PropIn, 1e-6f);
            Assert.AreEqual(.85f, Move("Crown Overhead").PropOut, 1e-6f);
            Assert.AreEqual(.78f, Move("Polish").PropOut, 1e-6f);
        }

        [Test]
        public void CarriedOrder_FollowsTheHands_ThenGoesBackExactly()
        {
            Player p = NewPlayer();
            Order order = Give(p);
            Transform mesh = order.orderMeshObject.transform;
            Transform parent = mesh.parent;
            Vector3 position = mesh.localPosition, scale = mesh.localScale, size = mesh.lossyScale;
            Quaternion rotation = mesh.localRotation;
            Assert.IsTrue(Playing(mesh), "its tweens run before");

            GhostMove move = Move("Parcel Overhead");
            p.emotes.Play(move, 1f);
            for (float t = 0f; t < move.Length * 0.5f - 1e-4f; t += DT)
            {
                Run(p.emotes, DT);
                Assert.AreEqual(scale, mesh.localScale, "its size never changes, on the way either (" + t + " s)");
            }

            Assert.AreSame(mesh, p.emotes.Props.Parcel, "it holds the carried order's package");
            Assert.AreEqual(1f, p.emotes.Props.ParcelWeight, 1e-4f, "in the hands mid-move");
            Assert.Less(Vector3.Distance(HeldAt(p.emotes, Hands(p.emotes), mesh), mesh.position), 1e-3f,
                "between the hands, or pushed straight out of the body from there");
            Assert.Less((mesh.lossyScale - size).sqrMagnitude, 1e-8f, "as big in the hands as on the rack");
            Assert.AreSame(parent, mesh.parent, "its parent kept");
            Assert.IsTrue(Paused(mesh), "its tweens wait");

            Run(p.emotes, move.Length * 0.5f + 0.3f);

            Assert.IsNull(p.emotes.Playing);
            Assert.IsNull(p.emotes.Props.Parcel, "let go");
            Assert.AreSame(parent, mesh.parent);
            Assert.AreEqual(position, mesh.localPosition, "local position exactly");
            Assert.AreEqual(rotation, mesh.localRotation, "local turn exactly");
            Assert.AreEqual(scale, mesh.localScale, "local scale exactly");
            Assert.IsTrue(Playing(mesh), "its tweens go on");
        }

        /// <summary>On its way from the rack to the hands it arcs up over the head, not through the body</summary>
        [Test]
        public void CarriedOrder_ArcsOverTheHeadOnTheWay()
        {
            Player p = NewPlayer();
            Order order = Give(p);
            Transform mesh = order.orderMeshObject.transform;
            GhostRig rig = p.emotes.Rig;
            p.emotes.Play(Move("Parcel Overhead"), 1f);
            float highest = float.MinValue;
            for (float t = 0f; t < GhostProps.PARCEL_IN; t += DT)
            {
                Run(p.emotes, DT);
                highest = Mathf.Max(highest, Vector3.Dot(mesh.position - rig.Head.position, rig.Up) / rig.U);
            }
            Assert.Greater(highest, GhostProps.PARCEL_OVER - 0.3f, "over the hat part way");
        }

        [Test]
        public void ParcelSpin_SitsOverTheRightHand()
        {
            Player p = NewPlayer();
            Order order = Give(p);
            Transform mesh = order.orderMeshObject.transform;
            GhostMove move = Move("Parcel Spin");
            p.emotes.Play(move, 1f);
            Run(p.emotes, 1f);

            Vector3 hand = p.emotes.Rig.HandRight.position;
            Vector3 up = p.emotes.Rig.Up;
            Vector3 off = mesh.position - hand;
            Assert.Greater(Vector3.Dot(off, up), 0.2f, "above the hand");
            // Over the hand, or pushed out of the body from there (a push has an upward part too, so the hold point can't be
            // rebuilt from the height alone): clear of the body, and still near the hand
            AssertOutOfTheBody(p.emotes, mesh, "clear of the body");
            Assert.Less(Vector3.Distance(mesh.position, hand), 3f * p.emotes.Rig.U, "still at the right hand");
            Quaternion a = mesh.rotation;
            Run(p.emotes, DT);
            Assert.Greater(Quaternion.Angle(a, mesh.rotation), 1f, "it spins");
        }

        /// <summary>
        /// The golden package (or a swollen stolen one, the Mother Lode) clipped into the ghost's face (playtest,
        /// 2026-11-25), and held ones shrank (playtest, 2026-12-01): held, it keeps its size all through the move, its box
        /// stays out of the body, head and horns, and the hands hold its sides instead of sinking into it
        /// </summary>
        [TestCase("Parcel Shake")]
        [TestCase("Parcel Spin")]
        [TestCase("Parcel Overhead")]
        [TestCase("Parcel Hug")]
        [TestCase("Presenting")]
        [TestCase("Parcel Clutch")]
        public void BigParcel_Held_KeepsItsSize_OutOfTheHead_HandsOnItsSides(string name)
        {
            Player p = NewPlayer();
            Order order = Give(p);
            Transform mesh = order.orderMeshObject.transform;
            mesh.localScale = Vector3.one * 4f; // half 1.6 U on the rack (the rack is 0.8)
            Vector3 size = mesh.lossyScale;
            GhostMove move = Move(name);
            p.emotes.Play(move, 1f);
            for (float t = 0f; t < move.Length * 0.5f - 1e-4f; t += DT)
            {
                Run(p.emotes, DT);
                // On its way too, once it is well off the rack (it set off from where the rack had it)
                if (p.emotes.Props.ParcelWeight >= 0.5f)
                    AssertOutOfTheBody(p.emotes, mesh, "out of the body on its way (" + t + " s)");
            }

            Assert.AreEqual(1f, p.emotes.Props.ParcelWeight, 1e-4f, "in the hands mid-move");
            Assert.Less((mesh.lossyScale - size).sqrMagnitude, 1e-8f, "as big as on the rack");
            AssertOutOfTheBody(p.emotes, mesh, "out of the head capsule");
            AssertHandsOutside(p.emotes, mesh, move.Prop == GhostProp.ParcelSpin, "hands on its sides");

            Run(p.emotes, move.Length * 0.5f + 0.3f);
            Assert.AreEqual(Vector3.one * 4f, mesh.localScale, "its size after");
        }

        /// <summary>Its order swells it while it is in the hands (a steal replayed late online): it shows, and stays after</summary>
        [Test]
        public void SizeChangedWhileHeld_ShowsAndStays()
        {
            Player p = NewPlayer();
            Order order = Give(p);
            Transform mesh = order.orderMeshObject.transform;
            GhostMove move = Move("Parcel Hug");
            p.emotes.Play(move, 1f);
            Run(p.emotes, move.Length * 0.4f);
            mesh.localScale = Vector3.one * 1.12f;
            Run(p.emotes, DT);
            Assert.AreEqual(Vector3.one * 1.12f, mesh.localScale, "shown at once");
            AssertOutOfTheBody(p.emotes, mesh, "out of the body at its new size");
            Run(p.emotes, move.Length);
            Assert.IsNull(p.emotes.Props.Parcel);
            Assert.AreEqual(Vector3.one * 1.12f, mesh.localScale, "kept after");
        }

        /// <summary>The hands go out to the sides of a box wider than they are apart, stay round a small one, and go with a box pushed out of the body</summary>
        [Test]
        public void Grip_HandsGoOutToABigBoxsSides_StayRoundASmallOne()
        {
            Vector3 left = new Vector3(-0.5f, 2f, 0f), right = new Vector3(0.5f, 2f, 0f);
            Vector3 gripLeft, gripRight;

            // Big: 1.2 half wide, the hands 0.5 out: both out to 1.2 + 0.3
            GhostProps.Grip(new Vector3(0f, 2f, 0f), Vector3.zero, Quaternion.identity, new Vector3(1.2f, 0.5f, 0.5f), left, right,
                0.3f, Vector3.right, false, out gripLeft, out gripRight);
            Assert.Less(Vector3.Distance(new Vector3(-1.5f, 2f, 0f), gripLeft), 1e-4f, "the left out to its face");
            Assert.Less(Vector3.Distance(new Vector3(1.5f, 2f, 0f), gripRight), 1e-4f, "the right out to its face");

            // Small: already outside: they stay
            GhostProps.Grip(new Vector3(0f, 2f, 0f), Vector3.zero, Quaternion.identity, Vector3.one * 0.1f, left, right, 0.3f,
                Vector3.right, false, out gripLeft, out gripRight);
            Assert.AreEqual(left, gripLeft);
            Assert.AreEqual(right, gripRight);

            // Pushed up out of the body by 1: the hands go with it
            GhostProps.Grip(new Vector3(0f, 3f, 0f), Vector3.up, Quaternion.identity, Vector3.one * 0.1f, left, right, 0.3f,
                Vector3.right, false, out gripLeft, out gripRight);
            Assert.AreEqual(left + Vector3.up, gripLeft);
            Assert.AreEqual(right + Vector3.up, gripRight);

            // Spun over the right hand: the right stays under it, the left is moved out only when it is inside
            Vector3 under = new Vector3(0.5f, 2.6f, 0f);
            GhostProps.Grip(new Vector3(0.5f, 3f, 0f), Vector3.zero, Quaternion.identity, new Vector3(1.2f, 0.5f, 0.5f),
                new Vector3(-0.5f, 2.6f, 0f), under, 0.3f, Vector3.right, true, out gripLeft, out gripRight);
            Assert.AreEqual(under, gripRight, "the hand under it");
            Assert.Less(Vector3.Distance(new Vector3(0.5f - 1.5f, 2.6f, 0f), gripLeft), 1e-4f, "the other out of it");
            GhostProps.Grip(new Vector3(0.5f, 3f, 0f), Vector3.zero, Quaternion.identity, new Vector3(1.2f, 0.5f, 0.5f),
                left, right, 0.3f, Vector3.right, true, out gripLeft, out _);
            Assert.AreEqual(left, gripLeft, "under the box, clear of it: left alone");
        }

        /// <summary>Order hides its direction arrow while the package is in a ghost's hands (it bobbed into it)</summary>
        [Test]
        public void InHands_WhileAParcelMoveHoldsIt_NotAfter()
        {
            Player p = NewPlayer();
            Order order = Give(p);
            Transform mesh = order.orderMeshObject.transform;
            Assert.IsFalse(GhostProps.InHands(mesh), "on the rack");
            GhostMove move = Move("Parcel Hug");
            p.emotes.Play(move, 1f);
            Run(p.emotes, DT);
            Assert.IsTrue(GhostProps.InHands(mesh), "on its way to the hands");
            Run(p.emotes, move.Length + 0.3f);
            Assert.IsFalse(GhostProps.InHands(mesh), "back on the rack");

            p.emotes.Play(move, 1f);
            Run(p.emotes, move.Length * 0.5f);
            Assert.IsTrue(GhostProps.InHands(mesh));
            p.emotes.Props.Stop();
            Assert.IsFalse(GhostProps.InHands(mesh), "Stop puts it back");
        }

        /// <summary>The hands moved onto a parcel's sides go back exactly as the move ends (the rig built on their base)</summary>
        [Test]
        public void HandsMovedToABigParcel_GoBackExactly()
        {
            Player p = NewPlayer();
            Order order = Give(p);
            Transform mesh = order.orderMeshObject.transform;
            mesh.localScale = Vector3.one * 4f;
            GhostRig rig = p.emotes.Rig;
            Vector3 left = rig.HandLeft.localPosition, right = rig.HandRight.localPosition;
            GhostMove move = Move("Parcel Hug");
            p.emotes.Play(move, 1f);
            Run(p.emotes, move.Length * 0.5f);
            Assert.Greater(Vector3.Distance(rig.HandLeft.localPosition, left), 0.1f, "moved out to its side mid-move");
            Run(p.emotes, move.Length * 0.5f + 0.3f);
            Assert.Less(Vector3.Distance(left, rig.HandLeft.localPosition), 1e-5f, "the left back");
            Assert.Less(Vector3.Distance(right, rig.HandRight.localPosition), 1e-5f, "the right back");

            p.emotes.Play(move, 1f);
            Run(p.emotes, move.Length * 0.5f);
            p.emotes.Stop();
            Assert.Less(Vector3.Distance(left, rig.HandLeft.localPosition), 1e-5f, "Stop puts the left back");
            Assert.Less(Vector3.Distance(right, rig.HandRight.localPosition), 1e-5f, "and the right");
        }

        [Test]
        public void Clear_PushesABoxStraightOutOfTheCapsule_LeavesOneClearAlone()
        {
            Vector3 bottom = Vector3.zero, top = Vector3.up * 3f;
            Vector3 extents = Vector3.one * 0.5f;
            Vector3 inside = new Vector3(0f, 1.5f, 0.6f);
            Vector3 pushed = GhostProps.Clear(inside, Quaternion.identity, extents, bottom, top, 1f, Vector3.forward);
            Assert.Less(Vector3.Distance(new Vector3(0f, 1.5f, 1.5f), pushed), 1e-4f, "out along forward, radius + half");

            Vector3 above = new Vector3(0f, 3.4f, 0f);
            Assert.Less(Vector3.Distance(new Vector3(0f, 4.5f, 0f),
                GhostProps.Clear(above, Quaternion.identity, extents, bottom, top, 1f, Vector3.forward)), 1e-4f, "over the top: up");

            Vector3 onSpine = GhostProps.Clear(new Vector3(0f, 1f, 0f), Quaternion.identity, extents, bottom, top, 1f, Vector3.forward);
            Assert.Less(Vector3.Distance(new Vector3(0f, 1f, 1.5f), onSpine), 1e-4f, "on the spine: the fallback way");

            Vector3 clear = new Vector3(0f, 1f, 2f);
            Assert.AreEqual(clear, GhostProps.Clear(clear, Quaternion.identity, extents, bottom, top, 1f, Vector3.forward));
        }

        [Test]
        public void InterruptedByAnotherParcelMove_KeepsHoldingIt_StopPutsItBack()
        {
            Player p = NewPlayer();
            Order order = Give(p);
            Transform mesh = order.orderMeshObject.transform;
            Vector3 position = mesh.localPosition;
            Vector3 scale = mesh.localScale;
            Quaternion rotation = mesh.localRotation;

            p.emotes.Play(Move("Parcel Hug"), 1f);
            Run(p.emotes, 0.5f);
            p.emotes.Play(Move("Parcel Shake"), 1f);
            Run(p.emotes, DT);
            Assert.AreSame(mesh, p.emotes.Props.Parcel);
            Assert.Greater(p.emotes.Props.ParcelWeight, 0.9f, "no trip back to the rack between them");

            p.emotes.Stop();
            Assert.IsNull(p.emotes.Props.Parcel);
            Assert.AreEqual(position, mesh.localPosition);
            Assert.AreEqual(rotation, mesh.localRotation);
            Assert.AreEqual(scale, mesh.localScale, "its size back");
            Assert.IsTrue(Playing(mesh));
        }

        [Test]
        public void InterruptedByAMoveWithoutIt_GoesBackSoon()
        {
            Player p = NewPlayer();
            Order order = Give(p);
            Transform mesh = order.orderMeshObject.transform;
            Vector3 position = mesh.localPosition;
            Vector3 scale = mesh.localScale;

            p.emotes.Play(Move("Parcel Clutch"), 1f);
            Run(p.emotes, 1f);
            p.emotes.Play(Move("Fist Pump"), 1f);
            Run(p.emotes, GhostProps.PARCEL_CUT + 2 * DT);
            Assert.IsNull(p.emotes.Props.Parcel);
            Assert.AreEqual(position, mesh.localPosition);
            Assert.AreEqual(scale, mesh.localScale, "its size back");
            Assert.IsTrue(Playing(mesh));
        }

        [Test]
        public void OnDisable_PutsItBack()
        {
            Player p = NewPlayer();
            Order order = Give(p);
            Transform mesh = order.orderMeshObject.transform;
            Vector3 position = mesh.localPosition;
            Vector3 scale = mesh.localScale;
            Quaternion rotation = mesh.localRotation;

            p.emotes.Play(Move("Presenting"), 1f);
            Run(p.emotes, 1f);
            Reflect.Invoke(p.emotes, "OnDisable");
            Assert.AreEqual(position, mesh.localPosition);
            Assert.AreEqual(rotation, mesh.localRotation);
            Assert.AreEqual(scale, mesh.localScale, "its size back");
            Assert.IsTrue(Playing(mesh));
        }

        [Test]
        public void NothingCarried_PlaysWithoutAProp()
        {
            Player p = NewPlayer();
            GhostMove move = Move("Parcel Overhead");
            p.emotes.Play(move, 1f);
            Assert.DoesNotThrow(() => Run(p.emotes, move.Length + 0.3f));
            Assert.IsNull(p.emotes.Props.Parcel);

            // An order it doesn't hold any more (another's now) isn't taken either
            Order order = Give(p);
            order.playerHolding = null;
            p.emotes.Play(move, 1f);
            Run(p.emotes, 0.5f);
            Assert.IsNull(p.emotes.Props.Parcel);
        }

        [Test]
        public void OrderLeavesMidMove_LetGo_NotPutBackOnThisScooter()
        {
            Player thief = NewPlayer();
            Player p = NewPlayer();
            Order order = Give(p);
            Transform mesh = order.orderMeshObject.transform;
            Vector3 position = mesh.localPosition;
            Vector3 scale = mesh.localScale;

            GhostMove move = Move("Parcel Overhead");
            p.emotes.Play(move, 1f);
            Run(p.emotes, 1f);

            // Stolen: off this scooter and onto the thief's (as the steal and the pickup do it)
            p.handler.order1 = null;
            order.playerHolding = thief.handler;
            thief.handler.order1 = order;
            thief.handler.transform.position = new Vector3(40f, 0f, 0f);
            order.transform.parent = thief.rack;
            order.SetMeshPosition(thief.rack.position);

            Assert.DoesNotThrow(() => Run(p.emotes, move.Length));
            Assert.IsNull(p.emotes.Props.Parcel, "let go at once");
            Assert.AreEqual(position, mesh.localPosition, "where the thief's rack put it");
            Assert.AreEqual(scale, mesh.localScale, "its size back");
            Assert.Greater(Vector3.Distance(mesh.position, p.handler.transform.position), 30f, "not back on this scooter");
            Assert.IsTrue(Playing(mesh), "the tweens it paused go on");
        }

        [Test]
        public void OrderDroppedOrDestroyedMidMove_DoesNotThrow()
        {
            Player p = NewPlayer();
            Order order = Give(p);
            Transform mesh = order.orderMeshObject.transform;
            GhostMove move = Move("Parcel Shake");
            p.emotes.Play(move, 1f);
            Run(p.emotes, 0.6f);

            // Dropped: off the scooter, flying away on its own
            p.handler.order1 = null;
            order.playerHolding = null;
            order.transform.SetParent(null, true);
            order.transform.position = new Vector3(0f, 0f, 60f);
            Run(p.emotes, DT);
            Assert.IsNull(p.emotes.Props.Parcel);
            Assert.Greater(Vector3.Distance(mesh.position, p.handler.transform.position), 50f, "it went with its order");

            // And one destroyed while held
            Order second = Give(p);
            p.emotes.Play(move, 1f);
            Run(p.emotes, 0.6f);
            DOTween.Kill(second.orderMeshObject.transform);
            Object.DestroyImmediate(second.orderMeshObject);
            Assert.DoesNotThrow(() => Run(p.emotes, DT));
            Assert.IsNull(p.emotes.Props.Parcel);
            Assert.DoesNotThrow(() => p.emotes.Stop());
        }

        [TestCase("Crown Overhead")]
        [TestCase("Polish")]
        public void Crown_ShowsDuringTheMove_HiddenAfter(string name)
        {
            Player p = NewPlayer();
            GhostMove move = Move(name);
            GhostProps props = p.emotes.Props;
            Assert.IsNull(props.Crown, "made only when needed");

            p.emotes.Play(move, 1f);
            Run(p.emotes, move.Length * 0.5f);
            Assert.IsTrue(props.CrownShown, "in hand mid-move");
            Assert.AreSame(p.emotes.transform, props.Crown.transform.parent, "under the ghost");
            Vector3 hold = move.Prop == GhostProp.CrownLeft ? p.emotes.Rig.HandLeft.position : Hands(p.emotes);
            Assert.Less(Vector3.Distance(props.Crown.transform.position, hold), p.emotes.Rig.U, "at the hands");
            Assert.AreEqual(GhostProps.CROWN_WIDE * GhostProps.CROWN_HELD * p.emotes.Rig.U,
                props.Crown.transform.lossyScale.x * 2f * ModeVisuals.CROWN_RADIUS, 0.05f,
                "its width: bigger in the hands");

            Run(p.emotes, move.Length * 0.5f + 0.2f);
            Assert.IsFalse(props.CrownShown, "hidden at the end");
            Assert.IsNotNull(props.Crown.GetComponent<MeshFilter>().sharedMesh, "the model, not a flat picture");
            Assert.IsEmpty(props.Crown.GetComponentsInChildren<Collider>(true), "nothing to bump into");
            MeshRenderer pooled = props.Crown;

            // Again: the same crown; Stop hides it
            p.emotes.Play(move, 1f);
            Run(p.emotes, move.Length * 0.5f);
            Assert.AreSame(pooled, props.Crown, "kept for next time");
            Assert.IsTrue(props.CrownShown);
            p.emotes.Stop();
            Assert.IsFalse(props.CrownShown, "Stop hides it");

            // And OnDisable
            p.emotes.Play(move, 1f);
            Run(p.emotes, move.Length * 0.5f);
            Assert.IsTrue(props.CrownShown);
            Reflect.Invoke(p.emotes, "OnDisable");
            Assert.IsFalse(props.CrownShown, "OnDisable hides it");

            // An interrupt by another move hides it too
            p.emotes.Play(move, 1f);
            Run(p.emotes, move.Length * 0.5f);
            p.emotes.Play(Move("Fist Pump"), 1f);
            Assert.IsFalse(props.CrownShown, "interrupted");

            // It goes with the ghost
            props.Destroy();
            Assert.IsTrue(pooled == null, "destroyed with the ghost");
        }

        [Test]
        public void NotACrownMove_NoCrownMade()
        {
            Player p = NewPlayer();
            p.emotes.Play(Move("Parcel Overhead"), 1f);
            Run(p.emotes, 1f);
            Assert.IsNull(p.emotes.Props.Crown);
        }

        [Test]
        public void Began_FiresForEachMoveThatStarts_NotForARefusedOne()
        {
            Player p = NewPlayer();
            var began = new System.Collections.Generic.List<GhostMove>();
            System.Action<GhostEmotes, GhostMove> hear = (e, m) => { Assert.AreSame(p.emotes, e); began.Add(m); };
            GhostEmotes.Began += hear;
            try
            {
                Assert.IsTrue(p.emotes.Play(GhostAction.Bored));
                Assert.IsFalse(p.emotes.Play(GhostAction.Bored), "cooling down");
                Assert.AreEqual(1, began.Count);
                Assert.AreEqual(GhostAction.Bored, began[0].Action);
                Assert.AreSame(p.emotes.Playing, began[0], "the version that plays");
            }
            finally
            {
                GhostEmotes.Began -= hear;
            }
        }

        [Test]
        public void GoldenPickup_TurnedAway_TreasureHoldPlaysOnceItCan()
        {
            Player p = NewPlayer();
            PlayerEmotes.MatchOn = () => true;
            try
            {
                // The thief's Cackle plays as the golden order comes over
                Assert.IsTrue(p.emotes.Play(GhostAction.Cackle));
                Order order = Give(p);
                order.value = Constants.OrderValue.Golden;
                p.player.Tick(DT);
                Assert.AreEqual(GhostAction.TreasureHold, p.player.Asked, "asked for as it's picked up");
                Assert.AreEqual(GhostAction.Cackle, p.emotes.Playing.Action, "turned away meanwhile");

                // Once the Cackle is over, it plays (not GOLDEN_EVERY later)
                for (int i = 0; i < 80 && p.emotes.Playing != null && p.emotes.Playing.Action == GhostAction.Cackle; i++)
                {
                    p.emotes.Step(DT);
                    p.player.Tick(DT);
                }
                Assert.IsNotNull(p.emotes.Playing);
                Assert.AreEqual(GhostAction.TreasureHold, p.emotes.Playing.Action);
                int asked = p.player.AskedFor(GhostAction.TreasureHold);
                p.emotes.Step(DT);
                p.player.Tick(DT);
                Assert.AreEqual(asked, p.player.AskedFor(GhostAction.TreasureHold), "no more asks once it played");
            }
            finally
            {
                PlayerEmotes.MatchOn = null;
            }
        }

        // ---- The results: which places play the last place's emotes

        [TestCase(2, new[] { PodiumMood.Winner, PodiumMood.Last })]
        [TestCase(3, new[] { PodiumMood.Winner, PodiumMood.Runner, PodiumMood.Last })]
        [TestCase(4, new[] { PodiumMood.Winner, PodiumMood.Runner, PodiumMood.Runner, PodiumMood.Last })]
        public void PodiumEmoteMood_LastFinishingPlaceIsLast(int players, PodiumMood[] moods)
        {
            for (int place = 0; place < players; place++)
                Assert.AreEqual(moods[place], PlayerEmoteRules.PodiumEmoteMood(place, players), "place " + place + " of " + players);
            Assert.AreEqual(PodiumMood.Winner, PlayerEmoteRules.PodiumEmoteMood(0, 1), "alone: the winner");
        }

        [Test]
        public void PodiumEmotes_LastOfTwoAndThree_Emote_ActsUnchanged()
        {
            Player p = NewPlayer();
            Assert.IsNotNull(PodiumEmotes.For(1, 2, p.emotes), "2nd of 2");
            Assert.IsNotNull(PodiumEmotes.For(2, 3, p.emotes), "3rd of 3");
            Assert.IsNull(PodiumEmotes.For(1, 3, p.emotes), "2nd of 3 is a runner");
            Assert.AreEqual(PodiumMood.Runner, PodiumActs.MoodOf(1, 2), "the acts keep their moods");

            Transform model = objects.NewGameObject("Podium Model").transform;
            PodiumPerformer performer = PodiumPerformer.On(model, p.emotes.GetComponent<Animator>(), 1, 2, null, new System.Random(7));
            Assert.IsNotNull(performer.Emoting, "the last of two emotes on the podium");
            performer.Stop();
        }
    }
}
