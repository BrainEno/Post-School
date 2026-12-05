using System;
using PostSchool.Character;
using UnityEngine;

namespace PostSchool.Dialogue
{
    /// <summary>
    /// One line spoken by one attribute as its own voice inside a dialogue node.
    ///
    /// The sheet names the attribute ("体魄 · 身体总在开口"); here the same attribute
    /// interrupts a node to say something from its own point of view. A line only
    /// fires when the build's value for that attribute meets <see cref="minimumValue"/>,
    /// so a low-attribute character never hears the loud voice, and a high-attribute
    /// character hears it sooner. No voice is reliable, and none of them is the
    /// protagonist --- they are five arguments happening inside one head.
    /// </summary>
    [Serializable]
    public sealed class InnerVoiceLine
    {
        /// <summary>Enum name, e.g. "Physique". Parsed through CoreAttributeNames.TryParse.</summary>
        public string attribute = string.Empty;

        /// <summary>The attribute must be at least this high before the voice speaks.</summary>
        public int minimumValue = 1;

        /// <summary>Only speak at this node; empty means the voice may speak at any node.</summary>
        public string nodeId = string.Empty;

        /// <summary>What the attribute says, in the first person.</summary>
        public string text = string.Empty;

        /// <summary>Short title printed beside the voice, e.g. "体魄 · 身体在开口".</summary>
        public string voiceTitle = string.Empty;

        public CoreAttribute ParsedAttribute
        {
            get
            {
                if (!CoreAttributeNames.TryParse(attribute ?? string.Empty, out CoreAttribute parsed))
                {
                    throw new ArgumentOutOfRangeException(nameof(attribute), attribute, "Unknown inner-voice attribute.");
                }

                return parsed;
            }
        }

        /// <summary>True when this voice should speak at the current node for the current build.</summary>
        public bool ShouldSpeak(CharacterBuild build, string currentNodeId)
        {
            if (build == null) throw new ArgumentNullException(nameof(build));

            if (!string.IsNullOrWhiteSpace(nodeId) && nodeId != currentNodeId)
            {
                return false;
            }

            return build.GetValue(ParsedAttribute) >= minimumValue;
        }
    }
}
