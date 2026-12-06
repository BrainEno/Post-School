using System;
using System.Collections.Generic;
using UnityEngine;

namespace PostSchool.Character
{
    /// <summary>
    /// Where on the body a region's geometry lives.
    ///
    /// The rect says which square of the sheet a part wears; this says which part that is, which is the
    /// other half of what the art has to be measured against. A 3 mm stroke is a hair strand on a crown and
    /// nothing at all on a shoe, and the only honest way for <c>tools/character_detail_budget.py</c> to
    /// know which framing a block can be seen through is to be told where the block is. It is also what the
    /// atlas-debug view in <c>tools/skinned_figure_preview.py</c> colours by, because a UV layout nobody
    /// can read is a UV layout nobody reviews.
    /// </summary>
    public enum CharacterUvBand
    {
        /// <summary>Crown to jaw: the only band the dialogue portrait frames close.</summary>
        Head,

        /// <summary>Neck, collar and sternum.</summary>
        Chest,

        /// <summary>Shoulder to fingertip, including a cuff or a wrist band.</summary>
        Arms,

        /// <summary>Waist, pelvis and whatever hangs from it at the hip.</summary>
        Hips,

        /// <summary>Knee to floor: trousers, skirts and boots.</summary>
        Legs,
    }

    /// <summary>
    /// One part of a figure, and the sub-rectangle of its surface's sheet that part samples.
    ///
    /// This is stage 3's first item in docs/VISUAL_FIDELITY_PLAN.md. Before it, SkinnedMeshBuilder gave
    /// every part the whole 0-1 of its sheet: the sleeve and the face each took the same square of the
    /// same paper, so "cloth has a weave and a face has hatching" could not be true of any character,
    /// only of the room. A table of part to sub-rectangle is what makes them different places on one
    /// sheet, and putting it in one place is what lets the art and the geometry be checked against each
    /// other: <c>tools/texture_forge.py --audit</c> reads these rows and refuses a sheet whose regions
    /// do not match it, and <c>tools/character_detail_budget.py</c> turns the same rows into the pixel
    /// budget each part earns on screen (docs/CLASSROOM_ART.md 十二).
    ///
    /// Rects are authored in cells of a <see cref="CharacterUvAtlas.Cells"/> by
    /// <see cref="CharacterUvAtlas.Cells"/> grid, not in floats. Cells are what makes the layout
    /// checkable: non-overlap, containment and the minimum region size are integer facts, and a
    /// treatment's own pitch has to fit inside a cell count rather than into an arbitrary decimal.
    /// </summary>
    public readonly struct CharacterUvRegion
    {
        public CharacterUvRegion(string name, CharacterSurface surface, CharacterUvBand band,
                                 int cellX, int cellY, int cellWidth, int cellHeight)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("A region needs a name.", nameof(name));
            if (cellWidth < 1 || cellHeight < 1)
            {
                throw new ArgumentException($"{name}: a region at least one cell wide and tall.");
            }

            if (cellX < 0 || cellY < 0
                || cellX + cellWidth > CharacterUvAtlas.Cells
                || cellY + cellHeight > CharacterUvAtlas.Cells)
            {
                throw new ArgumentException($"{name}: cells ({cellX},{cellY}) {cellWidth}x{cellHeight} " +
                                          $"leave the {CharacterUvAtlas.Cells}x{CharacterUvAtlas.Cells} sheet.");
            }

            Name = name;
            Surface = surface;
            Band = band;
            CellX = cellX;
            CellY = cellY;
            CellWidth = cellWidth;
            CellHeight = cellHeight;
        }

        public string Name { get; }
        public CharacterSurface Surface { get; }

        /// <summary>Which part of the body wears this block. See <see cref="CharacterUvBand"/>.</summary>
        public CharacterUvBand Band { get; }
        public int CellX { get; }
        public int CellY { get; }
        public int CellWidth { get; }
        public int CellHeight { get; }

        /// <summary>Size of one cell, in texels.</summary>
        public static float CellTexels => (float)CharacterUvAtlas.SheetTexels / CharacterUvAtlas.Cells;

        /// <summary>The rectangle in sheet coordinates, without the bleed inset.</summary>
        public Rect Rect => new Rect(
            (float)CellX / CharacterUvAtlas.Cells,
            (float)CellY / CharacterUvAtlas.Cells,
            (float)CellWidth / CharacterUvAtlas.Cells,
            (float)CellHeight / CharacterUvAtlas.Cells);

        /// <summary>
        /// The rectangle as a mesh may use it: every edge pulled in by the bleed margin, so no triangle
        /// samples the ring of texels its neighbour's ink is allowed to touch. With mipmaps on, that ring
        /// is also what a distant part averages, and a hard-edged neighbour would otherwise arrive as a
        /// tint on the wrong garment.
        /// </summary>
        public Rect SampleRect
        {
            get
            {
                float pad = (float)CharacterUvAtlas.BleedTexels / CharacterUvAtlas.SheetTexels;
                Rect rect = Rect;
                return new Rect(rect.xMin + pad, rect.yMin + pad,
                                rect.width - pad * 2f, rect.height - pad * 2f);
            }
        }

