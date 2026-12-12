using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Mask = CreatureManager.CreatureModifierManager.ModifierMask;

namespace CreatureManager;

internal static partial class CreaturePovCompatibility
{
    private static Harmony? _rewardHarmony, _essenceHarmony;
    private static bool _rewardCountEnabled;
    private static Func<bool>? _essenceEnabled;
    private static (Mask Mask, object Element)[] _essences = Array.Empty<(Mask, object)>();

    private static MethodInfo KillLoot(Assembly assembly) =>
        StaticMethod(assembly.GetType("PassiveTree.Loot.LootDrops+OnDeath", true)!, "Postfix", typeof(void), typeof(CharacterDrop));

    private static MethodInfo RewardGate(Assembly assembly)
    {
        MethodInfo working = StaticMethod(assembly.GetType("PassiveTree.CreatureRarity", true)!, "get_Working", typeof(bool));
        RequireMember(working, StaticMethod(assembly.GetType("PassiveTree.EnemyDifficulty", true)!, "get_SystemOn", typeof(bool)));
        RequireMember(working, AccessTools.DeclaredField(assembly.GetType("PassiveTree.RarityRoll", true)!, "Enabled"), OpCodes.Ldsfld);
        return working;
    }

    private static MethodInfo ActivePovMods(Assembly assembly)
    {
        Type mods = assembly.GetType("PassiveTree.RarityMods", true)!;
        return StaticMethod(mods, "On", ModifierType(mods), typeof(Character));
    }

    private static void InstallModifierRewards(Assembly assembly)
    {
        Type roll = assembly.GetType("PassiveTree.RarityRoll", true)!;
        MethodInfo count = StaticMethod(roll, "ModCount", typeof(int), typeof(Character));
        RequireMember(count, ActivePovMods(assembly));
        MethodInfo capped = StaticMethod(roll, "ModRewardShare", typeof(float), typeof(Character), typeof(int));
        RequireMember(KillLoot(assembly), capped);
        Type xp = assembly.GetType("PassiveTree.XpSources", true)!;
        MethodInfo kill = StaticMethod(xp, "KillXp", typeof(float), typeof(Character));
        MethodInfo? star = AccessTools.DeclaredMethod(xp, "StarXpFactor", new[] { typeof(Character) });
        // Earlier PoV versions called the uncapped overload directly from KillXp.
        MethodInfo xpShare = star == null ? StaticMethod(roll, "ModRewardShare", typeof(float), typeof(Character)) : capped;
        if (star != null) RequireMember(kill, star);
        RequireMember(star ?? kill, xpShare);

        _rewardHarmony = new Harmony("sighsorry.CreatureManager.PoV.ModifierRewards");
        var patch = new HarmonyMethod(typeof(CreaturePovCompatibility), nameof(RewardCountTranspiler));
        _rewardHarmony.Patch(capped, transpiler: patch);
        if (xpShare != capped) _rewardHarmony.Patch(xpShare, transpiler: patch);
        _rewardCountEnabled = true;
    }

