using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using PostSchool.Character;
using PostSchool.Dialogue;
using PostSchool.Narrative;
using PostSchool.Prototype;
using PostSchool.Ui.Menu;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

namespace PostSchool.Tests.PlayMode
{
    /// <summary>
    /// PlayMode verification of the dialogue flow: Q opening dialogue, N opening dialogue, and the
    /// imagination scene's attribute checks. DialogueRunner walks a validated graph and applies story
    /// effects; DialoguePresenter reads Current and calls Advance / Choose.
    ///
    /// The Q&rarr;N path: the player talks to Q (classmate_q), which requires attribute build
    /// completion; then talks to N (teacher_n), which runs attribute checks against Imagination. The
    /// imagination scene is a dialogue graph where each tier offers four answers and the check
    /// resolves against Imagination.
    ///
    /// Unity is not available in this sandbox, so these tests are source-level only: they compile
    /// against the runtime API but cannot be executed here. The owner runs them in Play Mode on the
    /// pinned Editor.
    /// </summary>
    [TestFixture]
    public sealed class DialogueFlowTests
    {
        private const string PrototypeScene = "PostSchool_Prototype";

        /// <summary>
        /// DialogueRunner rejects a null script or state at construction rather than deferring the
        /// failure to the first Advance call. This is the loud-failure contract that keeps a broken
        /// dialogue graph from shipping silently.
        /// </summary>
        [Test]
        public void DialogueRunner_rejects_null_script_and_state()
        {
            Assert.Throws<ArgumentNullException>(() =>
                new DialogueRunner(null, new StoryState()));
            Assert.Throws<ArgumentNullException>(() =>
                new DialogueRunner(new DialogueScript(), null));
        }

        /// <summary>
        /// DialogueRunner indexes every node and validates that every choice's next/failureNext
        /// refers to an existing node. A dangling reference fails at load, not at play.
        /// </summary>
        [Test]
        public void DialogueRunner_validates_choice_destinations()
        {
            var script = new DialogueScript
            {
                id = "dangling_script",
                status = "placeholder",
                startNode = "start",
                nodes = new DialogueNode[]
                {
                    new DialogueNode
                    {
                        id = "start",
                        kind = DialogueKinds.Choice,
                        choices = new DialogueChoice[]
                        {
                            new DialogueChoice { text = "Option A", next = "missing", effects = System.Array.Empty<string>() }
                        }
                    }
                }
            };

            var state = new StoryState();
            // Validation happens in the constructor; a dangling next throws.
            Assert.Throws<System.IO.InvalidDataException>(() =>
                new DialogueRunner(script, state));
        }

        /// <summary>
        /// A well-formed dialogue graph with one line and one end node loads and advances cleanly.
        /// </summary>
        [Test]
        public void DialogueRunner_advances_through_a_linear_graph()
        {
            var script = new DialogueScript
            {
                id = "test_script",
                status = "placeholder",
                startNode = "n_start",
                nodes = new DialogueNode[]
                {
                    new DialogueNode
                    {
                        id = "n_start",
                        kind = DialogueKinds.Line,
                        presentation = DialoguePresentations.Speech,
                        speaker = "Q",
                        text = "Hello.",
                        next = "n_end",
                        effects = System.Array.Empty<string>()
                    },
                    new DialogueNode
                    {
                        id = "n_end",
                        kind = DialogueKinds.End,
                        text = string.Empty
                    }
                }
            };

            var state = new StoryState();
            var runner = new DialogueRunner(script, state);

            runner.Begin();
            Assert.AreEqual("n_start", runner.Current.id, "runner starts at the start node");
            Assert.IsFalse(runner.IsFinished, "not at end on the first node");

            runner.Advance();
            Assert.AreEqual("n_end", runner.Current.id, "advanced to the end node");
            Assert.IsTrue(runner.IsFinished, "at end on the final node");
        }

