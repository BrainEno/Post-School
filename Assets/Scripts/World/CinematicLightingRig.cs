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

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ClassroomArtPalette.DuskSkyHigh * 0.68f;
            RenderSettings.ambientEquatorColor = ClassroomArtPalette.DuskHaze * 0.62f;
            RenderSettings.ambientGroundColor = ClassroomArtPalette.BuildingNear * 0.72f;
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
