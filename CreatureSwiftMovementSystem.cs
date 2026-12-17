using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace CreatureManager;

[HarmonyPatch]
internal static class CreatureManagerSwiftMovementPatch
{
    private static readonly IReadOnlyDictionary<string, HashSet<string>> ExpectedFieldsByMethod =
        new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
        {
            ["UpdateWalking"] = new(StringComparer.Ordinal)
            {
                nameof(Character.m_walkSpeed),
                nameof(Character.m_speed),
                nameof(Character.m_runSpeed),
                nameof(Character.m_acceleration),
                nameof(Character.m_turnSpeed),
                nameof(Character.m_runTurnSpeed),
            },
            ["UpdateFlying"] = new(StringComparer.Ordinal)
            {
                nameof(Character.m_flySlowSpeed),
                nameof(Character.m_flyFastSpeed),
                nameof(Character.m_acceleration),
                nameof(Character.m_flyTurnSpeed),
            },
            ["UpdateSwimming"] = new(StringComparer.Ordinal)
            {
                nameof(Character.m_swimSpeed),
                nameof(Character.m_swimAcceleration),
                nameof(Character.m_swimTurnSpeed),
            },
        };

    private static readonly MethodInfo ApplyMovementFactorMethod =
        AccessTools.Method(typeof(CreatureManagerSwiftMovementPatch), nameof(ApplyMovementFactor))!;

    private static IReadOnlyList<MethodBase>? _targetMethods;

    [ThreadStatic]
    private static float _activeMovementFactor;

    private static bool Prepare()
    {
        return GetTargetMethods().Count > 0;
    }

    private static IEnumerable<MethodBase> TargetMethods()
    {
        return GetTargetMethods();
    }

    private static IReadOnlyList<MethodBase> GetTargetMethods()
    {
        if (_targetMethods != null)
        {
            return _targetMethods;
        }

        List<MethodBase> targets = new();
        foreach (string methodName in ExpectedFieldsByMethod.Keys)
        {
            MethodInfo? method = FindTargetMethod(methodName);
            if (method != null)
            {
                targets.Add(method);
                continue;
            }

            CreatureManagerPlugin.Log.LogWarning(
                $"CreatureManager could not patch Character.{methodName}(float); that movement mode will not receive level or Swift speed multipliers.");
        }

        if (targets.Count == 0)
        {
            CreatureManagerPlugin.Log.LogWarning(
                "CreatureManager could not find Valheim's character movement methods; level and Swift speed multipliers are disabled for this game version.");
        }

        _targetMethods = targets;
        return _targetMethods;
    }

    private static MethodInfo? FindTargetMethod(string methodName)
    {
        return AccessTools.DeclaredMethod(typeof(Character), methodName, new[] { typeof(float) });
    }

    [HarmonyPriority(Priority.First)]
    private static void Prefix(Character __instance, out float __state)
    {
        __state = _activeMovementFactor;
        float factor = CreatureLevelManager.GetSpeedMultiplier(__instance);
        if (CreatureModifierManager.TryGetSwiftMovementFactor(__instance, out float swiftFactor))
        {
            factor *= swiftFactor;
        }

        _activeMovementFactor = factor > 0f && !float.IsInfinity(factor) ? factor : 1f;
    }

    [HarmonyPriority(Priority.Last)]
    private static Exception? Finalizer(Exception? __exception, float __state)
    {
        _activeMovementFactor = __state;
        return __exception;
    }

    [HarmonyPriority(Priority.Last)]
    [HarmonyAfter("MidnightsFX.ImpactfulSkills")]
    private static IEnumerable<CodeInstruction> Transpiler(
        IEnumerable<CodeInstruction> instructions,
        MethodBase __originalMethod)
    {
        if (!ExpectedFieldsByMethod.TryGetValue(__originalMethod.Name, out HashSet<string> expectedFields))
        {
            return instructions;
        }

        List<CodeInstruction> original = instructions.ToList();
        if (original.Any(code => code.Calls(ApplyMovementFactorMethod)))
        {
            return original;
        }

        List<CodeInstruction> rewritten = new();
        HashSet<string> patchedFields = new(StringComparer.Ordinal);
        for (int i = 0; i < original.Count; i++)
        {
            CodeInstruction instruction = original[i];
            rewritten.Add(instruction);
            string fieldName;
            if (instruction.opcode == OpCodes.Ldfld && instruction.operand is FieldInfo field &&
                field.DeclaringType == typeof(Character) && field.FieldType == typeof(float) &&
                expectedFields.Contains(field.Name))
            {
                fieldName = field.Name;
            }
            else if (__originalMethod.Name == "UpdateSwimming" && IsImpactfulSwimSpeed(original, i))
            {
                fieldName = nameof(Character.m_swimSpeed);
            }
            else
            {
                continue;
            }

            // Acceleration has multiple vanilla reads, but swim speed has one source.
            if (!patchedFields.Add(fieldName) && fieldName == nameof(Character.m_swimSpeed))
            {
                CreatureManagerPlugin.Log.LogWarning(
                    "Ambiguous swim speed sources in Character.UpdateSwimming; skipping level and Swift swimming multipliers.");
                return original;
            }

            rewritten.Add(new CodeInstruction(OpCodes.Call, ApplyMovementFactorMethod));
        }

        string[] missingFields = expectedFields
            .Except(patchedFields)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        foreach (string missingField in missingFields)
        {
            CreatureManagerPlugin.Log.LogWarning(
                $"CreatureManager could not patch Character.{__originalMethod.Name}'s {missingField} read; " +
                "that movement mode's level and Swift speed multipliers have been disabled.");
        }

        return missingFields.Length == 0 ? rewritten : original;
    }

    // ImpactfulSkills replaces the field read, not the multiplication by the attack movement factor.
    // Scale its returned speed once, without touching the helper or mutating Character fields.
    private static bool IsImpactfulSwimSpeed(List<CodeInstruction> code, int i)
    {
        if (code[i].opcode != OpCodes.Call || code[i].operand is not MethodInfo method ||
            i == 0 || i + 3 >= code.Count || code[i - 1].opcode != OpCodes.Ldarg_0 ||
            code[i + 1].opcode != OpCodes.Ldarg_0 || code[i + 3].opcode != OpCodes.Mul ||
            code[i + 2].opcode != OpCodes.Callvirt ||
            code[i + 2].operand is not MethodInfo { Name: "GetAttackSpeedFactorMovement" } factor ||
            factor.DeclaringType != typeof(Character) ||
            method.DeclaringType?.Assembly.GetName().Name != "ImpactfulSkills")
        {
            return false;
        }

        try
        {
            ParameterInfo[] parameters = method.GetParameters();
            FieldInfo speed = AccessTools.DeclaredField(typeof(Character), nameof(Character.m_swimSpeed));
            return method.IsStatic && method.ReturnType == typeof(float) &&
                   parameters.Length == 1 && parameters[0].ParameterType == typeof(Character) &&
                   PatchProcessor.GetOriginalInstructions(method).Any(c => c.LoadsField(speed));
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogDebug($"Could not inspect ImpactfulSkills swim speed: {ex.Message}");
            return false;
        }
    }

    private static float ApplyMovementFactor(float value)
    {
        float result = _activeMovementFactor > 0f ? value * _activeMovementFactor : value;
        return float.IsInfinity(result) ? value : result;
    }
}
