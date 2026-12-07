using System;
using System.IO;
using System.Text;
using PostSchool.Character;
using PostSchool.Narrative;
using UnityEngine;

namespace PostSchool.Persistence
{
    [Serializable]
    public sealed class PrototypeSaveData
    {
        public int schemaVersion;
        public int[] attributeValues;

        /// <summary>
        /// Points gained after creation. Added after schema 1 shipped, so a schema-1 file has no such
        /// field and JsonUtility leaves it at zero --- which is the correct reading for those saves,
        /// since nothing could have earned anything when they were written.
        /// </summary>
        public int earnedPoints;
        public string[] objectiveFlags;
        public string[] recollectionFlags;

        // ---- Schema 2: the growing character. Absent in schema 1, which reads as a fresh progression. ----

        /// <summary>Cumulative experience. Level is derived from it on load.</summary>
        public int experience;

        /// <summary>Experience sources already paid out, so the same scene or check cannot pay twice.</summary>
        public string[] awardedExperienceSources;

        /// <summary>Skill ids with a non-zero level. Parallel to <see cref="skillLevels"/>.</summary>
        public string[] skillIds;

        public int[] skillLevels;

        /// <summary>Banked insight per attribute, in CoreAttribute order.</summary>
        public int[] insightValues;
    }

    /// <summary>
    /// Versioned local snapshot of the character (attributes, progression, banked insight) and the story flags.
    /// It intentionally does not claim to resume a dialogue node or scene position.
    ///
    /// Schema 2 is written. Schema 1 files are still read: they predate experience and skills, so they load
    /// as a character with zero experience and no skill levels. That is the true state of those saves; the
    /// starting skill allowance is granted by the rules, not by the file.
    /// </summary>
    public static class PrototypeSaveStore
    {
        public const int CurrentSchemaVersion = 2;

        /// <summary>The oldest schema this build can still read.</summary>
        public const int OldestReadableSchemaVersion = 1;

        public static bool TrySave(string path, CharacterBuild build, StoryState storyState,
            CharacterProgression progression, InsightLedger insight, out string error)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                error = "Save path is empty.";
                return false;
            }

            if (build == null || storyState == null || progression == null || insight == null)
            {
                error = "A character build, story state, progression and insight ledger are required to save.";
                return false;
            }

            if (!build.IsValid(out error)) return false;

            string temporaryPath = null;
            try
            {
                PrototypeSaveData data = new PrototypeSaveData
                {
                    schemaVersion = CurrentSchemaVersion,
                    attributeValues = build.CopyValues(),
                    earnedPoints = build.EarnedPoints,
                    objectiveFlags = storyState.CopyObjectiveFlags(),
                    recollectionFlags = storyState.CopyRecollectionFlags(),
                    experience = progression.Experience,
                    awardedExperienceSources = progression.CopyAwardedSources(),
                    skillIds = SkillIdsInRulesOrder(progression.Rules),
                    skillLevels = progression.CopySkillLevels(),
                    insightValues = insight.CopyValues(),
                };

                string fullPath = Path.GetFullPath(path);
                string directory = Path.GetDirectoryName(fullPath);
                if (string.IsNullOrEmpty(directory))
                {
                    error = "Save path has no parent directory.";
                    return false;
                }

                Directory.CreateDirectory(directory);
                temporaryPath = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
                byte[] contents = Encoding.UTF8.GetBytes(JsonUtility.ToJson(data, prettyPrint: true));
                using (FileStream stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    stream.Write(contents, 0, contents.Length);
                    stream.Flush(true);
                }

                if (File.Exists(fullPath))
                {
                    File.Replace(temporaryPath, fullPath, null);
                }
                else
                {
                    File.Move(temporaryPath, fullPath);
                }

                error = string.Empty;
                return true;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is ArgumentException ||
                exception is NotSupportedException)
            {
                error = "Could not write prototype save: " + exception.Message;
                return false;
            }
            finally
            {
                if (!string.IsNullOrEmpty(temporaryPath) && File.Exists(temporaryPath))
                {
                    try
                    {
                        File.Delete(temporaryPath);
                    }
                    catch (IOException)
                    {
                        // The reported save result remains authoritative; a leftover temp file is never loaded.
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // The reported save result remains authoritative; a leftover temp file is never loaded.
                    }
                }
            }
        }

        public static bool TryLoad(string path, CharacterBuild build, StoryState storyState,
            CharacterProgression progression, InsightLedger insight, out string error)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                error = "Save path is empty.";
                return false;
            }

            if (build == null || storyState == null || progression == null || insight == null)
            {
                error = "A character build, story state, progression and insight ledger are required to load.";
                return false;
            }

            try
            {
                string fullPath = Path.GetFullPath(path);
                if (!File.Exists(fullPath))
                {
                    error = "No prototype save exists at the configured path.";
                    return false;
                }

                string json = File.ReadAllText(fullPath, Encoding.UTF8);
                PrototypeSaveData data = JsonUtility.FromJson<PrototypeSaveData>(json);
                if (data == null)
                {
                    error = "Save data could not be parsed.";
                    return false;
                }

                if (data.schemaVersion < OldestReadableSchemaVersion || data.schemaVersion > CurrentSchemaVersion)
                {
                    error = $"Save schema {data.schemaVersion} is not supported; expected {OldestReadableSchemaVersion} to {CurrentSchemaVersion}.";
                    return false;
                }

                if (data.schemaVersion == 1)
                {
                    // Schema 1 predates the growing character: no experience, no sources, no skills, no insight.
                    data.experience = 0;
                    data.awardedExperienceSources = Array.Empty<string>();
                    data.skillIds = Array.Empty<string>();
                    data.skillLevels = Array.Empty<int>();
                    data.insightValues = new int[CharacterBuild.AttributeCount];
                }

                // Validate every part against throw-away copies before touching a live object, so a save that
                // is wrong in its last section cannot leave the character half-restored.
                CharacterBuild validatedBuild = new CharacterBuild();
                if (!validatedBuild.TryRestoreValues(data.attributeValues, data.earnedPoints, out error)) return false;

                StoryState validatedStory = new StoryState();
                if (!validatedStory.TryRestoreFlags(data.objectiveFlags, data.recollectionFlags, out error)) return false;

                CharacterProgression validatedProgression = new CharacterProgression(progression.Rules);
                if (!validatedProgression.TryRestore(data.experience, data.awardedExperienceSources, data.skillIds, data.skillLevels, out error)) return false;

                InsightLedger validatedInsight = new InsightLedger();
                if (!validatedInsight.TryRestore(data.insightValues, out error)) return false;

                if (!build.TryRestoreValues(data.attributeValues, data.earnedPoints, out error)) return false;
                if (!storyState.TryRestoreFlags(data.objectiveFlags, data.recollectionFlags, out error)) return false;
                if (!progression.TryRestore(data.experience, data.awardedExperienceSources, data.skillIds, data.skillLevels, out error)) return false;
                if (!insight.TryRestore(data.insightValues, out error)) return false;

                error = string.Empty;
                return true;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is ArgumentException ||
                exception is NotSupportedException)
            {
                error = "Could not read prototype save: " + exception.Message;
                return false;
            }
        }

        private static string[] SkillIdsInRulesOrder(CharacterRules rules)
        {
            string[] ids = new string[rules.Skills.Count];
            for (int i = 0; i < ids.Length; i++)
            {
                ids[i] = rules.Skills[i].Id;
            }

            return ids;
        }
    }
}
