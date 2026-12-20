using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public enum MenuType
{
    MainMenu,
    Options,
    Credits,
    PlayerSelect,
    Loading,
    Cutscene,
    PauseMenu,
    ResultsMenu
}

public class MenuInteractions : MonoBehaviour
{
    [Header("Bool Information")]
    public bool hostPlayer;
    [SerializeField] bool readiedUp = false;
    public bool hostPause = false;

    [Header("Object References")]
    [SerializeField] PlayerInput playerInput;
    [SerializeField] PlayerUIHandler uiHandler;
    [SerializeField] InputManager drivingHandler;
    [SerializeField] BallDriving ballDriving;

    [Header("UI References")]
    [SerializeField] CustomizationSelector customizationSelector;
    public PauseMenu pauseMenu;
    [SerializeField] MainMenu mainMenu;
    [SerializeField] OptionsMenu optionsMenu;
    [SerializeField] CreditsMenu creditsMenu;
    [SerializeField] ResultsMenu resultsMenu;
    [SerializeField] internal GameObject readyUpText;
    [SerializeField] TutorialToggle tutorialToggle;

    private SoundPool soundPool;

    // Dispatch (online player select): X opens the customization sliders. Offline it spells the player's name (NameRow)
    NameRow nameRow;

    /// <summary>Local player select's name row (built the first time player select opens offline); null before</summary>
    internal NameRow Names => nameRow;

    // Whether this player is spelling their name: the lobby's other presses wait
    bool Spelling => nameRow != null && nameRow.Editing;

    private readonly DispatchMenu dispatchMenu = new DispatchMenu();

    // F / LB's FIND PLAYERS acts only once held for HoldRule.FIND_HOLD (playtest, 2026-12-12): a tap shows the ring and
    // lets it drain, so nobody starts a search by accident
    private readonly HoldRule findHold = new HoldRule(HoldRule.FIND_HOLD);

    /// <summary>How far through holding FIND PLAYERS this player is, 0 to 1 (the board's ring shows it)</summary>
    internal float FindHoldProgress { get { return findHold.Progress; } }

    // A (Space) readies, or votes to start, only once held for HoldRule.READY_HOLD (playtest, 2026-12-12), with the same
    // ring. Taking a vote back stays a tap
    private readonly HoldRule readyHold = new HoldRule(HoldRule.READY_HOLD);

    /// <summary>How far through holding A to ready (or vote) this player is, 0 to 1 (the board's ring shows it)</summary>
    internal float ReadyHoldProgress { get { return readyHold.Progress; } }

    // The A actions that wait for a hold
    static bool HeldAction(DispatchAction action)
    {
        return action == DispatchAction.Ready || action == DispatchAction.CloseAndReady || action == DispatchAction.Vote;
    }

    /// <summary>On Dispatch, whether this player has the sliders open (the board shows their preview panel then)</summary>
    internal bool DispatchCustomizing { get { return dispatchMenu.Open; } }

    public MenuType curentMenuType;
    private MenuType cache;

    private void Update()
    {
        if(cache != curentMenuType)
        {
            SwapMenuType(curentMenuType);
        }
        TickFindHold(Time.unscaledDeltaTime);
        TickReadyHold(Time.unscaledDeltaTime);
        TickSpin(Time.unscaledDeltaTime);
    }

    ///<summary>
    /// Turns this player's scooter on its podium (LobbySpin): the right stick or Q / E always, and A / D, the left stick and
    /// the d-pad where they don't already scroll the sliders (online with the sliders closed). It stands as the podium
    /// put it (SetAllPlayerSpawn) again whenever the lobby is entered. Offline only the model turns: player select's camera
    /// rides on the scooter, so turning the whole of it swept the light round a ghost that looked still (playtest,
    /// 2026-12-16)
    ///</summary>
    internal void TickSpin(float seconds)
    {
        if (curentMenuType != MenuType.PlayerSelect)
            Unspin();
        if (curentMenuType != MenuType.PlayerSelect || ballDriving == null || playerInput == null || RulesPanel.Showing != null || Spelling)
            return;

        float x = 0f;
        Gamepad pad = playerInput.GetDevice<Gamepad>();
        Keyboard keys = playerInput.GetDevice<Keyboard>();
        bool free = LobbySpin.LeftRightFree(GameAuthority.IsOnline, Switching(), dispatchMenu.Open);
        if (pad != null)
        {
            x += pad.rightStick.x.ReadValue();
            if (free)
                x += pad.leftStick.x.ReadValue() + pad.dpad.x.ReadValue();
        }
        if (keys != null)
        {
            x += (keys.eKey.isPressed ? 1f : 0f) - (keys.qKey.isPressed ? 1f : 0f);
            if (free)
                x += (keys.dKey.isPressed || keys.rightArrowKey.isPressed ? 1f : 0f)
                    - (keys.aKey.isPressed || keys.leftArrowKey.isPressed ? 1f : 0f);
        }

        float degrees = LobbySpin.Degrees(x, seconds);
        if (degrees == 0f)
            return;

        Quaternion turn = Quaternion.AngleAxis(-degrees, Vector3.up);
        if (!GameAuthority.IsOnline && ballDriving.ScooterNormal != null)
        {
            spun = Mathf.Repeat(spun - degrees, 360f);
            return;
        }
        ballDriving.transform.rotation = turn * ballDriving.transform.rotation;
        // The ball it follows stays under it, as the podium placed them together (PlaceOnPodium)
        GameObject sphere = ballDriving.Sphere;
        if (sphere != null)
            sphere.transform.rotation = turn * sphere.transform.rotation;
    }

