using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace CreatureManager;

internal static class CreatureHarmonyTargetResolver
{
    internal static MethodInfo? FindDeclared(
        Type declaringType,
        string methodName,
        string feature,
        Type[]? argumentTypes = null,
        bool warnIfMissing = true)
    {
        if (argumentTypes == null)
        {
            return FindUniqueDeclared(declaringType, methodName, feature, warnIfMissing);
        }

        MethodInfo? method = AccessTools.DeclaredMethod(declaringType, methodName, argumentTypes);
        if (method == null && warnIfMissing)
        {
            string signature = $"({string.Join(", ", argumentTypes.Select(type => type.Name))})";
            CreatureManagerPlugin.Log.LogWarning(
                $"Could not find optional Harmony target {declaringType.FullName}.{methodName}{signature}; " +
                $"{feature} may be incomplete for this game version.");
        }

        return method;
    }

    internal static MethodInfo? FindUniqueDeclared(
        Type declaringType,
        string methodName,
        string feature,
        bool warnIfMissing = true)
    {
        MethodInfo[] matches = declaringType
            .GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
                        BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(method => method.Name == methodName)
            .ToArray();
        if (matches.Length == 1)
        {
            return matches[0];
        }

        if (matches.Length == 0)
        {
            if (warnIfMissing)
            {
                CreatureManagerPlugin.Log.LogWarning(
                    $"Could not find optional Harmony target {declaringType.FullName}.{methodName}; " +
                    $"{feature} may be incomplete for this game version.");
            }

            return null;
        }

        string signatures = string.Join(
            ", ",
            matches.Select(method => $"({string.Join(", ", method.GetParameters().Select(parameter => parameter.ParameterType.Name))})"));
        CreatureManagerPlugin.Log.LogWarning(
            $"Found {matches.Length} optional Harmony targets named {declaringType.FullName}.{methodName} " +
            $"with signatures {signatures}; refusing to select an overload implicitly, so {feature} is disabled.");
        return null;
    }
}

[HarmonyPatch]
internal static class CreatureManagerMonsterAITargetPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(typeof(MonsterAI), "UpdateTarget",
            "player target switching", new[] { typeof(Humanoid), typeof(float), typeof(bool).MakeByRefType(), typeof(bool).MakeByRefType() });
        if (method != null) yield return method;
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = instructions.ToList();
        MethodInfo findEnemy = AccessTools.DeclaredMethod(typeof(BaseAI), "FindEnemy", Type.EmptyTypes);
        FieldInfo character = AccessTools.DeclaredField(typeof(BaseAI), "m_character");
        FieldInfo view = AccessTools.DeclaredField(typeof(BaseAI), "m_nview");
        if (findEnemy == null || character == null || view == null || codes.Count(code => code.Calls(findEnemy)) != 1)
        {
            CreatureManagerPlugin.Log.LogWarning("Could not locate the unique MonsterAI.UpdateTarget enemy search; player target switching is inactive.");
            return codes;
        }

        int index = codes.FindIndex(code => code.Calls(findEnemy));
        codes.InsertRange(index + 1, new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldfld, character),
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldfld, view),
            new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(CreatureTargeting), nameof(CreatureTargeting.SelectTarget)))
        });
        return codes;
    }
}

[HarmonyPatch]
internal static class CreatureManagerMonsterAIAttackPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(typeof(MonsterAI), "DoAttack",
            "player target release on attack", new[] { typeof(Character), typeof(bool) });
        if (method != null && method.ReturnType == typeof(bool)) yield return method;
    }

    private static void Postfix(Character ___m_character, ZNetView ___m_nview, Character? target, bool isFriend,
        bool __result, bool __runOriginal)
    {
        if (__runOriginal && __result && !isFriend && target is Player player)
            CreatureTargeting.OnAttackStarted(___m_character, ___m_nview, player);
    }
}

[HarmonyPatch(typeof(FejdStartup), nameof(FejdStartup.Awake))]
internal static class CreatureManagerFejdStartupAwakePatch
{
    private static void Postfix(FejdStartup __instance)
    {
        CreaturePovCompatibility.Initialize();
        CreaturePrefabRegistry.CacheFejdStartup(__instance);
    }
}

[HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.Awake))]
internal static class CreatureManagerZNetSceneAwakePatch
{
    private static void Prefix(ZNetScene __instance)
    {
        CreaturePovCompatibility.Initialize();
        CreaturePrefabRegistry.RegisterPendingPrefabs(__instance);
    }

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ZNetScene __instance)
    {
        CreaturePrefabRegistry.RegisterPendingPrefabs(__instance);
        CreatureDomainManager.NotifyGameDataAvailable();
    }
}

[HarmonyPatch(typeof(ZNet), nameof(ZNet.Awake))]
internal static class CreatureManagerZNetAwakePatch
{
    private static void Postfix()
    {
        CreatureLevelManager.RegisterRpcs();
        CreatureKarmaManager.RegisterRpcs();
    }
}

[HarmonyPatch(typeof(ZNet), nameof(ZNet.SetServer), typeof(bool), typeof(bool), typeof(bool), typeof(string), typeof(string), typeof(World))]
internal static class CreatureManagerLocalModifierDefaultsPatch
{
    private static void Postfix(bool server, World world, bool __runOriginal)
    {
        if (__runOriginal && server && world != null) CreatureDomainManager.PrepareLocalWorldModifiers();
    }
}

[HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.Awake))]
internal static class CreatureManagerObjectDbAwakePatch
{
    private static void Prefix(ObjectDB __instance)
    {
        CreaturePrefabRegistry.RegisterPendingPrefabs(__instance);
    }

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ObjectDB __instance)
    {
        CreaturePrefabRegistry.RegisterPendingPrefabs(__instance);
        CreatureModifierManager.RegisterStatusEffects(__instance);
        bool isFinalSerializedDatabase =
            __instance.GetComponent<FejdStartup>() == null &&
            __instance.m_items.Count > 0;
        CreatureDomainManager.NotifyGameDataAvailable(objectDbFinalized: isFinalSerializedDatabase);
    }
}

[HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.CopyOtherDB))]
internal static class CreatureManagerObjectDbCopyOtherDbPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(ObjectDB __instance)
    {
        CreaturePrefabRegistry.RegisterPendingPrefabs(__instance);
        CreatureModifierManager.RegisterStatusEffects(__instance);
        CreatureDomainManager.NotifyGameDataAvailable(objectDbFinalized: true);
    }
}

internal static class CreatureGameSettings
{
    internal static void ApplyAll()
    {
        ApplyDifficulty(Game.instance);
        ApplyNameplateRange(EnemyHud.instance);
    }

    internal static void ApplyDifficulty(Game? game)
    {
        if (game == null)
        {
            return;
        }

        game.m_healthScalePerPlayer = Mathf.Clamp(CreatureManagerPlugin.MultiplayerHealthIncreasePerPlayer.Value, 0f, 200f) / 100f;
        game.m_damageScalePerPlayer = Mathf.Clamp(CreatureManagerPlugin.MultiplayerDamageIncreasePerPlayer.Value, 0f, 200f) / 100f;
        game.m_difficultyScaleMaxPlayers = Mathf.Clamp(CreatureManagerPlugin.MultiplayerMaximumPlayerCount.Value, 1, 25);
    }

    internal static void ApplyNameplateRange(EnemyHud? enemyHud)
    {
        if (enemyHud == null)
        {
            return;
        }

        enemyHud.m_maxShowDistance = Mathf.Clamp(CreatureManagerPlugin.NormalCreatureNameplateRange.Value, 10f, 50f);
    }
}

[HarmonyPatch(typeof(Game), nameof(Game.Awake))]
internal static class CreatureManagerGameAwakePatch
{
    private static void Postfix(Game __instance)
    {
        CreatureGameSettings.ApplyDifficulty(__instance);
    }
}

[HarmonyPatch(typeof(EnemyHud), nameof(EnemyHud.Awake))]
internal static class CreatureManagerEnemyHudAwakePatch
{
    private static void Postfix(EnemyHud __instance)
    {
        CreatureGameSettings.ApplyNameplateRange(__instance);
    }
}

[HarmonyPatch(typeof(Minimap), nameof(Minimap.Awake))]
internal static class CreatureManagerMinimapAwakePatch
{
    private static void Postfix(Minimap __instance)
    {
        CreatureKarmaMinimapHud.Create(__instance);
    }
}

[HarmonyPatch(typeof(Minimap), "Update")]
internal static class CreatureManagerMinimapUpdatePatch
{
    private static void Postfix()
    {
        CreatureKarmaMinimapHud.Update();
    }
}

[HarmonyPatch(typeof(Minimap), "OnDestroy")]
internal static class CreatureManagerMinimapOnDestroyPatch
{
    private static void Postfix()
    {
        CreatureKarmaMinimapHud.Clear();
    }
}

[HarmonyPatch(typeof(TextsDialog), "UpdateTextsList")]
internal static class CreatureManagerTextsDialogUpdateTextsListPatch
{
    private static void Postfix(TextsDialog __instance)
    {
        CreatureCompendiumManager.AddModifierEntries(__instance);
    }
}

