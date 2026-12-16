using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Mono.Cecil;
using MonoMod.Utils;

// The public contract must work for consumers that only hold game assembly references.
internal static class CustomCombatContracts
{
    private const BindingFlags Flags = BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static bool Exists(UnityEngine.Object item) => !ReferenceEquals(item, null);

    // Character and UnityEngine.Object need native Unity initialization. Substitute
    // only the null check and two field getters in the offline predicate copy.
    private static MethodInfo LoadoutCheck(Assembly plugin)
    {
        var method = plugin.GetType("CreatureManager.CreatureAttackLoadout", true)!
            .GetMethod("Unsupported", Flags | BindingFlags.NonPublic)!;
        using var copy = new DynamicMethodDefinition(method);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
        foreach (var i in copy.Definition.Body.Instructions)
        {
            if (i.Operand is not MethodReference call) continue;
            if (call.DeclaringType.FullName == "UnityEngine.Object" && call.Name == "op_Implicit")
            {
                i.Operand = copy.Module.ImportReference(typeof(CustomCombatContracts).GetMethod(nameof(Exists), Flags | BindingFlags.NonPublic)!);
                continue;
            }
            FieldInfo? field = (call.DeclaringType.FullName, call.Name) switch
            {
                ("Character", "GetBaseAI") => typeof(Character).GetField("m_baseAI", BindingFlags.Instance | BindingFlags.NonPublic),
                ("Humanoid", "GetInventory") => typeof(Humanoid).GetField("m_inventory", BindingFlags.Instance | BindingFlags.NonPublic),
                _ => null
            };
            if (field == null) continue;
            i.OpCode = Mono.Cecil.Cil.OpCodes.Ldfld;
            i.Operand = copy.Module.ImportReference(field);
        }
        return copy.Generate();
    }

