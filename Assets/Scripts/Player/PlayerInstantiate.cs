using DG.Tweening;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Users;

public class PlayerInstantiate : SingletonMonobehaviour<PlayerInstantiate>
{
    [SerializeField]
    Rect[] cameraRects;

    [Header("Player Info")]
    [SerializeField] GameManager gameManager;
    [SerializeField] GameObject playerHolder;
    [SerializeField] SceneManager sceneManager;

    [Space(10)]
    [Tooltip("Enables or disables the ability for players to spawn into the lobby")]
    [SerializeField] internal bool allowPlayerSpawn = true;

    // Who is in each of the 4 player slots
    readonly PlayerRoster roster = new PlayerRoster();
    public PlayerRoster Roster { get { return roster; } }

    // How many players have joined
    public int PlayerCount { get { return roster.Count; } }
    [Tooltip("The indexed array of player spawn positions")]
    [SerializeField] internal GameObject[] menuSpawnPositions = new GameObject[Constants.MAX_PLAYERS];

    [Tooltip("Online: the seats in the Dispatch room (SeatN_Spawn), by seat. Leave empty when the room is its own scene (Multiplayerlobby): its DispatchRoom gives them. With neither, online uses the spawn positions above")]
    [SerializeField] internal GameObject[] dispatchSeats = new GameObject[Constants.MAX_PLAYERS];

    [Tooltip("The indexed array of player render texutres")]
    [SerializeField] RenderTexture[] playerRenderTextures = new RenderTexture[Constants.MAX_PLAYERS];

    [Header("Company Information")]
    [SerializeField] CompanyInformation[] companies;

    [Header("Ready Up Information")]
    [Tooltip("The indexed array tracking players' ready up status")]
    [SerializeField] bool[] playerReadyUp = new bool[Constants.MAX_PLAYERS];
    public event Action OnReadiedUp;
    int readyUpCounter = 0;
    internal Coroutine readyUpCountdown;

    [Header("Loading Screen Ready Information")]
    [Tooltip("The indexed array tracking players' loading screen ready status")]
    [SerializeField] internal bool[] playerLoadingConfirm = new bool[Constants.MAX_PLAYERS];

    [Header("Other")]
    private Gamepad[] playerGamepads = new Gamepad[Constants.MAX_PLAYERS];
    public Gamepad[] PlayerGamepads => playerGamepads;
    ReplacementControllerListener replacementListener;
    ReplacementControllerListener ReplacementListener =>
        replacementListener ??= new ReplacementControllerListener(GiveControllerToMissingPlayer, ShowReplacementHint);
    CutsceneManager cutsceneManager;

    // Online: the seat the host gave this machine's one player (-1 offline)
    bool online;                                // a session gave this machine a seat, until GoOffline
    readonly HashSet<int> onlineSeats = new HashSet<int>(); // online: the seats this machine holds
    // Online: players moving seats, by device: they leave and join again next frame in their new seat (MoveToSeat)
    readonly Dictionary<InputDevice, (int seat, bool host)> rejoinSeats = new Dictionary<InputDevice, (int seat, bool host)>();
       
    ///<summary>
    /// OnEnable, where i set event methods
    ///</summary>
    public void OnEnable()
    {
        gameManager.OnSwapPlayerSelect += EnablePlayerSpawn;
        gameManager.OnSwapPlayerSelect += SwapForCharacterSelect;
        // Online or not decides the podiums (the Dispatch room or the booths): player select stands everyone on theirs
        gameManager.OnSwapPlayerSelect += SetAllPlayerSpawn;

        gameManager.OnSwapLoading += DisablePlayerSpawn;

        gameManager.OnSwapStartingCutscene += PlayerUpdateDrivingIndicators;

        gameManager.OnSwapTutorial += SwapForDriving;

        gameManager.OnSwapStartingCutscene += SwapForCutscene;
        gameManager.OnSwapGoldenCutscene += SwapForCutscene;
        gameManager.OnSwapGoldenCutscene += PlayerUpdateDrivingIndicators;

        gameManager.OnSwapFinalPackage += SwapForDriving;

        gameManager.OnSwapResults += DisableReadiedUp;
        gameManager.OnSwapResults += ResetPlayerCanvas;
        gameManager.OnSwapResults += SwapForResults;

        gameManager.OnSwapMenu += SwapForMainMenu;

        // Online the match goes on while paused: a state that takes players out of driving closes the pause menu
        gameManager.StateApplied += ClosePauseForState;
        // Local play: CPU drivers fill the empty seats as the match opens, and go in the menus (LocalBots)
        gameManager.StateApplied += SeatLocalBots;

        // When players confirm load, disable all confirm bools
        sceneManager.OnConfirmToLoad += DisableLoadingConfirmCount;

        // The game joins players itself: controllers on any button, the keyboard on Space or Enter. Only the kept
        // instance: the menu scene's copy, which a return to the menu brings and destroys, mustn't switch joining off
        if (Instance == this)
            PlayerJoiner.Enable(WelcomesJoins, HandOverDevice);
    }

    // Whether a new player may join now (PlayerJoiner.Welcomes): nobody is made mid-match only to be destroyed
    private bool WelcomesJoins()
    {
        return PlayerJoiner.Welcomes(online, allowPlayerSpawn, PlayerCount, roster.LocalCount,
            gameManager != null && gameManager.MainState == GameState.PlayerSelect, OnlineRules.OnePlayerPerMachine);
    }

    // Nobody new is joining and someone used a device nobody has: the one player on this machine takes it up, keyboard to
    // controller or back (playtest, 2026-10-24). With two or more here, whose it is can't be told, so nothing changes
    private void HandOverDevice(InputDevice device, string scheme)
    {
        if (roster.LocalCount != 1)
            return;

        foreach (PlayerSlot slot in roster.LocalPlayers)
        {
            PlayerInput input = slot.Input;
            if (input == null || input.devices.IndexOf(d => d == device) >= 0)
                return;

            // Pairs the device and lets the old one go (an unused device again, which hands it back the same way). The
            // player's prompts follow (ButtonGlyph), and rumble goes to the new pad
            input.SwitchCurrentControlScheme(scheme, device);
            playerGamepads[slot.Index] = device as Gamepad;
            // The scooter's rumble follows (none for a keyboard)
            BallDriving driving = slot.Player != null ? slot.Player.GetComponentInChildren<BallDriving>(true) : null;
            if (driving != null)
                driving.SetGamepad(device as Gamepad);
            UpdateControllerPrompts();
            return;
        }
    }

    private void Start()
    {
        // The scene's PlayerInputManager is enabled by now: it stops joining by itself
        PlayerJoiner.UseManualJoins();
    }

    ///<summary>
    /// OnDisable, where i set event methods
    ///</summary>
    public void OnDisable()
    {
        // First (nothing below can stop it), and only the kept instance (see OnEnable)
        if (Instance == this)
            PlayerJoiner.Disable();

        gameManager.OnSwapPlayerSelect -= EnablePlayerSpawn;
        gameManager.OnSwapPlayerSelect -= SwapForCharacterSelect;
        gameManager.OnSwapPlayerSelect -= SetAllPlayerSpawn;

        gameManager.OnSwapLoading -= DisablePlayerSpawn;

        gameManager.OnSwapStartingCutscene -= PlayerUpdateDrivingIndicators;

        gameManager.OnSwapTutorial -= SwapForDriving;

        gameManager.OnSwapStartingCutscene -= SwapForCutscene;
        gameManager.OnSwapGoldenCutscene -= SwapForCutscene;
        gameManager.OnSwapGoldenCutscene -= PlayerUpdateDrivingIndicators;

        gameManager.OnSwapFinalPackage -= SwapForDriving;

        gameManager.OnSwapResults -= DisableReadiedUp;
        gameManager.OnSwapResults -= ResetPlayerCanvas;
        gameManager.OnSwapResults -= SwapForResults;

        gameManager.OnSwapMenu -= SwapForMainMenu;

        gameManager.StateApplied -= ClosePauseForState;
        gameManager.StateApplied -= SeatLocalBots;

        // When players confirm load, disable all confirm bools
        sceneManager.OnConfirmToLoad -= DisableLoadingConfirmCount;

        // Stops waiting for replacement controllers
        replacementListener?.SetListening(false);
    }

