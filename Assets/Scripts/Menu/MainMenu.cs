using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;
using UnityEngine.UI;
using DG.Tweening.Core.Easing;

public class MainMenu : SingletonMonobehaviour<MainMenu>, IMouseMenu
{
    GameManager gameManager;

    [Header("Selector Objects")]
    [SerializeField] internal GameObject selector;
    [SerializeField] internal GameObject[] selectorObjects;
    [SerializeField] internal Image menuGhostImage;
    [SerializeField] internal Sprite[] selectorGhostSprites;
    int selectorPos;

    [Header("Canvas Objects")]
    [SerializeField] internal Canvas PlayerSelectCanvas;
    [SerializeField] internal Canvas OptionsCanvas;
    [SerializeField] internal Canvas CreditsCanvas;

    [SerializeField] TMP_Text p1ConnectedController;
    PlayerInstantiate playerInstantiate;

    public void OnEnable()
    {
        gameManager = GameManager.Instance;

        // The menus follow the game state, whoever switched it: online, a client follows the host
        if (gameManager != null)
        {
            gameManager.OnSwapPlayerSelect += ShowPlayerSelect;
            gameManager.OnSwapMenu += ShowTitleScreen;
        }
    }

    internal void OnDisable()
    {
        if (gameManager != null)
        {
            gameManager.OnSwapPlayerSelect -= ShowPlayerSelect;
            gameManager.OnSwapMenu -= ShowTitleScreen;
        }
    }

    /// <summary>Set by a local match's results: the menu scene opens on player select, the lobby, once</summary>
    internal static bool OpenOnLobby;