    // Change only the input count. PoV retains its conditional, per-modifier rate,
    // cap, difficulty scaling, kill credit and payment paths. ModCount itself is untouched.
    private static IEnumerable<CodeInstruction> RewardCountTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        Type roll = original.DeclaringType!;
        var codes = instructions.ToList();
        MethodInfo count = StaticMethod(roll, "ModCount", typeof(int), typeof(Character));
        FieldInfo rate = AccessTools.DeclaredField(roll, "ModReward");
        MethodInfo min = AccessTools.DeclaredMethod(typeof(UnityEngine.Mathf), "Min", new[] { typeof(int), typeof(int) });
        int at = codes.FindIndex(c => c.Calls(count));
        if (at < 5 || at != codes.FindLastIndex(c => c.Calls(count)) || !codes[at - 1].IsLdarg(0))
            throw new NotSupportedException("PoV modifier count input changed");
        if (!codes[0].Calls(RewardGate(roll.Assembly)) ||
            (codes[1].opcode != OpCodes.Brtrue_S && codes[1].opcode != OpCodes.Brtrue) ||
            !codes[2].LoadsConstant(0f) || codes[3].opcode != OpCodes.Ret ||
            rate?.FieldType != typeof(BepInEx.Configuration.ConfigEntry<float>) ||
            !codes.Take(at).Any(c => c.opcode == OpCodes.Ldsfld && Equals(c.operand, rate)) ||
            (original.GetParameters().Length == 2 && !codes.Skip(at + 1).Any(c => c.Calls(min))))
            throw new NotSupportedException("PoV modifier reward calculation changed");
        codes.InsertRange(at + 1, new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(CreaturePovCompatibility), nameof(HighestRewardCount)))
        });
        return codes;
    }

    private static int HighestRewardCount(int pov, Character character)
    {
        if (!_rewardCountEnabled) return pov;
        try
        {
            CreatureModifierManager.GetRewardModifiers(character, out int cm);
            return Math.Max(pov, cm);
        }
        catch (Exception ex)
        {
            // Do not rebuild a Harmony wrapper while a kill is being processed.
            _rewardCountEnabled = false;
            CreatureManagerPlugin.Log.LogWarning($"PoV modifier rewards reverted to PoV counts: {ex.Message}");
            return pov;
        }
    }

    private static void InstallEssenceRewards(Type essences)
    {
        Type element = essences.GetNestedType("Element") ?? throw new MissingMemberException("PoV element type missing");
        FieldInfo family = AccessTools.DeclaredField(element, "Family");
        if (!element.IsClass || family == null || family.IsStatic || family.FieldType != typeof(string))
            throw new NotSupportedException("PoV essence family changed");
        MethodInfo of = StaticMethod(essences, "Of", element, typeof(Character));
        RequireMember(of, ActivePovMods(essences.Assembly));
        MethodInfo loot = KillLoot(essences.Assembly);
        RequireMember(loot, of);
        RequireMember(loot, family, OpCodes.Ldfld);
        MethodInfo lookup = StaticMethod(essences, "ByFamily", element, typeof(string));
        object Resolve(string name)
        {
            object? value = lookup.Invoke(null, new object[] { name });
            if (value == null || !Equals(family.GetValue(value), name))
                throw new NotSupportedException($"PoV {name} essence missing");
            return value;
        }
        _essences = new[]
        {
            (Mask.Fire, Resolve("fire")), (Mask.Frost, Resolve("frost")), (Mask.Lightning, Resolve("lightning")),
            (Mask.ToxicAura, Resolve("poison")), (Mask.Spirit, Resolve("spirit"))
        };
        _essenceEnabled = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), RewardGate(essences.Assembly));
        _essenceHarmony = new Harmony("sighsorry.CreatureManager.PoV.Essences");
        MethodInfo postfix = AccessTools.DeclaredMethod(typeof(CreaturePovCompatibility), nameof(EssencePostfix)).MakeGenericMethod(element);
        _essenceHarmony.Patch(of, postfix: new HarmonyMethod(postfix));
    }

    private static void EssencePostfix<T>(Character __0, ref T __result) where T : class
    {
        if (__result != null || _essenceEnabled == null) return;
        try
        {
            if (!_essenceEnabled()) return;
            Mask active = CreatureModifierManager.GetRewardModifiers(__0, out _);
            foreach (var entry in _essences)
            {
                if ((active & entry.Mask) == 0) continue;
                __result = (T)entry.Element;
                return;
            }
        }
        catch (Exception ex)
        {
            _essenceEnabled = null;
            CreatureManagerPlugin.Log.LogWarning($"PoV elemental rewards reverted to PoV elements: {ex.Message}");
        }
    }

    private static void RemoveModifierRewards()
    {
        _rewardCountEnabled = false;
        RemoveHarmony(ref _rewardHarmony);
    }

    private static void RemoveEssenceRewards()
    {
        _essenceEnabled = null;
        _essences = Array.Empty<(Mask, object)>();
        RemoveHarmony(ref _essenceHarmony);
    }
}
