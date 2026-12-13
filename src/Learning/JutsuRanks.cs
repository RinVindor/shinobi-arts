using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common.Entities;

namespace ShinobiArts
{
    /// <summary>How a jutsu is learned.</summary>
    public enum JutsuPath
    {
        /// <summary>ND20 rank 1: every player knows it from skill level 0.</summary>
        Rank1,
        /// <summary>Can be offered on a skill level-up, and also taught or found on scrolls.</summary>
        Pool,
        /// <summary>Only from a teacher or a scroll (dungeon scrolls, written scrolls).</summary>
        Scroll,
        /// <summary>Clan techniques: gated by clan membership and level, as before.</summary>
        Clan,
        /// <summary>Kekkei Genkai: gated by the bloodline.</summary>
        Bloodline,
        /// <summary>Elemental Beatdown bolt of a player's own nature: known from Ninjutsu 3.</summary>
        OwnNature,
    }

    /// <summary>
    /// Every jutsu unlocks at its Naruto D20 Redux v1.30 rank number, on the 0-50 skill scale (a rank 5 Ninjutsu needs
    /// Ninjutsu 5). Rank 1 jutsu open at 0. ND20's own skill-rank requirements are copied as written.
    /// Jutsu without an ND20 entry use the letter-rank median of ND20 (E1 D2 C4 B6 A8 S10 SS14).
    /// </summary>
    public static class JutsuRanks
    {
        public sealed class Entry
        {
            public int Rank;
            public JutsuPath Path;
            public string Source;
            /// <summary>ND20 skill-rank requirements besides the rank: (skill, level).</summary>
            public (string Skill, int Level)[] Requires = System.Array.Empty<(string, int)>();
        }

        const string N = SkillSystem.Ninjutsu, T = SkillSystem.Taijutsu, G = SkillSystem.Genjutsu, C = SkillSystem.ChakraControl, F = SkillSystem.Fuinjutsu;

        static Entry E(int rank, JutsuPath path, string source, params (string, int)[] req)
            => new Entry { Rank = rank, Path = path, Source = source, Requires = req ?? System.Array.Empty<(string, int)>() };

