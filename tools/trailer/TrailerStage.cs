// Trailer capture: never in the game's own project (see TrailerDirector.cs and README.md)
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using Cinemachine;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;

// stage.py writes every field of every object, so nothing here relies on a default
[Serializable] public class StageFile { public TrailerShot[] shots; }

[Serializable]
public class TrailerShot
{
    public string name;
    public bool survey;        // writes the map instead of a video
    public float seconds, pre; // pre: played before the recording starts
    public bool bots;          // seats with no actor play as bots (else they're parked out of the way)
    public bool spawn;         // the game's own orders spawn
    public bool keep;          // carry on from the last shot: nothing is cleared or moved
    public float clock;        // the round clock at the start
    public float slow;         // time scale, 0: normal
    public bool hud;
    public bool markers;       // the arrows over the rivals
    public bool ring;          // the boost ring and its button prompt on the ground
    public string[] hide;      // HUD objects hidden by name
    public StageActor[] actors;
    public StageCamera camera;
    public int[] orders;       // these orders (index in the order list) wait at their pickups
    public int lode;           // this order waits at its pickup as the Mother Lode, -1: none
    public bool results;       // the match ends here, with the actors' scores: the podium
    public bool mode;          // restart the timed mode, with the fields below
    public int crown, potato;  // seat, -1: the game's own choice
    public float crownx, crowny, crownz; // where the crown lies (all 0: the game's choice)
    public float fuse;         // seconds left on the potato at the start, 0: as lit
    public int[] infected;
    public bool ending;        // the round's clock runs out here: the golden order's cutscene (nothing is placed)
    public bool lobby;         // the online lobby (stage.py's take option lobby: 1): looks and emotes only, through the room's camera
}

[Serializable]
public class StageActor
{
    public int seat;
    public float x, y, z, yaw, speed, max;
    public float[] path;       // x, z, x, z...
    public bool loop, bot;
    public string[] hold;      // Easy, Medium, Hard, Golden, or an order's index
    public int steals;         // times the held order was stolen already
    public int colour, hat;    // -1: as they are
    public int score;          // -1: as it is
    public StageCue[] cues;
}

[Serializable]
public class StageCue
{
    public float t;            // seconds from the start of the recording
    public string act;         // boost, boostnear, drift, steer, stop, go, reverse, speed, chase, slice, free, emote
    // slice: cross the seat's way and clip its nose (v metres ahead of it), then keep straight on for length seconds
    public float v, length;
    public int seat;
    public string name;
    [NonSerialized] public bool done;
}

[Serializable]
public class StageCamera
{
    public string type;        // player, fixed, follow
    public int seat, lookseat; // lookseat -1: look is a world point
    public float[] from, to;   // fixed: world x, y, z. follow: side, up, forward of the seat
    public float[] look;       // a world point, or an offset from lookseat (up is y)
    public float fov, fov2, ease;
}

/// <summary>Drives one scooter by a script, as a pad would: the game decides everything that comes of it</summary>
[DefaultExecutionOrder(-60)]
public class StageDriver : MonoBehaviour, IDriveInput
{
    public StageActor Part;
    public BallDriving Ball;
    public float Clock; // the shot's time, set by the stage
    int at, chasing = -1, nearSeat = -1, slicing = -1;
    float sliceAhead, holdFor, holdUntil = -99f;
    Vector3 line = Vector3.forward;
    float nearDistance, max, driftUntil = -1f, boostUp = -1f, steerUntil = -99f, steerValue;
    bool stop, reverse, drift;
    float steer, gas, brake;

    public float Steer => steer;
    public float Accelerate => gas;
    public float Brake => brake;
    public float CameraX => 0f;
    public float CameraY => 0f;
    public bool LookBehind => false;
    public event Action<bool> DriftButton;
    public event Action<bool> BoostButton;
#pragma warning disable 67
    public event Action<Vector2> EmotePad;
#pragma warning restore 67

    public void Take(BallDriving ball, StageActor part)
    {
        Ball = ball;
        Part = part;
        at = 0;
        chasing = nearSeat = slicing = -1;
        holdUntil = -99f;
        stop = reverse = drift = false;
        driftUntil = boostUp = steerUntil = -99f;
        max = part.max;
        foreach (StageCue cue in part.cues)
            cue.done = false;
        ball.DriveInput = this;
        enabled = true;
    }

    void Boost()
    {
        BoostButton?.Invoke(true);
        boostUp = Clock + 0.1f;
    }

    public static void Emote(BallDriving ball, string name)
    {
        GhostEmotes ghost = ball == null ? null : TrailerStage.RootOf(ball).GetComponentInChildren<GhostEmotes>();
        // An action (one of its versions, the game's pick) or one version by its name ("Overhead Wave")
        bool played = false;
        if (ghost != null && Enum.TryParse(name, out GhostAction action))
            played = ghost.Play(action);
        else if (ghost != null)
            foreach (GhostMove move in GhostMoves.All)
                if (move.Name == name)
                {
                    ghost.Play(move, 1f);
                    played = true;
                    break;
                }
        Debug.Log("STAGE emote " + name + " " + played);
    }

