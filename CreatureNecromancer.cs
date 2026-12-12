using System;
using System.Collections.Generic;
using UnityEngine;

namespace CreatureManager;

internal static class CreatureNecromancer
{
    internal const float Radius = 32f;
    private const float CorpseLifetime = 60f;
    private static readonly int RaisesKey = "CreatureManager_NecromancerRaisedCorpses".GetStableHashCode();
    // ZPackage.Write(ZDOID) writes the creator (Int64) and serial (UInt32).
    private const int CorpseIdBytes = sizeof(long) + sizeof(uint);
    private const string ChannelEndKey = "CreatureManager_NecromancerChannelEnd";
    private const string ChannelPointKey = "CreatureManager_NecromancerChannelPoint";
    private const string ChannelRevisionKey = "CreatureManager_NecromancerChannelOwnerRevision";
    // Only actual Necromancers are visited on death and on presentation updates.
    private static readonly Dictionary<MonsterAI, Caster> Casters = new();
    internal static bool HasCasters => Casters.Count != 0 && CreatureNecromancerAI.IsAvailable;

    private sealed class Caster
    {
        internal readonly Character Character;
        internal readonly ZNetView View;
        internal readonly ZDO Zdo;
        internal readonly List<Corpse> Waiting = new();
        internal Corpse? Active;
        internal ushort Revision;

        internal Caster(Character character, ZNetView view)
        {
            Character = character;
            View = view;
            Zdo = view.GetZDO();
            Revision = Zdo.OwnerRevision;
        }
    }

    private sealed class Corpse
    {
        internal ZDOID Id;
        internal int Prefab;
        internal int Level;
        internal Vector3 Position;
        internal string Modifiers = "";
        internal Character.Faction Faction;
        internal float Expires;
    }

    internal static void Track(Character character, bool present)
    {
        if (!present && Casters.Count == 0) return;
        if (!(character.GetBaseAI() is MonsterAI ai)) return;
        if (!present || character.IsDead() || character.IsTamed())
        {
            Forget(character);
            return;
        }
        if (!Casters.ContainsKey(ai) && character.TryGetComponent(out ZNetView view) && view.IsValid())
        {
            var caster = new Caster(character, view);
            if (view.IsOwner() && caster.Zdo.GetLong(ChannelEndKey) != 0L) caster.Zdo.Set(ChannelEndKey, 0L);
            Casters.Add(ai, caster);
        }
    }

    internal static List<ZDOID> GetNearbyCasters(Character victim)
    {
        var ids = new List<ZDOID>();
        if (!HasCasters) return ids;
        Vector3 position = victim.transform.position;
        foreach (var caster in Casters.Values)
        {
            Character ch = caster.Character;
            if (!ch || !ch.isActiveAndEnabled || !caster.View || !caster.View.IsValid() ||
                ch == victim || ch.IsDead() || !InRange(ch.transform.position, position) ||
                !CreatureModifierManager.TryGetNecromancerSettings(ch, out _, out int limit) ||
                !HasRemainingRaises(caster.Zdo, limit) || BaseAI.IsEnemy(ch, victim)) continue;
            ids.Add(caster.Zdo.m_uid);
        }
        return ids;
    }

    internal static bool WithinRadius(Vector3 offset) => offset.sqrMagnitude <= Radius * Radius;

    private static bool InRange(Vector3 from, Vector3 to) =>
        WithinRadius(from - to) && CreatureNecromancerAI.SharesNavigationSpace(from, to);

