using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using static UnityEngine.InputSystem.InputAction;

public class PlayerUIHandler : MonoBehaviour
{
    /// <summary>The UI map's Y (triangle) action, which reaches the menus through NorthFaceTrigger</summary>
    public const string NORTH_ACTION = "UI/North Face";

    /// <summary>The UI map's X (square) action, which reaches the menus through WestFaceTrigger. Online player select
    /// uses it to open the customization sliders. Until the action exists in the input asset, X does nothing there</summary>
    public const string WEST_ACTION = "UI/West Face";

    /// <summary>The UI map's left shoulder action (L1/LB), which reaches the menus through LeftShoulderTrigger. Online player
    /// select uses it to find a match. Until the action exists in the input asset, it does nothing</summary>
    public const string LEFT_SHOULDER_ACTION = "UI/Left Shoulder";

    /// <summary>The UI map's right shoulder action (R1/RB), which reaches the menus through RightShoulderTrigger. Online
    /// player select uses it to open the lobby to anyone. Until the action exists in the input asset, it does nothing</summary>
    public const string RIGHT_SHOULDER_ACTION = "UI/Right Shoulder";

    public GameObject MenuCanvas;
    public MenuInteractions menuInteractions;
    public CustomizationSelector customizationSelector;
    public float scrollSpeed = 0.2f;

    public float uiDelayTime = 0.1f;
    [SerializeField] bool canInput = false;

    public UnityEvent<bool> NorthFaceEvent;
    private bool northFaceValue; //a bool representing the pushed state of the west face button (true for pushed, false for loose)
    public bool NorthFaceValue { get { return northFaceValue; } }

    public UnityEvent<bool> EastFaceEvent;
    private bool eastFaceValue; //a bool representing the pushed state of the west face button (true for pushed, false for loose)
    public bool EastFaceValue { get { return eastFaceValue; } }

    public UnityEvent<bool> SouthFaceEvent;

    /// <summary>The south face (Space on a keyboard) coming up: Dispatch's ready is held (HoldRule). Not gated by the menus'
    /// moment of ignoring buttons, so a hold always ends</summary>
    public readonly UnityEvent SouthReleaseEvent = new UnityEvent();
    private bool southFaceValue; //a bool representing the pushed state of the west face button (true for pushed, false for loose)
    public bool SouthFaceValue { get { return southFaceValue; } }

    public UnityEvent<bool> WestFaceEvent;
    private bool westFaceValue; //a bool representing the pushed state of the west face button (true for pushed, false for loose)
    public bool WestFaceValue { get { return westFaceValue; } }

    public UnityEvent<bool> LeftShoulderEvent;

    /// <summary>The left shoulder (F on a keyboard) coming up: Dispatch's FIND PLAYERS is held (HoldRule). Not gated by the
    /// menus' moment of ignoring buttons, so a hold always ends</summary>
    public readonly UnityEvent LeftShoulderReleaseEvent = new UnityEvent();

    public UnityEvent<bool> RightShoulderEvent;

    public UnityEvent<bool> LeftPadEvent;
    private bool leftPadValue; //a bool representing the pushed state of the left d-pad button (true for pushed, false for loose)
    public bool LeftPadValue { get { return leftPadValue; } }
    Coroutine leftPadCoroutine;

    public UnityEvent<bool> RightPadEvent;
    private bool rightPadValue; //a bool representing the pushed state of the right d-pad button (true for pushed, false for loose)
    public bool RightPadValue { get { return rightPadValue; } }
    Coroutine rightPadCoroutine;

    public UnityEvent<bool> UpPadEvent;
    private bool upPadValue; //a bool representing the pushed state of the up d-pad button (true for pushed, false for loose)
    public bool UpPadValue { get { return upPadValue; } }
    Coroutine upPadCoroutine;

    public UnityEvent<bool> DownPadEvent;
    private bool downPadValue; //a bool representing the pushed state of the down d-pad button (true for pushed, false for loose)
    public bool DownPadValue { get { return downPadValue; } }
    Coroutine downPadCoroutine;

    public UnityEvent<bool> StartPadEvent;
    private bool startPadValue; // A bool representing the pushed stage of the start button (true for pushed, false for loose)

    Coroutine disableInteraction;
    InputAction northFace; // wired here: the player prefab's event list has no Y
    InputAction westFace; // wired here: the player prefab's event list has no UI X
    InputAction leftShoulder; // wired here: the player prefab's event list has no shoulders
    InputAction rightShoulder;

    private void OnEnable()
    {
        GameManager.Instance.OnSwapPlayerSelect += TriggerDisableInteraction;
    }

    private void OnDisable()
    {
        GameManager.Instance.OnSwapPlayerSelect -= TriggerDisableInteraction;
    }

