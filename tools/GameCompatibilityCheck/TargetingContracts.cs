using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using BepInEx.Configuration;
using HarmonyLib;
using Mono.Cecil;
using MonoMod.Utils;
using UnityEngine;

// Run the compiled selection/hold policy. Native sensing, navigation, clock and random
// boundaries are substituted; this does not simulate combat, animation or multiplayer.
internal static class TargetingContracts
{
    private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static Type Targeting = null!;
    private static readonly Dictionary<MethodInfo, MethodInfo> Copies = new();
    private static readonly MonsterAI Ai = New<MonsterAI>();
    private static readonly Character Creature = New<Character>(), Animal = New<Character>();
    private static readonly Player A = New<Player>(), B = New<Player>(), C = New<Player>();
    private static readonly ZNetView View = New<ZNetView>();
    private static readonly List<Player> Players = new();
    private static readonly Dictionary<Component, Transform> Transforms = new(new IdentityComparer<Component>());
    private static readonly Dictionary<Transform, Vector3> Positions = new(new IdentityComparer<Transform>());
    private static readonly HashSet<Character> Dead = new(new IdentityComparer<Character>()), Friendly = new(new IdentityComparer<Character>()),
        Unseen = new(new IdentityComparer<Character>()), Lava = new(new IdentityComparer<Character>());
    private static readonly HashSet<Player> Ghost = new(new IdentityComparer<Player>()), DebugFly = new(new IdentityComparer<Player>());
    private static ConfigEntryBase Mode = null!;
    private static ConfigEntry<string> AdditionalPrefabs = null!;
    private static ConfigEntry<float> Interval = null!, DistantMultiplier = null!;
    private static ConfigEntry<int> Chance = null!;
    private static Character? Current;
    private static Player? Local;
    private static ZDO Zdo = null!;
    private static bool Owner, Valid, Alerted, Tamed, Path, Cinematic;
    private static long OwnerId;
    private static float Now, Roll;
    private static int Pick, Enumerations, Senses, Paths, Rolls, Checks;

