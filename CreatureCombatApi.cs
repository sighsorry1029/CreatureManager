using System;

namespace CreatureManager;

/// <summary>
/// Optional, main-thread integration for attacks which do not enter the stock Attack pipeline.
/// Resolve by exact signature. Character.Damage still performs the actual damage and defense work.
/// </summary>
public static class CreatureCombatApi
{
    private static readonly Predicates Attacks = new();
    private static readonly Predicates ProjectileSources = new();
    private static readonly Predicates PhysicalAttackSources = new();
    private static bool ready;

    // Registrations can precede our Awake and survive a world change. Never retain a creature here.
    public static void RegisterCustomAttackState(Func<Character, bool> probe) => Attacks.Add(probe);
    public static void UnregisterCustomAttackState(Func<Character, bool> probe) => Attacks.Remove(probe);
    public static void RegisterCustomProjectileSource(Func<Character, bool> probe) => ProjectileSources.Add(probe);
    public static void UnregisterCustomProjectileSource(Func<Character, bool> probe) => ProjectileSources.Remove(probe);
    // An available scripted blunt, slash or pierce attack, including while the actor is idle.
    public static void RegisterCustomPhysicalAttackSource(Func<Character, bool> probe) => PhysicalAttackSources.Add(probe);
    public static void UnregisterCustomPhysicalAttackSource(Func<Character, bool> probe) => PhysicalAttackSources.Remove(probe);

    internal static void Start() => ready = true;
    internal static void Stop()
    {
        ready = false;
        Attacks.Clear();
        ProjectileSources.Clear();
        PhysicalAttackSources.Clear();
    }

    internal static bool CustomAttackActive(Character actor) => ready && Attacks.Any(actor);
    internal static bool HasProjectileSource(Character actor) => ready && ProjectileSources.Any(actor);
    internal static bool HasPhysicalAttackSource(Character actor) => ready && PhysicalAttackSources.Any(actor);

    public static bool ReplacesVanillaLevelDamage(Character actor) =>
        ready && CreatureLevelManager.ReplacesVanillaLevelDamage(actor);

    public static float GetAttackSpeedMultiplier(Character actor) =>
        ready ? CreatureModifierManager.GetCustomAttackSpeed(actor) : 1f;

    public static float GetSwiftMultiplier(Character actor) =>
        ready && CreatureModifierManager.TryGetSwiftMovementFactor(actor, out float factor) ? factor : 1f;

    public static bool IsUndodgeable(Character actor) =>
        ready && CreatureModifierManager.HasActiveUndodgeableModifier(actor);

    public static bool IsCasting(Character actor) =>
        ready && actor && actor.GetBaseAI() is MonsterAI ai &&
        (CreatureNecromancerAI.HasRitual(ai) || CreatureVoidcaller.IsChanneling(ai));

    // Call once at the decision to attack, before starting the pose. Re-evaluate range on success.
    public static bool TryBlink(Character actor, Player target) =>
        ready && actor && target && CreatureLevelManager.GetValidView(actor)?.IsOwner() == true &&
        CreatureLevelManager.GetValidView(target) != null && actor.GetBaseAI() is MonsterAI && !actor.IsDead() &&
        !IsCasting(actor) && !CustomAttackActive(actor) && CreatureModifierManager.TryBlink(actor, target);

    // Call on a committed offensive move, not on each impact or projectile.
    public static void NotifyCustomAttack(Character actor)
    {
        if (IsUndodgeable(actor) && CreatureLevelManager.GetValidView(actor) is { } view &&
            view.IsOwner() && !actor.IsDead())
            CreatureCombatEffects.EmitOwned(CreatureModifierFx.Stage.Undodgeable, view.GetZDO(), actor.GetCenterPoint());
    }

    // Only for a shot launched outside Attack.FireProjectileBurst. Call after Projectile.Setup.
    public static void RegisterCustomProjectile(Projectile projectile, Humanoid shooter)
    {
        if (ready && projectile && shooter && CreatureHomingLaunchPatch.Available &&
            HasProjectileSource(shooter))
            CreatureHomingLaunchPatch.ObserveCustomLaunch(projectile, shooter);
    }

    // The caller owns spawning and retirement. Invoke once after copying the level and before
    // retiring the original. No source roll, death, spawn, authority claim or raw ZDO transfer.
    public static bool InheritOnTransformation(Character source, Character target)
    {
        if (!ready || !CreatureLevelManager.IsLevelSystemEnabled() || source == target ||
            !OwnedWild(source) || !OwnedWild(target) || target.GetBaseAI() is not MonsterAI ||
            source.GetLevel() != target.GetLevel()) return false;

        return CreatureLevelManager.AdoptTransformation(source, target);
    }

    private static bool OwnedWild(Character actor) =>
        actor && !actor.IsPlayer() && CreatureLevelManager.GetValidView(actor) is { } view && view.IsOwner() &&
        !actor.IsTamed() && !actor.IsBoss() && !actor.IsDead() && actor.GetHealth() > 0f &&
        actor.GetBaseAI() && !CreatureLevelManager.IsFrozenKingPhaseTwo(actor) &&
        !CreatureKarmaManager.IsEnforcer(actor) && !CreatureKarmaManager.IsKarmaSummonedCreature(actor) &&
        CreatureManagerSpawnLifecycle.GetSpawnSource(actor) is not
            (CreatureSpawnSourceKind.PlayerSummon or CreatureSpawnSourceKind.TamedRestore or CreatureSpawnSourceKind.Raised);

    // Only registration changes allocate. Callbacks can remove themselves while being queried.
    private sealed class Predicates
    {
        private Func<Character, bool>[] handlers = Array.Empty<Func<Character, bool>>();
        private bool evaluating;

        internal void Add(Func<Character, bool> probe)
        {
            if (probe == null || Array.IndexOf(handlers, probe) >= 0) return;
            Array.Resize(ref handlers, handlers.Length + 1);
            handlers[handlers.Length - 1] = probe;
        }

        internal void Remove(Func<Character, bool> probe)
        {
            int index = Array.IndexOf(handlers, probe);
            if (index < 0) return;
            var updated = new Func<Character, bool>[handlers.Length - 1];
            Array.Copy(handlers, updated, index);
            Array.Copy(handlers, index + 1, updated, index, updated.Length - index);
            handlers = updated;
        }

        internal void Clear() => handlers = Array.Empty<Func<Character, bool>>();

        internal bool Any(Character actor)
        {
            if (evaluating || handlers.Length == 0) return false;
            evaluating = true;
            try
            {
                foreach (var probe in handlers)
                {
                    try { if (probe(actor)) return true; }
                    catch (Exception e)
                    {
                        Remove(probe);
                        CreatureManagerPlugin.Log?.LogWarning($"Disabled custom combat callback {probe.Method.Name}: {e.Message}");
                    }
                }
                return false;
            }
            finally { evaluating = false; }
        }
    }
}