[HarmonyPatch(typeof(TextsDialog), nameof(TextsDialog.ShowText), new[] { typeof(TextsDialog.TextInfo) })]
internal static class CreatureManagerTextsDialogShowTextPatch
{
    private static void Postfix(TextsDialog __instance, TextsDialog.TextInfo text)
    {
        CreatureCompendiumManager.RefreshPageContentIcons(__instance, text);
    }
}

internal static class CreatureKarmaMinimapHud
{
    private const float RefreshInterval = 1f;
    private static Text? KarmaText;
    private static float NextRefreshTime;

    internal static void Create(Minimap minimap)
    {
        if (minimap == null || KarmaText != null)
        {
            return;
        }

        Transform? parent = null;
        if (minimap.m_smallRoot != null)
        {
            parent = minimap.m_smallRoot.transform;
        }
        else if (minimap.m_mapSmall != null && minimap.m_mapSmall.transform.parent != null)
        {
            parent = minimap.m_mapSmall.transform.parent;
        }
        else if (minimap.m_mapImageSmall != null)
        {
            parent = minimap.m_mapImageSmall.transform;
        }

        if (parent == null)
        {
            return;
        }

        try
        {
            GameObject textObject = new("CreatureManager_KarmaMinimapText", typeof(RectTransform), typeof(Text), typeof(Outline))
            {
                layer = LayerMask.NameToLayer("UI")
            };
            textObject.transform.SetParent(parent, false);

            RectTransform rect = (RectTransform)textObject.transform;
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.sizeDelta = new Vector2(220f, 36f);
            rect.anchoredPosition = new Vector2(-8f, 8f);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            rect.SetAsLastSibling();

            Text text = textObject.GetComponent<Text>();
            text.font = Resources.FindObjectsOfTypeAll<Font>()
                .FirstOrDefault(font => font != null && font.name == "AveriaSerifLibre-Bold")
                ?? Font.CreateDynamicFontFromOSFont("Arial", 14);
            text.fontSize = 14;
            text.alignment = TextAnchor.LowerRight;
            text.color = new Color(1f, 0.78f, 0.24f, 1f);
            text.raycastTarget = false;
            text.text = "";

            Outline outline = textObject.GetComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = new Vector2(1f, -1f);

            textObject.SetActive(false);
            KarmaText = text;
            NextRefreshTime = 0f;
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Failed to create Karma minimap HUD: {ex.Message}");
        }
    }

    internal static void Update()
    {
        if (KarmaText == null || Time.time < NextRefreshTime)
        {
            return;
        }

        NextRefreshTime = Time.time + RefreshInterval;
        Player localPlayer = Player.m_localPlayer;
        if (localPlayer == null)
        {
            SetVisible(false);
            return;
        }

        string text = CreatureKarmaManager.GetMinimapStatus(localPlayer.transform.position);
        if (text.Length == 0)
        {
            SetVisible(false);
            return;
        }

        KarmaText.text = text;
        SetVisible(true);
    }

    internal static void Clear()
    {
        if (KarmaText != null)
        {
            UnityEngine.Object.Destroy(KarmaText.gameObject);
        }

        KarmaText = null;
        NextRefreshTime = 0f;
    }

    private static void SetVisible(bool visible)
    {
        if (KarmaText != null && KarmaText.gameObject.activeSelf != visible)
        {
            KarmaText.gameObject.SetActive(visible);
        }
    }
}

internal static class CreatureBossHudOnlyScope
{
    internal static bool Begin(Character? character)
    {
        if (character == null || character.m_boss || !CreatureKarmaManager.IsBossHudOnly(character))
        {
            return false;
        }

        character.m_boss = true;
        return true;
    }

    internal static void End(Character? character, bool changed)
    {
        if (changed && character != null)
        {
            character.m_boss = false;
        }
    }

    internal static List<Character>? Begin(EnemyHud? enemyHud)
    {
        if (enemyHud == null)
        {
            return null;
        }

        List<Character>? changed = null;
        foreach (Character character in enemyHud.m_huds.Keys)
        {
            if (Begin(character))
            {
                (changed ??= new List<Character>()).Add(character);
            }
        }

        return changed;
    }

    internal static void End(List<Character>? changed)
    {
        if (changed == null)
        {
            return;
        }

        foreach (Character character in changed)
        {
            End(character, true);
        }
    }
}

[HarmonyPatch(typeof(VisEquipment), "AttachItem")]
internal static class CreatureManagerVisEquipmentAttachItemPatch
{
    private static void Postfix(VisEquipment __instance, GameObject __result)
    {
        CreatureDomainManager.ScaleAttachedEquipmentVisual(__instance, __result);
    }
}

[HarmonyPatch(typeof(VisEquipment), "AttachArmor")]
internal static class CreatureManagerVisEquipmentAttachArmorPatch
{
    private static void Postfix(VisEquipment __instance, List<GameObject> __result)
    {
        CreatureDomainManager.ScaleAttachedEquipmentVisuals(__instance, __result);
    }
}

[HarmonyPatch]
internal static class CreatureManagerVisEquipmentUpdateEquipmentVisualsPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(VisEquipment),
            "UpdateEquipmentVisuals",
            "ragdoll appearance and random hair visual attachment",
            Type.EmptyTypes);
        if (method != null)
        {
            yield return method;
        }
    }

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(VisEquipment __instance)
    {
        CreatureAppearanceRuntime.UpdateConfiguredRagdollAppearance(__instance);
        CreatureDomainManager.ApplyConfiguredRagdollTextures(__instance);
        CreatureAppearanceRuntime.RestoreEligibility(__instance);
        CreatureAppearanceRuntime.UpdateVisual(__instance);
    }
}

[HarmonyPatch]
internal static class CreatureManagerVisEquipmentGetHairItemPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(VisEquipment),
            "GetHairItem",
            "random hair helmet-visibility override",
            new[]
            {
                typeof(ItemDrop.ItemData.HelmetHairType),
                typeof(int),
                typeof(ItemDrop.ItemData.AccessoryType)
            });
        if (method != null)
        {
            yield return method;
        }
    }

    private static bool Prefix(
        VisEquipment __instance,
        int itemHash,
        ItemDrop.ItemData.AccessoryType accessory,
        ref int __result)
    {
        if (!CreatureAppearanceRuntime.TryBypassHelmetHairFilter(
                __instance,
                itemHash,
                accessory,
                out int result))
        {
            return true;
        }

        __result = result;
        return false;
    }
}

[HarmonyPatch(typeof(VisEquipment), "OnEnable")]
internal static class CreatureManagerVisEquipmentOnEnableRandomHairPatch
{
    private static void Postfix(VisEquipment __instance)
    {
        CreatureAppearanceRuntime.UpdateConfiguredRagdollAppearance(__instance);
        CreatureDomainManager.ApplyConfiguredRagdollTextures(__instance);
        CreatureAppearanceRuntime.RestoreEligibility(__instance);
    }
}

[HarmonyPatch(typeof(VisEquipment), "OnDisable")]
internal static class CreatureManagerVisEquipmentOnDisableRandomHairPatch
{
    private static void Prefix(VisEquipment __instance)
    {
        CreatureDomainManager.ForgetRagdollTextureVisual(__instance);
        CreatureAppearanceRuntime.Forget(__instance);
    }
}

[HarmonyPatch(typeof(BaseAI), nameof(BaseAI.Awake))]
internal static class CreatureManagerBaseAiAwakePatch
{
    private static void Postfix(BaseAI __instance)
    {
        CreatureFactionManager.SetupBaseAi(__instance);
        if (__instance is MonsterAI monster) CreatureFleeTiming.BindSpawn(monster);
    }
}

[HarmonyPatch(typeof(ZDO), nameof(ZDO.Deserialize), new[] { typeof(ZPackage) })]
internal static class CreatureManagerReflectionZdoHealthPatch
{
    private static void Prefix(ZDO __instance) =>
        CreatureModifierManager.ObserveSynchronizedReflectionHealth(__instance, beforeDeserialize: true);

    private static void Postfix(ZDO __instance) =>
        CreatureModifierManager.ObserveSynchronizedReflectionHealth(__instance, beforeDeserialize: false);
}

[HarmonyPatch]
internal static class CreatureManagerCreatedBlockerZdoPatch
{
    private static MethodBase TargetMethod()
    {
        return AccessTools.Method(typeof(ZDOMan), nameof(ZDOMan.CreateNewZDO),
            new[] { typeof(ZDOID), typeof(Vector3), typeof(int) });
    }

    private static void Postfix(ZDO __result)
    {
        CreatureKarmaManager.QueueCreatedBlockerZdo(__result);
    }
}

internal static class CreatureManagerCharacterLifecycle
{
    internal static void ApplyLevelAndModifiers(Character character)
    {
        CreatureKarmaManager.ObservePotentialBlocker(character);
        CreatureLevelManager.TryApplyLevel(character);
        CreatureSpawnBlocker.ObserveCharacter(character);
    }
}