    internal static void Run(Assembly plugin)
    {
        Targeting = plugin.GetType("CreatureManager.CreatureTargeting", true)!;
        Type entry = plugin.GetType("CreatureManager.CreatureManagerPlugin", true)!;
        string[] names = { "PlayerTargetSwitching", "PlayerTargetSwitchInterval", "PlayerTargetSwitchChance", "DistantTargetSwitchChanceMultiplier", "AdditionalTargetSwitchingPrefabs" };
        FieldInfo[] fields = names.Select(n => entry.GetField(n, All)!).ToArray();
        object?[] previous = fields.Select(f => f.GetValue(null)).ToArray();
        FieldInfo statesField = Targeting.GetField("States", All)!;
        object previousStates = statesField.GetValue(null)!;
        var config = new ConfigFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cm-targeting-" + Guid.NewGuid() + ".cfg"), false) { SaveOnConfigSet = false };
        Type toggle = fields[0].FieldType.GetGenericArguments()[0];
        MethodInfo bind = typeof(ConfigFile).GetMethods().Single(m => m.Name == "Bind" && m.IsGenericMethodDefinition &&
            m.GetParameters().Length == 4 && m.GetParameters()[3].ParameterType == typeof(ConfigDescription));
        Mode = (ConfigEntryBase)bind.MakeGenericMethod(toggle).Invoke(config,
            new object[] { "AI", "Mode", Enum.Parse(toggle, "On"), new ConfigDescription("") })!;
        Interval = config.Bind("AI", "Interval", 10f);
        Chance = config.Bind("AI", "Chance", 100);
        DistantMultiplier = config.Bind("AI", "Distant multiplier", 2f);
        AdditionalPrefabs = config.Bind("AI", "Prefabs", "");
        object[] entries = { Mode, Interval, Chance, DistantMultiplier, AdditionalPrefabs };
        EventHandler resetHandler = (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), entry.GetMethod("ResetTargetingConfiguration", All)!);
        EventHandler listHandler = (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), entry.GetMethod("ReloadTargetSwitchingPrefabs", All)!);
        EventHandler Handler(object setting) => ReferenceEquals(setting, AdditionalPrefabs) ? listHandler : resetHandler;
        try
        {
            // Avoid Unity Object's native type initializer while retaining the real state values.
            statesField.SetValue(null, Activator.CreateInstance(statesField.FieldType, new object[] { new IdentityComparer<Character>() }));
            for (int i = 0; i < fields.Length; i++) fields[i].SetValue(null, entries[i]);
            foreach (object setting in entries) setting.GetType().GetEvent("SettingChanged")!.AddEventHandler(setting, Handler(setting));
            CheckGates();
            CheckRestrictedScope();
            CheckAttempts();
            CheckCandidates();
            CheckDistantSwitch();
            CheckHoldingAndLifetime();
            CheckAttackRelease(plugin);
            CheckIntegration(plugin);
        }
        finally
        {
            Call("ResetRuntimeState");
            statesField.SetValue(null, previousStates);
            foreach (object setting in entries) setting.GetType().GetEvent("SettingChanged")!.RemoveEventHandler(setting, Handler(setting));
            for (int i = 0; i < fields.Length; i++) fields[i].SetValue(null, previous[i]);
        }
        System.Console.WriteLine($"AI targeting contracts: {Checks} checks passed. Scope, chance bands, attack start, 15-second timeout, cooldown after release, ownership revisions, live settings and teardown. Unity boundaries substituted; no game session.");
    }

    private static void CheckGates()
    {
        foreach (string gate in new[] { "off", "zero", "invalid", "remote", "tamed", "dead", "calm", "no target", "dead target", "friendly target", "phase two" })
        {
            Reset();
            switch (gate)
            {
                case "off": Mode.SetSerializedValue("Off"); break;
                case "zero": Chance.Value = 0; break;
                case "invalid": Valid = false; break;
                case "remote": Owner = false; break;
                case "tamed": Tamed = true; break;
                case "dead": Dead.Add(Creature); break;
                case "calm": Alerted = false; break;
                case "no target": Current = null; break;
                case "dead target": Dead.Add(Animal); break;
                case "friendly target": Friendly.Add(Animal); break;
                case "phase two": SetPrefab("FrozenKing_p2"); break;
            }
            Require(ReferenceEquals(Select(), Animal) && States.Count == 0 && Enumerations + Senses + Paths + Rolls == 0, "fast exit: " + gate);
        }
    }

    private static void CheckRestrictedScope()
    {
        const string restricted = "BossesEnforcersAndPrefabs";
        Reset();
        Mode.SetSerializedValue(restricted);
        typeof(Character).GetField("m_nview", All)!.SetValue(Creature, View);
        Require(ReferenceEquals(Select(), Animal) && States.Count == 0, "empty list excludes an ordinary creature");

        ZDOExtraData.Set(Zdo.m_uid, "CreatureManager_KarmaEnforcerSummoned".GetStableHashCode(), 1);
        Require(ReferenceEquals(Select(), Animal) && States.Count == 0 && Enumerations + Rolls + Paths == 0,
            "an Enforcer minion does not start an attempt");
        AdditionalPrefabs.Value = "greydwarf, , Troll";
        Require(ReferenceEquals(Select(), Animal) && States.Count == 0, "prefab IDs are case-sensitive");
        AdditionalPrefabs.Value = " Troll, Greydwarf, Greydwarf, ";
        Select(); Now = 10; Current = Select();
        Require(ReferenceEquals(Current, A), "listed minion switches after the normal interval");
        AdditionalPrefabs.Value = "";
        Require(States.Count == 0 && ReferenceEquals(Select(), Animal), "removing a listed prefab clears its hold");

        Creature.m_boss = true; Current = Animal;
        Select(); Now = 20;
        Require(ReferenceEquals(Select(), A), "boss switches with an empty list");
        Creature.m_boss = false;
        ZDOExtraData.Set(Zdo.m_uid, "CreatureManager_KarmaEnforcer".GetStableHashCode(), 1);
        Call("ResetRuntimeState"); Current = Animal;
        Select(); Now = 30;
        Require(ReferenceEquals(Select(), A), "non-boss Enforcer switches with an empty list");
        SetPrefab("FrozenKing_p2"); Creature.m_boss = true;
        AdditionalPrefabs.Value = "FrozenKing_p2";
        Require(ReferenceEquals(Select(), Animal) && States.Count == 0, "boss, Enforcer and list cannot override the phase-two exclusion");
        ZDOExtraData.Set(Zdo.m_uid, "CreatureManager_KarmaEnforcer".GetStableHashCode(), 0);
        ZDOExtraData.Set(Zdo.m_uid, "CreatureManager_KarmaEnforcerSummoned".GetStableHashCode(), 0);

        Hold();
        AdditionalPrefabs.Value = "Gjall";
        Require(States.Count == 1 && ReferenceEquals(Select(), A), "editing the list in On leaves unrestricted holds intact");
        Mode.SetSerializedValue(restricted);
        Require(States.Count == 0 && ReferenceEquals(Select(), Animal), "switching modes releases an ordinary creature's hold");
        SetPrefab("Gjall");
        Call("ResetRuntimeState"); Current = Animal;
        Select(); Now += 10;
        Require(ReferenceEquals(Select(), A), "configured prefabs remain eligible after a world-state reset");
        Mode.SetSerializedValue("Off");
        Require(ReferenceEquals(Select(), Animal) && States.Count == 0, "Off also excludes listed prefabs");
        AdditionalPrefabs.Value = "";
    }

    private static void CheckAttempts()
    {
        Reset();
        Require(ReferenceEquals(Select(), Animal), "first observation keeps vanilla target");
        Now = 9.9f;
        Require(ReferenceEquals(Select(), Animal) && Enumerations + Senses + Paths + Rolls == 0, "wait the full initial interval");
        Now = 10f;
        Require(ReferenceEquals(Select(), A) && Enumerations == 1 && Paths == 1, "animal tank plus a single player can switch");

        Reset(); Chance.Value = 25; Select(); Now = 10; Roll = 0.25f;
        Require(ReferenceEquals(Select(), Animal) && Rolls == 1 && Enumerations == 0, "25 percent boundary fails before enumeration");
        Roll = 0; Now = 19;
        Require(ReferenceEquals(Select(), Animal) && Rolls == 1, "failed roll consumes interval");
        Now = 20; Require(ReferenceEquals(Select(), A), "later successful roll");

        Reset(); Select(); Now = 10; Roll = 1f;
        Require(ReferenceEquals(Select(), A) && Rolls == 0, "100 percent cannot fail at Random.value's inclusive upper bound");

        Reset(); Players.Clear(); Select(); Now = 10; Select(); Players.Add(A); Now = 11;
        Require(ReferenceEquals(Select(), Animal) && Enumerations == 1, "empty candidate set consumes interval");
        Reset(); Path = false; Select(); Now = 10; Select(); Path = true; Now = 11;
        Require(ReferenceEquals(Select(), Animal) && Paths == 1, "failed path consumes interval");

        Reset(); Creature.m_boss = true; Select(); Now = 10;
        Require(ReferenceEquals(Select(), A), "ordinary bosses participate");
    }

    private static void CheckCandidates()
    {
        Reset(); Current = A; Select(); Now = 10;
        Require(ReferenceEquals(Select(A), A) && Paths == 0, "current player is never an alternative");
        Players.Add(B); Now = 20;
        Require(ReferenceEquals(Select(A), B), "second player replaces current player");

        foreach (int pick in new[] { 0, 1 })
        {
            Reset(); Current = A; Players.Add(B); Players.Add(C); Pick = pick; Select(A); Now = 10;
            Require(ReferenceEquals(Select(A), pick == 0 ? C : B) && Paths == 1, "random selection of either alternate without per-player paths");
        }

        foreach (string gate in new[] { "dead", "friendly", "unseen", "skip", "ghost", "debug", "cinematic", "lava", "path" })
        {
            Reset();
            switch (gate)
            {
                case "dead": Dead.Add(A); break;
                case "friendly": Friendly.Add(A); break;
                case "unseen": Unseen.Add(A); break;
                case "skip": A.m_aiSkipTarget = true; break;
                case "ghost": Ghost.Add(A); break;
                case "debug": DebugFly.Add(A); break;
                case "cinematic": Local = A; Cinematic = true; break;
                case "lava": Ai.m_skipLavaTargets = true; Lava.Add(A); break;
                case "path": Path = false; break;
            }
            Select(); Now = 10;
            Require(ReferenceEquals(Select(), Animal), "candidate rejected: " + gate);
        }
        Reset(); Lava.Add(A); Select(); Now = 10;
        Require(ReferenceEquals(Select(), A), "lava remains allowed when creature does not skip lava targets");
    }

    private static void CheckDistantSwitch()
    {
        void Prepare(float currentDistance, float bDistance, float cDistance, float roll, int chance = 25)
        {
            Reset(); Current = A; Players.Add(B); Players.Add(C);
            Chance.Value = chance; DistantMultiplier.Value = 2; Roll = roll;
            Place(Creature, 0); Place(A, currentDistance); Place(B, bDistance); Place(C, cDistance);
            Select(A); Now = 10;
        }

        Prepare(3, 6, 12, 0.20f); Pick = 1;
        Require(ReferenceEquals(Select(A), B) && Paths == 1, "base band still permits melee even with a farther candidate");
        Prepare(3, 6, 12, 0.25f); Pick = 1;
        Require(ReferenceEquals(Select(A), C) && Paths == 1 && Senses == 1 && Rolls == 1 && Enumerations == 1,
            "bonus starts at the base cutoff and checks only the distant alternative");
        Prepare(12, 12, 20, 0.49f); Pick = 1;
        Require(ReferenceEquals(Select(A), C), "current target may be outside 8 m; equal distance is excluded");
        Prepare(3, 6, 8, 0.40f);
        Require(ReferenceEquals(Select(A), A) && Paths == 0 && Senses == 0, "exactly 8 m and closer never qualify for the bonus");
        Prepare(20, 10, 12, 0.40f);
        Require(ReferenceEquals(Select(A), A) && Paths == 0, "bonus cannot move to a closer ranged player");
        Prepare(3, 10, 12, 0.50f);
        Require(ReferenceEquals(Select(A), A) && Enumerations == 0 && Rolls == 1, "combined cutoff fails before scanning");
        Prepare(12, 16, 20, 1f, chance: 60);
        Require(ReferenceEquals(Select(A), C) && Rolls == 1, "capped total succeeds at the inclusive random maximum");
        Prepare(3, 6, 12, 0.40f); Unseen.Add(C);
        Require(ReferenceEquals(Select(A), A) && Paths == 0, "bonus respects sensing and cannot fall back to the near player");
        Prepare(3, 14, 12, 0.40f); Path = false;
        Require(ReferenceEquals(Select(A), A) && Paths == 1, "unreachable bonus pick consumes one path check");
        Now = 11; Path = true;
        Require(ReferenceEquals(Select(A), A) && Enumerations == 1, "failed bonus consumes the interval");
    }

    private static void CheckHoldingAndLifetime()
    {
        Hold(); Players.Add(B); Now = 24.99f;
        Require(ReferenceEquals(Select(), A) && Enumerations == 1 && Rolls == 0, "hold outlasts the switch interval without resampling");
        int senses = Senses, paths = Paths;
        Now = 25;
        Require(ReferenceEquals(Select(), Animal) && Senses == senses && Paths == paths && Enumerations == 1,
            "exactly 15 seconds releases to vanilla without a fresh attempt");
        Now = 34.99f;
        Require(ReferenceEquals(Select(), Animal) && Enumerations == 1, "full cooldown after timeout");
        Now = 35;
        Require(ReferenceEquals(Select(), B) && Enumerations == 2, "switch eligible after timeout plus interval");
        foreach (string reason in new[] { "lost target", "replaced target", "dead", "friendly", "unseen", "path", "tamed", "owner", "round trip", "new zdo" })
        {
            Hold(); Now = 12;
            switch (reason)
            {
                case "lost target": Current = null; break;
                case "replaced target": Current = B; break;
                case "dead": Dead.Add(A); break;
                case "friendly": Friendly.Add(A); break;
                case "unseen": Unseen.Add(A); break;
                case "path": Path = false; break;
                case "tamed": Tamed = true; break;
                case "owner": OwnerId++; break;
                case "round trip": Zdo.OwnerRevision += 2; break;
                case "new zdo": Zdo = New<ZDO>(); break;
            }
            Require(ReferenceEquals(Select(), Animal), "hold canceled: " + reason);
        }
        foreach (string change in new[] { "off", "chance", "interval", "distant" })
        {
            Hold();
            if (change == "off") Mode.SetSerializedValue("Off");
            if (change == "chance") Chance.Value = 25;
            if (change == "interval") Interval.Value = 20;
            if (change == "distant") DistantMultiplier.Value = 2;
            Require(States.Count == 0, "live setting clears state: " + change);
            Now = 12; Require(ReferenceEquals(Select(), Animal), "live setting releases hold: " + change);
        }
        Hold(); Call("ForgetCharacter", Creature); Require(States.Count == 0, "character destruction removes state");
        Hold(); Call("ResetRuntimeState"); Require(States.Count == 0, "world/plugin cleanup removes state");
    }

    private static void CheckAttackRelease(Assembly plugin)
    {
        Type patch = plugin.GetType("CreatureManager.CreatureManagerMonsterAIAttackPatch", true)!;
        var targets = (IEnumerable<MethodBase>)patch.GetMethod("TargetMethods", All)!.Invoke(null, null)!;
        MethodInfo attack = AccessTools.DeclaredMethod(typeof(MonsterAI), "DoAttack", new[] { typeof(Character), typeof(bool) });
        Require(targets.Single() == attack && attack.IsPrivate && attack.ReturnType == typeof(bool),
            "attack hook resolves the original MonsterAI.DoAttack overload");
        MethodInfo postfix = Copy(patch.GetMethod("Postfix", All)!);
        void Attack(Character? target, bool success = true, bool friend = false, bool ran = true) =>
            postfix.Invoke(null, new object?[] { Creature, View, target, friend, success, ran });

        Hold(); Players.Add(B); Now = 12;
        Attack(A, success: false); Attack(A, ran: false); Attack(A, friend: true);
        Attack(B); Attack(Animal); Attack(null);
        Owner = false; Attack(A); Owner = true;
        Zdo.OwnerRevision++; Attack(A); Zdo.OwnerRevision--;
        Require(ReferenceEquals(Select(), A), "failed, skipped, friendly, unrelated or non-owner attacks cannot end the hold");

        Now = 13; Attack(A);
        Require(ReferenceEquals(Select(A), A) && ReferenceEquals(Select(), Animal), "attack start releases to vanilla even without a hit");
        Now = 21; Attack(A);
        Require(ReferenceEquals(Select(), Animal) && Enumerations == 1, "initial switch time no longer determines the cooldown");
        Now = 23;
        Require(ReferenceEquals(Select(), B) && Enumerations == 2, "follow-up attacks do not restart the cooldown");

        Hold(); Players.Add(B); Now = 22; Unseen.Add(A);
        Require(ReferenceEquals(Select(), Animal) && Enumerations == 1, "losing a held player cannot cause an immediate switch");
        Now = 31.99f;
        Require(ReferenceEquals(Select(), Animal) && Enumerations == 1, "early cancellation also starts the full cooldown");
        Now = 32;
        Require(ReferenceEquals(Select(), B), "switching resumes after early cancellation plus interval");

        foreach (bool lateAttack in new[] { false, true })
        {
            Hold(); Players.Add(B); Now = 27;
            if (lateAttack) Attack(A);
            Require(ReferenceEquals(Select(), Animal), "late search honors the timeout");
            Now = 35;
            Require(ReferenceEquals(Select(), B), "late search or attack does not extend the deadline");
        }
    }

    private static void CheckIntegration(Assembly plugin)
    {
        Type patch = plugin.GetType("CreatureManager.CreatureManagerMonsterAITargetPatch", true)!;
        MethodInfo original = AccessTools.DeclaredMethod(typeof(MonsterAI), "UpdateTarget",
            new[] { typeof(Humanoid), typeof(float), typeof(bool).MakeByRefType(), typeof(bool).MakeByRefType() });
        MethodInfo find = AccessTools.DeclaredMethod(typeof(BaseAI), "FindEnemy", Type.EmptyTypes);
        var before = PatchProcessor.GetOriginalInstructions(original).ToList();
        var after = ((IEnumerable<CodeInstruction>)patch.GetMethod("Transpiler", All)!.Invoke(null, new object[] { before })!).ToList();
        int index = before.FindIndex(i => i.Calls(find));
        Require(after.Count == before.Count + 6 && after[index + 6].Calls(Targeting.GetMethod("SelectTarget", All)!), "wrap exactly one FindEnemy result");
        after.RemoveRange(index + 1, 6);
        Require(after.SequenceEqual(before), "all original instructions/labels and attack/abandonment branches retained");
        Require(original.IsPrivate && find.IsFamily && AccessTools.DeclaredMethod(typeof(BaseAI), "HavePath").IsFamily &&
                AccessTools.DeclaredField(typeof(BaseAI), "m_character").IsFamily && AccessTools.DeclaredField(typeof(BaseAI), "m_nview").IsFamily,
            "original private/protected access metadata verified");
        var originalPath = (Func<BaseAI, Vector3, bool>)Targeting.GetField("HavePath", All)!.GetValue(null)!;
        Require(originalPath.Method == AccessTools.DeclaredMethod(typeof(BaseAI), "HavePath"),
            "cached delegate binds to original protected HavePath");
        // Calling even its flying branch initializes Character's animation hashes through
        // native Unity. Binding is checked here; actual navigation needs an in-game test.
        using var module = ModuleDefinition.ReadModule(plugin.Location);
        bool Calls(string type, string method, string name) => module.GetType("CreatureManager." + type).Methods.Single(m => m.Name == method)
            .Body.Instructions.Any(i => i.Operand is MethodReference m && m.DeclaringType.FullName == Targeting.FullName && m.Name == name);
        Require(Calls("CreatureManagerCharacterOnDestroyPatch", "Prefix", "ForgetCharacter") &&
                Calls("CreatureManagerZNetSceneOnDestroyPatch", "Prefix", "ResetRuntimeState"), "teardown hooks connected");
        var entry = module.GetType("CreatureManager.CreatureManagerPlugin");
        int Handlers(string name, string handler) => entry.Methods.Single(m => m.Name == name).Body.Instructions.Count(i =>
            i.Operand is MethodReference m && m.Name == handler);
        Require(Handlers("Awake", "ResetTargetingConfiguration") == 4 && Handlers("UnsubscribeConfigHandlers", "ResetTargetingConfiguration") == 4 &&
            Handlers("Awake", "ReloadTargetSwitchingPrefabs") == 1 && Handlers("UnsubscribeConfigHandlers", "ReloadTargetSwitchingPrefabs") == 1 &&
            Calls("CreatureManagerPlugin", "Awake", "SetAdditionalPrefabs"), "initial list loaded and all config handlers paired");
    }

    private static void Hold()
    {
        Reset(); Select(); Now = 10; Current = Select();
        Require(ReferenceEquals(Current, A), "hold setup selects player");
    }

    private static void Reset()
    {
        Mode.SetSerializedValue("On"); Interval.Value = 10; Chance.Value = 100; DistantMultiplier.Value = 1;
        Positions.Clear();
        Call("ResetRuntimeState");
        Current = Animal; Now = Roll = 0; Pick = 0; OwnerId = 41;
        Owner = Valid = Alerted = Path = true; Tamed = Cinematic = false;
        Players.Clear(); Players.Add(A); Dead.Clear(); Friendly.Clear(); Unseen.Clear(); Lava.Clear(); Ghost.Clear(); DebugFly.Clear();
        A.m_aiSkipTarget = B.m_aiSkipTarget = C.m_aiSkipTarget = false;
        Ai.m_skipLavaTargets = Creature.m_boss = false; Local = null;
        Zdo = New<ZDO>(); Zdo.m_uid = new ZDOID(99001, 951); Zdo.OwnerRevision = 1;
        SetPrefab("Greydwarf");
        Enumerations = Senses = Paths = Rolls = 0;
    }

    private static IDictionary States => (IDictionary)Targeting.GetField("States", All)!.GetValue(null)!;
    private static void SetPrefab(string name) => typeof(ZDO).GetField("m_prefab", All)!.SetValue(Zdo, name.GetStableHashCode());
    private static Character? Select(Character? vanilla = null) => (Character?)Call("SelectTarget", vanilla ?? Animal, Ai, Creature, View);
    private static object? Call(string name, params object?[] args) => Copy(Targeting.GetMethod(name, All)!).Invoke(null, args);
    private static MethodInfo Copy(MethodInfo source)
    {
        if (Copies.TryGetValue(source, out MethodInfo copyMethod)) return copyMethod;
        using var copy = new DynamicMethodDefinition(source);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
        copy.OwnerType = typeof(TargetingContracts);
        foreach (var instruction in copy.Definition.Body.Instructions.ToArray())
        {
            if (instruction.Operand is FieldReference field && field.DeclaringType.FullName == "Player" && field.Name == "m_localPlayer")
            {
                instruction.Operand = copy.Module.ImportReference(typeof(TargetingContracts).GetField(nameof(Local), All)!);
                continue;
            }
            if (!(instruction.Operand is MethodReference method)) continue;
            string type = method.DeclaringType.FullName;
            string? boundary = type switch
            {
                "UnityEngine.Object" => method.Name switch { "op_Equality" => nameof(Equal), "op_Inequality" => nameof(NotEqual), "GetInstanceID" => nameof(InstanceId), _ => null },
                "UnityEngine.Time" => method.Name == "get_time" ? nameof(TimeNow) : null,
                "UnityEngine.Component" when method.Name == "get_transform" => nameof(GetTransform),
                "UnityEngine.Transform" when method.Name == "get_position" => nameof(GetPosition),
                "UnityEngine.Random" => method.Name switch { "get_value" => nameof(RandomRoll), "Range" => nameof(RandomPick), _ => null },
                "ZNetView" => method.Name switch { "IsValid" => nameof(IsValid), "IsOwner" => nameof(IsOwner), "GetZDO" => nameof(GetZdo), _ => null },
                "ZDO" => method.Name == "GetOwner" ? nameof(GetOwner) : null,
                "Character" => method.Name switch { "IsDead" => nameof(IsDead), "IsTamed" => nameof(IsTamed), "InGhostMode" => nameof(InGhost), "AboveOrInLava" => nameof(InLava), _ => null },
                "Player" => method.Name switch { "GetAllPlayers" => nameof(GetPlayers), "IsDead" => nameof(IsDead), "InGhostMode" => nameof(InGhost), "InDebugFlyMode" => nameof(InDebug), _ => null },
                "BaseAI" => method.Name switch { "IsEnemy" => nameof(IsEnemy), "IsAlerted" => nameof(IsAlerted), "CanSenseTarget" => nameof(CanSense), "GetTargetCreature" => nameof(GetTarget), _ => null },
                "MonsterAI" => method.Name == "GetTargetCreature" ? nameof(GetTarget) : null,
                "CinematicsManager" => method.Name == "IsPlaying" ? nameof(IsPlaying) : null,
                _ => type == Targeting.FullName && method.Name == "HasPath" ? nameof(HasPath) : null
            };
            MethodInfo? target = boundary == null ? null : typeof(TargetingContracts).GetMethod(boundary, All);
            // Execute the original boss flag getter without initializing Character's native animation hashes.
            if (type == "Character" && method.Name == "IsBoss") target = Copy((MethodInfo)method.ResolveReflection());
            if (target == null && type == Targeting.FullName) target = Copy((MethodInfo)method.ResolveReflection());
            if (target == null && type == "CreatureManager.CreatureKarmaManager" && method.Name is "IsEnforcer" or "TryGetRuntimeEnforcerSettings")
                target = Copy((MethodInfo)method.ResolveReflection());
            if (target == null) continue;
            instruction.OpCode = Mono.Cecil.Cil.OpCodes.Call;
            instruction.Operand = copy.Module.ImportReference(target);
        }
        return Copies[source] = DMDGenerator<DMDCecilGenerator>.Generate(copy);
    }

    private static T New<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    private sealed class IdentityComparer<T> : IEqualityComparer<T> where T : class
    {
        public bool Equals(T? x, T? y) => ReferenceEquals(x, y);
        public int GetHashCode(T value) => RuntimeHelpers.GetHashCode(value);
    }
    private static bool Equal(UnityEngine.Object a, UnityEngine.Object b) => ReferenceEquals(a, b);
    private static int InstanceId(UnityEngine.Object obj) => RuntimeHelpers.GetHashCode(obj);
    private static bool NotEqual(UnityEngine.Object a, UnityEngine.Object b) => !ReferenceEquals(a, b);
    private static void Place(Component character, float distance)
    {
        if (!Transforms.TryGetValue(character, out var transform)) Transforms[character] = transform = New<Transform>();
        Positions[transform] = new Vector3(30f, 5f, distance - 10f);
    }
    private static Transform GetTransform(Component component) => Transforms[component];
    private static Vector3 GetPosition(Transform transform) => Positions[transform];
    private static float TimeNow() => Now;
    private static float RandomRoll() { Rolls++; return Roll; }
    private static int RandomPick(int min, int max) => max == 1 ? 0 : Pick;
    private static bool IsValid(ZNetView _) => Valid;
    private static bool IsOwner(ZNetView _) => Owner;
    private static ZDO GetZdo(ZNetView _) => Zdo;
    private static long GetOwner(ZDO _) => OwnerId;
    private static bool IsDead(Character c) => Dead.Contains(c);
    private static bool IsTamed(Character _) => Tamed;
    private static bool InLava(Character c) => Lava.Contains(c);
    private static bool InGhost(Character p) => p is Player player && Ghost.Contains(player);
    private static bool InDebug(Player p) => DebugFly.Contains(p);
    private static bool IsPlaying() => Cinematic;
    private static bool IsEnemy(Character _, Character target) => !Friendly.Contains(target);
    private static bool IsAlerted(BaseAI _) => Alerted;
    private static bool CanSense(BaseAI _, Character target) { Senses++; return !Unseen.Contains(target); }
    private static Character? GetTarget(BaseAI _) => Current;
    private static bool HasPath(MonsterAI _, Player target) { Paths++; return Path; }
    private static List<Player> GetPlayers() { Enumerations++; return Players; }
    private static void Require(bool condition, string description)
    {
        Checks++;
        if (!condition) throw new InvalidOperationException("AI targeting: " + description);
    }
}
