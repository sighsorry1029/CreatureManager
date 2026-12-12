using System;
using System.Collections.Generic;
using UnityEngine;

namespace CreatureManager;

// Only reports completed teleports. No received message can move a creature or modify its cooldown.
internal static class CreatureBlinkEffects
{
    internal const string Rpc = "CreatureManager_BlinkFxPair";
    private const int PacketSize = 12 + 2 + 8 + 2 * 12;
    private const double Window = 2d;
    private static readonly Dictionary<ZDOID, double> Recent = new();
    private static readonly List<ZDOID> Expired = new();
    private static double nextSweep;
    private static ZDOMan? world;

    internal static void BindPeer(ZNet net, ZNetPeer peer)
    {
        peer.m_rpc.Register<ZPackage>(Rpc, (rpc, packet) =>
        {
            if (!ReferenceEquals(ZNet.instance, net) || !peer.IsReady() || !ReferenceEquals(peer.m_rpc, rpc) ||
                !ReferenceEquals(net.IsServer() ? net.GetPeer(peer.m_uid) : net.GetServerPeer(), peer)) return;
            Receive(net, peer.m_uid, packet);
        });
    }

    internal static void OnTeleported(ZDO source, Vector3 origin, Vector3 destination)
    {
        try
        {
            Play(source.m_uid, origin, destination);
            ZNet net = ZNet.instance;
            if (!net) return;
            var packet = new ZPackage();
            packet.Write(source.m_uid);
            packet.Write(source.OwnerRevision);
            packet.Write(net.GetTimeSeconds());
            packet.Write(origin);
            packet.Write(destination);
            if (net.IsServer()) Relay(net, 0L, packet, origin, destination);
            else if (net.GetServerPeer() is ZNetPeer server && server.IsReady()) server.m_rpc.Invoke(Rpc, packet);
        }
        catch (Exception e)
        {
            CreatureManagerPlugin.Log.LogWarning($"Failed to send Blink effects: {e.Message}");
        }
    }

    private static void Receive(ZNet net, long sender, ZPackage packet)
    {
        ZDOMan scene = ZDOMan.instance;
        if (scene == null || sender == 0L || packet == null || packet.GetPos() != 0 || packet.Size() != PacketSize) return;
        try
        {
            ZDOID id = packet.ReadZDOID();
            ushort revision = packet.ReadUShort();
            double sent = packet.ReadDouble();
            Vector3 origin = packet.ReadVector3(), destination = packet.ReadVector3();
            double now = net.GetTimeSeconds();
            if (id == ZDOID.None || !(Math.Abs(now - sent) <= Window)) return;
            if (!ReferenceEquals(world, scene))
            {
                Reset();
                world = scene;
            }
            if (net.IsServer())
            {
                ZDO source = scene.GetZDO(id);
                if (source == null || source.GetOwner() != sender || source.OwnerRevision != revision ||
                    !CreatureModifierManager.CanRelayBlink(source, origin, destination)) return;
            }
            // A viewer may have loaded only one end of a blink and have no local source yet.
            if (!Accept(id, sent, now)) return;
            if (net.IsServer()) Relay(net, sender, packet, origin, destination);
            Play(id, origin, destination);
        }
        catch (Exception e)
        {
            CreatureManagerPlugin.Log.LogWarning($"Failed to relay Blink effects: {e.Message}");
        }
    }

    private static bool Accept(ZDOID id, double sent, double now)
    {
        if (now >= nextSweep)
        {
            foreach (var item in Recent)
                if (item.Value < now - Window) Expired.Add(item.Key);
            foreach (ZDOID key in Expired) Recent.Remove(key);
            Expired.Clear();
            nextSweep = now + Window;
        }
        // Do not impose a new gameplay cooldown. Bound repeated visual requests for the same source.
        if (Recent.TryGetValue(id, out double last) && sent - last < .05d) return false;
        Recent[id] = sent;
        return true;
    }

    private static void Relay(ZNet net, long owner, ZPackage packet, Vector3 origin, Vector3 destination)
    {
        packet.SetPos(0);
        foreach (ZNetPeer peer in net.GetConnectedPeers())
        {
            // Allow for delayed peer position updates. Playback checks each end separately at 100 m.
            if (peer.IsReady() && peer.m_uid != owner &&
                ((peer.m_refPos - origin).sqrMagnitude <= 120f * 120f ||
                 (peer.m_refPos - destination).sqrMagnitude <= 120f * 120f))
                peer.m_rpc.Invoke(Rpc, packet);
        }
    }

    private static void Play(ZDOID id, Vector3 origin, Vector3 destination)
    {
        bool showOut = CreatureModifierFx.IsVisible(origin);
        bool showIn = CreatureModifierFx.IsVisible(destination);
        if (!showOut && !showIn) return;

        // The same pair can arrive before the character. Keep both ends playable at human scale.
        Vector3 offset = Vector3.up * .95f;
        Vector3 radii = new(.74f, 1.11f, .74f);
        CapsuleCollider? capsule = CreatureModifierManager.TryFindCharacter(id, out Character character)
            ? character.GetCollider() : null;
        if (capsule != null && CreatureModifierManager.TryGetBlinkCapsule(capsule, Vector3.zero, capsule.transform.rotation,
                out Vector3 a, out Vector3 b, out float radius))
        {
            // Work in local offsets rather than relying on physics bounds just after teleportation.
            Vector3 half = (b - a) * .5f;
            float width = Mathf.Clamp(radius + Mathf.Sqrt(half.x*half.x + half.z*half.z) + .19f, .65f, 5f);
            float height = Mathf.Clamp(radius + Mathf.Abs(half.y) + .16f, .65f, 6f);
            radii = new Vector3(width, height, width);
            offset = Vector3.ClampMagnitude((a + b) * .5f, 6f);
        }
        if (showOut) CreatureModifierFx.Play(CreatureModifierFx.Stage.BlinkOut, origin + offset, Quaternion.identity, .84f, radii);
        if (showIn) CreatureModifierFx.Play(CreatureModifierFx.Stage.BlinkIn, destination + offset, Quaternion.identity, .84f, radii);
    }

    internal static void Reset()
    {
        world = null;
        nextSweep = 0;
        Recent.Clear();
        Expired.Clear();
    }
}
