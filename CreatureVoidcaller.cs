using System;
using System.Collections.Generic;
using UnityEngine;
using HarmonyLib;

namespace CreatureManager;

// Only the monster owner proposes a victim. The server reserves both identities and
// authorizes resolution. No peer can supply another player's destination.
internal static class CreatureVoidcaller
{
    internal const string Rpc = "CreatureManager_Voidcaller2";
    private enum Message : byte { Request, Begin, Resolve, Arrived, Flash, Cancel, ChannelDone }
    private const float AckWindow = 3f;
    private const float Immunity = 10f;
    private const float OutdoorRange = 64f;
    private const float DungeonRange = 32f;
    private const float VerticalTolerance = 5f;
    private const long AttackWindow = 60L * TimeSpan.TicksPerSecond;
    private static readonly int AttackersKey = "CM_VoidcallerAttackers".GetStableHashCode();
    // One ZDO field: server session, then (player ZDOID, world ticks) per attacker.
    private const int PlayerBytes = sizeof(long) + sizeof(uint);
    private const int EntryBytes = PlayerBytes + sizeof(long);
    private static ZDOMan? world;
    private static long serial;
    private static long lastBegin;
    private static float nextPrune;
    private static readonly Dictionary<ZDOID, float> BlockedUntil = new();
    private static readonly List<ZDOID> Expired = new();
    private static readonly Dictionary<MonsterAI, Proposal> Proposals = new();
    private static readonly List<MonsterAI> OldProposals = new();
    private static readonly List<Cast> Pending = new();
    private static readonly List<Cast> Warnings = new();

    // Owner only. An unanswered request must never freeze the AI. Approval is independent
    // of the warning visual, which may be out of view or absent on a dedicated server.
    private sealed class Proposal
    {
        internal ZDOID Source;
        internal Player Target = null!;
        internal double Sent;
        internal float Expires, Remaining;
        internal Cast? Approved;
        internal bool TickReached;
    }

    private sealed class Cast
    {
        internal long Id, Owner, VictimOwner;
        internal ushort Revision;
        internal ZDOID Source, Victim;
        internal Vector3 Center;
        internal float Warning, Radius, Height, Due;
        internal double Sent;
        internal bool Channeled, Resolved, Complete;
        internal GameObject? Rune;
    }

    internal static bool CanCast(Character caster) =>
        caster != null && !caster.IsPlayer() && !caster.IsTamed() && caster.GetBaseAI() is MonsterAI;

    internal static void ClearAttackers(ZDO source)
    {
        if (source.GetByteArray(AttackersKey) is { Length: > 0 })
            source.Set(AttackersKey, Array.Empty<byte>());
    }

    private static byte[]? ReadAttackers(ZDO source, long session)
    {
        byte[]? data = source.GetByteArray(AttackersKey);
        return session != 0 && data != null && data.Length >= sizeof(long) + EntryBytes &&
               (data.Length - sizeof(long)) % EntryBytes == 0 && BitConverter.ToInt64(data, 0) == session
            ? data : null;
    }

    private static bool Recent(long hit, long now) => hit > 0 && hit <= now && now - hit <= AttackWindow;

    // Read the wire ID directly, without registering arbitrary user IDs or allocating per candidate.
    private static long LastAttack(byte[]? data, ZDOID player)
    {
        if (data == null || player == ZDOID.None) return 0;
        for (int i = sizeof(long); i < data.Length; i += EntryBytes)
            if (BitConverter.ToInt64(data, i) == player.UserID && BitConverter.ToUInt32(data, i + sizeof(long)) == player.ID)
                return BitConverter.ToInt64(data, i + PlayerBytes);
        return 0;
    }

    private static bool IsRecentAttacker(byte[]? data, ZDOID player, long now) =>
        Recent(LastAttack(data, player), now);

    internal static void RecordAttack(ZDO source, long session, long now, ZDOID player)
    {
        byte[]? data = ReadAttackers(source, session);
        // A single hit can apply direct damage and several status effects in the same tick.
        if (LastAttack(data, player) == now) return;

        ZPackage updated = new();
        updated.Write(session);
        updated.Write(player);
        updated.Write(now);
        if (data != null)
        {
            for (int i = sizeof(long); i < data.Length; i += EntryBytes)
            {
                long user = BitConverter.ToInt64(data, i);
                uint id = BitConverter.ToUInt32(data, i + sizeof(long));
                long hit = BitConverter.ToInt64(data, i + PlayerBytes);
                if ((user == player.UserID && id == player.ID) || !Recent(hit, now)) continue;
                updated.Write(user);
                updated.Write(id);
                updated.Write(hit);
            }
        }
        source.Set(AttackersKey, updated.GetArray());
    }

