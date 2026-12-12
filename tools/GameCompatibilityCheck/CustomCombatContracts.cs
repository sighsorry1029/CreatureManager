using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;

// The public contract must work for consumers that only hold game assembly references.
internal static class CustomCombatContracts
{
    private const BindingFlags Flags = BindingFlags.Static | BindingFlags.DeclaredOnly;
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
        var register = Bind<Action<Func<Character, bool>>>("RegisterCustomAttackState");
        var unregister = Bind<Action<Func<Character, bool>>>("UnregisterCustomAttackState");
        var addSource = Bind<Action<Func<Character, bool>>>("RegisterCustomProjectileSource");
        var removeSource = Bind<Action<Func<Character, bool>>>("UnregisterCustomProjectileSource");
        var blink = Bind<Func<Character, Player, bool>>("TryBlink");
        var inherit = Bind<Func<Character, Character, bool>>("InheritOnTransformation");
        var casting = Bind<Func<Character, bool>>("IsCasting");
        var dodge = Bind<Func<Character, bool>>("IsUndodgeable");
        var level = Bind<Func<Character, bool>>("ReplacesVanillaLevelDamage");
        var speed = Bind<Func<Character, float>>("GetAttackSpeedMultiplier");
        var swift = Bind<Func<Character, float>>("GetSwiftMultiplier");
        var notify = Bind<Action<Character>>("NotifyCustomAttack");
        var launch = Bind<Action<Projectile, Humanoid>>("RegisterCustomProjectile");
        var actor = (Character)FormatterServices.GetUninitializedObject(typeof(Character));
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
            Require(!active(actor) && !source(actor) && calls == 0 && !blink(actor, null!) &&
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
            Require(!source(actor), "projectile unregister");
            Func<Character, bool> once = null!;
            once = _ => { unregister(once); return false; };
            register(once);
            register(probe);
            addSource(probe);
            Require(active(actor), "self-removal keeps the rest of this evaluation valid");
            stop();
            start();
            Require(!active(actor) && !source(actor), "clear registrations at plugin teardown");
        }
        finally
        {
            stop();
            log.SetValue(null, saved);
        }
        System.Console.WriteLine("Custom combat: optional signatures, registration order, inactive defaults, re-entry, callback failure isolation, independent cleanup and unload verified.");
    }

    private static void Require(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("Custom combat contract failed: " + what);
    }
}
