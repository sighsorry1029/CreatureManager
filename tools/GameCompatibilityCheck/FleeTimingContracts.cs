using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using HarmonyLib;

internal static class FleeTimingContracts
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run(Assembly plugin)
    {
        Type timing = plugin.GetType("CreatureManager.CreatureFleeTiming", true)!;
        T Method<T>(string name) where T : Delegate =>
            (T)timing.GetMethod(name, Static)!.CreateDelegate(typeof(T));
        var configure = Method<Action<MonsterAI, float, float>>("Configure");
        var copy = Method<Action<MonsterAI, MonsterAI>>("Copy");
        var clear = Method<Action<MonsterAI>>("Clear");
        var bind = Method<Action<MonsterAI, MonsterAI>>("Bind");
        var attack = Method<Func<MonsterAI, float>>("AttackSeconds");
        var hurt = Method<Func<MonsterAI, float>>("HurtSeconds");
        var test = CheckRewrite(plugin, timing, attack.Method, hurt.Method);
        var reset = Method<Action>("Reset");
        Type domain = plugin.GetType("CreatureManager.CreatureDomainManager", true)!;
        Type awake = plugin.GetType("CreatureManager.CreatureManagerBaseAiAwakePatch", true)!;
        bool Wired(Type owner, string name, Delegate hook) => owner.GetMethods(Static).Where(m => m.Name == name)
            .Any(m => PatchProcessor.GetOriginalInstructions(m).Any(c => c.Calls(hook.Method)));
        Require(Wired(domain, "ApplyMonsterAiDefinition", configure) && Wired(domain, "CopySupportedMonsterAiFields", copy) &&
                Wired(awake, "Postfix", Method<Action<MonsterAI>>("BindSpawn")) && Wired(domain, "NotifyGameDataUnavailable", reset),
            "YAML overrides, prefab copies, actor creation and world teardown use timing selection");
        var sinceAttack = AccessTools.DeclaredField(typeof(MonsterAI), "m_timeSinceAttacking");
        var sinceHurt = AccessTools.DeclaredField(typeof(BaseAI), "m_timeSinceHurt");
        bool Flee(MonsterAI ai, float elapsed, float recent)
        {
            sinceAttack.SetValue(ai, elapsed);
            sinceHurt.SetValue(ai, recent);
            return test(ai);
        }

        // Instantiate just the managed AI fields that Unity normally copies from a prefab.
        MonsterAI New(float x, float y)
        {
            var ai = (MonsterAI)FormatterServices.GetUninitializedObject(typeof(MonsterAI));
            ai.m_fleeUnreachableSinceAttacking = x;
            ai.m_fleeUnreachableSinceHurt = y;
            ai.m_fleeIfHurtWhenTargetCantBeReached = true;
            return ai;
        }
        MonsterAI Spawn(MonsterAI prefab)
        {
            var ai = New(prefab.m_fleeUnreachableSinceAttacking, prefab.m_fleeUnreachableSinceHurt);
            bind(ai, prefab);
            return ai;
        }
        void Expect(MonsterAI ai, float x, float y, string label) =>
            Require(attack(ai) == x && hurt(ai) == y, label);

        var native = New(60, 20);
        var stock = Spawn(native);
        Expect(stock, 30, 20, "unconfigured prefab keeps vanilla timing even with 60 in its serialized field");
        Require(!Flee(stock, 30, 1) && Flee(stock, 31, 19) && !Flee(stock, 31, 20), "strict vanilla boundaries");
        var prefab = New(12, 8);
        configure(prefab, 12, 8);
        var actor = Spawn(prefab);
        Expect(actor, 12, 8, "configured instance");
        Require(!Flee(actor, 12, 1) && Flee(actor, 12.1f, 7.9f) && !Flee(actor, 15, 8), "strict configured boundaries");
        var clone = New(12, 8);
        copy(prefab, clone);
        Expect(Spawn(clone), 12, 8, "copy inherits explicit settings");
        copy(native, clone);
        Expect(Spawn(clone), 30, 20, "copy from unconfigured source clears previous opt-in");
        clear(prefab);
        Expect(Spawn(prefab), 30, 20, "new spawn after override removal");
        Expect(actor, 12, 8, "existing instance after reload");

        foreach (var pair in new[] { (0f, 0f), (-1f, 8f), (12f, -1f), (0f, 8f), (12f, 0f) })
        {
            var (x, y) = pair;
            var template = New(x, y);
            configure(template, x, y);
            var ai = Spawn(template);
            if (x == 0 && y == 8) Require(!Flee(ai, 0, 1) && Flee(ai, .1f, 1), "zero attack delay");
            else if (y == 0 && x == 12) Require(!Flee(ai, 31, 0), "zero recent hurt window suppresses fleeing");
            else Expect(ai, 30, 20, $"legacy or invalid pair ({x}, {y})");
        }
        reset();
        Expect(actor, 30, 20, "world reset forgets configured instances");
        System.Console.WriteLine("Flee timing checks passed. Original UpdateAI comparison IL, partial and ambiguous patches, configured and vanilla thresholds, copy and reload.");
    }

    private static Func<MonsterAI, bool> CheckRewrite(Assembly plugin, Type timing, MethodInfo attack, MethodInfo hurt)
    {
        var target = AccessTools.DeclaredMethod(typeof(MonsterAI), nameof(MonsterAI.UpdateAI), new[] { typeof(float) });
        var rewrite = timing.GetMethod("Transpiler", Static)!;
        bool Available() => (bool)timing.GetProperty("Available", Static)!.GetValue(null)!;
        var generator = new DynamicMethod("FleeTimingSource", typeof(void), Type.EmptyTypes).GetILGenerator();
        List<CodeInstruction> Input() => PatchProcessor.GetOriginalInstructions(target, generator);
        List<CodeInstruction> Apply(List<CodeInstruction> input) =>
            ((IEnumerable<CodeInstruction>)rewrite.Invoke(null, new object[] { input })!).ToList();
        var flag = AccessTools.DeclaredField(typeof(MonsterAI), nameof(MonsterAI.m_fleeIfHurtWhenTargetCantBeReached));
        var original = Input();
        int start = original.FindIndex(c => c.LoadsField(flag));
        int first = original.FindIndex(start, c => c.LoadsField(AccessTools.DeclaredField(typeof(MonsterAI), "m_timeSinceAttacking"))) + 1;
        int second = original.FindIndex(first, c => c.LoadsField(AccessTools.DeclaredField(typeof(BaseAI), "m_timeSinceHurt"))) + 1;
        Require(start > 0 && first > start && second > first && Equals(original[first].operand, 30f) &&
                Equals(original[second].operand, 20f), "expected stock flee block");

        var log = plugin.GetType("CreatureManager.CreatureManagerPlugin", true)!.GetProperty("Log", Static)!;
        object? previous = log.GetValue(null);
        using var fixture = new BepInEx.Logging.ManualLogSource("Expected flee timer mismatch");
        int warnings = 0;
        fixture.LogEvent += (_, e) => { if (e.Level == BepInEx.Logging.LogLevel.Warning) ++warnings; };
        try
        {
            log.SetValue(null, fixture);
            var partial = Input();
            partial[second].operand = 19f;
            var wrong = Input();
            wrong[first + 1].opcode = OpCodes.Blt_Un;
            var wrongExit = Input();
            wrongExit[second + 1].operand = generator.DefineLabel();
            var duplicate = Input();
            duplicate.AddRange(Input());
            foreach (var changed in new[] { partial, wrong, wrongExit, duplicate })
            {
                var before = changed.Select(c => (c.opcode, c.operand)).ToArray();
                var output = Apply(changed);
                Require(!Available() && output.Select(c => (c.opcode, c.operand)).SequenceEqual(before), "incompatible IL left intact");
            }
            Require(warnings == 1, "incompatible IL produces a single warning");
        }
        finally { log.SetValue(null, previous); }

        var patched = Apply(Input());
        Require(Available() && patched.Count == original.Count + 2 && patched[first + 1].Calls(attack) && patched[second + 2].Calls(hurt),
            "both constants replaced at the original sites");
        // Execute just the real timer comparisons. The native target, movement and AI lifecycle stay outside the fixture.
        var method = new DynamicMethod("FleeComparisons", typeof(bool), new[] { typeof(MonsterAI) }, typeof(FleeTimingContracts), true);
        var il = method.GetILGenerator();
        var skip = il.DefineLabel();
        var exit = patched.Single(c => c.labels.Contains((Label)patched[start + 1].operand));
        for (int n = first - 2; n <= second + 3; n++)
        {
            CodeInstruction code = patched[n];
            if (code.operand is FieldInfo field) il.Emit(code.opcode, field);
            else if (code.operand is MethodInfo call) il.Emit(code.opcode, call);
            else if (code.operand is Label label && exit.labels.Contains(label)) il.Emit(code.opcode, skip);
            else if (code.opcode == OpCodes.Ldarg_0) il.Emit(code.opcode);
            else throw new InvalidOperationException("Unexpected flee comparison IL " + code);
        }
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Ret);
        il.MarkLabel(skip);
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Ret);
        return (Func<MonsterAI, bool>)method.CreateDelegate(typeof(Func<MonsterAI, bool>));
    }

    private static void Require(bool passed, string detail)
    {
        if (!passed) throw new InvalidOperationException("Flee timing contract failed " + detail);
    }
}