    private static float HorizontalSquared(Vector3 delta) => delta.x * delta.x + delta.z * delta.z;

    private static bool WithinRange(Vector3 from, Vector3 to)
    {
        Vector3 offset = to - from;
        bool inRange = Character.InInterior(from)
            ? HorizontalSquared(offset) <= DungeonRange * DungeonRange && Math.Abs(offset.y) <= DungeonRange
            : offset.sqrMagnitude <= OutdoorRange * OutdoorRange;
        return inRange && CreatureNecromancerAI.SharesNavigationSpace(from, to);
    }

    private static bool CanSeeForGate(Character caster, BaseAI ai, Player player)
    {
        Transform origin = ai.transform;
        if (Character.InInterior(origin.position)) return ai.CanSeeTarget(player);

        // Override only this sight check. Vanilla still evaluates stealth, obstructions and mist.
        return BaseAI.CanSeeTarget(origin, caster.m_eye.position, OutdoorRange, ai.m_viewAngle,
            ai.IsAlerted(), ai.m_mistVision, player);
    }

    private static bool InCircle(Vector3 position, Vector3 center, float radius) =>
        HorizontalSquared(position - center) <= radius * radius &&
        Math.Abs(position.y - center.y) <= VerticalTolerance;

    private static bool Available(Player player) =>
        player != null && player.isActiveAndEnabled && !player.IsDead() && !player.m_aiSkipTarget &&
        !player.InGhostMode() && !player.InDebugFlyMode() && !player.IsTeleporting() &&
        !player.IsAttached() && !player.IsRiding() && !player.InCutscene() && !player.IsSwimming();

    private static bool Blocked(ZDOID id, float now) =>
        BlockedUntil.TryGetValue(id, out float until) && now < until;

    internal static bool IsChanneling(MonsterAI ai) =>
        Proposals.TryGetValue(ai, out var proposal) && proposal.Approved != null;

    private static bool CanChannel(MonsterAI ai, Character caster) =>
        CreatureNecromancerAI.IsAvailable && !CreatureNecromancerAI.HasRitual(ai) &&
        ai.IsAlerted() && !caster.IsDead() && !caster.IsTamed() && !caster.InAttack() &&
        !caster.IsStaggering() && !caster.IsKnockedBack() && !CreatureCombatApi.CustomAttackActive(caster);

    // The passive scheduler calls this only on an owned Voidcaller, at most once a second.
    internal static float TryStart(Character caster, ZDO source)
    {
        if (ZNet.instance == null || ZDOMan.instance == null || caster == null || caster.IsPlayer() ||
            caster.GetBaseAI() is not MonsterAI ai || !CanChannel(ai, caster)) return 1f;
        CheckWorld();
        float now = Time.time;
        if (BlockedUntil.TryGetValue(source.m_uid, out float ready) && ready > now)
            return Mathf.Max(1f, ready - now);

        byte[]? attackers = ReadAttackers(source, CreatureKarmaManager.GetContributionSession(ZNet.instance));
        if (attackers == null) return 1f;
        long ticks = ZNet.instance.GetTime().Ticks;
        Vector3 origin = caster.transform.position;
        float farthest = -1f;
        Player? target = null;
        foreach (Player player in Player.GetAllPlayers())
        {
            if (player == null) continue;
            Vector3 position = player.transform.position;
            float distance = HorizontalSquared(origin - position);
            if (distance <= farthest || !WithinRange(origin, position)) continue;
            ZNetView? view = CreatureLevelManager.GetValidView(player);
            if (view == null) continue;
            ZDOID id = view.GetZDO().m_uid;
            if (!IsRecentAttacker(attackers, id, ticks) || Blocked(id, now) || !Available(player) ||
                !BaseAI.IsEnemy(caster, player) || !CanSeeForGate(caster, ai, player)) continue;
            farthest = distance;
            target = player;
        }
        if (target == null || !CreatureVoidGate.HasCasterFloor(origin)) return 1f;
        ZPackage request = Packet(Message.Request);
        request.Write(source.m_uid);
        request.Write(source.OwnerRevision);
        request.Write(target.GetZDOID());
        double sent = ZNet.instance.GetTimeSeconds();
        Proposals[ai] = new Proposal { Source = source.m_uid, Target = target, Sent = sent, Expires = now + 4f };
        request.Write(sent);
        ToServer(request);
        // Do not overwrite the owner's cancellation token while the request/approval is in flight.
        return 4f;
    }

