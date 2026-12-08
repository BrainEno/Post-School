using System;

namespace PostSchool.Character
{
    /// <summary>
    /// Pending skill levels for the dossier. The draft is a copy: it reads the confirmed progression, changes
    /// only its own table, and writes to the progression in one call, <see cref="TryConfirm"/>.
    ///
    /// Unconfirmed changes therefore cannot reach the character. Closing the dossier without confirming,
    /// or calling <see cref="Revert"/>, discards them exactly. A pending increase can be undone one step at
    /// a time; a confirmed level cannot, because the progression refuses to lower it.
    /// </summary>
    public sealed class SkillAllocationDraft
    {
        private readonly CharacterProgression _progression;
        private readonly int[] _confirmed;
        private readonly int[] _pending;

        public SkillAllocationDraft(CharacterProgression progression)
        {
            _progression = progression ?? throw new ArgumentNullException(nameof(progression));
            _confirmed = _progression.CopySkillLevels();
            _pending = (int[])_confirmed.Clone();
        }

        /// <summary>Points the confirmed progression can pay for, before any pending change.</summary>
        public int UnspentConfirmed => _progression.UnspentSkillPoints;

        /// <summary>Points this draft's pending increases would cost.</summary>
        public int PointsSpent
        {
            get
            {
                int spent = 0;
                for (int i = 0; i < _pending.Length; i++)
                {
                    SkillDefinition skill = _progression.Rules.Skills[i];
                    spent += skill.TotalCostToReach(_pending[i]) - skill.TotalCostToReach(_confirmed[i]);
                }

                return spent;
            }
        }

        /// <summary>Points still free after the pending increases. Never negative.</summary>
        public int PointsAvailable => _progression.UnspentSkillPoints - PointsSpent;

        public bool HasChanges
        {
            get
            {
                for (int i = 0; i < _pending.Length; i++)
                {
                    if (_pending[i] != _confirmed[i]) return true;
                }

                return false;
            }
        }

        public int ConfirmedLevel(string skillId) => _confirmed[IndexOf(skillId)];

        public int PendingLevel(string skillId) => _pending[IndexOf(skillId)];

        /// <summary>Points the next step costs, or -1 when the skill is already at its maximum.</summary>
        public int NextStepCost(string skillId)
        {
            int index = IndexOf(skillId);
            SkillDefinition skill = _progression.Rules.Skills[index];
            return _pending[index] >= skill.MaxLevel ? -1 : skill.CostOfLevel(_pending[index] + 1);
        }

        public bool CanIncrease(string skillId)
        {
            int cost = NextStepCost(skillId);
            return cost > 0 && cost <= PointsAvailable;
        }

        public bool CanDecrease(string skillId)
        {
            return _pending[IndexOf(skillId)] > _confirmed[IndexOf(skillId)];
        }

        /// <summary>Adds one pending level. On refusal, <paramref name="reason"/> says which rule stopped it.</summary>
        public bool TryIncrease(string skillId, out string reason)
        {
            int index = IndexOf(skillId);
            SkillDefinition skill = _progression.Rules.Skills[index];
            if (_pending[index] >= skill.MaxLevel)
            {
                reason = $"{skill.Name} 已达到等级上限 {skill.MaxLevel}。";
                return false;
            }

            int cost = skill.CostOfLevel(_pending[index] + 1);
            if (cost > PointsAvailable)
            {
                reason = $"{skill.Name} 需要 {cost} 点，可用点数不足（剩余 {PointsAvailable} 点）。";
                return false;
            }

            _pending[index]++;
            reason = string.Empty;
            return true;
        }

        /// <summary>Removes one pending level. A confirmed level cannot be removed here.</summary>
        public bool TryDecrease(string skillId, out string reason)
        {
            int index = IndexOf(skillId);
            SkillDefinition skill = _progression.Rules.Skills[index];
            if (_pending[index] <= _confirmed[index])
            {
                reason = $"{skill.Name} 没有未确认的修改可以撤销。";
                return false;
            }

            _pending[index]--;
            reason = string.Empty;
            return true;
        }

        /// <summary>Discards every pending change and returns the draft to the confirmed levels.</summary>
        public void Revert()
        {
            Array.Copy(_confirmed, _pending, _confirmed.Length);
        }

        /// <summary>
        /// Writes the pending levels into the progression. On success the draft adopts them as its new
        /// baseline. On failure the progression is untouched and the draft keeps its pending changes.
        /// </summary>
        public bool TryConfirm(out string error)
        {
            if (!HasChanges)
            {
                error = "没有需要确认的修改。";
                return false;
            }

            if (!_progression.TryApplySkillLevels(_pending, out error))
            {
                return false;
            }

            Array.Copy(_pending, _confirmed, _pending.Length);
            error = string.Empty;
            return true;
        }

        private int IndexOf(string skillId)
        {
            if (!_progression.Rules.TryGetSkill(skillId, out SkillDefinition skill))
            {
                throw new ArgumentException($"No skill '{skillId}' in character rules '{_progression.Rules.Id}'.", nameof(skillId));
            }

            for (int i = 0; i < _progression.Rules.Skills.Count; i++)
            {
                if (_progression.Rules.Skills[i].Id == skill.Id) return i;
            }

            throw new InvalidOperationException($"Skill '{skillId}' was found but has no index; the rules table is inconsistent.");
        }
    }
}
