using System;
using System.Reflection;
using System.Runtime.Serialization;
using UnityEngine;

// Exercise the built plugin, real ZDO storage and real ZPackage framing without starting a world.
internal static class RecentContributionContracts
{
    private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run(Assembly plugin)
    {
        Type karma = plugin.GetType("CreatureManager.CreatureKarmaManager", true)!;
        Type record = karma.GetNestedType("RecentContributions", All)!;
        MethodInfo Method(string name) => karma.GetMethod(name, All)!;
        ZDOID p1 = new(1751L, 1), p2 = new(1752L, 2), ally = new(1753L, 3);
        const long second = TimeSpan.TicksPerSecond;
        var victim = new ZDO { m_uid = new ZDOID(1754L, 765), Persistent = false };
        var receivingOwner = new ZDO { m_uid = victim.m_uid };
        FieldInfo netField = typeof(ZNet).GetField("m_instance", All)!;
        FieldInfo serverMode = typeof(ZNet).GetField("m_isServer", All)!;
        FieldInfo manField = typeof(ZDOMan).GetField("s_instance", All)!;
        FieldInfo disabledSession = karma.GetField("disabledSession", All)!, cutoff = karma.GetField("disabledAt", All)!;
        object? previousSession = disabledSession.GetValue(null), previousCutoff = cutoff.GetValue(null);
        object? netBefore = netField.GetValue(null), serverBefore = serverMode.GetValue(null), manBefore = manField.GetValue(null);
        try
        {
            netField.SetValue(null, FormatterServices.GetUninitializedObject(typeof(ZNet)));
            serverMode.SetValue(null, true);
            manField.SetValue(null, FormatterServices.GetUninitializedObject(typeof(ZDOMan)));
            void Hit(long session, long t, ZDOID source, bool player) =>
                Method("WriteContribution").Invoke(null, new object[] { victim, session, t, source, player });
            object Read(long session, long death) => Method("ReadContributions").Invoke(null, new object[] { receivingOwner, session, death })!;
            bool Has(object r, string name) => (bool)record.GetProperty(name, All)!.GetValue(r)!;
            ZDOID Id(object r, string name) => (ZDOID)record.GetField(name, All)!.GetValue(r)!;
            void Require(bool valid, string why) { if (!valid) throw new InvalidOperationException("Contribution: " + why); }
            long Stamp(object r, string name) => (long)record.GetField(name, All)!.GetValue(r)!;
            Hit(40, 1, p1, true);
            uint revision = victim.DataRevision;
            Require(revision > 0 && Stamp(Read(40, 1), "PlayerTime") == 1, "first contributing hit may occur before 1s");
            Hit(40, second, p1, true);
            Require(victim.DataRevision == revision, "same source at 1 tick before refresh adds no ZDO revision");
            Hit(40, second + 1, p1, true);
            Require(victim.DataRevision == revision + 1 && Stamp(Read(40, second + 1), "PlayerTime") == second + 1,
                "at exactly 1s only the timestamp advances");
            Hit(40, second + 2, p2, true);
            Hit(40, second + 3, p1, true);
            Require(Id(Read(40, second + 3), "PlayerId") == p1 && Stamp(Read(40, second + 3), "PlayerTime") == second + 3,
                "A to B to A changes immediately, even within a single interval");
            Hit(40, second + 4, ally, false);
            revision = victim.DataRevision;
            Hit(40, second + 5, ally, false);
            Hit(40, second + 6, p1, true);
            Require(victim.DataRevision == revision, "pet and real-player writes throttle independently");
            Hit(40, second + 7, p2, false);
            Require(Id(Read(40, second + 7), "AllyId") == p2 && Id(Read(40, second + 7), "PlayerId") == p1,
                "changed ally replaces only the ally slot immediately");
            Hit(40, second, p1, true);
            Require(Stamp(Read(40, second), "PlayerTime") == second, "clock rollback does not swallow a new hit");
            disabledSession.SetValue(null, 40L);
            cutoff.SetValue(null, second);
            Hit(40, second + 1, p1, true);
            Require(Stamp(Read(40, second + 1), "PlayerTime") == second + 1, "withdrawn pre-Off timestamp cannot throttle new hit");
            Hit(41, second + 2, p1, true);
            object freshSession = Read(41, second + 2);
            Require(Stamp(freshSession, "PlayerTime") == second + 2 && !Has(freshSession, "HasAlly"),
                "new session admits the first hit without retaining the old ally");
            Hit(41, second, p1, true);
            Hit(41, 2 * second, p2, true);
            Hit(41, 20 * second, ally, false);
            object boundary = Read(41, 63 * second);
            Require(Has(boundary, "HasPlayer") && Has(boundary, "HasAlly") && Id(boundary, "PlayerId") == p2 &&
                Id(boundary, "AllyId") == ally, "handoff retains the last player at exactly 61s");
            object expired = Read(41, 63 * second + 1);
            Require(!Has(expired, "HasPlayer") && Has(expired, "HasAlly"), "61s plus one tick expires player despite newer ally");
            Require(!Has(Read(41, second), "HasPlayer") && !Has(Read(42, 30 * second), "HasPlayer"), "future and old-session marks rejected");
            var pkg = new ZPackage();
            record.GetField("PlayerNearAtDeath", All)!.SetValue(boundary, true);
            record.GetMethod("Write", All)!.Invoke(boundary, new object[] { pkg });
            pkg.SetPos(0);
            object wire = record.GetMethod("Read", All)!.Invoke(null, new object[] { pkg })!;
            Require(pkg.GetPos() == pkg.Size() && Has(wire, "HasPlayer") && Has(wire, "HasAlly") && Id(wire, "PlayerId") == p2 &&
                (bool)record.GetField("PlayerNearAtDeath", All)!.GetValue(wire)!, "owner report preserves identity, times and death-time range");
            bool Consistent(object credit) => (bool)Method("ConsistentSource").Invoke(null, new object[] { victim, credit, true })!;
            Require(Consistent(boundary), "replicated matching player accepted");
            Hit(41, 2 * second, p1, true);
            Require(!Consistent(boundary), "different player at same timestamp fails closed");
            Hit(41, 3 * second, p2, true);
            Require(!Consistent(boundary), "older reported timestamp cannot override newer server record");
            foreach (string key in new[] { "AnimatedDeathTime", "AnimatedDeathPosition", "AnimatedPlayerNear" })
            {
                int hash = (int)karma.GetField(key, All)!.GetValue(null)!;
                if (key == "AnimatedDeathTime") victim.Set(hash, 63 * second);
                if (key == "AnimatedDeathPosition") victim.Set(hash, Vector3.zero);
                if (key == "AnimatedPlayerNear") victim.Set(hash, true);
            }
            bool MatchesFrozen() => (bool)Method("MatchesAnimatedDeath").Invoke(null, new object[] { receivingOwner, wire })!;
            Require(MatchesFrozen(), "replicated animated death snapshot allows delayed report");
            Method("ClearAnimatedDeath").Invoke(null, new object[] { victim });
            Require(!MatchesFrozen(), "recovery invalidates the prior animated death");
            Hit(42, 10 * second, ally, false);
            Require(!Has(Read(42, 11 * second), "HasPlayer") && Has(Read(42, 11 * second), "HasAlly"), "new session's first pet cannot resurrect a player");
            CheckVoidcaller(plugin);
        }
        finally
        {
            disabledSession.SetValue(null, previousSession);
            cutoff.SetValue(null, previousCutoff);
            netField.SetValue(null, netBefore);
            serverMode.SetValue(null, serverBefore);
            manField.SetValue(null, manBefore);
        }
        System.Console.WriteLine("OK recent Karma/Omen contributions: original ZDO revisions, refresh/grace boundaries, authority handoff, RPC, conflicts and animated death snapshots");
    }

