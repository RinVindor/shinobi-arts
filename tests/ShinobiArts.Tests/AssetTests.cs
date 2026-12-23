using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ShinobiArts.Tests
{
    /// <summary>The files the game reads, parsed with the same JSON library and the same loose rules (comments, unquoted keys).</summary>
    public class AssetTests
    {
        static readonly string Root = FindRoot();

        static string FindRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ShinobiArts.csproj"))) dir = dir.Parent;
            return dir?.FullName ?? throw new DirectoryNotFoundException("ShinobiArts.csproj not found above the test folder");
        }

        public static IEnumerable<object[]> JsonFiles
            => Directory.EnumerateFiles(Path.Combine(Root, "resources"), "*.json", SearchOption.AllDirectories)
                .Select(path => new object[] { Path.GetRelativePath(Root, path).Replace('\\', '/') });

        [Theory]
        [MemberData(nameof(JsonFiles))]
        public void JsonParsesWithoutRepeatedKeys(string file)
        {
            using var reader = new JsonTextReader(new StringReader(File.ReadAllText(Path.Combine(Root, file))));
            JToken.ReadFrom(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            // Nothing may follow the closing bracket.
            while (reader.Read()) Assert.Equal(JsonToken.Comment, reader.TokenType);
        }

        [Fact]
        public void TheChangelogStartsWithTheCurrentVersion()
        {
            string version = (string)JObject.Parse(File.ReadAllText(Path.Combine(Root, "resources", "modinfo.json")))["version"];
            string newest = Regex.Match(File.ReadAllText(Path.Combine(Root, "CHANGELOG.md")), @"^## (\S+)", RegexOptions.Multiline).Groups[1].Value;
            Assert.Equal(version, newest);
        }
    }
}
