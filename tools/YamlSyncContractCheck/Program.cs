using CreatureManager;
using YamlDotNet.RepresentationModel;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

ISerializer serializer = new SerializerBuilder()
    .WithNamingConvention(CamelCaseNamingConvention.Instance)
    .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
    .Build();
IDeserializer deserializer = new DeserializerBuilder()
    .WithNamingConvention(CamelCaseNamingConvention.Instance)
    .Build();

try
{
    RoundTrip(
        new CreatureDefinition
        {
            Prefab = "Troll",
            Enabled = true,
            Scale = 1.25f,
            Humanoid = new HumanoidDefinition
            {
                RandomHair = new List<string> { "NPC_White_Hair0", "NPC_White_Hair1" }
            }
        },
        definition =>
        {
            Require(definition.Prefab == "Troll", "Creature prefab was not preserved.");
            Require(definition.Enabled == true, "Creature enabled value was not preserved.");
            Require(definition.Scale == 1.25f, "Creature scale was not preserved.");
            Require(
                definition.Humanoid?.RandomHair is ["NPC_White_Hair0", "NPC_White_Hair1"],
                "Creature randomHair values were not preserved.");
        });

    RoundTrip(
        new CreatureDefinition
        {
            Prefab = "Dverger",
            Appearance = new AppearanceDefinition
            {
                Hair = "",
                HairColor = "#112233",
                ModelIndex = 1
            }
        },
        definition =>
        {
            Require(definition.Appearance?.Hair == "", "Appearance hair clear was not preserved.");
            Require(definition.Appearance?.Beard == null, "Omitted appearance beard did not remain inherited.");
            Require(definition.Appearance?.HairColor == "#112233", "Appearance hairColor was not preserved.");
            Require(definition.Appearance?.SkinColor == null, "Omitted appearance skinColor did not remain inherited.");
            Require(definition.Appearance?.ModelIndex == 1, "Appearance modelIndex was not preserved.");
        });

    RoundTrip(
        new AiDefinition
        {
            Ai = "Aggressive",
            Enabled = false,
            MonsterAI = new MonsterAiDefinition { AlertRange = 40f }
        },
        definition =>
        {
            Require(definition.Ai == "Aggressive", "AI name was not preserved.");
            Require(definition.Enabled == false, "AI enabled value was not preserved.");
            Require(definition.MonsterAI?.AlertRange == 40f, "AI settings were not preserved.");
        });

    // AI tuples deliberately accept aliases that character/boss tuples reject.
    foreach (string token in new[] { "true", "false", "1", "0", "yes", "no", "y", "n", "on", "off" })
    {
        foreach (string variant in new[] { token, " " + token.ToUpperInvariant() + " " })
        {
            string aiYaml = $"- ai: BooleanFixture\n  baseAI:\n    aggressive: [\"{variant}\", \"{variant}\"]\n  monsterAI:\n    charge: [\"{variant}\", \"{variant}\"]\n";
            Require(CreatureYaml.TryReadDefinitions<AiDefinition>(aiYaml, "AI boolean aliases", out _),
                $"AI boolean alias '{variant}' was rejected.");
        }

        bool strictToken = token is "true" or "false";
        Require(CreatureYaml.TryParseBossTuple(token + ",false", out _, out _, out _, out _) == strictToken,
            $"Boss boolean policy changed for '{token}'.");
    }
    foreach (string token in new[] { "", " ", "2", "maybe", "true false" })
    {
        string aiYaml = $"- ai: BooleanFixture\n  baseAI:\n    aggressive: [\"{token}\", true]\n";
        Require(!CreatureYaml.TryReadDefinitions<AiDefinition>(aiYaml, "invalid AI boolean", out _),
            $"Invalid AI boolean '{token}' was accepted.");
    }

    RoundTrip(
        new AttackDefinition
        {
            Prefab = "blob_attack_aoe",
            Enabled = true,
            Damage = new AttackDamageDefinition { Poison = 25f }
        },
        definition =>
        {
            Require(definition.Prefab == "blob_attack_aoe", "Attack prefab was not preserved.");
            Require(definition.Enabled == true, "Attack enabled value was not preserved.");
            Require(definition.Damage?.Poison == 25f, "Attack damage was not preserved.");
        });

    RoundTrip(
        new ProjectileDefinition
        {
            Prefab = "BombBlob_Tar_projectile",
            Enabled = true,
            UsedByAttacks = new List<string> { "BombBlob_Tar" },
            Projectile = new ProjectileComponentDefinition
            {
                SpawnOnHit = "BlobTar",
                RandomSpawnOnHit = new List<string> { "Fairy1_RtD", "Fairy2_RtD" },
                RandomSpawnOnHitCount = 1
            },
            SpawnAbility = new SpawnAbilityDefinition { SpawnPrefabs = new List<string> { "Mistile" } }
        },
        definition =>
        {
            Require(definition.Prefab == "BombBlob_Tar_projectile", "Projectile prefab was not preserved.");
            Require(definition.Enabled == true, "Projectile enabled value was not preserved.");
            Require(definition.UsedByAttacks is ["BombBlob_Tar"], "Projectile usedByAttacks values were not preserved.");
            Require(definition.Projectile?.SpawnOnHitSpecified == true, "Projectile spawnOnHit presence was not preserved.");
            Require(definition.Projectile?.SpawnOnHit == "BlobTar", "Projectile spawnOnHit value was not preserved.");
            Require(definition.Projectile?.RandomSpawnOnHitSpecified == true, "Projectile randomSpawnOnHit presence was not preserved.");
            Require(definition.Projectile?.RandomSpawnOnHit is ["Fairy1_RtD", "Fairy2_RtD"], "Projectile randomSpawnOnHit values were not preserved.");
            Require(definition.Projectile?.RandomSpawnOnHitCountSpecified == true, "Projectile randomSpawnOnHitCount presence was not preserved.");
            Require(definition.Projectile?.RandomSpawnOnHitCount == 1, "Projectile randomSpawnOnHitCount was not preserved.");
            Require(definition.SpawnAbility?.SpawnPrefabsSpecified == true, "SpawnAbility spawnPrefabs presence was not preserved.");
            Require(definition.SpawnAbility?.SpawnPrefabs is ["Mistile"], "SpawnAbility spawnPrefabs values were not preserved.");
        });

    RoundTrip(
        new FactionDefinition
        {
            Faction = "Forest",
            Id = 42,
            Friendly = new List<string> { "Animals" }
        },
        definition =>
        {
            Require(definition.Faction == "Forest", "Faction name was not preserved.");
            Require(definition.Id == 42, "Faction id was not preserved.");
            Require(definition.Friendly is ["Animals"], "Faction relationships were not preserved.");
        });

    RoundTrip(
        new LevelDefinition
        {
            Target = "Boss",
            Damage = 1.5f,
            DamagePerLevel = 0.2f,
            Speed = 1.2f,
            SpeedPerLevel = 0.1f,
            Modifiers = new Dictionary<string, ModifierDefinition>
            {
                ["enraged"] = new ModifierDefinition { Chance = 20f, Power = 0.15f },
                ["regenerating"] = new ModifierDefinition
                {
                    Chance = 10f,
                    Power = 0.01f,
                    RegeneratingHealthPerSecondCap = 20f
                }
            },
            ModifiersCleared = true,
            IsPreset = true
        },
        definition =>
        {
            Require(definition.Target == "Boss", "Level target was not preserved.");
            Require(definition.Damage == 1.5f, "Level damage was not preserved.");
            Require(definition.DamagePerLevel == 0.2f, "Level damagePerLevel was not preserved.");
            Require(definition.Speed == 1.2f && definition.SpeedPerLevel == 0.1f, "Level speed fields were not preserved.");
            Require(definition.ModifiersCleared, "Level terminal-clear bookkeeping was not preserved.");
            Require(definition.IsPreset, "Level preset bookkeeping was not preserved.");
            Require(definition.Modifiers?.ContainsKey("ENRAGED") == true, "Level modifier comparer was not preserved.");
            Require(definition.Modifiers!["enraged"].Power == 0.15f, "Level modifier settings were not preserved.");
            Require(
                definition.Modifiers["regenerating"].RegeneratingHealthPerSecondCap == 20f,
                "Regenerating health-per-second cap was not preserved.");
        });

    const string nestedLevelYaml = """
        Troll:
          Meadows:
            damage: 1.5
        """;
    Require(
        CreatureYaml.TryReadLevelDefinitions(nestedLevelYaml, "nested level contract", out List<LevelDefinition> nestedLevels),
        "Nested biome level syntax was rejected.");
    Require(
        nestedLevels is [{ Target: "Troll", Biome: "Meadows", Damage: 1.5f }],
        "Nested biome level syntax did not normalize to the expected definition.");

    var importedGroups = new Dictionary<string, List<string>?>(StringComparer.OrdinalIgnoreCase);
    Require(CreatureYaml.TryReadLevelDefinitions("""
        groups: {Pets: [Wolf, Boar]}
        Pets: {tamed: {health: 2, damagePerLevel: 0}}
        Wolf: {speed: 1.2, bloodMagicSummon: {speedPerLevel: 0.25}}
        """, "companions", out var companions) && companions.Count == 3, "Companion and ordinary rules must coexist.");
    RoundTrip(companions.Single(r => r.Companion == CompanionRole.Tamed), r => Require(
        r.Target == "Pets" && r.Prefabs is ["Wolf", "Boar"] && r.Companion == CompanionRole.Tamed &&
        r.Biome == null && r.Health == 2 && r.DamagePerLevel == 0 && !r.Damage.HasValue &&
        CreatureYaml.ValidateDefinitions(new[] { r }, "synced pet"), "Sync lost a pet selector or an explicit zero."));
    RoundTrip(companions.Single(r => r.Companion == CompanionRole.BloodMagicSummon), r => Require(
        r.Companion == CompanionRole.BloodMagicSummon && r.SpeedPerLevel == 0.25f, "Sync lost summon stats."));
    foreach (string invalid in new[] { "Wolf: {tamed: {level: [100]}}", "Global: {bloodMagicSummon: {scalePerLevel: 1}}",
        "Wolf: {tamed: {Mountain: {speed: 1}}}", "Wolf: {Mountain: {tamed: {health: 2}}}",
        "Mountain: {tamed: {damage: 2}}", "tamed: {damage: 2}", "Boss: {bloodMagicSummon: {damage: 2}}",
        "Wolf: {tamed: {bloodMagicSummon: {health: 2}}}", "Boar: {tamed: {modifiers: []}}" })
        Require(!CreatureYaml.TryReadLevelDefinitions(invalid, "invalid companion", out _), "Invalid selector accepted: " + invalid);
    Require(!ReadModifierRules("Wolf: {tamed: {modifiers: []}}", "invalid modifier role", out _), "Companion role in modifier.yml.");
    Require(CreatureYaml.TryReadRuleFile("groups: {Brutes: [Troll]}", "levels_pack.yml", out _, importedGroups, false),
        "Group-only level files must export memberships.");
    const string roleYaml = """
        Global: {modifiers: {fire: 5}}
        Enforcer: {modifiers: {regenerating: 10}}
        Brutes:
          BlackForest:
            modifiers: {fire: 8}
            enforcer: {modifiers: {staggering: 15}}
        Troll: {enforcer: {modifiers: []}}
        """;
    Require(CreatureYaml.TryReadRuleFile(roleYaml, "modifier.yml", out var roles, importedGroups, true) && roles.Count == 5,
        "Role, biome and group selectors must parse together.");
    var scoped = roles.Single(rule => rule.EnforcerOnly && rule.Target == "Brutes");
    RoundTrip(scoped, rule => Require(rule.EnforcerOnly && rule.Biome == "BlackForest" && rule.Prefabs is ["Troll"]
        && rule.Modifiers!["staggering"].Chance == 15 && rule.Modifiers["staggering"].Power == null,
        "Sync must retain leader scope, group membership and omitted tuple fields."));
    RoundTrip(roles.Single(rule => rule.Target == "Troll"), rule => Require(rule.EnforcerOnly && rule.ModifiersCleared &&
        CreatureYaml.ValidateDefinitions(new[] { rule }, "synced leader clear"), "Leader clear must survive synchronization."));
    Require(!CreatureYaml.ValidateDefinitions(new[] { new LevelDefinition { Target = "Troll", EnforcerOnly = true, Health = 2 } },
        "invalid synced role"), "A synced leader-only rule must not alter health.");
    foreach (string invalid in new[] { "Troll: {enforcer: {BlackForest: {modifiers: []}}}", "Troll: {health: 1}",
        "Boss: {enforcer: {modifiers: []}}", "Global: {modifiers: {typo: 5}}" })
        Require(!CreatureYaml.TryReadRuleFile(invalid, "invalid modifier.yml", out _, importedGroups, true), "Invalid modifier rules accepted: " + invalid);
    Require(CreatureYaml.TryReadRuleFile("groups: {Brutes: [Lox]}", "levels_other.yml", out _, importedGroups, false) &&
            !CreatureYaml.TryReadRuleFile(roleYaml, "ambiguous group", out _, importedGroups, true) &&
            CreatureYaml.TryReadRuleFile("groups: {Brutes: [Troll]}\n" + roleYaml, "explicit membership", out _, importedGroups, true),
        "Conflicting imported memberships require an explicit local group.");

    const string invalidScalarLevelYaml = """
        Troll:
          damage: not-a-number
          health: 2
        """;
    Require(
        !CreatureYaml.TryReadLevelDefinitions(invalidScalarLevelYaml, "invalid scalar contract", out _),
        "An invalid level scalar was partially accepted.");

    Require(CreatureYaml.TryReadLevelDefinitions("Global:\n  speed: 0.8\nLox:\n  Meadows:\n    speedPerLevel: 0\n", "speed rules", out var speedRules) &&
            speedRules is [{ Target: "Global", Speed: 0.8f, SpeedPerLevel: null },
                { Target: "Lox", Biome: "Meadows", Speed: null, SpeedPerLevel: 0f }],
        "Speed-only rules, independent omission, explicit zero and nested biome must survive parsing.");
    RoundTrip(new LevelDefinition { Target = "Lox", SpeedPerLevel = 0f },
        definition => Require(definition.Speed == null && definition.SpeedPerLevel == 0f,
            "Speed omission and explicit zero must survive synchronization."));
    foreach (string field in new[] { "speed", "speedPerLevel" })
    foreach (string invalid in new[] { "-0.1", ".nan", ".inf", "-.inf", "not-a-number" })
        Require(!CreatureYaml.TryReadLevelDefinitions($"Global:\n  {field}: {invalid}\n", "invalid speed", out _),
            $"Invalid {field} value {invalid} was accepted.");
    Require(!CreatureYaml.TryReadLevelDefinitions("Global:\n  speed: 0\n", "zero speed", out _),
        "Zero speed must be rejected, not silently interpreted as an unchanged speed.");

    const string multiDocumentLevelYaml = """
        Troll:
          damage: 1
        ---
        Troll:
          damage: 2
        """;
    Require(
        !CreatureYaml.TryReadLevelDefinitions(multiDocumentLevelYaml, "multiple document contract", out _),
        "Additional level YAML documents were silently ignored.");

    const string duplicateCaseLevelYaml = """
        Troll:
          damage: 1
          Damage: 2
        """;
    Require(
        !CreatureYaml.TryReadLevelDefinitions(duplicateCaseLevelYaml, "duplicate key contract", out _),
        "Case-insensitive duplicate level keys were accepted.");

    string legacySource = Path.Combine(Path.GetTempPath(), "levels_test.yaml");
    const string ignoredLevelYaml = """
        Global:
          health: 2
          distanceScaling: [0.1, 0.2, 1000, 4]
          modifierDistanceScaling: invalid
          modifiers: {fire: broken, FIRE: unparsed}
        Troll:
          BlackForest:
            modifiers: []
        Lox:
          modifiers: {unknown: invalid}
        """;
    for (int reload = 0; reload < 2; reload++)
        Require(CreatureYaml.TryReadLevelDefinitions(ignoredLevelYaml, legacySource, out var legacyRules) &&
                legacyRules is [{ Health: 2, DistanceScaling.Count: 4, Modifiers: null, ModifiersCleared: false, ModifierDistanceScaling: null }],
            "Retired modifier blocks must not override, clear or invalidate active level rules.");
    Require(CreatureManagerPlugin.Log.Warnings.Count(message => message.Contains(legacySource)) == 1,
        "One migration notice per legacy file, including modifier-only targets and reloads.");
    Require(!CreatureYaml.TryReadLevelDefinitions(ignoredLevelYaml.Replace("health: 2", "health: invalid"),
            legacySource, out _), "Invalid active stats must still reject the file.");
    Require(ReadModifierRules("# intentionally empty", "modifier.yml", out var emptyRules) && emptyRules.Count == 0,
        "Comment-only modifier.yml must permit zero rolls.");

    const string unknownLevelModifierYaml = """
        Troll:
          modifiers:
            definitelyNotAModifier: 10
        """;
    Require(
        !ReadModifierRules(unknownLevelModifierYaml, "unknown modifier contract", out _),
        "An unknown modifier key was accepted.");
    const string regeneratingModifierYaml = """
        Global:
          modifiers:
            regenerating: 10, 0.01, 20
        """;
    Require(
        ReadModifierRules(
            regeneratingModifierYaml,
            "regenerating modifier contract",
            out List<LevelDefinition> regeneratingLevels),
        "The three-value regenerating tuple was rejected.");
    Require(regeneratingLevels.Count == 1, "The regenerating rule count changed during normalization.");
    Require(
        regeneratingLevels[0].Modifiers?.TryGetValue(
            "regenerating",
            out ModifierDefinition? regeneratingDefinition) == true &&
        regeneratingDefinition.Chance == 10f &&
        regeneratingDefinition.Power == 0.01f &&
        regeneratingDefinition.RegeneratingHealthPerSecondCap == 20f,
        "The regenerating tuple did not preserve its rate and absolute cap.");
    const string regeneratingDefaultCapYaml = """
        Global:
          modifiers:
            regenerating: 10, 0.01
        """;
    Require(
        ReadModifierRules(
            regeneratingDefaultCapYaml,
            "regenerating default cap contract",
            out List<LevelDefinition> regeneratingDefaultCapLevels),
        "A regenerating tuple that omits the optional cap was rejected.");
    Require(
        regeneratingDefaultCapLevels[0].Modifiers?["regenerating"].RegeneratingHealthPerSecondCap == null,
        "An omitted regenerating cap did not remain available for inheritance and the runtime default.");
    ModifierDefinition inheritedRegenerating = new()
    {
        Chance = 5f,
        Power = 0.005f,
        RegeneratingHealthPerSecondCap = 15f
    };
    inheritedRegenerating.OverlayFrom(regeneratingDefaultCapLevels[0].Modifiers!["regenerating"]);
    Require(
        inheritedRegenerating.Power == 0.01f &&
        inheritedRegenerating.RegeneratingHealthPerSecondCap == 15f,
        "An omitted regenerating cap did not preserve the inherited cap.");
    const string regeneratingUnlimitedCapYaml = """
        Global:
          modifiers:
            regenerating: 10, 0.01, 0
        """;
    Require(
        ReadModifierRules(
            regeneratingUnlimitedCapYaml,
            "regenerating unlimited cap contract",
            out List<LevelDefinition> regeneratingUnlimitedCapLevels) &&
        regeneratingUnlimitedCapLevels[0].Modifiers?["regenerating"].RegeneratingHealthPerSecondCap == 0f,
        "The explicit unlimited regenerating cap was not preserved.");
    const string regeneratingDefaultsYaml = """
        Global:
          modifiers:
            regenerating: 10
        """;
    Require(
        ReadModifierRules(
            regeneratingDefaultsYaml,
            "regenerating defaults contract",
            out List<LevelDefinition> regeneratingDefaultsLevels),
        "A chance-only regenerating tuple was rejected.");
    Require(
        regeneratingDefaultsLevels[0].Modifiers?["regenerating"].Power == null &&
        regeneratingDefaultsLevels[0].Modifiers?["regenerating"].RegeneratingHealthPerSecondCap == null,
        "Omitted regenerating values did not remain available for inheritance and runtime defaults.");
    string chanceOnlyModifierYaml =
        "Global:\n  modifiers:\n" +
        string.Join(
            "\n",
            CreatureModifierCatalog.Keys.Select(modifier => $"    {modifier}: 10")) +
        "\n";
    const string combat = "Global:\n  modifiers:\n    ";
    const string corrosive = combat + "corrosive: ";
    Require(ReadModifierRules(corrosive + "5, 0.5, 0.01, 0.5, 5", "corrosive", out var corrosionRules),
        "Corrosive accepts both durability effects.");
    Require(ReadModifierRules(corrosive + "10, 0", "partial corrosive", out var corrosionOverride),
        "A partial Corrosive override can disable the wear bonus.");
    RoundTrip(corrosionRules[0], rule =>
    {
        var effect = rule.Modifiers!["corrosive"];
        Require(effect is { Chance: 5f, Power: 0.5f, SecondaryPower: 0.01f, Cooldown: null, ProcChance: 0.5f, Duration: 5f },
            "Corrosive tuple order survives sync.");
        effect.OverlayFrom(corrosionOverride[0].Modifiers!["corrosive"]);
        Require(effect is { Chance: 10f, Power: 0f, SecondaryPower: 0.01f, Cooldown: null, ProcChance: 0.5f, Duration: 5f },
            "Corrosive inherits only omitted trailing values.");
    });
    Require(ReadModifierRules(corrosive + "5, 0.5, 0, 1, 2.5", "wear only", out var wearOnly) &&
            wearOnly[0].Modifiers!["corrosive"] is { SecondaryPower: 0f, ProcChance: 1f, Duration: 2.5f },
        "Zero periodic corrosion and fractional duration are allowed.");
    foreach (string invalid in new[] { "5, 0.5, 0.01, -1", "5, 0.5, 0.01, 10, 5", "5, 0, -1", "5, 0, 1.1", "5, 0, NaN", "5, 0, 0.01, 1, 0" })
        Require(!ReadModifierRules(corrosive + invalid, "invalid corrosive", out _), "Invalid Corrosive tuple: " + invalid);
    const string reflection = combat + "reflection: 5, 0.1, 0.5";
    foreach (int? cap in new int?[] { null, 0, 25, int.MaxValue })
    {
        string tuple = cap.HasValue ? reflection + ", " + cap.Value : reflection;
        Require(ReadModifierRules(tuple, "reflection", out var rules), "Valid Reflection tuple: " + tuple);
        RoundTrip(rules[0], rule =>
            Require(rule.Modifiers!["reflection"] is { Chance: 5f, Power: 0.1f, ProcChance: 0.5f } value &&
                    value.ReflectionDamageCap == cap, "Reflection fields must survive server sync"));
    }
    foreach (string invalid in new[] { "-1", "1.5", "NaN", "2147483648", "25, 1", "" })
        Require(!ReadModifierRules(reflection + ", " + invalid, "invalid reflection", out _),
            "Invalid Reflection cap: " + invalid);
    Require(ReadModifierRules(combat + "blinding: 5, 4, 0.125, 3\n    overwhelming: 5, 0.3\n    defiant: 5, 0.5", "combat", out var combatRules),
        "New combat modifiers must load together.");
    RoundTrip(combatRules[0], rule =>
    {
        Require(rule.Modifiers!["overwhelming"].Power == 0.3f && rule.Modifiers["defiant"].Power == 0.5f &&
                rule.Modifiers["blinding"] is { Chance: 5f, Power: 4f, Cooldown: null, ProcChance: 0.125f, Duration: 3f },
            "Scaling, visibility in meters, proc chance and duration must survive sync.");
    });
    const string extended = """
        Global:
          modifiers:
            overwhelming: 5, 10
            attackSpeed: 5, 2
            swift: 5, 2
            corrosive: 5, 10, 1, 0.5, 5
            disruptive: 5, 10, 10, 1, 6
        Troll:
          enforcer:
            modifiers:
              Disruptive: 10, 2, 3, 0.5, 6
        """;
    int warningsBeforeLimits = CreatureManagerPlugin.Log.Warnings.Count;
    Require(ReadModifierRules(extended, "extended ratios", out var extendedRules), "Extended ratios should load.");
    RoundTrip(extendedRules, rules =>
    {
        Require(CreatureYaml.ValidateDefinitions(rules, "synced extended ratios"), "Extended ratios survive validation.");
        var global = rules.Single(rule => !rule.EnforcerOnly).Modifiers!;
        Require(global["overwhelming"].Power == 10 && global["attackSpeed"].Power == 2 && global["swift"].Power == 2 &&
                global["corrosive"] is { Power: 10, SecondaryPower: 1, ProcChance: 0.5f } &&
                global["disruptive"] is { Power: 10, SecondaryPower: 10, ProcChance: 1 } &&
                rules.Single(rule => rule.EnforcerOnly).Modifiers!["disruptive"] is { Power: 2, SecondaryPower: 3, ProcChance: 0.5f },
            "Keep primary, secondary and trigger values independent for ordinary and Enforcer rules.");
    });
    Require(CreatureManagerPlugin.Log.Warnings.Count == warningsBeforeLimits, "Valid ratios should not emit clamp warnings.");
    foreach (string invalid in new[] { "overwhelming: 5, -1", "overwhelming: 5, 10.01", "corrosive: 5, 10.01", "defiant: 5, 0.91",
        "blinding: 5, 0", "blinding: 5, 65", "blinding: 5, 8, -1", "blinding: 5, 8, 1.01", "blinding: 5, 8, 0.5, 0" })
        Require(!ReadModifierRules(combat + invalid, "invalid combat modifier", out _), "Invalid modifier: " + invalid);
    const string soulRule = "Global:\n  modifiers:\n    soulbound: ";
    Require(ReadModifierRules(soulRule + "5, 24.5, 3, 10", "soulbound", out var souls),
        "Soulbound must accept a fractional radius and whole link count.");
    RoundTrip(souls[0], rule =>
        Require(rule.Modifiers?["soulbound"] is { Chance: 5f, Power: 24.5f, MaxActivations: 3, Cooldown: 10f },
            "Soulbound radius, link cap and cooldown must survive server sync."));
    Require(ReadModifierRules(soulRule + "0, 64", "soulbound", out var partialSoul) &&
        partialSoul[0].Modifiers?["soulbound"] is { Chance: 0f, Power: 64f, MaxActivations: null, Cooldown: null },
        "Soulbound must preserve explicit zero weight and omitted settings for inheritance.");
    foreach (string tuple in new[] { "5, 0", "5, 65", "5, NaN", "5, 24, 2.5", "5, 24, 0", "5, 24, 9",
        "5, 24, 3, 0", "5, 24, 3, 3601", "5, 24, , 10", "5, 24, 3, 10, 1" })
        Require(!ReadModifierRules(soulRule + tuple, "soulbound", out _), "Invalid Soulbound tuple: " + tuple);
    const string voidcallerRule = "Global:\n  modifiers:\n    voidcaller: ";
    Require(ReadModifierRules(voidcallerRule + "7, 22, 0.5, 4.25, 9", "voidcaller", out var gates),
        "Voidcaller must parse its full tuple.");
    RoundTrip(gates[0], rule =>
    {
        var gate = rule.Modifiers!["voidcaller"];
        Require(gate is { Chance: 7f, Power: 22f, Duration: 0.5f, Radius: 4.25f, MaxRange: 9f },
            "Voidcaller cooldown, cast time, radius and drop height must survive server sync.");
        Require(ReadModifierRules(voidcallerRule + "9, 45", "voidcaller", out var shortGate),
            "Voidcaller accepts a cooldown override.");
        gate.OverlayFrom(shortGate[0].Modifiers!["voidcaller"]);
        Require(gate is { Chance: 9f, Power: 45f, Duration: 0.5f, Radius: 4.25f, MaxRange: 9f },
            "A cooldown override must inherit the cast time, radius and height.");
    });
    Require(ReadModifierRules(voidcallerRule + "5, 25, 1.5, 8", "voidcaller", out var radiusOnly) &&
        radiusOnly[0].Modifiers!["voidcaller"] is { Radius: 8f, MaxRange: null },
        "The fourth value is always radius, even without an outdoor height.");
    Require(ReadModifierRules(voidcallerRule + "5, 25, 30, 1, 32", "voidcaller", out _),
        "Maximum cast time, minimum gate radius and maximum outdoor height are inclusive.");
    foreach (string tuple in new[] { "5, 0", "5, 30, 0", "5, 30, 0.499", "5, 30, 30.01", "5, 30, NaN",
                 "5, 30, 3, 0.99", "5, 30, 3, 8.01", "5, 30, 3, NaN",
                 "5, 30, , 8", "5, 30, 3, 3, 0", "5, 30, 3, 3, 33", "5, 30, 3, 3, 8, 1" })
        Require(!ReadModifierRules(voidcallerRule + tuple, "voidcaller", out _), "Invalid Voidcaller tuple: " + tuple);
    const string necromancerRule = "Global:\n  modifiers:\n    necromancer: ";
    Require(ReadModifierRules(necromancerRule + "7, 4.5, 2", "necromancer", out var necromancerRules) &&
            necromancerRules[0].Modifiers?["necromancer"] is { Chance: 7f, Power: 4.5f, MaxActivations: 2 } &&
            ReadModifierRules(necromancerRule + "7, 4.5", "necromancer", out var inheritedNecromancerRules) &&
            inheritedNecromancerRules[0].Modifiers?["necromancer"] is { Power: 4.5f, MaxActivations: null },
        "Necromancer must preserve positive channel seconds, integer lifetime cap and omitted fields.");
    foreach (string tuple in new[] { "5, 0", "5, -1", "5, NaN", "5, 3, 0", "5, 3, 2.5", "5, 3, 5, 1" })
        Require(!ReadModifierRules(necromancerRule + tuple, "necromancer", out _), "Invalid Necromancer tuple: " + tuple);
    const string disorientingRule = "Global:\n  modifiers:\n    disorienting: ";
    foreach (float probability in new[] { 0f, 0.5f, 1f })
        Require(ReadModifierRules(disorientingRule + "5, " + probability.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "disorienting", out var disorientingRules) && disorientingRules[0].Modifiers?["disorienting"].ProcChance == probability,
            "Disorienting proc chance must survive parsing, including explicit zero.");
    Require(ReadModifierRules(disorientingRule + "5, 0.5, 1.75", "disorienting", out var timedDisorienting),
        "Disorienting accepts fractional seconds.");
    RoundTrip(timedDisorienting[0], rule =>
    {
        var effect = rule.Modifiers!["disorienting"];
        Require(effect.Chance == 5f && effect.ProcChance == 0.5f && effect.Power == null && effect.Duration == 1.75f,
            "Disorienting proc chance and duration survive server sync.");
        effect.OverlayFrom(new ModifierDefinition { Chance = 10f });
        Require(effect.Chance == 10f && effect.ProcChance == 0.5f && effect.Power == null && effect.Duration == 1.75f,
            "A chance-only override keeps the inherited proc chance and duration.");
    });
    foreach (string tuple in new[] { "5, -1", "5, 10, 5", "5, 0.5, NaN", "5, , 1", "5, 0.5, 1, 2" })
        Require(!ReadModifierRules(disorientingRule + tuple, "disorienting", out _), "Invalid Disorienting tuple: " + tuple);
    const string homingRule = "Global:\n  modifiers:\n    homing: ";
    Require(ReadModifierRules(homingRule + "5, 0.5", "homing", out var homingRules), "Homing defaults");
    RoundTrip(homingRules[0], rule =>
    {
        var shot = rule.Modifiers!["homing"].Clone();
        Require(shot is { Chance: 5f, Power: .5f }, "Homing strong chance survives sync and cloning");
        Require(ReadModifierRules(homingRule + "10, 0", "homing", out var weak), "Always weak");
        RoundTrip(weak[0], synced => shot.OverlayFrom(synced.Modifiers!["homing"]));
        Require(shot is { Chance: 10f, Power: 0f }, "Explicit zero overrides the inherited strong chance");
        Require(ReadModifierRules(homingRule + "20", "homing", out var partial), "Roll weight only");
        shot.OverlayFrom(partial[0].Modifiers!["homing"]);
        Require(shot is { Chance: 20f, Power: 0f }, "Omitted strong chance inherits zero");
        Require(ReadModifierRules(homingRule + "5, 1", "homing", out var strong), "Strong first volley");
        shot.OverlayFrom(strong[0].Modifiers!["homing"]);
        Require(shot.Power == 1f, "Strong first volley override");
    });
    foreach (string tuple in new[] { "5, -0.1", "5, 1.1", "5, NaN", "5, 0.5, 0", "5, 75, 1, 0.05" })
        Require(!ReadModifierRules(homingRule + tuple, "homing", out _), "Invalid Homing tuple: " + tuple);
    Require(
        ReadModifierRules(
            chanceOnlyModifierYaml,
            "chance-only modifier contract",
            out List<LevelDefinition> chanceOnlyModifierLevels),
        "At least one modifier rejected a tuple containing only its required chance.");
    Require(
        chanceOnlyModifierLevels[0].Modifiers is { Count: 40 } chanceOnlyModifiers &&
        chanceOnlyModifiers.Values.All(value =>
            value.Chance == 10f &&
            value.Power == null &&
            value.Cooldown == null &&
            value.MaxActivations == null &&
            value.MaxRange == null &&
            value.StartEffect == null &&
            value.ProcChance == null &&
            value.Duration == null &&
            value.SecondaryPower == null &&
            value.Radius == null &&
            value.MaxKarmaGain == null &&
            value.FleeHealthRatio == null &&
            value.RegeneratingHealthPerSecondCap == null &&
            value.ReapingHealMaxActivations == null &&
            value.ReapingMaxHealthPerKill == null &&
            value.ReapingMaxHealthCap == null &&
            value.ReapingDamagePerKill == null &&
            value.ReapingDamageCap == null &&
            value.ReapingScalePerKill == null &&
            value.ReapingScaleCap == null),
        "Chance-only modifier tuples did not leave all omitted trailing values available for inheritance.");
    const string partialTrailingModifierYaml = """
        Global:
          modifiers:
            deathward: 10, 0.3, 12
            reflection: 10, 0.25
            exposed: 10, 0.2, 0.6
            crippling: 10, 0.3, 0.4, 0.5
            adrenalineDrain: 10, 0.2, 0.3, 0.4
            toxicAura: 10, 0.05
            reaping: 10, 0.05, 12, 0.1
            juggernaut: 10, 200
            blamer: 10, 0.5, 45
        """;
    Require(
        ReadModifierRules(
            partialTrailingModifierYaml,
            "partial trailing modifier contract",
            out List<LevelDefinition> partialTrailingModifierLevels),
        "A valid special modifier tuple with omitted trailing values was rejected.");
    Dictionary<string, ModifierDefinition> partialModifiers =
        partialTrailingModifierLevels[0].Modifiers ??
        throw new InvalidOperationException("Partial trailing modifier map was not produced.");
    Require(
        partialModifiers["deathward"].Power == 0.3f &&
        partialModifiers["deathward"].Cooldown == 12f &&
        partialModifiers["deathward"].MaxActivations == null,
        "Deathward did not preserve its supplied prefix while leaving maxActivations omitted.");
    Require(
        partialModifiers["reflection"].Power == 0.25f &&
        partialModifiers["reflection"].ProcChance == null,
        "Reflection did not leave its omitted procChance available for inheritance.");
    Require(
        partialModifiers["exposed"].ProcChance == 0.6f &&
        partialModifiers["exposed"].Duration == null,
        "A standard affliction did not leave its omitted duration available for inheritance.");
    Require(
        partialModifiers["crippling"].SecondaryPower == 0.4f &&
        partialModifiers["crippling"].ProcChance == 0.5f &&
        partialModifiers["crippling"].Duration == null,
        "A split affliction did not preserve the supplied prefix.");
    Require(
        partialModifiers["adrenalineDrain"].SecondaryPower == 0.3f &&
        partialModifiers["adrenalineDrain"].ProcChance == 0.4f &&
        partialModifiers["adrenalineDrain"].Duration == null,
        "Adrenaline Drain did not preserve the supplied prefix.");
    Require(
        !partialModifiers["toxicAura"].Radius.HasValue && partialModifiers["toxicAura"].Power == 0.05f,
        "Toxic Aura did not preserve its poison strength or invented a radius override.");
    Require(!ReadModifierRules(
            "Global:\n  modifiers:\n    toxicAura: 10, 0.05, 6\n",
            "removed toxic aura radius contract", out _),
        "Toxic Aura accepted the removed radius field.");
    CheckToxicAuraAlias();
    CheckFixedBlinkEffect();
    Require(
        partialModifiers["reaping"].ReapingHealMaxActivations == 12 &&
        partialModifiers["reaping"].ReapingMaxHealthPerKill == 0.1f &&
        partialModifiers["reaping"].ReapingMaxHealthCap == null,
        "Reaping did not preserve the supplied prefix.");
    Require(
        partialModifiers["juggernaut"].Power == 200f &&
        partialModifiers["juggernaut"].Cooldown == null,
        "Juggernaut did not leave its omitted cooldown available for inheritance.");
    Require(
        partialModifiers["blamer"].MaxKarmaGain == 45f &&
        partialModifiers["blamer"].FleeHealthRatio == null,
        "Blamer did not leave its omitted flee threshold available for inheritance.");
    ModifierDefinition inheritedDeathward = new()
    {
        Chance = 5f,
        Power = 0.2f,
        Cooldown = 10f,
        MaxActivations = 3
    };
    inheritedDeathward.OverlayFrom(partialModifiers["deathward"]);
    Require(
        inheritedDeathward.Chance == 10f &&
        inheritedDeathward.Power == 0.3f &&
        inheritedDeathward.Cooldown == 12f &&
        inheritedDeathward.MaxActivations == 3,
        "An omitted trailing modifier value did not preserve its inherited value.");
    const string emptyInteriorModifierYaml = """
        Global:
          modifiers:
            deathward: 10, , 12
        """;
    Require(
        !ReadModifierRules(
            emptyInteriorModifierYaml,
            "empty interior modifier contract",
            out _),
        "An empty interior modifier tuple position was collapsed and reinterpreted.");
    const string danglingModifierCommaYaml = """
        Global:
          modifiers:
            reflection: 10,
        """;
    Require(
        !ReadModifierRules(
            danglingModifierCommaYaml,
            "dangling modifier comma contract",
            out _),
        "A dangling modifier tuple comma was accepted as trailing omission.");
    const string excessiveModifierValuesYaml = """
        Global:
          modifiers:
            unflinching: 10, 1
        """;
    Require(
        !ReadModifierRules(
            excessiveModifierValuesYaml,
            "excessive modifier values contract",
            out _),
        "A modifier tuple accepted values beyond its schema.");
    Require(
        CreatureModifierCatalog.Keys.Count == 40 &&
        CreatureModifierCatalog.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 40,
        "The pure modifier catalog is incomplete or contains duplicate keys.");
    IReadOnlyList<ModifierIconSpec> modifierIcons = ModifierIconSource.All;
    Require(
        modifierIcons.Count == CreatureModifierCatalog.Keys.Count &&
        modifierIcons.Select(icon => icon.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() == modifierIcons.Count &&
        new HashSet<string>(modifierIcons.Select(icon => icon.Key), StringComparer.OrdinalIgnoreCase)
            .SetEquals(CreatureModifierCatalog.Keys),
        "Modifier icon keys do not match the complete modifier catalog.");
    foreach (ModifierIconSpec icon in modifierIcons)
    {
        for (int y = 0; y < ModifierIconSource.Size; y++)
        {
            for (int x = 0; x < ModifierIconSource.Size; x++)
            {
                ModifierIconTone tone = icon.GetTone(x, y);
                if (tone != ModifierIconTone.Clear)
                {
                    _ = icon.GetColor(tone);
                }
            }
        }
    }

    ModifierChanceDefinition modifierChances = new();
    modifierChances.Set("EnRaGeD", 25f);
    Require(
        modifierChances.Get("enraged") == 25f,
        "Modifier chance storage is not case-insensitive.");
    ModifierPowerDefinition modifierPowers = new();
    modifierPowers.Set("FiRe", 0.2f);
    Require(
        modifierPowers.Get("fire") == 0.2f,
        "Modifier primary-power storage is not case-insensitive.");

    const string duplicateCaseGenericYaml = """
        - prefab: Troll
          enabled: true
          Enabled: false
        """;
    Require(
        !CreatureYaml.TryReadDefinitions<CreatureDefinition>(duplicateCaseGenericYaml, "generic duplicate key contract", out _),
        "Case-insensitive duplicate generic YAML keys were accepted.");

    const string multiDocumentGenericYaml = """
        - prefab: Troll
        ---
        - prefab: Boar
        """;
    Require(
        !CreatureYaml.TryReadDefinitions<CreatureDefinition>(multiDocumentGenericYaml, "generic multiple document contract", out _),
        "Additional generic YAML documents were silently ignored.");

    Require(
        !CreatureYaml.TryReadDefinitions<CreatureDefinition>("null", "generic null root contract", out _),
        "A null generic YAML root was accepted as an empty definition list.");
    Require(
        !CreatureYaml.TryReadDefinitions<CreatureDefinition>("---", "generic empty document contract", out _),
        "An explicit empty YAML document was accepted as an empty definition list.");
    Require(
        CreatureYaml.TryReadDefinitions<CreatureDefinition>("[]", "generic explicit empty sequence contract", out List<CreatureDefinition> explicitEmptyDefinitions) &&
        explicitEmptyDefinitions.Count == 0,
        "An explicit empty definition sequence was rejected.");

    const string numericAttackEnumYaml = """
        - prefab: test_attack
          attack: [999, swing]
        """;
    Require(
        !CreatureYaml.TryReadDefinitions<AttackDefinition>(numericAttackEnumYaml, "numeric attack enum contract", out _),
        "An undefined numeric attack enum was accepted.");

    const string positionalProjectileYaml = """
        - prefab: test_attack
          projectile: [test_projectile, '', '', 2]
        """;
    Require(
        !CreatureYaml.TryReadDefinitions<AttackDefinition>(positionalProjectileYaml, "projectile position contract", out _),
        "Empty projectile tuple positions were collapsed and reinterpreted.");

    const string numericDamageModifierYaml = """
        - prefab: Troll
          character:
            damageModifiers:
              fire: 999
        """;
    Require(
        !CreatureYaml.TryReadDefinitions<CreatureDefinition>(numericDamageModifierYaml, "numeric damage modifier contract", out _),
        "An undefined numeric damage modifier enum was accepted.");

    const string randomHairYaml = """
        - prefab: Vincent
          humanoid:
            randomArmor: []
            randomHair: [NPC_White_Hair0, NPC_White_Hair1]
        """;
    Require(
        CreatureYaml.TryReadDefinitions<CreatureDefinition>(randomHairYaml, "random hair contract", out List<CreatureDefinition> randomHairDefinitions),
        "A valid humanoid.randomHair list was rejected.");
    Require(
        randomHairDefinitions is [{ Humanoid.RandomHair: ["NPC_White_Hair0", "NPC_White_Hair1"] }],
        "humanoid.randomHair did not parse to the expected values.");

    const string partialAppearanceYaml = """
        - prefab: partial_appearance
          appearance:
            skinColor: '#A1B2C3'
        """;
    Require(
        CreatureYaml.TryReadDefinitions<CreatureDefinition>(partialAppearanceYaml, "partial appearance contract", out List<CreatureDefinition> partialAppearanceDefinitions),
        "A partial appearance mapping was rejected.");
    Require(
        partialAppearanceDefinitions is [{ Appearance.SkinColor: "#A1B2C3", Appearance.Hair: null, Appearance.ModelIndex: null }],
        "A partial appearance mapping did not preserve inherited fields.");

    const string clearAppearanceYaml = """
        - prefab: clear_appearance
          appearance:
            hair: ''
            beard: '   '
        """;
    Require(
        CreatureYaml.TryReadDefinitions<CreatureDefinition>(clearAppearanceYaml, "appearance clear contract", out List<CreatureDefinition> clearAppearanceDefinitions),
        "Explicit appearance hair/beard clears were rejected.");
    Require(
        clearAppearanceDefinitions is [{ Appearance.Hair: "", Appearance.Beard: "" }],
        "Appearance hair/beard clears were not normalized to empty strings.");

    const string emptyAppearanceYaml = """
        - prefab: empty_appearance
          appearance: {}
        """;
    Require(
        CreatureYaml.TryReadDefinitions<CreatureDefinition>(emptyAppearanceYaml, "empty appearance contract", out List<CreatureDefinition> emptyAppearanceDefinitions),
        "An empty appearance mapping was rejected.");
    Require(
        emptyAppearanceDefinitions is [{ Appearance: null }],
        "An empty appearance mapping was not normalized to a no-op.");

    const string invalidAppearanceColorYaml = """
        - prefab: invalid_appearance_color
          appearance:
            hairColor: '112233'
        """;
    Require(
        !CreatureYaml.TryReadDefinitions<CreatureDefinition>(invalidAppearanceColorYaml, "invalid appearance color contract", out _),
        "An appearance color without the required #RRGGBB format was accepted.");

    const string negativeAppearanceModelYaml = """
        - prefab: invalid_appearance_model
          appearance:
            modelIndex: -1
        """;
    Require(
        !CreatureYaml.TryReadDefinitions<CreatureDefinition>(negativeAppearanceModelYaml, "negative appearance model contract", out _),
        "A negative appearance.modelIndex was accepted.");

    const string unsupportedAppearanceTupleYaml = """
        - prefab: unsupported_appearance_tuple
          appearance: 'Hair, Beard, #FFFFFF, #FFFFFF, 0'
        """;
    Require(
        !CreatureYaml.TryReadDefinitions<CreatureDefinition>(unsupportedAppearanceTupleYaml, "unsupported appearance tuple contract", out _),
        "The unsupported scalar appearance tuple was accepted.");

    Require(
        CreatureYaml.TryParseAppearanceColor("#00A1FF", out _),
        "A valid #RRGGBB appearance color could not be parsed for runtime use.");
    Require(
        !CreatureYaml.TryParseAppearanceColor("00A1FF", out _),
        "The runtime appearance color parser accepted a value without '#'.");

    const string explicitNullProjectileYaml = """
        - prefab: BombBlob_Tar_projectile
          projectile:
            spawnOnHit: null
        """;
    Require(
        CreatureYaml.TryReadDefinitions<ProjectileDefinition>(explicitNullProjectileYaml, "explicit null projectile contract", out List<ProjectileDefinition> explicitNullProjectileDefinitions),
        "An explicit null projectile.spawnOnHit was rejected.");
    Require(
        explicitNullProjectileDefinitions is [{ Projectile.SpawnOnHitSpecified: true, Projectile.SpawnOnHit: null }],
        "Explicit null projectile.spawnOnHit did not retain field presence.");
    Require(
        explicitNullProjectileDefinitions[0].Projectile is
        {
            RandomSpawnOnHitSpecified: false,
            RandomSpawnOnHit: null,
            RandomSpawnOnHitCountSpecified: false,
            RandomSpawnOnHitCount: null
        },
        "Omitted random projectile fields did not remain inherited.");
    string explicitNullProjectileBundle = serializer.Serialize(explicitNullProjectileDefinitions);
    Require(
        explicitNullProjectileBundle.Contains("spawnOnHit:", StringComparison.Ordinal) &&
        !explicitNullProjectileBundle.Contains("serializedSpawnOnHit:", StringComparison.OrdinalIgnoreCase),
        "Explicit null projectile.spawnOnHit was omitted or leaked its DTO surrogate name during serialization.");
    Require(
        CreatureYaml.TryReadDefinitions<ProjectileDefinition>(explicitNullProjectileBundle, "serialized explicit null projectile contract", out List<ProjectileDefinition> roundTrippedExplicitNullProjectileDefinitions),
        "Serialized explicit null projectile.spawnOnHit could not be read.");
    Require(
        roundTrippedExplicitNullProjectileDefinitions is [{ Projectile.SpawnOnHitSpecified: true, Projectile.SpawnOnHit: null }],
        "Explicit null projectile.spawnOnHit was not preserved through bundle serialization.");

    const string emptyProjectileBlockYaml = """
        - prefab: empty_projectile_block
          projectile: {}
        """;
    Require(
        CreatureYaml.TryReadDefinitions<ProjectileDefinition>(emptyProjectileBlockYaml, "empty projectile block contract", out List<ProjectileDefinition> emptyProjectileBlockDefinitions),
        "An empty projectile block was rejected.");
    Require(
        emptyProjectileBlockDefinitions is [{ Projectile: null }],
        "An empty projectile block was not normalized to a no-op.");

    const string randomSpawnProjectileYaml = """
        - prefab: ThorProjectile3_RtD
          projectile:
            spawnOnHit: null
            randomSpawnOnHit: [Fairy1_RtD, Fairy2_RtD]
            randomSpawnOnHitCount: 1
        """;
    Require(
        CreatureYaml.TryReadDefinitions<ProjectileDefinition>(randomSpawnProjectileYaml, "random spawn projectile contract", out List<ProjectileDefinition> randomSpawnProjectileDefinitions),
        "A valid projectile.randomSpawnOnHit definition was rejected.");
    Require(
        randomSpawnProjectileDefinitions is
        [{ Projectile:
            {
                SpawnOnHitSpecified: true,
                SpawnOnHit: null,
                RandomSpawnOnHitSpecified: true,
                RandomSpawnOnHit: ["Fairy1_RtD", "Fairy2_RtD"],
                RandomSpawnOnHitCountSpecified: true,
                RandomSpawnOnHitCount: 1
            } }],
        "Random projectile spawn fields were not parsed with their presence intact.");
    string randomSpawnProjectileBundle = serializer.Serialize(randomSpawnProjectileDefinitions);
    Require(
        randomSpawnProjectileBundle.Contains("randomSpawnOnHit:", StringComparison.Ordinal) &&
        randomSpawnProjectileBundle.Contains("randomSpawnOnHitCount: 1", StringComparison.Ordinal) &&
        !randomSpawnProjectileBundle.Contains("randomSpawnOnHitSpecified", StringComparison.OrdinalIgnoreCase),
        "Random projectile spawn fields were omitted or leaked DTO presence metadata during serialization.");
    Require(
        CreatureYaml.TryReadDefinitions<ProjectileDefinition>(randomSpawnProjectileBundle, "serialized random spawn projectile contract", out List<ProjectileDefinition> roundTrippedRandomSpawnDefinitions) &&
        roundTrippedRandomSpawnDefinitions is
        [{ Projectile.RandomSpawnOnHitSpecified: true, Projectile.RandomSpawnOnHitCountSpecified: true }],
        "Random projectile spawn fields were not preserved through bundle serialization.");

    const string clearRandomSpawnProjectileYaml = """
        - prefab: clear_random_spawn_projectile
          projectile:
            randomSpawnOnHit: []
        """;
    Require(
        CreatureYaml.TryReadDefinitions<ProjectileDefinition>(clearRandomSpawnProjectileYaml, "clear random spawn projectile contract", out List<ProjectileDefinition> clearRandomSpawnDefinitions),
        "An explicit empty projectile.randomSpawnOnHit list was rejected.");
    Require(
        clearRandomSpawnDefinitions is [{ Projectile.RandomSpawnOnHitSpecified: true, Projectile.RandomSpawnOnHit: [] }],
        "An explicit empty projectile.randomSpawnOnHit list did not retain clear semantics.");
    Require(
        serializer.Serialize(clearRandomSpawnDefinitions).Contains("randomSpawnOnHit: []", StringComparison.Ordinal),
        "An explicit empty projectile.randomSpawnOnHit list was omitted during serialization.");

    const string zeroRandomSpawnCountYaml = """
        - prefab: disable_random_spawn_projectile
          projectile:
            randomSpawnOnHitCount: 0
        """;
    Require(
        CreatureYaml.TryReadDefinitions<ProjectileDefinition>(zeroRandomSpawnCountYaml, "zero random spawn count contract", out List<ProjectileDefinition> zeroRandomSpawnCountDefinitions) &&
        zeroRandomSpawnCountDefinitions is [{ Projectile.RandomSpawnOnHitCountSpecified: true, Projectile.RandomSpawnOnHitCount: 0 }],
        "projectile.randomSpawnOnHitCount 0 was not accepted as an explicit disable value.");

    string[] invalidRandomSpawnProjectileYaml =
    {
        "- prefab: invalid_null_random_spawn\n  projectile:\n    randomSpawnOnHit: null\n",
        "- prefab: invalid_blank_random_spawn\n  projectile:\n    randomSpawnOnHit: ['']\n",
        "- prefab: invalid_negative_random_count\n  projectile:\n    randomSpawnOnHitCount: -1\n",
        $"- prefab: invalid_large_random_count\n  projectile:\n    randomSpawnOnHitCount: {CreatureYaml.MaxExpandedSpawnPrefabCount + 1}\n",
        "- prefab: invalid_null_random_count\n  projectile:\n    randomSpawnOnHitCount: null\n"
    };
    foreach (string invalidRandomSpawnYaml in invalidRandomSpawnProjectileYaml)
    {
        Require(
            !CreatureYaml.TryReadDefinitions<ProjectileDefinition>(invalidRandomSpawnYaml, "invalid random spawn projectile contract", out _),
            "An invalid random projectile spawn definition was accepted.");
    }

    const string emptySpawnOnHitYaml = """
        - prefab: invalid_empty_spawn_on_hit
          projectile:
            spawnOnHit: ''
        """;
    Require(
        !CreatureYaml.TryReadDefinitions<ProjectileDefinition>(emptySpawnOnHitYaml, "empty spawnOnHit contract", out _),
        "An empty projectile.spawnOnHit prefab name was accepted.");

    const string emptySpawnPrefabsYaml = """
        - prefab: invalid_empty_spawn_prefabs
          spawnAbility:
            spawnPrefabs: []
        """;
    Require(
        !CreatureYaml.TryReadDefinitions<ProjectileDefinition>(emptySpawnPrefabsYaml, "empty spawnPrefabs contract", out _),
        "An empty spawnAbility.spawnPrefabs list was accepted.");

    const string nullSpawnPrefabsYaml = """
        - prefab: invalid_null_spawn_prefabs
          spawnAbility:
            spawnPrefabs: null
        """;
    Require(
        !CreatureYaml.TryReadDefinitions<ProjectileDefinition>(nullSpawnPrefabsYaml, "null spawnPrefabs contract", out _),
        "A null spawnAbility.spawnPrefabs value was accepted.");

    const string weightedSpawnPrefabsYaml = """
        - prefab: weighted_spawn_prefabs
          spawnAbility:
            spawnPrefabs: [Skeleton:10, Blob]
        """;
    Require(
        CreatureYaml.TryReadDefinitions<ProjectileDefinition>(weightedSpawnPrefabsYaml, "weighted spawnPrefabs contract", out List<ProjectileDefinition> weightedSpawnPrefabDefinitions),
        "Valid weighted spawnAbility.spawnPrefabs entries were rejected.");
    Require(
        weightedSpawnPrefabDefinitions is [{ SpawnAbility.SpawnPrefabs: ["Skeleton:10", "Blob"] }],
        "Weighted spawnAbility.spawnPrefabs scalar values were not preserved by the DTO.");
    Require(
        CreatureYaml.TryParseSpawnPrefabEntry("Skeleton:10", out string weightedPrefabName, out int weightedPrefabWeight, out _) &&
        weightedPrefabName == "Skeleton" && weightedPrefabWeight == 10,
        "A weighted spawn prefab entry did not parse to the expected name and weight.");
    Require(
        CreatureYaml.TryParseSpawnPrefabEntry("Blob", out string defaultWeightPrefabName, out int defaultPrefabWeight, out _) &&
        defaultWeightPrefabName == "Blob" && defaultPrefabWeight == 1,
        "An unweighted spawn prefab entry did not default to weight 1.");
    Require(
        CreatureYaml.TryParseSpawnPrefabEntry("namespace:Skeleton:10", out string colonPrefabName, out int colonPrefabWeight, out _) &&
        colonPrefabName == "namespace:Skeleton" && colonPrefabWeight == 10,
        "The weighted spawn prefab parser did not split only the final colon.");

    string[] invalidWeightedSpawnPrefabEntries =
    {
        "",
        ":10",
        "Skeleton:",
        "Skeleton:0",
        "Skeleton:-1",
        "Skeleton:1.5",
        "Skeleton:many",
        $"Skeleton:{CreatureYaml.MaxSpawnPrefabWeight + 1}"
    };
    foreach (string invalidEntry in invalidWeightedSpawnPrefabEntries)
    {
        Require(
            !CreatureYaml.TryParseSpawnPrefabEntry(invalidEntry, out _, out _, out _),
            $"Invalid weighted spawn prefab entry '{invalidEntry}' was accepted.");
    }

    Require(
        !CreatureYaml.TryParseSpawnPrefabEntries(
            new[]
            {
                $"Skeleton:{CreatureYaml.MaxSpawnPrefabWeight}",
                $"Blob:{CreatureYaml.MaxSpawnPrefabWeight}",
                $"Greydwarf:{CreatureYaml.MaxSpawnPrefabWeight}",
                $"Troll:{CreatureYaml.MaxSpawnPrefabWeight}",
                "Boar:97"
            },
            out _,
            out _),
        "A spawn prefab list exceeding the expanded-entry safety limit was accepted.");

    const string unknownProjectileFieldYaml = """
        - prefab: invalid_unknown_projectile_field
          projectile:
            spawnPrefab: BlobTar
        """;
    Require(
        !CreatureYaml.TryReadDefinitions<ProjectileDefinition>(unknownProjectileFieldYaml, "unknown projectile field contract", out _),
        "An unknown projectile field was accepted.");

    const string copiedCreature = """
        - prefab: Troll
          attackPrefabs: [troll_log_swing_h, troll_log_swing_v]
          humanoid:
            defaultItems: [troll_punch]
        """;
    const string copiedAttack = """
        - prefab: troll_log_swing_h
          usedByCreatures: [Troll, Troll_sleeping]
          damage: { blunt: 40 }
        """;
    Require(CreatureYaml.TryReadDefinitions<CreatureDefinition>(copiedCreature, "copied creature reference", out var creatureRefs) &&
            creatureRefs.Single().Humanoid?.DefaultItems is ["troll_punch"],
        "Copying attackPrefabs must leave the explicit loadout intact.");
    Require(CreatureYaml.TryReadDefinitions<AttackDefinition>(copiedAttack, "copied attack reference", out var attackRefs) &&
            attackRefs.Single().Damage?.Blunt == 40,
        "Copying usedByCreatures must preserve the attack override.");
    Require(!CreatureYaml.TryReadDefinitions<CreatureDefinition>(copiedCreature.Replace("attackPrefabs", "attackPrefab"), "misspelled creature metadata", out _) &&
            !CreatureYaml.TryReadDefinitions<AttackDefinition>(copiedAttack.Replace("usedByCreatures", "usedByCreature"), "misspelled attack metadata", out _),
        "Adding reference metadata must not relax unknown-key checks.");

    const string ignoredUsedByAttacksYaml = """
        - prefab: ignored_reference_metadata
          usedByAttacks: ['', '   ']
          projectile: {}
        """;
    Require(
        CreatureYaml.TryReadDefinitions<ProjectileDefinition>(ignoredUsedByAttacksYaml, "ignored usedByAttacks contract", out _),
        "Reference-only usedByAttacks metadata affected projectile override validity.");

    const string referenceOnlyProjectileTypeYaml = """
        - prefab: invalid_reference_type
          type: [Projectile]
        """;
    Require(
        !CreatureYaml.TryReadDefinitions<ProjectileDefinition>(referenceOnlyProjectileTypeYaml, "reference-only projectile type contract", out _),
        "Reference-only projectile type metadata was accepted by the override schema.");

    const string localizationYaml = """
        cm_rootwitch_name: Root Witch
        $cm_rootwitch_title: "Witch of Roots"
        """;
    Require(
        CreatureYaml.TryReadLocalizationMap(localizationYaml, "localization contract", out Dictionary<string, string> localizationMap),
        "A valid flat localization mapping was rejected.");
    Require(
        localizationMap.Count == 2 &&
        localizationMap["cm_rootwitch_name"] == "Root Witch" &&
        localizationMap["cm_rootwitch_title"] == "Witch of Roots",
        "Localization tokens or their optional leading '$' were not normalized correctly.");

    Require(
        CreatureYaml.TryReadLocalizationMap("# comment-only localization\n", "empty localization contract", out Dictionary<string, string> emptyLocalizationMap) &&
        emptyLocalizationMap.Count == 0,
        "A comment-only localization file was not accepted as an empty mapping.");

    string[] invalidLocalizationMaps =
    {
        "'$': invalid",
        "cm_null:",
        "cm_empty: ''",
        "cm_nested:\n  text: invalid",
        "cm_list: [invalid]",
        "$cm_duplicate: first\ncm_duplicate: second",
        "cm_bad-token: invalid",
        "cm_first: first\n---\ncm_second: second"
    };
    foreach (string invalidLocalizationMap in invalidLocalizationMaps)
    {
        Require(
            !CreatureYaml.TryReadLocalizationMap(invalidLocalizationMap, "invalid localization contract", out _),
            $"Invalid localization YAML was accepted: {invalidLocalizationMap.Replace("\n", " | ")}.");
    }

    ServerLocalizationPayload localizationPayload = new()
    {
        Version = CreatureYaml.ServerLocalizationPayloadVersion,
        Languages = new Dictionary<string, Dictionary<string, string>>
        {
            ["English"] = new()
            {
                ["cm_rootwitch_name"] = "Root Witch",
                ["cm_english_only"] = "English fallback"
            },
            ["Korean"] = new()
            {
                ["cm_rootwitch_name"] = "뿌리 마녀"
            }
        }
    };
    Require(
        CreatureYaml.TryNormalizeLocalizationPayload(localizationPayload, "localization payload contract", out ServerLocalizationPayload normalizedLocalizationPayload),
        "A valid localization payload was rejected.");
    Dictionary<string, string> koreanLocalization =
        CreatureYaml.BuildLocalizationForLanguage(normalizedLocalizationPayload, "Korean");
    Require(
        koreanLocalization["cm_rootwitch_name"] == "뿌리 마녀" &&
        koreanLocalization["cm_english_only"] == "English fallback",
        "Selected-language localization did not override English while retaining its fallback entries.");

    string serializedLocalizationPayload = serializer.Serialize(normalizedLocalizationPayload);
    ServerLocalizationPayload? deserializedLocalizationPayload =
        deserializer.Deserialize<ServerLocalizationPayload>(serializedLocalizationPayload);
    Require(
        CreatureYaml.TryNormalizeLocalizationPayload(deserializedLocalizationPayload, "localization payload round-trip", out ServerLocalizationPayload roundTrippedLocalizationPayload) &&
        CreatureYaml.BuildLocalizationForLanguage(roundTrippedLocalizationPayload, "Korean")["cm_rootwitch_name"] == "뿌리 마녀",
        "Localization payload did not survive synchronized YAML serialization.");

    ServerLocalizationPayload invalidLocalizationVersion = new()
    {
        Version = CreatureYaml.ServerLocalizationPayloadVersion + 1,
        Languages = new Dictionary<string, Dictionary<string, string>>()
    };
    Require(
        !CreatureYaml.TryNormalizeLocalizationPayload(invalidLocalizationVersion, "invalid localization version", out _),
        "An unsupported localization payload version was accepted.");

    ServerLocalizationPayload duplicateLocalizationLanguages = new()
    {
        Version = CreatureYaml.ServerLocalizationPayloadVersion,
        Languages = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal)
        {
            ["English"] = new(),
            ["english"] = new()
        }
    };
    Require(
        !CreatureYaml.TryNormalizeLocalizationPayload(duplicateLocalizationLanguages, "duplicate localization languages", out _),
        "Case-insensitive duplicate localization language names were accepted.");

    string defaultsDirectory = Path.Combine(AppContext.BaseDirectory, "defaults");
    string creatureSamplePath = Path.Combine(defaultsDirectory, "creatures.sample.yml");
    string attackSamplePath = Path.Combine(defaultsDirectory, "attacks.sample.yml");
    foreach (string samplePath in new[] { creatureSamplePath, attackSamplePath })
    {
        Require(File.Exists(samplePath), $"Default sample file was not copied to the contract-check output: {samplePath}");
    }

    string creatureSampleYaml = File.ReadAllText(creatureSamplePath);
    Require(
        CreatureYaml.TryReadDefinitions<CreatureDefinition>(creatureSampleYaml, "default creature sample contract", out List<CreatureDefinition> creatureSamples),
        "The generated creature sample YAML was rejected by the creature schema.");
    string[] expectedCreatureSamplePrefabs = { "vitrfell", "bonebeard", "vincent", "rootwitch" };
    Require(
        creatureSamples.Count == expectedCreatureSamplePrefabs.Length &&
        new HashSet<string>(creatureSamples.Select(definition => definition.Prefab ?? ""), StringComparer.Ordinal)
            .SetEquals(expectedCreatureSamplePrefabs),
        "The generated creature sample must contain exactly vitrfell, bonebeard, vincent, and rootwitch once each.");

    string attackSampleYaml = File.ReadAllText(attackSamplePath);
    Require(
        CreatureYaml.TryReadDefinitions<AttackDefinition>(attackSampleYaml, "default attack sample contract", out List<AttackDefinition> attackSamples),
        "The generated attack sample YAML was rejected by the attack schema.");
    string[] expectedAttackSamplePrefabs =
    {
        "boar_base_attack_boss",
        "troll_throw_bonebeard",
        "Fader_Spin_bonebeard",
        "attack_sword_dualcombo_bonebeard",
        "attack_sword_left180_bonebeard",
        "attack_sword_leftlong_bonebeard",
        "attack_sword_right180_bonebeard",
        "attack_sword_slash_bonebeard",
        "attack_bow_vincent1",
        "attack_bow_vincent2",
        "attack_bow_vincent3",
        "attack_bow_vincent4",
        "attack_bow_vincent5",
        "attack_bow_stab_vincent",
        "attack_kick_bow_vincent",
        "Eikthyr_stomp_rootwitch",
        "attack_cast_enemy_rootwitch",
        "GoblinShaman_attack_fireball_rootwitch",
        "gd_king_shoot_rootwitch",
        "attack_cast_protect_rootwitch"
    };
    Require(
        attackSamples.Count == expectedAttackSamplePrefabs.Length &&
        new HashSet<string>(attackSamples.Select(definition => definition.Prefab ?? ""), StringComparer.Ordinal)
            .SetEquals(expectedAttackSamplePrefabs),
        "The generated attack sample does not contain the exact expected set of 20 attack prefabs.");

    string[] expectedSampleLocalizationTokens = { "rootwitch", "vincent", "bonebeard", "vitrfell" };
    const string englishSampleYaml = """
        $rootwitch: Root Witch
        $vincent: Vincent
        $bonebeard: Bonebeard
        $vitrfell: Vitrfell
        """;
    Require(
        englishSampleYaml.Split('\n').Count(line => line.TrimStart().StartsWith("$", StringComparison.Ordinal)) == 4,
        "The default English localization sample must spell all four mappings with one leading '$'.");
    Require(
        CreatureYaml.TryReadLocalizationMap(englishSampleYaml, "default English localization contract", out Dictionary<string, string> englishSampleTokens),
        "The default English localization YAML was rejected.");
    Require(
        englishSampleTokens.Count == expectedSampleLocalizationTokens.Length &&
        new HashSet<string>(englishSampleTokens.Keys, StringComparer.Ordinal).SetEquals(expectedSampleLocalizationTokens) &&
        englishSampleTokens["rootwitch"] == "Root Witch" &&
        englishSampleTokens["vincent"] == "Vincent" &&
        englishSampleTokens["bonebeard"] == "Bonebeard" &&
        englishSampleTokens["vitrfell"] == "Vitrfell",
        "The default English localization sample did not normalize the exact four '$' tokens and values.");

    const string koreanSampleYaml =
        "$rootwitch: \uBFCC\uB9AC \uB9C8\uB140\n" +
        "$vincent: \uBE48\uC13C\uD2B8\n" +
        "$bonebeard: \uBCF8\uBE44\uC5B4\uB4DC\n" +
        "$vitrfell: \uBE44\uD2B8\uB974\uD3A0\n";
    Require(
        koreanSampleYaml.Split('\n').Count(line => line.TrimStart().StartsWith("$", StringComparison.Ordinal)) == 4,
        "The default Korean localization sample must spell all four mappings with one leading '$'.");
    Require(
        CreatureYaml.TryReadLocalizationMap(koreanSampleYaml, "default Korean localization contract", out Dictionary<string, string> koreanSampleTokens),
        "The default Korean localization YAML was rejected.");
    Require(
        koreanSampleTokens.Count == expectedSampleLocalizationTokens.Length &&
        new HashSet<string>(koreanSampleTokens.Keys, StringComparer.Ordinal).SetEquals(expectedSampleLocalizationTokens) &&
        koreanSampleTokens["rootwitch"] == "\uBFCC\uB9AC \uB9C8\uB140" &&
        koreanSampleTokens["vincent"] == "\uBE48\uC13C\uD2B8" &&
        koreanSampleTokens["bonebeard"] == "\uBCF8\uBE44\uC5B4\uB4DC" &&
        koreanSampleTokens["vitrfell"] == "\uBE44\uD2B8\uB974\uD3A0",
        "The default Korean localization sample did not normalize the exact four '$' tokens and values.");

    Console.WriteLine("YAML sync DTO and strict parser contract checks passed.");
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"YAML sync DTO contract check failed: {exception.Message}");
    return 1;
}

