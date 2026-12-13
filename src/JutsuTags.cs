// JutsuTags split into Subtypes and Descriptors (ND20 Redux v1.30 p105).
// Subtypes are the ND20 "(Subtype)" groups (and the mod's own sub-groups such as natures and Shurikenjutsu):
// they drive the Jutsu tab chips and the perk branches. Descriptors are the ND20 "[Descriptor]" list:
// each one carries a rule (see DescriptorRules) or is a label other systems can key off.
using System;
using System.Collections.Generic;
using System.Linq;

namespace ShinobiArts
{
    /// <summary>ND20 Redux descriptors (p105) plus Summoning and Sleep, which the catalogue uses.</summary>
    public static class Descriptors
    {
        public const string Armed = "armed";
        public const string Punch = "punch";
        public const string Kick = "kick";
        public const string Grapple = "grapple";
        public const string Armor = "armor";
        public const string Fire = "fire";
        public const string Cold = "cold";
        public const string Electric = "electric";
        public const string Water = "water";
        public const string Earth = "earth";
        public const string Wind = "wind";
        public const string Wood = "wood";
        public const string Acid = "acid";
        // Release natures: a release's jutsu carry the release itself as their element descriptor.
        public const string Ice = "ice";
        public const string Lava = "lava";
        public const string Boil = "boil";
        public const string Storm = "storm";
        public const string Scorch = "scorch";
        public const string Dust = "dust";
        public const string Magnet = "magnet";
        public const string Explosion = "explosion";
        public const string Sonic = "sonic";
        public const string Force = "force";
        public const string Light = "light";
        public const string Darkness = "darkness";
        public const string Poison = "poison";
        public const string NegativeEnergy = "negativeenergy";
        public const string Death = "death";
        public const string MindAffecting = "mindaffecting";
        public const string Fear = "fear";
        public const string Sleep = "sleep";
        public const string LanguageDependent = "languagedependent";
        public const string Teleportation = "teleportation";
        public const string Summoning = "summoning";
        public const string Combination = "combination";
        public const string Hijutsu = "hijutsu";
        public const string Kinjutsu = "kinjutsu";
        public const string Good = "good";
        public const string Evil = "evil";
        public const string Lawful = "lawful";
        public const string Chaotic = "chaotic";

        /// <summary>Code, display name, rule text. Order = display order.</summary>
        public static readonly (string Code, string Name, string Rule)[] All =
        {
            (Armed, "Armed", "Needs a weapon in your active hand (thrown techniques work on your next thrown weapon hit instead)."),
            (Punch, "Punch", "Needs empty hands."),
            (Kick, "Kick", "Cannot be used while your legs are held (Shadow Imitation)."),
            (Grapple, "Grapple", "Needs at least one free hand."),
            (Armor, "Armor", "Only one Armor technique can be active at a time; starting one ends the other."),
            (Fire, "Fire", "Fire damage."),
            (Cold, "Cold", "Cold (frost) damage."),
            (Electric, "Electric", "Electric damage."),
            (Water, "Water", "Water damage."),
            (Earth, "Earth", "Earth damage."),
            (Wind, "Wind", "Wind (air) damage."),
            (Wood, "Wood", "Wood Release (Mokuton) element."),
            (Acid, "Acid", "Acid damage."),
            (Ice, "Ice", "Ice Release (Hyōton) element."),
            (Lava, "Lava", "Lava Release (Yōton) element."),
            (Boil, "Boil", "Boil Release (Futton) element."),
            (Storm, "Storm", "Storm Release (Ranton) element."),
            (Scorch, "Scorch", "Scorch Release (Shakuton) element."),
            (Dust, "Dust", "Dust Release (Jinton) element."),
            (Magnet, "Magnet", "Magnet Release (Jiton) element."),
            (Explosion, "Explosion", "Explosion Release (Bakuton) element."),
            (Sonic, "Sonic", "Sound damage."),
            (Force, "Force", "Raw force damage."),
            (Light, "Light", "Light effect."),
            (Darkness, "Darkness", "Darkness effect."),
            (Poison, "Poison", "Poison effect."),
            (NegativeEnergy, "Negative Energy", "Life drain."),
            (Death, "Death", "Death effect; never kills a player outright."),
            (MindAffecting, "Mind-Affecting", "Works on players and thinking creatures."),
            (Fear, "Fear", "Fear effect (Terror, Dread)."),
            (Sleep, "Sleep", "Sleep effect."),
            (LanguageDependent, "Language-Dependent", "Affects players only."),
            (Teleportation, "Teleportation", "Teleport effect."),
            (Summoning, "Summoning", "Summons a creature or object."),
            (Combination, "Combination", "Combines other techniques."),
            (Hijutsu, "Hijutsu", "Clan or village secret technique."),
            (Kinjutsu, "Kinjutsu", "Forbidden technique."),
            (Good, "Good", "Alignment label only."),
            (Evil, "Evil", "Alignment label only."),
            (Lawful, "Lawful", "Alignment label only."),
            (Chaotic, "Chaotic", "Alignment label only."),
        };