    private static void CheckVoidcaller(Assembly plugin)
    {
        Type gate = plugin.GetType("CreatureManager.CreatureVoidcaller", true)!;
        MethodInfo Method(string name) => gate.GetMethod(name, All)!;
        var write = (Action<ZDO, long, long, ZDOID>)Method("RecordAttack").CreateDelegate(typeof(Action<ZDO, long, long, ZDOID>));
        var read = (Func<ZDO, long, byte[]?>)Method("ReadAttackers").CreateDelegate(typeof(Func<ZDO, long, byte[]>));
        var eligible = (Func<byte[]?, ZDOID, long, bool>)Method("IsRecentAttacker").CreateDelegate(typeof(Func<byte[], ZDOID, long, bool>));
        const long second = TimeSpan.TicksPerSecond;
        const long session = 51;
        var caster = new ZDO { m_uid = new ZDOID(512, 100) };
        var nextOwner = new ZDO { m_uid = caster.m_uid, OwnerRevision = 2 };
        ZDOID archer = new(513, 1), melee = new(514, 1), spectator = new(513, 2);
        bool Qualifies(ZDOID player, long now) => eligible(read(nextOwner, session), player, now);
        void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException("Voidcaller: " + message); }

        Require(!Qualifies(archer, second), "idle caster has no eligible attackers");
        write(caster, session, second, archer);
        uint revision = caster.DataRevision;
        write(caster, session, second, archer);
        Require(caster.DataRevision == revision, "direct and elemental components share one write");
        write(caster, session, 10 * second, melee);
        Require(Qualifies(archer, 61 * second) && Qualifies(melee, 61 * second) && !Qualifies(spectator, 61 * second),
            "distinct player IDs survive handoff and a later melee hit does not displace the archer");
        Require(!Qualifies(archer, 61 * second + 1) && Qualifies(melee, 61 * second + 1) && !Qualifies(melee, 9 * second),
            "independent expiry at exactly 60 seconds without Karma grace or future hits");

        write(nextOwner, session, 65 * second, archer);
        write(nextOwner, session, 65 * second, melee);
        Require(Qualifies(archer, 125 * second) && Qualifies(melee, 125 * second),
            "different players hitting in the same tick both refresh");
        Require(read(caster, session + 1) == null, "a restarted server cannot reuse old hits");
        write(caster, session + 1, 66 * second, melee);
        Require(!eligible(read(caster, session + 1), archer, 67 * second), "new session starts with one attacker");
        int key = (int)gate.GetField("AttackersKey", All)!.GetValue(null)!;
        caster.Set(key, new byte[29]);
        Require(read(caster, session + 1) == null, "malformed fields fail closed");
        write(caster, session, second, melee);
        Method("ClearAttackers").Invoke(null, new object[] { caster });
        Require(!Qualifies(melee, second), "replacement modifiers begin with no combat history");
        System.Console.WriteLine("OK Voidcaller attackers: distinct IDs, simultaneous hits, 60-second expiry, handoff, session and modifier reset.");
    }
}
