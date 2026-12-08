using System;
using System.Collections.Generic;
using PostSchool.Character;
using UnityEngine;

namespace PostSchool.Dialogue
{
    /// <summary>
    /// Loads and validates inner_voice.json. The asset groups lines by attribute; this type flattens
    /// those groups into runtime lines while retaining the author-review status and notice.
    /// </summary>
    [Serializable]
    public sealed class InnerVoiceText
    {
        public string id;
        public string status;
        public string draftNotice;
        public InnerVoiceDefinition[] voices;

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

        /// <summary>Returns one attribute's lines with its title and attribute copied onto each runtime line.</summary>
        public InnerVoiceLine[] LinesFor(CoreAttribute attribute)
        {
            var result = new List<InnerVoiceLine>();
            if (voices == null) return result.ToArray();

            foreach (InnerVoiceDefinition voice in voices)
            {
                if (voice == null
                    || !CoreAttributeNames.TryParse(voice.attribute ?? string.Empty, out CoreAttribute parsed)
                    || parsed != attribute
                    || voice.lines == null)
                {
                    continue;
                }

                foreach (InnerVoiceLine line in voice.lines)
                {
                    if (line == null) continue;
                    result.Add(Flatten(voice, line));
                }
            }

            return result.ToArray();
        }

        /// <summary>Returns every authored line in stable attribute order.</summary>
        public InnerVoiceLine[] AllLines()
        {
            var result = new List<InnerVoiceLine>();
            if (voices == null) return result.ToArray();

            foreach (CoreAttribute attribute in (CoreAttribute[])Enum.GetValues(typeof(CoreAttribute)))
            {
                result.AddRange(LinesFor(attribute));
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
                error = $"Inner voice text '{id}' must contain exactly {CharacterBuild.AttributeCount} attribute voices.";
                return false;
            }

            if (status.IndexOf("placeholder", StringComparison.OrdinalIgnoreCase) >= 0
                && string.IsNullOrWhiteSpace(draftNotice))
            {
                error = "Placeholder inner voice text must include a visible draftNotice.";
                return false;
            }

            bool[] seen = new bool[CharacterBuild.AttributeCount];
            foreach (InnerVoiceDefinition voice in voices)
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

                var nodeIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (InnerVoiceLine line in voice.lines ?? Array.Empty<InnerVoiceLine>())
                {
                    if (line == null)
                    {
                        error = $"Inner voice text '{id}' entry {parsed} has a null line.";
                        return false;
                    }

                    if (string.IsNullOrWhiteSpace(line.nodeId))
                    {
                        error = $"Inner voice text '{id}' entry {parsed} has a line without nodeId.";
                        return false;
                    }

                    if (!nodeIds.Add(line.nodeId))
                    {
                        error = $"Inner voice text '{id}' entry {parsed} repeats nodeId '{line.nodeId}'.";
                        return false;
                    }

                    if (line.minimumValue < 1 || line.minimumValue > CharacterBuild.AttributeCap)
                    {
                        error = $"Inner voice text '{id}' entry {parsed} has minimumValue {line.minimumValue}; expected 1..{CharacterBuild.AttributeCap}.";
                        return false;
                    }

                    if (string.IsNullOrWhiteSpace(line.text))
                    {
                        error = $"Inner voice text '{id}' entry {parsed} has an empty line for node '{line.nodeId}'.";
                        return false;
                    }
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

        private static InnerVoiceLine Flatten(InnerVoiceDefinition voice, InnerVoiceLine line)
        {
            return new InnerVoiceLine
            {
                attribute = voice.attribute,
                voiceTitle = voice.voiceTitle,
                nodeId = line.nodeId,
                minimumValue = line.minimumValue,
                text = line.text,
            };
        }
    }

    /// <summary>One attribute's authored voice and its node-specific lines in inner_voice.json.</summary>
    [Serializable]
    public sealed class InnerVoiceDefinition
    {
        public string attribute;
        public string voiceTitle;
        public InnerVoiceLine[] lines;
    }
}
