using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Mask = CreatureManager.CreatureModifierManager.ModifierMask;

namespace CreatureManager;

internal static class CreatureHoming
{
    internal const float MaxDegreesPerSecond = 720f;
    internal const float WeakStrength = .9f;
    internal const float StrongReleaseSeconds = .05f;

    // Keep the roll and scatter out of Unity's random stream between vanilla spread rolls.
    internal static readonly System.Random Random = new();

    internal static bool IsStrong(ref bool? volley, int fired, float chance)
    {
        volley ??= fired == 0 && (chance >= 1f || chance > 0f && Random.NextDouble() < chance);
        return volley.Value;
    }

    internal static float WeakReleaseSeconds(float speed, float rayRadius, bool burst)
    {
        // Give wide shots and repeated volleys more room to miss. Slow, wide shots need a little extra.
        float width = Mathf.Clamp01(rayRadius / .5f);
        return Mathf.Lerp(.105f, .21f, burst ? 1f : width) + .03f * width * Mathf.InverseLerp(25f, 15f, speed);
    }
}

internal static class CreatureAttackLoadout
{
    internal const Mask Dependent = Mask.Homing | Mask.Enraged;

    internal static bool AwaitingLoadout(Character character) =>
        character is Humanoid humanoid && humanoid.GetBaseAI() is MonsterAI && !humanoid.didStart;

    // Inspect the equipment actually rolled by Humanoid.Start, once for both candidates.
    internal static Mask Unsupported(Character character, Mask requested)
    {
        Mask missing = requested & Dependent;
        if (missing == Mask.None || character is not Humanoid humanoid || humanoid.GetBaseAI() is not MonsterAI)
            return missing;

        if (humanoid.m_unarmedWeapon)
            missing &= ~WeaponSupport(humanoid, humanoid.m_unarmedWeapon.m_itemData, missing);
        if (missing == Mask.None) return missing;
        foreach (var item in humanoid.GetInventory().GetAllItems())
        {
            if (!item.IsWeapon()) continue;
            missing &= ~WeaponSupport(humanoid, item, missing);
            if (missing == Mask.None) return missing;
        }
        // Preserve the existing contract for projectiles that supply their damage at launch.
        if (CreatureCombatApi.HasProjectileSource(character)) return Mask.None;
        if ((missing & Mask.Enraged) != 0 && CreatureCombatApi.HasPhysicalAttackSource(character))
            missing &= ~Mask.Enraged;
        return missing;
    }

    private static Mask WeaponSupport(Humanoid humanoid, ItemDrop.ItemData weapon, Mask requested)
    {
        if (weapon.m_shared.m_aiTargetType != ItemDrop.ItemData.AiTarget.Enemy ||
            weapon.m_shared.m_attack is not { } attack || attack.m_attackType == Attack.AttackType.None ||
            !weapon.HavePrimaryAttack()) return Mask.None;

        bool shot = attack.m_attackType == Attack.AttackType.Projectile;
        bool checkPhysical = (requested & Mask.Enraged) != 0;
        if (!shot && !checkPhysical) return Mask.None;

        GameObject prefab = attack.m_attackProjectile;
        ItemDrop.ItemData? ammo = null;
        string ammoType = weapon.m_shared.m_ammoType;
        if (!string.IsNullOrEmpty(ammoType))
        {
            var inventory = humanoid.GetInventory();
            ammo = humanoid.GetAmmoItem();
            if (ammo == null || ammo.m_shared.m_ammoType != ammoType || !inventory.ContainsItem(ammo))
                ammo = inventory.GetAmmoItem(ammoType);
            if (ammo == null) return Mask.None;
            if (ammo.m_shared.m_attack?.m_attackProjectile is { } replacement && replacement) prefab = replacement;
        }
        IProjectile? receiver = shot && prefab ? prefab.GetComponent<IProjectile>() : null;
        Mask supported = (requested & Mask.Homing) != 0 && receiver is Projectile && prefab!.TryGetComponent<ZNetView>(out _)
            ? Mask.Homing : Mask.None;
        if (!checkPhysical) return supported;

        // A direct projectile (including its splash) normally inherits the weapon and ammo hit.
        // An independent AoE or a modded receiver can supply a different hit entirely.
        bool physical = receiver switch
        {
            Aoe { m_useAttackSettings: false } area => HasPhysical(area.m_damage) || HasPhysical(area.m_damagePerLevel),
            // Projectile.Setup clears the direct hit only when a child is actually configured.
            Projectile { m_onlySpawnedProjectilesDealDamage: true } childOnly when childOnly.m_spawnOnHit => false,
            not null and not (Projectile or Aoe) => true,
            _ => (!shot || receiver != null) && (HasPhysical(weapon.GetDamage()) ||
                (shot && ammo != null && HasPhysical(ammo.GetDamage())))
        };
        if (!physical)
        {
            physical = SecondaryDamage(attack.m_spawnOnTrigger) || SecondaryDamage(attack.m_spawnOnHit) ||
                       SecondaryDamage(weapon.m_shared.m_spawnOnHit) ||
                       receiver is Projectile p && (SecondaryDamage(p.m_spawnOnHit) || p.m_randomSpawnOnHit is { Count: > 0 });
        }
        return physical ? supported | Mask.Enraged : supported;
    }

