using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Timers;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using JetBrains.Annotations;
using ServerSync;
using UnityEngine;

namespace CreatureManager;

[BepInPlugin(ModGUID, ModName, ModVersion)]
[BepInIncompatibility("org.bepinex.plugins.creaturelevelcontrol")]
[BepInIncompatibility("MidnightsFX.StarLevelSystem")]
[BepInIncompatibility("RustyMods.MonsterDB")]
[BepInIncompatibility("warpalicious.MonsterModifiers")]
public class CreatureManagerPlugin : BaseUnityPlugin
{
    internal const string ModName = "CreatureManager";
    internal const string ModVersion = "1.4.0";
    internal const string Author = "sighsorry";
    private const string LootSection = "5 - Loot";
    private const string AiSection = "6 - AI";
    private const string DiagnosticsSection = "7 - Diagnostics";
    private const string DungeonDiagnosticsKey = "Dungeon Enforcer Diagnostics";
    internal const string ModGUID = $"{Author}.{ModName}";
    private static readonly string ConfigFileName = $"{ModGUID}.cfg";
    private static readonly string ConfigFileFullPath = Paths.ConfigPath + Path.DirectorySeparatorChar + ConfigFileName;
    private readonly Harmony _harmony = new(ModGUID);
    public static ManualLogSource Log { get; private set; } = null!;
    internal static readonly ConfigSync ConfigSync = new(ModGUID)
    {
        DisplayName = ModName,
        CurrentVersion = ModVersion,
        MinimumRequiredVersion = ModVersion,
        ModRequired = true
    };
    private FileSystemWatcher? _watcher;
    private readonly object _reloadLock = new();
    private DateTime _lastConfigReloadTime;
    private const long ReloadDelayTicks = TimeSpan.TicksPerSecond;
    private const float RuntimeMaintenanceInterval = 0.5f;
    private const float ConfigWatcherRetryInterval = 5f;
    private float _nextRuntimeMaintenanceTime;
    private float _nextConfigWatcherRetryTime;
    private bool _configWatcherRetryPending;
    private bool _configHandlersSubscribed;
    private bool _harmonyTouched;
    private bool _feedPatchStarted;
    private bool _serverLocalizationInitializationStarted;
    private bool _domainInitializationStarted;
    private bool _runtimeCleanupPending;
    private bool _awakeCompleted;

    public enum Toggle
    {
        On = 1,
        Off = 0
    }

    public enum TargetSwitchMode
    {
        Off = 0,
        On = 1,
        BossesEnforcersAndPrefabs = 2
    }

    public enum LevelSystemMode
    {
        Off = 0,
        // Keep saved On/1 and Vanilla/2 readable; validation maps them to the current choices.
        On = 1,
        Vanilla = 2,
        ExceptLevel = 3,
        Full = 4
    }

    public enum ModifierLimit
    {
        Off = 0,
        // Keep the old Toggle value readable; config validation normalizes it to Max4.
        On = 1,
        Max2 = 2,
        Max3 = 3,
        Max4 = 4,
        Max1 = 5,
        Max5 = 6,
        Max6 = 7,
        Max7 = 8,
        Max8 = 9
    }

    public enum LevelBiomePreset
    {
        Easy = 0,
        Normal = 1,
        Hard = 2,
        VeryHard = 3,
        None = 4
    }

    public enum KarmaSystemMode
    {
        Off = 0,
        KarmaLevelAndEnforcer = 1,
        KarmaLevelOnly = 2,
        EnforcerOnly = 3
    }

    public enum ModifierIconLayout
    {
        FixedCategorySlots = 0,
        RightPacked = 1
    }

    public enum CharacterLootSystem
    {
        Vanilla = 0,
        CalculateChance = 1
    }