    internal static bool TryChannel(MonsterAI ai, Character caster, ZNetView view, float dt)
    {
        if (Proposals.Count == 0 || !Proposals.TryGetValue(ai, out var proposal) ||
            proposal.Approved is not Cast cast) return false;

        if (!view || !view.IsValid() || !view.IsOwner() || view.GetZDO().m_uid != cast.Source ||
            view.GetZDO().OwnerRevision != cast.Revision || !CanChannel(ai, caster) ||
            !proposal.Target || !proposal.Target.isActiveAndEnabled || proposal.Target.IsDead() ||
            proposal.Target.GetZDOID() != cast.Victim ||
            Time.time > proposal.Expires || !ReferenceEquals(world, ZDOMan.instance) || ZNet.instance == null)
        {
            StopCasting(ai);
            return false;
        }

        proposal.TickReached = true;
        ai.ChargeStop();
        // Turn towards the moving player without moving the fixed gate or replacing the combat target.
        CreatureNecromancerAI.HoldFacing(ai, proposal.Target.transform.position - caster.transform.position);
        proposal.Remaining -= dt;
        if (proposal.Remaining <= 0f && Time.time >= cast.Due)
        {
            Proposals.Remove(ai);
            ZPackage done = Packet(Message.ChannelDone);
            done.Write(cast.Id);
            ToServer(done);
        }
        return true;
    }

    internal static void EndAiTick(MonsterAI ai)
    {
        if (Proposals.Count == 0 || !Proposals.TryGetValue(ai, out var proposal) || proposal.Approved == null) return;
        if (!proposal.TickReached) StopCasting(ai); // Sleep, fleeing or another higher-priority AI action.
        else proposal.TickReached = false;
    }

    internal static void Forget(Character character)
    {
        if (Proposals.Count != 0 && character != null && character.GetBaseAI() is MonsterAI ai)
            StopCasting(ai);
    }

    internal static void StopCasting(MonsterAI ai)
    {
        if (Proposals.Count == 0 || !Proposals.TryGetValue(ai, out var proposal)) return;
        Proposals.Remove(ai);
        if (ZNet.instance == null || world == null || !ReferenceEquals(world, ZDOMan.instance) ||
            proposal.Expires < Time.time) return;
        ZPackage packet = Packet(Message.Cancel);
        packet.Write(proposal.Source);
        packet.Write(proposal.Sent);
        ToServer(packet);
    }

    internal static void BindPeer(ZNet net, ZNetPeer peer)
    {
        peer.m_rpc.Register<ZPackage>(Rpc, (rpc, packet) =>
        {
            if (!ReferenceEquals(ZNet.instance, net) || !peer.IsReady() || !ReferenceEquals(peer.m_rpc, rpc) ||
                !ReferenceEquals(net.IsServer() ? net.GetPeer(peer.m_uid) : net.GetServerPeer(), peer)) return;
            Receive(net.IsServer(), peer.m_uid, packet);
        });
    }

    private static ZPackage Packet(Message message)
    {
        ZPackage packet = new();
        packet.Write((byte)message);
        return packet;
    }

    private static void ToServer(ZPackage packet)
    {
        if (ZNet.instance.IsServer())
        {
            packet.SetPos(0);
            Receive(true, ZDOMan.GetSessionID(), packet);
        }
        else if (ZNet.instance.GetServerPeer() is ZNetPeer peer && peer.IsReady())
            peer.m_rpc.Invoke(Rpc, packet);
    }

    private static void Announce(Cast cast, ZPackage packet)
    {
        foreach (ZNetPeer peer in ZNet.instance.GetConnectedPeers())
        {
            if (peer.IsReady() && (peer.m_uid == cast.Owner || peer.m_uid == cast.VictimOwner ||
                (peer.m_refPos - cast.Center).sqrMagnitude <= 120f * 120f))
                peer.m_rpc.Invoke(Rpc, packet);
        }
        // Headless servers can own monsters too, even without a local HUD or VFX.
        if (Player.m_localPlayer != null || cast.Owner == ZDOMan.GetSessionID())
        {
            packet.SetPos(0);
            Receive(false, 0L, packet);
        }
    }

