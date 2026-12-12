using System;
using System.Collections.Generic;
using UnityEngine;

namespace CreatureManager;

internal static class CreatureNecromancerVisual
{
    private static readonly Dictionary<int, CreatureNecromancerCircle> Circles = new();

    internal static void Update(Character caster, long until, long now, Vector3 point)
    {
        if (!caster) return;
        if (until <= now || !caster.isActiveAndEnabled || !CreatureModifierFx.IsVisible(point))
        {
            if (Circles.Count != 0) Forget(caster);
            return;
        }

        int id = caster.GetInstanceID();
        // A remote observer can miss the zero between two consecutive casts.
        if (Circles.TryGetValue(id, out var previous) && previous != null)
        {
            if (previous.Until == until && previous.Caster == caster) return;
            Forget(caster);
        }

        float remaining = (float)((until - now) / (double)TimeSpan.TicksPerSecond);
        var root = CreatureModifierFx.Play(CreatureModifierFx.Stage.Ritual, point, Quaternion.identity, remaining);
        if (!root) return;
        var circle = root!.AddComponent<CreatureNecromancerCircle>();
        circle.Caster = caster;
        circle.Until = until;
        circle.CasterId = id;
        Circles[id] = circle;
        circle.SetPoint(point);
    }

    internal static void Forget(Character caster)
    {
        if (ReferenceEquals(caster, null) || !Circles.TryGetValue(caster.GetInstanceID(), out var circle)) return;
        Circles.Remove(caster.GetInstanceID());
        if (circle == null) return;
        // A cleared lease can also mean success. Only the raised creature triggers the burst.
        circle.enabled = false;
        if (circle.TryGetComponent(out CreatureModifierFx effect)) effect.FadeRitual();
        else CreatureModifierFx.Remove(circle.gameObject);
    }

    internal static void OnCircleDestroyed(CreatureNecromancerCircle circle)
    {
        if (Circles.TryGetValue(circle.CasterId, out var registered) && ReferenceEquals(registered, circle))
            Circles.Remove(circle.CasterId);
    }

    internal static void Reset()
    {
        foreach (var circle in Circles.Values)
            if (circle) CreatureModifierFx.Remove(circle.gameObject);
        Circles.Clear();
    }

    internal static void Complete(Vector3 position)
    {
        if (CreatureModifierFx.IsVisible(position))
            CreatureModifierFx.Play(CreatureModifierFx.Stage.Raise, position + Vector3.up * .075f, Quaternion.identity, 1.1f);
    }
}

// Only active, visible rituals get an update callback. The mesh and material are shared.
internal sealed class CreatureNecromancerCircle : MonoBehaviour
{
    private static int groundMask;
    internal Character? Caster;
    internal int CasterId;
    internal long Until;
    private Transform? wisps;
    private Vector3 lastPoint;

    internal void SetPoint(Vector3 point)
    {
        if (groundMask == 0)
            groundMask = LayerMask.GetMask("terrain", "piece", "Default", "Default_small", "static_solid");
        wisps = transform.Find("Caster");
        lastPoint = point;
        Vector3 normal = Vector3.up;
        if (Physics.Raycast(point + Vector3.up * 0.7f, Vector3.down, out RaycastHit hit, 2f, groundMask,
                QueryTriggerInteraction.Ignore) && hit.normal.y > 0.35f)
        {
            point = hit.point;
            normal = hit.normal;
        }
        transform.SetPositionAndRotation(point + normal * 0.075f, Quaternion.FromToRotation(Vector3.up, normal));
    }

    private void LateUpdate()
    {
        if (Caster == null || !Caster.isActiveAndEnabled || !CreatureModifierFx.IsVisible(lastPoint))
        {
            CreatureModifierFx.Remove(gameObject);
            return;
        }
        if (wisps) wisps!.position = Caster.GetCenterPoint();
    }

    private void OnDestroy() => CreatureNecromancerVisual.OnCircleDestroyed(this);
}
