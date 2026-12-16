using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using ServerSync;
using UnityEngine;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using Object = UnityEngine.Object;

namespace CreatureManager;

internal static class CreatureDomainManager
{
    private const long ReloadDebounceTicks = TimeSpan.TicksPerSecond / 4;
    private const long SyncedApplyDebounceTicks = TimeSpan.TicksPerSecond / 10;
    private const int SyncedYamlBundleVersion = 8; // Earlier readers could apply companion-only stats to wild creatures.
    private const string ReferenceLogicVersion = "2026-12-16-creature-attack-links";
    private const string MainTextureProperty = "_MainTex";
    private const string RagdollCloneSuffix = "_CreatureManagerRagdoll";
    private static readonly object Sync = new();
    private static readonly ISerializer Serializer = new SerializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
        .Build();
    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .Build();

    private static ConfigSync? ConfigSync;
    private static CustomSyncedValue<string>? SyncedYamlBundle;
    private static FileSystemWatcher? Watcher;
    private static DateTime PendingDiskReloadTime = DateTime.MaxValue;
    private static DateTime PendingSyncedApplyTime = DateTime.MaxValue;
    private static DateTime PendingTextureRefreshTime = DateTime.MaxValue;
    private static bool DiskReloadPending;
    private static bool SyncedApplyPending;
    private static bool TextureRefreshPending;
    private static bool GameDataRefreshPending;
    private static bool SuppressSyncedApply;
    private static bool RemoteBundleReady;
    private static bool WatcherResetPending;
    private static DefinitionSnapshot ActiveSnapshot = new();
    private static CreatureTextureSync.ManifestData? ApplyingRemoteTextureManifest;
    private static readonly Dictionary<string, Vector3> EquipmentVisualScales = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, GameObject[]> RandomHairPrefabsByCreature = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, CreatureAppearanceRuntimeState> AppearanceByCreature = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, CreatureAppearanceRuntimeState> InheritedAppearanceByClone = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, CreatureAppearanceRuntimeState> AppearanceByRagdollPrefab = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, GameObject> ManagedRagdollPrefabs = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, GameObject> RagdollCloneSources = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Vector3> OriginalRagdollScales = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, RagdollScaleRuntimeState> RagdollScalesByPrefab = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, RagdollScaleRuntimeState> InheritedRagdollScales = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, RagdollTextureRuntimeState[]> RagdollTexturesByPrefab = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, RagdollTextureRuntimeState[]> InheritedRagdollTextures = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<int> AppliedRagdollTextureVisuals = new();
    private static readonly HashSet<string> SuccessfullyAppliedDefinitionTargets = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<(int RendererId, int MaterialIndex), TextureMaterialOverride> TextureMaterialOverrides = new();
    private static readonly MaterialPropertyBlock RagdollTexturePropertyBlock = new();
    private static bool GameDataReady;
    private static bool ActiveDefinitionsApplied;
    private static bool LoadedHumanoidsRefreshedForCurrentGameData;
    private static bool ReferenceCaptureAttemptedForCurrentGameData;
    private static ReferenceFileSnapshot? CapturedReferenceFiles;
    private static int PendingGameDataRefreshFrame = int.MaxValue;

    private sealed class TextureMaterialOverride
    {
        internal Renderer Renderer = null!;
        internal int MaterialIndex;
        internal Material Original = null!;
        internal Material Generated = null!;
        internal bool Active;
    }

    private sealed class RagdollScaleRuntimeState
    {
        internal readonly Vector3 FinalScale;
        internal readonly Vector3 EquipmentScale;

        internal RagdollScaleRuntimeState(Vector3 finalScale, Vector3 equipmentScale)
        {
            FinalScale = finalScale;
            EquipmentScale = equipmentScale;
        }
    }

    private sealed class RagdollTextureRuntimeState
    {
        internal readonly string RendererName;
        internal readonly int MaterialIndex;
        internal readonly Texture Texture;

        internal RagdollTextureRuntimeState(string rendererName, int materialIndex, Texture texture)
        {
            RendererName = rendererName;
            MaterialIndex = materialIndex;
            Texture = texture;
        }
    }

    internal sealed class CreatureAppearanceRuntimeState
    {
        internal readonly string? Hair;
        internal readonly string? Beard;
        internal readonly Vector3? HairColor;
        internal readonly Vector3? SkinColor;
        internal readonly int? ModelIndex;

        internal CreatureAppearanceRuntimeState(
            string? hair,
            string? beard,
            Vector3? hairColor,
            Vector3? skinColor,
            int? modelIndex)
        {
            Hair = hair;
            Beard = beard;
            HairColor = hairColor;
            SkinColor = skinColor;
            ModelIndex = modelIndex;
        }

        internal bool HasSpecifiedFields =>
            Hair != null ||
            Beard != null ||
            HairColor.HasValue ||
            SkinColor.HasValue ||
            ModelIndex.HasValue;
    }

    private sealed class DefinitionSnapshot
    {
        internal List<FactionDefinition> Factions = new();
        internal List<LevelDefinition> Levels = new();
        internal List<AiDefinition> Ai = new();
        internal List<AttackDefinition> Attacks = new();
        internal List<ProjectileDefinition> Projectiles = new();
        internal List<CreatureDefinition> Creatures = new();
        internal string KarmaYaml = "";
        internal CreatureTextureSync.ManifestData TextureManifest = CreatureTextureSync.CreateEmptyManifest();
        internal CreatureTextureSync.ServerSnapshot? ServerTextures;
    }

    private sealed class SyncedYamlBundleData
    {
        public int Version { get; set; }
        public List<FactionDefinition>? Factions { get; set; }
        public List<LevelDefinition>? Levels { get; set; }
        public List<AiDefinition>? Ai { get; set; }
        public List<AttackDefinition>? Attacks { get; set; }
        public List<ProjectileDefinition>? Projectiles { get; set; }
        public List<CreatureDefinition>? Creatures { get; set; }
        public string? Karma { get; set; }
        public CreatureTextureSync.ManifestData? Textures { get; set; }
    }

    internal static string ConfigDirectoryPath => Path.Combine(Paths.ConfigPath, CreatureManagerPlugin.ModName);
    internal static string CacheDirectoryPath => Path.Combine(ConfigDirectoryPath, "cache");
    internal static string TextureDirectoryPath => Path.Combine(ConfigDirectoryPath, "textures");
    internal static string FactionConfigurationPath => Path.Combine(ConfigDirectoryPath, "factions.yml");
    internal static string LevelConfigurationPath => Path.Combine(ConfigDirectoryPath, "levels.yml");
    internal static string ModifierConfigurationPath => Path.Combine(ConfigDirectoryPath, "modifier.yml");
    internal static string KarmaConfigurationPath => Path.Combine(ConfigDirectoryPath, "karma.yml");
    internal static string AiConfigurationPath => Path.Combine(ConfigDirectoryPath, "ai.yml");
    internal static string AiReferenceConfigurationPath => Path.Combine(ConfigDirectoryPath, "ai.reference.yml");
    internal static string AttackConfigurationPath => Path.Combine(ConfigDirectoryPath, "attacks.yml");
    internal static string AttackSampleConfigurationPath => Path.Combine(ConfigDirectoryPath, "attacks.sample.yml");
    internal static string AttackReferenceConfigurationPath => Path.Combine(ConfigDirectoryPath, "attacks.reference.yml");
    internal static string ProjectileConfigurationPath => Path.Combine(ConfigDirectoryPath, "projectile.yml");
    internal static string ProjectileReferenceConfigurationPath => Path.Combine(ConfigDirectoryPath, "projectile.reference.yml");
    internal static string CreatureLoadoutReferenceConfigurationPath => Path.Combine(ConfigDirectoryPath, "creatureLoadout.reference.txt");
    internal static string TextureReferenceConfigurationPath => Path.Combine(ConfigDirectoryPath, "textures.reference.txt");
    internal static string LevelVisualReferenceConfigurationPath => Path.Combine(ConfigDirectoryPath, "levelVisual.reference.yml");
    internal static string CreatureConfigurationPath => Path.Combine(ConfigDirectoryPath, "creatures.yml");
    internal static string CreatureSampleConfigurationPath => Path.Combine(ConfigDirectoryPath, "creatures.sample.yml");
    internal static string ReferenceConfigurationPath => Path.Combine(ConfigDirectoryPath, "creatures.reference.yml");
    internal static string FullScaffoldConfigurationPath => Path.Combine(ConfigDirectoryPath, "creatures.full.yml");
    private static string ReferenceStatePath => Path.Combine(CacheDirectoryPath, ".reference-state.txt");

    internal static void Initialize(ConfigSync configSync)
    {
        ConfigSync = configSync;
        ActiveDefinitionsApplied = false;
        RemoteBundleReady = false;
        LoadedHumanoidsRefreshedForCurrentGameData = false;
        SyncedYamlBundle = new CustomSyncedValue<string>(configSync, "YamlBundle", "", 100);
        SyncedYamlBundle.ValueChanged += RequestSyncedYamlApply;
        configSync.SourceOfTruthChanged += OnSourceOfTruthChanged;
        CreatureTextureSync.ClientManifestReady += OnClientTextureManifestReady;

        EnsureDirectoriesAndDefaultFiles();
        if (configSync.IsSourceOfTruth)
        {
            LoadDefinitionsFromDisk(assignSyncedValue: true);
        }
        else
        {
            CreatureTextureSync.BeginRemoteSession();
            RequestSyncedYamlApply();
        }
        SetupWatcher();
        CreatureConsoleCommands.Register();
    }

    internal static void Dispose()
    {
        NotifyGameDataUnavailable();

        if (SyncedYamlBundle != null)
        {
            SyncedYamlBundle.ValueChanged -= RequestSyncedYamlApply;
            SyncedYamlBundle = null;
        }

        if (ConfigSync != null)
        {
            ConfigSync.SourceOfTruthChanged -= OnSourceOfTruthChanged;
            ConfigSync = null;
        }

        CreatureTextureSync.ClientManifestReady -= OnClientTextureManifestReady;
        CreatureTextureSync.ResetRuntimeState();

        DiskReloadPending = false;
        SyncedApplyPending = false;
        TextureRefreshPending = false;
        GameDataRefreshPending = false;
        PendingDiskReloadTime = DateTime.MaxValue;
        PendingSyncedApplyTime = DateTime.MaxValue;
        PendingTextureRefreshTime = DateTime.MaxValue;
        PendingGameDataRefreshFrame = int.MaxValue;
        SuppressSyncedApply = false;
        RemoteBundleReady = false;
        WatcherResetPending = false;
        ReferenceCaptureAttemptedForCurrentGameData = false;
        CapturedReferenceFiles = null;
        Watcher?.Dispose();
        Watcher = null;
        lock (Sync)
        {
            ActiveSnapshot = new DefinitionSnapshot();
        }

        CreatureTextureRegistry.Dispose();
    }

    internal static void RequestConfigurationReload()
    {
        if (ConfigSync?.IsSourceOfTruth == false)
        {
            return;
        }

        DiskReloadPending = true;
        PendingDiskReloadTime = DateTime.UtcNow.AddTicks(ReloadDebounceTicks);
    }

    internal static void Update()
    {
        CreatureTextureSync.Update();
        if (!DiskReloadPending && !SyncedApplyPending && !TextureRefreshPending && !GameDataRefreshPending)
        {
            return;
        }

        if (GameDataRefreshPending && Time.frameCount >= PendingGameDataRefreshFrame)
        {
            CompletePendingGameDataRefresh();
        }

        DateTime now = DateTime.UtcNow;
        if (DiskReloadPending && now >= PendingDiskReloadTime)
        {
            DiskReloadPending = false;
            PendingDiskReloadTime = DateTime.MaxValue;
            TextureRefreshPending = false;
            PendingTextureRefreshTime = DateTime.MaxValue;
            if (ConfigSync?.IsSourceOfTruth != false)
            {
                LoadDefinitionsFromDisk(assignSyncedValue: true);
                if (WatcherResetPending)
                {
                    WatcherResetPending = false;
                    SetupWatcher();
                }
            }
        }

        if (SyncedApplyPending && now >= PendingSyncedApplyTime)
        {
            SyncedApplyPending = false;
            PendingSyncedApplyTime = DateTime.MaxValue;
            TextureRefreshPending = false;
            PendingTextureRefreshTime = DateTime.MaxValue;
            ApplySyncedYaml();
            if (WatcherResetPending)
            {
                WatcherResetPending = false;
                SetupWatcher();
            }
        }

        if (TextureRefreshPending && !DiskReloadPending && !SyncedApplyPending && now >= PendingTextureRefreshTime)
        {
            TextureRefreshPending = false;
            PendingTextureRefreshTime = DateTime.MaxValue;
            ApplyDefinitionsToGameData();
            if (WatcherResetPending)
            {
                WatcherResetPending = false;
                SetupWatcher();
            }
        }
    }

    internal static void NotifyGameDataAvailable(bool objectDbFinalized = false)
    {
        if (!HasGameDataInstances())
        {
            return;
        }

        GameDataReady = true;
        CreatureKarmaManager.InvalidateBossBlockerDiscovery();
        CreatureConsoleCommands.InvalidateSpawnAutocompleteOptions();
        CreatureAssetOwnerCatalog.InvalidateMappings();
        GameDataRefreshPending = true;
        PendingGameDataRefreshFrame = objectDbFinalized
            ? Time.frameCount
            : Math.Min(PendingGameDataRefreshFrame, Time.frameCount + 1);
        if (objectDbFinalized)
        {
            CompletePendingGameDataRefresh();
        }
    }

