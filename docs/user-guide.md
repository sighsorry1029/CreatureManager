# CreatureManager User Guide

Detailed configuration and usage notes. For the feature overview, images, and GIFs, see the [README](../README.md).

For the two-file layout used before `modifier.yml`, see the [1.3.13 guide](https://github.com/sighsorry1029/CreatureManager/blob/4cd9b55/docs/user-guide.md).

## Contents

- [Installation and settings](#installation-and-settings)
- [Configuration files and samples](#configuration-files)
- [Generated references](#generated-references)
- [Reload behavior](#reload-behavior)
- [Creatures, attacks, and AI](#creatures-attacks-and-ai)
- [Levels and progression](#levels-and-progression)
- [Combat modifiers](#combat-modifiers)
  - [How modifier rolls work](#how-modifier-rolls-work)
  - [Modifier rules and upgrades](#modifier-rules-and-upgrades)
  - [Tuple syntax](#tuple-syntax)
- [Star loot scaling](#star-loot-scaling)
- [Karma and Enforcers](#karma-and-enforcers)
- [Textures and ragdolls](#textures-and-ragdolls)
- [Common workflows](#common-workflows)
- [Console commands](#console-commands)
- [Compatibility](#compatibility)

## Installation and Settings

Requires BepInExPack Valheim 5.4.2360. Install the same CreatureManager build on the server and every client. Copy the entire package's `BepInEx` folder, not just the DLL, so bundled sample textures are available too.

After the first launch, use `BepInEx/config/sighsorry.CreatureManager.cfg` for feature switches and `BepInEx/config/CreatureManager/` for YAML, localization, and textures. In multiplayer, the server supplies synchronized settings. `Lock Configuration` defaults to On; server administrators control locked settings.

The [README settings table](../README.md#settings) lists the main switches. The sections below explain their interactions. Generated config descriptions and YAML headers are the field reference.

## Configuration Files

| File | Purpose |
|---|---|
| `creatures.yml` | Clone and edit creatures, humanoid loadouts, appearance, scale, textures, and AI assignment. |
| `attacks.yml` | Clone and edit monster attack item prefabs. |
| `creatures.sample.yml` | Inactive creature examples generated on the first launch. Copy selected entries into an active creature file, or rename it to `creatures_sample.yml` to activate it. |
| `attacks.sample.yml` | Inactive attack examples generated on the first launch. Copy selected entries into an active attack file, or rename it to `attacks_sample.yml` to activate it. |
| `projectile.yml` | Clone projectile prefabs and override fixed or weighted-random on-hit spawns and spawn-ability prefab references. |
| `ai.yml` | Override same-name creature AI directly or define uniquely named reusable AI presets. |
| `factions.yml` | Define and edit factions. This domain is intentionally single-file. |
| [`levels.yml`](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/defaults/levels.yml) | Configure level weights, stat scaling, distance scaling, and visuals. |
| [`modifier.yml`](defaults/modifier.yml) | Configure modifier chances, powers, distance scaling, and Enforcer leader rules. |
| [`karma.yml`](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/defaults/karma.yml) | Configure regional Karma and Enforcer encounters. |
| `localization/<Language>.yml` | Define server-authoritative localized text using Valheim language names such as `English.yml` and `Korean.yml`. |
| `textures/` | Store top-level PNG files used by creature texture overrides. The server synchronizes only files referenced by active creature definitions; clients sharing the same Valheim save root reuse verified SHA-256 content in `CreatureManager/cache/v1/textures` under that root. If shared storage is unavailable, the client falls back to its profile cache for the session. On successful texture synchronization, cleanup protects active and pending textures, defers while another session uses the cache, and removes unused images older than 90 days or the oldest unused images above 256 MiB or 2,048 files. Generated temporary files expire after one day. Release packages install the bundled `cm_*.png` samples here as ordinary files; the DLL does not generate them. |

Browse all eight [default YAML files](https://github.com/sighsorry1029/CreatureManager/tree/main/docs/defaults), generated from the same code used on first launch. These links track current source; check the version notice before copying. Existing user files are not automatically updated: merge only the entries you need rather than replacing your configuration wholesale.

### Samples and File Names

The creature, attack, projectile, AI, and level domains load both `.yml` and `.yaml` base or split files, such as `creatures.yml`, `creatures.yaml`, and `creatures_*.yaml`. The generated `creatures.sample.yml` and `attacks.sample.yml` names do not match those active patterns, so the examples remain inactive. Copy selected entries into the active files, or install MonsterLabZ and rename them to `creatures_sample.yml` and `attacks_sample.yml` to activate the complete sample set. Bonebeard, Vincent, and Root Witch require MonsterLabZ. Vitrfell uses the packaged `cm_boar2.png` texture. Use the exact filenames `factions.yml`, `karma.yml` and `modifier.yml` for those domains.

## Generated References

| File | Contents |
|---|---|
| `creatures.reference.yml` | Compact creature stats and possible attack item names in `attackPrefabs`. |
| `creatures.full.yml` | On-demand export of current creature settings, including equipment, random sets and animation names. |
| `attacks.reference.yml` | Attack details and `usedByCreatures` for attacks shared by two or more distinct creature prefabs. |
| `ai.reference.yml` | Loaded creature AI values and reusable source prefab names. |
| `creatureLoadout.reference.txt` | Likely creature and NPC equipment prefabs. |
| `projectile.reference.yml` | Projectile, AOE, and spawn-ability candidates, their supported override fields, and reference-only `usedByAttacks` metadata. |
| `textures.reference.txt` | Loaded `Texture2D` names grouped by source. |
| `levelVisual.reference.yml` | Vanilla `LevelEffects` profiles generated on demand. |

When Valheim's prefab databases are ready, the host or dedicated server captures the six automatic references **before applying CreatureManager YAML**. They include prefabs from other loaded mods. Editing `creatures.yml` or `attacks.yml` and reloading the files leaves this snapshot intact.

The corresponding `cm:reference` commands restore individual files from that snapshot. If no snapshot is available, the command leaves the file untouched. This can happen on a remote client. Run the command on the host or load a local world with the same mods. The separate `cm:full creature` command exports the current prefab settings, which can include your changes. The level visual reference is also generated on demand.

### Find a creature's attacks

1. Find the creature in `creatures.reference.yml`. Its `attackPrefabs` list combines possible attacks from `defaultItems`, `randomWeapon`, `randomItems` and `randomSets`. A particular spawn may use only some of them.
2. Search for the attack name in `attacks.reference.yml`. For example, `troll_log_swing_h` is the horizontal log swing and `troll_log_swing_v` is the vertical swing.
3. Check `usedByCreatures` before editing a shared attack. For example, `[Troll, Troll_sleeping]` means a change to the original attack affects both prefabs. Multiple slots on the same creature count once. Single-user attacks omit this field.
4. Copy the fields you want to change into `attacks.yml`. To change just one creature's version of a shared attack, clone the attack with `clonedFrom` and assign the clone in that creature's `humanoid` loadout in `creatures.yml`.

Both lookup lists are informational. Copying them into the matching active YAML is safe. Editing either list has no gameplay effect.

## Reload Behavior

Saving an active YAML file updates synchronized templates and global rules without a restart. Already loaded creatures keep their creature fields, AI, equipped attack data, and completed level and modifier state; existing Enforcers keep their identity, level, loot, and modifiers. Creature GameObjects instantiated after the reload use the current templates; this includes persistent creatures loaded again after a zone unload. Projectiles and ragdolls are separate runtime objects, so ones created after the reload also use current templates even when their source creature already existed. Faction relationships, Karma economy and encounter checks, server localization, and shared texture visuals are live global or visual exceptions. Changing `clonedFrom` for an already registered clone requires a restart.

Keep a backup before broad edits. Save one logical change at a time and check the BepInEx log for parse/apply errors. A reference file is generated output, not an active override.

## Creatures, Attacks, and AI

Creature definitions can modify an existing prefab or clone one with `clonedFrom`. An AI definition named after a loaded `MonsterAI` or `AnimalAI` creature applies directly to that prefab; a unique AI name remains a reusable preset and can use `copyFrom` for its baseline. A creature-level `ai:` assignment is only needed to select a reusable preset or borrow another creature prefab's AI, and takes priority over same-name direct application. Clones can also use cloned attacks, custom factions, humanoid equipment, and local texture overrides.

The supported surface is intentionally narrower than a full prefab database dump. It concentrates on fields useful for monsters and customizable NPCs while leaving drop-table editing, spawn tables, player prefabs, and large effect graphs to other domains or mods.

### Fleeing when a creature cannot attack

In [ai.yml](defaults/ai.yml), keep all seven values of `monsterAI.hurtFlee`. Start with the creature's entry in `ai.reference.yml` to preserve the other flee settings. Test changes on a newly spawned creature after reloading.

```yaml
- ai: Greydwarf
  monsterAI:
    hurtFlee: [true, 10, 5, false, 0.25, 20, true]
```

The first value enables this rule. With a target, this Greydwarf tries to flee if it has gone **more than 10 seconds without starting an attack** and took damage **less than 5 seconds ago**. The third value defines how recent the damage must be. It does not control how long the creature runs. Values 4–7 still control fleeing before alert, the low-health fraction, its separate recent-damage window in seconds, and fleeing in lava.

Without an explicit or inherited `hurtFlee` setting, Valheim 1.0.32 uses 30 and 20 seconds for this check even if the prefab lists different values. The old template's `0, 0` pair or either timer below zero keeps both vanilla thresholds. A positive second value with a zero third value prevents this rule from triggering.

### Combat Target Switching

The synchronized `6 - AI` settings add optional combat target switching, independently of levels and modifiers:

| Setting | Default |
| --- | --- |
| `Player Target Switching` | `Off` |
| `Additional Target Switching Prefabs` | Empty |
| `Player Target Switch Interval (s)` | `10` |
| `Player Target Switch Chance (%)` | `25` |
| `Distant Target Switch Chance Multiplier` | `2` (range `1`–`4`) |

`Off` uses normal targeting. `On` allows all eligible creatures to switch targets. `BossesEnforcersAndPrefabs` enables switching for bosses, CM Enforcers, and the exact prefab names in `Additional Target Switching Prefabs`. Leave the list empty for bosses and Enforcers only, or enter comma-separated names such as `Troll, Gjall`. Names are case-sensitive. An Enforcer minion qualifies if it is itself a boss or its prefab is listed.

An alerted, untamed creature can switch to another hostile player it can sense and reach. A single player qualifies if the creature is currently attacking an animal. The first attempt waits for the configured interval and runs on the next normal target search.

**The creature prioritizes the selected player until it starts its first attack against them or 15 seconds pass.** A missed, blocked or dodged attack counts. A failed start, an attack on a different target or a friendly action leaves the hold in place. Death, loss of sensing, a blocked path or normal pursuit abandonment can end it early. Normal targeting then resumes without interrupting attacks. The creature may keep attacking the same player.

**The switch interval starts when the hold ends.** With the default 10-second interval, an attack started 7 seconds after switching allows another attempt at or after 17 seconds. If the hold times out, the earliest retry is 25 seconds after switching. Failed rolls, missing candidates and unreachable selections also start the interval. Changing the mode, chance, multiplier or interval clears pending attempts and holds. Editing the prefab list does the same in restricted mode.

The default 25% chance selects uniformly among eligible alternatives. The default multiplier of `2` adds another 25% chance to select only players more than 8 m from the creature and strictly farther away than its current target, measured in 3D. If nobody qualifies for the bonus, the creature keeps its normal AI choice for that roll. The total chance is capped at 100%. Set the multiplier to `1` to disable the bonus.

Existing configs keep their saved multiplier. The former `Player Target Hold Duration (s)` setting is removed on startup.

Tamed creatures and FrozenKing phase 2 are excluded. This feature does not identify ranged attackers or override ability-specific targeting (such as independently targeted meteors). Decisions run only on the creature's network owner, including in dedicated-server games.

## Levels and Progression

Level rules can target broad defaults or narrow content: global rules, bosses, biomes, named groups, and individual prefabs. Built-in biome presets provide a starting point, while explicit YAML rules replace only the values you choose.

### Level Modes

The synchronized `[2 - Levels]` option `Enable Level System` accepts:

| Value | Automatic level assignment | Stat, distance, scale, and modifier rules |
| --- | --- | --- |
| `Off` | Keep the level assigned by the game or another mod | Disabled |
| `ExceptLevel` | Keep the level assigned by the game or another mod | Enabled, using that actual level |
| `Full` (default) | CreatureManager level weights, biome presets, and Karma/Enforcer level bonuses | Enabled |

### Biome Presets

`Biome Level Preset` is used only in `Full` mode:

| Preset | Level weights supplied by the preset |
| --- | --- |
| `Easy` (default), `Normal`, `Hard`, `VeryHard` | Built-in biome distributions; explicit YAML biome/group/prefab weights take priority. |
| `None` | No built-in distribution. Matching YAML `level` weights and Karma/Enforcer level bonuses still apply. |

Newly generated `levels.yml` files end with commented biome distributions for all four built-in presets, generated from the same weights used at runtime, plus an explanation of `None`. Copy or uncomment only the biome blocks you want to override, merging with existing blocks to avoid duplicate keys. Existing YAML files are preserved.

### YAML Weights and Fallbacks

`Full + None` lets YAML choose which creatures receive CM level rolls. New defaults leave `Global.level` commented out (**since 1.3.4; 1.3.3 generated an active `[80, 20]` rule**). If enabled, including in an existing file, `Global.level: [80, 20]` supplies a base roll of 80% zero-star / 20% one-star wherever no more specific YAML level rule or built-in biome preset applies. Global is the last fallback, not an override of prefab/group/biome rules. To keep game/other-mod levels except selected targets, use `Full + None`, leave broad level weights disabled, and add weights to the desired prefab/group/biome. Leave other fields in place to retain their independent stat and modifier rules. A creature with no matching weights keeps its assigned level **only if no Karma/Enforcer level bonus applies**. Weights specify the base roll, not a final star cap; even `level: [100]` can receive bonus levels. Disable Karma level bonuses separately when a strict normal-spawn distribution is wanted.

### Boss Level Fallback

In `Full`, `Bosses Follow Biome Level Preset = On` (default) lets regular bosses fall back to top-level biome YAML `level` weights, then the built-in preset. For example, `Swamp: { level: [100] }` also supplies a zero-star base roll for bosses spawned in Swamp, unless a Boss/group/prefab level rule takes priority. Explicit biome weights still work with preset `None`. Turn the option Off to exclude both biome fallbacks from bosses; explicit Boss/group/prefab rules, including `Boss: { Swamp: { level: [100] } }`, remain valid. Only level weights are shared: boss health, damage, speed, size, and modifiers do not inherit common biome YAML, and regular bosses never inherit Global.

**Upgrade note for 1.3.13:** this option previously allowed only built-in preset weights for regular bosses; shared biome YAML was ignored. With the default option On, existing biome YAML can now change newly spawned bosses' base levels too. Existing YAML files and completed creatures are not rewritten or rerolled. The default remains `Full + Easy`; Karma bonuses remain separate.

### Keeping Game-Assigned Levels

Existing `Off` config values remain valid. The former `On` selection (including numeric `1`) is read as `Full`, and `Vanilla` (including numeric `2`) is read as `ExceptLevel`; both are saved under their new names. With `ExceptLevel`, `Biome Level Preset`, `Bosses Follow Biome Level Preset`, and YAML `level` weights do not assign levels. Biome/group/prefab health, damage, per-level and distance multipliers, visual scale, and modifiers still follow the normal rule and spawn-source restrictions; the three modifier switches remain independent. Karma tracking and Enforcer encounters follow `Karma System Mode`, but their level bonuses are skipped. Loot settings remain independent. Explicit command levels (including `cm:spawn`) still work. Switching modes does not reroll or reset completed level/stat/modifier state on existing creatures; test automatic level assignment with new spawns.

`ExceptLevel` only excludes CreatureManager's automatic level assignment. In a new default `levels.yml`, change `Global.damagePerLevel` from **0.25** to **0.5** to match vanilla per-star damage growth for regular creatures. Default health growth already matches vanilla, and omitted Global `scalePerLevel` preserves the prefab's original level sizes in this mode. Other matching rules and modifiers still apply; Karma, Enforcer encounters, and loot remain independently configured. Boss rules are separate and still apply if another mod or an explicit command gives a boss extra levels.

### Size Scaling

In both `Full` and `ExceptLevel`, if no matching rule supplies `scalePerLevel`, creatures use their prefab's original level sizes, including in dungeons and on saddle-able creatures (**extended to Full in 1.3.5**). This applies with any biome preset. Omission means no value is inherited from any applicable Global/Boss, biome, group, or prefab rule. Level one and levels without a prefab size entry leave the current size alone; no growth is extrapolated beyond the prefab's table. An explicit `0` keeps the original size without star growth; a positive value uses CM's existing size formula and dungeon/saddle restrictions. Color-state cycling remains enabled. Prefabs without level-size setups receive no automatic CM size adjustment when the rule is omitted.

New default YAML files leave Global `scalePerLevel: 0.1` as a commented example and keep Boss `scalePerLevel: 0.1` active. Uncomment the Global example to enable CM star growth, or set it to `0` to disable star growth where no more specific rule overrides it. Published 1.3.4 treated an omitted scale rule as no star-size increase in `Full`; the new native-size fallback changes that behavior without rewriting YAML. Existing explicit values remain overrides. This does not migrate stored modifier sizes or guarantee that removing a rule immediately restores every loaded creature's previous size; original level-size behavior is applied when its visuals are processed again.

### Damage Scaling

Levels can control weighted star distribution, health, damage, movement speed, visual scale, distance scaling, and modifier selection. `damagePerLevel` replaces vanilla's 50% monster damage growth per level: for example, `damage: 1` and `damagePerLevel: 0.2` make a level 6 creature deal 2x level-1 damage to character targets before distance, multiplayer, and modifier scaling. Vanilla level visual states rotate when a creature exceeds the visual states supplied by its prefab.

### Movement Speed

`speed` and `speedPerLevel` multiply walking, running, flying, swimming, acceleration, and turning by `speed * (1 + (level - 1) * speedPerLevel)`. For example, `speed: 1.2` and `speedPerLevel: 0.1` give 1.2x / 1.32x / 1.44x at zero / one / two stars. Each field inherits independently through the usual level-rule priority; with no matching value, defaults are 1 and 0. `speed` must be finite and greater than zero (values below 1 slow movement); `speedPerLevel` must be finite and nonnegative, and explicit 0 overrides inherited star growth. The generated YAML leaves both as commented examples. These rules work in `Full` and `ExceptLevel`, including with modifiers disabled, and stop applying in `Off`. They multiply with Swift and other movement adjustments; they do not change attack animation speed, attack intervals, or `distanceScaling`. Unlike the absolute `creatures.yml` character speed tuple, these are additional multipliers.

The owner stores the resolved speed multiplier alongside each creature's level stats. Completed creatures retain that value on configuration reload and owner changes; older creatures without a speed value remain at 1x. Supported later level changes recalculate it without rerolling modifiers, while growth/restore transitions inherit stored stats. No speed rules are searched every frame, and original speed fields are not overwritten or repeatedly multiplied.

### Spawn Lifecycle and Exceptions

CreatureManager is spawn-aware. Natural hostile spawns receive the complete matching rule, while breeding, eggs, grow-up transitions, tamed restores, Blood Magic summons, and explicit console spawns preserve or restrict values according to their lifecycle instead of blindly rerolling every creature initialization.

In `levels.yml`, add `tamed` or `bloodMagicSummon` directly under `Global`, a group defined in that file, or a prefab. These optional blocks accept `health`, `damage`, `speed`, and their three `PerLevel` fields in `Full` and `ExceptLevel`. The example gives tamed wolves 1.5 times base health and doubles base damage for recognized Blood Magic summons.

```yaml
Wolf:
  tamed:
    health: 1.5
Global:
  bloodMagicSummon:
    damage: 2
```

Merge these fields into any existing target. Each field checks the prefab's role block, then group and Global role blocks, then the ordinary stat rules available to that creature. Wild wolves keep their ordinary stats. A Blood Magic summon uses only the summon role even when the game marks it tamed. CreatureManager recognizes the Blood Magic weapon's summon path independently of the creature's faction. The game or summoning mod supplies its level. Taming an existing creature updates its configured stats and preserves its stars and modifier roll. Both roles work across biomes.

`FrozenKing_p2` is protected because its health drives the seven-Aspect encounter. CreatureManager skips level/stat scaling, the creature `health` override (including regeneration time), and all modifiers for this exact prefab, and leaves incoming encounter damage unchanged. `cm:spawn` accepts it only at level 1 without modifiers; modifier inheritance and snapshot restore reject it. Phase 1, phase 3, and the Aspects retain their normal rules. This prevents interference in new encounters; it does not repair previously altered health or recover a stalled fight. Other mods and direct game commands can still alter the encounter.

## Combat Modifiers

Set the limits for `Global Modifiers`, `Boss Modifiers` and `Enforcer Modifiers` separately under `2 - Levels` in the cfg. Each defaults to `Max4` and accepts `Off` or `Max1` through `Max8`. Configure individual chances and powers in [`modifier.yml`](defaults/modifier.yml). Both `Full` and `ExceptLevel` use these rules.

### How modifier rolls work

**With `Max4`, each creature can get up to one modifier from each of four groups.** Offense, Defense, Affliction and Special each roll once using only their own eligible effects. If Offense misses and the other three groups succeed, the creature gets three modifiers. No group rolls again to fill the gap.

For each roll, add up the first numbers (`chance`) of the eligible effects in that group. At a total of 100 or less, each number is a percentage and any remainder is the chance of getting nothing. Above 100, the group always picks one effect and each number becomes a relative weight.

For example, assume all ten Offense effects are eligible, with no other adjustments and `Max4` selected.

| Offense settings | Group total | Fire | Another Offense effect | No Offense effect |
| --- | ---: | ---: | ---: | ---: |
| Global defaults, 5 each | 50 | 5% | 45% | 50% |
| Boss or Enforcer defaults, 10 each | 100 | 10% | 90% | 0% |
| Custom, 20 each | 200 | 10% | 90% | 0% |

In the last row, Fire gets `20 / 200 = 10%`. Even `fire: 100` shares the roll with other eligible effects. To guarantee Fire with `Max4`, set its chance to 100 and the other Offense chances to 0.

| Limit | What happens after the first roll in each group |
| --- | --- |
| `Max1`–`Max3` | If too many groups succeed, the game randomly keeps as many picks as the limit allows. |
| `Max4` | Keep every successful pick. |
| `Max5`–`Max8` | Keep all first picks. Each successful group gets one more roll for a different effect. If too many extra picks succeed, the game randomly chooses which extras to keep. |

The second roll uses the original weights of the remaining eligible effects. With `Max8` and the Global defaults, suppose Fire wins the first roll and all nine other Offense effects remain eligible. Their weights total 45, so the second Offense roll has a 45% chance to add another effect.

Eligibility depends on the creature and earlier picks. For example, Homing needs a suitable projectile attack and cannot roll alongside Undodgeable. Blinding and Disorienting also exclude each other. Changes to the limit preserve existing, inherited and explicitly assigned modifiers. `Off` disables effects and icons without deleting saved assignments.

### Modifier effects

The [README showcase](../README.md#combat-modifiers) and in-game Compendium describe all 40 effects.

**Homing** uses `homing: 5, 0.5` under `modifiers`. The first number is the Special group roll weight. The second is the probability of strong tracking on the first volley of each attack, from 0 to 1. Omitting it inherits the parent setting or defaults to 0.5. Use 0 for weak tracking on every shot or 1 for a strong first volley on every attack.

A single shot counts as the first volley. Pellets fired together share one roll but scatter independently. Later volleys of the same attack always use weak tracking. Only monsters with a suitable direct projectile attack can roll Homing. Automatic rolls keep Homing and Undodgeable separate so a dodge roll can still work. Explicit assignments are preserved.

| Tracking | Initial angle | Turn limit | When steering stops near the target |
| --- | --- | --- | --- |
| Strong | Up to 75°, reduced at close range | 720°/s | Within 0.05 seconds of travel |
| Weak | 60° even at close range | 648°/s | Within 0.105–0.24 seconds of travel |

Shots fly freely for 0.08 seconds, then turn toward the same player for up to 3 seconds from launch. Outdoors they can veer sideways or upward. In dungeons they launch within 8 degrees of either side of the cone. Moving sideways can evade a weak volley. Time a dodge or block against a strong one.

The stopping distance uses initial speed and is capped at half the starting distance. Wide shots and bursts get more room to miss, especially slow, wide shots. For example, a weak Hatchling shot at 15 m/s from 10 m away stops turning at 3.6 m. A weak GoblinKing beam at 40 m/s from 20 m away stops at 8.4 m. Once steering stops, the shot cannot reacquire the target.

Steering also ends if the shot stops, the player dies or disappears, or the projectile changes owners. Normal collision, gravity and lifetime rules still apply. Homing adds no separate trail or sound.

**Unflinching** can roll on creatures that build up stagger or react to a perfect parry. For vanilla and custom creatures, automatic rolls check the active animation controller for a `stagger` trigger. Eikthyr's `eikthyrnir_animator_new` controller has the trigger but no transition, so it is excluded. Other custom controllers with disconnected triggers can still pass the check. Set `unflinching: 0` for those prefabs. The check leaves existing rolls, inherited effects and explicit console assignments unchanged.

**Fire, Frost and Lightning** convert 50% of the hit's blunt, slash, pierce, fire, frost and lightning damage and 25% of its poison and spirit damage. If several of these modifiers are active, they split the converted amount equally. Each then adds its own bonus using the original damage types listed above, counting poison and spirit at half value. Untyped, chop, pickaxe and non-player-only damage stay unchanged and contribute nothing.

Resistance and immunity apply after conversion. For example, a hit with 100 pierce, 100 poison and 100 fire with a 20% Fire bonus becomes 50 pierce, 75 poison and 225 fire. Poison immunity removes the remaining 75 poison. The 225 fire still goes through the target's fire resistance.

**On-hit Afflictions** roll independently on each eligible damaging hit. The first value controls how often the creature gains the modifier. The last two values are `procChance` (0–1, default `0.5`) and duration in seconds. A successful roll refreshes the duration, even when a different creature applies the same effect. A failed roll leaves the existing timer alone. Toxic Aura applies its periodic poison separately.

**Disruptive** increases stamina and Eitr costs. With `disruptive: 5, 0.5, 1, 0.5, 6`, each damaging hit has a 50% chance to multiply stamina costs by 1.5 and Eitr costs by 2 for 6 seconds. Recovery stays the same.

These entries show the v2 defaults for ordinary creatures. Bosses and Enforcers use weight 10 for these three effects.

```yaml
overwhelming: 5, 0.4
defiant: 5, 0.6
blinding: 5, 4, 0.5, 3
```

**Overwhelming** adds up to 40% outgoing damage by default (maximum bonus 0–10). **Defiant** reduces incoming damage by up to 60% (maximum reduction 0–0.9). Each scales continuously with the fraction of health missing before the hit. At half health these defaults give 20% more outgoing damage and 30% less incoming damage. Their multipliers stack with Enraged and Armored on the damage types those effects cover. Healing weakens the effects and their red embers or blue shards.

**Enraged** boosts the blunt, slash and pierce damage left after elemental conversion by 15% by default. A 100 blunt hit with default Fire and Enraged deals 57.5 blunt and 70 fire before defenses. CreatureManager checks the creature’s attacks and ammunition at spawn. Mods can also [register physical attacks](custom-combat-api.md#custom-physical-attacks) such as unarmed kicks and bites. This registration adds eligibility for Enraged only. Pure elemental and tool damage receive no bonus. Registered custom projectiles with unknown damage can still qualify.

**Armored** reduces incoming blunt, slash, pierce, chop and pickaxe damage by 30% by default. **Adaptive** remembers the strongest of fire, frost, lightning, poison and spirit in the first hit containing any of them, even if physical damage is higher. The first hit lands in full for that element. For the next 5 seconds, Adaptive reduces that element alone by 50% by default. Subsequent hits neither switch the element nor extend the timer.

**Blinding** limits sight to 4 m for 3 seconds by default. After the weight, set the sight radius around the player (1–64 m), proc chance (0–1), and duration (at least 0.1 seconds). Mist thickens over the last quarter of the radius. Distant creature and player nameplates, stars, modifiers, boss and Enforcer bars, and floating damage numbers disappear for the affected player. Personal health, stamina, status icons and audio remain available. Nearby players can see the dark smoke. Automatic rolls never pair it with Disorienting on the same creature. Try `cm:spawn Greydwarf blinding` or use `addstatus CMS_Blinding` for a continuous local preview until `clearstatus`.

To enable **Soulbound** in an existing file, add `soulbound: 5, 24, 3, 10` under the desired `modifiers` block. The values are Defense group chance/weight, 3D radius (above 0 and up to 64 m), maximum links (1–8), and search cooldown (1–3600 seconds). New files use a weight of 5 for ordinary creatures and 10 for bosses and Enforcers. To apply the new boss defaults to an existing file, set `soulbound: 10, 24, 3, 20` under `Boss.modifiers`. Try `cm:spawn Greydwarf soulbound` near other Greydwarfs and alert the group.

When a Soulbound creature first becomes alert, it links to as many visible, non-hostile creatures as its limit allows. Follow the turquoise threads to find them. Other Soulbound creatures, bosses, Enforcers, players, their summons and tamed animals cannot serve as anchors. Enforcer minions and raised creatures can. One remaining thread blocks combat hits and ongoing poison, fire and spirit damage. Kill the linked creatures, separate them or put a wall between them to break the links.

After that first search, the creature can add one link per cooldown while alerted. If all slots are full, the first broken link starts the cooldown. Further losses keep that deadline until the last thread breaks, which starts a fresh cooldown (20 seconds for bosses and 10 seconds for ordinary creatures and Enforcers by default). A search that finds no allies also uses the cooldown. Losing alert breaks all links. Becoming alert again resumes one-at-a-time recovery.

**Voidcaller** uses `chance, cooldownSeconds, castSeconds, radius, dropHeight` under `modifiers`. The first value is the Special group chance/weight. Cooldown ranges from 1 to 3600 seconds, cast time from 0.5 to 30 seconds and horizontal radius from 1 to 8 m. Outdoor drop height must be greater than 0 and at most 32 m.

| Target | Default rule |
| --- | --- |
| Global | `voidcaller: 5, 25, 1, 3, 8` |
| Enforcer | `voidcaller: 10, 20, 1, 3, 8` |
| Boss | `voidcaller: 10, 15, 1, 3, 8` |

If you used an earlier four-value test rule, insert the radius before the drop height. The fourth value always sets the radius, and an omitted fifth value inherits the height. Try `cm:spawn Greydwarf voidcaller` to test it.

An alerted Voidcaller finishes its current attack, then considers only visible hostile players who personally damaged it in the last 60 seconds. It marks the one farthest away horizontally. If nobody qualifies, it waits. Damage from tames or summons never counts for their owner. Applying poison, fire or spirit damage counts when the effect is accepted. Subsequent damage ticks do not refresh the timer.

Each Voidcaller tracks attackers separately using world time, even with Karma off. The server checks the 60-second window when approving a cast. An active warning can finish after that window expires.

Outdoors, the gate can reach up to 64 m including height differences. The creature’s ordinary sight range stays unchanged. In dungeons, the player must be in the same zone, within the creature’s normal sight range and within 32 m both horizontally and vertically. Stealth, walls and mist still affect visibility. The gate checks range and visibility again before pulling the player.

The caster stops moving and attacking and turns to follow the marked player during the warning. Stagger, knockback or loss of alert interrupts the cast. A creature with both Voidcaller and Necromancer finishes one ritual before starting the other.

The circle stays at the player’s foot position when the cast starts, even in midair. Only that player can be pulled. The ring shows the configured horizontal radius. To escape, be outside the ring or more than 5 m above or below the original point when the cast finishes. Jumping in place within those limits does not prevent the pull. The cooldown applies even on a miss or interruption. A successful pull grants 10 seconds of protection from further gates.

Outdoors the gate looks for ground up to 32 m below the caster and checks several directions and distances to clear large creatures and their wings. The configured drop height is measured from the landing surface, even when the caster is flying. Normal fall damage applies. In a dungeon the gate opens on the floor in front of the caster, within 1 m of its elevation. A blocked or unsafe exit cancels the pull. The gate never moves a player between an interior and the open world.

Necromancer requires an untamed MonsterAI creature. The three values set its Special group roll weight, channel time in seconds and lifetime limit on successful raises. To use the defaults in an existing `modifier.yml`, set the entry under each corresponding `modifiers` block.

| Block | Default entry |
| --- | --- |
| Global | `necromancer: 5, 3, 5` |
| Enforcer | `necromancer: 10, 3, 7` |
| Boss | `necromancer: 10, 3, 10` |

A Necromancer senses an eligible ally's death within 32 m in any direction. It must still be within 32 m when it selects the corpse. Once selected, it can briefly move outside that range while approaching the death site. It checks horizontal progress every 0.5 seconds and abandons the corpse after 3 seconds without getting at least 0.5 m closer than its previous recorded best. Other Necromancers can still raise it.

During a ritual, green wisps surround the caster and a glowing seal marks the death site. The seal fades when channeling ends. Only a successful raise produces the rising burst and its sound.

To start and sustain the channel outdoors or in a dungeon, the caster must see the death site, stay within 32 m in three dimensions, and be within horizontal reach. Horizontal reach is the caster's body radius plus 2 m, limited to 3–7 m. The caster may drift up to 2 m horizontally from where it started channeling. Stagger and knockback interrupt the ritual. Only a successful raise spends a use. After the last use, the Necromancer icon disappears from the health bar.

Each Necromancer can raise a fallen ally once per death. If that ally dies again, even the same Necromancer can raise it again. Each successful raise counts toward the caster's lifetime limit. The ally returns at full health with the stars, CM modifiers and spent Deathward charges it had when it died.

Bosses, Enforcers and their minions, tames, player summons and Necromancers remain ineligible. Raised creatures grant no ordinary character or ragdoll loot and do not trigger CM Karma or Omen rewards on death.

**Disorienting** immediately reverses manual movement on the keyboard and controller while three lavender lights circle above your head. Aim, dodge direction, jump, crouch and vehicle controls keep their usual inputs. Movement returns as soon as the timer expires.

In `modifier.yml`, use `disorienting: 5, 0.5, 2` under Global and `disorienting: 10, 0.5, 2` under Boss and Enforcer. These are the defaults for new files. The values are the Affliction roll weight, proc chance and duration in seconds. An omitted duration inherits from earlier rules and defaults to 2 seconds.

You can see active Afflictions on other players within 40 m. To hide them, turn off `Show Affliction Effects on Other Players` in `1 - General` (default `On`). This setting affects only your view of other players. Your own effects and combat rules stay the same.

Exposed scatters orange embers from the chest. Weakened sheds grey ash near the arms, and Withered sends violet wisps upward. Crippling gathers icy mist at the ankles. Disruptive flickers with cyan sparks, Adrenaline Drain draws gold light downward, and Corrosive drips yellow-green droplets from armor. Overlapping effects thin out per player. Only the affected player sees the brief flash from an instant adrenaline drain with no ongoing gain reduction. Toxic Aura surrounds the creature with green mist and glowing spores. Poisoned players show the game's usual poison effect.

**Combat effects.** Vortex draws a blue spiral into the impact point. Reflection sends red sparks toward the attacker. Green wisps mark Reaping gains, and a golden shell breaks when Deathward saves a creature. Vampiric draws red fragments inward only after the creature regains health. Nearby players can see and hear these effects. Rapid triggers may share one animation without reducing damage, healing or growth.

### Modifier rules and upgrades

The [default `modifier.yml`](defaults/modifier.yml) contains three base tables. Read each row below from left to right. Later rules override only the values they supply. A creature group here is a named list of prefabs, separate from the four modifier groups used for [selection](#how-modifier-rolls-work).

| Creature | Rules from lowest to highest priority |
| --- | --- |
| Ordinary creature or minion | `Global` → biome → creature group → prefab |
| Regular boss | `Boss` → creature group → prefab |
| Enforcer leader | Ordinary rules with distance scaling → `Enforcer` → `biome.enforcer` → `group.enforcer` → `prefab.enforcer` |

A nested biome overrides its parent within that biome. Place `enforcer` inside the biome block. In this example, Troll Enforcers in the Black Forest use a Staggering weight of 30 and keep the inherited power of 0.6. Other Troll Enforcers use a weight of 15.

```yaml
Troll:
  enforcer:
    modifiers:
      staggering: 15, 0.6
  BlackForest:
    enforcer:
      modifiers:
        staggering: 30  # Retains the 0.6 power.
```

Omit `modifiers` or use `modifiers: {}` to inherit all entries. Use `fire: 0` inside `modifiers` to disable just Fire, or `modifiers: []` to clear all inherited modifiers at that scope. Place `modifierDistanceScaling` on an ordinary target. Leader chance overrides apply after distance scaling.

Define creature groups in this file or use group names from `levels.yml` and its split files. If two level files use the same name for different members, declare the intended group in `modifier.yml`.

**Upgrading to modifier defaults v2.** When you first start a single-player world, host multiplayer or start a dedicated server, CreatureManager installs the 40-effect defaults into `modifier.yml`. It saves any existing file, including a customized, empty or comment-only file, as `modifier.v1.<UTC timestamp>.yml.bak` in the same folder. The BepInEx log shows the backup path. Previously disabled effects can roll again. Copy the desired weights, power values and exclusions from the backup into the active file. Joining another server uses that server's rules.

`modifier-defaults-version.txt` records `2` after the upgrade. Keep this file with `modifier.yml` when moving the configuration to another installation. Subsequent starts use your edits, including an empty configuration. Deleting only the active file regenerates v2 defaults. If the upgrade was interrupted, the next local world startup resumes it using the pending record.

The loader skips `modifiers` and `modifierDistanceScaling` in all active level files, and `modifiers` on Enforcer defaults and individual summons in `karma.yml`. On the host or dedicated server, the first such entry in each file produces a migration notice. To retain custom chances, powers, disabled effects (`0`), clears (`[]`) and distance scaling, move those values into `modifier.yml`. For a selected leader prefab use `prefab.enforcer` or `prefab.biome.enforcer`. A biome selector uses the leader's position at the roll. Outdoor and dungeon candidates for the same prefab in the same biome share that rule. Use matching builds on all peers. Hot reload affects future rolls; existing stored rolls are preserved.

### Tuple Syntax

The first number, `chance` (0–100), controls [whether a creature gets the modifier](#how-modifier-rolls-work). Each inline comment lists the remaining fields in order. Stop after the last value you want to change. Omitted trailing values inherit from less specific rules or fall back to built-in defaults. An explicit `0` supplies a value subject to that field's limits. Empty interior slots such as `10, , 5` are invalid.

The [default modifier.yml](defaults/modifier.yml) marks bonuses and ratios that accept 0–10. A bonus of `2` adds 200% of its base. Both Disruptive costs can use this range independently. Corrosive allows 0–10 for extra wear and 0–1 for periodic corrosion. The speed bonuses in `attackSpeed` and `swift` accept 0–2, so each can triple its respective speed. Trigger probabilities (`procChance`) stay within 0–1.

For example, in `disorienting: 5, 0.5, 2`, the creature rolls with weight 5. Once it has Disorienting, each eligible damaging hit has a separate 50% chance (`procChance = 0.5`) to reverse movement for 2 seconds. Another successful hit refreshes the duration.

### Reflection

The fourth value in `reflection: 5, 0.1, 0.5, 25` caps each activation at 25 damage. A creature that rolls Reflection has a 50% chance to return 10% of the health it actually loses to a melee hit. An 80 HP loss returns 8 damage and a 400 HP loss returns 25. Set the cap to `0` for unlimited damage, or omit it to inherit the next applicable cap. The fallback is 25.

For example, `reflection: 5, 3, 0.5, 0` gives a 50% chance to reflect 300% of the actual melee HP loss. Losing 20 HP returns 60 damage on a successful roll.

The server reads the cap when it approves the hit, so reloading `modifier.yml` also updates the cap for existing creatures. Biome rules use the creature's recorded spawn point when available and its synchronized position otherwise. The rolled reflection ratio and trigger chance stay with the creature.

### Corrosive

Use `corrosive: 5, 0.5, 0.01, 0.5, 5` for a roll weight of 5, 50% extra wear, 1% corrosion per second, a 50% chance per hit and a 5-second duration. The second and third values can each be set to zero independently.

Extra wear applies to all equipped items that use durability. Each second, the item with the lowest remaining durability percentage also loses a share of its own maximum durability. Ties are random. A shield at 200/800 takes priority over a sword at 100/200 and loses 8 durability per second with the defaults. Corrosion itself never receives the wear bonus.

Equipping or removing gear changes the candidates for the next tick. Broken items drop out of selection. A new trigger refreshes the active duration while keeping the original strength and progress toward the next tick. A fractional final second deals proportional corrosion when the effect expires naturally.

### Toxic Aura

Toxic Aura replaces Toxic Death. Use `toxicAura: chance, maxHealthPoison`, for example `toxicAura: 10, 0.1`. In `modifier.yml`, `toxicDeath` is accepted as an alias: chance and power are preserved, while old radius/effect values are ignored. In the same modifier block, explicit `toxicAura` wins regardless of order and the two entries are never merged. New `toxicAura` entries accept only chance and optional power. A compatibility notice is logged once per session; existing files are not rewritten or populated automatically. The radius is the larger XZ extent of the live body collider plus 3m, so creature scaling is included. Poison is reapplied once per second through vanilla poison/resistance rules, without additional attacker damage multipliers; it does not stack as direct damage per second. Only the creature's network owner applies damage.

Green mist, small bubbles and glowing spores follow the creature’s body as it moves and changes size. **Poison reaches beyond the visible mist.** Allow 3 m beyond the creature’s body radius. Walls and floors block the effect. Each client draws the particles locally. They disappear on death, taming or scene teardown, or when effects are disabled. No poison pool remains.

**Upgrading from Toxic Death:** the new default poison strength is `0.1`, and a value of `0.3` copied into `modifier.yml` gives the recurring aura that stronger setting. Review both creature and Enforcer entries when moving old blocks. To use the new default strength, change the second tuple value to `0.1` while keeping your chance, for example `toxicDeath: 10, 0.1, 4, blob_aoe`, or replace it with `toxicAura: 10, 0.1`. Existing saved Toxic Death flags also become Toxic Aura; old per-creature power/radius/effect fields are not migrated, and a missing new aura power uses `0.1`.

### Blink

Configure `blink: chance, cooldown, maxRange` in `modifier.yml`. Blink and its extended attack range become available 3 seconds after the creature becomes alert. This delay is fixed. A shell of blue shards contracts at departure and expands around the creature on arrival. Its size follows the creature’s collider. The old fourth tuple value (including `none`) and saved effect names are ignored. Existing YAML files stay intact.

Blink and Voidcaller icons stay visible throughout their cooldowns. Deathward hides its icon during cooldown, keeping its slot until the last charge is spent.

In multiplayer, nearby clients play Blink and Necromancer effects locally using synchronized events. Each effect has a 100 m viewing range. Install the same CreatureManager build on the server and clients to see both ends of a blink.

### Karma, Omen, and Reaping Kill Credit

Enforcers and their summoned minions grant zero kill Karma. If one carries Omen, an eligible player contribution can still trigger an Enforcer summon. By default, Omen can trigger during the regional cooldown. If your server already has `Block Omen Enforcer During Cooldown = On`, set it to `Off` to allow this. The dead creature is excluded from the regional cap. With a cap of one, killing an Omen minion while its Enforcer is still active in that region cannot summon another.

Karma counts a death if a player, tame or PlayerSpawned creature dealt damage within the preceding 60 seconds, with a 1-second grace period, regardless of the killing blow. Rapid hits from the same contributor refresh the stored timestamp at most once per second. A change of contributor is recorded immediately, separately for players and allies. An age of exactly 61 seconds from the recorded hit still qualifies; anything older does not. A positive poison, fire or spirit application counts when accepted; automatic ticks never refresh the window. The window uses synchronized world time (time skips can expire it). Changing simulation owner preserves the victim's records; restarting the world invalidates them.

Omen uses only the most recent real player to deal qualifying damage. At death they must be alive, connected, in the same realm and within 64m in three dimensions. The server checks the target again before summoning. Pets never refresh player eligibility, and an earlier player or nearby bystander never substitutes. Creature death reports require matching builds on the server and clients.

Reaping is independent of this contributor policy: all creature and player deaths within 24m count, including tamed creatures, PlayerSpawned summons, mixed DoT, monster combat and environmental deaths. A death can benefit each nearby surviving Reaping creature once, not the dead creature itself. Despawns, unloads and deletion without a confirmed death do not count. Owner, distance, duplicate-death and growth-limit checks remain in place; a confirmed player respawn allows that player's next death to count again. Summon-heavy fights and repeated player deaths can reach the existing growth caps faster.

## Star Loot Scaling

The synchronized `[5 - Loot]` settings in `BepInEx/config/sighsorry.CreatureManager.cfg` work independently of `Enable Level System`:

| Setting | Default | Behavior |
|---|---|---|
| `Character Loot System` | `CalculateChance` | Replaces exponential star scaling for eligible item drops. Select `Vanilla` to preserve existing scaling. |
| `Chance For Additional Loot Per Star For Creatures` | `50` | Additional successful-drop amount percentage per star, from 0 to 100. |
| `Chance For Additional Loot Per Star For Bosses` | `50` | The same percentage for characters the game identifies as bosses. |

`CalculateChance` keeps an eligible item's base drop chance and scales its successful amount by `1 + stars * percentage / 100`. Only the fractional remainder is rolled: with a base amount of 1 and 50%, one star gives 1 or 2 items, two stars give 2, and three stars give 2 or 3. This changes loot balance: vanilla increases both drop chance and amount by stars. Zero percent keeps the base chance and amount. The game's resource modifiers and 100-item per-entry cap still apply.

Only non-trophy items whose drop entry enables `levelMultiplier` are eligible. One-per-player rewards, non-item drops, player drops, and explicit Enforcer bonus loot retain their existing behavior. Ordinary Enforcer drops use the game's boss classification. Calculation happens on the creature's network owner; the existing death, ragdoll and item-spawn paths remain responsible for delivery. Settings affect newly generated loot, not loot already stored in ragdolls.

The default applies to new or missing settings. An existing saved `Vanilla` selection or custom percentage is preserved; change it explicitly to opt into the new defaults.

When DropNSpawn is loaded, CreatureManager automatically leaves loot scaling to DropNSpawn and logs a notice when `CalculateChance` is first used. Drop That alone does not disable CreatureManager's calculation: its configured items, conditions and base quantities remain in use, and CreatureManager replaces star scaling only on eligible entries with `ScaleByLevel=true`. Entries with `ScaleByLevel=false` are excluded. Drop That's quantity-limit postprocessing, stacking and ragdoll metadata paths remain in place. If your Drop That tables already set the complete reward for each level, set `ScaleByLevel=false` on those entries or select `Vanilla` in CreatureManager.

Implementation boundaries and game-version checks are recorded in [loot scaling](loot-scaling.md). PoV behavior is covered in [compatibility](#compatibility).

CreatureManager does not rewrite the selected setting or the other mod's configuration. Install the same gameplay mods on the server and all clients so ownership changes do not change which drop system is active.

## Karma and Enforcers

Karma is a regional pressure system based on a sliding 3x3 neighborhood of vanilla zones. Outdoor and dungeon neighborhoods track independent Karma, levels, decay, and Enforcer cooldowns while sharing the configured thresholds and gain rules. Deaths of untamed, non-player creatures raise Karma if the server validates recent player-side damage; runtime-summoned creatures, including Enforcers and their minions, do not. Higher thresholds can add levels to future natural spawns, and idle regions decay over time.

Enforcers turn high Karma into encounters. Biome and dungeon tables in `karma.yml` select the Enforcer, minions, level bonus, bonus loot, and location restrictions. Set the leader's modifiers in `modifier.yml`. Nearby overlapping player regions are evaluated as one connected check region to avoid duplicate rolls for the same group.

New `karma.yml` files include three DeepNorth encounters. Barka appears alone outdoors. ElakingMole brings one Elaking in `TheHole01`. In `MorkBorg`, JotunWitch leads JotunWarriorDualWield and JotunWarrior. Each encounter requires 40 Karma, consumes 30 and adds 2 levels. All three inherit the Enforcer modifier rules and grant two Silver Necklaces plus one trophy (`TrophyBarka`, `TrophyMole` or `TrophyJotunWarrior`, respectively). The level bonus is not a final star cap. Dungeon entries match the location prefab names, not the dungeon generator names. Existing `karma.yml` files keep their settings. Copy the DeepNorth entries you want from the default file.

`3 - Karma` → `Karma System Mode` selects `KarmaLevelAndEnforcer` (default), `KarmaLevelOnly`, `EnforcerOnly`, or `Off`. EnforcerOnly still tracks Karma for encounters but does not add Karma levels to normal spawns. Off stops Karma processing without deleting stored values. Current Karma appears near the minimap, and Enforcer events use localized center-screen messages.

### Dungeon Placement

Dungeon Enforcer location matching covers the registered interior zone, including rooms outside the entrance's location radius. Placement stays in that same zone. Loaded-scene placement accounts for the prefab capsule's bottom when positioning it on the floor; navigation still targets the floor. Dungeon encounters spawn without a countdown. These rules do not add support for relocated or multi-zone custom interiors.

### Dungeon Diagnostics

For troubleshooting, enable **7 - Diagnostics → Dungeon Enforcer Diagnostics** on the server or host (default **Off**, local and not synchronized). `[DungeonEnforcerDiag]` reports counts by reason every 30 seconds, with at most three short prefab/location and coordinate samples per reason. Counts describe candidate checks and outcomes, not spawn probabilities. Toggle changes, world reset and a successful `karma.yml` reload clear the observations. No report is emitted for an empty window.

`UnloadedAnchorFallback` means the server used an existing spawner ZDO because dungeon geometry was not loaded locally; it does **not** confirm free space around that point. `FloorMissing`, `CapsuleBlocked`, `PathAndLineBlocked`, `InvalidDungeonZone` and `MinionPositionMissing` help distinguish placement failures. Dedicated-server client-assisted geometry validation is not implemented by this change: the existing anchor fallback, server authority, encounter costs and minion policy remain unchanged.

## Textures and Ragdolls

Inspect `textures.reference.txt`, place a PNG directly in the server's `textures` directory when needed, and reference it from the creature's texture slots. Rooted paths, subdirectories, traversal names, links, and non-PNG local files are rejected. The synchronized manifest is content-addressed, so clients request only missing hashes and keep the previous complete texture generation if a transfer or validation fails. CreatureManager creates a target-specific ragdoll prefab for configured scale, textures, or appearance instead of changing the shared source ragdoll. Texture entries are also attempted on matching ragdoll renderer names/paths; a ragdoll without a matching renderer logs a warning and leaves that slot unchanged. Existing `EffectData` scale flags run unchanged during creation, after which CreatureManager restores the exact configured scale on its target-specific ragdoll. Runtime texture property blocks keep configured body textures authoritative when `appearance.modelIndex` updates the ragdoll model.

Install the package's `BepInEx` folder too, including on dedicated servers that supply referenced PNGs to clients. DLL-only Debug updates do not install sample PNGs. Give personal texture replacements a separate filename, because package updates can replace bundled files. Existing configuration and sample YAML files are not rewritten: when adopting the renamed PNGs, update old texture references such as `boar2` to `cm_boar2`, or retain the matching old PNGs.

## Common Workflows

### Tune an Existing Creature

Find its prefab in `creatures.reference.yml`, copy the identity into `creatures.yml`, and add only the fields you want to change. Use `ai.yml` for reusable behavior and `attacks.yml` for attack changes.

### Build a Custom Creature

Use `clonedFrom` and the generated headers as a starting point, or adapt `creatures.sample.yml` and `attacks.sample.yml`. See [sample activation and requirements](#samples-and-file-names); do not rename the entire sample set unless you want all of it enabled.

Generated references compact repeated prefab entries into weighted lists while preserving first-occurrence order. `usedByAttacks` is informational and ignored in active configuration. Component blocks already identify their kind; no `type` field is generated or accepted.

### Tune Progression or Encounters

Use `levels.yml` for level and stat rules and `modifier.yml` for modifier rules. Use `karma.yml` for regional gain/decay and outdoor or dungeon Enforcer tables. Start with broad defaults and add only the narrower overrides you need.

### Reskin a Creature

Find source textures in `textures.reference.txt`, or place your own PNG directly under the server's `textures/` directory and reference it in the creature's texture slots. See [textures and ragdolls](#textures-and-ragdolls) for naming and reload limits.

## Console Commands

| Command | Purpose |
|---|---|
| `cm:reference creature` | Regenerate the compact creature reference. |
| `cm:reference attack` | Regenerate the attack reference. |
| `cm:reference ai` | Regenerate the AI reference. |
| `cm:reference loadout` | Regenerate the creature loadout list. |
| `cm:reference projectile` | Regenerate `projectile.reference.yml`. |
| `cm:reference texture` | Regenerate the texture list. |
| `cm:reference levelvisual` | Generate the vanilla level visual reference. |
| `cm:full creature` | Export the current creature scaffold, including active overrides. |
| `cm:spawn <prefab> [modifiers] [level]` | Spawn a test creature with up to eight distinct forced modifiers and an optional exact level. |
| `cm:karma` | Show the current outdoor or dungeon neighborhood Karma. |
| `cm:karma <value>` | Set the current outdoor or dungeon neighborhood Karma to a non-negative value. |

The spawn command supports prefab and comma-separated modifier completion. It is intended for testing and does not perform a normal level or modifier roll. `cm:spawn` and `cm:karma` are available to the local listen-server host and connected dedicated-server administrators; a dedicated-server console has no player position to target.

### Test player afflictions

Use the vanilla cheat command `addstatus CMS_Disorienting` to test reversed movement without a countdown. Adding a status this way also makes an existing timed copy indefinite. Combat hits alone still use the configured duration. Vanilla command permissions apply.

Available names are `CMS_Disorienting`, `CMS_Exposed`, `CMS_Weakened`, `CMS_Withered`, `CMS_Crippling`, `CMS_Disruptive`, `CMS_AdrenalineDrain` and `CMS_Corrosive`. Console tests use the default ongoing effects. Adrenaline Drain reduces future gains without draining the current meter.

Use `clearstatus` to remove **all** active status effects, including unrelated buffs. Test effects end when the game removes the status or destroys the player. They do not carry over to a new session.

## Compatibility

Do not combine CreatureManager with Creature Level & Loot Control, StarLevelSystem, MonsterDB, or MonsterModifiers: these are declared incompatible. Other integrations below are optional; their mods are not required by CreatureManager.

### Path of Valheiman

Compatible builds coordinate final health, level ownership, star loot, boss modifiers, and HUD layout. CreatureManager checks the relevant contracts rather than accepting one exact version; a rejected contract disables its affected integration with a warning.

The local `1 - General` setting `Modifier HUD Icon Layout` applies immediately. On regular creatures, `FixedCategorySlots` (default) keeps the four CM category slots and `RightPacked` closes gaps. Five to eight CM modifiers wrap onto a second row. With compatible PoV, both modes use right-aligned rows of four combined modifiers.

Both settings show one or two regular stars at size 16. From three through nine stars, smaller 11-unit stars fill rows of three from the left. At ten or more stars the badge shows a full-size star and the total. Regular modifier and PoV status icons use the same 17-unit columns with no horizontal gap. The layout extends 2.5 UI units past each end of the health bar.

Boss bars, including Enforcers using a boss bar, use 28-unit stars, modifiers and PoV status icons. They show up to ten stars per row on the left and ten modifiers per row on the right. Each side wraps down independently. On narrower bars fewer icons fit on each row. Above 100 boss stars the badge shows the total. PoV statuses start below the right modifier rows. On regular creatures, 17-unit statuses start below both the stars and the modifiers.

In Full mode, PoV's boss modifiers use the final CM star count and PoV's boss settings. Blood Challenge runes add their own stars, and automatic CM modifier rolls avoid selected overlapping PoV effects. The shared HUD places PoV icons before CM icons. These settings do not silently disable CM's own modifiers.

With PoV's `Difficulty system` and `Creature rarity enabled` on, kill XP and PoV loot quantity use the larger modifier count automatically. A creature with two PoV and three CM modifiers earns credit for three. PoV controls the rate through `Reward per modifier` and retains its caps and difficulty adjustments. Zero-star creatures can qualify. CM adds no credit for creatures raised by Necromancer.

PoV chooses the elemental essence first. If it finds no element, CM offers one family in order of priority — Fire, Frost, Lightning, Toxic Aura (poison), then Spirit. Setting `Reward per modifier` to zero removes the quantity and XP bonus while keeping essence eligibility.

See [PoV interoperability](pov-compatibility.md) for boss budgets, rune handling, overlap exclusions, HUD behavior, limits, and verification. Existing saved bosses are not rerolled.

### DropNSpawn and Drop That

See [star loot scaling](#star-loot-scaling) for which mod owns the calculation and how to opt out per drop.

DropNSpawn's optional periodic dungeon spawner can consult `CreatureManager.CreatureManagerSpawnApi.CanSpawn(GameObject prefab, Vector3 position)` to honor the existing boss/Enforcer ordinary-spawn blocking settings. Call this API on Unity's main thread immediately before creation using the registered prefab and final world position. It evaluates current settings/state; it does not reserve a spawn or apply Enforcer/Karma summon behavior. Use the updated builds of both mods for this integration.

### WackyEpicMMOSystem

When using WackyEpicMMOSystem, `1 - General` → `Adjust EpicMMO LevelBar Position` is a server-synchronized switch, **On** by default. It places regular creature level labels at `(70, -15)`, including recreated labels, without editing EpicMMO's configuration. This displayed position takes priority over EpicMMO's configured coordinates. **Off** restores the position recorded before adjustment. Boss, player, and mount HUDs are unchanged. The switch applies live and works independently of CreatureManager's level and modifier settings; clients without EpicMMO and dedicated servers do not adjust UI.

See the [EpicMMO HUD integration notes](epicmmo-hud-compatibility.md) for the implementation and tested boundaries.
