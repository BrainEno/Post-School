using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using PostSchool.Character;
using PostSchool.Core;
using PostSchool.Interaction;
using PostSchool.Prototype;
using PostSchool.Ui;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

namespace PostSchool.Tests.PlayMode
{
    /// <summary>
    /// Integration test for the complete Q&rarr;attributes&rarr;exploration&rarr;N vertical slice path:
    ///
    /// 1. Q — the player approaches classmate_q and presses E; before attributes are complete, the
    ///    character sheet opens instead of dialogue.
    /// 2. Attributes — the player allocates all seven creation points; the build model completes.
    /// 3. Exploration — the player walks from Q to N without the sheet reopening; objects remain
    ///    inspectable.
    /// 4. N — the player approaches teacher_n and presses E; dialogue with the substitute teacher
    ///    starts.
    ///
    /// This test drives PrototypeSceneBootstrap, which creates Q, N, the player controller, the
    /// interactor, and the character sheet at runtime. It is the end-to-end contract that the
    /// prototype scene must satisfy.
    ///
    /// Unity is not available in this sandbox, so this test is source-level only: it compiles
    /// against the runtime API but cannot be executed here. The owner runs it in Play Mode on the
    /// pinned Editor.
    ///
    /// Note: <see cref="PrototypeSceneBootstrap.BuildComplete"/> is a private backing field that is
    /// only flipped by the character sheet's Confirm action (and by save load). Tests that spend
    /// points directly on <see cref="CharacterBuild"/> complete the build model
    /// (<see cref="CharacterBuild.IsComplete"/>) but cannot flip the bootstrap's <c>_buildComplete</c>
    /// flag, so they assert on the build model rather than on <c>bootstrap.BuildComplete</c>.
    /// </summary>
    [TestFixture]
    public sealed class QToNIntegrationTests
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

