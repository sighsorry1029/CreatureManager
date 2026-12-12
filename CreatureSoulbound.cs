using System;
using System.Collections.Generic;
using UnityEngine;
using Mask = CreatureManager.CreatureModifierManager.ModifierMask;

namespace CreatureManager;

// Only the holder's owner may change links. The slots and deadline survive ownership
// transfers, but are never copied into a split creature or a Necromancer snapshot.
internal sealed class CreatureSoulbound : MonoBehaviour
{
    internal const string RadiusKey = "CreatureManager_SoulboundRadius";
    internal const string LimitKey = "CreatureManager_SoulboundLimit";
    internal const string CooldownKey = "CreatureManager_SoulboundCooldown";
    internal const float DefaultRadius = 24f, DefaultCooldown = 10f;
    internal const int DefaultLimit = 3;
    private const int MaxLinks = 8;
    private static readonly int ReadyKey = "CreatureManager_SoulboundReady".GetStableHashCode();
    private static readonly int PulseKey = "CreatureManager_SoulboundPulse".GetStableHashCode();
    private static readonly KeyValuePair<int, int>[] Slots = new KeyValuePair<int, int>[MaxLinks];
    private static readonly Dictionary<int, CreatureSoulbound> Active = new();
    private static Collider[] nearby = new Collider[64];
    private static int walls;

    private readonly Character?[] allies = new Character?[MaxLinks];
    private Character holder = null!;
    private int id;
    private float nextPoll, nextSight;
    private long lastPulse;
    private bool wasOwner;
    private bool waitingForAlly;
    private CreatureSoulThread? visual;

    static CreatureSoulbound()
    {
        for (int i = 0; i < Slots.Length; i++)
            Slots[i] = ZDO.GetHashZDOID("CreatureManager_SoulLink" + i);
    }

    internal static bool CanBind(Character creature) =>
        creature && !creature.IsPlayer() && !creature.IsTamed() && creature.GetBaseAI() is MonsterAI;

    internal static bool IsCombatHit(HitData hit) =>
        hit.m_hitType is HitData.HitType.EnemyHit or HitData.HitType.PlayerHit or
            HitData.HitType.Turret or HitData.HitType.Catapult ||
        (hit.m_hitType == HitData.HitType.Undefined && hit.HaveAttacker());

    internal static void Track(Character character, bool enabled)
    {
        int key = character.GetInstanceID();
        if (!enabled || character.IsDead())
        {
            Forget(key);
            return;
        }
        if (Active.TryGetValue(key, out var current) && current && current.holder == character) return;
        var state = character.gameObject.AddComponent<CreatureSoulbound>();
        state.id = key;
        state.holder = character;
        Active[key] = state;
    }

    internal static void Forget(int key)
    {
        if (!Active.TryGetValue(key, out var state)) return;
        Active.Remove(key);
        if (!state) return;
        state.enabled = false;
        Destroy(state);
    }

    internal static void Reset()
    {
        foreach (var state in Active.Values)
        {
            if (!state) continue;
            state.enabled = false;
            Destroy(state);
        }
        Active.Clear();
        CreatureSoulThread.ClearAssets();
    }

    internal static void ClearLinks(ZDO zdo)
    {
        if (zdo.GetLong(ReadyKey) == 0L) return;
        foreach (var slot in Slots)
            if (zdo.GetZDOID(slot) != ZDOID.None) zdo.Set(slot, ZDOID.None);
        zdo.Set(ReadyKey, 0L);
        if (zdo.GetLong(PulseKey) != 0L) zdo.Set(PulseKey, 0L);
    }

    private void OnDisable()
    {
        ClearLocal();
        nextPoll = 0f;
    }

    private void ClearLocal()
    {
        visual?.Dispose();
        visual = null;
        Array.Clear(allies, 0, allies.Length);
        nextSight = 0f;
        wasOwner = false;
    }

    private void OnDestroy()
    {
        if (Active.TryGetValue(id, out var state) && ReferenceEquals(state, this)) Active.Remove(id);
    }

