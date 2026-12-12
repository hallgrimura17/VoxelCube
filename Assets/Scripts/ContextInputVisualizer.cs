using System.Text;
using TMPro;
using UnityEngine;

/// <summary>Displays controls that are currently available for the selected tool, perspective, and world-panel target.</summary>
public sealed class ContextInputVisualizer : MonoBehaviour
{
    [SerializeField] private TMP_Text contextText;
    private readonly StringBuilder displayBuilder = new();
    private string previousText = string.Empty;

    private void Update()
    {
        displayBuilder.Clear();
        var hotbar = ToolHotbar.Instance;
        var selectedTool = hotbar.SelectedTool;
        var perspective = PlayerPerspectiveController.Instance;
        var panelInteractor = WorldPanelInteractor.Instance;
        var gameplayInputAvailable = !UIController.Instance.IsGameplayInputBlocked;

        AppendLine("<b>CONTROLS</b>");
        if (gameplayInputAvailable && selectedTool.IsUnlocked && selectedTool.IsSelected)
        {
            if (selectedTool is VaporisingBeamTool) AppendLine("LMB  Hold to vaporise and mine");
            else if (selectedTool is BlasterTool) AppendLine("LMB  Hold to fire");
            else AppendLine($"LMB  Use {selectedTool.DisplayName}");
        }

        AppendLine($"RMB  {(perspective.IsCursorLocked ? "Unlock cursor" : "Lock cursor")}");
        AppendLine($"F  Change perspective ({perspective.CurrentMode})");

        if (gameplayInputAvailable && perspective.CurrentMode == PlayerPerspectiveController.PerspectiveMode.Orbit)
        {
            if (perspective.IsCursorLocked) AppendLine("Mouse  Look");
            AppendLine("Wheel  Zoom");
        }
        else if (gameplayInputAvailable && perspective.IsCursorLocked)
        {
            AppendLine("Mouse  Look");
            if (perspective.CurrentMode == PlayerPerspectiveController.PerspectiveMode.FreeCam) AppendLine("WASD / Space / Q / Ctrl  Move; Shift  Fast");
            else AppendLine("WASD  Move; Space  Jump; Ctrl  Slide; Shift  Sprint");
        }
        else if (!gameplayInputAvailable) AppendLine("Close the overlay to resume movement and tool use");

        if (panelInteractor.CurrentPhysicalButtonTarget != null || panelInteractor.CurrentButtonTarget != null) AppendLine($"E  Interact: {panelInteractor.CurrentButtonLabel}");
        else if (selectedTool is BlasterTool || selectedTool is MagnetTool) AppendLine("E  Toggle tool mode");
        if (hotbar.UnlockedToolCount > 1) AppendLine($"1–{hotbar.UnlockedToolCount}  Select tool");

        var nextText = displayBuilder.ToString();
        if (nextText == previousText) return;
        previousText = nextText;
        contextText.text = nextText;
    }

    private void AppendLine(string line)
    {
        if (displayBuilder.Length > 0) displayBuilder.AppendLine();
        displayBuilder.Append(line);
    }
}