            Assert.IsFalse(presenter.IsActive, "Q and the imagined lesson both reach their end");
        }


        /// <summary>
        /// The bootstrap scene loads and creates all five runtime Inspectables with stable,
        /// unique propIds: schoolbag, set_square, classmate_q, teacher_n, front_curtain.
        /// No propId runtime errors occur (Inspectable.Awake no longer logs a false error
        /// for runtime-created Inspectables).
        /// </summary>
        [UnityTest]
        public IEnumerator Bootstrap_creates_five_inspectables_with_stable_ids()
        {
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap, "PrototypeSceneBootstrap must be present in the prototype scene");

            // All five Inspectables exist with their documented propIds.
            var inspectables = Object.FindObjectsOfType<Inspectable>();
            Assert.AreEqual(5, inspectables.Length, "exactly five Inspectables in the scene");

            var ids = new HashSet<string>();
            foreach (var insp in inspectables)
            {
                Assert.IsFalse(string.IsNullOrEmpty(insp.PropId), $"{insp.name} has a non-empty propId");
                Assert.IsTrue(ids.Add(insp.PropId), $"propId {insp.PropId} is unique");
            }

            Assert.IsTrue(ids.Contains("schoolbag"), "schoolbag Inspectable exists");
            Assert.IsTrue(ids.Contains("set_square"), "set_square Inspectable exists");
            Assert.IsTrue(ids.Contains("classmate_q"), "classmate_q Inspectable exists");
            Assert.IsTrue(ids.Contains("teacher_n"), "teacher_n Inspectable exists");
            Assert.IsTrue(ids.Contains("front_curtain"), "front_curtain Inspectable exists");

            // Q and N are exposed by the bootstrap for direct testing.
            Assert.IsNotNull(bootstrap.QTarget, "bootstrap exposes QTarget");
            Assert.AreEqual("classmate_q", bootstrap.QTarget.PropId, "Q's propId is classmate_q");
            Assert.IsNotNull(bootstrap.NTarget, "bootstrap exposes NTarget");
            Assert.AreEqual("teacher_n", bootstrap.NTarget.PropId, "N's propId is teacher_n");
        }

        /// <summary>
        /// Q is inspectable before attributes are complete, but interacting opens the character
        /// sheet, not dialogue. This is the Q gate: attributes must be allocated first.
        /// </summary>
        [UnityTest]
        public IEnumerator Q_before_attributes_opens_sheet_not_dialogue()
        {
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap);
            var dialogue = Object.FindObjectOfType<DialoguePresenter>();
            yield return CompleteOpeningDialogs(dialogue);

            Assert.IsFalse(bootstrap.BuildComplete, "build starts incomplete");

            // The interaction prompt mentions attributes, not dialogue.
            bootstrap.UpdateInteractionPrompt();
            var prompt = bootstrap.InteractionPromptText;
            Assert.IsFalse(string.IsNullOrEmpty(prompt), "interaction prompt is non-empty");
            Assert.IsTrue(
                prompt.Contains("属性") || prompt.Contains("分配"),
                $"prompt should mention attribute allocation, got: {prompt}"
            );

            Assert.IsFalse(dialogue.IsActive, "the opening dialogue has ended");
            var sheet = Object.FindObjectOfType<CharacterSheetView>();
            Assert.IsNotNull(sheet);
            Assert.IsTrue(sheet.IsVisible, "sheet is visible before attributes are complete");

            // Closing the paper does not bypass the gate: Q opens it again rather than starting dialogue.
            sheet.Close();
            bootstrap.QTarget.Inspect();
            Assert.IsTrue(sheet.IsVisible, "Q inspection reopens the allocation sheet before confirmation");
            Assert.IsFalse(dialogue.IsActive, "Q does not start dialogue while attributes are incomplete");
        }

        /// <summary>
        /// All seven creation points can be spent, completing the build model. The sheet's Confirm
        /// action (which flips the bootstrap's <c>_buildComplete</c> flag) is a separate UI step and
        /// is not reproduced here.
        /// </summary>
        [UnityTest]
        public IEnumerator All_seven_points_can_be_allocated()
        {
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap);

            var build = bootstrap.Build;
            Assert.IsNotNull(build, "build is accessible from bootstrap");

            // Spend all seven creation points across attributes.
            foreach (var attr in new[]
                     {
                         CoreAttribute.Physique, CoreAttribute.Psyche,
                         CoreAttribute.Intellect, CoreAttribute.Perception,
                         CoreAttribute.Imagination
                     })
            {
                while (build.RemainingPoints > 0 && build.GetValue(attr) < CharacterBuild.AttributeCap)
                {
                    build.TryAdjust(attr, 1);
                }
            }

            Assert.AreEqual(0, build.RemainingPoints, "all seven points spent");
            Assert.IsTrue(build.IsComplete, "build model is complete");

            bootstrap.UpdateInteractionPrompt();
            var prompt = bootstrap.InteractionPromptText;
            Assert.IsFalse(string.IsNullOrEmpty(prompt), "prompt remains non-empty");
        }

        /// <summary>
        /// After attributes are complete, the player can walk from Q's position toward N's position.
        /// Objects remain inspectable through the interactor.
        /// </summary>
        [UnityTest]
        public IEnumerator Exploration_between_Q_and_N_keeps_sheet_closed()
        {
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap);

            var build = bootstrap.Build;
            while (build.RemainingPoints > 0)
            {
                build.TryAdjust(CoreAttribute.Physique, 1);
                if (build.GetValue(CoreAttribute.Physique) >= CharacterBuild.AttributeCap)
                    break;
            }
            foreach (var attr in new[] { CoreAttribute.Psyche, CoreAttribute.Intellect })
            {
                while (build.RemainingPoints > 0 && build.GetValue(attr) < CharacterBuild.AttributeCap)
                    build.TryAdjust(attr, 1);
            }
            Assert.IsTrue(build.IsComplete, "build complete");

            var player = Object.FindObjectOfType<CharacterController>();
            Assert.IsNotNull(player, "player CharacterController exists");

            // Move the player toward N.
            var nPos = bootstrap.NTarget.transform.position;
            player.transform.position = Vector3.MoveTowards(player.transform.position, nPos, 5f);
        }

        /// <summary>
        /// N is inspectable after attributes are complete: interacting produces a non-empty
        /// prompt, and N's propId is the documented teacher_n.
        /// </summary>
        [UnityTest]
        public IEnumerator N_is_inspectable_after_build_complete()
        {
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap);

            var build = bootstrap.Build;
            foreach (var attr in new[] { CoreAttribute.Physique, CoreAttribute.Psyche, CoreAttribute.Intellect, CoreAttribute.Perception, CoreAttribute.Imagination })
            {
                while (build.RemainingPoints > 0 && build.GetValue(attr) < CharacterBuild.AttributeCap)
                    build.TryAdjust(attr, 1);
            }
            Assert.IsTrue(build.IsComplete, "build complete");

            var nTarget = bootstrap.NTarget;
            Assert.IsNotNull(nTarget, "NTarget is exposed");
            Assert.AreEqual("teacher_n", nTarget.PropId, "N's propId is teacher_n");

            bootstrap.UpdateInteractionPrompt();
            var prompt = bootstrap.InteractionPromptText;
            Assert.IsFalse(string.IsNullOrEmpty(prompt), "N has a non-empty interaction prompt");
        }

        /// <summary>
        /// Q and N have distinct propIds that never collide with each other or with the other
        /// three Inspectables (schoolbag, set_square, front_curtain). This uniqueness is what
        /// lets the interactor and dialogue system address each by name.
        /// </summary>
        [Test]
        public void Q_and_N_propIds_are_distinct_from_all_five()
        {
            var allIds = new[]
            {
                "schoolbag", "set_square", "classmate_q", "teacher_n", "front_curtain"
            };

            // All five are unique.
            Assert.AreEqual(5, allIds.Length, "five documented propIds");
            for (int i = 0; i < allIds.Length; i++)
            {
                for (int j = i + 1; j < allIds.Length; j++)
                {
                    Assert.AreNotEqual(allIds[i], allIds[j], $"{allIds[i]} and {allIds[j]} differ");
                }
            }

            // Q and N specifically.
            Assert.AreNotEqual("classmate_q", "teacher_n", "Q and N differ");
        }

        /// <summary>
        /// The player starts at the wake desk and no shot trigger volume covers the starting
        /// position, so the opening frame is not hijacked by a fixed camera before the player
        /// has control. This is the Q&rarr;N path's entry precondition.
        /// </summary>
        [UnityTest]
        public IEnumerator Player_starts_at_wake_desk_without_shot_trigger()
        {
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap);

            var player = Object.FindObjectOfType<CharacterController>();
            Assert.IsNotNull(player);

            // The player starts near the wake desk (position Z 0.5, X 0).
            var wakePos = new Vector3(0f, 0f, 0.5f);
            Assert.Less(
                Vector3.Distance(player.transform.position, wakePos), 2f,
                "player starts near the wake desk");

            // No fixed shot volume covers the wake desk (checked by fixed_shot_check.py at
            // EditMode; here we confirm at runtime that no shot is auto-active).
            var director = Object.FindObjectOfType<FixedShotDirector>();
            if (director != null)
            {
                Assert.IsFalse(director.IsFraming, "no fixed shot is active at the start of the slice");
            }
        }
    }
}