    public void Awake()
    {
        Log = Logger;
        _runtimeCleanupPending = true;
        bool saveOnSet = Config.SaveOnConfigSet;
        Config.SaveOnConfigSet = false;
        try
        {
            _harmonyTouched = true;
            LocalizationManager.Localizer.Load(_harmony);

            _serverConfigLocked = config("1 - General", "Lock Configuration", Toggle.On, Ordered("If on, the configuration is locked and can be changed by server admins only.", 100));
            NormalCreatureNameplateRange = config("1 - General", "Normal Creature Nameplate Range", 30f, Ordered("Distance in meters for normal creature nameplates and health bars. Vanilla is 10. Boss HUD range is not changed by this option.", 90, new AcceptableValueRange<float>(10f, 50f)), synchronizedSetting: false);
            ShowSneakHoverResistances = config("1 - General", "Show Sneak Hover Resistances", Toggle.On, Ordered("If on, sneaking while hovering a non-tamed creature shows non-Normal and non-Ignore damage modifiers under its nameplate. Uses Normal Creature Nameplate Range.", 80), synchronizedSetting: false);
            ModifierHudIconLayout = config("1 - General", "Modifier HUD Icon Layout", ModifierIconLayout.FixedCategorySlots, Ordered("On regular creatures, FixedCategorySlots keeps four category slots in the first row. RightPacked closes gaps. Additional icons wrap after four. With compatible Path of Valheiman, both settings pack icons to the right with PoV modifiers first. Boss bars pack up to ten icons per row. Changes apply locally to visible HUDs.", 70), synchronizedSetting: false);
            ShowOtherPlayerAfflictions = config("1 - General", "Show Affliction Effects on Other Players", Toggle.On, Ordered("Show active CreatureManager affliction particles on other players within 40 m. This client setting never hides your own effects or changes gameplay.", 65), synchronizedSetting: false);
            AdjustEpicMmoLevelBarPosition = config("1 - General", "Adjust EpicMMO LevelBar Position", Toggle.On, Ordered("When EpicMMOSystem is installed on a client, position its regular creature level labels at (70, -15), including recreated labels. Overrides the displayed position even if EpicMMO's server setting specifies other coordinates, without changing its config. Boss, player and mount HUDs are unchanged. Off restores the position recorded before adjustment. Applies live, independently of the level and modifier systems.", 60));
            BlockNearbySpawnsWhileBossActive = config("1 - General", "Block Nearby Spawns While Boss Is Active", Toggle.On, Ordered("Block new ordinary creatures from SpawnSystem, SpawnArea, and CreatureSpawner while a living non-Enforcer boss is in the surrounding near-loaded sectors (using the game's synchronized simulation distance). Checked around the candidate point for SpawnSystem and the spawner position for SpawnArea/CreatureSpawner. Interiors only match the same interior anchor zone. Existing creatures, raid spawns, boss prefabs, direct ability/altar summons, and Enforcer encounters are unchanged. Independent of Karma and level settings; applies on the next spawn attempt.", 50));
            BlockNearbySpawnsWhileEnforcerActive = config("1 - General", "Block Nearby Spawns While Enforcer Is Active", Toggle.On, Ordered("Block new ordinary creatures from SpawnSystem, SpawnArea, and CreatureSpawner while a living Enforcer is in the surrounding near-loaded sectors. Uses the same scope and exclusions as the Boss option. Pending Enforcer reservations do not block. Independent of Karma and level settings; applies on the next spawn attempt.", 49));
            EnableLevelSystem = config("2 - Levels", "Enable Level System", LevelSystemMode.Full, Ordered("Off disables CreatureManager level rules, level damage/health scaling, distance scaling, modifiers, and level visuals. ExceptLevel keeps the levels assigned by the game or other mods, skips CreatureManager level rolls and Karma/Enforcer level bonuses, and applies stat, distance, scale, and modifier rules using the actual level. Full also enables CreatureManager level assignment. In a new default levels.yml, change Global.damagePerLevel from 0.25 to 0.5 to match vanilla per-star damage growth for regular creatures; default health growth already matches vanilla. Other matching rules and modifiers still apply. With no matching scalePerLevel rule, both Full and ExceptLevel use the prefab's original level sizes, including in dungeons; explicit 0 disables star growth, and positive values use CM growth with its dungeon/saddle restrictions. Karma tracking, Enforcer summons, and loot settings remain independent. Explicit spawn-command levels remain available. Changing this setting does not reroll existing creatures.", 100, new AcceptableLevelSystemModes()));
            BiomeLevelPreset = config("2 - Levels", "Biome Level Preset", LevelBiomePreset.Easy, Ordered("Used only when Enable Level System is Full. Easy, Normal, Hard, and VeryHard supply built-in level weights for vanilla biome names. None removes only these built-in weights; YAML level rules and Karma/Enforcer level bonuses still apply. Explicit biome, group, and prefab level rules in levels.yml override the preset. Global.level is the last fallback for non-boss creatures and Enforcers and is commented out in new files; existing YAML is preserved. If enabled, it supplies weights where no more specific rule or preset matches. Full + None keeps game/other-mod levels where no YAML level rule and no Karma/Enforcer bonus applies. None does not change stat, scale, or modifier rules. ExceptLevel ignores both the preset and all YAML level weights.", 90));
            BossesFollowBiomeLevelPreset = config("2 - Levels", "Bosses Follow Biome Level Preset", Toggle.On, Ordered("If on in Full mode, regular bosses use matching top-level biome YAML level weights, then the built-in biome preset, when no Boss, group, or prefab level rule applies. Biome YAML still works with preset None. If off, neither biome fallback applies to bosses. Only level weights are shared; boss stats and modifiers do not inherit top-level biome YAML or Global. Completed creatures are not rerolled.", 85));
            ApplyLevelScaleToSaddleableCreatures = config("2 - Levels", "Apply Level Scale To Saddle-able Creatures", Toggle.On, Ordered("If off, levels.yml scalePerLevel is not applied to creatures that can use a saddle. Native prefab level sizes are preserved when no matching scalePerLevel rule exists.", 70));
            EnableGlobalModifiers = config("2 - Levels", "Global Modifiers", ModifierLimit.Max4, ModifierLimitDescription("Controls non-boss creatures. Karma Enforcers are controlled separately by Enforcer Modifiers.", 69));
            EnableBossModifiers = config("2 - Levels", "Boss Modifiers", ModifierLimit.Max4, ModifierLimitDescription("Controls regular boss creatures. Karma Enforcers are controlled separately by Enforcer Modifiers.", 68));
            EnableEnforcerModifiers = config("2 - Levels", "Enforcer Modifiers", ModifierLimit.Max4, ModifierLimitDescription("Controls Karma Enforcers independently of Global and Boss Modifiers. This does not disable Enforcer summoning, level bonuses, or loot settings.", 67));
            KarmaMode = config("3 - Karma", "Karma System Mode", KarmaSystemMode.KarmaLevelAndEnforcer, Ordered("Off disables Karma runtime processing without deleting stored values. KarmaLevelAndEnforcer enables both features, KarmaLevelOnly disables Enforcer summons, and EnforcerOnly tracks Karma for summons without adding Karma levels to normal spawns.", 100));
            MaximumEnforcersPerSector = config("3 - Karma", "Maximum Enforcers Per Sector", 1, Ordered("Maximum active Enforcers allowed in the same fixed 3x3 Karma neighborhood.", 90, new AcceptableValueRange<int>(1, 20)));
            EnforcerAbandonedDespawnSeconds = config("3 - Karma", "Enforcer Abandonment Despawn Time (s)", 120, Ordered("Seconds without a living player in the fixed 64 m encounter range before the Enforcer is removed without death drops. Summoned minions remain in the world. Dungeon checks require the same interior anchor zone; distance is measured on the XZ plane. Returning players or changing this value reset active timers. Enter an integer from 0 to 1500; 0 disables the feature.", 85, new AcceptableIntegerRangeWithoutSlider(0, 1500)));
            BlockEnforcerWhileBossActive = config("3 - Karma", "Block Enforcer While Boss Is Active", Toggle.On, Ordered("If on, Enforcer summons are blocked while a non-Enforcer boss is active in the same fixed 3x3 Karma neighborhood.", 80));
            BlockKarmaGainWhileBossActive = config("3 - Karma", "Block Karma Gain While Boss Is Active", Toggle.On, Ordered("If on, creature kills do not add Karma while a non-Enforcer boss is alive in the same fixed 3x3 Karma neighborhood. Killing the last active boss can still award Karma.", 75));
            BlockKarmaGainWhileEnforcerActive = config("3 - Karma", "Block Karma Gain While Enforcer Is Active", Toggle.On, Ordered("If on, creature kills do not add Karma while an Enforcer is alive in the same fixed 3x3 Karma neighborhood.", 74));
            BlockOmenEnforcerDuringCooldown = config("3 - Karma", "Block Omen Enforcer During Cooldown", Toggle.Off, Ordered("Off lets Omen summon during the target Karma region's Enforcer cooldown. Turn On to block Omen during that cooldown. In both modes Omen skips the normal summon chance and required Karma, and the regional Enforcer cap still applies.", 73));
            ShowKarmaValueOnMinimap = config("3 - Karma", "Show Karma Value On Minimap", Toggle.On, Ordered("If on, the minimap Karma label includes the current Karma value, for example 'Karma Lv. 2 (137)'.", 70), synchronizedSetting: false);
            MultiplayerHealthIncreasePerPlayer = config("4 - Multiplayer Difficulty", "HP Increase Per Player In Multiplayer (%)", 30f, Ordered("Extra creature effective health per nearby player after the first. Vanilla is 30%. This does not increase max health directly; vanilla applies it by reducing damage taken, while floating damage text generally shows the pre-scaling damage.", 100, new AcceptableValueRange<float>(0f, 200f)));
            MultiplayerDamageIncreasePerPlayer = config("4 - Multiplayer Difficulty", "DMG Increase Per Player In Multiplayer (%)", 4f, Ordered("Extra creature damage per nearby player after the first. Vanilla is 4%.", 90, new AcceptableValueRange<float>(0f, 200f)));
            MultiplayerMaximumPlayerCount = config("4 - Multiplayer Difficulty", "Maximum Player Count For Multiplayer Scaling", 5, Ordered("Maximum nearby player count used by vanilla multiplayer difficulty scaling. Vanilla is 5.", 80, new AcceptableValueRange<int>(1, 25)));
            MigrateConfigSections(Config);
            LootSystem = config(LootSection, "Character Loot System", CharacterLootSystem.CalculateChance, Ordered("CalculateChance keeps the base drop chance and scales successful amounts linearly by stars for non-trophy items with levelMultiplier enabled. Chance-only levelMultiplierNotAmount drops retain the game's chance scaling and unscaled amount. Vanilla preserves existing scaling. One-per-player rewards and explicit Enforcer bonus loot are unchanged. Independent of Enable Level System. Automatically inactive while DropNSpawn is loaded. Can work with Drop That; entries with ScaleByLevel=false are excluded.", 100));
            AdditionalLootChancePerStarCreature = config(LootSection, "Chance For Additional Loot Per Star For Creatures", 50, Ordered("Additional amount percentage per star in CalculateChance mode for non-boss creatures. Expected amount = base amount * (1 + stars * percent / 100); the fractional remainder is rounded up with that probability. Zero removes star scaling for eligible drops. Inactive while DropNSpawn is loaded.", 90, new AcceptableValueRange<int>(0, 100)));
            AdditionalLootChancePerStarBoss = config(LootSection, "Chance For Additional Loot Per Star For Bosses", 50, Ordered("Additional amount percentage per star in CalculateChance mode for characters identified as bosses by the game. Uses the same fractional rounding as creatures. Does not scale one-per-player rewards, trophies, or explicit Enforcer bonus loot. Inactive while DropNSpawn is loaded.", 80, new AcceptableValueRange<int>(0, 100)));
            PlayerTargetSwitching = config(AiSection, "Player Target Switching", TargetSwitchMode.Off, Ordered("On allows all eligible creatures to switch targets. BossesEnforcersAndPrefabs limits switching to bosses, CM Enforcers and the prefabs in Additional Target Switching Prefabs. An alerted, untamed MonsterAI may switch to another sensed, hostile player on a normal target-search tick. One player is sufficient when an animal is the current target. Ongoing attacks, normal pursuit abandonment and ability-specific targeting are preserved. FrozenKing phase 2 is excluded in all modes. Runs on the creature's network owner independently of levels and modifiers. Mode changes clear pending attempts and holds.", 100));
            AdditionalTargetSwitchingPrefabs = config(AiSection, "Additional Target Switching Prefabs", "", Ordered("Additional creatures eligible in BossesEnforcersAndPrefabs mode. Enter exact, case-sensitive prefab names separated by commas, e.g. Troll, Gjall. Leave empty for bosses and CM Enforcers only. Enforcer minions qualify separately by boss status or listed prefab.", 95));
            PlayerTargetSwitchInterval = config(AiSection, "Player Target Switch Interval (s)", 10f, Ordered("Minimum time between extra player-target attempts during combat. The first attempt waits this long; attempts run on the next normal target-search tick. Failed rolls, missing candidates and unreachable selections also consume the interval. Changing this value resets pending attempts.", 90, new AcceptableValueRange<float>(1f, 120f)));
            PlayerTargetSwitchChance = config(AiSection, "Player Target Switch Chance (%)", 25, Ordered("Chance per extra target-selection attempt. A successful roll chooses randomly among other living, hostile players the creature can sense, then checks a path to that selection. 0 disables extra selection. Changing this value resets pending attempts.", 80, new AcceptableValueRange<int>(0, 100)));
            DistantTargetSwitchChanceMultiplier = config(AiSection, "Distant Target Switch Chance Multiplier", 1f, Ordered("Multiplies Player Target Switch Chance up to 100%. The extra chance selects only players more than 8 m from the creature and farther away than its current target. At 25% and 2x, 25% selects from all eligible players and another 25% selects only from the farther players. Set to 1 for the base chance only.", 75, new AcceptableValueRange<float>(1f, 4f)));
            PlayerTargetHoldDuration = config(AiSection, "Player Target Hold Duration (s)", 5f, Ordered("Seconds to retain a valid player chosen by Player Target Switching. Expiry is processed on the next normal target-search tick; ongoing attacks are not interrupted. 0 disables holding; switching attempts still follow the configured interval. Death, lost sensing, a blocked path or normal pursuit abandonment can end a hold early. No new switching attempt occurs during an active hold, even if the switch interval has elapsed. Changing this value clears active holds and restarts the attempt interval.", 70, new AcceptableValueRange<float>(0f, 30f)));
            DungeonEnforcerDiagnostics = config(DiagnosticsSection, DungeonDiagnosticsKey, Toggle.Off, Ordered("Local diagnostic logging for dungeon Enforcer placement. Enable on the server/host to report location, geometry/anchor fallback, placement and reservation outcomes every 30 seconds. Counts are grouped by reason with at most three bounded samples each. Does not change spawn rules or send diagnostics over the network.", 100, categoryOrder: -1), synchronizedSetting: false);
            _configHandlersSubscribed = true;
            PlayerTargetSwitching.SettingChanged += ResetTargetingConfiguration;
            AdditionalTargetSwitchingPrefabs.SettingChanged += ReloadTargetSwitchingPrefabs;
            CreatureTargeting.SetAdditionalPrefabs(AdditionalTargetSwitchingPrefabs.Value);
            DungeonEnforcerDiagnostics.SettingChanged += ResetDungeonDiagnostics;
            PlayerTargetSwitchInterval.SettingChanged += ResetTargetingConfiguration;
            PlayerTargetSwitchChance.SettingChanged += ResetTargetingConfiguration;
            DistantTargetSwitchChanceMultiplier.SettingChanged += ResetTargetingConfiguration;
            PlayerTargetHoldDuration.SettingChanged += ResetTargetingConfiguration;
            KarmaMode.SettingChanged += CreatureKarmaManager.OnKarmaModeChanged;
            EnableLevelSystem.SettingChanged += ReloadLevelConfiguration;
            BiomeLevelPreset.SettingChanged += ReloadLevelConfiguration;
            NormalCreatureNameplateRange.SettingChanged += ApplyRuntimeConfigValues;
            MultiplayerHealthIncreasePerPlayer.SettingChanged += ApplyRuntimeConfigValues;
            MultiplayerDamageIncreasePerPlayer.SettingChanged += ApplyRuntimeConfigValues;
            MultiplayerMaximumPlayerCount.SettingChanged += ApplyRuntimeConfigValues;
            _ = ConfigSync.AddLockingConfigEntry(_serverConfigLocked);

            Assembly assembly = Assembly.GetExecutingAssembly();
            _harmony.PatchAll(assembly);
            _feedPatchStarted = true;
            CreatureManagerFeedLikeGrandmaPokeballReleasePatch.ApplyIfAvailable(_harmony);
            _serverLocalizationInitializationStarted = true;
            CreatureServerLocalization.Initialize(ConfigSync);
            _domainInitializationStarted = true;
            CreatureDomainManager.Initialize(ConfigSync);
            SetupWatcher();

            Config.Save();
            CreatureLevelManager.RegisterRpcs();
            CreatureModifierManager.RegisterRpcs();
            CreatureCombatApi.Start();
            _awakeCompleted = true;
        }
        catch
        {
            CleanupRuntime(saveConfig: false);
            throw;
        }
        finally
        {
            Config.SaveOnConfigSet = saveOnSet;
        }
    }

