using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace CreatureManager;

// The world camera already renders depth normals. Never edit global fog or the UI camera.
[DefaultExecutionOrder(10000)] // DamageText computes its popup positions and opacity in LateUpdate.
internal sealed class CreatureBlindingView : MonoBehaviour
{
    private static CreatureBlindingView? current;
    internal static CreatureBlindingView? Active => current && current!.isActiveAndEnabled ? current : null;
    private readonly Dictionary<GameObject, HudMask> masks = new();
    private readonly List<GameObject> expired = new();
    private Vector3 center;
    private static bool unavailable;
    private int centerId, viewId;
    private Camera world = null!;
    private Player player = null!;
    private Material veil = null!;
    private float radius, opacity;
    private bool fading;

    internal static void Show(Player player, float radius)
    {
        if (unavailable || !GameCamera.instance || !ReferenceEquals(player, Player.m_localPlayer) ||
            ZNet.instance && ZNet.instance.IsDedicated()) return;
        if (!current || current!.gameObject != GameCamera.instance.gameObject)
        {
            Clear();
            if (!GameCamera.instance.TryGetComponent(out Camera camera)) return;
            try
            {
                Shader shader = CreatureModifierFx.GetBundle().LoadAsset<Shader>("cm_blinding");
                if (!shader || !shader.isSupported) throw new InvalidOperationException("Unsupported Blinding shader");
                current = camera.gameObject.AddComponent<CreatureBlindingView>();
                current.world = camera;
                current.veil = new Material(shader);
                current.centerId = Shader.PropertyToID("_PlayerAndRadius");
                current.viewId = Shader.PropertyToID("_View");
            }
            catch (Exception e)
            {
                Clear();
                unavailable = true;
                CreatureManagerPlugin.Log.LogWarning($"Blinding camera effect unavailable: {e.Message}");
                return;
            }
        }
        current!.player = player;
        current.radius = radius;
        current.fading = false;
    }

    internal static void FadeOut()
    {
        if (current) current!.fading = true;
    }

    internal static void Clear()
    {
        if (current)
        {
            current!.enabled = false;
            Destroy(current);
        }
        current = null;
        unavailable = false;
    }

    private void OnDisable()
    {
        foreach (HudMask mask in masks.Values) mask.Release();
        masks.Clear();
    }

    private void OnDestroy()
    {
        if (ReferenceEquals(current, this)) current = null;
        if (veil) Destroy(veil);
    }

    private void Update()
    {
        if (!player || !ReferenceEquals(player, Player.m_localPlayer) || !GameCamera.instance ||
            GameCamera.instance.gameObject != gameObject || player.IsDead() || player.IsTeleporting() ||
            player.InCutscene() || !CreatureLevelManager.IsLevelSystemEnabled())
        {
            Clear();
            return;
        }
        center = player.GetCenterPoint();
        opacity = Mathf.MoveTowards(opacity, fading ? 0f : 1f, Time.deltaTime / 0.3f);
        if (fading && opacity <= 0f) Clear();
    }

    // Unity permits only one CanvasGroup per root. Preserve another mod's opacity and
    // pick up any subsequent changes it makes, including while this HUD is obscured.
    private sealed class HudMask
    {
        internal readonly CanvasGroup Group;
        private readonly bool owned;
        private float original, applied;

        internal HudMask(GameObject root)
        {
            owned = !root.TryGetComponent(out CanvasGroup group);
            Group = owned ? root.AddComponent<CanvasGroup>() : group;
            original = applied = Group.alpha;
        }

        internal void Apply(float opacity)
        {
            float alpha = Group.alpha;
            if (alpha != applied) original = alpha;
            applied = original * (1f - opacity);
            if (alpha != applied) Group.alpha = applied;
        }

        internal void Release()
        {
            if (!Group) return;
            if (Group.alpha == applied) Group.alpha = original;
            if (owned) Destroy(Group);
        }
    }

