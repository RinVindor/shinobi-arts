using System;
using System.Linq;
using Xunit;

namespace ShinobiArts.Tests
{
    public class ProgressTests
    {
        [Fact]
        public void LevelFiftyTakesAboutAHundredHours()
        {
            var config = new ShinobiConfig();
            Assert.Equal(125000f, SkillSystem.XpForLevel(config, SkillSystem.Ninjutsu, 50));
            Assert.Equal(100f, SkillSystem.PlannedHours(config, SkillSystem.Ninjutsu, 50));
        }

        [Fact]
        public void EveryLevelNeedsMoreXpThanTheLast()
        {
            var config = new ShinobiConfig();
            foreach (var skill in SkillSystem.Skills)
            {
                float step = 0;
                for (int level = 1; level <= config.SkillMaxLevel; level++)
                {
                    float next = SkillSystem.XpForLevel(config, skill.Code, level) - SkillSystem.XpForLevel(config, skill.Code, level - 1);
                    Assert.True(next > step, $"{skill.Code} level {level}");
                    step = next;
                }
            }
        }

        [Fact]
        public void TheServersXpMultiplierScalesTheCurve()
        {
            var config = new ShinobiConfig();
            config.XpRequiredMultiplier[SkillSystem.Taijutsu] = 2f;
            Assert.Equal(2 * SkillSystem.XpForLevel(config, SkillSystem.Ninjutsu, 10), SkillSystem.XpForLevel(config, SkillSystem.Taijutsu, 10));
        }

        [Fact]
        public void JutsuCodesAreUniqueInBothRegistries()
        {
            Assert.Empty(AbilitySystem.Abilities.GroupBy(a => a.Code).Where(g => g.Count() > 1).Select(g => g.Key));
            Assert.Empty(JutsuCatalog.All.Where(j => j.Code != null).GroupBy(j => j.Code).Where(g => g.Count() > 1).Select(g => g.Key));
        }

        [Fact]
        public void EveryCastableJutsuIsInTheCatalogue()
        {
            Assert.All(AbilitySystem.Abilities, a => Assert.NotNull(JutsuCatalog.Get(a.Code)));
        }
    }
}
