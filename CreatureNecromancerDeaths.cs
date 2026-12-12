using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace CreatureManager;

internal static class CreatureNecromancerDeaths
{
    private const string DeathRpc = "CreatureManager_NecromancerDeath1";
    private const string OfferRpc = "CreatureManager_NecromancerOffer1";
    private const int MaxCasters = 128;
    private const int MaxPending = 256;
    private const int MaxPendingPerPeer = 32;
    // Base64 of a bounded, whitelisted CM modifier-state package (64 KiB binary).
    private const int MaxSnapshot = 87384;
    private const float ReceiptLifetime = 12f;
    private const float PositionToleranceSquared = 8f * 8f;
    private const int DigestBytes = 32;
    private static readonly Dictionary<ZDOID, Receipt> Pending = new();
    private static readonly Dictionary<ZDOID, LocalDeath> Local = new();
    private static readonly List<ZDOID> Expired = new();
    private static ZDOMan? BoundWorld;
    private static ZNet? BoundNet;
    private static float NextCheck;

    internal sealed class LocalDeath
    {
        internal ZDOMan World = null!;
        internal ZNetView View = null!;
        internal ZDOID Id;
        internal Vector3 Position;
        internal int Prefab, Level;
        internal Character.Faction Faction;
        internal string Modifiers = "";
        internal List<ZDOID> Casters = null!;
        internal float Deadline;
    }

    private sealed class Receipt
    {
        internal long Sender;
        internal ushort OwnerRevision;
        internal int Prefab, Level;
        internal Character.Faction Faction;
        internal Vector3 Position;
        internal string Modifiers = "";
        internal byte[] Digest = null!;
        internal List<ZDOID> Casters = null!;
        internal float Deadline;
        internal bool Removed;
        internal bool RequireLocal;
    }

    internal static void RegisterRpcs()
    {
        ZNet net = ZNet.instance;
        if (net == null) return;
        ZDOMan world = ZDOMan.instance;
        if (!ReferenceEquals(world, BoundWorld))
        {
            ClearReceipts();
            if (BoundWorld != null) BoundWorld.m_onZDODestroyed -= OnRemoving;
            BoundWorld = world;
            if (world != null && net.IsServer()) world.m_onZDODestroyed += OnRemoving;
        }
        if (ReferenceEquals(net, BoundNet)) return;
        BoundNet = net;
        foreach (ZNetPeer peer in net.GetConnectedPeers()) BindPeer(net, peer);
    }

    // Direct connection RPCs authenticate the transport peer independently of any ID in a payload.
    internal static void BindPeer(ZNet net, ZNetPeer peer)
    {
        CreatureVoidcaller.BindPeer(net, peer);
        CreatureBlinkEffects.BindPeer(net, peer);
        CreatureCombatEffects.BindPeer(net, peer);
        if (net.IsServer())
            peer.m_rpc.Register<ZPackage>(DeathRpc, (rpc, package) =>
            {
                if (!ReferenceEquals(ZNet.instance, net) || !peer.IsReady() ||
                    !ReferenceEquals(net.GetPeer(peer.m_uid), peer) || !ReferenceEquals(peer.m_rpc, rpc)) return;
                ReceiveDeath(peer.m_uid, package);
            });
        else
            peer.m_rpc.Register<ZPackage>(OfferRpc, (rpc, package) =>
            {
                if (!ReferenceEquals(ZNet.instance, net) || !peer.IsReady() ||
                    !ReferenceEquals(net.GetServerPeer(), peer) || !ReferenceEquals(peer.m_rpc, rpc)) return;
                ReceiveOffer(package);
            });
    }

    internal static LocalDeath? Capture(Character victim)
    {
        try
        {
            if (!CreatureNecromancer.HasCasters || ZNet.instance == null || ZDOMan.instance == null || victim == null ||
                !victim.TryGetComponent(out ZNetView view) || !view.IsValid() || !view.IsOwner() ||
                !(victim.IsDead() || victim.GetHealth() <= 0f) || !CreatureNecromancerSpawn.IsEligibleVictim(victim))
                return null;
            List<ZDOID> casters = CreatureNecromancer.GetNearbyCasters(victim);
            if (casters.Count == 0 || !Finite(victim.transform.position)) return null;
            RegisterRpcs();
            ZDO zdo = view.GetZDO();
            if (!CreatureModifierManager.TryCaptureDeathModifiers(zdo, out string modifiers) || modifiers.Length > MaxSnapshot) return null;
            return new LocalDeath
            {
                World = ZDOMan.instance, View = view, Id = zdo.m_uid, Position = victim.transform.position,
                Prefab = zdo.GetPrefab(), Level = Math.Max(1, victim.GetLevel()), Faction = victim.GetFaction(),
                Modifiers = modifiers, Casters = casters, Deadline = Time.realtimeSinceStartup + ReceiptLifetime
            };
        }
        catch (Exception e) { CreatureManagerPlugin.Log.LogDebug($"Necromancer death snapshot failed: {e.Message}"); return null; }
    }

