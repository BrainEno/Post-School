using PostSchool.Ui.Design;
using UnityEngine;

namespace PostSchool.Ui
{
    /// <summary>
    /// Compatibility façade for the original character-sheet palette. Its colours are now design tokens
    /// owned by <see cref="VisualIdentity"/>, so the front end, dossier, dialogue and pause menu cannot
    /// drift into separate schemes. The public fields are kept because EditMode contrast tests and
    /// older views read them by name.
    /// </summary>
    public static class CharacterSheetPalette
    {
        public static readonly Color Backdrop = VisualIdentity.Backdrop;
        public static readonly Color Paper = VisualIdentity.Paper;
        public static readonly Color PaperShade = VisualIdentity.PaperShade;
        public static readonly Color PaperLift = VisualIdentity.PaperLift;
        public static readonly Color Ink = VisualIdentity.Ink;
        public static readonly Color Ochre = VisualIdentity.Ochre;
        public static readonly Color Oxblood = VisualIdentity.Oxblood;

        public static readonly Color PencilOxblood = VisualIdentity.PencilOxblood;
        public static readonly Color PencilIndigo = VisualIdentity.PencilIndigo;
        public static readonly Color PencilBlack = VisualIdentity.PencilBlack;
        public static readonly Color PencilOlive = VisualIdentity.PencilOlive;
        public static readonly Color PencilOchre = VisualIdentity.PencilOchre;

        public static readonly Color Tape = VisualIdentity.Tape;

        public static Color WithAlpha(Color color, float alpha)
        {
            return VisualIdentity.WithAlpha(color, alpha);
        }

        public static float Grey(Color color)
        {
            return VisualIdentity.Grey(color);
        }

        public static Color Hex(string rgb)
        {
            return VisualIdentity.Hex(rgb);
        }

        public static string Html(Color color)
        {
            return VisualIdentity.Html(color);
        }
    }
}
