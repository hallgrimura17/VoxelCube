using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Routes the Interact action to UGUI buttons on world-space canvases at screen center.</summary>
public class WorldPanelInteractor : MonoBehaviour
{
    private const float ScreenCenter = 0.5f;
    [SerializeField] private InputActionAsset inputActions;
    private InputAction interactAction;
    private InputAction cursorLockAction;
    private Button pressedButton;
    private PhysicalButton pressedPhysicalButton;
    private PointerEventData pressedPointerData;
    private int handledPressFrame = -1;

    /// <summary>Gets the UGUI button currently targeted at screen center.</summary>
    public Button CurrentButtonTarget { get; private set; }

    /// <summary>Gets the physical button currently targeted at screen center.</summary>
    public PhysicalButton CurrentPhysicalButtonTarget { get; private set; }

    /// <summary>Gets the visible label of the currently targeted button, or an empty string.</summary>
    public string CurrentButtonLabel { get; private set; } = string.Empty;
    public static WorldPanelInteractor Instance { get; private set; }
    public InputAction CursorLockAction => cursorLockAction;

    private void Awake()
    {
        Instance = this;
        interactAction = inputActions.FindAction("Player/Interact", true);
        cursorLockAction = inputActions.FindAction("Player/ToggleCursorLock", true);
        interactAction.Enable();
        cursorLockAction.Enable();
    }

    private void Update()
    {
        RefreshCurrentButtonTarget();
        if (interactAction.WasPressedThisFrame()) TryInteractAtCenter();
        if (interactAction.WasReleasedThisFrame()) ReleasePressedButton();
    }

    /// <summary>Presses the current world-panel button only when Interact was pressed this frame.</summary>
    public bool TryInteractAtCenter()
    {
        if (!interactAction.WasPressedThisFrame()) return false;
        if (handledPressFrame == Time.frameCount) return pressedButton != null || pressedPhysicalButton != null;
        handledPressFrame = Time.frameCount;
        RefreshCurrentButtonTarget();
        if (CurrentPhysicalButtonTarget != null)
        {
            pressedPhysicalButton = CurrentPhysicalButtonTarget;
            pressedPhysicalButton.Press();
            return true;
        }
        if (CurrentButtonTarget == null) return false;

        pressedButton = CurrentButtonTarget;
        pressedPointerData = new PointerEventData(EventSystem.current)
        {
            pointerId = -1,
            position = GetScreenCenter(),
            button = PointerEventData.InputButton.Left,
            pointerPress = pressedButton.gameObject,
            rawPointerPress = pressedButton.gameObject,
            pointerEnter = pressedButton.gameObject,
            eligibleForClick = true,
            clickCount = 1,
            clickTime = Time.unscaledTime
        };
        ExecuteEvents.Execute(pressedButton.gameObject, pressedPointerData, ExecuteEvents.pointerDownHandler);
        return true;
    }

    private void RefreshCurrentButtonTarget()
    {
        CurrentPhysicalButtonTarget = FindPhysicalButtonAtScreenCenter();
        CurrentButtonTarget = CurrentPhysicalButtonTarget == null ? FindButtonAtScreenCenter() : null;
        if (CurrentPhysicalButtonTarget != null)
        {
            CurrentButtonLabel = CurrentPhysicalButtonTarget.DisplayLabel;
            return;
        }
        if (CurrentButtonTarget == null)
        {
            CurrentButtonLabel = string.Empty;
            return;
        }

        var textMesh = CurrentButtonTarget.GetComponentInChildren<TMP_Text>();
        if (textMesh != null)
        {
            CurrentButtonLabel = textMesh.text;
            return;
        }

        var legacyText = CurrentButtonTarget.GetComponentInChildren<Text>();
        CurrentButtonLabel = legacyText != null ? legacyText.text : string.Empty;
    }

    private PhysicalButton FindPhysicalButtonAtScreenCenter()
    {
        var ray = Camera.main.ScreenPointToRay(GetScreenCenter());
        if (!Physics.Raycast(ray, out var hit)) return null;
        var button = hit.collider.GetComponentInParent<PhysicalButton>();
        return button != null && button.CanInteract && button.IsButtonCollider(hit.collider) ? button : null;
    }

    private Button FindButtonAtScreenCenter()
    {
        var pointerData = new PointerEventData(EventSystem.current) { position = GetScreenCenter() };
        var raycasters = FindObjectsByType<GraphicRaycaster>();
        var raycastResults = new List<RaycastResult>();
        Button bestButton = null;
        var bestSortingLayer = int.MinValue;
        var bestSortingOrder = int.MinValue;
        var bestDepth = int.MinValue;
        var bestDistance = float.MaxValue;

        foreach (var raycaster in raycasters)
        {
            var canvas = raycaster.GetComponent<Canvas>();
            if (!raycaster.isActiveAndEnabled || !canvas.isActiveAndEnabled || canvas.renderMode != RenderMode.WorldSpace) continue;
            raycastResults.Clear();
            raycaster.Raycast(pointerData, raycastResults);
            foreach (var result in raycastResults)
            {
                var button = result.gameObject.GetComponentInParent<Button>();
                if (button == null || !button.IsInteractable()) continue;
                var sortingLayer = SortingLayer.GetLayerValueFromID(result.sortingLayer);
                if (sortingLayer < bestSortingLayer) continue;
                if (sortingLayer == bestSortingLayer && result.sortingOrder < bestSortingOrder) continue;
                if (sortingLayer == bestSortingLayer && result.sortingOrder == bestSortingOrder && result.depth < bestDepth) continue;
                if (sortingLayer == bestSortingLayer && result.sortingOrder == bestSortingOrder && result.depth == bestDepth && result.distance >= bestDistance) continue;
                bestButton = button;
                bestSortingLayer = sortingLayer;
                bestSortingOrder = result.sortingOrder;
                bestDepth = result.depth;
                bestDistance = result.distance;
            }
        }

        return bestButton;
    }

    private void ReleasePressedButton()
    {
        if (pressedPhysicalButton != null)
        {
            pressedPhysicalButton.Release(CurrentPhysicalButtonTarget == pressedPhysicalButton);
            pressedPhysicalButton = null;
            return;
        }
        if (pressedButton == null) return;
        pressedPointerData.position = GetScreenCenter();
        pressedPointerData.pointerEnter = CurrentButtonTarget != null ? CurrentButtonTarget.gameObject : null;
        ExecuteEvents.Execute(pressedButton.gameObject, pressedPointerData, ExecuteEvents.pointerUpHandler);
        if (pressedPointerData.eligibleForClick && CurrentButtonTarget == pressedButton)
        {
            pressedPointerData.pointerClick = pressedButton.gameObject;
            ExecuteEvents.Execute(pressedButton.gameObject, pressedPointerData, ExecuteEvents.pointerClickHandler);
        }
        pressedButton = null;
        pressedPointerData = null;
    }

    private static Vector2 GetScreenCenter()
    {
        return new Vector2(Screen.width * ScreenCenter, Screen.height * ScreenCenter);
    }
}
