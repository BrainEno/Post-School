using NUnit.Framework;
using PostSchool.Character;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    [TestFixture]
    public sealed class CharacterProgressionTests
    {
        private static CharacterRules LoadRules()
        {
            TextAsset asset = Resources.Load<TextAsset>("Character/character_rules");
            Assert.IsNotNull(asset, "character_rules.json must live under Assets/Resources/Character.");
            return CharacterRules.FromJson(asset.text, "character_rules");
        }

        [Test]
        public void Level_FollowsConfiguredExperienceThresholds()
        {
            CharacterRules rules = LoadRules();
            CharacterProgression progression = new CharacterProgression(rules);
            int threshold = rules.Progression.ExperienceForLevel(2);

            progression.AwardExperience("scene:test", threshold - 1);
            Assert.AreEqual(1, progression.Level);

            progression.AwardExperience("scene:test_two", 1);
            Assert.AreEqual(2, progression.Level);
        }

        [Test]
        public void SameSourceAwardsExperienceOnlyOnce()
        {
            CharacterProgression progression = new CharacterProgression(LoadRules());

            ExperienceAward first = progression.AwardExperience("inspect:schoolbag", 1);
            ExperienceAward second = progression.AwardExperience("inspect:schoolbag", 1);

            Assert.IsTrue(first.WasAwarded);
            Assert.IsFalse(second.WasAwarded);
            Assert.AreEqual(1, progression.Experience);
        }

        [Test]
        public void LevelUpGrantsSkillPointsAndSpendingIsCapped()
        {
            CharacterRules rules = LoadRules();
            CharacterProgression progression = new CharacterProgression(rules);
            Assert.AreEqual(rules.Progression.StartingSkillPoints, progression.UnspentSkillPoints);

            progression.AwardExperience("scene:levelup", rules.Progression.ExperienceForLevel(2));
            int granted = rules.Progression.StartingSkillPoints + rules.Progression.SkillPointsPerLevel;
            Assert.AreEqual(granted, progression.UnspentSkillPoints);

            int[] tooMany = new int[rules.Skills.Count];
            tooMany[0] = rules.Skills[0].MaxLevel;
            Assert.IsFalse(progression.TryApplySkillLevels(tooMany, out string error));
            Assert.IsFalse(string.IsNullOrEmpty(error));
            Assert.AreEqual(0, progression.SpentSkillPoints, "A rejected allocation must not spend anything.");
        }

        [Test]
        public void DraftRevertLeavesConfirmedProgressionUntouched()
        {
            CharacterRules rules = LoadRules();
            CharacterProgression progression = new CharacterProgression(rules);
            progression.AwardExperience("scene:draft", rules.Progression.ExperienceForLevel(2));
            SkillAllocationDraft draft = new SkillAllocationDraft(progression);
            string skillId = rules.Skills[0].Id;
            int available = draft.PointsAvailable;

            int cost = draft.NextStepCost(skillId);

            Assert.IsTrue(draft.TryIncrease(skillId, out string reason), reason);
            Assert.IsTrue(draft.HasChanges);
            Assert.AreEqual(available - cost, draft.PointsAvailable, "The pending step must reserve its cost.");
            Assert.AreEqual(0, progression.SpentSkillPoints, "The live progression must not change while pending.");

            draft.Revert();
            Assert.IsFalse(draft.HasChanges);
            Assert.AreEqual(0, draft.ConfirmedLevel(skillId));
            Assert.AreEqual(0, draft.PendingLevel(skillId));
            Assert.AreEqual(available, draft.PointsAvailable);
            Assert.AreEqual(0, progression.SpentSkillPoints);
        }

        [Test]
        public void DraftConfirmWritesOnlyTheConfirmedLevels()
        {
            CharacterRules rules = LoadRules();
            CharacterProgression progression = new CharacterProgression(rules);
            progression.AwardExperience("scene:confirm", rules.Progression.ExperienceForLevel(2));
            SkillAllocationDraft draft = new SkillAllocationDraft(progression);
            string skillId = rules.Skills[0].Id;

            Assert.IsTrue(draft.TryIncrease(skillId, out string reason), reason);
            Assert.AreEqual(0, progression.SkillLevel(skillId), "Pending edits must not reach the live progression.");
            Assert.IsTrue(draft.TryConfirm(out string error), error);

            Assert.AreEqual(1, progression.SkillLevel(skillId));
            Assert.AreEqual(1, draft.ConfirmedLevel(skillId));
            Assert.IsFalse(draft.HasChanges);
        }
    }
}