    // Fixed-width payloads. Direction is determined by the connection, never by a packet field.
    private static void Receive(bool server, long sender, ZPackage packet)
    {
        if (ZDOMan.instance == null || ZNet.instance == null || packet == null || packet.Size() < 1 ||
            packet.Size() > 96 || packet.GetPos() != 0) return;
        CheckWorld();
        try
        {
            switch ((Message)packet.ReadByte())
            {
                case Message.Request when server && packet.Size() == 35:
                    Request(sender, packet.ReadZDOID(), packet.ReadUShort(), packet.ReadZDOID(), packet.ReadDouble());
                    break;
                case Message.Cancel when server && packet.Size() == 21:
                    Cancel(sender, packet.ReadZDOID(), packet.ReadDouble());
                    break;
                case Message.ChannelDone when server && packet.Size() == 9:
                    ChannelDone(sender, packet.ReadLong(), Time.time);
                    break;
                case Message.Arrived when server && packet.Size() == 21:
                    Arrived(sender, packet.ReadLong(), packet.ReadVector3());
                    break;
                case Message.Begin when !server && packet.Size() == 87:
                    Begin(packet);
                    break;
                case Message.Resolve when !server && packet.Size() == 10:
                    Resolve(packet.ReadLong(), packet.ReadBool());
                    break;
                case Message.Flash when !server && packet.Size() == 41:
                    float radius = packet.ReadSingle();
                    if (!ModifierDefinition.ValidVoidcallerRadius(radius)) return;
                    BlockedUntil[packet.ReadZDOID()] = Time.time + Immunity;
                    CreatureVoidGate.Flash(packet.ReadVector3(), packet.ReadVector3(), radius);
                    break;
            }
        }
        catch (Exception e)
        {
            CreatureManagerPlugin.Log.LogDebug($"Voidcaller ignored an invalid or expired cast: {e.Message}");
        }
    }

    private static bool OwnsPlayer(long owner, ZDOID id) =>
        owner == ZDOMan.GetSessionID()
            ? Player.m_localPlayer != null && Player.m_localPlayer.GetZDOID() == id
            : ZNet.instance.GetPeer(owner) is ZNetPeer peer && peer.IsReady() && peer.m_characterID == id;

    private static bool Alive(ZDO zdo, Character prefab)
    {
        float health = zdo.GetFloat(ZDOVars.s_health, zdo.GetFloat(ZDOVars.s_maxHealth, prefab.m_health));
        return health > 0f && !float.IsInfinity(health) && !zdo.GetBool(ZDOVars.s_dead);
    }

    // A dedicated server can have only the ZDOs, with no local MonsterAI or physics scene.
    private static bool Validate(Cast cast, ZDO source, ZDO target)
    {
        if (!CanContinue(source, cast.Owner, cast.Revision) || target == null ||
            target.GetOwner() != cast.VictimOwner || !OwnsPlayer(cast.VictimOwner, cast.Victim) ||
            cast.Owner != ZDOMan.GetSessionID() && ZNet.instance.GetPeer(cast.Owner)?.IsReady() != true ||
            !WithinRange(source.GetPosition(), target.GetPosition())) return false;
        Character? monster = CreatureModifierManager.GetCharacterPrefab(source);
        Character? player = CreatureModifierManager.GetCharacterPrefab(target);
        return monster != null && !monster.IsPlayer() && monster.GetComponent<MonsterAI>() != null &&
               player is Player && Alive(source, monster) && Alive(target, player) &&
               CreatureFactionManager.IsHostileFromSynchronizedState(source, monster, target, player);
    }

    private static bool CanContinue(ZDO source, long owner, ushort revision) =>
        source != null && source.GetOwner() == owner && source.OwnerRevision == revision &&
        source.GetBool(ZDOVars.s_alert) && !source.GetBool(ZDOVars.s_dead) && !source.GetBool(ZDOVars.s_tamed) &&
        source.GetFloat(ZDOVars.s_health, 1f) > 0f;

