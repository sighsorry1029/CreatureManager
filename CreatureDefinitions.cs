using System;
using System.Collections.Generic;
using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace CreatureManager;

internal sealed class CreatureDefinition
{
    public string? Prefab { get; set; }
    public bool? Enabled { get; set; }
    public string? ClonedFrom { get; set; }
    public string? Ai { get; set; }
    public CharacterDefinition? Character { get; set; }
    public HumanoidDefinition? Humanoid { get; set; }
    public float? Scale { get; set; }
    public List<string>? Textures { get; set; }
    public AppearanceDefinition? Appearance { get; set; }
    public List<string>? AttackPrefabs { get; set; }
    public List<string>? AvailableAttackAnimations { get; set; }

    internal bool IsEnabled => Enabled != false;
}

internal sealed class AiDefinition
{
    public string? Ai { get; set; }
    public bool? Enabled { get; set; }
    public string? CopyFrom { get; set; }
    public string? ClonedFrom { get; set; }
    public BaseAiDefinition? BaseAI { get; set; }
    public MonsterAiDefinition? MonsterAI { get; set; }

    internal bool IsEnabled => Enabled != false;
}

internal sealed class BaseAiDefinition
{
    public List<string>? Senses { get; set; }
    public List<float>? IdleSound { get; set; }
    public List<string>? Movement { get; set; }
    public List<string>? Serpent { get; set; }
    public List<float>? RandomMove { get; set; }
    public List<string>? Flight { get; set; }
    public List<string>? Avoid { get; set; }
    public List<float>? Flee { get; set; }
    public List<string>? Aggressive { get; set; }
    public List<string>? Messages { get; set; }
}

internal sealed class MonsterAiDefinition
{
    public float? AlertRange { get; set; }
    public List<string>? Hunt { get; set; }
    public List<float>? Chase { get; set; }
    public List<float>? Circle { get; set; }
    public List<string>? HurtFlee { get; set; }
    public List<string>? Charge { get; set; }
    public List<string>? Sleep { get; set; }
    public bool? AvoidLand { get; set; }
}

internal sealed class AttackDefinition
{
    public string? Prefab { get; set; }
    public bool? Enabled { get; set; }
    public string? ClonedFrom { get; set; }
    public List<string>? UsedByCreatures { get; set; }
    public AttackDamageDefinition? Damage { get; set; }
    public List<string>? Attack { get; set; }
    public List<string>? StatusEffect { get; set; }
    public List<string>? Projectile { get; set; }
    public List<float>? Ai { get; set; }

    internal bool IsEnabled => Enabled != false;
}

internal sealed class ProjectileDefinition
{
    public string? Prefab { get; set; }
    public bool? Enabled { get; set; }
    public string? ClonedFrom { get; set; }
    public List<string>? UsedByAttacks { get; set; }
    public ProjectileComponentDefinition? Projectile { get; set; }
    public SpawnAbilityDefinition? SpawnAbility { get; set; }

    internal bool IsEnabled => Enabled != false;
}

internal sealed class ProjectileComponentDefinition
{
    private string? _spawnOnHit;
    private List<string>? _randomSpawnOnHit;
    private int? _randomSpawnOnHitCount;

    [YamlIgnore]
    public string? SpawnOnHit
    {
        get => _spawnOnHit;
        set
        {
            _spawnOnHit = value;
            SpawnOnHitSpecified = true;
        }
    }

    [YamlIgnore]
    public bool SpawnOnHitSpecified { get; private set; }

    [YamlMember(Alias = "spawnOnHit")]
    public ExplicitNullableYamlString? SerializedSpawnOnHit
    {
        get => SpawnOnHitSpecified ? new ExplicitNullableYamlString(_spawnOnHit) : null;
        set
        {
            _spawnOnHit = value?.Value;
            SpawnOnHitSpecified = true;
        }
    }

    public List<string>? RandomSpawnOnHit
    {
        get => _randomSpawnOnHit;
        set
        {
            _randomSpawnOnHit = value;
            RandomSpawnOnHitSpecified = true;
        }
    }

    [YamlIgnore]
    public bool RandomSpawnOnHitSpecified { get; private set; }

    public int? RandomSpawnOnHitCount
    {
        get => _randomSpawnOnHitCount;
        set
        {
            _randomSpawnOnHitCount = value;
            RandomSpawnOnHitCountSpecified = true;
        }
    }

    [YamlIgnore]
    public bool RandomSpawnOnHitCountSpecified { get; private set; }

    internal bool HasSpecifiedFields =>
        SpawnOnHitSpecified || RandomSpawnOnHitSpecified || RandomSpawnOnHitCountSpecified;
}

