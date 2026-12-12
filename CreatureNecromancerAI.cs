using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace CreatureManager;

[HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.UpdateAI), typeof(float))]
internal static class CreatureNecromancerAI
{
    private const float ApproachTimeout = 30f;
    private const float StuckTimeout = 3f;
    private const float ProgressCheckInterval = 0.5f;
    private const float ProgressStep = 0.5f;
    private const float ChannelDrift = 2f;
    private static readonly Dictionary<MonsterAI, RitualMovement> Active = new();
    private static Func<BaseAI, Vector3, bool>? HavePath;
    private static Func<BaseAI, float, Vector3, float, bool, bool>? MoveTo;
    private static int SightMask;
    internal static bool IsAvailable { get; private set; }
    internal static bool HasRitual(MonsterAI ai) => Active.Count != 0 && Active.ContainsKey(ai);

    private sealed class RitualMovement
    {
        internal Vector3 Point;
        internal ZDO Zdo = null!;
        internal ushort OwnerRevision;
        internal float Started;
        internal bool Interior;
        internal float HorizontalCastRange;
        internal float ProgressDistance = float.PositiveInfinity;
        internal float LastProgress;
        private float _nextProgressCheck;
        internal Vector3 ApproachPoint;
        internal bool Flying;
        internal float NextPathCheck;
        internal bool PathAvailable;
        internal bool TickReached;
        internal bool Channeling;
        internal Vector3 ChannelPosition;
        internal float ChannelTime;

        internal bool IsApproachStalled(Vector3 offset, float now)
        {
            if (now < _nextProgressCheck) return false;
            _nextProgressCheck = now + ProgressCheckInterval;
            float horizontalDistance = Mathf.Sqrt(HorizontalDistanceSquared(offset));
            // A retreat or a lap around the corpse cannot erase earlier progress.
            if (horizontalDistance <= ProgressDistance - ProgressStep)
            {
                ProgressDistance = horizontalDistance;
                LastProgress = now;
            }
            return now - LastProgress >= StuckTimeout;
        }
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        List<CodeInstruction> codes = instructions.ToList();
        IsAvailable = false;
        MethodInfo consume = AccessTools.DeclaredMethod(typeof(MonsterAI), "UpdateConsumeItem", new[] { typeof(Humanoid), typeof(float) });
        FieldInfo circle = AccessTools.DeclaredField(typeof(MonsterAI), nameof(MonsterAI.m_circleTargetInterval));
        FieldInfo character = AccessTools.DeclaredField(typeof(BaseAI), "m_character");
        FieldInfo view = AccessTools.DeclaredField(typeof(BaseAI), "m_nview");
        int call = consume == null ? -1 : codes.FindIndex(code => code.Calls(consume));
        int hook = -1;
        if (call >= 0 && call == codes.FindLastIndex(code => code.Calls(consume)) && call + 1 < codes.Count &&
            (codes[call + 1].opcode == OpCodes.Brfalse || codes[call + 1].opcode == OpCodes.Brfalse_S) &&
            codes[call + 1].operand is Label afterConsume)
        {
            hook = codes.FindIndex(call + 2, code => code.labels.Contains(afterConsume));
        }

        if (hook < 0 || hook + 1 >= codes.Count || codes[hook].opcode != OpCodes.Ldarg_0 || codes[hook].blocks.Count != 0 ||
            circle == null || !codes[hook + 1].LoadsField(circle) || character?.FieldType != typeof(Character) ||
            view?.FieldType != typeof(ZNetView))
        {
            CreatureManagerPlugin.Log.LogWarning("Could not locate the monster AI combat branch; Necromancer and Voidcaller casts are disabled.");
            return codes;
        }

