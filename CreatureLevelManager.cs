using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace CreatureManager;

internal static class CreatureLevelManager
{
    private const string FrozenKingPhaseTwoPrefab = "FrozenKing_p2";
    private static readonly int FrozenKingPhaseTwoHash = FrozenKingPhaseTwoPrefab.GetStableHashCode();
    private static readonly AccessTools.FieldRef<Character, ZNetView> CharacterNetworkView =
        AccessTools.FieldRefAccess<Character, ZNetView>("m_nview");
    private const string AppliedKey = "CreatureManager_LevelApplied";
    private const string ProcessingCompleteKey = "CreatureManager_LevelProcessingComplete";
    private const string DesiredLevelKey = "CreatureManager_DesiredLevel";
    private const string DesiredLevelSourceKey = "CreatureManager_DesiredLevelSource";
    private const string HealthAppliedKey = "CreatureManager_LevelHealthApplied";
    private const string HealthMultiplierKey = "CreatureManager_LevelHealthMultiplier";
    private const string DamageAppliedKey = "CreatureManager_LevelDamageApplied";
    private const string DamageMultiplierKey = "CreatureManager_LevelDamageMultiplier";
    private const string DamageReplacesVanillaKey = "CreatureManager_LevelDamageReplacesVanilla";
    private const string SpeedMultiplierKey = "CreatureManager_LevelSpeedMultiplier";
    // Ordinary keys remain the unmodified basis for growth/inheritance. Only effective
    // stats overridden by a companion rule get a separate network value.
    private static readonly int CompanionHealthKey = "CreatureManager_CompanionHealth".GetStableHashCode();
    private static readonly int CompanionDamageKey = "CreatureManager_CompanionDamage".GetStableHashCode();
    private static readonly int CompanionDamageGrowthKey = "CreatureManager_CompanionDamageGrowth".GetStableHashCode();
    private static readonly int CompanionSpeedKey = "CreatureManager_CompanionSpeed".GetStableHashCode();
    private static readonly int CompanionStatsKey = "CreatureManager_HasCompanionStats".GetStableHashCode();
    private const string KarmaBonusRequestRpc = "CreatureManager_LevelKarmaBonusRequest";
    private const string KarmaBonusResponseRpc = "CreatureManager_LevelKarmaBonusResponse";
    private const float KarmaBonusRetryInterval = 0.5f;
    private const float KarmaBonusRequestTimeout = 10f;
    private const float KarmaBonusMaximumRetryInterval = 30f;
    private const float KarmaBonusDiagnosticsInterval = 60f;
    private const string HueProperty = "_Hue";
    private const string SaturationProperty = "_Saturation";
    private const string ValueProperty = "_Value";
    private const string EmissionColorProperty = "_EmissionColor";
    private static readonly object Sync = new();
    private static LevelDefinition[] ActiveDefinitions = Array.Empty<LevelDefinition>();
    private static LevelDefinition[] EnforcerModifierRules = Array.Empty<LevelDefinition>();
    private static LevelDefinition[] CompanionRules = Array.Empty<LevelDefinition>();
    private static readonly HashSet<int> ManagedLevelCharacters = new();
    private static readonly Stack<(string Reason, Character? Source)> ExplicitLevelContexts = new();
    private static Character? CachedRuleSearchCharacter;
    private static LevelRuleScope CachedRuleSearchScope;
    private static int CachedRuleSearchFrame = -1;
    private static LevelRuleSearch? CachedRuleSearch;
    private static ZRoutedRpc? RegisteredRoutedRpc;
    private static int NextKarmaBonusRequestId;
    private static readonly Dictionary<int, Character> PendingLevelCharacters = new();
    private static readonly Dictionary<int, Character> PendingTamenessChanges = new();
    private static readonly Dictionary<ZDOID, PendingKarmaBonusRequest> PendingKarmaBonusRequests = new();
    private static readonly Dictionary<ZDOID, int> ResolvedKarmaBonuses = new();
    private static readonly int[] ServerKarmaBonusOutcomeCounts = new int[(int)KarmaBonusRequestOutcome.Count];
    private static int ServerAcceptedOwnerMismatchCount;
    private static int ServerAcceptedPrefabUnavailableCount;
    private static int ClientKarmaBonusTimeoutEvents;
    private static float NextServerKarmaBonusDiagnosticsAt;
    private static float NextClientKarmaBonusDiagnosticsAt;

    private sealed class PendingKarmaBonusRequest
    {
        internal int RequestId;
        internal float StartedAt = -1f;
        internal float NextSendAt;
        internal int SendCount;
        internal int RejectedResponseCount;
    }

    private enum KarmaBonusRequestOutcome
    {
        Ready,
        InvalidRequest,
        PeerMissing,
        PeerNotReady,
        ServerNotReady,
        ZdoMissing,
        PlayerCharacter,
        InvalidPosition,
        Count
    }

    private enum LevelRuleScope
    {
        Full,
        BaselineOnly,
        LevelWeights
    }

    private enum ModifierApplicationMode
    {
        Block,
        Roll,
        Keep
    }

    private readonly struct SpawnPolicy
    {
        internal readonly bool RollLevel;
        internal readonly LevelRuleScope? GeneralScope;
        internal readonly LevelRuleScope? StatScope;
        internal readonly bool AllowStatDistanceScaling;
        internal readonly ModifierApplicationMode ModifierMode;
        internal readonly LevelRuleScope ModifierScope;
        internal readonly bool AllowModifierDistanceScaling;

        internal bool PreserveExistingRolls => ModifierMode == ModifierApplicationMode.Keep;

        internal SpawnPolicy(
            bool rollLevel,
            LevelRuleScope? generalScope,
            LevelRuleScope? statScope,
            bool allowStatDistanceScaling,
            ModifierApplicationMode modifierMode,
            LevelRuleScope modifierScope,
            bool allowModifierDistanceScaling)
        {
            RollLevel = rollLevel;
            GeneralScope = generalScope;
            StatScope = statScope;
            AllowStatDistanceScaling = allowStatDistanceScaling;
            ModifierMode = modifierMode;
            ModifierScope = modifierScope;
            AllowModifierDistanceScaling = allowModifierDistanceScaling;
        }
    }

    internal static bool IsLevelSystemEnabled()
    {
        return CreatureManagerPlugin.EnableLevelSystem?.Value != CreatureManagerPlugin.LevelSystemMode.Off;
    }

    private static bool KeepsAssignedLevels()
    {
        return CreatureManagerPlugin.EnableLevelSystem?.Value == CreatureManagerPlugin.LevelSystemMode.ExceptLevel;
    }

    internal static ZNetView? GetValidView(Character? character)
    {
        if (character == null) return null;
        ZNetView? view = CharacterNetworkView(character);
        return view != null && view.IsValid() ? view : null;
    }

    // Phase two's health is an encounter counter: seven Aspect explosions exhaust it.
    // Use the network prefab identity at runtime, without allocating names or caching Unity objects.
    internal static bool IsFrozenKingPhaseTwo(Character? character)
    {
        if (character == null)
        {
            return false;
        }

        ZNetView? view = CharacterNetworkView(character);
        ZDO? zdo = view != null ? view.GetZDO() : null;
        if (zdo != null && zdo.GetPrefab() != 0)
        {
            return IsFrozenKingPhaseTwo(zdo);
        }

        // Prefab editing and early initialization can precede Character.Awake/ZDO setup.
        return string.Equals(GetPrefabName(character.gameObject), FrozenKingPhaseTwoPrefab, StringComparison.Ordinal);
    }

    internal static bool IsFrozenKingPhaseTwo(ZDO? zdo)
    {
        return zdo != null && zdo.GetPrefab() == FrozenKingPhaseTwoHash;
    }

    internal static void Load(List<LevelDefinition> definitions)
    {
        lock (Sync)
        {
            ActiveDefinitions = definitions.Where(rule => !rule.EnforcerOnly && rule.Companion == CompanionRole.None).ToArray();
            EnforcerModifierRules = definitions.Where(rule => rule.EnforcerOnly).ToArray();
            // At equal specificity the later definition wins, matching ordinary split-file overrides.
            CompanionRules = definitions.Where(rule => rule.Companion != CompanionRole.None).Reverse()
                .OrderByDescending(rule => IsGlobalTarget(rule.Target!) ? 0 : rule.Prefabs != null ? 1 : 2).ToArray();
        }

        InvalidateRuleSearchCache();
    }

    internal static void ResetRuntimeState()
    {
        ExplicitLevelContexts.Clear();
        ManagedLevelCharacters.Clear();
        NextKarmaBonusRequestId = 0;
        PendingLevelCharacters.Clear();
        PendingTamenessChanges.Clear();
        PendingKarmaBonusRequests.Clear();
        ResolvedKarmaBonuses.Clear();
        Array.Clear(ServerKarmaBonusOutcomeCounts, 0, ServerKarmaBonusOutcomeCounts.Length);
        ServerAcceptedOwnerMismatchCount = 0;
        ServerAcceptedPrefabUnavailableCount = 0;
        ClientKarmaBonusTimeoutEvents = 0;
        NextServerKarmaBonusDiagnosticsAt = 0f;
        NextClientKarmaBonusDiagnosticsAt = 0f;
        InvalidateRuleSearchCache();
    }

    internal static void RegisterRpcs()
    {
        if (ZRoutedRpc.instance == null || ReferenceEquals(RegisteredRoutedRpc, ZRoutedRpc.instance))
        {
            return;
        }

        ZRoutedRpc.instance.Register<ZPackage>(KarmaBonusRequestRpc, RPC_KarmaBonusRequest);
        ZRoutedRpc.instance.Register<ZPackage>(KarmaBonusResponseRpc, RPC_KarmaBonusResponse);
        RegisteredRoutedRpc = ZRoutedRpc.instance;
    }

    internal static void UpdatePendingApplications()
    {
        RegisterRpcs();
        if (!CreatureDomainManager.IsSynchronizedConfigurationReady())
        {
            return;
        }

        UpdateTimedOutKarmaBonusRequests();
        if (!IsLevelSystemEnabled())
        {
            PendingTamenessChanges.Clear();
            foreach (KeyValuePair<int, Character> pending in PendingLevelCharacters.ToArray())
            {
                TryApplyLevel(pending.Value);
                if (!CreaturePovCompatibility.HasPendingBloodChallenge(pending.Value) &&
                    CreaturePovCompatibility.TryCompleteBossModifiers(pending.Value))
                    PendingLevelCharacters.Remove(pending.Key);
            }
            PendingKarmaBonusRequests.Clear();
            ResolvedKarmaBonuses.Clear();
            return;
        }

        if (PendingTamenessChanges.Count > 0)
        {
            foreach (var entry in PendingTamenessChanges.ToArray())
            {
                PendingTamenessChanges.Remove(entry.Key);
                var character = entry.Value;
                if (character != null && TryGetOwnedZdo(character, out var zdo) && !IsDeadOrWithoutHealth(character, zdo))
                    RefreshCompanionStats(character, zdo);
            }
        }
        if (PendingLevelCharacters.Count == 0)
        {
            return;
        }

        foreach (KeyValuePair<int, Character> entry in PendingLevelCharacters.ToArray())
        {
            Character character = entry.Value;
            if (character == null || character.IsPlayer())
            {
                PendingLevelCharacters.Remove(entry.Key);
                continue;
            }

            ZNetView? nview = character.m_nview;
            if (nview == null || !nview.IsValid())
            {
                ForgetPendingLevelCharacter(character, character.GetZDOID());
                continue;
            }

            ZDO zdo = nview.GetZDO();
            if (zdo == null)
            {
                continue;
            }

            if (IsDeadOrWithoutHealth(character, zdo))
            {
                ForgetPendingLevelCharacter(character, zdo.m_uid);
                continue;
            }

            if (zdo.GetBool(ProcessingCompleteKey, false) && !CreaturePovCompatibility.HasPendingBloodChallenge(character))
            {
                SynchronizeStoredRuntimeState(character, zdo);
                ApplyRuntimeVisuals(character);
                bool povComplete = CreaturePovCompatibility.TryCompleteBossModifiers(character);
                if (nview.IsOwner())
                {
                    CreatureModifierManager.TryRollModifiers(character);
                }

                if (povComplete) ForgetPendingLevelCharacter(character, zdo.m_uid);
                continue;
            }

            if (ShouldPreserveExistingRolls(character) && !CreaturePovCompatibility.HasPendingBloodChallenge(character))
            {
                SynchronizeStoredRuntimeState(character, zdo);
                ApplyRuntimeVisuals(character);
                if (CreaturePovCompatibility.TryCompleteBossModifiers(character))
                    ForgetPendingLevelCharacter(character, zdo.m_uid);
                continue;
            }

            if (nview.IsOwner())
            {
                TryApplyLevel(character);
            }
            else
            {
                PendingKarmaBonusRequests.Remove(zdo.m_uid);
                ResolvedKarmaBonuses.Remove(zdo.m_uid);
            }
        }
    }

