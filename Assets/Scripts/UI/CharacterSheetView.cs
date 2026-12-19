using System;
using PostSchool.Character;
using PostSchool.Ui.Design;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PostSchool.Ui
{
    /// <summary>
    /// The five-attribute allocation panel, presented as a pasted paper dossier: a printed sheet with
    /// five stat rows on the left (name, value, level word, a pencil rung ladder, decrement/increment controls)
    /// and a reading column on the right (quota ticket, then an editorial card for the selected
    /// attribute).
    ///
    /// Point rules stay in <see cref="CharacterBuild"/>; this class only presents them and asks the
    /// model for permission before every change. The layout borrows Disco Elysium's character-sheet
    /// grammar (stat rows, a right-hand reading column, circled values), not its assets or type.
    /// See docs/CHARACTER_SHEET_UI.md.
    /// </summary>
    public sealed class CharacterSheetView : MonoBehaviour
    {
        private static readonly CoreAttribute[] DisplayOrder =
        {
            CoreAttribute.Physique,
            CoreAttribute.Psyche,
            CoreAttribute.Intellect,
            CoreAttribute.Perception,
            CoreAttribute.Imagination,
        };

        // Left column: the five stat rows live inside this horizontal band of the sheet.
        private const float RowBandLeft = 0.050f;
        private const float RowBandRight = 0.600f;

        private sealed class RowView
        {
            public Image Background;
            public Image AccentBar;
            public Image Focus;
            public Button Hit;
            public AttributeSigil Sigil;
            public SheetGraphic ValueSeal;
            public Text Index;
            public Text Name;
            public Text Value;
            public RectTransform ValueRect;
            public Text Level;
            public SheetGraphic[] Slots;
            public Text[] RungLabels;
            public Button Decrease;
            public Button Increase;
            public float Punch;
        }

        private readonly RowView[] _rows = new RowView[CharacterBuild.AttributeCount];
        private CharacterBuild _build;
        private CharacterSheetText _text;
        private Action _onComplete;
        private Image _overlay;
        private Text _cardTitle;
        private Text _cardVoice;
        private Text _cardNarrative;
        private Text _cardSkills;
        private Text _cardNotes;
        private Text _budgetDetail;
        private Text _feedback;
        private Text _remainingNumerals;
        private Button _confirmButton;
        private Button _resetButton;
        private Button _closeButton;
        private int _selected;
        private bool _interactive;

        public bool IsVisible => _overlay != null && _overlay.gameObject.activeSelf;

        public CoreAttribute SelectedAttribute => DisplayOrder[_selected];

        /// <summary>Builds the sheet. <paramref name="build"/> stays the single owner of the point budget.</summary>
        public void Initialize(Transform canvas, CharacterBuild build, CharacterSheetText text, Action onComplete)
        {
            if (canvas == null) throw new ArgumentNullException(nameof(canvas));
            _build = build ?? throw new ArgumentNullException(nameof(build));
            _text = text ?? throw new ArgumentNullException(nameof(text));
            _onComplete = onComplete ?? throw new ArgumentNullException(nameof(onComplete));

            if (!_text.Validate(out string textError))
            {
                throw new InvalidOperationException($"Character sheet text cannot be shown: {textError}");
            }

            if (!_build.IsValid(out string buildError))
            {
                throw new InvalidOperationException($"Character build is not in a showable state: {buildError}");
            }

            BuildOverlay(canvas);
            Transform sheet = BuildSheet();
            BuildHeader(sheet);
            BuildQuotaTicket(sheet);
            for (int i = 0; i < _rows.Length; i++)
            {
                _rows[i] = BuildRow(sheet, i);
            }

            BuildSignatureBlock(sheet);
            BuildDescriptionCard(sheet);
            BuildFooter(sheet);
            _interactive = true;
            Refresh();
            SetVisible(true);
            // Start with a real focused row so the first keyboard press has a visible target and the
            // sheet never looks like a static picture before the pointer touches it.
            Select(0);
        }

        public void SetVisible(bool visible)
        {
            if (_overlay == null) return;
            _overlay.gameObject.SetActive(visible);
        }

        /// <summary>
        /// Re-reads the model after an external change (for example loading a save from the scene).
        /// Selection and interaction state are preserved so the sheet does not jump while open.
        /// </summary>
        public void RefreshFromModel()
        {
            if (_rows[0] == null) return;
            Refresh();
        }

        /// <summary>
        /// Short status note in the sheet footer, used by the scene for save/load results. Passing an
        /// empty string clears it. This is the sheet's equivalent of the old debug panel's feedback line.
        /// </summary>
        public void SetFeedback(string message)
        {
            if (_feedback != null) _feedback.text = SheetWidgets.SpaceOut(message ?? string.Empty);
        }

        /// <summary>Locks the sheet while it applies the build so a second Enter cannot double-apply.</summary>
        public void SetInteractive(bool interactive)
        {
            _interactive = interactive;
            if (interactive)
            {
                Refresh();
                return;
            }

            for (int i = 0; i < _rows.Length; i++)
            {
                if (_rows[i]?.Decrease != null) _rows[i].Decrease.interactable = false;
                if (_rows[i]?.Increase != null) _rows[i].Increase.interactable = false;
            }

            if (_confirmButton != null) _confirmButton.interactable = false;
            if (_resetButton != null) _resetButton.interactable = false;
        }

        private void BuildOverlay(Transform canvas)
        {
            GameObject overlayObject = new GameObject("Character Sheet Overlay", typeof(RectTransform), typeof(Image));
            overlayObject.transform.SetParent(canvas, false);
            RectTransform rect = overlayObject.GetComponent<RectTransform>();
            SheetWidgets.ApplyRect(rect, SheetWidgets.Area(0f, 0f, 1f, 1f));
            rect.SetAsLastSibling();

            _overlay = overlayObject.GetComponent<Image>();
            _overlay.color = CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Backdrop, 0.97f);
            _overlay.raycastTarget = true;
            DesignWidgets.AddMotion(_overlay.gameObject);

            // Two taped fragments behind the sheet: collage depth without any imported texture.
            Image fragment = SheetWidgets.CreateOverlay(_overlay.transform, "Backdrop Fragment A",
                CharacterSheetPalette.WithAlpha(CharacterSheetPalette.PaperShade, 0.10f),
                SheetWidgets.Area(0.03f, 0.62f, 0.16f, 0.72f));
            SheetWidgets.Tilt(fragment.rectTransform, 4.5f);

            Image fragmentB = SheetWidgets.CreateOverlay(_overlay.transform, "Backdrop Fragment B",
                CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Oxblood, 0.16f),
                SheetWidgets.Area(0.86f, 0.08f, 0.97f, 0.14f));
            SheetWidgets.Tilt(fragmentB.rectTransform, -6f);
        }

        private Transform BuildSheet()
        {
            Image underSheet = SheetWidgets.CreateOverlay(_overlay.transform, "Under Sheet",
                CharacterSheetPalette.WithAlpha(CharacterSheetPalette.PaperShade, 0.5f),
                SheetWidgets.Area(0.068f, 0.062f, 0.938f, 0.962f));
            SheetWidgets.Tilt(underSheet.rectTransform, 1.6f);

            SheetGraphic sheet = SheetWidgets.CreateSheet(_overlay.transform, "Character Sheet Paper",
                SheetGraphic.Kind.Paper, SheetWidgets.Area(0.055f, 0.045f, 0.945f, 0.955f));
            sheet.PaperColor = CharacterSheetPalette.Paper;
            sheet.InkColor = CharacterSheetPalette.Ink;
            sheet.Seed = 5;
            SheetWidgets.Tilt(sheet.rectTransform, -1.0f);
            DesignWidgets.AddFrame(sheet.transform,
                VisualIdentity.WithAlpha(VisualIdentity.Ink, 0.42f), 0.0025f);

            SheetGraphic tapeTop = SheetWidgets.CreateSheet(sheet.transform, "Tape Top",
                SheetGraphic.Kind.Tape, SheetWidgets.Area(0.30f, 0.985f, 0.44f, 0.998f));
            tapeTop.PaperColor = CharacterSheetPalette.Tape;
            tapeTop.InkColor = CharacterSheetPalette.Ink;
            SheetWidgets.Tilt(tapeTop.rectTransform, -2.4f);

            SheetGraphic tapeRight = SheetWidgets.CreateSheet(sheet.transform, "Tape Right",
                SheetGraphic.Kind.Tape, SheetWidgets.Area(0.958f, 0.55f, 0.988f, 0.66f));
            tapeRight.PaperColor = CharacterSheetPalette.Tape;
            tapeRight.InkColor = CharacterSheetPalette.Ink;
            SheetWidgets.Tilt(tapeRight.rectTransform, 5f);

            // Index tabs on the right edge, one per attribute: the dossier's thumb index.
            for (int i = 0; i < CharacterBuild.AttributeCount; i++)
            {
                float top = 0.79f - i * 0.052f;
                SheetGraphic tab = SheetWidgets.CreateSheet(sheet.transform, "Index Tab " + i,
                    SheetGraphic.Kind.IndexTab, SheetWidgets.Area(0.965f, top - 0.044f, 0.998f, top));
                tab.PaperColor = CharacterSheetPalette.WithAlpha(CharacterSheetPalette.PaperShade, 0.9f);
                tab.InkColor = CharacterSheetPalette.Ink;
                tab.AccentColor = AccentFor(DisplayOrder[i]);
            }

            return sheet.transform;
        }

        private void BuildHeader(Transform sheet)
        {
            SheetWidgets.CreateText(sheet, "Sheet Header", SheetWidgets.Area(0.050f, 0.895f, 0.52f, 0.972f),
                _text.header, 42, CharacterSheetPalette.Ink, TextAnchor.MiddleLeft, serif: true);

            SheetWidgets.CreateLabel(sheet, "Sheet Subheader", SheetWidgets.Area(0.052f, 0.855f, 0.60f, 0.897f),
                _text.subheader, 11, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.6f));

            SheetGraphic headerRule = SheetWidgets.CreateSheet(sheet, "Header Rule", SheetGraphic.Kind.Rule,
                SheetWidgets.Area(0.048f, 0.843f, 0.952f, 0.847f));
            headerRule.AccentColor = CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ochre, 0.75f);
            headerRule.StrokeWidth = 2.4f;
            headerRule.Seed = 11;

            Text instruction = SheetWidgets.CreateText(sheet, "Sheet Instruction",
                SheetWidgets.Area(0.050f, 0.775f, 0.595f, 0.838f), _text.instruction, 16,
                CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.8f), TextAnchor.UpperLeft, serif: true);
            instruction.lineSpacing = 1.2f;

            SheetWidgets.CreateLabel(sheet, "Sheet Column Label", SheetWidgets.Area(0.615f, 0.908f, 0.945f, 0.946f),
                "读数区 · 未分配", 11, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.45f), TextAnchor.MiddleRight);
        }

        /// <summary>The quota ticket: the seven unspent points, as a pasted-on tally slip.</summary>
        private void BuildQuotaTicket(Transform sheet)
        {
            Image shadow = SheetWidgets.CreateOverlay(sheet, "Quota Ticket Shadow",
                CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.14f),
                SheetWidgets.Area(0.622f, 0.788f, 0.952f, 0.900f));
            SheetWidgets.Tilt(shadow.rectTransform, 2.2f);

            Image ticket = SheetWidgets.CreateOverlay(sheet, "Quota Ticket",
                CharacterSheetPalette.PaperLift, SheetWidgets.Area(0.618f, 0.794f, 0.948f, 0.904f));
            SheetWidgets.Tilt(ticket.rectTransform, 1.4f);

            SheetGraphic grain = SheetWidgets.CreateSheet(ticket.transform, "Quota Ticket Grain",
                SheetGraphic.Kind.Paper, SheetWidgets.Area(0f, 0f, 1f, 1f));
            grain.PaperColor = CharacterSheetPalette.WithAlpha(CharacterSheetPalette.PaperLift, 0f);
            grain.InkColor = CharacterSheetPalette.Ink;
            grain.Seed = 27;

            SheetGraphic tape = SheetWidgets.CreateSheet(ticket.transform, "Quota Tape",
                SheetGraphic.Kind.Tape, SheetWidgets.Area(0.36f, 0.76f, 0.62f, 0.99f));
            tape.PaperColor = CharacterSheetPalette.Tape;
            tape.InkColor = CharacterSheetPalette.Ink;
            SheetWidgets.Tilt(tape.rectTransform, -3.5f);

            SheetWidgets.CreateLabel(ticket.transform, "Quota Label", SheetWidgets.Area(0.06f, 0.70f, 0.55f, 0.94f),
                _text.budgetLabel, 11, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.7f));

            _remainingNumerals = SheetWidgets.CreateText(ticket.transform, "Quota Value",
                SheetWidgets.Area(0.05f, 0.10f, 0.40f, 0.70f), CharacterBuild.FreePoints.ToString(), 40,
                CharacterSheetPalette.Ochre, TextAnchor.MiddleLeft, serif: true);

            SheetWidgets.CreateText(ticket.transform, "Quota Scale", SheetWidgets.Area(0.40f, 0.16f, 0.94f, 0.50f),
                "/ " + CharacterBuild.FreePoints + "　基础 1 · 上限 " + CharacterBuild.AttributeCap, 12,
                CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.6f), TextAnchor.MiddleLeft, serif: true);
        }

        private RowView BuildRow(Transform sheet, int index)
        {
            CoreAttribute attribute = DisplayOrder[index];
            AttributeSheetText entry = _text.For(attribute);
            Color accent = AccentFor(attribute);

            float height = 0.0765f;
            float gap = 0.0075f;
            float top = 0.762f - index * (height + gap);
            Rect rowRect = SheetWidgets.Area(RowBandLeft, top - height, RowBandRight, top);

            RowView row = new RowView();

            row.Background = SheetWidgets.CreateOverlay(sheet, "Row Paper " + attribute,
                index % 2 == 0
                    ? CharacterSheetPalette.WithAlpha(CharacterSheetPalette.PaperShade, 0.32f)
                    : CharacterSheetPalette.WithAlpha(CharacterSheetPalette.PaperLift, 0.30f),
                rowRect);

            // Whole-row hit area for selection, added right after the paper so text stays on top.
            Image hit = SheetWidgets.CreateHitArea(sheet, "Select " + attribute, rowRect, () => Select(index));
            hit.transform.SetSiblingIndex(row.Background.transform.GetSiblingIndex() + 1);
            row.Hit = hit.GetComponent<Button>();

            // The selected row gets a real ochre wash, not just a slightly different paper value.
            // It sits under the printed type so the numbers and labels stay readable.
            row.Focus = SheetWidgets.CreateOverlay(sheet, "Row Focus " + attribute,
                CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ochre, 0.11f), rowRect);
            row.Focus.gameObject.SetActive(false);

            row.AccentBar = SheetWidgets.CreateOverlay(sheet, "Row Accent " + attribute,
                CharacterSheetPalette.WithAlpha(accent, 0.5f),
                SheetWidgets.Area(rowRect.xMin + 0.0035f, rowRect.yMin + 0.008f, rowRect.xMin + 0.0095f, rowRect.yMax - 0.008f));

            row.Index = SheetWidgets.CreateLabel(sheet, "Row Index " + attribute,
                SheetWidgets.Area(rowRect.xMin + 0.013f, rowRect.yMin, rowRect.xMin + 0.042f, rowRect.yMax),
                (index + 1).ToString("00"), 12, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.42f));

            // The same vessel glyph the status rail and the dossier wear, so one mark means one
            // attribute on every screen. Its ink level is the value; its pencil colour is its identity.
            row.Sigil = AttributeSigil.Create(sheet, "Attribute Sigil " + attribute);
            SheetWidgets.ApplyRect(row.Sigil.rectTransform,
                SheetWidgets.Area(rowRect.xMin + 0.046f, rowRect.yMin + 0.014f,
                    rowRect.xMin + 0.080f, rowRect.yMax - 0.014f));
            row.Sigil.Vessel = AttributeSigil.VesselFor(attribute);
            row.Sigil.OutlineColor = CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.85f);
            row.Sigil.FillColor = CharacterSheetPalette.WithAlpha(accent, 0.8f);
            row.Sigil.StrokeWidth = 2f;
            row.Sigil.Seed = 91 + index * 11;

            row.Name = SheetWidgets.CreateText(sheet, "Row Name " + attribute,
                SheetWidgets.Area(rowRect.xMin + 0.084f, rowRect.yMin, rowRect.xMin + 0.150f, rowRect.yMax),
                CoreAttributeNames.DisplayName(attribute), 28, CharacterSheetPalette.Ink, TextAnchor.MiddleLeft, serif: true);

            row.ValueSeal = SheetWidgets.CreateSheet(sheet, "Value Seal " + attribute,
                SheetGraphic.Kind.PencilRing,
                SheetWidgets.Area(rowRect.xMin + 0.149f, rowRect.yMin + 0.006f,
                    rowRect.xMin + 0.199f, rowRect.yMax - 0.006f));
            row.ValueSeal.PaperColor = CharacterSheetPalette.Paper;
            row.ValueSeal.InkColor = CharacterSheetPalette.Ink;
            row.ValueSeal.AccentColor = accent;
            row.ValueSeal.StrokeWidth = 1.8f;
            row.ValueSeal.Seed = 71 + index * 13;

            row.Value = SheetWidgets.CreateText(sheet, "Row Value " + attribute,
                SheetWidgets.Area(rowRect.xMin + 0.152f, rowRect.yMin + 0.003f, rowRect.xMin + 0.196f, rowRect.yMax - 0.003f),
                "1", 38, CharacterSheetPalette.Ochre, TextAnchor.MiddleCenter, serif: true);
            row.ValueRect = row.Value.rectTransform;

            row.Level = SheetWidgets.CreateLabel(sheet, "Row Level " + attribute,
                SheetWidgets.Area(rowRect.xMin + 0.198f, rowRect.yMin + 0.020f, rowRect.xMin + 0.252f, rowRect.yMax - 0.020f),
                "基础", 10, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.55f));

            row.Slots = new SheetGraphic[CharacterSheetRules.SlotCount];
            row.RungLabels = new Text[CharacterSheetRules.SlotCount];
            float slotWidth = 0.0265f;
            float step = 0.0405f;
            float slotLeft = rowRect.xMin + 0.262f;
            float slotTop = rowRect.yMax - 0.008f;
            float slotBottom = rowRect.yMin + 0.026f;
            for (int slot = 0; slot < CharacterSheetRules.SlotCount; slot++)
            {
                float left = slotLeft + slot * step;
                SheetGraphic ring = SheetWidgets.CreateSheet(sheet, "Rung " + attribute + " " + slot,
                    SheetGraphic.Kind.PencilRing, SheetWidgets.Area(left, slotBottom, left + slotWidth, slotTop));
                ring.StrokeWidth = 2.2f;
                ring.PaperColor = CharacterSheetPalette.Paper;
                ring.InkColor = CharacterSheetPalette.Ink;
                ring.Seed = index * 17 + slot * 5 + 1;
                row.Slots[slot] = ring;

                row.RungLabels[slot] = SheetWidgets.CreateText(sheet,
                    "Rung Mark " + attribute + " " + slot,
                    SheetWidgets.Area(left - 0.004f, rowRect.yMin, left + slotWidth + 0.004f, slotBottom - 0.001f),
                    slot < entry.rungs.Length ? entry.rungs[slot] : string.Empty,
                    10, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.45f), TextAnchor.MiddleCenter);
            }

            // Both controls are deliberately large: a 0.045-wide printed button with a hard frame
            // reads as clickable at 1280 x 720, and the disabled decrement still shows its outline.
            float decreaseLeft = rowRect.xMin + 0.452f;
            row.Decrease = SheetWidgets.CreateButton(sheet, "Deallocate " + attribute,
                SheetWidgets.Area(decreaseLeft, rowRect.yMin + 0.012f, decreaseLeft + 0.045f, rowRect.yMax - 0.012f),
                "−", () => Deallocate(index), 26, CharacterSheetPalette.PencilIndigo);
            row.Decrease.transform.SetAsLastSibling();

            float increaseLeft = rowRect.xMin + 0.507f;
            row.Increase = SheetWidgets.CreateButton(sheet, "Allocate " + attribute,
                SheetWidgets.Area(increaseLeft, rowRect.yMin + 0.012f, increaseLeft + 0.045f, rowRect.yMax - 0.012f),
                "＋", () => Allocate(index), 26, accent);
            row.Increase.transform.SetAsLastSibling();

            // Row rule, drawn last so it sits under the text but above the paper.
            SheetGraphic rule = SheetWidgets.CreateSheet(sheet, "Row Rule " + attribute, SheetGraphic.Kind.Rule,
                SheetWidgets.Area(rowRect.xMin + 0.010f, rowRect.yMin + 0.001f, rowRect.xMax - 0.008f, rowRect.yMin + 0.005f));
            rule.AccentColor = CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.22f);
            rule.StrokeWidth = 1.2f;
            rule.Seed = 30 + index;

            return row;
        }

        private void BuildSignatureBlock(Transform sheet)
        {
            // Lower-left of the sheet stays mostly empty paper, like a form waiting to be signed.
            SheetGraphic thumbprint = SheetWidgets.CreateSheet(sheet, "Thumbprint",
                SheetGraphic.Kind.Thumbprint, SheetWidgets.Area(0.062f, 0.128f, 0.140f, 0.235f));
            thumbprint.InkColor = CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Oxblood, 0.85f);
            thumbprint.StrokeWidth = 1.8f;
            thumbprint.Seed = 4;
            SheetWidgets.Tilt(thumbprint.rectTransform, -4f);

            SheetGraphic signatureRule = SheetWidgets.CreateSheet(sheet, "Signature Rule", SheetGraphic.Kind.Rule,
                SheetWidgets.Area(0.165f, 0.135f, 0.560f, 0.140f));
            signatureRule.AccentColor = CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.55f);
            signatureRule.StrokeWidth = 1.6f;
            signatureRule.Seed = 17;

            SheetWidgets.CreateLabel(sheet, "Signature Label", SheetWidgets.Area(0.165f, 0.100f, 0.560f, 0.133f),
                "签名 · 本人 · 未到校", 11, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.45f));

            SheetWidgets.CreateText(sheet, "Draft Notice", SheetWidgets.Area(0.050f, 0.048f, 0.560f, 0.095f),
                _text.draftNotice, 11, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.45f),
                TextAnchor.UpperLeft);

            // A quartet ornament, echoing the four-part structure of each attribute's ladder.
            SheetGraphic quartet = SheetWidgets.CreateSheet(sheet, "Quartet Ornament",
                SheetGraphic.Kind.QuartetRing, SheetWidgets.Area(0.500f, 0.150f, 0.578f, 0.290f));
            quartet.AccentColor = CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ochre, 0.55f);
            quartet.StrokeWidth = 1.8f;
        }

        private void BuildDescriptionCard(Transform sheet)
        {
            Image shadow = SheetWidgets.CreateOverlay(sheet, "Card Shadow",
                CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.12f),
                SheetWidgets.Area(0.622f, 0.318f, 0.952f, 0.786f));
            SheetWidgets.Tilt(shadow.rectTransform, -1.2f);

            Image card = SheetWidgets.CreateOverlay(sheet, "Description Card", CharacterSheetPalette.PaperLift,
                SheetWidgets.Area(0.618f, 0.322f, 0.948f, 0.790f));
            SheetWidgets.Tilt(card.rectTransform, -0.7f);

            SheetGraphic rules = SheetWidgets.CreateSheet(card.transform, "Card Rules",
                SheetGraphic.Kind.RuledCard, SheetWidgets.Area(0f, 0f, 1f, 1f));
            rules.PaperColor = CharacterSheetPalette.WithAlpha(CharacterSheetPalette.PaperLift, 0f);
            rules.InkColor = CharacterSheetPalette.Ink;
            rules.AccentColor = CharacterSheetPalette.Oxblood;
            rules.RuleSpacing = 15f;
            rules.Seed = 12;

            SheetGraphic tape = SheetWidgets.CreateSheet(card.transform, "Card Tape",
                SheetGraphic.Kind.Tape, SheetWidgets.Area(0.05f, 0.93f, 0.19f, 0.99f));
            tape.PaperColor = CharacterSheetPalette.Tape;
            tape.InkColor = CharacterSheetPalette.Ink;
            SheetWidgets.Tilt(tape.rectTransform, 7f);

            _cardTitle = SheetWidgets.CreateText(card.transform, "Card Title", SheetWidgets.Area(0.090f, 0.845f, 0.55f, 0.955f),
                string.Empty, 26, CharacterSheetPalette.Ink, TextAnchor.MiddleLeft, serif: true);

            _cardVoice = SheetWidgets.CreateText(card.transform, "Card Voice", SheetWidgets.Area(0.090f, 0.755f, 0.95f, 0.845f),
                string.Empty, 15, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.6f),
                TextAnchor.MiddleLeft, serif: true);

            _cardNarrative = SheetWidgets.CreateText(card.transform, "Card Narrative", SheetWidgets.Area(0.090f, 0.40f, 0.95f, 0.74f),
                string.Empty, 17, CharacterSheetPalette.Ink, TextAnchor.UpperLeft, serif: true);
            _cardNarrative.lineSpacing = 1.3f;

            _cardSkills = SheetWidgets.CreateText(card.transform, "Card Skills", SheetWidgets.Area(0.090f, 0.275f, 0.95f, 0.39f),
                string.Empty, 12, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.62f), TextAnchor.UpperLeft);

            _cardNotes = SheetWidgets.CreateText(card.transform, "Card Notes", SheetWidgets.Area(0.090f, 0.035f, 0.95f, 0.255f),
                string.Empty, 11, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.5f), TextAnchor.UpperLeft);
            _cardNotes.lineSpacing = 1.25f;
        }

        private void BuildFooter(Transform sheet)
        {
            // Bottom-right column, stacked bottom-to-top so nothing overlaps:
            // Feedback -> Catalogue note -> Catalogue label -> Close -> Reset/Confirm -> Budget Detail
            _feedback = SheetWidgets.CreateText(sheet, "Status Note", SheetWidgets.Area(0.618f, 0.045f, 0.948f, 0.075f),
                string.Empty, 11, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Oxblood, 0.9f),
                TextAnchor.MiddleLeft);

            SheetWidgets.CreateText(sheet, "Catalogue Note", SheetWidgets.Area(0.618f, 0.090f, 0.948f, 0.125f),
                _text.catalogueNote, 10, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.4f),
                TextAnchor.UpperLeft);

            SheetWidgets.CreateLabel(sheet, "Catalogue", SheetWidgets.Area(0.618f, 0.135f, 0.948f, 0.165f),
                _text.catalogueLabel, 11, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.42f), TextAnchor.MiddleRight);

            _closeButton = SheetWidgets.CreateButton(sheet, "Close Sheet", SheetWidgets.Area(0.618f, 0.170f, 0.948f, 0.205f),
                _text.closeLabel ?? "合上档案", Close, 13, CharacterSheetPalette.Ink);

            _resetButton = SheetWidgets.CreateButton(sheet, "Reset Sheet", SheetWidgets.Area(0.618f, 0.210f, 0.772f, 0.264f),
                _text.resetLabel, ResetBuild, 13, CharacterSheetPalette.Ink);

            _confirmButton = SheetWidgets.CreateButton(sheet, "Confirm Sheet", SheetWidgets.Area(0.782f, 0.210f, 0.948f, 0.264f),
                _text.confirmLabel, Confirm, 16, CharacterSheetPalette.Ochre, filled: true);

            _budgetDetail = SheetWidgets.CreateLabel(sheet, "Budget Detail", SheetWidgets.Area(0.618f, 0.272f, 0.948f, 0.312f),
                string.Empty, 11, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.55f));

            // The control legend is part of the interface, not a tooltip: keyboard players must be
            // able to discover the real shortcuts without leaving the sheet.
            SheetWidgets.CreateLabel(sheet, "Keyboard Legend",
                SheetWidgets.Area(0.050f, 0.012f, 0.560f, 0.044f),
                "1–5 选择 · Tab 切换 · ＋/− 调整 · Enter 确认 · R 重置 · Esc 合上",
                11, CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.5f));
        }

        private void Allocate(int index)
        {
            if (!_interactive) return;

            CoreAttribute attribute = DisplayOrder[index];
            if (!_build.TryAdjust(attribute, 1))
            {
                // The model refused: report which rule stopped it instead of pretending the point landed.
                string reason = CharacterSheetRules.IsAtCap(_build.GetValue(attribute))
                    ? $"{CoreAttributeNames.DisplayName(attribute)} 已达到暂定上限 {CharacterBuild.AttributeCap}。"
                    : "没有剩余点数可以分配。";
                Debug.LogWarning("Character sheet could not allocate a point: " + reason, this);
                _budgetDetail.text = SheetWidgets.SpaceOut(reason);
                return;
            }

            _rows[index].Punch = 1f;
            _selected = index;
            Refresh();
        }

        private void Deallocate(int index)
        {
            if (!_interactive) return;

            CoreAttribute attribute = DisplayOrder[index];
            if (!_build.TryAdjust(attribute, -1))
            {
                string reason = $"{CoreAttributeNames.DisplayName(attribute)} 已处于基础值 {CharacterBuild.BaseValue}，不能继续减点。";
                _budgetDetail.text = SheetWidgets.SpaceOut(reason);
                return;
            }

            _rows[index].Punch = 1f;
            _selected = index;
            Refresh();
        }

        private void Select(int index)
        {
            if (index < 0 || index >= _rows.Length) return;
            _selected = index;
            Refresh();
            if (EventSystem.current != null && _rows[index] != null && _rows[index].Hit != null)
            {
                EventSystem.current.SetSelectedGameObject(_rows[index].Hit.gameObject);
            }
        }

        private void ResetBuild()
        {
            if (!_interactive) return;
            _build.Reset();
            Refresh();
        }

        public void Confirm()
        {
            if (!_interactive) return;

            if (!_build.IsComplete)
            {
                Debug.LogWarning("Character sheet cannot start: allocate all seven free points first.", this);
                return;
            }

            if (!_build.IsValid(out string validationError))
            {
                Debug.LogWarning("Character sheet cannot start: " + validationError, this);
                return;
            }

            SetInteractive(false);
            _onComplete.Invoke();
            SetVisible(false);
        }

        /// <summary>Closes the sheet without completing the build. Used when reopening mid-play.</summary>
        public void Close()
        {
            if (!_interactive) return;
            SetVisible(false);
        }

        private void Refresh()
        {
            if (_build == null) return;

            for (int i = 0; i < _rows.Length; i++)
            {
                RefreshRow(i);
            }

            RefreshBudget();
            RefreshCard();
        }

        private void RefreshRow(int index)
        {
            RowView row = _rows[index];
            CoreAttribute attribute = DisplayOrder[index];
            int value = _build.GetValue(attribute);
            int remaining = _build.RemainingPoints;
            bool selected = index == _selected;
            Color accent = AccentFor(attribute);

            row.Value.text = value.ToString();
            row.Level.text = SheetWidgets.SpaceOut(CharacterSheetRules.DescribeLevel(value));

            if (row.Sigil != null)
            {
                row.Sigil.Fill = ClassroomHudRules.LevelFraction(value);
                row.Sigil.FillColor = CharacterSheetPalette.WithAlpha(accent, selected ? 0.95f : 0.75f);
                row.Sigil.OutlineColor = CharacterSheetPalette.WithAlpha(
                    CharacterSheetPalette.Ink, selected ? 0.95f : 0.8f);
            }

            row.Background.color = selected
                ? CharacterSheetPalette.WithAlpha(CharacterSheetPalette.PaperLift, 0.92f)
                : index % 2 == 0
                    ? CharacterSheetPalette.WithAlpha(CharacterSheetPalette.PaperShade, 0.32f)
                    : CharacterSheetPalette.WithAlpha(CharacterSheetPalette.PaperLift, 0.30f);
            if (row.Focus != null) row.Focus.gameObject.SetActive(selected);

            row.AccentBar.color = CharacterSheetPalette.WithAlpha(accent, selected ? 0.95f : 0.5f);
            if (row.ValueSeal != null)
            {
                row.ValueSeal.AccentColor = CharacterSheetPalette.WithAlpha(accent, selected ? 0.95f : 0.68f);
                row.ValueSeal.StrokeWidth = selected ? 2.6f : 1.8f;
            }

            row.Name.color = selected
                ? CharacterSheetPalette.Ink
                : CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.84f);
            row.Index.text = SheetWidgets.SpaceOut((index + 1).ToString("00"));

            for (int slot = 0; slot < row.Slots.Length; slot++)
            {
                bool filled = CharacterSheetRules.IsFilled(slot, value);
                bool preview = CharacterSheetRules.IsPreviewSlot(slot, value, remaining);
                SheetGraphic ring = row.Slots[slot];

                if (filled)
                {
                    ring.AccentColor = accent;
                    ring.StrokeWidth = 2.8f;
                }
                else if (preview)
                {
                    ring.AccentColor = CharacterSheetPalette.WithAlpha(
                        selected ? CharacterSheetPalette.Ochre : CharacterSheetPalette.Ink,
                        selected ? 0.55f : 0.22f);
                    ring.StrokeWidth = 2.0f;
                }
                else
                {
                    ring.AccentColor = CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.16f);
                    ring.StrokeWidth = 1.4f;
                }

                row.RungLabels[slot].color = filled
                    ? CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.8f)
                    : CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ink, 0.38f);
            }

            row.Decrease.interactable = _interactive && value > CharacterBuild.BaseValue;
            row.Increase.interactable = _interactive && CharacterSheetRules.CanAllocate(value, remaining);
            row.Decrease.GetComponent<Image>().color = CharacterSheetPalette.WithAlpha(
                CharacterSheetPalette.PencilIndigo, value > CharacterBuild.BaseValue ? 0.85f : 0.28f);
            row.Increase.GetComponent<Image>().color = CharacterSheetPalette.WithAlpha(accent, 0.85f);
        }

        private void RefreshBudget()
        {
            int remaining = _build.RemainingPoints;
            _remainingNumerals.text = Mathf.Max(0, remaining).ToString();
            _remainingNumerals.color = remaining > 0
                ? CharacterSheetPalette.Ink
                : CharacterSheetPalette.WithAlpha(CharacterSheetPalette.Ochre, 0.92f);

            _budgetDetail.text = SheetWidgets.SpaceOut(
                $"{CharacterSheetRules.DescribeBudget(_build)}　总 {_build.Total} / {CharacterBuild.StartingTotal}");

            _confirmButton.interactable = _interactive && _build.IsComplete && _build.IsValid(out _);
            _resetButton.interactable = _interactive;
        }

        private void RefreshCard()
        {
            CoreAttribute attribute = DisplayOrder[_selected];
            AttributeSheetText entry = _text.For(attribute);
            Color accent = AccentFor(attribute);

            _cardTitle.text = CoreAttributeNames.DisplayName(attribute);
            _cardTitle.color = CharacterSheetPalette.WithAlpha(accent, 0.95f);
            _cardVoice.text = SheetWidgets.SpaceOut("「" + entry.voice + "」");

            _cardNarrative.text = SheetWidgets.SpaceOut(entry.narrative);

            _cardSkills.text = SheetWidgets.SpaceOut(_text.skillLabel + " · " + entry.skills);

            // Deterministic threshold preview instead of implying a dice roll.
            int value = _build.GetValue(attribute);
            string threshold = value >= CharacterBuild.AttributeCap
                ? $"{_text.thresholdLabel} · 已达暂定上限 {CharacterBuild.AttributeCap}"
                : $"{_text.thresholdLabel} · {CharacterSheetRules.DescribeThreshold(attribute, AttributeCheckResolver.Resolve(_build, attribute, value + 1))}";

            string notes = SheetWidgets.SpaceOut(threshold);
            if (!string.IsNullOrWhiteSpace(entry.lowNote) || !string.IsNullOrWhiteSpace(entry.highNote))
            {
                notes += "\n" + SheetWidgets.SpaceOut("低 · " + entry.lowNote + "　高 · " + entry.highNote);
            }

            _cardNotes.text = notes;
        }

        private static Color AccentFor(CoreAttribute attribute)
        {
            return VisualIdentity.Accent(attribute);
        }

        private void Update()
        {
            if (!IsVisible) return;

            AnimateAllocation();

            if (!_interactive) return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (WasPressed(keyboard.digit1Key)) Select(0);
            else if (WasPressed(keyboard.digit2Key)) Select(1);
            else if (WasPressed(keyboard.digit3Key)) Select(2);
            else if (WasPressed(keyboard.digit4Key)) Select(3);
            else if (WasPressed(keyboard.digit5Key)) Select(4);

            if (WasPressed(keyboard.tabKey)) Select((_selected + 1) % _rows.Length);
            if (WasPressed(keyboard.equalsKey) || WasPressed(keyboard.numpadPlusKey)) Allocate(_selected);
            if (WasPressed(keyboard.minusKey) || WasPressed(keyboard.numpadMinusKey)) Deallocate(_selected);
            if (WasPressed(keyboard.enterKey) || WasPressed(keyboard.numpadEnterKey)) Confirm();
            if (WasPressed(keyboard.rKey)) ResetBuild();
            if (WasPressed(keyboard.escapeKey)) Close();
        }

        private static bool WasPressed(UnityEngine.InputSystem.Controls.KeyControl key)
        {
            return key != null && key.wasPressedThisFrame;
        }

        /// <summary>Quick ink-punch on the value that just received a point.</summary>
        private void AnimateAllocation()
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                RowView row = _rows[i];
                if (row.Punch <= 0f) continue;

                row.Punch = Mathf.Max(0f, row.Punch - Time.unscaledDeltaTime * 4.5f);
                float eased = Mathf.Sin(row.Punch * Mathf.PI);
                float scale = 1f + eased * 0.16f;
                row.ValueRect.localScale = new Vector3(scale, scale, 1f);
                row.Value.color = Color.Lerp(CharacterSheetPalette.Ink, CharacterSheetPalette.Ochre, eased);
            }
        }
    }
}
