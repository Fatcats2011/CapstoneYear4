using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// This class is meant to be attached to every player and will handle picking up, dropping, stealing, and delivering orders in the game, as well as player score.
/// </summary>
public class OrderHandler : MonoBehaviour
{
    private int score; // score of the player
    public int Score { get { return score; } set { score = value; } }
    private int placement = 0;
    public int Placement { get { return placement; }set { placement = value; } }
    [SerializeField] NumberHandler numberHandler;    

    internal Order order1 = null; // first order the player is holding
    internal Order order2 = null; // second order the player is holding

    [SerializeField] DrivingIndicators drivingIndicators; // Reference to driving indicator script on player

    internal bool canTakeOrder;
    public bool CanTakeOrder { get { return canTakeOrder; } }

    [Tooltip("Positions the orders will snap to on the back of the scooter.")]
    [SerializeField] private Transform order1Position;
    [SerializeField] private Transform order2Position;
    [Tooltip("Reference to the ball for event subscription.")]
    [SerializeField] internal BallDriving ball;
    private TutorialHandler tutHandler;
    public bool IsBoosting { get { return ball.Boosting; } }
    private bool hasGoldenOrder;
    public bool HasGoldenOrder { get { return hasGoldenOrder; } set { hasGoldenOrder = value; } }
    /// <summary>Whether one of the orders on this scooter is the golden order (the orders themselves, for the awards)</summary>
    public bool HoldsGoldenOrder
    {
        get
        {
            return (order1 != null && order1.Value == Constants.OrderValue.Golden)
                || (order2 != null && order2.Value == Constants.OrderValue.Golden);
        }
    }
    /// <summary>Whether Gold Rush's Mother Lode is on this scooter (it slows them: BallDriving)</summary>
    public bool CarryingLode { get { return (order1 != null && order1.IsLode) || (order2 != null && order2.IsLode); } }
    private bool hasOrder = false;
    public bool HasOrder => hasOrder;
    /// <summary>How many orders it holds, 0-2 (a CPU driver weighs a detour by it: BotTactics)</summary>
    public int HeldCount => (order1 != null ? 1 : 0) + (order2 != null ? 1 : 0);

    private SoundPool soundPool;

    public delegate void GotHitDelegate();
    public event GotHitDelegate GotHit;

    public delegate void ClashDelegate(OrderHandler other);
    public event ClashDelegate Clash;

    // if the player is in another player's collider but nobody's boosting
    private OrderHandler playerTouching = null;
    public OrderHandler PlayerTouching { get { return playerTouching; } set {  playerTouching = value; } }

    private CompanyInformation companyInfo;
    public CompanyInformation CompanyInfo { get {  return companyInfo; } set {  companyInfo = value; } }

    [SerializeField] internal Animator playerAnimator;
    public Animator PlayerAnimator { get { return playerAnimator; } } // the scooter's animator (the results screen plays placements on it)

    private ISceneFlow sceneFlow; // the scene flow this handler listens to while enabled

    private void Start()
    {
        ScoreManager.Instance.AddOrderHandler(this);
        ball = transform.parent.GetComponentInChildren<BallDriving>();
        soundPool = GetComponent<SoundPool>();
        tutHandler = GetComponent<TutorialHandler>();

        // This machine's player reads their steals in their own view (another machine's scooter has no HUD here)
        if (!RemoteAvatar.IsRemote(this))
        {
            StealCallout.AddTo(this, numberHandler);
            GoalTag.AddTo(this, numberHandler);
            RivalWarning.AddTo(this, numberHandler);
        }

        SetDrivingIndicators();
    }

    internal void OnEnable()
    {
        ball.OnBoostStart += AttemptSteal;
        sceneFlow = SceneFlow.Current;
        sceneFlow.OnReturnToMenu += ResetHandler;
        GameManager.Instance.OnNewMatch += ResetHandler; // a rematch too: the same reset, safe to run twice
        GameManager.Instance.OnSwapAnything += UpdateScore;
        GameManager.Instance.OnSwapStartingCutscene += InitHandler;
    }

    internal void OnDisable()
    {
        ball.OnBoostStart -= AttemptSteal;
        sceneFlow.OnReturnToMenu -= ResetHandler;
        GameManager.Instance.OnNewMatch -= ResetHandler;
        GameManager.Instance.OnSwapAnything -= UpdateScore;
        GameManager.Instance.OnSwapStartingCutscene -= InitHandler;
    }

