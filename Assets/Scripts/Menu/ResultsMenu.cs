using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

public class ResultsMenu : SingletonMonobehaviour<ResultsMenu>
{
    [SerializeField] internal TMP_Text[] displayText;
    [SerializeField] Canvas resultsCanvas;

    [SerializeField] private GameObject quitInfo;

    [SerializeField] private Camera cam;
    internal bool canQuit = false;

    [SerializeField] private GameObject wiper;
    [SerializeField] private GameObject canvasElements;
    private Animator transitionAnimator, camAnimator;

    [Tooltip("Basically the length of the camera animation.")]
    [SerializeField] private float timeBeforeUI = 4f;

    private IEnumerator resultsRoutine;
    private bool wiped; // the wipe covers the screen, waiting for the results to clear it

    // The wipe's length: its 0.25 s blend in, then its 1 s cover (Transition.controller, CoverWipe.anim)
    private const float WIPE_SECONDS = 1.25f;
    private ResultsReveal reveal; // the results on a stage, played one player at a time (null: none running)
    private ResultsVoteView returnPrompt; // a local match's A BACK TO LOBBY (built once the results first end)

    private ResultsVote vote; // the rematch vote, opened once the scores are up
    private ResultsAwardsView awards; // the players' cards (picture, name, score, award), shown with the scores
    private Transform portraits;      // the ghost copies the cards' pictures are taken of, far from the city
    private readonly List<GhostPortrait> ghosts = new List<GhostPortrait>();

    private void OnEnable()
    {
        GameManager.Instance.OnSwapResults += InitResults;
        GameManager.Instance.OnFinalOrderDelivered += HideGame;
    }

    private void OnDisable()
    {
        GameManager.Instance.OnSwapResults -= InitResults;
        GameManager.Instance.OnFinalOrderDelivered -= HideGame;
    }

    /// <summary>Whether the results camera shows (tests)</summary>
    internal bool ResultsCameraOn => cam != null && cam.enabled;

    /// <summary>The camera on the podium (tests film through it)</summary>
    internal Camera ResultsCamera => cam;

    /// <summary>The reveal playing on the stage (null: none, or no stage) (tests)</summary>
    internal ResultsReveal Reveal => reveal;

    /// <summary>The players' cards (null until the results first show) (tests)</summary>
    internal ResultsAwardsView Cards => awards;

    /// <summary>Whether the wipe covers the screen, waiting for the results to clear it (tests)</summary>
    internal bool Wiped => wiped;

    /// <summary>
    /// With no golden round, the results in the city the match was played in: the wipe covers the screen, then the
    /// results begin behind it (OrderManager.PostGameClarity)
    /// </summary>
    internal IEnumerator WipeThenResults()
    {
        HideGame();
        yield return new WaitForSeconds(WIPE_SECONDS);
        // Left the match under the wipe (the pause menu's Main Menu or Restart): no results on top of the way out, and
        // the wipe doesn't stay up
        if (!Scoreboard.ShowsIn(GameManager.Instance.MainState))
        {
            wiped = false;
            transitionAnimator.SetTrigger(HashReference._wipeOutTrigger);
            yield break;
        }
        GameManager.Instance.SetGameState(GameState.Results);
    }

    /// <summary>Whether the scores are up (tests)</summary>
    internal bool ScoresShown => canvasElements != null && canvasElements.activeSelf && resultsCanvas.enabled;

    // In Awake, not Start: with no golden round the results can begin the moment this scene does, before its Starts
    // run (and an online client's queued Results state is applied as the scene loads)
    protected override void Awake()
    {
        base.Awake();
        cam.enabled = false;
        transitionAnimator = wiper.GetComponent<Animator>();
        camAnimator = cam.GetComponent<Animator>();
        vote = GetComponent<ResultsVote>();
        if (vote == null)
            vote = gameObject.AddComponent<ResultsVote>();
    }