[HarmonyPatch(typeof(SpawnSystem), "Spawn")]
internal static class CreatureManagerSpawnSystemSpawnPatch
{
    private static void Prefix()
    {
        CreatureManagerSpawnLifecycle.BeginSpawnContext();
    }

    private static Exception? Finalizer(Exception? __exception)
    {
        CreatureManagerSpawnLifecycle.EndSpawnContext();
        return __exception;
    }
}

[HarmonyPatch(typeof(CreatureSpawner), "Spawn")]
internal static class CreatureManagerCreatureSpawnerSpawnPatch
{
    private static void Prefix()
    {
        CreatureManagerSpawnLifecycle.BeginSpawnContext();
    }

    private static Exception? Finalizer(Exception? __exception)
    {
        CreatureManagerSpawnLifecycle.EndSpawnContext();
        return __exception;
    }
}

[HarmonyPatch(typeof(SpawnArea), "SpawnOne")]
internal static class CreatureManagerSpawnAreaSpawnOnePatch
{
    private static void Prefix()
    {
        CreatureManagerSpawnLifecycle.BeginSpawnContext();
    }

    private static Exception? Finalizer(Exception? __exception)
    {
        CreatureManagerSpawnLifecycle.EndSpawnContext();
        return __exception;
    }
}

internal enum CreatureSpawnSourceKind
{
    Unknown = 0,
    Managed = 1,
    Command = 2,
    PlayerSummon = 3,
    Breeding = 4,
    Egg = 5,
    Growup = 6,
    TamedRestore = 7,
    Raised = 8
}

[HarmonyPatch(typeof(Terminal), nameof(Terminal.TryRunCommand))]
internal static class CreatureManagerTerminalTryRunCommandPatch
{
    [HarmonyPriority(Priority.First)]
    [HarmonyBefore("server_devcommands")]
    private static void Prefix(string text, out bool __state)
    {
        __state = CreatureManagerSpawnLifecycle.ShouldTrackCommandSpawn(text);
        if (__state)
        {
            CreatureManagerSpawnLifecycle.BeginCommandSpawnContext();
        }
    }

    private static Exception? Finalizer(Exception? __exception, bool __state)
    {
        if (__state)
        {
            CreatureManagerSpawnLifecycle.EndCommandSpawnContext();
        }

        return __exception;
    }
}

[HarmonyPatch(typeof(Terminal), nameof(Terminal.tabCycle))]
internal static class CreatureManagerTerminalTabCyclePatch
{
    private static void Prefix(Terminal __instance, ref string word, ref List<string> options)
    {
        CreatureConsoleCommands.AdjustSpawnAutocomplete(__instance, ref word, ref options);
    }
}

[HarmonyPatch(typeof(Terminal), nameof(Terminal.updateSearch))]
internal static class CreatureManagerTerminalUpdateSearchPatch
{
    private static void Prefix(Terminal __instance, ref string word, ref List<string> options)
    {
        CreatureConsoleCommands.AdjustSpawnAutocomplete(__instance, ref word, ref options);
    }
}

[HarmonyPatch(typeof(ZNet), "InternalCommand")]
internal static class CreatureManagerZNetInternalCommandPatch
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(ZNet __instance, ZRpc rpc, string command, out bool __state)
    {
        __state = CreatureManagerSpawnLifecycle.ShouldTrackCommandSpawn(command);
        if (__state)
        {
            CreatureManagerSpawnLifecycle.BeginCommandSpawnContext();
        }

        return !CreatureConsoleCommands.TryHandleAuthenticatedRemoteAdminCommand(__instance, rpc, command);
    }

    private static Exception? Finalizer(Exception? __exception, bool __state)
    {
        if (__state)
        {
            CreatureManagerSpawnLifecycle.EndCommandSpawnContext();
        }

        return __exception;
    }
}

[HarmonyPatch(typeof(Character), nameof(Character.Awake))]
internal static class CreatureManagerCharacterAwakePatch
{
    private static void Postfix(Character __instance)
    {
        CreatureModifierManager.RegisterCharacterRpcs(__instance);
        CreatureModifierManager.RefreshStoredReapingScale(__instance);
        CreatureManagerSpawnLifecycle.RecordAwake(__instance);
        CreatureNecromancerSpawn.ShowRecentRaise(__instance);
        CreatureSpawnBlocker.ObserveCharacter(__instance);
    }
}

[HarmonyPatch(typeof(SpawnAbility), "Spawn")]
internal static class CreatureManagerSpawnAbilitySpawnPatch
{
    private static void Postfix(SpawnAbility __instance, ref IEnumerator __result)
    {
        if (__result != null && CreatureManagerSpawnLifecycle.IsBloodMagicItem(__instance.m_weapon))
        {
            __result = CreatureManagerSpawnLifecycle.WrapSourceContext(__result, CreatureSpawnSourceKind.PlayerSummon);
        }
    }
}

[HarmonyPatch(typeof(Projectile), nameof(Projectile.SpawnOnHit))]
internal static class CreatureManagerProjectileSpawnOnHitPatch
{
    private static void Prefix(Projectile __instance, out bool __state)
    {
        __state = CreatureManagerSpawnLifecycle.IsBloodMagicItem(__instance.m_weapon);
        if (__state)
        {
            CreatureManagerSpawnLifecycle.BeginSourceContext(CreatureSpawnSourceKind.PlayerSummon);
        }
    }

    private static Exception? Finalizer(Exception? __exception, bool __state)
    {
        if (__state)
        {
            CreatureManagerSpawnLifecycle.EndSourceContext();
        }

        return __exception;
    }
}

internal static class CreatureManagerFeedLikeGrandmaPokeballReleasePatch
{
    private static bool _patched;
    private static bool _lateAttempted;

    internal static void ApplyIfAvailable(Harmony harmony, bool lateAttempt = false)
    {
        if (_patched || lateAttempt && _lateAttempted)
        {
            return;
        }

        Type? type = FindType("FeedLikeGrandma.PokeballSystem");
        MethodInfo? method = type == null
            ? null
            : CreatureHarmonyTargetResolver.FindUniqueDeclared(
                type,
                "CompleteRelease",
                "Feed Like Grandma restored-creature tracking",
                warnIfMissing: false);
        if (method == null)
        {
            if (lateAttempt)
            {
                _lateAttempted = true;
            }

            return;
        }

        harmony.Patch(
            method,
            prefix: new HarmonyMethod(typeof(CreatureManagerFeedLikeGrandmaPokeballReleasePatch), nameof(Prefix)),
            finalizer: new HarmonyMethod(typeof(CreatureManagerFeedLikeGrandmaPokeballReleasePatch), nameof(Finalizer)));
        _patched = true;
    }

    internal static void Reset()
    {
        _patched = false;
        _lateAttempted = false;
    }

    private static Type? FindType(string fullName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type? type = assembly.GetType(fullName, throwOnError: false);
            if (type != null)
            {
                return type;
            }
        }

        return null;
    }

    private static void Prefix()
    {
        CreatureManagerSpawnLifecycle.BeginSourceContext(CreatureSpawnSourceKind.TamedRestore);
    }

    private static Exception? Finalizer(Exception? __exception)
    {
        CreatureManagerSpawnLifecycle.EndSourceContext();
        return __exception;
    }
}

internal static class CreatureManagerSpawnLifecycle
{
    private const string SpawnSourceKey = "CreatureManager_SpawnSource";
    private static readonly List<Character> SpawnedCharacters = new();
    private static readonly HashSet<int> ManagedSpawnCharacterIds = new();
    private static readonly HashSet<int> CommandSpawnCharacterIds = new();
    private static int SpawnContextDepth;
    private static readonly Stack<CreatureSpawnSourceKind> SourceContexts = new();

    internal static bool ShouldTrackCommandSpawn(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string command = text.TrimStart().Split(new[] { ' ' }, StringSplitOptions.None)[0].ToLowerInvariant();
        return command.StartsWith("spawn", StringComparison.Ordinal);
    }

    internal static void BeginSpawnContext()
    {
        if (SpawnContextDepth == 0)
        {
            SpawnedCharacters.Clear();
        }

        SpawnContextDepth++;
    }

    internal static void BeginCommandSpawnContext()
    {
        BeginSourceContext(CreatureSpawnSourceKind.Command);
    }

    internal static void EndCommandSpawnContext()
    {
        EndSourceContext();
    }

    internal static void BeginSourceContext(CreatureSpawnSourceKind source)
    {
        SourceContexts.Push(source);
    }

    internal static void EndSourceContext()
    {
        if (SourceContexts.Count > 0)
        {
            SourceContexts.Pop();
        }
    }