    private void Update()
    {
        if (DevTools.GetKeyDown(KeyCode.T))
            DropEverything(order1Position.position, order2Position.position);

        canTakeOrder = order1 == null || order2 == null;
    }

    /// <summary>
    /// This method checks if the player can carry an order and adds it to their bike if they can.
    /// </summary>
    /// <param name="inOrder">Order the player is trying to pick up</param>
    public void AddOrder(Order inOrder, bool stolen = false)
    {
        // Online, the host decides pickups: a client shows the host's
        if (!OrderSync.MayChange)
            return;

        if (inOrder == order1 || inOrder == order2)
            return;

        // A client replaying the host's pickup takes it: the host already checked the cooldown
        if (OrderSync.Showing || inOrder.CanPickup || inOrder.PlayerDropped != this)
        {
            // will add order if it fits, elsewise will not do anything
            if (order1 == null || order2 == null)
            {
                using OrderSync.Scope change = OrderSync.Change(OrderChange.Pickup(inOrder.Key, OrderSync.SeatOf(this)));

                soundPool.PlayOrderPickup();
                // This player's pad: a tick for a package, big for the golden order or the Mother Lode (Haptics)
                Haptics.Feel(this, inOrder.Value == Constants.OrderValue.Golden ? HapticKind.GoldenPickup
                    : inOrder.IsLode ? HapticKind.LodeGrab : HapticKind.Pickup);
                // Where it was, for its way to the seat (Handovers; a steal has a look of its own): the pickup moves its beam
                bool drawn = !stolen && inOrder.orderMeshObject != null && inOrder.beacon != null;
                Vector3 from = drawn ? inOrder.orderMeshObject.transform.position : default, beam = drawn ? inOrder.beacon.transform.position : default;
                inOrder.Pickup(this);
                hasOrder = true;
                
                // Attach to order 2 position
                if (order2 == null)
                {
                    order2 = inOrder;
                    order2.transform.parent = order2Position;
                    order2.SetMeshPosition(order2Position.position);
                }
                // Attach to order 1 position
                else
                {
                    order1 = inOrder;
                    order1.transform.parent = order1Position;
                    order1.SetMeshPosition(order1Position.position);
                }
                if (drawn)
                    Handovers.PickedUp(inOrder, this, from, beam);
            }

            SetDrivingIndicators();
        }
        if (tutHandler != null && tutHandler.HasLearnt)
            ball.SetBoostModifier(hasOrder);
    }

    /// <summary>
    /// This method is called when the player delivers an order to the dropoff location. If the player has the right order it will drop it off and award the player.
    /// </summary>
    /// <param name="rightOrder">The correct order of the dropoff spot</param>
    public void DeliverOrder(Order rightOrder)
    {
        // Online, the host decides deliveries: a client shows the host's
        if (!OrderSync.MayChange)
            return;

        string key = rightOrder.Value == Constants.OrderValue.Golden ? "final_dropoff" : "dropoff";
        if (order1 == rightOrder)
        {
            using OrderSync.Scope change = OrderSync.Change(OrderChange.Deliver(rightOrder.Key, OrderSync.SeatOf(this)));

            soundPool.PlayOrderDropoff(key);
            // Online, only the host changes scores, and counts deliveries for achievements: a client shows the host's
            if (GameAuthority.IsAuthority)
            {
                score += order1.Worth;
                EarnDelivery(order1);
                FeatSync.Deliver(OrderSync.SeatOf(this), rightOrder.Value);
                ReportDropOff(rightOrder);
            }
            AnnounceDelivery(order1);
            Handovers.DroppedOff(order1);
            order1.DeliverOrder();
            order1 = null;
            ScoreManager.Instance.UpdatePlacement();
        }
        else if(order2 == rightOrder)
        {
            using OrderSync.Scope change = OrderSync.Change(OrderChange.Deliver(rightOrder.Key, OrderSync.SeatOf(this)));

            soundPool.PlayOrderDropoff(key);
            if (GameAuthority.IsAuthority)
            {
                score += order2.Worth;
                EarnDelivery(order2);
                FeatSync.Deliver(OrderSync.SeatOf(this), rightOrder.Value);
                ReportDropOff(rightOrder);
            }
            AnnounceDelivery(order2);
            Handovers.DroppedOff(order2);
            order2.DeliverOrder();
            order2 = null;
            ScoreManager.Instance.UpdatePlacement();
        }

        if(order1 == null && order2 == null)
        {
            hasOrder = false;
        }

        SetDrivingIndicators();

        ShowScore();

        if (tutHandler != null && tutHandler.HasLearnt)
            ball.SetBoostModifier(hasOrder);
    }

