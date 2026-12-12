using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[Serializable]
internal sealed class UpgradeProgressSave
{
    public List<UpgradeProgressEntry> levels = new();
}

[Serializable]
internal sealed class UpgradeProgressEntry
{
    public string nodeId;
    public int level;
}

/// <summary>Tracks upgrade levels, persists purchases, and applies their gameplay effects.</summary>
public class UpgradeController : MonoBehaviour
{
    public static UpgradeController Instance { get; private set; }
    private const string UpgradeSaveFileName = "upgrades.json";
    private readonly Dictionary<string, UpgradeNodeDefinition> definitionsById = new ();
    private readonly Dictionary<string, int> levelsById = new ();
    private readonly Dictionary<string, double[]> balancedCostsById = new ();
    private bool initialized;

    private static double RoundDownToTwoSignificantFigures(double value)
    {
        var roundingUnit = Math.Pow(10d, Math.Max(0d, Math.Floor(Math.Log10(value)) - 1d));
        return Math.Floor(value / roundingUnit) * roundingUnit;
    }

    public bool IsInitialized => initialized;

    void Awake()
    {
        Instance = this;
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.f5Key.wasPressedThisFrame || !(keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed)) return;
        ResetAllProgress();
    }

    /// <summary>Clears all saved progression and reloads the active scene.</summary>
    public void ResetAllProgress()
    {
        GameController.ClearSavedProgress();
        MasterySystem.ClearSavedProgress();
        SoulCoreSystem.ClearSavedProgress();
        if (File.Exists(SavePath)) File.Delete(SavePath);
        PlayerPrefs.Save();
        var activeScene = SceneManager.GetActiveScene();
        SceneManager.LoadScene(activeScene.path);
    }

    /// <summary>Initializes upgrade levels from authored defaults or the saved progress file.</summary>
    public void Initialize(UpgradeTreeDefinition treeDefinition)
    {
        var savedProgress = LoadProgress();
        var weightedCostByCompression = new Dictionary<int, double>();
        var fixedCostByCompression = new Dictionary<int, double>();
        foreach (var definition in treeDefinition.nodes)
        {
            for (var level = definition.startingLevel; level < definition.maxLevel; level++)
            {
                var compressionLevel = definition.requiredCompressionLevels[level];
                var costsByCompression = definition.useFixedCosts ? fixedCostByCompression : weightedCostByCompression;
                costsByCompression.TryGetValue(compressionLevel, out var currentTotal);
                costsByCompression[compressionLevel] = currentTotal + definition.levelCosts[level];
            }
        }

        foreach (var definition in treeDefinition.nodes)
        {
            var level = definition.startingLevel;
            foreach (var entry in savedProgress.levels)
            {
                if (entry.nodeId != definition.nodeId) continue;
                level = Mathf.Clamp(entry.level, definition.startingLevel, definition.maxLevel);
                break;
            }
            if (definition.nodeId == "soul_mastery" && MasterySystem.Instance.SoulMasteryUnlocked) level = definition.maxLevel;
            definitionsById.Add(definition.nodeId, definition);
            levelsById.Add(definition.nodeId, level);
            var balancedCosts = new double[definition.maxLevel];
            for (var upgradeLevel = definition.startingLevel; upgradeLevel < definition.maxLevel; upgradeLevel++)
            {
                var compressionLevel = definition.requiredCompressionLevels[upgradeLevel];
                if (definition.useFixedCosts) balancedCosts[upgradeLevel] = definition.levelCosts[upgradeLevel];
                else
                {
                    weightedCostByCompression.TryGetValue(compressionLevel, out var totalWeight);
                    fixedCostByCompression.TryGetValue(compressionLevel, out var fixedCost);
                    var availableWeightedBudget = GameController.UpgradeBudgetForCompressionLevel(compressionLevel) - fixedCost;
                    var exactCost = definition.levelCosts[upgradeLevel] * (availableWeightedBudget / totalWeight);
                    balancedCosts[upgradeLevel] = RoundDownToTwoSignificantFigures(exactCost);
                }
            }
            if (definition.maxLevel - definition.startingLevel > 1)
            {
                var firstLevel = definition.startingLevel;
                var firstCost = balancedCosts[firstLevel];
                var priceIncrement = Math.Max(1d, balancedCosts[firstLevel + 1] - firstCost);
                for (var upgradeLevel = firstLevel + 1; upgradeLevel < definition.maxLevel; upgradeLevel++) balancedCosts[upgradeLevel] = firstCost + priceIncrement * (upgradeLevel - firstLevel);
            }
            balancedCostsById.Add(definition.nodeId, balancedCosts);
            for (var currentLevel = 0; currentLevel < level; currentLevel++) ApplyEffect(definition.effectType, definition.effectAmountPerLevel);
        }

        initialized = true;
        UIController.Instance.RefreshToolHotbar();
    }

    /// <summary>Returns the current purchased level for an upgrade node.</summary>
    public int GetLevel(string nodeId)
    {
        return levelsById[nodeId];
    }

    /// <summary>Returns the balanced currency price for the specified upgrade rank.</summary>
    public double GetCost(string nodeId, int level)
    {
        return balancedCostsById[nodeId][level];
    }

    /// <summary>Returns the compression level required for the node's next rank.</summary>
    public int GetRequiredCompressionLevel(string nodeId, int level)
    {
        return definitionsById[nodeId].requiredCompressionLevels[level];
    }

    /// <summary>Records one purchased level and applies its configured gameplay effect.</summary>
    public void ApplyPurchasedLevel(string nodeId)
    {
        var definition = definitionsById[nodeId];
        levelsById[nodeId]++;
        ApplyEffect(definition.effectType, definition.effectAmountPerLevel);
        SaveProgress();
        UIController.Instance.RefreshToolHotbar();
        SoulCoreSystem.Instance.RefreshAbilityUnlocks();
    }

    /// <summary>Resets purchased levels to authored starting levels and returns the total currency refund.</summary>
    public double ResetPurchasedUpgrades()
    {
        double refund = 0d;
        foreach (var definition in definitionsById.Values)
        {
            var currentLevel = levelsById[definition.nodeId];
            for (var level = definition.startingLevel; level < currentLevel; level++) refund += balancedCostsById[definition.nodeId][level];
            levelsById[definition.nodeId] = definition.startingLevel;
        }

        GameController.instance.ResetUpgradeEffects();
        MasterySystem.Instance.ResetSoulMastery();
        foreach (var blaster in FindObjectsByType<BlasterTool>()) blaster.ResetUpgradeEffects();
        foreach (var magnet in FindObjectsByType<MagnetTool>()) magnet.ResetUpgradeEffects();
        foreach (var vaporisingBeam in FindObjectsByType<VaporisingBeamTool>()) vaporisingBeam.ResetUpgradeEffects();
        foreach (var ufo in FindObjectsByType<UFOController>()) ufo.ResetUpgradeEffects();
        foreach (var definition in definitionsById.Values)
            for (var level = 0; level < definition.startingLevel; level++) ApplyEffect(definition.effectType, definition.effectAmountPerLevel);

        SaveProgress();
        UIController.Instance.RefreshToolHotbar();
        SoulCoreSystem.Instance.RefreshAbilityUnlocks();
        return refund;
    }

    /// <summary>Applies purchased ability upgrades to a newly spawned UFO.</summary>
    public void ApplyCurrentUpgrades(UFOController ufo)
    {
        if (levelsById["ufo_beam"] > 0) ufo.ApplyBeamUpgrade(definitionsById["ufo_beam"].effectAmountPerLevel);
    }

    private static string SavePath => Path.Combine(Application.persistentDataPath, UpgradeSaveFileName);

    private static UpgradeProgressSave LoadProgress()
    {
        return File.Exists(SavePath) ? JsonUtility.FromJson<UpgradeProgressSave>(File.ReadAllText(SavePath)) : new UpgradeProgressSave();
    }

    private void SaveProgress()
    {
        var save = new UpgradeProgressSave();
        foreach (var level in levelsById) save.levels.Add(new UpgradeProgressEntry { nodeId = level.Key, level = level.Value });
        File.WriteAllText(SavePath, JsonUtility.ToJson(save, true));
    }

    void ApplyEffect(UpgradeEffectType effect, float amount)
    {
        GameController.instance.ApplyUpgradeEffect(effect, amount);
        switch (effect)
        {
            case UpgradeEffectType.BlasterUnlock:
                foreach (var blaster in FindObjectsByType<BlasterTool>()) blaster.SetUnlocked(amount > 0f);
                break;
            case UpgradeEffectType.FireRate:
                break;

            case UpgradeEffectType.UfoBeam:
                foreach (var ufo in FindObjectsByType<UFOController>()) ufo.ApplyBeamUpgrade(amount);
                break;
            case UpgradeEffectType.Magnet:
                foreach (var magnet in FindObjectsByType<MagnetTool>()) magnet.ApplyMagnetUnlock(amount);
                break;
            case UpgradeEffectType.MagnetRange:
                foreach (var magnet in FindObjectsByType<MagnetTool>()) magnet.ApplyMagnetRangeUpgrade(amount);
                break;
            case UpgradeEffectType.VaporisingRadius:
                foreach (var vaporisingBeam in FindObjectsByType<VaporisingBeamTool>()) vaporisingBeam.ApplyRadiusUpgrade(amount);
                break;
            case UpgradeEffectType.SoulMastery:
                MasterySystem.Instance.UnlockSoulMastery();
                break;
            case UpgradeEffectType.Placeholder:
            case UpgradeEffectType.MagnetPullMode:
                break;
        }
    }
}