    internal static void EndSpawnContext()
    {
        if (SpawnContextDepth <= 0)
        {
            return;
        }

        SpawnContextDepth--;
        if (SpawnContextDepth > 0)
        {
            return;
        }

        try
        {
            foreach (Character character in SpawnedCharacters.Where(character => character != null).Distinct())
            {
                CreatureManagerCharacterLifecycle.ApplyLevelAndModifiers(character);
            }
        }
        finally
        {
            SpawnedCharacters.Clear();
            CreatureSpawnBlocker.InvalidateQueries();
        }
    }

    internal static void RecordAwake(Character character)
    {
        if (character == null)
        {
            return;
        }

        if (SourceContexts.Count > 0)
        {
            MarkSpawnSource(character, SourceContexts.Peek());
            return;
        }

        if (SpawnContextDepth <= 0)
        {
            return;
        }

        SpawnedCharacters.Add(character);
        ManagedSpawnCharacterIds.Add(character.GetInstanceID());
    }

    internal static bool IsManagedSpawn(Character character)
    {
        return character != null && ManagedSpawnCharacterIds.Contains(character.GetInstanceID());
    }

    internal static bool IsCommandSpawn(Character character)
    {
        return GetSpawnSource(character) == CreatureSpawnSourceKind.Command;
    }

    internal static CreatureSpawnSourceKind GetSpawnSource(Character character)
    {
        if (character == null)
        {
            return CreatureSpawnSourceKind.Unknown;
        }

        if (CommandSpawnCharacterIds.Contains(character.GetInstanceID()))
        {
            return CreatureSpawnSourceKind.Command;
        }

        ZNetView? nview = character.m_nview;
        if (nview != null && nview.IsValid())
        {
            ZDO zdo = nview.GetZDO();
            if (zdo != null)
            {
                CreatureSpawnSourceKind stored = GetSpawnSource(zdo);
                if (stored != CreatureSpawnSourceKind.Unknown)
                {
                    return stored;
                }
            }
        }

        if (IsManagedSpawn(character))
        {
            return CreatureSpawnSourceKind.Managed;
        }

        return character.IsTamed()
            ? CreatureSpawnSourceKind.TamedRestore
            : CreatureSpawnSourceKind.Unknown;
    }

    internal static CreatureSpawnSourceKind GetSpawnSource(ZDO zdo)
    {
        if (zdo == null)
        {
            return CreatureSpawnSourceKind.Unknown;
        }

        int stored = zdo.GetInt(SpawnSourceKey, 0);
        return stored != 0 && Enum.IsDefined(typeof(CreatureSpawnSourceKind), stored)
            ? (CreatureSpawnSourceKind)stored
            : CreatureSpawnSourceKind.Unknown;
    }

    internal static IEnumerator WrapSourceContext(IEnumerator inner, CreatureSpawnSourceKind source)
    {
        while (true)
        {
            object current;
            BeginSourceContext(source);
            try
            {
                if (!inner.MoveNext())
                {
                    yield break;
                }

                current = inner.Current;
            }
            finally
            {
                EndSourceContext();
            }

            yield return current;
        }
    }

    internal static bool IsBloodMagicItem(ItemDrop.ItemData? item)
    {
        try
        {
            return item?.m_shared != null && item.m_shared.m_skillType == Skills.SkillType.BloodMagic;
        }
        catch
        {
            return false;
        }
    }

    internal static void ForgetCharacter(Character character)
    {
        if (character == null)
        {
            return;
        }

        int id = character.GetInstanceID();
        ManagedSpawnCharacterIds.Remove(id);
        CommandSpawnCharacterIds.Remove(id);
        SpawnedCharacters.RemoveAll(candidate => candidate == null || candidate == character);
    }

    internal static void ResetRuntimeState()
    {
        SpawnedCharacters.Clear();
        ManagedSpawnCharacterIds.Clear();
        CommandSpawnCharacterIds.Clear();
        SourceContexts.Clear();
        SpawnContextDepth = 0;
    }

    private static void MarkSpawnSource(Character character, CreatureSpawnSourceKind source)
    {
        if (source == CreatureSpawnSourceKind.Command)
        {
            CommandSpawnCharacterIds.Add(character.GetInstanceID());
        }

        ZNetView? nview = character.m_nview;
        if (nview == null || !nview.IsValid())
        {
            return;
        }

        ZDO zdo = nview.GetZDO();
        if (zdo == null)
        {
            return;
        }

        zdo.Set(SpawnSourceKey, (int)source);
    }
}

[HarmonyPatch(typeof(Character), "OnDestroy")]
internal static class CreatureManagerCharacterOnDestroyPatch
{
    private static void Prefix(Character __instance)
    {
        CreatureConsoleCommands.CompletePendingLoadoutSpawn(__instance, started: false);
        CreatureTargeting.ForgetCharacter(__instance);
        CreatureSpawnBlocker.ForgetCharacter(__instance);
        CreatureManagerSpawnLifecycle.ForgetCharacter(__instance);
        CreatureLevelManager.ForgetCharacter(__instance);
        CreatureKarmaManager.ForgetCharacter(__instance);
        CreatureModifierManager.ForgetCharacter(__instance);
    }
}

[HarmonyPatch(typeof(ZNetScene), "OnDestroy")]
internal static class CreatureManagerZNetSceneOnDestroyPatch
{
    private static void Prefix()
    {
        CreatureDomainManager.NotifyGameDataUnavailable();
        CreatureAppearanceRuntime.Reset();
        CreatureEpicMmoHud.Reset();
        CreatureManagerSpawnLifecycle.ResetRuntimeState();
        CreatureSpawnBlocker.ResetRuntimeState();
        CreatureTargeting.ResetRuntimeState();
        CreatureKarmaManager.ResetRuntimeState();
        CreatureModifierManager.ResetRuntimeState();
        CreatureLevelManager.ResetRuntimeState();
    }
}

[HarmonyPatch(typeof(Character), nameof(Character.Start))]
internal static class CreatureManagerCharacterStartPatch
{
    private static void Postfix(Character __instance)
    {
        CreatureManagerCharacterLifecycle.ApplyLevelAndModifiers(__instance);
    }
}

[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.Start))]
internal static class CreatureManagerHumanoidStartPatch
{
    private static void Postfix(Humanoid __instance)
    {
        CreatureModifierManager.ValidateStartedLoadout(__instance);
        if (!CreatureConsoleCommands.CompletePendingLoadoutSpawn(__instance, started: true)) return;
        CreatureAppearanceRuntime.Initialize(__instance);
        CreatureManagerCharacterLifecycle.ApplyLevelAndModifiers(__instance);
    }
}

[HarmonyPatch(typeof(Humanoid), "OnRagdollCreated")]
internal static class CreatureManagerHumanoidOnRagdollCreatedRandomHairPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Humanoid __instance, Ragdoll ragdoll)
    {
        CreatureAppearanceRuntime.ApplyToRagdoll(__instance, ragdoll);
    }
}

[HarmonyPatch(typeof(Ragdoll), nameof(Ragdoll.Setup))]
internal static class CreatureManagerRagdollSetupVisualScalePatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Ragdoll __instance)
    {
        CreatureDomainManager.ApplyConfiguredRagdollScale(__instance);
    }
}

[HarmonyPatch(typeof(Growup), "GrowUpdate")]
internal static class CreatureManagerGrowupGrowUpdatePatch
{
    private static void Prefix(Growup __instance, out bool __state)
    {
        __state = ShouldTrackExplicitLevel(__instance);
        if (__state)
        {
            var source = CreatureNecromancerSpawn.IsRaised(__instance.m_nview.GetZDO())
                ? CreatureSpawnSourceKind.Raised : CreatureSpawnSourceKind.Growup;
            CreatureManagerSpawnLifecycle.BeginSourceContext(source);
            CreatureLevelManager.BeginExplicitExternalLevelContext("growup", __instance.GetComponent<Character>());
        }
    }

    private static Exception? Finalizer(Exception? __exception, bool __state)
    {
        if (__state)
        {
            CreatureLevelManager.EndExplicitExternalLevelContext();
            CreatureManagerSpawnLifecycle.EndSourceContext();
        }

        return __exception;
    }

    private static bool ShouldTrackExplicitLevel(Growup growup)
    {
        if (growup == null || growup.m_nview == null || !growup.m_nview.IsValid() || !growup.m_nview.IsOwner())
        {
            return false;
        }

        return growup.m_baseAI != null &&
               growup.m_baseAI.GetTimeSinceSpawned().TotalSeconds > growup.m_growTime;
    }
}

[HarmonyPatch(typeof(EggGrow), "GrowUpdate")]
internal static class CreatureManagerEggGrowUpdatePatch
{
    private static void Prefix(EggGrow __instance, out bool __state)
    {
        __state = ShouldTrackExplicitLevel(__instance);
        if (__state)
        {
            CreatureManagerSpawnLifecycle.BeginSourceContext(CreatureSpawnSourceKind.Egg);
            CreatureLevelManager.BeginExplicitExternalLevelContext("egggrow");
        }
    }

    private static Exception? Finalizer(Exception? __exception, bool __state)
    {
        if (__state)
        {
            CreatureLevelManager.EndExplicitExternalLevelContext();
            CreatureManagerSpawnLifecycle.EndSourceContext();
        }

        return __exception;
    }