    /// <summary>
    /// Tells the highlight reel where a delivery was dropped off (the order's drop-off spot), just after the delivery
    /// itself. Authority only, like the score
    /// </summary>
    private void ReportDropOff(Order order)
    {
        if (order.DropoffPoint != null)
            FeatSync.DropOff(OrderSync.SeatOf(this), order.DropoffPoint.position);
    }

    /// <summary>
    /// Tells the results cards' breakdown where a delivery's pay (the order's Worth, as just added to the score) came from
    /// (MoneyRules.SplitDelivery). Authority only, like the score
    /// </summary>
    private void EarnDelivery(Order order)
    {
        int seat = OrderSync.SeatOf(this);
        MoneyRules.SplitDelivery(order.Value, order.IsLode, order.Worth, out int deliveries, out int steals, out int golden);
        MoneySync.Earn(seat, MoneySource.Deliveries, deliveries);
        MoneySync.Earn(seat, MoneySource.Steals, steals);
        MoneySync.Earn(seat, MoneySource.Golden, golden);
    }

    /// <summary>
    /// Tells this machine that this player's delivery paid, and why (ScoreFeedback), before the order resets. Every machine
    /// that replays the delivery does it, so each shows the line for the players it drives. Changes no score
    /// </summary>
    private void AnnounceDelivery(Order order)
    {
        // A big multiple's own sound, for the players here other than this one (BigDeposit)
        BigDeposit.Play(order, OrderSync.SeatOf(this));
        ScoreFeedback.AnnounceGain(OrderSync.SeatOf(this), GainFeedbackRules.ReasonFor(order.Value, order.IsLode),
            DeliveryPay(order), StealFeedbackRules.StampText(order.Value, order.IsLode, order.Steals));
    }

    /// <summary>
    /// What a delivery of this order pays on this machine: the Mother Lode's worth, the golden order's full value (what it
    /// has grown to while held: the order manager's, or its worth with none), otherwise the order's worth
    /// </summary>
    internal static int DeliveryPay(Order order)
    {
        if (order.IsLode)
            return order.Worth;
        if (order.Value == Constants.OrderValue.Golden && OrderManager.Instance != null)
            return OrderManager.Instance.FinalOrderValue;
        return order.Worth;
    }

    /// <summary>
    /// Adds what the golden order earned while it was held, on top of its base value (delivering it already scored that)
    /// </summary>
    /// <param name="finalOrderValue">What the golden order was worth when it was delivered</param>
    public void AwardGoldenBonus(int finalOrderValue)
    {
        // Online, only the host changes scores
        if (!GameAuthority.IsAuthority)
            return;

        int bonus = finalOrderValue - (int)Constants.OrderValue.Golden;
        score += bonus;
        MoneySync.Earn(OrderSync.SeatOf(this), MoneySource.Golden, bonus);
    }

    /// <summary>
    /// This method is for when the player "spins" out. It will drop all the orders the player is currently holding.
    /// Online, a client asks the host, which drops them for everyone
    /// </summary>
    /// <param name="basePos">The position of the order before adding the offset of the specific orderPosition.</param>
    public void DropEverything(Vector3 order1NewPos, Vector3 order2NewPos, bool shouldSpinout = true)
    {
        if (!OrderSync.MayChange)
        {
            OrderSync.AskDrop(this, order1NewPos, order2NewPos, shouldSpinout);
            return;
        }

        DropHeld(order1NewPos, Order.DropHeight(), order2NewPos, Order.DropHeight(), shouldSpinout);
    }

    /// <summary>
    /// Drops what this player holds: each order flies up to its height, then lands on its spot. Online, the host picks
    /// the heights, and every machine replays its drop
    /// </summary>
    public void DropHeld(Vector3 spot1, float height1, Vector3 spot2, float height2, bool spinOut)
    {
        if (!OrderSync.MayChange)
            return;

        using OrderSync.Scope change = OrderSync.Change(OrderChange.Drop(OrderSync.SeatOf(this),
            order1 != null ? order1.Key : OrderBook.NONE, spot1, height1,
            order2 != null ? order2.Key : OrderBook.NONE, spot2, height2, spinOut));

        if (order1 != null)
        {
            order1.Drop(spot1, height1);
            order1 = null;
        }
        if (order2 != null)
        {
            order2.Drop(spot2, height2);
            order2 = null;
        }
        // Another machine's scooter never starts driving here, so nothing listens to it
        if (spinOut) { GotHit?.Invoke(); }

        SetDrivingIndicators();

        hasOrder = false;
        ball.SetBoostModifier(hasOrder);
    }