    float spun; // how far player select's spin has turned the model from its scooter (degrees; offline only)

    // After the scooter's ground check, which lines the model up with the scooter again every physics step
    void LateUpdate()
    {
        if (spun != 0f && ballDriving != null && ballDriving.ScooterNormal != null)
            ballDriving.ScooterNormal.rotation = Quaternion.AngleAxis(spun, Vector3.up) * ballDriving.transform.rotation;
    }

    // Straight again on the way out: nothing else turns the model back until the scooter is on the ground
    void Unspin()
    {
        if (spun == 0f)
            return;
        spun = 0f;
        if (ballDriving != null && ballDriving.ScooterNormal != null)
            ballDriving.ScooterNormal.localRotation = Quaternion.identity;
    }

    ///<summary>
    /// Runs A's hold: once held long enough it readies (closing the sliders first) or votes to start. The hold drops when
    /// A no longer means that (left player select, went offline, a lobby switch, readied another way) or MATCH RULES came up
    ///</summary>
    internal void TickReadyHold(float seconds)
    {
        if (!readyHold.Holding)
            return;
        if (curentMenuType != MenuType.PlayerSelect || !GameAuthority.IsOnline || Switching() || RulesPanel.Showing != null
            || !HeldAction(dispatchMenu.Peek(DispatchButton.South, readiedUp, Searching(), InQueue(), Voted, StartPassed())))
        {
            readyHold.Release();
            return;
        }
        if (!readyHold.Tick(seconds))
            return;

        DispatchBoard.Pressed(DispatchBoard.CLOCK_IN_PROMPT, true);
        switch (dispatchMenu.Press(DispatchButton.South, readiedUp, Searching(), InQueue(), Voted, StartPassed()))
        {
            case DispatchAction.Vote:
                ToggleVote();
                PlayDispatchSound(true);
                break;
            case DispatchAction.CloseAndReady:
                RefreshDispatchSliders();
                PlayerReady(true);
                break;
            case DispatchAction.Ready:
                PlayerReady(true);
                break;
        }
    }

    private void ReadyRelease()
    {
        readyHold.Release();
    }

    ///<summary>
    /// Runs FIND PLAYERS' hold: it looks for players once held long enough. The hold drops when the press no longer means
    /// Find (left player select, went offline, readied, a search began) or MATCH RULES came up
    ///</summary>
    internal void TickFindHold(float seconds)
    {
        if (!findHold.Holding)
            return;
        if (curentMenuType != MenuType.PlayerSelect || !GameAuthority.IsOnline || RulesPanel.Showing != null
            || dispatchMenu.Press(DispatchButton.LeftShoulder, readiedUp, Searching(), InQueue(), Voted, StartPassed()) != DispatchAction.Find)
        {
            findHold.Release();
            return;
        }
        if (!findHold.Tick(seconds))
            return;

        OnlinePlay play = OnlinePlay.Instance;
        if (play != null && play.Match != null && play.Match.Find())
        {
            PlayDispatchSound(true);
            DispatchBoard.Pressed(DispatchBoard.FIND_PROMPT, true);
        }
    }

    private void FindMatchRelease()
    {
        findHold.Release();
    }

    private void OnEnable()
    {
        soundPool = GetComponentInParent<SoundPool>();
        // The menus' presses all play through it (only PlayDispatchSound checks): a player without one is a broken prefab
        if (soundPool == null)
            Debug.LogError("MenuInteractions: no SoundPool above " + name + "; menu presses will throw", this);

        GameManager.Instance.OnSwapPlayerSelect += SwapToPlayerSelect;
        GameManager.Instance.OnSwapOptions += SwapToOptions;
        GameManager.Instance.OnSwapCredits += SwapToCredits;

        GameManager.Instance.OnSwapStartingCutscene += PlayerUnready;

        GameManager.Instance.OnSwapLoading += SwapToLoadingScreen;
    }

    private void OnDisable()
    {
        ClearMenuInputs();

        GameManager.Instance.OnSwapPlayerSelect -= SwapToPlayerSelect;
        GameManager.Instance.OnSwapOptions -= SwapToOptions;
        GameManager.Instance.OnSwapCredits -= SwapToCredits;

        GameManager.Instance.OnSwapStartingCutscene -= PlayerUnready;

        GameManager.Instance.OnSwapLoading -= SwapToLoadingScreen;
    }

    public void SwapToPlayerSelect()
    {
        dispatchMenu.Reset();
        SwapMenuType(MenuType.PlayerSelect);
    }

    public void SwapToOptions()
    {
        SwapMenuType(MenuType.Options);
    }

    public void SwapToCredits()
    {
        SwapMenuType(MenuType.Credits);
    }

    public void SwapToLoadingScreen()
    {
        SwapMenuType(MenuType.Loading);
    }

    public void SwapToCutscene()
    {
        SwapMenuType(MenuType.Cutscene);
    }

    public void SwapMenuType(MenuType curentMenuTypePass)
    {
        curentMenuType = curentMenuTypePass;
        cache = curentMenuTypePass;

        ClearMenuInputs();
        switch (curentMenuTypePass)
        {
            case MenuType.MainMenu:
                MainMenuInteractions();
                return;
            case MenuType.Options:
                OptionsInteractions();
                return;
            case MenuType.Credits:
                CreditsInteractions();
                return;
            case MenuType.PlayerSelect:
                CharacterSelectMenuInteractons();
                return;
            case MenuType.Loading:
                LoadingMenuInteractons();
                return;
            case MenuType.Cutscene:
                return;
            case MenuType.PauseMenu:
                PauseMenuInteractons();
                return;
            case MenuType.ResultsMenu:
                ResultsMenuInteractions();
                return;
        }
    }

