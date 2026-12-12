using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CreatureManager;

// Local presentation only. No networked effect prefab, physics or per-frame ZDO writes.
internal sealed class CreatureSoulThread
{
    private const int Segments = 16;
    private const float SnapTime = .32f;
    private static Material? material;
    private static Texture2D? glow;
    private static bool unavailable;
    private readonly Character holder;
    private readonly GameObject root;
    private readonly Strand?[] strands = new Strand?[8];
    private readonly Vector3[] circle = new Vector3[32];
    private LineRenderer? ring;
    private float flashUntil;
    private bool linked;

    private CreatureSoulThread(Character holder)
    {
        this.holder = holder;
        root = new GameObject("CM Soulbound");
        root.transform.SetParent(CreatureModifierFx.Root, false);
    }

    internal static CreatureSoulThread? Create(Character holder)
    {
        if (unavailable) return null;
        if (!material)
        {
            var shader = Shader.Find("Sprites/Default");
            if (!shader || !shader.isSupported)
            {
                unavailable = true;
                return null;
            }
            // A narrow core and a soft halo on the same camera-facing ribbon.
            glow = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            {
                float d = Mathf.Abs(y - 31.5f) / 31.5f;
                float core = Mathf.Clamp01(1f - 6f * d);
                Color color = Color.Lerp(new Color(.04f, .88f, 1f), Color.white, core);
                color.a = Mathf.Clamp01(core + .46f * (1f - d) * (1f - d));
                glow.SetPixel(0, y, color);
            }
            glow.Apply(false, true);
            material = new Material(shader) { mainTexture = glow, name = "CM Spirit thread" };
        }
        return new CreatureSoulThread(holder);
    }

    internal static void ClearAssets()
    {
        if (material) Object.Destroy(material);
        if (glow) Object.Destroy(glow);
        material = null;
        glow = null;
        unavailable = false;
    }

    internal void Dispose()
    {
        if (root) CreatureModifierFx.Remove(root);
    }

    private LineRenderer Line(string name, int points, float width)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.positionCount = points;
        line.widthMultiplier = width;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.enabled = false;
        return line;
    }

    internal void Sync(Character?[] allies, bool protectedNow, bool pulse)
    {
        if (!root) return;
        for (int i = 0; i < strands.Length; i++)
        {
            var ally = allies[i];
            if (ally)
            {
                var strand = strands[i] ??= new Strand(this, i);
                strand.Attach(ally!);
            }
            else strands[i]?.Snap();
        }

        bool broken = linked && !protectedNow;
        linked = protectedNow;
        if (!broken && !pulse) return;
        if (!ring)
        {
            ring = Line("Soul ward", circle.Length, .42f);
            ring.loop = true;
        }
        flashUntil = Time.time + SnapTime;
        if (broken)
        {
            root.transform.position = holder.GetCenterPoint();
            CreatureModifierAudio.PlaySoulBreak(root);
        }
    }

    internal bool Draw()
    {
        if (!root || !holder) return false;
        Vector3 center = holder.GetCenterPoint();
        float strength = Mathf.Clamp01((flashUntil - Time.time) / SnapTime);
        bool visible = linked || strength > 0f;
        foreach (var strand in strands)
            if (strand != null) visible |= strand.Draw(center, strength);

        if (ring)
        {
            ring!.enabled = strength > 0f;
            if (strength > 0f)
            {
                var body = holder.GetCollider();
                float size = body ? Mathf.Max(body.bounds.extents.x, body.bounds.extents.z) : .5f;
                float radius = size + .2f + (1f - strength) * (linked ? .55f : 1.6f);
                for (int i = 0; i < circle.Length; i++)
                {
                    float a = 2f * Mathf.PI * i / circle.Length;
                    circle[i] = center + new Vector3(Mathf.Cos(a), .16f * Mathf.Sin(a * 2f), Mathf.Sin(a)) * radius;
                }
                ring.widthMultiplier = strength * (linked ? .46f : .8f);
                ring.SetPositions(circle);
            }
        }
        return visible;
    }

    private sealed class Strand
    {
        private readonly LineRenderer thread, wisp;
        private readonly Vector3[] path = new Vector3[Segments + 1];
        private readonly float phase;
        private Character? target;
        private Vector3 end;
        private float snip;
        private bool attached;

        internal Strand(CreatureSoulThread owner, int slot)
        {
            phase = slot * .381966f;
            thread = owner.Line("Soul thread", path.Length, .21f);
            wisp = owner.Line("Soul wisp", 3, .48f);
            wisp.widthCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(.72f, 1f), new Keyframe(1f, 0f));
        }

        internal void Attach(Character ally)
        {
            attached = true;
            target = ally;
            end = ally.GetCenterPoint();
        }

        internal void Snap()
        {
            if (!attached) return;
            attached = false;
            target = null;
            snip = Time.time + SnapTime;
        }

        internal bool Draw(Vector3 start, float strength)
        {
            if (target) end = target!.GetCenterPoint();
            else Snap();
            float amount = attached ? 1f : Mathf.Clamp01((snip - Time.time) / SnapTime);
            if (amount <= 0f)
            {
                if (thread.enabled) thread.enabled = wisp.enabled = false;
                return false;
            }

            float now = Time.time;
            Vector3 delta = end - start;
            float length = delta.magnitude;
            float wave = Mathf.Sin(now * 3f + phase * 6.28f);
            Vector3 bow = Vector3.up * Mathf.Min(1.35f, length * .095f) +
                Vector3.Cross(delta, Vector3.up).normalized * (.18f * wave);
            thread.enabled = wisp.enabled = true;
            thread.widthMultiplier = amount * (.22f + .028f * wave + strength * .32f);
            for (int i = 0; i <= Segments; i++)
            {
                float t = amount * i / Segments;
                path[i] = start + delta * t + bow * (4f * t * (1f - t));
            }
            thread.SetPositions(path);

            // Flow towards the protected creature. A severed thread recoils into the ward.
            float head = attached ? 1f - Mathf.Repeat(now * .86f + phase, 1f) : 0f;
            float tail = Mathf.Min(1f, head + .9f / Mathf.Max(1f, length));
            wisp.widthMultiplier = .52f * amount;
            for (int i = 0; i < 3; i++)
            {
                float t = Mathf.Lerp(tail, head, i * .5f) * amount;
                wisp.SetPosition(i, start + delta * t + bow * (4f * t * (1f - t)));
            }
            return true;
        }
    }
}
