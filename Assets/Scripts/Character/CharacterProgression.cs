using System;
using System.Collections.Generic;

namespace PostSchool.Character
{
    /// <summary>What one experience award did. A refused award (a source already paid out) has <see cref="Gained"/> 0.</summary>
    public readonly struct ExperienceAward
    {
        public ExperienceAward(string source, int gained, int total, int levelBefore, int levelAfter)
        {
            Source = source;
            Gained = gained;
            Total = total;
            LevelBefore = levelBefore;
            LevelAfter = levelAfter;
        }

        public string Source { get; }

        public int Gained { get; }

        public int Total { get; }

        public int LevelBefore { get; }

        public int LevelAfter { get; }

        public int LevelsGained => LevelAfter - LevelBefore;

        public bool WasAwarded => Gained > 0;
    }

    /// <summary>
    /// The growing side of the character: experience, level, skill points and skill levels.
    ///
    /// Attributes keep their own track (<see cref="CharacterBuild"/> plus the <see cref="Narrative.InsightLedger"/>);
    /// this class does not touch them. Ownership of each number is explicit:
    /// <list type="bullet">
    /// <item>Experience is the only stored growth value; the level is read from it, never stored.</item>
    /// <item>Granted skill points are derived from the level, so they can never drift from the experience.</item>
    /// <item>Spent points are derived from the stored skill levels and their cost tables.</item>
    /// </list>
    /// Each experience source (a scene, a prop, a check) pays out at most once, so revisiting a place is not a
    /// way to farm levels. Skill levels only go up through <see cref="TryApplySkillLevels"/>; a point that
    /// has been confirmed cannot be taken back, which is the rule the allocation draft relies on.
    /// </summary>
    public sealed class CharacterProgression
    {
        private readonly CharacterRules _rules;
        private readonly int[] _skillLevels;
        private readonly HashSet<string> _awardedSources = new HashSet<string>(StringComparer.Ordinal);
        private int _experience;

        public CharacterProgression(CharacterRules rules)
        {
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            _skillLevels = new int[_rules.Skills.Count];
        }

        public CharacterRules Rules => _rules;

        public int Experience => _experience;

        public int Level => _rules.Progression.LevelForExperience(_experience);

        public int MaxLevel => _rules.Progression.MaxLevel;

        public bool IsMaxLevel => Level >= MaxLevel;

        /// <summary>Experience at which the current level began.</summary>
        public int ExperienceAtLevelStart => _rules.Progression.ExperienceForLevel(Level);

        /// <summary>Experience needed for the next level, or -1 at the maximum level.</summary>
        public int ExperienceForNextLevel => IsMaxLevel ? -1 : _rules.Progression.ExperienceForLevel(Level + 1);

        /// <summary>Skill points the character has been given so far: the starting allowance plus one grant per level above 1.</summary>
        public int GrantedSkillPoints => _rules.Progression.StartingSkillPoints
            + _rules.Progression.SkillPointsPerLevel * (Level - 1);

        /// <summary>Skill points the confirmed skill levels have cost.</summary>
        public int SpentSkillPoints
        {
            get
            {
                int spent = 0;
                for (int i = 0; i < _skillLevels.Length; i++)
                {
                    spent += _rules.Skills[i].TotalCostToReach(_skillLevels[i]);
                }

                return spent;
            }
        }

        /// <summary>Confirmed points still available to spend.</summary>
        public int UnspentSkillPoints => GrantedSkillPoints - SpentSkillPoints;

        public int SkillLevel(string skillId)
        {
            return _skillLevels[IndexOf(skillId)];
        }

        /// <summary>Confirmed skill levels in the order of <see cref="CharacterRules.Skills"/>.</summary>
        public int[] CopySkillLevels()
        {
            return (int[])_skillLevels.Clone();
        }

        /// <summary>Experience sources already paid out, sorted for a stable save file.</summary>
        public string[] CopyAwardedSources()
        {
            List<string> sources = new List<string>(_awardedSources);
            sources.Sort(StringComparer.Ordinal);
            return sources.ToArray();
        }

        public bool HasAwarded(string source)
        {
            return _awardedSources.Contains(source ?? string.Empty);
        }

        /// <summary>
        /// Pays experience for a named source. The first award for a source is paid in full; any later award
        /// for the same source is refused and reports zero. A zero amount is still recorded as paid, so a
        /// source can be switched off by configuration without becoming a free award later.
        /// </summary>
        public ExperienceAward AwardExperience(string source, int amount)
        {
            if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("An experience award needs a source id, such as 'scene:Opening'.", nameof(source));
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), amount, "Experience awards cannot be negative.");

            int levelBefore = Level;
            if (!_awardedSources.Add(source))
            {
                return new ExperienceAward(source, 0, _experience, levelBefore, levelBefore);
            }

