using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using System;

/// <summary>
/// This is a testing class to update the score text on the player's UI for the Package Scene. This is all the commenting I'm going to bother to do for this class and it already took me longer to write this comment than to write the script.
/// </summary>
public class DynamicNumberUI : MonoBehaviour
{
    [SerializeField] GameObject waveTimerDynamic;
    [SerializeField] private NumberHandler numHandler;
    [SerializeField] TextMeshProUGUI centerText;
    // final order countdown
    [SerializeField] GameObject finalOrderNumber;
    [SerializeField] private GameObject dynamicWaveTimer;

    string timer;
    string goldenValue;
    private int currFinal = -1;
    bool inNormalGameplay; // the normal gameplay HUD is set up (SetNormalGameplay), until another mode changes it
    int shownSecond;       // the whole second the timer shows

    private void OnEnable()
    {
        GameManager.Instance.OnSwapAnything += SetNothing;
    }

    private void OnDisable()
    {
        GameManager.Instance.OnSwapAnything -= SetNothing;
    }

    /// <summary>
    /// Sets the UI for normal gameplay.
    /// </summary>
    public void SetNormalGameplay()
    {
        // Called every frame: the text is rebuilt only when the whole second changes
        // Never below 0:00: a client's clock runs on past the end while Kings Crown plays overtime
        float left = Mathf.Max(0f, OrderManager.Instance.GameTimer);
        int second = Mathf.FloorToInt(left);
        if (inNormalGameplay && second == shownSecond)
            return;
        inNormalGameplay = true;
        shownSecond = second;

        dynamicWaveTimer.SetActive(true);
        waveTimerDynamic.SetActive(true);
        numHandler.SetFinalCountdown(false);
        finalOrderNumber.gameObject.SetActive(false);
        centerText.text = "";

        string timeSpanString = TimerText(left);
        if (timer != timeSpanString)
        {
            timer = timeSpanString;
            numHandler.UpdateTimerUI(timer);
        }

        finalOrderNumber.gameObject.SetActive(false);
    }

    /// <summary>
    /// The match timer's text: minutes and seconds (m:ss)
    /// </summary>
    public static string TimerText(float seconds)
    {
        return TimeSpan.FromSeconds(seconds).ToString(TIMER_FORMAT);
    }

    const string TIMER_FORMAT = @"m\:ss";

    /// <summary>
    /// Sets the UI for the final order area.
    /// </summary>
    public void SetFinalGameplay()
    {
        inNormalGameplay = false;
        centerText.text = "";
        finalOrderNumber.gameObject.SetActive(true);

        string currentGoldenValue = OrderManager.Instance.FinalOrderValue.ToString();
        if(goldenValue != currentGoldenValue)
        {
            goldenValue = currentGoldenValue;
            numHandler.UpdateOrderValueUI(goldenValue);
        }
    }

    /// <summary>
    /// Sets the UI for the countdown between main game and final area.
    /// </summary>
    /// <param name="inTime"></param>
    public void SetFinalCountdown(int inTime)
    {
        inNormalGameplay = false;
        numHandler.SetFinalCountdown(true);
        waveTimerDynamic.SetActive(false);
        if (currFinal != inTime)
        {
            currFinal = inTime;
            numHandler.UpdateFinalCountdown(inTime);
        }
    }

    /// <summary>
    /// Sets all text to nothing.
    /// </summary>
    public void SetNothing()
    {
        inNormalGameplay = false;
        numHandler.SetFinalCountdown(false);
        waveTimerDynamic.SetActive(false);
        centerText.text = "";
    }

    // Hot Potato: the clock counts down to the next elimination, and rests at zero between fuses
    void SetFuseClock(ModeMatch match)
    {
        inNormalGameplay = false;
        dynamicWaveTimer.SetActive(true);
        waveTimerDynamic.SetActive(true);
        numHandler.SetFinalCountdown(false);
        finalOrderNumber.gameObject.SetActive(false);
        centerText.text = "";

        string fuse = TimerText(match.PotatoSeat == ModeMatch.NONE ? 0 : TimedModeRules.FuseSeconds(Time.time, match.FuseEnd));
        if (timer != fuse)
        {
            timer = fuse;
            numHandler.UpdateTimerUI(timer);
        }
    }

