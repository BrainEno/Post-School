using System;
using System.Linq;
using NUnit.Framework;
using PostSchool.Character;
using PostSchool.Dialogue;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// Pins the inner-voice system: five attributes, five voices, each speaking only when the build
    /// is high enough to hear it. No voice is reliable, and none of them is the protagonist.
    /// </summary>
    [TestFixture]
    public sealed class InnerVoiceTests
    {
        private static InnerVoiceLine Line(CoreAttribute attribute, int minimumValue, string nodeId = null)
        {
            return new InnerVoiceLine
            {
                attribute = attribute.ToString(),
                minimumValue = minimumValue,
                nodeId = nodeId,
                text = "Test voice line for " + attribute,
                voiceTitle = attribute + " · Test voice",
            };
        }

        [Test]
        public void VoiceSpeaksWhenBuildMeetsMinimum()
        {
            InnerVoiceLine line = Line(CoreAttribute.Physique, 3);
            CharacterBuild build = new CharacterBuild();
            build.TryAdjust(CoreAttribute.Physique, 1);
            build.TryAdjust(CoreAttribute.Physique, 1);

            Assert.IsTrue(line.ShouldSpeak(build, null), "Value 3 meets minimum 3 at any node.");
        }

        [Test]
        public void VoiceStaysSilentBelowMinimum()
        {
            InnerVoiceLine line = Line(CoreAttribute.Physique, 3);
            CharacterBuild build = new CharacterBuild();

            Assert.IsFalse(line.ShouldSpeak(build, null), "Base value 1 does not meet minimum 3.");
        }

        [Test]
        public void VoiceOnlySpeaksAtItsOwnNode()
        {
            InnerVoiceLine line = Line(CoreAttribute.Physique, 1, "node_a");
            CharacterBuild build = new CharacterBuild();

            Assert.IsFalse(line.ShouldSpeak(build, "node_b"), "Voice is bound to node_a, not node_b.");
            Assert.IsTrue(line.ShouldSpeak(build, "node_a"), "Voice speaks at its own node.");
        }

        [Test]
        public void EmptyNodeIdMeansAnyNode()
        {
            InnerVoiceLine line = Line(CoreAttribute.Physique, 1, null);
            CharacterBuild build = new CharacterBuild();

            Assert.IsTrue(line.ShouldSpeak(build, "any_node"));
            Assert.IsTrue(line.ShouldSpeak(build, ""));
            Assert.IsTrue(line.ShouldSpeak(build, null));
        }

        [Test]
        public void VoicesAreReturnedInAttributeOrder()
        {
            CharacterBuild build = new CharacterBuild();
            foreach (CoreAttribute attribute in (CoreAttribute[])Enum.GetValues(typeof(CoreAttribute)))
            {
                build.TryAdjust(attribute, 4); // All at value 5, all voices speak.
            }

            InnerVoiceLine[] lines =
            {
                Line(CoreAttribute.Imagination, 1),
                Line(CoreAttribute.Physique, 1),
                Line(CoreAttribute.Intellect, 1),
                Line(CoreAttribute.Psyche, 1),
                Line(CoreAttribute.Perception, 1),
            };

            InnerVoice voice = new InnerVoice(build, lines);
            IReadOnlyList<InnerVoiceLine> speaking = voice.VoicesFor(null);

            Assert.AreEqual(5, speaking.Count);
            Assert.AreEqual(CoreAttribute.Physique, speaking[0].ParsedAttribute);
            Assert.AreEqual(CoreAttribute.Psyche, speaking[1].ParsedAttribute);
            Assert.AreEqual(CoreAttribute.Intellect, speaking[2].ParsedAttribute);
            Assert.AreEqual(CoreAttribute.Perception, speaking[3].ParsedAttribute);
            Assert.AreEqual(CoreAttribute.Imagination, speaking[4].ParsedAttribute);
        }

        [Test]
        public void OnlyVoicesAboveThresholdSpeak()
        {
            CharacterBuild build = new CharacterBuild();
            build.TryAdjust(CoreAttribute.Physique, 4); // Value 5
            build.TryAdjust(CoreAttribute.Perception, 1); // Value 2

            InnerVoiceLine[] lines =
            {
                Line(CoreAttribute.Physique, 3),   // Speaks: 5 >= 3
                Line(CoreAttribute.Perception, 4), // Silent: 2 < 4
                Line(CoreAttribute.Intellect, 1),  // Silent: 1 < 1? No, 1 >= 1, speaks.
            };

            InnerVoice voice = new InnerVoice(build, lines);
            IReadOnlyList<InnerVoiceLine> speaking = voice.VoicesFor(null);

            Assert.AreEqual(2, speaking.Count);
            Assert.AreEqual(CoreAttribute.Physique, speaking[0].ParsedAttribute);
            Assert.AreEqual(CoreAttribute.Intellect, speaking[1].ParsedAttribute);
        }

        [Test]
        public void InnerVoiceTextValidates()
        {
            string json = @"
            {
                ""id"": ""inner_voice_test"",
                ""status"": ""placeholder_pending_owner_text"",
                ""draftNotice"": ""※ 测试占位文本"",
                ""voices"": [
                    {
                        ""attribute"": ""Physique"",
                        ""voiceTitle"": ""体魄 · 身体在开口"",
                        ""lines"": []
                    },
                    {
                        ""attribute"": ""Psyche"",
                        ""voiceTitle"": ""精神 · 心里有人在说话"",
                        ""lines"": []
                    },
                    {
                        ""attribute"": ""Intellect"",
                        ""voiceTitle"": ""智性 · 你开始整理句子"",
                        ""lines"": []
                    },
                    {
                        ""attribute"": ""Perception"",
                        ""voiceTitle"": ""感知 · 房间比你以为的更吵"",
                        ""lines"": []
                    },
                    {
                        ""attribute"": ""Imagination"",
                        ""voiceTitle"": ""想象 · 另一个版本正在成形"",
                        ""lines"": []
                    }
                ]
            }";

            InnerVoiceText text = InnerVoiceText.FromJson(json, "inner_voice_test");
            Assert.IsTrue(text.Validate(out string error), error);
            Assert.AreEqual(CharacterBuild.AttributeCount, text.voices.Length);
        }

        [Test]
        public void InnerVoiceTextRejectsMissingAttribute()
        {
            string json = @"
            {
                ""id"": ""inner_voice_test"",
                ""status"": ""placeholder_pending_owner_text"",
                ""voices"": [
                    {
                        ""attribute"": ""Physique"",
                        ""voiceTitle"": ""体魄 · 身体在开口"",
                        ""lines"": []
                    }
                ]
            }";

            InnerVoiceText text = InnerVoiceText.FromJson(json, "inner_voice_test");
            Assert.IsFalse(text.Validate(out string error));
            StringAssert.Contains("missing", error);
        }

        [Test]
        public void VoiceSpokeEventFires()
        {
            CharacterBuild build = new CharacterBuild();
            InnerVoiceLine line = Line(CoreAttribute.Physique, 1);
            InnerVoice voice = new InnerVoice(build, new[] { line });

            CoreAttribute spokenAttribute = default;
            string spokenText = null;
            voice.VoiceSpoke += (attribute, text) =>
            {
                spokenAttribute = attribute;
                spokenText = text;
            };

            voice.Speak(line);

            Assert.AreEqual(CoreAttribute.Physique, spokenAttribute);
            Assert.AreEqual(line.text, spokenText);
        }
    }
}
