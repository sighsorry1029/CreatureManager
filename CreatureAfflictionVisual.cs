using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CreatureManager;

// These are client-only emitters. Only textures are borrowed from vanilla, never a prefab or a status.
internal sealed class CreatureAfflictionVisual : MonoBehaviour
{
    internal enum SpriteKind { Smoke, Flare, Spark, Flake, Drop, Ward, Bubble, Star, Mist, Spore }
    private static readonly Dictionary<SpriteKind, Material> Materials = new();
    private static readonly List<Texture2D> OwnedTextures = new();
    private static readonly List<CreatureAfflictionVisual> Live = new();
    // Visual wire order is independent of the creature modifier mask and combat timers.
    private static readonly int MaskKey = "CreatureManager_AfflictionVisualMask".GetStableHashCode();
    private const int OrbitBit = 7, BlindBit = 8;
    private static readonly string[] Keys = { "exposed", "weakened", "withered", "crippling", "disruptive",
        "adrenalineDrain", "corrosive", "disorienting", "blinding" };
    private static readonly Dictionary<Player, RemoteEffects> Remote = new();
    private static readonly List<Player> Removed = new();
    private sealed class RemoteEffects
    {
        internal readonly CreatureAfflictionVisual?[] Slots = new CreatureAfflictionVisual?[Keys.Length];
        internal bool Seen;
    }
    private Player subject = null!;
    private static bool warned;

    private static int ActiveMask(List<StatusEffect> statuses)
    {
        int mask = 0;
        foreach (StatusEffect status in statuses)
        {
            if (status is not CreatureAfflictionStatus affliction) continue;
            int bit = Array.IndexOf(Keys, affliction.VisualKey);
            if (bit >= 0) mask |= 1 << bit;
        }
        return mask;
    }

    // Run on the existing half-second maintenance tick. No remote SE_Stats or input hooks.
    internal static void RefreshPlayers()
    {
        Player local = Player.m_localPlayer;
        if (ZNet.instance == null || ZNet.instance.IsDedicated()) return;
        ZNetView? view = CreatureLevelManager.GetValidView(local);
        bool owner = view != null && view.IsOwner();
        bool visible = owner && local.isActiveAndEnabled && !local.IsDead() && !local.IsTeleporting()
                       && CreatureLevelManager.IsLevelSystemEnabled();
        if (owner)
        {
            ZDO zdo = view!.GetZDO();
            int mask = visible && local.GetSEMan() is { } se ? ActiveMask(se.GetStatusEffects()) : 0;
            if (visible && local.InCutscene()) mask &= ~((1 << OrbitBit) | (1 << BlindBit));
            if (zdo.GetInt(MaskKey) != mask) zdo.Set(MaskKey, mask);
        }

        if (visible && CreatureManagerPlugin.ShowOtherPlayerAfflictions.Value == CreatureManagerPlugin.Toggle.On)
        {
            Vector3 center = local.transform.position;
            foreach (Player player in Player.GetAllPlayers())
            {
                if (player == null || ReferenceEquals(player, local) || !player.isActiveAndEnabled ||
                    (player.transform.position - center).sqrMagnitude > 40f * 40f ||
                    CreatureLevelManager.GetValidView(player) is not { } remoteView || player.IsDead()) continue;
                int mask = remoteView.GetZDO().GetInt(MaskKey) & ((1 << Keys.Length) - 1);
                if (mask == 0) continue;
                if (!Remote.TryGetValue(player, out RemoteEffects state))
                    Remote.Add(player, state = new RemoteEffects());
                state.Seen = true;
                for (int i = 0; i < Keys.Length; i++)
                {
                    if ((mask & (1 << i)) != 0)
                    {
                        if (state.Slots[i] == null) state.Slots[i] = Create(player, Keys[i]);
                    }
                    else if (state.Slots[i] != null)
                    {
                        state.Slots[i]!.Remove();
                        state.Slots[i] = null;
                    }
                }
            }
        }
        foreach (var pair in Remote)
        {
            if (!pair.Value.Seen) Removed.Add(pair.Key);
            pair.Value.Seen = false;
        }
        foreach (Player player in Removed)
        {
            foreach (var visual in Remote[player].Slots)
                if (visual != null) visual.Remove();
            Remote.Remove(player);
        }
        Removed.Clear();
    }

