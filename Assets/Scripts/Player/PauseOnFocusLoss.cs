using UnityEngine;

/// <summary>
/// Options, GENERAL, PAUSE ON FOCUS LOSS: with it ON, an offline match opens the pause menu when the game's window loses
/// focus (alt-tab, a click on another window), through the same path as the Start button for the first local player.
/// Never online (the match goes on there), in the menus, a cutscene or the results (PausePolicy.KeepsPause), or when
/// the game is already paused. Made once the first scene has loaded, so no scene needs to contain it
/// </summary>
public class PauseOnFocusLoss : MonoBehaviour
{
    static PauseOnFocusLoss instance;

    /// <summary>The Options pick (saved as the "pausefocus" line)</summary>
    public static bool Enabled { get; set; }

    /// <summary>
    /// Whether losing focus opens the pause menu: the pick is on, the match is offline, it's in a state where players drive,
    /// their pause menu is the one up for input (not in a countdown or the highlight reel), and it isn't paused already
    /// </summary>
    public static bool ShouldPause(bool enabled, bool online, GameState state, bool pauseMenuReady, bool alreadyPaused)
    {
        return enabled && !online && PausePolicy.KeepsPause(state) && pauseMenuReady && !alreadyPaused;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateOnLaunch()
    {
        if (instance != null)
            return;

        GameObject holder = new GameObject(nameof(PauseOnFocusLoss));
        DontDestroyOnLoad(holder);
        instance = holder.AddComponent<PauseOnFocusLoss>();
    }

    void OnEnable()
    {
        Application.focusChanged += OnFocusChanged;
    }

    void OnDisable()
    {
        Application.focusChanged -= OnFocusChanged;
    }

    void OnFocusChanged(bool hasFocus)
    {
        if (hasFocus || !Enabled || GameManager.Instance == null || PlayerInstantiate.Instance == null)
            return;

        MenuInteractions first = null;
        foreach (PlayerSlot slot in PlayerInstantiate.Instance.Roster.LocalPlayers)
        {
            PlayerUIHandler handler = slot.Input != null ? slot.Input.GetComponent<PlayerUIHandler>() : null;
            first = handler != null ? handler.menuInteractions : null;
            break;
        }
        if (first == null)
            return;

        if (ShouldPause(Enabled, GameAuthority.IsOnline, GameManager.Instance.MainState,
                first.curentMenuType == MenuType.PauseMenu && FindObjectOfType<HighlightReel>() == null, PlayerInstantiate.Instance.IsPaused))
            first.PauseGame(true); // the Start button's path: its sound, the paused mix, every local player's menu
    }
}