    internal static void Confirm(LocalDeath? death)
    {
        // Vanilla ZNetScene.Destroy synchronously resets the view and queues DestroyZDO. A cancelled
        // death, an owner early return, and a recoverable pre-death animation leave the view intact.
        if (death == null || !ReferenceEquals(death.World, ZDOMan.instance) || ZNet.instance == null ||
            death.View != null && death.View.IsValid()) return;
        try
        {
            if (Local.Count < MaxPending) Local[death.Id] = death;
            ZPackage package = new();
            package.Write(death.Id);
            package.Write(death.Position);
            package.Write(death.Prefab);
            package.Write(death.Level);
            package.Write((int)death.Faction);
            package.Write(Digest(death.Modifiers));
            int count = Math.Min(MaxCasters, death.Casters.Count);
            package.Write(count);
            for (int i = 0; i < count; i++) package.Write(death.Casters[i]);
            if (ZNet.instance.IsServer())
            {
                package.SetPos(0);
                ReceiveDeath(ZDOMan.GetSessionID(), package);
            }
            else if (ZNet.instance.GetServerPeer() is ZNetPeer server && server.IsReady())
            {
                ZDOMan.instance.ForceSendZDO(server.m_uid, death.Id);
                server.m_rpc.Invoke(DeathRpc, package);
            }
        }
        catch (Exception e) { CreatureManagerPlugin.Log.LogDebug($"Necromancer death notice failed: {e.Message}"); }
    }

    private static void ReceiveDeath(long sender, ZPackage package)
    {
        if (package == null || package.Size() > 80 + MaxCasters * 12 || Pending.Count >= MaxPending ||
            ZNet.instance == null || !ZNet.instance.IsServer() || ZDOMan.instance == null) return;
        try
        {
            RegisterRpcs();
            ZDOID id = package.ReadZDOID();
            Vector3 reported = package.ReadVector3();
            int hash = package.ReadInt(), level = package.ReadInt();
            var faction = (Character.Faction)package.ReadInt();
            if (level < 1 || package.ReadInt() != DigestBytes) return;
            byte[] digest = package.ReadByteArray(DigestBytes);
            int count = package.ReadInt();
            if (count <= 0 || count > MaxCasters || package.Size() - package.GetPos() != count * 12 ||
                !Finite(reported) || Pending.ContainsKey(id)) return;
            ZDO victim = BoundWorld!.GetZDO(id);
            if (victim == null || victim.GetOwner() != sender || victim.GetPrefab() != hash || !Finite(victim.GetPosition()) ||
                (victim.GetPosition() - reported).sqrMagnitude > PositionToleranceSquared ||
                !CreatureNecromancerAI.SharesNavigationSpace(victim.GetPosition(), reported)) return;
            int pending = 0;
            foreach (Receipt active in Pending.Values)
                if (active.Sender == sender && ++pending >= MaxPendingPerPeer) return;

            Character? prefab = Prefab(victim);
            if (prefab == null || !CreatureNecromancerSpawn.IsEligibleVictim(victim, prefab)) return;
            List<ZDOID> casters = new(count);
            for (int i = 0; i < count; i++)
            {
                ZDOID caster = package.ReadZDOID();
                if (caster != ZDOID.None && caster != id && !casters.Contains(caster)) casters.Add(caster);
            }
            if (casters.Count == 0) return;
            Pending.Add(id, new Receipt
            {
                Sender = sender, OwnerRevision = victim.OwnerRevision, Prefab = hash,
                Level = level, Faction = faction, Digest = digest,
                Position = reported, Casters = casters, Deadline = Time.realtimeSinceStartup + ReceiptLifetime
            });
        }
        catch (Exception e) { CreatureManagerPlugin.Log.LogDebug($"Necromancer rejected death notice: {e.Message}"); }
    }

