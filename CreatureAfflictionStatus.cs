using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace CreatureManager;

internal sealed class CreatureAfflictionStatus : SE_Stats
{
    internal const string Prefix = "CMS_";
    internal const string DisorientingName = Prefix + "Disorienting";
    internal static readonly int DisorientingHash = DisorientingName.GetStableHashCode();
    internal const string BlindingName = Prefix + "Blinding";
    internal static readonly int BlindingHash = BlindingName.GetStableHashCode();
    internal const float DefaultSight = 4f;
    private static CreatureAfflictionStatus? active;
    private static CreatureAfflictionStatus? blinded;
    private float sight = DefaultSight;
    internal string VisualKey = "";
    private CreatureAfflictionVisual? visual;
    private bool cancelled;
    private string? consoleName;
    internal CorrosiveWear? Corrosion { get; private set; }

    internal bool IsConsoleGrant => consoleName != null;

    internal static bool TryApplyControl(Player player, int hash, float duration, float range = DefaultSight)
    {
        if (!ReferenceEquals(player, Player.m_localPlayer) ||
            player.m_nview == null || !player.m_nview.IsValid() || !player.m_nview.IsOwner() ||
            player.IsDead() || player.IsTeleporting() || player.InCutscene())
            return false;

        SEMan statuses = player.GetSEMan();
        if (statuses == null) return false;

        // SEMan resets the active instance on a refresh and returns null in that case.
        StatusEffect status = statuses.AddStatusEffect(hash, true) ?? statuses.GetStatusEffect(hash);
        if (status is not CreatureAfflictionStatus { consoleName: null } effect) return false;
        effect.m_ttl = duration;
        if (hash == BlindingHash) effect.sight = range;
        return true;
    }

    public override void Setup(Character character)
    {
        base.Setup(character);
        if (character is not Player player || !ReferenceEquals(player, Player.m_localPlayer)) return;
        int hash = NameHash();
        if (hash == DisorientingHash) active = this;
        else if (hash == BlindingHash) blinded = this;
        else if (hash == CreatureModifierManager.CorrosiveStatusHash)
        {
            // StatusEffect.Clone is shallow. Each active status owns its timer and equipment snapshots.
            Corrosion = new CorrosiveWear();
            if (player.GetInventory() is { } inventory)
                Corrosion.TrackWear(inventory.GetAllItems());
        }
        visual = CreatureAfflictionVisual.Create(player, VisualKey);
    }

    public override void SetLevel(int itemLevel, float skillLevel)
    {
        base.SetLevel(itemLevel, skillLevel);
        // SEMan calls SetLevel on both a new clone and a successful refresh. Rejected commands do neither.
        if (consoleName != null || CreatureAddStatusCommandPatch.RequestedName is not { } requested ||
            m_character is not Player player || !ReferenceEquals(player, Player.m_localPlayer) ||
            requested != name || player.m_nview == null || !player.m_nview.IsValid() || !player.m_nview.IsOwner())
            return;

        consoleName = requested;
        cancelled = false;
        m_ttl = 0f;
        if (requested == BlindingName) sight = DefaultSight;
        CreatureModifierManager.SetConsoleAffliction(this, requested, true);
    }

    internal static bool Reverses(Player player) =>
        active is { } status && ReferenceEquals(status.m_character, player) &&
        !status.IsDone() && CreatureLevelManager.IsLevelSystemEnabled() &&
        !player.IsDead() && !player.IsTeleporting() && !player.InCutscene();

    public override void UpdateStatusEffect(float dt)
    {
        float previousTime = m_time;
        base.UpdateStatusEffect(dt);
        if (Corrosion is { } corrosion)
        {
            if (m_character is Player player && ReferenceEquals(player, Player.m_localPlayer) &&
                !player.IsDead() && CreatureLevelManager.IsLevelSystemEnabled() &&
                CreatureLevelManager.GetValidView(player)?.IsOwner() == true && player.GetInventory() is { } inventory)
            {
                float remaining = m_ttl > 0f ? m_ttl - previousTime : float.PositiveInfinity;
                corrosion.Update(inventory.GetAllItems(), dt, remaining);
            }
            else corrosion.Reset();
        }
        bool blind = ReferenceEquals(this, blinded);
        if (blind || ReferenceEquals(this, active))
        {
            cancelled = !ReferenceEquals(m_character, Player.m_localPlayer) || m_character.IsDead();
            if (cancelled) return;
            bool suspended = m_character.IsTeleporting() || m_character.InCutscene() || !CreatureLevelManager.IsLevelSystemEnabled();
            cancelled = consoleName == null && suspended;
            if (IsDone()) return;
            if (visual != null && visual.enabled == suspended) visual.enabled = !suspended;
            if (blind)
            {
                if (suspended) CreatureBlindingView.Clear();
                else CreatureBlindingView.Show((Player)m_character, sight);
            }
            else if (!suspended && visual != null) visual.UpdateOrbit(m_character, dt);
            return;
        }
        if (visual == null) return;
        bool visible = ReferenceEquals(m_character, Player.m_localPlayer) &&
                       CreatureLevelManager.IsLevelSystemEnabled() && !m_character.IsDead() && !m_character.IsTeleporting();
        if (visual.enabled != visible) visual.enabled = visible;
    }

    public override bool IsDone() => ReferenceEquals(this, active) || ReferenceEquals(this, blinded)
        ? cancelled || (consoleName == null && m_time >= m_ttl)
        : base.IsDone();

