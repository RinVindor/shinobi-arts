# Changelog

Player-facing changes per version, newest first. Versions before 0.84.0 were built before this repository existed and are summarised.

## 0.116.0 (2027-01-02)

- **Smoother play.** The heavier look-arounds now run in the background, so the game no longer waits for them: finding limbs for branch leaping (also `.branchleap`), sensing ore with Tremorsense, the red walls around you while burrowing, and looking for fire and water when you meditate for a new nature.
- **No hitch from pictures.** Teammates' face pictures are saved and loaded in the background, and so are pictures you load to trace in the paint and carving windows. Those windows say "Loading the image..." until it is there.
- **Quicker painted gear.** A painted, dyed or emblem texture is made in a fraction of the time when it is first shown.
- **Village Hall.** Updates to the open window are compared in the background.

## 0.115.0 (2027-01-01)

- **Tree Climbing is now wall running.** Move into a wall or tree and you run up it as fast as on the ground, with Sprint and Chakra Running. Look at the wall: forward runs up, back runs down, left and right run along it. Let go of the keys and you stand still on the wall. Sneak lets go.
- **Jump kicks off.** Jump throws you off the wall at once, the way you look; if you look at the wall, you bounce away from it. Press Jump again in the air for a charged leap or a branch leap. Jump no longer climbs.
- **Keep your speed.** You run from the ground or from water straight up a wall, over the top edge, and back down onto ground or water without stopping.
- **Walls leave you alone.** Walking past a wall or standing on a slab no longer slows you down or uses chakra. While walking, blocks one high still need a jump; while sprinting you run over them.
- A hit of 3 or more damage knocks you off a wall. Running down a wall never counts as a fall.
- New settings in `shinobiarts.json`: `WallRunSpeedMultiplier`, `WallKickSpeed`, `WallKickSprintMultiplier`, `WallKickHeightMultiplier` and `WallRunBreakDamage`. They replace the two Tree Climbing speed settings. `.wallrun` shows what the jutsu is doing.

## 0.114.1 (2026-12-31)

- **Try the team display alone.** Admins can type `/hvadmin fake team Bob` to put a test player on their own team at once, without a village. `/hvadmin fake remove Bob` takes them away again.
- **Village names in admin commands.** `/hvadmin` commands also understand a village name typed in quotes or between `<` and `>`, and list the villages there are when the name is wrong.

## 0.114.0 (2026-12-31)

- **Faces in the team display.** Each teammate now has a small picture of how they looked when you last saw them, with masks, hats and headbands. If they were disguised with Henge no Jutsu, you see the disguise, next to their real name.
- **Only what you have seen.** A picture changes only while the teammate is within 8 blocks, on your screen and not behind a wall. It is kept when you log out. Teammates you have not seen yet are a plain silhouette.
- **Your choice.** `.teamhud faces off` hides the pictures. `.teamhud testface` takes a test picture of the creature or player you look at, or of yourself, and shows it for 20 seconds.

## 0.113.0 (2026-12-30)

- **See how your team is doing.** The right side of the screen lists your teammates by their real names, with Health, Chakra Pool and Satiety, at any distance. Dead and offline teammates are greyed out.
- **Words or numbers.** The display starts with words, such as Good, Severely Injured, Full or Empty. The Team tab has buttons to switch to exact numbers or hide the display, and `.teamhud` does the same and can move it.
- **Sense Chakra makes room.** While the team display is up, the Sense Chakra read-out sits below it.
- **For other mods.** `TeamStatsApi.Register` adds a mod's own stat, such as stamina, to every teammate's lines. The README has an example.
- **Testing alone.** Online test players on your team show made-up values that change every 10 seconds, and `/hvadmin teamstats <player>` lists what the display shows for a player.

## 0.112.0 (2026-12-30)

- **Teams.** The Village Hall window (L) has a new Team tab. Type a player's name, or pick it from who is online, and ask them to join. They see a number on their own Team tab and accept or decline there; nothing pops up. A team holds up to 6 players, lasts after you log out, and can mix villages and clans. If you leave, you are free to join another team at once, and teammates who are offline are told when they log in.
- **Allies.** The new Ally tab does the same for friends who are not on your team.
- **Your genjutsu passes over friends.** Teammates, allies and everyone in your own clan and village are no longer caught by your illusions, aimed or area. Fire and every other kind of damage still hurts them.
- **Chat commands.** `/team` and `/ally` do everything the tabs do.
- **Server settings.** Team size, how long requests stay open and who counts as a friend are in `shinobiarts-teams.json`. Admins can test alone with `/hvadmin fake as <name> /team ...` and check two players with `/hvadmin friends <player> <player>`.

## 0.111.1 (2026-12-28)

- **No more shoulders on screen when you click while running.** In first person, the ninja run arms sometimes faded out over the start of a punch instead of dropping at once, so your shoulders swung through the bottom corners of the view.
- **Yawns and stretches stop when you do something.** The game's random idle animations (yawn, stretch, look around, head scratch, cough) now end as soon as you move, jump, click, weave hand seals or leap, instead of playing on over your run or your jutsu. They still play while you stand still. Set `FirstPersonIdleAnimations` to false in `shinobiarts.json` to hide your own in first person.

## 0.111.0 (2026-12-25)

- Brings max health, rare rogue camps and the wall fixes of 0.105.6 to 0.108.2 together with 0.110.0. No other changes.

## 0.110.0 (2026-12-25)

- Brings the see-through leaves of 0.107.0 together with 0.109.0. No other changes.

## 0.109.0 (2026-12-25)

- **Branch leaping and the chat tab fix in one version.** Everything from 0.106.0 to 0.106.2 below now comes with 0.108.1's notices that stay in your open chat tab. Leaping itself has not changed since 0.106.2.
- **Handbook.** The Other mods page now says that Realistic Tree Heights 0.10.0 gives every tree with limbs real branches to land on.

## 0.108.2 (2026-12-25)

- Brings 0.108.1 together with everything from 0.105.6 to 0.108.0. No other changes.

## 0.108.1 (2026-12-25)

- **Notices no longer switch your chat tab.** Level ups, lessons, jutsu offers and every other Shinobi Arts notice now show in whichever chat tab you have open. Before, each one moved you to the General tab, so on game 1.23.0-pre5, where Nearby is the default, your next message could go to the whole server by mistake.

