using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>Navigates to the upgrade tree while keeping its panel root active.</summary>
public class UpgradeTreePanelController : MonoBehaviour, IPointerClickHandler
{
    [SerializeField] private GameObject upgradePanel;
    private RectTransform mapViewport;

    void Awake()
    {
        upgradePanel.SetActive(true);
        mapViewport = upgradePanel.transform.Find("Frame/MapViewport").GetComponent<RectTransform>();
    }

    /// <summary>Navigates the camera to the upgrade tree.</summary>
    public void TogglePanel() => FocusUpgradeTree();

    /// <summary>Navigates to the skill tree when a click lands outside the upgrade map viewport.</summary>
    public void OnPointerClick(PointerEventData eventData)
    {
        if (!RectTransformUtility.RectangleContainsScreenPoint(mapViewport, eventData.position, eventData.pressEventCamera)) ClosePanel();
    }

    /// <summary>Navigates to the skill tree without deactivating the upgrade panel.</summary>
    public void ClosePanel() => FocusSkillTree();

    /// <summary>Refreshes upgrade nodes and focuses the upgrade tree.</summary>
    public void FocusUpgradeTree()
    {
        upgradePanel.SetActive(true);
        UpgradeTreeController.Instance.RefreshNodes();
        ProgressionViewController.Instance.FocusUpgradeTree();
    }

    /// <summary>Focuses the skill tree without deactivating the upgrade panel.</summary>
    public void FocusSkillTree() => ProgressionViewController.Instance.FocusSkillTree();
}