    public override void Stop()
    {
        Release();
        base.Stop();
    }

    public override void OnDestroy()
    {
        Release();
        base.OnDestroy();
    }

    private void Release()
    {
        Corrosion = null;
        if (consoleName != null)
        {
            CreatureModifierManager.SetConsoleAffliction(this, consoleName, false);
            consoleName = null;
        }
        if (visual != null) visual.Remove();
        visual = null;
        if (ReferenceEquals(active, this)) active = null;
        if (ReferenceEquals(blinded, this))
        {
            blinded = null;
            if (cancelled) CreatureBlindingView.Clear();
            else CreatureBlindingView.FadeOut();
        }
    }

    internal static void ResetWorld()
    {
        active?.Release();
        blinded?.Release();
        CreatureBlindingView.Clear();
        CreatureAfflictionVisual.ResetWorld();
    }
}

internal sealed class CorrosiveWear
{
    private static readonly System.Random TieBreaker = new();
    internal float WearBonus = CreatureModifierManager.CorrosiveDefaultPower;
    internal float PerSecond = CreatureModifierManager.DefaultCorrosionPerSecond;
    private float elapsed;
    private Dictionary<ItemDrop.ItemData, float> previous = new();
    private Dictionary<ItemDrop.ItemData, float> current = new();

    internal void Reset()
    {
        elapsed = 0f;
        previous.Clear();
        current.Clear();
    }

    internal void Update(List<ItemDrop.ItemData> items, float dt, float remaining)
    {
        if (remaining <= 0f || dt <= 0f) return;
        if (WearBonus > 0f) TrackWear(items);
        if (PerSecond <= 0f) return;

        // A refresh resets the status duration, but preserves progress toward the next second.
        const float tolerance = 0.00001f;
        elapsed += Mathf.Min(dt, remaining);
        while (elapsed >= 1f - tolerance)
        {
            CorrodeWeakest(items, PerSecond);
            elapsed = Mathf.Max(0f, elapsed - 1f);
        }
        if (remaining <= dt && elapsed > tolerance)
        {
            CorrodeWeakest(items, PerSecond * elapsed);
            elapsed = 0f;
        }
    }

    private static bool IsEquipped(ItemDrop.ItemData item) =>
        item is { m_equipped: true, m_shared.m_useDurability: true, m_durability: > 0f and < float.PositiveInfinity };

    internal void TrackWear(List<ItemDrop.ItemData> items)
    {
        foreach (var item in items)
        {
            if (!IsEquipped(item)) continue;
            if (previous.TryGetValue(item, out float before) && item.m_durability < before)
                item.m_durability = Mathf.Max(0f, item.m_durability - (before - item.m_durability) * WearBonus);
            current[item] = item.m_durability;
        }
        (previous, current) = (current, previous);
        current.Clear();
    }

    private void CorrodeWeakest(List<ItemDrop.ItemData> items, float fraction)
    {
        ItemDrop.ItemData? target = null;
        float lowest = float.PositiveInfinity;
        float targetMax = 0f;
        int ties = 0;
        foreach (var item in items)
        {
            if (!IsEquipped(item)) continue;
            float maximum = item.GetMaxDurability();
            if (!(maximum > 0f && maximum < float.PositiveInfinity)) continue;
            float ratio = item.m_durability / maximum;
            if (ratio > lowest) continue;
            if (ratio < lowest)
            {
                lowest = ratio;
                ties = 1;
            }
            else
            {
                // Give each equally worn item an equal chance without allocating a candidate list.
                ties++;
                if (TieBreaker.Next(ties) != 0) continue;
            }
            target = item;
            targetMax = maximum;
        }
        if (target == null) return;
        target.m_durability = Mathf.Max(0f, target.m_durability - targetMax * fraction);
        // The next observation must only amplify wear incurred after this tick.
        if (WearBonus > 0f) previous[target] = target.m_durability;
    }
}

[HarmonyPatch(typeof(Terminal.ConsoleCommand), nameof(Terminal.ConsoleCommand.RunAction), typeof(Terminal.ConsoleEventArgs))]
internal static class CreatureAddStatusCommandPatch
{
    [System.ThreadStatic] private static Terminal.ConsoleEventArgs? current;

    // Read the argument after vanilla has normalized its case against the ObjectDB tab options.
    internal static string? RequestedName => current is { Length: >= 2 } args ? args[1] : null;

    private static void Prefix(Terminal.ConsoleCommand __instance, Terminal.ConsoleEventArgs args, out Terminal.ConsoleEventArgs? __state)
    {
        __state = current;
        current = __instance.Command == "addstatus" ? args : null;
    }

    private static void Finalizer(Terminal.ConsoleEventArgs? __state) => current = __state;
}

[HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
internal static class CreatureDisorientingControlsPatch
{
    private static void Prefix(Player __instance, Vector3 movedir, out bool __state)
    {
        __state = CreatureAfflictionStatus.Reverses(__instance) && !__instance.m_autoRun &&
                  (movedir.x != 0f || movedir.z != 0f) && __instance.GetDoodadController() == null;
    }

    // Vanilla has already copied the intended direction into the dodge queue.
    private static void Postfix(bool __state, bool __runOriginal, bool ___m_autoRun, ref Vector3 ___m_moveDir)
    {
        if (!__state || !__runOriginal || ___m_autoRun) return;
        ___m_moveDir.x = -___m_moveDir.x;
        ___m_moveDir.z = -___m_moveDir.z;
    }
}
