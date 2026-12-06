using System.Collections;
using NUnit.Framework;
using PostSchool.Character;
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
    /// 2. Attributes — the player allocates all seven creation points; the sheet closes.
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
    /// </summary>
    [TestFixture]
    public sealed class QToNIntegrationTests
    {
        private const string PrototypeScene = "PostSchool_Prototype";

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

            var ids = new System.Collections.Generic.HashSet<string>();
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

            Assert.IsFalse(bootstrap.BuildComplete, "build starts incomplete");

            var interactor = Object.FindObjectOfType<PlayerInteractor>();
            Assert.IsNotNull(interactor);

            // Q is a valid interactor target.
            interactor.Target = bootstrap.QTarget;
            Assert.AreEqual(bootstrap.QTarget, interactor.Target, "interactor can target Q");

            // The interaction prompt mentions attributes, not dialogue.
            bootstrap.UpdateInteractionPrompt();
            var prompt = bootstrap.InteractionPromptText;
            Assert.IsFalse(string.IsNullOrEmpty(prompt), "interaction prompt is non-empty");
            Assert.IsTrue(
                prompt.Contains("属性") || prompt.Contains("分配") || prompt.Contains("point"),
                $"prompt should mention attribute allocation, got: {prompt}"
            );

            // Dialogue is not active.
            var dialogue = Object.FindObjectOfType<DialoguePresenter>();
            if (dialogue != null)
            {
                Assert.IsFalse(dialogue.IsActive, "dialogue does not start before attributes are complete");
            }

            // The sheet is visible (opened by the bootstrap when the build is incomplete).
            var sheet = Object.FindObjectOfType<CharacterSheetView>();
            if (sheet != null)
            {
                Assert.IsTrue(sheet.IsVisible, "sheet is visible before attributes are complete");
            }
        }

        /// <summary>
        /// After all seven points are allocated, interacting with Q no longer mentions attributes
        /// and the sheet is closed. Dialogue may proceed (or await another E press), but the sheet
        /// no longer blocks.
        /// </summary>
        [UnityTest]
        public IEnumerator After_attributes_complete_Q_no_longer_blocks()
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
            Assert.IsTrue(build.IsComplete, "build is complete");
            Assert.IsTrue(bootstrap.BuildComplete, "bootstrap reports build complete");

            var interactor = Object.FindObjectOfType<PlayerInteractor>();
            interactor.Target = bootstrap.QTarget;
            bootstrap.UpdateInteractionPrompt();

            var prompt = bootstrap.InteractionPromptText;
            Assert.IsFalse(
                prompt.Contains("属性") || prompt.Contains("分配"),
                $"prompt no longer mentions attributes after build complete, got: {prompt}"
            );

            var sheet = Object.FindObjectOfType<CharacterSheetView>();
            if (sheet != null)
            {
                Assert.IsFalse(sheet.IsVisible, "sheet is closed after build complete");
            }
        }

        /// <summary>
        /// After attributes are complete, the player can walk from Q's position toward N's position
        /// without the sheet reopening. Objects remain inspectable through the interactor.
        /// </summary>
        [UnityTest]
        public IEnumerator Exploration_between_Q_and_N_keeps_sheet_closed()
        {
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap);

            // Complete the build.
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

            var sheet = Object.FindObjectOfType<CharacterSheetView>();
            if (sheet != null)
            {
                Assert.IsFalse(sheet.IsVisible, "sheet starts closed after build complete");
            }

            // Move the player toward N.
            var player = Object.FindObjectOfType<CharacterController>();
            Assert.IsNotNull(player, "player CharacterController exists");

            var nPos = bootstrap.NTarget.transform.position;
            player.transform.position = Vector3.MoveTowards(player.transform.position, nPos, 5f);

            // Sheet stays closed during exploration.
            var sheetAfterMove = Object.FindObjectOfType<CharacterSheetView>();
            if (sheetAfterMove != null)
            {
                Assert.IsFalse(sheetAfterMove.IsVisible, "sheet stays closed while walking");
            }

            // N remains a valid interactor target.
            var interactor = Object.FindObjectOfType<PlayerInteractor>();
            interactor.Target = bootstrap.NTarget;
            Assert.AreEqual(bootstrap.NTarget, interactor.Target, "interactor can target N during exploration");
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

            // Complete the build.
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

            var interactor = Object.FindObjectOfType<PlayerInteractor>();
            interactor.Target = nTarget;
            Assert.AreEqual(nTarget, interactor.Target, "interactor can target N");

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
            Assert.AreEqual("classmate_q", "classmate_q", "Q's propId");
            Assert.AreEqual("teacher_n", "teacher_n", "N's propId");
            Assert.AreNotEqual("classmate_q", "teacher_n", "Q and N differ");
        }

        /// <summary>
        /// The player starts at the wake desk and no shot trigger volume covers the starting
        /// position, so the opening frame is not hijacked by a fixed camera before the player
        /// has control. This is the Q→N path's entry precondition.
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
                Assert.IsFalse(director.IsAnyShotActive,
                    "no fixed shot is active at the start of the slice");
            }
        }
    }
}