    private static void Request(long sender, ZDOID id, ushort revision, ZDOID victim, double sent)
    {
        float now = Time.time;
        if (sender == 0 || id == ZDOID.None || victim == ZDOID.None || id == victim ||
            !(Math.Abs(ZNet.instance.GetTimeSeconds() - sent) <= 2d) ||
            Blocked(id, now) || Blocked(victim, now)) return;
        ZDO source = world!.GetZDO(id), target = world.GetZDO(victim);
        if (source == null || target == null || source.GetOwner() != sender || source.OwnerRevision != revision ||
            !CreatureModifierManager.TryGetVoidcaller(source, out float cooldown, out float delay, out float radius, out float height)) return;
        // Require replicated evidence before reserving either cooldown. A warning already in
        // progress can finish even if the qualifying hit ages out during the cast.
        if (!IsRecentAttacker(ReadAttackers(source, ZNet.GetUID()), victim, ZNet.instance.GetTime().Ticks)) return;
        foreach (Cast pending in Pending)
            if (pending.Source == id || pending.Victim == victim) return;
        // The player's synchronized origin is at the feet. Freeze it once for all viewers and both checks.
        Cast cast = new()
        {
            Sent = sent, Owner = sender, Revision = revision, Source = id, Victim = victim, VictimOwner = target.GetOwner(),
            Center = target.GetPosition(), Warning = delay, Radius = radius, Height = height, Due = now + delay
        };
        if (!Validate(cast, source, target)) return;
        cast.Id = ++serial;
        Pending.Add(cast);
        BlockedUntil[id] = cast.Due + cooldown;
        BlockedUntil[victim] = cast.Due;
        ZPackage notice = Packet(Message.Begin);
        notice.Write(cast.Id);
        notice.Write(id);
        notice.Write(sender);
        notice.Write(revision);
        notice.Write(victim);
        notice.Write(cast.Center);
        notice.Write(delay);
        notice.Write(cast.Radius);
        notice.Write(height);
        notice.Write(cooldown);
        notice.Write(ZNet.instance.GetTimeSeconds());
        notice.Write(cast.Sent);
        Announce(cast, notice);
    }

    private static void ChannelDone(long sender, long id, float now)
    {
        foreach (Cast cast in Pending)
        {
            if (cast.Id != id || cast.Owner != sender || cast.Resolved || cast.Channeled ||
                now < cast.Due - 0.25f || now > cast.Due + 1f) continue;
            cast.Channeled = true;
            return;
        }
    }

    private static void Cancel(long sender, ZDOID source, double sent)
    {
        for (int i = Pending.Count - 1; i >= 0; --i)
        {
            Cast cast = Pending[i];
            if (cast.Source != source || cast.Owner != sender || cast.Sent != sent || cast.Resolved) continue;
            Finish(i, cast, false);
            return;
        }
    }

    private static void Finish(int index, Cast cast, bool allowed)
    {
        cast.Resolved = allowed;
        ZPackage resolution = Packet(Message.Resolve);
        resolution.Write(cast.Id);
        resolution.Write(allowed);
        if (!allowed) Pending.RemoveAt(index);
        Announce(cast, resolution);
    }

    private static void Begin(ZPackage packet)
    {
        Cast cast = new()
        {
            Id = packet.ReadLong(), Source = packet.ReadZDOID(), Owner = packet.ReadLong(),
            Revision = packet.ReadUShort(), Victim = packet.ReadZDOID(), Center = packet.ReadVector3(),
            Warning = packet.ReadSingle(), Radius = packet.ReadSingle(), Height = packet.ReadSingle()
        };
        float cooldown = packet.ReadSingle();
        double sent = packet.ReadDouble();
        cast.Sent = packet.ReadDouble();
        if (cast.Id <= lastBegin || !ModifierDefinition.ValidVoidcallerCastSeconds(cast.Warning) ||
            !ModifierDefinition.ValidVoidcallerRadius(cast.Radius) ||
            !(Math.Abs(ZNet.instance.GetTimeSeconds() - sent) <= 2d)) return;
        lastBegin = cast.Id;
        cast.Due = Time.time + cast.Warning;
        if (cast.Owner == ZDOMan.GetSessionID())
        {
            foreach (Proposal proposal in Proposals.Values)
            {
                if (proposal.Source != cast.Source || proposal.Sent != cast.Sent || proposal.Approved != null ||
                    proposal.Expires < Time.time) continue;
                proposal.Approved = cast;
                proposal.Remaining = cast.Warning;
                proposal.Expires = cast.Due + 1f;
                break;
            }
        }
        // The server already reserved its own clock. Observers can skip busy candidates, too.
        if (!ZNet.instance.IsServer())
        {
            BlockedUntil[cast.Source] = cast.Due + cooldown;
            BlockedUntil[cast.Victim] = cast.Due;
        }
        // The caster's HUD can be in view even when the victim's rune is outside the FX range.
        if (Player.m_localPlayer == null) return;
        if (CreatureModifierFx.IsVisible(cast.Center))
            cast.Rune = CreatureVoidGate.Warn(cast.Center, cast.Warning, cast.Radius);
        Warnings.Add(cast);
    }

