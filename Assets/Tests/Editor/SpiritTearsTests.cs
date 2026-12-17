using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    /// <summary>
    /// The tear in a wall a ghost boosts through: the boosting player's own cameras skip it and nobody else's do, it's in
    /// the ghost's colour, it closes by itself, and a scene change that takes its sheets doesn't stop the next one
    /// </summary>
    public class SpiritTearsTests
    {
        readonly TestObjects objects = new TestObjects();
        Material skin;

        [TearDown]
        public void TearDown()
        {
            foreach (MeshRenderer sheet in Sheets())
                Object.DestroyImmediate(sheet.gameObject);
            objects.DestroyAll();
            if (skin != null)
                Object.DestroyImmediate(skin);
        }

        static MeshRenderer[] Sheets()
        {
            return Object.FindObjectsOfType<MeshRenderer>(true).Where(r => r.name == "Spirit Tear").ToArray();
        }

        static MeshRenderer[] Showing() { return Sheets().Where(r => r.gameObject.activeSelf && r.enabled).ToArray(); }

        SpiritTears NewTears(out Camera main, out Camera phase, bool withView = true)
        {
            GameObject player = objects.NewGameObject("Player 1");
            main = objects.Add<Camera>();
            phase = objects.Add<Camera>();
            if (withView)
            {
                PlayerCameraResizer view = player.AddComponent<PlayerCameraResizer>();
                view.referenceCam = main;
                view.phaseCamera = phase;
            }
            GameObject avatar = new GameObject("Avatar");
            avatar.transform.SetParent(player.transform);
            Transform at = avatar.transform;
            foreach (string part in ScooterLook.GHOST.Split('/'))
            {
                Transform child = new GameObject(part).transform;
                child.SetParent(at);
                at = child;
            }
            skin = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            skin.SetColor("_BaseColor", new Color(0f, 0.8f, 0f));
            at.gameObject.AddComponent<MeshRenderer>().sharedMaterial = skin;

            BallDriving driving = avatar.transform.Find("Control").gameObject.AddComponent<BallDriving>();
            SpiritTears.AttachTo(driving);
            SpiritTears.AttachTo(driving);
            SpiritTears[] all = driving.GetComponents<SpiritTears>();
            Assert.AreEqual(1, all.Length, "once each");
            all[0].OnEnable();
            return all[0];
        }

        WallHit Hit(bool leaving = false)
        {
            BoxCollider wall = objects.Add<BoxCollider>();
            wall.transform.position = new Vector3(0f, 5.5f, 5f);
            wall.size = new Vector3(8f, 11f, 10f);
            Physics.SyncTransforms();
            return new WallHit { point = new Vector3(0f, 1f, 0f), normal = Vector3.back, up = Vector3.up, leaving = leaving, wall = wall };
        }

        [Test]
        public void OnlyTheBoostingPlayersCamerasSkipIt()
        {
            SpiritTears tears = NewTears(out Camera main, out Camera phase);
            Camera rival = objects.Add<Camera>();
            tears.Show(Hit());
            Assert.AreEqual(1, Showing().Length);

            foreach (Camera own in new[] { main, phase })
            {
                tears.HideFromOwner(default, own);
                Assert.AreEqual(0, Showing().Length, "not for the player boosting");
                tears.ShowAgain(default, own);
                Assert.AreEqual(1, Showing().Length, "back for the next camera");
            }
            tears.HideFromOwner(default, rival);
            Assert.AreEqual(1, Showing().Length, "a rival sees it");
            tears.OnDisable();
        }

        [Test]
        public void ABotsTear_EveryoneSees()
        {
            SpiritTears tears = NewTears(out Camera main, out Camera _, false);
            tears.Show(Hit());
            tears.HideFromOwner(default, main);
            Assert.AreEqual(1, Showing().Length);
            tears.OnDisable();
        }

        [Test]
        public void InTheGhostsColour_BiggerComingOut_AndGoneAfter()
        {
            SpiritTears tears = NewTears(out Camera _, out Camera _);
            tears.Show(Hit());
            MeshRenderer going = Showing().Single();
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            going.GetPropertyBlock(block);
            Assert.Greater(block.GetColor("_Inner").g, 0.5f);
            Assert.Less(block.GetColor("_Inner").r, 0.1f);
            Assert.AreEqual("DoA/Spirit Tear", going.sharedMaterial.shader.name);
            Assert.AreEqual(1f - BallDriving.SCOOTER_BELOW_BALL, block.GetFloat("_GroundY"), 0.001f);

            tears.Show(Hit(true));
            Assert.AreEqual(2, Showing().Length);
            Assert.Greater(Showing().Max(r => r.transform.localScale.x), going.transform.localScale.x);

            tears.Step(SpiritTears.LIFE + 0.01f);
            Assert.AreEqual(0, Showing().Length);
            tears.OnDisable();
        }

        [Test]
        public void SheetsLostWithAScene_AreMadeAgain()
        {
            SpiritTears tears = NewTears(out Camera _, out Camera _);
            foreach (MeshRenderer sheet in Sheets())
                Object.DestroyImmediate(sheet.gameObject);
            tears.Step(0.1f);
            for (int i = 0; i < SpiritTears.POOL + 1; i++)
                tears.Show(Hit());
            Assert.AreEqual(SpiritTears.POOL, Showing().Length, "and never more than the pool");
            tears.OnDisable();
        }

        [Test]
        public void Opens_Holds_Closes()
        {
            Assert.AreEqual(0f, SpiritTears.Open(0f));
            Assert.AreEqual(1f, SpiritTears.Open(SpiritTears.OPENS), 0.001f);
            Assert.AreEqual(1f, SpiritTears.Open(SpiritTears.CLOSES), 0.001f);
            Assert.Less(SpiritTears.Open(0.8f), 0.7f);
            Assert.AreEqual(0f, SpiritTears.Open(SpiritTears.LIFE), 0.001f);
        }
    }
}