    private static void ApplyRuntimeConfigValues(object sender, EventArgs args)
    {
        CreatureGameSettings.ApplyAll();
    }

    private static void ResetTargetingConfiguration(object sender, EventArgs args)
    {
        CreatureTargeting.ResetRuntimeState();
    }

    private static void ReloadTargetSwitchingPrefabs(object sender, EventArgs args) =>
        CreatureTargeting.SetAdditionalPrefabs(AdditionalTargetSwitchingPrefabs.Value);

    private static void ResetDungeonDiagnostics(object sender, EventArgs args)
        => CreatureKarmaManager.DungeonDiagnostics.Reset();

    private static void MigrateConfigSections(ConfigFile file)
    {
        // BepInEx holds values from disk here until Bind consumes them.
        if (AccessTools.Property(typeof(ConfigFile), "OrphanedEntries")?.GetValue(file)
                is not Dictionary<ConfigDefinition, string> pending || pending.Count == 0) return;

        pending.Remove(new ConfigDefinition("5 - Modifiers", "Blink Alert Grace Period (s)"));
        pending.Remove(new ConfigDefinition("5 - Modifiers", "Reflection Damage Cap"));

        void Move(ConfigDefinition oldKey, string section)
        {
            if (!pending.TryGetValue(oldKey, out string value)) return;
            var newKey = new ConfigDefinition(section, oldKey.Key);
            if (!pending.ContainsKey(newKey)) pending.Add(newKey, value);
            pending.Remove(oldKey);
        }

        foreach (ConfigDefinition key in new List<ConfigDefinition>(pending.Keys))
        {
            if (key.Section == "6 - Loot") Move(key, LootSection);
            else if (key.Section == "7 - AI") Move(key, AiSection);
        }
        // Prefer the current diagnostics setting, then the most recent former section.
        Move(new ConfigDefinition("8 - Diagnostics", DungeonDiagnosticsKey), DiagnosticsSection);
        Move(new ConfigDefinition("3 - Karma", DungeonDiagnosticsKey), DiagnosticsSection);
    }

