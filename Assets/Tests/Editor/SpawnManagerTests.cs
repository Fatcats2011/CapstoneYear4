using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DoA.Tests
{
    public class SpawnManagerTests
    {
        readonly TestObjects objects = new TestObjects();

        [TearDown]
        public void TearDown()
        {
            GameAuthority.Role = NetworkRole.Offline;
            objects.DestroyAll();
        }

        GameObject Point(string name, float x)
        {
            GameObject point = objects.NewGameObject(name);
            point.transform.position = new Vector3(x, 0f, 0f);
            return point;
        }

        /// <summary>
        /// A player on this machine (their PlayerInput needs no controller or camera here): a ball and a scooter under
        /// their object. Returns the ball
        /// </summary>
        Rigidbody AddLocalPlayer(PlayerRoster roster, string name)
        {
            PlayerInput input = objects.NewGameObject(name).AddComponent<PlayerInput>();
            Rigidbody ball = AddScooter(input.gameObject);
            roster.JoinLocal(input);
            return ball;
        }

        /// <summary>
        /// Another machine's player (online): a ball and a scooter under one top object. Returns the ball
        /// </summary>
        Rigidbody AddOnlinePlayer(PlayerRoster roster, string name)
        {
            GameObject player = objects.NewGameObject(name);
            Rigidbody ball = AddScooter(player);
            roster.JoinRemote(player, 1);
            return ball;
        }

        static Rigidbody AddScooter(GameObject player)
        {
            GameObject ball = new GameObject("Ball");
            ball.transform.SetParent(player.transform);
            GameObject scooter = new GameObject("Scooter");
            scooter.transform.SetParent(player.transform);
            scooter.AddComponent<BallDriving>();
            return ball.AddComponent<Rigidbody>();
        }

        /// <summary>
        /// A spawn manager with two seats' start points, at the start of their tutorial lanes
        /// </summary>
        SpawnManager StartingSpawns(PlayerInstantiate instantiate, out GameObject[] tutorial)
        {
            SpawnManager spawns = objects.Add<SpawnManager>();
            tutorial = new[] { Point("Tutorial 1", 1), Point("Tutorial 2", 2) };
            spawns.gameSpawnPositions = tutorial;
            spawns.playerInstantiate = instantiate;
            return spawns;
        }

        [Test]
        public void PlacePlayersAtStart_LocalMatch_PlayersStartAtTheTutorial()
        {
            PlayerInstantiate instantiate = objects.Add<PlayerInstantiate>();
            SpawnManager spawns = StartingSpawns(instantiate, out GameObject[] tutorial);
            Rigidbody first = AddLocalPlayer(instantiate.Roster, "P1");
            Rigidbody second = AddLocalPlayer(instantiate.Roster, "P2");

            spawns.PlacePlayersAtStart();

            Assert.AreEqual(tutorial[0].transform.position, first.transform.position);
            Assert.AreEqual(tutorial[1].transform.position, second.transform.position);
        }

        [TestCase(NetworkRole.Host)]
        [TestCase(NetworkRole.Client)]
        public void PlacePlayersAtStart_OnlineToo_PlayersStartAtTheTutorial(NetworkRole role)
        {
            GameAuthority.Role = role;
            PlayerInstantiate instantiate = objects.Add<PlayerInstantiate>();
            SpawnManager spawns = StartingSpawns(instantiate, out GameObject[] tutorial);
            Rigidbody first = AddLocalPlayer(instantiate.Roster, "P1");
            Rigidbody second = AddLocalPlayer(instantiate.Roster, "P2");

            spawns.PlacePlayersAtStart();

            Assert.AreEqual(tutorial[0].transform.position, first.transform.position, "the start of seat 1's lane");
            Assert.AreEqual(tutorial[1].transform.position, second.transform.position, "the start of seat 2's lane");
        }

        [Test]
        public void SpawnPoint_SlotWithoutAGoldenPoint_UsesItsNormalSpawnPoint()
        {
            GameObject[] golden = { Point("Golden 1", 1), Point("Golden 2", 2), Point("Golden 3", 3) };
            GameObject[] normal = { Point("Spawn 1", 11), Point("Spawn 2", 12), Point("Spawn 3", 13), Point("Spawn 4", 14) };

            Assert.AreSame(golden[2], SpawnManager.SpawnPoint(2, golden, normal));
            Assert.AreSame(normal[3], SpawnManager.SpawnPoint(3, golden, normal));
        }

        [Test]
        public void SpawnPoint_NoPointAnywhere_IsNull()
        {
            Assert.IsNull(SpawnManager.SpawnPoint(3, new GameObject[3], null));
        }

        [Test]
        public void SpawnPlayersFinalPackage_FourPlayersThreeGoldenPoints_EveryoneStartsOnASpawnPoint()
        {
            SpawnManager spawns = objects.Add<SpawnManager>();
            PlayerInstantiate instantiate = objects.Add<PlayerInstantiate>();
            GameObject[] golden = { Point("Golden 1", 1), Point("Golden 2", 2), Point("Golden 3", 3) };
            GameObject[] normal = { Point("Spawn 1", 11), Point("Spawn 2", 12), Point("Spawn 3", 13), Point("Spawn 4", 14) };
            spawns.goldenPackageSpawnPositions = golden;
            spawns.gameSpawnPositions = normal;
            spawns.playerInstantiate = instantiate;
            Rigidbody[] balls = new Rigidbody[Constants.MAX_PLAYERS];
            for (int i = 0; i < balls.Length; i++)
                balls[i] = AddLocalPlayer(instantiate.Roster, "P" + (i + 1));

            spawns.SpawnPlayersFinalPackage();

            Assert.AreEqual(golden[0].transform.position, balls[0].transform.position);
            Assert.AreEqual(golden[2].transform.position, balls[2].transform.position);
            Assert.AreEqual(normal[3].transform.position, balls[3].transform.position);
        }

        [Test]
        public void SpawnPlayersFinalPackage_AnotherMachinesPlayer_IsLeftWhereItsOwnerPutsIt()
        {
            SpawnManager spawns = objects.Add<SpawnManager>();
            PlayerInstantiate instantiate = objects.Add<PlayerInstantiate>();
            GameObject[] golden = { Point("Golden 1", 1), Point("Golden 2", 2), Point("Golden 3", 3) };
            spawns.goldenPackageSpawnPositions = golden;
            spawns.gameSpawnPositions = new GameObject[0];
            spawns.playerInstantiate = instantiate;
            Rigidbody mine = AddLocalPlayer(instantiate.Roster, "P1");
            Rigidbody theirs = AddOnlinePlayer(instantiate.Roster, "P2");
            theirs.transform.position = new Vector3(50f, 5f, 50f); // where its own machine has it

            spawns.SpawnPlayersFinalPackage();

            Assert.AreEqual(golden[0].transform.position, mine.transform.position, "this machine's player");
            Assert.AreEqual(new Vector3(50f, 5f, 50f), theirs.transform.position, "its own machine places it");
        }

        // The main map's lanes and their nearest city points (Design Scene(Main)): every lane's nearest is the same point
        static readonly Vector3?[] MAP_LANES =
        {
            new Vector3(16.6f, 2f, -417.1f), new Vector3(28.6f, 2f, -417.1f), new Vector3(41.1f, 2f, -417.1f), new Vector3(53.2f, 2f, -417.1f)
        };
        static readonly Vector3[] MAP_POINTS =
        {
            new Vector3(-24.4f, 3f, -61.1f), new Vector3(100.5f, 3f, -59.1f), new Vector3(48.9f, 3f, -51.3f),
            new Vector3(72f, 3f, -52.3f), new Vector3(35.8f, 3f, -49.9f), new Vector3(7.1f, 3f, -49.9f)
        };

        // Playtest, 2026-12-11: online every player started on the same city point ("on my friend's head")
        [Test]
        public void CityStarts_EverySeatGetsItsOwnPoint()
        {
            int[] starts = SpawnManager.CityStarts(MAP_LANES, MAP_POINTS, SpawnManager.START_APART);

            CollectionAssert.AllItemsAreUnique(starts);
            CollectionAssert.DoesNotContain(starts, -1);
            Assert.AreEqual(0, starts[0], "seat 1 takes the point nearest its lane");
        }

        [Test]
        public void CityStarts_PointsAreApart()
        {
            int[] starts = SpawnManager.CityStarts(MAP_LANES, MAP_POINTS, SpawnManager.START_APART);

            for (int a = 0; a < starts.Length; a++)
                for (int b = a + 1; b < starts.Length; b++)
                    Assert.GreaterOrEqual(Vector3.Distance(MAP_POINTS[starts[a]], MAP_POINTS[starts[b]]), SpawnManager.START_APART,
                        "seats " + (a + 1) + " and " + (b + 1));
        }

        [Test]
        public void CityStarts_TheSameWhoeverIsSeated()
        {
            // Every machine works it out over all four seats: one machine's seats 2 and 4, another's seat 1, agree
            int[] first = SpawnManager.CityStarts(MAP_LANES, MAP_POINTS, SpawnManager.START_APART);
            int[] again = SpawnManager.CityStarts(MAP_LANES, MAP_POINTS, SpawnManager.START_APART);

            CollectionAssert.AreEqual(first, again);
        }

        [Test]
        public void CityStarts_TooCloseEverywhere_StillDistinctPoints()
        {
            Vector3?[] lanes = { Vector3.zero, Vector3.zero, Vector3.zero };
            Vector3[] points = { new Vector3(1f, 0f, 0f), new Vector3(2f, 0f, 0f), new Vector3(3f, 0f, 0f) };

            int[] starts = SpawnManager.CityStarts(lanes, points, 10f);

            CollectionAssert.AreEquivalent(new[] { 0, 1, 2 }, starts, "none far enough apart: the nearest free one each");
        }

        [Test]
        public void CityStarts_SkipsACloseOneForOneApart()
        {
            Vector3?[] lanes = { Vector3.zero, Vector3.zero };
            Vector3[] points = { new Vector3(1f, 0f, 0f), new Vector3(2f, 0f, 0f), new Vector3(30f, 0f, 0f) };

            int[] starts = SpawnManager.CityStarts(lanes, points, 10f);

            CollectionAssert.AreEqual(new[] { 0, 2 }, starts, "the second seat passes the point touching the first's");
        }

        [Test]
        public void CityStarts_MorePlayersThanPoints_LastHasNone()
        {
            Vector3?[] lanes = { Vector3.zero, Vector3.zero, null };
            Vector3[] points = { new Vector3(1f, 0f, 0f) };

            int[] starts = SpawnManager.CityStarts(lanes, points, 10f);

            CollectionAssert.AreEqual(new[] { 0, -1, -1 }, starts);
        }

        [Test]
        public void CityStarts_ASeatWithNoLane_StillGetsItsOwnPoint()
        {
            Vector3?[] lanes = { MAP_LANES[0], null, MAP_LANES[2], null };

            int[] starts = SpawnManager.CityStarts(lanes, MAP_POINTS, SpawnManager.START_APART);

            CollectionAssert.DoesNotContain(starts, -1);
            CollectionAssert.AllItemsAreUnique(starts);
        }

        [Test]
        public void CityStarts_FourSeatsOnAnyMachine_NeverShareAPoint()
        {
            // Every machine works the whole table out: each seat's point is the same wherever it is placed from
            int[] table = SpawnManager.CityStarts(MAP_LANES, MAP_POINTS, SpawnManager.START_APART);
            for (int seat = 0; seat < table.Length; seat++)
                for (int other = seat + 1; other < table.Length; other++)
                    Assert.AreNotEqual(table[seat], table[other], "seats " + seat + " and " + other);
        }
    }
}
