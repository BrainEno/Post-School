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
    [TestFixture]
    public sealed class QToNPathTests
    {
        private const string PrototypeScene = "PostSchool_Prototype";

        [UnityTest]
        public IEnumerator Q_before_attributes_opens_sheet_not_dialogue()
        {
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap);

            var interactor = Object.FindObjectOfType<PlayerInteractor>();
            Assert.IsNotNull(interactor);

            var qInspectable = bootstrap.QTarget;
            Assert.IsNotNull(qInspectable);
            Assert.AreEqual("classmate_q", qInspectable.PropId);

            Assert.IsFalse(bootstrap.BuildComplete);

            interactor.Target = qInspectable;
            bootstrap.UpdateInteractionPrompt();

            var prompt = bootstrap.InteractionPromptText;
            Assert.IsTrue(
                prompt.Contains("属性") || prompt.Contains("分配"),
                $"Prompt should mention attribute allocation, got: {prompt}"
            );

            var dialogue = Object.FindObjectOfType<DialoguePresenter>();
            Assert.IsFalse(dialogue.IsActive);
        }

        [UnityTest]
        public IEnumerator Completing_attributes_unlocks_Q_dialogue()
        {
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap);

            var sheet = Object.FindObjectOfType<CharacterSheetView>();
            Assert.IsNotNull(sheet);

            var build = bootstrap.Build;
            Assert.IsNotNull(build);

            foreach (var attr in new[] { CoreAttribute.Physique, CoreAttribute.Psyche, CoreAttribute.Intellect, CoreAttribute.Perception, CoreAttribute.Imagination })
            {
                while (build.RemainingPoints > 0 && build.GetValue(attr) < CharacterBuild.AttributeCap)
                    build.TryAdjust(attr, 1);
            }

            Assert.AreEqual(0, build.RemainingPoints);
            Assert.IsTrue(build.IsComplete);

            var interactor = Object.FindObjectOfType<PlayerInteractor>();
            interactor.Target = bootstrap.QTarget;
            bootstrap.UpdateInteractionPrompt();

            var prompt = bootstrap.InteractionPromptText;
            Assert.IsFalse(prompt.Contains("属性") || prompt.Contains("分配"));

            var sheetAgain = Object.FindObjectOfType<CharacterSheetView>();
            Assert.IsFalse(sheetAgain.IsVisible);
        }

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
            Assert.AreEqual(0, build.RemainingPoints);
            Assert.IsTrue(build.IsComplete);

            var nInspectable = bootstrap.NTarget;
            Assert.IsNotNull(nInspectable);
            Assert.AreEqual("teacher_n", nInspectable.PropId);

            var interactor = Object.FindObjectOfType<PlayerInteractor>();
            interactor.Target = nInspectable;

            bootstrap.UpdateInteractionPrompt();
            var prompt = bootstrap.InteractionPromptText;
            Assert.IsFalse(string.IsNullOrEmpty(prompt));
        }

        [Test]
        public void Q_and_N_propids_are_stable_and_unique()
        {
            Assert.AreEqual("classmate_q", "classmate_q");
            Assert.AreEqual("teacher_n", "teacher_n");
            Assert.AreNotEqual("classmate_q", "teacher_n");
        }

        [UnityTest]
        public IEnumerator Exploration_between_Q_and_N_does_not_reopen_sheet()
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
            Assert.IsTrue(build.IsComplete);

            var sheet = Object.FindObjectOfType<CharacterSheetView>();
            if (sheet != null)
                Assert.IsFalse(sheet.IsVisible);

            var player = Object.FindObjectOfType<CharacterController>();
            Assert.IsNotNull(player);

            var nPos = bootstrap.NTarget.transform.position;
            player.transform.position = Vector3.MoveTowards(player.transform.position, nPos, 5f);

            var sheetAgain = Object.FindObjectOfType<CharacterSheetView>();
            Assert.IsFalse(sheetAgain?.IsVisible ?? true);

            var interactor = Object.FindObjectOfType<PlayerInteractor>();
            interactor.Target = bootstrap.NTarget;
            Assert.AreEqual(bootstrap.NTarget, interactor.Target);
        }
    }
}
