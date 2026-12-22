using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TMPro;
using Udar.SceneManager;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class SceneManager : SingletonMonobehaviour<SceneManager>, ISceneFlow, IMatchLoader
{
    [SerializeField] PlayerInstantiate playerInstantiate;
    public event Action OnReturnToMenu;
    public event Action OnConfirmToLoad;

    [Header("Loading Screen")]
    [SerializeField] bool loadingScreenEnabled;
    [SerializeField] internal bool enableConfirm;
    public bool LoadingScreenEnabled { get { return loadingScreenEnabled; } }
    public bool EnableConfirm { get { return enableConfirm; }}

    [SerializeField] float loadingScreenDelay;
    [SerializeField] Image UIRender;
    Material UIRenderMaterial;
    [SerializeField] Animator loadingScreenAnimation;

    [Header("Leaderboard")]
    [SerializeField] private GameObject leaderboardGO;
    [SerializeField] private TextMeshProUGUI[] playerNames;
    [SerializeField] private TextMeshProUGUI[] playerScores;

    [Header("Scene References")]
    [SerializeField] SceneField PlayerSelectScene;
    [SerializeField] SceneField GameScene;
    [SerializeField] SceneField FinalOrderScene;

    [SerializeField] private Sprite mainTut;
    [SerializeField] private Sprite finalTut;
    [SerializeField] private Image tutorialImage;

    internal AsyncOperation sceneLoad;
    Coroutine sceneLoadCoroutune;
    bool spawnMenuBool;
    int loadingIndex = -1; // the scene the load in progress goes to (-1: none)
    bool holding;          // a held load, from its start until its scene is up
    bool menuAfterLoad;    // the game left for the menu during a held load: the menu follows as soon as its scene is up

    private void Start()
    {
        playerInstantiate = PlayerInstantiate.Instance;
        playerInstantiate.OnReadiedUp += StartMatch;

        OnReturnToMenu += LoadMenuScene;
        OnConfirmToLoad += SwapToSceneAfterConfirm;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += RaiseSceneUp;

        GameManager.Instance.OnSwapMenu += HideLoadingScreen;
        GameManager.Instance.OnSwapPlayerSelect += HideLoadingScreen; // online the menu scene opens on player select
        GameManager.Instance.OnSwapStartingCutscene += HideLoadingScreen;
        GameManager.Instance.OnSwapGoldenCutscene += HideLoadingScreen;
        GameManager.Instance.OnSwapResults += HideLoadingScreen; // no golden round: the golden scene opens on the results
    }

    private void OnDisable()
    {
        playerInstantiate.OnReadiedUp -= StartMatch;
        
        OnReturnToMenu -= LoadMenuScene;
        OnConfirmToLoad -= SwapToSceneAfterConfirm;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= RaiseSceneUp;

        GameManager.Instance.OnSwapMenu -= HideLoadingScreen;
        GameManager.Instance.OnSwapPlayerSelect -= HideLoadingScreen;
        GameManager.Instance.OnSwapStartingCutscene -= HideLoadingScreen;
        GameManager.Instance.OnSwapGoldenCutscene -= HideLoadingScreen;
        GameManager.Instance.OnSwapResults -= HideLoadingScreen;
    }

    public void InvokeMenuSceneEvent() 
    {
        OnReturnToMenu?.Invoke(); 
    }

    // The local scene flow (ISceneFlow): LoadGameScene, LoadFinalOrderScene, ConfirmLoad and OnReturnToMenu are this
    // class's own public members
    void ISceneFlow.ReturnToMenu() { InvokeMenuSceneEvent(); }
    void ISceneFlow.LeaveToMenu() { InvokeMenuSceneEvent(); }

    // A rematch: the same players, a fresh match, no tutorial, and the loading screen shows the match without waiting for A.
    // The pause menu's Restart is one too, from the game scene itself: the scene loads again
    void ISceneFlow.Rematch()
    {
        MatchReset.ForRematch();
        StartGameLoad(false, waitForConfirm: false, reload: true);
    }
    bool ISceneFlow.WaitingForConfirm { get { return enableConfirm; } }

    /// <summary>
    /// Whether the game is on its way back to the menu: a match scene shown only to get there starts nothing
    /// </summary>
    public bool LeavingForMenu { get { return menuAfterLoad || loadingIndex == PlayerSelectScene.BuildIndex; } }

    // Online (IMatchLoader): a match scene loads behind the loading screen and waits for the host to show it
    public event Action HeldSceneReady;
    public event Action SceneUp;

    void IMatchLoader.LoadHeld(MatchScene scene)
    {
        if (scene == MatchScene.Game)
            StartGameLoad(true, reload: GameManager.Instance.MainState == GameState.Results);
        else
            StartFinalOrderLoad(true);
    }

    void IMatchLoader.ShowHeld()
    {
        ConfirmLoad();
    }

    internal void RaiseSceneUp(Scene scene, LoadSceneMode mode)
    {
        // A scene loaded alongside (the Dispatch room) isn't a scene change: the match flow waits only for its own loads
        if (mode == LoadSceneMode.Additive)
            return;

        if (scene.buildIndex == loadingIndex)
        {
            loadingIndex = -1;
            holding = false;
        }

        // The game left for the menu while this scene loaded: the menu follows at once, before this scene's Start
        if (menuAfterLoad)
        {
            menuAfterLoad = false;
            if (scene.buildIndex != PlayerSelectScene.BuildIndex)
                LoadMenuScene();
        }

        SceneUp?.Invoke();
    }

    ///<summary>
    /// Everyone is ready in player select: the match starts through the scene flow (this loader offline; online, the
    /// online flow)
    ///</summary>
    internal void StartMatch()
    {
        SceneFlow.Current.LoadGameScene();
    }

    ///<summary>
    /// Main method that loads the menu
    ///</summary>
    private void LoadMenuScene()
    {
        // On its way already (the host took everyone back, then left): a second load would wait behind the first for good
        if (loadingIndex == PlayerSelectScene.BuildIndex)
            return;

        // A held load can't be called off: Unity keeps every later load waiting behind it. So its scene shows as soon as
        // it's loaded, starts nothing (LeavingForMenu), and the menu follows (RaiseSceneUp)
        if (holding)
        {
            menuAfterLoad = true;
            if (sceneLoad != null && !sceneLoad.allowSceneActivation)
                ConfirmLoad();
            return;
        }

        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex != PlayerSelectScene.BuildIndex)
        {
            // Stops Corutine
            if(sceneLoadCoroutune != null)
            {
                StopCoroutine(sceneLoadCoroutune);
                sceneLoadCoroutune = null;
            }
            HideLeaderboard();
            tutorialImage.sprite = ControlsScreen(); // change this if we have a different loading screen for after results
            ShowOnView(view => view.ShowPlain());
            ShowLoadingScreen();
            sceneLoadCoroutune = StartCoroutine(LoadSceneAsync(PlayerSelectScene.BuildIndex, loadingScreenDelay, false, true));
        }
    }

    ///<summary>
    /// Main method that loads the game
    ///</summary>
    public void LoadGameScene()
    {
        StartGameLoad(false);
    }

    // Loads the game behind the loading screen: every player presses A to show it, or online the host shows it
    private void StartGameLoad(bool holdForHost, bool waitForConfirm = true, bool reload = false)
    {
        bool inGameScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex == GameScene.BuildIndex;
        if ((reload || !inGameScene) && PlayerInstantiate.Instance.PlayerCount >= 1)
        {
            // Stops Corutine
            if (sceneLoadCoroutune != null)
            {
                StopCoroutine(sceneLoadCoroutune);
                sceneLoadCoroutune = null;
            }

            HideLeaderboard();
            tutorialImage.sprite = ControlsScreen();
            // A rematch (and Restart) shows by itself, with no online minimum: MatchReset.ForRematch has just run
            ShowPreMatch(holdForHost, reload || TutorialManager.SkipNextTutorial);
            ShowLoadingScreen();
            sceneLoadCoroutune = StartCoroutine(LoadSceneAsync(GameScene.BuildIndex, loadingScreenDelay, waitForConfirm, false, holdForHost));
            
            if(OrderManager.Instance != null)
                OrderManager.Instance.ResetForNextGame();
        }
    }

    public void LoadFinalOrderScene()
    {
        StartFinalOrderLoad(false);
    }

    // Loads the golden round's scene the same way as the game
    private void StartFinalOrderLoad(bool holdForHost)
    {
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex != FinalOrderScene.BuildIndex)
        {
            // Stops Corutine
            if (sceneLoadCoroutune != null)
            {
                StopCoroutine(sceneLoadCoroutune);
                sceneLoadCoroutune = null;
            }

            // No golden round (the match rules): no golden-round lesson to read, so nobody waits for A
            bool golden = HouseRules.Playing.GoldenOn;
            if (golden)
                tutorialImage.sprite = finalTut;
            ShowLoadingScreen();
            // Always the golden page (or the leaderboard alone): it replaces a pre-match page still up from the load before
            ShowLeaderboard(holdForHost);
            sceneLoadCoroutune = StartCoroutine(LoadSceneAsync(FinalOrderScene.BuildIndex, loadingScreenDelay, golden, false, holdForHost));
        }
    }

    ///<summary>
    /// Loads the scene async
    ///</summary>
    private IEnumerator LoadSceneAsync(int sceneToLoad, float delayTime, bool waitForConfirm, bool spawnMenu, bool holdForHost = false)
    {
        loadingIndex = sceneToLoad;
        holding = holdForHost;
        sceneLoad = null;

        // Sets gamestate to loading
        GameManager.Instance.SetGameState(GameState.Loading);

        // Sets all players to loading input during loading screen
        playerInstantiate.SwapPlayerInputControlSchemeToLoad();

        // Loads the first scene asynchronously
        AsyncOperation asyncLoad = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(sceneToLoad, LoadSceneMode.Single);
        asyncLoad.allowSceneActivation = false;

        // Wait until the asynchronous scene is allowed to be activated
        while (!asyncLoad.allowSceneActivation)
        {
            if (asyncLoad.progress >= 0.90f)
            {
                sceneLoad = asyncLoad;
                spawnMenuBool = spawnMenu;

                // Online: the host shows the scene once every machine has it loaded. Unless the game is leaving for the
                // menu: then it shows at once, and the menu follows
                if (holdForHost)
                {
                    if (menuAfterLoad)
                        ConfirmLoad();
                    else
                        HeldSceneReady?.Invoke();
                    break;
                }

                // Wait for player confirm
                if (waitForConfirm)
                {
                    // The ready prompt shows as soon as loading is done, but 2 s after the screen covered at the earliest
                    while (loadingScreenEnabled && coveredAt < 0f)
                        yield return null; // the 2 s count from the cover, not from before it
                    float wait = LoadingTiming.PromptWait(SecondsCovered);
                    if (wait > 0f)
                        yield return new WaitForSecondsRealtime(wait);
                    // Sets up the loading scene with the amount of players
                    LoadingScreenManager.Instance.InitalizeButtonGameobjects(PlayerInstantiate.Instance.Roster);
                    enableConfirm = true;
                    break;
                }
                // Auto Load
                else if (!waitForConfirm)
                {
                    yield return new WaitForSeconds(delayTime);
                    ConfirmLoad();
                }

                break;
            }
            yield return null;
        }
    }

    public void ConfirmLoad()
    {
        enableConfirm = false;
        OnConfirmToLoad?.Invoke();
    }

    ///<summary>
    /// After all players are confirmed, swap to scene
    ///</summary>
    public void SwapToSceneAfterConfirm()
    {
        if (sceneLoad == null)
            return;

        // The loading screen covers the lobby first: a fast load used to switch scenes under the screen's wipe, so the
        // lobby showed before the loading screen did (playtest, 2026-12-12)
        if (!screenCovered)
        {
            if (!waitingToActivate)
                StartCoroutine(ActivateWhenCovered());
            return;
        }

        sceneLoad.allowSceneActivation = true;

        if (spawnMenuBool)
        {
            // Once menu scene is loaded, set players to spawn, if there are any
            playerInstantiate.SetAllPlayerSpawn();
        }

        // Resets button objects after scene swaps
        StartCoroutine(LoadingScreenManager.Instance.DisableButtonGameobjects());
    }

    bool screenCovered = true; // the loading screen has finished covering what's behind it (true while none is showing)
    bool waitingToActivate;

    IEnumerator ActivateWhenCovered()
    {
        waitingToActivate = true;
        while (!screenCovered)
            yield return null;
        waitingToActivate = false;
        SwapToSceneAfterConfirm();
    }

    Canvas loadingCanvas;

    // The loading canvas, found even while it is inactive (Graphic.canvas is null then); cached once found
    Canvas LoadingCanvas()
    {
        if (loadingCanvas == null && tutorialImage != null)
            loadingCanvas = tutorialImage.GetComponentInParent<Canvas>(true);
        return loadingCanvas;
    }

    // The page already built on the loading canvas, or null (clearing never builds one)
    LoadingScreenView ExistingView()
    {
        Canvas canvas = LoadingCanvas();
        return canvas != null ? LoadingScreenView.Existing(canvas) : null;
    }

    // The live loading screen on the loading canvas (the old picture's): built the first time it's asked for
    // With no loading canvas to build on there is no live page (null): the old picture shows and the load goes on
    // A failure in the page's code is logged and the screen falls back to the old picture: the scene load always goes on
    void ShowOnView(Action<LoadingScreenView> show)
    {
        Canvas canvas = LoadingCanvas();
        if (canvas == null)
            return;
        LoadingScreenView.Guarded(canvas, view =>
        {
            view.SecondsCovered = () => SecondsCovered;
            show(view);
        });
    }

    // The page before a match, from the rules it will play by: on an online client the host's shared ones, as the lobby
    // card shows them (HouseRules.Playing is still the last match's during the first load). Online loads are the held ones
    void ShowPreMatch(bool online, bool rematch)
    {
        OnlineGame shared = OnlineGame.Playing;
        bool client = GameAuthority.IsOnline && GameAuthority.Role != NetworkRole.Host;
        ShowOnView(view =>
        {
            HouseRules rules = LoadingRules.ForPreMatch(client, shared != null ? shared.SharedRules : null, HouseRules.Current, OrderManager.PublicLobby());
            view.ShowPreMatch(LoadingContent.PreMatch(rules), PlayerInstantiate.Instance.Roster, online, rematch);
        });
    }

    const string KEYBOARD_SCREEN = "Loading/DOA_LoadingScreen_Keyboard"; // tools/loading-keyboard-art.py
    Sprite keyboardTut;

    // The controls the loading screen shows: the keyboard's when every player here is on one, else the controller's
    // (playtest, 2026-10-24: it showed a controller to keyboard players)
    Sprite ControlsScreen()
    {
        List<string> schemes = new List<string>();
        if (PlayerInstantiate.Instance != null)
        {
            foreach (PlayerSlot slot in PlayerInstantiate.Instance.Roster.LocalPlayers)
                schemes.Add(slot.Input != null ? slot.Input.currentControlScheme : null);
        }
        if (!AllOnKeyboard(schemes))
            return mainTut;

        if (keyboardTut == null)
            keyboardTut = Resources.Load<Sprite>(KEYBOARD_SCREEN);
        return keyboardTut != null ? keyboardTut : mainTut;
    }

    /// <summary>Whether every player here plays on a keyboard (their control schemes), and there's at least one</summary>
    public static bool AllOnKeyboard(IEnumerable<string> schemes)
    {
        bool any = false;
        foreach (string scheme in schemes)
        {
            if (scheme != KeyboardControls.SCHEME)
                return false;
            any = true;
        }
        return any;
    }

    private void ShowLoadingScreen()
    {
        // Checks if loading screen is set, if is, return
        if (loadingScreenEnabled == true)
            return;

        // Sets loading screen to true
        loadingScreenEnabled = true;

        // Caches screen material
        UIRenderMaterial = new Material(UIRender.material);
        UIRender.material = UIRenderMaterial;

        LoadIn();
        loadingScreenAnimation.SetTrigger("LoadIn");
    }

    // The golden round's page on the live loading screen: its rule tiles and a leaderboard of every player (the old text rows
    // stay hidden), or the leaderboard alone when the match has no golden round. The ready prompt is the player strip's
    private void ShowLeaderboard(bool online)
    {
        ShowOnView(view =>
        {
        HouseRules rules = HouseRules.Playing;
        PlayerRoster roster = PlayerInstantiate.Instance != null ? PlayerInstantiate.Instance.Roster : null;
        // A missing roster or score manager is an empty leaderboard, still a page: the load goes on
        var players = LoadingLeaderboardRules.Players(roster != null ? roster.Players.Select(slot => slot.Index) : null,
            seat =>
            {
                OrderHandler handler = ScoreManager.Instance != null ? ScoreManager.Instance.GetHandlerOfIndex(seat) : null;
                return handler != null ? (handler.Placement, handler.Score) : ((int, int)?)null;
            },
            Scoreboard.ShownName);
        List<LeaderRow> rows = LoadingLeaderboardRules.Rows(players, rules.Mode);
        view.ShowGolden(LoadingContent.Golden(rules), rows, roster, online);
        });
    }

    private void HideLeaderboard()
    {
        for (int i=0;i<playerNames.Length;i++)
        {
            playerNames[i].gameObject.SetActive(false);
            playerScores[i].gameObject.SetActive(false);
        }
        leaderboardGO.SetActive(false);

        // The live page's leaderboard gives its portraits back; the next page replaces the rest
        try
        {
            LoadingScreenView view = ExistingView();
            if (view != null)
                view.Leaderboard.Clear();
        }
        catch (Exception e)
        {
            Debug.LogException(e); // the load goes on
        }
    }

    private void HideLoadingScreen()
    {
        // Checks if loading screen is not set, if is, return
        if(loadingScreenEnabled == false) 
            return;

        loadingScreenEnabled = false;
        LoadOut();
        loadingScreenAnimation.SetTrigger("LoadOut");
    }

    void LoadIn() { screenCovered = false; coveredAt = -1f; StartCoroutine(AnimateMaterial(false)); } // nothing switches scenes until it's covered (SwapToSceneAfterConfirm)
    void LoadOut() { screenCovered = true; coveredAt = -1f; StartCoroutine(AnimateMaterial(true)); }
    const float WIPE_SPEED = 2.5f; // the loading screen's wipe covers in 0.4 s

    private IEnumerator AnimateMaterial(bool type)
    {
        yield return null;

        // Increase value until 1
        if (type)
        {
            float value = 0;

            while(value < 1)
            {
                yield return null;
                value += Time.deltaTime;
                UIRenderMaterial.SetFloat("_Value", value);
            }

            // Gone: the live page stops, unless the next load has already put the screen back up
            LoadingScreenView view = ExistingView();
            if (!loadingScreenEnabled && view != null)
            {
                try { view.Clear(); }
                catch (Exception e) { Debug.LogException(e); LoadingScreenView.RestoreOld(view); }
            }
        }
        // Decrease value unitl 0
        else
        {
            float value = 1;

            while (value > 0)
            {
                yield return null;
                value -= Time.unscaledDeltaTime * WIPE_SPEED;
                UIRenderMaterial.SetFloat("_Value", Mathf.Max(value, 0f));
            }
            screenCovered = true;
            coveredAt = Time.unscaledTime;
        }
    }

    float coveredAt = -1f; // unscaled time the cover wipe finished; -1 while uncovered

    /// <summary>Unscaled seconds since the cover wipe finished (0 while uncovered): the loading screen's minimum is counted from it</summary>
    public float SecondsCovered { get { return coveredAt < 0f ? 0f : Time.unscaledTime - coveredAt; } }
}
