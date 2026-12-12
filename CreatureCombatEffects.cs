using System;
using System.Collections.Generic;
using UnityEngine;
using Stage = CreatureManager.CreatureModifierFx.Stage;
using Mask = CreatureManager.CreatureModifierManager.ModifierMask;

namespace CreatureManager;

// Owner-driven bursts and server confirmations share this message. Vortex and Reflection already
// have server-validated hit events. No effect message ever applies stats, health or scale.
internal static class CreatureCombatEffects
{
    private const string Rpc = "CreatureManager_CombatBurst1";
    private const int PacketSize = 1 + 12 + 2 + 8 + 12;
    private const double Window = 2d;
    private static readonly Dictionary<(ZDOID, Stage), (double Sent, double Received)> Recent = new();
    private static readonly List<(ZDOID, Stage)> Expired = new();
    private static double nextSweep;

    internal static void Reset()
    {
        Recent.Clear();
        Expired.Clear();
        nextSweep = 0;
    }

    private static bool Accept(ZDOID id, Stage kind, double sent, double now, bool relaying = false)
    {
        if (id == ZDOID.None || !(Math.Abs(now - sent) <= Window)) return false;
        // A delayed windup is misleading after the swing.
        if (kind == Stage.Undodgeable && Math.Abs(now - sent) > .4d) return false;
        if (now >= nextSweep)
        {
            foreach (var entry in Recent)
                if (entry.Value.Sent < now - Window) Expired.Add(entry.Key);
            foreach (var key in Expired) Recent.Remove(key);
            Expired.Clear();
            nextSweep = now + Window;
        }
        double interval = kind switch
        {
            Stage.Reflection or Stage.Vortex => .15d,
            Stage.Reaping or Stage.Undodgeable => .25d,
            Stage.Unflinching or Stage.Parry or Stage.Juggernaut => .35d,
            Stage.Regenerating => 1.8d,
            Stage.Vampiric => .30d,
            _ => 0d
        };
        if (Recent.TryGetValue((id, kind), out var previous))
        {
            if (sent <= previous.Sent || sent < previous.Sent + interval) return false;
            // Client timestamps cannot bypass the relay limit, including zero-cooldown Deathward.
            if (relaying && now < previous.Received + .05d) return false;
        }
        Recent[(id, kind)] = (sent, now);
        return true;
    }

    internal static void BindPeer(ZNet net, ZNetPeer peer)
    {
        peer.m_rpc.Register<ZPackage>(Rpc, (rpc, packet) =>
        {
            if (!ReferenceEquals(ZNet.instance, net) || !peer.IsReady() || !ReferenceEquals(peer.m_rpc, rpc) ||
                !ReferenceEquals(net.IsServer() ? net.GetPeer(peer.m_uid) : net.GetServerPeer(), peer)) return;
            Receive(net, peer.m_uid, packet);
        });
    }

    internal static void EmitOwned(Stage kind, ZDO source, Vector3 position)
    {
        if (source != null && source.IsOwner()) Emit(kind, source.m_uid, source.OwnerRevision, position);
    }

    internal static void EmitServer(Stage kind, ZDOID source, Vector3 position)
    {
        // An Omen corpse may have been removed before the kill credit is settled.
        if (ZNet.instance != null && ZNet.instance.IsServer()) Emit(kind, source, 0, position);
    }

    internal static void EmitParry(Humanoid blocker, Character attacker)
    {
        if (blocker is Player && blocker.m_nview && blocker.m_nview.IsValid() && blocker.m_nview.IsOwner() &&
            CreatureModifierManager.TryGetZdo(attacker, out var source))
            Emit(Stage.Parry, source.m_uid, source.OwnerRevision, attacker.GetCenterPoint());
    }

    private static void Emit(Stage kind, ZDOID id, ushort revision, Vector3 position)
    {
        try
        {
            ZNet net = ZNet.instance;
            if (net == null || !CreatureModifierManager.IsFinite(position)) return;
            double now = net.GetTimeSeconds();
            if (!Accept(id, kind, now, now)) return;
            // A local renderer or missing shader must not interrupt delivery to observers.
            if (net.IsServer() && net.GetConnectedPeers().Count == 0)
            {
                Render(kind, id, position, default);
                return;
            }
            var packet = new ZPackage();
            packet.Write((byte)kind);
            packet.Write(id);
            packet.Write(revision);
            packet.Write(now);
            packet.Write(position);
            if (net.IsServer()) Relay(net, 0L, packet, position);
            else if (net.GetServerPeer() is ZNetPeer server && server.IsReady()) server.m_rpc.Invoke(Rpc, packet);
            Render(kind, id, position, default);
        }
        catch (Exception e) { CreatureManagerPlugin.Log.LogWarning($"Cannot send {kind} burst: {e.Message}"); }
    }

