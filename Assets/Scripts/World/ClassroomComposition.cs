using UnityEngine;

namespace PostSchool.World
{
    /// <summary>
    /// A second, deliberately small layer over the existing 24-seat classroom: hard-edged colour
    /// planes, printed sheets, concrete datum bands and ink contours. It does not add new furniture,
    /// collision, narrative props or a new scene. Its job is to make the room's fixed compositions
    /// read as a composed collage rather than as untextured grey-box slabs.
    ///
    /// Every surface comes from <see cref="IClassroomSurfaceProvider"/> and therefore from the three
    /// reusable material families in <see cref="WorldSurfaceLibrary"/>. No external asset is loaded.
    /// </summary>
    public static class ClassroomComposition
    {
        public static void Build(Transform root, ClassroomLayout layout, IClassroomSurfaceProvider surfaces)
        {
            if (root == null || layout == null || surfaces == null) return;

            Transform group = new GameObject("Authored Composition Planes").transform;
            group.SetParent(root, false);

            RoomDimensions room = layout.room;
            Material rose = surfaces.Surface(SurfaceRole.RosePlane);
            Material blue = surfaces.Surface(SurfaceRole.BluePlane);
            Material ochre = surfaces.Surface(SurfaceRole.OchrePlane);
            Material ink = surfaces.Surface(SurfaceRole.PaintedInk);
            Material printed = surfaces.Surface(SurfaceRole.PrintedSheet);
            Material concrete = surfaces.Surface(SurfaceRole.ConcreteCast);

            // The back wall's authority end: two flat colour wings that leave the blackboard and the
            // staff door completely clear. Ink contours are geometry, not a post-process outline.
            float backZ = room.MaxZ - 0.16f;
            DecorativeBox(group, "Back Panel West", new Vector3(-4.35f, 2.08f, backZ),
                new Vector3(2.25f, 2.38f, 0.03f), rose);
            DecorativeBox(group, "Back Panel East", new Vector3(4.35f, 2.08f, backZ),
                new Vector3(2.25f, 2.38f, 0.03f), blue);
            DecorativeBox(group, "West Panel Ink Top", new Vector3(-4.35f, 3.27f, backZ - 0.02f),
                new Vector3(2.30f, 0.035f, 0.02f), ink);
            DecorativeBox(group, "East Panel Ink Top", new Vector3(4.35f, 3.27f, backZ - 0.02f),
                new Vector3(2.30f, 0.035f, 0.02f), ink);
            DecorativeBox(group, "West Panel Ink Foot", new Vector3(-4.35f, 0.89f, backZ - 0.02f),
                new Vector3(2.30f, 0.035f, 0.02f), ink);
            DecorativeBox(group, "East Panel Ink Foot", new Vector3(4.35f, 0.89f, backZ - 0.02f),
                new Vector3(2.30f, 0.035f, 0.02f), ink);

            // Concrete datum below the board. This is the third material family in one glance: the
            // broad floor/wall value map against flat painted wings and a printed sheet.
            DecorativeBox(group, "Concrete Datum", new Vector3(0f, 0.44f, backZ - 0.03f),
                new Vector3(room.width - 0.45f, 0.88f, 0.04f), concrete);
            DecorativeBox(group, "Ochre Datum Line", new Vector3(0f, 0.91f, backZ - 0.06f),
                new Vector3(room.width - 0.45f, 0.035f, 0.02f), ochre);

            // A printed timetable, tipped two degrees; a projected blank sheet over the board's empty
            // right third; both use the same grid-paper family as the exercise books.
            DecorativeBox(group, "Printed Timetable", new Vector3(-4.35f, 2.14f, backZ - 0.035f),
                new Vector3(0.82f, 1.16f, 0.018f), printed, Quaternion.Euler(0f, 0f, -2f));
            float boardCenterY = layout.blackboard.sillHeight + layout.blackboard.height * 0.5f;
            DecorativeBox(group, "Projection Sheet", new Vector3(2.02f, boardCenterY + 0.10f, room.MaxZ - 0.145f),
                new Vector3(1.24f, 1.52f, 0.012f), printed, Quaternion.Euler(0f, 0f, 1.4f));
            DecorativeBox(group, "Projection Sheet Ink Edge", new Vector3(2.02f, boardCenterY + 0.87f, room.MaxZ - 0.16f),
                new Vector3(1.28f, 0.025f, 0.012f), ink, Quaternion.Euler(0f, 0f, 1.4f));

            // A high painted band on the unopened east wall. It sits above the existing chalk marks and
            // gives the window-bay and follow shots one deliberate horizontal colour relationship.
            DecorativeBox(group, "East Painted Band", new Vector3(room.MaxX - 0.035f, 2.42f, 5.4f),
                new Vector3(0.02f, 0.82f, 6.6f), ink);
            DecorativeBox(group, "East Ochre Rule", new Vector3(room.MaxX - 0.055f, 2.00f, 5.4f),
                new Vector3(0.024f, 0.035f, 6.6f), ochre);

            // Two floor datum lines and one loose printed card: composition lines the fixed cameras
            // can actually resolve, not more props scattered into the walking lane.
            DecorativeBox(group, "Floor Concrete Line A", new Vector3(0f, 0.014f, 2.15f),
                new Vector3(room.width - 1.1f, 0.008f, 0.18f), concrete);
            DecorativeBox(group, "Floor Concrete Line B", new Vector3(0f, 0.014f, 7.75f),
                new Vector3(room.width - 1.1f, 0.008f, 0.18f), concrete);
            DecorativeBox(group, "Printed Floor Card", new Vector3(2.85f, 0.016f, 5.3f),
                new Vector3(0.72f, 0.008f, 1.02f), printed, Quaternion.Euler(0f, 0f, 2f));

            // The podium receives a low concrete plinth. It reads as mass at the board shot instead
            // of adding another object to count as decoration.
            PodiumPlacement podium = layout.podium;
            DecorativeBox(group, "Podium Concrete Plinth",
                new Vector3(podium.positionX, 0.16f, podium.positionZ),
                new Vector3(podium.width + 0.34f, 0.32f, podium.depth + 0.24f), concrete);
        }

        private static GameObject DecorativeBox(Transform parent, string name, Vector3 position,
            Vector3 size, Material material, Quaternion? rotation = null)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            if (rotation.HasValue) box.transform.localRotation = rotation.Value;

            Renderer renderer = box.GetComponent<Renderer>();
            if (renderer != null) renderer.sharedMaterial = material;

            Collider collider = box.GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying) Object.Destroy(collider);
                else Object.DestroyImmediate(collider);
            }

            return box;
        }
    }
}