## 0.108.0 (2026-12-24)

- **Training raises your max health for good.** Every Taijutsu level adds 0.3 max health and every level of the other four skills adds 0.1. Level 10 in all five gives +7 and level 50 in all five gives +35, on top of the usual 15. Levels you already have count at once. Jutsu damage has not changed.
- **New perk: Toughness** (Taijutsu, General tab). +2 max health per rank, 3 ranks.
- The Skills tab shows how much max health you have earned, declined offers included. Servers can change every amount (`MaxHealthPerTaijutsuLevel`, `MaxHealthPerOtherSkillLevel`, `ToughnessHealthPerRank`).
- **Leaving and rejoining no longer heals you.** A wounded player with bonus health from declined offers could come back with full health.

## 0.107.0 (2026-12-24)

- **See through the leaves around you.** While you are in a tree, leaves within 10 blocks turn see-through, so you can see where to leap next. Trunks, branches and the twigs inside branchy leaves stay solid, and so does most of what you stand on. It fades in when you step onto a branch, climb a trunk or leap, and fades out when you walk away on the ground. Only you see it; it needs no jutsu and costs no chakra.
- **Your own setting.** `.leafview range <3-32>` sets how far it reaches, `.leafview opacity <0-100>` how solid nearby leaves stay (30 by default), `.leafview off` and `.leafview on` switch it. `.leafview` shows the current settings.

## 0.106.2 (2026-12-24)

- **The ring prefers branches you can stand along.** Thin branch tips that point straight up are marked only when there is little else to leap to in that direction.
- **A leap can never hang.** One that has not landed a second after it should have ends by itself, and you fall as usual.

## 0.106.1 (2026-12-24)

- **Branch leaping works on real branches.** Tree mods can replace the game's square leaf blocks with slim, sloping branches; Realistic Tree Heights 0.9.0 does this for the English oak. You now land on top of the wood itself instead of beside or above it, the ring sits where your feet will be, and standing half beside a thin branch still counts as standing on it. The thinnest twigs are not offered as a landing, and you pass through them on the way.
- **Fewer dead ends in dense treetops.** When a branch blocks the way, the leap tries a higher arc over it. When nothing you look at can be reached, a limb up to twice as far from the middle of your view is marked instead, if it leads on in the direction you look.

## 0.106.0 (2026-12-24)

- **Leap from branch to branch.** Chakra Leaping now carries you through the treetops. While you are in the air or standing on a limb, a ring marks the limb nearest to where you look, even through leaves. Press jump, double-tap for the charged leap, then press jump a third time to leap to the marked limb. Keep holding jump and you go on to the next limb after each landing, looking where you want to go. Let go to stop, or press Sneak in mid-leap to drop.
  - From a limb the second press is enough, as long as a limb is marked.
  - Works in natural trees of 8 blocks or taller, on logs and on the branchy leaves around them. You pass through leaves on the way, but not through trunks or rock.
  - Reach is 8 blocks across and 4 up at Beginner, 18 across and 9 up at Master, and always up to 10 down.
  - A leap costs 0.8 chakra at Beginner and less with mastery. For 10 seconds after hitting someone or being hit it costs double, and never less than 1. The landing never hurts.
  - A hit of 3 damage or more knocks you out of a leap, and you cannot leap while a jutsu holds you in place.
  - Every number can be changed in the config (`BranchLeap...`), and `BranchLeapEnabled` switches it off.
- **Test command.** `.branchleap status` shows your reach, the chakra a leap costs now, the marked limb and how your last leap ended.

## 0.105.7 (2026-12-24)

- **See where branch leaping could land (test command).** `.branchleap` colours the places in nearby trees a shinobi could land on: green for logs, yellow for branchy leaves next to a log, blue for the sides of trunks. It also counts how many trees have another tree in leaping distance. `.branchleap watch` keeps the colours around you as you move, `.branchleap off` clears them. Leaping itself is not in yet.

## 0.105.6 (2026-12-23)

- **The settings file no longer grows.** Every game start added another copy of the default entries to two lists in `shinobiarts.json` (`BurrowMaterials` and `TemporaryBlocks.ProtectedBlocks`). Files that already grew are cleaned up on the next start, and a default entry you remove from either list now stays removed.
- **Rogue camps are rare.** Camps in newly generated land are now at least 1,500 blocks apart instead of 400, and far fewer spots are picked. Settings you changed yourself in `shinobiarts-npc.json` are kept. Camps already standing stay; admins can thin them with the new `/sa npc camp thin`, which removes the ninja of every camp too close to an older one (buildings and chests stay).
- **Walls protect you from more jutsu.** Ice Tiger Missile, Wolf Fang Avalanche and the snow avalanche stop at walls they can't climb: they still go over single-block steps, and part of the front can come through a doorway. Gout of Fire, Sickling Wind, Gust of Wind, the Great Tornado, the spinning kick, the ground strike and Human Bullet Tank no longer hit anyone behind a wall, the water wave no longer catches anyone behind the wall it broke on, and Mind Body Disturbance needs a clear line to its target.
- **You can hide from Hell Viewing.** A camp leader's genjutsu now fails if you are out of sight or more than 16 blocks away when the last hand seal is done.

## 0.105.5 (2026-12-17)

- **No more "host not responding" after choosing a nature.** The pause added in 0.105.3 could stall the game's built-in server on a newly generated world, so your nature choice was never received. The nature window no longer pauses the game; it still opens only once and your choice is sent until it is saved.

## 0.105.4 (2026-12-17)

- **Chakra nature window closes for good.** In 0.105.3 the window could keep coming back after you confirmed a nature. Once you confirm, it now never opens again; your choice is sent after the game unpauses and is sent again every two seconds until it has been saved.

## 0.105.3 (2026-12-17)

- **Chakra nature is asked only once.** After confirming your nature at the start, the choice window could pop up a second or third time before the game caught up. It now waits for your choice to be saved before it would ever ask again.
- **The world stays paused while you choose.** In singleplayer the game now stays paused from the class screen through the chakra nature window, instead of running while you pick your nature. The nature window also appears sooner after the class screen closes.

## 0.105.2 (2026-12-14)

