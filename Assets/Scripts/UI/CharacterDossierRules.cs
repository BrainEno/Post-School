using System;
using System.Collections.Generic;
using System.Text;
using PostSchool.Character;

namespace PostSchool.Ui
{
    /// <summary>
    /// Text and fraction rules for the character dossier. Everything the dossier prints about growth is
    /// computed here from the model, so the view can be replaced without changing what the numbers mean.
    /// </summary>
    public static class CharacterDossierRules
    {
        public static string LevelLine(CharacterProgression progression)
        {
            RequireProgression(progression);
            return $"等级 {progression.Level} / {progression.MaxLevel}";
        }

        public static string ExperienceLine(CharacterProgression progression)
        {
            RequireProgression(progression);
            return progression.IsMaxLevel
                ? $"经验 {progression.Experience} · 已达最高等级"
                : $"经验 {progression.Experience} / {progression.ExperienceForNextLevel}";
        }

        /// <summary>How far through the current level the experience is, 0 to 1. Full at the maximum level.</summary>
        public static float ExperienceFraction(CharacterProgression progression)
        {
            RequireProgression(progression);
            if (progression.IsMaxLevel) return 1f;

            int start = progression.ExperienceAtLevelStart;
            int next = progression.ExperienceForNextLevel;
            float fraction = (float)(progression.Experience - start) / (next - start);
            return Math.Max(0f, Math.Min(1f, fraction));
        }

        /// <summary>Confirmed skill points, the figure the player can spend.</summary>
        public static string PointsLine(CharacterProgression progression)
        {
            RequireProgression(progression);
            return $"可用技能点 {progression.UnspentSkillPoints}";
        }

        /// <summary>The footer's budget sentence: confirmed points, this draft's spend, and what would be left.</summary>
        public static string BudgetLine(SkillAllocationDraft draft)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            return $"可用 {draft.UnspentConfirmed} 点 · 本次分配 {draft.PointsSpent} 点 · 确认后剩余 {draft.PointsAvailable} 点";
        }

        /// <summary>Cost of the next level, or the maximum notice when the skill cannot rise further.</summary>
        public static string NextCostLine(int nextStepCost)
        {
            return nextStepCost < 0 ? "已满级" : $"下一级 {nextStepCost} 点";
        }

        /// <summary>What a level does in play. Level 0 is stated plainly, since the sheet should never imply a hidden bonus.</summary>
        public static string EffectLine(CheckFormula formula, int level)
        {
            if (formula == null) throw new ArgumentNullException(nameof(formula));
            if (level <= 0) return "当前效果：尚未训练，相关检定不计入这一项。";
            return $"当前效果：相关检定评分 +{formula.SkillWeight * level}";
        }

        /// <summary>
        /// Every check that uses the skill, with its difficulty and the rating the character has now. The
        /// rating uses confirmed levels only, so the line describes the game as it is, not a pending draft.
        /// </summary>
        public static string ChecksLines(CharacterRules rules, SkillDefinition skill, CharacterBuild build, CharacterProgression progression)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (skill == null) throw new ArgumentNullException(nameof(skill));
            if (build == null) throw new ArgumentNullException(nameof(build));
            RequireProgression(progression);

            IReadOnlyList<SkillCheckDefinition> checks = rules.ChecksFor(skill.Id);
            if (checks.Count == 0)
            {
                return "关联检定：暂无。此技能尚未接入任何检定，等级只影响上方的说明。";
            }

            int rating = SkillCheckResolver.RatingFor(rules.Formula, build.GetValue(skill.Attribute), progression.SkillLevel(skill.Id));
            StringBuilder text = new StringBuilder("关联检定：");
            foreach (SkillCheckDefinition check in checks)
            {
                string verdict = rating >= check.Difficulty ? "达到" : "未达到";
                text.Append("\n· ").Append(check.Label)
                    .Append("，难度 ").Append(check.Difficulty)
                    .Append("，当前评分 ").Append(rating)
                    .Append("（").Append(verdict).Append("）");
            }

            return text.ToString();
        }

        /// <summary>Tags as one line, e.g. "检定标签：体力、持久".</summary>
        public static string TagsLine(SkillDefinition skill)
        {
            if (skill == null) throw new ArgumentNullException(nameof(skill));
            return "检定标签：" + string.Join("、", skill.CheckTags);
        }

        /// <summary>A short statement of the one thing the draft has done or refused, for the footer.</summary>
        public static string ConfirmedMessage(CharacterProgression progression)
        {
            RequireProgression(progression);
            return $"已确认。可用技能点还剩 {progression.UnspentSkillPoints} 点。";
        }

        private static void RequireProgression(CharacterProgression progression)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
        }
    }
}