    private void HideGame()
    {
        canvasElements.SetActive(false);
        resultsCanvas.enabled = true;
        wiper.SetActive(true);
        transitionAnimator.SetTrigger(HashReference._wipeInTrigger);
        wiped = true;
        // A match's hint (Hot Potato's "you're out" as the match ends) would stay over the wipe and the reveal
        if (ControllerPrompts.Exists)
            ControllerPrompts.Instance.HideHint();
    }

    private void InitResults()
    {
        if (resultsRoutine != null)
        {
            StopCoroutine(resultsRoutine);
            resultsRoutine = null;
        }
        resultsRoutine = UpdateResults();
        StartCoroutine(resultsRoutine);
    }

    private IEnumerator UpdateResults()
    {
        // The results again (a client's queued state, a late joiner): the reveal running starts over, nothing doubled
        if (reveal != null)
        {
            StopReveal();
            ClearPortraits();
        }

        // Results that arrive with nothing covering the screen (an online client, whose host played the wipe; a test)
        // play the wipe here first and wait for it to close, so the game never cuts straight to the stage: nothing of
        // the results shows or starts under it. After a load the loading screen covered it; the results again (a
        // client's queued state) are already showing
        if (!wiped && GameManager.Instance.PreviousState != GameState.Loading && GameManager.Instance.PreviousState != GameState.Results)
        {
            HideGame();
            yield return new WaitForSeconds(WIPE_SECONDS);
            if (GameManager.Instance.MainState != GameState.Results)
            {
                // Left the results under the wipe (a rematch, the menus): the wipe opens on what came next, and nothing
                // of the results opens later
                wiped = false;
                transitionAnimator.SetTrigger(HashReference._wipeOutTrigger);
                yield break;
            }
        }
        transitionAnimator.SetTrigger(HashReference._wipeOutTrigger);
        wiped = false;
        cam.enabled = true;

        // On a stage the players are revealed one at a time (ResultsReveal) instead
        ResultsStage stage = ResultsStage.InScene;
        if (stage != null)
        {
            quitInfo.SetActive(false);
            RevealOn(stage);
            yield break;
        }

        camAnimator.SetTrigger(HashReference._startTrigger);
        quitInfo.SetActive(false);

        yield return new WaitForSeconds(timeBeforeUI);
        // Sorted now: a leaver online in the wait rebuilt the list in seat order (ScoreManager.UpdateOrderHandlers)
        ScoreManager.Instance.UpdatePlacement();

        canvasElements.SetActive(true);
        resultsCanvas.enabled = true;
        StartCoroutine(QuitDelay());

        if (awards == null)
            awards = ResultsAwardsView.Build(canvasElements.transform, displayText);
        awards.SetMode(HouseRules.Playing.Mode);

        int players = PlayerInstantiate.Instance.PlayerCount;
        Transform winner = players > 0 ? ScooterOf(ScoreManager.Instance.GetHandlerOfIndex(0)) : null;
        int[] seats = new int[players];
        int[] placements = new int[players];
        for (int i = 0; i < players; i++)
        {
            OrderHandler currHandler = ScoreManager.Instance.GetHandlerOfIndex(i);
            if (currHandler == null)
            {
                seats[i] = -1;
                continue;
            }

            // Their picture, taken before the acts start moving the scooter
            System.Func<Texture> picture = PictureOf(OrderSync.SeatOf(currHandler));

            // The pose of their place, and their acts on the podium (PodiumActs)
            Animator playerAnim = currHandler.PlayerAnimator;
            if (playerAnim != null)
                playerAnim.SetInteger(HashReference._endStatusFloat, PodiumActs.PoseOf(i));
            PodiumPerformer.On(ScooterOf(currHandler), playerAnim, i, players, winner, null);

            seats[i] = OrderSync.SeatOf(currHandler);
            placements[i] = currHandler.Placement;
            if (i < displayText.Length)
            {
                displayText[i].gameObject.SetActive(true);
                displayText[i].text = ScoreText(currHandler.Score, currHandler.Placement);
                awards.ShowPlayer(i, seats[i], currHandler.Placement, seats[i] >= 0 ? Scoreboard.ShownName(seats[i]) : "", displayText[i].text, picture);
            }
        }
        // Whoever stands alone in first wears the crown if everyone votes for a rematch
        RematchCrown.Won(RematchCrown.Winner(seats, placements));
        ShowAwards();
    }