    private static void Resolve(long id, bool allowed)
    {
        foreach (var pair in Proposals)
        {
            if (pair.Value.Approved?.Id != id) continue;
            Proposals.Remove(pair.Key);
            break;
        }
        for (int i = Warnings.Count - 1; i >= 0; --i)
        {
            Cast cast = Warnings[i];
            if (cast.Id != id) continue;
            Warnings.RemoveAt(i);
            if (cast.Rune == null) return;
            if (!allowed)
            {
                CreatureVoidGate.Cancel(cast.Rune);
                return;
            }
            Player player = Player.m_localPlayer;
            // Observers cannot tell whether the owner's final collision check will succeed.
            // Only the existing Arrived -> Flash path plays the two success effects.
            if (player == null || player.GetZDOID() != cast.Victim || !player.IsOwner())
            {
                CreatureModifierFx.Remove(cast.Rune);
                return;
            }
            if (!TryPull(cast, player, out Vector3 exit))
            {
                CreatureVoidGate.Cancel(cast.Rune);
                return;
            }
            CreatureModifierFx.Remove(cast.Rune);
            BlockedUntil[cast.Victim] = Time.time + Immunity;
            ZPackage receipt = Packet(Message.Arrived);
            receipt.Write(id);
            receipt.Write(exit);
            ToServer(receipt);
            return;
        }
    }

    private static bool MatchesGate(ZDO source, Cast cast) =>
        CreatureModifierManager.TryGetVoidcaller(source, out _, out _, out float radius, out float height) &&
        radius == cast.Radius && height == cast.Height;

    private static bool TryPull(Cast cast, Player player, out Vector3 exit)
    {
        exit = default;
        if (!Available(player) || Time.time < cast.Due - 0.25f || Time.time > cast.Due + 1f ||
            !InCircle(player.transform.position, cast.Center, cast.Radius) ||
            !player.CanMove() || player.InDodge() || player.InLiquid() || player.AboveOrInLava() ||
            player.GetStandingOnShip() != null || CinematicsManager.IsPlaying()) return false;
        ZDO source = world!.GetZDO(cast.Source);
        return CanContinue(source, cast.Owner, cast.Revision) && MatchesGate(source, cast) &&
               CreatureModifierManager.TryFindCharacter(cast.Source, out Character caster) &&
               CanCast(caster) && caster.isActiveAndEnabled && !caster.IsDead() && BaseAI.IsEnemy(caster, player) &&
               WithinRange(caster.transform.position, player.transform.position) &&
               CanSeeForGate(caster, caster.GetBaseAI(), player) && CreatureVoidGate.TryMove(player, caster, cast.Height, out exit);
    }

    private static bool ValidFlashOffset(Vector3 offset, float height, bool indoor)
    {
        // Retain the original 8 m motion allowance. A flying caster can be well above
        // the outdoor exit, whose height is measured from the landing surface.
        float minimum = indoor ? -height - 8f : height - CreatureVoidGate.OutdoorDepth - 8f;
        return HorizontalSquared(offset) <= 24f * 24f && offset.y >= minimum && offset.y <= height + 8f;
    }