    internal static bool Absorb(Character target)
    {
        if (Active.Count == 0 || !target || !Active.TryGetValue(target.GetInstanceID(), out var state) ||
            !state || !state.isActiveAndEnabled || state.holder != target || !ZNet.instance ||
            !CreatureModifierManager.TryGetZdo(target, out var zdo) || !target.IsOwner()) return false;

        // A hit can sever the last invalid thread, but never searches for a replacement.
        long now = ZNet.instance.GetTime().Ticks;
        if (!state.Refresh(zdo, now, owner: true, search: false)) return false;
        long pulse = zdo.GetLong(PulseKey);
        if (pulse == 0 || now - pulse >= TimeSpan.TicksPerSecond / 2)
            zdo.Set(PulseKey, now);
        return true;
    }

    private void LateUpdate()
    {
        if (Time.time >= nextPoll)
        {
            nextPoll = Time.time + 0.5f;
            if (!holder || !holder.isActiveAndEnabled || holder.IsDead() || !ZNet.instance ||
                !CreatureModifierManager.TryGetZdo(holder, out var zdo))
            {
                ClearLocal();
                return;
            }

            long now = ZNet.instance.GetTime().Ticks;
            bool linked = Refresh(zdo, now, holder.IsOwner(), search: true);
            bool visible = !ZNet.instance.IsDedicated() && CreatureModifierFx.IsVisible(holder.transform.position);
            long pulse = zdo.GetLong(PulseKey);
            if (!visible || waitingForAlly)
            {
                visual?.Dispose();
                visual = null;
            }
            else
            {
                if (linked && visual == null) visual = CreatureSoulThread.Create(holder);
                visual?.Sync(allies, linked, pulse != lastPulse && pulse > 0 && Math.Abs(now - pulse) < TimeSpan.TicksPerSecond);
            }
            lastPulse = pulse;
        }

        if (visual != null && !visual.Draw())
        {
            visual.Dispose();
            visual = null;
        }
    }

    private bool Refresh(ZDO zdo, long now, bool owner, bool search)
    {
        bool active = CreatureModifierManager.HasModifier(zdo, Mask.Soulbound) &&
            CreatureLevelManager.AllowsModifierEffects(holder) && !CreatureLevelManager.IsFrozenKingPhaseTwo(zdo) &&
            CanBind(holder) && !holder.IsDead() && holder.GetHealth() > 0f;
        if (owner) active &= holder.GetBaseAI() is MonsterAI ai && ai.IsAlerted();
        float radius = Mathf.Min(64f, zdo.GetFloat(RadiusKey, DefaultRadius));
        int limit = Mathf.Clamp(zdo.GetInt(LimitKey, DefaultLimit), 1, MaxLinks);
        bool checkSight = owner && (!wasOwner || Time.time >= nextSight);
        wasOwner = owner;
        if (checkSight) nextSight = Time.time + 1f;

        int count = 0;
        int previousCount = 0;
        if (limit < allies.Length) Array.Clear(allies, limit, allies.Length - limit);
        for (int i = 0; i < limit; i++)
        {
            ZDOID link = zdo.GetZDOID(Slots[i]);
            Character? ally = allies[i];
            allies[i] = null;
            if (link == ZDOID.None) continue;
            previousCount++;
            if (!ally || ally!.GetZDOID() != link) CreatureModifierManager.TryFindCharacter(link, out ally);
            if (active && ally && (!owner || Eligible(ally!, radius, checkSight)))
            {
                allies[i] = ally;
                count++;
            }
            else if (owner)
            {
                // Removing the backing keys alone would not advance the ZDO data revision.
                zdo.Set(Slots[i], ZDOID.None);
            }
        }

        // A distant observer may have the holder but none of the anchors loaded.
        // Losing local visibility is not a ward break and must not play its cue.
        waitingForAlly = !owner && previousCount > 0 && count == 0;
        if (!owner || count >= limit) return count > 0;

        var plan = PlanLinkSearch(previousCount, count, limit, active && search, now, zdo.GetLong(ReadyKey));
        if (plan.startCooldown)
        {
            float cooldown = Mathf.Clamp(zdo.GetFloat(CooldownKey, DefaultCooldown), 1f, 3600f);
            zdo.Set(ReadyKey, now + (long)(cooldown * TimeSpan.TicksPerSecond));
        }
        if (plan.maxNewLinks > 0)
            count += AddLinks(zdo, radius, limit, plan.maxNewLinks);
        return count > 0;
    }