- **Development texts match the point system.** Accepting a level-up offer no longer says "Earn 600 Ninjutsu XP": the chat line now gives the development points needed and how to earn them (chakra spent on jutsu of that line, plus chakra regained while meditating), and the offer window says the same. Nothing about how development works has changed.

## 0.105.1 (2026-12-13)

- **Wind jutsu keep reed roots.** Futon: Kamaitachi, the Great Tornado and the Colliding Wave now cut cattails, tule, cooper's reed and papyrus the way a knife or scythe does: you get the harvest and the roots stay in the ground to regrow. Before, they dug the whole plant out. Reeds already cut down to their roots are left alone.

## 0.105.0 (2026-12-13)

- **Rogue ninja camps.** Small camps of missing-nin now appear in newly generated land (not on claimed land, water, steep ground or inside other structures, and not close to spawn): a cold firepit, two lean-tos, log seats and a loot chest. Each camp has a Rogue Chunin leader and two or three Rogue Genin wearing slashed headbands.
- **Rogues fight like shinobi.** Each has one chakra nature and attacks players who come close (sneaking halves the range, smoke hides you). They throw kunai and shuriken, weave visible hand seals for an elemental bolt (Katon: Kaen Shuriken, Suiton: Mizudama, Futon: Kazegama or Raiton: Raishuriken), and fight with kunai up close. Hitting one mid-weave breaks the jutsu. Leaders can cast a short Hell Viewing genjutsu. Badly hurt rogues throw a smoke bomb and back off, and once per fight a rogue may swap with a log (Kawarimi). Your genjutsu work on them.
- **Loot and return.** Fallen rogues drop some of their kunai and shuriken, sometimes a smoke bomb or their headband; leaders may carry a sealed scroll. Like village traders, they come back to their camp after one to three in-game days while no player is nearby.
- New config file `shinobiarts-npc.json` (camp frequency and spacing, health, damage, chakra, ranges, revive time, loot chances; `CampsInWorldgen` turns new camps off). Admin tests: `/sa npc spawn [genin|chunin] [nature]`, `/sa npc clear [radius]`, `/sa npc camp place | list | revive | remove`. New handbook page "Rogue ninja and camps".

## 0.104.1 (2026-12-13)

- **English text loads again.** Combining the world-interaction and voice-casting updates left the English language file broken, which could stop the mod's English text and handbook pages from loading. It is repaired, and the commands page lists both the `/sa world` tests and the voice key.

## 0.104.0 (2026-12-13)

- **Voice casting (optional).** Hold **V**, say a jutsu's name or its hand seals, let go. Works for any jutsu you can use, by its Japanese or English name (short forms too: "Gokakyu", "Grand Fireball", "Fire Style Grand Fireball"). Saying a name does what the jutsu bar key does: starts the seals, casts at once from the auto-seal tier, or switches a toggle.
- Seals can be said in English, Japanese or both, mixed with the seal keys. Keep holding V and pause briefly between seals: each phrase is read as you go and each seal icon lights up in turn. You can say the name, pause, and go straight into its seals in one hold. An unclear seal is ignored instead of fizzling; only a clearly spoken wrong seal fizzles. Each weave gets back the time spent talking (about half a second per seal at most).
- Say **Kai** to break a genjutsu.
- Off until you set it up: the first press of V opens a short calibration (microphone and level, background noise, seal language, each seal twice, a few of your jutsu). Words the recognizer finds hard are saved as extra ways to say them.
- `.voice` command: on, off, status, calibrate, test, lang, mics, guide (your jutsu with a say-it-like-this spelling, e.g. Henge = hen-geh), alias, unalias. New handbook page "Voice casting" with a pronunciation guide.
- Speech is recognised offline on your computer (bundled sherpa-onnx and a small English speech model, see CREDITS.md); nothing is sent anywhere and audio is never saved. The speech engine is only unpacked and loaded once you turn voice casting on. 64-bit Windows only for now. Settings from the earlier separate voice add-on carry over.

## 0.103.1 (2026-12-13)

- **Wind and water jutsu clear a felled tree's leaves too.** Kamaitachi, Kazegama and the water wave used the axe's tree finder, which leaves much of the canopy hanging in the air. The natural leaves joined to a felled tree (up to 6 blocks out) now come down with it. Leaves touching another tree's trunk, placed leaves and claimed land are left alone.

## 0.103.0 (2026-12-13)

Jutsu now work on the world around you. Every effect respects land claims, and each has its own config switch. New handbook page: Jutsu and the world.

- **New fire jutsu: Katon: Tsūfūka no Jutsu (Gout of Fire Technique)**, D rank (ND20 p.205), known from the start by Fire users. A toggle that breathes a short, steady flame on the block you look at for up to a minute, draining chakra while it burns. It heats metal for smithing (an anvil's work item, a forge's contents, ingots and tools on the ground) up to a limit that grows with mastery: 550 °C at Beginner to 1100 °C at Master, hot enough for steel. It also lights fires and melts snow and ice.
- **New earth jutsu: Doton: Kaikon no Jutsu (Land Cultivation Technique)**, D rank, offered from Ninjutsu 2. Turns the soil around the spot you look at into farmland that keeps the soil's fertility, 3×3 at Beginner up to 7×7 at Master. At Master it also gives farmland some nutrients back, never above what that soil started with.
- **Fire jutsu light firepits, forges and torches and melt snow and lake ice** by default. Wildfire (grass, trees, planks) stays behind `FireJutsuIgnitesBlocks`, still off by default. New switches `FireJutsuLightsFires`, `FireJutsuMeltsSnow`.
- **Water jutsu quench hot metal and water farmland** like a watering can (`WaterJutsuQuenches`, `WaterJutsuWatersFarmland`).
- **Suiton: Suishōha uproots** grass, crops, bushes and trees in its path (bigger trees with mastery) and carries the drops along (`WaterWaveUproots`).
- **Futon: Kamaitachi cuts every crop, ripe or not, and berry bushes.** `KamaitachiCutsCrops` is now on (config version 9 turns it on), new `KamaitachiCutsBushes`.
- **Futon: Kazegama fells the first grown tree its blade hits**: up to 150 blocks at Beginner, 1000 at Master (`KazegamaFellsTrees`).
- **Futon: Ichijin fans a forge** like a few strokes of a bellows when aimed into it (`IchijinBellowsAir`).
- Admin test command `/sa world info | heat | water | melt | till | restore | bellows | fell | switches` works on the block you look at.