        try
        {
            HavePath = AccessTools.MethodDelegate<Func<BaseAI, Vector3, bool>>(
                AccessTools.DeclaredMethod(typeof(BaseAI), "HavePath", new[] { typeof(Vector3) }));
            MoveTo = AccessTools.MethodDelegate<Func<BaseAI, float, Vector3, float, bool, bool>>(
                AccessTools.DeclaredMethod(typeof(BaseAI), "MoveTo", new[] { typeof(float), typeof(Vector3), typeof(float), typeof(bool) }));
        }
        catch (Exception ex)
        {
            CreatureManagerPlugin.Log.LogWarning($"Could not bind monster navigation; Necromancer and Voidcaller casts are disabled. {ex.Message}");
            return codes;
        }

        // Both the combat-target path and the unsuccessful consume path enter at this label.
        Label vanilla = generator.DefineLabel();
        CodeInstruction first = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(codes[hook]);
        codes[hook].labels.Add(vanilla);
        codes.InsertRange(hook, new[]
        {
            first,
            new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, character),
            new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, view),
            new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(CreatureNecromancerAI), nameof(TryTick))),
            new CodeInstruction(OpCodes.Brfalse, vanilla), new CodeInstruction(OpCodes.Ldc_I4_1), new CodeInstruction(OpCodes.Ret)
        });
        IsAvailable = true;
        return codes;
    }

    private static bool TryTick(MonsterAI ai, Character caster, ZNetView view, float dt)
    {
        // A running cast owns the combat decision. Leave new corpse offers queued until it ends.
        if (CreatureVoidcaller.TryChannel(ai, caster, view, dt)) return true;

        if (!CreatureNecromancer.TryGetRitual(ai, out Vector3 point, out float duration))
        {
            if (Active.Count != 0) Active.Remove(ai);
            return false;
        }

        Vector3 origin = caster.transform.position;
        if (!view || !view.IsValid() || !view.IsOwner() || caster.IsDead() || caster.IsTamed() ||
            caster.IsStaggering() || caster.IsKnockedBack() || !Finite(point.x) || !Finite(point.y) ||
            !Finite(point.z) || !Finite(duration) || duration < 0f || !SharesNavigationSpace(origin, point))
            return Cancel(ai);

        ZDO zdo = view.GetZDO();
        float now = Time.fixedTime;
        if (!Active.TryGetValue(ai, out RitualMovement state))
        {
            CapsuleCollider body = caster.GetCollider();
            state = new RitualMovement { Point = point, Zdo = zdo, OwnerRevision = zdo.OwnerRevision,
                Started = now, Interior = Character.InInterior(point),
                HorizontalCastRange = CastRangeForBody(body ? body.bounds.extents : Vector3.zero) };
            Active.Add(ai, state);
        }
        else if (!ReferenceEquals(zdo, state.Zdo) || zdo.OwnerRevision != state.OwnerRevision || !point.Equals(state.Point))
        {
            return Cancel(ai);
        }
        state.TickReached = true;

        if (!state.Channeling && now - state.Started >= ApproachTimeout) return Cancel(ai);
        if (caster.InAttack())
        {
            // Let a committed attack finish. Suppress decisions that could queue another attack.
            return state.Channeling ? Cancel(ai) : true;
        }

        Vector3 offset = origin - point;
        bool canChannel = WithinCastRange(offset, state.HorizontalCastRange) && CanSeePoint(caster, point);
        if (state.Channeling)
        {
            if (!canChannel || !WithinChannelDrift(origin - state.ChannelPosition))
                return Cancel(ai);
            state.ChannelTime += dt;
        }
        else if (!canChannel)
        {
            if (state.IsApproachStalled(offset, now)) return Cancel(ai);
            bool flying = caster.IsFlying();
            if (now >= state.NextPathCheck || flying != state.Flying)
            {
                state.NextPathCheck = now + 1f;
                state.Flying = flying;
                state.ApproachPoint = point;
                state.PathAvailable = flying || FindGroundApproach(ai, origin, state.Interior, ref state.ApproachPoint);
            }
            ai.ChargeStop();
            if (state.PathAvailable)
            {
                // Keep cruising altitude outdoors unless horizontal movement alone cannot bring us into range.
                if (flying && !state.Interior)
                    state.ApproachPoint.y = Mathf.Abs(offset.y) < CreatureNecromancer.Radius ? origin.y : point.y;
                MoveTo!(ai, dt, state.ApproachPoint, 0f, true);
            }
            else
                ai.StopMoving();
            return true;
        }
        else
        {
            ai.ChargeStop();
            state.Channeling = true;
            state.ChannelPosition = origin;
            CreatureNecromancer.SetChanneling(ai, true);
        }

        HoldFacing(ai, point - origin);
        if (state.ChannelTime >= duration)
        {
            Active.Remove(ai);
            CreatureNecromancer.Finish(ai);
        }
        return true;
    }

    internal static void HoldFacing(MonsterAI ai, Vector3 facing)
    {
        ai.StopMoving();
        facing.y = 0f;
        if (facing.sqrMagnitude > 0.001f) ai.LookTowards(facing.normalized);
    }

    private static float CastRangeForBody(Vector3 extents) =>
        Mathf.Clamp(Mathf.Max(extents.x, extents.z) + 2f, 3f, 7f);

    private static float HorizontalDistanceSquared(Vector3 offset) => offset.x * offset.x + offset.z * offset.z;

    private static bool WithinCastRange(Vector3 offset, float horizontalReach) =>
        CreatureNecromancer.WithinRadius(offset) && HorizontalDistanceSquared(offset) <= horizontalReach * horizontalReach;

    private static bool WithinChannelDrift(Vector3 displacement) =>
        HorizontalDistanceSquared(displacement) <= ChannelDrift * ChannelDrift;

    private static bool FindGroundApproach(MonsterAI ai, Vector3 origin, bool interior, ref Vector3 target)
    {
        if (Pathfinding.instance == null) return false;
        if (interior) return HavePath!(ai, target);

        // Try the caster's elevation before looking for the surface below the death site on a slope.
        // Only the movement waypoint changes; the sight check, rune and revived creature use the corpse.
        Vector3 deathSite = target;
        target.y = origin.y;
        if (HavePath!(ai, target)) return true;
        if (!ZoneSystem.instance || !ZoneSystem.instance.GetSolidHeight(deathSite, out float floor, 1) ||
            Mathf.Abs(target.y - floor) < 0.01f) return false;
        target.y = floor;
        return HavePath!(ai, target);
    }

    internal static bool SharesNavigationSpace(Vector3 from, Vector3 to)
    {
        bool interior = Character.InInterior(from);
        return interior == Character.InInterior(to) && (!interior || ZoneSystem.GetZone(from) == ZoneSystem.GetZone(to));
    }

    private static bool CanSeePoint(Character caster, Vector3 point)
    {
        if (SightMask == 0)
            SightMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "viewblock", "vehicle");
        return SightMask != 0 && !Physics.Linecast(caster.GetCenterPoint(), point + Vector3.up * 0.4f,
            SightMask, QueryTriggerInteraction.Ignore);
    }

    private static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);

    private static void Postfix(MonsterAI __instance)
    {
        CreatureVoidcaller.EndAiTick(__instance);
        if (Active.Count == 0 || !Active.TryGetValue(__instance, out RitualMovement state)) return;
        if (state.TickReached)
            state.TickReached = false;
        else
            Cancel(__instance); // Ownership loss, sleeping, riding, escape or another preempting AI action.
    }

    private static bool Cancel(MonsterAI ai)
    {
        Active.Remove(ai);
        CreatureNecromancer.Cancel(ai);
        return false;
    }

    internal static void Forget(Character character)
    {
        if (Active.Count != 0 && character.GetBaseAI() is MonsterAI ai) Active.Remove(ai);
    }

    internal static void Reset() => Active.Clear();
}