    // Game callback runs immediately before removal from ZDOMan and pool release. Read final synced
    // values here, then confirm actual removal in Tick; never keep a pooled ZDO across those steps.
    private static void OnRemoving(ZDO victim)
    {
        if (!Pending.TryGetValue(victim.m_uid, out Receipt receipt)) return;
        try
        {
            if (receipt.Sender != victim.GetOwner() || receipt.OwnerRevision != victim.OwnerRevision ||
                receipt.Prefab != victim.GetPrefab() || receipt.Deadline < Time.realtimeSinceStartup) return;
            Character? prefab = Prefab(victim);
            if (prefab == null || !CreatureNecromancerSpawn.IsEligibleVictim(victim, prefab)) return;
            Vector3 pos = victim.GetPosition();
            if (!Finite(pos) || !CreatureNecromancerAI.SharesNavigationSpace(pos, receipt.Position) ||
                (pos - receipt.Position).sqrMagnitude > PositionToleranceSquared) return;
            // A force-send only prioritizes this ZDO for the next throttled peer update. The
            // independent native destroy queue can arrive first. Any cross-owner raise requires
            // an exact match. A caster on the original owner can still use its own local evidence.
            if (!CreatureModifierManager.TryCaptureDeathModifiers(victim, out receipt.Modifiers) ||
                receipt.Modifiers.Length > MaxSnapshot) return;
            int level = Math.Max(1, victim.GetInt(ZDOVars.s_level, 1));
            Character.Faction faction = CreatureFactionManager.GetSynchronizedFaction(victim, prefab);
            receipt.RequireLocal = receipt.Level != level || receipt.Faction != faction || !MatchesDigest(receipt.Modifiers, receipt.Digest);
            if (receipt.RequireLocal && receipt.Sender == ZDOMan.GetSessionID() &&
                Local.TryGetValue(victim.m_uid, out LocalDeath observed) && observed.Prefab == receipt.Prefab)
            {
                // A listen host or dedicated server may own the victim while a client owns the caster.
                // Its own completed OnDeath is authoritative even if a mod only set the runtime faction.
                receipt.RequireLocal = false;
                receipt.Modifiers = observed.Modifiers;
            }
            else if (receipt.RequireLocal) receipt.Modifiers = "";
            for (int i = receipt.Casters.Count - 1; i >= 0; i--)
            {
                ZDO caster = BoundWorld!.GetZDO(receipt.Casters[i]);
                Character? casterPrefab = caster != null ? Prefab(caster) : null;
                if (casterPrefab == null || !CasterNearby(caster!, casterPrefab, receipt.Position) ||
                    CreatureFactionManager.IsHostileFromSynchronizedState(caster!, casterPrefab, victim, prefab))
                    receipt.Casters.RemoveAt(i);
            }
            receipt.Removed = true;
        }
        catch (Exception e) { CreatureManagerPlugin.Log.LogDebug($"Necromancer corpse validation failed: {e.Message}"); }
    }

    private static Character? Prefab(ZDO zdo)
    {
        GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null!;
        return prefab != null ? prefab.GetComponent<Character>() : null;
    }

    private static bool CasterNearby(ZDO caster, Character prefab, Vector3 position)
    {
        Vector3 other = caster.GetPosition();
        return Finite(other) && CreatureNecromancer.WithinRadius(other - position) &&
            CreatureNecromancerAI.SharesNavigationSpace(other, position) && CreatureModifierManager.HasNecromancer(caster) &&
            !caster.GetBool(ZDOVars.s_tamed) && !caster.GetBool(ZDOVars.s_dead) &&
            caster.GetFloat(ZDOVars.s_health, float.PositiveInfinity) > 0f &&
            !prefab.IsPlayer() && prefab.GetComponent<MonsterAI>() != null;
    }

    internal static void Tick()
    {
        if (Pending.Count == 0 && Local.Count == 0) return;
        if (!ReferenceEquals(BoundWorld, ZDOMan.instance) || ZNet.instance == null) { Reset(); return; }
        float now = Time.realtimeSinceStartup;
        if (now < NextCheck) return;
        NextCheck = now + 0.1f;
        foreach (var item in Local)
            if (item.Value.Deadline <= now) Expired.Add(item.Key);
        foreach (ZDOID id in Expired) Local.Remove(id);
        Expired.Clear();
        foreach (var item in Pending)
            if (item.Value.Deadline <= now || item.Value.Removed) Expired.Add(item.Key);
        foreach (ZDOID id in Expired)
        {
            Receipt death = Pending[id];
            Pending.Remove(id); // An actual removed victim ID can never open another receipt.
            if (!death.Removed || death.Deadline <= now || BoundWorld!.GetZDO(id) != null) continue;
            foreach (ZDOID casterId in death.Casters)
            {
                try { Dispatch(casterId, id, death); }
                catch (Exception e) { CreatureManagerPlugin.Log.LogDebug($"Necromancer offer failed: {e.Message}"); }
            }
        }
        Expired.Clear();
    }

    private static void Dispatch(ZDOID casterId, ZDOID corpseId, Receipt death)
    {
        ZDO caster = BoundWorld!.GetZDO(casterId);
        Character? prefab = caster != null ? Prefab(caster) : null;
        if (prefab == null || !CasterNearby(caster!, prefab, death.Position)) return;
        long owner = caster!.GetOwner();
        if (death.RequireLocal && owner != death.Sender) return;
        if (owner == ZDOMan.GetSessionID())
        {
            Deliver(casterId, corpseId, death.Prefab, death.Level, death.Position, death.Modifiers, death.Faction, death.RequireLocal);
            return;
        }
        ZNetPeer peer = ZNet.instance.GetPeer(owner);
        if (peer == null || !peer.IsReady()) return;
        ZPackage package = new();
        package.Write(casterId); package.Write(corpseId); package.Write(death.Prefab);
        package.Write(death.Level); package.Write(death.Position); package.Write((int)death.Faction);
        package.Write(death.RequireLocal); package.Write(death.Modifiers);
        peer.m_rpc.Invoke(OfferRpc, package);
    }

