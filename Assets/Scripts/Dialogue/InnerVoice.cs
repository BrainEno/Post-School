using System;
using System.Collections.Generic;
using PostSchool.Character;
using UnityEngine;

namespace PostSchool.Dialogue
{
    /// <summary>
    /// The cast inside the protagonist's head: five attributes, five voices.
    ///
    /// When a dialogue node is shown, each attribute whose value meets a line's
    /// <see cref="InnerVoiceLine.minimumValue"/> gets to say one thing from its own
    /// point of view. The body speaks of pain and fatigue; the mind speaks of doubt
    /// and feeling; the intellect speaks of logic and order; perception speaks of
    /// detail and risk; imagination speaks of what might be true. None of them is
    /// reliable, and none of them is the protagonist.
    /// </summary>
    public sealed class InnerVoice
    {
        private readonly InnerVoiceLine[] _lines;
        private readonly CharacterBuild _build;

        /// <summary>Raised whenever a voice speaks, with the attribute and what it said.</summary>
        public event Action<CoreAttribute, string> VoiceSpoke;

        public InnerVoice(CharacterBuild build, InnerVoiceLine[] lines)
        {
            _build = build ?? throw new ArgumentNullException(nameof(build));
            _lines = lines ?? Array.Empty<InnerVoiceLine>();
        }

        /// <summary>All voices that should speak at the current node, in attribute order.</summary>
        public IReadOnlyList<InnerVoiceLine> VoicesFor(string currentNodeId)
        {
            var speaking = new List<InnerVoiceLine>(_lines.Length);
            foreach (InnerVoiceLine line in _lines)
            {
                try
                {
                    if (line.ShouldSpeak(_build, currentNodeId))
                    {
                        speaking.Add(line);
                    }
                }
                catch
                {
                    // Skip malformed lines instead of silencing a whole node.
                }
            }

            speaking.Sort((a, b) => a.ParsedAttribute.CompareTo(b.ParsedAttribute));
            return speaking;
        }

        /// <summary>Announce that a voice has spoken; subscribers render it in the UI.</summary>
        public void Speak(InnerVoiceLine line)
        {
            VoiceSpoke?.Invoke(line.ParsedAttribute, line.text);
        }
    }
}
