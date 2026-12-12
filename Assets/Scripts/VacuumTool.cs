using System;
using System.Collections.Generic;
using TMPro;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Pulls nearby resource cubes into an eight-cube batch and converts their tiers into timed stat buffs.</summary>
public sealed class VacuumTool : PlayerTool
{
    private const int Capacity = 8;
    private const int TierColorCount = 8;
    private const float SuctionRange = 18f;
    private const float CaptureRadius = 0.8f;
    private const float SuctionSpeed = 18f;
    private const float PostBuffCooldownSeconds = 2f;
    private const float SuctionAudioFadeInSeconds = 0.3f;
    private static readonly Color EmptySlotColor = new(0.16f, 0.19f, 0.22f, 1f);
    private static readonly PlayerStat[] ColorStats = { PlayerStat.MiningDamage, PlayerStat.CurrencyGain, PlayerStat.CubeDrops, PlayerStat.MergeSurplus, PlayerStat.FireRate, PlayerStat.CreatureEfficiency, PlayerStat.MagnetPullSpeed, PlayerStat.VaporisingSpeed };
    [Serializable]
    private struct BuffTuning
    {
        public float BaseMultiplier;
        public float MultiplierPerTier;
        public float BaseDurationSeconds;
        public float DurationPerTierSeconds;
    }
    [SerializeField] private BuffTuning[] buffTuning =
    {
        new BuffTuning { BaseMultiplier = 1.75f, MultiplierPerTier = 0.2f, BaseDurationSeconds = 60f, DurationPerTierSeconds = 60f },
        new BuffTuning { BaseMultiplier = 2f, MultiplierPerTier = 0.25f, BaseDurationSeconds = 60f, DurationPerTierSeconds = 60f },
        new BuffTuning { BaseMultiplier = 1.35f, MultiplierPerTier = 0.1f, BaseDurationSeconds = 60f, DurationPerTierSeconds = 60f },
        new BuffTuning { BaseMultiplier = 1.5f, MultiplierPerTier = 0.1f, BaseDurationSeconds = 60f, DurationPerTierSeconds = 60f },
        new BuffTuning { BaseMultiplier = 1.6f, MultiplierPerTier = 0.15f, BaseDurationSeconds = 60f, DurationPerTierSeconds = 60f },
        new BuffTuning { BaseMultiplier = 1.5f, MultiplierPerTier = 0.1f, BaseDurationSeconds = 60f, DurationPerTierSeconds = 60f },
        new BuffTuning { BaseMultiplier = 1.6f, MultiplierPerTier = 0.15f, BaseDurationSeconds = 60f, DurationPerTierSeconds = 60f },
        new BuffTuning { BaseMultiplier = 2f, MultiplierPerTier = 0.25f, BaseDurationSeconds = 60f, DurationPerTierSeconds = 60f }
    };
    [SerializeField] private Image[] cubeSlots;
    [SerializeField] private TMP_Text capacityLabel;
    [SerializeField] private GameObject vacuumHud;
    private readonly List<int> storedCubeTiers = new(Capacity);
    private readonly HashSet<Entity> pulledLastFrame = new();
    private readonly HashSet<Entity> pulledThisFrame = new();
    private EntityManager entityManager;
    private EntityQuery resourceQuery;
    private World entityWorld;
    private Camera mainCamera;
    private AudioSource suctionLoopAudioSource;
    private float buffCooldownRemaining;
    private bool isSuctionActive;

    public override string DisplayName => "Vacuum";
    public override int HotbarOrder => 3;
    public override bool IsUnlocked => UpgradeController.Instance.IsInitialized && UpgradeController.Instance.GetLevel("vacuum_tool") > 0;