    private static bool ShouldTrackExplicitLevel(EggGrow eggGrow)
    {
        if (eggGrow == null || eggGrow.m_nview == null || !eggGrow.m_nview.IsValid() || !eggGrow.m_nview.IsOwner())
        {
            return false;
        }

        if (eggGrow.m_item == null || eggGrow.m_item.m_itemData.m_stack > 1 || ZNet.instance == null)
        {
            return false;
        }

        float growStart = eggGrow.m_nview.GetZDO().GetFloat(ZDOVars.s_growStart);
        return growStart > 0f && ZNet.instance.GetTimeSeconds() > growStart + eggGrow.m_growTime;
    }
}

[HarmonyPatch(typeof(Procreation), "Procreate")]
internal static class CreatureManagerProcreationProcreatePatch
{
    private static void Prefix(Procreation __instance, out bool __state)
    {
        __state = ShouldTrackExplicitLevel(__instance);
        if (__state)
        {
            CreatureManagerSpawnLifecycle.BeginSourceContext(CreatureSpawnSourceKind.Breeding);
            CreatureLevelManager.BeginExplicitExternalLevelContext("procreation");
        }
    }

    private static Exception? Finalizer(Exception? __exception, bool __state)
    {
        if (__state)
        {
            CreatureLevelManager.EndExplicitExternalLevelContext();
            CreatureManagerSpawnLifecycle.EndSourceContext();
        }

        return __exception;
    }

    private static bool ShouldTrackExplicitLevel(Procreation procreation)
    {
        if (procreation == null || procreation.m_nview == null || !procreation.m_nview.IsValid() || !procreation.m_nview.IsOwner())
        {
            return false;
        }

        return procreation.m_tameable != null &&
               procreation.m_tameable.IsTamed() &&
               procreation.IsPregnant() &&
               procreation.IsDue();
    }
}

[HarmonyPatch(typeof(Character), "RPC_SetTamed", typeof(long), typeof(bool))]
internal static class CreatureManagerCharacterTamenessPatch
{
    private static void Prefix(Character __instance, out bool __state) => __state = __instance.IsTamed();

    private static void Postfix(Character __instance, bool __state)
    {
        if (__instance.IsTamed() != __state) CreatureLevelManager.OnTamenessChanged(__instance);
    }
}

[HarmonyPatch(typeof(Character), nameof(Character.SetLevel))]
internal static class CreatureManagerCharacterSetLevelPatch
{
    private static void Prefix(Character __instance, out float __state)
    {
        __state = CreatureLevelManager.CaptureStoredHealthDeficit(__instance);
    }

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Character __instance, int level, float __state)
    {
        // Finish CM-owned assignments once at their caller, after all external postfixes.
        if (CreatureLevelManager.IsSettingManagedLevel(__instance) || CreaturePovCompatibility.IsBloodLevelWrite(__instance))
        {
            return;
        }

        level = __instance.GetLevel();
        if (CreatureManagerSpawnLifecycle.IsCommandSpawn(__instance))
        {
            CreatureLevelManager.TryAdoptCommandLevel(__instance, level);
        }
        else if (!CreatureLevelManager.TryAdoptContextualExternalLevel(__instance, level))
        {
            CreatureLevelManager.RestoreConfiguredLevel(__instance, level);
        }

        CreatureLevelManager.ApplyRuntimeVisuals(__instance);
        if (CreatureLevelManager.HasManagedLevel(__instance))
        {
            CreatureModifierManager.TryRollModifiers(__instance);
        }

        CreatureLevelManager.RestoreStoredHealthDeficit(__instance, __state);
        CreatureModifierManager.RefreshStoredReapingScale(__instance);
    }
}

[HarmonyPatch(typeof(LevelEffects), "SetupLevelVisualization")]
internal static class CreatureManagerLevelEffectsSetupLevelVisualizationPatch
{
    private static bool Prefix(LevelEffects __instance, int level)
    {
        return !CreatureLevelManager.TryApplyRotatedLevelEffects(__instance, level);
    }
}

[HarmonyPatch]
internal static class CreatureManagerAttackLevelDamageFactorPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(Attack),
            "GetLevelDamageFactor",
            "CreatureManager level damage replacement",
            Type.EmptyTypes);
        if (method != null)
        {
            yield return method;
        }
    }

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Attack __instance, ref float __result)
    {
        if (CreatureLevelManager.ReplacesVanillaLevelDamage(__instance?.m_character))
        {
            __result = 1f;
        }
    }
}

[HarmonyPatch]
internal static class CreatureManagerUndodgeableAttackScopePatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (string methodName in new[]
                 {
                     "DoMeleeAttack",
                     "DoAreaAttack",
                     "ProjectileAttackTriggered"
                 })
        {
            MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
                typeof(Attack),
                methodName,
                "Undodgeable attack handling",
                Type.EmptyTypes);
            if (method != null)
            {
                yield return method;
            }
        }
    }

    [HarmonyPriority(Priority.Last)]
    private static void Prefix(
        Attack __instance,
        MethodBase __originalMethod,
        out CreatureModifierManager.UndodgeableScopeState __state)
    {
        CreatureModifierManager.UndodgeableSourcePath sourcePath = __originalMethod.Name switch
        {
            "DoMeleeAttack" => CreatureModifierManager.UndodgeableSourcePath.Melee,
            "DoAreaAttack" => CreatureModifierManager.UndodgeableSourcePath.Area,
            _ => CreatureModifierManager.UndodgeableSourcePath.None
        };
        __state = CreatureModifierManager.BeginUndodgeableAttackScope(__instance, sourcePath);
    }

    [HarmonyPriority(Priority.First)]
    private static Exception? Finalizer(
        Exception? __exception,
        ref CreatureModifierManager.UndodgeableScopeState __state)
    {
        CreatureModifierManager.EndUndodgeableScope(ref __state);
        return __exception;
    }
}

[HarmonyPatch]
internal static class CreatureManagerUndodgeableProjectileScopePatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(Projectile),
            "IsValidTarget",
            "Undodgeable projectile handling",
            new[] { typeof(IDestructible) });
        if (method != null)
        {
            yield return method;
        }
    }

    [HarmonyPriority(Priority.Last)]
    private static void Prefix(
        Projectile __instance,
        IDestructible destr,
        out CreatureModifierManager.UndodgeableScopeState __state)
    {
        __state = CreatureModifierManager.BeginUndodgeableProjectileScope(__instance, destr);
    }

    [HarmonyPriority(Priority.First)]
    private static Exception? Finalizer(
        Exception? __exception,
        ref CreatureModifierManager.UndodgeableScopeState __state)
    {
        CreatureModifierManager.EndUndodgeableScope(ref __state);
        return __exception;
    }
}

[HarmonyPatch(
    typeof(Projectile),
    nameof(Projectile.OnHit),
    new[] { typeof(Collider), typeof(Vector3), typeof(bool), typeof(Vector3) })]
internal static class CreatureManagerVortexProjectileImpactScopePatch
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(
        Projectile __instance,
        Collider collider,
        bool water,
        out CreatureModifierManager.VortexProjectileImpactScopeState __state)
    {
        __state = CreatureModifierManager.BeginVortexProjectileImpact(__instance, collider, water);
    }

    [HarmonyPriority(Priority.Last)]
    private static Exception? Finalizer(
        Exception? __exception,
        ref CreatureModifierManager.VortexProjectileImpactScopeState __state)
    {
        CreatureModifierManager.EndVortexProjectileImpact(ref __state);
        return __exception;
    }
}

[HarmonyPatch]
internal static class CreatureManagerUndodgeableAoeScopePatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(Aoe),
            "ShouldHit",
            "Undodgeable area-attack handling",
            new[] { typeof(Collider) });
        if (method != null)
        {
            yield return method;
        }
    }

    [HarmonyPriority(Priority.Last)]
    private static void Prefix(
        Aoe __instance,
        Collider collider,
        out CreatureModifierManager.UndodgeableScopeState __state)
    {
        __state = CreatureModifierManager.BeginUndodgeableAoeScope(__instance, collider);
    }

    [HarmonyPriority(Priority.First)]
    private static Exception? Finalizer(
        Exception? __exception,
        ref CreatureModifierManager.UndodgeableScopeState __state)
    {
        CreatureModifierManager.EndUndodgeableScope(ref __state);
        return __exception;
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.IsDodgeInvincible))]
internal static class CreatureManagerUndodgeableDodgeQueryPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Player __instance, ref bool __result)
    {
        CreatureModifierManager.ApplyUndodgeableDodgeOverride(__instance, ref __result);
    }
}

[HarmonyPatch(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) })]
internal static class CreatureManagerUndodgeableDamageScopePatch
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(out CreatureModifierManager.UndodgeableDamageScopeState __state)
    {
        __state = CreatureModifierManager.BeginUndodgeableDamageScope();
    }

    [HarmonyPriority(Priority.Last)]
    private static Exception? Finalizer(
        Exception? __exception,
        ref CreatureModifierManager.UndodgeableDamageScopeState __state)
    {
        CreatureModifierManager.EndUndodgeableDamageScope(ref __state);
        return __exception;
    }
}

