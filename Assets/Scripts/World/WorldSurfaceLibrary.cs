using System;
using System.Collections.Generic;
using PostSchool.Character;
using UnityEngine;

namespace PostSchool.World
{
    /// <summary>
    /// Owns every runtime material for the prototype classroom and its figures, so nothing in the scene
    /// calls Shader.Find or invents a colour by index. One material per role, created on demand and
    /// destroyed by the owner.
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

        // Glows are cached by role so the street's windows share a material instead of making one each;
        // the strength recorded is the brightest that has been asked for, because a glow is not dimmed
        // back down by a later, weaker caller.
        private readonly Dictionary<SurfaceRole, Material> _glows = new Dictionary<SurfaceRole, Material>();
        private readonly Dictionary<SurfaceRole, float> _glowStrength = new Dictionary<SurfaceRole, float>();

        // Every material ever created, including one-off character materials; Dispose must free them all.
        private readonly List<Material> _created = new List<Material>();
        private readonly Shader _shader;

        public WorldSurfaceLibrary()
        {
            _shader = Shader.Find("Universal Render Pipeline/Lit");
            if (_shader == null) _shader = Shader.Find("Standard");
            if (_shader == null)
            {
                throw new InvalidOperationException("Neither URP/Lit nor the built-in Standard shader is available in this project.");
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
                default: throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown surface role.");
            }

            Material material = Create("Surface " + role, color, smoothness, 0f);
            TryBindSheet(material, role);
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
            return new CharacterSkin(
                Create(role + " Body", palette.Skin, 0.06f, 0f),
                Create(role + " Hair", palette.Hair, 0.1f, 0f),
                Create(role + " Coat", palette.Coat, 0.05f, 0f),
                Create(role + " Shirt", palette.Shirt, 0.04f, 0f),
                Create(role + " Accent", palette.Accent, 0.12f, 0f));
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
                case SurfaceRole.Paper: return "grid_paper";      // \u65b9\u683c\u7d19 on books and loose sheets
                case SurfaceRole.Wainscot: return "hatch_ramp";   // \u5899\u6839\u6392\u7dda: the crevice band at the wall base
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

            _created.Clear();
            _surfaces.Clear();
            _glows.Clear();
            _glowStrength.Clear();
        }

        private static void DestroyMaterial(Material material)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(material);
            else UnityEngine.Object.DestroyImmediate(material);
        }
    }
}