    internal static void ForgetCharacter(Character character)
    {
        if (character != null)
        {
            PendingTamenessChanges.Remove(character.GetInstanceID());
            ForgetPendingLevelCharacter(character, character.GetZDOID());
        }
    }

    private static void InvalidateRuleSearchCache()
    {
        CachedRuleSearchCharacter = null;
        CachedRuleSearchFrame = -1;
        CachedRuleSearch = null;
    }

    internal static Dictionary<string, ModifierDefinition> GetGlobalModifierDefinitions()
    {
        Dictionary<string, ModifierDefinition> result = new(StringComparer.OrdinalIgnoreCase);
        LevelDefinition[] definitions;
        lock (Sync)
        {
            definitions = ActiveDefinitions;
        }

        foreach (LevelDefinition definition in definitions)
        {
            string target = (definition.Target ?? "").Trim();
            string biome = (definition.Biome ?? "").Trim();
            if (!IsGlobalTarget(target) || biome.Length > 0)
            {
                continue;
            }

            if (definition.ModifiersCleared)
            {
                result.Clear();
                continue;
            }

            if (definition.Modifiers == null)
            {
                continue;
            }

            foreach (KeyValuePair<string, ModifierDefinition> entry in definition.Modifiers)
            {
                if (!result.TryGetValue(entry.Key, out ModifierDefinition current))
                {
                    result[entry.Key] = entry.Value.Clone();
                    continue;
                }

                current.OverlayFrom(entry.Value);
            }
        }

        foreach (string disabled in result
                     .Where(entry => !entry.Value.Chance.HasValue || entry.Value.Chance.Value <= 0f)
                     .Select(entry => entry.Key)
                     .ToArray())
        {
            result.Remove(disabled);
        }

        return result;
    }

    internal static void TryApplyLevel(Character character)
    {
        if (character == null || character.IsPlayer())
        {
            return;
        }

        if (!IsLevelSystemEnabled() && CreaturePovCompatibility.HasPendingBloodChallenge(character))
        {
            ZNetView? view = CharacterNetworkView(character);
            if (!CreatureDomainManager.IsSynchronizedConfigurationReady() || view == null || !view.IsOwner())
            {
                QueuePovBloodChallenge(character);
                return;
            }
            // Runes were consumed before a live Full -> Off change. Finish the
            // original PoV rune policy instead of abandoning a queued summon.
            CreaturePovCompatibility.ApplyPendingBloodChallenge(character, 1);
            CreaturePovCompatibility.TryCompleteBloodChallengeHealth(character);
        }
        bool applied = TryApplyLevelState(character);
        if (!CreaturePovCompatibility.TryCompleteBossModifiers(character))
            PendingLevelCharacters[character.GetInstanceID()] = character;
        if (!applied)
        {
            return;
        }

        ApplyRuntimeVisuals(character);
        CreatureModifierManager.TryRollModifiers(character);
    }

    internal static void QueuePovBloodChallenge(Character character)
    {
        if (character != null) PendingLevelCharacters[character.GetInstanceID()] = character;
    }

    // Record only the level decision. HP/damage/visual/modifier completion remains
    // in the normal owner + synchronized-configuration lifecycle.
    internal static void AdoptPovAssignedLevel(Character character, string source)
    {
        if (!TryGetOwnedZdo(character, out ZDO zdo)) return;
        zdo.Set(DesiredLevelKey, Math.Max(1, character.GetLevel()));
        zdo.Set(DesiredLevelSourceKey, source);
        zdo.Set(AppliedKey, true);
    }

    private static bool TryApplyLevelState(Character character)
    {
        if (IsFrozenKingPhaseTwo(character))
        {
            return false;
        }

        if (!CreatureDomainManager.IsSynchronizedConfigurationReady())
        {
            PendingLevelCharacters[character.GetInstanceID()] = character;
            return false;
        }

        if (!IsLevelSystemEnabled())
        {
            ForgetPendingLevelCharacter(character, character.GetZDOID());
            return false;
        }

        ZNetView? nview = character.m_nview;
        if (nview == null || !nview.IsValid())
        {
            return false;
        }

        if (!nview.IsOwner())
        {
            PendingLevelCharacters[character.GetInstanceID()] = character;
            return false;
        }

        ZDO zdo = nview.GetZDO();
        if (zdo == null)
        {
            return false;
        }

        if (IsDeadOrWithoutHealth(character, zdo))
        {
            ForgetPendingLevelCharacter(character, zdo.m_uid);
            return false;
        }

        bool bloodPending = CreaturePovCompatibility.HasPendingBloodChallenge(character);
        if (zdo.GetBool(ProcessingCompleteKey, false) && !bloodPending)
        {
            SynchronizeStoredRuntimeState(character, zdo);
            ForgetPendingLevelCharacter(character, zdo.m_uid);
            return true;
        }

        if (ShouldPreserveExistingRolls(character) && !bloodPending)
        {
            SynchronizeStoredRuntimeState(character, zdo);
            ForgetPendingLevelCharacter(character, zdo.m_uid);
            return true;
        }

        if (bloodPending && (zdo.GetBool(AppliedKey, false) || KeepsAssignedLevels()))
        {
            CreaturePovCompatibility.ApplyPendingBloodChallenge(character, character.GetLevel());
            ReapplyLevelDependentRuntimeState(character, zdo);
        }
        else if (!zdo.GetBool(AppliedKey, false))
        {
            if (!bloodPending && TryAdoptPreexistingExternalLevel(character, zdo))
            {
                ReapplyLevelDependentRuntimeState(character, zdo);
            }
            else if (ShouldRollLevel(character))
            {
                if (!TryResolveKarmaBonus(character, zdo, out int karmaBonus))
                {
                    PendingLevelCharacters[character.GetInstanceID()] = character;
                    return false;
                }

                int level = 1;
                bool hasLevelRule = TrySelectLevelWeights(character, out List<float> weights) &&
                                    TrySelectLevel(weights, GetPrefabName(character.gameObject), out level);
                if (hasLevelRule || karmaBonus > 0 || bloodPending)
                {
                    int baseline = hasLevelRule ? level : bloodPending && karmaBonus == 0 ? CreaturePovCompatibility.BloodOriginalLevel(character) : 1;
                    int finalLevel = (int)Math.Min(int.MaxValue, Math.Max(1L, (long)baseline + karmaBonus));
                    zdo.Set(DesiredLevelKey, finalLevel);
                    zdo.Set(AppliedKey, true);
                    if (bloodPending) CreaturePovCompatibility.ApplyPendingBloodChallenge(character, finalLevel);
                    else SetManagedLevel(character, finalLevel);
                }
            }
            else if (bloodPending)
            {
                CreaturePovCompatibility.ApplyPendingBloodChallenge(character, CreaturePovCompatibility.BloodOriginalLevel(character));
            }
        }

        if (zdo.GetBool(HealthAppliedKey, false))
        {
            RestoreStoredHealthMultiplier(character, zdo);
        }
        else if (TrySelectHealthMultiplier(character, out float healthMultiplier) && ApplyHealthMultiplier(character, healthMultiplier))
        {
            zdo.Set(HealthMultiplierKey, healthMultiplier);
            zdo.Set(HealthAppliedKey, true);
        }

        if (!zdo.GetBool(DamageAppliedKey, false) &&
            TrySelectDamageMultiplier(character, out float damageMultiplier, out bool replacesVanillaLevelDamage))
        {
            zdo.Set(DamageMultiplierKey, damageMultiplier);
            zdo.Set(DamageReplacesVanillaKey, replacesVanillaLevelDamage);
            zdo.Set(DamageAppliedKey, true);
        }

        StoreSpeedMultiplier(character, zdo);
        RefreshCompanionStats(character, zdo);
        CreaturePovCompatibility.TryCompleteBloodChallengeHealth(character);
        zdo.Set(ProcessingCompleteKey, true);
        ForgetPendingLevelCharacter(character, zdo.m_uid);
        return true;
    }

    private static bool TryResolveKarmaBonus(Character character, ZDO zdo, out int bonus)
    {
        bonus = 0;
        if (!CreatureKarmaManager.RequiresAuthoritativeLevelBonus(zdo, character.IsBoss()))
        {
            return true;
        }

        if (ZNet.instance == null || ZNet.instance.IsServer())
        {
            bonus = CreatureKarmaManager.GetLevelBonus(character);
            return true;
        }

        if (ResolvedKarmaBonuses.TryGetValue(zdo.m_uid, out bonus))
        {
            ResolvedKarmaBonuses.Remove(zdo.m_uid);
            bonus = Math.Max(0, bonus);
            return true;
        }

        QueueKarmaBonusRequest(zdo);
        return false;
    }

    private static void QueueKarmaBonusRequest(ZDO zdo)
    {
        ZDOID characterId = zdo.m_uid;
        if (characterId == ZDOID.None)
        {
            return;
        }

        if (!PendingKarmaBonusRequests.TryGetValue(characterId, out PendingKarmaBonusRequest request))
        {
            int requestId = unchecked(++NextKarmaBonusRequestId);
            if (requestId <= 0)
            {
                requestId = NextKarmaBonusRequestId = 1;
            }

            request = new PendingKarmaBonusRequest
            {
                RequestId = requestId
            };
            PendingKarmaBonusRequests[characterId] = request;
        }

        float now = Time.unscaledTime;
        if (now < request.NextSendAt)
        {
            return;
        }

        RegisterRpcs();
        if (ZRoutedRpc.instance == null)
        {
            return;
        }

        ZPackage package = new();
        package.Write(request.RequestId);
        package.Write(characterId);
        ZRoutedRpc.instance.InvokeRoutedRPC(
            ZRoutedRpc.instance.GetServerPeerID(),
            KarmaBonusRequestRpc,
            package);
        request.SendCount++;
        if (request.StartedAt < 0f)
        {
            request.StartedAt = now;
        }

        request.NextSendAt = now + GetKarmaBonusRetryInterval(request.SendCount);
    }

    private static float GetKarmaBonusRetryInterval(int sendCount)
    {
        return sendCount switch
        {
            <= 1 => KarmaBonusRetryInterval,
            2 => 1f,
            3 => 2f,
            4 => 5f,
            5 => 10f,
            _ => KarmaBonusMaximumRetryInterval
        };
    }

    private static void UpdateTimedOutKarmaBonusRequests()
    {
        float now = Time.unscaledTime;
        foreach (KeyValuePair<ZDOID, PendingKarmaBonusRequest> entry in PendingKarmaBonusRequests.ToArray())
        {
            if (!TryFindPendingLevelCharacter(entry.Key, out _))
            {
                PendingKarmaBonusRequests.Remove(entry.Key);
                ResolvedKarmaBonuses.Remove(entry.Key);
                continue;
            }

            PendingKarmaBonusRequest request = entry.Value;
            if (request.StartedAt < 0f || now - request.StartedAt < KarmaBonusRequestTimeout)
            {
                continue;
            }

            request.StartedAt = now;
            ClientKarmaBonusTimeoutEvents++;
        }

        if (PendingKarmaBonusRequests.Count == 0)
        {
            ClientKarmaBonusTimeoutEvents = 0;
            return;
        }

        if (ClientKarmaBonusTimeoutEvents <= 0 || now < NextClientKarmaBonusDiagnosticsAt)
        {
            return;
        }

        int rejected = 0;
        foreach (PendingKarmaBonusRequest request in PendingKarmaBonusRequests.Values)
        {
            if (request.RejectedResponseCount > 0)
            {
                rejected++;
            }
        }

        int pending = PendingKarmaBonusRequests.Count;
        int unanswered = Math.Max(0, pending - rejected);
        CreatureManagerPlugin.Log.LogWarning(
            $"Still waiting for server Karma level bonuses for {pending} creature(s): " +
            $"noResponse={unanswered}, serverRejected={rejected}, " +
            $"timeoutEvents={ClientKarmaBonusTimeoutEvents}; retries back off to " +
            $"{KarmaBonusMaximumRetryInterval:0}s.");
        ClientKarmaBonusTimeoutEvents = 0;
        NextClientKarmaBonusDiagnosticsAt = now + KarmaBonusDiagnosticsInterval;
    }