    private void Start()
    {
        TriggerDisableInteraction();

        // Y (triangle) reaches the menus like the other buttons. By now every player has their own copy of the actions
        // (unless the prefab's PlayerInput sends it here already: then Y would fire twice)
        PlayerInput input = GetComponentInParent<PlayerInput>();
        northFace = input.actions.FindAction(NORTH_ACTION);
        if (northFace != null && WiredByPlayerInput(input, northFace))
            northFace = null;
        if (northFace != null)
            northFace.performed += NorthFaceTrigger;

        westFace = input.actions.FindAction(WEST_ACTION);
        if (westFace != null && WiredByPlayerInput(input, westFace))
            westFace = null;
        if (westFace != null)
            westFace.performed += WestFaceTrigger;

        leftShoulder = input.actions.FindAction(LEFT_SHOULDER_ACTION);
        if (leftShoulder != null && WiredByPlayerInput(input, leftShoulder))
            leftShoulder = null;
        if (leftShoulder != null)
        {
            leftShoulder.performed += LeftShoulderTrigger;
            leftShoulder.canceled += LeftShoulderRelease;
        }

        rightShoulder = input.actions.FindAction(RIGHT_SHOULDER_ACTION);
        if (rightShoulder != null && WiredByPlayerInput(input, rightShoulder))
            rightShoulder = null;
        if (rightShoulder != null)
            rightShoulder.performed += RightShoulderTrigger;
    }

    private void OnDestroy()
    {
        if (northFace != null)
            northFace.performed -= NorthFaceTrigger;
        if (westFace != null)
            westFace.performed -= WestFaceTrigger;
        if (leftShoulder != null)
        {
            leftShoulder.performed -= LeftShoulderTrigger;
            leftShoulder.canceled -= LeftShoulderRelease;
        }
        if (rightShoulder != null)
            rightShoulder.performed -= RightShoulderTrigger;
    }

    /// <summary>
    /// Whether the player's PlayerInput already sends an action to listeners set up in the editor (its own UnityEvents):
    /// then wiring it in code too would run it twice
    /// </summary>
    internal static bool WiredByPlayerInput(PlayerInput input, InputAction action)
    {
        if (input == null || action == null || input.notificationBehavior != PlayerNotifications.InvokeUnityEvents)
            return false;

        foreach (PlayerInput.ActionEvent actionEvent in input.actionEvents)
        {
            if (actionEvent != null && actionEvent.actionId == action.id.ToString() && actionEvent.GetPersistentEventCount() > 0)
                return true;
        }
        return false;
    }

    public void TriggerDisableInteraction()
    {
        if(disableInteraction != null)
            StopCoroutine(disableInteraction);

        disableInteraction = StartCoroutine(DisableInteraction());
    }

    /// <summary>
    /// Coroutine to disable interaction on main menu
    /// </summary>
    public IEnumerator DisableInteraction()
    {
        canInput = false;
        yield return new WaitForSecondsRealtime(uiDelayTime); // real time: the offline pause stops game time
        canInput = true;
    }

    /// <summary>
    /// Takes input from the north face button (Y on Xbox)
    /// </summary>
    /// <param name="context">boilerplate for Input Controller</param>
    public void NorthFaceTrigger(CallbackContext context)
    {
        // Disables input untill can input is true
        if (canInput == false)
            return;

        if (context.performed)
        {
            northFaceValue = context.ReadValueAsButton();
            NorthFaceEvent?.Invoke(northFaceValue);
        }
    }

    /// <summary>
    /// Takes input from the east face button (B on Xbox)
    /// </summary>
    /// <param name="context">boilerplate for Input Controller</param>
    public void EastFaceTrigger(CallbackContext context)
    {
        // Disables input untill can input is true
        if (canInput == false)
            return;

        if (context.performed)
        {
            eastFaceValue = context.ReadValueAsButton();
            EastFaceEvent?.Invoke(eastFaceValue);
        }
    }

    /// <summary>
    /// Takes input from the south face button (A on Xbox)
    /// </summary>
    /// <param name="context">boilerplate for Input Controller</param>
    public void SouthFaceTrigger(CallbackContext context)
    {
        if (context.canceled)
            SouthReleaseEvent.Invoke();

        // Disables input untill can input is true
        if (canInput == false)
            return;

        if (context.performed)
        {
            southFaceValue = context.ReadValueAsButton();
            SouthFaceEvent?.Invoke(southFaceValue);
        }
    }

    /// <summary>
    /// Takes input from the west face button (X on Xbox)
    /// </summary>
    /// <param name="context">boilerplate for Input Controller</param>
    public void WestFaceTrigger(CallbackContext context)
    {
        // Disables input untill can input is true
        if (canInput == false)
            return;

        if (context.performed)
        {
            westFaceValue = context.ReadValueAsButton();
            WestFaceEvent?.Invoke(westFaceValue);
        }
    }

