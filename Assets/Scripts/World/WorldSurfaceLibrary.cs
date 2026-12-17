using System;
using System.Collections.Generic;
using PostSchool.Character;
using PostSchool.Ui.Design;
using UnityEngine;

namespace PostSchool.World
{
    /// <summary>
    /// Owns every runtime material for the prototype classroom and its figures, so nothing in the scene
    /// invents a colour by index. One material per role, created on demand and destroyed by the owner.
    /// The lit shader comes from a serialized Resources material, not a bare Shader.Find lookup that a
    /// Player build can strip; Shader.Find remains only as an Editor/test fallback.
    ///
    /// A role wears either flat palette colour -- which is what the art direction asks of walls, and the
    /// default here -- or flat palette colour multiplied by a sheet forged by tools/texture_forge.py
    /// (docs/VISUAL_FIDELITY_PLAN.md stage 2). Multiplication is the whole arrangement: the palette
    /// keeps ownership of hue, the sheet owns value and detail, and the colour gates keep checking a
    /// colour the player actually sees. See docs/CLASSROOM_ART.md.
    /// </summary>
    public sealed class WorldSurfaceLibrary : IClassroomSurfaceProvider, IDisposable
    {
        private readonly Dictionary<SurfaceRole, Material> _surfaces = new Dictionary<SurfaceRole, Material>();

        /// <summary>Where the forged sheets live: Assets/Resources/Art, one PNG per sheet.</summary>
        private const string ArtFolder = "Art";

        /// <summary>
        /// A committed URP/Lit material. Resources.Load keeps both the material and its shader in a
        /// Windows Player, where a name-only Shader.Find has been observed to return null.
        /// </summary>
        private const string LitShaderResource = "Shaders/RuntimeLit";

        // Glows are cached by role so the street's windows share a material instead of making one each;
        // the strength recorded is the brightest that has been asked for, because a glow is not dimmed
        // back down by a later, weaker caller.
        private readonly Dictionary<SurfaceRole, Material> _glows = new Dictionary<SurfaceRole, Material>();
        private readonly Dictionary<SurfaceRole, float> _glowStrength = new Dictionary<SurfaceRole, float>();

        // Every material ever created, including one-off character materials; Dispose must free them all.
        private readonly List<Material> _created = new List<Material>();

        // Three runtime-forged, deterministic material families. They are code-generated, not imported:
        // the same URP/Lit material receives a value-only texture so the palette still owns hue.
        private readonly Dictionary<VisualIdentity.MaterialFamily, Texture2D> _familyTextures =
            new Dictionary<VisualIdentity.MaterialFamily, Texture2D>();
        private readonly List<Texture2D> _createdTextures = new List<Texture2D>();
        private readonly Shader _shader;

        public WorldSurfaceLibrary()
        {
            // Unity 6000.3.29f1 stripped URP/Lit from a Windows Player even when the shader was listed
            // in GraphicsSettings' Always Included Shaders: the batch-mode build succeeded, then
            // PrototypeSceneBootstrap.Start threw because both Shader.Find calls returned null. A
            // material asset under Resources is a real serialized reference, so the shader survives.
            Material runtimeLit = Resources.Load<Material>(LitShaderResource);
            _shader = runtimeLit != null ? runtimeLit.shader : null;
            if (_shader == null) _shader = Shader.Find("Universal Render Pipeline/Lit");
            if (_shader == null) _shader = Shader.Find("Standard");
            if (_shader == null)
            {
                throw new InvalidOperationException(
                    "Neither the serialized URP/Lit material nor a runtime URP/Standard shader is available in this project.");
            }
        }

        public int MaterialCount => _created.Count;