    private static void ReloadLevelConfiguration(object sender, EventArgs args)
    {
        CreatureDomainManager.RequestConfigurationReload();
    }

    private void Update()
    {
        CreatureServerLocalization.Update();
        CreatureDomainManager.Update();
        TryRecoverConfigWatcher();
        CreatureVoidcaller.Update();
        CreatureAfflictionVisual.UpdateRemoteOrbits();
        if (Time.time < _nextRuntimeMaintenanceTime)
        {
            return;
        }

        _nextRuntimeMaintenanceTime = Time.time + RuntimeMaintenanceInterval;
        CreatureAfflictionVisual.RefreshPlayers();
        CreaturePassiveVisual.Refresh();
        CreatureNecromancerDeaths.RegisterRpcs();
        CreatureNecromancerDeaths.Tick();
        CreatureNecromancer.UpdatePresentation();
        CreatureManagerFeedLikeGrandmaPokeballReleasePatch.ApplyIfAvailable(_harmony, lateAttempt: true);
        CreatureLevelManager.RegisterRpcs();
        CreatureKarmaManager.RegisterRpcs();
        CreatureModifierManager.RegisterRpcs();
        CreatureLevelManager.UpdatePendingApplications();
        CreatureModifierManager.PruneServerNetworkState();
        CreatureKarmaManager.UpdateSummons();
    }

