using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using HarmonyLib;
using UnityEngine;

internal static class ManagedContracts
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run(Assembly plugin)
    {
        // Only managed fields are touched on these fixtures. No native Unity object is created.
        Type appearance = plugin.GetType("CreatureManager.CreatureAppearanceRuntime", true)!;
        VisEquipment vis = (VisEquipment)FormatterServices.GetUninitializedObject(typeof(VisEquipment));
        var hair = (AccessTools.FieldRef<VisEquipment, int>)appearance.GetField("HairItemHash", Static)!.GetValue(null)!;
        var beard = (AccessTools.FieldRef<VisEquipment, int>)appearance.GetField("BeardItemHash", Static)!.GetValue(null)!;
        Require(typeof(VisEquipment).GetField("m_hairItem", Instance)!.IsPrivate && typeof(VisEquipment).GetField("m_beardItem", Instance)!.IsPrivate, "Runtime reference retains original private access");
        hair(vis) = 123;
        beard(vis) = -456;
        Require((int)typeof(VisEquipment).GetField("m_hairItem", Instance)!.GetValue(vis)! == 123, "Original private hair field write");
        Require((int)typeof(VisEquipment).GetField("m_beardItem", Instance)!.GetValue(vis)! == -456, "Original private beard field write");
        MethodInfo hash = appearance.GetMethod("GetAccessoryHash", Static)!;
        Require((int)hash.Invoke(null, new object?[] { null })! == 0, "Null accessory sentinel");
        Require((int)hash.Invoke(null, new object[] { "" })! == 0, "Empty accessory sentinel");
        Require((int)hash.Invoke(null, new object[] { "Hair1" })! == "Hair1".GetStableHashCode(), "Accessory stable hash");
        appearance.GetMethod("EnsureDelegates", Static)!.Invoke(null, null);
        foreach (string field in new[] { "_setHairEquipped", "_setBeardEquipped", "_getHairItem", "_updateLodgroup", "_updateBaseModel" })
            Require(appearance.GetField(field, Static)!.GetValue(null) != null, "Appearance delegate " + field);

        Type modifiers = plugin.GetType("CreatureManager.CreatureModifierManager", true)!;
        Require(modifiers.GetField("AddSpiritDamage", Static)!.GetValue(null) is Action<Character, float, short>, "Spirit delegate on original DLL");
        CheckSnapshot(modifiers);
        CheckLevelPersistence(plugin);
        CheckAiBooleanAliases(plugin);
        CheckPowerLimits(modifiers);
        CheckReflectionDamageCap(modifiers);
        CheckElementalConversion(modifiers);
        CheckDamageChannels(modifiers);
        CheckSoulbound(plugin);
        CheckWoundScaling(modifiers);

        // This calls the production direct private-field access in assembly_guiutils, using only managed data.
        Type localizationManager = plugin.GetType("CreatureManager.CreatureServerLocalization", true)!;
        Localization localization = (Localization)FormatterServices.GetUninitializedObject(typeof(Localization));
        var translations = new Dictionary<string, string> { ["fixture"] = "vanilla" };
        typeof(Localization).GetField("m_translations", Instance)!.SetValue(localization, translations);
        MethodInfo apply = localizationManager.GetMethod("ApplyTranslation", Static)!;
        MethodInfo restore = localizationManager.GetMethod("RestoreTranslationIfOwned", Static)!;
        apply.Invoke(null, new object[] { localization, "fixture", "server" });
        Require(translations["fixture"] == "server", "Server translation applied");
        restore.Invoke(null, new object[] { localization, "fixture" });
        Require(translations["fixture"] == "vanilla", "Owned translation restored");
        apply.Invoke(null, new object[] { localization, "fixture", "server" });
        translations["fixture"] = "another mod";
        restore.Invoke(null, new object[] { localization, "fixture" });
        Require(translations["fixture"] == "another mod", "Foreign translation preserved");
        apply.Invoke(null, new object[] { localization, "new_fixture", "server" });
        restore.Invoke(null, new object[] { localization, "new_fixture" });
        Require(!translations.ContainsKey("new_fixture"), "New token removed on restore");

        Type commands = plugin.GetType("CreatureManager.CreatureConsoleCommands", true)!;
        commands.GetMethod("Register", Static)!.Invoke(null, null);
        foreach (string field in new[] { "SpawnCommand", "KarmaCommand" })
        {
            var command = (Terminal.ConsoleCommand)commands.GetField(field, Static)!.GetValue(null)!;
            Require(command.IsCheat && command.OnlyAdmin && command.OnlyServer && command.IsNetwork && command.RemoteCommand && !command.HideBehindDevCommands, "Console authority policy: " + field);
            var args = new Terminal.ConsoleEventArgs(command.Command + " fixture", null!, command);
            Require(ReferenceEquals(args.Commmand, command) && args.Length == 2, "Console command context: " + field);
        }

        MethodInfo? languageSetup = AccessTools.DeclaredMethod(typeof(Localization), "SetupLanguage", new[] { typeof(string) });
        Require(languageSetup != null && AccessTools.DeclaredMethod(typeof(FejdStartup), "SetupGui", Type.EmptyTypes) != null, "Dynamic localization patches");
        Require(AccessTools.Field(typeof(HitData), "m_ranged") != null && AccessTools.Field(typeof(MonsterAI), "m_targetCreature") != null, "Ranged/AI reflection paths");
        Require(typeof(BaseAI).GetField("m_pathAgentType")?.FieldType.IsEnum == true, "AI YAML enum reflection path");
        Require(typeof(Player).GetMethod("IsCrouching", Instance)?.ReturnType == typeof(bool), "Sneak HUD reflection path");
        Type configType = plugin.GetType("ServerSync.ConfigSync", true)!;
        object config = Activator.CreateInstance(configType, new object[] { "compatibility-fixture" })!;
        Type valueType = plugin.GetType("ServerSync.CustomSyncedValue`1", true)!.MakeGenericType(typeof(string));
        object synced = Activator.CreateInstance(valueType, new[] { config, "fixture", "initial", (object)0 })!;
        valueType.GetProperty("Value")!.SetValue(synced, "updated");
        Require((string)valueType.GetProperty("Value")!.GetValue(synced)! == "updated", "ServerSync initial value/update without literal-field exception");
        foreach (var input in new[] { new Vector2s(-32768, 32767), new Vector2s(-1, -1), new Vector2s(0, 0), new Vector2s(170, -170) })
        {
            Vector2i internalZone = input.ToVector2i();
            Require(new Vector2s(internalZone) == input, "Zone conversion round trip");
        }
        var distance = new SimulationDistance(1, 0, classic: true);
        Require(distance.IsClassic && distance.NearSimulationDistance == 1 && distance.TotalSimulationDistance == 1, "3x3 query policy");
        System.Console.WriteLine("Managed contracts passed: accessory access/delegates, snapshot v2, localization ownership, console authority, zone conversion, reflection paths.");
    }

    private delegate void ChangePhysical(ref HitData.DamageTypes damage, float value);

    // Keep the real ZDO data store without notifying a live network manager.
    private static void RememberInt(ZDO zdo, string key, int value) => ZDOExtraData.Set(zdo.m_uid, key.GetStableHashCode(), value);
    private static void RememberFloat(ZDO zdo, string key, float value) => ZDOExtraData.Set(zdo.m_uid, key.GetStableHashCode(), value);
    private static float WorldZeroTotal(HitData hit) => hit.m_damage.GetTotalDamage();

    private static void CheckPowerLimits(Type modifiers)
    {
        var resolve = (Func<string, float?, float>)modifiers.GetMethod("ResolveModifierPower", Static)!
            .CreateDelegate(typeof(Func<string, float?, float>));
        foreach (string key in new[] { "enraged", "overwhelming", "fire", "frost", "lightning", "spirit",
                     "staggering", "reflection", "exposed", "disruptive", "corrosive", "vampiric", "reaping" })
            Require(resolve(key, -1f) == 0f && resolve(key, 3f) == 3f && resolve(key, 11f) == 10f, key + " bonus bounds");
        foreach (string key in new[] { "armorPiercing", "armored", "vortex", "homing", "weakened", "toxicAura" })
            Require(resolve(key, 3f) == 1f, key + " retains its unit limit");

        Type stateType = modifiers.GetNestedType("ModifierHotPathState", BindingFlags.NonPublic)!;
        object state = Activator.CreateInstance(stateType, true)!;
        var data = (ZDO)FormatterServices.GetUninitializedObject(typeof(ZDO));
        data.m_uid = new ZDOID(987654321L, 425u);
        long mask = Convert.ToInt64(Enum.Parse(modifiers.GetNestedType("ModifierMask", BindingFlags.NonPublic)!, "Swift,AttackSpeed"));
        ZDOExtraData.Set(data.m_uid, "CreatureManager_ModifierMask64".GetStableHashCode(), mask);
        foreach (float bonus in new[] { 2f, 1.5f, 10f, 0f })
        {
            RememberFloat(data, "CreatureManager_SwiftPower", resolve("swift", bonus));
            RememberFloat(data, "CreatureManager_AttackSpeedPower", resolve("attackSpeed", bonus));
            modifiers.GetMethod("UpdateModifierHotPathState", Static)!.Invoke(null, new[] { state, data, 0f });
            float expected = bonus >= 2f ? 3f : 1f + bonus;
            Require((float)stateType.GetField("SwiftFactor", Instance)!.GetValue(state)! == expected &&
                    (float)stateType.GetField("AttackSpeedFactor", Instance)!.GetValue(state)! == expected,
                "speed cache refresh respects the 3x limit");
        }
        System.Console.WriteLine("Modifier power limits and attack/movement speed cache passed.");
    }

    private static void CheckDamageChannels(Type modifiers)
    {
        ChangePhysical Scale(string method) => (ChangePhysical)Delegate.CreateDelegate(typeof(ChangePhysical), modifiers.GetMethod(method, Static)!);
        var attack = Scale("ScaleCombatPhysical");
        var armor = Scale("ApplyArmored");
        object[] fire = { new HitData.DamageTypes { m_blunt = 100 }, .2f, 0f, 0f };
        modifiers.GetMethod("ConvertElementalDamage", Static)!.Invoke(null, fire);
        var converted = (HitData.DamageTypes)fire[0];
        attack(ref converted, 1.15f);
        Require(converted.m_blunt == 57.5f && converted.m_fire == 70f, "Enraged leaves converted fire unchanged");
        var mixed = new HitData.DamageTypes { m_blunt = 100, m_slash = 100, m_pierce = 100,
            m_chop = 100, m_pickaxe = 100, m_damage = 7, m_nonPlayer = 11, m_fire = 17, m_frost = 13,
            m_lightning = 19, m_poison = 23, m_spirit = 29 };
        attack(ref mixed, 1.15f);
        Require(mixed.m_blunt == 115 && mixed.m_slash == 115 && mixed.m_pierce == 115 &&
                mixed.m_chop == 100 && mixed.m_pickaxe == 100, "Enraged only increases combat physical damage");
        armor(ref mixed, .3f);
        Require(mixed.m_blunt == 80.5f && mixed.m_slash == 80.5f && mixed.m_pierce == 80.5f &&
                mixed.m_chop == 70 && mixed.m_pickaxe == 70 && mixed.m_damage == 7 && mixed.m_nonPlayer == 11 &&
                mixed.m_fire == 17 && mixed.m_frost == 13 && mixed.m_lightning == 19 && mixed.m_poison == 23 &&
                mixed.m_spirit == 29, "Armored covers tools, both preserve elemental and special channels");

        var pipeline = PatchProcessor.GetOriginalInstructions(modifiers.GetMethod("ApplyDamageModifiers", Static)!);
        int Step(string name) => pipeline.FindIndex(i => i.operand is MethodInfo m && m.Name == name);
        Require(Step("ApplyOutgoingModifierEffects") >= 0 && Step("ApplyOutgoingModifierEffects") < Step("ScaleCombatPhysical") &&
                Step("ScaleCombatPhysical") < Step("ApplyArmored") && Step("ApplyArmored") < Step("ApplyAdaptive"),
            "physical bonuses and elemental memory see converted hits");
        using var copy = new MonoMod.Utils.DynamicMethodDefinition(modifiers.GetMethod("ApplyAdaptive", Static)!);
        typeof(MonoMod.Utils.DynamicMethodDefinition).GetProperty("OriginalMethod")!.SetValue(copy, null);
        foreach (var instruction in copy.Definition.Body.Instructions)
        {
            if (instruction.Operand is not Mono.Cecil.MethodReference m) continue;
            // HitData's world-level bonus normally resolves the attacker through Unity.
            string? stub = m.DeclaringType.Name == "HitData" && m.Name == "GetTotalDamage" ? nameof(WorldZeroTotal)
                : m.DeclaringType.Name == "ZDO" && m.Name == "Set" ?
                    (m.Parameters[1].ParameterType.Name == "Int32" ? nameof(RememberInt) : nameof(RememberFloat)) : null;
            if (stub == null) continue;
            instruction.OpCode = Mono.Cecil.Cil.OpCodes.Call;
            instruction.Operand = copy.Module.ImportReference(typeof(ManagedContracts).GetMethod(stub, Static)!);
        }
        var apply = copy.Generate();
        ZDO data = (ZDO)FormatterServices.GetUninitializedObject(typeof(ZDO));
        data.m_uid = new ZDOID(8224, 347);
        HitData.DamageTypes Hit(float at, HitData.DamageTypes damage)
        {
            var hit = new HitData { m_damage = damage };
            apply.Invoke(null, new object[] { hit, data, .5f, at });
            return hit.m_damage;
        }
        RememberInt(data, "CreatureManager_AdaptiveType", 8); // Previous slash memory.
        RememberFloat(data, "CreatureManager_AdaptiveUntil", 105);
        var first = new HitData.DamageTypes { m_slash = 80, m_fire = 20, m_frost = 5 };
        Require(Hit(100, first).Equals(first), "first mixed hit replaces obsolete physical memory without reduction");
        var next = Hit(101, mixed);
        Require(next.m_fire == 8.5f && next.m_spirit == 29 && next.m_slash == 80.5f, "remembered fire matches a smaller channel");
        Require(Hit(104.9f, first).m_fire == 10 && Hit(105, mixed).Equals(mixed) && Hit(106, mixed).m_spirit == 14.5f,
            "memory does not refresh and expires at five seconds");
        Hit(110, new HitData.DamageTypes { m_pierce = 50 });
        var poison = new HitData.DamageTypes { m_poison = 40 };
        Require(Hit(111, poison).m_poison == 40 && Hit(112, poison).m_poison == 20, "physical hits leave the slot free for poison");
        System.Console.WriteLine("Enraged, Armored and Adaptive channel, conversion order and five-second memory checks passed.");
    }

    private static void CheckElementalConversion(Type modifiers)
    {
        MethodInfo convert = modifiers.GetMethod("ConvertElementalDamage", Static)!;
        HitData Hit(HitData.DamageTypes damage, float fire = 0f, float frost = 0f, float lightning = 0f)
        {
            object[] args = { damage, fire, frost, lightning };
            convert.Invoke(null, args);
            return new HitData { m_damage = (HitData.DamageTypes)args[0] };
        }

        var mixed = new HitData.DamageTypes { m_poison = 50f, m_pierce = 50f };
        var resistant = new HitData.DamageModifiers { m_fire = HitData.DamageModifier.Resistant };
        HitData burning = Hit(mixed, fire: 0.2f);
        Require(burning.m_damage.m_poison == 37.5f && burning.m_damage.m_pierce == 25f && burning.m_damage.m_fire == 52.5f,
            "Poison converts at 25% and contributes half to the Fire bonus");
        burning.ApplyResistance(resistant, out _);
        Require(burning.m_damage.GetTotalDamage() == 88.75f, "Vanilla halves the entire new fire channel");
        Require(Hit(mixed, frost: 0.1f).m_damage.m_frost == 45f &&
                Hit(mixed, lightning: 0.1f).m_damage.m_lightning == 45f, "Frost and Lightning use their own bonuses");

        var immune = new HitData.DamageModifiers { m_poison = HitData.DamageModifier.Immune, m_frost = HitData.DamageModifier.Ignore };
        HitData fireHit = Hit(new HitData.DamageTypes { m_poison = 100f, m_pierce = 100f, m_fire = 100f }, fire: 0.2f);
        fireHit.ApplyResistance(immune, out _);
        Require(fireHit.m_damage.m_poison == 0f && fireHit.m_damage.m_fire == 225f && fireHit.m_damage.m_pierce == 50f,
            "Poison immunity removes residual poison but not its conversion or bonus");
        HitData frozen = Hit(mixed, frost: 0.1f);
        frozen.ApplyResistance(immune, out _);
        Require(frozen.m_damage.GetTotalDamage() == 25f, "An ignored destination still consumes its share of the original attack");

        HitData spirit = Hit(new HitData.DamageTypes { m_spirit = 200f }, fire: 0.2f, lightning: 0.1f);
        Require(spirit.m_damage.m_spirit == 150f && spirit.m_damage.m_fire == 45f && spirit.m_damage.m_lightning == 35f,
            "Two elements share the converted quarter of spirit once and each uses half the source for its bonus");
        spirit.ApplyResistance(new HitData.DamageModifiers { m_spirit = HitData.DamageModifier.Ignore }, out _);
        Require(spirit.m_damage.GetTotalDamage() == 80f, "Ignored spirit still contributes to both elements");

        var specials = new HitData.DamageTypes { m_damage = 40f, m_chop = 20f, m_pickaxe = 30f, m_nonPlayer = 1000f };
        HitData scripted = Hit(specials, fire: 0.2f);
        Require(scripted.m_damage.Equals(specials), "Untyped, tool and non-player damage stay untouched and give no bonus");
        var nativeFire = new HitData.DamageTypes { m_fire = 100f };
        Require(Hit(nativeFire, fire: 0.2f).m_damage.m_fire == 120f, "A hit already entirely fire gains only its configured bonus");
        HitData combined = Hit(nativeFire, fire: 0.2f, lightning: 0.1f);
        Require(combined.m_damage.m_fire == 95f && combined.m_damage.m_lightning == 35f && combined.m_damage.m_frost == 0f,
            "Forced Fire and Lightning split one conversion equally and use the original basis for both bonuses");
        Require(Hit(mixed).m_damage.Equals(mixed), "Inactive elemental powers leave the hit unchanged");
        System.Console.WriteLine("Elemental conversion passed: poison, spirit, mixed hits, immunity, resistance and shared conversion.");
    }

    private static void CheckReflectionDamageCap(Type modifiers)
    {
        int defaultCap = (int)modifiers.GetField("ReflectionDefaultDamageCap", Static)!.GetRawConstantValue()!;
        MethodInfo limit = modifiers.GetMethod("LimitReflectionDamage", Static)!;
        float Limit(float amount, int cap) => (float)limit.Invoke(null, new object[] { amount, cap })!;
        Require(defaultCap == 25 && Limit(100f, defaultCap) == 25f && Limit(12.5f, defaultCap) == 12.5f &&
                Limit(25f, defaultCap) == 25f, "Default Reflection cap only limits excess damage");
        Require(Limit(100f, 10) == 10f && Limit(100f, 0) == 100f && Limit(10000f, int.MaxValue) == 10000f,
            "Custom and unlimited Reflection caps");

        // Execute the production health-loss budget consumer independently of Unity/RPC transport.
        Type stateType = modifiers.GetNestedType("ServerReflectionRequestState", BindingFlags.NonPublic)!;
        object state = Activator.CreateInstance(stateType, nonPublic: true)!;
        FieldInfo damage = stateType.GetField("UnclaimedDamage", Instance)!;
        FieldInfo expires = stateType.GetField("UnclaimedDamageUntil", Instance)!;
        MethodInfo consume = modifiers.GetMethod("TryConsumeServerReflectionDamage", Static)!;
        bool Consume(float actualDamage) => (bool)consume.Invoke(null, new[] { state, (object)actualDamage, 10f })!;
        damage.SetValue(state, 1000f);
        expires.SetValue(state, 11f);
        Require(Consume(100f / 0.1f), "Full original loss authorizes reflection");
        Require(Limit(100f, defaultCap) == 25f && (float)damage.GetValue(state)! == 0f && !Consume(250f),
            "Capped reflection consumes all original evidence; no residual replay budget");
        damage.SetValue(state, 250f);
        expires.SetValue(state, 11f);
        Require(!Consume(100f / 0.1f) && (float)damage.GetValue(state)! == 250f,
            "Insufficient original loss is not authorized just because final damage would fit the cap");
        expires.SetValue(state, 9f);
        Require(!Consume(250f), "Expired loss remains rejected");

        // Static call-site checks complement the budget fixtures; no coroutine/network is executed here.
        Type iterator = modifiers.GetNestedTypes(BindingFlags.NonPublic)
            .Single(t => t.Name.StartsWith("<AuthorizeReflectionAfterHealthSync>", StringComparison.Ordinal));
        var instructions = PatchProcessor.GetOriginalInstructions(iterator.GetMethod("MoveNext", Instance)!).ToList();
        int consumeIndex = instructions.FindIndex(i => Equals(i.operand, consume));
        int procIndex = instructions.FindIndex(i => i.operand is MethodInfo m && m.DeclaringType == typeof(UnityEngine.Random) && m.Name == "Range");
        int capIndex = instructions.FindIndex(i => Equals(i.operand, limit));
        int rpcIndex = instructions.FindIndex(i => i.operand is MethodInfo m && m.DeclaringType == typeof(ZRoutedRpc) && m.Name == "InvokeRoutedRPC");
        Require(consumeIndex >= 0 && consumeIndex < procIndex && procIndex < capIndex && capIndex < rpcIndex,
            "Reflection cap follows full authorization/proc and precedes approved RPC");
        foreach (string name in new[] { "CompleteDirectDamage", "SendExactReflectionDamage", "RPC_ReflectionDamageRequest", "ApplyAuthorizedReflectionDamage" })
            Require(!PatchProcessor.GetOriginalInstructions(modifiers.GetMethod(name, Static)!).Any(i => Equals(i.operand, limit)),
                "No early cap or client re-cap in " + name);
        System.Console.WriteLine("Reflection cap contracts passed: default, custom and unlimited caps, full health-loss accounting and server authorization order.");
    }

    private static void CheckAiBooleanAliases(Assembly plugin)
    {
        // The pure parser can run without DomainManager's native MaterialPropertyBlock initializer.
        MethodInfo parse = plugin.GetType("CreatureManager.CreatureYaml", true)!.GetMethod("TryParseFlexibleBool", Static)!;
        foreach (var item in new[]
        {
            (Token: "true", Value: true), (Token: "false", Value: false),
            (Token: "1", Value: true), (Token: "0", Value: false),
            (Token: "yes", Value: true), (Token: "no", Value: false),
            (Token: "y", Value: true), (Token: "n", Value: false),
            (Token: "on", Value: true), (Token: "off", Value: false)
        })
        foreach (string token in new[] { item.Token, " " + item.Token.ToUpperInvariant() + " " })
        {
            object[] args = { token, false };
            Require((bool)parse.Invoke(null, args)! && (bool)args[1] == item.Value,
                "AI boolean alias: " + token);
        }
        System.Console.WriteLine("AI boolean contracts passed: 20 production parser calls; no AI component application.");
    }

    private static void CheckLevelPersistence(Assembly plugin)
    {
        Type levels = plugin.GetType("CreatureManager.CreatureLevelManager", true)!;
        MethodInfo restore = levels.GetMethod("SynchronizeStoredRuntimeState", Static)!;
        Func<ZDO, int, int> selectLevel = ExtractLevelSelection(restore);

        var cases = new[]
        {
            (Label: "fed level survives stale initial level", Saved: (int?)3, Initial: (int?)1, Expected: 3),
            (Label: "intentional downgrade survives reload", Saved: (int?)1, Initial: (int?)5, Expected: 1),
            (Label: "saved level without CM assignment", Saved: (int?)4, Initial: (int?)null, Expected: 4),
            (Label: "absent game level uses vanilla default", Saved: (int?)null, Initial: (int?)5, Expected: 1),
            (Label: "invalid saved level is clamped", Saved: (int?)0, Initial: (int?)5, Expected: 1)
        };
        uint nextId = 400;
        foreach (var item in cases)
        {
            // Completion and preserved-roll paths share this production selection. Health,
            // visuals, lifecycle dispatch and ownership are not executed by these fixtures.
            foreach (bool complete in new[] { true, false })
            {
                var id = new ZDOID(987654321L, nextId++);
                ZDO zdo = (ZDO)FormatterServices.GetUninitializedObject(typeof(ZDO));
                zdo.m_uid = id;
                if (item.Saved.HasValue) ZDOExtraData.Set(id, ZDOVars.s_level, item.Saved.Value);
                if (item.Initial.HasValue) ZDOExtraData.Set(id, "CreatureManager_DesiredLevel".GetStableHashCode(), item.Initial.Value);
                ZDOExtraData.Set(id, "CreatureManager_LevelProcessingComplete".GetStableHashCode(), complete ? 1 : 0);
                ZDOExtraData.Set(id, "CreatureManager_ModifiersApplied".GetStableHashCode(), 1);
                ZDOExtraData.Set(id, "CreatureManager_LevelHealthMultiplier".GetStableHashCode(), 2.5f);
                ZDOExtraData.Set(id, "CreatureManager_LevelDamageMultiplier".GetStableHashCode(), 1.75f);

                // Repeated reads must not consume, migrate, or overwrite persisted state.
                for (int reload = 0; reload < 2; reload++)
                {
                    Require(selectLevel(zdo, 9) == item.Expected, "Level reload: " + item.Label);
                    Require(zdo.GetInt(ZDOVars.s_level, -999) == (item.Saved ?? -999), "Reload does not write game level");
                    Require(zdo.GetInt("CreatureManager_DesiredLevel", -999) == (item.Initial ?? -999), "Reload does not rewrite initial assignment");
                    Require(zdo.GetBool("CreatureManager_LevelProcessingComplete", false) == complete &&
                            zdo.GetBool("CreatureManager_ModifiersApplied", false), "Reload preserves processing markers");
                    Require(zdo.GetFloat("CreatureManager_LevelHealthMultiplier", 0f) == 2.5f &&
                            zdo.GetFloat("CreatureManager_LevelDamageMultiplier", 0f) == 1.75f, "Reload preserves stored stat rolls");
                    Require(zdo.DataRevision == 0, "Reload adds no network data revision");
                }
            }
        }
        System.Console.WriteLine("Level persistence contracts passed: 10 saved-state fixtures, 20 compiled level selections; no Unity lifecycle or network session.");
    }

    private static Func<ZDO, int, int> ExtractLevelSelection(MethodInfo restore)
    {
        // Execute the final DLL's actual selection IL, not a duplicate of the formula.
        // Stop before Character mutation/health restoration, which require Unity native setup.
        // The old implementation's GetLevel fallback is supplied as a fixture integer.
        var method = new DynamicMethod("SavedCreatureLevel", typeof(int), new[] { typeof(ZDO), typeof(int) });
        ILGenerator il = method.GetILGenerator();
        LocalBuilder[] locals = restore.GetMethodBody()!.LocalVariables.Select(v => il.DeclareLocal(v.LocalType)).ToArray();
        Require(locals.Length > 0 && locals[0].LocalType == typeof(int), "Level selection local contract");
        bool assigned = false;
        foreach (CodeInstruction instruction in PatchProcessor.GetOriginalInstructions(restore))
        {
            OpCode op = instruction.opcode;
            if (op == OpCodes.Ldarg_0 && assigned)
            {
                il.Emit(OpCodes.Ldloc_0);
                il.Emit(OpCodes.Ret);
                return (Func<ZDO, int, int>)method.CreateDelegate(typeof(Func<ZDO, int, int>));
            }
            if (op == OpCodes.Ldarg_0) { il.Emit(OpCodes.Ldarg_1); continue; }
            if (op == OpCodes.Ldarg_1) { il.Emit(OpCodes.Ldarg_0); continue; }
            if (op.FlowControl == FlowControl.Branch || op.FlowControl == FlowControl.Cond_Branch || op == OpCodes.Ret)
                throw new InvalidOperationException("Unexpected control flow in level selection: " + instruction);
            if (instruction.operand is MethodInfo called)
            {
                if (called.DeclaringType == typeof(Character) && called.Name == "GetLevel") continue;
                Require((called.DeclaringType == typeof(ZDO) && called.Name == "GetInt") ||
                        (called.DeclaringType == typeof(Math) && called.Name == "Max"), "Read-only selection call: " + called);
                il.Emit(op, called);
            }
            else if (instruction.operand is string text) il.Emit(op, text);
            else if (instruction.operand is FieldInfo field)
            {
                Require(op == OpCodes.Ldsfld && field.DeclaringType == typeof(ZDOVars), "Game hash read only");
                il.Emit(op, field);
            }
            else if (instruction.operand is LocalBuilder local) il.Emit(op, locals[local.LocalIndex]);
            else if (instruction.operand == null) il.Emit(op);
            else throw new InvalidOperationException("Unsupported level selection instruction: " + instruction);
            assigned |= op == OpCodes.Stloc_0 ||
                        ((op == OpCodes.Stloc || op == OpCodes.Stloc_S) && instruction.operand is LocalBuilder target && target.LocalIndex == 0);
        }
        throw new InvalidOperationException("Missing level selection boundary");
    }

    private static void CheckWoundScaling(Type modifiers)
    {
        var scale = (Action<HitData, float, float>)Delegate.CreateDelegate(typeof(Action<HitData, float, float>),
            modifiers.GetMethod("ScaleWoundedHit", Static)!);
        var hit = new HitData();
        hit.m_damage.m_slash = 100f;
        hit.m_damage.m_frost = 20f;
        foreach (float hp in new[] { 1f, 1.2f, float.NaN, float.PositiveInfinity }) scale(hit, hp, .3f);
        Require(hit.m_damage.m_slash == 100f, "full or invalid health grants no bonus");
        scale(hit, .5f, .3f);
        Require(Math.Abs(hit.m_damage.m_slash - 115f) < .001f, "Overwhelming at half health");
        scale(hit, .1f, -.5f);
        Require(Math.Abs(hit.m_damage.m_slash - 63.25f) < .001f && Math.Abs(hit.m_damage.m_frost - 12.65f) < .001f,
            "Defiant at 10% health applies multiplicatively to both damage types");
    }

    private static void CheckSoulbound(Assembly plugin)
    {
        Type soul = plugin.GetType("CreatureManager.CreatureSoulbound", true)!;
        var combat = (Func<HitData, bool>)Delegate.CreateDelegate(typeof(Func<HitData, bool>), soul.GetMethod("IsCombatHit", Static)!);
        var hit = new HitData(1E+10f);
        Require(!combat(hit), "Administrative kill still bypasses Soulbound");
        hit.m_attacker = new ZDOID(142L, 45u);
        Require(combat(hit), "Untyped combat with an attacker is protected");
        hit.m_hitType = HitData.HitType.Self;
        Require(!combat(hit), "Self damage is not a combat hit");
        hit.m_attacker = ZDOID.None;
        hit.m_hitType = HitData.HitType.PlayerHit;
        Require(combat(hit), "A player hit remains combat even if its attacker has unloaded");
        hit.m_hitType = HitData.HitType.Drowning;
        Require(!combat(hit), "Environmental damage bypasses Soulbound");

        var plan = soul.GetMethod("PlanLinkSearch", Static)!
            .CreateDelegate(typeof(Func<int, int, int, bool, long, long, (int, bool)>));
        var schedule = (Func<int, int, int, bool, long, long, (int, bool)>)plan;
        long readyAt = 0;
        int Attempt(int now, int previous, int surviving, bool canSearch = true)
        {
            var (budget, startCooldown) = schedule(previous, surviving, 3, canSearch, now, readyAt);
            if (startCooldown) readyAt = now + 10;
            return budget;
        }

        Require(Attempt(0, 0, 0, false) == 0 && readyAt == 0, "passive holder preserves its first search");
        Require(Attempt(1, 0, 0) == 3, "first alert can fill all slots immediately");
        Require(Attempt(50, 3, 3) == 0 && readyAt == 11, "a full ward schedules no searches");
        Require(Attempt(51, 3, 2, false) == 0 && readyAt == 61, "a hit detecting the first vacancy starts a fresh cooldown");
        Require(Attempt(55, 2, 1) == 0 && readyAt == 61, "partial loss during recovery preserves its deadline");
        Require(Attempt(60, 1, 1) == 0 && Attempt(61, 1, 1) == 1, "only one of two empty slots can refill when due");
        Require(Attempt(71, 2, 2) == 1, "next interval can restore the remaining slot");
        Require(Attempt(90, 3, 1) == 0 && readyAt == 100, "multiple simultaneous losses start one cooldown");
        Require(Attempt(99, 1, 0, false) == 0 && readyAt == 109, "breaking the last thread restarts a full window");
        Require(Attempt(100, 0, 0) == 0 && Attempt(109, 0, 0, false) == 0 && Attempt(110, 0, 0) == 1,
            "remaining passive across the deadline and re-alerting grant a single link");

        readyAt = 0;
        Require(Attempt(1, 0, 0) == 3 && Attempt(10, 0, 0) == 0 && Attempt(11, 0, 0) == 1 &&
                Attempt(20, 0, 0) == 0 && Attempt(21, 0, 0) == 1,
            "empty searches spend the cooldown and never repeat the initial burst");
        System.Console.WriteLine("Soulbound contracts passed: first alert, first vacancy, single-link recovery, last break, re-alert and empty searches.");
    }

    private static void CheckSnapshot(Type modifiers)
    {
        var keys = (HashSet<int>)modifiers.GetField("ModifierStateKeyHashes", Static)!.GetValue(null)!;
        int applied = "CreatureManager_ModifiersApplied".GetStableHashCode();
        int maskKey = "CreatureManager_ModifierMask64".GetStableHashCode();
        Require(keys.Contains("CreatureManager_DisorientingDuration".GetStableHashCode()),
            "Disorienting duration is included in inherited and restored snapshots");
        var maskType = modifiers.GetNestedType("ModifierMask", BindingFlags.NonPublic)!;
        Require(keys.Contains("CreatureManager_HomingStrongChance".GetStableHashCode()), "Missing Homing strong chance snapshot field");
        foreach (string key in new[] { "VoidcallerCooldown", "VoidcallerWarning", "VoidcallerRadius", "VoidcallerHeight" })
            Require(keys.Contains(("CreatureManager_" + key).GetStableHashCode()), "Missing Voidcaller snapshot field " + key);
        foreach (string key in new[] { "SoulboundRadius", "SoulboundLimit", "SoulboundCooldown" })
            Require(keys.Contains(("CreatureManager_" + key).GetStableHashCode()), "Missing Soulbound snapshot field " + key);
        foreach (string key in new[] { "OverwhelmingBonus", "DefiantReduction", "BlindingRange", "BlindingDuration" })
            Require(keys.Contains(("CreatureManager_" + key).GetStableHashCode()), "Missing combat snapshot field " + key);
        foreach (string affliction in new[] { "Exposed", "Weakened", "Withered", "Crippling", "Disruptive",
                     "AdrenalineDrain", "Corrosive", "Disorienting", "Blinding" })
            Require(keys.Contains(("CreatureManager_" + affliction + "Chance").GetStableHashCode()),
                "Missing snapshot proc chance for " + affliction);
        long eightEffects = Convert.ToInt64(Enum.Parse(maskType, "Overwhelming,Fire,Defiant,Soulbound,Blinding,Disorienting,Voidcaller,Necromancer"));
        int[] sample = keys.Where(k => k != applied && k != maskKey).OrderBy(k => k).Take(7).ToArray();
        var id = new ZDOID(987654321L, 123u);
        // Original 1.0 data collection API; direct setters avoid world/revision machinery in this fixture.
        ZDOExtraData.Set(id, sample[6], 0f);
        ZDOExtraData.Set(id, sample[0], 1.25f);
        ZDOExtraData.Set(id, sample[1], new Vector3(1, 2, 3));
        ZDOExtraData.Set(id, sample[2], Quaternion.identity);
        ZDOExtraData.Set(id, applied, 1);
        ZDOExtraData.Set(id, maskKey, eightEffects);
        ZDOExtraData.Set(id, sample[4], "한글 snapshot");
        ZDOExtraData.Set(id, sample[5], new byte[] { 0, 1, 255 });
        ZDOExtraData.Set(id, "foreign.mod".GetStableHashCode(), 999f);
        ZDOExtraData.Set(id, "CreatureManager_SoulboundReady".GetStableHashCode(), 120000L);
        ZDOExtraData.Set(id, "CreatureManager_SoulboundPulse".GetStableHashCode(), 10000L);
        var link = ZDO.GetHashZDOID("CreatureManager_SoulLink0");
        ZDOExtraData.Set(id, link.Key, 991L);
        ZDOExtraData.Set(id, link.Value, 1);
        string encoded = (string)modifiers.GetMethod("SerializeModifierState", Static)!.Invoke(null, new object[] { id })!;
        ZPackage package = new(Convert.FromBase64String(encoded));
        MethodInfo read = modifiers.GetMethod("TryDeserializeModifierState", Static)!;
        object?[] args = { encoded, null, null };
        Require((bool)read.Invoke(null, args)!, "Snapshot v2 accepted: " + args[2]);
        object snapshot = args[1]!;
        var decodedFloats = (List<KeyValuePair<int, float>>)snapshot.GetType().GetProperty("Floats", Instance)!.GetValue(snapshot)!;
        Require(decodedFloats.Count == 2 && decodedFloats.All(pair => keys.Contains(pair.Key)), "Snapshot allowlist excludes foreign data");
        foreach (string invalid in new[] { "not base64", Convert.ToBase64String(package.GetArray().Concat(new byte[] { 1 }).ToArray()), Convert.ToBase64String(new byte[] { 1, 0, 0, 0 }) })
            Require(!(bool)read.Invoke(null, new object?[] { invalid, null, null })!, "Malformed/old/trailing snapshot rejected");
        // Independently inspect all seven typed sections and counts in their persisted order.
        package.SetPos(0);
        Require(package.ReadInt() == 2, "Snapshot version preserved");
        Require(package.ReadInt() == 2 && package.ReadInt() == sample[0] && package.ReadSingle() == 1.25f &&
                package.ReadInt() == sample[6] && package.ReadSingle() == 0f, "Float section keeps sorted keys and explicit zero");
        Require(package.ReadInt() == 1 && package.ReadInt() == sample[1] && package.ReadVector3() == new Vector3(1, 2, 3), "Vector section");
        Require(package.ReadInt() == 1 && package.ReadInt() == sample[2] && package.ReadQuaternion() == Quaternion.identity, "Quaternion section");
        Require(package.ReadInt() == 1 && package.ReadInt() == applied && package.ReadInt() == 1, "Int section");
        Require(package.ReadInt() == 1 && package.ReadInt() == maskKey && package.ReadLong() == eightEffects, "Full eight-effect mask survives the snapshot");
        Require(package.ReadInt() == 1 && package.ReadInt() == sample[4] && package.ReadString() == "한글 snapshot", "String section");
        Require(package.ReadInt() == 1 && package.ReadInt() == sample[5] && package.ReadByteArray().SequenceEqual(new byte[] { 0, 1, 255 }), "Byte-array section");
        Require(package.GetPos() == package.Size(), "No trailing snapshot bytes");

        // A numeric-only destination needs no scene/dirty-sector writes. Clearing it
        // must not synthesize empty string/blob entries or delete another mod's keys.
        var dest = (ZDO)FormatterServices.GetUninitializedObject(typeof(ZDO));
        dest.m_uid = new ZDOID(987654321L, 124u);
        int foreign = "foreign.mod".GetStableHashCode();
        ZDOExtraData.Set(dest.m_uid, sample[6], 2f);
        ZDOExtraData.Set(dest.m_uid, sample[0], 0f);
        ZDOExtraData.Set(dest.m_uid, applied, 1);
        ZDOExtraData.Set(dest.m_uid, foreign, 999f);
        ZDOExtraData.Set(dest.m_uid, foreign, "keep");
        modifiers.GetMethod("ClearSerializedModifierState", Static)!.Invoke(null, new object[] { dest });
        Require(!ZDOExtraData.GetFloat(dest.m_uid, sample[0], out _) && !ZDOExtraData.GetFloat(dest.m_uid, sample[6], out _) &&
                !ZDOExtraData.GetInt(dest.m_uid, applied, out _), "Restore clears all existing numeric modifier fields");
        Require(ZDOExtraData.GetFloat(dest.m_uid, foreign, out float kept) && kept == 999f &&
                ZDOExtraData.GetString(dest.m_uid, foreign, out string text) && text == "keep" &&
                !ZDOExtraData.GetString(dest.m_uid, applied, out _) && !ZDOExtraData.GetByteArray(dest.m_uid, applied, out _),
            "Restore preserves foreign values and absent fields");
    }

    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Contract failed: " + label);
    }
}