## 0.102.0 (2026-12-13)

- **Hooks for other mods to cast jutsu.** A new `CastingApi` lets a client-side add-on (such as voice casting) list the jutsu the player knows, start one exactly as its jutsu bar key would (hand seals, auto-seal tier and toggles included), see which seals a running weave still needs and form them, give a weave extra time, and use Kai to break a genjutsu. Every cast still goes through the server's normal checks. No change for players who don't use such an add-on.

## 0.101.0 (2026-12-13)

- **Leaps no longer tip the body over.** The game's own falling pose leans the body forward, and that stacked on the ninja run lean, so mid-jump the whole body pitched far forward. Leap poses now set the hips and chest themselves (still leaning with the run).
- **Bolder leap poses.** Knees come up higher on the way up, and the legs spread a little sideways as well as front to back, so the pose reads from behind too.
- **Livelier backstep and sidestep.** Bigger knee lift and a slight lean back when backpedalling, a wider side reach and a closing step when moving sideways, and a small body bob on both.

## 0.100.0 (2026-12-12)

- **Fire jutsu look like the anime's fire.** New hand-drawn style flames: hard-edged orange and yellow fireballs with swirl curls, curling scraps of flame, thick dark smoke and scorch marks.
- Fire bolts fly as a rolling ball of flame shedding curling scraps.
- Fire hits burst into a white-hot flash and a ball of flame that turns into thick dark smoke rolling up, throw flaming scraps, and (near the ground) leave a scorched patch with small flames burning on it for a few seconds.
- Katon: Gōkakyū rolls out as a wall of fireballs with flames among them, turns into dark smoke at the far end and leaves scorch marks and small flames along the ground under it.
- These are only the look: setting blocks on fire still follows the server's `FireJutsuIgnitesBlocks` setting.

## 0.99.4 (2026-12-12)

- **Underground Displacement passes stone and ore from Adept** (was Master). Config `BurrowStoneTier` (config version 8 changes an untouched 5 to 3).

## 0.99.3 (2026-12-12)

- **Underground Displacement shows where you can't go.** While burrowing, the blocks within 2 blocks of you that you can't pass (stone before Master, anything built, the bottom of the world) are outlined in red, seen through the earth, so you can tell which ways are open as you move. Only the faces of solid masses next to passable earth are marked. Config: `BurrowBlockedRange` (0 = off).

## 0.99.2 (2026-12-12)

- **Earth Split works next to any creature.** Hitting a creature that has no walking speed (some animals) threw an error that stopped the jutsu halfway, so the spires and the look never appeared and later creatures in the blast were skipped. The same safe check now guards every walking-speed and fall-damage lookup, which also fixes an error on joining a world that skipped the rest of the join setup.
- **Earth Shield's stone is thicker**, so belts, sashes, necklaces and other clothing no longer poke through it.

## 0.99.1 (2026-12-12)

- **Leap poses fixed and per direction.** The leap pose now ends the moment your feet touch a block (it could stay on after landing, sliding along with one leg down) and only starts once you are clearly off the ground. Jumping back or sideways gets its own pose instead of the forward one, and each pose has a rising and a falling half: knees up on the way up, legs reaching for the ground on the way down.
- **New backstep and sidestep cycles.** Moving back or sideways now plays new leg cycles made for the mod (a backpedal and a side shuffle) in place of the game's stiff unused ones.

## 0.99.0 (2026-12-12)

- **Jutsu develop from chakra, not experience.** A jutsu accepted from a level-up offer now needs **rank x 300 development points** (was rank x 1,250 skill experience). Every point of chakra you spend on a jutsu gives 1 point to each jutsu you are developing in the same skill line, including the upkeep of switched-on jutsu. Chakra you regain while meditating is added up and given to **every** jutsu you are developing, in any line, when you stand up (or are interrupted). Progress already made is kept as the same share of the new total. Config: `DevelopPointsPerRank` in `shinobiarts-learning.json` (replaces `DevelopXpPerRank`); changing it later also keeps progress as a share.
- **Test mode develops jutsu too.** In test mode chakra never goes down, so casts gave no cast experience and developed nothing. A cast's normal cost now counts as spent for development, and meditating counts the chakra it would have restored.
- **Exact points on hover.** Hover a bar under Developing in the Overview tab to see its points earned and needed. While you meditate, the line below the bars shows how many points you will get when you stand up.
- **The Ninja Arts window updates while open.** Skill experience, levels, points, jutsu mastery, development and attunement redraw by themselves (at most every 1.5 seconds, keeping your scroll position) instead of only when you reopen a tab.
- `/jutsu status` lists development as points earned and needed.

## 0.97.0 (2026-12-12)

- **Jutsu rock.** Earth jutsu now make their stone from a new brown, anime-style rock block (flat-shaded facets with dark cracks), so jutsu stone is easy to tell from the world's: Earth-Style Wall, Earth Split's spires, Earth Shield's layer of stone, earth bolt boulders and the rocks thrown by earth hits. It drops nothing when broken. Config: `EarthJutsuRockBlock` (empty = the natural stone under the spot, as before).

## 0.96.1 (2026-12-12)

- **Ninja run only going forward.** The arms-back run now plays only while you sprint forward (straight or diagonally). Sprinting back or sideways uses the normal sprint instead.
- **Sidestep and backstep legs.** Walking or sprinting back, left or right without forward now plays the game's own backstep and sidestep leg cycles (they are in the player model but the game never used them), instead of a forward stride. Config `DirectionalWalkAnimation`.
- **Leap pose.** While you are in the air and moving, your legs hold a leap pose (front knee up, back leg trailing) instead of cycling the walk. Holding forward still carries the jump as far as before. A sprint-forward ninja run carries on through the jump. Config `LeapPoseAnimation`.

## 0.96.0 (2026-12-12)