        public Material Surface(SurfaceRole role)
        {
            if (_surfaces.TryGetValue(role, out Material existing)) return existing;

            Color color;
            float smoothness;
            switch (role)
            {
                case SurfaceRole.Floor: color = ClassroomArtPalette.Floor; smoothness = 0.12f; break;
                case SurfaceRole.Wall: color = ClassroomArtPalette.Wall; smoothness = 0.05f; break;
                case SurfaceRole.Ceiling: color = ClassroomArtPalette.Ceiling; smoothness = 0.04f; break;
                case SurfaceRole.Wainscot: color = ClassroomArtPalette.Wainscot; smoothness = 0.1f; break;
                case SurfaceRole.Blackboard: color = ClassroomArtPalette.Blackboard; smoothness = 0.28f; break;
                case SurfaceRole.Chalk: color = ClassroomArtPalette.Chalk; smoothness = 0.02f; break;
                case SurfaceRole.Wood: color = ClassroomArtPalette.Wood; smoothness = 0.18f; break;
                case SurfaceRole.Metal: color = ClassroomArtPalette.Metal; smoothness = 0.35f; break;
                case SurfaceRole.Glass: color = ClassroomArtPalette.Glass; smoothness = 0.8f; break;
                case SurfaceRole.Ink: color = ClassroomArtPalette.Ink; smoothness = 0.1f; break;
                case SurfaceRole.Accent: color = ClassroomArtPalette.AccentBlue; smoothness = 0.08f; break;
                case SurfaceRole.Paper: color = ClassroomArtPalette.Paper; smoothness = 0.03f; break;
                case SurfaceRole.Shadow: color = ClassroomArtPalette.Ink; smoothness = 0f; break;
                case SurfaceRole.DuskSkyHigh: color = ClassroomArtPalette.DuskSkyHigh; smoothness = 0f; break;
                case SurfaceRole.DuskSkyLow: color = ClassroomArtPalette.DuskSkyLow; smoothness = 0f; break;
                case SurfaceRole.DuskHaze: color = ClassroomArtPalette.DuskHaze; smoothness = 0f; break;
                case SurfaceRole.Building: color = ClassroomArtPalette.Building; smoothness = 0.02f; break;
                case SurfaceRole.BuildingNear: color = ClassroomArtPalette.BuildingNear; smoothness = 0.02f; break;
                case SurfaceRole.BuildingFar: color = ClassroomArtPalette.BuildingFar; smoothness = 0.02f; break;
                case SurfaceRole.WindowLit: color = ClassroomArtPalette.WindowLit; smoothness = 0.1f; break;
                case SurfaceRole.Street: color = ClassroomArtPalette.Street; smoothness = 0.03f; break;
                case SurfaceRole.ContainerBlue: color = ClassroomArtPalette.ContainerBlue; smoothness = 0.22f; break;
                case SurfaceRole.ContainerBlueShadow: color = ClassroomArtPalette.ContainerBlueShadow; smoothness = 0.22f; break;
                case SurfaceRole.Laundry: color = ClassroomArtPalette.Laundry; smoothness = 0.02f; break;
                case SurfaceRole.LaundryWarm: color = ClassroomArtPalette.LaundryWarm; smoothness = 0.02f; break;
                case SurfaceRole.Curtain: color = ClassroomArtPalette.Curtain; smoothness = 0.02f; break;
                case SurfaceRole.CurtainFold: color = ClassroomArtPalette.CurtainFold; smoothness = 0.02f; break;

                // The three reusable composition families. Existing roles keep their committed
                // sheet/flat contract; these new roles receive a deterministic runtime value map.
                case SurfaceRole.PrintedSheet: color = ClassroomArtPalette.Paper; smoothness = 0.02f; break;
                case SurfaceRole.PaintedInk: color = ClassroomArtPalette.Ink; smoothness = 0.06f; break;
                case SurfaceRole.ConcreteCast: color = ClassroomArtPalette.Floor; smoothness = 0.14f; break;
                case SurfaceRole.RosePlane: color = ClassroomArtPalette.AccentRose; smoothness = 0.03f; break;
                case SurfaceRole.OchrePlane: color = ClassroomArtPalette.AccentOchre; smoothness = 0.03f; break;
                case SurfaceRole.BluePlane: color = ClassroomArtPalette.AccentBlue; smoothness = 0.03f; break;
                case SurfaceRole.SagePlane: color = ClassroomArtPalette.AccentSage; smoothness = 0.03f; break;
                default: throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown surface role.");
            }

            Material material = Create("Surface " + role, color, smoothness, 0f);
            TryBindSheet(material, role);
            TryBindFamilyTexture(material, role);
            _surfaces[role] = material;
            return material;
        }

        /// <summary>
        /// Emissive version of a surface, for lit windows in the street and the sky's low band.
        /// The strongest request for a role wins and the material is kept, so asking twice for the same
        /// glow returns the same object instead of leaking a second copy.
        /// </summary>
        public Material Glow(SurfaceRole role = SurfaceRole.Chalk, float strength = 1.35f)
        {
            Color color;
            switch (role)
            {
                case SurfaceRole.WindowLit: color = ClassroomArtPalette.WindowLit; break;
                case SurfaceRole.DuskSkyLow: color = ClassroomArtPalette.DuskSkyLow; break;
                case SurfaceRole.DuskHaze: color = ClassroomArtPalette.DuskHaze; break;
                default: color = ClassroomArtPalette.Chalk; break;
            }

            float requested = Mathf.Max(0.05f, strength);
            if (_glows.TryGetValue(role, out Material cached) && cached != null && _glowStrength[role] >= requested)
            {
                return cached;
            }

            Material material = Create("Glow " + role, color, 0f, requested);
            _glows[role] = material;
            _glowStrength[role] = requested;
            return material;
        }