        static readonly Dictionary<string, Entry> table = new Dictionary<string, Entry>
        {
            // Ninjutsu
            ["bunshin"] = E(1, JutsuPath.Rank1, "ND20 p.150"),
            ["henge"] = E(1, JutsuPath.Rank1, "ND20 p.162"),
            ["kawarimi"] = E(1, JutsuPath.Rank1, "ND20 p.178"),
            ["kaenshuriken"] = E(1, JutsuPath.Rank1, "ND20 p.175"),
            ["mizudama"] = E(1, JutsuPath.Rank1, "ND20 p.184"),
            ["toujun"] = E(1, JutsuPath.Rank1, "ND20 p.203"),
            ["kazegama"] = E(1, JutsuPath.Rank1, "ND20 p.179"),
            ["raishuriken"] = E(1, JutsuPath.Rank1, "ND20 p.190"),
            ["fukurougan"] = E(1, JutsuPath.Rank1, "ND20 p.157"),
            ["hisen"] = E(2, JutsuPath.Pool, "ND20 p.164"),
            ["douheki"] = E(2, JutsuPath.Pool, "ND20 p.156"),
            ["reppushou"] = E(2, JutsuPath.Pool, "ND20 p.191"),
            ["shousen"] = E(2, JutsuPath.Scroll, "ND20 p.169", (C, 6)),
            ["shinjuuzanshu"] = E(2, JutsuPath.Scroll, "Narutopedia Earth_Release:_Inner_Decapitation_Technique (letter D)"),
            ["dochuu"] = E(3, JutsuPath.Pool, "ND20 p.154"),
            ["nekonome"] = E(3, JutsuPath.Pool, "ND20 p.185", (N, 4)),
            ["hakisuitoge"] = E(4, JutsuPath.Pool, "ND20 p.162"),
            ["kirigakure"] = E(4, JutsuPath.Pool, "ND20 p.179"),
            ["ichijin"] = E(4, JutsuPath.Scroll, "ND20 p.166"),
            ["raikousen"] = E(5, JutsuPath.Pool, "ND20 p.189"),
            ["kamaitachi"] = E(5, JutsuPath.Scroll, "ND20 p.176"),
            [WorldJutsu.Tsuufuuka] = E(1, JutsuPath.Rank1, "ND20 p.205"),
            [WorldJutsu.Kaikon] = E(WorldJutsu.KaikonRank, JutsuPath.Pool, "Not in ND20 or Narutopedia; D-rank median"),
            ["daitatsumaki"] = E(7, JutsuPath.Scroll, "ND20 p.152"),
            ["dochuuengyou"] = E(5, JutsuPath.Scroll, "ND20 p.171"),
            ["chisendoutanchi"] = E(8, JutsuPath.Scroll, "ND20 p.187"),
            ["doryuheki"] = E(8, JutsuPath.Scroll, "ND20 p.155"),
            ["suishouha"] = E(8, JutsuPath.Scroll, "Narutopedia (letter A)"),
            // Taijutsu
            ["keikaiuchi"] = E(1, JutsuPath.Rank1, "ND20 p.217"),
            ["yaseikuma"] = E(1, JutsuPath.Rank1, "ND20 p.214"),
            ["shouja"] = E(1, JutsuPath.Rank1, "ND20 p.214"),
            ["gouken"] = E(1, JutsuPath.Rank1, "ND20 p.212"),
            ["nageriki"] = E(1, JutsuPath.Rank1, "ND20 p.228"),
            ["konohareppuu"] = E(2, JutsuPath.Pool, "ND20 p.213"),
            ["renken"] = E(2, JutsuPath.Pool, "ND20 p.228"),
            ["iwakuzutaigeki"] = E(2, JutsuPath.Scroll, "ND20 p.215"),
            ["konohasenpuu"] = E(3, JutsuPath.Pool, "ND20 p.213"),
            ["shundou"] = E(4, JutsuPath.Pool, "ND20 p.227"),
            ["tsuuga"] = E(3, JutsuPath.Clan, "ND20 p.322"),
            ["baika"] = E(2, JutsuPath.Clan, "ND20 p.278"),
            ["nikudansensha"] = E(4, JutsuPath.Clan, "ND20 p.278"),
            ["bubunbaika"] = E(6, JutsuPath.Clan, "ND20 p.278"),
            ["juuken"] = E(3, JutsuPath.Clan, "ND20 p.313"),
            ["hakkekuushou"] = E(5, JutsuPath.Clan, "ND20 p.313"),
            ["hakkeshoukaiten"] = E(6, JutsuPath.Clan, "ND20 p.313"),
            ["juukennidan"] = E(6, JutsuPath.Clan, "ND20 p.313"),
            ["keiketsukyuujo"] = E(6, JutsuPath.Clan, "ND20 p.314"),
            ["hakkekuuhekishou"] = E(7, JutsuPath.Clan, "Narutopedia (letter B)"),
            ["hakketenkuushou"] = E(8, JutsuPath.Clan, "ND20 p.315"),
            ["hakkerokujuuyonshou"] = E(9, JutsuPath.Clan, "ND20 p.313"),
            ["igekihissatsu"] = E(9, JutsuPath.Clan, "ND20 p.314"),
            ["soushiken"] = E(9, JutsuPath.Clan, "Narutopedia (letter A)"),
            ["hakkehyakunijuuhachishou"] = E(13, JutsuPath.Clan, "ND20 p.315"),
            // Genjutsu
            ["ikaku"] = E(1, JutsuPath.Rank1, "ND20 p.131"),
            ["shitsukentou"] = E(1, JutsuPath.Rank1, "ND20 p.140"),
            ["kyougaku"] = E(1, JutsuPath.Rank1, "ND20 p.133"),
            ["kasumijuusha"] = E(1, JutsuPath.Rank1, "Narutopedia Mist_Servant_Technique"),
            ["shougenzou"] = E(2, JutsuPath.Pool, "ND20 p.141"),
            ["shinheki"] = E(2, JutsuPath.Pool, "ND20 p.140"),
            ["douta"] = E(2, JutsuPath.Pool, "ND20 p.130"),
            ["kuchijouzu"] = E(2, JutsuPath.Scroll, "ND20 p.133"),
            ["jukusui"] = E(3, JutsuPath.Pool, "ND20 p.132"),
            ["taibakudou"] = E(3, JutsuPath.Pool, "ND20 p.141"),
            ["shikisosou"] = E(3, JutsuPath.Scroll, "ND20 p.139"),
            ["narakumi"] = E(3, JutsuPath.Scroll, "ND20 p.136"),
            ["kokuangyou"] = E(8, JutsuPath.Scroll, "ND20 p.288"),
            ["genjutsusharingan"] = E(6, JutsuPath.Clan, "ND20 p.329"),
            // Chakra Control
            ["treeclimbing"] = E(1, JutsuPath.Rank1, "ND20 p.116"),
            ["sensechakra"] = E(1, JutsuPath.Rank1, "mod jutsu (ND20 chakra sensing rules)"),
            ["waterwalking"] = E(1, JutsuPath.Rank1, "Narutopedia Water_Surface_Walking_Practice"),
            ["chakrarunning"] = E(1, JutsuPath.Rank1, "mod jutsu"),
            // Planned as pool rank 2, but Chakra Leaping is an always-on passive (the only fall protection) with no
            // ability entry to offer or lock, so it stays known by everyone for now.
            ["chakraleaping"] = E(1, JutsuPath.Rank1, "mod jutsu (letter D)"),
            ["chakraswim"] = E(2, JutsuPath.Pool, "mod jutsu (letter D)"),
            ["mugenibuki"] = E(5, JutsuPath.Pool, "ND20 p.117"),
            ["byakugan"] = E(0, JutsuPath.Bloodline, "bloodline"),
            ["sharingan"] = E(0, JutsuPath.Bloodline, "bloodline"),
            // Fuinjutsu
            ["jounoinkai"] = E(1, JutsuPath.Rank1, "ND20 p.124"),
            ["yousofuuin"] = E(1, JutsuPath.Rank1, "ND20 p.127"),
            ["teiryoku"] = E(2, JutsuPath.Pool, "ND20 p.126", (F, 4)),
            ["jounoin"] = E(3, JutsuPath.Pool, "ND20 p.124"),
            ["suihadou"] = E(4, JutsuPath.Pool, "ND20 p.126"),
            ["misshi"] = E(4, JutsuPath.Scroll, "ND20 p.125"),
            ["kaikken"] = E(4, JutsuPath.Scroll, "ND20 p.124"),
            ["gesouin"] = E(5, JutsuPath.Scroll, "ND20 p.123"),
            ["tsuyome"] = E(5, JutsuPath.Scroll, "ND20 p.127"),
            ["kuchiyose"] = E(6, JutsuPath.Scroll, "ND20 p.180"),
            // Clan ninjutsu
            ["shikyaku"] = E(2, JutsuPath.Clan, "Narutopedia Four_Legs_Technique (letter D)"),
            ["caloriecontrol"] = E(4, JutsuPath.Clan, "Narutopedia Calorie_Control (letter C)"),
            ["saikodenshin"] = E(4, JutsuPath.Clan, "Narutopedia Psycho_Mind_Transmission (letter C)"),
            ["kagemane"] = E(4, JutsuPath.Clan, "ND20 p.295"),
            ["housenka"] = E(6, JutsuPath.Clan, "ND20 p.165"),
            ["shinranshin"] = E(11, JutsuPath.Clan, "ND20 p.305"),
            ["hyoutan"] = E(2, JutsuPath.Clan, "ND20 p.166"),
            ["toushou"] = E(4, JutsuPath.Clan, "ND20 p.203"),
            ["hyoukodan"] = E(6, JutsuPath.Clan, "ND20 p.165"),
            ["sensatsusuishou"] = E(7, JutsuPath.Clan, "ND20 p.193"),
            ["suikoudan"] = E(8, JutsuPath.Clan, "ND20 p.199"),
            ["rouganadare"] = E(10, JutsuPath.Clan, "ND20 p.191"),
            ["suikousandan"] = E(10, JutsuPath.Clan, "ND20 p.281"),
            ["shounadare"] = E(12, JutsuPath.Clan, "ND20 p.195"),
        };

