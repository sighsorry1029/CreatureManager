using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace CreatureManager;

// Owner-local decisions only. The game's existing UpdateTarget cadence, attack gate and
// subsequent target validation/abandonment still run; no target IDs or timers are persisted.
internal static class CreatureTargeting
{
    private const float CloseRange = 8f;
    private const float MaxHoldSeconds = 15f;
    private static readonly Dictionary<Character, TargetState> States = new();
    private static readonly HashSet<int> AdditionalPrefabHashes = new();
    private static readonly Func<BaseAI, Vector3, bool> HavePath =
        AccessTools.MethodDelegate<Func<BaseAI, Vector3, bool>>(
            AccessTools.DeclaredMethod(typeof(BaseAI), "HavePath", new[] { typeof(Vector3) }));

    private sealed class TargetState
    {
        internal ZDO Zdo = null!;
        internal long Owner;
        internal ushort OwnerRevision;
        internal float NextAttempt;
        internal Player? HeldPlayer;
        internal float HoldUntil;
    }

    // Character and view are loaded from the original protected BaseAI fields inside
    // MonsterAI.UpdateTarget by the transpiler, rather than accessed through publicized C#.
    internal static Character? SelectTarget(Character? vanillaTarget, MonsterAI ai, Character creature, ZNetView view)
    {
        var mode = CreatureManagerPlugin.PlayerTargetSwitching.Value;
        if (mode is not (CreatureManagerPlugin.TargetSwitchMode.On or CreatureManagerPlugin.TargetSwitchMode.BossesEnforcersAndPrefabs) ||
            CreatureManagerPlugin.PlayerTargetSwitchChance.Value <= 0)
        {
            return vanillaTarget;
        }

        if (view == null || !view.IsValid() || !view.IsOwner() || creature.IsDead() || creature.IsTamed() || !ai.IsAlerted())
        {
            States.Remove(creature);
            return vanillaTarget;
        }

        ZDO zdo = view.GetZDO();
        if (CreatureLevelManager.IsFrozenKingPhaseTwo(zdo) ||
            (mode == CreatureManagerPlugin.TargetSwitchMode.BossesEnforcersAndPrefabs &&
             !creature.IsBoss() && !AdditionalPrefabHashes.Contains(zdo.GetPrefab()) && !CreatureKarmaManager.IsEnforcer(creature)))
        {
            States.Remove(creature);
            return vanillaTarget;
        }

        Character current = ai.GetTargetCreature();
        float now = Time.time;
        States.TryGetValue(creature, out TargetState? state);
        if (state != null && !MatchesOwner(state, zdo))
        {
            States.Remove(creature);
            state = null;
        }

        if (current == null || current.IsDead() || !BaseAI.IsEnemy(creature, current))
        {
            if (state?.HeldPlayer is not null) ReleaseHold(state, now);
            return vanillaTarget;
        }

        if (state == null)
        {
            States[creature] = new TargetState
            {
                Zdo = zdo, Owner = zdo.GetOwner(), OwnerRevision = zdo.OwnerRevision,
                NextAttempt = now + CreatureManagerPlugin.PlayerTargetSwitchInterval.Value
            };
            return vanillaTarget;
        }

        if (state.HeldPlayer is { } held)
        {
            // Never restore a target that vanilla or another mod already cleared/replaced.
            if (held == current && now < state.HoldUntil &&
                CanSelect(ai, creature, held) && HasPath(ai, held))
            {
                return held;
            }

            ReleaseHold(state, now);
        }

        if (now < state.NextAttempt)
        {
            return vanillaTarget;
        }

        // A failed roll, empty candidate set or unreachable selection consumes this attempt.
        state.NextAttempt = now + CreatureManagerPlugin.PlayerTargetSwitchInterval.Value;
        int chance = CreatureManagerPlugin.PlayerTargetSwitchChance.Value;
        float roll = chance < 100 ? UnityEngine.Random.value * 100f : 0f;
        bool distantOnly = roll >= chance;
        Vector3 origin = default;
        float minDistanceSquared = 0f;
        if (distantOnly)
        {
            // Only the extra probability band restricts candidates. Random.value can be exactly 1.
            float boostedChance = chance * CreatureManagerPlugin.DistantTargetSwitchChanceMultiplier.Value;
            if (!(roll < boostedChance || boostedChance >= 100f)) return vanillaTarget;
            origin = creature.transform.position;
            minDistanceSquared = Mathf.Max(CloseRange * CloseRange, (current.transform.position - origin).sqrMagnitude);
        }

        Player? selected = null;
        int count = 0;
        foreach (Player player in Player.GetAllPlayers())
        {
            if (player == null || player == current) continue;
            if (distantOnly && (player.transform.position - origin).sqrMagnitude <= minDistanceSquared) continue;
            if (!CanSelect(ai, creature, player)) continue;
            // Reservoir selection avoids sorting, temporary lists and a nearest-player bias.
            if (UnityEngine.Random.Range(0, ++count) == 0) selected = player;
        }

        // Only the selected player's path is queried, not a path for every candidate.
        if (selected == null || !HasPath(ai, selected)) return vanillaTarget;
        state.HeldPlayer = selected;
        state.HoldUntil = now + MaxHoldSeconds;
        return selected;
    }

    private static bool MatchesOwner(TargetState state, ZDO zdo) =>
        ReferenceEquals(state.Zdo, zdo) && state.Owner == zdo.GetOwner() && state.OwnerRevision == zdo.OwnerRevision;

    internal static void OnAttackStarted(Character creature, ZNetView view, Player target)
    {
        if (States.Count == 0 || creature == null || !States.TryGetValue(creature, out TargetState state) ||
            !ReferenceEquals(state.HeldPlayer, target) || view == null || !view.IsValid() || !view.IsOwner() ||
            !MatchesOwner(state, view.GetZDO())) return;

        ReleaseHold(state, Time.time);
    }

    private static void ReleaseHold(TargetState state, float now)
    {
        state.HeldPlayer = null;
        // A late search or attack must not extend the deadline or restart an expired cooldown.
        state.NextAttempt = Mathf.Min(now, state.HoldUntil) + CreatureManagerPlugin.PlayerTargetSwitchInterval.Value;
    }

    private static bool CanSelect(MonsterAI ai, Character creature, Player player)
    {
        return !player.IsDead() && !player.m_aiSkipTarget &&
               !player.InGhostMode() && !player.InDebugFlyMode() &&
               !(player == Player.m_localPlayer && CinematicsManager.IsPlaying()) &&
               BaseAI.IsEnemy(creature, player) && !(ai.m_skipLavaTargets && player.AboveOrInLava()) &&
               ai.CanSenseTarget(player);
    }

    private static bool HasPath(MonsterAI ai, Player player)
    {
        // Original HavePath preserves flying behavior and the creature's navigation agent.
        return HavePath(ai, player.transform.position);
    }

    internal static void ForgetCharacter(Character character) => States.Remove(character);

    internal static void SetAdditionalPrefabs(string names)
    {
        AdditionalPrefabHashes.Clear();
        foreach (string entry in names.Split(','))
        {
            string name = entry.Trim();
            if (name.Length > 0) AdditionalPrefabHashes.Add(name.GetStableHashCode());
        }

        if (CreatureManagerPlugin.PlayerTargetSwitching.Value == CreatureManagerPlugin.TargetSwitchMode.BossesEnforcersAndPrefabs)
            ResetRuntimeState();
    }

    internal static void ResetRuntimeState() => States.Clear();
}
