using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Mask = CreatureManager.CreatureModifierManager.ModifierMask;
using SpriteKind = CreatureManager.CreatureAfflictionVisual.SpriteKind;

using Stage = CreatureManager.CreatureModifierFx.Stage;
using Immunity = CreatureManager.CreatureModifierManager.ChameleonDamageType;
using Element = CreatureManager.CreatureModifierManager.AdaptiveDamageType;

namespace CreatureManager;

// Client-only, sampled on the existing maintenance tick. Combat reads HP independently at hit time.
internal sealed class CreaturePassiveVisual
{
    private const Mask Wounds = Mask.Overwhelming | Mask.Defiant;
    private const Mask Effects = Wounds | Mask.Adaptive | Mask.Chameleon | Mask.Blamer;
    private static readonly Dictionary<int, CreaturePassiveVisual> Tracked = new();
    private bool unavailable;
    private readonly Character creature;
    private Mask mask;
    private CreatureWoundVisual? wounds;
    private Immunity immunity;
    private Element memory;
    private ParticleSystem? scales, shreds;
    private bool observedBlamer;

    private CreaturePassiveVisual(Character creature) => this.creature = creature;

    internal static void Track(Character character, Mask mask)
    {
        mask &= Effects;
        if (mask == 0 || character.IsDead() || ZNet.instance && ZNet.instance.IsDedicated())
        {
            if (Tracked.Count != 0) Forget(character.GetInstanceID());
            return;
        }
        int id = character.GetInstanceID();
        if (!Tracked.TryGetValue(id, out var state) || state.creature != character)
        {
            state?.Remove();
            Tracked[id] = state = new CreaturePassiveVisual(character);
        }
        state.mask = mask;
    }

    internal static void Forget(int id)
    {
        if (!Tracked.TryGetValue(id, out var state)) return;
        state.Remove();
        Tracked.Remove(id);
    }

    internal static void Reset()
    {
        foreach (var state in Tracked.Values) state.Remove();
        Tracked.Clear();
    }

    internal static void Refresh()
    {
        if (Tracked.Count == 0) return;
        foreach (var state in Tracked.Values)
        {
            if (state.unavailable) continue;
            try { state.Update(); }
            catch (Exception e)
            {
                state.Remove();
                state.unavailable = true;
                CreatureManagerPlugin.Log.LogWarning($"Passive particles unavailable for this creature. Combat effects remain active. {e.Message}");
            }
        }
    }

    private void Update()
    {
        if (!creature || !creature.isActiveAndEnabled || creature.IsDead() ||
            !CreatureModifierFx.IsVisible(creature.transform.position) ||
            !CreatureModifierManager.TryGetZdo(creature, out var zdo) ||
            !CreatureLevelManager.AllowsModifierEffects(creature) ||
            creature.GetCollider() is not { enabled: true, isTrigger: false } body)
        {
            Remove();
            return;
        }
        Bounds bounds = body.bounds;
        float width = Mathf.Max(.25f, Mathf.Max(bounds.extents.x, bounds.extents.z));
        if ((mask & Wounds) != 0)
            (wounds ??= new CreatureWoundVisual()).Update(creature, mask, zdo, bounds, width);
        else wounds?.Remove();

        Immunity current = (mask & Mask.Chameleon) != 0
            ? CreatureModifierManager.GetChameleonDamageType(zdo) : Immunity.None;
        if (current != immunity && current != Immunity.None && immunity != Immunity.None &&
            creature.GetBaseAI() is { } ai && ai.IsAlerted())
        {
            // The two persisted enums have different numeric layouts.
            Element type = current switch
            {
                Immunity.Fire => Element.Fire, Immunity.Poison => Element.Poison,
                Immunity.Lightning => Element.Lightning, Immunity.Frost => Element.Frost,
                Immunity.Spirit => Element.Spirit, Immunity.Blunt => Element.Blunt,
                Immunity.Pierce => Element.Pierce, Immunity.Slash => Element.Slash,
                _ => Element.None
            };
            CreatureSignalFx.Burst(Stage.Chameleon, bounds.center, creature, CreatureSignalFx.Tint(type));
        }
        immunity = current;

        float fraction = 0f;
        Element next = (mask & Mask.Adaptive) != 0
            ? CreatureModifierManager.GetAdaptiveMemory(zdo, out fraction) : Element.None;
        if (next == Element.None) Clear(ref scales);
        else
        {
            if (!scales) scales = CreatureSignalFx.Memory(creature, bounds.center);
            if (next != memory) scales!.Clear();
            scales!.transform.parent.position = bounds.center;
            var shape = scales.shape;
            shape.radius = width + .16f;
            var main = scales.main;
            var tint = CreatureSignalFx.Tint(next);
            tint.a = Mathf.Min(1f, fraction * 2f);
            main.startColor = tint;
            main.startSize = Mathf.Clamp(width * .42f, .16f, .5f);
        }
        memory = next;

        bool fleeing = (mask & Mask.Blamer) != 0 && CreatureModifierManager.IsBlamerFleeing(zdo);
        if (!fleeing) Clear(ref shreds);
        else
        {
            Vector3 point = bounds.center - Vector3.up * bounds.extents.y * .32f - creature.transform.forward * width;
            if (!shreds) shreds = CreatureSignalFx.Flee(creature, point, observedBlamer);
            shreds!.transform.parent.position = point;
        }
        observedBlamer = (mask & Mask.Blamer) != 0;
    }

    private static void Clear(ref ParticleSystem? system)
    {
        if (system) CreatureModifierFx.Remove(system!.transform.parent.gameObject);
        system = null;
    }

