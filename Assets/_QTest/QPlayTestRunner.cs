using System.Collections.Generic;
using System.IO;
using PostSchool.Character;
using UnityEngine;

/// <summary>
/// Play-mode half of the stage-2 Unity test: drives the imported Q through
/// HumanoidAnimator poses frame by frame and captures real rendered shots
/// (edit-mode Camera.Render does not refresh GPU skinning, hence this).
/// </summary>
public class QPlayTestRunner : MonoBehaviour
{
    public SkinnedFigure Figure;
    public HumanoidAnimator Animator;
    public Camera Cam;

    // Portable: <project>/QTestOutput, same location as the editor test.
    private static readonly string OutDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "QTestOutput"));
    private readonly List<string> _log = new List<string>();
    private int _frame;

    public GameObject Prefab;

    private void Start()
    {
        // SkinnedFigure is not serializable across play-mode entry and
        // HumanoidAnimator._figure is likewise lost, so the figure must be
        // (re)created and the animator initialized here, in play mode.
        if (Prefab != null && Animator != null)
        {
            Figure = ImportedCharacterFactory.CreateFromImported(
                Prefab, "Q", transform.parent, Vector3.zero, 0f);
            Animator.Initialize(Figure);
            Say("figure created + animator initialized in play mode, bones=" + Figure.Skeleton.BoneCount);
        }
        else
        {
            Say("START FAILED prefab=" + (Prefab != null) + " animator=" + (Animator != null));
        }
    }

    private void Say(string msg)
    {
        _log.Add(msg);
        Debug.Log("[QPLAY] " + msg);
    }

    private void Shot(string file, Vector3 pos, Vector3 target, float fov = 40f)
    {
        Cam.transform.position = pos;
        Cam.transform.LookAt(target);
        Cam.fieldOfView = fov;
        var rt = new RenderTexture(800, 1000, 24);
        var prev = RenderTexture.active;
        Cam.targetTexture = rt;
        Cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(800, 1000, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 800, 1000), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        Cam.targetTexture = null;
        Directory.CreateDirectory(OutDir);
        File.WriteAllBytes(Path.Combine(OutDir, file), tex.EncodeToPNG());
        Destroy(rt);
        Destroy(tex);
        Say("shot " + file);
    }

    private void Update()
    {
        _frame++;
        if (_frame == 5)
        {
            Shot("p01_rest_front.png", new Vector3(0f, 1.0f, 3.4f), new Vector3(0f, 0.9f, 0f));
            Animator.Play(HumanoidClips.ClassmateWalk());
            Say("playing ClassmateWalk");
        }
        else if (_frame == 30)
        {
            Vector3 shin = Figure.Bone(HumanoidBones.ShinLeft).position;
            Say("walk frame30 shin=" + shin);
            Shot("p02_walk_side.png", new Vector3(3.4f, 1.0f, 0f), new Vector3(0f, 0.9f, 0f));
            Shot("p03_walk_front.png", new Vector3(0f, 1.0f, 3.4f), new Vector3(0f, 0.9f, 0f));
        }
        else if (_frame == 35)
        {
            var sit = HumanoidPoses.Rest()
                .With(HumanoidBones.ThighLeft, new Vector3(-82f, 0f, 0f))
                .With(HumanoidBones.ThighRight, new Vector3(-82f, 0f, 0f))
                .With(HumanoidBones.ShinLeft, new Vector3(84f, 0f, 0f))
                .With(HumanoidBones.ShinRight, new Vector3(84f, 0f, 0f));
            Animator.ApplyPose(sit);
            Say("applied sit pose, shin=" + Figure.Bone(HumanoidBones.ShinLeft).position);
        }
        else if (_frame == 55)
        {
            Shot("p04_sit_side.png", new Vector3(3.4f, 1.0f, 0f), new Vector3(0f, 0.9f, 0f));
            Animator.ApplyPose(HumanoidPoses.Rest());
            int iBlinkL = Figure.Mesh.GetBlendShapeIndex("Blink_L");
            int iBlinkR = Figure.Mesh.GetBlendShapeIndex("Blink_R");
            int iMouth = Figure.Mesh.GetBlendShapeIndex("Mouth_Open");
            if (iBlinkL >= 0) Figure.Renderer.SetBlendShapeWeight(iBlinkL, 100f);
            if (iBlinkR >= 0) Figure.Renderer.SetBlendShapeWeight(iBlinkR, 100f);
            Say("blink weights set L=" + iBlinkL + " R=" + iBlinkR);
        }
        else if (_frame == 75)
        {
            Shot("p05_face_blink.png", new Vector3(0f, 1.62f, 0.9f), new Vector3(0f, 1.58f, 0f), 38f);
            int iBlinkL = Figure.Mesh.GetBlendShapeIndex("Blink_L");
            int iBlinkR = Figure.Mesh.GetBlendShapeIndex("Blink_R");
            int iMouth = Figure.Mesh.GetBlendShapeIndex("Mouth_Open");
            if (iBlinkL >= 0) Figure.Renderer.SetBlendShapeWeight(iBlinkL, 0f);
            if (iBlinkR >= 0) Figure.Renderer.SetBlendShapeWeight(iBlinkR, 0f);
            if (iMouth >= 0) Figure.Renderer.SetBlendShapeWeight(iMouth, 85f);
        }
        else if (_frame == 95)
        {
            Shot("p06_face_mouth.png", new Vector3(0f, 1.62f, 0.9f), new Vector3(0f, 1.58f, 0f), 38f);
            Say("QPLAY_DONE frames=" + _frame);
            File.WriteAllLines(Path.Combine(OutDir, "unity_playmode_log.txt"), _log.ToArray());
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
    }
}