    private static KarmaBonusRequestOutcome ResolveAuthoritativeKarmaBonus(
        long sender,
        int requestId,
        ZDOID characterId,
        out int bonus)
    {
        bonus = 0;
        if (requestId <= 0 || characterId == ZDOID.None)
        {
            return KarmaBonusRequestOutcome.InvalidRequest;
        }

        ZNetPeer peer = ZNet.instance.GetPeer(sender);
        if (peer == null)
        {
            return KarmaBonusRequestOutcome.PeerMissing;
        }

        if (!peer.IsReady())
        {
            return KarmaBonusRequestOutcome.PeerNotReady;
        }

        if (ZDOMan.instance == null || ZoneSystem.instance == null)
        {
            return KarmaBonusRequestOutcome.ServerNotReady;
        }

        ZDO zdo = ZDOMan.instance.GetZDO(characterId);
        if (zdo == null)
        {
            return KarmaBonusRequestOutcome.ZdoMissing;
        }

        if (IsConnectedPlayerCharacter(characterId))
        {
            return KarmaBonusRequestOutcome.PlayerCharacter;
        }

        Vector3 position = zdo.GetPosition();
        if (!IsFinite(position))
        {
            return KarmaBonusRequestOutcome.InvalidPosition;
        }

        if (zdo.GetOwner() != sender)
        {
            // The response is read-only; the client still requires local ZDO ownership before applying it.
            ServerAcceptedOwnerMismatchCount++;
        }

        // Karma needs only the authoritative ZDO position and Enforcer keys. Prefab data is optional blocker metadata.
        Character? prefabCharacter = null;
        if (ZNetScene.instance != null)
        {
            GameObject? prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
            if (prefab != null)
            {
                if (prefab.GetComponent<Player>() != null)
                {
                    return KarmaBonusRequestOutcome.PlayerCharacter;
                }

                prefabCharacter = prefab.GetComponent<Character>();
            }
        }

        if (prefabCharacter == null)
        {
            ServerAcceptedPrefabUnavailableCount++;
        }

        CreatureKarmaManager.TrackPotentialBlockerZdo(zdo, prefabCharacter?.IsBoss() == true);
        bonus = CreatureKarmaManager.GetAuthoritativeLevelBonus(zdo);
        return KarmaBonusRequestOutcome.Ready;
    }