    // Only called for a server-approved death, on the peer that currently owns this caster.
    internal static void Offer(ZDOID casterId, ZDOID corpseId, int prefabHash, int level, Vector3 pos,
        string modifiers, Character.Faction faction)
    {
        if (!CreatureNecromancerAI.IsAvailable || corpseId == ZDOID.None || casterId == corpseId || !ZNetScene.instance) return;
        GameObject obj = ZNetScene.instance.FindInstance(casterId);
        if (!obj || !obj.TryGetComponent(out MonsterAI ai) || !obj.TryGetComponent(out Character ch) ||
            !CreatureModifierManager.TryGetNecromancerSettings(ch, out _, out int limit)) return;
        Track(ch, true);
        if (!Casters.TryGetValue(ai, out Caster caster) || !Owns(caster) ||
            !CanRaise(caster.Zdo.GetByteArray(RaisesKey), corpseId, limit) || !InRange(ch.transform.position, pos)) return;
        CheckOwner(caster);
        if (caster.Active?.Id == corpseId) return;
        float now = Time.time;
        for (int i = caster.Waiting.Count - 1; i >= 0; --i)
        {
            if (caster.Waiting[i].Expires <= now) caster.Waiting.RemoveAt(i);
            else if (caster.Waiting[i].Id == corpseId) return;
        }
        caster.Waiting.Add(new Corpse { Id = corpseId, Prefab = prefabHash, Level = level, Position = pos,
            Modifiers = modifiers, Faction = faction, Expires = now + CorpseLifetime });
    }

    private static bool Owns(Caster caster) =>
        caster.Character && caster.View && caster.View.IsValid() && caster.View.IsOwner() &&
        ReferenceEquals(caster.View.GetZDO(), caster.Zdo);

    private static void CheckOwner(Caster caster)
    {
        if (caster.Revision == caster.Zdo.OwnerRevision) return;
        caster.Waiting.Clear();
        caster.Active = null;
        caster.Revision = caster.Zdo.OwnerRevision;
        CreatureNecromancerAI.Forget(caster.Character);
    }

    internal static bool TryGetRitual(MonsterAI ai, out Vector3 point, out float duration)
    {
        point = default;
        duration = 0f;
        if (Casters.Count == 0 || !Casters.TryGetValue(ai, out Caster caster) ||
            (caster.Active == null && caster.Waiting.Count == 0)) return false;
        CheckOwner(caster);
        // Leave new offers queued and let the custom strike run via the ordinary AI tick.
        // Returning true here would suppress IdleMovement and cut off its attack driver.
        if (caster.Active == null && CreatureCombatApi.CustomAttackActive(caster.Character)) return false;
        if (!Owns(caster) || caster.Character.IsDead() ||
            !CreatureModifierManager.TryGetNecromancerSettings(caster.Character, out duration, out int limit) ||
            !HasRemainingRaises(caster.Zdo, limit))
        {
            caster.Waiting.Clear();
            Cancel(ai);
            return false;
        }
        if (caster.Active == null)
        {
            Vector3 from = caster.Character.transform.position;
            float now = Time.time;
            float nearest = float.PositiveInfinity;
            for (int i = caster.Waiting.Count - 1; i >= 0; --i)
            {
                Corpse corpse = caster.Waiting[i];
                if (corpse.Expires <= now || !InRange(from, corpse.Position))
                {
                    caster.Waiting.RemoveAt(i);
                    continue;
                }
                float dist = (from - corpse.Position).sqrMagnitude;
                if (dist <= nearest) { nearest = dist; caster.Active = corpse; }
            }
            if (caster.Active == null) return false;
            caster.Waiting.Remove(caster.Active);
        }
        point = caster.Active.Position;
        return true;
    }

    internal static void SetChanneling(MonsterAI ai, bool active)
    {
        if (!Casters.TryGetValue(ai, out Caster caster) || !Owns(caster)) return;
        if (active && caster.Active != null && ZNet.instance &&
            CreatureModifierManager.TryGetNecromancerSettings(caster.Character, out float seconds, out _))
        {
            caster.Zdo.Set(ChannelPointKey, caster.Active.Position);
            caster.Zdo.Set(ChannelRevisionKey, (int)caster.Revision);
            long now = ZNet.instance.GetTime().Ticks;
            // Extra time covers network/fixed-step jitter. Cancellation and completion clear the lease early.
            double ticks = ((double)seconds + 2d) * TimeSpan.TicksPerSecond;
            long until = ticks >= long.MaxValue - now ? long.MaxValue : now + (long)ticks;
            caster.Zdo.Set(ChannelEndKey, until);
            CreatureNecromancerVisual.Update(caster.Character, until, now, caster.Active.Position);
        }
        else
        {
            if (caster.Zdo.GetLong(ChannelEndKey) != 0L) caster.Zdo.Set(ChannelEndKey, 0L);
            CreatureNecromancerVisual.Forget(caster.Character);
        }
    }

