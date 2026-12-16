# Optional integration for custom combat

CreatureManager exposes `CreatureManager.CreatureCombatApi` in the plugin with BepInEx GUID
`sighsorry.CreatureManager`. The methods below are public, static and main-thread only. Use
this API for parts of a creature's attack that bypass the standard game logic. CreatureManager
already observes native attacks and applies damage modifiers through the game's damage path.

## Binding and lifetime

Look up the running plugin through `Chainloader.PluginInfos` after plugins have initialized,
for example when the world scene loads. Resolve declared methods by exact parameter and
return types and cache typed delegates. Match each feature by its contract. No game-side
reference to the consumer, assembly hash or plugin version check is required.

If CreatureManager is missing, disabled or lacks a method, keep the creature's ordinary
behavior. Treat a missing boolean query as false and a missing multiplier as 1. Resolve
registration and unregistration together. For projectile sources also require the launch
method. On failure, unregister the affected integration and discard its
delegates. Keep unrelated features active. Running DLL replacement is unsupported.

Registrations can precede CreatureManager initialization and persist across scene changes.
Use a stable, fast predicate that returns false for other creatures and holds no per-world
references. Equal delegates are registered once. Remove them when the consumer unloads or
when a world-specific registration expires. A callback that throws is removed independently.
Shutdown clears all registrations. Until initialization completes and after shutdown,
queries use neutral defaults and combat notifications have no effect.

## Attack lifecycle

| Signature | Call site and responsibility |
| --- | --- |
| `void RegisterCustomAttackState(Func<Character, bool> probe)` | Report a committed attack through recovery. While busy, new Necromancer rituals and Voidcaller channels yield to the custom driver. The stock attack animation speed hook skips that driver. |
| `void UnregisterCustomAttackState(Func<Character, bool> probe)` | Remove the same callback. |
| `bool IsCasting(Character actor)` | Yield the next custom action while CreatureManager controls a ritual approach, a ritual or an approved Voidcaller channel. |
| `bool TryBlink(Character actor, Player target)` | Ask once at a valid attack decision before committing. Success means the actor moved. Recompute distance, facing and the next move. |
| `float GetAttackSpeedMultiplier(Character actor)` | Scale a manually timed attack and its presentation consistently. Keep actual flight time governed by physics. |
| `float GetSwiftMultiplier(Character actor)` | Apply Swift once to motion driven outside normal locomotion, such as manual horizontal impulses. |
| `void NotifyCustomAttack(Character actor)` | Announce an offensive move once on commitment when it lacks a native attack signal. CreatureManager emits the existing Undodgeable cue when applicable. |
| `bool IsUndodgeable(Character actor)` | Allow a custom player hit prefilter to pass a dodging target to normal damage dispatch. Preserve block, hostility and hit checks. |
| `bool ReplacesVanillaLevelDamage(Character actor)` | If computing vanilla level growth manually, skip that growth only when true. The patched game level factor already accounts for this query. |

Run attack decisions on the actor owner. Check reach, visibility, readiness and the ability
to attack before requesting Blink. It requires a live owner-controlled MonsterAI with an
eligible Blink modifier, matching hostile player target, expired alert grace and cooldown,
and a target within the configured horizontal range. It tests up to four melee landing
positions, normally 1.15–1.65 m from the player. Larger colliders require more clearance,
up to 2 m. The actor stays in the same realm. Capsule sweeps, floor checks for grounded
creatures and a final line-of-sight test reject blocked landings. Rejection spends no
cooldown. A move that already triggers native Blink should skip this request.

Build normal `HitData` with the original attacker and skill, run the usual attack status
effects once, then use `Character.Damage`. CreatureManager handles its own damage and defense
modifiers through that path. Avoid a second level multiplier, cue for every impact, or
direct calls to internal RPC damage handlers.

## Custom physical attacks

| Signature | Call site and responsibility |
| --- | --- |
| `void RegisterCustomPhysicalAttackSource(Func<Character, bool> probe)` | Identify a Humanoid with MonsterAI that can deliver scripted blunt, slash or pierce damage, such as a kick or bite. |
| `void UnregisterCustomPhysicalAttackSource(Func<Character, bool> probe)` | Remove the same callback when the integration ends. |

Register before the first creature starts, including before a transformation. A probe
describes the attacks available to that actor even while idle or on cooldown. Return false
for unrelated creatures or an attack set that deals only elemental damage. Report an
attack in progress separately with `RegisterCustomAttackState`.

This callback makes the actor eligible for Enraged only. The usual roll, command,
inheritance and saved modifier checks still apply. Registration does not reroll existing
creatures. CreatureManager scales the remaining blunt, slash and pierce channels after
elemental conversion when it processes the hit. Send the normal damage once.

## Custom projectiles

| Signature | Call site and responsibility |
| --- | --- |
| `void RegisterCustomProjectileSource(Func<Character, bool> probe)` | Report Humanoids with MonsterAI that can actually fire a networked offensive Projectile. Register before modifier selection. |
| `void UnregisterCustomProjectileSource(Func<Character, bool> probe)` | Remove the eligibility callback. |
| `void RegisterCustomProjectile(Projectile projectile, Humanoid shooter)` | After each successful custom `Projectile.Setup`, report that shot once. Native `Attack.FireProjectileBurst` launches are already observed. |

The projectile source callback keeps its existing eligibility for Homing and Enraged,
since a custom projectile can supply its own damage at launch. Register it only for real
networked shots. The modifier still has to be active. CreatureManager verifies the
setup owner, shooter and projectile authority, hostile
player target and native steering support. A second notification does not create a second
flight component. Secondary impacts and unrelated projectiles are outside the contract.
Each accepted notification counts as a single shot and rolls its own strong tracking chance.
The API has no volley identifier or burst index.

## Wild transformations

`bool InheritOnTransformation(Character source, Character target)` records the copied level
on a fresh replacement. Call from the owner after spawning and validating the replacement
and copying the source level, before retiring the original and before normal start processing.
Both must be distinct, living, locally owned wild creatures with valid network state and
matching levels. The replacement requires MonsterAI. Players, bosses, tames, raised creatures,
player summons and special Karma spawns are excluded.

True means the replacement level was adopted. Existing eligible modifiers are copied
through the standard inheritance filters. A source with no stored modifiers keeps its
original state and the replacement can undergo normal modifier selection. CreatureManager
does not claim ownership, create or destroy either creature or copy raw network state.
The caller remains responsible for spawning, rollback and retiring the original exactly once.
