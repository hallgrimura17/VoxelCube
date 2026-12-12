using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Owns shared UI references and exposes UI operations to gameplay systems.</summary>
public class UIController : MonoBehaviour
{
    private const float CurrencyPulseDuration = 0.2f;
    private const float CurrencyPulseScale = 1.2f;
    private static readonly Color CurrencyColor = new(1f, 0.82f, 0.2f, 1f);
    public static UIController Instance { get; private set; }
    [SerializeField] private TMP_Text currencyText;
    [SerializeField] private TMP_Text soulCoreCountText;
    [SerializeField] private Button soulCorePurchaseButton;
    [SerializeField] private TMP_Text soulCorePurchaseText;
    [SerializeField] private SoulCoreCreatureUIReferences[] soulCoreCreatures;
    [SerializeField] private Image spawnModeIcon;
    private double soulCorePurchasePrice;
    private readonly HashSet<GameObject> openPanels = new();
    private Vector3 currencyCounterBaseScale;
    private float currencyPulseTime;

    public bool IsGameplayInputBlocked
    {
        get
        {
            if (openPanels.Count > 0) return true;
            var eventSystem = EventSystem.current;
            if (eventSystem == null) return false;
            var pointerData = new PointerEventData(eventSystem) { position = Mouse.current.position.ReadValue() };
            var raycastResults = new List<RaycastResult>();
            eventSystem.RaycastAll(pointerData, raycastResults);
            foreach (var result in raycastResults)
            {
                var canvas = result.gameObject.GetComponentInParent<Canvas>();
                if (canvas == null || canvas.renderMode != RenderMode.WorldSpace) return true;
            }
            return false;
        }
    }
    public bool SpawnFromCamera { get; private set; } = true;

    private void Awake()
    {
        Instance = this;
        currencyCounterBaseScale = currencyText.rectTransform.localScale;
        currencyText.color = CurrencyColor;
        soulCorePurchaseButton.gameObject.SetActive(false);
        foreach (var creatureUI in soulCoreCreatures)
        {
            creatureUI.summonButton.interactable = false;
            creatureUI.unsummonButton.interactable = false;
            creatureUI.abilityButton.gameObject.SetActive(false);
        }
    }

    private void Update()
    {
        if (currencyPulseTime <= 0f) return;
        currencyPulseTime = Mathf.Max(0f, currencyPulseTime - Time.deltaTime);
        var progress = 1f - currencyPulseTime / CurrencyPulseDuration;
        currencyText.rectTransform.localScale = currencyCounterBaseScale * Mathf.Lerp(CurrencyPulseScale, 1f, progress);
    }

    /// <summary>Returns the currency counter's screen position for reward animations.</summary>
    public Vector2 GetCurrencyCounterScreenPosition()
    {
        return RectTransformUtility.WorldToScreenPoint(null, currencyText.rectTransform.position);
    }

    /// <summary>Triggers a brief scale pulse when a reward reaches the currency counter.</summary>
    public void PulseCurrencyCounter()
    {
        currencyPulseTime = CurrencyPulseDuration;
    }

    /// <summary>Registers or unregisters a panel as blocking gameplay input.</summary>
    public void SetPanelOpen(GameObject panel, bool isOpen)
    {
        if (isOpen) openPanels.Add(panel);
        else openPanels.Remove(panel);
    }

    /// <summary>Closes every registered panel and reports whether any were open.</summary>
    public bool CloseOpenPanels()
    {
        if (openPanels.Count == 0) return false;
        GetComponent<UpgradeTreePanelController>().ClosePanel();
        GetComponent<MasteryTreePanelController>().ClosePanel();
        return true;
    }

    /// <summary>Displays the current currency and refreshes currency-dependent UI.</summary>
    public void RefreshCurrency(double currency)
    {
        currencyText.text = $"${LargeNumberFormatter.Format(currency)}";
        currencyText.color = CurrencyColor;
        if (soulCorePurchaseButton.gameObject.activeSelf) soulCorePurchaseButton.interactable = currency >= soulCorePurchasePrice;
        UpgradeTreeController.Instance.RefreshNodes();
        UpgradeTooltip.Instance.RefreshCurrency();
    }

