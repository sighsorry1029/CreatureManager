# CreatureManager

Choose from **40 combat modifiers** and decide how creatures gain stars. A Greydwarf with **Reflection** can punish a melee hit, and rising **Karma** can send an **Enforcer** and its minions after you.

**Upgrading to modifier defaults v2?** The first time you host a world, play solo or start a dedicated server with v2, CreatureManager backs up your existing `modifier.yml` and installs the new defaults. Previously disabled effects can return. Find the backup path in the BepInEx log and copy any custom rules you want to keep. [Modifier upgrade guide](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md#modifier-rules-and-upgrades)

[Installation and settings on GitHub](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md#installation-and-settings) · [Mod compatibility on GitHub](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md#compatibility)

![Creatures displaying multiple modifier icons](https://i.ibb.co/60JDRCGW/mobswithmodifiers.png)

*Stars show a creature’s level. The icons beneath its health bar identify its combat modifiers.*

## Combat Modifiers

Each of the four groups below has 10 modifiers. Creatures can roll up to **4 by default** or **8** if configured. Open **Combat Modifiers** in the in-game Compendium to see the effects enabled in your global settings.

### Offense

| Modifier | What it does |
| --- | --- |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/enraged.png" width="32" height="32" alt="Enraged icon"> **Enraged** | Deals more blunt, slash and pierce damage after conversion. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/overwhelming.png" width="32" height="32" alt="Overwhelming icon"> **Overwhelming** | Hits harder as it loses health. Watch for red embers. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/fire.png" width="32" height="32" alt="Fire icon"> **Fire** | Converts 50% of physical and elemental damage (25% for poison and spirit) to fire and adds bonus fire damage. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/frost.png" width="32" height="32" alt="Frost icon"> **Frost** | Converts 50% of physical and elemental damage (25% for poison and spirit) to frost and adds bonus frost damage. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/lightning.png" width="32" height="32" alt="Lightning icon"> **Lightning** | Converts 50% of physical and elemental damage (25% for poison and spirit) to lightning and adds bonus lightning damage. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/spirit.png" width="32" height="32" alt="Spirit icon"> **Spirit** | Adds spirit damage. Against players, its lingering damage bypasses armor and resistance. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/armorPiercing.png" width="32" height="32" alt="Armor Piercing icon"> **Armor Piercing** | Ignores part of your body armor. Blocking still absorbs damage first. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/staggering.png" width="32" height="32" alt="Staggering icon"> **Staggering** | Builds stagger faster, even against a blocking player. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/undodgeable.png" width="32" height="32" alt="Undodgeable icon"> **Undodgeable** | Can hit through a dodge roll. The hit deals less damage and can still be blocked or parried. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/attackSpeed.png" width="32" height="32" alt="Attack Speed icon"> **Attack Speed** | Shortens the time between attacks and speeds up attack animations. |

| Spirit | Undodgeable |
| --- | --- |
| ![Spirit modifier adding Spirit damage](https://i.ibb.co/chZwZNDR/spirit.gif) | ![Undodgeable modifier bypassing a dodge](https://i.ibb.co/X18bTyr/undodgeable.gif) |
| Watch the lingering damage after the hit. | Block or parry this attack instead of rolling through it. |

### Defense

| Modifier | What it does |
| --- | --- |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/armored.png" width="32" height="32" alt="Armored icon"> **Armored** | Takes less blunt, slash, pierce, chop and pickaxe damage. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/defiant.png" width="32" height="32" alt="Defiant icon"> **Defiant** | Takes less damage as it loses health. Blue shards gather around it. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/deathward.png" width="32" height="32" alt="Deathward icon"> **Deathward** | Survives a lethal hit and recovers health, up to a configured limit. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/regenerating.png" width="32" height="32" alt="Regenerating icon"> **Regenerating** | Recovers health over time. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/reflection.png" width="32" height="32" alt="Reflection icon"> **Reflection** | Can return a share of the health it loses to its melee attacker. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/vortex.png" width="32" height="32" alt="Vortex icon"> **Vortex** | Can cancel an incoming projectile hit and its effects. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/adaptive.png" width="32" height="32" alt="Adaptive icon"> **Adaptive** | After the first elemental hit, resists that hit’s strongest element for 5 seconds. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/unflinching.png" width="32" height="32" alt="Unflinching icon"> **Unflinching** | Resists stagger from hits and perfect parries. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/chameleon.png" width="32" height="32" alt="Chameleon icon"> **Chameleon** | Cycles through damage immunities while alerted. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/soulbound.png" width="32" height="32" alt="Soulbound icon"> **Soulbound** | Takes no combat damage while a thread connects it to an ally. Defeat the linked allies, separate them or break their line of sight. |

![Deathward modifier preventing a lethal hit](https://i.ibb.co/cKynXmkb/deathward.gif)

*Deathward lets the creature survive what would have been the final blow.*

| Reflection | Vortex |
| --- | --- |
| ![Reflection modifier returning melee damage](https://i.ibb.co/84LqjWMj/reflection.gif) | ![Vortex modifier negating a projectile](https://i.ibb.co/k2FtL0g8/vortex.gif) |
| A melee attacker can take damage in return. | A projectile can connect without hurting the creature. |

![Unflinching modifier preventing stagger](https://i.ibb.co/Ld3psjHY/unflinching.gif)

*Unflinching lets the creature keep its footing through a perfect parry.*

### Affliction

Each damaging hit rolls separately for each on-hit Affliction (50% by default). A successful roll refreshes the effect. Toxic Aura works without a hit.

| Modifier | What it does |
| --- | --- |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/exposed.png" width="32" height="32" alt="Exposed icon"> **Exposed** | Makes the player take more damage. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/weakened.png" width="32" height="32" alt="Weakened icon"> **Weakened** | Reduces the damage the player deals. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/withered.png" width="32" height="32" alt="Withered icon"> **Withered** | Reduces the healing the player receives. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/crippling.png" width="32" height="32" alt="Crippling icon"> **Crippling** | Slows the player and lowers jump height. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/disorienting.png" width="32" height="32" alt="Disorienting icon"> **Disorienting** | Reverses your movement controls while violet lights circle above your head. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/blinding.png" width="32" height="32" alt="Blinding icon"> **Blinding** | Darkens the edges of your vision and hides distant threats in mist. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/disruptive.png" width="32" height="32" alt="Disruptive icon"> **Disruptive** | Makes actions cost more stamina and Eitr. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/adrenalineDrain.png" width="32" height="32" alt="Adrenaline Drain icon"> **Adrenaline Drain** | Drains current adrenaline and slows further gains. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/corrosive.png" width="32" height="32" alt="Corrosive icon"> **Corrosive** | Wears down equipped gear faster. Each second, the item with the lowest durability percentage takes extra wear. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/toxicAura.png" width="32" height="32" alt="Toxic Aura icon"> **Toxic Aura** | Poisons nearby hostile players every second. Walls and floors block the aura. |

![Affliction modifier icons and duration counters](https://i.ibb.co/FbbtDgfN/Afflictionmodifiers.png)

*The counters show how long the afflictions on your character will last.*

### Special

| Modifier | What it does |
| --- | --- |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/swift.png" width="32" height="32" alt="Swift icon"> **Swift** | Moves, accelerates, and turns faster. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/homing.png" width="32" height="32" alt="Homing icon"> **Homing** | The first volley has a 50% chance of strong tracking by default. Later volleys always track weakly. Move sideways or time a dodge. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/vampiric.png" width="32" height="32" alt="Vampiric icon"> **Vampiric** | Heals on hit from direct HP loss plus fire and poison damage scaled by the target’s resistances. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/reaping.png" width="32" height="32" alt="Reaping icon"> **Reaping** | Feeds on nearby deaths to heal and grow stronger, whoever made the kill. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/blink.png" width="32" height="32" alt="Blink icon"> **Blink** | Can teleport close to its target once it has been alert for 3 seconds. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/omen.png" width="32" height="32" alt="Omen icon"> **Omen** | On death, can trigger an Enforcer check near the last player to hit it within 60 seconds (1-second grace). The player must still be within 64 m. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/juggernaut.png" width="32" height="32" alt="Juggernaut icon"> **Juggernaut** | Resists knockback. Hits worth at least 1 damage before defenses can push you back even if you take no damage. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/voidcaller.png" width="32" height="32" alt="Voidcaller icon"> **Voidcaller** | While alert, opens a gate under the farthest visible player who damaged it in the past minute. Step out, stagger the caster or knock it back. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/necromancer.png" width="32" height="32" alt="Necromancer icon"> **Necromancer** | Channels to revive fallen allies. The default lifetime limit is 5 revivals for ordinary creatures, 7 for Enforcers and 10 for bosses. |
| <img src="https://raw.githubusercontent.com/sighsorry1029/CreatureManager/main/docs/modifier-icons/blamer.png" width="32" height="32" alt="Blamer icon"> **Blamer** | Flees when wounded and raises regional Karma until it reaches its Karma cap. |

| Blink | Juggernaut |
| --- | --- |
| ![Blink modifier teleporting toward a target](https://i.ibb.co/3mVwS3pz/blink.gif) | ![Juggernaut modifier producing heavy knockback](https://i.ibb.co/xKxGBpjK/juggernaut.gif) |
| The creature closes the gap in an instant. | A hit can push you out of position. |

| Omen | Blamer |
| --- | --- |
| ![Omen modifier triggering an Enforcer check](https://i.ibb.co/G4x2sPfH/omen.gif) | ![Blamer modifier raising regional Karma](https://i.ibb.co/9mvPYZy1/blamer.gif) |
| Killing the marked creature can draw an Enforcer. | A wounded creature builds Karma while it flees. |

### Reading a fight

![Defensive modifier entries in the Compendium](https://i.ibb.co/C3VG6r3B/compendium.png)

*Use the Compendium to match a defensive icon to its effect.*

![Affliction modifier entries in the Compendium](https://i.ibb.co/21KT36KS/compendium2.png)

*The affliction entries explain what a hit can do to your character.*

<img src="https://i.ibb.co/03cfhV8/inspectresistance.png" width="430" alt="Creature resistance inspection">

*Sneak while looking at an untamed creature to see its weaknesses, resistances, and immunities.*

## Karma and Enforcers

Kills raise Karma in the surrounding area. Higher Karma can add levels to future spawns or trigger an Enforcer hunt. Dungeons and the outdoors track Karma separately, and quiet areas lose Karma over time.

![Regional Karma display](https://i.ibb.co/wFDKytnS/karma.png)

*The regional Karma display shows the pressure building in your area.*

![Black Forest dungeon Enforcer encounter](https://i.ibb.co/bjRJt0s9/blackforestdungeonenforcer.gif)

*A Black Forest dungeon hunt. The Enforcer and its minions can appear as soon as the encounter conditions are met.*

| Swamp hunt | Mountain hunt |
| --- | --- |
| ![Swamp Enforcer encounter](https://i.ibb.co/WvNj02sD/swampenforcer.gif) | ![Mountain Enforcer encounter](https://i.ibb.co/KxDkMY9L/mountainenforcer.gif) |
| Each biome can have its own Enforcer and bonus loot. | Minions can join their leader in the hunt. |

## Custom creatures

Clone a creature and change its equipment, attacks, projectiles, AI, faction, or textures. The three bosses below use CreatureManager’s sample YAML and [MonsterLabZ](https://thunderstore.io/c/valheim/p/cjayride/MonsterLabZ_cjayfix/). The sample files are inactive until you enable them.

![Bonebeard custom creature](https://i.ibb.co/RtnVCBC/bonebeard.gif)

*Bonebeard fights at close range and poisons on hit.*

| Vincent the Cunning | Root Witch |
| --- | --- |
| ![Vincent custom creature](https://i.ibb.co/5XKJvDhx/vincent.gif) | ![Root Witch custom creature](https://i.ibb.co/YB9YQhDH/rootwitch.gif) |
| A ranged boss with a choice of projectiles. | A spellcaster with several attack spells. |

## Quick Start

1. Install **BepInExPack Valheim 5.4.2360** and the same CreatureManager version on the server and every client. For a manual install, include the package’s `BepInEx` folder so the sample textures are available.
2. Launch the game or server once. Feature switches are in `BepInEx/config/sighsorry.CreatureManager.cfg`. Creature and encounter rules are in `BepInEx/config/CreatureManager/`.
3. For a first edit, find a creature in a generated `*.reference.yml` file, then copy the fields you want to change into the matching active YAML. In multiplayer, edit the server’s rules. Most changes reload on save. Test level and modifier changes on a **new spawn** because completed rolls stay with existing creatures.

## Settings

| If you want to… | Change this |
| --- | --- |
| Keep game-assigned stars and use custom stats | Set `Enable Level System` to `ExceptLevel`. The default, `Full`, also assigns levels. `Off` disables CM level and modifier processing. |
| Choose where stars appear | Start with `Biome Level Preset` (default `Easy`). Edit `levels.yml` for specific biomes or creatures, or for separate tamed creature and Blood Magic summon stats. |
| Choose how many effects creatures can roll | Change `Global Modifiers`, `Boss Modifiers`, or `Enforcer Modifiers` to `Off` or `Max1` through `Max8`. The default is `Max4`. Set individual chances and powers in `modifier.yml`. |
| Keep Karma but stop Enforcer hunts | Set `Karma System Mode` to `KarmaLevelOnly`. To customize hunts, edit the leaders, minions, and rewards in `karma.yml`. |
| Allow ordinary spawns during a boss or Enforcer fight | In `1 - General`, turn off the corresponding `Block Nearby Spawns` option. Each encounter type has its own switch. |
| Change star-based drops | Choose `CalculateChance` (default) or `Vanilla` under `Character Loot System`. Creatures and bosses have separate bonus loot settings. |
| Make monsters switch targets | Set `Player Target Switching` to `On` for all eligible creatures, or `BossesEnforcersAndPrefabs` for bosses, CM Enforcers and the prefabs you list. |

## Compatibility

- **CLLC, StarLevelSystem, MonsterDB, and MonsterModifiers** conflict with CreatureManager. Disable them in the profile where you use CreatureManager.
- **DropNSpawn** takes over star loot scaling. With **Drop That** alone, CreatureManager can still scale eligible drops. [Star loot rules](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md#star-loot-scaling)
- **Path of Valheiman** and CreatureManager can show their modifier icons together. In `Full` or `ExceptLevel`, enable PoV difficulty and creature rarity to let the [PoV integration](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/pov-compatibility.md) use the higher of the two modifier counts for XP and loot bonuses.
- **WackyEpicMMOSystem** users can turn off `Adjust EpicMMO LevelBar Position` to keep their usual label placement.

[User guide](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md) · [Default YAML files](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/defaults/README.md) · [Sample setup](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md#samples-and-file-names) · [Console commands](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md#console-commands)