void RoundTrip<T>(T value, Action<T> verify)
{
    string yaml = serializer.Serialize(new List<T> { value });
    Require(!yaml.Contains("isEnabled:", StringComparison.OrdinalIgnoreCase), $"{typeof(T).Name} leaked computed isEnabled into synced YAML.");

    List<T>? values = deserializer.Deserialize<List<T>>(yaml);
    Require(values is { Count: 1 }, $"{typeof(T).Name} did not round-trip as one definition.");
    verify(values[0]);
}

static bool ReadModifierRules(string yaml, string source, out List<LevelDefinition> rules) =>
    CreatureYaml.TryReadRuleFile(yaml, source, out rules, null, modifierFile: true);

void CheckFixedBlinkEffect()
{
    foreach (bool enforcer in new[] { false, true })
    {
        foreach (string tuple in new[] { "10", "10, 6", "10, 6, 16", "10, 6, 16, fx_Adrenaline1", "10, 6, 16, blob_aoe", "10, 6, 16, none", "10, 6, 16, " })
        {
            YamlStream stream = new();
            stream.Load(new StringReader("blink: " + tuple));
            Require(CreatureYaml.TryReadModifierBlock(stream.Documents[0].RootNode, "fixed Blink fixture", "modifiers", enforcer,
                    out var result, out _) && result != null, "Valid old/new Blink tuple rejected: " + tuple);
            var blink = result!["blink"];
            Require(blink.Chance == 10f && blink.Cooldown == (tuple == "10" ? null : 6f) &&
                    blink.MaxRange == (tuple.StartsWith("10, 6, 16") ? 16f : null) && blink.StartEffect == null,
                "Blink must preserve numerical settings without forwarding the old effect name.");
        }
        foreach (string tuple in new[] { "10, nope, 16, fx", "10, 6, NaN, fx", "10, , 16, fx", "10, 6, 16, fx, extra" })
        {
            YamlStream stream = new();
            stream.Load(new StringReader("blink: " + tuple));
            Require(!CreatureYaml.TryReadModifierBlock(stream.Documents[0].RootNode, "invalid Blink fixture", "modifiers", enforcer,
                out _, out _), "Blink accepted malformed active settings: " + tuple);
        }
    }
    // Older synchronized DTOs may still carry this property; accepting the bundle must
    // not make the old value participate in inheritance or runtime effect selection.
    RoundTrip(new ModifierDefinition { Chance = 10f, Cooldown = 6f, MaxRange = 16f, StartEffect = "blob_aoe" }, restored =>
    {
        Require(restored.StartEffect == "blob_aoe", "Legacy DTO field was not accepted.");
        var inherited = restored.Clone();
        Require(inherited.StartEffect == null && inherited.Cooldown == 6f && inherited.MaxRange == 16f,
            "Legacy effect was propagated or numeric settings were lost during inheritance.");
    });
}