[HarmonyPatch(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) })]
internal static class CreatureManagerVortexDirectProjectileDamagePatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(
        Character __instance,
        HitData hit,
        out CreatureModifierManager.VortexDirectProjectileDamageState __state)
    {
        __state = CreatureModifierManager.PrepareVortexDirectProjectileDamage(__instance, hit);
    }

    [HarmonyPriority(Priority.First)]
    private static Exception? Finalizer(
        Exception? __exception,
        ref CreatureModifierManager.VortexDirectProjectileDamageState __state)
    {
        CreatureModifierManager.RestoreVortexDirectProjectileDamage(ref __state);
        return __exception;
    }
}

[HarmonyPatch]
internal static class CreatureManagerUndodgeableDamageDispatchPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(Character),
            nameof(Character.Damage),
            "Undodgeable damage dispatch",
            new[] { typeof(HitData) });
        if (method != null)
        {
            yield return method;
        }
    }

    [HarmonyPriority(Priority.Last)]
    private static void Prefix(Character __instance, HitData hit)
    {
        CreatureModifierManager.ApplyUndodgeableBeforeDamage(__instance, hit);
    }
}

[HarmonyPatch(typeof(Character), "RPC_Damage")]
internal static class CreatureManagerVortexRpcDamageMarkerPatch
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(HitData hit)
    {
        CreatureModifierManager.CaptureVortexProjectileDecision(hit);
    }
}

[HarmonyPatch(typeof(Character), "RPC_Damage")]
internal static class CreatureManagerCharacterRpcDamagePatch
{
    private static bool Prefix(
        Character __instance,
        ref HitData hit,
        out CreatureModifierManager.RpcDamageScopeState __state)
    {
        __state = CreatureModifierManager.BeginRpcDamageScope(__instance, hit);
        return CreatureModifierManager.ApplyDamageModifiers(__instance, hit);
    }

    // Surround the vanilla call first so the captures also surround ADM's replacement.
    [HarmonyBefore("sighsorry.AdditiveDamageModifier")]
    [HarmonyPriority(Priority.Last)]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = instructions.ToList();
        AddVampiricElementCapture(codes);
        FieldInfo? damageField = AccessTools.Field(typeof(HitData), nameof(HitData.m_damage));
        FieldInfo? poisonField = AccessTools.Field(typeof(HitData.DamageTypes), nameof(HitData.DamageTypes.m_poison));
        MethodInfo? capture = AccessTools.Method(
            typeof(CreatureModifierManager),
            nameof(CreatureModifierManager.CapturePostMitigationDelayedDamage));
        if (damageField == null || poisonField == null || capture == null)
        {
            CreatureManagerPlugin.Log.LogError(
                "Failed to resolve delayed-damage capture members; pure poison/fire/spirit modifier support is disabled.");
            return codes;
        }

        List<int> matches = new();
        for (int index = 0; index <= codes.Count - 4; index++)
        {
            if (codes[index].opcode == OpCodes.Ldarg_2 &&
                codes[index + 1].opcode == OpCodes.Ldflda &&
                Equals(codes[index + 1].operand, damageField) &&
                codes[index + 2].opcode == OpCodes.Ldc_R4 &&
                codes[index + 2].operand is float zero &&
                zero == 0f &&
                codes[index + 3].opcode == OpCodes.Stfld &&
                Equals(codes[index + 3].operand, poisonField))
            {
                matches.Add(index);
            }
        }

        if (matches.Count != 1)
        {
            CreatureManagerPlugin.Log.LogError(
                $"Expected one delayed-damage extraction point in Character.RPC_Damage, found {matches.Count}; pure poison/fire/spirit modifier support is disabled.");
            return codes;
        }

        int insertionIndex = matches[0];
        CodeInstruction loadTarget = new(OpCodes.Ldarg_0);
        loadTarget.labels.AddRange(codes[insertionIndex].labels);
        loadTarget.blocks.AddRange(codes[insertionIndex].blocks);
        codes[insertionIndex].labels.Clear();
        codes[insertionIndex].blocks.Clear();
        codes.InsertRange(
            insertionIndex,
            new[]
            {
                loadTarget,
                new CodeInstruction(OpCodes.Ldarg_2),
                new CodeInstruction(OpCodes.Call, capture)
            });
        return codes;
    }

    private static void AddVampiricElementCapture(List<CodeInstruction> codes)
    {
        var blockable = AccessTools.DeclaredField(typeof(HitData), nameof(HitData.m_blockable));
        var resist = AccessTools.DeclaredMethod(typeof(HitData), nameof(HitData.ApplyResistance),
            new[] { typeof(HitData.DamageModifiers), typeof(HitData.DamageModifier).MakeByRefType() });
        int block = codes.FindIndex(c => c.LoadsField(blockable));
        int apply = codes.FindIndex(c => c.Calls(resist));
        if (block < 1 || codes[block - 1].opcode != OpCodes.Ldarg_2 || apply <= block ||
            block != codes.FindLastIndex(c => c.LoadsField(blockable)) || apply != codes.FindLastIndex(c => c.Calls(resist)))
        {
            CreatureManagerPlugin.Log.LogWarning("Could not locate the block and resistance stages of RPC_Damage. Vampiric will heal from direct HP loss only.");
            return;
        }

        InsertCapture(apply + 1, nameof(CreatureModifierManager.CaptureVampiricAfterResistance), moveLabels: false);
        InsertCapture(apply, nameof(CreatureModifierManager.CaptureVampiricBeforeResistance), moveLabels: true);
        InsertCapture(block - 1, nameof(CreatureModifierManager.CaptureVampiricBeforeBlock), moveLabels: true);

        void InsertCapture(int index, string method, bool moveLabels)
        {
            var loadHit = new CodeInstruction(OpCodes.Ldarg_2);
            if (moveLabels)
            {
                loadHit.MoveLabelsFrom(codes[index]);
                loadHit.MoveBlocksFrom(codes[index]);
            }
            codes.InsertRange(index, new[] { loadHit, CodeInstruction.Call(typeof(CreatureModifierManager), method) });
        }
    }

    private static Exception? Finalizer(
        HitData hit,
        CreatureModifierManager.RpcDamageScopeState __state,
        Exception? __exception)
    {
        try
        {
            CreatureModifierManager.EndRpcDamageScope(__state);
        }
        finally
        {
            CreatureModifierManager.ClearTransientDamageContext(hit);
        }

        return __exception;
    }
}

[HarmonyPatch]
internal static class CreatureManagerCharacterApplyPushbackPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(Character),
            "ApplyPushback",
            "Juggernaut cooldown confirmation",
            new[] { typeof(HitData) });
        if (method != null)
        {
            yield return method;
        }
    }

    private static void Postfix(Character __instance, HitData hit)
    {
        CreatureModifierManager.ConfirmKnockbackPush(__instance, hit);
    }
}

[HarmonyPatch]
internal static class CreatureManagerHumanoidBlockStaggerScopePatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(Humanoid),
            "BlockAttack",
            "Staggering block handling",
            new[] { typeof(HitData), typeof(Character) });
        if (method != null)
        {
            yield return method;
        }
    }

    private static void Prefix(Character attacker, out CreatureModifierManager.BlockAttackModifierState __state)
    {
        __state = CreatureModifierManager.BeginBlockAttackModifierScope(attacker);
    }

    // Only this vanilla branch distinguishes a perfect block from an ordinary block.
    // Observe the original field read without changing the stack, branch, or scope restoration.
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var field = AccessTools.Field(typeof(Character), nameof(Character.m_staggerWhenBlocked));
        int read = code.FindIndex(i => i.LoadsField(field));
        if (read > 0 && read + 1 < code.Count && code[read - 1].opcode == OpCodes.Ldarg_2 &&
            (code[read + 1].opcode == OpCodes.Brfalse || code[read + 1].opcode == OpCodes.Brfalse_S) &&
            code.Count(i => i.LoadsField(field)) == 1)
        {
            code.InsertRange(read, new[]
            {
                new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(CreatureModifierManager),
                    nameof(CreatureModifierManager.ShowSuppressedParry)))
            });
        }
        return code;
    }

    private static Exception? Finalizer(Exception? __exception, CreatureModifierManager.BlockAttackModifierState __state)
    {
        CreatureModifierManager.EndBlockAttackModifierScope(__state);
        return __exception;
    }
}

[HarmonyPatch]
internal static class CreatureManagerCharacterBlockStaggerDamagePatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(Character),
            "AddStaggerDamage",
            "Staggering block buildup",
            new[] { typeof(float), typeof(Vector3), typeof(HitData) });
        if (method != null)
        {
            yield return method;
        }
    }

    private static void Prefix(ref float damage)
    {
        CreatureModifierManager.ApplyBlockStaggerBonus(ref damage);
    }

    private static void Postfix(Character __instance, HitData hit, bool __result, bool __runOriginal)
    {
        if (__runOriginal && !__result) CreatureModifierManager.ShowSuppressedStagger(__instance, hit);
    }
}

