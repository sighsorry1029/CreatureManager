using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using HarmonyLib;
using UnityEngine;
using MonoMod.Utils;

// Runs against the original Managed files without installing detours or starting Unity.
internal static class NecromancerContracts
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run(Assembly plugin)
    {
        Type ai = plugin.GetType("CreatureManager.CreatureNecromancerAI", true)!;
        CheckTranspiler(plugin, ai);
        var navigation = CopyNavigation(ai.GetMethod("SharesNavigationSpace", Static)!);
        bool Same(Vector3 a, Vector3 b) => (bool)navigation.Invoke(null, new object[] { a, b })!;
        Require(Same(Vector3.zero, new Vector3(80f, 0f, 0f)), "adjacent outdoor zones can share a route");
        Require(!Same(Vector3.zero, new Vector3(0, 5000, 0)), "outdoor and interior routes are separate");
        Require(Same(new Vector3(0, 5000, 0), new Vector3(3, 5000, 0)), "nearby points inside the same dungeon");
        Require(!Same(new Vector3(0, 5000, 0), new Vector3(130, 5000, 0)), "different dungeon zones are separate");

        CheckRitualApproach(ai);
        CheckCasterCancellation(plugin, ai);
        CheckSnapshot(plugin);
        CheckRevivalHistory(plugin);
        System.Console.WriteLine("Necromancer contracts passed: AI branches, outdoor and dungeon reach/drift, body size, approach progress, per-caster cancellation, defaults and snapshots.");
    }

    private static void CheckRitualApproach(Type ai)
    {
        var radius = (Func<Vector3, float>)ai.GetMethod("CastRangeForBody", Static)!.CreateDelegate(typeof(Func<Vector3, float>));
        var within = (Func<Vector3, float, bool>)ai.GetMethod("WithinCastRange", Static)!
            .CreateDelegate(typeof(Func<Vector3, float, bool>));
        var drift = (Func<Vector3, bool>)ai.GetMethod("WithinChannelDrift", Static)!.CreateDelegate(typeof(Func<Vector3, bool>));
        Require(radius(new Vector3(0.4f, 5f, 0.6f)) == 3f && radius(new Vector3(2f, 9f, 2.5f)) == 4.5f &&
            radius(new Vector3(6f, 9f, 2f)) == 7f, "horizontal body radius plus two metres is clamped to 3–7 metres");
        Require(within(new Vector3(0f, -32f, 0f), 3f) && within(new Vector3(7f, 30f, 0f), 7f) &&
            !within(new Vector3(1f, 32f, 0f), 7f) && !within(new Vector3(5f, 0f, 5f), 7f),
            "both the 32 m sphere and horizontal reach must include the corpse, even in an open shaft");
        Require(drift(new Vector3(0f, 8f, 2f)) && !drift(new Vector3(1.5f, 0f, 1.5f)),
            "two metres of horizontal drift are inclusive, independently of height");

        Type movement = ai.GetNestedType("RitualMovement", BindingFlags.NonPublic)!;
        object moving = Activator.CreateInstance(movement, true)!, circling = Activator.CreateInstance(movement, true)!;
        MethodInfo stalled = movement.GetMethod("IsApproachStalled", Instance)!;
        bool Stalled(object state, float distance, float time) =>
            (bool)stalled.Invoke(state, new object[] { Vector3.right * distance, time })!;
        object sampled = Activator.CreateInstance(movement, true)!;
        Require(!Stalled(sampled, 8f, 10f) && !Stalled(sampled, 7.4f, 10.25f) && !Stalled(sampled, 8f, 10.5f) &&
            Stalled(sampled, 8f, 13f), "movement between half-second samples cannot reset the stall deadline");
        object detour = Activator.CreateInstance(movement, true)!;
        Require(!Stalled(detour, 31f, 0f) && !Stalled(detour, 34f, 1f) && !Stalled(detour, 30f, 2f) &&
            !within(Vector3.right * 34f, 3f) && within(Vector3.right * 3f, 3f),
            "a short detour past the detection radius is allowed during approach, and casting requires returning to reach");
        Require(!Stalled(circling, 8f, 50f) && !Stalled(circling, 10f, 52.5f) && !Stalled(circling, 8f, 52.99f) &&
            Stalled(circling, 8f, 53f), "circling and returning to the previous closest point cannot restart the deadline");
        Require(!Stalled(moving, 8f, 50f) && !Stalled(moving, 7.75f, 51f) && !Stalled(moving, 7.5f, 52f) &&
            !Stalled(moving, 7.4f, 54f) && Stalled(moving, 7.4f, 55f), "cumulative half-metre progress grants this caster another three seconds");
    }

    private static void CheckCasterCancellation(Assembly plugin, Type ai)
    {
        Type manager = plugin.GetType("CreatureManager.CreatureNecromancer", true)!;
        var casters = (System.Collections.IDictionary)manager.GetField("Casters", Static)!.GetValue(null)!;
        Type casterType = manager.GetNestedType("Caster", BindingFlags.NonPublic)!;
        FieldInfo active = casterType.GetField("Active", Instance)!;
        object corpse = Activator.CreateInstance(active.FieldType, true)!;
        var first = (FixtureMonster)FormatterServices.GetUninitializedObject(typeof(FixtureMonster));
        var second = (FixtureMonster)FormatterServices.GetUninitializedObject(typeof(FixtureMonster));
        object a = FormatterServices.GetUninitializedObject(casterType), b = FormatterServices.GetUninitializedObject(casterType);
        active.SetValue(a, corpse);
        active.SetValue(b, corpse);
        casters.Add(first, a);
        casters.Add(second, b);
        try
        {
            MethodInfo cancel = manager.GetMethod("Cancel", Static)!;
            Require(PatchProcessor.GetOriginalInstructions(ai.GetMethod("Cancel", Static)!).Any(i => i.Calls(cancel)),
                "the AI abort releases its caster's selected corpse");
            // Execute the real queue release with only the Unity/ZDO presentation call stubbed.
            using var copy = new DynamicMethodDefinition(cancel);
            typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
            copy.OwnerType = typeof(NecromancerContracts);
            var channel = copy.Definition.Body.Instructions.Single(i => i.Operand is Mono.Cecil.MethodReference m &&
                m.DeclaringType.FullName == manager.FullName && m.Name == "SetChanneling");
            channel.Operand = copy.Module.ImportReference(typeof(NecromancerContracts).GetMethod(nameof(SkipPresentation), Static)!);
            copy.Generate().Invoke(null, new object[] { first });
            Require(active.GetValue(a) == null && ReferenceEquals(active.GetValue(b), corpse),
                "one caster abandons the corpse while the other keeps its ritual at that same site");
        }
        finally { casters.Remove(first); casters.Remove(second); }
    }

    private static void SkipPresentation(MonsterAI caster, bool active) { }

    private sealed class FixtureMonster : MonsterAI
    {
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        public override bool Equals(object? other) => ReferenceEquals(this, other);
    }

    internal static MethodInfo CopyNavigation(MethodInfo original)
    {
        // Run the actual navigation, interior and zone arithmetic, without initializing
        // Character's animation hashes or ZoneSystem scene fields in a headless Mono test.
        using var copy = new DynamicMethodDefinition(original);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
        copy.OwnerType = typeof(NecromancerContracts);
        foreach (var ins in copy.Definition.Body.Instructions)
        {
            if (ins.Operand is not Mono.Cecil.MethodReference call) continue;
            if ((call.DeclaringType.FullName == "CreatureManager.CreatureNecromancerAI" && call.Name == "SharesNavigationSpace") ||
                (call.DeclaringType.FullName == "Character" && call.Name == "InInterior") ||
                (call.DeclaringType.FullName == "ZoneSystem" && call.Name == "GetZone") ||
                (call.DeclaringType.FullName == "Utils" && call.Name == "FloorToInt"))
                ins.Operand = copy.Module.ImportReference(CopyNavigation((MethodInfo)call.ResolveReflection()));
        }
        return copy.Generate();
    }
    private static void CheckRevivalHistory(Assembly plugin)
    {
        Type type = plugin.GetType("CreatureManager.CreatureNecromancer", true)!;
        MethodInfo append = type.GetMethod("AppendCorpse", Static)!, can = type.GetMethod("CanRaise", Static)!;
        bool Eligible(byte[]? data, ZDOID corpse, int max = 5) =>
            (bool)can.Invoke(null, new object?[] { data, corpse, max })!;
        byte[] Record(byte[]? data, ZDOID corpse) => (byte[])append.Invoke(null, new object?[] { data, corpse })!;
        ZDOID first = new(10011L, 1u);
        Require(Eligible(null, first), "a new caster is eligible for the first corpse");
        byte[] firstCaster = Record(null, first);
        Require(!Eligible(firstCaster, first) && Eligible(null, first), "each caster has its own one-use claim");
        byte[] secondCaster = Record(null, first);
        for (uint i = 2; i <= 5; ++i)
        {
            ZDOID other = new(10011L, i);
            Require(Eligible(firstCaster, other), "remaining lifetime allowance");
            firstCaster = Record(firstCaster, other);
        }
        ZDOID sixth = new(10011L, 6);
        Require(!Eligible(firstCaster, sixth) && Eligible(secondCaster, sixth), "the five successful raises apply per caster");
        Require(!Eligible(new byte[1], sixth), "a truncated saved ledger cannot restore another five raises");
        Require(!Eligible((byte[])firstCaster.Clone(), first, 10) && Eligible(firstCaster, sixth, 10),
            "saved corpse claims survive reload and a changed cap");
        var finish = PatchProcessor.GetOriginalInstructions(type.GetMethod("Finish", Static)!);
        MethodInfo raise = plugin.GetType("CreatureManager.CreatureNecromancerSpawn", true)!.GetMethod("TryRaise", Static)!;
        int spawn = finish.FindIndex(i => i.Calls(raise));
        int commit = finish.FindIndex(i => i.Calls(AccessTools.DeclaredMethod(typeof(ZDO), "Set", new[] { typeof(int), typeof(byte[]) })));
        Require(spawn >= 0 && commit > spawn && finish.Skip(spawn + 1).Take(commit - spawn - 1).Any(i =>
                (i.opcode == OpCodes.Brfalse || i.opcode == OpCodes.Brfalse_S) && i.operand is Label end &&
                finish.Skip(commit + 1).Any(next => next.labels.Contains(end))),
            "the real completion path stores the new ledger only after a successful spawn");
    }

    private static void CheckTranspiler(Assembly plugin, Type ai)
    {
        MethodInfo target = AccessTools.DeclaredMethod(typeof(MonsterAI), nameof(MonsterAI.UpdateAI), new[] { typeof(float) });
        MethodInfo patch = ai.GetMethod("Transpiler", Static)!, tick = ai.GetMethod("TryTick", Static)!;
        MethodInfo consume = AccessTools.DeclaredMethod(typeof(MonsterAI), "UpdateConsumeItem");
        MethodInfo attack = AccessTools.DeclaredMethod(typeof(MonsterAI), "SelectBestAttack");
        FieldInfo circle = AccessTools.DeclaredField(typeof(MonsterAI), nameof(MonsterAI.m_circleTargetInterval));
        var generator = new DynamicMethod("NecromancerAIContract", typeof(void), Type.EmptyTypes).GetILGenerator();
        List<CodeInstruction> Input() => PatchProcessor.GetOriginalInstructions(target, generator);
        List<CodeInstruction> Apply(List<CodeInstruction> input) => ((IEnumerable<CodeInstruction>)patch.Invoke(null,
            new object[] { input, generator })!).ToList();
        bool Available() => (bool)ai.GetProperty("IsAvailable", Static)!.GetValue(null)!;
        var original = Input();
        int consumed = original.FindIndex(c => c.Calls(consume));
        Require(consumed > 0 && original[consumed + 1].operand is Label, "stock consume returned false branch");
        Label resume = (Label)original[consumed + 1].operand;
        int hook = original.FindIndex(c => c.labels.Contains(resume));
        Label[] incoming = original[hook].labels.ToArray();
        Require(hook > consumed && original[hook + 1].LoadsField(circle) &&
                original.Take(consumed).Any(c => c.operand is Label l && incoming.Contains(l)),
            "both the failed-consume and combat paths enter the original circle/combat block");

        var output = Apply(original);
        int injected = output.FindIndex(c => c.Calls(tick));
        Require(Available() && output.Count(c => c.Calls(tick)) == 1, "exactly one enabled ritual AI boundary");
        Require(output[hook].labels.SequenceEqual(incoming) && output[hook].opcode == OpCodes.Ldarg_0 &&
                output.FindIndex(c => c.Calls(consume)) < injected && output.FindIndex(c => c.Calls(attack)) > injected,
            "all original combat entries call the ritual before native attack selection");
        Require(output[injected + 1].opcode == OpCodes.Brfalse && output[injected + 1].operand is Label
            && output[injected + 2].opcode == OpCodes.Ldc_I4_1 && output[injected + 3].opcode == OpCodes.Ret,
            "a handled ritual returns true without performing the normal attack");
        Label vanilla = (Label)output[injected + 1].operand;
        int fallback = output.FindIndex(c => c.labels.Contains(vanilla));
        Require(fallback == injected + 4 && output[fallback].opcode == OpCodes.Ldarg_0 && output[fallback + 1].LoadsField(circle),
            "unhandled AI returns to the unmodified start of the combat block");
        Require(output.Take(hook).Concat(output.Skip(fallback)).SequenceEqual(original),
            "every vanilla instruction before and after the hook is retained in order");

        var logger = plugin.GetType("CreatureManager.CreatureManagerPlugin", true)!.GetProperty("Log", Static)!;
        object? prior = logger.GetValue(null);
        using var expected = BepInEx.Logging.Logger.CreateLogSource("Expected necromancer AI mismatch");
        int warnings = 0;
        expected.LogEvent += (_, e) => { if (e.Level == BepInEx.Logging.LogLevel.Warning) ++warnings; };
        try
        {
            logger.SetValue(null, expected);
            var broken = Input();
            broken[consumed] = new CodeInstruction(OpCodes.Nop);
            var result = Apply(broken);
            Require(!Available() && result.SequenceEqual(broken) && !result.Any(c => c.Calls(tick)) && warnings > 0,
                "missing original consume site leaves vanilla intact and disables rituals");
        }
        finally
        {
            logger.SetValue(null, prior);
            Apply(Input());
        }
    }

    private static void CheckSnapshot(Assembly plugin)
    {
        Type mods = plugin.GetType("CreatureManager.CreatureModifierManager", true)!;
        Type mask = mods.GetNestedType("ModifierMask", BindingFlags.NonPublic)!;
        long necro = Convert.ToInt64(Enum.Parse(mask, "Necromancer"));
        Require(necro > uint.MaxValue && (necro & (necro - 1)) == 0 &&
                Enum.GetValues(mask).Cast<object>().Count(v => Convert.ToInt64(v) == necro) == 1, "distinct high modifier bit");
        float Resolve(float? value) => (float)mods.GetMethod("ResolveNecromancerChannel", Static)!.Invoke(null, new object?[] { value })!;
        Require(Resolve(null) == 3f && Resolve(2.25f) == 2.25f && Resolve(float.NaN) == 3f &&
                Resolve(float.PositiveInfinity) == 3f && Resolve(0f) == 3f, "positive finite channel duration; default 3 seconds");
        Require((int)mods.GetField("NecromancerDefaultMaxRaises", Static)!.GetRawConstantValue()! == 5, "default five successful raises");
        var zdo = (ZDO)FormatterServices.GetUninitializedObject(typeof(ZDO));
        zdo.m_uid = new ZDOID(987654321L, 7901u);
        int applied = "CreatureManager_ModifiersApplied".GetStableHashCode();
        int maskKey = "CreatureManager_ModifierMask64".GetStableHashCode();
        int duration = "CreatureManager_NecromancerChannelSeconds".GetStableHashCode();
        int cap = "CreatureManager_NecromancerMaxRaises".GetStableHashCode();
        bool Has() => (bool)mods.GetMethod("HasNecromancer", Static)!.Invoke(null, new object[] { zdo })!;
        ZDOExtraData.Set(zdo.m_uid, maskKey, 1L);
        Require(!Has(), "legacy low-bit creature has no necromancer");
        ZDOExtraData.Set(zdo.m_uid, maskKey, 1L | necro);
        Require(Has(), "64-bit stored modifier survives alongside old flags");
        ZDOExtraData.Set(zdo.m_uid, duration, 4.75f);
        ZDOExtraData.Set(zdo.m_uid, cap, 7);
        ZDOExtraData.Set(zdo.m_uid, applied, 1);
        object?[] lookup = { "necromancer", null };
        Require((bool)mods.GetMethod("TryGetModifierSpec", Static)!.Invoke(null, lookup)!, "registered Necromancer HUD spec");
        MethodInfo visible = mods.GetMethod("IsModifierVisible", Static)!;
        bool IconVisible() => (bool)visible.Invoke(null, new[] { Enum.ToObject(mask, necro), zdo, lookup[1] })!;
        int historyKey = "CreatureManager_NecromancerRaisedCorpses".GetStableHashCode();
        var ledger = new ZPackage();
        Require(IconVisible(), "a new caster shows its icon");
        for (uint i = 1; i < 7; i++) ledger.Write(new ZDOID(10011L, i));
        ZDOExtraData.Set(zdo.m_uid, historyKey, ledger.GetArray());
        Require(IconVisible(), "a caster with one use left shows its icon");
        ledger.Write(new ZDOID(10011L, 7u));
        ZDOExtraData.Set(zdo.m_uid, historyKey, ledger.GetArray());
        Require(!IconVisible() && Has(), "the last successful raise hides only the icon and retains caster identity");
        string data = (string)mods.GetMethod("SerializeModifierState", Static)!.Invoke(null, new object[] { zdo.m_uid })!;
        object?[] decoded = { data, null, null };
        Require((bool)mods.GetMethod("TryDeserializeModifierState", Static)!.Invoke(null, decoded)!, "v2 snapshot is valid");
        object snap = decoded[1]!;
        T Value<T>(string section, int key) =>
            ((List<KeyValuePair<int, T>>)snap.GetType().GetProperty(section, Instance)!.GetValue(snap)!).Single(pair => pair.Key == key).Value;
        Require(Value<long>("Longs", maskKey) == (1L | necro) && Value<int>("Ints", cap) == 7 &&
                Value<float>("Floats", duration) == 4.75f, "snapshot retains the high-bit mask, duration and successful-raise cap");
    }

    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Necromancer contract failed: " + label);
    }
}