        static readonly Dictionary<string, (string Name, string Rule)> byCode = All.ToDictionary(d => d.Code, d => (d.Name, d.Rule));

        public static bool Exists(string code) => code != null && byCode.ContainsKey(code);
        public static string Name(string code) => code != null && byCode.TryGetValue(code, out var d) ? d.Name : code;
        public static string Rule(string code) => code != null && byCode.TryGetValue(code, out var d) ? d.Rule : null;

        /// <summary>Descriptor code from a name or code typed in a command ("Fire", "mind-affecting", "fire").</summary>
        public static string Parse(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            string k = s.Trim().ToLowerInvariant();
            if (byCode.ContainsKey(k)) return k;
            string flat = k.Replace("-", "").Replace(" ", "").Replace("_", "");
            foreach (var d in All)
                if (d.Name.ToLowerInvariant().Replace("-", "").Replace(" ", "") == flat) return d.Code;
            return null;
        }

        /// <summary>The damage descriptor of a chakra nature (ND20: Katon [Fire], Raiton [Electric], ...).</summary>
        public static string ForNature(string nature) => nature switch
        {
            "fire" => Fire,
            "water" => Water,
            "earth" => Earth,
            "wind" => Wind,
            "lightning" => Electric,
            _ => null,
        };

        /// <summary>Descriptor code from an ND20 descriptor name such as "Cold" or "Electric".</summary>
        public static string FromNd20(string name) => Parse(name);

        /// <summary>Element descriptor of a nature Kekkei Genkai: the release itself, e.g. ice, lava, scorch.</summary>
        public static string ForRelease(string bloodline) => Exists(bloodline) ? bloodline : null;
    }

    public static class JutsuTags
    {
        // ---- Subtypes ----
        public const string Compulsion = "compulsion";
        public const string Doujutsu = "doujutsu";
        public const string Phantasm = "phantasm";
        public const string Universal = "universal";
        public const string Strike = "strike";
        public const string Stance = "stance";
        public const string Mobility = "mobility";
        public const string Enhancement = "enhancement";
        public const string Body = "body";
        public const string Spirit = "spirit";
        public const string Medical = "medical";
        public const string Shadow = "shadow";
        public const string SpaceTime = "spacetime";
        public const string AdvancedSeal = "advancedseal";
        /// <summary>Weapon art sub-group of Taijutsu (thrown weapons), used for the Shurikenjutsu perk tab.</summary>
        public const string Shurikenjutsu = "shurikenjutsu";

        // ---- Old descriptor names, kept so older call sites still compile (0.65.0) ----
        public const string Fear = Descriptors.Fear;
        public const string MindAffecting = Descriptors.MindAffecting;
        public const string Darkness = Descriptors.Darkness;
        public const string Armed = Descriptors.Armed;
        public const string Punch = Descriptors.Punch;
        public const string Kick = Descriptors.Kick;

        static string[] T(params string[] t) => t;
        static readonly string[] None = Array.Empty<string>();