        /// <summary>
        /// The material set for a skinned figure. Flat, near-matte, and lit only by the sun and the
        /// ambient, which is what makes the figures read as cut paper rather than plastic.
        /// </summary>
        public CharacterSkin CreateCharacterSkin(FigureRole role)
        {
            // The colours come from the role table, not from a boolean: a figure added to FigureRole
            // without a palette now fails here, loudly, instead of silently being painted as Q.
            CharacterSkinPalette.FigurePalette palette = CharacterSkinPalette.ForRole(role);
            Material body = Create(role + " Body", palette.Skin, 0.06f, 0f);
            Material hair = Create(role + " Hair", palette.Hair, 0.1f, 0f);
            Material coat = Create(role + " Coat", palette.Coat, 0.05f, 0f);
            Material shirt = Create(role + " Shirt", palette.Shirt, 0.04f, 0f);
            Material accent = Create(role + " Accent", palette.Accent, 0.12f, 0f);

            // A figure that carries nothing has no bag colour in its palette and so gets no material at all:
            // the absence is read off the palette, so the mesh builder's "does this role have a bag" test is
            // one comparison rather than a fourth boolean argument.
            Material bag = palette.Bag == default(Color) ? null : Create(role + " Bag", palette.Bag, 0.05f, 0f);
            if (bag != null)
            {
                BindCharacterSheet(bag, CharacterSurface.Bag);
            }

            // Stage 3's atlas UV only says something if a sheet is bound to wear it: the mesh now
            // samples a different block of paper per part, and with no sheet on the material every block
            // is the same flat colour. Same arrangement as the room -- the palette owns hue, the sheet
            // owns value -- and the same rule that a missing file degrades to flat colour instead of
            // breaking the build.
            BindCharacterSheet(body, CharacterSurface.Skin);
            BindCharacterSheet(hair, CharacterSurface.Hair);
            BindCharacterSheet(coat, CharacterSurface.Coat);
            BindCharacterSheet(shirt, CharacterSurface.Shirt);

            return new CharacterSkin(body, hair, coat, shirt, accent, bag);
        }

        private readonly HashSet<string> _warnedSheets = new HashSet<string>();

        /// <summary>
        /// Binds the sheet a skinned surface was authored to wear, named by
        /// <see cref="CharacterUvAtlas.SheetResource"/>. tools/texture_forge.py owns the other copy of
        /// that mapping and its --audit fails when the two disagree, exactly as it does for the room's
        /// <see cref="SheetResource"/>.
        /// </summary>
        private void BindCharacterSheet(Material material, CharacterSurface surface)
        {
            string resource = CharacterUvAtlas.SheetResource(surface);
            if (string.IsNullOrEmpty(resource)) return;

            Texture2D texture = Resources.Load<Texture2D>(ArtFolder + "/" + resource);
            if (texture == null)
            {
                // Not swallowed: a figure without its sheets is the old flat look, and the only way to
                // tell the two apart at a glance is a line in the player-visible log.
                if (_warnedSheets.Add(resource))
                {
                    Debug.LogWarning(
                        $"No forged sheet at Resources/{ArtFolder}/{resource}.png; the figure's " +
                        $"{surface} surface stays flat colour. Generate the sheets with " +
                        "`python3 tools/texture_forge.py --paint`.");
                }

                return;
            }

            BindBaseMap(material, texture);
        }

        /// <summary>
        /// The forged sheet a role wears, or null to stay flat colour. tools/texture_forge.py owns the
        /// other copy of this mapping and its --audit fails when the two disagree, because a role bound
        /// on one side only is art that silently never arrives.
        /// </summary>
        private static string SheetResource(SurfaceRole role)
        {
            switch (role)
            {
                case SurfaceRole.Paper: return "grid_paper";       // 方格紙 on books and loose sheets
                case SurfaceRole.Wainscot: return "hatch_ramp";    // 牆根排線: the crevice band at the wall base
                case SurfaceRole.Curtain: return "hatch_ramp";    // folds are the same pencil act
                case SurfaceRole.Blackboard: return "slate_board"; // eraser sweeps left at full colour
                default: return null;
            }
        }

        /// <summary>
        /// Binds a sheet to whichever base-colour slot the active shader exposes. No sheet, no texture
        /// asset, no slot: the surface keeps its flat palette colour and the room still builds, because
        /// a prototype must not need an art file to be present in order to run.
        ///
        /// A sheet covers exactly one face (tile scale stays 1,1) rather than repeating. Tiling would
        /// hold a pattern's physical size, but tiling is a property of the material and one material
        /// serves faces of several sizes at once -- five sizes of paper, in this room -- so an authored
        /// sheet per face is both the honest scale and the fewer moving parts. A wall or the floor would
        /// need the other arrangement, and that is a stage-4 decision, not a free change here.
        /// </summary>
        private bool TryBindSheet(Material material, SurfaceRole role)
        {
            string resource = SheetResource(role);
            if (string.IsNullOrEmpty(resource)) return false;

            Texture2D texture = Resources.Load<Texture2D>(ArtFolder + "/" + resource);
            if (texture == null) return false;

            return BindBaseMap(material, texture);
        }