internal sealed class SpawnAbilityDefinition
{
    private List<string>? _spawnPrefabs;

    public List<string>? SpawnPrefabs
    {
        get => _spawnPrefabs;
        set
        {
            _spawnPrefabs = value;
            SpawnPrefabsSpecified = true;
        }
    }

    [YamlIgnore]
    public bool SpawnPrefabsSpecified { get; private set; }
}

internal sealed class ExplicitNullableYamlString : IYamlConvertible
{
    internal string? Value { get; private set; }

    public ExplicitNullableYamlString()
    {
    }

    internal ExplicitNullableYamlString(string? value)
    {
        Value = value;
    }

    public void Read(IParser parser, Type expectedType, ObjectDeserializer nestedObjectDeserializer)
    {
        Value = (string?)nestedObjectDeserializer(typeof(string));
    }

    public void Write(IEmitter emitter, ObjectSerializer nestedObjectSerializer)
    {
        nestedObjectSerializer(Value, typeof(string));
    }
}

internal sealed class FactionDefinition
{
    public string? Faction { get; set; }
    public int? Id { get; set; }
    public List<string>? Friendly { get; set; }
    public List<string>? AggravatedFriendly { get; set; }
    public List<string>? AlertedFriendly { get; set; }
}

internal static class CreatureModifierCatalog
{
    internal static readonly IReadOnlyList<string> Keys = Array.AsReadOnly(new[]
    {
        "enraged", "overwhelming", "fire", "frost", "lightning", "spirit", "armorPiercing", "staggering", "undodgeable", "attackSpeed",
        "armored", "defiant", "deathward", "regenerating", "reflection", "vortex", "adaptive", "unflinching", "chameleon", "soulbound",
        "exposed", "weakened", "withered", "crippling", "disruptive", "adrenalineDrain", "corrosive", "disorienting", "blinding", "toxicAura",
        "swift", "homing", "vampiric", "reaping", "blink", "omen", "juggernaut", "voidcaller", "necromancer", "blamer"
    });

    private static readonly HashSet<string> KeySet = new(Keys, StringComparer.OrdinalIgnoreCase);

    internal const float MaxBonus = 10f;
    internal const float MaxSpeedBonus = 2f;
    private static readonly HashSet<string> BonusKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "enraged", "overwhelming", "fire", "frost", "lightning", "spirit", "staggering",
        "reflection", "exposed", "disruptive", "corrosive", "vampiric", "reaping"
    };

    // Only ratio fields use these limits. Distances, timers and counts have their own rules.
    internal static float PowerLimit(string modifier)
    {
        if (BonusKeys.Contains(modifier)) return MaxBonus;
        return modifier.Equals("attackSpeed", StringComparison.OrdinalIgnoreCase) ||
               modifier.Equals("swift", StringComparison.OrdinalIgnoreCase) ? MaxSpeedBonus : 1f;
    }

    internal static float SecondaryPowerLimit(string modifier) =>
        modifier.Equals("disruptive", StringComparison.OrdinalIgnoreCase) ? MaxBonus : 1f;

    internal static bool IsKnown(string modifier)
    {
        return !string.IsNullOrWhiteSpace(modifier) && KeySet.Contains(modifier.Trim());
    }
}

internal enum CompanionRole
{
    None,
    Tamed,
    BloodMagicSummon
}

internal sealed class LevelDefinition
{
    private Dictionary<string, ModifierDefinition>? _modifiers;

    public string? Target { get; set; }
    public string? Biome { get; set; }
    public List<string>? Prefabs { get; set; }
    public List<float>? Level { get; set; }
    public float? Damage { get; set; }
    public float? DamagePerLevel { get; set; }
    public float? Health { get; set; }
    public float? HealthPerLevel { get; set; }
    public float? Speed { get; set; }
    public float? SpeedPerLevel { get; set; }
    public float? ScalePerLevel { get; set; }
    public List<float>? DistanceScaling { get; set; }
    public List<float>? ModifierDistanceScaling { get; set; }
    public Dictionary<string, ModifierDefinition>? Modifiers
    {
        get => _modifiers;
        set => _modifiers = value == null
            ? null
            : new Dictionary<string, ModifierDefinition>(value, StringComparer.OrdinalIgnoreCase);
    }

    public bool ModifiersCleared { get; set; }
    public CompanionRole Companion { get; set; }
    public bool EnforcerOnly { get; set; }
    public bool IsPreset { get; set; }

    internal void InheritCompanionStats(LevelDefinition fallback)
    {
        Health ??= fallback.Health;
        HealthPerLevel ??= fallback.HealthPerLevel;
        Damage ??= fallback.Damage;
        DamagePerLevel ??= fallback.DamagePerLevel;
        Speed ??= fallback.Speed;
        SpeedPerLevel ??= fallback.SpeedPerLevel;
    }
}

