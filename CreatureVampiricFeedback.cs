using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace CreatureManager;

// Vanilla Heal is executed by the attacker's owner. A cosmetic follow-up identifies the
// originating hit without replacing RPC_Heal or accepting any new way to change health.
[HarmonyPatch(typeof(Character), "RPC_Heal", typeof(long), typeof(float), typeof(bool))]
internal static class CreatureVampiricFeedback
{
    private const string ConfirmRpc = "CreatureManager_VampiricFeedback";
    private const double Window = 2d;
    private static readonly Dictionary<ZDOID, Receipt> Receipts = new();

    private readonly struct Receipt
    {
        internal readonly long Sender;
        internal readonly ushort Revision;
        internal readonly float Amount;
        internal readonly double Time;
        internal Receipt(long sender, ushort revision, float amount, double time)
        {
            Sender = sender;
            Revision = revision;
            Amount = amount;
            Time = time;
        }
    }

    internal static void Register(Character character, ZNetView view)
    {
        if (character.IsPlayer()) return;
        view.Register<float, int, double>(ConfirmRpc, (sender, amount, revision, sent) =>
            Confirm(character, sender, amount, revision, sent));
    }

    internal static void Heal(Character attacker, float amount)
    {
        ZNetView? view = CreatureLevelManager.GetValidView(attacker);
        ZDO? source = view?.GetZDO();
        long owner = source?.GetOwner() ?? 0L;
        int revision = source?.OwnerRevision ?? 0;
        bool local = source != null && source.IsOwner();
        float before = local ? attacker.GetHealth() : 0f;
        attacker.Heal(amount, true);
        try
        {
            if (source == null || view == null || !view.IsValid() || !ReferenceEquals(source, view.GetZDO()) ||
                source.OwnerRevision != revision || ZNet.instance == null) return;
            if (local)
            {
                if (attacker.GetHealth() > before) Play(attacker, source);
            }
            else if (owner != 0L && source.GetOwner() == owner)
            {
                // The two routed calls share the same destination and reliable stream.
                view.InvokeRPC(owner, ConfirmRpc, amount, revision, ZNet.instance.GetTimeSeconds());
            }
        }
        catch (Exception e) { CreatureManagerPlugin.Log.LogWarning($"Vampiric feedback skipped: {e.Message}"); }
    }

    private static void Prefix(Character __instance, long __0, bool __2, out float __state)
    {
        __state = -1f;
        if (__0 == 0 || __instance.IsPlayer() || CreatureLevelManager.GetValidView(__instance) is not { } view) return;
        ZDO source = view.GetZDO();
        Receipts.Remove(source.m_uid);
        if (__2 && source.IsOwner() && CreatureModifierManager.HasModifier(source, CreatureModifierManager.ModifierMask.Vampiric))
            __state = __instance.GetHealth();
    }

    private static void Postfix(Character __instance, long __0, float __1, float __state, bool __runOriginal)
    {
        if (!__runOriginal || __state <= 0f || ZNet.instance == null ||
            CreatureLevelManager.GetValidView(__instance) is not { } view || !(__instance.GetHealth() > __state)) return;
        ZDO source = view.GetZDO();
        if (source.IsOwner())
            Receipts[source.m_uid] = new Receipt(__0, source.OwnerRevision, __1, ZNet.instance.GetTimeSeconds());
    }

    private static bool Consume(ZDOID id, long sender, float amount, int revision, double sent, double now)
    {
        if (sender == 0 || !(amount > 0f && amount < float.PositiveInfinity) ||
            !Receipts.TryGetValue(id, out Receipt receipt) || receipt.Sender != sender ||
            receipt.Amount != amount || receipt.Revision != revision || !(Math.Abs(now - sent) <= Window) ||
            !(now >= receipt.Time && now - receipt.Time <= Window)) return false;
        Receipts.Remove(id);
        return true;
    }

    private static void Confirm(Character attacker, long sender, float amount, int revision, double sent)
    {
        if (ZNet.instance == null || CreatureLevelManager.GetValidView(attacker) is not { } view) return;
        ZDO source = view.GetZDO();
        if (source.IsOwner() && source.OwnerRevision == revision &&
            Consume(source.m_uid, sender, amount, revision, sent, ZNet.instance.GetTimeSeconds()) &&
            CreatureModifierManager.HasModifier(source, CreatureModifierManager.ModifierMask.Vampiric))
            Play(attacker, source);
    }

    private static void Play(Character attacker, ZDO source) =>
        CreatureCombatEffects.EmitOwned(CreatureModifierFx.Stage.Vampiric, source, attacker.GetCenterPoint());

    internal static void Forget(ZDOID id) => Receipts.Remove(id);
    internal static void Reset() => Receipts.Clear();
}