    // The results on the stage: the banner carries the title, every card is filled (pictures taken before anything
    // moves) but held down, and the reveal brings each player up in turn; the prompt opens only when it ends
    private void RevealOn(ResultsStage stage)
    {
        // The handlers in finishing order, their places fresh: a leaver online during this client's own wipe rebuilt the
        // list in seat order (ScoreManager.UpdateOrderHandlers), and everything below reads it
        ScoreManager.Instance.UpdatePlacement();
        canQuit = false;
        canvasElements.SetActive(true);
        resultsCanvas.enabled = true;
        if (awards == null)
            awards = ResultsAwardsView.Build(canvasElements.transform, displayText);
        awards.Hide(); // a second results: every card down again (Hide leaves the awards' hold as it was)
        awards.AwardsHeld = true;
        awards.SetMode(HouseRules.Playing.Mode);
        awards.HideScreenTitle();
        if (returnPrompt != null)
            returnPrompt.gameObject.SetActive(false);

        stage.Open();
        // The match's music fades for the reveal's drum roll as the stage opens, not under the wipe
        if (SoundManager.Instance != null)
            SoundManager.Instance.FadeMatchMusic();
        stage.SetTitle(Loc.Get("results.employee"), Loc.Get(ResultsScoreRules.HeadlineKey(HouseRules.Playing.Mode)));

        int players = PlayerInstantiate.Instance.PlayerCount;
        int[] seats = new int[players];
        int[] placements = new int[players];
        int[] scores = new int[players];
        for (int i = 0; i < players; i++)
        {
            OrderHandler currHandler = ScoreManager.Instance.GetHandlerOfIndex(i);
            if (currHandler == null)
            {
                seats[i] = -1;
                placements[i] = players;
                awards.Prepare(i, -1, players, "", "");
                continue;
            }
            seats[i] = OrderSync.SeatOf(currHandler);
            placements[i] = currHandler.Placement;
            scores[i] = currHandler.Score;
            if (i < displayText.Length)
            {
                displayText[i].text = ScoreText(currHandler.Score, currHandler.Placement);
                awards.Prepare(i, seats[i], currHandler.Placement, seats[i] >= 0 ? Scoreboard.ShownName(seats[i]) : "", displayText[i].text, PictureOf(seats[i]));
            }
        }

        RevealPlan plan = RevealRules.Plan(HouseRules.Playing.Mode, scores, placements);
        // Each card under its ghost: where the reveal says (a finalist's under the ground it stepped forward to until the
        // winner's beat), else under its step
        awards.PlaceUnder(i => i < plan.Spots.Length && seats[i] >= 0
            ? stage.ViewportX(reveal != null ? reveal.CardPoint(i) : stage.StepSpot(plan.Spots[i]), cam.aspect, cam.fieldOfView)
            : (float?)null);
        // Each place's player and ball, held from now: a leaver online rebuilds ScoreManager's list
        System.Func<int, OrderHandler> handlerOf = Held(players, i => ScoreManager.Instance.GetHandlerOfIndex(i));
        System.Func<int, Rigidbody> ballOf = Held(players, i => BallUnder(handlerOf(i)));
        reveal = ResultsReveal.Run(stage, cam, awards, plan, ballOf, place => Arrived(place, players, handlerOf), RevealDone);

        // Whoever stands alone in first wears the crown if everyone votes for a rematch
        RematchCrown.Won(RematchCrown.Winner(seats, placements));
        ShowAwards();
    }

