using System.IO;
using NUnit.Framework;
using PostSchool.Character;
using PostSchool.Narrative;
using PostSchool.Persistence;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    [TestFixture]
    public sealed class PrototypeSaveStoreTests
    {
        private string _directory;
        private string _savePath;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "PostSchoolSaveTests", System.Guid.NewGuid().ToString("N"));
            _savePath = Path.Combine(_directory, "prototype-save.json");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
        }

        private static CharacterRules LoadRules()
        {
            TextAsset asset = Resources.Load<TextAsset>("Character/character_rules");
            Assert.IsNotNull(asset, "character_rules.json must live under Assets/Resources/Character.");
            return CharacterRules.FromJson(asset.text, "character_rules");
        }

        [Test]
        public void SaveAndLoad_RoundTripsBuildStoryProgressionAndInsight()
        {
            CharacterRules rules = LoadRules();
            CharacterBuild sourceBuild = new CharacterBuild();
            sourceBuild.TryAdjust(CoreAttribute.Intellect, 1);
            sourceBuild.TryAdjust(CoreAttribute.Imagination, 1);
            StoryState sourceStory = new StoryState();
            sourceStory.Set(StoryNamespace.Objective, "door_open");
            sourceStory.Set(StoryNamespace.Recollection, "remembered_shape");
            CharacterProgression sourceProgression = new CharacterProgression(rules);
            sourceProgression.AwardExperience("scene:classroom_opening", 9);
            int[] levels = new int[rules.Skills.Count];
            levels[0] = 1;
            Assert.IsTrue(sourceProgression.TryApplySkillLevels(levels, out string applyError), applyError);
            InsightLedger sourceInsight = new InsightLedger();
            sourceInsight.Award(CoreAttribute.Intellect, 2);

            Assert.IsTrue(PrototypeSaveStore.TrySave(_savePath, sourceBuild, sourceStory, sourceProgression, sourceInsight, out string saveError), saveError);
            StringAssert.Contains("\"schemaVersion\": 2", File.ReadAllText(_savePath));
            sourceStory.Set(StoryNamespace.Objective, "second_save");
            Assert.IsTrue(PrototypeSaveStore.TrySave(_savePath, sourceBuild, sourceStory, sourceProgression, sourceInsight, out saveError), saveError);

            CharacterBuild loadedBuild = new CharacterBuild();
            StoryState loadedStory = new StoryState();
            loadedStory.Set(StoryNamespace.Objective, "stale_flag");
            CharacterProgression loadedProgression = new CharacterProgression(rules);
            InsightLedger loadedInsight = new InsightLedger();
            Assert.IsTrue(PrototypeSaveStore.TryLoad(_savePath, loadedBuild, loadedStory, loadedProgression, loadedInsight, out string loadError), loadError);

            Assert.AreEqual(2, loadedBuild.GetValue(CoreAttribute.Intellect));
            Assert.AreEqual(2, loadedBuild.GetValue(CoreAttribute.Imagination));
            Assert.IsTrue(loadedStory.IsSet(StoryNamespace.Objective, "door_open"));
            Assert.IsFalse(loadedStory.IsSet(StoryNamespace.Objective, "remembered_shape"));
            Assert.IsTrue(loadedStory.IsSet(StoryNamespace.Recollection, "remembered_shape"));
            Assert.IsFalse(loadedStory.IsSet(StoryNamespace.Objective, "stale_flag"));
            Assert.AreEqual(9, loadedProgression.Experience);
            Assert.AreEqual(2, loadedProgression.Level);
            Assert.AreEqual(1, loadedProgression.SkillLevel(rules.Skills[0].Id));
            Assert.AreEqual(sourceInsight.InsightFor(CoreAttribute.Intellect), loadedInsight.InsightFor(CoreAttribute.Intellect));
        }

        [Test]
        public void Load_VersionOneSaveReadsAsLevelOneWithNoSkillsAndKeepsEarnedPoints()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(_savePath, "{\"schemaVersion\":1,\"attributeValues\":[3,3,2,2,2],\"earnedPoints\":2,\"objectiveFlags\":[\"door_open\"],\"recollectionFlags\":[]}");
            CharacterBuild build = new CharacterBuild();
            StoryState state = new StoryState();
            CharacterProgression progression = new CharacterProgression(LoadRules());
            InsightLedger insight = new InsightLedger();

            Assert.IsTrue(PrototypeSaveStore.TryLoad(_savePath, build, state, progression, insight, out string error), error);

            Assert.AreEqual(2, build.EarnedPoints);
            Assert.AreEqual(3, build.GetValue(CoreAttribute.Physique));
            Assert.AreEqual(0, progression.Experience);
            Assert.AreEqual(1, progression.Level);
            Assert.AreEqual(0, progression.SpentSkillPoints);
            Assert.IsTrue(state.IsSet(StoryNamespace.Objective, "door_open"));
        }

        [Test]
        public void Load_RejectsUnsupportedSchemaWithoutMutatingLiveState()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(_savePath, "{\"schemaVersion\":99,\"attributeValues\":[1,1,1,1,1],\"objectiveFlags\":[],\"recollectionFlags\":[]}");
            CharacterBuild build = new CharacterBuild();
            build.TryAdjust(CoreAttribute.Physique, 1);
            StoryState state = new StoryState();
            state.Set(StoryNamespace.Objective, "keep");
            CharacterProgression progression = new CharacterProgression(LoadRules());
            progression.AwardExperience("scene:keep", 8);

            Assert.IsFalse(PrototypeSaveStore.TryLoad(_savePath, build, state, progression, new InsightLedger(), out string error));
            StringAssert.Contains("not supported", error);
            Assert.AreEqual(2, build.GetValue(CoreAttribute.Physique));
            Assert.IsTrue(state.IsSet(StoryNamespace.Objective, "keep"));
            Assert.AreEqual(8, progression.Experience);
        }

        [Test]
        public void Load_RejectsInvalidSnapshotWithoutMutatingAnyState()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(_savePath, "{\"schemaVersion\":2,\"attributeValues\":[5,5,5,1,1],\"earnedPoints\":0,\"objectiveFlags\":[\"replace\"],\"recollectionFlags\":[],\"experience\":5,\"awardedExperienceSources\":[],\"skillIds\":[],\"skillLevels\":[],\"insightValues\":[0,0,0,0,0]}");
            CharacterBuild build = new CharacterBuild();
            StoryState state = new StoryState();
            state.Set(StoryNamespace.Objective, "keep");
            CharacterProgression progression = new CharacterProgression(LoadRules());

            Assert.IsFalse(PrototypeSaveStore.TryLoad(_savePath, build, state, progression, new InsightLedger(), out string error));
            StringAssert.Contains("exceeds", error);
            Assert.AreEqual(1, build.GetValue(CoreAttribute.Physique));
            Assert.IsTrue(state.IsSet(StoryNamespace.Objective, "keep"));
            Assert.IsFalse(state.IsSet(StoryNamespace.Objective, "replace"));
            Assert.AreEqual(0, progression.Experience);
        }

        [Test]
        public void Load_RejectsInflatedEarnedPointsWithoutMutatingAnyState()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(_savePath, "{\"schemaVersion\":2,\"attributeValues\":[1,1,1,1,1],\"earnedPoints\":9,\"objectiveFlags\":[\"replace\"],\"recollectionFlags\":[],\"experience\":0,\"awardedExperienceSources\":[],\"skillIds\":[],\"skillLevels\":[],\"insightValues\":[0,0,0,0,0]}");
            CharacterBuild build = new CharacterBuild();
            build.TryAdjust(CoreAttribute.Physique, 1);
            StoryState state = new StoryState();
            state.Set(StoryNamespace.Objective, "keep");

            Assert.IsFalse(PrototypeSaveStore.TryLoad(_savePath, build, state,
                new CharacterProgression(LoadRules()), new InsightLedger(), out string error));
            StringAssert.Contains("fewer than", error);
            Assert.AreEqual(2, build.GetValue(CoreAttribute.Physique));
            Assert.IsTrue(state.IsSet(StoryNamespace.Objective, "keep"));
            Assert.IsFalse(state.IsSet(StoryNamespace.Objective, "replace"));
        }

        [Test]
        public void Load_MissingFileReturnsActionableFailure()
        {
            Assert.IsFalse(PrototypeSaveStore.TryLoad(_savePath, new CharacterBuild(), new StoryState(),
                new CharacterProgression(LoadRules()), new InsightLedger(), out string error));
            StringAssert.Contains("No prototype save", error);
        }
    }
}