    // Boss events query the live HUD collection. Preserve it and vanilla's activation state.
    internal void FilterHud(GameObject root, Character? target)
    {
        if (!root) return;
        bool outside = target && target != player && Outside(target!.GetCenterPoint());
        if (!masks.TryGetValue(root, out HudMask mask) || !mask.Group)
        {
            if (!outside || !root.activeSelf) return;
            masks[root] = mask = new HudMask(root);
        }
        mask.Apply(outside ? opacity : 0f);
    }

    private bool Outside(Vector3 point) => (point - center).sqrMagnitude > radius * radius;

    private void LateUpdate()
    {
        if (!player || opacity <= 0f) return;
        Hud hud = Hud.instance;
        if (hud && hud.m_hoverName)
            FilterHud(hud.m_hoverName.gameObject, player.GetHoverCreature());

        if (DamageText.instance is { } damage && damage)
            FloatingText.Filter(damage, this);

        // Console grants can span many zone changes.
        if ((Time.frameCount & 127) != 0) return;
        foreach (var pair in masks)
            if (!pair.Value.Group) expired.Add(pair.Key);
        foreach (GameObject root in expired) masks.Remove(root);
        expired.Clear();
    }

    // Local rendering only. Keep the original RPC, lifetime, movement and cleanup untouched.
    private static class FloatingText
    {
        private static readonly AccessTools.FieldRef<DamageText, IList>? Entries;
        private static readonly AccessTools.FieldRef<object, Vector3>? Position;
        private static readonly AccessTools.FieldRef<object, TMP_Text>? Label;

        static FloatingText()
        {
            try
            {
                var list = AccessTools.DeclaredField(typeof(DamageText), "m_worldTexts");
                var type = list?.FieldType;
                if (type == null || !type.IsGenericType || type.GetGenericTypeDefinition() != typeof(List<>))
                    throw new MissingFieldException("DamageText.m_worldTexts");
                Type entry = type.GetGenericArguments()[0];
                var point = AccessTools.DeclaredField(entry, "m_worldPos");
                var text = AccessTools.DeclaredField(entry, "m_textField");
                if (entry.IsValueType || point?.FieldType != typeof(Vector3) || text?.FieldType != typeof(TMP_Text))
                    throw new MissingFieldException("DamageText.WorldTextInstance");
                Position = AccessTools.FieldRefAccess<object, Vector3>(point);
                Label = AccessTools.FieldRefAccess<object, TMP_Text>(text);
                Entries = AccessTools.FieldRefAccess<DamageText, IList>(list);
            }
            catch (Exception e)
            {
                CreatureManagerPlugin.Log.LogWarning($"Blinding cannot mask floating damage text: {e.Message}");
            }
        }

        internal static void Filter(DamageText damage, CreatureBlindingView view)
        {
            if (Entries == null || Entries(damage) is not { } texts) return;
            for (int i = 0; i < texts.Count; i++)
            {
                object entry = texts[i];
                if (entry == null || !view.Outside(Position!(entry))) continue;
                TMP_Text label = Label!(entry);
                // UpdateWorldTexts rebuilds alpha from the timer on every frame.
                if (label) label.alpha *= 1f - view.opacity;
            }
        }
    }

    private void OnRenderImage(RenderTexture source, RenderTexture destination)
    {
        if (!player || !veil || !world || opacity <= 0f)
        {
            Graphics.Blit(source, destination);
            return;
        }
        Vector3 eye = world.transform.InverseTransformPoint(center);
        float halfHeight = Mathf.Tan(world.fieldOfView * Mathf.Deg2Rad * 0.5f);
        bool depth = (world.depthTextureMode & DepthTextureMode.DepthNormals) != 0 && !world.orthographic;
        veil.SetVector(centerId, new Vector4(eye.x, eye.y, eye.z, radius));
        veil.SetVector(viewId, new Vector4(halfHeight * world.aspect, halfHeight, opacity, depth ? world.farClipPlane : 0f));
        Graphics.Blit(source, destination, veil);
    }
}
