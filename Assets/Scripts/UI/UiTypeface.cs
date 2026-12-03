using System;
using UnityEngine;

namespace PostSchool.Ui
{
    /// <summary>
    /// Font resolution for the printed/editorial UI vocabulary.
    ///
    /// The body face is <b>the file in the repository</b>: Assets/Resources/Fonts/
    /// NotoSansSC_400Regular.ttf, the SIL Open Font License 1.1 Noto Sans SC regular face, loaded with
    /// <c>Resources.Load&lt;Font&gt;("Fonts/NotoSansSC_400Regular")</c>. Before stage 5 this class asked
    /// the operating system for a Chinese face and fell back to Arial, which has no Chinese glyphs at
    /// all -- so the same build was crisp on one machine and full of tofu on another, and legacy
    /// <c>Text</c> rasterized by the OS at 18-24 px and then resampled by the CanvasScaler. A shipped
    /// face removes both halves of that: the glyph outlines are ours, and the size the face is asked for
    /// is the size it is drawn at.
    ///
    /// <c>tools/font_provenance_check.py</c> is the gate: it pins the bytes, keeps OFL.txt beside them,
    /// reads the font's own name table back to check it is the face the ledger claims, verifies every
    /// codepoint the game can put on screen is in the file, refuses rich-text <c>&lt;b&gt;</c> on this
    /// one-weight face (Unity renders that as regular, not bold), and refuses to let the file sit unused.
    ///
    /// The serif role keeps the OS search as a fallback, because no serif Chinese face is in the
    /// repository: a heading gets a real serif when the machine has one and the shipped sans otherwise.
    /// That is a licence decision, not an oversight -- a second 10 MB family is a separate owner call.
    /// </summary>
    public static class UiTypeface
    {
        /// <summary>Where the committed face lives, relative to a Resources folder.</summary>
        public const string ShippedFontResource = "Fonts/NotoSansSC_400Regular";

        private const int ProbeSize = 40;

        private static readonly string[] SerifCandidates =
        {
            "Source Han Serif SC",
            "Noto Serif CJK SC",
            "Songti SC",
            "STSong",
            "SimSun",
            "Source Han Serif CN",
            "Times New Roman",
        };

        // Kept as the fallback for the body role as well: if the file is ever deleted -- a partial
        // checkout, a stripped build -- the UI must degrade to whatever the machine has, not to Arial's
        // missing glyphs. A prototype that cannot start because an asset is absent is a worse failure
        // than a prototype whose Chinese text is set in the system face.
        private static readonly string[] SansCandidates =
        {
            "Source Han Sans SC",
            "Noto Sans CJK SC",
            "Microsoft YaHei",
            "PingFang SC",
            "Hiragino Sans GB",
            "SimHei",
            "WenQuanYi Micro Hei",
            "Arial",
        };

        private static Font _shipped;
        private static bool _shippedTried;
        private static Font _serif;
        private static Font _sans;

        /// <summary>
        /// The face that ships, or null when the asset is not in this build. Loaded once: a Resources
        /// load per Text would re-import the 10 MB file's face table on every widget created.
        /// </summary>
        public static Font Shipped
        {
            get
            {
                if (!_shippedTried)
                {
                    _shippedTried = true;
                    _shipped = Resources.Load<Font>(ShippedFontResource);
                    if (_shipped == null)
                    {
                        Debug.LogWarning(
                            $"No font asset at Resources/{ShippedFontResource}; falling back to an OS face. " +
                            "Run python3 tools/font_provenance_check.py for what is missing.");
                    }
                }

                return _shipped;
            }
        }

        /// <summary>
        /// Heading face: an OS Chinese serif when the machine has one, the shipped sans otherwise.
        /// It is deliberately not a request for a serif file that is not in the repository.
        /// </summary>
        public static Font Serif
        {
            get
            {
                if (_serif == null)
                {
                    Font osSerif = LoadOs(SerifCandidates, "serif");
                    _serif = osSerif != null ? osSerif : (Shipped ?? Fallback("serif"));
                }

                return _serif;
            }
        }

        /// <summary>
        /// Body face: the committed OFL face, so the glyphs do not depend on what the machine has
        /// installed. The OS search is only the fallback, and it is what keeps the UI alive when the
        /// asset is missing.
        /// </summary>
        public static Font Sans
        {
            get
            {
                if (_sans == null)
                {
                    _sans = Shipped ?? LoadOs(SansCandidates, "sans") ?? Fallback("sans");
                }

                return _sans;
            }
        }

        private static Font LoadOs(string[] candidates, string role)
        {
            try
            {
                return Font.CreateDynamicFontFromOSFont(candidates, ProbeSize);
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Could not resolve an OS font for the {role} role: {error.Message}");
                return null;
            }
        }

        private static Font Fallback(string role)
        {
            Debug.LogWarning(
                $"No font available for the {role} role: neither Resources/{ShippedFontResource} nor an " +
                "OS face matched. Falling back to the built-in Arial, whose Chinese glyphs may be missing. " +
                "See docs/CHARACTER_SHEET_UI.md and docs/ASSET_PROVENANCE.md.");
            return Resources.GetBuiltinResource<Font>("Arial.ttf");
        }
    }
}