    /// <summary>
    /// This player is leaving (online: their machine left): their orders go back to the pool. Each first goes back into
    /// its own scene, so it outlives this player's scooter. The golden order goes back to its start, at its starting value:
    /// a player leaving doesn't deliver it. Online, only the host changes them: a client waits for the host's changes
    /// </summary>
    public void ReleaseOrders()
    {
        Order[] held = { order1, order2 };
        foreach (Order order in held)
        {
            if (order == null)
                continue;

            order.ReturnHome();
            if (order.Value == Constants.OrderValue.Golden)
            {
                order.EraseGoldWithoutDelivering();
                order.InitOrder();
            }
            else
                order.EraseOrder();
        }

        order1 = order2 = null;
        hasOrder = false;

        // A timed mode: the crown goes back to the road, the potato waits for the next lighting, and they count as gone
        if (GameAuthority.IsAuthority && ModeMatch.Current != null)
            ModeMatch.Current.Leave(OrderSync.SeatOf(this), Time.time, ModeReferee.AddScore);
    }

    /// <summary>
    /// This method sets the driving indicators on the player based on the best package the player is holding
    /// </summary>
    public void SetDrivingIndicators()
    {
        Constants.OrderValue bestOrderScore = 0;
        try
        {
            bestOrderScore = GetBestOrder().Look;
        }
        catch
        {
            // Sets icon status to holding nothing 
            drivingIndicators.SetRotationSprites(DrivingIndicators.IndicatorStatus.HoldingNothing);
            return;
        }

        switch (bestOrderScore)
        {
            case Constants.OrderValue.Easy:
                drivingIndicators.SetRotationSprites(DrivingIndicators.IndicatorStatus.HoldingEasy);
                break;
            case Constants.OrderValue.Medium:
                drivingIndicators.SetRotationSprites(DrivingIndicators.IndicatorStatus.HoldingMedium);
                break;
            case Constants.OrderValue.Hard:
                drivingIndicators.SetRotationSprites(DrivingIndicators.IndicatorStatus.HoldingHard);
                break;
            case Constants.OrderValue.Golden:
                drivingIndicators.SetRotationSprites(DrivingIndicators.IndicatorStatus.HoldingGolden);
                break;
        }
    }

    /// <summary>
    /// This method returns the order worth the most that the player is holding (a stolen order is worth more than its tier). If the player isn't holidng anything it returns null.
    /// </summary>
    /// <returns></returns>
    public Order GetBestOrder()
    {
        if(order1 != null && order2 != null)
        {
            if(order2.Worth > order1.Worth)
            {
                return order2;
            }
            else
            {
                return order1;
            }
        }
        else if(order1 != null)
        {
            return order1;
        }
        else if(order2 != null)
        {
            return order2;
        }
        else
        {
            return null;
        }

    }

    /// <summary>
    /// This method accepts an order as a parameter and checks if the player is holding it. If they are it will remove it from their possession. Doesn't "drop" the order, intended for stealing.
    /// </summary>
    /// <param name="inOrder">Order to be removed</param>
    public void LoseOrder(Order inOrder)
    {
        if(inOrder == order1)
        {
            order1.RemovePlayerHolding();
            order1 = null;
        }
        else if(inOrder == order2)
        {
            order2.RemovePlayerHolding();
            order2 = null;
        }
        if(order1 == null && order2 == null)
        {
            hasOrder = false;
            ball.SetBoostModifier(hasOrder);
        }

        SetDrivingIndicators();
    }

    /// <summary>
    /// This method steals the best order from a victim player. It will then make the victim drop their other order if they have one,
    /// and bounce them away. A local match does this at once; online the host decides it (StealSync)
    /// </summary>
    /// <param name="victimPlayer">Player being stolen from</param>
    private void StealOrder(OrderHandler victimPlayer)
    {
        StealFeedback.Announce(StealFrom(victimPlayer));
        victimPlayer.BounceFrom(this);
    }

