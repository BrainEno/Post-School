using System;
using UnityEngine;

namespace PostSchool.Ui
{
    /// <summary>
    /// Colours and material cues for the character sheet. The scheme follows the Disco Elysium
    /// idiom as a style principle only — a near-black inked form, aged-ivory type, gold rules and
    /// amber numerals — with no asset, lettering or layout taken from that game (see
    /// docs/VISUAL_FIDELITY_PLAN.md). The five coloured-pencil accents still belong to the
    /// attributes. Declared here rather than in Assets/Editor because that assembly is Editor-only;
    /// see docs/CHARACTER_SHEET_UI.md.
    /// </summary>
    public static class CharacterSheetPalette
    {
        /// <summary>Desk surface behind the pasted sheet: the deepest black in the scheme.</summary>
        public static readonly Color Backdrop = Hex("0C0C08");

        /// <summary>The sheet's form: a warm near-black, ink-stained paper.</summary>
        public static readonly Color Paper = Hex("201E15");

        /// <summary>A second, older sheet under the first one; also used for alternating rows.</summary>
        public static readonly Color PaperShade = Hex("16150F");

        /// <summary>Lifted paper for the selected row and the description card — one step off the form.</summary>
        public static readonly Color PaperLift = Hex("2E2B1E");

        /// <summary>Aged ivory: every printed word and rule on the dark form.</summary>
        public static readonly Color Ink = Hex("EEE6D0");

        /// <summary>The scheme's gold: rules of emphasis, the confirm button, amber numerals.</summary>
        public static readonly Color Ochre = Hex("D99A2B");

        /// <summary>Warm dark red: feedback line, thumbprint, the oxblood accents.</summary>
        public static readonly Color Oxblood = Hex("8C3A30");

        /// <summary>Coloured-pencil accents, one per attribute. Order follows CoreAttribute.
        /// Lightened from their paper values so each stays visible on the dark form.</summary>
        public static readonly Color PencilOxblood = Hex("9E453A");
        public static readonly Color PencilIndigo = Hex("8B98C4");
        public static readonly Color PencilBlack = Hex("5E5B50");
        public static readonly Color PencilOlive = Hex("5F6B4A");
        public static readonly Color PencilOchre = Hex("D99A2B");

        /// <summary>Translucent tape used for the collage strips — the one pale element left.</summary>
        public static readonly Color Tape = Hex("E9DFBF");

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = Mathf.Clamp01(alpha);
            return color;
        }

        /// <summary>Rec. 601 grey value, used by the readability tests instead of raw brightness.</summary>
        public static float Grey(Color color)
        {
            return 0.299f * color.r + 0.587f * color.g + 0.114f * color.b;
        }

        public static Color Hex(string rgb)
        {
            if (string.IsNullOrWhiteSpace(rgb) || !ColorUtility.TryParseHtmlString("#" + rgb, out Color color))
            {
                throw new ArgumentException($"'{rgb}' is not a 6-digit RGB hex value.", nameof(rgb));
            }

            return color;
        }

        public static string Html(Color color)
        {
            return "#" + ColorUtility.ToHtmlStringRGB(color);
        }
    }
}