    private void Remove()
    {
        wounds?.Remove();
        Clear(ref scales);
        Clear(ref shreds);
        immunity = Immunity.None;
        memory = Element.None;
        observedBlamer = false;
    }
}

internal sealed class CreatureWoundVisual
{
    private GameObject? root;
    private ParticleSystem? embers, heat, shards, plates;

    internal void Update(Character creature, Mask mask, ZDO zdo, Bounds bounds, float width)
    {
        float lost = CreatureModifierManager.MissingHealth(creature.GetHealthPercentage());
        bool red = (mask & Mask.Overwhelming) != 0 && zdo.GetFloat(CreatureModifierManager.OverwhelmingKey, 0f) > 0f;
        bool blue = (mask & Mask.Defiant) != 0 && zdo.GetFloat(CreatureModifierManager.DefiantKey, 0f) > 0f;
        if (lost <= 0f || (!red && !blue))
        {
            Remove();
            return;
        }

        if (!root)
        {
            root = new GameObject("CM Wounded");
            root.transform.SetParent(creature.transform, false);
        }
        root!.transform.position = bounds.center;
        Vector3 extents = bounds.extents;
        Vector3 shell = new(width * 1.28f, extents.y * .92f, width * 1.28f);
        float size = Mathf.Clamp(Mathf.Sqrt(width), .65f, 2.6f);
        Adjust(ref embers, red, SpriteKind.Spark, shell, size, lost);
        Adjust(ref heat, red, SpriteKind.Smoke, shell, size, lost);
        Adjust(ref shards, blue, SpriteKind.Flake, shell, size, lost);
        Adjust(ref plates, blue, SpriteKind.Ward, shell, size, lost);
    }

    private void Adjust(ref ParticleSystem? layer, bool active, SpriteKind kind, Vector3 shell, float size, float lost)
    {
        if (!active)
        {
            if (layer && layer!.gameObject.activeSelf) layer.gameObject.SetActive(false);
            return;
        }
        if (!layer) layer = CreateLayer(kind);
        var ps = layer!;
        var shape = ps.shape;
        shape.scale = shell;
        var main = ps.main;
        var emission = ps.emission;
        float strength = size * (.65f + lost);
        float alpha = .38f + .62f * lost;
        switch (kind)
        {
            case SpriteKind.Spark:
                // Vary the flare size within one emitter so occasional large cinders need no extra timer.
                main.startSize = new ParticleSystem.MinMaxCurve(.18f * strength, .49f * strength);
                main.startColor = new Color(1f, .63f, .15f, alpha);
                emission.rateOverTime = 2f + 25f * lost;
                break;
            case SpriteKind.Smoke:
                main.startSize = 1.03f * strength;
                main.startColor = new Color(1f, .18f, .045f, .32f * lost);
                emission.rateOverTime = 2f + 3.5f * lost;
                break;
            case SpriteKind.Flake:
                main.startSize = new ParticleSystem.MinMaxCurve(.10f * strength, .24f * strength);
                main.startColor = new Color(.49f, .92f, 1f, alpha);
                emission.rateOverTime = 2f + 15f * lost;
                break;
            case SpriteKind.Ward:
                main.startSize = new ParticleSystem.MinMaxCurve(.48f * strength, .76f * strength);
                main.startColor = new Color(.84f, .98f, 1f, alpha);
                emission.rateOverTime = 1f + 3.5f * lost;
                break;
        }
        if (!ps.gameObject.activeSelf) ps.gameObject.SetActive(true);
        if (!ps.isPlaying) ps.Play();
    }

    private ParticleSystem CreateLayer(SpriteKind kind)
    {
        bool hot = kind is SpriteKind.Spark or SpriteKind.Smoke;
        bool broad = kind is SpriteKind.Smoke or SpriteKind.Ward;
        var (name, lifetime, rise, orbit) = kind switch
        {
            SpriteKind.Spark => ("Overwhelming embers", .78f, 1.25f, 0f),
            SpriteKind.Smoke => ("Overwhelming heat", 1.05f, .46f, 0f),
            SpriteKind.Flake => ("Defiant frost shards", 1.15f, .16f, .28f),
            SpriteKind.Ward => ("Defiant ward plates", 1.32f, .04f, .12f),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var go = new GameObject(name);
        go.transform.SetParent(root!.transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Local;
        // Share the original 28-particle budget between the two layers of each modifier.
        main.maxParticles = broad ? 6 : 22;
        main.startLifetime = lifetime;
        main.startSpeed = kind == SpriteKind.Spark ? new ParticleSystem.MinMaxCurve(.18f, .68f) : .03f;
        float tilt = kind == SpriteKind.Ward ? .36f : .7f;
        main.startRotation = new ParticleSystem.MinMaxCurve(-tilt, tilt);
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 1f;
        shape.radiusThickness = broad ? .06f : .13f;
        var drift = ps.velocityOverLifetime;
        drift.enabled = true;
        drift.space = ParticleSystemSimulationSpace.Local;
        drift.y = rise;
        drift.orbitalY = orbit;

        var fade = new Gradient();
        var end = hot ? new Color(.92f, .135f, .055f) : new Color(.2f, .54f, 1f);
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(end, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .22f), new GradientAlphaKey(0f, 1f) });
        var color = ps.colorOverLifetime;
        color.enabled = true;
        color.color = fade;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = CreatureAfflictionVisual.GetMaterial(kind);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }

    internal void Remove()
    {
        if (root) CreatureModifierFx.Remove(root!);
        root = null;
        embers = heat = shards = plates = null;
    }
}