        /// <summary>Unlock level every jutsu had before 0.83.0 (on the old 0-100 scale), for the one-time player migration.</summary>
        public static readonly Dictionary<string, int> OldUnlock = new Dictionary<string, int>();

        public static int LetterMedian(string letter) => letter switch
        {
            "E" => 1,
            "D" => 2,
            "C" => 4,
            "B" => 6,
            "A" => 8,
            "S" => 10,
            "SS" => 14,
            _ => 4,
        };

        public static Entry Get(string code)
        {
            if (code == null) return null;
            if (table.TryGetValue(code, out var e)) return e;
            if (ElementalBeatdown.Get(code) is { } v)
                return E(ElementalBeatdown.UnlockLevel, v.Bloodline != null ? JutsuPath.Bloodline : JutsuPath.OwnNature, "ND20 p.153-184 (unlocks at level 3)");
            return null;
        }

        public static JutsuPath PathOf(string code) => Get(code)?.Path ?? JutsuPath.Scroll;

        public static bool IsPool(string code) => Get(code)?.Path == JutsuPath.Pool;

        /// <summary>Rank used for study times and pool XP (at least 1).</summary>
        public static int RankOf(string code)
        {
            var e = Get(code);
            if (e != null) return System.Math.Max(1, e.Rank);
            return LetterMedian(JutsuCatalog.Get(code ?? "")?.Rank);
        }