            _experience += amount;
            return new ExperienceAward(source, amount, _experience, levelBefore, Level);
        }

        /// <summary>
        /// Books the experience for a check that was passed. A failed check pays nothing; a passed check pays
        /// once per check id, so retrying a check that already succeeded is not a second reward.
        /// </summary>
        public bool RecordCheck(SkillCheckResult result)
        {
            if (!result.Passed) return false;
            return AwardExperience("check:" + result.CheckId, _rules.Progression.XpPerPassedCheck).WasAwarded;
        }

        /// <summary>
        /// Confirms a complete set of skill levels in one step. <paramref name="levels"/> is indexed like
        /// <see cref="CharacterRules.Skills"/>. Each level must lie in range, must not drop below the current
        /// confirmed level, and the total spend must fit in the points granted. Nothing changes on failure.
        /// </summary>
        public bool TryApplySkillLevels(int[] levels, out string error)
        {
            if (levels == null || levels.Length != _skillLevels.Length)
            {
                error = $"Expected {_skillLevels.Length} skill levels, one per skill in the rules.";
                return false;
            }

            int spend = 0;
            for (int i = 0; i < levels.Length; i++)
            {
                SkillDefinition skill = _rules.Skills[i];
                if (levels[i] < 0 || levels[i] > skill.MaxLevel)
                {
                    error = $"Skill '{skill.Name}' must be between 0 and {skill.MaxLevel} (was {levels[i]}).";
                    return false;
                }

                if (levels[i] < _skillLevels[i])
                {
                    error = $"Skill '{skill.Name}' cannot drop below its confirmed level {_skillLevels[i]}.";
                    return false;
                }

                spend += skill.TotalCostToReach(levels[i]);
            }

            int granted = GrantedSkillPoints;
            if (spend > granted)
            {
                error = $"These levels cost {spend} points, but only {granted} are granted.";
                return false;
            }

            Array.Copy(levels, _skillLevels, levels.Length);
            error = string.Empty;
            return true;
        }

        /// <summary>
        /// Restores a saved progression. Every field is checked before anything is written, so a bad save
        /// leaves the live character as it was. Skills may be listed partially; an unlisted skill is level 0.
        /// </summary>
        public bool TryRestore(int experience, string[] awardedSources, string[] skillIds, int[] skillLevels, out string error)
        {
            if (experience < 0)
            {
                error = $"Saved experience cannot be negative ({experience}).";
                return false;
            }

            if (awardedSources == null)
            {
                error = "The saved experience sources are missing.";
                return false;
            }

            HashSet<string> sources = new HashSet<string>(StringComparer.Ordinal);
            foreach (string source in awardedSources)
            {
                if (string.IsNullOrWhiteSpace(source))
                {
                    error = "Saved experience source names must be non-empty.";
                    return false;
                }

                if (!sources.Add(source))
                {
                    error = $"Saved experience source '{source}' appears more than once.";
                    return false;
                }
            }

            if (skillIds == null || skillLevels == null || skillIds.Length != skillLevels.Length)
            {
                error = "The saved skill list and skill level list must be present and the same length.";
                return false;
            }

            int[] restored = new int[_skillLevels.Length];
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < skillIds.Length; i++)
            {
                if (!_rules.TryGetSkill(skillIds[i], out SkillDefinition skill))
                {
                    error = $"Saved skill '{skillIds[i]}' does not exist in the current rules.";
                    return false;
                }

                if (!seen.Add(skill.Id))
                {
                    error = $"Saved skill '{skill.Id}' appears more than once.";
                    return false;
                }

                if (skillLevels[i] < 0 || skillLevels[i] > skill.MaxLevel)
                {
                    error = $"Saved skill '{skill.Name}' must be between 0 and {skill.MaxLevel} (was {skillLevels[i]}).";
                    return false;
                }

                restored[IndexOf(skill.Id)] = skillLevels[i];
            }

            int spent = 0;
            for (int i = 0; i < restored.Length; i++)
            {
                spent += _rules.Skills[i].TotalCostToReach(restored[i]);
            }

            int level = _rules.Progression.LevelForExperience(experience);
            int granted = _rules.Progression.StartingSkillPoints + _rules.Progression.SkillPointsPerLevel * (level - 1);
            if (spent > granted)
            {
                error = $"Saved skills cost {spent} points, but experience {experience} (level {level}) grants only {granted}.";
                return false;
            }

            _experience = experience;
            _awardedSources.Clear();
            _awardedSources.UnionWith(sources);
            Array.Copy(restored, _skillLevels, restored.Length);
            error = string.Empty;
            return true;
        }

        /// <summary>Returns the character to a fresh start: no experience, no sources, no skill levels.</summary>
        public void Reset()
        {
            _experience = 0;
            _awardedSources.Clear();
            Array.Clear(_skillLevels, 0, _skillLevels.Length);
        }

        private int IndexOf(string skillId)
        {
            for (int i = 0; i < _rules.Skills.Count; i++)
            {
                if (_rules.Skills[i].Id == skillId) return i;
            }

            throw new KeyNotFoundException($"No skill '{skillId}' in character rules '{_rules.Id}'.");
        }
    }
}
