using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum PlayerStat
{
    MiningDamage,
    CurrencyGain,
    CubeDrops,
    MergeSurplus,
    FireRate,
    CreatureEfficiency,
    MagnetPullSpeed,
    VaporisingSpeed
}

/// <summary>Stores permanent upgrade multipliers and timed buffs for player gameplay stats.</summary>
public sealed class PlayerStatController : MonoBehaviour
{
    private const float MinimumBuffDurationSeconds = 60f;
    private const float MinimumMultiplierFontSize = 15f;
    private const float MaximumMultiplierFontSize = 25f;
    private const float MaximumMultiplierScaleAt = 10f;
    private static readonly int StatCount = Enum.GetValues(typeof(PlayerStat)).Length;
    private static readonly string[] StatDisplayNames = { "DAMAGE", "CURRENCY", "CUBE DROPS", "MERGE SURPLUS", "FIRE RATE", "CREATURE", "MAGNET", "VAPORISING" };
    private static readonly Color[] StatColors = { new(1f, 0.28f, 0.3f), new(1f, 0.82f, 0.25f), new(0.7f, 1f, 0.25f), new(0.25f, 1f, 0.48f), new(0.25f, 0.9f, 1f), new(0.3f, 0.55f, 1f), new(0.72f, 0.4f, 1f), new(1f, 0.3f, 0.72f) };
    private static readonly Color BuffTimerTextColor = Color.white;
    [SerializeField] private RectTransform buffTimerFillClip;
    [SerializeField] private TMP_Text buffTimerLabel;
    [SerializeField] private TMP_Text[] multiplierLabels;
    [SerializeField] private Image[] buffColorSegments;
    private readonly int[] buffColorCounts = new int[StatCount];
    private readonly float[] permanentMultipliers = CreateDefaultMultipliers();
    private readonly float[] startingMultipliers = CreateDefaultMultipliers();
    private readonly Dictionary<PlayerStat, TimedBuff> activeBuffs = new();
    private readonly List<PlayerStat> buffStats = new();
    private float buffTimerFullWidth;

    private struct TimedBuff
    {
        public float Multiplier;
        public float TimeRemaining;
        public float DurationSeconds;
    }

    public static PlayerStatController Instance { get; private set; }

    private void Awake()
    {
        Instance = this;
        buffTimerFullWidth = buffTimerFillClip.parent.GetComponent<RectTransform>().rect.width;
        RefreshHud();
    }

    private void Update()
    {
        buffStats.Clear();
        foreach (var pair in activeBuffs) buffStats.Add(pair.Key);
        for (var index = 0; index < buffStats.Count; index++)
        {
            var stat = buffStats[index];
            var buff = activeBuffs[stat];
            buff.TimeRemaining -= Time.deltaTime;
            if (buff.TimeRemaining <= 0f) activeBuffs.Remove(stat);
            else activeBuffs[stat] = buff;
        }
        RefreshHud();
    }

    /// <summary>Returns the combined permanent and active timed multiplier for a stat.</summary>
    public float GetMultiplier(PlayerStat stat)
    {
        var multiplier = permanentMultipliers[(int)stat];
        return activeBuffs.TryGetValue(stat, out var buff) ? multiplier * buff.Multiplier : multiplier;
    }

    /// <summary>Sets a stat's authored starting multiplier before upgrade progress is applied.</summary>
    public void SetInitialMultiplier(PlayerStat stat, float multiplier)
    {
        permanentMultipliers[(int)stat] = multiplier;
        startingMultipliers[(int)stat] = multiplier;
    }

    /// <summary>Adds a permanent upgrade bonus to a stat's multiplier.</summary>
    public void AddUpgradeBonus(PlayerStat stat, float amount)
    {
        permanentMultipliers[(int)stat] += amount;
    }

    /// <summary>Sets the color proportions displayed by the buff timer from the latest Vacuum batch.</summary>
    public void SetBuffDistribution(int[] colorCounts)
    {
        Array.Copy(colorCounts, buffColorCounts, StatCount);
        RefreshBuffDistribution();
    }

    /// <summary>Applies or refreshes a timed multiplier, retaining the stronger and longer active value.</summary>
    public void ApplyTimedMultiplier(PlayerStat stat, float multiplier, float durationSeconds)
    {
        var duration = Mathf.Max(MinimumBuffDurationSeconds, durationSeconds);
        if (activeBuffs.TryGetValue(stat, out var current))
        {
            multiplier = Mathf.Max(multiplier, current.Multiplier);
            duration = Mathf.Max(duration, current.TimeRemaining);
        }
        activeBuffs[stat] = new TimedBuff { Multiplier = multiplier, TimeRemaining = duration, DurationSeconds = duration };
    }

    private void RefreshBuffDistribution()
    {
        var totalCubes = 0;
        for (var index = 0; index < buffColorCounts.Length; index++) totalCubes += buffColorCounts[index];
        var cursor = 0f;
        for (var index = 0; index < buffColorSegments.Length; index++)
        {
            var segment = buffColorSegments[index];
            var count = buffColorCounts[index];
            segment.gameObject.SetActive(count > 0);
            if (count == 0) continue;
            var segmentRect = segment.rectTransform;
            segmentRect.anchoredPosition = new Vector2(cursor, 0f);
            var size = segmentRect.sizeDelta;
            size.x = buffTimerFullWidth * count / totalCubes;
            segmentRect.sizeDelta = size;
            cursor += size.x;
        }
    }

    private void RefreshHud()
    {
        var hasBuff = false;
        var longestRemaining = 0f;
        var longestDuration = 1f;
        foreach (var buff in activeBuffs.Values)
        {
            if (buff.TimeRemaining <= longestRemaining) continue;
            hasBuff = true;
            longestRemaining = buff.TimeRemaining;
            longestDuration = buff.DurationSeconds;
        }
        buffTimerFillClip.gameObject.SetActive(hasBuff);
        var fillAnchors = buffTimerFillClip.anchorMax;
        fillAnchors.x = hasBuff ? Mathf.Clamp01(longestRemaining / longestDuration) : 0f;
        buffTimerFillClip.anchorMax = fillAnchors;
        buffTimerLabel.text = hasBuff ? $"BUFF  {FormatDuration(longestRemaining)}" : "BUFF PENDING";
        buffTimerLabel.color = BuffTimerTextColor;
        for (var index = 0; index < multiplierLabels.Length; index++)
        {
            var label = multiplierLabels[index];
            var isActive = activeBuffs.TryGetValue((PlayerStat)index, out var buff) && buff.Multiplier > 1.001f;
            var multiplier = isActive ? buff.Multiplier : 1f;
            label.gameObject.SetActive(isActive);
            if (!isActive) continue;
            label.text = $"{StatDisplayNames[index]}  {multiplier:0.##}x";
            label.color = StatColors[index];
            label.fontSize = Mathf.Lerp(MinimumMultiplierFontSize, MaximumMultiplierFontSize, Mathf.InverseLerp(1f, MaximumMultiplierScaleAt, multiplier));
        }
        multiplierLabels[0].transform.parent.gameObject.SetActive(hasBuff);
    }

    private static string FormatDuration(float seconds)
    {
        var totalSeconds = Mathf.CeilToInt(seconds);
        return $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
    }

    /// <summary>Restores authored stat baselines without interrupting active timed buffs.</summary>
    public void ResetUpgradeMultipliers()
    {
        Array.Copy(startingMultipliers, permanentMultipliers, StatCount);
    }

    private static float[] CreateDefaultMultipliers()
    {
        var values = new float[StatCount];
        for (var index = 0; index < values.Length; index++) values[index] = 1f;
        return values;
    }
}