    ///<summary>
    /// Event to add the player references and rename player
    ///</summary>
    public void AddPlayerReference(PlayerInput playerInput)
    {
        // Controllers join on any button and the keyboard only on Space or Enter (PlayerJoiner, so a dev hotkey like F1,
        // which adds a test pad, never brings the keyboard in too). Anything else that arrives here is turned away
        bool keyboardJoin = playerInput.currentControlScheme == KeyboardControls.SCHEME;
        if(playerInput.currentControlScheme != PlayerJoiner.GAMEPAD_SCHEME && !keyboardJoin)
        {
            // Outside a match, tell whoever pressed another key or an unsupported controller why nothing happened
            if (allowPlayerSpawn || PlayerCount == 0)
                ShowUnsupportedDeviceHint(playerInput.devices.Count > 0 ? playerInput.devices[0] : null);

            Destroy(playerInput.gameObject);
            return;
        }

        // Online: a player moving seats joins there; this machine's first player at any time, and more only in player
        // select, which ask the host for a seat (OnlineGame) unless one of this machine's seats is empty
        InputDevice device = playerInput.devices.Count > 0 ? playerInput.devices[0] : null;
        bool moving = online && device != null && rejoinSeats.ContainsKey(device);
        (int seat, bool host) move = moving ? rejoinSeats[device] : (-1, false);
        if (moving)
            rejoinSeats.Remove(device);
        else if (online && roster.LocalCount > 0 && gameManager.MainState != GameState.PlayerSelect)
        {
            Destroy(playerInput.gameObject);
            return;
        }
        else if (online && roster.Count >= Constants.MAX_PLAYERS)
        {
            ControllerPrompts.Instance.ShowHint(JoinRules.FULL, OnlineGame.NOTICE_SECONDS);
            Destroy(playerInput.gameObject);
            return;
        }

        // If player spawn is disabled. Not a player moving down a slot on the title screen (CompactLocalSeats): with two
        // or more moving, every one after the first was destroyed here and gone from the couch
        bool rejoining = device != null && rejoinSeats.ContainsKey(device);
        if(!online && allowPlayerSpawn == false && PlayerCount >= 1 && !rejoining)
        {

            Destroy(playerInput.gameObject);
            return;
        }


        // Online, the menu player moving seats is away for a frame: a controller joining then isn't a second one
        bool isFirstPlayer = moving ? move.host : online ? roster.LocalCount == 0 && !MenuPlayerMoving() : PlayerCount == 0;

        // Takes the lowest free slot. Online: the seat it moves to, else an empty seat this machine holds, else the lowest
        // free slot, unseated
        PlayerSlot slot;
        if (!online)
            slot = roster.JoinLocal(playerInput);
        else
        {
            int seat = !moving ? EmptyHeldSeat() : move.seat >= 0 ? move.seat : FreeUnheldSlot();
            slot = (seat >= 0 ? roster.JoinLocalAt(playerInput, seat) : null) ?? roster.JoinLocal(playerInput);
        }
        if (slot == null)
        {
            Destroy(playerInput.gameObject);
            return;
        }

        // Whoever plays in a seat gets that seat's rebound controls (a seat move joins again, so it lands here too)
        BindingStore.Current.Apply(slot.Index + 1, playerInput.actions.FindActionMap(BindingStore.PLAYER_MAP));
        // Its menus' hand-lettered words and placed texts follow the language (they arrive with the player, after the scene)
        DrawnWords.SwapUnder(playerInput.gameObject);
        // Its menus' drawn button prompts follow its device (they arrive with the player, after the scene)
        ButtonGlyphs.AttachUnder(playerInput.gameObject);

        if (isFirstPlayer)
        {
            MenuInteractions menus = playerInput.gameObject.GetComponent<PlayerUIHandler>().menuInteractions;
            menus.hostPlayer = true;

            // Online, this machine's player can arrive (or move seats) while the host is in player select
            if (online && gameManager.MainState == GameState.PlayerSelect)
                menus.SwapToPlayerSelect();
            else
            {
                menus.SwapMenuType(MenuType.MainMenu);
                MainMenu.Instance.Player1ControllerConnected(playerInput);
            }
        }
        else
        {
            playerInput.gameObject.GetComponent<PlayerUIHandler>().menuInteractions.SwapToPlayerSelect();
        }

        GameObject ColliderObject = playerInput.gameObject.GetComponentInChildren<SphereCollider>().gameObject;
        BallDriving ballDriving = playerInput.gameObject.GetComponentInChildren<BallDriving>();
        Camera baseCam = playerInput.camera;
        PlayerCameraResizer playerCameraResizer = playerInput.gameObject.GetComponentInChildren<PlayerCameraResizer>();

        int nextFillSlot = slot.Index + 1;
        slot.Company = companies[slot.Index];
        // Offline every player starts a different ghost colour (playtest, 2026-12-19: all purple, nobody told apart)
        if (!online)
            playerInput.gameObject.GetComponent<PlayerUIHandler>().menuInteractions.StartLook(slot.Index);

        // Update tag of player
        switch (nextFillSlot)
        {
            case 1:
                ColliderObject.layer = 10; // Player 1;
                ballDriving.playerIndex = 1;
                baseCam.cullingMask |= (1 << 10);
                playerCameraResizer.PlayerRenderCamera.targetTexture = playerRenderTextures[0];
                playerGamepads[0] = playerInput.GetDevice<Gamepad>();
                break;
            case 2:
                ColliderObject.layer = 11; // Player 2;
                ballDriving.playerIndex = 2;
                baseCam.cullingMask |= (1 << 11);
                playerCameraResizer.PlayerRenderCamera.targetTexture = playerRenderTextures[1];
                playerGamepads[1] = playerInput.GetDevice<Gamepad>();
                break;
            case 3:
                ColliderObject.layer = 12; // Player 3;
                ballDriving.playerIndex = 3;
                baseCam.cullingMask |= (1 << 12);
                playerCameraResizer.PlayerRenderCamera.targetTexture = playerRenderTextures[2];
                playerGamepads[2] = playerInput.GetDevice<Gamepad>();
                break;
            case 4:
                ColliderObject.layer = 13; // Player 4;
                ballDriving.playerIndex = 4;
                baseCam.cullingMask |= (1 << 13);
                playerCameraResizer.PlayerRenderCamera.targetTexture = playerRenderTextures[3];
                playerGamepads[3] = playerInput.GetDevice<Gamepad>();
                break;
        }

        playerCameraResizer.InitalizeCompanyScooter(slot.Company);

        // Updates the main virtual camera based on the player number
        playerCameraResizer.UpdateMainVirtualCameras(nextFillSlot);

        // Updates the icon virtual cameras based on the player number
        playerCameraResizer.UpdateIconVirtualCameras(nextFillSlot);

        // Relocates the customization menu based on player number
        playerCameraResizer.RelocateCustomizationMenu(nextFillSlot);

        // Update the naming scheme of the input reciever
        playerInput.gameObject.name = "P" + nextFillSlot.ToString();
        // Its scooter's top object (PlayerAvatar) gets the same name: the leaderboard and the results screen show it
        ballDriving.transform.parent.name = playerInput.gameObject.name;
        playerInput.gameObject.transform.parent = playerHolder.transform;
        // assign a company to each player
        playerInput.gameObject.GetComponentInChildren<OrderHandler>().CompanyInfo = slot.Company;
        // Its ghost emotes in the match, from what this machine sees (cosmetic). It Materialises as it joins
        PlayerEmotes joined = PlayerEmotes.Attach(playerInput.gameObject);
        if (joined != null)
            joined.Joined();

        // Pauses the match if this player's controller disconnects, and clears the reconnect message when it comes back
        playerInput.deviceLostEvent.AddListener(OnPlayerControllerLost);
        playerInput.deviceRegainedEvent.AddListener(OnPlayerControllerRegained);

        // Updates all the player's cameras due to this new player
        UpdatePlayerCameraRects();

        // Swaps the player's control scheme to UI
        SwapPlayerInputControlSchemeToUI();

        // Sets the player's spawn point above ground on map
        SetAllPlayerSpawn();

        // Unreadys up the player joining, which stops the countdown if it is currently counting
        UnreadyUp(nextFillSlot - 1);

        // Disables text for fillslot text based on player's fill slot
        PlayerSelectCanvas.Instance.TogglePressButtonTexts(nextFillSlot - 1, false);
    }