    internal static void UpdateRemoteOrbits()
    {
        foreach (var pair in Remote)
        {
            var visual = pair.Value.Slots[OrbitBit];
            if (visual != null && pair.Key != null && visual.isActiveAndEnabled)
                visual.UpdateOrbit(pair.Key, Time.deltaTime);
        }
    }

    private readonly struct Style
    {
        internal readonly Color32 Haze, Fleck;
        internal readonly Vector3 Center, Spread;
        internal readonly float Rise, Speed, Size;
        internal readonly SpriteKind Kind;

        internal Style(Color32 haze, Color32 fleck, float height, Vector3 spread, float rise, float speed,
            float size, SpriteKind kind)
        {
            Haze = haze;
            Fleck = fleck;
            Center = Vector3.up * height;
            Spread = spread;
            Rise = rise;
            Speed = speed;
            Size = size;
            Kind = kind;
        }
    }

    // Ellipsoid half-extents, signed vertical speed and outward speed are in player-local metres.
    private static Style Look(string key) => key switch
    {
        "exposed" => new(new(255, 84, 27, 158), new(255, 186, 77, 255),
            1.24f, new(0.38f, 0.28f, 0.32f), 0.18f, 0.77f, 0.21f, SpriteKind.Spark),
        "weakened" => new(new(158, 153, 150, 179), new(223, 216, 202, 241),
            1.15f, new(0.62f, 0.22f, 0.36f), -0.56f, 0.09f, 0.106f, SpriteKind.Flake),
        "withered" => new(new(131, 43, 170, 195), new(213, 129, 251, 246),
            0.92f, new(0.39f, 0.32f, 0.33f), 0.69f, 0.15f, 0.20f, SpriteKind.Flare),
        "crippling" => new(new(119, 189, 247, 183), new(200, 243, 255, 255),
            0.15f, new(0.44f, 0.08f, 0.34f), 0.16f, 0.15f, 0.15f, SpriteKind.Flake),
        "disruptive" => new(new(23, 170, 215, 128), new(85, 246, 255, 255),
            1.08f, new(0.49f, 0.48f, 0.39f), 0.08f, 0.52f, 0.22f, SpriteKind.Spark),
        "adrenalineDrain" => new(new(247, 151, 23, 155), new(255, 221, 78, 255),
            1.24f, new(0.35f, 0.17f, 0.30f), -1.05f, 0.17f, 0.17f, SpriteKind.Flare),
        "corrosive" => new(new(172, 193, 37, 150), new(204, 239, 68, 244),
            1.17f, new(0.47f, 0.31f, 0.35f), -0.82f, 0.12f, 0.124f, SpriteKind.Drop),
        "blinding" => new(new(12, 13, 30, 230), new(87, 99, 158, 215),
            1.68f, new(0.38f, 0.28f, 0.38f), 0.38f, 0.15f, 0.12f, SpriteKind.Flake),
        "disorienting" => new(default, new(222, 164, 255, 255),
            0f, Vector3.zero, 0f, 0f, 0.21f, SpriteKind.Flare),
        _ => default
    };

    private Style style;
    private ParticleSystem? mist;
    private ParticleSystem motes = null!;
    private Transform? head;
    private bool orbit, pulse;
    private float orbitTime, nextTrail;