- **Earth Split hits what you aim at.** Aiming at a creature now splits the ground under its feet. Before, the aim line carried on past the creature's body to the ground far behind it, so the blast usually landed out of reach. Creatures are hit if any part of them stands in the blast.
- **Earth Split leaves real rock.** Its spires are now solid columns of the local stone (1 to 4 blocks tall, tallest in the middle) that stand for 8 seconds and then crumble back into the ground, with dust and falling stones. They only fill air and plants and never close in on a creature or player. Config: `EarthSplitSpireSeconds` (0 = no blocks, the look only), `EarthSplitMaxSpireBlocks`.
- **Earth Shield covers you in stone.** While it holds, every part of your body is wrapped in a thin layer of stone (the rock under your feet) that follows your movements. Others see it, and you see it in third person.
- **Underground Displacement senses 5 blocks around at Beginner, +1 per mastery tier** (was a flat 8). Config: `BurrowSenseRange`, `BurrowSenseRangePerTier`; config version 7 changes an untouched 8 to 5.
- Underground Displacement can no longer carry you below the bottom of the world.

## 0.95.1 (2026-12-12)

- **Earth Split looks like jagged rock spires.** Dōheki now bursts up tall, pointed spires of the local stone, leaning outward in a ring around the spot (the middle ones stand straighter), instead of short blocks of ground.
- Earth bolts fly as a bigger boulder of the local stone.

## 0.95.0 (2026-12-12)

- **Earth jutsu look like real rock and earth.** Earth effects now throw small chunks of the actual ground they hit (soil, sand, gravel or stone; granite where there is none), lit like the world, with thick tan dust, clods of dirt and dark cracks left in the ground.
- Earth bolts fly as a tumbling boulder trailing dust and shedding clods, and burst into rocks that bounce once and settle, with a dust cloud rolling out along the ground and a crack where they struck.
- Doton: Dōheki (Earth Split) heaves slabs of ground up in a ring that runs outward from the middle, holds them for a couple of seconds and sinks them back, while rocks shoot up and rain down and a wall of dust rolls out.
- Doton: Doronami (Mud Wave) pours out a heavy wave of brown mud, leaving muddy pools, with lumps of earth and clods carried out in it.
- Test the looks with `.jutsufx earth`, `.jutsufx douheki`, `.jutsufx cone earth` and `.jutsufx impact earth`. Water and smoke no longer turn full bright while a shuriken or Shark Bomb model is in the air.

## 0.94.1 (2026-12-12)

- **Denser tornado.** Dai Tatsumaki's funnel has more than twice as many spinning rings, drawn more solid, a dusty haze through its body (dustier near the ground) and more curls and speed lines spiralling up it.

## 0.94.0 (2026-12-12)

- **New jutsu: Fūton: Dai Tatsumaki no Jutsu (Great Tornado Technique)**, B-rank Wind Ninjutsu (ND20 Redux p.152), hand seals Tiger, Dragon, Snake, Horse, Ram, Bird (ND20 names none, so they are assigned), learned from a scroll at Ninjutsu 7. A tornado forms where you aim (up to 18 blocks away) and drifts on along your aim for 4 seconds (8 at Master). It pulls creatures in, lifts and spins them, cuts everyone inside each second (players too, but players are not lifted) and flings the creatures out when it dies. It tears up grass and flowers under it. The funnel is 2.5 blocks wide each way at Beginner and 4.5 at Master, 9 tall. Config: `TornadoChakraCost`, `TornadoCooldown`, `TornadoRange`, `TornadoRadius`, `TornadoRadiusAtMaster`, `TornadoHeight`, `TornadoSeconds`, `TornadoSecondsAtMaster`, `TornadoDamagePerSecond`, `TornadoPullRange`, `TornadoStrength`, `TornadoDriftSpeed`, `TornadoTearsPlants`.
- It looks like a funnel of spinning rings of air, narrow at the ground and wide at the top and swaying, with curls of wind and speed lines spiralling up it, dust whirling round its foot and leaves carried up and round. Test the look with `.jutsufx tornado`.

## 0.93.1 (2026-12-12)

- **Kazegama is easier to see.** The wind blade is bigger and now faces along its flight, so the caster and the target see its full crescent instead of a thin edge. It leaves a trail of fading blades and speed lines hanging along its path for a moment after it passes.

## 0.93.0 (2026-12-12)

Wind jutsu get their own look, in the style of the anime: see-through white air instead of pale blue squares, lit like the world around it.

- **Fūton: Kazegama** flies as a spinning crescent blade of wind with fading echoes and speed lines.
- **Fūton: Reppūshō** is a ball of swirling air pushing rings of wind along its path.
- **Wind hits** burst out in a ring of air with two crossing slashes, throwing tan dust along the ground and leaves tumbling away.
- **Fūton: Gufūran** sends crescent blades slicing out through the cone inside spinning rings of air, with speed lines, dust and leaves.
- **Fūton: Kamaitachi** sweeps low, level blades of wind across the ground.
- **Fūton: Ichijin** is a broad gust of swirling rings, curls of air and leaves.
- Test them with `.jutsufx wind`, `.jutsufx jutsu kazegama`, `.jutsufx cone wind`, `.jutsufx kamaitachi`, `.jutsufx ichijin` and `.jutsufx impact wind`.

## 0.92.1 (2026-12-12)

- **`/shinobi firejutsu on|off`** (admin) switches whether fire jutsu set blocks alight, in game, and saves it to the config file. With no argument it shows the current setting.

## 0.92.0 (2026-12-12)

- **Fire jutsu can set the world alight (off by default).** With the new config switch `FireJutsuIgnitesBlocks` on, fire bolts and Katon: Gōkakyū start fires where they land, the way a torch or lightning does: grass, leaves, wood, hay and other things that burn catch fire, and firepits, torches, coal piles and other lightable blocks are lit. How far the fire spreads follows the world's own fire spread setting. Land claims are respected. `FireJutsuIgniteRadius` (default 1.5 blocks) and `FireJutsuMaxFires` (default 4 per impact) set how much catches.
- **Water douses burning ground storage** (stacked firewood and the like) too.

## 0.91.2 (2026-12-12)

- **Denser puddles.** Water left on the ground by water jutsu is now a solid, deep blue sheet of water with a choppy surface, instead of see-through rings. Overlapping pools join into one puddle. The pools around an impact sit closer and are a little bigger, and Mizurappa's pools follow the middle of the cone so they form one long puddle.
- **Mizurappa sprays like a hose.** It now pours out as round streams of water, thin at the mouth and fanning out wide, that sag as they travel and keep flowing for a moment before the tail leaves the caster, with droplets peeling off. No more flat discs of foam at the front.