    /// <summary>
    /// Each finishing place's object, taken once now: a lookup that shifts later (a leaver online rebuilds the handlers'
    /// list in seat order, one shorter) can't hand a place someone else's. A destroyed one reads as null
    /// </summary>
    internal static System.Func<int, T> Held<T>(int count, System.Func<int, T> lookup) where T : class
    {
        T[] held = new T[count];
        for (int i = 0; i < count; i++)
            held[i] = lookup(i);
        return i => i >= 0 && i < held.Length && !IsGone(held[i]) ? held[i] : null;
    }

    // Null, or a Unity object since destroyed
    static bool IsGone(object held)
    {
        return held == null || (held is Object unity && unity == null);
    }

    // A player's ball (null: none)
    private static Rigidbody BallUnder(OrderHandler handler)
    {
        if (handler == null || handler.transform.parent == null)
            return null;
        return handler.transform.parent.GetComponentInChildren<Rigidbody>();
    }

    // A ghost has landed on its step: the pose of its place, and its acts on the podium (PodiumActs)
    private static void Arrived(int place, int players, System.Func<int, OrderHandler> handlerOf)
    {
        OrderHandler handler = handlerOf(place);
        if (handler == null)
            return;
        Animator playerAnim = handler.PlayerAnimator;
        if (playerAnim != null)
            playerAnim.SetInteger(HashReference._endStatusFloat, PodiumActs.PoseOf(place));
        Transform winner = ScooterOf(handlerOf(0));
        PodiumPerformer.On(ScooterOf(handler), playerAnim, place, players, winner, null);
    }

    // The reveal has ended: the vote opens (online), or the way back to the lobby (local)
    private void RevealDone()
    {
        canQuit = true;
        if (GameAuthority.IsOnline)
            OpenVote();
        else
        {
            returnPrompt = ResultsVoteView.BuildReturn(canvasElements.transform, displayText); // any player's A or B goes back (MenuInteractions)
            returnPrompt.gameObject.SetActive(true);
        }
    }

    // The reveal ends where it is, every ball given back, and whatever it started stops: the ghosts' acts, the stage
    private void StopReveal()
    {
        if (reveal != null)
            reveal.Stop();
        reveal = null;
        PodiumPerformer.StopAll();
        if (ResultsStage.InScene != null)
            ResultsStage.InScene.Close();
    }

    // A seat's picture for its card: their Steam picture as the scoreboard shows it (asked until Steam has it), or
    // else their ghost in its colour and hat (GhostPortrait)
    private System.Func<Texture> PictureOf(int seat)
    {
        if (seat < 0)
            return null;
        ulong id = Scoreboard.PictureIdOf(seat);
        if (id != 0)
            return () => SteamAvatars.Get(id);

        if (portraits == null)
            portraits = new GameObject("Results Portraits").transform;
        GhostPortrait ghost = GhostPortrait.Of(HighlightReel.Avatar(PlayerInstantiate.Instance.Roster[seat]), seat, portraits);
        if (ghost == null)
            return null;
        ghosts.Add(ghost);
        return () =>
        {
            ghost.Tick();
            return ghost.Texture;
        };
    }

    private void ClearPortraits()
    {
        foreach (GhostPortrait ghost in ghosts)
            ghost.Destroy();
        ghosts.Clear();
        if (portraits != null)
            Destroy(portraits.gameObject);
        portraits = null;
    }

    private void OnDestroy()
    {
        ClearPortraits();
    }

    // A score as its card shows it: the stat the mode is won on (ResultsScoreRules)
    private static string ScoreText(int score, int place)
    {
        return ResultsScoreRules.ScoreText(HouseRules.Playing.Mode, score, place);
    }

    // The scooter's model, which the podium acts move: under the avatar the handler's Control sits in
    private static Transform ScooterOf(OrderHandler handler)
    {
        if (handler == null || handler.transform.parent == null)
            return null;
        return handler.transform.parent.Find(ScooterLook.MODEL);
    }