    ///<summary>
    /// Spawns each player at a set position
    ///</summary>
    public void SetAllPlayerSpawn()
    {
        // Loops for all spawned players
        foreach (PlayerSlot slot in roster.Players)
            PlaceOnPodium(slot);
    }

    ///<summary>
    /// Stands a player's scooter on their slot's podium: online in the Dispatch room, offline in their booth
    ///</summary>
    private void PlaceOnPodium(PlayerSlot slot)
    {
        // The room's seats: wired here, or the Dispatch room's own scene once it's loaded
        GameObject[] room = DispatchRules.RoomSeats(dispatchSeats, DispatchRoom.Current == null ? null : DispatchRoom.Current.Seats);
        Transform podium = DispatchRules.Podium(slot.Index, online, room, menuSpawnPositions).transform;
        Rigidbody ball = slot.Player.GetComponentInChildren<Rigidbody>();

        // Resets the velocity of the players (another machine's scooter is kinematic: nothing to reset)
        if (!ball.isKinematic)
            ball.velocity = Vector3.zero;

        // reset position and rotation of ball and controller
        ball.transform.position = podium.position;
        ball.transform.rotation = podium.rotation;

        BallDriving driving = slot.Player.GetComponentInChildren<BallDriving>(true);
        driving.transform.position = podium.position;
        driving.transform.rotation = podium.rotation;
        SettleModel(driving);
    }

    /// <summary>
    /// The scooter model back at rest: a wheelie or spin cut off at the match's end (its tweens add a tilt and take it
    /// away again) or the last lean left it tilted on the lobby's podium (playtest, 2026-12-11). Rest as the prefab has
    /// it: the model and its wheelie pivot square, the lean holder turned 90 degrees
    /// </summary>
    internal static void SettleModel(BallDriving driving)
    {
        Transform model = driving != null ? driving.ScooterModel : null;
        if (model == null)
            return;
        Transform lean = model.parent;
        Transform wheelie = lean != null ? lean.parent : null;
        model.DOKill();
        model.localRotation = Quaternion.identity;
        if (lean != null)
        {
            lean.DOKill();
            lean.localRotation = Quaternion.Euler(0f, 90f, 0f);
        }
        if (wheelie != null)
        {
            wheelie.DOKill();
            wheelie.localRotation = Quaternion.identity;
        }
        if (driving.ScooterNormal != null)
            driving.ScooterNormal.up = Vector3.up;
    }

    ///<summary>
    /// Updates the camera rects on all players in scenes
    ///</summary>
    private void UpdatePlayerCameraRects()
    {
        // Only players on this machine have a split-screen view (SplitScreenLayout)
        cameraRects = SplitScreenLayout.CalculateRects(roster.LocalCount);

        int cameraRectCounter = 0;

        foreach (PlayerSlot slot in roster.LocalPlayers)
        {
            slot.Input.camera.rect = cameraRects[cameraRectCounter];
            cameraRectCounter++;
        }

        // Each view on this machine pays for shadows and SSAO: 3-4 views get the lighter settings (GraphicsQuality).
        // Only while playing: in edit mode the URP asset is the project's file
        if (Application.isPlaying)
            GraphicsQuality.ApplyFor(roster.LocalCount);
    }

    ///<summary>
    /// Event to remove the player from references
    ///</summary>
    public void RemovePlayerRef(PlayerInput playerInput)
    {
        // If player spawn is disabled
        if (allowPlayerSpawn == false && Constants.SPAWN_MID_MATCH == false)
        {
            return;
        }

        // Online, a player in one of this machine's seats gives it back
        int slot = roster.IndexOf(playerInput);
        bool gaveBack = online && slot >= 0 && onlineSeats.Remove(slot);
        LeaveLocal(playerInput);
        if (gaveBack)
            SeatGivenUp?.Invoke(slot);
    }

    ///<summary>
    /// A player on this machine leaves: their slot is free and their player object goes
    ///</summary>
    private void LeaveLocal(PlayerInput playerInput)
    {
        int position = roster.Leave(playerInput);

        //Enabled text for fillslot text based on player's removed position
        if (position >= 0)
        {
            PlayerSelectCanvas.Instance.TogglePressButtonTexts(position, true);
            // A slot that empties isn't ready
            playerReadyUp[position] = false;
        }

        ScoreManager.Instance.UpdateOrderHandlers(roster);
        
        Destroy(playerInput.gameObject);

        UpdatePlayerCameraRects();

        // A player who leaves while disconnected takes their reconnect message with them, and the others' views moved
        UpdateControllerPrompts();

        CheckReadyUpCount();
    }

    ///<summary>
    /// The results' rematch went on without a player on this machine (they picked Back to lobby, or ran out of time):
    /// their slot is free, their player object goes and the others get the screen. Player select isn't up, so no join
    /// prompt shows. If they were the menus' host (Player 1, who drives the pause menu), the lowest seat left takes it
    /// on. Another machine's seat, or an empty one, is left alone
    ///</summary>
    public void DropSeat(int seat)
    {
        if (seat < 0 || seat >= Constants.MAX_PLAYERS || roster[seat] == null || !roster[seat].IsLocal)
            return;

        PlayerInput input = roster[seat].Input;
        MenuInteractions menus = MenusOf(input);
        bool wasHost = menus != null && menus.hostPlayer;

        roster.Leave(input);
        playerReadyUp[seat] = false;
        if (ScoreManager.Instance != null)
            ScoreManager.Instance.UpdateOrderHandlers(roster);
        Destroy(input.gameObject);
        UpdatePlayerCameraRects();
        UpdateControllerPrompts();

        if (wasHost)
        {
            menus.hostPlayer = false;
            foreach (PlayerSlot left in roster.LocalPlayers)
            {
                MenuInteractions next = MenusOf(left.Input);
                if (next != null)
                    next.hostPlayer = true;
                break;
            }
        }
    }

    static MenuInteractions MenusOf(PlayerInput input)
    {
        PlayerUIHandler ui = input != null ? input.GetComponent<PlayerUIHandler>() : null;
        return ui != null ? ui.menuInteractions : null;
    }

    ///<summary>
    /// Destroys all connected players
    ///</summary>
    public void ClearPlayerArray()
    {
        foreach (PlayerSlot slot in roster.Players)
            Destroy(slot.Player);
        roster.Clear();

        UpdateControllerPrompts();
    }

    ///<summary>
    /// The company a slot plays for
    ///</summary>
    public CompanyInformation CompanyForSlot(int slot)
    {
        return companies[slot];
    }

