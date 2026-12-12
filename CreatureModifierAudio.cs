using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;
using Stage = CreatureManager.CreatureModifierFx.Stage;

namespace CreatureManager;

// Prefer clips from the VFX bundle. Never instantiate vanilla FX with their network or gameplay scripts.
internal static class CreatureModifierAudio
{
    // Each layer can independently fall back to the game when the bundle omits its sound.
    private sealed class Layer
    {
        internal readonly ModifierSound Sound;
        internal readonly string Prefab, Prefix;
        internal readonly float Gain, MinPitch, MaxPitch, Near, Far;
        internal readonly bool Repeat;
        internal AudioClip[]? Embedded, Vanilla;
        internal AnimationCurve? Falloff;
        internal float RetryAt;
        internal int LastVariant = -1;

        internal Layer(ModifierSound sound, string prefab, string prefix, float gain, float minPitch = 1f, float maxPitch = 1f,
            float near = 5f, float far = 50f, bool repeat = false)
        {
            Sound = sound;
            Prefab = prefab;
            Prefix = prefix;
            Gain = gain;
            MinPitch = minPitch;
            MaxPitch = maxPitch;
            Near = near;
            Far = far;
            Repeat = repeat;
        }
    }

    private static readonly Dictionary<Stage, Layer[]> Cues = new()
    {
        // BlinkIn is deliberately silent. Both sound layers play at the origin.
        [Stage.BlinkOut] = new[]
        {
            new Layer(ModifierSound.BlinkIgnite, "fx_Adrenaline1", "UI_Player_FireDamage_Ignite_", .34f, near: 3, far: 14),
            new Layer(ModifierSound.BlinkStartup, "fx_Adrenaline1", "Shield_Generator_Engine_StartUp_", .64f, .96f, 1.04f, 10, 80),
        },
        [Stage.Vortex] = new[]
        {
            new Layer(ModifierSound.Vortex, "fx_StaffShield_Hit", "Weapons_Protector_Shield_Impact_", .64f, .9f, 1.1f, 3, 20),
        },
        [Stage.Reflection] = new[]
        {
            new Layer(ModifierSound.ReflectionBlock, "sfx_metal_shield_blocked", "Player_Block_MetalShield_M_", .48f, .86f, 1f, 3, 20),
            new Layer(ModifierSound.ReflectionMagic, "sfx_perfectblock", "Magic_Spell_EnergyBall7", .33f, .9f, 1.05f, 3, 20),
        },
        [Stage.Deathward] = new[]
        {
            new Layer(ModifierSound.DeathwardBreak, "fx_StaffShield_Break", "Weapons_Protector_Shield_Break_", .62f, .9f, 1f, 5, 40),
            new Layer(ModifierSound.DeathwardHeal, "sfx_dverger_heal_finish", "Enemy_Dverger_Heal_AOE_", .36f, .9f, 1f, 5, 40),
        },
        [Stage.Reaping] = new[]
        {
            new Layer(ModifierSound.Reaping, "sfx_dverger_heal_start", "Enemy_Dverger_ChargeUp_Big_", .37f, .9f, 1f, 3, 28),
        },
        [Stage.Vampiric] = new[]
        {
            new Layer(ModifierSound.Vampiric, "sfx_tick_attack_drain", "Enemy_Tick_Drain_", .34f, .9f, 1.1f, 3, 20),
        },
        [Stage.Ritual] = new[]
        {
            new Layer(ModifierSound.NecromancerCast, "fx_summon_start", "Skull_SummonSkeleton_", .36f, .9f, 1f, repeat: true),
        },
        [Stage.Raise] = new[]
        {
            new Layer(ModifierSound.NecromancerRise, "fx_summon_skeleton_spawn", "Skeleton_Spawn_", .57f, .9f, 1f),
            new Layer(ModifierSound.NecromancerStones, "fx_summon_skeleton_spawn", "Enemy_Abomination_Footstep_M_", .39f),
        },
        [Stage.Channel] = new[]
        {
            new Layer(ModifierSound.VoidLoop, "portal_wood", "DarkMagic_StatueRumble_Loop", .19f, near: 3, far: 16, repeat: true),
            new Layer(ModifierSound.VoidConnect, "fx_portal_connected", "DarkMagic_DemonAppear5", .4f, .9f, 1.1f, 4, 30),
        },
        [Stage.Departure] = new[]
        {
            new Layer(ModifierSound.VoidDeparture, "sfx_OpenPortal", "DarkMagic_CastSpell3", .44f, 1.08f, 1.16f),
        },
        [Stage.Arrival] = new[]
        {
            new Layer(ModifierSound.VoidArrival, "fx_portal_connected", "DarkMagic_DemonAppear5", .56f, .9f, 1.1f, 4, 30),
        },
        [Stage.Cancel] = new[]
        {
            new Layer(ModifierSound.VoidCancel, "sfx_perfect_dodge", "Player_Perfect_Dodge_", .24f, .85f, 1f),
        },
    };

