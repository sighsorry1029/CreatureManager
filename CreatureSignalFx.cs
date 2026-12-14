using System;
using UnityEngine;
using UnityEngine.Rendering;
using Stage = CreatureManager.CreatureModifierFx.Stage;
using Sprite = CreatureManager.CreatureAfflictionVisual.SpriteKind;
using Element = CreatureManager.CreatureModifierManager.AdaptiveDamageType;

namespace CreatureManager;

// Client-only particles. Positions and emission rates are visual; none of these objects
// are registered as prefabs, carry a collider, or participate in combat.
internal static class CreatureSignalFx
{
    private static Gradient? flash;
    private static Gradient? breath;
    private static bool auraFailed;

    internal static void Reset() => auraFailed = false;

    private static Gradient Fade(float peak)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, peak),
                new GradientAlphaKey(.78f, .53f), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    private static GameObject Root(string name, Vector3 point, Transform? follow = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(follow ? follow : CreatureModifierFx.Root, false);
        go.transform.position = point;
        return go;
    }

    private static ParticleSystem Layer(GameObject root, Sprite sprite, int cap, float life, float rate = 0f)
    {
        var go = new GameObject(sprite.ToString());
        go.transform.SetParent(root.transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = rate > 0;
        main.maxParticles = cap;
        main.startLifetime = life;
        main.startSpeed = 0f;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Local;
        var emission = ps.emission;
        emission.enabled = rate > 0;
        emission.rateOverTime = rate;
        var shape = ps.shape;
        shape.enabled = false;
        var color = ps.colorOverLifetime;
        color.enabled = true;
        color.color = rate > 0 ? (breath ??= Fade(.28f)) : (flash ??= Fade(.035f));
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = CreatureAfflictionVisual.GetMaterial(sprite);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (rate == 0f) ps.Play(false);
        return ps;
    }

    private static ParticleSystem Cloud(GameObject root, Sprite sprite, int cap, float life, float rate,
        float radius, float thickness, float size, Color tint, float rise, float arc = 360f)
    {
        var ps = Layer(root, sprite, cap, life, rate);
        var main = ps.main;
        main.startSize = new ParticleSystem.MinMaxCurve(size * .55f, size);
        main.startColor = tint;
        main.startRotation = new ParticleSystem.MinMaxCurve(-.45f, .45f);
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.rotation = new Vector3(-90f, 0f, 0f);
        shape.radius = radius;
        shape.radiusThickness = thickness;
        shape.arc = arc;
        var lift = ps.velocityOverLifetime;
        lift.enabled = true;
        lift.space = ParticleSystemSimulationSpace.World;
        lift.y = rise;
        return ps;
    }

    internal sealed class Aura
    {
        internal readonly GameObject Root;
        private readonly ParticleSystem mist, bubbles, spores;
        private Vector3 lastExtents;

        internal Aura(GameObject root, Vector3 extents)
        {
            Root = root;
            mist = Emitter(Sprite.Mist, 21, 1.75f, 11.5f);
            bubbles = Emitter(Sprite.Bubble, 10, 1.2f, 7.5f);
            spores = Emitter(Sprite.Spore, 15, 1.7f, 8f);
            Fit(extents);

            var fog = mist.main;
            fog.startColor = new ParticleSystem.MinMaxGradient(
                new Color(.19f, .58f, .25f, .35f), new Color(.63f, .92f, .21f, .46f));
            var growth = mist.sizeOverLifetime;
            growth.enabled = true;
            growth.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, .76f, 1f, 1.65f));

            var foam = bubbles.main;
            foam.startColor = new Color(.86f, 1f, .35f, .92f);
            var pop = bubbles.sizeOverLifetime;
            pop.enabled = true;
            pop.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .23f),
                new Keyframe(.66f, 1f), new Keyframe(.86f, 1.14f), new Keyframe(1f, 0f)));

            var flecks = spores.main;
            flecks.startColor = new ParticleSystem.MinMaxGradient(
                new Color(.58f, .95f, .28f), new Color(.98f, 1f, .39f));
            var spin = spores.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-2.5f, 2.5f);
            mist.Play(false);
            bubbles.Play(false);
            spores.Play(false);

            ParticleSystem Emitter(Sprite sprite, int cap, float life, float rate)
            {
                var ps = Layer(root, sprite, cap, life, rate);
                var main = ps.main;
                main.duration = 1.8f;
                main.prewarm = true;
                main.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 1f;
                shape.radiusThickness = .22f;
                return ps;
            }
        }

        // The root follows the collider center at unit scale. Size emitters in world metres,
        // independently of both the damage radius and the creature's transform hierarchy.
        internal void Fit(Vector3 extents)
        {
            if (lastExtents == extents) return;
            lastExtents = extents;
            float size = Mathf.Clamp((Mathf.Max(extents.x, extents.z) + extents.y) * .66f, .38f, 3.2f);
            Place(mist, -.44f, 1.36f, .82f, 1.28f, .98f, .16f);
            Place(bubbles, -.22f, 1.39f, .04f, .09f, .73f, .09f);
            Place(spores, .04f, 1.45f, .24f, .42f, .92f, .23f);

            void Place(ParticleSystem ps, float offset, float width, float min, float max, float rise, float drift)
            {
                ps.transform.localPosition = Vector3.up * (extents.y * offset);
                var main = ps.main;
                main.startSize = new ParticleSystem.MinMaxCurve(min * size, max * size);
                var shape = ps.shape;
                shape.scale = new Vector3(extents.x * width, extents.y * .36f, extents.z * width);
                var lift = ps.velocityOverLifetime;
                lift.enabled = true;
                lift.space = ParticleSystemSimulationSpace.Local;
                lift.x = lift.z = new ParticleSystem.MinMaxCurve(-drift * size, drift * size);
                lift.y = new ParticleSystem.MinMaxCurve(rise * extents.y * .8f, rise * extents.y * 1.22f);
            }
        }
    }

    internal static Aura? CreateAura(Bounds body)
    {
        if (auraFailed) return null;
        var root = Root("CM Toxic Aura", body.center);
        try
        {
            return new Aura(root, body.extents);
        }
        catch (Exception e)
        {
            CreatureModifierFx.Remove(root);
            auraFailed = true;
            CreatureManagerPlugin.Log.LogWarning($"Toxic Aura particles unavailable in this world: {e.Message}");
            return null;
        }
    }

    internal static Color Tint(Element type) => type switch
    {
        Element.Fire => new Color(1f, .30f, .07f),
        Element.Frost => new Color(.24f, .88f, 1f),
        Element.Lightning => new Color(.77f, .46f, 1f),
        Element.Poison => new Color(.63f, .94f, .14f),
        Element.Spirit => new Color(.98f, .93f, .66f),
        Element.Pierce => new Color(1f, .72f, .20f),
        Element.Slash => new Color(1f, .43f, .42f),
        Element.Blunt => new Color(.62f, .76f, 1f),
        _ => new Color(.85f, .85f, .84f)
    };

    internal static ParticleSystem Memory(Character creature, Vector3 center)
    {
        var root = Root("CM Adaptive", center, creature.transform);
        try
        {
            // Partial arc of hovering scales, unlike Chameleon's single closed travelling wave.
            var scales = Cloud(root, Sprite.Flake, 14, .88f, 15f, 1f, .045f, .22f, Color.white, .14f, 230f);
            var shape = scales.shape;
            shape.arcMode = ParticleSystemShapeMultiModeValue.Loop;
            shape.arcSpeed = 1.35f;
            var main = scales.main;
            main.startRotation = new ParticleSystem.MinMaxCurve(-.2f, .2f);
            scales.Play();
            return scales;
        }
        catch { CreatureModifierFx.Remove(root); throw; }
    }

    internal static ParticleSystem Flee(Character creature, Vector3 center, bool announce)
    {
        var root = Root("CM Blamer", center, creature.transform);
        try
        {
            var shreds = Cloud(root, Sprite.Drop, 18, .62f, 25f, .23f, 1f, .24f, new Color(1f, .11f, .055f), .7f);
            var main = shreds.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = .52f;
            shreds.Play();
            if (announce) CreatureModifierAudio.PlaySignal(Stage.Blamer, root);
            return shreds;
        }
        catch { CreatureModifierFx.Remove(root); throw; }
    }

    private static void Emit(ParticleSystem ps, Vector3 offset, Vector3 velocity, float size, Color tint)
    {
        ps.Emit(new ParticleSystem.EmitParams { position = offset, velocity = velocity, startSize = size, startColor = tint }, 1);
    }

    private static Vector3 Radial(int index, int count)
    {
        float angle = index * (Mathf.PI * 2f / count);
        return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
    }

    internal static void Burst(Stage kind, Vector3 point, Character? source, Color tint = default)
    {
        if (kind == Stage.Parry) kind = Stage.Unflinching;
        bool bodyCue = kind is Stage.Chameleon or Stage.Regenerating or Stage.Undodgeable;
        if (bodyCue && (!source || source!.IsDead())) return;
        var body = source ? source!.GetCollider() : null;
        Vector3 half = body ? body!.bounds.extents : Vector3.one * .5f;
        float radius = Mathf.Clamp(Mathf.Max(half.x, half.z) + .18f, .5f, 6f);
        float size = Mathf.Clamp(Mathf.Sqrt(radius), .8f, 2.2f);
        Vector3 forward = source ? source!.transform.forward : Vector3.forward;
        if (bodyCue) point = source!.GetCenterPoint();
        if (kind == Stage.Undodgeable) point += forward * radius + Vector3.up * (half.y * .34f);
        var root = Root("CM " + kind, point);
        float lifetime = kind switch
        {
            Stage.Omen => 1.52f, Stage.Regenerating => 1.18f, Stage.Chameleon => .66f,
            Stage.Juggernaut => .54f, Stage.Undodgeable => .42f, _ => .28f
        };
        UnityEngine.Object.Destroy(root, lifetime + .08f);
        if (bodyCue) root.AddComponent<CreatureSignalFollow>().Bind(source!.transform);
        CreatureModifierAudio.PlaySignal(kind, root);
        Vector3 up = Vector3.up;
        switch (kind)
        {
            case Stage.Undodgeable:
                var flare = Layer(root, Sprite.Flare, 2, lifetime);
                Emit(flare, default, default, 1.38f * size, new Color(1f, .045f, .015f));
                Emit(flare, default, forward * .24f, .49f * size, new Color(1f, .84f, .47f));
                var cuts = Layer(root, Sprite.Flake, 15, lifetime);
                Vector3 right = Vector3.Cross(up, forward).normalized;
                for (int i = -7; i <= 7; i++)
                {
                    float t = i / 7f;
                    Emit(cuts, (right * t - forward * Mathf.Abs(t) * .5f) * .68f * size,
                        forward * (2.5f - Mathf.Abs(t)), size * (.22f - .07f * Mathf.Abs(t)), new Color(1f, .14f, .045f));
                }
                break;
            case Stage.Unflinching:
                var sparks = Layer(root, Sprite.Spark, 11, lifetime);
                var normal = source ? (point - source!.GetCenterPoint()).normalized : up;
                for (int i = 0; i < 11; i++)
                    Emit(sparks, default, normal * 1.6f + Radial(i, 11) * (1f + i % 4) + up * (i % 5 - 1),
                        .21f + .065f * (i % 3), new Color(.88f, .94f, 1f));
                break;
            case Stage.Juggernaut:
                var dust = Layer(root, Sprite.Smoke, 8, lifetime);
                var grit = Layer(root, Sprite.Flake, 16, .42f);
                Vector3 push = source ? Vector3.ProjectOnPlane(point - source!.GetCenterPoint(), up).normalized : default;
                var main = grit.main;
                main.gravityModifier = 1.65f;
                for (int i = 0; i < 16; i++)
                {
                    Vector3 dir = Radial(i, 16);
                    var velocity = dir * (1.6f + i % 3) + push * (4f + i % 4);
                    Emit(grit, dir * .2f, velocity + up * (1f + i % 4), .12f + .04f * (i % 3), new Color(.93f, .72f, .44f));
                    if (i % 2 == 0) Emit(dust, dir * .3f, velocity * .45f, 1.32f, new Color(.91f, .77f, .57f, .55f));
                }
                break;
            case Stage.Omen:
                var sign = Layer(root, Sprite.Star, 1, lifetime);
                var haze = Layer(root, Sprite.Flare, 1, lifetime);
                Emit(sign, up * .72f, up * 1.45f, .88f, new Color(1f, .14f, .075f));
                Emit(haze, up * .72f, up * 1.45f, 1.65f, new Color(.84f, .025f, .01f, .58f));
                var ash = Layer(root, Sprite.Flake, 18, 1.1f);
                for (int i = 0; i < 18; i++)
                {
                    Vector3 v = Radial(i, 18);
                    Emit(ash, v * .64f, -v * .56f + up * (1f + .32f * (i % 4)), .14f, new Color(.96f, .16f, .055f));
                }
                break;
            case Stage.Chameleon:
                var wave = Layer(root, Sprite.Flare, 32, lifetime);
                for (int i = 0; i < 32; i++)
                {
                    Vector3 v = Radial(i, 32);
                    Emit(wave, v * radius - up * half.y * .57f, up * (1.82f * half.y) + v * .36f,
                        Mathf.Max(.29f, radius * .39f), tint);
                }
                break;
            case Stage.Regenerating:
                var motes = Layer(root, Sprite.Flare, 14, lifetime);
                for (int i = 0; i < 14; i++)
                {
                    Vector3 v = Radial(i, 14);
                    Emit(motes, v * radius - up * half.y * (.77f - .14f * (i % 4)),
                        up * (.57f + .86f * half.y) + Vector3.Cross(v, up) * .43f, size * (.22f + i % 3 * .09f),
                        new Color(.39f, 1f, .68f, .84f));
                }
                break;
        }
    }
}

// Keep short cues under the world root so teardown also cancels in-flight particles.
// Only copy translation. Creature scale is already incorporated in emission positions.
internal sealed class CreatureSignalFollow : MonoBehaviour
{
    private Transform target = null!;
    private Vector3 offset;

    internal void Bind(Transform body)
    {
        target = body;
        offset = transform.position - target.position;
    }

    private void LateUpdate()
    {
        if (target && target.gameObject.activeInHierarchy) transform.position = target.position + offset;
        else CreatureModifierFx.Remove(gameObject);
    }
}