    // Each player's award and numbers on their card, from the awards picked here or sent by the host (MatchAwards): now,
    // or as they arrive while the scores are up
    private void ShowAwards()
    {
        awards.Follow(SeatOfScores());
    }

    // The seat each score shows: the scores are in finishing order (UpdateResults); -1 for a score nobody has
    private int[] SeatOfScores()
    {
        int[] seatOfScore = new int[displayText.Length];
        for (int i = 0; i < seatOfScore.Length; i++)
            seatOfScore[i] = i < PlayerInstantiate.Instance.PlayerCount ? OrderSync.SeatOf(ScoreManager.Instance.GetHandlerOfIndex(i)) : -1;
        return seatOfScore;
    }

    public void ConfirmMenu()
    {
        // Online, the host takes everyone back from the results; a client waits for it
        if (!canQuit || !GameAuthority.IsAuthority)
        {
            return;
        }
        canQuit = false;
        // A local match goes back to its lobby, everyone still in it, not the title screen (playtest, 2026-12-19)
        MainMenu.OpenOnLobby = !GameAuthority.IsOnline;
        SceneFlow.Current.ReturnToMenu();
        ClearResultsView();
    }

    ///<summary>
    /// The results are done with (the vote's outcome, or the return): the scores hide and the scooters stop their
    /// finishing animations
    ///</summary>
    internal void ClearResultsView()
    {
        for (int i = 0; i < displayText.Length; i++)
        {
            displayText[i].enabled = false;
        }
        if (awards != null)
            awards.Hide();
        ClearPortraits();

        // The reveal ends (every ball given back), the ghosts stop their acts and their poses, and the stage closes
        StopReveal();
        for (int i = 0; i < PlayerInstantiate.Instance.PlayerCount; i++)
        {
            OrderHandler currHandler = ScoreManager.Instance.GetHandlerOfIndex(i);
            Animator playerAnim = currHandler != null ? currHandler.PlayerAnimator : null;
            if (playerAnim != null)
                playerAnim.SetInteger(HashReference._endStatusFloat, 0);
        }
    }

    private IEnumerator QuitDelay()
    {
        canQuit = false;
        yield return new WaitForSeconds(2f);
        canQuit = true;
        if (GameAuthority.IsOnline)
            OpenVote();
        else
            ResultsVoteView.BuildReturn(canvasElements.transform, displayText); // any player's A or B goes back (MenuInteractions)
    }

    // Online, every player votes on a rematch: the old "press A to quit" stays hidden
    private void OpenVote()
    {
        if (vote == null)
            return;
        if (vote.View == null)
            vote.View = ResultsVoteView.Build(canvasElements.transform, displayText, awards);

        // The scores are in finishing order (UpdateResults): each mark goes under its own player's
        vote.View.ShowSeats(SeatOfScores());

        List<int> seats = new List<int>();
        int hostSeat = -1;
        foreach (PlayerSlot player in PlayerInstantiate.Instance.Roster.Players)
        {
            // Locally a CPU driver isn't in the vote: it plays on whenever the people rematch, and a vote of bots alone
            // can't rematch without them (LocalBots, playtest 2026-12-11). Online it votes Rematch below
            if (player.IsBot && !GameAuthority.IsOnline)
                continue;
            seats.Add(player.Index);
            // Online, the host's own player: its leaving (or running out of time) takes everyone back
            if (GameAuthority.IsOnline && hostSeat < 0 && player.IsLocal && GameAuthority.IsAuthority)
                hostSeat = player.Index;
        }
        vote.Open(seats, hostSeat, GameAuthority.IsAuthority);

        // A CPU driver always wants another round
        if (GameAuthority.IsAuthority && GameAuthority.IsOnline)
        {
            foreach (PlayerSlot player in PlayerInstantiate.Instance.Roster.Players)
            {
                if (player.IsBot)
                    vote.Press(player.Index, true);
            }
        }
    }
}