    /// <summary>
    /// This player steals from a victim: the victim's best order when this player has room, then the victim drops the rest
    /// and spins out. Offline and on the host only: online every client replays both order changes, and the victim's own
    /// machine bounces them (OnlineSteals)
    /// </summary>
    /// <param name="victim">Player being stolen from</param>
    /// <returns>What the bump did, for the callouts (StealFeedback). A machine that doesn't decide steals says nothing
    /// (a mode's hit shows no line)</returns>
    public BumpNotice StealFrom(OrderHandler victim)
    {
        int thiefSeat = OrderSync.SeatOf(this), victimSeat = OrderSync.SeatOf(victim);
        if (!GameAuthority.IsAuthority)
            return new BumpNotice(thiefSeat, victimSeat, BumpOutcome.ModeHit, 0);

        // Kings Crown, Infection, Hot Potato: the hit moves the crown or the potato, or catches a thief, instead (ModeMatch)
        BumpOutcome outcome = JudgeBump(victim, ModeReferee.Strike(this, victim));

        // A mode's hit, or steals off (the match rules): the bump still happens, but nothing changes hands
        if (outcome == BumpOutcome.ModeHit || outcome == BumpOutcome.StealsOff)
            return new BumpNotice(thiefSeat, victimSeat, outcome, 0);

        int paid = 0;
        if (outcome == BumpOutcome.Stolen)
        {
            Order newOrder = victim.GetBestOrder();
            TakeOrderFrom(victim, newOrder);
            if (StealsCount)
            {
                paid = PayForSteal(newOrder, thiefSeat);
                ShowScore();
                ScoreManager.Instance.UpdatePlacement();
            }
            ReportSteal(victim, newOrder.Value == Constants.OrderValue.Golden);
        }
        victim.DropEverything(victim.order1Position.position, victim.order2Position.position);

        SetDrivingIndicators();
        return new BumpNotice(thiefSeat, victimSeat, outcome, paid);
    }

    /// <summary>
    /// What this player's bump into a victim does (StealFeedbackRules.Outcome): a mode took the hit, steals are off (the
    /// tutorial still teaches them), the victim holds nothing, this player has no room, or an order changes hands
    /// </summary>
    internal BumpOutcome JudgeBump(OrderHandler victim, bool modeTookIt)
    {
        bool stealsOn = HouseRules.Playing.StealsOn
            || (GameManager.Instance != null && GameManager.Instance.MainState == GameState.Tutorial);
        return StealFeedbackRules.Outcome(modeTookIt, stealsOn, victim.GetBestOrder() != null, order1 == null || order2 == null);
    }

    /// <summary>
    /// Pays this player for taking a package: the first time their seat takes this order (StealValueRules.Pay). Offline
    /// and on the host only, like every score change. Returns what was paid
    /// </summary>
    internal int PayForSteal(Order stolen, int thiefSeat)
    {
        int paid = StealValueRules.Pay(stolen.PaidThieves, thiefSeat) * GoldRushRules.StealCounts();
        score += paid;
        MoneySync.Earn(OrderSync.SeatOf(this), MoneySource.Steals, paid);
        return paid;
    }

    /// <summary>Authority only: points for holding the crown, staying free, staying in, or a Gold Rush nugget</summary>
    internal void AddModePoints(int points)
    {
        score += points;
        MoneySync.Earn(OrderSync.SeatOf(this), MoneySource.Mode, points);
        ShowScore();
    }

    /// <summary>
    /// Tells the achievements, awards and highlight reel that this player stole from a victim
    /// </summary>
    internal void ReportSteal(OrderHandler victim, bool golden)
    {
        int thief = OrderSync.SeatOf(this);
        int robbed = OrderSync.SeatOf(victim);
        FeatSync.Steal(thief, golden);
        FeatSync.Rob(robbed);
        FeatSync.Strike(thief, robbed, true, golden);
    }