    void Cue(StageCue cue)
    {
        switch (cue.act)
        {
            case "boost": Boost(); break;
            case "boostnear": nearSeat = cue.seat; nearDistance = cue.v; break;
            case "drift":
                steerValue = cue.v;
                drift = true;
                driftUntil = steerUntil = cue.t + cue.length;
                DriftButton?.Invoke(true);
                break;
            case "steer": steerValue = cue.v; steerUntil = cue.t + cue.length; break;
            case "stop": stop = true; break;
            case "go": stop = reverse = false; break;
            case "reverse": reverse = true; break;
            case "speed": max = cue.v; break;
            case "chase": chasing = cue.seat; break;
            case "slice": slicing = cue.seat; sliceAhead = cue.v; holdFor = cue.length; break;
            case "free": chasing = slicing = -1; break;
            case "emote":
                Emote(Ball, cue.name);
                break;
            default: Debug.LogError("STAGE unknown cue " + cue.act); break;
        }
    }

    void Update()
    {
        if (Ball == null || Part == null)
            return;
        foreach (StageCue cue in Part.cues)
        {
            if (cue.done || Clock < cue.t)
                continue;
            cue.done = true;
            Cue(cue);
        }
        if (boostUp > -90f && Clock >= boostUp) { boostUp = -99f; BoostButton?.Invoke(false); }
        if (drift && Clock >= driftUntil) { drift = false; DriftButton?.Invoke(false); }

        Vector3 here = Ball.Sphere.transform.position;
        float speed = Ball.CurrentVelocity;
        Vector3 target = here + Ball.transform.forward * 10f;
        if (nearSeat >= 0)
        {
            BallDriving other = TrailerStage.BallOf(nearSeat);
            if (other != null && Vector3.Distance(other.Sphere.transform.position, here) < nearDistance)
            {
                nearSeat = -1;
                Boost();
            }
        }
        BallDriving prey = chasing >= 0 ? TrailerStage.BallOf(chasing) : null;
        BallDriving crossed = slicing >= 0 ? TrailerStage.BallOf(slicing) : null;
        if (crossed != null)
        {
            Vector3 there = crossed.Sphere.transform.position;
            Vector3 going = crossed.Sphere.GetComponent<Rigidbody>().velocity;
            going.y = 0f;
            float mine = Mathf.Max(speed, 28f), time = 0f; // it boosts on the way
            for (int i = 0; i < 6; i++)
                time = Vector3.Distance(there + going * time + going.normalized * sliceAhead, here) / mine;
            if (time > 0.2f)
                line = there + going * time + going.normalized * sliceAhead - here;
            target = here + line.normalized * 10f;
            if (Vector3.Distance(there, here) < 2.8f)
            {
                slicing = -1;
                line = Flat(Ball.transform.forward);
                holdUntil = Clock + holdFor;
            }
        }
        else if (Clock < holdUntil)
            target = here + line.normalized * 10f;
        else if (prey != null)
        {
            Vector3 there = prey.Sphere.transform.position;
            float reach = Mathf.Clamp(Vector3.Distance(there, here) / Mathf.Max(speed, 12f), 0f, 1.2f);
            target = there + prey.Sphere.GetComponent<Rigidbody>().velocity * reach;
        }
        else if (Part.path.Length >= 2)
        {
            int count = Part.path.Length / 2;
            float ahead = 4f + speed * 0.3f;
            for (int tries = 0; tries < count; tries++)
            {
                Vector2 point = new Vector2(Part.path[at * 2] - here.x, Part.path[at * 2 + 1] - here.z);
                bool last = at == count - 1 && !Part.loop;
                if (point.magnitude > ahead || last)
                {
                    if (!last || point.magnitude >= 5f)
                        target = new Vector3(Part.path[at * 2], here.y, Part.path[at * 2 + 1]);
                    break;
                }
                at = (at + 1) % count;
            }
        }
        if (Clock >= holdUntil && Clock < holdUntil + 2f) // away with the order: steer against the slide, back on to the road
        {
            Vector3 sliding = Flat(Ball.Sphere.GetComponent<Rigidbody>().velocity).normalized;
            target = here + (Flat(target - here).normalized * 2.2f - sliding * 1.2f) * 10f;
        }
        float angle = Vector3.SignedAngle(Flat(Ball.transform.forward), Flat(target - here), Vector3.up);
        steer = Clock < steerUntil ? steerValue : Mathf.Clamp(angle / 18f, -1f, 1f);
        gas = stop || reverse ? 0f : max <= 0f ? 1f : Mathf.Clamp01((max - speed) / 2f + 0.5f);
        brake = reverse || (stop && speed > 1f) ? 1f : 0f;
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 0.0001f ? v : Vector3.forward;
    }
}

/// <summary>Tells the stage when a scooter's ball runs into something upright: a wall, a fence, a stall, not a rival</summary>
public class StageBumps : MonoBehaviour
{
    public int Seat;
    public Action<int, string, float> Hit;

    void OnCollisionEnter(Collision with)
    {
        if (with.collider.GetComponentInParent<StageBumps>() != null || with.contactCount == 0)
            return;
        Vector3 normal = with.GetContact(0).normal;
        if (Mathf.Abs(normal.y) < 0.5f)
            Hit?.Invoke(Seat, with.collider.name.Replace(',', ' ') + " layer " + with.gameObject.layer, Mathf.Abs(Vector3.Dot(with.relativeVelocity, normal)));
    }
}