internal sealed class ModifierDefinition
{
    internal static bool ValidVoidcallerCastSeconds(float seconds) => seconds is >= 0.5f and <= 30f;
    internal static bool ValidVoidcallerRadius(float radius) => radius is >= 1f and <= 8f;

    public float? Chance { get; set; }
    public float? Power { get; set; }
    public float? Cooldown { get; set; }
    public int? MaxActivations { get; set; }
    public float? MaxRange { get; set; }
    // Retained for previously serialized modifier DTOs; Blink no longer consumes it.
    public string? StartEffect { get; set; }
    public float? ProcChance { get; set; }
    public float? Duration { get; set; }
    public float? SecondaryPower { get; set; }
    public float? Radius { get; set; }
    public float? MaxKarmaGain { get; set; }
    public float? FleeHealthRatio { get; set; }
    public float? RegeneratingHealthPerSecondCap { get; set; }
    public int? ReflectionDamageCap { get; set; }
    public int? ReapingHealMaxActivations { get; set; }
    public float? ReapingMaxHealthPerKill { get; set; }
    public float? ReapingMaxHealthCap { get; set; }
    public float? ReapingDamagePerKill { get; set; }
    public float? ReapingDamageCap { get; set; }
    public float? ReapingScalePerKill { get; set; }
    public float? ReapingScaleCap { get; set; }

    internal ModifierDefinition Clone()
    {
        ModifierDefinition clone = new();
        clone.OverlayFrom(this);
        return clone;
    }

    internal static void OverlayBlock(Dictionary<string, ModifierDefinition> result, ref bool fallbackBlocked,
        Dictionary<string, ModifierDefinition>? overlay, bool clear)
    {
        if (clear)
        {
            result.Clear();
            fallbackBlocked = true;
        }
        if (overlay == null) return;
        foreach (var entry in overlay)
        {
            if (result.TryGetValue(entry.Key, out var inherited)) inherited.OverlayFrom(entry.Value);
            else result.Add(entry.Key, entry.Value.Clone());
        }
    }

    internal void OverlayFrom(ModifierDefinition source)
    {
        if (source.Chance.HasValue) Chance = source.Chance;
        if (source.Power.HasValue) Power = source.Power;
        if (source.Cooldown.HasValue) Cooldown = source.Cooldown;
        if (source.MaxActivations.HasValue) MaxActivations = source.MaxActivations;
        if (source.MaxRange.HasValue) MaxRange = source.MaxRange;
        if (source.ProcChance.HasValue) ProcChance = source.ProcChance;
        if (source.ReflectionDamageCap.HasValue) ReflectionDamageCap = source.ReflectionDamageCap;
        if (source.Duration.HasValue) Duration = source.Duration;
        if (source.SecondaryPower.HasValue) SecondaryPower = source.SecondaryPower;
        if (source.Radius.HasValue) Radius = source.Radius;
        if (source.MaxKarmaGain.HasValue) MaxKarmaGain = source.MaxKarmaGain;
        if (source.FleeHealthRatio.HasValue) FleeHealthRatio = source.FleeHealthRatio;
        if (source.RegeneratingHealthPerSecondCap.HasValue)
            RegeneratingHealthPerSecondCap = source.RegeneratingHealthPerSecondCap;
        if (source.ReapingHealMaxActivations.HasValue) ReapingHealMaxActivations = source.ReapingHealMaxActivations;
        if (source.ReapingMaxHealthPerKill.HasValue) ReapingMaxHealthPerKill = source.ReapingMaxHealthPerKill;
        if (source.ReapingMaxHealthCap.HasValue) ReapingMaxHealthCap = source.ReapingMaxHealthCap;
        if (source.ReapingDamagePerKill.HasValue) ReapingDamagePerKill = source.ReapingDamagePerKill;
        if (source.ReapingDamageCap.HasValue) ReapingDamageCap = source.ReapingDamageCap;
        if (source.ReapingScalePerKill.HasValue) ReapingScalePerKill = source.ReapingScalePerKill;
        if (source.ReapingScaleCap.HasValue) ReapingScaleCap = source.ReapingScaleCap;
    }
}

internal sealed class ModifierChanceDefinition
{
    private readonly Dictionary<string, float> _values = new(StringComparer.OrdinalIgnoreCase);

    internal float? Get(string modifier)
    {
        return _values.TryGetValue(modifier, out float chance) ? chance : null;
    }

    internal void Set(string modifier, float chance)
    {
        _values[modifier] = chance;
    }
}