    private static bool HasPhysical(in HitData.DamageTypes damage) =>
        damage.m_blunt > 0f || damage.m_slash > 0f || damage.m_pierce > 0f;

    private static bool SecondaryDamage(GameObject? prefab) =>
        prefab is not null && prefab && prefab.GetComponent<IProjectile>() is { } receiver &&
        (receiver is not Aoe area || area.m_useAttackSettings || HasPhysical(area.m_damage) || HasPhysical(area.m_damagePerLevel));
}

[HarmonyPatch(typeof(Attack), "FireProjectileBurst")]
internal static class CreatureHomingLaunchPatch
{
    internal static bool Available { get; private set; }

    // Hook only the actual weapon/ammo launch. Spawn-on-hit and other mods can call Setup independently.
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original,
        ILGenerator generator)
    {
        var codes = instructions.ToList();
        MethodInfo setup = AccessTools.DeclaredMethod(typeof(IProjectile), nameof(IProjectile.Setup),
            new[] { typeof(Character), typeof(Vector3), typeof(float), typeof(HitData), typeof(ItemDrop.ItemData), typeof(ItemDrop.ItemData) });
        var body = original.GetMethodBody();
        var receivers = body?.LocalVariables.Where(v => v.LocalType == typeof(IProjectile)).ToArray();
        FieldInfo character = AccessTools.DeclaredField(typeof(Attack), "m_character");
        FieldInfo fired = AccessTools.DeclaredField(typeof(Attack), "m_projectileBurstsFired");
        Available = setup != null && codes.Count(code => code.Calls(setup)) == 1 &&
                    body?.InitLocals == true && fired?.FieldType == typeof(int) && !fired.IsStatic &&
                    receivers?.Length == 1 && character?.FieldType == typeof(Humanoid) && CreatureHomingFlight.CanSteer;
        if (!Available)
        {
            CreatureManagerPlugin.Log.LogWarning("Homing disabled: the projectile launch or velocity contract is unavailable.");
            return codes;
        }
        int launch = codes.FindIndex(code => code.Calls(setup));
        // FireProjectileBurst runs once per volley. All pellets share this local inside the loop.
        // UpdateProjectile increments the burst counter after this method returns.
        var volley = generator.DeclareLocal(typeof(bool?));
        codes.InsertRange(launch + 1, new[]
        {
            new CodeInstruction(OpCodes.Ldloc, (short)receivers![0].LocalIndex),
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldfld, character),
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldfld, fired),
            new CodeInstruction(OpCodes.Ldloca, volley),
            new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(CreatureHomingLaunchPatch), nameof(ObserveLaunch)))
        });
        return codes;
    }

    private static void ObserveLaunch(IProjectile projectile, Humanoid shooter, Attack attack, int fired, ref bool? volley)
    {
        if (projectile is Projectile shot && attack.GetWeapon()?.m_shared.m_aiTargetType == ItemDrop.ItemData.AiTarget.Enemy)
            TryLaunch(shot, shooter, attack.m_projectileBursts > 1, fired, ref volley);
    }

    private static class CustomOwner
    {
        internal static readonly AccessTools.FieldRef<Projectile, Character>? Read =
            AccessTools.DeclaredField(typeof(Projectile), "m_owner") is { FieldType: var type } field && type == typeof(Character)
                ? AccessTools.FieldRefAccess<Projectile, Character>(field) : null;
    }

    internal static void ObserveCustomLaunch(Projectile shot, Humanoid shooter)
    {
        // The custom API reports individual launches without a parent Attack.
        bool? volley = null;
        if (CustomOwner.Read != null && CustomOwner.Read(shot) == shooter)
            TryLaunch(shot, shooter, false, 0, ref volley);
    }

    private static void TryLaunch(Projectile shot, Humanoid shooter, bool burst, int fired, ref bool? volley)
    {
        if (shooter is Player || !shooter ||
            !CreatureModifierManager.TryGetHoming(shooter, out float strongChance) ||
            CreatureLevelManager.GetValidView(shooter)?.IsOwner() != true || shooter.GetBaseAI() is not MonsterAI ai ||
            ai.GetTargetCreature() is not Player target || !target || target.IsDead() ||
            !BaseAI.IsEnemy(shooter, target) || !shot.TryGetComponent<ZNetView>(out var view) ||
            !view.IsValid() || !view.IsOwner() || shot.TryGetComponent<CreatureHomingFlight>(out _)) return;

        CreatureHomingFlight.Launch(shot, target, CreatureHoming.IsStrong(ref volley, fired, strongChance), burst);
    }
}

