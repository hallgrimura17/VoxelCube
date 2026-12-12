using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>Offsets a button's visual target while pressed and repeats its click while held.</summary>
public class UIButtonPressEffect : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    [SerializeField] private RectTransform pressTarget;
    [FormerlySerializedAs("pressedOffset"), SerializeField] private float pressTravelDistance = 8f;
    [SerializeField] private Vector3 pressTravelAxis = new Vector3(0f, -1f, 0f);
    [SerializeField] private bool repeatOnHold = true;
    [SerializeField] private float initialRepeatDelay = 0.45f;
    [SerializeField] private float repeatInterval = 0.32f;

    private Button button;
    private Vector3 restingPosition;
    private bool pointerHeld;
    private bool repeatedDuringHold;
    private float repeatTimeRemaining;

    void Awake()
    {
        button = GetComponent<Button>();
        restingPosition = pressTarget.localPosition;
    }

    void Update()
    {
        if (!pointerHeld || !repeatOnHold) return;
        if (!button.interactable)
        {
            pointerHeld = false;
            return;
        }
        repeatTimeRemaining -= Time.unscaledDeltaTime;
        while (repeatTimeRemaining <= 0f && button.interactable)
        {
            button.onClick.Invoke();
            repeatedDuringHold = true;
            repeatTimeRemaining += repeatInterval;
        }
    }

    /// <summary>Moves the press target and starts hold repetition.</summary>
    public void OnPointerDown(PointerEventData eventData)
    {
        pressTarget.localPosition = restingPosition + pressTravelAxis.normalized * pressTravelDistance;
        pointerHeld = button.interactable;
        repeatedDuringHold = false;
        repeatTimeRemaining = initialRepeatDelay;
    }

    /// <summary>Restores the press target and suppresses a duplicate release click after repetition.</summary>
    public void OnPointerUp(PointerEventData eventData)
    {
        pointerHeld = false;
        pressTarget.localPosition = restingPosition;
        if (repeatedDuringHold && eventData.pointerPress == gameObject) eventData.eligibleForClick = false;
    }

    void OnDisable()
    {
        pointerHeld = false;
        pressTarget.localPosition = restingPosition;
    }
}
