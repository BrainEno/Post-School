using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using PostSchool.Narrative;
using UnityEngine;

namespace PostSchool.Character
{
    /// <summary>
    /// The validated, read-only form of Assets/Resources/Character/character_rules.json: the experience
    /// curve, the check formula, every skill, every skill check and the scene hooks that use them.
    ///
    /// Numbers live here, not in scripts. A skill check written in dialogue or a prop written in the
    /// scene names an id; this class is the only place that turns the id into a difficulty and a skill.
    /// Loading fails with an actionable message rather than producing a half-working table.
    /// </summary>
    public sealed class CharacterRules
    {
        private static readonly Regex IdPattern = new Regex("^[a-z][a-z0-9_]*$", RegexOptions.CultureInvariant);

        private readonly Dictionary<string, SkillDefinition> _skillsById = new Dictionary<string, SkillDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, SkillCheckDefinition> _checksById = new Dictionary<string, SkillCheckDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, InspectionRule> _inspectionsByProp = new Dictionary<string, InspectionRule>(StringComparer.Ordinal);
        private readonly List<SkillDefinition> _skills = new List<SkillDefinition>();
        private readonly List<SkillCheckDefinition> _checks = new List<SkillCheckDefinition>();
        private readonly List<InspectionRule> _inspections = new List<InspectionRule>();

        private CharacterRules(
            string id,
            string status,
            string protagonistName,
            ProgressionRules progression,
            CheckFormula formula,
            IList<SkillDefinition> skills,
            IList<SkillCheckDefinition> checks,
            IList<InspectionRule> inspections)
        {
            Id = id;
            Status = status;
            ProtagonistName = protagonistName;
            Progression = progression;
            Formula = formula;

            foreach (SkillDefinition skill in skills)
            {
                if (_skillsById.ContainsKey(skill.Id))
                {
                    throw new InvalidDataException($"Skill id '{skill.Id}' is defined more than once.");
                }

                _skillsById.Add(skill.Id, skill);
                _skills.Add(skill);
            }

            foreach (CoreAttribute attribute in (CoreAttribute[])Enum.GetValues(typeof(CoreAttribute)))
            {
                bool any = false;
                foreach (SkillDefinition skill in _skills)
                {
                    any |= skill.Attribute == attribute;
                }

                if (!any)
                {
                    throw new InvalidDataException($"No skill is listed under {attribute}. Every core attribute needs at least one skill.");
                }
            }

            foreach (SkillCheckDefinition check in checks)
            {
                if (_checksById.ContainsKey(check.Id))
                {
                    throw new InvalidDataException($"Skill check id '{check.Id}' is defined more than once.");
                }

                if (!_skillsById.ContainsKey(check.SkillId))
                {
                    throw new InvalidDataException($"Skill check '{check.Id}' names unknown skill '{check.SkillId}'.");
                }

                _checksById.Add(check.Id, check);
                _checks.Add(check);
            }

            foreach (InspectionRule rule in inspections)
            {
                if (_inspectionsByProp.ContainsKey(rule.PropId))
                {
                    throw new InvalidDataException($"More than one inspection check is bound to prop '{rule.PropId}'.");
                }

                if (!_checksById.ContainsKey(rule.CheckId))
                {
                    throw new InvalidDataException($"Inspection of prop '{rule.PropId}' names unknown skill check '{rule.CheckId}'.");
                }

                _inspectionsByProp.Add(rule.PropId, rule);
                _inspections.Add(rule);
            }
        }

        public string Id { get; }

        /// <summary>Authoring status. Placeholder copy must stay identifiable until the owner approves it.</summary>
        public string Status { get; }

        public string ProtagonistName { get; }

        public ProgressionRules Progression { get; }

        public CheckFormula Formula { get; }

        public IReadOnlyList<SkillDefinition> Skills => _skills;

        public IReadOnlyList<SkillCheckDefinition> Checks => _checks;

        public IReadOnlyList<InspectionRule> Inspections => _inspections;

        /// <summary>Parses and validates the rules file. Every problem is reported with the source name.</summary>
        public static CharacterRules FromJson(string json, string sourceName)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException($"Character rules '{sourceName}' are empty. Check the TextAsset import.", nameof(json));
            }