    /// <summary>
    /// Takes input from the left shoulder button (L1 on PlayStation, LB on Xbox)
    /// </summary>
    /// <param name="context">boilerplate for Input Controller</param>
    public void LeftShoulderTrigger(CallbackContext context)
    {
        // Disables input untill can input is true
        if (canInput == false)
            return;

        if (context.performed)
            LeftShoulderEvent?.Invoke(context.ReadValueAsButton());
    }

    /// <summary>
    /// The left shoulder came up (LeftShoulderReleaseEvent)
    /// </summary>
    public void LeftShoulderRelease(CallbackContext context)
    {
        LeftShoulderReleaseEvent.Invoke();
    }

    /// <summary>
    /// Takes input from the right shoulder button (R1 on PlayStation, RB on Xbox)
    /// </summary>
    /// <param name="context">boilerplate for Input Controller</param>
    public void RightShoulderTrigger(CallbackContext context)
    {
        // Disables input untill can input is true
        if (canInput == false)
            return;

        if (context.performed)
            RightShoulderEvent?.Invoke(context.ReadValueAsButton());
    }

    /// <summary>
    /// Takes input from the left d-pad button
    /// </summary>
    /// <param name="context">boilerplate for Input Controller</param>
    public void LeftPadTrigger(CallbackContext context)
    {
        // Disables input untill can input is true
        if (canInput == false)
            return;

        leftPadValue = context.ReadValueAsButton();

        if (context.performed)
        {
            LeftPadEvent?.Invoke(leftPadValue);

            if (leftPadCoroutine != null)
            {
                StopCoroutine(leftPadCoroutine);
                leftPadCoroutine = null;
            }

            leftPadCoroutine = StartCoroutine(ScrollPress(context, 0));
        }
    }

    /// <summary>
    /// Takes input from the right d-pad button
    /// </summary>
    /// <param name="context">boilerplate for Input Controller</param>
    public void RightPadTrigger(CallbackContext context)
    {
        // Disables input untill can input is true
        if (canInput == false)
            return;

        rightPadValue = context.ReadValueAsButton();

        if (context.performed)
        {
            RightPadEvent?.Invoke(rightPadValue);

            if (rightPadCoroutine != null)
            {
                StopCoroutine(rightPadCoroutine);
                rightPadCoroutine = null;
            }

            rightPadCoroutine = StartCoroutine(ScrollPress(context, 1));
        }
    }

    /// <summary>
    /// Takes input from the up d-pad button
    /// </summary>
    /// <param name="context">boilerplate for Input Controller</param>
    public void UpPadTrigger(CallbackContext context)
    {
        // Disables input untill can input is true
        if (canInput == false)
            return;

        upPadValue = context.ReadValueAsButton();

        if (context.performed)
        {
            UpPadEvent?.Invoke(upPadValue);

            if (upPadCoroutine != null)
            {
                StopCoroutine(upPadCoroutine);
                upPadCoroutine = null;
            }

            upPadCoroutine = StartCoroutine(ScrollPress(context, 2));
        }
    }

    /// <summary>
    /// Takes input from the down d-pad button
    /// </summary>
    /// <param name="context">boilerplate for Input Controller</param>
    public void DownPadTrigger(CallbackContext context)
    {
        // Disables input untill can input is true
        if (canInput == false)
            return;

        downPadValue = context.ReadValueAsButton();

        if (context.performed)
        {
            DownPadEvent?.Invoke(downPadValue);

            if (downPadCoroutine != null)
            {
                StopCoroutine(downPadCoroutine);
                downPadCoroutine = null;
            }

            downPadCoroutine = StartCoroutine(ScrollPress(context, 3));
        }
    }

    // Enables the ability to scoll selection
    private IEnumerator ScrollPress(CallbackContext context, int buttonType)
    {
        yield return new WaitForSecondsRealtime(scrollSpeed); // real time: held d-pad repeats in the offline pause too

        switch (buttonType)
        {
            case 0: // Left D-Pad
                if (leftPadValue == true)
                {
                    LeftPadTrigger(context);
                }
                break;
            case 1: // Right D-Pad
                if (rightPadValue == true)
                {
                    RightPadTrigger(context);
                }
                break;
            case 2: // Up D-Pad
                if (upPadValue == true)
                {
                    UpPadTrigger(context);
                }
                break;
            case 3: // Down D-Pad
                if (downPadValue == true)
                {
                    DownPadTrigger(context);
                }
                break;
        }
    }

    /// <summary>
    /// Takes input from the start button
    /// </summary>
    /// <param name="context">boilerplate for Input Controller</param>
    public void StartPadTrigger(CallbackContext context)
    {
        // Disables input untill can input is true
        if (canInput == false)
            return;

        startPadValue = context.ReadValueAsButton();

        if (context.performed)
        {
            StartPadEvent?.Invoke(startPadValue);
        }
    }
}