    private void OnDestroy()
    {
        CleanupRuntime(saveConfig: _awakeCompleted);
        _awakeCompleted = false;
    }

    private void CleanupRuntime(bool saveConfig)
    {
        CreatureCombatApi.Stop();
        if (_configHandlersSubscribed)
        {
            _configHandlersSubscribed = false;
            TryCleanup("unsubscribe configuration handlers", UnsubscribeConfigHandlers);
        }

        FileSystemWatcher? watcher = _watcher;
        _watcher = null;
        _configWatcherRetryPending = false;
        _nextConfigWatcherRetryTime = 0f;
        if (watcher != null)
        {
            TryCleanup("dispose the configuration watcher", watcher.Dispose);
        }

        if (saveConfig)
        {
            TryCleanup("save the configuration", () => SaveWithRespectToConfigSet());
        }

        if (_domainInitializationStarted)
        {
            _domainInitializationStarted = false;
            TryCleanup("dispose the YAML domain manager", CreatureDomainManager.Dispose);
        }

        if (_serverLocalizationInitializationStarted)
        {
            _serverLocalizationInitializationStarted = false;
            TryCleanup("dispose server localization", CreatureServerLocalization.Dispose);
        }

        if (_runtimeCleanupPending)
        {
            _runtimeCleanupPending = false;
            TryCleanup("remove the Karma minimap HUD", CreatureKarmaMinimapHud.Clear);
            TryCleanup("restore EpicMMO level label positions", CreatureEpicMmoHud.Reset);
            TryCleanup("remove Path of Valheiman compatibility", CreaturePovCompatibility.Reset);
            TryCleanup("reset spawn lifecycle state", CreatureManagerSpawnLifecycle.ResetRuntimeState);
            TryCleanup("reset spawn blocker candidates", CreatureSpawnBlocker.ResetRuntimeState);
            TryCleanup("reset AI target switching", CreatureTargeting.ResetRuntimeState);
            TryCleanup("reset Karma runtime state", CreatureKarmaManager.ResetRuntimeState);
            TryCleanup("reset modifier runtime state", CreatureModifierManager.ResetRuntimeState);
            TryCleanup("reset level runtime state", CreatureLevelManager.ResetRuntimeState);
            TryCleanup("reset loot compatibility notice", CreatureLoot.ResetRuntimeState);
        }

        if (_feedPatchStarted)
        {
            _feedPatchStarted = false;
            TryCleanup("reset FeedLikeGrandma compatibility state", CreatureManagerFeedLikeGrandmaPokeballReleasePatch.Reset);
        }

        if (_harmonyTouched)
        {
            _harmonyTouched = false;
            TryCleanup("remove Harmony patches", _harmony.UnpatchSelf);
        }
    }