/// <summary>
/// Plays a file of staged shots in the live match and records each one: exactly 60 pictures a second of game time, however
/// long each takes to draw, and the game's own sound rendered with them (no music). Nothing plays from the speakers
/// </summary>
[DefaultExecutionOrder(20000)]
public class TrailerStage : MonoBehaviour
{
    const int FPS = 60;
    const BindingFlags ANY = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    string folder, ffmpeg;
    int qp;
    TrailerShot shot;
    float clock; // the shot's time
    bool playing, recording;
    int frames, channels, inFlight;
    Camera free;
    Vector3 heading = Vector3.forward, aimAt;
    bool cameraCut;
    StreamWriter events, track;
    readonly List<StageDriver> drivers = new List<StageDriver>();

    Process encoder;
    BlockingCollection<byte[]> queue;
    Thread writer;
    RenderTexture target;
    FileStream sound;

    public static GameObject RootOf(BallDriving ball)
    {
        Transform at = ball.transform;
        while (at != null && at.Find(ScooterLook.SCOOTER_BODY) == null)
            at = at.parent;
        return at != null ? at.gameObject : ball.gameObject;
    }

    static PlayerSlot SlotOf(int seat)
    {
        PlayerSlot slot = PlayerInstantiate.Instance != null ? PlayerInstantiate.Instance.Roster[seat] : null;
        return slot != null && slot.Player != null ? slot : null;
    }

    public static BallDriving BallOf(int seat)
    {
        PlayerSlot slot = SlotOf(seat);
        return slot != null ? slot.Player.GetComponentInChildren<BallDriving>(true) : null;
    }

    static OrderHandler HandlerOf(int seat)
    {
        PlayerSlot slot = SlotOf(seat);
        return slot != null ? slot.Player.GetComponentInChildren<OrderHandler>(true) : null;
    }

    static void Set(object on, Type type, string name, object value)
    {
        MethodInfo setter = type.GetProperty(name, ANY)?.GetSetMethod(true);
        FieldInfo field = type.GetField(name, ANY);
        if (setter != null)
            setter.Invoke(on, new[] { value });
        else if (field != null)
            field.SetValue(on, value);
        else
            Debug.LogError("STAGE no " + type.Name + "." + name);
    }

    public IEnumerator Run(string file, string outFolder, string encoderPath, int quality)
    {
        folder = outFolder;
        ffmpeg = encoderPath;
        qp = quality;
        Directory.CreateDirectory(folder);
        StageFile stage = JsonUtility.FromJson<StageFile>(File.ReadAllText(file));
        channels = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
        target = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
        Debug.Log("STAGE picture " + Screen.width + "x" + Screen.height);
        Time.captureDeltaTime = 1f / FPS;
        AudioRenderer.Start();
        FeatSync.Struck += OnStruck;
        FeatSync.Delivered += OnDelivered;
        FeatSync.Sank += OnSank;
        ModeMatch.Happened += OnMode;
        StartCoroutine(EndOfFrames());
        foreach (TrailerShot next in stage.shots)
            yield return next.survey ? Survey(next) : Play(next);
        FeatSync.Struck -= OnStruck;
        FeatSync.Delivered -= OnDelivered;
        FeatSync.Sank -= OnSank;
        ModeMatch.Happened -= OnMode;
        AudioRenderer.Stop();
        Time.captureDeltaTime = 0f;
        Debug.Log("STAGE done");
    }

    // ---- A shot

    IEnumerator Play(TrailerShot next)
    {
        for (int wait = 0; wait < 900 && AnyoneRespawning(); wait++)
            yield return null;
        shot = next;
        Debug.Log("STAGE shot " + shot.name);
        Time.timeScale = 1f;
        OrderManager orders = OrderManager.Instance;
        if (shot.lobby)
            Dress();
        else if (shot.ending)
        {
            Dress();
            orders.wave = HouseRules.Playing.WavesPlayed;
            orders.InitWave();
            while (GameManager.Instance.MainState != GameState.GoldenCutscene)
                yield return null;
        }
        else if (!shot.keep)
        {
            // The golden round is over without its order, and has no clock
            bool golden = GameManager.Instance.MainState == GameState.FinalPackage;
            if (!golden)
                orders.DeleteActiveOrders();
            Set(orders, typeof(OrderManager), "spawnNormalPackages", shot.spawn);
            if (shot.clock > 0f && !golden)
            {
                Set(orders, typeof(OrderManager), "waveTimer", shot.clock);
                Set(orders, typeof(OrderManager), "gameTimer", shot.clock);
            }
            for (int rest = 0; rest < 20; rest++)
                yield return null;
            if (shot.lode >= 0)
            {
                Order lode = orders.normalOrders[shot.lode];
                lode.InitOrder(true, true, lode.HomePickup, lode.HomeDropoff);
            }
            Cast();
            foreach (int index in shot.orders)
                orders.normalOrders[index].InitOrder();
            if (shot.mode)
                Mode();
        }
        if (shot.results)
        {
            foreach (StageActor part in shot.actors)
                HandlerOf(part.seat).Score = part.score;
            if (GameManager.Instance.MainState != GameState.Results)
                GameManager.Instance.SetGameState(GameState.Results);
            while (GameManager.Instance.MainState != GameState.Results)
                yield return null;
        }
        for (int seat = 0; seat < Constants.MAX_PLAYERS; seat++)
        {
            BallDriving ball = BallOf(seat);
            if (ball == null || ball.Sphere.GetComponent<StageBumps>() != null)
                continue;
            StageBumps bumps = ball.Sphere.AddComponent<StageBumps>();
            bumps.Seat = seat;
            bumps.Hit = (who, what, speed) => Log("wall", who, -1, speed.ToString("0.0", CultureInfo.InvariantCulture) + " " + what);
        }
        clock = -shot.pre;
        cameraCut = true;
        playing = true;
        if (shot.slow > 0f)
            Time.timeScale = shot.slow;
        events = new StreamWriter(Path.Combine(folder, shot.name + ".events.csv"));
        events.WriteLine("seconds,event,seat,other,detail");
        track = new StreamWriter(Path.Combine(folder, shot.name + ".track.csv"));
        track.WriteLine("seconds,seat,x,y,z,yaw,speed,grounded,boosting,phasing");
        while (clock < 0f)
            yield return null;
        Open();
        while (frames < Mathf.RoundToInt(shot.seconds * FPS))
            yield return null;
        yield return Close();
        playing = false;
        events.Close();
        track.Close();
        Debug.Log("STAGE wrote " + shot.name + " " + frames + " frames");
    }