    private void ClearMenuInputs()
    {
        // MATCH RULES belongs to player select: any other menu closes it
        if (hostPlayer && RulesPanel.Showing != null)
            RulesPanel.Showing.Close();
        customizationSelector.gameObject.SetActive(false);

        uiHandler.SouthFaceEvent.RemoveAllListeners();
        uiHandler.SouthReleaseEvent.RemoveAllListeners();
        readyHold.Release();
        uiHandler.EastFaceEvent.RemoveAllListeners();
        uiHandler.NorthFaceEvent.RemoveAllListeners();
        uiHandler.WestFaceEvent.RemoveAllListeners();
        uiHandler.LeftShoulderEvent.RemoveAllListeners();
        uiHandler.LeftShoulderReleaseEvent.RemoveAllListeners();
        findHold.Release();
        uiHandler.RightShoulderEvent.RemoveAllListeners();

        uiHandler.DownPadEvent.RemoveAllListeners();
        uiHandler.UpPadEvent.RemoveAllListeners();
        uiHandler.RightPadEvent.RemoveAllListeners();
        uiHandler.LeftPadEvent.RemoveAllListeners();

        uiHandler.StartPadEvent.RemoveAllListeners();
        drivingHandler.StartPadEvent.RemoveAllListeners();
    }

    private void MainMenuInteractions()
    {
        // Reference main menu every time we swap
        mainMenu = MainMenu.Instance;

        uiHandler.DownPadEvent.AddListener(MainMenuScrollDown);
        uiHandler.UpPadEvent.AddListener(MainMenuScrollUp);

        uiHandler.SouthFaceEvent.AddListener(MainMenuConfirm);
    }

    private void OptionsInteractions()
    {
        // Reference options menu every time we swap
        optionsMenu = OptionsMenu.Instance;
        if (hostPlayer)
            optionsMenu.Owner = playerInput; // whose controls its Controls page changes

        uiHandler.EastFaceEvent.AddListener(OptionsExit);
        uiHandler.SouthFaceEvent.AddListener(OptionsConfirm);

        uiHandler.DownPadEvent.AddListener(OptionsScrollDown);
        uiHandler.UpPadEvent.AddListener(OptionsScrollUp);
        uiHandler.RightPadEvent.AddListener(OptionsScrollRight);
        uiHandler.LeftPadEvent.AddListener(OptionsScrollLeft);
        uiHandler.LeftShoulderEvent.AddListener(OptionsPreviousPage);
        uiHandler.RightShoulderEvent.AddListener(OptionsNextPage);
    }

    private void CreditsInteractions()
    {
        creditsMenu = CreditsMenu.Instance;

        uiHandler.EastFaceEvent.AddListener(CreditsExit);
    }

    private void CharacterSelectMenuInteractons()
    {

        RefreshDispatchSliders();
        if (!GameAuthority.IsOnline && customizationSelector != null && ballDriving != null)
        {
            if (nameRow == null)
                nameRow = NameRow.Build(customizationSelector.transform, playerInput, () => Mathf.Max(0, ballDriving.playerIndex - 1));
        }

        uiHandler.SouthFaceEvent.AddListener(PlayerReadyButton);
        uiHandler.SouthReleaseEvent.AddListener(ReadyRelease);
        uiHandler.EastFaceEvent.AddListener(PlayerUnreadyDespawnButton);
        uiHandler.NorthFaceEvent.AddListener(PlayOnline);
        uiHandler.WestFaceEvent.AddListener(PlayerCustomize);
        uiHandler.LeftShoulderEvent.AddListener(FindMatchButton);
        uiHandler.LeftShoulderReleaseEvent.AddListener(FindMatchRelease);
        uiHandler.StartPadEvent.AddListener(ToggleRules);

        uiHandler.DownPadEvent.AddListener(CustomizationScrollDownButton);
        uiHandler.UpPadEvent.AddListener(CustomizationScrollUpButton);
        uiHandler.RightPadEvent.AddListener(CustomizationScrollRightButton);
        uiHandler.LeftPadEvent.AddListener(CustomizationScrollLeftButton);
    }

    ///<summary>
    /// Shows the customization sliders by Dispatch's rule: online, only while X has them open. Offline they are always
    /// there. Safe to call any time (no sliders, offline, not in player select)
    ///</summary>
    public void RefreshDispatchSliders()
    {
        if (customizationSelector == null)
            return;

        if (curentMenuType != MenuType.PlayerSelect)
            return;

        customizationSelector.gameObject.SetActive(!(GameAuthority.IsOnline || Switching()) || dispatchMenu.Open);
    }

    // Whether Dispatch is up but the machine isn't online yet: Multiplayer's lobby is still being made, or an invite is
    // moving it into a friend's. A press then readied the player as Local Play would, and its 3 s countdown could start
    // a local match from Dispatch
    private static bool GettingOnline()
    {
        OnlinePlay play = OnlinePlay.Instance;
        return play != null && play.GettingOnline;
    }