## 0.91.1 (2026-12-12)

- **Water puts out fire.** Water jutsu douse fires where they land, as rain does: grass and forest fires, campfires and firepits, forges (cooling a hot work item too) and lit torches, plus burning coal piles. Mizudama, Hakisuitoge and the shark jutsu douse around their impact (shark hits reach farther); Mizurappa douses along its whole cone. Every water hit also puts out a burning creature or player.
- **More water left behind.** Water impacts leave a bigger pool plus smaller pools where the spray lands, and Mizurappa leaves pools across the whole cone. Pools now last about 4 seconds before fading out over 2.
- **Hidden Mist grows with mastery.** Its radius gains 20% of the base per mastery tier (twice as wide at Master) and its height 15% per tier. Config `HiddenMistRadiusPerTier`, `HiddenMistHeightPerTier`. The tooltip shows the size for your tier.
- **Shark facing.** The water shark no longer appears facing you and spins round: it faces its flight from the first frame.

## 0.91.0 (2026-12-12)

Water jutsu get their own look, in the style of the anime: see-through water with white foam and spray, lit like the world around it instead of glowing.

- **Suiton: Mizudama** flies as a wobbling sphere of water shedding droplets.
- **Suiton: Hakisuitoge** needles are thin glinting jets of water.
- **Suiton: Suikōdan** (and the Hoshigaki clan's shark volley) is a shark made of water that sways as it swims and pushes a bow wave of foam.
- **Impacts** throw up a crown of spray, droplets that arc out and fall, a burst of foam and a little mist, and leave a pool spreading on the ground that fades after a few seconds. Shark hits are bigger.
- **Suiton: Mizurappa** pours out as jets of water that fill the cone and crash down into pools.
- `.jutsufx water`, `shark`, `cone water`, `impact water` and `impact shark` show them without a target.
- Handbook: fixed a cut-off sentence on the Beatdown cone and a misplaced heading on the natures page.

## 0.90.2 (2026-12-12)

- Fire and lightning effects are now drawn after clouds, water and other see-through things, so clouds far behind a jutsu no longer paint over it.

## 0.90.1 (2026-12-12)

Elemental jutsu now follow their ND20 shape and range.

- **Rays**: Katon: Hisen and Raiton: Raikōsen are now instant rays. A beam of flame or a crackling beam of lightning runs from your hands to the first creature or block on the line, instead of a small fast projectile.
- **Aimed at a target**: attack jutsu fly at the creature you are looking at, if one is near your aim and in range, as ND20 attacks do. They never home in, so a target that moves in time is missed.
- **Volleys**: each Katon: Hōsenka fireball and each Suiton: Hakisuitoge needle flies at a creature in front of you, best aimed first; extra shots double up on them. With nobody in sight they fan out straight ahead as before.
- **ND20 range**: Close jutsu (Kaen Shuriken, Raishuriken, Mizudama, Hakisuitoge, Kazegama) reach 2 blocks at Beginner plus 2 per mastery tier; Medium jutsu (Hisen, Raikōsen, Hōsenka, Reppūshō) 4 blocks plus 4 per tier. Kazegama's line never reaches past 6 blocks (30 ft). Range perks still add to this.
- Tooltips show each jutsu's target (aimed, ray or volley) and its range for your tier.
- `.jutsufx jutsu hisen` and `.jutsufx jutsu raikousen` play the new beams.
- Handbook: Chakra page explains aiming, rays, volleys and ranges.

## 0.90.0 (2026-12-12)

Fire and lightning get real glowing effects instead of flat coloured squares, and each fire and lightning jutsu its own look. They are drawn by a new effects renderer that only runs while an effect is on screen; if it ever fails, the game log says so and the old particles come back.

- **Plain fire bolts** fly as a glowing core with a trail of flickering flames (a 4-frame flame animation) and a few falling embers. Where they land they burst into a flash, an expanding ring of heat, flames and a little smoke.
- **Plain lightning bolts** fly as a blue-white jagged bolt that re-forms every 50 ms so it crackles, with a few sparks. Where they land they flash and throw short bolts out.
- **Chain lightning** now jumps to the next target as a crackling arc instead of a line of dots.
- **Katon: Gokakyu** (Grand Fireball) rolls out as glowing flames that fill the cone, and **Raiton: Denha** (Static Burst) as forked lightning fanning across it. The other Beatdown cones keep their particles for now.
- Standing close to a fire or lightning impact gives a short camera shake.
- Bolts use far fewer particles (a core, a trail and a few sparks instead of 5 to 20 particles a tick), and impact and cone effects are now made on each player's own game instead of being sent as particles by the server.
- New test command `.jutsufx fire | lightning | jutsu <code> | chain | cone fire | cone lightning | impact fire | impact lightning | particles | status` plays each effect in front of you, and `.jutsufx particles` switches back to the old particles to compare.
- Each fire and lightning jutsu now has its own look in flight instead of the same ball:
  - Katon: Kaen Shuriken is a spinning shuriken glowing red, trailing small flames.
  - Raiton: Raishuriken is a spinning shuriken glowing yellow, crackling with small yellow arcs.
  - Katon: Hisen is a long, thin streak of fire. Raiton: Raikōsen is a long, nearly straight beam of lightning.
  - Katon: Hōsenka fires a volley of smaller fireballs. The plain fire and lightning bolts keep the ball look.
- Handbook: Chakra page (how fire and lightning look) and Command cheat sheet (`.jutsufx`).

## 0.89.4 (2026-12-12)

- First person: clicking while sprinting (breaking grass, punching, swinging a tool) no longer shows your shoulders and sleeves on both sides of the screen. The ninja run's arms-back pose now steps aside the moment your hands do something, so you see the same hand swing as without the mod, and it comes back once your hands are free. Holding an item while sprinting in first person also keeps the normal held-item view.

## 0.89.3 (2026-12-12)

- Clones (Bunshin no Jutsu) now move in step with you. Their spot came from the server, which arrives a few tenths of a second late, so they started, stopped and turned after you did. Each screen now places them beside you every frame.

## 0.89.1 (2026-12-12)

- Clones (Bunshin no Jutsu) now play every animation exactly as you do, at the same moment. They used to start each animation from the beginning, walk at their own pace, and show some animations (among them parts of the ninja run) in a plain form without your blending, so they fell out of step with you and struck different poses.
- Clones now turn their body and head the way you do, and look up and down with you.
- Clones carry your name tag above their heads, as you do for other players, with the same rules: same range, hidden while you sneak, same name colour. Pointing at a clone shows your name instead of "Clone". Mist Servants do too.
- Handbook: Hand seals and casting page describes Clone.

## 0.88.0 (2026-12-12)

- Clones (Bunshin no Jutsu) now copy what you do: walking, running (the ninja run too), jumping, swinging, aiming and hand seals, instead of only walking. Mist Servants, which stay where they were put, still walk on their own.
- Clones hold whatever you hold in each hand, live, so a weapon or tool gives no hint which one is real. Mist Servants do too.
- Clones show the Sharingan or Byakugan look you had on when you cast them (red eyes, tomoe for your mastery, Byakugan veins), for as long as they last. Mist Servants do too.
- When you cast Bunshin you swap to a random free spot among your clones, with smoke where you stood, so you aren't always the one in the middle. Spots inside blocks or over a drop are skipped. Config `BunshinShuffleCaster` (default on) turns it off.

## 0.87.0 (2026-12-12)

Perks now work on kinds of jutsu (skill, subtype, descriptor, nature, clan) instead of single jutsu, so jutsu added later are covered too.

- **Wider perks**: Swift Seals, Long Reach and Chakra Density now cover every Ninjutsu (they only covered elemental jutsu). A nature's Power perk covers every jutsu of that nature: damage +10% per rank, or power +5% per rank for jutsu without damage (walls, mist, sensing). Heavy Hands covers every Taijutsu technique and no longer needs Hardened Fists. Iron Skin also cuts damage from thrown weapons and arrows.
- **Starter genjutsu fix**: Genjutsu Adept, Technique Focus, Eternal Genjutsu, Extend Technique, Genjutsu Flow and Quicken Illusion now work on the starter genjutsu (Ikaku, Shitsukentou, Shougenzou, Shikisosou, Shinheki, Jukusui, Mist Servant): their duration, range and area now grow with these perks.
- **New tabs**, shown once you know a jutsu of that kind:
  - Ninjutsu: Universal (Technique Focus, Quick Swap), Medical (Technique Focus, Healing Hands), Shadow (Technique Focus, Long Shadow). Each nature adds Affinity (cost -5% per rank) and Elemental Mastery (one mastery tier higher, level 35).
  - Taijutsu: Strike (Technique Focus, Flawless Form), Stance, Mobility, Punch (Hardened Fists, Combat Martial Arts at level 20), Kick (Whirlwind Legs), Armed (Weapon Focus).
  - Genjutsu: Universal (Technique Focus) and Fear (Dread).
  - Chakra Control: Mobility (Spring Legs, Quick Gather, Efficient Leap, Cloud Step, Fleet Foot, moved from Taijutsu), Body (Technique Focus, Innate Control at level 35), Spirit (Technique Focus).
  - Fuinjutsu: Seals (Technique Focus, Lasting Seals) and Advanced Seal (Technique Focus, Blood Mage at level 35: pay up to 5 health when short of chakra for a Fuinjutsu, never lethally).
- **New General perks**: Ninjutsu Adept, Taijutsu Adept and Harmony (experience and mastery +15% per rank; Genjutsu Adept now also gives +10%), Extend Technique and Widen Technique (Ninjutsu duration and area +25% per rank), Widen Technique (Genjutsu), One-Handed Seals (level 20: 15% more time per rank to weave seals, rank 2 makes seals automatic one mastery rank sooner), Heighten Technique for Ninjutsu and Taijutsu (level 35: one mastery tier higher), Specialist's Gaze Counter (Hidden Gaze does not work on you), Improved Chakra Pool (+3 max chakra, one rank at each of Chakra Control 20, 35 and 50) and Clan Heritage (your own clan's jutsu: power +5% and cost -5% per rank).
- **Level gates**: some perks open only at line level 20, 35 or 50; the perk's tooltip says which.
- **Drill**: on the Jutsu tab, a **+** beside a known, unmastered jutsu spends 1 spare point of its line for a quarter of a mastery rank.
- Leap and run costs now use Control Efficiency instead of Taijutsu Efficiency. Points spent on the five moved perks come back as Taijutsu points the first time you join.
- Fuinjutsu Adept's experience bonus now also applies to Fuinjutsu mastery.
- When a jutsu fits several kinds, only its best Technique Focus counts, and perks never bring a chakra cost below half.
- Perk tabs wrap onto a second row when there are many.
- Handbook: Skills and perks page describes the new tabs, level gates and Drill.