        /// <summary>Subtypes and descriptors of every jutsu that does not set its own. Natures fill in the rest.</summary>
        private static readonly Dictionary<string, (string[] Sub, string[] Desc)> byCode = new()
        {
            ["treeclimbing"] = (T(Body), None),
            ["waterwalking"] = (T(Body), None),
            ["chakraswim"] = (T(Body), None),
            ["sensechakra"] = (T(Spirit), None),
            ["mugenibuki"] = (T(Body), None),
            ["chakrarunning"] = (T(Mobility), None),
            ["chakraleaping"] = (T(Body, Mobility), None),
            ["shundou"] = (T(Mobility), None),
            ["keikaiuchi"] = (T(Strike), None),
            ["gouken"] = (T(Strike), T(Descriptors.Punch)),
            ["konohareppuu"] = (T(Strike), T(Descriptors.Kick)),
            ["konohasenpuu"] = (T(Strike), T(Descriptors.Kick)),
            ["iwakuzutaigeki"] = (T(Strike), None),
            ["yaseikuma"] = (T(Stance), None),
            ["shouja"] = (T(Stance), None),
            ["nageriki"] = (T(Strike, Shurikenjutsu), T(Descriptors.Armed)),
            ["renken"] = (T(Strike, Shurikenjutsu), T(Descriptors.Armed)),
            ["bubunbaika"] = (T(Strike), T(Descriptors.Punch, Descriptors.Hijutsu)),
            ["baika"] = (T(Stance), T(Descriptors.Hijutsu)),
            ["nikudansensha"] = (T(Strike, Mobility), T(Descriptors.Hijutsu)),
            ["juuken"] = (T(Stance), T(Descriptors.Punch, Descriptors.Hijutsu)),
            ["hakkekuushou"] = (T(Strike), T(Descriptors.Punch, Descriptors.Hijutsu)),
            ["hakkeshoukaiten"] = (T(Strike), T(Descriptors.Punch, Descriptors.Hijutsu)),
            ["hakkerokujuuyonshou"] = (T(Strike), T(Descriptors.Punch, Descriptors.Hijutsu)),
            // Hyūga finish (ND20 p313-315: [Punch, Hyuuga Clan Hijutsu]).
            ["juukennidan"] = (T(Stance), T(Descriptors.Punch, Descriptors.Hijutsu)),
            ["hakketenkuushou"] = (T(Strike), T(Descriptors.Punch, Descriptors.Hijutsu)),
            ["hakkekuuhekishou"] = (T(Strike), T(Descriptors.Punch, Descriptors.Hijutsu)),
            ["hakkehyakunijuuhachishou"] = (T(Strike), T(Descriptors.Punch, Descriptors.Hijutsu)),
            ["keiketsukyuujo"] = (T(Strike), T(Descriptors.Punch, Descriptors.Hijutsu)),
            ["igekihissatsu"] = (T(Strike), T(Descriptors.Punch, Descriptors.Hijutsu)),
            ["soushiken"] = (T(Strike), T(Descriptors.Punch, Descriptors.Hijutsu)),
            ["tsuuga"] = (T(Strike, Mobility), T(Descriptors.Hijutsu)),
            ["genjutsusharingan"] = (T(Doujutsu), T(Descriptors.MindAffecting)),
            ["sharingan"] = (T(Doujutsu), None),
            ["shinranshin"] = (None, T(Descriptors.MindAffecting, Descriptors.Hijutsu)),
            ["saikodenshin"] = (None, T(Descriptors.Hijutsu)),
            ["shikyaku"] = (None, T(Descriptors.Hijutsu)),
            ["caloriecontrol"] = (None, T(Descriptors.Hijutsu)),
            ["kagemane"] = (T(Shadow), T(Descriptors.Hijutsu)),
            ["narakumi"] = (T(Compulsion), T(Descriptors.Fear, Descriptors.MindAffecting)),
            ["kokuangyou"] = (T(Universal), T(Descriptors.Darkness, Descriptors.Kinjutsu)),
            ["kyougaku"] = (T(Doujutsu), T(Descriptors.Fear, Descriptors.MindAffecting)),
            ["taibakudou"] = (T(Doujutsu), T(Descriptors.Fear, Descriptors.MindAffecting)),
            ["douta"] = (T(Phantasm), T(Descriptors.MindAffecting)),
            ["ikaku"] = (T(Compulsion), T(Descriptors.Fear, Descriptors.MindAffecting)),
            ["shitsukentou"] = (T(Universal), T(Descriptors.MindAffecting)),
            ["shougenzou"] = (T(Phantasm), T(Descriptors.MindAffecting)),
            ["kuchijouzu"] = (T(Doujutsu), T(Descriptors.MindAffecting)),
            ["shikisosou"] = (T(Compulsion), T(Descriptors.MindAffecting)),
            ["shinheki"] = (T(Doujutsu), T()),
            ["jukusui"] = (T(Universal), T(Descriptors.MindAffecting, Descriptors.Sleep)),
            ["kasumijuusha"] = (T(Phantasm), T(Descriptors.MindAffecting)),
            ["fukurougan"] = (T(Doujutsu), None),
            ["nekonome"] = (T(Doujutsu), None),
            ["byakugan"] = (T(Doujutsu), None),
            ["shousen"] = (T(Medical), None),
            ["kuchiyose"] = (T(SpaceTime), T(Descriptors.Summoning)),
            ["jounoin"] = (T(), T()),
            ["jounoinkai"] = (T(), T()),
            ["suihadou"] = (T(Body), T()),
            ["teiryoku"] = (T(), T()),
            ["gesouin"] = (T(), T()),
            ["tsuyome"] = (T(AdvancedSeal), T()),
            ["yousofuuin"] = (T(), T()),
            ["kaikken"] = (T(), T()),
            ["misshi"] = (T(AdvancedSeal), T()),
            ["toujun"] = (T("earth"), T(Descriptors.Armor, Descriptors.Earth)),
            ["kirigakure"] = (T("water"), None), // a mist, no damage
            ["chisendoutanchi"] = (T("earth"), None), // sensing
            ["dochuuengyou"] = (T("earth"), None), // digging
            ["dochuu"] = (T("earth"), None), // burrowing
            ["shinjuuzanshu"] = (T("earth"), None), // Headhunter
            [WorldJutsu.Tsuufuuka] = (T("fire"), T(Descriptors.Fire)),
            [WorldJutsu.Kaikon] = (T("earth"), None), // farming
        };