    ///<summary>
    /// Online: another machine's player takes their seat here. Their scooter (made with RemoteAvatar) stands on the
    /// seat's podium in the seat's company colours, named like a local player. Returns their slot, or null when the seat
    /// is taken
    ///</summary>
    /// <param name="ready">Whether they sit down ready (the host made them ready for an automatic start already under
    /// way): a countdown running goes on</param>
    public PlayerSlot AddRemotePlayer(GameObject avatar, int seat, ulong ownerClientId, bool ready = false)
    {
        PlayerSlot slot = roster.JoinRemoteAt(avatar, ownerClientId, seat);
        if (slot == null)
            return null;

        slot.Company = companies[seat];
        BallDriving ballDriving = avatar.GetComponentInChildren<BallDriving>(true);
        ballDriving.Sphere.layer = 10 + seat; // their ball's player layer, as for a local player
        ballDriving.playerIndex = seat + 1;
        avatar.name = "P" + (seat + 1);
        avatar.transform.SetParent(playerHolder.transform);
        avatar.GetComponentInChildren<OrderHandler>(true).CompanyInfo = slot.Company;
        ScooterLook.ShowCompany(avatar, slot.Company);
        PlaceOnPodium(slot);
        // Its ghost emotes, as for a local player: every machine shows every ghost's (cosmetic). It Materialises as it joins
        PlayerEmotes joined = PlayerEmotes.Attach(avatar);
        if (joined != null)
            joined.Joined();

        // Like a local player joining: their seat isn't ready, which stops the countdown. One made ready already keeps it
        // (set first, so sitting down ready isn't readying up: no ready emote on top of the Materialise)
        playerReadyUp[seat] = ready;
        SetRemoteReady(seat, ready);
        PlayerSelectCanvas.Instance.TogglePressButtonTexts(seat, false);
        return slot;
    }

    ///<summary>
    /// Online, host: seats a CPU driver (BotDriver) in a seat: a full scooter that this machine runs, with no view
    /// (other machines show it as any remote scooter). Returns its slot, or null when the seat is taken
    ///</summary>
    public PlayerSlot AddBotPlayer(GameObject avatar, int seat, ulong hostClientId)
    {
        PlayerSlot slot = roster.JoinBotAt(avatar, hostClientId, seat);
        if (slot == null)
            return null;

        slot.Company = companies[seat];
        BallDriving ballDriving = avatar.GetComponentInChildren<BallDriving>(true);
        ballDriving.Sphere.layer = 10 + seat;
        ballDriving.playerIndex = seat + 1;
        avatar.name = "P" + (seat + 1) + " CPU";
        avatar.transform.SetParent(playerHolder.transform); // this switches it on, with its seat set
        avatar.GetComponentInChildren<OrderHandler>(true).CompanyInfo = slot.Company;
        ScooterLook.ShowCompany(avatar, slot.Company);
        PlaceOnPodium(slot);
        // Its ghost emotes, as for any player (cosmetic)
        PlayerEmotes.Attach(avatar);
        return slot;
    }

    ///<summary>
    /// Online: another machine's player left. Their seat is free and the ready count is redone
    ///</summary>
    public void RemoveRemotePlayer(int seat)
    {
        PlayerSlot slot = roster[seat];
        if (slot == null || slot.IsLocal)
            return;

        // Their orders go back to the pool first: they'd go with their scooter otherwise
        OrderHandler orders = slot.Player.GetComponentInChildren<OrderHandler>(true);
        if (orders != null)
            orders.ReleaseOrders();

        roster.LeaveSlot(seat);
        playerReadyUp[seat] = false;
        // Player select's join prompts go with the menu scene: mid-match there's no free seat to show
        if (PlayerSelectCanvas.Instance != null)
            PlayerSelectCanvas.Instance.TogglePressButtonTexts(seat, true);
        Destroy(slot.Player);
        ScoreManager.Instance.UpdateOrderHandlers(roster);

        // Only player select counts down to a match. From the loading screen to the opening cutscene everyone is still
        // ready, and a countdown there would start another match
        if (gameManager.MainState == GameState.PlayerSelect)
            CheckReadyUpCount();
    }

    /// <summary>How many seats CPU drivers sit in (online, the host's; offline, LocalBots)</summary>
    public int BotCount
    {
        get
        {
            int bots = 0;
            foreach (PlayerSlot slot in roster.Players)
            {
                if (slot.IsBot)
                    bots++;
            }
            return bots;
        }
    }

    // The players who are people: they confirm the loading screen (CPU drivers sit in a local golden round's load)
    int PeopleCount { get { return PlayerCount - BotCount; } }

    // Local play: CPU drivers fill the empty seats as the match scene opens when the rules' Bots is on, and the menus
    // take them away (playtest, 2026-12-11: local had no bots, whatever the rule said). Online the host seats its own
    void SeatLocalBots(GameState state)
    {
        if (Instance != this || online || GameAuthority.IsOnline)
            return;

        switch (LocalBots.StepFor(state))
        {
            case LocalBots.Step.Fill:
                AddLocalBots(LocalBots.ToAdd(roster.LocalCount, BotCount, HouseRules.Current.Bots));
                break;
            case LocalBots.Step.Clear:
                RemoveLocalBots();
                break;
        }
    }

    ///<summary>
    /// Local play: seats CPU drivers in the lowest empty seats, as the online host does (OnlineGame.SeatHostBots): a full
    /// scooter with a BotDriver at the wheel that waits for the round, no view, pad or menus, no horn gauge or boost
    /// ring, and a colour, hat and name nobody here has. Returns how many were seated
    ///</summary>
    public int AddLocalBots(int count)
    {
        OnlinePrefabs prefabs = count > 0 ? OnlinePrefabs.Load() : null;
        if (prefabs == null || prefabs.RemoteAvatarPrefab == null)
            return 0;

        // Every bot seat, those there and those to come, and the personalities dealt afresh for this match (BotPersonality)
        List<int> botSeats = new List<int>();
        List<int> empty = new List<int>();
        for (int seat = 0; seat < Constants.MAX_PLAYERS; seat++)
        {
            if (roster[seat] == null && empty.Count < count)
                empty.Add(seat);
            else if (roster[seat] != null && roster[seat].IsBot)
                botSeats.Add(seat);
        }
        if (botSeats.Count == 0 || dealtBots == null)
            dealtBots = BotPersonality.NewDeal();
        botSeats.AddRange(empty);

        CustomizationSelector choices = prefabs.LocalPlayerPrefab != null
            ? prefabs.LocalPlayerPrefab.GetComponentInChildren<CustomizationSelector>(true) : null;
        int seated = 0;
        foreach (int seat in empty)
        {
            if (SeatLocalBot(seat, prefabs.RemoteAvatarPrefab, BotPersonality.ForRank(BotPersonality.RankOf(seat, botSeats), dealtBots), choices))
                seated++;
        }
        return seated;
    }

    BotKind[] dealtBots; // this match's personalities by rank (BotPersonality.Deal)

    bool SeatLocalBot(int seat, GameObject avatarPrefab, BotKind kind, CustomizationSelector choices)
    {
        // Built switched off, so nothing starts before its seat is set (AddBotPlayer switches it on)
        GameObject holder = new GameObject("CPU (being built)");
        holder.SetActive(false);
        GameObject avatar = Instantiate(avatarPrefab, holder.transform);
        PlayerSlot slot = AddBotPlayer(avatar, seat, 0);
        Destroy(holder);
        if (slot == null)
        {
            Destroy(avatar);
            return false;
        }

        // No horn gauge, and so nothing to drive its boost ring: a CPU driver has neither
        foreach (PhaseIndicator horns in avatar.GetComponentsInChildren<PhaseIndicator>(true))
            horns.enabled = false;
        foreach (BoostRing ring in avatar.GetComponentsInChildren<BoostRing>(true))
            ring.Hide();
        BallDriving driving = avatar.GetComponentInChildren<BallDriving>(true);
        BotDriver bot = driving.gameObject.AddComponent<BotDriver>();
        bot.OnlyInRound = true; // parked through the cutscene and the people's tutorial
        bot.Kind = kind;
        bot.Drive(driving);

        DressLocalBot(seat, avatar, kind, choices);
        return true;
    }

