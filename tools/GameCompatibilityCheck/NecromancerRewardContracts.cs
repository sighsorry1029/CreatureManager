using System;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using MonoMod.Utils;
using UnityEngine;

internal static class NecromancerRewardContracts
{
    private const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

    internal static void Run(Assembly plugin)
    {
        Type spawn = plugin.GetType("CreatureManager.CreatureNecromancerSpawn", true)!;
        Type source = plugin.GetType("CreatureManager.CreatureSpawnSourceKind", true)!;
        MethodInfo isRaised = spawn.GetMethod("IsRaised", Static, null, new[] { typeof(ZDO) }, null)!;
        var zdo = (ZDO)FormatterServices.GetUninitializedObject(typeof(ZDO));
        zdo.m_uid = new ZDOID(987654321L, 7902u);
        foreach (object kind in Enum.GetValues(source))
        {
            ZDOExtraData.Set(zdo.m_uid, "CreatureManager_SpawnSource".GetStableHashCode(), Convert.ToInt32(kind));
            Require((bool)isRaised.Invoke(null, new object[] { zdo })! == (kind.ToString() == "Raised"),
                "only revived creatures have the persistent no-reward marker: " + kind);
        }
        Require(Enum.IsDefined(source, "Raised"), "raised source exists");

        MethodInfo originalDirect = AccessTools.DeclaredMethod(typeof(CharacterDrop), "OnDeath");
        MethodInfo originalRagdoll = AccessTools.DeclaredMethod(typeof(Ragdoll), "SaveLootList");
        MethodInfo generate = AccessTools.DeclaredMethod(typeof(CharacterDrop), nameof(CharacterDrop.GenerateDropList));
        MethodInfo save = AccessTools.DeclaredMethod(typeof(Ragdoll), nameof(Ragdoll.Setup));
        Require(PatchProcessor.GetOriginalInstructions(originalDirect).Any(i => i.Calls(generate)) &&
                PatchProcessor.GetOriginalInstructions(originalRagdoll).Any(i => i.Calls(generate)) &&
                PatchProcessor.GetOriginalInstructions(save).Any(i => i.Calls(originalRagdoll)),
            "both stock death paths generate loot and the ragdoll path is reached through Setup");

        MethodInfo eligible = spawn.GetMethod("CanDrop", Static, null, new[] { typeof(CharacterDrop) }, null)!;
        CheckCanDrop(eligible, source, zdo);
        CheckRepeatRaise(spawn, source, zdo);
        CheckDeathwardState(plugin, zdo);
        foreach (var target in new[] { originalDirect, originalRagdoll })
        {
            var candidates = plugin.GetTypes().Where(t => t.GetCustomAttributes(typeof(HarmonyPatch), false)
                    .Cast<HarmonyPatch>().Any(a => a.info.declaringType == target.DeclaringType && a.info.methodName == target.Name))
                .Select(t => t.GetMethod("Prefix", Static)).Where(m => m != null && m.ReturnType == typeof(bool)).ToArray();
            Require(candidates.Any(m => PatchProcessor.GetOriginalInstructions(m!).Any(i => i.Calls(eligible))),
                "a skipping prefix governs the real " + target.DeclaringType!.Name + "." + target.Name + " reward boundary");
        }
        System.Console.WriteLine("Necromancer contracts passed: repeat raise eligibility on owner and server, direct/ragdoll loot guards, persistent source and retained Deathward uses/cooldown.");
    }

    private static ZNetView? View;
    private static bool Alive(UnityEngine.Object? instance) => !ReferenceEquals(instance, null);
    private static bool GetView(Component drop, out ZNetView view)
    {
        view = View!;
        return !ReferenceEquals(view, null);
    }

    private static bool RuntimeMinion;
    private static bool IsMinion(Character _) => RuntimeMinion;
    private static bool Ordinary(Character _) => false;
    private static Func<ZDO, Character, bool> ValidateVictim = null!;
    private static bool Validate(ZDO zdo, Character character) => ValidateVictim(zdo, character);

    private static MethodInfo CopyGate(MethodInfo gate)
    {
        // Substitute scene lookups for an ordinary wild AI. Use real ZNetView and ZDO data
        // and route the owner's check through the same compiled policy as the server.
        using var copy = new DynamicMethodDefinition(gate);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
        copy.OwnerType = typeof(NecromancerRewardContracts);
        foreach (var ins in copy.Definition.Body.Instructions)
        {
            if (ins.Operand is not Mono.Cecil.MethodReference m) continue;
            string? replacement = (m.DeclaringType.FullName, m.Name) switch
            {
                ("UnityEngine.Object", "op_Implicit") => nameof(Alive),
                ("UnityEngine.Component", "TryGetComponent") => nameof(GetView),
                ("Character", "IsPlayer" or "IsTamed" or "IsBoss") => nameof(Ordinary),
                ("CreatureManager.CreatureKarmaManager", "IsEnforcer") => nameof(Ordinary),
                ("CreatureManager.CreatureKarmaManager", "IsRuntimeSummonedCreature") => nameof(IsMinion),
                ("CreatureManager.CreatureNecromancerSpawn", "IsEligiblePrefab") => nameof(Alive),
                ("CreatureManager.CreatureNecromancerSpawn", "IsEligibleVictim") => nameof(Validate),
                _ => null
            };
            if (replacement == null) continue;
            ins.OpCode = Mono.Cecil.Cil.OpCodes.Call;
            ins.Operand = copy.Module.ImportReference(typeof(NecromancerRewardContracts).GetMethod(replacement, Static)!);
        }
        return copy.Generate();
    }

