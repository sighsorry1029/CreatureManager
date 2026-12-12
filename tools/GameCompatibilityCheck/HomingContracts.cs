using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using HarmonyLib;
using Mono.Cecil;
using MonoMod.Utils;
using UnityEngine;

internal static class HomingContracts
{
    private const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    private delegate float TurnStep(float dt, ref float age);
    private delegate bool StrongRoll(ref bool? volley, int fired, float chance);

    internal static void Run(Assembly plugin)
    {
        var modifiers = plugin.GetType("CreatureManager.CreatureModifierManager", true)!;
        var mask = modifiers.GetNestedType("ModifierMask", BindingFlags.NonPublic)!;
        Require(Convert.ToInt64(Enum.Parse(mask, "Homing")) == 1L << 32, "persistent high mask bit");
        var homing = plugin.GetType("CreatureManager.CreatureHoming", true)!;
        var roll = (StrongRoll)homing.GetMethod("IsStrong", Static)!.CreateDelegate(typeof(StrongRoll));
        bool? volley = null;
        Require(roll(ref volley, 0, 1f) && roll(ref volley, 0, 0f), "same volley keeps its strong roll");
        volley = null;
        Require(!roll(ref volley, 0, 0f) && !roll(ref volley, 0, 1f), "same volley keeps its weak roll");
        foreach (int index in new[] { 1, 2, 15, 19 })
        {
            volley = null;
            Require(!roll(ref volley, index, 1f), "follow-up volley must be weak");
        }
        float rate = (float)homing.GetField("MaxDegreesPerSecond", Static)!.GetRawConstantValue()!;
        Require((float)modifiers.GetField("HomingDefaultStrongChance", Static)!.GetRawConstantValue()! == .5f &&
                (float)homing.GetField("WeakStrength", Static)!.GetRawConstantValue()! == .9f, "default chance and weak turn strength");
        var flight = plugin.GetType("CreatureManager.CreatureHomingFlight", true)!;
        var deflect = (Func<Vector3, float, bool, float, Vector3>)flight.GetMethod("Deflect", Static)!
            .CreateDelegate(typeof(Func<Vector3, float, bool, float, Vector3>));
        var offset = (Func<bool, float, float>)flight.GetMethod("LaunchOffset", Static)!
            .CreateDelegate(typeof(Func<bool, float, float>));
        Require(offset(true, .8f) == 75f && offset(true, .4f) is > 0f and < 75f && offset(true, .2f) == 0f &&
                offset(false, .2f) == 60f && offset(false, .8f) == 60f, "only strong shots ease their cone at short range");
        float defaultAngle = offset(false, .8f);
        foreach (Vector3 launch in new[] { Vector3.forward * 25f, new Vector3(-6f, 2f, 4f), Vector3.up, Vector3.down })
        foreach (float sample in new[] { 0f, .25f, .5f, .75f, .999f })
        foreach (bool indoor in new[] { false, true })
        {
            Vector3 v = deflect(launch, defaultAngle, indoor, sample);
            Require(Math.Abs(v.magnitude - launch.magnitude) < .001f &&
                    Math.Abs(Vector3.Dot(launch.normalized, v.normalized) - .5f) < .0001f,
                "60 degree cone keeps speed around each launch axis, including vertical aim");
            Require(deflect(launch, 0f, indoor, sample) == launch, "zero launch angle");
            if (launch.y == 0f)
                Require(v.y >= -.0001f && (!indoor || v.y < v.magnitude * .13f), "low indoor arc and no downward scatter");
        }
        Require(deflect(Vector3.forward, 90f, false, .5f).y > .99f &&
                deflect(Vector3.forward, 90f, true, .1f).x > .98f &&
                deflect(Vector3.forward, 90f, true, .9f).x < -.98f, "outdoor crest and both dungeon sides");

        var weak = (Func<float, float, bool, float>)homing.GetMethod("WeakReleaseSeconds", Static)!
            .CreateDelegate(typeof(Func<float, float, bool, float>));
        var radius = (Func<float, float, float, float>)flight.GetMethod("SteeringReleaseRadius", Static)!
            .CreateDelegate(typeof(Func<float, float, float, float>));
        float strong = (float)homing.GetField("StrongReleaseSeconds", Static)!.GetRawConstantValue()!;
        Require(Math.Abs(radius(30f, 15f, weak(30f, 0f, false)) - 3.15f) < .001f &&
                Math.Abs(radius(15f, 10f, weak(15f, .5f, true)) - 3.6f) < .001f &&
                Math.Abs(radius(25f, 25f, weak(25f, .5f, true)) - 5.25f) < .001f &&
                Math.Abs(radius(40f, 30f, weak(40f, .1f, true)) - 8.4f) < .001f,
            "weak release distances for Draugr, Hatchling, Dragon and GoblinKing beam");
        Require(radius(40f, 10f, weak(40f, .1f, true)) == 5f && radius(40f, 10f, strong) == 2f,
            "half-distance cap on short launches and closer strong release");

        var step = (TurnStep)flight.GetMethod("TakeTurnStep", Static)!.CreateDelegate(typeof(TurnStep));
        float age = 0f;
        Require(step(.08f, ref age) == 0f, "free initial flight");
        step(.4f, ref age);
        Require(step(.02f, ref age) > 0f, "steering continues past the previous cutoff");
        foreach (var (dt, ticks) in new[] { (.02f, 150), (.05f, 60), (.16f, 19), (1f, 3) })
        {
            age = 0f;
            double total = 0;
            for (int tick = 0; tick < ticks; ++tick) total += step(dt, ref age) * rate;
            Require(age == 3f && Math.Abs(total - 2102.4) < .01 && step(dt, ref age) == 0f,
                "steering lasts from 0.08 to 3 seconds after launch, including partial ticks");
        }

        var hook = plugin.GetType("CreatureManager.CreatureHomingLaunchPatch", true)!;
        var rewrite = hook.GetMethod("Transpiler", Static)!;
        var fire = AccessTools.DeclaredMethod(typeof(Attack), "FireProjectileBurst");
        var fired = AccessTools.DeclaredField(typeof(Attack), "m_projectileBurstsFired");
        var update = PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(typeof(Attack), "UpdateProjectile")).ToList();
        int fireIndex = update.FindIndex(i => i.Calls(fire));
        int increment = update.FindIndex(i => i.StoresField(fired));
        Require(fireIndex >= 0 && increment > fireIndex &&
                update.Skip(fireIndex + 1).Take(increment - fireIndex - 1).Any(i => i.LoadsField(fired)) &&
                update[increment - 1].opcode == OpCodes.Add, "game increments the burst counter after firing");
        var generator = new DynamicMethod("HomingBurst", typeof(void), Type.EmptyTypes).GetILGenerator();
        var original = PatchProcessor.GetOriginalInstructions(fire, generator).ToList();
        var setup = AccessTools.DeclaredMethod(typeof(IProjectile), nameof(IProjectile.Setup));
        var observe = hook.GetMethod("ObserveLaunch", Static)!;
        List<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> codes) =>
            ((IEnumerable<CodeInstruction>)rewrite.Invoke(null, new object[] { codes, fire, generator })!).ToList();
        var site = original.Single(i => i.Calls(setup));
        var log = plugin.GetType("CreatureManager.CreatureManagerPlugin", true)!.GetProperty("Log", Static)!;
        object? previous = log.GetValue(null);
        using var fixture = new BepInEx.Logging.ManualLogSource("Expected missing Homing contracts");
        int warnings = 0;
        fixture.LogEvent += (_, e) =>
        {
            Require(e.Level == BepInEx.Logging.LogLevel.Warning && e.Data.ToString().StartsWith("Homing disabled"), "narrow diagnostic");
            warnings++;
        };
        try
        {
            log.SetValue(null, fixture);
            Require(!Rewrite(original.Where(i => i != site)).Any(i => i.Calls(observe)), "missing launch");
            Require(!Rewrite(original.Concat(new[] { site })).Any(i => i.Calls(observe)), "ambiguous launch");
            Require(warnings == 2, "one warning per incompatible launch");
        }
        finally { log.SetValue(null, previous); }
        var patched = Rewrite(original);
        int setupIndex = patched.IndexOf(site);
        int observeIndex = patched.FindIndex(i => i.Calls(observe));
        Require(patched.Count(i => i.Calls(setup)) == 1 && patched.Count(i => i.Calls(observe)) == 1 &&
                setupIndex >= 0 && observeIndex > setupIndex &&
                patched.Except(original).Count() == observeIndex - setupIndex, "original setup retained before observation");
        var locals = fire.GetMethodBody()!.LocalVariables;
        Require(locals[Convert.ToInt32(patched[setupIndex + 1].operand)].LocalType == typeof(IProjectile), "actual launch receiver");
        Require(patched[observeIndex - 2].LoadsField(fired) &&
                patched[observeIndex - 1].opcode == OpCodes.Ldloca &&
                patched[observeIndex - 1].operand is LocalBuilder local && local.LocalType == typeof(bool?) &&
                local.LocalIndex >= locals.Count && observe.GetParameters().Last().ParameterType == typeof(bool?).MakeByRefType(),
            "pass the burst counter and a dedicated per-invocation volley local by reference");
        var net = typeof(ZNet).GetField("m_instance", Static)!;
        var server = typeof(ZNet).GetField("m_isServer", Static)!;
        var world = typeof(ZDOMan).GetField("s_instance", Static)!;
        object? oldNet = net.GetValue(null), oldServer = server.GetValue(null), oldWorld = world.GetValue(null);
        try
        {
            net.SetValue(null, Shell<ZNet>());
            server.SetValue(null, true);
            world.SetValue(null, Shell<ZDOMan>());
            CheckWeakOnly(plugin, modifiers, Enum.Parse(mask, "Homing"));
        }
        finally
        {
            world.SetValue(null, oldWorld);
            server.SetValue(null, oldServer);
            net.SetValue(null, oldNet);
        }
        CheckWeapons(plugin);
        System.Console.WriteLine("Homing and Enraged: weapon, AoE and ammo eligibility, stock launch, missing/ambiguous launch, high mask bit, shared volley roll, weak follow-ups, launch cone, speed, indoor spread, steering release and 3-second window verified. No Unity physics or network session.");
    }

    private static void CheckWeakOnly(Assembly plugin, Type modifiers, object mask)
    {
        const string key = "CreatureManager_HomingStrongChance";
        var source = new ZDO { m_uid = new ZDOID(1921L, 801), Persistent = false };
        var target = new ZDO { m_uid = new ZDOID(1921L, 802), Persistent = false };
        var copy = modifiers.GetMethod("CopyStoredModifierPowers", Static)!;
        copy.Invoke(null, new[] { source, target, mask });
        Require(target.GetFloat(key, -1f) == .5f, "missing chance inherits the default");

        var powers = Activator.CreateInstance(plugin.GetType("CreatureManager.ModifierPowerDefinition", true)!)!;
        AccessTools.Method(powers.GetType(), "Set").Invoke(powers, new object[] { "homing", 0f });
        modifiers.GetMethod("StoreModifierPowers", Static)!.Invoke(null, new[] { source, mask, powers });
        copy.Invoke(null, new[] { source, target, mask });
        Require(target.GetFloat(key, -1f) == 0f, "explicit weak-only setting survives storage and inheritance");
        var specs = (System.Collections.IDictionary)modifiers.GetField("ModifierSpecsByKey", Static)!.GetValue(null)!;
        Require((bool)modifiers.GetMethod("IsModifierVisible", Static)!.Invoke(null, new[] { mask, target, specs["homing"] })!,
            "weak-only Homing still counts as an active effect");
    }

    // Supply a loadout without initializing a Unity Humanoid. Keep the game's actual inventory ammo selection.
    private static T Shell<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    private static readonly GameObject ArrowPrefab = Shell<GameObject>();
    private static readonly GameObject LocalPrefab = Shell<GameObject>();
    private static readonly GameObject AreaPrefab = Shell<GameObject>();
    private static readonly Aoe Area = Shell<Aoe>();
    private static readonly Projectile Arrow = Shell<Projectile>();
    private static readonly Inventory Loadout = Shell<Inventory>();
    private static Inventory GetInventory(Humanoid _) => Loadout;
    private static ItemDrop.ItemData? GetAmmoItem(Humanoid _) => null;
    private static bool Exists(UnityEngine.Object value) => !ReferenceEquals(value, null);
    private static IProjectile? Receiver(GameObject prefab) =>
        ReferenceEquals(prefab, ArrowPrefab) || ReferenceEquals(prefab, LocalPrefab) ? Arrow :
        ReferenceEquals(prefab, AreaPrefab) ? Area : null;
    private static bool Networked(GameObject prefab, out ZNetView? _) { _ = null; return ReferenceEquals(prefab, ArrowPrefab); }

    private static void CheckWeapons(Assembly plugin)
    {
        var source = plugin.GetType("CreatureManager.CreatureAttackLoadout", true)!.GetMethod("WeaponSupport", Static)!;
        using var copy = new DynamicMethodDefinition(source);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
        foreach (var i in copy.Definition.Body.Instructions)
        {
            if (i.Operand is not MethodReference call) continue;
            string? name = call.Name == "op_Implicit" && call.DeclaringType.FullName == "UnityEngine.Object" ? nameof(Exists)
                : call.Name == "GetComponent" && call.DeclaringType.FullName == "UnityEngine.GameObject" ? nameof(Receiver)
                : call.Name == "TryGetComponent" && call.DeclaringType.FullName == "UnityEngine.GameObject" ? nameof(Networked)
                : call.DeclaringType.FullName == "Humanoid" && call.Name is "GetInventory" or "GetAmmoItem" ? call.Name : null;
            if (name == null) continue;
            i.OpCode = Mono.Cecil.Cil.OpCodes.Call;
            i.Operand = copy.Module.ImportReference(typeof(HomingContracts).GetMethod(name, Static)!);
        }
        var actor = Shell<Humanoid>();
        var items = new List<ItemDrop.ItemData>();
        AccessTools.Field(typeof(Inventory), "m_inventory").SetValue(Loadout, items);
        var weapon = Shell<ItemDrop.ItemData>();
        weapon.m_shared = Shell<ItemDrop.ItemData.SharedData>();
        var primary = weapon.m_shared.m_attack = Shell<Attack>();
        primary.m_attackAnimation = "shoot";
        primary.m_attackType = Attack.AttackType.Projectile;
        primary.m_attackProjectile = ArrowPrefab;
        weapon.m_shared.m_aiTargetType = ItemDrop.ItemData.AiTarget.Enemy;
        MethodInfo run = copy.Generate();
        Type mask = source.ReturnType;
        long homing = Convert.ToInt64(Enum.Parse(mask, "Homing"));
        long enraged = Convert.ToInt64(Enum.Parse(mask, "Enraged"));
        long Support(long requested) => Convert.ToInt64(run.Invoke(null, new[] { actor, weapon, Enum.ToObject(mask, requested) }));
        bool Eligible() => Support(homing) == homing;
        Require(Eligible(), "direct attack");
        weapon.m_shared.m_damages.m_frost = 90f;
        Require(Support(homing | enraged) == homing, "frost-only projectile permits only Homing");
        weapon.m_shared.m_damages.m_pierce = 30f;
        Require(Support(homing | enraged) == (homing | enraged), "physical and elemental shot supports both");
        primary.m_attackProjectile = AreaPrefab;
        Require(Support(homing | enraged) == 0, "independent AoE ignores weapon damage");
        Area.m_damage.m_blunt = 5f;
        Require(Support(homing | enraged) == enraged, "independent physical AoE");
        primary.m_attackProjectile = ArrowPrefab;
        primary.m_attackType = Attack.AttackType.Area;
        weapon.m_shared.m_damages = new HitData.DamageTypes { m_poison = 90, m_chop = 200, m_pickaxe = 200 };
        Require(Support(homing | enraged) == 0, "poison and tool damage alone cannot roll Enraged");
        weapon.m_shared.m_damagesPerLevel.m_slash = 10;
        weapon.m_quality = 2;
        Require(Support(homing | enraged) == enraged, "quality adds a physical channel");
        primary.m_attackType = Attack.AttackType.None;
        Require(Support(enraged) == 0, "non-attack animation cannot deal weapon damage");
        weapon.m_quality = 1;
        primary.m_attackType = Attack.AttackType.Horizontal;
        Require(!Eligible(), "melee primary");
        primary.m_attackType = Attack.AttackType.Projectile;
        primary.m_attackProjectile = LocalPrefab;
        Require(!Eligible(), "no projectile owner");
        primary.m_attackProjectile = ArrowPrefab;
        primary.m_attackAnimation = "";
        Require(!Eligible(), "unusable primary");
        primary.m_attackAnimation = "shoot";
        weapon.m_shared.m_aiTargetType = ItemDrop.ItemData.AiTarget.Friend;
        weapon.m_shared.m_damages.m_blunt = 20;
        Require(Support(homing | enraged) == 0, "support projectile");
        weapon.m_shared.m_damages.m_blunt = 0;
        weapon.m_shared.m_aiTargetType = ItemDrop.ItemData.AiTarget.Enemy;
        weapon.m_shared.m_ammoType = "arrow";
        Require(!Eligible(), "required ammo absent");
        var ammo = Shell<ItemDrop.ItemData>();
        ammo.m_shared = Shell<ItemDrop.ItemData.SharedData>();
        ammo.m_shared.m_itemType = ItemDrop.ItemData.ItemType.Ammo;
        ammo.m_shared.m_ammoType = "arrow";
        ammo.m_shared.m_attack = Shell<Attack>();
        items.Add(ammo);
        Require(Eligible(), "ammo uses weapon projectile");
        ammo.m_shared.m_damages.m_pierce = 10;
        Require(Support(homing | enraged) == (homing | enraged), "ammo alone provides physical damage");
        ammo.m_shared.m_attack.m_attackProjectile = Shell<GameObject>();
        Require(!Eligible(), "non-projectile ammo override");
        primary.m_attackProjectile = null;
        ammo.m_shared.m_attack.m_attackProjectile = ArrowPrefab;
        Require(Eligible(), "projectile supplied solely by ammo");
    }

    private static void Require(bool result, string label)
    {
        if (!result) throw new InvalidOperationException("Homing: " + label);
    }
}