    internal static void Cancel(MonsterAI ai)
    {
        if (!Casters.TryGetValue(ai, out Caster caster)) return;
        SetChanneling(ai, false);
        caster.Active = null;
    }

    internal static void Finish(MonsterAI ai)
    {
        if (!Casters.TryGetValue(ai, out Caster caster) || caster.Active == null) return;
        Corpse corpse = caster.Active;
        Cancel(ai); // Release the selected offer before invoking the Unity spawn callbacks.
        if (!Owns(caster) || caster.Revision != caster.Zdo.OwnerRevision || caster.Character.IsDead() ||
            !CreatureModifierManager.TryGetNecromancerSettings(caster.Character, out _, out int limit)) return;
        byte[]? history = caster.Zdo.GetByteArray(RaisesKey);
        if (!CanRaise(history, corpse.Id, limit)) return;
        byte[] committed = AppendCorpse(history, corpse.Id);
        if (CreatureNecromancerSpawn.TryRaise(corpse.Prefab, corpse.Level, corpse.Position, corpse.Modifiers, corpse.Faction))
            caster.Zdo.Set(RaisesKey, committed);
    }

    internal static bool HasRemainingRaises(ZDO caster, int limit) => HasCapacity(caster.GetByteArray(RaisesKey), limit);

    private static bool HasCapacity(byte[]? history, int limit)
    {
        int size = history?.Length ?? 0;
        return size % CorpseIdBytes == 0 && size / CorpseIdBytes < limit;
    }

    internal static void InheritRaiseHistory(ZDO source, ZDO grown)
    {
        byte[]? history = source.GetByteArray(RaisesKey);
        if (history != null) grown.Set(RaisesKey, history);
    }

    private static bool CanRaise(byte[]? history, ZDOID corpse, int limit)
    {
        if (corpse == ZDOID.None || !HasCapacity(history, limit)) return false;
        if (history == null) return true;
        var reader = new ZPackage(history);
        while (reader.GetPos() < reader.Size())
            if (reader.ReadZDOID() == corpse) return false;
        return true;
    }

    private static byte[] AppendCorpse(byte[]? history, ZDOID corpse)
    {
        var writer = history == null ? new ZPackage() : new ZPackage(history);
        writer.SetPos(writer.Size());
        writer.Write(corpse);
        return writer.GetArray();
    }

    internal static void UpdatePresentation()
    {
        if (Casters.Count == 0 || !ZNet.instance || !Player.m_localPlayer) return;
        long now = ZNet.instance.GetTime().Ticks;
        foreach (Caster caster in Casters.Values)
        {
            if (!caster.Character || !caster.View || !caster.View.IsValid()) continue;
            long until = caster.Zdo.GetLong(ChannelEndKey);
            bool active = until > now &&
                caster.Zdo.GetInt(ChannelRevisionKey, -1) == caster.Zdo.OwnerRevision;
            CreatureNecromancerVisual.Update(caster.Character, active ? until : 0L, now,
                active ? caster.Zdo.GetVec3(ChannelPointKey, caster.Character.transform.position) : default);
        }
    }

    internal static void Forget(Character character)
    {
        if (Casters.Count == 0 || !(character.GetBaseAI() is MonsterAI ai) || !Casters.ContainsKey(ai)) return;
        Cancel(ai);
        Casters.Remove(ai);
        CreatureNecromancerAI.Forget(character);
        CreatureNecromancerVisual.Forget(character);
    }

    internal static void Reset()
    {
        Casters.Clear();
        CreatureNecromancerAI.Reset();
        CreatureNecromancerVisual.Reset();
        CreatureNecromancerDeaths.Reset();
    }
}
