using System;
using PostSchool.Character;
using PostSchool.World;
using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui.Design
{
    /// <summary>
    /// One design system for the front end, the printed dossier, the dialogue column and the
    /// classroom's UI-facing accents. The project previously kept three independent palettes, three
    /// widget factories and ad-hoc font sizes; this class is the single source those factories now
    /// read. It deliberately uses the shipped one-weight Noto face: hierarchy comes from size,
    /// spacing, paper value and ink colour, never from a synthetic bold tag.
    ///
    /// World geometry keeps its own literal palette in <see cref="ClassroomArtPalette"/> because
    /// tools/texture_forge.py reads those constants to paint and audit the committed paper sheets.
    /// This class aliases those colours into the same design-token vocabulary instead of copying them.
    /// </summary>
    public static class VisualIdentity
    {
        /// <summary>The three reusable material languages used by the classroom and its UI echoes.</summary>
        public enum MaterialFamily
        {
            PrintedPaper,
            PaintedInk,
            ConcreteSolid,
        }

        /// <summary>Canonical type sizes at the 1600 x 900 CanvasScaler reference resolution.</summary>
        public enum TypeRole
        {
            Micro = 11,
            Overline = 12,
            Caption = 16,
            Body = 20,
            Subheading = 22,
            Control = 24,
            Dialogue = 25,
            Menu = 27,
            Heading = 36,
            Numeral = 38,
            Display = 56,
        }

        public enum SurfaceKind
        {
            Backdrop,
            Paper,
            PaperShade,
            PaperLift,
            InkPlate,
            Rule,
            Focus,
            DialoguePanel,
            DialogueStream,
            CheckPass,
            CheckFail,
        }

        // Dark warm paper, aged ivory ink, one ochre focus, one oxblood warning. These were already
        // the character sheet's colours; the menu now joins them instead of keeping a colder second set.
        public static readonly Color Backdrop = Hex("0C0C08");
        public static readonly Color Paper = Hex("201E15");
        public static readonly Color PaperShade = Hex("16150F");
        public static readonly Color PaperLift = Hex("2E2B1E");
        public static readonly Color Ink = Hex("EEE6D0");
        public static readonly Color MutedInk = Hex("A9A18E");
        public static readonly Color DimInk = Hex("6D685C");
        public static readonly Color Ochre = Hex("D99A2B");
        public static readonly Color Oxblood = Hex("8C3A30");
        public static readonly Color Rule = Hex("4A4536");
        public static readonly Color Disabled = Hex("55534C");
        public static readonly Color Tape = Hex("E9DFBF");

        // Five pencil accents remain attribute identity, not generic decoration.
        public static readonly Color PencilOxblood = Hex("9E453A");
        public static readonly Color PencilIndigo = Hex("8B98C4");
        public static readonly Color PencilBlack = Hex("5E5B50");
        public static readonly Color PencilOlive = Hex("5F6B4A");
        public static readonly Color PencilOchre = Hex("D99A2B");

        // Dialogue text roles. The authored copy is untouched; only its presentation colour changes.
        public static readonly Color Speech = Hex("F3EEE4");
        public static readonly Color Narration = Hex("C9BBAA");
        public static readonly Color PlayerChoice = Hex("D6C69E");
        public static readonly Color Recollection = Hex("C9BBAA");
        public static readonly Color Imagination = Hex("D9B079");
        public static readonly Color AttributeCheck = Hex("E7C976");
        public static readonly Color SkillCheck = Hex("9FC7C2");
        public static readonly Color InnerVoice = Hex("B58C59");
        public static readonly Color DraftNotice = Hex("A8A093");

        public static readonly Color DialoguePanel = WithAlpha(Backdrop, 0.965f);
        public static readonly Color DialogueStream = WithAlpha(Ink, 0.96f);
        public static readonly Color DialogueViewport = WithAlpha(Ink, 0.025f);
        public static readonly Color ButtonFace = WithAlpha(PaperShade, 0.94f);
        public static readonly Color FocusInk = Ochre;
        public static readonly Color PressedInk = Hex("F7E8C5");
        public static readonly Color DisabledInk = WithAlpha(MutedInk, 0.46f);
        public static readonly Color CheckPass = Hex("9FC7C2");
        public static readonly Color CheckFail = Hex("C98670");

        // World aliases: the palette file stays the literal source for the texture forge's audit.
        public static Color WorldPaper => ClassroomArtPalette.Paper;
        public static Color WorldInk => ClassroomArtPalette.Ink;
        public static Color WorldConcrete => ClassroomArtPalette.Floor;
        public static Color WorldBlackboard => ClassroomArtPalette.Blackboard;
        public static Color WorldChalk => ClassroomArtPalette.Chalk;
        public static Color WorldRose => ClassroomArtPalette.AccentRose;
        public static Color WorldBlue => ClassroomArtPalette.AccentBlue;
        public static Color WorldSage => ClassroomArtPalette.AccentSage;
        public static Color WorldOchre => ClassroomArtPalette.AccentOchre;
        public static Vector3 SunDirection => ClassroomArtPalette.SunDirection;

        /// <summary>Reference resolution shared by the prototype and front-end canvases.</summary>
        public static readonly Vector2 ReferenceResolution = new Vector2(1600f, 900f);

        public const float Edge = 2f;
        public const float InsetXs = 4f;
        public const float InsetSm = 8f;
        public const float InsetMd = 16f;
        public const float InsetLg = 24f;
        public const float InsetXl = 40f;

        public static class Motion
        {
            public const float HoverSeconds = 0.08f;
            public const float PanelSeconds = 0.18f;
            public const float SceneHoldSeconds = 0.16f;
            public const float PanelSlide = 18f;
            public const float AllocationPunchSeconds = 0.22f;

            public static float EaseOut(float t)
            {
                t = Mathf.Clamp01(t);
                return 1f - (1f - t) * (1f - t);
            }
        }

        public static Color For(SurfaceKind kind)
        {
            switch (kind)
            {
                case SurfaceKind.Backdrop: return Backdrop;
                case SurfaceKind.Paper: return Paper;
                case SurfaceKind.PaperShade: return PaperShade;
                case SurfaceKind.PaperLift: return PaperLift;
                case SurfaceKind.InkPlate: return WithAlpha(Ink, 0.08f);
                case SurfaceKind.Rule: return Rule;
                case SurfaceKind.Focus: return Ochre;
                case SurfaceKind.DialoguePanel: return DialoguePanel;
                case SurfaceKind.DialogueStream: return DialogueStream;
                case SurfaceKind.CheckPass: return CheckPass;
                case SurfaceKind.CheckFail: return CheckFail;
                default: throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown surface kind.");
            }
        }

        public static Color Accent(CoreAttribute attribute)
        {
            switch (attribute)
            {
                case CoreAttribute.Physique: return PencilOxblood;
                case CoreAttribute.Psyche: return PencilIndigo;
                case CoreAttribute.Intellect: return PencilBlack;
                case CoreAttribute.Perception: return PencilOlive;
                case CoreAttribute.Imagination: return PencilOchre;
                default: throw new ArgumentOutOfRangeException(nameof(attribute), attribute, "Unknown core attribute.");
            }
        }

        /// <summary>Which of the three authored material languages a world surface belongs to.</summary>
        public static MaterialFamily FamilyFor(SurfaceRole role)
        {
            switch (role)
            {
                case SurfaceRole.Paper:
                case SurfaceRole.Chalk:
                case SurfaceRole.Laundry:
                case SurfaceRole.LaundryWarm:
                case SurfaceRole.PrintedSheet:
                    return MaterialFamily.PrintedPaper;

                case SurfaceRole.Ink:
                case SurfaceRole.Shadow:
                case SurfaceRole.Blackboard:
                case SurfaceRole.Wainscot:
                case SurfaceRole.Curtain:
                case SurfaceRole.CurtainFold:
                case SurfaceRole.PaintedInk:
                case SurfaceRole.RosePlane:
                case SurfaceRole.OchrePlane:
                case SurfaceRole.BluePlane:
                case SurfaceRole.SagePlane:
                    return MaterialFamily.PaintedInk;

                case SurfaceRole.Floor:
                case SurfaceRole.Wall:
                case SurfaceRole.Ceiling:
                case SurfaceRole.Wood:
                case SurfaceRole.Metal:
                case SurfaceRole.Glass:
                case SurfaceRole.Street:
                case SurfaceRole.ConcreteCast:
                    return MaterialFamily.ConcreteSolid;

                // Dusk and city massing are painted backdrops, but they are not one of the three
                // reusable foreground material families. PrintedPaper is the harmless neutral here:
                // they carry no family texture and are never classified by the family gate.
                default:
                    return MaterialFamily.PrintedPaper;
            }
        }

        public static int Size(TypeRole role)
        {
            return (int)role;
        }

        /// <summary>Returns a canonical size when a caller's ad-hoc value is within one pixel of it.</summary>
        public static int NormalizeFontSize(int size)
        {
            // An exact token always wins. Micro (11) and Overline (12) are one pixel apart, so a
            // tolerance-first scan would silently turn every 12 px overline into 11 px micro text.
            foreach (TypeRole role in Enum.GetValues(typeof(TypeRole)))
            {
                int canonical = (int)role;
                if (size == canonical) return canonical;
            }

            foreach (TypeRole role in Enum.GetValues(typeof(TypeRole)))
            {
                int canonical = (int)role;
                if (Mathf.Abs(size - canonical) <= 1) return canonical;
            }

            return size;
        }

        public static float LineSpacing(int fontSize)
        {
            if (fontSize <= (int)TypeRole.Overline) return 1.05f;
            if (fontSize <= (int)TypeRole.Caption) return 1.15f;
            if (fontSize <= (int)TypeRole.Dialogue) return 1.22f;
            if (fontSize <= (int)TypeRole.Control) return 1.18f;
            if (fontSize <= (int)TypeRole.Heading) return 1.08f;
            return 1.0f;
        }

        /// <summary>Applies the shared face and spacing without overriding a caller's authored size.</summary>
        public static void DecorateText(Text text, int fontSize, bool serif = false)
        {
            if (text == null) return;
            text.font = serif ? UiTypeface.Serif : UiTypeface.Sans;
            text.fontSize = NormalizeFontSize(fontSize);
            text.fontStyle = FontStyle.Normal;
            text.lineSpacing = LineSpacing(text.fontSize);
        }

        public static ColorBlock ButtonColors()
        {
            ColorBlock colors = new ColorBlock();
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.91f, 0.66f, 1f);
            colors.pressedColor = new Color(0.84f, 0.68f, 0.38f, 1f);
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.34f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = Motion.HoverSeconds;
            return colors;
        }

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = Mathf.Clamp01(alpha);
            return color;
        }

        public static float Grey(Color color)
        {
            return 0.299f * color.r + 0.587f * color.g + 0.114f * color.b;
        }

        public static float Contrast(Color first, Color second)
        {
            return Mathf.Abs(Grey(first) - Grey(second));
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

        /// <summary>Rich-text colour without the leading hash, for legacy Text colour tags.</summary>
        public static string Tag(Color color)
        {
            return ColorUtility.ToHtmlStringRGB(color);
        }
    }
}
