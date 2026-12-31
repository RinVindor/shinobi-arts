using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace ShinobiArts.Tests
{
    public class ConfigTests
    {
        const string File = "config.json";

        static readonly Dictionary<string, System.Func<ICoreAPI, object>> Loaders = new Dictionary<string, System.Func<ICoreAPI, object>>
        {
            ["shinobi"] = api => ShinobiConfig.Load(api, File),
            ["npc"] = NpcConfig.Load,
            ["learning"] = api => LearningConfig.Load(api, File),
            ["villages"] = api => VillageConfig.Load(api, File),
            ["teams"] = api => TeamConfig.Load(api, File),
            ["teamhud"] = TeamHudConfig.Load
        };

        public static IEnumerable<object[]> LoaderNames => Loaders.Keys.Select(name => new object[] { name });

        [Theory]
        [MemberData(nameof(LoaderNames))]
        public void LoadingAgainChangesNothing(string name)
        {
            var folder = new FakeConfigFolder();
            Loaders[name](folder.Api);
            string first = folder.Files.Values.Single();
            for (int start = 0; start < 3; start++) Loaders[name](folder.Api);
            Assert.Equal(first, folder.Files.Values.Single());
        }

        [Fact]
        public void RepeatedListEntriesAreCleanedUp()
        {
            var folder = new FakeConfigFolder();
            ShinobiConfig.Load(folder.Api, File);
            var json = JObject.Parse(folder.Files[File]);
            var materials = (JArray)json["BurrowMaterials"];
            var guarded = (JArray)json["TemporaryBlocks"]["ProtectedBlocks"];
            for (int i = 0; i < 300; i++)
            {
                foreach (string material in new[] { "Soil", "Sand", "Gravel", "Snow" }) materials.Add(material);
                guarded.Add("game:mantle");
            }
            folder.Files[File] = json.ToString();

            var config = ShinobiConfig.Load(folder.Api, File);

            Assert.Equal(new[] { "Soil", "Sand", "Gravel", "Snow" }, config.BurrowMaterials);
            Assert.Equal(new[] { "game:mantle" }, config.TemporaryBlocks.ProtectedBlocks);
            Assert.Equal(4, JObject.Parse(folder.Files[File])["BurrowMaterials"].Count());
        }

        [Fact]
        public void AnOwnerCanRemoveADefaultListEntry()
        {
            var folder = new FakeConfigFolder();
            folder.Files[File] = "{ \"ConfigVersion\": 9, \"BurrowMaterials\": [\"Sand\"], \"TemporaryBlocks\": { \"ProtectedBlocks\": [] } }";
            var config = ShinobiConfig.Load(folder.Api, File);
            Assert.Equal(new[] { "Sand" }, config.BurrowMaterials);
            Assert.Empty(config.TemporaryBlocks.ProtectedBlocks);
        }

        [Fact]
        public void OldCampDefaultsBecomeRare()
        {
            var folder = new FakeConfigFolder();
            folder.Files[NpcConfig.FileName] = "{ \"ConfigVersion\": 1, \"CampChancePerChunk\": 0.004, \"CampMinSpacing\": 400 }";
            var config = NpcConfig.Load(folder.Api);
            Assert.Equal(1500, config.CampMinSpacing);
            Assert.Equal(0.0004f, config.CampChancePerChunk);
        }

        [Fact]
        public void CampSettingsAnOwnerChoseAreKept()
        {
            var folder = new FakeConfigFolder();
            folder.Files[NpcConfig.FileName] = "{ \"ConfigVersion\": 1, \"CampChancePerChunk\": 0.01, \"CampMinSpacing\": 600 }";
            NpcConfig.Load(folder.Api);
            var config = NpcConfig.Load(folder.Api);
            Assert.Equal(600, config.CampMinSpacing);
            Assert.Equal(0.01f, config.CampChancePerChunk);
        }

        [Fact]
        public void OldXpCurveMovesToTheCurrentOne()
        {
            var folder = new FakeConfigFolder();
            folder.Files[File] = "{ \"ConfigVersion\": 5, \"SkillXpBase\": 12.0, \"SkillMaxLevel\": 100, \"BoltHitXp\": 3.0 }";
            var config = ShinobiConfig.Load(folder.Api, File);
            Assert.Equal(ShinobiConfig.CurrentConfigVersion, config.ConfigVersion);
            Assert.Equal(50f, config.SkillXpBase);
            Assert.Equal(50, config.SkillMaxLevel);
            Assert.Equal(6f, config.BoltHitXp);
        }
    }
}
