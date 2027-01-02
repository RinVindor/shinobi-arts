#!/usr/bin/env python3
"""Shinobi Arts in-game handbook guide pages (the H key, Guides tab).

Single source of truth for the pages. Run from the source root:

    python3 tools/handbook_pages.py

It rewrites resources/assets/shinobiarts/config/handbook/*.json and the block of
handbook-sa-* keys in resources/assets/shinobiarts/lang/en.json (between the
"handbook-sa-begin" and "handbook-sa-end" marker keys). Edit the text below, not the output.

Each page = one feature, so a change to a feature edits one page.
See HANDBOOK.md for the feature -> page map. Text uses vanilla handbook markup:
<strong>, <i>, <br>, <a href="handbook://pagecode">, <a href="handbooksearch://item name">.
"""
import json, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CFG = os.path.join(ROOT, "resources/assets/shinobiarts/config/handbook")
LANG = os.path.join(ROOT, "resources/assets/shinobiarts/lang/en.json")


def link(code, text):
    return '<a href="handbook://shinobiarts-%s">%s</a>' % (code, text)


def ni(code):
    """Inline nature/release icon (VTML tag registered by NatureIconsClient)."""
    return "<natureicon>" + code + "</natureicon>"


def img(key, height=220):
    """Decorative centered picture from textures/handbook/ (VTML tag registered by NatureIconsClient). Put it after a <br>."""
    return '<saimage height="' + str(height) + '">handbook/' + key + "</saimage>"


def find(q, text=None):
    return '<a href="handbooksearch://%s">%s</a>' % (q, text or q)