    // A local CPU driver's colour and hat, from those nobody here wears, and a name that fits its personality and no
    // other bot has
    void DressLocalBot(int seat, GameObject avatar, BotKind kind, CustomizationSelector choices)
    {
        if (choices != null)
        {
            HashSet<int> colours = new HashSet<int>();
            HashSet<int> hats = new HashSet<int>();
            foreach (PlayerSlot local in roster.LocalPlayers)
            {
                PlayerUIHandler ui = local.Input != null ? local.Input.GetComponent<PlayerUIHandler>() : null;
                if (ui == null || ui.customizationSelector == null)
                    continue;
                colours.Add(ui.customizationSelector.ColourIndex);
                hats.Add(ui.customizationSelector.HatIndex);
            }
            foreach (int bot in localBotLooks.Keys)
            {
                if (bot != seat && roster[bot] != null && roster[bot].IsBot)
                {
                    colours.Add(localBotLooks[bot].colour);
                    hats.Add(localBotLooks[bot].hat);
                }
            }

            int colour = LocalBots.FirstUnused(choices.Colours.Count, colours);
            int hat = LocalBots.FirstUnused(choices.Hats.Count, hats);
            localBotLooks[seat] = (colour, hat);
            PlayerColorInformationSO colourLook = OnlineGame.Pick(choices.Colours, colour);
            if (colourLook != null)
                ScooterLook.ShowColour(avatar, colourLook);
            PlayerHatInformationSO hatLook = OnlineGame.Pick(choices.Hats, hat);
            if (hatLook != null)
                ScooterLook.ShowHat(avatar, hatLook);
        }

        List<string> taken = new List<string>(LocalBots.Names);
        LocalBots.Name(seat, BotNames.Pick(kind, taken, UnityEngine.Random.Range(0, int.MaxValue)));
    }

    // Each local bot's colour and hat, by seat
    readonly Dictionary<int, (int colour, int hat)> localBotLooks = new Dictionary<int, (int colour, int hat)>();

    ///<summary>
    /// Local play: every CPU driver leaves its seat (back in the menus). Their orders go back to the pool first
    ///</summary>
    public void RemoveLocalBots()
    {
        for (int seat = 0; seat < Constants.MAX_PLAYERS; seat++)
        {
            PlayerSlot slot = roster[seat];
            if (slot == null || !slot.IsBot)
                continue;
            LocalBots.Forget(seat);
            localBotLooks.Remove(seat);
            RemoveRemotePlayer(seat);
        }
    }

    ///<summary>
    /// Whether a slot's player is ready in player select
    ///</summary>
    public bool IsReady(int slot)
    {
        return playerReadyUp[slot];
    }

    ///<summary>
    /// Online: another machine's player readied up or stopped being ready (they have no menus here)
    ///</summary>
    public void SetRemoteReady(int slot, bool ready)
    {
        bool readied = ready && !playerReadyUp[slot];
        playerReadyUp[slot] = ready;
        // Their ghost warms up as they ready up, here as on their machine (cosmetic)
        if (readied)
            EmoteReadied(slot);
        if (ready)
            CheckReadyUpCount();
        else
            StopReadyUpCountdown();
    }

    ///<summary>
    /// Sets the index player to ready
    ///</summary>
    public void ReadyUp(int playerIndexToReadyUp)
    {
        bool readied = !playerReadyUp[playerIndexToReadyUp];
        playerReadyUp[playerIndexToReadyUp] = true;
        // Their ghost warms up as they ready up (cosmetic; pressing A again isn't readying up again)
        if (readied)
            EmoteReadied(playerIndexToReadyUp);
        roster[playerIndexToReadyUp].Input.GetComponent<PlayerUIHandler>().customizationSelector.SetDisableOptionsCustomization(true);
        CheckReadyUpCount();
    }

    // A seat's ghost readied up: WarmUp or KnuckleCrack (PlayerEmotes)
    void EmoteReadied(int slot)
    {
        PlayerSlot seated = roster[slot];
        PlayerEmotes emotes = seated != null ? PlayerEmotes.Of(seated.Player) : null;
        if (emotes != null)
            emotes.Readied();
    }

    ///<summary>
    /// Sets the index player to unready
    ///</summary>
    public void UnreadyUp(int playerIndexToReadyUp)
    {
        playerReadyUp[playerIndexToReadyUp] = false;
        roster[playerIndexToReadyUp].Input.GetComponent<PlayerUIHandler>().customizationSelector.SetDisableOptionsCustomization(false);
        StopReadyUpCountdown();
    }

    ///<summary>
    /// Online: the session ended. This machine's players stop being ready (their menus show it), so no countdown runs
    /// and they ready up again to start one
    ///</summary>
    public void UnreadyLocalPlayers()
    {
        foreach (PlayerSlot slot in roster.LocalPlayers)
            slot.Input.GetComponent<PlayerUIHandler>().menuInteractions.PlayerUnready();
    }

    ///<summary>
    /// Stops the ready-up countdown if it's counting
    ///</summary>
    private void StopReadyUpCountdown()
    {
        if (readyUpCountdown != null)
        {
            // The lobby's canvas goes with the menu scene: a match already loading has none to stop
            if (PlayerSelectCanvas.Instance != null)
                PlayerSelectCanvas.Instance.StopCountdown();
            StopCoroutine(readyUpCountdown);
            readyUpCountdown = null;
        }
    }

    ///<summary>
    /// Disables all player's bools of readied up
    ///</summary>
    public void DisableReadiedUp()
    {
        for (int i = 0; i < Constants.MAX_PLAYERS; i++)
        {
            playerReadyUp[i] = false;
        }
    }

    ///<summary>
    /// Checks for how many players are readied up
    ///</summary>
    public void CheckReadyUpCount()
    {
        // Resets and loops to count amount of ready ups
        readyUpCounter = 0;
        foreach (bool readyUpValue in playerReadyUp)
        {
            if (readyUpValue)
                readyUpCounter++;
        }

        // Checks if players are greater then 1 and all players are readied up. A public lobby (the matchmaking queue) fills
        // no bots, so it needs two people: the other leaving after everyone was readied must not start a match alone
        if (BotFill.MayStart(readyUpCounter, PlayerCount, PeopleCount, InQueue()))
        {
            if(readyUpCountdown == null)
                readyUpCountdown = StartCoroutine(ReadyUpCountdown());
        }
        else if (InQueue() && PeopleCount < BotFill.MIN_QUEUE_PEOPLE)
            BackToWaiting();
    }

    // Online, in a public lobby (open to anyone, or searching)
    bool InQueue()
    {
        return online && OrderManager.PublicLobby();
    }

    // A public lobby dropped below two people with everyone ready: a countdown stops and whoever is left here is no longer
    // ready (the lobby shows it looking for players again), so a newcomer starts the countdown by readying up themselves
    void BackToWaiting()
    {
        if (readyUpCountdown == null)
            return;

        StopReadyUpCountdown();
        UnreadyLocalPlayers();
    }

    ///<summary>
    /// The countdown ready-up coroutine that begins the game
    ///</summary>
    private IEnumerator ReadyUpCountdown()
    {
        if(PlayerSelectCanvas.Instance != null)
        {
            PlayerSelectCanvas.Instance.BeginCountdown();
        }
        yield return new WaitForSeconds(3f);

        // The queue's last other person left in the final moment: no match to start (the check on leaving may have missed it)
        if (InQueue() && PeopleCount < BotFill.MIN_QUEUE_PEOPLE)
        {
            BackToWaiting();
            yield break;
        }

        OnReadiedUp?.Invoke();
        readyUpCountdown = null;
    }

    ///<summary>
    /// Sets the player index for loading confirm
    ///</summary>
    public void LoadingConfirm(int playerIndexToReadyUp)
    {
        // Does not load confirm platy
        if (SceneFlow.Current.WaitingForConfirm == false)
            return;

        LoadingScreenManager.Instance.ConfirmButton(playerIndexToReadyUp);

        playerLoadingConfirm[playerIndexToReadyUp] = true;
        CheckLoadingConfirmCount();
    }

