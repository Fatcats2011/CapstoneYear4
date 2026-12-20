using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.InputSystem;

public class TutorialHandler : MonoBehaviour
{
    private bool hasLearnt = false;
    public bool HasLearnt { get { return hasLearnt; } }

    public delegate void LearntDelegate();
    public LearntDelegate OnTutorialized;

    private BallDriving ball;

    [Tooltip("Boost modifier when the player is being tutorialized.")]
    [SerializeField] private float tutorialBoostMod = 0.1f;
    [Tooltip("Text shown on the driving canvas when the player is being tutorialized.")]
    [SerializeField] private TextMeshProUGUI tutorialText;
    [SerializeField] private TextMeshProUGUI tutorialTextPurple;

    [SerializeField] private GameObject tutorialImage;

    private void OnEnable()
    {
        GameManager.Instance.OnSwapStartingCutscene += ResetHandler;
        GameManager.Instance.OnSwapGoldenCutscene += FinishTutorial;
        TutorialManager.Instance.OnTutorialComplete += FinishTutorial;
    }
    private void OnDisable()
    {
        GameManager.Instance.OnSwapStartingCutscene -= ResetHandler;
        GameManager.Instance.OnSwapGoldenCutscene -= FinishTutorial;
        TutorialManager.Instance.OnTutorialComplete -= FinishTutorial;
    }

    internal void Start()
    {
        ball = GetComponent<BallDriving>();
    }

    private void Update()
    {
        // HOTKEY
        if(DevTools.GetKeyDown(KeyCode.F9)) // not S: that brakes on the keyboard
        {
            if(!hasLearnt)
            {
                transform.parent.GetComponentInChildren<Respawn>().StartRespawnCoroutine();
            }
            TeachHandler(TutorialType.Final);
        }
    }

    /// <summary>
    /// Resets the tutorial handler so players can be tutorialized on subsequent playthroughs.
    /// </summary>
    public void ResetHandler()
    {
        hasLearnt = false;
        // A rematch, or online, skips the tutorial: this player starts as if they'd learnt it (no count: nobody waits on it)
        if (TutorialManager.Skipping)
        {
            hasLearnt = true;
            ball.SetBoostModifier(false);
            tutorialText.text = "";
            tutorialTextPurple.text = "";
            tutorialImage.SetActive(false);
        }
        else if (TutorialManager.Instance.ShouldTutorialize)
        {
            ball.HardCodeBoostModifier(tutorialBoostMod);
            tutorialImage.SetActive(true);
            TeachBoosting();
        }
        else
        {
            ball.SetBoostModifier(false);
            tutorialText.text = "";
            tutorialTextPurple.text = "";
        }
    }

    /// <summary>
    /// For when the handler completes a tutorial. It'll set up the next tutorial or complete the game based on passed tutorial type.
    /// </summary>
    public void TeachHandler(TutorialType type) // add tutorial type param here
    {
        if (hasLearnt)
            return;


        // have some switch statement here to change the text based on tutorial type
        switch(type)
        {
            case (TutorialType.Boost):
                TeachBoosting();
                break;
            case (TutorialType.Pickup):
                TeachPickup();
                break;
            case(TutorialType.Dropoff): 
                TeachDropoff(); 
                break;
            case (TutorialType.Steal):
                TeachSteal();
                break;
            case (TutorialType.Final):
                FinishTutorial();
                break;
            default:
                break;
        }
    }

    private void TeachBoosting()
    {
        // The words after a pad's button (drawn over the purple copy's gap), or after the key's name on a keyboard
        string words = Words("tutorial.boost");
        if (OnKeyboard())
        {
            Teach(GlyphRules.HintName("south", GlyphStyle.Keyboard) + " " + words);
            return;
        }
        Teach(BUTTON + words, GAP + words);
    }

    private void TeachPickup() => Teach(Words("tutorial.pickup"));

    private void TeachDropoff() => Teach(Words("tutorial.dropoff"));

    private void TeachSteal() => Teach(Words("tutorial.steal"));

    const string BUTTON = "<sprite index=3> ", GAP = "     ";
    const float SMALLEST = 0.55f; // a longer language shrinks to this share of the placed size before it spills
    const float IN_FROM_EDGE = 12f;
    private float placedSize;

    private static string Words(string key) => Loc.Get(key);

    private bool OnKeyboard()
    {
        PlayerInput input = GetComponentInParent<PlayerInput>();
        return input != null && input.devices.Count > 0 && GlyphRules.StyleFor(input.devices[0]) == GlyphStyle.Keyboard;
    }

    // The lesson in white over its purple copy, both at the size the white one fits its panel at
    private void Teach(string white, string purple = null)
    {
        if (placedSize <= 0f)
        {
            placedSize = tutorialText.fontSize;
            // A little further in from the card's edges than placed: a long word reached them
            tutorialText.margin += new Vector4(IN_FROM_EDGE, 0f, IN_FROM_EDGE, 0f);
            tutorialTextPurple.margin += new Vector4(IN_FROM_EDGE, 0f, IN_FROM_EDGE, 0f);
        }
        tutorialText.enableAutoSizing = true;
        tutorialText.fontSizeMax = placedSize;
        tutorialText.fontSizeMin = placedSize * SMALLEST;
        tutorialText.text = white;
        tutorialText.ForceMeshUpdate();
        tutorialTextPurple.text = purple ?? white;
        tutorialTextPurple.fontSize = tutorialText.fontSize;
    }

    public void FinishTutorial()
    {
        if (hasLearnt)
            return;

        // final tutorial
        hasLearnt = true;
        // The recharge as the player is now: slow only with an order in hand
        OrderHandler orders = ball != null ? ball.GetComponent<OrderHandler>() : null;
        ball.SetBoostModifier(orders != null && orders.HasOrder);
        tutorialText.text = "";
        tutorialTextPurple.text = "";

        tutorialImage.SetActive(false);

        if(TutorialManager.Instance != null)
            TutorialManager.Instance.IncrementAlumni(this);
    }
}
