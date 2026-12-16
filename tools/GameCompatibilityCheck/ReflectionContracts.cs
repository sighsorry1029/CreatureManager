using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using HarmonyLib;
using Mono.Cecil;
using MonoMod.Utils;
using UnityEngine;

// Execute compiled request/observation/coroutine bodies with real ZDO data and packages.
// Only scene, transport, clock, config readiness and coroutine scheduling are substituted.
internal static class ReflectionContracts
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static Type Modifiers = null!, Factions = null!;
    private static readonly Dictionary<MethodInfo, MethodInfo> Copies = new();
    private static readonly Dictionary<ZDOID, ZDO> Zdos = new();
    private static readonly Dictionary<ZDOID, Character> Prefabs = new();
    private static readonly Dictionary<ZDOID, long> Owners = new();
    private static readonly Dictionary<ZDOID, Vector3> Positions = new();
    private static readonly Dictionary<ZDOID, int> ReflectionCaps = new();
    private static readonly List<IEnumerator> Pending = new();
    private static readonly List<(long Owner, ZDOID Target, string Name, float Damage)> Sent = new();
    private static readonly List<(long Receiver, string Name, ZDOID Target, Vector3 Position)> VortexEffects = new();
    private static readonly ZDOMan Manager = New<ZDOMan>();
    private static readonly ZNet Net = New<ZNet>();
    private static readonly ZRoutedRpc Router = New<ZRoutedRpc>();
    private static readonly BaseAI PrefabAi = New<BaseAI>();
    private static bool HasAi = true;
    private static float Now;
    private static bool Effects = true;
    private static Character? LoadedTarget;
    private static ZDO? LoadedZdo;
    private static bool LoadedDead, LoadedEffects = true;
    private static int Fx, Checks;
    private static (Vector3 Position, Vector3 Direction, ZDOID Source) LastReflection;
    private static uint NextId = 99000;
    private static long Mask;

    internal static void Run(Assembly plugin)
    {
        Modifiers = plugin.GetType("CreatureManager.CreatureModifierManager", true)!;
        Factions = plugin.GetType("CreatureManager.CreatureFactionManager", true)!;
        Mask = Convert.ToInt64(Enum.Parse(Modifiers.GetNestedType("ModifierMask", All)!, "Reflection"));
        object snapshot = Factions.GetField("ActiveSnapshot", All)!.GetValue(null)!;
        uint epoch = (uint)Modifiers.GetField("ReflectionRequestEpoch", All)!.GetValue(null)!;
        try
        {
            object defaults = Factions.GetMethod("DefaultFactionDefinitions", All)!.Invoke(null, null)!;
            Require((bool)Factions.GetMethod("Load", All)!.Invoke(null, new[] { defaults })!, "load real default faction policy");
            CheckOrderingAndReplay();
            CheckReflectionContacts();
            CheckWaitCancellation();
            CheckValidation();
            CheckObservations();
            CheckFactions();
            CheckTransport(plugin);
            int reflectionChecks = Checks;
            CheckVortexRequests();
            System.Console.WriteLine($"Vortex FX network contracts: {Checks - reflectionChecks} checks passed. Global request/broadcast, unloaded target, owner/config/health/position validation and peer/target throttles. Scene/transport boundaries substituted; no multiplayer session.");
            Checks = reflectionChecks;
        }
        finally
        {
            Reset();
            Factions.GetField("ActiveSnapshot", All)!.SetValue(null, snapshot);
            Modifiers.GetField("ReflectionRequestEpoch", All)!.SetValue(null, epoch);
        }
        System.Console.WriteLine($"Reflection network contracts: {Checks} checks passed. Unloaded source/target, first full-health hit, both sync orders, one-shot budget/cap, timeout/replay/owner/reset validation, NPC and faction policies. Compiled RPC/coroutine bodies with scene/transport boundaries substituted; no multiplayer session.");
    }

    private static void CheckReflectionContacts()
    {
        Vector3 center = new(40f, 2f, 30f), attacker = center + Vector3.right * 7f;
        Vector3 hit = center + new Vector3(5f, .6f, 1f);
        foreach (Vector3? contact in new Vector3?[] { hit, null, Vector3.zero, new(float.NaN, 1f, 0f),
                     center + Vector3.right * 18f, center - Vector3.right * 8f })
        {
            Reset();
            ZDO source = Add(false, 42, Character.Faction.ForestMonsters);
            ZDO target = Add(true, 43, Character.Faction.Players);
            Positions[source.m_uid] = center - Vector3.up;
            Positions[target.m_uid] = attacker - Vector3.up;
            Observe(source);
            Request(source, target, 1, 2f, contact: contact);
            Require(Step(Pending[0]) && Fx == 0, "no contact effect before health sync");
            SyncHealth(source, 80f);
            Require(!Step(Pending[0]) && Sent.Count == 1 && Sent[0].Damage == 2f && Fx == 1,
                "visual hint never changes reflection damage or duplicates the burst");
            Vector3 origin = contact == hit ? hit : center;
            Require(LastReflection.Source == source.m_uid && LastReflection.Position == origin &&
                    LastReflection.Direction == attacker - origin, "bounded contact aims at attacker after sync");
        }
    }

    private static void CheckOrderingAndReplay()
    {
        foreach (bool syncFirst in new[] { false, true })
        foreach (bool npc in new[] { false, true })
        {
            Reset();
            ZDO source = Add(false, 42, Character.Faction.ForestMonsters);
            ZDO target = Add(!npc, 43, npc ? Character.Faction.Undead : Character.Faction.Players);
            Observe(source); // s_health deliberately absent, as in vanilla's full-health ZDO.
            if (syncFirst) SyncHealth(source, 80f);
            Request(source, target, 1, 2f);
            Require(Pending.Count == 1, "unloaded source and target request admitted");
            if (!syncFirst)
            {
                Require(Step(Pending[0]) && Sent.Count == 0, "request waits for health evidence");
                SyncHealth(source, 80f);
            }
            Require(!Step(Pending[0]), "confirmed first hit completes");
            Require(Sent.Count == 1 && Sent[0].Owner == 43 && Sent[0].Target == target.m_uid &&
                    Sent[0].Damage == 2f && Fx == 1, "exact damage goes to target owner with one FX");
            Require(Dictionary("ServerPendingReflectionRequests").Count == 0 &&
                    Dictionary("ServerPendingReflectionRequestCounts").Count == 0, "completion releases pending counters");
            Request(source, target, 1, 2f);
            Require(Pending.Count == 1, "duplicate request ID rejected before scheduling");
            Request(source, target, 2, 2f);
            Require(Step(Pending[1]), "new ID cannot spend consumed health loss again");
            Now = 3f;
            Require(!Step(Pending[1]) && Sent.Count == 1 && Fx == 1, "replay without fresh damage times out");
        }

        Reset();
        ZDO capped = Add(false, 42, Character.Faction.ForestMonsters), player = Add(true, 43, Character.Faction.Players);
        Set(capped, ZDOVars.s_maxHealth, 2000f); Observe(capped); SyncHealth(capped, 1000f);
        Request(capped, player, 1, 100f);
        Require(!Step(Pending[0]) && Sent.Single().Damage == 25f, "cap applies to approved outgoing damage");
        Require((float)State(capped).GetType().GetField("UnclaimedDamage", All)!.GetValue(State(capped))! == 0f,
            "cap consumes the full original damage evidence");
        foreach (int cap in new[] { 9, 0 })
        {
            Reset();
            capped = Add(false, 42, Character.Faction.ForestMonsters);
            player = Add(true, 43, Character.Faction.Players);
            Set(capped, "CreatureManager_ReflectionPower".GetStableHashCode(), 3f);
            Observe(capped);
            Request(capped, player, 1, 60f);
            Require(Step(Pending[0]) && Sent.Count == 0, "pending hit waits for synchronized loss");
            ReflectionCaps[capped.m_uid] = cap;
            SyncHealth(capped, 80f);
            Require(!Step(Pending[0]) && Sent.Single().Damage == (cap == 0 ? 60f : cap) && Budget(capped) == 0f,
                "300% reflection consumes 20 HP of evidence and applies the current per-hit cap last");
        }
    }

    private static void CheckWaitCancellation()
    {
        foreach (string reason in new[] { "timeout", "owner", "removed", "reset", "off", "target-dead", "power", "disconnect" })
        {
            Reset(); ZDO source = Add(false, 42, Character.Faction.ForestMonsters), target = Add(true, 43, Character.Faction.Players);
            Observe(source); Request(source, target, 1, 2f);
            Require(Step(Pending[0]), reason + " initially waits");
            if (reason != "timeout") SyncHealth(source, 80f);
            switch (reason)
            {
                case "timeout": Now = 3f; break;
                case "owner": Owners[source.m_uid] = 43; break;
                case "removed": Zdos.Remove(source.m_uid); break;
                case "reset": Modifiers.GetField("ReflectionRequestEpoch", All)!.SetValue(null,
                    (uint)Modifiers.GetField("ReflectionRequestEpoch", All)!.GetValue(null)! + 1); break;
                case "off": Effects = false; break;
                case "target-dead": Set(target, ZDOVars.s_dead, 1); break;
                case "power": Set(source, "CreatureManager_ReflectionPower".GetStableHashCode(), .2f); break;
                case "disconnect": Owners[target.m_uid] = 999; break;
            }
            Require(!Step(Pending[0]) && Sent.Count == 0 && Fx == 0, reason + " cancels without effects");
            Require(Dictionary("ServerPendingReflectionRequests").Count == 0 &&
                    Dictionary("ServerPendingReflectionRequestCounts").Count == 0, reason + " releases reservations");
        }
    }

    private static void CheckValidation()
    {
        foreach (string reason in new[] { "sender", "self", "missing", "prefab", "range", "position", "zero", "nan", "infinite", "amount", "modifier", "chance", "player-source", "friendly" })
        {
            Reset(); ZDO source = Add(false, 42, Character.Faction.ForestMonsters), target = Add(true, 43, Character.Faction.Players);
            long sender = 42; float amount = 2;
            switch (reason)
            {
                case "sender": sender = 43; break;
                case "self": target = source; break;
                case "missing": Zdos.Remove(target.m_uid); break;
                case "prefab": Prefabs.Remove(source.m_uid); break;
                case "range": Positions[target.m_uid] = new Vector3(999f, 0f, 0f); break;
                case "position": Positions[target.m_uid] = new Vector3(float.NaN, 0f, 0f); break;
                case "zero": amount = 0; break;
                case "nan": amount = float.NaN; break;
                case "infinite": amount = float.PositiveInfinity; break;
                case "amount": amount = 11f; break;
                case "modifier": ZDOExtraData.Set(source.m_uid, "CreatureManager_ModifierMask64".GetStableHashCode(), 0L); break;
                case "chance": Set(source, "CreatureManager_ReflectionChance".GetStableHashCode(), 0f); break;
                case "player-source": Prefabs[source.m_uid] = New<Player>(); break;
                case "friendly": Prefabs[source.m_uid].m_faction = Character.Faction.Dverger; break;
            }
            Request(source, target, 1, amount, sender);
            Require(Pending.Count == 0 && Sent.Count == 0 && Fx == 0, reason + " request rejected");
        }
        Call("RPC_ReflectionDamageRequest", 42L, new ZPackage(new byte[] { 0 }));
        Require(Pending.Count == 0, "malformed packet rejected");
    }

    private static void CheckObservations()
    {
        Reset(); ZDO source = Add(false, 42, Character.Faction.ForestMonsters);
        Observe(source); SyncHealth(source, 80f); Observe(source); Observe(source);
        Require(Budget(source) == 20f, "prefix/postfix/maintenance do not double-count");
        Owners[source.m_uid] = 43;
        Observe(source, true); Set(source, ZDOVars.s_health, 60f); Observe(source);
        Require(Budget(source) == 0f, "new owner's snapshot starts baseline without old damage credit");
        SyncHealth(source, 50f);
        Require(Budget(source) == 10f, "new owner can establish fresh evidence");
        Owners[source.m_uid] = 42; Observe(source);
        Require(Budget(source) == 0f, "owner-only update clears old evidence without Deserialize");
        Set(source, ZDOVars.s_health, float.NaN); Observe(source);
        Require(Budget(source) == 0f, "invalid HP never creates credit");

        Reset(); source = Add(false, 42, Character.Faction.ForestMonsters);
        Set(source, ZDOVars.s_health, 60f); Observe(source);
        Require(Budget(source) == 0f, "first already wounded snapshot invents no history");
        SyncHealth(source, 40f);
        Require(Budget(source) == 20f, "next observed hit works after wounded initialization");
        Now = 3f; Observe(source);
        Require(Budget(source) == 0f, "old evidence expires");
        ZDOExtraData.Set(source.m_uid, "CreatureManager_ModifierMask64".GetStableHashCode(), 0L); Observe(source);
        Require(Dictionary("ServerReflectionRequestStates").Count == 0, "modifier removal clears observation");

        Reset(); source = Add(false, 42, Character.Faction.ForestMonsters);
        ZDO target = Add(true, 43, Character.Faction.Players);
        Observe(source); Request(source, target, 1, 2f); Require(Step(Pending[0]), "old owner is waiting");
        Owners[source.m_uid] = 43; Observe(source, true); Set(source, ZDOVars.s_health, 90f); Observe(source);
        Request(source, target, 1, 2f, 43);
        Require(!Step(Pending[0]) && Dictionary("ServerPendingReflectionRequests").Count == 1,
            "old coroutine cannot release a new owner's request with the same ID");
        SyncHealth(source, 70f);
        Require(!Step(Pending[1]) && Sent.Count == 1, "new owner's independent request completes");
    }

    private static void CheckFactions()
    {
        Reset(); ZDO monster = Add(false, 42, Character.Faction.ForestMonsters), player = Add(true, 43, Character.Faction.Players);
        bool Hostile() => (bool)Copy(Factions.GetMethod("IsHostileFromSynchronizedState", All)!).Invoke(null,
            new object[] { monster, Prefabs[monster.m_uid], player, Prefabs[player.m_uid] })!;
        Require(Hostile(), "default hostile faction");
        Set(monster, ZDOVars.s_tamed, 1); Require(!Hostile(), "tamed creature is friendly to player");
        Set(monster, ZDOVars.s_tamed, 0); Prefabs[monster.m_uid].m_faction = Character.Faction.Dverger;
        Require(!Hostile(), "neutral Dverger");
        Set(monster, ZDOVars.s_aggravated, 1); Require(Hostile(), "aggravated Dverger");
        HasAi = false; Require(!Hostile(), "stale aggravated flag without AI cannot change relationships"); HasAi = true;
        ZDOExtraData.Set(monster.m_uid, "faction".GetStableHashCode(), "Players");
        Require(!Hostile(), "saved named faction takes precedence over prefab");
        Prefabs[monster.m_uid].m_group = Prefabs[player.m_uid].m_group = "same";
        Require(!Hostile(), "same group excluded");

        Prefabs[monster.m_uid].m_group = Prefabs[player.m_uid].m_group = "";
        Type definition = Factions.Assembly.GetType("CreatureManager.FactionDefinition", true)!;
        IList definitions = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(definition))!;
        foreach (var item in new[] { (Name: "Players", Id: 0), (Name: "Watchers", Id: 100) })
        {
            object value = Activator.CreateInstance(definition)!;
            definition.GetProperty("Faction")!.SetValue(value, item.Name);
            definition.GetProperty("Id")!.SetValue(value, item.Id);
            definition.GetProperty("Friendly")!.SetValue(value, new List<string> { "Players", "Watchers" });
            if (item.Id == 100)
            {
                definition.GetProperty("AggravatedFriendly")!.SetValue(value, new List<string> { "Players" });
                definition.GetProperty("AlertedFriendly")!.SetValue(value, new List<string>());
            }
            definitions.Add(value);
        }
        Require((bool)Factions.GetMethod("Load", All)!.Invoke(null, new object[] { definitions })!, "load custom faction rules");
        ZDOExtraData.Set(monster.m_uid, "faction".GetStableHashCode(), "Watchers");
        Require(!Hostile(), "custom aggravated friendly relationship");
        Set(monster, ZDOVars.s_alert, 1); Require(Hostile(), "custom alerted relationship takes precedence");
        HasAi = false; Require(!Hostile(), "custom alert/aggravation ignored without AI"); HasAi = true;
    }

    private static void CheckTransport(Assembly plugin)
    {
        var send = PatchProcessor.GetOriginalInstructions(Modifiers.GetMethod("SendExactReflectionDamage", All)!).ToList();
        Require(send.Any(i => i.operand is MethodInfo m && m.DeclaringType == typeof(ZRoutedRpc) && m.Name == "InvokeRoutedRPC") &&
                !send.Any(i => i.operand is MethodInfo m && m.DeclaringType == typeof(ZNetView) && m.Name == "InvokeRPC"),
            "request uses global routing without a source instance on server");
        Type hook = plugin.GetType("CreatureManager.CreatureManagerReflectionZdoHealthPatch", true)!;
        Require(hook.GetMethod("Prefix", All) != null && hook.GetMethod("Postfix", All) != null, "health hook observes both sides of Deserialize");
    }

    private static void CheckVortexRequests()
    {
        long vortexMask = Convert.ToInt64(Enum.Parse(Modifiers.GetNestedType("ModifierMask", All)!, "Vortex"));
        ZDO AddVortex(long owner = 42, bool player = false)
        {
            ZDO zdo = Add(player, owner, Character.Faction.ForestMonsters);
            ZDOExtraData.Set(zdo.m_uid, "CreatureManager_ModifierMask64".GetStableHashCode(), vortexMask);
            // Leave power and health absent to exercise the real defaults for a full-health creature.
            return zdo;
        }
        void RequestFx(ZDO zdo, Vector3 position, long sender = 42)
        {
            ZPackage package = new(); package.Write(zdo.m_uid); package.Write(position); package.SetPos(0);
            Call("RPC_VortexHitEffectRequest", sender, package);
        }
        void Reject(Action<ZDO> change, Vector3 position, long sender = 42)
        {
            Reset(); ZDO zdo = AddVortex(); change(zdo); RequestFx(zdo, position, sender);
            Require(VortexEffects.Count == 0 && Dictionary("ServerVortexPeerNextAllowedTimes").Count == 0 &&
                    Dictionary("ServerVortexEffectNextAllowedTimes").Count == 0, "invalid Vortex request has no FX or throttle side effects");
        }

        Reset(); ZDO target = AddVortex(); Vector3 hit = new(2f, 1f, 3f);
        RequestFx(target, hit);
        Require(VortexEffects.Count == 1 && VortexEffects[0].Receiver == ZRoutedRpc.Everybody &&
                VortexEffects[0].Name == "CreatureManager_VortexHitEffect" &&
                VortexEffects[0].Target == target.m_uid && VortexEffects[0].Position == hit,
            "unloaded Vortex target broadcasts exact position and identity with default power/full health");
        RequestFx(target, hit); Require(VortexEffects.Count == 1, "Vortex duplicate target throttled");
        ZDO second = AddVortex(); RequestFx(second, hit);
        Require(VortexEffects.Count == 1 && !Dictionary("ServerVortexEffectNextAllowedTimes").Contains(second.m_uid), "Vortex peer throttle spans targets");
        Owners[target.m_uid] = 43; RequestFx(target, hit, 43);
        Require(VortexEffects.Count == 1 && !Dictionary("ServerVortexPeerNextAllowedTimes").Contains(43L), "Vortex target throttle survives owner change");
        Now = .1f; RequestFx(target, hit, 43);
        Require(VortexEffects.Count == 2, "Vortex throttle expires for new owner");
        RequestFx(second, hit);
        Require(VortexEffects.Count == 3, "independent Vortex target and peer can broadcast");

        Reject(z => Owners[z.m_uid] = 43, hit);
        Reject(z => Owners[z.m_uid] = 99, hit, 99);
        Reject(z => Owners[z.m_uid] = 0, hit, 0);
        Reject(z => Zdos.Remove(z.m_uid), hit);
        Reject(z => Prefabs.Remove(z.m_uid), hit);
        Reject(z => Prefabs[z.m_uid] = New<Player>(), hit);
        Reject(z => ZDOExtraData.Set(z.m_uid, "CreatureManager_ModifierMask64".GetStableHashCode(), Mask), hit);
        Reject(z => Set(z, "CreatureManager_VortexPower".GetStableHashCode(), 0f), hit);
        Reject(z => Set(z, "CreatureManager_VortexPower".GetStableHashCode(), float.NaN), hit);
        Reject(z => Effects = false, hit);
        Reject(z => Set(z, ZDOVars.s_dead, 1), hit);
        Reject(z => Set(z, ZDOVars.s_health, 0f), hit);
        Reject(z => Set(z, ZDOVars.s_health, float.NaN), hit);
        Reject(z => Set(z, ZDOVars.s_health, float.PositiveInfinity), hit);
        Reject(z => Positions[z.m_uid] = new Vector3(float.NaN, 0f, 0f), hit);
        Reject(z => { }, new Vector3(float.NaN, 0f, 0f));
        Reject(z => { }, new Vector3(0f, float.PositiveInfinity, 0f));
        Reject(z => { }, new Vector3(64.01f, 0f, 0f));
        Reset(); target = AddVortex(); RequestFx(target, new Vector3(64f, 0f, 0f));
        Require(VortexEffects.Count == 1, "Vortex 64m validation boundary retained");

        Reset(); target = AddVortex(); LoadedTarget = New<Character>(); LoadedZdo = target; Effects = false;
        RequestFx(target, new Vector3(0f, 65f, 0f));
        Require(VortexEffects.Count == 1, "live Vortex policy and center override prefab classification and origin");
        Now = .1f; Effects = true; LoadedEffects = false; RequestFx(target, hit);
        Require(VortexEffects.Count == 1, "live Vortex exclusion overrides allowed prefab policy");
        LoadedEffects = true; LoadedDead = true; RequestFx(target, hit);
        Require(VortexEffects.Count == 1, "live dead Vortex target rejected");
        LoadedDead = false; RequestFx(target, hit);
        Require(VortexEffects.Count == 2, "live Vortex target broadcasts after valid recheck");

        Reset(); Call("RPC_VortexHitEffectRequest", 42L, new ZPackage());
        ZPackage noTarget = new(); noTarget.Write(ZDOID.None); noTarget.Write(Vector3.zero); noTarget.SetPos(0);
        Call("RPC_VortexHitEffectRequest", 42L, noTarget);
        Require(VortexEffects.Count == 0 && Dictionary("ServerVortexPeerNextAllowedTimes").Count == 0, "malformed and empty target requests ignored");

        var send = PatchProcessor.GetOriginalInstructions(Modifiers.GetMethod("PlayVortexHitEffects", All)!).ToList();
        Require(send.Any(i => i.operand is MethodInfo m && m.DeclaringType == typeof(ZRoutedRpc) && m.Name == "InvokeRoutedRPC" &&
                    m.GetParameters().Length == 3) &&
                !send.Any(i => i.operand is MethodInfo m && m.DeclaringType == typeof(ZNetView) && m.Name == "InvokeRPC"),
            "Vortex request uses global routing without a server target instance");
        var register = PatchProcessor.GetOriginalInstructions(Modifiers.GetMethod("RegisterRpcs", All)!).ToList();
        Require(register.Any(i => Equals(i.operand, "CreatureManager_VortexHitEffectRequest")) &&
                register.Any(i => i.operand is MethodInfo m && m.Name == "RPC_VortexHitEffectRequest"), "Vortex request registered globally");
        var registerObject = PatchProcessor.GetOriginalInstructions(Modifiers.GetMethod("RegisterCharacterRpcs", All)!).ToList();
        Require(!registerObject.Any(i => Equals(i.operand, "CreatureManager_VortexHitEffectRequest")), "Vortex object request registration removed");
    }

    private static ZDO Add(bool player, long owner, Character.Faction faction)
    {
        ZDO zdo = New<ZDO>(); zdo.m_uid = new ZDOID(98765L, ++NextId);
        Character prefab = player ? New<Player>() : New<Character>();
        prefab.m_health = 100f; prefab.m_faction = faction; prefab.m_group = "";
        Zdos[zdo.m_uid] = zdo; Prefabs[zdo.m_uid] = prefab; Owners[zdo.m_uid] = owner; Positions[zdo.m_uid] = Vector3.zero;
        Set(zdo, ZDOVars.s_maxHealth, 100f);
        ZDOExtraData.Set(zdo.m_uid, "CreatureManager_ModifierMask64".GetStableHashCode(), player ? 0L : Mask);
        Set(zdo, "CreatureManager_ReflectionPower".GetStableHashCode(), .1f);
        Set(zdo, "CreatureManager_ReflectionChance".GetStableHashCode(), 100f);
        return zdo;
    }
    private static void Reset()
    {
        foreach (string name in new[] { "ServerReflectionRequestStates", "ServerPendingReflectionRequests",
                     "ServerPendingReflectionRequestCounts", "ServerReflectionNextAllowedTimes",
                     "ServerVortexPeerNextAllowedTimes", "ServerVortexEffectNextAllowedTimes" }) Dictionary(name).Clear();
        ReflectionCaps.Clear();
        Zdos.Clear(); Prefabs.Clear(); Owners.Clear(); Positions.Clear(); Pending.Clear(); Sent.Clear(); VortexEffects.Clear(); Now = 0f; Fx = 0; Effects = true; HasAi = true;
        LoadedTarget = null; LoadedZdo = null; LoadedDead = false; LoadedEffects = true;
    }
    private static void Observe(ZDO zdo, bool before = false) => Call("ObserveSynchronizedReflectionHealth", zdo, before);
    private static void SyncHealth(ZDO zdo, float health) { Observe(zdo, true); Set(zdo, ZDOVars.s_health, health); Observe(zdo); }
    private static object State(ZDO zdo) => Dictionary("ServerReflectionRequestStates")[zdo.m_uid]!;
    private static float Budget(ZDO zdo) => (float)State(zdo).GetType().GetField("UnclaimedDamage", All)!.GetValue(State(zdo))!;
    private static void Request(ZDO source, ZDO target, long id, float amount, long sender = 42, Vector3? contact = null)
    {
        ZPackage package = new(); package.Write(source.m_uid); package.Write(id); package.Write(target.m_uid); package.Write(amount);
        if (contact.HasValue) package.Write(contact.Value);
        package.SetPos(0); Call("RPC_ReflectionDamageRequest", sender, package);
    }
    private static bool Step(IEnumerator iterator) => (bool)Copy(iterator.GetType().GetMethod("MoveNext", All)!).Invoke(null, new object[] { iterator })!;
    private static IDictionary Dictionary(string name) => (IDictionary)Modifiers.GetField(name, All)!.GetValue(null)!;
    private static object? Call(string name, params object[] args) => Copy(Modifiers.GetMethod(name, All)!).Invoke(null, args);
    private static T New<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    private static void Set(ZDO zdo, int key, float value) => ZDOExtraData.Set(zdo.m_uid, key, value);
    private static void Set(ZDO zdo, int key, int value) => ZDOExtraData.Set(zdo.m_uid, key, value);
    private static void Require(bool value, string message) { Checks++; if (!value) throw new InvalidOperationException("Reflection: " + message); }

    private static MethodInfo Copy(MethodInfo source)
    {
        if (Copies.TryGetValue(source, out MethodInfo found)) return found;
        using var copy = new DynamicMethodDefinition(source);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
        copy.OwnerType = typeof(ReflectionContracts);
        foreach (var instruction in copy.Definition.Body.Instructions)
        {
            if (instruction.Operand is not MethodReference method) continue;
            string type = method.DeclaringType.FullName;
            string? boundary = type == "UnityEngine.Object" ? method.Name switch { "op_Equality" => nameof(Equal), "op_Inequality" => nameof(Different), _ => null }
                : type == "ZNet" ? method.Name switch { "get_instance" => nameof(GetNet), "IsServer" => nameof(IsServer), _ => null }
                : type == "ZDOMan" ? method.Name switch { "get_instance" => nameof(GetManager), "GetZDO" => nameof(GetZdo), _ => null }
                : type == "ZDO" ? method.Name switch { "GetOwner" => nameof(Owner), "GetPosition" => nameof(Position), _ => null }
                : type == "ZRoutedRpc" ? method.Name switch { "get_instance" => nameof(GetRouter),
                    "InvokeRoutedRPC" => method.Parameters.Count == 3 ? nameof(SendGlobal) : nameof(Send), _ => null }
                : type == "UnityEngine.MonoBehaviour" && method.Name == "StartCoroutine" ? nameof(Start)
                : type == "UnityEngine.Time" && method.Name == "get_realtimeSinceStartup" ? nameof(Time)
                : type == "UnityEngine.Random" && method.Name == "Range" ? nameof(Random)
                : type == "Character" ? method.Name switch { "IsPlayer" => nameof(IsPlayer), "IsBoss" => nameof(IsBoss),
                    "IsDead" => nameof(IsDead), "GetCenterPoint" => nameof(Center), _ => null }
                : type == "UnityEngine.Component" && method.Name == "GetComponent" ? nameof(GetAi)
                : type == "CreatureManager.CreatureLevelManager" && method.Name == "GetReflectionDamageCap" ? nameof(GetCap)
                : type == "CreatureManager.CreatureLevelManager" && method.Name == "AllowsModifierEffects"
                    ? method.Parameters.Count == 3 ? nameof(Allowed) : nameof(AllowedLive)
                : type == Modifiers.FullName ? method.Name switch {
                    "GetCharacterPrefab" => nameof(Prefab), "IsModifierPeerAvailable" => nameof(PeerAvailable),
                    "TryGetZdo" => nameof(CharacterZdo),
                    "TryFindCharacter" => nameof(Find), "GetNetworkTimeSeconds" => nameof(Time), "GetNetworkTimeSecondsDouble" => nameof(PreciseTime),
                    _ => null } : null;
            MethodInfo? replacement = boundary == null ? null : typeof(ReflectionContracts).GetMethod(boundary, All);
            if (replacement == null && method.Name != ".ctor" && (type == Modifiers.FullName || type == Factions.FullName ||
                type.StartsWith(Modifiers.FullName + "/<AuthorizeReflection", StringComparison.Ordinal)))
                replacement = Copy((MethodInfo)method.ResolveReflection());
            if (replacement == null) continue;
            instruction.OpCode = Mono.Cecil.Cil.OpCodes.Call;
            instruction.Operand = copy.Module.ImportReference(replacement);
        }
        // Use real generated methods: DynamicMethod proxies cannot marshal multiple out
        // arguments when the same validator is called from an iterator on Unity Mono.
        return Copies[source] = DMDGenerator<DMDCecilGenerator>.Generate(copy);
    }
    private static bool Equal(UnityEngine.Object a, UnityEngine.Object b) => ReferenceEquals(a, b);
    private static int GetCap(ZDO source, Character prefab)
    {
        Require(ReferenceEquals(Prefabs[source.m_uid], prefab), "cap lookup uses the reflecting creature's prefab");
        return ReflectionCaps.TryGetValue(source.m_uid, out int cap) ? cap : 25;
    }
    private static bool Different(UnityEngine.Object a, UnityEngine.Object b) => !ReferenceEquals(a, b);
    private static ZNet GetNet() => Net;
    private static bool IsServer(ZNet _) => true;
    private static ZDOMan GetManager() => Manager;
    private static ZRoutedRpc GetRouter() => Router;
    private static ZDO? GetZdo(ZDOMan _, ZDOID id) => Zdos.TryGetValue(id, out ZDO value) ? value : null;
    private static long Owner(ZDO zdo) => Owners[zdo.m_uid];
    private static Vector3 Position(ZDO zdo) => Positions[zdo.m_uid];
    private static Character? Prefab(ZDO zdo) => Prefabs.TryGetValue(zdo.m_uid, out Character value) ? value : null;
    private static bool PeerAvailable(long owner) => owner == 42 || owner == 43;
    private static bool Find(ZDOID id, out Character character)
    {
        character = LoadedZdo != null && LoadedZdo.m_uid == id ? LoadedTarget! : null!;
        return !ReferenceEquals(character, null);
    }
    private static bool CharacterZdo(Character character, out ZDO zdo)
    {
        zdo = ReferenceEquals(character, LoadedTarget) ? LoadedZdo! : null!;
        return zdo != null;
    }
    private static bool IsDead(Character _) => LoadedDead;
    private static Vector3 Center(Character _) => Positions[LoadedZdo!.m_uid] + Vector3.up;
    private static bool IsPlayer(Character c) => c is Player;
    private static bool IsBoss(Character c) => false;
    private static BaseAI? GetAi(Component c) => HasAi && c is not Player ? PrefabAi : null;
    private static bool Allowed(ZDO _, bool boss, bool enforcer) => Effects;
    private static bool AllowedLive(Character _) => LoadedEffects;
    private static float Time() => Now;
    private static double PreciseTime() => Now;
    private static float Random(float min, float max) => 0f;
    private static Coroutine Start(MonoBehaviour _, IEnumerator iterator) { Pending.Add(iterator); return null!; }
    private static void Send(ZRoutedRpc _, long owner, ZDOID target, string name, params object[] args) =>
        Sent.Add((owner, target, name, (float)args[1]));
    private static void SendGlobal(ZRoutedRpc _, long receiver, string name, params object[] args)
    {
        ZPackage package = (ZPackage)args[0]; package.SetPos(0);
        if (name == "CreatureManager_ReflectionEffect")
        {
            LastReflection = (package.ReadVector3(), package.ReadVector3(), package.ReadZDOID());
            Fx++;
            return;
        }
        Vector3 position = package.ReadVector3(); ZDOID target = package.ReadZDOID();
        VortexEffects.Add((receiver, name, target, position));
    }
}
