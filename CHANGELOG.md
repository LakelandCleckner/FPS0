# Changelog

All notable changes to FPS0. Internal development builds only; nothing has been released.
Versions are assigned retroactively by milestone and stay below 0.1.0 until a first release.
Engine: Unity 6000.0.84f1 (URP).

Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Housekeeping commits (scene saves, .gitignore, editor state, engine version bumps) are omitted.

---

## [0.0.25] - 2026-12-22 to 2026-12-23

Map runs come alive: a wave director, squads by tier, boss fights at boss points, and Hub runs on Industrial Yard.

### Added
- `WaveDirector` and `WaveSettingsSO`: map runs stay full of enemies. 50 alive near the player at tier 1, +3% per tier, never more than 75; squads come in 25 to 70 m away at spots the player can't see.
- Squads through climb and drop-in entries and spawn doors, one enemy at a time; about 40% of squads use one when it is free nearby.
- 13 squads in the map mix, each with a first tier (tier 1 to tier 30). Zombie Pack, Mixed Push and Gunner Patrol can roll Major, Elite or Miniboss members, with chances that grow up to tier 30. Squads set on a map asset join that map's mix.
- Gunner limits on maps: at most 6 shoot at once in turns of about 4 s, from an area around the player that follows them. Both are settings.
- `MapBoss` and `BossSeal`: a full bar puts the boss at a random boss point, unaware and unhurt until the player enters its area; a glowing wall then seals the area until the boss dies. The chest and exit appear at the boss point.
- HUD marker with distance over the waiting boss, held at the screen edge when it is out of view; "The boss is here" and "Find the boss" messages.
- Map Lab: Waves section (shooting limit, mix preview for any tier, live counts, squad picker, spots coloured by why a squad can't come in) and Boss section (boss point picker, area checks, walls in the Scene view, a fight button per point).
- Industrial Yard: squads come out of the warehouses' own shutters, from closed rooms the player can't enter; all four warehouses can be walked into.
- F8 dumps list live particle effects: copies, copies on screen, particles and estimated vertices per effect.
- `MeshVfx` shader and `MeshVfxBuilder`, with a Build Shock VFX menu item: mesh particle layers drawn as static meshes.

### Changed
- Hub runs play on Industrial Yard instead of generated rooms. Rooms stay as a run setting.
- The progress bar needs 300 on maps; rooms stay at 150.
- Zombies rush straight in and swing, with no waiting for a turn and no circling. The attack limit now covers gunners only.
- Enemies never move the player; an enemy pressed into the player is moved back.
- Shock and Fire shield bubbles and the Shock blast and hit flash are drawn as meshes, so their geometry is no longer rebuilt on the CPU every frame. Frost shield hits throw ice shards.
- A launched run whose map can't load goes back to the Hub.
- Gunner decision, link crossing and enemy melee logs are off by default.

### Fixed
- The vault looked empty in the Hub after a run: the player had a second `PlayerVault` in five scenes, and saving used a different one from the inventory screen. The extra ones are gone, only one is allowed per object, and a scene with more than one logs a warning.
- Hits on targets that can't be hurt no longer show numbers or apply statuses and perks.

### Removed
- Melee attack tokens, and hold distance and circle speed on behaviour profiles.

## [0.0.24] - 2026-12-16 to 2026-12-21

Hand-made run maps, the first one, and enemies that climb and drop.

### Added
- Run maps: `MapSO` (id, theme, scene, size, look), a map pool and a Rooms or Maps mode on the run settings, and markers for player starts, spawn points, entries, boss points and respawn points.
- `RunMaps`: loads a map into the Dungeon behind the loading screen, places the player and unloads it at run end. `IRunSpace` lets rooms and maps share one run flow.
- Safe respawns on maps: the nearest respawn point with no enemy within 20 m or in sight, else the run's player start.
- Map Lab (FPS0 › Runs): map list, Make map, marker placing, NavMesh bake, validation, starting a run on a map, and test enemies at every spawn point or link.
- Industrial Yard: a 250 m map with hills, warehouses and a truck court, a rail platform, an open yard with a dig site, a fenced lot and a crane landmark. 4 player starts, 39 spawn points, 12 entries, 4 spawn doors, 6 boss points, 8 respawn points and 62 climb and drop links.
- `EnemyTraversal`: enemies drop off ledges, pull up onto them and climb walls over NavMesh links, several to a link in side by side lanes. On two-way walls they turn back mid-climb when the target moves.
- `TraversalLink`: up, down or both per link, and drop or climb down.
- Shooters carry the gun on their back while they climb or drop. Riflemen and Pistolers run at tall walls and jump onto them.
- Traversal test course scene, with setup tools for its links and the animator states.
- `PackImportMover`: moves newly imported asset packs into an ignored Packs folder.
- ProBuilder.

### Changed
- All art (models, textures, audio, source animations, interface icons) moved to the private `fps0-kits` repository, a submodule at `Assets/Imports/Kits`. The repository history was rewritten on 2026-12-18 to take it out, so commit ids from before that date changed.
- A crossing ends when the enemy dies, and melee attacks don't start during one.

## [0.0.23] - 2026-12-07 to 2026-12-16

A stress test for large fights, a loading screen that prepares everything ahead, and a performance pass.

### Added
- Stress test: StressTest scene, `EnemyStressTest`, a hands-free suite of 21 runs (enemy counts, statuses, shields), Profiler readouts and reports saved beside the project.
- Loading screen with a progress bar. `SceneWarmup` and `WarmupPlan` make enemies, shields, blasts, effects, projectiles, tracers, ground pools, pickups, damage numbers, health bars and sounds before play starts.
- Warm-up rehearsal: each effect played once and a few ragdolls dropped behind the loading screen, then a full garbage collection.
- `CodeWarmup` (editor only): compiles game code during the loading screen.
- `PoolStats`: ready, in use, peak and created counts for every pool, with a report after each run in the editor.
- Shader warm-up from a recorded variant list (60 variants in 32 shaders), with a one-button recorder; pipeline state recording for DirectX 12 and Vulkan (no recording made yet).
- `GraphicsApiSetting`: DirectX 12, DirectX 11 or Vulkan, applied by relaunching the game. No settings screen shows it yet.
- Shader variant stripping build step with an editable keyword list. Not yet tested in a build.
- Stress Test and Performance Live windows (FPS0 › Testing) and AI Live (FPS0 › Enemies); F8 saves Profiler frame dumps.
- Corpse layer and `CorpseNudge`: bodies are pushed aside when the player walks through them.

### Changed
- Enemies plan 10 times a second within 30 m of the player, 5 up to 80 m and 2 beyond, instead of every frame.
- Shield break blasts ripple: 0.05 s between chained blasts and at most 8 per frame.
- Several blast hits on one target in a frame show one damage number.
- Stacked blast pushes on a corpse are capped, corpses fall asleep sooner, and they sink and return to the pool 2 per frame.
- Damage numbers, health bars, perk tiles, pickup messages and world pickups are reused instead of rebuilt.
- Coins dropped within 2 m of each other merge into one pickup.
- Autosaves write on a background thread.
- Physics runs at most 2 catch-up steps in a slow frame.
- Dungeon warm-up is sized for 100 enemies.
- Unused rendering features (mixed lighting, light cookies, light layers, level of detail cross fade, lens flares) are off.

### Fixed
- Zombies had no economy settings, so they dropped no Gold and rolled gear at 30% instead of 2%.
- Pooled effects destroyed themselves when they finished, draining their pools mid-fight.
- The pellet pattern editor no longer breaks player builds.

## [0.0.22] - 2026-12-04 to 2026-12-07

An economy: Gold and rarity coins, scrap, and an upgrade bench in the Hub.

### Added
- `CurrencySO`, `CurrencyDatabaseSO` and `PlayerWallet`: Gold plus a coin per rarity from Uncommon up, saved with the profile and shown in the inventory header.
- `EconomySettingsSO`: gear chance by rank (Minor 2%, Major 10%, Elite 20%, Miniboss 100%), Gold by rank and tier, chest rewards, scrap values and upgrade costs.
- `CoinDrop`: walk-over coin pickups with a magnet pull inside 4 m, and merged coin messages.
- Scrap: hold X turns a carried or vault item into Gold and rarity coins. Bulk scrap in the vault works on the filtered items, with a confirm card (`UIDialog`).
- Upgrade bench in the Hub: raises item level up to the highest cleared tier, and rarity up to Legendary (keep and raise, or reroll at half price), with a preview of what changes.
- Loot & Economy Lab: Economy tab with a per-tier run table and run simulation.
- Progression Live: every progression control for play mode in one window. Alt+G grants currency.
- Save Lab test profile: writes a levelled, geared save to a slot.

### Changed
- The run chest drops 5 gear (+1 deathless), Gold worth 30 Minor kills and a rarity coin.
- Elite and Miniboss layers no longer guarantee a drop; the rank gear chance decides.
- The Progression Lab is split into the Scaling Lab, Loot & Economy Lab and Runs & XP Lab.
- Every weapon archetype has unlimited reserve ammo. Rooms place no ammo pickups, and the nine magazine refill perks no longer draw from reserves.

### Removed
- Deleting items; hold X scraps them instead.
- The Progression Lab window.

## [0.0.21] - 2026-12-01 to 2026-12-03

Saving, the hub with its target dummy, and rarity that grows with tier.

### Added
- `SaveRegistrySO`: weapons, armor, perks, affixes, armor slots, ammo pools, archetypes, XP types and attributes looked up by stable id, with validation for empty entries, missing ids and duplicate ids; rebuilt before each player build.
- `SaveData`: player level, XP and points, attributes, mastery by archetype, loadout, carried items and ammo, vault, highest cleared, and orphan lists for items that don't load. Items keep uid, definition, rarity by name, item level and XP, perks by column, affixes with the greater flag, magazine and reserves.
- Exact-restore constructors on `WeaponInstance` and `ArmorInstance` (no rolling); `ItemSaves` converts items to save data and back.
- `SaveManager`: loads the active slot in Awake so saved items fill the loadout before the starting loadout is built; autosaves 3 s after pickups, loadout, inventory, vault, level, mastery and attribute changes; saves at once on clears, run ends and quit. Unresolved items are kept as orphans and return to the vault once their assets exist; an unreadable slot turns autosave off.
- `SaveFiles`: `slot_N.json` per slot with a `.bak`, writes through a temp file, falls back to the backup, remembers the active slot.
- Save Lab (FPS0 › Save): slot list with summaries, new, set active, copy, delete and Reset profile; selected slot contents and raw JSON; live save and load; registry rebuild and check; round-trip test. Setup Save creates and fills the registry.
- Hub scene (Setup Hub, from Dungeon without enemies or run parts) with Hub and Dungeon in Build Settings.
- Player/Interact action (F, gamepad East); `Interactable`, `Interactor` (3 m camera ray) and the HUD interact prompt.
- `SceneLoader`: fades to black, saves, then loads; a failed save cancels the load. `RunLaunch` carries the chosen tier from the Hub to the Dungeon.
- `RunReturn`: a run launched from the Hub returns through the exit, or 3 s after a fail; runs started in the Dungeon stay there.
- Run Stone and `TierPicker`: unlocked tiers newest first with enemy health and damage change, drop item levels and a rarity line (best enemy rarity, odds per rarity, the chest's chance at its best rarity); Start, Submit or double-click launches; mouse, keyboard and gamepad navigation.
- `TargetDummy`: enemy body with AI, movement, attacks and loot off; 5000 max health, never dies, refills 3 s after the last damage. Player/ResetDummy (Backspace, D-pad Down) clears the session; Player/DummyResist (T, D-pad Up) cycles resistance presets: None, each archetype, or Custom.
- `DummySession` and `TargetDummyPanel`: health, DPS, totals, hits, accuracy, crit and precision, damage by source and type, the last direct hit with its formula multipliers, active statuses with tick damage, recent hits, time to kill per archetype at the next tier, and damage per weapon.
- `CombatantHealth.CannotDie`, `MaxHealthOverride` and `DamageTaken` event; `StatusReceiver.GetActive`; `CombatantStats.TryGetBase`.
- `LootProgressionSO`: a rarity band per rarity (unlock, peak from, peak to, gone by, peak weight). Defaults: Common leads T1-9, Uncommon T10-18, Rare T19-29, Legendary from T30; Mythic up to 20%.
- `LootTableSO`: band multipliers per rarity and a best rarity boost; banded tables roll band weight times multiplier, tables without bands keep their flat weights. `RunSettingsSO.enemyLoot` for the tier picker preview.
- Progression Lab: Loot tab (Enemy and Chest picks, band editor with undo, odds by tier T1-T50 with a Most common column, simulate N drops at a tier with the Mythic fallback) and a Hub section in the Runs tab (Go to Hub, Go to Dungeon, Launch tier N, dummy readout and resist preset).

### Changed
- New profiles start from a fixed Common kit: Dueler390 and Plinker 300 at item level 1, no armor, nothing carried. `StartingLoadoutSO` has one rarity field.
- Drop rarity follows the tier bands on LootTable_Default and RunChestLoot.
- The reward chest rolls the enemy bands at the run tier with the best rarity x1.5, in place of its own no-Commons odds.
- Mythic rolls with no Mythic items fall back to the best unlocked rarity up to Legendary.
- `RunManager` starts a launched tier one frame after Start, has an unlock check, and never starts runs in a scene without run rooms.
- `WeaponEventBridge` is empty; `WeaponFireController` publishes ShotFired and DryFire itself.

### Fixed
- ShotFired and DryFire reached the bus twice per shot, so shot-counting perks and per-shot charges counted double.

### Removed
- `StartingLoadoutSO` random fill, weapon and armor pools, random carried counts, rarity weights and Fill Pools From Project.

## [0.0.20] - 2026-11-28 to 2026-12-01

XP and levels, and timed push runs with bosses and rewards.

### Added
- `XpTypeSO` (level curve with growth and ramp, optional cap, kill share, bonus stat), `XpTrack` and `XpSettingsSO` (kill XP by rank and tier, item tier gap rule, points per level, soft cap).
- `PlayerXp`: kill XP once per enemy death; each level up to the soft cap (100) banks 5 attribute points and 1 talent point, then non-combat points.
- `GearXp`: item XP for the killing gun and every equipped armor piece, scaled by the tier gap, and mastery XP for the gun's archetype. Item level-ups rebuild weapon stats and re-register perks and affixes.
- Attribute points spent and refunded from the Character tab (+/-, Shift for 10, cap 200 per attribute), with a free Respec.
- HUD XP bar; level-up, item level-up and mastery level-up messages in the pickup toast stack; item XP progress in the item detail.
- Progression Lab XP tab: kill XP settings and XP type curves with a per-level table, kill XP simulation, play-mode readout.
- `RunSettingsSO` and `RunManager`: tier up to highest cleared + 1, 600 s timer, progress per kill by rank (target 150), boss, clear and fail states with events.
- `RunRooms`: endless rooms built ahead and removed behind, joined by walled corridors; room budget grows +3% per tier, capped at x3. Room generator gained a north exit, budget override and corridor walls; `Encounter.DespawnAll`.
- Boss room: a full bar turns the next room into a sealed boss room that spawns a boss from the run's list with the Boss tier layer (health x20, melee damage x3, scale x1.8); boss health bar along the top of the HUD.
- `PlayerRespawn`: deaths cost 30 s (60 s at the boss), clear statuses, lock input for a delay, then respawn at the room entrance with short invulnerability; the boss heals to full on a player death. `CombatantHealth.Invulnerable` and `Revive`, gameplay input locks, `PlayerMovement.ResetVelocity`.
- `RunHud`: tier, countdown and progress bar during a run; run messages through the pickup toast.
- `RunRewards`, `RunChest` and `RunExit`: clear XP on the boss kill (30 Minor kills at the tier, +25% deathless), a chest dropping 3 items (+1 deathless) and an exit that ends the run and collects leftovers. RunChestLoot table.
- Progression Lab Runs tab: settings, rewards preview at a tier and live run controls. Alt+P starts the next tier or takes the exit of a cleared run.
- Setup XP and Setup Runs (Dungeon scene copied from EncounterTest, Boss tier layer, boss list, chest table).

### Changed
- Player base max health 100 (was 2600); enemy melee damage 10 (was 80); Rifleman bullets 5 (was 10), Pistoler 7 (was 14).
- Clearing a run no longer ends it; the run ends when the player takes the exit.
- Run teleports place the player's feet on the floor and drop momentum.

### Fixed
- Corpses re-applied their definition on a tier change and got their shields back.
- Pooled enemies refilled health before applying their new definition, spawning below full for their rank.
- Bosses spawning off the NavMesh move to the nearest point near the room centre, with a warning.

## [0.0.19] - 2026-11-25 to 2026-11-27

Item level, tier scaling and affixes.

### Added
- `ItemScalingSO` (+6% weapon damage per item level, cap 100); item level and item XP on weapon and armor instances; item level on tiles and the detail panel; Alt+Ctrl+[ / ] change the held weapon's item level (Shift for 10).
- `Tier` and `TierScalingSO` (+8% enemy health and damage per tier); `tier_damage` stat and a Tier layer in the enemy damage formula; live enemies rescale on tier change; Alt+Ctrl+PageUp / PageDown change the tier (Shift for 10).
- Loot table tier: drops roll item level tier - 2 to tier, rarer drops toward the top; tier 0 follows the current tier.
- `AffixSO` and `AffixLibrarySO`: stat lines with values by rarity or item level, eligibility by weapon type, archetype or armor slot, roll weights and greater rolls. Stat, Damage, Element and Defense groups roll into their own slots by rarity; item level affixes ramp to x10 at level 100; Mythic definitions use fixed affixes.
- Weapon affixes (11 stat lines plus weapon, precision, crit chance and crit damage) and armor affixes (mobility, handling, reload, defense, resistances, per-type and global damage, crit, element damage).
- Affixes in the weapon stat preview (Affixes layer) and detail panel (Stats, Damage, Element and Defense groups with Greater tags).
- Affix Library window: edit affixes and roll settings, text import with round-trip, roll simulation, best roll per archetype and armor slot against stat caps.
- Progression Lab: item and tier curves, tier by item level time-to-kill grid, enemy preview at a tier and rank, loot simulation, play-mode tier and item level controls.
- Global Damage armor affix; vault search matches affix names; vault sort by item level; armor piece filter.
- Setup Item Level, Setup Tier Scaling and Setup Affixes.

### Changed
- Weapon Barrel and Magazine columns and armor Stat columns removed; those bonuses roll as affixes (weapons seven perk columns, armor six). Ophidian Grip and Chunker Plating stay as unique armor intrinsics.
- `global_damage` is a percent Pool stat feeding every bound weapon's weapon_damage additive pool (was a ScaledBase player stat).
- Attributes no longer feed weapon stats (handling, ADS, range, aim assist, stability, recoil, magazine, reload, pellet spread); stagger and character feeds stay.
- Inventory tiles stack name and item level at the bottom; the monogram centres between the rarity tag and the name.

### Removed
- Weapon and armor stat perks, their pools and the pools left empty by the migration.
- One-time affix migration and setup menus.

## [0.0.18] - 2026-11-22 to 2026-11-24

Attributes and the damage formula.

### Added
- `AttributeSO` and `AttributeLibrarySO`: six attributes (Might, Precision, Finesse, Focus, Grit, Fortune) as player stats with element and archetype links and per-point feeds as live derived modifiers.
- `PlayerAttributes`; Alt+Ctrl+6-0 select, add, remove, reset and dump attributes; Attributes group on the Character tab and an Attributes layer in the weapon stat preview and detail bars.
- Derived modifiers can read a stat from another container (`StatModifier.SourceContainer`).
- `DamageFormulaSO`: ordered damage layers with Direct, Tick and Chain masks, one asset for the player and one for enemies; stat layers read any attacker, source or target stat.
- Element damage stats per damage type (base 1) and an Element Damage layer; Element Damage group on the Character tab.
- Damage Formula Editor: both formulas side by side, reorderable layers, differences tinted, warnings and a hit preview that writes out the formula.
- Setup Attributes and Setup Damage Formula, sharing a `BootstrapScenes` helper that updates every StatBootstrap scene.
- Unity Smart Merge rules for scenes, prefabs and assets.

### Changed
- The damage chain is data: damage and status tick effects apply the resolver's formula, falling back to the default.
- Hit-condition bonuses sum in one bucket with an optional multiplicative flag; status ticks take the condition layer.

### Fixed
- Stat versions are global stamps with an effective version over derived chains, fixing stale values through multi-step derivations.

## [0.0.17] - 2026-11-20 to 2026-11-22

Status and shield VFX for every element, enemies composed from archetype plus layers, and the effects gallery.

### Added
- Status auras that scale with stacks (`auraScalesWithStacks`, `auraFullAtStacks`) and emit from baked skin points, hull points or the prefab shape (`auraEmitFrom`); `BodySurfacePoints` and Bake Body Surface Points (128 two-bone skin points per enemy and player body).
- `AuraShareCurve` per aura particle system: start share, power, floor and own-shape emission.
- `StatusOverlay` shader (Rim, Creep, Crack, Arc, Burn, Toxic and Drag modes) and component: up to 3 layered body overlays per enemy, strongest first, easing to the stack share over 0.2 s.
- `StatusSO` overlay material and stack scaling, `fadeOutTime` (visuals stutter out over the final seconds), `stackCurve` for high-cap statuses, `endVfxOnConvertOnly`, `previewStacks`.
- Frost: frost creep and ChillMist for Chill; ice coat and FreezeShatter for Freeze.
- Shock: electric veins, `SkinArcs` with spark streaks, ConductiveSparks and ConductiveDischarge for Conductive.
- Fire: heat tongues, scorch and embers overlay; BurnFlames and BurnOut for Burn.
- Toxic: filling veins, travelling pulse and wet blotches; PoisonOoze and PoisonGasPuff for Poison.
- Ballistic: dusty cracks and FractureGrit for Fracture; BreakRockBurst on conversion; glowing crack network, BreakCrumble and BreakDustPuff for Break.
- Slow: Drag overlay and SlowDrag (sinking motes, pulsing ground ring).
- Build Status VFX tool: overlay materials, generated textures (FlameLick, Bubble, Ring), prefabs and wiring for every status.
- Enemy shield VFX: `ShieldVisual` (ellipsoid fit, stutter-in rise, hit pulse and surface hit, random low-shield drop-outs, swell-and-shatter break), `ShieldShell`, `ShieldRim` shader; Build Shield VFX tool; Ballistic, Ice and Shock shields; `EnemyShield` Raised and Broken events.
- Ballistic and Shock shield break blasts; `DeathBlastSO.overrideColor` (Ballistic break in the shield rim amber).
- `EnemySpawnDef`: a preset variant or an archetype plus extra modifier layers, composed at spawn.
- Per-rank names on archetypes (Major, Elite, Miniboss; Miniboss also covers Boss).
- Element layers (Fire, Frost, Toxic, Shock, Ballistic) carrying element, glow look, own resist and elemental melee; one Volatile and one Pool trait layer.
- Death effects can take the enemy's element (type, colour and status); `DamageTypeSO.status` names each element's default status.
- Enemy effects gallery (Play mode): one row per status and body, one enemy per sampled stack level; triggers for fire, blast, arc, convert and kill; Gallery Window with element, weapon, status, body, kill explosion, archetype, rank and layer picks, loop, time scale and pause.
- Gallery layer modes: Combine (one element and one shield per row), Separate, All Together; Plain Row toggle.
- Freeze UI Fonts tool: static TextMeshPro atlases for the UI and damage number fonts.

### Changed
- Enemies are archetype plus rank, element and trait layers everywhere: squads, scene spawners, the Enemy Squads window, SpawnTestProbe and the Perk Lab simulation. Rank is a tier layer (`EnemyTierLayers`).
- `EnemySpawner` keeps one pool per body prefab and sets the definition before the instance comes alive; the old variant and archetype spawn calls wrap `EnemySpawnDef`.
- Shield layers carry a shield only, no behaviour.
- Chill, Freeze, Conductive, Burn and Poison use the custom VFX in place of the borrowed wind and water auras.
- Gallery enemies have x1000 max health so max-stack ticks cannot kill them; the gallery scene has a NavMesh and the GOAP manager.

### Fixed
- Ice shield hit duplicated the Earth hit; it now has its own ice shard hit.

### Removed
- 57 baked per-combo variant assets and the Enemy Workshop variant matrix (hand-made variants remain for unique enemies).
- Combined layers Shielded, Volatile, Frigid and Hazardous, and the per-element blasts and pools they used.

## [0.0.16] - 2026-11-19 to 2026-11-20

Perk tools, and the perk bugs they found.

### Added
- Perk Audit window: read-only scan of every perk, pool, weapon and armor piece for bad data, triggers that cannot fire, buffs that never end, wrong stat targets, failing descriptions, unrollable perks, duplicate ids and same-name families; errors on any intrinsic identical to another perk.
- Perk Lab window. Forge: build a weapon or armor piece with a chosen rarity and perk per column, randomize, give to carried or vault. Bench: fire real hits, kills, precision, chain, shots and damage taken through the held weapon's resolver, with a live readout.
- Perk Lab simulated enemy: two hidden stripped copies of a chosen enemy, revived after kills.
- Perk Lab Sweep: mounts each weapon and armor perk alone, runs a scenario from its own settings and reports PASS, FAIL or SKIP, with simulated swaps, saved verdicts, filters and per-row reruns.
- Backlash (Shotgun Traits): taking damage raises damage by 20% for 3 s.

### Changed
- Every intrinsic is unique: Heavy sidearm and Pump shotgun intrinsics also hit enemies within 3 m and 2 m; Single Slug needs 2 precision hits in 2 s; Lever triggers every second landed shot; Auto shotgun on 4 landed shots within 1 s; Spraying SMG spreads within 3 m with an extra stack; Rapid Auto Rifle bonus raised to +25%; Hum every 12 hits, Drift every 5, Feedback on chain kills for 2 rounds, Bulldoze +0.75 stagger stacking twice for 3 s.
- Armor perks Fast Hands renamed Quickhand and Fleet renamed Fleetfoot (ids unchanged).
- `StatusReceiver` lifts each pool's stat change when clearing on spawn and disable.
- Pool stats with their own minimum clamp to it; Damage Taken minimum is -0.9.
- Shotguns Pumper90 and Slugger120 renamed Pumper and Slugger.

### Fixed
- DamageTaken never reached weapon perks; `PerkRuntime.Listen` no longer filters it by weapon, and `PlayerHurtbox` finds the bus in its parents.
- ShotFired and DryFire were never published, so shot-counting perks (Spin Up, Settle In, Drumroll, Run Hot, Bracing) never counted and next-shot charges were never spent.
- Armor damage reductions (Tough, Iron Skin, Last Stand) did nothing because Damage Taken floored at 0.
- Plague Burst explosion dealt Fire damage, so it never rolled on Toxic weapons.

## [0.0.15] - 2026-11-17 to 2026-11-18

Weapon family passes, damage type identities and elemental weapons.

### Added
- Perk types: Hit Condition (bonus damage within or beyond a distance, by target health, vs debuffed targets, on precision hits or vs specific statuses), Mag Refill, Armed Buff, Status On Trigger; Triggered Buff charges.
- `HitContext.ConditionMultiplier`, applied after crit and reset with crit at the top of every resolution.
- Damage type identities: Ballistic direct hits +10% damage and +0.1 precision multiplier; Frost Chill converting to Freeze (root 1.5 s) at 5 stacks; Shock Conductive (30% of each direct hit arcs to the 2 nearest enemies); Toxic Poison lowering Toxic resist per stack.
- Ballistic Fracture (+3% damage taken per stack, 5 max) converting to Break (stagger, knockback, +25% damage taken).
- `StatusSO` looping aura, end effect, conversion at a stack count, and control fields (stun, stagger, heavy stagger, knockback) applied through `IStatusControl`; `EnemyMover.Push`.
- `ElementStatusSO` and `ConductiveStatusSO`; `VfxPool`, `VfxTint`, `ArcVfx` chain arcs; hit, blast and arc VFX slots on `DamageTypeSO`.
- `RoundSO` (mesh, tint, scale, element glow shell, streak, muzzle clearance) on archetypes with a weapon override; rounds 9mm, 5.56mm, slug and pellet; `IRoundSource` for player and enemy guns.
- Element tracers for hitscan and projectiles, `ElementTrail` particle trails (Embers, Mist, Sparks, Drips), impacts facing the surface.
- Damage type icons across the UI and in inline text; nested keyword popups.
- Archetype intrinsic perks (`WeaponArchetypeSO.intrinsicPerks`), resolved before the weapon's own.
- Element column (Uncommon and up) choosing its pool by the weapon's damage type (`PerkColumn.byElement`); Fire, Frost, Shock, Toxic and Ballistic Traits pools. Weapons now have nine columns and roll 2 / 4 / 5 / 6 / 7 traits from Common to Mythic.
- SMG pass: Rapid, Spraying and Tactical identities, intrinsics Spin Up, Settle In and Clean Cut, SMG barrels and traits.
- Rifle pass: Rapid Auto, Dueling Burst and Precision Semi identities, intrinsics Drumroll, Full Burst and Longshot, rifle barrels and traits.
- Sidearm pass: 8 archetypes (Heavy, Light, Bursting, Double-Tap, Machine Pistol, Revolver, Precision, Scatter), a 2-round 300 RPM burst, Sidearm Traits and Sidearm All Traits.
- Shotgun pass: 8 archetypes (Aggressive Pump, Rapid Semi, Single Slug, Double Barrel, Auto, Lever Action, Burst, Heavy Slug), Tight Choke and Long Choke, Pellet_Tight delivery, Shotgun Traits and Shotgun All Traits.
- Fire, Frost, Shock and Toxic named weapons for every archetype (88 elemental weapons, 110 named weapons in all), each with its own elemental intrinsic; Ballistic weapons get Fracture intrinsics.

### Changed
- Damage types renamed for display: Ballistic, Fire, Frost, Shock, Toxic (asset names and ids unchanged).
- Perk rolls skip perks whose element does not match the weapon's damage type.
- Old Elemental pool removed from the trait pools; Volatile renamed Flashover, Toxic renamed Tainted Rounds.
- Shared perk retunes toward looter-strong values (Range, Quick Reload, Light Frame, Kill Ramp, Full Charge, Kill Mobility).
- Plinking Sidearm renamed Light Sidearm and made semi-automatic.
- Enemy ranged attacks take their round, and their element unless overridden, from the held gun.
- Loadout cards show intrinsics as the first chip; chips cap at two rows.

### Fixed
- Ballistic rock hit materials rendered magenta (converted to URP Lit).

## [0.0.14] - 2026-11-16

Inventory UI overhaul, generated descriptions and weapon recoil.

### Added
- Cut-corner loot-card style: rarity wash and top band, solid Mythic border, `UIGradient`; title and number font slots; Cinzel and Redaction fonts.
- Generated descriptions for every perk type, status, hit effect and enemy modifier, variant, shield, death effect and affix (`Describer`, `IDescribable`), with a custom template option.
- `KeywordSO` and `KeywordLibrarySO`: keyword links in text with hover popups and click-to-pin.
- Compare toggle (off by default) for weapons and armor in the detail panel; live weapon damage beside percent values.
- `SlideLayout`: tiles slide to new positions and fade in and out; sticky detail panel; carried items in per-slot sections.
- Tab keys (Q/E, LB/RB), Compare key, keyboard and gamepad focus navigation, perk chip tooltips, compact filter bar.
- Drag and drop between carried, vault and slot cards; Character tab build summary (elements, keywords, perks grouped by trigger).
- Collapsible carried sections with pins; Inventory Layout window; tintable rank icons.
- Weapon recoil: per-shot look kick following an authored or seeded archetype pattern, pull-down compensation, recentring, Stability and Recoil Direction stats, viewmodel spring kick, recoil pattern editor with a spray preview.

### Changed
- Panels refresh in place in Play mode; clicking a carried item equips it into the selected, carried or first allowed slot.
- Vault click selects; double-click or Store moves.
- Carried cap per slot raised from 9 to 10.
- Arms and gun fire clips are per-viewmodel toggles; the arms fire clip is off by default.

### Fixed
- Carried and vault grids stacking into one column.

## [0.0.13] - 2026-11-10 to 2026-11-16

Enemy AI rebuild, ranged enemies, squads and encounter rooms.

### Added
- GOAP rebuild: `EnemyPerception`, `EnemyMover` (sole NavMeshAgent owner), `EnemyBrain` requesting kill, search and idle goals together so the planner chooses; code-built capabilities and agent types (`EnemyAgentTypes`); `AITargets` in place of tag lookups.
- `EnemyBehaviourProfileSO`: capabilities and tuning per archetype, overridable by modifiers.
- Attack tokens: 5 melee per target with waiting enemies circling at hold distance; a separate, unlimited ranged pool.
- Kamikaze capability; shield cover capability with an automatic cover finder and reservations.
- Ranged enemies: `EnemyRangedAttack` (projectile or hitscan bursts with aim settle, leading, tracking, scatter, reload), `PositionScorer` firing points, `EnemyWeaponModel` holding a gun by its grip, ranged stats, Rifleman and Pistoler.
- Combat cover with half and full cover, peeking, reloading behind cover; strafing and suppressing fire; dodges on hit or danger.
- Per-rank tactics on behaviour profiles; Minor, Major, Elite, Miniboss and shielded variants of the ranged enemies.
- `EnemySquad` and `EnemySquadSO`: shared contact, leader, flanker and suppressor roles, leader-loss morale, leash to the squad anchor; Enemy Squads window (`EnemySquadSetup`).
- Encounters: `Encounter`, `EncounterWave`, `SpawnDoor`, `EncounterRoomSettingsSO`, procedural `EncounterRoomGenerator`, runtime NavMesh rebuild, Encounter Rooms window.
- Enemy hit reactions: procedural kick, stagger meter with light and heavy staggers, hit clips by stance, `HitReactionProfileSO`, `stagger_power` weapon stat, `HitReport` and `CombatantHealth.Damaged`.
- `EnemyAIDebugOverlay` (Alt + =).
- Rifleman on the third-person body rig; shared third-person grip, aim and IK code for the player and enemies; `EnemyShooterAnimator` for strafe blends, crouch and aim.
- `GunModel` TP Hold mode (Auto, TwoHand, OneHand) and TP Left Hand IK toggle; grip tool (`GunGripTool`, Gun Grip Points window) palm preview, Flip Palm and Snap To Clip Hand.

### Changed
- Editor tools moved from Tools/ to a top-level FPS0 menu with grouped submenus, tool classes renamed (EnemyShooterSetup to RangedEnemySetup, EnemyAttackAnimatorSetup to MeleeAttackAnimatorSetup, EncounterSetup to EncounterRoomSetup, TPGripTool to GunGripTool, TPBodySetup to TPBodyAnimatorSetup, EnemyHitboxMeshFit to EnemyHitboxSetup).
- Closed spawn doors carve the NavMesh; enemies stay inside the encounter zone; squad leash off inside encounters.
- Only the enemy under the crosshair gains aimed-at defensiveness; cover and eye heights scale with enemy size.
- Rifle locomotion and pistol clip avatars rebuilt from the Ch15 T-pose; grip points refitted.

### Fixed
- Enemy shots stopped on the player's CharacterController instead of reaching its hitboxes.
- Enemies froze mid-move when the destination was dropped or the magazine ran dry.
- A behaviour profile from a shield or volatile modifier turned ranged enemies melee.

### Removed
- `AgentBrain`, the old mover, `EnemyMemory`, `GoapRuntimeInit`, the capability generator and the GOAP Capability Builder (replaced by code-built capabilities).
- The aimed-at dodge.

## [0.0.12] - 2026-11-07 to 2026-11-10

Enemy definitions, zones, ranks, health bars, death effects and shields.

### Added
- README; GOAP 3.1.1 installed from GitHub through the package manifest.
- Enemy data model: `EnemyArchetypeSO`, `EnemyModifierSO`, `EnemyVariantSO`, `EnemyAffixSO`, `EnemyDefinitionApplier` applying stats, melee, loot, look and affixes each spawn.
- `FPS0/EnemyLit` shader (URP Lit copy) with zone mask recolour and emission; `EnemyLook`; enemy masks per model.
- Variant, modifier and archetype inspectors with a 3D preview, final stats and setup warnings; Enemy Gallery scene.
- Per-variant spawner pools with prewarm counts.
- Enemy ranks (Minor, Major, Elite, Miniboss, Boss) and Major and Miniboss tier modifiers.
- `EnemyHealthBars`: pooled overhead bars with rank icon, name, scaling ticks, damage and heal chips and a shield layer; Add Enemy Health Bars tool.
- Death effects: `DeathBlastSO` and `DeathHazardSO`; shared hazard pools; `PoolPerkSO`; Fire, Toxic and Frost Pool perks.
- `DamageTypeSO` colour; `VfxTint`.
- Element modifiers with affinities, elemental melee and looks; `TimedSlow`.
- `EnemyShieldSO` and `EnemyShield`: absorbs before health, overflows on break, recharges after a pause, break blast on a matching element; `IDamageAbsorber`.
- Enemy Workshop window: browse, generate missing variants, clean up.
- SpawnTestProbe rank keys and on-screen overlay.

### Changed
- `WeaponZoneSetSO` and `WeaponShaderSO` renamed `ZoneSetSO` and `ZoneShaderSO` and moved to Combat.Zones; Weapon Zone Editor renamed Zone Editor and works on any model, every material's mask at once.
- Burn and poison statuses no longer explode on kill by default.
- .gitignore rewritten; generated project files untracked.

### Fixed
- Area targeting missed enemies (each hitbox now checked against the area).

### Removed
- Unused packages (collab-proxy, visualscripting, ide.rider, package-validation-suite, test-framework.performance, multiplayer.center); a committed zip and Retired Scripts.

## [0.0.11] - 2026-11-02 to 2026-11-07

Third-person body, player hitboxes, enemy rework and ragdolls, unified input, inventory screen, rarity, loot and vault.

### Added
- Third-person body (Mixamo Ch15, pistol and rifle locomotion packs, legs mask) with `PlayerPresentation` snapshotting movement, crouch, aim and pitch and relaying held-weapon events; `ThirdPersonBodyAnimator`; `BodyVisibility` (shadows-only body and a legs-only mesh in first person); `FirstPersonLegsOffset` drawing the legs back through proxy bones.
- `ThirdPersonWeapon`: world gun on the right hand, left-hand IK, spine aim correction with Hip Aim Weight, fire raise to the shoulder, kick, procedural magazine and shell reloads, equip and stow lowering.
- Third-person grip points, scale and barrel axis on `GunModel`; `WeaponViewmodelSO.thirdPersonController`; TP Body Setup, TP Grip Tool and Mixamo Clip Setup editor tools.
- `PlayerHitbox` per-bone hitboxes on the third-person body; Player Hitbox Setup and Enemy Hitbox Mesh Fit tools sharing `HitboxHullCutter` (per-bone convex hulls under the face limit, separate hand and foot hulls).
- Hitscan and projectile hits on the player, routed through `PlayerHurtbox` with the hitbox's body part; part-aware `PlayerHurtbox.TakeDamage`.
- Brain-owned enemy perception: view cone, 10 m sense radius, line of sight to any player collider; engage on any health drop and on gunfire heard within 80 m (`AINoise`, `PlayerGunfireNoise`); Relentless engagement with a lose-sight grace and search fallback.
- `SurroundRing` tuning: direct rush to contact range led by player velocity, settled-enemy avoidance priority, flanking into the nearest open gap when blocked.
- Melee lunge per move (distance, strike distance, frame window, tracking or committed, wind-up move speed); Reach hit mode (distance and front cone) as the default; clear-line check against other enemies' body blockers.
- BodyBlocker layer with enemy blocker capsules and a player `NavMeshObstacle`.
- `EnemyRagdoll`: ragdoll death with persistent corpses (cap 50, optional lifetime, sink and return to pool), hull corpses, pushes from the killing shot, shots into corpses and on-kill blasts.
- `PlayerInputRouter`: one `PlayerInputs` instance, UI-mode locks with cursor and UI module, binding override save and load; Reload, Swap, Slot1-3, Menu map (Inventory on Tab / View) and a Debug map holding every debug key.
- Inventory screen: loadout tab, carried grid, item detail with layered stat bars and perk columns, character tab with stat sheet, armor, active perks and health; `StatTooltip` breakdown with hover and click-to-pin; Build Inventory Screen tool.
- UI framework: `UIStyleSO`, `UIKit`, `UITile`, `StatSheetSO` (value formats Plain, Bonus, Multiplier, Both), `WeaponStatPreview`, `StatContainer.GetBreakdown`, `IStatSourceLabel`, `StatDefinitionSO.lowerIsBetter`.
- `WeaponTypeSO.inventorySlot` with a per-weapon override; carried weapon cap per slot.
- Item Batch tool (armor, weapons and archetypes from text lines, any-field keys, `from=` copying) and Trait Perk Batch tool; Perk Pool Batch `min=` column rarity.
- Rarity per item instance (Common, Uncommon, Rare, Legendary, Mythic) with `PerkColumn.minRarity`, rarity-picked perk tiers, hand-made Mythic items and rarity colours in the UI.
- Item drops: `LootTableSO`, `RarityWeights` (default 50/30/14/5/1), `ItemDrop` walk-over pickups coloured by rarity, `EnemyLootDropper`, `PlayerVault`, Setup Item Drops tool and a debug drop key.
- Vault tab with store, hold-to-delete (longer from Legendary up), filters, sorting and search.
- `PickupToast` HUD rows for picked-up items.
- Six archetypes (Rapid Auto Rifle, Precision Semi Rifle, Rapid Semi Shotgun, Heavy Sidearm, Tactical SMG, Rapid SMG) and launch weapons Rattler, Marksman, Scatter, Thumper, Cutter, Buzzer.
- Armor stat perks, 24 armor trait perks, per-slot armor pools and 16 generic armor pieces; a sixth trait column at Mythic.
- `StartingLoadoutSO` Randomize with weapon and armor pools and rarity weights.
- `precision_damage` weapon stat: `WeaponArchetypeSO.precisionMultiplier`, `WeaponSO.precisionDelta`, `IPrecisionSource`; applied to direct head hits.
- ADS Nudge and ADS Tilt on `WeaponViewmodelSO`; Debug Center Dot.
- `BurstFireBehavior.Cut`.

### Changed
- Enemy brain states simplified to Wander, Engaged and Search; goals requested only on state change; `PlayerVisible` driven by the brain.
- Enemy x Player collisions off; shots and magnetism line of sight ignore body blockers.
- Enemy hitboxes are mesh-fit hulls; old shapes kept for the ragdoll; enemy head multipliers set to 1.0.
- Enemy melee routes to the closest player hitbox and keeps chasing through the wind-up; NavMeshAgent steering retuned.
- Movement, aim, crouch, fire controller and loadout read input through the router; serialized key fields removed; gamepad sprint and crouch on stick press.
- Debug keys moved off the F row to an Alt layer; falloff HUD on 0.
- Perk rolls never repeat a family on one item; a column with nothing left stays empty.
- Weapons renamed to one family name per archetype (Dueler, Plinker, Burster, Pumper, Slugger, Sprayer); ids unchanged.
- Existing archetypes given authored range, aim assist and falloff; Bursting and Plinking Sidearm handling raised.
- UI text shrinks and wraps to fit; taller uniform loadout cards with a perk chip grid.
- Arms aim breathing and aim walk use the aim pose; sights aligned per viewmodel.
- Sprint, sprint-out or swap cuts an in-progress burst.
- Spelling: "armour" to "armor" in code, comments and UI text.

### Fixed
- ADS held back while a crouch or stand blend played.
- Enemies freezing beside the player when GOAP switched to Attack with the target in range.
- Agent event handlers stacking on every respawn.
- Third-person startup race that hid the gun and left the arm lowered.
- Aggressive Pump Shotgun display name spelling.

### Removed
- `DefenseDebuffTest`, `ChainTestProbe` and the unused `InputSystem_Actions` asset.
- Surround slot assignment (replaced by the direct rush).

---

## [0.0.10] - 2026-10-17 to 2026-10-31

Inventory, armor, perks, player HUD, enemy melee and weapon skins.

### Added
- Per-weapon viewmodel material swaps (`MaterialSwap`, `WeaponSO.viewmodelSkin`), applied to spawned gun renderers.
- `WeaponZones` shader: URP lit, id zone mask with per-zone recolour, brightness, metallic, smoothness and emission.
- `WeaponZoneSetSO` (shared zone convention, stable ids, max 16) and `WeaponShaderSO` (per-zone look preset applied by property block); `WeaponSO.defaultShader`.
- Weapon Zone Editor: click UV islands to assign zones, hover outline, live preview, undo, mask load/save, preset preview, legacy RGBA conversion. `WeaponShaderSOEditor` with zone dropdown and duplicate warning.
- Inventory: `WeaponInstance`, `AmmoPoolSO`, `LoadoutSlotMask`, `StartingLoadoutSO`; `PlayerInventory` (carried weapons with a cap, shared ammo pools); `PlayerLoadout` (three weapon slots, slot rules, locks).
- Per-weapon slot override on `WeaponSO`; optional `ammoPool` on `WeaponArchetypeSO`; `WeaponDamageSource.Initialize` for pre-Awake instance injection.
- `AmmoPickup` routes to a shared pool or the held weapon, with Rounds / Magazines units and `consumeWhenUnused`.
- Armor: `ArmorSlotSO`, `ArmorSO`, `ArmorInstance`; armor slots on `PlayerLoadout` with equip, clear, locks and `ArmorSlotChanged`; carried armor with a per-slot cap; starting armor; Head, Arms, Chest, Legs and Trinket slot assets.
- `ModifierGrant` and `LoadoutModifierApplier`: one registration point for `InLoadout` / `InHands` modifiers on the player and loadout weapons.
- Perk system: `PerkSO` / `PerkRuntime` with listen scope, per-item state, timers and modifier grants; `PerkClock`; `WeaponPerks` and `ArmorPerks` hosts.
- Perk types: Stat, Effect, `TriggeredBuff`, `PrecisionRefund`, `HolsterReload`, `SwapSynergy`, `MagScaled`, `HealOnKill` and `LowHealth`.
- Perk columns, intrinsic perks and curated rolls on `WeaponSO` and `ArmorSO`; nested `PerkPoolSO`; default columns on `WeaponTypeSO` and `ArmorSlotSO`; roll mode on `StartingLoadoutSO`.
- Armor stat perks (Tough, Bounding, Steady Hands, Fast Hands) and pools (Survival, Mobility, Handling, Armor Traits, Defensive).
- `WeaponDamageSource.AddEffect` / `RemoveEffect`; `WeaponAmmo.AddToMagazine` / `RefillInstant`.
- Multi-source kill credit: each status entry records its applying source, and every live source gets a Kill.
- Stat Perk, Effect Perk and Perk Pool batch editor windows with tiers, folder rules, excludes and live validation.
- `CombatantHealth.HealthChanged`; `StatContainer.DebugDescribe`; debug keys for loadout, armor (Shift/Ctrl+F1-F5), perk reroll (F8), health (F9) and stat dumps (F10).
- `HealthBar`: fill over a delayed chip, segment and major ticks snapped to screen pixels, current/max text, low-health pulse, floating hit and heal numbers.
- `PerkTracker`: code-built tiles with stacks, timers and counters; stowed-weapon perks dimmed. `PerkStatus`, `PerkRuntime.AnyStatusChanged`, and icon and short name on `PerkSO`.
- Enemy melee (`EnemyMeleeAttack`): weighted moves with per-move clip frames, damage multiplier and hit parts; overlap from the enemy's own hitboxes during damage frames; one hit per swing; cooldown after recovery.
- `EnemyAttackStatKeys` (`attack_damage`, `attack_range`, `attack_cooldown`, `attack_speed`).
- `PlayerHurtbox` and the `DamageTaken` event; `playFeedback` toggle on `WeaponHitResolver`.
- GOAP `PlayerInAttackRange` key and sensor, and `AttackAction`.
- `DamageIndicatorRing` and `CameraBump`.
- Enemy Attack Animator Setup tool; alien zombie `Attack_0` state and parameters.
- GOAP Capability Builder: text authoring, validation before write, Create Missing, Add `GoapIds`.

### Changed
- `WeaponTypeSO.slotCategory` replaced with `allowedSlots`.
- `WeaponLoadout` spawns weapons from a runtime prefab per owned instance, caches and deactivates removed weapons, and stows then equips when the held slot is replaced.
- `WeaponAmmo` magazine backed by the instance; reserves by the instance or a shared pool.
- `WeaponHitResolver` falls back to runtime lookups for its hitmarker and audio references.
- Scene-placed player weapons replaced with the `WeaponRuntime` prefab and a `StartingLoadout` asset.
- Player max health change mode set to Proportional.
- `ModifierEntry` moved to the loadout namespace and shared with perks; `SetValue` and single-grant Remove on the applier.
- `WeaponSO.riderEffects` deprecated; riders moved to intrinsic Effect Perks.
- Armor bonuses moved to intrinsic Stat Perks; armor pieces inherit their slot's default columns.
- Zone masks moved from RGBA to id masks; pistol, rifle, SMG and shotgun base materials switched to `WeaponZones`; a shader preset assigned on every weapon.
- `ChaseAction` targets attack range; `AgentMoveBehaviour` holds position while swinging.
- Some rifle animations set to loop.
- HUD canvas set to Pixel Perfect.

### Fixed
- Nested stat resolves shared one scratch list, adding a derived source's modifiers to the dependent stat (`ads_time` resolved to 26.4s with handling modifiers).
- Health bar ticks sat off the fill under the default slider layout.

### Removed
- `UVIslandFinder` (superseded by the Weapon Zone Editor).
- `ArmorSO.modifiers` and the applier's armor registration path.

---

## [0.0.9] - 2026-10-17

Range, aim assist and status-transfer hardening.

### Added
- **Range stat** (`range`, 0-100) mapping into a per-archetype falloff start band; `rangeDelta` on `WeaponSO`.
- **Archetype falloff**: start band, end multiplier, damage floor, hip multiplier (can exceed 1) and an optional drop curve.
- **`ShotInfo`** carries the fire-time origin and ADS blend, so falloff reads where and how the shot was fired.
- **`IRangeFalloffSource`**: falloff applies to direct-hit base damage only; riders, splash and chains stay full value.
- **`WeaponFalloff`**: shared falloff math used by both runtime and debug tools.
- **`FalloffTestRange`**: an edit-previewable lane of dummies placed around the held weapon's band (reference, hip/ADS start, mid-drop, end, past end), with floor markers, distance labels and an F3 HUD comparing expected and actual damage.
- **Aim assist stat** (`aim_assist`, 0-100) mapping into a per-archetype magnetism cone band; `aimAssistDelta` on `WeaponSO`.
- **Archetype aim assist**: ADS cone band, hip multiplier, and reach as a multiple of falloff end.
- **Fire-time bullet magnetism** in `WeaponFireController`: near-misses bend toward the hitbox point nearest the ray, with a line-of-sight check; skipped when the ray already hits.
- **Hard 256-entry safety cap** for statuses left at `maxEntries` 0, with a one-time warning naming the status.

### Changed
- Pellet patterns recentre on the magnetised direction.
- Status import is batched per status: append all, trim to cap once in a single order-preserving pass, sync the stat modifier once.
- Status export is capped to the receiving pool's cap, keeping the strongest entries.
- `[Transfer]` logging moved behind `StatusLog` (compiled out without `STATUS_DEBUG`).
- Falloff tuned for sidearm, rifle, buckshot and slug archetypes.

### Fixed
- Runaway status transfer: per-entry eviction during import was O(n^2), and uncapped pools could grow exponentially through chained on-kill transfers (about two million entries on one victim, freezing the editor).

---

## [0.0.8] - 2026-09-28 to 2026-10-07

PSX viewmodel, ADS, crouch, weapon families and pellet delivery.

### Added
- **PSX Weapons pack** (Kuptchi) imported and configured: point filtering, no compression, mipmaps off; per-weapon and arms materials with the projectile slot remapped; Generic avatars for arms and guns, with animation FBXs copying from the matching avatar; static props (mags, shells, bullets) set to no rig.
- **`RetroWeaponClipRenamer`**: editor postprocessor renaming the pack's Blender-exported "Scene" clips to their FBX file name, scoped to the pack folder.
- **Uzi first-person model** imported with textures mapped. Credit: "UZI | First Person Animations (2026 Remake)" (https://skfb.ly/pN8EM) by 1Matzh, licensed under CC BY 4.0 (http://creativecommons.org/licenses/by/4.0/).
- **Viewmodel animation**: `AC_Arms_Base` (locomotion and action layers) and `AC_Gun_Base` controllers, with arms and gun override controllers per weapon (pistol, rifle, SMG, shotgun); viewmodel prefab with the arms offset aligned to the camera bone.
- **`ViewmodelRig`**: one shared arms rig, hand socket and base clip roles.
- **`WeaponViewmodelSO`**: per-weapon arms controller and gun prefab.
- **`GunModel`**: muzzle and sight transforms on each gun prefab; the muzzle is injected at spawn.
- **Per-shell reload** (`ReloadStyle.PerShell`): loads one shell per step, interruptible by the trigger, with a handling-based ready time.
- **ADS** (`PlayerAim`): stat-driven `ads_time` (derived from handling) and `ads_zoom` magnification; tan-space FOV zoom; FOV-matched sensitivity; move-speed penalty; suppressed while swapping, sprinting or reloading; pressing aim cancels a sprint.
- **Aim pose driven by ADS progress**: AimRaise state's Motion Time follows `AimProgress`, so tapping aim is as responsive as holding it.
- **Sight alignment**: sight offset measured from the aim pose, so sights land on screen centre at full ADS.
- **`ads_time` / `ads_zoom` stats**, archetype ADS fields and `adsZoomDelta` on `WeaponSO`.
- **`GameSettingsSO`**: FOV and FOV axis, viewmodel FOV, hip/ADS sensitivity modes, and hold/toggle/hybrid input modes.
- **Viewmodel layer and URP overlay camera**: no wall clipping and a fixed viewmodel FOV.
- **`ReticleCanvas`** (screen space, camera) so the gun draws over hitmarkers.
- **Crouch** (`PlayerCrouch`): shrinks the controller from the top, lowers the camera, applies a move-speed modifier, blocks sprint and refuses to stand under geometry; crouch arms states driven by the `Crouching` parameter; Aim and Crouch input actions.
- **Weapon families on the shared rig**:
  - Plinker 300 sidearm rebuilt on a fresh logic object (damage source, ammo, fire controller, animator, hit resolver, event bridge).
  - SMG type, spraying archetype, Sprayer 600 test weapon.
  - Rifle type, burst archetype, Dueler 390 test weapon.
  - Shotgun type, slug archetype, Slugger 120 test weapon (per-shell reload).
  - Gun prefabs with magazine meshes parented to their Magazine bones; viewmodel SOs, logic objects and loadout slots for each.
- **Pellet delivery** (`PelletDeliverySO` / `PelletDelivery`): wraps any delivery and fires N pellets in a fixed authored pattern scaled by the new `pellet_spread` stat; buckshot archetype on projectile pellets.
- **Pellet damage split**: `ShotInfo` carries pellet index/count and a damage scale; pellets split `weapon_damage` evenly on direct hits while splash and chains stay full value; crit rolls per pellet.
- **Pellet pattern editor**: real-metre preview at a chosen distance; drag, Shift+click add, right-click delete; presets and mirroring; preview `pellet_spread` slider; enemy prefab preview with a posed clip, aim height and facing; pellets raycast against the model's hitbox colliders for head/body/miss counts and expected damage; flat unlit preview material; settings stored per machine.

### Changed
- `WeaponAnimator` drives the shared arms and the spawned gun, reading clip lengths through override controllers.
- `WeaponLoadout` spawns gun models onto the hand socket and swaps the arms controller on equip.
- `WeaponFireController`: the trigger interrupts a per-shell reload.
- `PlayerMovement` exposes resolved walk speed and sprint multiplier; sprint gated by crouch.
- `WeaponArchetypeSO` / `WeaponSO` / `WeaponDamageSource`: reload style, viewmodel reference, equip time.
- Legacy gun model and capsule visuals removed from the player prefab.
- Crosshair fades out with ADS.
- Pellet feedback merges by `ShotId` within a short window rather than by call scope: one hitmarker and sound per target (upgraded on kill) and one summed damage number, which now also works for projectile pellets arriving on later frames.
- `PelletDelivery` no longer calls into the resolver directly.
- Arms Fire state is a 1D blend tree (hip Fire to Fire_Aiming) on `AimProgress`; Any State to Fire no longer branches on Aiming.
- Projectile pellet pattern tuned.

### Fixed
- Projectiles fired parallel from an offset muzzle missed thin hitboxes at angle-dependent distances; `ProjectileDelivery` now converges onto the crosshair aim point (nearest non-owner camera-ray hit, triggers ignored).
- Alien zombie head hitbox had no combatant assigned, so head hits were dropped.
- Enemies drifting and turning on their own: root motion off and clip root transforms baked into pose.
- Hitmarker rotating incorrectly on the camera-space canvas (now uses local rotation).
- Crosshair outline restored; CrossDot moved back to the overlay canvas so it stays above the viewmodel at hip and still fades with ADS.
- Un-aiming mid-shot finished the aimed fire clip and then snapped.
- Runaway status transfer growth: `maxEntries` set on the burn statuses (code-level guard followed in 0.0.9).

---

## [0.0.7] - 2026-08-10 to 2026-09-26

On-kill explosions, enemy pooling, status transfer and stat-modifier statuses.

### Added
- **On-kill explosion** (`ExplosionOnKillSO` / `ExplosionOnKillEffect`): a Reaction-phase rider that detonates around a killed enemy on the sibling-hit primitive.
  - Damage defaults to a percent of the wielder's `weapon_damage`, so blasts scale with the gun and its buffs; can be authored flat or off another stat.
  - An empty status field is a plain damage blast; a filled one also applies that status to every target.
  - Every target takes a full direct hit; blasts do not re-detonate on their own splash kills.
  - The dedup set is seeded with the victim, so a blast never hits its own corpse and simultaneous kills never hit each other's.
- **Blast VFX**: placeholder sphere (expands and fades) when no prefab is assigned, an editor radius gizmo, and real VFX scaled by radius over an authored reference size.
- **On-kill effects on statuses** (`StatusSO.onKillEffects`): appended to the tick's effect list once at pool build, so a lethal burn tick detonates exactly like a lethal shot.
- **Enemy spawner** (`EnemySpawner`): a pool per enemy type keyed by id; `Spawn` (one at a position) and `SpawnGroup` (N scattered in a radius) both return handles for future squad tracking.
- **`EnemyPool`** (grow-on-demand per prefab) and **`EnemyPoolHandle`** (caches `IPoolable` components); return resets then deactivates, reuse activates then resets.
- **`IPoolable`** (`OnSpawn` / `OnDespawn`) reset contract: health and `IsDying`, AI state and timers (re-requests WanderGoal), memory, nav path, wander target, status pools, stat modifiers and damage numbers all reset on reuse.
- **`GoapRuntimeInit`**: assigns the GOAP agent type in code by asset-name id, self-initialising for scene-placed enemies and called by the pool for spawned ones, guarded against double assignment.
- **`SpawnTestProbe`** (editor only): comma spawns one enemy, period spawns a group.
- **`CombatantHealth.OnDeath`** event; `StatContainer.ClearAllModifiers`.
- **`WanderMarker`**: forces a fresh wander target on every wander entry while still committing to a point mid-walk.
- **Status transfer on kill**: an explosion carries the victim's stacks, filtered to its `transferableStatuses` list, onto everyone it hits.
  - Transfer moves derivation inputs, not weights, so weight re-derives live on the new target; remaining duration, stack count and the original attacker carry over.
  - Transferred entries bypass `durationMode` and only decay, so a self-propagating fire chain is bounded by construction.
  - `transferResetsTickCadence` so a slow DOT doesn't wait a full interval before its first tick on a new target.
- **`StatusApplication` effect phase**, sorting before damage, so a lethal hit stamps its DOTs before the kill lands.
- **Stat-modifier statuses**: a status can apply a modifier (`modifierTargetStat`, `modifierBucket`, `modifierPerIntensity`) scaling with pool intensity; added on the first stack, synced as entries change, removed on expiry or teardown. `StatModifier.Value` is settable and `StatContainer.NotifyModifierChanged` re-resolves in place.
- **`SlowStatus`**: negative multiplicative `move_speed` modifier with no tick damage, the first non-damage status.
- **Alien zombie** (Mixamo Ch44): humanoid rig with looping idle/walk/run/sprint clips; locomotion blend tree on Speed (run at 1.3x playback at the sprint threshold); synced Arms override layer with an avatar mask for sprint arms; per-bone colliders via the Ragdoll Wizard with `EnemyHitbox` on layer 7; prefab variant of `EnemyRoot`.
- **`AlienZombieBaseLocomotionAnimator`**: drives Speed from the NavMeshAgent's horizontal velocity, damped, with a stop-threshold snap.
- **`HitLog`**: `HIT_DEBUG`-conditional hit tracing (calls and arguments compile out) with a runtime mute (`WeaponHitResolver.logHits`). Logs resolved outcomes, skipped resolutions, misses, no-hitbox and missing-combatant drops, pierce-dedup skips and collider-to-hitbox mapping, flagging inherited hitboxes.

### Changed
- `CombatantHealth` raises `OnDeath` instead of destroying; the pooled return is deferred to end of frame so the killing hit's Reaction phase reads the victim's live status pools first.
- `PooledEnemy`, `NavMeshAgentPoolReset` and `AccumulatorPoolReset` consolidated into `EnemyPoolAdapter`, running resets in an explicit order (generation bump, accumulator clear, nav warp).
- `StatusReceiver` clears pools on spawn as well as on disable; `CombatantStats` strips all modifiers on spawn.
- Damage-number accumulator stamps each number with the target's per-life generation and evicts stale ones before a new report.
- Enemy movement speed resolves live from stats each frame; `AgentMoveBehaviour` writes to the agent only on change.
- Agent type registration lives on a config child of the GOAP manager, independent of any enemy.
- Root whole-body hitbox removed from the alien zombie.
- Burn statuses given an on-kill explosion.

### Fixed
- Statuses applied from a pooled AoE/chain context ticked only once: the tick delegate closed over the context, which is recycled when the blast drains. It now binds to the target.
- Instantiated GOAP agents threw in Awake: a prefab can't reference the scene's `GoapBehaviour`, so `AgentTypeBehaviour` was removed from the enemy prefab.
- Damage numbers bled across lives of a pooled enemy, most visibly when a lethal DOT tick killed and the enemy respawned the same moment.
- Wander resumed the same target after any interruption.
- Chase and Investigate Speed Multiplier resolved to zero (Use Max enabled with a max of 0), freezing enemies once movement went stat-driven.
- One-shot kills died clean without applying their status riders.

---

## [0.0.6] - 2026-07-21 to 2026-07-26

Weapon event surface, performance pass, burst fire, loadout and the chain primitive.

### Added
- **Weapon event surface**: `WeaponEventBus` (per-owner, per-weapon routing with a depth guard), `WeaponEvents` (event enum and payload carrying the live `HitContext`), `IHitEffectContributor` for in-flight modification, `HitSourceMask`, and `WeaponEventBridge` forwarding the fire controller's events.
- **Ammo events** at every `WeaponAmmo` state transition, including the new `ReloadComplete` and `ReloadCancelled`.
- **Hit, PrecisionHit, Kill and PrecisionKill** events from `WeaponHitResolver`, with contributors queried before phase sorting.
- **`ProjectilePool`**: prefab-keyed, auto-creating; projectiles return instead of being destroyed.
- **`HitContext.Generation`**: events capture it at publish and validate on read, so a retained context fails loudly (editor / `STATUS_DEBUG`).
- **`StatusLog`** (compiled out without `STATUS_DEBUG`) and **`StatusPerfMonitor`** (pool integrity, weight caching, expiry cleanup, per-frame GC alloc).
- **Burst fire** (`BurstFireBehavior`): shots per burst and intra-burst delay authored, cooldown derived so RPM stays comparable across weapons; optional repeat while held; finishes once started.
- **`ShotInfo`** on every shot (shot id, burst index and count, charge level), stamped onto `HitContext`. `ShotId` is per weapon and monotonic for the controller's life; pierce shares one id.
- **`ProjectileSO`** owning the prefab and config, so projectile types are content.
- **Per-burst-index delivery overrides** (e.g. a different final round).
- **`WeaponLoadout`**: owns the player's weapons and the swap state machine, timed by each weapon's own stow and equip stats; double-tapping swap returns to the original weapon carrying progress; publishes Equip and Stow.
- **`handling` stat** with equip and stow time derived from it proportionally.
- **`IsActive` / `CanFire`** split between being in hand and being settled enough to shoot.
- **Reload refill point** (`refillPoint`): cancelling after it keeps the ammo.
- **Sprint, walk, ready and stow animation states**, with equip, stow and sprint-exit clips scaled to resolved durations.
- **Chain primitive**: `ChainResolver` (deferred queue with sibling and link entry points, drained at the outermost resolution), `ChainContextPool`, `NeighbourFinder` (allocation-free overlap sphere with faction filter, plus nearest-N), a shared already-hit set on `HitContext`, `ICombatant.TakeDamage`, and `ChainTestProbe` (editor only).

### Changed
- Status ticks allocate nothing: each pool builds its context, effect list and tick effect once and refills per tick.
- `HitContext`'s dedup set is lazy, removing an allocation from every hit.
- `StackEntry.Weight` is frame-stamped (one resolve per tick instead of five or more).
- Status removal is swap-back; each pool caches its owning receiver.
- One reused `HitContext` per in-flight projectile, refilled per hit; all per-flight state reset in `Init`.
- `ApplyStatusTickDamage` cached on `EnemyHitbox` instead of a closure per hit.
- Resolver sorts with a stable insertion sort instead of LINQ, and pools its effect list by nesting depth.
- Status ticks carry the originating damage source.
- `AmmoDisplay` subscribes instead of polling and follows the equipped weapon.
- Fire mode is a serialized class on the archetype instead of a `FireModeSO` asset; `DeliveryBuildContext` carries only scene-bound refs.
- Stowed weapons stay enabled and subscribed, with renderers and animator disabled; `Rebind` on equip.
- Input gated behind `IsActive`; swapping cancels an in-progress reload; auto-reload-on-empty gated behind `IsHeld`.
- `WeaponAmmo` re-resolves magazine size on access.
- Reloads are committed: firing waits instead of cancelling; only stowing or sprinting cancels. Reload input buffered briefly through a sprint cancel.
- Sprint cancels key on resolved sprint, not the sprint key; firing or reloading while sprinting drops the sprint first.
- `ContextResetAudit` classifies the new `HitContext` fields at every reuse site, including the chain-link site.
- StackPool and AI debug logging commented out.

### Fixed
- `WasCrit` was never reset (latent; would have surfaced under context reuse).
- A duplicate Player tag made `FindWithTag` nondeterministic.
- Trigger buffering left queued intent after release, letting a stray shot or an extra burst out.
- A burst that ran dry dry-fired its remainder.
- Holding fire and spamming reload produced free reload start/cancel events.
- A burst could freeze at the reload gate and fire its remaining shots seconds later.
- Magazine modifiers applied at runtime were ignored (size was cached at startup).
- The swap key did nothing on first press (both indices started at zero).

---

## [0.0.5] - 2026-07-08 to 2026-07-18

The stat system, and moving weapons, crit, health, movement and defense onto it.

### Added
- **Stat engine**: `StatDefinitionSO` (default, optional min/max, display hints), `StatRegistry` (deterministic id-sorted indices), `StatBootstrap`, `StatContainer`.
- **Bucket resolution**: nestable `StatBucketSO` with Sum/Multiply rules; ScaledBase `(base + flat) x (1 + additive) x mult` and Pool `(base + flat + additive) x mult` modes; each `(1 + sum)` floored at 0; stat clamp applied last.
- **Modifiers**: `ModifierHandle` (unique id plus owner), `StatModifier`, version-stamped caching, precise removal and `RemoveAllFromOwner`.
- **Derived modifiers**: value = coefficient x another resolved stat, optionally capped; per-stat cycle guard; lazy cross-stat invalidation via version stamps.
- **`CombatantStats`** with player-scope `crit_chance`, `crit_damage` and `global_damage`; attacker stats threaded through deliveries to the resolver.
- **Critical strikes**: one roll per resolution from the attacker's stats, multiplier `1 + crit_damage`; applies to hits and DOT ticks alike; independent of precision.
- **Health as a stat** (`max_health`) with `MaxHealthChangeMode` (ClampOnly, Proportional, Additive).
- **Keyed derivations**: Flat / PercentOfStat / PercentOfQuantity, owned by Attacker / Source / Target; `QuantityKind` (current, missing, fraction of health); `DerivationContext`.
- **Player movement stats**: `move_speed`, `sprint_multiplier`, `jump_force`, ground and air acceleration, `gravity`.
- **Defense stats**: per-type resistance keyed by each `DamageTypeSO`, and `damage_taken` vulnerability; `IsDebuffed` now real and drives debuff styling.
- **Enemy movement stats**: `move_speed` (shared with the player), `chase_speed_multiplier`, `investigate_speed_multiplier`; actions declare a `CurrentSpeedMultiplier`.

### Changed
- `StatBlock` retired; weapon stats live in a `StatContainer` built from archetype base plus weapon deltas, version-invalidated.
- Crit stats moved off weapons onto the player.
- Base damage is `PercentOfStat(weapon_damage, Source)` resolved live; status entry weights read live from their source and freeze if it is destroyed.
- `ITargetInfo` renamed `ICombatant`; `EnemyHealth` renamed `CombatantHealth` and shared by player and enemies.
- `CombatantStats` implements `ICombatant`; health is a plain sibling it delegates to.
- Damage numbers highlight on crit or headshot; accumulator numbers use normal type styling.
- `AgentMoveBehaviour` writes `nav.speed` only when it changes.

### Fixed
- Enemy FOV used a 3D angle, adding pitch from the raised eye and failing to re-acquire the player after investigating; now horizontal.
- Enemies halted inside stopping distance froze facing one direction; they now rotate toward a live target.

### Removed
- `DamageStats` snapshot, `DerivationTiming`, the `PercentOfCrit` derivation, and the static resistance array.

---

## [0.0.4] - 2026-07-05 to 2026-07-06

Weapon system phase 1.

### Added
- **Weapon hierarchy**: `WeaponTypeSO` / `WeaponArchetypeSO` / `WeaponSO` (type, frame stat profile, named weapon with intrinsic deltas and damage type).
- **Generated base damage** from resolved stats; the effect list is riders only.
- **Data-driven fire modes**: `IFireBehavior` (when) and `IDelivery` (how) as independent axes; `AutoFireBehavior` with buffered intent so auto and semi both reach the RPM cap; `WeaponFireController` coordinating input, behaviour and delivery.
- **Event-driven `WeaponAnimator`**: subscribes to `OnFired`, `OnReloadStarted` and `OnDryFire`; fire scales to RPM, reload to reload time, clip lengths read automatically.
- Ammo box animation.

### Changed
- Hitscan and projectile deliveries are plain classes built from `DeliverySO` data.
- Rider effects and identity/chain config moved onto `WeaponSO`; per-weapon audio.
- Fire burn rebalanced; NavMesh rebaked.

### Fixed
- Player root hierarchy.

### Removed
- `HandgunFire`, `HitscanStrategy`, `ProjectileStrategy`, `IFireStrategy`, `IProjectileSource`.

---

## [0.0.3] - 2026-06-03 to 2026-06-20

Combat core, damage types, damage numbers and status stacking.

### Added
- **Combat pipeline**: `IDamageSource` (stats, effects, chain config), swappable delivery, and `WeaponHitResolver` as the single chokepoint for damage and feedback.
- **ScriptableObject hit effects** (`HitEffectSO` factory with cached instances); `DamageEffectSO` with configurable derivation.
- **`HitContext`** carrying the stat snapshot, effect payload and inert chain fields.
- **Projectile delivery**: raycast-per-frame (no tunnelling); `ProjectileConfig` (speed, lifetime, distance, impact mode, pierce count); DestroyOnHit, Pierce with per-projectile dedup, Embed stubbed; environment-stop toggle; runtime hitscan/projectile swap.
- **Status system**: `StatusManager` central ticker with deferred add/remove; `StatusReceiver` per enemy with death cleanup; `StatusSO` / `BurnStatusSO`; `ApplyStatusHitEffect`.
- **Damage types as assets**: `DamageTypeSO` (id, display name, colour, sound) and `DamageTypeRegistry`; per-type resistance at the damage chokepoint.
- **`HitSource`** (Direct / StatusTick / Chain); status ticks resolve through the resolver and get hitmarkers, audio and kill feedback, with toggles for tick hitmarkers and audio.
- **Floating damage numbers**: pooled and billboarded, one spawn path for hits and ticks; relative log-space sizing so big hits pop and chip damage recedes; size, lifetime and rise scale with magnitude; formatting from single digits to m/b/t.
- **Per-type number styling**: font plus four gradients (normal, crit, debuffed, crit+debuffed), bold for crit and italic for debuff; font outlines.
- **Rolling accumulator numbers** per (target, status): climbing totals, per-target grouping, biggest-at-bottom ordering with smooth reordering, revive-on-reapply; per-effect `showFloatingNumber` / `feedsAccumulator` flags.
- **Type-driven hit sounds** with a default fallback.
- **Per-effect status stacking**: `EffectStackPool` per (target, status) holding a `StackEntry` per application; summed ticks on one cadence; first application ticks on apply.
- **Status axes on `StatusSO`**:
  - Duration: PerEntryIndependent, RefreshAll, ExtendShared (with `extensionCap`).
  - Stack cap and eviction: `maxEntries` with LowestWeight or ShortestRemaining.
  - Intensity: Magnitude, Rate (clamped to `minInterval`), Both.
  - Tick timer: SharedPoolTimer, PerEntryTimer.

### Changed
- Handgun firing routed through the new pipeline.
- Resistance composed on the target via `GetDamageMultiplier(type, bodyPart)`; inert body-part layer added; `TakeDamage` is a plain subtract.
- Hitmarker colour taken from the damage type.

### Fixed
- Damage numbers showed the pre-resistance value; every multiplier now applies before `DamageDealt` is written.

### Removed
- `DamageType` enum, `StatusInstance`, `StatusTickDamageEffect`.

---

## [0.0.2] - 2026-03-18 to 2026-05-21

GOAP enemy AI.

### Added
- **Enemy AI** on CrashKonijn GOAP v3 with wandering.
- **Chase** using FOV and raycast player detection.
- **Aware state** on losing line of sight, keeping the player's position briefly, then **Investigate** the last known position.
- **Look-around** action while investigating.
- **Enemy FOV/LOS visualizer** for debugging and balancing.

### Changed
- Detection triggers the moment the player is visible instead of waiting for the GOAP resolve cycle.
- Last known position sampled onto the NavMesh within 5 units vertically, so detection and investigation work mid-jump.
- Movement speed centralised on `AgentBrain` with chase and investigate multipliers.
- Wander, movement, behaviours and actions reworked for responsiveness.

---

## [0.0.1] - 2026-01-20 to 2026-02-25

Prototype.

### Added
- Capsule player with basic movement.
- Handgun with fire animation and sound; configurable RPM fire rate.
- Crosshair with a fire animation.
- Ammo counter, ammo pickups and raycast shooting.
- Velocity-based footsteps.
- Enemy damage with separate head and torso hitboxes for locational damage.
- Localised weapon audio.
- **Hitmarkers** for headshots, bodyshots and kills: colour, scale and rotation variation, fade-out animation, pitch and volume variation, a distinct kill sound, and larger recoloured kill markers.

### Changed
- Audio optimised and reworked onto a 2D/3D source attached to the player.
- Hierarchy tidied.