    ///<summary>
    /// Disables all player's bools of readied up
    ///</summary>
    public void DisableLoadingConfirmCount()
    {
        for (int i = 0; i < Constants.MAX_PLAYERS; i++)
        {
            playerLoadingConfirm[i] = false;
        }
    }

    ///<summary>
    /// Checks for how many players are readied up
    ///</summary>
    public void CheckLoadingConfirmCount()
    {
        // Resets and loops to count amount of ready ups
        readyUpCounter = 0;
        foreach (bool readyUpValue in playerLoadingConfirm)
        {
            if (readyUpValue)
                readyUpCounter++;
        }

        // Every person has confirmed: CPU drivers have no A to press (a local golden round's load)
        if (readyUpCounter >= PeopleCount && PeopleCount >= 1)
        {
            SceneFlow.Current.ConfirmLoad();
        }
        else
        {
            return;
        }
    }

    /// <summary>
    /// Swaps the menu control scheme for all players to main menu
    /// </summary>
    private void SwapForMainMenu()
    {
        SwapPlayerInputControlSchemeToUI();
        ClearFinishPoses();

        SwapMenuTypeForAllPlayers(MenuType.MainMenu);
        CompactLocalSeats();
    }

    /// <summary>
    /// Offline, on the title screen: this machine's players move down to the lowest slots, the menu player first, so Local
    /// Play starts fresh. A player left in the slot an online session gave them (seat 2 = P2) kept it into Local Play, the
    /// first to join there becoming P1 after them (playtest, 2026-12-12). They leave and join again with the same device,
    /// as a seat move does (MoveToSeat)
    /// </summary>
    internal void CompactLocalSeats()
    {
        if (online || roster.LocalCount == 0)
            return;

        List<PlayerSlot> locals = new List<PlayerSlot>(roster.LocalPlayers);
        locals.Sort(MenuPlayerFirst);
        List<int> slots = new List<int>();
        foreach (PlayerSlot local in locals)
            slots.Add(local.Index);
        if (!CouchSeats.NeedsCompacting(slots))
            return;

        foreach (PlayerSlot local in locals)
            StartCoroutine(MoveToSeat(local.Input, -1));
    }

    /// <summary>
    /// Every scooter here stops its results pose (End Status, the podium's victory dance). The results clear them when
    /// their vote ends where it's decided, but not on a joining machine, nor when a player leaves straight for the lobby:
    /// the dances went on in the lobby (playtest, 2026-10-31)
    /// </summary>
    internal void ClearFinishPoses()
    {
        PodiumPerformer.StopAll();
        foreach (PlayerSlot slot in roster.Players)
        {
            OrderHandler orders = slot.Player != null ? slot.Player.GetComponentInChildren<OrderHandler>(true) : null;
            Animator pose = orders != null ? orders.PlayerAnimator : null;
            if (pose != null && pose.runtimeAnimatorController != null)
                pose.SetInteger(HashReference._endStatusFloat, 0);
        }
    }

    /// <summary>
    /// Swaps the menu control scheme for all players to cutscenes
    /// </summary>
    private void SwapForCutscene()
    {
        SwapPlayerInputControlSchemeToUI();

        SwapMenuTypeForAllPlayers(MenuType.Cutscene);
    }

    /// <summary>
    /// Swaps the menu control scheme for all players to character select
    /// </summary>
    private void SwapForCharacterSelect()
    {
        SwapPlayerInputControlSchemeToUI();
        ClearFinishPoses();

        SwapMenuTypeForAllPlayers(MenuType.PlayerSelect);
        // Opened from the title screen, the players already here make their entrance (a join's Materialise)
        if (gameManager != null && LobbyEntranceRules.Enters(gameManager.PreviousState, gameManager.MainState))
            PlayerEmotes.LobbyOpened();
    }

    /// <summary>
    /// Swaps the menu control scheme for all players to results
    /// </summary>
    private void SwapForResults()
    {
        SwapPlayerInputControlSchemeToUI();

        SwapMenuTypeForAllPlayers(MenuType.ResultsMenu);
    }

    /// <summary>
    /// Swaps the menu type for all players
    /// </summary>
    private void SwapMenuTypeForAllPlayers(MenuType menuType)
    {
        foreach (PlayerSlot slot in roster.LocalPlayers)
        {
            slot.Input.GetComponent<PlayerUIHandler>().menuInteractions.SwapMenuType(menuType);

            // If swapping to pause menu, reparent menu ui to game-camera
            if (menuType == MenuType.PauseMenu)
            {
                slot.Input.GetComponent<PlayerCameraResizer>().ReparentMenuCameraStack(true);
            }
            // If swapping to other menu, reparent menu ui to player-camera on main menu
            else if (menuType == MenuType.MainMenu || menuType == MenuType.ResultsMenu)
            {
                slot.Input.GetComponent<PlayerCameraResizer>().ReparentMenuCameraStack(false);
            }
        }
    }

    ///<summary>
    /// Swaps all player's input control schemes to UI
    ///</summary>
    public void SwapPlayerInputControlSchemeToUI()
    {
        foreach (PlayerSlot slot in roster.LocalPlayers)
        {
            slot.Input.GetComponent<PlayerCameraResizer>().SwapCanvas(true);

            slot.Input.actions.FindActionMap("UI").Enable();
            slot.Input.actions.FindActionMap("Player").Disable();
            slot.Input.actions.FindActionMap("Load").Disable();
        }
    }

    ///<summary>
    /// Swaps all player's input control schemes to "Driving" Player movement
    ///</summary>
    public void SwapPlayerInputControlSchemeToDrive()
    {
        foreach (PlayerSlot slot in roster.LocalPlayers)
        {
            slot.Input.GetComponent<PlayerCameraResizer>().SwapCanvas(false);

            slot.Input.actions.FindActionMap("UI").Disable();
            slot.Input.actions.FindActionMap("Player").Enable();
            slot.Input.actions.FindActionMap("Load").Disable();
        }
    }

    ///<summary>
    /// Swaps all player's input control schemes to "NoInput" Player movement
    ///</summary>
    public void SwapPlayerInputControlSchemeToLoad()
    {
        foreach (PlayerSlot slot in roster.LocalPlayers)
        {
            slot.Input.actions.FindActionMap("UI").Disable();
            slot.Input.actions.FindActionMap("Player").Disable();
            slot.Input.actions.FindActionMap("Load").Enable();
        }
    }

    /// <summary>
    /// Swaps the control scheme for all players to driving
    /// </summary>
    private void SwapForDriving()
    {
        StartCoroutine(PlayerMoverCountdown());
    }

    /// <summary>
    /// When the players' 3, 2, 1 hands them the driving controls (Time.time): the CPU drivers wait for it too (BotDriver)
    /// </summary>
    internal static float DrivingFrom;

    /// <summary>The 3, 2, 1 before the players get the driving controls, in seconds</summary>
    internal const float DRIVE_COUNTDOWN = 3f;

    // Time.time starts again with each play: an old countdown's end mustn't hold the bots
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetDrivingFrom()
    {
        DrivingFrom = 0f;
    }

    private IEnumerator PlayerMoverCountdown()
    {
        if (cutsceneManager == null)
            cutsceneManager = CutsceneManager.Instance;

        cutsceneManager.BeginCountdownAnimation();
        DrivingFrom = Time.time + DRIVE_COUNTDOWN;
        // Every ghost revs up for it, twice (cosmetic, on every machine)
        PlayerEmotes.Countdown();

        yield return new WaitForSeconds(DRIVE_COUNTDOWN);

        SwapPlayerInputControlSchemeToDrive();
        SwapMenuTypeForAllPlayers(MenuType.PauseMenu);
    }

    ///<summary>
    /// Enables the ability to spawn players
    ///</summary>
    public void EnablePlayerSpawn() { allowPlayerSpawn = true;}