    static CreatureModifierAudio()
    {
        // Short cues have their own recordings. Only their emergency game fallback is shared.
        void Cue(Stage stage, ModifierSound sound, Stage fallback, int index, float gain, float range)
        {
            Layer source = Cues[fallback][index];
            Cues.Add(stage, new[] { new Layer(sound, source.Prefab, source.Prefix, gain, .965f, 1.035f, 3f, range) });
        }
        Cue(Stage.Undodgeable, ModifierSound.Undodgeable, Stage.Reflection, 1, .32f, 26f);
        Cue(Stage.Juggernaut, ModifierSound.Juggernaut, Stage.Raise, 1, .38f, 22f);
        Cue(Stage.Unflinching, ModifierSound.Unflinching, Stage.Reflection, 0, .32f, 16f);
        Cue(Stage.Omen, ModifierSound.Omen, Stage.Arrival, 0, .30f, 28f);
        Cue(Stage.Chameleon, ModifierSound.Chameleon, Stage.BlinkOut, 0, .24f, 16f);
        Cue(Stage.Blamer, ModifierSound.Blamer, Stage.Vampiric, 0, .30f, 22f);
        Cue(Stage.SoulBreak, ModifierSound.SoulBreak, Stage.Deathward, 0, .54f, 40f);
    }

    private static readonly Dictionary<Stage, Queue<GameObject>> Tails = new();
    private static readonly System.Random Random = new();
    private static AudioMixer? mixer;
    private static AudioMixerGroup? sfx;

    // Called once when the stage's visual prefab is loaded. Missing banks are optional.
    internal static void BindEmbedded(Stage stage, AssetBundle bundle)
    {
        if (!Cues.TryGetValue(stage, out var layers)) return;
        foreach (var layer in layers)
        {
            try
            {
                string address = layer.Sound.Address(0);
                if (!bundle.Contains(address)) continue;
                var clips = new List<AudioClip>();
                do
                {
                    var clip = bundle.LoadAsset<AudioClip>(address);
                    if (!clip || clip.loadState == AudioDataLoadState.Failed || !(clip.length > 0f))
                        throw new InvalidOperationException("Unavailable clip " + address);
                    clips.Add(clip);
                    address = layer.Sound.Address(clips.Count);
                } while (bundle.Contains(address));
                layer.Embedded = clips.ToArray();
            }
            catch (Exception e)
            {
                CreatureManagerPlugin.Log.LogWarning($"Using game sound for {layer.Sound}: {e.Message}");
            }
        }
    }

    // Cast audio belongs to the visual so cancellation stops it immediately. One-shots have
    // their own short-lived local host, independent of particle lifetime and mesh scaling.
    internal static AudioSource? Play(Stage stage, GameObject visual)
    {
        if (!Cues.TryGetValue(stage, out var layers)) return null;
        return PlayLayers(stage, visual, layers);
    }