[DefaultExecutionOrder(-100)]
internal sealed class CreatureHomingFlight : MonoBehaviour
{
    private const float TurnStart = 0.08f;
    private const float TurnEnd = 3f;
    private const float IndoorArcDegrees = 8f;
    private static readonly AccessTools.FieldRef<Projectile, Vector3>? Velocity =
        AccessTools.DeclaredField(typeof(Projectile), "m_vel") is { FieldType: var type } field && type == typeof(Vector3)
            ? AccessTools.FieldRefAccess<Projectile, Vector3>(field) : null;
    internal static bool CanSteer => Velocity != null;

    private Projectile shot = null!;
    private Player target = null!;
    private float turnRate, elapsed, releaseRadiusSq;

    internal static void Launch(Projectile projectile, Player player, bool strong, bool burst)
    {
        Vector3 velocity = projectile.GetVelocity();
        float speed = velocity.magnitude;
        if (!(speed > 0.0001f) || float.IsInfinity(speed)) return;
        Vector3 origin = projectile.transform.position;
        var flight = projectile.gameObject.AddComponent<CreatureHomingFlight>();
        flight.shot = projectile;
        flight.target = player;
        float strength = strong ? 1f : CreatureHoming.WeakStrength;
        flight.turnRate = strength * CreatureHoming.MaxDegreesPerSecond * Mathf.Deg2Rad;

        float distance = Vector3.Distance(origin, player.GetCenterPoint());
        float releaseSeconds = strong ? CreatureHoming.StrongReleaseSeconds :
            CreatureHoming.WeakReleaseSeconds(speed, projectile.m_rayRadius, burst);
        float radius = SteeringReleaseRadius(speed, distance, releaseSeconds);
        flight.releaseRadiusSq = radius * radius;

        float offset = LaunchOffset(strong, distance / speed);
        if (offset > 0f)
            Velocity!(projectile) = Deflect(velocity, offset, Character.InInterior(origin), (float)CreatureHoming.Random.NextDouble());
    }

    // Use launch values so gravity and target movement cannot change the release radius.
    private static float SteeringReleaseRadius(float speed, float distance, float releaseSeconds) =>
        Mathf.Min(speed * releaseSeconds, distance * .5f);

    private static float LaunchOffset(bool strong, float flightTime) =>
        strong ? 75f * Mathf.InverseLerp(.2f, .6f, flightTime) : 60f;

    private static Vector3 Deflect(Vector3 velocity, float degrees, bool indoor, float sample)
    {
        float speed = velocity.magnitude;
        Vector3 forward = velocity / speed;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        if (right.sqrMagnitude < 1e-8f) right = Vector3.Cross(Vector3.forward, forward);
        right.Normalize();
        Vector3 up = Vector3.Cross(forward, right);
        // Pick a direction on the upper half of the cone around this shot's actual launch axis.
        // In interiors keep the two side arcs low enough to avoid aiming at the ceiling.
        float arc = indoor ? IndoorArcDegrees : 90f;
        float roll = (sample < .5f ? sample * 2f * arc : 180f - (1f - sample) * 2f * arc) * Mathf.Deg2Rad;
        Vector3 sideways = right * Mathf.Cos(roll) + up * Mathf.Sin(roll);
        float angle = degrees * Mathf.Deg2Rad;
        return velocity * Mathf.Cos(angle) + sideways * (speed * Mathf.Sin(angle));
    }

    private void FixedUpdate()
    {
        // GetVelocity returns zero after impact or loss of ownership.
        Vector3 velocity = shot ? shot.GetVelocity() : Vector3.zero;
        if (shot && target && !target.IsDead() && velocity.sqrMagnitude > 0f)
        {
            Vector3 toTarget = target.GetCenterPoint() - shot.transform.position;
            float distanceSq = toTarget.sqrMagnitude;
            // Entering the radius ends steering even during free flight.
            if (distanceSq > releaseRadiusSq)
            {
                float dt = TakeTurnStep(Time.fixedDeltaTime, ref elapsed);
                if (dt > 0f && distanceSq > 0.000001f)
                    Velocity!(shot) = Vector3.RotateTowards(velocity, toTarget.normalized * velocity.magnitude,
                        turnRate * dt, 0f);
                if (elapsed < TurnEnd) return;
            }
        }

        enabled = false;
        Destroy(this);
    }

    // Only the portion of a physics tick inside the steering window consumes turn budget.
    private static float TakeTurnStep(float dt, ref float age)
    {
        float from = Mathf.Max(age, TurnStart);
        age = Mathf.Min(age + dt, TurnEnd);
        // Account for rounding over repeated fixed steps at the three-second boundary.
        if (Mathf.Approximately(age, TurnEnd)) age = TurnEnd;
        return Mathf.Max(0f, age - from);
    }
}
