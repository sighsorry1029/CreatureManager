using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CreatureManager;

// Visuals and optional sound banks share a single bundle and world lifetime.
internal sealed class CreatureModifierFx : MonoBehaviour
{
    internal enum Stage { Channel, Departure, Arrival, Cancel, Ritual, Raise, BlinkOut, BlinkIn,
        Vortex, Reflection, Reaping, Deathward, Vampiric,
        // Runtime particle and audio cues. Preserve the existing wire and bundle indices above.
        Undodgeable,
        // Signal 14 is retired. Do not reinterpret its packets as another effect.
        Juggernaut = 15, Regenerating, Unflinching, Omen, Chameleon, Blamer, Parry, SoulBreak }

    private static readonly string[] Names = { "voidcaller_channel", "voidcaller_departure", "voidcaller_arrival",
        "voidcaller_cancel", "necromancer_channel", "necromancer_raise", "blink_departure", "blink_arrival",
        "vortex", "reflection", "reaping", "deathward", "vampiric" };
    private static readonly GameObject?[] Prefabs = new GameObject?[Names.Length];
    private static readonly bool[] Failed = new bool[Names.Length];
    private static AssetBundle? bundle;
    private static GameObject? effects;

    private Stage stage;
    private float start, duration;
    private Transform whorl = null!;
    private Light glow = null!;
    private AudioSource? sound;
    private MeshRenderer[] layers = null!;
    private MaterialPropertyBlock tint = null!;
    private int colorId;
    private ParticleSystem? embers;
    private float rate, gain;
    private bool fading;
    private Vector3 baseScale;

    internal static bool IsVisible(Vector3 point) =>
        Player.m_localPlayer != null && (Player.m_localPlayer.transform.position - point).sqrMagnitude <= 100f * 100f;

    internal static void Remove(GameObject root)
    {
        root.SetActive(false);
        Object.Destroy(root);
    }

    internal static Transform Root
    {
        get
        {
            if (!effects) effects = new GameObject("CreatureManager Modifier Effects");
            return effects!.transform;
        }
    }

    internal static GameObject? Play(Stage kind, Vector3 position, Quaternion rotation, float seconds,
        Vector3 scale = default)
    {
        if ((uint)kind >= Names.Length || Failed[(int)kind] || (ZNet.instance != null && ZNet.instance.IsDedicated())) return null;
        GameObject? instance = null;
        try
        {
            GameObject? prefab = Prefabs[(int)kind];
            if (!prefab)
            {
                Prefabs[(int)kind] = prefab = Load(Names[(int)kind]);
                CreatureModifierAudio.BindEmbedded(kind, bundle!);
            }
            if (kind >= Stage.Vortex) seconds = prefab!.GetComponentInChildren<ParticleSystem>().main.duration;
            instance = Object.Instantiate(prefab!, position, rotation, Root);
            // Bound lifetime even if a network message never arrives.
            Object.Destroy(instance, seconds + (kind == Stage.Channel ? 1.1f : 0.05f));
            instance.AddComponent<CreatureModifierFx>().Initialize(kind, seconds, scale);
            return instance;
        }
        catch (Exception e)
        {
            if (instance) Remove(instance!);
            Failed[(int)kind] = true;
            CreatureManagerPlugin.Log.LogWarning($"Cannot play {Names[(int)kind]} in this world: {e.Message}");
            return null;
        }
    }

    internal static AssetBundle GetBundle()
    {
        if (!bundle)
        {
            using Stream stream = typeof(CreatureModifierFx).Assembly.GetManifestResourceStream("CreatureManager.cm_modifier_fx")
                ?? throw new InvalidDataException("Missing embedded modifier effects.");
            using var reader = new BinaryReader(stream);
            bundle = AssetBundle.LoadFromMemory(reader.ReadBytes(checked((int)stream.Length)));
            if (!bundle) throw new InvalidDataException("Cannot load the modifier bundle.");
        }
        return bundle!;
    }

    private static GameObject Load(string name)
    {
        var source = GetBundle();
        // Use the game's own shader variant, including on non-D3D renderers.
        Shader shader = Shader.Find("Sprites/Default");
        if (!shader || !shader.isSupported) throw new InvalidDataException("Unsupported effect shader.");
        GameObject prefab = source.LoadAsset<GameObject>("cm_fx_" + name);
        if (!prefab || !prefab.GetComponent<MeshFilter>().sharedMesh || !prefab.GetComponent<MeshRenderer>().enabled ||
            !prefab.transform.Find("Whorl") || !prefab.GetComponentInChildren<Light>())
            throw new InvalidDataException("Invalid effect prefab.");
        foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
            renderer.sharedMaterial.shader = shader;
        return prefab;
    }

