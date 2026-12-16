using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CreatureManager;

internal static class CreatureModifierManager
{
    private static readonly Action<Character, float, short> AddSpiritDamage =
        (Action<Character, float, short>)Delegate.CreateDelegate(typeof(Action<Character, float, short>),
            HarmonyLib.AccessTools.DeclaredMethod(typeof(Character), "AddSpiritDamage", new[] { typeof(float), typeof(short) }));
    private const string AppliedKey = "CreatureManager_ModifiersApplied";
    private const string Mask64Key = "CreatureManager_ModifierMask64";
    internal const string OverwhelmingKey = "CreatureManager_OverwhelmingBonus";
    internal const string DefiantKey = "CreatureManager_DefiantReduction";
    private const string BlindingRangeKey = "CreatureManager_BlindingRange";
    private const string BlindingChanceKey = "CreatureManager_BlindingChance";
    private const string BlindingDurationKey = "CreatureManager_BlindingDuration";
    private const float OverwhelmingDefault = 0.4f;
    private const float DefiantDefault = 0.6f;
    private const string ArmoredReductionKey = "CreatureManager_ArmoredReduction";
    private const string EnragedBonusKey = "CreatureManager_EnragedBonus";
    private const string VoidcallerCooldownKey = "CreatureManager_VoidcallerCooldown";
    private const string VoidcallerDelayKey = "CreatureManager_VoidcallerWarning";
    private const string VoidcallerRadiusKey = "CreatureManager_VoidcallerRadius";
    private const string VoidcallerHeightKey = "CreatureManager_VoidcallerHeight";
    private const float VoidcallerDefaultCooldown = 25f;
    private const float VoidcallerDefaultDelay = 1f;
    private const float VoidcallerDefaultRadius = 3f;
    private const float VoidcallerDefaultHeight = 8f;
    private const string NecromancerChannelKey = "CreatureManager_NecromancerChannelSeconds";
    private const string NecromancerMaxRaisesKey = "CreatureManager_NecromancerMaxRaises";
    private const float NecromancerDefaultChannelSeconds = 3f;
    private const int NecromancerDefaultMaxRaises = 5;
    private const string DisorientingChanceKey = "CreatureManager_DisorientingChance";
    private const string DisorientingDurationKey = "CreatureManager_DisorientingDuration";
    private const string HomingStrongChanceKey = "CreatureManager_HomingStrongChance";
    private const float HomingDefaultStrongChance = 0.5f;
    private const string DeathwardHealthKey = "CreatureManager_DeathwardHealth";
    private const string DeathwardCooldownKey = "CreatureManager_DeathwardCooldown";
    private const string DeathwardMaxActivationsKey = "CreatureManager_DeathwardMaxActivations";
    private const string DeathwardActivationCountKey = "CreatureManager_DeathwardActivationCount";
    private const string DeathwardNextReadyTimeKey = "CreatureManager_DeathwardNextReadyTime";
    private const string SwiftPowerKey = "CreatureManager_SwiftPower";
    private const string RegeneratingPowerKey = "CreatureManager_RegeneratingPower";
    private const string RegeneratingHealthPerSecondCapKey = "CreatureManager_RegeneratingHealthPerSecondCap";
    private const string VampiricPowerKey = "CreatureManager_VampiricPower";
    private const string FirePowerKey = "CreatureManager_FirePower";
    private const string FrostPowerKey = "CreatureManager_FrostPower";
    private const string LightningPowerKey = "CreatureManager_LightningPower";
    private const string SpiritPowerKey = "CreatureManager_SpiritPower";
    private const string ToxicAuraPowerKey = "CreatureManager_ToxicAuraPower";
    private const string ArmorPiercingPowerKey = "CreatureManager_ArmorPiercingPower";
    private const string StaggeringPowerKey = "CreatureManager_StaggeringPower";
    private const string UndodgeableDamageReductionKey = "CreatureManager_UndodgeableDamageReduction";
    private const string AttackSpeedPowerKey = "CreatureManager_AttackSpeedPower";
    private const string ExposedChanceKey = "CreatureManager_ExposedChance";
    private const string ExposedPowerKey = "CreatureManager_ExposedPower";
    private const string ExposedDurationKey = "CreatureManager_ExposedDuration";
    private const string WeakenedChanceKey = "CreatureManager_WeakenedChance";
    private const string WeakenedPowerKey = "CreatureManager_WeakenedPower";
    private const string WeakenedDurationKey = "CreatureManager_WeakenedDuration";
    private const string WitheredChanceKey = "CreatureManager_WitheredChance";
    private const string WitheredPowerKey = "CreatureManager_WitheredPower";
    private const string WitheredDurationKey = "CreatureManager_WitheredDuration";
    private const string ReflectionPowerKey = "CreatureManager_ReflectionPower";
    private const string ReflectionChanceKey = "CreatureManager_ReflectionChance";
    private const string VortexPowerKey = "CreatureManager_VortexPower";
    private const string CripplingChanceKey = "CreatureManager_CripplingChance";
    private const string CripplingPowerKey = "CreatureManager_CripplingPower";
    private const string CripplingJumpPowerKey = "CreatureManager_CripplingJumpPower";
    private const string CripplingDurationKey = "CreatureManager_CripplingDuration";
    private const string DisruptiveChanceKey = "CreatureManager_DisruptiveChance";
    private const string DisruptivePowerKey = "CreatureManager_DisruptivePower";
    private const string DisruptiveEitrPowerKey = "CreatureManager_DisruptiveEitrPower";
    private const string DisruptiveDurationKey = "CreatureManager_DisruptiveDuration";
    private const string AdrenalineDrainChanceKey = "CreatureManager_AdrenalineDrainChance";
    private const string AdrenalineDrainPowerKey = "CreatureManager_AdrenalineDrainPower";
    private const string AdrenalineDrainGainReductionKey = "CreatureManager_AdrenalineDrainGainReduction";
    private const string AdrenalineDrainDurationKey = "CreatureManager_AdrenalineDrainDuration";
    private const string CorrosiveChanceKey = "CreatureManager_CorrosiveChance";
    private const string CorrosivePowerKey = "CreatureManager_CorrosivePower";
    private const string CorrosionPerSecondKey = "CreatureManager_CorrosionPerSecond";
    private const string CorrosiveDurationKey = "CreatureManager_CorrosiveDuration";
    private const string AdaptivePowerKey = "CreatureManager_AdaptivePower";
    private const string UnflinchingPowerKey = "CreatureManager_UnflinchingPower";
    private const string ChameleonIntervalKey = "CreatureManager_ChameleonInterval";
    private const string ChameleonTypeKey = "CreatureManager_ChameleonType";
    private const string OmenPowerKey = "CreatureManager_OmenPower";
    private const string ReapingPowerKey = "CreatureManager_ReapingPower";
    private const string ReapingHealMaxActivationsKey = "CreatureManager_ReapingHealMaxActivations";
    private const string ReapingMaxHealthPerKillKey = "CreatureManager_ReapingMaxHealthPerKill";
    private const string ReapingMaxHealthCapKey = "CreatureManager_ReapingMaxHealthCap";
    private const string ReapingDamagePerKillKey = "CreatureManager_ReapingDamagePerKill";
    private const string ReapingDamageCapKey = "CreatureManager_ReapingDamageCap";
    private const string ReapingScalePerKillKey = "CreatureManager_ReapingScalePerKill";
    private const string ReapingScaleCapKey = "CreatureManager_ReapingScaleCap";
    private const string BlinkPowerKey = "CreatureManager_BlinkPower";
    private const string BlinkCooldownKey = "CreatureManager_BlinkCooldown";
    private const string BlinkMaxRangeKey = "CreatureManager_BlinkMaxRange";
    private const string BlinkNextTimeKey = "CreatureManager_BlinkNextTime";
    private const float BlinkAlertGraceSeconds = 3f;
    private const string BlinkAlertStartTimeKey = "CreatureManager_BlinkAlertStartTime";
    private const string KnockbackPowerKey = "CreatureManager_KnockbackPower";
    private const string KnockbackCooldownKey = "CreatureManager_KnockbackCooldown";
    private const string KnockbackNextReadyTimeKey = "CreatureManager_KnockbackNextReadyTime";
    private const string BlamerKarmaPerSecondKey = "CreatureManager_BlamerKarmaPerSecond";
    private const string BlamerMaxKarmaGainKey = "CreatureManager_BlamerMaxKarmaGain";
    private const string BlamerFleeHealthRatioKey = "CreatureManager_BlamerFleeHealthRatio";
    private const string BlamerAccumulatedKarmaKey = "CreatureManager_BlamerAccumulatedKarma";
    private const string BlamerActiveKey = "CreatureManager_BlamerActive";
    private const string KarmaEnforcerKey = "CreatureManager_KarmaEnforcer";
    private const string KarmaEnforcerSummonedKey = "CreatureManager_KarmaEnforcerSummoned";
    private const string ReapingBaseMaxHealthKey = "CreatureManager_ReapingBaseMaxHealth";
    private const string ReapingHealActivationCountKey = "CreatureManager_ReapingHealActivationCount";
    private const string ReapingBonusHealthKey = "CreatureManager_ReapingBonusHealth";
    private const string ReapingDamageBonusKey = "CreatureManager_ReapingDamageBonus";
    private const string ReapingScaleBonusKey = "CreatureManager_ReapingScaleBonus";
    private const string ReapingBaseScaleKey = "CreatureManager_ReapingBaseScale";
    private const string AdaptiveTypeKey = "CreatureManager_AdaptiveType";
    private const string AdaptiveUntilKey = "CreatureManager_AdaptiveUntil";
    private const string PlayerExposedPowerKey = "CreatureManager_PlayerExposedPower";
    private const string PlayerExposedUntilKey = "CreatureManager_PlayerExposedUntil";
    private const string PlayerWeakenedPowerKey = "CreatureManager_PlayerWeakenedPower";
    private const string PlayerWeakenedUntilKey = "CreatureManager_PlayerWeakenedUntil";
    private const string PlayerWitheredPowerKey = "CreatureManager_PlayerWitheredPower";
    private const string PlayerWitheredUntilKey = "CreatureManager_PlayerWitheredUntil";
    private const string PlayerCripplingPowerKey = "CreatureManager_PlayerCripplingPower";
    private const string PlayerCripplingJumpPowerKey = "CreatureManager_PlayerCripplingJumpPower";
    private const string PlayerCripplingUntilKey = "CreatureManager_PlayerCripplingUntil";
    private const string PlayerDisruptivePowerKey = "CreatureManager_PlayerDisruptivePower";
    private const string PlayerDisruptiveEitrPowerKey = "CreatureManager_PlayerDisruptiveEitrPower";
    private const string PlayerDisruptiveUntilKey = "CreatureManager_PlayerDisruptiveUntil";
    private const string PlayerCorrosivePowerKey = "CreatureManager_PlayerCorrosivePower";
    private const string PlayerCorrosionPerSecondKey = "CreatureManager_PlayerCorrosionPerSecond";
    private const string PlayerCorrosiveUntilKey = "CreatureManager_PlayerCorrosiveUntil";
    private const string LevelContentName = "CreatureManager_LevelContent";
    private const string StarGroupName = "CreatureManager_StarGroup";
    private const string StarSlotNamePrefix = "CreatureManager_StarSlot";
    private const string StarNumberName = "CreatureManager_StarNumber";
    private const string IconContainerName = "CreatureManager_ModifierIcons";
    private const string OffenseIconSlotName = "CreatureManager_ModifierSlot_Offense";
    private const string DefenseIconSlotName = "CreatureManager_ModifierSlot_Defense";
    private const string AfflictionIconSlotName = "CreatureManager_ModifierSlot_Affliction";
    private const string SpecialIconSlotName = "CreatureManager_ModifierSlot_Special";
    private const string BlamerActiveIconName = "CreatureManager_BlamerActiveIcon";
    private const string BossLevelContentName = "CreatureManager_BossLevelContent";
    private const string ResistanceTextName = "CreatureManager_ResistanceText";
    private const string ExposedStatusName = CreatureAfflictionStatus.Prefix + "Exposed";
    private const string WeakenedStatusName = CreatureAfflictionStatus.Prefix + "Weakened";
    private const string WitheredStatusName = CreatureAfflictionStatus.Prefix + "Withered";
    private const string CripplingStatusName = CreatureAfflictionStatus.Prefix + "Crippling";
    private const string DisruptiveStatusName = CreatureAfflictionStatus.Prefix + "Disruptive";
    private const string AdrenalineDrainStatusName = CreatureAfflictionStatus.Prefix + "AdrenalineDrain";
    private const string CorrosiveStatusName = CreatureAfflictionStatus.Prefix + "Corrosive";
    private const string ReflectionDamageRequestRpc = "CreatureManager_RequestReflectionDamage";
    private const string ReflectionDamageRpc = "CreatureManager_ReflectionDamage";
    private const string ReflectionEffectRpc = "CreatureManager_ReflectionEffect";
    private const string VortexHitEffectRpc = "CreatureManager_VortexHitEffect";
    private const string VortexHitEffectRequestRpc = "CreatureManager_VortexHitEffectRequest";
    private const string DeathwardEffectRpc = "CreatureManager_DeathwardEffect";
    private const string ReapingFeedbackRpc = "CreatureManager_ReapingFeedback";
    private const string ReapingDirectKillRequestRpc = "CreatureManager_RequestReapingDirectKill";
    private const string ReapingDirectKillRpc = "CreatureManager_ReapingDirectKill";
    private const string ReapingRespawnRequestRpc = "CreatureManager_ReapingRespawn";
    private const string KnockbackCooldownRequestRpc = "CreatureManager_RequestKnockbackCooldown";
    private const string KnockbackCooldownRpc = "CreatureManager_CommitKnockbackCooldown";
    private const string BlamerKarmaRequestRpc = "CreatureManager_BlamerKarmaRequest";
    private const string BlamerKarmaResponseRpc = "CreatureManager_BlamerKarmaResponse";
    private const float ArmoredDefaultPower = 0.35f;
    private const float EnragedDefaultPower = 0.15f;
    private const float DeathwardDefaultPower = 0.2f;
    private const float DeathwardDefaultCooldown = 10f;
    private const int DeathwardDefaultMaxActivations = 3;
    private const float SwiftDefaultPower = 0.25f;
    private const float RegeneratingDefaultPower = 0.003f;
    private const float RegeneratingDefaultHealthPerSecondCap = 20f;
    private const float VampiricDefaultPower = 1f;
    private const float ElementalDefaultPower = 0.25f;
    private const float FireDefaultPower = 0.2f;
    private const float FrostDefaultPower = 0.1f;
    private const float LightningDefaultPower = 0.1f;
    private const float ToxicAuraDefaultPower = 0.1f;
    private const float ArmorPiercingDefaultPower = 0.3f;
    private const float StaggeringDefaultPower = 0.5f;
    private const float UndodgeableDefaultDamageReduction = 0.25f;
    private const float AttackSpeedDefaultPower = 0.35f;
    private const float ExposedDefaultPower = 0.2f;
    private const float WeakenedDefaultPower = 0.2f;
    private const float WitheredDefaultPower = 0.5f;
    private const float ReflectionDefaultPower = 0.2f;
    private const float ReflectionDefaultProcChance = 0.5f;
    internal const int ReflectionDefaultDamageCap = 25;
    private const float VortexDefaultPower = 0.5f;
    private const float CripplingDefaultPower = 0.5f;
    private const float DisruptiveDefaultPower = 0.5f;
    private const float DisruptiveDefaultEitrPower = 1f;
    private const float AdrenalineDrainDefaultPower = 0.5f;
    private const float AdrenalineDrainDefaultGainReduction = 0.5f;
    internal const float CorrosiveDefaultPower = 0.5f;
    internal const float DefaultCorrosionPerSecond = 0.01f;
    private const float AdaptiveDefaultPower = 0.35f;
    private const float UnflinchingDefaultPower = 1f;
    private const float ChameleonDefaultInterval = 10f;
    private const float OmenDefaultPower = 0.25f;
    private const float ReapingDefaultPower = 0.1f;
    private const int ReapingDefaultHealMaxActivations = 20;
    private const float ReapingDefaultMaxHealthPerKill = 0.1f;
    private const float ReapingDefaultMaxHealthCap = 2f;
    private const float ReapingDefaultDamagePerKill = 0f;
    private const float ReapingDefaultDamageCap = 0f;
    private const float ReapingDefaultScalePerKill = 0f;
    private const float ReapingDefaultScaleCap = 0f;
    private const float BlinkFixedProcChance = 1f;
    private const float BlinkDefaultCooldown = 6f;
    private const float BlinkDefaultMaxRange = 16f;
    private const float KnockbackMinimumDamage = 1f;
    private const float KnockbackDefaultPower = 150f;
    private const float KnockbackDefaultCooldown = 5f;
    private const float BlamerDefaultKarmaPerSecond = 1f;
    private const float BlamerTickInterval = 1f;
    private const float BlamerSaturatedRetryInterval = 5f;
    private const float BlamerDefaultMaxKarmaGain = 60f;
    private const float BlamerDefaultFleeHealthRatio = 0.75f;
    private const float BlamerKarmaRequestTimeout = 5f;
    private const float BlamerServerMinimumRequestInterval = 0.9f;
    private const float BlamerServerTargetValidationRange = 128f;
    private const float BlamerRejectionLogInterval = 10f;
    private const float BlamerGlobalRejectionLogInterval = 2f;
    private const float ReflectionServerMinimumRequestInterval = 0.05f;
    private const float ReflectionHealthSyncTimeout = 2f;
    private const float ReflectionDamageAuthorizationLifetime = 2f;
    private const float ReflectionDamageAuthorizationTolerance = 0.1f;
    private const int MaximumPendingReflectionRequests = 512;
    private const int MaximumPendingReflectionRequestsPerPeer = 64;
    private const float VortexEffectServerMinimumRequestInterval = 0.075f;
    private const float KnockbackNetworkMinimumRequestInterval = 0.05f;
    private const float ModifierRequestValidationRange = 128f;
    private const float ReapingDeathSyncTimeout = 2f;
    private const float ReapingDeathPositionTolerance = 8f;
    private const int MaximumPendingReapingDeaths = 512;
    private const int MaximumPendingReapingDeathsPerPeer = 64;
    private const int MaximumReapingRequestsPerPeerWindow = 128;
    private const double ReapingPeerRequestWindowSeconds = 1d;
    private const int MaximumAuthorizedReapingDeaths = 4096;
    private const int MaximumQueuedReapingAuthorizations = 8192;
    private const int MaximumReapingAuthorizationPruneChecksPerTick = 64;
    private const byte VortexPreResolvedFlag = 0x80;
    private const byte VortexProcFlag = 0x40;
    private const byte VortexOriginalHitTypeMask = 0x3F;
    private const float BlinkAiMaxAngle = 90f;
    private const float BlinkDestinationRadius = 2f;
    private const float DungeonBlinkSkin = 0.02f;
    private const float DungeonBlinkWallMargin = 0.05f;
    private const float DungeonBlinkMinimumDistance = 0.5f;
    private const float ReapingRadius = 24f;
    private const int InitialReapingOverlapBufferSize = 128;
    private const float InactivePlayerDebuffProbeInterval = 1f;
    private const float RuntimeModifierReprobeInterval = 1f;
    private const float ModifierHotPathValidationInterval = 1f;
    private const float HudModifierRefreshInterval = 0.25f;
    private const float DefaultAfflictionProcChance = 0.5f;
    internal const float DisorientingDefaultDuration = 2f;
    internal const float BlindingDefaultDuration = 3f;
    internal const float CripplingDefaultDuration = 4f;
    internal const float CorrosiveDefaultDuration = 5f;
    internal const float DisruptiveDefaultDuration = 6f;
    internal const float ExposedDefaultDuration = 7f;
    internal const float AdrenalineDrainDefaultDuration = 8f;
    internal const float WeakenedDefaultDuration = 9f;
    internal const float WitheredDefaultDuration = 10f;
    private const float AdaptiveDuration = 5f;
    private const float VortexEffectRequestValidationRange = 64f;
    internal const int MaxActiveModifiers = 8;
    private const int ModifierIconSize = CreatureHudLayout.RegularEffectSize;
    private const float BlamerActiveIconSize = 32f;
    private const float BlamerActiveIconGap = 2f;
    private const float LevelContentWidth = 104f;
    private const float LevelContentHeight = 20f;
    private const int StarIconSize = CreatureHudLayout.RegularStarSize;
    private const int StarLayerBaseSize = 16;
    private const float StarNumberBaseFontSize = 15f;
    private const float StarNumberBaseWidth = 20f;
    private const float StarLayerTolerance = 5f;
    private const float LevelContentBelowHealthGap = 2f;
    private const float ResistanceTextGap = 2f;
    private const float ResistanceLineHeight = 14f;
    private const float ResistanceTextMinWidth = 150f;
    private const float BossContentWidth = 220f;
    private const int ModifierStateSnapshotVersion = 2;
    private const int MaximumModifierStateSnapshotBytes = 64 * 1024;
    private static readonly string[] SneakMethodNames = { "IsCrouching", "IsCrouch", "IsSneaking", "InSneak", "IsStealth" };
    private static readonly string[] SneakFieldNames = { "m_crouching", "m_crouch", "m_crouchToggled", "m_isCrouching", "m_isCrouch", "m_sneaking" };
    // Keep the public modifier snapshot contract explicit; level, Karma, and player-debuff state do not belong to it.
    private static readonly HashSet<int> ModifierStateKeyHashes = new[]
    {
        AppliedKey,
        Mask64Key,
        OverwhelmingKey,
        DefiantKey,
        BlindingRangeKey,
        BlindingChanceKey,
        BlindingDurationKey,
        ArmoredReductionKey,
        EnragedBonusKey,
        CreatureSoulbound.RadiusKey,
        CreatureSoulbound.LimitKey,
        CreatureSoulbound.CooldownKey,
        VoidcallerCooldownKey,
        VoidcallerDelayKey,
        VoidcallerRadiusKey,
        VoidcallerHeightKey,
        NecromancerChannelKey,
        NecromancerMaxRaisesKey,
        DisorientingChanceKey,
        DisorientingDurationKey,
        HomingStrongChanceKey,
        DeathwardHealthKey,
        DeathwardCooldownKey,
        DeathwardMaxActivationsKey,
        DeathwardActivationCountKey,
        DeathwardNextReadyTimeKey,
        SwiftPowerKey,
        RegeneratingPowerKey,
        RegeneratingHealthPerSecondCapKey,
        VampiricPowerKey,
        FirePowerKey,
        FrostPowerKey,
        LightningPowerKey,
        SpiritPowerKey,
        ToxicAuraPowerKey,
        ArmorPiercingPowerKey,
        StaggeringPowerKey,
        UndodgeableDamageReductionKey,
        AttackSpeedPowerKey,
        ExposedChanceKey,
        ExposedPowerKey,
        ExposedDurationKey,
        WeakenedChanceKey,
        WeakenedPowerKey,
        WeakenedDurationKey,
        WitheredChanceKey,
        WitheredPowerKey,
        WitheredDurationKey,
        ReflectionPowerKey,
        ReflectionChanceKey,
        VortexPowerKey,
        CripplingChanceKey,
        CripplingPowerKey,
        CripplingJumpPowerKey,
        CripplingDurationKey,
        DisruptiveChanceKey,
        DisruptivePowerKey,
        DisruptiveEitrPowerKey,
        DisruptiveDurationKey,
        AdrenalineDrainChanceKey,
        AdrenalineDrainPowerKey,
        AdrenalineDrainGainReductionKey,
        AdrenalineDrainDurationKey,
        CorrosiveChanceKey,
        CorrosivePowerKey,
        CorrosionPerSecondKey,
        CorrosiveDurationKey,
        // Old snapshots can still contain these inert values; they no longer drive an effect.
        "CreatureManager_ToxicDeathPower",
        "CreatureManager_ToxicDeathRadius",
        // Inert historical snapshot key: accepting it must not reject an otherwise valid
        // saved modifier snapshot. Effect selection no longer reads or writes this value.
        "CreatureManager_ToxicDeathTriggerEffect",
        AdaptivePowerKey,
        UnflinchingPowerKey,
        ChameleonIntervalKey,
        ChameleonTypeKey,
        OmenPowerKey,
        ReapingPowerKey,
        ReapingHealMaxActivationsKey,
        ReapingMaxHealthPerKillKey,
        ReapingMaxHealthCapKey,
        ReapingDamagePerKillKey,
        ReapingDamageCapKey,
        ReapingScalePerKillKey,
        ReapingScaleCapKey,
        BlinkPowerKey,
        BlinkCooldownKey,
        BlinkMaxRangeKey,
        // Accept old snapshots without restoring configurable Blink effects.
        "CreatureManager_BlinkStartEffect",
        BlinkNextTimeKey,
        BlinkAlertStartTimeKey,
        KnockbackPowerKey,
        KnockbackCooldownKey,
        KnockbackNextReadyTimeKey,
        BlamerKarmaPerSecondKey,
        BlamerMaxKarmaGainKey,
        BlamerFleeHealthRatioKey,
        BlamerAccumulatedKarmaKey,
        BlamerActiveKey,
        ReapingBaseMaxHealthKey,
        ReapingHealActivationCountKey,
        ReapingBonusHealthKey,
        ReapingDamageBonusKey,
        ReapingScaleBonusKey,
        ReapingBaseScaleKey,
        AdaptiveTypeKey,
        AdaptiveUntilKey
    }.Select(static key => key.GetStableHashCode()).ToHashSet();
    // Share the trigger check across models without keeping unloaded, mod-created controllers alive.
    private static ConditionalWeakTable<RuntimeAnimatorController, StrongBox<bool>> StaggerByController = new();

    private static readonly Dictionary<string, Sprite> ModifierIconSprites = new(StringComparer.Ordinal);
    private static Sprite? FallbackStarSprite;
    private static readonly ModifierSpec[] ModifierSpecs =
    {
        new(ModifierGroup.Offense, "enraged", "Enraged", ModifierMask.Enraged, EnragedBonusKey, EnragedDefaultPower, power => $"Increases blunt, slash and pierce damage by {FormatPercent(power)} after elemental conversion."),
        new(ModifierGroup.Offense, "overwhelming", "Overwhelming", ModifierMask.Overwhelming, OverwhelmingKey, OverwhelmingDefault,
            power => $"Deals up to {FormatPercent(power)} more damage in proportion to missing health."),
        new(ModifierGroup.Offense, "fire", "Fire", ModifierMask.Fire, FirePowerKey, FireDefaultPower, power => $"Converts 50% of physical and elemental damage (25% for poison and spirit) to fire before resistances. Adds {FormatPercent(power)} of the original damage as fire, counting poison and spirit at half value."),
        new(ModifierGroup.Offense, "frost", "Frost", ModifierMask.Frost, FrostPowerKey, FrostDefaultPower, power => $"Converts 50% of physical and elemental damage (25% for poison and spirit) to frost before resistances. Adds {FormatPercent(power)} of the original damage as frost, counting poison and spirit at half value."),
        new(ModifierGroup.Offense, "lightning", "Lightning", ModifierMask.Lightning, LightningPowerKey, LightningDefaultPower, power => $"Converts 50% of physical and elemental damage (25% for poison and spirit) to lightning before resistances. Adds {FormatPercent(power)} of the original damage as lightning, counting poison and spirit at half value."),
        new(ModifierGroup.Offense, "spirit", "Spirit", ModifierMask.Spirit, SpiritPowerKey, ElementalDefaultPower, power => $"Adds spirit damage equal to {FormatPercent(power)} of the original hit damage. Against players, a damaging hit adds that amount to vanilla Spirit damage-over-time; its ticks bypass resistance and armor."),
        new(ModifierGroup.Offense, "armorPiercing", "Armor Piercing", ModifierMask.ArmorPiercing, ArmorPiercingPowerKey, ArmorPiercingDefaultPower, power => $"Against players, ignores {FormatPercent(power)} of body armor for that hit."),
        new(ModifierGroup.Offense, "staggering", "Staggering", ModifierMask.Staggering, StaggeringPowerKey, StaggeringDefaultPower, power => $"Increases outgoing normal-hit and block-stagger buildup by {FormatPercent(power)}."),
        new(ModifierGroup.Offense, "undodgeable", "Undodgeable", ModifierMask.Undodgeable, UndodgeableDamageReductionKey, UndodgeableDefaultDamageReduction, power => $"Attacks against players ignore dodge invulnerability but deal {FormatPercent(power)} less damage. Blocking and parrying remain available.", ClampUndodgeableDamageReduction),
        new(ModifierGroup.Offense, "attackSpeed", "Attack Speed", ModifierMask.AttackSpeed, AttackSpeedPowerKey, AttackSpeedDefaultPower, power => $"Increases attack animation speed by {FormatPercent(power)} and shortens both weapon and creature AI attack intervals to {FormatPercent(1f / Mathf.Max(1f, 1f + power))} of normal."),

        new(ModifierGroup.Defense, "armored", "Armored", ModifierMask.Armored, ArmoredReductionKey, ArmoredDefaultPower, power => $"Reduces incoming blunt, slash, pierce, chop and pickaxe damage by {FormatPercent(power)}."),
        new(ModifierGroup.Defense, "defiant", "Defiant", ModifierMask.Defiant, DefiantKey, DefiantDefault,
            power => $"Takes up to {FormatPercent(power)} less damage in proportion to missing health.",
            power => Mathf.Clamp(power ?? DefiantDefault, 0f, 0.9f)),
        new(ModifierGroup.Defense, "deathward", "Deathward", ModifierMask.Deathward, DeathwardHealthKey, DeathwardDefaultPower, power => DescribeDeathward(power, DeathwardDefaultCooldown, DeathwardDefaultMaxActivations), ClampDeathwardHealth),
        new(ModifierGroup.Defense, "regenerating", "Regenerating", ModifierMask.Regenerating, RegeneratingPowerKey, RegeneratingDefaultPower, power => DescribeRegenerating(power, RegeneratingDefaultHealthPerSecondCap)),
        new(ModifierGroup.Defense, "reflection", "Reflection", ModifierMask.Reflection, ReflectionPowerKey, ReflectionDefaultPower, power => DescribeReflection(power, ReflectionDefaultProcChance)),
        new(ModifierGroup.Defense, "vortex", "Vortex", ModifierMask.Vortex, VortexPowerKey, VortexDefaultPower, power => $"On projectile hits, {FormatPercent(power)} proc chance to ignore all damage, push, stagger, and status effects."),
        new(ModifierGroup.Defense, "adaptive", "Adaptive", ModifierMask.Adaptive, AdaptivePowerKey, AdaptiveDefaultPower, power => $"Remembers the strongest element of the first elemental hit for {FormatSeconds(AdaptiveDuration)}. Reduces only that element by {FormatPercent(power)} on subsequent hits."),
        new(ModifierGroup.Defense, "unflinching", "Unflinching", ModifierMask.Unflinching, UnflinchingPowerKey, UnflinchingDefaultPower, _ => "Cannot be staggered by normal hits or perfect parries, preventing the vanilla double-damage stagger window."),
        new(ModifierGroup.Defense, "chameleon", "Chameleon", ModifierMask.Chameleon, ChameleonIntervalKey, ChameleonDefaultInterval, interval => DescribeChameleon(interval), ResolveChameleonInterval),
        new(ModifierGroup.Defense, "soulbound", "Soulbound", ModifierMask.Soulbound, CreatureSoulbound.RadiusKey,
            CreatureSoulbound.DefaultRadius, radius => DescribeSoulbound(radius, CreatureSoulbound.DefaultLimit, CreatureSoulbound.DefaultCooldown),
            radius => radius ?? CreatureSoulbound.DefaultRadius),

        new(ModifierGroup.Affliction, "exposed", "Exposed", ModifierMask.Exposed, ExposedPowerKey, ExposedDefaultPower, power => DescribePlayerAffliction("exposed", "make the player take", power, DefaultAfflictionProcChance, null, ExposedDefaultDuration, "more damage"), procChanceKey: ExposedChanceKey),
        new(ModifierGroup.Affliction, "weakened", "Weakened", ModifierMask.Weakened, WeakenedPowerKey, WeakenedDefaultPower, power => DescribePlayerAffliction("weakened", "make the player deal", power, DefaultAfflictionProcChance, null, WeakenedDefaultDuration, "less damage"), procChanceKey: WeakenedChanceKey),
        new(ModifierGroup.Affliction, "withered", "Withered", ModifierMask.Withered, WitheredPowerKey, WitheredDefaultPower, power => DescribePlayerAffliction("withered", "reduce the player's healing received by", power, DefaultAfflictionProcChance, null, WitheredDefaultDuration), procChanceKey: WitheredChanceKey),
        new(ModifierGroup.Affliction, "crippling", "Crippling", ModifierMask.Crippling, CripplingPowerKey, CripplingDefaultPower, power => DescribeCrippling(power, CripplingDefaultPower, DefaultAfflictionProcChance, CripplingDefaultDuration), procChanceKey: CripplingChanceKey),
        new(ModifierGroup.Affliction, "disruptive", "Disruptive", ModifierMask.Disruptive, DisruptivePowerKey, DisruptiveDefaultPower, power => DescribeDisruptive(power, DisruptiveDefaultEitrPower, DefaultAfflictionProcChance, DisruptiveDefaultDuration), procChanceKey: DisruptiveChanceKey),
        new(ModifierGroup.Affliction, "adrenalineDrain", "Adrenaline Drain", ModifierMask.AdrenalineDrain, AdrenalineDrainPowerKey, AdrenalineDrainDefaultPower, power => DescribeAdrenalineDrain(power, AdrenalineDrainDefaultGainReduction, DefaultAfflictionProcChance, AdrenalineDrainDefaultDuration), procChanceKey: AdrenalineDrainChanceKey),
        new(ModifierGroup.Affliction, "corrosive", "Corrosive", ModifierMask.Corrosive, CorrosivePowerKey, CorrosiveDefaultPower, power => DescribeCorrosive(power, DefaultCorrosionPerSecond, DefaultAfflictionProcChance, CorrosiveDefaultDuration), procChanceKey: CorrosiveChanceKey),
        new(ModifierGroup.Affliction, "disorienting", "Disorienting", ModifierMask.Disorienting, DisorientingChanceKey, DefaultAfflictionProcChance,
            chance => DescribeDisorienting(chance, DisorientingDefaultDuration), procChanceKey: DisorientingChanceKey),
        new(ModifierGroup.Affliction, "blinding", "Blinding", ModifierMask.Blinding, BlindingRangeKey, CreatureAfflictionStatus.DefaultSight,
            range => DescribeBlinding(range, DefaultAfflictionProcChance, BlindingDefaultDuration),
            range => Mathf.Clamp(range ?? CreatureAfflictionStatus.DefaultSight, 1f, 64f), procChanceKey: BlindingChanceKey),
        new(ModifierGroup.Affliction, "toxicAura", "Toxic Aura", ModifierMask.ToxicAura, ToxicAuraPowerKey, ToxicAuraDefaultPower, DescribeToxicAura),

        new(ModifierGroup.Special, "swift", "Swift", ModifierMask.Swift, SwiftPowerKey, SwiftDefaultPower, power => $"Increases movement speed, acceleration, and turning speed by {FormatPercent(power)}."),
        new(ModifierGroup.Special, "homing", "Homing", ModifierMask.Homing, HomingStrongChanceKey,
            HomingDefaultStrongChance, DescribeHoming),
        new(ModifierGroup.Special, "vampiric", "Vampiric", ModifierMask.Vampiric, VampiricPowerKey, VampiricDefaultPower, power => $"On hit, heals for {FormatPercent(power)} of direct HP loss plus fire and poison damage adjusted for the target’s resistances. Fully blocked hits and later damage ticks grant no healing."),
        new(ModifierGroup.Special, "reaping", "Reaping", ModifierMask.Reaping, ReapingPowerKey, ReapingDefaultPower, power => DescribeReaping(power, ReapingDefaultMaxHealthPerKill, ReapingDefaultDamagePerKill, ReapingDefaultScalePerKill)),
        new(ModifierGroup.Special, "blink", "Blink", ModifierMask.Blink, BlinkPowerKey, BlinkFixedProcChance, _ => DescribeBlink(BlinkDefaultCooldown, BlinkDefaultMaxRange)),
        new(ModifierGroup.Special, "omen", "Omen", ModifierMask.Omen, OmenPowerKey, OmenDefaultPower, power => $"If this creature dies within 60 seconds of player damage (1-second grace), it has a {FormatPercent(power)} chance to summon an Enforcer near the last player who damaged it. That player must be alive, connected and within 64m of the death. Tames and summons cannot trigger Omen."),
        new(ModifierGroup.Special, "juggernaut", "Juggernaut", ModifierMask.Knockback, KnockbackPowerKey, KnockbackDefaultPower, power => DescribeKnockback(power, KnockbackDefaultCooldown), ClampKnockbackPower),
        new(ModifierGroup.Special, "voidcaller", "Voidcaller", ModifierMask.Voidcaller, VoidcallerCooldownKey, VoidcallerDefaultCooldown,
            seconds => DescribeVoidcaller(seconds, VoidcallerDefaultDelay, VoidcallerDefaultRadius, VoidcallerDefaultHeight),
            seconds => seconds ?? VoidcallerDefaultCooldown),
        new(ModifierGroup.Special, "necromancer", "Necromancer", ModifierMask.Necromancer, NecromancerChannelKey, NecromancerDefaultChannelSeconds, seconds => DescribeNecromancer(seconds, NecromancerDefaultMaxRaises), ResolveNecromancerChannel),
        new(ModifierGroup.Special, "blamer", "Blamer", ModifierMask.Blamer, BlamerKarmaPerSecondKey, BlamerDefaultKarmaPerSecond, power => DescribeBlamer(power, BlamerDefaultMaxKarmaGain, BlamerDefaultFleeHealthRatio), ResolveBlamerKarmaPerSecond)
    };
    private static readonly ModifierGroup[] ModifierGroupOrder =
    {
        ModifierGroup.Offense,
        ModifierGroup.Defense,
        ModifierGroup.Affliction,
        ModifierGroup.Special
    };
    private static readonly Dictionary<string, ModifierSpec> ModifierSpecsByKey = BuildModifierSpecsByKey();
    // Resolve YAML names once. Combat reads use the same limits without string lookups.
    private static readonly ModifierMask BonusPowerMask = MaskForPowerLimit(CreatureModifierCatalog.MaxBonus);
    private static readonly ModifierMask SpeedPowerMask = MaskForPowerLimit(CreatureModifierCatalog.MaxSpeedBonus);
    private static readonly int ExposedStatusHash = ExposedStatusName.GetStableHashCode();
    private static readonly int WeakenedStatusHash = WeakenedStatusName.GetStableHashCode();
    private static readonly int WitheredStatusHash = WitheredStatusName.GetStableHashCode();
    private static readonly int CripplingStatusHash = CripplingStatusName.GetStableHashCode();
    private static readonly int DisruptiveStatusHash = DisruptiveStatusName.GetStableHashCode();
    private static readonly int AdrenalineDrainStatusHash = AdrenalineDrainStatusName.GetStableHashCode();
    internal static readonly int CorrosiveStatusHash = CorrosiveStatusName.GetStableHashCode();
    private static readonly Dictionary<int, PlayerDebuffPowers> ActivePlayerDebuffs = new();
    // Only the hit player's client owns these timers. Removing an SE must not reset its cooldown.
    private const ModifierMask OnHitAfflictions = ModifierMask.Exposed | ModifierMask.Weakened | ModifierMask.Withered |
        ModifierMask.Crippling | ModifierMask.Disruptive | ModifierMask.AdrenalineDrain | ModifierMask.Corrosive |
        ModifierMask.Disorienting | ModifierMask.Blinding;
    private static readonly Dictionary<int, PlayerRuntimeDebuffs> ActivePlayerRuntimeDebuffs = new();
    private static readonly HashSet<int> PlayerControlDebuffWakeIds = new();
    private static readonly Dictionary<int, float> NextInactivePlayerDebuffProbeTimes = new();
    private static readonly Dictionary<int, ModifierHotPathState> ModifierHotPathStates = new();
    private static readonly Dictionary<int, ModifierHudRefreshState> ModifierHudRefreshStates = new();
    private static readonly Dictionary<int, float> RuntimeModifierReprobeTimes = new();
    private static readonly Dictionary<int, float> PendingReapingHealthBonusRatios = new();
    private static readonly Dictionary<HitData, float> PendingPlayerSpiritDamage = new();
    private static readonly Dictionary<HitData, ReflectionDamageContext> PendingReflectionDamage = new();
    private static readonly HashSet<HitData> FinalDeathwardConsumedHits = new();
    private static readonly Dictionary<HitData, bool> PendingVortexProjectileDecisions = new();
    private static readonly Dictionary<HitData, KnockbackHitContext> PendingKnockbackHits = new();
    private static readonly Dictionary<int, HitData> PendingKnockbackReservations = new();
    private static readonly Dictionary<int, double> LocalKnockbackReadyTimes = new();
    private static readonly Dictionary<int, PendingBlamerKarmaRequest> PendingBlamerKarmaRequests = new();
    private static readonly Dictionary<ZDOID, ServerBlamerKarmaState> ServerBlamerKarmaStates = new();
    private static readonly Dictionary<ZDOID, float> NextBlamerRejectionLogTimes = new();
    private static readonly Dictionary<ZDOID, ServerReflectionRequestState> ServerReflectionRequestStates = new();
    private static readonly Dictionary<ReflectionPendingRequestKey, long> ServerPendingReflectionRequests = new();
    private static readonly Dictionary<long, int> ServerPendingReflectionRequestCounts = new();
    private static readonly Dictionary<ReflectionRequestKey, double> ServerReflectionNextAllowedTimes = new();
    private static readonly Dictionary<ZDOID, double> ServerVortexEffectNextAllowedTimes = new();
    private static readonly Dictionary<long, double> ServerVortexPeerNextAllowedTimes = new();
    private static readonly Dictionary<ZDOID, double> ServerKnockbackNextAllowedTimes = new();
    private static readonly Dictionary<ReapingRequestKey, long> ServerPendingReapingRequests = new();
    private static readonly Dictionary<long, int> ServerPendingReapingRequestCounts = new();
    private static readonly Dictionary<long, ReapingPeerRateState> ServerReapingPeerRateStates = new();
    private static readonly HashSet<ZDOID> ServerPendingReapingRespawns = new();
    private static readonly Dictionary<ZDOID, HashSet<ZDOID>> ServerAuthorizedReapingDeaths = new();
    private static readonly Queue<ReapingRequestKey> ServerAuthorizedReapingDeathPruneQueue = new();
    private static readonly HashSet<ReapingRequestKey> ServerQueuedReapingDeathAuthorizations = new();
    private static readonly List<ZDOID> ExpiredServerRequestCharacterIds = new();
    private static readonly List<long> ExpiredServerRequestPeerIds = new();
    private static int ServerAuthorizedReapingDeathCount;
    private static readonly Stack<BlinkAttackAiOverrideState> BlinkAttackAiOverridePool = new();
    private static readonly FieldInfo? HitRangedField = typeof(HitData).GetField("m_ranged", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static readonly EffectList SuppressedProjectileHitEffects = new();
    private static ZRoutedRpc? RegisteredRoutedRpc;
    private static FieldInfo? CachedMonsterAiTargetField;
    private static bool MonsterAiTargetLookupDone;
    private static MethodInfo? CachedSneakMethod;
    private static FieldInfo? CachedSneakField;
    private static bool SneakMemberLookupDone;
    private static int HoverRaycastMask = -1;
    private static int DungeonBlinkSolidMask;
    private static TMP_FontAsset? CachedHudFont;
    private static readonly HashSet<int> PassiveModifierProbeDoneCharacters = new();
    private static readonly HashSet<int> ActivePassiveModifierCharacters = new();
    private static readonly Dictionary<int, PassiveModifierSchedule> PassiveModifierSchedules = new();
    private static readonly Dictionary<int, Character> ActiveReapingModifierCharacters = new();
    private static readonly Dictionary<int, Character> UnqueryableReapingModifierCharacters = new();
    private static readonly HashSet<int> ReapingNearbyCandidateIds = new(InitialReapingOverlapBufferSize);
    private static readonly List<int> ReapingStaleCandidateIds = new();
    private static Collider[] ReapingOverlapBuffer = new Collider[InitialReapingOverlapBufferSize];
    private static Coroutine? PendingReapingPhysicsSync;
    private static ZNetScene? ReapingPhysicsSyncHost;
    private static readonly ChameleonDamageType[] ChameleonDamageTypes =
    {
        ChameleonDamageType.Blunt,
        ChameleonDamageType.Pierce,
        ChameleonDamageType.Slash,
        ChameleonDamageType.Fire,
        ChameleonDamageType.Poison,
        ChameleonDamageType.Lightning,
        ChameleonDamageType.Frost,
        ChameleonDamageType.Spirit
    };
    private static ConditionalWeakTable<RectTransform, HudIconState> HudIconStates = new();
    private static ConditionalWeakTable<RectTransform, BlamerAlertIconState> BlamerAlertIconStates = new();
    private static ConditionalWeakTable<RectTransform, HudContentState> HudContentStates = new();
    private static int CachedHoverFrame = -1;
    private static float CachedHoverRange;
    private static bool CachedHoverValid;
    private static Character? CachedHoveredCharacter;
    private static int CachedSneakFrame = -1;
    private static bool CachedSneakState;
    private static bool UndodgeableRuntimeFailureReported;
    private static bool DeathwardRuntimeFailureReported;
    private static int VortexHitTypeEncodingState;
    private static long NextBlamerKarmaRequestId;
    private static float NextBlamerGlobalRejectionLogTime;
    private static long NextReflectionRequestId = DateTime.UtcNow.Ticks;
    private static uint ReflectionRequestEpoch;
    private static uint ReapingDeathEpoch;
    [ThreadStatic]
    private static float BlockStaggerMultiplier;
    [ThreadStatic]
    private static UndodgeableSourceContext CurrentUndodgeableSourceContext;
    [ThreadStatic]
    private static VortexProjectileImpactContext? CurrentVortexProjectileImpact;
    [ThreadStatic]
    private static RpcDamageContext CurrentRpcDamageContext;
    [ThreadStatic]
    private static DelayedDamageTickContext CurrentDelayedDamageTickContext;

    private static void ApplyHudFont(TMP_Text target, TMP_Text? preferred = null)
    {
        if (preferred != null && preferred.font != null)
        {
            target.font = preferred.font;
            if (preferred.fontSharedMaterial != null)
            {
                target.fontSharedMaterial = preferred.fontSharedMaterial;
            }

            return;
        }

        TMP_FontAsset? font = ResolveHudFont();
        if (font != null)
        {
            target.font = font;
        }
    }

    private static TMP_FontAsset? ResolveHudFont()
    {
        if (CachedHudFont != null)
        {
            return CachedHudFont;
        }

        if (Hud.instance != null && Hud.instance.m_hoverName != null && Hud.instance.m_hoverName.font != null)
        {
            return CachedHudFont = Hud.instance.m_hoverName.font;
        }

        foreach (TMP_FontAsset font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
        {
            if (font != null && font.name == "Valheim-AveriaSansLibre")
            {
                return CachedHudFont = font;
            }
        }

        if (TMP_Settings.defaultFontAsset != null)
        {
            return CachedHudFont = TMP_Settings.defaultFontAsset;
        }

        foreach (TMP_Text text in Resources.FindObjectsOfTypeAll<TMP_Text>())
        {
            if (text != null && text.font != null)
            {
                return CachedHudFont = text.font;
            }
        }

        foreach (TMP_FontAsset font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
        {
            if (font != null)
            {
                return CachedHudFont = font;
            }
        }

        return null;
    }

    [Flags]
    internal enum ModifierMask : long
    {
        None = 0,
        Armored = 1L << 0,
        Enraged = 1L << 1,
        Deathward = 1L << 2,
        Swift = 1L << 3,
        Regenerating = 1L << 4,
        Vampiric = 1L << 5,
        Fire = 1L << 6,
        Frost = 1L << 7,
        Lightning = 1L << 8,
        ToxicAura = 1L << 9,
        ArmorPiercing = 1L << 10,
        Staggering = 1L << 11,
        AttackSpeed = 1L << 12,
        Exposed = 1L << 13,
        Weakened = 1L << 14,
        Withered = 1L << 15,
        Reflection = 1L << 16,
        Vortex = 1L << 17,
        Crippling = 1L << 18,
        Disruptive = 1L << 19,
        Adaptive = 1L << 20,
        Omen = 1L << 21,
        Reaping = 1L << 22,
        Spirit = 1L << 23,
        Blink = 1L << 24,
        Knockback = 1L << 25,
        Unflinching = 1L << 26,
        AdrenalineDrain = 1L << 27,
        Corrosive = 1L << 28,
        Undodgeable = 1L << 29,
        Chameleon = 1L << 30,
        Blamer = 1L << 31,
        Homing = 1L << 32,
        Necromancer = 1L << 33,
        Disorienting = 1L << 34,
        Voidcaller = 1L << 35,
        Soulbound = 1L << 36,
        Overwhelming = 1L << 37,
        Defiant = 1L << 38,
        Blinding = 1L << 39
    }

    private enum ModifierGroup
    {
        Offense,
        Defense,
        Affliction,
        Special
    }

    internal enum ChameleonDamageType
    {
        None,
        Blunt,
        Pierce,
        Slash,
        Fire,
        Poison,
        Lightning,
        Frost,
        Spirit
    }

    private sealed class PlayerDebuffPowers
    {
        internal float Exposed;
        internal float Weakened;
        internal float Withered;
        internal float Crippling;
        internal float CripplingJump;
        internal float Disruptive;
        internal float DisruptiveEitr;
    }

    internal sealed class VortexProjectileImpactContext
    {
        internal VortexProjectileImpactContext(Projectile projectile, Character target, EffectList hitEffects)
        {
            Projectile = projectile;
            Target = target;
            OriginalHitEffects = hitEffects;
        }

        internal Projectile Projectile { get; }
        internal Character Target { get; }
        internal EffectList OriginalHitEffects { get; }
        internal bool DecisionWritten { get; set; }
        internal bool HitEffectsSuppressed { get; set; }
    }

    internal struct VortexProjectileImpactScopeState
    {
        internal VortexProjectileImpactScopeState(
            VortexProjectileImpactContext? current,
            VortexProjectileImpactContext? previous,
            bool changed)
        {
            Current = current;
            Previous = previous;
            Changed = changed;
        }

        internal VortexProjectileImpactContext? Current { get; }
        internal VortexProjectileImpactContext? Previous { get; }
        internal bool Changed { get; }
    }

    internal struct VortexDirectProjectileDamageState
    {
        internal VortexDirectProjectileDamageState(HitData hit, HitData.HitType originalHitType)
        {
            Hit = hit;
            OriginalHitType = originalHitType;
        }

        internal HitData? Hit { get; }
        internal HitData.HitType OriginalHitType { get; }
        internal bool IsActive => Hit != null;
    }

    private sealed class PlayerRuntimeDebuffs
    {
        internal bool MovementApplied;
        internal float MovementPower;
        internal float JumpPower;
        internal float OriginalCrouchSpeed;
        internal float OriginalWalkSpeed;
        internal float OriginalSpeed;
        internal float OriginalRunSpeed;
        internal float OriginalJumpForce;
        internal float OriginalJumpForceForward;
        internal float AppliedCrouchSpeed;
        internal float AppliedWalkSpeed;
        internal float AppliedSpeed;
        internal float AppliedRunSpeed;
        internal float AppliedJumpForce;
        internal float AppliedJumpForceForward;
    }

    private sealed class PassiveModifierSchedule
    {
        internal float NextRegeneration;
        internal float NextChameleon;
        internal float NextBlamer;
        internal float NextToxicAura;
        internal float NextVoidcaller;
    }

    private enum BlamerKarmaAddResult
    {
        Failed,
        Added,
        Saturated,
        Pending
    }

    private sealed class PendingBlamerKarmaRequest
    {
        internal long RequestId;
        internal float SentAt;
        internal ZDOID TargetId;
    }

    private sealed class ServerBlamerKarmaState
    {
        internal float Accumulated;
        internal float NextAllowedTime;
        internal long RequestOwner;
        internal long LastRequestId;
        internal bool HasCachedResponse;
        internal BlamerKarmaAddResult LastResult;
        internal float LastResponseAccumulated;
    }

    private sealed class ServerReflectionRequestState
    {
        internal bool RequestOwnerInitialized;
        internal long RequestOwner;
        internal long LastRequestId;
        internal float LastObservedHealth = float.NaN;
        internal float UnclaimedDamage;
        internal float UnclaimedDamageUntil;
    }

    private sealed class ReapingPeerRateState
    {
        internal double WindowStart;
        internal int RequestCount;
    }

    private readonly struct ReflectionPendingRequestKey : IEquatable<ReflectionPendingRequestKey>
    {
        internal ReflectionPendingRequestKey(ZDOID source, ZDOID target, long requestId)
        {
            Source = source;
            Target = target;
            RequestId = requestId;
        }

        internal ZDOID Source { get; }
        internal ZDOID Target { get; }
        internal long RequestId { get; }

        public bool Equals(ReflectionPendingRequestKey other)
        {
            return Source.Equals(other.Source) && Target.Equals(other.Target) && RequestId == other.RequestId;
        }

        public override bool Equals(object? obj)
        {
            return obj is ReflectionPendingRequestKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (Source.GetHashCode() * 397) ^ Target.GetHashCode();
                return (hash * 397) ^ RequestId.GetHashCode();
            }
        }
    }

    private readonly struct ReflectionRequestKey : IEquatable<ReflectionRequestKey>
    {
        internal ReflectionRequestKey(ZDOID source, ZDOID target)
        {
            Source = source;
            Target = target;
        }

        internal ZDOID Source { get; }
        internal ZDOID Target { get; }

        public bool Equals(ReflectionRequestKey other)
        {
            return Source.Equals(other.Source) && Target.Equals(other.Target);
        }

        public override bool Equals(object? obj)
        {
            return obj is ReflectionRequestKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (Source.GetHashCode() * 397) ^ Target.GetHashCode();
            }
        }
    }

    private readonly struct ReapingRequestKey : IEquatable<ReapingRequestKey>
    {
        internal ReapingRequestKey(ZDOID reaper, ZDOID dead)
        {
            Reaper = reaper;
            Dead = dead;
        }

        internal ZDOID Reaper { get; }
        internal ZDOID Dead { get; }

        public bool Equals(ReapingRequestKey other)
        {
            return Reaper.Equals(other.Reaper) && Dead.Equals(other.Dead);
        }

        public override bool Equals(object? obj)
        {
            return obj is ReapingRequestKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (Reaper.GetHashCode() * 397) ^ Dead.GetHashCode();
            }
        }
    }

    private sealed class ModifierHotPathState
    {
        internal Character Character = null!;
        internal ModifierMask Mask;
        internal float SwiftFactor = 1f;
        internal float AttackSpeedFactor = 1f;
        internal bool UndodgeableEffectActive;
        internal float UndodgeableDamageReduction;
        internal int EligibilityFrame = -1;
        internal bool EffectsAllowed;
        internal float NextValidationTime;
    }

    private sealed class ModifierHudRefreshState
    {
        internal Character Character = null!;
        internal GameObject? HudGui;
        internal float NextRefreshTime;
        internal bool Result;
        internal ModifierMask Visible;
        internal bool HideDeathward;
        internal float ArmoredReduction;
        internal float EnragedBonus;
        internal bool BlamerActive;
    }

    private sealed class HudIconState
    {
        internal bool Initialized;
        internal bool SlotsInitialized;
        internal ModifierMask Visible;
        internal int Armored;
        internal int Enraged;
        internal CreatureManagerPlugin.ModifierIconLayout Layout;
        internal readonly Image?[] Slots = new Image?[MaxActiveModifiers];
        internal Image? DeathwardIcon;
        internal bool HideDeathward;

        internal bool Matches(
            ModifierMask visible,
            int armored,
            int enraged,
            CreatureManagerPlugin.ModifierIconLayout layout)
        {
            return Initialized && Visible == visible && Armored == armored && Enraged == enraged && Layout == layout;
        }

        internal void Set(
            ModifierMask visible,
            int armored,
            int enraged,
            CreatureManagerPlugin.ModifierIconLayout layout)
        {
            Initialized = true;
            Visible = visible;
            Armored = armored;
            Enraged = enraged;
            Layout = layout;
            HideDeathward = false;
            DeathwardIcon = null;
        }
    }

    private sealed class BlamerAlertIconState
    {
        internal Image? Icon;
        internal bool VisibilityInitialized;
        internal bool Visible;
    }

    private sealed class HudDecorationState
    {
        internal readonly CreatureHudIconGrid Grid = new();
        internal readonly List<RectTransform> Stars = new();
        internal int LastStars = -1, LastColumns, LastPitch;
        internal RectTransform? StarGroup, Sources;
        internal TextMeshProUGUI? Number;
    }

    private static ConditionalWeakTable<RectTransform, HudDecorationState> HudDecorations = new();

    private sealed class HudContentState
    {
        internal bool LevelContentSearched;
        internal RectTransform? LevelContent;
        internal bool BossContentSearched;
        internal RectTransform? BossContent;
        internal bool ResistanceTextSearched;
        internal TextMeshProUGUI? ResistanceText;
        internal string?[]? ResistanceLabels;
        internal string ResistanceContent = "";
        internal int ResistanceLineCount;
    }

    private readonly struct ReapingSettings
    {
        internal ReapingSettings(
            float healPerKill,
            int healMaxActivations,
            float maxHealthPerKill,
            float maxHealthCap,
            float damagePerKill,
            float damageCap,
            float scalePerKill,
            float scaleCap)
        {
            HealPerKill = Mathf.Max(0f, healPerKill);
            HealMaxActivations = Math.Max(1, healMaxActivations);
            MaxHealthPerKill = Mathf.Max(0f, maxHealthPerKill);
            MaxHealthCap = Mathf.Max(0f, maxHealthCap);
            DamagePerKill = Mathf.Max(0f, damagePerKill);
            DamageCap = Mathf.Max(0f, damageCap);
            ScalePerKill = Mathf.Max(0f, scalePerKill);
            ScaleCap = Mathf.Max(0f, scaleCap);
        }

        internal float HealPerKill { get; }
        internal int HealMaxActivations { get; }
        internal float MaxHealthPerKill { get; }
        internal float MaxHealthCap { get; }
        internal float DamagePerKill { get; }
        internal float DamageCap { get; }
        internal float ScalePerKill { get; }
        internal float ScaleCap { get; }
        internal bool HasAnyGain => HealPerKill > 0f && HealMaxActivations > 0 || (MaxHealthPerKill > 0f && MaxHealthCap > 0f) ||
                                     (DamagePerKill > 0f && DamageCap > 0f) ||
                                    (ScalePerKill > 0f && ScaleCap > 0f);
    }

    internal sealed class BlinkAttackAiOverrideState
    {
        private readonly List<Entry> _entries = new();

        internal int Count => _entries.Count;

        internal void Override(ItemDrop.ItemData.SharedData shared, float maxRange, float maxAngle)
        {
            foreach (Entry entry in _entries)
            {
                if (ReferenceEquals(entry.Shared, shared))
                {
                    return;
                }
            }

            float expandedRange = Mathf.Max(shared.m_aiAttackRange, maxRange);
            float expandedAngle = Mathf.Max(shared.m_aiAttackMaxAngle, maxAngle);
            if (Mathf.Approximately(expandedRange, shared.m_aiAttackRange) &&
                Mathf.Approximately(expandedAngle, shared.m_aiAttackMaxAngle))
            {
                return;
            }

            _entries.Add(new Entry(shared, shared.m_aiAttackRange, shared.m_aiAttackMaxAngle));
            shared.m_aiAttackRange = expandedRange;
            shared.m_aiAttackMaxAngle = expandedAngle;
        }

        internal void Restore()
        {
            for (int index = _entries.Count - 1; index >= 0; index--)
            {
                Entry entry = _entries[index];
                entry.Shared.m_aiAttackRange = entry.Range;
                entry.Shared.m_aiAttackMaxAngle = entry.MaxAngle;
            }

            _entries.Clear();
        }

        private readonly struct Entry
        {
            internal Entry(ItemDrop.ItemData.SharedData shared, float range, float maxAngle)
            {
                Shared = shared;
                Range = range;
                MaxAngle = maxAngle;
            }

            internal ItemDrop.ItemData.SharedData Shared { get; }
            internal float Range { get; }
            internal float MaxAngle { get; }
        }
    }

    internal struct RpcDamageContext
    {
        internal Character? Target;
        internal HitData? Hit;
        internal float ArmorPiercing;
        internal float ResolvedDelayedDamage;
        internal bool DelayedDamageCaptured;
        internal bool StaggerSuppressed;
        internal Character? ParryImmuneAttacker;
        internal Character? VampiricAttacker;
        internal float VampiricPower;
        internal float FireBeforeBlock;
        internal float PoisonBeforeBlock;
        internal float FireBeforeResistance;
        internal float PoisonBeforeResistance;
        internal float VampiricElementalDamage;
    }

    internal struct DelayedDamageTickContext
    {
        internal Character? Target;
        internal HitData.HitType HitType;
    }

    internal readonly struct RpcDamageScopeState
    {
        private readonly RpcDamageContext _previous;

        internal RpcDamageScopeState(
            RpcDamageContext previous,
            ChameleonDamageOverrideState chameleon)
        {
            _previous = previous;
            Chameleon = chameleon;
            Changed = true;
        }

        internal ChameleonDamageOverrideState Chameleon { get; }
        internal RpcDamageContext Previous => _previous;
        internal bool Changed { get; }
    }

    internal readonly struct DelayedDamageTickScopeState
    {
        private readonly DelayedDamageTickContext _previous;

        internal DelayedDamageTickScopeState(DelayedDamageTickContext previous)
        {
            _previous = previous;
            Changed = true;
        }

        internal DelayedDamageTickContext Previous => _previous;
        internal bool Changed { get; }
    }

    internal readonly struct ChameleonDamageOverrideState
    {
        internal ChameleonDamageOverrideState(
            Character target,
            HitData.DamageModifiers original,
            ChameleonDamageType damageType)
        {
            Target = target;
            Original = original;
            DamageType = damageType;
        }

        internal Character? Target { get; }
        internal HitData.DamageModifiers Original { get; }
        internal ChameleonDamageType DamageType { get; }
        internal bool IsActive => Target != null;
    }

    internal enum UndodgeableSourcePath
    {
        None = 0,
        Melee = 1,
        Area = 2,
        ProjectileTarget = 3,
        AoeTarget = 4
    }

    internal struct UndodgeableSourceContext
    {
        internal UndodgeableSourceContext(
            Character attacker,
            Player? intendedTarget,
            UndodgeableSourcePath path,
            bool sourceDodgeable)
        {
            Attacker = attacker;
            IntendedTarget = intendedTarget;
            Path = path;
            SourceDodgeable = sourceDodgeable;
        }

        internal Character? Attacker { get; }
        internal Player? IntendedTarget { get; }
        internal UndodgeableSourcePath Path { get; }
        internal bool SourceDodgeable { get; }
        internal bool IsActive => Attacker != null && SourceDodgeable;
    }

    internal readonly struct UndodgeableSourceScopeState
    {
        internal UndodgeableSourceScopeState(UndodgeableSourceContext previous, bool changed)
        {
            Previous = previous;
            Changed = changed;
        }

        internal UndodgeableSourceContext Previous { get; }
        internal bool Changed { get; }
    }

    internal struct UndodgeableScopeState
    {
        internal UndodgeableScopeState(UndodgeableSourceScopeState source)
        {
            Source = source;
        }

        internal UndodgeableSourceScopeState Source { get; }
        internal bool IsActive => Source.Changed;
    }

    internal struct UndodgeableDamageScopeState
    {
        internal UndodgeableDamageScopeState(UndodgeableSourceContext restore, bool changed)
        {
            Restore = restore;
            Changed = changed;
        }

        internal UndodgeableSourceContext Restore { get; }
        internal bool Changed { get; }
    }

    internal readonly struct BlamerFleeOverrideState
    {
        internal BlamerFleeOverrideState(MonsterAI monsterAI, float fleeIfLowHealth, float fleeTimeSinceHurt)
        {
            MonsterAI = monsterAI;
            FleeIfLowHealth = fleeIfLowHealth;
            FleeTimeSinceHurt = fleeTimeSinceHurt;
        }

        internal MonsterAI? MonsterAI { get; }
        internal float FleeIfLowHealth { get; }
        internal float FleeTimeSinceHurt { get; }
        internal bool IsActive => MonsterAI != null;
    }

    internal readonly struct DirectDamageState
    {
        internal DirectDamageState(
            Character? vampiricAttacker,
            float vampiricPower,
            float vampiricElementalDamage,
            Character? reflectionAttacker,
            float reflectionPower,
            float healthBefore)
        {
            VampiricAttacker = vampiricAttacker;
            VampiricPower = vampiricPower;
            VampiricElementalDamage = vampiricElementalDamage;
            ReflectionAttacker = reflectionAttacker;
            ReflectionPower = reflectionPower;
            HealthBefore = healthBefore;
        }

        internal Character? VampiricAttacker { get; }
        internal float VampiricPower { get; }
        internal float VampiricElementalDamage { get; }
        internal Character? ReflectionAttacker { get; }
        internal float ReflectionPower { get; }
        internal float HealthBefore { get; }
        internal bool HasVampiric => VampiricAttacker != null && VampiricPower > 0f;
        internal bool HasReflection => ReflectionAttacker != null && ReflectionPower > 0f;
        internal bool IsValid => HealthBefore > 0f && (HasVampiric || HasReflection);
    }

    internal readonly struct ApplyDamageState
    {
        internal ApplyDamageState(DirectDamageState directDamage, bool eligibleAtEntry, float healthBefore)
        {
            DirectDamage = directDamage;
            EligibleAtEntry = eligibleAtEntry;
            HealthBefore = healthBefore;
        }

        internal DirectDamageState DirectDamage { get; }
        internal bool EligibleAtEntry { get; }
        internal float HealthBefore { get; }
    }

    private readonly struct ReflectionDamageContext
    {
        internal ReflectionDamageContext(Character attacker, Character target, float power)
        {
            Attacker = attacker;
            Target = target;
            Power = power;
        }

        internal Character Attacker { get; }
        internal Character Target { get; }
        internal float Power { get; }
    }

    private readonly struct KnockbackHitContext
    {
        internal KnockbackHitContext(Character attacker, float cooldown)
        {
            Attacker = attacker;
            AttackerId = attacker.GetInstanceID();
            Cooldown = Mathf.Max(0f, cooldown);
        }

        internal Character Attacker { get; }
        internal int AttackerId { get; }
        internal float Cooldown { get; }
    }

    internal readonly struct BlockAttackModifierState
    {
        internal BlockAttackModifierState(
            float previousStaggerMultiplier,
            Character? unflinchingAttacker,
            bool originalStaggerWhenBlocked)
        {
            PreviousStaggerMultiplier = previousStaggerMultiplier;
            UnflinchingAttacker = unflinchingAttacker;
            OriginalStaggerWhenBlocked = originalStaggerWhenBlocked;
        }

        internal float PreviousStaggerMultiplier { get; }
        internal Character? UnflinchingAttacker { get; }
        internal bool OriginalStaggerWhenBlocked { get; }
    }

    private sealed class ModifierSpec
    {
        private readonly Func<float?, float> _powerClamp;
        private readonly Func<float, string> _description;

        internal ModifierSpec(
            ModifierGroup group,
            string key,
            string displayName,
            ModifierMask mask,
            string powerKey,
            float defaultPower,
            Func<float, string> description,
            Func<float?, float>? powerClamp = null,
            string? procChanceKey = null)
        {
            Group = group;
            Key = key;
            DisplayName = displayName;
            Mask = mask;
            PowerKey = powerKey;
            DefaultPower = defaultPower;
            ProcChanceKey = procChanceKey;
            _powerClamp = powerClamp ?? (value => ClampPower(mask, value ?? defaultPower));
            _description = description;
        }

        internal ModifierGroup Group { get; }
        internal string Key { get; }
        internal string DisplayName { get; }
        internal ModifierMask Mask { get; }
        internal string PowerKey { get; }
        internal float DefaultPower { get; }
        internal string? ProcChanceKey { get; }

        internal float ResolvePower(float? configuredPower)
        {
            return _powerClamp(configuredPower);
        }

        internal float? GetChance(ModifierChanceDefinition chances)
        {
            return chances.Get(Key);
        }

        internal void SetChance(ModifierChanceDefinition chances, float chance)
        {
            chances.Set(Key, chance);
        }

        internal float? GetPower(ModifierPowerDefinition powers)
        {
            return powers.Get(Key);
        }

        internal void SetPower(ModifierPowerDefinition powers, float power)
        {
            powers.Set(Key, power);
        }

        internal string Describe(float power)
        {
            return _description(power);
        }
    }

    internal enum AdaptiveDamageType
    {
        None = 0,
        Physical = 1,
        Fire = 2,
        Frost = 3,
        Lightning = 4,
        Poison = 5,
        Spirit = 6,
        Blunt = 7,
        Slash = 8,
        Pierce = 9,
        Chop = 10,
        Pickaxe = 11
    }

    internal static IReadOnlyList<string> GetKnownModifierKeys()
    {
        return CreatureModifierCatalog.Keys;
    }

    internal static bool TryNormalizeForcedModifierKeys(
        IEnumerable<string> modifiers,
        out List<string> normalized,
        out string error)
    {
        normalized = new List<string>();
        error = "";
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (string rawModifier in modifiers ?? Enumerable.Empty<string>())
        {
            string modifier = (rawModifier ?? "").Trim();
            if (modifier.Length == 0)
            {
                continue;
            }

            if (!TryGetModifierSpec(modifier, out ModifierSpec spec))
            {
                error = $"Unknown modifier '{modifier}'.";
                return false;
            }

            if (seen.Add(spec.Key))
            {
                normalized.Add(spec.Key);
            }
        }

        if (normalized.Count > MaxActiveModifiers)
        {
            error = $"At most {MaxActiveModifiers} modifiers can be assigned to one creature.";
            return false;
        }

        return true;
    }

    internal static bool TryGetModifierSprite(string modifier, out Sprite sprite)
    {
        if (TryGetModifierSpec(modifier, out ModifierSpec spec))
        {
            sprite = GetModifierIconSprite(spec.Key);
            return true;
        }

        sprite = null!;
        return false;
    }

    internal static string GetModifierDisplayName(string modifier)
    {
        if (!TryGetModifierSpec(modifier, out ModifierSpec spec))
        {
            return modifier.Trim();
        }

        return CreatureLocalization.Localize($"cm_modifier_{GetModifierLocalizationId(spec.Key)}_name", spec.DisplayName);
    }

    internal static string GetModifierGroupHeading(string modifier)
    {
        if (!TryGetModifierSpec(modifier, out ModifierSpec spec))
        {
            return string.Empty;
        }

        return spec.Group switch
        {
            ModifierGroup.Offense => CreatureLocalization.Localize("cm_group_offense", "Offense: Enraged to Attack Speed"),
            ModifierGroup.Defense => CreatureLocalization.Localize("cm_group_defense", "Defense: Armored to Soulbound"),
            ModifierGroup.Affliction => CreatureLocalization.Localize("cm_group_affliction", "Affliction: Exposed to Toxic Aura"),
            ModifierGroup.Special => CreatureLocalization.Localize("cm_group_special", "Special: Swift to Blamer"),
            _ => string.Empty
        };
    }

    internal static float ResolveModifierPower(string modifier, float? configuredPower)
    {
        return TryGetModifierSpec(modifier, out ModifierSpec spec) ? spec.ResolvePower(configuredPower) : 0f;
    }

    internal static string GetModifierCompendiumText(string modifier, ModifierDefinition definition)
    {
        if (!TryGetModifierSpec(modifier, out ModifierSpec spec))
        {
            return $"Power: {FormatPercent(definition.Power ?? 0f)}.";
        }

        float power = spec.ResolvePower(definition.Power);
        return spec.Mask switch
        {
            ModifierMask.Exposed => DescribePlayerAffliction("exposed", "make the player take", power, definition.ProcChance, definition.Duration, ExposedDefaultDuration, "more damage"),
            ModifierMask.Weakened => DescribePlayerAffliction("weakened", "make the player deal", power, definition.ProcChance, definition.Duration, WeakenedDefaultDuration, "less damage"),
            ModifierMask.Withered => DescribePlayerAffliction("withered", "reduce the player's healing received by", power, definition.ProcChance, definition.Duration, WitheredDefaultDuration),
            ModifierMask.Crippling => DescribeCrippling(
                power,
                Mathf.Clamp01(definition.SecondaryPower ?? CripplingDefaultPower),
                ResolveAfflictionProcChance(definition.ProcChance),
                ResolvePlayerDebuffDuration(definition.Duration, CripplingDefaultDuration)),
            ModifierMask.Disruptive => DescribeDisruptive(
                power,
                ClampBonus(definition.SecondaryPower ?? DisruptiveDefaultEitrPower),
                ResolveAfflictionProcChance(definition.ProcChance),
                ResolvePlayerDebuffDuration(definition.Duration, DisruptiveDefaultDuration)),
            ModifierMask.Reflection => DescribeReflection(power, Mathf.Clamp01(definition.ProcChance ?? ReflectionDefaultProcChance),
                definition.ReflectionDamageCap ?? ReflectionDefaultDamageCap),
            ModifierMask.AdrenalineDrain => DescribeAdrenalineDrain(
                power,
                Mathf.Clamp01(definition.SecondaryPower ?? AdrenalineDrainDefaultGainReduction),
                ResolveAfflictionProcChance(definition.ProcChance),
                ResolvePlayerDebuffDuration(definition.Duration, AdrenalineDrainDefaultDuration)),
            ModifierMask.Corrosive => DescribeCorrosive(
                power,
                Mathf.Clamp01(definition.SecondaryPower ?? DefaultCorrosionPerSecond),
                ResolveAfflictionProcChance(definition.ProcChance),
                ResolvePlayerDebuffDuration(definition.Duration, CorrosiveDefaultDuration)),
            ModifierMask.Blinding => DescribeBlinding(power, ResolveAfflictionProcChance(definition.ProcChance),
                ResolvePlayerDebuffDuration(definition.Duration, BlindingDefaultDuration)),
            ModifierMask.Disorienting => DescribeDisorienting(ResolveAfflictionProcChance(definition.ProcChance), ResolvePlayerDebuffDuration(definition.Duration, DisorientingDefaultDuration)),
            ModifierMask.ToxicAura => DescribeToxicAura(power),
            ModifierMask.Regenerating => DescribeRegenerating(
                power,
                ResolveRegeneratingHealthPerSecondCap(definition.RegeneratingHealthPerSecondCap)),
            ModifierMask.Blink => DescribeBlink(ResolveBlinkCooldown(definition.Cooldown), ResolveBlinkMaxRange(definition.MaxRange)),
            ModifierMask.Knockback => DescribeKnockback(power, ResolveKnockbackCooldown(definition.Cooldown)),
            ModifierMask.Blamer => DescribeBlamer(
                power,
                ResolveBlamerMaxKarmaGain(definition.MaxKarmaGain),
                ResolveBlamerFleeHealthRatio(definition.FleeHealthRatio)),
            ModifierMask.Soulbound => DescribeSoulbound(power, definition.MaxActivations ?? CreatureSoulbound.DefaultLimit,
                definition.Cooldown ?? CreatureSoulbound.DefaultCooldown),
            ModifierMask.Voidcaller => DescribeVoidcaller(power, definition.Duration ?? VoidcallerDefaultDelay,
                definition.Radius ?? VoidcallerDefaultRadius, definition.MaxRange ?? VoidcallerDefaultHeight),
            ModifierMask.Necromancer => DescribeNecromancer(power, definition.MaxActivations ?? NecromancerDefaultMaxRaises),
            ModifierMask.Deathward => DescribeDeathward(power, ResolveDeathwardCooldown(definition.Cooldown), ResolveDeathwardMaxActivations(definition.MaxActivations)),
            ModifierMask.Reaping => DescribeReaping(
                power,
                definition.ReapingMaxHealthPerKill ?? ReapingDefaultMaxHealthPerKill,
                definition.ReapingDamagePerKill ?? ReapingDefaultDamagePerKill,
                definition.ReapingScalePerKill ?? ReapingDefaultScalePerKill),
            _ => DescribeSimpleModifier(spec, power)
        };
    }

    private static string DescribeSimpleModifier(ModifierSpec spec, float power)
    {
        string fallback = spec.Describe(power);
        return spec.Mask switch
        {
            ModifierMask.Overwhelming => LocalizeModifierDescription("overwhelming", fallback, ("power", FormatPercent(power))),
            ModifierMask.Defiant => LocalizeModifierDescription("defiant", fallback, ("power", FormatPercent(power))),
            ModifierMask.Enraged => LocalizeModifierDescription("enraged", fallback, ("power", FormatPercent(power))),
            ModifierMask.Fire => LocalizeModifierDescription("fire", fallback, ("power", FormatPercent(power))),
            ModifierMask.Frost => LocalizeModifierDescription("frost", fallback, ("power", FormatPercent(power))),
            ModifierMask.Lightning => LocalizeModifierDescription("lightning", fallback, ("power", FormatPercent(power))),
            ModifierMask.Spirit => LocalizeModifierDescription("spirit", fallback, ("power", FormatPercent(power))),
            ModifierMask.ArmorPiercing => LocalizeModifierDescription("armor_piercing", fallback, ("power", FormatPercent(power))),
            ModifierMask.Staggering => LocalizeModifierDescription("staggering", fallback, ("power", FormatPercent(power))),
            ModifierMask.Undodgeable => LocalizeModifierDescription(
                "undodgeable",
                fallback,
                ("power", FormatPercent(power))),
            ModifierMask.Armored => LocalizeModifierDescription("armored", fallback, ("power", FormatPercent(power))),
            ModifierMask.Regenerating => DescribeRegenerating(power, RegeneratingDefaultHealthPerSecondCap),
            ModifierMask.Vortex => LocalizeModifierDescription("vortex", fallback, ("power", FormatPercent(power))),
            ModifierMask.Adaptive => LocalizeModifierDescription(
                "adaptive",
                fallback,
                ("duration", FormatSeconds(AdaptiveDuration)),
                ("power", FormatPercent(power))),
            ModifierMask.Unflinching => LocalizeModifierDescription("unflinching", fallback),
            ModifierMask.Chameleon => LocalizeModifierDescription("chameleon", fallback, ("interval", FormatSeconds(power))),
            ModifierMask.Swift => LocalizeModifierDescription("swift", fallback, ("power", FormatPercent(power))),
            ModifierMask.AttackSpeed => LocalizeModifierDescription(
                "attack_speed",
                fallback,
                ("power", FormatPercent(power)),
                ("interval", FormatPercent(1f / Mathf.Max(1f, 1f + power)))),
            ModifierMask.Vampiric => LocalizeModifierDescription("vampiric", fallback, ("power", FormatPercent(power))),
            ModifierMask.Omen => LocalizeModifierDescription("omen", fallback, ("power", FormatPercent(power))),
            _ => fallback
        };
    }

    private static string GetModifierLocalizationId(string modifier)
    {
        StringBuilder builder = new(modifier.Length + 4);
        for (int i = 0; i < modifier.Length; i++)
        {
            char character = modifier[i];
            if (i > 0 && char.IsUpper(character))
            {
                builder.Append('_');
            }

            builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString();
    }

    private static string LocalizeModifierDescription(
        string modifierId,
        string fallback,
        params (string Name, string Value)[] placeholders)
    {
        return CreatureLocalization.Format($"cm_modifier_{modifierId}_description", fallback, placeholders);
    }

    private static string DescribePlayerAffliction(
        string modifierId,
        string action,
        float power,
        float? configuredProcChance,
        float? configuredDuration,
        float fallbackDuration,
        string suffix = "")
    {
        float procChance = ResolveAfflictionProcChance(configuredProcChance);
        float duration = ResolvePlayerDebuffDuration(configuredDuration, fallbackDuration);
        string effect = suffix.Length == 0 ? $"{FormatPercent(power)}" : $"{FormatPercent(power)} {suffix}";
        string fallback = $"Each damaging hit has a {FormatPercent(procChance)} chance to {action} {effect} for {FormatSeconds(duration)}.";
        return LocalizeModifierDescription(
            modifierId,
            fallback,
            ("chance", FormatPercent(procChance)),
            ("power", FormatPercent(power)),
            ("duration", FormatSeconds(duration)));
    }

    private static string DescribeCrippling(float movement, float jump, float procChance, float duration)
    {
        string fallback = $"Each damaging hit has a {FormatPercent(procChance)} chance to reduce a player's movement by {FormatPercent(movement)} and jump force by {FormatPercent(jump)} for {FormatSeconds(duration)}.";
        return LocalizeModifierDescription(
            "crippling",
            fallback,
            ("chance", FormatPercent(procChance)),
            ("movement", FormatPercent(movement)),
            ("jump", FormatPercent(jump)),
            ("duration", FormatSeconds(duration)));
    }

    private static string DescribeDisruptive(float stamina, float eitr, float procChance, float duration)
    {
        string fallback = $"Each damaging hit has a {FormatPercent(procChance)} chance to increase a player's stamina costs by {FormatPercent(stamina)} and eitr costs by {FormatPercent(eitr)} for {FormatSeconds(duration)}.";
        return LocalizeModifierDescription(
            "disruptive",
            fallback,
            ("chance", FormatPercent(procChance)),
            ("stamina", FormatPercent(stamina)),
            ("eitr", FormatPercent(eitr)),
            ("duration", FormatSeconds(duration)));
    }

    private static string DescribeReflection(float power, float procChance, int cap = ReflectionDefaultDamageCap)
    {
        string fallback = $"On direct melee hits, has a {FormatPercent(procChance)} chance to remove health from the hostile attacker equal to {FormatPercent(power)} of the creature's actual health loss. The reflected health loss bypasses defense and resistance.";
        string description = LocalizeModifierDescription(
            "reflection",
            fallback,
            ("chance", FormatPercent(procChance)),
            ("power", FormatPercent(power)));
        if (cap == 0)
        {
            return description;
        }

        string capDescription = CreatureLocalization.Format(
            "cm_modifier_reflection_cap",
            "Each activation from one creature removes at most {cap} health.",
            ("cap", cap.ToString(CultureInfo.InvariantCulture)));
        return $"{description} {capDescription}";
    }

    private static float LimitReflectionDamage(float amount, int cap)
    {
        return cap == 0 ? amount : Mathf.Min(amount, cap);
    }

    private static string DescribeAdrenalineDrain(float power, float gainReduction, float procChance, float duration)
    {
        string fallback = $"Each damaging hit has a {FormatPercent(procChance)} chance to remove {FormatPercent(power)} of current adrenaline and reduce adrenaline gained by {FormatPercent(gainReduction)} for {FormatSeconds(duration)}.";
        return LocalizeModifierDescription(
            "adrenaline_drain",
            fallback,
            ("chance", FormatPercent(procChance)),
            ("power", FormatPercent(power)),
            ("gain", FormatPercent(gainReduction)),
            ("duration", FormatSeconds(duration)));
    }

    private static string DescribeCorrosive(float power, float corrosionPerSecond, float procChance, float duration)
    {
        string fallback = $"Each damaging hit has a {FormatPercent(procChance)} chance to increase wear on all equipped gear by {FormatPercent(power)} for {FormatSeconds(duration)}. Each second, the equipped item with the lowest durability percentage loses an extra {FormatPercent(corrosionPerSecond)} of its maximum durability.";
        return LocalizeModifierDescription(
            "corrosive",
            fallback,
            ("chance", FormatPercent(procChance)),
            ("power", FormatPercent(power)),
            ("corrosion", FormatPercent(corrosionPerSecond)),
            ("duration", FormatSeconds(duration)));
    }

    private static string DescribeBlinding(float range, float procChance, float duration)
    {
        string meters = range.ToString("0.##", CultureInfo.InvariantCulture);
        return LocalizeModifierDescription("blinding",
            $"Each damaging hit has a {FormatPercent(procChance)} chance to limit a player's sight to {meters}m for {FormatSeconds(duration)}.",
            ("chance", FormatPercent(procChance)), ("range", meters), ("duration", FormatSeconds(duration)));
    }

    private static string DescribeDisorienting(float procChance, float duration)
    {
        string fallback = $"Each damaging hit has a {FormatPercent(procChance)} chance to reverse a player's manual movement for {FormatSeconds(duration)}.";
        return LocalizeModifierDescription("disorienting", fallback,
            ("chance", FormatPercent(procChance)), ("duration", FormatSeconds(duration)));
    }

    private static string DescribeToxicAura(float power)
    {
        string fallback = $"While alive and untamed, applies poison every second to nearby hostile players within its body radius + 3m. Each application is {FormatPercent(power)} of the player's max health before resistance, not immediate damage per second. Walls and floors block the aura.";
        return LocalizeModifierDescription(
            "toxic_aura",
            fallback,
            ("power", FormatPercent(power)));
    }

    private static Dictionary<string, ModifierSpec> BuildModifierSpecsByKey()
    {
        Dictionary<string, ModifierSpec> specsByKey = new(StringComparer.OrdinalIgnoreCase);
        List<string> errors = new();
        HashSet<ModifierMask> masks = new();
        foreach (ModifierSpec spec in ModifierSpecs)
        {
            if (specsByKey.ContainsKey(spec.Key))
            {
                errors.Add($"duplicate runtime key '{spec.Key}'");
                continue;
            }

            specsByKey.Add(spec.Key, spec);

            long rawMask = (long)spec.Mask;
            if (rawMask <= 0 || (rawMask & (rawMask - 1)) != 0)
            {
                errors.Add($"runtime spec '{spec.Key}' must use exactly one modifier mask bit");
            }
            else if (!masks.Add(spec.Mask))
            {
                errors.Add($"runtime spec '{spec.Key}' reuses modifier mask '{spec.Mask}'");
            }
        }

        int modifierGroupCount = Enum.GetValues(typeof(ModifierGroup)).Length;
        if (modifierGroupCount != ModifierGroupOrder.Length)
        {
            errors.Add(
                $"Modifier group count {modifierGroupCount} and group order count {ModifierGroupOrder.Length} must match");
        }

        HashSet<ModifierGroup> hudGroups = new();
        for (int index = 0; index < ModifierGroupOrder.Length; index++)
        {
            ModifierGroup group = ModifierGroupOrder[index];
            if (!hudGroups.Add(group))
            {
                errors.Add($"HUD group order contains duplicate '{group}'");
            }

            if ((int)group != index)
            {
                errors.Add($"HUD group '{group}' must occupy slot {index}, but its enum value is {(int)group}");
            }
        }

        foreach (ModifierSpec spec in ModifierSpecs)
        {
            if (!hudGroups.Contains(spec.Group))
            {
                errors.Add($"runtime spec '{spec.Key}' uses HUD group '{spec.Group}' missing from group order");
            }
        }

        HashSet<string> catalogKeys = new(StringComparer.OrdinalIgnoreCase);
        foreach (string key in CreatureModifierCatalog.Keys)
        {
            if (!catalogKeys.Add(key))
            {
                errors.Add($"duplicate catalog key '{key}'");
            }
        }

        foreach (string key in CreatureModifierCatalog.Keys)
        {
            if (!specsByKey.TryGetValue(key, out ModifierSpec spec))
            {
                errors.Add($"missing runtime spec '{key}'");
            }
            else if (!string.Equals(spec.Key, key, StringComparison.Ordinal))
            {
                errors.Add($"runtime key '{spec.Key}' must use catalog spelling '{key}'");
            }
        }

        foreach (string key in specsByKey.Keys)
        {
            if (!catalogKeys.Contains(key))
            {
                errors.Add($"unexpected runtime spec '{key}'");
            }
        }

        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                $"CreatureManager modifier catalog invariant failure; the {CreatureModifierCatalog.Keys.Count} runtime specs, mask bits, and HUD groups must stay aligned: {string.Join(", ", errors)}.");
        }

        return specsByKey;
    }

    private static bool TryGetModifierSpec(string modifier, out ModifierSpec spec)
    {
        if (ModifierSpecsByKey.TryGetValue(modifier.Trim(), out ModifierSpec found))
        {
            spec = found;
            return true;
        }

        spec = null!;
        return false;
    }

    internal static bool TrySetModifierChance(ModifierChanceDefinition chances, string modifier, float chance)
    {
        if (!TryGetModifierSpec(modifier, out ModifierSpec spec))
        {
            return false;
        }

        spec.SetChance(chances, chance);
        return true;
    }

    internal static bool TrySetModifierPower(ModifierPowerDefinition powers, string modifier, float power)
    {
        if (!TryGetModifierSpec(modifier, out ModifierSpec spec))
        {
            return false;
        }

        spec.SetPower(powers, power);
        return true;
    }

    private static string FormatPercent(float value)
    {
        return $"{(Mathf.Max(0f, value) * 100f).ToString("0.##", CultureInfo.InvariantCulture)}%";
    }

    private static string FormatSeconds(float seconds)
    {
        string value = seconds.ToString("0.##", CultureInfo.InvariantCulture);
        return CreatureLocalization.Format("cm_unit_seconds", $"{value}s", ("value", value));
    }

    private static string FormatMeters(float meters)
    {
        return $"{meters.ToString("0.##", CultureInfo.InvariantCulture)}m";
    }

    private static string DescribeBlink(float cooldown, float maxRange)
    {
        string fallback = $"Can teleport near a player target within {FormatMeters(maxRange)} every {FormatSeconds(cooldown)}.";
        string description = LocalizeModifierDescription(
            "blink",
            fallback,
            ("range", FormatMeters(maxRange)),
            ("cooldown", FormatSeconds(cooldown)));
        string graceDescription = CreatureLocalization.Format(
            "cm_modifier_blink_alert_grace",
            "Blink and its extended attack range are disabled for {duration} after becoming alerted.",
            ("duration", FormatSeconds(BlinkAlertGraceSeconds)));
        return $"{description} {graceDescription}";
    }

    private static string DescribeSoulbound(float radius, int limit, float cooldown)
    {
        string meters = radius.ToString("0.##", CultureInfo.InvariantCulture);
        return LocalizeModifierDescription("soulbound",
            $"On first alert, links to up to {limit} visible allies within {meters}m. Any thread prevents combat damage. When a slot opens, the creature can restore one link every {FormatSeconds(cooldown)} while alerted. Breaking the last thread restarts the cooldown.",
            ("range", meters), ("limit", limit.ToString(CultureInfo.InvariantCulture)), ("cooldown", FormatSeconds(cooldown)));
    }

    private static string DescribeHoming(float strongChance)
    {
        string chance = FormatPercent(strongChance);
        return LocalizeModifierDescription("homing",
            $"Shots track the same player for up to 3 seconds. The first volley has a {chance} chance of strong tracking. Later volleys always use weak tracking and stop turning earlier.",
            ("chance", chance));
    }

    private static string DescribeVoidcaller(float cooldown, float delay, float radius, float height)
    {
        string range = radius.ToString("0.##", CultureInfo.InvariantCulture);
        string meters = height.ToString("0.##", CultureInfo.InvariantCulture);
        return LocalizeModifierDescription("voidcaller",
            $"While alerted, targets only visible hostile players who personally damaged it in the last 60 seconds. Marks the one farthest away horizontally. Gate range is 64m outdoors and up to 32m horizontally in dungeons. Stops moving and attacking to face the player for {FormatSeconds(delay)}. Stagger or knock back the caster to interrupt. The gate pulls the marked player if still within {range}m horizontally and 5m vertically, even in midair. You fall from {meters}m near the caster outdoors or arrive on the floor in dungeons. Cooldown: {FormatSeconds(cooldown)}.",
            ("duration", FormatSeconds(delay)), ("radius", range), ("height", meters), ("cooldown", FormatSeconds(cooldown)));
    }

    private static string DescribeNecromancer(float channelSeconds, int limit)
    {
        string channel = FormatSeconds(channelSeconds);
        string range = CreatureNecromancer.Radius.ToString(CultureInfo.InvariantCulture);
        string fallback = $"Channels for {channel} to raise a fallen ally within {range}m. Can raise the same ally after each death, up to {limit} successful raises in total.";
        return LocalizeModifierDescription("necromancer", fallback,
            ("duration", channel), ("limit", limit.ToString(CultureInfo.InvariantCulture)), ("range", range));
    }

    private static float ResolveNecromancerChannel(float? value) =>
        value is > 0f && !float.IsInfinity(value.Value) ? value.Value : NecromancerDefaultChannelSeconds;

    private static string DescribeDeathward(float healthRatio, float cooldown, int maxActivations)
    {
        string fallback = $"Cancels lethal damage and restores health to {FormatPercent(healthRatio)} of max health, with a {FormatSeconds(cooldown)} cooldown and a limit of {maxActivations} activations per creature.";
        return LocalizeModifierDescription(
            "deathward",
            fallback,
            ("health", FormatPercent(healthRatio)),
            ("cooldown", FormatSeconds(cooldown)),
            ("activations", maxActivations.ToString(CultureInfo.InvariantCulture)));
    }

    private static string DescribeKnockback(float minimumPushForce, float cooldown)
    {
        string force = minimumPushForce.ToString("0.##", CultureInfo.InvariantCulture);
        string fallback = $"Raises push force against players to at least {force} if the hit has 1 or more damage before elemental conversion and defenses. Damage immunity does not prevent knockback. A hit that reaches vanilla pushback starts a {FormatSeconds(cooldown)} cooldown. Attack hits cannot push this creature.";
        return LocalizeModifierDescription(
            "juggernaut",
            fallback,
            ("force", force),
            ("cooldown", FormatSeconds(cooldown)));
    }

    private static string DescribeChameleon(float interval)
    {
        string fallback = $"While alerted, becomes immune to one non-immune damage type and changes that immunity every {FormatSeconds(interval)}.";
        return LocalizeModifierDescription(
            "chameleon",
            fallback,
            ("interval", FormatSeconds(interval)));
    }

    private static string DescribeBlamer(float karmaPerSecond, float maxKarmaGain, float fleeHealthRatio)
    {
        string karma = karmaPerSecond.ToString("0.##", CultureInfo.InvariantCulture);
        string cap = maxKarmaGain <= 0f
            ? CreatureLocalization.Localize("cm_value_unlimited", "unlimited")
            : maxKarmaGain.ToString("0.##", CultureInfo.InvariantCulture);
        string health = FormatPercent(fleeHealthRatio);
        string fallback = $"Below {health} health, flees from hostile players and adds {karma} Karma per second to its current region while fleeing, up to {cap} Karma over its lifetime.";
        return LocalizeModifierDescription(
            "blamer",
            fallback,
            ("health", health),
            ("karma", karma),
            ("cap", cap));
    }

    private static string DescribeRegenerating(float maxHealthRatioPerSecond, float healthPerSecondCap)
    {
        string power = FormatPercent(maxHealthRatioPerSecond);
        if (healthPerSecondCap <= 0f)
        {
            string unlimitedFallback =
                $"Heals {power} of max health every second with no absolute per-second cap.";
            return CreatureLocalization.Format(
                "cm_modifier_regenerating_description_unlimited",
                unlimitedFallback,
                ("power", power));
        }

        string cap = healthPerSecondCap.ToString("0.##", CultureInfo.InvariantCulture);
        string fallback =
            $"Heals {power} of max health every second, up to {cap} health per second.";
        return LocalizeModifierDescription(
            "regenerating",
            fallback,
            ("power", power),
            ("cap", cap));
    }

    private static string DescribeReaping(
        float healPerKill,
        float maxHealthPerKill,
        float damagePerKill,
        float scalePerKill)
    {
        string fallback = $"When any other creature or player dies within 24m, regardless of faction, taming, killer or damage source, this creature heals for {FormatPercent(healPerKill)} of its base max health and gains {FormatPercent(maxHealthPerKill)} base max health, {FormatPercent(damagePerKill)} outgoing damage, and {FormatPercent(scalePerKill)} size. Each death counts once per Reaping creature. Existing gain limits apply.";
        return LocalizeModifierDescription(
            "reaping",
            fallback,
            ("heal", FormatPercent(healPerKill)),
            ("health", FormatPercent(maxHealthPerKill)),
            ("damage", FormatPercent(damagePerKill)),
            ("scale", FormatPercent(scalePerKill)));
    }

    private static float ResolveDeathwardCooldown(float? configuredCooldown)
    {
        return !configuredCooldown.HasValue || float.IsNaN(configuredCooldown.Value)
            ? DeathwardDefaultCooldown
            : Mathf.Max(0f, configuredCooldown.Value);
    }

    private static int ResolveDeathwardMaxActivations(int? configuredMaxActivations)
    {
        return !configuredMaxActivations.HasValue || configuredMaxActivations.Value < 1
            ? DeathwardDefaultMaxActivations
            : configuredMaxActivations.Value;
    }

    private static float ResolveRegeneratingHealthPerSecondCap(float? configuredCap)
    {
        return !configuredCap.HasValue ||
               float.IsNaN(configuredCap.Value) ||
               float.IsInfinity(configuredCap.Value)
            ? RegeneratingDefaultHealthPerSecondCap
            : Mathf.Max(0f, configuredCap.Value);
    }

    private static float ResolveBlinkCooldown(float? configuredCooldown)
    {
        return !configuredCooldown.HasValue || float.IsNaN(configuredCooldown.Value)
            ? BlinkDefaultCooldown
            : Mathf.Max(0f, configuredCooldown.Value);
    }

    private static float ResolveKnockbackCooldown(float? configuredCooldown)
    {
        return !configuredCooldown.HasValue ||
               float.IsNaN(configuredCooldown.Value) ||
               float.IsInfinity(configuredCooldown.Value)
            ? KnockbackDefaultCooldown
            : Mathf.Max(0f, configuredCooldown.Value);
    }

    private static float ResolveChameleonInterval(float? configuredInterval)
    {
        return !configuredInterval.HasValue ||
               float.IsNaN(configuredInterval.Value) ||
               float.IsInfinity(configuredInterval.Value)
            ? ChameleonDefaultInterval
            : Mathf.Max(0.1f, configuredInterval.Value);
    }

    private static float ResolveBlamerKarmaPerSecond(float? configuredPower)
    {
        return !configuredPower.HasValue || float.IsNaN(configuredPower.Value) || float.IsInfinity(configuredPower.Value)
            ? BlamerDefaultKarmaPerSecond
            : Mathf.Max(0f, configuredPower.Value);
    }

    private static float ResolveBlamerMaxKarmaGain(float? configuredCap)
    {
        return !configuredCap.HasValue || float.IsNaN(configuredCap.Value) || float.IsInfinity(configuredCap.Value)
            ? BlamerDefaultMaxKarmaGain
            : Mathf.Max(0f, configuredCap.Value);
    }

    private static float ResolveBlamerFleeHealthRatio(float? configuredRatio)
    {
        return !configuredRatio.HasValue || float.IsNaN(configuredRatio.Value) || float.IsInfinity(configuredRatio.Value)
            ? BlamerDefaultFleeHealthRatio
            : Mathf.Clamp01(configuredRatio.Value);
    }

    private static float ClampKnockbackPower(float? configuredPower)
    {
        return !configuredPower.HasValue || float.IsNaN(configuredPower.Value)
            ? KnockbackDefaultPower
            : Mathf.Max(0f, configuredPower.Value);
    }

    private static float ResolveBlinkMaxRange(float? configuredMaxRange)
    {
        return Mathf.Max(0f, configuredMaxRange ?? BlinkDefaultMaxRange);
    }

    internal static void RegisterRpcs()
    {
        if (ZRoutedRpc.instance == null || ReferenceEquals(RegisteredRoutedRpc, ZRoutedRpc.instance))
        {
            return;
        }

        ZRoutedRpc.instance.Register<ZPackage>(VortexHitEffectRpc, RPC_VortexHitEffect);
        ZRoutedRpc.instance.Register<ZPackage>(VortexHitEffectRequestRpc, RPC_VortexHitEffectRequest);
        ZRoutedRpc.instance.Register<ZPackage>(ReflectionEffectRpc, RPC_ReflectionEffect);
        ZRoutedRpc.instance.Register<ZPackage>(ReflectionDamageRequestRpc, RPC_ReflectionDamageRequest);
        ZRoutedRpc.instance.Register<ZPackage>(DeathwardEffectRpc, RPC_DeathwardEffect);
        ZRoutedRpc.instance.Register<ZPackage>(ReapingFeedbackRpc, RPC_ReapingFeedback);
        ZRoutedRpc.instance.Register<ZPackage>(BlamerKarmaRequestRpc, RPC_BlamerKarmaRequest);
        ZRoutedRpc.instance.Register<ZPackage>(BlamerKarmaResponseRpc, RPC_BlamerKarmaResponse);
        EnsureVortexHitTypeEncodingSupported();
        RegisteredRoutedRpc = ZRoutedRpc.instance;
    }

    internal static void RegisterCharacterRpcs(Character character)
    {
        if (character == null || character.m_nview == null)
        {
            return;
        }

        character.m_nview.Register<ZDOID, float>(
            ReflectionDamageRpc,
            (sender, sourceId, amount) => ApplyAuthorizedReflectionDamage(character, sender, sourceId, amount));
        character.m_nview.Register<ZDOID>(
            KnockbackCooldownRequestRpc,
            (sender, targetId) => RPC_KnockbackCooldownRequest(character, sender, targetId));
        character.m_nview.Register<float>(
            KnockbackCooldownRpc,
            (sender, nextReadyTime) => CommitAuthorizedKnockbackCooldown(character, sender, nextReadyTime));
        character.m_nview.Register<ZDOID, Vector3>(
            ReapingDirectKillRequestRpc,
            (sender, deadId, deathPosition) =>
                RPC_ReapingDirectKillRequest(character, sender, deadId, deathPosition));
        character.m_nview.Register<ZDOID, Vector3>(
            ReapingDirectKillRpc,
            (sender, deadId, deathPosition) =>
                ApplyAuthorizedReapingGain(character, sender, deadId, deathPosition));
        character.m_nview.Register(
            ReapingRespawnRequestRpc,
            sender => RPC_ReapingRespawnRequest(character, sender));
        CreatureVampiricFeedback.Register(character, character.m_nview);
        InitializeServerReflectionObservation(character);
    }

    internal static void ForgetCharacter(Character character)
    {
        if (character == null)
        {
            return;
        }

        int id = character.GetInstanceID();
        UntrackRuntimeModifiers(character);
        ActivePlayerDebuffs.Remove(id);
        ActivePlayerRuntimeDebuffs.Remove(id);
        PlayerControlDebuffWakeIds.Remove(id);
        NextInactivePlayerDebuffProbeTimes.Remove(id);
        ModifierHotPathStates.Remove(id);
        ModifierHudRefreshStates.Remove(id);
        RuntimeModifierReprobeTimes.Remove(id);
        PendingReapingHealthBonusRatios.Remove(id);
        PendingKnockbackReservations.Remove(id);
        LocalKnockbackReadyTimes.Remove(id);
        ResetBlamerKarmaNetworkState(character);
        ZDOID characterId = character.GetZDOID();
        if (characterId != ZDOID.None)
        {
            CreatureVampiricFeedback.Forget(characterId);
            // Unloading the Unity instance does not destroy its synchronized identity.
            // Keep health observations and replay protection until the ZDO is removed.
            if (ZDOMan.instance == null || ZDOMan.instance.GetZDO(characterId) == null)
            {
                RemoveServerReflectionState(characterId);
            }
            ServerVortexEffectNextAllowedTimes.Remove(characterId);
            ServerKnockbackNextAllowedTimes.Remove(characterId);
            RemoveReapingAuthorizationsForReaper(characterId);
            foreach (ReapingRequestKey request in ServerPendingReapingRequests.Keys
                         .Where(request => request.Reaper.Equals(characterId))
                         .ToArray())
            {
                ReleasePendingReapingRequest(request);
            }

            ServerPendingReapingRespawns.Remove(characterId);
            ClearReapingDeathAuthorization(characterId);
        }
    }

    private static void ResetBlamerKarmaNetworkState(Character character)
    {
        PendingBlamerKarmaRequests.Remove(character.GetInstanceID());
        ZDOID characterId = character.GetZDOID();
        if (characterId != ZDOID.None)
        {
            ServerBlamerKarmaStates.Remove(characterId);
            NextBlamerRejectionLogTimes.Remove(characterId);
        }
    }

    internal static void ResetRuntimeState()
    {
        unchecked
        {
            ReflectionRequestEpoch++;
            ReapingDeathEpoch++;
        }

        StaggerByController = new();
        ActivePlayerDebuffs.Clear();
        ActivePlayerRuntimeDebuffs.Clear();
        PlayerControlDebuffWakeIds.Clear();
        NextInactivePlayerDebuffProbeTimes.Clear();
        ModifierHotPathStates.Clear();
        ModifierHudRefreshStates.Clear();
        ResetHudDecorations(EnemyHud.instance);
        CreaturePovHud.ClearRows();
        RuntimeModifierReprobeTimes.Clear();
        PendingReapingHealthBonusRatios.Clear();
        PassiveModifierProbeDoneCharacters.Clear();
        ActivePassiveModifierCharacters.Clear();
        PassiveModifierSchedules.Clear();
        CreaturePassiveVisual.Reset();
        CreatureSoulbound.Reset();
        CreatureToxicAura.Reset();
        CreatureVoidcaller.Reset();
        CreatureNecromancer.Reset();
        CreatureBlinkEffects.Reset();
        CreatureCombatEffects.Reset();
        CreatureVampiricFeedback.Reset();
        CreatureAfflictionStatus.ResetWorld();
        CreatureModifierFx.ClearAssets();
        ActiveReapingModifierCharacters.Clear();
        UnqueryableReapingModifierCharacters.Clear();
        ReapingNearbyCandidateIds.Clear();
        ReapingStaleCandidateIds.Clear();
        ReapingOverlapBuffer = new Collider[InitialReapingOverlapBufferSize];
        CancelPendingReapingPhysicsSync();
        BlinkAttackAiOverridePool.Clear();
        HudDecorations = new ConditionalWeakTable<RectTransform, HudDecorationState>();
        HudIconStates = new ConditionalWeakTable<RectTransform, HudIconState>();
        BlamerAlertIconStates = new ConditionalWeakTable<RectTransform, BlamerAlertIconState>();
        HudContentStates = new ConditionalWeakTable<RectTransform, HudContentState>();
        // Registration follows the ZRoutedRpc instance lifetime. It has no unregister API and Register uses Dictionary.Add.
        CachedHoveredCharacter = null;
        CachedHoverFrame = -1;
        CachedHoverValid = false;
        CachedSneakFrame = -1;
        CachedSneakState = false;
        PendingPlayerSpiritDamage.Clear();
        PendingReflectionDamage.Clear();
        FinalDeathwardConsumedHits.Clear();
        PendingVortexProjectileDecisions.Clear();
        PendingKnockbackHits.Clear();
        PendingKnockbackReservations.Clear();
        LocalKnockbackReadyTimes.Clear();
        PendingBlamerKarmaRequests.Clear();
        ServerBlamerKarmaStates.Clear();
        NextBlamerRejectionLogTimes.Clear();
        ServerReflectionRequestStates.Clear();
        ServerPendingReflectionRequests.Clear();
        ServerPendingReflectionRequestCounts.Clear();
        ServerReflectionNextAllowedTimes.Clear();
        ServerVortexEffectNextAllowedTimes.Clear();
        ServerVortexPeerNextAllowedTimes.Clear();
        ServerKnockbackNextAllowedTimes.Clear();
        ServerPendingReapingRequests.Clear();
        ServerPendingReapingRequestCounts.Clear();
        ServerReapingPeerRateStates.Clear();
        ServerPendingReapingRespawns.Clear();
        ServerAuthorizedReapingDeaths.Clear();
        ServerAuthorizedReapingDeathPruneQueue.Clear();
        ServerQueuedReapingDeathAuthorizations.Clear();
        ExpiredServerRequestCharacterIds.Clear();
        ExpiredServerRequestPeerIds.Clear();
        ServerAuthorizedReapingDeathCount = 0;
        NextBlamerKarmaRequestId = 0;
        NextBlamerGlobalRejectionLogTime = 0f;
        NextReflectionRequestId = DateTime.UtcNow.Ticks;
        CurrentVortexProjectileImpact = null;
        CurrentRpcDamageContext = default;
        CurrentDelayedDamageTickContext = default;
        UndodgeableRuntimeFailureReported = false;
        DeathwardRuntimeFailureReported = false;
        CurrentUndodgeableSourceContext = default;
        BlockStaggerMultiplier = 0f;
    }

    internal static void PruneServerNetworkState()
    {
        if (ZNet.instance == null || !ZNet.instance.IsServer() || ZDOMan.instance == null)
        {
            return;
        }

        foreach (ZDOID characterId in ServerBlamerKarmaStates.Keys
                     .Concat(NextBlamerRejectionLogTimes.Keys)
                     .Distinct()
                     .ToArray())
        {
            ZDO zdo = ZDOMan.instance.GetZDO(characterId);
            float health = zdo != null
                ? zdo.GetFloat(ZDOVars.s_health, float.PositiveInfinity)
                : 0f;
            if (zdo != null &&
                !zdo.GetBool(ZDOVars.s_dead, false) &&
                (float.IsInfinity(health) || !float.IsNaN(health) && health > 0f))
            {
                continue;
            }

            ServerBlamerKarmaStates.Remove(characterId);
            NextBlamerRejectionLogTimes.Remove(characterId);
        }

        float now = GetNetworkTimeSeconds();
        double preciseNow = GetNetworkTimeSecondsDouble();
        foreach (KeyValuePair<ZDOID, ServerReflectionRequestState> entry in ServerReflectionRequestStates.ToArray())
        {
            ZDO zdo = ZDOMan.instance.GetZDO(entry.Key);
            float health = zdo != null
                ? zdo.GetFloat(ZDOVars.s_health, float.NaN)
                : float.NaN;
            if (zdo != null &&
                !zdo.GetBool(ZDOVars.s_dead, false) &&
                (float.IsNaN(health) || !float.IsInfinity(health) && health > 0f))
            {
                ObserveServerReflectionHealth(zdo, entry.Value, now);
                continue;
            }

            RemoveServerReflectionState(entry.Key);
        }

        foreach (ReflectionRequestKey request in ServerReflectionNextAllowedTimes
                     .Where(entry => entry.Value <= preciseNow)
                     .Select(entry => entry.Key)
                     .ToArray())
        {
            ServerReflectionNextAllowedTimes.Remove(request);
        }

        PruneExpiredModifierRequestTimes(preciseNow);
        PruneAuthorizedReapingDeaths();
    }

    private static void PruneExpiredModifierRequestTimes(double now)
    {
        ExpiredServerRequestCharacterIds.Clear();
        foreach (KeyValuePair<ZDOID, double> entry in ServerVortexEffectNextAllowedTimes)
        {
            if (entry.Value <= now)
            {
                ExpiredServerRequestCharacterIds.Add(entry.Key);
            }
        }

        foreach (ZDOID characterId in ExpiredServerRequestCharacterIds)
        {
            ServerVortexEffectNextAllowedTimes.Remove(characterId);
        }

        ExpiredServerRequestCharacterIds.Clear();
        foreach (KeyValuePair<ZDOID, double> entry in ServerKnockbackNextAllowedTimes)
        {
            if (entry.Value <= now)
            {
                ExpiredServerRequestCharacterIds.Add(entry.Key);
            }
        }

        foreach (ZDOID characterId in ExpiredServerRequestCharacterIds)
        {
            ServerKnockbackNextAllowedTimes.Remove(characterId);
        }

        ExpiredServerRequestCharacterIds.Clear();
        ExpiredServerRequestPeerIds.Clear();
        foreach (KeyValuePair<long, double> entry in ServerVortexPeerNextAllowedTimes)
        {
            if (entry.Value <= now)
            {
                ExpiredServerRequestPeerIds.Add(entry.Key);
            }
        }

        foreach (long peerId in ExpiredServerRequestPeerIds)
        {
            ServerVortexPeerNextAllowedTimes.Remove(peerId);
        }

        ExpiredServerRequestPeerIds.Clear();
        foreach (KeyValuePair<long, ReapingPeerRateState> entry in ServerReapingPeerRateStates)
        {
            if (now < entry.Value.WindowStart ||
                now - entry.Value.WindowStart >= ReapingPeerRequestWindowSeconds)
            {
                ExpiredServerRequestPeerIds.Add(entry.Key);
            }
        }

        foreach (long peerId in ExpiredServerRequestPeerIds)
        {
            ServerReapingPeerRateStates.Remove(peerId);
        }

        ExpiredServerRequestPeerIds.Clear();
    }

    private static void PruneAuthorizedReapingDeaths()
    {
        if (ZDOMan.instance == null || ServerAuthorizedReapingDeathPruneQueue.Count == 0)
        {
            return;
        }

        int checks = Math.Min(
            MaximumReapingAuthorizationPruneChecksPerTick,
            ServerAuthorizedReapingDeathPruneQueue.Count);
        while (checks-- > 0)
        {
            ReapingRequestKey authorization = ServerAuthorizedReapingDeathPruneQueue.Dequeue();
            ServerQueuedReapingDeathAuthorizations.Remove(authorization);
            if (!ServerAuthorizedReapingDeaths.TryGetValue(
                    authorization.Reaper,
                    out HashSet<ZDOID> authorizedDeaths) ||
                !authorizedDeaths.Contains(authorization.Dead))
            {
                continue;
            }

            if (ZDOMan.instance.GetZDO(authorization.Dead) == null)
            {
                if (authorizedDeaths.Remove(authorization.Dead))
                {
                    ServerAuthorizedReapingDeathCount =
                        Math.Max(0, ServerAuthorizedReapingDeathCount - 1);
                }

                if (authorizedDeaths.Count == 0)
                {
                    ServerAuthorizedReapingDeaths.Remove(authorization.Reaper);
                }

                continue;
            }

            if (ServerQueuedReapingDeathAuthorizations.Add(authorization))
            {
                ServerAuthorizedReapingDeathPruneQueue.Enqueue(authorization);
            }
        }
    }

    internal static void TryRollModifiers(Character character)
    {
        if (character == null ||
            character.IsPlayer() ||
            !CreatureDomainManager.IsSynchronizedConfigurationReady() ||
            !CreatureLevelManager.IsLevelSystemEnabled() ||
            !CreatureLevelManager.IsReadyForModifierApplication(character))
        {
            return;
        }

        ZNetView? nview = character.m_nview;
        if (nview == null || !nview.IsValid())
        {
            return;
        }

        if (!nview.IsOwner())
        {
            return;
        }

        ZDO zdo = nview.GetZDO();
        if (zdo == null)
        {
            return;
        }

        if (zdo.GetBool(AppliedKey, false))
        {
            if (CreatureLevelManager.AllowsModifierEffects(character))
            {
                ApplyRuntimeModifierStats(character, zdo);
            }

            return;
        }

        if (!CreatureLevelManager.ShouldRollModifiers(character))
        {
            if (CreatureLevelManager.BlocksModifierRoll(character))
            {
                StoreInitialModifierState(character, zdo, ModifierMask.None, new ModifierPowerDefinition());
            }

            return;
        }

        // All automatic entry points must observe the completed PoV boss grant.
        // Existing rolls and explicit forced modifiers retain their own policies.
        if (!CreaturePovCompatibility.TryCompleteBossModifiers(character)) return;

        bool hasEnforcerModifiers = CreatureKarmaManager.TryGetEnforcerModifierDefinitions(
            character,
            out Dictionary<string, ModifierDefinition> enforcerModifiers,
            out bool modifierFallbackBlocked);

        ModifierChanceDefinition chances = new();
        bool hasChances = false;
        if (!hasEnforcerModifiers || !modifierFallbackBlocked)
        {
            hasChances = CreatureLevelManager.TrySelectModifierChances(character, out chances);
        }

        if (hasEnforcerModifiers)
        {
            hasChances = ApplyModifierChances(chances, enforcerModifiers) || hasChances;
        }

        ModifierMask mask = ModifierMask.None;
        if (hasChances)
        {
            ModifierMask excluded = CreaturePovCompatibility.GetExcludedModifiers(character);
            ModifierMask needed = chances.Get("enraged") > 0f ? ModifierMask.Enraged : ModifierMask.None;
            if (chances.Get("homing") > 0f)
            {
                if (CreatureHomingLaunchPatch.Available) needed |= ModifierMask.Homing;
                else excluded |= ModifierMask.Homing;
            }
            needed &= ~excluded;
            if (needed != ModifierMask.None)
            {
                if (CreatureAttackLoadout.AwaitingLoadout(character)) return;
                excluded |= CreatureAttackLoadout.Unsupported(character, needed);
            }
            if (!HasModifier(excluded, ModifierMask.Unflinching) && chances.Get("unflinching") > 0f &&
                !CanRollUnflinching(character))
                excluded |= ModifierMask.Unflinching;
            mask = RollConfiguredMask(character, chances, excluded, CreatureLevelManager.GetMaximumRolledModifiers(character));
        }

        ModifierPowerDefinition powers = new();
        bool hasPowers = false;
        if (!hasEnforcerModifiers || !modifierFallbackBlocked)
        {
            hasPowers = CreatureLevelManager.TrySelectModifierPowers(character, out powers);
        }

        if (hasEnforcerModifiers)
        {
            hasPowers = ApplyModifierPowers(powers, enforcerModifiers) || hasPowers;
        }

        if (!hasPowers)
        {
            powers = new ModifierPowerDefinition();
        }

        StoreInitialModifierState(character, zdo, mask, powers);
    }

    internal static bool TryApplyForcedModifiers(
        Character character,
        IReadOnlyCollection<string> modifiers,
        out string error)
    {
        error = "";
        if (!CreatureLevelManager.IsLevelSystemEnabled())
        {
            error = "CreatureManager level system is disabled.";
            return false;
        }

        if (character == null || character.IsPlayer())
        {
            error = "The spawned prefab is not a supported creature.";
            return false;
        }

        if (CreatureLevelManager.IsFrozenKingPhaseTwo(character) && modifiers.Count > 0)
        {
            error = "FrozenKing_p2 cannot receive modifiers during the Aspect encounter.";
            return false;
        }

        if (!TryNormalizeForcedModifierKeys(modifiers, out List<string> normalized, out error))
        {
            return false;
        }

        ZNetView? nview = character.m_nview;
        if (nview == null || !nview.IsValid() || !nview.IsOwner())
        {
            error = "The spawned creature has no owned network state.";
            return false;
        }

        ZDO zdo = nview.GetZDO();
        if (zdo == null)
        {
            error = "The spawned creature has no ZDO.";
            return false;
        }

        if (CreatureLevelManager.IsFrozenKingPhaseTwo(character))
        {
            return true;
        }

        ModifierMask mask = ModifierMask.None;
        foreach (string modifier in normalized)
        {
            mask |= ModifierSpecsByKey[modifier].Mask;
        }

        if (HasModifier(mask, ModifierMask.Soulbound) && !CreatureSoulbound.CanBind(character))
        {
            error = "Soulbound requires an untamed MonsterAI.";
            return false;
        }
        if (HasModifier(mask, ModifierMask.Voidcaller) && !CreatureVoidcaller.CanCast(character))
        {
            error = "Voidcaller requires an untamed MonsterAI.";
            return false;
        }
        if (HasModifier(mask, ModifierMask.Necromancer) && (!CreatureNecromancerAI.IsAvailable || !IsNecromancerCaster(character)))
        {
            error = "Necromancer requires compatible monster navigation and an eligible untamed MonsterAI.";
            return false;
        }
        ModifierMask unsupported = CreatureAttackLoadout.Unsupported(character, mask);
        if (HasModifier(mask, ModifierMask.Homing) &&
            (!CreatureHomingLaunchPatch.Available || HasModifier(unsupported, ModifierMask.Homing)))
        {
            error = "Homing requires a monster with a projectile weapon in its own loadout.";
            return false;
        }
        if (HasModifier(unsupported, ModifierMask.Enraged))
        {
            error = "Enraged requires an attack that deals blunt, slash or pierce damage.";
            return false;
        }

        if (!CreatureLevelManager.TrySelectModifierPowers(character, out ModifierPowerDefinition powers))
        {
            powers = new ModifierPowerDefinition();
        }

        StoreInitialModifierState(character, zdo, mask, powers);
        return true;
    }

    private static void StoreInitialModifierState(Character character, ZDO zdo, ModifierMask mask, ModifierPowerDefinition powers)
    {
        UntrackRuntimeModifiers(character);
        ResetBlamerKarmaNetworkState(character);
        InvalidateModifierCaches(character);
        zdo.Set(AppliedKey, false);
        ClearStoredRuntimeModifierState(zdo);
        SetStoredModifierMask(zdo, mask);
        StoreModifierPowers(zdo, mask, powers);
        zdo.Set(AppliedKey, true);
        RefreshModifierHotPathState(character, zdo);
        if (HasModifier(mask, ModifierMask.Chameleon))
        {
            InitializeChameleonState(character, zdo);
        }

        if (HasModifier(mask, ModifierMask.Blamer))
        {
            GetPassiveModifierSchedule(character, zdo, Time.time).NextBlamer = Time.time + BlamerTickInterval;
        }

        if (HasModifier(mask, ModifierMask.Blink) && character.GetBaseAI()?.IsAlerted() == true)
        {
            zdo.Set(BlinkAlertStartTimeKey, GetNetworkTimeSeconds());
        }

        ApplyRuntimeModifierStats(character, zdo);
    }

    internal static bool HasStoredModifiers(Character source) =>
        TryGetZdo(source, out ZDO data) && data.GetBool(AppliedKey) &&
        GetStoredModifierMask(data) != ModifierMask.None;

    // Both kill credit and loot can read a dead creature. Neither needs ownership or a HUD.
    internal static ModifierMask GetRewardModifiers(Character character, out int count)
    {
        count = 0;
        if (!TryGetZdo(character, out ZDO zdo) || !zdo.GetBool(AppliedKey)) return ModifierMask.None;
        ModifierMask stored = GetStoredModifierMask(zdo);
        if (stored == ModifierMask.None || CreatureNecromancerSpawn.IsRaised(zdo) ||
            character.IsTamed() || !CreatureLevelManager.AllowsModifierEffects(character))
            return ModifierMask.None;

        ModifierMask active = ModifierMask.None;
        foreach (ModifierSpec spec in ModifierSpecs)
        {
            if (!HasModifier(stored, spec.Mask) || !HasConfiguredEffect(zdo, spec)) continue;
            active |= spec.Mask;
            count++;
        }
        return active;
    }

    internal static bool InheritModifiers(Character source, Character target)
    {
        if (!CreatureLevelManager.IsLevelSystemEnabled() || source == null || target == null || source == target || target.IsPlayer() ||
            CreatureLevelManager.IsFrozenKingPhaseTwo(target))
        {
            return false;
        }

        if (!TryGetZdo(source, out ZDO sourceZdo) || !TryGetZdo(target, out ZDO targetZdo))
        {
            return false;
        }

        ZNetView? targetView = target.m_nview;
        if (targetView == null || !targetView.IsValid() || !targetView.IsOwner())
        {
            return false;
        }

        if (!sourceZdo.GetBool(AppliedKey, false))
        {
            TryRollModifiers(source);
        }

        if (!sourceZdo.GetBool(AppliedKey, false))
        {
            return false;
        }

        UntrackRuntimeModifiers(target);
        ResetBlamerKarmaNetworkState(target);
        InvalidateModifierCaches(target);
        targetZdo.Set(AppliedKey, false);
        ClearStoredRuntimeModifierState(targetZdo);
        ModifierMask inheritedMask = GetStoredModifierMask(sourceZdo);
        CaptureInheritedReapingHealthRatio(sourceZdo, target, inheritedMask);
        if (HasModifier(inheritedMask, ModifierMask.Soulbound) && !CreatureSoulbound.CanBind(target))
            inheritedMask &= ~ModifierMask.Soulbound;
        if (HasModifier(inheritedMask, ModifierMask.Voidcaller) && !CreatureVoidcaller.CanCast(target))
            inheritedMask &= ~ModifierMask.Voidcaller;
        if (HasModifier(inheritedMask, ModifierMask.Necromancer) && !IsNecromancerCaster(target))
            inheritedMask &= ~ModifierMask.Necromancer;
        if ((inheritedMask & CreatureAttackLoadout.Dependent) != 0 && !CreatureAttackLoadout.AwaitingLoadout(target))
            inheritedMask &= ~CreatureAttackLoadout.Unsupported(target, inheritedMask);
        SetStoredModifierMask(targetZdo, inheritedMask);
        CopyStoredModifierPowers(sourceZdo, targetZdo, inheritedMask);
        CopyStoredRuntimeModifierState(sourceZdo, targetZdo, inheritedMask);
        targetZdo.Set(AppliedKey, true);
        ActivateStoredModifierState(target, targetZdo, inheritedMask);
        return true;
    }

    // Death captures the final state without rolling for an unmodified creature.
    internal static bool TryCaptureDeathModifiers(ZDO zdo, out string serialized)
    {
        serialized = string.Empty;
        if (!zdo.GetBool(AppliedKey)) return true;
        try
        {
            serialized = SerializeModifierState(zdo.m_uid);
            return true;
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Could not snapshot a fallen creature: {ex.Message}");
            return false;
        }
    }

    internal static string CaptureModifierState(Character character)
    {
        try
        {
            if (!TryGetZdo(character, out ZDO zdo))
            {
                return string.Empty;
            }

            if (!zdo.GetBool(AppliedKey, false) &&
                character.m_nview != null &&
                character.m_nview.IsValid() &&
                character.m_nview.IsOwner())
            {
                TryRollModifiers(character);
            }

            if (!zdo.GetBool(AppliedKey, false))
            {
                return string.Empty;
            }

            return SerializeModifierState(zdo.m_uid);
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Could not capture modifier state: {ex.Message}");
            return string.Empty;
        }
    }

    internal static bool RestoreRaisedModifiers(Character character, ZDO zdo, string snapshot)
    {
        if (snapshot.Length != 0) return RestoreModifierState(character, snapshot);
        StoreInitialModifierState(character, zdo, ModifierMask.None, new ModifierPowerDefinition());
        return true;
    }

    internal static bool RestoreModifierState(Character character, string serializedState)
    {
        if (CreatureLevelManager.IsFrozenKingPhaseTwo(character) ||
            !TryGetZdo(character, out ZDO zdo) ||
            character.m_nview == null ||
            !character.m_nview.IsValid() ||
            !character.m_nview.IsOwner() ||
            string.IsNullOrWhiteSpace(serializedState))
        {
            return false;
        }

        if (!TryDeserializeModifierState(serializedState, out ModifierStateSnapshot? snapshot, out string error))
        {
            CreatureManagerPlugin.Log.LogWarning($"Rejected modifier state snapshot: {error}");
            return false;
        }

        UntrackRuntimeModifiers(character);
        ResetBlamerKarmaNetworkState(character);
        InvalidateModifierCaches(character);
        CreatureSoulbound.ClearLinks(zdo);
        CreatureVoidcaller.ClearAttackers(zdo);
        ClearSerializedModifierState(zdo);

        foreach (KeyValuePair<int, float> entry in snapshot!.Floats)
        {
            zdo.Set(entry.Key, entry.Value);
        }

        foreach (KeyValuePair<int, Vector3> entry in snapshot.Vectors)
        {
            zdo.Set(entry.Key, entry.Value);
        }

        foreach (KeyValuePair<int, Quaternion> entry in snapshot.Quaternions)
        {
            zdo.Set(entry.Key, entry.Value);
        }

        foreach (KeyValuePair<int, int> entry in snapshot.Ints)
        {
            zdo.Set(entry.Key, entry.Value);
        }

        foreach (KeyValuePair<int, long> entry in snapshot.Longs)
        {
            zdo.Set(entry.Key, entry.Value);
        }

        foreach (KeyValuePair<int, string> entry in snapshot.Strings)
        {
            zdo.Set(entry.Key, entry.Value);
        }

        foreach (KeyValuePair<int, byte[]> entry in snapshot.ByteArrays)
        {
            zdo.Set(entry.Key, entry.Value);
        }

        ModifierMask restoredMask = GetStoredModifierMask(zdo);
        if (HasModifier(restoredMask, ModifierMask.Soulbound) && !CreatureSoulbound.CanBind(character))
        {
            restoredMask &= ~ModifierMask.Soulbound;
            SetStoredModifierMask(zdo, restoredMask);
            zdo.RemoveFloat(CreatureSoulbound.RadiusKey.GetStableHashCode());
            zdo.RemoveInt(CreatureSoulbound.LimitKey.GetStableHashCode());
            zdo.RemoveFloat(CreatureSoulbound.CooldownKey.GetStableHashCode());
        }
        if (HasModifier(restoredMask, ModifierMask.Voidcaller) && !CreatureVoidcaller.CanCast(character))
        {
            restoredMask &= ~ModifierMask.Voidcaller;
            SetStoredModifierMask(zdo, restoredMask);
            zdo.RemoveFloat(VoidcallerCooldownKey.GetStableHashCode());
            zdo.RemoveFloat(VoidcallerDelayKey.GetStableHashCode());
            zdo.RemoveFloat(VoidcallerRadiusKey.GetStableHashCode());
            zdo.RemoveFloat(VoidcallerHeightKey.GetStableHashCode());
        }
        if (HasModifier(restoredMask, ModifierMask.Necromancer) && !IsNecromancerCaster(character))
        {
            restoredMask &= ~ModifierMask.Necromancer;
            SetStoredModifierMask(zdo, restoredMask);
            zdo.RemoveFloat(NecromancerChannelKey.GetStableHashCode());
            zdo.RemoveInt(NecromancerMaxRaisesKey.GetStableHashCode());
        }
        if (!CreatureAttackLoadout.AwaitingLoadout(character))
            restoredMask = ValidateStoredLoadout(character, zdo, restoredMask);
        ActivateStoredModifierState(character, zdo, restoredMask);
        return true;
    }

    private static void ActivateStoredModifierState(Character character, ZDO zdo, ModifierMask mask)
    {
        RefreshModifierHotPathState(character, zdo);
        PassiveModifierSchedule? schedule = null;
        if (HasModifier(mask, ModifierMask.Chameleon))
        {
            schedule = GetPassiveModifierSchedule(character, zdo, Time.time);
            float interval = ResolveChameleonInterval(zdo.GetFloat(ChameleonIntervalKey, ChameleonDefaultInterval));
            schedule.NextChameleon = Time.time + interval;
        }

        if (HasModifier(mask, ModifierMask.Blamer))
        {
            schedule ??= GetPassiveModifierSchedule(character, zdo, Time.time);
            schedule.NextBlamer = Time.time + BlamerTickInterval;
        }

        ApplyRuntimeModifierStats(character, zdo);
    }

    private static string SerializeModifierState(ZDOID id)
    {
        ZPackage package = new();
        package.Write(ModifierStateSnapshotVersion);
        WriteModifierStateEntries<float>(package, id, ZDOExtraData.GetFloat, static (pkg, value) => pkg.Write(value));
        WriteModifierStateEntries<Vector3>(package, id, ZDOExtraData.GetVec3, static (pkg, value) => pkg.Write(value));
        WriteModifierStateEntries<Quaternion>(package, id, ZDOExtraData.GetQuaternion, static (pkg, value) => pkg.Write(value));
        WriteModifierStateEntries<int>(package, id, ZDOExtraData.GetInt, static (pkg, value) => pkg.Write(value));
        WriteModifierStateEntries<long>(package, id, ZDOExtraData.GetLong, static (pkg, value) => pkg.Write(value));
        WriteModifierStateEntries<string>(package, id, ZDOExtraData.GetString, static (pkg, value) => pkg.Write(value));
        WriteModifierStateEntries<byte[]>(package, id, ZDOExtraData.GetByteArray, static (pkg, value) => pkg.Write(value));
        return Convert.ToBase64String(package.GetArray());
    }

    private delegate bool TryReadZdoValue<T>(ZDOID id, int key, out T value);

    private static void WriteModifierStateEntries<T>(
        ZPackage package,
        ZDOID id,
        TryReadZdoValue<T> readValue,
        Action<ZPackage, T> writeValue)
    {
        List<KeyValuePair<int, T>> entries = new();
        foreach (int key in ModifierStateKeyHashes)
        {
            if (readValue(id, key, out T value))
                entries.Add(new KeyValuePair<int, T>(key, value));
        }
        entries.Sort(static (a, b) => a.Key.CompareTo(b.Key));
        package.Write(entries.Count);
        foreach (KeyValuePair<int, T> entry in entries)
        {
            package.Write(entry.Key);
            writeValue(package, entry.Value);
        }
    }

    private static bool TryDeserializeModifierState(
        string serializedState,
        out ModifierStateSnapshot? snapshot,
        out string error)
    {
        snapshot = null;
        error = string.Empty;
        try
        {
            byte[] bytes = Convert.FromBase64String(serializedState);
            if (bytes.Length == 0 || bytes.Length > MaximumModifierStateSnapshotBytes)
            {
                throw new FormatException($"Snapshot size {bytes.Length} is outside the supported range.");
            }

            ZPackage package = new(bytes);
            int version = package.ReadInt();
            if (version != ModifierStateSnapshotVersion)
            {
                throw new FormatException($"Unsupported snapshot version {version}.");
            }

            HashSet<int> seenHashes = new();
            ModifierStateSnapshot parsed = new()
            {
                Floats = ReadModifierStateEntries(package, seenHashes, static pkg => pkg.ReadSingle()),
                Vectors = ReadModifierStateEntries(package, seenHashes, static pkg => pkg.ReadVector3()),
                Quaternions = ReadModifierStateEntries(package, seenHashes, static pkg => pkg.ReadQuaternion()),
                Ints = ReadModifierStateEntries(package, seenHashes, static pkg => pkg.ReadInt()),
                Longs = ReadModifierStateEntries(package, seenHashes, static pkg => pkg.ReadLong()),
                Strings = ReadModifierStateEntries(package, seenHashes, static pkg => pkg.ReadString()),
                ByteArrays = ReadModifierStateEntries(package, seenHashes, static pkg => pkg.ReadByteArray())
            };

            if (package.GetPos() != package.Size())
            {
                throw new FormatException("Snapshot contains trailing data.");
            }

            int appliedHash = AppliedKey.GetStableHashCode();
            if (!parsed.Ints.Any(entry => entry.Key == appliedHash && entry.Value != 0))
            {
                throw new FormatException("Snapshot does not contain an applied modifier state.");
            }

            snapshot = parsed;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static List<KeyValuePair<int, T>> ReadModifierStateEntries<T>(
        ZPackage package,
        HashSet<int> seenHashes,
        Func<ZPackage, T> readValue)
    {
        int count = package.ReadInt();
        if (count < 0 || count > ModifierStateKeyHashes.Count)
        {
            throw new FormatException($"Invalid modifier entry count {count}.");
        }

        List<KeyValuePair<int, T>> entries = new(count);
        for (int index = 0; index < count; index++)
        {
            int hash = package.ReadInt();
            if (!ModifierStateKeyHashes.Contains(hash) || !seenHashes.Add(hash))
            {
                throw new FormatException($"Unexpected or duplicate modifier key {hash}.");
            }

            entries.Add(new KeyValuePair<int, T>(hash, readValue(package)));
        }

        return entries;
    }

    private static void ClearSerializedModifierState(ZDO zdo)
    {
        ZDOID id = zdo.m_uid;
        // Iterate our own keys. The game's bulk data may be a live view of the arrays being changed.
        foreach (int hash in ModifierStateKeyHashes)
        {
            zdo.RemoveFloat(hash);
            zdo.RemoveVec3(hash);
            zdo.RemoveQuaternion(hash);
            zdo.RemoveInt(hash);
            zdo.RemoveLong(hash);
            if (ZDOExtraData.GetString(id, hash, out _))
                zdo.Set(hash, string.Empty);
            if (ZDOExtraData.GetByteArray(id, hash, out _))
                zdo.Set(hash, Array.Empty<byte>());
        }
    }

    private sealed class ModifierStateSnapshot
    {
        public List<KeyValuePair<int, float>> Floats { get; set; } = new();
        public List<KeyValuePair<int, Vector3>> Vectors { get; set; } = new();
        public List<KeyValuePair<int, Quaternion>> Quaternions { get; set; } = new();
        public List<KeyValuePair<int, int>> Ints { get; set; } = new();
        public List<KeyValuePair<int, long>> Longs { get; set; } = new();
        public List<KeyValuePair<int, string>> Strings { get; set; } = new();
        public List<KeyValuePair<int, byte[]>> ByteArrays { get; set; } = new();
    }

    private static void CaptureInheritedReapingHealthRatio(ZDO source, Character target, ModifierMask mask)
    {
        int targetId = target.GetInstanceID();
        PendingReapingHealthBonusRatios.Remove(targetId);
        if (!HasModifier(mask, ModifierMask.Reaping))
        {
            return;
        }

        float sourceBaseMaxHealth = source.GetFloat(ReapingBaseMaxHealthKey, 0f);
        float sourceBonusHealth = source.GetFloat(ReapingBonusHealthKey, 0f);
        if (sourceBaseMaxHealth > 0f && sourceBonusHealth > 0f)
        {
            PendingReapingHealthBonusRatios[targetId] = sourceBonusHealth / sourceBaseMaxHealth;
        }
    }

    private static void ClearStoredRuntimeModifierState(ZDO zdo)
    {
        CreatureSoulbound.ClearLinks(zdo);
        CreatureVoidcaller.ClearAttackers(zdo);
        zdo.RemoveFloat(DeathwardNextReadyTimeKey);
        zdo.RemoveInt(DeathwardActivationCountKey);
        zdo.RemoveFloat(BlinkNextTimeKey);
        zdo.RemoveFloat(BlinkAlertStartTimeKey);
        zdo.RemoveFloat(KnockbackNextReadyTimeKey);
        zdo.RemoveFloat(ReapingBaseMaxHealthKey);
        zdo.RemoveInt(ReapingHealActivationCountKey);
        zdo.RemoveFloat(ReapingBonusHealthKey);
        zdo.RemoveFloat(ReapingDamageBonusKey);
        zdo.RemoveFloat(ReapingScaleBonusKey);
        zdo.RemoveVec3(ReapingBaseScaleKey);
        zdo.RemoveInt(AdaptiveTypeKey);
        zdo.RemoveFloat(AdaptiveUntilKey);
        zdo.RemoveInt(ChameleonTypeKey);
        zdo.RemoveFloat(BlamerAccumulatedKarmaKey);
        zdo.RemoveInt(BlamerActiveKey);
    }

    private static void CopyStoredRuntimeModifierState(ZDO source, ZDO target, ModifierMask mask)
    {
        if (HasModifier(mask, ModifierMask.Deathward))
        {
            CopyNonZeroFloat(source, target, DeathwardNextReadyTimeKey);
            CopyNonZeroInt(source, target, DeathwardActivationCountKey);
        }

        if (HasModifier(mask, ModifierMask.Knockback))
        {
            CopyNonZeroFloat(source, target, KnockbackNextReadyTimeKey);
        }

        if (HasModifier(mask, ModifierMask.Blink))
        {
            CopyNonZeroFloat(source, target, BlinkNextTimeKey);
            CopyNonZeroFloat(source, target, BlinkAlertStartTimeKey);
        }

        if (HasModifier(mask, ModifierMask.Reaping))
        {
            CopyNonZeroInt(source, target, ReapingHealActivationCountKey);
            CopyNonZeroFloat(source, target, ReapingBonusHealthKey);
            CopyNonZeroFloat(source, target, ReapingDamageBonusKey);
            CopyNonZeroFloat(source, target, ReapingScaleBonusKey);
        }

        if (HasModifier(mask, ModifierMask.Adaptive))
        {
            CopyNonZeroInt(source, target, AdaptiveTypeKey);
            CopyNonZeroFloat(source, target, AdaptiveUntilKey);
        }

        if (HasModifier(mask, ModifierMask.Chameleon))
        {
            CopyNonZeroInt(source, target, ChameleonTypeKey);
        }

        if (HasModifier(mask, ModifierMask.Blamer))
        {
            CopyNonZeroFloat(source, target, BlamerAccumulatedKarmaKey);
        }
    }

    private static void CopyNonZeroFloat(ZDO source, ZDO target, string key)
    {
        float value = source.GetFloat(key, 0f);
        if (value != 0f)
        {
            target.Set(key, value);
        }
    }

    private static void CopyNonZeroInt(ZDO source, ZDO target, string key)
    {
        int value = source.GetInt(key, 0);
        if (value != 0)
        {
            target.Set(key, value);
        }
    }

    internal static bool NeedsPassiveModifierUpdate(Character character)
    {
        if (character == null || character.IsPlayer())
        {
            return false;
        }

        int id = character.GetInstanceID();
        if (!CreatureLevelManager.IsLevelSystemEnabled())
        {
            PassiveModifierSchedules.Remove(id);
            return false;
        }

        if (ActivePassiveModifierCharacters.Contains(id))
        {
            ZNetView? activeView = character.m_nview;
            if (activeView == null || !activeView.IsValid() || !activeView.IsOwner())
            {
                PassiveModifierSchedules.Remove(id);
                if (TryGetZdo(character, out ZDO ownershipZdo) && ownershipZdo.GetBool(AppliedKey, false))
                {
                    TrackRuntimeModifiers(character, ownershipZdo);
                }
                else
                {
                    ActivePassiveModifierCharacters.Remove(id);
                    PassiveModifierProbeDoneCharacters.Remove(id);
                    RuntimeModifierReprobeTimes[id] = Time.unscaledTime + RuntimeModifierReprobeInterval;
                }

                return false;
            }

            return !TryGetZdo(character, out ZDO activeZdo) ||
                   IsPassiveModifierUpdateDue(character, activeZdo, Time.time);
        }

        if (PassiveModifierProbeDoneCharacters.Contains(id))
        {
            return false;
        }

        if (RuntimeModifierReprobeTimes.TryGetValue(id, out float nextProbe))
        {
            if (Time.unscaledTime < nextProbe)
            {
                return false;
            }

            RuntimeModifierReprobeTimes.Remove(id);
        }

        if (TryGetZdo(character, out ZDO zdo) && zdo.GetBool(AppliedKey, false))
        {
            TrackRuntimeModifiers(character, zdo);
        }
        else
        {
            RuntimeModifierReprobeTimes[id] = Time.unscaledTime + RuntimeModifierReprobeInterval;
            return false;
        }

        ZNetView? nview = character.m_nview;
        return ActivePassiveModifierCharacters.Contains(id) &&
               nview != null &&
               nview.IsValid() &&
               nview.IsOwner();
    }

    private static bool IsPassiveModifierUpdateDue(Character character, ZDO zdo, float now)
    {
        ModifierMask mask = GetStoredModifierMask(zdo);
        PassiveModifierSchedule schedule = GetPassiveModifierSchedule(character, zdo, now);
        return (HasModifier(mask, ModifierMask.Regenerating) && now >= schedule.NextRegeneration) ||
               (HasModifier(mask, ModifierMask.Chameleon) && now >= schedule.NextChameleon) ||
               (HasModifier(mask, ModifierMask.Blamer) && now >= schedule.NextBlamer) ||
               (HasModifier(mask, ModifierMask.Voidcaller) && now >= schedule.NextVoidcaller) ||
               (HasModifier(mask, ModifierMask.ToxicAura) && now >= schedule.NextToxicAura);
    }

    private static PassiveModifierSchedule GetPassiveModifierSchedule(Character character, ZDO zdo, float now)
    {
        int id = character.GetInstanceID();
        if (!PassiveModifierSchedules.TryGetValue(id, out PassiveModifierSchedule schedule))
        {
            float chameleonInterval = ResolveChameleonInterval(zdo.GetFloat(ChameleonIntervalKey, ChameleonDefaultInterval));
            schedule = new PassiveModifierSchedule
            {
                NextRegeneration = now + 1f,
                NextChameleon = now + chameleonInterval,
                NextBlamer = now + BlamerTickInterval,
                NextVoidcaller = now + 1f,
                NextToxicAura = now + CreatureToxicAura.TickInterval
            };
            PassiveModifierSchedules[id] = schedule;
        }

        return schedule;
    }

    private static void TrackRuntimeModifiers(Character character, ZDO zdo)
    {
        int id = character.GetInstanceID();
        PassiveModifierProbeDoneCharacters.Add(id);
        ModifierMask mask = GetStoredModifierMask(zdo);
        CreaturePassiveVisual.Track(character, mask);
        CreatureSoulbound.Track(character, HasModifier(mask, ModifierMask.Soulbound));
        CreatureToxicAura.Track(character, HasModifier(mask, ModifierMask.ToxicAura));
        CreatureNecromancer.Track(character, HasModifier(mask, ModifierMask.Necromancer));
        if (character.IsDead())
        {
            ActivePassiveModifierCharacters.Remove(id);
            PassiveModifierSchedules.Remove(id);
            ActiveReapingModifierCharacters.Remove(id);
            UnqueryableReapingModifierCharacters.Remove(id);
            RuntimeModifierReprobeTimes.Remove(id);
            return;
        }

        if (!CreatureLevelManager.AllowsModifierEffects(character))
        {
            ZNetView? disabledView = character.m_nview;
            if (HasModifier(mask, ModifierMask.Blamer) &&
                disabledView != null &&
                disabledView.IsValid() &&
                disabledView.IsOwner())
            {
                SetBlamerActive(character, zdo, false);
            }

            ActivePassiveModifierCharacters.Remove(id);
            PassiveModifierSchedules.Remove(id);
            ActiveReapingModifierCharacters.Remove(id);
            UnqueryableReapingModifierCharacters.Remove(id);
            ModifierMask trackedMask = ModifierMask.Regenerating | ModifierMask.Chameleon | ModifierMask.Blamer | ModifierMask.Reaping | ModifierMask.ToxicAura | ModifierMask.Voidcaller;
            if ((mask & trackedMask) != 0)
            {
                PassiveModifierProbeDoneCharacters.Remove(id);
                RuntimeModifierReprobeTimes[id] = Time.unscaledTime + RuntimeModifierReprobeInterval;
            }
            else
            {
                RuntimeModifierReprobeTimes.Remove(id);
            }

            return;
        }

        bool hasRegenerating = HasModifier(mask, ModifierMask.Regenerating) && zdo.GetFloat(RegeneratingPowerKey, 0f) > 0f;
        bool hasChameleon = HasModifier(mask, ModifierMask.Chameleon) &&
                            zdo.GetFloat(ChameleonIntervalKey, 0f) > 0f &&
                            HasEligibleChameleonType(character);
        ZNetView? nview = character.m_nview;
        bool canRunPassiveModifier = nview != null && nview.IsValid() && nview.IsOwner();
        if (!canRunPassiveModifier)
        {
            PendingBlamerKarmaRequests.Remove(id);
        }

        bool hasStoredBlamer = HasModifier(mask, ModifierMask.Blamer);
        bool blamerHasKarmaRemaining = HasBlamerKarmaRemaining(zdo);
        if (hasStoredBlamer && !blamerHasKarmaRemaining && canRunPassiveModifier)
        {
            ExhaustBlamer(character, zdo);
            mask = GetStoredModifierMask(zdo);
            hasStoredBlamer = false;
        }

        float blamerPower = zdo.GetFloat(BlamerKarmaPerSecondKey, 0f);
        float blamerFleeHealthRatio = zdo.GetFloat(BlamerFleeHealthRatioKey, BlamerDefaultFleeHealthRatio);
        bool hasBlamer = hasStoredBlamer &&
                         blamerPower > 0f &&
                         blamerFleeHealthRatio > 0f &&
                         blamerHasKarmaRemaining &&
                         !character.IsTamed() &&
                         character.GetBaseAI() is MonsterAI &&
                         !CreatureKarmaManager.IsKarmaSummonedCreature(character);
        if (hasStoredBlamer && !hasBlamer && canRunPassiveModifier)
        {
            SetBlamerActive(character, zdo, false);
        }

        bool hasReaping = HasModifier(mask, ModifierMask.Reaping) && HasStoredReapingSettings(zdo);
        bool hasToxicAura = HasModifier(mask, ModifierMask.ToxicAura) &&
                            zdo.GetFloat(ToxicAuraPowerKey, ToxicAuraDefaultPower) > 0f;
        bool hasPassiveModifier = hasRegenerating || hasChameleon || hasBlamer || hasToxicAura ||
                                  HasModifier(mask, ModifierMask.Voidcaller) && CreatureVoidcaller.CanCast(character);
        if (hasPassiveModifier && canRunPassiveModifier)
        {
            ActivePassiveModifierCharacters.Add(id);
        }
        else
        {
            ActivePassiveModifierCharacters.Remove(id);
            PassiveModifierSchedules.Remove(id);
        }

        bool needsBlamerOwnerCleanup = hasStoredBlamer && !blamerHasKarmaRemaining;
        if ((hasPassiveModifier || needsBlamerOwnerCleanup) && !canRunPassiveModifier)
        {
            PassiveModifierProbeDoneCharacters.Remove(id);
            RuntimeModifierReprobeTimes[id] = Time.unscaledTime + RuntimeModifierReprobeInterval;
        }
        else
        {
            RuntimeModifierReprobeTimes.Remove(id);
        }

        if (hasReaping)
        {
            bool needsColliderClassification =
                !ActiveReapingModifierCharacters.TryGetValue(id, out Character tracked) ||
                !ReferenceEquals(tracked, character);
            ActiveReapingModifierCharacters[id] = character;
            if (needsColliderClassification)
            {
                if (HasQueryableReapingCollider(character))
                {
                    UnqueryableReapingModifierCharacters.Remove(id);
                }
                else
                {
                    UnqueryableReapingModifierCharacters[id] = character;
                }
            }
        }
        else
        {
            ActiveReapingModifierCharacters.Remove(id);
            UnqueryableReapingModifierCharacters.Remove(id);
        }
    }

    private static void UntrackRuntimeModifiers(Character character)
    {
        if (character == null)
        {
            return;
        }

        int id = character.GetInstanceID();
        CreaturePassiveVisual.Forget(id);
        CreatureSoulbound.Forget(id);
        CreatureToxicAura.Forget(id);
        CreatureVoidcaller.Forget(character);
        CreatureNecromancer.Forget(character);
        PassiveModifierProbeDoneCharacters.Remove(id);
        ActivePassiveModifierCharacters.Remove(id);
        PassiveModifierSchedules.Remove(id);
        ActiveReapingModifierCharacters.Remove(id);
        UnqueryableReapingModifierCharacters.Remove(id);
        RuntimeModifierReprobeTimes.Remove(id);
    }

    private static bool HasQueryableReapingCollider(Character character)
    {
        int layerMask = GetCharacterLayerMask();
        foreach (Collider collider in character.GetComponentsInChildren<Collider>(true))
        {
            if (collider != null &&
                collider.enabled &&
                collider.gameObject.activeInHierarchy &&
                (layerMask & (1 << collider.gameObject.layer)) != 0)
            {
                return true;
            }
        }

        return false;
    }

    private static void StoreModifierPowers(ZDO zdo, ModifierMask mask, ModifierPowerDefinition powers)
    {
        foreach (ModifierSpec spec in ModifierSpecs)
        {
            bool active = HasModifier(mask, spec.Mask);
            if (spec.ProcChanceKey is { } chanceKey)
            {
                SetActiveFloat(zdo, chanceKey, active, ResolveAfflictionProcChance(powers.Get(chanceKey)) * 100f);
                // Disorienting has no separate strength. Its only scalar is the proc chance.
                if (spec.Mask == ModifierMask.Disorienting) continue;
            }

            if (active)
            {
                zdo.Set(spec.PowerKey, spec.ResolvePower(spec.GetPower(powers)));
            }
            else
            {
                zdo.RemoveFloat(spec.PowerKey);
            }
        }

        SetActiveFloat(zdo, ReflectionChanceKey, HasModifier(mask, ModifierMask.Reflection),
            Mathf.Clamp01(powers.ReflectionProcChance ?? ReflectionDefaultProcChance) * 100f);
        bool exposedActive = HasModifier(mask, ModifierMask.Exposed);
        SetActiveFloat(zdo, ExposedDurationKey, exposedActive, ResolvePlayerDebuffDuration(powers.ExposedDuration, ExposedDefaultDuration));
        bool weakenedActive = HasModifier(mask, ModifierMask.Weakened);
        SetActiveFloat(zdo, WeakenedDurationKey, weakenedActive, ResolvePlayerDebuffDuration(powers.WeakenedDuration, WeakenedDefaultDuration));
        bool witheredActive = HasModifier(mask, ModifierMask.Withered);
        SetActiveFloat(zdo, WitheredDurationKey, witheredActive, ResolvePlayerDebuffDuration(powers.WitheredDuration, WitheredDefaultDuration));
        bool cripplingActive = HasModifier(mask, ModifierMask.Crippling);
        SetActiveFloat(zdo, CripplingJumpPowerKey, cripplingActive, Mathf.Clamp01(powers.CripplingJump ?? CripplingDefaultPower));
        SetActiveFloat(zdo, CripplingDurationKey, cripplingActive, ResolvePlayerDebuffDuration(powers.CripplingDuration, CripplingDefaultDuration));
        bool disruptiveActive = HasModifier(mask, ModifierMask.Disruptive);
        SetActiveFloat(zdo, DisruptiveEitrPowerKey, disruptiveActive, ClampBonus(powers.DisruptiveEitr ?? DisruptiveDefaultEitrPower));
        SetActiveFloat(zdo, DisruptiveDurationKey, disruptiveActive, ResolvePlayerDebuffDuration(powers.DisruptiveDuration, DisruptiveDefaultDuration));
        bool adrenalineDrainActive = HasModifier(mask, ModifierMask.AdrenalineDrain);
        SetActiveFloat(zdo, AdrenalineDrainGainReductionKey, adrenalineDrainActive, Mathf.Clamp01(powers.AdrenalineDrainGainReduction ?? AdrenalineDrainDefaultGainReduction));
        SetActiveFloat(zdo, AdrenalineDrainDurationKey, adrenalineDrainActive, ResolvePlayerDebuffDuration(powers.AdrenalineDrainDuration, AdrenalineDrainDefaultDuration));
        bool corrosiveActive = HasModifier(mask, ModifierMask.Corrosive);
        SetActiveFloat(zdo, CorrosionPerSecondKey, corrosiveActive, Mathf.Clamp01(powers.CorrosionPerSecond ?? DefaultCorrosionPerSecond));
        SetActiveFloat(zdo, CorrosiveDurationKey, corrosiveActive, ResolvePlayerDebuffDuration(powers.CorrosiveDuration, CorrosiveDefaultDuration));
        SetActiveFloat(zdo, BlindingDurationKey, HasModifier(mask, ModifierMask.Blinding),
            ResolvePlayerDebuffDuration(powers.BlindingDuration, BlindingDefaultDuration));
        SetActiveFloat(zdo, DisorientingDurationKey, HasModifier(mask, ModifierMask.Disorienting),
            ResolvePlayerDebuffDuration(powers.DisorientingDuration, DisorientingDefaultDuration));

        bool deathwardActive = HasModifier(mask, ModifierMask.Deathward);
        SetActiveFloat(zdo, DeathwardCooldownKey, deathwardActive, ResolveDeathwardCooldown(powers.DeathwardCooldown));
        bool voidcaller = HasModifier(mask, ModifierMask.Voidcaller);
        SetActiveFloat(zdo, VoidcallerDelayKey, voidcaller, powers.VoidcallerDelay ?? VoidcallerDefaultDelay);
        SetActiveFloat(zdo, VoidcallerRadiusKey, voidcaller, powers.VoidcallerRadius ?? VoidcallerDefaultRadius);
        SetActiveFloat(zdo, VoidcallerHeightKey, voidcaller, powers.VoidcallerHeight ?? VoidcallerDefaultHeight);
        bool soulbound = HasModifier(mask, ModifierMask.Soulbound);
        SetActiveInt(zdo, CreatureSoulbound.LimitKey, soulbound, powers.SoulboundLimit ?? CreatureSoulbound.DefaultLimit);
        SetActiveFloat(zdo, CreatureSoulbound.CooldownKey, soulbound, powers.SoulboundCooldown ?? CreatureSoulbound.DefaultCooldown);
        SetActiveInt(zdo, NecromancerMaxRaisesKey, HasModifier(mask, ModifierMask.Necromancer),
            Math.Max(1, powers.NecromancerMaxRaises ?? NecromancerDefaultMaxRaises));
        SetActiveInt(zdo, DeathwardMaxActivationsKey, deathwardActive, ResolveDeathwardMaxActivations(powers.DeathwardMaxActivations));
        bool regeneratingActive = HasModifier(mask, ModifierMask.Regenerating);
        SetActiveFloat(
            zdo,
            RegeneratingHealthPerSecondCapKey,
            regeneratingActive,
            ResolveRegeneratingHealthPerSecondCap(powers.RegeneratingHealthPerSecondCap));
        bool reapingActive = HasModifier(mask, ModifierMask.Reaping);
        SetActiveInt(zdo, ReapingHealMaxActivationsKey, reapingActive, Math.Max(1, powers.ReapingHealMaxActivations ?? ReapingDefaultHealMaxActivations));
        SetActiveFloat(zdo, ReapingMaxHealthPerKillKey, reapingActive, Mathf.Max(0f, powers.ReapingMaxHealthPerKill ?? ReapingDefaultMaxHealthPerKill));
        SetActiveFloat(zdo, ReapingMaxHealthCapKey, reapingActive, Mathf.Max(0f, powers.ReapingMaxHealthCap ?? ReapingDefaultMaxHealthCap));
        SetActiveFloat(zdo, ReapingDamagePerKillKey, reapingActive, Mathf.Max(0f, powers.ReapingDamagePerKill ?? ReapingDefaultDamagePerKill));
        SetActiveFloat(zdo, ReapingDamageCapKey, reapingActive, Mathf.Max(0f, powers.ReapingDamageCap ?? ReapingDefaultDamageCap));
        SetActiveFloat(zdo, ReapingScalePerKillKey, reapingActive, Mathf.Max(0f, powers.ReapingScalePerKill ?? ReapingDefaultScalePerKill));
        SetActiveFloat(zdo, ReapingScaleCapKey, reapingActive, Mathf.Max(0f, powers.ReapingScaleCap ?? ReapingDefaultScaleCap));
        bool blinkActive = HasModifier(mask, ModifierMask.Blink);
        SetActiveFloat(zdo, BlinkCooldownKey, blinkActive, ResolveBlinkCooldown(powers.BlinkCooldown));
        SetActiveFloat(zdo, BlinkMaxRangeKey, blinkActive, ResolveBlinkMaxRange(powers.BlinkMaxRange));

        bool knockbackActive = HasModifier(mask, ModifierMask.Knockback);
        SetActiveFloat(zdo, KnockbackCooldownKey, knockbackActive, ResolveKnockbackCooldown(powers.KnockbackCooldown));
        bool blamerActive = HasModifier(mask, ModifierMask.Blamer);
        SetActiveFloat(zdo, BlamerMaxKarmaGainKey, blamerActive, ResolveBlamerMaxKarmaGain(powers.BlamerMaxKarmaGain));
        SetActiveFloat(zdo, BlamerFleeHealthRatioKey, blamerActive, ResolveBlamerFleeHealthRatio(powers.BlamerFleeHealthRatio));
    }

    private static void SetActiveFloat(ZDO zdo, string key, bool active, float value)
    {
        if (active)
        {
            zdo.Set(key, value);
        }
        else
        {
            zdo.RemoveFloat(key);
        }
    }

    private static void SetActiveInt(ZDO zdo, string key, bool active, int value)
    {
        if (active)
        {
            zdo.Set(key, value);
        }
        else
        {
            zdo.RemoveInt(key);
        }
    }

    internal static void ValidateStartedLoadout(Humanoid humanoid)
    {
        if (!humanoid.IsPlayer() && TryGetZdo(humanoid, out ZDO zdo) && humanoid.m_nview.IsOwner())
            ValidateStoredLoadout(humanoid, zdo, GetStoredModifierMask(zdo));
    }

    private static ModifierMask ValidateStoredLoadout(Character character, ZDO zdo, ModifierMask mask)
    {
        ModifierMask unsupported = CreatureAttackLoadout.Unsupported(character, mask);
        if (unsupported == ModifierMask.None) return mask;
        mask &= ~unsupported;
        SetStoredModifierMask(zdo, mask);
        if (HasModifier(unsupported, ModifierMask.Homing))
            zdo.RemoveFloat(HomingStrongChanceKey.GetStableHashCode());
        if (HasModifier(unsupported, ModifierMask.Enraged))
            zdo.RemoveFloat(EnragedBonusKey.GetStableHashCode());
        InvalidateModifierCaches(character);
        return mask;
    }

    private static void CopyStoredModifierPowers(ZDO source, ZDO target, ModifierMask mask)
    {
        foreach (ModifierSpec spec in ModifierSpecs)
        {
            bool active = HasModifier(mask, spec.Mask);
            if (spec.ProcChanceKey is { } chanceKey)
            {
                SetActiveFloat(target, chanceKey, active, source.GetFloat(chanceKey, DefaultAfflictionProcChance * 100f));
                if (spec.Mask == ModifierMask.Disorienting) continue;
            }
            float fallback = spec.Mask == ModifierMask.Homing ? HomingDefaultStrongChance : 0f;
            SetActiveFloat(target, spec.PowerKey, active, source.GetFloat(spec.PowerKey, fallback));
        }

        SetActiveFloat(target, ReflectionChanceKey, HasModifier(mask, ModifierMask.Reflection), source.GetFloat(ReflectionChanceKey, 0f));
        bool exposedActive = HasModifier(mask, ModifierMask.Exposed);
        SetActiveFloat(target, ExposedDurationKey, exposedActive, source.GetFloat(ExposedDurationKey, ExposedDefaultDuration));
        bool weakenedActive = HasModifier(mask, ModifierMask.Weakened);
        SetActiveFloat(target, WeakenedDurationKey, weakenedActive, source.GetFloat(WeakenedDurationKey, WeakenedDefaultDuration));
        bool witheredActive = HasModifier(mask, ModifierMask.Withered);
        SetActiveFloat(target, WitheredDurationKey, witheredActive, source.GetFloat(WitheredDurationKey, WitheredDefaultDuration));
        bool cripplingActive = HasModifier(mask, ModifierMask.Crippling);
        SetActiveFloat(target, CripplingJumpPowerKey, cripplingActive, source.GetFloat(CripplingJumpPowerKey, 0f));
        SetActiveFloat(target, CripplingDurationKey, cripplingActive, source.GetFloat(CripplingDurationKey, CripplingDefaultDuration));
        bool disruptiveActive = HasModifier(mask, ModifierMask.Disruptive);
        SetActiveFloat(target, DisruptiveEitrPowerKey, disruptiveActive, source.GetFloat(DisruptiveEitrPowerKey, DisruptiveDefaultEitrPower));
        SetActiveFloat(target, DisruptiveDurationKey, disruptiveActive, source.GetFloat(DisruptiveDurationKey, DisruptiveDefaultDuration));
        bool adrenalineDrainActive = HasModifier(mask, ModifierMask.AdrenalineDrain);
        SetActiveFloat(target, AdrenalineDrainGainReductionKey, adrenalineDrainActive, source.GetFloat(AdrenalineDrainGainReductionKey, 0f));
        SetActiveFloat(target, AdrenalineDrainDurationKey, adrenalineDrainActive, source.GetFloat(AdrenalineDrainDurationKey, AdrenalineDrainDefaultDuration));
        bool corrosiveActive = HasModifier(mask, ModifierMask.Corrosive);
        SetActiveFloat(target, CorrosionPerSecondKey, corrosiveActive, source.GetFloat(CorrosionPerSecondKey, DefaultCorrosionPerSecond));
        SetActiveFloat(target, CorrosiveDurationKey, corrosiveActive, source.GetFloat(CorrosiveDurationKey, CorrosiveDefaultDuration));
        SetActiveFloat(target, BlindingDurationKey, HasModifier(mask, ModifierMask.Blinding),
            source.GetFloat(BlindingDurationKey, BlindingDefaultDuration));
        SetActiveFloat(target, DisorientingDurationKey, HasModifier(mask, ModifierMask.Disorienting),
            source.GetFloat(DisorientingDurationKey, DisorientingDefaultDuration));

        bool deathwardActive = HasModifier(mask, ModifierMask.Deathward);
        SetActiveFloat(target, DeathwardCooldownKey, deathwardActive, source.GetFloat(DeathwardCooldownKey, 0f));
        bool voidcaller = HasModifier(mask, ModifierMask.Voidcaller);
        SetActiveFloat(target, VoidcallerDelayKey, voidcaller, source.GetFloat(VoidcallerDelayKey, VoidcallerDefaultDelay));
        SetActiveFloat(target, VoidcallerRadiusKey, voidcaller, source.GetFloat(VoidcallerRadiusKey, VoidcallerDefaultRadius));
        SetActiveFloat(target, VoidcallerHeightKey, voidcaller, source.GetFloat(VoidcallerHeightKey, VoidcallerDefaultHeight));
        bool soulbound = HasModifier(mask, ModifierMask.Soulbound);
        SetActiveInt(target, CreatureSoulbound.LimitKey, soulbound, source.GetInt(CreatureSoulbound.LimitKey, CreatureSoulbound.DefaultLimit));
        SetActiveFloat(target, CreatureSoulbound.CooldownKey, soulbound, source.GetFloat(CreatureSoulbound.CooldownKey, CreatureSoulbound.DefaultCooldown));
        SetActiveInt(target, NecromancerMaxRaisesKey, HasModifier(mask, ModifierMask.Necromancer),
            source.GetInt(NecromancerMaxRaisesKey, NecromancerDefaultMaxRaises));
        SetActiveInt(target, DeathwardMaxActivationsKey, deathwardActive, source.GetInt(DeathwardMaxActivationsKey, 0));
        bool regeneratingActive = HasModifier(mask, ModifierMask.Regenerating);
        SetActiveFloat(
            target,
            RegeneratingHealthPerSecondCapKey,
            regeneratingActive,
            source.GetFloat(RegeneratingHealthPerSecondCapKey, RegeneratingDefaultHealthPerSecondCap));
        bool reapingActive = HasModifier(mask, ModifierMask.Reaping);
        SetActiveInt(target, ReapingHealMaxActivationsKey, reapingActive, source.GetInt(ReapingHealMaxActivationsKey, 0));
        SetActiveFloat(target, ReapingMaxHealthPerKillKey, reapingActive, source.GetFloat(ReapingMaxHealthPerKillKey, 0f));
        SetActiveFloat(target, ReapingMaxHealthCapKey, reapingActive, source.GetFloat(ReapingMaxHealthCapKey, 0f));
        SetActiveFloat(target, ReapingDamagePerKillKey, reapingActive, source.GetFloat(ReapingDamagePerKillKey, 0f));
        SetActiveFloat(target, ReapingDamageCapKey, reapingActive, source.GetFloat(ReapingDamageCapKey, 0f));
        SetActiveFloat(target, ReapingScalePerKillKey, reapingActive, source.GetFloat(ReapingScalePerKillKey, 0f));
        SetActiveFloat(target, ReapingScaleCapKey, reapingActive, source.GetFloat(ReapingScaleCapKey, 0f));
        bool blinkActive = HasModifier(mask, ModifierMask.Blink);
        SetActiveFloat(target, BlinkCooldownKey, blinkActive, source.GetFloat(BlinkCooldownKey, 0f));
        SetActiveFloat(target, BlinkMaxRangeKey, blinkActive, source.GetFloat(BlinkMaxRangeKey, 0f));

        bool knockbackActive = HasModifier(mask, ModifierMask.Knockback);
        SetActiveFloat(target, KnockbackCooldownKey, knockbackActive, source.GetFloat(KnockbackCooldownKey, 0f));
        bool blamerActive = HasModifier(mask, ModifierMask.Blamer);
        SetActiveFloat(target, BlamerMaxKarmaGainKey, blamerActive, source.GetFloat(BlamerMaxKarmaGainKey, 0f));
        SetActiveFloat(target, BlamerFleeHealthRatioKey, blamerActive, source.GetFloat(BlamerFleeHealthRatioKey, 0f));
    }

    private static ModifierMask MaskForPowerLimit(float limit)
    {
        ModifierMask mask = ModifierMask.None;
        foreach (ModifierSpec spec in ModifierSpecs)
            if (CreatureModifierCatalog.PowerLimit(spec.Key) == limit) mask |= spec.Mask;
        return mask;
    }

    private static float ClampBonus(float value) => Mathf.Clamp(value, 0f, CreatureModifierCatalog.MaxBonus);

    private static float ClampPower(ModifierMask modifier, float value)
    {
        if (HasModifier(BonusPowerMask, modifier)) return ClampBonus(value);
        return HasModifier(SpeedPowerMask, modifier)
            ? Mathf.Clamp(value, 0f, CreatureModifierCatalog.MaxSpeedBonus)
            : Mathf.Clamp01(value);
    }

    private static float ClampUndodgeableDamageReduction(float? value)
    {
        float reduction = value ?? UndodgeableDefaultDamageReduction;
        return float.IsNaN(reduction) || float.IsInfinity(reduction)
            ? UndodgeableDefaultDamageReduction
            : Mathf.Clamp01(reduction);
    }

    private static float ClampChance(float? value)
    {
        return !value.HasValue || float.IsNaN(value.Value) ? 0f : Mathf.Clamp(value.Value, 0f, 100f);
    }

    private static float ResolveAfflictionProcChance(float? chance) =>
        Mathf.Clamp01(chance ?? DefaultAfflictionProcChance);

    private static float ResolvePlayerDebuffDuration(float? value, float fallback)
    {
        return Mathf.Max(0.1f, value ?? fallback);
    }

    private static float ClampDeathwardHealth(float? value)
    {
        return Mathf.Clamp(value ?? DeathwardDefaultPower, 0.01f, 1f);
    }

    private static ModifierMask RollConfiguredMask(Character character, ModifierChanceDefinition chances, ModifierMask excluded, int maximum)
    {
        ModifierMask first = ModifierMask.None;
        int successfulGroups = 0;
        int firstCount = 0;
        foreach (ModifierGroup group in ModifierGroupOrder)
        {
            ModifierMask pick = RollGroup(character, chances, group, excluded, first);
            if (pick == ModifierMask.None) continue;
            first |= pick;
            successfulGroups |= 1 << (int)group;
            firstCount++;
        }

        if (maximum <= ModifierGroupOrder.Length)
            return LimitRolledModifiers(first, maximum);

        ModifierMask extra = ModifierMask.None;
        foreach (ModifierGroup group in ModifierGroupOrder)
        {
            if ((successfulGroups & (1 << (int)group)) != 0)
                extra |= RollGroup(character, chances, group, excluded, first | extra);
        }

        return first | LimitRolledModifiers(extra, maximum - firstCount);
    }

    private static ModifierMask RollGroup(Character character, ModifierChanceDefinition chances, ModifierGroup group,
        ModifierMask excluded, ModifierMask selected)
    {
        // Only automatic picks conflict. A loadout exclusion alone must never suppress its counterpart.
        excluded |= selected;
        if (HasModifier(selected, ModifierMask.Disorienting)) excluded |= ModifierMask.Blinding;
        if (HasModifier(selected, ModifierMask.Blinding)) excluded |= ModifierMask.Disorienting;
        if (HasModifier(selected, ModifierMask.Homing)) excluded |= ModifierMask.Undodgeable;
        if (HasModifier(selected, ModifierMask.Undodgeable)) excluded |= ModifierMask.Homing;

        float total = 0f;
        foreach (ModifierSpec spec in ModifierSpecs)
        {
            if (spec.Group == group && (excluded & spec.Mask) == 0 && IsModifierApplicable(character, spec))
            {
                total += ClampChance(spec.GetChance(chances));
            }
        }

        if (total <= 0f)
        {
            return ModifierMask.None;
        }

        float roll = UnityEngine.Random.Range(0f, total > 100f ? total : 100f);
        ModifierMask lastCandidate = ModifierMask.None;
        foreach (ModifierSpec spec in ModifierSpecs)
        {
            if (spec.Group != group || (excluded & spec.Mask) != 0 || !IsModifierApplicable(character, spec))
            {
                continue;
            }

            float chance = ClampChance(spec.GetChance(chances));
            if (chance <= 0f)
            {
                continue;
            }

            lastCandidate = spec.Mask;
            if (roll < chance)
            {
                return spec.Mask;
            }

            roll -= chance;
        }

        // Float Random.Range includes its upper bound.
        return total >= 100f ? lastCandidate : ModifierMask.None;
    }

    private static ModifierMask LimitRolledModifiers(ModifierMask mask, int maximum)
    {
        if (maximum <= 0)
        {
            return ModifierMask.None;
        }

        // Drop only surplus successes, uniformly and without replacement.
        ulong remaining = (ulong)mask;
        int count = 0;
        for (ulong bits = remaining; bits != 0; bits &= bits - 1)
        {
            count++;
        }

        while (count > maximum)
        {
            int index = UnityEngine.Random.Range(0, count);
            ulong candidates = remaining;
            for (int skipped = 0; skipped < index; skipped++)
            {
                candidates &= candidates - 1;
            }

            ulong selected = candidates & (~candidates + 1);
            remaining &= ~selected;
            count--;
        }

        return (ModifierMask)remaining;
    }

    private static bool CanRollUnflinching(Character character)
    {
        if (!(character.m_staggerWhenBlocked || character.m_staggerDamageFactor > 0f)) return false;

        // Match Character.Awake's active model. Keep the original eligibility if Unity isn't ready.
        var animator = character.GetComponentInChildren<Animator>();
        if (!animator) return true;
        var controller = animator.runtimeAnimatorController;
        if (controller && controller is AnimatorOverrideController overrides)
            controller = overrides.runtimeAnimatorController;
        if (!controller) return true;
        if (StaggerByController.TryGetValue(controller, out var cached)) return cached.Value;

        // Eikthyr and its Aspect have the trigger and state, but no transition between them.
        bool disconnected = controller.name == "eikthyrnir_animator_new";
        if (!animator.isInitialized) return !disconnected;
        bool supported = !disconnected && Array.Exists(animator.parameters, static parameter =>
            parameter.type == AnimatorControllerParameterType.Trigger && parameter.name == "stagger");
        StaggerByController.Add(controller, new StrongBox<bool>(supported));
        return supported;
    }

    private static bool IsModifierApplicable(Character character, ModifierSpec spec)
    {
        return spec.Mask switch
        {
            ModifierMask.Chameleon => HasEligibleChameleonType(character),
            ModifierMask.Soulbound => CreatureSoulbound.CanBind(character),
            ModifierMask.Voidcaller => CreatureVoidcaller.CanCast(character),
            ModifierMask.Necromancer => CreatureNecromancerAI.IsAvailable && IsNecromancerCaster(character),
            ModifierMask.Blamer => !character.IsTamed() && character.GetBaseAI() is MonsterAI,
            _ => true
        };
    }

    internal static bool ApplyModifierChances(ModifierChanceDefinition chances, Dictionary<string, ModifierDefinition> modifiers)
    {
        bool has = false;
        foreach (ModifierSpec spec in ModifierSpecs)
        {
            if (!modifiers.TryGetValue(spec.Key, out ModifierDefinition definition) || !definition.Chance.HasValue)
            {
                continue;
            }

            spec.SetChance(chances, definition.Chance.Value);
            has = true;
        }

        return has;
    }

    internal static bool ApplyModifierPowers(ModifierPowerDefinition powers, Dictionary<string, ModifierDefinition> modifiers)
    {
        bool has = false;
        foreach (ModifierSpec spec in ModifierSpecs)
        {
            if (!modifiers.TryGetValue(spec.Key, out ModifierDefinition definition)) continue;
            if (definition.Power.HasValue)
            {
                spec.SetPower(powers, definition.Power.Value);
                has = true;
            }
            if (spec.ProcChanceKey is { } key && definition.ProcChance.HasValue)
            {
                powers.Set(key, ResolveAfflictionProcChance(definition.ProcChance));
                has = true;
            }
        }

        if (modifiers.TryGetValue("deathward", out ModifierDefinition deathward) && deathward.Cooldown.HasValue)
        {
            powers.DeathwardCooldown = Mathf.Max(0f, deathward.Cooldown.Value);
            has = true;
        }

        if (modifiers.TryGetValue("soulbound", out ModifierDefinition soul))
        {
            if (soul.MaxActivations.HasValue) powers.SoulboundLimit = soul.MaxActivations.Value;
            if (soul.Cooldown.HasValue) powers.SoulboundCooldown = soul.Cooldown.Value;
            has |= soul.MaxActivations.HasValue || soul.Cooldown.HasValue;
        }

        if (modifiers.TryGetValue("voidcaller", out ModifierDefinition gate))
        {
            if (gate.Duration.HasValue) powers.VoidcallerDelay = gate.Duration;
            if (gate.Radius.HasValue) powers.VoidcallerRadius = gate.Radius;
            if (gate.MaxRange.HasValue) powers.VoidcallerHeight = gate.MaxRange;
            has |= gate.Duration.HasValue || gate.Radius.HasValue || gate.MaxRange.HasValue;
        }

        if (modifiers.TryGetValue("necromancer", out ModifierDefinition necromancer) && necromancer.MaxActivations.HasValue)
        {
            powers.NecromancerMaxRaises = necromancer.MaxActivations.Value;
            has = true;
        }

        if (deathward?.MaxActivations.HasValue == true)
        {
            powers.DeathwardMaxActivations = ResolveDeathwardMaxActivations(deathward.MaxActivations);
            has = true;
        }

        if (modifiers.TryGetValue("regenerating", out ModifierDefinition regenerating) &&
            regenerating.RegeneratingHealthPerSecondCap.HasValue)
        {
            powers.RegeneratingHealthPerSecondCap =
                ResolveRegeneratingHealthPerSecondCap(regenerating.RegeneratingHealthPerSecondCap);
            has = true;
        }

        if (modifiers.TryGetValue("exposed", out ModifierDefinition exposed))
        {
            if (exposed.Duration.HasValue) { powers.ExposedDuration = ResolvePlayerDebuffDuration(exposed.Duration, ExposedDefaultDuration); has = true; }
        }

        if (modifiers.TryGetValue("weakened", out ModifierDefinition weakened))
        {
            if (weakened.Duration.HasValue) { powers.WeakenedDuration = ResolvePlayerDebuffDuration(weakened.Duration, WeakenedDefaultDuration); has = true; }
        }

        if (modifiers.TryGetValue("withered", out ModifierDefinition withered))
        {
            if (withered.Duration.HasValue) { powers.WitheredDuration = ResolvePlayerDebuffDuration(withered.Duration, WitheredDefaultDuration); has = true; }
        }

        if (modifiers.TryGetValue("crippling", out ModifierDefinition crippling))
        {
            if (crippling.SecondaryPower.HasValue) { powers.CripplingJump = Mathf.Clamp01(crippling.SecondaryPower.Value); has = true; }
            if (crippling.Duration.HasValue) { powers.CripplingDuration = ResolvePlayerDebuffDuration(crippling.Duration, CripplingDefaultDuration); has = true; }
        }

        if (modifiers.TryGetValue("disruptive", out ModifierDefinition disruptive))
        {
            if (disruptive.SecondaryPower.HasValue) { powers.DisruptiveEitr = ClampBonus(disruptive.SecondaryPower.Value); has = true; }
            if (disruptive.Duration.HasValue) { powers.DisruptiveDuration = ResolvePlayerDebuffDuration(disruptive.Duration, DisruptiveDefaultDuration); has = true; }
        }

        if (modifiers.TryGetValue("reflection", out ModifierDefinition reflection) && reflection.ProcChance.HasValue)
        {
            powers.ReflectionProcChance = Mathf.Clamp01(reflection.ProcChance.Value);
            has = true;
        }

        if (modifiers.TryGetValue("adrenalineDrain", out ModifierDefinition adrenalineDrain))
        {
            if (adrenalineDrain.SecondaryPower.HasValue) { powers.AdrenalineDrainGainReduction = Mathf.Clamp01(adrenalineDrain.SecondaryPower.Value); has = true; }
            if (adrenalineDrain.Duration.HasValue) { powers.AdrenalineDrainDuration = ResolvePlayerDebuffDuration(adrenalineDrain.Duration, AdrenalineDrainDefaultDuration); has = true; }
        }

        if (modifiers.TryGetValue("disorienting", out ModifierDefinition disorienting) && disorienting.Duration.HasValue)
        {
            powers.DisorientingDuration = ResolvePlayerDebuffDuration(disorienting.Duration, DisorientingDefaultDuration);
            has = true;
        }

        if (modifiers.TryGetValue("blinding", out ModifierDefinition blind))
        {
            if (blind.Duration.HasValue) powers.BlindingDuration = ResolvePlayerDebuffDuration(blind.Duration, BlindingDefaultDuration);
            has |= blind.Duration.HasValue;
        }

        if (modifiers.TryGetValue("corrosive", out ModifierDefinition corrosive))
        {
            if (corrosive.SecondaryPower.HasValue) { powers.CorrosionPerSecond = Mathf.Clamp01(corrosive.SecondaryPower.Value); has = true; }
            if (corrosive.Duration.HasValue) { powers.CorrosiveDuration = ResolvePlayerDebuffDuration(corrosive.Duration, CorrosiveDefaultDuration); has = true; }
        }

        if (modifiers.TryGetValue("reaping", out ModifierDefinition reaping))
        {
            if (reaping.ReapingHealMaxActivations.HasValue)
            {
                powers.ReapingHealMaxActivations = Math.Max(1, reaping.ReapingHealMaxActivations.Value);
                has = true;
            }

            if (reaping.ReapingMaxHealthPerKill.HasValue)
            {
                powers.ReapingMaxHealthPerKill = Mathf.Max(0f, reaping.ReapingMaxHealthPerKill.Value);
                has = true;
            }

            if (reaping.ReapingMaxHealthCap.HasValue)
            {
                powers.ReapingMaxHealthCap = Mathf.Max(0f, reaping.ReapingMaxHealthCap.Value);
                has = true;
            }

            if (reaping.ReapingDamagePerKill.HasValue)
            {
                powers.ReapingDamagePerKill = Mathf.Max(0f, reaping.ReapingDamagePerKill.Value);
                has = true;
            }

            if (reaping.ReapingDamageCap.HasValue)
            {
                powers.ReapingDamageCap = Mathf.Max(0f, reaping.ReapingDamageCap.Value);
                has = true;
            }

            if (reaping.ReapingScalePerKill.HasValue)
            {
                powers.ReapingScalePerKill = Mathf.Max(0f, reaping.ReapingScalePerKill.Value);
                has = true;
            }

            if (reaping.ReapingScaleCap.HasValue)
            {
                powers.ReapingScaleCap = Mathf.Max(0f, reaping.ReapingScaleCap.Value);
                has = true;
            }
        }

        if (modifiers.TryGetValue("blink", out ModifierDefinition blink) && blink.Cooldown.HasValue)
        {
            powers.BlinkCooldown = Mathf.Max(0f, blink.Cooldown.Value);
            has = true;
        }

        if (blink?.MaxRange.HasValue == true)
        {
            powers.BlinkMaxRange = Mathf.Max(0f, blink.MaxRange.Value);
            has = true;
        }

        if (modifiers.TryGetValue("juggernaut", out ModifierDefinition knockback) && knockback.Cooldown.HasValue)
        {
            powers.KnockbackCooldown = ResolveKnockbackCooldown(knockback.Cooldown);
            has = true;
        }

        if (modifiers.TryGetValue("blamer", out ModifierDefinition blamer))
        {
            if (blamer.MaxKarmaGain.HasValue)
            {
                powers.BlamerMaxKarmaGain = ResolveBlamerMaxKarmaGain(blamer.MaxKarmaGain);
                has = true;
            }

            if (blamer.FleeHealthRatio.HasValue)
            {
                powers.BlamerFleeHealthRatio = ResolveBlamerFleeHealthRatio(blamer.FleeHealthRatio);
                has = true;
            }
        }

        return has;
    }

    internal static RpcDamageScopeState BeginRpcDamageScope(Character target, HitData hit)
    {
        RpcDamageContext previous = CurrentRpcDamageContext;
        CurrentRpcDamageContext = new RpcDamageContext
        {
            Target = target,
            Hit = hit
        };
        try
        {
            return new RpcDamageScopeState(previous, BeginChameleonDamageOverride(target));
        }
        catch
        {
            CurrentRpcDamageContext = previous;
            throw;
        }
    }

    internal static void EndRpcDamageScope(RpcDamageScopeState state)
    {
        if (!state.Changed)
        {
            return;
        }

        try
        {
            EndChameleonDamageOverride(state.Chameleon);
        }
        finally
        {
            CurrentRpcDamageContext = state.Previous;
        }
    }

    internal static void CapturePostMitigationDelayedDamage(Character target, HitData hit)
    {
        if (target == null ||
            hit == null ||
            target is not Player ||
            !ReferenceEquals(CurrentRpcDamageContext.Target, target) ||
            !ReferenceEquals(CurrentRpcDamageContext.Hit, hit))
        {
            return;
        }

        // Vanilla moves these channels into status-effect pools and zeroes them before ApplyDamage.
        float poison = SanitizePositiveDamage(hit.m_damage.m_poison);
        float fire = SanitizePositiveDamage(hit.m_damage.m_fire);
        float spirit = SanitizePositiveDamage(hit.m_damage.m_spirit);
        CurrentRpcDamageContext.ResolvedDelayedDamage = SanitizePositiveDamage(poison + fire + spirit);
        CurrentRpcDamageContext.DelayedDamageCaptured = true;
    }

    internal static ChameleonDamageOverrideState BeginChameleonDamageOverride(Character target)
    {
        if (!CreatureLevelManager.IsLevelSystemEnabled() ||
            target == null ||
            target.IsPlayer() ||
            !CreatureLevelManager.AllowsModifierEffects(target) ||
            target.GetBaseAI() is not BaseAI baseAI ||
            !baseAI.IsAlerted() ||
            !TryGetZdo(target, out ZDO zdo) ||
            !HasModifier(zdo, ModifierMask.Chameleon))
        {
            return default;
        }

        ChameleonDamageType type = GetChameleonDamageType(zdo);
        if (type == ChameleonDamageType.None ||
            GetChameleonDamageModifier(target.m_damageModifiers, type) == HitData.DamageModifier.Immune)
        {
            return default;
        }

        HitData.DamageModifiers original = target.m_damageModifiers;
        HitData.DamageModifiers overridden = original;
        SetChameleonDamageModifier(ref overridden, type, HitData.DamageModifier.Immune);
        target.m_damageModifiers = overridden;
        return new ChameleonDamageOverrideState(target, original, type);
    }

    internal static void EndChameleonDamageOverride(ChameleonDamageOverrideState state)
    {
        if (!state.IsActive || state.Target == null)
        {
            return;
        }

        HitData.DamageModifiers current = state.Target.m_damageModifiers;
        SetChameleonDamageModifier(
            ref current,
            state.DamageType,
            GetChameleonDamageModifier(state.Original, state.DamageType));
        state.Target.m_damageModifiers = current;
    }

    internal static VortexProjectileImpactScopeState BeginVortexProjectileImpact(
        Projectile projectile,
        Collider? collider,
        bool water)
    {
        VortexProjectileImpactContext? previous = CurrentVortexProjectileImpact;
        CurrentVortexProjectileImpact = null;

        if (!CreatureLevelManager.IsLevelSystemEnabled() ||
            projectile == null ||
            collider == null ||
            water ||
            projectile.m_aoe > 0f)
        {
            return new VortexProjectileImpactScopeState(null, previous, changed: true);
        }

        GameObject hitObject = Projectile.FindHitObject(collider);
        Character? target = hitObject != null
            ? hitObject.GetComponent<Character>() ?? hitObject.GetComponentInParent<Character>()
            : null;
        if (target == null || target.IsPlayer())
        {
            return new VortexProjectileImpactScopeState(null, previous, changed: true);
        }

        VortexProjectileImpactContext context = new(projectile, target, projectile.m_hitEffects);
        CurrentVortexProjectileImpact = context;
        return new VortexProjectileImpactScopeState(context, previous, changed: true);
    }

    internal static void EndVortexProjectileImpact(ref VortexProjectileImpactScopeState state)
    {
        if (!state.Changed)
        {
            state = default;
            return;
        }

        VortexProjectileImpactContext? context = state.Current;
        VortexProjectileImpactContext? previous = state.Previous;
        state = default;

        if (context != null && context.HitEffectsSuppressed && context.Projectile != null)
        {
            context.Projectile.m_hitEffects = context.OriginalHitEffects;
        }

        if (ReferenceEquals(CurrentVortexProjectileImpact, context))
        {
            CurrentVortexProjectileImpact = previous;
        }
    }

    internal static VortexDirectProjectileDamageState PrepareVortexDirectProjectileDamage(
        Character target,
        HitData hit)
    {
        VortexProjectileImpactContext? context = CurrentVortexProjectileImpact;
        if (context == null ||
            context.DecisionWritten ||
            target == null ||
            hit == null ||
            !ReferenceEquals(context.Target, target) ||
            !IsProjectileHit(hit) ||
            !TryGetModifierPower(target, ModifierMask.Vortex, VortexPowerKey, VortexDefaultPower, out float chance))
        {
            return default;
        }

        if (!EnsureVortexHitTypeEncodingSupported())
        {
            return default;
        }

        bool procced = chance > 0f && UnityEngine.Random.Range(0f, 1f) < Mathf.Clamp01(chance);
        if (!TryEncodeVortexHitType(hit.m_hitType, procced, out HitData.HitType encodedHitType))
        {
            return default;
        }

        context.DecisionWritten = true;
        HitData.HitType originalHitType = hit.m_hitType;
        hit.m_hitType = encodedHitType;

        if (procced)
        {
            NeutralizeBlockedHit(hit);
            context.Projectile.m_hitEffects = SuppressedProjectileHitEffects;
            context.HitEffectsSuppressed = true;
        }

        return new VortexDirectProjectileDamageState(hit, originalHitType);
    }

    internal static void RestoreVortexDirectProjectileDamage(ref VortexDirectProjectileDamageState state)
    {
        if (!state.IsActive)
        {
            state = default;
            return;
        }

        HitData hit = state.Hit!;
        HitData.HitType originalHitType = state.OriginalHitType;
        state = default;
        hit.m_hitType = originalHitType;
    }

    internal static void CaptureVortexProjectileDecision(HitData hit)
    {
        if (hit == null)
        {
            return;
        }

        if (!EnsureVortexHitTypeEncodingSupported() ||
            !TryDecodeVortexHitType(hit.m_hitType, out HitData.HitType originalHitType, out bool procced))
        {
            return;
        }

        hit.m_hitType = originalHitType;
        PendingVortexProjectileDecisions[hit] = procced;
    }

    private static bool EnsureVortexHitTypeEncodingSupported()
    {
        if (VortexHitTypeEncodingState != 0)
        {
            return VortexHitTypeEncodingState > 0;
        }

        bool supported;
        try
        {
            supported = Enum.GetValues(typeof(HitData.HitType))
                .Cast<HitData.HitType>()
                .All(value =>
                {
                    int raw = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                    return raw >= 0 && raw <= VortexOriginalHitTypeMask;
                });
        }
        catch
        {
            supported = false;
        }

        VortexHitTypeEncodingState = supported ? 1 : -1;
        if (!supported)
        {
            CreatureManagerPlugin.Log.LogError(
                "Vortex projectile pre-resolution is disabled because HitData.HitType no longer fits in the reserved 6-bit transport range.");
        }

        return supported;
    }

    private static bool TryEncodeVortexHitType(
        HitData.HitType original,
        bool procced,
        out HitData.HitType encoded)
    {
        int raw = Convert.ToInt32(original, CultureInfo.InvariantCulture);
        if (raw < 0 || raw > VortexOriginalHitTypeMask)
        {
            encoded = original;
            return false;
        }

        encoded = (HitData.HitType)(raw |
                                    VortexPreResolvedFlag |
                                    (procced ? VortexProcFlag : 0));
        return true;
    }

    private static bool TryDecodeVortexHitType(
        HitData.HitType encoded,
        out HitData.HitType original,
        out bool procced)
    {
        int raw = Convert.ToInt32(encoded, CultureInfo.InvariantCulture);
        if ((raw & VortexPreResolvedFlag) == 0 ||
            (raw & ~(VortexPreResolvedFlag | VortexProcFlag | VortexOriginalHitTypeMask)) != 0)
        {
            original = encoded;
            procced = false;
            return false;
        }

        original = (HitData.HitType)(raw & VortexOriginalHitTypeMask);
        procced = (raw & VortexProcFlag) != 0;
        return true;
    }

    internal static bool ApplyDamageModifiers(Character target, HitData hit)
    {
        // Preserve encounter damage even when its source has level or modifier bonuses.
        // Returning true still runs the game's normal owner checks, resistances and death effects.
        if (!CreatureLevelManager.IsLevelSystemEnabled() || target == null || hit == null ||
            CreatureLevelManager.IsFrozenKingPhaseTwo(target))
        {
            return true;
        }

        ZNetView? targetView = target.m_nview;
        if (targetView != null && targetView.IsValid() && !targetView.IsOwner())
        {
            return true;
        }

        Character attacker = hit.GetAttacker();
        bool targetHasModifiers = HasAnyActiveModifier(target);
        if (targetHasModifiers && CreatureSoulbound.IsCombatHit(hit) && CreatureSoulbound.Absorb(target))
        {
            NeutralizeBlockedHit(hit);
            return false;
        }

        if (targetHasModifiers && TryApplyVortexProjectileIgnore(target, hit))
        {
            return false;
        }

        bool attackerHasModifiers = attacker != null && HasAnyActiveModifier(attacker);

        if (attacker != null && CreatureLevelManager.TryGetDamageMultiplier(attacker, out float damageMultiplier))
        {
            hit.m_damage.Modify(damageMultiplier);
        }

        if (attackerHasModifiers && TryGetReapingDamageBonus(attacker!, out float reapingDamageBonus))
        {
            hit.m_damage.Modify(1f + reapingDamageBonus);
        }

        if (attackerHasModifiers)
        {
            if (TryGetModifierPower(attacker!, ModifierMask.Overwhelming, OverwhelmingKey, OverwhelmingDefault, out float power))
                ScaleWoundedHit(hit, attacker!.GetHealthPercentage(), power);
            ApplyOutgoingModifierEffects(attacker!, target, hit);
            // Conversion and Spirit use the original hit, before the physical-only bonus.
            if (TryGetEnragedBonus(attacker!, out float bonus))
                ScaleCombatPhysical(ref hit.m_damage, 1f + bonus);
        }

        if (attacker is Player playerAttacker)
        {
            ApplyPlayerOutgoingDebuffs(playerAttacker, hit);
        }

        if (target is Player playerTarget)
        {
            ApplyPlayerIncomingDebuffs(playerTarget, hit);
        }

        if (targetHasModifiers)
        {
            if (TryGetArmoredReduction(target, out float reduction))
                ApplyArmored(ref hit.m_damage, reduction);
            if (TryGetModifierPower(target, ModifierMask.Defiant, DefiantKey, DefiantDefault, out float power))
                ScaleWoundedHit(hit, target.GetHealthPercentage(), -Mathf.Min(0.9f, power));
            if (TryGetModifierPower(target, ModifierMask.Adaptive, AdaptivePowerKey, AdaptiveDefaultPower, out float adaptive) &&
                TryGetZdo(target, out ZDO zdo))
                ApplyAdaptive(hit, zdo, adaptive, GetNetworkTimeSeconds());

            if (hit.GetTotalDamage() > 0.1f)
            {
                QueueReflectionDamage(target, attacker, hit);
            }

            ApplyIncomingControlImmunities(target, hit);
        }

        return true;
    }

    private static void ScaleWoundedHit(HitData hit, float fraction, float signedPower) =>
        hit.m_damage.Modify(1f + signedPower * MissingHealth(fraction));

    internal static float MissingHealth(float fraction) =>
        float.IsNaN(fraction) || float.IsInfinity(fraction) ? 0f : 1f - Mathf.Clamp01(fraction);

    private static void ApplyIncomingControlImmunities(Character target, HitData hit)
    {
        if (!TryGetZdo(target, out ZDO zdo))
        {
            return;
        }

        ModifierMask mask = GetStoredModifierMask(zdo);
        if (HasModifier(mask, ModifierMask.Unflinching))
        {
            if (hit.m_staggerMultiplier > 0f && ReferenceEquals(CurrentRpcDamageContext.Hit, hit))
                CurrentRpcDamageContext.StaggerSuppressed = true;
            hit.m_staggerMultiplier = 0f;
        }

        if (HasModifier(mask, ModifierMask.Knockback))
        {
            hit.m_pushForce = 0f;
        }
    }

    internal static void ShowSuppressedStagger(Character target, HitData hit)
    {
        ref var context = ref CurrentRpcDamageContext;
        if (context.StaggerSuppressed && ReferenceEquals(context.Target, target) && ReferenceEquals(context.Hit, hit) &&
            target.m_staggerDamageFactor > 0f && hit.m_staggerMultiplier == 0f &&
            hit.m_damage.GetTotalStaggerDamage() > 0f && TryGetZdo(target, out var zdo))
        {
            Vector3 center = target.GetCenterPoint();
            var point = (hit.m_point - center).sqrMagnitude <= 36f ? hit.m_point : center;
            CreatureCombatEffects.EmitOwned(CreatureModifierFx.Stage.Unflinching, zdo, point);
        }
    }

    internal static void ShowSuppressedParry(Character attacker, Humanoid blocker)
    {
        if (ReferenceEquals(CurrentRpcDamageContext.ParryImmuneAttacker, attacker) &&
            ReferenceEquals(CurrentRpcDamageContext.Target, blocker) && !attacker.m_staggerWhenBlocked)
            CreatureCombatEffects.EmitParry(blocker, attacker);
    }

    private static void QueueReflectionDamage(Character target, Character? attacker, HitData hit)
    {
        if (attacker == null ||
            IsProjectileHit(hit) ||
            !IsHostileAttacker(target, attacker) ||
            !TryGetProcModifierState(target, ModifierMask.Reflection, ReflectionChanceKey, out ZDO zdo, out float procChance) ||
            procChance <= 0f)
        {
            return;
        }

        float power = ClampBonus(zdo.GetFloat(ReflectionPowerKey, ReflectionDefaultPower));
        if (power <= 0f)
        {
            return;
        }

        PendingReflectionDamage[hit] = new ReflectionDamageContext(attacker, target, power);
    }

    private static bool IsHostileAttacker(Character target, Character attacker)
    {
        if (target == null || attacker == null || target == attacker)
        {
            return false;
        }

        try
        {
            return BaseAI.IsEnemy(target, attacker) || BaseAI.IsEnemy(attacker, target);
        }
        catch
        {
            return attacker.IsPlayer();
        }
    }

    private static bool TryApplyVortexProjectileIgnore(Character target, HitData hit)
    {
        if (!IsProjectileHit(hit))
        {
            return false;
        }

        bool hasPreResolvedDecision = PendingVortexProjectileDecisions.TryGetValue(hit, out bool preResolvedProc);
        if (hasPreResolvedDecision)
        {
            PendingVortexProjectileDecisions.Remove(hit);
        }

        if (!TryGetModifierPower(target, ModifierMask.Vortex, VortexPowerKey, VortexDefaultPower, out float chance))
        {
            return false;
        }

        bool procced = hasPreResolvedDecision
            ? preResolvedProc
            : chance > 0f && UnityEngine.Random.Range(0f, 1f) < Mathf.Clamp01(chance);
        if (!procced)
        {
            return false;
        }

        try { PlayVortexHitEffects(target, hit.m_point); }
        catch (Exception e) { CreatureManagerPlugin.Log.LogWarning($"Vortex effects skipped: {e.Message}"); }
        NeutralizeBlockedHit(hit);
        return true;
    }

    private static void NeutralizeBlockedHit(HitData hit)
    {
        hit.m_damage.Modify(0f);
        hit.m_pushForce = 0f;
        hit.m_staggerMultiplier = 0f;
        hit.m_statusEffectHash = 0;
        hit.m_backstabBonus = 1f;
        hit.m_blockable = false;
        hit.m_healthReturn = 0f;
        hit.m_attacker = ZDOID.None;
    }

    private static void PlayVortexHitEffects(Character target, Vector3 hitPoint)
    {
        Vector3 position = hitPoint.sqrMagnitude > 0.001f ? hitPoint : target.GetCenterPoint();
        ZDOID targetId = target.GetZDOID();

        if (ZNet.instance != null && ZRoutedRpc.instance != null)
        {
            if (ZNet.instance.IsServer())
            {
                BroadcastVortexHitEffects(position, targetId);
                return;
            }

            ZNetView? targetView = target.m_nview;
            if (targetView != null && targetView.IsValid() && targetView.IsOwner())
            {
                try
                {
                    ZPackage package = new();
                    package.Write(targetId);
                    package.Write(position);
                    // Dedicated servers may know the ZDO without instantiating its ZNetView.
                    ZRoutedRpc.instance.InvokeRoutedRPC(
                        ZRoutedRpc.instance.GetServerPeerID(),
                        VortexHitEffectRequestRpc,
                        package);
                    return;
                }
                catch (Exception ex)
                {
                    CreatureManagerPlugin.Log.LogWarning($"Failed to request Vortex hit effects: {ex.Message}");
                }
            }
        }

        CreatureCombatEffects.Show(CreatureModifierFx.Stage.Vortex, targetId, position);
    }

    private static void RPC_VortexHitEffectRequest(long sender, ZPackage package)
    {
        if (ZNet.instance == null ||
            !ZNet.instance.IsServer() ||
            ZRoutedRpc.instance == null || ZDOMan.instance == null)
        {
            return;
        }

        ZDOID targetId;
        Vector3 position;
        try
        {
            targetId = package.ReadZDOID();
            position = package.ReadVector3();
        }
        catch
        {
            return;
        }

        if (targetId == ZDOID.None || !IsFinite(position) || !IsModifierPeerAvailable(sender)) return;
        ZDO zdo = ZDOMan.instance.GetZDO(targetId);
        if (zdo == null || zdo.GetOwner() != sender || !HasModifier(zdo, ModifierMask.Vortex)) return;

        Vector3 targetPosition;
        if (TryFindCharacter(targetId, out Character target))
        {
            if (target.IsDead() ||
                !TryGetModifierPower(target, ModifierMask.Vortex, VortexPowerKey, VortexDefaultPower, out _)) return;
            targetPosition = target.GetCenterPoint();
        }
        else
        {
            // Preserve live instance policies above (including runtime boss flags).
            // Use synchronized state only when the server has not loaded the creature.
            Character? prefab = GetCharacterPrefab(zdo);
            if (prefab == null || prefab.IsPlayer() ||
                !CreatureLevelManager.AllowsModifierEffects(zdo, prefab.IsBoss(), zdo.GetBool(KarmaEnforcerKey, false)) ||
                !IsPositiveFinite(Mathf.Clamp01(zdo.GetFloat(VortexPowerKey, VortexDefaultPower)))) return;

            float health = zdo.GetFloat(ZDOVars.s_health, zdo.GetFloat(ZDOVars.s_maxHealth, prefab.m_health));
            if (!IsPositiveFinite(health) || zdo.GetBool(ZDOVars.s_dead, false)) return;
            targetPosition = zdo.GetPosition();
        }

        Vector3 offset = position - targetPosition;
        if (!IsFinite(targetPosition) ||
            offset.sqrMagnitude > VortexEffectRequestValidationRange * VortexEffectRequestValidationRange)
        {
            return;
        }

        double now = GetNetworkTimeSecondsDouble();
        if (ServerVortexPeerNextAllowedTimes.TryGetValue(sender, out double peerNextAllowedTime) &&
            now < peerNextAllowedTime)
        {
            return;
        }

        if (ServerVortexEffectNextAllowedTimes.TryGetValue(targetId, out double nextAllowedTime) &&
            now < nextAllowedTime)
        {
            return;
        }

        ServerVortexPeerNextAllowedTimes[sender] = now + VortexEffectServerMinimumRequestInterval;
        ServerVortexEffectNextAllowedTimes[targetId] = now + VortexEffectServerMinimumRequestInterval;
        BroadcastVortexHitEffects(position, targetId);
    }

    private static void BroadcastVortexHitEffects(Vector3 position, ZDOID targetId)
    {
        if (ZRoutedRpc.instance == null)
        {
            return;
        }

        ZPackage package = new();
        package.Write(position);
        package.Write(targetId);
        ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, VortexHitEffectRpc, package);
    }

    private static void RPC_VortexHitEffect(long sender, ZPackage package)
    {
        if (!IsTrustedServerRpc(sender))
        {
            return;
        }

        try
        {
            Vector3 position = package.ReadVector3();
            ZDOID targetId = package.ReadZDOID();
            CreatureCombatEffects.Show(CreatureModifierFx.Stage.Vortex, targetId, position);
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Failed to play Vortex hit effects: {ex.Message}");
        }
    }

    private static void RPC_ReflectionEffect(long sender, ZPackage package)
    {
        if (!IsTrustedServerRpc(sender))
        {
            return;
        }

        try
        {
            Vector3 position = package.ReadVector3();
            Vector3 direction = package.ReadVector3();
            ZDOID source = package.GetPos() == package.Size() ? ZDOID.None : package.ReadZDOID();
            CreatureCombatEffects.Show(CreatureModifierFx.Stage.Reflection, source, position, direction);
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Failed to play Reflection effects: {ex.Message}");
        }
    }

    private static void RPC_DeathwardEffect(long sender, ZPackage package)
    {
        if (!IsTrustedServerRpc(sender))
        {
            return;
        }

        try
        {
            Vector3 position = package.ReadVector3();
            ZDOID source = package.GetPos() == package.Size() ? ZDOID.None : package.ReadZDOID();
            CreatureCombatEffects.Show(CreatureModifierFx.Stage.Deathward, source, position);
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Failed to play Deathward trigger effects: {ex.Message}");
        }
    }

    private static void RPC_ReapingFeedback(long sender, ZPackage package)
    {
        if (!IsTrustedServerRpc(sender))
        {
            return;
        }

        try
        {
            Vector3 position = package.ReadVector3();
            ZDOID characterId = package.ReadZDOID();
            bool scaleChanged = package.ReadBool();
            Vector3 scale = package.ReadVector3();
            ApplyReapingFeedbackLocal(position, characterId, scaleChanged, scale);
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Failed to apply Reaping feedback: {ex.Message}");
        }
    }

    private static void PlayDeathwardTriggerEffects(ZDO source, Vector3 position)
    {
        // A failed cosmetic send must never roll back a committed Deathward save.
        try
        {
            if (ZNet.instance != null && ZNet.instance.IsServer() && ZRoutedRpc.instance != null)
            {
                ZPackage package = new();
                package.Write(position);
                package.Write(source.m_uid);
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, DeathwardEffectRpc, package);
                return;
            }
            CreatureCombatEffects.EmitOwned(CreatureModifierFx.Stage.Deathward, source, position);
        }
        catch (Exception e) { CreatureManagerPlugin.Log.LogWarning($"Cannot send Deathward feedback: {e.Message}"); }
    }

    private static void BroadcastReapingFeedback(Character character, bool scaleChanged)
    {
        Vector3 position = character.GetCenterPoint();
        ZDOID characterId = character.GetZDOID();
        Vector3 scale = character.transform.localScale;
        if (ZNet.instance != null && ZNet.instance.IsServer() && ZRoutedRpc.instance != null)
        {
            ZPackage package = new();
            package.Write(position);
            package.Write(characterId);
            package.Write(scaleChanged);
            package.Write(scale);
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, ReapingFeedbackRpc, package);
            return;
        }

        ApplyReapingFeedbackLocal(position, characterId, scaleChanged, scale, CreatureLevelManager.GetValidView(character)?.GetZDO());
    }

    private static bool IsTrustedServerRpc(long sender)
    {
        return ZRoutedRpc.instance != null &&
               sender == ZRoutedRpc.instance.GetServerPeerID();
    }


    private static void PlayReflectionEffects(ZDO source, ZDO target, Vector3 contact)
    {
        Vector3 position = TryFindCharacter(source.m_uid, out Character sourceCharacter)
            ? sourceCharacter.GetCenterPoint() : source.GetPosition() + Vector3.up;
        Vector3 targetPosition = TryFindCharacter(target.m_uid, out Character targetCharacter)
            ? targetCharacter.GetCenterPoint() : target.GetPosition() + Vector3.up;
        // Bound owner-supplied visuals even when the server has neither character loaded.
        // Missing or stale contacts fall back to the attacker's side of the body on each client.
        if (IsFinite(contact) && contact != Vector3.zero &&
            (contact - position).sqrMagnitude <= 16f * 16f &&
            (contact - targetPosition).sqrMagnitude is > .001f and <= 12f * 12f)
        {
            position = contact;
        }
        Vector3 direction = targetPosition - position;
        if (direction.sqrMagnitude <= 0.001f)
        {
            direction = Vector3.forward;
        }

        if (ZNet.instance != null && ZNet.instance.IsServer() && ZRoutedRpc.instance != null)
        {
            ZPackage package = new();
            package.Write(position);
            package.Write(direction);
            package.Write(source.m_uid);
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, ReflectionEffectRpc, package);
            return;
        }

        CreatureCombatEffects.Show(CreatureModifierFx.Stage.Reflection, source.m_uid, position, direction);
    }


    private static void ApplyReapingFeedbackLocal(
        Vector3 position,
        ZDOID characterId,
        bool scaleChanged,
        Vector3 scale,
        ZDO? ownerSource = null)
    {
        if (scaleChanged && ZNetScene.instance != null)
        {
            GameObject instance = ZNetScene.instance.FindInstance(characterId);
            if (instance != null && scale != Vector3.zero)
            {
                instance.transform.localScale = scale;
                ScheduleReapingPhysicsSync();
            }
        }

        if (ownerSource != null) CreatureCombatEffects.EmitOwned(CreatureModifierFx.Stage.Reaping, ownerSource, position);
        else CreatureCombatEffects.Show(CreatureModifierFx.Stage.Reaping, characterId, position);
    }

    private static void ScheduleReapingPhysicsSync()
    {
        if (PendingReapingPhysicsSync != null)
        {
            return;
        }

        ZNetScene? host = ZNetScene.instance;
        if (host == null)
        {
            Physics.SyncTransforms();
            return;
        }

        ReapingPhysicsSyncHost = host;
        PendingReapingPhysicsSync = host.StartCoroutine(FlushReapingPhysicsTransformsNextFrame());
        if (PendingReapingPhysicsSync == null)
        {
            ReapingPhysicsSyncHost = null;
            Physics.SyncTransforms();
        }
    }

    private static IEnumerator FlushReapingPhysicsTransformsNextFrame()
    {
        yield return null;
        PendingReapingPhysicsSync = null;
        ReapingPhysicsSyncHost = null;
        Physics.SyncTransforms();
    }

    private static void CancelPendingReapingPhysicsSync()
    {
        Coroutine? pending = PendingReapingPhysicsSync;
        ZNetScene? host = ReapingPhysicsSyncHost;
        PendingReapingPhysicsSync = null;
        ReapingPhysicsSyncHost = null;
        if (pending != null && host != null)
        {
            host.StopCoroutine(pending);
        }
    }


    private static void ScaleCombatPhysical(ref HitData.DamageTypes damage, float multiplier)
    {
        damage.m_blunt *= multiplier;
        damage.m_slash *= multiplier;
        damage.m_pierce *= multiplier;
    }

    private static void ApplyArmored(ref HitData.DamageTypes damage, float reduction)
    {
        float multiplier = 1f - reduction;
        ScaleCombatPhysical(ref damage, multiplier);
        damage.m_chop *= multiplier;
        damage.m_pickaxe *= multiplier;
    }

    private static AdaptiveDamageType StrongestElement(in HitData.DamageTypes damage)
    {
        AdaptiveDamageType type = AdaptiveDamageType.None;
        float largest = 0f;
        Consider(damage.m_fire, AdaptiveDamageType.Fire);
        Consider(damage.m_frost, AdaptiveDamageType.Frost);
        Consider(damage.m_lightning, AdaptiveDamageType.Lightning);
        Consider(damage.m_poison, AdaptiveDamageType.Poison);
        Consider(damage.m_spirit, AdaptiveDamageType.Spirit);
        return type;

        void Consider(float amount, AdaptiveDamageType element)
        {
            if (amount > largest)
            {
                largest = amount;
                type = element;
            }
        }
    }

    internal static AdaptiveDamageType GetAdaptiveMemory(ZDO zdo, out float fraction)
    {
        float remaining = zdo.GetFloat(AdaptiveUntilKey) - GetNetworkTimeSeconds();
        AdaptiveDamageType element = RememberedElement(zdo, remaining);
        fraction = element == AdaptiveDamageType.None ? 0f : Mathf.Clamp01(remaining / AdaptiveDuration);
        return element;
    }

    private static AdaptiveDamageType RememberedElement(ZDO zdo, float remaining)
    {
        // Physical IDs still have meaning to Chameleon's visuals, but old memories cannot block a new element.
        if (remaining <= 0f) return AdaptiveDamageType.None;
        var type = (AdaptiveDamageType)zdo.GetInt(AdaptiveTypeKey);
        return type is >= AdaptiveDamageType.Fire and <= AdaptiveDamageType.Spirit ? type : AdaptiveDamageType.None;
    }

    private static void ApplyAdaptive(HitData hit, ZDO zdo, float power, float now)
    {
        AdaptiveDamageType memory = RememberedElement(zdo, zdo.GetFloat(AdaptiveUntilKey) - now);
        if (memory == AdaptiveDamageType.None)
        {
            AdaptiveDamageType element = StrongestElement(in hit.m_damage);
            if (element == AdaptiveDamageType.None || hit.GetTotalDamage() <= 0.1f) return;
            zdo.Set(AdaptiveTypeKey, (int)element);
            zdo.Set(AdaptiveUntilKey, now + AdaptiveDuration);
            return;
        }

        // Match the remembered component even when a different element now dominates.
        float multiplier = 1f - power;
        switch (memory)
        {
            case AdaptiveDamageType.Fire: hit.m_damage.m_fire *= multiplier; break;
            case AdaptiveDamageType.Frost: hit.m_damage.m_frost *= multiplier; break;
            case AdaptiveDamageType.Lightning: hit.m_damage.m_lightning *= multiplier; break;
            case AdaptiveDamageType.Poison: hit.m_damage.m_poison *= multiplier; break;
            case AdaptiveDamageType.Spirit: hit.m_damage.m_spirit *= multiplier; break;
        }
    }

    internal static bool IsBlamerFleeing(ZDO zdo) => zdo.GetBool(BlamerActiveKey, false) && HasBlamerKarmaRemaining(zdo);

    private static bool IsProjectileHit(HitData hit)
    {
        return HitRangedField?.GetValue(hit) is bool ranged && ranged;
    }

    private static void RPC_ReflectionDamageRequest(
        long sender,
        ZPackage package)
    {
        if (ZNet.instance == null ||
            !ZNet.instance.IsServer() ||
            ZDOMan.instance == null ||
            ZRoutedRpc.instance == null)
        {
            return;
        }

        ZDOID sourceId;
        ZDOID targetId;
        long requestId;
        float amount;
        Vector3 contact = default;
        try
        {
            sourceId = package.ReadZDOID();
            requestId = package.ReadLong();
            targetId = package.ReadZDOID();
            amount = package.ReadSingle();
            // Optional visual hint from the hit owner. It never authorizes damage.
            if (package.Size() - package.GetPos() == 3 * sizeof(float)) contact = package.ReadVector3();
        }
        catch
        {
            return;
        }

        if (requestId <= 0 || !IsPositiveFinite(amount) ||
            !TryValidateReflectionRequest(sender, sourceId, targetId, amount,
                out ZDO sourceZdo, out _, out _, out float reflectionPower, out _))
        {
            return;
        }

        ServerReflectionRequestState requestState = GetServerReflectionState(sourceZdo);
        ObserveServerReflectionHealth(sourceZdo, requestState, GetNetworkTimeSeconds());

        if (requestId <= requestState.LastRequestId ||
            ServerPendingReflectionRequests.Count >= MaximumPendingReflectionRequests ||
            (ServerPendingReflectionRequestCounts.TryGetValue(sender, out int senderPending) &&
             senderPending >= MaximumPendingReflectionRequestsPerPeer))
        {
            return;
        }

        requestState.LastRequestId = requestId;
        ReflectionPendingRequestKey pendingRequest = new(sourceId, targetId, requestId);
        ServerPendingReflectionRequests.Add(pendingRequest, sender);
        ServerPendingReflectionRequestCounts[sender] = senderPending + 1;
        ZDOMan authority = ZDOMan.instance;
        uint epoch = ReflectionRequestEpoch;
        try
        {
            ZNet.instance.StartCoroutine(
                AuthorizeReflectionAfterHealthSync(
                    sender,
                    sourceId,
                    targetId,
                    amount,
                    reflectionPower,
                    requestState,
                    pendingRequest,
                    authority,
                    epoch,
                    contact));
        }
        catch
        {
            ReleasePendingReflectionRequest(pendingRequest);
            throw;
        }
    }

    private static IEnumerator AuthorizeReflectionAfterHealthSync(
        long sender,
        ZDOID sourceId,
        ZDOID targetId,
        float amount,
        float reflectionPower,
        ServerReflectionRequestState requestState,
        ReflectionPendingRequestKey pendingRequest,
        ZDOMan authority,
        uint epoch,
        Vector3 contact)
    {
        float deadline = Time.realtimeSinceStartup + ReflectionHealthSyncTimeout;
        try
        {
            while (Time.realtimeSinceStartup <= deadline)
            {
                if (!ReferenceEquals(ZDOMan.instance, authority) ||
                    epoch != ReflectionRequestEpoch ||
                    !ServerReflectionRequestStates.TryGetValue(sourceId, out ServerReflectionRequestState currentState) ||
                    !ReferenceEquals(currentState, requestState) ||
                    requestState.RequestOwner != sender ||
                    !ServerPendingReflectionRequests.TryGetValue(pendingRequest, out long pendingSender) ||
                    pendingSender != sender)
                {
                    yield break;
                }

                if (!TryValidateReflectionRequest(sender, sourceId, targetId, amount,
                        out ZDO sourceZdo, out ZDO targetZdo, out Character sourcePrefab, out float currentPower, out float procChance) ||
                    currentPower != reflectionPower)
                {
                    yield break;
                }

                float now = GetNetworkTimeSeconds();
                ObserveServerReflectionHealth(sourceZdo, requestState, now);
                float actualDamage = amount / reflectionPower;
                if (TryConsumeServerReflectionDamage(requestState, actualDamage, now))
                {
                    ReflectionRequestKey request = new(sourceId, targetId);
                    double preciseNow = GetNetworkTimeSecondsDouble();
                    bool throttled = ServerReflectionNextAllowedTimes.TryGetValue(request, out double nextAllowedTime) &&
                                     preciseNow < nextAllowedTime;
                    ServerReflectionNextAllowedTimes[request] =
                        preciseNow + ReflectionServerMinimumRequestInterval;
                    if (throttled || UnityEngine.Random.Range(0f, 100f) >= procChance)
                    {
                        yield break;
                    }

                    int cap = CreatureLevelManager.GetReflectionDamageCap(sourceZdo, sourcePrefab);
                    try { PlayReflectionEffects(sourceZdo, targetZdo, contact); }
                    catch (Exception e) { CreatureManagerPlugin.Log.LogWarning($"Reflection effects skipped: {e.Message}"); }
                    // Consume the full observed health loss above before limiting the outgoing damage.
                    // Capping the request first would leave part of that loss available for another request.
                    ZRoutedRpc.instance.InvokeRoutedRPC(targetZdo.GetOwner(), targetId,
                        ReflectionDamageRpc, sourceId, LimitReflectionDamage(amount, cap));
                    yield break;
                }

                yield return null;
            }
        }
        finally
        {
            ReleasePendingReflectionRequest(pendingRequest, sender);
        }
    }

    private static bool TryValidateReflectionRequest(long sender, ZDOID sourceId, ZDOID targetId, float amount,
        out ZDO sourceZdo, out ZDO targetZdo, out Character sourcePrefab, out float power, out float chance)
    {
        sourceZdo = null!;
        targetZdo = null!;
        sourcePrefab = null!;
        power = chance = 0f;
        if (ZDOMan.instance == null || sourceId == ZDOID.None || targetId == ZDOID.None ||
            sourceId == targetId || sender == 0 || !IsPositiveFinite(amount)) return false;
        sourceZdo = ZDOMan.instance.GetZDO(sourceId);
        targetZdo = ZDOMan.instance.GetZDO(targetId);
        if (sourceZdo == null || targetZdo == null || sourceZdo.GetOwner() != sender ||
            !IsModifierPeerAvailable(sender) || !IsModifierPeerAvailable(targetZdo.GetOwner()) ||
            !HasModifier(sourceZdo, ModifierMask.Reflection)) return false;

        sourcePrefab = GetCharacterPrefab(sourceZdo)!;
        Character? targetPrefab = GetCharacterPrefab(targetZdo);
        if (sourcePrefab == null || sourcePrefab.IsPlayer() || targetPrefab == null ||
            !CreatureLevelManager.AllowsModifierEffects(sourceZdo, sourcePrefab.IsBoss(),
                sourceZdo.GetBool(KarmaEnforcerKey, false))) return false;

        float maxHealth = sourceZdo.GetFloat(ZDOVars.s_maxHealth, sourcePrefab.m_health);
        float targetHealth = targetZdo.GetFloat(ZDOVars.s_health,
            targetZdo.GetFloat(ZDOVars.s_maxHealth, targetPrefab.m_health));
        power = ClampBonus(sourceZdo.GetFloat(ReflectionPowerKey, ReflectionDefaultPower));
        chance = ClampChance(sourceZdo.GetFloat(ReflectionChanceKey, 0f));
        if (!IsPositiveFinite(maxHealth) || !IsPositiveFinite(power) || !IsPositiveFinite(chance) ||
            amount > maxHealth * power + ReflectionDamageAuthorizationTolerance ||
            !IsPositiveFinite(targetHealth) || targetZdo.GetBool(ZDOVars.s_dead, false)) return false;

        Vector3 sourcePosition = sourceZdo.GetPosition(), targetPosition = targetZdo.GetPosition();
        if (!IsFinite(sourcePosition) || !IsFinite(targetPosition) ||
            Vector3.Distance(sourcePosition, targetPosition) > ModifierRequestValidationRange) return false;

        bool sourceLoaded = TryFindCharacter(sourceId, out Character source);
        bool targetLoaded = TryFindCharacter(targetId, out Character target);
        if (targetLoaded && target.IsDead()) return false;
        if (sourceLoaded && !IsServerObservedReflectionMelee(source, targetId)) return false;
        return sourceLoaded && targetLoaded
            ? IsHostileAttacker(source, target)
            : CreatureFactionManager.IsHostileFromSynchronizedState(sourceZdo, sourcePrefab, targetZdo, targetPrefab);
    }

    private static bool IsModifierPeerAvailable(long owner)
    {
        if (owner == 0 || ZRoutedRpc.instance == null || ZNet.instance == null) return false;
        if (owner == ZRoutedRpc.instance.GetServerPeerID()) return true;
        foreach (ZNetPeer peer in ZNet.instance.GetConnectedPeers())
        {
            if (peer != null && peer.IsReady() && peer.m_uid == owner) return true;
        }
        return false;
    }

    internal static Character? GetCharacterPrefab(ZDO zdo)
    {
        GameObject? prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
        return prefab != null ? prefab.GetComponent<Character>() : null;
    }

    private static bool IsPositiveFinite(float value) => value > 0f && !float.IsInfinity(value);

    private static bool IsServerObservedReflectionMelee(Character source, ZDOID targetId)
    {
        ZNetView? nview = source.m_nview;
        if (nview == null || !nview.IsValid() || !nview.IsOwner())
        {
            // Remote ZDO owners execute Character.RPC_Damage. The server can still authorize
            // their one-shot request from the synchronized health loss below, but it has no
            // authoritative HitData instance with which to strengthen this target check.
            return true;
        }

        HitData? lastHit = source.m_lastHit;
        return lastHit != null &&
               !IsProjectileHit(lastHit) &&
               lastHit.m_attacker != ZDOID.None &&
               lastHit.m_attacker == targetId;
    }

    private static bool TryConsumeServerReflectionDamage(
        ServerReflectionRequestState requestState,
        float actualDamage,
        float now)
    {
        if (actualDamage <= 0f ||
            float.IsNaN(actualDamage) ||
            float.IsInfinity(actualDamage) ||
            requestState.UnclaimedDamageUntil < now ||
            requestState.UnclaimedDamage <= 0f ||
            requestState.UnclaimedDamage + ReflectionDamageAuthorizationTolerance < actualDamage)
        {
            return false;
        }

        requestState.UnclaimedDamage = Mathf.Max(0f, requestState.UnclaimedDamage - actualDamage);
        if (requestState.UnclaimedDamage <= ReflectionDamageAuthorizationTolerance)
        {
            requestState.UnclaimedDamage = 0f;
            requestState.UnclaimedDamageUntil = 0f;
        }

        return true;
    }

    private static void InitializeServerReflectionObservation(Character source)
    {
        if (source != null && TryGetZdo(source, out ZDO zdo))
        {
            InitializeServerReflectionObservation(source, zdo);
        }
    }

    private static void InitializeServerReflectionObservation(Character source, ZDO zdo)
    {
        if (ZNet.instance == null || !ZNet.instance.IsServer() || source == null || source.IsPlayer() || zdo == null)
        {
            return;
        }

        ZDOID sourceId = source.GetZDOID();
        if (sourceId == ZDOID.None)
        {
            return;
        }

        if (!HasModifier(zdo, ModifierMask.Reflection))
        {
            RemoveServerReflectionState(sourceId);
            return;
        }

        ObserveServerReflectionHealth(zdo, GetServerReflectionState(zdo), GetNetworkTimeSeconds());
    }

    private static ServerReflectionRequestState GetServerReflectionState(ZDO zdo)
    {
        if (!ServerReflectionRequestStates.TryGetValue(zdo.m_uid, out ServerReflectionRequestState state))
        {
            state = new ServerReflectionRequestState();
            ServerReflectionRequestStates[zdo.m_uid] = state;
        }
        return state;
    }

    // Deserialize runs after owner revision handling, but before/after the new health is applied.
    // Observe only reflecting ZDOs; never scan all world ZDOs or trust client-supplied prior HP.
    internal static void ObserveSynchronizedReflectionHealth(ZDO zdo, bool beforeDeserialize)
    {
        if (ZNet.instance == null || !ZNet.instance.IsServer() || zdo == null || zdo.m_uid == ZDOID.None)
            return;
        if (!HasModifier(zdo, ModifierMask.Reflection))
        {
            if (!beforeDeserialize && ServerReflectionRequestStates.ContainsKey(zdo.m_uid))
                RemoveServerReflectionState(zdo.m_uid);
            return;
        }
        ObserveServerReflectionHealth(zdo, GetServerReflectionState(zdo), GetNetworkTimeSeconds(), beforeDeserialize);
    }

    private static void ObserveServerReflectionHealth(
        ZDO sourceZdo,
        ServerReflectionRequestState requestState,
        float now,
        bool beforeDeserialize = false)
    {
        long owner = sourceZdo.GetOwner();
        if (!requestState.RequestOwnerInitialized || requestState.RequestOwner != owner)
        {
            bool changed = requestState.RequestOwnerInitialized;
            ReleasePendingReflectionRequestsForSource(sourceZdo.m_uid);
            requestState.RequestOwnerInitialized = true;
            requestState.RequestOwner = owner;
            requestState.LastRequestId = 0;
            requestState.LastObservedHealth = float.NaN;
            requestState.UnclaimedDamage = 0f;
            requestState.UnclaimedDamageUntil = 0f;
            // The old HP still belongs to the previous owner at this point.
            if (changed && beforeDeserialize) return;
        }
        if (requestState.UnclaimedDamageUntil < now)
        {
            requestState.UnclaimedDamage = 0f;
            requestState.UnclaimedDamageUntil = 0f;
        }

        // Vanilla omits s_health for full-health creatures. An explicitly invalid HP
        // value must still be rejected rather than mistaken for a missing value.
        float maxHealth = sourceZdo.GetFloat(ZDOVars.s_maxHealth, float.NaN);
        if (float.IsNaN(maxHealth)) maxHealth = GetCharacterPrefab(sourceZdo)?.m_health ?? float.NaN;
        float health = sourceZdo.GetFloat(ZDOVars.s_health, maxHealth);
        if (float.IsNaN(health) || float.IsInfinity(health) || health < 0f)
        {
            return;
        }

        float previousHealth = requestState.LastObservedHealth;
        if (!float.IsNaN(previousHealth) &&
            !float.IsInfinity(previousHealth) &&
            health + ReflectionDamageAuthorizationTolerance < previousHealth)
        {
            requestState.UnclaimedDamage += previousHealth - health;
            requestState.UnclaimedDamageUntil = now + ReflectionDamageAuthorizationLifetime;
        }

        requestState.LastObservedHealth = health;
    }

    private static void RemoveServerReflectionState(ZDOID characterId)
    {
        ServerReflectionRequestStates.Remove(characterId);
        foreach (ReflectionPendingRequestKey request in ServerPendingReflectionRequests.Keys
                     .Where(request => request.Source.Equals(characterId) || request.Target.Equals(characterId))
                     .ToArray())
        {
            ReleasePendingReflectionRequest(request);
        }

        foreach (ReflectionRequestKey request in ServerReflectionNextAllowedTimes.Keys
                     .Where(request => request.Source.Equals(characterId) || request.Target.Equals(characterId))
                     .ToArray())
        {
            ServerReflectionNextAllowedTimes.Remove(request);
        }
    }

    private static void ReleasePendingReflectionRequestsForSource(ZDOID sourceId)
    {
        foreach (ReflectionPendingRequestKey request in ServerPendingReflectionRequests.Keys
                     .Where(request => request.Source.Equals(sourceId))
                     .ToArray())
        {
            ReleasePendingReflectionRequest(request);
        }
    }

    private static void ReleasePendingReflectionRequest(ReflectionPendingRequestKey request, long expectedSender = 0)
    {
        if (!ServerPendingReflectionRequests.TryGetValue(request, out long sender) ||
            expectedSender != 0 && sender != expectedSender ||
            !ServerPendingReflectionRequests.Remove(request))
        {
            return;
        }

        if (!ServerPendingReflectionRequestCounts.TryGetValue(sender, out int count) || count <= 1)
        {
            ServerPendingReflectionRequestCounts.Remove(sender);
            return;
        }

        ServerPendingReflectionRequestCounts[sender] = count - 1;
    }

    private static void ApplyAuthorizedReflectionDamage(
        Character target,
        long sender,
        ZDOID sourceId,
        float amount)
    {
        if (!IsTrustedServerRpc(sender) ||
            !CreatureLevelManager.IsLevelSystemEnabled() ||
            target == null ||
            target.m_nview == null ||
            !target.m_nview.IsValid() ||
            !target.m_nview.IsOwner() ||
            sourceId == ZDOID.None ||
            amount <= 0f ||
            float.IsNaN(amount) ||
            float.IsInfinity(amount) ||
            target.IsDead() ||
            target.InGodMode() ||
            target.InGhostMode())
        {
            return;
        }

        if (CreatureSoulbound.Absorb(target)) return;

        float exactDamage = Mathf.Min(amount, Mathf.Max(0f, target.GetHealth()));
        if (exactDamage > 0f)
        {
            HitData reflectionHit = new()
            {
                m_attacker = sourceId,
                m_hitType = HitData.HitType.EnemyHit,
                m_point = target.GetCenterPoint()
            };
            reflectionHit.m_damage.m_damage = exactDamage;
            target.m_lastHit = reflectionHit;

            if (DamageText.instance != null && ZRoutedRpc.instance != null)
            {
                DamageText.instance.ShowText(
                    DamageText.TextType.Normal,
                    target.GetCenterPoint(),
                    exactDamage,
                    target.IsPlayer() || target.IsTamed());
            }

            target.UseHealth(exactDamage);
            target.CheckDeath();
        }
    }

    internal static void ClearTransientDamageContext(HitData? hit = null)
    {
        if (hit != null)
        {
            PendingPlayerSpiritDamage.Remove(hit);
            PendingReflectionDamage.Remove(hit);
            FinalDeathwardConsumedHits.Remove(hit);
            PendingVortexProjectileDecisions.Remove(hit);
            if (PendingKnockbackHits.TryGetValue(hit, out KnockbackHitContext knockback))
            {
                PendingKnockbackHits.Remove(hit);
                ReleaseKnockbackReservation(knockback, hit);
            }
        }
    }

    internal static void ApplyArmorPiercing(ref float armor)
    {
        if (CurrentRpcDamageContext.ArmorPiercing <= 0f)
        {
            return;
        }

        armor *= 1f - Mathf.Clamp01(CurrentRpcDamageContext.ArmorPiercing);
        CurrentRpcDamageContext.ArmorPiercing = 0f;
    }

    internal static float GetCustomAttackSpeed(Character actor) =>
        TryGetModifierHotPathState(actor, ModifierMask.AttackSpeed, out var state) ? state.AttackSpeedFactor : 1f;

    internal static void ApplyAttackAnimationSpeed(CharacterAnimEvent animEvent)
    {
        if (animEvent == null ||
            animEvent.m_character == null ||
            animEvent.m_animator == null ||
            animEvent.m_character.IsPlayer() ||
            !animEvent.m_character.InAttack() ||
            !TryGetModifierHotPathState(animEvent.m_character, ModifierMask.AttackSpeed, out ModifierHotPathState state) ||
            CreatureCombatApi.CustomAttackActive(animEvent.m_character))
        {
            return;
        }

        if (animEvent.m_animator.speed > 0.001f)
        {
            animEvent.m_animator.speed = Mathf.Max(animEvent.m_animator.speed, state.AttackSpeedFactor);
        }
    }

    internal static void ApplyAttackIntervalSpeed(Humanoid character, ItemDrop.ItemData weapon, bool started)
    {
        if (!started ||
            character == null ||
            weapon?.m_shared == null ||
            ((Character)character).IsPlayer() ||
            !TryGetModifierHotPathState((Character)character, ModifierMask.AttackSpeed, out ModifierHotPathState state))
        {
            return;
        }

        float factor = state.AttackSpeedFactor;
        float intervalReduction = 1f - 1f / factor;
        weapon.m_lastAttackTime -= weapon.m_shared.m_aiAttackInterval * intervalReduction;
    }

    internal static void ApplyMinimumAttackIntervalSpeed(Humanoid character, ref float timeSinceLastAttack)
    {
        if (character == null ||
            ((Character)character).IsPlayer() ||
            !TryGetModifierHotPathState((Character)character, ModifierMask.AttackSpeed, out ModifierHotPathState state))
        {
            return;
        }

        timeSinceLastAttack *= state.AttackSpeedFactor;
    }

    private static float GetAttackSpeedFactor(float power)
    {
        return Mathf.Max(1f, 1f + power);
    }

    internal static bool TryGetSwiftMovementFactor(Character? character, out float factor)
    {
        factor = 1f;
        if (character == null ||
            character.IsPlayer() ||
            !TryGetModifierHotPathState(character, ModifierMask.Swift, out ModifierHotPathState state))
        {
            return false;
        }

        factor = state.SwiftFactor;
        return factor > 1f;
    }

    internal static BlockAttackModifierState BeginBlockAttackModifierScope(Character? attacker)
    {
        float previousMultiplier = BlockStaggerMultiplier;
        BlockStaggerMultiplier = attacker != null &&
                                 TryGetModifierPower(attacker, ModifierMask.Staggering, StaggeringPowerKey, StaggeringDefaultPower, out float power)
            ? 1f + power
            : 0f;

        Character? unflinchingAttacker = null;
        bool originalStaggerWhenBlocked = false;
        if (attacker != null &&
            TryGetModifierPower(attacker, ModifierMask.Unflinching, UnflinchingPowerKey, UnflinchingDefaultPower, out _))
        {
            unflinchingAttacker = attacker;
            originalStaggerWhenBlocked = attacker.m_staggerWhenBlocked;
            if (originalStaggerWhenBlocked && CurrentRpcDamageContext.Target is Player)
                CurrentRpcDamageContext.ParryImmuneAttacker = attacker;
            attacker.m_staggerWhenBlocked = false;
        }

        return new BlockAttackModifierState(previousMultiplier, unflinchingAttacker, originalStaggerWhenBlocked);
    }

    internal static void EndBlockAttackModifierScope(BlockAttackModifierState state)
    {
        try
        {
            if (state.UnflinchingAttacker != null)
            {
                state.UnflinchingAttacker.m_staggerWhenBlocked = state.OriginalStaggerWhenBlocked;
            }
        }
        finally
        {
            BlockStaggerMultiplier = state.PreviousStaggerMultiplier;
        }
    }

    internal static void ApplyBlockStaggerBonus(ref float damage)
    {
        if (damage > 0f && BlockStaggerMultiplier > 1f)
        {
            damage *= BlockStaggerMultiplier;
        }
    }

    internal static BlamerFleeOverrideState BeginBlamerFleeOverride(MonsterAI monsterAI)
    {
        Character? character = monsterAI?.m_character;
        if (character == null ||
            character.IsPlayer() ||
            character.IsTamed() ||
            !TryGetHotPathModifierZdo(character, ModifierMask.Blamer, out ZDO zdo) ||
            !zdo.GetBool(BlamerActiveKey, false) ||
            !HasBlamerKarmaRemaining(zdo) ||
            !IsBlamerFleeTargetValid(character, monsterAI!, zdo))
        {
            return default;
        }

        BlamerFleeOverrideState state = new(monsterAI!, monsterAI!.m_fleeIfLowHealth, monsterAI.m_fleeTimeSinceHurt);
        monsterAI.m_fleeIfLowHealth = ResolveBlamerFleeHealthRatio(zdo.GetFloat(BlamerFleeHealthRatioKey, BlamerDefaultFleeHealthRatio));
        monsterAI.m_fleeTimeSinceHurt = float.MaxValue;
        return state;
    }

    internal static void EndBlamerFleeOverride(BlamerFleeOverrideState state)
    {
        if (!state.IsActive || state.MonsterAI == null)
        {
            return;
        }

        state.MonsterAI.m_fleeIfLowHealth = state.FleeIfLowHealth;
        state.MonsterAI.m_fleeTimeSinceHurt = state.FleeTimeSinceHurt;
    }

    private static bool IsBlamerFleeTargetValid(Character character, MonsterAI monsterAI, ZDO zdo)
    {
        float fleeHealthRatio = ResolveBlamerFleeHealthRatio(zdo.GetFloat(BlamerFleeHealthRatioKey, BlamerDefaultFleeHealthRatio));
        if (character.GetHealthPercentage() >= fleeHealthRatio || !monsterAI.IsAlerted())
        {
            return false;
        }

        Character? target = TryGetMonsterAiTarget(monsterAI);
        return target is Player player && !player.IsDead() && IsHostileAttacker(character, player);
    }

    internal static BlinkAttackAiOverrideState? BeginBlinkAttackAiOverride(MonsterAI monsterAI)
    {
        Humanoid? humanoid = monsterAI?.m_character as Humanoid;
        if (humanoid == null)
        {
            return null;
        }

        Character character = humanoid;
        if (character.IsPlayer() ||
            !TryGetHotPathModifierZdo(character, ModifierMask.Blink, out ZDO zdo) ||
            IsBlinkAlertGraceActive(character, zdo) ||
            zdo.GetFloat(BlinkNextTimeKey, 0f) > GetNetworkTimeSeconds())
        {
            return null;
        }

        float maxRange = ResolveBlinkMaxRange(zdo.GetFloat(BlinkMaxRangeKey, BlinkDefaultMaxRange));
        Player? target = TryGetBlinkTarget(character);
        if (maxRange <= 0f || target == null || Utils.DistanceXZ(character.transform.position, target.transform.position) > maxRange)
        {
            return null;
        }

        BlinkAttackAiOverrideState state = BlinkAttackAiOverridePool.Count > 0
            ? BlinkAttackAiOverridePool.Pop()
            : new BlinkAttackAiOverrideState();
        try
        {
            foreach (ItemDrop.ItemData? item in humanoid.GetInventory().GetAllItems())
            {
                if (item == null)
                {
                    continue;
                }

                ItemDrop.ItemData.SharedData? shared = item.m_shared;
                if (shared == null || !item.IsWeapon() || shared.m_aiTargetType != ItemDrop.ItemData.AiTarget.Enemy)
                {
                    continue;
                }

                state.Override(shared, maxRange, BlinkAiMaxAngle);
            }

            if (state.Count > 0)
            {
                return state;
            }
        }
        catch
        {
            state.Restore();
            BlinkAttackAiOverridePool.Push(state);
            throw;
        }

        BlinkAttackAiOverridePool.Push(state);
        return null;
    }

    internal static void EndBlinkAttackAiOverride(BlinkAttackAiOverrideState? state)
    {
        if (state == null)
        {
            return;
        }

        state.Restore();
        BlinkAttackAiOverridePool.Push(state);
    }

    internal static void HandleBlinkAlertStateChanged(MonsterAI monsterAI, bool wasAlerted)
    {
        bool isAlerted = monsterAI.IsAlerted();
        if (wasAlerted == isAlerted)
        {
            return;
        }

        Character? character = monsterAI.m_character;
        ZNetView? nview = character?.m_nview;
        if (character == null ||
            character.IsPlayer() ||
            nview == null ||
            !nview.IsValid() ||
            !nview.IsOwner() ||
            !TryGetZdo(character, out ZDO zdo) ||
            !HasModifier(GetStoredModifierMask(zdo), ModifierMask.Blink))
        {
            return;
        }

        if (isAlerted)
        {
            zdo.Set(BlinkAlertStartTimeKey, GetNetworkTimeSeconds());
        }
        else
        {
            zdo.RemoveFloat(BlinkAlertStartTimeKey);
        }
    }

    internal static void TryBlinkOnAttackStart(Humanoid humanoid, ItemDrop.ItemData weapon, bool started)
    {
        if (started && weapon?.m_shared?.m_aiTargetType == ItemDrop.ItemData.AiTarget.Enemy)
            TryBlink(humanoid, null);
    }

    internal static bool TryBlink(Character character, Player? requestedTarget)
    {
        if (character == null || character.IsPlayer() ||
            CreatureLevelManager.GetValidView(character) is not { } nview || !nview.IsOwner() ||
            !TryGetZdo(character, out ZDO zdo) || !HasModifier(zdo, ModifierMask.Blink) ||
            character.IsTamed() || !CreatureLevelManager.AllowsModifierEffects(character) ||
            IsBlinkAlertGraceActive(character, zdo)) return false;

        float now = GetNetworkTimeSeconds();
        float nextTime = zdo.GetFloat(BlinkNextTimeKey, 0f);
        if (nextTime > now) return false;

        Player? target = TryGetBlinkTarget(character);
        if (target == null || (requestedTarget != null && requestedTarget != target)) return false;

        float maxRange = ResolveBlinkMaxRange(zdo.GetFloat(BlinkMaxRangeKey, BlinkDefaultMaxRange));
        float distance = Utils.DistanceXZ(character.transform.position, target.transform.position);
        if (!IsPositiveFinite(maxRange) || distance > maxRange) return false;

        if (!(requestedTarget == null
              ? TryGetBlinkDestination(character, target, out Vector3 destination)
              : TryGetCustomBlinkDestination(character, target, out destination))) return false;

        float cooldown = ResolveBlinkCooldown(zdo.GetFloat(BlinkCooldownKey, BlinkDefaultCooldown));
        zdo.Set(BlinkNextTimeKey, now + cooldown);
        Vector3 origin = character.transform.position;
        TeleportCharacter(character, destination, target.transform.position);
        CreatureBlinkEffects.OnTeleported(zdo, origin, destination);
        return true;
    }

    internal static bool CanRelayBlink(ZDO source, Vector3 origin, Vector3 destination)
    {
        if (!source.GetBool(AppliedKey) || !HasModifier(source, ModifierMask.Blink) ||
            source.GetBool(ZDOVars.s_tamed) || source.GetBool(ZDOVars.s_dead) ||
            !(source.GetFloat(ZDOVars.s_health, 1f) > 0f)) return false;
        float range = ResolveBlinkMaxRange(source.GetFloat(BlinkMaxRangeKey, BlinkDefaultMaxRange));
        if (!ValidBlinkPositions(source.GetPosition(), origin, destination, range)) return false;
        Character? prefab = GetCharacterPrefab(source);
        return prefab != null && !prefab.IsPlayer() &&
               CreatureLevelManager.AllowsModifierEffects(source, prefab.IsBoss(), source.GetBool(KarmaEnforcerKey));
    }

    private static bool ValidBlinkPositions(Vector3 observed, Vector3 origin, Vector3 destination, float range)
    {
        // The server may observe the last pre-teleport update or the first post-teleport update.
        return IsPositiveFinite(range) && IsFinite(origin) && IsFinite(destination) &&
               Character.InInterior(origin) == Character.InInterior(destination) &&
               Utils.DistanceXZ(origin, destination) <= range + BlinkDestinationRadius + .01f &&
               ((observed - origin).sqrMagnitude <= 8f * 8f || (observed - destination).sqrMagnitude <= 8f * 8f);
    }

    private static bool IsBlinkAlertGraceActive(Character character, ZDO zdo)
    {
        ZNetView? nview = character.m_nview;
        bool isOwner = nview != null && nview.IsValid() && nview.IsOwner();
        BaseAI? baseAI = character.GetBaseAI();
        float alertStartTime = zdo.GetFloat(BlinkAlertStartTimeKey, 0f);
        if (baseAI == null || !baseAI.IsAlerted())
        {
            if (isOwner && alertStartTime > 0f)
            {
                zdo.RemoveFloat(BlinkAlertStartTimeKey);
            }

            return true;
        }

        float now = GetNetworkTimeSeconds();
        if (alertStartTime <= 0f)
        {
            if (!isOwner)
            {
                return true;
            }

            alertStartTime = now;
            zdo.Set(BlinkAlertStartTimeKey, alertStartTime);
        }

        return now - alertStartTime < BlinkAlertGraceSeconds;
    }

    private static Player? TryGetBlinkTarget(Character character)
    {
        BaseAI? baseAI = character.GetBaseAI();
        if (baseAI == null)
        {
            return null;
        }

        Character? target = TryGetMonsterAiTarget(baseAI as MonsterAI);
        if (target is not Player player)
        {
            return null;
        }

        if (player.IsDead())
        {
            return null;
        }

        if (!IsHostileAttacker(character, player))
        {
            return null;
        }

        return player;
    }

    internal static UndodgeableScopeState BeginUndodgeableAttackScope(
        Attack? attack,
        UndodgeableSourcePath sourcePath)
    {
        Character? attacker = null;
        ZNetView? sourceView = null;
        bool sourceDodgeable = false;
        try
        {
            attacker = attack?.m_character;
            sourceView = attacker?.m_nview;
            ItemDrop.ItemData? weapon = attack?.m_weapon;
            sourceDodgeable = weapon?.m_shared != null && weapon.m_shared.m_dodgeable;
        }
        catch (Exception exception)
        {
            ReportUndodgeableRuntimeFailure("begin_attack_scope", exception);
        }

        UndodgeableSourceScopeState source = BeginUndodgeableSourceScopeCore(
            attacker,
            sourceView,
            intendedTarget: null,
            sourcePath,
            sourceDodgeable,
            requireSourceOwner: true,
            executionEligible: sourcePath != UndodgeableSourcePath.None);
        return new UndodgeableScopeState(source);
    }

    internal static UndodgeableScopeState BeginUndodgeableProjectileScope(
        Projectile? projectile,
        IDestructible? destructible)
    {
        Player? intendedTarget = destructible as Player;
        Character? attacker = projectile?.m_owner;
        ZNetView? sourceView = projectile?.m_nview;
        bool sourceDodgeable = projectile?.m_dodgeable == true;
        UndodgeableSourceScopeState source = BeginUndodgeableSourceScopeCore(
            attacker,
            sourceView,
            intendedTarget,
            UndodgeableSourcePath.ProjectileTarget,
            sourceDodgeable,
            requireSourceOwner: true,
            executionEligible: intendedTarget != null);
        return new UndodgeableScopeState(source);
    }

    internal static UndodgeableScopeState BeginUndodgeableAoeScope(Aoe? aoe, Collider? collider)
    {
        Character? attacker = aoe?.m_owner;
        ZNetView? sourceView = aoe?.m_nview;
        bool sourceDodgeable = aoe?.m_dodgeable == true;
        bool useTriggers = aoe?.m_useTriggers == true;
        Player? intendedTarget = null;
        bool executionEligible = false;
        bool requireSourceOwner = !useTriggers;
        bool sourcePrevalidated = false;
        try
        {
            sourcePrevalidated = aoe != null &&
                                 sourceDodgeable &&
                                 attacker != null &&
                                 (!requireSourceOwner ||
                                  IsLocallyOwnedUndodgeableSource(attacker, sourceView)) &&
                                 HasActiveUndodgeableModifier(attacker);
            if (sourcePrevalidated)
            {
                GameObject? hitObject = collider == null ? null : Projectile.FindHitObject(collider);
                intendedTarget = hitObject?.GetComponent<Character>() as Player;
                if (intendedTarget != null)
                {
                    bool requireTargetOwner = useTriggers || sourceView == null;
                    executionEligible = !requireTargetOwner || intendedTarget.IsOwner();
                }
            }
        }
        catch (Exception exception)
        {
            ReportUndodgeableRuntimeFailure("resolve_aoe_target", exception);
        }

        UndodgeableSourceScopeState source = BeginUndodgeableSourceScopeCore(
            attacker,
            sourceView,
            intendedTarget,
            UndodgeableSourcePath.AoeTarget,
            sourceDodgeable,
            requireSourceOwner,
            executionEligible,
            sourcePrevalidated);
        return new UndodgeableScopeState(source);
    }

    internal static void EndUndodgeableScope(ref UndodgeableScopeState state)
    {
        if (!state.IsActive)
        {
            state = default;
            return;
        }

        UndodgeableScopeState activeState = state;
        state = default;
        if (activeState.Source.Changed)
        {
            CurrentUndodgeableSourceContext = activeState.Source.Previous;
        }
    }

    private static UndodgeableSourceScopeState BeginUndodgeableSourceScopeCore(
        Character? attacker,
        ZNetView? sourceView,
        Player? intendedTarget,
        UndodgeableSourcePath path,
        bool sourceDodgeable,
        bool requireSourceOwner,
        bool executionEligible,
        bool sourcePrevalidated = false)
    {
        UndodgeableSourceContext previous = CurrentUndodgeableSourceContext;
        UndodgeableSourceContext next = default;
        try
        {
            if (executionEligible &&
                sourceDodgeable &&
                attacker != null &&
                path != UndodgeableSourcePath.None &&
                (sourcePrevalidated ||
                 ((!requireSourceOwner || IsLocallyOwnedUndodgeableSource(attacker, sourceView)) &&
                  HasActiveUndodgeableModifier(attacker))))
            {
                next = new UndodgeableSourceContext(attacker, intendedTarget, path, sourceDodgeable);
            }
        }
        catch (Exception exception)
        {
            ReportUndodgeableRuntimeFailure("begin_source_scope", exception);
        }

        bool changed = previous.IsActive || next.IsActive;
        if (changed)
        {
            // An inactive nested source must shadow an active outer source as well.
            CurrentUndodgeableSourceContext = next;
        }

        return new UndodgeableSourceScopeState(previous, changed);
    }

    internal static bool ApplyUndodgeableDodgeOverride(Player? target, ref bool dodgeInvincible)
    {
        if (!dodgeInvincible || target == null)
        {
            return false;
        }

        try
        {
            UndodgeableSourceContext context = CurrentUndodgeableSourceContext;
            if (!context.IsActive ||
                (context.IntendedTarget != null && !ReferenceEquals(context.IntendedTarget, target)))
            {
                return false;
            }

            dodgeInvincible = false;
            return true;
        }
        catch (Exception exception)
        {
            ReportUndodgeableRuntimeFailure("dodge_override", exception);
            return false;
        }
    }

    internal static UndodgeableDamageScopeState BeginUndodgeableDamageScope()
    {
        UndodgeableSourceContext restore = CurrentUndodgeableSourceContext;
        if (!restore.IsActive)
        {
            return default;
        }

        // Dodge checks performed by Character.Damage patches are unrelated to the
        // attack source prefilter and must observe the real player dodge state. The
        // outer source is restored afterward for later checks such as melee attachment.
        CurrentUndodgeableSourceContext = default;
        return new UndodgeableDamageScopeState(restore, changed: true);
    }

    internal static void EndUndodgeableDamageScope(ref UndodgeableDamageScopeState state)
    {
        if (!state.Changed)
        {
            state = default;
            return;
        }

        UndodgeableSourceContext restore = state.Restore;
        state = default;
        CurrentUndodgeableSourceContext = restore;
    }

    internal static void ApplyUndodgeableBeforeDamage(Character? target, HitData? hit)
    {
        try
        {
            if (target is Player && hit != null)
            {
                Character? attacker = hit.GetAttacker();
                if (HasActiveUndodgeableModifier(attacker))
                {
                    // Character.Damage serializes this HitData immediately for RPC delivery.
                    hit.m_dodgeable = false;
                }
            }
        }
        catch (Exception exception)
        {
            ReportUndodgeableRuntimeFailure("damage_dispatch", exception);
        }
    }

    internal static bool HasActiveUndodgeableModifier(Character? character)
    {
        return TryGetActiveUndodgeableModifier(character, out _);
    }

    private static bool TryGetActiveUndodgeableModifier(
        Character? character,
        out float damageReduction)
    {
        damageReduction = 0f;
        if (character == null ||
            !TryGetModifierHotPathState(
                character,
                ModifierMask.Undodgeable,
                out ModifierHotPathState state) ||
            !state.UndodgeableEffectActive)
        {
            return false;
        }

        damageReduction = state.UndodgeableDamageReduction;
        return true;
    }

    private static bool IsLocallyOwnedUndodgeableSource(Character attacker, ZNetView? sourceView)
    {
        if (sourceView == null)
        {
            return true;
        }

        if (sourceView.IsValid())
        {
            return sourceView.IsOwner();
        }

        ZNetView? attackerView = attacker.m_nview;
        return attackerView != null && attackerView.IsValid() && attackerView.IsOwner();
    }

    private static void ReportUndodgeableRuntimeFailure(string stage, Exception exception)
    {
        if (UndodgeableRuntimeFailureReported)
        {
            return;
        }

        UndodgeableRuntimeFailureReported = true;
        try
        {
            CreatureManagerPlugin.Log.LogWarning(
                $"[Undodgeable] one evaluation failed open stage={stage}; " +
                $"{exception.GetType().Name}: {exception.Message}");
        }
        catch
        {
            // Undodgeable safeguards must never interfere with combat.
        }
    }

    private static Character? TryGetMonsterAiTarget(MonsterAI? monsterAI)
    {
        if (monsterAI == null)
        {
            return null;
        }

        if (!MonsterAiTargetLookupDone)
        {
            CachedMonsterAiTargetField = typeof(MonsterAI).GetField("m_targetCreature", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            MonsterAiTargetLookupDone = true;
        }

        return CachedMonsterAiTargetField?.GetValue(monsterAI) as Character;
    }

    private static bool TryGetCustomBlinkDestination(Character character, Player target, out Vector3 destination)
    {
        destination = default;
        Vector3 start = character.transform.position, center = target.transform.position;
        if (!IsFinite(start) || !IsFinite(center) || Character.InInterior(start) != Character.InInterior(center))
            return false;
        var actorCollider = character.GetCollider();
        var targetCollider = target.GetCollider();
        if (actorCollider == null || !actorCollider.enabled || actorCollider.isTrigger ||
            targetCollider == null || !targetCollider.enabled || targetCollider.isTrigger) return false;
        Vector3 body = actorCollider.bounds.extents, other = targetCollider.bounds.extents;
        if (!IsFinite(body) || !IsFinite(other) || body.y <= 0f || other.y <= 0f) return false;
        Vector3 height = Vector3.up * Mathf.Min(body.y, other.y);
        float clearance = Mathf.Max(body.x, body.z) + Mathf.Max(other.x, other.z) + .08f;
        if (!(clearance > 0f && clearance <= BlinkDestinationRadius)) return false;
        float inner = Mathf.Max(1.15f, clearance);
        float radius = UnityEngine.Random.Range(inner, Mathf.Min(BlinkDestinationRadius, inner + .5f));
        float angle = UnityEngine.Random.Range(0f, 2f * Mathf.PI);
        // Reuse the capsule path, slope and floor checks outdoors too. A clipped destination
        // behind a wall or inside the target is not a successful attack and spends no cooldown.
        for (int i = 0; i < 4; i++, angle += Mathf.PI * .5f)
        {
            destination = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            if (!TryConstrainDungeonBlink(character, start, center, ref destination)) continue;
            float gap = Utils.DistanceXZ(center, destination);
            if (gap >= clearance && gap <= BlinkDestinationRadius &&
                !Physics.Linecast(destination + height, center + height, DungeonBlinkSolidMask,
                    QueryTriggerInteraction.Ignore)) return true;
        }
        return false;
    }

    private static bool TryGetBlinkDestination(Character character, Player target, out Vector3 destination)
    {
        Vector3 targetPosition = target.transform.position;
        Vector2 offset2d = UnityEngine.Random.insideUnitCircle * BlinkDestinationRadius;
        destination = new Vector3(targetPosition.x + offset2d.x, targetPosition.y, targetPosition.z + offset2d.y);
        Vector3 origin = character.transform.position;
        bool originInDungeon = Character.InInterior(origin);
        bool targetInDungeon = Character.InInterior(targetPosition);
        if (!originInDungeon && !targetInDungeon)
        {
            return true;
        }

        return originInDungeon && targetInDungeon &&
               TryConstrainDungeonBlink(character, origin, targetPosition, ref destination);
    }

    private static bool TryConstrainDungeonBlink(
        Character character, Vector3 origin, Vector3 targetPosition, ref Vector3 destination)
    {
        CapsuleCollider? capsule = character.GetCollider();
        if (!IsFinite(origin) || !IsFinite(destination) ||
            capsule == null || !capsule.enabled || capsule.isTrigger)
        {
            return false;
        }

        // Layer names are fixed for the running game. Cache only the mask, never scene geometry.
        if (DungeonBlinkSolidMask == 0)
        {
            DungeonBlinkSolidMask = LayerMask.GetMask(
                "Default", "static_solid", "Default_small", "piece", "terrain", "blocker", "vehicle");
        }

        int mask = DungeonBlinkSolidMask;
        if (mask == 0 || !TryGetBlinkCapsule(capsule, origin, character.transform.rotation,
                out Vector3 start0, out Vector3 start1, out float radius))
        {
            return false;
        }

        // A small inset tolerates floor contact. Casts alone do not detect starting overlaps.
        float checkRadius = Mathf.Max(radius - DungeonBlinkSkin, radius * 0.9f);
        if (Physics.CheckCapsule(start0, start1, checkRadius, mask, QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        Vector3 movement = destination - origin;
        float distance = movement.magnitude;
        if (distance < DungeonBlinkMinimumDistance)
        {
            return false;
        }

        Vector3 direction = movement / distance;
        if (Physics.CapsuleCast(start0, start1, checkRadius, direction, out RaycastHit wall,
                distance, mask, QueryTriggerInteraction.Ignore))
        {
            distance = Mathf.Min(distance, wall.distance - DungeonBlinkWallMargin);
            if (distance < DungeonBlinkMinimumDistance)
            {
                return false;
            }

            destination = origin + direction * distance;
        }

        // TeleportCharacter faces the target, so clearance must use that final rotation too.
        Quaternion rotation = GetBlinkRotation(character, destination, targetPosition);
        if (!TryGetBlinkCapsule(capsule, destination, rotation,
                out Vector3 end0, out Vector3 end1, out _))
        {
            return false;
        }

        if (!character.IsFlying())
        {
            float feetY = Mathf.Min(end0.y, end1.y) - radius;
            Vector3 probe = (end0 + end1) * 0.5f;
            probe.y = feetY + 1f;
            // Search only the nearby floor, not terrain thousands of metres below the dungeon.
            if (!Physics.Raycast(probe, Vector3.down, out RaycastHit floor, 2.5f, mask,
                    QueryTriggerInteraction.Ignore) || !IsFinite(floor.point) || floor.normal.y < 0.5f)
            {
                return false;
            }

            float heightAdjustment = floor.point.y - feetY;
            destination.y += heightAdjustment;
            end0.y += heightAdjustment;
            end1.y += heightAdjustment;
            if (Mathf.Abs(heightAdjustment) > DungeonBlinkSkin)
            {
                // Snapping to a floor must not introduce a new path through a wall or a slab.
                movement = destination - origin;
                distance = movement.magnitude;
                if (distance < DungeonBlinkMinimumDistance ||
                    Physics.CapsuleCast(start0, start1, checkRadius, movement / distance, out _,
                        distance, mask, QueryTriggerInteraction.Ignore))
                {
                    return false;
                }
            }
        }

        return IsFinite(destination) && Character.InInterior(destination) == Character.InInterior(origin) &&
               Utils.DistanceXZ(origin, destination) >= DungeonBlinkMinimumDistance &&
               !Physics.CheckCapsule(end0, end1, checkRadius, mask, QueryTriggerInteraction.Ignore);
    }

    internal static bool TryGetBlinkCapsule(
        CapsuleCollider capsule, Vector3 position, Quaternion rotation,
        out Vector3 point0, out Vector3 point1, out float radius)
    {
        Vector3 scale = capsule.transform.lossyScale;
        int axis = capsule.direction;
        point0 = point1 = position;
        radius = 0f;
        if (axis < 0 || axis > 2 || !IsFinite(scale))
        {
            return false;
        }

        radius = capsule.radius * Mathf.Max(Mathf.Abs(scale[(axis + 1) % 3]), Mathf.Abs(scale[(axis + 2) % 3]));
        float height = Mathf.Max(capsule.height * Mathf.Abs(scale[axis]), radius * 2f);
        Vector3 localAxis = axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
        Vector3 halfSegment = rotation * localAxis * (height * 0.5f - radius);
        Vector3 center = position + rotation * Vector3.Scale(capsule.center, scale);
        point0 = center - halfSegment;
        point1 = center + halfSegment;
        return radius > 0f && !float.IsNaN(radius) && !float.IsInfinity(radius) &&
               IsFinite(point0) && IsFinite(point1);
    }

    private static Quaternion GetBlinkRotation(Character character, Vector3 destination, Vector3 lookAt)
    {
        Vector3 direction = lookAt - destination;
        direction.y = 0f;
        return direction.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(direction.normalized, Vector3.up)
            : character.transform.rotation;
    }

    private static void TeleportCharacter(Character character, Vector3 destination, Vector3 lookAt)
    {
        character.transform.rotation = GetBlinkRotation(character, destination, lookAt);

        if (character.TryGetComponent(out Rigidbody body))
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = destination;
        }

        character.transform.position = destination;
    }

    private static void ApplyOutgoingModifierEffects(Character attacker, Character target, HitData hit)
    {
        if (target is Player &&
            TryGetActiveUndodgeableModifier(attacker, out float undodgeableDamageReduction))
        {
            hit.m_dodgeable = false;
            hit.m_damage.Modify(1f - undodgeableDamageReduction);
        }

        float totalDamage = Mathf.Max(0f, hit.GetTotalDamage());
        if (totalDamage <= 0f)
        {
            return;
        }

        if (TryGetModifierPower(attacker, ModifierMask.Staggering, StaggeringPowerKey, StaggeringDefaultPower, out float staggering))
        {
            hit.m_staggerMultiplier *= 1f + staggering;
        }

        if (TryGetModifierPower(attacker, ModifierMask.Vampiric, VampiricPowerKey, VampiricDefaultPower, out float vampiric))
        {
            // Only this hit may heal. Later status ticks carry a different HitData.
            CurrentRpcDamageContext.VampiricAttacker = attacker;
            CurrentRpcDamageContext.VampiricPower = vampiric;
        }

        if (target is Player && TryGetModifierPower(attacker, ModifierMask.ArmorPiercing, ArmorPiercingPowerKey, ArmorPiercingDefaultPower, out float armorPiercing))
        {
            CurrentRpcDamageContext.ArmorPiercing = Mathf.Max(CurrentRpcDamageContext.ArmorPiercing, armorPiercing);
        }

        bool hasFire = TryGetModifierPower(attacker, ModifierMask.Fire, FirePowerKey, FireDefaultPower, out float fire);
        bool hasFrost = TryGetModifierPower(attacker, ModifierMask.Frost, FrostPowerKey, FrostDefaultPower, out float frost);
        bool hasLightning = TryGetModifierPower(attacker, ModifierMask.Lightning, LightningPowerKey, LightningDefaultPower, out float lightning);
        bool hasSpirit = TryGetModifierPower(attacker, ModifierMask.Spirit, SpiritPowerKey, ElementalDefaultPower, out float spirit);

        // Both use the pre-conversion hit. Only Spirit discounts immune damage types.
        float spiritDamage = hasSpirit ? GetModifierSourceDamage(target, hit, totalDamage) * spirit : 0f;
        TryArmKnockback(attacker, target, hit, totalDamage);

        if (hasFire || hasFrost || hasLightning)
        {
            ConvertElementalDamage(ref hit.m_damage, fire, frost, lightning);
        }
        if (spiritDamage > 0f)
        {
            if (target is Player)
            {
                QueuePlayerSpiritDamage(hit, spiritDamage);
            }
            else
            {
                hit.m_damage.m_spirit += spiritDamage;
            }
        }
    }

    private static void ConvertElementalDamage(ref HitData.DamageTypes damage, float fire, float frost, float lightning)
    {
        int elements = (fire > 0f ? 1 : 0) + (frost > 0f ? 1 : 0) + (lightning > 0f ? 1 : 0);
        if (elements == 0)
        {
            return;
        }

        // Split one conversion before vanilla applies resistance to the resulting damage types.
        float bonusBase = TakeContribution(ref damage.m_blunt)
                        + TakeContribution(ref damage.m_slash)
                        + TakeContribution(ref damage.m_pierce)
                        + TakeContribution(ref damage.m_fire)
                        + TakeContribution(ref damage.m_frost)
                        + TakeContribution(ref damage.m_lightning)
                        + TakeContribution(ref damage.m_poison, 0.5f)
                        + TakeContribution(ref damage.m_spirit, 0.5f);
        float share = bonusBase * 0.5f / elements;
        if (fire > 0f) damage.m_fire += share + bonusBase * fire;
        if (frost > 0f) damage.m_frost += share + bonusBase * frost;
        if (lightning > 0f) damage.m_lightning += share + bonusBase * lightning;

        static float TakeContribution(ref float amount, float weight = 1f)
        {
            float contribution = SanitizePositiveDamage(amount) * weight;
            amount -= contribution * 0.5f;
            return contribution;
        }
    }

    private static float GetModifierSourceDamage(Character target, HitData hit, float totalDamage)
    {
        var modifiers = target.GetDamageModifiers(target.GetWeakSpot(hit.m_weakSpot));
        float excludedDamage =
            GetIgnoredModifierDamage(hit.m_damage.m_blunt, modifiers.m_blunt) +
            GetIgnoredModifierDamage(hit.m_damage.m_slash, modifiers.m_slash) +
            GetIgnoredModifierDamage(hit.m_damage.m_pierce, modifiers.m_pierce) +
            GetIgnoredModifierDamage(hit.m_damage.m_chop, modifiers.m_chop) +
            GetIgnoredModifierDamage(hit.m_damage.m_pickaxe, modifiers.m_pickaxe) +
            GetIgnoredModifierDamage(hit.m_damage.m_fire, modifiers.m_fire) +
            GetIgnoredModifierDamage(hit.m_damage.m_frost, modifiers.m_frost) +
            GetIgnoredModifierDamage(hit.m_damage.m_lightning, modifiers.m_lightning) +
            GetIgnoredModifierDamage(hit.m_damage.m_poison, modifiers.m_poison) +
            GetIgnoredModifierDamage(hit.m_damage.m_spirit, modifiers.m_spirit);
        return SanitizePositiveDamage(totalDamage - excludedDamage);
    }

    private static float GetIgnoredModifierDamage(float damage, HitData.DamageModifier modifier)
    {
        return modifier is HitData.DamageModifier.Ignore or HitData.DamageModifier.Immune
            ? SanitizePositiveDamage(damage)
            : 0f;
    }

    internal static ApplyDamageState BeginApplyDamage(Character target, HitData hit)
    {
        bool eligibleAtEntry = target != null &&
                               hit != null &&
                               !target.IsDebugFlying() &&
                               !target.IsDead() &&
                               !target.IsTeleporting() &&
                               !target.InCutscene();
        float healthBefore = target == null ? 0f : Mathf.Max(0f, target.GetHealth());
        return new ApplyDamageState(BeginDirectDamage(target!, hit!), eligibleAtEntry, healthBefore);
    }

    internal static void CompleteApplyDamage(Character target, HitData hit, ApplyDamageState state, bool ranOriginal)
    {
        if (hit != null && FinalDeathwardConsumedHits.Remove(hit))
        {
            return;
        }

        if (ranOriginal && state.EligibleAtEntry && target != null && hit != null &&
            hit.m_attacker != ZDOID.None && ReferenceEquals(target.m_lastHit, hit) &&
            state.HealthBefore > 0f && target.GetHealth() < state.HealthBefore &&
            !IsVanillaDelayedDamageTick(target, hit))
        {
            RecordContribution(target, hit);
        }

        CompleteDirectDamage(target!, state.DirectDamage, ranOriginal && state.EligibleAtEntry, hit);
        if (!state.EligibleAtEntry || target == null || hit == null)
        {
            return;
        }

        bool hasResolvedOriginalHit = GetResolvedOriginalPlayerHitDamage(target, hit) > 0.1f;
        TryApplyPendingPlayerSpiritDamage(target, hit, hasResolvedOriginalHit);
        TryApplyPlayerDebuffModifiers(target, hit, hasResolvedOriginalHit, ranOriginal);
    }

    internal static DirectDamageState BeginDirectDamage(Character target, HitData hit)
    {
        if (target == null || hit == null)
        {
            return default;
        }

        Character? vampiricAttacker = null;
        float vampiricPower = 0f;
        float vampiricElementalDamage = 0f;
        ref RpcDamageContext context = ref CurrentRpcDamageContext;
        if (context.VampiricPower > 0f &&
            ReferenceEquals(context.Target, target) && ReferenceEquals(context.Hit, hit))
        {
            vampiricAttacker = context.VampiricAttacker;
            vampiricPower = context.VampiricPower;
            context.VampiricPower = 0f; // Only the original direct application may settle this hit.
            if (context.VampiricElementalDamage > 0f && !CinematicsManager.IsPlaying())
            {
                vampiricElementalDamage = context.VampiricElementalDamage;
            }
        }

        Character? reflectionAttacker = null;
        float reflectionPower = 0f;
        if (PendingReflectionDamage.TryGetValue(hit, out ReflectionDamageContext reflectionContext))
        {
            PendingReflectionDamage.Remove(hit);
            if (ReferenceEquals(reflectionContext.Target, target) && reflectionContext.Attacker != null && reflectionContext.Power > 0f)
            {
                reflectionAttacker = reflectionContext.Attacker;
                reflectionPower = reflectionContext.Power;
            }
        }

        if (vampiricAttacker == null && reflectionAttacker == null)
        {
            return default;
        }

        return new DirectDamageState(
            vampiricAttacker,
            vampiricPower,
            vampiricElementalDamage,
            reflectionAttacker,
            reflectionPower,
            Mathf.Max(0f, target.GetHealth()));
    }

    internal static void CompleteDirectDamage(Character target, DirectDamageState state, bool allowElementalHealing, HitData? hit)
    {
        if (target == null || !state.IsValid)
        {
            return;
        }

        float healthAfter = Mathf.Max(0f, target.GetHealth());
        float actualDamage = Mathf.Clamp(state.HealthBefore - healthAfter, 0f, state.HealthBefore);
        if (state.HasVampiric && state.VampiricAttacker != null)
        {
            float healing = (actualDamage + (allowElementalHealing ? state.VampiricElementalDamage : 0f)) * state.VampiricPower;
            if (healing > 0f) CreatureVampiricFeedback.Heal(state.VampiricAttacker, healing);
        }

        if (actualDamage > 0f && state.HasReflection && state.ReflectionAttacker != null)
        {
            SendExactReflectionDamage(
                state.ReflectionAttacker,
                target,
                actualDamage * state.ReflectionPower,
                hit?.m_point ?? default);
        }
    }

    private static void SendExactReflectionDamage(
        Character target,
        Character source,
        float amount,
        Vector3 contact)
    {
        if (target == null ||
            source == null ||
            source.m_nview == null ||
            !source.m_nview.IsValid() ||
            target.IsDead() ||
            amount <= 0f ||
            ZRoutedRpc.instance == null)
        {
            return;
        }

        ZDOID targetId = target.GetZDOID();
        if (targetId == ZDOID.None)
        {
            return;
        }

        long requestId = unchecked(++NextReflectionRequestId);
        if (requestId <= 0)
        {
            requestId = NextReflectionRequestId = 1;
        }

        ZPackage package = new();
        package.Write(source.GetZDOID());
        package.Write(requestId);
        package.Write(targetId);
        package.Write(amount);
        if (IsFinite(contact) && contact != Vector3.zero) package.Write(contact);
        ZRoutedRpc.instance.InvokeRoutedRPC(
            ZRoutedRpc.instance.GetServerPeerID(),
            ReflectionDamageRequestRpc,
            package);
    }

    private static void TryArmKnockback(Character attacker, Character target, HitData hit, float totalDamage)
    {
        if (target is not Player ||
            attacker == null ||
            attacker.IsPlayer() ||
            hit == null ||
            SanitizePositiveDamage(totalDamage) < KnockbackMinimumDamage ||
            !IsHostileAttacker(target, attacker) ||
            !TryGetZdo(attacker, out ZDO zdo) ||
            !HasModifier(zdo, ModifierMask.Knockback) ||
            !CreatureLevelManager.AllowsModifierEffects(attacker))
        {
            return;
        }

        float minimumPushForce = ClampKnockbackPower(zdo.GetFloat(KnockbackPowerKey, KnockbackDefaultPower));
        if (minimumPushForce <= 0f)
        {
            return;
        }

        int attackerId = attacker.GetInstanceID();
        float now = GetNetworkTimeSeconds();
        double preciseNow = GetNetworkTimeSecondsDouble();
        if (zdo.GetFloat(KnockbackNextReadyTimeKey, 0f) > now ||
            (LocalKnockbackReadyTimes.TryGetValue(attackerId, out double localReady) && localReady > preciseNow) ||
            PendingKnockbackReservations.ContainsKey(attackerId) ||
            PendingKnockbackHits.ContainsKey(hit))
        {
            return;
        }

        LocalKnockbackReadyTimes.Remove(attackerId);
        float cooldown = ResolveKnockbackCooldown(zdo.GetFloat(KnockbackCooldownKey, KnockbackDefaultCooldown));
        hit.m_pushForce = Mathf.Max(hit.m_pushForce, minimumPushForce);
        PendingKnockbackHits[hit] = new KnockbackHitContext(attacker, cooldown);
        PendingKnockbackReservations[attackerId] = hit;
    }

    internal static void ConfirmKnockbackPush(Character target, HitData hit)
    {
        if (target is not Player ||
            hit == null ||
            hit.m_pushForce == 0f ||
            hit.m_dir == Vector3.zero ||
            !PendingKnockbackHits.TryGetValue(hit, out KnockbackHitContext context))
        {
            return;
        }

        PendingKnockbackHits.Remove(hit);
        ReleaseKnockbackReservation(context, hit);
        LocalKnockbackReadyTimes[context.AttackerId] =
            GetNetworkTimeSecondsDouble() + context.Cooldown;
        if (context.Attacker != null &&
            context.Attacker.m_nview != null &&
            context.Attacker.m_nview.IsValid() &&
            ZRoutedRpc.instance != null)
        {
            ZDOID targetId = target.GetZDOID();
            if (targetId != ZDOID.None)
            {
                context.Attacker.m_nview.InvokeRPC(
                    ZRoutedRpc.instance.GetServerPeerID(),
                    KnockbackCooldownRequestRpc,
                    targetId);
            }
        }
    }

    private static void RPC_KnockbackCooldownRequest(Character attacker, long sender, ZDOID targetId)
    {
        if (ZNet.instance == null ||
            !ZNet.instance.IsServer() ||
            attacker == null ||
            attacker.IsPlayer() ||
            attacker.IsDead() ||
            attacker.m_nview == null ||
            !attacker.m_nview.IsValid() ||
            !TryGetZdo(attacker, out ZDO attackerZdo) ||
            !HasModifier(attackerZdo, ModifierMask.Knockback) ||
            !CreatureLevelManager.AllowsModifierEffects(attacker) ||
            !TryFindCharacter(targetId, out Character target) ||
            target is not Player ||
            !TryGetCharacterZdo(target, out ZDO targetZdo) ||
            targetZdo.GetOwner() != sender ||
            !IsHostileAttacker(target, attacker) ||
            Vector3.Distance(attacker.transform.position, target.transform.position) > ModifierRequestValidationRange)
        {
            return;
        }

        ZDOID attackerId = attacker.GetZDOID();
        float now = GetNetworkTimeSeconds();
        double preciseNow = GetNetworkTimeSecondsDouble();
        if (attackerId == ZDOID.None ||
            attackerZdo.GetFloat(KnockbackNextReadyTimeKey, 0f) > now ||
            (ServerKnockbackNextAllowedTimes.TryGetValue(attackerId, out double nextAllowed) &&
             nextAllowed > preciseNow))
        {
            return;
        }

        float cooldown = ResolveKnockbackCooldown(
            attackerZdo.GetFloat(KnockbackCooldownKey, KnockbackDefaultCooldown));
        float nextReadyTime = now + cooldown;
        ServerKnockbackNextAllowedTimes[attackerId] =
            preciseNow + Mathf.Max(cooldown, KnockbackNetworkMinimumRequestInterval);
        attacker.m_nview.InvokeRPC(KnockbackCooldownRpc, nextReadyTime);
        CreatureCombatEffects.EmitServer(CreatureModifierFx.Stage.Juggernaut, attackerId, target.GetCenterPoint());
    }

    private static void CommitAuthorizedKnockbackCooldown(Character attacker, long sender, float nextReadyTime)
    {
        if (!IsTrustedServerRpc(sender) ||
            !CreatureLevelManager.IsLevelSystemEnabled() ||
            attacker == null ||
            attacker.IsPlayer() ||
            attacker.m_nview == null ||
            !attacker.m_nview.IsValid() ||
            !attacker.m_nview.IsOwner() ||
            nextReadyTime < 0f ||
            float.IsNaN(nextReadyTime) ||
            float.IsInfinity(nextReadyTime) ||
            !TryGetZdo(attacker, out ZDO zdo))
        {
            return;
        }

        if (!HasModifier(zdo, ModifierMask.Knockback) ||
            !CreatureLevelManager.AllowsModifierEffects(attacker))
        {
            return;
        }

        if (nextReadyTime > zdo.GetFloat(KnockbackNextReadyTimeKey, 0f))
        {
            zdo.Set(KnockbackNextReadyTimeKey, nextReadyTime);
        }
    }

    private static void ReleaseKnockbackReservation(KnockbackHitContext context, HitData hit)
    {
        if (PendingKnockbackReservations.TryGetValue(context.AttackerId, out HitData reserved) && ReferenceEquals(reserved, hit))
        {
            PendingKnockbackReservations.Remove(context.AttackerId);
        }
    }

    private static void QueuePlayerSpiritDamage(HitData sourceHit, float amount)
    {
        if (sourceHit == null || amount <= 0f)
        {
            return;
        }

        if (PendingPlayerSpiritDamage.TryGetValue(sourceHit, out float pending))
        {
            PendingPlayerSpiritDamage[sourceHit] = pending + amount;
            return;
        }

        PendingPlayerSpiritDamage[sourceHit] = amount;
    }

    internal static void TryApplyPendingPlayerSpiritDamage(
        Character target,
        HitData hit,
        bool hasResolvedOriginalHit)
    {
        if (hit == null || !PendingPlayerSpiritDamage.TryGetValue(hit, out float amount))
        {
            return;
        }

        PendingPlayerSpiritDamage.Remove(hit);
        if (target is not Player player || player.IsDead() || !hasResolvedOriginalHit)
        {
            return;
        }

        AddSpiritDamage(player, amount, hit.m_variant);
    }

    internal static void TryApplyPlayerDebuffModifiers(
        Character target,
        HitData hit,
        bool hasResolvedOriginalHit,
        bool ranOriginal)
    {
        if (!CreatureLevelManager.IsLevelSystemEnabled() ||
            target is not Player player ||
            hit == null ||
            !hasResolvedOriginalHit ||
            IsVanillaDelayedDamageTick(target, hit))
        {
            return;
        }

        if (!ReferenceEquals(player, Player.m_localPlayer) || player.IsDead() ||
            CreatureLevelManager.GetValidView(player)?.IsOwner() != true)
            return;

        Character attacker = hit.GetAttacker();
        if (attacker == null || attacker.IsPlayer() || attacker.IsTamed() || !TryGetZdo(attacker, out ZDO source))
            return;

        ModifierMask afflictions = GetStoredModifierMask(source) & OnHitAfflictions;
        if (afflictions == ModifierMask.None || !CreatureLevelManager.AllowsModifierEffects(attacker)) return;
        RollOnHitAfflictions(player, source, afflictions, ranOriginal);
    }

    private static bool RollAffliction(ZDO source, ModifierMask afflictions, ModifierMask effect, string chanceKey)
    {
        if (!HasModifier(afflictions, effect)) return false;
        // ZDO chances use percentages. Avoid the inclusive upper bound of Random.Range at 100%.
        float chance = source.GetFloat(chanceKey, DefaultAfflictionProcChance * 100f);
        return chance >= 100f || chance > 0f && UnityEngine.Random.Range(0f, 100f) < chance;
    }

    private static void RollOnHitAfflictions(Player player, ZDO source, ModifierMask afflictions, bool ranOriginal)
    {
        if (ranOriginal && RollAffliction(source, afflictions, ModifierMask.Disorienting, DisorientingChanceKey))
        {
            float duration = ResolvePlayerDebuffDuration(source.GetFloat(DisorientingDurationKey, DisorientingDefaultDuration), DisorientingDefaultDuration);
            CreatureAfflictionStatus.TryApplyControl(player, CreatureAfflictionStatus.DisorientingHash, duration);
        }
        if (ranOriginal && RollAffliction(source, afflictions, ModifierMask.Blinding, BlindingChanceKey))
        {
            float range = Mathf.Clamp(source.GetFloat(BlindingRangeKey, CreatureAfflictionStatus.DefaultSight), 1f, 64f);
            float duration = ResolvePlayerDebuffDuration(source.GetFloat(BlindingDurationKey, BlindingDefaultDuration), BlindingDefaultDuration);
            CreatureAfflictionStatus.TryApplyControl(player, CreatureAfflictionStatus.BlindingHash, duration, range);
        }

        if (RollAffliction(source, afflictions, ModifierMask.Exposed, ExposedChanceKey))
            TryApplyPlayerDebuff(source, player, ExposedPowerKey, ExposedDefaultPower, ExposedStatusHash,
                PlayerExposedPowerKey, PlayerExposedUntilKey, ExposedDurationKey, ExposedDefaultDuration,
                (state, value) => state.Exposed = value);
        if (RollAffliction(source, afflictions, ModifierMask.Weakened, WeakenedChanceKey))
            TryApplyPlayerDebuff(source, player, WeakenedPowerKey, WeakenedDefaultPower, WeakenedStatusHash,
                PlayerWeakenedPowerKey, PlayerWeakenedUntilKey, WeakenedDurationKey, WeakenedDefaultDuration,
                (state, value) => state.Weakened = value);
        if (RollAffliction(source, afflictions, ModifierMask.Withered, WitheredChanceKey))
            TryApplyPlayerDebuff(source, player, WitheredPowerKey, WitheredDefaultPower, WitheredStatusHash,
                PlayerWitheredPowerKey, PlayerWitheredUntilKey, WitheredDurationKey, WitheredDefaultDuration,
                (state, value) => state.Withered = value);
        if (RollAffliction(source, afflictions, ModifierMask.Crippling, CripplingChanceKey))
            TryApplySplitPlayerDebuff(source, player, CripplingPowerKey, CripplingDefaultPower, CripplingJumpPowerKey, CripplingDefaultPower, CripplingStatusHash,
                PlayerCripplingPowerKey, PlayerCripplingJumpPowerKey, PlayerCripplingUntilKey, CripplingDurationKey, CripplingDefaultDuration,
                (state, value) => state.Crippling = value, (state, value) => state.CripplingJump = value);
        if (RollAffliction(source, afflictions, ModifierMask.Disruptive, DisruptiveChanceKey))
            TryApplySplitPlayerDebuff(source, player, DisruptivePowerKey, DisruptiveDefaultPower, DisruptiveEitrPowerKey, DisruptiveDefaultEitrPower, DisruptiveStatusHash,
                PlayerDisruptivePowerKey, PlayerDisruptiveEitrPowerKey, PlayerDisruptiveUntilKey, DisruptiveDurationKey, DisruptiveDefaultDuration,
                (state, value) => state.Disruptive = value, (state, value) => state.DisruptiveEitr = value);
        if (RollAffliction(source, afflictions, ModifierMask.Corrosive, CorrosiveChanceKey))
            TryApplyCorrosive(source, player);
        if (RollAffliction(source, afflictions, ModifierMask.AdrenalineDrain, AdrenalineDrainChanceKey))
            TryDrainPlayerAdrenaline(source, player);
    }

    private static float GetResolvedOriginalPlayerHitDamage(Character target, HitData hit)
    {
        float directDamage = SanitizePositiveDamage(hit.GetTotalDamage());
        if (target is not Player ||
            !CurrentRpcDamageContext.DelayedDamageCaptured ||
            !ReferenceEquals(CurrentRpcDamageContext.Target, target) ||
            !ReferenceEquals(CurrentRpcDamageContext.Hit, hit))
        {
            return directDamage;
        }

        return directDamage + CurrentRpcDamageContext.ResolvedDelayedDamage;
    }

    private static float SanitizePositiveDamage(float damage)
    {
        return float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0f ? 0f : damage;
    }

    internal static bool AbsorbSoulboundTick(Character target, HitData hit) =>
        hit != null && IsVanillaDelayedDamageTick(target, hit) && CreatureSoulbound.Absorb(target);

    private static bool IsVanillaDelayedDamageTick(Character target, HitData hit)
    {
        return ReferenceEquals(CurrentDelayedDamageTickContext.Target, target) &&
               CurrentDelayedDamageTickContext.HitType == hit.m_hitType &&
               (hit.m_hitType == HitData.HitType.Poisoned ||
                hit.m_hitType == HitData.HitType.Burning);
    }

    // Both consumers credit real HP loss and accepted elemental applications, never automatic ticks.
    private static void RecordContribution(Character victim, HitData hit)
    {
        if (hit.m_attacker == ZDOID.None || victim.IsPlayer() || victim.IsTamed() || ZNet.instance == null)
            return;
        ZNetView? view = CreatureLevelManager.GetValidView(victim);
        if (view == null || !view.IsOwner()) return;
        ZDO zdo = view.GetZDO();
        bool karma = CreatureKarmaManager.IsKarmaSystemEnabled();
        bool gate = HasModifier(zdo, ModifierMask.Voidcaller) && zdo.GetBool(AppliedKey) &&
                    CreatureLevelManager.AllowsModifierEffects(victim);
        if (!karma && !gate) return;

        Character source = hit.GetAttacker();
        if (source == null || source == victim) return;
        bool player = source.IsPlayer();
        if (!player && (!karma || !source.IsTamed() && source.GetFaction() != Character.Faction.PlayerSpawned))
            return;

        long session = CreatureKarmaManager.GetContributionSession(ZNet.instance);
        long now = ZNet.instance.GetTime().Ticks;
        if (session == 0 || now <= 0) return;
        if (karma) CreatureKarmaManager.WriteContribution(zdo, session, now, hit.m_attacker, player);
        if (gate && player) CreatureVoidcaller.RecordAttack(zdo, session, now, hit.m_attacker);
    }

    internal static void RecordAcceptedStatusContribution(StatusEffect status, bool accepted)
    {
        if (accepted && status != null && status.m_character != null &&
            ReferenceEquals(CurrentRpcDamageContext.Target, status.m_character) &&
            CurrentRpcDamageContext.Hit is HitData hit && status.m_character.GetHealth() > 0f)
        {
            RecordContribution(status.m_character, hit);
        }
    }

    internal static void CaptureVampiricBeforeBlock(HitData hit)
    {
        ref RpcDamageContext context = ref CurrentRpcDamageContext;
        if (context.VampiricPower <= 0f || !ReferenceEquals(context.Hit, hit)) return;
        context.FireBeforeBlock = hit.m_damage.m_fire;
        context.PoisonBeforeBlock = hit.m_damage.m_poison;
    }

    internal static void CaptureVampiricBeforeResistance(HitData hit)
    {
        ref RpcDamageContext context = ref CurrentRpcDamageContext;
        if (context.VampiricPower <= 0f || !ReferenceEquals(context.Hit, hit)) return;
        context.FireBeforeResistance = hit.m_damage.m_fire;
        context.PoisonBeforeResistance = hit.m_damage.m_poison;
    }

    internal static void CaptureVampiricAfterResistance(HitData hit)
    {
        ref RpcDamageContext context = ref CurrentRpcDamageContext;
        if (context.VampiricPower <= 0f || !ReferenceEquals(context.Hit, hit)) return;
        // Use the resistance the game actually applied, before armor and conversion into DoT pools.
        // A partial block preserves the on-hit bonus; a completely blocked channel contributes zero.
        context.VampiricElementalDamage =
            OnHitDamage(context.FireBeforeBlock, context.FireBeforeResistance, hit.m_damage.m_fire) +
            OnHitDamage(context.PoisonBeforeBlock, context.PoisonBeforeResistance, hit.m_damage.m_poison);

        static float OnHitDamage(float beforeBlock, float beforeResistance, float afterResistance) =>
            beforeResistance > 0f ? SanitizePositiveDamage(beforeBlock * (afterResistance / beforeResistance)) : 0f;
    }

    internal static DelayedDamageTickScopeState BeginPoisonDamageTick(SE_Poison status)
    {
        DelayedDamageTickContext previous = CurrentDelayedDamageTickContext;
        Character? target = status?.m_character;
        CurrentDelayedDamageTickContext = new DelayedDamageTickContext
        {
            Target = target,
            HitType = HitData.HitType.Poisoned
        };
        return new DelayedDamageTickScopeState(previous);
    }

    internal static DelayedDamageTickScopeState BeginBurningDamageTick(SE_Burning status)
    {
        DelayedDamageTickContext previous = CurrentDelayedDamageTickContext;
        Character? target = status?.m_character;
        CurrentDelayedDamageTickContext = new DelayedDamageTickContext
        {
            Target = target,
            HitType = HitData.HitType.Burning
        };
        return new DelayedDamageTickScopeState(previous);
    }

    internal static void EndDelayedDamageTick(DelayedDamageTickScopeState state)
    {
        if (state.Changed)
        {
            CurrentDelayedDamageTickContext = state.Previous;
        }
    }

    internal static void ApplyPlayerHealingDebuff(Character character, ref float amount)
    {
        if (!CreatureLevelManager.IsLevelSystemEnabled() ||
            character is not Player player ||
            amount <= 0f ||
            !TryGetActivePlayerDebuffPower(player, WitheredStatusHash, PlayerWitheredPowerKey, PlayerWitheredUntilKey, state => state.Withered, WitheredDefaultPower, out float power))
        {
            return;
        }

        amount *= 1f - power;
    }

    internal static void RegisterStatusEffects(ObjectDB objectDb)
    {
        if (objectDb == null || objectDb.m_StatusEffects == null)
        {
            return;
        }

        RegisterPlayerDebuffStatusEffect(objectDb, CreatureAfflictionStatus.BlindingName, CreatureAfflictionStatus.BlindingHash,
            "$cm_modifier_blinding_name", "$cm_status_blinding_tooltip", "blinding", BlindingDefaultDuration);
        RegisterPlayerDebuffStatusEffect(objectDb, CreatureAfflictionStatus.DisorientingName, CreatureAfflictionStatus.DisorientingHash,
            "$cm_modifier_disorienting_name", "$cm_status_disorienting_tooltip", "disorienting", DisorientingDefaultDuration);
        RegisterPlayerDebuffStatusEffect(objectDb, ExposedStatusName, ExposedStatusHash, "$cm_modifier_exposed_name", "$cm_status_exposed_tooltip", "exposed", ExposedDefaultDuration);
        RegisterPlayerDebuffStatusEffect(objectDb, WeakenedStatusName, WeakenedStatusHash, "$cm_modifier_weakened_name", "$cm_status_weakened_tooltip", "weakened", WeakenedDefaultDuration);
        RegisterPlayerDebuffStatusEffect(objectDb, WitheredStatusName, WitheredStatusHash, "$cm_modifier_withered_name", "$cm_status_withered_tooltip", "withered", WitheredDefaultDuration);
        RegisterPlayerDebuffStatusEffect(objectDb, CripplingStatusName, CripplingStatusHash, "$cm_modifier_crippling_name", "$cm_status_crippling_tooltip", "crippling", CripplingDefaultDuration);
        RegisterPlayerDebuffStatusEffect(objectDb, DisruptiveStatusName, DisruptiveStatusHash, "$cm_modifier_disruptive_name", "$cm_status_disruptive_tooltip", "disruptive", DisruptiveDefaultDuration);
        RegisterPlayerDebuffStatusEffect(objectDb, AdrenalineDrainStatusName, AdrenalineDrainStatusHash, "$cm_modifier_adrenaline_drain_name", "$cm_status_adrenaline_drain_tooltip", "adrenalineDrain", AdrenalineDrainDefaultDuration);
        RegisterPlayerDebuffStatusEffect(objectDb, CorrosiveStatusName, CorrosiveStatusHash, "$cm_modifier_corrosive_name", "$cm_status_corrosive_tooltip", "corrosive", CorrosiveDefaultDuration);
    }

    private static void RegisterPlayerDebuffStatusEffect(ObjectDB objectDb, string internalName, int hash, string displayName, string tooltip, string modifier, float duration)
    {
        if (objectDb.GetStatusEffect(hash) != null)
        {
            return;
        }

        var status = ScriptableObject.CreateInstance<CreatureAfflictionStatus>();
        status.VisualKey = modifier;
        status.name = internalName;
        status.m_name = displayName;
        status.m_tooltip = tooltip;
        status.m_ttl = duration;
        status.m_icon = GetModifierIconSprite(modifier);
        objectDb.m_StatusEffects.Add(status);
    }

    internal static void SetConsoleAffliction(CreatureAfflictionStatus status, string name, bool active)
    {
        if (active && status.Corrosion is { } corrosion)
        {
            corrosion.WearBonus = CorrosiveDefaultPower;
            corrosion.PerSecond = DefaultCorrosionPerSecond;
        }
        // Only the ongoing gain penalty belongs to the status. The instant drain requires a hit.
        if (name == AdrenalineDrainStatusName)
        {
            status.m_adrenalineModifier = active ? -AdrenalineDrainDefaultGainReduction : 0f;
            return;
        }
        if (name is CreatureAfflictionStatus.DisorientingName or CreatureAfflictionStatus.BlindingName || ZNet.instance == null || ZDOMan.instance == null ||
            status.m_character is not Player player || !TryGetCharacterZdo(player, out ZDO zdo) || !player.m_nview.IsOwner())
            return;

        SyncConsoleDebuff(zdo, name, active);
        if (active) WakePlayerControlDebuffUpdate(player.GetInstanceID(), status.NameHash());
    }

    private static void SyncConsoleDebuff(ZDO zdo, string name, bool active)
    {
        // Damage can resolve on a different owner. Keep the same synchronized powers as in combat.
        (string powerKey, string untilKey, float power, string? secondaryKey) = name switch
        {
            ExposedStatusName => (PlayerExposedPowerKey, PlayerExposedUntilKey, ExposedDefaultPower, null),
            WeakenedStatusName => (PlayerWeakenedPowerKey, PlayerWeakenedUntilKey, WeakenedDefaultPower, null),
            WitheredStatusName => (PlayerWitheredPowerKey, PlayerWitheredUntilKey, WitheredDefaultPower, null),
            CripplingStatusName => (PlayerCripplingPowerKey, PlayerCripplingUntilKey, CripplingDefaultPower, PlayerCripplingJumpPowerKey),
            DisruptiveStatusName => (PlayerDisruptivePowerKey, PlayerDisruptiveUntilKey, DisruptiveDefaultPower, PlayerDisruptiveEitrPowerKey),
            CorrosiveStatusName => (PlayerCorrosivePowerKey, PlayerCorrosiveUntilKey, CorrosiveDefaultPower, PlayerCorrosionPerSecondKey),
            _ => default
        };
        if (untilKey == null) return;
        if (active)
            WritePlayerDebuff(zdo, powerKey, untilKey, power, float.MaxValue, secondaryKey, name switch
            {
                DisruptiveStatusName => DisruptiveDefaultEitrPower,
                CorrosiveStatusName => DefaultCorrosionPerSecond,
                _ => power
            });
        else if (zdo.GetFloat(untilKey, 0f) == float.MaxValue)
            // Leave any newer combat timer untouched when the test instance is removed.
            zdo.Set(untilKey, 0f);
    }

    private static void ApplyPlayerIncomingDebuffs(Player player, HitData hit)
    {
        if (hit.GetTotalDamage() <= 0f ||
            !TryGetActivePlayerDebuffPower(player, ExposedStatusHash, PlayerExposedPowerKey, PlayerExposedUntilKey, state => state.Exposed, ExposedDefaultPower, out float power))
        {
            return;
        }

        hit.m_damage.Modify(1f + power);
    }

    private static void ApplyPlayerOutgoingDebuffs(Player player, HitData hit)
    {
        if (hit.GetTotalDamage() <= 0f ||
            !TryGetActivePlayerDebuffPower(player, WeakenedStatusHash, PlayerWeakenedPowerKey, PlayerWeakenedUntilKey, state => state.Weakened, WeakenedDefaultPower, out float power))
        {
            return;
        }

        hit.m_damage.Modify(1f - power);
    }

    internal static bool ShouldUpdatePlayerControlDebuffs(Player player)
    {
        if (player == null ||
            player.m_nview == null ||
            !player.m_nview.IsValid() ||
            !player.m_nview.IsOwner())
        {
            return false;
        }

        int id = player.GetInstanceID();
        if (ActivePlayerRuntimeDebuffs.ContainsKey(id) || PlayerControlDebuffWakeIds.Contains(id))
        {
            return true;
        }

        float now = Time.unscaledTime;
        if (NextInactivePlayerDebuffProbeTimes.TryGetValue(id, out float nextProbe) && now < nextProbe)
        {
            return false;
        }

        NextInactivePlayerDebuffProbeTimes[id] = now + InactivePlayerDebuffProbeInterval;
        return true;
    }

    internal static void UpdatePlayerControlDebuffs(Player player)
    {
        if (player == null)
        {
            return;
        }

        int id = player.GetInstanceID();
        if (!CreatureLevelManager.IsLevelSystemEnabled() || !TryGetActivePlayerDebuffPowers(
            player,
            CripplingStatusHash,
            PlayerCripplingPowerKey,
            PlayerCripplingJumpPowerKey,
            PlayerCripplingUntilKey,
            state => state.Crippling,
            state => state.CripplingJump,
            CripplingDefaultPower,
            CripplingDefaultPower,
            out float cripplingMovement,
            out float cripplingJump))
        {
            if (ActivePlayerRuntimeDebuffs.TryGetValue(id, out var previous))
            {
                RestoreCrippling(player, previous);
                ActivePlayerRuntimeDebuffs.Remove(id);
            }
            PlayerControlDebuffWakeIds.Remove(id);
            NextInactivePlayerDebuffProbeTimes[id] = Time.unscaledTime + InactivePlayerDebuffProbeInterval;
            return;
        }

        if (!ActivePlayerRuntimeDebuffs.TryGetValue(id, out PlayerRuntimeDebuffs runtime))
        {
            runtime = new PlayerRuntimeDebuffs();
            ActivePlayerRuntimeDebuffs[id] = runtime;
        }

        ApplyCrippling(player, runtime, cripplingMovement, cripplingJump);
    }

    private static void ApplyCrippling(Player player, PlayerRuntimeDebuffs runtime, float movementPower, float jumpPower)
    {
        movementPower = Mathf.Clamp01(movementPower);
        jumpPower = Mathf.Clamp01(jumpPower);
        if (runtime.MovementApplied &&
            Mathf.Approximately(runtime.MovementPower, movementPower) &&
            Mathf.Approximately(runtime.JumpPower, jumpPower))
        {
            return;
        }

        RestoreCrippling(player, runtime);
        runtime.OriginalCrouchSpeed = player.m_crouchSpeed;
        runtime.OriginalWalkSpeed = player.m_walkSpeed;
        runtime.OriginalSpeed = player.m_speed;
        runtime.OriginalRunSpeed = player.m_runSpeed;
        runtime.OriginalJumpForce = player.m_jumpForce;
        runtime.OriginalJumpForceForward = player.m_jumpForceForward;
        runtime.MovementPower = movementPower;
        runtime.JumpPower = jumpPower;
        runtime.MovementApplied = true;

        float movementMultiplier = 1f - movementPower;
        player.m_crouchSpeed *= movementMultiplier;
        player.m_walkSpeed *= movementMultiplier;
        player.m_speed *= movementMultiplier;
        player.m_runSpeed *= movementMultiplier;
        float jumpMultiplier = 1f - jumpPower;
        player.m_jumpForce *= jumpMultiplier;
        player.m_jumpForceForward *= jumpMultiplier;
        runtime.AppliedCrouchSpeed = player.m_crouchSpeed;
        runtime.AppliedWalkSpeed = player.m_walkSpeed;
        runtime.AppliedSpeed = player.m_speed;
        runtime.AppliedRunSpeed = player.m_runSpeed;
        runtime.AppliedJumpForce = player.m_jumpForce;
        runtime.AppliedJumpForceForward = player.m_jumpForceForward;
    }

    private static void RestoreCrippling(Player player, PlayerRuntimeDebuffs runtime)
    {
        if (!runtime.MovementApplied)
        {
            return;
        }

        RestoreCripplingValue(ref player.m_crouchSpeed, runtime.AppliedCrouchSpeed, runtime.OriginalCrouchSpeed);
        RestoreCripplingValue(ref player.m_walkSpeed, runtime.AppliedWalkSpeed, runtime.OriginalWalkSpeed);
        RestoreCripplingValue(ref player.m_speed, runtime.AppliedSpeed, runtime.OriginalSpeed);
        RestoreCripplingValue(ref player.m_runSpeed, runtime.AppliedRunSpeed, runtime.OriginalRunSpeed);
        RestoreCripplingValue(ref player.m_jumpForce, runtime.AppliedJumpForce, runtime.OriginalJumpForce);
        RestoreCripplingValue(
            ref player.m_jumpForceForward,
            runtime.AppliedJumpForceForward,
            runtime.OriginalJumpForceForward);

        runtime.MovementApplied = false;
        runtime.MovementPower = 0f;
        runtime.JumpPower = 0f;
    }

    private static void RestoreCripplingValue(ref float current, float applied, float original)
    {
        if (Mathf.Approximately(current, applied))
        {
            current = original;
        }
    }

    internal static void ApplyDisruptiveCost(Player player, ref float cost, bool eitr)
    {
        // A cleared status must stop charging immediately, even if its ZDO timer is still live.
        if (!(cost > 0f) || player.GetSEMan()?.HaveStatusEffect(DisruptiveStatusHash) != true ||
            !CreatureLevelManager.IsLevelSystemEnabled() || CreatureLevelManager.GetValidView(player)?.IsOwner() != true)
            return;

        if (TryGetActivePlayerDebuffPowers(player, DisruptiveStatusHash,
                PlayerDisruptivePowerKey, PlayerDisruptiveEitrPowerKey, PlayerDisruptiveUntilKey,
                state => state.Disruptive, state => state.DisruptiveEitr,
                DisruptiveDefaultPower, DisruptiveDefaultEitrPower, out float staminaPower, out float eitrPower))
        {
            cost *= 1f + (eitr ? eitrPower : staminaPower);
        }
    }

    private static bool TryApplyCorrosive(ZDO source, Player player)
    {
        float bonus = ClampBonus(source.GetFloat(CorrosivePowerKey, CorrosiveDefaultPower));
        float rate = Mathf.Clamp01(source.GetFloat(CorrosionPerSecondKey, DefaultCorrosionPerSecond));
        if (bonus <= 0f && rate <= 0f) return false;

        SEMan statuses = player.GetSEMan();
        // Vanilla resets the existing status clock and returns null on a refresh.
        StatusEffect granted = statuses.AddStatusEffect(CorrosiveStatusHash, true);
        if ((granted ?? statuses.GetStatusEffect(CorrosiveStatusHash)) is not CreatureAfflictionStatus
            { Corrosion: { } corrosion, m_ttl: > 0f } effect) return false;

        if (granted != null)
        {
            effect.m_ttl = ResolvePlayerDebuffDuration(source.GetFloat(CorrosiveDurationKey, CorrosiveDefaultDuration), CorrosiveDefaultDuration);
            corrosion.WearBonus = bonus;
            corrosion.PerSecond = rate;
        }

        StorePlayerDebuff(player, PlayerCorrosivePowerKey, PlayerCorrosiveUntilKey, corrosion.WearBonus,
            effect.m_ttl, PlayerCorrosionPerSecondKey, corrosion.PerSecond);
        return true;
    }

    private static bool TryDrainPlayerAdrenaline(ZDO zdo, Player player)
    {
        float power = Mathf.Clamp01(zdo.GetFloat(AdrenalineDrainPowerKey, AdrenalineDrainDefaultPower));
        float amount = Mathf.Max(0f, player.GetAdrenaline()) * power;
        if (amount > 0f)
        {
            player.AddAdrenaline(-amount);
        }

        float gainReduction = Mathf.Clamp01(zdo.GetFloat(AdrenalineDrainGainReductionKey, AdrenalineDrainDefaultGainReduction));
        float duration = ResolvePlayerDebuffDuration(zdo.GetFloat(AdrenalineDrainDurationKey, AdrenalineDrainDefaultDuration), AdrenalineDrainDefaultDuration);
        if (gainReduction <= 0f)
        {
            if (amount > 0f && ReferenceEquals(player, Player.m_localPlayer))
                CreatureAfflictionVisual.PlayDrainPulse(player);
            return amount > 0f;
        }

        if (TryGrantDebuff(player, AdrenalineDrainStatusHash, duration) is not { } status)
            return amount > 0f;
        status.m_adrenalineModifier = -gainReduction;
        return true;
    }

    private static CreatureAfflictionStatus? TryGrantDebuff(Player player, int hash, float duration)
    {
        SEMan statuses = player.GetSEMan();
        // On a refresh SEMan resets the existing instance and returns null.
        var granted = statuses.AddStatusEffect(hash, true) ?? statuses.GetStatusEffect(hash);
        if (granted is not CreatureAfflictionStatus { IsConsoleGrant: false } effect) return null;
        effect.m_ttl = duration;
        return effect;
    }

    // Use the destination key for both the original hit and later reads from the player's ZDO.
    private static float ClampPlayerDebuff(string playerPowerKey, float value) =>
        playerPowerKey is PlayerExposedPowerKey or PlayerDisruptivePowerKey or PlayerDisruptiveEitrPowerKey or PlayerCorrosivePowerKey
            ? ClampBonus(value)
            : Mathf.Clamp01(value);

    private static bool TryApplyPlayerDebuff(
        ZDO zdo,
        Player player,
        string powerKey,
        float fallbackPower,
        int statusHash,
        string playerPowerKey,
        string playerUntilKey,
        string durationKey,
        float fallbackDuration,
        Action<PlayerDebuffPowers, float> powerSetter)
    {
        float power = ClampPlayerDebuff(playerPowerKey, zdo.GetFloat(powerKey, fallbackPower));
        if (power <= 0f)
        {
            return false;
        }

        float duration = ResolvePlayerDebuffDuration(zdo.GetFloat(durationKey, fallbackDuration), fallbackDuration);
        if (TryGrantDebuff(player, statusHash, duration) is null) return false;
        int id = player.GetInstanceID();
        WakePlayerControlDebuffUpdate(id, statusHash);
        if (!ActivePlayerDebuffs.TryGetValue(id, out PlayerDebuffPowers state))
        {
            state = new PlayerDebuffPowers();
            ActivePlayerDebuffs[id] = state;
        }

        powerSetter(state, power);
        StorePlayerDebuff(player, playerPowerKey, playerUntilKey, power, duration);
        return true;
    }

    private static bool TryApplySplitPlayerDebuff(
        ZDO zdo,
        Player player,
        string primaryPowerKey,
        float fallbackPrimaryPower,
        string secondaryPowerKey,
        float fallbackSecondaryPower,
        int statusHash,
        string playerPrimaryPowerKey,
        string playerSecondaryPowerKey,
        string playerUntilKey,
        string durationKey,
        float fallbackDuration,
        Action<PlayerDebuffPowers, float> primarySetter,
        Action<PlayerDebuffPowers, float> secondarySetter)
    {
        float primaryPower = ClampPlayerDebuff(playerPrimaryPowerKey, zdo.GetFloat(primaryPowerKey, fallbackPrimaryPower));
        float secondaryPower = ClampPlayerDebuff(playerSecondaryPowerKey, zdo.GetFloat(secondaryPowerKey, fallbackSecondaryPower));
        if (primaryPower <= 0f && secondaryPower <= 0f)
        {
            return false;
        }

        float duration = ResolvePlayerDebuffDuration(zdo.GetFloat(durationKey, fallbackDuration), fallbackDuration);
        if (TryGrantDebuff(player, statusHash, duration) is null) return false;
        int id = player.GetInstanceID();
        WakePlayerControlDebuffUpdate(id, statusHash);
        if (!ActivePlayerDebuffs.TryGetValue(id, out PlayerDebuffPowers state))
        {
            state = new PlayerDebuffPowers();
            ActivePlayerDebuffs[id] = state;
        }

        primarySetter(state, primaryPower);
        secondarySetter(state, secondaryPower);
        StorePlayerDebuff(player, playerPrimaryPowerKey, playerUntilKey, primaryPower, duration, playerSecondaryPowerKey, secondaryPower);
        return true;
    }

    private static void WakePlayerControlDebuffUpdate(int playerId, int statusHash)
    {
        if (statusHash != CripplingStatusHash)
        {
            return;
        }

        PlayerControlDebuffWakeIds.Add(playerId);
        NextInactivePlayerDebuffProbeTimes.Remove(playerId);
    }

    private static bool TryGetProcModifierState(Character character, ModifierMask modifier, string chanceKey, out ZDO zdo, out float chance)
    {
        zdo = null!;
        chance = 0f;
        if (!TryGetZdo(character, out zdo) ||
            !HasModifier(zdo, modifier) ||
            !CreatureLevelManager.AllowsModifierEffects(character))
        {
            return false;
        }

        chance = ClampChance(zdo.GetFloat(chanceKey, 0f));
        return chance > 0f;
    }

    private static bool TryGetActivePlayerDebuffPower(Player player, int statusHash, string powerKey, string untilKey, Func<PlayerDebuffPowers, float> selector, float fallbackPower, out float power)
    {
        power = 0f;
        if (TryGetStoredPlayerDebuff(player, powerKey, untilKey, out power))
        {
            return true;
        }

        SEMan seMan = player.GetSEMan();
        if (seMan == null || !seMan.HaveStatusEffect(statusHash))
        {
            return false;
        }

        if (!ActivePlayerDebuffs.TryGetValue(player.GetInstanceID(), out PlayerDebuffPowers state))
        {
            power = fallbackPower;
            return power > 0f;
        }

        power = ClampPlayerDebuff(powerKey, selector(state));
        if (power <= 0f)
        {
            power = fallbackPower;
        }

        return power > 0f;
    }

    private static bool TryGetActivePlayerDebuffPowers(
        Player player,
        int statusHash,
        string primaryPowerKey,
        string secondaryPowerKey,
        string untilKey,
        Func<PlayerDebuffPowers, float> primarySelector,
        Func<PlayerDebuffPowers, float> secondarySelector,
        float fallbackPrimaryPower,
        float fallbackSecondaryPower,
        out float primaryPower,
        out float secondaryPower)
    {
        primaryPower = 0f;
        secondaryPower = 0f;
        if (TryGetStoredPlayerDebuffState(player, untilKey, out ZDO zdo))
        {
            primaryPower = ClampPlayerDebuff(primaryPowerKey, zdo.GetFloat(primaryPowerKey, fallbackPrimaryPower));
            secondaryPower = ClampPlayerDebuff(secondaryPowerKey, zdo.GetFloat(secondaryPowerKey, fallbackSecondaryPower));
            return primaryPower > 0f || secondaryPower > 0f;
        }

        SEMan seMan = player.GetSEMan();
        if (seMan == null || !seMan.HaveStatusEffect(statusHash))
        {
            return false;
        }

        if (!ActivePlayerDebuffs.TryGetValue(player.GetInstanceID(), out PlayerDebuffPowers state))
        {
            primaryPower = fallbackPrimaryPower;
            secondaryPower = fallbackSecondaryPower;
            return primaryPower > 0f || secondaryPower > 0f;
        }

        primaryPower = ClampPlayerDebuff(primaryPowerKey, primarySelector(state));
        secondaryPower = ClampPlayerDebuff(secondaryPowerKey, secondarySelector(state));
        return primaryPower > 0f || secondaryPower > 0f;
    }

    private static void StorePlayerDebuff(
        Player player,
        string powerKey,
        string untilKey,
        float power,
        float duration,
        string? secondaryPowerKey = null,
        float secondaryPower = 0f)
    {
        ZNetView? nview = player.m_nview;
        if (nview == null || !nview.IsValid())
        {
            return;
        }

        ZDO zdo = nview.GetZDO();
        if (zdo == null)
        {
            return;
        }

        WritePlayerDebuff(zdo, powerKey, untilKey, power, GetNetworkTimeSeconds() + Mathf.Max(0.1f, duration),
            secondaryPowerKey, secondaryPower);
    }

    private static void WritePlayerDebuff(ZDO zdo, string powerKey, string untilKey, float power, float until,
        string? secondaryPowerKey, float secondaryPower)
    {
        zdo.Set(powerKey, ClampPlayerDebuff(powerKey, power));
        if (secondaryPowerKey != null)
        {
            zdo.Set(secondaryPowerKey, ClampPlayerDebuff(secondaryPowerKey, secondaryPower));
        }

        zdo.Set(untilKey, until);
    }

    private static bool TryGetStoredPlayerDebuff(Player player, string powerKey, string untilKey, out float power)
    {
        power = 0f;
        if (!TryGetStoredPlayerDebuffState(player, untilKey, out ZDO zdo))
        {
            return false;
        }

        power = ClampPlayerDebuff(powerKey, zdo.GetFloat(powerKey, 0f));
        return power > 0f;
    }

    private static bool TryGetStoredPlayerDebuffState(Player player, string untilKey, out ZDO zdo)
    {
        zdo = null!;
        ZNetView? nview = player.m_nview;
        if (nview == null || !nview.IsValid())
        {
            return false;
        }

        zdo = nview.GetZDO();
        return zdo != null && zdo.GetFloat(untilKey, 0f) > GetNetworkTimeSeconds();
    }

    private static float GetNetworkTimeSeconds()
    {
        return ZNet.instance != null ? (float)ZNet.instance.GetTimeSeconds() : Time.time;
    }

    private static double GetNetworkTimeSecondsDouble()
    {
        return ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : Time.time;
    }

    internal static float ResolveFinalDeathwardDamage(Character target, HitData hit, float finalDamage)
    {
        if (target == null ||
            hit == null ||
            finalDamage <= 0.1f ||
            float.IsNaN(finalDamage) ||
            float.IsInfinity(finalDamage))
        {
            return finalDamage;
        }

        HitData.DamageTypes originalDamage = hit.m_damage;
        float originalHealth = float.NaN;
        ZDO? committedZdo = null;
        int originalActivationCount = 0;
        float originalNextReadyTime = 0f;
        bool commitStarted = false;
        try
        {
            ZNetView? nview = target.m_nview;
            if (nview != null && nview.IsValid() && !nview.IsOwner())
            {
                return finalDamage;
            }

            if (!TryGetDeathwardHealth(target, out float healthRatio))
            {
                return finalDamage;
            }

            float currentHealth = target.GetHealth();
            float maxHealth = target.GetMaxHealth();
            if (target.InGodMode() ||
                target.InGhostMode() ||
                currentHealth <= 0f ||
                float.IsNaN(currentHealth) ||
                float.IsInfinity(currentHealth) ||
                maxHealth <= 0f ||
                float.IsNaN(maxHealth) ||
                float.IsInfinity(maxHealth) ||
                currentHealth - finalDamage > 0f)
            {
                return finalDamage;
            }

            if (!TryGetZdo(target, out ZDO zdo))
            {
                return finalDamage;
            }

            originalActivationCount = zdo.GetInt(DeathwardActivationCountKey, 0);
            int activationCount = Math.Max(0, originalActivationCount);
            int maxActivations = ResolveDeathwardMaxActivations(zdo.GetInt(DeathwardMaxActivationsKey, DeathwardDefaultMaxActivations));
            if (activationCount >= maxActivations)
            {
                return finalDamage;
            }

            float cooldown = ResolveDeathwardCooldown(zdo.GetFloat(DeathwardCooldownKey, DeathwardDefaultCooldown));
            originalHealth = currentHealth;
            committedZdo = zdo;
            originalNextReadyTime = zdo.GetFloat(DeathwardNextReadyTimeKey, 0f);
            commitStarted = true;
            zdo.Set(DeathwardActivationCountKey, activationCount + 1);
            zdo.Set(DeathwardNextReadyTimeKey, GetNetworkTimeSeconds() + cooldown);
            InvalidateModifierHudState(target);
            hit.m_damage.Modify(0f);
            CreaturePovCompatibility.SetFinalHealth(target, Mathf.Max(1f, maxHealth * healthRatio));
            FinalDeathwardConsumedHits.Add(hit);
            PlayDeathwardTriggerEffects(zdo, target.GetCenterPoint());
            return 0f;
        }
        catch (Exception exception)
        {
            FinalDeathwardConsumedHits.Remove(hit);
            if (commitStarted)
            {
                TryRollbackDeathwardCommit(
                    target,
                    hit,
                    originalDamage,
                    originalHealth,
                    committedZdo,
                    originalActivationCount,
                    originalNextReadyTime);
            }

            ReportDeathwardRuntimeFailure(exception);
            return finalDamage;
        }
    }

    private static void TryRollbackDeathwardCommit(
        Character target,
        HitData hit,
        HitData.DamageTypes originalDamage,
        float originalHealth,
        ZDO? zdo,
        int originalActivationCount,
        float originalNextReadyTime)
    {
        try
        {
            hit.m_damage = originalDamage;
        }
        catch
        {
            // Best-effort rollback only; the original damage flow must continue.
        }

        try
        {
            if (!float.IsNaN(originalHealth) && !float.IsInfinity(originalHealth))
            {
                CreaturePovCompatibility.SetFinalHealth(target, originalHealth);
            }
        }
        catch
        {
            // Best-effort rollback only; the original damage flow must continue.
        }

        try
        {
            if (zdo != null)
            {
                zdo.Set(DeathwardActivationCountKey, originalActivationCount);
                zdo.Set(DeathwardNextReadyTimeKey, originalNextReadyTime);
                InvalidateModifierHudState(target);
            }
        }
        catch
        {
            // Best-effort rollback only; the original damage flow must continue.
        }
    }

    private static void ReportDeathwardRuntimeFailure(Exception exception)
    {
        if (DeathwardRuntimeFailureReported)
        {
            return;
        }

        DeathwardRuntimeFailureReported = true;
        try
        {
            CreatureManagerPlugin.Log.LogWarning(
                $"[Deathward] final-damage evaluation failed open; {exception.GetType().Name}: {exception.Message}");
        }
        catch
        {
            // Deathward safeguards must never interfere with combat.
        }
    }

    internal static void UpdatePassiveModifiers(Character character)
    {
        if (!CreatureLevelManager.IsLevelSystemEnabled() || character == null || character.IsPlayer())
        {
            return;
        }

        if (!TryGetZdo(character, out ZDO zdo) || !zdo.GetBool(AppliedKey, false))
        {
            UntrackRuntimeModifiers(character);
            return;
        }

        ZNetView? nview = character.m_nview;
        if (nview == null || !nview.IsValid() || !nview.IsOwner())
        {
            return;
        }

        ApplyRuntimeModifierStats(character, zdo);
        if (!CreatureLevelManager.AllowsModifierEffects(character))
        {
            return;
        }

        float now = Time.time;
        ModifierMask mask = GetStoredModifierMask(zdo);
        PassiveModifierSchedule schedule = GetPassiveModifierSchedule(character, zdo, now);
        if (HasModifier(mask, ModifierMask.Voidcaller) && now >= schedule.NextVoidcaller)
        {
            schedule.NextVoidcaller = now + CreatureVoidcaller.TryStart(character, zdo);
        }
        if (HasModifier(mask, ModifierMask.ToxicAura) && now >= schedule.NextToxicAura)
        {
            schedule.NextToxicAura = now + CreatureToxicAura.TickInterval;
            if (TryGetToxicAuraPower(character, out float poisonPower))
            {
                CreatureToxicAura.ApplyPoison(character, poisonPower);
            }
        }
        if (HasModifier(mask, ModifierMask.Regenerating) &&
            zdo.GetFloat(RegeneratingPowerKey, 0f) > 0f &&
            now >= schedule.NextRegeneration)
        {
            schedule.NextRegeneration = now + 1f;
            float regen = character.GetMaxHealth() *
                          Mathf.Clamp01(zdo.GetFloat(RegeneratingPowerKey, RegeneratingDefaultPower));
            float cap = ResolveRegeneratingHealthPerSecondCap(
                zdo.GetFloat(
                    RegeneratingHealthPerSecondCapKey,
                    RegeneratingDefaultHealthPerSecondCap));
            if (cap > 0f)
            {
                regen = Mathf.Min(regen, cap);
            }

            if (regen > 0f)
            {
                float beforeHeal = character.GetHealth();
                character.Heal(regen, false);
                if (character.GetHealth() > beforeHeal)
                    CreatureCombatEffects.EmitOwned(CreatureModifierFx.Stage.Regenerating, zdo, character.GetCenterPoint());
            }
        }

        if (HasModifier(mask, ModifierMask.Chameleon) &&
            now >= schedule.NextChameleon)
        {
            UpdateChameleon(character, zdo, now, schedule);
        }

        if (HasModifier(mask, ModifierMask.Blamer) &&
            now >= schedule.NextBlamer)
        {
            UpdateBlamer(character, zdo, now, schedule);
        }

        TrackRuntimeModifiers(character, zdo);
    }

    private static void InitializeChameleonState(Character character, ZDO zdo)
    {
        ChameleonDamageType selected = SelectChameleonDamageType(character, ChameleonDamageType.None);
        zdo.Set(ChameleonTypeKey, (int)selected);
        float interval = ResolveChameleonInterval(zdo.GetFloat(ChameleonIntervalKey, ChameleonDefaultInterval));
        GetPassiveModifierSchedule(character, zdo, Time.time).NextChameleon = Time.time + interval;
    }

    private static void UpdateChameleon(
        Character character,
        ZDO zdo,
        float now,
        PassiveModifierSchedule schedule)
    {
        float interval = ResolveChameleonInterval(zdo.GetFloat(ChameleonIntervalKey, ChameleonDefaultInterval));
        schedule.NextChameleon = now + interval;
        BaseAI? baseAI = character.GetBaseAI();
        if (baseAI == null || !baseAI.IsAlerted())
        {
            return;
        }

        ChameleonDamageType current = GetChameleonDamageType(zdo);
        ChameleonDamageType selected = SelectChameleonDamageType(character, current);
        if (selected != current)
        {
            zdo.Set(ChameleonTypeKey, (int)selected);
            InvalidateModifierHudState(character);
        }
    }

    private static void UpdateBlamer(
        Character character,
        ZDO zdo,
        float now,
        PassiveModifierSchedule schedule)
    {
        schedule.NextBlamer = now + BlamerTickInterval;
        if (character.IsTamed() ||
            CreatureKarmaManager.IsKarmaSummonedCreature(character) ||
            character.GetBaseAI() is not MonsterAI monsterAI ||
            !IsBlamerFleeTargetValid(character, monsterAI, zdo))
        {
            SetBlamerActive(character, zdo, false);
            return;
        }

        float karmaPerSecond = ResolveBlamerKarmaPerSecond(zdo.GetFloat(BlamerKarmaPerSecondKey, BlamerDefaultKarmaPerSecond));
        float cap = ResolveBlamerMaxKarmaGain(zdo.GetFloat(BlamerMaxKarmaGainKey, BlamerDefaultMaxKarmaGain));
        float accumulated = GetBlamerAccumulatedKarma(zdo);
        float amount = cap > 0f ? Mathf.Min(karmaPerSecond, Mathf.Max(0f, cap - accumulated)) : karmaPerSecond;
        if (amount <= 0f)
        {
            if (cap > 0f && accumulated >= cap)
            {
                ExhaustBlamer(character, zdo);
            }
            else
            {
                SetBlamerActive(character, zdo, false);
            }

            return;
        }

        // Flee behavior and its HUD marker describe the creature's current state. They must
        // not depend on a round trip to the authoritative Karma server.
        SetBlamerActive(character, zdo, true);
        BlamerKarmaAddResult addResult = TryAddBlamerKarma(character, zdo, amount, out float confirmedAccumulated);
        if (addResult == BlamerKarmaAddResult.Failed)
        {
            return;
        }

        if (addResult == BlamerKarmaAddResult.Pending)
        {
            return;
        }

        if (addResult == BlamerKarmaAddResult.Saturated)
        {
            schedule.NextBlamer = now + BlamerSaturatedRetryInterval;
            SetBlamerActive(character, zdo, false);
            return;
        }

        CommitBlamerKarma(character, zdo, confirmedAccumulated, true);
    }

    private static BlamerKarmaAddResult TryAddBlamerKarma(
        Character character,
        ZDO zdo,
        float amount,
        out float confirmedAccumulated)
    {
        float current = GetBlamerAccumulatedKarma(zdo);
        confirmedAccumulated = current;
        if (ZNet.instance == null)
        {
            switch (CreatureKarmaManager.TryAddBlamerKarma(character.transform.position, amount))
            {
                case CreatureKarmaManager.KarmaAddResult.Added:
                    confirmedAccumulated = current + amount;
                    return BlamerKarmaAddResult.Added;
                case CreatureKarmaManager.KarmaAddResult.Saturated:
                    return BlamerKarmaAddResult.Saturated;
                default:
                    return BlamerKarmaAddResult.Failed;
            }
        }

        if (ZNet.instance.IsServer())
        {
            BlamerKarmaAddResult result = TryGrantServerBlamerKarma(
                zdo,
                out confirmedAccumulated,
                out ServerBlamerKarmaState state);
            state.RequestOwner = zdo.GetOwner();
            state.HasCachedResponse = false;
            return result == BlamerKarmaAddResult.Added || confirmedAccumulated > current
                ? BlamerKarmaAddResult.Added
                : result;
        }

        ZNetView? nview = character.m_nview;
        if (nview == null ||
            !nview.IsValid() ||
            !nview.IsOwner() ||
            ZRoutedRpc.instance == null)
        {
            return BlamerKarmaAddResult.Failed;
        }

        if (character.GetBaseAI() is not MonsterAI monsterAI ||
            TryGetMonsterAiTarget(monsterAI) is not Player target ||
            target.IsDead())
        {
            return BlamerKarmaAddResult.Failed;
        }

        ZDOID targetId = target.GetZDOID();
        if (targetId == ZDOID.None)
        {
            return BlamerKarmaAddResult.Failed;
        }

        int characterId = character.GetInstanceID();
        float now = Time.unscaledTime;
        if (PendingBlamerKarmaRequests.TryGetValue(characterId, out PendingBlamerKarmaRequest pending))
        {
            if (pending.TargetId != targetId)
            {
                PendingBlamerKarmaRequests.Remove(characterId);
            }
            else
            {
                if (now - pending.SentAt < BlamerKarmaRequestTimeout)
                {
                    return BlamerKarmaAddResult.Pending;
                }

                pending.SentAt = now;
                return SendBlamerKarmaRequest(zdo.m_uid, pending)
                    ? BlamerKarmaAddResult.Pending
                    : BlamerKarmaAddResult.Failed;
            }
        }

        long requestId = unchecked(++NextBlamerKarmaRequestId);
        if (requestId <= 0)
        {
            requestId = NextBlamerKarmaRequestId = 1;
        }

        PendingBlamerKarmaRequests[characterId] = new PendingBlamerKarmaRequest
        {
            RequestId = requestId,
            SentAt = now,
            TargetId = targetId
        };

        return SendBlamerKarmaRequest(zdo.m_uid, PendingBlamerKarmaRequests[characterId])
            ? BlamerKarmaAddResult.Pending
            : BlamerKarmaAddResult.Failed;
    }

    private static bool SendBlamerKarmaRequest(ZDOID creatureId, PendingBlamerKarmaRequest pending)
    {
        if (creatureId == ZDOID.None || ZRoutedRpc.instance == null)
        {
            return false;
        }

        try
        {
            ZPackage package = new();
            package.Write(creatureId);
            package.Write(pending.RequestId);
            package.Write(pending.TargetId);
            ZRoutedRpc.instance.InvokeRoutedRPC(
                ZRoutedRpc.instance.GetServerPeerID(),
                BlamerKarmaRequestRpc,
                package);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void RPC_BlamerKarmaRequest(
        long sender,
        ZPackage package)
    {
        if (ZNet.instance == null ||
            !ZNet.instance.IsServer() ||
            ZDOMan.instance == null ||
            ZRoutedRpc.instance == null)
        {
            return;
        }

        ZDOID creatureId;
        long requestId;
        ZDOID targetId;
        try
        {
            creatureId = package.ReadZDOID();
            requestId = package.ReadLong();
            targetId = package.ReadZDOID();
        }
        catch
        {
            return;
        }

        if (creatureId == ZDOID.None || requestId <= 0)
        {
            return;
        }

        ZDO zdo = ZDOMan.instance.GetZDO(creatureId);
        if (zdo == null)
        {
            SendBlamerKarmaResponse(sender, creatureId, requestId, BlamerKarmaAddResult.Failed, 0f);
            return;
        }

        BlamerKarmaAddResult result = BlamerKarmaAddResult.Failed;
        float observed = GetBlamerAccumulatedKarma(zdo);

        if (zdo.GetOwner() != sender)
        {
            LogBlamerRequestRejection(
                zdo,
                sender,
                $"ZDO owner {zdo.GetOwner()} does not match the request sender");
            SendBlamerKarmaResponse(
                sender,
                creatureId,
                requestId,
                BlamerKarmaAddResult.Failed,
                Mathf.Max(0f, observed));
            return;
        }

        ServerBlamerKarmaState state = GetServerBlamerKarmaState(zdo);
        if (state.RequestOwner != sender)
        {
            state.RequestOwner = sender;
            state.HasCachedResponse = false;
        }

        if (state.HasCachedResponse && state.LastRequestId == requestId)
        {
            SendBlamerKarmaResponse(
                sender,
                creatureId,
                requestId,
                state.LastResult,
                state.LastResponseAccumulated);
            return;
        }

        if (state.HasCachedResponse && requestId < state.LastRequestId)
        {
            SendBlamerKarmaResponse(
                sender,
                creatureId,
                requestId,
                BlamerKarmaAddResult.Failed,
                state.Accumulated);
            return;
        }

        if (IsServerBlamerRequestValid(zdo, targetId, out string rejectionReason))
        {
            result = TryGrantServerBlamerKarma(zdo, out _, out state);
            if (result == BlamerKarmaAddResult.Failed && Time.unscaledTime >= state.NextAllowedTime)
            {
                LogBlamerRequestRejection(zdo, sender, "the authoritative Karma grant was unavailable");
            }
        }
        else
        {
            LogBlamerRequestRejection(zdo, sender, rejectionReason);
        }

        state.LastRequestId = requestId;
        state.HasCachedResponse = true;
        state.LastResult = result;
        state.LastResponseAccumulated = state.Accumulated;
        SendBlamerKarmaResponse(sender, creatureId, requestId, result, state.Accumulated);
    }

    private static bool IsServerBlamerRequestValid(
        ZDO zdo,
        ZDOID targetId,
        out string rejectionReason)
    {
        rejectionReason = "unknown validation failure";
        float fleeHealthRatio = ResolveBlamerFleeHealthRatio(
            zdo.GetFloat(BlamerFleeHealthRatioKey, BlamerDefaultFleeHealthRatio));
        if (!zdo.GetBool(AppliedKey, false) ||
            !HasModifier(GetStoredModifierMask(zdo), ModifierMask.Blamer))
        {
            rejectionReason = "the Blamer modifier is not present in the authoritative ZDO";
            return false;
        }

        if (fleeHealthRatio <= 0f)
        {
            rejectionReason = "the configured flee-health ratio is zero";
            return false;
        }

        Vector3 creaturePosition = zdo.GetPosition();
        float creatureHealth = zdo.GetFloat(ZDOVars.s_health, float.NaN);
        if (!IsFinite(creaturePosition) ||
            float.IsNaN(creatureHealth) ||
            float.IsInfinity(creatureHealth) ||
            creatureHealth <= 0f ||
            zdo.GetBool(ZDOVars.s_dead, false) ||
            zdo.GetBool(ZDOVars.s_tamed, false))
        {
            rejectionReason = "the creature ZDO position or living health state is invalid";
            return false;
        }

        if (ZNetScene.instance == null)
        {
            rejectionReason = "the server scene is unavailable";
            return false;
        }

        GameObject? creaturePrefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
        Character? prefabCharacter = creaturePrefab != null ? creaturePrefab.GetComponent<Character>() : null;
        if (creaturePrefab == null ||
            prefabCharacter == null ||
            prefabCharacter is Player ||
            creaturePrefab.GetComponent<MonsterAI>() == null)
        {
            rejectionReason = "the creature prefab is missing Character or MonsterAI metadata";
            return false;
        }

        bool isEnforcer = zdo.GetBool(KarmaEnforcerKey, false);
        if (zdo.GetBool(KarmaEnforcerSummonedKey, false) || CreatureNecromancerSpawn.IsRaised(zdo) ||
            !CreatureLevelManager.AllowsModifierEffects(zdo, prefabCharacter.IsBoss(), isEnforcer))
        {
            rejectionReason = "modifier effects are disabled for this creature";
            return false;
        }

        float maxHealth = zdo.GetFloat(ZDOVars.s_maxHealth, float.NaN);
        if (float.IsNaN(maxHealth) || float.IsInfinity(maxHealth) || maxHealth <= 0f)
        {
            int level = Mathf.Max(1, zdo.GetInt(ZDOVars.s_level, 1));
            maxHealth = Mathf.Max(0.01f, prefabCharacter.m_health * level);
            if (CreatureLevelManager.TryGetStoredHealthMultiplier(zdo, out float healthMultiplier))
            {
                if (float.IsNaN(healthMultiplier) || float.IsInfinity(healthMultiplier) || healthMultiplier <= 0f)
                {
                    rejectionReason = "the authoritative maximum-health multiplier is invalid";
                    return false;
                }

                maxHealth *= healthMultiplier;
            }
        }

        if (float.IsNaN(maxHealth) || float.IsInfinity(maxHealth) || maxHealth <= 0f)
        {
            rejectionReason = "the authoritative maximum health is invalid";
            return false;
        }

        float syncedHealthRatio = Mathf.Clamp01(creatureHealth / maxHealth);
        if (syncedHealthRatio >= fleeHealthRatio)
        {
            rejectionReason = $"server health {syncedHealthRatio:P0} is not below {fleeHealthRatio:P0}";
            return false;
        }

        if (!zdo.GetBool(ZDOVars.s_alert) || !zdo.GetBool(ZDOVars.s_haveTargetHash))
        {
            rejectionReason = "the server ZDO is not alerted or has no target";
            return false;
        }

        if (!TryGetConnectedPlayerZdo(targetId, out ZDO targetZdo, out rejectionReason))
        {
            return false;
        }

        Vector3 targetPosition = targetZdo.GetPosition();
        if (!IsFinite(targetPosition))
        {
            rejectionReason = "the player target position is invalid";
            return false;
        }

        float distance = Vector3.Distance(creaturePosition, targetPosition);
        if (float.IsNaN(distance) ||
            float.IsInfinity(distance) ||
            distance > BlamerServerTargetValidationRange)
        {
            rejectionReason = $"the player target is {distance:0.#}m away";
            return false;
        }

        rejectionReason = "";
        return true;
    }

    private static bool TryGetConnectedPlayerZdo(
        ZDOID targetId,
        out ZDO targetZdo,
        out string rejectionReason)
    {
        targetZdo = null!;
        rejectionReason = "the player target is not a ready connected peer";
        if (targetId == ZDOID.None ||
            ZNet.instance == null ||
            ZDOMan.instance == null ||
            ZNetScene.instance == null)
        {
            return false;
        }

        ZNetPeer targetPeer = null!;
        foreach (ZNetPeer peer in ZNet.instance.GetConnectedPeers())
        {
            if (peer != null && peer.IsReady() && peer.m_characterID == targetId)
            {
                targetPeer = peer;
                break;
            }
        }

        if (targetPeer == null)
        {
            return false;
        }

        targetZdo = ZDOMan.instance.GetZDO(targetId);
        if (targetZdo == null || targetZdo.GetOwner() != targetPeer.m_uid)
        {
            targetZdo = null!;
            rejectionReason = "the player target ZDO is missing or is not owned by its connected peer";
            return false;
        }

        GameObject playerPrefab = ZNetScene.instance.GetPrefab(targetZdo.GetPrefab());
        if (playerPrefab == null || playerPrefab.GetComponent<Player>() == null)
        {
            targetZdo = null!;
            rejectionReason = "the connected target ZDO does not identify a player";
            return false;
        }

        float health = targetZdo.GetFloat(ZDOVars.s_health, float.NaN);
        if (targetZdo.GetBool(ZDOVars.s_dead, false) ||
            float.IsNaN(health) ||
            float.IsInfinity(health) ||
            health <= 0f)
        {
            targetZdo = null!;
            rejectionReason = "the connected player target is dead or has invalid health";
            return false;
        }

        return true;
    }

    private static void LogBlamerRequestRejection(
        ZDO zdo,
        long sender,
        string reason)
    {
        ZDOID characterId = zdo.m_uid;
        float now = Time.unscaledTime;
        if (characterId == ZDOID.None ||
            now < NextBlamerGlobalRejectionLogTime ||
            (NextBlamerRejectionLogTimes.TryGetValue(characterId, out float nextLogTime) && now < nextLogTime))
        {
            return;
        }

        NextBlamerRejectionLogTimes[characterId] = now + BlamerRejectionLogInterval;
        NextBlamerGlobalRejectionLogTime = now + BlamerGlobalRejectionLogInterval;
        GameObject? prefab = ZNetScene.instance?.GetPrefab(zdo.GetPrefab());
        string prefabName = prefab != null ? Utils.GetPrefabName(prefab) : zdo.GetPrefab().ToString();
        CreatureManagerPlugin.Log.LogWarning(
            $"Blamer Karma request rejected for '{prefabName}' " +
            $"({characterId}) from owner {sender}: {reason}.");
    }

    private static ServerBlamerKarmaState GetServerBlamerKarmaState(ZDO zdo)
    {
        ZDOID characterId = zdo.m_uid;
        if (!ServerBlamerKarmaStates.TryGetValue(characterId, out ServerBlamerKarmaState state))
        {
            state = new ServerBlamerKarmaState();
            ServerBlamerKarmaStates[characterId] = state;
        }

        float observed = GetBlamerAccumulatedKarma(zdo);
        state.Accumulated = Mathf.Max(state.Accumulated, observed);

        return state;
    }

    private static BlamerKarmaAddResult TryGrantServerBlamerKarma(
        ZDO zdo,
        out float accumulated,
        out ServerBlamerKarmaState state)
    {
        state = GetServerBlamerKarmaState(zdo);
        accumulated = state.Accumulated;
        float now = Time.unscaledTime;
        if (now < state.NextAllowedTime)
        {
            return BlamerKarmaAddResult.Failed;
        }

        float power = ResolveBlamerKarmaPerSecond(zdo.GetFloat(BlamerKarmaPerSecondKey, BlamerDefaultKarmaPerSecond));
        float cap = ResolveBlamerMaxKarmaGain(zdo.GetFloat(BlamerMaxKarmaGainKey, BlamerDefaultMaxKarmaGain));
        float grant = cap > 0f
            ? Mathf.Min(power, Mathf.Max(0f, cap - state.Accumulated))
            : power;
        if (grant <= 0f || float.IsNaN(grant) || float.IsInfinity(grant))
        {
            return BlamerKarmaAddResult.Failed;
        }

        float nextAccumulated = cap > 0f
            ? Mathf.Min(cap, state.Accumulated + grant)
            : state.Accumulated + grant;
        if (float.IsNaN(nextAccumulated) || float.IsInfinity(nextAccumulated))
        {
            return BlamerKarmaAddResult.Failed;
        }

        Vector3 position = zdo.GetPosition();
        if (!IsFinite(position))
        {
            return BlamerKarmaAddResult.Failed;
        }

        CreatureKarmaManager.KarmaAddResult karmaResult =
            CreatureKarmaManager.TryAddBlamerKarma(position, grant);
        if (karmaResult == CreatureKarmaManager.KarmaAddResult.Saturated)
        {
            return BlamerKarmaAddResult.Saturated;
        }

        if (karmaResult != CreatureKarmaManager.KarmaAddResult.Added)
        {
            return BlamerKarmaAddResult.Failed;
        }

        state.Accumulated = nextAccumulated;
        state.NextAllowedTime = now + BlamerServerMinimumRequestInterval;
        accumulated = state.Accumulated;
        return BlamerKarmaAddResult.Added;
    }

    internal static bool IsFinite(Vector3 value)
    {
        return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
               !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
               !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }

    private static void SendBlamerKarmaResponse(
        long target,
        ZDOID creatureId,
        long requestId,
        BlamerKarmaAddResult result,
        float accumulated)
    {
        if (ZRoutedRpc.instance == null)
        {
            return;
        }

        try
        {
            ZPackage response = new();
            response.Write(creatureId);
            response.Write(requestId);
            response.Write((int)result);
            response.Write(accumulated);
            ZRoutedRpc.instance.InvokeRoutedRPC(target, BlamerKarmaResponseRpc, response);
        }
        catch
        {
            // The owner retries the same request id and receives the cached response.
        }
    }

    private static void RPC_BlamerKarmaResponse(
        long sender,
        ZPackage package)
    {
        if (!IsTrustedServerRpc(sender))
        {
            return;
        }

        ZDOID creatureId;
        long requestId;
        BlamerKarmaAddResult result;
        float accumulated;
        try
        {
            creatureId = package.ReadZDOID();
            requestId = package.ReadLong();
            int resultValue = package.ReadInt();
            if (resultValue < (int)BlamerKarmaAddResult.Failed ||
                resultValue > (int)BlamerKarmaAddResult.Pending)
            {
                return;
            }

            result = (BlamerKarmaAddResult)resultValue;
            accumulated = package.ReadSingle();
        }
        catch
        {
            return;
        }

        if (creatureId == ZDOID.None || ZNetScene.instance == null)
        {
            return;
        }

        GameObject? characterObject = ZNetScene.instance.FindInstance(creatureId);
        Character? character = characterObject != null ? characterObject.GetComponent<Character>() : null;
        if (character == null)
        {
            return;
        }

        int characterId = character.GetInstanceID();
        if (!PendingBlamerKarmaRequests.TryGetValue(characterId, out PendingBlamerKarmaRequest pending) ||
            pending.RequestId != requestId)
        {
            return;
        }

        PendingBlamerKarmaRequests.Remove(characterId);
        ZNetView? nview = character.m_nview;
        if (nview == null ||
            !nview.IsValid() ||
            !nview.IsOwner() ||
            !TryGetZdo(character, out ZDO zdo) ||
            zdo.m_uid != creatureId ||
            zdo.GetOwner() != ZRoutedRpc.instance.m_id ||
            !zdo.GetBool(AppliedKey, false) ||
            !HasModifier(GetStoredModifierMask(zdo), ModifierMask.Blamer))
        {
            return;
        }

        bool conditionsStillValid = !character.IsTamed() &&
                                    !CreatureKarmaManager.IsKarmaSummonedCreature(character) &&
                                    character.GetBaseAI() is MonsterAI monsterAI &&
                                    IsBlamerFleeTargetValid(character, monsterAI, zdo);
        if (result == BlamerKarmaAddResult.Saturated)
        {
            if (PassiveModifierSchedules.TryGetValue(characterId, out PassiveModifierSchedule schedule))
            {
                schedule.NextBlamer = Time.time + BlamerSaturatedRetryInterval;
            }

            SetBlamerActive(character, zdo, false);
        }
        else if (result == BlamerKarmaAddResult.Added || accumulated > GetBlamerAccumulatedKarma(zdo))
        {
            CommitBlamerKarma(character, zdo, accumulated, conditionsStillValid);
        }
    }

    private static void CommitBlamerKarma(
        Character character,
        ZDO zdo,
        float accumulated,
        bool active)
    {
        if (float.IsNaN(accumulated) || float.IsInfinity(accumulated))
        {
            return;
        }

        float cap = ResolveBlamerMaxKarmaGain(zdo.GetFloat(BlamerMaxKarmaGainKey, BlamerDefaultMaxKarmaGain));
        float current = GetBlamerAccumulatedKarma(zdo);
        float nextAccumulated = Mathf.Max(current, Mathf.Max(0f, accumulated));
        if (cap > 0f)
        {
            nextAccumulated = Mathf.Min(cap, nextAccumulated);
        }

        if (!Mathf.Approximately(current, nextAccumulated))
        {
            zdo.Set(BlamerAccumulatedKarmaKey, nextAccumulated);
        }

        if (cap > 0f && nextAccumulated >= cap)
        {
            ExhaustBlamer(character, zdo);
            return;
        }

        SetBlamerActive(character, zdo, active);
    }

    private static bool HasBlamerKarmaRemaining(ZDO zdo)
    {
        float cap = ResolveBlamerMaxKarmaGain(zdo.GetFloat(BlamerMaxKarmaGainKey, BlamerDefaultMaxKarmaGain));
        return cap <= 0f || GetBlamerAccumulatedKarma(zdo) < cap;
    }

    private static float GetBlamerAccumulatedKarma(ZDO zdo)
    {
        float accumulated = zdo.GetFloat(BlamerAccumulatedKarmaKey, 0f);
        return float.IsNaN(accumulated) || float.IsInfinity(accumulated)
            ? 0f
            : Mathf.Max(0f, accumulated);
    }

    private static void SetBlamerActive(Character character, ZDO zdo, bool active)
    {
        if (zdo.GetBool(BlamerActiveKey, false) == active)
        {
            return;
        }

        zdo.Set(BlamerActiveKey, active);
        InvalidateModifierHudState(character);
    }

    private static void ExhaustBlamer(Character character, ZDO zdo)
    {
        ModifierMask stored = GetStoredModifierMask(zdo);
        if (!HasModifier(stored, ModifierMask.Blamer))
        {
            return;
        }

        SetStoredModifierMask(zdo, stored & ~ModifierMask.Blamer);
        zdo.RemoveFloat(BlamerKarmaPerSecondKey);
        zdo.RemoveFloat(BlamerMaxKarmaGainKey);
        zdo.RemoveFloat(BlamerFleeHealthRatioKey);
        zdo.RemoveFloat(BlamerAccumulatedKarmaKey);
        zdo.RemoveInt(BlamerActiveKey);
        RefreshModifierHotPathState(character, zdo);
        InvalidateModifierHudState(character);
    }

    private static bool HasEligibleChameleonType(Character character)
    {
        if (character == null)
        {
            return false;
        }

        foreach (ChameleonDamageType type in ChameleonDamageTypes)
        {
            if (GetChameleonDamageModifier(character.m_damageModifiers, type) != HitData.DamageModifier.Immune)
            {
                return true;
            }
        }

        return false;
    }

    private static ChameleonDamageType SelectChameleonDamageType(Character character, ChameleonDamageType previous)
    {
        List<ChameleonDamageType> eligible = new(ChameleonDamageTypes.Length);
        foreach (ChameleonDamageType type in ChameleonDamageTypes)
        {
            if (GetChameleonDamageModifier(character.m_damageModifiers, type) != HitData.DamageModifier.Immune)
            {
                eligible.Add(type);
            }
        }

        if (eligible.Count == 0)
        {
            return ChameleonDamageType.None;
        }

        if (eligible.Count > 1)
        {
            eligible.Remove(previous);
        }

        return eligible[UnityEngine.Random.Range(0, eligible.Count)];
    }

    internal static ChameleonDamageType GetChameleonDamageType(ZDO zdo)
    {
        int value = zdo.GetInt(ChameleonTypeKey, 0);
        return value >= (int)ChameleonDamageType.Blunt && value <= (int)ChameleonDamageType.Spirit
            ? (ChameleonDamageType)value
            : ChameleonDamageType.None;
    }

    private static HitData.DamageModifier GetChameleonDamageModifier(
        HitData.DamageModifiers modifiers,
        ChameleonDamageType type)
    {
        return type switch
        {
            ChameleonDamageType.Blunt => modifiers.m_blunt,
            ChameleonDamageType.Pierce => modifiers.m_pierce,
            ChameleonDamageType.Slash => modifiers.m_slash,
            ChameleonDamageType.Fire => modifiers.m_fire,
            ChameleonDamageType.Poison => modifiers.m_poison,
            ChameleonDamageType.Lightning => modifiers.m_lightning,
            ChameleonDamageType.Frost => modifiers.m_frost,
            ChameleonDamageType.Spirit => modifiers.m_spirit,
            _ => HitData.DamageModifier.Normal
        };
    }

    private static void SetChameleonDamageModifier(
        ref HitData.DamageModifiers modifiers,
        ChameleonDamageType type,
        HitData.DamageModifier value)
    {
        switch (type)
        {
            case ChameleonDamageType.Blunt: modifiers.m_blunt = value; break;
            case ChameleonDamageType.Pierce: modifiers.m_pierce = value; break;
            case ChameleonDamageType.Slash: modifiers.m_slash = value; break;
            case ChameleonDamageType.Fire: modifiers.m_fire = value; break;
            case ChameleonDamageType.Poison: modifiers.m_poison = value; break;
            case ChameleonDamageType.Lightning: modifiers.m_lightning = value; break;
            case ChameleonDamageType.Frost: modifiers.m_frost = value; break;
            case ChameleonDamageType.Spirit: modifiers.m_spirit = value; break;
        }
    }

    internal static bool TryGetToxicAuraPower(Character character, out float power)
    {
        power = 0f;
        return character != null && !character.IsPlayer() && !character.IsDead() && !character.IsTamed() &&
               CreatureLevelManager.IsLevelSystemEnabled() &&
               TryGetModifierPower(character, ModifierMask.ToxicAura, ToxicAuraPowerKey, ToxicAuraDefaultPower, out power) &&
               !float.IsNaN(power) && !float.IsInfinity(power);
    }

    internal static void HandleDeath(Character character)
    {
        if (!CreatureLevelManager.IsLevelSystemEnabled() || character == null || character.IsPlayer())
        {
            return;
        }

        UntrackRuntimeModifiers(character);
        ZNetView? nview = character.m_nview;
        if (nview != null && nview.IsValid() && !nview.IsOwner())
        {
            return;
        }

        ApplyReapingForNearbyDeaths(character);
    }

    internal static void HandlePlayerDeath(Player player)
    {
        if (!CreatureLevelManager.IsLevelSystemEnabled() || player == null)
        {
            return;
        }

        ZNetView? nview = player.m_nview;
        if (nview == null || !nview.IsValid() || !nview.IsOwner())
        {
            return;
        }

        ApplyReapingForNearbyDeaths(player);
    }

    internal static void NotifyPlayerRespawn(Player player)
    {
        ZNetView? nview = player?.m_nview;
        if (player == null ||
            nview == null ||
            !nview.IsValid() ||
            !nview.IsOwner() ||
            ZRoutedRpc.instance == null)
        {
            return;
        }

        nview.InvokeRPC(
            ZRoutedRpc.instance.GetServerPeerID(),
            ReapingRespawnRequestRpc);
    }

    private static bool RequestReapingGain(Character reaper, Character dead, Vector3 deathPosition)
    {
        ZNetView? nview = reaper?.m_nview;
        if (reaper == null ||
            dead == null ||
            !IsFinite(deathPosition) ||
            !IsFinite(reaper.transform.position) ||
            nview == null ||
            !nview.IsValid() ||
            !TryGetReapingSettings(reaper, out ReapingSettings settings))
        {
            return false;
        }

        ZDOID deadId = dead.GetZDOID();
        if (deadId == ZDOID.None)
        {
            return false;
        }

        if (ZNet.instance == null || ZRoutedRpc.instance == null)
        {
            ZDO zdo = nview.GetZDO();
            return nview.IsOwner() && zdo != null && ApplyReapingGain(reaper, zdo, settings);
        }

        nview.InvokeRPC(
            ZRoutedRpc.instance.GetServerPeerID(),
            ReapingDirectKillRequestRpc,
            deadId,
            deathPosition);
        return true;
    }

    private static void RPC_ReapingDirectKillRequest(
        Character reaper,
        long sender,
        ZDOID deadId,
        Vector3 deathPosition)
    {
        if (ZNet.instance == null ||
            !ZNet.instance.IsServer() ||
            ZDOMan.instance == null ||
            reaper == null ||
            reaper.IsPlayer() ||
            reaper.IsDead() ||
            reaper.m_nview == null ||
            !reaper.m_nview.IsValid() ||
            deadId == ZDOID.None ||
            !IsFinite(deathPosition) ||
            !IsFinite(reaper.transform.position) ||
            !TryGetReapingSettings(reaper, out _) ||
            (reaper.transform.position - deathPosition).sqrMagnitude > ReapingRadius * ReapingRadius)
        {
            return;
        }

        if (!TryConsumeReapingPeerRequest(sender) ||
            ServerAuthorizedReapingDeathCount >= MaximumAuthorizedReapingDeaths)
        {
            return;
        }

        ZDO deadZdo = ZDOMan.instance.GetZDO(deadId);
        if (deadZdo == null ||
            deadZdo.GetOwner() != sender ||
            !IsEligibleReapingDeathVictim(deadZdo) ||
            !IsFinite(deadZdo.GetPosition()) ||
            (deadZdo.GetPosition() - deathPosition).sqrMagnitude >
            ReapingDeathPositionTolerance * ReapingDeathPositionTolerance)
        {
            return;
        }

        ZDOID reaperId = reaper.GetZDOID();
        ReapingRequestKey request = new(reaperId, deadId);
        if (reaperId == ZDOID.None ||
            (ServerAuthorizedReapingDeaths.TryGetValue(reaperId, out HashSet<ZDOID> authorizedDeaths) &&
             authorizedDeaths.Contains(deadId)) ||
            ServerPendingReapingRequests.ContainsKey(request) ||
            ServerPendingReapingRequests.Count >= MaximumPendingReapingDeaths ||
            (ServerPendingReapingRequestCounts.TryGetValue(sender, out int senderPending) &&
             senderPending >= MaximumPendingReapingDeathsPerPeer))
        {
            return;
        }

        ServerPendingReapingRequests.Add(request, sender);
        ServerPendingReapingRequestCounts[sender] = senderPending + 1;
        ZDOMan authority = ZDOMan.instance;
        uint epoch = ReapingDeathEpoch;
        try
        {
            ZNet.instance.StartCoroutine(
                AuthorizeReapingAfterDeathSync(
                    reaper,
                    sender,
                    deadId,
                    deathPosition,
                    request,
                    authority,
                    epoch));
        }
        catch
        {
            ReleasePendingReapingRequest(request);
            throw;
        }
    }

    private static void RPC_ReapingRespawnRequest(Character character, long sender)
    {
        if (ZNet.instance == null ||
            !ZNet.instance.IsServer() ||
            character is not Player ||
            character.m_nview == null ||
            !character.m_nview.IsValid() ||
            !TryGetCharacterZdo(character, out ZDO zdo) ||
            zdo.GetOwner() != sender)
        {
            return;
        }

        ZDOID characterId = character.GetZDOID();
        if (characterId == ZDOID.None || !ServerPendingReapingRespawns.Add(characterId))
        {
            return;
        }

        ZNet.instance.StartCoroutine(
            AuthorizeReapingRespawnAfterSync(character, sender, characterId));
    }

    private static IEnumerator AuthorizeReapingRespawnAfterSync(
        Character character,
        long sender,
        ZDOID characterId)
    {
        float deadline = Time.realtimeSinceStartup + ReapingDeathSyncTimeout;
        try
        {
            while (Time.realtimeSinceStartup <= deadline)
            {
                if (character == null ||
                    character.m_nview == null ||
                    !character.m_nview.IsValid() ||
                    !TryGetCharacterZdo(character, out ZDO zdo) ||
                    zdo.GetOwner() != sender)
                {
                    yield break;
                }

                float health = zdo.GetFloat(ZDOVars.s_health, float.NaN);
                if (!zdo.GetBool(ZDOVars.s_dead, false) &&
                    !float.IsNaN(health) &&
                    !float.IsInfinity(health) &&
                    health > 0f)
                {
                    ClearReapingDeathAuthorization(characterId);
                    yield break;
                }

                yield return null;
            }
        }
        finally
        {
            ServerPendingReapingRespawns.Remove(characterId);
        }
    }

    private static IEnumerator AuthorizeReapingAfterDeathSync(
        Character reaper,
        long sender,
        ZDOID deadId,
        Vector3 deathPosition,
        ReapingRequestKey request,
        ZDOMan authority,
        uint epoch)
    {
        if (!IsFinite(deathPosition))
        {
            ReleasePendingReapingRequest(request);
            yield break;
        }

        float deadline = Time.realtimeSinceStartup + ReapingDeathSyncTimeout;
        try
        {
            while (Time.realtimeSinceStartup <= deadline)
            {
                if (!ReferenceEquals(ZDOMan.instance, authority) ||
                    epoch != ReapingDeathEpoch ||
                    reaper == null ||
                    reaper.GetZDOID() != request.Reaper ||
                    reaper.m_nview == null ||
                    !reaper.m_nview.IsValid() ||
                    !IsFinite(reaper.transform.position))
                {
                    yield break;
                }

                ZDO deadZdo = authority.GetZDO(deadId);
                if (deadZdo == null)
                {
                    // Deletion/despawn does not prove that the creature died. Without a live
                    // authoritative ZDO there is no safe way to distinguish death from unload.
                    yield break;
                }

                if (deadZdo.GetOwner() != sender ||
                    !IsFinite(deadZdo.GetPosition()) ||
                    (deadZdo.GetPosition() - deathPosition).sqrMagnitude >
                    ReapingDeathPositionTolerance * ReapingDeathPositionTolerance)
                {
                    yield break;
                }

                bool observedDead = deadZdo.GetBool(ZDOVars.s_dead, false) ||
                                    deadZdo.GetFloat(ZDOVars.s_health, float.PositiveInfinity) <= 0f;
                if (!observedDead && TryFindCharacter(deadId, out Character deadCharacter))
                {
                    observedDead = deadCharacter.IsDead() || deadCharacter.GetHealth() <= 0f;
                }

                if (observedDead)
                {
                    if (IsEligibleReapingDeathVictim(deadZdo))
                    {
                        AuthorizeReapingGain(reaper, deadId, deathPosition);
                    }
                    yield break;
                }

                yield return null;
            }
        }
        finally
        {
            ReleasePendingReapingRequest(request);
        }
    }

    private static void ReleasePendingReapingRequest(ReapingRequestKey request)
    {
        if (!ServerPendingReapingRequests.TryGetValue(request, out long sender) ||
            !ServerPendingReapingRequests.Remove(request))
        {
            return;
        }

        if (!ServerPendingReapingRequestCounts.TryGetValue(sender, out int count) || count <= 1)
        {
            ServerPendingReapingRequestCounts.Remove(sender);
            return;
        }

        ServerPendingReapingRequestCounts[sender] = count - 1;
    }

    private static void AuthorizeReapingGain(Character reaper, ZDOID deadId, Vector3 deathPosition)
    {
        if (reaper == null ||
            reaper.IsPlayer() ||
            reaper.IsDead() ||
            reaper.m_nview == null ||
            !reaper.m_nview.IsValid() ||
            !IsFinite(deathPosition) ||
            !IsFinite(reaper.transform.position) ||
            !TryGetReapingSettings(reaper, out _) ||
            (reaper.transform.position - deathPosition).sqrMagnitude > ReapingRadius * ReapingRadius)
        {
            return;
        }

        ZDOID reaperId = reaper.GetZDOID();
        if (reaperId == ZDOID.None ||
            !TryAddReapingDeathAuthorization(reaperId, deadId))
        {
            return;
        }

        if (reaper.m_nview.IsOwner() && ZRoutedRpc.instance != null)
        {
            ApplyAuthorizedReapingGain(
                reaper,
                ZRoutedRpc.instance.GetServerPeerID(),
                deadId,
                deathPosition);
            return;
        }

        reaper.m_nview.InvokeRPC(ReapingDirectKillRpc, deadId, deathPosition);
    }

    private static void ApplyAuthorizedReapingGain(
        Character reaper,
        long sender,
        ZDOID deadId,
        Vector3 deathPosition)
    {
        ZNetView? nview = reaper?.m_nview;
        if (!IsTrustedServerRpc(sender) ||
            reaper == null ||
            reaper.IsPlayer() ||
            reaper.IsDead() ||
            nview == null ||
            !nview.IsValid() ||
            !nview.IsOwner() ||
            deadId == ZDOID.None ||
            !IsFinite(deathPosition) ||
            !IsFinite(reaper.transform.position) ||
            !TryGetReapingSettings(reaper, out ReapingSettings settings) ||
            (reaper.transform.position - deathPosition).sqrMagnitude > ReapingRadius * ReapingRadius)
        {
            return;
        }

        ZDO zdo = nview.GetZDO();
        if (zdo != null)
        {
            ApplyReapingGain(reaper, zdo, settings);
        }
    }

    private static bool TryConsumeReapingPeerRequest(long sender)
    {
        double now = GetNetworkTimeSecondsDouble();
        if (!ServerReapingPeerRateStates.TryGetValue(sender, out ReapingPeerRateState state))
        {
            ServerReapingPeerRateStates[sender] = new ReapingPeerRateState
            {
                WindowStart = now,
                RequestCount = 1
            };
            return true;
        }

        if (now < state.WindowStart || now - state.WindowStart >= ReapingPeerRequestWindowSeconds)
        {
            state.WindowStart = now;
            state.RequestCount = 1;
            return true;
        }

        if (state.RequestCount >= MaximumReapingRequestsPerPeerWindow)
        {
            return false;
        }

        state.RequestCount++;
        return true;
    }

    private static bool TryAddReapingDeathAuthorization(ZDOID reaperId, ZDOID deadId)
    {
        if (ServerAuthorizedReapingDeathCount >= MaximumAuthorizedReapingDeaths)
        {
            return false;
        }

        ReapingRequestKey authorization = new(reaperId, deadId);
        if (ServerAuthorizedReapingDeaths.TryGetValue(reaperId, out HashSet<ZDOID> existingLedger) &&
            existingLedger.Contains(deadId))
        {
            return false;
        }

        bool alreadyQueued = ServerQueuedReapingDeathAuthorizations.Contains(authorization);
        if (!alreadyQueued &&
            ServerAuthorizedReapingDeathPruneQueue.Count >= MaximumQueuedReapingAuthorizations)
        {
            CompactReapingAuthorizationQueue();
            alreadyQueued = ServerQueuedReapingDeathAuthorizations.Contains(authorization);
            if (!alreadyQueued &&
                ServerAuthorizedReapingDeathPruneQueue.Count >= MaximumQueuedReapingAuthorizations)
            {
                return false;
            }
        }

        HashSet<ZDOID> ledger = existingLedger ?? new HashSet<ZDOID>();
        if (!ledger.Add(deadId))
        {
            return false;
        }

        if (existingLedger == null)
        {
            ServerAuthorizedReapingDeaths[reaperId] = ledger;
        }

        ServerAuthorizedReapingDeathCount++;
        if (ServerQueuedReapingDeathAuthorizations.Add(authorization))
        {
            ServerAuthorizedReapingDeathPruneQueue.Enqueue(authorization);
        }

        return true;
    }

    private static void CompactReapingAuthorizationQueue()
    {
        int queued = ServerAuthorizedReapingDeathPruneQueue.Count;
        ServerQueuedReapingDeathAuthorizations.Clear();
        for (int index = 0; index < queued; index++)
        {
            ReapingRequestKey authorization = ServerAuthorizedReapingDeathPruneQueue.Dequeue();
            if (ServerAuthorizedReapingDeaths.TryGetValue(
                    authorization.Reaper,
                    out HashSet<ZDOID> ledger) &&
                ledger.Contains(authorization.Dead) &&
                ServerQueuedReapingDeathAuthorizations.Add(authorization))
            {
                ServerAuthorizedReapingDeathPruneQueue.Enqueue(authorization);
            }
        }
    }

    private static void RemoveReapingAuthorizationsForReaper(ZDOID reaperId)
    {
        if (!ServerAuthorizedReapingDeaths.TryGetValue(reaperId, out HashSet<ZDOID> ledger))
        {
            return;
        }

        ServerAuthorizedReapingDeaths.Remove(reaperId);
        ServerAuthorizedReapingDeathCount =
            Math.Max(0, ServerAuthorizedReapingDeathCount - ledger.Count);
    }

    private static void ClearReapingDeathAuthorization(ZDOID deadId)
    {
        foreach (KeyValuePair<ZDOID, HashSet<ZDOID>> entry in ServerAuthorizedReapingDeaths.ToArray())
        {
            if (entry.Value.Remove(deadId))
            {
                ServerAuthorizedReapingDeathCount =
                    Math.Max(0, ServerAuthorizedReapingDeathCount - 1);
            }

            if (entry.Value.Count == 0)
            {
                ServerAuthorizedReapingDeaths.Remove(entry.Key);
            }
        }
    }

    private static bool IsEligibleReapingDeathVictim(ZDO deadZdo)
    {
        // All Character victims count, but arbitrary destroyed objects do not.
        if (TryFindCharacter(deadZdo.m_uid, out _)) return true;
        GameObject? prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(deadZdo.GetPrefab()) : null;
        return prefab != null && prefab.GetComponent<Character>() != null;
    }

    private static void ApplyReapingForNearbyDeaths(Character dead)
    {
        if (ActiveReapingModifierCharacters.Count == 0 || dead == null ||
            !(dead.IsDead() || dead.GetHealth() <= 0f))
        {
            return;
        }

        Vector3 origin = dead.transform.position;
        int overlapCount = GetNearbyReapingOverlapCount(origin);
        ReapingStaleCandidateIds.Clear();
        try
        {
            for (int index = 0; index < overlapCount; index++)
            {
                Collider collider = ReapingOverlapBuffer[index];
                if (collider == null)
                {
                    continue;
                }

                Character colliderCharacter = collider.GetComponentInParent<Character>();
                if (colliderCharacter == null)
                {
                    continue;
                }

                int candidateId = colliderCharacter.GetInstanceID();
                if (!ReapingNearbyCandidateIds.Add(candidateId) ||
                    !ActiveReapingModifierCharacters.TryGetValue(candidateId, out Character candidate))
                {
                    continue;
                }

                ProcessNearbyReapingCandidate(candidate, candidateId, dead, origin);
            }

            foreach (KeyValuePair<int, Character> fallback in UnqueryableReapingModifierCharacters)
            {
                int candidateId = fallback.Key;
                if (!ReapingNearbyCandidateIds.Add(candidateId) ||
                    !ActiveReapingModifierCharacters.TryGetValue(candidateId, out Character candidate))
                {
                    continue;
                }

                ProcessNearbyReapingCandidate(candidate, candidateId, dead, origin);
            }
        }
        finally
        {
            foreach (int staleId in ReapingStaleCandidateIds)
            {
                ActiveReapingModifierCharacters.Remove(staleId);
                UnqueryableReapingModifierCharacters.Remove(staleId);
            }

            ReapingStaleCandidateIds.Clear();
            Array.Clear(ReapingOverlapBuffer, 0, overlapCount);
            ReapingNearbyCandidateIds.Clear();
        }
    }

    private static void ProcessNearbyReapingCandidate(
        Character candidate,
        int candidateId,
        Character dead,
        Vector3 origin)
    {
        if (candidate == null || candidate == dead || candidate.IsPlayer() || candidate.IsDead())
        {
            ReapingStaleCandidateIds.Add(candidateId);
            return;
        }

        float squaredDistance = (candidate.transform.position - origin).sqrMagnitude;
        if (squaredDistance > ReapingRadius * ReapingRadius)
        {
            return;
        }

        if (!CreatureLevelManager.AllowsModifierEffects(candidate))
        {
            return;
        }

        if (!TryGetReapingSettings(candidate, out _))
        {
            return;
        }

        ZNetView? nview = candidate.m_nview;
        if (nview == null || !nview.IsValid())
        {
            return;
        }

        RequestReapingGain(candidate, dead, origin);
    }

    private static int GetNearbyReapingOverlapCount(Vector3 origin)
    {
        while (true)
        {
            int count = Physics.OverlapSphereNonAlloc(
                origin,
                ReapingRadius,
                ReapingOverlapBuffer,
                GetCharacterLayerMask(),
                QueryTriggerInteraction.Collide);
            if (count < ReapingOverlapBuffer.Length)
            {
                return count;
            }

            ReapingOverlapBuffer = new Collider[checked(ReapingOverlapBuffer.Length * 2)];
        }
    }

    internal static int GetCharacterLayerMask()
    {
        int mask = Character.s_characterLayerMask;
        if (Character.s_characterLayer >= 0)
        {
            mask |= 1 << Character.s_characterLayer;
        }

        if (Character.s_characterNetLayer >= 0)
        {
            mask |= 1 << Character.s_characterNetLayer;
        }

        if (Character.s_characterGhostLayer >= 0)
        {
            mask |= 1 << Character.s_characterGhostLayer;
        }

        return mask;
    }

    private static bool ApplyReapingGain(
        Character character,
        ZDO zdo,
        ReapingSettings settings)
    {
        if (zdo == null || !settings.HasAnyGain)
        {
            return false;
        }

        float baseMaxHealth = EnsureReapingBaseMaxHealth(character, zdo);
        if (baseMaxHealth <= 0f)
        {
            return false;
        }

        float healthBefore = character.GetHealth();
        int healActivationCount = Math.Max(0, zdo.GetInt(ReapingHealActivationCountKey, 0));
        float currentHealthBonus = Mathf.Max(0f, zdo.GetFloat(ReapingBonusHealthKey, 0f));
        float currentDamageBonus = Mathf.Max(0f, zdo.GetFloat(ReapingDamageBonusKey, 0f));
        float currentScaleBonus = Mathf.Max(0f, zdo.GetFloat(ReapingScaleBonusKey, 0f));
        float maxHealthBonus = baseMaxHealth * settings.MaxHealthCap;
        bool scaleAllowed = !CreatureLevelManager.IsDungeonCreature(character);
        bool healRemaining = settings.HealPerKill > 0f && healActivationCount < settings.HealMaxActivations;
        bool maxHealthRemaining = settings.MaxHealthPerKill > 0f && maxHealthBonus > currentHealthBonus;
        bool damageRemaining = settings.DamagePerKill > 0f && settings.DamageCap > currentDamageBonus;
        bool scaleRemaining = scaleAllowed && settings.ScalePerKill > 0f && settings.ScaleCap > currentScaleBonus;
        if (!healRemaining && !maxHealthRemaining && !damageRemaining && !scaleRemaining)
        {
            return false;
        }

        float maxHealthGain = Mathf.Min(
            baseMaxHealth * settings.MaxHealthPerKill,
            Mathf.Max(0f, maxHealthBonus - currentHealthBonus));
        if (maxHealthGain > 0f)
        {
            currentHealthBonus += maxHealthGain;
            zdo.Set(ReapingBonusHealthKey, currentHealthBonus);
        }

        float targetMaxHealth = baseMaxHealth + Mathf.Min(currentHealthBonus, maxHealthBonus);
        if (!Mathf.Approximately(character.GetMaxHealth(), targetMaxHealth))
        {
            CreaturePovCompatibility.SetFinalMaxHealth(character, targetMaxHealth);
        }

        float requestedHeal = healRemaining ? baseMaxHealth * settings.HealPerKill : 0f;
        float actualHeal = Mathf.Min(requestedHeal, Mathf.Max(0f, targetMaxHealth - healthBefore));
        if (actualHeal > 0f)
        {
            healActivationCount++;
            zdo.Set(ReapingHealActivationCountKey, healActivationCount);
            CreaturePovCompatibility.SetFinalHealth(character, healthBefore + actualHeal);
            ShowReapingHealText(character, actualHeal);
        }

        float damageBonusAfter = currentDamageBonus;
        if (settings.DamagePerKill > 0f && settings.DamageCap > currentDamageBonus)
        {
            damageBonusAfter = Mathf.Min(settings.DamageCap, currentDamageBonus + settings.DamagePerKill);
            zdo.Set(ReapingDamageBonusKey, damageBonusAfter);
        }

        float scaleBonusAfter = currentScaleBonus;
        if (scaleAllowed && settings.ScalePerKill > 0f && settings.ScaleCap > currentScaleBonus)
        {
            EnsureReapingBaseScale(character, zdo);
            scaleBonusAfter = Mathf.Min(settings.ScaleCap, currentScaleBonus + settings.ScalePerKill);
            zdo.Set(ReapingScaleBonusKey, scaleBonusAfter);
        }

        bool scaleChanged = ApplyStoredReapingScale(character, zdo);
        bool changed = maxHealthGain > 0f || actualHeal > 0f ||
                       damageBonusAfter > currentDamageBonus || scaleBonusAfter > currentScaleBonus;
        if (!changed)
        {
            return false;
        }

        try { BroadcastReapingFeedback(character, scaleChanged); }
        catch (Exception e) { CreatureManagerPlugin.Log.LogWarning($"Reaping feedback skipped: {e.Message}"); }
        return true;
    }

    internal static void RebaseCompanionReapingHealth(Character character, ZDO zdo)
    {
        float previousBase = zdo.GetFloat(ReapingBaseMaxHealthKey, 0f);
        if (previousBase <= 0f || !HasModifier(zdo, ModifierMask.Reaping)) return;
        float newBase = character.GetMaxHealth();
        if (!Mathf.Approximately(previousBase, newBase))
        {
            float bonus = zdo.GetFloat(ReapingBonusHealthKey, 0f);
            zdo.Set(ReapingBaseMaxHealthKey, newBase);
            if (bonus > 0f) zdo.Set(ReapingBonusHealthKey, bonus / previousBase * newBase);
        }
        ApplyStoredReapingHealth(character, zdo);
    }

    private static void ApplyStoredReapingHealth(Character character, ZDO zdo)
    {
        if (zdo == null || !HasModifier(zdo, ModifierMask.Reaping))
        {
            return;
        }

        float baseMaxHealth = zdo.GetFloat(ReapingBaseMaxHealthKey, 0f);
        float bonusHealth = Mathf.Max(0f, zdo.GetFloat(ReapingBonusHealthKey, 0f));
        if (baseMaxHealth <= 0f || bonusHealth <= 0f)
        {
            return;
        }

        float maxHealthCap = Mathf.Max(0f, zdo.GetFloat(ReapingMaxHealthCapKey, ReapingDefaultMaxHealthCap));
        float targetMaxHealth = baseMaxHealth + Mathf.Min(bonusHealth, baseMaxHealth * maxHealthCap);
        if (!Mathf.Approximately(character.GetMaxHealth(), targetMaxHealth))
        {
            CreaturePovCompatibility.SetFinalMaxHealth(character, targetMaxHealth);
        }
    }

    private static bool ApplyStoredReapingScale(Character character, ZDO zdo)
    {
        if (zdo == null || !HasModifier(zdo, ModifierMask.Reaping))
        {
            return false;
        }

        float scaleBonus = Mathf.Max(0f, zdo.GetFloat(ReapingScaleBonusKey, 0f));
        Vector3 baseScale = zdo.GetVec3(ReapingBaseScaleKey, Vector3.zero);
        if (scaleBonus <= 0f || baseScale == Vector3.zero)
        {
            return false;
        }

        if (CreatureLevelManager.IsDungeonCreature(character))
        {
            return false;
        }

        Vector3 targetScale = baseScale * (1f + scaleBonus);
        if (Approximately(character.transform.localScale, targetScale))
        {
            return false;
        }

        character.transform.localScale = targetScale;
        if (character.m_nview != null && character.m_nview.IsValid() && character.m_nview.IsOwner())
        {
            zdo.Set(ZDOVars.s_scaleHash, targetScale);
        }

        ScheduleReapingPhysicsSync();
        return true;
    }

    private static float EnsureReapingBaseMaxHealth(Character character, ZDO zdo)
    {
        float baseMaxHealth = zdo.GetFloat(ReapingBaseMaxHealthKey, 0f);
        if (baseMaxHealth > 0f)
        {
            return baseMaxHealth;
        }

        baseMaxHealth = character.GetMaxHealth();
        if (baseMaxHealth > 0f)
        {
            zdo.Set(ReapingBaseMaxHealthKey, baseMaxHealth);
        }

        return baseMaxHealth;
    }

    private static Vector3 EnsureReapingBaseScale(Character character, ZDO zdo)
    {
        Vector3 baseScale = zdo.GetVec3(ReapingBaseScaleKey, Vector3.zero);
        if (baseScale != Vector3.zero)
        {
            return baseScale;
        }

        baseScale = character.transform.localScale;
        if (baseScale != Vector3.zero)
        {
            zdo.Set(ReapingBaseScaleKey, baseScale);
        }

        return baseScale;
    }

    private static bool Approximately(Vector3 left, Vector3 right)
    {
        return Mathf.Approximately(left.x, right.x) &&
               Mathf.Approximately(left.y, right.y) &&
               Mathf.Approximately(left.z, right.z);
    }

    private static void ShowReapingHealText(Character character, float actualHeal)
    {
        if (actualHeal <= 0f || ZRoutedRpc.instance == null)
        {
            return;
        }

        Vector3 position = character.GetTopPoint();
        if (DamageText.instance != null)
        {
            DamageText.instance.ShowText(DamageText.TextType.Heal, position, actualHeal, false);
            return;
        }

        ZPackage package = new();
        package.Write((int)DamageText.TextType.Heal);
        package.Write(position);
        package.Write(actualHeal.ToString("0.#", CultureInfo.InvariantCulture));
        package.Write(false);
        ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, "RPC_DamageText", package);
    }

    internal static bool TryGetOmenEnforcerChance(ZDO zdo, out float chance)
    {
        chance = 0f;
        if (zdo == null ||
            !zdo.GetBool(AppliedKey, false) ||
            !HasModifier(GetStoredModifierMask(zdo), ModifierMask.Omen))
        {
            return false;
        }

        chance = Mathf.Clamp01(zdo.GetFloat(OmenPowerKey, OmenDefaultPower));
        return chance > 0f;
    }

    private static void ApplyRuntimeModifierStats(Character character, ZDO zdo)
    {
        if (CreatureLevelManager.IsFrozenKingPhaseTwo(character))
        {
            return;
        }

        TrackRuntimeModifiers(character, zdo);
        InitializeServerReflectionObservation(character, zdo);
        ApplyStoredReapingHealth(character, zdo);
        ApplyStoredReapingScale(character, zdo);
    }

    internal static void RefreshStoredReapingScale(Character character)
    {
        if (character == null || character.IsPlayer() ||
            CreatureLevelManager.IsFrozenKingPhaseTwo(character) ||
            !TryGetZdo(character, out ZDO zdo) ||
            !zdo.GetBool(AppliedKey, false))
        {
            return;
        }

        ZNetView? nview = character.m_nview;
        if (nview != null && nview.IsValid() && nview.IsOwner())
        {
            if (EnsureInheritedReapingBases(character, zdo))
            {
                ApplyStoredReapingHealth(character, zdo);
            }
        }

        ApplyStoredReapingScale(character, zdo);
    }

    private static bool EnsureInheritedReapingBases(Character character, ZDO zdo)
    {
        if (!HasModifier(zdo, ModifierMask.Reaping))
        {
            return false;
        }

        bool healthBaseInitialized = false;
        int id = character.GetInstanceID();
        if (PendingReapingHealthBonusRatios.TryGetValue(id, out float healthBonusRatio))
        {
            float targetBaseMaxHealth = character.GetMaxHealth();
            if (targetBaseMaxHealth > 0f)
            {
                zdo.Set(ReapingBaseMaxHealthKey, targetBaseMaxHealth);
                zdo.Set(ReapingBonusHealthKey, targetBaseMaxHealth * Mathf.Max(0f, healthBonusRatio));
                PendingReapingHealthBonusRatios.Remove(id);
                healthBaseInitialized = true;
            }
        }

        if (zdo.GetFloat(ReapingBonusHealthKey, 0f) > 0f && zdo.GetFloat(ReapingBaseMaxHealthKey, 0f) <= 0f)
        {
            healthBaseInitialized = EnsureReapingBaseMaxHealth(character, zdo) > 0f;
        }

        if (zdo.GetFloat(ReapingScaleBonusKey, 0f) > 0f && zdo.GetVec3(ReapingBaseScaleKey, Vector3.zero) == Vector3.zero)
        {
            EnsureReapingBaseScale(character, zdo);
        }

        return healthBaseInitialized;
    }

    internal static void UpdateEnemyHud(Character character, bool isMount)
    {
        if (character == null || character.IsPlayer() || EnemyHud.instance == null)
        {
            return;
        }

        if (!EnemyHud.instance.m_huds.TryGetValue(character, out var hud))
        {
            return;
        }

        if (isMount)
        {
            UpdateBlamerAlertIcon(hud, false);
            CreaturePovHud.Hide(hud);
            HideManagedHudContent(hud);
            SetResistanceTextActive(hud, false);
            return;
        }

        if (hud.m_gui == null)
        {
            return;
        }

        if (hud.m_name != null && CreatureKarmaManager.TryGetDisplayName(character, out string displayName))
        {
            hud.m_name.text = displayName;
        }

        CreaturePovHud.Row? pov = CreaturePovHud.Read(character, hud);

        bool levelSystem = CreatureLevelManager.IsLevelSystemEnabled();
        if (pov == null) CreaturePovHud.Hide(hud);
        if (!levelSystem && pov == null)
        {
            UpdateBlamerAlertIcon(hud, false);
            HideManagedHudContent(hud);
            UpdateResistanceHud(character, hud);
            return;
        }

        ModifierMask visibleModifiers = ModifierMask.None;
        bool hideDeathward = false;
        float armoredReduction = 0f, enragedBonus = 0f;
        bool blamerActive = false;
        if (levelSystem && !TryGetHudModifierState(
                character,
                hud.m_gui,
                out visibleModifiers,
                out hideDeathward,
                out armoredReduction,
                out enragedBonus,
                out blamerActive,
                out bool refreshed) &&
            refreshed &&
            character.m_nview != null &&
            character.m_nview.IsValid() &&
            character.m_nview.IsOwner())
        {
            TryRollModifiers(character);
            TryGetHudModifierState(
                character,
                hud.m_gui,
                out visibleModifiers,
                out hideDeathward,
                out armoredReduction,
                out enragedBonus,
                out blamerActive,
                out _);
        }

        UpdateBlamerAlertIcon(hud, blamerActive);

        bool hasModifiers = visibleModifiers != ModifierMask.None;
        bool isBossHud = character.IsBoss() || CreatureKarmaManager.IsBossHudOnly(character);
        int stars = Math.Max(0, character.GetLevel() - 1);
        if (isBossHud)
        {
            SetLevelContentActive(hud, false);
        }
        else
        {
            SetBossContentActive(hud, false);
        }

        HideVanillaLevelBlocks(hud);
        if (stars <= 0 && !hasModifiers && pov == null)
        {
            if (isBossHud)
            {
                SetBossContentActive(hud, false);
            }
            else
            {
                SetLevelContentActive(hud, false);
            }
            UpdateResistanceHud(character, hud);
            return;
        }

        RectTransform? content = EnsureHudContent(hud, isBossHud);
        if (content == null) return;
        if (!content.gameObject.activeSelf) content.gameObject.SetActive(true);
        var view = HudDecorations.GetValue(content, _ => new HudDecorationState());
        if (view.Sources == null) view.Sources = EnsureIconContainer(content);
        var sources = view.Sources;
        bool combined = isBossHud || pov != null;
        UpdateModifierIcons(sources, visibleModifiers, hideDeathward, armoredReduction, enragedBonus, combined);
        Image?[] cm = GetHudIconState(sources).Slots;
        int count = pov?.Sprites.Count ?? 0;
        foreach (Image? image in cm)
            if (image != null && image.enabled && image.sprite != null) count++;
        bool packedGrid = combined || count > ModifierGroupOrder.Length;
        if (sources.gameObject.activeSelf == packedGrid) sources.gameObject.SetActive(!packedGrid);

        RectTransform? bar = GetHealthRoot(hud.m_healthFast);
        float width = bar != null ? bar.rect.width : isBossHud ? BossContentWidth : LevelContentWidth;
        var layout = new CreatureHudLayout(isBossHud, width, stars, count);
        DrawHudContent(hud, content, view, stars, layout, packedGrid, pov?.Sprites, cm);
        if (pov != null)
        {
            pov.Content = content;
            pov.Grid = view.Grid;
            pov.Layout = layout;
            pov.Ready = true;
        }
        UpdateResistanceHud(character, hud);
        if (pov != null && content.parent is RectTransform parent &&
            HudContentStates.TryGetValue(parent, out HudContentState state))
            pov.Resistance = state.ResistanceText != null ? state.ResistanceText.rectTransform : null;
    }

    private static void DrawHudContent(EnemyHud.HudData hud, RectTransform content, HudDecorationState view,
        int stars, CreatureHudLayout layout, bool packedGrid, List<Sprite>? povSprites, Image?[] cm)
    {
        float height = layout.ContentHeight;
        if (!layout.Boss) height = Mathf.Max(height, LevelContentHeight);
        PositionHudContent(content, hud, layout.Boss ? BossContentWidth : LevelContentWidth,
            layout.EdgeOutset, height);
        ConfigureContentLayout(content);
        UpdateStarBadge(view, content, hud, stars, layout);
        if (packedGrid) view.Grid.Draw(content, layout, povSprites, cm);
        else view.Grid.Hide();
    }

    internal static void ResetHudDecorations(EnemyHud? enemyHud)
    {
        if (enemyHud == null) return;
        foreach (var hud in enemyHud.m_huds.Values)
        {
            RectTransform? parent = GetHudContentParent(hud);
            if (parent == null || !HudContentStates.TryGetValue(parent, out var state)) continue;
            if (state.LevelContent != null) state.LevelContent.gameObject.SetActive(false);
            if (state.BossContent != null) state.BossContent.gameObject.SetActive(false);
            if (state.ResistanceText != null) state.ResistanceText.gameObject.SetActive(false);
        }
    }

    private static void UpdateBlamerAlertIcon(EnemyHud.HudData hud, bool visible)
    {
        RectTransform? alerted = hud.m_alerted;
        if (alerted == null)
        {
            return;
        }

        if (!BlamerAlertIconStates.TryGetValue(alerted, out BlamerAlertIconState state))
        {
            if (!visible)
            {
                return;
            }

            state = new BlamerAlertIconState();
            BlamerAlertIconStates.Add(alerted, state);
        }

        if (state.Icon == null)
        {
            if (!visible)
            {
                return;
            }

            Transform? existing = alerted.Find(BlamerActiveIconName);
            Image? icon = existing != null ? existing.GetComponent<Image>() : null;
            if (icon == null)
            {
                GameObject iconObject = new(BlamerActiveIconName, typeof(RectTransform), typeof(Image));
                RectTransform iconRect = (RectTransform)iconObject.transform;
                iconRect.SetParent(alerted, false);
                icon = iconObject.GetComponent<Image>();
            }

            RectTransform rect = (RectTransform)icon.transform;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, BlamerActiveIconGap);
            rect.localScale = Vector3.one;
            icon.sprite = GetModifierIconSprite("blamer");
            icon.color = Color.white;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.enabled = true;
            state.Icon = icon;
            state.VisibilityInitialized = false;
        }

        Vector2 desiredSize = new(BlamerActiveIconSize, BlamerActiveIconSize);
        RectTransform activeIconRect = state.Icon.rectTransform;
        if (activeIconRect.sizeDelta != desiredSize)
        {
            activeIconRect.sizeDelta = desiredSize;
        }

        if (state.VisibilityInitialized && state.Visible == visible)
        {
            return;
        }

        state.Icon.gameObject.SetActive(visible);
        state.VisibilityInitialized = true;
        state.Visible = visible;
    }

    private static void HideVanillaLevelBlocks(EnemyHud.HudData hud)
    {
        if (hud.m_level2 != null)
        {
            hud.m_level2.gameObject.SetActive(false);
        }

        if (hud.m_level3 != null)
        {
            hud.m_level3.gameObject.SetActive(false);
        }
    }

    private static void HideManagedHudContent(EnemyHud.HudData hud)
    {
        SetLevelContentActive(hud, false);
        SetBossContentActive(hud, false);
    }

    private static void UpdateResistanceHud(Character character, EnemyHud.HudData hud)
    {
        if (hud.m_gui == null)
        {
            return;
        }

        float range = Mathf.Clamp(CreatureManagerPlugin.NormalCreatureNameplateRange.Value, 10f, 50f);
        if (CreatureManagerPlugin.ShowSneakHoverResistances?.Value != CreatureManagerPlugin.Toggle.On ||
            character.IsTamed() ||
            !ShouldShowResistanceHud(character, range))
        {
            SetResistanceTextActive(hud, false);
            return;
        }

        RectTransform? parent = GetResistanceHudParent(hud);
        if (parent == null)
        {
            return;
        }

        HudContentState state = HudContentStates.GetValue(parent, _ => new HudContentState());
        if (!TryBuildResistanceText(state, GetDisplayedDamageModifiers(character), out string resistanceText, out int lineCount))
        {
            SetResistanceTextActive(hud, false);
            return;
        }

        TextMeshProUGUI text = EnsureResistanceText(hud, parent, state);
        text.text = resistanceText;
        PositionResistanceText(text.rectTransform, hud, lineCount);
        text.gameObject.SetActive(true);
    }

    private static HitData.DamageModifiers GetDisplayedDamageModifiers(Character character)
    {
        HitData.DamageModifiers modifiers = character.m_damageModifiers;
        if (character.GetBaseAI() is not BaseAI baseAI ||
            !baseAI.IsAlerted() ||
            !TryGetZdo(character, out ZDO zdo) ||
            !HasModifier(zdo, ModifierMask.Chameleon) ||
            !CreatureLevelManager.AllowsModifierEffects(character))
        {
            return modifiers;
        }

        ChameleonDamageType type = GetChameleonDamageType(zdo);
        if (type != ChameleonDamageType.None)
        {
            SetChameleonDamageModifier(ref modifiers, type, HitData.DamageModifier.Immune);
        }

        return modifiers;
    }

    private static bool TryBuildResistanceText(
        HudContentState state,
        HitData.DamageModifiers modifiers,
        out string text,
        out int lineCount)
    {
        string?[] labels = state.ResistanceLabels ??= new string?[20];
        // Compare resolved labels so same-language reloads and other mods' localization changes stay live.
        bool changed = UpdateResistanceLabels(labels, 0, "$cm_damage_blunt", "blunt", modifiers.m_blunt);
        changed |= UpdateResistanceLabels(labels, 2, "$cm_damage_slash", "slash", modifiers.m_slash);
        changed |= UpdateResistanceLabels(labels, 4, "$cm_damage_pierce", "pierce", modifiers.m_pierce);
        changed |= UpdateResistanceLabels(labels, 6, "$cm_damage_chop", "chop", modifiers.m_chop);
        changed |= UpdateResistanceLabels(labels, 8, "$cm_damage_pickaxe", "pickaxe", modifiers.m_pickaxe);
        changed |= UpdateResistanceLabels(labels, 10, "$cm_damage_fire", "fire", modifiers.m_fire);
        changed |= UpdateResistanceLabels(labels, 12, "$cm_damage_frost", "frost", modifiers.m_frost);
        changed |= UpdateResistanceLabels(labels, 14, "$cm_damage_lightning", "lightning", modifiers.m_lightning);
        changed |= UpdateResistanceLabels(labels, 16, "$cm_damage_poison", "poison", modifiers.m_poison);
        changed |= UpdateResistanceLabels(labels, 18, "$cm_damage_spirit", "spirit", modifiers.m_spirit);
        if (changed)
        {
            StringBuilder builder = new();
            state.ResistanceLineCount = 0;
            for (int index = 0; index < labels.Length; index += 2)
            {
                if (labels[index] == null)
                {
                    continue;
                }

                if (builder.Length > 0)
                {
                    builder.AppendLine();
                }

                builder.Append(labels[index]);
                builder.Append(": ");
                builder.Append(labels[index + 1]);
                state.ResistanceLineCount++;
            }

            state.ResistanceContent = builder.ToString();
        }

        text = state.ResistanceContent;
        lineCount = state.ResistanceLineCount;
        return lineCount > 0;
    }

    private static bool UpdateResistanceLabels(
        string?[] labels,
        int index,
        string damageToken,
        string damageFallback,
        HitData.DamageModifier modifier)
    {
        bool visible = modifier is not (HitData.DamageModifier.Normal or HitData.DamageModifier.Ignore);
        string? damageLabel = visible ? CreatureLocalization.Localize(damageToken, damageFallback) : null;
        string? modifierLabel = visible ? GetLocalizedDamageModifier(modifier) : null;
        if (string.Equals(labels[index], damageLabel, StringComparison.Ordinal) &&
            string.Equals(labels[index + 1], modifierLabel, StringComparison.Ordinal))
        {
            return false;
        }

        labels[index] = damageLabel;
        labels[index + 1] = modifierLabel;
        return true;
    }

    private static string GetLocalizedDamageModifier(HitData.DamageModifier modifier)
    {
        return modifier switch
        {
            HitData.DamageModifier.Weak => CreatureLocalization.Localize("$cm_resistance_weak", "Weak"),
            HitData.DamageModifier.VeryWeak => CreatureLocalization.Localize("$cm_resistance_very_weak", "VeryWeak"),
            HitData.DamageModifier.Resistant => CreatureLocalization.Localize("$cm_resistance_resistant", "Resistant"),
            HitData.DamageModifier.VeryResistant => CreatureLocalization.Localize("$cm_resistance_very_resistant", "VeryResistant"),
            HitData.DamageModifier.Immune => CreatureLocalization.Localize("$cm_resistance_immune", "Immune"),
            HitData.DamageModifier.SlightlyResistant => nameof(HitData.DamageModifier.SlightlyResistant),
            HitData.DamageModifier.SlightlyWeak => nameof(HitData.DamageModifier.SlightlyWeak),
            _ => modifier.ToString()
        };
    }

    private static bool ShouldShowResistanceHud(Character character, float range)
    {
        Player? player = Player.m_localPlayer;
        if (player == null || !IsPlayerSneakingForFrame(player))
        {
            return false;
        }

        if (Vector3.Distance(player.transform.position, character.transform.position) > range)
        {
            return false;
        }

        Character? hovered = GetHoveredCharacterForFrame(range);
        return hovered == character;
    }

    private static bool IsPlayerSneakingForFrame(Player player)
    {
        int frame = Time.frameCount;
        if (CachedSneakFrame == frame)
        {
            return CachedSneakState;
        }

        CachedSneakFrame = frame;
        CachedSneakState = IsPlayerSneaking(player);
        return CachedSneakState;
    }

    private static bool IsPlayerSneaking(Player player)
    {
        if (!SneakMemberLookupDone)
        {
            Type playerType = typeof(Player);
            foreach (string methodName in SneakMethodNames)
            {
                MethodInfo? method = playerType.GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (method != null && method.ReturnType == typeof(bool) && method.GetParameters().Length == 0)
                {
                    CachedSneakMethod = method;
                    break;
                }
            }

            if (CachedSneakMethod == null)
            {
                foreach (string fieldName in SneakFieldNames)
                {
                    FieldInfo? field = playerType.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (field != null && field.FieldType == typeof(bool))
                    {
                        CachedSneakField = field;
                        break;
                    }
                }
            }

            SneakMemberLookupDone = true;
        }

        try
        {
            if (CachedSneakMethod != null)
            {
                return CachedSneakMethod.Invoke(player, Array.Empty<object>()) is true;
            }

            if (CachedSneakField != null)
            {
                return CachedSneakField.GetValue(player) is true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static Character? GetHoveredCharacter(float range)
    {
        if (GameCamera.instance == null)
        {
            return null;
        }

        if (HoverRaycastMask < 0)
        {
            HoverRaycastMask = LayerMask.GetMask(
                "item",
                "piece",
                "piece_nonsolid",
                "Default",
                "static_solid",
                "Default_small",
                "character",
                "character_net",
                "terrain",
                "vehicle",
                "character_trigger");
        }

        Transform cameraTransform = GameCamera.instance.transform;
        RaycastHit[] hits = Physics.RaycastAll(cameraTransform.position, cameraTransform.forward, range, HoverRaycastMask);
        Array.Sort(hits, (left, right) => left.distance.CompareTo(right.distance));

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.collider.GetComponent<EffectArea>() != null)
            {
                continue;
            }

            Character? character = hit.collider.GetComponentInParent<Character>();
            if (character == null || character.IsPlayer())
            {
                continue;
            }

            return character;
        }

        return null;
    }

    private static Character? GetHoveredCharacterForFrame(float range)
    {
        int frame = Time.frameCount;
        if (CachedHoverFrame == frame && Mathf.Approximately(CachedHoverRange, range))
        {
            return CachedHoverValid ? CachedHoveredCharacter : null;
        }

        CachedHoverFrame = frame;
        CachedHoverRange = range;
        CachedHoveredCharacter = GetHoveredCharacter(range);
        CachedHoverValid = CachedHoveredCharacter != null;
        return CachedHoveredCharacter;
    }

    private static TextMeshProUGUI EnsureResistanceText(EnemyHud.HudData hud, RectTransform parent, HudContentState state)
    {
        if (!state.ResistanceTextSearched)
        {
            state.ResistanceTextSearched = true;
            Transform existing = parent.Find(ResistanceTextName);
            if (existing != null)
            {
                state.ResistanceText = existing.GetComponent<TextMeshProUGUI>();
                ConfigureResistanceText(state.ResistanceText, hud.m_name);
            }
        }

        if (state.ResistanceText != null)
        {
            return state.ResistanceText;
        }

        GameObject textObject = new(ResistanceTextName, typeof(RectTransform));
        textObject.SetActive(false);
        RectTransform rect = (RectTransform)textObject.transform;
        rect.SetParent(parent, false);
        rect.SetAsLastSibling();

        TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();
        ConfigureResistanceText(text, hud.m_name);

        Outline outline = textObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        outline.effectDistance = new Vector2(1f, -1f);
        outline.useGraphicAlpha = true;
        textObject.SetActive(true);
        state.ResistanceText = text;
        return text;
    }

    private static void ConfigureResistanceText(TextMeshProUGUI text, TextMeshProUGUI? nameText)
    {
        ApplyHudFont(text, nameText);

        text.raycastTarget = false;
        text.enableAutoSizing = false;
        text.fontSize = 12f;
        text.alignment = TextAlignmentOptions.Top;
        text.color = new Color(0.86f, 0.95f, 1f, 0.95f);
        text.richText = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
    }

    private static RectTransform? GetResistanceHudParent(EnemyHud.HudData hud)
    {
        return GetHudContentParent(hud);
    }

    private static void PositionResistanceText(RectTransform rect, EnemyHud.HudData hud, int lineCount)
    {
        RectTransform? parent = rect.parent as RectTransform;
        float height = Mathf.Max(ResistanceLineHeight, ResistanceLineHeight * Mathf.Max(1, lineCount));
        float contentHeight = CreaturePovHud.ContentHeight(hud) ?? GetActiveLevelContentHeight(parent);
        contentHeight += CreaturePovHud.ResistanceOffset(hud);
        RectTransform? healthRect = GetHealthRoot(hud.m_healthFast);
        if (parent != null && healthRect != null && healthRect.parent == parent)
        {
            float width = Mathf.Max(ResistanceTextMinWidth, Mathf.Max(healthRect.rect.width, healthRect.sizeDelta.x));
            float healthHeight = Mathf.Max(1f, Mathf.Max(healthRect.rect.height, healthRect.sizeDelta.y));
            float healthBottom = healthRect.anchoredPosition.y - healthRect.pivot.y * healthHeight;
            ApplyRectLayout(
                rect,
                healthRect.anchorMin,
                healthRect.anchorMax,
                new Vector2(0.5f, 1f),
                new Vector2(
                    healthRect.anchoredPosition.x,
                    healthBottom - LevelContentBelowHealthGap - contentHeight - ResistanceTextGap),
                new Vector2(width, height));
            return;
        }

        RectTransform? nameRect = hud.m_name != null ? hud.m_name.rectTransform : null;
        if (parent != null && nameRect != null && nameRect.parent == parent)
        {
            float nameHeight = Mathf.Max(1f, Mathf.Max(nameRect.rect.height, nameRect.sizeDelta.y));
            float nameBottom = nameRect.anchoredPosition.y - nameRect.pivot.y * nameHeight;
            ApplyRectLayout(
                rect,
                nameRect.anchorMin,
                nameRect.anchorMax,
                new Vector2(0.5f, 1f),
                new Vector2(
                    nameRect.anchoredPosition.x,
                    nameBottom - contentHeight - ResistanceTextGap),
                new Vector2(Mathf.Max(ResistanceTextMinWidth, Mathf.Max(nameRect.rect.width, nameRect.sizeDelta.x)), height));
            return;
        }

        ApplyRectLayout(
            rect,
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 1f),
            new Vector2(0f, -contentHeight - ResistanceTextGap),
            new Vector2(ResistanceTextMinWidth, height));
    }

    private static float GetActiveLevelContentHeight(RectTransform? parent)
    {
        if (parent == null)
        {
            return LevelContentHeight;
        }

        Transform? content = parent.Find(LevelContentName);
        if (content == null || !content.gameObject.activeSelf)
        {
            content = parent.Find(BossLevelContentName);
        }

        if (content == null || !content.gameObject.activeSelf)
        {
            return LevelContentHeight;
        }

        return ((RectTransform)content).sizeDelta.y;
    }

    private static void SetResistanceTextActive(EnemyHud.HudData hud, bool active)
    {
        RectTransform? parent = GetResistanceHudParent(hud);
        if (parent == null)
        {
            return;
        }

        HudContentState state = HudContentStates.GetValue(parent, _ => new HudContentState());
        if (!state.ResistanceTextSearched)
        {
            state.ResistanceTextSearched = true;
            Transform existing = parent.Find(ResistanceTextName);
            state.ResistanceText = existing != null ? existing.GetComponent<TextMeshProUGUI>() : null;
        }

        if (state.ResistanceText != null && state.ResistanceText.gameObject.activeSelf != active)
        {
            state.ResistanceText.gameObject.SetActive(active);
        }
    }

    private static void SetBossContentActive(EnemyHud.HudData hud, bool active)
    {
        RectTransform? parent = GetHudContentParent(hud);
        if (parent == null)
        {
            return;
        }

        HudContentState state = HudContentStates.GetValue(parent, _ => new HudContentState());
        if (!state.BossContentSearched)
        {
            state.BossContentSearched = true;
            state.BossContent = parent.Find(BossLevelContentName) as RectTransform;
        }

        if (state.BossContent != null && state.BossContent.gameObject.activeSelf != active)
        {
            state.BossContent.gameObject.SetActive(active);
        }
    }

    private static void SetLevelContentActive(EnemyHud.HudData hud, bool active)
    {
        RectTransform? parent = GetHudContentParent(hud);
        if (parent == null)
        {
            return;
        }

        HudContentState state = HudContentStates.GetValue(parent, _ => new HudContentState());
        if (!state.LevelContentSearched)
        {
            state.LevelContentSearched = true;
            state.LevelContent = parent.Find(LevelContentName) as RectTransform;
        }

        if (state.LevelContent != null && state.LevelContent.gameObject.activeSelf != active)
        {
            state.LevelContent.gameObject.SetActive(active);
        }
    }

    private static bool TryFindVanillaStarSlot(RectTransform? block, ref RectTransform? sourceBlock, ref Vector2 sourceCenter, ref float bestScore)
    {
        if (block == null)
        {
            return false;
        }

        Image[] images = block.GetComponentsInChildren<Image>(true);
        bool found = false;
        foreach (Image image in images)
        {
            if (!image.gameObject.name.StartsWith("star", StringComparison.OrdinalIgnoreCase) || image.sprite == null)
            {
                continue;
            }

            float score = GetStarImageScore(image.color);
            if (score <= bestScore)
            {
                continue;
            }

            sourceBlock = block;
            sourceCenter = GetRelativeCenter(block, image.rectTransform);
            bestScore = score;
            found = true;
        }

        return found;
    }

    private static float GetStarImageScore(Color color)
    {
        float brightest = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
        float darkest = Mathf.Min(color.r, Mathf.Min(color.g, color.b));
        float yellowBias = Mathf.Max(0f, color.r + color.g - color.b);
        return color.a * (brightest + brightest - darkest + yellowBias);
    }

    private static RectTransform? EnsureHudContent(EnemyHud.HudData hud, bool boss)
    {
        RectTransform? parent = GetHudContentParent(hud);
        if (parent == null) return null;
        HudContentState state = HudContentStates.GetValue(parent, _ => new HudContentState());
        ref RectTransform? content = ref (boss ? ref state.BossContent : ref state.LevelContent);
        if (content != null) return content;
        string name = boss ? BossLevelContentName : LevelContentName;
        content = parent.Find(name) as RectTransform;
        if (content == null)
        {
            content = (RectTransform)new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup)).transform;
            content.SetParent(parent, false);
        }
        if (boss) state.BossContentSearched = true;
        else state.LevelContentSearched = true;
        return content;
    }

    private static void ConfigureContentLayout(RectTransform content)
    {
        HorizontalLayoutGroup layout = content.GetComponent<HorizontalLayoutGroup>();
        if (layout == null)
        {
            return;
        }

        layout.childAlignment = TextAnchor.UpperLeft;
        layout.spacing = 0f;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        if (layout.padding.left != 0 ||
            layout.padding.right != 0 ||
            layout.padding.top != 0 ||
            layout.padding.bottom != 0)
        {
            layout.padding = new RectOffset(0, 0, 0, 0);
        }
    }

    private static RectTransform? GetHudContentParent(EnemyHud.HudData hud)
    {
        RectTransform? healthRoot = GetHealthRoot(hud.m_healthFast);
        if (healthRoot != null && healthRoot.parent is RectTransform healthParent)
        {
            return healthParent;
        }

        if (hud.m_level2 != null && hud.m_level2.parent is RectTransform level2Parent)
        {
            return level2Parent;
        }

        if (hud.m_level3 != null && hud.m_level3.parent is RectTransform level3Parent)
        {
            return level3Parent;
        }

        if (hud.m_name != null && hud.m_name.rectTransform.parent is RectTransform nameParent)
        {
            return nameParent;
        }

        return hud.m_gui != null && hud.m_gui.transform is RectTransform guiRect
            ? guiRect
            : null;
    }

    private static RectTransform? GetHealthRoot(GuiBar? healthFast)
    {
        if (healthFast == null)
        {
            return null;
        }

        RectTransform? healthBar = healthFast.transform as RectTransform;
        return healthBar != null ? healthBar.parent as RectTransform : null;
    }

    private static void PositionHudContent(
        RectTransform content,
        EnemyHud.HudData hud,
        float fallbackWidth,
        float edgeOutset,
        float contentHeight)
    {
        RectTransform? parent = content.parent as RectTransform;
        RectTransform? healthRect = GetHealthRoot(hud.m_healthFast);
        if (parent != null && healthRect != null && healthRect.parent == parent)
        {
            PositionAtHudReference(content, healthRect, 1f, edgeOutset, contentHeight, below: true);
            return;
        }

        RectTransform? levelReference = hud.m_level2 != null && hud.m_level2.parent == parent
            ? hud.m_level2
            : hud.m_level3 != null && hud.m_level3.parent == parent ? hud.m_level3 : null;
        if (levelReference != null)
        {
            PositionAtHudReference(content, levelReference, fallbackWidth, edgeOutset, contentHeight, below: false);
            return;
        }

        RectTransform? nameRect = hud.m_name != null ? hud.m_name.rectTransform : null;
        if (parent != null && nameRect != null && nameRect.parent == parent)
        {
            PositionAtHudReference(content, nameRect, fallbackWidth, edgeOutset, contentHeight, below: true);
            return;
        }

        ApplyRectLayout(
            content,
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            Vector2.zero,
            new Vector2(fallbackWidth + 2f * edgeOutset, contentHeight));
    }

    private static void PositionAtHudReference(
        RectTransform content,
        RectTransform reference,
        float minimumWidth,
        float edgeOutset,
        float contentHeight,
        bool below)
    {
        Vector2 pivot = reference.pivot;
        Vector2 position = reference.anchoredPosition;
        // The width is already measured. Use a fixed horizontal anchor even on stretched bars.
        Vector2 anchorMin = reference.anchorMin;
        Vector2 anchorMax = reference.anchorMax;
        anchorMin.x = anchorMax.x = Mathf.LerpUnclamped(anchorMin.x, anchorMax.x, pivot.x);
        float width = Mathf.Max(minimumWidth, reference.rect.width) + 2f * edgeOutset;
        position.x += (2f * pivot.x - 1f) * edgeOutset;
        if (below)
        {
            float referenceHeight = Mathf.Max(1f, Mathf.Max(reference.rect.height, reference.sizeDelta.y));
            position.y -= pivot.y * referenceHeight + LevelContentBelowHealthGap + (1f - pivot.y) * contentHeight;
        }
        ApplyRectLayout(content, anchorMin, anchorMax, pivot, position, new Vector2(width, contentHeight));
    }

    private static void ApplyRectLayout(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPosition, Vector2 sizeDelta)
    {
        SetRectValue(rect, anchorMin, anchorMax, pivot, anchoredPosition);
        if (rect.sizeDelta != sizeDelta)
        {
            rect.sizeDelta = sizeDelta;
        }
    }

    private static void SetRectValue(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPosition)
    {
        if (rect.anchorMin != anchorMin) rect.anchorMin = anchorMin;
        if (rect.anchorMax != anchorMax) rect.anchorMax = anchorMax;
        if (rect.pivot != pivot) rect.pivot = pivot;
        if (rect.anchoredPosition != anchoredPosition) rect.anchoredPosition = anchoredPosition;
    }

    private static void UpdateStarBadge(
        HudDecorationState view, RectTransform content, EnemyHud.HudData hud, int stars, CreatureHudLayout layout)
    {
        if (view.LastStars == stars && view.LastColumns == layout.StarColumns && view.LastPitch == layout.StarPitch &&
            view.StarGroup != null && view.Number != null && view.Number.gameObject.activeSelf == layout.NumberBadge) return;
        if (view.StarGroup == null)
        {
            view.Stars.Clear();
            view.StarGroup = EnsureStarGroup(content);
        }
        if (view.Number == null) view.Number = EnsureStarNumber(content, hud.m_name);
        RectTransform group = view.StarGroup;
        TextMeshProUGUI number = view.Number;
        if (layout.Stars > 0) SetStarSlots(view, group, hud.m_level2, hud.m_level3, layout);
        group.gameObject.SetActive(stars > 0);
        number.gameObject.SetActive(layout.NumberBadge);
        if (layout.NumberBadge)
        {
            number.text = stars.ToString(CultureInfo.InvariantCulture);
            ConfigureStarNumber(number);
        }
        view.LastStars = stars;
        view.LastColumns = layout.StarColumns;
        view.LastPitch = layout.StarPitch;
    }

    private static RectTransform EnsureStarGroup(RectTransform content)
    {
        Transform existing = content.Find(StarGroupName);
        if (existing != null)
        {
            return (RectTransform)existing;
        }

        GameObject starObject = new(StarGroupName, typeof(RectTransform), typeof(LayoutElement));
        RectTransform rect = (RectTransform)starObject.transform;
        rect.SetParent(content, false);
        float starSize = StarIconSize;
        rect.sizeDelta = new Vector2(starSize, starSize);

        LayoutElement layout = starObject.GetComponent<LayoutElement>();
        layout.minWidth = starSize;
        layout.preferredWidth = starSize;
        layout.minHeight = starSize;
        layout.preferredHeight = starSize;
        return rect;
    }

    private static void SetStarSlots(HudDecorationState view, RectTransform starGroup, RectTransform? level2,
        RectTransform? level3, CreatureHudLayout layout)
    {
        if (view.Stars.Count == 0)
            for (int i = 0; i < starGroup.childCount; i++) view.Stars.Add((RectTransform)starGroup.GetChild(i));
        if (view.Stars.Count == 0)
        {
            RectTransform? sourceBlock = null;
            Vector2 sourceCenter = Vector2.zero;
            float score = -1f;
            TryFindVanillaStarSlot(level2, ref sourceBlock, ref sourceCenter, ref score);
            TryFindVanillaStarSlot(level3, ref sourceBlock, ref sourceCenter, ref score);
            TryFindTemplateVanillaStarSlot(ref sourceBlock, ref sourceCenter, ref score);
            RectTransform firstSlot = CreateStarSlot(starGroup, 1);
            view.Stars.Add(firstSlot);
            if (sourceBlock != null)
            {
                foreach (Image image in sourceBlock.GetComponentsInChildren<Image>(true))
                {
                    if (!image.gameObject.name.StartsWith("star", StringComparison.OrdinalIgnoreCase) || image.sprite == null)
                    {
                        continue;
                    }

                    Vector2 center = GetRelativeCenter(sourceBlock, image.rectTransform);
                    if (Vector2.Distance(center, sourceCenter) <= StarLayerTolerance)
                    {
                        CopyStarLayer(firstSlot, sourceBlock, sourceCenter, image);
                    }
                }
            }

            if (firstSlot.childCount == 0)
            {
                CreateFallbackStarLayer(firstSlot);
            }
        }

        while (view.Stars.Count < layout.Stars)
        {
            var clone = UnityEngine.Object.Instantiate(view.Stars[0], starGroup, false);
            view.Stars.Add(clone);
            clone.name = StarSlotNamePrefix + view.Stars.Count;
        }
        Vector2 size = new((Math.Min(layout.Stars, layout.StarColumns) - 1) * layout.StarPitch + layout.StarSize, layout.StarHeight);
        starGroup.sizeDelta = size;
        LayoutElement element = starGroup.GetComponent<LayoutElement>();
        element.minWidth = element.preferredWidth = size.x;
        element.minHeight = element.preferredHeight = size.y;
        for (int i = 0; i < view.Stars.Count; i++)
        {
            RectTransform slot = view.Stars[i];
            slot.gameObject.SetActive(i < layout.Stars);
            if (i >= layout.Stars) continue;
            slot.anchorMin = slot.anchorMax = Vector2.up;
            slot.localScale = Vector3.one * ((float)layout.StarSize / StarLayerBaseSize);
            slot.anchoredPosition = layout.StarPosition(i);
        }
        LayoutRebuilder.MarkLayoutForRebuild(starGroup);
    }

    private static RectTransform CreateStarSlot(RectTransform starGroup, int index)
    {
        GameObject slotObject = new(StarSlotNamePrefix + index, typeof(RectTransform));
        RectTransform slot = (RectTransform)slotObject.transform;
        slot.SetParent(starGroup, false);
        slot.anchorMin = new Vector2(0.5f, 0.5f);
        slot.anchorMax = new Vector2(0.5f, 0.5f);
        slot.pivot = new Vector2(0.5f, 0.5f);
        slot.sizeDelta = new Vector2(StarLayerBaseSize, StarLayerBaseSize);
        return slot;
    }

    private static void CreateFallbackStarLayer(RectTransform slot)
    {
        GameObject layerObject = new("CreatureManager_FallbackStar", typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)layerObject.transform;
        rect.SetParent(slot, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(StarLayerBaseSize, StarLayerBaseSize);

        Image image = layerObject.GetComponent<Image>();
        image.sprite = GetFallbackStarSprite();
        image.color = Color.white;
        image.preserveAspect = true;
        image.raycastTarget = false;
    }

    private static void TryFindTemplateVanillaStarSlot(ref RectTransform? sourceBlock, ref Vector2 sourceCenter, ref float score)
    {
        GameObject? template = EnemyHud.instance != null ? EnemyHud.instance.m_baseHud : null;
        if (template == null)
        {
            return;
        }

        TryFindVanillaStarSlot(template.transform.Find("level_2") as RectTransform, ref sourceBlock, ref sourceCenter, ref score);
        TryFindVanillaStarSlot(template.transform.Find("level_3") as RectTransform, ref sourceBlock, ref sourceCenter, ref score);
    }

    private static void CopyStarLayer(RectTransform starGroup, RectTransform sourceBlock, Vector2 sourceCenter, Image source)
    {
        GameObject layerObject = new($"CreatureManager_{source.gameObject.name}", typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)layerObject.transform;
        rect.SetParent(starGroup, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = source.rectTransform.pivot;

        Vector2 center = GetRelativeCenter(sourceBlock, source.rectTransform);
        rect.anchoredPosition = center - sourceCenter;
        rect.sizeDelta = new Vector2(
            Mathf.Max(1f, source.rectTransform.rect.width),
            Mathf.Max(1f, source.rectTransform.rect.height));
        rect.localScale = source.rectTransform.localScale;

        Image image = layerObject.GetComponent<Image>();
        image.sprite = source.sprite;
        image.color = source.color;
        image.material = source.material;
        image.type = source.type;
        image.preserveAspect = source.preserveAspect;
        image.fillCenter = source.fillCenter;
        image.fillMethod = source.fillMethod;
        image.fillAmount = source.fillAmount;
        image.fillClockwise = source.fillClockwise;
        image.fillOrigin = source.fillOrigin;
        image.raycastTarget = false;
    }

    private static Vector2 GetRelativeCenter(RectTransform root, RectTransform rect)
    {
        Vector3[] corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        Vector3 center = (corners[0] + corners[2]) * 0.5f;
        Vector3 local = root.InverseTransformPoint(center);
        return new Vector2(local.x, local.y);
    }

    private static TextMeshProUGUI EnsureStarNumber(RectTransform content, TextMeshProUGUI? nameText)
    {
        Transform existing = content.Find(StarNumberName);
        if (existing != null)
        {
            return existing.GetComponent<TextMeshProUGUI>();
        }

        GameObject numberObject = new(StarNumberName, typeof(RectTransform), typeof(LayoutElement));
        numberObject.SetActive(false);
        RectTransform rect = (RectTransform)numberObject.transform;
        rect.SetParent(content, false);

        TextMeshProUGUI number = numberObject.AddComponent<TextMeshProUGUI>();
        ApplyHudFont(number, nameText);

        number.raycastTarget = false;
        number.enableAutoSizing = false;
        number.alignment = TextAlignmentOptions.MidlineLeft;
        number.color = new Color(1f, 0.74f, 0.24f, 1f);
        number.textWrappingMode = TextWrappingModes.NoWrap;
        number.overflowMode = TextOverflowModes.Overflow;

        ConfigureStarNumber(number);
        numberObject.SetActive(true);
        return number;
    }

    private static void ConfigureStarNumber(TextMeshProUGUI number)
    {
        float starSize = StarIconSize;
        float scale = starSize / StarLayerBaseSize;
        float fontSize = StarNumberBaseFontSize * scale;
        if (!Mathf.Approximately(number.fontSize, fontSize))
        {
            number.fontSize = fontSize;
        }

        int characterCount = Mathf.Max(1, number.text?.Length ?? 0);
        float estimatedTextWidth = characterCount * fontSize * 0.65f;
        float width = Mathf.Max(StarNumberBaseWidth * scale, estimatedTextWidth + 2f * scale);
        float height = Mathf.Max(LevelContentHeight, starSize);
        Vector2 desiredSize = new(width, height);
        RectTransform rect = number.rectTransform;
        bool geometryChanged = false;
        if (rect.sizeDelta != desiredSize)
        {
            rect.sizeDelta = desiredSize;
            geometryChanged = true;
        }

        LayoutElement layout = number.GetComponent<LayoutElement>();
        if (!Mathf.Approximately(layout.minWidth, width) ||
            !Mathf.Approximately(layout.preferredWidth, width) ||
            !Mathf.Approximately(layout.minHeight, height) ||
            !Mathf.Approximately(layout.preferredHeight, height))
        {
            layout.minWidth = width;
            layout.preferredWidth = width;
            layout.minHeight = height;
            layout.preferredHeight = height;
            geometryChanged = true;
        }

        if (geometryChanged && rect.parent is RectTransform content)
        {
            LayoutRebuilder.MarkLayoutForRebuild(content);
        }
    }

    private static RectTransform EnsureIconContainer(RectTransform row)
    {
        Transform existing = row.Find(IconContainerName);
        if (existing != null)
        {
            RectTransform existingContainer = (RectTransform)existing;
            EnsureModifierSlots(existingContainer);
            return existingContainer;
        }

        GameObject containerObject = new(IconContainerName, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        RectTransform container = (RectTransform)containerObject.transform;
        container.SetParent(row, false);
        container.SetAsLastSibling();

        ConfigureIconContainer(container);
        EnsureModifierSlots(container);
        return container;
    }

    private static void ConfigureIconContainer(RectTransform container)
    {
        int width = ModifierIconSize * ModifierGroupOrder.Length;
        int height = ModifierIconSize;
        SetRectValue(container, Vector2.one, Vector2.one, Vector2.one, Vector2.zero);

        LayoutElement layoutElement = container.GetComponent<LayoutElement>();
        // Keep the right-aligned modifier block independent so it may overlap without moving the left star block.
        layoutElement.ignoreLayout = true;

        Vector2 desiredSize = new(width, height);
        bool geometryChanged = false;
        if (container.sizeDelta != desiredSize)
        {
            container.sizeDelta = desiredSize;
            geometryChanged = true;
        }

        HorizontalLayoutGroup layout = container.GetComponent<HorizontalLayoutGroup>();
        if (layout.childAlignment != TextAnchor.MiddleRight) layout.childAlignment = TextAnchor.MiddleRight;
        if (layout.spacing != 0f) layout.spacing = 0f;
        if (layout.childControlWidth) layout.childControlWidth = false;
        if (layout.childControlHeight) layout.childControlHeight = false;
        if (layout.childForceExpandWidth) layout.childForceExpandWidth = false;
        if (layout.childForceExpandHeight) layout.childForceExpandHeight = false;
        if (layout.padding.left != 0 || layout.padding.right != 0 || layout.padding.top != 0 || layout.padding.bottom != 0)
        {
            layout.padding = new RectOffset(0, 0, 0, 0);
        }

        if (!Mathf.Approximately(layoutElement.minWidth, width) ||
            !Mathf.Approximately(layoutElement.preferredWidth, width) ||
            !Mathf.Approximately(layoutElement.minHeight, height) ||
            !Mathf.Approximately(layoutElement.preferredHeight, height))
        {
            layoutElement.minWidth = width;
            layoutElement.preferredWidth = width;
            layoutElement.minHeight = height;
            layoutElement.preferredHeight = height;
            geometryChanged = true;
        }

        if (geometryChanged)
        {
            LayoutRebuilder.MarkLayoutForRebuild(container);
        }
    }

    internal static void UpdateEnemyHuds(EnemyHud enemyHud)
    {
        if (enemyHud == null)
        {
            return;
        }

        var blindness = CreatureBlindingView.Active;
        bool adjustEpicMmo = CreatureEpicMmoHud.BeginUpdate();
        try
        {
            foreach (var hud in enemyHud.m_huds)
            {
                if (adjustEpicMmo)
                {
                    CreatureEpicMmoHud.Update(hud.Key, hud.Value.m_name != null ? hud.Value.m_name.rectTransform : null, hud.Value.m_isMount);
                }
                blindness?.FilterHud(hud.Value.m_gui, hud.Key);
                UpdateEnemyHud(hud.Key, hud.Value.m_isMount);
            }
        }
        finally
        {
            if (adjustEpicMmo) CreatureEpicMmoHud.EndUpdate();
        }
    }

    private static bool TryGetHudModifierState(
        Character character,
        GameObject hudGui,
        out ModifierMask visible,
        out bool hideDeathward,
        out float armoredReduction,
        out float enragedBonus,
        out bool blamerActive,
        out bool refreshed)
    {
        int id = character.GetInstanceID();
        float now = Time.unscaledTime;
        if (ModifierHudRefreshStates.TryGetValue(id, out ModifierHudRefreshState cached) &&
            ReferenceEquals(cached.Character, character) &&
            ReferenceEquals(cached.HudGui, hudGui) &&
            now < cached.NextRefreshTime)
        {
            visible = cached.Visible;
            hideDeathward = cached.HideDeathward;
            armoredReduction = cached.ArmoredReduction;
            enragedBonus = cached.EnragedBonus;
            blamerActive = cached.BlamerActive;
            refreshed = false;
            return cached.Result;
        }

        refreshed = true;
        bool result = ComputeHudModifierState(character, out visible, out hideDeathward, out armoredReduction, out enragedBonus, out blamerActive);
        if (!ModifierHudRefreshStates.TryGetValue(id, out cached) || !ReferenceEquals(cached.Character, character))
        {
            cached = new ModifierHudRefreshState { Character = character };
            ModifierHudRefreshStates[id] = cached;
        }

        cached.HudGui = hudGui;
        cached.NextRefreshTime = now + HudModifierRefreshInterval;
        cached.Result = result;
        cached.Visible = visible;
        cached.HideDeathward = hideDeathward;
        cached.ArmoredReduction = armoredReduction;
        cached.EnragedBonus = enragedBonus;
        cached.BlamerActive = blamerActive;
        return result;
    }

    private static bool ComputeHudModifierState(
        Character character,
        out ModifierMask visible,
        out bool hideDeathward,
        out float armoredReduction,
        out float enragedBonus,
        out bool blamerActive)
    {
        visible = ModifierMask.None;
        hideDeathward = false;
        armoredReduction = 0f;
        enragedBonus = 0f;
        blamerActive = false;
        if (!TryGetZdo(character, out ZDO zdo))
        {
            return false;
        }

        if (!zdo.GetBool(AppliedKey, false))
        {
            return false;
        }

        ModifierMask stored = GetStoredModifierMask(zdo);
        if (stored != ModifierMask.None && !CreatureLevelManager.AllowsModifierEffects(character))
        {
            return true;
        }

        if (HasModifier(stored, ModifierMask.Armored))
        {
            armoredReduction = Mathf.Clamp01(zdo.GetFloat(ArmoredReductionKey, ArmoredDefaultPower));
        }

        if (HasModifier(stored, ModifierMask.Enraged))
        {
            enragedBonus = ClampBonus(zdo.GetFloat(EnragedBonusKey, EnragedDefaultPower));
        }

        blamerActive = HasModifier(stored, ModifierMask.Blamer) && IsBlamerFleeing(zdo);

        foreach (ModifierSpec spec in ModifierSpecs)
        {
            if (IsModifierVisible(stored, zdo, spec))
            {
                visible |= spec.Mask;
            }
        }

        hideDeathward = HasModifier(visible, ModifierMask.Deathward) &&
                        zdo.GetFloat(DeathwardNextReadyTimeKey) > GetNetworkTimeSeconds();
        return true;
    }

    private static bool IsModifierVisible(ModifierMask stored, ZDO zdo, ModifierSpec spec)
    {
        if (!HasModifier(stored, spec.Mask))
        {
            return false;
        }

        if (spec.Mask == ModifierMask.Deathward && !HasDeathwardCharges(zdo))
        {
            return false;
        }

        if (spec.Mask == ModifierMask.Necromancer && !CreatureNecromancer.HasRemainingRaises(zdo, GetNecromancerRaiseLimit(zdo)))
        {
            return false;
        }

        return HasConfiguredEffect(zdo, spec);
    }

    // Spent charges hide the icon but still contributed to the fight.
    private static bool HasConfiguredEffect(ZDO zdo, ModifierSpec spec)
    {
        if (spec.Mask == ModifierMask.Reaping)
        {
            return HasStoredReapingSettings(zdo);
        }

        if (spec.Mask == ModifierMask.Chameleon)
        {
            return GetChameleonDamageType(zdo) != ChameleonDamageType.None;
        }

        if (spec.Mask is ModifierMask.Undodgeable or ModifierMask.Homing)
        {
            // Zero still bypasses dodge invulnerability or gives weak tracking on every shot.
            return true;
        }

        if (spec.ProcChanceKey is { } chanceKey && zdo.GetFloat(chanceKey, DefaultAfflictionProcChance * 100f) <= 0f)
            return false;
        if (spec.Mask == ModifierMask.Disorienting) return true;
        if (spec.Mask == ModifierMask.Reflection && zdo.GetFloat(ReflectionChanceKey, 0f) <= 0f) return false;
        if (zdo.GetFloat(spec.PowerKey, 0f) > 0f) return true;
        return spec.Mask switch
        {
            ModifierMask.Crippling => zdo.GetFloat(CripplingJumpPowerKey, 0f) > 0f,
            ModifierMask.Disruptive => zdo.GetFloat(DisruptiveEitrPowerKey, DisruptiveDefaultEitrPower) > 0f,
            ModifierMask.AdrenalineDrain => zdo.GetFloat(AdrenalineDrainGainReductionKey, AdrenalineDrainDefaultGainReduction) > 0f,
            ModifierMask.Corrosive => zdo.GetFloat(CorrosionPerSecondKey, DefaultCorrosionPerSecond) > 0f,
            _ => false
        };
    }

    private static bool TryGetArmoredReduction(Character character, out float reduction)
    {
        return TryGetModifierPower(
            character,
            ModifierMask.Armored,
            ArmoredReductionKey,
            ArmoredDefaultPower,
            out reduction);
    }

    internal static bool TryGetVoidcaller(ZDO zdo, out float cooldown, out float warning, out float radius, out float height)
    {
        cooldown = zdo.GetFloat(VoidcallerCooldownKey, VoidcallerDefaultCooldown);
        warning = zdo.GetFloat(VoidcallerDelayKey, VoidcallerDefaultDelay);
        radius = zdo.GetFloat(VoidcallerRadiusKey, VoidcallerDefaultRadius);
        height = zdo.GetFloat(VoidcallerHeightKey, VoidcallerDefaultHeight);
        return cooldown is >= 1f and <= 3600f && ModifierDefinition.ValidVoidcallerCastSeconds(warning) &&
               ModifierDefinition.ValidVoidcallerRadius(radius) && height is > 0f and <= 32f &&
               zdo.GetBool(AppliedKey) && HasModifier(zdo, ModifierMask.Voidcaller) &&
               CreatureLevelManager.AllowsModifierEffects(zdo, GetCharacterPrefab(zdo)?.IsBoss() == true, zdo.GetBool(KarmaEnforcerKey));
    }

    private static bool IsNecromancerCaster(Character character) =>
        !character.IsPlayer() && !character.IsTamed() && character.GetBaseAI() is MonsterAI &&
        (!TryGetZdo(character, out ZDO zdo) || !CreatureNecromancerSpawn.IsRaised(zdo));

    internal static bool HasNecromancer(ZDO zdo) => HasModifier(zdo, ModifierMask.Necromancer);

    private static int GetNecromancerRaiseLimit(ZDO zdo) =>
        Math.Max(1, zdo.GetInt(NecromancerMaxRaisesKey, NecromancerDefaultMaxRaises));

    internal static bool TryGetNecromancerSettings(Character character, out float duration, out int limit)
    {
        duration = 0f;
        limit = 0;
        if (!TryGetZdo(character, out ZDO zdo) || !HasNecromancer(zdo) ||
            !IsNecromancerCaster(character) || !CreatureLevelManager.AllowsModifierEffects(character))
            return false;

        duration = ResolveNecromancerChannel(zdo.GetFloat(NecromancerChannelKey, NecromancerDefaultChannelSeconds));
        limit = GetNecromancerRaiseLimit(zdo);
        return true;
    }

    internal static bool TryGetHoming(Character character, out float strongChance)
    {
        strongChance = 0f;
        if (!TryGetZdo(character, out ZDO zdo) || !HasModifier(zdo, ModifierMask.Homing) ||
            !CreatureLevelManager.AllowsModifierEffects(character)) return false;

        strongChance = Mathf.Clamp01(zdo.GetFloat(HomingStrongChanceKey, HomingDefaultStrongChance));
        return true;
    }

    private static bool TryGetEnragedBonus(Character character, out float bonus)
    {
        return TryGetModifierPower(
            character,
            ModifierMask.Enraged,
            EnragedBonusKey,
            EnragedDefaultPower,
            out bonus);
    }

    private static bool TryGetReapingDamageBonus(Character character, out float bonus)
    {
        bonus = 0f;
        if (!TryGetZdo(character, out ZDO zdo) ||
            !HasModifier(zdo, ModifierMask.Reaping) ||
            !CreatureLevelManager.AllowsModifierEffects(character))
        {
            return false;
        }

        bonus = Mathf.Max(0f, zdo.GetFloat(ReapingDamageBonusKey, 0f));
        return bonus > 0f;
    }

    private static bool TryGetReapingSettings(Character character, out ReapingSettings settings)
    {
        settings = default;
        if (!TryGetZdo(character, out ZDO zdo) ||
            !HasModifier(zdo, ModifierMask.Reaping) ||
            !CreatureLevelManager.AllowsModifierEffects(character))
        {
            return false;
        }

        settings = new ReapingSettings(
            ClampBonus(zdo.GetFloat(ReapingPowerKey, ReapingDefaultPower)),
            zdo.GetInt(ReapingHealMaxActivationsKey, ReapingDefaultHealMaxActivations),
            zdo.GetFloat(ReapingMaxHealthPerKillKey, ReapingDefaultMaxHealthPerKill),
            zdo.GetFloat(ReapingMaxHealthCapKey, ReapingDefaultMaxHealthCap),
            zdo.GetFloat(ReapingDamagePerKillKey, ReapingDefaultDamagePerKill),
            zdo.GetFloat(ReapingDamageCapKey, ReapingDefaultDamageCap),
            zdo.GetFloat(ReapingScalePerKillKey, ReapingDefaultScalePerKill),
            zdo.GetFloat(ReapingScaleCapKey, ReapingDefaultScaleCap));
        return settings.HasAnyGain;
    }

    private static bool HasStoredReapingSettings(ZDO zdo)
    {
        return (zdo.GetFloat(ReapingPowerKey, 0f) > 0f && zdo.GetInt(ReapingHealMaxActivationsKey, 0) > 0) ||
               (zdo.GetFloat(ReapingMaxHealthPerKillKey, 0f) > 0f && zdo.GetFloat(ReapingMaxHealthCapKey, 0f) > 0f) ||
               (zdo.GetFloat(ReapingDamagePerKillKey, 0f) > 0f && zdo.GetFloat(ReapingDamageCapKey, 0f) > 0f) ||
               (zdo.GetFloat(ReapingScalePerKillKey, 0f) > 0f && zdo.GetFloat(ReapingScaleCapKey, 0f) > 0f);
    }

    private static bool TryGetDeathwardHealth(Character character, out float healthRatio)
    {
        healthRatio = 0f;
        if (!TryGetZdo(character, out ZDO zdo) ||
            !HasModifier(zdo, ModifierMask.Deathward) ||
            !CreatureLevelManager.AllowsModifierEffects(character) ||
            !IsDeathwardReady(zdo))
        {
            return false;
        }

        healthRatio = Mathf.Clamp01(zdo.GetFloat(DeathwardHealthKey, DeathwardDefaultPower));
        return healthRatio > 0f;
    }

    private static bool HasDeathwardCharges(ZDO zdo)
    {
        int activationCount = Math.Max(0, zdo.GetInt(DeathwardActivationCountKey, 0));
        int maxActivations = ResolveDeathwardMaxActivations(zdo.GetInt(DeathwardMaxActivationsKey, DeathwardDefaultMaxActivations));
        return activationCount < maxActivations;
    }

    private static bool IsDeathwardReady(ZDO zdo)
    {
        return HasDeathwardCharges(zdo) && zdo.GetFloat(DeathwardNextReadyTimeKey, 0f) <= GetNetworkTimeSeconds();
    }

    private static bool TryGetModifierHotPathState(
        Character character,
        ModifierMask modifier,
        out ModifierHotPathState state)
    {
        state = null!;
        if (character == null || character.IsPlayer())
        {
            return false;
        }

        int id = character.GetInstanceID();
        float now = Time.unscaledTime;
        if (!ModifierHotPathStates.TryGetValue(id, out state) || !ReferenceEquals(state.Character, character))
        {
            if (!TryGetZdo(character, out ZDO initialZdo) || !initialZdo.GetBool(AppliedKey, false))
            {
                ModifierHotPathStates.Remove(id);
                state = null!;
                return false;
            }

            state = new ModifierHotPathState { Character = character };
            ModifierHotPathStates[id] = state;
            UpdateModifierHotPathState(state, initialZdo, now);
        }
        else if (now >= state.NextValidationTime)
        {
            if (!TryGetZdo(character, out ZDO validationZdo) || !validationZdo.GetBool(AppliedKey, false))
            {
                ModifierHotPathStates.Remove(id);
                state = null!;
                return false;
            }

            UpdateModifierHotPathState(state, validationZdo, now);
        }

        if (!HasModifier(state.Mask, modifier))
        {
            return false;
        }

        int frame = Time.frameCount;
        if (state.EligibilityFrame != frame)
        {
            state.EligibilityFrame = frame;
            state.EffectsAllowed = CreatureLevelManager.AllowsModifierEffects(character);
        }

        return state.EffectsAllowed;
    }

    private static bool TryGetHotPathModifierZdo(Character character, ModifierMask modifier, out ZDO zdo)
    {
        zdo = null!;
        if (!TryGetModifierHotPathState(character, modifier, out _))
        {
            return false;
        }

        if (TryGetZdo(character, out zdo))
        {
            return true;
        }

        ModifierHotPathStates.Remove(character.GetInstanceID());
        return false;
    }

    private static void RefreshModifierHotPathState(Character character, ZDO zdo)
    {
        if (character == null || zdo == null || !zdo.GetBool(AppliedKey, false))
        {
            return;
        }

        int id = character.GetInstanceID();
        if (!ModifierHotPathStates.TryGetValue(id, out ModifierHotPathState state) ||
            !ReferenceEquals(state.Character, character))
        {
            state = new ModifierHotPathState { Character = character };
            ModifierHotPathStates[id] = state;
        }

        UpdateModifierHotPathState(state, zdo, Time.unscaledTime);
    }

    private static void UpdateModifierHotPathState(ModifierHotPathState state, ZDO zdo, float now)
    {
        state.Mask = GetStoredModifierMask(zdo);
        state.SwiftFactor = HasModifier(state.Mask, ModifierMask.Swift)
            ? Mathf.Max(1f, 1f + ClampPower(ModifierMask.Swift, zdo.GetFloat(SwiftPowerKey, SwiftDefaultPower)))
            : 1f;
        state.AttackSpeedFactor = HasModifier(state.Mask, ModifierMask.AttackSpeed)
            ? GetAttackSpeedFactor(ClampPower(ModifierMask.AttackSpeed, zdo.GetFloat(AttackSpeedPowerKey, AttackSpeedDefaultPower)))
            : 1f;
        state.UndodgeableEffectActive = HasModifier(state.Mask, ModifierMask.Undodgeable);
        state.UndodgeableDamageReduction = state.UndodgeableEffectActive
            ? ClampUndodgeableDamageReduction(zdo.GetFloat(
                UndodgeableDamageReductionKey,
                UndodgeableDefaultDamageReduction))
            : 0f;
        state.EligibilityFrame = -1;
        state.NextValidationTime = now + ModifierHotPathValidationInterval;
    }

    private static void InvalidateModifierCaches(Character character)
    {
        if (character == null)
        {
            return;
        }

        int id = character.GetInstanceID();
        ModifierHotPathStates.Remove(id);
        ModifierHudRefreshStates.Remove(id);
        PendingReapingHealthBonusRatios.Remove(id);
    }

    private static void InvalidateModifierHudState(Character character)
    {
        if (character != null)
        {
            ModifierHudRefreshStates.Remove(character.GetInstanceID());
        }
    }

    private static bool TryGetModifierPower(Character character, ModifierMask modifier, string key, float fallback, out float power)
    {
        power = 0f;
        if (!TryGetZdo(character, out ZDO zdo) ||
            !HasModifier(zdo, modifier) ||
            !CreatureLevelManager.AllowsModifierEffects(character))
        {
            return false;
        }

        power = ClampPower(modifier, zdo.GetFloat(key, fallback));
        return power > 0f;
    }

    internal static bool HasModifier(ZDO zdo, ModifierMask modifier)
    {
        return HasModifier(GetStoredModifierMask(zdo), modifier);
    }

    private static bool HasModifier(ModifierMask stored, ModifierMask modifier)
    {
        return (stored & modifier) != 0;
    }

    private static bool HasAnyActiveModifier(Character character)
    {
        if (!TryGetZdo(character, out ZDO zdo) || GetStoredModifierMask(zdo) == ModifierMask.None)
        {
            return false;
        }

        return CreatureLevelManager.AllowsModifierEffects(character);
    }

    private static ModifierMask GetStoredModifierMask(ZDO zdo)
    {
        return (ModifierMask)zdo.GetLong(Mask64Key, 0L);
    }

    private static void SetStoredModifierMask(ZDO zdo, ModifierMask mask)
    {
        zdo.Set(Mask64Key, (long)mask);
    }

    internal static bool TryFindCharacter(ZDOID id, out Character character)
    {
        character = null!;
        if (id == ZDOID.None || ZNetScene.instance == null)
        {
            return false;
        }

        GameObject instance = ZNetScene.instance.FindInstance(id);
        character = instance != null ? instance.GetComponent<Character>() : null!;
        return character != null;
    }

    private static bool TryGetCharacterZdo(Character character, out ZDO zdo)
    {
        zdo = null!;
        if (character == null)
        {
            return false;
        }

        ZNetView? nview = character.m_nview;
        if (nview == null || !nview.IsValid())
        {
            return false;
        }

        zdo = nview.GetZDO();
        return zdo != null;
    }

    internal static bool TryGetZdo(Character character, out ZDO zdo)
    {
        zdo = null!;
        return character != null &&
               !character.IsPlayer() &&
               TryGetCharacterZdo(character, out zdo);
    }

    private static void EnsureModifierSlots(RectTransform row)
    {
        HudIconState state = GetHudIconState(row);
        bool slotsReady = state.SlotsInitialized;
        if (slotsReady)
        {
            for (int index = 0; index < ModifierGroupOrder.Length; index++)
            {
                if (state.Slots[index] != null)
                {
                    continue;
                }

                slotsReady = false;
                break;
            }
        }

        if (slotsReady)
        {
            return;
        }

        for (int index = 0; index < ModifierGroupOrder.Length; index++)
        {
            state.Slots[index] = EnsureModifierSlot(row, index, ModifierIconSize);
        }

        state.Initialized = false;
        state.SlotsInitialized = true;
    }

    private static void UpdateModifierIcons(RectTransform row, ModifierMask visible, bool hideDeathward,
        float armoredReduction, float enragedBonus, bool combined)
    {
        int armoredKey = Mathf.RoundToInt(armoredReduction * 10000f);
        int enragedKey = Mathf.RoundToInt(enragedBonus * 10000f);
        CreatureManagerPlugin.ModifierIconLayout layout = combined ? CreatureManagerPlugin.ModifierIconLayout.RightPacked : CreatureManagerPlugin.ModifierHudIconLayout?.Value ??
                                                          CreatureManagerPlugin.ModifierIconLayout.FixedCategorySlots;
        HudIconState state = GetHudIconState(row);
        if (!state.Matches(visible, armoredKey, enragedKey, layout))
        {
            ModifierSpec?[] slots = BuildHudModifierSlots(visible, armoredReduction, enragedBonus, layout);
            state.Set(visible, armoredKey, enragedKey, layout);
            bool layoutChanged = false;
            bool packEmptySlots = layout == CreatureManagerPlugin.ModifierIconLayout.RightPacked;
            for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
            {
                layoutChanged |= UpdateModifierSlot(row, slotIndex, slots[slotIndex], packEmptySlots);
                if (slots[slotIndex]?.Mask == ModifierMask.Deathward)
                    state.DeathwardIcon = state.Slots[slotIndex];
            }
            if (layoutChanged) LayoutRebuilder.MarkLayoutForRebuild(row);
        }

        // Keep the slot in both CM and PoV layouts until the last charge is spent.
        if (state.HideDeathward == hideDeathward) return;
        state.HideDeathward = hideDeathward;
        if (state.DeathwardIcon != null)
            state.DeathwardIcon.color = hideDeathward ? Color.clear : Color.white;
    }

    private static HudIconState GetHudIconState(RectTransform row)
    {
        return HudIconStates.GetValue(row, _ => new HudIconState());
    }

    private static Image EnsureModifierSlot(RectTransform row, int siblingIndex, int iconSize)
    {
        string name = siblingIndex < ModifierGroupOrder.Length
            ? GetModifierSlotName(ModifierGroupOrder[siblingIndex])
            : $"CreatureManagerExtraModifier{siblingIndex}";
        Transform existing = row.Find(name);
        if (existing != null)
        {
            existing.SetSiblingIndex(siblingIndex);
            existing.gameObject.SetActive(true);
            Image existingImage = existing.GetComponent<Image>();
            ConfigureModifierSlot(existingImage, iconSize);
            return existingImage;
        }

        GameObject icon = new(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        RectTransform rect = (RectTransform)icon.transform;
        rect.SetParent(row, false);

        Image image = icon.GetComponent<Image>();
        image.raycastTarget = false;
        image.preserveAspect = true;
        image.enabled = false;
        rect.SetSiblingIndex(siblingIndex);
        ConfigureModifierSlot(image, iconSize);
        return image;
    }

    private static void ConfigureModifierSlot(Image image, int size)
    {
        Vector2 desiredSize = new(size, size);
        RectTransform rect = image.rectTransform;
        bool geometryChanged = false;
        if (rect.sizeDelta != desiredSize)
        {
            rect.sizeDelta = desiredSize;
            geometryChanged = true;
        }

        LayoutElement layout = image.GetComponent<LayoutElement>();
        if (!Mathf.Approximately(layout.preferredWidth, size) ||
            !Mathf.Approximately(layout.preferredHeight, size) ||
            !Mathf.Approximately(layout.minWidth, size) ||
            !Mathf.Approximately(layout.minHeight, size))
        {
            layout.preferredWidth = size;
            layout.preferredHeight = size;
            layout.minWidth = size;
            layout.minHeight = size;
            geometryChanged = true;
        }

        if (geometryChanged && rect.parent is RectTransform container)
        {
            LayoutRebuilder.MarkLayoutForRebuild(container);
        }
    }

    private static ModifierSpec?[] BuildHudModifierSlots(
        ModifierMask visible,
        float armoredReduction,
        float enragedBonus,
        CreatureManagerPlugin.ModifierIconLayout layout)
    {
        ModifierSpec?[] slots = new ModifierSpec?[MaxActiveModifiers];
        if (layout == CreatureManagerPlugin.ModifierIconLayout.RightPacked)
        {
            int nextSlot = 0;
            foreach (ModifierSpec spec in ModifierSpecs)
            {
                if (!IsModifierIconVisible(spec, visible, armoredReduction, enragedBonus))
                {
                    continue;
                }

                slots[nextSlot++] = spec;
                if (nextSlot >= slots.Length)
                {
                    break;
                }
            }

            return slots;
        }

        ModifierSpec?[] extras = new ModifierSpec?[MaxActiveModifiers];
        int extraCount = 0;
        foreach (ModifierSpec spec in ModifierSpecs)
        {
            if (!IsModifierIconVisible(spec, visible, armoredReduction, enragedBonus))
            {
                continue;
            }

            int categorySlot = (int)spec.Group;
            if (slots[categorySlot] == null)
            {
                slots[categorySlot] = spec;
            }
            else if (extraCount < extras.Length)
            {
                // Additional picks fill unused category slots before continuing on the next row.
                extras[extraCount++] = spec;
            }
        }

        int extraIndex = 0;
        for (int slotIndex = 0; slotIndex < slots.Length && extraIndex < extraCount; slotIndex++)
        {
            if (slots[slotIndex] == null)
            {
                slots[slotIndex] = extras[extraIndex++];
            }
        }

        return slots;
    }

    private static bool IsModifierIconVisible(
        ModifierSpec spec,
        ModifierMask visible,
        float armoredReduction,
        float enragedBonus)
    {
        return HasModifier(visible, spec.Mask) &&
               (spec.Mask != ModifierMask.Armored || armoredReduction > 0f) &&
               (spec.Mask != ModifierMask.Enraged || enragedBonus > 0f);
    }

    private static bool UpdateModifierSlot(
        RectTransform row,
        int slotIndex,
        ModifierSpec? spec,
        bool packEmptySlots)
    {
        HudIconState state = GetHudIconState(row);
        bool extraSlot = slotIndex >= ModifierGroupOrder.Length;
        Image? image = state.Slots[slotIndex];
        if (image == null)
        {
            if (extraSlot && spec == null) return false;
            state.Slots[slotIndex] = image = EnsureModifierSlot(row, slotIndex, ModifierIconSize);
        }
        if (!image.gameObject.activeSelf)
        {
            image.gameObject.SetActive(true);
        }

        image.enabled = spec != null;
        image.sprite = spec != null ? GetModifierIconSprite(spec.Key) : null;
        image.color = Color.white;
        LayoutElement? layoutElement = image.GetComponent<LayoutElement>();
        bool ignoreLayout = (packEmptySlots || extraSlot) && spec == null;
        if (layoutElement == null || layoutElement.ignoreLayout == ignoreLayout)
        {
            return false;
        }

        layoutElement.ignoreLayout = ignoreLayout;
        return true;
    }

    private static string GetModifierSlotName(ModifierGroup group)
    {
        return group switch
        {
            ModifierGroup.Offense => OffenseIconSlotName,
            ModifierGroup.Defense => DefenseIconSlotName,
            ModifierGroup.Affliction => AfflictionIconSlotName,
            ModifierGroup.Special => SpecialIconSlotName,
            _ => throw new ArgumentOutOfRangeException(nameof(group), group, null)
        };
    }

    private static Sprite GetModifierIconSprite(string key)
    {
        if (!ModifierIconSprites.TryGetValue(key, out Sprite sprite) || sprite == null)
        {
            sprite = CreateModifierIconSprite(key);
            ModifierIconSprites[key] = sprite;
        }

        return sprite;
    }

    private static Sprite CreateModifierIconSprite(string key)
    {
        string textureName = "CreatureManager_" + char.ToUpperInvariant(key[0]) + key.Substring(1) + "Icon";
        Texture2D texture = CreateIconTexture(textureName);
        texture.SetPixels32(ModifierIconPixels(key));
        texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
        return Sprite.Create(
            texture,
            new Rect(0f, 0f, texture.width, texture.height),
            new Vector2(0.5f, 0.5f),
            texture.width);
    }

    private static Color32[] ModifierIconPixels(string key)
    {
        ModifierIconSpec icon = ModifierIconSource.Get(key);
        const int size = ModifierIconSource.Size;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            ModifierIconTone tone = icon.GetTone(x, y);
            if (tone == ModifierIconTone.Clear) continue;
            ModifierIconColor color = icon.GetColor(tone);
            pixels[y * size + x] = new Color32(color.Red, color.Green, color.Blue, byte.MaxValue);
        }
        return pixels;
    }

    private static Sprite GetFallbackStarSprite()
    {
        if (FallbackStarSprite != null)
        {
            return FallbackStarSprite;
        }

        Texture2D texture = CreateIconTexture("CreatureManager_FallbackStarSprite");
        Color filled = new(1f, 0.78f, 0.22f, 1f);
        Color clear = new(0f, 0f, 0f, 0f);
        for (int y = 0; y < texture.height; y++)
        {
            for (int x = 0; x < texture.width; x++)
            {
                bool active = IsFallbackStarPixel(x, y);
                texture.SetPixel(x, y, active ? filled : clear);
            }
        }

        texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
        FallbackStarSprite = Sprite.Create(
            texture,
            new Rect(0f, 0f, texture.width, texture.height),
            new Vector2(0.5f, 0.5f),
            texture.width);
        return FallbackStarSprite;
    }

    private static Texture2D CreateIconTexture(string name)
    {
        return new Texture2D(
            ModifierIconSource.Size,
            ModifierIconSource.Size,
            TextureFormat.RGBA32,
            mipChain: false)
        {
            name = name,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
    }

    private static bool IsFivePointStarPixel(Vector2 point, Vector2 center, float outerRadius, float innerRadius)
    {
        bool inside = false;
        Vector2 previous = GetFivePointStarVertex(center, outerRadius, innerRadius, 9);
        for (int index = 0; index < 10; index++)
        {
            Vector2 current = GetFivePointStarVertex(center, outerRadius, innerRadius, index);
            if ((current.y > point.y) != (previous.y > point.y) &&
                point.x < (previous.x - current.x) * (point.y - current.y) /
                (previous.y - current.y) + current.x)
            {
                inside = !inside;
            }

            previous = current;
        }

        return inside;
    }

    private static bool IsFallbackStarPixel(int x, int y)
    {
        return IsFivePointStarPixel(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32f, 32f), 27f, 12f);
    }

    private static Vector2 GetFivePointStarVertex(
        Vector2 center,
        float outerRadius,
        float innerRadius,
        int index)
    {
        float radius = index % 2 == 0 ? outerRadius : innerRadius;
        float angle = Mathf.PI * 0.5f + index * Mathf.PI / 5f;
        return center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
    }

}

public static class CreatureManagerModifierApi
{
    public static string CaptureModifierState(Character? character)
    {
        return character == null
            ? string.Empty
            : CreatureModifierManager.CaptureModifierState(character);
    }

    public static bool RestoreModifierState(Character? character, string? serializedState)
    {
        return character != null &&
               !string.IsNullOrWhiteSpace(serializedState) &&
               CreatureModifierManager.RestoreModifierState(character, serializedState!);
    }
}
