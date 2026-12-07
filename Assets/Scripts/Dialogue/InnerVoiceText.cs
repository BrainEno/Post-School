using System;
using System.Collections.Generic;
using PostSchool.Character;
using UnityEngine;

namespace PostSchool.Dialogue
{
    /// <summary>
    /// Loads and validates <c>inner_voice.json</c>. Every line is a placeholder until the owner
    /// approves it; the <see cref="status"/> field keeps unapproved copy identifiable on screen.
    /// </summary>
    [Serializable]
    public sealed class InnerVoiceText
    {
        public string id;
        public string status;
        public string draftNotice;
        public InnerVoiceLine[] voices;

        public static InnerVoiceText FromJson(string json, string sourceName)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException($"Inner voice text '{sourceName}' is empty.", nameof(json));
            }

            InnerVoiceText text;
            try
            {
                text = JsonUtility.FromJson<InnerVoiceText>(json);
            }
            catch (ArgumentException jsonError)
            {
                throw new ArgumentException($"Inner voice text '{sourceName}' is not valid JSON: {jsonError.Message}", nameof(json), jsonError);
            }

            if (text == null || text.voices == null || text.voices.Length == 0)
            {
                throw new ArgumentException($"Inner voice text '{sourceName}' parsed without any voices.", nameof(json));
            }

            if (!text.Validate(out string validationError))
            {
                throw new ArgumentException($"Inner voice text '{sourceName}' is unusable: {validationError}", nameof(json));
            }

            return text;
        }

        public InnerVoiceLine[] LinesFor(CoreAttribute attribute)
        {
            var result = new List<InnerVoiceLine>();
            foreach (InnerVoiceLine voice in voices)
            {
                if (voice != null && CoreAttributeNames.TryParse(voice.attribute ?? string.Empty, out CoreAttribute parsed) && parsed == attribute)
                {
                    result.Add(voice);
                }
            }

            return result.ToArray();
        }

        public bool Validate(out string error)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                error = "Inner voice text has no 'status' field; placeholder text must stay identifiable.";
                return false;
            }

            if (voices == null || voices.Length != CharacterBuild.AttributeCount)
            {
                error = $"Inner voice text '{id}' must contain exactly {CharacterBuild.AttributeCount} voice entries.";
                return false;
            }

            bool[] seen = new bool[CharacterBuild.AttributeCount];
            foreach (InnerVoiceLine voice in voices)
            {
                if (voice == null)
                {
                    error = $"Inner voice text '{id}' has a null voice entry.";
                    return false;
                }

                if (!CoreAttributeNames.TryParse(voice.attribute ?? string.Empty, out CoreAttribute parsed))
                {
                    error = $"Inner voice text '{id}' entry has unknown attribute '{voice.attribute}'.";
                    return false;
                }

                int index = (int)parsed;
                if (seen[index])
                {
                    error = $"Inner voice text '{id}' repeats attribute {parsed}.";
                    return false;
                }

                seen[index] = true;

                if (string.IsNullOrWhiteSpace(voice.voiceTitle))
                {
                    error = $"Inner voice text '{id}' entry {parsed} has no voice title.";
                    return false;
                }
            }

            for (int i = 0; i < CharacterBuild.AttributeCount; i++)
            {
                if (!seen[i])
                {
                    error = $"Inner voice text '{id}' is missing attribute {(CoreAttribute)i}.";
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }
    }
}