    private static (int maxNewLinks, bool startCooldown) PlanLinkSearch(int previousCount, int count, int limit,
        bool canSearch, long now, long readyAt)
    {
        // Start the recovery window when a full ward first loses a link or its last link breaks.
        if (count < previousCount && (previousCount == limit || count == 0)) return (0, true);
        if (!canSearch || count >= limit || now < readyAt) return (0, false);
        // A zero deadline marks a holder that has never searched, even across ownership changes.
        return (readyAt == 0L ? limit - count : 1, true);
    }

    private int AddLinks(ZDO zdo, float radius, int limit, int maxNewLinks)
    {
        Vector3 origin = holder.transform.position;
        int found;
        while ((found = Physics.OverlapSphereNonAlloc(origin, radius, nearby,
                   CreatureModifierManager.GetCharacterLayerMask(), QueryTriggerInteraction.Ignore)) == nearby.Length)
            nearby = new Collider[checked(nearby.Length * 2)];

        int added = 0;
        try
        {
            for (int n = 0; n < found && added < maxNewLinks; n++)
            {
                Character ally = nearby[n].GetComponentInParent<Character>();
                if (!ally || Array.IndexOf(allies, ally) >= 0 || !Eligible(ally, radius, true)) continue;
                int slot = Array.IndexOf(allies, null, 0, limit);
                allies[slot] = ally;
                zdo.Set(Slots[slot], ally.GetZDOID());
                added++;
            }
        }
        finally
        {
            Array.Clear(nearby, 0, found);
        }
        return added;
    }

    private static bool Invulnerable(HitData.DamageModifiers mods)
    {
        static bool Blocked(HitData.DamageModifier m) =>
            m is HitData.DamageModifier.Immune or HitData.DamageModifier.Ignore;
        return Blocked(mods.m_blunt) && Blocked(mods.m_slash) && Blocked(mods.m_pierce) &&
            Blocked(mods.m_fire) && Blocked(mods.m_frost) && Blocked(mods.m_lightning) &&
            Blocked(mods.m_poison) && Blocked(mods.m_spirit);
    }

    private bool Eligible(Character ally, float radius, bool sight)
    {
        if (ally == holder || !ally.isActiveAndEnabled || ally.IsPlayer() || ally.IsTamed() ||
            ally.IsBoss() || ally.IsDead() || ally.GetHealth() <= 0f || !ally.GetBaseAI() ||
            Invulnerable(ally.m_damageModifiers) || ally.m_aiSkipTarget || ally.InGodMode() || ally.InGhostMode() || ally.InCutscene() ||
            ally.GetFaction() is Character.Faction.Players or Character.Faction.PlayerSpawned or Character.Faction.TrainingDummy ||
            !CreatureModifierManager.TryGetZdo(ally, out var zdo) || zdo.m_uid == ZDOID.None ||
            CreatureModifierManager.HasModifier(zdo, Mask.Soulbound) ||
            CreatureKarmaManager.IsEnforcer(ally) || CreatureLevelManager.IsFrozenKingPhaseTwo(zdo) ||
            CreatureManagerSpawnLifecycle.GetSpawnSource(zdo) is CreatureSpawnSourceKind.PlayerSummon or CreatureSpawnSourceKind.TamedRestore ||
            BaseAI.IsEnemy(holder, ally)) return false;

        Vector3 from = holder.transform.position, to = ally.transform.position;
        var body = ally.GetCollider();
        if (!body || !body.enabled || body.isTrigger || (to - from).sqrMagnitude > radius * radius ||
            !CreatureNecromancerAI.SharesNavigationSpace(from, to)) return false;

        if (!sight) return true;
        if (walls == 0)
            walls = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "viewblock", "vehicle");
        return walls != 0 && !Physics.Linecast(holder.GetCenterPoint(), ally.GetCenterPoint(),
            walls, QueryTriggerInteraction.Ignore);
    }
}
