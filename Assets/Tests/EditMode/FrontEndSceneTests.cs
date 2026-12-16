using System.IO;
using NUnit.Framework;
using PostSchool.Ui.Menu;
using UnityEditor;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    [TestFixture]
    public sealed class FrontEndSceneTests
    {
        private const string BootScenePath = "Assets/Scenes/PostSchool_Boot.unity";
        private const string PrototypeScenePath = "Assets/Scenes/PostSchool_Prototype.unity";
        private const string ShellScriptPath = "Assets/Scripts/UI/Menu/FrontEndShell.cs";

        [Test]
        public void BuildSettings_BootIsFirstAndPrototypeRemainsEnabledByName()
        {
            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            Assert.GreaterOrEqual(scenes.Length, 2, "the front end and the classroom must both be in the build");
            Assert.IsTrue(scenes[0].enabled, "the boot scene is the Player's first scene");
            Assert.AreEqual(BootScenePath, scenes[0].path);
            Assert.IsTrue(scenes[1].enabled, "PlayMode tests load the prototype by name");
            Assert.AreEqual(PrototypeScenePath, scenes[1].path);
            Assert.AreEqual(FrontEndShell.BootSceneName, Path.GetFileNameWithoutExtension(scenes[0].path));
            Assert.AreEqual(FrontEndShell.GameSceneName, Path.GetFileNameWithoutExtension(scenes[1].path));
        }

        [Test]
        public void BootScene_ReferencesThePersistentShellByItsScriptGuid()
        {
            string guid = AssetDatabase.AssetPathToGUID(ShellScriptPath);
            Assert.IsFalse(string.IsNullOrEmpty(guid), ShellScriptPath + " needs a stable .meta GUID");
            string scene = File.ReadAllText(BootScenePath);
            StringAssert.Contains("guid: " + guid, scene);
            StringAssert.Contains("m_Name: Front End Shell", scene);
        }

        [Test]
        public void SceneMetaGuids_MatchTheBuildSettingsAndDoNotChurn()
        {
            string bootGuid = AssetDatabase.AssetPathToGUID(BootScenePath);
            string prototypeGuid = AssetDatabase.AssetPathToGUID(PrototypeScenePath);
            Assert.IsFalse(string.IsNullOrEmpty(bootGuid));
            Assert.IsFalse(string.IsNullOrEmpty(prototypeGuid));
            Assert.AreEqual(bootGuid, EditorBuildSettings.scenes[0].guid.ToString().ToLowerInvariant());
            Assert.AreEqual(prototypeGuid, EditorBuildSettings.scenes[1].guid.ToString().ToLowerInvariant());
            Assert.AreNotEqual(bootGuid, prototypeGuid);
        }

        [Test]
        public void MenuBackdrop_IsLoadableFromResourcesAndHasAMeta()
        {
            string path = "Assets/Resources/Art/main_menu_backdrop.png";
            Assert.IsTrue(File.Exists(path));
            Assert.IsTrue(File.Exists(path + ".meta"));
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Assert.IsNotNull(texture, "the painted ground must import as a Texture2D");
            Assert.GreaterOrEqual(texture.width, 1280);
            Assert.GreaterOrEqual(texture.height, 720);
        }

        [Test]
        public void EveryFrontEndScript_HasAMetaAndAnEditorGuid()
        {
            string directory = "Assets/Scripts/UI/Menu";
            string[] files = Directory.GetFiles(directory, "*.cs");
            Assert.GreaterOrEqual(files.Length, 10, "the front end is split into real components, not one giant panel");
            foreach (string file in files)
            {
                Assert.IsTrue(File.Exists(file + ".meta"), file + " has no .meta");
                string guid = AssetDatabase.AssetPathToGUID(file.Replace('\\', '/'));
                Assert.IsFalse(string.IsNullOrEmpty(guid), file + " has no GUID");
            }
        }
    }
}