        /// <summary>Texels this region actually paints, after the bleed margin.</summary>
        public float PaintTexels => Mathf.Max(0f, CellWidth * CellTexels - 2f * CharacterUvAtlas.BleedTexels);
    }

    /// <summary>
    /// The whole part-to-rectangle table for one figure, and the sheet each surface wears.
    ///
    /// Read the rows as the art direction's claim about the body: a part that is not here has no art, and
    /// a part that is here twice would sample one garment's ink with two scales. Both are refused -- the
    /// first by <see cref="SkinnedMeshBuilder.Build"/>, which will not emit a mesh with unregioned
    /// vertices, and the second by the forge's audit, which compares these names against the sheets it
    /// checks.
    /// </summary>
    public static class CharacterUvAtlas
    {
        /// <summary>Edge length of the forged sheets, and of every region's cell grid.</summary>
        public const int SheetTexels = 512;

        /// <summary>
        /// The grid a region's rectangle is measured in, so one cell is 64 texels at this sheet size.
        ///
        /// Eight rather than four because 18 parts have to be laid out without sharing a square, and
        /// because the smallest parts (a hair tie, a button) still need a block of their own: at four
        /// cells the smallest legal region is 128 texels and there were not sixteen of them left. The
        /// forge's audit requires the regions to <em>tiles</em> this grid exactly -- no overlap, no
        /// unclaimed cell -- so "every part has somewhere to be drawn" is checked and not hoped for.
        /// </summary>
        public const int Cells = 8;

        /// <summary>Texels of every region's edge that no geometry may sample.</summary>
        public const int BleedTexels = 2;

        private static readonly List<CharacterUvRegion> _regions = new List<CharacterUvRegion>
        {
            // Skin: the body's own paper. The head gets three quarters of the sheet because it is the only
            // part the dialogue portrait frames close enough for a grain to be worth drawing; the pedestal
            // under the hips and the boots share the narrow column at the back of the layout.
            new CharacterUvRegion(CharacterUvRegions.Head, CharacterSurface.Skin, CharacterUvBand.Head, 0, 0, 6, 8),
            new CharacterUvRegion(CharacterUvRegions.Hands, CharacterSurface.Skin, CharacterUvBand.Arms, 6, 4, 2, 4),
            new CharacterUvRegion(CharacterUvRegions.UnderBody, CharacterSurface.Skin, CharacterUvBand.Hips, 6, 2, 2, 2),
            new CharacterUvRegion(CharacterUvRegions.Boots, CharacterSurface.Skin, CharacterUvBand.Legs, 6, 0, 2, 2),

            // Hair: direction is the whole content of this sheet. The mass takes the head's block; the
            // loose strands, the bun and the tie each get their own, so a strand of hair cannot wear the
            // cap's ruling.
            new CharacterUvRegion(CharacterUvRegions.HairMass, CharacterSurface.Hair, CharacterUvBand.Head, 0, 0, 6, 8),
            new CharacterUvRegion(CharacterUvRegions.HairStrands, CharacterSurface.Hair, CharacterUvBand.Head, 6, 4, 2, 4),
            new CharacterUvRegion(CharacterUvRegions.Bun, CharacterSurface.Hair, CharacterUvBand.Head, 6, 2, 2, 2),
            new CharacterUvRegion(CharacterUvRegions.HairTie, CharacterSurface.Hair, CharacterUvBand.Head, 6, 0, 2, 2),

            // Coat: the garment sheet, and the one place the plan's complaint was literal -- the sleeve
            // and the torso used to take the same square. Weave on the body, a finer weave where a sleeve
            // wraps an arm, ruling where cloth hangs, and a block each for the lapel and the stitched
            // edge at a cuff or hem.
            new CharacterUvRegion(CharacterUvRegions.CoatTorso, CharacterSurface.Coat, CharacterUvBand.Chest, 0, 2, 4, 6),
            // The bag wears the coat page's weave but its own material, so the region's surface is Bag: that
            // is what makes BeginUvRegion's "region belongs to the current surface" refusal fire if the mesh
            // ever opens the wrong submesh here.
            new CharacterUvRegion(CharacterUvRegions.Bag, CharacterSurface.Bag, CharacterUvBand.Hips, 0, 0, 4, 2),
            new CharacterUvRegion(CharacterUvRegions.Sleeves, CharacterSurface.Coat, CharacterUvBand.Arms, 4, 4, 2, 4),
            new CharacterUvRegion(CharacterUvRegions.Trousers, CharacterSurface.Coat, CharacterUvBand.Legs, 6, 4, 2, 4),
            new CharacterUvRegion(CharacterUvRegions.Skirt, CharacterSurface.Coat, CharacterUvBand.Legs, 4, 0, 2, 4),
            new CharacterUvRegion(CharacterUvRegions.Lapels, CharacterSurface.Coat, CharacterUvBand.Chest, 6, 2, 2, 2),
            new CharacterUvRegion(CharacterUvRegions.Cuffs, CharacterSurface.Coat, CharacterUvBand.Arms, 6, 0, 2, 2),

            // The fourth sheet carries the drawn marks and the shirt. The mark block is deliberately
            // near-paper: these quads read because the palette colour behind them is the lightest in the
            // cast, and a sheet that darkened them would erase the faces. The blocks at the right are real
            // cloth and are allowed to carry ink.
            new CharacterUvRegion(CharacterUvRegions.FaceMarks, CharacterSurface.Shirt, CharacterUvBand.Head, 0, 0, 6, 8),
            new CharacterUvRegion(CharacterUvRegions.ShirtFront, CharacterSurface.Shirt, CharacterUvBand.Chest, 6, 4, 2, 4),
            new CharacterUvRegion(CharacterUvRegions.CollarTabs, CharacterSurface.Shirt, CharacterUvBand.Chest, 6, 2, 2, 2),
            new CharacterUvRegion(CharacterUvRegions.Buttons, CharacterSurface.Shirt, CharacterUvBand.Chest, 6, 0, 2, 2),
        };

        /// <summary>Every authored region, in table order.</summary>
        public static IReadOnlyList<CharacterUvRegion> Regions => _regions;

        /// <summary>
        /// Every region on one band of the body, in table order.
        ///
        /// Nothing in the runtime asks for this; the atlas-debug preview and the detail budget do, and
        /// putting the query here is what keeps them reading the same table the builder does instead of
        /// keeping their own copy of "which blocks are a head".
        /// </summary>
        public static List<CharacterUvRegion> RegionsInBand(CharacterUvBand band)
        {
            List<CharacterUvRegion> found = new List<CharacterUvRegion>();
            for (int i = 0; i < _regions.Count; i++)
            {
                if (_regions[i].Band == band)
                {
                    found.Add(_regions[i]);
                }
            }

            return found;
        }

        public static bool TryGet(string name, out CharacterUvRegion region)
        {
            for (int i = 0; i < _regions.Count; i++)
            {
                if (_regions[i].Name == name)
                {
                    region = _regions[i];
                    return true;
                }
            }

            region = default(CharacterUvRegion);
            return false;
        }

        /// <summary>
        /// The forged sheet one surface wears, under <c>Assets/Resources/Art</c>.
        ///
        /// The characters wear their own four sheets rather than the room's four. That is not a
        /// duplication of the paper world: the room's sheets are authored one pattern per face, and the
        /// audit holds them to that (a sheet whose ink is the same everywhere is a room surface, while a
        /// character sheet is only correct when its regions differ from each other). The two cannot be one
        /// file with two contracts, and the room's binding is already gated by
        /// <c>WorldSurfaceLibrary.SheetResource</c>.
        /// </summary>
        public static string SheetResource(CharacterSurface surface)
        {
            switch (surface)
            {
                case CharacterSurface.Skin: return "char_skin";
                case CharacterSurface.Hair: return "char_hair";
                case CharacterSurface.Coat: return "char_coat";
                case CharacterSurface.Shirt: return "char_marks";
                // Dyed by its own material, papered by the coat page: two surfaces, one sheet, because the
                // sheet is a weave and not a garment.
                case CharacterSurface.Bag: return "char_coat";
                default: return null;
            }
        }
    }

    /// <summary>
    /// Region names, as constants rather than loose strings.
    ///
    /// A typo at a call site has to be a compile error: the failure it prevents is a part that silently
    /// keeps the previous region's rectangle, which renders fine, measures fine, and wears the wrong
    /// garment's cloth.
    /// </summary>
    public static class CharacterUvRegions
    {
        public const string Head = "Head";
        public const string Hands = "Hands";
        public const string Boots = "Boots";
        public const string UnderBody = "UnderBody";

        public const string HairMass = "HairMass";
        public const string HairStrands = "HairStrands";
        public const string Bun = "Bun";

        /// <summary>The knot at the back of B's head, and the pin through it: one block, one art.</summary>
        public const string HairTie = "HairTie";

        public const string CoatTorso = "CoatTorso";
        public const string Sleeves = "Sleeves";
        public const string Trousers = "Trousers";
        public const string Skirt = "Skirt";
        public const string Lapels = "Lapels";
        public const string Cuffs = "Cuffs";

        /// <summary>
        /// The backpack's canvas. One block for the whole object — sack, flap, pocket, straps — because the
        /// weave is the same weave wherever it is, and because a second block would cost the atlas a row of
        /// detail it spends better on the face.
        /// </summary>
        public const string Bag = "Bag";

        public const string FaceMarks = "FaceMarks";
        public const string ShirtFront = "ShirtFront";
        public const string CollarTabs = "CollarTabs";
        public const string Buttons = "Buttons";
    }
}