    private static void UnsubscribeConfigHandlers()
    {
        if (PlayerTargetSwitching != null) PlayerTargetSwitching.SettingChanged -= ResetTargetingConfiguration;
        if (AdditionalTargetSwitchingPrefabs != null) AdditionalTargetSwitchingPrefabs.SettingChanged -= ReloadTargetSwitchingPrefabs;
        if (DungeonEnforcerDiagnostics != null) DungeonEnforcerDiagnostics.SettingChanged -= ResetDungeonDiagnostics;
        if (PlayerTargetSwitchInterval != null) PlayerTargetSwitchInterval.SettingChanged -= ResetTargetingConfiguration;
        if (PlayerTargetSwitchChance != null) PlayerTargetSwitchChance.SettingChanged -= ResetTargetingConfiguration;
        if (DistantTargetSwitchChanceMultiplier != null) DistantTargetSwitchChanceMultiplier.SettingChanged -= ResetTargetingConfiguration;
        if (PlayerTargetHoldDuration != null) PlayerTargetHoldDuration.SettingChanged -= ResetTargetingConfiguration;
        if (KarmaMode != null) KarmaMode.SettingChanged -= CreatureKarmaManager.OnKarmaModeChanged;
        if (EnableLevelSystem != null) EnableLevelSystem.SettingChanged -= ReloadLevelConfiguration;
        if (BiomeLevelPreset != null) BiomeLevelPreset.SettingChanged -= ReloadLevelConfiguration;
        if (NormalCreatureNameplateRange != null) NormalCreatureNameplateRange.SettingChanged -= ApplyRuntimeConfigValues;
        if (MultiplayerHealthIncreasePerPlayer != null) MultiplayerHealthIncreasePerPlayer.SettingChanged -= ApplyRuntimeConfigValues;
        if (MultiplayerDamageIncreasePerPlayer != null) MultiplayerDamageIncreasePerPlayer.SettingChanged -= ApplyRuntimeConfigValues;
        if (MultiplayerMaximumPlayerCount != null) MultiplayerMaximumPlayerCount.SettingChanged -= ApplyRuntimeConfigValues;
    }

    private void TryCleanup(string operation, Action cleanup)
    {
        try
        {
            cleanup();
        }
        catch (Exception ex)
        {
            Logger.LogError($"Failed to {operation} during CreatureManager shutdown: {ex}");
        }
    }

    private void SetupWatcher()
    {
        FileSystemWatcher? replacement = null;
        try
        {
            replacement = new FileSystemWatcher(Paths.ConfigPath, ConfigFileName)
            {
                IncludeSubdirectories = true,
                SynchronizingObject = ThreadingHelper.SynchronizingObject
            };
            replacement.Changed += ReadConfigValues;
            replacement.Created += ReadConfigValues;
            replacement.Renamed += ReadConfigValues;
            replacement.Error += OnConfigWatcherError;
            replacement.EnableRaisingEvents = true;

            FileSystemWatcher? previous = _watcher;
            _watcher = replacement;
            replacement = null;
            previous?.Dispose();
            _configWatcherRetryPending = false;
            _nextConfigWatcherRetryTime = 0f;
        }
        catch (Exception ex)
        {
            replacement?.Dispose();
            _configWatcherRetryPending = true;
            _nextConfigWatcherRetryTime = Time.unscaledTime + ConfigWatcherRetryInterval;
            Log.LogError($"Failed to create the configuration watcher; retrying in {ConfigWatcherRetryInterval:0} seconds: {ex.Message}");
        }
    }

