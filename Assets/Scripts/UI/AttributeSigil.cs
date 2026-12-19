using PostSchool.Character;
using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui
{
    /// <summary>
    /// One hand-drawn vessel glyph per core attribute: a silhouette that carries the attribute's
    /// identity (square / circle / triangle / diamond / hexagon) and an ink level that carries its
    /// current value (the vessel is filled from the bottom up to value/cap). It is the shared symbol
    /// behind the status rail, the allocation sheet's rows and the dossier's attribute tabs, so the
    /// same mark means the same attribute on every screen.
    ///
    /// The glyph is procedural vertex geometry like <see cref="SheetGraphic"/>: no imported texture,
    /// no sprite sheet, crisp at any resolution. The outline is jittered with a seeded hash so it
    /// reads as drawn rather than plotted; the fill bands are deliberately clean, because they are
    /// a measurement, not a texture. See docs/INGAME_UI.md.
    /// </summary>
    public sealed class AttributeSigil : Graphic
    {
        /// <summary>The five silhouettes. Each is a different half-width function over y in [-1, 1].</summary>
        public enum VesselKind
        {
            /// <summary>体魄: mass, a solid block.</summary>
            Square,

            /// <summary>精神: the interior, a round vessel.</summary>
            Circle,

            /// <summary>智性: structure, tapering to a point.</summary>
            Triangle,

            /// <summary>感知: a cut facet that catches one angle.</summary>
            Diamond,

            /// <summary>想象: a crystal with cut corners.</summary>
            Hexagon,
        }

        [SerializeField] private VesselKind _vessel = VesselKind.Square;
        [SerializeField] private Color _outline = Color.white;
        [SerializeField] private Color _fill = Color.black;
        [SerializeField] private float _fillLevel;
        [SerializeField] private float _strokeWidth = 2f;
        [SerializeField] private int _seed = 1;

        public VesselKind Vessel
        {
            get => _vessel;
            set
            {
                _vessel = value;
                SetVerticesDirty();
            }
        }

        public Color OutlineColor
        {
            get => _outline;
            set
            {
                _outline = value;
                SetVerticesDirty();
            }
        }

        public Color FillColor
        {
            get => _fill;
            set
            {
                _fill = value;
                SetVerticesDirty();
            }
        }

        /// <summary>How full the vessel is, 0 (empty) to 1 (at the provisional cap). Clamped.</summary>
        public float Fill
        {
            get => _fillLevel;
            set
            {
                float clamped = Mathf.Clamp01(value);
                if (Mathf.Approximately(clamped, _fillLevel)) return;
                _fillLevel = clamped;
                SetVerticesDirty();
            }
        }

        public float StrokeWidth
        {
            get => _strokeWidth;
            set
            {
                _strokeWidth = Mathf.Max(0.5f, value);
                SetVerticesDirty();
            }
        }

        public int Seed
        {
            get => _seed;
            set
            {
                _seed = value;
                SetVerticesDirty();
            }
        }

        /// <summary>Which silhouette speaks for an attribute. Stable: it is part of the visual identity.</summary>
        public static VesselKind VesselFor(CoreAttribute attribute)
        {
            switch (attribute)
            {
                case CoreAttribute.Physique: return VesselKind.Square;
                case CoreAttribute.Psyche: return VesselKind.Circle;
                case CoreAttribute.Intellect: return VesselKind.Triangle;
                case CoreAttribute.Perception: return VesselKind.Diamond;
                case CoreAttribute.Imagination: return VesselKind.Hexagon;
                default: throw new System.ArgumentOutOfRangeException(nameof(attribute), attribute, "Unknown core attribute.");
            }
        }

        /// <summary>
        /// Half the silhouette's width at height <paramref name="y"/> (both in -1..1 units). Public so
        /// the shapes can be tested without a scene: a vessel whose outline leaves the -1..1 band would
        /// draw outside its own rect on screen.
        /// </summary>
        public static float HalfWidth(VesselKind vessel, float y)
        {
            float t = Mathf.Clamp(y, -1f, 1f);
            switch (vessel)
            {
                case VesselKind.Square: return 1f;
                case VesselKind.Circle: return Mathf.Sqrt(Mathf.Max(0f, 1f - t * t));
                case VesselKind.Triangle: return (1f - t) * 0.5f;
                case VesselKind.Diamond: return 1f - Mathf.Abs(t);
                case VesselKind.Hexagon:
                    return Mathf.Abs(t) <= 0.5f ? 1f : 1f - 0.8f * (Mathf.Abs(t) - 0.5f);
                default: throw new System.ArgumentOutOfRangeException(nameof(vessel), vessel, "Unknown vessel.");
            }
        }

        public static AttributeSigil Create(Transform parent, string name)
        {
            GameObject sigilObject = new GameObject(
                name, typeof(RectTransform), typeof(CanvasRenderer), typeof(AttributeSigil));
            sigilObject.transform.SetParent(parent, false);
            RectTransform rect = sigilObject.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            AttributeSigil sigil = sigilObject.GetComponent<AttributeSigil>();
            sigil.raycastTarget = false;
            return sigil;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect rect = GetPixelAdjustedRect();
            if (rect.width <= 0f || rect.height <= 0f) return;

            // 0.90 of the half-extent leaves room for the stroke and the pencil jitter, so the mark
            // never leaks past its own rect into the neighbour's row.
            float reach = Mathf.Min(rect.width, rect.height) * 0.5f * 0.90f;
            if (reach <= 1f) return;
            Vector2 center = rect.center;

            Vector2[] outline = BuildOutline();
            Vector2[] world = new Vector2[outline.Length];
            for (int i = 0; i < outline.Length; i++)
            {
                world[i] = center + new Vector2(outline[i].x * reach, outline[i].y * reach);
            }

            for (int i = 0; i < world.Length; i++)
            {
                AddLine(vh, world[i], world[(i + 1) % world.Length], _strokeWidth, _outline);
            }

            if (_fillLevel <= 0.01f) return;

            // Horizontal bands of a known half-width function: the filled region of a convex vessel
            // below a cut line, approximated without a clipping pass.
            float fillTop = -1f + 2f * Mathf.Clamp01(_fillLevel);
            const int Bands = 14;
            for (int band = 0; band < Bands; band++)
            {
                float y0 = -1f + (fillTop + 1f) * (band / (float)Bands);
                float y1 = -1f + (fillTop + 1f) * ((band + 1) / (float)Bands);
                float half0 = HalfWidth(_vessel, y0) * 0.90f;
                float half1 = HalfWidth(_vessel, y1) * 0.90f;
                if (half0 < 0.005f && half1 < 0.005f) continue;

                Vector2 bottomLeft = center + new Vector2(-half0 * reach, y0 * reach);
                Vector2 bottomRight = center + new Vector2(half0 * reach, y0 * reach);
                Vector2 topRight = center + new Vector2(half1 * reach, y1 * reach);
                Vector2 topLeft = center + new Vector2(-half1 * reach, y1 * reach);
                AddQuad(vh, bottomLeft, bottomRight, topRight, topLeft, _fill);
            }
        }

        /// <summary>The jittered outline in -1..1 units: up the right side, back down the left.</summary>
        private Vector2[] BuildOutline()
        {
            const int Steps = 20;
            Vector2[] points = new Vector2[Steps * 2];
            for (int i = 0; i <= Steps; i++)
            {
                float y = -1f + 2f * (i / (float)Steps);
                points[i] = new Vector2(HalfWidth(_vessel, y), y);
            }

            for (int i = 1; i < Steps; i++)
            {
                float y = 1f - 2f * (i / (float)Steps);
                points[Steps + i] = new Vector2(-HalfWidth(_vessel, y), y);
            }

            for (int i = 0; i < points.Length; i++)
            {
                float jitterX = Hash(i * 2 + 1, _seed) * 0.04f;
                float jitterY = Hash(i * 2 + 2, _seed) * 0.03f;
                points[i] = new Vector2(points[i].x + jitterX, points[i].y + jitterY);
            }

            return points;
        }

        /// <summary>Deterministic [-1, 1) noise from an index and the glyph's seed.</summary>
        private static float Hash(int index, int seed)
        {
            float value = Mathf.Sin(index * 12.9898f + seed * 78.233f) * 43758.5453f;
            return (value - Mathf.Floor(value)) * 2f - 1f;
        }

        private static void AddLine(VertexHelper vh, Vector2 from, Vector2 to, float width, Color color)
        {
            Vector2 direction = to - from;
            if (direction.sqrMagnitude < 0.000001f) return;

            Vector2 normal = new Vector2(-direction.y, direction.x).normalized * (width * 0.5f);
            AddQuad(vh, from - normal, to - normal, to + normal, from + normal, color);
        }

        private static void AddQuad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            int start = vh.currentVertCount;
            vh.AddVert(a, color, Vector2.zero);
            vh.AddVert(b, color, Vector2.zero);
            vh.AddVert(c, color, Vector2.zero);
            vh.AddVert(d, color, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start + 2, start + 3, start);
        }
    }
}
