using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Mono.Cecil;
using MonoMod.Utils;
using UnityEngine;

// Use the compiled validation paths and the original ZPackage/ZDO types. Substitute
// peer delivery and native Unity rendering only at the edge of each test.
internal static class ModifierEffectContracts
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly Vector3 Position = new(1f, 2f, 3f);
    private static readonly Dictionary<MethodInfo, MethodInfo> Copies = new();
    private static int Checks, Bursts;
    private static bool Server;
    private static readonly ZNet Net = New<ZNet>();
    private static readonly ZDOMan World = New<ZDOMan>();
    private static readonly ZDO Source = New<ZDO>();
    private static readonly ZDO Defender = New<ZDO>();
    private static readonly ZNetPeer BlockingPeer = New<ZNetPeer>();
    private static ZPackage? Relayed;
    private static int Pairs;
    private static bool Eligible;

    internal static void Run(Assembly plugin)
    {
        Type modifiers = plugin.GetType("CreatureManager.CreatureModifierManager", true)!;
        CheckVoidcallerCooldown(plugin);
        CheckFixedBlinkEffect(modifiers);
        CheckBursts(plugin);
        CheckDeliveryRoutes(modifiers);
        CheckHealReceipts(plugin);
        System.Console.WriteLine($"Modifier FX: {Checks} checks passed for Blink, Voidcaller, combat relay, cooldowns and healing receipts.");
    }

    private static void CheckBursts(Assembly plugin)
    {
        Type fx = plugin.GetType("CreatureManager.CreatureCombatEffects", true)!;
        MethodInfo accept = fx.GetMethod("Accept", All)!;
        Type stage = accept.GetParameters()[1].ParameterType;
        void Reset() => fx.GetMethod("Reset", All)!.Invoke(null, null);
        foreach (var (name, gap) in new[] { ("Vortex", .15), ("Reflection", .15), ("Vampiric", .30), ("Reaping", .25), ("Deathward", 0d) })
        {
            object kind = Enum.Parse(stage, name);
            bool Accept(double t) => (bool)accept.Invoke(null, new[] { Source.m_uid, kind, t, 100d, false })!;
            Require(Accept(100) && !Accept(100) && !Accept(99), name + " rejects duplicate and out-of-order events");
            if (gap > 0) Require(!Accept(100 + gap - .01), name + " suppresses repeated effects");
            Require(Accept(100 + gap + .01), name + " resumes independently");
        }
        Reset();
        MethodInfo receive = Copy(fx.GetMethod("Receive", All)!);
        void Send(string name, long sender = 821, ushort revision = 7, double time = 100, float x = 0)
        {
            var p = new ZPackage();
            p.Write(Convert.ToByte(Enum.Parse(stage, name)));
            p.Write(Source.m_uid);
            p.Write(revision);
            p.Write(time);
            p.Write(new Vector3(x, 0, 0));
            p.SetPos(0);
            receive.Invoke(null, new object[] { Net, sender, p });
        }
        Server = true;
        Relayed = null;
        BlockingPeer.m_characterID = ZDOID.None;
        Send("Reaping");
        const long original = (1L << 22) | (1L << 5) | (1L << 2);
        int maskKey = "CreatureManager_ModifierMask64".GetStableHashCode();
        ZDOExtraData.Set(Source.m_uid, maskKey, original);
        Send("Juggernaut");
        Send("Omen");
        Send("Chameleon");
        Send("Blamer");
        Send("Undodgeable");
        Send("Vortex");
        Send("Reflection");
        Send("Reaping", 822);
        Send("Reaping", revision: 9);
        Send("Reaping", time: 96);
        Send("Reaping", x: float.NaN);
        Send("Reaping", x: 21);
        Require(Bursts == 0 && Relayed == null, "only recent nearby events from an eligible owner can relay");
        foreach (string name in new[] { "Reaping", "Vampiric", "Deathward" })
        {
            int count = Bursts;
            Send(name);
            Send(name);
            Send(name, time: 100.4); // Changing the sender clock cannot bypass the server interval.
            Require(Bursts == count + 1 && Relayed != null, name + " relayed exactly once");
            Relayed = null;
        }
        ZDOExtraData.Set(Source.m_uid, maskKey, original | (1L << 4) | (1L << 26) | (1L << 29) | (1L << 32));
        int beforeRetired = Bursts;
        Send("14");
        Require(Bursts == beforeRetired && Relayed == null && Convert.ToByte(Enum.Parse(stage, "Juggernaut")) == 15,
            "Retired Homing packets must not play or become another effect");
        foreach (string name in new[] { "Undodgeable", "Unflinching", "Regenerating" })
        {
            int count = Bursts;
            Send(name, 822);
            Send(name, revision: 6);
            if (name == "Undodgeable") Send(name, time: 99.5);
            Require(Bursts == count && Relayed == null, name + " rejects stale or unauthorized signals");
            Send(name);
            Send(name, time: 100.02);
            Require(Bursts == count + 1 && Relayed != null, name + " accepted once per burst");
            Relayed = null;
        }
        int prior = Bursts;
        Defender.m_uid = new ZDOID(87412, 672u);
        BlockingPeer.m_characterID = Defender.m_uid;
        ZDOExtraData.SetOwner(Defender.m_uid, ZDOID.AddUser(822));
        typeof(ZDO).GetProperty("Owned", All)!.SetValue(Defender, true);
        var position = typeof(ZDO).GetField("m_position", All)!;
        Send("Parry", 821); // Owning the attacking creature does not authorize a player's block.
        position.SetValue(Defender, Vector3.right * 101f);
        Send("Parry", 822);
        Require(Bursts == prior && Relayed == null, "parry requires the nearby defender's owner");
        position.SetValue(Defender, Vector3.right * 26f);
        Send("Parry", 822);
        Send("Parry", 822);
        Require(Bursts == prior + 1 && Relayed != null, "ranged parry can be confirmed by a different peer exactly once");
        Relayed = null;
        ZDOExtraData.Set(Source.m_uid, maskKey, original);
        Reset();
        Server = false;
        int before = Bursts;
        foreach (string name in new[] { "Omen", "Juggernaut", "Vampiric" })
        {
            Send(name, 42);
            Send(name, 42);
        }
        Require(Bursts == before + 3 && Relayed == null, "server confirmations render once without echo");
        Reset();
    }

    private static readonly ZRoutedRpc Router = New<ZRoutedRpc>();
    private static readonly Transform Body = New<Transform>();
    private static int Announcements, Displays;
    private static ZPackage? BroadcastPacket;

    private static void CheckDeliveryRoutes(Type modifiers)
    {
        foreach (bool deathward in new[] { true, false })
        {
            string play = deathward ? "PlayDeathwardTriggerEffects" : "BroadcastReapingFeedback";
            string receive = deathward ? "RPC_DeathwardEffect" : "RPC_ReapingFeedback";
            object[] args = deathward ? new object[] { Source, Position } : new object[] { New<Character>(), false };
            var send = Copy(modifiers.GetMethod(play, All)!);
            var handler = Copy(modifiers.GetMethod(receive, All)!);
            Announcements = Displays = 0;
            BroadcastPacket = null;
            Server = false;
            send.Invoke(null, args);
            Require(Announcements == 1 && Displays == 0 && BroadcastPacket == null, play + " client uses owner path once");
            Server = true;
            send.Invoke(null, args);
            Require(Announcements == 1 && Displays == 0 && BroadcastPacket != null, play + " server uses only the routed event");
            Server = false;
            ZPackage packet = new(BroadcastPacket!.GetArray());
            handler.Invoke(null, new object[] { 17L, packet });
            Require(packet.GetPos() == 0 && Displays == 0, receive + " rejects a non-server sender");
            handler.Invoke(null, new object[] { 42L, packet });
            Require(Displays == 1 && Announcements == 1 && packet.GetPos() == packet.Size(), receive + " consumes once without re-broadcast");
        }
    }

    private static ZRoutedRpc GetRouter() => Router;
    private static Transform TransformOf(Component _) => Body;
    private static Vector3 Scale(Transform _) => Vector3.one;
    private static Vector3 Center(Character _) => Position;
    private static ZDOID Id(Character _) => Source.m_uid;
    private static bool Trusted(long sender) => sender == 42L;
    private static void Broadcast(ZRoutedRpc _, long receiver, string name, object[] args)
    {
        Require(BroadcastPacket == null && receiver == ZRoutedRpc.Everybody, "one broadcast for an accepted event");
        BroadcastPacket = (ZPackage)args[0];
    }
    private static void Announce(int kind, ZDO source, Vector3 position)
    {
        Require(source == Source && position == Position, "retain the source on owner relays");
        Announcements++;
    }
    private static void Display(int kind, ZDOID id, Vector3 position, Vector3 direction)
    {
        Require(id == Source.m_uid && position == Position, "retain the source on server events");
        Displays++;
    }

    private static readonly ZNetView View = New<ZNetView>();
    private static bool LocalOwner;
    private static float Health;
    private static int HealCalls, Played;
    private static object[]? Confirmation;

    private static void CheckHealReceipts(Assembly plugin)
    {
        Type fx = plugin.GetType("CreatureManager.CreatureVampiricFeedback", true)!;
        MethodInfo Method(string name) => Copy(fx.GetMethod(name, All)!);
        Character mob = New<Character>();
        void Heal() => Method("Heal").Invoke(null, new object[] { mob, 16f });
        LocalOwner = true;
        Health = 97f;
        Heal();
        Heal();
        Require(Health == 100f && HealCalls == 2 && Played == 1 && Confirmation == null,
            "one original heal per hit, a partial gain plays and full health stays silent");
        LocalOwner = false;
        Health = 80f;
        Heal();
        Require(Health == 80f && HealCalls == 3 && Played == 1 && Confirmation != null,
            "a non-owner sends a marker and cannot play a speculative heal");
        Require(Confirmation!.Length == 3 && (float)Confirmation[0] == 16f && (int)Confirmation[1] == 7 &&
                (double)Confirmation[2] == 100d, "marker matches amount, owner revision and clock");
        LocalOwner = true;
        void ReceiveHeal(float gain, bool ranOriginal = true)
        {
            object[] args = { mob, 231L, true, 0f };
            Method("Prefix").Invoke(null, args);
            Health += gain;
            Method("Postfix").Invoke(null, new object[] { mob, 231L, 16f, args[3], ranOriginal });
        }
        void Confirm(long sender = 231, int rev = 7, float amount = 16, double sent = 100) =>
            Method("Confirm").Invoke(null, new object[] { mob, sender, amount, rev, sent });
        Confirm();
        ReceiveHeal(0);
        Confirm();
        ReceiveHeal(1, false);
        Confirm();
        Require(Played == 1, "missing, rejected or skipped heals produce no burst");
        ReceiveHeal(16);
        Confirm(999);
        Confirm(rev: 8);
        Confirm(amount: 8);
        Confirm(sent: 90);
        Require(Played == 1, "sender, ownership, amount and time checks");
        Confirm();
        Confirm();
        Require(Played == 2 && HealCalls == 3 && Health == 97f, "only one cosmetic confirmation, no extra heal");
    }

    private static ZNetView GetView(Character _) => View;
    private static bool Valid(ZNetView _) => true;
    private static ZDO GetSource(ZNetView _) => Source;
    private static bool IsOwner(ZDO _) => LocalOwner;
    private static bool IsPlayer(Character _) => false;
    private static float GetHealth(Character _) => Health;
    private static void VanillaHeal(Character _, float amount, bool text)
    {
        HealCalls++;
        if (LocalOwner) Health = Math.Min(100f, Health + amount);
    }
    private static void PlayHeal(Character _, ZDO source) => Played++;
    private static void Marker(ZNetView _, long target, string rpc, object[] args)
    {
        Require(target == Source.GetOwner() && rpc == "CreatureManager_VampiricFeedback", "only the current owner receives the marker");
        Confirmation = args;
    }

    private static void CheckVoidcallerCooldown(Assembly plugin)
    {
        Type ability = plugin.GetType("CreatureManager.CreatureVoidcaller", true)!;
        var blocked = (Dictionary<ZDOID, float>)ability.GetField("BlockedUntil", All)!.GetValue(null)!;
        ZDOID caster = new(87412, 673u);
        MethodInfo check = ability.GetMethod("Blocked", All)!;
        bool Blocked(float now) => (bool)check.Invoke(null, new object[] { caster, now })!;
        Require(!Blocked(100f), "a new caster has no reservation");
        blocked.Add(caster, 130f);
        try
        {
            Require(Blocked(129f) && !Blocked(130f), "Voidcaller cooldown still expires at the exact deadline");
        }
        finally { blocked.Remove(caster); }
    }

    private static void CheckFixedBlinkEffect(Type modifiers)
    {
        Type blink = modifiers.Assembly.GetType("CreatureManager.CreatureBlinkEffects", true)!;
        Require(modifiers.Assembly.GetManifestResourceNames().Contains("CreatureManager.cm_modifier_fx"),
            "the final assembly includes the shared local FX bundle");
        Source.m_uid = new ZDOID(87412, 671u);
        const long owner = 821L;
        ZDOExtraData.SetOwner(Source.m_uid, ZDOID.AddUser(owner));
        typeof(ZDO).GetProperty("Owned", All)!.SetValue(Source, true);
        Source.OwnerRevision = 7;
        MethodInfo receive = Copy(blink.GetMethod("Receive", All)!);
        MethodInfo emit = Copy(blink.GetMethod("OnTeleported", All)!);
        Server = true;
        Relayed = null;
        Pairs = 0;
        emit.Invoke(null, new object[] { Source, Position, Position + Vector3.right });
        Require(Relayed != null && Pairs == 1, "host plays once and delivers one pair");
        byte[] bytes = Relayed!.GetArray();
        void Send(long sender, byte[]? data = null) =>
            receive.Invoke(null, new object[] { Net, sender, new ZPackage(data ?? bytes) });
        Relayed = null;
        Pairs = 0;
        Eligible = true;
        Send(owner + 1);
        Source.OwnerRevision++;
        Send(owner);
        Source.OwnerRevision--;
        Send(owner, bytes.Take(bytes.Length - 1).ToArray());
        Send(owner, bytes.Concat(new byte[] { 0 }).ToArray());
        foreach (double timestamp in new[] { 87d, 108d, double.NaN })
        {
            var stale = new ZPackage(bytes.ToArray());
            stale.SetPos(14);
            stale.Write(timestamp);
            Send(owner, stale.GetArray());
        }
        Eligible = false;
        Send(owner);
        Require(Relayed == null && Pairs == 0, "ignore wrong peer, owner revision, size, time or missing modifier");
        Eligible = true;
        Send(owner);
        Send(owner);
        Require(Relayed != null && Pairs == 1, "one accepted report despite repeated delivery");
        blink.GetMethod("Reset", All)!.Invoke(null, null);
        Server = false;
        Eligible = false;
        Pairs = 0;
        Relayed = null;
        Send(42L);
        Send(42L);
        Require(Relayed == null && Pairs == 1, "observer can play once with no local creature and cannot re-broadcast");
        blink.GetMethod("Reset", All)!.Invoke(null, null);

        // A saved v2 snapshot must still load even when it contains the now-inert key.
        var snapshot = new ZPackage();
        snapshot.Write(2);
        for (int section = 0; section < 3; section++) snapshot.Write(0);
        snapshot.Write(1);
        snapshot.Write("CreatureManager_ModifiersApplied".GetStableHashCode());
        snapshot.Write(1);
        snapshot.Write(0);
        snapshot.Write(1);
        snapshot.Write("CreatureManager_BlinkStartEffect".GetStableHashCode());
        snapshot.Write("blob_aoe");
        snapshot.Write(0);
        object?[] args = { Convert.ToBase64String(snapshot.GetArray()), null, null };
        Require((bool)modifiers.GetMethod("TryDeserializeModifierState", All)!.Invoke(null, args)!,
            "legacy Blink effect does not invalidate the saved modifier snapshot: " + args[2]);

        using var module = ModuleDefinition.ReadModule(modifiers.Assembly.Location);
        var type = module.GetType(modifiers.FullName);
        Require(!type.Methods.Where(m => m.HasBody && !m.IsConstructor).SelectMany(m => m.Body.Instructions)
                .Any(i => i.Operand is MethodReference m && m.Name == "get_StartEffect" ||
                          i.Operand is string text && text == "CreatureManager_BlinkStartEffect"),
            "runtime never consumes old DTO or stored Blink effect names");
    }
    private static T New<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    private static void Require(bool value, string message)
    {
        Checks++;
        if (!value) throw new InvalidOperationException("Modifier FX: " + message);
    }
    private static MethodInfo Copy(MethodInfo source)
    {
        if (Copies.TryGetValue(source, out MethodInfo found)) return found;
        using var copy = new DynamicMethodDefinition(source);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
        copy.OwnerType = typeof(ModifierEffectContracts);
        foreach (var instruction in copy.Definition.Body.Instructions)
        {
            if (instruction.Operand is not MethodReference method) continue;
            if (method.DeclaringType.Name == "CreatureModifierManager" && method.Name == "ApplyReapingFeedbackLocal")
            {
                instruction.Operand = copy.Module.ImportReference(Copy((MethodInfo)method.ResolveReflection()));
                continue;
            }
            string? boundary = method.DeclaringType.FullName switch
            {
                "UnityEngine.Object" => method.Name switch
                {
                    "op_Inequality" => nameof(Different), "op_Equality" => nameof(Equal), "op_Implicit" => nameof(Alive), _ => null
                },
                "CreatureManager.CreatureLevelManager" when method.Name == "GetValidView" => nameof(GetView),
                "CreatureManager.CreatureVampiricFeedback" when method.Name == "Play" => nameof(PlayHeal),
                "ZNetView" when method.Name == "IsValid" => nameof(Valid),
                "ZNetView" when method.Name == "GetZDO" => nameof(GetSource),
                "ZNetView" when method.Name == "InvokeRPC" => nameof(Marker),
                "ZDO" when method.Name == "IsOwner" => nameof(IsOwner),
                "Character" when method.Name == "IsPlayer" => nameof(IsPlayer),
                "Character" when method.Name == "GetHealth" => nameof(GetHealth),
                "Character" when method.Name == "Heal" => nameof(VanillaHeal),
                "Character" when method.Name == "GetCenterPoint" => nameof(Center),
                "Character" when method.Name == "GetZDOID" => nameof(Id),
                "UnityEngine.Component" when method.Name == "get_transform" => nameof(TransformOf),
                "UnityEngine.Transform" when method.Name == "get_localScale" => nameof(Scale),
                "ZRoutedRpc" when method.Name == "get_instance" => nameof(GetRouter),
                "ZRoutedRpc" when method.Name == "InvokeRoutedRPC" => nameof(Broadcast),
                "CreatureManager.CreatureModifierManager" when method.Name == "IsTrustedServerRpc" => nameof(Trusted),
                "CreatureManager.CreatureCombatEffects" when method.Name == "EmitOwned" => nameof(Announce),
                "CreatureManager.CreatureCombatEffects" when method.Name == "Show" => nameof(Display),
                "ZNet" when method.Name == "get_instance" => nameof(GetNet),
                "ZNet" when method.Name == "IsServer" => nameof(IsServer),
                "ZNet" when method.Name == "GetTimeSeconds" => nameof(Now),
                "ZNet" when method.Name == "GetPeer" => nameof(Peer),
                "UnityEngine.Time" when method.Name == "get_time" => nameof(LocalTime),
                "ZDOMan" when method.Name == "get_instance" => nameof(GetWorld),
                "ZDOMan" when method.Name == "GetZDO" => nameof(FindSource),
                "CreatureManager.CreatureBlinkEffects" when method.Name == "Play" => nameof(ShowPair),
                "CreatureManager.CreatureBlinkEffects" when method.Name == "Relay" => nameof(RelayPair),
                "CreatureManager.CreatureModifierManager" when method.Name == "CanRelayBlink" => nameof(CanRelay),
                "CreatureManager.CreatureCombatEffects" when method.Name == "Render" => nameof(Render),
                "CreatureManager.CreatureCombatEffects" when method.Name == "Relay" => nameof(Relay),
                _ => null
            };
            if (boundary == null) continue;
            instruction.OpCode = Mono.Cecil.Cil.OpCodes.Call;
            instruction.Operand = copy.Module.ImportReference(typeof(ModifierEffectContracts).GetMethod(boundary, All)!);
        }
        return Copies[source] = DMDGenerator<DMDCecilGenerator>.Generate(copy);
    }
    private static bool Different(UnityEngine.Object a, UnityEngine.Object b) => !ReferenceEquals(a, b);
    private static bool Equal(UnityEngine.Object a, UnityEngine.Object b) => ReferenceEquals(a, b);
    private static bool Alive(UnityEngine.Object value) => !ReferenceEquals(value, null);
    private static ZNet GetNet() => Net;
    private static bool IsServer(ZNet _) => Server;
    private static double Now(ZNet _) => 100d;
    private static float LocalTime() => 100f;
    private static ZDOMan GetWorld() => World;
    private static ZNetPeer Peer(ZNet _, long id) => BlockingPeer;
    private static ZDO? FindSource(ZDOMan _, ZDOID id) =>
        id == Source.m_uid ? Source : id == Defender.m_uid && id != ZDOID.None ? Defender : null;
    private static bool CanRelay(ZDO _, Vector3 origin, Vector3 destination) => Eligible;
    private static void ShowPair(ZDOID id, Vector3 origin, Vector3 destination)
    {
        Require(id == Source.m_uid, "Blink body lookup uses the existing source ID");
        Require(origin == Position && destination == Position + Vector3.right, "Blink endpoint order");
        Pairs++;
    }
    private static void RelayPair(ZNet _, long owner, ZPackage packet, Vector3 origin, Vector3 destination)
    {
        Require(Relayed == null, "no duplicate relay");
        Relayed = packet;
    }
    private static void Render(int kind, ZDOID id, Vector3 position, Vector3 direction) => Bursts++;
    private static void Relay(ZNet net, long owner, ZPackage packet, Vector3 position)
    {
        Require(owner == (BlockingPeer.m_characterID == ZDOID.None ? 821 : 822) && Relayed == null,
            "exclude original sender and avoid duplicate delivery");
        Relayed = packet;
    }
}