[HarmonyPatch(
    typeof(Character),
    nameof(Character.ApplyDamage),
    new[] { typeof(HitData), typeof(bool), typeof(bool), typeof(HitData.DamageModifier) })]
internal static class CreatureManagerCharacterApplyDamagePatch
{
    private static bool Prefix(Character __instance, HitData hit, out CreatureModifierManager.ApplyDamageState __state)
    {
        if (CreatureModifierManager.AbsorbSoulboundTick(__instance, hit))
        {
            __state = default;
            return false;
        }

        __state = CreatureModifierManager.BeginApplyDamage(__instance, hit);
        return true;
    }

    [HarmonyPriority(Priority.Last)]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> codes = instructions.ToList();
        MethodInfo? getTotalDamage = AccessTools.Method(
            typeof(HitData),
            nameof(HitData.GetTotalDamage),
            Type.EmptyTypes);
        MethodInfo? resolveDeathward = AccessTools.Method(
            typeof(CreatureModifierManager),
            nameof(CreatureModifierManager.ResolveFinalDeathwardDamage),
            new[] { typeof(Character), typeof(HitData), typeof(float) });
        if (getTotalDamage == null || resolveDeathward == null)
        {
            CreatureManagerPlugin.Log.LogError(
                "Failed to resolve final-damage Deathward members; Deathward lethal prevention is disabled.");
            return codes;
        }

        List<int> matches = new();
        for (int index = 0; index <= codes.Count - 5; index++)
        {
            if (codes[index].opcode == OpCodes.Ldarg_1 &&
                codes[index + 1].Calls(getTotalDamage) &&
                codes[index + 2].opcode == OpCodes.Stloc_1 &&
                codes[index + 3].opcode == OpCodes.Ldloc_1 &&
                codes[index + 4].opcode == OpCodes.Ldc_R4 &&
                codes[index + 4].operand is float threshold &&
                threshold == 0.1f)
            {
                matches.Add(index + 3);
            }
        }

        if (matches.Count != 1)
        {
            CreatureManagerPlugin.Log.LogError(
                $"Expected one final-damage checkpoint in Character.ApplyDamage, found {matches.Count}; Deathward lethal prevention is disabled.");
            return codes;
        }

        int insertionIndex = matches[0];
        CodeInstruction loadTarget = new(OpCodes.Ldarg_0);
        loadTarget.labels.AddRange(codes[insertionIndex].labels);
        loadTarget.blocks.AddRange(codes[insertionIndex].blocks);
        codes[insertionIndex].labels.Clear();
        codes[insertionIndex].blocks.Clear();
        codes.InsertRange(
            insertionIndex,
            new[]
            {
                loadTarget,
                new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldloc_1),
                new CodeInstruction(OpCodes.Call, resolveDeathward),
                new CodeInstruction(OpCodes.Stloc_1)
            });
        return codes;
    }

    private static void Postfix(Character __instance, HitData hit, CreatureModifierManager.ApplyDamageState __state, bool __runOriginal)
    {
        CreatureModifierManager.CompleteApplyDamage(__instance, hit, __state, __runOriginal);
    }

    private static Exception? Finalizer(HitData hit, Exception? __exception)
    {
        if (__exception != null)
        {
            CreatureModifierManager.ClearTransientDamageContext(hit);
        }

        return __exception;
    }
}

[HarmonyPatch(typeof(SE_Poison), nameof(SE_Poison.AddDamage), new[] { typeof(float) })]
internal static class CreatureManagerPoisonSourcePatch
{
    private static void Prefix(SE_Poison __instance, float damage, out bool __state)
    {
        __state = damage > 0f && damage >= __instance.m_damageLeft;
    }

    private static void Postfix(SE_Poison __instance, bool __state, bool __runOriginal)
    {
        CreatureModifierManager.RecordAcceptedStatusContribution(__instance, __state && __runOriginal);
    }
}

[HarmonyPatch(typeof(SE_Burning), nameof(SE_Burning.AddFireDamage), new[] { typeof(float) })]
internal static class CreatureManagerFireSourcePatch
{
    private static void Postfix(SE_Burning __instance, float damage, bool __result, bool __runOriginal)
    {
        CreatureModifierManager.RecordAcceptedStatusContribution(__instance, damage > 0f && __runOriginal && __result);
    }
}

[HarmonyPatch(typeof(SE_Burning), nameof(SE_Burning.AddSpiritDamage), new[] { typeof(float) })]
internal static class CreatureManagerSpiritSourcePatch
{
    private static void Postfix(SE_Burning __instance, float damage, bool __result, bool __runOriginal)
    {
        CreatureModifierManager.RecordAcceptedStatusContribution(__instance, damage > 0f && __runOriginal && __result);
    }
}

[HarmonyPatch(typeof(SE_Poison), nameof(SE_Poison.UpdateStatusEffect), new[] { typeof(float) })]
internal static class CreatureManagerPoisonTickScopePatch
{
    private static void Prefix(
        SE_Poison __instance,
        out CreatureModifierManager.DelayedDamageTickScopeState __state)
    {
        __state = CreatureModifierManager.BeginPoisonDamageTick(__instance);
    }

    private static Exception? Finalizer(
        Exception? __exception,
        CreatureModifierManager.DelayedDamageTickScopeState __state)
    {
        CreatureModifierManager.EndDelayedDamageTick(__state);
        return __exception;
    }
}

[HarmonyPatch(typeof(SE_Burning), nameof(SE_Burning.UpdateStatusEffect), new[] { typeof(float) })]
internal static class CreatureManagerBurningTickScopePatch
{
    private static void Prefix(
        SE_Burning __instance,
        out CreatureModifierManager.DelayedDamageTickScopeState __state)
    {
        __state = CreatureModifierManager.BeginBurningDamageTick(__instance);
    }

    private static Exception? Finalizer(
        Exception? __exception,
        CreatureModifierManager.DelayedDamageTickScopeState __state)
    {
        CreatureModifierManager.EndDelayedDamageTick(__state);
        return __exception;
    }
}

[HarmonyPatch(typeof(Character), nameof(Character.Heal))]
internal static class CreatureManagerCharacterHealPatch
{
    private static void Prefix(Character __instance, ref float __0)
    {
        CreatureModifierManager.ApplyPlayerHealingDebuff(__instance, ref __0);
    }
}

// Have* checks affordability without spending. Local and forwarded costs are charged once
// at the owner's RPC handler, after the game's resource rate has been applied.
[HarmonyPatch]
[HarmonyPriority(Priority.Last)]
internal static class CreatureManagerDisruptiveCostPatch
{
    [HarmonyPrefix, HarmonyPatch(typeof(Player), nameof(Player.HaveStamina), typeof(float))]
    private static void CheckStamina(Player __instance, ref float __0) =>
        CreatureModifierManager.ApplyDisruptiveCost(__instance, ref __0, eitr: false);

    [HarmonyPrefix, HarmonyPatch(typeof(Player), nameof(Player.HaveEitr), typeof(float))]
    private static void CheckEitr(Player __instance, ref float __0) =>
        CreatureModifierManager.ApplyDisruptiveCost(__instance, ref __0, eitr: true);

    [HarmonyPrefix, HarmonyPatch(typeof(Player), "RPC_UseStamina", typeof(long), typeof(float))]
    private static void SpendStamina(Player __instance, ref float __1) =>
        CreatureModifierManager.ApplyDisruptiveCost(__instance, ref __1, eitr: false);

    [HarmonyPrefix, HarmonyPatch(typeof(Player), "RPC_UseEitr", typeof(long), typeof(float))]
    private static void SpendEitr(Player __instance, ref float __1) =>
        CreatureModifierManager.ApplyDisruptiveCost(__instance, ref __1, eitr: true);
}

[HarmonyPatch]
internal static class CreatureManagerPlayerControlDebuffUpdatePatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? update = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(Player),
            "Update",
            "player control debuffs",
            Type.EmptyTypes);
        if (update != null)
        {
            yield return update;
        }
    }

    private static void Postfix(Player __instance)
    {
        if (CreatureModifierManager.ShouldUpdatePlayerControlDebuffs(__instance))
        {
            CreatureModifierManager.UpdatePlayerControlDebuffs(__instance);
        }
    }
}

[HarmonyPatch(typeof(Character), nameof(Character.OnPreDeathAnim))]
internal static class CreatureManagerAnimatedContributionDeathPatch
{
    private static void Postfix(Character __instance, bool __runOriginal)
    {
        if (__runOriginal) CreatureKarmaManager.FreezeAnimatedDeath(__instance);
    }
}

[HarmonyPatch(typeof(Character), nameof(Character.SetHealth), new[] { typeof(float) })]
internal static class CreatureManagerRecoveredContributionPatch
{
    private static void Postfix(Character __instance, float __0, bool __runOriginal)
    {
        if (__runOriginal) CreatureKarmaManager.UnfreezeIfRecovered(__instance, __0);
    }
}