    private static void Receive(ZNet net, long sender, ZPackage packet)
    {
        if (sender == 0 || packet == null || packet.GetPos() != 0 || packet.Size() != PacketSize || ZDOMan.instance == null) return;
        try
        {
            Stage kind = (Stage)packet.ReadByte();
            Mask required = kind switch
            {
                Stage.Undodgeable => Mask.Undodgeable,
                Stage.Regenerating => Mask.Regenerating,
                Stage.Unflinching or Stage.Parry => Mask.Unflinching,
                Stage.Deathward => Mask.Deathward,
                Stage.Reaping => Mask.Reaping,
                Stage.Vampiric => Mask.Vampiric,
                _ => Mask.None
            };
            // BindPeer accepts only the connected server on clients. Never accept a client's
            // claim of a successful summon or knockback, even if it owns the attacker.
            if (required == Mask.None && (net.IsServer() || kind is not (Stage.Juggernaut or Stage.Omen))) return;
            ZDOID id = packet.ReadZDOID();
            ushort revision = packet.ReadUShort();
            double sent = packet.ReadDouble();
            Vector3 position = packet.ReadVector3();
            if (id == ZDOID.None || !CreatureModifierManager.IsFinite(position)) return;
            if (net.IsServer())
            {
                ZDO source = ZDOMan.instance.GetZDO(id);
                if (source == null || source.OwnerRevision != revision ||
                    !CreatureModifierManager.HasModifier(source, required) ||
                    !((position - source.GetPosition()).sqrMagnitude <= 20f * 20f)) return;
                if (kind == Stage.Parry)
                {
                    // Perfect blocks are resolved on the defender, not the attacker's owner.
                    ZNetPeer peer = net.GetPeer(sender);
                    if (peer == null || peer.m_characterID == ZDOID.None) return;
                    ZDO defender = ZDOMan.instance.GetZDO(peer.m_characterID);
                    // Projectiles can be parried outside melee range.
                    if (defender == null || defender.GetOwner() != sender ||
                        !((defender.GetPosition() - source.GetPosition()).sqrMagnitude <= 100f * 100f)) return;
                }
                else if (source.GetOwner() != sender) return;
            }
            if (!Accept(id, kind, sent, net.GetTimeSeconds(), net.IsServer())) return;
            if (net.IsServer()) Relay(net, sender, packet, position);
            Render(kind, id, position, default);
        }
        catch (Exception e) { CreatureManagerPlugin.Log.LogWarning($"Cannot relay combat burst: {e.Message}"); }
    }

    private static void Relay(ZNet net, long owner, ZPackage packet, Vector3 position)
    {
        packet.SetPos(0);
        foreach (ZNetPeer peer in net.GetConnectedPeers())
            if (peer.IsReady() && peer.m_uid != owner && (peer.m_refPos - position).sqrMagnitude <= 120f * 120f)
                peer.m_rpc.Invoke(Rpc, packet);
    }

    internal static void Show(Stage kind, ZDOID id, Vector3 position, Vector3 direction = default)
    {
        try
        {
            if (!CreatureModifierFx.IsVisible(position)) return;
            double now = ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : Time.time;
            if (id == ZDOID.None || Accept(id, kind, now, now)) Render(kind, id, position, direction);
        }
        catch (Exception e) { CreatureManagerPlugin.Log.LogWarning($"Cannot display {kind} burst: {e.Message}"); }
    }

    private static Vector3 ReflectionOrigin(Collider? body, Vector3 contact, Vector3 towardAttacker)
    {
        // Trace back to the contact on this collider only. A surface hit stays put,
        // while a buried point (or the fallback center) emerges on the attacker's side.
        if (body != null && body.enabled)
        {
            Bounds bounds = body.bounds;
            float reach = Vector3.Dot(bounds.center - contact, towardAttacker) + bounds.extents.magnitude + .1f;
            if (reach > 0f && body.Raycast(new Ray(contact + towardAttacker * reach, -towardAttacker),
                    out RaycastHit surface, reach))
                contact = surface.point;
        }
        return contact + towardAttacker * .1f;
    }

    private static void Render(Stage kind, ZDOID id, Vector3 position, Vector3 direction)
    {
        if (!CreatureModifierFx.IsVisible(position)) return;
        bool found = CreatureModifierManager.TryFindCharacter(id, out Character character);
        if (kind > Stage.Vampiric)
        {
            CreatureSignalFx.Burst(kind, position, found ? character : null);
            return;
        }
        var shape = found && kind != Stage.Vortex ? character.GetCollider() : null;
        Vector3 radii = Vector3.one;
        Quaternion rotation = Quaternion.identity;
        if (kind is Stage.Vortex or Stage.Reflection)
        {
            if (kind == Stage.Vortex && found) direction = position - character.GetCenterPoint();
            if (direction.sqrMagnitude < .001f || !CreatureModifierManager.IsFinite(direction))
                direction = Player.m_localPlayer.GetCenterPoint() - position;
            if (direction.sqrMagnitude > .001f)
            {
                var normal = direction.normalized;
                rotation = Quaternion.FromToRotation(Vector3.up, normal);
                if (kind == Stage.Reflection)
                    position = ReflectionOrigin(shape, position, normal);
            }
        }
        else if (shape != null)
        {
            Vector3 half = shape.bounds.extents;
            float width = Mathf.Clamp(Mathf.Max(half.x, half.z) + .29f, .76f, 5f);
            radii = new Vector3(width, Mathf.Clamp(half.y + .18f, .82f, 6f), width);
        }
        // The baked mono clip sets the lifetime of each one-shot.
        CreatureModifierFx.Play(kind, position, rotation, 0f, radii);
    }
}
