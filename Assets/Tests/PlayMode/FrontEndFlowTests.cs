using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using PostSchool.Prototype;
using PostSchool.Ui.Menu;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PostSchool.Tests.PlayMode
{
    [TestFixture]
    public sealed class FrontEndFlowTests
    {
        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "PostSchoolFrontEndFlowTests", Guid.NewGuid().ToString("N"));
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
        public IEnumerator BootScene_ShowsLoadingPageBeforeMainMenu()
        {
            yield return SceneManager.LoadSceneAsync(FrontEndShell.BootSceneName);
            yield return null;

            FrontEndShell shell = FrontEndShell.Instance;
            Assert.IsNotNull(shell, "the boot scene owns one persistent front-end shell");
            Assert.IsTrue(shell.IsLoadingVisible, "the first screen is a real loading page");
            Assert.IsFalse(shell.IsMainMenuVisible);

            yield return WaitForBoot(shell);
            Assert.IsTrue(shell.IsBootComplete);
            Assert.IsFalse(shell.IsLoadingVisible);
            Assert.IsTrue(shell.IsMainMenuVisible);
            Assert.IsNotNull(GameObject.Find("Main Menu"));
        }

        [UnityTest]
        public IEnumerator Settings_OpensFromTheMainMenuAndPersistsDialogueSize()
        {
            yield return SceneManager.LoadSceneAsync(FrontEndShell.BootSceneName);
            FrontEndShell shell = FrontEndShell.Instance;
            yield return WaitForBoot(shell);

            Button settingsButton = MainMenuButton("Settings");
            settingsButton.onClick.Invoke();
            Assert.IsTrue(shell.IsSettingsVisible);

            int before = GamePreferences.Current.dialogueFontSize;
            GameObject.Find("对白字号 Increase").GetComponent<Button>().onClick.Invoke();
            Assert.AreEqual(Mathf.Min(GamePreferences.MaximumDialogueFontSize, before + 2),
                GamePreferences.Current.dialogueFontSize);

            GameObject.Find("Back").GetComponent<Button>().onClick.Invoke();
            Assert.IsFalse(shell.IsSettingsVisible);
            Assert.IsTrue(shell.IsMainMenuVisible, "closing settings returns to the menu that opened it");
        }

        [UnityTest]
        public IEnumerator NewGameSlot_StartsThePrototypeSceneWithTheOldSceneName()
        {
            yield return SceneManager.LoadSceneAsync(FrontEndShell.BootSceneName);
            FrontEndShell shell = FrontEndShell.Instance;
            yield return WaitForBoot(shell);

            MainMenuButton("New Game").onClick.Invoke();
            Assert.IsTrue(shell.IsSlotViewVisible, "start game chooses a record slot first");
            GameObject.Find("Slot 01").GetComponent<Button>().onClick.Invoke();

            float deadline = Time.realtimeSinceStartup + 12f;
            while (!shell.IsInGame && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(shell.IsInGame, "the loading page hands over to the classroom");
            Assert.AreEqual(FrontEndShell.GameSceneName, SceneManager.GetActiveScene().name);
            Assert.IsFalse(shell.IsLoadingVisible);
            yield return null;
            Assert.AreEqual(GameLaunchMode.None, GameLaunchRequest.Mode, "the bootstrap consumes the launch message");
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsOfType<PrototypeSceneBootstrap>().Length,
                "the classroom still builds exactly once");
        }

        private static Button MainMenuButton(string name)
        {
            GameObject menu = GameObject.Find("Main Menu");
            Assert.IsNotNull(menu, "the main menu root must be active");
            Transform button = menu.transform.Find("Menu Column/" + name);
            Assert.IsNotNull(button, "main menu button '" + name + "' must exist under Menu Column");
            Button result = button.GetComponent<Button>();
            Assert.IsNotNull(result);
            return result;
        }

        private static IEnumerator WaitForBoot(FrontEndShell shell)
        {
            Assert.IsNotNull(shell);
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!shell.IsBootComplete && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(shell.IsBootComplete, "the boot sequence did not finish within ten real seconds");
        }
    }
}