void CheckToxicAuraAlias()
{
    Dictionary<string, ModifierDefinition> Read(string text, bool enforcer, bool expected = true)
    {
        YamlStream stream = new();
        stream.Load(new StringReader(text));
        bool valid = CreatureYaml.TryReadModifierBlock(stream.Documents[0].RootNode,
            "Toxic Aura alias contract", "modifiers", enforcer, out var result, out _);
        Require(valid == expected, $"Unexpected modifier result (enforcer={enforcer}): {text}");
        return result ?? new Dictionary<string, ModifierDefinition>();
    }

    int NoticeCount() => CreatureManagerPlugin.Log.Warnings.Count(message => message.Contains("toxicDeath is now read as Toxic Aura"));
    Require(NoticeCount() == 0, "Alias notice appeared before an alias was used.");
    Read("toxicDeath: invalid, 0.3", false, false);
    Require(NoticeCount() == 0, "Invalid alias consumed the compatibility notice.");

    foreach (bool enforcer in new[] { false, true })
    {
        foreach (string tuple in new[] { "10", "10, 0.3", "10, 0.3, 4", "10, 0.3, 4, blob_aoe", "10, 0.3, ignored, custom_fx", "10, 0.3, , " })
        {
            var result = Read("toxicDeath: " + tuple, enforcer);
            Require(result.Count == 1 && !result.ContainsKey("toxicDeath"), "Alias leaked into downstream modifier selection.");
            var aura = result["toxicAura"];
            Require(aura.Chance == 10f && aura.Power == (tuple == "10" ? null : 0.3f) && aura.Radius == null,
                "Alias did not preserve chance/power and discard obsolete fields.");
        }
        foreach (string alias in new[] { "toxicDeath: 80, 0.8, 12, custom_fx", "TOXICDEATH: this is obsolete" })
        foreach (bool legacyFirst in new[] { true, false })
        {
            string canonical = "ToXiCAuRa: 0";
            string both = legacyFirst ? alias + "\n" + canonical : canonical + "\n" + alias;
            var result = Read(both, enforcer);
            Require(result.Count == 1 && result["toxicAura"].Chance == 0f && result["toxicAura"].Power == null,
                "Explicit new key lost priority or inherited power from its obsolete sibling.");
        }
        foreach (string invalid in new[] { "toxicDeath: 10, nope", "toxicDeath: 10, NaN", "toxicDeath: ', 0.3'", "toxicDeath: 10, , 4", "toxicDeath: 10, 0.3, 4, fx, extra", "toxicAura: 10, 0.3, 4", "toxicAura: 10, bad\ntoxicDeath: 10, 0.3" })
            Read(invalid, enforcer, false);
        Require(Read("toxicDeath: 0, 0", enforcer)["toxicAura"].Chance == 0f &&
                Read("toxicDeath: 10, 0.05", enforcer)["toxicAura"].Power == 0.05f,
            "Explicit disabled/custom settings were overwritten by the default.");
        Require(Read("{}", enforcer).Count == 0 && Read("[]", enforcer).Count == 0,
            "Alias handling inserted an unsolicited default effect.");
    }
    Require(NoticeCount() == 1, "Alias warning was repeated across blocks/files/contexts.");

    const string nested = "Global:\n  modifiers:\n    toxicAura: 10, 0.3\nTroll:\n  modifiers:\n    toxicDeath: 0\n";
    Require(ReadModifierRules(nested, "alias specificity", out var levels), "Valid mixed old/new level rules rejected.");
    var inherited = levels[0].Modifiers!["toxicAura"].Clone();
    inherited.OverlayFrom(levels[1].Modifiers!["toxicAura"]);
    Require(inherited.Chance == 0f && inherited.Power == 0.3f,
        "New key at a broader scope incorrectly beat the old key at a more specific scope.");
    RoundTrip(levels[1], restored => Require(restored.Modifiers!["toxicAura"].Chance == 0f && !restored.Modifiers.ContainsKey("toxicDeath"),
        "Synchronized DTO did not carry the canonical alias result."));
}

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
