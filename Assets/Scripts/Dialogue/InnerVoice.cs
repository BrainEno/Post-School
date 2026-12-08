using System;
using System.Collections.Generic;
using PostSchool.Character;

namespace PostSchool.Dialogue
{
    /// <summary>
    /// The cast inside the protagonist's head: five attributes, five voices.
    /// Each voice speaks only on its authored dialogue node and when its attribute meets the threshold.
    /// </summary>
    public sealed class InnerVoice
    {
        private readonly InnerVoiceLine[] _lines;
        private readonly CharacterBuild _build;

        public event Action<CoreAttribute, string> VoiceSpoke;

        public string Status { get; }
        public string DraftNotice { get; }
        public bool IsPlaceholder => !string.Equals(Status, "approved", StringComparison.OrdinalIgnoreCase);

        public InnerVoice(CharacterBuild build, InnerVoiceLine[] lines, string status = null, string draftNotice = null)
        {
            _build = build ?? throw new ArgumentNullException(nameof(build));
            _lines = lines ?? Array.Empty<InnerVoiceLine>();
            Status = status ?? string.Empty;
            DraftNotice = draftNotice ?? string.Empty;
        }

        /// <summary>All lines that should speak at the current node, in attribute order.</summary>
        public IReadOnlyList<InnerVoiceLine> VoicesFor(string currentNodeId)
        {
            var speaking = new List<InnerVoiceLine>(_lines.Length);
            foreach (InnerVoiceLine line in _lines)
            {
                if (line != null && line.ShouldSpeak(_build, currentNodeId))
                {
                    speaking.Add(line);
                }
            }

            speaking.Sort((a, b) => a.ParsedAttribute.CompareTo(b.ParsedAttribute));
            return speaking;
        }

        /// <summary>Announce that a voice has spoken; subscribers render it in the UI.</summary>
        public void Speak(InnerVoiceLine line)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));
            VoiceSpoke?.Invoke(line.ParsedAttribute, line.text);
        }
    }
}