    ///<summary>
    /// Whether a lobby switch (Find) has this machine between sessions: offline for a moment, but still in Dispatch. Its
    /// buttons wait meanwhile (X and the shoulders do nothing offline anyway), and B cancels the switch, back to the
    /// player's own lobby or the title screen, so nothing falls through to Local Play
    ///</summary>
    private static bool Switching()
    {
        OnlinePlay play = OnlinePlay.Instance;
        return play != null && play.Match != null && play.Match.Switching;
    }

    ///<summary>
    /// Whether this machine's lobby is an open one, the matchmaking queue (online only)
    ///</summary>
    private static bool InQueue()
    {
        OnlineGame game = OnlineGame.Playing;
        return game != null && game.InQueue;
    }

    ///<summary>
    /// Whether the queue's start has passed (OnlineGame.StartPassed): A clocks in again then, rather than voting
    ///</summary>
    private static bool StartPassed()
    {
        OnlineGame game = OnlineGame.Playing;
        return game != null && game.StartPassed;
    }

    ///<summary>
    /// Whether a search for a match is running on this machine
    ///</summary>
    private static bool Searching()
    {
        OnlinePlay play = OnlinePlay.Instance;
        return play != null && play.Match != null && play.Match.Searching;
    }

    ///<summary>
    /// X in player select: online, opens or closes the sliders, also while voting or looking for players
    ///</summary>
    private void PlayerCustomize(bool button)
    {
        if (RulesTake(null))
            return;
        if (!GameAuthority.IsOnline)
        {
            SpellName();
            return;
        }
        DispatchBoard.Pressed(DispatchBoard.CUSTOMIZE_PROMPT);

        DispatchAction action = dispatchMenu.Press(DispatchButton.West, readiedUp, Searching(), InQueue(), Voted, StartPassed());
        if (action == DispatchAction.None)
            return;

        RefreshDispatchSliders();
        if (action == DispatchAction.OpenSliders)
            customizationSelector.MarkLook();
        else
            ShowOffIfRestyled();
        PlayDispatchSound(action == DispatchAction.OpenSliders);
    }

    ///<summary>
    /// A player joining Local Play starts in their number's ghost colour (CustomizationSelector.StartColour), so no two
    /// start alike
    ///</summary>
    internal void StartLook(int seat)
    {
        if (customizationSelector != null)
            customizationSelector.StartColour(seat);
    }

    ///<summary>
    /// Local X: starts spelling the name, or finishes it on a pad (on a keyboard Q is a letter: Enter finishes). Not once
    /// clocked in
    ///</summary>
    private void SpellName()
    {
        if (nameRow == null || Switching())
            return;
        if (nameRow.Editing)
        {
            if (!nameRow.Typed)
                nameRow.Finish();
            return;
        }
        if (readiedUp)
            return;
        nameRow.Begin(playerInput != null ? playerInput.GetDevice<Keyboard>() : null);
    }

    ///<summary>
    /// The pop-up closed with DONE (X again, or B): the ghost shows off its new look, once, if the colour or hat changed
    /// while it was open. Not on every scroll (playtest, 2026-11-25), and not when A readies from it (the ghost cheers)
    ///</summary>
    private void ShowOffIfRestyled()
    {
        if (customizationSelector.TakeChanged())
            customizationSelector.ShowOff();
    }

    ///<summary>
    /// Left shoulder in player select, online: looks for a match for the host's lobby (Matchmaker.Find), or stops looking
    /// for players while searching or in the queue (the host closes the lobby to anyone again). A client's press then does
    /// nothing (no action, no sound)
    ///</summary>
    private void FindMatchButton(bool button)
    {
        if (Spelling || RulesTake(null))
            return;
        if (!GameAuthority.IsOnline)
            return;

        OnlinePlay play = OnlinePlay.Instance;
        switch (dispatchMenu.Press(DispatchButton.LeftShoulder, readiedUp, Searching(), InQueue(), Voted, StartPassed()))
        {
            case DispatchAction.Find:
                // Held, not tapped: TickFindHold looks for players once it's been held long enough
                if (play != null && play.Match != null)
                {
                    findHold.Press();
                    DispatchBoard.Pressed(DispatchBoard.FIND_PROMPT);
                }
                break;
            case DispatchAction.StopLooking:
                if (play == null || play.Match == null || play.Lobby == null || !play.Lobby.IsHost)
                    break;
                DispatchBoard.Pressed(DispatchBoard.FIND_PROMPT);
                play.Match.Cancel();
                play.Lobby.SetFill(false);
                PlayDispatchSound(false);
                break;
        }
    }

    private void PlayDispatchSound(bool enter)
    {
        if (soundPool == null)
            return;

        if (enter)
            soundPool.PlayEnterUI();
        else
            soundPool.PlayBackUI();
    }

    ///<summary>
    /// A in player select. Online in the queue it votes to start, or takes the vote back, with the sliders left as they
    /// are, until the queue's start has passed: then, as in a friends only lobby, it readies, closing the sliders it readies
    /// from. During a lone host's search (no queue yet) and a lobby switch it does nothing. Online, readying and voting
    /// wait for A to be held (TickReadyHold); taking a vote back is a tap
    ///</summary>
    private void PlayerReadyButton(bool button)
    {
        if (Spelling)
        {
            nameRow.Finish(); // A finishes spelling, and readies on the next press
            return;
        }
        if (RulesTake(CloseRules))
            return;
        if (Switching() || GettingOnline())
            return;

        if (!GameAuthority.IsOnline)
        {
            PlayerReady(button);
            return;
        }
        // The prompt jumps only when A does something (not while readied, nor in a lone host's search)
        DispatchAction action = dispatchMenu.Peek(DispatchButton.South, readiedUp, Searching(), InQueue(), Voted, StartPassed());
        if (action != DispatchAction.None)
            DispatchBoard.Pressed(DispatchBoard.CLOCK_IN_PROMPT);
        if (HeldAction(action))
        {
            readyHold.Press();
            return;
        }
        if (action == DispatchAction.Unvote)
        {
            dispatchMenu.Press(DispatchButton.South, readiedUp, Searching(), InQueue(), Voted, StartPassed());
            ToggleVote();
            PlayDispatchSound(true);
        }
    }