        /// <summary>
        /// Puts a sheet in whichever base-colour slot the active shader exposes. One copy for the room's
        /// surfaces and the figures', because URP names the slot <c>_BaseMap</c> and the built-in pipeline
        /// names it <c>_MainTex</c>, and a sheet bound to neither is a sheet that does not exist.
        /// </summary>
        private static bool BindBaseMap(Material material, Texture2D texture)
        {
            if (material.HasProperty("_BaseMap"))
            {
                material.SetTexture("_BaseMap", texture);
                return true;
            }

            if (material.HasProperty("_MainTex"))
            {
                material.mainTexture = texture;
                return true;
            }

            return false;
        }

        /// <summary>The design system's family for a runtime surface role.</summary>
        public VisualIdentity.MaterialFamily FamilyFor(SurfaceRole role)
        {
            return VisualIdentity.FamilyFor(role);
        }

        /// <summary>
        /// Lazily forges one deterministic value map per material family. No PNG, shader graph or
        /// external asset is required: the palette remains the material's base colour, and the texture
        /// carries only hard-edged print, ink or concrete value marks.
        /// </summary>
        public Texture2D FamilyTexture(VisualIdentity.MaterialFamily family)
        {
            if (_familyTextures.TryGetValue(family, out Texture2D cached) && cached != null) return cached;
            Texture2D texture = ForgeFamilyTexture(family);
            _familyTextures[family] = texture;
            _createdTextures.Add(texture);
            return texture;
        }

        private bool TryBindFamilyTexture(Material material, SurfaceRole role)
        {
            switch (role)
            {
                case SurfaceRole.PrintedSheet:
                case SurfaceRole.PaintedInk:
                case SurfaceRole.ConcreteCast:
                case SurfaceRole.RosePlane:
                case SurfaceRole.OchrePlane:
                case SurfaceRole.BluePlane:
                case SurfaceRole.SagePlane:
                    break;
                default:
                    return false;
            }

            return BindBaseMap(material, FamilyTexture(VisualIdentity.FamilyFor(role)));
        }

        private static Texture2D ForgeFamilyTexture(VisualIdentity.MaterialFamily family)
        {
            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = "Runtime " + family + " Value Map",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
            };

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float value;
                    switch (family)
                    {
                        case VisualIdentity.MaterialFamily.PrintedPaper:
                            value = x % 16 == 0 || y % 16 == 0 ? 0.72f : 0.98f;
                            if (x % 32 == 3 || y % 32 == 3) value = 0.86f;
                            if (y == 6 || y == size - 7) value = 0.60f;
                            value *= 0.985f + Hash01(x / 8, y / 8, 11) * 0.015f;
                            break;

                        case VisualIdentity.MaterialFamily.PaintedInk:
                            bool hatch = (x + y / 3) % 18 == 0;
                            bool block = (y > size * 0.18f && y < size * 0.225f)
                                || (x > size * 0.74f && x < size * 0.775f);
                            value = hatch || block ? 0.42f : 0.98f;
                            if ((x + y) % 31 == 0) value = 0.68f;
                            value *= 0.97f + Hash01(x, y, 29) * 0.03f;
                            break;

                        case VisualIdentity.MaterialFamily.ConcreteSolid:
                            value = 0.92f + Hash01(x, y, 37) * 0.08f;
                            if (y % 32 == 0) value = 0.72f;
                            if (x % 48 == 0 && y % 32 < 4) value = 0.58f;
                            break;

                        default:
                            value = 1f;
                            break;
                    }

                    pixels[y * size + x] = new Color(value, value, value, 1f);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(true, false);
            return texture;
        }

        private static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h ^= h >> 13;
                h *= 1274126177u;
                h ^= h >> 16;
                return (h & 0x00ffffffu) / 16777215f;
            }
        }

        private Material Create(string name, Color color, float smoothness, float emission)
        {
            Material material = new Material(_shader) { name = name };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
            if (emission > 0f && material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * emission);
            }

            _created.Add(material);
            return material;
        }

        public void Dispose()
        {
            foreach (Material material in _created)
            {
                if (material != null) DestroyMaterial(material);
            }

            foreach (Texture2D texture in _createdTextures)
            {
                if (texture != null) DestroyTexture(texture);
            }

            _created.Clear();
            _createdTextures.Clear();
            _familyTextures.Clear();
            _surfaces.Clear();
            _glows.Clear();
            _glowStrength.Clear();
        }

        private static void DestroyMaterial(Material material)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(material);
            else UnityEngine.Object.DestroyImmediate(material);
        }

        private static void DestroyTexture(Texture2D texture)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
        }
    }
}
