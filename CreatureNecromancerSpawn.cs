using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace CreatureManager;

internal static class CreatureNecromancerSpawn
{
    private static readonly int RaisedAt = "CreatureManager_RaisedAt".GetStableHashCode();
    private static readonly ConditionalWeakTable<ZDO, Completion> Shown = new();
    private sealed class Completion
    {
        internal ZDOID Id;
        internal long Stamp;
    }

    internal static bool IsRaised(ZDO zdo) =>
        CreatureManagerSpawnLifecycle.GetSpawnSource(zdo) == CreatureSpawnSourceKind.Raised;

    internal static bool IsEligibleVictim(Character character)
    {
        // Karma's general summon check also includes raised allies. Only exclude actual
        // Enforcers and minions here, including those whose ZDO flags are still pending.
        if (!character || character.IsPlayer() || character.IsTamed() || character.IsBoss() ||
            !character.TryGetComponent(out ZNetView view) || !view.IsValid() ||
            CreatureKarmaManager.IsEnforcer(character) || CreatureKarmaManager.IsRuntimeSummonedCreature(character))
            return false;
        return IsEligibleVictim(view.GetZDO(), character);
    }

    internal static bool IsEligibleVictim(ZDO zdo, Character prefab)
    {
        if (zdo == null || !IsEligiblePrefab(prefab) || zdo.GetBool(ZDOVars.s_tamed) ||
            CreatureLevelManager.IsFrozenKingPhaseTwo(zdo) || CreatureModifierManager.HasNecromancer(zdo) ||
            CreatureKarmaManager.IsEnforcerOrSummoned(zdo)) return false;
        CreatureSpawnSourceKind source = CreatureManagerSpawnLifecycle.GetSpawnSource(zdo);
        Character.Faction faction = CreatureFactionManager.GetSynchronizedFaction(zdo, prefab);
        return source is not (CreatureSpawnSourceKind.PlayerSummon or CreatureSpawnSourceKind.TamedRestore) &&
            faction is not (Character.Faction.Players or Character.Faction.PlayerSpawned or Character.Faction.TrainingDummy);
    }

    private static bool IsEligiblePrefab(Character prefab) => prefab && !prefab.IsPlayer() && !prefab.IsBoss() &&
        prefab.TryGetComponent(out BaseAI _) && !CreatureLevelManager.IsFrozenKingPhaseTwo(prefab) &&
        (!prefab.TryGetComponent(out Tameable tameable) || !tameable.m_startsTamed);

    internal static bool TryRaise(int prefabHash, int level, Vector3 position, string modifiers, Character.Faction faction)
    {
        ZNetScene scene = ZNetScene.instance;
        if (!scene || !ZNet.instance || !CreatureLevelManager.IsLevelSystemEnabled() ||
            !CreatureDomainManager.IsSynchronizedConfigurationReady() || level < 1) return false;
        GameObject prefab = scene.GetPrefab(prefabHash);
        if (!prefab || !prefab.TryGetComponent(out Character template) || !IsEligiblePrefab(template) ||
            !prefab.TryGetComponent(out ZNetView _)) return false;

        GameObject? instance = null;
        bool committed = false;
        try
        {
            CreatureManagerSpawnLifecycle.BeginSourceContext(CreatureSpawnSourceKind.Raised);
            try { instance = UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity); }
            finally { CreatureManagerSpawnLifecycle.EndSourceContext(); }
            if (!instance.TryGetComponent(out Character creature) || !instance.TryGetComponent(out ZNetView view) ||
                !view.IsValid() || !view.IsOwner()) return false;
            ZDO zdo = view.GetZDO();
            if (zdo.GetPrefab() != prefabHash || !IsRaised(zdo)) return false;

            creature.m_faction = faction;
            CreatureFactionManager.ApplyFactionToZdo(creature, CreatureFactionManager.GetDisplayName(faction));
            CreatureFactionManager.SetupBaseAi(creature.GetBaseAI());
            if (!CreatureLevelManager.TryApplyForcedLevel(creature, level, out _)) return false;
            if (!CreatureModifierManager.RestoreRaisedModifiers(creature, zdo, modifiers))
                return false;
            CreatureManagerCharacterLifecycle.ApplyLevelAndModifiers(creature);
            float max = creature.GetMaxHealth();
            if (creature.GetLevel() != level || !(max > 0f) || float.IsInfinity(max)) return false;
            CreaturePovCompatibility.SetFinalHealth(creature, max);
            zdo.Set(RaisedAt, ZNet.instance.GetTime().Ticks);
            committed = true;
            ShowRecentRaise(creature);
            return true;
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Necromancer raise for {prefab.name}: {ex.Message}");
            return committed;
        }
        finally
        {
            // Destruction here is an aborted spawn, not a Character death and cannot issue loot or death signals.
            if (!committed && instance) scene.Destroy(instance);
        }
    }

    internal static void ShowRecentRaise(Character character)
    {
        if (!character || !ZNet.instance || !character.TryGetComponent(out ZNetView view) || !view.IsValid()) return;
        ZDO zdo = view.GetZDO();
        long stamp = zdo.GetLong(RaisedAt);
        if (stamp <= 0 || !IsRaised(zdo)) return;
        long age = ZNet.instance.GetTime().Ticks - stamp;
        if (age < -TimeSpan.TicksPerSecond || age > 3L * TimeSpan.TicksPerSecond) return;
        Completion seen = Shown.GetValue(zdo, static _ => new Completion());
        if (seen.Id == zdo.m_uid && seen.Stamp == stamp) return;
        seen.Id = zdo.m_uid;
        seen.Stamp = stamp;
        CreatureNecromancerVisual.Complete(character.transform.position);
    }

    internal static bool CanDrop(CharacterDrop drop) =>
        !drop || !drop.TryGetComponent(out ZNetView view) || !view.IsValid() || !IsRaised(view.GetZDO());
}

[HarmonyPatch(typeof(CharacterDrop), "OnDeath")]
internal static class CreatureNecromancerRaisedDirectLootPatch
{
    private static bool Prefix(CharacterDrop __instance) => CreatureNecromancerSpawn.CanDrop(__instance);
}

[HarmonyPatch(typeof(Ragdoll), "SaveLootList", typeof(CharacterDrop))]
internal static class CreatureNecromancerRaisedRagdollLootPatch
{
    private static bool Prefix(CharacterDrop characterDrop) => CreatureNecromancerSpawn.CanDrop(characterDrop);
}