## 0.86.6 (2026-12-12)

- Clones (Bunshin no Jutsu and Mist Servant) can no longer appear as a human trader. Their backup look, used only if copying your model fails, is now the plain player body instead of a trader.
- If a clone appears before its caster has loaded on your screen, it still shows the caster's skin, face and hair, and puts on their clothes as soon as the caster loads, instead of showing an unpainted body.
- The game log notes each clone's look (model, skin parts and whether the caster was found), to help track down clones that don't look like their caster.

## 0.86.5 (2026-12-12)

- Support for Insulated Japanese Architecture (1.0.16), the fork of Japanese Architecture. Its mod id differs, so none of the Japanese Architecture fixes reached it. With the fork installed, half tatami from a rush mat over a plank can be crafted. The fork already seals rooms with its walls and already fixes the offset Shoji double door and the lacquer names, so those fixes stay off for it. Its Toro recipe is left as the fork makes it (8 lanterns).
- `/shinobi compat` reports either mod, and the "Other mods" handbook page lists the fork.

## 0.86.4 (2026-12-11)

- The Sharingan now shows its tomoe. While it is on, a small, faintly glowing crimson disc with black tomoe sits over each pupil, seen by everyone: 1 tomoe at Beginner and Novice, 2 at Apprentice and Adept, 3 at Expert and Master. The eye whites stay white instead of turning red.
- The Byakugan now shows raised veins beside the eyes, running toward the temples, while it is on, seen by everyone.
- Handbook: the Clans page describes the Sharingan's and Byakugan's looks and how to test each Sharingan stage.
- Mod info lists one version again (it had two, so the game and the build disagreed on the version).

