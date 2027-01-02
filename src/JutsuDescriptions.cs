using System.Collections.Generic;

namespace ShinobiArts
{
    /// <summary>One or two plain sentences per jutsu, shown in the Jutsu tab row tooltip. Every new jutsu needs an entry.</summary>
    public static class JutsuDescriptions
    {
        private static readonly Dictionary<string, string> byCode = new Dictionary<string, string>
        {
            [AbilitySystem.Bunshin] = "Makes illusory copies of you that look, hold and move exactly as you do, and you swap to a random spot among them. An attack aimed at you may hit a clone instead, though the clones can't fight.",
            [AbilitySystem.Henge] = "Disguises you as a nearby creature or object. You keep the shape until you end it or run out of chakra.",
            [AbilitySystem.Kawarimi] = "Readies a swap: the next hit you would take lands on a log instead, and you reappear a few blocks away.",
            ["kaenshuriken"] = "Throws a quick, cheap spinning star of fire at short range.",
            ["hisen"] = "Fires an instant ray of fire at the creature you aim at, setting it alight.",
            ["mizudama"] = "Spits an arcing ball of water that knocks the target back and puts out fires.",
            ["hakisuitoge"] = "Shoots water needles, each at a creature in front of you, good against groups at close range.",
            ["toujun"] = "Covers your body in a thin layer of stone: it blocks most of the next hit, then softens every hit after it for a while.",
            ["douheki"] = "Splits the ground where you aim (under the creature you aim at), damaging everything in the blast and leaving spires of solid rock standing for a few seconds. Slowed or stunned targets take extra damage.",
            ["kazegama"] = "A short-range blade of wind that slices through every enemy in a line. A grown tree in its way is cut down, larger trees with mastery.",
            ["reppushou"] = "A blast of compressed air that hurls the target far back and staggers it.",
            ["raishuriken"] = "Throws a quick, cheap star of lightning with very fast flight.",
            ["raikousen"] = "Fires an instant ray of lightning at the creature you aim at, stunning it for a moment.",
            [WorldJutsu.Tsuufuuka] = "Breathes a short, steady flame on the block you look at. Metal there heats up for smithing (an anvil's work item, a forge's contents, ingots on the ground), firepits, forges and torches light, and snow and ice melt. Lasts up to a minute.",
            [WorldJutsu.Kaikon] = "Turns the soil around the spot you look at into farmland, like a hoe over a whole patch. At Master it also gives tired farmland back some of its nutrients.",
            [EarthJutsu.OreSense] = "Feels vibrations through the ground, so nearby ore glows through stone while it is on.",
            [EarthJutsu.StoneMining] = "Softens stone and earth under your touch, so your bare hands mine stone and dig soil like basic tools while it is on.",
            [EarthBurrow.Burrow] = "Sink into soft ground and move through it like water without breaking a single block. Space rises, Sneak sinks. Near the surface you feel who stands above you. Rock opens up to you at Adept.",
            [EarthBurrow.Headhunter] = "While burrowing beneath someone standing on soft ground, drag them down up to the neck. They can't move until they struggle free, and you climb out beside them.",
            [TerrainJutsu.EarthWall] = "Raises a wall of stone in front of you, built from the rock around it. It crumbles away after a while.",
            [TerrainJutsu.WaterWave] = "Sends a wall of water rolling forward that sweeps up everyone it hits, uproots plants, crops and smaller trees in its path and carries them along. The water drains away behind it.",
            [WindJutsu.Kamaitachi] = "A wide fan of cutting wind that mows down grass, flowers, reeds, crops (ripe or not) and berry bushes in front of you and cuts anyone in it. From Adept it fells trees too.",
            [WindJutsu.DaiTatsumaki] = "Raises a tornado where you aim. It drifts on for a few seconds, pulling creatures in, lifting and spinning them, cutting everyone inside, and flinging the creatures out when it dies. It tears up grass under it.",
            [WindJutsu.Ichijin] = "A strong gust of wind. Aim it at a boat's raised sails to drive the boat forward fast, or into a forge to fan it like a few strokes of a bellows; creatures in its path are blown back.",
            ["sharingan"] = "Uchiha Kekkei Genkai: red eyes that read movement. While on you sometimes slip attacks from in front, see through Hand Motion Confusion, shake off genjutsu faster, and learn jutsu much faster just by watching them (Secret ones too).",
            [Genjutsu.SharinganGenjutsu] = "Uchiha: with your Sharingan active, catch the eye of the creature or player you look at and drop them senseless where they stand. Another ninja must be looking at you.",
            ["housenka"] = "Spits small fireballs, each at a creature in front of you, that set what they hit ablaze. Each mastery tier adds another fireball. Uchiha clan only; needs the Fire nature.",
            [TaijutsuTechniques.Juuken] = "Hyūga stance: with the Byakugan on, your bare-handed palms strike the chakra network. Players lose chakra with each hit; creatures' limbs go briefly numb.",
            [TaijutsuTechniques.HakkeKuushou] = "Hyūga: a palm thrust of pure chakra that hits the target you face from several blocks away and throws it back. Needs the Gentle Fist stance.",
            [TaijutsuTechniques.Kaiten] = "Hyūga: spin out a dome of chakra. Everything close is thrown back, and for a moment attacks bounce off you and arrows fly back the way they came. Needs the Gentle Fist stance.",
            [TaijutsuTechniques.Rokujuuyon] = "Hyūga: a rapid flurry of palm strikes on the target in front of you. A player's chakra points close: their toggles end and they can't use jutsu for a while. A creature is left reeling. Needs the Gentle Fist stance.",
            [TaijutsuTechniques.Tsuuga] = "Inuzuka: spin into a drilling charge that tears through everything in its path. Needs Four Legs on.",
            [ClanJutsu.Shikyaku] = "Inuzuka: take on a beast-like stance. You run faster, your bare hands strike like claws, and your nose picks out everything alive nearby.",
            [ClanJutsu.CalorieControl] = "Akimichi: burn the food in your belly into chakra, even in the middle of a fight. Works while your chakra isn't full and you're well fed.",
            [ClanJutsu.Shinranshin] = "Yamanaka: seize the body of the creature or player you look at. A creature turns on whatever is nearest to it; a player can't use jutsu and can barely move.",
            [ClanJutsu.SaikoDenshin] = "Yamanaka: send a private thought to another player far away. They can answer through the link for a minute. Also works as /mind <player> <message>.",
            [ShadowPossession.Code] = "Nara clan secret: stretches your shadow along the ground to the creature or player you look at. Once it touches them they can't move on their own and copy your every step. Needs light, and while held you share each other's injuries.",
            [Summoning.Code] = "Calls an animal from the clan whose contract you signed in blood (snakes for now). It follows you and bites whoever you fight. Bigger animals come as you master it; sneak while casting to call a small one.",
            [HiddenMistJutsu.Code] = "Fills the area around you with thick mist. Anyone inside can barely see, and creatures lose track of their target.",
            [MedicalJutsu.MysticalPalm] = "Heals the creature or player in front of you with chakra, or yourself if no one is there.",
            [VisionJutsu.OwlEyes] = "Sharpens your sight in the dark, so night looks brighter.",
            [VisionJutsu.CatEyes] = "Gives you darkvision, like a cat seeing in the dark.",
            ["byakugan"] = "Sees the life force of creatures and the chakra of players around you, even through walls.",
            [AbilitySystem.TreeClimbing] = "Sticks chakra to your feet so you can run up, down and along trees and walls, and kick off them with Jump.",
            [AbilitySystem.WaterWalking] = "Lets you stand and walk on the surface of water.",
            [ChakraSenseSystem.SenseCode] = "Feel for chakra around you: other shinobi's signatures and the traces their jutsu leave behind. The stronger a signature, the more you can tell about where it is.",
            [SwimmingJutsu.Code] = "Pushes chakra through the water so you swim much faster.",
            ["chakraleaping"] = "Chakra in your legs, for jumping and for landing. Double-tap jump and hold to charge chakra into a much higher, longer leap (sprint for a running leap); let go early for a shorter one. In mid-air, press jump again to leap to the tree limb marked in your view, and hold it to go from limb to limb. Always on: every landing is softened. Falls up to 15 blocks never hurt, and each mastery rank adds 5 more; longer falls hurt as if they were that much shorter. Costs chakra per leap, and a little per landing that would have hurt.",
            [AirSupplyJutsu.Code] = "Keeps you breathing underwater or when buried, so you never run out of breath.",
            [TaijutsuTechniques.BubunBaika] = "Swells one fist to giant size: your next bare-handed hit lands with crushing force and throws the target back. Burns satiety as well as chakra.",
            [TaijutsuTechniques.Baika] = "Swells your whole body: you hit harder and shrug off blows, but move slower. Burns satiety as well as chakra while you fight.",
            [TaijutsuTechniques.NikudanSensha] = "Puff up into a giant spinning ball and roll forward, flattening and flinging everything in your path. Burns satiety as well as chakra.",
            [AbilitySystem.ChakraRunning] = "Pushes chakra into every stride so you sprint faster. Walking is unchanged, and it only costs chakra while you sprint.",
            [TaijutsuTechniques.KeikaiUchi] = "Readies a quick strike: your next hit deals extra damage.",
            [TaijutsuTechniques.YaseiKuma] = "A heavy fighting stance: your melee hits deal more damage, but you move a little slower.",
            [TaijutsuTechniques.Shouja] = "A light, evasive stance: you move faster and take less damage while you fight.",
            [TaijutsuTechniques.Gouken] = "Readies a crushing bare-handed punch that deals heavy damage and knocks the target back.",
            [TaijutsuTechniques.KonohaReppuu] = "Readies a sweeping low kick that slows the target and makes your next hit deal more.",
            [TaijutsuTechniques.KonohaSenpuu] = "A spinning kick that hits and knocks back everything around you.",
            [TaijutsuTechniques.IwakuzuTaigeki] = "Slams the ground, damaging and slowing everything around you.",
            [TaijutsuTechniques.Shundou] = "A burst of speed that dashes you several blocks forward in an instant.",
            [TaijutsuTechniques.Nageriki] = "Readies a power throw: your next thrown weapon hits harder.",
            [TaijutsuTechniques.Renken] = "Throws a quick barrage of several shuriken at once.",
            [Genjutsu.HellViewing] = "Traps the target you look at in a vision of their worst fear, freezing them in place.",
            [Genjutsu.Darkness] = "Blinds everyone around you in total darkness, so creatures lose track of everyone and wander.",
            [Genjutsu.Fright] = "A frightening stare that fills the target with dread, so they deal less damage.",
            [Genjutsu.BodyBind] = "A paralysing stare that freezes the target in fear.",
            // Hyūga clan techniques.
            [TaijutsuTechniques.JuukenNidan] = "Hyūga second Gentle Fist stance: with the Byakugan on, your bare-handed palms hit harder and knock out more chakra than the first stance. Every Gentle Fist technique works from it.",
            [TaijutsuTechniques.Tenkuushou] = "Hyūga secret: a huge palm thrust of chakra that hits the target you face from afar and hurls it away. A target slammed into a wall takes extra damage. Needs a Gentle Fist stance.",
            [TaijutsuTechniques.Kuuhekishou] = "Hyūga: a wide wall of vacuum pressure from your palm that strikes and throws back everything in front of you. Needs a Gentle Fist stance.",
            [TaijutsuTechniques.Hyakunijuuhachi] = "Hyūga secret: an even faster flurry of 128 palm strikes. A player's chakra points close for longer; a creature is left reeling. Needs a Gentle Fist stance.",
            [TaijutsuTechniques.KeiketsuKyuujo] = "Hyūga: press a pressure point on another player. For a while their chakra comes back faster while they meditate. Can't be used on yourself.",
            [TaijutsuTechniques.IgekiHissatsu] = "Hyūga secret: one palm that forces your chakra into the target's damaged chakra points. The more points the Sixty-Four or 128 Palms closed, the more it costs and the harder it hits. Needs a Gentle Fist stance.",
            [TaijutsuTechniques.Soushiken] = "Hinata's technique: chakra lion heads cover both fists for a while, so your Gentle Fist palms hit harder and drain more chakra. Needs a Gentle Fist stance.",
            [DoutaJutsu.Code] = "Disguises your hand seals, so other players see a different jutsu being woven than the one you cast.",
            [StarterGenjutsu.Ikaku] = "A burst of killing intent. Nearby creatures freeze in fear, and weak ones run from you.",
            [StarterGenjutsu.Shitsukentou] = "Spins the target's senses for a moment. A dazed creature can't act and may lose track of you.",
            [StarterGenjutsu.Shougenzou] = "Paints a small illusion of blocks over a spot, copying what's around it. Hides a doorway or a small object.",
            [StarterGenjutsu.Kuchijouzu] = "Makes a trader see you as a trusted friend, so your next trade with them is cheaper.",
            [StarterGenjutsu.Shikisosou] = "Drains a creature's or player's will to fight: their next hit lands softer.",
            [StarterGenjutsu.Shinheki] = "A piercing glare that strains the target's mind without hurting their body. Enough strain knocks them out.",
            [StarterGenjutsu.Jukusui] = "Lulls the target to sleep after a short drowsy moment. Any damage wakes them.",
            [FuinSeals.LockSeal] = "Seals a door, trapdoor, chest, or a book or scroll so only you can open it.",
            [FuinSeals.LockRelease] = "Breaks a Locking Seal. Your own open at once; someone else's takes a moment, if your skill is up to it.",
            [FuinSeals.FlowingWater] = "A training weight seal on the body: more experience from all training, at the cost of speed and chakra.",
            [FuinSeals.EnergyAnchor] = "Pours chakra into one weapon or piece of gear, making it heavy: weaker blows or slower steps.",
            [FuinSeals.ElementalSeal] = "Seals the newest elemental ninjutsu trace nearby into a painted page. The page names the jutsu and its element; meditate holding it to study that jutsu.",
            [FuinSeals.Cancellation] = "Seals every chakra trace around you onto a painted page, wiping them from the area. Yōso Fūin can read them back.",
            [FuinSeals.MessageCarrier] = "Records a short message in a painted seal for one chosen player. When they hold it, it recites the message, tells you, and fades.",
            [FuinSeals.StorageSeal] = "Seals items into a painted page. Sneak-cast to release them.",
            [FuinSeals.Strengthening] = "Strengthens a patch of wall or floor so it takes much longer to break.",
            [StarterGenjutsu.MistServant] = "Mist copies of you appear and draw hostile creatures toward themselves instead of you."
        };

        public static string Get(string code)
        {
            if (code == null)
            {
                return null;
            }
            if (byCode.TryGetValue(code, out var value))
            {
                return value;
            }
            return ElementalBeatdown.Get(code)?.Description ?? ClanNinjutsu.Get(code)?.Description;
        }
    }
}