    internal static CreatureAfflictionVisual? Create(Player player, string key, bool pulse = false)
    {
        if (player == null || (ZNet.instance != null && ZNet.instance.IsDedicated())) return null;
        Style style = Look(key);
        if (style.Size <= 0f) return null;
        GameObject? root = null;
        try
        {
            root = new GameObject("CM Affliction " + key);
            root.SetActive(false);
            root.transform.SetParent(player.transform, false);
            root.transform.localPosition = style.Center;
            var visual = root.AddComponent<CreatureAfflictionVisual>();
            visual.subject = player;
            visual.style = style;
            visual.pulse = pulse;
            visual.orbit = key == "disorienting";
            if (key == "blinding")
            {
                GameObject model = player.GetVisual();
                Transform? anchor = model != null ? Utils.FindChild(model.transform, "Head") : null;
                if (anchor != null)
                {
                    root.transform.SetParent(anchor, false);
                    root.transform.localPosition = Vector3.zero;
                }
            }
            if (visual.orbit)
            {
                GameObject model = player.GetVisual();
                visual.head = model != null ? Utils.FindChild(model.transform, "Head") : null;
                visual.FollowHead(player);
            }
            else if (!pulse)
            {
                visual.mist = visual.CreateLayer(SpriteKind.Smoke);
            }
            visual.motes = visual.CreateLayer(style.Kind);
            Live.Add(visual);
            root.SetActive(true);
            return visual;
        }
        catch (Exception error)
        {
            if (root != null) Destroy(root);
            if (!warned)
            {
                warned = true;
                CreatureManagerPlugin.Log.LogWarning($"Affliction particles unavailable. Status effects remain active. {error.Message}");
            }
            return null;
        }
    }

    internal static void PlayDrainPulse(Player player)
    {
        var visual = Create(player, "adrenalineDrain", true);
        if (visual != null) Destroy(visual.gameObject, 0.5f);
    }

    private ParticleSystem CreateLayer(SpriteKind kind)
    {
        bool smoke = kind == SpriteKind.Smoke;
        var child = new GameObject(smoke ? "Mist" : "Motes");
        child.transform.SetParent(transform, false);
        var ps = child.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = !pulse;
        main.stopAction = ParticleSystemStopAction.None;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.maxParticles = orbit ? 21 : smoke ? 10 : 14;
        main.startLifetime = orbit ? 0.31f : pulse ? 0.44f : smoke ? 1.05f : kind == SpriteKind.Spark ? 0.44f : 0.82f;
        main.startSpeed = orbit ? 0f : style.Speed * (smoke ? 0.38f : 1f);
        float size = smoke ? (style.Center.y < 0.3f || style.Center.y > 1.6f ? 0.70f : 1.03f) : style.Size;
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.72f, size * 1.15f);
        if (kind != SpriteKind.Drop && kind != SpriteKind.Flare)
            main.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
        if (kind == SpriteKind.Flare && !orbit)
        {
            main.startSize3D = true;
            main.startSizeY = size * 1.9f;
        }