[HarmonyPatch(typeof(Character), "OnDeath")]
internal static class CreatureManagerCharacterOnDeathPatch
{
    private static void Prefix(Character __instance)
    {
        CreatureKarmaManager.DropStoredEnforcerLoot(__instance);
        CreatureKarmaManager.RecentContributions attribution = CreatureKarmaManager.CaptureRecentContributions(__instance);
        CreatureModifierManager.HandleDeath(__instance);
        if (!__instance.IsPlayer())
        {
            CreatureKarmaManager.RecordDeath(__instance, attribution);
        }
    }
}

[HarmonyPatch]
internal static class CreatureManagerCharacterModifierUpdatePatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(Character),
            "CustomFixedUpdate",
            "passive modifier updates",
            new[] { typeof(float) });
        if (method != null)
        {
            yield return method;
        }
    }

    private static void Postfix(Character __instance)
    {
        if (!CreatureModifierManager.NeedsPassiveModifierUpdate(__instance))
        {
            return;
        }

        CreatureModifierManager.UpdatePassiveModifiers(__instance);
    }
}

[HarmonyPatch]
internal static class CreatureManagerPlayerGetBodyArmorPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(Player),
            "GetBodyArmor",
            "Armor Piercing",
            Type.EmptyTypes);
        if (method != null)
        {
            yield return method;
        }
    }

    private static void Postfix(ref float __result)
    {
        CreatureModifierManager.ApplyArmorPiercing(ref __result);
    }
}

[HarmonyPatch]
internal static class CreatureManagerCharacterAnimEventSpeedPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(CharacterAnimEvent),
            "CustomFixedUpdate",
            "Attack Speed animation updates",
            new[] { typeof(float) });
        if (method != null)
        {
            yield return method;
        }
    }

    private static void Postfix(CharacterAnimEvent __instance)
    {
        CreatureModifierManager.ApplyAttackAnimationSpeed(__instance);
    }
}

[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.GetTimeSinceLastAttack))]
internal static class CreatureManagerHumanoidGetTimeSinceLastAttackPatch
{
    private static void Postfix(Humanoid __instance, ref float __result)
    {
        CreatureModifierManager.ApplyMinimumAttackIntervalSpeed(__instance, ref __result);
    }
}

[HarmonyPatch]
internal static class CreatureManagerMonsterAiBlamerFleePatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(MonsterAI),
            nameof(MonsterAI.UpdateAI),
            "Blamer flee behavior",
            new[] { typeof(float) });
        if (method != null)
        {
            yield return method;
        }
    }

    private static void Prefix(MonsterAI __instance, out CreatureModifierManager.BlamerFleeOverrideState __state)
    {
        __state = CreatureModifierManager.BeginBlamerFleeOverride(__instance);
    }

    private static Exception? Finalizer(Exception? __exception, CreatureModifierManager.BlamerFleeOverrideState __state)
    {
        CreatureModifierManager.EndBlamerFleeOverride(__state);
        return __exception;
    }
}

[HarmonyPatch]
internal static class CreatureManagerMonsterAiBlinkAlertPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(MonsterAI),
            nameof(MonsterAI.SetAlerted),
            "Blink alert grace-period tracking",
            new[] { typeof(bool) });
        if (method != null)
        {
            yield return method;
        }
    }

    private static void Prefix(MonsterAI __instance, out bool __state)
    {
        __state = __instance.IsAlerted();
    }

    private static void Postfix(MonsterAI __instance, bool __state)
    {
        CreatureModifierManager.HandleBlinkAlertStateChanged(__instance, __state);
    }
}

[HarmonyPatch]
internal static class CreatureManagerMonsterAiBlinkRangePatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(MonsterAI),
            nameof(MonsterAI.UpdateAI),
            "Blink attack range handling",
            new[] { typeof(float) });
        if (method != null)
        {
            yield return method;
        }
    }

    private static void Prefix(MonsterAI __instance, out CreatureModifierManager.BlinkAttackAiOverrideState? __state)
    {
        __state = CreatureModifierManager.BeginBlinkAttackAiOverride(__instance);
    }

    private static Exception? Finalizer(Exception? __exception, CreatureModifierManager.BlinkAttackAiOverrideState? __state)
    {
        CreatureModifierManager.EndBlinkAttackAiOverride(__state);
        return __exception;
    }
}

[HarmonyPatch]
internal static class CreatureManagerAttackStartSpeedPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(Attack),
            "Start",
            "Blink and Attack Speed attack-start handling",
            new[]
            {
                typeof(Humanoid),
                typeof(Rigidbody),
                typeof(ZSyncAnimation),
                typeof(CharacterAnimEvent),
                typeof(VisEquipment),
                typeof(ItemDrop.ItemData),
                typeof(Attack),
                typeof(float),
                typeof(float)
            });
        if (method != null)
        {
            yield return method;
        }
    }

    private static void Postfix(Attack __instance, Humanoid character, ItemDrop.ItemData weapon, bool __result, bool __runOriginal)
    {
        CreatureModifierManager.TryBlinkOnAttackStart(character, weapon, __result);
        CreatureModifierManager.ApplyAttackIntervalSpeed(character, weapon, __result);
        if (__runOriginal && __result && character && character is not Player &&
            __instance.m_attackType is Attack.AttackType.Horizontal or Attack.AttackType.Vertical or
                Attack.AttackType.Area or Attack.AttackType.Projectile &&
            weapon?.m_shared?.m_aiTargetType == ItemDrop.ItemData.AiTarget.Enemy)
            CreatureCombatApi.NotifyCustomAttack(character);
    }
}

[HarmonyPatch(typeof(Player), "OnDeath")]
internal static class CreatureManagerPlayerOnDeathPatch
{
    private static void Prefix(Player __instance)
    {
        CreatureModifierManager.HandlePlayerDeath(__instance);
    }

    private static void Postfix(Player __instance)
    {
        CreatureKarmaManager.RecordDeath(__instance);
    }
}

[HarmonyPatch]
internal static class CreatureManagerPlayerOnRespawnPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? method = CreatureHarmonyTargetResolver.FindDeclared(
            typeof(Player),
            nameof(Player.OnRespawn),
            "Reaping replay reset after player respawn",
            Type.EmptyTypes);
        if (method != null)
        {
            yield return method;
        }
    }

    private static void Postfix(Player __instance)
    {
        CreatureModifierManager.NotifyPlayerRespawn(__instance);
    }
}

[HarmonyPatch(typeof(EnemyHud), "ShowHud")]
internal static class CreatureManagerEnemyHudShowHudPatch
{
    private static void Prefix(Character c, out bool __state)
    {
        __state = CreatureBossHudOnlyScope.Begin(c);
    }

    private static Exception? Finalizer(Exception? __exception, Character c, bool __state)
    {
        CreatureBossHudOnlyScope.End(c, __state);
        return __exception;
    }
}

[HarmonyPatch(typeof(EnemyHud), "UpdateHuds")]
internal static class CreatureManagerEnemyHudUpdateHudsPatch
{
    private static void Prefix(EnemyHud __instance, out List<Character>? __state)
    {
        __state = CreatureBossHudOnlyScope.Begin(__instance);
    }

    [HarmonyAfter(CreatureEpicMmoHud.PluginGuid)]
    [HarmonyBefore(CreaturePovCompatibility.PluginGuid)]
    private static void Postfix(EnemyHud __instance, List<Character>? __state)
    {
        CreatureModifierManager.UpdateEnemyHuds(__instance);
    }

    private static Exception? Finalizer(Exception? __exception, List<Character>? __state)
    {
        CreatureBossHudOnlyScope.End(__state);
        return __exception;
    }
}

[HarmonyPatch(typeof(EnemyHud), "OnDestroy")]
internal static class CreatureManagerEnemyHudDestroyPatch
{
    private static void Prefix()
    {
        CreatureModifierManager.ResetHudDecorations(EnemyHud.instance);
        CreatureEpicMmoHud.Reset();
        CreaturePovHud.ClearRows();
    }
}

[HarmonyPatch(typeof(EnemyHud), "TestShow")]
internal static class CreatureManagerEnemyHudTestShowPatch
{
    private static void Prefix(Character c, out bool __state)
    {
        __state = CreatureBossHudOnlyScope.Begin(c);
    }

    private static Exception? Finalizer(Exception? __exception, Character c, bool __state)
    {
        CreatureBossHudOnlyScope.End(c, __state);
        return __exception;
    }
}

[HarmonyPatch(typeof(BaseAI), nameof(BaseAI.IsEnemy), new[] { typeof(Character), typeof(Character) })]
internal static class CreatureManagerBaseAiIsEnemyPatch
{
    private static bool Prefix(Character a, Character b, ref bool __result)
    {
        if (!CreatureFactionManager.TryIsEnemy(a, b, out bool isEnemy))
        {
            return true;
        }

        __result = isEnemy;
        return false;
    }
}
