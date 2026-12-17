using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using BepInEx.Configuration;
using HarmonyLib;
using Mono.Cecil;
using MonoMod.Utils;
using UnityEngine;

// Run the compiled level/state/stat logic. Rule inputs and Unity/world/network boundaries
// are substituted; no scene, native Harmony detour, or multiplayer session is executed.
internal static class LevelModeContracts
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Dictionary<MethodInfo, MethodInfo> Copies = new();
    private static Type Levels = null!;
    private static object Rule = null!;
    private static ZDO CurrentZdo = null!;
    private static int Source, LevelWrites, KarmaQueries, WeightQueries;
    private static uint NextId = 600;
    private static bool Owner = true, Ready = true;
    private static float MaxHealth, Health;
    private static bool Dungeon, Saddle;
    private static int ScaleWrites;
    private static Vector3 LocalScale;
    private static readonly Transform ScaleTransform = Uninitialized<Transform>();
    private static readonly FieldInfo LevelField = typeof(Character).GetField("m_level", Instance)!;
    private static MethodInfo LevelPostfix = null!;
    private static bool ExercisePostfixes, CmPostfixFirst;
    private static Action<Character, int>? ExternalPostfix;
    private static int RolledLevel = 4, VisualUpdates, ModifierRequests;
    private static int KarmaLevelBonus = 2;
    private static bool HasLevelWeights = true;
    private static float SwiftFactor = 1f;

    internal static void Run(Assembly plugin)
    {
        Levels = plugin.GetType("CreatureManager.CreatureLevelManager", true)!;
        LevelPostfix = plugin.GetType("CreatureManager.CreatureManagerCharacterSetLevelPatch", true)!.GetMethod("Postfix", Static)!;
        Type entry = plugin.GetType("CreatureManager.CreatureManagerPlugin", true)!;
        FieldInfo field = entry.GetField("EnableLevelSystem", Static)!;
        object? saved = field.GetValue(null);
        Type modeType = field.FieldType.GetGenericArguments()[0];
        string configPath = Path.Combine(Path.GetTempPath(), "CreatureManager-level-mode-" + Guid.NewGuid() + ".cfg");
        File.WriteAllText(configPath, "[2 - Levels]\nEnable Level System = Vanilla\n");
        var config = new ConfigFile(configPath, false) { SaveOnConfigSet = false };
        var acceptable = (AcceptableValueBase)Activator.CreateInstance(
            entry.GetNestedType("AcceptableLevelSystemModes", BindingFlags.NonPublic)!, true)!;
        MethodInfo bind = typeof(ConfigFile).GetMethods().Single(m => m.Name == "Bind" && m.IsGenericMethodDefinition &&
            m.GetParameters().Length == 4 && m.GetParameters()[3].ParameterType == typeof(ConfigDescription));
        var mode = (ConfigEntryBase)bind.MakeGenericMethod(modeType).Invoke(config,
            new[] { "2 - Levels", "Enable Level System", Enum.Parse(modeType, "Full"), (object)new ConfigDescription("", acceptable) })!;
        Rule = Activator.CreateInstance(plugin.GetType("CreatureManager.LevelDefinition", true)!)!;
        foreach (var pair in new Dictionary<string, float> { ["Health"] = 2f, ["HealthPerLevel"] = 0.5f,
                     ["Damage"] = 3f, ["DamagePerLevel"] = 0.25f, ["ScalePerLevel"] = 0.1f,
                     ["Speed"] = 1.2f, ["SpeedPerLevel"] = 0.1f })
            Rule.GetType().GetProperty(pair.Key)!.SetValue(Rule, pair.Value);
        field.SetValue(null, mode);
        try
        {
            Require(mode.GetSerializedValue() == "ExceptLevel", "saved Vanilla loads without falling back to Full");
            Require(mode.DefaultValue.ToString() == "Full", "default remains full application");
            string[] choices = ((IEnumerable)acceptable.GetType().GetProperty("AcceptableValues")!.GetValue(acceptable)!)
                .Cast<object>().Select(v => v.ToString()!).ToArray();
            Require(choices.SequenceEqual(new[] { "Off", "ExceptLevel", "Full" }), "three canonical UI choices");
            foreach (string value in choices)
            {
                mode.SetSerializedValue(value);
                Require(mode.GetSerializedValue() == value, "config round trip: " + value);
                Require((bool)Call("IsLevelSystemEnabled")! == (value != "Off"), "master gate: " + value);
            }
            Require(Convert.ToInt32(Enum.Parse(modeType, "Off")) == 0 && Convert.ToInt32(Enum.Parse(modeType, "On")) == 1 &&
                    Convert.ToInt32(Enum.Parse(modeType, "Vanilla")) == 2, "old enum values retained");
            foreach (var item in new[] { ("0", "Off"), ("1", "Full"), ("2", "ExceptLevel"), ("On", "Full"),
                         ("on", "Full"), ("full", "Full"), ("3", "ExceptLevel"), ("4", "Full"),
                         ("Vanilla", "ExceptLevel"), ("vanilla", "ExceptLevel"), ("exceptlevel", "ExceptLevel") })
            {
                mode.SetSerializedValue(item.Item1);
                Require(mode.GetSerializedValue() == item.Item2, "legacy/case-insensitive config: " + item.Item1);
            }
            mode.BoxedValue = Enum.Parse(modeType, "Vanilla");
            Require(mode.GetSerializedValue() == "ExceptLevel", "boxed legacy value normalizes before runtime use");
            config.Save();
            Require(File.ReadAllText(configPath).Contains("Enable Level System = ExceptLevel"), "save uses canonical mode name");
            mode.SetSerializedValue("Off");
            config.Reload();
            Require(mode.GetSerializedValue() == "ExceptLevel", "saved mode reloads without changing behavior");
            File.WriteAllText(configPath, "[2 - Levels]\nEnable Level System = 2\n");
            config.Reload();
            Require(mode.GetSerializedValue() == "ExceptLevel", "live numeric legacy reload normalizes");

            mode.BoxedValue = Enum.Parse(modeType, "On");
            Require(mode.GetSerializedValue() == "Full", "boxed legacy On normalizes before runtime use");
            mode.SetSerializedValue("Full");
            Character character = NewCharacter(1);
            Require((bool)Call("TryApplyLevelState", character)! && GetLevel(character) == 6 && LevelWrites == 1 &&
                    KarmaQueries == 1 && WeightQueries == 1, "Full still assigns weighted level plus Karma bonus");
            CheckSpeed(character, 1.8f, "Full uses final rolled level");
            CheckReentrantLevels(mode);
            mode.SetSerializedValue("Off");
            character = NewCharacter(3);
            Require(!(bool)Call("TryApplyLevelState", character)! && GetLevel(character) == 3 && MaxHealth == 300f &&
                    !CurrentZdo.GetBool(Key("ProcessingCompleteKey")), "Off does not initialize stats or levels");

            mode.SetSerializedValue("ExceptLevel");
            foreach (int initialLevel in new[] { 1, 3 })
            {
                character = NewCharacter(initialLevel);
                Ready = false;
                Require(!(bool)Call("TryApplyLevelState", character)! && !CurrentZdo.GetBool(Key("AppliedKey")), "wait for synchronized configuration");
                Ready = true;
                Owner = false;
                Require(!(bool)Call("TryApplyLevelState", character)! && !CurrentZdo.GetBool(Key("AppliedKey")), "non-owner cannot initialize");
                Owner = true;
                Require((bool)Call("TryApplyLevelState", character)!, "ExceptLevel initializes owner stats");
                CheckStats(character, initialLevel);
                Require(LevelWrites == 0 && KarmaQueries == 0 && WeightQueries == 0, "ExceptLevel never requests a CM level or Karma bonus");
                object?[] scale = { character, 0f };
                Require((bool)Call("TrySelectScalePerLevel", scale)! && (float)scale[1]! == 0.1f, "scale rule remains eligible");
                Require((bool)Call("AllowsModifierEffects", character)! && (bool)Call("ShouldRollModifiers", character)!, "natural spawn modifiers remain eligible");

                foreach (int externalLevel in new[] { 3, 2, 1, 1 })
                {
                    float deficit = (float)Call("CaptureStoredHealthDeficit", character)!;
                    // Model the game's SetLevel between the existing Harmony prefix/postfix.
                    LevelField.SetValue(character, externalLevel);
                    SetInt(CurrentZdo, "level", externalLevel);
                    SetMaxHealth(character, 100f * externalLevel);
                    Call("RestoreConfiguredLevel", character, externalLevel);
                    Call("RestoreStoredHealthDeficit", character, deficit);
                    CheckStats(character, externalLevel);
                }
                Require(LevelWrites == 0, "external levels adopted without recursively overriding SetLevel");
                mode.SetSerializedValue("Full");
                Require((bool)Call("TryApplyLevelState", character)!, "completed creature restores across mode change");
                CheckStats(character, 1);
                Require(LevelWrites == 0 && KarmaQueries == 0 && WeightQueries == 0, "mode change does not reroll saved creature");
                mode.SetSerializedValue("ExceptLevel");
            }

            // Keep lifecycle restrictions independent of the choice of level source.
            character = NewCharacter(1);
            for (Source = 0; Source <= 7; Source++)
            {
                mode.SetSerializedValue("Full");
                object original = Call("GetSpawnPolicy", character)!;
                mode.SetSerializedValue("ExceptLevel");
                object keptLevel = Call("GetSpawnPolicy", character)!;
                Require(original.GetType().GetFields(Instance).All(f => Equals(f.GetValue(original), f.GetValue(keptLevel))), "unchanged spawn policy: " + Source);
                Require(!(bool)Call("ShouldRollLevel", character)!, "no automatic level roll for source: " + Source);
            }
            Source = 0;
            CheckScaleModes(plugin, mode, character);
            CheckBiomePresets(plugin, entry, bind, config, mode);
            CheckBossBiomeRules(plugin, entry, bind, config);
            CheckDefaultTemplate(plugin);
            CheckSpeedState(plugin, entry, bind, config, mode);
            CheckCompanions(plugin, mode);
            character = NewCharacter(1);
            typeof(ZDO).GetField("m_prefab", Instance)!.SetValue(CurrentZdo, "FrozenKing_p2".GetStableHashCode());
            Require(!(bool)Call("TryApplyLevelState", character)! && !(bool)Call("AllowsModifierEffects", character)!, "FrozenKing phase two stays protected in ExceptLevel");
        }
        finally
        {
            field.SetValue(null, saved);
            Source = 0;
            Owner = Ready = true;
            Dungeon = Saddle = false;
            File.Delete(configPath);
        }
        System.Console.WriteLine("Level mode contracts passed: three config choices, legacy On/Vanilla/numeric/boxed values, canonical save/reload, biome preset None and existing numeric values, no-weight/no-bonus level preservation, weighted Full, disabled Off, ExceptLevel levels 1/3, sync/owner gates, health/damage/distance/scale/modifier eligibility, later level increases/decreases, missing-health preservation, no reroll, spawn policies, FrozenKing guard, native prefab sizes vs explicit overrides, default YAML. Rule inputs and native/world boundaries substituted.");
    }

    private static void CheckCompanions(Assembly plugin, ConfigEntryBase mode)
    {
        MethodInfo parse = plugin.GetType("CreatureManager.CreatureYaml", true)!.GetMethod("TryReadLevelDefinitions", Static)!;
        void Rules(string yaml)
        {
            object?[] args = { yaml, "companions", null };
            Require((bool)parse.Invoke(null, args)!, "companion YAML parses");
            Levels.GetMethod("Load", Static)!.Invoke(null, new[] { args[2] });
        }
        string rules = @"groups: {Pets: [Boar]}
Global: {healthPerLevel: 0.5, tamed: {health: 2, speed: 2}, bloodMagicSummon: {speedPerLevel: 0.25, damage: 0}}
Pets: {tamed: {health: 3, damage: 2}}
Boar: {tamed: {health: 4}}";
        try
        {
            mode.SetSerializedValue("Full");
            Rules(rules);
            Character summon = NewCharacter(1);
            Source = 3;
            SetBool(CurrentZdo, "tamed", true);
            Require((bool)Call("TryApplyLevelState", summon)! && LevelWrites == 0 && KarmaQueries == 0 &&
                WeightQueries == 0 && GetLevel(summon) == 1 && !(bool)Call("ShouldRollModifiers", summon)!,
                "Full does not roll a Blood Magic summon even when it is tamed");
            CheckSpeed(summon, 1f, "summon excludes ordinary tamed speed");
            object?[] damage = { summon, 1f };
            Require((bool)Call("TryGetDamageMultiplier", damage)! && (float)damage[1]! == 0f &&
                !(bool)Call("ReplacesVanillaLevelDamage", summon)!, "explicit zero outgoing summon damage");
            LevelField.SetValue(summon, 3);
            SetInt(CurrentZdo, "level", 3);
            Call("RestoreConfiguredLevel", summon, 3);
            CheckSpeed(summon, 1.5f, "per-star stats follow an external level change after a zero-star spawn");

            mode.SetSerializedValue("ExceptLevel");
            Character boar = NewCharacter(2);
            Call("TryApplyLevelState", boar);
            float wildMax = MaxHealth;
            Health = wildMax * 0.25f;
            SetBool(CurrentZdo, "tamed", true);
            Call("OnTamenessChanged", boar);
            Call("UpdatePendingApplications");
            Require(MaxHealth == 600f && Health == 150f && GetLevel(boar) == 2,
                "prefab pet health wins and uses ordinary per-star growth, keeping the injured fraction");
            CheckSpeed(boar, 2f, "pet inherits Global role speed");
            damage = new object?[] { boar, 0f };
            Owner = false;
            Require((bool)Call("TryGetDamageMultiplier", damage)! && (float)damage[1]! == 2f,
                "replica reads the owner's group-role damage");
            Rules("");
            Call("OnTamenessChanged", boar);
            Require(MaxHealth == 600f, "non-owner cannot change companion stats");
            Owner = true;
            Rules(rules);
            Call("TryApplyLevelState", boar);
            Require(MaxHealth == 600f && Health == 150f, "reloading an injured companion does not compound or heal");
            Rules("");
            Call("TryApplyLevelState", boar);
            Require(MaxHealth == wildMax && Health == wildMax * 0.25f && LevelWrites == 0 &&
                WeightQueries == 0 && KarmaQueries == 0, "removal restores the saved ordinary result without a roll");
            CheckSpeed(boar, 1.32f, "removal restores ordinary speed");

            Rules(rules);
            SetFloat(CurrentZdo, "CreatureManager_ReapingBaseMaxHealth", wildMax);
            SetFloat(CurrentZdo, "CreatureManager_ReapingBonusHealth", wildMax / 4f);
            ZDOExtraData.Set(CurrentZdo.m_uid, "CreatureManager_ModifierMask64".GetStableHashCode(), 1L << 22);
            MaxHealth = wildMax * 1.25f;
            Health = MaxHealth / 2f;
            Call("TryApplyLevelState", boar);
            Require(MaxHealth == 750f && Health == 375f, "taming retains the acquired Reaping growth and wound");
            Call("RestoreStoredHealthDeficit", boar, 375f);
            Require(MaxHealth == 750f && Health == 375f, "the final SetLevel health restore preserves Reaping exactly once");
            SetBool(CurrentZdo, "tamed", false);
            Call("OnTamenessChanged", boar);
            Call("UpdatePendingApplications");
            Require(MaxHealth == wildMax * 1.25f && Health == MaxHealth / 2f,
                "untaming restores wild health including the existing Reaping bonus");
        }
        finally
        {
            Rules("");
            Owner = true;
            Source = 0;
        }
        System.Console.WriteLine("Companion contracts passed: protected summon spawn, later level, exclusive roles, sparse inheritance, owner and replica stats, wounded tame, reload and rule removal.");
    }

    private static void CheckReentrantLevels(ConfigEntryBase mode)
    {
        ExercisePostfixes = true;
        RolledLevel = 1; // Together with the existing +2 Karma fixture, CM requests level 3.
        try
        {
            foreach (bool cmFirst in new[] { false, true })
            foreach (int finalLevel in new[] { 5, 2, 3 })
            {
                CmPostfixFirst = cmFirst;
                Character character = NewCharacter(1);
                VisualUpdates = ModifierRequests = 0;
                // A foreign postfix deterministically changes CM's request, then stabilizes.
                // With PoV's stored base/seed, this is the 3 -> 5 leg of the reported cycle.
                ExternalPostfix = (c, requested) =>
                {
                    if (requested == 3 && finalLevel != 3) SetLevel(c, finalLevel);
                };
                Call("TryApplyLevel", character);
                Require(LevelWrites == (finalLevel == 3 ? 1 : 2), "reentrant assignment terminates in either postfix order");
                CheckStats(character, finalLevel);
                Require(VisualUpdates == 1 && ModifierRequests == 1, "CM visuals/modifier request wait for completed managed assignment");
                Require(!(bool)Call("IsSettingManagedLevel", character)!, "managed scope released after success");

                // Later ordinary external changes must also ignore the outer stale argument.
                ExternalPostfix = null;
                SetLevel(character, 1);
                ExternalPostfix = (c, requested) => { if (requested == 3) SetLevel(c, 5); };
                SetLevel(character, 3);
                CheckStats(character, 5);
                ExternalPostfix = null;
            }

            // B's ordinary change and external spawn context must remain independent of A.
            Character other = NewCharacter(2);
            ZDO otherZdo = CurrentZdo;
            SetBool(otherZdo, Key("AppliedKey"), true);
            SetInt(otherZdo, Key("DesiredLevelKey"), 2);
            Character outer = NewCharacter(1);
            ExternalPostfix = (c, requested) =>
            {
                if (!ReferenceEquals(c, outer)) return;
                ZDO outerZdo = CurrentZdo;
                float outerMax = MaxHealth, outerHealth = Health;
                CurrentZdo = otherZdo;
                MaxHealth = 200f; Health = 190f;
                Call("BeginExplicitExternalLevelContext", "other creature callback", null);
                try { SetLevel(other, 4); }
                finally
                {
                    Call("EndExplicitExternalLevelContext");
                    CurrentZdo = outerZdo; MaxHealth = outerMax; Health = outerHealth;
                }
            };
            Call("BeginExplicitExternalLevelContext", "must not be adopted by CM", null);
            try { Call("TryApplyLevel", outer); }
            finally { Call("EndExplicitExternalLevelContext"); }
            Require(GetLevel(other) == 4 && otherZdo.GetInt(Key("DesiredLevelKey")) == 4 &&
                    otherZdo.GetString(Key("DesiredLevelSourceKey")) == "other creature callback", "another creature retains external context during CM assignment");
            Require(CurrentZdo.GetString(Key("DesiredLevelSourceKey"), "") == "", "CM completion does not consume ambient external context");
            CheckStats(outer, 3);

            Character forced = NewCharacter(1);
            ExternalPostfix = (c, requested) => { if (requested == 3) SetLevel(c, 5); };
            object?[] forcedArgs = { forced, 3, null };
            Require((bool)Call("TryApplyForcedLevel", forcedArgs)! && LevelWrites == 2, "forced CM spawn accepts completed foreign level without recursion");
            Require(CurrentZdo.GetString(Key("DesiredLevelSourceKey")) == "cm:spawn", "forced level retains its source tag");
            CheckStats(forced, 5);

            Character failed = NewCharacter(1);
            ExternalPostfix = (c, requested) =>
            {
                if (requested != 3) return;
                SetLevel(c, 5);
                throw new InvalidOperationException("foreign postfix failure");
            };
            bool threw = false;
            try { Call("TryApplyLevel", failed); }
            catch (TargetInvocationException) { threw = true; }
            Require(threw && !(bool)Call("IsSettingManagedLevel", failed)!, "exception propagates and releases scope");
            Require(CurrentZdo.GetInt(Key("DesiredLevelKey")) == 3, "failed assignment does not publish successful completion");
            ExternalPostfix = null;
            SetLevel(failed, 2);
            Require(CurrentZdo.GetInt(Key("DesiredLevelKey")) == 2, "later external change works after failed assignment");

            foreach (string modeName in new[] { "ExceptLevel", "Off" })
            {
                mode.SetSerializedValue(modeName);
                Character character = NewCharacter(1);
                ExternalPostfix = (c, requested) => { if (requested == 3) SetLevel(c, 5); };
                Call("TryApplyLevelState", character);
                SetLevel(character, 3);
                Require(LevelWrites == 2 && GetLevel(character) == 5, modeName + " allows foreign level assignment without recursive restoration");
            }
        }
        finally
        {
            ExternalPostfix = null;
            ExercisePostfixes = false;
            RolledLevel = 4;
            mode.SetSerializedValue("Full");
        }
        System.Console.WriteLine("Reentrant level contracts passed: foreign increase/decrease/no-op, both postfix orders, final stored level/stats/health deficit, deferred CM visuals/modifier request, stale outer arguments, independent second creature and spawn contexts, exception recovery, ExceptLevel/Off. Compiled CM methods executed; foreign postfix and Unity/world boundaries substituted.");
    }

    private static void CheckScaleModes(Assembly plugin, ConfigEntryBase mode, Character character)
    {
        LevelEffects effects = Uninitialized<LevelEffects>();
        Type stateType = plugin.GetType("CreatureManager.CreatureLevelEffectsState", true)!;
        object state = FormatterServices.GetUninitializedObject(stateType);
        Vector3 original = new(2f, 3f, 4f);
        stateType.GetProperty("OriginalLocalScale", Instance)!.SetValue(state, original);
        PropertyInfo scaleRule = Rule.GetType().GetProperty("ScalePerLevel")!;
        foreach (string modeName in new[] { "ExceptLevel", "Full" })
        {
            mode.SetSerializedValue(modeName);
            effects.m_levelSetups = new List<LevelEffects.LevelSetup>
            {
                new() { m_scale = 1.23f }, new() { m_scale = 1.7f }
            };
            scaleRule.SetValue(Rule, null);
            foreach (bool restricted in new[] { false, true })
            {
                // Native sizes bypass CM's dungeon and saddle-size restrictions in both modes.
                Dungeon = Saddle = restricted;
                LocalScale = original;
                ScaleWrites = 0;
                Call("ApplyLevelEffectsScale", effects, state, character, 1);
                Require(ScaleWrites == 0 && LocalScale == original, modeName + ": native level one is untouched");
                Call("ApplyLevelEffectsScale", effects, state, character, 2);
                Require(LocalScale == Vector3.one * 1.23f, modeName + ": native setup uses absolute scale, not original-scale multiplication");
                Call("ApplyLevelEffectsScale", effects, state, character, 3);
                Call("ApplyLevelEffectsScale", effects, state, character, 3);
                Require(LocalScale == Vector3.one * 1.7f, modeName + ": native size follows each setup and never compounds");
                int writes = ScaleWrites;
                Call("ApplyLevelEffectsScale", effects, state, character, 4);
                Call("ApplyLevelEffectsScale", effects, state, character, 1);
                Require(ScaleWrites == writes && LocalScale == Vector3.one * 1.7f, modeName + ": native unsupported/level-one calls leave current size alone");
            }

            Dungeon = Saddle = false;
            scaleRule.SetValue(Rule, 0f);
            Call("ApplyLevelEffectsScale", effects, state, character, 3);
            Require(LocalScale == original, modeName + ": explicit zero is not a native-size fallback");
            scaleRule.SetValue(Rule, 0.1f);
            Call("ApplyLevelEffectsScale", effects, state, character, 3);
            Require(LocalScale == original * 1.2f, modeName + ": explicit scale uses captured base after native-size application");
            Dungeon = true;
            Call("ApplyLevelEffectsScale", effects, state, character, 3);
            Require(LocalScale == original, modeName + ": explicit scale retains dungeon restriction");
            Dungeon = false;
            Saddle = true; // The unset saddle config acts as Off, matching production's existing gate.
            Call("ApplyLevelEffectsScale", effects, state, character, 3);
            Require(LocalScale == original, modeName + ": explicit scale retains saddle restriction");
            Saddle = false;

            scaleRule.SetValue(Rule, null);
            Call("ApplyLevelEffectsScale", effects, state, character, 3);
            Require(LocalScale == Vector3.one * 1.7f, modeName + ": removing an explicit rule restores the native supported-level size");
            LocalScale = original;
            ScaleWrites = 0;
            effects.m_levelSetups.Clear();
            Call("ApplyLevelEffectsScale", effects, state, character, 3);
            Call("ApplyCharacterScaleFallback", character, 3);
            Require(ScaleWrites == 0 && LocalScale == original, modeName + ": missing prefab setups leave size alone without creating a root scale component");
        }
        mode.SetSerializedValue("ExceptLevel");
        scaleRule.SetValue(Rule, 0.1f);
    }

    private static void CheckBiomePresets(Assembly plugin, Type entry, MethodInfo bind, ConfigFile config, ConfigEntryBase mode)
    {
        FieldInfo field = entry.GetField("BiomeLevelPreset", Static)!;
        object? saved = field.GetValue(null);
        Type presetType = field.FieldType.GetGenericArguments()[0];
        var preset = (ConfigEntryBase)bind.MakeGenericMethod(presetType).Invoke(config,
            new[] { "2 - Levels", "Biome Level Preset", Enum.Parse(presetType, "Easy"), (object)new ConfigDescription("") })!;
        Type domain = plugin.GetType("CreatureManager.CreatureDomainManager", true)!;
        MethodInfo load = Copy(domain.GetMethod("LoadLevelPresetDefinitions", Static)!);
        field.SetValue(null, preset);
        try
        {
            Require(preset.GetSerializedValue() == "Easy", "preset default remains Easy");
            string[] names = { "Easy", "Normal", "Hard", "VeryHard", "None" };
            for (int i = 0; i < names.Length; i++)
            {
                preset.SetSerializedValue(i.ToString());
                Require(preset.GetSerializedValue() == names[i], "stable preset numeric config: " + names[i]);
                var definitions = ((IEnumerable)load.Invoke(null, Array.Empty<object>())!).Cast<object>().ToArray();
                Require(definitions.Length == (names[i] == "None" ? 0 : 9), "loaded biome definitions: " + names[i]);
                Require(definitions.All(d => (bool)d.GetType().GetProperty("IsPreset")!.GetValue(d)!), "built-in definitions retain preset identity");
            }
            config.Save();
            preset.SetSerializedValue("Easy");
            config.Reload();
            Require(preset.GetSerializedValue() == "None" && !((IEnumerable)load.Invoke(null, Array.Empty<object>())!).Cast<object>().Any(),
                "None survives save and live reload without restoring Easy weights");

            mode.SetSerializedValue("Full");
            HasLevelWeights = false;
            KarmaLevelBonus = 0;
            Character character = NewCharacter(3);
            Require((bool)Call("TryApplyLevelState", character)! && GetLevel(character) == 3 && LevelWrites == 0 &&
                    MaxHealth > 300f, "Full without weights or bonus retains game level while applying stats");
            KarmaLevelBonus = 2;
            character = NewCharacter(5);
            Require((bool)Call("TryApplyLevelState", character)! && GetLevel(character) == 3 && LevelWrites == 1,
                "None does not disable existing base-one plus Karma fallback policy");
            HasLevelWeights = true;
            character = NewCharacter(1);
            Require((bool)Call("TryApplyLevelState", character)! && GetLevel(character) == RolledLevel + 2,
                "Full with None still consumes supplied level weights and bonuses");
        }
        finally
        {
            field.SetValue(null, saved);
            HasLevelWeights = true;
            KarmaLevelBonus = 2;
            mode.SetSerializedValue("ExceptLevel");
        }
    }

    private static void CheckBossBiomeRules(Assembly plugin, Type entry, MethodInfo bind, ConfigFile config)
    {
        FieldInfo toggleField = entry.GetField("BossesFollowBiomeLevelPreset", Static)!;
        FieldInfo presetField = entry.GetField("BiomeLevelPreset", Static)!;
        FieldInfo definitionsField = Levels.GetField("ActiveDefinitions", Static)!;
        FieldInfo leadersField = Levels.GetField("EnforcerModifierRules", Static)!;
        object savedLeaders = leadersField.GetValue(null)!;
        object? savedToggle = toggleField.GetValue(null), savedPreset = presetField.GetValue(null);
        object savedDefinitions = definitionsField.GetValue(null)!;
        ConfigEntryBase Bind(FieldInfo field, string value) => (ConfigEntryBase)bind
            .MakeGenericMethod(field.FieldType.GetGenericArguments()[0]).Invoke(config,
                new[] { "boss fixture", field.Name, Enum.Parse(field.FieldType.GetGenericArguments()[0], value),
                    (object)new ConfigDescription("") })!;
        ConfigEntryBase toggle = Bind(toggleField, "On"), preset = Bind(presetField, "Easy");
        toggleField.SetValue(null, toggle);
        presetField.SetValue(null, preset);
        Type definition = plugin.GetType("CreatureManager.LevelDefinition", true)!;
        Type context = Levels.GetNestedType("LevelRuleContext", BindingFlags.NonPublic)!;
        Type scope = Levels.GetNestedType("LevelRuleScope", BindingFlags.NonPublic)!;
        object full = Enum.Parse(scope, "Full");
        Character character = Uninitialized<Character>();
        MethodInfo parse = plugin.GetType("CreatureManager.CreatureYaml", true)!.GetMethod("TryReadLevelDefinitions", Static)!;
        MethodInfo load = Copy(plugin.GetType("CreatureManager.CreatureDomainManager", true)!.GetMethod("LoadLevelPresetDefinitions", Static)!);
        var copies = new Dictionary<MethodInfo, MethodInfo>();

        // Unlike the lifecycle fixtures, these copies keep the real parser, matcher,
        // selectors and cache. Substitute scene/frame/object APIs and optional EWD lookup.
        MethodInfo CopySelection(MethodInfo source)
        {
            if (copies.TryGetValue(source, out MethodInfo result)) return result;
            using var copy = new DynamicMethodDefinition(source);
            typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
            copy.OwnerType = typeof(LevelModeContracts);
            foreach (var instruction in copy.Definition.Body.Instructions.ToArray())
            {
                if (!(instruction.Operand is MethodReference method)) continue;
                string type = method.DeclaringType.FullName;
                string? boundary = type == context.FullName!.Replace('+', '/') && method.Name == "From" ? nameof(GetRuleContext)
                    : type == "UnityEngine.Time" && method.Name == "get_frameCount" ? nameof(RuleFrame)
                    : type == "CreatureManager.CreatureKarmaManager" && method.Name == "TryResolveExpandWorldDataBiome" ? nameof(NoExternalBiome)
                    : type == "CreatureManager.CreatureKarmaManager" && method.Name == "TryGetBiomeDisplayName" ? nameof(NoBiomeDisplayName)
                    : type == "UnityEngine.Object" && method.Name == "op_Equality" ? nameof(SameObject) : null;
                MethodInfo? replacement = boundary == null ? null : typeof(LevelModeContracts).GetMethod(boundary, Static);
                if (replacement == null && (type == Levels.FullName ||
                    type == "CreatureManager.CreatureKarmaManager" && method.Name == "TryResolveBiomeName"))
                    replacement = CopySelection((MethodInfo)method.ResolveReflection());
                if (replacement == null) continue;
                instruction.OpCode = Mono.Cecil.Cil.OpCodes.Call;
                instruction.Operand = copy.Definition.Module.ImportReference(replacement);
                if (boundary == nameof(GetRuleContext))
                    copy.Definition.Body.GetILProcessor().InsertAfter(instruction,
                        Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Unbox_Any, copy.Definition.Module.ImportReference(context)));
            }
            return copies[source] = copy.Generate();
        }
        object? Select(string name, params object?[] args) => CopySelection(Levels.GetMethod(name, Static)!).Invoke(null, args);
        void SetContext(bool boss, bool enforcer)
        {
            RuleContext = Activator.CreateInstance(context, Instance, null,
                new object[] { "Bonemass", Heightmap.Biome.Swamp, 0f, boss, enforcer }, null)!;
            Levels.GetMethod("InvalidateRuleSearchCache", Static)!.Invoke(null, null);
        }
        void Rules(string yaml, bool boss = true, bool enforcer = false)
        {
            object?[] args = { yaml, "boss biome selection fixture", null };
            Require((bool)parse.Invoke(null, args)!, "boss selection YAML parses");
            object[] rules = ((IEnumerable)load.Invoke(null, Array.Empty<object>())!).Cast<object>()
                .Concat(((IEnumerable)args[2]!).Cast<object>()).ToArray();
            Array active = Array.CreateInstance(definition, rules.Length);
            for (int i = 0; i < rules.Length; i++) active.SetValue(rules[i], i);
            definitionsField.SetValue(null, active);
            SetContext(boss, enforcer);
        }
        void Weights(string label, params float[] expected)
        {
            object?[] args = { character, null };
            bool found = (bool)Select("TrySelectLevelWeights", args)!;
            Require(found == (expected.Length > 0) && ((IEnumerable<float>)args[1]!).SequenceEqual(expected), label);
        }
        try
        {
            const string biome = "Swamp:\n  level: [100]\n  health: 9\n  damage: 9\n  speed: 9\n  scalePerLevel: 9\n  distanceScaling: [1, 1, 100, 0]\n";
            const string global = "Global:\n  level: [0, 100]\n";
            Rules(biome);
            Weights("boss biome YAML overrides Easy preset", 100);
            foreach (string property in new[] { "Health", "Damage", "Speed", "ScalePerLevel" })
            {
                RuleFloatProperty = definition.GetProperty(property)!;
                Delegate selector = typeof(LevelModeContracts).GetMethod(nameof(ReadRuleFloat), Static)!
                    .MakeGenericMethod(definition).CreateDelegate(typeof(Func<,>).MakeGenericType(definition, typeof(float?)));
                object?[] args = { character, selector, 0f, full };
                Require(!(bool)Select("TrySelectFloatValue", args)!, "same-frame boss excludes shared biome " + property);
                Weights("level selection survives a different cached scope", 100);
            }
            object?[] distance = { character, 0, 0f, full };
            Require(!(bool)Select("TrySelectDistanceScalingMultiplier", distance)!, "boss excludes shared biome distance scaling");
            object search = Select("GetRuleSearch", character, full)!;
            Require(((IDictionary)Select("GetEffectiveModifierDefinitions", search)!).Count == 0,
                "same-frame boss excludes shared biome modifiers");
            Weights("level weights survive modifier cache lookup", 100);
            Rules("Boss:\n  health: 2\n" + biome);
            Weights("a Boss stat rule does not block biome level fallback", 100);
            Rules("Swamp:\n  health: 9\n");
            Weights("missing biome level keeps built-in preset", 70, 25, 5);
            preset.SetSerializedValue("None");
            Rules(biome);
            Weights("explicit biome level works with preset None", 100);
            Rules(global + "Meadows:\n  level: [100]\n");
            Weights("unmatched boss never falls back to Global");

            foreach (string option in new[] { "On", "Off" })
            {
                toggle.SetSerializedValue(option);
                preset.SetSerializedValue("Easy");
                Rules(global + biome);
                Weights("biome fallback toggle " + option, option == "On" ? new[] { 100f } : Array.Empty<float>());
                Rules("Boss:\n  level: [0, 100]\n" + biome);
                Weights("Boss level takes priority with toggle " + option, 0, 100);
                Rules("Boss:\n  level: [0, 100]\n  Swamp:\n    level: [0, 0, 100]\n" + biome);
                Weights("nested Boss biome remains explicit with toggle " + option, 0, 0, 100);
                Rules("groups:\n  Group: [Bonemass]\nBoss:\n  level: [0, 100]\nGroup:\n  level: [0, 0, 100]\n" + biome);
                Weights("group level outranks Boss with toggle " + option, 0, 0, 100);
                Rules("groups:\n  Group: [Bonemass]\nGroup:\n  level: [0, 100]\nBonemass:\n  level: [0, 0, 0, 100]\n" + biome);
                Weights("prefab level outranks group with toggle " + option, 0, 0, 0, 100);
            }
            Rules("");
            Weights("Off also excludes the built-in boss preset");
            Rules(global + biome, boss: false);
            Weights("ordinary creature ignores boss toggle", 100);
            Rules(global + biome, enforcer: true);
            Weights("boss-flagged Enforcer ignores boss toggle", 100);
            preset.SetSerializedValue("None");
            Rules(global, enforcer: true);
            Weights("Enforcer still uses Global fallback", 0, 100);

            // Exercise the same selectors before and after real Load splits ordinary and leader rules.
            string modifierYaml = @"Global: {modifiers: {fire: 8}}
Boss: {modifiers: {vortex: 20}}
Enforcer: {modifiers: {fire: 25, frost: 10}}
Swamp: {modifiers: {swift: 100}, enforcer: {modifiers: {fire: 30}}}
Bonemass:
  enforcer: {modifiers: {fire: '40, 0.6'}}
  Swamp: {enforcer: {modifiers: {fire: 50}}}";
            object?[] parsed = { modifierYaml, "modifier.yml", null, null, true };
            Require((bool)parse.DeclaringType!.GetMethod("TryReadRuleFile", Static)!.Invoke(null, parsed)!, "parse modifier selectors");
            Levels.GetMethod("Load", Static)!.Invoke(null, new[] { parsed[2] });
            SetContext(boss: true, enforcer: false);
            var bossValues = (IDictionary)Select("GetEffectiveModifierDefinitions", Select("GetRuleSearch", character, full))!;
            Require(bossValues.Count == 1 && bossValues.Contains("vortex"), "ordinary boss excludes global and leader tables");
            SetContext(boss: false, enforcer: false);
            object ordinary = Select("GetRuleSearch", character, full)!;
            var baseValues = (IDictionary)Select("GetEffectiveModifierDefinitions", ordinary)!;
            object fire = baseValues["fire"]!;
            float? Chance(object value) => (float?)value.GetType().GetProperty("Chance")!.GetValue(value);
            Require(Chance(fire) == 8 && baseValues.Count == 2 && baseValues.Contains("swift"), "ordinary modifier path excludes every leader override");
            SetContext(boss: false, enforcer: true);
            var overlay = (IDictionary)Activator.CreateInstance(baseValues.GetType())!;
            object?[] overlayArgs = { character, overlay, false };
            Select("OverlayEnforcerModifiers", overlayArgs);
            fire = overlay["fire"]!;
            Require(Chance(fire) == 50 && (float?)fire.GetType().GetProperty("Power")!.GetValue(fire) == 0.6f &&
                    Chance(overlay["frost"]!) == 10 && !(bool)overlayArgs[2]!, "common, biome, prefab and nested leader rules overlay individual fields");
            parsed[0] = modifierYaml.Replace("modifiers: {fire: '40, 0.6'}", "modifiers: []");
            Require((bool)parse.DeclaringType.GetMethod("TryReadRuleFile", Static)!.Invoke(null, parsed)!, "parse leader clear");
            Levels.GetMethod("Load", Static)!.Invoke(null, new[] { parsed[2] });
            Select("OverlayEnforcerModifiers", overlayArgs);
            Require(overlay.Count == 1 && Chance(overlay["fire"]!) == 50 && (bool)overlayArgs[2]!,
                "leader clear blocks fallback but a more specific rule can restore one effect");

            IDictionary OrdinaryModifiers(string yaml)
            {
                parsed[0] = yaml;
                Require((bool)parse.DeclaringType.GetMethod("TryReadRuleFile", Static)!.Invoke(null, parsed)!, "parse ordinary modifier inheritance");
                Levels.GetMethod("Load", Static)!.Invoke(null, new[] { parsed[2] });
                SetContext(boss: false, enforcer: false);
                return (IDictionary)Select("GetEffectiveModifierDefinitions", Select("GetRuleSearch", character, full))!;
            }
            float? Power(object value) => (float?)value.GetType().GetProperty("Power")!.GetValue(value);
            int ReflectionCap(bool boss = false, bool enforcer = false)
            {
                SetContext(boss, enforcer);
                return (int)Select("SelectReflectionDamageCap", RuleContext, full, enforcer)!;
            }
            const string reflectionRules = @"Global: {modifiers: {reflection: '5, 0.1, 0.5, 12'}}
Boss: {modifiers: {reflection: '10, 0.1, 0.5, 40'}}
Swamp: {modifiers: {reflection: '5, 0.1, 0.5, 18'}}
Bonemass: {modifiers: {reflection: '20, 0.2'}}
Enforcer: {modifiers: {reflection: '10, 0.1, 0.5, 0'}}";
            var merged = OrdinaryModifiers(reflectionRules);
            Require(ReflectionCap() == 18 && (int?)merged["reflection"]!.GetType().GetProperty("ReflectionDamageCap")!
                .GetValue(merged["reflection"]) == 18, "partial prefab inherits the same biome cap for rules and compendium");
            Require(ReflectionCap(boss: true) == 40 && ReflectionCap(boss: true, enforcer: true) == 0,
                "ordinary boss and boss-flagged leader resolve independent caps");
            OrdinaryModifiers(reflectionRules.Replace("Enforcer: {modifiers: {reflection: '10, 0.1, 0.5, 0'}}",
                "Enforcer: {modifiers: {reflection: 10}}"));
            Require(ReflectionCap(enforcer: true) == 18, "partial leader rule inherits ordinary cap");
            OrdinaryModifiers(reflectionRules.Replace("Bonemass: {modifiers: {reflection: '20, 0.2'}}",
                "Bonemass: {modifiers: [], enforcer: {modifiers: []}}"));
            Require(ReflectionCap() == 25 && ReflectionCap(enforcer: true) == 25, "explicit clears restore fallback cap");
            const string inheritedModifiers = "Global: {modifiers: {fire: '8, 0.2', frost: 7}}\n";
            var inherited = OrdinaryModifiers(inheritedModifiers + "Swamp: {modifiers: {fire: 20}}\nBonemass: {modifiers: {}}\n");
            Require(inherited.Count == 2 && Chance(inherited["fire"]!) == 20 && Power(inherited["fire"]!) == 0.2f &&
                    Chance(inherited["frost"]!) == 7, "partial fields and empty maps inherit independently");
            Require(ReferenceEquals(inherited, Select("GetEffectiveModifierDefinitions", Select("GetRuleSearch", character, full))),
                "same rule search reuses its resolved modifier table");
            inherited["fire"]!.GetType().GetProperty("Power")!.SetValue(inherited["fire"], 9f);
            SetContext(boss: false, enforcer: false);
            var fresh = (IDictionary)Select("GetEffectiveModifierDefinitions", Select("GetRuleSearch", character, full))!;
            Require(Power(fresh["fire"]!) == 0.2f, "resolved modifier mutation cannot alter source rules");
            var cleared = OrdinaryModifiers(inheritedModifiers + "Swamp: {modifiers: []}\nBonemass: {modifiers: {fire: 40}}\n");
            Require(cleared.Count == 1 && Chance(cleared["fire"]!) == 40 && Power(cleared["fire"]!) == null,
                "ordinary clear blocks lower fields while a more specific rule restores only explicit fields");
            Require(OrdinaryModifiers(inheritedModifiers + "Bonemass: {modifiers: []}\n").Count == 0,
                "highest priority clear removes all inherited modifiers");
            var disabled = OrdinaryModifiers(inheritedModifiers + "Bonemass: {modifiers: {fire: 0}}\n");
            Require(disabled.Count == 2 && Chance(disabled["fire"]!) == 0 && Power(disabled["fire"]!) == 0.2f,
                "zero chance disables an inherited modifier without removing its other fields");
        }
        finally
        {
            toggleField.SetValue(null, savedToggle);
            presetField.SetValue(null, savedPreset);
            definitionsField.SetValue(null, savedDefinitions);
            leadersField.SetValue(null, savedLeaders);
            Levels.GetMethod("InvalidateRuleSearchCache", Static)!.Invoke(null, null);
            RuleContext = null!;
        }
        System.Console.WriteLine("Boss biome rules passed: parsed YAML, Easy/None, On/Off, field fallback, Boss/nested biome/group/prefab precedence, Global exclusion, ordinary/Enforcer policy, same-frame level/stat/distance/modifier cache separation. Scene context and optional EWD lookup substituted; real selection logic retained.");
    }

    private static object RuleContext = null!;
    private static PropertyInfo RuleFloatProperty = null!;
    private static object GetRuleContext(Character character) => RuleContext;
    private static int RuleFrame() => 42;
    private static bool NoExternalBiome(string name, out Heightmap.Biome biome) { biome = Heightmap.Biome.None; return false; }
    private static bool NoBiomeDisplayName(Heightmap.Biome biome, out string name) { name = ""; return false; }
    private static float? ReadRuleFloat<T>(T rule) => (float?)RuleFloatProperty.GetValue(rule);

    private static void CheckDefaultTemplate(Assembly plugin)
    {
        Type domain = plugin.GetType("CreatureManager.CreatureDomainManager", true)!;
        string yaml = (string)Copy(domain.GetMethod("BuildDefaultLevelOverrideYaml", Static)!).Invoke(null, Array.Empty<object>())!;
        Type parser = plugin.GetType("CreatureManager.CreatureYaml", true)!;
        object?[] args = { yaml, "level-mode default template", null };
        Require((bool)parser.GetMethod("TryReadLevelDefinitions", Static)!.Invoke(null, args)!, "generated default YAML parses");
        object[] rules = ((IEnumerable)args[2]!).Cast<object>().ToArray();
        object global = rules.Single(r => (string)r.GetType().GetProperty("Target")!.GetValue(r)! == "Global");
        object boss = rules.Single(r => (string)r.GetType().GetProperty("Target")!.GetValue(r)! == "Boss");
        Require(global.GetType().GetProperty("Level")!.GetValue(global) == null &&
                boss.GetType().GetProperty("Level")!.GetValue(boss) == null, "new defaults omit Global and Boss level weights");
        Require(global.GetType().GetProperty("ScalePerLevel")!.GetValue(global) == null &&
                (float)global.GetType().GetProperty("DamagePerLevel")!.GetValue(global)! == 0.25f, "Global omits scale and keeps 0.25 damage growth");
        Require((float)boss.GetType().GetProperty("ScalePerLevel")!.GetValue(boss)! == 0.1f &&
                (float)boss.GetType().GetProperty("DamagePerLevel")!.GetValue(boss)! == 0.1f, "Boss defaults stay unchanged");
        foreach (object rule in new[] { global, boss })
            Require(rule.GetType().GetProperty("Speed")!.GetValue(rule) == null &&
                    rule.GetType().GetProperty("SpeedPerLevel")!.GetValue(rule) == null,
                "new defaults leave speed as neutral commented examples");
        args = new object?[] { "Global:\n  level: [80, 20]\n", "existing explicit Global weights", null };
        Require((bool)parser.GetMethod("TryReadLevelDefinitions", Static)!.Invoke(null, args)!, "existing explicit Global weights remain valid");
        object explicitGlobal = ((IEnumerable)args[2]!).Cast<object>().Single();
        Require(((IEnumerable<float>)explicitGlobal.GetType().GetProperty("Level")!.GetValue(explicitGlobal)!).SequenceEqual(new[] { 80f, 20f }),
            "explicit Global weights are preserved independently of the new default");
    }

    private static void CheckStats(Character character, int level)
    {
        Require(GetLevel(character) == level && CurrentZdo.GetInt(Key("DesiredLevelKey")) == level, "game level retained and tracked");
        Require(Math.Abs(MaxHealth - 300f * (1f + (level - 1) * 0.5f)) < 0.001f && Math.Abs(MaxHealth - Health - 10f) < 0.001f,
            "actual-level health/distance scaling without healing or compounding");
        object?[] damage = { character, 0f };
        Require((bool)Call("TryGetDamageMultiplier", damage)! && Math.Abs((float)damage[1]! - 3.75f * (1f + (level - 1) * 0.25f)) < 0.001f &&
                (bool)Call("ReplacesVanillaLevelDamage", character)!, "actual-level damage/distance scaling and replacement flag");
        CheckSpeed(character, 1.2f * (1f + (level - 1) * 0.1f), "actual-level speed without distance scaling or compounding");
    }

    private static void CheckSpeed(Character character, float expected, string label) =>
        Require(Math.Abs((float)Call("GetSpeedMultiplier", character)! - expected) < 0.0001f, label);

    private static void CheckSpeedState(Assembly plugin, Type entry, MethodInfo bind, ConfigFile config, ConfigEntryBase mode)
    {
        PropertyInfo speed = Rule.GetType().GetProperty("Speed")!;
        PropertyInfo perLevel = Rule.GetType().GetProperty("SpeedPerLevel")!;
        FieldInfo modifiers = entry.GetField("EnableGlobalModifiers", Static)!;
        object? savedModifiers = modifiers.GetValue(null);
        Type limitType = modifiers.FieldType.GetGenericArguments()[0];
        object disabled = bind.MakeGenericMethod(limitType).Invoke(config,
            new[] { "fixture", "modifiers", Enum.Parse(limitType, "Off"), (object)new ConfigDescription("") })!;
        string key = Key("SpeedMultiplierKey");
        try
        {
            mode.SetSerializedValue("ExceptLevel");
            modifiers.SetValue(null, disabled);
            foreach (var example in new (float? Speed, float? PerLevel, float Expected)[]
                     { (null, null, 1f), (0.8f, null, 0.8f), (null, 0.1f, 1.2f), (1.2f, 0f, 1.2f), (1.2f, 0.1f, 1.44f) })
            {
                speed.SetValue(Rule, example.Speed);
                perLevel.SetValue(Rule, example.PerLevel);
                Character sample = NewCharacter(3);
                Owner = false;
                Require(!(bool)Call("TryApplyLevelState", sample)! && float.IsNaN(CurrentZdo.GetFloat(key, float.NaN)),
                    "non-owner never writes a speed value");
                Owner = true;
                Require((bool)Call("TryApplyLevelState", sample)!, "owner initializes speed");
                Require(!(bool)Call("AllowsModifierEffects", sample)!, "fixture really disables modifiers");
                CheckSpeed(sample, example.Expected, "speed works independently of modifiers and field omission");
                if (example.Expected == 1f)
                    Require(float.IsNaN(CurrentZdo.GetFloat(key, float.NaN)), "neutral omission adds no saved speed key");
                Owner = false;
                CheckSpeed(sample, example.Expected, "replica reads the saved owner's speed");
                Owner = true;
                mode.SetSerializedValue("Off");
                CheckSpeed(sample, 1f, "Off gates stored speed without destroying it");
                mode.SetSerializedValue("ExceptLevel");
                CheckSpeed(sample, example.Expected, "reenabling keeps stored speed");
            }

            Character old = NewCharacter(3);
            SetBool(CurrentZdo, Key("ProcessingCompleteKey"), true);
            Require((bool)Call("TryApplyLevelState", old)!, "completed older creature restores");
            CheckSpeed(old, 1f, "older completed creature does not silently acquire new speed rules");
            Require(float.IsNaN(CurrentZdo.GetFloat(key, float.NaN)), "older save is not rewritten");

            Character original = NewCharacter(3);
            Call("TryApplyLevelState", original);
            ZDO savedZdo = CurrentZdo;
            speed.SetValue(Rule, 3f);
            perLevel.SetValue(Rule, 0.2f);
            Call("TryApplyLevelState", original);
            CheckSpeed(original, 1.44f, "completed processing does not reselect updated YAML");
            Character restored = NewCharacter(3);
            CurrentZdo = savedZdo;
            ZNetView view = (ZNetView)typeof(Character).GetField("m_nview", Instance)!.GetValue(restored)!;
            typeof(ZNetView).GetField("m_zdo", Instance)!.SetValue(view, savedZdo);
            Owner = false;
            CheckSpeed(restored, 1.44f, "new instance restores speed from the same ZDO");
            Owner = true;
            Call("TryApplyLevelState", restored);
            CheckSpeed(restored, 1.44f, "ownership transfer does not compound saved speed");
            LevelField.SetValue(restored, 4);
            SetInt(CurrentZdo, "level", 4);
            Call("RestoreConfiguredLevel", restored, 4);
            CheckSpeed(restored, 4.8f, "supported later level change selects current rules");
            speed.SetValue(Rule, null);
            perLevel.SetValue(Rule, null);
            LevelField.SetValue(restored, 2);
            SetInt(CurrentZdo, "level", 2);
            Call("RestoreConfiguredLevel", restored, 2);
            CheckSpeed(restored, 1f, "later level change clears removed speed rules");

            foreach (int source in new[] { 6, 7 })
            {
                Character parent = NewCharacter(3);
                SetFloat(CurrentZdo, key, 0.75f);
                Character child = NewCharacter(3);
                Source = source;
                Call("InheritLevelRuntimeState", parent, child, CurrentZdo);
                Call("TryApplyLevelState", child);
                CheckSpeed(child, 0.75f, "growth/tamed restore uses inherited speed despite absent stat scope");
            }

            Character creature = NewCharacter(3);
            foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                SetFloat(CurrentZdo, key, invalid);
                CheckSpeed(creature, 1f, "invalid persisted multiplier is neutral");
            }
            speed.SetValue(Rule, float.MaxValue);
            perLevel.SetValue(Rule, 1f);
            Call("StoreSpeedMultiplier", creature, CurrentZdo);
            CheckSpeed(creature, 1f, "finite inputs that overflow do not enter movement");
            SetFloat(CurrentZdo, key, 5f);
            typeof(ZDO).GetField("m_prefab", Instance)!.SetValue(CurrentZdo, "FrozenKing_p2".GetStableHashCode());
            CheckSpeed(creature, 1f, "FrozenKing phase two ignores even a saved speed override");
            CheckMovementScope(plugin);
        }
        finally
        {
            speed.SetValue(Rule, 1.2f);
            perLevel.SetValue(Rule, 0.1f);
            modifiers.SetValue(null, savedModifiers);
            Source = 0;
            Owner = true;
        }
        System.Console.WriteLine("Speed contracts passed: optional fields, slowdown, zero star-growth, no distance multiplier, modifier Off, level Off/ExceptLevel/Full, owner writes/replica reads, old saves, reload/ownership persistence, level changes/removal, growth/restore, invalid and overflow guards, FrozenKing, Swift scope composition. Unity/network boundaries substituted.");
    }

    private static void CheckMovementScope(Assembly plugin)
    {
        Type movement = plugin.GetType("CreatureManager.CreatureManagerSwiftMovementPatch", true)!;
        CheckSwimTranspiler(movement);
        MethodInfo prefix = Copy(movement.GetMethod("Prefix", Static)!);
        MethodInfo finalizer = movement.GetMethod("Finalizer", Static)!;
        MethodInfo apply = movement.GetMethod("ApplyMovementFactor", Static)!;
        FieldInfo active = movement.GetField("_activeMovementFactor", Static)!;
        object saved = active.GetValue(null)!;
        Character creature = NewCharacter(1);
        creature.m_runSpeed = 10f;
        SetFloat(CurrentZdo, Key("SpeedMultiplierKey"), 1.2f);
        try
        {
            active.SetValue(null, 1f);
            SwiftFactor = 1.5f;
            object[] outer = { creature, 0f };
            prefix.Invoke(null, outer);
            Require(Math.Abs((float)apply.Invoke(null, new object[] { 10f })! - 18f) < 0.0001f, "Swift multiplies level speed");
            SwiftFactor = 1f;
            SetFloat(CurrentZdo, Key("SpeedMultiplierKey"), 0.5f);
            object[] inner = { creature, 0f };
            prefix.Invoke(null, inner);
            Require((float)apply.Invoke(null, new object[] { 10f })! == 5f, "nested movement uses its own slowdown");
            var exception = new InvalidOperationException("fixture");
            Require(ReferenceEquals(finalizer.Invoke(null, new[] { (object)exception, inner[1] }), exception), "finalizer preserves exception");
            Require(Math.Abs((float)apply.Invoke(null, new object[] { 10f })! - 18f) < 0.0001f, "nested failure restores outer factor");
            finalizer.Invoke(null, new object?[] { null, outer[1] });
            Require((float)apply.Invoke(null, new object[] { 10f })! == 10f && creature.m_runSpeed == 10f,
                "scope restores neutral factor and never mutates original speed fields");
            SwiftFactor = 2f;
            SetFloat(CurrentZdo, Key("SpeedMultiplierKey"), float.MaxValue);
            prefix.Invoke(null, outer);
            Require((float)apply.Invoke(null, new object[] { 10f })! == 10f, "combined overflow is neutral");
            finalizer.Invoke(null, new object?[] { null, outer[1] });
            SwiftFactor = 1f;
            prefix.Invoke(null, outer);
            Require((float)apply.Invoke(null, new object[] { 10f })! == 10f, "finite factor cannot overflow a movement field");
            finalizer.Invoke(null, new object?[] { null, outer[1] });
        }
        finally
        {
            active.SetValue(null, saved);
            SwiftFactor = 1f;
        }
    }

    private static void CheckSwimTranspiler(Type movement)
    {
        MethodInfo target = typeof(Character).GetMethod("UpdateSwimming", Instance)!;
        FieldInfo speed = typeof(Character).GetField(nameof(Character.m_swimSpeed), Instance)!;
        MethodInfo patch = movement.GetMethod("Transpiler", Static)!;
        MethodInfo factor = movement.GetMethod("ApplyMovementFactor", Static)!;
        List<CodeInstruction> Input() => PatchProcessor.GetOriginalInstructions(target);
        List<CodeInstruction> Apply(List<CodeInstruction> input) =>
            ((IEnumerable<CodeInstruction>)patch.Invoke(null, new object[] { input, target })!).ToList();

        var stock = Apply(Input());
        int source = stock.FindIndex(c => c.LoadsField(speed));
        int factors = stock.Count(c => c.Calls(factor));
        Require(source >= 0 && stock[source + 1].Calls(factor) && factors >= 3,
            "swim speed, acceleration and turn are scaled");
        Require(Apply(stock).SequenceEqual(stock), "reapplying the movement transpiler does not stack factors");

        string? path = Environment.GetEnvironmentVariable("CREATUREMANAGER_IMPACTFULSKILLS_DLL");
        if (string.IsNullOrWhiteSpace(path)) return;
        // Resolving ImpactfulSkills.ValConfig's field tokens also loads its Jotunn types.
        string? jotunn = Environment.GetEnvironmentVariable("CREATUREMANAGER_JOTUNN_DLL");
        if (!string.IsNullOrWhiteSpace(jotunn)) Assembly.LoadFrom(jotunn);
        Assembly skills = Assembly.LoadFrom(path);
        MethodInfo foreign = skills.GetType("ImpactfulSkills.patches.Swimming+SwimmingSpeedPatch", true)!
            .GetMethod("Transpiler", Static)!;
        List<CodeInstruction> Replace(List<CodeInstruction> input) =>
            ((IEnumerable<CodeInstruction>)foreign.Invoke(null, new object[] { input })!).ToList();

        foreach (var combined in new[] { Apply(Replace(Input())), Replace(Apply(Input())) })
        {
            Require(!combined.Any(c => c.LoadsField(speed)) && combined.Count(c => c.Calls(factor)) == factors &&
                    combined[source].operand is MethodInfo getter && getter.DeclaringType?.Assembly == skills &&
                    combined[source + 1].Calls(factor), "both patch orders scale the ImpactfulSkills result once");
        }

        var log = movement.Assembly.GetType("CreatureManager.CreatureManagerPlugin", true)!.GetProperty("Log", Static)!;
        object? previous = log.GetValue(null);
        using var fixture = new BepInEx.Logging.ManualLogSource("Expected swim speed mismatch");
        int warnings = 0;
        fixture.LogEvent += (_, e) => { if (e.Level == BepInEx.Logging.LogLevel.Warning) ++warnings; };
        try
        {
            log.SetValue(null, fixture);
            var changed = Replace(Input());
            changed[source + 3] = new CodeInstruction(OpCodes.Add);
            var ambiguous = Replace(Input());
            ambiguous.AddRange(new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, speed),
                new CodeInstruction(OpCodes.Pop) });
            Require(Apply(changed).SequenceEqual(changed) && Apply(ambiguous).SequenceEqual(ambiguous) && warnings == 2,
                "changed or ambiguous swim speed leaves all incoming instructions intact");
        }
        finally { log.SetValue(null, previous); }
        System.Console.WriteLine($"ImpactfulSkills {skills.GetName().Version}: both swim transpiler orders and mismatch guards passed.");
    }

    private static Character NewCharacter(int level)
    {
        Character character = Uninitialized<Character>();
        ZNetView view = Uninitialized<ZNetView>();
        CurrentZdo = Uninitialized<ZDO>();
        CurrentZdo.m_uid = new ZDOID(987654321L, ++NextId);
        typeof(ZDO).GetField("m_prefab", Instance)!.SetValue(CurrentZdo, "Boar".GetStableHashCode());
        typeof(ZNetView).GetField("m_zdo", Instance)!.SetValue(view, CurrentZdo);
        typeof(Character).GetField("m_nview", Instance)!.SetValue(character, view);
        LevelField.SetValue(character, level);
        SetInt(CurrentZdo, "level", level);
        MaxHealth = 100f * level;
        Health = MaxHealth - 10f;
        Source = LevelWrites = KarmaQueries = WeightQueries = 0;
        return character;
    }

    private static string Key(string field) => (string)Levels.GetField(field, Static)!.GetRawConstantValue()!;
    private static object? Call(string name, params object?[] args)
    {
        MethodInfo method = Levels.GetMethods(Static).Single(m => m.Name == name && m.GetParameters().Length == args.Length &&
            m.GetParameters().Select((p, i) => p.ParameterType.IsByRef || args[i] == null || p.ParameterType.IsInstanceOfType(args[i])).All(matches => matches));
        return Copy(method).Invoke(null, args);
    }

    private static MethodInfo Copy(MethodInfo source)
    {
        if (Copies.TryGetValue(source, out MethodInfo result)) return result;
        using var copy = new DynamicMethodDefinition(source);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
        copy.OwnerType = typeof(LevelModeContracts);
        foreach (var instruction in copy.Definition.Body.Instructions)
        {
            if (!(instruction.Operand is MethodReference method)) continue;
            string type = method.DeclaringType.FullName;
            string? boundary = type == "UnityEngine.Object" ? method.Name switch
            {
                "op_Equality" => nameof(SameObject), "op_Inequality" => nameof(DifferentObject), "GetInstanceID" => nameof(GetInstanceId), _ => null
            } : type == "UnityEngine.Component" ? method.Name switch
                {
                    "get_gameObject" => nameof(GetGameObject), "get_transform" => nameof(GetTransform), _ => null
                }
                : type == "UnityEngine.Transform" && method.Name == "set_localScale" ? nameof(SetScale)
                : type == "UnityEngine.Random" && method.Name == "Range" ? nameof(RandomRange)
                : type == "Character" ? method.Name switch
                {
                    "IsPlayer" or "IsBoss" or "IsDead" => nameof(FalseCharacter), "GetLevel" => nameof(GetLevel),
                    "GetMaxHealthBase" => nameof(GetBaseHealth), "GetMaxHealth" => nameof(GetMaxHealth), "GetHealth" => nameof(GetHealth),
                    "SetMaxHealth" => nameof(SetMaxHealth), "SetHealth" => nameof(SetHealth), "SetLevel" => nameof(SetLevel),
                    "GetZDOID" => nameof(GetZdoId), "IsTamed" => nameof(IsTamed), _ => null
                }
                : type == "ZNetView" && method.Name == "IsOwner" ? nameof(IsOwner)
                : type == "ZDO" && method.Name == "Set" && method.Parameters[0].ParameterType.FullName == "System.Int32" ? method.Parameters[1].ParameterType.Name switch
                {
                    "Single" => nameof(SetFloatByHash), "Boolean" => nameof(SetBoolByHash), _ => null
                }
                : type == "ZDO" && method.Name == "Set" && method.Parameters[0].ParameterType.FullName == "System.String" ? method.Parameters[1].ParameterType.Name switch
                {
                    "Int32" => nameof(SetInt), "Single" => nameof(SetFloat), "Boolean" => nameof(SetBool), "String" => nameof(SetString), _ => null
                }
                : type == "CreatureManager.CreatureDomainManager" && method.Name == "IsSynchronizedConfigurationReady" ? nameof(ConfigurationReady)
                : type == "CreatureManager.CreatureKarmaManager" && method.Name == "IsEnforcer" ? nameof(FalseCharacter)
                : type == "CreatureManager.CreatureManagerSpawnLifecycle" ? method.Name switch
                {
                    "GetSpawnSource" => nameof(GetSource), "IsManagedSpawn" => nameof(IsManaged), "IsCommandSpawn" => nameof(IsCommand), _ => null
                }
                : type == "CreatureManager.CreatureModifierManager" && method.Name == "TryRollModifiers" ? nameof(RequestModifiers)
                : type == "CreatureManager.CreatureModifierManager" && method.Name == "TryGetSwiftMovementFactor" ? nameof(GetSwiftFactor)
                : type == "CreatureManager.CreatureModifierManager" && method.Name == "RefreshStoredReapingScale" ? nameof(NoCharacterAction)
                : type == Levels.FullName ? method.Name switch
                {
                    "TrySelectFloatValue" => nameof(SelectFloat), "TrySelectDistanceScalingMultiplier" => nameof(SelectDistance),
                    "TryResolveKarmaBonus" => nameof(KarmaBonus), "TrySelectLevelWeights" => nameof(LevelWeights), "GetPrefabName" => nameof(GetPrefabName),
                    "IsDungeonCreature" => nameof(IsDungeon), "IsSaddleableCreature" => nameof(IsSaddleable),
                    "GetBiome" => nameof(BiomeAt), "RegisterRpcs" or "UpdateTimedOutKarmaBonusRequests" => nameof(NoWorldAction),
                    "ApplyRuntimeVisuals" => nameof(UpdateVisuals), _ => null
                } : null;
            MethodInfo? replacement = boundary == null ? null : typeof(LevelModeContracts).GetMethod(boundary, Static);
            if (replacement == null && (type == Levels.FullName || type == "CreatureManager.CreaturePovCompatibility" ||
                type == "CreatureManager.CreatureModifierManager" && method.Name is "RebaseCompanionReapingHealth" or "ApplyStoredReapingHealth" ||
                type == "CreatureManager.CreatureDomainManager" && (method.Name.StartsWith("Append", StringComparison.Ordinal) ||
                    method.Name is "GetLevelPresetWeights" or "BuildLevelPresetDefinitions" or "LevelPreset")))
            {
                // Preset selection recurses only for invalid enum values. These fixtures
                // use valid saved choices; leave that fallback call intact while copying.
                MethodInfo called = (MethodInfo)method.ResolveReflection();
                if (called != source) replacement = Copy(called);
            }
            if (replacement == null) continue;
            instruction.OpCode = Mono.Cecil.Cil.OpCodes.Call;
            instruction.Operand = copy.Module.ImportReference(replacement);
        }
        return Copies[source] = copy.Generate();
    }

    private static T Uninitialized<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    private static bool SameObject(UnityEngine.Object a, UnityEngine.Object b) => ReferenceEquals(a, b);
    private static bool DifferentObject(UnityEngine.Object a, UnityEngine.Object b) => !ReferenceEquals(a, b);
    private static int GetInstanceId(UnityEngine.Object value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    private static GameObject GetGameObject(Component value) => null!;
    private static Transform GetTransform(Component value) => ScaleTransform;
    private static void SetScale(Transform transform, Vector3 scale) { LocalScale = scale; ScaleWrites++; }
    private static bool IsDungeon(Character character) => Dungeon;
    private static bool IsSaddleable(Character character) => Saddle;
    private static string GetPrefabName(GameObject value) => "Boar";
    private static bool FalseCharacter(Character character) => false;
    private static bool IsTamed(Character character) => CurrentZdo.GetBool("tamed");
    private static Heightmap.Biome BiomeAt(Vector3 position) => Heightmap.Biome.Meadows;
    private static void NoWorldAction() { }
    private static void SetFloatByHash(ZDO zdo, int key, float value) => ZDOExtraData.Set(zdo.m_uid, key, value);
    private static void SetBoolByHash(ZDO zdo, int key, bool value) => ZDOExtraData.Set(zdo.m_uid, key, value ? 1 : 0);
    private static bool IsOwner(ZNetView view) => Owner;
    private static bool ConfigurationReady() => Ready;
    private static int GetSource(Character character) => Source;
    private static bool IsManaged(Character character) => true;
    private static bool IsCommand(Character character) => Source == 2;
    private static void UpdateVisuals(Character character) => VisualUpdates++;
    private static void RequestModifiers(Character character) => ModifierRequests++;
    private static void NoCharacterAction(Character character) { }
    private static bool GetSwiftFactor(Character character, out float factor) { factor = SwiftFactor; return factor > 1f; }
    private static int GetLevel(Character character) => (int)LevelField.GetValue(character)!;
    private static ZDOID GetZdoId(Character character) =>
        ((ZNetView)typeof(Character).GetField("m_nview", Instance)!.GetValue(character)!).GetZDO().m_uid;
    private static float GetBaseHealth(Character character) => 100f;
    private static float GetMaxHealth(Character character) => MaxHealth;
    private static float GetHealth(Character character) => Health;
    // Original Character.SetMaxHealth only clamps current HP downward; it does not heal.
    private static void SetMaxHealth(Character character, float value) { MaxHealth = value; if (Health > value) Health = value; }
    private static void SetHealth(Character character, float value) { Health = value; }
    private static void SetLevel(Character character, int level)
    {
        if (++LevelWrites > 24) throw new InvalidOperationException("Reentrant SetLevel exceeded the bounded call limit");
        float deficit = ExercisePostfixes ? (float)Call("CaptureStoredHealthDeficit", character)! : float.NaN;
        LevelField.SetValue(character, level);
        SetInt(CurrentZdo, "level", level);
        SetMaxHealth(character, 100f * level);
        if (!ExercisePostfixes) return;
        if (CmPostfixFirst) Copy(LevelPostfix).Invoke(null, new object[] { character, level, deficit });
        ExternalPostfix?.Invoke(character, level);
        if (!CmPostfixFirst) Copy(LevelPostfix).Invoke(null, new object[] { character, level, deficit });
    }
    private static void SetInt(ZDO zdo, string key, int value) => ZDOExtraData.Set(zdo.m_uid, key.GetStableHashCode(), value);
    private static void SetBool(ZDO zdo, string key, bool value) => SetInt(zdo, key, value ? 1 : 0);
    private static void SetFloat(ZDO zdo, string key, float value) => ZDOExtraData.Set(zdo.m_uid, key.GetStableHashCode(), value);
    private static void SetString(ZDO zdo, string key, string value) => ZDOExtraData.Set(zdo.m_uid, key.GetStableHashCode(), value);
    private static bool SelectFloat(Character character, Delegate selector, out float value, int scope)
    {
        object? result = selector.DynamicInvoke(Rule);
        value = result is float single ? single : 0f;
        return result != null;
    }
    private static bool SelectDistance(Character character, int index, out float multiplier, int scope) { multiplier = index == 1 ? 1.5f : 1.25f; return true; }
    private static bool KarmaBonus(Character character, ZDO zdo, out int bonus) { KarmaQueries++; bonus = KarmaLevelBonus; return true; }
    private static bool LevelWeights(Character character, out List<float> weights) { WeightQueries++; weights = Enumerable.Repeat(0f, RolledLevel - 1).Concat(new[] { 1f }).ToList(); return HasLevelWeights; }
    private static float RandomRange(float min, float max) => (min + max) / 2f;
    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Level mode contract failed: " + label);
    }
}
