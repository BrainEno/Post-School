using System;
using System.IO;
using NUnit.Framework;
using PostSchool.Ui.Menu;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    [TestFixture]
    public sealed class GamePreferencesTests
    {
        private string _directory;
        private string _path;
        private GamePreferencesData _original;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "PostSchoolPreferencesTests", Guid.NewGuid().ToString("N"));
            _path = Path.Combine(_directory, "front-end-settings.json");
            _original = GamePreferences.Current.Clone();
        }

        [TearDown]
        public void TearDown()
        {
            GamePreferences.SaveTo(_path, _original);
            GamePreferences.LoadFrom(_path);
            if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
        }

        [Test]
        public void Normalize_ClampsFontSizeVolumeQualityAndResolution()
        {
            GamePreferencesData data = new GamePreferencesData
            {
                dialogueFontSize = 900,
                masterVolume = -3f,
                qualityLevel = 9999,
                resolutionIndex = 9999,
            };

            GamePreferencesData normalized = GamePreferences.Normalize(data);
            Assert.AreEqual(GamePreferences.MaximumDialogueFontSize, normalized.dialogueFontSize);
            Assert.AreEqual(0f, normalized.masterVolume);
            Assert.GreaterOrEqual(normalized.qualityLevel, 0);
            Assert.Less(normalized.qualityLevel, Mathf.Max(1, QualitySettings.names.Length));
            Assert.AreEqual(-1, normalized.resolutionIndex);
            Assert.AreEqual(GamePreferences.CurrentSchemaVersion, normalized.schemaVersion);
        }

        [Test]
        public void SaveAndRead_RoundTripsEveryConsumedSetting()
        {
            GamePreferencesData data = new GamePreferencesData
            {
                dialogueFontSize = 30,
                masterVolume = 0.4f,
                fullScreen = false,
                qualityLevel = 0,
                resolutionIndex = -1,
                enableCameraCuts = false,
                showLoadingHints = false,
            };

            GamePreferences.SaveTo(_path, data);
            StringAssert.Contains("\"dialogueFontSize\": 30", File.ReadAllText(_path));
            GamePreferencesData loaded = GamePreferences.ReadOrDefault(_path);
            Assert.AreEqual(30, loaded.dialogueFontSize);
            Assert.AreEqual(0.4f, loaded.masterVolume, 0.0001f);
            Assert.IsFalse(loaded.fullScreen);
            Assert.AreEqual(0, loaded.qualityLevel);
            Assert.AreEqual(-1, loaded.resolutionIndex);
            Assert.IsFalse(loaded.enableCameraCuts);
            Assert.IsFalse(loaded.showLoadingHints);
        }

        [Test]
        public void ReadOrDefault_UnreadableFileDoesNotThrowAndUsesDefaults()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(_path, "{ this is not preferences json");
            GamePreferencesData loaded = GamePreferences.ReadOrDefault(_path);
            Assert.AreEqual(GamePreferences.CurrentSchemaVersion, loaded.schemaVersion);
            Assert.AreEqual(25, loaded.dialogueFontSize);
        }

        [Test]
        public void Set_RaisesChangedAndKeepsTheClampedValue()
        {
            int events = 0;
            Action handler = () => events++;
            GamePreferences.Changed += handler;
            try
            {
                GamePreferences.SetDialogueFontSize(999);
                Assert.AreEqual(GamePreferences.MaximumDialogueFontSize, GamePreferences.Current.dialogueFontSize);
                Assert.AreEqual(1, events);
            }
            finally
            {
                GamePreferences.Changed -= handler;
            }
        }
    }
}