    private void Initialize(Stage kind, float seconds, Vector3 scale)
    {
        stage = kind;
        baseScale = scale == default ? Vector3.one : scale;
        duration = seconds;
        start = Time.time;
        whorl = transform.Find("Whorl");
        glow = GetComponentInChildren<Light>();
        layers = GetComponentsInChildren<MeshRenderer>();
        tint = new MaterialPropertyBlock();
        colorId = Shader.PropertyToID("_Color");
        if (kind is Stage.Channel or Stage.Departure or Stage.Cancel)
        {
            transform.localScale = baseScale;
            // The bundled mist and embers otherwise ignore their parent gate's size.
            foreach (ParticleSystem system in GetComponentsInChildren<ParticleSystem>())
            {
                var main = system.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            }
        }
        if (kind == Stage.Channel)
        {
            embers = transform.Find("Embers").GetComponent<ParticleSystem>();
            rate = embers.emission.rateOverTimeMultiplier;
        }

        sound = CreatureModifierAudio.Play(stage, gameObject);
        if (sound) gain = sound!.volume;
        Update();
    }

    internal void FadeRitual()
    {
        fading = true;
        start = Time.time;
        duration = .24f;
        if (sound) gain = sound!.volume;
        foreach (var system in GetComponentsInChildren<ParticleSystem>())
            system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        Object.Destroy(gameObject, duration);
    }

    private void Update()
    {
        float age = Time.time - start;
        float t = Mathf.Clamp01(age / duration);
        if (stage >= Stage.Vortex)
        {
            AnimateBurst(age);
            return;
        }
        if (stage == Stage.Ritual && !fading)
        {
            float pulse = Mathf.Sin(age * 4.7f);
            whorl.localRotation = Quaternion.AngleAxis(age * 29f, Vector3.up);
            whorl.localScale = new Vector3(1f, .84f + .18f*pulse, 1f);
            glow.intensity = 1.18f + .24f*pulse;
            if (sound) sound!.volume = gain * Mathf.Clamp01(age * 5f);
            return;
        }
        if (stage == Stage.Channel)
        {
            // The cast boundary stays still. Only the central vortex contracts.
            float surge = Mathf.SmoothStep(0f, 1f, (age - duration + 0.5f) * 2f);
            whorl.localRotation = Quaternion.AngleAxis(age * 66f + t*t * 135f + surge * 110f, Vector3.up);
            whorl.localScale = Vector3.one * (1f - t*0.23f - surge*0.32f);
            glow.intensity = 0.85f + t*0.6f + 0.14f*Mathf.Sin(age*8f) + 1.6f*surge;
            if (sound)
            {
                sound!.pitch = 0.84f + t*0.30f + surge*0.33f;
                sound.volume = gain * (0.65f + 0.35f*t + 0.32f*surge);
            }
            var emission = embers!.emission;
            emission.rateOverTimeMultiplier = rate * (1f + surge);
            // Four consecutive rune sectors follow the boundary and whorl in the prefab.
            for (int i = 2; i < layers.Length; ++i)
                Tint(layers[i], 0.16f + 0.84f*Mathf.SmoothStep(0, 1, t*4.5f - (i-2)));
            return;
        }

        if (stage == Stage.BlinkOut || stage == Stage.BlinkIn)
        {
            AnimateBlink(age, stage == Stage.BlinkIn);
            return;
        }
        float fade = 1f - Mathf.SmoothStep(0f, 1f, t);
        if (stage == Stage.Raise)
        {
            float rise = Mathf.SmoothStep(0f, 1f, t*1.5f);
            whorl.localPosition = Vector3.up * (rise*1.42f);
            whorl.localScale = new Vector3(1f-rise*.7f, 1f+rise, 1f-rise*.7f);
        }
        else if (fading && sound) sound!.volume = gain * fade;
        else if (stage == Stage.Departure)
            transform.localScale = baseScale * Mathf.Max(0.01f, 1f - Mathf.SmoothStep(0, 1, t*1.45f));
        else if (stage == Stage.Arrival)
            transform.localScale = Vector3.one * (0.2f + 0.62f*Mathf.SmoothStep(0, 1, t*5f));
        if (!fading)
            whorl.localRotation = Quaternion.AngleAxis(t * (stage == Stage.Cancel ? -45f : 245f), Vector3.up);
        glow.intensity = (fading ? 1f : stage == Stage.Cancel ? 0.6f : 3f) * fade;
        for (int i = 0; i < layers.Length; ++i) Tint(layers[i], fade);
    }

