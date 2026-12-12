using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using MonoMod.Utils;
using UnityEngine;

internal static class NecromancerWireContracts
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly ZDOID Caster = new(77L, 12U), Corpse = new(79L, 15U);
    private static readonly Vector3 Point = new(12f, 2f, -4f);
    private static int offers;
    private static bool localRequired;
    private static object? confirmed;

    internal static void Run(Assembly plugin)
    {
        Type deaths = plugin.GetType("CreatureManager.CreatureNecromancerDeaths", true)!;
        MethodInfo parse = StubCall(deaths.GetMethod("ReceiveOffer", Static)!, deaths, "Deliver", nameof(Offer));
        void Parse(ZPackage packet) { packet.SetPos(0); parse.Invoke(null, new object[] { packet }); }
        int max = (int)deaths.GetField("MaxSnapshot", Static)!.GetRawConstantValue()!;
        ZPackage Packet(string snapshot, bool trailer = false, bool requireLocal = false)
        {
            var pkg = new ZPackage();
            pkg.Write(Caster); pkg.Write(Corpse); pkg.Write(329621); pkg.Write(4); pkg.Write(Point);
            pkg.Write((int)Character.Faction.Undead); pkg.Write(requireLocal); pkg.Write(snapshot);
            if (trailer) pkg.Write(1);
            return pkg;
        }
        offers = 0;
        Parse(Packet("state"));
        Require(offers == 1 && !localRequired, "server-confirmed offer reaches the correct caster/prefab/level/faction");
        Parse(Packet("state", requireLocal: true));
        Require(offers == 2 && localRequired, "owner-local offer retains its mandatory death-observation flag");
        Parse(Packet("state", true));
        Parse(Packet(new string('x', max + 1)));
        Parse(new ZPackage(Packet("state").GetArray().Take(17).ToArray()));
        Require(offers == 2, "trailing, oversized and truncated payloads never reach the spawn boundary");

        Type deathPatch = plugin.GetType("CreatureManager.CreatureNecromancerDeathPatch", true)!;
        MethodInfo post = StubCall(deathPatch.GetMethod("Postfix", Static)!, deaths, "Confirm", nameof(Confirm));
        var record = FormatterServices.GetUninitializedObject(deaths.GetNestedType("LocalDeath", BindingFlags.NonPublic)!);
        confirmed = null;
        post.Invoke(null, new object[] { record, false });
        Require(confirmed == null, "skipped vanilla OnDeath cannot confirm a corpse");
        post.Invoke(null, new object[] { record, true });
        Require(ReferenceEquals(confirmed, record), "completed vanilla OnDeath hands its own prefix state to confirmation");
        System.Console.WriteLine("Necromancer wire contracts passed: original ZPackage offer, malformed payload rejection, and original-run gate on the Character.OnDeath postfix.");
    }

    private static MethodInfo StubCall(MethodInfo original, Type owner, string called, string stub)
    {
        using var copy = new DynamicMethodDefinition(original);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
        copy.OwnerType = typeof(NecromancerWireContracts);
        var call = copy.Definition.Body.Instructions.Single(i => i.Operand is Mono.Cecil.MethodReference m &&
            m.DeclaringType.FullName == owner.FullName && m.Name == called);
        call.Operand = copy.Module.ImportReference(typeof(NecromancerWireContracts).GetMethod(stub, Static)!);
        return copy.Generate();
    }

    private static void Offer(ZDOID caster, ZDOID corpse, int prefab, int level, Vector3 position, string snapshot, Character.Faction faction, bool requireLocal)
    {
        localRequired = requireLocal;
        if (caster == Caster && corpse == Corpse && prefab == 329621 && level == 4 &&
            position.Equals(Point) && snapshot == "state" && faction == Character.Faction.Undead) ++offers;
        else offers += 100;
    }

    private static void Confirm(object? record) => confirmed = record;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Necromancer wire contract failed: " + message);
    }
}
