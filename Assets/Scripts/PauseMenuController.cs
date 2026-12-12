using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Shows a non-pausing menu with resume and quit actions.</summary>
public sealed class PauseMenuController : MonoBehaviour
{
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private Button pauseButton;
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button quitButton;
    private CursorLockMode previousCursorLockState;
    private bool previousCursorVisible;

    private void Awake()
    {
        pauseButton.onClick.AddListener(ToggleMenu);
        resumeButton.onClick.AddListener(CloseMenu);
        quitButton.onClick.AddListener(Application.Quit);
        pausePanel.SetActive(false);
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame) return;
        if (pausePanel.activeSelf)
        {
            CloseMenu();
            return;
        }
        if (UIController.Instance.CloseOpenPanels()) return;
        OpenMenu();
    }

    private void ToggleMenu()
    {
        if (pausePanel.activeSelf) CloseMenu();
        else OpenMenu();
    }

    private void OpenMenu()
    {
        previousCursorLockState = Cursor.lockState;
        previousCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        pausePanel.SetActive(true);
    }

    private void CloseMenu()
    {
        pausePanel.SetActive(false);
        Cursor.lockState = previousCursorLockState;
        Cursor.visible = previousCursorVisible;
    }
}
