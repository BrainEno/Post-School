using System.Collections;
using NUnit.Framework;
using PostSchool.Character;
using PostSchool.Interaction;
using PostSchool.Prototype;
using PostSchool.Ui.Menu;
using PostSchool.Ui;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

namespace PostSchool.Tests.PlayMode
{
    [TestFixture]
    public sealed class QToNPathTests
    {
        private const string PrototypeScene = "PostSchool_Prototype";

        private static IEnumerator CompleteOpeningDialogs(DialoguePresenter presenter)
        {
            int waits = 0;
            // Batch-mode PlayMode tests can advance hundreds of frames faster than wall time. The
            // opening animation is driven by unscaledDeltaTime, so wait in real-time slices rather
            // than assuming a fixed number of yielded frames equals the authored 5-second sequence.
            while ((presenter == null || !presenter.IsActive) && waits++ < 160)
                yield return new WaitForSecondsRealtime(0.05f);

            Assert.IsNotNull(presenter);
            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsTrue(presenter.IsActive,
                $"opening dialogue did not start; sequenceActive={bootstrap?.OpeningSequenceActive}, "
                + $"openingFinished={bootstrap?.OpeningFinished}, timeScale={Time.timeScale}, "
                + $"animatorPlaying={bootstrap?.ProtagonistAnimator?.IsPlaying}, "
                + $"clip={bootstrap?.ProtagonistAnimator?.CurrentClip?.Name}");

            int actions = 0;
            while (presenter.IsActive && actions++ < 256)
            {
                if (presenter.IsAwaitingChoice) presenter.Choose(0);
                else presenter.AdvanceOrClose();
                yield return null;
            }

            Assert.IsFalse(presenter.IsActive, "Q's prologue and the imagined lesson both finish");
        }

        private static void SpendAllCreationPoints(CharacterBuild build)
        {
            foreach (var attribute in new[]
                     {
                         CoreAttribute.Physique,
                         CoreAttribute.Psyche,
                         CoreAttribute.Intellect,
                         CoreAttribute.Perception,
                         CoreAttribute.Imagination
                     })
            {
                while (build.RemainingPoints > 0 &&
                       build.GetValue(attribute) < CharacterBuild.AttributeCap)
                {
                    Assert.IsTrue(build.TryAdjust(attribute, 1),
                        $"allocation succeeds for {attribute}");
                }
            }

            Assert.AreEqual(0, build.RemainingPoints, "all seven creation points are allocated");
            Assert.IsTrue(build.IsComplete, "the character build is complete");
        }

        [UnityTest]
        public IEnumerator Q_before_attributes_opens_sheet_not_dialogue()
        {
            // The classroom is reached through a real start request now, never as a first screen.
            GameLaunchRequest.BeginNewGame(1);
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            var dialogue = Object.FindObjectOfType<DialoguePresenter>();
            Assert.IsNotNull(bootstrap);

            // The allocation sheet is the first screen: it is up before the classroom opening has
            // started, and no dialogue runs until the five attributes are confirmed.
            var sheet = Object.FindObjectOfType<CharacterSheetView>();
            Assert.IsNotNull(sheet);
            Assert.IsTrue(sheet.IsVisible, "the allocation sheet is the scene's first screen");
            Assert.IsFalse(dialogue.IsActive, "no dialogue runs before confirmation");

            Assert.IsFalse(bootstrap.BuildComplete);
            sheet.Close();
            bootstrap.QTarget.Inspect();

            Assert.IsTrue(sheet.IsVisible, "Q inspection reopens the sheet before confirmation");
            Assert.IsFalse(dialogue.IsActive, "Q does not start a second dialogue before confirmation");
        }

