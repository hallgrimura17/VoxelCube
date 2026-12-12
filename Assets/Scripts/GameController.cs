using Assets.Resources;
using System.Collections.Generic;
using UnityEngine.Serialization;
using Unity.Entities;
using UnityEngine;

[RequireComponent(typeof(PlayerStatController))]
public class GameController : MonoBehaviour
{
    private const string CompressionLevelSaveKey = "VoxelCube.CompressionLevel.v1";
    private const string LegacySelectedPrestigeSaveKey = "VoxelCube.SelectedPrestige.v1";
    private const string LegacyHighestPrestigeSaveKey = "VoxelCube.HighestUnlockedPrestige.v1";
    public const int MaximumCompressionLevel = 20;
    public const int DenseVoxelCount = 25576;
    /// <summary>Returns the triangular-quadratic resource and density multiplier for a compression level.</summary>
    public static int ResourceValueForCompressionLevel(int compressionLevel) => 1 + compressionLevel * (compressionLevel + 1) / 2;

    /// <summary>Returns twice the baseline full-clear earnings for a compression level, before purchased currency bonuses.</summary>
    public static double UpgradeBudgetForCompressionLevel(int compressionLevel)
    {
        var startingCurrencyMultiplier = instance == null ? 1f : instance.startingCurrencyGainMultiplier;
        return DenseVoxelCount * ResourceValueForCompressionLevel(compressionLevel) * startingCurrencyMultiplier * 2d;
    }
    public static GameController instance;


    [UnityEngine.Serialization.FormerlySerializedAs("Prestige")] public int CompressionLevel = 0;
    public double currency = 0d;
    public int resourceValue => ResourceValueForCompressionLevel(CompressionLevel);
    public float CubeHardnessMultiplier => ResourceValueForCompressionLevel(CompressionLevel);
    [SerializeField, FormerlySerializedAs("miningDamageMultiplier")] private float startingMiningDamageMultiplier = 1f;
    [SerializeField, FormerlySerializedAs("resourceValueMultiplier")] private float startingCurrencyGainMultiplier = 1f;
    public PlayerStatController Stats { get; private set; }
    public float miningDamageMultiplier => Stats.GetMultiplier(PlayerStat.MiningDamage);
    public float resourceValueMultiplier => Stats.GetMultiplier(PlayerStat.CurrencyGain);
    public float resourceSpawnImpulse = 3f;
    public float resourceCubeCenterPushImpulse = 3f;
    public float disconnectedResourcePushMultiplier = 0.25f;
    [SerializeField] private Material resourceCubeMaterial;

    public static Vector3 CubeOffset => 8 * Vector3.one;

    void Awake()
    {
        instance = this;
        Stats = GetComponent<PlayerStatController>();
        Stats.SetInitialMultiplier(PlayerStat.MiningDamage, startingMiningDamageMultiplier);
        Stats.SetInitialMultiplier(PlayerStat.CurrencyGain, startingCurrencyGainMultiplier);
        var savedCompressionLevel = PlayerPrefs.GetInt(CompressionLevelSaveKey, PlayerPrefs.GetInt(LegacySelectedPrestigeSaveKey, PlayerPrefs.GetInt(LegacyHighestPrestigeSaveKey, CompressionLevel)));
        CompressionLevel = Mathf.Clamp(savedCompressionLevel, 0, MaximumCompressionLevel);
        SaveCompressionLevel();
        CubeResourceEntityFactory.Initialize(resourceCubeMaterial);
    }

    private void OnDestroy()
    {
        CubeResourceEntityFactory.Shutdown();
    }

    void Start()
    {
        UpdateCurrencyDisplay();
    }
    public AudioSource DropAudios;
    internal void SpawnResources(IReadOnlyList<VoxelModification> modifications, Vector3 spawnOrigin, Vector3 fallbackDirection)
    {
        CubeResourceEntityFactory.SpawnResources(modifications, spawnOrigin, fallbackDirection, CubeOffset, resourceSpawnImpulse, resourceCubeCenterPushImpulse, Stats.GetMultiplier(PlayerStat.CubeDrops));
        SoundManager.instance.PlaySoundClip("VoxelDrop", DropAudios);
    }

