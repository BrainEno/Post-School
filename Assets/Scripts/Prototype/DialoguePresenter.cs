using System;
using System.Collections.Generic;
using System.Text;
using PostSchool.Character;
using PostSchool.Dialogue;
using PostSchool.Ui;
using PostSchool.Ui.Design;
using PostSchool.Ui.Menu;
using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Prototype
{
    /// <summary>Displays a continuous, scrollable dialogue stream and choice controls.</summary>
    public sealed class DialoguePresenter : MonoBehaviour
    {
        private const int MinimumFontSize = GamePreferences.MinimumDialogueFontSize;
        private const int MaximumFontSize = GamePreferences.MaximumDialogueFontSize;

        /// <summary>Left and right inset of the stream inside the viewport, in canvas units.</summary>
        private const float SidePadding = 8f;

        /// <summary>Resource path for the inner-voice copy asset.</summary>
        private const string InnerVoiceResourcePath = "Dialogue/inner_voice";

        /// <summary>Colour used for inner-voice lines in the stream.</summary>
        private static readonly Color InnerVoiceColour = VisualIdentity.InnerVoice;

        /// <summary>Nodes whose inner voices have already been spoken, so a voice does not repeat.</summary>
        private readonly HashSet<string> _spokenInnerVoiceNodes = new HashSet<string>(StringComparer.Ordinal);
        private bool _innerVoiceNoticeShown;

        // One codepoint that is guaranteed to be in the shipped face and to occupy exactly one
        // full-width advance: the pitch the snap below needs is read off this line rather than assumed
        // from the font size, because Unity takes a line's height from the face's own vertical metrics.
        private const string PitchProbe = "\u4e00";

        /// <summary>
        /// Blank lines above and below the copy, in the stream's own units -- whole lines.
        ///
        /// The top one is the panel's breathing room. A padding measured in pixels cannot be used here:
        /// the column masks its content, so the padding has to leave the *first line* whole, and any
        /// inset that is not a multiple of the line pitch puts the mask's edge inside a line again. One
        /// line of padding is exact at every font size and at whatever pitch the face turns out to have.
        ///
        /// The bottom one is the slack the snap needs. Rounding a scroll offset up to a whole line would
        /// otherwise push the newest line below the fold, and the extra line is where that distance is
        /// paid from instead of from the copy. tools/dialogue_panel_check.py counts these strings and
        /// proves the range holds for every shipped script, at every size the A-/A+ controls can reach.
        /// </summary>
        private const string StreamHead = "\n";
        private const string StreamTail = "\n";

        private readonly List<Button> _choiceButtons = new List<Button>();
        private DialogueRunner _runner;
        private InnerVoice _innerVoice;
        private CharacterBuild _characterBuild;
        private Action _onStarted;
        private Action _onEnded;
        private Image _panel;
        private Text _stream;
        private Text _title;
        private Text _status;
        private Text _speaker;
        private Text _layer;
        private ScrollRect _scroll;
        private Button _advanceButton;
        private Text _advanceLabel;
        private int _fontSize = 25;
        private float _linePitch;
        private string _lastAnnouncedNode;

        public bool IsActive => _panel != null && _panel.gameObject.activeSelf;
        public int FontSize => _fontSize;
        public bool IsAwaitingChoice => _runner != null && _runner.Current != null
            && _runner.Current.kind == DialogueKinds.Choice;

        public void Initialize(Transform canvas, DialogueRunner runner, Action onStarted, Action onEnded, InnerVoice innerVoice = null, CharacterBuild characterBuild = null)
        {
            if (canvas == null) throw new ArgumentNullException(nameof(canvas));
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
            _innerVoice = innerVoice;
            _characterBuild = characterBuild;
            _onStarted = onStarted ?? throw new ArgumentNullException(nameof(onStarted));
            _onEnded = onEnded ?? throw new ArgumentNullException(nameof(onEnded));

            _panel = PrototypeUiFactory.CreatePanel(
                canvas,
                "Focused Dialogue Column",
                new Vector2(0.515f, 0.035f),
                new Vector2(0.975f, 0.965f),
                VisualIdentity.DialoguePanel);
            Transform root = _panel.transform;
            DesignWidgets.AddMotion(_panel.gameObject);

            // A pasted tape corner: the column reads as a sheet pinned over the room rather than as a
            // floating panel. It is created before the title, so the title prints over it.
            SheetGraphic tape = SheetWidgets.CreateSheet(root, "Column Tape", SheetGraphic.Kind.Tape,
                SheetWidgets.Area(0.012f, 0.955f, 0.150f, 0.995f));
            tape.PaperColor = VisualIdentity.WithAlpha(VisualIdentity.Tape, 0.5f);
            tape.InkColor = VisualIdentity.Ink;
            tape.Seed = 8;
            SheetWidgets.Tilt(tape.rectTransform, -6f);

            DesignWidgets.AddFrame(root, VisualIdentity.WithAlpha(VisualIdentity.Ochre, 0.72f), 0.004f);

            _title = PrototypeUiFactory.CreateText(root, "Dialogue Title", new Vector2(0.045f, 0.91f), new Vector2(0.65f, 0.99f), "序章 · 教室", 24, VisualIdentity.Ink);
            PrototypeUiFactory.CreateButton(root, "Smaller Text", new Vector2(0.70f, 0.92f), new Vector2(0.80f, 0.985f), "A−", () => ChangeFontSize(-2), 18);
            PrototypeUiFactory.CreateButton(root, "Larger Text", new Vector2(0.82f, 0.92f), new Vector2(0.92f, 0.985f), "A+", () => ChangeFontSize(2), 18);
            _status = PrototypeUiFactory.CreateText(root, "Attribute Check Status", new Vector2(0.045f, 0.85f), new Vector2(0.95f, 0.92f), string.Empty, 18, VisualIdentity.AttributeCheck);

            _scroll = CreateScrollView(root);
            _stream = _scroll.content.GetComponent<Text>();
            _fontSize = Mathf.Clamp(GamePreferences.Current.dialogueFontSize, MinimumFontSize, MaximumFontSize);
            _stream.fontSize = _fontSize;

            for (int i = 0; i < 4; i++)
            {
                int choiceIndex = i;
                float maxY = 0.245f - i * 0.061f;
                float minY = maxY - 0.052f;
                Button choiceButton = PrototypeUiFactory.CreateButton(
                    root,
                    "Dialogue Choice " + i,
                    new Vector2(0.045f, minY),
                    new Vector2(0.955f, maxY),
                    string.Empty,
                    () => Choose(choiceIndex),
                    18);
                _choiceButtons.Add(choiceButton);
            }

            _advanceButton = PrototypeUiFactory.CreateButton(root, "Dialogue Continue", new Vector2(0.60f, 0.055f), new Vector2(0.955f, 0.12f), "继续", AdvanceOrClose, 20);
            _advanceLabel = _advanceButton.GetComponentInChildren<Text>();

            // The caption under the stream: who is speaking, and at which narrative layer. It sits in
            // the band between the viewport and the choice rows, so it never overlaps either (the
            // offline dialogue gate measures that containment).
            DesignWidgets.Strip(root, "Caption Rule",
                new Vector2(0.045f, 0.3115f), new Vector2(0.955f, 0.3128f),
                VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.75f), 0f);
            _speaker = PrototypeUiFactory.CreateText(root, "Dialogue Speaker",
                new Vector2(0.045f, 0.248f), new Vector2(0.62f, 0.310f), string.Empty, 20,
                VisualIdentity.Speech, TextAnchor.MiddleLeft);
            _speaker.font = UiTypeface.Serif;
            _layer = PrototypeUiFactory.CreateText(root, "Dialogue Layer",
                new Vector2(0.64f, 0.248f), new Vector2(0.955f, 0.310f), string.Empty, 12,
                VisualIdentity.MutedInk, TextAnchor.MiddleRight);

            MeasureLinePitch();
            SetVisible(false);
        }

        /// <summary>
        /// Points the presenter at a different script. The prologue hands over to N's scene once it
        /// ends, and both are played through this one panel; without this the panel would be pinned to
        /// the opening script for the life of the process.
        /// </summary>
        public void SetRunner(DialogueRunner runner)
        {
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        }

        /// <summary>The heading on the panel. The prologue and N's scene are not the same scene.</summary>
        public void SetTitle(string title)
        {
            if (_title == null) return;
            _title.text = string.IsNullOrWhiteSpace(title) ? string.Empty : title;
        }

        /// <summary>
        /// Raised with the node id every time the visible node changes. The scene uses it to stage a
        /// beat --- Q turning, the protagonist looking at their own hands --- without putting stage
        /// directions into the authored text. Nothing here may alter what the panel shows.
        /// </summary>
        public event Action<string> NodeShown;

        /// <summary>
        /// How long the line currently on screen is, in characters. Nothing in the presenter needs this and
        /// everything that animates a mouth does: the alternative is a lip-flap on a fixed timer, which is
        /// what a face does when the animation and the text are not allowed to know about each other. Zero
        /// when no line is showing, so a caller can fall back rather than divide by a blank.
        /// </summary>
        public int CurrentLineLength => _currentLineLength;

        /// <summary>The speaker of the line on screen, verbatim from the script, or empty.</summary>
        public string CurrentSpeaker => _currentSpeaker;

        private int _currentLineLength;
        private string _currentSpeaker = string.Empty;

        public void Begin()
        {
            if (IsActive) return;
            _panel.gameObject.SetActive(true);
            _lastAnnouncedNode = null;
            _runner.Begin();
            _onStarted.Invoke();
            Render();
            AnnounceNode();
        }

        public void SetVisible(bool visible)
        {
            if (_panel != null) _panel.gameObject.SetActive(visible);
        }

        private static ScrollRect CreateScrollView(Transform parent)
        {
            GameObject viewportObject = new GameObject("Dialogue Scroll View", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect));
            viewportObject.transform.SetParent(parent, false);
            RectTransform viewportRect = viewportObject.GetComponent<RectTransform>();
            viewportRect.anchorMin = new Vector2(0.045f, 0.315f);
            viewportRect.anchorMax = new Vector2(0.955f, 0.845f);
            viewportRect.offsetMin = Vector2.zero;
            viewportRect.offsetMax = Vector2.zero;
            Image viewportImage = viewportObject.GetComponent<Image>();
            viewportImage.color = VisualIdentity.DialogueViewport;
            Mask mask = viewportObject.GetComponent<Mask>();
            mask.showMaskGraphic = false;

            GameObject contentObject = new GameObject("Dialogue Stream", typeof(RectTransform), typeof(Text), typeof(ContentSizeFitter));
            contentObject.transform.SetParent(viewportObject.transform, false);
            RectTransform contentRect = contentObject.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.offsetMin = new Vector2(SidePadding, 0f);
            contentRect.offsetMax = new Vector2(-SidePadding, 0f);
            ContentSizeFitter fitter = contentObject.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            Text stream = contentObject.GetComponent<Text>();
            stream.font = UiTypeface.Sans;
            stream.fontSize = 25;
            stream.color = VisualIdentity.DialogueStream;
            stream.alignment = TextAnchor.UpperLeft;
            stream.horizontalOverflow = HorizontalWrapMode.Wrap;
            stream.verticalOverflow = VerticalWrapMode.Overflow;
            stream.supportRichText = true;
            stream.raycastTarget = false;

            ScrollRect scroll = viewportObject.GetComponent<ScrollRect>();
            scroll.content = contentRect;
            scroll.viewport = viewportRect;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.inertia = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            return scroll;
        }

        public void Choose(int index)
        {
            if (!IsActive || _runner == null || !IsAwaitingChoice) return;
            _runner.Choose(index);
            Render();
            AnnounceNode();
        }

        public void AdvanceOrClose()
        {
            if (!IsActive || _runner == null || _runner.Current == null) return;
            if (_runner.IsFinished)
            {
                SetVisible(false);
                _onEnded.Invoke();
                return;
            }

            _runner.Advance();
            Render();
            AnnounceNode();
        }

        /// <summary>Reports the current node to any listener, once per node change.</summary>
        private void AnnounceNode()
        {
            string id = _runner != null && _runner.Current != null ? _runner.Current.id : null;
            _currentLineLength = _runner != null && _runner.Current != null
                ? (_runner.Current.text == null ? 0 : _runner.Current.text.Length)
                : 0;
            _currentSpeaker = _runner != null && _runner.Current != null
                ? (_runner.Current.speaker ?? string.Empty)
                : string.Empty;
            if (string.IsNullOrEmpty(id) || id == _lastAnnouncedNode) return;
            _lastAnnouncedNode = id;
            NodeShown?.Invoke(id);
        }

        private void Render()
        {
            StringBuilder text = new StringBuilder();
            IReadOnlyList<DialogueHistoryEntry> history = _runner.History;
            for (int i = 0; i < history.Count; i++)
            {
                DialogueHistoryEntry entry = history[i];
                AppendEntry(text, entry);
            }

            // Insert inner voices for the current node, each spoken once per node.
            if (_innerVoice != null && _runner.Current != null)
            {
                string currentId = _runner.Current.id;
                if (!_spokenInnerVoiceNodes.Contains(currentId))
                {
                    IReadOnlyList<InnerVoiceLine> speaking = _innerVoice.VoicesFor(currentId);
                    if (speaking.Count > 0)
                    {
                        if (!_innerVoiceNoticeShown && _innerVoice.IsPlaceholder
                            && !string.IsNullOrWhiteSpace(_innerVoice.DraftNotice))
                        {
                            text.Append("<color=#").Append(VisualIdentity.Tag(VisualIdentity.DraftNotice))
                                .Append(">").Append(Escape(_innerVoice.DraftNotice)).Append("</color>")
                                .Append((char)10).Append((char)10);
                            _innerVoiceNoticeShown = true;
                        }

                        foreach (InnerVoiceLine line in speaking)
                        {
                            AppendInnerVoice(text, line);
                            _innerVoice.Speak(line);
                        }
                        _spokenInnerVoiceNodes.Add(currentId);
                    }
                }
            }

            _stream.text = StreamHead + text + StreamTail;
            _status.text = StatusLineFor();
            RefreshCaption();

            bool isChoice = _runner.Current.kind == DialogueKinds.Choice;
            DialogueChoice[] choices = isChoice ? _runner.Current.choices : Array.Empty<DialogueChoice>();
            for (int i = 0; i < _choiceButtons.Count; i++)
            {
                bool visible = isChoice && i < choices.Length;
                _choiceButtons[i].gameObject.SetActive(visible);
                if (visible)
                {
                    DialogueChoice choice = choices[i];
                    string label = LabelForChoice(i, choice.text, isChoice);
                    if (!string.IsNullOrWhiteSpace(choice.checkAttribute) && _characterBuild != null
                        && CoreAttributeNames.TryParse(choice.checkAttribute, out CoreAttribute checkAttribute))
                    {
                        int current = _characterBuild.GetValue(checkAttribute);
                        bool meets = current >= choice.minimumValue;
                        string mark = meets ? "[+] " : "[-] ";
                        string colour = "#" + VisualIdentity.Tag(meets ? VisualIdentity.CheckPass : VisualIdentity.CheckFail);
                        label = $"{mark}<color={colour}>{CoreAttributeNames.DisplayName(checkAttribute)} {current}/{choice.minimumValue}</color>  {label}";
                    }
                    _choiceButtons[i].GetComponentInChildren<Text>().text = label;
                }
            }

            _advanceButton.gameObject.SetActive(!isChoice);
            if (!isChoice)
            {
                _advanceLabel.text = _runner.IsFinished ? "结束对话" : "继续阅读";
            }

            ScrollToLastWholeLine();
        }

        /// <summary>
        /// The height of one line of the stream, measured from the face that ships.
        ///
        /// A legacy <c>Text</c> takes its line pitch from the font's vertical metrics, not from
        /// <c>fontSize</c>: for this face the two differ by roughly a sixth. Snapping on the em would
        /// therefore drift by several lines over a long column and re-open the very cut this method
        /// exists to close, so the number is read once per size change from a one-character line.
        /// </summary>
        private void MeasureLinePitch()
        {
            string previous = _stream.text;
            _stream.text = PitchProbe;
            float measured = _stream.preferredHeight;
            _stream.text = previous;
            _linePitch = measured > 1f ? measured : Mathf.Max(1f, _fontSize);
        }

        /// <summary>
        /// Show as much of the stream's end as fits, but never mid-line.
        ///
        /// The old line was one statement -- ``verticalNormalizedPosition = 0f`` -- and it is the whole
        /// of the bug the owner's screenshot shows: pinning the content's bottom to the viewport's bottom
        /// leaves the top edge anywhere inside a line, and the mask cuts the glyphs there, so the first
        /// thing at the top of the panel was half a row of 主角 dialogue. Reading order does not survive
        /// that, and neither does the promise that the panel's text block sits inside the panel.
        ///
        /// The fix is arithmetic, not a layout system: round the scroll offset *up* to a whole number of
        /// lines. That costs up to one line of blank space at the bottom, which the trailing blank line
        /// in the stream text absorbs, so the newest row stays readable while the top row is always a
        /// row and not a fragment. Scroll to the top instead, and only when there is nothing to scroll.
        /// </summary>
        private void ScrollToLastWholeLine()
        {
            Canvas.ForceUpdateCanvases();

            RectTransform content = _scroll.content;
            RectTransform viewport = _scroll.viewport;
            if (content == null || viewport == null) return;

            float pitch = _linePitch > 1f ? _linePitch : Mathf.Max(1f, _stream.fontSize);
            float scrollable = content.rect.height - viewport.rect.height;
            if (scrollable <= 0f)
            {
                _scroll.verticalNormalizedPosition = 1f;
                return;
            }

            // Snap against the text, not against the scrollable height. The difference is the whole
            // method: rounding the *scrollable* height up and then clamping it back -- which is what
            // it looks like to do -- lands inside a line again and re-opens the cut. Against the text
            // height, the one blank line of slack StreamTail adds is exactly the room the rounded-up
            // offset needs to stay in range, so the newest line stays visible and the top stays clean.
            float textHeight = content.rect.height - pitch * CountLines(StreamTail);
            float needed = textHeight - viewport.rect.height;
            float scrolled = needed > 0f ? Mathf.Ceil(needed / pitch) * pitch : 0f;
            _scroll.verticalNormalizedPosition = 1f - Mathf.Min(scrolled, scrollable) / scrollable;
        }

        /// <summary>How many lines a wrapper string adds: one per newline it carries.</summary>
        private static int CountLines(string lines)
        {
            int count = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] == '\n') count++;
            }

            return count;
        }

        private void AppendEntry(StringBuilder output, DialogueHistoryEntry entry)
        {
            string safeText = Escape(entry.Text);
            if (entry.Presentation == DialoguePresentations.Speech)
            {
                string speaker = string.IsNullOrWhiteSpace(entry.Speaker) ? "说话者" : Escape(DisplaySpeaker(entry.Speaker));
                // Colour, not <b>: the project ships one weight of Noto Sans SC, and legacy Text on a
                // single static face renders <b> as the regular weight it already has -- emphasis that
                // looks like a bug from inside the font. tools/font_provenance_check.py refuses <b> in
                // shipped UI strings for exactly that reason.
                output.Append("<color=#").Append(VisualIdentity.Tag(VisualIdentity.Speech))
                    .Append(">").Append(speaker).Append("</color>\n")
                    .Append(safeText).Append("\n\n");
            }
            else if (entry.Presentation == DialoguePresentations.PlayerChoice)
            {
                output.Append("<color=#").Append(VisualIdentity.Tag(VisualIdentity.PlayerChoice))
                    .Append(">› ").Append(safeText).Append("</color>\n\n");
            }
            else if (entry.Presentation == DialoguePresentations.Recollection)
            {
                output.Append("<color=#").Append(VisualIdentity.Tag(VisualIdentity.Recollection))
                    .Append(">【主观回忆】").Append(safeText).Append("</color>\n\n");
            }
            else if (entry.Presentation == DialoguePresentations.Imagination)
            {
                output.Append("<color=#").Append(VisualIdentity.Tag(VisualIdentity.Imagination))
                    .Append(">【主观想象】").Append(safeText).Append("</color>\n\n");
            }
            else if (entry.Presentation == DialoguePresentations.AttributeCheck)
            {
                output.Append("<color=#").Append(VisualIdentity.Tag(VisualIdentity.AttributeCheck))
                    .Append(">【属性检定】").Append(safeText).Append("</color>\n\n");
            }
            else if (entry.Presentation == DialoguePresentations.SkillCheck)
            {
                output.Append("<color=#").Append(VisualIdentity.Tag(VisualIdentity.SkillCheck))
                    .Append(">【技能检定】").Append(safeText).Append("</color>\n\n");
            }
            else if (entry.Presentation == DialoguePresentations.Narration)
            {
                output.Append("<color=#").Append(VisualIdentity.Tag(VisualIdentity.Narration))
                    .Append(">").Append(safeText).Append("</color>\n\n");
            }
            else
            {
                output.Append(safeText).Append("\n\n");
            }
        }

        private void AppendInnerVoice(StringBuilder output, InnerVoiceLine line)
        {
            string speaker = string.IsNullOrWhiteSpace(line.voiceTitle)
                ? line.ParsedAttribute.ToString()
                : Escape(line.voiceTitle);
            string safeText = Escape(line.text);
            output.Append("<color=#").Append(VisualIdentity.Tag(InnerVoiceColour)).Append(">\u3010\u5185\u5fc3\u58f0\u97f3 \u00b7 ");
            output.Append(speaker).Append("\u3011").Append(safeText).Append("</color>\n\n");
        }

        /// <summary>
        /// The most recent check, in one line. A skill check takes precedence because only one kind can be
        /// the latest resolution; an attribute check result is still shown when no skill check has happened.
        /// </summary>
        private string StatusLineFor()
        {
            string line;
            bool passed;
            if (_runner.HasLastSkillCheck)
            {
                line = "\u6700\u8fd1\u68c0\u5b9a\uff1a" + PostSchool.Character.SkillCheckResolver.Describe(_runner.LastSkillCheck)
                    + (_runner.LastSkillCheck.Passed ? string.Empty : "\uff08\u4ecd\u53ef\u7ee7\u7eed\uff09");
                passed = _runner.LastSkillCheck.Passed;
            }
            else if (_runner.HasLastAttributeCheck)
            {
                line = string.Format(
                    "\u6700\u8fd1\u68c0\u5b9a\uff1a{0} {1} / {2} \u00b7 {3}",
                    PostSchool.Character.CoreAttributeNames.DisplayName(_runner.LastAttributeCheck.Attribute),
                    _runner.LastAttributeCheck.Value,
                    _runner.LastAttributeCheck.MinimumValue,
                    _runner.LastAttributeCheck.Passed ? "\u8fbe\u5230\u9608\u503c" : "\u672a\u8fbe\u5230\u9608\u503c\uff0c\u4ecd\u53ef\u7ee7\u7eed");
                passed = _runner.LastAttributeCheck.Passed;
            }
            else
            {
                return string.Empty;
            }

            return "<color=#" + VisualIdentity.Tag(passed ? VisualIdentity.CheckPass : VisualIdentity.CheckFail)
                + ">" + line + "</color>";
        }

        /// <summary>
        /// A choice's text, with its skill check appended when it has one.
        /// </summary>
        private string LabelForChoice(int index, string text, bool isChoice)
        {
            if (!isChoice) return text;

            PostSchool.Character.SkillCheckDefinition check = _runner.CheckFor(index);
            if (check == null) return text;

            string skillName = _runner.Rules.Skill(check.SkillId).Name;
            return text + "\u3014" + skillName + " " + check.Difficulty + "\u3015";
        }

        /// <summary>
        /// The caption under the stream: who is speaking and at which narrative layer. This is
        /// presentation only — the authored line, its speaker id and its presentation are read
        /// verbatim from the script, and nothing here rewrites them.
        /// </summary>
        private void RefreshCaption()
        {
            if (_speaker == null || _layer == null || _runner == null || _runner.Current == null) return;

            DialogueNode current = _runner.Current;
            if (current.kind == DialogueKinds.End)
            {
                _speaker.text = string.Empty;
                _layer.text = string.Empty;
                return;
            }

            bool choosing = current.kind == DialogueKinds.Choice;
            _speaker.text = choosing
                ? "你的选择"
                : (string.IsNullOrWhiteSpace(current.speaker) ? "旁白" : DisplaySpeaker(current.speaker));

            string layer = choosing ? string.Empty : LayerFor(current.presentation);
            _layer.text = layer;
            _layer.color = LayerColour(current.presentation);
        }

        /// <summary>The narrative-layer label for a presentation. Unknown layers stay silent.</summary>
        private static string LayerFor(string presentation)
        {
            switch (presentation)
            {
                case DialoguePresentations.Speech: return "对白";
                case DialoguePresentations.Narration: return "叙述";
                case DialoguePresentations.Recollection: return "主观回忆";
                case DialoguePresentations.Imagination: return "主观想象";
                case DialoguePresentations.PlayerChoice: return "选择";
                case DialoguePresentations.AttributeCheck: return "属性检定";
                case DialoguePresentations.SkillCheck: return "技能检定";
                default: return string.Empty;
            }
        }

        /// <summary>The same role colours the stream uses, so the caption and the copy agree.</summary>
        private static Color LayerColour(string presentation)
        {
            switch (presentation)
            {
                case DialoguePresentations.Speech: return VisualIdentity.Speech;
                case DialoguePresentations.Narration: return VisualIdentity.Narration;
                case DialoguePresentations.Recollection: return VisualIdentity.Recollection;
                case DialoguePresentations.Imagination: return VisualIdentity.Imagination;
                case DialoguePresentations.PlayerChoice: return VisualIdentity.PlayerChoice;
                case DialoguePresentations.AttributeCheck: return VisualIdentity.AttributeCheck;
                case DialoguePresentations.SkillCheck: return VisualIdentity.SkillCheck;
                default: return VisualIdentity.MutedInk;
            }
        }

        private static string DisplaySpeaker(string speaker)
        {
            switch (speaker)
            {
                case "q": return "Q";
                case "protagonist": return "主角";
                case "n": return "N";
                case "b": return "B";
                case "teacher_b": return "B";
                case "student": return "同学";
                default: return speaker;
            }
        }

        private void ChangeFontSize(int delta)
        {
            SetFontSize(_fontSize + delta);
            // A− / A+ are a real preference, not a per-panel convenience: the main-menu settings
            // page and the next scene must read the same size the player just chose.
            GamePreferences.SetDialogueFontSize(_fontSize);
        }

        /// <summary>Applies a validated size from the settings page without writing the file again.</summary>
        public void SetFontSize(int fontSize)
        {
            _fontSize = Mathf.Clamp(fontSize, MinimumFontSize, MaximumFontSize);
            if (_stream != null) _stream.fontSize = _fontSize;
            if (_scroll == null) return;
            MeasureLinePitch();
            ScrollToLastWholeLine();
        }

        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }
    }
}