    /// <summary>Refreshes the compression controls after the level changes.</summary>
    public void RefreshCompressionControls()
    {
        PrestigeControls.Instance.Refresh();
    }

    /// <summary>Refreshes the hotbar after gameplay tools unlock or change.</summary>
    public void RefreshToolHotbar()
    {
        ToolHotbar.Instance.RefreshTools();
    }

    /// <summary>Connects a creature card's summon, unsummon, and ability actions.</summary>
    public void BindSoulCoreCreature(string creatureId, Action summon, Action unsummon, Action activateAbility)
    {
        var creatureUI = FindSoulCoreCreatureUI(creatureId);
        creatureUI.summonHoldButton.Initialize(summon);
        creatureUI.unsummonHoldButton.Initialize(unsummon);
        creatureUI.abilityButton.onClick.AddListener(() => activateAbility());
    }

    /// <summary>Shows or hides soul-core controls and the mastery panel toggle with Soul Mastery access.</summary>
    public void RefreshSoulMasteryVisibility(bool unlocked)
    {
        transform.Find("PlayerHUD").gameObject.SetActive(unlocked);
        if (MasteryTreePanelController.Instance != null) MasteryTreePanelController.Instance.RefreshMasteryAccess(unlocked);
    }

    /// <summary>Connects the soul-core purchase button to the purchase action.</summary>
    public void BindSoulCorePurchase(Action purchase)
    {
        soulCorePurchaseButton.onClick.AddListener(() => purchase());
    }

    /// <summary>Shows the next soul-core purchase and updates its current price and affordability.</summary>
    public void RefreshSoulCorePurchase(bool unlocked, double price)
    {
        soulCorePurchasePrice = price;
        soulCorePurchaseButton.gameObject.SetActive(unlocked);
        if (!unlocked) return;
        soulCorePurchaseText.text = $"BUY SOUL CORE\n${LargeNumberFormatter.Format(price)}";
        soulCorePurchaseButton.interactable = GameController.instance.currency >= price;
    }

    /// <summary>Refreshes the shared soul-core balance label.</summary>
    public void RefreshSoulCoreCount(int soulCores)
    {
        soulCoreCountText.text = $"{soulCores:N0}";
    }

    /// <summary>Refreshes one creature's count, cost, and summon/unsummon/ability controls.</summary>
    public void RefreshSoulCoreCreature(string creatureId, string displayName, int count, int cost, int soulCores, string abilityName, string cooldownText, bool creatureUnlocked, bool abilityUnlocked, bool abilityInteractable)
    {
        var creatureUI = FindSoulCoreCreatureUI(creatureId);
        creatureUI.countText.text = creatureUnlocked ? $"{displayName} [{count}]" : $"{displayName} [LOCKED]";
        creatureUI.costText.text = creatureUnlocked ? $"{cost}" : "LOCKED";
        creatureUI.summonButton.interactable = creatureUnlocked && soulCores >= cost;
        creatureUI.unsummonButton.interactable = count > 0;
        creatureUI.abilityButton.gameObject.SetActive(abilityUnlocked);
        creatureUI.abilityButton.interactable = abilityInteractable;
        creatureUI.abilityText.text = string.IsNullOrEmpty(cooldownText) ? abilityName : $"{abilityName}\n{cooldownText}";
    }

    /// <summary>Updates the firing-mode icon and tooltip state.</summary>
    public void SetSpawnMode(bool spawnFromCamera)
    {
        SpawnFromCamera = spawnFromCamera;
        spawnModeIcon.color = spawnFromCamera ? Color.white : Color.gray;
    }

    private SoulCoreCreatureUIReferences FindSoulCoreCreatureUI(string creatureId)
    {
        for (var index = 0; index < soulCoreCreatures.Length; index++)
            if (soulCoreCreatures[index].creatureId == creatureId) return soulCoreCreatures[index];
        return null;
    }
}
