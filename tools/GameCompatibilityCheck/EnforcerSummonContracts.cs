using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx.Configuration;
using Mono.Cecil;
using MonoMod.Utils;
using UnityEngine;

// Exercise synchronous dungeon/outdoor admission, Omen targeting and spawn/cost ordering. World queries, native instantiation and economy storage are fixture boundaries.
internal static class EnforcerSummonContracts
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static Type Karma = null!;
    private static readonly Dictionary<MethodInfo, MethodInfo> Copies = new();
    private static IList Players = null!;
    private static object State = null!;
    private static object GlobalSettings = null!, SelectedCandidate = null!, SelectedSettings = null!, BiomeDefinition = null!;
    private static readonly object Sync = new();
    private static readonly string[] EnforcerSpawnQuotes = { "fixture" };
    private static readonly ZNet Net = Uninitialized<ZNet>();
    private static readonly ZNetScene Scene = Uninitialized<ZNetScene>();
    private static readonly Dictionary<string, List<Vector3>> DungeonComponentPositionCache = new();
    private static readonly GameObject Prefab = Uninitialized<GameObject>();
    private static readonly Character Creature = Uninitialized<Character>();
    private static readonly ZRoutedRpc RoutedRpc = Uninitialized<ZRoutedRpc>();
    private static ConfigEntryBase OmenCooldown = null!;
    private static ConfigEntry<int> Cap = null!;
    private static bool Boss, Capacity, PrefabAvailable, SpawnSucceeds, Placement, IgnoreKarma;
    private static float Cooldown;
    private static int Active, Spawns, Costs, Messages;
    private static int PositionSelections;
    private static Vector3 LastSpawn;
    private static ZDOID Excluded;
    private static readonly List<string> Events = new();

    internal static void Run(Assembly plugin)
    {
        Karma = plugin.GetType("CreatureManager.CreatureKarmaManager", true)!;
        Players = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(Nested("ConnectedPlayerContext")))!;
        State = Activator.CreateInstance(Nested("SectorState"), true)!;
        GlobalSettings = Activator.CreateInstance(Nested("KarmaSettings"), true)!;
        Type entry = plugin.GetType("CreatureManager.CreatureManagerPlugin", true)!;
        var config = new ConfigFile(Path.Combine(Path.GetTempPath(), "CreatureManager-summon-" + Guid.NewGuid() + ".cfg"), false) { SaveOnConfigSet = false };
        var saved = new Dictionary<FieldInfo, object?>();
        foreach (string name in new[] { "KarmaMode", "MaximumEnforcersPerSector", "BlockEnforcerWhileBossActive", "BlockOmenEnforcerDuringCooldown" })
        {
            FieldInfo field = entry.GetField(name, Static)!;
            saved[field] = field.GetValue(null);
            Type valueType = field.FieldType.GetGenericArguments()[0];
            object initial = valueType == typeof(int) ? 1 : Enum.ToObject(valueType, 1);
            MethodInfo bind = typeof(ConfigFile).GetMethods().Single(m => m.Name == "Bind" && m.IsGenericMethodDefinition &&
                m.GetParameters().Length == 4 && m.GetParameters()[3].ParameterType == typeof(ConfigDescription));
            var setting = (ConfigEntryBase)bind.MakeGenericMethod(valueType).Invoke(config,
                new[] { "fixture", name, initial, new ConfigDescription("") })!;
            field.SetValue(null, setting);
            if (name == "BlockOmenEnforcerDuringCooldown") OmenCooldown = setting;
            if (name == "MaximumEnforcersPerSector") Cap = (ConfigEntry<int>)setting;
        }
        try
        {
            CheckSummons();
            CheckOmen();
            CheckQuotes();
        }
        finally
        {
            foreach (var item in saved) item.Key.SetValue(null, item.Value);
            Players.Clear();
        }
        System.Console.WriteLine("Enforcer summons: immediate dungeon/outdoor, active cap, failure costs, Omen identity/range/cooldown, server-only quotes passed (isolated).");
    }

    private static void Reset(bool dungeon)
    {
        Players.Clear(); Events.Clear(); AddPlayer(1, dungeon ? new Vector3(0, 5000, 0) : Vector3.zero);
        Boss = IgnoreKarma = false; Placement = Capacity = PrefabAvailable = SpawnSucceeds = true;
        Cooldown = 0; Active = Spawns = Costs = Messages = PositionSelections = 0;
        Excluded = ZDOID.None; LastSpawn = Vector3.zero; Cap.Value = 1; OmenCooldown.SetSerializedValue("Off");
        Set(State, "Karma", 100f);
        SelectedCandidate = Activator.CreateInstance(Nested("EnforcerCandidateDefinition"), true)!;
        Set(Get(SelectedCandidate, "Summon"), "Boss", "Seeker");
        SelectedSettings = Activator.CreateInstance(Nested("ResolvedEnforcerSettings"), true)!;
        Set(SelectedSettings, "Chance", 100f);
        BiomeDefinition = Activator.CreateInstance(Nested("EnforcerBiomeDefinition"), true)!;
        ((IList)Get(BiomeDefinition, dungeon ? "Dungeon" : "Outdoor")).Add(SelectedCandidate);
    }

    private static void AddPlayer(uint id, Vector3 pos) => Players.Add(Activator.CreateInstance(Nested("ConnectedPlayerContext"), Instance, null,
        new object[] { 1L, new ZDOID(1234L, id), pos }, null));

    private static bool Summon(out string reason)
    {
        object?[] args = { Players[0], 0f, null, false, false, false, null, null, ZDOID.None };
        bool result = (bool)Call("TrySummonForPlayer", args)!; reason = args[2]!.ToString()!; return result;
    }

    private static void CheckSummons()
    {
        foreach (bool dungeon in new[] { false, true })
        {
            Reset(dungeon);
            if (dungeon)
            {
                object minion = Activator.CreateInstance(Nested("EnforcerMinionDefinition"), true)!;
                Set(minion, "Prefab", "Seeker"); Set(minion, "Count", 1);
                ((IList)Get(Get(SelectedCandidate, "Summon"), "Minions")).Add(minion);
            }
            Require(Summon(out _) && PositionSelections == 1 && Active == 1 &&
                Events.SequenceEqual(dungeon ? new[] { "ensure", "spawn", "spawn", "cost", "message" }
                                            : new[] { "ensure", "spawn", "cost", "message" }), "complete once in the initiating call");
            Require(!Summon(out string cap) && cap == "ActiveEnforcerCap" && Costs == 1, "cap stops next same-region summon");
        }
        foreach (string expected in new[] { "ActiveBoss", "Cooldown", "NoSpawnPosition", "SectorStateCapacity", "SpawnFailed" })
        {
            Reset(true);
            if (expected == "ActiveBoss") Boss = true;
            if (expected == "Cooldown") Cooldown = 10f;
            if (expected == "NoSpawnPosition") Placement = false;
            if (expected == "SectorStateCapacity") Capacity = false;
            if (expected == "SpawnFailed") SpawnSucceeds = false;
            Require(!Summon(out string actual) && actual == expected && Spawns == 0 && Costs == 0 && Messages == 0, "no charge or quote: " + expected);
        }
    }

    private static void CheckOmen()
    {
        bool Near(Vector3 a, Vector3 b) => (bool)Call("InOmenRange", a, b)!;
        Require(Near(Vector3.zero, new Vector3(0, 64, 0)) && !Near(Vector3.zero, new Vector3(1, 64, 0)) &&
                !Near(new Vector3(0, 3000, 0), new Vector3(0, 3001, 0)) && !Near(Vector3.zero, new Vector3(float.NaN, 0, 0)),
                "inclusive 3D Omen range and realm");
        var dead = new ZDOID(1234L, 77); var credited = new ZDOID(1234L, 2);
        bool Omen() => (bool)Call("TryForceEnforcerSummonNear", credited, dead, Vector3.zero, null)!;
        Reset(false); Cooldown = 50;
        Require(!Omen() && Spawns == 0, "nearby bystander is not the credited player");
        AddPlayer(2, new Vector3(65, 0, 0));
        Require(!Omen() && Spawns == 0, "distant contributor not replaced");
        Players.RemoveAt(1); AddPlayer(2, new Vector3(64, 0, 0));
        OmenCooldown.SetSerializedValue("On");
        Require(!Omen() && Spawns == 0, "optional Omen cooldown respected");
        OmenCooldown.SetSerializedValue("Off");
        Require(Omen() && IgnoreKarma && Excluded == dead && Costs == 1 && LastSpawn.x == 72f, "only original contributor anchors the Omen summon");
    }

    private static void CheckQuotes()
    {
        Reset(false);
        var quote = new ZPackage(); quote.Write("$cm_message_enforcer_spawn_01"); quote.SetPos(0);
        Call("RPC_CenterQuote", 7L, quote); Require(Messages == 0 && quote.GetPos() == 0, "reject non-server quote");
        Call("RPC_CenterQuote", 42L, quote); Require(Messages == 1 && Events.Last() == "$cm_message_enforcer_spawn_01", "server quote preserved");
        quote.Write(5); quote.SetPos(0); Call("RPC_CenterQuote", 42L, quote);
        Call("RPC_CenterQuote", 42L, new ZPackage());
        Require(Messages == 1, "truncated or trailing payload ignored");
    }

    private static Type Nested(string name) => Karma.GetNestedType(name, BindingFlags.NonPublic)!;
    private static object Get(object value, string name) => value.GetType().GetField(name, Instance)!.GetValue(value)!;
    private static void Set(object value, string name, object field) => value.GetType().GetField(name, Instance)!.SetValue(value, field);
    private static object? Call(string name, params object?[] args) => Copy(Karma.GetMethods(Static).Single(m =>
        m.Name == name && m.GetParameters().Length == args.Length && m.GetParameters().Select((p, i) =>
            p.ParameterType.IsByRef || args[i] == null || p.ParameterType.IsInstanceOfType(args[i])).All(matches => matches))).Invoke(null, args);

    private static MethodInfo Copy(MethodInfo source)
    {
        if (Copies.TryGetValue(source, out MethodInfo result)) return result;
        using var copy = new DynamicMethodDefinition(source);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
        copy.OwnerType = typeof(EnforcerSummonContracts);
        foreach (var instruction in copy.Definition.Body.Instructions.ToArray())
        {
            if (instruction.Operand is FieldReference field && field.DeclaringType.FullName == Karma.FullName)
            {
                string fieldName = field.Name == "Settings" ? nameof(GlobalSettings) : field.Name;
                FieldInfo replacement = typeof(EnforcerSummonContracts).GetField(fieldName, Static) ??
                    throw new InvalidOperationException("Unexpected summon fixture field: " + field.Name);
                instruction.Operand = copy.Module.ImportReference(replacement);
                if (field.Name == "Settings")
                    copy.Definition.Body.GetILProcessor().InsertAfter(instruction, Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Castclass, field.FieldType));
                continue;
            }
            if (!(instruction.Operand is MethodReference method)) continue;
            string type = method.DeclaringType.FullName;
            string? boundary = type == Karma.FullName ? method.Name switch
            {
                "GetConnectedAlivePlayerContexts" => nameof(GetPlayers), "GetEnforcerBlockerState" => nameof(Blockers),
                "GetBestStateUnsafe" => nameof(GetState), "GetRemainingEnforcerCooldownUnsafe" => nameof(GetCooldown),
                "GetSectorKeys" => nameof(SectorKeys),
                "GetBiome" => nameof(Biome), "TryGetEnforcerBiomeDefinition" => nameof(GetBiomeDefinition),
                "TryGetDungeonLocationPrefabName" => nameof(DungeonName), "TrySelectEnforcerCandidate" => nameof(SelectCandidate),
                "TryFindSummonPosition" => nameof(SelectPosition),
                "TryEnsureSectorStatesUnsafe" => nameof(Ensure), "ApplyEnforcerCostUnsafe" => nameof(Cost),
                "TryGetCreaturePrefab" => nameof(GetPrefab), "TrySpawnCreature" => nameof(Spawn),
                "BroadcastRegionalCenterQuote" => nameof(SpawnMessage), "GetPrefabName" => nameof(PrefabName),
                "TryFindDungeonMinionPosition" => nameof(MinionPosition),
                "ShowLocalCenterQuote" => nameof(ReceiveMessage), _ => null
            } : method.DeclaringType.Name == "ResolvedEnforcerSettings" && method.Name == "FromGlobal" ? nameof(FromGlobal)
                : type == "UnityEngine.Random" && method.Name == "Range" ? nameof(RandomRange)
                : type == "ZNet" && method.Name == "get_instance" ? nameof(GetNet)
                : type == "ZNet" && method.Name == "IsServer" ? nameof(IsServer)
                : type == "ZNetScene" && method.Name == "get_instance" ? nameof(GetScene)
                : type == "UnityEngine.Time" && method.Name == "get_time" ? nameof(Now)
                : type == "UnityEngine.Object" ? method.Name switch
            {
                "op_Equality" => nameof(SameObject), "op_Inequality" => nameof(DifferentObject), _ => null
            } : type == "ZRoutedRpc" ? method.Name switch
            {
                "get_instance" => nameof(GetRoutedRpc), "GetServerPeerID" => nameof(ServerPeer), _ => null
            } : null;
            MethodInfo? target = boundary == null ? null : typeof(EnforcerSummonContracts).GetMethod(boundary, Static);
            if (target?.IsGenericMethodDefinition == true)
            {
                MethodInfo original = (MethodInfo)method.ResolveReflection();
                Type[] parameters = original.GetParameters().Select(p => p.ParameterType).ToArray();
                Type[] arguments = boundary switch
                {
                    nameof(GetPlayers) => original.ReturnType.GetGenericArguments(),
                    nameof(GetState) => new[] { original.ReturnType },
                    nameof(GetCooldown) or nameof(Cost) => new[] { parameters[2] },
                    nameof(GetBiomeDefinition) => new[] { parameters[1].GetElementType()! },
                    nameof(FromGlobal) => new[] { parameters[0], original.ReturnType },
                    nameof(SelectPosition) => new[] { parameters[2] },
                    nameof(SelectCandidate) => new[] { parameters[0].GetGenericArguments()[0], parameters[1] },
                    nameof(Spawn) => new[] { parameters[6], parameters[7].GetGenericArguments()[0] },
                    _ => throw new InvalidOperationException(boundary)
                };
                target = target.MakeGenericMethod(arguments);
            }
            if (target == null && (type == Karma.FullName || type == "ZoneSystem" && method.Name == "GetZone" ||
                type == "Character" && method.Name == "InInterior" || type == "Utils" && method.Name == "FloorToInt"))
                target = Copy((MethodInfo)method.ResolveReflection());
            if (target == null) continue;
            instruction.OpCode = Mono.Cecil.Cil.OpCodes.Call;
            instruction.Operand = copy.Module.ImportReference(target);
        }
        return Copies[source] = copy.Generate();
    }

    private static T Uninitialized<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    private static bool SameObject(UnityEngine.Object a, UnityEngine.Object b) => ReferenceEquals(a, b);
    private static bool DifferentObject(UnityEngine.Object a, UnityEngine.Object b) => !ReferenceEquals(a, b);
    private static List<T> GetPlayers<T>() => (List<T>)Players;
    private static T GetState<T>(Vector3 position, out string key) { key = "fixture"; return (T)State; }
    private static float GetCooldown<T>(Vector3 position, float now, T settings, HashSet<string>? region) => Cooldown;
    private static void Blockers(Vector3 position, out int active, out bool boss, Character? excluded, HashSet<string>? region, ZDOID excludedId)
    { active = Active; boss = Boss; Excluded = excludedId; }
    private static bool Ensure(IReadOnlyCollection<string> keys) { Events.Add("ensure"); return Capacity; }
    private static IEnumerable<string> SectorKeys(Vector3 position) => new[] { "fixture" };
    private static Heightmap.Biome Biome(Vector3 position) => Heightmap.Biome.Meadows;
    private static bool GetBiomeDefinition<T>(Heightmap.Biome biome, out T definition) { definition = (T)BiomeDefinition; return true; }
    private static bool DungeonName(Vector3 position, out string name) { name = ""; return false; }
    private static TSettings FromGlobal<TGlobal, TSettings>(TGlobal settings) => (TSettings)SelectedSettings;
    private static bool SelectCandidate<TCandidate, TSettings>(List<TCandidate> candidates, TSettings baseline, float karma,
        bool ignoreRequired, out TCandidate candidate, out TSettings settings)
    { IgnoreKarma = ignoreRequired; candidate = (TCandidate)SelectedCandidate; settings = (TSettings)SelectedSettings; return true; }
    private static bool SelectPosition<T>(GameObject prefab, Vector3 player, T settings, out Vector3 position)
    { PositionSelections++; position = player + new Vector3(8, 0, 8); return Placement; }
    private static float RandomRange(float min, float max) => min;
    private static float Cost<T>(Vector3 position, float now, T settings) { Costs++; Events.Add("cost"); return 70f; }
    private static bool GetPrefab(string name, out GameObject prefab) { prefab = Prefab; return PrefabAvailable; }
    private static bool Spawn<T, TLoot>(string name, GameObject prefab, Vector3 position, Vector3 target, bool enforcer,
        string suffix, T settings, IReadOnlyList<TLoot>? loot, out Character character)
    {
        character = Creature;
        if (!SpawnSucceeds) return false;
        Spawns++; if (enforcer) Active++; LastSpawn = position; Events.Add("spawn"); return true;
    }
    private static void SpawnMessage(IReadOnlyList<string> quotes, Vector3 position, HashSet<string>? region) { Messages++; Events.Add("message"); }
    private static string PrefabName(Character character) => "Seeker";
    private static bool MinionPosition(GameObject prefab, Character boss, Vector3 target, out Vector3 position) { position = LastSpawn; return true; }
    private static ZNet GetNet() => Net;
    private static bool IsServer(ZNet net) => true;
    private static ZNetScene GetScene() => Scene;
    private static float Now() => 1f;
    private static ZRoutedRpc GetRoutedRpc() => RoutedRpc;
    private static long ServerPeer(ZRoutedRpc rpc) => 42L;
    private static void ReceiveMessage(string message) { Messages++; Events.Add(message); }
    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Enforcer summon contract failed: " + label);
    }
}