    internal static void PlaySoulBreak(GameObject visual)
    {
        PlayCue(Stage.SoulBreak, visual, Cues[Stage.SoulBreak]);
    }

    internal static void PlaySignal(Stage stage, GameObject visual)
    {
        if (Cues.TryGetValue(stage, out var layers) && Player.m_localPlayer &&
            (visual.transform.position - Player.m_localPlayer.transform.position).sqrMagnitude <= layers[0].Far * layers[0].Far)
            PlayCue(stage, visual, layers);
    }

    private static void PlayCue(Stage stage, GameObject visual, Layer[] layers)
    {
        var cue = layers[0];
        if (cue.Embedded == null && cue.Vanilla == null && Time.unscaledTime >= cue.RetryAt)
        {
            try { BindEmbedded(stage, CreatureModifierFx.GetBundle()); }
            catch (Exception e) { CreatureManagerPlugin.Log.LogWarning($"Cannot load {stage} sound bank: {e.Message}"); }
        }
        PlayLayers(stage, visual, layers);
    }

    private static AudioSource? PlayLayers(Stage stage, GameObject visual, Layer[] layers)
    {
        // Relative to the previous game clips at the same listening position.
        // Keep the same gain across every layer and take of a cue.
        int boostDb = stage switch
        {
            Stage.SoulBreak => 12,
            Stage.Deathward => 11,
            Stage.BlinkOut or Stage.Channel or Stage.Departure or Stage.Arrival or Stage.Cancel => 7,
            Stage.Vortex or Stage.Ritual or Stage.Raise => 6,
            Stage.Reflection => 5,
            Stage.Omen => 4,
            Stage.Juggernaut => 3,
            Stage.Unflinching => 2,
            _ => 0
        };
        float foleyGain = boostDb == 0 ? 1f : Mathf.Pow(10f, boostDb / 20f);
        bool cast = stage is Stage.Channel or Stage.Ritual;
        GameObject? host = cast ? visual : null;
        AudioSource? loop = null;
        float lifetime = 0f;

        foreach (var layer in layers)
        {
            if (Time.unscaledTime < layer.RetryAt) continue;
            try
            {
                var clips = layer.Embedded;
                if (clips == null)
                {
                    if (!ZNetScene.instance) continue;
                    if (layer.Vanilla == null) BindVanilla(layer.Prefab);
                    clips = layer.Vanilla;
                }
                if (clips == null || clips.Length == 0) throw new InvalidOperationException("No matching clips on " + layer.Prefab);
                // Uniformly choose a different take without retrying or allocating.
                int variant = clips.Length == 1 || layer.LastVariant < 0
                    ? Random.Next(clips.Length)
                    : (layer.LastVariant + 1 + Random.Next(clips.Length - 1)) % clips.Length;
                var clip = clips[variant];
                if (!clip || clip.loadState == AudioDataLoadState.Failed || !(clip.length > 0f))
                    throw new InvalidOperationException("Unavailable clip on " + layer.Prefab);
                float near = layer.Near, far = layer.Far;
                if (!host)
                {
                    host = new GameObject("CM " + stage + " SFX");
                    host.transform.SetParent(CreatureModifierFx.Root, false);
                    host.transform.position = visual.transform.position;
                }
                var source = host!.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.clip = clip;
                source.loop = layer.Repeat;
                source.spatialBlend = 1f;
                source.dopplerLevel = 0f;
                source.minDistance = near;
                source.maxDistance = far;
                source.pitch = Mathf.Lerp(layer.MinPitch, layer.MaxPitch, (float)Random.NextDouble());
                layer.Falloff ??= new AnimationCurve(new Keyframe(0, 1), new Keyframe(near / far, 1),
                    new Keyframe(.38f, .37f, -1.6f, -1.6f), new Keyframe(1, 0));
                source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, layer.Falloff);
                source.rolloffMode = AudioRolloffMode.Custom;
                // AudioSource.volume clamps to 1. Keep the cast loops on Play so their
                // volume envelopes and cancellation still belong to the visual.
                float gain = layer.Embedded != null ? foleyGain : 1f;
                if (!layer.Repeat && gain > 1f)
                {
                    Route(source, layer.Gain);
                    source.PlayOneShot(clip, gain);
                }
                else
                {
                    Route(source, layer.Gain * gain);
                    source.Play();
                }
                layer.LastVariant = variant;
                if (layer.Repeat) loop = source;
                else lifetime = Mathf.Max(lifetime, clip.length / source.pitch);
                layer.RetryAt = 0f;
            }
            catch (Exception e)
            {
                if (layer.RetryAt == 0f)
                    CreatureManagerPlugin.Log.LogWarning($"Could not play sound {layer.Sound} for {stage}: {e.Message}");
                layer.RetryAt = Time.unscaledTime + 10f;
                layer.Embedded = layer.Vanilla = null;
                layer.LastVariant = -1;
            }
        }