    private void OnConfigWatcherError(object sender, ErrorEventArgs args)
    {
        if (!_runtimeCleanupPending || !ReferenceEquals(sender, _watcher))
        {
            return;
        }

        Log.LogWarning(
            $"Configuration watcher lost file events and will be rebuilt: {args.GetException().Message}");
        FileSystemWatcher? broken = _watcher;
        _watcher = null;
        try
        {
            broken?.Dispose();
        }
        catch (Exception ex)
        {
            Log.LogWarning($"Failed to dispose the broken configuration watcher: {ex.Message}");
        }

        SetupWatcher();
        if (_watcher != null)
        {
            ReloadConfigValues(force: true);
        }
    }

    private void TryRecoverConfigWatcher()
    {
        if (!_configWatcherRetryPending || _watcher != null || Time.unscaledTime < _nextConfigWatcherRetryTime)
        {
            return;
        }

        SetupWatcher();
        if (_watcher != null)
        {
            ReloadConfigValues(force: true);
        }
    }

    private void ReadConfigValues(object sender, FileSystemEventArgs e)
    {
        if (!_runtimeCleanupPending || !ReferenceEquals(sender, _watcher))
        {
            return;
        }

        ReloadConfigValues(force: false);
    }

    private void ReloadConfigValues(bool force)
    {
        DateTime now = DateTime.Now;
        long time = now.Ticks - _lastConfigReloadTime.Ticks;
        if (!force && time < ReloadDelayTicks)
        {
            return;
        }

        lock (_reloadLock)
        {
            if (!File.Exists(ConfigFileFullPath))
            {
                Log.LogWarning("Config file does not exist. Skipping reload.");
                return;
            }

            try
            {
                Log.LogDebug("Reloading configuration...");
                SaveWithRespectToConfigSet(true);
                Log.LogInfo("Configuration reload complete.");
            }
            catch (Exception ex)
            {
                Log.LogError($"Error reloading configuration: {ex.Message}");
            }
        }

        _lastConfigReloadTime = now;
    }

    private void SaveWithRespectToConfigSet(bool reload = false)
    {
        bool originalSaveOnSet = Config.SaveOnConfigSet;
        Config.SaveOnConfigSet = false;
        try
        {
            if (reload)
            {
                Config.Reload();
            }

            Config.Save();
        }
        finally
        {
            Config.SaveOnConfigSet = originalSaveOnSet;
        }
    }
    #region ConfigOptions

    private static ConfigEntry<Toggle> _serverConfigLocked = null!;
    internal static ConfigEntry<float> NormalCreatureNameplateRange = null!;
    internal static ConfigEntry<Toggle> ShowSneakHoverResistances = null!;
    internal static ConfigEntry<ModifierIconLayout> ModifierHudIconLayout = null!;
    internal static ConfigEntry<Toggle> ShowOtherPlayerAfflictions = null!;
    internal static ConfigEntry<Toggle> AdjustEpicMmoLevelBarPosition = null!;
    internal static ConfigEntry<LevelSystemMode> EnableLevelSystem = null!;
    internal static ConfigEntry<Toggle> ApplyLevelScaleToSaddleableCreatures = null!;
    internal static ConfigEntry<LevelBiomePreset> BiomeLevelPreset = null!;
    internal static ConfigEntry<Toggle> BossesFollowBiomeLevelPreset = null!;
    internal static ConfigEntry<ModifierLimit> EnableGlobalModifiers = null!;
    internal static ConfigEntry<ModifierLimit> EnableBossModifiers = null!;
    internal static ConfigEntry<ModifierLimit> EnableEnforcerModifiers = null!;
    internal static ConfigEntry<KarmaSystemMode> KarmaMode = null!;
    internal static ConfigEntry<int> MaximumEnforcersPerSector = null!;
    internal static ConfigEntry<Toggle> DungeonEnforcerDiagnostics = null!;
    internal static ConfigEntry<int> EnforcerAbandonedDespawnSeconds = null!;
    internal static ConfigEntry<Toggle> BlockEnforcerWhileBossActive = null!;
    internal static ConfigEntry<Toggle> BlockKarmaGainWhileBossActive = null!;
    internal static ConfigEntry<Toggle> BlockKarmaGainWhileEnforcerActive = null!;
    internal static ConfigEntry<Toggle> BlockNearbySpawnsWhileBossActive = null!;
    internal static ConfigEntry<Toggle> BlockNearbySpawnsWhileEnforcerActive = null!;
    internal static ConfigEntry<Toggle> BlockOmenEnforcerDuringCooldown = null!;
    internal static ConfigEntry<Toggle> ShowKarmaValueOnMinimap = null!;
    internal static ConfigEntry<float> MultiplayerHealthIncreasePerPlayer = null!;
    internal static ConfigEntry<float> MultiplayerDamageIncreasePerPlayer = null!;
    internal static ConfigEntry<int> MultiplayerMaximumPlayerCount = null!;
    internal static ConfigEntry<CharacterLootSystem> LootSystem = null!;
    internal static ConfigEntry<int> AdditionalLootChancePerStarCreature = null!;
    internal static ConfigEntry<int> AdditionalLootChancePerStarBoss = null!;
    internal static ConfigEntry<TargetSwitchMode> PlayerTargetSwitching = null!;
    internal static ConfigEntry<string> AdditionalTargetSwitchingPrefabs = null!;
    internal static ConfigEntry<float> PlayerTargetSwitchInterval = null!;
    internal static ConfigEntry<int> PlayerTargetSwitchChance = null!;
    internal static ConfigEntry<float> DistantTargetSwitchChanceMultiplier = null!;
    internal static ConfigEntry<float> PlayerTargetHoldDuration = null!;