    private static bool IsConnectedPlayerCharacter(ZDOID characterId)
    {
        if (ZNet.instance == null)
        {
            return false;
        }

        if (ZNet.instance.LocalPlayerCharacterID == characterId)
        {
            return true;
        }

        List<ZNetPeer>? peers = ZNet.instance.GetPeers();
        if (peers != null)
        {
            foreach (ZNetPeer peer in peers)
            {
                if (peer != null && peer.m_characterID == characterId)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsFinite(Vector3 position)
    {
        return !float.IsNaN(position.x) &&
               !float.IsNaN(position.y) &&
               !float.IsNaN(position.z) &&
               !float.IsInfinity(position.x) &&
               !float.IsInfinity(position.y) &&
               !float.IsInfinity(position.z);
    }

    private static void RecordServerKarmaBonusOutcome(KarmaBonusRequestOutcome outcome)
    {
        int index = (int)outcome;
        if (index >= 0 && index < ServerKarmaBonusOutcomeCounts.Length)
        {
            ServerKarmaBonusOutcomeCounts[index]++;
        }
    }

    private static void TryLogServerKarmaBonusDiagnostics(float now)
    {
        if (now < NextServerKarmaBonusDiagnosticsAt)
        {
            return;
        }

        int rejected = 0;
        for (int index = 1; index < ServerKarmaBonusOutcomeCounts.Length; index++)
        {
            rejected += ServerKarmaBonusOutcomeCounts[index];
        }

        if (rejected > 0 ||
            ServerAcceptedOwnerMismatchCount > 0 ||
            ServerAcceptedPrefabUnavailableCount > 0)
        {
            string summary =
                "Karma bonus request summary: " +
                $"ready={ServerKarmaBonusOutcomeCounts[(int)KarmaBonusRequestOutcome.Ready]}, " +
                $"invalid={ServerKarmaBonusOutcomeCounts[(int)KarmaBonusRequestOutcome.InvalidRequest]}, " +
                $"peerMissing={ServerKarmaBonusOutcomeCounts[(int)KarmaBonusRequestOutcome.PeerMissing]}, " +
                $"peerNotReady={ServerKarmaBonusOutcomeCounts[(int)KarmaBonusRequestOutcome.PeerNotReady]}, " +
                $"serverNotReady={ServerKarmaBonusOutcomeCounts[(int)KarmaBonusRequestOutcome.ServerNotReady]}, " +
                $"zdoMissing={ServerKarmaBonusOutcomeCounts[(int)KarmaBonusRequestOutcome.ZdoMissing]}, " +
                $"playerCharacter={ServerKarmaBonusOutcomeCounts[(int)KarmaBonusRequestOutcome.PlayerCharacter]}, " +
                $"invalidPosition={ServerKarmaBonusOutcomeCounts[(int)KarmaBonusRequestOutcome.InvalidPosition]}, " +
                $"acceptedOwnerMismatch={ServerAcceptedOwnerMismatchCount}, " +
                $"acceptedPrefabUnavailable={ServerAcceptedPrefabUnavailableCount}.";

            bool onlyTransientZdoMissing =
                rejected == ServerKarmaBonusOutcomeCounts[(int)KarmaBonusRequestOutcome.ZdoMissing] &&
                ServerAcceptedOwnerMismatchCount == 0 &&
                ServerAcceptedPrefabUnavailableCount == 0;
            if (onlyTransientZdoMissing)
            {
                CreatureManagerPlugin.Log.LogDebug(summary);
            }
            else
            {
                CreatureManagerPlugin.Log.LogWarning(summary);
            }
        }

        Array.Clear(ServerKarmaBonusOutcomeCounts, 0, ServerKarmaBonusOutcomeCounts.Length);
        ServerAcceptedOwnerMismatchCount = 0;
        ServerAcceptedPrefabUnavailableCount = 0;
        NextServerKarmaBonusDiagnosticsAt = now + KarmaBonusDiagnosticsInterval;
    }

    private static void RPC_KarmaBonusRequest(long sender, ZPackage package)
    {
        if (ZNet.instance == null ||
            !ZNet.instance.IsServer() ||
            ZRoutedRpc.instance == null)
        {
            return;
        }

        try
        {
            int requestId = package.ReadInt();
            ZDOID characterId = package.ReadZDOID();
            KarmaBonusRequestOutcome outcome =
                ResolveAuthoritativeKarmaBonus(sender, requestId, characterId, out int bonus);
            bool ready = outcome == KarmaBonusRequestOutcome.Ready;
            RecordServerKarmaBonusOutcome(outcome);
            TryLogServerKarmaBonusDiagnostics(Time.unscaledTime);

            ZPackage response = new();
            response.Write(requestId);
            response.Write(characterId);
            response.Write(ready);
            response.Write(Math.Max(0, bonus));
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, KarmaBonusResponseRpc, response);
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Failed to process a Karma level bonus request: {ex.Message}");
        }
    }

    private static void RPC_KarmaBonusResponse(long sender, ZPackage package)
    {
        if (ZRoutedRpc.instance == null || sender != ZRoutedRpc.instance.GetServerPeerID())
        {
            return;
        }

        try
        {
            int requestId = package.ReadInt();
            ZDOID characterId = package.ReadZDOID();
            bool ready = package.ReadBool();
            int bonus = Math.Max(0, package.ReadInt());
            if (!PendingKarmaBonusRequests.TryGetValue(characterId, out PendingKarmaBonusRequest request) ||
                request.RequestId != requestId)
            {
                return;
            }

            if (!ready)
            {
                request.RejectedResponseCount++;
                return;
            }

            if (!TryFindPendingLevelCharacter(characterId, out Character character) ||
                character.m_nview == null ||
                !character.m_nview.IsValid() ||
                !character.m_nview.IsOwner() ||
                character.m_nview.GetZDO()?.GetOwner() != ZRoutedRpc.instance.m_id)
            {
                PendingKarmaBonusRequests.Remove(characterId);
                ResolvedKarmaBonuses.Remove(characterId);
                return;
            }

            PendingKarmaBonusRequests.Remove(characterId);
            ResolvedKarmaBonuses[characterId] = bonus;
            TryApplyLevel(character);
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Failed to process a Karma level bonus response: {ex.Message}");
        }
    }

    private static bool TryFindPendingLevelCharacter(ZDOID characterId, out Character character)
    {
        foreach (Character candidate in PendingLevelCharacters.Values)
        {
            if (candidate != null && candidate.GetZDOID() == characterId)
            {
                character = candidate;
                return true;
            }
        }

        character = null!;
        return false;
    }

    private static void ForgetPendingLevelCharacter(Character character, ZDOID characterId)
    {
        if (character != null)
        {
            PendingLevelCharacters.Remove(character.GetInstanceID());
        }

        if (characterId != ZDOID.None)
        {
            PendingKarmaBonusRequests.Remove(characterId);
            ResolvedKarmaBonuses.Remove(characterId);
        }
    }

    private static void SynchronizeStoredRuntimeState(Character character, ZDO zdo)
    {
        // Initial level processing is already complete (or this creature preserves its rolls).
        // Restore the game's current saved level, including external increases and decreases;
        // DesiredLevelKey records an earlier assignment and must not override it on reload.
        int level = Math.Max(1, zdo.GetInt(ZDOVars.s_level, 1));
        if (character.GetLevel() != level)
        {
            character.m_level = level;
        }

        if (!RefreshCompanionStats(character, zdo)) RestoreStoredHealthMultiplier(character, zdo);
    }

    private static void RestoreStoredHealthMultiplier(Character character, ZDO zdo)
    {
        ZNetView? nview = character.m_nview;
        if (nview == null ||
            !nview.IsValid() ||
            !nview.IsOwner())
        {
            return;
        }

        float companion = IsLevelSystemEnabled() ? zdo.GetFloat(CompanionHealthKey, -1f) : -1f;
        if (companion > 0f)
            ApplyCompanionHealth(character, zdo, companion);
        else if (zdo.GetBool(HealthAppliedKey, false))
        {
            float multiplier = zdo.GetFloat(HealthMultiplierKey, 1f);
            ApplyHealthMultiplier(character, multiplier);
        }
    }

    internal static float CaptureStoredHealthDeficit(Character character)
    {
        if (character == null ||
            character.IsPlayer() ||
            IsFrozenKingPhaseTwo(character) ||
            !TryGetOwnedZdo(character, out ZDO zdo) ||
            !(zdo.GetBool(HealthAppliedKey, false) || (IsLevelSystemEnabled() && zdo.GetFloat(CompanionHealthKey, -1f) > 0f)))
        {
            return float.NaN;
        }

        float maxHealth = character.GetMaxHealth();
        float health = character.GetHealth();
        return maxHealth > 0f && health > 0f
            ? Mathf.Max(0f, maxHealth - health)
            : float.NaN;
    }

    internal static void RestoreStoredHealthDeficit(Character character, float missingHealth)
    {
        if (float.IsNaN(missingHealth) ||
            float.IsInfinity(missingHealth) ||
            character == null ||
            character.IsPlayer() ||
            !TryGetOwnedZdo(character, out ZDO zdo) ||
            character.GetHealth() <= 0f)
        {
            return;
        }

        RestoreStoredHealthMultiplier(character, zdo);
        float maxHealth = character.GetMaxHealth();
        if (maxHealth <= 0f || float.IsNaN(maxHealth) || float.IsInfinity(maxHealth))
        {
            return;
        }

        float minimumHealth = Mathf.Min(1f, maxHealth);
        CreaturePovCompatibility.SetFinalHealth(character, Mathf.Clamp(maxHealth - missingHealth, minimumHealth, maxHealth));
    }

    private static bool TryGetOwnedZdo(Character character, out ZDO zdo)
    {
        ZNetView? nview = character.m_nview;
        if (nview != null && nview.IsValid() && nview.IsOwner())
        {
            ZDO current = nview.GetZDO();
            if (current != null)
            {
                zdo = current;
                return true;
            }
        }

        zdo = null!;
        return false;
    }

    private static bool IsDeadOrWithoutHealth(Character character, ZDO zdo)
    {
        if (character.IsDead() || zdo.GetBool(ZDOVars.s_dead, false))
        {
            return true;
        }

        float health = zdo.GetFloat(ZDOVars.s_health, float.PositiveInfinity);
        return !float.IsNaN(health) && !float.IsInfinity(health) && health <= 0f;
    }

    internal static bool HasManagedLevel(Character character)
    {
        if (!IsLevelSystemEnabled() || character == null || character.IsPlayer())
        {
            return false;
        }

        ZNetView? nview = character.m_nview;
        if (nview == null || !nview.IsValid())
        {
            return false;
        }

        ZDO zdo = nview.GetZDO();
        return zdo != null && zdo.GetBool(AppliedKey, false);
    }

    internal static bool IsReadyForModifierApplication(Character character)
    {
        if (character == null ||
            character.IsPlayer() ||
            !CreatureDomainManager.IsSynchronizedConfigurationReady())
        {
            return false;
        }

        if (ShouldPreserveExistingRolls(character))
        {
            return true;
        }

        ZNetView? nview = character.m_nview;
        if (nview == null || !nview.IsValid())
        {
            return false;
        }

        ZDO zdo = nview.GetZDO();
        return zdo != null && zdo.GetBool(ProcessingCompleteKey, false);
    }

    internal static bool TryApplyForcedLevel(Character character, int level, out string error)
    {
        error = "";
        if (!IsLevelSystemEnabled())
        {
            error = "CreatureManager level system is disabled.";
            return false;
        }

        if (character == null || character.IsPlayer() || level < 1)
        {
            error = "The spawned prefab is not a supported creature or the requested level is invalid.";
            return false;
        }

        if (IsFrozenKingPhaseTwo(character) && level != 1)
        {
            error = "FrozenKing_p2 must retain its original level for the Aspect encounter.";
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

        if (IsFrozenKingPhaseTwo(character))
        {
            return true;
        }

        zdo.Set(DesiredLevelKey, level);
        zdo.Set(DesiredLevelSourceKey, CreatureNecromancerSpawn.IsRaised(zdo) ? "necromancer" : "cm:spawn");
        zdo.Set(AppliedKey, true);
        SetManagedLevel(character, level);
        ReapplyLevelDependentRuntimeState(character, zdo);
        ApplyRuntimeVisuals(character);
        return true;
    }

    internal static bool TryAdoptCommandLevel(Character character, int level)
    {
        if (!IsLevelSystemEnabled() || character == null || character.IsPlayer() || level < 1 || IsFrozenKingPhaseTwo(character))
        {
            return false;
        }

        ZNetView? nview = character.m_nview;
        if (nview == null || !nview.IsValid() || !nview.IsOwner())
        {
            return false;
        }

        ZDO zdo = nview.GetZDO();
        if (zdo == null)
        {
            return false;
        }

        int externalLevel = Math.Max(1, level);
        zdo.Set(DesiredLevelKey, externalLevel);
        zdo.Set(DesiredLevelSourceKey, "spawn command");
        zdo.Set(AppliedKey, true);
        if (CreatureDomainManager.IsSynchronizedConfigurationReady())
        {
            ReapplyLevelDependentRuntimeState(character, zdo);
        }

        return true;
    }

    internal static bool TryApplyRotatedLevelEffects(LevelEffects levelEffects, int level)
    {
        if (!IsLevelSystemEnabled() || levelEffects == null || levelEffects.m_levelSetups == null || levelEffects.m_levelSetups.Count == 0)
        {
            return false;
        }

        Character character = levelEffects.GetComponentInParent<Character>();
        if (character == null || character.IsPlayer())
        {
            return false;
        }

        if (!TryGetScaleRuleScope(character, out _))
        {
            return false;
        }

        try
        {
            CreatureLevelEffectsState state = CreatureLevelEffectsState.Get(levelEffects);
            state.EnsureInitialized(levelEffects);
            ApplyLevelEffectsScale(levelEffects, state, character, level);
            ApplyLevelEffectsVisualState(levelEffects, state, level);
            return true;
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogDebug($"Failed to apply rotated LevelEffects for '{GetPrefabName(character.gameObject)}': {ex.Message}");
            return false;
        }
    }

    internal static void RestoreConfiguredLevel(Character character, int level)
    {
        if (!IsLevelSystemEnabled() || character == null || character.IsPlayer() ||
            IsFrozenKingPhaseTwo(character) || IsSettingManagedLevel(character))
        {
            return;
        }

        ZNetView? nview = character.m_nview;
        if (nview == null || !nview.IsValid() || !nview.IsOwner())
        {
            return;
        }

        ZDO zdo = nview.GetZDO();
        if (zdo == null)
        {
            return;
        }

        if (ShouldPreserveExistingRolls(character))
        {
            if (!RefreshCompanionStats(character, zdo)) RestoreStoredHealthMultiplier(character, zdo);
            return;
        }

        if (!zdo.GetBool(AppliedKey, false))
        {
            // Full can preserve a level-one summon without recording a CM level decision.
            // After initialization an external SetLevel still needs to update its per-star stats.
            if (zdo.GetBool(ProcessingCompleteKey, false)) RefreshCompanionStats(character, zdo);
            return;
        }

        int desiredLevel = zdo.GetInt(DesiredLevelKey, 0);
        if (desiredLevel <= 0)
        {
            return;
        }

        // Another postfix can complete a nested SetLevel before this outer postfix runs.
        // Its original argument is no longer authoritative in that case.
        level = Math.Max(1, character.GetLevel());
        if (desiredLevel == level)
        {
            RestoreStoredHealthMultiplier(character, zdo);
            return;
        }

        zdo.Set(DesiredLevelKey, level);
        zdo.Set(AppliedKey, true);
        ReapplyLevelDependentRuntimeState(character, zdo);
    }

    internal static bool AdoptTransformation(Character source, Character target)
    {
        // A replacement is a fresh owned creature. Record the external level before Start can
        // roll it again, but leave the usual synchronized application/visual lifecycle intact.
        if (!TryGetOwnedZdo(target, out ZDO zdo) || zdo.GetBool(ProcessingCompleteKey) ||
            zdo.GetString(DesiredLevelSourceKey) == "transformation") return false;
        zdo.Set(DesiredLevelKey, target.GetLevel());
        zdo.Set(DesiredLevelSourceKey, "transformation");
        zdo.Set(AppliedKey, true);
        if (CreatureDomainManager.IsSynchronizedConfigurationReady()) ReapplyLevelDependentRuntimeState(target, zdo);
        if (AllowsModifierEffects(source) && AllowsModifierEffects(target) &&
            CreatureModifierManager.HasStoredModifiers(source))
            CreatureModifierManager.InheritModifiers(source, target);
        return true;
    }

    internal static void BeginExplicitExternalLevelContext(string reason, Character? source = null)
    {
        ExplicitLevelContexts.Push((reason, source));
    }

    internal static void EndExplicitExternalLevelContext()
    {
        if (ExplicitLevelContexts.Count > 0)
        {
            ExplicitLevelContexts.Pop();
        }
    }

    internal static bool TryAdoptContextualExternalLevel(Character character, int level)
    {
        if (ExplicitLevelContexts.Count <= 0 || IsSettingManagedLevel(character))
        {
            return false;
        }

        if (!IsLevelSystemEnabled() || character == null || character.IsPlayer() || IsFrozenKingPhaseTwo(character))
        {
            return false;
        }

        ZNetView? nview = character.m_nview;
        if (nview == null || !nview.IsValid() || !nview.IsOwner())
        {
            return false;
        }

        ZDO zdo = nview.GetZDO();
        if (zdo == null)
        {
            return false;
        }

        int externalLevel = Math.Max(1, level);
        (string reason, Character? source) = ExplicitLevelContexts.Peek();
        zdo.Set(DesiredLevelKey, externalLevel);
        zdo.Set(DesiredLevelSourceKey, reason);
        zdo.Set(AppliedKey, true);
        if (source != null)
        {
            CreatureModifierManager.InheritModifiers(source, character);
        }

        if (ShouldPreserveExistingRolls(character))
        {
            InheritLevelRuntimeState(source, character, zdo);
            RefreshCompanionStats(character, zdo);
        }
        else
        {
            ReapplyLevelDependentRuntimeState(character, zdo);
        }

        return true;
    }

    private static bool TryAdoptPreexistingExternalLevel(Character character, ZDO zdo)
    {
        bool keepAssignedLevels = KeepsAssignedLevels();
        if (!keepAssignedLevels && (CreatureManagerSpawnLifecycle.IsManagedSpawn(character) || ShouldRollLevel(character)))
        {
            return false;
        }

        int currentLevel = Math.Max(1, character.GetLevel());
        // Track even a natural level-one spawn so later game/external SetLevel calls
        // can refresh its level-dependent stats without assigning a CM level.
        if (!keepAssignedLevels && currentLevel <= 1)
        {
            return false;
        }

        zdo.Set(DesiredLevelKey, currentLevel);
        zdo.Set(AppliedKey, true);
        return true;
    }

    internal static bool IsSettingManagedLevel(Character character) =>
        character != null && ManagedLevelCharacters.Contains(character.GetInstanceID());

    private static void SetManagedLevel(Character character, int level)
    {
        float previousMaxHealth = character.GetMaxHealth();
        float previousHealth = character.GetHealth();
        float missingHealth = Mathf.Max(0f, previousMaxHealth - previousHealth);
        int instanceId = character.GetInstanceID();
        if (!ManagedLevelCharacters.Add(instanceId))
        {
            return;
        }

        try
        {
            character.SetLevel(level);
        }
        finally
        {
            ManagedLevelCharacters.Remove(instanceId);
        }

        if (character == null || !TryGetOwnedZdo(character, out ZDO zdo))
        {
            return;
        }

        // External level postfixes (including PoV's extra stars) may change the level.
        // Accept the completed result without calling SetLevel again or consuming an
        // external spawn context. Both callers apply stats/visuals after this returns.
        zdo.Set(DesiredLevelKey, Math.Max(1, character.GetLevel()));
        float updatedMaxHealth = character.GetMaxHealth();
        if (previousHealth > 0f && previousMaxHealth > 0f && updatedMaxHealth > 0f && character.GetHealth() > 0f)
        {
            CreaturePovCompatibility.SetFinalHealth(character, Mathf.Clamp(updatedMaxHealth - missingHealth, Mathf.Min(1f, updatedMaxHealth), updatedMaxHealth));
        }
    }

    private static void ReapplyLevelDependentRuntimeState(Character character, ZDO zdo)
    {
        StoreSpeedMultiplier(character, zdo);
        if (TrySelectHealthMultiplier(character, out float healthMultiplier))
        {
            if (ApplyHealthMultiplier(character, healthMultiplier))
            {
                zdo.Set(HealthMultiplierKey, healthMultiplier);
                zdo.Set(HealthAppliedKey, true);
            }
        }
        else if (zdo.GetBool(HealthAppliedKey, false) && ApplyHealthMultiplier(character, 1f))
        {
            zdo.Set(HealthMultiplierKey, 1f);
            zdo.Set(HealthAppliedKey, false);
        }

        if (TrySelectDamageMultiplier(
                character,
                out float damageMultiplier,
                out bool replacesVanillaLevelDamage))
        {
            zdo.Set(DamageMultiplierKey, damageMultiplier);
            zdo.Set(DamageReplacesVanillaKey, replacesVanillaLevelDamage);
            zdo.Set(DamageAppliedKey, true);
        }
        else if (zdo.GetBool(DamageAppliedKey, false))
        {
            zdo.Set(DamageMultiplierKey, 1f);
            zdo.Set(DamageReplacesVanillaKey, false);
            zdo.Set(DamageAppliedKey, false);
        }
        RefreshCompanionStats(character, zdo);
    }

    internal static void OnTamenessChanged(Character character)
    {
        if (!IsLevelSystemEnabled() || character.IsPlayer() || !TryGetOwnedZdo(character, out ZDO zdo) ||
            IsFrozenKingPhaseTwo(zdo)) return;
        bool ready = CreatureDomainManager.IsSynchronizedConfigurationReady();
        if (ready && CompanionRules.Length == 0 && !zdo.GetBool(CompanionStatsKey, false)) return;
        if (ready && zdo.GetBool(ProcessingCompleteKey, false))
        {
            if (!IsDeadOrWithoutHealth(character, zdo)) RefreshCompanionStats(character, zdo);
            return;
        }
        // Let Awake record summon provenance and the spawning code finish level/inheritance writes.
        // Only the changed creature is reconciled, even if multiple RPCs arrive in one frame.
        PendingTamenessChanges[character.GetInstanceID()] = character;
    }

    // Rebuild overrides from configuration, never from a previous companion result.
    // A summon that also starts tamed belongs exclusively to its recorded summon source.
    private static bool RefreshCompanionStats(Character character, ZDO zdo)
    {
        bool previous = zdo.GetBool(CompanionStatsKey, false);
        if ((CompanionRules.Length == 0 && !previous) || !character.m_nview.IsOwner()) return false;
        if (!CreatureDomainManager.IsSynchronizedConfigurationReady())
        {
            PendingTamenessChanges[character.GetInstanceID()] = character;
            return false;
        }
        var source = CreatureManagerSpawnLifecycle.GetSpawnSource(character);
        CompanionRole role = source == CreatureSpawnSourceKind.PlayerSummon
            ? CompanionRole.BloodMagicSummon : character.IsTamed() ? CompanionRole.Tamed : CompanionRole.None;
        if (role == CompanionRole.None && !previous) return false;
        string prefab = GetPrefabName(character.gameObject);
        LevelDefinition? stats = role == CompanionRole.None ? null : SelectCompanionStats(role, prefab);
        if (stats == null && !previous) return false;

        // Use the ordinary lookup only for missing parts of an explicitly overridden
        // stat. Its spawn point stays fixed even if a wolf travels to another biome.
        float speed = -1f, damage = -1f, health = -1f;
        bool replaceDamage = false;
        if (stats != null)
        {
            bool hasSpeed = stats.Speed.HasValue || stats.SpeedPerLevel.HasValue;
            bool hasDamage = stats.Damage.HasValue || stats.DamagePerLevel.HasValue;
            bool hasHealth = stats.Health.HasValue || stats.HealthPerLevel.HasValue;
            SpawnPolicy policy = GetSpawnPolicy(source);
            var scope = source == CreatureSpawnSourceKind.TamedRestore ? LevelRuleScope.Full :
                policy.StatScope ?? LevelRuleScope.BaselineOnly;
            Vector3 origin = zdo.GetVec3(ZDOVars.s_spawnPoint, zdo.GetPosition());
            var context = new LevelRuleContext(prefab, GetBiome(origin), GetHorizontalDistance(origin),
                character.IsBoss(), CreatureKarmaManager.IsEnforcer(character));
            float? healthDistance = null, damageDistance = null;
            foreach (var candidate in MatchCandidates(ActiveDefinitions, context, scope))
            {
                LevelDefinition rule = candidate.Definition;
                stats.InheritCompanionStats(rule);
                if (!policy.AllowStatDistanceScaling && scope != LevelRuleScope.Full) continue;
                if (hasDamage && !damageDistance.HasValue && HasDistanceScalingValue(rule.DistanceScaling, 0))
                    damageDistance = GetDistanceScalingMultiplier(context.Distance, rule.DistanceScaling, 0);
                if (hasHealth && !healthDistance.HasValue && HasDistanceScalingValue(rule.DistanceScaling, 1))
                    healthDistance = GetDistanceScalingMultiplier(context.Distance, rule.DistanceScaling, 1);
            }
            if (hasSpeed)
                speed = (stats.Speed ?? 1f) * GetPerLevelMultiplier(character, stats.SpeedPerLevel ?? 0f);
            if (hasDamage)
            {
                replaceDamage = stats.DamagePerLevel.HasValue;
                damage = (stats.Damage ?? 1f) * GetPerLevelMultiplier(character, stats.DamagePerLevel ?? 0f) * (damageDistance ?? 1f);
            }
            if (hasHealth)
                health = (stats.Health ?? 1f) * GetPerLevelMultiplier(character, stats.HealthPerLevel ?? 1f) *
                    (healthDistance ?? 1f) / GetVanillaLevelHealthMultiplier(character);
            if (!previous) zdo.Set(CompanionStatsKey, true);
        }

        SetCompanionValue(zdo, CompanionSpeedKey, speed > 0f ? speed : -1f);
        SetCompanionValue(zdo, CompanionDamageKey, damage);
        if (zdo.GetBool(CompanionDamageGrowthKey, false) != replaceDamage)
            zdo.Set(CompanionDamageGrowthKey, replaceDamage);
        bool hadHealth = zdo.GetFloat(CompanionHealthKey, -1f) > 0f;
        bool applyHealth = health > 0f && !float.IsInfinity(health);
        if (hadHealth || applyHealth)
        {
            float effective = applyHealth ? health : zdo.GetFloat(HealthMultiplierKey, 1f);
            if (!ApplyCompanionHealth(character, zdo, effective)) return false;
            SetCompanionValue(zdo, CompanionHealthKey, applyHealth ? health : -1f);
        }
        if (stats == null) zdo.Set(CompanionStatsKey, false);
        return hadHealth || applyHealth;
    }

    private static LevelDefinition? SelectCompanionStats(CompanionRole role, string prefab)
    {
        LevelDefinition? stats = null;
        foreach (var rule in CompanionRules)
        {
            if (rule.Companion != role) continue;
            bool matches = IsGlobalTarget(rule.Target!) || (rule.Prefabs != null
                ? rule.Prefabs.Contains(prefab, StringComparer.OrdinalIgnoreCase)
                : string.Equals(rule.Target, prefab, StringComparison.OrdinalIgnoreCase));
            if (matches) (stats ??= new LevelDefinition()).InheritCompanionStats(rule);
        }
        return stats;
    }

    private static void SetCompanionValue(ZDO zdo, int key, float value)
    {
        // Use a replicated sentinel on removal; a raw extra-data removal alone does not bump the ZDO revision.
        if (float.IsNaN(value) || float.IsInfinity(value)) value = -1f;
        if (zdo.GetFloat(key, -1f) != value) zdo.Set(key, value);
    }

    private static bool ApplyCompanionHealth(Character character, ZDO zdo, float multiplier)
    {
        float before = character.GetMaxHealth();
        float hp = character.GetHealth();
        float rawMax = character.GetMaxHealthBase() * Math.Max(1, character.GetLevel()) * multiplier;
        if (!(before > 0f && hp > 0f && rawMax > 0f) || float.IsInfinity(rawMax)) return false;
        // PoV returns final HP on reads. Equal raw and displayed values can be coincidental.
        if ((CreaturePovCompatibility.HasHealthBridge || !Mathf.Approximately(before, rawMax)) &&
            !CreaturePovCompatibility.TrySetRawMaxHealth(character, rawMax)) return false;
        CreatureModifierManager.RebaseCompanionReapingHealth(character, zdo);
        float after = character.GetMaxHealth();
        if (!(after > 0f) || float.IsInfinity(after)) return false;
        if (!Mathf.Approximately(before, after))
            CreaturePovCompatibility.SetFinalHealth(character, Mathf.Clamp(hp / before * after, Mathf.Min(1f, after), after));
        else if (!Mathf.Approximately(hp, character.GetHealth()))
            CreaturePovCompatibility.SetFinalHealth(character, hp);
        return true;
    }

    private static void InheritLevelRuntimeState(Character? source, Character target, ZDO targetZdo)
    {
        if (source == null || source == target)
        {
            return;
        }

        ZNetView? sourceView = source.m_nview;
        if (sourceView == null || !sourceView.IsValid())
        {
            return;
        }

        ZDO sourceZdo = sourceView.GetZDO();
        if (sourceZdo == null)
        {
            return;
        }

        // Growup replaces the network object but continues the same creature's lifetime.
        CreatureNecromancer.InheritRaiseHistory(sourceZdo, targetZdo);
        float speedMultiplier = sourceZdo.GetFloat(SpeedMultiplierKey, 1f);
        if (targetZdo.GetFloat(SpeedMultiplierKey, 1f) != speedMultiplier)
        {
            targetZdo.Set(SpeedMultiplierKey, speedMultiplier);
        }

        if (sourceZdo.GetBool(HealthAppliedKey, false))
        {
            float healthMultiplier = Mathf.Max(0f, sourceZdo.GetFloat(HealthMultiplierKey, 1f));
            if (healthMultiplier > 0f && ApplyHealthMultiplier(target, healthMultiplier))
            {
                targetZdo.Set(HealthMultiplierKey, healthMultiplier);
                targetZdo.Set(HealthAppliedKey, true);
            }
        }

        if (sourceZdo.GetBool(DamageAppliedKey, false))
        {
            float damageMultiplier = Mathf.Max(0f, sourceZdo.GetFloat(DamageMultiplierKey, 1f));
            targetZdo.Set(DamageMultiplierKey, damageMultiplier);
            targetZdo.Set(
                DamageReplacesVanillaKey,
                sourceZdo.GetBool(DamageReplacesVanillaKey, false));
            targetZdo.Set(DamageAppliedKey, true);
        }
    }

    internal static void ApplyRuntimeVisuals(Character character)
    {
        if (!IsLevelSystemEnabled() ||
            character == null ||
            character.IsPlayer() ||
            !CreatureDomainManager.IsSynchronizedConfigurationReady())
        {
            return;
        }

        if (!TryGetScaleRuleScope(character, out _))
        {
            return;
        }

        bool handledLevelEffects = false;
        foreach (LevelEffects levelEffects in character.GetComponentsInChildren<LevelEffects>(true))
        {
            handledLevelEffects |= TryApplyRotatedLevelEffects(levelEffects, character.GetLevel());
        }

        if (handledLevelEffects)
        {
            CreatureCharacterScaleState.RestoreIfPresent(character);
            return;
        }

        ApplyCharacterScaleFallback(character, character.GetLevel());
    }

    private static void ApplyLevelEffectsScale(LevelEffects levelEffects, CreatureLevelEffectsState state, Character character, int level)
    {
        if (!TrySelectScalePerLevel(character, out _))
        {
            // Match LevelEffects: prefab sizes are absolute, not multipliers of the
            // captured transform. Level one and unsupported levels leave size alone.
            int setupIndex = level - 2;
            if (setupIndex >= 0 && setupIndex < levelEffects.m_levelSetups.Count &&
                levelEffects.m_levelSetups[setupIndex] is { } setup)
            {
                levelEffects.transform.localScale = new Vector3(setup.m_scale, setup.m_scale, setup.m_scale);
            }

            return;
        }

        float multiplier = GetLevelScaleMultiplier(character, level);
        levelEffects.transform.localScale = state.OriginalLocalScale * multiplier;
    }

    private static void ApplyCharacterScaleFallback(Character character, int level)
    {
        if (!TrySelectScalePerLevel(character, out _))
        {
            // A prefab without LevelEffects has no vanilla star-size adjustment.
            return;
        }

        CreatureCharacterScaleState state = CreatureCharacterScaleState.Get(character);
        state.EnsureInitialized(character);
        character.transform.localScale = state.OriginalLocalScale * GetLevelScaleMultiplier(character, level);
    }

    private static float GetLevelScaleMultiplier(Character character, int level)
    {
        float scalePerLevel = ShouldApplyLevelScale(character) && TrySelectScalePerLevel(character, out float selectedScalePerLevel)
            ? selectedScalePerLevel
            : 0f;
        return 1f + Math.Max(0, level - 1) * Mathf.Max(0f, scalePerLevel);
    }

    private static bool ShouldApplyLevelScale(Character character)
    {
        if (IsDungeonCreature(character))
        {
            return false;
        }

        if (IsSaddleableCreature(character) &&
            CreatureManagerPlugin.ApplyLevelScaleToSaddleableCreatures?.Value != CreatureManagerPlugin.Toggle.On)
        {
            return false;
        }

        return true;
    }

    private static bool IsSaddleableCreature(Character character)
    {
        Tameable tameable = character.GetComponent<Tameable>();
        if (tameable != null && tameable.m_saddleItem != null)
        {
            return true;
        }

        foreach (Component component in character.GetComponents<Component>())
        {
            if (component != null && component.GetType().Name == "Saddle")
            {
                return true;
            }
        }

        return false;
    }

    internal static bool IsDungeonCreature(Character character)
    {
        return Character.InInterior(character.transform);
    }

    private static void ApplyLevelEffectsVisualState(LevelEffects levelEffects, CreatureLevelEffectsState state, int level)
    {
        int stateCount = levelEffects.m_levelSetups.Count + 1;
        int visualState = level <= 1 ? 0 : (level - 1) % stateCount;

        RestoreLevelEffectsBase(levelEffects, state);
        if (visualState == 0)
        {
            return;
        }

        LevelEffects.LevelSetup setup = levelEffects.m_levelSetups[visualState - 1];
        if (setup == null)
        {
            return;
        }

        ApplyLevelEffectsMaterial(levelEffects, state, visualState, setup);
        if (setup.m_enableObject != null)
        {
            setup.m_enableObject.SetActive(true);
        }
    }

    private static void RestoreLevelEffectsBase(LevelEffects levelEffects, CreatureLevelEffectsState state)
    {
        if (levelEffects.m_mainRender != null && state.OriginalMainMaterial != null)
        {
            Material[] materials = levelEffects.m_mainRender.sharedMaterials;
            if (materials.Length > 0)
            {
                materials[0] = state.OriginalMainMaterial;
                levelEffects.m_mainRender.sharedMaterials = materials;
            }
        }

        if (levelEffects.m_baseEnableObject != null)
        {
            levelEffects.m_baseEnableObject.SetActive(state.GetOriginalActive(levelEffects.m_baseEnableObject, true));
        }

        foreach (LevelEffects.LevelSetup setup in levelEffects.m_levelSetups)
        {
            if (setup?.m_enableObject != null)
            {
                setup.m_enableObject.SetActive(false);
            }
        }
    }

    private static void ApplyLevelEffectsMaterial(LevelEffects levelEffects, CreatureLevelEffectsState state, int visualState, LevelEffects.LevelSetup setup)
    {
        Renderer renderer = levelEffects.m_mainRender;
        if (renderer == null || state.OriginalMainMaterial == null)
        {
            return;
        }

        Material material = state.GetOrCreateMaterial(visualState, setup);
        Material[] materials = renderer.sharedMaterials;
        if (materials.Length == 0)
        {
            return;
        }

        materials[0] = material;
        renderer.sharedMaterials = materials;
    }

    internal static void ApplyColorProperties(Material material, LevelEffects.LevelSetup setup)
    {
        if (material.HasProperty(HueProperty))
        {
            material.SetFloat(HueProperty, setup.m_hue);
        }

        if (material.HasProperty(SaturationProperty))
        {
            material.SetFloat(SaturationProperty, setup.m_saturation);
        }

        if (material.HasProperty(ValueProperty))
        {
            material.SetFloat(ValueProperty, setup.m_value);
        }

        if (setup.m_setEmissiveColor && material.HasProperty(EmissionColorProperty))
        {
            material.SetColor(EmissionColorProperty, setup.m_emissiveColor);
        }
    }

    private static bool TrySelectLevelWeights(Character character, out List<float> weights)
    {
        weights = new List<float>();
        if (!TrySelectRule(character, rule => rule.Level is { Count: > 0 }, out LevelDefinition rule, LevelRuleScope.LevelWeights))
        {
            return false;
        }

        weights = rule.Level ?? new List<float>();
        return weights.Count > 0;
    }

    private static bool ShouldRollLevel(Character character)
    {
        return !KeepsAssignedLevels() && GetSpawnPolicy(character).RollLevel;
    }

    internal static bool ShouldPreserveExistingRolls(Character character)
    {
        return GetSpawnPolicy(character).PreserveExistingRolls;
    }

    private static SpawnPolicy GetSpawnPolicy(Character character)
    {
        if (IsFrozenKingPhaseTwo(character))
        {
            return new SpawnPolicy(
                rollLevel: false,
                generalScope: null,
                statScope: null,
                allowStatDistanceScaling: false,
                modifierMode: ModifierApplicationMode.Block,
                modifierScope: LevelRuleScope.Full,
                allowModifierDistanceScaling: false);
        }

        return GetSpawnPolicy(CreatureManagerSpawnLifecycle.GetSpawnSource(character));
    }

    private static SpawnPolicy GetSpawnPolicy(CreatureSpawnSourceKind source)
    {
        return source switch
        {
            CreatureSpawnSourceKind.Raised => new SpawnPolicy(
                rollLevel: false,
                generalScope: LevelRuleScope.Full,
                statScope: LevelRuleScope.Full,
                allowStatDistanceScaling: true,
                modifierMode: ModifierApplicationMode.Keep,
                modifierScope: LevelRuleScope.Full,
                allowModifierDistanceScaling: false),
            CreatureSpawnSourceKind.Command => new SpawnPolicy(
                rollLevel: false,
                generalScope: LevelRuleScope.BaselineOnly,
                statScope: LevelRuleScope.BaselineOnly,
                allowStatDistanceScaling: true,
                modifierMode: ModifierApplicationMode.Block,
                modifierScope: LevelRuleScope.Full,
                allowModifierDistanceScaling: false),
            CreatureSpawnSourceKind.PlayerSummon => new SpawnPolicy(
                rollLevel: false,
                generalScope: LevelRuleScope.BaselineOnly,
                statScope: LevelRuleScope.BaselineOnly,
                allowStatDistanceScaling: false,
                modifierMode: ModifierApplicationMode.Block,
                modifierScope: LevelRuleScope.Full,
                allowModifierDistanceScaling: false),
            CreatureSpawnSourceKind.Breeding or CreatureSpawnSourceKind.Egg => new SpawnPolicy(
                rollLevel: false,
                generalScope: LevelRuleScope.BaselineOnly,
                statScope: LevelRuleScope.BaselineOnly,
                allowStatDistanceScaling: false,
                modifierMode: ModifierApplicationMode.Roll,
                modifierScope: LevelRuleScope.BaselineOnly,
                allowModifierDistanceScaling: false),
            CreatureSpawnSourceKind.Growup or CreatureSpawnSourceKind.TamedRestore => new SpawnPolicy(
                rollLevel: false,
                generalScope: null,
                statScope: null,
                allowStatDistanceScaling: false,
                modifierMode: ModifierApplicationMode.Keep,
                modifierScope: LevelRuleScope.Full,
                allowModifierDistanceScaling: false),
            _ => new SpawnPolicy(
                rollLevel: true,
                generalScope: LevelRuleScope.Full,
                statScope: LevelRuleScope.Full,
                allowStatDistanceScaling: true,
                modifierMode: ModifierApplicationMode.Roll,
                modifierScope: LevelRuleScope.Full,
                allowModifierDistanceScaling: true)
        };
    }

    private static bool TryGetScaleRuleScope(Character character, out LevelRuleScope scope)
    {
        return TryGetGeneralRuleScope(character, out scope);
    }

    private static bool TryGetStatRuleScope(Character character, out LevelRuleScope scope, out bool allowDistanceScaling)
    {
        SpawnPolicy policy = GetSpawnPolicy(character);
        scope = policy.StatScope.GetValueOrDefault(LevelRuleScope.Full);
        allowDistanceScaling = policy.AllowStatDistanceScaling;
        return policy.StatScope.HasValue;
    }

    private static bool TryGetGeneralRuleScope(Character character, out LevelRuleScope scope)
    {
        SpawnPolicy policy = GetSpawnPolicy(character);
        scope = policy.GeneralScope.GetValueOrDefault(LevelRuleScope.Full);
        return policy.GeneralScope.HasValue;
    }

    internal static bool ShouldRollModifiers(Character character)
    {
        return AreModifiersEnabled(character) && GetModifierMode(character) == ModifierApplicationMode.Roll;
    }

    internal static bool BlocksModifierRoll(Character character)
    {
        return GetModifierMode(character) == ModifierApplicationMode.Block;
    }

    internal static bool AllowsModifierEffects(Character character)
    {
        return IsLevelSystemEnabled() &&
               AreModifiersEnabled(character) &&
               GetModifierMode(character) != ModifierApplicationMode.Block;
    }

    internal static bool AllowsModifierEffects(ZDO zdo, bool isBoss, bool isEnforcer)
    {
        return zdo != null &&
               !IsFrozenKingPhaseTwo(zdo) &&
               IsLevelSystemEnabled() &&
               AreModifiersEnabled(isBoss, isEnforcer) &&
               GetSpawnPolicy(CreatureManagerSpawnLifecycle.GetSpawnSource(zdo)).ModifierMode !=
               ModifierApplicationMode.Block;
    }

    private static bool AreModifiersEnabled(Character character)
    {
        if (character == null || character.IsPlayer())
        {
            return false;
        }

        return AreModifiersEnabled(character.IsBoss(), CreatureKarmaManager.IsEnforcer(character));
    }

    private static bool AreModifiersEnabled(bool isBoss, bool isEnforcer)
    {
        return GetMaximumRolledModifiers(isBoss, isEnforcer) > 0;
    }

    internal static int GetMaximumRolledModifiers(Character character)
    {
        if (character == null || character.IsPlayer())
        {
            return 0;
        }

        return GetMaximumRolledModifiers(character.IsBoss(), CreatureKarmaManager.IsEnforcer(character));
    }

    private static int GetMaximumRolledModifiers(bool isBoss, bool isEnforcer)
    {
        CreatureManagerPlugin.ModifierLimit limit = (isEnforcer
            ? CreatureManagerPlugin.EnableEnforcerModifiers
            : isBoss ? CreatureManagerPlugin.EnableBossModifiers : CreatureManagerPlugin.EnableGlobalModifiers)
            ?.Value ?? CreatureManagerPlugin.ModifierLimit.Max4;
        return limit switch
        {
            CreatureManagerPlugin.ModifierLimit.Off => 0,
            CreatureManagerPlugin.ModifierLimit.Max1 => 1,
            CreatureManagerPlugin.ModifierLimit.Max2 => 2,
            CreatureManagerPlugin.ModifierLimit.Max3 => 3,
            CreatureManagerPlugin.ModifierLimit.Max5 => 5,
            CreatureManagerPlugin.ModifierLimit.Max6 => 6,
            CreatureManagerPlugin.ModifierLimit.Max7 => 7,
            CreatureManagerPlugin.ModifierLimit.Max8 => 8,
            _ => 4
        };
    }

    private static ModifierApplicationMode GetModifierMode(Character character)
    {
        return GetSpawnPolicy(character).ModifierMode;
    }

    private static bool TryGetModifierRuleScope(Character character, out LevelRuleScope scope, out bool allowDistanceScaling)
    {
        SpawnPolicy policy = GetSpawnPolicy(character);
        scope = policy.ModifierScope;
        allowDistanceScaling = policy.AllowModifierDistanceScaling;
        return policy.ModifierMode == ModifierApplicationMode.Roll;
    }

    private static bool TrySelectHealthMultiplier(Character character, out float multiplier)
    {
        multiplier = 1f;
        if (!TryGetStatRuleScope(character, out LevelRuleScope scope, out bool allowDistanceScaling))
        {
            return false;
        }

        bool hasEffect = false;
        float health = 1f;
        if (TrySelectFloatValue(character, rule => rule.Health, out float selectedHealth, scope))
        {
            health = Mathf.Max(0f, selectedHealth);
            hasEffect = true;
        }

        float healthPerLevel = 1f;
        if (TrySelectFloatValue(character, rule => rule.HealthPerLevel, out float selectedHealthPerLevel, scope))
        {
            healthPerLevel = Mathf.Max(0f, selectedHealthPerLevel);
            hasEffect = true;
        }

        float distanceScaling = 1f;
        if (allowDistanceScaling && TrySelectDistanceScalingMultiplier(character, 1, out float selectedDistanceScaling, scope))
        {
            distanceScaling = selectedDistanceScaling;
            hasEffect = true;
        }

        if (!hasEffect)
        {
            return false;
        }

        multiplier = health * GetPerLevelMultiplier(character, healthPerLevel) * distanceScaling / GetVanillaLevelHealthMultiplier(character);
        return multiplier > 0f;
    }

    private static float GetVanillaLevelHealthMultiplier(Character character)
    {
        return Mathf.Max(1, character.GetLevel());
    }

    private static bool TrySelectDamageMultiplier(
        Character character,
        out float multiplier,
        out bool replacesVanillaLevelDamage)
    {
        multiplier = 1f;
        replacesVanillaLevelDamage = false;
        if (character == null || character.IsPlayer())
        {
            return false;
        }

        if (!TryGetStatRuleScope(character, out LevelRuleScope scope, out bool allowDistanceScaling))
        {
            return false;
        }

        bool hasEffect = false;
        float damage = 1f;
        if (TrySelectFloatValue(character, rule => rule.Damage, out float selectedDamage, scope))
        {
            damage = Mathf.Max(0f, selectedDamage);
            hasEffect = true;
        }

        float damagePerLevel = 0f;
        if (TrySelectFloatValue(character, rule => rule.DamagePerLevel, out float selectedDamagePerLevel, scope))
        {
            damagePerLevel = Mathf.Max(0f, selectedDamagePerLevel);
            replacesVanillaLevelDamage = true;
            hasEffect = true;
        }

        float distanceScaling = 1f;
        if (allowDistanceScaling && TrySelectDistanceScalingMultiplier(character, 0, out float selectedDistanceScaling, scope))
        {
            distanceScaling = selectedDistanceScaling;
            hasEffect = true;
        }

        if (!hasEffect)
        {
            return false;
        }

        multiplier = damage * GetPerLevelMultiplier(character, damagePerLevel) * distanceScaling;
        return true;
    }

    private static bool TrySelectSpeedMultiplier(Character character, out float multiplier)
    {
        multiplier = 1f;
        if (!TryGetStatRuleScope(character, out LevelRuleScope scope, out _))
        {
            return false;
        }

        bool hasSpeed = TrySelectFloatValue(character, rule => rule.Speed, out float speed, scope);
        bool hasPerLevel = TrySelectFloatValue(character, rule => rule.SpeedPerLevel, out float perLevel, scope);
        if (!hasSpeed && !hasPerLevel)
        {
            return false;
        }

        float result = (hasSpeed ? speed : 1f) * GetPerLevelMultiplier(character, hasPerLevel ? perLevel : 0f);
        if (result <= 0f || float.IsNaN(result) || float.IsInfinity(result))
        {
            return false;
        }

        multiplier = result;
        return true;
    }

    private static void StoreSpeedMultiplier(Character character, ZDO zdo)
    {
        TrySelectSpeedMultiplier(character, out float multiplier);
        // Neutral/omitted rules need no new saved key; removed rules reset a prior bonus.
        if (zdo.GetFloat(SpeedMultiplierKey, 1f) != multiplier)
        {
            zdo.Set(SpeedMultiplierKey, multiplier);
        }
    }

    internal static float GetSpeedMultiplier(Character? character)
    {
        if (!IsLevelSystemEnabled() || character == null || character.IsPlayer())
        {
            return 1f;
        }

        ZNetView? view = CharacterNetworkView(character);
        ZDO? zdo = view != null && view.IsValid() ? view.GetZDO() : null;
        if (zdo == null || IsFrozenKingPhaseTwo(zdo))
        {
            return 1f;
        }

        // Read the owner's saved result, including inherited stats. Do not reselect rules
        // or depend on modifier eligibility in this per-movement-call path.
        float multiplier = zdo.GetFloat(CompanionSpeedKey, -1f);
        if (multiplier < 0f) multiplier = zdo.GetFloat(SpeedMultiplierKey, 1f);
        return multiplier > 0f && !float.IsInfinity(multiplier) ? multiplier : 1f;
    }

    private static bool TrySelectScalePerLevel(Character character, out float scalePerLevel)
    {
        scalePerLevel = 0f;
        if (!TryGetScaleRuleScope(character, out LevelRuleScope scope))
        {
            return false;
        }

        if (!TrySelectFloatValue(character, rule => rule.ScalePerLevel, out float selectedScalePerLevel, scope))
        {
            return false;
        }

        scalePerLevel = Mathf.Max(0f, selectedScalePerLevel);
        return true;
    }

    internal static bool TryGetDamageMultiplier(Character character, out float multiplier)
    {
        multiplier = 1f;
        if (!IsLevelSystemEnabled() || character == null || character.IsPlayer())
        {
            return false;
        }

        ZNetView? nview = character.m_nview;
        if (nview == null || !nview.IsValid())
        {
            return false;
        }

        ZDO zdo = nview.GetZDO();
        if (zdo == null) return false;
        float companion = zdo.GetFloat(CompanionDamageKey, -1f);
        if (companion >= 0f)
        {
            multiplier = companion;
            return !Mathf.Approximately(multiplier, 1f);
        }
        if (!zdo.GetBool(DamageAppliedKey, false))
        {
            return false;
        }

        multiplier = Mathf.Max(0f, zdo.GetFloat(DamageMultiplierKey, 1f));
        return !Mathf.Approximately(multiplier, 1f);
    }

    internal static bool TryGetStoredHealthMultiplier(ZDO zdo, out float multiplier)
    {
        multiplier = float.NaN;
        if (zdo == null) return false;
        multiplier = zdo.GetFloat(CompanionHealthKey, float.NaN);
        if (multiplier > 0f) return true;
        if (!zdo.GetBool(HealthAppliedKey, false))
        {
            return false;
        }

        multiplier = zdo.GetFloat(HealthMultiplierKey, float.NaN);
        return true;
    }

    internal static bool ReplacesVanillaLevelDamage(Character? character)
    {
        if (!IsLevelSystemEnabled() || character == null || character.IsPlayer())
        {
            return false;
        }

        ZNetView? nview = character.m_nview;
        if (nview == null || !nview.IsValid())
        {
            return false;
        }

        ZDO zdo = nview.GetZDO();
        if (zdo != null && zdo.GetFloat(CompanionDamageKey, -1f) >= 0f)
            return zdo.GetBool(CompanionDamageGrowthKey, false);
        return zdo != null &&
               zdo.GetBool(DamageAppliedKey, false) &&
               zdo.GetBool(DamageReplacesVanillaKey, false);
    }

    internal static bool TrySelectModifierChances(Character character, out ModifierChanceDefinition chances)
    {
        chances = new ModifierChanceDefinition();
        if (!IsLevelSystemEnabled() || character == null || character.IsPlayer())
        {
            return false;
        }

        if (!TryGetModifierRuleScope(character, out LevelRuleScope scope, out bool allowDistanceScaling))
        {
            return false;
        }

        LevelRuleSearch search = GetRuleSearch(character, scope);
        Dictionary<string, ModifierDefinition> modifiers = GetEffectiveModifierDefinitions(search);
        if (!CreatureModifierManager.ApplyModifierChances(chances, modifiers))
        {
            return false;
        }

        float distanceMultiplier = 1f;
        if (allowDistanceScaling)
        {
            TrySelectModifierDistanceScalingMultiplier(search, out distanceMultiplier);
        }

        foreach (string modifier in CreatureModifierManager.GetKnownModifierKeys())
        {
            float? chance = chances.Get(modifier);
            if (chance.HasValue)
            {
                chances.Set(modifier, Mathf.Clamp(chance.Value * distanceMultiplier, 0f, 100f));
            }
        }

        return true;
    }

    internal static bool TrySelectModifierPowers(Character character, out ModifierPowerDefinition powers)
    {
        powers = new ModifierPowerDefinition();
        if (!IsLevelSystemEnabled() || character == null || character.IsPlayer())
        {
            return false;
        }

        if (!TryGetModifierRuleScope(character, out LevelRuleScope scope, out _))
        {
            return false;
        }

        Dictionary<string, ModifierDefinition> modifiers =
            GetEffectiveModifierDefinitions(GetRuleSearch(character, scope));
        if (!CreatureModifierManager.ApplyModifierPowers(powers, modifiers))
        {
            return false;
        }

        foreach (string modifier in CreatureModifierManager.GetKnownModifierKeys())
        {
            float? power = powers.Get(modifier);
            if (power.HasValue)
            {
                powers.Set(modifier, CreatureModifierManager.ResolveModifierPower(modifier, power));
            }
        }

        return true;
    }

    // This is an authorization limit: resolve it from the server's current rules even if
    // neither creature is loaded locally. The owner supplies no cap in the request or ZDO.
    internal static int GetReflectionDamageCap(ZDO source, Character prefab)
    {
        Vector3 origin = source.GetVec3(ZDOVars.s_spawnPoint, source.GetPosition());
        bool enforcer = CreatureKarmaManager.IsEnforcerZdo(source);
        var context = new LevelRuleContext(GetPrefabName(prefab.gameObject), GetBiome(origin),
            GetHorizontalDistance(origin), prefab.IsBoss(), enforcer);
        var scope = GetSpawnPolicy(CreatureManagerSpawnLifecycle.GetSpawnSource(source)).ModifierScope;
        return SelectReflectionDamageCap(context, scope, enforcer && CreatureKarmaManager.IsKarmaSystemEnabled());
    }

    private static int SelectReflectionDamageCap(LevelRuleContext context, LevelRuleScope scope, bool useEnforcerRules)
    {
        lock (Sync)
        {
            int? leaderCap = useEnforcerRules
                ? FindReflectionDamageCap(EnforcerModifierRules, context, LevelRuleScope.Full) : null;
            return leaderCap ?? FindReflectionDamageCap(ActiveDefinitions, context, scope)
                ?? CreatureModifierManager.ReflectionDefaultDamageCap;
        }
    }

    private static int? FindReflectionDamageCap(LevelDefinition[] rules, LevelRuleContext context, LevelRuleScope scope)
    {
        int? cap = null;
        LevelRuleCandidate best = default;
        for (int i = 0; i < rules.Length; i++)
        {
            LevelDefinition rule = rules[i];
            int? value = rule.Modifiers?.TryGetValue("reflection", out var reflection) == true
                ? reflection.ReflectionDamageCap : null;
            if (!value.HasValue && !rule.ModifiersCleared) continue;
            if (!TryMatchRule(rule, context, i, scope, out var candidate) ||
                (cap.HasValue && candidate.CompareTo(best) <= 0)) continue;
            best = candidate;
            cap = value ?? CreatureModifierManager.ReflectionDefaultDamageCap;
        }
        return cap;
    }

    private static Dictionary<string, ModifierDefinition> GetEffectiveModifierDefinitions(LevelRuleSearch search)
    {
        if (search.EffectiveModifiers != null)
        {
            return search.EffectiveModifiers;
        }

        // Candidates are most specific first. A clear cuts off all lower-priority inheritance.
        var candidates = search.Candidates;
        int firstClear = candidates.FindIndex(static candidate => candidate.Definition.ModifiersCleared);
        int inheritedCount = firstClear < 0 ? candidates.Count : firstClear;
        Dictionary<string, ModifierDefinition> effective = new(StringComparer.OrdinalIgnoreCase);
        for (int index = inheritedCount - 1; index >= 0; index--)
        {
            var modifiers = candidates[index].Definition.Modifiers;
            if (modifiers == null) continue;
            foreach (KeyValuePair<string, ModifierDefinition> entry in modifiers)
            {
                if (entry.Value == null)
                {
                    continue;
                }

                if (!effective.TryGetValue(entry.Key, out ModifierDefinition current))
                {
                    effective[entry.Key] = entry.Value.Clone();
                    continue;
                }

                current.OverlayFrom(entry.Value);
            }
        }

        search.EffectiveModifiers = effective;
        return effective;
    }

    private static bool HasDistanceScalingValue(List<float>? scaling, int index)
    {
        return scaling != null && scaling.Count > index && scaling[index] > 0f;
    }

    private static bool TrySelectRule(Character character, Func<LevelDefinition, bool> hasEffect, out LevelDefinition rule, LevelRuleScope scope = LevelRuleScope.Full)
    {
        rule = null!;
        LevelRuleSearch search = GetRuleSearch(character, scope);
        foreach (LevelRuleCandidate candidate in search.Candidates)
        {
            if (!hasEffect(candidate.Definition))
            {
                continue;
            }

            rule = candidate.Definition;
            return true;
        }

        return false;
    }

    private static LevelRuleSearch GetRuleSearch(Character character, LevelRuleScope scope)
    {
        int frame = Time.frameCount;
        if (CachedRuleSearch != null &&
            CachedRuleSearchFrame == frame &&
            CachedRuleSearchScope == scope &&
            CachedRuleSearchCharacter == character)
        {
            return CachedRuleSearch;
        }

        LevelDefinition[] definitions;
        lock (Sync)
        {
            definitions = ActiveDefinitions;
        }

        LevelRuleContext context = LevelRuleContext.From(character);
        CachedRuleSearch = new LevelRuleSearch(context, MatchCandidates(definitions, context, scope));
        CachedRuleSearchCharacter = character;
        CachedRuleSearchScope = scope;
        CachedRuleSearchFrame = frame;
        return CachedRuleSearch;
    }

    // Called only for an Enforcer's initial roll, after distance scaling of ordinary rules.
    internal static void OverlayEnforcerModifiers(Character character, Dictionary<string, ModifierDefinition> modifiers, ref bool cleared)
    {
        LevelDefinition[] rules;
        lock (Sync) rules = EnforcerModifierRules;
        if (rules.Length == 0) return;
        var candidates = MatchCandidates(rules, LevelRuleContext.From(character), LevelRuleScope.Full);
        for (int index = candidates.Count - 1; index >= 0; --index)
        {
            LevelDefinition rule = candidates[index].Definition;
            ModifierDefinition.OverlayBlock(modifiers, ref cleared, rule.Modifiers, rule.ModifiersCleared);
        }
    }

    private static List<LevelRuleCandidate> MatchCandidates(LevelDefinition[] definitions, LevelRuleContext context, LevelRuleScope scope)
    {
        List<LevelRuleCandidate> candidates = new(definitions.Length);
        for (int index = 0; index < definitions.Length; index++)
        {
            if (TryMatchRule(definitions[index], context, index, scope, out LevelRuleCandidate candidate))
            {
                candidates.Add(candidate);
            }
        }

        candidates.Sort((left, right) => right.CompareTo(left));
        return candidates;
    }

    private static bool TrySelectFloatValue(Character character, Func<LevelDefinition, float?> selector, out float value, LevelRuleScope scope = LevelRuleScope.Full)
    {
        value = 0f;
        if (!TrySelectRule(character, rule => selector(rule).HasValue, out LevelDefinition rule, scope))
        {
            return false;
        }

        float? selected = selector(rule);
        if (!selected.HasValue)
        {
            return false;
        }

        value = selected.Value;
        return true;
    }

    private static bool TrySelectDistanceScalingMultiplier(Character character, int valueIndex, out float multiplier, LevelRuleScope scope = LevelRuleScope.Full)
    {
        multiplier = 1f;
        if (!TrySelectRule(character, rule => HasDistanceScalingValue(rule.DistanceScaling, valueIndex), out LevelDefinition rule, scope))
        {
            return false;
        }

        multiplier = GetDistanceScalingMultiplier(GetRuleSearch(character, scope).Context.Distance, rule.DistanceScaling, valueIndex);
        return true;
    }

    private static bool TrySelectModifierDistanceScalingMultiplier(LevelRuleSearch search, out float multiplier)
    {
        multiplier = 1f;
        foreach (LevelRuleCandidate candidate in search.Candidates)
        {
            LevelDefinition rule = candidate.Definition;
            if (!HasModifierDistanceScalingValue(rule.ModifierDistanceScaling))
            {
                continue;
            }

            multiplier = GetModifierDistanceScalingMultiplier(search.Context.Distance, rule.ModifierDistanceScaling);
            return true;
        }

        return false;
    }

    private static bool HasModifierDistanceScalingValue(List<float>? scaling)
    {
        return scaling is { Count: 3 };
    }

    private static bool TryMatchRule(LevelDefinition definition, LevelRuleContext context, int index, LevelRuleScope scope, out LevelRuleCandidate candidate)
    {
        candidate = new LevelRuleCandidate(definition, 0, index);
        string target = (definition.Target ?? "").Trim();
        if (target.Length == 0)
        {
            return false;
        }

        bool regularBoss = context.IsBoss && !context.IsEnforcer;
        if (scope == LevelRuleScope.BaselineOnly &&
            (regularBoss ? !IsBossTarget(target) : !IsGlobalTarget(target)))
        {
            return false;
        }

        string biome = (definition.Biome ?? "").Trim();
        bool hasBiomeCondition = biome.Length > 0;
        if (hasBiomeCondition && !MatchesBiome(biome, context.Biome))
        {
            return false;
        }

        int biomeSpecificity = hasBiomeCondition ? 50 : 0;
        if (IsGlobalTarget(target))
        {
            if (regularBoss)
            {
                return false;
            }

            candidate = new LevelRuleCandidate(definition, biomeSpecificity, index);
            return true;
        }

        if (IsBossTarget(target))
        {
            if (!regularBoss)
            {
                return false;
            }

            candidate = new LevelRuleCandidate(definition, 150 + biomeSpecificity, index);
            return true;
        }

        if (string.Equals(target, context.PrefabName, StringComparison.OrdinalIgnoreCase))
        {
            candidate = new LevelRuleCandidate(definition, 300 + biomeSpecificity, index);
            return true;
        }

        List<string>? prefabs = definition.Prefabs;
        if (prefabs is { Count: > 0 })
        {
            bool matchedPrefab = false;
            foreach (string prefab in prefabs)
            {
                if (!string.Equals(prefab, context.PrefabName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                matchedPrefab = true;
                break;
            }

            if (!matchedPrefab)
            {
                return false;
            }

            candidate = new LevelRuleCandidate(definition, 200 + biomeSpecificity, index);
            return true;
        }

        if ((context.IsEnforcer || !context.IsBoss || BossCanUseBiomeRule(definition, scope)) && MatchesBiome(target, context.Biome))
        {
            candidate = new LevelRuleCandidate(definition, 100, index);
            return true;
        }

        return false;
    }

    private static float GetPerLevelMultiplier(Character character, float perLevel)
    {
        if (perLevel <= 0f)
        {
            return 1f;
        }

        int level = Math.Max(1, character.GetLevel());
        return Mathf.Max(0f, 1f + (level - 1) * perLevel);
    }

    private static bool IsGlobalTarget(string target)
    {
        return string.Equals(target, "global", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBossTarget(string target)
    {
        return string.Equals(target, "boss", StringComparison.OrdinalIgnoreCase);
    }

    private static bool BossCanUseBiomeRule(LevelDefinition definition, LevelRuleScope scope)
    {
        // Shared biome YAML supplies only level weights, never boss stats or modifiers.
        return (definition.IsPreset || scope == LevelRuleScope.LevelWeights) &&
               CreatureManagerPlugin.BossesFollowBiomeLevelPreset?.Value == CreatureManagerPlugin.Toggle.On;
    }

    private static float GetDistanceScalingMultiplier(float distance, List<float>? scaling, int valueIndex)
    {
        if (scaling == null || scaling.Count <= valueIndex)
        {
            return 1f;
        }

        float perStep = Mathf.Max(0f, scaling[valueIndex]);
        if (perStep <= 0f)
        {
            return 1f;
        }

        float interval = scaling.Count >= 3 && scaling[2] > 0f ? scaling[2] : 1000f;
        int steps = Mathf.FloorToInt(distance / interval);
        if (scaling.Count >= 4 && scaling[3] > 0f)
        {
            steps = Math.Min(steps, Mathf.FloorToInt(scaling[3]));
        }

        return Mathf.Max(0f, 1f + steps * perStep);
    }

    private static float GetModifierDistanceScalingMultiplier(float distance, List<float>? scaling)
    {
        if (scaling is not { Count: 3 })
        {
            return 1f;
        }

        float perStep = Mathf.Max(0f, scaling[0]);
        float interval = scaling[1] > 0f ? scaling[1] : 1000f;
        int steps = Mathf.FloorToInt(distance / interval);
        if (scaling[2] > 0f)
        {
            steps = Math.Min(steps, Mathf.FloorToInt(scaling[2]));
        }

        return Mathf.Max(0f, 1f + steps * perStep);
    }

    private static bool ApplyHealthMultiplier(Character character, float multiplier)
    {
        if (multiplier <= 0f || float.IsNaN(multiplier) || float.IsInfinity(multiplier))
        {
            return false;
        }

        float vanillaMaxHealth = character.GetMaxHealthBase() * Math.Max(1, character.GetLevel());
        float targetMaxHealth = vanillaMaxHealth * multiplier;
        if (targetMaxHealth <= 0f || float.IsNaN(targetMaxHealth) || float.IsInfinity(targetMaxHealth))
        {
            return false;
        }

        float currentMaxHealth = character.GetMaxHealth();
        if (Mathf.Approximately(currentMaxHealth, targetMaxHealth))
        {
            return true;
        }

        float currentHealth = character.GetHealth();
        float missingHealth = Mathf.Max(0f, currentMaxHealth - currentHealth);
        if (!CreaturePovCompatibility.TrySetRawMaxHealth(character, targetMaxHealth)) return false;
        // This is a raw max-health write: PoV must still apply difficulty once.
        // Restore the deficit against its resulting max, without its raw-HP conversion.
        if (CreaturePovCompatibility.HasHealthBridge) targetMaxHealth = character.GetMaxHealth();
        if (currentMaxHealth > 0f && currentHealth > 0f)
        {
            if (targetMaxHealth <= 0f || float.IsNaN(targetMaxHealth) || float.IsInfinity(targetMaxHealth)) return false;
            float minimumHealth = Mathf.Min(1f, targetMaxHealth);
            CreaturePovCompatibility.SetFinalHealth(character, Mathf.Clamp(targetMaxHealth - missingHealth, minimumHealth, targetMaxHealth));
        }
        return true;
    }

    private static bool TrySelectLevel(List<float> weights, string prefabName, out int level)
    {
        level = 1;
        if (weights.Count == 0)
        {
            CreatureManagerPlugin.Log.LogWarning($"Level rule for '{prefabName}' has no level weights. Use [weightLevel1, weightLevel2, ...].");
            return false;
        }

        float total = 0f;
        int lastPositiveLevel = 1;
        for (int index = 0; index < weights.Count; index++)
        {
            if (weights[index] <= 0f)
            {
                continue;
            }

            total += weights[index];
            lastPositiveLevel = index + 1;
        }

        if (total <= 0f)
        {
            CreatureManagerPlugin.Log.LogWarning($"Level rule for '{prefabName}' has no positive level weights.");
            return false;
        }

        float roll = UnityEngine.Random.Range(0f, total);
        for (int index = 0; index < weights.Count; index++)
        {
            float weight = Math.Max(0f, weights[index]);
            if (roll < weight)
            {
                level = index + 1;
                return true;
            }

            roll -= weight;
        }

        level = lastPositiveLevel;
        return true;
    }

    private static Heightmap.Biome GetBiome(Vector3 position)
    {
        if (WorldGenerator.instance == null)
        {
            return Heightmap.Biome.None;
        }

        try
        {
            return WorldGenerator.instance.GetBiome(position);
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogDebug($"Failed to resolve biome for level rule at {position}: {ex.Message}");
            return Heightmap.Biome.None;
        }
    }

    private static float GetHorizontalDistance(Vector3 position)
    {
        return Mathf.Sqrt(position.x * position.x + position.z * position.z);
    }

    private static string NormalizeBiomeName(string biomeName)
    {
        return new string((biomeName ?? "")
            .Where(character => !char.IsWhiteSpace(character) && character != '_' && character != '-')
            .Select(char.ToLowerInvariant)
            .ToArray());
    }

    private static bool MatchesBiome(string biomeName, Heightmap.Biome currentBiome)
    {
        string normalized = NormalizeBiomeName(biomeName);
        if (normalized.Length == 0)
        {
            return false;
        }

        if (CreatureKarmaManager.TryResolveBiomeName(biomeName, out Heightmap.Biome parsedBiome))
        {
            return (currentBiome & parsedBiome) != 0;
        }

        if (NormalizeBiomeName(currentBiome.ToString()) == normalized)
        {
            return true;
        }

        return CreatureKarmaManager.TryGetBiomeDisplayName(currentBiome, out string displayName) &&
               NormalizeBiomeName(displayName) == normalized;
    }

    private readonly struct LevelRuleContext
    {
        internal string PrefabName { get; }
        internal Heightmap.Biome Biome { get; }
        internal float Distance { get; }
        internal bool IsBoss { get; }
        internal bool IsEnforcer { get; }

        internal LevelRuleContext(string prefabName, Heightmap.Biome biome, float distance, bool isBoss, bool isEnforcer)
        {
            PrefabName = prefabName;
            Biome = biome;
            Distance = distance;
            IsBoss = isBoss;
            IsEnforcer = isEnforcer;
        }

        internal static LevelRuleContext From(Character character)
        {
            return new LevelRuleContext(
                GetPrefabName(character.gameObject),
                GetBiome(character.transform.position),
                GetHorizontalDistance(character.transform.position),
                character.IsBoss(),
                CreatureKarmaManager.IsEnforcer(character));
        }
    }

    private readonly struct LevelRuleCandidate
    {
        internal LevelRuleCandidate(LevelDefinition definition, int specificity, int index)
        {
            Definition = definition;
            Specificity = specificity;
            Index = index;
        }

        internal LevelDefinition Definition { get; }
        private int Specificity { get; }
        private int Index { get; }

        internal int CompareTo(LevelRuleCandidate other)
        {
            int specificity = Specificity.CompareTo(other.Specificity);
            return specificity != 0 ? specificity : Index.CompareTo(other.Index);
        }
    }

    private sealed class LevelRuleSearch
    {
        internal LevelRuleSearch(LevelRuleContext context, List<LevelRuleCandidate> candidates)
        {
            Context = context;
            Candidates = candidates;
        }

        internal LevelRuleContext Context { get; }
        internal List<LevelRuleCandidate> Candidates { get; }
        internal Dictionary<string, ModifierDefinition>? EffectiveModifiers { get; set; }
    }

    private static string GetPrefabName(GameObject gameObject)
    {
        string name = gameObject.name;
        int cloneIndex = name.IndexOf("(Clone)", StringComparison.Ordinal);
        if (cloneIndex >= 0)
        {
            name = name.Substring(0, cloneIndex);
        }

        return name.Trim();
    }
}

internal sealed class CreatureLevelEffectsState : MonoBehaviour
{
    private readonly Dictionary<int, Material> MaterialsByVisualState = new();
    private readonly Dictionary<GameObject, bool> OriginalActiveStates = new();
    private bool Initialized;
    internal Vector3 OriginalLocalScale { get; private set; } = Vector3.one;
    internal Material? OriginalMainMaterial { get; private set; }

    internal static CreatureLevelEffectsState Get(LevelEffects levelEffects)
    {
        CreatureLevelEffectsState state = levelEffects.GetComponent<CreatureLevelEffectsState>();
        return state != null ? state : levelEffects.gameObject.AddComponent<CreatureLevelEffectsState>();
    }

    internal void EnsureInitialized(LevelEffects levelEffects)
    {
        if (Initialized)
        {
            return;
        }

        Initialized = true;
        OriginalLocalScale = levelEffects.transform.localScale;
        OriginalMainMaterial = GetFirstMaterial(levelEffects.m_mainRender);
        RecordOriginalActive(levelEffects.m_baseEnableObject);
        foreach (LevelEffects.LevelSetup setup in levelEffects.m_levelSetups)
        {
            RecordOriginalActive(setup?.m_enableObject);
        }
    }

    internal bool GetOriginalActive(GameObject gameObject, bool fallback)
    {
        return OriginalActiveStates.TryGetValue(gameObject, out bool active) ? active : fallback;
    }

    internal Material GetOrCreateMaterial(int visualState, LevelEffects.LevelSetup setup)
    {
        if (MaterialsByVisualState.TryGetValue(visualState, out Material material) && material != null)
        {
            return material;
        }

        material = OriginalMainMaterial != null
            ? new Material(OriginalMainMaterial)
            : new Material(Shader.Find("Standard"));
        CreatureLevelManager.ApplyColorProperties(material, setup);
        MaterialsByVisualState[visualState] = material;
        return material;
    }

    private void RecordOriginalActive(GameObject? gameObject)
    {
        if (gameObject != null && !OriginalActiveStates.ContainsKey(gameObject))
        {
            OriginalActiveStates[gameObject] = gameObject.activeSelf;
        }
    }

    private static Material? GetFirstMaterial(Renderer? renderer)
    {
        if (renderer == null)
        {
            return null;
        }

        Material[] materials = renderer.sharedMaterials;
        return materials.Length > 0 ? materials[0] : null;
    }

    private void OnDestroy()
    {
        foreach (Material material in MaterialsByVisualState.Values)
        {
            if (material != null)
            {
                Destroy(material);
            }
        }

        MaterialsByVisualState.Clear();
        OriginalActiveStates.Clear();
    }
}

internal sealed class CreatureCharacterScaleState : MonoBehaviour
{
    private bool Initialized { get; set; }
    internal Vector3 OriginalLocalScale { get; private set; } = Vector3.one;

    internal static CreatureCharacterScaleState Get(Character character)
    {
        CreatureCharacterScaleState state = character.GetComponent<CreatureCharacterScaleState>();
        return state != null ? state : character.gameObject.AddComponent<CreatureCharacterScaleState>();
    }

    internal static void RestoreIfPresent(Character character)
    {
        CreatureCharacterScaleState state = character.GetComponent<CreatureCharacterScaleState>();
        if (state != null && state.Initialized)
        {
            character.transform.localScale = state.OriginalLocalScale;
        }
    }

    internal void EnsureInitialized(Character character)
    {
        if (Initialized)
        {
            return;
        }

        OriginalLocalScale = character.transform.localScale;
        Initialized = true;
    }
}