    private static void CheckRepeatRaise(Type spawn, Type source, ZDO zdo)
    {
        MethodInfo Gate(params Type[] args) => CopyGate(spawn.GetMethod("IsEligibleVictim", Static, null, args, null)!);
        ValidateVictim = (Func<ZDO, Character, bool>)Gate(typeof(ZDO), typeof(Character)).CreateDelegate(typeof(Func<ZDO, Character, bool>));
        var capture = (Func<Character, bool>)Gate(typeof(Character)).CreateDelegate(typeof(Func<Character, bool>));
        var ally = (Character)FormatterServices.GetUninitializedObject(typeof(Character));
        ally.m_faction = Character.Faction.Undead;
        View = (ZNetView)FormatterServices.GetUninitializedObject(typeof(ZNetView));
        AccessTools.Field(typeof(ZNetView), "m_zdo").SetValue(View, zdo);
        void Origin(string kind) => ZDOExtraData.Set(zdo.m_uid, "CreatureManager_SpawnSource".GetStableHashCode(),
            Convert.ToInt32(Enum.Parse(source, kind)));
        Origin("PlayerSummon");
        Require(!capture(ally) && !ValidateVictim(zdo, ally), "player summons remain ineligible");
        Origin("TamedRestore");
        Require(!capture(ally) && !ValidateVictim(zdo, ally), "restored tames remain ineligible");
        Origin("Raised");
        Require(capture(ally) && ValidateVictim(zdo, ally), "a raised ally's next death qualifies on owner and server");
        RuntimeMinion = true;
        Require(!capture(ally), "a minion awaiting its synced flag remains excluded");
        RuntimeMinion = false;
        foreach (int key in new[] { ZDOVars.s_tamed, "CreatureManager_KarmaEnforcer".GetStableHashCode(),
                     "CreatureManager_KarmaEnforcerSummoned".GetStableHashCode() })
        {
            ZDOExtraData.Set(zdo.m_uid, key, 1);
            Require(!capture(ally) && !ValidateVictim(zdo, ally), "raised origin never overrides an exclusion: " + key);
            ZDOExtraData.Set(zdo.m_uid, key, 0);
        }
        View = null;
    }

    private static void CheckCanDrop(MethodInfo gate, Type source, ZDO zdo)
    {
        MethodInfo compiled = CopyGate(gate);
        bool Can(CharacterDrop? drop) => (bool)compiled.Invoke(null, new object?[] { drop })!;
        var emitter = (CharacterDrop)FormatterServices.GetUninitializedObject(typeof(CharacterDrop));
        View = null;
        Require(Can(null) && Can(emitter), "null or unsynchronized emitter keeps vanilla behavior");
        View = (ZNetView)FormatterServices.GetUninitializedObject(typeof(ZNetView));
        Require(Can(emitter), "invalid/uninitialized view keeps vanilla behavior");
        AccessTools.Field(typeof(ZNetView), "m_zdo").SetValue(View, zdo);
        foreach (object kind in Enum.GetValues(source))
        {
            ZDOExtraData.Set(zdo.m_uid, "CreatureManager_SpawnSource".GetStableHashCode(), Convert.ToInt32(kind));
            Require(Can(emitter) == (kind.ToString() != "Raised"), "actual drop policy for " + kind);
        }
        View = null;
    }

    private static void CheckDeathwardState(Assembly plugin, ZDO zdo)
    {
        int applied = "CreatureManager_ModifiersApplied".GetStableHashCode();
        int uses = "CreatureManager_DeathwardActivationCount".GetStableHashCode();
        int ready = "CreatureManager_DeathwardNextReadyTime".GetStableHashCode();
        var mods = plugin.GetType("CreatureManager.CreatureModifierManager", true)!;
        var capture = mods.GetMethod("TryCaptureDeathModifiers", Static)!;
        object?[] snapshotArgs = { zdo, null };
        Require((bool)capture.Invoke(null, snapshotArgs)! && (string)snapshotArgs[1]! == string.Empty,
            "original unmodified corpse is captured without rolling new modifiers");
        ZDOExtraData.Set(zdo.m_uid, applied, 1);
        ZDOExtraData.Set(zdo.m_uid, uses, 2);
        ZDOExtraData.Set(zdo.m_uid, ready, 231.5f);
        Require((bool)capture.Invoke(null, snapshotArgs)!, "modified corpse captures successfully");
        object?[] args = { snapshotArgs[1], null, null };
        Require((bool)mods.GetMethod("TryDeserializeModifierState", Static)!.Invoke(null, args)!, "revival modifier capture decodes");
        var snapshot = args[1]!;
        const BindingFlags props = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var ints = (List<KeyValuePair<int, int>>)
            snapshot.GetType().GetProperty("Ints", props)!.GetValue(snapshot)!;
        var floats = (List<KeyValuePair<int, float>>)
            snapshot.GetType().GetProperty("Floats", props)!.GetValue(snapshot)!;
        Require(ints.Any(p => p.Key == uses && p.Value == 2) && floats.Any(p => p.Key == ready && p.Value == 231.5f),
            "death receipt retains spent Deathward activations and next allowed trigger");
    }
    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Necromancer reward contract failed: " + label);
    }
}