    ///<summary>
    /// Disables the ability to spawn players
    ///</summary>
    public void DisablePlayerSpawn() { allowPlayerSpawn = false; }

    ///<summary>
    /// Resets player canvas' when loading into scene
    ///</summary>
    public void ResetPlayerCanvas()
    {
        foreach (PlayerSlot slot in roster.LocalPlayers)
            slot.Input.GetComponent<PlayerUIHandler>().MenuCanvas.GetComponent<MenuInteractions>().ResetCanvas();
    }

    ///<summary>
    /// Whether this machine's players have the pause menu open (online the match goes on meanwhile)
    ///</summary>
    public bool IsPaused { get; private set; }

    ///<summary>
    /// Pause was triggered, must pause for all players. Online it's this machine's menu only: the match goes on, and a
    /// hint says what Main Menu does
    ///</summary>
    public void PlayerPause(PlayerInput playerInput)
    {
        SwapPlayerInputControlSchemeToUI();

        GameAuthority.SetTimeScale(0f);
        IsPaused = true;

        string hint = PausePolicy.HintFor(GameAuthority.Role);
        if (hint != null)
            ControllerPrompts.Instance.ShowHint(hint, OnlineGame.NOTICE_SECONDS);

        foreach (PlayerSlot slot in roster.LocalPlayers)
        {
            MenuInteractions menu = slot.Input.GetComponent<PlayerUIHandler>().MenuCanvas.GetComponent<MenuInteractions>();

            // For one who paused
            if (playerInput == slot.Input)
            {
                menu.hostPause = true;
                menu.pauseMenu.OnPause(PauseMenu.PauseType.Host);
            }
            else
            {
                menu.hostPause = false;
                menu.pauseMenu.OnPause(PauseMenu.PauseType.Sub);
            }
        }
    }

    ///<summary>
    /// Tells whoever pressed a keyboard, mouse or unsupported controller that they need a controller
    ///</summary>
    private void ShowUnsupportedDeviceHint(InputDevice device)
    {
        ControllerPrompts.Instance.ShowHint(ControllerPrompts.HintForDevice(device), ControllerPrompts.HINT_SECONDS);
    }

    // A device that can't take over a player whose controller is lost was pressed
    private void ShowReplacementHint(InputDevice device)
    {
        ControllerPrompts.Instance.ShowHint(ControllerPrompts.ReplacementHintForDevice(device), ControllerPrompts.HINT_SECONDS);
    }

    ///<summary>
    /// Pauses for everyone when a player's controller disconnects mid-race, with a player who still has a controller running the pause menu
    ///</summary>
    private void OnPlayerControllerLost(PlayerInput lostPlayer)
    {
        int lostSlot = roster.IndexOf(lostPlayer);
        if (lostSlot < 0)
            return;

        // Shows "reconnect" on their view and lets any controller take their place
        UpdateControllerPrompts();

        MenuInteractions lostPlayerMenu = lostPlayer.gameObject.GetComponent<PlayerUIHandler>().menuInteractions;
        // Paused or not by the pause menu, not by time: online the match goes on while paused
        if (!ControllerDisconnectPolicy.ShouldPause(lostPlayerMenu.curentMenuType == MenuType.PauseMenu, IsPaused))
            return;

        bool[] slotHasController = new bool[Constants.MAX_PLAYERS];
        for (int i = 0; i < slotHasController.Length; i++)
        {
            PlayerSlot slot = roster[i];
            slotHasController[i] = slot != null && slot.IsLocal && !IsMissingController(slot.Input.user);
        }

        int hostSlot = ControllerDisconnectPolicy.PickPauseHost(slotHasController, lostSlot);
        roster[hostSlot].Input.GetComponent<PlayerUIHandler>().menuInteractions.PauseGame(true);
    }

    ///<summary>
    /// Clears the reconnect message when a player's own controller comes back
    ///</summary>
    private void OnPlayerControllerRegained(PlayerInput player)
    {
        UpdateControllerPrompts();
    }

    ///<summary>
    /// A controller nobody was using was pressed while a player's controller is missing: it becomes that player's controller
    ///</summary>
    private void GiveControllerToMissingPlayer(Gamepad gamepad)
    {
        int slot = ControllerDisconnectPolicy.PickSlotForReplacement(SlotsMissingController());
        if (slot < 0)
            return;

        PlayerInput player = roster[slot].Input;

        // Replaces the lost controller too, so it won't also drive this player if it comes back later
        InputUser.PerformPairingWithDevice(gamepad, player.user, InputUserPairingOptions.UnpairCurrentDevicesFromUser);

        // Rumble follows the new controller
        playerGamepads[slot] = gamepad;
        player.GetComponentInChildren<BallDriving>().SetGamepad(gamepad);

        UpdateControllerPrompts();
    }

    ///<summary>
    /// True while a player's controller is lost (unplugged, battery died) and nothing has replaced it. Checks the lost
    /// devices, not hasMissingRequiredDevices: the Input System reports DeviceLost / DeviceRegained before updating that flag
    ///</summary>
    public static bool IsMissingController(InputUser user)
    {
        return user.valid && user.lostDevices.Count > 0;
    }

    ///<summary>
    /// Online: whether a session gave this machine a seat (from the first GiveSeat until GoOffline)
    ///</summary>
    public bool IsOnline { get { return online; } }

    ///<summary>
    /// Online: the seats this machine holds (one per player sharing its screen)
    ///</summary>
    public IReadOnlyCollection<int> OnlineSeats { get { return onlineSeats; } }

    ///<summary>
    /// Online: a player gave back the seat they sat in (B in player select). It isn't held any more when this is raised
    ///</summary>
    public event Action<int> SeatGivenUp;

    ///<summary>
    /// Online: the host gave this machine a seat. This machine's players move into its seats (CouchSeats): they leave and
    /// join again next frame with the same controller, so every slot-bound part (layers, cameras, company, podium) is set
    /// up as for any join. Returns whether the seat is kept: a seat nobody here will sit in is given back by the caller,
    /// except the machine's first (its first player can join later, from the title screen)
    ///</summary>
    public bool GiveSeat(int seat)
    {
        if (seat < 0 || seat >= Constants.MAX_PLAYERS)
            return false;

        bool wasOnline = online;
        online = true;
        onlineSeats.Add(seat);
        // Players already in their seat don't move seats: in player select they still move from the booths to the room
        if (!wasOnline && gameManager != null && gameManager.MainState == GameState.PlayerSelect)
            SetAllPlayerSpawn();
        bool taken = Reseat(seat);
        if (!taken && onlineSeats.Count > 1)
        {
            onlineSeats.Remove(seat);
            return false;
        }
        return true;
    }

    ///<summary>
    /// Online: a seat isn't this machine's any more (the host took it back). Its player, if any, stays where they are,
    /// unseated
    ///</summary>
    public void LoseSeat(int seat)
    {
        onlineSeats.Remove(seat);
    }

    ///<summary>
    /// Offline again: players join as usual
    ///</summary>
    public void GoOffline()
    {
        online = false;
        onlineSeats.Clear();
        rejoinSeats.Clear();
        // Left the session from the title screen's way back: the players' slots start fresh (see CompactLocalSeats)
        if (gameManager != null && gameManager.MainState == GameState.Menu)
            CompactLocalSeats();
    }

    ///<summary>
    /// Online: this machine's players outside the seats it holds (waiting for one). Players moving seats aren't counted
    ///</summary>
    public int UnseatedLocalCount
    {
        get
        {
            int count = 0;
            foreach (PlayerSlot local in roster.LocalPlayers)
            {
                if (!onlineSeats.Contains(local.Index))
                    count++;
            }
            return count;
        }
    }