        /// <summary>
        /// A choice node offers its choices; choosing one advances to its next node. A choice with
        /// an attribute check resolves against the character build and branches on pass/fail.
        /// </summary>
        [Test]
        public void DialogueRunner_resolves_attribute_check_choice()
        {
            var script = new DialogueScript
            {
                id = "check_script",
                status = "placeholder",
                startNode = "n_check",
                nodes = new DialogueNode[]
                {
                    new DialogueNode
                    {
                        id = "n_check",
                        kind = DialogueKinds.Choice,
                        presentation = DialoguePresentations.PlayerChoice,
                        speaker = "Q",
                        text = "Do you imagine the lesson?",
                        next = "n_pass",
                        choices = new DialogueChoice[]
                        {
                            new DialogueChoice
                            {
                                text = "Yes, I hold the fantasy.",
                                next = "n_pass",
                                failureNext = "n_fail",
                                checkAttribute = "Imagination",
                                minimumValue = 3,
                                effects = System.Array.Empty<string>()
                            }
                        }
                    },
                    new DialogueNode { id = "n_pass", kind = DialogueKinds.Line, presentation = DialoguePresentations.Speech, text = "Passed.", next = "n_end", effects = System.Array.Empty<string>() },
                    new DialogueNode { id = "n_fail", kind = DialogueKinds.Line, presentation = DialoguePresentations.Speech, text = "Failed.", next = "n_end", effects = System.Array.Empty<string>() },
                    new DialogueNode { id = "n_end", kind = DialogueKinds.End }
                }
            };

            var state = new StoryState();

            // Imagination 4: passes the check.
            var passingBuild = new CharacterBuild();
            SetAttribute(passingBuild, CoreAttribute.Imagination, 4);
            var passingRunner = new DialogueRunner(script, state, passingBuild);
            passingRunner.Begin();
            passingRunner.Choose(0);
            Assert.AreEqual("n_pass", passingRunner.Current.id, "passing check goes to pass branch");

            // Imagination 1: fails the check.
            var failingBuild = new CharacterBuild();
            SetAttribute(failingBuild, CoreAttribute.Imagination, 1);
            var failingRunner = new DialogueRunner(script, state, failingBuild);
            failingRunner.Begin();
            failingRunner.Choose(0);
            Assert.AreEqual("n_fail", failingRunner.Current.id, "failing check goes to fail branch");
        }

        /// <summary>
        /// Dialogue effects that grant insight are applied through the InsightLedger when one is
        /// provided; a runner without a ledger rejects insight effects at load. This keeps the
        /// imagination scene's reward contract honest.
        /// </summary>
        [Test]
        public void DialogueRunner_applies_insight_effects_through_ledger()
        {
            var script = new DialogueScript
            {
                id = "insight_script",
                status = "placeholder",
                startNode = "n_grant",
                nodes = new DialogueNode[]
                {
                    new DialogueNode
                    {
                        id = "n_grant",
                        kind = DialogueKinds.Line,
                        presentation = DialoguePresentations.Speech,
                        speaker = "Q",
                        text = "You gain insight.",
                        next = "n_end",
                        effects = new[] { "insight:Imagination:2" }
                    },
                    new DialogueNode { id = "n_end", kind = DialogueKinds.End, text = string.Empty }
                }
            };

            var state = new StoryState();
            var ledger = new InsightLedger();
            var build = new CharacterBuild();

            var runner = new DialogueRunner(script, state, build, ledger);
            runner.Begin(); // entering n_grant applies its insight effect to the ledger

            Assert.IsTrue(ledger.InsightFor(CoreAttribute.Imagination) > 0,
                "insight effect was applied to the ledger");
        }

        /// <summary>
        /// DialogueRunner rejects an insight effect when no ledger is provided, failing loudly
        /// instead of silently discarding the reward.
        /// </summary>
        [Test]
        public void DialogueRunner_rejects_insight_without_ledger()
        {
            var script = new DialogueScript
            {
                id = "no_ledger_script",
                status = "placeholder",
                startNode = "n_grant",
                nodes = new DialogueNode[]
                {
                    new DialogueNode
                    {
                        id = "n_grant",
                        kind = DialogueKinds.Line,
                        presentation = DialoguePresentations.Speech,
                        speaker = "Q",
                        text = "You gain insight.",
                        next = "n_end",
                        effects = new[] { "insight:Imagination:2" }
                    },
                    new DialogueNode { id = "n_end", kind = DialogueKinds.End, text = string.Empty }
                }
            };

            var state = new StoryState();
            var runner = new DialogueRunner(script, state, new CharacterBuild(), null);

            // Insight effect without a ledger throws when the node is entered (Begin).
            Assert.Throws<System.InvalidOperationException>(() =>
                runner.Begin());
        }

