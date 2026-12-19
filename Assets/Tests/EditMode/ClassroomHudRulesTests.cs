using NUnit.Framework;
using PostSchool.Ui;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// The status rail's pure rules: when the rail is owed, and how its counters are worded. No
    /// scene, no graphics — the strings here are the rail's contract with the PlayMode test that
    /// reads them back off the live HUD.
    /// </summary>
    [TestFixture]
    public sealed class ClassroomHudRulesTests
    {
        [Test]
        public void The_rail_is_owed_only_once_the_build_is_confirmed_and_nothing_else_owns_the_screen()
        {
            Assert.IsTrue(ClassroomHudRules.IsOwed(buildComplete: true, sceneOwnsScreen: false),
                "the confirmed classroom is exactly when the rail belongs on screen");
            Assert.IsFalse(ClassroomHudRules.IsOwed(buildComplete: true, sceneOwnsScreen: true),
                "a scene-owned screen takes the rail down with it");
            Assert.IsFalse(ClassroomHudRules.IsOwed(buildComplete: false, sceneOwnsScreen: false),
                "the creation sheet owns the screen before confirmation");
            Assert.IsFalse(ClassroomHudRules.IsOwed(buildComplete: false, sceneOwnsScreen: true));
        }

        [Test]
        public void Unspent_line_reports_the_budget_then_the_cleared_state()
        {
            Assert.AreEqual("未分配 3 点", ClassroomHudRules.UnspentLine(3));
            Assert.AreEqual("点数已分配完", ClassroomHudRules.UnspentLine(0),
                "an exhausted budget states the cleared condition, not a zero count");
            Assert.AreEqual("点数已分配完", ClassroomHudRules.UnspentLine(-1),
                "a negative budget means the draft was already confirmed");
        }

        [Test]
        public void Skill_and_insight_line_reads_the_real_counters()
        {
            Assert.AreEqual("技能点 0 · 洞察 0", ClassroomHudRules.SkillAndInsightLine(0, 0));
            Assert.AreEqual("技能点 3 · 洞察 5", ClassroomHudRules.SkillAndInsightLine(3, 5),
                "skill points come first, insight second — the order is the rail's, not the ledger's");
        }

        [Test]
        public void Slot_line_names_a_real_record_slot()
        {
            Assert.AreEqual("记录 01 · 界面占位稿", ClassroomHudRules.SlotLine(1));
            Assert.AreEqual("记录 03 · 界面占位稿", ClassroomHudRules.SlotLine(3));
            Assert.AreEqual("记录 01 · 界面占位稿", ClassroomHudRules.SlotLine(0),
                "an out-of-range slot clamps to the first record");
            Assert.AreEqual("记录 03 · 界面占位稿", ClassroomHudRules.SlotLine(12),
                "…and to the last, never to a record that does not exist");
        }

        [Test]
        public void Notches_fill_left_to_right_and_stop_at_the_cap()
        {
            for (int index = 0; index < 3; index++)
            {
                Assert.IsTrue(ClassroomHudRules.NotchFilled(index, 3),
                    "notch " + index + " is spent at value three");
            }

            Assert.IsFalse(ClassroomHudRules.NotchFilled(3, 3), "the fourth notch stays open at three");
            Assert.IsFalse(ClassroomHudRules.NotchFilled(0, 0), "a base value lights no notch");
        }

        [Test]
        public void Level_fraction_is_clamped_to_the_notch_strip()
        {
            Assert.AreEqual(0f, ClassroomHudRules.LevelFraction(0));
            Assert.AreEqual(1f, ClassroomHudRules.LevelFraction(5), "the cap fills the strip");
            Assert.AreEqual(0.8f, ClassroomHudRules.LevelFraction(4), 1e-4f);
            Assert.GreaterOrEqual(ClassroomHudRules.LevelFraction(-3), 0f, "below base clamps to the floor");
            Assert.LessOrEqual(ClassroomHudRules.LevelFraction(99), 1f, "above cap clamps to the ceiling");
        }
    }
}
