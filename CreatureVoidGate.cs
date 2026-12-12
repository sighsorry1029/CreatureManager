using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CreatureManager;

internal static class CreatureVoidGate
{
    private const float MeshRadius = 2.5f; // Authored outer edge of the shared gate meshes.
    internal const float OutdoorDepth = 32f;
    private static readonly float[] IndoorAngles = { 0f, -40f, 40f };
    private static readonly float[] OutdoorAngles = { 0f, -45f, 45f, -90f, 90f, 180f };
    private static readonly float[] ExtraDistances = { 0f, 3f, 5f };
    private static readonly AccessTools.FieldRef<Character, float> MaxAirAltitude =
        AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");
    private static readonly AccessTools.FieldRef<Character, float> LastGroundTouch =
        AccessTools.FieldRefAccess<Character, float>("m_lastGroundTouch");
    private static readonly AccessTools.FieldRef<Character, bool> GroundContact =
        AccessTools.FieldRefAccess<Character, bool>("m_groundContact");
    private static int groundMask, blockingMask;
    private static Material? material;
    private static Mesh? rim, vortex;

    private static int GroundMask
    {
        get
        {
            if (groundMask == 0)
                groundMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "blocker", "vehicle");
            return groundMask;
        }
    }

    internal static bool HasCasterFloor(Vector3 point) =>
        Floor(point, out _, Character.InInterior(point) ? 1f : OutdoorDepth);

    // Only the caster and outdoor exits may look far below the origin. Never skip a
    // first hit to reach another floor, or use the long probe to land on a building.
    private static bool Floor(Vector3 point, out RaycastHit floor, float depth = 1f) =>
        Physics.Raycast(point + Vector3.up, Vector3.down, out floor, depth + 1f, GroundMask, QueryTriggerInteraction.Ignore) &&
        floor.normal.y >= 0.75f && floor.collider.attachedRigidbody == null &&
        (floor.distance <= 2f || floor.collider.gameObject.layer != LayerMask.NameToLayer("piece"));

    internal static bool TryMove(Player player, Character caster, float height, out Vector3 exit)
    {
        exit = default;
        CapsuleCollider capsule = player.GetCollider();
        Rigidbody body = capsule.attachedRigidbody;
        if (player != Player.m_localPlayer || !player.IsOwner() || !body || body.isKinematic ||
            ZNetScene.instance == null || ZoneSystem.instance == null) return false;
        // A jump retains the last contact. Only a current moving platform should block the pull.
        if (player.IsOnGround())
        {
            Collider ground = player.GetLastGroundCollider();
            if (ground != null && ground.attachedRigidbody != null) return false;
        }
        if (!TryFindExit(caster, capsule, player.transform.rotation, height, out exit)) return false;

        // TeleportTo also starts a second loading delay. Discard the old elevation so
        // vanilla measures the fall from the actual gate, even for a flying caster.
        MaxAirAltitude(player) = exit.y;
        GroundContact(player) = false;
        if (!Character.InInterior(exit)) LastGroundTouch(player) = 1f;
        body.position = exit;
        player.transform.position = exit;
        player.SetVelocity(Vector3.zero);
        body.angularVelocity = Vector3.zero;
        body.WakeUp();
        return true;
    }

    private static bool TryFindExit(Character caster, CapsuleCollider capsule, Quaternion rotation, float height, out Vector3 exit)
    {
        exit = default;
        Vector3 origin = caster.transform.position;
        Vector3 forward = Vector3.ProjectOnPlane(caster.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.9f ||
            !CreatureModifierManager.TryGetBlinkCapsule(capsule, Vector3.zero, rotation,
                out Vector3 offsetA, out Vector3 offsetB, out float radius)) return false;

        Vector3 extents = caster.GetCollider().bounds.extents;
        float nearest = Mathf.Max(extents.x, extents.z) + 1.5f;
        if (!(nearest <= 20f)) return false;
        if (blockingMask == 0)
            blockingMask = GroundMask | LayerMask.GetMask("character", "character_net", "character_noenv", "character_ghost");
        bool indoor = Character.InInterior(origin);
        float depth = indoor ? 1f : OutdoorDepth;
        float[] angles = indoor ? IndoorAngles : OutdoorAngles;
        Vector3 lift = Vector3.up * (indoor ? 0f : height);
        Vector3 center = caster.GetCenterPoint();
        // IsAreaReady scans the zone's ZDOs. Remember failures only for this synchronous search.
        HashSet<Vector2s>? unavailable = null;
        for (int ring = 0; ring < (indoor ? 1 : ExtraDistances.Length); ++ring)
        {
            float distance = nearest + ExtraDistances[ring];
            if (distance > 20f) break;
            foreach (float angle in angles)
            {
                Vector3 candidate = origin + Quaternion.AngleAxis(angle, Vector3.up) * forward * distance;
                Vector2s zone = ZoneSystem.GetZone(candidate);
                if (unavailable?.Contains(zone) == true || !CreatureNecromancerAI.SharesNavigationSpace(origin, candidate) ||
                    !Floor(candidate, out RaycastHit floor, depth) || Floating.GetLiquidLevel(floor.point) >= floor.point.y ||
                    floor.collider.GetComponent<Heightmap>() is Heightmap map && map.GetLava(floor.point) > 0.1f)
                    continue;

                // A vertical capsule touches a slope above the ray hit. Keep the original
                // dungeon clearance and validate the full capsule even after lifting it.
                float clearance = indoor ? 0.06f : Mathf.Max(0.06f, radius * (1f / floor.normal.y - 1f) + 0.01f);
                Vector3 landing = floor.point + Vector3.up * clearance;
                Vector3 destination = landing + lift;
                Vector3 a = landing + offsetA, b = landing + offsetB;
                if (!CreatureNecromancerAI.SharesNavigationSpace(origin, destination) ||
                    Physics.Linecast(center, landing + Vector3.up, GroundMask, QueryTriggerInteraction.Ignore) ||
                    Physics.CheckCapsule(a, b, radius, blockingMask, QueryTriggerInteraction.Ignore)) continue;
                if (!indoor &&
                    (Physics.CapsuleCast(a, b, radius, Vector3.up, out _, height, blockingMask, QueryTriggerInteraction.Ignore) ||
                     Physics.CheckCapsule(a + lift, b + lift, radius, blockingMask, QueryTriggerInteraction.Ignore))) continue;

                if (!ZNetScene.instance.IsAreaReady(candidate))
                {
                    (unavailable ??= new HashSet<Vector2s>()).Add(zone);
                    continue;
                }
                exit = destination;
                return true;
            }
        }
        return false;
    }

    internal static GameObject? Warn(Vector3 center, float seconds, float radius)
    {
        // A nearby slope can tilt the artwork, but never moves the cast center or gates a midair warning.
        return Show(CreatureModifierFx.Stage.Channel, center + Vector3.up * 0.08f, SurfaceNormal(center), seconds, radius);
    }

    private static Vector3 SurfaceNormal(Vector3 center) =>
        Floor(center, out RaycastHit floor, 0.2f) && Mathf.Abs(floor.point.y - center.y) <= 0.2f
            ? floor.normal : Vector3.up;

    internal static void Cancel(GameObject gate)
    {
        Vector3 position = gate.transform.position;
        Quaternion rotation = gate.transform.rotation;
        Vector3 scale = gate.transform.localScale;
        CreatureModifierFx.Remove(gate);
        if (CreatureModifierFx.IsVisible(position))
            CreatureModifierFx.Play(CreatureModifierFx.Stage.Cancel, position, rotation, 0.55f, scale);
    }

    internal static void Flash(Vector3 center, Vector3 exit, float radius)
    {
        if (CreatureModifierFx.IsVisible(center))
            Show(CreatureModifierFx.Stage.Departure, center + Vector3.up * 0.12f, SurfaceNormal(center), 0.7f, radius);
        if (!CreatureModifierFx.IsVisible(exit)) return;
        Vector3 normal = Character.InInterior(exit) ? SurfaceNormal(exit) : Vector3.down;
        Show(CreatureModifierFx.Stage.Arrival, exit + Vector3.up * 0.12f, normal, 0.9f);
    }

    private static GameObject? Show(CreatureModifierFx.Stage kind, Vector3 position, Vector3 normal, float duration,
        float radius = MeshRadius)
    {
        if (ZNet.instance != null && ZNet.instance.IsDedicated()) return null;
        Quaternion rotation;
        Vector3 scale = Vector3.one;
        if (kind == CreatureModifierFx.Stage.Arrival)
        {
            rotation = Quaternion.FromToRotation(Vector3.up, normal);
        }
        else
        {
            // Align local Z downhill and undo its foreshortening in XZ. Floor guarantees normal.y >= 0.75.
            Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, normal);
            rotation = downhill.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(downhill, normal) : Quaternion.identity;
            float size = radius / MeshRadius;
            scale = new Vector3(size, 1f, size / normal.y);
        }
        GameObject? effect = CreatureModifierFx.Play(kind, position, rotation, duration, scale);
        if (effect) return effect;

        // Keep a readable warning if this platform cannot load the bundle. No rune means no pull.
        bool closing = kind != CreatureModifierFx.Stage.Channel;
        if (material == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null || !shader.isSupported) return null;
            material = new Material(shader) { name = "CreatureManager Void Gate" };
        }
        if (rim == null) rim = BuildMesh(true);
        if (vortex == null) vortex = BuildMesh(false);
        GameObject root = new("CreatureManager Void Gate");
        root.transform.SetParent(CreatureModifierFx.Root, false);
        root.transform.SetPositionAndRotation(position, rotation);
        root.transform.localScale = scale;
        AddLayer(root, rim);
        GameObject spiral = new("Vortex");
        spiral.transform.SetParent(root.transform, false);
        AddLayer(spiral, vortex);
        root.AddComponent<CreatureVoidGateAnimation>().StartGate(spiral.transform, duration, closing);
        Object.Destroy(root, duration + (closing ? 0f : 1.1f));
        return root;
    }

    private static void AddLayer(GameObject root, Mesh mesh)
    {
        root.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = root.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    // Baked vertex colours on two shared meshes. Only transforms animate while a gate is visible.
    private static Mesh BuildMesh(bool border)
    {
        List<Vector3> vertices = new();
        List<int> triangles = new();
        List<Color32> colors = new();
        Color32 dark = new(26, 6, 54, 185), purple = new(151, 58, 255, 225), light = new(252, 201, 255, 255);
        Vector3 Polar(float angle, float size) => new(Mathf.Cos(angle) * size, 0f, Mathf.Sin(angle) * size);
        void Strip(float start, float end, float inner, float outer, float taper, Color32 from, Color32 to)
        {
            int n = vertices.Count;
            vertices.Add(Polar(start, inner));
            vertices.Add(Polar(start, outer));
            vertices.Add(Polar(end, outer + taper));
            vertices.Add(Polar(end, inner + taper));
            colors.Add(from); colors.Add(to); colors.Add(to); colors.Add(from);
            triangles.Add(n); triangles.Add(n + 2); triangles.Add(n + 1);
            triangles.Add(n); triangles.Add(n + 3); triangles.Add(n + 2);
        }
        const int steps = 96;
        const float step = 2f * Mathf.PI / steps;
        for (int i = 0; i < steps; i++)
        {
            float a = i * step;
            if (border)
            {
                Strip(a, a + step, 0f, MeshRadius - 0.12f, 0f, dark, new Color32(80, 0, 170, 95));
                Strip(a, a + step, MeshRadius - 0.12f, MeshRadius, 0f, purple, light);
                if (i % 8 < 5) Strip(a, a + step, 2.13f, 2.2f, 0f, light, purple);
                if (i % 8 == 0) Strip(a, a + step, 1.9f, 2.4f, 0f, purple, light);
            }
            else
            {
                for (int arm = 0; arm < 3; arm++)
                {
                    float start = a + arm * 2f * Mathf.PI / 3f;
                    float r = 0.12f + i * 0.018f;
                    Strip(start, start + step, r, r + 0.17f, 0.018f, purple, light);
                }
            }
        }
        Mesh mesh = new() { name = border ? "Voidcaller boundary" : "Voidcaller spiral" };
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.UploadMeshData(true);
        return mesh;
    }

    internal static void Reset()
    {
        if (rim != null) Object.Destroy(rim);
        if (vortex != null) Object.Destroy(vortex);
        if (material != null) Object.Destroy(material);
        rim = vortex = null;
        material = null;
    }
}

internal sealed class CreatureVoidGateAnimation : MonoBehaviour
{
    private Transform spiral = null!;
    private float start, duration;
    private bool closing;
    private Vector3 initialScale;

    internal void StartGate(Transform layer, float seconds, bool close)
    {
        spiral = layer;
        start = Time.time;
        duration = seconds;
        closing = close;
        initialScale = transform.localScale;
    }

    private void Update()
    {
        float t = Mathf.Clamp01((Time.time - start) / duration);
        spiral.localRotation = Quaternion.AngleAxis(360f * (t + t * t), Vector3.up);
        spiral.localScale = Vector3.one * Mathf.Lerp(1f, 0.22f, t);
        if (closing) transform.localScale = initialScale * (1f - t * t);
    }
}