    private sealed class DefinitionApplyCheckpoint
    {
        internal readonly Dictionary<string, CreatureAppearanceRuntimeState> InheritedAppearances =
            new(InheritedAppearanceByClone, StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, GameObject> RagdollSources =
            new(RagdollCloneSources, StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, Vector3> OriginalRagdollScaleValues =
            new(OriginalRagdollScales, StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, RagdollScaleRuntimeState> InheritedRagdollScaleValues =
            new(InheritedRagdollScales, StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, RagdollTextureRuntimeState[]> InheritedRagdollTextureValues =
            new(InheritedRagdollTextures, StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<(int RendererId, int MaterialIndex), TextureMaterialOverride> TextureOverrides =
            new(TextureMaterialOverrides);
    }

    private static void CompletePendingGameDataRefresh()
    {
        if (!GameDataRefreshPending || !HasGameDataInstances())
        {
            return;
        }

        GameDataRefreshPending = false;
        PendingGameDataRefreshFrame = int.MaxValue;
        CaptureReferenceConfigurationFilesIfNeeded();
        WriteCapturedReferenceConfigurationFilesIfNeeded();
        if (ConfigSync?.IsSourceOfTruth == false && !RemoteBundleReady)
        {
            RequestSyncedYamlApply();
        }

        ApplyDefinitionsToGameData();
    }

    internal static void NotifyGameDataUnavailable()
    {
        CreaturePrefabBaseline.RestoreAllAndClear();
        CreatureFleeTiming.Reset();
        DisposeTextureOverrides();
        ClearActiveDefinitionSideState();
        InheritedAppearanceByClone.Clear();
        RagdollCloneSources.Clear();
        OriginalRagdollScales.Clear();
        InheritedRagdollScales.Clear();
        InheritedRagdollTextures.Clear();
        SuccessfullyAppliedDefinitionTargets.Clear();
        ActiveDefinitionsApplied = false;
        CreaturePrefabRegistry.ResetOwnedClones();
        CreatureConsoleCommands.InvalidateSpawnAutocompleteOptions();
        CreatureAssetOwnerCatalog.InvalidateMappings();
        if (ConfigSync?.IsSourceOfTruth == false)
        {
            // A client can reconnect from one remote server to another without a
            // SourceOfTruthChanged transition. Drop only volatile generation state here;
            // content-addressed files remain available for the next manifest.
            CreatureTextureSync.BeginRemoteSession();
        }
        else
        {
            CreatureTextureSync.ResetClientState();
        }

        // Texture overrides and ragdoll tracking above have now been detached, making this the
        // safe point to release synchronized Unity textures from superseded generations.
        CreatureTextureRegistry.PruneInactiveSynchronizedTextures();
        CreatureTextureRegistry.InvalidateResourceTextures();
        GameDataReady = false;
        LoadedHumanoidsRefreshedForCurrentGameData = false;
        ReferenceCaptureAttemptedForCurrentGameData = false;
        CapturedReferenceFiles = null;
        RemoteBundleReady = false;
        SyncedApplyPending = false;
        GameDataRefreshPending = false;
        PendingSyncedApplyTime = DateTime.MaxValue;
        PendingGameDataRefreshFrame = int.MaxValue;
        TextureRefreshPending = false;
        PendingTextureRefreshTime = DateTime.MaxValue;
    }

    internal static void LoadDefinitionsFromDisk(bool assignSyncedValue)
    {
        if (GameDataRefreshPending)
        {
            RequestConfigurationReload();
            return;
        }

        EnsureDirectoriesAndDefaultFiles();
        if (!TryBuildDiskSnapshot(out DefinitionSnapshot snapshot) ||
            !CreatureKarmaManager.TryParseYaml(snapshot.KarmaYaml, KarmaConfigurationPath, out CreatureKarmaManager.ParsedConfiguration karma))
        {
            CreatureManagerPlugin.Log.LogWarning("Keeping the complete last-known-good CreatureManager configuration because at least one local YAML domain is invalid.");
            return;
        }

        string? serializedBundle = null;
        if (assignSyncedValue)
        {
            if (!TrySerializeAndVerifyBundle(snapshot, out serializedBundle, out DefinitionSnapshot verifiedSnapshot))
            {
                CreatureManagerPlugin.Log.LogWarning("Keeping the complete last-known-good CreatureManager configuration because the synchronized YAML bundle did not round-trip.");
                return;
            }

            snapshot = verifiedSnapshot;
            if (!CreatureKarmaManager.TryParseYaml(snapshot.KarmaYaml, "local synchronized YAML bundle", out karma))
            {
                CreatureManagerPlugin.Log.LogWarning("Keeping the complete last-known-good CreatureManager configuration because Karma did not survive the synchronized YAML bundle round-trip.");
                return;
            }
        }

        if (!TryBeginDefinitionClonePreparation(
                snapshot,
                "local YAML bundle",
                out bool clonePreparationStarted))
        {
            CreatureManagerPlugin.Log.LogWarning(
                "Keeping the complete last-known-good CreatureManager configuration because its clones could not be prepared.");
            return;
        }

        bool keepPreparedClones = false;
        bool keepServerTextures = false;
        string? previousSyncedBundle = null;
        bool synchronizedBundlePublished = false;
        CreatureTextureSync.ServerSnapshot? previousServerTextures = null;
        bool serverTexturesInstalled = false;
        try
        {
            if (snapshot.ServerTextures == null)
            {
                CreatureManagerPlugin.Log.LogError(
                    "Cannot publish the synchronized YAML bundle because its server texture snapshot is missing.");
                return;
            }

            previousServerTextures = CreatureTextureSync.InstallServerSnapshot(snapshot.ServerTextures);
            serverTexturesInstalled = true;
            if (serializedBundle != null)
            {
                SuppressSyncedApply = true;
                try
                {
                    if (SyncedYamlBundle == null)
                    {
                        CreatureManagerPlugin.Log.LogError("Cannot publish the synchronized YAML bundle because ServerSync is not initialized.");
                        return;
                    }

                    previousSyncedBundle = SyncedYamlBundle.Value;
                    if (!string.Equals(previousSyncedBundle, serializedBundle, StringComparison.Ordinal))
                    {
                        SyncedYamlBundle.AssignLocalValue(serializedBundle);
                        synchronizedBundlePublished = true;
                    }
                }
                catch (Exception ex)
                {
                    CreatureManagerPlugin.Log.LogError($"Failed to publish the synchronized YAML bundle; keeping the complete last-known-good configuration: {ex.Message}");
                    return;
                }
                finally
                {
                    SuppressSyncedApply = false;
                }

                SyncedApplyPending = false;
                PendingSyncedApplyTime = DateTime.MaxValue;
            }

            if (!TrySetActiveDefinitions(snapshot, "local YAML bundle", clonePreparationStarted))
            {
                // Restore the blobs before republishing their manifest so an old-root request
                // can never observe the rollback bundle without its matching snapshot.
                if (serverTexturesInstalled)
                {
                    CreatureTextureSync.RestoreServerSnapshot(previousServerTextures);
                    serverTexturesInstalled = false;
                }

                if (synchronizedBundlePublished && SyncedYamlBundle != null && previousSyncedBundle != null)
                {
                    SuppressSyncedApply = true;
                    try
                    {
                        SyncedYamlBundle.AssignLocalValue(previousSyncedBundle);
                    }
                    catch (Exception ex)
                    {
                        CreatureManagerPlugin.Log.LogError(
                            $"Failed to restore the previous synchronized YAML bundle after the local definition transaction was rejected: {ex.Message}");
                    }
                    finally
                    {
                        SuppressSyncedApply = false;
                    }
                }

                return;
            }

            CreatureKarmaManager.CommitParsedConfiguration(karma);
            keepPreparedClones = true;
            keepServerTextures = true;
        }
        finally
        {
            if (serverTexturesInstalled && !keepServerTextures)
            {
                CreatureTextureSync.RestoreServerSnapshot(previousServerTextures);
            }

            EndDefinitionClonePreparation(clonePreparationStarted, keepPreparedClones);
        }
    }

    internal static bool TryWriteReferenceConfigurationFile(string scope, out string path, out string error)
    {
        if (scope == "levelvisual")
        {
            CreatureAssetOwnerCatalog.RefreshMappings();
            path = LevelVisualReferenceConfigurationPath;
            return TryWriteGeneratedFile(path, CreatureReferenceWriter.BuildLevelVisualReferenceYaml, "level visual reference YAML", out error);
        }

        // Manual rewrites must use the same pre-override data as automatic exports.
        // Live prefabs may already include local edits or a synchronized server bundle.
        ReferenceFileSnapshot? snapshot = CapturedReferenceFiles;
        if (snapshot == null)
        {
            path = "";
            error = "No pre-override reference is available. Load a local world or run the command on the host. No file was changed.";
            return false;
        }

        string content;
        (path, content) = scope switch
        {
            "creature" => (ReferenceConfigurationPath, snapshot.CreatureYaml),
            "ai" => (AiReferenceConfigurationPath, snapshot.AiYaml),
            "attack" => (AttackReferenceConfigurationPath, snapshot.AttackYaml),
            "loadout" => (CreatureLoadoutReferenceConfigurationPath, snapshot.CreatureLoadout),
            "projectile" => (ProjectileReferenceConfigurationPath, snapshot.ProjectileYaml),
            "texture" => (TextureReferenceConfigurationPath, snapshot.TextureReference),
            _ => throw new ArgumentOutOfRangeException(nameof(scope))
        };
        return TryWriteGeneratedFile(path, () => content, scope + " reference", out error);
    }

    internal static bool TryWriteFullScaffoldConfigurationFile(out string path, out string error)
    {
        path = FullScaffoldConfigurationPath;
        return TryWriteGeneratedFile(path, CreatureReferenceWriter.BuildFullScaffoldYaml, "creature full scaffold YAML", out error);
    }

    private static bool TryWriteGeneratedFile(string path, Func<string> buildContent, string label, out string error)
    {
        error = "";
        if (!IsGameDataReady())
        {
            error = "Creature game data is not ready yet.";
            return false;
        }

        try
        {
            File.WriteAllText(path, buildContent());
            CreatureManagerPlugin.Log.LogInfo($"Wrote {label} to {path}.");
            return true;
        }
        catch (Exception ex)
        {
            error = $"Failed to write {label}: {ex.Message}";
            CreatureManagerPlugin.Log.LogError($"{error} Path: {path}");
            return false;
        }
    }

    private sealed class ReferenceFileSnapshot
    {
        internal readonly string CreatureYaml;
        internal readonly string AiYaml;
        internal readonly string AttackYaml;
        internal readonly string CreatureLoadout;
        internal readonly string ProjectileYaml;
        internal readonly string TextureReference;
        internal readonly string Signature;

        internal ReferenceFileSnapshot(
            string creatureYaml,
            string aiYaml,
            string attackYaml,
            string creatureLoadout,
            string projectileYaml,
            string textureReference,
            string signature)
        {
            CreatureYaml = creatureYaml;
            AiYaml = aiYaml;
            AttackYaml = attackYaml;
            CreatureLoadout = creatureLoadout;
            ProjectileYaml = projectileYaml;
            TextureReference = textureReference;
            Signature = signature;
        }
    }

    private sealed class CloneMaterializationRequest
    {
        internal readonly string Target;
        internal readonly string Source;
        internal readonly string Domain;

        internal CloneMaterializationRequest(string target, string source, string domain)
        {
            Target = target;
            Source = source;
            Domain = domain;
        }
    }

    private static void CaptureReferenceConfigurationFilesIfNeeded()
    {
        if (ReferenceCaptureAttemptedForCurrentGameData || !IsGameDataReady())
        {
            return;
        }

        ReferenceCaptureAttemptedForCurrentGameData = true;
        if (ConfigSync?.IsSourceOfTruth == false)
        {
            return;
        }

        try
        {
            CreatureAssetOwnerCatalog.RefreshMappings();
            var usage = new CreaturePrefabRegistry.AttackUsage();
            List<GameObject> creatures = CreaturePrefabRegistry.GetCreaturePrefabs();
            List<GameObject> attacks = CreaturePrefabRegistry.GetAttackPrefabs(creatures, usage);
            string creatureYaml = CreatureReferenceWriter.BuildReferenceYaml(creatures, usage);
            string aiYaml = CreatureReferenceWriter.BuildAiReferenceYaml();
            string attackYaml = CreatureReferenceWriter.BuildAttackReferenceYaml(attacks, usage);
            List<GameObject> items = CreaturePrefabRegistry.GetItemPrefabs();
            string creatureLoadoutReference = CreatureReferenceWriter.BuildCreatureLoadoutReferenceText(items);
            string projectileReference = CreatureReferenceWriter.BuildProjectileReferenceYaml(attacks, items);
            string textureReference = CreatureTextureRegistry.BuildTextureReferenceText();
            if (creatureYaml == "[]\n" && aiYaml == "[]\n" && attackYaml == "[]\n" && creatureLoadoutReference == "[]\n" && projectileReference == "[]\n" && textureReference == "[]\n")
            {
                return;
            }

            string signature = ComputeStableSignature(ReferenceLogicVersion + "\n" + creatureYaml + "\n---ai---\n" + aiYaml + "\n---attacks---\n" + attackYaml + "\n---loadout---\n" + creatureLoadoutReference + "\n---projectile---\n" + projectileReference + "\n---textures---\n" + textureReference);
            CapturedReferenceFiles = new ReferenceFileSnapshot(
                creatureYaml,
                aiYaml,
                attackYaml,
                creatureLoadoutReference,
                projectileReference,
                textureReference,
                signature);
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning(
                $"Failed to capture pristine CreatureManager reference data; automatic reference generation is disabled until game data reloads: {ex.Message}");
        }
    }

    private static void WriteCapturedReferenceConfigurationFilesIfNeeded()
    {
        ReferenceFileSnapshot? snapshot = CapturedReferenceFiles;
        if (snapshot == null ||
            ConfigSync?.IsSourceOfTruth == false ||
            ReferenceFilesAreCurrent(snapshot.Signature))
        {
            return;
        }

        try
        {
            File.WriteAllText(ReferenceConfigurationPath, snapshot.CreatureYaml);
            File.WriteAllText(AiReferenceConfigurationPath, snapshot.AiYaml);
            File.WriteAllText(AttackReferenceConfigurationPath, snapshot.AttackYaml);
            File.WriteAllText(CreatureLoadoutReferenceConfigurationPath, snapshot.CreatureLoadout);
            File.WriteAllText(ProjectileReferenceConfigurationPath, snapshot.ProjectileYaml);
            File.WriteAllText(TextureReferenceConfigurationPath, snapshot.TextureReference);
            RecordReferenceSignature(snapshot.Signature);
            CreatureManagerPlugin.Log.LogInfo($"Updated reference files at {ReferenceConfigurationPath}, {AiReferenceConfigurationPath}, {AttackReferenceConfigurationPath}, {CreatureLoadoutReferenceConfigurationPath}, {ProjectileReferenceConfigurationPath}, and {TextureReferenceConfigurationPath}.");
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Failed to update CreatureManager reference files: {ex.Message}");
        }
    }

    internal static bool IsGameDataReady()
    {
        return GameDataReady || HasGameDataInstances();
    }

    internal static bool IsSynchronizedConfigurationReady()
    {
        return ActiveDefinitionsApplied &&
               !GameDataRefreshPending &&
               ((ConfigSync?.IsSourceOfTruth == true && !DiskReloadPending) ||
               (ConfigSync?.IsSourceOfTruth == false &&
                RemoteBundleReady &&
                !SyncedApplyPending));
    }

    private static bool HasGameDataInstances()
    {
        return ZNetScene.instance != null && ObjectDB.instance != null;
    }

    private static bool ReferenceFilesAreCurrent(string signature)
    {
        if (!File.Exists(ReferenceConfigurationPath) ||
            !File.Exists(AiReferenceConfigurationPath) ||
            !File.Exists(AttackReferenceConfigurationPath) ||
            !File.Exists(CreatureLoadoutReferenceConfigurationPath) ||
            !File.Exists(ProjectileReferenceConfigurationPath) ||
            !File.Exists(TextureReferenceConfigurationPath) ||
            !File.Exists(ReferenceStatePath))
        {
            return false;
        }

        try
        {
            string[] lines = File.ReadAllLines(ReferenceStatePath);
            return lines.Length >= 2 &&
                   string.Equals(lines[0], ReferenceLogicVersion, StringComparison.Ordinal) &&
                   string.Equals(lines[1], signature, StringComparison.Ordinal);
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Failed to read reference state '{ReferenceStatePath}': {ex.Message}");
            return false;
        }
    }

    private static void RecordReferenceSignature(string signature)
    {
        try
        {
            Directory.CreateDirectory(CacheDirectoryPath);
            File.WriteAllLines(ReferenceStatePath, new[] { ReferenceLogicVersion, signature });
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Failed to write reference state '{ReferenceStatePath}': {ex.Message}");
        }
    }

    private static string ComputeStableSignature(string value)
    {
        unchecked
        {
            ulong hash = 14695981039346656037UL;
            foreach (char character in value)
            {
                hash ^= character;
                hash *= 1099511628211UL;
            }

            return hash.ToString("X16", CultureInfo.InvariantCulture);
        }
    }

    private static void OnSourceOfTruthChanged(bool isSourceOfTruth)
    {
        if (isSourceOfTruth)
        {
            CreatureTextureSync.ResetClientState();
            RemoteBundleReady = false;
            SyncedApplyPending = false;
            PendingSyncedApplyTime = DateTime.MaxValue;
            WriteCapturedReferenceConfigurationFilesIfNeeded();
            LoadDefinitionsFromDisk(assignSyncedValue: true);
            return;
        }

        DiskReloadPending = false;
        PendingDiskReloadTime = DateTime.MaxValue;
        RemoteBundleReady = false;
        CreatureTextureSync.BeginRemoteSession();
        RequestSyncedYamlApply();
    }

    private static void OnClientTextureManifestReady(string rootHash)
    {
        if (ConfigSync?.IsSourceOfTruth != false)
        {
            return;
        }

        DefinitionSnapshot snapshot;
        lock (Sync)
        {
            snapshot = ActiveSnapshot;
        }

        if (!snapshot.TextureManifest.RootHash.Equals(rootHash, StringComparison.Ordinal))
        {
            return;
        }

        TextureRefreshPending = true;
        PendingTextureRefreshTime = DateTime.UtcNow;
    }

    private static void ApplySyncedYaml()
    {
        if (SyncedYamlBundle == null)
        {
            return;
        }

        if (GameDataRefreshPending)
        {
            RequestSyncedYamlApply();
            return;
        }

        string source = ConfigSync?.IsSourceOfTruth == true ? "local synchronized YAML bundle" : "server synchronized YAML bundle";
        if (!TryDeserializeBundle(SyncedYamlBundle.Value, source, out DefinitionSnapshot snapshot) ||
            !CreatureKarmaManager.TryParseYaml(snapshot.KarmaYaml, source, out CreatureKarmaManager.ParsedConfiguration karma))
        {
            CreatureManagerPlugin.Log.LogWarning($"Keeping the complete last-known-good CreatureManager configuration because {source} is invalid.");
            return;
        }

        if (!TryBeginDefinitionClonePreparation(snapshot, source, out bool clonePreparationStarted))
        {
            CreatureManagerPlugin.Log.LogWarning(
                $"Keeping the complete last-known-good CreatureManager configuration because the clones from {source} could not be prepared.");
            return;
        }

        bool previousRemoteBundleReady = RemoteBundleReady;
        RemoteBundleReady = ConfigSync?.IsSourceOfTruth == false;
        bool committed = false;
        try
        {
            if (!TrySetActiveDefinitions(snapshot, source, clonePreparationStarted))
            {
                RemoteBundleReady = previousRemoteBundleReady;
                return;
            }

            CreatureKarmaManager.CommitParsedConfiguration(karma);
            if (ConfigSync?.IsSourceOfTruth == false &&
                !CreatureTextureSync.AcceptServerManifest(snapshot.TextureManifest, out string textureError))
            {
                CreatureManagerPlugin.Log.LogWarning(
                    $"Kept the last-known-good synchronized textures because the new server manifest could not be staged: {textureError}");
            }

            committed = true;
        }
        finally
        {
            EndDefinitionClonePreparation(clonePreparationStarted, committed);
        }
    }

    private static bool TryBuildDiskSnapshot(out DefinitionSnapshot snapshot)
    {
        snapshot = new DefinitionSnapshot();
        bool factionsLoaded = TryLoadOverrideFiles("factions", CreatureYaml.TryReadDefinitions<FactionDefinition>, out snapshot.Factions);
        bool levelsLoaded = TryLoadLevelDefinitions(out snapshot.Levels);
        bool aiLoaded = TryLoadOverrideFiles("ai", CreatureYaml.TryReadDefinitions<AiDefinition>, out snapshot.Ai);
        bool attacksLoaded = TryLoadOverrideFiles("attacks", CreatureYaml.TryReadDefinitions<AttackDefinition>, out snapshot.Attacks);
        bool projectilesLoaded = TryLoadOverrideFiles("projectile", CreatureYaml.TryReadDefinitions<ProjectileDefinition>, out snapshot.Projectiles);
        bool creaturesLoaded = TryLoadOverrideFiles("creatures", CreatureYaml.TryReadDefinitions<CreatureDefinition>, out snapshot.Creatures);
        StripReferenceMetadata(snapshot);
        bool texturesLoaded = creaturesLoaded && TryBuildServerTextureSnapshot(snapshot);
        bool karmaLoaded = TryReadTextFile(KarmaConfigurationPath, "Karma", out snapshot.KarmaYaml);
        return factionsLoaded && levelsLoaded && aiLoaded && attacksLoaded && projectilesLoaded && creaturesLoaded && texturesLoaded && karmaLoaded;
    }

    private static bool TryBuildServerTextureSnapshot(DefinitionSnapshot snapshot)
    {
        List<string> referencedTextureNames = new();
        foreach (CreatureDefinition definition in snapshot.Creatures.Where(definition => definition.IsEnabled))
        {
            foreach (string textureOverride in definition.Textures ?? Enumerable.Empty<string>())
            {
                if (!TryParseTextureOverride(
                        textureOverride,
                        out _,
                        out _,
                        out string textureName,
                        out string parseError))
                {
                    CreatureManagerPlugin.Log.LogError(
                        $"Failed to collect synchronized textures from creature '{definition.Prefab}': {parseError}");
                    return false;
                }

                referencedTextureNames.Add(textureName);
            }
        }

        if (!CreatureTextureSync.TryBuildServerSnapshot(
                referencedTextureNames,
                out CreatureTextureSync.ServerSnapshot textures,
                out string error))
        {
            CreatureManagerPlugin.Log.LogError(error);
            return false;
        }

        snapshot.ServerTextures = textures;
        snapshot.TextureManifest = textures.GetManifestCopy();
        return true;
    }

    private static bool TryReadTextFile(string path, string domain, out string text)
    {
        text = "";
        try
        {
            if (!File.Exists(path))
            {
                CreatureManagerPlugin.Log.LogError($"{domain} configuration was not found at {path}.");
                return false;
            }

            text = File.ReadAllText(path);
            return true;
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogError($"Failed to read {domain} configuration from {path}: {ex.Message}");
            return false;
        }
    }

    private static bool TrySerializeAndVerifyBundle(DefinitionSnapshot snapshot, out string serialized, out DefinitionSnapshot verified)
    {
        serialized = "";
        verified = new DefinitionSnapshot();
        try
        {
            SyncedYamlBundleData bundle = new()
            {
                Version = SyncedYamlBundleVersion,
                Factions = snapshot.Factions,
                Levels = snapshot.Levels,
                Ai = snapshot.Ai,
                Attacks = snapshot.Attacks,
                Projectiles = snapshot.Projectiles,
                Creatures = snapshot.Creatures,
                Karma = snapshot.KarmaYaml,
                Textures = snapshot.TextureManifest
            };
            serialized = Serializer.Serialize(bundle);
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogError($"Failed to serialize synchronized YAML bundle: {ex.Message}");
            return false;
        }

        if (!TryDeserializeBundle(serialized, "local synchronized YAML bundle round-trip", out verified))
        {
            return false;
        }

        verified.ServerTextures = snapshot.ServerTextures;
        return true;
    }

    private static bool TryDeserializeBundle(string yaml, string source, out DefinitionSnapshot snapshot)
    {
        snapshot = new DefinitionSnapshot();
        if (string.IsNullOrWhiteSpace(yaml))
        {
            CreatureManagerPlugin.Log.LogError($"Failed to read {source}: the bundle is empty.");
            return false;
        }

        try
        {
            CreatureYaml.ValidateUniqueMappingKeysInDocument(yaml, source);
            SyncedYamlBundleData? bundle = Deserializer.Deserialize<SyncedYamlBundleData>(yaml);
            if (bundle == null || bundle.Version != SyncedYamlBundleVersion)
            {
                string actualVersion = bundle == null ? "missing" : bundle.Version.ToString(CultureInfo.InvariantCulture);
                CreatureManagerPlugin.Log.LogError($"Failed to read {source}: expected bundle version {SyncedYamlBundleVersion} but got {actualVersion}.");
                return false;
            }

            if (bundle.Factions == null || bundle.Levels == null || bundle.Ai == null || bundle.Attacks == null || bundle.Projectiles == null ||
                bundle.Creatures == null || bundle.Karma == null || bundle.Textures == null)
            {
                CreatureManagerPlugin.Log.LogError($"Failed to read {source}: all seven configuration domains and the texture manifest must be present.");
                return false;
            }

            if (!CreatureYaml.ValidateDefinitions(bundle.Factions, $"{source}.factions") ||
                !CreatureYaml.ValidateDefinitions(bundle.Levels, $"{source}.levels") ||
                !CreatureYaml.ValidateDefinitions(bundle.Ai, $"{source}.ai") ||
                !CreatureYaml.ValidateDefinitions(bundle.Attacks, $"{source}.attacks") ||
                !CreatureYaml.ValidateDefinitions(bundle.Projectiles, $"{source}.projectile") ||
                !CreatureYaml.ValidateDefinitions(bundle.Creatures, $"{source}.creatures"))
            {
                return false;
            }

            if (!CreatureTextureSync.TryValidateManifest(
                    bundle.Textures,
                    out CreatureTextureSync.ManifestData textureManifest,
                    out string textureError))
            {
                CreatureManagerPlugin.Log.LogError($"Failed to read {source}: {textureError}");
                return false;
            }

            snapshot.Factions = bundle.Factions;
            snapshot.Levels = bundle.Levels;
            snapshot.Ai = bundle.Ai;
            snapshot.Attacks = bundle.Attacks;
            snapshot.Projectiles = bundle.Projectiles;
            snapshot.Creatures = bundle.Creatures;
            StripReferenceMetadata(snapshot);
            snapshot.KarmaYaml = bundle.Karma;
            snapshot.TextureManifest = textureManifest;
            return true;
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogError($"Failed to read {source}: {ex.Message}");
            return false;
        }
    }

    private static void RequestSyncedYamlApply()
    {
        if (SuppressSyncedApply)
        {
            return;
        }

        SyncedApplyPending = true;
        PendingSyncedApplyTime = DateTime.UtcNow.AddTicks(SyncedApplyDebounceTicks);
    }

    private static void StripReferenceMetadata(DefinitionSnapshot snapshot)
    {
        foreach (ProjectileDefinition definition in snapshot.Projectiles)
        {
            definition.UsedByAttacks = null;
        }

        foreach (CreatureDefinition definition in snapshot.Creatures)
        {
            definition.AttackPrefabs = null;
            definition.AvailableAttackAnimations = null;
        }

        foreach (AttackDefinition definition in snapshot.Attacks)
        {
            definition.UsedByCreatures = null;
        }
    }

    private static bool TrySetActiveDefinitions(
        DefinitionSnapshot snapshot,
        string source,
        bool clonePreparationStarted)
    {
        DefinitionSnapshot previousSnapshot;
        lock (Sync)
        {
            previousSnapshot = ActiveSnapshot;
        }

        if (!CreatureFactionManager.Load(snapshot.Factions))
        {
            CreatureManagerPlugin.Log.LogWarning(
                $"Keeping the complete last-known-good CreatureManager configuration because the faction rules from {source} were rejected.");
            return false;
        }

        if (!TryPreflightCreatureFactionReferences(snapshot, source))
        {
            CreatureFactionManager.Load(previousSnapshot.Factions);
            return false;
        }

        bool canApplyDefinitions = CanApplyDefinitionsToGameData();
        if (canApplyDefinitions &&
            !ApplyDefinitionsToGameData(snapshot, clonePreparationStarted))
        {
            bool factionRestored = CreatureFactionManager.Load(previousSnapshot.Factions);
            bool definitionsRestored = ApplyDefinitionsToGameData(
                previousSnapshot,
                cloneTransactionPrepared: false);
            ActiveDefinitionsApplied = factionRestored && definitionsRestored;
            if (!ActiveDefinitionsApplied)
            {
                SuccessfullyAppliedDefinitionTargets.Clear();
            }

            if (!factionRestored || !definitionsRestored)
            {
                CreatureManagerPlugin.Log.LogError(
                    "CreatureManager could not fully restore the previous prefab/faction state after a definition apply failed. Restart the game before editing the YAML files again.");
            }

            CreatureManagerPlugin.Log.LogWarning(
                $"Keeping the complete last-known-good CreatureManager configuration because applying {source} to the game prefabs failed.");
            return false;
        }

        ActiveDefinitionsApplied = canApplyDefinitions;

        lock (Sync)
        {
            ActiveSnapshot = snapshot;
        }

        CreatureLevelManager.Load(snapshot.Levels);
        CreatureManagerPlugin.Log.LogInfo($"Loaded {snapshot.Factions.Count} faction definition(s), {snapshot.Levels.Count} level rule definition(s), {snapshot.Ai.Count} AI definition(s), {snapshot.Attacks.Count} attack definition(s), {snapshot.Projectiles.Count} projectile definition(s), and {snapshot.Creatures.Count} creature definition(s) from {source}.");
        return true;
    }

    private static void ApplyDefinitionsToGameData()
    {
        DefinitionSnapshot snapshot;
        lock (Sync)
        {
            snapshot = ActiveSnapshot;
        }

        if (!CanApplyDefinitionsToGameData())
        {
            ActiveDefinitionsApplied = false;
            return;
        }

        bool applied = ApplyDefinitionsToGameData(snapshot, cloneTransactionPrepared: false);
        if (!applied && CanApplyDefinitionsToGameData())
        {
            CreatureManagerPlugin.Log.LogWarning(
                "CreatureManager will retry the active definition snapshot once after its first prefab apply failed.");
            applied = ApplyDefinitionsToGameData(snapshot, cloneTransactionPrepared: false);
        }

        ActiveDefinitionsApplied = applied;
        if (!applied)
        {
            SuccessfullyAppliedDefinitionTargets.Clear();
            CreatureManagerPlugin.Log.LogError(
                "CreatureManager could not apply the active definition snapshot. Supported prefab fields were restored to their pre-CreatureManager baselines, and level/modifier application is paused until the next successful reload.");
        }
    }

    private static bool ApplyDefinitionsToGameData(
        DefinitionSnapshot snapshot,
        bool cloneTransactionPrepared)
    {
        CreatureTextureSync.ManifestData? previousApplyingManifest = ApplyingRemoteTextureManifest;
        bool awaitingRemoteTextures = ConfigSync?.IsSourceOfTruth == false &&
                                      !CreatureTextureSync.IsClientManifestReady(
                                          snapshot.TextureManifest.RootHash);
        ApplyingRemoteTextureManifest = awaitingRemoteTextures
            ? snapshot.TextureManifest
            : null;
        try
        {
            return ApplyDefinitionsToGameDataCore(snapshot, cloneTransactionPrepared);
        }
        finally
        {
            ApplyingRemoteTextureManifest = previousApplyingManifest;
        }
    }

    private static bool ApplyDefinitionsToGameDataCore(
        DefinitionSnapshot snapshot,
        bool cloneTransactionPrepared)
    {
        if (!CanApplyDefinitionsToGameData())
        {
            return false;
        }

        // A disk reload can reach the first apply before the normal database refresh.
        CaptureReferenceConfigurationFilesIfNeeded();

        List<AiDefinition> aiDefinitions = snapshot.Ai.ToList();
        List<AttackDefinition> attackDefinitions = snapshot.Attacks.ToList();
        List<ProjectileDefinition> projectileDefinitions = snapshot.Projectiles.ToList();
        List<CreatureDefinition> creatureDefinitions = snapshot.Creatures.ToList();
        List<CloneMaterializationRequest> cloneOrder = new();
        if (!cloneTransactionPrepared &&
            !TryBuildCloneMaterializationOrder(
                projectileDefinitions,
                attackDefinitions,
                creatureDefinitions,
                out cloneOrder))
        {
            CreatureManagerPlugin.Log.LogError("CreatureManager definitions were not applied because their clonedFrom graph is invalid.");
            return false;
        }

        if (!cloneTransactionPrepared)
        {
            CreaturePrefabRegistry.BeginCloneApplyPass();
        }

        bool templateApplyStarted = false;
        bool applyCompleted = false;
        DefinitionApplyCheckpoint? checkpoint = null;
        try
        {
            if (!cloneTransactionPrepared && !TryMaterializeDefinitionClones(cloneOrder))
            {
                return false;
            }

            if (!cloneTransactionPrepared &&
                !TryPreflightDefinitionApplication(snapshot, "active definition snapshot"))
            {
                return false;
            }

            // Keep the clone registration pass open until every template write succeeds. A failed
            // pass can then remove only clones introduced by this candidate snapshot.
            checkpoint = new DefinitionApplyCheckpoint();
            CreaturePrefabBaseline.BeginApplyPass();
            ClearActiveDefinitionSideState();
            BeginTextureOverrideApply();
            templateApplyStarted = true;

            Dictionary<string, AiDefinition> aiDefinitionsByName = BuildAiDefinitionLookup(aiDefinitions);
            HashSet<string> explicitCreatureAiTargets = BuildExplicitCreatureAiTargetSet(creatureDefinitions);
            foreach (ProjectileDefinition definition in projectileDefinitions)
            {
                if (!definition.IsEnabled)
                {
                    continue;
                }

                try
                {
                    ApplyProjectileDefinition(definition);
                }
                catch (Exception ex)
                {
                    CreatureManagerPlugin.Log.LogError($"Failed to apply projectile definition for '{definition.Prefab}': {ex}");
                    return false;
                }
            }

            foreach (AttackDefinition definition in attackDefinitions)
            {
                if (!definition.IsEnabled)
                {
                    continue;
                }

                try
                {
                    ApplyAttackDefinition(definition);
                }
                catch (Exception ex)
                {
                    CreatureManagerPlugin.Log.LogError($"Failed to apply attack definition for '{definition.Prefab}': {ex}");
                    return false;
                }
            }

            foreach (CreatureDefinition definition in creatureDefinitions)
            {
                if (!definition.IsEnabled)
                {
                    continue;
                }

                try
                {
                    ApplyDefinition(definition, aiDefinitionsByName);
                }
                catch (Exception ex)
                {
                    CreatureManagerPlugin.Log.LogError($"Failed to apply creature definition for '{definition.Prefab}': {ex}");
                    return false;
                }
            }

            // A same-name AI definition is a direct prefab override unless creatures.yml
            // explicitly assigns another AI to that target.
            foreach (KeyValuePair<string, AiDefinition> entry in aiDefinitionsByName
                         .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (!TryResolveSameNameAiTarget(entry.Key, out GameObject target) ||
                    explicitCreatureAiTargets.Contains(target.name))
                {
                    continue;
                }

                try
                {
                    ApplyAi(target, entry.Key, aiDefinitionsByName);
                }
                catch (Exception ex)
                {
                    CreatureManagerPlugin.Log.LogError(
                        $"Failed to apply same-name AI definition '{entry.Key}' directly to creature '{target.name}': {ex}");
                    return false;
                }
            }

            applyCompleted = true;
            UpdateSuccessfullyAppliedDefinitionTargets(snapshot, aiDefinitionsByName);
            return true;
        }
        finally
        {
            if (templateApplyStarted)
            {
                CompleteTextureOverrideApply();
            }

            if (!applyCompleted)
            {
                if (templateApplyStarted)
                {
                    RestoreAfterFailedTemplateApply(checkpoint!);
                }

                CreaturePrefabRegistry.CancelCloneApplyPass();
            }
            else
            {
                if (!cloneTransactionPrepared)
                {
                    CreaturePrefabRegistry.CompleteCloneApplyPass();
                }

                CreatureKarmaManager.InvalidateBossBlockerDiscovery();

                if (!LoadedHumanoidsRefreshedForCurrentGameData)
                {
                    // Catch characters that initialized before the first valid local/server definition bundle.
                    // Later hot reloads update templates only and must not retrofit already loaded humanoids.
                    LoadedHumanoidsRefreshedForCurrentGameData = true;
                    try
                    {
                        CreatureAppearanceRuntime.RefreshLoadedHumanoids();
                    }
                    catch (Exception ex)
                    {
                        CreatureManagerPlugin.Log.LogWarning($"Failed to initialize random hair on loaded humanoids: {ex.Message}");
                    }
                }
            }
        }
    }

    private static void ClearActiveDefinitionSideState()
    {
        ManagedRagdollPrefabs.Clear();
        EquipmentVisualScales.Clear();
        RandomHairPrefabsByCreature.Clear();
        AppearanceByCreature.Clear();
        AppearanceByRagdollPrefab.Clear();
        RagdollScalesByPrefab.Clear();
        RagdollTexturesByPrefab.Clear();
        AppliedRagdollTextureVisuals.Clear();
    }

    private static void RestoreAfterFailedTemplateApply(DefinitionApplyCheckpoint checkpoint)
    {
        // Restore every field group captured during the failed pass before a previous snapshot is
        // reapplied. Texture overrides and the derived runtime maps need the same reset because they
        // are intentionally maintained outside the component baselines.
        CreaturePrefabBaseline.BeginApplyPass();
        ClearActiveDefinitionSideState();
        BeginTextureOverrideApply();
        CompleteTextureOverrideApply();

        foreach ((int rendererId, int materialIndex) in TextureMaterialOverrides.Keys
                     .Where(key =>
                         !checkpoint.TextureOverrides.TryGetValue(key, out TextureMaterialOverride previous) ||
                         !ReferenceEquals(TextureMaterialOverrides[key], previous))
                     .ToArray())
        {
            (int RendererId, int MaterialIndex) key = (rendererId, materialIndex);
            TextureMaterialOverride textureOverride = TextureMaterialOverrides[key];
            RestoreTextureOverrideSlot(textureOverride);
            if (textureOverride.Generated != null)
            {
                Object.Destroy(textureOverride.Generated);
            }

            TextureMaterialOverrides.Remove(key);
        }

        RestoreDictionary(InheritedAppearanceByClone, checkpoint.InheritedAppearances);
        RestoreDictionary(RagdollCloneSources, checkpoint.RagdollSources);
        RestoreDictionary(OriginalRagdollScales, checkpoint.OriginalRagdollScaleValues);
        RestoreDictionary(InheritedRagdollScales, checkpoint.InheritedRagdollScaleValues);
        RestoreDictionary(InheritedRagdollTextures, checkpoint.InheritedRagdollTextureValues);
    }

    private static void RestoreDictionary<TKey, TValue>(
        IDictionary<TKey, TValue> target,
        IReadOnlyDictionary<TKey, TValue> checkpoint)
        where TKey : notnull
    {
        target.Clear();
        foreach (KeyValuePair<TKey, TValue> pair in checkpoint)
        {
            target[pair.Key] = pair.Value;
        }
    }

    private static void UpdateSuccessfullyAppliedDefinitionTargets(
        DefinitionSnapshot snapshot,
        IReadOnlyDictionary<string, AiDefinition> aiDefinitionsByName)
    {
        SuccessfullyAppliedDefinitionTargets.Clear();
        foreach (string aiName in aiDefinitionsByName.Keys)
        {
            if (TryResolveSameNameAiTarget(aiName, out GameObject target))
            {
                AddSuccessfullyAppliedTarget(enabled: true, target.name);
            }
        }

        foreach (ProjectileDefinition definition in snapshot.Projectiles)
        {
            AddSuccessfullyAppliedTarget(definition.IsEnabled, definition.Prefab);
        }

        foreach (AttackDefinition definition in snapshot.Attacks)
        {
            AddSuccessfullyAppliedTarget(definition.IsEnabled, definition.Prefab);
        }

        foreach (CreatureDefinition definition in snapshot.Creatures)
        {
            AddSuccessfullyAppliedTarget(definition.IsEnabled, definition.Prefab);
        }
    }

    private static void AddSuccessfullyAppliedTarget(bool enabled, string? prefabName)
    {
        string name = (prefabName ?? "").Trim();
        if (!enabled || name.Length == 0)
        {
            return;
        }

        GameObject? prefab = CreaturePrefabRegistry.GetPrefab(name);
        if (prefab != null &&
            (CreaturePrefabBaseline.HasAppliedGroups(prefab) || HasActiveTextureOverride(prefab)))
        {
            SuccessfullyAppliedDefinitionTargets.Add(name);
        }
    }

    private static bool HasActiveTextureOverride(GameObject prefab)
    {
        Transform root = prefab.transform;
        return TextureMaterialOverrides.Values.Any(textureOverride =>
            textureOverride.Active &&
            textureOverride.Renderer != null &&
            textureOverride.Renderer.transform.IsChildOf(root));
    }

    private static bool TryBeginDefinitionClonePreparation(
        DefinitionSnapshot snapshot,
        string source,
        out bool preparationStarted)
    {
        preparationStarted = false;
        if (!IsGameDataReady() || GameDataRefreshPending)
        {
            return true;
        }

        if (!TryBuildCloneMaterializationOrder(
                snapshot.Projectiles,
                snapshot.Attacks,
                snapshot.Creatures,
                out List<CloneMaterializationRequest> cloneOrder))
        {
            return false;
        }

        CreaturePrefabRegistry.BeginCloneApplyPass();
        if (TryMaterializeDefinitionClones(cloneOrder) &&
            TryPreflightDefinitionApplication(snapshot, source))
        {
            preparationStarted = true;
            return true;
        }

        CreaturePrefabRegistry.CancelCloneApplyPass();
        CreatureManagerPlugin.Log.LogError(
            $"CreatureManager clone preparation failed for {source}; no configuration state was committed.");
        return false;
    }

    private static void EndDefinitionClonePreparation(bool preparationStarted, bool keepPreparedClones)
    {
        if (!preparationStarted)
        {
            return;
        }

        if (keepPreparedClones)
        {
            CreaturePrefabRegistry.CompleteCloneApplyPass();
        }
        else
        {
            CreaturePrefabRegistry.CancelCloneApplyPass();
        }
    }

    private static bool TryBuildCloneMaterializationOrder(
        IEnumerable<ProjectileDefinition> projectileDefinitions,
        IEnumerable<AttackDefinition> attackDefinitions,
        IEnumerable<CreatureDefinition> creatureDefinitions,
        out List<CloneMaterializationRequest> ordered)
    {
        ordered = new List<CloneMaterializationRequest>();
        Dictionary<string, CloneMaterializationRequest> requests = new(StringComparer.OrdinalIgnoreCase);

        bool AddRequest(string? targetValue, string? sourceValue, string domain)
        {
            string target = (targetValue ?? "").Trim();
            string source = (sourceValue ?? "").Trim();
            if (target.Length == 0 || source.Length == 0)
            {
                return true;
            }

            if (requests.TryGetValue(target, out CloneMaterializationRequest existing))
            {
                if (string.Equals(existing.Source, source, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                CreatureManagerPlugin.Log.LogError(
                    $"Clone '{target}' has conflicting clonedFrom sources '{existing.Source}' ({existing.Domain}) and '{source}' ({domain}).");
                return false;
            }

            requests[target] = new CloneMaterializationRequest(target, source, domain);
            return true;
        }

        foreach (ProjectileDefinition definition in projectileDefinitions)
        {
            if (definition.IsEnabled && !AddRequest(definition.Prefab, definition.ClonedFrom, "projectile"))
            {
                return false;
            }
        }

        foreach (AttackDefinition definition in attackDefinitions)
        {
            if (definition.IsEnabled && !AddRequest(definition.Prefab, definition.ClonedFrom, "attack"))
            {
                return false;
            }
        }

        foreach (CreatureDefinition definition in creatureDefinitions)
        {
            if (definition.IsEnabled && !AddRequest(definition.Prefab, definition.ClonedFrom, "creature"))
            {
                return false;
            }
        }

        Dictionary<string, int> indegree = requests.Keys.ToDictionary(
            key => key,
            _ => 0,
            StringComparer.OrdinalIgnoreCase);
        Dictionary<string, List<string>> dependents = new(StringComparer.OrdinalIgnoreCase);
        foreach (CloneMaterializationRequest request in requests.Values)
        {
            GameObject? existingTarget = CreaturePrefabRegistry.GetPrefab(request.Target);
            if (existingTarget != null && !CreaturePrefabRegistry.IsCreatureManagerClone(existingTarget))
            {
                CreatureManagerPlugin.Log.LogError(
                    $"Clone '{request.Target}' was not created because a prefab with that name is already registered.");
                return false;
            }

            bool targetAlreadyManaged =
                CreaturePrefabRegistry.TryGetCloneSource(request.Target, out string existingSource);
            if (targetAlreadyManaged &&
                !string.Equals(existingSource, request.Source, StringComparison.OrdinalIgnoreCase))
            {
                CreatureManagerPlugin.Log.LogError(
                    $"CreatureManager clone '{request.Target}' is already based on '{existingSource}' and cannot be changed to '{request.Source}' at runtime. Restart the game after changing clonedFrom.");
                return false;
            }

            if (!targetAlreadyManaged &&
                SuccessfullyAppliedDefinitionTargets.Contains(request.Source))
            {
                CreatureManagerPlugin.Log.LogError(
                    $"Cannot hot-add {request.Domain} clone '{request.Target}' from '{request.Source}' because CreatureManager has already applied overrides to that source prefab. " +
                    "Creating it now would copy a different source state than a clean startup. Keep the YAML change and restart the game/server to create the clone deterministically.");
                return false;
            }

            if (requests.ContainsKey(request.Source))
            {
                indegree[request.Target]++;
                if (!dependents.TryGetValue(request.Source, out List<string> targets))
                {
                    targets = new List<string>();
                    dependents[request.Source] = targets;
                }

                targets.Add(request.Target);
                continue;
            }

            GameObject? externalSource = CreaturePrefabRegistry.GetPrefab(request.Source);
            if (externalSource == null)
            {
                CreatureManagerPlugin.Log.LogError(
                    $"{request.Domain} clone source '{request.Source}' for '{request.Target}' was not found.");
                return false;
            }

            if (CreaturePrefabRegistry.IsCreatureManagerClone(externalSource))
            {
                CreatureManagerPlugin.Log.LogError(
                    $"Clone '{request.Target}' depends on stale CreatureManager clone '{request.Source}', which is not defined in the current YAML bundle.");
                return false;
            }

            if (CreaturePrefabRegistry.IsPlayerPrefab(externalSource))
            {
                CreatureManagerPlugin.Log.LogError(
                    $"Clone source '{request.Source}' for '{request.Target}' is a Player prefab and is not managed by CreatureManager.");
                return false;
            }

        }

        SortedSet<string> ready = new(
            indegree.Where(pair => pair.Value == 0).Select(pair => pair.Key),
            StringComparer.OrdinalIgnoreCase);
        while (ready.Count > 0)
        {
            string target = ready.Min!;
            ready.Remove(target);
            ordered.Add(requests[target]);
            if (!dependents.TryGetValue(target, out List<string> targets))
            {
                continue;
            }

            foreach (string dependent in targets.OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
            {
                int remaining = --indegree[dependent];
                if (remaining == 0)
                {
                    ready.Add(dependent);
                }
            }
        }

        if (ordered.Count == requests.Count)
        {
            foreach (CloneMaterializationRequest request in ordered)
            {
                string prototypeName = request.Source;
                while (requests.TryGetValue(prototypeName, out CloneMaterializationRequest sourceRequest))
                {
                    prototypeName = sourceRequest.Source;
                }

                GameObject? prototype = CreaturePrefabRegistry.GetPrefab(prototypeName);
                if (prototype == null)
                {
                    CreatureManagerPlugin.Log.LogError(
                        $"Clone source prototype '{prototypeName}' for '{request.Target}' was not found.");
                    ordered.Clear();
                    return false;
                }

                if (!CreaturePrefabRegistry.TryValidateCloneRegistration(
                        prototype,
                        request.Target,
                        out string registrationError))
                {
                    CreatureManagerPlugin.Log.LogError(registrationError);
                    ordered.Clear();
                    return false;
                }
            }

            return true;
        }

        string cycle = string.Join(
            ", ",
            indegree.Where(pair => pair.Value > 0)
                .Select(pair => pair.Key)
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase));
        CreatureManagerPlugin.Log.LogError($"CreatureManager clonedFrom graph contains a cycle involving: {cycle}.");
        ordered.Clear();
        return false;
    }

    private static bool TryMaterializeDefinitionClones(IEnumerable<CloneMaterializationRequest> ordered)
    {
        foreach (CloneMaterializationRequest request in ordered)
        {
            try
            {
                GameObject? source = CreaturePrefabRegistry.GetPrefab(request.Source);
                if (source == null || CreaturePrefabRegistry.ClonePrefab(source, request.Target) == null)
                {
                    CreatureManagerPlugin.Log.LogError(
                        $"Failed to materialize {request.Domain} clone '{request.Target}' from '{request.Source}'. No CreatureManager prefab overrides were applied.");
                    return false;
                }
            }
            catch (Exception ex)
            {
                CreatureManagerPlugin.Log.LogError(
                    $"Failed to materialize {request.Domain} clone '{request.Target}' from '{request.Source}': {ex}");
                return false;
            }
        }

        return true;
    }

    private static bool TryPreflightDefinitionApplication(DefinitionSnapshot snapshot, string source)
    {
        List<string> errors = new();
        HashSet<string> currentCloneTargets = BuildCurrentCloneTargetSet(snapshot);
        Dictionary<string, AiDefinition> aiDefinitions = snapshot.Ai
            .Where(definition => definition.IsEnabled && !string.IsNullOrWhiteSpace(definition.Ai))
            .GroupBy(definition => definition.Ai!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Last(), StringComparer.OrdinalIgnoreCase);
        HashSet<string> explicitCreatureAiTargets = BuildExplicitCreatureAiTargetSet(snapshot.Creatures);
        WarnAboutOrderDependentAiPrefabCopies(snapshot.Creatures, aiDefinitions, source);

        foreach (KeyValuePair<string, AiDefinition> entry in aiDefinitions)
        {
            if (!TryResolveSameNameAiTarget(entry.Key, out GameObject target) ||
                explicitCreatureAiTargets.Contains(target.name))
            {
                continue;
            }

            if (IsStaleManagedClone(target, currentCloneTargets))
            {
                errors.Add(
                    $"AI definition '{entry.Key}' resolves to a stale CreatureManager clone that is not defined by the current YAML bundle");
                continue;
            }

            PreflightCreatureAiReference(target, entry.Key, aiDefinitions, currentCloneTargets, errors);
        }

        foreach (ProjectileDefinition definition in snapshot.Projectiles.Where(definition => definition.IsEnabled))
        {
            string prefabName = (definition.Prefab ?? "").Trim();
            GameObject? prefab = CreaturePrefabRegistry.GetPrefab(prefabName);
            if (prefab == null)
            {
                errors.Add($"projectile '{prefabName}' target prefab was not found");
                continue;
            }
            if (IsStaleManagedClone(prefab, currentCloneTargets))
            {
                errors.Add($"projectile '{prefabName}' resolves to a stale CreatureManager clone that is not defined by the current YAML bundle");
                continue;
            }

            ProjectileComponentDefinition? projectileDefinition = definition.Projectile;
            bool hasProjectileFields = projectileDefinition?.HasSpecifiedFields == true;
            if (hasProjectileFields && prefab.GetComponent<Projectile>() == null)
            {
                errors.Add($"projectile '{prefabName}' sets projectile fields but has no root Projectile component");
            }

            if (projectileDefinition?.SpawnOnHitSpecified == true)
            {
                string? spawnOnHit = projectileDefinition.SpawnOnHit?.Trim();
                if (spawnOnHit != null)
                {
                    GameObject? spawnOnHitPrefab = CreaturePrefabRegistry.GetPrefab(spawnOnHit);
                    if (spawnOnHitPrefab == null)
                    {
                        errors.Add($"projectile '{prefabName}' references missing projectile.spawnOnHit prefab '{spawnOnHit}'");
                    }
                    else if (IsStaleManagedClone(spawnOnHitPrefab, currentCloneTargets))
                    {
                        errors.Add($"projectile '{prefabName}' references stale projectile.spawnOnHit clone '{spawnOnHit}'");
                    }
                }
            }

            if (projectileDefinition?.RandomSpawnOnHitSpecified == true)
            {
                if (!CreatureYaml.TryParseSpawnPrefabEntries(
                        projectileDefinition.RandomSpawnOnHit,
                        out List<(string PrefabName, int Weight)> randomSpawnPrefabs,
                        out string randomSpawnError,
                        allowEmpty: true))
                {
                    errors.Add($"projectile '{prefabName}' has invalid projectile.randomSpawnOnHit: {randomSpawnError}");
                    continue;
                }

                foreach ((string randomSpawnPrefabName, _) in randomSpawnPrefabs)
                {
                    GameObject? randomSpawnPrefab = CreaturePrefabRegistry.GetPrefab(randomSpawnPrefabName);
                    if (randomSpawnPrefab == null)
                    {
                        errors.Add($"projectile '{prefabName}' references missing projectile.randomSpawnOnHit prefab '{randomSpawnPrefabName}'");
                    }
                    else if (IsStaleManagedClone(randomSpawnPrefab, currentCloneTargets))
                    {
                        errors.Add($"projectile '{prefabName}' references stale projectile.randomSpawnOnHit clone '{randomSpawnPrefabName}'");
                    }
                }
            }

            if (definition.SpawnAbility?.SpawnPrefabs == null)
            {
                continue;
            }

            if (prefab.GetComponent<SpawnAbility>() == null)
            {
                errors.Add($"projectile '{prefabName}' sets spawnAbility.spawnPrefabs but has no root SpawnAbility component");
            }

            if (!CreatureYaml.TryParseSpawnPrefabEntries(
                    definition.SpawnAbility.SpawnPrefabs,
                    out List<(string PrefabName, int Weight)> spawnPrefabs,
                    out string spawnError))
            {
                errors.Add($"projectile '{prefabName}' has invalid spawnAbility.spawnPrefabs: {spawnError}");
                continue;
            }

            foreach ((string spawnPrefabName, _) in spawnPrefabs)
            {
                GameObject? spawnPrefab = CreaturePrefabRegistry.GetPrefab(spawnPrefabName);
                if (spawnPrefab == null)
                {
                    errors.Add($"projectile '{prefabName}' references missing spawnAbility prefab '{spawnPrefabName}'");
                }
                else if (IsStaleManagedClone(spawnPrefab, currentCloneTargets))
                {
                    errors.Add($"projectile '{prefabName}' references stale spawnAbility clone '{spawnPrefabName}'");
                }
            }
        }

        foreach (AttackDefinition definition in snapshot.Attacks.Where(definition => definition.IsEnabled))
        {
            string prefabName = (definition.Prefab ?? "").Trim();
            GameObject? prefab = CreaturePrefabRegistry.GetPrefab(prefabName);
            ItemDrop? itemDrop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
            if (prefab == null)
            {
                errors.Add($"attack '{prefabName}' target prefab was not found");
                continue;
            }
            if (IsStaleManagedClone(prefab, currentCloneTargets))
            {
                errors.Add($"attack '{prefabName}' resolves to a stale CreatureManager clone that is not defined by the current YAML bundle");
                continue;
            }

            if (itemDrop == null)
            {
                errors.Add($"attack '{prefabName}' has no ItemDrop component");
                continue;
            }

            if (itemDrop.m_itemData?.m_shared == null)
            {
                errors.Add($"attack '{prefabName}' has no initialized ItemDrop shared data");
                continue;
            }

            string[] projectileTuple = definition.Projectile != null
                ? CleanTuple(definition.Projectile)
                : Array.Empty<string>();
            if (projectileTuple.Length > 0)
            {
                GameObject? projectilePrefab = CreaturePrefabRegistry.GetPrefab(projectileTuple[0]);
                if (projectilePrefab == null)
                {
                    errors.Add($"attack '{prefabName}' references missing projectile prefab '{projectileTuple[0]}'");
                }
                else if (IsStaleManagedClone(projectilePrefab, currentCloneTargets))
                {
                    errors.Add($"attack '{prefabName}' references stale projectile clone '{projectileTuple[0]}'");
                }
            }

            string[] statusEffectTuple = definition.StatusEffect != null
                ? CleanTuple(definition.StatusEffect)
                : Array.Empty<string>();
            if (statusEffectTuple.Length > 0 &&
                ResolveAttackStatusEffect(statusEffectTuple[0]) == null)
            {
                errors.Add($"attack '{prefabName}' references missing status effect '{statusEffectTuple[0]}'");
            }
        }

        foreach (CreatureDefinition definition in snapshot.Creatures.Where(definition => definition.IsEnabled))
        {
            string prefabName = (definition.Prefab ?? "").Trim();
            GameObject? prefab = CreaturePrefabRegistry.GetPrefab(prefabName);
            if (prefab == null)
            {
                errors.Add($"creature '{prefabName}' target prefab was not found");
                continue;
            }
            if (IsStaleManagedClone(prefab, currentCloneTargets))
            {
                errors.Add($"creature '{prefabName}' resolves to a stale CreatureManager clone that is not defined by the current YAML bundle");
                continue;
            }

            if (CreaturePrefabRegistry.IsPlayerPrefab(prefab))
            {
                errors.Add($"creature '{prefabName}' resolves to the Player prefab, which CreatureManager does not manage");
                continue;
            }

            if (definition.Character != null && prefab.GetComponent<Character>() == null)
            {
                errors.Add($"creature '{prefabName}' has a character block but no Character component");
            }

            if (definition.Humanoid != null)
            {
                if (prefab.GetComponent<Humanoid>() == null)
                {
                    errors.Add($"creature '{prefabName}' has a humanoid block but no Humanoid component");
                }
                else
                {
                    PreflightHumanoidReferences(prefabName, definition.Humanoid, currentCloneTargets, errors);
                }
            }

            if (definition.Appearance?.HasSpecifiedFields == true)
            {
                if ((definition.Appearance.Hair != null || definition.Appearance.Beard != null) &&
                    prefab.GetComponent<Humanoid>() == null)
                {
                    errors.Add($"creature '{prefabName}' sets appearance hair/beard but has no Humanoid component");
                }

                if ((definition.Appearance.HairColor != null ||
                     definition.Appearance.SkinColor != null ||
                     definition.Appearance.ModelIndex.HasValue) &&
                    prefab.GetComponent<VisEquipment>() == null)
                {
                    errors.Add($"creature '{prefabName}' sets visual appearance fields but has no VisEquipment component");
                }

                PreflightAppearanceItemReference(
                    prefabName,
                    definition.Appearance.Hair,
                    "hair",
                    currentCloneTargets,
                    errors);
                PreflightAppearanceItemReference(
                    prefabName,
                    definition.Appearance.Beard,
                    "beard",
                    currentCloneTargets,
                    errors);
            }

            string aiName = (definition.Ai ?? "").Trim();
            if (aiName.Length > 0)
            {
                PreflightCreatureAiReference(prefab, aiName, aiDefinitions, currentCloneTargets, errors);
            }
        }

        if (errors.Count == 0)
        {
            return true;
        }

        foreach (string error in errors)
        {
            CreatureManagerPlugin.Log.LogError($"Definition preflight failed: {error}.");
        }

        CreatureManagerPlugin.Log.LogWarning(
            $"CreatureManager rejected {source} before publishing prefab changes because {errors.Count} required component/reference validation error(s) were found.");
        return false;
    }

    private static void WarnAboutOrderDependentAiPrefabCopies(
        IEnumerable<CreatureDefinition> creatureDefinitions,
        IReadOnlyDictionary<string, AiDefinition> aiDefinitions,
        string source)
    {
        List<CreatureDefinition> enabledDefinitions = creatureDefinitions
            .Where(definition =>
                definition.IsEnabled &&
                !string.IsNullOrWhiteSpace(definition.Prefab) &&
                !string.IsNullOrWhiteSpace(definition.Ai))
            .ToList();
        HashSet<string> overriddenPrefabNames = enabledDefinitions
            .Select(definition => definition.Prefab!.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        string[] orderDependentCopies = enabledDefinitions
            .Select(definition => new
            {
                Target = definition.Prefab!.Trim(),
                Source = definition.Ai!.Trim()
            })
            .Where(reference =>
                !reference.Target.Equals(reference.Source, StringComparison.OrdinalIgnoreCase) &&
                !aiDefinitions.ContainsKey(reference.Source) &&
                overriddenPrefabNames.Contains(reference.Source))
            .Select(reference => $"{reference.Target} -> {reference.Source}")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(reference => reference, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (orderDependentCopies.Length == 0)
        {
            return;
        }

        CreatureManagerPlugin.Log.LogWarning(
            $"AI prefab-copy result may depend on creatures.yml entry order in {source}: " +
            $"{string.Join(", ", orderDependentCopies)}. Each source prefab also receives an AI override in this snapshot; " +
            "use a named ai.yml preset for deterministic copying.");
    }

    private static void PreflightAppearanceItemReference(
        string creatureName,
        string? itemName,
        string field,
        ISet<string> currentCloneTargets,
        ICollection<string> errors)
    {
        string prefabName = (itemName ?? "").Trim();
        if (prefabName.Length == 0)
        {
            return;
        }

        GameObject? prefab = CreaturePrefabRegistry.GetPrefab(prefabName);
        if (prefab != null && IsStaleManagedClone(prefab, currentCloneTargets))
        {
            errors.Add($"creature '{creatureName}' appearance.{field} references stale item clone '{prefabName}'");
        }
    }

    private static HashSet<string> BuildCurrentCloneTargetSet(DefinitionSnapshot snapshot)
    {
        return snapshot.Projectiles
            .Select(definition => (definition.IsEnabled, definition.Prefab, definition.ClonedFrom))
            .Concat(snapshot.Attacks.Select(definition => (definition.IsEnabled, definition.Prefab, definition.ClonedFrom)))
            .Concat(snapshot.Creatures.Select(definition => (definition.IsEnabled, definition.Prefab, definition.ClonedFrom)))
            .Where(entry => entry.IsEnabled &&
                            !string.IsNullOrWhiteSpace(entry.Prefab) &&
                            !string.IsNullOrWhiteSpace(entry.ClonedFrom))
            .Select(entry => entry.Prefab!.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsStaleManagedClone(GameObject prefab, ISet<string> currentCloneTargets)
    {
        return CreaturePrefabRegistry.IsCreatureManagerClone(prefab) &&
               !currentCloneTargets.Contains(prefab.name);
    }

    private static bool TryPreflightCreatureFactionReferences(
        DefinitionSnapshot snapshot,
        string source)
    {
        List<string> missing = snapshot.Creatures
            .Where(definition => definition.IsEnabled && definition.Character?.Faction != null)
            .Select(definition => new
            {
                Prefab = (definition.Prefab ?? "").Trim(),
                Faction = definition.Character!.Faction!
            })
            .Where(reference => !CreatureFactionManager.TryGetFaction(reference.Faction, out _))
            .Select(reference => $"creature '{reference.Prefab}' references unknown faction '{reference.Faction}'")
            .ToList();
        if (missing.Count == 0)
        {
            return true;
        }

        foreach (string error in missing)
        {
            CreatureManagerPlugin.Log.LogError($"Definition preflight failed: {error}.");
        }

        CreatureManagerPlugin.Log.LogWarning(
            $"CreatureManager rejected {source} because {missing.Count} creature faction reference(s) could not be resolved.");
        return false;
    }

    private static void PreflightHumanoidReferences(
        string creatureName,
        HumanoidDefinition definition,
        ISet<string> currentCloneTargets,
        ICollection<string> errors)
    {
        ValidateSimpleItemList(definition.DefaultItems, "defaultItems");
        ValidateSimpleItemList(definition.RandomWeapon, "randomWeapon");
        ValidateSimpleItemList(definition.RandomArmor, "randomArmor");
        ValidateSimpleItemList(definition.RandomHair, "randomHair");
        ValidateSimpleItemList(definition.RandomShield, "randomShield");

        if (definition.RandomItems != null)
        {
            foreach (string entry in definition.RandomItems)
            {
                if (!CreatureYaml.TryParseRandomItemTuple(entry, out string itemName, out _, out string error))
                {
                    errors.Add($"creature '{creatureName}' humanoid.randomItems entry is invalid: {error}");
                }
                else
                {
                    ValidateItem(itemName, "randomItems");
                }
            }
        }

        if (definition.RandomSets != null)
        {
            foreach (string entry in definition.RandomSets)
            {
                if (!CreatureYaml.TryParseRandomSetTuple(entry, out _, out string[] itemNames, out string error))
                {
                    errors.Add($"creature '{creatureName}' humanoid.randomSets entry is invalid: {error}");
                    continue;
                }

                foreach (string itemName in itemNames)
                {
                    ValidateItem(itemName, "randomSets");
                }
            }
        }

        return;

        void ValidateSimpleItemList(IEnumerable<string>? itemNames, string field)
        {
            if (itemNames == null)
            {
                return;
            }

            foreach (string itemName in itemNames)
            {
                ValidateItem(itemName, field);
            }
        }

        void ValidateItem(string itemName, string field)
        {
            string prefabName = itemName.Trim();
            if (prefabName.Length == 0)
            {
                return;
            }

            GameObject? itemPrefab = CreaturePrefabRegistry.GetPrefab(prefabName);
            if (itemPrefab == null)
            {
                errors.Add($"creature '{creatureName}' humanoid.{field} references missing item prefab '{prefabName}'");
            }
            else if (IsStaleManagedClone(itemPrefab, currentCloneTargets))
            {
                errors.Add($"creature '{creatureName}' humanoid.{field} references stale item clone '{prefabName}'");
            }
            else if (itemPrefab.GetComponent<ItemDrop>() == null)
            {
                errors.Add($"creature '{creatureName}' humanoid.{field} prefab '{prefabName}' has no ItemDrop component");
            }
        }
    }

    private static void PreflightCreatureAiReference(
        GameObject target,
        string aiName,
        IReadOnlyDictionary<string, AiDefinition> aiDefinitions,
        ISet<string> currentCloneTargets,
        ICollection<string> errors)
    {
        bool targetIsMonster = target.GetComponent<MonsterAI>() != null;
        bool targetIsAnimal = target.GetComponent<AnimalAI>() != null;
        if (!targetIsMonster && !targetIsAnimal)
        {
            errors.Add($"creature '{target.name}' references AI '{aiName}' but has no MonsterAI or AnimalAI component");
            return;
        }

        if (!aiDefinitions.TryGetValue(aiName, out AiDefinition definition))
        {
            ValidateAiPrefab(aiName, $"creature '{target.name}' AI", targetIsMonster, targetIsAnimal);
            return;
        }

        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
        while (definition != null)
        {
            string definitionName = (definition.Ai ?? "").Trim();
            if (!visited.Add(definitionName))
            {
                errors.Add($"creature '{target.name}' AI preset '{aiName}' has a copyFrom cycle at '{definitionName}'");
                return;
            }

            if (definition.MonsterAI != null && !targetIsMonster)
            {
                errors.Add($"creature '{target.name}' uses MonsterAI preset '{definitionName}' but has no MonsterAI component");
                return;
            }

            string clonedFrom = (definition.ClonedFrom ?? "").Trim();
            if (clonedFrom.Length > 0)
            {
                ValidateAiPrefab(
                    clonedFrom,
                    $"AI preset '{definitionName}' clonedFrom",
                    targetIsMonster,
                    targetIsAnimal && definition.MonsterAI == null);
            }

            string copyFrom = (definition.CopyFrom ?? "").Trim();
            if (copyFrom.Length == 0)
            {
                return;
            }

            if (!aiDefinitions.TryGetValue(copyFrom, out AiDefinition parent))
            {
                ValidateAiPrefab(
                    copyFrom,
                    $"AI preset '{definitionName}' copyFrom",
                    targetIsMonster,
                    targetIsAnimal && definition.MonsterAI == null);
                return;
            }

            definition = parent;
        }

        return;

        void ValidateAiPrefab(
            string prefabName,
            string context,
            bool requireMonster,
            bool requireAnimal)
        {
            GameObject? source = CreaturePrefabRegistry.GetPrefab(prefabName);
            if (source == null)
            {
                CreatureManagerPlugin.Log.LogWarning(
                    $"{context} prefab '{prefabName}' was not found; omitted AI fields keep the target prefab's current values.");
            }
            else if (IsStaleManagedClone(source, currentCloneTargets))
            {
                errors.Add($"{context} prefab '{prefabName}' is a stale CreatureManager clone not defined by the current YAML bundle");
            }
            else if (requireMonster && source.GetComponent<MonsterAI>() == null)
            {
                CreatureManagerPlugin.Log.LogWarning(
                    $"{context} prefab '{prefabName}' has no MonsterAI component; omitted MonsterAI fields keep the target prefab's current values.");
            }
            else if (!requireMonster && requireAnimal && source.GetComponent<AnimalAI>() == null)
            {
                CreatureManagerPlugin.Log.LogWarning(
                    $"{context} prefab '{prefabName}' has no AnimalAI component; omitted AnimalAI fields keep the target prefab's current values.");
            }
        }
    }

    private static bool CanApplyDefinitionsToGameData()
    {
        if (GameDataRefreshPending || !IsGameDataReady() || ZNet.instance == null)
        {
            return false;
        }

        if (ZNet.instance.IsServer())
        {
            return true;
        }

        return ConfigSync?.IsSourceOfTruth == false && RemoteBundleReady;
    }

    private static Dictionary<string, AiDefinition> BuildAiDefinitionLookup(IEnumerable<AiDefinition> definitions)
    {
        Dictionary<string, AiDefinition> lookup = new(StringComparer.OrdinalIgnoreCase);
        foreach (AiDefinition definition in definitions)
        {
            string key = (definition.Ai ?? "").Trim();
            if (!definition.IsEnabled || key.Length == 0)
            {
                continue;
            }

            if (!HasAnyAiPresetContent(definition))
            {
                CreatureManagerPlugin.Log.LogWarning($"AI definition '{key}' has no baseAI, monsterAI, clonedFrom, or copyFrom fields. Check block names and indentation.");
            }

            lookup[key] = definition;
        }

        return lookup;
    }

    private static HashSet<string> BuildExplicitCreatureAiTargetSet(IEnumerable<CreatureDefinition> definitions)
    {
        return definitions
            .Where(definition =>
                definition.IsEnabled &&
                !string.IsNullOrWhiteSpace(definition.Prefab) &&
                !string.IsNullOrWhiteSpace(definition.Ai))
            .Select(definition => definition.Prefab!.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static bool TryResolveSameNameAiTarget(string aiName, out GameObject target)
    {
        target = null!;
        string name = (aiName ?? "").Trim();
        if (name.Length == 0)
        {
            return false;
        }

        GameObject? prefab = CreaturePrefabRegistry.GetPrefab(name);
        if (prefab == null ||
            CreaturePrefabRegistry.IsPlayerPrefab(prefab) ||
            prefab.GetComponent<Character>() == null ||
            (prefab.GetComponent<MonsterAI>() == null && prefab.GetComponent<AnimalAI>() == null))
        {
            return false;
        }

        target = prefab;
        return true;
    }

    private static bool HasAnyAiPresetContent(AiDefinition definition)
    {
        return definition.BaseAI != null ||
               definition.MonsterAI != null ||
               !string.IsNullOrWhiteSpace(definition.ClonedFrom) ||
               !string.IsNullOrWhiteSpace(definition.CopyFrom);
    }

    private static void ApplyDefinition(CreatureDefinition definition, Dictionary<string, AiDefinition> aiDefinitionsByName)
    {
        if (string.IsNullOrWhiteSpace(definition.Prefab))
        {
            CreatureManagerPlugin.Log.LogWarning("Skipping creature definition without prefab.");
            return;
        }

        GameObject? prefab = CreaturePrefabRegistry.GetPrefab(definition.Prefab!.Trim());
        if (prefab == null)
        {
            CreatureManagerPlugin.Log.LogWarning($"Skipping creature '{definition.Prefab}': prefab not found.");
            return;
        }

        if (CreaturePrefabRegistry.IsPlayerPrefab(prefab))
        {
            CreatureManagerPlugin.Log.LogWarning($"Skipping creature '{definition.Prefab}': Player prefabs are not managed by CreatureManager.");
            return;
        }

        ApplyCharacter(prefab, definition.Character);
        ApplyAi(prefab, definition.Ai, aiDefinitionsByName);
        ApplyHumanoid(prefab, definition.Humanoid);
        ApplyVisEquipment(prefab, definition.Appearance, definition.ClonedFrom);
        ApplyVisual(prefab, definition.Scale, definition.Textures);
    }

    private static void ApplyAi(GameObject prefab, string? aiName, Dictionary<string, AiDefinition> aiDefinitionsByName)
    {
        string key = (aiName ?? "").Trim();
        if (key.Length == 0)
        {
            return;
        }

        if (!aiDefinitionsByName.TryGetValue(key, out AiDefinition definition))
        {
            ApplyAiFromPrefab(prefab, key);
            return;
        }

        if (definition.MonsterAI != null)
        {
            MonsterAI monsterAI = prefab.GetComponent<MonsterAI>();
            if (monsterAI == null)
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' references MonsterAI preset '{key}' but has no MonsterAI component.");
                return;
            }

            ApplyMonsterAiDefinition(prefab, monsterAI, definition, aiDefinitionsByName, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            return;
        }

        MonsterAI? fallbackMonsterAI = prefab.GetComponent<MonsterAI>();
        if (fallbackMonsterAI != null)
        {
            ApplyMonsterAiDefinition(prefab, fallbackMonsterAI, definition, aiDefinitionsByName, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            return;
        }

        AnimalAI? fallbackAnimalAI = prefab.GetComponent<AnimalAI>();
        if (fallbackAnimalAI != null)
        {
            ApplyAnimalAiDefinition(prefab, fallbackAnimalAI, definition, aiDefinitionsByName, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            return;
        }

        CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' references AI preset '{key}' but has no MonsterAI or AnimalAI component.");
    }

    private static void ApplyAiFromPrefab(GameObject targetPrefab, string sourceName)
    {
        GameObject? sourcePrefab = CreaturePrefabRegistry.GetPrefab(sourceName);
        if (sourcePrefab == null)
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{targetPrefab.name}' references unknown AI preset or prefab '{sourceName}'.");
            return;
        }

        MonsterAI? sourceMonsterAI = sourcePrefab.GetComponent<MonsterAI>();
        AnimalAI? sourceAnimalAI = sourcePrefab.GetComponent<AnimalAI>();
        MonsterAI? targetMonsterAI = targetPrefab.GetComponent<MonsterAI>();
        AnimalAI? targetAnimalAI = targetPrefab.GetComponent<AnimalAI>();

        if (sourceMonsterAI != null)
        {
            if (targetMonsterAI == null)
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{targetPrefab.name}' references AI prefab '{sourceName}' with MonsterAI but target has no MonsterAI component.");
                return;
            }

            CopySupportedMonsterAiFields(sourceMonsterAI, targetMonsterAI);
            return;
        }

        if (sourceAnimalAI != null)
        {
            if (targetAnimalAI == null)
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{targetPrefab.name}' references AI prefab '{sourceName}' with AnimalAI but target has no AnimalAI component.");
                return;
            }

            CopySupportedAnimalAiFields(sourceAnimalAI, targetAnimalAI);
            return;
        }

        CreatureManagerPlugin.Log.LogWarning($"Creature '{targetPrefab.name}' references AI prefab '{sourceName}' but source has no MonsterAI or AnimalAI component.");
    }

    private static void ApplyMonsterAiDefinition(
        GameObject targetPrefab,
        MonsterAI target,
        AiDefinition definition,
        Dictionary<string, AiDefinition> aiDefinitionsByName,
        HashSet<string> visited)
    {
        string aiName = (definition.Ai ?? "").Trim();
        if (aiName.Length == 0)
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{targetPrefab.name}' has an AI preset without an ai name.");
            return;
        }

        if (!visited.Add(aiName))
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{targetPrefab.name}' AI preset '{aiName}' has a copyFrom cycle.");
            return;
        }

        string copyFrom = (definition.CopyFrom ?? "").Trim();
        string clonedFrom = (definition.ClonedFrom ?? "").Trim();
        if (copyFrom.Length > 0)
        {
            if (aiDefinitionsByName.TryGetValue(copyFrom, out AiDefinition parent))
            {
                ApplyMonsterAiDefinition(targetPrefab, target, parent, aiDefinitionsByName, visited);
            }
            else if (!TryCopyMonsterAiFromPrefab(target, copyFrom))
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{targetPrefab.name}' AI preset '{aiName}' copyFrom preset or prefab '{copyFrom}' was not found.");
            }
        }
        else if (clonedFrom.Length == 0)
        {
            TryCopyMonsterAiFromPrefab(target, aiName);
        }

        if (clonedFrom.Length > 0)
        {
            GameObject? sourcePrefab = CreaturePrefabRegistry.GetPrefab(clonedFrom);
            MonsterAI? source = sourcePrefab != null ? sourcePrefab.GetComponent<MonsterAI>() : null;
            if (source == null)
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{targetPrefab.name}' AI preset '{aiName}' clonedFrom '{clonedFrom}' was not found or has no MonsterAI component.");
            }
            else
            {
                CopySupportedMonsterAiFields(source, target);
            }
        }

        ApplyBaseAiDefinition(targetPrefab, (BaseAI)target, definition.BaseAI);
        ApplyMonsterAiDefinition(targetPrefab, target, definition.MonsterAI);
    }

    private static void ApplyAnimalAiDefinition(
        GameObject targetPrefab,
        AnimalAI target,
        AiDefinition definition,
        Dictionary<string, AiDefinition> aiDefinitionsByName,
        HashSet<string> visited)
    {
        string aiName = (definition.Ai ?? "").Trim();
        if (aiName.Length == 0)
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{targetPrefab.name}' has an AI preset without an ai name.");
            return;
        }

        if (!visited.Add(aiName))
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{targetPrefab.name}' AI preset '{aiName}' has a copyFrom cycle.");
            return;
        }

        if (definition.MonsterAI != null)
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{targetPrefab.name}' AI preset '{aiName}' has a monsterAI block but is being applied as AnimalAI.");
            return;
        }

        string copyFrom = (definition.CopyFrom ?? "").Trim();
        string clonedFrom = (definition.ClonedFrom ?? "").Trim();
        if (copyFrom.Length > 0)
        {
            if (aiDefinitionsByName.TryGetValue(copyFrom, out AiDefinition parent))
            {
                ApplyAnimalAiDefinition(targetPrefab, target, parent, aiDefinitionsByName, visited);
            }
            else if (!TryCopyAnimalAiFromPrefab(target, copyFrom))
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{targetPrefab.name}' AI preset '{aiName}' copyFrom preset or prefab '{copyFrom}' was not found.");
            }
        }
        else if (clonedFrom.Length == 0)
        {
            TryCopyAnimalAiFromPrefab(target, aiName);
        }

        if (clonedFrom.Length > 0)
        {
            GameObject? sourcePrefab = CreaturePrefabRegistry.GetPrefab(clonedFrom);
            AnimalAI? source = sourcePrefab != null ? sourcePrefab.GetComponent<AnimalAI>() : null;
            if (source == null)
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{targetPrefab.name}' AI preset '{aiName}' clonedFrom '{clonedFrom}' was not found or has no AnimalAI component.");
            }
            else
            {
                CopySupportedAnimalAiFields(source, target);
            }
        }

        ApplyBaseAiDefinition(targetPrefab, (BaseAI)target, definition.BaseAI);
    }

    private static void CopySupportedMonsterAiFields(MonsterAI source, MonsterAI target)
    {
        if (ReferenceEquals(source, target))
        {
            return;
        }

        CreaturePrefabBaseline.Capture(
            target.gameObject,
            CreaturePrefabBaselineGroup.BaseAiAll | CreaturePrefabBaselineGroup.MonsterAiAll);
        CopySupportedBaseAiFields(source, target);

        target.m_alertRange = source.m_alertRange;
        target.m_fleeIfHurtWhenTargetCantBeReached = source.m_fleeIfHurtWhenTargetCantBeReached;
        target.m_fleeUnreachableSinceAttacking = source.m_fleeUnreachableSinceAttacking;
        target.m_fleeUnreachableSinceHurt = source.m_fleeUnreachableSinceHurt;
        CreatureFleeTiming.Copy(source, target);
        target.m_fleeIfNotAlerted = source.m_fleeIfNotAlerted;
        target.m_fleeIfLowHealth = source.m_fleeIfLowHealth;
        target.m_fleeTimeSinceHurt = source.m_fleeTimeSinceHurt;
        target.m_fleeInLava = source.m_fleeInLava;
        target.m_circulateWhileCharging = source.m_circulateWhileCharging;
        target.m_circulateWhileChargingFlying = source.m_circulateWhileChargingFlying;
        target.m_enableHuntPlayer = source.m_enableHuntPlayer;
        target.m_attackPlayerObjects = source.m_attackPlayerObjects;
        target.m_privateAreaTriggerTreshold = source.m_privateAreaTriggerTreshold;
        target.m_interceptTimeMax = source.m_interceptTimeMax;
        target.m_interceptTimeMin = source.m_interceptTimeMin;
        target.m_maxChaseDistance = source.m_maxChaseDistance;
        target.m_minAttackInterval = source.m_minAttackInterval;
        target.m_circleTargetInterval = source.m_circleTargetInterval;
        target.m_circleTargetDuration = source.m_circleTargetDuration;
        target.m_circleTargetDistance = source.m_circleTargetDistance;
        target.m_sleeping = source.m_sleeping;
        target.m_wakeupRange = source.m_wakeupRange;
        target.m_noiseWakeup = source.m_noiseWakeup;
        target.m_maxNoiseWakeupRange = source.m_maxNoiseWakeupRange;
        target.m_wakeUpDelayMin = source.m_wakeUpDelayMin;
        target.m_wakeUpDelayMax = source.m_wakeUpDelayMax;
        target.m_fallAsleepDistance = source.m_fallAsleepDistance;
        target.m_avoidLand = source.m_avoidLand;
    }

    private static bool TryCopyMonsterAiFromPrefab(MonsterAI target, string sourceName)
    {
        GameObject? sourcePrefab = CreaturePrefabRegistry.GetPrefab(sourceName);
        MonsterAI? source = sourcePrefab != null ? sourcePrefab.GetComponent<MonsterAI>() : null;
        if (source == null)
        {
            return false;
        }

        CopySupportedMonsterAiFields(source, target);
        return true;
    }

    private static bool TryCopyAnimalAiFromPrefab(AnimalAI target, string sourceName)
    {
        GameObject? sourcePrefab = CreaturePrefabRegistry.GetPrefab(sourceName);
        AnimalAI? source = sourcePrefab != null ? sourcePrefab.GetComponent<AnimalAI>() : null;
        if (source == null)
        {
            return false;
        }

        CopySupportedAnimalAiFields(source, target);
        return true;
    }

    private static void CopySupportedAnimalAiFields(AnimalAI source, AnimalAI target)
    {
        if (ReferenceEquals(source, target))
        {
            return;
        }

        CreaturePrefabBaseline.Capture(target.gameObject, CreaturePrefabBaselineGroup.BaseAiAll);
        CopySupportedBaseAiFields(source, target);
    }

    private static void CopySupportedBaseAiFields(BaseAI sourceBase, BaseAI targetBase)
    {
        targetBase.m_viewRange = sourceBase.m_viewRange;
        targetBase.m_viewAngle = sourceBase.m_viewAngle;
        targetBase.m_hearRange = sourceBase.m_hearRange;
        targetBase.m_mistVision = sourceBase.m_mistVision;
        targetBase.m_idleSoundInterval = sourceBase.m_idleSoundInterval;
        targetBase.m_idleSoundChance = sourceBase.m_idleSoundChance;
        targetBase.m_pathAgentType = sourceBase.m_pathAgentType;
        targetBase.m_moveMinAngle = sourceBase.m_moveMinAngle;
        targetBase.m_smoothMovement = sourceBase.m_smoothMovement;
        targetBase.m_serpentMovement = sourceBase.m_serpentMovement;
        targetBase.m_serpentTurnRadius = sourceBase.m_serpentTurnRadius;
        targetBase.m_jumpInterval = sourceBase.m_jumpInterval;
        targetBase.m_randomCircleInterval = sourceBase.m_randomCircleInterval;
        targetBase.m_randomMoveInterval = sourceBase.m_randomMoveInterval;
        targetBase.m_randomMoveRange = sourceBase.m_randomMoveRange;
        targetBase.m_randomFly = sourceBase.m_randomFly;
        targetBase.m_chanceToTakeoff = sourceBase.m_chanceToTakeoff;
        targetBase.m_chanceToLand = sourceBase.m_chanceToLand;
        targetBase.m_groundDuration = sourceBase.m_groundDuration;
        targetBase.m_airDuration = sourceBase.m_airDuration;
        targetBase.m_maxLandAltitude = sourceBase.m_maxLandAltitude;
        targetBase.m_takeoffTime = sourceBase.m_takeoffTime;
        targetBase.m_flyAltitudeMin = sourceBase.m_flyAltitudeMin;
        targetBase.m_flyAltitudeMax = sourceBase.m_flyAltitudeMax;
        targetBase.m_flyAbsMinAltitude = sourceBase.m_flyAbsMinAltitude;
        targetBase.m_avoidFire = sourceBase.m_avoidFire;
        targetBase.m_afraidOfFire = sourceBase.m_afraidOfFire;
        targetBase.m_avoidWater = sourceBase.m_avoidWater;
        targetBase.m_avoidLava = sourceBase.m_avoidLava;
        targetBase.m_skipLavaTargets = sourceBase.m_skipLavaTargets;
        targetBase.m_avoidLavaFlee = sourceBase.m_avoidLavaFlee;
        targetBase.m_aggravatable = sourceBase.m_aggravatable;
        targetBase.m_passiveAggresive = sourceBase.m_passiveAggresive;
        targetBase.m_spawnMessage = sourceBase.m_spawnMessage;
        targetBase.m_deathMessage = sourceBase.m_deathMessage;
        targetBase.m_alertedMessage = sourceBase.m_alertedMessage;
        targetBase.m_fleeRange = sourceBase.m_fleeRange;
        targetBase.m_fleeAngle = sourceBase.m_fleeAngle;
        targetBase.m_fleeInterval = sourceBase.m_fleeInterval;
        targetBase.m_patrol = sourceBase.m_patrol;
    }

    private static void ApplyBaseAiDefinition(GameObject prefab, BaseAI ai, BaseAiDefinition? definition)
    {
        if (definition == null)
        {
            return;
        }

        CreaturePrefabBaselineGroup baselineGroups = CreaturePrefabBaselineGroup.None;
        if (definition.Senses != null) baselineGroups |= CreaturePrefabBaselineGroup.BaseAiSenses;
        if (definition.IdleSound != null) baselineGroups |= CreaturePrefabBaselineGroup.BaseAiIdleSound;
        if (definition.Movement != null) baselineGroups |= CreaturePrefabBaselineGroup.BaseAiMovement;
        if (definition.Serpent != null) baselineGroups |= CreaturePrefabBaselineGroup.BaseAiSerpent;
        if (definition.RandomMove != null) baselineGroups |= CreaturePrefabBaselineGroup.BaseAiRandomMove;
        if (definition.Flight != null) baselineGroups |= CreaturePrefabBaselineGroup.BaseAiFlight;
        if (definition.Avoid != null) baselineGroups |= CreaturePrefabBaselineGroup.BaseAiAvoid;
        if (definition.Flee != null) baselineGroups |= CreaturePrefabBaselineGroup.BaseAiFlee;
        if (definition.Aggressive != null) baselineGroups |= CreaturePrefabBaselineGroup.BaseAiAggressive;
        if (definition.Messages != null) baselineGroups |= CreaturePrefabBaselineGroup.BaseAiMessages;
        CreaturePrefabBaseline.Capture(prefab, baselineGroups);

        if (TryGetStringTuple(definition.Senses, 4, prefab.name, "base.senses", out string[] senses))
        {
            if (TryParseFloat(senses[0], prefab.name, "base.senses viewRange", out float viewRange)) ai.m_viewRange = viewRange;
            if (TryParseFloat(senses[1], prefab.name, "base.senses viewAngle", out float viewAngle)) ai.m_viewAngle = viewAngle;
            if (TryParseFloat(senses[2], prefab.name, "base.senses hearRange", out float hearRange)) ai.m_hearRange = hearRange;
            if (TryParseBool(senses[3], prefab.name, "base.senses mistVision", out bool mistVision)) ai.m_mistVision = mistVision;
        }

        if (TryGetFloatTuple(definition.IdleSound, 2, prefab.name, "base.idleSound", out float[] idleSound))
        {
            ai.m_idleSoundInterval = idleSound[0];
            ai.m_idleSoundChance = idleSound[1];
        }

        if (TryGetStringTuple(definition.Movement, 4, prefab.name, "base.movement", out string[] movement))
        {
            if (TryParseBool(movement[0], prefab.name, "base.movement patrol", out bool patrol)) ai.m_patrol = patrol;
            if (!TrySetEnumField(ai, "m_pathAgentType", movement[1]))
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' base.movement pathAgentType '{movement[1]}' is invalid.");
            }

            if (TryParseFloat(movement[2], prefab.name, "base.movement moveMinAngle", out float moveMinAngle)) ai.m_moveMinAngle = moveMinAngle;
            if (TryParseBool(movement[3], prefab.name, "base.movement smoothMovement", out bool smoothMovement)) ai.m_smoothMovement = smoothMovement;
        }

        if (TryGetStringTuple(definition.Serpent, 2, prefab.name, "base.serpent", out string[] serpent))
        {
            if (TryParseBool(serpent[0], prefab.name, "base.serpent serpentMovement", out bool serpentMovement)) ai.m_serpentMovement = serpentMovement;
            if (TryParseFloat(serpent[1], prefab.name, "base.serpent serpentTurnRadius", out float serpentTurnRadius)) ai.m_serpentTurnRadius = serpentTurnRadius;
        }

        if (TryGetFloatTuple(definition.RandomMove, 4, prefab.name, "base.randomMove", out float[] randomMove))
        {
            ai.m_jumpInterval = randomMove[0];
            ai.m_randomCircleInterval = randomMove[1];
            ai.m_randomMoveInterval = randomMove[2];
            ai.m_randomMoveRange = randomMove[3];
        }

        if (TryGetStringTuple(definition.Flight, 10, prefab.name, "base.flight", out string[] flight))
        {
            if (TryParseBool(flight[0], prefab.name, "base.flight randomFly", out bool randomFly)) ai.m_randomFly = randomFly;
            if (TryParseFloat(flight[1], prefab.name, "base.flight chanceToTakeoff", out float chanceToTakeoff)) ai.m_chanceToTakeoff = chanceToTakeoff;
            if (TryParseFloat(flight[2], prefab.name, "base.flight chanceToLand", out float chanceToLand)) ai.m_chanceToLand = chanceToLand;
            if (TryParseFloat(flight[3], prefab.name, "base.flight groundDuration", out float groundDuration)) ai.m_groundDuration = groundDuration;
            if (TryParseFloat(flight[4], prefab.name, "base.flight airDuration", out float airDuration)) ai.m_airDuration = airDuration;
            if (TryParseFloat(flight[5], prefab.name, "base.flight maxLandAltitude", out float maxLandAltitude)) ai.m_maxLandAltitude = maxLandAltitude;
            if (TryParseFloat(flight[6], prefab.name, "base.flight takeoffTime", out float takeoffTime)) ai.m_takeoffTime = takeoffTime;
            if (TryParseFloat(flight[7], prefab.name, "base.flight flyAltitudeMin", out float flyAltitudeMin)) ai.m_flyAltitudeMin = flyAltitudeMin;
            if (TryParseFloat(flight[8], prefab.name, "base.flight flyAltitudeMax", out float flyAltitudeMax)) ai.m_flyAltitudeMax = flyAltitudeMax;
            if (TryParseFloat(flight[9], prefab.name, "base.flight flyAbsMinAltitude", out float flyAbsMinAltitude)) ai.m_flyAbsMinAltitude = flyAbsMinAltitude;
        }

        if (TryGetStringTuple(definition.Avoid, 6, prefab.name, "base.avoid", out string[] avoid))
        {
            if (TryParseBool(avoid[0], prefab.name, "base.avoid avoidFire", out bool avoidFire)) ai.m_avoidFire = avoidFire;
            if (TryParseBool(avoid[1], prefab.name, "base.avoid afraidOfFire", out bool afraidOfFire)) ai.m_afraidOfFire = afraidOfFire;
            if (TryParseBool(avoid[2], prefab.name, "base.avoid avoidWater", out bool avoidWater)) ai.m_avoidWater = avoidWater;
            if (TryParseBool(avoid[3], prefab.name, "base.avoid avoidLava", out bool avoidLava)) ai.m_avoidLava = avoidLava;
            if (TryParseBool(avoid[4], prefab.name, "base.avoid skipLavaTargets", out bool skipLavaTargets)) ai.m_skipLavaTargets = skipLavaTargets;
            if (TryParseBool(avoid[5], prefab.name, "base.avoid avoidLavaFlee", out bool avoidLavaFlee)) ai.m_avoidLavaFlee = avoidLavaFlee;
        }

        if (TryGetFloatTuple(definition.Flee, 3, prefab.name, "base.flee", out float[] flee))
        {
            ai.m_fleeRange = flee[0];
            ai.m_fleeAngle = flee[1];
            ai.m_fleeInterval = flee[2];
        }

        if (TryGetStringTuple(definition.Aggressive, 2, prefab.name, "base.aggressive", out string[] aggressive))
        {
            if (TryParseBool(aggressive[0], prefab.name, "base.aggressive aggravatable", out bool aggravatable)) ai.m_aggravatable = aggravatable;
            if (TryParseBool(aggressive[1], prefab.name, "base.aggressive passiveAggressive", out bool passiveAggressive)) ai.m_passiveAggresive = passiveAggressive;
        }

        if (TryGetStringTuple(definition.Messages, 3, prefab.name, "base.messages", out string[] messages))
        {
            ai.m_spawnMessage = messages[0];
            ai.m_deathMessage = messages[1];
            ai.m_alertedMessage = messages[2];
        }

    }

    private static void ApplyMonsterAiDefinition(GameObject prefab, MonsterAI ai, MonsterAiDefinition? definition)
    {
        if (definition == null)
        {
            return;
        }

        CreaturePrefabBaselineGroup baselineGroups = CreaturePrefabBaselineGroup.None;
        if (definition.AlertRange.HasValue) baselineGroups |= CreaturePrefabBaselineGroup.MonsterAiAlertRange;
        if (definition.Hunt != null) baselineGroups |= CreaturePrefabBaselineGroup.MonsterAiHunt;
        if (definition.Chase != null) baselineGroups |= CreaturePrefabBaselineGroup.MonsterAiChase;
        if (definition.Circle != null) baselineGroups |= CreaturePrefabBaselineGroup.MonsterAiCircle;
        if (definition.HurtFlee != null) baselineGroups |= CreaturePrefabBaselineGroup.MonsterAiHurtFlee;
        if (definition.Charge != null) baselineGroups |= CreaturePrefabBaselineGroup.MonsterAiCharge;
        if (definition.Sleep != null) baselineGroups |= CreaturePrefabBaselineGroup.MonsterAiSleep;
        if (definition.AvoidLand.HasValue) baselineGroups |= CreaturePrefabBaselineGroup.MonsterAiAvoidLand;
        CreaturePrefabBaseline.Capture(prefab, baselineGroups);

        if (definition.AlertRange.HasValue)
        {
            ai.m_alertRange = definition.AlertRange.Value;
        }

        if (TryGetStringTuple(definition.Hunt, 3, prefab.name, "monster.hunt", out string[] hunt))
        {
            if (TryParseBool(hunt[0], prefab.name, "monster.hunt enableHuntPlayer", out bool enableHuntPlayer)) ai.m_enableHuntPlayer = enableHuntPlayer;
            if (TryParseBool(hunt[1], prefab.name, "monster.hunt attackPlayerObjects", out bool attackPlayerObjects)) ai.m_attackPlayerObjects = attackPlayerObjects;
            if (TryParseInt(hunt[2], prefab.name, "monster.hunt privateAreaTriggerThreshold", out int privateAreaTriggerThreshold)) ai.m_privateAreaTriggerTreshold = privateAreaTriggerThreshold;
        }

        if (TryGetFloatTuple(definition.Chase, 4, prefab.name, "monster.chase", out float[] chase))
        {
            ai.m_interceptTimeMin = chase[0];
            ai.m_interceptTimeMax = chase[1];
            ai.m_maxChaseDistance = chase[2];
            ai.m_minAttackInterval = chase[3];
        }

        if (TryGetFloatTuple(definition.Circle, 3, prefab.name, "monster.circle", out float[] circle))
        {
            ai.m_circleTargetInterval = circle[0];
            ai.m_circleTargetDuration = circle[1];
            ai.m_circleTargetDistance = circle[2];
        }

        if (TryGetStringTuple(definition.HurtFlee, 7, prefab.name, "monster.hurtFlee", out string[] hurtFlee))
        {
            if (TryParseBool(hurtFlee[0], prefab.name, "monster.hurtFlee fleeIfHurtWhenTargetCantBeReached", out bool fleeIfHurt)) ai.m_fleeIfHurtWhenTargetCantBeReached = fleeIfHurt;
            if (TryParseFloat(hurtFlee[1], prefab.name, "monster.hurtFlee fleeUnreachableSinceAttacking", out float sinceAttacking) &&
                TryParseFloat(hurtFlee[2], prefab.name, "monster.hurtFlee fleeUnreachableSinceHurt", out float sinceHurt))
            {
                ai.m_fleeUnreachableSinceAttacking = sinceAttacking;
                ai.m_fleeUnreachableSinceHurt = sinceHurt;
                CreatureFleeTiming.Configure(ai, sinceAttacking, sinceHurt);
            }
            if (TryParseBool(hurtFlee[3], prefab.name, "monster.hurtFlee fleeIfNotAlerted", out bool fleeIfNotAlerted)) ai.m_fleeIfNotAlerted = fleeIfNotAlerted;
            if (TryParseFloat(hurtFlee[4], prefab.name, "monster.hurtFlee fleeIfLowHealth", out float lowHealth)) ai.m_fleeIfLowHealth = lowHealth;
            if (TryParseFloat(hurtFlee[5], prefab.name, "monster.hurtFlee fleeTimeSinceHurt", out float timeSinceHurt)) ai.m_fleeTimeSinceHurt = timeSinceHurt;
            if (TryParseBool(hurtFlee[6], prefab.name, "monster.hurtFlee fleeInLava", out bool fleeInLava)) ai.m_fleeInLava = fleeInLava;
        }

        if (TryGetStringTuple(definition.Charge, 2, prefab.name, "monster.charge", out string[] charge))
        {
            if (TryParseBool(charge[0], prefab.name, "monster.charge circulateWhileCharging", out bool circulate)) ai.m_circulateWhileCharging = circulate;
            if (TryParseBool(charge[1], prefab.name, "monster.charge circulateWhileChargingFlying", out bool circulateFlying)) ai.m_circulateWhileChargingFlying = circulateFlying;
        }

        if (TryGetStringTuple(definition.Sleep, 7, prefab.name, "monster.sleep", out string[] sleep))
        {
            if (TryParseBool(sleep[0], prefab.name, "monster.sleep sleeping", out bool sleeping)) ai.m_sleeping = sleeping;
            if (TryParseFloat(sleep[1], prefab.name, "monster.sleep wakeupRange", out float wakeupRange)) ai.m_wakeupRange = wakeupRange;
            if (TryParseBool(sleep[2], prefab.name, "monster.sleep noiseWakeup", out bool noiseWakeup)) ai.m_noiseWakeup = noiseWakeup;
            if (TryParseFloat(sleep[3], prefab.name, "monster.sleep maxNoiseWakeupRange", out float maxNoiseWakeupRange)) ai.m_maxNoiseWakeupRange = maxNoiseWakeupRange;
            if (TryParseFloat(sleep[4], prefab.name, "monster.sleep wakeUpDelayMin", out float wakeUpDelayMin)) ai.m_wakeUpDelayMin = wakeUpDelayMin;
            if (TryParseFloat(sleep[5], prefab.name, "monster.sleep wakeUpDelayMax", out float wakeUpDelayMax)) ai.m_wakeUpDelayMax = wakeUpDelayMax;
            if (TryParseFloat(sleep[6], prefab.name, "monster.sleep fallAsleepDistance", out float fallAsleepDistance)) ai.m_fallAsleepDistance = fallAsleepDistance;
        }

        if (definition.AvoidLand.HasValue)
        {
            ai.m_avoidLand = definition.AvoidLand.Value;
        }

    }

    private static bool TryGetStringTuple(List<string>? tuple, int expectedCount, string prefabName, string label, out string[] values)
    {
        values = Array.Empty<string>();
        if (tuple == null)
        {
            return false;
        }

        string[] cleaned = tuple
            .Select(value => (value ?? "").Trim())
            .ToArray();
        if (cleaned.Length != expectedCount)
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{prefabName}' {label} tuple expected {expectedCount} values but got {cleaned.Length}.");
            return false;
        }

        values = cleaned;
        return true;
    }