    private sealed class AcceptableLevelSystemModes : AcceptableValueBase
    {
        // Expose only the current choices in ConfigurationManager, as for modifier limits.
        [UsedImplicitly] public LevelSystemMode[] AcceptableValues { get; } = new[]
            { LevelSystemMode.Off, LevelSystemMode.ExceptLevel, LevelSystemMode.Full };

        internal AcceptableLevelSystemModes() : base(typeof(LevelSystemMode)) { }

        public override object Clamp(object value)
        {
            return value is LevelSystemMode.Vanilla ? LevelSystemMode.ExceptLevel :
                IsValid(value) ? value : LevelSystemMode.Full;
        }

        public override bool IsValid(object value)
        {
            return value is LevelSystemMode.Off or LevelSystemMode.ExceptLevel or LevelSystemMode.Full;
        }

        public override string ToDescriptionString()
        {
            return "# Acceptable values: Off, ExceptLevel, Full\n# Legacy On is read as Full; Vanilla is read as ExceptLevel";
        }
    }

    private static ConfigDescription ModifierLimitDescription(string description, int order)
    {
        return Ordered(description + " Max1 to Max8 limit new automatic rolls. Each group can roll one effect. At Max5 and above, successful groups can roll a second, distinct effect using the remaining weights. First rolls take priority and ties above the cap are reduced randomly. Existing, inherited, restored, and explicitly forced modifiers are not trimmed or rerolled. Off disables rolls, effects, and modifier HUD icons without deleting stored modifiers. Legacy On means Max4.",
            order, new AcceptableModifierLimits());
    }

    private sealed class AcceptableModifierLimits : AcceptableValueBase
    {
        // ConfigurationManager reads this property before falling back to Enum.GetValues.
        [UsedImplicitly] public ModifierLimit[] AcceptableValues { get; } = new[]
            { ModifierLimit.Max8, ModifierLimit.Max7, ModifierLimit.Max6, ModifierLimit.Max5, ModifierLimit.Max4, ModifierLimit.Max3, ModifierLimit.Max2, ModifierLimit.Max1, ModifierLimit.Off };

        internal AcceptableModifierLimits() : base(typeof(ModifierLimit)) { }

        public override object Clamp(object value)
        {
            return IsValid(value) ? value : ModifierLimit.Max4;
        }

        public override bool IsValid(object value)
        {
            return value is ModifierLimit limit && Array.IndexOf(AcceptableValues, limit) >= 0;
        }

        public override string ToDescriptionString()
        {
            return "# Acceptable values: Max8, Max7, Max6, Max5, Max4, Max3, Max2, Max1, Off\n# Legacy On is read as Max4";
        }
    }

    private static ConfigDescription Ordered(string description, int order, AcceptableValueBase? acceptableValues = null, int? categoryOrder = null)
    {
        return new ConfigDescription(description, acceptableValues, new object[]
        {
            new ConfigurationManagerAttributes
            {
                Order = order,
                CategoryOrder = categoryOrder
            }
        });
    }

    private ConfigEntry<T> config<T>(string group, string name, T value, ConfigDescription description, bool synchronizedSetting = true)
    {
        ConfigDescription extendedDescription = new(description.Description + (synchronizedSetting ? " [Synced with Server]" : " [Not Synced with Server]"), description.AcceptableValues, description.Tags);
        ConfigEntry<T> configEntry = Config.Bind(group, name, value, extendedDescription);

        SyncedConfigEntry<T> syncedConfigEntry = ConfigSync.AddConfigEntry(configEntry);
        syncedConfigEntry.SynchronizedConfig = synchronizedSetting;

        return configEntry;
    }

    private class ConfigurationManagerAttributes
    {
        [UsedImplicitly] public int? Order = null!;
        [UsedImplicitly] public int? CategoryOrder;
    }

    private sealed class AcceptableIntegerRangeWithoutSlider : AcceptableValueBase
    {
        private readonly int _minimum;
        private readonly int _maximum;

        internal AcceptableIntegerRangeWithoutSlider(int minimum, int maximum)
            : base(typeof(int))
        {
            if (minimum >= maximum)
            {
                throw new ArgumentException("minimum must be lower than maximum", nameof(minimum));
            }

            _minimum = minimum;
            _maximum = maximum;
        }

        public override object Clamp(object value)
        {
            int integer = (int)value;
            return Math.Max(_minimum, Math.Min(_maximum, integer));
        }

        public override bool IsValid(object value)
        {
            return value is int integer && integer >= _minimum && integer <= _maximum;
        }

        public override string ToDescriptionString()
        {
            return $"# Acceptable value range: From {_minimum} to {_maximum}";
        }
    }

    #endregion
}