    ///<summary>
    /// Online: readies this player when an open lobby starts by itself, closing the sliders if they're open. It readies
    /// directly rather than as A, so it never touches their vote to start
    ///</summary>
    public void ReadyAsA()
    {
        if (readiedUp)
            return;

        // An open lobby starting by itself readies the host: MATCH RULES, if it's up, closes first
        if (hostPlayer && RulesPanel.Showing != null)
            RulesPanel.Showing.Close();
        if (dispatchMenu.Open)
        {
            dispatchMenu.Reset();
            RefreshDispatchSliders();
        }
        PlayerReady(true);
    }

    ///<summary>
    /// Online: whether this player has voted to start the matchmaking queue (OnlineGame shares it). Separate from ready
    ///</summary>
    public bool Voted { get; private set; }

    ///<summary>
    /// Whether this player is clocked in (ready): B then reads UNREADY, as it does while a vote to start is cast
    ///</summary>
    internal bool ReadiedUp { get { return readiedUp; } }

    ///<summary>
    /// Online: votes to start the queue, or takes the vote back
    ///</summary>
    public void ToggleVote()
    {
        Voted = !Voted;
    }

    ///<summary>
    /// The vote is taken back: this player left their seat, the match started, the session ended, or the lobby stopped
    /// being a queue (OnlineGame)
    ///</summary>
    public void ClearVote()
    {
        Voted = false;
    }

    ///<summary>
    /// B in player select. Online, it closes the sliders first, then unreadies, then leaves. During a lobby switch it
    /// cancels the switch: the player's Find lands them back in their own lobby, hosted again (B again meanwhile does
    /// nothing), and a quiet search again (B says LEAVE) leaves, back to the title screen as a lone host's B does. Never
    /// into Local Play
    ///</summary>
    private void PlayerUnreadyDespawnButton(bool button)
    {
        if (Spelling)
        {
            if (nameRow.Typed)
                nameRow.Delete(); // Backspace
            else
                nameRow.Finish();
            return;
        }
        if (RulesTake(CloseRules))
            return;
        OnlinePlay play = OnlinePlay.Instance;
        if (Switching())
        {
            if (play.Match.BackBetweenSessions())
                PlayDispatchSound(false);
            else if (MainMenu.Instance != null)
                MainMenu.Instance.SwapToMainMenu();
            return;
        }

        if (!GameAuthority.IsOnline)
        {
            // The menu player leaving player select before getting online: an invite's join or switch still under way
            // stops, and a session still connecting is left (playtest, 2026-12-12: it went on, into the friend's session
            // from the title screen)
            if (!readiedUp && hostPlayer && play != null && play.Lobby != null)
            {
                play.Match?.Cancel();
                play.Lobby.Abandon();
            }
            PlayerUnreadyDespawn(button);
            return;
        }

        DispatchBoard.Pressed(DispatchBoard.LEAVE_PROMPT);
        switch (dispatchMenu.Press(DispatchButton.East, readiedUp, Searching(), InQueue(), Voted, StartPassed()))
        {
            case DispatchAction.CancelFind:
                play.Match.Cancel();
                PlayDispatchSound(false);
                break;
            case DispatchAction.CloseSliders:
                RefreshDispatchSliders();
                ShowOffIfRestyled();
                PlayDispatchSound(false);
                break;
            case DispatchAction.Unvote:
                ToggleVote();
                PlayDispatchSound(false);
                break;
            case DispatchAction.Unready:
            case DispatchAction.Leave:
                PlayerUnreadyDespawn(button);
                break;
        }
    }

    ///<summary>
    /// A d-pad press in player select. Offline it always scrolls the sliders; online, only while X has them open. During
    /// a lobby switch, never
    ///</summary>
    private bool DispatchScrolls()
    {
        if (Switching())
            return false;

        return !GameAuthority.IsOnline || dispatchMenu.Press(DispatchButton.Pad, readiedUp) == DispatchAction.Scroll;
    }

    private void CustomizationScrollDownButton(bool button)
    {
        if (Spelling)
        {
            if (!nameRow.Typed) // a keyboard's W A S D are letters then
                nameRow.Change(-1);
            return;
        }
        if (RulesTake(RulesDown))
            return;
        if (DispatchScrolls())
            CustomizationScrollDown(button);
    }

    private void CustomizationScrollUpButton(bool button)
    {
        if (Spelling)
        {
            if (!nameRow.Typed) // a keyboard's W A S D are letters then
                nameRow.Change(1);
            return;
        }
        if (RulesTake(RulesUp))
            return;
        if (DispatchScrolls())
            CustomizationScrollUp(button);
    }

    private void CustomizationScrollRightButton(bool button)
    {
        if (Spelling)
        {
            if (!nameRow.Typed) // a keyboard's W A S D are letters then
                nameRow.Move(1);
            return;
        }
        if (RulesTake(RulesRight))
            return;
        if (DispatchScrolls())
            CustomizationScrollRight(button);
    }

