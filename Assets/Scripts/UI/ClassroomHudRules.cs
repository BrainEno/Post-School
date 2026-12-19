using System;
using PostSchool.Character;

namespace PostSchool.Ui
{
    /// <summary>
    /// Presentation rules for the in-game status rail, kept free of scene state so they can be tested
    /// without a classroom: when the rail is owed, what each footer line says, how a value maps onto
    /// the notch ladder and the vessel fill. Point budgets and progression stay owned by
    /// <see cref="CharacterBuild"/> and <see cref="CharacterProgression"/>; this class only formats.
    /// See docs/INGAME_UI.md.
    /// </summary>
    public static class ClassroomHudRules
    {
        /// <summary>
        /// Whether the rail should be on screen. It is owed only after the allocation sheet has been
        /// confirmed, and never while another scene-owned screen (opening, dialogue, sheet, dossier,
        /// curtain) holds the view — the dialogue column lives on the same right edge.
        /// </summary>
        public static bool IsOwed(bool buildComplete, bool sceneOwnsScreen)
        {
            return buildComplete && !sceneOwnsScreen;
        }

        /// <summary>The creation budget footer. Zero is stated plainly, not hidden.</summary>
        public static string UnspentLine(int remainingPoints)
        {
            return remainingPoints > 0
                ? $"未分配 {remainingPoints} 点"
                : "点数已分配完";
        }

        /// <summary>Growth the player can spend plus banked insight, in one line.</summary>
        public static string SkillAndInsightLine(int unspentSkillPoints, int insightTotal)
        {
            return $"技能点 {unspentSkillPoints} · 洞察 {insightTotal}";
        }

        /// <summary>The record slot this session writes to, plus the placeholder-copy notice.</summary>
        public static string SlotLine(int slot)
        {
            int clamped = Math.Max(1, Math.Min(3, slot));
            return $"记录 {clamped:00} · 界面占位稿";
        }

        /// <summary>Notch ladders read as printed boxes, not as a bar: slot n is paid while value > n.</summary>
        public static bool NotchFilled(int notchIndex, int attributeValue)
        {
            return notchIndex < attributeValue;
        }

        /// <summary>How full the attribute's vessel glyph is, 0..1 of the provisional cap.</summary>
        public static float LevelFraction(int attributeValue)
        {
            if (attributeValue <= 0f) return 0f;
            float fraction = attributeValue / (float)CharacterBuild.AttributeCap;
            return Math.Max(0f, Math.Min(1f, fraction));
        }
    }
}
