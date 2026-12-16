using NUnit.Framework;
using PostSchool.Ui.Menu;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    [TestFixture]
    public sealed class GamePauseControllerTests
    {
        [SetUp]
        public void SetUp()
        {
            GamePauseController.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            GamePauseController.Reset();
        }

        [Test]
        public void HoldAndRelease_OneReasonOwnsTimeScale()
        {
            GamePauseController.Hold(GamePauseController.DialogueReason);
            Assert.IsTrue(GamePauseController.IsPaused);
            Assert.AreEqual(0f, Time.timeScale);

            GamePauseController.Release(GamePauseController.DialogueReason);
            Assert.IsFalse(GamePauseController.IsPaused);
            Assert.AreEqual(1f, Time.timeScale);
        }

        [Test]
        public void TwoReasons_MustBothBeReleasedBeforeTheWorldRuns()
        {
            GamePauseController.Hold(GamePauseController.DialogueReason);
            GamePauseController.Hold(GamePauseController.MenuReason);
            Assert.AreEqual(2, GamePauseController.ReasonCount);

            GamePauseController.Release(GamePauseController.MenuReason);
            Assert.IsTrue(GamePauseController.IsPaused);
            Assert.AreEqual(0f, Time.timeScale, "the dialogue still owns the pause");

            GamePauseController.Release(GamePauseController.DialogueReason);
            Assert.AreEqual(1f, Time.timeScale);
        }

        [Test]
        public void DuplicateHoldDoesNotAddAReasonTwice()
        {
            GamePauseController.Hold(GamePauseController.MenuReason);
            GamePauseController.Hold(GamePauseController.MenuReason);
            Assert.AreEqual(1, GamePauseController.ReasonCount);
            GamePauseController.Release(GamePauseController.MenuReason);
            Assert.IsFalse(GamePauseController.IsPaused);
        }

        [Test]
        public void ReleaseAllExcept_KeepsTheNamedOwner()
        {
            GamePauseController.Hold(GamePauseController.DialogueReason);
            GamePauseController.Hold(GamePauseController.MenuReason);
            GamePauseController.ReleaseAllExcept(GamePauseController.DialogueReason);
            Assert.AreEqual(1, GamePauseController.ReasonCount);
            Assert.IsTrue(GamePauseController.HasReason(GamePauseController.DialogueReason));
            Assert.IsFalse(GamePauseController.HasReason(GamePauseController.MenuReason));
            Assert.AreEqual(0f, Time.timeScale);
        }
    }
}