            CharacterRulesFile file;
            try
            {
                file = JsonUtility.FromJson<CharacterRulesFile>(json);
            }
            catch (ArgumentException parseError)
            {
                throw new ArgumentException($"Character rules '{sourceName}' are not valid JSON: {parseError.Message}", nameof(json), parseError);
            }

            if (file == null)
            {
                throw new ArgumentException($"Character rules '{sourceName}' parsed to nothing.", nameof(json));
            }

            try
            {
                return Build(file);
            }
            catch (ArgumentException error)
            {
                throw new InvalidDataException($"Character rules '{sourceName}' are unusable: {error.Message}", error);
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"Character rules '{sourceName}' are unusable: {error.Message}", error);
            }
        }

        public bool TryGetSkill(string skillId, out SkillDefinition skill)
        {
            return _skillsById.TryGetValue(skillId ?? string.Empty, out skill);
        }

        /// <summary>The skill with this id. An unknown id is a data error, so it throws.</summary>
        public SkillDefinition Skill(string skillId)
        {
            if (!_skillsById.TryGetValue(skillId ?? string.Empty, out SkillDefinition skill))
            {
                throw new KeyNotFoundException($"No skill '{skillId}' in character rules '{Id}'. Check the skill id spelling.");
            }

            return skill;
        }

        /// <summary>The check with this id. An unknown id is a data error, so it throws.</summary>
        public SkillCheckDefinition Check(string checkId)
        {
            if (!_checksById.TryGetValue(checkId ?? string.Empty, out SkillCheckDefinition check))
            {
                throw new KeyNotFoundException($"No skill check '{checkId}' in character rules '{Id}'. Add it to 'checks' or fix the id.");
            }

            return check;
        }

        /// <summary>The inspection hook bound to a prop, or null when the prop has no check.</summary>
        public InspectionRule InspectionFor(string propId)
        {
            return propId != null && _inspectionsByProp.TryGetValue(propId, out InspectionRule rule) ? rule : null;
        }

        public IReadOnlyList<SkillDefinition> SkillsFor(CoreAttribute attribute)
        {
            List<SkillDefinition> result = new List<SkillDefinition>();
            foreach (SkillDefinition skill in _skills)
            {
                if (skill.Attribute == attribute) result.Add(skill);
            }

            return result;
        }

        public IReadOnlyList<SkillCheckDefinition> ChecksFor(string skillId)
        {
            List<SkillCheckDefinition> result = new List<SkillCheckDefinition>();
            foreach (SkillCheckDefinition check in _checks)
            {
                if (check.SkillId == skillId) result.Add(check);
            }

            return result;
        }

        private static CharacterRules Build(CharacterRulesFile file)
        {
            if (string.IsNullOrWhiteSpace(file.id)) throw new ArgumentException("the 'id' field is missing.");
            if (string.IsNullOrWhiteSpace(file.status)) throw new ArgumentException("the 'status' field is missing; placeholder copy must stay identifiable.");
            if (string.IsNullOrWhiteSpace(file.protagonistName)) throw new ArgumentException("the 'protagonistName' field is missing.");
            if (file.progression == null) throw new ArgumentException("the 'progression' block is missing.");
            if (file.checkFormula == null) throw new ArgumentException("the 'checkFormula' block is missing.");
            if (file.skills == null || file.skills.Length == 0) throw new ArgumentException("the 'skills' array is missing or empty.");
            if (file.checks == null) throw new ArgumentException("the 'checks' array is missing (use [] if there are none).");
            if (file.inspections == null) throw new ArgumentException("the 'inspections' array is missing (use [] if there are none).");

            ProgressionRules progression = new ProgressionRules(
                file.progression.levelExperience,
                file.progression.startingSkillPoints,
                file.progression.skillPointsPerLevel,
                file.progression.xpPerScene,
                file.progression.xpPerInspection,
                file.progression.xpPerPassedCheck);
            CheckFormula formula = new CheckFormula(file.checkFormula.attributeWeight, file.checkFormula.skillWeight);

            List<SkillDefinition> skills = new List<SkillDefinition>();
            foreach (SkillFile entry in file.skills)
            {
                if (entry == null) throw new ArgumentException("a skill entry is null.");
                if (!CoreAttributeNames.TryParse(entry.attribute ?? string.Empty, out CoreAttribute attribute))
                {
                    throw new ArgumentException($"skill '{entry.id}' names unknown attribute '{entry.attribute}'.");
                }

                skills.Add(new SkillDefinition(entry.id, attribute, entry.name, entry.description, entry.usage, entry.checkTags, entry.levelCosts));
            }

            List<SkillCheckDefinition> checks = new List<SkillCheckDefinition>();
            foreach (CheckFile entry in file.checks)
            {
                if (entry == null) throw new ArgumentException("a skill check entry is null.");
                checks.Add(new SkillCheckDefinition(entry.id, entry.skill, entry.difficulty, entry.label));
            }

            List<InspectionRule> inspections = new List<InspectionRule>();
            foreach (InspectionFile entry in file.inspections)
            {
                if (entry == null) throw new ArgumentException("an inspection entry is null.");
                inspections.Add(InspectionRule.Create(entry.propId, entry.checkId, entry.revealFlag, entry.revealText, entry.failText));
            }

            return new CharacterRules(file.id, file.status, file.protagonistName, progression, formula, skills, checks, inspections);
        }

        internal static void RequireId(string value, string what)
        {
            if (string.IsNullOrEmpty(value) || !IdPattern.IsMatch(value))
            {
                throw new ArgumentException($"{what} '{value}' must be lowercase letters, digits and underscores, starting with a letter.");
            }
        }

        // The serialised shape. JsonUtility needs public fields on public classes.
        [Serializable]
        public sealed class CharacterRulesFile
        {
            public string id;
            public string status;
            public string protagonistName;
            public ProgressionFile progression;
            public CheckFormulaFile checkFormula;
            public SkillFile[] skills;
            public CheckFile[] checks;
            public InspectionFile[] inspections;
        }

        [Serializable]
        public sealed class ProgressionFile
        {
            public int[] levelExperience;
            public int startingSkillPoints;
            public int skillPointsPerLevel;
            public int xpPerScene;
            public int xpPerInspection;
            public int xpPerPassedCheck;
        }

        [Serializable]
        public sealed class CheckFormulaFile
        {
            public int attributeWeight;
            public int skillWeight;
        }

        [Serializable]
        public sealed class SkillFile
        {
            public string id;
            public string attribute;
            public string name;
            public string description;
            public string usage;
            public string[] checkTags;
            public int[] levelCosts;
        }

        [Serializable]
        public sealed class CheckFile
        {
            public string id;
            public string skill;
            public int difficulty;
            public string label;
        }

        [Serializable]
        public sealed class InspectionFile
        {
            public string propId;
            public string checkId;
            public string revealFlag;
            public string revealText;
            public string failText;
        }
    }

    /// <summary>
    /// How much experience and how many skill points the character can have. Levels are read off the
    /// cumulative experience table; skill points come from two sources only: the starting allowance and
    /// each level gained above level 1.
    /// </summary>
    public sealed class ProgressionRules
    {
        /// <summary>Upper bound on experience thresholds; keeps the level count readable in the sheet.</summary>
        public const int MaxLevelCount = 10;

        private readonly int[] _levelExperience;

        public ProgressionRules(int[] levelExperience, int startingSkillPoints, int skillPointsPerLevel,
            int xpPerScene, int xpPerInspection, int xpPerPassedCheck)
        {
            if (levelExperience == null || levelExperience.Length < 2)
            {
                throw new ArgumentException("levelExperience needs at least two thresholds (level 1 and level 2).");
            }

            if (levelExperience.Length > MaxLevelCount)
            {
                throw new ArgumentException($"levelExperience may list at most {MaxLevelCount} thresholds.");
            }

            if (levelExperience[0] != 0)
            {
                throw new ArgumentException("levelExperience must start at 0 so that level 1 is the starting state.");
            }

            for (int i = 1; i < levelExperience.Length; i++)
            {
                if (levelExperience[i] <= levelExperience[i - 1])
                {
                    throw new ArgumentException($"levelExperience must strictly increase; threshold {i + 1} ({levelExperience[i]}) does not exceed the one before it.");
                }
            }

            RequireNonNegative(startingSkillPoints, nameof(startingSkillPoints));
            RequireNonNegative(skillPointsPerLevel, nameof(skillPointsPerLevel));
            RequireNonNegative(xpPerScene, nameof(xpPerScene));
            RequireNonNegative(xpPerInspection, nameof(xpPerInspection));
            RequireNonNegative(xpPerPassedCheck, nameof(xpPerPassedCheck));

            _levelExperience = (int[])levelExperience.Clone();
            StartingSkillPoints = startingSkillPoints;
            SkillPointsPerLevel = skillPointsPerLevel;
            XpPerScene = xpPerScene;
            XpPerInspection = xpPerInspection;
            XpPerPassedCheck = xpPerPassedCheck;
        }

        public int MaxLevel => _levelExperience.Length;

        public int StartingSkillPoints { get; }

        public int SkillPointsPerLevel { get; }

        /// <summary>Experience awarded once per scene, the first time the scene ends.</summary>
        public int XpPerScene { get; }

        /// <summary>Experience awarded once per prop, the first time it is examined.</summary>
        public int XpPerInspection { get; }

        /// <summary>Experience awarded once per skill check id, the first time it is passed.</summary>
        public int XpPerPassedCheck { get; }

        /// <summary>Experience needed to reach a level. Level 1 needs none.</summary>
        public int ExperienceForLevel(int level)
        {
            if (level < 1 || level > MaxLevel)
            {
                throw new ArgumentOutOfRangeException(nameof(level), level, $"Levels run from 1 to {MaxLevel}.");
            }

            return _levelExperience[level - 1];
        }

        /// <summary>The highest level whose threshold the experience has reached.</summary>
        public int LevelForExperience(int experience)
        {
            if (experience < 0) throw new ArgumentOutOfRangeException(nameof(experience), experience, "Experience cannot be negative.");

            int level = 1;
            for (int i = 1; i < _levelExperience.Length; i++)
            {
                if (experience >= _levelExperience[i]) level = i + 1;
            }

            return level;
        }

        private static void RequireNonNegative(int value, string name)
        {
            if (value < 0) throw new ArgumentException($"{name} cannot be negative (was {value}).");
        }
    }

    /// <summary>Weights for the one check formula: rating = attributeWeight × attribute + skillWeight × skill level.</summary>
    public sealed class CheckFormula
    {
        public CheckFormula(int attributeWeight, int skillWeight)
        {
            if (attributeWeight < 0 || skillWeight < 0)
            {
                throw new ArgumentException("Check formula weights cannot be negative.");
            }

            if (attributeWeight == 0 && skillWeight == 0)
            {
                throw new ArgumentException("At least one check formula weight must be positive, or every check is decided by its difficulty alone.");
            }

            AttributeWeight = attributeWeight;
            SkillWeight = skillWeight;
        }

        public int AttributeWeight { get; }

        public int SkillWeight { get; }
    }

    /// <summary>
    /// One of the thirty skills. A skill belongs to exactly one core attribute, carries a per-level cost
    /// table whose length is its maximum level, and names the check tags it is used for.
    /// </summary>
    public sealed class SkillDefinition
    {
        private readonly int[] _levelCosts;
        private readonly string[] _checkTags;

        public SkillDefinition(string id, CoreAttribute attribute, string name, string description, string usage,
            string[] checkTags, int[] levelCosts)
        {
            CharacterRules.RequireId(id, "Skill id");
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException($"Skill '{id}' has no name.");
            if (string.IsNullOrWhiteSpace(description)) throw new ArgumentException($"Skill '{id}' has no description.");
            if (string.IsNullOrWhiteSpace(usage)) throw new ArgumentException($"Skill '{id}' has no gameplay usage line.");
            if (checkTags == null || checkTags.Length == 0) throw new ArgumentException($"Skill '{id}' has no check tags.");

            if (levelCosts == null || levelCosts.Length == 0 || levelCosts.Length > CharacterBuild.AttributeCap)
            {
                throw new ArgumentException($"Skill '{id}' needs between 1 and {CharacterBuild.AttributeCap} level costs.");
            }

            for (int i = 0; i < levelCosts.Length; i++)
            {
                if (levelCosts[i] < 1) throw new ArgumentException($"Skill '{id}' level {i + 1} must cost at least one point.");
            }

            Id = id;
            Attribute = attribute;
            Name = name;
            Description = description;
            Usage = usage;
            _checkTags = (string[])checkTags.Clone();
            _levelCosts = (int[])levelCosts.Clone();
        }

        public string Id { get; }

        public CoreAttribute Attribute { get; }

        public string Name { get; }

        /// <summary>What the skill is, in the voice of the sheet. Placeholder until the owner approves it.</summary>
        public string Description { get; }

        /// <summary>Where the skill changes the game: which checks, which choices, which objects.</summary>
        public string Usage { get; }

        public IReadOnlyList<string> CheckTags => _checkTags;

        public int MaxLevel => _levelCosts.Length;

        /// <summary>Points needed to go from <c>level - 1</c> to <c>level</c>. Level 1 is the first step.</summary>
        public int CostOfLevel(int level)
        {
            if (level < 1 || level > MaxLevel)
            {
                throw new ArgumentOutOfRangeException(nameof(level), level, $"Skill '{Id}' runs from level 1 to {MaxLevel}.");
            }

            return _levelCosts[level - 1];
        }

        /// <summary>Points needed to reach a level from zero.</summary>
        public int TotalCostToReach(int level)
        {
            if (level < 0 || level > MaxLevel)
            {
                throw new ArgumentOutOfRangeException(nameof(level), level, $"Skill '{Id}' runs from level 0 to {MaxLevel}.");
            }

            int total = 0;
            for (int i = 1; i <= level; i++) total += _levelCosts[i - 1];
            return total;
        }
    }

    /// <summary>A skill check with a fixed difficulty. The id is what dialogue and props refer to.</summary>
    public sealed class SkillCheckDefinition
    {
        public SkillCheckDefinition(string id, string skillId, int difficulty, string label)
        {
            CharacterRules.RequireId(id, "Skill check id");
            CharacterRules.RequireId(skillId, $"Skill check '{id}' skill id");
            if (difficulty < 1) throw new ArgumentException($"Skill check '{id}' difficulty must be at least 1 (was {difficulty}).");
            if (string.IsNullOrWhiteSpace(label)) throw new ArgumentException($"Skill check '{id}' has no label.");

            Id = id;
            SkillId = skillId;
            Difficulty = difficulty;
            Label = label;
        }

        public string Id { get; }

        public string SkillId { get; }

        public int Difficulty { get; }

        /// <summary>Short name shown in the dialogue and the sheet, e.g. "观察 · 书包侧袋".</summary>
        public string Label { get; }
    }

    /// <summary>
    /// Binds one prop to one skill check. A pass reveals the object's hidden detail and writes a story flag;
    /// a failure gives the ordinary description and nothing else, so failing never locks content away.
    /// </summary>
    public sealed class InspectionRule
    {
        private InspectionRule(string propId, string checkId, StoryNamespace revealNamespace, string revealFlag,
            string revealText, string failText)
        {
            PropId = propId;
            CheckId = checkId;
            RevealNamespace = revealNamespace;
            RevealFlag = revealFlag;
            RevealText = revealText;
            FailText = failText;
        }

        public string PropId { get; }

        public string CheckId { get; }

        public StoryNamespace RevealNamespace { get; }

        public string RevealFlag { get; }

        /// <summary>Placeholder until approved. Shown after a passed check.</summary>
        public string RevealText { get; }

        /// <summary>Placeholder until approved. Shown after a failed check.</summary>
        public string FailText { get; }

        /// <summary>Validates one inspection entry. The reveal flag uses the ordinary <c>objective:</c> or <c>recollection:</c> syntax.</summary>
        public static InspectionRule Create(string propId, string checkId, string revealEffect, string revealText, string failText)
        {
            if (string.IsNullOrWhiteSpace(propId)) throw new ArgumentException("An inspection entry has no propId.");
            if (string.IsNullOrWhiteSpace(checkId)) throw new ArgumentException($"Inspection of '{propId}' has no checkId.");
            if (string.IsNullOrWhiteSpace(revealText)) throw new ArgumentException($"Inspection of '{propId}' has no revealText.");
            if (string.IsNullOrWhiteSpace(failText)) throw new ArgumentException($"Inspection of '{propId}' has no failText.");

            try
            {
                StoryEffect.Parse(revealEffect ?? string.Empty, out StoryNamespace storyNamespace, out string flag);
                return new InspectionRule(propId, checkId, storyNamespace, flag, revealText, failText);
            }
            catch (FormatException error)
            {
                throw new ArgumentException($"Inspection of '{propId}' has an invalid revealFlag: {error.Message}", error);
            }
        }
    }
}