        var emission = ps.emission;
        emission.enabled = !orbit && !pulse;
        var shape = ps.shape;
        shape.enabled = !orbit;
        if (!orbit)
        {
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1f;
            shape.radiusThickness = 0.2f;
            shape.scale = style.Spread;
            var drift = ps.velocityOverLifetime;
            drift.enabled = true;
            drift.space = ParticleSystemSimulationSpace.Local;
            float scatter = smoke ? 0.09f : 0.15f;
            drift.x = new ParticleSystem.MinMaxCurve(-scatter, scatter);
            drift.z = new ParticleSystem.MinMaxCurve(-scatter, scatter);
            float rise = style.Rise * (smoke ? 0.53f : 1f);
            drift.y = new ParticleSystem.MinMaxCurve(rise - 0.06f, rise + 0.06f);
            if (kind == SpriteKind.Drop) main.gravityModifier = 0.13f;
        }

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, smoke
            ? AnimationCurve.EaseInOut(0f, 0.48f, 1f, 1.34f)
            : AnimationCurve.EaseInOut(orbit ? 0f : 0.2f, 1f, 1f, 0.12f));
        var color = ps.colorOverLifetime;
        color.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(smoke ? 0.12f : 1f, 0f), new GradientAlphaKey(1f, smoke ? 0.35f : 0.25f),
                new GradientAlphaKey(0f, 1f) });
        color.color = fade;
        var renderer = child.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sharedMaterial = GetMaterial(kind);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return ps;
    }

    private void OnEnable()
    {
        Rebalance();
        if (mist != null)
        {
            mist.Play(false);
            mist.Emit(3);
        }
        motes.Play(false);
        if (orbit)
        {
            nextTrail = 0f;
            EmitOrbit();
        }
        else motes.Emit(pulse ? 10 : 5);
    }

    private void OnDisable()
    {
        if (mist != null) mist.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (motes != null) motes.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        Rebalance();
    }

    private void OnDestroy() => Live.Remove(this);

    // Only change emission when the visible set changes. Existing particles fade out on their own.
    private void Rebalance()
    {
        int count = 0;
        foreach (var v in Live)
            if (v != null && ReferenceEquals(v.subject, subject) && v.isActiveAndEnabled && !v.orbit && !v.pulse) count++;
        float density = Density(count);
        foreach (var v in Live)
        {
            if (v == null || !ReferenceEquals(v.subject, subject) || !v.isActiveAndEnabled) continue;
            if (v.mist != null) SetEmission(v.mist, v.style.Haze, 9f, density);
            SetEmission(v.motes, v.style.Fleck, v.style.Kind == SpriteKind.Spark ? 30f : 16f,
                v.orbit || v.pulse ? 1f : Mathf.Sqrt(density));
        }
    }

    private static float Density(int count) => 1f / (1f + 0.45f * Mathf.Max(0, count - 1));

    private static void SetEmission(ParticleSystem ps, Color tint, float rate, float density)
    {
        var main = ps.main;
        tint.a *= Mathf.Sqrt(density);
        main.startColor = tint;
        var emission = ps.emission;
        if (emission.enabled) emission.rateOverTime = rate * density;
    }

    private void FollowHead(Character character)
    {
        Vector3 anchor = head != null ? head.position :
            character.m_eye != null ? character.m_eye.position : character.transform.position + Vector3.up * 1.7f;
        transform.position = anchor + Vector3.up * 0.47f;
    }

    internal void UpdateOrbit(Character player, float dt)
    {
        FollowHead(player);
        orbitTime = Mathf.Repeat(orbitTime + dt, 2f);
        nextTrail -= dt;
        if (nextTrail <= 0f) EmitOrbit();
    }

    private void EmitOrbit()
    {
        nextTrail = Mathf.Max(0f, nextTrail + 0.05f);
        for (int i = 0; i < 3; i++)
        {
            var particle = new ParticleSystem.EmitParams { position = OrbitPoint(orbitTime, i) };
            motes.Emit(particle, 1);
        }
    }

    private static Vector3 OrbitPoint(float elapsed, int index)
    {
        float angle = elapsed * Mathf.PI + index * (Mathf.PI * 2f / 3f);
        return new Vector3(Mathf.Cos(angle) * 0.38f, Mathf.Sin(angle * 2f) * 0.055f, Mathf.Sin(angle) * 0.38f);
    }

    internal void Remove()
    {
        gameObject.SetActive(false);
        Live.Remove(this);
        Destroy(gameObject);
    }

    internal static void ResetWorld()
    {
        Remote.Clear();
        Removed.Clear();
        for (int i = Live.Count - 1; i >= 0; i--)
            if (Live[i] != null) Live[i].Remove();
        Live.Clear();
        foreach (var material in Materials.Values) if (material != null) Destroy(material);
        Materials.Clear();
        foreach (var texture in OwnedTextures) if (texture != null) Destroy(texture);
        OwnedTextures.Clear();
        warned = false;
    }

    internal static Material GetMaterial(SpriteKind kind)
    {
        if (Materials.TryGetValue(kind, out Material existing) && existing != null) return existing;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) throw new InvalidOperationException("Sprites/Default shader not found.");
        Texture? texture = kind switch
        {
            SpriteKind.Smoke => VanillaTexture(SEMan.s_statusEffectPoison, "vfx_Poison", "smok_small", "wildfire01"),
            SpriteKind.Flare => VanillaTexture(SEMan.s_statusEffectBurning, "vfx_Burning", "flare", "point"),
            SpriteKind.Spark => VanillaTexture(SEMan.s_statusEffectBurning, "vfx_Burning", "sparcs (1)", "spark 1"),
            _ => null
        };
        if (texture == null)
        {
            var local = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            OwnedTextures.Add(local);
            if (kind is SpriteKind.Ward or SpriteKind.Star or SpriteKind.Bubble) local.filterMode = FilterMode.Point;
            local.SetPixels32(Pixels(kind));
            local.Apply(false, true);
            texture = local;
        }
        var material = new Material(shader) { name = "CM Affliction " + kind, mainTexture = texture };
        Materials[kind] = material;
        return material;
    }

    private static Texture? VanillaTexture(int hash, string prefab, string child, string textureName)
    {
        StatusEffect? source = ObjectDB.instance != null ? ObjectDB.instance.GetStatusEffect(hash) : null;
        if (source == null || source.m_startEffects?.m_effectPrefabs == null) return null;
        foreach (var entry in source.m_startEffects.m_effectPrefabs)
        {
            if (entry?.m_prefab == null || entry.m_prefab.name != prefab) continue;
            Transform part = entry.m_prefab.transform.Find(child);
            if (part == null || !part.TryGetComponent<ParticleSystemRenderer>(out var renderer)) continue;
            Material material = renderer.sharedMaterial;
            if (material == null || !material.HasProperty("_MainTex")) continue;
            Texture texture = material.GetTexture("_MainTex");
            if (texture != null && texture.name == textureName) return texture;
        }
        return null;
    }

    // A chipped, translucent plate. Only the upper lip and a broken side edge catch the light.
    private static Color32 WardPixel(float x, float y)
    {
        x += y * .12f;
        float top = .83f - Mathf.Abs(x + .12f) * .58f - y;
        float side = .67f + .1f * y - Mathf.Abs(x);
        float bottom = y + .91f - Mathf.Abs(x - .08f) * .96f;
        if (top < 0f || side < 0f || bottom < 0f || (x > .38f && Mathf.Abs(y - .19f) < .11f))
            return default;
        if (top < .105f || (side < .08f && (x < 0f || y > .25f)))
            return new Color32(220, 250, 255, 232);
        if (bottom < .12f || side < .16f) return new Color32(85, 176, 245, 146);
        return x < y * .32f ? new Color32(156, 228, 255, 100) : new Color32(89, 175, 250, 58);
    }

    // Small unlit silhouettes, also used if a game update changes the vanilla texture bindings.
    private static Color32[] Pixels(SpriteKind kind)
    {
        var pixels = new Color32[32 * 32];
        for (int i = 0; i < pixels.Length; i++)
        {
            float x = (i % 32 - 15.5f) / 16f, y = (i / 32 - 15.5f) / 16f;
            if (kind == SpriteKind.Ward)
            {
                pixels[i] = WardPixel(x, y);
                continue;
            }
            float r = x * x + y * y;
            float a = kind switch
            {
                SpriteKind.Mist => (1f - r) * (1f - r) *
                    (.86f + .14f * Mathf.Sin(x * 11f + .8f * Mathf.Sin(7f * y)) * Mathf.Cos(y * 9f - x * 4f)),
                // A sharp flake and soft halo share one billboard.
                SpriteKind.Spore => Mathf.Max(.32f * (1f - r) * (1f - r),
                    (.23f - Mathf.Abs(x + .17f * y) * 1.55f - Mathf.Abs(y)) * 22f),
                SpriteKind.Bubble => x < -.1f && y > .32f && r > .36f && r < .66f
                    ? 1f : r > .64f && r < .84f ? .75f : r < .84f ? .09f : 0f,
                SpriteKind.Star => Mathf.Max(0f, Mathf.Min(.84f - Mathf.Abs(x), .94f - Mathf.Abs(y))) *
                    (1f - Mathf.Abs(x * y) * 17f) * 7f,
                SpriteKind.Flake => (0.8f - Mathf.Abs(x + 0.17f * y) * 1.7f - Mathf.Abs(y)) * 11f,
                SpriteKind.Drop => (0.80f - x * x * (7f + 5f * y) - y * y) * 9f,
                SpriteKind.Spark => (1f - r) * (0.25f + Mathf.Max(0f, 1f - Mathf.Abs(x) * 6f - Mathf.Abs(y)) * 2f),
                SpriteKind.Smoke => (1f - r) * (1f - r) * (0.84f + 0.23f * Mathf.Sin(x * 9f + y * 7f) * Mathf.Cos(y * 8f)),
                _ => (1f - r) * (1f - r)
            };
            pixels[i] = new Color32(255, 255, 255, r < 1f ? (byte)(255f * Mathf.Clamp01(a)) : (byte)0);
        }
        return pixels;
    }
}