        private static readonly HashSet<string> subtypes = new HashSet<string>
        {
            Compulsion, Doujutsu, Phantasm, Universal, Strike, Stance, Mobility, Enhancement, Body, Spirit,
            Medical, Shadow, SpaceTime, AdvancedSeal, Shurikenjutsu, "fire", "water", "earth", "wind", "lightning"
        };

        public static bool IsSubtype(string tag) => tag != null && (subtypes.Contains(tag) || KekkeiGenkai.Exists(tag));

        public static string Name(string tag)
        {
            return tag switch
            {
                Compulsion => "Compulsion",
                Doujutsu => "Doujutsu",
                Phantasm => "Phantasm",
                Universal => "Universal",
                Strike => "Strike",
                Stance => "Stance",
                Mobility => "Mobility",
                Enhancement => "Enhancement",
                Body => "Body",
                Spirit => "Spirit",
                Medical => "Medical",
                Shadow => "Shadow",
                SpaceTime => "Space-Time",
                AdvancedSeal => "Advanced Seal",
                Shurikenjutsu => "Shurikenjutsu",
                _ => NatureSystem.Get(tag)?.Name ?? (KekkeiGenkai.Exists(tag) ? KekkeiGenkai.NameOf(tag) : Descriptors.Name(tag)),
            };
        }

        /// <summary>"Ninjutsu (Fire Release) [Fire]": skill, subtypes in brackets, descriptors in square brackets.</summary>
        public static string TypeLine(JutsuInfo j)
        {
            if (j == null) return "";
            string skill = Array.Find(SkillSystem.Skills, (NinjaSkill s) => s.Code == j.Skill)?.Name ?? j.Skill;
            string[] subs = j.Subtypes.Where(t => t != Universal).Select(Name).ToArray();
            string[] descs = j.Descriptors.Select(Descriptors.Name).ToArray();
            return skill + (subs.Length != 0 ? " (" + string.Join(", ", subs) + ")" : "") + (descs.Length != 0 ? " [" + string.Join(", ", descs) + "]" : "");
        }

        /// <summary>Fills in Subtypes and Descriptors (called once per jutsu by the catalog).</summary>
        public static void Apply(JutsuInfo j)
        {
            if (byCode.TryGetValue(j.Code, out var v))
            {
                j.Subtypes = v.Sub;
                j.Descriptors = v.Desc;
                return;
            }
            if (j.Subtypes.Length > 0 || j.Descriptors.Length > 0) return; // set by its own catalog entry (Elemental Beatdown variants)
            string nature = j.Element ?? ElementalJutsu.Get(j.Code)?.Nature;
            if (nature != null)
            {
                j.Subtypes = T(nature);
                string d = Descriptors.ForNature(nature);
                j.Descriptors = d != null ? T(d) : None;
            }
        }

        public static bool Has(string code, string tag)
        {
            return JutsuCatalog.Get(code)?.HasTag(tag) ?? false;
        }

        public static bool HasDescriptor(string code, string descriptor)
        {
            var j = JutsuCatalog.Get(code);
            return j != null && Array.IndexOf(j.Descriptors, descriptor) >= 0;
        }
    }
}
