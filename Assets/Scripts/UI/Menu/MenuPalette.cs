using PostSchool.Ui.Design;
using UnityEngine;

namespace PostSchool.Ui.Menu
{
    /// <summary>
    /// Front-end compatibility façade. The menu used to keep a colder duplicate palette; it now reads
    /// the same dark warm paper, ivory ink, ochre focus and oxblood warning as the character dossier.
    /// No asset, lettering or screenshot from another game is used.
    /// </summary>
    public static class MenuPalette
    {
        public static readonly Color Backdrop = VisualIdentity.Backdrop;
        public static readonly Color Paper = VisualIdentity.Paper;
        public static readonly Color PaperShade = VisualIdentity.PaperShade;
        public static readonly Color PaperLift = VisualIdentity.PaperLift;
        public static readonly Color Ink = VisualIdentity.Ink;
        public static readonly Color MutedInk = VisualIdentity.MutedInk;
        public static readonly Color DimInk = VisualIdentity.DimInk;
        public static readonly Color Ochre = VisualIdentity.Ochre;
        public static readonly Color Oxblood = VisualIdentity.Oxblood;
        public static readonly Color Rule = VisualIdentity.Rule;
        public static readonly Color Disabled = VisualIdentity.Disabled;

        public static Color WithAlpha(Color color, float alpha)
        {
            return VisualIdentity.WithAlpha(color, alpha);
        }
    }
}