    /// <summary>
    /// This player takes an order off a victim's scooter (a steal), with the grab and its whoosh. Online the host sends it
    /// as one change, and every client replays it
    /// </summary>
    /// <param name="counts">How many times the steal counts (GoldRushRules.StealCounts); a client replaying the host's
    /// steal passes the host's, so a clock a little behind never disagrees at rush hour's edge. 0: decide here</param>
    public void TakeOrderFrom(OrderHandler victim, Order order, int counts = 0)
    {
        // Online, the host decides steals: a client shows the host's
        if (!OrderSync.MayChange)
            return;

        if (counts <= 0)
            counts = GoldRushRules.StealCounts();
        using OrderSync.Scope change = OrderSync.Change(OrderChange.Steal(order.Key, OrderSync.SeatOf(this), OrderSync.SeatOf(victim), counts > 1));

        playerAnimator.SetTrigger(HashReference._stealLeftTrigger);
        soundPool.PlayOrderTheft();
        victim.LoseOrder(order);
        AddOrder(order, true);
        if (StealsCount)
        {
            // The order is worth more now, here and on every machine that replays this steal (twice in Gold Rush's rush hour)
            for (int count = counts; count > 0; count--)
                order.CountSteal();
        }
    }

    // Whether a steal now doubles an order and pays the thief (StealValueRules.CountsIn): not in the tutorial. Every
    // machine follows the host's game state, so they agree
    static bool StealsCount
    {
        get { return GameManager.Instance == null || StealValueRules.CountsIn(GameManager.Instance.MainState); }
    }

    /// <summary>
    /// This player was stolen from: they bounce away from the thief. Only the machine that drives them does this (online,
    /// when the host says so)
    /// </summary>
    public void BounceFrom(OrderHandler thief)
    {
        BallDriving control = GetComponent<BallDriving>();
        // The full clash force: the push robbed players have always felt (BounceOff once ignored the half asked here)
        if (control != null) control.BounceOff(thief.transform.position, control.ClashForce);
    }

    /// <summary>
    /// This player clashed with another (both were boosting): nobody steals, and they go through each other,
    /// feeling it in the pad. Only the machine that drives them does this (online, when the host says so)
    /// </summary>
    public void ClashWith(OrderHandler other)
    {
        Clash?.Invoke(other);
    }

    /// <summary>
    /// For initializing the handler once they enter the main scene.
    /// </summary>
    internal void InitHandler()
    {
        // Another machine's scooter: its own machine freezes it when the main game ends (here it never started driving)
        if (RemoteAvatar.IsRemote(this))
            return;

        HookMatchEnd(OrderManager.Instance);
    }

    // This player's scooter freezes when a match's main game ends. Hooked to that match's order manager by InitHandler and
    // unhooked by ResetHandler: the same handler both ways, so matches after matches don't pile listeners up (a lambda
    // removed with -= never matches the one added)
    internal void HookMatchEnd(OrderManager orders)
    {
        orders.OnMainGameFinishes -= FreezeAtMatchEnd;
        orders.OnMainGameFinishes += FreezeAtMatchEnd;
    }

    internal void UnhookMatchEnd(OrderManager orders)
    {
        orders.OnMainGameFinishes -= FreezeAtMatchEnd;
    }

    // A player leaving mid-match (online, their machine left) takes this handler before the match ends
    internal void OnDestroy()
    {
        if (OrderManager.Instance != null)
            UnhookMatchEnd(OrderManager.Instance);
    }

    void FreezeAtMatchEnd()
    {
        ball.FreezeBall(true);
    }

    /// <summary>
    /// This method resets this handler.
    /// </summary>
    private void ResetHandler()
    {
        // Online, a session that ends in the menus or mid-load comes back here before any match scene's order manager
        if (OrderManager.Instance != null)
            UnhookMatchEnd(OrderManager.Instance);

        if(order1 != null)
        {
            order1.EraseOrder();
        }
        if(order2 != null)
        {
            order2.EraseOrder();
        }

        // Any order still held goes back to its own scene. On a client the erases wait for the host, and the order
        // would otherwise ride into the menu on this player's scooter
        if (order1 != null)
            order1.ReturnHome();
        if (order2 != null)
            order2.ReturnHome();
        order1 = order2 = null;
        hasOrder = false;

        hasGoldenOrder = false;
        placement = 0;
        score = 0;
        ball.SetBoostModifier(hasOrder);
        ShowScore();
    }

    private void UpdateScore()
    {
        ShowScore();
        ScoreManager.Instance.UpdatePlacement();
    }

    public void UpdatePlacement()
    {
        if (numberHandler != null)
            numberHandler.UpdatePlacement(placement);
    }

    /// <summary>
    /// Online client: the host's score for this player (only the host changes scores), in their HUD
    /// </summary>
    public void ShowHostScore(int hostScore)
    {
        score = hostScore;
        ShowScore();
    }

