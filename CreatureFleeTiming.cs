using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace CreatureManager;

// Vanilla compares two constants even on prefabs whose serialized values differ.
// Only a hurtFlee override (including an inherited one) opts into reading the fields.
[HarmonyPatch]
internal static class CreatureFleeTiming
{
    private const float VanillaAttack = 30f;
    private const float VanillaHurt = 20f;
    private static readonly object Marker = new();
    private static ConditionalWeakTable<MonsterAI, object>? configured;
    private static bool warned;
    internal static bool Available { get; private set; }

    internal static void Configure(MonsterAI ai, float sinceAttacking, float sinceHurt)
    {
        // Old templates suggested 0, 0. Preserve their live behavior while allowing
        // either threshold to be set to zero independently. YAML rejects non-finite values.
        Set(ai, sinceAttacking >= 0 && sinceHurt >= 0 && (sinceAttacking > 0 || sinceHurt > 0));
    }

    private static void Set(MonsterAI ai, bool enabled)
    {
        if (!enabled) { Clear(ai); return; }
        (configured ??= new()).GetValue(ai, static _ => Marker);
    }

    private static bool UsesFields(MonsterAI ai) => configured != null && configured.TryGetValue(ai, out _);
    internal static void Clear(MonsterAI ai) => configured?.Remove(ai);
    internal static void Reset() => configured = null;
    internal static void Copy(MonsterAI source, MonsterAI target) => Set(target, UsesFields(source));

    // Awake captures the setting once, just like the seven fields cloned by Unity.
    // Changing a template later must not opt an existing actor in or out.
    internal static void Bind(MonsterAI instance, MonsterAI prefab) => Copy(prefab, instance);

    internal static void BindSpawn(MonsterAI instance)
    {
        if (configured == null || !ZNetScene.instance) return;
        var view = instance.GetComponent<ZNetView>();
        var zdo = view ? view.GetZDO() : null;
        var prefab = zdo != null
            ? ZNetScene.instance.GetPrefab(zdo.GetPrefab())
            : ZNetScene.instance.GetPrefab(Utils.GetPrefabName(instance.gameObject));
        if (prefab && prefab.TryGetComponent(out MonsterAI template)) Bind(instance, template);
    }

    internal static float AttackSeconds(MonsterAI ai) =>
        ai.m_fleeUnreachableSinceAttacking != VanillaAttack && UsesFields(ai)
            ? ai.m_fleeUnreachableSinceAttacking : VanillaAttack;

    internal static float HurtSeconds(MonsterAI ai) =>
        ai.m_fleeUnreachableSinceHurt != VanillaHurt && UsesFields(ai)
            ? ai.m_fleeUnreachableSinceHurt : VanillaHurt;

    private static IEnumerable<MethodBase> TargetMethods()
    {
        var update = CreatureHarmonyTargetResolver.FindDeclared(typeof(MonsterAI), nameof(MonsterAI.UpdateAI),
            "Unreachable target flee timing", new[] { typeof(float) });
        if (update != null && !update.IsStatic && update.ReturnType == typeof(bool)) yield return update;
    }

    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var codes = instructions.ToList();
        Available = false;
        var flag = AccessTools.DeclaredField(typeof(MonsterAI), nameof(MonsterAI.m_fleeIfHurtWhenTargetCantBeReached));
        var target = AccessTools.DeclaredField(typeof(MonsterAI), "m_targetCreature");
        var attack = AccessTools.DeclaredField(typeof(MonsterAI), "m_timeSinceAttacking");
        var hurt = AccessTools.DeclaredField(typeof(BaseAI), "m_timeSinceHurt");
        var flee = AccessTools.DeclaredMethod(typeof(BaseAI), "Flee", new[] { typeof(float), typeof(Vector3) });
        var attackSeconds = AccessTools.DeclaredMethod(typeof(CreatureFleeTiming), nameof(AttackSeconds));
        var hurtSeconds = AccessTools.DeclaredMethod(typeof(CreatureFleeTiming), nameof(HurtSeconds));

        // All four tests must branch to the same exit. Check the entire pair before
        // changing either operand. Leave low health, target expiry and water AI alone.
        int i = flag == null ? -1 : codes.FindIndex(c => c.LoadsField(flag));
        // Harmony can assign different labels to branches landing on the same instruction.
        int end = i >= 0 && i + 1 < codes.Count && codes[i + 1].operand is Label exit
            ? codes.FindIndex(c => c.labels.Contains(exit)) : -1;
        bool Branch(int at, OpCode shortOp, OpCode longOp) =>
            (codes[at].opcode == shortOp || codes[at].opcode == longOp) &&
            codes[at].operand is Label label && codes[end].labels.Contains(label);
        bool Threshold(int at, FieldInfo field, float seconds) =>
            codes[at - 2].opcode == OpCodes.Ldarg_0 && codes[at - 1].LoadsField(field) &&
            codes[at].opcode == OpCodes.Ldc_R4 && Equals(codes[at].operand, seconds) &&
            codes[at].labels.Count == 0 && codes[at].blocks.Count == 0;
        if (i <= 0 || end <= i + 22 || codes[end - 1].opcode != OpCodes.Ret ||
            codes.FindLastIndex(c => c.LoadsField(flag)) != i ||
            attack?.FieldType != typeof(float) || hurt?.FieldType != typeof(float) ||
            target?.FieldType != typeof(Character) || flee?.ReturnType != typeof(bool) ||
            attackSeconds == null || hurtSeconds == null ||
            codes[i - 1].opcode != OpCodes.Ldarg_0 ||
            !Branch(i + 1, OpCodes.Brfalse_S, OpCodes.Brfalse) ||
            codes[i + 2].opcode != OpCodes.Ldarg_0 || !codes[i + 3].LoadsField(target) ||
            codes[i + 4].opcode != OpCodes.Ldnull || codes[i + 5].operand is not MethodInfo { Name: "op_Inequality" } ||
            !Branch(i + 6, OpCodes.Brfalse_S, OpCodes.Brfalse) ||
            !Threshold(i + 9, attack, VanillaAttack) || !Branch(i + 10, OpCodes.Ble_Un_S, OpCodes.Ble_Un) ||
            !Threshold(i + 13, hurt, VanillaHurt) || !Branch(i + 14, OpCodes.Bge_Un_S, OpCodes.Bge_Un) ||
            !codes[i + 18].LoadsField(target) || !codes[i + 21].Calls(flee))
        {
            if (!warned) CreatureManagerPlugin.Log?.LogWarning(
                "Could not verify the unreachable-target flee branch in MonsterAI.UpdateAI. Keeping existing flee timing.");
            warned = true;
            return codes;
        }

        void Replace(int at, MethodInfo getter)
        {
            codes[at] = new CodeInstruction(OpCodes.Ldarg_0);
            codes.Insert(at + 1, new CodeInstruction(OpCodes.Call, getter));
        }
        Replace(i + 13, hurtSeconds);
        Replace(i + 9, attackSeconds);
        Available = true;
        return codes;
    }
}
