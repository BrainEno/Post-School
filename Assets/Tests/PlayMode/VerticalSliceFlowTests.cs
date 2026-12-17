using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using PostSchool.Character;
using PostSchool.Dialogue;
using PostSchool.Narrative;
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
    /// One real vertical-slice pass: Boot -> record slot -> paper sheet -> confirm -> Q prologue ->
    /// imagination hand-off -> save -> load, plus the same authored imagination check under two
    /// different attribute builds. The slice is driven through real buttons and the real
    /// DialoguePresenter; it never writes a fake story flag into the runner to make a branch pass.
    /// Dialogue position/history are deliberately not part of the save schema, so the test asserts
    /// restoration of character and story state only.
    /// </summary>
    [TestFixture]
    public sealed class VerticalSliceFlowTests
    {
        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "PostSchoolVerticalSliceTests", Guid.NewGuid().ToString("N"));
            GameSaveCatalog.UseTestPaths(_directory, Path.Combine(_directory, "legacy", "prototype-save.json"));
            GameLaunchRequest.Reset();
            GamePauseController.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            if (FrontEndShell.Instance != null)
            {
                UnityEngine.Object.DestroyImmediate(FrontEndShell.Instance.gameObject);
            }

            GameSaveCatalog.ClearTestPaths();
            GameLaunchRequest.Reset();
            GamePauseController.Reset();
            GamePreferences.SetDefaults();
            if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
        }

        [UnityTest]
        public IEnumerator BootToSaveRestore_DrivesTheRealVerticalSlice()
        {
            yield return SceneManager.LoadSceneAsync(FrontEndShell.BootSceneName);
            FrontEndShell shell = FrontEndShell.Instance;
            Assert.IsNotNull(shell, "the boot scene owns one persistent front-end shell");
            yield return WaitFor(() => shell.IsBootComplete && shell.IsMainMenuVisible, 12f, "boot to main menu");

            Button("Main Menu/Menu Column/New Game").onClick.Invoke();
            Assert.IsTrue(shell.IsSlotViewVisible, "new game first chooses a record slot");
            Button("Slot 01").onClick.Invoke();

            yield return WaitFor(() => shell.IsInGame
                && SceneManager.GetActiveScene().name == FrontEndShell.GameSceneName, 15f, "classroom scene load");
            yield return null;

            PrototypeSceneBootstrap bootstrap = UnityEngine.Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap, "the classroom builds exactly once");
            CharacterSheetView sheet = UnityEngine.Object.FindObjectOfType<CharacterSheetView>();
            Assert.IsNotNull(sheet, "the paper sheet is the first screen");
            yield return WaitFor(() => sheet.IsVisible, 5f, "character sheet visible");
            Assert.IsFalse(bootstrap.BuildComplete);

            // Spend all seven points through the sheet's own named buttons, not through the model.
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

            Assert.AreEqual(5, bootstrap.Build.GetValue(CoreAttribute.Physique));
            Assert.AreEqual(4, bootstrap.Build.GetValue(CoreAttribute.Psyche));
            Assert.AreEqual(0, bootstrap.Build.RemainingPoints);
            Button("Confirm Sheet").onClick.Invoke();
            yield return WaitFor(() => bootstrap.BuildComplete && bootstrap.OpeningSequenceActive,
                5f, "opening sequence after sheet confirmation");

            DialoguePresenter presenter = UnityEngine.Object.FindObjectOfType<DialoguePresenter>();
            Assert.IsNotNull(presenter);
            yield return WaitFor(() => presenter.IsActive, 45f, "Q prologue after the authored opening animation");
            Assert.IsTrue(presenter.IsActive, "the Q prologue is shown in the real dialogue panel");

            // Drive the authored Q graph to its hand-off. OpeningFinished flips when the prologue ends
            // and the imagination scene begins; do not fake the flag or skip the dialogue.
            int guard = 0;
            while (!bootstrap.OpeningFinished && guard++ < 100)
            {
                if (presenter.IsAwaitingChoice) presenter.Choose(0);
                else presenter.AdvanceOrClose();
                yield return null;
            }

            Assert.IsTrue(bootstrap.OpeningFinished, "Q's authored prologue reached its real hand-off");
            Assert.IsTrue(presenter.IsActive, "the imagination scene opens immediately after Q's prologue");

            int savedPhysique = bootstrap.Build.GetValue(CoreAttribute.Physique);
            int savedPsyche = bootstrap.Build.GetValue(CoreAttribute.Psyche);
            StoryState story = StoryStateOf(bootstrap);
            Assert.IsNotNull(story, "the bootstrap owns a live story state");
            Assert.IsTrue(story.IsSet(StoryNamespace.Objective, "opening_finished"),
                "the prologue's real story flag is present before saving");

            Assert.IsTrue(bootstrap.SaveGame(1, out string saveError), "save: " + saveError);
            Assert.IsTrue(GameSaveCatalog.Describe(1).Readable, "the front end can read slot 01");

            // Disturb the live models, then restore the same slot through the public load path.
            bootstrap.Build.Reset();
            story.Reset();
            Assert.AreEqual(CharacterBuild.BaseValue, bootstrap.Build.GetValue(CoreAttribute.Physique));
            Assert.IsFalse(story.IsSet(StoryNamespace.Objective, "opening_finished"));

            Assert.IsTrue(bootstrap.LoadGame(1, out string loadError), "load: " + loadError);
            Assert.AreEqual(savedPhysique, bootstrap.Build.GetValue(CoreAttribute.Physique),
                "Physique is restored from the record");
            Assert.AreEqual(savedPsyche, bootstrap.Build.GetValue(CoreAttribute.Psyche),
                "Psyche is restored from the record");
            Assert.IsTrue(story.IsSet(StoryNamespace.Objective, "opening_finished"),
                "the objective story flag is restored from the record");
            Assert.IsFalse(GameSaveCatalog.Describe(1).ChapterLabel.Contains("对白"),
                "the record summary does not pretend to restore a dialogue position");
        }

        [Test]
        public void TheSameImaginationCheck_DivergesWithDifferentAttributeBuilds()
        {
            TextAsset asset = Resources.Load<TextAsset>("Dialogue/imagination_biology_teacher");
            Assert.IsNotNull(asset, "the authored imagination script is a Resources asset");
            DialogueScript script = DialogueScript.FromJson(asset.text);

            CharacterBuild low = new CharacterBuild();
            CharacterBuild high = new CharacterBuild();
            Raise(low, CoreAttribute.Imagination, 1);
            Raise(high, CoreAttribute.Imagination, 5);

            string lowNode = ChooseFirstChecked(script, low);
            string highNode = ChooseFirstChecked(script, high);

            Assert.AreEqual("n_r1_c_lose", lowNode, "Imagination 1 fails the authored tier-one check");
            Assert.AreEqual("n_r1_c_win", highNode, "Imagination 5 passes the authored tier-one check");
            Assert.AreNotEqual(lowNode, highNode, "the same choice has a different outcome by build");
        }

        private static string ChooseFirstChecked(DialogueScript script, CharacterBuild build)
        {
            DialogueRunner runner = new DialogueRunner(script, new StoryState(), build,
                new InsightLedger(), null);
            runner.Begin();

            // The shipped first tier's third answer is the Imagination >= 2 check. Find it by rule,
            // not by a magic index, so an authored answer reorder cannot make this test lie.
            int guard = 0;
            while (runner.Current != null && guard++ < 20)
            {
                if (runner.Current.kind == DialogueKinds.Choice)
                {
                    DialogueChoice[] choices = runner.Current.choices;
                    int checkedIndex = Array.FindIndex(choices, c => !string.IsNullOrEmpty(c.checkAttribute));
                    Assert.GreaterOrEqual(checkedIndex, 0, "the imagination scene has a checked answer");
                    runner.Choose(checkedIndex);
                    return runner.Current.id;
                }

                runner.Advance();
            }

            Assert.Fail("the imagination script never reached a choice");
            return string.Empty;
        }

        private static void Raise(CharacterBuild build, CoreAttribute attribute, int target)
        {
            while (build.RemainingPoints > 0 && build.GetValue(attribute) < target)
            {
                build.TryAdjust(attribute, 1);
            }
        }

        private static StoryState StoryStateOf(PrototypeSceneBootstrap bootstrap)
        {
            FieldInfo field = typeof(PrototypeSceneBootstrap).GetField("_storyState",
                BindingFlags.Instance | BindingFlags.NonPublic);
            return field == null ? null : field.GetValue(bootstrap) as StoryState;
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