    private static void ReceiveOffer(ZPackage package)
    {
        if (package == null || package.Size() > MaxSnapshot + 80) return;
        try
        {
            ZDOID caster = package.ReadZDOID(), corpse = package.ReadZDOID();
            int prefab = package.ReadInt(), level = package.ReadInt();
            Vector3 position = package.ReadVector3();
            var faction = (Character.Faction)package.ReadInt();
            bool requireLocal = package.ReadBool();
            string modifiers = package.ReadString();
            if (modifiers.Length <= MaxSnapshot && package.GetPos() == package.Size())
                Deliver(caster, corpse, prefab, level, position, modifiers, faction, requireLocal);
        }
        catch (Exception e) { CreatureManagerPlugin.Log.LogDebug($"Necromancer rejected offer: {e.Message}"); }
    }

    private static void Deliver(ZDOID caster, ZDOID corpse, int prefab, int level, Vector3 position, string modifiers, Character.Faction faction, bool requireLocal)
    {
        if (caster == ZDOID.None || corpse == ZDOID.None || level < 1 || !Finite(position) || ZDOMan.instance == null) return;
        ZDO zdo = ZDOMan.instance.GetZDO(caster);
        if (zdo == null || !zdo.IsOwner() || !CreatureModifierManager.HasNecromancer(zdo)) return;
        if (requireLocal)
        {
            if (!Local.TryGetValue(corpse, out LocalDeath cached) || !ReferenceEquals(cached.World, ZDOMan.instance) ||
                cached.Prefab != prefab || !cached.Position.Equals(position) ||
                cached.Deadline < Time.realtimeSinceStartup || !cached.Casters.Contains(caster)) return;
            level = cached.Level;
            faction = cached.Faction;
            modifiers = cached.Modifiers;
        }
        CreatureNecromancer.Offer(caster, corpse, prefab, level, position, modifiers, faction);
    }

    // The death reporter sends only this comparison value. All gameplay data in an offer comes
    // from the server's own allowlisted snapshot, never a client-provided state blob.
    private static byte[] Digest(string modifiers)
    {
        using SHA256 sha = SHA256.Create();
        return sha.ComputeHash(Encoding.ASCII.GetBytes(modifiers));
    }

    private static bool MatchesDigest(string modifiers, byte[] expected)
    {
        byte[] actual = Digest(modifiers);
        if (expected.Length != actual.Length) return false;
        for (int i = 0; i < actual.Length; i++)
            if (expected[i] != actual[i]) return false;
        return true;
    }

    private static bool Finite(Vector3 p) =>
        !float.IsNaN(p.x) && !float.IsInfinity(p.x) && !float.IsNaN(p.y) && !float.IsInfinity(p.y) &&
        !float.IsNaN(p.z) && !float.IsInfinity(p.z);

    private static void ClearReceipts()
    {
        Pending.Clear(); Local.Clear(); Expired.Clear(); NextCheck = 0f;
    }

    internal static void Reset()
    {
        if (BoundWorld != null) BoundWorld.m_onZDODestroyed -= OnRemoving;
        if (BoundNet != null)
        {
            foreach (ZNetPeer peer in BoundNet.GetConnectedPeers())
            {
                peer.m_rpc.Unregister(CreatureVoidcaller.Rpc);
                peer.m_rpc.Unregister(CreatureBlinkEffects.Rpc);
                peer.m_rpc.Unregister(DeathRpc);
                peer.m_rpc.Unregister(OfferRpc);
            }
        }
        BoundWorld = null; BoundNet = null;
        ClearReceipts();
    }
}

[HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
internal static class CreatureNecromancerDeathPatch
{
    private static void Prefix(Character __instance, out CreatureNecromancerDeaths.LocalDeath? __state) =>
        __state = CreatureNecromancerDeaths.Capture(__instance);

    private static void Postfix(CreatureNecromancerDeaths.LocalDeath? __state, bool __runOriginal)
    {
        if (__runOriginal) CreatureNecromancerDeaths.Confirm(__state);
    }
}

[HarmonyPatch(typeof(ZNet), "OnNewConnection", new[] { typeof(ZNetPeer) })]
internal static class CreatureNecromancerPeerPatch
{
    private static void Postfix(ZNet __instance, ZNetPeer __0) => CreatureNecromancerDeaths.BindPeer(__instance, __0);
}