## 0.86.0 (2026-12-11)

- Level-up jutsu offers no longer pop up a window during play. Chat mentions the offer, and it waits under **New technique** at the bottom of the Ninja Arts window's Overview tab with a **Decide** button. Decide later, Escape or the close button keep it waiting there. Joining the world reminds you in chat instead of opening the window.
- The offer window's **Later** button is now **Decide later**, and its note no longer says you can develop only one jutsu at a time (you can develop several).
- Handbook: Learning jutsu and Jutsu bar and Ninja Arts window pages describe the above.

## 0.85.0 (2026-12-11)

- Support for the Japanese Architecture mod (0.9.7). The fixes switch on only when that mod is installed and leave its files untouched:
  - Shoji, Garasu, plaster and Yakimatsu-ito walls seal a room. Their upper half let heat through, so buildings made with them never counted as rooms (cellars, greenhouses, warm rooms).
  - The Toro (stone lantern) recipe makes 1 lantern instead of 8.
  - Half tatami from a rush mat over a plank can be crafted (the recipe asked for a plank block, which doesn't exist).
  - The unfinished offset Shoji double door recipe is switched off; it named a door the mod doesn't have.
  - Resin Lacquer and Dark Resin Lacquer show their names inside barrels and buckets.
- New handbook page "Other mods" and admin command `/shinobi compat`: lists the active fixes.

## 0.84.4 (2026-12-11)

- The jutsu bar moves up to clear the chat window's tabs (General, Damage log and so on). It stays centred on the left edge when there is room and follows /chatsize and screen size changes.
- `/sa learn <player> teach|forget|offer|progress|lesson ... <jutsu>` read no jutsu name at all, so every teach failed with "Name a jutsu". Fixed; Fūinjutsu seals such as `jounoin` (Locking Seal, Jō no In) work by code, English or romaji like any other jutsu. The `offer` skill error now lists `fuinjutsu` too.

## 0.84.3 (2026-12-11)

- The hand-seal sound is back in the mod. 0.84.1 and 0.84.2 were missing the file, so finishing a seal sequence was silent.
- The seal sound now also plays when an automatically woven jutsu (Adept and up) goes off. It plays once per jutsu, never on each seal press.

## 0.84.2 (2026-12-11)

- Jutsu bar slots now match the vanilla hotbar: same 48 px slots, 3 px spacing, slot look and shaded panel.

## 0.84.1 (2026-12-11)

- Parchment and books now fit in the offhand slot, so the fude brush can paint Fūinjutsu seals on them as the handbook describes.
- Character window (C): the Traits tab opens Traits again. The Seals tab no longer took over its click.

## 0.84.0 (2026-12-11)

- Code cleanup to `standards.md`: real names and comments in every source file, one code style, no warning suppression. No gameplay change.
- Jutsu icons have a coloured ring per skill line (teal Chakra Control, gold Ninjutsu, green Taijutsu, purple Genjutsu, red Fūinjutsu), on the jutsu bar and in the Ninja Arts window.
- Cooldown sweep on the jutsu bar: a 40% dark shade over a jutsu's slot clears clockwise until it is ready again.
- Removed 4 unused icon files (old Enhanced Leap, old Switch Nature, and two held Beatdown variants).

## 0.83.0 (2026-12-10)
- Jutsu learning and XP pacing rework: skills cap at 50, XP curve 50 x L x L, 2 points per level, jutsu unlock by ND20 rank, several jutsu can be in progress at once. Library study removed.

## 0.82.x (2026-12-10)
- Chakra signatures, chakra traces and Sense Chakra; the last 3 starter Fūinjutsu.
- New Legs gear slot (trousers and leg armour); Waist holds only waist gear.
- Yoso Fūin is a Basic technique, known by everyone.

## 0.81.0 / 0.80.x (2026-12-10)
- Painted seals and 6 starter Fūinjutsu.
- 8 starter Genjutsu and non-lethal strain; rank-1 starter Genjutsu open at Genjutsu 0.

## 0.79.0 (2026-12-09)
- Enhanced Leap merged into Chakra Leaping (double-tap charged leap).

## 0.76.0 to 0.78.0 (2026-12-09)
- Dye clothing and armour, then pixel painting of gear with the fude brush.
- Village Hall window (key L): village, clan and home tabs.

## 0.73.0 to 0.75.x (2026-12-09)
- Water Walking leaves ripple footprints with a splash sound.
- Mod clothing no longer hides hair or facial hair.
- No on/off popups for jutsu.
- Admin command `/shinobi unstick <player>`.
- Inventory icons centred.

## 0.69.0 to 0.72.0 (2026-12-08)
- Clay masks: lie flat in ground storage, cover the full face, icon fixes, shared trace image with resize and move.
- Real burrowing Underground Displacement and Headhunter; old bare-hand mining renamed Soften Stone.

## 0.57.0 to 0.68.x (2026-12-06 to 12-08)
- Instructors, village and clan libraries, ancient scrolls; hidden villages phase 2 (player clans, land parcels, permit pass); Shinobi character class; custom village headband emblems; clay casting molds; one paintable Kage hat; in-game handbook (H); all known natures usable at once; Elemental Beatdown cone jutsu; Descriptors and faster XP; clan wave 1 (Yuki, Hoshigaki, Hyūga); nature icons; mod icon; paintable clay masks with eye holes.

## 0.47.0 to 0.56.x (2026-11-28 to 12-06)
- Wind utility jutsu, version-aware knockback, Nara Shadow Possession, Chakra Leaping, clans (Uchiha, Hyūga, Akimichi, Inuzuka, Yamanaka), shinobi clothing, snake summoning, headband wear styles, Fūinjutsu as its own skill line with perks.

## Up to 0.46.x (2026-11)
- Core systems: chakra, hand seals, Ninjutsu / Taijutsu / Genjutsu skill lines with mastery, natures, elemental jutsu, ninja tools, temporary terrain jutsu, hidden villages phase 1, one mod zip for game 1.22 and 1.23.
