using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using PostSchool.Character;
using PostSchool.Dialogue;
using PostSchool.Prototype;
using PostSchool.Ui;
using PostSchool.Ui.Menu;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PostSchool.Tests.PlayMode
{
    /// <summary>
    /// The classroom status rail in the real prototype scene: it stays down while any scene-owned
    /// screen holds the view, rises when the classroom itself owns the view again, reads its numbers
    /// from the live build/progression/insight, and its rows open the dossier on that attribute.
    /// Driven through real buttons and the real DialoguePresenter — the authored opening and its
    /// imagination hand-off are played to their genuine end, never skipped.
    /// </summary>
    [TestFixture]
    public sealed class ClassroomHudTests
    {
        private const string PrototypeScene = "PostSchool_Prototype";

        [UnityTest]
        public IEnumerator Status_rail_takes_the_classroom_and_opens_the_dossier_on_a_row()
        {
            // The classroom is reached through a real start request, never as a first screen.
            GameLaunchRequest.BeginNewGame(1);
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            PrototypeSceneBootstrap bootstrap = UnityEngine.Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap, "the classroom builds exactly once");
            CharacterSheetView sheet = UnityEngine.Object.FindObjectOfType<CharacterSheetView>();
            Assert.IsNotNull(sheet, "the creation sheet is the first screen");
            ClassroomHudView hud = UnityEngine.Object.FindObjectOfType<ClassroomHudView>();
            Assert.IsNotNull(hud, "the status rail is built with the classroom");

            Assert.IsTrue(sheet.IsVisible, "the sheet is visible while the build is incomplete");
            Assert.IsFalse(hud.IsVisible, "the rail stays down while the creation sheet owns the screen");

            // Spend all seven points through the sheet's own named buttons.
            for (int i = 0; i < 4; i++)
            {
                Button("Allocate Physique").onClick.Invoke();
                yield return null;
            }
            for (int i = 0; i < 3; i++)
            {
                Button("Allocate Psyche").onClick.Invoke();
                yield return null;
            }

            Button("Confirm Sheet").onClick.Invoke();
            yield return WaitFor(() => bootstrap.BuildComplete && bootstrap.OpeningSequenceActive,
                5f, "opening sequence after sheet confirmation");
            Assert.IsFalse(hud.IsVisible, "the opening sequence owns the screen");

            DialoguePresenter presenter = UnityEngine.Object.FindObjectOfType<DialoguePresenter>();
            Assert.IsNotNull(presenter, "the authored opening starts the real presenter");
            yield return WaitFor(() => presenter.IsActive, 45f, "Q's prologue after the opening animation");
            Assert.IsFalse(hud.IsVisible, "the dialogue column owns the screen");

            // Play the authored prologue AND its imagination hand-off to the genuine end. The rail
            // may only appear once the world itself owns the view again.
            int guard = 0;
            while (presenter.IsActive && guard++ < 400)
            {
                if (presenter.IsAwaitingChoice) presenter.Choose(0);
                else presenter.AdvanceOrClose();
                yield return null;
            }

            Assert.Less(guard, 400, "both authored scenes played to their real end");
            Assert.IsFalse(presenter.IsActive, "no dialogue owns the screen");

            yield return WaitFor(() => hud.IsVisible, 5f, "the rail after the world resumes");
            Assert.IsTrue(hud.IsVisible, "the rail rises for the classroom itself");

            // Real data binding: every readout on the rail is the live model's value, not a cached
            // copy. The exact numbers depend on what the authored scenes awarded, so the rail is
            // compared against the build itself.
            foreach (CoreAttribute attribute in (CoreAttribute[])Enum.GetValues(typeof(CoreAttribute)))
            {
                Assert.AreEqual(bootstrap.Build.GetValue(attribute).ToString(), hud.Readout(attribute),
                    $"{attribute} on the rail matches the live build");
            }

            // The scene-end award prints on the scene ticket in the lower-left corner.
            StringAssert.Contains("经验", bootstrap.InteractionPromptText,
                "the scene-end experience award is on the ticket");

            // A row is a table-of-contents entry: it opens the dossier on THAT attribute, not on
            // the dossier's default.
            Button("Open Dossier Perception").onClick.Invoke();
            yield return null;

            CharacterDossierView dossier = UnityEngine.Object.FindObjectOfType<CharacterDossierView>();
            Assert.IsNotNull(dossier, "the dossier exists in the classroom");
            Assert.IsTrue(dossier.IsVisible, "the rail row opens the dossier");
            Assert.IsFalse(hud.IsVisible, "the dossier owns the screen now");
            Assert.AreEqual((int)CoreAttribute.Perception, SelectedIndex(dossier),
                "the dossier opened on 感知, the attribute the row named");

            Button("Dossier Close").onClick.Invoke();
            yield return null;
            yield return WaitFor(() => hud.IsVisible, 5f, "the rail returns when the dossier closes");
        }

        private static int SelectedIndex(CharacterDossierView dossier)
        {
            FieldInfo field = typeof(CharacterDossierView).GetField("_attributeIndex",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, "the dossier keeps its selected attribute index");
            return (int)field.GetValue(dossier);
        }

        private static Button Button(string path)
        {
            GameObject gameObject = GameObject.Find(path);
            Assert.IsNotNull(gameObject, "active UI button '" + path + "' must exist");
            Button button = gameObject.GetComponent<Button>();
            Assert.IsNotNull(button, "'" + path + "' is a Button");
            return button;
        }

        private static IEnumerator WaitFor(Func<bool> condition, float seconds, string what)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition(), "timed out waiting for " + what);
        }
    }
}
