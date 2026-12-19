using System;
using PostSchool.Character;
using PostSchool.Narrative;
using PostSchool.Ui.Design;
using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui
{
    /// <summary>
    /// The in-game status rail: a printed strip on the right edge of the classroom that answers, at a
    /// glance, who the protagonist is, how far they have grown and what is still unspent. It is the
    /// exploration-state counterpart of the allocation sheet and the dossier — same paper, same ink,
    /// same vessel glyphs — and it yields the screen the moment a scene-owned view (opening, dialogue
    /// column, sheet, dossier, curtain) takes over, because the dialogue column lives on this same
    /// edge and two panels fighting one edge is how a UI stops feeling authored.
    ///
    /// The view owns no rules: it reads <see cref="CharacterBuild"/>, <see cref="CharacterProgression"/>
    /// and <see cref="InsightLedger"/>, and every line it prints comes from <see cref="ClassroomHudRules"/>
    /// or the shared dossier rules. Each attribute row is a real row control — hovering washes it in
    /// ochre and clicking opens the growth dossier on that attribute. See docs/INGAME_UI.md.
    /// </summary>
    public sealed class ClassroomHudView : MonoBehaviour
    {
        private static readonly CoreAttribute[] DisplayOrder =
        {
            CoreAttribute.Physique,
            CoreAttribute.Psyche,
            CoreAttribute.Intellect,
            CoreAttribute.Perception,
            CoreAttribute.Imagination,
        };

        /// <summary>One rail row: vessel glyph, name, notch ladder, numeral.</summary>
        private sealed class AttributeRow
        {
            public AttributeSigil Sigil;
            public Text Name;
            public Text Value;
            public Image[] Notches;
            public int ShownValue = -1;
        }

        private readonly AttributeRow[] _rows = new AttributeRow[DisplayOrder.Length];

        private CharacterBuild _build;
        private CharacterProgression _progression;
        private InsightLedger _insight;
        private Func<bool> _isBuildComplete;
        private Func<bool> _sceneOwnsScreen;
        private Func<int> _saveSlot;
        private Action<CoreAttribute> _onOpenAttribute;

        private Image _plate;
        private Text _name;
        private Text _level;
        private Text _experience;
        private Image _experienceFill;
        private Text _unspent;
        private Text _skillLine;
        private Text _slotLine;

        // Dirty tracking: the rail sits over live 3D, so it refreshes on change instead of rewriting
        // every Text each frame.
        private int _lastSlot = -1;
        private int _lastUnspent = -1;
        private int _lastSkill = -1;
        private int _lastInsight = -1;
        private float _lastExperience = -1f;

        public bool IsVisible => _plate != null && _plate.gameObject.activeSelf;

        /// <summary>
        /// Builds the rail, hidden. <paramref name="isBuildComplete"/> answers whether the allocation
        /// sheet has been confirmed; <paramref name="sceneOwnsScreen"/> answers whether a scene-owned
        /// view currently holds the screen; <paramref name="onOpenAttribute"/> opens the dossier on the
        /// clicked attribute.
        /// </summary>
        public void Initialize(
            Transform canvas,
            CharacterBuild build,
            CharacterProgression progression,
            InsightLedger insight,
            Func<bool> isBuildComplete,
            Func<bool> sceneOwnsScreen,
            Func<int> saveSlot,
            Action<CoreAttribute> onOpenAttribute)
        {
            if (canvas == null) throw new ArgumentNullException(nameof(canvas));
            _build = build ?? throw new ArgumentNullException(nameof(build));
            _progression = progression ?? throw new ArgumentNullException(nameof(progression));
            _insight = insight;
            _isBuildComplete = isBuildComplete ?? throw new ArgumentNullException(nameof(isBuildComplete));
            _sceneOwnsScreen = sceneOwnsScreen;
            _saveSlot = saveSlot;
            _onOpenAttribute = onOpenAttribute;

            BuildPlate(canvas);
            // The printed name is fixed data: the rules own the protagonist's name for the whole run.
            _name.text = _progression.Rules.ProtagonistName;
            ApplyVisibility(false);
        }

        /// <summary>Printed numeral for an attribute, for tests and capture assertions.</summary>
        public string Readout(CoreAttribute attribute)
        {
            for (int i = 0; i < DisplayOrder.Length; i++)
            {
                if (DisplayOrder[i] == attribute && _rows[i] != null && _rows[i].Value != null)
                {
                    return _rows[i].Value.text;
                }
            }

            return string.Empty;
        }

        private void Update()
        {
            if (_plate == null || _isBuildComplete == null) return;

            bool show = ClassroomHudRules.IsOwed(
                _isBuildComplete(),
                _sceneOwnsScreen != null && _sceneOwnsScreen());
            if (show != _plate.gameObject.activeSelf)
            {
                ApplyVisibility(show);
            }

            if (show) RefreshIfChanged();
        }

        private void ApplyVisibility(bool visible)
        {
            if (_plate == null) return;
            _plate.gameObject.SetActive(visible);
            if (visible)
            {
                ResetDirty();
                RefreshIfChanged();
            }
        }

        private void ResetDirty()
        {
            _lastSlot = -1;
            _lastUnspent = -1;
            _lastSkill = -1;
            _lastInsight = -1;
            _lastExperience = -1f;
            for (int i = 0; i < _rows.Length; i++)
            {
                if (_rows[i] != null) _rows[i].ShownValue = -1;
            }
        }

        private void RefreshIfChanged()
        {
            int slot = _saveSlot != null ? _saveSlot() : 1;
            int unspent = _build.RemainingPoints;
            int skill = _progression.UnspentSkillPoints;
            int insight = InsightTotal();
            float experience = CharacterDossierRules.ExperienceFraction(_progression);

            if (slot != _lastSlot || unspent != _lastUnspent || skill != _lastSkill || insight != _lastInsight)
            {
                _slotLine.text = ClassroomHudRules.SlotLine(slot);
                _skillLine.text = ClassroomHudRules.SkillAndInsightLine(skill, insight);
                _unspent.text = ClassroomHudRules.UnspentLine(unspent);
                _unspent.color = unspent > 0 ? VisualIdentity.Ochre : VisualIdentity.DimInk;

                _lastSlot = slot;
                _lastUnspent = unspent;
                _lastSkill = skill;
                _lastInsight = insight;
            }

            if (!Mathf.Approximately(experience, _lastExperience))
            {
                _level.text = CharacterDossierRules.LevelLine(_progression);
                _experience.text = CharacterDossierRules.ExperienceLine(_progression);
                float fraction = CharacterDossierRules.ExperienceFraction(_progression);
                _experienceFill.rectTransform.anchorMax = new Vector2(
                    Mathf.Lerp(ExperienceLeft, ExperienceRight, fraction),
                    _experienceFill.rectTransform.anchorMax.y);
                _lastExperience = experience;
            }

            for (int i = 0; i < DisplayOrder.Length; i++)
            {
                RefreshRow(i);
            }
        }

        private void RefreshRow(int index)
        {
            CoreAttribute attribute = DisplayOrder[index];
            AttributeRow row = _rows[index];
            int value = _build.GetValue(attribute);
            if (value == row.ShownValue) return;

            Color accent = VisualIdentity.Accent(attribute);
            row.Value.text = value.ToString();
            row.Sigil.Fill = ClassroomHudRules.LevelFraction(value);
            row.Sigil.FillColor = VisualIdentity.WithAlpha(accent, 0.92f);

            for (int notch = 0; notch < row.Notches.Length; notch++)
            {
                row.Notches[notch].color = ClassroomHudRules.NotchFilled(notch, value)
                    ? VisualIdentity.WithAlpha(accent, 0.92f)
                    : VisualIdentity.WithAlpha(VisualIdentity.Ink, 0.16f);
            }

            row.ShownValue = value;
        }

        private int InsightTotal()
        {
            if (_insight == null) return 0;

            int total = 0;
            for (int i = 0; i < DisplayOrder.Length; i++)
            {
                total += _insight.InsightFor(DisplayOrder[i]);
            }

            return total;
        }

        // ------------------------------------------------------------------ layout
        //
        // Normalised edges inside the plate (bottom-left origin), authored at the 1600 x 900
        // reference resolution. tools/ui_safe_layout_check.py rejects any edge outside 0..1.

        // The track stops early so the experience sentence beside it keeps a full line: at 0.66 the
        // sentence had 60 px for "经验 0 / 100" and wrapped into the rule below it.
        private const float ExperienceLeft = 0.055f;
        private const float ExperienceRight = 0.46f;

        private const float RowTop = 0.726f;
        private const float RowHeight = 0.096f;
        private const float RowGap = 0.010f;

        private void BuildPlate(Transform canvas)
        {
            _plate = SheetWidgets.CreateOverlay(canvas, "Status Plate",
                VisualIdentity.WithAlpha(VisualIdentity.PaperShade, 0.94f),
                SheetWidgets.Area(0.836f, 0.340f, 0.976f, 0.915f));
            DesignWidgets.AddFrame(_plate.transform,
                VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.85f), 0.006f);
            // The same column edge the main menu's menu column wears: one mark for "this is a column".
            SheetWidgets.CreateOverlay(_plate.transform, "Plate Edge",
                VisualIdentity.WithAlpha(VisualIdentity.Oxblood, 0.9f),
                SheetWidgets.Area(0f, 0f, 0.016f, 1f));
            DesignWidgets.AddMotion(_plate.gameObject);

            SheetWidgets.CreateLabel(_plate.transform, "Plate Overline",
                SheetWidgets.Area(0.055f, 0.946f, 0.95f, 0.984f), "在校状态", 12,
                VisualIdentity.WithAlpha(VisualIdentity.Ochre, 0.92f));

            _name = SheetWidgets.CreateText(_plate.transform, "Protagonist Name",
                SheetWidgets.Area(0.055f, 0.846f, 0.95f, 0.942f), string.Empty, 20,
                VisualIdentity.Ink, TextAnchor.MiddleLeft, serif: true);

            _level = SheetWidgets.CreateText(_plate.transform, "Level Line",
                SheetWidgets.Area(0.055f, 0.806f, 0.95f, 0.844f), string.Empty, 16,
                VisualIdentity.MutedInk);

            SheetWidgets.CreateOverlay(_plate.transform, "Experience Track",
                VisualIdentity.WithAlpha(VisualIdentity.Ink, 0.14f),
                SheetWidgets.Area(ExperienceLeft, 0.788f, ExperienceRight, 0.800f));
            _experienceFill = SheetWidgets.CreateOverlay(_plate.transform, "Experience Fill",
                VisualIdentity.Ochre,
                SheetWidgets.Area(ExperienceLeft, 0.788f, ExperienceRight, 0.800f));
            _experience = SheetWidgets.CreateText(_plate.transform, "Experience Line",
                SheetWidgets.Area(0.48f, 0.782f, 0.95f, 0.806f), string.Empty, 11,
                VisualIdentity.WithAlpha(VisualIdentity.MutedInk, 0.9f), TextAnchor.MiddleRight);

            SheetWidgets.CreateOverlay(_plate.transform, "Header Rule",
                VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.9f),
                SheetWidgets.Area(0.055f, 0.770f, 0.95f, 0.773f));

            SheetWidgets.CreateLabel(_plate.transform, "Attribute Overline",
                SheetWidgets.Area(0.055f, 0.732f, 0.95f, 0.766f), "五项属性", 12,
                VisualIdentity.WithAlpha(VisualIdentity.MutedInk, 0.9f));

            for (int i = 0; i < DisplayOrder.Length; i++)
            {
                float top = RowTop - i * (RowHeight + RowGap);
                BuildRow(DisplayOrder[i], i, top, top - RowHeight);
            }

            SheetWidgets.CreateOverlay(_plate.transform, "Footer Rule",
                VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.9f),
                SheetWidgets.Area(0.055f, 0.180f, 0.95f, 0.183f));
            _unspent = SheetWidgets.CreateText(_plate.transform, "Unspent Points",
                SheetWidgets.Area(0.055f, 0.124f, 0.95f, 0.174f), string.Empty, 16,
                VisualIdentity.Ochre);
            _skillLine = SheetWidgets.CreateText(_plate.transform, "Skill And Insight",
                SheetWidgets.Area(0.055f, 0.078f, 0.95f, 0.120f), string.Empty, 16,
                VisualIdentity.MutedInk);
            _slotLine = SheetWidgets.CreateText(_plate.transform, "Record Slot",
                SheetWidgets.Area(0.055f, 0.030f, 0.95f, 0.074f), string.Empty, 11,
                VisualIdentity.DimInk);
        }

        private void BuildRow(CoreAttribute attribute, int index, float top, float bottom)
        {
            Color accent = VisualIdentity.Accent(attribute);
            float centre = (top + bottom) * 0.5f;
            float halfSigil = 0.026f;

            AttributeRow row = new AttributeRow { Notches = new Image[CharacterBuild.AttributeCap] };

            row.Sigil = AttributeSigil.Create(_plate.transform, "Attribute Sigil " + attribute);
            SheetWidgets.ApplyRect(row.Sigil.rectTransform,
                SheetWidgets.Area(0.055f, centre - halfSigil, 0.175f, centre + halfSigil));
            row.Sigil.Vessel = AttributeSigil.VesselFor(attribute);
            row.Sigil.OutlineColor = VisualIdentity.WithAlpha(VisualIdentity.Ink, 0.88f);
            row.Sigil.FillColor = VisualIdentity.WithAlpha(accent, 0.92f);
            row.Sigil.StrokeWidth = 2.2f;
            row.Sigil.Seed = 17 + index * 7;

            row.Name = SheetWidgets.CreateText(_plate.transform, "Attribute Name " + attribute,
                SheetWidgets.Area(0.205f, bottom, 0.45f, top),
                CoreAttributeNames.DisplayName(attribute), 16, VisualIdentity.Ink, TextAnchor.MiddleLeft);

            for (int notch = 0; notch < CharacterBuild.AttributeCap; notch++)
            {
                float left = 0.48f + notch * 0.042f;
                row.Notches[notch] = SheetWidgets.CreateOverlay(_plate.transform,
                    "Notch " + attribute + " " + notch,
                    VisualIdentity.WithAlpha(VisualIdentity.Ink, 0.16f),
                    SheetWidgets.Area(left, centre - 0.009f, left + 0.030f, centre + 0.009f));
            }

            row.Value = SheetWidgets.CreateText(_plate.transform, "Attribute Value " + attribute,
                SheetWidgets.Area(0.72f, bottom, 0.95f, top), string.Empty, 36,
                accent, TextAnchor.MiddleRight, serif: true);

            SheetGraphic rule = SheetWidgets.CreateSheet(_plate.transform, "Row Rule " + attribute,
                SheetGraphic.Kind.Rule,
                SheetWidgets.Area(0.055f, bottom - 0.004f, 0.95f, bottom - 0.001f));
            rule.AccentColor = VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.9f);
            rule.StrokeWidth = 1.2f;
            rule.Seed = 40 + index;

            // The whole row is the control: hover washes it, click opens the dossier on this attribute.
            Image hit = SheetWidgets.CreateHitArea(_plate.transform, "Open Dossier " + attribute,
                SheetWidgets.Area(0.03f, bottom, 0.97f, top), () => RequestOpen(attribute));
            hit.transform.SetAsLastSibling();
            _rows[index] = row;
        }

        private void RequestOpen(CoreAttribute attribute)
        {
            _onOpenAttribute?.Invoke(attribute);
        }
    }
}