    // Kings Crown's overtime: a small label under the clock, in the clock's font, while the clock waits at 0:00
    TextMeshProUGUI overtimeLabel;
    const float OVERTIME_SIZE = 34f;

    void ShowOvertime(bool on)
    {
        if (!on && overtimeLabel == null)
            return;
        if (overtimeLabel == null)
        {
            GameObject made = new GameObject("Overtime", typeof(RectTransform));
            made.transform.SetParent(waveTimerDynamic.transform, false);
            overtimeLabel = made.AddComponent<TextMeshProUGUI>();
            if (centerText != null)
            {
                overtimeLabel.font = centerText.font;
                overtimeLabel.fontSharedMaterial = centerText.fontSharedMaterial;
            }
            overtimeLabel.fontSize = OVERTIME_SIZE;
            overtimeLabel.alignment = TextAlignmentOptions.Center;
            overtimeLabel.color = new Color(1f, 0.35f, 0.3f);
            overtimeLabel.enableWordWrapping = false;
            overtimeLabel.raycastTarget = false;
            RectTransform rect = overtimeLabel.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(320f, 50f);
            rect.anchoredPosition = new Vector2(0f, -70f);
        }
        overtimeLabel.gameObject.SetActive(on);
        if (on)
            overtimeLabel.text = Loc.Get("hud.overtime");
    }

    // The clock (and the golden order's value, which takes its corner) sits in its view's outer top corner: the right for
    // a view on the right of the screen. In four-player split-screen players 2 and 4 had theirs by the middle of the
    // screen, under the scoreboard (playtest, 2026-12-18)
    internal static bool OnTheRight(Rect view)
    {
        return view.x >= 0.5f;
    }

    const float CLOCK_FROM_RIGHT = 216f; // each as far in from its edge on the right as it is on the left
    const float VALUE_FROM_RIGHT = 32f;
    Canvas hud;
    Vector2? clockLeft, valueLeft; // where the prefab has them
    bool? shownOnTheRight;

    void PlaceClock()
    {
        if (hud == null)
            hud = waveTimerDynamic.GetComponentInParent<Canvas>(true);
        Camera view = hud != null ? hud.rootCanvas.worldCamera : null;
        bool right = view != null && OnTheRight(view.rect);
        if (shownOnTheRight == right)
            return;
        shownOnTheRight = right;
        PutInCorner((RectTransform)waveTimerDynamic.transform, right, CLOCK_FROM_RIGHT, ref clockLeft);
        PutInCorner((RectTransform)finalOrderNumber.transform, right, VALUE_FROM_RIGHT, ref valueLeft);
    }

    static void PutInCorner(RectTransform part, bool right, float fromRight, ref Vector2? left)
    {
        if (!left.HasValue)
            left = part.anchoredPosition;
        part.anchorMin = part.anchorMax = new Vector2(right ? 1f : 0f, 1f);
        part.anchoredPosition = right ? new Vector2(-fromRight, left.Value.y) : left.Value;
    }

    private void Update()
    {
        PlaceClock();
        ShowOvertime(OrderManager.Instance != null && OrderManager.Instance.GameStarted && !OrderManager.Instance.FinalOrderActive
            && ModeMatch.Current != null && ModeMatch.Current.Overtime);

        if (OrderManager.Instance != null)
        {
            if (OrderManager.Instance.GameStarted)
            {
                ModeMatch match = ModeMatch.Current;
                if (match != null && match.Mode == GameMode.HotPotato && !OrderManager.Instance.FinalOrderActive)
                    SetFuseClock(match);
                else if (!OrderManager.Instance.FinalOrderActive)
                {
                    if (OrderManager.Instance.GameTimer < 10f && OrderManager.Instance.GameTimer > 0f)
                    {
                        SetFinalCountdown((int)OrderManager.Instance.GameTimer);
                    }
                    else
                    {
                        SetNormalGameplay();
                    }
                }
                else
                {
                    if (GameManager.Instance.MainState == GameState.FinalPackage)
                        SetFinalGameplay();
                    else
                        SetNothing();
                }
            }
        }
    }
}