        /// <summary>
        /// The imagination scene's graph (imagination_biology_teacher.json) is validated: four tiers,
        /// each with exactly four answers, check targets reachable at creation and escalating, pass
        /// and fail branches leading to different nodes with different text.
        /// </summary>
        [UnityTest]
        public IEnumerator Imagination_scene_graph_is_valid()
        {
            // The classroom is reached through a real start request now, never as a first screen.
            GameLaunchRequest.BeginNewGame(1);
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var textAsset = Resources.Load<TextAsset>("Dialogue/imagination_biology_teacher");
            Assert.IsNotNull(textAsset, "imagination_biology_teacher.json is a Resources asset");

            var script = DialogueScript.FromJson(textAsset.text);
            var state = new StoryState();
            var runner = new DialogueRunner(script, state);

            // Four tier question nodes exist.
            for (int tier = 1; tier <= 4; tier++)
            {
                var node = FindNode(script, $"n_r{tier}_q");
                Assert.IsNotNull(node, $"tier {tier} question node n_r{tier}_q exists");
                Assert.AreEqual(DialogueKinds.Choice, node.kind, $"n_r{tier}_q is a choice node");

                // Exactly four answers.
                Assert.AreEqual(4, node.choices.Length, $"n_r{tier}_q offers exactly four answers");

                // The fourth answer is the way out.
                var wayOut = node.choices[3];
                Assert.IsFalse(string.IsNullOrEmpty(wayOut.next), $"n_r{tier}_q's fourth answer has a destination");

                // Check targets escalate and are reachable.
                var checkedChoice = System.Array.Find(node.choices, c => !string.IsNullOrEmpty(c.checkAttribute));
                Assert.IsNotNull(checkedChoice, $"n_r{tier}_q has an attribute-checked answer");
                Assert.AreEqual("Imagination", checkedChoice.checkAttribute, $"n_r{tier}_q checks Imagination");
                Assert.LessOrEqual(CharacterBuild.BaseValue, checkedChoice.minimumValue);
                Assert.LessOrEqual(checkedChoice.minimumValue, CharacterBuild.AttributeCap);
            }

            // Targets escalate: tier 1 < tier 2 < tier 3 < tier 4.
            var targets = new List<int>();
            for (int tier = 1; tier <= 4; tier++)
            {
                var node = FindNode(script, $"n_r{tier}_q");
                var checkedChoice = System.Array.Find(node.choices, c => !string.IsNullOrEmpty(c.checkAttribute));
                targets.Add(checkedChoice.minimumValue);
            }

            for (int i = 1; i < targets.Count; i++)
            {
                Assert.Less(targets[i - 1], targets[i], $"check targets escalate: tier {i} < tier {i + 1}");
            }
            Assert.AreEqual(CharacterBuild.AttributeCap, targets[targets.Count - 1],
                "the final tier requires Imagination at the cap");
        }

        /// <summary>
        /// Pass and fail branches of an imagination check lead to different nodes with different text,
        /// so the check has weight.
        /// </summary>
        [UnityTest]
        public IEnumerator Imagination_check_branches_diverge()
        {
            // The classroom is reached through a real start request now, never as a first screen.
            GameLaunchRequest.BeginNewGame(1);
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var textAsset = Resources.Load<TextAsset>("Dialogue/imagination_biology_teacher");
            var script = DialogueScript.FromJson(textAsset.text);
            var state = new StoryState();
            var runner = new DialogueRunner(script, state);

            for (int tier = 1; tier <= 4; tier++)
            {
                var node = FindNode(script, $"n_r{tier}_q");
                var checkedChoice = System.Array.Find(node.choices, c => !string.IsNullOrEmpty(c.checkAttribute));

                var passedNode = FindNode(script, checkedChoice.next);
                var failedNode = FindNode(script, checkedChoice.failureNext);

                Assert.AreNotEqual(checkedChoice.next, checkedChoice.failureNext,
                    $"n_r{tier}_q pass and fail go to different nodes");
                Assert.AreNotEqual(passedNode.text, failedNode.text,
                    $"n_r{tier}_q pass and fail read different text");
            }
        }

        /// <summary>
        /// Helper to find a dialogue node by id.
        /// </summary>
        private static DialogueNode FindNode(DialogueScript script, string id)
        {
            foreach (var node in script.nodes)
            {
                if (node.id == id) return node;
            }
            return null;
        }

        /// <summary>
        /// Helper to raise an attribute to a target value within the 7-point creation budget.
        /// </summary>
        private static void SetAttribute(CharacterBuild build, CoreAttribute attribute, int target)
        {
            while (build.RemainingPoints > 0 && build.GetValue(attribute) < target)
            {
                build.TryAdjust(attribute, 1);
            }
        }
    }
}
