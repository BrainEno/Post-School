using System;
using System.IO;
using System.Text;
using PostSchool.Character;
using PostSchool.Narrative;
using PostSchool.Persistence;
using UnityEngine;

namespace PostSchool.Ui.Menu
{
    /// <summary>A read-only description of one slot, for the front-end record cards.</summary>
    public sealed class GameSaveSummary
    {
        public int SlotIndex;
        public string Path;
        public bool Exists;
        public bool Readable;
        public DateTime LastWriteUtc;
        public int SchemaVersion;
        public int Experience;
        public int ObjectiveFlagCount;
        public int RecollectionFlagCount;
        public bool BuildComplete;
        public string Error = string.Empty;

        public string TimeLabel => !Exists
            ? "空记录位"
            : LastWriteUtc.ToLocalTime().ToString("yyyy-MM-dd  HH:mm");

        public string DetailLabel
        {
            get
            {
                if (!Exists) return "尚无可读取的记录";
                if (!Readable) return "记录无法读取 · " + Error;
                return (BuildComplete ? "角色已完成" : "角色待分配")
                    + " · 经验 " + Experience
                    + " · 客观 " + ObjectiveFlagCount
                    + " / 回忆 " + RecollectionFlagCount;
            }
        }

        public string ChapterLabel
        {
            get
            {
                if (!Exists || !Readable) return "【界面占位 · 待作者审定】";
                if (!BuildComplete) return "第一页 · 五栏尚未填完";
                if (ObjectiveFlagCount == 0 && RecollectionFlagCount == 0) return "第一页 · 课桌与粉笔圈";
                return "第一页 · 已经记下的事";
            }
        }
    }

    /// <summary>
    /// Three named records over the existing atomic snapshot format. The catalog never parses a
    /// snapshot into live objects just to draw a menu: <see cref="PrototypeSaveStore"/> remains the
    /// only reader that can restore a character, and every load still goes through its validation.
    /// </summary>
    public static class GameSaveCatalog
    {
        public const int SlotCount = 3;
        public const string LegacyFileName = "prototype-save.json";

        private static string _saveDirectoryOverride;
        private static string _legacyPathOverride;

        public static string SaveDirectory => _saveDirectoryOverride ?? Path.Combine(Application.persistentDataPath, "Saves");

        public static string LegacyPath => _legacyPathOverride ?? Path.Combine(Application.persistentDataPath, LegacyFileName);

        /// <summary>
        /// Points the catalog at an isolated directory for EditMode/PlayMode tests. Production never
        /// calls this; without it a test would have to delete the player's real three record slots.
        /// </summary>
        public static void UseTestPaths(string saveDirectory, string legacyPath)
        {
            _saveDirectoryOverride = string.IsNullOrWhiteSpace(saveDirectory) ? null : Path.GetFullPath(saveDirectory);
            _legacyPathOverride = string.IsNullOrWhiteSpace(legacyPath) ? null : Path.GetFullPath(legacyPath);
        }

        public static void ClearTestPaths()
        {
            _saveDirectoryOverride = null;
            _legacyPathOverride = null;
        }

        public static int ClampSlot(int slot)
        {
            return Mathf.Clamp(slot, 1, SlotCount);
        }

        public static string PathForSlot(int slot)
        {
            return Path.Combine(SaveDirectory, "slot-" + ClampSlot(slot).ToString("00") + ".json");
        }

        public static bool TrySave(int slot, CharacterBuild build, StoryState storyState,
            CharacterProgression progression, InsightLedger insight, out string error)
        {
            string path = PathForSlot(slot);
            if (!PrototypeSaveStore.TrySave(path, build, storyState, progression, insight, out error)) return false;
            GameLaunchRequest.SetActiveSlot(slot);
            return true;
        }

        public static bool TryLoad(int slot, CharacterBuild build, StoryState storyState,
            CharacterProgression progression, InsightLedger insight, out string error)
        {
            string path = PathForSlot(slot);
            if (!PrototypeSaveStore.TryLoad(path, build, storyState, progression, insight, out error)) return false;
            GameLaunchRequest.SetActiveSlot(slot);
            return true;
        }

        public static GameSaveSummary[] DescribeAll()
        {
            GameSaveSummary[] summaries = new GameSaveSummary[SlotCount];
            for (int i = 0; i < SlotCount; i++) summaries[i] = Describe(i + 1);
            return summaries;
        }

        public static GameSaveSummary Describe(int slot)
        {
            int index = ClampSlot(slot);
            string path = PathForSlot(index);
            GameSaveSummary summary = new GameSaveSummary
            {
                SlotIndex = index,
                Path = path,
                Exists = File.Exists(path),
            };

            if (!summary.Exists) return summary;

            try
            {
                summary.LastWriteUtc = File.GetLastWriteTimeUtc(path);
                PrototypeSaveData data = JsonUtility.FromJson<PrototypeSaveData>(File.ReadAllText(path, Encoding.UTF8));
                if (data == null || data.schemaVersion < PrototypeSaveStore.OldestReadableSchemaVersion
                    || data.schemaVersion > PrototypeSaveStore.CurrentSchemaVersion)
                {
                    summary.Error = "存档版本不受支持";
                    return summary;
                }

                summary.SchemaVersion = data.schemaVersion;
                summary.Experience = Mathf.Max(0, data.experience);
                summary.ObjectiveFlagCount = data.objectiveFlags == null ? 0 : data.objectiveFlags.Length;
                summary.RecollectionFlagCount = data.recollectionFlags == null ? 0 : data.recollectionFlags.Length;

                CharacterBuild build = new CharacterBuild();
                if (build.TryRestoreValues(data.attributeValues, data.earnedPoints, out string buildError))
                {
                    summary.BuildComplete = build.IsComplete;
                }
                else
                {
                    summary.Error = buildError;
                    return summary;
                }

                summary.Readable = true;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is ArgumentException)
            {
                summary.Error = exception.Message;
            }

            return summary;
        }

        /// <summary>
        /// The prototype shipped with one F5/F9 file. The first time the new front end runs it offers
        /// that file as slot 1 instead of silently making the player's old record disappear. The
        /// original file is kept: migration is a copy, never a destructive move.
        /// </summary>
        public static bool TryMigrateLegacySave(out string error)
        {
            error = string.Empty;
            try
            {
                if (!File.Exists(LegacyPath) || File.Exists(PathForSlot(1))) return true;
                PrototypeSaveData data = JsonUtility.FromJson<PrototypeSaveData>(File.ReadAllText(LegacyPath, Encoding.UTF8));
                if (data == null || data.schemaVersion < PrototypeSaveStore.OldestReadableSchemaVersion
                    || data.schemaVersion > PrototypeSaveStore.CurrentSchemaVersion)
                {
                    error = "旧存档的版本不受支持，已保留原文件。";
                    return false;
                }

                Directory.CreateDirectory(SaveDirectory);
                File.Copy(LegacyPath, PathForSlot(1), overwrite: false);
                return true;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is ArgumentException)
            {
                error = exception.Message;
                return false;
            }
        }
    }
}