    private void CustomizationScrollLeftButton(bool button)
    {
        if (Spelling)
        {
            if (!nameRow.Typed) // a keyboard's W A S D are letters then
                nameRow.Move(-1);
            return;
        }
        if (RulesTake(RulesLeft))
            return;
        if (DispatchScrolls())
            CustomizationScrollLeft(button);
    }

    private void LoadingMenuInteractons()
    {

        uiHandler.SouthFaceEvent.AddListener(PlayerConfirmLoad);
    }


    private void PauseMenuInteractons()
    {
        pauseMenu.Owner = playerInput; // whose controls its Controls panel edits

        uiHandler.StartPadEvent.AddListener(PlayGame);
        drivingHandler.StartPadEvent.AddListener(PauseGame);

        uiHandler.DownPadEvent.AddListener(PauseScrollDown);
        uiHandler.UpPadEvent.AddListener(PauseScrollUp);

        uiHandler.SouthFaceEvent.AddListener(PauseConfirm);
        uiHandler.EastFaceEvent.AddListener(PauseBack);
    }


    private void ResultsMenuInteractions()
    {

        // Reference main menu every time we swap
        mainMenu = MainMenu.Instance;

        uiHandler.SouthFaceEvent.AddListener(ResultsMenuConfirm);
        uiHandler.EastFaceEvent.AddListener(ResultsMenuBack);
    }

    ///<summary>
    /// Calls method when player wants to ready
    ///</summary>
    private void PlayerReady(bool button)
    {
        if (!readiedUp)
        {
            soundPool.PlayEnterUI();
            // A firm double tap on this player's own pad (playtest, 2026-12-11). Straight to the pad: Rumbler only plays in a match
            Gamepad[] pads = PlayerInstantiate.Instance != null ? PlayerInstantiate.Instance.PlayerGamepads : null;
            int seat = ballDriving.playerIndex - 1;
            if (pads != null && seat >= 0 && seat < pads.Length)
                Haptics.Play(pads[seat], HapticKind.Ready);
        }

        // Readying cheers (PlayerEmotes.Readied): a new look not shown off yet isn't, after it (Dispatch's A from the
        // pop-up, or Local Play's A before the look settled)
        customizationSelector.MarkLook();

        readyUpText.SetActive(true);
        readiedUp = true;

        PlayerInstantiate.Instance.ReadyUp(ballDriving.playerIndex - 1);
        
    }

