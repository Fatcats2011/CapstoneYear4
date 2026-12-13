using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SpawnManager : SingletonMonobehaviour<SpawnManager>
{
    GameManager gameManager;
    internal PlayerInstantiate playerInstantiate;

    [Tooltip("The spawn positions of the players as they start the game: the start of each seat's tutorial lane")]
    [SerializeField] internal GameObject[] gameSpawnPositions = new GameObject[Constants.MAX_PLAYERS];
    [SerializeField] internal GameObject[] goldenPackageSpawnPositions = new GameObject[Constants.MAX_PLAYERS];

    ///<summary>
    /// On Enable of Script
    ///</summary>
    private void OnEnable()
    {
        gameManager = GameManager.Instance;
        playerInstantiate = PlayerInstantiate.Instance;

        gameManager.OnSwapStartingCutscene += SpawnPlayersStartOfGame;
        gameManager.OnSwapGoldenCutscene += SpawnPlayersFinalPackage;
    }

    ///<summary>
    /// On Disable of Script
    ///</summary>
    private void OnDisable()
    {
        gameManager.OnSwapStartingCutscene -= SpawnPlayersStartOfGame;
        gameManager.OnSwapGoldenCutscene -= SpawnPlayersFinalPackage;
    }

    private void Start()
    {
        // A scene shown only on the way back to the menu (the session ended during its load) starts nothing
        ISceneFlow flow = SceneFlow.Current;
        if (flow != null && flow.LeavingForMenu)
            return;

        // Set game to begin upon loading into scene
        if (TutorialManager.Instance.ShouldTutorialize)
        {
            gameManager.SetGameState(GameState.StartingCutscene);
        }
        else if (!HouseRules.Playing.GoldenOn)
        {
            // No golden round (the match rules): this scene's podium shows the results straight away
            gameManager.SetGameState(GameState.Results);
        }
        else
        {
            gameManager.SetGameState(GameState.GoldenCutscene);
        }
    }

    ///<summary>
    /// This is executed when the OnSwapStartingCutscene event is called
    ///</summary>
    private void SpawnPlayersStartOfGame()
    {
        PlacePlayersAtStart();

        // Every scooter shows on this machine's compasses
        foreach (PlayerSlot player in playerInstantiate.Roster.Players)
            player.Player.GetComponentInChildren<CompassMarker>().InitalizeCompassUIOnAllPlayers();

        // After players have been placed, begin main loop
        gameManager.SetGameState(GameState.MainLoop);
    }

    /// <summary>
    /// How far apart (metres) two seats' city starting points should be: no two scooters start touching. A seat takes
    /// the nearest free point to its lane at least this far from those taken; with none, the nearest free one
    /// </summary>
    internal const float START_APART = 10f;

    ///<summary>
    /// Puts this machine's players on their starting spawn points: the start of their seat's tutorial lane. A rematch
    /// skips the tutorial, whose area goes at the first wave: there each player starts in the city, on a respawn point
    /// near their lane (CityStarts). A CPU driver always starts in the city: it skips the tutorial
    ///</summary>
    public void PlacePlayersAtStart()
    {
        // Every seat's city point, the same on every machine: each machine places only its own players (and the host its
        // bots), so a point taken on one machine can't be seen on another. Online every player once started on the same
        // point (playtest, 2026-12-11: "every game I spawned on my friend's head")
        RespawnPoint[] points = RespawnManager.Instance != null ? RespawnManager.Instance.Points : null;
        int[] city = points != null && points.Length > 0 ? CityStarts(LanePositions(), PointPositions(points), START_APART) : null;

        // Each machine places its own players (and the host its bots): online, another machine's scooter is where its owner puts it
        foreach (PlayerSlot player in playerInstantiate.Roster.SimulatedHere)
        {
            GameObject lane = SpawnPoint(player.Index, gameSpawnPositions, null);
            bool inCity = TutorialManager.Skipping || player.IsBot;
            int index = inCity && city != null && player.Index < city.Length ? city[player.Index] : -1;
            if (index < 0)
            {
                PlacePlayer(player, lane);
                Debug.Log("Spawn: seat " + player.Index + " at its lane" + (lane == null ? " (none: not placed)" : ""));
                continue;
            }
            RespawnPoint start = points[index];
            start.HoldFor(1f); // nobody rising from a fall takes it at once
            PlacePlayer(player, start.PlayerSpawn, start.PlayerFacing);
            Debug.Log("Spawn: seat " + player.Index + " at start " + index + " (" + (player.IsBot ? "CPU" : "player") + ", " + start.PlayerSpawn + ")");
        }
    }

    // Every seat's tutorial lane start, by seat (null: the seat has none)
    Vector3?[] LanePositions()
    {
        Vector3?[] lanes = new Vector3?[Constants.MAX_PLAYERS];
        for (int seat = 0; seat < lanes.Length; seat++)
        {
            GameObject lane = SpawnPoint(seat, gameSpawnPositions, null);
            if (lane != null)
                lanes[seat] = lane.transform.position;
        }
        return lanes;
    }

    static Vector3[] PointPositions(RespawnPoint[] points)
    {
        Vector3[] positions = new Vector3[points.Length];
        for (int i = 0; i < points.Length; i++)
            positions[i] = points[i] != null ? points[i].PlayerSpawn : new Vector3(float.NaN, float.NaN, float.NaN);
        return positions;
    }

    /// <summary>
    /// Each seat's starting point in the city (an index into points, -1 for a seat with no lane or no point left). Seats
    /// claim in seat order, every seat whether taken or not, so every machine works out the same: each takes the free
    /// point nearest its lane that is at least apart from those already taken, else the nearest free one. A point with
    /// a NaN position (missing) is never taken. A seat with no lane takes the point nearest the first point, so each of
    /// the seats gets one
    /// </summary>
    public static int[] CityStarts(Vector3?[] lanes, Vector3[] points, float apart)
    {
        int[] starts = new int[lanes.Length];
        List<Vector3> taken = new List<Vector3>();
        HashSet<int> used = new HashSet<int>();
        for (int seat = 0; seat < lanes.Length; seat++)
        {
            starts[seat] = -1;
            // A seat with no lane still gets its own point (it would otherwise never be placed, and sit where it was, on
            // top of whoever else is there): it takes the first free one, in seat order
            Vector3 lane = lanes[seat] ?? (points.Length > 0 && !float.IsNaN(points[0].x) ? points[0] : Vector3.zero);
            int spaced = -1, any = -1;
            float spacedDist = float.MaxValue, anyDist = float.MaxValue;
            for (int i = 0; i < points.Length; i++)
            {
                if (used.Contains(i) || float.IsNaN(points[i].x))
                    continue;
                float dist = Vector3.Distance(lane, points[i]);
                if (dist < anyDist)
                {
                    any = i;
                    anyDist = dist;
                }
                if (dist < spacedDist && FarFromAll(points[i], taken, apart))
                {
                    spaced = i;
                    spacedDist = dist;
                }
            }

            int pick = spaced >= 0 ? spaced : any;
            if (pick < 0)
                continue;
            starts[seat] = pick;
            used.Add(pick);
            taken.Add(points[pick]);
        }
        return starts;
    }

    static bool FarFromAll(Vector3 point, List<Vector3> taken, float apart)
    {
        foreach (Vector3 other in taken)
        {
            if (Vector3.Distance(point, other) < apart)
                return false;
        }
        return true;
    }

    ///<summary>
    /// This is executed when the OnSwapGoldenCutscene event is called
    ///</summary>
    public void SpawnPlayersFinalPackage()
    {
        // The golden round lists 3 spawn points; a 4th player starts on their normal spawn point, in line with the others.
        // Each machine places its own players (online, another machine's scooter is where its owner puts it)
        foreach (PlayerSlot player in playerInstantiate.Roster.SimulatedHere)
            PlacePlayer(player, SpawnPoint(player.Index, goldenPackageSpawnPositions, gameSpawnPositions));
    }

    ///<summary>
    /// A slot's spawn point from the preferred list, or from the fallback list when the preferred one has none for it; null when neither has one
    ///</summary>
    public static GameObject SpawnPoint(int slot, GameObject[] preferred, GameObject[] fallback)
    {
        if (preferred != null && slot < preferred.Length && preferred[slot] != null)
            return preferred[slot];

        if (fallback != null && slot < fallback.Length && fallback[slot] != null)
            return fallback[slot];

        return null;
    }

    ///<summary>
    /// Stops a player and puts their ball and scooter on a spawn point
    ///</summary>
    private static void PlacePlayer(PlayerSlot player, GameObject spawnPoint)
    {
        if (spawnPoint == null)
        {
            Debug.LogWarning("No spawn point for player " + (player.Index + 1));
            return;
        }

        PlacePlayer(player, spawnPoint.transform.position, spawnPoint.transform.rotation);
    }

    private static void PlacePlayer(PlayerSlot player, Vector3 position, Quaternion rotation)
    {
        Rigidbody ball = player.Player.GetComponentInChildren<Rigidbody>();
        Transform scooter = player.Player.GetComponentInChildren<BallDriving>().transform;

        // Resets the velocity of the players
        ball.velocity = Vector3.zero;

        // reset position and rotation of ball and controller
        ball.transform.position = position;
        ball.transform.rotation = rotation;

        scooter.position = position;
        scooter.rotation = rotation;
    }
}