internal sealed class ModifierPowerDefinition
{
    private readonly Dictionary<string, float> _values = new(StringComparer.OrdinalIgnoreCase);

    internal float? Get(string modifier)
    {
        return _values.TryGetValue(modifier, out float power) ? power : null;
    }

    internal void Set(string modifier, float power)
    {
        _values[modifier] = power;
    }

    public float? DeathwardCooldown { get; set; }
    public float? VoidcallerDelay { get; set; }
    public float? VoidcallerRadius { get; set; }
    public float? VoidcallerHeight { get; set; }
    public int? SoulboundLimit { get; set; }
    public float? SoulboundCooldown { get; set; }
    public int? NecromancerMaxRaises { get; set; }
    public int? DeathwardMaxActivations { get; set; }
    public float? RegeneratingHealthPerSecondCap { get; set; }
    public float? ReflectionProcChance { get; set; }

    public float? ExposedDuration { get; set; }
    public float? WeakenedDuration { get; set; }
    public float? WitheredDuration { get; set; }
    public float? CripplingJump { get; set; }
    public float? CripplingDuration { get; set; }
    public float? DisruptiveEitr { get; set; }
    public float? DisruptiveDuration { get; set; }
    public float? AdrenalineDrainGainReduction { get; set; }
    public float? AdrenalineDrainDuration { get; set; }
    public float? CorrosionPerSecond { get; set; }
    public float? CorrosiveDuration { get; set; }
    public float? DisorientingDuration { get; set; }
    public float? BlindingDuration { get; set; }

    public int? ReapingHealMaxActivations { get; set; }
    public float? ReapingMaxHealthPerKill { get; set; }
    public float? ReapingMaxHealthCap { get; set; }
    public float? ReapingDamagePerKill { get; set; }
    public float? ReapingDamageCap { get; set; }
    public float? ReapingScalePerKill { get; set; }
    public float? ReapingScaleCap { get; set; }
    public float? BlinkCooldown { get; set; }
    public float? BlinkMaxRange { get; set; }
    public float? KnockbackCooldown { get; set; }
    public float? BlamerMaxKarmaGain { get; set; }
    public float? BlamerFleeHealthRatio { get; set; }
}

internal sealed class AttackDamageDefinition
{
    public float? Damage { get; set; }
    public float? Blunt { get; set; }
    public float? Slash { get; set; }
    public float? Pierce { get; set; }
    public float? Chop { get; set; }
    public float? Pickaxe { get; set; }
    public float? Fire { get; set; }
    public float? Frost { get; set; }
    public float? Lightning { get; set; }
    public float? Poison { get; set; }
    public float? Spirit { get; set; }
    public float? AttackForce { get; set; }
    public int? ToolTier { get; set; }
}

internal sealed class CharacterDefinition
{
    public string? Name { get; set; }
    public string? Faction { get; set; }
    public string? Boss { get; set; }
    public string? DefeatSetGlobalKey { get; set; }
    public string? Health { get; set; }
    public DamageModifiersDefinition? DamageModifiers { get; set; }
    public string? Speed { get; set; }
    public string? Jump { get; set; }
    public string? Swim { get; set; }
    public string? Flight { get; set; }
}

internal sealed class DamageModifiersDefinition
{
    public string? Blunt { get; set; }
    public string? Slash { get; set; }
    public string? Pierce { get; set; }
    public string? Chop { get; set; }
    public string? Pickaxe { get; set; }
    public string? Fire { get; set; }
    public string? Frost { get; set; }
    public string? Lightning { get; set; }
    public string? Poison { get; set; }
    public string? Spirit { get; set; }
}

internal sealed class HumanoidDefinition
{
    public List<string>? DefaultItems { get; set; }
    public List<string>? RandomWeapon { get; set; }
    public List<string>? RandomArmor { get; set; }
    public List<string>? RandomHair { get; set; }
    public List<string>? RandomShield { get; set; }
    public List<string>? RandomItems { get; set; }
    public List<string>? RandomSets { get; set; }
}

internal sealed class AppearanceDefinition
{
    private string? _hair;
    private string? _beard;

    public string? Hair
    {
        get => _hair;
        set => _hair = value != null && string.IsNullOrWhiteSpace(value) ? "" : value;
    }

    public string? Beard
    {
        get => _beard;
        set => _beard = value != null && string.IsNullOrWhiteSpace(value) ? "" : value;
    }

    public string? HairColor { get; set; }
    public string? SkinColor { get; set; }
    public int? ModelIndex { get; set; }

    internal bool HasSpecifiedFields =>
        Hair != null ||
        Beard != null ||
        HairColor != null ||
        SkinColor != null ||
        ModelIndex.HasValue;
}
