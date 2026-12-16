using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Mono.Cecil;
using MonoMod.Utils;
using UnityEngine;

internal static class AfflictionContracts
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static bool Different(UnityEngine.Object? a, UnityEngine.Object? b) => !ReferenceEquals(a, b);
    private static bool Equal(UnityEngine.Object? a, UnityEngine.Object? b) => ReferenceEquals(a, b);
    private static bool Yes(object value) => true;
    private static bool No(object value) => false;
    private static SEMan Statuses(Character player) => (SEMan)FormatterServices.GetUninitializedObject(typeof(SEMan));
    private static StatusEffect? applied;
    private static Player? localPlayer;
    private static string statusName = "CMS_Disorienting";
    private static string ObjectName(UnityEngine.Object _) => statusName;
    private static StatusEffect? Lookup(SEMan _, int hash) => applied;
    private static StatusEffect? Add(SEMan _, int hash, bool reset, int item, float skill, short variant)
    {
        if (applied is null) return null;
        if (reset) applied.ResetTime();
        return null; // The game's existing-status branch returns null after resetting the timer.
    }

    internal static void Run(Assembly plugin)
    {
        Type status = plugin.GetType("CreatureManager.CreatureAfflictionStatus", true)!;
        Type patch = plugin.GetType("CreatureManager.CreatureDisorientingControlsPatch", true)!;
        MethodInfo postfix = patch.GetMethod("Postfix", Static)!;
        foreach (bool manual in new[] { true, false })
        foreach (bool ranOriginal in new[] { true, false })
        foreach (bool autoRun in new[] { true, false })
        foreach (Vector3 input in new[] { Vector3.zero, Vector3.forward, Vector3.back, Vector3.left, Vector3.right, new Vector3(.28f, .63f, -.45f) })
        {
            object[] args = { manual, ranOriginal, autoRun, input };
            postfix.Invoke(null, args);
            Vector3 expected = manual && ranOriginal && !autoRun ? new Vector3(-input.x, input.y, -input.z) : input;
            Require(expected == (Vector3)args[3], "digital and analog input, autorun and skipped controls");
        }

        var afflicted = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
        var instance = (StatusEffect)FormatterServices.GetUninitializedObject(status);
        instance.m_character = afflicted;
        var active = status.GetField("active", Static)!;
        active.SetValue(null, instance);
        instance.m_ttl = 5f;
        Require(!instance.IsDone(), "immediate onset");
        instance.SetDuration(4.75f);
        CheckRefresh(status, afflicted, instance);
        var releaseMethod = status.GetMethod("Release", BindingFlags.NonPublic | BindingFlags.Instance)!;
        using (var copy = new DynamicMethodDefinition(releaseMethod))
        {
            foreach (var op in copy.Definition.Body.Instructions)
            {
                if (op.Operand is not MethodReference called) continue;
                if (called.DeclaringType.FullName == "UnityEngine.Object" && called.Name == "op_Inequality")
                    op.Operand = copy.Module.ImportReference(typeof(AfflictionContracts).GetMethod(nameof(Different), Static)!);
            }
            MethodInfo release = copy.Generate();
            release.Invoke(null, new object[] { instance });
            release.Invoke(null, new object[] { instance });
        }
        Require(active.GetValue(null) is null, "removal clears the active instance");
        CheckProcChances(plugin);
        CheckConsoleSync(plugin);
        CheckCorrosiveWear(plugin);
        CheckParticleStyles(plugin);
        CheckBlindness(plugin);
        System.Console.WriteLine("Affliction controls, combat duration, console grants, Disruptive costs, six synchronized debuffs, cleanup, nine particle styles and blinded sight contracts passed.");
    }

    private static readonly List<int> GrantedControls = new();
    private static bool GrantControl(Player player, int hash, float duration, float range)
    {
        GrantedControls.Add(hash);
        return true;
    }

    private static float sample;
    private static float Sample(float min, float max) => min + (max - min) * sample;

    private static void CheckProcChances(Assembly plugin)
    {
        Type manager = plugin.GetType("CreatureManager.CreatureModifierManager", true)!;
        Type mask = manager.GetNestedType("ModifierMask", BindingFlags.NonPublic)!;
        object both = Enum.Parse(mask, "Disorienting, Blinding");
        object disorient = Enum.Parse(mask, "Disorienting");
        object blind = Enum.Parse(mask, "Blinding");
        var player = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
        var source = new ZDO { m_uid = new ZDOID(1921L, 766), Persistent = false };
        const string key = "CreatureManager_DisorientingChance";
        using var roll = new DynamicMethodDefinition(manager.GetMethod("RollAffliction", Static)!);
        foreach (var op in roll.Definition.Body.Instructions)
            if (op.Operand is MethodReference called && called.Name == "Range")
                op.Operand = roll.Module.ImportReference(typeof(AfflictionContracts).GetMethod(nameof(Sample), Static)!);
        var check = roll.Generate();
        bool Rolls(object flags, float fraction)
        {
            sample = fraction;
            return (bool)check.Invoke(null, new object[] { source, flags, disorient, key })!;
        }
        Require(Rolls(both, 0.499f) && !Rolls(both, 0.5f) && !Rolls(blind, 0f), "default 50% and absent effect");
        ZDOExtraData.Set(source.m_uid, key.GetStableHashCode(), 25f);
        Require(Rolls(both, 0.249f) && !Rolls(both, 0.25f), "custom per-hit chance");

        using var copy = new DynamicMethodDefinition(manager.GetMethod("RollOnHitAfflictions", Static)!);
        foreach (var op in copy.Definition.Body.Instructions)
            if (op.Operand is MethodReference called && called.Name == "TryApplyControl")
                op.Operand = copy.Module.ImportReference(typeof(AfflictionContracts).GetMethod(nameof(GrantControl), Static)!);
        var apply = copy.Generate();
        void Hit(bool ran = true) => apply.Invoke(null, new object[] { player, source, both, ran });
        try
        {
            ZDOExtraData.Set(source.m_uid, key.GetStableHashCode(), 100f);
            int blindKey = "CreatureManager_BlindingChance".GetStableHashCode();
            ZDOExtraData.Set(source.m_uid, blindKey, 0f);
            Require(Rolls(both, 1f), "guaranteed effect at the inclusive RNG endpoint");
            Hit(false);
            Require(GrantedControls.Count == 0, "skipped hits cannot trigger control effects");
            Hit();
            ZDOExtraData.Set(source.m_uid, blindKey, 100f);
            Hit();
            ZDOExtraData.Set(source.m_uid, key.GetStableHashCode(), 0f);
            Require(!Rolls(both, 0f), "disabled effect at the lower RNG endpoint");
            Hit();
            int d = "CMS_Disorienting".GetStableHashCode();
            int b = "CMS_Blinding".GetStableHashCode();
            Require(GrantedControls.SequenceEqual(new[] { d, d, b, b }),
                "independent controls and immediate reapplication on successive hits");
        }
        finally { GrantedControls.Clear(); }
        CheckCooldownIcons(manager, mask);
        System.Console.WriteLine("Affliction proc chances, repeated hits and Deathward-only cooldown visibility passed.");
    }

    private static ZDO hudSource = null!;
    private static bool HudSource(Character _, out ZDO zdo) { zdo = hudSource; return true; }

    private static void CheckCooldownIcons(Type manager, Type mask)
    {
        long Bits(string names) => Convert.ToInt64(Enum.Parse(mask, names));
        long creature = Bits("Deathward, Blink, Voidcaller");
        long both = Bits("Disorienting, Blinding");
        hudSource = new ZDO { m_uid = new ZDOID(1921L, 768), Persistent = false };
        var id = hudSource.m_uid;
        ZDOExtraData.Set(id, "CreatureManager_ModifiersApplied".GetStableHashCode(), 1);
        ZDOExtraData.Set(id, "CreatureManager_ModifierMask64".GetStableHashCode(), creature | both);
        foreach (string field in new[] { "BlinkPower", "DeathwardHealth", "BlindingRange", "VoidcallerCooldown",
                     "DeathwardNextReadyTime", "BlinkNextTime" })
            ZDOExtraData.Set(id, ("CreatureManager_" + field).GetStableHashCode(), 8f);

        // Model the scene and clock. Blink and Voidcaller keep their icons regardless of cooldown.
        using var copy = new DynamicMethodDefinition(manager.GetMethod("ComputeHudModifierState", Static)!);
        foreach (var op in copy.Definition.Body.Instructions)
        {
            if (op.Operand is not MethodReference method) continue;
            if (method.Name is "GetNetworkTimeSeconds" or "get_time")
            {
                op.OpCode = Mono.Cecil.Cil.OpCodes.Ldc_R4;
                op.Operand = 4f;
                continue;
            }
            string? boundary = method.Name switch
            {
                "TryGetZdo" => nameof(HudSource),
                "AllowsModifierEffects" => nameof(Yes),
                _ => null
            };
            if (boundary != null) op.Operand = copy.Module.ImportReference(typeof(AfflictionContracts).GetMethod(boundary, Static)!);
        }
        MethodInfo hud = copy.Generate();
        void Check(long visible, bool hideDeathward)
        {
            object?[] args = { null, null, null, null, null, null };
            Require((bool)hud.Invoke(null, args)! && Convert.ToInt64(args[1]) == visible &&
                (bool)args[2]! == hideDeathward, "Deathward retains its slot only while charges remain");
        }
        try
        {
            Check(creature | both, true);
            ZDOExtraData.Set(id, "CreatureManager_DeathwardNextReadyTime".GetStableHashCode(), 4f);
            Check(creature | both, false);
            ZDOExtraData.Set(id, "CreatureManager_DeathwardActivationCount".GetStableHashCode(), 3);
            Check((creature & ~Bits("Deathward")) | both, false);
        }
        finally { hudSource = null!; }
    }

    private static void CheckBlindness(Assembly plugin)
    {
        Type view = plugin.GetType("CreatureManager.CreatureBlindingView", true)!;
        Type popup = view.GetNestedType("FloatingText", BindingFlags.NonPublic)!;
        var entries = (HarmonyLib.AccessTools.FieldRef<DamageText, System.Collections.IList>)popup.GetField("Entries", Static)!.GetValue(null)!;
        var position = (HarmonyLib.AccessTools.FieldRef<object, Vector3>)popup.GetField("Position", Static)!.GetValue(null)!;
        Require(popup.GetField("Label", Static)!.GetValue(null) is Delegate, "damage text label accessor on original game DLL");
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        FieldInfo list = typeof(DamageText).GetField("m_worldTexts", fields)!;
        var owner = (DamageText)FormatterServices.GetUninitializedObject(typeof(DamageText));
        var rows = (System.Collections.IList)Activator.CreateInstance(list.FieldType)!;
        var row = Activator.CreateInstance(list.FieldType.GetGenericArguments()[0], true)!;
        row.GetType().GetField("m_worldPos", fields)!.SetValue(row, new Vector3(1, 2, 3));
        rows.Add(row);
        list.SetValue(owner, rows);
        Require(position(entries(owner)[0]) == new Vector3(1, 2, 3), "read the live floating text position through cached accessors");

        var effect = FormatterServices.GetUninitializedObject(view);
        view.GetField("radius", fields)!.SetValue(effect, 4f);
        view.GetField("center", fields)!.SetValue(effect, new Vector3(8, 5000, -11));
        MethodInfo outside = view.GetMethod("Outside", fields)!;
        bool Hidden(Vector3 point) => (bool)outside.Invoke(effect, new object[] { point })!;
        Require(!Hidden(new Vector3(8, 5000, -7)) && Hidden(new Vector3(8, 5000, -6.99f)) &&
                Hidden(new Vector3(8, 5003, -8)), "4 m includes the boundary, with height and dungeon coordinates");
    }

    private static void CheckParticleStyles(Assembly plugin)
    {
        Type visuals = plugin.GetType("CreatureManager.CreatureAfflictionVisual", true)!;
        MethodInfo look = visuals.GetMethod("Look", Static)!;
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var colors = new HashSet<Color32>();
        var statuses = new List<StatusEffect>();
        Type status = plugin.GetType("CreatureManager.CreatureAfflictionStatus", true)!;
        int Mask() => (int)visuals.GetMethod("ActiveMask", Static)!.Invoke(null, new object[] { statuses })!;
        Require(Mask() == 0, "no lingering presentation after removal");
        foreach (string key in new[] { "disorienting", "crippling", "exposed", "weakened", "withered", "disruptive", "adrenalineDrain", "corrosive", "blinding" })
        {
            var effect = (StatusEffect)FormatterServices.GetUninitializedObject(status);
            status.GetField("VisualKey", fields)!.SetValue(effect, key);
            statuses.Add(effect);
            object style = look.Invoke(null, new object[] { key })!;
            T Field<T>(string name) => (T)style.GetType().GetField(name, fields)!.GetValue(style)!;
            Color32 fleck = Field<Color32>("Fleck");
            Require(fleck.a > 0 && colors.Add(fleck) && Field<float>("Size") > 0f, key + " distinct visible motes");
            if (key == "disorienting") continue;
            Vector3 center = Field<Vector3>("Center"), spread = Field<Vector3>("Spread");
            Require(center.y > spread.y && center.y + spread.y < (key == "blinding" ? 2f : 1.8f) && spread.x > 0f && spread.z > 0f &&
                Field<Color32>("Haze").a > 0, key + " body-bound emitter");
        }
        Require(Mask() == 511, "nine concurrent Afflictions fit in the display mask");
        statuses.RemoveAt(0);
        statuses.Add(statuses[0]);
        statuses.Add((StatusEffect)FormatterServices.GetUninitializedObject(typeof(StatusEffect)));
        Require(Mask() == 383, "orbit removed independently, duplicate and unrelated statuses ignored");
        MethodInfo pixels = visuals.GetMethod("Pixels", Static)!;
        foreach (object kind in Enum.GetValues(pixels.GetParameters()[0].ParameterType))
        {
            var texels = (Color32[])pixels.Invoke(null, new[] { kind })!;
            Require(texels.Length == 32 * 32 && texels.Any(c => c.a > 120) &&
                texels.Where((_, i) => i < 32 || i >= 992 || i % 32 == 0 || i % 32 == 31).All(c => c.a < 10),
                kind + " usable particle texture with transparent edges");
        }
        MethodInfo orbit = visuals.GetMethod("OrbitPoint", Static)!;
        Vector3 Point(float t, int i) => (Vector3)orbit.Invoke(null, new object[] { t, i })!;
        for (int j = 0; j < 30; j++)
        {
            float t = j / 15f;
            Vector3 a = Point(t, 0), b = Point(t, 1), c = Point(t, 2);
            Require((a + b + c).sqrMagnitude < .0001f && (a - b).sqrMagnitude > .25f &&
                Mathf.Abs(a.y) < .1f && (a - Point(t + 2f, 0)).sqrMagnitude < .0001f, "stable overhead orbit");
        }
        MethodInfo density = visuals.GetMethod("Density", Static)!;
        float Density(int n) => (float)density.Invoke(null, new object[] { n })!;
        Require(Density(1) == 1f && Density(2) < 1f && Density(7) > 0f && Density(7) < Density(2), "stacked haze thins out");
    }

    private static void CheckRefresh(Type status, Player player, StatusEffect instance)
    {
        using var copy = new DynamicMethodDefinition(status.GetMethod("TryApplyControl", Static)!);
        foreach (var op in copy.Definition.Body.Instructions)
        {
            if (op.Operand is FieldReference field && field.Name == "m_localPlayer")
            {
                // Avoid starting the native animator subsystem in Player's class initializer.
                op.OpCode = Mono.Cecil.Cil.OpCodes.Ldarg_0;
                op.Operand = null;
                continue;
            }
            if (op.Operand is not MethodReference called) continue;
            string? replacement = called.Name switch
            {
                "op_Equality" => nameof(Equal),
                "IsOwner" or "IsValid" => nameof(Yes),
                "IsDead" or "IsTeleporting" or "InCutscene" => nameof(No),
                "GetSEMan" => nameof(Statuses),
                "AddStatusEffect" => nameof(Add),
                "GetStatusEffect" => nameof(Lookup),
                _ => null
            };
            if (replacement == null) continue;
            op.OpCode = Mono.Cecil.Cil.OpCodes.Call;
            op.Operand = copy.Module.ImportReference(typeof(AfflictionContracts).GetMethod(replacement, Static)!);
        }
        try
        {
            typeof(Character).GetField("m_nview", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                .SetValue(player, FormatterServices.GetUninitializedObject(typeof(ZNetView)));
            applied = instance;
            MethodInfo trigger = copy.Generate();
            Require((bool)trigger.Invoke(null, new object[] { player, "CMS_Disorienting".GetStableHashCode(), 1.5f, 8f })!,
                "a repeated hit refreshes the control");
            Require(instance.GetDuration() == 0f && instance.m_ttl == 1.5f && !instance.IsDone(),
                "an eligible hit resets elapsed time and uses the incoming duration");
            instance.SetDuration(1.5f);
            Require(instance.IsDone(), "timed effect expires");
            instance.ResetTime();
            CheckConsoleGrants(status, player, instance);
            Require(!(bool)trigger.Invoke(null, new object[] { player, "CMS_Disorienting".GetStableHashCode(), 1.5f, 8f })!,
                "a console grant stays independent of combat refreshes");
            instance.SetDuration(3600f);
            Require(instance.m_ttl == 0f && !instance.IsDone() && instance.GetIconText() == "",
                "combat cannot shorten an indefinite console grant or restart its countdown");

            var shadow = (StatusEffect)FormatterServices.GetUninitializedObject(status);
            shadow.m_character = player;
            status.GetField("blinded", Static)!.SetValue(null, shadow);
            applied = shadow;
            shadow.SetDuration(1.8f);
            trigger.Invoke(null, new object[] { player, "CMS_Blinding".GetStableHashCode(), 2.25f, 11f });
            Require(shadow.GetDuration() == 0f && shadow.m_ttl == 2.25f && !shadow.IsDone() &&
                    (float)status.GetField("sight", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(shadow)! == 11f,
                "refresh applies the incoming sight radius and duration to the existing Blinding instance");
            shadow.SetDuration(2.25f);
            Require(shadow.IsDone() && !instance.IsDone(), "Blinding expires independently of Disorienting");
        }
        finally
        {
            status.GetField("blinded", Static)!.SetValue(null, null);
            applied = null;
        }
    }

    private static void CheckConsoleGrants(Type status, Player player, StatusEffect instance)
    {
        Type patch = status.Assembly.GetType("CreatureManager.CreatureAddStatusCommandPatch", true)!;
        MethodInfo begin = patch.GetMethod("Prefix", Static)!;
        MethodInfo end = patch.GetMethod("Finalizer", Static)!;
        using var copy = new DynamicMethodDefinition(status.GetMethod("SetLevel")!);
        foreach (var op in copy.Definition.Body.Instructions)
        {
            if (op.Operand is FieldReference field && field.Name == "m_localPlayer")
                op.Operand = copy.Module.ImportReference(typeof(AfflictionContracts).GetField(nameof(localPlayer), Static)!);
            if (op.Operand is not MethodReference called) continue;
            string? replacement = called.Name switch
            {
                "get_name" => nameof(ObjectName),
                "op_Equality" when called.DeclaringType.FullName == "UnityEngine.Object" => nameof(Equal),
                "IsValid" or "IsOwner" => nameof(Yes),
                _ => null
            };
            if (replacement == null) continue;
            op.OpCode = Mono.Cecil.Cil.OpCodes.Call;
            op.Operand = copy.Module.ImportReference(typeof(AfflictionContracts).GetMethod(replacement, Static)!);
        }
        MethodInfo set = copy.Generate();
        void Refresh(StatusEffect effect) => set.Invoke(null, new object[] { effect, 0, 0f });
        void Run(string line, Action<Terminal.ConsoleEventArgs> callback)
        {
            var command = (Terminal.ConsoleCommand)FormatterServices.GetUninitializedObject(typeof(Terminal.ConsoleCommand));
            command.Command = line.Split(' ')[0];
            var args = new Terminal.ConsoleEventArgs(line, null!, command);
            object?[] values = { command, args, null };
            begin.Invoke(null, values);
            try { callback(args); }
            finally { end.Invoke(null, new[] { values[2] }); }
        }

        localPlayer = player;
        Run("addstatus CMS_Disorienting", _ => { }); // Permission check returned before SEMan ran.
        Refresh(instance);
        Run("addstatus Rested", _ => Refresh(instance));
        Run("addstatus", _ => Refresh(instance));
        Run("addstatus cms_disorienting", args =>
        {
            args.Args[1] = statusName; // The game canonicalizes the argument inside RunAction.
            Run("spawn CMS_Disorienting", _ => Refresh(instance));
            Require(instance.m_ttl == 1.5f, "unrelated or skipped commands do not promote a combat effect");
            Refresh(instance);
        });
        Require(instance.m_ttl == 0f && !instance.IsDone(), "console refresh promotes the active instance");
        statusName = "CMS_Blinding";
        var blind = (SE_Stats)FormatterServices.GetUninitializedObject(status);
        blind.m_character = player;
        blind.m_ttl = 5f;
        status.GetField("blinded", Static)!.SetValue(null, blind);
        Run("addstatus CMS_Blinding", _ => Refresh(blind));
        blind.SetDuration(3600f);
        Require(blind.m_ttl == 0f && !blind.IsDone() &&
                (float)status.GetField("sight", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(blind)! == 4f,
            "console Blinding keeps the default sight radius until cleared");
        status.GetField("blinded", Static)!.SetValue(null, null);
        statusName = "CMS_AdrenalineDrain";
        var drain = (SE_Stats)FormatterServices.GetUninitializedObject(status);
        drain.m_character = player;
        drain.m_ttl = 5f;
        Run("addstatus CMS_AdrenalineDrain", _ => Refresh(drain));
        drain.SetDuration(3600f);
        Require(!drain.IsDone() && drain.m_adrenalineModifier < 0f, "direct grant applies the ongoing gain penalty");
        localPlayer = null;
        statusName = "CMS_Disorienting";
    }

    private static void CheckConsoleSync(Assembly plugin)
    {
        Type manager = plugin.GetType("CreatureManager.CreatureModifierManager", true)!;
        MethodInfo sync = manager.GetMethod("SyncConsoleDebuff", Static)!;
        FieldInfo net = typeof(ZNet).GetField("m_instance", Static)!;
        FieldInfo server = typeof(ZNet).GetField("m_isServer", Static)!;
        FieldInfo world = typeof(ZDOMan).GetField("s_instance", Static)!;
        object? oldNet = net.GetValue(null), oldServer = server.GetValue(null), oldWorld = world.GetValue(null);
        var zdo = new ZDO { m_uid = new ZDOID(1921L, 762), Persistent = false };
        void Set(string effect, bool on) => sync.Invoke(null, new object[] { zdo, "CMS_" + effect, on });
        float Read(string field) => zdo.GetFloat("CreatureManager_Player" + field, 0f);
        try
        {
            net.SetValue(null, FormatterServices.GetUninitializedObject(typeof(ZNet)));
            server.SetValue(null, true);
            world.SetValue(null, FormatterServices.GetUninitializedObject(typeof(ZDOMan)));
            string[] effects = { "Exposed", "Weakened", "Withered", "Crippling", "Disruptive", "Corrosive" };
            foreach (string effect in effects) Set(effect, true);
            Require(Read("CorrosivePower") == 0.5f && Read("CorrosionPerSecond") == 0.01f,
                "console Corrosive uses distinct wear and corrosion rates");
            CheckDefaultDurations(plugin, manager);
            CheckCorrosivePowers(plugin, manager);
            Require(Read("CripplingJumpPower") > 0f && Read("DisruptivePower") == 0.5f &&
                    Read("DisruptiveEitrPower") == 1f, "independent console cost increases");
            CheckDisruptiveCosts(plugin, zdo);
            Set("Disruptive", true);
            foreach (string effect in effects)
            {
                Require(Read(effect + "Power") > 0f && Read(effect + "Until") > 86400f, effect + " test power and duration");
                Set(effect, false);
                Require(Read(effect + "Until") == 0f, effect + " removal expires the synchronized effect");
            }
            zdo.Set("CreatureManager_PlayerWeakenedUntil", 120f);
            Set("Weakened", false);
            Require(Read("WeakenedUntil") == 120f, "late cleanup preserves a newer combat timer");
        }
        finally
        {
            net.SetValue(null, oldNet);
            server.SetValue(null, oldServer);
            world.SetValue(null, oldWorld);
        }
    }

    private static void CheckDefaultDurations(Assembly plugin, Type manager)
    {
        var source = new ZDO { m_uid = new ZDOID(1921L, 769), Persistent = false };
        var target = new ZDO { m_uid = new ZDOID(1921L, 770), Persistent = false };
        var maskType = manager.GetNestedType("ModifierMask", BindingFlags.NonPublic)!;
        var store = manager.GetMethod("StoreModifierPowers", Static)!;
        var inherit = manager.GetMethod("CopyStoredModifierPowers", Static)!;
        object powers = Activator.CreateInstance(plugin.GetType("CreatureManager.ModifierPowerDefinition", true)!)!;
        foreach (var (name, seconds) in new[]
        {
            ("Disorienting", 2f), ("Blinding", 3f), ("Crippling", 4f), ("Corrosive", 5f),
            ("Disruptive", 6f), ("Exposed", 7f), ("AdrenalineDrain", 8f), ("Weakened", 9f), ("Withered", 10f)
        })
        {
            object mask = Enum.Parse(maskType, name);
            string key = $"CreatureManager_{name}Duration";
            store.Invoke(null, new[] { source, mask, powers });
            Require(source.GetFloat(key) == seconds, name + " omitted duration");
            source.RemoveFloat(key);
            inherit.Invoke(null, new[] { source, target, mask });
            Require(target.GetFloat(key) == seconds, name + " missing duration on inheritance");
            source.Set(key, 1.75f);
            inherit.Invoke(null, new[] { source, target, mask });
            Require(target.GetFloat(key) == 1.75f, name + " explicit duration on inheritance");
        }
    }

    private static void CheckCorrosivePowers(Assembly plugin, Type manager)
    {
        var source = new ZDO { m_uid = new ZDOID(1921L, 764), Persistent = false };
        var copy = new ZDO { m_uid = new ZDOID(1921L, 765), Persistent = false };
        object mask = Enum.Parse(manager.GetNestedType("ModifierMask", BindingFlags.NonPublic)!, "Corrosive");
        object powers = Activator.CreateInstance(plugin.GetType("CreatureManager.ModifierPowerDefinition", true)!)!;
        var store = manager.GetMethod("StoreModifierPowers", Static)!;
        store.Invoke(null, new[] { source, mask, powers });
        Require(source.GetFloat("CreatureManager_CorrosivePower") == 0.5f &&
                source.GetFloat("CreatureManager_CorrosionPerSecond") == 0.01f &&
                source.GetFloat("CreatureManager_CorrosiveChance") == 50f &&
                source.GetFloat("CreatureManager_CorrosiveDuration") == 5f, "default Corrosive powers");
        var args = new object?[] { "Global: {modifiers: {corrosive: '5, 0, 0.025, 0.125, 3'}}", "modifier.yml", null, null, true };
        Require((bool)plugin.GetType("CreatureManager.CreatureYaml", true)!.GetMethod("TryReadRuleFile", Static)!
            .Invoke(null, args)!, "corrosion-only YAML");
        object rule = ((System.Collections.IList)args[2]!)[0]!;
        var definitions = rule.GetType().GetProperty("Modifiers")!.GetValue(rule);
        manager.GetMethod("ApplyModifierPowers", Static)!.Invoke(null, new[] { powers, definitions });
        store.Invoke(null, new[] { source, mask, powers });
        manager.GetMethod("CopyStoredModifierPowers", Static)!.Invoke(null, new[] { source, copy, mask });
        Require(copy.GetFloat("CreatureManager_CorrosivePower", -1f) == 0f &&
                copy.GetFloat("CreatureManager_CorrosionPerSecond") == 0.025f &&
                copy.GetFloat("CreatureManager_CorrosiveChance") == 12.5f &&
                copy.GetFloat("CreatureManager_CorrosiveDuration") == 3f, "corrosion-only powers survive inheritance");
        var specs = (Array)manager.GetField("ModifierSpecs", Static)!.GetValue(null)!;
        var spec = specs.Cast<object>().Single(s => Equals(s.GetType().GetProperty("Mask",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(s), mask));
        Require((bool)manager.GetMethod("IsModifierVisible", Static)!.Invoke(null, new[] { mask, copy, spec })!,
            "corrosion-only HUD visibility");
    }

    private static void CheckCorrosiveWear(Assembly plugin)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Type type = plugin.GetType("CreatureManager.CorrosiveWear", true)!;
        object effect = Activator.CreateInstance(type)!;
        var update = (Action<List<ItemDrop.ItemData>, float, float>)type.GetMethod("Update", fields)!
            .CreateDelegate(typeof(Action<List<ItemDrop.ItemData>, float, float>), effect);
        ItemDrop.ItemData Gear(float health, float maximum)
        {
            var item = (ItemDrop.ItemData)FormatterServices.GetUninitializedObject(typeof(ItemDrop.ItemData));
            item.m_shared = (ItemDrop.ItemData.SharedData)FormatterServices.GetUninitializedObject(typeof(ItemDrop.ItemData.SharedData));
            item.m_shared.m_useDurability = true;
            item.m_shared.m_maxDurability = maximum;
            item.m_quality = 1;
            item.m_equipped = true;
            item.m_durability = health;
            return item;
        }
        var shield = Gear(200, 400);
        shield.m_quality = 2;
        shield.m_shared.m_durabilityPerLevel = 400;
        var utility = Gear(90, 200);
        utility.m_shared.m_itemType = ItemDrop.ItemData.ItemType.Utility;
        var spare = Gear(1, 200);
        spare.m_equipped = false;
        var permanent = Gear(1, 1000);
        permanent.m_shared.m_useDurability = false;
        var items = new List<ItemDrop.ItemData> { shield, utility, spare, permanent };
        type.GetMethod("TrackWear", fields)!.Invoke(effect, new object[] { items });
        utility.m_durability -= 4f;
        update(items, 0.75f, 5f);
        Require(utility.m_durability == 84f && shield.m_durability == 200f, "all gear wear, no immediate tick");
        update(items, 0.25f, 5f); // refresh resets the remaining duration, not the tick
        Require(shield.m_durability == 192f && utility.m_durability == 84f &&
                spare.m_durability == 1f && permanent.m_durability == 1f, "quality-adjusted lowest ratio and exclusions");
        update(items, 0.5f, 4.75f);
        Require(shield.m_durability == 192f, "no recursive wear bonus on direct corrosion");
        shield.m_equipped = false;
        update(items, 0.5f, 4.25f);
        Require(utility.m_durability == 82f, "next tick uses current equipment");
        shield.m_equipped = true;
        shield.m_durability = 1f;
        update(items, 1f, 3.75f);
        Require(shield.m_durability == 0f && utility.m_durability == 82f, "breaking one item does not spill damage");
        update(items, 1f, 2.75f);
        Require(utility.m_durability == 80f, "broken gear excluded on the next tick");

        type.GetField("WearBonus", fields)!.SetValue(effect, 0f);
        type.GetMethod("Reset", fields)!.Invoke(effect, null);
        utility.m_durability = 100f;
        for (float time = 0f; time < 5f; time += 0.02f) update(items, 0.02f, 5f - time);
        Require(Math.Abs(utility.m_durability - 90f) < 0.001f, "five seconds at simulated fixed-step cadence");
        update(items, 1f, 0.5f);
        Require(Math.Abs(utility.m_durability - 89f) < 0.001f, "fractional expiry clips the final tick");
        shield.m_durability = 400f;
        utility.m_durability = 100f;
        update(items, 1f, float.PositiveInfinity);
        Require((shield.m_durability == 392f && utility.m_durability == 100f) ||
                (shield.m_durability == 400f && utility.m_durability == 98f), "only one equally worn item selected");
        type.GetField("WearBonus", fields)!.SetValue(effect, 0.5f);
        type.GetField("PerSecond", fields)!.SetValue(effect, 0f);
        update(items, 1f, 5f);
        float before = shield.m_durability;
        shield.m_durability -= 2f;
        update(items, 1f, 4f);
        Require(shield.m_durability == before - 3f, "wear-only mode");
        System.Console.WriteLine("Corrosive contracts passed: wear, rate, quality, swaps, ties, breakage, refresh and expiry.");
    }

    private static void CheckDisruptiveCosts(Assembly plugin, ZDO zdo)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        Type manager = plugin.GetType("CreatureManager.CreatureModifierManager", true)!;
        var attacker = new ZDO { m_uid = new ZDOID(1921L, 763), Persistent = false };
        object mask = Enum.Parse(manager.GetNestedType("ModifierMask", BindingFlags.NonPublic)!, "Disruptive");
        object powers = Activator.CreateInstance(plugin.GetType("CreatureManager.ModifierPowerDefinition", true)!)!;
        manager.GetMethod("StoreModifierPowers", Static)!.Invoke(null, new[] { attacker, mask, powers });
        Require(attacker.GetFloat("CreatureManager_DisruptivePower", 0f) == 0.5f &&
                attacker.GetFloat("CreatureManager_DisruptiveEitrPower", 0f) == 1f &&
                attacker.GetFloat("CreatureManager_DisruptiveChance", 0f) == 50f &&
                attacker.GetFloat("CreatureManager_DisruptiveDuration", 0f) == 6f, "omitted combat tuple defaults");

        Type patches = plugin.GetType("CreatureManager.CreatureManagerDisruptiveCostPatch", true)!;
        var player = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
        var view = (ZNetView)FormatterServices.GetUninitializedObject(typeof(ZNetView));
        var statuses = Statuses(player);
        var active = new HashSet<int> { "CMS_Disruptive".GetStableHashCode() };
        typeof(SEMan).GetField("m_statusEffectsHashSet", fields)!.SetValue(statuses, active);
        typeof(Character).GetField("m_seman", fields)!.SetValue(player, statuses);
        typeof(Character).GetField("m_nview", fields)!.SetValue(player, view);
        typeof(ZNetView).GetField("m_zdo", fields)!.SetValue(view, zdo);
        zdo.SetPrefab("Player".GetStableHashCode());
        PropertyInfo owner = typeof(ZDO).GetProperty("Owner", fields)!;
        owner.SetValue(zdo, true);

        // Exercise the actual prefixes, status hash set and ZDO reads without Unity's object and animator initializers.
        var copies = new Dictionary<MethodInfo, MethodInfo>();
        MethodInfo Offline(MethodInfo method)
        {
            if (copies.TryGetValue(method, out MethodInfo cached)) return cached;
            using var body = new DynamicMethodDefinition(method);
            foreach (var op in body.Definition.Body.Instructions)
            {
                if (op.Operand is not MethodReference called) continue;
                if (called.Name == "GetSEMan")
                {
                    op.OpCode = Mono.Cecil.Cil.OpCodes.Ldfld;
                    op.Operand = body.Module.ImportReference(typeof(Character).GetField("m_seman", fields)!);
                }
                else if (called.DeclaringType.FullName == "UnityEngine.Object" && called.Name is "op_Equality" or "op_Inequality")
                    op.Operand = body.Module.ImportReference(typeof(AfflictionContracts).GetMethod(
                        called.Name == "op_Equality" ? nameof(Equal) : nameof(Different), Static)!);
                else if (called.Name == "GetNetworkTimeSeconds")
                {
                    op.OpCode = Mono.Cecil.Cil.OpCodes.Ldc_R4;
                    op.Operand = 10f;
                }
                else if (called.Name is "ApplyDisruptiveCost" or "GetValidView" or "TryGetActivePlayerDebuffPowers" or
                         "TryGetStoredPlayerDebuffState")
                    op.Operand = body.Module.ImportReference(Offline(plugin.GetType(called.DeclaringType.FullName)!.GetMethod(called.Name, Static)!));
            }
            return copies[method] = body.Generate();
        }
        float Cost(string prefix, float value)
        {
            object[] args = { player, value };
            Offline(patches.GetMethod(prefix, Static)!).Invoke(null, args);
            return (float)args[1];
        }
        Require(Cost("CheckStamina", 20f) == 30f && Cost("SpendStamina", 20f) == 30f &&
                Cost("CheckEitr", 20f) == 40f && Cost("SpendEitr", 20f) == 40f, "cost checks match charges");
        Require(Cost("CheckStamina", 0f) == 0f && Cost("SpendEitr", -5f) == -5f, "empty checks and refunds");
        manager.GetMethod("WritePlayerDebuff", Static)!.Invoke(null, new object[] {
            zdo, "CreatureManager_PlayerDisruptivePower", "CreatureManager_PlayerDisruptiveUntil", 2f, 20f,
            "CreatureManager_PlayerDisruptiveEitrPower", 3f });
        Require(Cost("CheckStamina", 20f) == 60f && Cost("SpendStamina", 20f) == 60f &&
                Cost("CheckEitr", 20f) == 80f && Cost("SpendEitr", 20f) == 80f, "independent costs above 100% survive player sync");
        zdo.Set("CreatureManager_PlayerDisruptivePower", 0f);
        zdo.Set("CreatureManager_PlayerDisruptiveEitrPower", 0.5f);
        Require(Cost("SpendStamina", 20f) == 20f && Cost("SpendEitr", 20f) == 30f, "explicit zero and existing Eitr values");
        owner.SetValue(zdo, false);
        Require(Cost("SpendEitr", 20f) == 20f, "remote observer skips the surcharge");
        owner.SetValue(zdo, true);
        active.Clear();
        Require(Cost("CheckEitr", 20f) == 20f && Cost("SpendEitr", 20f) == 20f, "cleared status beats a live timer");
    }

    private static void Require(bool valid, string name)
    {
        if (!valid) throw new InvalidOperationException("Affliction: " + name);
    }
}
