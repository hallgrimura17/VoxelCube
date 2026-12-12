using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// <summary>Drives a collidable physical button with press travel and optional hold-repeat clicks.</summary>
public sealed class PhysicalButton : MonoBehaviour
{
    private const float DefaultPressTravelDistance = 0.12f;
    private const float DefaultInitialRepeatDelay = 0.45f;
    private const float DefaultRepeatInterval = 0.32f;
    [SerializeField] private string displayLabel = "Button";
    [SerializeField] private string iconCharacter = "+";
    [SerializeField] private TMP_Text topIcon;
    [SerializeField] private Collider buttonCollider;
    [SerializeField] private Transform pressTarget;
    [SerializeField] private float pressTravelDistance = DefaultPressTravelDistance;
    [SerializeField] private Vector3 pressTravelAxis = new(0f, -1f, 0f);
    [SerializeField] private bool repeatOnHold = true;
    [SerializeField] private float initialRepeatDelay = DefaultInitialRepeatDelay;
    [SerializeField] private float repeatInterval = DefaultRepeatInterval;
    [SerializeField] private UnityEvent onClick = new();
    private Vector3 restingPosition;
    private float repeatTimeRemaining;
    private bool isHeld;
    private bool repeatedDuringHold;

    /// <summary>Gets the label shown by the contextual interaction hint.</summary>
    public string DisplayLabel => displayLabel;

    /// <summary>Gets whether this active button can currently be pressed.</summary>
    public bool CanInteract => isInteractable;

    /// <summary>Returns whether the collider hit belongs to this button's press surface.</summary>
    public bool IsButtonCollider(Collider hitCollider) => hitCollider == buttonCollider;

    private void Awake()
    {
        restingPosition = pressTarget.localPosition;
        topIcon.text = iconCharacter;
    }

    private void Update()
    {
        if (!isHeld || !repeatOnHold) return;
        if (!isInteractable)
        {
            Release(false);
            return;
        }
        repeatTimeRemaining -= Time.unscaledDeltaTime;
        while (repeatTimeRemaining <= 0f && isHeld && isInteractable)
        {
            onClick.Invoke();
            repeatedDuringHold = true;
            repeatTimeRemaining += repeatInterval;
        }
    }

    /// <summary>Moves the button down and begins its hold-repeat timer.</summary>
    public void Press()
    {
        if (!isInteractable || isHeld) return;
        isHeld = true;
        repeatedDuringHold = false;
        repeatTimeRemaining = initialRepeatDelay;
        pressTarget.localPosition = restingPosition + pressTravelAxis.normalized * pressTravelDistance;
    }

    /// <summary>Restores the button and invokes a single click when release is valid and no repeat occurred.</summary>
    public void Release(bool invokeClick)
    {
        if (!isHeld) return;
        isHeld = false;
        pressTarget.localPosition = restingPosition;
        if (invokeClick && isInteractable && !repeatedDuringHold) onClick.Invoke();
    }

    private bool isInteractable => enabled && gameObject.activeInHierarchy && buttonCollider.enabled;

    private void OnDisable()
    {
        isHeld = false;
        pressTarget.localPosition = restingPosition;
    }
}