        /// <summary>Sets the unlock level on an ability: rank 1 = 0, else the rank, raised by an ND20 requirement in its own skill.</summary>
        public static NinjaAbility Apply(NinjaAbility a)
        {
            if (a == null) return a;
            if (!OldUnlock.ContainsKey(a.Code)) OldUnlock[a.Code] = a.UnlockLevel;
            var e = Get(a.Code);
            int level;
            if (e != null)
            {
                level = e.Rank <= 1 ? 0 : e.Rank;
                foreach (var (skill, lv) in e.Requires)
                    if (skill == a.Skill && lv > level) level = lv;
            }
            else
            {
                // Jutsu with no table entry yet: the letter-rank median, rank 1 opens at 0.
                int r = LetterMedian(JutsuCatalog.Get(a.Code)?.Rank);
                level = r <= 1 ? 0 : r;
            }
            a.UnlockLevel = level;
            return a;
        }

        /// <summary>ND20 skill requirements in other skills that this player does not meet, or null.</summary>
        public static string MissingSkills(Entity e, string code, string ownSkill)
        {
            var en = Get(code);
            if (en == null || en.Requires.Length == 0) return null;
            var miss = new List<string>();
            foreach (var (skill, lv) in en.Requires)
            {
                if (skill == ownSkill) continue;
                if (SkillSystem.GetLevel(e, skill) < lv)
                    miss.Add($"{SkillSystem.Skills.FirstOrDefault(s => s.Code == skill)?.Name ?? skill} level {lv}");
            }
            return miss.Count == 0 ? null : "Needs " + string.Join(" and ", miss) + ".";
        }

        /// <summary>Short text of the extra requirements, for tooltips (null when none).</summary>
        public static string RequiresText(string code, string ownSkill)
        {
            var en = Get(code);
            if (en == null) return null;
            var parts = en.Requires.Where(r => r.Skill != ownSkill)
                .Select(r => $"{SkillSystem.Skills.FirstOrDefault(s => s.Code == r.Skill)?.Name ?? r.Skill} {r.Level}").ToList();
            return parts.Count == 0 ? null : string.Join(", ", parts);
        }
    }
}