    public void Start()
    {
        // The menu scene opens on the title screen. Online (after a match) it opens on player select, the lobby, where Y
        // invites and B leaves; on a client the host's state follows instead
        gameManager.SetGameState(GameAuthority.IsOnline ? GameState.PlayerSelect : GameState.Menu);

        // Back from a local match: through the title screen's state, which tidies up after it, and on to the lobby at once,
        // as Local Play's press does
        bool toLobby = OpenOnLobby && !GameAuthority.IsOnline && PlayerInstantiate.Instance != null && PlayerInstantiate.Instance.PlayerCount > 0;
        OpenOnLobby = false;
        if (toLobby)
            SwapToPlayerSelect();

        // The language spoken, as a little flag in the title screen's top-right corner
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas != null)
            LanguageFlag.Create((RectTransform)canvas.transform, Vector2.one, new Vector2(-80f, -60f), TITLE_FLAG_HEIGHT);
    }

    const float TITLE_FLAG_HEIGHT = 56f;

    public void Update()
    {
        if (DevTools.GetKeyDown(KeyCode.L))
        {
            if (playerInstantiate == null)
                playerInstantiate = PlayerInstantiate.Instance;

            playerInstantiate.ClearPlayerArray();
            ScoreManager.Instance.UpdateOrderHandlers(playerInstantiate.Roster);

            p1ConnectedController.text = "";

        }
    }

    IReadOnlyList<RectTransform> IMouseMenu.MouseRows => RowsOf(selectorObjects);
    int IMouseMenu.MouseSelected => selectorPos;
    bool IMouseMenu.MouseRowsSpanTheScreen => false;
    Camera IMouseMenu.MouseCamera => null;

    void IMouseMenu.MouseSelect(int row)
    {
        selectorPos = row;
        if (selectorPos < selectorGhostSprites.Length)
            menuGhostImage.sprite = selectorGhostSprites[selectorPos];
        selector.transform.position = new Vector3(selector.transform.position.x, selectorObjects[selectorPos].transform.position.y, selector.transform.position.z);
    }

    void IMouseMenu.MouseClick(int row, Vector2 point, Camera camera)
    {
        ConfirmMenu();
    }

    void IMouseMenu.MouseBack() { }

    // The mouse (MouseMenus): the entries as rows
    static IReadOnlyList<RectTransform> RowsOf(GameObject[] entries)
    {
        List<RectTransform> rows = new List<RectTransform>();
        if (entries != null)
            foreach (GameObject entry in entries)
                rows.Add(entry != null ? entry.transform as RectTransform : null);
        return rows;
    }

    public void ScrollMenu(bool direction)
    {
        // Positive Scroll
        if (direction)
        {
            if (selectorPos == selectorObjects.Length - 1)
            {
                selectorPos = 0;
            }
            else
            {
                selectorPos = selectorPos + 1;
            }
        }
        // Negative Scroll
        else
        {
            if (selectorPos == 0)
            {
                selectorPos = selectorObjects.Length - 1;
            }
            else
            {
                selectorPos = selectorPos - 1;
            }
        }

        // An entry added to the scene without its ghost sprite keeps the last one
        if (selectorPos < selectorGhostSprites.Length)
            menuGhostImage.sprite = selectorGhostSprites[selectorPos];

        // Updates selector for current slider selected
        selector.transform.position = new Vector3(selector.transform.position.x, selectorObjects[selectorPos].transform.position.y, selector.transform.position.z);
    }

    /// <summary>
    /// Whether the title screen has Online Play: the scene's entries decide it (TitleEntries)
    /// </summary>
    public bool HasOnlineEntry => selectorObjects != null && TitleEntries.HasOnline(selectorObjects.Length);

    /// <summary>The entry the selector is on</summary>
    internal TitleEntry Selected => TitleEntries.At(selectorPos, selectorObjects.Length);

    public void ConfirmMenu()
    {
        Choose(TitleEntries.At(selectorPos, selectorObjects.Length));
    }

    internal void Choose(TitleEntry entry)
    {
        switch (entry)
        {
            case TitleEntry.Local:
                SwapToPlayerSelect();
                break;
            case TitleEntry.Online:
                SwapToOnline();
                break;
            case TitleEntry.Options:
                SwapToOptions();
                break;
            case TitleEntry.Credits:
                SwapToCredits();
                break;
            case TitleEntry.Quit:

            #if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
            #endif
                Application.Quit();
                break;
        }
    }

    public void SwapToPlayerSelect()
    {
        GameManager.Instance.SetGameState(GameState.PlayerSelect);
    }

    /// <summary>
    /// Online Play: player select, then a lobby with Steam's invite window (OnlinePlay). Player select comes first: a
    /// lobby still being made is kept only there. A failure comes back to the title screen
    /// </summary>
    public void SwapToOnline()
    {
        SwapToPlayerSelect();

        if (OnlinePlay.Instance != null)
            OnlinePlay.Instance.StartOnline();
    }

    public void SwapToOptions()
    {
        OptionsCanvas.enabled = true;
        ScreenFade.In(OptionsCanvas);

        GameManager.Instance.SetGameState(GameState.Options);

        OptionsMenu.Instance.UpdateSelectors();

        selectorPos = 0;
        menuGhostImage.sprite = selectorGhostSprites[0];
        // Updates selector for current slider selected
        selector.transform.position = new Vector3(selector.transform.position.x, selectorObjects[selectorPos].transform.position.y, selector.transform.position.z);
    }

    public void SwapToCredits()
    {
        CreditsCanvas.enabled = true;
        ScreenFade.In(CreditsCanvas);

        GameManager.Instance.SetGameState(GameState.Credits);

        CreditsMenu.Instance.BeginCredits();

        selectorPos = 0;
        menuGhostImage.sprite = selectorGhostSprites[0];
        // Updates selector for current slider selected
        selector.transform.position = new Vector3(selector.transform.position.x, selectorObjects[selectorPos].transform.position.y, selector.transform.position.z);
    }

    public void SwapToMainMenu()
    {
        GameManager.Instance.SetGameState(GameState.Menu);
    }

    void ShowPlayerSelect()
    {
        if (!PlayerSelectCanvas.enabled)
            ScreenFade.In(PlayerSelectCanvas);
        PlayerSelectCanvas.enabled = true;
    }

    void ShowTitleScreen()
    {
        bool fromAnother = PlayerSelectCanvas.enabled || OptionsCanvas.enabled || CreditsCanvas.enabled;
        PlayerSelectCanvas.enabled = false;
        OptionsCanvas.enabled = false;
        CreditsCanvas.enabled = false;
        // Back from the online lobby the title screen is simply there (its room was a fade of its own already): fading it in
        // from clear showed what's behind for a moment, the second flash of the trip (playtest, 2026-12-12)
        if (fromAnother && !DispatchBoard.Showing)
            ScreenFade.In(GetComponentInParent<Canvas>());
    }

    public void Player1ControllerConnected(PlayerInput playerInput)
    {
        p1ConnectedController.text = playerInput.devices[0].name;
    }
}