    // The score and placing show in this player's HUD; another machine's scooter has none here
    private void ShowScore()
    {
        if (numberHandler != null)
            numberHandler.UpdateScoreUI(score.ToString());
    }

    /// <summary>
    /// Call when boost activates.
    /// </summary>
    public void AttemptSteal()
    {
        // Another machine's scooter: its own machine sees its hits (online)
        if (RemoteAvatar.IsRemote(this))
            return;

        if (playerTouching == null || !InReach(playerTouching))
        {
            return;
        }

        Hit(playerTouching);
    }

    /// <summary>
    /// This machine's player, boosting, hit another: a steal, or a clash when they're boosting too. A local match does it
    /// at once; online the host decides, for everyone (StealSync)
    /// </summary>
    /// <param name="other">The player hit</param>
    private void Hit(OrderHandler other)
    {
        if (GameAuthority.IsOnline)
        {
            StealSync.Ask(OrderSync.SeatOf(this), OrderSync.SeatOf(other));
            return;
        }

        if (!other.IsBoosting)
        {
            StealOrder(other);
        }
        else
        {
            ClashWith(other);
            other.ClashWith(this);
            // Both boosting balls reach Hit (each one's trigger): the reel hears one clash per pair per cooldown
            int seat = OrderSync.SeatOf(this), otherSeat = OrderSync.SeatOf(other);
            if (!ClashPairs.TooSoon(seat, otherSeat, BumpWatcher.Clock(), 0f))
            {
                FeatSync.Strike(seat, otherSeat, false, false);
                ClashRings.Show(GetComponent<BallDriving>(), other.GetComponent<BallDriving>());
            }
        }
    }

    /// <summary>The offline clash pairs' cooldown, so a clash both balls trigger counts once</summary>
    internal static BumpRules ClashPairs = new BumpRules();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetClashPairs()
    {
        ClashPairs = new BumpRules();
    }

    /// <summary>
    /// Typical OnTriggerEnter. Handles stealing orders from other players.
    /// </summary>
    /// <param name="other">Collider player has hit. Will attempt to steal if this hitbox is another player</param>
    internal void OnTriggerEnter(Collider other)
    {
        OrderHandler otherHandler;
        try
        {
            otherHandler = other.gameObject.transform.parent.GetComponentInChildren<OrderHandler>();

            if(otherHandler == this)
            {
                return;
            }
            else
            {
                otherHandler.PlayerTouching = this;
            }
        }
        catch
        {
            return;
        }

        // Another machine's scooter: its own machine sees its hits (online). The touch is noted above all the same: its own
        // machine never tells this one, and this machine's player's boost needs it
        if (RemoteAvatar.IsRemote(this))
            return;

        TouchForPotato(otherHandler);

        if (ball.Boosting)
        {
            if (otherHandler != null && InReach(otherHandler)) // I don't know why I have to do this but apparently I do
            {
                Hit(otherHandler);
                playerTouching = null;
                otherHandler.playerTouching = null;
            }
        }
    }

    // A steal needs the victim inside the ellipse around this thief (StealReach), not just touching its round trigger
    private bool InReach(OrderHandler victim)
    {
        return StealReach.Inside(transform, victim.transform.position);
    }

    /// <summary>
    /// Hot Potato: any bump between the holder and another player passes it, boosting or not, whoever drove into whom
    /// (playtest, 2026-12-11). The authority passes it at once (ModeReferee.Touch); a client asks the host (PotatoSync),
    /// whose snapshot shows the pass on every machine. Both balls feel one bump: the no-tag-back window stops a second pass
    /// </summary>
    private void TouchForPotato(OrderHandler other)
    {
        ModeMatch match = ModeMatch.Current;
        if (other == null || match == null || match.Mode != GameMode.HotPotato)
            return;

        if (GameAuthority.IsAuthority)
            ModeReferee.Touch(this, other);
        else
            PotatoSync.Ask(OrderSync.SeatOf(this), OrderSync.SeatOf(other));
    }

    private void OnTriggerExit(Collider other)
    {
        OrderHandler otherHandler;
        try
        {
            otherHandler = other.gameObject.transform.parent.GetComponentInChildren<OrderHandler>();

            if(otherHandler.PlayerTouching == this)
            {
                otherHandler.PlayerTouching = null;
            }
        }
        catch
        {
            return;
        }
    }
}