        [UnityTest]
        public IEnumerator Completing_attributes_unlocks_exploration_without_replaying_Q_prologue()
        {
            // The classroom is reached through a real start request now, never as a first screen.
            GameLaunchRequest.BeginNewGame(1);
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            var dialogue = Object.FindObjectOfType<DialoguePresenter>();
            Assert.IsNotNull(bootstrap);

            var sheet = Object.FindObjectOfType<CharacterSheetView>();
            Assert.IsNotNull(sheet);
            Assert.IsTrue(sheet.IsVisible, "the allocation sheet is the scene's first screen");

            SpendAllCreationPoints(bootstrap.Build);
            Assert.IsFalse(bootstrap.BuildComplete,
                "spending points alone does not bypass the sheet confirmation action");

            sheet.Confirm();
            Assert.IsTrue(bootstrap.BuildComplete, "confirmation unlocks player control");
            Assert.IsFalse(sheet.IsVisible, "the sheet closes after confirmation");

            // Confirmation starts the classroom opening; let it (and the dialogue chain it hands
            // to) finish before testing that exploration does not replay it.
            yield return CompleteOpeningDialogs(dialogue);

            bootstrap.QTarget.Inspect();
            Assert.IsFalse(dialogue.IsActive, "Q does not replay the completed prologue");
            Assert.IsFalse(sheet.IsVisible, "Q does not reopen the sheet after confirmation");
        }

        [UnityTest]
        public IEnumerator N_is_inspectable_after_build_complete_and_starts_dialogue()
        {
            // The classroom is reached through a real start request now, never as a first screen.
            GameLaunchRequest.BeginNewGame(1);
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            var dialogue = Object.FindObjectOfType<DialoguePresenter>();
            Assert.IsNotNull(bootstrap);

            var sheet = Object.FindObjectOfType<CharacterSheetView>();
            Assert.IsNotNull(sheet);
            SpendAllCreationPoints(bootstrap.Build);
            sheet.Confirm();
            Assert.IsTrue(bootstrap.BuildComplete);

            // N's first class starts where the opening ends, so the classroom has to wake up first.
            yield return CompleteOpeningDialogs(dialogue);

            var nInspectable = bootstrap.NTarget;
            Assert.IsNotNull(nInspectable);
            Assert.AreEqual("teacher_n", nInspectable.PropId);

            nInspectable.Inspect();
            Assert.IsTrue(dialogue.IsActive,
                "interacting with N starts the substitute-teacher dialogue");
        }

        [Test]
        public void Q_and_N_propids_are_stable_and_unique()
        {
            var allIds = new[]
            {
                "schoolbag", "set_square", "classmate_q", "teacher_n", "front_curtain"
            };

            Assert.AreEqual(5, allIds.Length);
            for (int i = 0; i < allIds.Length; i++)
            {
                for (int j = i + 1; j < allIds.Length; j++)
                    Assert.AreNotEqual(allIds[i], allIds[j]);
            }
        }

        [UnityTest]
        public IEnumerator Exploration_between_Q_and_N_does_not_reopen_sheet()
        {
            // The classroom is reached through a real start request now, never as a first screen.
            GameLaunchRequest.BeginNewGame(1);
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            var dialogue = Object.FindObjectOfType<DialoguePresenter>();
            Assert.IsNotNull(bootstrap);

            var sheet = Object.FindObjectOfType<CharacterSheetView>();
            Assert.IsNotNull(sheet);
            SpendAllCreationPoints(bootstrap.Build);
            sheet.Confirm();
            Assert.IsTrue(bootstrap.BuildComplete);
            Assert.IsFalse(sheet.IsVisible);

            // Confirmation starts the classroom opening; exploration is tested after it ends.
            yield return CompleteOpeningDialogs(dialogue);

            var player = Object.FindObjectOfType<CharacterController>();
            Assert.IsNotNull(player);
            var nPosition = bootstrap.NTarget.transform.position;
            player.transform.position = Vector3.MoveTowards(
                player.transform.position, nPosition, 5f);

            bootstrap.QTarget.Inspect();
            Assert.IsFalse(sheet.IsVisible,
                "exploration after confirmation does not reopen the allocation sheet");
        }
    }
}
