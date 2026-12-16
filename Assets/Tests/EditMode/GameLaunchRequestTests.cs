using NUnit.Framework;
using PostSchool.Ui.Menu;

namespace PostSchool.Tests.EditMode
{
    [TestFixture]
    public sealed class GameLaunchRequestTests
    {
        [SetUp]
        public void SetUp()
        {
            GameLaunchRequest.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            GameLaunchRequest.Reset();
        }

        [Test]
        public void BeginNewGame_IsConsumedOnceAndClampsTheSlot()
        {
            GameLaunchRequest.BeginNewGame(99);
            Assert.AreEqual(GameLaunchMode.NewGame, GameLaunchRequest.Mode);
            Assert.AreEqual(GameSaveCatalog.SlotCount, GameLaunchRequest.ActiveSlotIndex);

            Assert.IsTrue(GameLaunchRequest.TryConsume(out GameLaunchMode mode, out int slot));
            Assert.AreEqual(GameLaunchMode.NewGame, mode);
            Assert.AreEqual(GameSaveCatalog.SlotCount, slot);
            Assert.IsFalse(GameLaunchRequest.TryConsume(out _, out _), "a request is a one-shot message");
        }

        [Test]
        public void BeginLoad_CarriesAReadableSlotToTheBootstrap()
        {
            GameLaunchRequest.BeginLoad(0);
            Assert.AreEqual(GameLaunchMode.LoadGame, GameLaunchRequest.Mode);
            Assert.AreEqual(1, GameLaunchRequest.ActiveSlotIndex);
            Assert.IsTrue(GameLaunchRequest.TryConsume(out GameLaunchMode mode, out int slot));
            Assert.AreEqual(GameLaunchMode.LoadGame, mode);
            Assert.AreEqual(1, slot);
        }

        [Test]
        public void Reset_LeavesNoRequestForADirectSceneLoad()
        {
            GameLaunchRequest.BeginNewGame(2);
            GameLaunchRequest.Reset();
            Assert.AreEqual(GameLaunchMode.None, GameLaunchRequest.Mode);
            Assert.AreEqual(1, GameLaunchRequest.ActiveSlotIndex);
            Assert.IsFalse(GameLaunchRequest.TryConsume(out _, out _));
        }
    }
}