    internal static void Run(Assembly plugin)
    {
        var type = plugin.GetType("CreatureManager.CreatureCombatApi", true)!;
        Require(type.IsPublic && type.IsAbstract && type.IsSealed, "public static API");
        Require(!plugin.GetReferencedAssemblies().Any(a => a.Name == "MonsterHare" || a.Name == "CustomCreatures"),
            "no consumer references");
        T Bind<T>(string name, BindingFlags access = BindingFlags.Public) where T : Delegate
        {
            var invoke = typeof(T).GetMethod("Invoke")!;
            var signature = invoke.GetParameters().Select(p => p.ParameterType).ToArray();
            var method = type.GetMethod(name, Flags | access | BindingFlags.ExactBinding, null, signature, null);
            Require(method != null && method.ReturnType == invoke.ReturnType && !method.ContainsGenericParameters, name);
            return (T)method!.CreateDelegate(typeof(T));
        }
        var start = Bind<Action>("Start", BindingFlags.NonPublic);
        var stop = Bind<Action>("Stop", BindingFlags.NonPublic);
        var active = Bind<Func<Character, bool>>("CustomAttackActive", BindingFlags.NonPublic);
        var source = Bind<Func<Character, bool>>("HasProjectileSource", BindingFlags.NonPublic);
        var physical = Bind<Func<Character, bool>>("HasPhysicalAttackSource", BindingFlags.NonPublic);
        var register = Bind<Action<Func<Character, bool>>>("RegisterCustomAttackState");
        var unregister = Bind<Action<Func<Character, bool>>>("UnregisterCustomAttackState");
        var addSource = Bind<Action<Func<Character, bool>>>("RegisterCustomProjectileSource");
        var removeSource = Bind<Action<Func<Character, bool>>>("UnregisterCustomProjectileSource");
        var addPhysical = Bind<Action<Func<Character, bool>>>("RegisterCustomPhysicalAttackSource");
        var removePhysical = Bind<Action<Func<Character, bool>>>("UnregisterCustomPhysicalAttackSource");
        var blink = Bind<Func<Character, Player, bool>>("TryBlink");
        var inherit = Bind<Func<Character, Character, bool>>("InheritOnTransformation");
        var casting = Bind<Func<Character, bool>>("IsCasting");
        var dodge = Bind<Func<Character, bool>>("IsUndodgeable");
        var level = Bind<Func<Character, bool>>("ReplacesVanillaLevelDamage");
        var speed = Bind<Func<Character, float>>("GetAttackSpeedMultiplier");
        var swift = Bind<Func<Character, float>>("GetSwiftMultiplier");
        var notify = Bind<Action<Character>>("NotifyCustomAttack");
        var launch = Bind<Action<Projectile, Humanoid>>("RegisterCustomProjectile");
        // The real eligibility path only reads the AI, unequipped slot and inventory.
        // Keep all three managed so the check runs against the game's DLL without Unity.
        T Empty<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
        var actor = Empty<Humanoid>();
        var inventory = Empty<Inventory>();
        const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(Inventory).GetField("m_inventory", fields)!.SetValue(inventory, new List<ItemDrop.ItemData>());
        typeof(Humanoid).GetField("m_inventory", fields)!.SetValue(actor, inventory);
        var ai = typeof(Character).GetField("m_baseAI", fields)!;
        ai.SetValue(actor, Empty<MonsterAI>());
        var unsupported = LoadoutCheck(plugin);
        Type mask = unsupported.ReturnType;
        long enraged = Convert.ToInt64(Enum.Parse(mask, "Enraged"));
        long homing = Convert.ToInt64(Enum.Parse(mask, "Homing"));
        long both = enraged | homing;
        long Missing(long requested) => Convert.ToInt64(unsupported.Invoke(null, new[] { actor, Enum.ToObject(mask, requested) }));
        var log = plugin.GetType("CreatureManager.CreatureManagerPlugin", true)!.GetProperty("Log", Flags | BindingFlags.Public)!;
        object? saved = log.GetValue(null);
        using var fixture = new BepInEx.Logging.ManualLogSource("Custom combat test");
        int warnings = 0, failures = 0, calls = 0;
        fixture.LogEvent += (_, e) =>
        {
            if (e.Level == BepInEx.Logging.LogLevel.Warning && e.Data.ToString().StartsWith("Disabled custom combat callback"))
                warnings++;
        };
        try
        {
            stop();
            log.SetValue(null, fixture);
            Func<Character, bool> broken = c => { failures++; throw new Exception("fixture"); };
            Func<Character, bool> probe = c => { calls++; return ReferenceEquals(c, actor) && !active(c); };
            register(broken);
            register(probe);
            register(probe);
            addSource(probe);
            int physicalCalls = 0;
            Func<Character, bool> hasStrike = c => { physicalCalls++; return ReferenceEquals(c, actor); };
            addPhysical(hasStrike);
            addPhysical(hasStrike);
            Require(!active(actor) && !source(actor) && !physical(actor) && physicalCalls == 0 &&
                calls == 0 && !blink(actor, null!) &&
                !inherit(actor, actor) && !casting(actor) && !dodge(actor) && !level(actor) &&
                speed(actor) == 1f && swift(actor) == 1f, "consumer-first order starts inert");
            notify(actor);
            launch(null!, null!);
            start();
            Require(active(actor) && active(actor) && failures == 1 && warnings == 1 && calls == 2,
                "bad probe disabled once, next callback works, recursion is bounded");
            unregister(probe);
            Require(!active(actor) && source(actor), "single unregister removes duplicates without removing a projectile source");
            removeSource(probe);
            Require(!source(actor) && Missing(homing) == homing && physicalCalls == 0, "Homing ignores custom physical attacks");
            Require(!active(actor) && Missing(both) == homing && Missing(enraged) == 0,
                "unarmed idle monster with custom physical attacks qualifies only for Enraged");
            ai.SetValue(actor, null);
            Require(Missing(both) == both, "custom eligibility requires MonsterAI");
            ai.SetValue(actor, Empty<MonsterAI>());
            removePhysical(hasStrike);
            Require(!physical(actor) && Missing(both) == both, "single unregister clears duplicate physical sources");
            addSource(probe);
            Require(Missing(both) == 0, "legacy projectile source keeps both capabilities");
            removeSource(probe);
            Func<Character, bool> once = null!;
            once = _ => { unregister(once); return false; };
            register(once);
            register(probe);
            addSource(probe);
            addPhysical(hasStrike);
            Require(active(actor), "self-removal keeps the rest of this evaluation valid");
            stop();
            start();
            Require(!active(actor) && !source(actor) && !physical(actor), "clear registrations at plugin teardown");
        }
        finally
        {
            stop();
            log.SetValue(null, saved);
        }
        System.Console.WriteLine("Custom combat: optional signatures, unarmed Enraged, independent Homing, registration order, inactive defaults, re-entry, callback failure isolation, independent cleanup and unload verified.");
    }

    private static void Require(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("Custom combat contract failed: " + what);
    }
}
