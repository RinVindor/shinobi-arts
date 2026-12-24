using System;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;
using Xunit;

namespace ShinobiArts.Tests
{
    public class HealthTests
    {
        const float PlayerHealth = 15f;

        static EntityPlayer Trained(int level, int toughness = 0)
        {
            var player = new EntityPlayer();
            var skills = new TreeAttribute();
            foreach (var skill in SkillSystem.Skills) skills.SetInt(skill.Code + "-level", level);
            skills.SetInt("perk-" + PerkSystem.Toughness, toughness);
            player.WatchedAttributes[SkillSystem.AttrKey] = skills;
            return player;
        }

        [Theory]
        [InlineData(0, 0, 0f)]
        [InlineData(10, 0, 7f)]
        [InlineData(50, 0, 35f)]
        [InlineData(50, 3, 41f)]
        public void TrainingAndToughnessAddMaxHealth(int level, int toughness, float expected)
        {
            Assert.Equal(expected, MaxHealthSystem.Bonus(Trained(level, toughness), new ShinobiConfig()));
        }

        [Fact]
        public void DeclinedOffersCountOnTop()
        {
            var player = Trained(10);
            var learning = new TreeAttribute();
            learning.SetFloat("declhealth", 4f);
            player.WatchedAttributes[JutsuLearning.AttrKey] = learning;
            Assert.Equal(11f, MaxHealthSystem.Bonus(player, new ShinobiConfig()));
        }

        [Fact]
        public void AServerCanSwitchTheBonusOff()
        {
            var config = new ShinobiConfig { MaxHealthPerTaijutsuLevel = 0f, MaxHealthPerOtherSkillLevel = 0f, ToughnessHealthPerRank = 0f };
            Assert.Equal(0f, MaxHealthSystem.Bonus(Trained(50, 3), config));
        }

        /// <summary>Loading a player: the bonus is in place before the food bonus makes the game work out max health.</summary>
        [Theory]
        [InlineData(18f, 18f)]
        [InlineData(55f, 55f)]
        [InlineData(58f, 58f)]
        public void RejoiningKeepsWounds(float before, float after)
        {
            const float Food = 2f;
            var player = Trained(50, 3);
            var tree = new TreeAttribute();
            tree.SetFloat("basemaxhealth", PlayerHealth);
            tree.SetFloat("maxhealth", PlayerHealth + 41f + Food);
            tree.SetFloat("currenthealth", before);
            player.WatchedAttributes["health"] = tree;
            player.World = Fake.Of<IWorldAccessor>((method, args) => method.Name switch
            {
                "get_Rand" => new Random(1),
                "get_Side" => EnumAppSide.Server,
                _ => null
            });
            var health = new EntityBehaviorHealth(player);
            var harmony = new Harmony("shinobiarts.tests.maxhealth");
            MaxHealthSystem.PatchLoading(harmony);
            try { health.Initialize(null, new JsonObject(new JObject())); }
            finally { harmony.UnpatchAll(harmony.Id); }
            health.SetMaxHealthModifiers("nutrientHealthMod", Food);

            Assert.Equal(PlayerHealth + 41f + Food, health.MaxHealth);
            Assert.Equal(after, health.Health);
        }

        [Fact]
        public void PerksOfATabNeverShareASpot()
        {
            Assert.Empty(PerkSystem.Perks.GroupBy(p => (p.Skill, p.Branch, p.Col, p.Row)).Where(g => g.Count() > 1)
                .Select(g => string.Join(", ", g.Select(p => p.Code))));
        }
    }
}
