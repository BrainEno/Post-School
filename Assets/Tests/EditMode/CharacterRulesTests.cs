using System.Collections.Generic;
using NUnit.Framework;
using PostSchool.Character;
using PostSchool.Narrative;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    [TestFixture]
    public sealed class CharacterRulesTests
    {
        private static CharacterRules LoadRules()
        {
            TextAsset asset = Resources.Load<TextAsset>("Character/character_rules");
            Assert.IsNotNull(asset, "character_rules.json must live under Assets/Resources/Character.");
            return CharacterRules.FromJson(asset.text, "character_rules");
        }

        [Test]
        public void ShippedRulesDeclarePlaceholderStatus()
        {
            Assert.AreEqual("placeholder_pending_owner_text", LoadRules().Status);
        }

        [Test]
        public void EveryAttributeHasSkillsWithUniqueIdsAndCosts()
        {
            CharacterRules rules = LoadRules();
            HashSet<string> ids = new HashSet<string>();
            foreach (SkillDefinition skill in rules.Skills)
            {
                Assert.IsTrue(ids.Add(skill.Id), "Duplicate skill id " + skill.Id);
                Assert.Greater(skill.MaxLevel, 0);
                Assert.IsNotNull(skill.CheckTags);
            }

            foreach (CoreAttribute attribute in System.Enum.GetValues(typeof(CoreAttribute)))
            {
                Assert.IsTrue(rules.SkillsFor(attribute).Count > 0, attribute + " has no skills.");
            }
        }

        [Test]
        public void EveryInspectionReferencesAKnownCheckAndSkill()
        {
            CharacterRules rules = LoadRules();
            Assert.IsTrue(rules.Inspections.Count > 0);
            foreach (InspectionRule inspection in rules.Inspections)
            {
                SkillCheckDefinition check = rules.Check(inspection.CheckId);
                Assert.IsNotNull(check, "Unknown check " + inspection.CheckId);
                Assert.IsNotNull(rules.Skill(check.SkillId));
            }
        }

        [Test]
        public void CheckFormulaIsDeterministicAndUsesConfiguredWeights()
        {
            CheckFormula formula = LoadRules().Formula;
            Assert.AreEqual(
                formula.AttributeWeight * 3 + formula.SkillWeight * 2,
                SkillCheckResolver.RatingFor(formula, 3, 2));
            Assert.AreEqual(
                SkillCheckResolver.RatingFor(formula, 3, 2),
                SkillCheckResolver.RatingFor(formula, 3, 2));
        }
    }
}