    private static bool TryGetFloatTuple(List<float>? tuple, int expectedCount, string prefabName, string label, out float[] values)
    {
        values = Array.Empty<float>();
        if (tuple == null)
        {
            return false;
        }

        if (tuple.Count != expectedCount)
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{prefabName}' {label} tuple expected {expectedCount} values but got {tuple.Count}.");
            return false;
        }

        values = tuple.ToArray();
        return true;
    }

    private static bool TryParseBool(string token, string prefabName, string label, out bool value)
    {
        if (CreatureYaml.TryParseFlexibleBool(token, out value))
        {
            return true;
        }

        CreatureManagerPlugin.Log.LogWarning($"Creature '{prefabName}' {label} has invalid boolean '{token}'.");
        return false;
    }

    private static bool TrySetEnumField(object target, string fieldName, string token)
    {
        System.Reflection.FieldInfo? field = target.GetType().GetField(fieldName);
        Type? enumType = field?.FieldType;
        if (field == null || enumType == null || !enumType.IsEnum)
        {
            return false;
        }

        try
        {
            object value = Enum.Parse(enumType, token, ignoreCase: true);
            field.SetValue(target, value);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void ApplyProjectileDefinition(ProjectileDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.Prefab))
        {
            CreatureManagerPlugin.Log.LogWarning("Skipping projectile definition without prefab.");
            return;
        }

        GameObject? prefab = CreaturePrefabRegistry.GetPrefab(definition.Prefab!.Trim());
        if (prefab == null)
        {
            CreatureManagerPlugin.Log.LogWarning($"Skipping projectile '{definition.Prefab}': prefab not found.");
            return;
        }

        ProjectileComponentDefinition? projectileDefinition = definition.Projectile;
        bool setSpawnOnHit = projectileDefinition?.SpawnOnHitSpecified == true;
        bool setRandomSpawnOnHit = projectileDefinition?.RandomSpawnOnHitSpecified == true;
        bool setRandomSpawnOnHitCount = projectileDefinition?.RandomSpawnOnHitCountSpecified == true;
        Projectile? projectile = null;
        GameObject? spawnOnHit = null;
        if (setSpawnOnHit || setRandomSpawnOnHit || setRandomSpawnOnHitCount)
        {
            projectile = prefab.GetComponent<Projectile>();
            if (projectile == null)
            {
                CreatureManagerPlugin.Log.LogWarning($"Projectile definition '{prefab.name}' sets projectile fields, but the prefab has no root Projectile component.");
                return;
            }
        }

        if (setSpawnOnHit)
        {
            string? spawnOnHitName = projectileDefinition!.SpawnOnHit?.Trim();
            if (spawnOnHitName != null)
            {
                spawnOnHit = CreaturePrefabRegistry.GetPrefab(spawnOnHitName);
                if (spawnOnHit == null)
                {
                    CreatureManagerPlugin.Log.LogWarning($"Projectile definition '{prefab.name}' references missing projectile.spawnOnHit prefab '{spawnOnHitName}'.");
                    return;
                }
            }
        }

        List<GameObject>? randomSpawnOnHit = null;
        if (setRandomSpawnOnHit)
        {
            if (!CreatureYaml.TryParseSpawnPrefabEntries(
                    projectileDefinition!.RandomSpawnOnHit,
                    out List<(string PrefabName, int Weight)> weightedRandomSpawnPrefabs,
                    out string randomSpawnError,
                    allowEmpty: true))
            {
                CreatureManagerPlugin.Log.LogWarning(
                    $"Projectile definition '{prefab.name}' has invalid projectile.randomSpawnOnHit: {randomSpawnError}");
                return;
            }

            randomSpawnOnHit = new List<GameObject>(weightedRandomSpawnPrefabs.Sum(entry => entry.Weight));
            foreach ((string randomSpawnPrefabName, int weight) in weightedRandomSpawnPrefabs)
            {
                GameObject? randomSpawnPrefab = CreaturePrefabRegistry.GetPrefab(randomSpawnPrefabName);
                if (randomSpawnPrefab == null)
                {
                    CreatureManagerPlugin.Log.LogWarning(
                        $"Projectile definition '{prefab.name}' references missing projectile.randomSpawnOnHit prefab '{randomSpawnPrefabName}'.");
                    return;
                }

                for (int weightIndex = 0; weightIndex < weight; ++weightIndex)
                {
                    randomSpawnOnHit.Add(randomSpawnPrefab);
                }
            }
        }

        int randomSpawnOnHitCount = 0;
        if (setRandomSpawnOnHitCount)
        {
            if (projectileDefinition!.RandomSpawnOnHitCount is not int configuredCount ||
                configuredCount is < 0 or > CreatureYaml.MaxExpandedSpawnPrefabCount)
            {
                CreatureManagerPlugin.Log.LogWarning(
                    $"Projectile definition '{prefab.name}' has invalid projectile.randomSpawnOnHitCount.");
                return;
            }

            randomSpawnOnHitCount = configuredCount;
        }

        SpawnAbility? spawnAbility = null;
        GameObject[]? spawnPrefabs = null;
        if (definition.SpawnAbility?.SpawnPrefabs != null)
        {
            spawnAbility = prefab.GetComponent<SpawnAbility>();
            if (spawnAbility == null)
            {
                CreatureManagerPlugin.Log.LogWarning($"Projectile definition '{prefab.name}' sets spawnAbility.spawnPrefabs, but the prefab has no root SpawnAbility component.");
                return;
            }

            if (!CreatureYaml.TryParseSpawnPrefabEntries(
                    definition.SpawnAbility.SpawnPrefabs,
                    out List<(string PrefabName, int Weight)> weightedSpawnPrefabs,
                    out string spawnPrefabError))
            {
                CreatureManagerPlugin.Log.LogWarning($"Projectile definition '{prefab.name}' has invalid spawnAbility.spawnPrefabs: {spawnPrefabError}");
                return;
            }

            int expandedCount = weightedSpawnPrefabs.Sum(entry => entry.Weight);
            spawnPrefabs = new GameObject[expandedCount];
            int expandedIndex = 0;
            foreach ((string spawnPrefabName, int weight) in weightedSpawnPrefabs)
            {
                GameObject? spawnPrefab = CreaturePrefabRegistry.GetPrefab(spawnPrefabName);
                if (spawnPrefab == null)
                {
                    CreatureManagerPlugin.Log.LogWarning($"Projectile definition '{prefab.name}' references missing spawnAbility.spawnPrefabs prefab '{spawnPrefabName}'.");
                    return;
                }

                for (int weightIndex = 0; weightIndex < weight; ++weightIndex)
                {
                    spawnPrefabs[expandedIndex++] = spawnPrefab;
                }
            }
        }

        CreaturePrefabBaselineGroup baselineGroups = CreaturePrefabBaselineGroup.None;
        if (setSpawnOnHit) baselineGroups |= CreaturePrefabBaselineGroup.ProjectileSpawnOnHit;
        if (setRandomSpawnOnHit || setRandomSpawnOnHitCount)
        {
            baselineGroups |= CreaturePrefabBaselineGroup.ProjectileRandomSpawnOnHit;
        }
        if (spawnPrefabs != null) baselineGroups |= CreaturePrefabBaselineGroup.SpawnAbilitySpawnPrefabs;
        CreaturePrefabBaseline.Capture(prefab, baselineGroups);

        if (setSpawnOnHit)
        {
            projectile!.m_spawnOnHit = spawnOnHit;
        }

        if (setRandomSpawnOnHit)
        {
            projectile!.m_randomSpawnOnHit = randomSpawnOnHit!;
        }

        if (setRandomSpawnOnHitCount)
        {
            projectile!.m_randomSpawnOnHitCount = randomSpawnOnHitCount;
        }

        if (spawnPrefabs != null)
        {
            spawnAbility!.m_spawnPrefab = spawnPrefabs;
        }
    }

