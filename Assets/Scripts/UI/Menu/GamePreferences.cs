using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace PostSchool.Ui.Menu
{
    /// <summary>
    /// The serialisable settings file. It is deliberately small: everything here has a real consumer
    /// in this build (dialogue text, global volume, quality, fullscreen, resolution, camera cuts and
    /// loading hints). A setting with no consumer is a lie in a menu, so none is exposed.
    /// </summary>
    [Serializable]
    public sealed class GamePreferencesData
    {
        public int schemaVersion = 1;
        public int dialogueFontSize = 25;
        public float masterVolume = 0.85f;
        public bool fullScreen = true;
        public int qualityLevel = -1;
        public int resolutionIndex = -1;
        public bool enableCameraCuts = true;
        public bool showLoadingHints = true;

        public GamePreferencesData Clone()
        {
            return new GamePreferencesData
            {
                schemaVersion = schemaVersion,
                dialogueFontSize = dialogueFontSize,
                masterVolume = masterVolume,
                fullScreen = fullScreen,
                qualityLevel = qualityLevel,
                resolutionIndex = resolutionIndex,
                enableCameraCuts = enableCameraCuts,
                showLoadingHints = showLoadingHints,
            };
        }
    }

    /// <summary>
    /// Loads, validates, persists and applies front-end preferences. The file is outside the save
    /// slots because a settings change must never rewrite a character snapshot, and a save slot
    /// must never silently change the player's display or text size.
    /// </summary>
    public static class GamePreferences
    {
        public const int CurrentSchemaVersion = 1;
        public const int MinimumDialogueFontSize = 20;
        public const int MaximumDialogueFontSize = 34;
        public const float VolumeStep = 0.1f;

        private static GamePreferencesData _current = new GamePreferencesData();

        public static event Action Changed;

        public static GamePreferencesData Current => _current;

        public static string DefaultPath => Path.Combine(Application.persistentDataPath, "front-end-settings.json");

        public static void Load()
        {
            LoadFrom(DefaultPath);
        }

        public static void LoadFrom(string path)
        {
            _current = ReadOrDefault(path);
        }

        public static void Save()
        {
            SaveTo(DefaultPath, _current);
        }

        public static void SaveTo(string path, GamePreferencesData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            GamePreferencesData normalized = Normalize(data);
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            string temporaryPath = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temporaryPath, JsonUtility.ToJson(normalized, prettyPrint: true), Encoding.UTF8);
                if (File.Exists(fullPath)) File.Replace(temporaryPath, fullPath, null);
                else File.Move(temporaryPath, fullPath);
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
        }

        public static GamePreferencesData ReadOrDefault(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return Normalize(new GamePreferencesData());
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                GamePreferencesData data = JsonUtility.FromJson<GamePreferencesData>(json);
                return Normalize(data ?? new GamePreferencesData());
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is ArgumentException)
            {
                Debug.LogWarning("Front-end settings could not be read; using defaults: " + exception.Message);
                return Normalize(new GamePreferencesData());
            }
        }

        public static GamePreferencesData Normalize(GamePreferencesData source)
        {
            GamePreferencesData data = (source ?? new GamePreferencesData()).Clone();
            data.schemaVersion = CurrentSchemaVersion;
            data.dialogueFontSize = Mathf.Clamp(data.dialogueFontSize, MinimumDialogueFontSize, MaximumDialogueFontSize);
            data.masterVolume = Mathf.Clamp01(data.masterVolume);
            if (data.qualityLevel < 0 || data.qualityLevel >= QualitySettings.names.Length)
            {
                data.qualityLevel = Mathf.Clamp(QualitySettings.GetQualityLevel(), 0, Mathf.Max(0, QualitySettings.names.Length - 1));
            }

            Resolution[] resolutions = Screen.resolutions;
            if (data.resolutionIndex < -1 || data.resolutionIndex >= resolutions.Length)
            {
                data.resolutionIndex = -1;
            }

            return data;
        }

        public static void Set(GamePreferencesData data)
        {
            _current = Normalize(data);
            Save();
            Apply();
            Action changed = Changed;
            if (changed != null) changed.Invoke();
        }

        public static void SetDefaults()
        {
            Set(new GamePreferencesData());
        }

        public static void SetDialogueFontSize(int fontSize)
        {
            GamePreferencesData data = _current.Clone();
            data.dialogueFontSize = fontSize;
            Set(data);
        }

        public static void SetMasterVolume(float volume)
        {
            GamePreferencesData data = _current.Clone();
            data.masterVolume = volume;
            Set(data);
        }

        public static void SetFullScreen(bool fullScreen)
        {
            GamePreferencesData data = _current.Clone();
            data.fullScreen = fullScreen;
            Set(data);
        }

        public static void SetQualityLevel(int level)
        {
            GamePreferencesData data = _current.Clone();
            data.qualityLevel = level;
            Set(data);
        }

        public static void SetResolutionIndex(int index)
        {
            GamePreferencesData data = _current.Clone();
            data.resolutionIndex = index;
            Set(data);
        }

        public static void SetCameraCuts(bool enabled)
        {
            GamePreferencesData data = _current.Clone();
            data.enableCameraCuts = enabled;
            Set(data);
        }

        public static void SetLoadingHints(bool enabled)
        {
            GamePreferencesData data = _current.Clone();
            data.showLoadingHints = enabled;
            Set(data);
        }

        /// <summary>
        /// Applies everything that Unity can change at runtime. In the Editor, fullscreen and the
        /// display resolution are left alone: forcing them would resize the Game view during automated
        /// tests and would make a screenshot-based check non-reproducible.
        /// </summary>
        public static void Apply()
        {
            GamePreferencesData data = Normalize(_current);
            _current = data;
            AudioListener.volume = data.masterVolume;
            QualitySettings.SetQualityLevel(data.qualityLevel, applyExpensiveChanges: false);
            if (!Application.isEditor)
            {
                Screen.fullScreen = data.fullScreen;
                Resolution[] resolutions = Screen.resolutions;
                if (data.resolutionIndex >= 0 && data.resolutionIndex < resolutions.Length)
                {
                    Resolution resolution = resolutions[data.resolutionIndex];
                    Screen.SetResolution(resolution.width, resolution.height, data.fullScreen);
                }
            }
        }

        public static string ResolutionLabel(int index)
        {
            Resolution[] resolutions = Screen.resolutions;
            if (index < 0 || index >= resolutions.Length) return "跟随桌面";
            Resolution resolution = resolutions[index];
            return resolution.width + " × " + resolution.height;
        }

        public static string QualityLabel(int level)
        {
            string[] names = QualitySettings.names;
            if (names.Length == 0) return "默认";
            return names[Mathf.Clamp(level, 0, names.Length - 1)];
        }
    }
}
