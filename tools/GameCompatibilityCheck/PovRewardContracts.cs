using System;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;

internal static partial class PovCompatibilityContracts
{
    private static bool IsTamed(Character c) => Data.GetBool(ZDOVars.s_tamed);
    private static bool IsEnforcer(Character c) => Data.GetBool("CreatureManager_KarmaEnforcer");

    private static void CheckModifierRewards(Assembly pov, ConfigEntryBase mode, ConfigFile config)
    {
        var native = new Harmony("CM.tests.PoV.rewards");
        Assembly cm = Bridge.Assembly;
        Type roll = pov.GetType("PassiveTree.RarityRoll", true)!;
        Type cmBits = Modifiers.GetNestedType("ModifierMask", All)!;
        Type povBits = pov.GetType("PassiveTree.RarityMods+Mod", true)!;
        Type? essences = pov.GetType("PassiveTree.Loot.ElementalEssences");
        MethodInfo? of = essences?.GetMethod("Of", All);
        MethodInfo? xp = pov.GetType("PassiveTree.XpSources", true)!.GetMethod("StarXpFactor", All);
        MethodInfo share = AccessTools.DeclaredMethod(roll, "ModRewardShare", new[] { typeof(Character), typeof(int) });
        FieldInfo rate = roll.GetField("ModReward", All)!, perStar = roll.GetField("ModsPerStar", All)!;
        FieldInfo global = cm.GetType("CreatureManager.CreatureManagerPlugin", true)!.GetField("EnableGlobalModifiers", All)!;
        FieldInfo boss = global.DeclaringType!.GetField("EnableBossModifiers", All)!;
        FieldInfo enforcer = global.DeclaringType!.GetField("EnableEnforcerModifiers", All)!;
        FieldInfo xpRate = pov.GetType("PassiveTree.Plugin", true)!.GetField("StarXpBonus", All)!;
        FieldInfo[] settings = { rate, perStar, global, boss, enforcer, xpRate };
        object?[] saved = settings.Select(f => f.GetValue(null)).ToArray();
        ZDO originalData = Data;
        int oldLevel = CurrentLevel, oldBossMods = BossMods.Value;
        long Cm(string name) => Convert.ToInt64(Enum.Parse(cmBits, name));
        long Pov(string name) => Convert.ToInt64(Enum.Parse(povBits, name));
        float Reward(int cap = 8) => (float)share.Invoke(null, new object[] { Actor, cap })!;
        string? Family() => of?.Invoke(null, new object[] { Actor }) is object e
            ? (string)e.GetType().GetField("Family")!.GetValue(e)! : null;
        Type sources = cm.GetType("CreatureManager.CreatureSpawnSourceKind", true)!;
        void Spawned(string kind) => SetInt(Data, "CreatureManager_SpawnSource", Convert.ToInt32(Enum.Parse(sources, kind)));
        string mask = Key("Mask64Key"), applied = Key("AppliedKey");
        try
        {
            Data = New<ZDO>();
            Data.m_uid = new ZDOID(780, 971);
            typeof(ZNetView).GetField("m_zdo", All)!.SetValue(View, Data);
            // Only Unity object identity, native instance IDs and creature roles are stand-ins.
            var boundary = new HarmonyMethod(typeof(PovCompatibilityContracts), nameof(PovBoundaries));
            foreach (MethodInfo method in new[] {
                Modifiers.GetMethod("TryGetZdo", All)!, Modifiers.GetMethod("TryGetCharacterZdo", All)!,
                AccessTools.DeclaredMethod(Levels, "AreModifiersEnabled", new[] { typeof(Character) }),
                AccessTools.DeclaredMethod(Levels, "GetSpawnPolicy", new[] { typeof(Character) }),
                AccessTools.DeclaredMethod(cm.GetType("CreatureManager.CreatureManagerSpawnLifecycle"), "GetSpawnSource", new[] { typeof(Character) }) })
                native.Patch(method, transpiler: boundary);
            if (of != null) native.Patch(of, transpiler: boundary);
            if (xp != null) native.Patch(xp, transpiler: boundary);
            var role = new HarmonyMethod(typeof(PovCompatibilityContracts), nameof(CharacterBody));
            native.Patch(AccessTools.DeclaredMethod(typeof(Character), "IsTamed", Type.EmptyTypes), transpiler: role);
            native.Patch(AccessTools.DeclaredMethod(cm.GetType("CreatureManager.CreatureKarmaManager"), "IsEnforcer", new[] { typeof(Character) }), transpiler: role);
            ConfigEntryBase limit = Bind(config, global, "Max4");
            Bind(config, boss, "Off");
            Bind(config, enforcer, "Max4");
            var bonus = config.Bind("reward", "per modifier", .25f);
            rate.SetValue(null, bonus);
            perStar.SetValue(null, config.Bind("reward", "mods per star", 0));
            xpRate.SetValue(null, config.Bind("reward", "xp per star", .5f));
            CurrentLevel = 1; BossMods.Value = 0; Boss = Owner = false;
            mode.SetSerializedValue("Full");
            Spawned("Managed");
            SetPovMask(0);
            SetLong(Data, mask, Cm("Fire") | Cm("Defiant") | Cm("Overwhelming") | Cm("Frost"));
            SetFloat(Data, Key("FirePowerKey"), .2f);
            SetFloat(Data, Key("DefiantKey"), .6f);
            SetFloat(Data, Key("OverwhelmingKey"), .4f);
            SetFloat(Data, Key("FrostPowerKey"), 0);
            SetBool(Data, applied, false);
            Require(Reward() == 0 && Family() == null, "incomplete CM roll cannot supply rewards");
            SetBool(Data, applied, true);
            Require(Reward() == .75f && Reward(1) == .25f, "zero stars, high bits, zero power and original PoV cap");
            if (xp != null)
            {
                CurrentLevel = 3;
                Require((float)xp.Invoke(null, new object[] { Actor })! == 2.75f, "XP adds the same share to the star bonus");
                CurrentLevel = 1;
            }
            else
            {
                MethodInfo legacyXp = AccessTools.DeclaredMethod(roll, "ModRewardShare", new[] { typeof(Character) });
                Require((float)legacyXp.Invoke(null, new object[] { Actor })! == .75f, "direct XP reward overload");
            }
            SetPovMask(Pov("Swift") | Pov("Armored"));
            Require(Reward() == .75f && (int)roll.GetMethod("ModCount", All)!.Invoke(null, new object[] { Actor })! == 2,
                "CM wins without changing PoV's active count or stacking the pools");
            if (of != null)
            {
                SetPovMask(Pov("Chilling"));
                Require(Reward() == .75f && Family() == "frost", "PoV element wins independently of the larger pool");
            }
            SetPovMask(Pov("Swift") | Pov("Armored") | Pov("Furious") | Pov("Chilling"));
            Require(Reward() == 1f && (of == null || Family() == "frost"), "PoV wins count and keeps its element");
            SetPovMask(0);
            mode.SetSerializedValue("Off");
            Require(Reward() == 0 && Family() == null, "CM Off suppresses stored effects");
            mode.SetSerializedValue("ExceptLevel");
            limit.SetSerializedValue("Off");
            Require(Reward() == 0 && Family() == null, "live modifier opt-out");
            SetBool(Data, "CreatureManager_KarmaEnforcer", true);
            Require(Reward() == .75f, "Enforcers have an independent modifier setting");
            SetBool(Data, "CreatureManager_KarmaEnforcer", false);
            limit.SetSerializedValue("Max4");
            Boss = true;
            Require(Reward() == 0 && Family() == null, "boss opt-out");
            Boss = false;
            ZDOExtraData.Set(Data.m_uid, ZDOVars.s_tamed, 1);
            Require(Reward() == 0 && Family() == null, "tamed creature");
            ZDOExtraData.Set(Data.m_uid, ZDOVars.s_tamed, 0);
            Spawned("Raised");
            Require(Reward() == 0 && Family() == null, "raised copies grant no extra CM rewards");
            Spawned("Managed");
            RarityWorking = false;
            Require(Reward() == 0 && Family() == null, "PoV rarity gate applies to both paths");
            RarityWorking = true;
            Require(Reward() == .75f, "ExceptLevel rewards follow actual CM effects");
            SetLong(Data, mask, Cm("Deathward") | Cm("Fire"));
            SetFloat(Data, Key("DeathwardHealthKey"), .2f);
            SetInt(Data, Key("DeathwardMaxActivationsKey"), 1);
            SetInt(Data, Key("DeathwardActivationCountKey"), 1);
            Require(Reward() == .5f, "spent charges do not reduce the earned reward");
            if (of != null)
            {
                bonus.Value = 0;
                Require(Reward() == 0 && Family() == "fire", "zero reward rate leaves essence eligibility intact");
                long elements = 0;
                foreach (var (key, family) in new[] { ("Spirit", "spirit"), ("ToxicAura", "poison"),
                             ("Lightning", "lightning"), ("Frost", "frost"), ("Fire", "fire") })
                {
                    elements |= Cm(key);
                    SetLong(Data, mask, elements);
                    SetFloat(Data, Key(key + "PowerKey"), .1f);
                    Require(Family() == family, "single essence precedence: " + family);
                }
            }
            var changed = PatchProcessor.GetOriginalInstructions(share);
            changed.RemoveAll(c => c.operand is MethodInfo m && m.Name == "ModCount");
            Rejected("RewardCountTranspiler", changed, share);
            System.Console.WriteLine("PoV modifier rewards passed: highest count, live rates, cap, zero stars, role gates, raised copies, changed IL. " +
                (of == null ? "No elemental system in this DLL." : "PoV priority and all five CM essence families passed."));
        }
        finally
        {
            native.UnpatchSelf();
            Data = originalData;
            typeof(ZNetView).GetField("m_zdo", All)!.SetValue(View, Data);
            CurrentLevel = oldLevel; BossMods.Value = oldBossMods;
            Boss = Owner = RarityWorking = true; mode.SetSerializedValue("Full");
            for (int i = 0; i < settings.Length; ++i) settings[i].SetValue(null, saved[i]);
        }
    }
}