    private static void ApplyAttackDefinition(AttackDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.Prefab))
        {
            CreatureManagerPlugin.Log.LogWarning("Skipping attack definition without prefab.");
            return;
        }

        GameObject? prefab = CreaturePrefabRegistry.GetPrefab(definition.Prefab!.Trim());
        if (prefab == null)
        {
            CreatureManagerPlugin.Log.LogWarning($"Skipping attack '{definition.Prefab}': prefab not found.");
            return;
        }

        ItemDrop itemDrop = prefab.GetComponent<ItemDrop>();
        if (itemDrop == null)
        {
            CreatureManagerPlugin.Log.LogWarning($"Attack '{prefab.name}' has no ItemDrop component.");
            return;
        }

        ItemDrop.ItemData.SharedData shared = itemDrop.m_itemData.m_shared;
        CreaturePrefabBaselineGroup baselineGroups = CreaturePrefabBaselineGroup.None;
        if (definition.Damage != null) baselineGroups |= CreaturePrefabBaselineGroup.AttackDamage;
        if (definition.Attack != null) baselineGroups |= CreaturePrefabBaselineGroup.AttackTuple;
        if (definition.StatusEffect != null) baselineGroups |= CreaturePrefabBaselineGroup.AttackStatusEffect;
        if (definition.Projectile != null) baselineGroups |= CreaturePrefabBaselineGroup.AttackProjectile;
        if (definition.Ai != null) baselineGroups |= CreaturePrefabBaselineGroup.AttackAi;
        if (shared.m_attack == null) baselineGroups |= CreaturePrefabBaselineGroup.AttackTuple;
        CreaturePrefabBaseline.Capture(prefab, baselineGroups);

        if (shared.m_attack == null)
        {
            shared.m_attack = new Attack();
        }

        ApplyAttackDamage(shared, definition.Damage);
        ApplyAttackTuple(prefab, shared.m_attack, definition.Attack);
        ApplyAttackStatusEffectTuple(prefab, shared, definition.StatusEffect);
        ApplyProjectileTuple(prefab, shared.m_attack, definition.Projectile);
        ApplyAttackAiTuple(prefab, shared, definition.Ai);
    }

    private static void ApplyAttackDamage(ItemDrop.ItemData.SharedData shared, AttackDamageDefinition? definition)
    {
        if (definition == null)
        {
            return;
        }

        HitData.DamageTypes damages = shared.m_damages;
        ApplyDamageValue(ref damages.m_damage, definition.Damage);
        ApplyDamageValue(ref damages.m_blunt, definition.Blunt);
        ApplyDamageValue(ref damages.m_slash, definition.Slash);
        ApplyDamageValue(ref damages.m_pierce, definition.Pierce);
        ApplyDamageValue(ref damages.m_chop, definition.Chop);
        ApplyDamageValue(ref damages.m_pickaxe, definition.Pickaxe);
        ApplyDamageValue(ref damages.m_fire, definition.Fire);
        ApplyDamageValue(ref damages.m_frost, definition.Frost);
        ApplyDamageValue(ref damages.m_lightning, definition.Lightning);
        ApplyDamageValue(ref damages.m_poison, definition.Poison);
        ApplyDamageValue(ref damages.m_spirit, definition.Spirit);
        shared.m_damages = damages;

        if (definition.AttackForce.HasValue)
        {
            shared.m_attackForce = definition.AttackForce.Value;
        }

        if (definition.ToolTier.HasValue)
        {
            shared.m_toolTier = definition.ToolTier.Value;
        }
    }

    private static void ApplyDamageValue(ref float target, float? value)
    {
        if (value.HasValue)
        {
            target = value.Value;
        }
    }

    private static void ApplyAttackTuple(GameObject prefab, Attack attack, List<string>? tuple)
    {
        if (tuple == null)
        {
            return;
        }

        string[] tokens = CleanTuple(tuple);
        if (tokens.Length != 2)
        {
            CreatureManagerPlugin.Log.LogWarning($"Attack '{prefab.name}' attack tuple expected '[type, animation]' but got {tokens.Length} values.");
            return;
        }

        if (Enum.TryParse(tokens[0], true, out Attack.AttackType attackType))
        {
            attack.m_attackType = attackType;
        }
        else
        {
            CreatureManagerPlugin.Log.LogWarning($"Attack '{prefab.name}' has unknown attack type '{tokens[0]}'.");
        }

        attack.m_attackAnimation = tokens[1];
    }

    private static void ApplyProjectileTuple(GameObject prefab, Attack attack, List<string>? tuple)
    {
        if (tuple == null)
        {
            return;
        }

        string[] tokens = CleanTuple(tuple);
        if (tokens.Length == 0)
        {
            return;
        }

        if (tokens.Length is < 1 or > 4)
        {
            CreatureManagerPlugin.Log.LogWarning($"Attack '{prefab.name}' projectile tuple expected '[prefab, velocity, accuracy, count]' with 1-4 values but got {tokens.Length}.");
            return;
        }

        GameObject? projectile = CreaturePrefabRegistry.GetPrefab(tokens[0]);
        if (projectile == null)
        {
            CreatureManagerPlugin.Log.LogWarning($"Attack '{prefab.name}' projectile prefab '{tokens[0]}' was not found.");
            return;
        }

        attack.m_attackProjectile = projectile;
        if (tokens.Length >= 2 && TryParseFloat(tokens[1], prefab.name, "projectile velocity", out float velocity))
        {
            attack.m_projectileVel = velocity;
        }

        if (tokens.Length >= 3 && TryParseFloat(tokens[2], prefab.name, "projectile accuracy", out float accuracy))
        {
            attack.m_projectileAccuracy = accuracy;
        }

        if (tokens.Length >= 4 && TryParseInt(tokens[3], prefab.name, "projectile count", out int count))
        {
            attack.m_projectiles = count;
        }
    }

    private static void ApplyAttackStatusEffectTuple(GameObject prefab, ItemDrop.ItemData.SharedData shared, List<string>? tuple)
    {
        if (tuple == null)
        {
            return;
        }

        string[] tokens = CleanTuple(tuple);
        if (tokens.Length != 2)
        {
            CreatureManagerPlugin.Log.LogWarning($"Attack '{prefab.name}' statusEffect tuple expected '[effect, chance]' but got {tokens.Length} values.");
            return;
        }

        if (!TryParseFloat(tokens[1], prefab.name, "status effect chance", out float chance))
        {
            return;
        }

        StatusEffect? statusEffect = ResolveAttackStatusEffect(tokens[0]);
        if (statusEffect == null)
        {
            CreatureManagerPlugin.Log.LogWarning($"Attack '{prefab.name}' status effect '{tokens[0]}' was not found in ObjectDB.");
            return;
        }

        if (chance is < 0f or > 1f)
        {
            CreatureManagerPlugin.Log.LogWarning($"Attack '{prefab.name}' status effect chance {chance.ToString(CultureInfo.InvariantCulture)} is outside 0-1 and will be clamped.");
        }

        shared.m_attackStatusEffect = statusEffect;
        shared.m_attackStatusEffectChance = Mathf.Clamp01(chance);
    }

    private static StatusEffect? ResolveAttackStatusEffect(string effectName)
    {
        ObjectDB? objectDb = ObjectDB.instance;
        if (objectDb == null || objectDb.m_StatusEffects == null)
        {
            return null;
        }

        StatusEffect? statusEffect = objectDb.GetStatusEffect(effectName.GetStableHashCode());
        return statusEffect ?? objectDb.m_StatusEffects.FirstOrDefault(candidate =>
            candidate != null && string.Equals(candidate.name, effectName, StringComparison.OrdinalIgnoreCase));
    }

    private static void ApplyAttackAiTuple(GameObject prefab, ItemDrop.ItemData.SharedData shared, List<float>? tuple)
    {
        if (tuple == null)
        {
            return;
        }

        if (tuple.Count != 4)
        {
            CreatureManagerPlugin.Log.LogWarning($"Attack '{prefab.name}' ai tuple expected '[interval, minRange, maxRange, maxAngle]' but got {tuple.Count} values.");
            return;
        }

        shared.m_aiAttackInterval = tuple[0];
        shared.m_aiAttackRangeMin = tuple[1];
        shared.m_aiAttackRange = tuple[2];
        shared.m_aiAttackMaxAngle = tuple[3];
    }

    private static string[] CleanTuple(IEnumerable<string> tuple)
    {
        return tuple
            .Select(value => value?.Trim() ?? "")
            .Where(value => value.Length > 0)
            .ToArray();
    }

    private static bool TryParseFloat(string token, string prefabName, string label, out float value)
    {
        if (float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        CreatureManagerPlugin.Log.LogWarning($"Attack '{prefabName}' has invalid {label} '{token}'.");
        return false;
    }

    private static bool TryParseInt(string token, string prefabName, string label, out int value)
    {
        if (int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        CreatureManagerPlugin.Log.LogWarning($"Attack '{prefabName}' has invalid {label} '{token}'.");
        return false;
    }

    private static void ApplyCharacter(GameObject prefab, CharacterDefinition? definition)
    {
        if (definition == null)
        {
            return;
        }

        Character character = prefab.GetComponent<Character>();
        if (character == null)
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' has no Character component.");
            return;
        }

        CreaturePrefabBaselineGroup baselineGroups = CreaturePrefabBaselineGroup.None;
        if (definition.Name != null || definition.Faction != null) baselineGroups |= CreaturePrefabBaselineGroup.CharacterIdentity;
        if (!string.IsNullOrWhiteSpace(definition.Boss)) baselineGroups |= CreaturePrefabBaselineGroup.CharacterBoss;
        if (definition.DefeatSetGlobalKey != null) baselineGroups |= CreaturePrefabBaselineGroup.CharacterGlobalKey;
        if (!string.IsNullOrWhiteSpace(definition.Health)) baselineGroups |= CreaturePrefabBaselineGroup.CharacterHealth;
        if (definition.DamageModifiers != null) baselineGroups |= CreaturePrefabBaselineGroup.CharacterDamageModifiers;
        if (!string.IsNullOrWhiteSpace(definition.Speed)) baselineGroups |= CreaturePrefabBaselineGroup.CharacterSpeed;
        if (!string.IsNullOrWhiteSpace(definition.Jump)) baselineGroups |= CreaturePrefabBaselineGroup.CharacterJump;
        if (!string.IsNullOrWhiteSpace(definition.Swim)) baselineGroups |= CreaturePrefabBaselineGroup.CharacterSwim;
        if (!string.IsNullOrWhiteSpace(definition.Flight)) baselineGroups |= CreaturePrefabBaselineGroup.CharacterFlight;
        CreaturePrefabBaseline.Capture(prefab, baselineGroups);

        if (definition.Name != null) character.m_name = definition.Name;
        if (definition.Faction != null)
        {
            if (CreatureFactionManager.TryGetFaction(definition.Faction, out Character.Faction faction))
            {
                character.m_faction = faction;
            }
            else
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' has unknown faction '{definition.Faction}'.");
            }
        }

        ApplyBossTuple(character, definition.Boss);
        if (definition.DefeatSetGlobalKey != null) character.m_defeatSetGlobalKey = definition.DefeatSetGlobalKey;
        ApplyHealthTuple(character, definition.Health);

        ApplyDamageModifiers(character, definition.DamageModifiers);
        ApplySpeedTuple(character, definition.Speed);
        ApplyJumpTuple(character, definition.Jump);
        ApplySwimTuple(character, definition.Swim);
        ApplyFlightTuple(character, definition.Flight);
    }

    private static void ApplyBossTuple(Character character, string? tuple)
    {
        string tupleValue = tuple ?? "";
        if (string.IsNullOrWhiteSpace(tupleValue))
        {
            return;
        }

        if (!CreatureYaml.TryParseBossTuple(tupleValue, out bool boss, out bool dontHideBossHud, out string? bossEvent, out string error))
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{character.name}' boss skipped: {error}");
            return;
        }

        character.m_boss = boss;
        character.m_dontHideBossHud = dontHideBossHud;
        if (bossEvent != null)
        {
            character.m_bossEvent = bossEvent;
        }
    }

    private static void ApplyHealthTuple(Character character, string? tuple)
    {
        string tupleValue = tuple ?? "";
        // Keep the prefab's health/regen pair; level-rule protection alone cannot undo this override.
        if (string.IsNullOrWhiteSpace(tupleValue) || CreatureLevelManager.IsFrozenKingPhaseTwo(character))
        {
            return;
        }

        if (!CreatureYaml.TryParseHealthTuple(tupleValue, out float health, out float? regenAllHPTime, out string error))
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{character.name}' health skipped: {error}");
            return;
        }

        character.m_health = health;
        if (regenAllHPTime.HasValue)
        {
            character.m_regenAllHPTime = regenAllHPTime.Value;
        }
    }

    private static void ApplyDamageModifiers(Character character, DamageModifiersDefinition? definition)
    {
        if (definition == null)
        {
            return;
        }

        HitData.DamageModifiers modifiers = character.m_damageModifiers;
        ApplyDamageModifier(ref modifiers.m_blunt, definition.Blunt);
        ApplyDamageModifier(ref modifiers.m_slash, definition.Slash);
        ApplyDamageModifier(ref modifiers.m_pierce, definition.Pierce);
        ApplyDamageModifier(ref modifiers.m_chop, definition.Chop);
        ApplyDamageModifier(ref modifiers.m_pickaxe, definition.Pickaxe);
        ApplyDamageModifier(ref modifiers.m_fire, definition.Fire);
        ApplyDamageModifier(ref modifiers.m_frost, definition.Frost);
        ApplyDamageModifier(ref modifiers.m_lightning, definition.Lightning);
        ApplyDamageModifier(ref modifiers.m_poison, definition.Poison);
        ApplyDamageModifier(ref modifiers.m_spirit, definition.Spirit);
        character.m_damageModifiers = modifiers;
    }

    private static void ApplyDamageModifier(ref HitData.DamageModifier target, string? value)
    {
        if (value == null)
        {
            return;
        }

        if (Enum.TryParse(value, true, out HitData.DamageModifier modifier))
        {
            target = modifier;
        }
        else
        {
            CreatureManagerPlugin.Log.LogWarning($"Unknown damage modifier '{value}'.");
        }
    }

    private static void ApplySpeedTuple(Character character, string? tuple)
    {
        string tupleValue = tuple ?? "";
        if (string.IsNullOrWhiteSpace(tupleValue))
        {
            return;
        }

        if (!CreatureYaml.TryParseFloatTuple(tupleValue, 7, "speed", out float[] values, out string error))
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{character.name}' speed skipped: {error}");
            return;
        }

        character.m_crouchSpeed = values[0];
        character.m_walkSpeed = values[1];
        character.m_speed = values[2];
        character.m_turnSpeed = values[3];
        character.m_runSpeed = values[4];
        character.m_runTurnSpeed = values[5];
        character.m_acceleration = values[6];
    }

    private static void ApplyJumpTuple(Character character, string? tuple)
    {
        string tupleValue = tuple ?? "";
        if (string.IsNullOrWhiteSpace(tupleValue))
        {
            return;
        }

        if (!CreatureYaml.TryParseFloatTuple(tupleValue, 5, "jump", out float[] values, out string error))
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{character.name}' jump skipped: {error}");
            return;
        }

        character.m_jumpForce = values[0];
        character.m_jumpForceForward = values[1];
        character.m_jumpForceTiredFactor = values[2];
        character.m_airControl = values[3];
        character.m_jumpStaminaUsage = values[4];
    }

    private static void ApplySwimTuple(Character character, string? tuple)
    {
        string tupleValue = tuple ?? "";
        if (string.IsNullOrWhiteSpace(tupleValue))
        {
            return;
        }

        if (!CreatureYaml.TryParseBoolFloatTuple(tupleValue, 4, "swim", out bool canSwim, out float[] values, out string error))
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{character.name}' swim skipped: {error}");
            return;
        }

        character.m_canSwim = canSwim;
        character.m_swimDepth = values[0];
        character.m_swimSpeed = values[1];
        character.m_swimTurnSpeed = values[2];
        character.m_swimAcceleration = values[3];
    }

    private static void ApplyFlightTuple(Character character, string? tuple)
    {
        string tupleValue = tuple ?? "";
        if (string.IsNullOrWhiteSpace(tupleValue))
        {
            return;
        }

        if (!CreatureYaml.TryParseBoolFloatTuple(tupleValue, 3, "flight", out bool flying, out float[] values, out string error))
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{character.name}' flight skipped: {error}");
            return;
        }

        character.m_flying = flying;
        character.m_flySlowSpeed = values[0];
        character.m_flyFastSpeed = values[1];
        character.m_flyTurnSpeed = values[2];
    }

    internal static bool TryGetRandomHairPrefabs(Humanoid humanoid, out IReadOnlyList<GameObject> prefabs)
    {
        if (humanoid == null)
        {
            prefabs = Array.Empty<GameObject>();
            return false;
        }

        return TryGetRandomHairPrefabs(humanoid.gameObject, out prefabs);
    }

    internal static bool TryGetRandomHairPrefabs(GameObject creature, out IReadOnlyList<GameObject> prefabs)
    {
        prefabs = Array.Empty<GameObject>();
        if (creature == null ||
            !RandomHairPrefabsByCreature.TryGetValue(GetPrefabName(creature.name), out GameObject[] values))
        {
            return false;
        }

        prefabs = values;
        return true;
    }

    internal static bool TryGetConfiguredAppearanceHairColor(Humanoid humanoid, out Vector3 color)
    {
        color = Vector3.one;
        if (!TryGetConfiguredAppearance(humanoid, out CreatureAppearanceRuntimeState appearance) ||
            !appearance.HairColor.HasValue)
        {
            return false;
        }

        color = appearance.HairColor.Value;
        return true;
    }

    internal static bool TryGetConfiguredAppearance(
        Humanoid humanoid,
        out CreatureAppearanceRuntimeState appearance)
    {
        appearance = null!;
        return humanoid != null &&
               AppearanceByCreature.TryGetValue(GetPrefabName(humanoid.gameObject.name), out appearance);
    }

    internal static bool TryGetConfiguredRagdollAppearance(
        VisEquipment visEquipment,
        out CreatureAppearanceRuntimeState appearance)
    {
        appearance = null!;
        return visEquipment != null &&
               AppearanceByRagdollPrefab.TryGetValue(
                   GetPrefabName(visEquipment.gameObject.name),
                   out appearance);
    }

    internal static Vector3 GetInheritedAppearanceHairColor(Humanoid humanoid)
    {
        if (humanoid == null)
        {
            return Vector3.one;
        }

        GameObject? prefab = CreaturePrefabRegistry.GetPrefab(GetPrefabName(humanoid.gameObject.name));
        VisEquipment? visEquipment = prefab != null ? prefab.GetComponent<VisEquipment>() : null;
        return visEquipment?.m_hairColor ?? Vector3.one;
    }

    internal static bool IsConfirmedHairItemPrefab(GameObject itemPrefab)
    {
        if (itemPrefab == null)
        {
            return false;
        }

        ItemDrop? itemDrop = itemPrefab.GetComponent<ItemDrop>();
        ItemDrop.ItemData.SharedData? shared = itemDrop?.m_itemData?.m_shared;
        return shared != null &&
               shared.m_itemType == ItemDrop.ItemData.ItemType.Helmet &&
               !string.IsNullOrWhiteSpace(shared.m_name) &&
               shared.m_name.StartsWith("$customization_hair", StringComparison.OrdinalIgnoreCase) &&
               HasAttachableHeadVisual(itemPrefab);
    }

    internal static bool IsConfirmedHairOnly(IEnumerable<GameObject>? itemPrefabs)
    {
        if (itemPrefabs == null)
        {
            return false;
        }

        bool foundAny = false;
        foreach (GameObject itemPrefab in itemPrefabs)
        {
            if (itemPrefab == null || !IsConfirmedHairItemPrefab(itemPrefab))
            {
                return false;
            }

            foundAny = true;
        }

        return foundAny;
    }

    private static void ApplyHumanoid(GameObject prefab, HumanoidDefinition? definition)
    {
        if (definition == null)
        {
            return;
        }

        Humanoid humanoid = prefab.GetComponent<Humanoid>();
        if (humanoid == null)
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' has no Humanoid component.");
            return;
        }

        bool clearInheritedRandomHairArmor = definition.RandomHair != null &&
                                             definition.RandomArmor == null &&
                                             IsConfirmedHairOnly(humanoid.m_randomArmor);
        CreaturePrefabBaselineGroup baselineGroups = CreaturePrefabBaselineGroup.None;
        if (definition.DefaultItems != null) baselineGroups |= CreaturePrefabBaselineGroup.HumanoidDefaultItems;
        if (definition.RandomWeapon != null) baselineGroups |= CreaturePrefabBaselineGroup.HumanoidRandomWeapon;
        if (definition.RandomArmor != null || clearInheritedRandomHairArmor) baselineGroups |= CreaturePrefabBaselineGroup.HumanoidRandomArmor;
        if (definition.RandomShield != null) baselineGroups |= CreaturePrefabBaselineGroup.HumanoidRandomShield;
        if (definition.RandomItems != null) baselineGroups |= CreaturePrefabBaselineGroup.HumanoidRandomItems;
        if (definition.RandomSets != null) baselineGroups |= CreaturePrefabBaselineGroup.HumanoidRandomSets;
        CreaturePrefabBaseline.Capture(prefab, baselineGroups);

        if (definition.DefaultItems != null)
        {
            humanoid.m_defaultItems = BuildDefaultItems(prefab, definition.DefaultItems).ToArray();
        }

        if (definition.RandomWeapon != null)
        {
            humanoid.m_randomWeapon = ResolveItemPrefabs(prefab, "randomWeapon", definition.RandomWeapon).ToArray();
        }

        if (definition.RandomArmor != null)
        {
            humanoid.m_randomArmor = ResolveItemPrefabs(prefab, "randomArmor", definition.RandomArmor).ToArray();
        }
        else if (clearInheritedRandomHairArmor)
        {
            humanoid.m_randomArmor = Array.Empty<GameObject>();
        }

        if (definition.RandomHair != null)
        {
            RandomHairPrefabsByCreature[GetPrefabName(prefab.name)] =
                ResolveRandomHairPrefabs(prefab, definition.RandomHair).ToArray();
        }

        if (definition.RandomShield != null)
        {
            humanoid.m_randomShield = ResolveItemPrefabs(prefab, "randomShield", definition.RandomShield).ToArray();
        }

        if (definition.RandomItems != null)
        {
            humanoid.m_randomItems = BuildRandomItems(prefab, definition.RandomItems).ToArray();
        }

        if (definition.RandomSets != null)
        {
            humanoid.m_randomSets = BuildRandomSets(prefab, definition.RandomSets).ToArray();
        }
    }

    private static List<GameObject> ResolveRandomHairPrefabs(GameObject creaturePrefab, IEnumerable<string> itemNames)
    {
        List<GameObject> itemPrefabs = ResolveItemPrefabs(creaturePrefab, "randomHair", itemNames);
        for (int index = itemPrefabs.Count - 1; index >= 0; index--)
        {
            GameObject itemPrefab = itemPrefabs[index];
            GameObject? objectDbPrefab = ObjectDB.instance?.GetItemPrefab(itemPrefab.name);
            if (objectDbPrefab == null)
            {
                CreatureManagerPlugin.Log.LogWarning(
                    $"Creature '{creaturePrefab.name}' humanoid.randomHair item prefab '{itemPrefab.name}' is not registered in ObjectDB and was skipped.");
                itemPrefabs.RemoveAt(index);
                continue;
            }

            if (HasAttachableHeadVisual(objectDbPrefab))
            {
                itemPrefabs[index] = objectDbPrefab;
                continue;
            }

            CreatureManagerPlugin.Log.LogWarning(
                $"Creature '{creaturePrefab.name}' humanoid.randomHair item prefab '{itemPrefab.name}' has no direct attach or attach_skin visual and was skipped.");
            itemPrefabs.RemoveAt(index);
        }

        return itemPrefabs;
    }

    private static bool HasAttachableHeadVisual(GameObject itemPrefab)
    {
        if (itemPrefab == null)
        {
            return false;
        }

        Transform transform = itemPrefab.transform;
        for (int index = 0; index < transform.childCount; index++)
        {
            string childName = transform.GetChild(index).name;
            if (childName.Equals("attach", StringComparison.Ordinal) ||
                childName.Equals("attach_skin", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static List<GameObject> ResolveItemPrefabs(GameObject creaturePrefab, string fieldName, IEnumerable<string> itemNames)
    {
        List<GameObject> itemPrefabs = new();
        foreach (string itemName in itemNames)
        {
            string prefabName = itemName.Trim();
            if (prefabName.Length == 0)
            {
                continue;
            }

            GameObject? itemPrefab = ResolveItemPrefab(creaturePrefab, fieldName, prefabName);
            if (itemPrefab != null)
            {
                itemPrefabs.Add(itemPrefab);
            }
        }

        return itemPrefabs;
    }

    private static GameObject? ResolveItemPrefab(GameObject creaturePrefab, string fieldName, string prefabName)
    {
        GameObject? itemPrefab = CreaturePrefabRegistry.GetPrefab(prefabName);
        if (itemPrefab == null)
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{creaturePrefab.name}' humanoid.{fieldName} item prefab '{prefabName}' was not found.");
            return null;
        }

        if (itemPrefab.GetComponent<ItemDrop>() == null)
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{creaturePrefab.name}' humanoid.{fieldName} item prefab '{prefabName}' has no ItemDrop component.");
            return null;
        }

        return itemPrefab;
    }

    private static List<Humanoid.RandomItem> BuildRandomItems(GameObject creaturePrefab, IEnumerable<string> lines)
    {
        List<Humanoid.RandomItem> randomItems = new();
        foreach (string line in lines)
        {
            if (!CreatureYaml.TryParseRandomItemTuple(line, out string prefabName, out float chance, out string error))
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{creaturePrefab.name}' humanoid.randomItems entry skipped: {error}");
                continue;
            }

            GameObject? itemPrefab = ResolveItemPrefab(creaturePrefab, "randomItems", prefabName);
            if (itemPrefab == null)
            {
                continue;
            }

            randomItems.Add(new Humanoid.RandomItem
            {
                m_prefab = itemPrefab,
                m_chance = chance
            });
        }

        return randomItems;
    }

    private static List<Humanoid.ItemSet> BuildRandomSets(GameObject creaturePrefab, IEnumerable<string> lines)
    {
        List<Humanoid.ItemSet> randomSets = new();
        foreach (string line in lines)
        {
            if (!CreatureYaml.TryParseRandomSetTuple(line, out string setName, out string[] itemNames, out string error))
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{creaturePrefab.name}' humanoid.randomSets entry skipped: {error}");
                continue;
            }

            GameObject[] itemPrefabs = ResolveItemPrefabs(creaturePrefab, "randomSets", itemNames).ToArray();
            if (itemPrefabs.Length == 0)
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{creaturePrefab.name}' humanoid.randomSets entry '{setName}' has no resolved item prefabs.");
                continue;
            }

            randomSets.Add(new Humanoid.ItemSet
            {
                m_name = setName,
                m_items = itemPrefabs
            });
        }

        return randomSets;
    }

    private static List<GameObject> BuildDefaultItems(GameObject creaturePrefab, List<string> lines)
    {
        List<GameObject> attackItems = new();
        List<GameObject> loadoutItems = new();

        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            GameObject? itemPrefab = ResolveItemPrefab(creaturePrefab, "defaultItems", line);
            if (itemPrefab == null)
            {
                continue;
            }

            if (CreaturePrefabRegistry.IsAttackItem(itemPrefab))
            {
                attackItems.Add(itemPrefab);
            }
            else
            {
                loadoutItems.Add(itemPrefab);
            }
        }

        return AppendDistinctByName(attackItems, loadoutItems);
    }

    private static void ApplyVisual(GameObject prefab, float? scale, List<string>? textures)
    {
        bool hasTextureOverrides = textures is { Count: > 0 };
        AppearanceByCreature.TryGetValue(
            GetPrefabName(prefab.name),
            out CreatureAppearanceRuntimeState? appearance);

        if (scale.HasValue)
        {
            CreaturePrefabBaseline.Capture(prefab, CreaturePrefabBaselineGroup.VisualScale);
            prefab.transform.localScale = Vector3.one * scale.Value;
            RegisterEquipmentVisualScale(prefab);
        }

        if (scale.HasValue || hasTextureOverrides || appearance != null)
        {
            CreaturePrefabBaseline.Capture(prefab, CreaturePrefabBaselineGroup.RagdollReferences);
            ApplyRagdollVisuals(prefab, scale.HasValue, textures, appearance);
        }

        if (textures == null)
        {
            return;
        }

        foreach (string textureOverride in textures)
        {
            ApplyTextureOverride(prefab, textureOverride);
        }
    }

    private static RagdollTextureRuntimeState? ApplyTextureOverride(GameObject prefab, string definition)
    {
        if (!TryParseTextureOverride(definition, out string rendererName, out int materialIndex, out string textureName, out string error))
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' texture override '{definition}' is invalid: {error}");
            return null;
        }

        if (ShouldSkipRendererTextureWork())
        {
            return null;
        }

        Texture? texture = CreatureTextureRegistry.GetTexture(textureName);
        if (texture == null)
        {
            if (!CreatureTextureSync.ManifestContainsFileTexture(
                    ApplyingRemoteTextureManifest,
                    textureName))
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' texture '{textureName}' was not found.");
            }

            return null;
        }

        List<Renderer> renderers = FindRenderers(prefab, rendererName).ToList();
        if (renderers.Count == 0)
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' has no renderer matching '{rendererName}'.");
            return null;
        }

        bool applied = false;
        foreach (Renderer renderer in renderers)
        {
            Material[] materials = renderer.sharedMaterials;
            if (materialIndex < 0 || materialIndex >= materials.Length || materials[materialIndex] == null)
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' renderer '{renderer.name}' has no material index {materialIndex}.");
                continue;
            }

            (int RendererId, int MaterialIndex) key = (renderer.GetInstanceID(), materialIndex);
            if (TextureMaterialOverrides.TryGetValue(key, out TextureMaterialOverride existingOverride))
            {
                if (existingOverride.Renderer == renderer && existingOverride.Generated != null)
                {
                    existingOverride.Active = true;
                    existingOverride.Generated.SetTexture(MainTextureProperty, texture);
                    if (materials[materialIndex] != existingOverride.Generated)
                    {
                        materials[materialIndex] = existingOverride.Generated;
                        renderer.sharedMaterials = materials;
                    }

                    applied = true;
                    continue;
                }

                // Unity can recycle instance IDs after a renderer is destroyed. Retire the stale slot before
                // replacing it so its generated material cannot leak or be restored onto the wrong renderer.
                RestoreTextureOverrideSlot(existingOverride);
                if (existingOverride.Generated != null)
                {
                    Object.Destroy(existingOverride.Generated);
                }

                TextureMaterialOverrides.Remove(key);
            }

            Material sourceMaterial = materials[materialIndex];
            if (!sourceMaterial.HasProperty(MainTextureProperty))
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' renderer '{renderer.name}' material '{sourceMaterial.name}' has no {MainTextureProperty} texture property.");
                continue;
            }

            Material material = new(sourceMaterial);
            material.name = $"{sourceMaterial.name}_CreatureManager";
            material.SetTexture(MainTextureProperty, texture);
            materials[materialIndex] = material;
            renderer.sharedMaterials = materials;
            TextureMaterialOverrides[key] = new TextureMaterialOverride
            {
                Renderer = renderer,
                MaterialIndex = materialIndex,
                Original = sourceMaterial,
                Generated = material,
                Active = true
            };
            applied = true;
        }

        return applied
            ? new RagdollTextureRuntimeState(rendererName, materialIndex, texture)
            : null;
    }

    private static bool ShouldSkipRendererTextureWork()
    {
        // Dedicated servers run in batch mode, while other headless launches expose a null graphics
        // device. Keep definition validation and managed ragdoll setup, but avoid decoding textures or
        // touching shader materials when there is no rendered output.
        return Application.isBatchMode ||
               SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
    }

    private static void BeginTextureOverrideApply()
    {
        CreatureTextureRegistry.BeginResourceLookupPass();
        foreach (TextureMaterialOverride textureOverride in TextureMaterialOverrides.Values)
        {
            textureOverride.Active = false;
        }
    }

    private static void CompleteTextureOverrideApply()
    {
        foreach (TextureMaterialOverride textureOverride in TextureMaterialOverrides.Values)
        {
            if (textureOverride.Active)
            {
                continue;
            }

            RestoreTextureOverrideSlot(textureOverride);
        }
    }

    private static void DisposeTextureOverrides()
    {
        foreach (TextureMaterialOverride textureOverride in TextureMaterialOverrides.Values)
        {
            RestoreTextureOverrideSlot(textureOverride);

            if (textureOverride.Generated != null)
            {
                Object.Destroy(textureOverride.Generated);
            }
        }

        TextureMaterialOverrides.Clear();
    }

    private static void RestoreTextureOverrideSlot(TextureMaterialOverride textureOverride)
    {
        Renderer renderer = textureOverride.Renderer;
        if (renderer == null)
        {
            return;
        }

        Material[] materials = renderer.sharedMaterials;
        int index = textureOverride.MaterialIndex;
        if (index >= 0 && index < materials.Length && materials[index] == textureOverride.Generated)
        {
            materials[index] = textureOverride.Original;
            renderer.sharedMaterials = materials;
        }
    }

    private static void ApplyRagdollVisuals(
        GameObject prefab,
        bool scaleSpecified,
        List<string>? textures,
        CreatureAppearanceRuntimeState? appearance)
    {
        Character character = prefab.GetComponent<Character>();
        EffectList.EffectData[]? deathEffects = character?.m_deathEffects?.m_effectPrefabs;
        if (deathEffects == null || deathEffects.Length == 0)
        {
            return;
        }

        Vector3 creatureScale = prefab.transform.localScale;
        bool hasTextureOverrides = textures is { Count: > 0 };
        foreach (EffectList.EffectData effect in deathEffects)
        {
            if (effect?.m_prefab == null || effect.m_prefab.GetComponent<Ragdoll>() == null)
            {
                continue;
            }

            GameObject inheritedRagdoll = effect.m_prefab;
            GameObject originalRagdoll = GetOriginalRagdollPrefab(inheritedRagdoll);
            bool inheritedManagedVisual = inheritedRagdoll != originalRagdoll;
            bool needsDedicatedRagdoll = hasTextureOverrides ||
                                          appearance != null ||
                                          inheritedManagedVisual ||
                                          scaleSpecified &&
                                          (!IsUnitScale(creatureScale) || EffectMayModifyRagdollScale(effect));
            if (!needsDedicatedRagdoll)
            {
                effect.m_prefab = originalRagdoll;
                continue;
            }

            string key = $"{prefab.name}|{originalRagdoll.name}";
            if (!ManagedRagdollPrefabs.TryGetValue(key, out GameObject? managedRagdoll) || managedRagdoll == null)
            {
                string cloneName = $"{originalRagdoll.name}_{prefab.name}{RagdollCloneSuffix}";
                managedRagdoll = CreaturePrefabRegistry.ClonePrefab(inheritedRagdoll, cloneName);
                if (managedRagdoll == null)
                {
                    CreatureManagerPlugin.Log.LogWarning(
                        $"Creature '{prefab.name}' failed to clone ragdoll '{inheritedRagdoll.name}' for its configured visuals; the shared source ragdoll was left unchanged.");
                    continue;
                }

                ManagedRagdollPrefabs[key] = managedRagdoll;
                RagdollCloneSources[managedRagdoll.name] = originalRagdoll;
            }

            RagdollScaleRuntimeState? ragdollScale = null;
            if (scaleSpecified)
            {
                CreaturePrefabBaseline.Capture(managedRagdoll, CreaturePrefabBaselineGroup.VisualScale);
                Vector3 originalScale = GetOriginalRagdollScale(originalRagdoll);
                Vector3 finalScale = Vector3.Scale(originalScale, creatureScale);
                managedRagdoll.transform.localScale = finalScale;
                ragdollScale = new RagdollScaleRuntimeState(finalScale, creatureScale);
            }
            else if (TryGetInheritedRagdollScale(inheritedRagdoll, out RagdollScaleRuntimeState inheritedScale))
            {
                CreaturePrefabBaseline.Capture(managedRagdoll, CreaturePrefabBaselineGroup.VisualScale);
                managedRagdoll.transform.localScale = inheritedScale.FinalScale;
                ragdollScale = inheritedScale;
            }

            string managedRagdollName = GetPrefabName(managedRagdoll.name);
            if (ragdollScale != null)
            {
                RagdollScalesByPrefab[managedRagdollName] = ragdollScale;
                InheritedRagdollScales[managedRagdollName] = ragdollScale;
                // AttachItem/AttachArmor preserve world scale while parenting, which cancels the scaled
                // creature root. Apply only the creature multiplier here, not the ragdoll's authored scale.
                RegisterEquipmentVisualScale(managedRagdollName, ragdollScale.EquipmentScale);
            }
            else
            {
                InheritedRagdollScales.Remove(managedRagdollName);
            }

            List<RagdollTextureRuntimeState> ragdollTextures = new();
            if (TryGetInheritedRagdollTextures(inheritedRagdoll, out IReadOnlyList<RagdollTextureRuntimeState> inheritedTextures))
            {
                ragdollTextures.AddRange(inheritedTextures);
            }

            if (hasTextureOverrides)
            {
                foreach (string textureOverride in textures!)
                {
                    RagdollTextureRuntimeState? appliedTexture = ApplyTextureOverride(managedRagdoll, textureOverride);
                    if (appliedTexture != null)
                    {
                        AddOrReplaceRagdollTexture(ragdollTextures, appliedTexture);
                    }
                }
            }

            if (ragdollTextures.Count > 0)
            {
                RagdollTextureRuntimeState[] runtimeTextures = ragdollTextures.ToArray();
                RagdollTexturesByPrefab[managedRagdollName] = runtimeTextures;
                InheritedRagdollTextures[managedRagdollName] = runtimeTextures;
            }
            else
            {
                InheritedRagdollTextures.Remove(managedRagdollName);
            }

            if (appearance != null)
            {
                ApplyAppearanceToRagdollPrefab(prefab, managedRagdoll, appearance);
            }

            effect.m_prefab = managedRagdoll;
        }
    }

    private static bool TryGetInheritedRagdollScale(
        GameObject ragdollPrefab,
        out RagdollScaleRuntimeState scale)
    {
        string prefabName = GetPrefabName(ragdollPrefab.name);
        return RagdollScalesByPrefab.TryGetValue(prefabName, out scale) ||
               InheritedRagdollScales.TryGetValue(prefabName, out scale);
    }

    private static bool TryGetInheritedRagdollTextures(
        GameObject ragdollPrefab,
        out IReadOnlyList<RagdollTextureRuntimeState> textures)
    {
        string prefabName = GetPrefabName(ragdollPrefab.name);
        if (RagdollTexturesByPrefab.TryGetValue(prefabName, out RagdollTextureRuntimeState[] activeTextures) ||
            InheritedRagdollTextures.TryGetValue(prefabName, out activeTextures))
        {
            textures = activeTextures;
            return true;
        }

        textures = Array.Empty<RagdollTextureRuntimeState>();
        return false;
    }

    private static void AddOrReplaceRagdollTexture(
        List<RagdollTextureRuntimeState> textures,
        RagdollTextureRuntimeState texture)
    {
        int existingIndex = textures.FindIndex(existing =>
            existing.MaterialIndex == texture.MaterialIndex &&
            string.Equals(existing.RendererName, texture.RendererName, StringComparison.OrdinalIgnoreCase));
        if (existingIndex >= 0)
        {
            textures[existingIndex] = texture;
            return;
        }

        textures.Add(texture);
    }

    private static bool EffectMayModifyRagdollScale(EffectList.EffectData effect)
    {
        return effect.m_scale || effect.m_inheritParentScale || effect.m_multiplyParentVisualScale;
    }

    private static GameObject GetOriginalRagdollPrefab(GameObject ragdollPrefab)
    {
        GameObject current = ragdollPrefab;
        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
        while (current != null)
        {
            if (!visited.Add(current.name))
            {
                CreatureManagerPlugin.Log.LogWarning(
                    $"Detected a CreatureManager ragdoll provenance cycle while resolving '{ragdollPrefab.name}'.");
                break;
            }

            if (!RagdollCloneSources.TryGetValue(current.name, out GameObject original) ||
                original == null ||
                original == current)
            {
                break;
            }

            current = original;
        }

        return current != null ? current : ragdollPrefab;
    }

    private static Vector3 GetOriginalRagdollScale(GameObject ragdollPrefab)
    {
        if (OriginalRagdollScales.TryGetValue(ragdollPrefab.name, out Vector3 scale))
        {
            return scale;
        }

        scale = ragdollPrefab.transform.localScale;
        OriginalRagdollScales[ragdollPrefab.name] = scale;
        return scale;
    }

    private static bool TryParseTextureOverride(string line, out string rendererName, out int materialIndex, out string textureName, out string error)
    {
        rendererName = "";
        materialIndex = 0;
        textureName = "";
        error = "";

        if (string.IsNullOrWhiteSpace(line))
        {
            error = "entry is empty.";
            return false;
        }

        string[] tokens = line.Split(':');
        if (tokens.Length != 3)
        {
            error = "expected 'rendererName:materialIndex:textureName'.";
            return false;
        }

        rendererName = tokens[0].Trim();
        string materialIndexToken = tokens[1].Trim();
        textureName = tokens[2].Trim();

        if (rendererName.Length == 0)
        {
            error = "rendererName is empty.";
            return false;
        }

        if (!int.TryParse(materialIndexToken, NumberStyles.Integer, CultureInfo.InvariantCulture, out materialIndex))
        {
            error = $"materialIndex '{materialIndexToken}' is not an integer.";
            return false;
        }

        if (textureName.Length == 0)
        {
            error = "textureName is empty.";
            return false;
        }

        return true;
    }

    private static IEnumerable<Renderer> FindRenderers(GameObject prefab, string? rendererName)
    {
        Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
        if (string.IsNullOrWhiteSpace(rendererName))
        {
            return renderers;
        }

        return renderers.Where(renderer =>
            string.Equals(renderer.name, rendererName, StringComparison.OrdinalIgnoreCase) ||
            GetTransformPath(renderer.transform).EndsWith(rendererName!, StringComparison.OrdinalIgnoreCase));
    }

    internal static void ApplyConfiguredRagdollScale(Ragdoll ragdoll)
    {
        if (ragdoll == null ||
            !RagdollScalesByPrefab.TryGetValue(
                GetPrefabName(ragdoll.gameObject.name),
                out RagdollScaleRuntimeState scale))
        {
            return;
        }

        ZNetView? nview = ragdoll.GetComponent<ZNetView>();
        if (nview != null && nview.IsValid() && nview.IsOwner())
        {
            // EffectData is allowed to run unchanged. This exact assignment happens afterwards, and
            // SetLocalScale also updates the standard scale ZDO when this ragdoll opts into scale sync.
            nview.SetLocalScale(scale.FinalScale);
            return;
        }

        ragdoll.transform.localScale = scale.FinalScale;
    }

    internal static void ApplyConfiguredRagdollTextures(VisEquipment visEquipment)
    {
        if (visEquipment == null ||
            ShouldSkipRendererTextureWork() ||
            !RagdollTexturesByPrefab.TryGetValue(
                GetPrefabName(visEquipment.gameObject.name),
                out RagdollTextureRuntimeState[] textures))
        {
            return;
        }

        int visualId = visEquipment.GetInstanceID();
        if (!AppliedRagdollTextureVisuals.Add(visualId))
        {
            return;
        }

        foreach (RagdollTextureRuntimeState texture in textures)
        {
            foreach (Renderer renderer in FindRenderers(visEquipment.gameObject, texture.RendererName))
            {
                Material[] materials = renderer.sharedMaterials;
                int materialIndex = texture.MaterialIndex;
                if (materialIndex < 0 ||
                    materialIndex >= materials.Length ||
                    materials[materialIndex] == null ||
                    !materials[materialIndex].HasProperty(MainTextureProperty))
                {
                    continue;
                }

                // A per-material property block survives VisEquipment.UpdateBaseModel and does not create
                // per-corpse Material instances. Preserve any properties already supplied by Valheim/mods.
                RagdollTexturePropertyBlock.Clear();
                renderer.GetPropertyBlock(RagdollTexturePropertyBlock, materialIndex);
                RagdollTexturePropertyBlock.SetTexture(MainTextureProperty, texture.Texture);
                renderer.SetPropertyBlock(RagdollTexturePropertyBlock, materialIndex);
            }
        }
    }

    internal static void ForgetRagdollTextureVisual(VisEquipment visEquipment)
    {
        if (visEquipment != null)
        {
            AppliedRagdollTextureVisuals.Remove(visEquipment.GetInstanceID());
        }
    }

    internal static void ScaleAttachedEquipmentVisual(VisEquipment visEquipment, GameObject? item)
    {
        if (item == null || !TryGetEquipmentVisualScale(visEquipment, out Vector3 scale))
        {
            return;
        }

        item.transform.localScale = Vector3.Scale(item.transform.localScale, scale);
    }

    internal static void ScaleAttachedEquipmentVisuals(VisEquipment visEquipment, IEnumerable<GameObject>? items)
    {
        if (items == null)
        {
            return;
        }

        foreach (GameObject item in items)
        {
            ScaleAttachedEquipmentVisual(visEquipment, item);
        }
    }

    private static void RegisterEquipmentVisualScale(GameObject prefab)
    {
        RegisterEquipmentVisualScale(GetPrefabName(prefab.name), prefab.transform.localScale);
    }

    private static void RegisterEquipmentVisualScale(string prefabName, Vector3 scale)
    {
        if (IsUnitScale(scale))
        {
            EquipmentVisualScales.Remove(prefabName);
            return;
        }

        EquipmentVisualScales[prefabName] = scale;
    }

    private static bool TryGetEquipmentVisualScale(VisEquipment visEquipment, out Vector3 scale)
    {
        string prefabName = GetPrefabName(visEquipment.gameObject.name);
        if (EquipmentVisualScales.TryGetValue(prefabName, out scale))
        {
            return true;
        }

        scale = Vector3.one;
        return false;
    }

    private static bool IsUnitScale(Vector3 scale)
    {
        return Mathf.Approximately(scale.x, 1f) &&
               Mathf.Approximately(scale.y, 1f) &&
               Mathf.Approximately(scale.z, 1f);
    }

    private static string GetPrefabName(string objectName)
    {
        int cloneIndex = objectName.IndexOf("(Clone)", StringComparison.Ordinal);
        if (cloneIndex >= 0)
        {
            return objectName.Substring(0, cloneIndex);
        }

        return objectName;
    }

    private static void ApplyVisEquipment(
        GameObject prefab,
        AppearanceDefinition? appearance,
        string? clonedFrom)
    {
        Vector3? hairColor = null;
        if (appearance?.HairColor != null)
        {
            if (CreatureYaml.TryParseAppearanceColor(appearance.HairColor, out Vector3 parsedHairColor))
            {
                hairColor = parsedHairColor;
            }
            else
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' appearance.hairColor '{appearance.HairColor}' is invalid and was skipped.");
            }
        }

        Vector3? skinColor = null;
        if (appearance?.SkinColor != null)
        {
            if (CreatureYaml.TryParseAppearanceColor(appearance.SkinColor, out Vector3 parsedSkinColor))
            {
                skinColor = parsedSkinColor;
            }
            else
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' appearance.skinColor '{appearance.SkinColor}' is invalid and was skipped.");
            }
        }

        CreatureAppearanceRuntimeState? inheritedAppearance = null;
        string targetName = GetPrefabName(prefab.name);
        AppearanceByCreature.TryGetValue(targetName, out inheritedAppearance);
        string sourceName = (clonedFrom ?? "").Trim();
        bool isManagedClone = CreaturePrefabRegistry.IsCreatureManagerClone(prefab);
        if (inheritedAppearance == null && isManagedClone)
        {
            InheritedAppearanceByClone.TryGetValue(targetName, out inheritedAppearance);
        }

        if (inheritedAppearance == null && sourceName.Length > 0)
        {
            AppearanceByCreature.TryGetValue(GetPrefabName(sourceName), out inheritedAppearance);
            if (inheritedAppearance != null && isManagedClone)
            {
                // CreatureManager clones retain the source prefab's visual snapshot. Keep the matching
                // appearance provenance until teardown so definition reordering cannot lose it on reload.
                InheritedAppearanceByClone[targetName] = inheritedAppearance;
            }
        }

        CreatureAppearanceRuntimeState runtimeAppearance = new(
            appearance?.Hair ?? inheritedAppearance?.Hair,
            appearance?.Beard ?? inheritedAppearance?.Beard,
            appearance?.HairColor != null ? hairColor : inheritedAppearance?.HairColor,
            appearance?.SkinColor != null ? skinColor : inheritedAppearance?.SkinColor,
            appearance?.ModelIndex ?? inheritedAppearance?.ModelIndex);
        if (runtimeAppearance.HasSpecifiedFields)
        {
            AppearanceByCreature[targetName] = runtimeAppearance;
        }

        if (appearance == null || !appearance.HasSpecifiedFields)
        {
            return;
        }

        CreaturePrefabBaseline.Capture(prefab, CreaturePrefabBaselineGroup.Appearance);

        Humanoid humanoid = prefab.GetComponent<Humanoid>();
        VisEquipment visEquipment = prefab.GetComponent<VisEquipment>();
        if (visEquipment == null)
        {
            CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' has no VisEquipment component.");
        }
        else
        {
            if (appearance.ModelIndex is int modelIndex)
            {
                if (visEquipment.m_models != null && visEquipment.m_models.Length > 0)
                {
                    if (modelIndex < 0 || modelIndex >= visEquipment.m_models.Length)
                    {
                        CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' appearance.modelIndex {modelIndex} is outside 0..{visEquipment.m_models.Length - 1}.");
                    }
                    else
                    {
                        visEquipment.m_modelIndex = modelIndex;
                    }
                }
                else if (modelIndex != 0)
                {
                    CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' appearance.modelIndex ignored because the prefab has no VisEquipment models.");
                }
            }

            if (skinColor.HasValue)
            {
                visEquipment.m_skinColor = skinColor.Value;
            }

            if (hairColor.HasValue)
            {
                visEquipment.m_hairColor = hairColor.Value;
            }

            if (appearance.Hair != null) CreatureAppearanceRuntime.HairItemHash(visEquipment) = CreatureAppearanceRuntime.GetAccessoryHash(appearance.Hair);
            if (appearance.Beard != null) CreatureAppearanceRuntime.BeardItemHash(visEquipment) = CreatureAppearanceRuntime.GetAccessoryHash(appearance.Beard);
        }

        if (humanoid == null)
        {
            if (appearance.Hair != null || appearance.Beard != null)
            {
                CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' has no Humanoid component for hair/beard appearance.");
            }

            return;
        }

        if (appearance.Hair != null)
        {
            WarnIfAppearancePrefabMissing(prefab, "hair", appearance.Hair);
            humanoid.m_hairItem = appearance.Hair;
        }

        if (appearance.Beard != null)
        {
            WarnIfAppearancePrefabMissing(prefab, "beard", appearance.Beard);
            humanoid.m_beardItem = appearance.Beard;
        }
    }

    private static void ApplyAppearanceToRagdollPrefab(
        GameObject creaturePrefab,
        GameObject ragdollPrefab,
        CreatureAppearanceRuntimeState appearance)
    {
        AppearanceByRagdollPrefab[GetPrefabName(ragdollPrefab.name)] = appearance;

        VisEquipment? visEquipment = ragdollPrefab.GetComponent<VisEquipment>();
        if (visEquipment == null)
        {
            CreatureManagerPlugin.Log.LogWarning(
                $"Creature '{creaturePrefab.name}' has configured appearance fields, but ragdoll '{ragdollPrefab.name}' has no VisEquipment component.");
            return;
        }

        CreaturePrefabBaseline.Capture(ragdollPrefab, CreaturePrefabBaselineGroup.Appearance);
        if (appearance.ModelIndex is int modelIndex)
        {
            if (visEquipment.m_models != null && visEquipment.m_models.Length > 0)
            {
                if (modelIndex >= 0 && modelIndex < visEquipment.m_models.Length)
                {
                    visEquipment.m_modelIndex = modelIndex;
                }
                else
                {
                    CreatureManagerPlugin.Log.LogWarning(
                        $"Creature '{creaturePrefab.name}' appearance.modelIndex {modelIndex} is outside ragdoll '{ragdollPrefab.name}' model range 0..{visEquipment.m_models.Length - 1}.");
                }
            }
            else if (modelIndex == 0)
            {
                visEquipment.m_modelIndex = 0;
            }
            else
            {
                CreatureManagerPlugin.Log.LogWarning(
                    $"Creature '{creaturePrefab.name}' appearance.modelIndex {modelIndex} cannot be applied because ragdoll '{ragdollPrefab.name}' has no VisEquipment models.");
            }
        }

        if (appearance.SkinColor.HasValue)
        {
            visEquipment.m_skinColor = appearance.SkinColor.Value;
        }

        if (appearance.HairColor.HasValue)
        {
            visEquipment.m_hairColor = appearance.HairColor.Value;
        }

        if (appearance.Hair != null)
        {
            CreatureAppearanceRuntime.HairItemHash(visEquipment) = CreatureAppearanceRuntime.GetAccessoryHash(appearance.Hair);
        }

        if (appearance.Beard != null)
        {
            CreatureAppearanceRuntime.BeardItemHash(visEquipment) = CreatureAppearanceRuntime.GetAccessoryHash(appearance.Beard);
        }
    }

    private static void WarnIfAppearancePrefabMissing(GameObject prefab, string label, string prefabName)
    {
        if (string.IsNullOrWhiteSpace(prefabName) || CreaturePrefabRegistry.GetPrefab(prefabName) != null)
        {
            return;
        }

        CreatureManagerPlugin.Log.LogWarning($"Creature '{prefab.name}' appearance {label} prefab '{prefabName}' was not found.");
    }

    private static List<GameObject> AppendDistinctByName(IEnumerable<GameObject> firstItems, IEnumerable<GameObject> secondItems)
    {
        List<GameObject> combined = new();
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (GameObject item in firstItems.Concat(secondItems))
        {
            if (item == null || !names.Add(item.name))
            {
                continue;
            }

            combined.Add(item);
        }

        return combined;
    }

    private static void SetupWatcher()
    {
        Watcher?.Dispose();
        Watcher = null;
        WatcherResetPending = false;
        try
        {
            Watcher = new FileSystemWatcher(ConfigDirectoryPath)
            {
                IncludeSubdirectories = true,
                Filter = "*.*",
                SynchronizingObject = ThreadingHelper.SynchronizingObject
            };
            Watcher.Changed += OnOverrideFileChanged;
            Watcher.Created += OnOverrideFileChanged;
            Watcher.Renamed += OnOverrideFileChanged;
            Watcher.Deleted += OnOverrideFileChanged;
            Watcher.Error += OnOverrideWatcherError;
            Watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex)
        {
            Watcher?.Dispose();
            Watcher = null;
            CreatureManagerPlugin.Log.LogError($"Failed to watch CreatureManager configuration files: {ex.Message}");
        }
    }

    private static void OnOverrideFileChanged(object sender, FileSystemEventArgs e)
    {
        bool textureChanged = IsTextureFile(e.FullPath) ||
                              e is RenamedEventArgs renamed && IsTextureFile(renamed.OldFullPath);
        if (textureChanged)
        {
            CreatureTextureRegistry.MarkFileTextureDirty(e.FullPath);
            if (e is RenamedEventArgs renamedTexture)
            {
                CreatureTextureRegistry.MarkFileTextureDirty(renamedTexture.OldFullPath);
            }

            if (ConfigSync?.IsSourceOfTruth != false)
            {
                RequestConfigurationReload();
            }

            return;
        }

        bool overrideChanged = IsOverrideFile(e.FullPath) ||
                               e is RenamedEventArgs renamedOverride && IsOverrideFile(renamedOverride.OldFullPath);
        if (!overrideChanged || ConfigSync?.IsSourceOfTruth == false)
        {
            return;
        }

        RequestConfigurationReload();
    }

    private static void OnOverrideWatcherError(object sender, ErrorEventArgs args)
    {
        CreatureManagerPlugin.Log.LogWarning(
            $"CreatureManager configuration watcher lost file events and will be rebuilt: {args.GetException().Message}");
        WatcherResetPending = true;
        CreatureTextureRegistry.MarkAllFileTexturesDirty();
        if (ConfigSync?.IsSourceOfTruth == false)
        {
            TextureRefreshPending = true;
            PendingTextureRefreshTime = DateTime.UtcNow.AddTicks(ReloadDebounceTicks);
        }
        else
        {
            RequestConfigurationReload();
        }
    }

    private static bool IsTextureFile(string path)
    {
        if (!Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        return directory != null && directory.Equals(Path.GetFullPath(TextureDirectoryPath), StringComparison.OrdinalIgnoreCase);
    }

    private delegate bool TryReadYaml<T>(string yaml, string source, out List<T> definitions);

    private static bool TryLoadOverrideFiles<T>(string prefix, TryReadYaml<T> reader, out List<T> definitions)
    {
        definitions = new List<T>();
        try
        {
            foreach (string file in EnumerateOverrideFiles(ConfigDirectoryPath, prefix))
            {
                string yaml = File.ReadAllText(file);
                if (!reader(yaml, file, out List<T> fileDefinitions))
                {
                    definitions.Clear();
                    return false;
                }

                definitions.AddRange(fileDefinitions);
            }

            return true;
        }
        catch (Exception ex)
        {
            definitions.Clear();
            CreatureManagerPlugin.Log.LogError($"Failed to load {prefix} YAML files: {ex.Message}");
            return false;
        }
    }

    private static bool TryLoadLevelDefinitions(out List<LevelDefinition> definitions)
    {
        var groups = new Dictionary<string, List<string>?>(StringComparer.OrdinalIgnoreCase);
        bool ReadLevels(string yaml, string source, out List<LevelDefinition> rules) =>
            CreatureYaml.TryReadRuleFile(yaml, source, out rules, groups, modifierFile: false);
        if (!TryLoadOverrideFiles("levels", ReadLevels, out List<LevelDefinition> overrideDefinitions) ||
            !TryReadModifierYaml(out string modifierYaml) ||
            !CreatureYaml.TryReadRuleFile(modifierYaml, ModifierConfigurationPath, out var modifierRules, groups, modifierFile: true))
        {
            definitions = new List<LevelDefinition>();
            return false;
        }

        foreach (var rule in overrideDefinitions)
        {
            if (rule.Companion == CompanionRole.None || rule.Prefabs != null ||
                string.Equals(rule.Target, "Global", StringComparison.OrdinalIgnoreCase)) continue;
            if (CreatureKarmaManager.TryResolveBiomeName(rule.Target!, out _))
            {
                CreatureManagerPlugin.Log.LogError($"Companion stats in '{rule.Target}' require a Global, group or prefab target. Biome targets are unsupported.");
                definitions = new List<LevelDefinition>();
                return false;
            }
        }
        definitions = LoadLevelPresetDefinitions();
        definitions.AddRange(overrideDefinitions);
        definitions.AddRange(modifierRules);
        return true;
    }

    private static List<LevelDefinition> LoadLevelPresetDefinitions()
    {
        return BuildLevelPresetDefinitions(GetLevelPresetWeights(CreatureManagerPlugin.BiomeLevelPreset?.Value ?? CreatureManagerPlugin.LevelBiomePreset.Easy));
    }

    private static List<LevelDefinition> BuildLevelPresetDefinitions(IEnumerable<KeyValuePair<string, float[]>> presets)
    {
        return presets
            .Select(entry => new LevelDefinition
            {
                Target = entry.Key,
                Level = entry.Value.ToList(),
                IsPreset = true
            })
            .ToList();
    }

    private static IReadOnlyList<KeyValuePair<string, float[]>> GetLevelPresetWeights(CreatureManagerPlugin.LevelBiomePreset preset)
    {
        return preset switch
        {
            CreatureManagerPlugin.LevelBiomePreset.None => Array.Empty<KeyValuePair<string, float[]>>(),
            CreatureManagerPlugin.LevelBiomePreset.Easy => new[]
            {
                LevelPreset("Meadows", 100f),
                LevelPreset("BlackForest", 85f, 15f),
                LevelPreset("Swamp", 70f, 25f, 5f),
                LevelPreset("Mountain", 55f, 30f, 12f, 3f),
                LevelPreset("Plains", 45f, 30f, 18f, 6f, 1f),
                LevelPreset("Mistlands", 35f, 30f, 22f, 10f, 3f),
                LevelPreset("AshLands", 25f, 30f, 25f, 14f, 5f, 1f),
                LevelPreset("Ocean", 70f, 25f, 5f),
                LevelPreset("DeepNorth", 25f, 30f, 25f, 14f, 5f, 1f)
            },
            CreatureManagerPlugin.LevelBiomePreset.Normal => new[]
            {
                LevelPreset("Meadows", 95f, 5f),
                LevelPreset("BlackForest", 75f, 20f, 5f),
                LevelPreset("Swamp", 55f, 30f, 12f, 3f),
                LevelPreset("Mountain", 45f, 30f, 18f, 6f, 1f),
                LevelPreset("Plains", 35f, 30f, 22f, 10f, 3f),
                LevelPreset("Mistlands", 25f, 30f, 25f, 14f, 5f, 1f),
                LevelPreset("AshLands", 15f, 25f, 25f, 20f, 10f, 5f),
                LevelPreset("Ocean", 55f, 30f, 12f, 3f),
                LevelPreset("DeepNorth", 15f, 25f, 25f, 20f, 10f, 5f)
            },
            CreatureManagerPlugin.LevelBiomePreset.Hard => new[]
            {
                LevelPreset("Meadows", 90f, 10f),
                LevelPreset("BlackForest", 68f, 25f, 7f),
                LevelPreset("Swamp", 48f, 34f, 14f, 4f),
                LevelPreset("Mountain", 38f, 32f, 20f, 8f, 2f),
                LevelPreset("Plains", 30f, 30f, 23f, 12f, 4f, 1f),
                LevelPreset("Mistlands", 22f, 28f, 26f, 16f, 6f, 2f),
                LevelPreset("AshLands", 12f, 22f, 25f, 21f, 13f, 7f),
                LevelPreset("Ocean", 48f, 34f, 14f, 4f),
                LevelPreset("DeepNorth", 12f, 22f, 25f, 21f, 13f, 7f)
            },
            CreatureManagerPlugin.LevelBiomePreset.VeryHard => new[]
            {
                LevelPreset("Meadows", 85f, 15f),
                LevelPreset("BlackForest", 60f, 30f, 10f),
                LevelPreset("Swamp", 40f, 35f, 18f, 7f),
                LevelPreset("Mountain", 30f, 35f, 22f, 10f, 3f),
                LevelPreset("Plains", 25f, 30f, 25f, 14f, 5f, 1f),
                LevelPreset("Mistlands", 18f, 27f, 27f, 18f, 8f, 2f),
                LevelPreset("AshLands", 10f, 20f, 25f, 22f, 15f, 8f),
                LevelPreset("Ocean", 40f, 35f, 18f, 7f),
                LevelPreset("DeepNorth", 10f, 20f, 25f, 22f, 15f, 8f)
            },
            _ => GetLevelPresetWeights(CreatureManagerPlugin.LevelBiomePreset.Easy)
        };
    }

    private static KeyValuePair<string, float[]> LevelPreset(string biome, params float[] weights)
    {
        return new KeyValuePair<string, float[]>(biome, weights);
    }

    private static IEnumerable<string> EnumerateOverrideFiles(string directory, string prefix)
    {
        var matches = new List<string>();
        foreach (string file in Directory.EnumerateFiles(directory, "*.yml").Concat(Directory.EnumerateFiles(directory, "*.yaml")))
        {
            if (IsConfigurationFile(file, prefix)) matches.Add(file);
        }
        matches.Sort(StringComparer.OrdinalIgnoreCase);
        return matches;
    }

    private static bool IsOverrideFile(string path)
    {
        return IsConfigurationFile(path, "creatures") ||
               IsConfigurationFile(path, "ai") ||
               IsConfigurationFile(path, "attacks") ||
               IsConfigurationFile(path, "projectile") ||
               IsConfigurationFile(path, "levels") ||
               IsConfigurationFile(path, "modifier") ||
               IsConfigurationFile(path, "karma") ||
               IsConfigurationFile(path, "factions");
    }

    private static bool IsConfigurationFile(string path, string prefix)
    {
        string stem = Path.GetFileNameWithoutExtension(path);
        if (prefix.Equals("modifier", StringComparison.OrdinalIgnoreCase) ||
            prefix.Equals("factions", StringComparison.OrdinalIgnoreCase) ||
            prefix.Equals("karma", StringComparison.OrdinalIgnoreCase))
        {
            return stem.Equals(prefix, StringComparison.OrdinalIgnoreCase) &&
                   Path.GetExtension(path).Equals(".yml", StringComparison.OrdinalIgnoreCase);
        }

        return stem.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
               stem.StartsWith(prefix + "_", StringComparison.OrdinalIgnoreCase);
    }

    private static void EnsureDirectoriesAndDefaultFiles()
    {
        Directory.CreateDirectory(ConfigDirectoryPath);
        Directory.CreateDirectory(CacheDirectoryPath);
        Directory.CreateDirectory(TextureDirectoryPath);

        if (!File.Exists(FactionConfigurationPath))
        {
            File.WriteAllText(FactionConfigurationPath, CreatureFactionManager.BuildDefaultOverrideYaml());
        }

        if (!File.Exists(LevelConfigurationPath))
        {
            File.WriteAllText(LevelConfigurationPath, BuildDefaultLevelOverrideYaml());
        }

        if (!File.Exists(KarmaConfigurationPath))
        {
            File.WriteAllText(KarmaConfigurationPath, CreatureKarmaManager.BuildDefaultYaml());
        }

        if (!File.Exists(AttackConfigurationPath))
        {
            File.WriteAllText(AttackConfigurationPath, BuildDefaultAttackOverrideYaml());
        }

        if (!File.Exists(ProjectileConfigurationPath))
        {
            File.WriteAllText(ProjectileConfigurationPath, BuildDefaultProjectileOverrideYaml());
        }

        if (!File.Exists(AiConfigurationPath))
        {
            File.WriteAllText(AiConfigurationPath, BuildDefaultAiOverrideYaml());
        }

        if (!File.Exists(CreatureConfigurationPath))
        {
            File.WriteAllText(CreatureConfigurationPath, BuildDefaultOverrideYaml());
        }

        WriteEmbeddedDefaultIfMissing(
            CreatureSampleConfigurationPath,
            "CreatureManager.defaults.creatures.sample.yml");
        WriteEmbeddedDefaultIfMissing(
            AttackSampleConfigurationPath,
            "CreatureManager.defaults.attacks.sample.yml");
    }

    internal static void PrepareLocalWorldModifiers()
    {
        // At the menu ServerSync may already be the source of truth, even on a joining client.
        // SetServer supplies the chosen world role before peers receive its configuration.
        if (ConfigSync != null && TryInstallModifierDefaults(out bool installed) && installed && ConfigSync.IsSourceOfTruth)
            LoadDefinitionsFromDisk(assignSyncedValue: true);
    }

    private static bool TryInstallModifierDefaults(out bool installed)
    {
        installed = false;
        try
        {
            installed = CreatureModifierDefaults.Install(ModifierConfigurationPath, BuildValidatedModifierDefaults, out string? backup);
            if (backup != null)
                CreatureManagerPlugin.Log.LogWarning($"Installed modifier defaults v2. Previous modifier.yml saved to {backup}. Copy any custom rules and disabled effects you want to keep into {ModifierConfigurationPath}.");
            return true;
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogError($"Could not finish installing modifier defaults v2 at {ModifierConfigurationPath}. Check the file permissions and {CreatureModifierDefaults.VersionFile}, then restart the local world. {ex.Message}");
            return false;
        }
    }

    private static string BuildValidatedModifierDefaults()
    {
        string yaml = BuildDefaultModifierYaml();
        if (!CreatureYaml.TryReadRuleFile(yaml, "built-in modifier defaults v2", out _, null, modifierFile: true))
            throw new InvalidDataException("The built-in modifier defaults failed rule validation.");
        return yaml;
    }

    private static bool TryReadModifierYaml(out string yaml)
    {
        if (!File.Exists(ModifierConfigurationPath))
        {
            // Before a world is selected, prepare the snapshot in memory. A remote client may
            // use this profile for its own local world later.
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZNet.instance.GetWorld() == null)
            {
                yaml = BuildDefaultModifierYaml();
                return true;
            }
            // Preserve live regeneration when the host explicitly deletes its active file.
            if (!TryInstallModifierDefaults(out _))
            {
                yaml = "";
                return false;
            }
        }
        return TryReadTextFile(ModifierConfigurationPath, "Modifier", out yaml);
    }

    private static void WriteEmbeddedDefaultIfMissing(string path, string resourceName)
    {
        if (File.Exists(path))
        {
            return;
        }

        using Stream? resource = typeof(CreatureDomainManager).Assembly.GetManifestResourceStream(resourceName);
        if (resource == null)
        {
            CreatureManagerPlugin.Log.LogError($"Embedded default resource '{resourceName}' was not found.");
            return;
        }

        try
        {
            using FileStream output = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            resource.CopyTo(output);
        }
        catch (IOException) when (File.Exists(path))
        {
            // Another initialization path created the same default first; never overwrite it.
        }
    }

    private static void AppendIndented(StringBuilder builder, int indent, string text)
    {
        builder.Append(' ', indent * 2);
        builder.AppendLine(text);
    }

    private static string BuildDefaultLevelOverrideYaml()
    {
        StringBuilder builder = new();
        AppendTemplateComment(builder, "Config relationship: [2 - Levels] in sighsorry.CreatureManager.cfg (defaults: Full + Easy).");
        AppendTemplateComment(builder, "Configure modifiers and modifierDistanceScaling only in modifier.yml. Legacy entries here are ignored.");
        AppendTemplateComment(builder, "Enable Level System:");
        AppendTemplateComment(builder, "  Off = no CM automatic level assignment, level stat/distance/scale rules, or modifiers.");
        AppendTemplateComment(builder, "  ExceptLevel = keep game/other-mod levels; ignore ALL YAML level weights, biome presets, and Karma/Enforcer level bonuses.");
        AppendTemplateComment(builder, "                Stat, distance, scale, and modifier rules still apply using the actual level.");
        AppendTemplateComment(builder, "  Full = also enable CM level assignment from matching weights and Karma/Enforcer level bonuses.");
        AppendTemplateComment(builder, "Biome Level Preset (Full only): Easy / Normal / Hard / VeryHard supply built-in biome level weights.");
        AppendTemplateComment(builder, "  None removes ONLY built-in weights; YAML level rules, stat/scale/modifier rules, and level bonuses remain active.");
        AppendTemplateComment(builder, "Global.level is commented out by default. In Full it is the last fallback for non-boss creatures and Enforcers.");
        AppendTemplateComment(builder, "  Easy/Normal/Hard/VeryHard supply biome weights before Global.level, which only fills unmatched cases (such as unsupported biomes).");
        AppendTemplateComment(builder, "  Full + None supplies no built-in weights. Uncomment Global.level to supply fallback weights; more specific YAML level rules still win.");
        AppendTemplateComment(builder, "  With no matching weights AND no Karma/Enforcer bonus, the assigned level is kept. Weights are base rolls, not final level caps.");
        AppendTemplateComment(builder, "Bosses Follow Biome Level Preset (On, Full only): bosses fall back to biome YAML level weights, then the built-in preset.");
        AppendTemplateComment(builder, "  Biome YAML works even with preset None. Off skips both biome fallbacks; explicit Boss/group/prefab rules still work.");
        AppendTemplateComment(builder, "  Only level weights are shared: boss stats/modifiers never inherit top-level biome YAML or Global. Existing biome YAML can now affect new bosses.");
        AppendTemplateComment(builder, "Karma tracking, Enforcer summons, and loot have separate settings. Setting changes do not reroll completed creatures.");
        AppendTemplateBlankLine(builder);
        AppendTemplateComment(builder, "Targets: Global, Boss, biome, group, or prefab; omitted fields inherit independently.");
        AppendTemplateComment(builder, "Priority: non-boss/Enforcer prefab > group > biome > Global; regular boss prefab > group > Boss > biome level fallback (if enabled).");
        AppendTemplateComment(builder, "Nested biome blocks override their parent target in that biome.");
        AppendTemplateComment(builder, "Place tamed and bloodMagicSummon directly under Global, a group, or a prefab. Omit both for ordinary stat rules.");
        AppendTemplateComment(builder, "Each block accepts health, damage, speed and their PerLevel fields. Both use the creature's assigned level and apply across biomes.");
        AppendTemplateComment(builder, "speed/speedPerLevel: movement, acceleration, and turning only; multiply with Swift, not attack speed or distanceScaling.");
        AppendTemplateComment(builder, "Speed is saved per creature; completed creatures keep their saved value (1 if absent) until a supported level change.");
        AppendTemplateBlankLine(builder);

        builder.AppendLine("Global:");
        AppendTemplateLine(builder, 1, "level: [80, 20]                       # Optional fallback weights: zero-star, one-star, ...");
        AppendTemplateLine(builder, 1, "scalePerLevel: 0.1                    # Optional CM star growth; 0 = none. Omit for prefab sizes in Full/ExceptLevel; CM growth is skipped in dungeons.");
        AppendIndented(builder, 1, "damage: 1                            # Level-1 damage multiplier.");
        AppendIndented(builder, 1, "damagePerLevel: 0.25                 # Vanilla: 0.5. Replaces vanilla growth: damage * (1 + (level - 1) * value).");
        AppendIndented(builder, 1, "health: 1                            # Level-1 max-health multiplier.");
        AppendIndented(builder, 1, "healthPerLevel: 1                    # Health = base * health * (1 + (level - 1) * value).");
        AppendTemplateLine(builder, 1, "speed: 1                             # Optional movement multiplier; must be > 0. Values below 1 slow movement.");
        AppendTemplateLine(builder, 1, "speedPerLevel: 0                     # Optional star growth >= 0: speed * (1 + (level - 1) * value). No matching rule = 1 / 0.");
        AppendTemplateLine(builder, 1, "distanceScaling: [0.03, 0.08, 1000, 5] # damageStep, healthStep, stepMeters, maxSteps (0 = unlimited).");
        builder.AppendLine();
        AppendTemplateLine(builder, 1, "tamed:                 # All tamed creatures except Blood Magic summons.");
        AppendTemplateLine(builder, 2, "health: 1.5");
        AppendTemplateBlankLine(builder);
        AppendTemplateLine(builder, 1, "bloodMagicSummon:      # All Blood Magic summons, including those marked as tamed.");
        AppendTemplateLine(builder, 2, "health: 1.5");
        builder.AppendLine();

        builder.AppendLine("Boss:                                  # Regular bosses only; Enforcers use non-boss rules.");
        AppendIndented(builder, 1, "# level: [100]                       # Boss fallback: level 1; omit to allow enabled biome YAML/preset weights ([] is invalid).");
        AppendIndented(builder, 1, "scalePerLevel: 0.1");
        AppendIndented(builder, 1, "damage: 1");
        AppendIndented(builder, 1, "damagePerLevel: 0.1");
        AppendIndented(builder, 1, "health: 1");
        AppendIndented(builder, 1, "healthPerLevel: 0.5");
        AppendTemplateLine(builder, 1, "speed: 1");
        AppendTemplateLine(builder, 1, "speedPerLevel: 0");
        builder.AppendLine();

        AppendTemplateComment(builder, "Optional examples; uncomment only what you need.");
        AppendTemplateLine(builder, 0, "groups:");
        AppendTemplateLine(builder, 1, "ForestBrutes:");
        AppendTemplateLine(builder, 2, "- Troll");
        AppendTemplateLine(builder, 2, "- Greydwarf_Elite");
        AppendTemplateBlankLine(builder);
        AppendTemplateLine(builder, 0, "Meadows:");
        AppendTemplateLine(builder, 1, "level: [100]");
        AppendTemplateBlankLine(builder);
        AppendTemplateLine(builder, 0, "ForestBrutes:");
        AppendTemplateLine(builder, 1, "health: 1.1");
        AppendTemplateBlankLine(builder);
        AppendTemplateLine(builder, 0, "Troll:");
        AppendTemplateLine(builder, 1, "BlackForest:");
        AppendTemplateLine(builder, 2, "damage: 1.2");
        AppendTemplateBlankLine(builder);
        AppendTemplateComment(builder, "For a single prefab, set only the companion fields you want to override. Other fields inherit.");
        AppendTemplateLine(builder, 0, "Wolf:");
        AppendTemplateLine(builder, 1, "tamed:");
        AppendTemplateLine(builder, 2, "health: 1.5");
        AppendTemplateBlankLine(builder);
        AppendTemplateLine(builder, 0, "Skeleton_Friendly:");
        AppendTemplateLine(builder, 1, "bloodMagicSummon:");
        AppendTemplateLine(builder, 2, "damage: 1.2");
        AppendTemplateBlankLine(builder);
        AppendLevelPresetTemplateComments(builder);
        return builder.ToString();
    }

    private static void AppendLevelPresetTemplateComments(StringBuilder builder)
    {
        AppendTemplateComment(builder, "Built-in distributions for Biome Level Preset (reference only; level weights apply in Full mode).");
        AppendTemplateComment(builder, "Copy or uncomment only the biome blocks you want to override. Edit existing biome blocks instead of adding duplicate keys.");
        AppendTemplateComment(builder, "Other biomes keep the selected preset's defaults; explicit YAML rules retain their normal priority.");
        AppendTemplateComment(builder, "Weights are ordered from level 1 (zero stars), level 2 (one star), and so on, before Karma/Enforcer bonuses; they are not final star caps.");
        AppendTemplateComment(builder, "None preset: no built-in distribution. Explicit YAML level rules (including Global.level) and Karma/Enforcer bonuses still apply in Full.");
        AppendTemplateComment(builder, "Copied biome level weights also affect regular bosses when Bosses Follow Biome Level Preset is On; Boss/group/prefab level rules take priority.");
        foreach (CreatureManagerPlugin.LevelBiomePreset preset in new[]
                 {
                     CreatureManagerPlugin.LevelBiomePreset.Easy,
                     CreatureManagerPlugin.LevelBiomePreset.Normal,
                     CreatureManagerPlugin.LevelBiomePreset.Hard,
                     CreatureManagerPlugin.LevelBiomePreset.VeryHard
                 })
        {
            AppendTemplateBlankLine(builder);
            AppendTemplateComment(builder, $"{preset} preset:");
            foreach (KeyValuePair<string, float[]> entry in GetLevelPresetWeights(preset))
            {
                AppendTemplateLine(builder, 0, $"{entry.Key}:");
                AppendTemplateLine(builder, 1, $"level: [{string.Join(", ", entry.Value.Select(weight => weight.ToString(CultureInfo.InvariantCulture)))}]");
            }
        }
    }

    private static string BuildDefaultModifierYaml()
    {
        StringBuilder builder = new();
        builder.AppendLine("# CreatureManager modifier defaults v2");
        builder.AppendLine("# Set Enable Level System to Full or ExceptLevel to use these rules. Off disables modifiers.");
        builder.AppendLine("#");
        builder.AppendLine("# Rules and inheritance (lowest to highest priority)");
        builder.AppendLine("# Ordinary creatures and minions use Global -> biome -> creature group -> prefab.");
        builder.AppendLine("# Regular bosses use Boss -> creature group -> prefab. They skip Global and shared biome rules.");
        builder.AppendLine("# Enforcer leaders start with ordinary rules, then apply Enforcer -> biome.enforcer -> group.enforcer -> prefab.enforcer.");
        builder.AppendLine("# Nested biome rules override their parent in that biome. Put enforcer last, as in Troll.BlackForest.enforcer.modifiers.");
        builder.AppendLine("# Omit modifiers or use {} to inherit. Use [] to clear inherited effects or set one effect's chance to 0 to exclude it.");
        builder.AppendLine("#");
        builder.AppendLine("# Modifier selection");
        builder.AppendLine("# Set the maximum under 2 - Levels in the cfg (default Max4). Creatures can roll fewer effects.");
        builder.AppendLine("# Offense, Defense, Affliction and Special each roll from their own eligible effects. Missed groups get no retries.");
        builder.AppendLine("# When the group total is 100 or less, each chance is a percentage. The remainder gives no effect.");
        builder.AppendLine("# Above 100, chances act as relative weights. Ten eligible effects at 20 each give 20/200 = 10% each.");
        builder.AppendLine("# Max1-Max4 roll once per group. If too many groups succeed, the game keeps a random subset.");
        builder.AppendLine("# Max5-Max8 keep the first picks. Each successful group rolls once more among its remaining eligible effects.");
        builder.AppendLine("# If the extra picks exceed the remaining slots, the game chooses randomly among those extras.");
        builder.AppendLine("#");
        builder.AppendLine("# Tuple format");
        builder.AppendLine("# The first value (chance, 0-100) controls selection. Omit trailing values to inherit them.");
        builder.AppendLine("# Bonus and ratio fields marked 0-10 accept up to 1000%. A bonus of 2 adds 200% (3x total).");
        builder.AppendLine("# attackSpeed and swift accept bonuses of 0-2 (up to 3x speed). All procChance values stay within 0-1.");
        builder.AppendLine("# On-hit Afflictions end with procChance (0-1 per damaging hit) and duration in seconds. Success refreshes the timer.");
        builder.AppendLine();
        builder.AppendLine("Global:");
        AppendTemplateLine(builder, 1, "modifierDistanceScaling: [0.03, 1000, 8] # chanceStep, stepMeters, maxSteps (before Enforcer overrides)");
        AppendDefaultModifierTable(builder, "5", "0.01", bossOrEnforcer: false, soulboundCooldown: 10, necromancerMaxRaises: 5, voidcaller: "25, 1, 3, 8");
        builder.AppendLine();
        builder.AppendLine("Boss:");
        AppendDefaultModifierTable(builder, "10", "0.002", bossOrEnforcer: true, soulboundCooldown: 20, necromancerMaxRaises: 10, voidcaller: "15, 1, 3, 8");
        builder.AppendLine();
        builder.AppendLine("Enforcer:");
        AppendDefaultModifierTable(builder, "10", "0.005", bossOrEnforcer: true, soulboundCooldown: 10, necromancerMaxRaises: 7, voidcaller: "20, 1, 3, 8");
        builder.AppendLine();
        builder.AppendLine("TentaRoot:");
        AppendIndented(builder, 1, "modifiers: []");
        builder.AppendLine();
        builder.AppendLine("Greydwarf_Elite:");
        AppendIndented(builder, 1, "BlackForest:");
        AppendIndented(builder, 2, "enforcer:");
        AppendIndented(builder, 3, "modifiers:");
        AppendIndented(builder, 4, "staggering: 30, 0.6");
        AppendIndented(builder, 4, "deathward: 30, 0.2, 10, 3");
        AppendIndented(builder, 4, "toxicAura: 30, 0.1");
        AppendIndented(builder, 4, "juggernaut: 30, 150, 5");
        builder.AppendLine();
        builder.AppendLine("Bjorn:");
        AppendIndented(builder, 1, "BlackForest:");
        AppendIndented(builder, 2, "enforcer:");
        AppendIndented(builder, 3, "modifiers:");
        AppendIndented(builder, 4, "lightning: 10, 0.1");
        AppendIndented(builder, 4, "deathward: 20, 0.2, 10, 3");
        AppendIndented(builder, 4, "disruptive: 10, 0.5, 1, 0.5, 5");
        AppendIndented(builder, 4, "blink: 10, 6, 16");
        return builder.ToString();
    }

    private static void AppendDefaultModifierTable(StringBuilder builder, string chance, string regenerationPerSecond, bool bossOrEnforcer,
        int soulboundCooldown, int necromancerMaxRaises, string voidcaller)
    {
        string blamerChance = bossOrEnforcer ? "0" : chance;
        string blamerKarmaPerSecond = bossOrEnforcer ? "1" : "0.5";
        string blamerMaxKarmaGain = bossOrEnforcer ? "60" : "45";
        void Entry(string tuple, string fields) => AppendIndented(builder, 2, $"{tuple,-36} # {fields}");

        AppendIndented(builder, 1, "modifiers:");
        AppendIndented(builder, 2, "# Offense");
        Entry($"enraged: {chance}, 0.15", "chance, damageBonus (0-10, blunt, slash and pierce after conversion)");
        Entry($"overwhelming: {chance}, 0.4", "chance, maxDamageBonus (0-10, scales with missing health)");
        AppendIndented(builder, 2, "# Fire, Frost and Lightning share converted damage. Bonuses count poison and spirit at half value.");
        Entry($"fire: {chance}, 0.2", "chance, addedFireDamage (0-10, 0.2 = 20% bonus before resistance)");
        Entry($"frost: {chance}, 0.1", "chance, addedFrostDamage (0-10)");
        Entry($"lightning: {chance}, 0.1", "chance, addedLightningDamage (0-10)");
        Entry($"spirit: {chance}, 0.05", "chance, addedSpiritDamage (0-10, over time)");
        Entry($"armorPiercing: {chance}, 0.3", "chance, fraction of player body armor ignored");
        Entry($"staggering: {chance}, 0.6", "chance, staggerBonus (0-10)");
        Entry($"undodgeable: {chance}, 0.25", "chance, damageReduction");
        Entry($"attackSpeed: {chance}, 0.3", "chance, attackSpeedBonus (0-2)");
        AppendIndented(builder, 2, "# Defense");
        Entry($"armored: {chance}, 0.3", "chance, damageReduction (blunt, slash, pierce, chop and pickaxe)");
        Entry($"defiant: {chance}, 0.6", "chance, maxDamageReduction at low health (0-0.9)");
        Entry($"deathward: {chance}, 0.2, 10, 3", "chance, restoredHealthRatio, cooldownSeconds, maxActivations");
        Entry($"regenerating: {chance}, {regenerationPerSecond}, 20", "chance, maxHealthRatioPerSecond, healthPerSecondCap (0 = unlimited)");
        Entry($"reflection: {chance}, 0.1, 0.5, 25", "chance, actualMeleeDamageReflected (0-10, 3 = 300%), procChance (0-1), damageCap per hit (0 = unlimited)");
        Entry($"vortex: {chance}, 0.5", "chance, projectileIgnoreChance (0-1)");
        Entry($"adaptive: {chance}, 0.5", "chance, rememberedElementReduction (fire, frost, lightning, poison or spirit)");
        Entry($"unflinching: {chance}", "chance");
        Entry($"chameleon: {chance}, 10", "chance, immunitySwitchSeconds");
        Entry($"soulbound: {chance}, 24, 3, {soulboundCooldown}", "chance, radiusMeters (>0 to 64), maxLinks (1-8), reconnectSeconds (1-3600)");
        AppendIndented(builder, 2, "# Affliction");
        Entry($"exposed: {chance}, 0.2, 0.5, {CreatureModifierManager.ExposedDefaultDuration}", "chance, damageTakenIncrease (0-10), procChance, duration");
        Entry($"weakened: {chance}, 0.2, 0.5, {CreatureModifierManager.WeakenedDefaultDuration}", "chance, outgoingDamageReduction, procChance, duration");
        Entry($"withered: {chance}, 0.5, 0.5, {CreatureModifierManager.WitheredDefaultDuration}", "chance, healingReduction, procChance, duration");
        Entry($"crippling: {chance}, 0.5, 0.5, 0.5, {CreatureModifierManager.CripplingDefaultDuration}", "chance, moveReduction, jumpReduction, procChance, duration");
        Entry($"disruptive: {chance}, 0.5, 1, 0.5, {CreatureModifierManager.DisruptiveDefaultDuration}", "chance, staminaCostIncrease (0-10), eitrCostIncrease (0-10), procChance, duration");
        Entry($"adrenalineDrain: {chance}, 0.5, 0.5, 0.5, {CreatureModifierManager.AdrenalineDrainDefaultDuration}", "chance, currentAdrenalineRemoved, adrenalineGainReduction, procChance, duration");
        Entry($"corrosive: {chance}, 0.5, 0.01, 0.5, {CreatureModifierManager.CorrosiveDefaultDuration}", "chance, durabilityLossBonus (0-10), corrosionPerSecond (0-1, lowest durability ratio), procChance, duration");
        AppendIndented(builder, 2, "# Automatic rolls can give either Disorienting or Blinding, never both.");
        Entry($"disorienting: {chance}, 0.5, {CreatureModifierManager.DisorientingDefaultDuration}", "chance, procChance, duration");
        Entry($"blinding: {chance}, 4, 0.5, {CreatureModifierManager.BlindingDefaultDuration}", "chance, visibilityMeters (1-64), procChance, duration");
        Entry($"toxicAura: {chance}, 0.1", "chance, fraction of player max HP as poison (applied every 1 s within body radius + 3 m)");
        AppendIndented(builder, 2, "# Special");
        Entry($"swift: {chance}, 0.4", "chance, movementSpeedBonus (0-2)");
        AppendIndented(builder, 2, "# Homing requires a suitable projectile attack and cannot roll alongside Undodgeable.");
        Entry($"homing: {chance}, 0.5", "chance, strongHomingChance (0-1, first volley only)");
        Entry($"vampiric: {chance}, 1.0", "chance, healingRatio (0-10, direct HP loss plus fire and poison after resistance)");
        Entry($"reaping: {chance}, 0.05, 20, 0.1, 2, 0.01, 0.2, 0.05, 0.5", "chance, healPerKill (0-10, fraction of base max HP), healMaxActivations, maxHealthPerKill, maxHealthCap, damagePerKill, damageCap, scalePerKill, scaleCap");
        Entry($"blink: {chance}, 6, 16", "chance, cooldownSeconds, maxRangeMeters (built-in effects)");
        Entry($"omen: {chance}, 0.5", "chance, forcedEnforcerChance");
        Entry($"juggernaut: {chance}, 150, 5", "chance, minimumPushForce, cooldownSeconds");
        Entry($"voidcaller: {chance}, {voidcaller}", "chance, cooldownSeconds (1-3600), castSeconds (0.5-30), radiusMeters (1-8), outdoorDropHeightMeters (>0 to 32)");
        Entry($"necromancer: {chance}, 3, {necromancerMaxRaises}", "chance, channelSeconds, maxRaises per caster lifetime");
        Entry($"blamer: {blamerChance}, {blamerKarmaPerSecond}, {blamerMaxKarmaGain}, 0.75", "chance, karmaPerSecond, maxKarmaGain (0 = unlimited), fleeHealthRatio");
    }

    private static string BuildDefaultOverrideYaml()
    {
        StringBuilder builder = new();
        AppendTemplateComment(builder, "CreatureManager creature configuration.");
        AppendTemplateComment(builder, "Copy entries from creatures.reference.yml, or run cm:full creature to generate creatures.full.yml for exhaustive field examples.");
        AppendTemplateComment(builder, "attackPrefabs is a lookup list for attacks.reference.yml. Change the humanoid loadout to assign attacks.");
        AppendTemplateComment(builder, "Loaded files: creatures.yml, creatures.yaml, creatures_*.yml, creatures_*.yaml.");
        AppendTemplateComment(builder, "Hot reload updates templates used by later creature instances; already loaded creature GameObjects are not rebuilt.");
        AppendTemplateComment(builder, "A persistent creature instantiated again after zone unload uses the current template. Changing clonedFrom for an existing clone requires a restart.");
        AppendTemplateComment(builder, "Omitted fields keep the current creature value. The schema below is commented out and safe to leave in the file.");
        AppendTemplateBlankLine(builder);
        AppendTemplateComment(builder, "Schema:");
        AppendTemplateLine(builder, 0, "- prefab: EikthyrClone                 # target creature prefab id; use an existing prefab or a new clone name.");
        AppendTemplateLine(builder, 1, "enabled: true                         # false skips this creature entry.");
        AppendTemplateLine(builder, 1, "clonedFrom: Eikthyr                   # optional source creature prefab used to create prefab.");
        AppendTemplateLine(builder, 1, "ai: eikthyr_like                      # optional AI preset from ai.yml, or an existing creature prefab name.");
        AppendTemplateLine(builder, 1, "character:");
        AppendTemplateLine(builder, 2, "name: $enemy_eikthyr                  # existing token, localization/<Language>.yml token, or literal display name.");
        AppendTemplateLine(builder, 2, "faction: Boss                         # Vanilla Character.Faction or a custom name from factions.yml.");
        AppendTemplateLine(builder, 2, "boss: true, false, event_eikthyr      # boss, dontHideBossHud, bossEvent.");
        AppendTemplateLine(builder, 2, "defeatSetGlobalKey: defeated_eikthyr  # global key set when defeated.");
        AppendTemplateLine(builder, 2, "health: 500, 3600                    # health, regenAllHPTime.");
        AppendTemplateLine(builder, 2, "damageModifiers:");
        AppendTemplateLine(builder, 3, "blunt: Normal                         # Normal, Resistant, VeryResistant, Weak, VeryWeak, Immune, Ignore, SlightlyResistant.");
        AppendTemplateLine(builder, 3, "slash: Normal");
        AppendTemplateLine(builder, 3, "pierce: Normal");
        AppendTemplateLine(builder, 3, "chop: Ignore");
        AppendTemplateLine(builder, 3, "pickaxe: Ignore");
        AppendTemplateLine(builder, 3, "fire: Weak");
        AppendTemplateLine(builder, 3, "frost: Normal");
        AppendTemplateLine(builder, 3, "lightning: Normal");
        AppendTemplateLine(builder, 3, "poison: Normal");
        AppendTemplateLine(builder, 3, "spirit: Normal");
        AppendTemplateLine(builder, 2, "speed: 2, 5, 10, 300, 20, 300, 1     # crouchSpeed, walkSpeed, speed, turnSpeed, runSpeed, runTurnSpeed, acceleration.");
        AppendTemplateLine(builder, 2, "jump: 10, 0, 0.7, 0.1, 10            # jumpForce, jumpForceForward, jumpForceTiredFactor, airControl, jumpStaminaUsage.");
        AppendTemplateLine(builder, 2, "swim: true, 2, 2, 100, 0.05          # canSwim, swimDepth, swimSpeed, swimTurnSpeed, swimAcceleration.");
        AppendTemplateLine(builder, 2, "flight: false, 5, 12, 12             # flying, flySlowSpeed, flyFastSpeed, flyTurnSpeed.");
        AppendTemplateLine(builder, 1, "humanoid:");
        AppendTemplateLine(builder, 2, "defaultItems:                        # attack prefabs first, then loadout/appearance item prefabs.");
        AppendTemplateLine(builder, 3, "- attack_eikthyr_stomp");
        AppendTemplateLine(builder, 3, "- attack_bow_alt1");
        AppendTemplateLine(builder, 3, "- NPC_SwordIron_Right");
        AppendTemplateLine(builder, 2, "randomWeapon: [NPC_SwordIron_Right]  # Humanoid random weapon prefab list.");
        AppendTemplateLine(builder, 2, "randomArmor: []                      # Humanoid random armor prefab list.");
        AppendTemplateLine(builder, 2, "randomHair: []                       # Visual-only attach/attach_skin hair; does not use the helmet slot or grant item armor/effects.");
        AppendTemplateLine(builder, 2, "randomShield: []                     # Humanoid random shield prefab list.");
        AppendTemplateLine(builder, 2, "randomItems:                         # prefab[, chance].");
        AppendTemplateLine(builder, 3, "- NPC_HelmetIron_Worn0, 0.5");
        AppendTemplateLine(builder, 2, "randomSets:                          # setName, itemPrefab...");
        AppendTemplateLine(builder, 3, "- warrior, NPC_SwordIron_Right, NPC_ShieldIron_Worn");
        AppendTemplateLine(builder, 1, "scale: 1.1                           # Uniform creature scale; equipment visuals and a target-specific death ragdoll follow it.");
        AppendTemplateLine(builder, 1, "textures:                            # rendererName:materialIndex:textureName; matching death-ragdoll renderers receive the same override.");
        AppendTemplateLine(builder, 2, "- 'Body:0:eikthyr_clone.png'");
        AppendTemplateLine(builder, 1, "appearance:                           # Optional mapping; omitted fields inherit the source prefab and specified fields follow its death ragdoll.");
        AppendTemplateLine(builder, 2, "hair: NPC_Black_Hair5                # Item prefab name; use '' to clear ordinary hair.");
        AppendTemplateLine(builder, 2, "beard: Beard1                        # Item prefab name; use '' to clear ordinary beard.");
        AppendTemplateLine(builder, 2, "hairColor: '#2A1B12'                # #RRGGBB; also tints humanoid.randomHair and its ragdoll.");
        AppendTemplateLine(builder, 2, "skinColor: '#AD7A55'                # #RRGGBB.");
        AppendTemplateLine(builder, 2, "modelIndex: 0                       # Zero-based VisEquipment model index.");
        AppendTemplateLine(builder, 1, "availableAttackAnimations: []        # reference-only attackAnimation names generated in full scaffold; ignored in config.");
        AppendTemplateBlankLine(builder);
        AppendTemplateComment(builder, "Examples:");
        AppendTemplateLine(builder, 0, "- prefab: EikthyrClone");
        AppendTemplateLine(builder, 1, "clonedFrom: Eikthyr                  # Creates a new creature prefab before applying the fields below.");
        AppendTemplateLine(builder, 1, "character:");
        AppendTemplateLine(builder, 2, "health: 1200, 3600");
        AppendTemplateLine(builder, 1, "scale: 1.2");
        AppendTemplateBlankLine(builder);
        AppendTemplateLine(builder, 0, "- prefab: Troll");
        AppendTemplateLine(builder, 1, "enabled: false                       # Keeps this configuration entry loaded in the file but prevents it from applying.");
        AppendTemplateBlankLine(builder);
        return builder.ToString();
    }

    private static string BuildDefaultAiOverrideYaml()
    {
        StringBuilder builder = new();
        AppendTemplateComment(builder, "CreatureManager AI configuration.");
        AppendTemplateComment(builder, "An enabled AI definition whose name matches a loaded MonsterAI or AnimalAI creature prefab is applied directly to that prefab.");
        AppendTemplateComment(builder, "The same-name original prefab needs no creatures.yml 'ai:' field to receive those AI overrides.");
        AppendTemplateComment(builder, "A creatures.yml clone with no 'ai:' and no same-name AI definition keeps its clonedFrom prefab's baseline AI from before CreatureManager overrides; set 'ai: sourcePrefabName' to inherit the configured source AI.");
        AppendTemplateComment(builder, "A unique name that matches no supported AI creature prefab remains a reusable preset; use copyFrom or clonedFrom to choose its baseline.");
        AppendTemplateComment(builder, "In creatures.yml, 'ai:' assigns a reusable preset or another creature prefab's AI; explicit assignments take priority over same-name direct application.");
        AppendTemplateComment(builder, "Copy entries from ai.reference.yml into ai.yml to override that creature's AI directly, or rename them to create reusable presets.");
        AppendTemplateComment(builder, "Loaded files: ai.yml, ai.yaml, ai_*.yml, ai_*.yaml.");
        AppendTemplateComment(builder, "Hot reload updates AI templates used by later creature instances; loaded BaseAI and MonsterAI components keep their current values.");
        AppendTemplateComment(builder, "Omitted fields keep the baseline AI value. If no baseline is found, they keep the current target AI value.");
        AppendTemplateComment(builder, "Effect lists are intentionally not managed here.");
        AppendTemplateComment(builder, "Use baseAI for shared BaseAI fields. AnimalAI creatures use baseAI only; monsterAI adds MonsterAI-only fields.");
        AppendTemplateBlankLine(builder);
        AppendTemplateComment(builder, "Schema:");
        AppendTemplateLine(builder, 0, "- ai: draugr_melee                    # AI definition name; a same-name creature prefab is the direct target.");
        AppendTemplateLine(builder, 1, "enabled: true                         # false skips both direct application and preset use.");
        AppendTemplateLine(builder, 1, "copyFrom: ''                          # optional parent AI preset or creature prefab applied before this entry.");
        AppendTemplateLine(builder, 1, "clonedFrom: Draugr                    # optional AI prefab baseline copied before overrides.");
        AppendTemplateLine(builder, 1, "baseAI:");
        AppendTemplateLine(builder, 2, "senses: [30, 90, 999, false]          # viewRange, viewAngle, hearRange, mistVision.");
        AppendTemplateLine(builder, 2, "idleSound: [5, 0.5]                   # idleSoundInterval, idleSoundChance.");
        AppendTemplateLine(builder, 2, "movement: [false, Humanoid, 5, true]  # patrol, pathAgentType, moveMinAngle, smoothMovement.");
        AppendTemplateLine(builder, 2, "serpent: [false, 20]                  # serpentMovement, serpentTurnRadius.");
        AppendTemplateLine(builder, 2, "randomMove: [0, 5, 10, 20]           # jumpInterval, randomCircleInterval, randomMoveInterval, randomMoveRange.");
        AppendTemplateLine(builder, 2, "flight: [false, 0, 0, 5, 5, 2, 1, 2, 5, 0] # randomFly, chanceToTakeoff, chanceToLand, groundDuration, airDuration, maxLandAltitude, takeoffTime, flyAltitudeMin, flyAltitudeMax, flyAbsMinAltitude.");
        AppendTemplateLine(builder, 2, "avoid: [false, false, false, false, false, false] # avoidFire, afraidOfFire, avoidWater, avoidLava, skipLavaTargets, avoidLavaFlee.");
        AppendTemplateLine(builder, 2, "flee: [0, 90, 2]                      # fleeRange, fleeAngle, fleeInterval.");
        AppendTemplateLine(builder, 2, "aggressive: [true, false]             # aggravatable, passiveAggressive.");
        AppendTemplateLine(builder, 2, "messages: ['', '', '']                # spawnMessage, deathMessage, alertedMessage.");
        AppendTemplateLine(builder, 1, "monsterAI:");
        AppendTemplateLine(builder, 2, "alertRange: 20");
        AppendTemplateLine(builder, 2, "hunt: [true, true, 3]                 # enableHuntPlayer, attackPlayerObjects, privateAreaTriggerThreshold.");
        AppendTemplateLine(builder, 2, "chase: [0, 999, 200, 2]              # interceptTimeMin, interceptTimeMax, maxChaseDistance, minAttackInterval.");
        AppendTemplateLine(builder, 2, "circle: [5, 2, 6]                    # circleTargetInterval, circleTargetDuration, circleTargetDistance.");
        AppendTemplateLine(builder, 2, "hurtFlee: [false, 30, 20, false, 0, 0, false] # fleeIfHurtWhenTargetCantBeReached, fleeUnreachableSinceAttacking, fleeUnreachableSinceHurt, fleeIfNotAlerted, fleeIfLowHealth, fleeTimeSinceHurt, fleeInLava.");
        AppendTemplateLine(builder, 2, "# With a target and the first flag enabled, flee if seconds since attacking > the second value and seconds since hurt < the third.");
        AppendTemplateLine(builder, 2, "# The pair 0, 0 or a negative timer keeps the vanilla 30, 20 seconds. A positive second value with a zero third value prevents this flee condition.");
        AppendTemplateLine(builder, 2, "charge: [false, false]                # circulateWhileCharging, circulateWhileChargingFlying.");
        AppendTemplateLine(builder, 2, "sleep: [false, 20, true, 50, 0, 0, 999] # sleeping, wakeupRange, noiseWakeup, maxNoiseWakeupRange, wakeUpDelayMin, wakeUpDelayMax, fallAsleepDistance.");
        AppendTemplateLine(builder, 2, "avoidLand: false");
        AppendTemplateBlankLine(builder);
        AppendTemplateComment(builder, "Examples:");
        AppendTemplateLine(builder, 0, "- ai: Draugr                          # same as an existing prefab, so this directly overrides Draugr.");
        AppendTemplateLine(builder, 1, "baseAI:");
        AppendTemplateLine(builder, 2, "senses: [40, 120, 999, false]");
        AppendTemplateLine(builder, 1, "monsterAI:");
        AppendTemplateLine(builder, 2, "chase: [0, 999, 400, 1]");
        AppendTemplateBlankLine(builder);
        AppendTemplateLine(builder, 0, "- ai: vincent_archer                  # unique reusable preset name, so copyFrom chooses the baseline.");
        AppendTemplateLine(builder, 1, "copyFrom: GoblinArcher");
        AppendTemplateLine(builder, 1, "monsterAI:");
        AppendTemplateLine(builder, 2, "circle: [8, 6, 8]");
        AppendTemplateBlankLine(builder);
        AppendTemplateLine(builder, 0, "- ai: Boar                            # directly overrides Boar; AnimalAI uses baseAI only.");
        AppendTemplateLine(builder, 1, "baseAI:");
        AppendTemplateLine(builder, 2, "senses: [20, 90, 999, false]");
        AppendTemplateBlankLine(builder);
        AppendTemplateLine(builder, 0, "- ai: disabled_example");
        AppendTemplateLine(builder, 1, "enabled: false");
        AppendTemplateBlankLine(builder);
        return builder.ToString();
    }

    private static string BuildDefaultAttackOverrideYaml()
    {
        StringBuilder builder = new();
        AppendTemplateComment(builder, "CreatureManager attack configuration.");
        AppendTemplateComment(builder, "Copy entries from attacks.reference.yml and use the schema below for optional fields.");
        AppendTemplateComment(builder, "usedByCreatures identifies attacks shared by two or more creature prefabs. This field is informational only.");
        AppendTemplateComment(builder, "Loaded files: attacks.yml, attacks.yaml, attacks_*.yml, attacks_*.yaml.");
        AppendTemplateComment(builder, "Hot reload updates attack item templates used by later creature instances; loaded creatures keep their equipped attack data.");
        AppendTemplateComment(builder, "Omitted fields keep the current attack prefab value. The schema below is commented out and safe to leave in the file.");
        AppendTemplateBlankLine(builder);
        AppendTemplateComment(builder, "Schema:");
        AppendTemplateLine(builder, 0, "- prefab: attack_bow_alt1             # target attack item prefab id; use an existing prefab or a new clone name.");
        AppendTemplateLine(builder, 1, "enabled: true                         # false skips this attack entry.");
        AppendTemplateLine(builder, 1, "clonedFrom: attack_bow                # optional source attack item prefab used to create prefab.");
        AppendTemplateLine(builder, 1, "damage: { pierce: 50, poison: 50, attackForce: 15, toolTier: 0 } # damage keys plus attackForce and toolTier.");
        AppendTemplateLine(builder, 1, "attack: [Projectile, bow_fire]        # Attack.AttackType, animation name.");
        AppendTemplateLine(builder, 1, "statusEffect: [Puke, 0.4]            # ObjectDB StatusEffect name, application chance from 0 to 1.");
        AppendTemplateLine(builder, 1, "projectile: [BlobTar_projectile, 30, 2, 1] # projectile prefab, velocity, accuracy, projectile count.");
        AppendTemplateLine(builder, 1, "ai: [30, 2, 20, 25]                 # aiAttackInterval, aiAttackRangeMin, aiAttackRange, aiAttackMaxAngle.");
        AppendTemplateBlankLine(builder);
        AppendTemplateComment(builder, "Examples:");
        AppendTemplateLine(builder, 0, "- prefab: attack_bow_alt1");
        AppendTemplateLine(builder, 1, "clonedFrom: attack_bow               # Creates a new attack prefab before applying the fields below.");
        AppendTemplateLine(builder, 1, "damage: { pierce: 50, poison: 50, attackForce: 15, toolTier: 0 }");
        AppendTemplateLine(builder, 1, "attack: [Projectile, bow_fire]");
        AppendTemplateLine(builder, 1, "statusEffect: [Puke, 0.4]");
        AppendTemplateBlankLine(builder);
        AppendTemplateLine(builder, 0, "- prefab: StaffLightning");
        AppendTemplateLine(builder, 1, "enabled: false                       # Keeps this configuration entry loaded in the file but prevents it from applying.");
        AppendTemplateBlankLine(builder);
        return builder.ToString();
    }

    private static string BuildDefaultProjectileOverrideYaml()
    {
        StringBuilder builder = new();
        AppendTemplateComment(builder, "CreatureManager projectile configuration.");
        AppendTemplateComment(builder, "Copy entries from projectile.reference.yml and use only the fields that should change.");
        AppendTemplateComment(builder, "Loaded files: projectile.yml, projectile.yaml, projectile_*.yml, projectile_*.yaml.");
        AppendTemplateComment(builder, "Already flying projectiles keep their values. Any projectile instantiated after a hot reload uses the current template, even when fired by an existing creature.");
        AppendTemplateComment(builder, "Omitted fields inherit the source prefab. Clones retain every unexposed component and field unchanged.");
        AppendTemplateComment(builder, "usedByAttacks is generated reference metadata. It is accepted in this file but never changes runtime behavior.");
        AppendTemplateComment(builder, "There is no type field; projectile and spawnAbility blocks already identify the supported component.");
        AppendTemplateComment(builder, "projectile.randomSpawnOnHit uses Prefab[:weight]. Omit it to inherit, or use [] to clear the inherited list.");
        AppendTemplateComment(builder, "projectile.randomSpawnOnHitCount is the number of independent selections per hit. Omit it to inherit; 0 disables random spawning.");
        AppendTemplateComment(builder, "spawnAbility.spawnPrefabs uses Prefab[:weight]. Weight defaults to 1, is limited to 1000, and expanded lists are limited to 4096 slots.");
        AppendTemplateBlankLine(builder);
        AppendTemplateComment(builder, "Schema:");
        AppendTemplateLine(builder, 0, "- prefab: CM_BombBlob_Tar_projectile # existing target prefab id or a new clone name.");
        AppendTemplateLine(builder, 1, "enabled: true");
        AppendTemplateLine(builder, 1, "clonedFrom: BombBlob_Tar_projectile # optional source used to clone the entire prefab.");
        AppendTemplateLine(builder, 1, "usedByAttacks: [BombBlob_Tar]       # informational only; ignored when applying this entry.");
        AppendTemplateLine(builder, 1, "projectile:");
        AppendTemplateLine(builder, 2, "spawnOnHit: BlobTar                 # replace with a prefab name, or use null to clear it explicitly.");
        AppendTemplateLine(builder, 2, "randomSpawnOnHit: [Skeleton:2, Blob] # whole-list replacement; repeated slots are random selection weights, and [] clears.");
        AppendTemplateLine(builder, 2, "randomSpawnOnHitCount: 1            # selections per hit; omit to inherit, or use 0 to disable this path.");
        AppendTemplateLine(builder, 1, "spawnAbility:");
        AppendTemplateLine(builder, 2, "spawnPrefabs: [Mistile]             # whole-list replacement using Prefab[:weight]; omitted weight is 1.");
        AppendTemplateBlankLine(builder);
        AppendTemplateComment(builder, "Examples:");
        AppendTemplateLine(builder, 0, "- prefab: CM_DvergerMistile_spawn");
        AppendTemplateLine(builder, 1, "clonedFrom: DvergerMistile_spawn");
        AppendTemplateLine(builder, 1, "spawnAbility:");
        AppendTemplateLine(builder, 2, "spawnPrefabs: [Mistile]");
        AppendTemplateBlankLine(builder);
        AppendTemplateLine(builder, 0, "- prefab: CM_bonemass_spawn");
        AppendTemplateLine(builder, 1, "clonedFrom: bonemass_spawn");
        AppendTemplateLine(builder, 1, "spawnAbility:");
        AppendTemplateLine(builder, 2, "spawnPrefabs: [Skeleton:10, Blob]   # 10:1 selection weight; each spawn is rolled independently.");
        AppendTemplateBlankLine(builder);
        AppendTemplateLine(builder, 0, "- prefab: CM_BombBlob_Tar_projectile");
        AppendTemplateLine(builder, 1, "clonedFrom: BombBlob_Tar_projectile");
        AppendTemplateLine(builder, 1, "projectile:");
        AppendTemplateLine(builder, 2, "spawnOnHit: null                    # explicit clear; omitting projectile keeps the inherited value.");
        AppendTemplateLine(builder, 2, "randomSpawnOnHit: [Fairy1_RtD, Fairy2_RtD]");
        AppendTemplateLine(builder, 2, "randomSpawnOnHitCount: 1");
        AppendTemplateBlankLine(builder);
        return builder.ToString();
    }

    private static void AppendTemplateComment(StringBuilder builder, string text)
    {
        builder.Append("# ");
        builder.AppendLine(text);
    }

    private static void AppendTemplateLine(StringBuilder builder, int indent, string text)
    {
        builder.Append("# ");
        builder.Append(' ', indent * 2);
        builder.AppendLine(text);
    }

    private static void AppendTemplateBlankLine(StringBuilder builder)
    {
        builder.AppendLine("#");
    }

    private static string GetTransformPath(Transform transform)
    {
        List<string> names = new();
        for (Transform? current = transform; current != null; current = current.parent)
        {
            names.Add(current.name);
        }

        names.Reverse();
        return string.Join("/", names);
    }
}
