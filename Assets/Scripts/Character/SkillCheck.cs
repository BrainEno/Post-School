using System;

namespace PostSchool.Character
{
    /// <summary>
    /// The outcome of one skill check. Everything a presenter needs to explain the result is here, so no
    /// caller has to recompute the rating to print it.
    /// </summary>
    public readonly struct SkillCheckResult
    {
        public SkillCheckResult(string checkId, string label, string skillId, CoreAttribute attribute,
            int attributeValue, int skillLevel, int rating, int difficulty)
        {
            CheckId = checkId;
            Label = label;
            SkillId = skillId;
            Attribute = attribute;
            AttributeValue = attributeValue;
            SkillLevel = skillLevel;
            Rating = rating;
            Difficulty = difficulty;
        }

        public string CheckId { get; }

        public string Label { get; }

        public string SkillId { get; }

        public CoreAttribute Attribute { get; }

        public int AttributeValue { get; }

        public int SkillLevel { get; }

        /// <summary>The number the formula produced from the attribute and the skill.</summary>
        public int Rating { get; }

        public int Difficulty { get; }

        /// <summary>Deterministic: the check passes when the rating meets the difficulty. There is no dice roll.</summary>
        public bool Passed => Rating >= Difficulty;

        public int Margin => Rating - Difficulty;
    }

    /// <summary>
    /// The one place a skill check is resolved. Dialogue choices, inspections and any future event call this;
    /// none of them carries its own arithmetic. The weights come from <see cref="CharacterRules.Formula"/>.
    /// </summary>
    public static class SkillCheckResolver
    {
        /// <summary>rating = attributeWeight × attribute + skillWeight × skill level.</summary>
        public static int RatingFor(CheckFormula formula, int attributeValue, int skillLevel)
        {
            if (formula == null) throw new ArgumentNullException(nameof(formula));
            return formula.AttributeWeight * attributeValue + formula.SkillWeight * skillLevel;
        }

        public static SkillCheckResult Resolve(CharacterBuild build, CharacterProgression progression, string checkId)
        {
            if (build == null) throw new ArgumentNullException(nameof(build));
            if (progression == null) throw new ArgumentNullException(nameof(progression));

            CharacterRules rules = progression.Rules;
            SkillCheckDefinition check = rules.Check(checkId);
            SkillDefinition skill = rules.Skill(check.SkillId);

            int attributeValue = build.GetValue(skill.Attribute);
            int skillLevel = progression.SkillLevel(skill.Id);
            int rating = RatingFor(rules.Formula, attributeValue, skillLevel);
            return new SkillCheckResult(check.Id, check.Label, skill.Id, skill.Attribute,
                attributeValue, skillLevel, rating, check.Difficulty);
        }

        /// <summary>One line for the dialogue and the sheet, e.g. "观察 · 书包侧袋：评分 5 / 难度 4 · 达到".</summary>
        public static string Describe(SkillCheckResult result)
        {
            string verdict = result.Passed ? "达到" : "未达到";
            return $"{result.Label}：评分 {result.Rating} / 难度 {result.Difficulty} · {verdict}";
        }
    }
}
