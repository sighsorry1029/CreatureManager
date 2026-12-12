using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx.Configuration;
using HarmonyLib;
using Mono.Cecil;
using MonoMod.Utils;
using UnityEngine;

// Exercise the compiled hit hooks and original game mitigation without a Unity scene.
internal static class VampiricContracts
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static float health, paid;
    private static int heals;
    private static bool cinematic;

    internal static void Run(Assembly plugin)
    {
        Type manager = plugin.GetType("CreatureManager.CreatureModifierManager", true)!;
        FieldInfo active = manager.GetField("CurrentRpcDamageContext", All)!;
        MethodInfo Hook(string name) => manager.GetMethod(name, All)!;
        var beforeBlock = Hook("CaptureVampiricBeforeBlock");
        var beforeResistance = Hook("CaptureVampiricBeforeResistance");
        var afterResistance = Hook("CaptureVampiricAfterResistance");
        var claim = Copy(Hook("BeginDirectDamage"));
        var direct = Copy(Hook("CompleteApplyDamage"));
        var applyState = manager.GetNestedType("ApplyDamageState", All)!;
        var target = (Character)FormatterServices.GetUninitializedObject(typeof(Character));
        var attacker = (Character)FormatterServices.GetUninitializedObject(typeof(Character));
        var defaultPower = (float)manager.GetField("VampiricDefaultPower", All)!.GetRawConstantValue()!;
        Action<HitData, HitData.DamageModifiers> applyResistance = (hit, mods) => hit.ApplyResistance(mods, out _);
        object? previous = active.GetValue(null);
        void Hit(float expected, HitData.DamageModifier resist = HitData.DamageModifier.Normal,
            float blunt = 80f, float poison = 80f, float fire = 0f, float spirit = 0f, float blocked = 0f,
            float? power = null, bool ran = true, bool eligible = true, float hp = 100f)
        {
            var hit = new HitData();
            hit.m_damage.m_blunt = blunt;
            hit.m_damage.m_poison = poison;
            hit.m_damage.m_fire = fire;
            hit.m_damage.m_spirit = spirit;
            object ctx = Activator.CreateInstance(active.FieldType)!;
            void Set(string field, object value) => active.FieldType.GetField(field, All)!.SetValue(ctx, value);
            Set("Hit", hit);
            Set("Target", target);
            Set("VampiricAttacker", attacker);
            Set("VampiricPower", power ?? defaultPower);
            active.SetValue(null, ctx);
            beforeBlock.Invoke(null, new[] { hit });
            if (blocked > 0f) hit.BlockDamage(blocked);
            beforeResistance.Invoke(null, new[] { hit });
            applyResistance(hit, new HitData.DamageModifiers { m_poison = resist, m_fire = HitData.DamageModifier.Resistant });
            afterResistance.Invoke(null, new[] { hit });
            hit.ApplyArmor(100f);
            hit.m_damage.m_poison = hit.m_damage.m_fire = hit.m_damage.m_spirit = 0f;
            health = hp;
            paid = 0f;
            heals = 0;
            void Apply(HitData application, float loss)
            {
                var captured = claim.Invoke(null, new object[] { target, application });
                var state = Activator.CreateInstance(applyState, All, null, new[] { captured, (object)eligible, health }, null);
                if (ran && eligible && !cinematic) health = Math.Max(0f, health - loss);
                direct.Invoke(null, new[] { target, application, state, ran });
            }
            Apply(new HitData(), 0f); // Unrelated damage on the same target must not consume this hit.
            Apply(hit, hit.m_damage.m_blunt);
            Apply(hit, 0f); // A second ApplyDamage must not pay again.
            Require(Math.Abs(paid - expected) < 0.001f && heals == (expected > 0f ? 1 : 0),
                $"expected {expected}, got {paid} in {heals} heals ({resist}, block {blocked}, power {power ?? defaultPower})");
        }
        try
        {
            Hit(112f);
            Hit(64f, HitData.DamageModifier.Resistant);
            Hit(40f, HitData.DamageModifier.VeryResistant);
            Hit(16f, HitData.DamageModifier.Immune);
            Hit(16f, HitData.DamageModifier.Ignore);
            Hit(160f, HitData.DamageModifier.Weak);
            Hit(60f, HitData.DamageModifier.SlightlyResistant, blunt: 0f);
            Hit(100f, HitData.DamageModifier.SlightlyWeak, blunt: 0f);
            Hit(160f, HitData.DamageModifier.VeryWeak, blunt: 0f);
            Hit(60f, HitData.DamageModifier.Resistant, blunt: 0f, fire: 40f);
            Hit(140f, HitData.DamageModifier.Weak, blunt: 0f, fire: 40f);
            Hit(80f, blunt: 0f); // Pure poison on a fresh hit; status pool history is irrelevant.
            Hit(24f, blunt: 0f, power: 0.3f);
            Hit(88f, blocked: 80f); // 8 actual blunt + full 80 poison after partial block.
            Hit(0f, blocked: 160f);
            Hit(81f, hp: 1f);
            Hit(0f, blunt: 0f, poison: 0f, spirit: 80f);
            Hit(0f, ran: false);
            Hit(0f, eligible: false);
            cinematic = true;
            Hit(0f);
            cinematic = false;

            var rpc = AccessTools.DeclaredMethod(typeof(Character), "RPC_Damage");
            var patch = plugin.GetType("CreatureManager.CreatureManagerCharacterRpcDamagePatch", true)!;
            var codes = ((System.Collections.Generic.IEnumerable<CodeInstruction>)patch.GetMethod("Transpiler", All)!.Invoke(
                null, new object[] { PatchProcessor.GetOriginalInstructions(rpc) })!).ToList();
            int block = codes.FindIndex(c => c.LoadsField(AccessTools.Field(typeof(HitData), nameof(HitData.m_blockable))));
            int resistance = codes.FindIndex(c => c.Calls(AccessTools.DeclaredMethod(typeof(HitData), nameof(HitData.ApplyResistance))));
            Require(block > 2 && resistance > block && codes[block-2].Calls(beforeBlock) &&
                codes[resistance-1].Calls(beforeResistance) && codes[resistance+2].Calls(afterResistance),
                "captures bracket the original shield and resistance calculations");

            string? admPath = Environment.GetEnvironmentVariable("CREATUREMANAGER_ADM_DLL");
            if (!string.IsNullOrWhiteSpace(admPath))
            {
                Assembly adm = Assembly.LoadFrom(admPath);
                var sites = adm.GetType("AdditiveDamageModifier.CharacterDamageCallSitePatch", true)!;
                var admPlugin = adm.GetType("AdditiveDamageModifier.AdditiveDamageModifierPlugin", true)!;
                CheckAdmPatchOrder(rpc, patch.GetMethod("Transpiler", All)!, sites, admPlugin, beforeResistance, afterResistance);
                var context = adm.GetType("AdditiveDamageModifier.CharacterDamageContext", true)!;
                var profileType = adm.GetType("AdditiveDamageModifier.DamageModifierProfile", true)!;
                var profile = Enum.Parse(profileType, "NonPlayerCharacter");
                var prefix = adm.GetType("AdditiveDamageModifier.HitDataApplyResistancePatch", true)!.GetMethod("Prefix", All)!;
                applyResistance = (hit, mods) =>
                {
                    object depth = context.GetMethod("Enter", All)!.Invoke(null, new[] { hit, profile })!;
                    try
                    {
                        Require(!(bool)prefix.Invoke(null, new object[] { hit, mods, HitData.DamageModifier.Normal })!,
                            "ADM handles the scoped hit");
                    }
                    finally { context.GetMethod("Exit", All)!.Invoke(null, new[] { depth }); }
                };
                Hit(56f, HitData.DamageModifier.Resistant, blunt: 0f);
                var combine = adm.GetType("AdditiveDamageModifier.AdditiveDamageMath", true)!.GetMethod("Combine", All)!;
                var stacked = (HitData.DamageModifier)combine.Invoke(null, new object[] {
                    HitData.DamageModifier.Resistant, HitData.DamageModifier.Resistant, profile })!;
                Hit(32f, stacked, blunt: 0f, blocked: 40f);
                Hit(0f, stacked, blunt: 0f, blocked: 80f);
                Hit(56f, blunt: 0f, poison: 0f, fire: 80f);
                var floors = (Dictionary<HitData.DamageType, ConfigEntry<int>>)admPlugin.GetField("PlayerMinimumDamageCapConfigs", All)!.GetValue(null)!;
                var poison = HitData.DamageType.Poison;
                floors.TryGetValue(poison, out var previousFloor);
                var cfg = new ConfigFile(System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "adm-vampiric-test.cfg"), false) { SaveOnConfigSet = false };
                try
                {
                    floors[poison] = cfg.Bind("Test", "Poison floor", 10);
                    Hit(0f, HitData.DamageModifier.Immune, blunt: 0f);
                    profile = Enum.Parse(profileType, "Player");
                    target = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
                    Hit(8f, HitData.DamageModifier.Immune, blunt: 0f);
                    Hit(0f, HitData.DamageModifier.Ignore, blunt: 0f);
                }
                finally
                {
                    if (previousFloor == null) floors.Remove(poison);
                    else floors[poison] = previousFloor;
                }
                System.Console.WriteLine($"ADM {adm.GetName().Version}: both registration orders, fire/poison, additive stacking, blocking and player-only minimum passed.");
            }
        }
        finally { active.SetValue(null, previous); cinematic = false; }
        System.Console.WriteLine("Vampiric: mixed hits, target resistances, shield and armor, pure elements, ratios, skipped and repeated hits passed. No Unity scene or network.");
    }

    private static void CheckAdmPatchOrder(MethodInfo rpc, MethodInfo cmTranspiler, Type sites, Type admPlugin, MethodInfo before, MethodInfo after)
    {
        var admTranspiler = sites.GetMethod("Transpiler", All)!;
        var wrapper = sites.GetMethod("ApplyResistanceForCharacter", All)!;
        string admId = admPlugin.GetCustomAttribute<BepInEx.BepInPlugin>()!.GUID;
        foreach (bool admFirst in new[] { true, false })
        {
            var cmPatch = new Patch(new HarmonyMethod(cmTranspiler), admFirst ? 1 : 0, "sighsorry.CreatureManager");
            var admPatch = new Patch(new HarmonyMethod(admTranspiler), admFirst ? 0 : 1, admId);
            var patches = admFirst ? new[] { admPatch, cmPatch } : new[] { cmPatch, admPatch };
            IEnumerable<CodeInstruction> result = PatchProcessor.GetOriginalInstructions(rpc);
            foreach (MethodInfo transpiler in PatchProcessor.GetSortedPatchMethods(rpc, patches))
            {
                object[] args = transpiler == admTranspiler ? new object[] { result, rpc } : new object[] { result };
                result = ((IEnumerable<CodeInstruction>)transpiler.Invoke(null, args)!).ToList();
            }
            var body = result.ToList();
            int call = body.FindIndex(c => c.Calls(wrapper));
            Require(call > 2 && body.Count(c => c.Calls(wrapper)) == 1 && body[call - 2].Calls(before) && body[call + 2].Calls(after),
                "CM must bracket the ADM wrapper in both Harmony registration orders");
        }
    }

    private static MethodInfo Copy(MethodInfo method)
    {
        using var copy = new DynamicMethodDefinition(method);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
        copy.OwnerType = typeof(VampiricContracts);
        foreach (var i in copy.Definition.Body.Instructions)
        {
            if (i.Operand is not MethodReference called) continue;
            if (called.DeclaringType.Name == "DirectDamageState" && called.Name is "get_HasVampiric" or "get_HasReflection" or "get_IsValid" ||
                called.DeclaringType.Name == "CreatureModifierManager" && called.Name == "CompleteDirectDamage")
            {
                i.Operand = copy.Module.ImportReference(Copy((MethodInfo)called.ResolveReflection()));
                continue;
            }
            string? replacement = (called.DeclaringType.Name, called.Name) switch
            {
                ("Object", "op_Implicit") => nameof(Exists),
                ("Object", "op_Inequality") => nameof(Different),
                ("Object", "op_Equality") => nameof(Equal),
                ("Character", "GetHealth") => nameof(GetHealth),
                ("CreatureVampiricFeedback", "Heal") => nameof(Heal),
                ("CinematicsManager", "IsPlaying") => nameof(IsPlaying),
                ("CreatureModifierManager", "GetResolvedOriginalPlayerHitDamage") => nameof(DebuffDamage),
                ("CreatureModifierManager", "TryApplyPlayerDebuffModifiers") => nameof(SkipDebuffs),
                _ => null
            };
            if (replacement == null) continue;
            i.OpCode = Mono.Cecil.Cil.OpCodes.Call;
            i.Operand = copy.Module.ImportReference(typeof(VampiricContracts).GetMethod(replacement, All)!);
        }
        return copy.Generate();
    }
    private static bool IsPlaying() => cinematic;
    private static float DebuffDamage(Character _, HitData hit) => hit.m_damage.GetTotalDamage();
    private static bool Exists(UnityEngine.Object value) => !ReferenceEquals(value, null);
    private static bool Equal(UnityEngine.Object a, UnityEngine.Object b) => ReferenceEquals(a, b);
    private static bool Different(UnityEngine.Object a, UnityEngine.Object b) => !ReferenceEquals(a, b);
    private static void SkipDebuffs(Character _, HitData hit, bool resolved, bool ranOriginal) { }
    private static float GetHealth(Character _) => health;
    private static void Heal(Character _, float amount) { paid += amount; heals++; }
    private static void Require(bool ok, string detail) { if (!ok) throw new Exception("Vampiric: " + detail); }
}
