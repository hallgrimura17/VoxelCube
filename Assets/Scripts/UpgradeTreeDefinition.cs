using System;
using System.Collections.Generic;
using UnityEngine;

public enum UpgradeCategory
{
    Projectiles,
    Carts,
    Currency,
    UFO,
    Magnets,
    Vaporising,
    Soul
}

public enum UpgradeEffectType
{
    MiningDamage,
    ProjectileCount,
    FireRate,
    ResourceValue,
    CartCollection,
    CartZoomies,
    UfoBeam,
    Magnet,
    CartCannon,
    MagnetRange,
    MagnetPullSpeed,
    Placeholder,
    Vacuum,
    MagnetPullMode,
    VaporisingRadius,
    VaporisingSpeed,
    SoulMastery,
    BlasterUnlock
}

public enum UpgradeDirection
{
    Damage,
    Utility,
    Collection,
    Economy
}

[Serializable]
public class UpgradeNodeDefinition
{
    public string nodeId;
    public UpgradeCategory category;
    public UpgradeDirection direction;
    public string[] prerequisiteNodeIds;
    public string title;
    [TextArea] public string description;
    public UpgradeEffectType effectType;
    public float effectAmountPerLevel;
    public int startingLevel;
    public int maxLevel = 1;
    public int[] levelCosts;
    public int[] requiredCompressionLevels;
    public bool useFixedCosts;

    /// <summary>Returns the logarithmically scaled starting price used for upgrade-node sizing and spacing.</summary>
    public float PriceLayoutScale => Mathf.Log(levelCosts[0] + 1f, 2f);
}

[CreateAssetMenu(fileName = "UpgradeTree", menuName = "Game/Upgrade Tree")]
public class UpgradeTreeDefinition : ScriptableObject
{
    public List<UpgradeNodeDefinition> nodes = new ();
}