    ///<summary>
    /// Online: up to count of this machine's unseated players leave (the highest slot first), and hear why. Returns how many
    ///</summary>
    public int TurnAwayUnseated(string reason, int count)
    {
        List<PlayerInput> leaving = new List<PlayerInput>();
        for (int i = Constants.MAX_PLAYERS - 1; i >= 0 && leaving.Count < count; i--)
        {
            PlayerSlot slot = roster[i];
            if (slot != null && slot.IsLocal && !onlineSeats.Contains(i))
                leaving.Add(slot.Input);
        }

        foreach (PlayerInput player in leaving)
            LeaveLocal(player);
        if (leaving.Count > 0)
            ControllerPrompts.Instance.ShowHint(reason, OnlineGame.NOTICE_SECONDS);
        return leaving.Count;
    }

    ///<summary>
    /// Online, one player per machine (OnlineRules): every local player but the menu player leaves, and gives back the seat
    /// they held, as RemovePlayerRef does. Returns how many are left (the menu player: 1, or 0 with nobody here)
    ///</summary>
    public int DropExtraLocalPlayers()
    {
        List<PlayerSlot> locals = new List<PlayerSlot>(roster.LocalPlayers);
        locals.Sort(MenuPlayerFirst);
        for (int i = 1; i < locals.Count; i++)
        {
            int slot = locals[i].Index;
            bool gaveBack = onlineSeats.Remove(slot);
            LeaveLocal(locals[i].Input);
            if (gaveBack)
                SeatGivenUp?.Invoke(slot);
        }
        return roster.LocalCount;
    }

    // Online: one of this machine's seats with nobody in it, or -1
    int EmptyHeldSeat()
    {
        for (int seat = 0; seat < Constants.MAX_PLAYERS; seat++)
        {
            if (onlineSeats.Contains(seat) && roster[seat] == null && !Moving(seat))
                return seat;
        }
        return -1;
    }

    // Online: a free slot that isn't one of this machine's seats (where a player without a seat waits), or -1
    int FreeUnheldSlot()
    {
        for (int slot = 0; slot < Constants.MAX_PLAYERS; slot++)
        {
            if (roster[slot] == null && !onlineSeats.Contains(slot) && !Moving(slot))
                return slot;
        }
        return -1;
    }

    // Whether a player is on their way into a seat
    bool Moving(int seat)
    {
        foreach ((int seat, bool host) move in rejoinSeats.Values)
        {
            if (move.seat == seat)
                return true;
        }
        return false;
    }

    // Moves this machine's players into its seats (CouchSeats.Plan): the menu player first. Returns whether a player will
    // sit in a seat
    bool Reseat(int seat)
    {
        List<PlayerSlot> locals = new List<PlayerSlot>(roster.LocalPlayers);
        locals.Sort(MenuPlayerFirst);
        List<int> slots = new List<int>();
        foreach (PlayerSlot local in locals)
            slots.Add(local.Index);

        // A seat a player is on their way into (they left their old slot this frame) isn't free
        List<int> free = new List<int>();
        foreach (int held in onlineSeats)
        {
            if (!Moving(held))
                free.Add(held);
        }

        int[] targets = CouchSeats.Plan(slots, free);
        bool taken = Moving(seat);
        for (int i = 0; i < locals.Count; i++)
        {
            if (targets[i] == seat)
                taken = true;
            if (targets[i] >= 0 && targets[i] != locals[i].Index)
                StartCoroutine(MoveToSeat(locals[i].Input, targets[i]));
            // A player standing in a seat the menu player takes moves out of it, to wait for their own (-1: unseated)
            else if (targets[i] < 0 && onlineSeats.Contains(locals[i].Index))
                StartCoroutine(MoveToSeat(locals[i].Input, -1));
        }
        return taken;
    }

    static int MenuPlayerFirst(PlayerSlot a, PlayerSlot b)
    {
        bool aHost = IsMenuPlayer(a), bHost = IsMenuPlayer(b);
        if (aHost != bHost)
            return aHost ? -1 : 1;
        return a.Index.CompareTo(b.Index);
    }

    static bool IsMenuPlayer(PlayerSlot slot)
    {
        PlayerUIHandler ui = slot.Input.GetComponent<PlayerUIHandler>();
        return ui != null && ui.menuInteractions.hostPlayer;
    }

    /// <summary>Online: whether a controller's player is on its way to another seat</summary>
    internal bool MovePending(InputDevice device)
    {
        return rejoinSeats.ContainsKey(device);
    }

    // Online: whether this machine's menu player is on its way to another seat
    private bool MenuPlayerMoving()
    {
        foreach ((int seat, bool host) move in rejoinSeats.Values)
        {
            if (move.host)
                return true;
        }
        return false;
    }

    private IEnumerator MoveToSeat(PlayerInput player, int seat)
    {
        // The same controller, or the keyboard, with its own scheme
        string scheme = player.currentControlScheme;
        InputDevice device = player.devices.Count > 0 ? player.devices[0] : null;
        bool host = player.GetComponent<PlayerUIHandler>().menuInteractions.hostPlayer;
        if (device != null)
            rejoinSeats[device] = (seat, host);
        LeaveLocal(player);

        // The old player lets go of the device when it's destroyed, at the end of this frame
        yield return null;

        if (device != null && device.added)
            PlayerInputManager.instance.JoinPlayer(-1, -1, scheme, device);

        // The join took the seat, or failed (PlayerInputManager refused it): either way, the controller's next join is
        // an ordinary one
        if (device != null)
            rejoinSeats.Remove(device);
    }

    ///<summary>
    /// Which joined players have no working controller right now
    ///</summary>
    private bool[] SlotsMissingController()
    {
        bool[] missing = new bool[Constants.MAX_PLAYERS];
        for (int i = 0; i < missing.Length; i++)
        {
            PlayerSlot slot = roster[i];
            missing[i] = slot != null && slot.IsLocal && IsMissingController(slot.Input.user);
        }
        return missing;
    }

    ///<summary>
    /// Shows "reconnect" over every player missing a controller and waits for a controller to replace theirs; clears it all once nobody is missing one
    ///</summary>
    private void UpdateControllerPrompts()
    {
        bool[] missing = SlotsMissingController();
        bool anyMissing = ControllerDisconnectPolicy.PickSlotForReplacement(missing) >= 0;

        // Nothing to show and nothing on screen to hide
        if (!anyMissing && !ControllerPrompts.Exists)
        {
            ReplacementListener.SetListening(false);
            return;
        }

        for (int i = 0; i < missing.Length; i++)
        {
            if (missing[i])
                ControllerPrompts.Instance.ShowReconnect(i, roster[i].Input.camera.rect);
            else
                ControllerPrompts.Instance.HideReconnect(i);
        }

        ReplacementListener.SetListening(anyMissing);
    }

    ///<summary>
    /// Unpause was triggered, must unpause for all players
    ///</summary>
    public void PlayerPlay()
    {
        SwapPlayerInputControlSchemeToDrive();

        GameAuthority.SetTimeScale(1f);

        ClosePause();
    }

    ///<summary>
    /// Online the match goes on while paused: a state that takes players out of driving (a cutscene, the results, loading,
    /// the menus) closes the pause menu. That state's own handlers, which run next, set the controls
    ///</summary>
    private void ClosePauseForState(GameState state)
    {
        if (IsPaused && !PausePolicy.KeepsPause(state))
            ClosePause();
    }

    ///<summary>
    /// Closes every local player's pause menu
    ///</summary>
    private void ClosePause()
    {
        IsPaused = false;

        foreach (PlayerSlot slot in roster.LocalPlayers)
            slot.Input.GetComponent<PlayerUIHandler>().MenuCanvas.GetComponent<MenuInteractions>().pauseMenu.OnPlay();
    }

    /// <summary>
    /// Updates driving indicators for all players
    /// </summary>
    public void PlayerUpdateDrivingIndicators()
    {
        // Every player's scooter carries the indicators that the views on this machine see
        foreach (PlayerSlot slot in roster.Players)
            slot.Player.GetComponentInChildren<DrivingIndicators>().UpdatePlayerReferencesForObjects();
    }

}