    private static void Arrived(long sender, long id, Vector3 exit)
    {
        foreach (Cast cast in Pending)
        {
            if (cast.Id != id || cast.Complete || !cast.Resolved || cast.VictimOwner != sender ||
                Time.time > cast.Due + AckWindow || !OwnsPlayer(sender, cast.Victim)) continue;
            cast.Complete = true;
            BlockedUntil[cast.Victim] = Time.time + Immunity;
            // The receipt position can only affect cosmetics, and only near the approved caster.
            ZDO source = world!.GetZDO(cast.Source);
            if (source == null) return;
            Vector3 origin = source.GetPosition();
            if (!ValidFlashOffset(exit - origin, cast.Height, Character.InInterior(origin)) ||
                !CreatureNecromancerAI.SharesNavigationSpace(origin, exit)) return;
            ZPackage flash = Packet(Message.Flash);
            flash.Write(cast.Radius);
            flash.Write(cast.Victim);
            flash.Write(cast.Center);
            flash.Write(exit);
            Announce(cast, flash);
            return;
        }
    }

    internal static void Update()
    {
        if (Pending.Count == 0 && Warnings.Count == 0 && BlockedUntil.Count == 0 && Proposals.Count == 0) return;
        CheckWorld();
        if (world == null || ZNet.instance == null) return;
        float now = Time.time;
        for (int i = Pending.Count - 1; i >= 0; --i)
        {
            Cast cast = Pending[i];
            if (cast.Resolved)
            {
                if (cast.Complete || now >= cast.Due + AckWindow) Pending.RemoveAt(i);
                continue;
            }
            ZDO source = world.GetZDO(cast.Source);
            if (!CanContinue(source, cast.Owner, cast.Revision) || now > cast.Due + 1f)
            {
                Finish(i, cast, false);
                continue;
            }
            // Never race a last-tick stagger by assuming that no cancellation means success.
            if (now < cast.Due || !cast.Channeled) continue;
            ZDO target = world.GetZDO(cast.Victim);
            Finish(i, cast, Validate(cast, source, target) &&
                InCircle(target.GetPosition(), cast.Center, cast.Radius) && MatchesGate(source, cast));
        }
        for (int i = Warnings.Count - 1; i >= 0; --i)
        {
            Cast cast = Warnings[i];
            if (now < cast.Due || (now <= cast.Due + 1f && cast.Rune != null)) continue;
            if (cast.Rune != null) CreatureVoidGate.Cancel(cast.Rune);
            Warnings.RemoveAt(i);
        }
        if (now < nextPrune) return;
        nextPrune = now + 5f;
        foreach (var entry in Proposals)
            if (entry.Key == null || entry.Value.Expires <= now) OldProposals.Add(entry.Key!);
        foreach (MonsterAI ai in OldProposals) Proposals.Remove(ai);
        OldProposals.Clear();
        foreach (var entry in BlockedUntil)
            if (now >= entry.Value) Expired.Add(entry.Key);
        foreach (ZDOID key in Expired) BlockedUntil.Remove(key);
        Expired.Clear();
    }

    private static void CheckWorld()
    {
        if (ReferenceEquals(world, ZDOMan.instance) && ZNet.instance != null) return;
        Reset();
        world = ZDOMan.instance;
    }

    internal static void Reset()
    {
        foreach (Cast cast in Warnings)
            if (cast.Rune != null) CreatureModifierFx.Remove(cast.Rune);
        Proposals.Clear();
        OldProposals.Clear();
        Pending.Clear();
        Warnings.Clear();
        BlockedUntil.Clear();
        Expired.Clear();
        nextPrune = 0f;
        lastBegin = 0;
        world = null;
        CreatureVoidGate.Reset();
    }
}

// Interrupt on the AI owner. A push can decay before the next AI update, and a short
// loss of alert can disappear between two ZDO syncs.
[HarmonyPatch]
internal static class CreatureVoidcallerInterruptPatches
{
    [HarmonyPostfix, HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.SetAlerted), typeof(bool))]
    private static void OnAlertChanged(MonsterAI __instance, bool __0)
    {
        if (!__0 && !__instance.IsAlerted()) CreatureVoidcaller.StopCasting(__instance);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Character), nameof(Character.ApplyPushback), typeof(Vector3), typeof(float))]
    private static void OnPushback(Character __instance, bool __runOriginal)
    {
        if (__runOriginal && __instance.IsKnockedBack()) CreatureVoidcaller.Forget(__instance);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Character), "RPC_Stagger", typeof(long), typeof(Vector3))]
    private static void OnStagger(Character __instance, bool __runOriginal)
    {
        if (__runOriginal) CreatureVoidcaller.Forget(__instance);
    }
}
