using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using MonoMod.Utils;
using UnityEngine;

internal static class VoidcallerContracts
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static int cancellations;

    internal static void Run(Assembly plugin)
    {
        Type manager = plugin.GetType("CreatureManager.CreatureModifierManager", true)!;
        var power = manager.GetMethod("ResolveModifierPower", Static)!;
        Require((float)power.Invoke(null, new object?[] { "voidcaller", 45f })! == 45f &&
            (float)power.Invoke(null, new object?[] { "voidcaller", null })! == 25f, "seconds must not be clamped as a fraction");

        Type ability = plugin.GetType("CreatureManager.CreatureVoidcaller", true)!;
        MethodInfo circle = ability.GetMethod("InCircle", Static)!;
        Vector3 feet = new(17f, 5008f, -42f);
        bool Inside(Vector3 offset, float radius = 2.5f) => (bool)circle.Invoke(null, new object[] { feet + offset, feet, radius })!;
        Require(!Inside(new Vector3(0, 0, 3.5f), 3f) && Inside(new Vector3(0, 0, 3.5f), 4f) &&
            !Inside(new Vector3(3, 0, 4), 4f) && Inside(new Vector3(3, 5, 4), 5f) &&
            !Inside(new Vector3(3, 5.01f, 4), 8f), "role-specific XZ circles retain the fixed vertical limit");
        Require(Inside(new Vector3(1.5f, 5f, 2f)) && Inside(new Vector3(0f, -5f, 2.5f)) &&
            Inside(new Vector3(0f, 3f, 0f)), "inclusive independent horizontal and vertical limits at the original feet");
        Require(!Inside(new Vector3(1.51f, 0f, 2f)) && !Inside(new Vector3(0f, 5.01f, 0f)) &&
            !Inside(new Vector3(0f, -5.01f, 0f)) && !Inside(new Vector3(float.NaN, 0f, 0f)) &&
            !Inside(new Vector3(0f, float.NaN, 0f)), "reject either exceeded limit and invalid coordinates");

        MethodInfo range = NecromancerContracts.CopyNavigation(ability.GetMethod("WithinRange", Static)!);
        bool Eligible(Vector3 a, Vector3 b) => (bool)range.Invoke(null, new object[] { a, b })!;
        Require(Eligible(Vector3.zero, new Vector3(64, 0, 0)) && Eligible(Vector3.zero, new Vector3(0, 64, 0)) &&
            Eligible(Vector3.zero, new Vector3(36, 0, 48)) && !Eligible(Vector3.zero, new Vector3(64.01f, 0, 0)) &&
            !Eligible(Vector3.zero, new Vector3(60, 24, 0)) && !Eligible(Vector3.zero, new Vector3(0, float.NaN, 0)),
            "outdoor gates allow adjacent zones within 64 m including elevation");
        Vector3 dungeon = new(-16, 5000, 0);
        Require(Eligible(dungeon, new Vector3(16, 5032, 0)) && !Eligible(dungeon, new Vector3(16.1f, 5000, 0)) &&
            !Eligible(dungeon, new Vector3(0, 4967, 0)) &&
            !Eligible(new Vector3(31, 5000, 3), new Vector3(33, 5000, 3)) &&
            !Eligible(new Vector3(0, 3000, 0), new Vector3(0, 3001, 0)),
            "dungeon gates retain independent 32 m limits and never cross zones or the interior boundary");

        var flash = (Func<Vector3, float, bool, bool>)ability.GetMethod("ValidFlashOffset", Static)!
            .CreateDelegate(typeof(Func<Vector3, float, bool, bool>));
        // 30 m above the terrain, a gate 8 m above the landing surface is 22 m below the caster.
        Require(flash(new Vector3(0f, -22f, 8.5f), 8f, false) &&
            !flash(new Vector3(0f, -22f, 8.5f), 8f, true), "only outdoor gates accept a deep exit");
        Require(!flash(new Vector3(0, -33f, 0), 8f, false) && !flash(new Vector3(0, 17f, 0), 8f, false) &&
            !flash(new Vector3(25f, 0, 0), 8f, false) && !flash(new Vector3(float.NaN, 0, 0), 8f, false),
            "reject forged exit positions outside the allowed height, horizontal range or finite coordinates");
        var zdo = (ZDO)FormatterServices.GetUninitializedObject(typeof(ZDO));
        zdo.m_uid = new ZDOID(77192, 79u);
        const long sender = 783L;
        ZDOExtraData.SetOwner(zdo.m_uid, ZDOID.AddUser(sender));
        typeof(ZDO).GetProperty("Owned", Instance)!.SetValue(zdo, true);
        zdo.OwnerRevision = 3;
        MethodInfo check = ability.GetMethod("CanContinue", Static)!;
        bool Active(long peer = sender) => (bool)check.Invoke(null, new object[] { zdo, peer, (ushort)3 })!;
        Require(!Active(), "an idle caster cannot start or finish a gate");
        ZDOExtraData.Set(zdo.m_uid, ZDOVars.s_alert, 1);
        Require(Active() && !Active(sender + 1), "only the alerted creature's owner");
        ZDOExtraData.Set(zdo.m_uid, ZDOVars.s_alert, 0);
        Require(!Active(), "loss of alert during warning");
        ZDOExtraData.Set(zdo.m_uid, ZDOVars.s_alert, 1);
        ZDOExtraData.Set(zdo.m_uid, ZDOVars.s_health, 0f);
        Require(!Active(), "death cancels a cast even before despawn");
        ZDOExtraData.Set(zdo.m_uid, ZDOVars.s_health, 100f);
        zdo.OwnerRevision += 2;
        Require(!Active(), "ownership transfer and return must invalidate a pending cast");
        CheckOwnerMessages(ability, zdo.m_uid, sender);
        Type gate = plugin.GetType("CreatureManager.CreatureVoidGate", true)!;
        foreach (string field in new[] { "LastGroundTouch", "MaxAirAltitude", "GroundContact" })
            Require(gate.GetField(field, Static)!.GetValue(null) is Delegate, "original Character field access: " + field);
        System.Console.WriteLine("Voidcaller contracts passed: power, 64 m outdoor and 32 m dungeon targeting, configurable XZ radius and +/-5 m height, dungeon, airborne exit receipts, alert, owner revision, channel confirmation, cancellation and landing fields.");
    }

    private static void CheckOwnerMessages(Type ability, ZDOID id, long owner)
    {
        // Exercise the live matching loop. Replace only the terminal network broadcast.
        var pending = (IList)ability.GetField("Pending", Static)!.GetValue(null)!;
        var castType = ability.GetNestedType("Cast", BindingFlags.NonPublic)!;
        object cast = Activator.CreateInstance(castType, true)!;
        castType.GetField("Source", Instance)!.SetValue(cast, id);
        castType.GetField("Owner", Instance)!.SetValue(cast, owner);
        castType.GetField("Sent", Instance)!.SetValue(cast, 100d);
        castType.GetField("Id", Instance)!.SetValue(cast, 123L);
        castType.GetField("Due", Instance)!.SetValue(cast, 10f);
        var done = (Action<long, long, float>)ability.GetMethod("ChannelDone", Static)!
            .CreateDelegate(typeof(Action<long, long, float>));
        bool Confirmed() => (bool)castType.GetField("Channeled", Instance)!.GetValue(cast)!;
        using var copy = new DynamicMethodDefinition(ability.GetMethod("Cancel", Static)!);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
        copy.OwnerType = typeof(VoidcallerContracts);
        var call = copy.Definition.Body.Instructions.Single(i => i.Operand is Mono.Cecil.MethodReference m && m.Name == "Finish");
        call.Operand = copy.Module.ImportReference(typeof(VoidcallerContracts).GetMethod(nameof(Stopped), Static)!);
        var cancel = copy.Generate();
        void Stop(long peer, double time) => cancel.Invoke(null, new object[] { peer, id, time });
        pending.Add(cast);
        try
        {
            done(owner + 1, 123L, 10f);
            done(owner, 122L, 10f);
            done(owner, 123L, 9f);
            done(owner, 123L, 11.01f);
            Require(!Confirmed(), "foreign, stale, premature and expired confirmations cannot complete the channel");
            done(owner, 123L, 10.05f);
            Require(Confirmed(), "the AI owner's completion reaches the reserved cast");

            cancellations = 0;
            Stop(owner + 1, 100d);
            Stop(owner, 99d);
            Require(cancellations == 0, "foreign and stale cancels ignored");
            Stop(owner, 100d);
            Require(cancellations == 1, "matching cancellation still wins before the server resolves the cast");
            castType.GetField("Resolved", Instance)!.SetValue(cast, true);
            Stop(owner, 100d);
            Require(cancellations == 1, "no second resolution after completion");
        }
        finally { pending.Remove(cast); }
    }

    private static void Stopped(int index, object cast, bool allowed)
    {
        Require(!allowed, "cancellation cannot authorize movement");
        ++cancellations;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Voidcaller contract failed: " + message);
    }
}