    ///<summary>
    /// Start (M on a keyboard) in player select: the player who works the menus opens or closes MATCH RULES (offline, or
    /// the online host)
    ///</summary>
    private void ToggleRules(bool button)
    {
        if (Spelling)
        {
            nameRow.Finish();
            return;
        }
        if (!hostPlayer || !GameAuthority.IsAuthority || curentMenuType != MenuType.PlayerSelect)
            return;
        // On a keyboard M opens it. Escape (the same action, the pause key) only closes it
        if (RulesPanel.Showing == null && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            return;

        if (GameAuthority.IsOnline)
            DispatchBoard.Pressed(RulesPrompt.NAME);
        if (RulesPanel.Showing != null)
            RulesPanel.Showing.Close();
        else
            RulesPanel.Instance.Open(HouseRules.Current, OrderManager.PublicLobby());
        soundPool.PlayScrollUI();
    }

    // MATCH RULES takes the menu player's buttons while it's up: the d-pad changes it, A or B close it, the rest wait
    bool RulesTake(System.Action<RulesPanel> press)
    {
        RulesPanel rules = RulesPanel.Showing;
        if (!hostPlayer || rules == null)
            return false;
        if (press != null)
        {
            press(rules);
            soundPool.PlayScrollUI();
        }
        return true;
    }

    static void CloseRules(RulesPanel rules) { rules.Close(); }
    static void RulesUp(RulesPanel rules) { rules.Move(false); }
    static void RulesDown(RulesPanel rules) { rules.Move(true); }
    static void RulesLeft(RulesPanel rules) { rules.Step(false); }
    static void RulesRight(RulesPanel rules) { rules.Step(true); }

    ///<summary>
    /// Y in player select: online, invites friends (Steam's invite window). In a title screen without Online Play,
    /// offline, it goes online (OnlinePlay.YAction)
    ///</summary>
    private void PlayOnline(bool button)
    {
        if (Spelling || RulesTake(null))
            return;
        if (GameAuthority.IsOnline)
            DispatchBoard.Pressed(DispatchBoard.INVITE_PROMPT);
        if (OnlinePlay.Instance != null)
            OnlinePlay.Instance.PressY(MainMenu.Instance != null && MainMenu.Instance.HasOnlineEntry);
    }

    ///<summary>
    /// Calls method when player wants to unready or despawn
    ///</summary>
    private void PlayerUnreadyDespawn(bool button)
    {
        // Despawn
        if (readiedUp == false)
        {
            ClearVote(); // their vote leaves with them

            // Online, this machine's menu player's B leaves the match (the host's ends it for everyone) and goes back to the
            // title screen. Another player here leaves player select, as offline, and gives their seat back
            if (GameAuthority.IsOnline && hostPlayer)
            {
                OnlineGame.LeaveOnline();
                MainMenu.Instance.SwapToMainMenu();
                return;
            }

            if(hostPlayer == false)
            {
                PlayerInstantiate.Instance.RemovePlayerRef(GetComponentInParent<PlayerInput>());
            }
            else
            {
                // Goes back to main menu
                MainMenu.Instance.SwapToMainMenu();
            }
        }
        else
        {
            readyUpText.SetActive(false);
            readiedUp = false;
            PlayerInstantiate.Instance.UnreadyUp(ballDriving.playerIndex - 1);
            soundPool.PlayBackUI();
        }
    }

    ///<summary>
    /// Calls method when player wants to unready
    ///</summary>
    public void PlayerUnready()
    {
        if(readiedUp)
        {
            soundPool.PlayBackUI();
        }

        readyUpText.SetActive(false);
        readiedUp = false;
        PlayerInstantiate.Instance.UnreadyUp(ballDriving.playerIndex - 1);
    }

    ///<summary>
    /// Calls method when player wants to ready
    ///</summary>
    private void PlayerConfirmLoad(bool button)
    {
        // A press while the confirm buttons are up (a flag that stayed set after the first load let later loads' presses
        // through, with the sound, before the buttons showed)
        if (!button || !SceneFlow.Current.WaitingForConfirm)
            return;

        soundPool.PlayEnterUI();
        PlayerInstantiate.Instance.LoadingConfirm(ballDriving.playerIndex - 1);
    }

    ///<summary>
    /// Calls method when player scrolls up on Main Menu
    ///</summary>
    private void MainMenuScrollUp(bool button)
    {
        if (hostPlayer == false)
            return;

        if (mainMenu == null)
            mainMenu = MainMenu.Instance;

        // Scrolls selector up
        mainMenu.ScrollMenu(false);

        soundPool.PlayScrollUI();
    }

    ///<summary>
    /// Calls method when player scrolls down on Main Menu
    ///</summary>
    private void MainMenuScrollDown(bool button)
    {
        if (hostPlayer == false)
            return;

        if (mainMenu == null)
            mainMenu = MainMenu.Instance;

        // Scrolls selector down
        mainMenu.ScrollMenu(true);

        soundPool.PlayScrollUI();
    }

    ///<summary>
    /// Calls method when player confirms on the main menu
    ///</summary>
    private void MainMenuConfirm(bool button)
    {
        if (hostPlayer == false)
            return;

        if (mainMenu == null)
            mainMenu = MainMenu.Instance;

        // Scrolls selector down
        mainMenu.ConfirmMenu();

        soundPool.PlayScrollUI();
    }

    ///<summary>
    /// A on the Options Menu: applies the Resolution row's size (the other rows apply as they change)
    ///</summary>
    private void OptionsConfirm(bool button)
    {
        if (hostPlayer == false)
            return;

        if (optionsMenu == null)
            optionsMenu = OptionsMenu.Instance;

        optionsMenu.Confirm();

        soundPool.PlayScrollUI();
    }

    ///<summary>
    /// Calls method when player scrolls up on Options Menu
    ///</summary>
    private void OptionsScrollUp(bool button)
    {
        if (hostPlayer == false)
            return;

        if (optionsMenu == null)
            optionsMenu = OptionsMenu.Instance;

        // Scrolls selector up
        optionsMenu.ScrollMenuUpDown(false);

        soundPool.PlayScrollUI();
    }

    ///<summary>
    /// Calls method when player scrolls down on Options Menu
    ///</summary>
    private void OptionsScrollDown(bool button)
    {
        if (hostPlayer == false)
            return;

        if (optionsMenu == null)
            optionsMenu = OptionsMenu.Instance;

        // Scrolls selector down
        optionsMenu.ScrollMenuUpDown(true);

        soundPool.PlayScrollUI();
    }

    ///<summary>
    /// Calls method when player scrolls left on options menu
    ///</summary>
    private void OptionsScrollLeft(bool button)
    {
        if (hostPlayer == false)
            return;

        if (optionsMenu == null)
            optionsMenu = OptionsMenu.Instance;

        // Scrolls selector up
        optionsMenu.ScrollMenuLeftRight(false);

        soundPool.PlayScrollUI();
    }

    ///<summary>
    /// Calls method when player scrolls right on options menu
    ///</summary>
    private void OptionsScrollRight(bool button)
    {
        if (hostPlayer == false)
            return;

        if (optionsMenu == null)
            optionsMenu = OptionsMenu.Instance;

        // Scrolls selector down
        optionsMenu.ScrollMenuLeftRight(true);

        soundPool.PlayScrollUI();
    }

    ///<summary>
    /// LB / RB (F / R) on the Options Menu: the previous or next page
    ///</summary>
    private void OptionsPreviousPage(bool button)
    {
        OptionsTurnPage(false);
    }

    private void OptionsNextPage(bool button)
    {
        OptionsTurnPage(true);
    }

    private void OptionsTurnPage(bool right)
    {
        if (hostPlayer == false)
            return;

        if (optionsMenu == null)
            optionsMenu = OptionsMenu.Instance;

        optionsMenu.TurnPage(right);

        soundPool.PlayScrollUI();
    }

    ///<summary>
    /// Calls method when player exits the options menu
    ///</summary>
    private void OptionsExit(bool button)
    {
        if (hostPlayer == false)
            return;

        if (optionsMenu == null)
            optionsMenu = OptionsMenu.Instance;

        // Scrolls selector down
        optionsMenu.ExitMenu();

        soundPool.PlayBackUI();
    }

    ///<summary>
    /// Calls method when player scrolls down on Main Menu
    ///</summary>
    private void CreditsExit(bool button)
    {
        if (hostPlayer == false)
            return;

        if (creditsMenu == null)
            creditsMenu = CreditsMenu.Instance;

        // Scrolls selector down
        creditsMenu.ExitMenu();

        soundPool.PlayBackUI();
    }

    ///<summary>
    /// Every player votes for themselves on the results screen: A is Rematch
    ///</summary>
    private void ResultsMenuConfirm(bool button)
    {
        ResultsVote vote = ResultsVote.Current;
        if (vote == null)
        {
            BackToLocalLobby();
            return;
        }

        vote.Press(ballDriving.playerIndex - 1, true);
        soundPool.PlayEnterUI();
    }

    // A local match's results have no vote: any player's A or B takes everyone back to the lobby, once the scores have been up
    // a moment (ResultsMenu.ConfirmMenu)
    private void BackToLocalLobby()
    {
        if (GameAuthority.IsOnline || ResultsMenu.Instance == null || !ResultsMenu.Instance.canQuit)
            return;
        soundPool.PlayEnterUI();
        ResultsMenu.Instance.ConfirmMenu();
    }

    ///<summary>
    /// B takes this player's Rematch vote back, or takes them out (Back to lobby)
    ///</summary>
    private void ResultsMenuBack(bool button)
    {
        ResultsVote vote = ResultsVote.Current;
        if (vote == null)
        {
            BackToLocalLobby();
            return;
        }

        vote.Press(ballDriving.playerIndex - 1, false);
        soundPool.PlayBackUI();
    }

    ///<summary>
    /// Calls method when player scrolls down on character customization
    ///</summary>
    private void CustomizationScrollDown(bool button)
    {
        // Scrolls selector down
        customizationSelector.SetCustomizationType(true);
        if(!readiedUp)
            soundPool.PlayScrollUI();
    }

    ///<summary>
    /// Calls method when player scrolls up on character customization
    ///</summary>
    private void CustomizationScrollUp(bool button)
    {
        // Scrolls selector up
        customizationSelector.SetCustomizationType(false);
        if(!readiedUp)
            soundPool.PlayScrollUI();
    }

    ///<summary>
    /// Calls method when player scrolls left on character customization
    ///</summary>
    private void CustomizationScrollLeft(bool button)
    {
        // Scrolls selector left
        customizationSelector.SetCustomizationValue(false);
        if(!readiedUp)
            soundPool.PlayScrollUI();
    }

    ///<summary>
    /// Calls method when player scrolls right on character customization
    ///</summary>
    private void CustomizationScrollRight(bool button)
    {
        // Scrolls selector right
        customizationSelector.SetCustomizationValue(true);
        if(!readiedUp)
            soundPool.PlayScrollUI();
    }

    ///<summary>
    /// Calls method when player scrolls up on Pause
    ///</summary>
    private void PauseScrollUp(bool button)
    {
        // The Controls panel takes every button while it's up, whoever's pause it is
        if (pauseMenu.Controls != null)
        {
            pauseMenu.Controls.Move(false);
            soundPool.PlayScrollUI();
            return;
        }
        if (hostPause == false)
            return;

        // Scrolls selector up
        pauseMenu.ScrollMenu(false);

        soundPool.PlayScrollUI();
    }

    ///<summary>
    /// Calls method when player scrolls down on Pause
    ///</summary>
    private void PauseScrollDown(bool button)
    {
        if (pauseMenu.Controls != null)
        {
            pauseMenu.Controls.Move(true);
            soundPool.PlayScrollUI();
            return;
        }
        if (hostPause == false)
            return;

        // Scrolls selector down
        pauseMenu.ScrollMenu(true);

        soundPool.PlayScrollUI();
    }

    ///<summary>
    /// Calls method when player scrolls down on Pause
    ///</summary>
    private void PauseConfirm(bool button)
    {
        if (pauseMenu.Controls != null)
        {
            pauseMenu.Controls.Confirm();
            soundPool.PlayScrollUI();
            return;
        }
        // Another player's pause has one entry: Controls
        if (hostPause == false)
        {
            pauseMenu.OpenControls(playerInput);
            soundPool.PlayScrollUI();
            return;
        }

        // Scrolls selector down
        pauseMenu.ConfirmMenu();

        soundPool.PlayScrollUI();
    }

    ///<summary>
    /// B on Pause: while Restart asks, back to the list
    ///</summary>
    private void PauseBack(bool button)
    {
        if (pauseMenu.Controls != null)
        {
            pauseMenu.ControlsBack();
            soundPool.PlayBackUI();
            return;
        }
        if (hostPause == false || !pauseMenu.Confirming)
            return;

        pauseMenu.Back();

        soundPool.PlayBackUI();
    }

    ///<summary>
    /// Calls method to reset canvas
    ///</summary>
    public void ResetCanvas()
    {
        readyUpText.SetActive(false);
        soundPool.PlayScrollUI();
    }

    public void PlayGame(bool button)
    {
        // Start with this player's Controls panel up closes the panel (and does nothing while it waits for a press)
        if (pauseMenu != null && pauseMenu.Controls != null)
        {
            pauseMenu.CloseControls();
            return;
        }

        SoundManager.Instance.ChangeSnapshot("gameplay");

        PlayerInstantiate.Instance.PlayerPlay();
    }

    public void PauseGame(bool button)
    {
        soundPool.PlayPauseUI();
        SoundManager.Instance.ChangeSnapshot("paused");

        PlayerInstantiate.Instance.PlayerPause(playerInput);
    }

}
