using UnityEngine;

namespace PostSchool.Ui.Menu
{
    /// <summary>
    /// Colours for the front-end and the in-game pause menu. The structure is the familiar
    /// literary-RPG one — a dark painted ground, a narrow vertical list, one warm accent and a
    /// dossier card — but every colour and motif comes from this project's classroom and character
    /// sheet. No asset, lettering or screenshot from another game is used.
    /// </summary>
    public static class MenuPalette
    {
        public static readonly Color Backdrop = CharacterSheetPalette.Hex("0A0B0E");
        public static readonly Color Paper = CharacterSheetPalette.Hex("171812");
        public static readonly Color PaperShade = CharacterSheetPalette.Hex("0F100C");
        public static readonly Color PaperLift = CharacterSheetPalette.Hex("242319");
        public static readonly Color Ink = CharacterSheetPalette.Hex("EEE6D0");
        public static readonly Color MutedInk = CharacterSheetPalette.Hex("A9A18E");
        public static readonly Color DimInk = CharacterSheetPalette.Hex("6D685C");
        public static readonly Color Ochre = CharacterSheetPalette.Hex("D99A2B");
        public static readonly Color Oxblood = CharacterSheetPalette.Hex("8C3A30");
        public static readonly Color Rule = CharacterSheetPalette.Hex("4A4536");
        public static readonly Color Disabled = CharacterSheetPalette.Hex("55534C");

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = Mathf.Clamp01(alpha);
            return color;
        }
    }
}
