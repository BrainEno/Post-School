using PostSchool.Ui.Design;
using UnityEngine;
using UnityEngine.Rendering;

namespace PostSchool.World
{
    /// <summary>
    /// One lighting language for the classroom: a warm low key light with long, consistent shadows,
    /// a cool window fill, a focused board/projector pool, and a quiet rim on the figure side. It
    /// configures the scene's existing Directional Light rather than replacing the pipeline, and uses
    /// only standard URP lights and RenderSettings. No Bloom, Vignette or Chromatic Aberration is
    /// used to hide a composition problem.
    /// </summary>
    public static class CinematicLightingRig
    {
        public const string RootName = "Cinematic Lighting Rig";

        public static void Configure(Transform owner, ClassroomLayout layout)
        {
            if (owner == null || layout == null) return;
            if (owner.Find(RootName) != null) return; // scene Start is the only caller; stay idempotent.

            Transform rig = new GameObject(RootName).transform;
            rig.SetParent(owner, false);

            Light key = FindOrCreateKeyLight(rig);
            key.type = LightType.Directional;
            key.color = new Color(1f, 0.84f, 0.68f, 1f);
            key.intensity = 1.28f;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.78f;
            key.shadowBias = 0.035f;
            key.shadowNormalBias = 0.35f;
            key.transform.rotation = Quaternion.LookRotation(-VisualIdentity.SunDirection, Vector3.up);
            RenderSettings.sun = key;

            // The three-state probe put the ambient-only room at luma 22 and the figures at 21-24
            // with every fill on: the trilight was carrying a dusk that left nothing for a figure
            // standing three metres from the nearest lamp. Raised across the board (sky x1.15,
            // equator x1.05, ground x1.22 - the ground stays lowest so faces keep their form),
            // this is the source that reaches Q at the far aisle without throwing a pool of light
            // across the floor the way any point fill large enough to find him would.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ClassroomArtPalette.DuskSkyHigh * 1.15f;
            RenderSettings.ambientEquatorColor = ClassroomArtPalette.DuskHaze * 1.05f;
            RenderSettings.ambientGroundColor = ClassroomArtPalette.BuildingNear * 1.22f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = VisualIdentity.WithAlpha(ClassroomArtPalette.DuskHaze, 1f);
            RenderSettings.fogStartDistance = 18f;
            RenderSettings.fogEndDistance = 54f;

            RoomDimensions room = layout.room;
            Light fill = AddLight(rig, "Cool Window Fill", LightType.Point,
                new Vector3(room.MinX + 0.85f, 2.55f, room.centerZ + 1.5f),
                ClassroomArtPalette.Glass, 0.85f, 9.5f);
            fill.shadows = LightShadows.None;

            Light board = AddLight(rig, "Board Focus", LightType.Spot,
                new Vector3(0f, 3.05f, room.MaxZ - 3.0f),
                ClassroomArtPalette.WindowLit, 1.15f, 8.5f);
            board.shadows = LightShadows.None;
            board.spotAngle = 54f;
            board.innerSpotAngle = 34f;
            board.transform.rotation = Quaternion.LookRotation(
                new Vector3(0f, 1.72f, room.MaxZ) - board.transform.position, Vector3.up);

            Light rim = AddLight(rig, "Figure Rim", LightType.Point,
                new Vector3(room.MinX + 2.4f, 2.25f, room.MinZ + 2.2f),
                ClassroomArtPalette.AccentBlue, 0.42f, 5.5f);
            rim.shadows = LightShadows.None;

            // The key comes through the window, so every figure the camera meets is seen from its
            // unlit side: the capture run measured the protagonist's back at mean luma 14 and Q's
            // front at 23 - black paper cut-outs in a room whose walls read at 77% lit. The two
            // point fills cannot save them: the window fill reaches the wake spot at 8 m for 2.5%
            // of its range and the rim for 6%. This is the camera-side fill, and it is directional
            // so it does not fall off with distance: travelling west-north it lands on the backs and
            // fronts the camera actually sees, and it misses the curtain, which faces north - the
            // one accepted frame that must not move.
            Light cameraFill = AddLight(rig, "Camera-side Figure Fill", LightType.Directional,
                Vector3.zero, new Color(1f, 0.9f, 0.8f), 2.2f, 0f);
            cameraFill.transform.rotation = Quaternion.LookRotation(
                new Vector3(-0.46f, -0.16f, 0.87f).normalized, Vector3.up);
            cameraFill.shadows = LightShadows.None;
            cameraFill.renderMode = LightRenderMode.ForcePixel;

            // And a point source behind the south wall, where it cannot touch the north-facing
            // curtain or any accepted fixed-shot frame's subject: through-walls is fine for a
            // non-shadowing light, and it is the one position that faces every figure the camera
            // meets - the protagonist's back at the wake desk and Q's front across the aisle.
            // The capture run is the judge: it measured those two sides at luma 14 and 23 before
            // this light existed, and its thresholds have not moved. Its three-state probe then
            // showed why the first attempt at 2.6 did nothing - URP point lights fall off with the
            // inverse square, so at the wake desk's 5.5 m the old setting delivered 0.09 of its
            // intensity where the window fill, half a metre from the wall it lights, delivers its
            // full value. Eighteen is the same light recalibrated for the distance it has to cross.
            Light doorway = AddLight(rig, "Doorway Figure Fill", LightType.Point,
                new Vector3(0f, 2.6f, room.MinZ - 1.7f), new Color(1f, 0.88f, 0.76f), 24f, 13f);
            doorway.shadows = LightShadows.None;
            doorway.renderMode = LightRenderMode.ForcePixel;
        }

        private static Light FindOrCreateKeyLight(Transform rig)
        {
            if (RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional)
            {
                return RenderSettings.sun;
            }

            foreach (Light candidate in Object.FindObjectsOfType<Light>())
            {
                if (candidate != null && candidate.type == LightType.Directional) return candidate;
            }

            GameObject keyObject = new GameObject("Key Light", typeof(Light));
            keyObject.transform.SetParent(rig, false);
            return keyObject.GetComponent<Light>();
        }

        private static Light AddLight(Transform rig, string name, LightType type, Vector3 position,
            Color color, float intensity, float range)
        {
            GameObject gameObject = new GameObject(name, typeof(Light));
            gameObject.transform.SetParent(rig, false);
            gameObject.transform.position = position;
            Light light = gameObject.GetComponent<Light>();
            light.type = type;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            return light;
        }
    }
}