    // The lobby: nobody drives, the game has them on their podiums
    void Dress()
    {
        drivers.Clear();
        CustomizationSelector choices = FindObjectOfType<CustomizationSelector>(true);
        foreach (StageActor part in shot.actors)
        {
            BallDriving ball = BallOf(part.seat);
            if (ball == null || choices == null)
            {
                Debug.LogError("STAGE nobody in seat " + part.seat);
                continue;
            }
            foreach (StageCue cue in part.cues)
                cue.done = false;
            if (part.colour >= 0)
                ScooterLook.ShowColour(RootOf(ball), choices.Colours[part.colour]);
            if (part.hat >= 0)
                ScooterLook.ShowHat(RootOf(ball), choices.Hats[part.hat]);
        }
    }

    void LobbyCues()
    {
        foreach (StageActor part in shot.actors)
            foreach (StageCue cue in part.cues)
            {
                if (cue.done || clock < cue.t)
                    continue;
                cue.done = true;
                StageDriver.Emote(BallOf(part.seat), cue.name);
            }
    }

    // The room's own camera, moved by from..to (right, up, forward) from where the game has it
    Vector3 roomAt;
    float roomFov;
    Camera room;

    void AimRoom()
    {
        Camera cam = DispatchRoom.Current != null ? DispatchRoom.Current.RoomCamera : null;
        if (cam == null)
            return;
        if (cam != room)
        {
            room = cam;
            roomAt = cam.transform.position;
            roomFov = cam.fieldOfView;
        }
        float along = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(clock / Mathf.Max(0.01f, shot.seconds)));
        Vector3 from = Read(shot.camera.from);
        cam.transform.position = roomAt + cam.transform.rotation * Vector3.Lerp(from, shot.camera.to.Length == 3 ? Read(shot.camera.to) : from, along);
        cam.fieldOfView = shot.camera.fov2 > 0f ? shot.camera.fov2 : roomFov;
    }

    static bool AnyoneRespawning()
    {
        for (int seat = 0; seat < Constants.MAX_PLAYERS; seat++)
        {
            BallDriving ball = BallOf(seat);
            if (ball != null && ball.Respawn != null && ball.Respawn.IsRespawning)
                return true;
        }
        return false;
    }

    void Cast()
    {
        drivers.Clear();
        CustomizationSelector choices = FindObjectOfType<CustomizationSelector>(true);
        for (int seat = 0; seat < Constants.MAX_PLAYERS; seat++)
        {
            BallDriving ball = BallOf(seat);
            if (ball == null)
                continue;
            StageActor part = Array.Find(shot.actors, a => a.seat == seat);
            BotDriver bot = ball.GetComponent<BotDriver>();
            if (part != null && choices != null)
            {
                GameObject root = RootOf(ball);
                if (part.colour >= 0)
                    ScooterLook.ShowColour(root, choices.Colours[part.colour]);
                if (part.hat >= 0)
                    ScooterLook.ShowHat(root, choices.Hats[part.hat]);
            }
            if (part != null && part.score >= 0)
                HandlerOf(seat).Score = part.score;
            if (part == null && !shot.bots)
                part = Parked(seat);
            bool asBot = part == null || part.bot;
            if (asBot)
            {
                foreach (StageDriver old in ball.GetComponents<StageDriver>())
                    old.enabled = false;
                if (bot == null)
                {
                    bot = ball.gameObject.AddComponent<BotDriver>();
                    bot.OnlyInRound = true;
                    bot.Kind = (BotKind)(seat % 3);
                }
                bot.enabled = true;
                bot.Drive(ball);
            }
            else if (bot != null)
            {
                bot.enabled = false;
            }
            if (part == null)
                continue;
            Put(ball, part);
            if (!asBot)
            {
                StageDriver driver = ball.GetComponent<StageDriver>();
                if (driver == null)
                    driver = ball.gameObject.AddComponent<StageDriver>();
                driver.Clock = -shot.pre;
                driver.Take(ball, part);
                drivers.Add(driver);
            }
            foreach (string held in part.hold)
                Give(seat, held, part.steals);
        }
        foreach (CinemachineVirtualCameraBase view in FindObjectsOfType<CinemachineVirtualCameraBase>())
            view.PreviousStateIsValid = false;
    }

    // Out of the shot: the respawn points furthest from the action
    StageActor Parked(int seat)
    {
        Vector3 action = shot.actors.Length > 0 ? new Vector3(shot.actors[0].x, 0f, shot.actors[0].z) : Vector3.zero;
        List<RespawnPoint> points = new List<RespawnPoint>(RespawnManager.Instance.Points);
        points.Sort((a, b) => Vector3.Distance(b.transform.position, action).CompareTo(Vector3.Distance(a.transform.position, action)));
        Vector3 spot = points[Mathf.Min(seat, points.Count - 1)].PlayerSpawn;
        return new StageActor
        {
            seat = seat, x = spot.x, y = spot.y, z = spot.z, path = new float[0], hold = new string[0], colour = -1, hat = -1, score = -1,
            cues = new[] { new StageCue { t = -99f, act = "stop" } },
        };
    }

    static void Put(BallDriving ball, StageActor part)
    {
        Vector3 spot = new Vector3(part.x, part.y, part.z);
        if (Physics.Raycast(spot + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 30f, 1 << 0 | 1 << 9 | 1 << 29, QueryTriggerInteraction.Ignore))
            spot = hit.point;
        spot += Vector3.up;
        ball.FreezeBall(false);
        ball.BoostAble = true;
        // In gear and rolling, not still parked from the shot before
        Set(ball, typeof(BallDriving), "reverseGear", false);
        Set(ball, typeof(BallDriving), "forwardGear", true);
        Set(ball, typeof(BallDriving), "stopped", false);
        Rigidbody body = ball.Sphere.GetComponent<Rigidbody>();
        Quaternion facing = Quaternion.Euler(0f, part.yaw, 0f);
        body.position = spot;
        ball.Sphere.transform.position = spot;
        ball.transform.SetPositionAndRotation(spot - Vector3.up * BallDriving.SCOOTER_BELOW_BALL, facing);
        body.velocity = facing * Vector3.forward * part.speed;
        body.angularVelocity = Vector3.zero;
    }

    static void Give(int seat, string held, int steals)
    {
        OrderManager orders = OrderManager.Instance;
        Order order;
        if (int.TryParse(held, out int index))
            order = orders.normalOrders[index];
        else if (held == "Golden")
            order = orders.finalOrder;
        else
            order = orders.normalOrders.Find(o => !o.IsActive && o.Value.ToString() == held);
        if (order == null)
        {
            Debug.LogError("STAGE no order " + held);
            return;
        }
        if (!order.IsActive)
            order.InitOrder();
        HandlerOf(seat).AddOrder(order);
        for (int i = 0; i < steals; i++)
            order.CountSteal();
    }

    void Mode()
    {
        ModeReferee.Begin(HouseRules.Playing.Mode);
        ModeMatch match = ModeMatch.Current;
        if (match == null)
        {
            Debug.LogError("STAGE no mode running");
            return;
        }
        Type type = typeof(ModeMatch);
        if (shot.crownx != 0f || shot.crownz != 0f)
            Set(match, type, "CrownSpot", new Vector3(shot.crownx, shot.crowny, shot.crownz));
        if (shot.crown >= 0)
            Set(match, type, "CrownSeat", shot.crown);
        if (shot.potato >= 0)
        {
            Set(match, type, "PotatoSeat", shot.potato);
            Set(match, type, "FuseLit", Time.time - 1f);
            Set(match, type, "FuseEnd", Time.time + shot.pre + (shot.fuse > 0f ? shot.fuse : 38f));
        }
        if (shot.infected.Length > 0)
        {
            int mask = 0;
            foreach (int seat in shot.infected)
                mask |= 1 << seat;
            Set(match, type, "FirstHunter", shot.infected[0]);
            // A seat the game already painted white isn't painted again, and Cast has just given it its own colour back
            ModeVisuals visuals = FindObjectOfType<ModeVisuals>();
            Set(visuals, typeof(ModeVisuals), "shownInfected", 0);
            (typeof(ModeVisuals).GetField("ghostWas", ANY)?.GetValue(visuals) as IDictionary)?.Clear();
            CustomizationSelector choices = FindObjectOfType<CustomizationSelector>(true);
            foreach (StageActor part in shot.actors)
                if (part.colour >= 0)
                    ScooterLook.ShowColour(RootOf(BallOf(part.seat)), choices.Colours[part.colour]);
            Set(match, type, "Infected", mask);
        }
        (type.GetField("Changed", ANY)?.GetValue(null) as Action)?.Invoke();
    }

    // ---- Every frame

    void Update()
    {
        if (!playing)
            return;
        clock += Time.deltaTime;
        foreach (StageDriver driver in drivers)
            driver.Clock = clock;
        if (shot.lobby)
            LobbyCues();
    }

    void LateUpdate()
    {
        AudioVolume.Set(GameSettings.MAX_MASTER_POSITION, false);
        AudioSource music = SoundManager.Instance != null
            ? typeof(SoundManager).GetField("musicSource", ANY)?.GetValue(SoundManager.Instance) as AudioSource : null;
        if (music != null)
            music.mute = true;
        if (!playing)
            return;
        Hud();
        Horns();
        Aim();
        if (Time.frameCount % 3 != 0)
            return;
        for (int seat = 0; seat < Constants.MAX_PLAYERS; seat++)
        {
            BallDriving ball = BallOf(seat);
            if (ball == null)
                continue;
            Vector3 at = ball.Sphere.transform.position;
            track.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0:0.00},{1},{2:0.0},{3:0.0},{4:0.0},{5:0},{6:0.0},{7},{8},{9}",
                clock, seat, at.x, at.y, at.z, ball.transform.eulerAngles.y, ball.CurrentVelocity, ball.Grounded ? 1 : 0, ball.Boosting ? 1 : 0, ball.Phasing ? 1 : 0));
        }
    }

    // Faded, not switched off: the game switches its HUD back on
    void Hud()
    {
        bool shown = shot.hud && shot.camera.type == "player";
        foreach (Canvas canvas in FindObjectsOfType<Canvas>())
            if (canvas.isRootCanvas && canvas.renderMode != RenderMode.WorldSpace)
                GroupOn(canvas.gameObject).alpha = shown ? 1f : 0f;
        if (shot.hide.Length == 0)
            return;
        foreach (RectTransform part in FindObjectsOfType<RectTransform>())
            if (Array.IndexOf(shot.hide, part.name) >= 0)
                GroupOn(part.gameObject).alpha = 0f;
    }

    // A free camera sees the horns as another player does: no glow (it hides the face). The gauge is the driver's own
    void Horns()
    {
        bool own = shot.camera.type == "player";
        foreach (PhaseIndicator horns in FindObjectsOfType<PhaseIndicator>(true))
        {
            horns.enabled = own;
            // Every frame: dressing a ghost gives it new horns at full glow (it only redraws when something changed)
            if (!own)
                horns.SetHornColor(0f, 1f);
            foreach (Transform part in new[] { horns.ring != null ? horns.ring.transform : null })
                if (part != null)
                    foreach (Renderer drawn in part.GetComponentsInChildren<Renderer>(true))
                        drawn.forceRenderingOff = !shot.ring || !own;
        }
        foreach (DrivingIndicators arrows in FindObjectsOfType<DrivingIndicators>(true))
            foreach (SpriteRenderer arrow in (SpriteRenderer[])typeof(DrivingIndicators).GetField("rotationSprites", ANY).GetValue(arrows))
                if (arrow != null)
                    arrow.forceRenderingOff = !shot.markers;
        // The arrow over a carried package is its driver's own business
        foreach (Order order in FindObjectsOfType<Order>())
            if (order.arrow != null)
                foreach (Renderer part in order.arrow.GetComponentsInChildren<Renderer>(true))
                    part.forceRenderingOff = !own;
        foreach (Canvas canvas in FindObjectsOfType<Canvas>())
            if (canvas.name == "Boost Prompt")
                canvas.enabled = shot.ring && own;
    }

    static CanvasGroup GroupOn(GameObject on)
    {
        CanvasGroup group = on.GetComponent<CanvasGroup>();
        return group != null ? group : on.AddComponent<CanvasGroup>();
    }

    void Aim()
    {
        StageCamera plan = shot.camera;
        if (shot.lobby)
        {
            AimRoom();
            return;
        }
        if (plan.type == "player")
        {
            if (free != null)
                free.enabled = false;
            return;
        }
        Camera cam = Free();
        cam.enabled = true;
        if (shot.results) // the podium's own camera draws over any other
            foreach (Camera other in Camera.allCameras)
                if (other != cam && other.targetTexture == null)
                    other.enabled = false;
        float along = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(clock / Mathf.Max(0.01f, shot.seconds)));
        Vector3 from = Read(plan.from);
        Vector3 spot = Vector3.Lerp(from, plan.to.Length == 3 ? Read(plan.to) : from, along);
        float ease = cameraCut || plan.ease <= 0f ? 1f : 1f - Mathf.Exp(-Time.deltaTime / plan.ease);
        BallDriving ball = plan.type == "follow" ? BallOf(plan.seat) : null;
        if (ball != null)
        {
            Vector3 way = ball.transform.forward;
            way.y = 0f;
            way.Normalize();
            heading = cameraCut ? way : Vector3.Slerp(heading, way, 1f - Mathf.Exp(-Time.deltaTime / 0.35f)).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            spot = ball.transform.position + right * spot.x + Vector3.up * spot.y + heading * spot.z;
            if (Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out RaycastHit floor, 2.2f, 1 << 29, QueryTriggerInteraction.Ignore))
                spot.y = Mathf.Max(spot.y, floor.point.y + 0.2f);
        }
        Vector3 look = Read(plan.look);
        BallDriving subject = plan.lookseat >= 0 ? BallOf(plan.lookseat) : null;
        if (subject != null)
            look += subject.transform.position;
        aimAt = Vector3.Lerp(aimAt, look, ease);
        cam.transform.position = spot;
        cam.transform.rotation = Quaternion.LookRotation(aimAt - spot, Vector3.up);
        cam.fieldOfView = Mathf.Lerp(plan.fov, plan.fov2 > 0f ? plan.fov2 : plan.fov, along);
        cameraCut = false;
        // A package's worth stamp turns to whoever looks at it: here, this camera
        foreach (Order order in OrderManager.Instance.ActiveOrders)
            foreach (TMPro.TextMeshPro stamp in order.GetComponentsInChildren<TMPro.TextMeshPro>())
                stamp.transform.rotation = cam.transform.rotation;
    }

    static Vector3 Read(float[] v) => v.Length == 3 ? new Vector3(v[0], v[1], v[2]) : Vector3.zero;

    Camera Free()
    {
        if (free != null)
            return free;
        GameObject holder = new GameObject("Stage Camera");
        DontDestroyOnLoad(holder);
        free = holder.AddComponent<Camera>();
        free.clearFlags = CameraClearFlags.Skybox;
        free.nearClipPlane = 0.1f;
        free.depth = 100f;
        UniversalAdditionalCameraData data = holder.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        data.renderShadows = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;
        foreach (PlayerCameraResizer view in FindObjectsOfType<PlayerCameraResizer>())
        {
            Camera reference = view.PlayerReferenceCamera;
            if (reference == null)
                continue;
            UniversalAdditionalCameraData theirs = reference.GetUniversalAdditionalCameraData();
            data.volumeLayerMask = theirs.volumeLayerMask;
            data.volumeTrigger = theirs.volumeTrigger;
            free.farClipPlane = reference.farClipPlane;
            // What a player sees outside a phase, less what only one player is shown
            free.cullingMask = reference.cullingMask & ~LayerMask.GetMask("Phase", "Player 1 World", "Player 2 World", "Player 3 World",
                "Player 4 World", "Player1Cam", "Player2Cam", "Player3Cam", "Player4Cam");
            break;
        }
        return free;
    }

    // ---- Recording

    void Open()
    {
        frames = 0;
        encoder = Process.Start(new ProcessStartInfo
        {
            FileName = ffmpeg,
            Arguments = "-y -hide_banner -loglevel error -f rawvideo -pix_fmt rgba -s " + target.width + "x" + target.height + " -r " + FPS
                + " -i - -c:v h264_nvenc -preset p5 -tune hq -rc constqp -qp " + qp + " -g 30 -bf 0 -pix_fmt yuv420p \""
                + Path.Combine(folder, shot.name + ".video.mp4") + "\"",
            UseShellExecute = false,
            RedirectStandardInput = true,
            CreateNoWindow = true,
        });
        BlockingCollection<byte[]> mine = queue = new BlockingCollection<byte[]>(30);
        Stream pipe = encoder.StandardInput.BaseStream;
        writer = new Thread(() =>
        {
            foreach (byte[] frame in mine.GetConsumingEnumerable())
                pipe.Write(frame, 0, frame.Length);
            pipe.Close();
        }) { IsBackground = true };
        writer.Start();
        sound = new FileStream(Path.Combine(folder, shot.name + ".f32le"), FileMode.Create);
        File.WriteAllText(Path.Combine(folder, shot.name + ".audio.txt"), AudioSettings.outputSampleRate + " " + channels);
        recording = true;
    }

    IEnumerator Close()
    {
        recording = false;
        AsyncGPUReadback.WaitAllRequests();
        yield return null;
        queue.CompleteAdding();
        writer.Join();
        encoder.WaitForExit();
        sound.Close();
    }

    IEnumerator EndOfFrames()
    {
        WaitForEndOfFrame end = new WaitForEndOfFrame();
        while (true)
        {
            yield return end;
            bool wanted = recording && frames < Mathf.RoundToInt(shot.seconds * FPS);
            // Rendered every frame, kept or not: the mix stops moving otherwise
            int samples = AudioRenderer.GetSampleCountForCaptureFrame();
            using (NativeArray<float> block = new NativeArray<float>(samples * channels, Allocator.Temp))
            {
                if (AudioRenderer.Render(block) && wanted)
                {
                    byte[] bytes = new byte[block.Length * sizeof(float)];
                    Buffer.BlockCopy(block.ToArray(), 0, bytes, 0, bytes.Length);
                    sound.Write(bytes, 0, bytes.Length);
                }
            }
            if (!wanted)
                continue;
            frames++;
            ScreenCapture.CaptureScreenshotIntoRenderTexture(target);
            inFlight++;
            BlockingCollection<byte[]> mine = queue;
            AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32, request =>
            {
                inFlight--;
                if (request.hasError)
                    Debug.LogError("STAGE lost a frame");
                else
                    mine.Add(request.GetData<byte>().ToArray());
            });
            if (inFlight > 4)
                AsyncGPUReadback.WaitAllRequests();
        }
    }

    void Log(string name, int seat, int other, string detail)
    {
        if (!playing)
            return;
        events.WriteLine(clock.ToString("0.00", CultureInfo.InvariantCulture) + "," + name + "," + seat + "," + other + "," + detail);
        events.Flush();
    }

    void OnStruck(int attacker, int victim, bool steal, bool golden) => Log(!steal ? "clash" : golden ? "golden_steal" : "steal", attacker, victim, "");
    void OnDelivered(int seat, Constants.OrderValue value) => Log("delivery", seat, -1, value.ToString());
    void OnSank(int seat) => Log("fell_in_water", seat, -1, "");
    void OnMode(ModeMoment moment) => Log(moment.Kind.ToString(), moment.Seat, moment.Other, "");

    // ---- The map: what's where, and a picture from above

    static string At(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "{0:0.0},{1:0.0},{2:0.0}", v.x, v.y, v.z);

    IEnumerator Survey(TrailerShot next)
    {
        shot = next;
        bool town = OrderManager.Instance.normalOrders[0].HomePickup != null; // the golden round's area has no normal orders
        Bounds all = new Bounds(town ? OrderManager.Instance.normalOrders[0].HomePickup.position : BallOf(0).Sphere.transform.position, Vector3.one);
        using (StreamWriter map = new StreamWriter(Path.Combine(folder, next.name + ".map.csv")))
        {
            map.WriteLine("kind,name,x,y,z,x2,y2,z2");
            int index = 0;
            if (town)
            foreach (Order order in OrderManager.Instance.normalOrders)
            {
                map.WriteLine("order," + index++ + " " + order.Value + "," + At(order.HomePickup.position) + "," + At(order.HomeDropoff.position));
                all.Encapsulate(order.HomePickup.position);
                all.Encapsulate(order.HomeDropoff.position);
            }
            Order final = OrderManager.Instance.finalOrder;
            if (final != null)
            {
                map.WriteLine("golden,final," + At(final.transform.position) + "," + At(final.DropoffPoint.position));
                if (!town)
                {
                    all.Encapsulate(final.transform.position);
                    all.Encapsulate(final.DropoffPoint.position);
                }
            }
            foreach (RespawnPoint point in RespawnManager.Instance.Points)
                map.WriteLine("respawn," + point.name + "," + At(point.PlayerSpawn) + "," + At(point.PlayerFacingDirection));
            foreach (BoostPadUpdate pad in FindObjectsOfType<BoostPadUpdate>())
                map.WriteLine("pad," + pad.name + "," + At(pad.transform.position) + "," + At(pad.transform.position + pad.transform.forward * 5f));
            foreach (MovingPlatform platform in FindObjectsOfType<MovingPlatform>())
                map.WriteLine("platform," + platform.name + "," + At(platform.transform.position) + "," + At(platform.transform.position));
            foreach (Collider part in FindObjectsOfType<Collider>())
            {
                string name = part.name.Replace(',', ' ');
                string kind = part.gameObject.layer == 9 ? "building" : part.tag == "Water" ? "water" : name.ToLower().Contains("ramp") ? "ramp" : null;
                if (kind != null)
                    map.WriteLine(kind + "," + name + "," + At(part.bounds.min) + "," + At(part.bounds.max));
            }
            for (int seat = 0; seat < Constants.MAX_PLAYERS; seat++)
            {
                BallDriving ball = BallOf(seat);
                if (ball != null)
                    map.WriteLine("player," + seat + "," + At(ball.Sphere.transform.position) + "," + At(ball.transform.forward));
            }
            CustomizationSelector choices = FindObjectOfType<CustomizationSelector>(true);
            for (int i = 0; choices != null && i < choices.Colours.Count; i++)
                map.WriteLine("colour," + i + " " + choices.Colours[i].name + ",0,0,0,0,0,0");
            for (int i = 0; choices != null && i < choices.Hats.Count; i++)
                map.WriteLine("hat," + i + " " + choices.Hats[i].name + ",0,0,0,0,0,0");
        }
        using (StreamWriter hud = new StreamWriter(Path.Combine(folder, next.name + ".hud.txt")))
            foreach (Canvas canvas in FindObjectsOfType<Canvas>())
                if (canvas.isRootCanvas)
                    Tree(hud, canvas.transform, 0, canvas.renderMode.ToString());

        // From above, in tiles of 2048 at 10 pixels a metre, under a plain light and no fog
        const float TILE = 204.8f;
        bool fog = RenderSettings.fog;
        RenderSettings.fog = false;
        Camera above = new GameObject("Above").AddComponent<Camera>();
        above.orthographic = true;
        above.orthographicSize = TILE / 2f;
        above.nearClipPlane = 0.1f;
        above.farClipPlane = 600f;
        above.clearFlags = CameraClearFlags.SolidColor;
        above.backgroundColor = Color.black;
        above.cullingMask = Free().cullingMask;
        free.enabled = false;
        above.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        Light sun = new GameObject("Survey light").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.5f;
        sun.transform.rotation = Quaternion.Euler(70f, 30f, 0f);
        RenderTexture shown = new RenderTexture(2048, 2048, 24);
        above.targetTexture = shown;
        all.Expand(80f);
        for (float x = all.min.x; x < all.max.x; x += TILE)
            for (float z = all.min.z; z < all.max.z; z += TILE)
            {
                above.transform.position = new Vector3(x + TILE / 2f, all.max.y + 150f, z + TILE / 2f);
                yield return null;
                yield return null;
                RenderTexture.active = shown;
                Texture2D copy = new Texture2D(2048, 2048, TextureFormat.RGB24, false);
                copy.ReadPixels(new Rect(0, 0, 2048, 2048), 0, 0);
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(folder, string.Format(CultureInfo.InvariantCulture, "{0}.tile_{1:0.0}_{2:0.0}.png", next.name, x, z)), copy.EncodeToPNG());
                Destroy(copy);
            }
        Destroy(above.gameObject);
        Destroy(sun.gameObject);
        RenderSettings.fog = fog;
        Debug.Log("STAGE surveyed " + next.name);
    }

    static void Tree(StreamWriter to, Transform at, int depth, string note)
    {
        if (depth > 6)
            return;
        to.WriteLine(new string(' ', depth * 2) + at.name + (at.gameObject.activeInHierarchy ? "" : " (off)") + " " + note);
        foreach (Transform child in at)
            Tree(to, child, depth + 1, "");
    }
}
