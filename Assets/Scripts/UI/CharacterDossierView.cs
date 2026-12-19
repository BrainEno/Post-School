using System;
using System.Collections.Generic;
using PostSchool.Character;
using PostSchool.Ui.Design;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PostSchool.Ui
{
    /// <summary>
    /// The growth dossier, opened with C once the character has been created. It shows the character's
    /// level and experience, the five attributes, and the skills under the selected attribute. The player
    /// can spend confirmed skill points here.
    ///
    /// The view owns no rules. It reads <see cref="CharacterProgression"/> and <see cref="CharacterBuild"/>,
    /// edits only a <see cref="SkillAllocationDraft"/>, and asks the draft to confirm or revert. Closing the
    /// dossier reverts the draft, so an unconfirmed change never reaches the character.
    ///
    /// Layout is anchored to the paper panel, so it scales with the screen rather than with pixels.
    /// Every control has a keyboard path: 1–5 or Tab for attributes, ↑↓ for skills, +/− for levels,
    /// Enter to confirm, Backspace to revert, Esc or C to close.
    /// </summary>
    public sealed class CharacterDossierView : MonoBehaviour
    {
        private static readonly CoreAttribute[] DisplayOrder =
        {
            CoreAttribute.Physique,
            CoreAttribute.Psyche,
            CoreAttribute.Intellect,
            CoreAttribute.Perception,
            CoreAttribute.Imagination,
        };

        /// <summary>Skill rows on screen. Initialize refuses rules that list more skills than this under one attribute.</summary>
        private const int SkillRowCount = 6;

        private const int PipCount = CharacterBuild.AttributeCap;

        private sealed class AttributeTab
        {
            public Button Button;
            public Image Background;
            public Text Label;
            public AttributeSigil Sigil;
        }

        private sealed class SkillRowView
        {
            public GameObject Root;
            public Image NameBackground;
            public Text NameLabel;
            public Image[] Pips;
            public Text Cost;
            public Button Minus;
            public Button Plus;
        }

        private readonly AttributeTab[] _tabs = new AttributeTab[DisplayOrder.Length];
        private readonly SkillRowView[] _rows = new SkillRowView[SkillRowCount];

        private CharacterBuild _build;
        private CharacterProgression _progression;
        private CharacterSheetText _sheetText;
        private Func<bool> _canOpen;
        private Action<bool> _onVisibilityChanged;
        private SkillAllocationDraft _draft;
        private int _attributeIndex;
        private int _skillIndex;

        private Image _overlay;
        private Transform _paper;
        private Text _name;
        private Text _level;
        private Text _experience;
        private Image _experienceFill;
        private Text _points;
        private Text _attributeHeading;
        private Text _attributeVoice;
        private Text _budget;
        private Text _feedback;
        private Text _detailName;
        private Text _detailMeta;
        private Text _detailDescription;
        private Text _detailUsage;
        private Text _detailTags;
        private Text _detailEffect;
        private Text _detailChecks;
        private Button _confirmButton;
        private Button _revertButton;

        private static readonly Color SelectedRowColor = VisualIdentity.Ochre;
        private static readonly Color SelectedTabColor = VisualIdentity.WithAlpha(VisualIdentity.Ochre, 0.92f);

        public bool IsVisible => _overlay != null && _overlay.gameObject.activeSelf;

        /// <summary>The attribute whose skills are listed. Changes with 1–5, Tab, or a click on a tab.</summary>
        public CoreAttribute SelectedAttribute => DisplayOrder[_attributeIndex];

        /// <summary>Builds the dossier, hidden. <paramref name="canOpen"/> decides whether C may open it at this moment.</summary>
        public void Initialize(Transform canvas, CharacterBuild build, CharacterProgression progression,
            CharacterSheetText sheetText, Func<bool> canOpen, Action<bool> onVisibilityChanged)
        {
            if (canvas == null) throw new ArgumentNullException(nameof(canvas));
            _build = build ?? throw new ArgumentNullException(nameof(build));
            _progression = progression ?? throw new ArgumentNullException(nameof(progression));
            _sheetText = sheetText ?? throw new ArgumentNullException(nameof(sheetText));
            _canOpen = canOpen;
            _onVisibilityChanged = onVisibilityChanged;

            foreach (CoreAttribute attribute in DisplayOrder)
            {
                int count = _progression.Rules.SkillsFor(attribute).Count;
                if (count > SkillRowCount)
                {
                    throw new InvalidOperationException(
                        $"{CoreAttributeNames.DisplayName(attribute)} lists {count} skills, but the dossier has {SkillRowCount} rows. Raise SkillRowCount.");
                }
            }

            BuildPanel(canvas);
            _overlay.gameObject.SetActive(false);
        }

        /// <summary>Opens the dossier with a fresh draft, if the scene allows it. Idempotent.</summary>
        public void Open()
        {
            if (_overlay == null) throw new InvalidOperationException("The dossier has not been initialized.");
            if (IsVisible) return;
            if (_canOpen != null && !_canOpen()) return;

            _draft = new SkillAllocationDraft(_progression);
            _overlay.gameObject.SetActive(true);
            SetFeedback("未确认的修改只在本页有效；关闭或撤销会恢复原样。");
            Refresh();
            _onVisibilityChanged?.Invoke(true);
        }

        /// <summary>Closes the dossier and discards any unconfirmed change. Idempotent.</summary>
        public void Close()
        {
            if (!IsVisible) return;

            _draft?.Revert();
            _overlay.gameObject.SetActive(false);
            _onVisibilityChanged?.Invoke(false);
        }

        /// <summary>
        /// Opens the dossier with one attribute already selected. This is the status rail's row
        /// action: the rail is a table of contents, the dossier is the page it points at. Falls back
        /// to a plain <see cref="Open"/> when the attribute is unknown or the scene refuses the page.
        /// </summary>
        public void OpenAttribute(CoreAttribute attribute)
        {
            int index = Array.IndexOf(DisplayOrder, attribute);
            if (index < 0)
            {
                Open();
                return;
            }

            Open();
            if (IsVisible) SelectAttribute(index);
        }

        /// <summary>Re-reads the model after an external change such as a loaded save. The draft is discarded.</summary>
        public void RefreshFromModel()
        {
            if (_overlay == null) return;

            if (IsVisible)
            {
                _draft = new SkillAllocationDraft(_progression);
            }

            Refresh();
        }

        /// <summary>A line in the footer. Pass an empty string to clear it.</summary>
        public void SetFeedback(string message)
        {
            if (_feedback != null) _feedback.text = message ?? string.Empty;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (!IsVisible)
            {
                if (WasPressed(keyboard.cKey)) Open();
                return;
            }

            if (WasPressed(keyboard.escapeKey) || WasPressed(keyboard.cKey))
            {
                Close();
                return;
            }

            if (WasPressed(keyboard.digit1Key)) SelectAttribute(0);
            else if (WasPressed(keyboard.digit2Key)) SelectAttribute(1);
            else if (WasPressed(keyboard.digit3Key)) SelectAttribute(2);
            else if (WasPressed(keyboard.digit4Key)) SelectAttribute(3);
            else if (WasPressed(keyboard.digit5Key)) SelectAttribute(4);

            if (WasPressed(keyboard.tabKey)) SelectAttribute((_attributeIndex + 1) % DisplayOrder.Length);
            if (WasPressed(keyboard.upArrowKey) || WasPressed(keyboard.wKey)) MoveSkillCursor(-1);
            if (WasPressed(keyboard.downArrowKey) || WasPressed(keyboard.sKey)) MoveSkillCursor(1);

            if (WasPressed(keyboard.rightArrowKey) || WasPressed(keyboard.equalsKey) || WasPressed(keyboard.numpadPlusKey) || WasPressed(keyboard.dKey))
            {
                IncreaseSkill(_skillIndex);
            }

            if (WasPressed(keyboard.leftArrowKey) || WasPressed(keyboard.minusKey) || WasPressed(keyboard.numpadMinusKey) || WasPressed(keyboard.aKey))
            {
                DecreaseSkill(_skillIndex);
            }

            if (WasPressed(keyboard.enterKey) || WasPressed(keyboard.numpadEnterKey)) Confirm();
            if (WasPressed(keyboard.backspaceKey)) Revert();
        }

        private static bool WasPressed(UnityEngine.InputSystem.Controls.KeyControl key)
        {
            return key != null && key.wasPressedThisFrame;
        }

        private IReadOnlyList<SkillDefinition> CurrentSkills()
        {
            return _progression.Rules.SkillsFor(DisplayOrder[_attributeIndex]);
        }

        private void SelectAttribute(int index)
        {
            if (index < 0 || index >= DisplayOrder.Length) return;
            if (index == _attributeIndex) return;

            _attributeIndex = index;
            _skillIndex = 0;
            Refresh();
        }

        private void SelectSkill(int index)
        {
            IReadOnlyList<SkillDefinition> skills = CurrentSkills();
            if (index < 0 || index >= skills.Count) return;

            _skillIndex = index;
            Refresh();
        }

        private void MoveSkillCursor(int delta)
        {
            int count = CurrentSkills().Count;
            if (count == 0) return;

            _skillIndex = (_skillIndex + delta + count) % count;
            Refresh();
        }

        private void IncreaseSkill(int index)
        {
            IReadOnlyList<SkillDefinition> skills = CurrentSkills();
            if (index < 0 || index >= skills.Count || _draft == null) return;

            if (!_draft.TryIncrease(skills[index].Id, out string reason))
            {
                SetFeedback(reason);
            }
            else
            {
                SetFeedback(string.Empty);
            }

            Refresh();
        }

        private void DecreaseSkill(int index)
        {
            IReadOnlyList<SkillDefinition> skills = CurrentSkills();
            if (index < 0 || index >= skills.Count || _draft == null) return;

            if (!_draft.TryDecrease(skills[index].Id, out string reason))
            {
                SetFeedback(reason);
            }
            else
            {
                SetFeedback(string.Empty);
            }

            Refresh();
        }

        private void Confirm()
        {
            if (_draft == null) return;

            if (!_draft.HasChanges)
            {
                SetFeedback("没有需要确认的修改。");
                return;
            }

            if (!_draft.TryConfirm(out string error))
            {
                SetFeedback(error);
                Refresh();
                return;
            }

            SetFeedback(CharacterDossierRules.ConfirmedMessage(_progression));
            Refresh();
        }

        private void Revert()
        {
            if (_draft == null) return;

            if (!_draft.HasChanges)
            {
                SetFeedback("没有未确认的修改。");
                return;
            }

            _draft.Revert();
            SetFeedback("已撤销未确认的修改。");
            Refresh();
        }

        private void Refresh()
        {
            if (_draft == null || _overlay == null) return;

            RefreshCharacter();
            RefreshAttributeTabs();
            RefreshSkillColumn();
            RefreshDetail();

            _budget.text = CharacterDossierRules.BudgetLine(_draft);
            _confirmButton.interactable = _draft.HasChanges;
            _revertButton.interactable = _draft.HasChanges;
        }

        private void RefreshCharacter()
        {
            _name.text = _progression.Rules.ProtagonistName;
            _level.text = CharacterDossierRules.LevelLine(_progression);
            _experience.text = CharacterDossierRules.ExperienceLine(_progression);
            _points.text = CharacterDossierRules.PointsLine(_progression);

            float fraction = CharacterDossierRules.ExperienceFraction(_progression);
            _experienceFill.rectTransform.anchorMax = new Vector2(Mathf.Lerp(LeftColumnLeft, LeftColumnRight, fraction), _experienceFill.rectTransform.anchorMax.y);
        }

        private void RefreshAttributeTabs()
        {
            for (int i = 0; i < _tabs.Length; i++)
            {
                CoreAttribute attribute = DisplayOrder[i];
                AttributeTab tab = _tabs[i];
                string voice = _sheetText.For(attribute).voice;
                tab.Label.text = $"{CoreAttributeNames.DisplayName(attribute)}  {_build.GetValue(attribute)}  ·  {voice}";

                bool selected = i == _attributeIndex;
                tab.Background.color = selected ? SelectedTabColor : CharacterSheetPalette.PaperShade;
                tab.Label.color = selected ? CharacterSheetPalette.Paper : CharacterSheetPalette.Ink;

                if (tab.Sigil != null)
                {
                    tab.Sigil.Fill = ClassroomHudRules.LevelFraction(_build.GetValue(attribute));
                    tab.Sigil.FillColor = CharacterSheetPalette.WithAlpha(VisualIdentity.Accent(attribute), 0.9f);
                    // The selected tab flips its type to dark ink; the glyph flips with it, the same
                    // way the label does, so the mark stays legible on the ochre wash.
                    tab.Sigil.OutlineColor = selected
                        ? CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Paper, 0.95f)
                        : CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.9f);
                }
            }

            CoreAttribute current = DisplayOrder[_attributeIndex];
            _attributeHeading.text = $"技能 · {CoreAttributeNames.DisplayName(current)}";
            _attributeVoice.text = _sheetText.For(current).voice;
        }

        private void RefreshSkillColumn()
        {
            IReadOnlyList<SkillDefinition> skills = CurrentSkills();
            for (int i = 0; i < _rows.Length; i++)
            {
                SkillRowView row = _rows[i];
                bool active = i < skills.Count;
                row.Root.SetActive(active);
                if (!active) continue;

                SkillDefinition skill = skills[i];
                int confirmed = _draft.ConfirmedLevel(skill.Id);
                int pending = _draft.PendingLevel(skill.Id);

                row.NameLabel.text = skill.Name;
                row.NameBackground.color = i == _skillIndex ? SelectedRowColor : CharacterSheetPalette.PaperShade;
                // The selected row is the one pale block on the dark form, so its label flips to
                // dark ink the same way the attribute tabs do above.
                row.NameLabel.color = i == _skillIndex ? CharacterSheetPalette.Paper : CharacterSheetPalette.Ink;

                for (int p = 0; p < row.Pips.Length; p++)
                {
                    Image pip = row.Pips[p];
                    pip.gameObject.SetActive(p < skill.MaxLevel);
                    if (p >= skill.MaxLevel) continue;

                    if (p < confirmed) pip.color = CharacterSheetPalette.Ink;
                    else if (p < pending) pip.color = CharacterSheetPalette.Ochre;
                    else pip.color = CharacterSheetPalette.PaperShade;
                }

                row.Cost.text = CharacterDossierRules.NextCostLine(_draft.NextStepCost(skill.Id));
                row.Minus.interactable = _draft.CanDecrease(skill.Id);
                row.Plus.interactable = _draft.CanIncrease(skill.Id);
            }
        }

        private void RefreshDetail()
        {
            IReadOnlyList<SkillDefinition> skills = CurrentSkills();
            if (skills.Count == 0)
            {
                _detailName.text = string.Empty;
                _detailMeta.text = string.Empty;
                _detailDescription.text = string.Empty;
                _detailUsage.text = string.Empty;
                _detailTags.text = string.Empty;
                _detailEffect.text = string.Empty;
                _detailChecks.text = string.Empty;
                return;
            }

            if (_skillIndex >= skills.Count) _skillIndex = 0;
            SkillDefinition skill = skills[_skillIndex];
            int confirmed = _draft.ConfirmedLevel(skill.Id);
            int pending = _draft.PendingLevel(skill.Id);
            string pendingNote = pending > confirmed ? $"，本次 +{pending - confirmed}" : string.Empty;

            _detailName.text = skill.Name;
            _detailMeta.text = $"{CoreAttributeNames.DisplayName(skill.Attribute)} · 已确认 {confirmed} / {skill.MaxLevel}{pendingNote}";
            _detailDescription.text = skill.Description;
            _detailUsage.text = "用途：" + skill.Usage;
            _detailTags.text = CharacterDossierRules.TagsLine(skill);
            _detailEffect.text = CharacterDossierRules.EffectLine(_progression.Rules.Formula, confirmed);
            _detailChecks.text = CharacterDossierRules.ChecksLines(_progression.Rules, skill, _build, _progression);
        }

        // ---- Layout. Coordinates are fractions of the paper panel, not of the screen. ----

        private const float LeftColumnLeft = 0.03f;
        private const float LeftColumnRight = 0.30f;
        private const float MiddleColumnLeft = 0.33f;
        private const float MiddleColumnRight = 0.635f;
        private const float RightColumnLeft = 0.665f;
        private const float RightColumnRight = 0.97f;

        private void BuildPanel(Transform canvas)
        {
            _overlay = SheetWidgets.CreateOverlay(canvas, "Character Dossier Overlay",
                VisualIdentity.WithAlpha(VisualIdentity.Backdrop, 0.72f), Rect.MinMaxRect(0f, 0f, 1f, 1f));
            _overlay.raycastTarget = true;
            DesignWidgets.AddMotion(_overlay.gameObject);

            Image paper = SheetWidgets.CreateOverlay(_overlay.transform, "Dossier Paper", CharacterSheetPalette.Paper, Rect.MinMaxRect(0.05f, 0.05f, 0.95f, 0.95f));
            paper.raycastTarget = true;
            _paper = paper.transform;
            DesignWidgets.AddFrame(_paper, VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.72f), 0.003f);

            BuildHeader();
            BuildCharacterColumn();
            BuildSkillColumn();
            BuildDetailColumn();
            BuildFooter();
        }

        private void BuildHeader()
        {
            SheetWidgets.CreateText(_paper, "Dossier Title", Rect.MinMaxRect(0.03f, 0.905f, 0.62f, 0.975f),
                "角色档案", 34, CharacterSheetPalette.Ink, TextAnchor.MiddleLeft, serif: true);
            SheetWidgets.CreateText(_paper, "Dossier Subtitle", Rect.MinMaxRect(0.03f, 0.868f, 0.84f, 0.905f),
                "POST SCHOOL · 成长记录 · 1–5 / Tab 选属性 · ↑↓ 选技能 · +/− 调整 · Enter 确认 · Backspace 撤销 · Esc 关闭",
                15, CharacterSheetPalette.PencilIndigo);
            SheetWidgets.CreateButton(_paper, "Dossier Close", Rect.MinMaxRect(0.85f, 0.912f, 0.97f, 0.972f),
                "关闭", Close, 18, CharacterSheetPalette.PencilOxblood);
            SheetWidgets.CreateOverlay(_paper, "Header Rule", VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.75f), Rect.MinMaxRect(0.03f, 0.862f, 0.97f, 0.866f));
        }

        private void BuildCharacterColumn()
        {
            _name = SheetWidgets.CreateText(_paper, "Protagonist Name", Rect.MinMaxRect(LeftColumnLeft, 0.79f, LeftColumnRight, 0.855f),
                string.Empty, 26, CharacterSheetPalette.Ink, TextAnchor.MiddleLeft, serif: true);
            _level = SheetWidgets.CreateText(_paper, "Level", Rect.MinMaxRect(LeftColumnLeft, 0.74f, LeftColumnRight, 0.79f),
                string.Empty, 21, CharacterSheetPalette.Ink);
            _experience = SheetWidgets.CreateText(_paper, "Experience", Rect.MinMaxRect(LeftColumnLeft, 0.695f, LeftColumnRight, 0.74f),
                string.Empty, 18, CharacterSheetPalette.Ink);

            SheetWidgets.CreateOverlay(_paper, "Experience Track", CharacterSheetPalette.PaperShade, Rect.MinMaxRect(LeftColumnLeft, 0.672f, LeftColumnRight, 0.688f));
            _experienceFill = SheetWidgets.CreateOverlay(_paper, "Experience Fill", CharacterSheetPalette.PencilOchre, Rect.MinMaxRect(LeftColumnLeft, 0.672f, LeftColumnRight, 0.688f));

            _points = SheetWidgets.CreateText(_paper, "Skill Points", Rect.MinMaxRect(LeftColumnLeft, 0.62f, LeftColumnRight, 0.665f),
                string.Empty, 20, CharacterSheetPalette.PencilOxblood, TextAnchor.MiddleLeft, serif: true);

            for (int i = 0; i < DisplayOrder.Length; i++)
            {
                float top = 0.60f - i * 0.087f;
                Rect rect = Rect.MinMaxRect(LeftColumnLeft, top - 0.075f, LeftColumnRight, top);
                int index = i;
                Button button = SheetWidgets.CreateButton(_paper, "Attribute Tab " + (i + 1), rect, string.Empty,
                    () => SelectAttribute(index), 18, CharacterSheetPalette.PaperShade);
                AttributeTab tab = new AttributeTab
                {
                    Button = button,
                    Background = (Image)button.targetGraphic,
                    Label = button.GetComponentInChildren<Text>(),
                };

                // The shared vessel glyph: same mark as the status rail and the allocation sheet.
                tab.Sigil = AttributeSigil.Create(button.transform, "Attribute Sigil " + (i + 1));
                SheetWidgets.ApplyRect(tab.Sigil.rectTransform,
                    SheetWidgets.Area(0.015f, 0.24f, 0.075f, 0.76f));
                tab.Sigil.Vessel = AttributeSigil.VesselFor(DisplayOrder[i]);
                tab.Sigil.StrokeWidth = 1.8f;
                tab.Sigil.Seed = 23 + i * 5;
                _tabs[i] = tab;
            }
        }

        private void BuildSkillColumn()
        {
            _attributeHeading = SheetWidgets.CreateText(_paper, "Skill Heading", Rect.MinMaxRect(MiddleColumnLeft, 0.79f, MiddleColumnRight, 0.855f),
                string.Empty, 24, CharacterSheetPalette.Ink, TextAnchor.MiddleLeft, serif: true);
            _attributeVoice = SheetWidgets.CreateText(_paper, "Skill Voice", Rect.MinMaxRect(MiddleColumnLeft, 0.735f, MiddleColumnRight, 0.79f),
                string.Empty, 18, CharacterSheetPalette.PencilIndigo);
            SheetWidgets.CreateOverlay(_paper, "Skill Rule", VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.40f), Rect.MinMaxRect(MiddleColumnLeft, 0.729f, MiddleColumnRight, 0.733f));

            for (int i = 0; i < _rows.Length; i++)
            {
                float top = 0.715f - i * 0.09f;
                float bottom = top - 0.08f;
                float centre = (top + bottom) * 0.5f;

                SkillRowView row = new SkillRowView();
                GameObject rowRoot = new GameObject("Skill Row " + (i + 1), typeof(RectTransform));
                rowRoot.transform.SetParent(_paper, false);
                RectTransform rootRect = rowRoot.GetComponent<RectTransform>();
                rootRect.anchorMin = Vector2.zero;
                rootRect.anchorMax = Vector2.one;
                rootRect.offsetMin = Vector2.zero;
                rootRect.offsetMax = Vector2.zero;
                row.Root = rowRoot;

                int index = i;
                Button nameButton = SheetWidgets.CreateButton(rowRoot.transform, "Skill Name " + (i + 1),
                    Rect.MinMaxRect(MiddleColumnLeft, bottom, 0.45f, top), string.Empty,
                    () => SelectSkill(index), 19, CharacterSheetPalette.PencilOxblood);
                row.NameBackground = (Image)nameButton.targetGraphic;
                row.NameLabel = nameButton.GetComponentInChildren<Text>();

                row.Pips = new Image[PipCount];
                for (int p = 0; p < PipCount; p++)
                {
                    float left = 0.458f + p * 0.0125f;
                    row.Pips[p] = SheetWidgets.CreateOverlay(rowRoot.transform, "Pip " + (p + 1),
                        CharacterSheetPalette.PaperShade, Rect.MinMaxRect(left, centre - 0.012f, left + 0.010f, centre + 0.012f));
                }

                row.Cost = SheetWidgets.CreateText(rowRoot.transform, "Cost " + (i + 1),
                    Rect.MinMaxRect(0.527f, bottom, 0.575f, top), string.Empty, 15, CharacterSheetPalette.Ink);
                row.Minus = SheetWidgets.CreateButton(rowRoot.transform, "Minus " + (i + 1),
                    Rect.MinMaxRect(0.578f, bottom + 0.015f, 0.598f, top - 0.015f), "−",
                    () => DecreaseSkill(index), 20, CharacterSheetPalette.PencilIndigo);
                row.Plus = SheetWidgets.CreateButton(rowRoot.transform, "Plus " + (i + 1),
                    Rect.MinMaxRect(0.603f, bottom + 0.015f, 0.623f, top - 0.015f), "+",
                    () => IncreaseSkill(index), 20, CharacterSheetPalette.PencilIndigo);

                _rows[i] = row;
            }
        }

        private void BuildDetailColumn()
        {
            _detailName = SheetWidgets.CreateText(_paper, "Detail Name", Rect.MinMaxRect(RightColumnLeft, 0.79f, RightColumnRight, 0.855f),
                string.Empty, 28, CharacterSheetPalette.Ink, TextAnchor.MiddleLeft, serif: true);
            _detailMeta = SheetWidgets.CreateText(_paper, "Detail Meta", Rect.MinMaxRect(RightColumnLeft, 0.745f, RightColumnRight, 0.79f),
                string.Empty, 16, CharacterSheetPalette.PencilIndigo);
            _detailDescription = SheetWidgets.CreateText(_paper, "Detail Description", Rect.MinMaxRect(RightColumnLeft, 0.655f, RightColumnRight, 0.74f),
                string.Empty, 19, CharacterSheetPalette.Ink);
            _detailUsage = SheetWidgets.CreateText(_paper, "Detail Usage", Rect.MinMaxRect(RightColumnLeft, 0.54f, RightColumnRight, 0.645f),
                string.Empty, 18, CharacterSheetPalette.Ink);
            _detailTags = SheetWidgets.CreateText(_paper, "Detail Tags", Rect.MinMaxRect(RightColumnLeft, 0.505f, RightColumnRight, 0.535f),
                string.Empty, 16, CharacterSheetPalette.PencilOlive);
            _detailEffect = SheetWidgets.CreateText(_paper, "Detail Effect", Rect.MinMaxRect(RightColumnLeft, 0.455f, RightColumnRight, 0.5f),
                string.Empty, 18, CharacterSheetPalette.PencilOxblood);
            _detailChecks = SheetWidgets.CreateText(_paper, "Detail Checks", Rect.MinMaxRect(RightColumnLeft, 0.25f, RightColumnRight, 0.445f),
                string.Empty, 17, CharacterSheetPalette.Ink, TextAnchor.UpperLeft);
            SheetWidgets.CreateText(_paper, "Detail Notice", Rect.MinMaxRect(RightColumnLeft, 0.185f, RightColumnRight, 0.23f),
                "※ 技能说明与检定文字为占位，待作者审定。", 14, VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.7f));
        }

        private void BuildFooter()
        {
            SheetWidgets.CreateOverlay(_paper, "Footer Rule", VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.75f), Rect.MinMaxRect(0.03f, 0.163f, 0.97f, 0.167f));
            _budget = SheetWidgets.CreateText(_paper, "Budget", Rect.MinMaxRect(0.03f, 0.102f, 0.60f, 0.155f),
                string.Empty, 20, CharacterSheetPalette.Ink, TextAnchor.MiddleLeft, serif: true);
            _feedback = SheetWidgets.CreateText(_paper, "Feedback", Rect.MinMaxRect(0.03f, 0.04f, 0.62f, 0.10f),
                string.Empty, 17, CharacterSheetPalette.Oxblood);
            _revertButton = SheetWidgets.CreateButton(_paper, "Revert", Rect.MinMaxRect(0.66f, 0.045f, 0.80f, 0.125f),
                "撤销修改", Revert, 18, CharacterSheetPalette.PencilIndigo);
            _confirmButton = SheetWidgets.CreateButton(_paper, "Confirm", Rect.MinMaxRect(0.82f, 0.045f, 0.97f, 0.125f),
                "确认修改", Confirm, 18, CharacterSheetPalette.PencilOxblood, filled: true);
        }
    }
}