    private void AnimateBurst(float elapsed)
    {
        // The contact reads first. The independent billboards and spatial sound finish the cue.
        float seconds = stage switch
        {
            Stage.Vortex => .34f,
            Stage.Reflection => .32f,
            Stage.Reaping => .74f,
            Stage.Deathward => .95f,
            _ => .39f
        };
        if (elapsed >= seconds)
        {
            foreach (MeshRenderer layer in layers) layer.enabled = false;
            glow.enabled = false;
            enabled = false;
            return;
        }

        float t = elapsed / seconds;
        float sweep = t * (2f - t);
        float fade = 1f - Mathf.SmoothStep(0f, 1f, (t - .14f) / .86f);
        float intensity = 1.1f;
        switch (stage)
        {
            case Stage.Vortex:
                transform.localScale = Vector3.one * (1.09f - .98f*t*t);
                whorl.localRotation = Quaternion.AngleAxis(145f*t + 119f*t*t, Vector3.up);
                break;
            case Stage.Reflection:
                // Keep the ring at the impact and drive only the sparks toward the attacker.
                transform.localScale = new Vector3(.56f + sweep, 1f, .56f + sweep);
                whorl.localScale = new Vector3(1f, .26f + .70f*sweep, 1f);
                whorl.localPosition = Vector3.up * (1.12f*sweep);
                intensity = 2.3f;
                break;
            case Stage.Reaping:
                float pull = 1.28f - .52f*t*t;
                transform.localScale = Vector3.Scale(baseScale, new Vector3(pull, 1f, pull));
                transform.localRotation = Quaternion.AngleAxis(-86f*sweep, Vector3.up);
                whorl.localPosition = Vector3.up * (1.52f*sweep - .67f);
                intensity = 1.26f * Mathf.Clamp01(t * 5f);
                break;
            case Stage.Deathward:
                float split = Mathf.Clamp01((t - .11f) / .89f);
                transform.localScale = baseScale * (1f + .43f*split*(2 - split));
                whorl.localPosition = Vector3.up * (1.2f*sweep - .56f);
                whorl.localRotation = Quaternion.AngleAxis(21f*t, Vector3.up);
                intensity = 3.1f * Mathf.Clamp01(.47f + t*6);
                break;
            case Stage.Vampiric:
                transform.localScale = baseScale * (1.42f - 1.24f*t*t);
                transform.localRotation = Quaternion.AngleAxis(-51f*t, Vector3.up);
                intensity = 1.28f * (.3f + .7f*sweep);
                break;
        }
        glow.intensity = intensity * fade * fade;
        Tint(layers[0], fade);
        Tint(layers[1], 1f - t*t);
    }

    private void AnimateBlink(float age, bool outward)
    {
        if (age >= .51f)
        {
            foreach (MeshRenderer layer in layers) layer.enabled = false;
            glow.enabled = false;
            enabled = false;
            return;
        }
        float flash = Mathf.Clamp01(age / (outward ? .38f : .27f));
        float dust = Mathf.Clamp01(age / .51f);
        float burst = outward ? flash*(2f-flash) : 1f-flash*flash;
        float drift = outward ? dust*(2f-dust) : 1f-dust;
        Vector3 shell = outward ? baseScale + Vector3.one * burst : baseScale * (.18f + .98f*burst);
        Vector3 motes = outward ? baseScale + Vector3.one * (1.24f*drift) : baseScale * (.24f + .98f*drift);
        transform.localScale = shell;
        whorl.localScale = new Vector3(motes.x/shell.x, motes.y/shell.y, motes.z/shell.z);
        glow.intensity = outward ? 2.8f*Mathf.Exp(-4f*flash) : 2.24f*Mathf.Sin(Mathf.PI*flash);
        Tint(layers[0], 1f - Mathf.SmoothStep(0, 1, (flash-.25f)/.75f));
        Tint(layers[1], 1f - Mathf.SmoothStep(0, 1, (dust-.25f)/.75f));
    }

    private void Tint(MeshRenderer layer, float alpha)
    {
        tint.SetColor(colorId, new Color(1, 1, 1, alpha));
        layer.SetPropertyBlock(tint);
    }

    internal static void ClearAssets()
    {
        if (effects) Remove(effects!);
        effects = null;
        Array.Clear(Prefabs, 0, Prefabs.Length);
        if (bundle) bundle!.Unload(true);
        bundle = null;
        CreatureModifierAudio.Clear();
        Array.Clear(Failed, 0, Failed.Length);
    }
}