        if (!cast && host)
        {
            Object.Destroy(host, lifetime + .1f);
            // Repeated hits can arrive every 150 ms while a reverb tail lasts seconds.
            if (stage >= Stage.Vortex)
            {
                if (!Tails.TryGetValue(stage, out var recent))
                    Tails.Add(stage, recent = new Queue<GameObject>(6));
                if (recent.Count == 6)
                {
                    var oldest = recent.Dequeue();
                    if (oldest) CreatureModifierFx.Remove(oldest);
                }
                recent.Enqueue(host!);
            }
        }
        return loop;
    }

    private static void BindVanilla(string prefab)
    {
        var scene = ZNetScene.instance;
        GameObject? root = scene.GetPrefab(prefab);
        if (prefab == "fx_portal_connected" && !root)
        {
            var portal = scene.GetPrefab("portal_wood");
            if (portal && portal.TryGetComponent<TeleportWorld>(out var gate))
                foreach (var entry in gate.m_connected.m_effectPrefabs)
                    if (entry?.m_prefab && entry.m_prefab.name == prefab) { root = entry.m_prefab; break; }
        }
        if (!root) throw new InvalidOperationException("Missing prefab " + prefab);

        var options = new List<AudioClip>();
        if (prefab == "portal_wood")
        {
            // The ambient rumble is a plain AudioSource, not a random ZSFX bank.
            foreach (var source in root!.GetComponentsInChildren<AudioSource>(true))
                if (source.clip) options.Add(source.clip);
        }
        else
        {
            foreach (var source in root!.GetComponentsInChildren<ZSFX>(true))
                if (source.m_audioClips != null)
                    foreach (var clip in source.m_audioClips)
                        if (clip) options.Add(clip);
        }

        // A single hierarchy lookup also supplies sibling layers and other stages sharing this source.
        foreach (var layers in Cues.Values)
            foreach (var layer in layers)
                if (layer.Prefab == prefab && layer.Embedded == null)
                    layer.Vanilla = options.FindAll(c => c.name.StartsWith(layer.Prefix, StringComparison.Ordinal)).ToArray();
    }

    private static void Route(AudioSource source, float volume)
    {
        AudioMixer? current = AudioMan.instance ? AudioMan.instance.m_masterMixer : null;
        if (current != mixer)
        {
            mixer = current;
            sfx = null;
            if (current)
                foreach (AudioMixerGroup group in current!.FindMatchingGroups("SFX"))
                    if (group.name == "SFX") { sfx = group; break; }
        }
        if (sfx) source.outputAudioMixerGroup = sfx;
        else if (current) volume *= Mathf.Clamp01(AudioMan.GetSFXVolume());
        source.volume = volume;
    }

    internal static void Clear()
    {
        foreach (var layers in Cues.Values)
            foreach (var layer in layers)
            {
                layer.Embedded = layer.Vanilla = null;
                layer.LastVariant = -1;
                layer.Falloff = null;
                layer.RetryAt = 0f;
            }
        Tails.Clear();
        mixer = null;
        sfx = null;
    }
}