    private void Start()
    {
        mainCamera = Camera.main;
        suctionLoopAudioSource = GetComponent<AudioSource>();
        suctionLoopAudioSource.loop = true;
        entityWorld = World.DefaultGameObjectInjectionWorld;
        entityManager = entityWorld.EntityManager;
        resourceQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<CubeResource>(), ComponentType.ReadOnly<LocalTransform>(), ComponentType.ReadWrite<PhysicsVelocity>(), ComponentType.Exclude<Prefab>());
        RefreshDisplay();
    }

    private void Update()
    {
        if (buffCooldownRemaining > 0f)
        {
            buffCooldownRemaining = Mathf.Max(0f, buffCooldownRemaining - Time.deltaTime);
            StopSuction();
            return;
        }
        if (!IsSelected || !IsUnlocked || !Mouse.current.leftButton.isPressed || UIController.Instance.IsGameplayInputBlocked)
        {
            StopSuction();
            return;
        }
        StartSuction();
        UpdateSuctionAudio();
        var ray = mainCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
        var targetPosition = Physics.Raycast(ray, out var hit, SuctionRange * 4f) ? hit.point : ray.GetPoint(SuctionRange);
        PullNearbyResources(targetPosition);
    }

    private void PullNearbyResources(Vector3 targetPosition)
    {
        pulledThisFrame.Clear();
        var entities = resourceQuery.ToEntityArray(Allocator.Temp);
        var suctionRangeSquared = SuctionRange * SuctionRange;
        var pullSpeed = SuctionSpeed;
        var buffApplied = false;
        for (var index = 0; index < entities.Length && storedCubeTiers.Count < Capacity; index++)
        {
            var entity = entities[index];
            var resourceTransform = entityManager.GetComponentData<LocalTransform>(entity);
            var offset = targetPosition - new Vector3(resourceTransform.Position.x, resourceTransform.Position.y, resourceTransform.Position.z);
            var distanceSquared = offset.sqrMagnitude;
            if (distanceSquared > suctionRangeSquared) continue;
            var captureDistance = Mathf.Max(CaptureRadius, resourceTransform.Scale * 0.8660254f);
            if (distanceSquared <= captureDistance * captureDistance)
            {
                storedCubeTiers.Add(entityManager.GetComponentData<CubeResource>(entity).Tier);
                entityManager.DestroyEntity(entity);
                Assets.Resources.SoundManager.instance.PlaySoundClip("VacuumSuck");
                RefreshDisplay();
                if (storedCubeTiers.Count == Capacity)
                {
                    buffApplied = true;
                    break;
                }
                continue;
            }
            pulledThisFrame.Add(entity);
            var velocity = entityManager.GetComponentData<PhysicsVelocity>(entity);
            velocity.Linear = new float3(offset.normalized.x, offset.normalized.y, offset.normalized.z) * pullSpeed;
            entityManager.SetComponentData(entity, velocity);
        }
        entities.Dispose();
        ReleaseNoLongerPulledResources();
        pulledLastFrame.Clear();
        foreach (var entity in pulledThisFrame) pulledLastFrame.Add(entity);
        pulledThisFrame.Clear();
        if (buffApplied)
        {
            ApplyBatchBuffs();
            storedCubeTiers.Clear();
            RefreshDisplay();
            buffCooldownRemaining = PostBuffCooldownSeconds;
            Assets.Resources.SoundManager.instance.PlaySoundClip("BuffGet");
            StopSuction();
        }
    }

    private void ReleaseNoLongerPulledResources()
    {
        foreach (var entity in pulledLastFrame)
        {
            if (pulledThisFrame.Contains(entity) || !entityManager.Exists(entity)) continue;
            var velocity = entityManager.GetComponentData<PhysicsVelocity>(entity);
            velocity.Linear = float3.zero;
            entityManager.SetComponentData(entity, velocity);
        }
    }

    private void StartSuction()
    {
        if (isSuctionActive) return;
        isSuctionActive = true;
        Assets.Resources.SoundManager.instance.PlaySoundClip("VacuumLoop", suctionLoopAudioSource, volumeOverride: 0f);
    }

    private void UpdateSuctionAudio()
    {
        suctionLoopAudioSource.volume = Mathf.MoveTowards(suctionLoopAudioSource.volume, 1f, Time.deltaTime / SuctionAudioFadeInSeconds);
    }

    private void StopSuction()
    {
        foreach (var entity in pulledLastFrame)
        {
            if (!entityManager.Exists(entity)) continue;
            var velocity = entityManager.GetComponentData<PhysicsVelocity>(entity);
            velocity.Linear = float3.zero;
            entityManager.SetComponentData(entity, velocity);
        }
        pulledLastFrame.Clear();
        pulledThisFrame.Clear();
        if (!isSuctionActive) return;
        isSuctionActive = false;
        suctionLoopAudioSource.Stop();
        Assets.Resources.SoundManager.instance.PlaySoundClip("VacuumStop");
    }

    private void ApplyBatchBuffs()
    {
        var tierTotals = new int[TierColorCount];
        var colorCounts = new int[TierColorCount];
        for (var index = 0; index < storedCubeTiers.Count; index++)
        {
            var tier = storedCubeTiers[index];
            var colorIndex = tier % TierColorCount;
            tierTotals[colorIndex] += tier;
            colorCounts[colorIndex]++;
        }
        GameController.instance.Stats.SetBuffDistribution(colorCounts);
        for (var colorIndex = 0; colorIndex < TierColorCount; colorIndex++)
        {
            if (colorCounts[colorIndex] == 0) continue;
            var averageTier = tierTotals[colorIndex] / (float)colorCounts[colorIndex];
            var tuning = buffTuning[colorIndex];
            var multiplier = tuning.BaseMultiplier + averageTier * tuning.MultiplierPerTier;
            var duration = tuning.BaseDurationSeconds + averageTier * tuning.DurationPerTierSeconds;
            GameController.instance.Stats.ApplyTimedMultiplier(ColorStats[colorIndex], multiplier, duration);
        }
    }
    /// <summary>Shows the Vacuum HUD only while the Vacuum is unlocked.</summary>
    public void RefreshHudVisibility()
    {
        vacuumHud.SetActive(IsUnlocked);
    }



    private void RefreshDisplay()
    {
        capacityLabel.text = $"VACUUM  {storedCubeTiers.Count}/{Capacity}";
        for (var index = 0; index < cubeSlots.Length; index++) cubeSlots[index].color = index < storedCubeTiers.Count ? GetTierColor(storedCubeTiers[index]) : EmptySlotColor;
    }

    private static Color GetTierColor(int tier)
    {
        return Color.HSVToRGB((tier % TierColorCount) / (float)TierColorCount, 0.85f, 1f);
    }

    private void OnDestroy()
    {
        if (entityWorld != null && entityWorld.IsCreated)
        {
            StopSuction();
            resourceQuery.Dispose();
        }
    }
}