# (file order, code, title, text). Title starts "Shinobi Arts:" so the pages group together.
PAGES = [
    ("00", "start", "Shinobi Arts: Start here",
     "<strong>Welcome to Shinobi Arts</strong><br><i>Chakra, hand seals and jutsu in Vintage Story.</i><br><br>"
     "This is a short guide for new players. Each page covers one feature, so jump to what you need.<br><br>"
     "<strong>Your first ten minutes</strong><br>"
     "1. At character creation pick the <strong>Shinobi</strong> class (see " + link("class", "Shinobi class") + ").<br>"
     "2. When the game asks, choose your <strong>chakra nature</strong> (Fire, Water, Earth, Wind or Lightning). It is permanent.<br>"
     "3. Press <strong>K</strong> to open the Ninja Arts window and look at the Overview tab. See " + link("window", "Jutsu bar and Ninja Arts window") + ".<br>"
     "4. Use your starting jutsu with <strong>Shift + 1, 2, 3...</strong>. Most jutsu need hand seals: press the seal keys shown on screen. See " + link("seals", "Hand seals and casting") + ".<br>"
     "5. Your blue chakra bar drains when you cast. Sit still to meditate and refill it. See " + link("chakra", "Chakra") + ".<br>"
     "6. Training raises your skills, and every level gives two points for perks. See " + link("skills", "Skills and perks") + ".<br><br>"
     "<strong>All pages</strong><br>"
     + link("class", "Shinobi class") + "<br>"
     + link("chakra", "Chakra") + "<br>"
     + link("seals", "Hand seals and casting") + "<br>"
     + link("voice", "Voice casting (optional)") + "<br>"
     + link("window", "Jutsu bar and Ninja Arts window") + "<br>"
     + link("skills", "Skills and perks") + "<br>"
     + link("genjutsu", "Starting Genjutsu") + "<br>"
     + link("fuinjutsu", "Fuinjutsu seals") + "<br>"
     + link("sensing", "Sensing and hiding chakra") + "<br>"
     + link("learning", "Learning jutsu") + "<br>"
     + link("tools", "Ninja tools and crafting") + "<br>"
     + link("molds", "Clay molds") + "<br>"
     + link("gear", "Clothing and gear") + "<br>"
     + link("villagehall", "Village Hall (L)") + "<br>"
     + link("masks", "Clay masks and painting") + "<br>"
     + link("villages", "Villages") + "<br>"
     + link("clans", "Clans and land parcels") + "<br>"
     + link("headband", "Headbands and emblems") + "<br>"
     + link("kagehat", "The Kage hat") + "<br>"
     + link("world", "Jutsu and the world") + "<br>"
     + link("compat", "Other mods") + "<br>"
     + link("npcs", "Rogue ninja and camps") + "<br>"
     + link("commands", "Command cheat sheet")),

    ("01", "class", "Shinobi Arts: Shinobi class",
     "<strong>The Shinobi class</strong><br>"
     "Pick <strong>Shinobi</strong> when you create your character. It is a normal Vintage Story class, shown with the others.<br><br>"
     "<strong>What it gives you</strong><br>"
     "+5 maximum chakra.<br>"
     "Chakra regenerates 25% faster.<br>"
     "+5% experience in all five ninja skills.<br>"
     "<strong>Shinobi Arsenal</strong>: only Shinobi can craft " + find("explosive tag") + ", " + find("smoke bomb") + " and " + find("flash bomb") + ".<br>"
     "Lean frame: -2.5 maximum health.<br>"
     "Unarmoured style: heavy armour slows you 25% more.<br><br>"
     "<strong>Starting clothes</strong><br>"
     "Plain shinobi shirt and pants, blue sandals and white arm wraps. No weapons, armour or headband: make those yourself.<br><br>"
     "<strong>Other classes</strong><br>"
     "By default any class may use ninja arts. A server can switch this so that only Shinobi can. If your jutsu are greyed out with a message about class, that switch is on.<br><br>"
     "<i>Next: " + link("chakra", "Chakra") + "</i>"),

    ("02", "chakra", "Shinobi Arts: Chakra",
     "<strong>Chakra</strong><br>"
     "Chakra is the energy behind almost everything: jutsu, leaps, water walking, even Taijutsu strikes. Your blue chakra bar sits on the HUD.<br>"
     + img("chakra-moulding-normal") + "<br>"
     "<strong>Pool size</strong><br>"
     "You start with 10 (15 as a Shinobi). It grows as you use jutsu and train, up to a cap of 200.<br><br>"
     "<strong>Regeneration</strong><br>"
     "Slow by design: about 0.05 per second, plus more from Chakra Control levels and the Focused Breath perk.<br>"
     "<strong>All regeneration pauses for 10 seconds</strong> after you spend chakra, take damage or hit a player.<br><br>"
     "<strong>Meditation</strong><br>"
     "Sit on the ground and stay perfectly still for about 10 seconds. You start meditating and chakra comes back 5 times faster, and you train Chakra Control. Taking damage breaks it. The Quiet Mind and Still Waters perks shorten the wait and boost the effect.<br><br>"
     "<strong>Running dry</strong><br>"
     "If a jutsu you have switched on (like Chakra Running) runs out of chakra, it turns off. A jutsu cast with too little chakra simply will not go off.<br><br>"
     "<strong>Recovering faster</strong><br>"
     "A " + find("soldier pill") + " restores chakra and keeps hunger away.<br><br>"
     "<strong>Natures</strong><br>"
     "You choose your first nature at the start. At Ninjutsu level 5 you may learn a second, and at level 13 a third: open a slot, then meditate in the right place until the attunement bar in the Overview tab fills. " + ni("fire") + "Fire: next to fire or lava. " + ni("water") + "Water: beside water. " + ni("earth") + "Earth: deep underground. " + ni("wind") + "Wind: high on a mountain. " + ni("lightning") + "Lightning: outside in a heavy storm.<br>"
     "Each nature and release has its own emblem. It shows on the Overview tab of the Ninja Arts window and on its nature filters.<br>"
     "<strong>Every nature you know works at the same time.</strong> There is no active nature and nothing to switch: all of a nature's jutsu are open to you, each with its own key and cooldown.<br><br>"
     "<strong>Elemental Beatdown</strong><br>"
     "Each nature you know has a C-rank <strong>cone</strong> jutsu that hits everything in front of you: Katon: Gokakyu (Grand Fireball), Suiton: Mizurappa (Crushing Water Wave), Doton: Doronami (Mud Wave), Futon: Gufuran (Tornado Slicer) and Raiton: Denha (Static Burst). They open at <strong>Ninjutsu level 3</strong>. You do not have to find or learn them: when you reach level 3 (or later learn a new nature) a message tells you which one you can now use, and it goes on an empty jutsu bar slot (Shift+3 or Shift+4 first). Each costs 3 chakra and needs hand seals. Before that, train Ninjutsu with the academy jutsu (Clone, Transformation, Body Replacement) and the other elemental jutsu you learn.<br>"
     "Mastery makes it stronger: the cone is 2 blocks long at Beginner and grows 2 blocks per tier to 12 blocks at Master, and the damage grows with each tier. The tooltip shows the numbers for your tier.<br>"
     "Walls and blocks stop the cone: a target you cannot see is not hit.<br>"
     "Katon: Gokakyu rolls out as a wall of anime-style fireballs that turns into dark smoke and leaves scorch marks and small flames burning on the ground, Raiton: Denha as forked lightning that fans across the cone, and Suiton: Mizurappa as streams of water gushing out like a fire hose that crash down into one long puddle, and Futon: Gufuran as blades of wind slicing out through the cone inside spinning rings of air. The other cones still use their coloured particles.<br><br>"
     "<strong>Aiming elemental jutsu</strong><br>"
     "As in ND20, attack jutsu are aimed at a target: they fly at the creature you are looking at, if one is close to your aim and in range, but they never home in, so a target that moves in time is missed. Their range follows ND20: Close jutsu (Kaen Shuriken, Raishuriken, Mizudama, Hakisuitoge, Kazegama) reach 2 blocks at Beginner and 2 more per mastery tier, Medium jutsu (Hisen, Raikosen, Hosenka, Reppusho) 4 blocks plus 4 per tier. Kazegama never reaches past 6 blocks.<br>"
     "Hisen and Raikosen are <strong>rays</strong>: an instant beam from your hands that strikes the first creature on it. Hosenka fireballs and Hakisuitoge needles are a <strong>volley</strong>: each shot flies at a different creature in front of you, and extra shots double up on them.<br><br>"
     "<strong>How elemental jutsu look</strong><br>"
     "Each fire and lightning jutsu has its own look: Kaen Shuriken is a spinning shuriken glowing red, Raishuriken a spinning shuriken crackling with yellow lightning, Hisen a beam of flame, Raikosen a crackling beam of lightning, and Hosenka a volley of small fireballs. Plain fire bolts fly as a glowing core with a trail of flickering flames and falling embers, and burst into a flash, a ring of heat, flames and a little smoke where they land. Plain lightning bolts fly as a blue-white jagged bolt that crackles as it moves, flash and throw short bolts where they land, and chain lightning jumps to the next target as a real arc. Standing close to a landing jutsu gives your view a short shake.<br>"
     "Fire jutsu look like the anime's flames: saturated orange and yellow with swirl curls. A fire bolt flies as a rolling ball of flame shedding curling scraps, and bursts into a bright fireball that turns into thick dark smoke, throws flaming scraps and leaves a scorched patch with small flames burning for a few seconds (only a look: real fire needs the server's fire jutsu setting).<br><br>"
     "Water jutsu look like water, not light: Mizudama flies as a wobbling sphere shedding droplets, Hakisuitoge needles as thin glinting jets, and Suikodan as a shark made of water pushing a bow wave of foam. Where water lands it throws up a crown of spray and droplets and leaves a puddle of standing water spreading on the ground that fades after a few seconds. Water takes the light of its surroundings, so it is dark at night. Water jutsu also put out fire where they land, as rain does: grass and forest fires, campfires, forges and torches, and burning creatures they hit; Mizurappa douses fires along its whole cone. Fire jutsu light firepits, forges and torches where they land. Only if the server turns on the config switch FireJutsuIgnitesBlocks (off by default, or an admin types /shinobi firejutsu on) do they also set grass, wood and other things that burn alight. See " + link("world", "Jutsu and the world") + " for everything else jutsu do to blocks. Kirigakure no Jutsu (Hidden Mist) grows wider and taller with each mastery tier, twice as wide at Master.<br><br>"
     "Wind jutsu look like the anime's wind: see-through white air. Kazegama flies as a big crescent blade of wind facing its target, leaving a trail of fading blades, Reppusho as a ball of swirling air pushing rings along its path, and a wind hit bursts out in a ring of air with crossing slashes, kicking up dust and leaves. Kamaitachi sends low blades of wind sweeping across the ground, and Ichijin is a broad gust of swirling rings, curls of air and leaves.<br><br>"
     "<strong>Futon: Dai Tatsumaki no Jutsu (Great Tornado Technique)</strong>, B rank: raises a tornado where you aim. It drifts on along your aim for a few seconds, pulls creatures in, lifts and spins them, cuts everyone inside (players too, though players are not lifted) and flings the creatures out when it dies. It tears up grass and flowers under it. Mastery makes it wider and longer-lasting.<br><br>"
     "Earth jutsu make their stone from a brown, anime-style jutsu rock, easy to tell from the world's own stone (it drops nothing when broken), and throw up soil from the ground they hit. An earth bolt flies as a tumbling boulder of stone trailing dust and dropping clods of dirt, and bursts into rocks that bounce and settle, with a cloud of dust and a dark crack in the ground. Doton: Doheki's Earth Split splits the ground under the creature you aim at (or where you look), bursts spires of solid rock up in a ring around the spot that stand for a few seconds as real stone you can climb or hide behind, then crumble, throws rocks up into the air and rolls out a wall of dust. Doton: Tojun's Earth Shield covers you in a thin layer of stone for as long as it holds. Doronami pours out a heavy wave of brown mud carrying lumps of earth.<br><br>"
     "<strong>Nature bloodlines (Kekkei Genkai)</strong><br>"
     "Some bloodlines mix two natures into a release: " + ni("ice") + "Ice (Water + Wind), " + ni("wood") + "Wood (Earth + Water), " + ni("lava") + "Lava (Fire + Earth), " + ni("boil") + "Boil (Fire + Water), " + ni("storm") + "Storm (Lightning + Water), " + ni("scorch") + "Scorch (Fire + Wind) and " + ni("dust") + "Dust (Fire + Wind + Earth). A holder knows its natures without using the level 5 and 13 slots, and gets the release's own beatdown jutsu (also from Ninjutsu level 3): Hyoton: Hyokaimen, Mokuton: Sashiki, Yoton: Yokai, Futton: Komu, Ranton: Raiunkuha, Shakuton: Kajosatsu, Jinton: Genkai Hakuri. For now an admin grants these bloodlines.<br><br>"
     "Fire beats Wind, Wind beats Lightning, Lightning beats Earth, Earth beats Water, Water beats Fire. A jutsu whose nature beats a player's <strong>first</strong> nature hits them harder.<br>"
     + img("chakra-moulding-senjutsu", 200)),

    ("03", "seals", "Shinobi Arts: Hand seals and casting",
     "<strong>Casting a jutsu</strong><br>"
     "Press the jutsu's hotkey (<strong>Shift + number</strong>, see " + link("window", "the jutsu bar") + "). Taijutsu and a few simple jutsu go off at once. Most others need <strong>hand seals</strong>.<br><br>"
     "<strong>Weaving seals</strong><br>"
     "A strip of seals appears across the screen. Press the key for each seal, in order, before the timer runs out:<br>"
     "1 Rat, 2 Ox, 3 Tiger, 4 Hare, 5 Dragon, 6 Snake, 7 Horse, 8 Ram, 9 Monkey, 0 Bird, - Dog, = Boar.<br>"
     "When the last seal is formed, the seal sound plays once as the jutsu goes off. Jutsu you weave automatically (see below) play it as they go off too.<br>"
     "A wrong seal or a slow hand makes the jutsu <strong>fizzle</strong> and you lose half its chakra. Press <strong>Escape</strong> to cancel for free.<br><br>"
     "<i>You can also say jutsu names and seals out loud: see " + link("voice", "Voice casting") + ".</i><br><br>"
     "<strong>How many seals?</strong><br>"
     "By rank: E 3, D 3, C 5, B 6, A 8, S 10. Each jutsu has a fixed sequence, shown in its tooltip in the Ninja Arts window. Seals are always the same, so you can memorise them.<br><br>"
     "<strong>Time per seal</strong><br>"
     "1.2 seconds, plus 0.3 for every mastery rank of that jutsu.<br><br>"
     "<strong>Mastery</strong><br>"
     "Using a jutsu trains it from Beginner to Master. At <strong>Adept</strong> you perform its seals automatically (the animation plays, no keys needed). Other players nearby can see the seals you form.<br><br>"
     "<strong>Toggles</strong><br>"
     "Some jutsu stay on (Chakra Running, Water Walking, Byakugan). Press the key again to turn them off. They only drain chakra while in use.<br><br>"
     "<strong>Water Walking</strong> lets you stand, walk and run on water (hold Sneak to sink in). Your steps still disturb the surface: each step leaves a ripple and a little splash, sprinting kicks up more, and landing a jump makes a big splash. The better your mastery, the lighter your step and the smaller the ripples. Other players see your ripples too. Each part (rings, splashes, sound, the faint ripple while standing still) can be switched off in ModConfig/shinobiarts.json (WaterRipple...).<br><br>"
     "<strong>Tree Climbing</strong> lets you run on walls and trees as fast as on the ground. Move into the wall to take hold. Looking at it, forward runs up, back runs down, left and right run along it; with no keys you stand still on it. Jump kicks you off the way you look, or back away from the wall if you look at it, and a second press in the air is a charged leap or a branch leap. Sneak lets go. You run on over the top edge, and from water straight up a wall and back. Walking past a wall costs nothing. A hard hit knocks you off. Mastery makes you up to 25% faster.<br><br>"
     "<strong>Clone</strong> (Bunshin no Jutsu) makes copies of you that stand beside you and follow you. To everyone watching they are you: they wear your clothes, hold what you hold, have your eyes (Sharingan or Byakugan if it was on) and move exactly as you do, at the same moment: walking, running, jumping, swinging, aiming and weaving seals, turning their body and head and looking up or down as you do. They carry your name tag too, with the same rules as yours (hidden while you sneak), and pointing at one shows your name. When you cast it you may swap places with one of them. Any hit makes a clone vanish in smoke.<br><br>"
     "<i>Taijutsu never uses hand seals.</i>"),

    ("04", "window", "Shinobi Arts: Jutsu bar and Ninja Arts window",
     "<strong>The jutsu bar</strong><br>"
     "Ten slots down the left side of the screen, the same size and look as the vanilla hotbar, bound to <strong>Shift + 1</strong> to <strong>Shift + 0</strong>. A slot lights gold while its jutsu is switched on, and also while Earth Shield holds, a Taijutsu strike is readied or Body Replacement is primed. This is the only on/off sign: no message pops up when a jutsu starts or stops, or when you begin meditating. It sits as near the middle of the left edge as it can while staying clear of the chat window and its tabs, and moves up by itself if you make the chat taller (/chatsize) or the screen smaller. It is always shown; <strong>F4</strong> hides it with the rest of the HUD. You can rebind the keys in the game's controls.<br><br>"
     "<strong>Icon borders</strong>: every jutsu icon has a coloured ring that shows its skill line: <strong>teal</strong> Chakra Control, <strong>gold</strong> Ninjutsu, <strong>green</strong> Taijutsu, <strong>purple</strong> Genjutsu, <strong>red</strong> Fūinjutsu. The same rings show in the Ninja Arts window.<br>"
     "<strong>Cooldowns</strong>: after you use a jutsu, a dark shade covers its slot and clears clockwise from the top, like a clock hand. When the whole icon is clear, the jutsu is ready again.<br><br>"
     "<strong>The Ninja Arts window</strong><br>"
     "Press <strong>K</strong> (rebindable). Four tabs:<br>"
     "<strong>Overview</strong>: chakra, your natures (with their emblems) and attunement progress, bloodline, jutsu you are developing or studying, unspent points, and any new technique waiting for your decision (" + link("learning", "Learning jutsu") + ").<br>"
     "<strong>Skills</strong>: the five skill lines and their perk trees. Click a skill to see its perks. See " + link("skills", "Skills and perks") + ".<br>"
     "<strong>Jutsu</strong>: every jutsu you can learn. Filter by skill line and sub-category (for Ninjutsu, by nature). Hover a row for a plain description. Hover the small rank boxes to preview what each mastery rank does. Locked jutsu say why.<br>"
     "Each jutsu's tooltip has a <strong>Type</strong> line, for example <i>Taijutsu (Strike) [Punch]</i>: the skill line, its subtypes in round brackets, and its <strong>descriptors</strong> in square brackets.<br>"
     "<strong>Hotbar</strong>: click a slot, then a jutsu, to put it on that Shift + number key. Clear slot empties it.<br><br>"
     "<strong>Descriptors</strong><br>"
     "Descriptors say what a jutsu is made of and some come with a rule:<br>"
     "<strong>Armed</strong>: needs a weapon in your hand (Shuriken Barrage draws its own shuriken).<br>"
     "<strong>Punch</strong>: needs empty hands (Iron Fist, Gentle Fist and the Eight Trigrams palms).<br>"
     "<strong>Kick</strong>: cannot be used while a shadow holds your legs.<br>"
     "<strong>Grapple</strong>: needs a free hand.<br>"
     "<strong>Armor</strong>: only one armor jutsu at a time; starting one ends the other.<br>"
     "Element descriptors name what a jutsu is made of: Fire, Water, Earth, Wind and Electric for the five natures, and each release is its own element (Ice, Wood, Lava, Boil, Storm, Scorch, Dust). Cold, Acid, Sonic and Force cover other kinds of damage. Fear and Mind-Affecting mark illusions of the mind, Summoning marks summons, and Hijutsu and Kinjutsu mark clan secrets and forbidden jutsu."),

    ("05", "skills", "Shinobi Arts: Skills and perks",
     "<strong>Five skill lines</strong><br>"
     "<strong>Chakra Control</strong>: your chakra pool and regeneration, and chakra movement: Chakra Leaping (double-tap jump and hold for a charged leap, leaps from branch to branch, plus softer landings), Chakra Running, Water Walking, Tree Climbing and Chakra Swimming. It also gains a share (10%) of the experience from every other line.<br>"
     "<strong>Ninjutsu</strong>: elemental and general jutsu. Unlocks extra natures.<br>"
     "<strong>Taijutsu</strong>: strikes, stances and body techniques. Costs chakra only.<br>"
     "<strong>Genjutsu</strong>: illusions.<br>"
     "<strong>Fuinjutsu</strong>: sealing. Also earns experience when you write scrolls.<br><br>"
     "<strong>Leaping from branch to branch</strong><br>"
     "Part of Chakra Leaping. In the air, or standing on a tree limb, a ring marks the limb nearest to where you look; it shows through leaves and only you see it. Press jump, double-tap for the charged leap, then press jump a third time to leap to the marked limb. From a limb the second press is enough. Keep holding jump to go on to the next limb after each landing: look where you want to go. Let go of jump to stop on the limb. Press Sneak in mid-leap to drop.<br>"
     "Trees must have grown naturally and be at least 8 blocks tall. You can land on logs, on the branchy leaves around them, and on the slim branches some tree mods grow (not on the thinnest twigs; tips that point straight up are a last choice). You pass through leaves and twigs on the way, but not through trunks, thicker branches or rock; if a branch is in the way, the leap goes higher over it. When no limb you look at can be reached, one further to the side is marked if it leads on the way you look. Beginners reach 8 blocks across and 4 up; each mastery rank of Chakra Leaping adds 2 across and 1 up (Master: 18 and 9). Down is always up to 10.<br>"
     "A leap costs 0.8 chakra at Beginner and less with mastery, and the landing never hurts. For 10 seconds after you hit someone or are hit it costs double, and at least 1. A grey ring means too little chakra. A hit of 3 damage or more knocks you out of the leap, and you cannot leap while a jutsu holds you in place.<br><br>"
     "<strong>Seeing through leaves</strong><br>"
     "While you are in a tree, leaves within 10 blocks turn see-through on your screen, so you can see the next branch. Trunks and branches stay solid. It needs no jutsu and works in every camera view. Type .leafview range &lt;blocks&gt; or .leafview opacity &lt;percent&gt; to change it (30 percent is the start value, 0 hides nearby leaves, 100 leaves them as usual), and .leafview off or .leafview on to switch it.<br><br>"
     "<strong>Running and standing still</strong><br>"
     "Sprinting forward puts your arms back in the ninja run. In first person they give way to your hands as soon as you click or use something. Stand still with an empty hand and your character now and then yawns, stretches or looks around, as in the base game; moving, jumping, clicking, weaving hand seals or leaping ends it at once. To hide your own in first person, set FirstPersonIdleAnimations to false in shinobiarts.json.<br><br>"
     "<strong>Levels</strong><br>"
     "Each line runs from level 0 to 50. Using jutsu in that line gives experience: casting pays about 1 experience per chakra spent, hits pay extra, and jutsu that stay on pay while they are in use. Reaching a level costs 50 x level x level experience in total (level 10: 5,000, level 25: 31,250, level 50: 125,000). Steady practice gives about 1,250 experience an hour, so level 50 takes about 100 hours in each line (about 500 hours for all five). Fuinjutsu has fewer ways to train, so its experience counts x1.5.<br>"
     "A server can make a line slower or faster with the config option <strong>XpRequiredMultiplier</strong> (one value per line, 1 = the normal pace, 2 = twice the experience). Jutsu still unlock at the same levels.<br>"
     "<i>Version 0.83.0 moved every line to the 0-50 scale. Players keep their experience; levels are worked out again from it, perks already bought stay, and every jutsu they already knew stays known.</i><br><br>"
     "<strong>Max health</strong><br>"
     "Training toughens you for good. Every Taijutsu level adds 0.3 maximum health and every level of the other four lines adds 0.1: level 10 in all five gives +7, level 50 in all five gives +35. The <strong>Toughness</strong> perk (Taijutsu, General tab) adds 2 more per rank, up to +6. Health from declined jutsu offers and from good food comes on top. The Skills tab shows how much your training has given you.<br>"
     "A server can change the amounts with MaxHealthPerTaijutsuLevel, MaxHealthPerOtherSkillLevel and ToughnessHealthPerRank in shinobiarts.json.<br><br>"
     "<strong>Perks</strong><br>"
     "Each level gives <strong>two ability points</strong> in that line. Open the Skills tab, click a line, then click a perk to spend a point (a dot next to the line means unspent points). Perks have ranks and some need earlier perks. Hover for what they do and why one is locked.<br>"
     "Perks work on <strong>kinds</strong> of jutsu, not single jutsu, so a jutsu you learn later is covered too. Each line has a <strong>General</strong> tab for the whole line, then tabs for its kinds, which appear once you know a jutsu of that kind (or own a perk there):<br>"
     "- <strong>Ninjutsu</strong>: Universal (Clone, Transformation, Body Replacement), Medical, Shadow, and one tab per nature you have. Swift Seals, Long Reach and Chakra Density now cover every Ninjutsu; a nature's Power perk covers every jutsu of that nature.<br>"
     "- <strong>Taijutsu</strong>: Strike, Stance, Mobility, Punch, Kick, Armed and Shurikenjutsu.<br>"
     "- <strong>Genjutsu</strong>: Universal, Compulsion, Doujutsu, Phantasm and Fear.<br>"
     "- <strong>Chakra Control</strong>: Mobility (the leap and run perks), Body and Spirit.<br>"
     "- <strong>Fuinjutsu</strong>: Seals, Advanced Seal, Summoning and Explosive Tags.<br>"
     "Most kinds have a <strong>Technique Focus</strong> perk (stronger and cheaper jutsu of that kind). Each line also has an <strong>Adept</strong> perk (Harmony for Chakra Control) that makes its experience and jutsu mastery grow faster. A clan member can take <strong>Clan Heritage</strong> for their own clan's jutsu. When a jutsu fits several kinds, only its best Technique Focus counts. Perks never bring a chakra cost below half.<br>"
     "<strong>Level gates</strong>: the strongest perks open at line level 20, 35 or 50 (for example One-Handed Seals at Ninjutsu 20, Heighten Technique at 35, and one rank of Improved Chakra Pool at each of Chakra Control 20, 35 and 50). Hover a perk to see the level it needs.<br>"
     "<strong>Drill</strong>: spare points can go into a jutsu instead. On the Jutsu tab a small <strong>+</strong> shows beside any jutsu you know that is not mastered while its line has a spare point; click it to spend 1 point for a quarter of a mastery rank.<br>"
     "<i>Version 0.87.0 moved Spring Legs, Quick Gather, Efficient Leap, Cloud Step and Fleet Foot from Taijutsu to Chakra Control. Points spent on them come back as Taijutsu points the first time you join.</i><br><br>"
     "<strong>Jutsu mastery</strong><br>"
     "Separate from skill levels: every jutsu has ranks Beginner, Novice, Apprentice, Adept, Expert, Master. Using it trains it, making it stronger, faster to weave, and at Adept automatic."),

    ("06", "learning", "Shinobi Arts: Learning jutsu",
     "<strong>How you get new jutsu</strong><br>"
     "Every jutsu has a rank from the Naruto d20 rules, and it can be learned once your level in its line reaches that rank (a rank 5 Ninjutsu needs Ninjutsu 5). Some also need a level in another line (Mystical Palm also needs Chakra Control 6). Rank 1 jutsu, such as the academy three, the first jutsu of each nature, Tree Climbing, Water Walking and the first Genjutsu, are known by everyone from level 0. Your own nature's Elemental Beatdown opens at Ninjutsu 3.<br><br>"
     "<strong>Level-up offers</strong><br>"
     "Every time a line levels up you may be offered one jutsu from a small pool of common jutsu (1 to 4 per rank). Accept to start developing it: it is learned once it has rank x 300 development points. Every point of chakra you spend on jutsu of the same line gives 1 point (a Ninjutsu that costs 4 chakra gives 4 points to every Ninjutsu you are developing), switched-on jutsu included. Chakra you regain while meditating counts for every jutsu you are developing, whatever its line, and is added when you stand up. You can develop several at once. Hover a bar under <strong>Developing</strong> in the Overview tab to see its exact points. If you decline you get a reward instead (chakra, health or a perk point).<br>"
     "An offer never pops up while you play. A message in whichever chat tab you have open tells you about it, and it waits under <strong>New technique</strong> at the bottom of the Overview tab of the Ninja Arts window (K). Click <strong>Decide</strong> there when you have time. <strong>Decide later</strong> or closing the window keeps it waiting. <strong>/jutsu offer</strong> opens it too; <strong>/jutsu status</strong> shows progress.<br><br>"
     "<strong>Teachers and scrolls</strong><br>"
     "Most jutsu are never offered on level-up. You learn them from a teacher or from a scroll, and you can learn only <strong>one at a time</strong> that way: a teacher's jutsu and a scroll's jutsu share one study slot. <strong>/jutsu abandon</strong> gives up the jutsu in the slot (its progress is lost).<br><br>"
     "<strong>Jutsu types</strong><br>"
     "<strong>Open</strong>: anyone can learn it. <strong>Secret</strong>: first discoverer's village owns it; only its members can be taught. <strong>Forbidden</strong>: the Kage must approve you. <strong>Clan</strong>: for that clan's members. <strong>/jutsu check &lt;jutsu&gt;</strong> shows what is needed.<br><br>"
     "<strong>Being taught</strong><br>"
     "Stand within 16 blocks of a teacher who knows the jutsu. They type <strong>/jutsu teach &lt;you&gt; &lt;jutsu&gt;</strong> (or you ask with <strong>/jutsu ask &lt;teacher&gt; &lt;jutsu&gt;</strong>), you <strong>/jutsu accept</strong>. Lessons take rank x 20 minutes (faster with a skilled teacher) and cost chakra for both. Stay in range. <strong>/jutsu stop</strong> ends a lesson and keeps progress.<br><br>"
     "<strong>Instructors</strong><br>"
     "A village's Kage or Advisors can name <strong>Academy instructors</strong> (<strong>/jutsu instructor add &lt;player&gt;</strong>). Instructors teach up to 4 students at once, 50% faster inside their own village.<br><br>"
     "<strong>Scrolls</strong><br>"
     "<strong>Ancient scrolls</strong> (sealed) turn up in ruins and from treasure-hunter traders. Right-click one to break the seal and find which jutsu it holds. To read a written scroll, meditate with it in hand: the scroll is destroyed as you read it, and then you meditate for rank x 30 minutes to absorb the jutsu.<br>"
     "You can also write a jutsu you know: craft a blank technique scroll (2 parchment and a stick), hold it, and use <strong>/jutsu write &lt;jutsu&gt;</strong> (needs an ink and quill, costs 20 chakra, trains Fuinjutsu).<br><br>"
     "<strong>Libraries</strong><br>"
     "Villages and clans keep scrolls in libraries: <strong>/jutsu library list</strong>, <strong>donate</strong> (a written scroll in hand), <strong>borrow &lt;jutsu&gt;</strong> inside your village (or within 24 blocks of the spot set with <strong>place</strong>). Only members who could learn the jutsu may borrow it, and reading the borrowed scroll destroys it. Use <strong>/jutsu library clan ...</strong> for the clan library."),

    ("07", "tools", "Shinobi Arts: Ninja tools and crafting",
     "<strong>Ninja tools</strong><br>"
     "All metal tools come in copper, tin bronze, bismuth bronze, black bronze, iron, meteoric iron and steel. Better metal, better tool. Smith them at an anvil, or <a href=\"handbook://shinobiarts-molds\">cast them in clay molds</a>.<br><br>"
     "<strong>Kunai</strong><br>"
     "Smith a kunai blade, then combine it with flax twine. Stab with it, or <strong>hold right-click and release to throw</strong>. Thrown kunai can be picked up again.<br>"
     "<strong>Shuriken</strong><br>"
     "Smith 4 from one ingot. A light tap of right-click throws one, and they are left behind to pick up.<br>"
     "<strong>Senbon</strong><br>"
     "Smith 16 from one ingot. Very fast, light damage, and a volley all land.<br>"
     "<strong>Fuma shuriken</strong><br>"
     "Huge folding shuriken from two ingots. Slow wind-up, hits far harder.<br>"
     "<strong>Makibishi</strong><br>"
     "Spiked caltrops: hammer plus metal nails and strips. Enemies are pricked and slowed. Sneak to cross safely.<br><br>"
     "<strong>Bombs (Shinobi class only)</strong><br>"
     "Explosive tag: parchment + blasting powder, 2 tags. Throw it, or sneak + right-click a block to stick it as a trap. Breaks rock.<br>"
     "Smoke bomb: parchment + saltpeter + charcoal, 2 bombs. A thick cloud hides you.<br>"
     "Flash bomb: parchment + sulfur powder + saltpeter. Blinds players who look at it.<br><br>"
     "<strong>Carrying them</strong><br>"
     "A " + find("kunai holster") + " (leather, flax twine, leather) goes in a bag slot and holds 8 stacks of tools, pills or arrows.<br><br>"
     "<strong>Pills</strong><br>"
     "Soldier pill: grain + salt, restores chakra. Blood pill: raw meat + salt, restores blood.<br><br>"
     "<i>Taijutsu Strikes and the Shurikenjutsu perks improve throwing.</i>"),

    ("08", "molds", "Shinobi Arts: Clay molds",
     "<strong>Casting ninja tools</strong><br>"
     "Instead of smithing, you can mould a tool in clay and pour molten metal into it. Good for making many at once.<br><br>"
     "<strong>Steps</strong><br>"
     "1. Shape clay in the clay forming menu into a <strong>ninja mold</strong> (shuriken, kunai blade, senbon or fuma shuriken).<br>"
     "2. Fire it in a pit kiln.<br>"
     "3. Melt metal in a crucible and pour it into the fired mold, like any vanilla tool mold.<br>"
     "4. Let it cool and take out the cast tool. It is the same item as a smithed one.<br><br>"
     "<strong>Yield per pour</strong><br>"
     "Shuriken: 4 per 100 units. Kunai blade: 1 per 100 (then bind with flax twine). Senbon: 14 per 100 units. Fuma shuriken: 1 per 200 units.<br><br>"
     "<strong>Metals</strong><br>"
     "A vanilla crucible cannot melt iron or steel, so casting means copper and the bronzes. Smith iron and steel tools at the anvil.<br><br>"
     "<i>See also " + link("tools", "Ninja tools and crafting") + ".</i>"),

    ("09", "gear", "Shinobi Arts: Clothing and gear",
     "<strong>Clothing</strong><br>"
     "Shinobi shirts and pants (several styles and colours, from cloth), robes, face masks, clay animal masks (see " + link("masks", "Clay masks and painting") + "), " + find("arm wraps") + " (two cloth), " + find("shinobi cloak") + " (four cloth).<br>"
     "<strong>Ninja sandals</strong>: leather + cloth, +3% walk speed.<br>"
     "<strong>Flak jacket</strong>: leather and cloth, about as protective as sewn linen without slowing you down.<br>"
     "<strong>Leg weights</strong>: leather + lead ingot. Slower, but Taijutsu training gives extra experience.<br>"
     "<strong>Kunai holster</strong> and pills: see " + link("tools", "Ninja tools") + ".<br><br>"
     "<strong>Headbands</strong> (hitai-ate): see " + link("headband", "Headbands and emblems") + ".<br>"
     "<strong>Kage robes and hat</strong>: see " + link("kagehat", "The Kage hat") + "."),

    ("16", "villagehall", "Shinobi Arts: Village Hall",
     "<strong>The Village Hall window</strong><br>"
     "Press <strong>L</strong> (rebindable) to manage your village, clan and home with buttons instead of chat commands. It has five tabs (Village, Clan, Home, Team and Ally) and shows who is online with a green dot.<br><br>"
     "<strong>Village</strong><br>"
     "<strong>Overview</strong>: Kage, your rank, members online and recent activity. <strong>Members</strong>: click someone to promote, demote, remove or make them Kage. Invites and requests to join are answered here. <strong>Clans</strong>: a map of the village, one colour per clan, communal buildings in blue. Click a plot to manage it, or click free land and pick a size to select a square there, then grant it to the clan you clicked in the list. <strong>Votes</strong> and <strong>Rules</strong>: see below.<br>"
     "Not in a village? The tab lists every village: ask to join one, answer an invite, or preview and found your own.<br><br>"
     "<strong>Clan</strong><br>"
     "<strong>Overview</strong>, <strong>Members</strong> (elders, homes, invites), <strong>Land</strong> (map of your clan land, homes in green; grant homes and make clan buildings), <strong>Votes</strong>, <strong>Rules</strong>.<br><br>"
     "<strong>Home</strong><br>"
     "Your home, and any home whose household you are in. <strong>Household</strong> ranks: <strong>Visitor</strong> (doors and blocks), <strong>Resident</strong> (also builds), <strong>Co-owner</strong> (also manages the household). Only the owner makes co-owners. <strong>Access</strong>: open doors to everyone, or let your clan use doors and blocks.<br><br>"
     "<strong>Team</strong><br>"
     "A team is up to 6 players, you included, from any village or clan. Type a player's name in the field, or click it in the list below, and press <strong>Ask to join</strong>. Nothing pops up on their screen: a number on their Team tab shows that a request is waiting, and they press Accept or Decline there. Anyone on the team can ask players in. Teams last after you log out.<br>"
     "Whoever started the team leads it and can remove members; if the leader leaves, the member who has been on it longest takes over. <strong>Leave team</strong> takes effect at once, so you can join another team even while your old teammates are offline. They are told when they log in.<br>"
     "<strong>The team display</strong> on the right of your screen lists your teammates by their real names, with their Health, Chakra Pool and Satiety, however far away they are. Words such as Good, Injured or Critical show how they are doing; <strong>Show numbers</strong> on the Team tab switches to exact values, and <strong>Hide team display</strong> takes it off your screen. The <strong>face picture</strong> beside each name shows how that teammate looked when you last saw them, with their mask, hat or headband, or whatever they were disguised as; the name is always their real one. It only changes while they are within 8 blocks, on your screen and not behind a wall, and it is kept when you log out. A teammate you have not seen yet is a plain silhouette. <strong>.teamhud faces off</strong> hides the pictures. A teammate who is dead or offline is greyed out. Typing <strong>.teamhud</strong> does the same, and <strong>.teamhud move &lt;right&gt; &lt;down&gt;</strong> shifts it if it covers something. Other mods can add their own lines to it.<br>"
     "Requests run out after 3 days. After a Decline the same player has to wait 10 minutes to ask again.<br><br>"
     "<strong>Ally</strong><br>"
     "Personal allies are friends who are not on your team. Asking and answering works the same way, with no limit on how many you have. Either of you can end it, for both.<br><br>"
     "<strong>Friends and your genjutsu</strong><br>"
     "Your genjutsu passes over your teammates, your allies and everyone in your own clan and village (clan and village need no request). Fire, water, blades, strikes and every other kind of damage still hurt them, so mind where you aim. A server can change these rules in <strong>shinobiarts-teams.json</strong>.<br><br>"
     "<strong>Show land</strong><br>"
     "The Village, Clan and Home tabs have a Show land button that draws borders in the world, seen through terrain: village white, clan land in its colour, homes green, communal buildings blue. Turn it off when done.<br><br>"
     "<strong>Votes and motions</strong><br>"
     "If the Kage (or a clan head) stays away too long, a succession vote opens. Clan heads elect the Kage (Advisors if there are no clans); clan members elect a clan head. A candidate with more than half the votes wins at once.<br>"
     "<strong>Motions</strong> are started by the Kage, Advisors and clan heads (in a clan: head and elders): <strong>no confidence</strong> (passing opens a succession vote), <strong>exile</strong> a member (removes them and keeps them out for 30 days), or <strong>change a rule</strong>. Motions close after 3 days; more yes than no votes passes. Up to 3 can be open.<br><br>"
     "<strong>Chat</strong><br>"
     "Each village and clan gets its own chat tab, kept in step with its members.<br><br>"
     "<strong>Same as typing</strong><br>"
     "Every button runs the matching command (<strong>/hv</strong>, <strong>/clan</strong>, <strong>/parcel</strong>, <strong>/team</strong>, <strong>/ally</strong>), so the rules and messages are the same. New ones: <strong>/hv ask|unask &lt;village&gt;</strong>, <strong>/hv requests accept|decline &lt;player&gt;</strong>, <strong>/hv motion</strong>, <strong>/clan vote</strong>, <strong>/clan motion</strong>, <strong>/parcel household</strong>, <strong>/parcel homeaccess</strong>, <strong>/parcel at &lt;id&gt; ...</strong>, <strong>/parcel selectat</strong>.<br><br>"
     "<i>Admins can test alone with fake players: <strong>/hvadmin fake team &lt;name&gt;</strong> puts one on your own team at once, no village needed. For villages: <strong>/hvadmin fake add &lt;name&gt; &lt;village&gt;</strong>, <strong>fake online &lt;name&gt; on</strong>, <strong>fake as &lt;name&gt; &lt;command&gt;</strong> (for example <strong>/hvadmin fake as Bob /hv motion vote 1 yes</strong> or <strong>/hvadmin fake as Bob /team accept &lt;your name&gt;</strong>), <strong>fake clear</strong>. <strong>/hvadmin friends &lt;player&gt; &lt;player&gt;</strong> says whether the first one's genjutsu spares the second, and why. A test player who is on your team and shown online has made-up values in the team display that change every 10 seconds, and <strong>/hvadmin teamstats &lt;player&gt;</strong> lists what it shows for anyone. <strong>.teamhud testface</strong> takes a picture of the creature or player you look at, or of yourself, and shows it for 20 seconds.</i><br><br>"
     "<i>See " + link("villages", "Villages") + " and " + link("clans", "Clans and land parcels") + ".</i>"),

    ("10", "villages", "Shinobi Arts: Villages",
     "<strong>Hidden villages</strong><br>"
     "Players can found villages. A village claims a square of land that its members can build in, and outsiders cannot.<br><br>"
     "<strong>Founding</strong><br>"
     "Stand at the centre. <strong>/hv preview [size]</strong> shows the land (default 512 blocks wide, 64 to 1024). <strong>/hv found &lt;name&gt;</strong> founds it and makes you the <strong>Kage</strong>. Villages must be at least 5000 blocks apart. (A server may require admin approval.) Trader camps and ruins do not block founding.<br><br>"
     "<strong>Ranks</strong><br>"
     "<strong>Kage</strong>: leader. <strong>Advisor</strong>: trusted, can invite, kick and build anywhere. <strong>Member</strong>.<br><br>"
     "<strong>Joining and leaving</strong><br>"
     "Kage/Advisors: <strong>/hv invite &lt;player&gt;</strong>. The player types <strong>/hv accept</strong> (or <strong>/hv decline</strong>). <strong>/hv leave</strong> to go.<br><br>"
     "<strong>Running it</strong><br>"
     "<strong>/hv roster</strong> and <strong>/hv info</strong> show who is in. <strong>/hv promote</strong>, <strong>demote</strong>, <strong>kick</strong>. <strong>/hv set build|doors|blocks on|off</strong> controls what members and outsiders may do. <strong>/hv rename</strong>, <strong>/hv disband</strong>. <strong>/hv here</strong> says whose land you are on.<br><br>"
     "<strong>Succession</strong><br>"
     "<strong>/hv transfer &lt;player&gt; confirm</strong> hands over the title. If the Kage goes inactive, members can <strong>/hv vote &lt;player&gt;</strong> (clan heads cast the votes).<br><br>"
     "<strong>Village perks</strong><br>"
     "Village-owned Secret jutsu, a village library, academy instructors, a headband emblem and the Kage hat.<br><br>"
     "<strong>Village Hall</strong>: press <strong>L</strong> to do all of this with buttons. See " + link("villagehall", "Village Hall") + ".<br><br>"
     "<i>Next: " + link("clans", "Clans and land parcels") + "</i>"),

    ("11", "clans", "Shinobi Arts: Clans and land parcels",
     "<strong>Clans</strong><br>"
     "A clan is a family inside a village. <strong>/clan found &lt;name&gt;</strong> makes you its Head. Ranks: <strong>Head</strong>, <strong>Elder</strong> (invite, kick, build), <strong>Member</strong>.<br>"
     "<strong>/clan invite &lt;player&gt;</strong>, <strong>/clan accept</strong>, <strong>/clan leave</strong>, <strong>/clan roster</strong>, <strong>/clan info</strong>, <strong>promote</strong>, <strong>demote</strong>, <strong>kick</strong>, <strong>transfer</strong>, <strong>rename</strong>, <strong>disband</strong>. A player from another village who accepts moves into the clan's village.<br>"
     "<i>Player clans are separate from the heritage clans below.</i> A player clan can be linked to a heritage clan for show (/hvadmin clanheritage).<br><br>"
     "<strong>Heritage clans</strong><br>"
     "A heritage clan is your bloodline family: Akimichi, Aburame, Hyuga, Inuzuka, Nara, Uchiha, Yamanaka, Yuki and Hoshigaki. For now only an admin can put you in one (<strong>/shinobi clan &lt;player&gt; &lt;clan&gt;</strong>). Clan secret jutsu (Hiden, marked [Hijutsu]) can only be used by members, and they come to you on their own when you reach their level: no teacher needed. The list of clans is the file config/shinobiarts-clans.json in the mod.<br>"
     "<strong>Doujutsu are the clan</strong>: anyone born with the Byakugan counts as Hyuga, and the Sharingan as Uchiha.<br><br>"
     "<strong>Uchiha</strong> (Sharingan). While the Sharingan is on, everyone can see it in your eyes: a red iris with black tomoe around the pupil. The tomoe grow with your Sharingan mastery: <strong>1</strong> at Beginner and Novice, <strong>2</strong> at Apprentice and Adept, <strong>3</strong> at Expert and Master. Admins can check each look with /sa jutsu &lt;player&gt; sharingan settier 0-5.<br><br>"
     + img("chakra-network", 260) + "<br>"
     "<strong>Hyuga</strong> (Byakugan, Gentle Fist). Joining gives the Byakugan. While it is on, veins stand out beside your eyes toward the temples, for everyone to see. All Gentle Fist techniques need a Gentle Fist stance on, and the Byakugan on for the stance.<br>"
     "Taijutsu 3: Juken, first stance. 5: Hakke Kusho (Vacuum Palm). 6: Kaiten. 9: Sixty-Four Palms.<br>"
     "Taijutsu 6: <strong>Juken Nidan Dachi</strong>, the second stance: harder palms, more chakra knocked out (needs Juken at Apprentice). Every Gentle Fist technique works from either stance.<br>"
     "Taijutsu 6: <strong>Keiketsu Kyujo</strong> (Needle Point Relief): touch another player; their chakra returns 50% faster while they meditate, for 5 minutes.<br>"
     "Taijutsu 7: <strong>Hakke Kuhekisho</strong> (Vacuum Wall Palm): a cone of vacuum pressure that throws back everything in front of you.<br>"
     "Taijutsu 8: <strong>Hakke Tenkusho</strong> (Heavenly Void Palm): a long-range palm that hurls the target; a target slammed into a wall takes extra damage.<br>"
     "Taijutsu 9: <strong>Juho Soshiken</strong> (Twin Lion Fists): for 15 seconds your palms hit 50% harder and drain more chakra.<br>"
     "Taijutsu 9: <strong>Igeki Hissatsu</strong> (One-Hit Kill): one palm whose cost and damage depend on the target's <strong>tenketsu damage</strong>. Sixty-Four Palms adds 64 and 128 Palms adds 128; it heals after 2 minutes. On a fresh target it is weak and never kills. Needs Juken and Nidan Dachi at Master.<br>"
     "Taijutsu 13: <strong>Hakke Hyakunijuhachi Sho</strong> (128 Palms): sixteen fast palms, a longer chakra seal (needs Juken at Master and Sixty-Four Palms).<br><br>"
     "<strong>Yuki</strong> (Ice Release). Joining gives Ice Release at once, with the Water and Wind natures it is made of (they don't use your nature slots). The open Ice Release jutsu also work for anyone else who holds Ice Release. Ice jutsu are marked [Ice].<br>"
     "Ninjutsu 2: <strong>Hyotan</strong> (Ice Point): ice darts; one at Beginner, up to ten at Master.<br>"
     "Ninjutsu 3: Hyokaimen, the Ice Elemental Beatdown cone.<br>"
     "Ninjutsu 4: <strong>Tosho</strong> (Frostbite): a short freezing cone; targets deal 20% less damage for a minute. Weaker where it is already freezing.<br>"
     "Ninjutsu 6: <strong>Hyokodan</strong> (Ice Tiger Missile): an ice tiger charges down a line.<br>"
     "Ninjutsu 7: <strong>Sensatsu Suisho</strong> (Thousand Needles of Death, Yuki only): needles close in on the target you look at from every side; more needles with mastery.<br>"
     "Ninjutsu 10: <strong>Roga Nadare</strong> (Wolf Fang Avalanche): snow wolves maul a lane 5 blocks wide and 20 long and throw it back.<br>"
     "Ninjutsu 12: <strong>Shonadare</strong> (Avalanche Wave): throws back and knocks down a lane 6 wide and 16 long, then buries it in snow for 10 minutes. Anyone in the snow is slowed and takes cold damage. The snow is temporary and drops nothing.<br><br>"
     "<strong>Hoshigaki</strong> (shark water users). No bloodline.<br>"
     "Ninjutsu 8: <strong>Suikodan</strong> (Shark Water Blast): a water shark speeds at the target you look at and bursts. An open Water jutsu, so others can learn it too.<br>"
     "Ninjutsu 10: <strong>Suiko Sandan</strong> (Triple Shark Water Blast, Hoshigaki only): three sharks, one per target in front of you. Needs Suikodan at Apprentice. Hits harder at Master.<br><br>"
     "<i>Ranges grow with mastery, and mastery makes every jutsu cheaper. Clan passives (one per clan) come in a later version.</i><br><br>"
     "<strong>Parcels</strong><br>"
     "Land inside a village can be split into parcels. Mark an area with <strong>/parcel corner1</strong> and <strong>corner2</strong> (stand on each corner block) or <strong>/parcel square &lt;size&gt; [depth]</strong>. <strong>/parcel clear</strong> drops the selection.<br>"
     "<strong>Clan land</strong>: Kage or Advisors <strong>/parcel grantclan &lt;clan&gt;</strong>. Clan members build there.<br>"
     "<strong>Homes</strong>: on clan land, the Head does <strong>/parcel granthome &lt;player&gt;</strong>. Only the owner and guests (<strong>/parcel guest add &lt;player&gt;</strong>) build in a home.<br>"
     "<strong>Communal buildings</strong>: <strong>/parcel communal &lt;name&gt;</strong>. Members can use it, Kage/Advisors (or clan Head/Elders on clan land) build.<br>"
     "<strong>/parcel here</strong>, <strong>list</strong>, <strong>show</strong>, <strong>revoke confirm</strong>, <strong>rename</strong>, <strong>doors on|off</strong>.<br><br>"
     "<strong>Permit pass</strong><br>"
     "A blank " + find("permit pass") + " is crafted from parchment. Stand in a communal parcel, hold the pass and an ink and quill, and type <strong>/parcel pass [days]</strong>. Anyone carrying it may use the building and doors. <strong>/parcel revokepasses</strong> cancels all passes for that parcel."),

    ("12", "headband", "Shinobi Arts: Headbands and emblems",
     "<strong>The hitai-ate</strong><br>"
     "Craft one from a metal plate and blue, black or red cloth. It starts plain.<br>"
     "<strong>Sneak + right-click</strong> the headband to open <strong>Headband Options</strong>: pick where you wear it (forehead, arm, neck or waist). At the bottom is the slash: abandoning your village, which is permanent.<br><br>"
     "<strong>Village emblems</strong><br>"
     "Each village has one emblem that its Kage draws, pixel by pixel, with a live preview. You can trace an image or SVG from a folder on your own PC (the Folder button opens it).<br><br>"
     "<strong>Stamping</strong><br>"
     "1. <strong>Issuers</strong> (the Kage and Advisors; <strong>/hv issuer list|add|remove</strong>) can make stamps.<br>"
     "2. Smith a blank <strong>stamp die</strong> from an ingot (iron, meteoric iron or steel).<br>"
     "3. Make an <strong>engraver's block</strong>: an iron plate on a placed log, vertical.<br>"
     "4. Put the die on it and work it with a chisel and hammer. The first time, the Kage carves the emblem; after that the die is bound to it. A Kage who sneaks while carving makes a new emblem, which cancels all old dies.<br>"
     "5. Strike the bound die with a hammer onto a plain headband to stamp it.<br><br>"
     "<strong>Forgeries</strong><br>"
     "Anyone carrying a stamped headband can trace a copy, but the village registry knows its genuine dies. <strong>/hv headband inspect</strong> tells real from fake, and <strong>/hv headband revoke</strong> or <strong>/hv die revoke</strong> cancels one. <strong>/hv die list</strong> shows registered dies.<br><br>"
     "<i>See " + link("villages", "Villages") + ".</i>"),

    ("13", "kagehat", "Shinobi Arts: The Kage hat",
     "<strong>One hat for every Kage</strong><br>"
     "There is a single Kage hat item, shaped like a pyramid with a front panel and a white veil. You choose its colour and symbol.<br><br>"
     "<strong>Making it</strong><br>"
     "Anyone can sew the blank hat: three white cloth in the bottom row with one cloth of the colour you want above. Add a cloth to the hat in the crafting grid to re-dye it.<br><br>"
     "<strong>Painting the symbol</strong><br>"
     "Only the current Kage can claim a hat. <strong>Sneak + right-click</strong> it to open the paint window. Draw a symbol, or press <strong>Village emblem</strong> to fit your village's emblem. Claiming binds the hat to you.<br><br>"
     "<strong>Wearing it</strong><br>"
     "Only the Kage who claimed it can put it on.<br><br>"
     "<strong>Succession</strong><br>"
     "When a new Kage takes over, they are given a new hat in their inventory. The old Kage's hat is removed the next time it is checked (within seconds, or at login).<br><br>"
     "<strong>Kage robes</strong><br>"
     "Robes (Hokage, Kazekage, Mizukage, Raikage, Tsuchikage and others) are ordinary craftable clothing from cloth.<br><br>"
     "<i>Commands: <strong>/hv kagehat</strong></i>"),

    ("14", "masks", "Shinobi Arts: Clay masks and painting",
     "<strong>Clay masks</strong><br>"
     "Shinobi masks are shaped from clay, fired, then painted by hand. They replace the old ANBU masks: any old ANBU mask you had becomes a clay mask of the closest shape, already painted like before.<br><br>"
     "<strong>1. Form it</strong><br>"
     "Put any clay on the ground and open the clay forming menu. Choose <strong>Faceless Mask</strong>. A second window shows the ten shapes: Faceless, Boar, Dog, Hunter Weasel, Kira Kitsune, Owl, Root, Sparrow, Weasel and Wolf, with the clay each needs (5 to 9). Pick one, and a third window offers the <strong>eye holes</strong>: none, or one of twelve cut-outs (Twin streaks, Triple streaks, Fox eyes, Slits, Blades, Hawk eyes, Single streak, Almond eyes, Round eyes, Small round eyes, Glare, Four eyes). You can cut both eyes, or only the left or only the right (the wearer's). Then form it as usual. Closing the shape window keeps the plain Faceless shape; closing the eye window leaves it without eye holes.<br>"
     + img("claymask-shapes", 190) + "<br>"
     + img("claymask-eyes", 190) + "<br>"
     "While the mask is still raw clay you can change its eye holes: <strong>sneak + right-click</strong> it in hand. Once fired they are set for good. Eye holes are open: they can't be painted.<br><br>"
     "<strong>2. Fire it</strong><br>"
     "The finished raw mask stays on the ground where you formed it: right-click to pick it up. Like other raw clay items, up to four fit on one spot, so you can build a pit kiln over them, or use a beehive kiln. It always comes out as a blank white mask, whatever clay you used.<br><br>"
     "<strong>3. Get the painting kit</strong><br>"
     "These are the same tools scribes will use for sealing scripts.<br>"
     + find("fude brush", "Fude brush") + ": a stick and flax fibers in the crafting grid. It wears a little with every painting.<br>"
     + find("pigment palette", "Pigment palette") + ": shape it from clay (clay forming menu), then fire it.<br>"
     "Fill the palette with " + find("dye") + ": put the palette and a bowl or bucket holding dye in the crafting grid. Each litre adds 100 of that colour (up to 1000 per colour). Dyes are made in a barrel from water and flowers, berries or minerals; there are eleven: blue, red, yellow, purple, woad, green, orange, black, gray, pink and white.<br><br>"
     "<strong>4. Paint it</strong><br>"
     "Hold the fired mask and <strong>sneak + right-click</strong> with the brush and palette anywhere in your inventory. The window shows the front of the mask as a grid of 32 by 44 cells, exactly what others see when they face you.<br>"
     "Left-click or drag to paint with the chosen colour, right-click to scrape a cell back to bare clay. <strong>Fill</strong> paints a whole area of one colour, <strong>Mirror</strong> paints both halves at once. Nothing is used until you press <strong>Paint</strong>: then every newly painted cell takes 1 pigment from your palettes, and the brush wears 1 point per 10 cells. Scraping is free.<br><br>"
     "<strong>Wearing it</strong><br>"
     "A fired mask goes in the face slot. Everyone sees your painting on the mask, worn or in hand. You can repaint it any time.<br><br>"
     "<strong>Dyeing clothing and armor</strong><br>"
     "The same brush and palettes dye the clothing and armor you wear: vanilla clothes, armor of any material, shinobi clothing and most clothing from other mods. Hold the fude brush and <strong>sneak + right-click in the air</strong>. The dye window lists your worn gear and the item in your offhand. Pick one, pick a pigment and press <strong>Dye</strong>: the whole piece takes that colour, keeping its weave, seams and shading. It uses 200 of that pigment (2 litres of dye) and wears the brush. <strong>Scrape all</strong> puts the original colours back, free, with no refund. Everyone sees the colour, worn, in hand and in the inventory. Clay masks, Kage hats and headbands keep their own painting and engraving and are not listed.<br><br>"
     "<strong>Painting designs on clothing and armor</strong><br>"
     "In the dye window, pick a piece and press <strong>Paint...</strong>. The paint window shows the piece on your body from the <strong>Front</strong>, <strong>Back</strong>, <strong>Left side</strong> or <strong>Right side</strong>; the four small views on the side show the whole result, click one to switch to it. Left-click or drag paints, right-click scrapes. Tools: <strong>Brush</strong> (size 1 or 2), <strong>Fill</strong>, <strong>Line</strong> and <strong>Pick colour</strong>. <strong>Mirror</strong> paints both halves on the front and back views. <strong>Undo</strong>, <strong>Scrape this view</strong> and <strong>Scrape all paint</strong> help fix mistakes. Painted pixels sit on top of a whole-piece dye, and keep the cloth's shading.<br>"
     "Like masks, you can <strong>Load</strong> a picture to trace (one per view), fade it, shrink, enlarge, move and centre it, and <strong>Copy colours</strong> paints the nearest pigment you own into every cell. Nothing is used until you press <strong>Paint</strong>: 1 pigment per newly painted pixel, and the brush wears 1 point per 10 pixels. Scraping is free, with no refund. A piece holds a limited amount of detailed paint.<br><br>"
     "<i>Admin tests: <strong>/sa mask</strong> styles | give | convert | info | eyes, <strong>/sa paintkit</strong> &lt;player&gt;, <strong>/sa dye</strong> &lt;player&gt; list | &lt;slot|all|offhand&gt; &lt;pigment|clear&gt;.</i>"),

    ("17", "genjutsu", "Shinobi Arts: Starting Genjutsu",
     "<strong>Illusions for beginners</strong><br>"
     "Genjutsu trick the mind instead of hurting the body. These eight are the first ones to train. Each opens at the Genjutsu level shown, and getting better at one (its mastery tier) makes it reach further, last longer, cost less and recharge faster. Hover a jutsu in the Ninja Arts window (K) to see its exact numbers for your tier.<br><br>"
     "<strong>Ikaku no Jutsu</strong> (Intimidation, E, level 0): killing intent. Wolf-sized creatures around you lose interest in their targets; bears and drifters too from Adept; weak creatures run away at Master. No hand seals.<br>"
     "<strong>Kasumi J\u016bsha no Jutsu</strong> (Mist Servant, D, level 0): mist copies of you appear and hostile creatures chase them instead of you. More servants with mastery; from Adept they go after the creature you look at.<br>"
     "<strong>Shitsuken\u014d no Jutsu</strong> (Disorientation, D, level 0): dazes the one you look at for a few seconds. From Expert a dazed creature forgets who it was chasing.<br>"
     "<strong>Sh\u014dgenz\u014d no Jutsu</strong> (Minor Illusion, D, level 2): covers the spot you look at with fake blocks that copy the most common block around it, to hide a doorway (and from Apprentice a chest or other small object). Anyone can walk through them, and touching one reveals it. <strong>Sneak-cast</strong> on a block to memorise its look; from Adept the illusion uses that look.<br>"
     "<strong>Kuchij\u014dzu no Jutsu</strong> (Diplomacy, D, level 2): look at a trader and cast it: your next trade with them is cheaper. From Adept every trade with that trader for a minute.<br>"
     "<strong>Shinheki no Jutsu</strong> (Mind Rend, C, level 2): a glare that adds <strong>strain</strong> instead of damage. Strain fades over time; when it reaches the target's health they are knocked out for a while, not killed. A short daze too, once per day per target.<br>"
     "<strong>Shikisos\u014d no Jutsu</strong> (Demotivation, D, level 3): the target's next hit deals less damage (two hits from Expert). Reaches far at high mastery.<br>"
     "<strong>Jukusui no Jutsu</strong> (Sleep, C, level 3): touch range. The target turns drowsy and slow, then falls asleep. Any damage wakes them.<br><br>"
     "<strong>Friends are safe</strong><br>"
     "Your genjutsu passes over your team, your allies and your own clan and village, both when you aim at them and when they stand inside an area illusion. See " + link("villagehall", "Village Hall") + " to add teammates and allies.<br><br>"
     "<strong>Breaking free</strong><br>"
     "Caught in a daze or illusion? Press any jutsu key to release it (Kai). You can't release sleep or a knockout yourself: wait it out, or get hit to wake from sleep.<br><br>"
     "<i>Admin tests: <strong>/sa genjutsu</strong> &lt;player&gt; darkness|terror|dread|daze|sleep|knockout [seconds] | off.</i>"),

    ("18", "fuinjutsu", "Shinobi Arts: Fuinjutsu seals",
     "<strong>Sealing techniques</strong><br>"
     "Most Fuinjutsu need a <strong>painted seal</strong>, made ahead of time, and use it up when cast. Each seal has its own glyph, the same for everyone on this server.<br><br>"
     "<strong>Painting a seal</strong><br>"
     "Hold the " + find("fude brush", "fude brush") + ", put a parchment or a book in your offhand (both fit in the offhand slot), and <strong>sneak + right-click in the air</strong>. Ink each pixel of the 32 by 32 page (left-click or drag; right-click wipes). Each new pixel uses 1 black pigment from your " + find("pigment palette", "pigment palette") + ". If you know the jutsu, pick it as a faint <strong>guide</strong>. Anyone can paint a glyph they've seen; if it's close enough it works, and if it's badly off it's just ink. A parchment holds 2 seals, a book 90. Painting a sheet off a stack takes one sheet.<br><br>"
     "<strong>Seals tab</strong><br>"
     "The Character window (C) has a <strong>Seals</strong> tab: six body slots (Forehead, Neck, Chest, Back, Arms, Legs) and the seals on what you wear and hold.<br><br>"
     "<strong>The starter seals</strong><br>"
     "<strong>J\u014d no In Kai</strong> (Locking Seal Release, D, level 0): breaks a Locking Seal. No painted seal or hand seals.<br>"
     "<strong>Teiryoku no In</strong> (Energy Anchor Seal, D, level 4): pours chakra into the weapon or gear in your hand. Sneak-cast to release it.<br>"
     "<strong>J\u014d no In</strong> (Locking Seal, C, level 3): seals a door, trapdoor, gate or chest you look at, or the book in your offhand.<br>"
     "<strong>Suihad\u014d</strong> (Way of Flowing Water, C, level 4): training weight seal; more experience, less speed and chakra.<br>"
     "<strong>Ges\u014din</strong> (Minor Storage Seal, C, level 5): seals items into the painted page; sneak-cast to release them.<br>"
     "<strong>Tsuyome no In</strong> (Strengthening Seal, C, level 5): a patch of wall or floor takes much longer to break.<br><br>"
     "<strong>Seals for chakra traces</strong><br>"
     "<strong>Y\u014dso F\u016bin no Jutsu</strong> (Elemental Seal, C, level 0): seals the newest elemental ninjutsu trace nearby into the painted page. The page names the jutsu and its element; <strong>meditate holding it</strong> in your right hand to study that jutsu. Sneak-cast to read a Kaikken page you carry.<br>"
     "<strong>Kaikken no In</strong> (Cancellation Seal, C, level 4): seals every chakra trace around you onto the painted page, wiping the area clean. Destroy the page and they are gone for good.<br>"
     "<strong>Misshi</strong> (Message Carrier, C, level 4, no hand seals): write a short message and pick one reader. When that player holds the page it recites the message, you are told, and the seal fades.<br><br>"
     "<strong>Seals in books</strong><br>"
     "A sealed page shows as an ink painting in the book window. Only someone who knows that jutsu and has at least the painter's Fuinjutsu level is told what it is.<br><br>"
     "<i>Hover a jutsu in the Ninja Arts window (K) for its numbers at your tier. /seal allow &lt;player&gt; lets one player through your Locking Seal at Master.</i>"),

    ("19", "sensing", "Shinobi Arts: Sensing and hiding chakra",
     "<strong>Chakra signatures</strong><br>"
     "Every shinobi has a chakra signature of their own. How strongly it shows depends on how much chakra you have right now: Suppressed (none), Faint (up to 10), Moderate (11 to 50), Strong (51 to 99), Overwhelming (100 or more). Transformation doesn't change it.<br><br>"
     "<strong>Traces</strong><br>"
     "Every jutsu leaves a <strong>trace</strong> of chakra where it was used. The more chakra it took, the stronger the trace (Faint up to 5, Moderate 6 to 15, Strong 16 to 25, Overwhelming 26 or more) and the longer it lingers (3, 6, 12 or 24 in-game hours).<br><br>"
     "<strong>Sense Chakra</strong> (Chakra Control, from level 0)<br>"
     "A toggle on the jutsu bar. While it's on, a read-out at the right of the screen lists signatures and traces within Chakra Control level / 2.5 blocks (at least 1 block, so at first only the blocks right around you). A Faint one tells you only that something is near; Moderate adds the direction; Strong the rough distance; Overwhelming marks the exact spot. Traces also show their broad kind (Fire, Genjutsu and so on).<br><br>"
     "<strong>Knowing who it is</strong><br>"
     "Time spent within 8 blocks of someone whose chakra isn't suppressed makes you familiar with them. After 1 minute you can name their Strong or Overwhelming signature, after 10 minutes a Moderate one, after 2 hours even a Faint one. You can never name someone you've never met.<br><br>"
     "<strong>Suppress Chakra</strong> (hold <strong>Y</strong>)<br>"
     "Hold the key: after 15 seconds others sense you one band lower, and every 30 seconds more another band, down to Suppressed. It lasts until you use a jutsu that costs at least your Chakra Control level / 10 chakra.<br><br>"
     "<strong>See Chakra and See Through Chakra</strong><br>"
     "The Byakugan and the Sharingan see chakra: everyone glows in their own colour, and a coloured mist hangs where jutsu were used. The Byakugan also sees through chakra: look at a creature to tell clones, summons, transformations and illusions, and whether someone is using a bloodline ability or a speed or strength technique."),

    ("20", "compat", "Shinobi Arts: Other mods",
     "<strong>Mods Shinobi Arts supports</strong><br>"
     "Shinobi Arts carries small fixes for some other mods. They switch on by themselves when that mod is installed and do nothing when it isn't. Nothing in the other mod's files is changed.<br><br>"
     "<strong>Japanese Architecture</strong> (0.9.7)<br>"
     "Shoji, Garasu, plaster and Yakimatsu-ito walls, Torii gates, Toro lanterns, tatami and more for a Japanese-style village. With Shinobi Arts installed:<br>"
     "\u2022 The tall thin walls (Shoji, Garasu, plaster and Yakimatsu-ito walls) now <strong>seal a room</strong>. Before, heat leaked through their upper half, so a house built with them never counted as a room: no cellar, no greenhouse, no warm room.<br>"
     "\u2022 A <strong>Toro</strong> (stone lantern) recipe makes 1 lantern, not 8.<br>"
     "\u2022 <strong>Half tatami from a rush mat</strong> (rush mat over a plank) can be crafted. The recipe asked for a plank block that doesn't exist, so it never showed.<br>"
     "\u2022 The unfinished <strong>offset Shoji double door</strong> recipe is switched off. It made a door that isn't in the mod and only filled the log with warnings.<br>"
     "\u2022 Resin Lacquer and Dark Resin Lacquer show their names in barrels and buckets.<br><br>"
     "<strong>Insulated Japanese Architecture</strong> (1.0.16)<br>"
     "A fork of Japanese Architecture with more wood types. Its walls already seal a room, and it already fixes the offset Shoji double door and the lacquer names. With Shinobi Arts installed:<br>"
     "\u2022 <strong>Half tatami from a rush mat</strong> (rush mat over a plank) can be crafted. Its Toro recipe is left as the mod makes it (8 lanterns).<br><br>"
     "<strong>Realistic Tree Heights</strong> (0.9.0 and later)<br>"
     "Taller trees with real branches in place of solid leaf blocks: the English oak in 0.9.0, every tree with limbs from 0.10.0. Leaping from branch to branch lands on those branches (see " + link("skills", "Skills") + "). In trees without them you land on logs and branchy leaves, as in the game's own trees.<br><br>"
     "<i>Admins: /shinobi compat lists which of these fixes are active.</i>"),

    ("21", "world", "Shinobi Arts: Jutsu and the world",
     "Jutsu work on the world around you, not only on enemies. Every effect respects land claims: a jutsu does nothing to blocks you could not break or use yourself.<br><br>"
     "<strong>Fire</strong><br>"
     "Fire bolts, Gokakyu and the other fire jutsu light firepits, forges and torches where they land, and melt snow and lake ice. Setting grass, trees and planks alight (wildfire) is a separate server switch, off by default.<br>"
     + ni("fire") + "<strong>Katon: Tsuufuuka no Jutsu (Gout of Fire Technique)</strong>, D rank, known from the start by Fire users: a toggle that breathes a short, steady flame on the block you look at (3 blocks reach), up to one minute, draining chakra while it burns. Metal there heats up: the work item on an anvil, the metal in a forge, ingots and tools on the ground or dropped. How hot it can get grows with mastery: 550 C at Beginner, 575 Novice, 600 Apprentice, 650 Adept, 800 Expert and 1100 C at Master, hot enough to work steel. It also lights fires and melts snow and ice, and a creature in the flame takes a little fire damage each second.<br><br>"
     "<strong>Water</strong><br>"
     "Water jutsu put out fires where they land, quench hot metal (an anvil's work, ingots in molds, a forge's contents) and water farmland like a watering can. Suiton: Suishoha (the wave) uproots grass, crops, bushes and trees in its path and carries them along with whatever was dropped there: smaller trees at first, bigger ones with mastery.<br><br>"
     "<strong>Wind</strong><br>"
     "Futon: Kamaitachi mows everything in front of you: grass, flowers, reeds, every crop whether ripe or not, and berry bushes. Cut reeds keep their roots, as with a knife or scythe, so they grow back. From Adept it also fells trees. Futon: Kazegama cuts down the first grown tree its blade hits, small ones at Beginner and large ones at Master. A felled tree comes down whole, its leaves too. Futon: Ichijin aimed into a forge fans it like a few strokes of a bellows, and still drives boats with raised sails.<br><br>"
     "<strong>Earth</strong><br>"
     "Doton: Ore Sense lets you feel ore through the ground.<br>"
     + ni("earth") + "<strong>Doton: Kaikon no Jutsu (Land Cultivation Technique)</strong>, D rank, offered from Ninjutsu 2 to Earth users: turns the soil around the spot you look at (5 blocks reach) into farmland, keeping the soil's fertility, like a hoe over a whole patch: 3 by 3 at Beginner, up to 7 by 7 at Master. At Master it also gives tired farmland some of its nutrients back, never above what that soil started with (low, medium, high fertility or terra preta).<br><br>"
     "<strong>Server switches</strong> (shinobiarts.json)<br>"
     "FireJutsuLightsFires, FireJutsuIgnitesBlocks, FireJutsuMeltsSnow, TsuufuukaHeatsMetal, WaterJutsuQuenches, WaterJutsuWatersFarmland, WaterWaveUproots, KamaitachiCutsCrops, KamaitachiCutsBushes, KazegamaFellsTrees and IchijinBellowsAir turn each effect off or tune it. Admins can test each effect on the block they look at with /sa world info | heat | water | melt | till | restore | bellows | fell | switches."),

    ("15", "commands", "Shinobi Arts: Command cheat sheet",
     "<strong>Jutsu and learning</strong><br>"
     "/jutsu offer | status | check &lt;jutsu&gt; | teach &lt;player&gt; &lt;jutsu&gt; | ask &lt;player&gt; &lt;jutsu&gt; | accept | decline | stop | abandon [jutsu] | write &lt;jutsu&gt; | library ...<br>"
     "/jutsu instructor list|add|remove &lt;player&gt;, /jutsu approve|revoke &lt;player&gt; &lt;jutsu&gt; (Kage)<br><br>"
     "<strong>Villages</strong><br>"
     "/hv help | preview | found &lt;name&gt; | invite | accept | leave | roster | info | here | set | transfer | issuer | headband | kagehat | ask | requests | motion<br><br>"
     "<strong>Clans and land</strong><br>"
     "/clan help | found | invite | accept | leave | roster | vote | motion<br>"
     "/parcel help | corner1 | corner2 | square | here | grantclan | granthome | communal | pass | household | homeaccess | at | selectat<br><br>"
     "<strong>Teams and allies</strong><br>"
     "/team list | add &lt;player&gt; | accept &lt;player&gt; [confirm] | decline | withdraw | remove | leave<br>"
     ".teamhud on | off | words | numbers | faces on|off | move &lt;right&gt; &lt;down&gt; | testface changes the team display on your own screen<br>"
     "/ally list | add &lt;player&gt; | accept | decline | withdraw | remove<br><br>"
     "<strong>Keys</strong><br>"
     "K: Ninja Arts window. L: Village Hall. V (hold): voice casting (optional, see " + link("voice", "Voice casting") + "). Y (hold): Suppress Chakra. Shift + 1..0: jutsu bar. 1..9, 0, -, =: hand seals while weaving. Escape: cancel seals. F4: hide the HUD.<br><br>"
     "<strong>Effects test</strong><br>"
     ".jutsufx fire | lightning | water | shark | wind | earth | jutsu &lt;code&gt; (kaenshuriken, hisen, housenka, raishuriken, raikousen, mizudama, hakisuitoge, kazegama, reppushou) | chain | cone fire|lightning|water|wind|earth | kamaitachi | ichijin | tornado | douheki | impact fire|lightning|water|shark|wind|earth plays an effect in front of you (no chakra, nothing is hit). .jutsufx particles switches the glowing effects off and on to compare with the old particles. .jutsufx status says whether the effects renderer is on.<br><br>"
     "<strong>Landing spots test</strong><br>"
     ".wallrun shows what Tree Climbing is doing, your speed on a wall and how the last wall run ended.<br><br>"
     ".branchleap [radius] colours the places in nearby trees you could land on, for the branch leap: green logs and slim branches, yellow branchy leaves, blue trunk sides. It also counts how many trees have another tree in leaping distance. .branchleap watch keeps the colours around you as you move. .branchleap off clears them. .branchleap status shows your reach, the chakra a leap costs now, the marked limb and how your last leap ended.<br><br>"
     "<strong>See-through leaves</strong><br>"
     ".leafview shows your settings and whether you count as being in a tree. .leafview on | off | range &lt;3-32&gt; | opacity &lt;0-100&gt; changes them (see " + link("skills", "Skills") + ").<br><br>"
     "<strong>For server admins</strong><br>"
     "/sa and /hvadmin hold the test and admin commands. Type /sa for the list. /shinobi bloodline &lt;player&gt; grant|revoke &lt;bloodline&gt; gives or takes a Kekkei Genkai (byakugan, sharingan, ice, wood, lava, boil, storm, scorch, dust).<br>"
     "/sa descriptors &lt;jutsu&gt; | &lt;descriptor&gt; | list shows subtypes, descriptors and their rules. /sa xpcurve [player] [resync] shows the experience curve per line, or a player's levels, and can level them up to what their experience is worth. /sa beatdownprompt &lt;player&gt; [reset] shows or resets the Elemental Beatdown unlock messages.<br>"
     "/shinobi clan list | info &lt;clan&gt; | &lt;player&gt; &lt;clan|none&gt; lists heritage clans, shows a clan's jutsu, or puts a player in one (Hyuga gives the Byakugan, Yuki gives Ice Release). /shinobi prereqs &lt;player&gt; [jutsu] shows technique requirements (like Juken at Apprentice) and whether they are met. /shinobi tenketsu &lt;player|looked&gt; [amount] shows or sets tenketsu damage for testing Igeki Hissatsu. /shinobi keiketsu &lt;player&gt; shows Needle Point Relief time left. /shinobi snowfields clear ends Avalanche Wave snow effects.<br>"
     "/sa world info | heat [degrees] | water | melt [radius] | till [radius] | restore [radius] | bellows | fell | switches tests what jutsu do to the block you look at (see " + link("world", "Jutsu and the world") + ").<br>"
     "/sa npc spawn [genin|chunin] [nature] | clear [radius] | camp place|list|revive|remove|thin tests rogue ninja and their camps (see " + link("npcs", "Rogue ninja and camps") + ").<br>"
     "/sa compat shows which other-mod fixes are active (see " + link("compat", "Other mods") + ").<br>"
     "/sa mask styles | give &lt;player&gt; &lt;shape&gt; [raw|blank|old] | convert [player] | info | eyes &lt;template|none|list&gt; [both|left|right] tests clay masks. /sa paintkit &lt;player&gt; [charges] gives a fude brush and a full pigment palette. /sa dye &lt;player&gt; list | &lt;slot|all|offhand&gt; &lt;pigment|clear&gt; dyes worn gear for free."),
    ("23", "npcs", "Shinobi Arts: Rogue ninja and camps",
     "<strong>Rogue ninja</strong><br>"
     "Missing-nin who left their villages live in small camps in the wild: a cold firepit, two lean-tos, log seats and a chest. They wear headbands with a slash through the symbol. A camp has one <strong>Rogue Chunin</strong> leader and two or three <strong>Rogue Genin</strong>.<br><br>"
     "<strong>How they fight</strong><br>"
     "Each rogue has one chakra nature and attacks anyone who comes close (sneaking halves how far they notice you; smoke hides you). They throw kunai and shuriken, weave hand seals for an elemental bolt (Fire, Water, Wind or Lightning), and fight with kunai up close. You see their seals like a player's, and hitting them while they weave breaks the jutsu. The leader can also catch you in a short Hell Viewing genjutsu; get behind something solid before the last seal and it fails. A badly hurt rogue throws a smoke bomb and backs off, and once per fight a rogue may swap with a log (Kawarimi). Genjutsu work on them. They don't wander far from their camp.<br><br>"
     "<strong>Loot</strong><br>"
     "A beaten rogue drops some of their kunai and shuriken, sometimes a smoke bomb or their slashed headband. A leader may carry a sealed scroll (see " + link("learning", "Learning jutsu") + "). The camp chest holds ninja tools, rusty gear and sometimes a sealed scroll.<br><br>"
     "<strong>They come back</strong><br>"
     "Like village traders, fallen rogues return to their camp after one to three in-game days, but only while no player is close by.<br><br>"
     "<strong>Server settings</strong> (shinobiarts-npc.json)<br>"
     "CampsInWorldgen turns new camps off; CampChancePerChunk, CampMinSpacing and CampMinDistanceFromSpawn set how often they appear in newly made land (by default at least 1500 blocks apart). Health, damage, chakra, aggro range, revive hours and loot chances can all be tuned. Camps are never placed on claimed land, inside other structures or on water.<br><br>"
     "<i>Admins: /sa npc spawn [genin|chunin] [fire|water|wind|lightning] puts a rogue in front of you, /sa npc clear [radius] removes nearby ones, /sa npc camp place | list | revive | remove manages camps, /sa npc camp thin removes the ninja of every camp closer than CampMinSpacing to an older one (buildings stay).</i>"),
    ("22", "voice", "Shinobi Arts: Voice casting",
     "<strong>Casting jutsu with your voice</strong> (optional)<br>Hold <strong>V</strong> (change it in Controls under \"Voice casting: hold to talk\"), say a jutsu's name, and let go. It works for any jutsu you can use from your jutsu bar. Saying the name is the same as pressing its key: it starts the hand seals, or casts at once if you have mastered the jutsu far enough to skip them, or switches a toggle jutsu on or off.<br><br><strong>Turning it on: calibration</strong><br>Voice casting is off until you set it up. The first time you press V (and after you change microphone) a short calibration opens: pick your microphone, check the level bar moves when you talk, stay quiet for two seconds, choose whether you will say seals in English, Japanese or both, then say each seal twice and a few of your jutsu. Words the recognizer struggles with are saved as extra ways of saying them. It takes two to four minutes. When it finishes, voice casting is on. Run it again any time with <strong>.voice calibrate</strong>; <strong>.voice off</strong> turns it off and closes the microphone. Players who never press V are not affected.<br><br><strong>Saying seals</strong><br>While the seal strip is up, hold V and say the seals (\"tiger snake ram\", \"tora mi hitsuji\"). You don't need to let go between seals: each short pause sends what you just said. You can even say the jutsu name, pause, and go straight on to its seals in one hold. You can mix English, Japanese and the seal keys freely. A seal that was not understood is simply ignored (it does not fizzle the jutsu); say it again or press its key. Only a clearly spoken wrong seal fizzles, as a wrong key would. Speaking is slower than keys, so each weave gets back the time spent talking, up to about half a second per seal.<br><br><strong>Kai</strong><br>While caught in a genjutsu, hold V and say <strong>Kai</strong> (said like \"kye\") to try to break it.<br><br><strong>Saying the Japanese names</strong><br>Every syllable gets about the same weight. Vowels are short and clear: a as in \"father\", i as in \"see\", u as in \"moon\", e as in \"bed\", o as in \"go\". g is always hard, as in \"get\". So <strong>Henge</strong> is HEN-geh (not \"henj\"), <strong>Bunshin</strong> is boon-sheen, <strong>Raiton</strong> is rye-tohn and <strong>no Jutsu</strong> is noh joot-soo. A line over a vowel (\u014d, \u016b) just makes it a little longer. You can always say the English name instead (\"Transformation Technique\" or \"Transformation Jutsu\"). Type <strong>.voice guide</strong> to list every jutsu you know with a say-it-like-this spelling.<br><br><strong>The seals</strong><br><strong>Ne</strong> = neh (Rat)<br><strong>Ushi</strong> = oo-shee (Ox)<br><strong>Tora</strong> = toh-rah (Tiger)<br><strong>U</strong> = oo (Hare)<br><strong>Tatsu</strong> = taht-soo (Dragon)<br><strong>Mi</strong> = mee (Snake)<br><strong>Uma</strong> = oo-mah (Horse)<br><strong>Hitsuji</strong> = hee-tsoo-jee (Ram)<br><strong>Saru</strong> = sah-roo (Monkey)<br><strong>Tori</strong> = toh-ree (Bird)<br><strong>Inu</strong> = ee-noo (Dog)<br><strong>I</strong> = ee (Boar)<br><br><strong>Commands</strong><br><strong>.voice</strong> status, <strong>.voice on</strong> / <strong>off</strong>, <strong>.voice calibrate</strong>, <strong>.voice test</strong> (shows what was understood without casting), <strong>.voice lang en|ja|both</strong>, <strong>.voice mics</strong>, <strong>.voice guide</strong>, <strong>.voice alias &lt;jutsu or seal&gt; &lt;how you say it&gt;</strong>, <strong>.voice unalias &lt;jutsu or seal&gt;</strong>.<br><br><strong>Privacy</strong><br>Speech is recognised on your own computer by an offline model that comes with this mod. Nothing is sent anywhere, and the microphone is only open while voice casting is on. Audio is kept in memory only while you hold the key and is thrown away once the words are read; it is never saved. Calibration keeps only the text it heard for words it found hard. Voice casting needs 64-bit Windows for now.<br><br><strong>Credits</strong><br>Speech recognition by sherpa-onnx (Apache License 2.0) with ONNX Runtime (MIT License) and the Zipformer small English model from the k2-fsa project (Apache License 2.0). Full licence texts are in the mod's licences folder (see CREDITS.md)."),
]


