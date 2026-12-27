using System;
using System.Collections.Generic;
using System.IO;
using PostSchool.Character;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Isolated Unity acceptance test for imported Teacher B and Teacher N (FBX from Blender pipeline).
/// Run in batchmode: Unity.exe -batchmode -quit -executeMethod TeacherImportTest.Run
/// </summary>
public static class TeacherImportTest
{
    private static readonly string OutDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "TeacherTestOutput"));
    private static readonly List<string> Log = new List<string>();
    private static readonly List<string> Failures = new List<string>();

    private static void Say(string msg)
    {
        Log.Add(msg);
        Debug.Log("[TEACHERTEST] " + msg);
    }

    private static bool Check(bool cond, string label)
    {
        if (cond) Say("PASS " + label);
        else { Failures.Add(label); Say("FAIL " + label); }
        return cond;
    }

    public static void Run()
    {
        Directory.CreateDirectory(OutDir);
        TestOne("TeacherB", "Assets/_TeacherBTest/teacher_b_rigged.fbx",
            HumanoidClips.Walk(HumanoidGaits.Teacher(), HumanoidProportions.TeacherB()),
            HumanoidFaceClip.Profile.TeacherBFace());
        TestOne("TeacherN", "Assets/_TeacherNTest/teacher_n_rigged.fbx",
            HumanoidClips.Walk(HumanoidGaits.Teacher(), HumanoidProportions.TeacherN()),
            HumanoidFaceClip.Profile.TeacherNFace());
        Finish();
    }

    private static void TestOne(string tag, string fbxPath, HumanoidClip walkClip, HumanoidFaceClip.Profile faceProfile)
    {
        Say("=== Testing " + tag + " (" + fbxPath + ") ===");
        AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (!Check(prefab != null, tag + ": prefab loaded at " + fbxPath)) return;

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject(tag + "TestRoot");

        SkinnedFigure figure = ImportedCharacterFactory.CreateFromImported(
            prefab, tag, root.transform, Vector3.zero, 0f);
        Check(figure.Skeleton.BoneCount == 26, tag + ": skeleton bone count == 26 (got " + figure.Skeleton.BoneCount + ")");
        Check(figure.Renderer.bones != null && figure.Renderer.bones.Length == 26, tag + ": renderer bones == 26");
        Check(figure.Mesh.vertexCount > 0, tag + ": mesh has vertices (" + figure.Mesh.vertexCount + ")");
        foreach (string expected in new[] { "Hips", "Spine", "Chest", "Neck", "Head", "Jaw", "Thigh_L", "Shin_L", "Foot_L", "Thigh_R", "Shin_R", "Foot_R", "UpperArm_L", "Forearm_L", "Hand_L", "UpperArm_R", "Forearm_R", "Hand_R" })
            Check(figure.Skeleton.IndexOf(expected) >= 0, tag + ": canonical bone present: " + expected);

        int bsCount = figure.Mesh.blendShapeCount;
        var bsNames = new List<string>();
        for (int i = 0; i < bsCount; i++) bsNames.Add(figure.Mesh.GetBlendShapeName(i));
        Check(bsCount == 4, tag + ": blend shape count == 4 (got " + bsCount + ")");
        foreach (string expected in new[] { "Blink_L", "Blink_R", "Brow_Raise", "Mouth_Open" })
            Check(bsNames.Contains(expected), tag + ": blend shape present: " + expected);

        float worst = 0f; int unweighted = 0;
        foreach (BoneWeight4 w in figure.Weights)
        {
            float s = w.weight0 + w.weight1 + w.weight2 + w.weight3;
            if (s <= 0.001f) unweighted++;
            worst = Mathf.Max(worst, Mathf.Abs(s - 1f));
        }
        Check(unweighted == 0, tag + ": no unweighted vertices (got " + unweighted + ")");
        Check(worst < 0.01f, tag + ": weight sums normalized (max error " + worst.ToString("0.000") + ")");

        var lightGo = new GameObject("Sun");
        lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        var sun = lightGo.AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 2.4f;
        var camGo = new GameObject("TestCamera");
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.85f, 0.83f, 0.78f);
        cam.fieldOfView = 40f;

        Shot(cam, tag + "_01_rest_front.png", new Vector3(0f, 0.9f, 3.1f), new Vector3(0f, 0.85f, 0f));

        var animatorGo = new GameObject("AnimatorHost");
        animatorGo.transform.SetParent(root.transform, false);
        var animator = animatorGo.AddComponent<HumanoidAnimator>();
        animator.Initialize(figure);
        Vector3 shinBefore = figure.Bone(HumanoidBones.ShinLeft).position;
        animator.Play(walkClip);
        float walkDist = Vector3.Distance(shinBefore, figure.Bone(HumanoidBones.ShinLeft).position);
        Say(tag + " walk shin dist=" + walkDist.ToString("0.000"));
        Check(walkDist > 0.04f, tag + ": walk shin displacement > 0.04 m (got " + walkDist.ToString("0.000") + ")");
        Shot(cam, tag + "_02_walk_side.png", new Vector3(3.1f, 0.9f, 0f), new Vector3(0f, 0.85f, 0f));

        var sitPose = HumanoidPoses.Rest()
            .With(HumanoidBones.ThighLeft, new Vector3(-82f, 0f, 0f))
            .With(HumanoidBones.ThighRight, new Vector3(-82f, 0f, 0f))
            .With(HumanoidBones.ShinLeft, new Vector3(84f, 0f, 0f))
            .With(HumanoidBones.ShinRight, new Vector3(84f, 0f, 0f));
        animator.ApplyPose(HumanoidPoses.Rest());
        Vector3 shinRest = figure.Bone(HumanoidBones.ShinLeft).position;
        animator.ApplyPose(sitPose);
        float sitDist = Vector3.Distance(shinRest, figure.Bone(HumanoidBones.ShinLeft).position);
        Say(tag + " sit shin dist=" + sitDist.ToString("0.000"));
        Check(sitDist > 0.20f, tag + ": sit shin displacement > 0.20 m (got " + sitDist.ToString("0.000") + ")");
        {
            var baked = new Mesh();
            figure.Renderer.BakeMesh(baked);
            Say(tag + " bake sit bounds size=" + baked.bounds.size);
            Check(baked.bounds.size.z > 0.75f, tag + ": baked sit mesh extends forward (bounds z=" + baked.bounds.size.z.ToString("0.000") + ")");
            UnityEngine.Object.DestroyImmediate(baked);
        }
        Shot(cam, tag + "_03_sit_side.png", new Vector3(3.1f, 0.9f, 0f), new Vector3(0f, 0.85f, 0f));

        animator.ApplyPose(HumanoidPoses.Rest());
        var faceGo = new GameObject("FaceHost");
        faceGo.transform.SetParent(root.transform, false);
        var faceDriver = faceGo.AddComponent<HumanoidFaceDriver>();
        try
        {
            faceDriver.Configure(figure, faceProfile);
        }
        catch (Exception e)
        {
            Failures.Add(tag + ": HumanoidFaceDriver.Configure failed: " + e.Message);
        }
        Check(faceDriver.IsBound, tag + ": HumanoidFaceDriver bound");

        var importedFaceGo = new GameObject("ImportedFaceHost");
        importedFaceGo.transform.SetParent(root.transform, false);
        var importedFace = importedFaceGo.AddComponent<ImportedFaceDriver>();
        importedFace.Configure(figure);
        int iBlinkL = figure.Mesh.GetBlendShapeIndex("Blink_L");
        int iMouth = figure.Mesh.GetBlendShapeIndex("Mouth_Open");
        Check(iBlinkL >= 0 && iMouth >= 0, tag + ": Blink_L/Mouth_Open blend shape indices resolve");

        // Lifecycle create/destroy test
        try
        {
            SkinnedFigure second = ImportedCharacterFactory.CreateFromImported(prefab, tag + "2", root.transform, new Vector3(2f, 0f, 0f), 90f);
            _ = second.Bone(HumanoidBones.Head).position;
            UnityEngine.Object.DestroyImmediate(second.Root.gameObject);
            second.DisposeMesh();
            Check(true, tag + ": create/destroy lifecycle clean");
        }
        catch (Exception e)
        {
            Check(false, tag + ": create/destroy lifecycle failed: " + e.Message);
        }
    }

    private static void Shot(Camera camera, string file, Vector3 pos, Vector3 target, float fov = 40f)
    {
        camera.transform.position = pos;
        camera.transform.LookAt(target, Vector3.up);
        camera.fieldOfView = fov;
        var rt = new RenderTexture(640, 800, 24);
        camera.targetTexture = rt;
        camera.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(640, 800, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 640, 800), 0, 0);
        tex.Apply();
        File.WriteAllBytes(Path.Combine(OutDir, file), tex.EncodeToPNG());
        camera.targetTexture = null;
        RenderTexture.active = null;
        UnityEngine.Object.DestroyImmediate(rt);
        UnityEngine.Object.DestroyImmediate(tex);
    }

    private static void ShotBaked(SkinnedFigure figure, Camera camera, string file, Vector3 pos, Vector3 target, float fov = 40f)
    {
        var baked = new Mesh();
        figure.Renderer.BakeMesh(baked, true);
        var go = new GameObject("BakedShot");
        go.transform.position = figure.Renderer.transform.position;
        go.transform.rotation = figure.Renderer.transform.rotation;
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = baked;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = figure.Renderer.sharedMaterials;
        bool was = figure.Renderer.enabled;
        figure.Renderer.enabled = false;
        Shot(camera, file, pos, target, fov);
        figure.Renderer.enabled = was;
        UnityEngine.Object.DestroyImmediate(go);
        UnityEngine.Object.DestroyImmediate(baked);
    }

    private static void Finish()
    {
        File.WriteAllLines(Path.Combine(OutDir, "teacher_test_log.txt"), Log);
        if (Failures.Count == 0)
        {
            Debug.Log("[TEACHERTEST] PASS: teachers_imported (edit-mode)");
            Debug.Log("[TEACHERTEST] TEACHERTEST_DONE");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        else
        {
            foreach (string f in Failures) Debug.LogError("[TEACHERTEST] TEST FAILURE: " + f);
            Debug.LogError("[TEACHERTEST] TEACHERTEST_FAILED count=" + Failures.Count);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
