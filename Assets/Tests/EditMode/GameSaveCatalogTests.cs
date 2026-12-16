using System;
using System.IO;
using NUnit.Framework;
using PostSchool.Character;
using PostSchool.Narrative;
using PostSchool.Persistence;
using PostSchool.Ui.Menu;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    [TestFixture]
    public sealed class GameSaveCatalogTests
    {
        private string _directory;
        private string _legacyPath;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "PostSchoolSlotTests", Guid.NewGuid().ToString("N"));
            _legacyPath = Path.Combine(_directory, "legacy", "prototype-save.json");
            GameSaveCatalog.UseTestPaths(_directory, _legacyPath);
            GameLaunchRequest.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            GameSaveCatalog.ClearTestPaths();
            GameLaunchRequest.Reset();
            if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
        }

        [Test]
        public void SaveAndDescribe_RoundTripsARealCharacterIntoOneSlot()
        {
            CharacterRules rules = LoadRules();
            CharacterBuild build = CompleteBuild();
            StoryState story = new StoryState();
            story.Set(StoryNamespace.Objective, "door_open");
            story.Set(StoryNamespace.Recollection, "remembered_shape");
            CharacterProgression progression = new CharacterProgression(rules);
            progression.AwardExperience("test:experience", 9);
            InsightLedger insight = new InsightLedger();

            Assert.IsTrue(GameSaveCatalog.TrySave(2, build, story, progression, insight, out string error), error);
            GameSaveSummary[] summaries = GameSaveCatalog.DescribeAll();
            Assert.AreEqual(GameSaveCatalog.SlotCount, summaries.Length);
            Assert.IsFalse(summaries[0].Exists, "writing slot 2 must not touch slot 1");
            Assert.IsTrue(summaries[1].Exists);
            Assert.IsTrue(summaries[1].Readable);
            Assert.IsTrue(summaries[1].BuildComplete);
            Assert.AreEqual(9, summaries[1].Experience);
            Assert.AreEqual(1, summaries[1].ObjectiveFlagCount);
            Assert.AreEqual(1, summaries[1].RecollectionFlagCount);
            Assert.AreEqual(2, GameLaunchRequest.ActiveSlotIndex);
        }

        [Test]
        public void Load_RestoresTheSameValidatedSnapshot()
        {
            CharacterRules rules = LoadRules();
            CharacterBuild source = CompleteBuild();
            StoryState sourceStory = new StoryState();
            sourceStory.Set(StoryNamespace.Objective, "curtain_seen");
            CharacterProgression sourceProgression = new CharacterProgression(rules);
            sourceProgression.AwardExperience("test:curtain", 5);
            Assert.IsTrue(GameSaveCatalog.TrySave(3, source, sourceStory, sourceProgression, new InsightLedger(), out string saveError), saveError);

            CharacterBuild loadedBuild = new CharacterBuild();
            StoryState loadedStory = new StoryState();
            CharacterProgression loadedProgression = new CharacterProgression(rules);
            Assert.IsTrue(GameSaveCatalog.TryLoad(3, loadedBuild, loadedStory, loadedProgression, new InsightLedger(), out string loadError), loadError);
            Assert.IsTrue(loadedBuild.IsComplete);
            Assert.IsTrue(loadedStory.IsSet(StoryNamespace.Objective, "curtain_seen"));
            Assert.AreEqual(5, loadedProgression.Experience);
        }

        [Test]
        public void Describe_RejectsAnUnsupportedSchemaWithoutClaimingItIsReadable()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(GameSaveCatalog.PathForSlot(2), "{\"schemaVersion\": 9999}");
            GameSaveSummary summary = GameSaveCatalog.Describe(2);
            Assert.IsTrue(summary.Exists);
            Assert.IsFalse(summary.Readable);
            StringAssert.Contains("版本", summary.Error);
        }

        [Test]
        public void MigrateLegacySave_CopiesOldFileIntoSlotOneAndKeepsTheOriginal()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_legacyPath));
            PrototypeSaveData legacy = new PrototypeSaveData
            {
                schemaVersion = PrototypeSaveStore.CurrentSchemaVersion,
                attributeValues = CompleteBuild().CopyValues(),
                earnedPoints = 0,
                objectiveFlags = new[] { "legacy_flag" },
                recollectionFlags = Array.Empty<string>(),
                experience = 4,
                awardedExperienceSources = Array.Empty<string>(),
                skillIds = Array.Empty<string>(),
                skillLevels = Array.Empty<int>(),
                insightValues = new int[CharacterBuild.AttributeCount],
            };
            File.WriteAllText(_legacyPath, JsonUtility.ToJson(legacy, prettyPrint: true));

            Assert.IsTrue(GameSaveCatalog.TryMigrateLegacySave(out string error), error);
            Assert.IsTrue(File.Exists(_legacyPath), "migration is a copy, not a destructive move");
            Assert.IsTrue(File.Exists(GameSaveCatalog.PathForSlot(1)));
            Assert.IsTrue(GameSaveCatalog.Describe(1).Readable);
        }

        private static CharacterRules LoadRules()
        {
            TextAsset asset = Resources.Load<TextAsset>("Character/character_rules");
            Assert.IsNotNull(asset, "character_rules.json must live under Assets/Resources/Character.");
            return CharacterRules.FromJson(asset.text, "character_rules");
        }

        private static CharacterBuild CompleteBuild()
        {
            CharacterBuild build = new CharacterBuild();
            for (int i = 0; i < CharacterBuild.FreePoints; i++)
            {
                Assert.IsTrue(build.TryAdjust((CoreAttribute)(i % CharacterBuild.AttributeCount), 1),
                    "every creation point can be allocated without exceeding a cap");
            }

            Assert.IsTrue(build.IsComplete);
            Assert.IsTrue(build.IsValid(out string error), error);
            return build;
        }
    }
}