    internal void SpawnDisconnectedResources(IReadOnlyList<VoxelModification> modifications, float impulseMultiplier = 1f)
    {
        var pushMultiplier = disconnectedResourcePushMultiplier * impulseMultiplier;
        CubeResourceEntityFactory.SpawnResources(modifications, CubeOffset, Vector3.zero, CubeOffset, resourceSpawnImpulse * pushMultiplier, resourceCubeCenterPushImpulse * pushMultiplier, Stats.GetMultiplier(PlayerStat.CubeDrops));
    }

    internal void SpawnCollapseResource(VoxelModification modification, Vector3 launchDirection, float impulseMultiplier, int tier)
    {
        var pushMultiplier = disconnectedResourcePushMultiplier * impulseMultiplier;
        var dropMultiplier = Stats.GetMultiplier(PlayerStat.CubeDrops);
        var dropCount = Mathf.FloorToInt(dropMultiplier + UnityEngine.Random.value);
        for (var index = 0; index < dropCount; index++)
        {
            var drop = modification;
            if (index > 0) drop.Position += UnityEngine.Random.insideUnitSphere * CubeResourceEntityFactory.ResourceScale * index;
            CubeResourceEntityFactory.SpawnCollapseResource(drop, launchDirection, resourceSpawnImpulse * pushMultiplier, tier);
        }
    }

    internal void SetResourceAttraction(Entity targetEntity, Vector3 destination, float range, float pullSpeed)
    {
        CubeResourceEntityFactory.SetResourceAttraction(targetEntity, destination, range, pullSpeed);
    }

    internal void ClearResourceAttraction()
    {
        CubeResourceEntityFactory.SetResourceAttraction(Entity.Null, Vector3.zero, 0f, 0f);
    }

    /// <summary>Increases compression after the voxel cube completes its collapse delay and reports whether value increased.</summary>
    public bool CompressCube()
    {
        if (CompressionLevel >= MaximumCompressionLevel) return false;
        CompressionLevel++;
        SaveCompressionLevel();
        UIController.Instance.RefreshCompressionControls();
        return true;
    }

    /// <summary>Decreases compression by one level and restores the voxel cube.</summary>
    public void DecompressCube()
    {
        if (CompressionLevel <= 0 || TerrainChunkManager.instance.IsDecompressing) return;
        CompressionLevel--;
        SaveCompressionLevel();
        TerrainChunkManager.instance.DecompressCube();
        UIController.Instance.RefreshCompressionControls();
    }

    public void AddCurrency(double amount)
    {
        currency += amount;
        UpdateCurrencyDisplay();
    }

    public bool TrySpendCurrency(double amount)
    {
        if (currency < amount) return false;
        currency -= amount;
        UpdateCurrencyDisplay();
        return true;
    }

    public double GetCurrency()
    {
        return currency;
    }

    public void ApplyUpgradeEffect(UpgradeEffectType effect, float amount)
    {
        switch (effect)
        {
            case UpgradeEffectType.MiningDamage: Stats.AddUpgradeBonus(PlayerStat.MiningDamage, amount); break;
            case UpgradeEffectType.ResourceValue: Stats.AddUpgradeBonus(PlayerStat.CurrencyGain, amount); break;
            case UpgradeEffectType.FireRate: Stats.AddUpgradeBonus(PlayerStat.FireRate, amount); break;
            case UpgradeEffectType.MagnetPullSpeed: Stats.AddUpgradeBonus(PlayerStat.MagnetPullSpeed, amount / MagnetTool.BasePullSpeed); break;
            case UpgradeEffectType.VaporisingSpeed: Stats.AddUpgradeBonus(PlayerStat.VaporisingSpeed, amount); break;
        }
    }

    internal void ResetUpgradeEffects()
    {
        Stats.ResetUpgradeMultipliers();
    }

    /// <summary>Deletes saved compression progress and its legacy keys.</summary>
    public static void ClearSavedProgress()
    {
        PlayerPrefs.DeleteKey(CompressionLevelSaveKey);
        PlayerPrefs.DeleteKey(LegacySelectedPrestigeSaveKey);
        PlayerPrefs.DeleteKey(LegacyHighestPrestigeSaveKey);
    }

    private void SaveCompressionLevel()
    {
        PlayerPrefs.SetInt(CompressionLevelSaveKey, CompressionLevel);
        PlayerPrefs.Save();
    }

    void UpdateCurrencyDisplay()
    {
        UIController.Instance.RefreshCurrency(currency);
    }
}
