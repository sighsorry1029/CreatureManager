# CreatureManager

A Greydwarf with **Reflection** can punish a melee hit. Keep hunting in the same area and rising **Karma** can bring an **Enforcer** and its minions after you. Choose how creatures gain stars, which of 32 combat modifiers they can roll, or build your own creatures and encounters in YAML.

[Installation and settings on GitHub](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md#installation-and-settings) · [Mod compatibility on GitHub](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md#compatibility)

![Creatures displaying multiple modifier icons](https://i.ibb.co/60JDRCGW/mobswithmodifiers.png)

*Stars show a creature’s level. The icons beneath its health bar identify its combat modifiers.*

## Combat Modifiers

Open the in-game Compendium and select **Combat Modifiers** to see what each enabled global effect does with your current settings.

### Offense

| Modifier | What it does |
| --- | --- |
| <img src="https://i.ibb.co/BVx9sb3K/enraged.png" width="32" height="32" alt="Enraged icon"> **Enraged** | Deals more damage on hit. |
| <img src="https://i.ibb.co/0ygZZD0Y/fire.png" width="32" height="32" alt="Fire icon"> **Fire** | Adds fire damage. |
| <img src="https://i.ibb.co/JR3ckSFN/frost.png" width="32" height="32" alt="Frost icon"> **Frost** | Adds frost damage. |
| <img src="https://i.ibb.co/9kvRbPqK/lightning.png" width="32" height="32" alt="Lightning icon"> **Lightning** | Adds lightning damage. |
| <img src="https://i.ibb.co/nsJX4zm1/spirit.png" width="32" height="32" alt="Spirit icon"> **Spirit** | Adds spirit damage. Against players, its lingering damage bypasses armor and resistance. |
| <img src="https://i.ibb.co/WNJrnsHg/armor-Piercing.png" width="32" height="32" alt="Armor Piercing icon"> **Armor Piercing** | Ignores part of a player's body armor. |
| <img src="https://i.ibb.co/Jw8T4gkG/staggering.png" width="32" height="32" alt="Staggering icon"> **Staggering** | Builds stagger faster, even against a blocking player. |
| <img src="https://i.ibb.co/rR8dTsFw/undodgeable.png" width="32" height="32" alt="Undodgeable icon"> **Undodgeable** | Can hit through a dodge roll. The hit deals less damage and can still be blocked or parried. |

| Spirit | Undodgeable |
| --- | --- |
| ![Spirit modifier adding Spirit damage](https://i.ibb.co/chZwZNDR/spirit.gif) | ![Undodgeable modifier bypassing a dodge](https://i.ibb.co/X18bTyr/undodgeable.gif) |
| Watch the lingering damage after the hit. | Block or parry this attack instead of rolling through it. |

### Defense

| Modifier | What it does |
| --- | --- |
| <img src="https://i.ibb.co/wNHPbYF1/armored.png" width="32" height="32" alt="Armored icon"> **Armored** | Takes less damage. |
| <img src="https://i.ibb.co/ns25Rvk0/deathward.png" width="32" height="32" alt="Deathward icon"> **Deathward** | Survives a lethal hit and recovers health, up to a configured limit. |
| <img src="https://i.ibb.co/x8s20mxk/regenerating.png" width="32" height="32" alt="Regenerating icon"> **Regenerating** | Recovers health over time. |
| <img src="https://i.ibb.co/S4q133Xd/reflection.png" width="32" height="32" alt="Reflection icon"> **Reflection** | Can return a share of the health it loses to its melee attacker. |
| <img src="https://i.ibb.co/1JYL26MD/vortex.png" width="32" height="32" alt="Vortex icon"> **Vortex** | Can cancel an incoming projectile hit and its effects. |
| <img src="https://i.ibb.co/KjW1GynX/adaptive.png" width="32" height="32" alt="Adaptive icon"> **Adaptive** | Temporarily resists the dominant damage type of a recent hit. |
| <img src="https://i.ibb.co/mrcBq1d6/unflinching.png" width="32" height="32" alt="Unflinching icon"> **Unflinching** | Resists stagger from hits and perfect parries. |
| <img src="https://i.ibb.co/JjW33Mc3/chameleon.png" width="32" height="32" alt="Chameleon icon"> **Chameleon** | Cycles through damage immunities while alerted. |

![Deathward modifier preventing a lethal hit](https://i.ibb.co/cKynXmkb/deathward.gif)

*Deathward lets the creature survive what would have been the final blow.*

| Reflection | Vortex |
| --- | --- |
| ![Reflection modifier returning melee damage](https://i.ibb.co/84LqjWMj/reflection.gif) | ![Vortex modifier negating a projectile](https://i.ibb.co/k2FtL0g8/vortex.gif) |
| A melee attacker can take damage in return. | A projectile can connect without hurting the creature. |

![Unflinching modifier preventing stagger](https://i.ibb.co/Ld3psjHY/unflinching.gif)

*Unflinching lets the creature keep its footing through a perfect parry.*

### Affliction

| Modifier | What it does |
| --- | --- |
| <img src="https://i.ibb.co/dJBntfKg/exposed.png" width="32" height="32" alt="Exposed icon"> **Exposed** | Makes the player take more damage. |
| <img src="https://i.ibb.co/F42w0PQ5/weakened.png" width="32" height="32" alt="Weakened icon"> **Weakened** | Reduces the damage the player deals. |
| <img src="https://i.ibb.co/RqB7wdW/withered.png" width="32" height="32" alt="Withered icon"> **Withered** | Reduces the healing the player receives. |
| <img src="https://i.ibb.co/LzG2TYkb/crippling.png" width="32" height="32" alt="Crippling icon"> **Crippling** | Slows the player and lowers jump height. |
| <img src="https://i.ibb.co/sdY1NFzg/disruptive.png" width="32" height="32" alt="Disruptive icon"> **Disruptive** | Slows stamina and Eitr recovery. |
| <img src="https://i.ibb.co/sJJkksLr/adrenaline-Drain.png" width="32" height="32" alt="Adrenaline Drain icon"> **Adrenaline Drain** | Drains current adrenaline and slows further gains. |
| <img src="https://i.ibb.co/HTnv5QHG/corrosive.png" width="32" height="32" alt="Corrosive icon"> **Corrosive** | Makes equipped gear lose durability faster. |
| <img src="https://i.ibb.co/FbcNsZ56/toxic-Death.png" width="32" height="32" alt="Toxic Aura icon"> **Toxic Aura** | Poisons nearby hostile players while the creature is alive. Walls and floors block the aura. |

![Affliction modifier icons and duration counters](https://i.ibb.co/FbbtDgfN/Afflictionmodifiers.png)

*The counters show how long the afflictions on your character will last.*

### Special

| Modifier | What it does |
| --- | --- |
| <img src="https://i.ibb.co/3mfDdZgF/swift.png" width="32" height="32" alt="Swift icon"> **Swift** | Moves, accelerates, and turns faster. |
| <img src="https://i.ibb.co/xKKMTzcq/attack-Speed.png" width="32" height="32" alt="Attack Speed icon"> **Attack Speed** | Shortens the time between attacks and speeds up attack animations. |
| <img src="https://i.ibb.co/SXqZd5Pq/vampiric.png" width="32" height="32" alt="Vampiric icon"> **Vampiric** | Heals from health lost to its direct hits. |
| <img src="https://i.ibb.co/Jw9yV49Z/reaping.png" width="32" height="32" alt="Reaping icon"> **Reaping** | Feeds on nearby deaths to heal and grow stronger, whoever made the kill. |
| <img src="https://i.ibb.co/Gfqc089L/blink.png" width="32" height="32" alt="Blink icon"> **Blink** | Teleports close to its target after becoming alert. |
| <img src="https://i.ibb.co/ZpnXrfGq/omen.png" width="32" height="32" alt="Omen icon"> **Omen** | Killing this creature can trigger an Enforcer check, including when a player's poison, fire, or spirit damage contributes to the lethal tick. |
| <img src="https://i.ibb.co/spF4n7Wg/juggernaut.png" width="32" height="32" alt="Juggernaut icon"> **Juggernaut** | Knocks players back with heavy hits and resists incoming knockback. |
| <img src="https://i.ibb.co/TBCgrbkt/blamer.png" width="32" height="32" alt="Blamer icon"> **Blamer** | Flees when wounded and raises regional Karma until it reaches its Karma cap. |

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

*A Black Forest dungeon hunt. By default, the warning gives you five seconds before the Enforcer and its minions appear.*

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
| Fight creatures with fewer effects | Change `Global Modifiers`, `Boss Modifiers`, or `Enforcer Modifiers` from `Max4` to a lower limit or `Off`. Set individual chances and powers in `modifier.yml`. |
| Keep Karma but stop Enforcer hunts | Set `Karma System Mode` to `KarmaLevelOnly`. To customize hunts, edit the leaders, minions, and rewards in `karma.yml`. |
| Allow ordinary spawns during a boss or Enforcer fight | In `1 - General`, turn off the corresponding `Block Nearby Spawns` option. Each encounter type has its own switch. |
| Change star-based drops | Choose `CalculateChance` (default) or `Vanilla` under `Character Loot System`. Creatures and bosses have separate bonus loot settings. |
| Make monsters switch targets | Enable `Player Target Switching` to let hostile creatures and bosses occasionally pursue another player they can sense. |

If you customized modifiers in an older version, copy those rules from `levels.yml` or `karma.yml` into `modifier.yml`. [Modifier upgrade guide](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md#modifier-rules-and-upgrades)

## Compatibility

- **CLLC, StarLevelSystem, MonsterDB, and MonsterModifiers** conflict with CreatureManager. Disable them in the profile where you use CreatureManager.
- **DropNSpawn** takes over star loot scaling. With **Drop That** alone, CreatureManager can still scale eligible drops. [Star loot rules](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md#star-loot-scaling)
- **Path of Valheiman** and CreatureManager can show their modifier icons together in rows of four. See the [integration guide](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/pov-compatibility.md) when choosing which mod controls levels, health, and loot.
- **WackyEpicMMOSystem** users can turn off `Adjust EpicMMO LevelBar Position` to keep their usual label placement.

[User guide](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md) · [Default YAML files](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/defaults/README.md) · [Sample setup](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md#samples-and-file-names) · [Console commands](https://github.com/sighsorry1029/CreatureManager/blob/main/docs/user-guide.md#console-commands)