def build():
    os.makedirs(CFG, exist_ok=True)
    for f in os.listdir(CFG):
        if f.endswith(".json"):
            os.remove(os.path.join(CFG, f))
    lang = {}
    for order, code, title, text in PAGES:
        key = "handbook-sa-" + code
        page = ('{\n\tpageCode: "shinobiarts-%s",\n\ttitle: "shinobiarts:%s-title",\n\ttext: "shinobiarts:%s-text"\n}\n'
                % (code, key, key))
        with open(os.path.join(CFG, "%s-%s.json" % (order, code)), "w", newline="\n") as fh:
            fh.write(page)
        lang[key + "-title"] = title
        lang[key + "-text"] = text
    # rewrite lang block
    with open(LANG, encoding="utf-8") as fh:
        raw = fh.read()
    begin = '\t"handbook-sa-begin": "",\n'
    end_k = '\t"handbook-sa-end": ""'
    block = begin + "".join('\t%s: %s,\n' % (json.dumps(k), json.dumps(v, ensure_ascii=False)) for k, v in lang.items()) + end_k
    if '"handbook-sa-begin"' in raw:
        raw = re.sub(r'\t"handbook-sa-begin": "",\n.*?\t"handbook-sa-end": ""', lambda m: block, raw, flags=re.S)
    else:
        raw = raw.rstrip()
        assert raw.endswith("}")
        raw = raw[:-1].rstrip() + ",\n" + block + "\n}\n"
    with open(LANG, "w", encoding="utf-8", newline="\n") as fh:
        fh.write(raw)
    json.loads(raw)  # must stay valid
    print("wrote", len(PAGES), "pages")


if __name__ == "__main__":
    build()
