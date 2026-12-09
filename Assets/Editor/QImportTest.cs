using System;
using System.Collections.Generic;
using System.IO;
using PostSchool.Character;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Stage-2 isolated Unity test for the imported Q (FBX from the Blender pipeline).
/// Run in batchmode: Unity.exe -batchmode -quit -executeMethod QImportTest.Run
/// Writes screenshots + a JSON result under Production/Tests/unity_shots.
/// Does not touch any existing scene or character.
/// </summary>
public static class QImportTest
{
    private const string FbxPath = "Assets/_QTest/q_rigged.fbx";
    // Portable: <project>/QTestOutput (no machine-specific absolute paths).
    private static readonly string OutDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "QTestOutput"));
    private static readonly List<string> Log = new List<string>();
    private static readonly List<string> Failures = new List<string>();

    private static void Say(string msg)
    {
        Log.Add(msg);
        Debug.Log("[QTEST] " + msg);
    }

    /// <summary>Records a named assertion. Any failure makes Finish() report
    /// QTEST_FAILED and exit non-zero in batchmode; success is never assumed.</summary>
    private static bool Check(bool cond, string label)
    {
        if (cond)
        {
            Say("PASS " + label);
        }
        else
        {
            Failures.Add(label);
            Say("FAIL " + label);
        }
        return cond;
    }

    public static void Run()
    {
        Directory.CreateDirectory(OutDir);
        AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (prefab == null) { Failures.Add("prefab not found at " + FbxPath); Say("FAIL prefab not found at " + FbxPath); Finish(1); return; }
        Say("prefab loaded: " + prefab.name);

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var testRoot = new GameObject("QTestRoot");

        SkinnedFigure figure = ImportedCharacterFactory.CreateFromImported(
            prefab, "Q", testRoot.transform, Vector3.zero, 0f);
        Say("figure created: bones=" + figure.Skeleton.BoneCount +
            " names=" + string.Join(",", figure.Skeleton.BoneNames));
        Say("renderer bones=" + (figure.Renderer.bones != null ? figure.Renderer.bones.Length.ToString() : "null") +
            " mesh verts=" + figure.Mesh.vertexCount + " materials=" + figure.Renderer.sharedMaterials.Length);
        Say("mesh bounds centre=" + figure.Mesh.bounds.center + " size=" + figure.Mesh.bounds.size);
        Check(figure.Skeleton.BoneCount == 26, "skeleton bone count == 26 (got " + figure.Skeleton.BoneCount + ")");
        Check(figure.Renderer.bones != null && figure.Renderer.bones.Length == 26, "renderer bones == 26");
        Check(figure.Mesh.vertexCount > 0, "mesh has vertices");
        foreach (string expected in new[] { "Hips", "Spine", "Chest", "Neck", "Head", "Jaw", "Thigh_L", "Shin_L", "Foot_L", "Thigh_R", "Shin_R", "Foot_R", "UpperArm_L", "Forearm_L", "Hand_L", "UpperArm_R", "Forearm_R", "Hand_R" })
            Check(figure.Skeleton.IndexOf(expected) >= 0, "canonical bone present: " + expected);

        int bsCount = figure.Mesh.blendShapeCount;
        var bsNames = new List<string>();
        for (int i = 0; i < bsCount; i++) bsNames.Add(figure.Mesh.GetBlendShapeName(i));
        Say("blendshapes=" + bsCount + " [" + string.Join(",", bsNames) + "]");
        Check(bsCount == 4, "blend shape count == 4 (got " + bsCount + ")");
        foreach (string expected in new[] { "Blink_L", "Blink_R", "Brow_Raise", "Mouth_Open" })
            Check(bsNames.Contains(expected), "blend shape present: " + expected);

        // Weight sanity over the remapped weights.
        float worst = 0f; int unweighted = 0;
        foreach (BoneWeight4 w in figure.Weights)
        {
            float s = w.weight0 + w.weight1 + w.weight2 + w.weight3;
            if (s <= 0.001f) unweighted++;
            worst = Mathf.Max(worst, Mathf.Abs(s - 1f));
        }
        Say("weights: unweighted=" + unweighted + " maxSumError=" + worst.ToString("0.000"));
        Check(unweighted == 0, "no unweighted vertices (got " + unweighted + ")");
        Check(worst < 0.01f, "weight sums normalized (max error " + worst.ToString("0.000") + ")");

        // Lighting + camera for the shots.
        var lightGo = new GameObject("Sun");
        lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        var sun = lightGo.AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 2.5f;
        var camGo = new GameObject("TestCamera");
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.85f, 0.83f, 0.78f);
        cam.fieldOfView = 40f;

        // Rest shot (front = +Z of the figure root after factory yaw 0; try both if flat).
        Shot(camera: cam, file: "01_rest_front.png", pos: new Vector3(0f, 1.0f, 3.4f), target: new Vector3(0f, 0.9f, 0f));

        // HumanoidAnimator through supplied clips.
        var animatorGo = new GameObject("AnimatorHost");
        animatorGo.transform.SetParent(testRoot.transform, false);
        var animator = animatorGo.AddComponent<HumanoidAnimator>();
        animator.Initialize(figure);
        Vector3 shinBefore = figure.Bone(HumanoidBones.ShinLeft).position;
        animator.Play(HumanoidClips.ClassmateWalk());
        Vector3 shinAfterWalkPose = figure.Bone(HumanoidBones.ShinLeft).position;
        float walkDist = Vector3.Distance(shinBefore, shinAfterWalkPose);
        Say("animator walk: shin moved (initial evaluate) dist=" + walkDist.ToString("0.000"));
        Check(walkDist > 0.05f, "walk shin displacement > 0.05 m (got " + walkDist.ToString("0.000") + ")");
        Shot(camera: cam, file: "02_walkcanonical_front.png", pos: new Vector3(0f, 1.0f, 3.4f), target: new Vector3(0f, 0.9f, 0f));
        ShotBaked(figure, cam, "03_walkcanonical_side.png", new Vector3(3.4f, 1.0f, 0f), new Vector3(0f, 0.9f, 0f));

        // Idle + a sit-like pose built from the existing pose vocabulary.
        animator.Play(HumanoidClips.ClassmateIdle());
        Shot(camera: cam, file: "04_idle_side.png", pos: new Vector3(3.4f, 1.0f, 0f), target: new Vector3(0f, 0.9f, 0f));
        var sitPose = HumanoidPoses.Rest()
            .With(HumanoidBones.ThighLeft, new Vector3(-82f, 0f, 0f))
            .With(HumanoidBones.ThighRight, new Vector3(-82f, 0f, 0f))
            .With(HumanoidBones.ShinLeft, new Vector3(84f, 0f, 0f))
            .With(HumanoidBones.ShinRight, new Vector3(84f, 0f, 0f));
        Vector3 shinRest = figure.Bone(HumanoidBones.ShinLeft).position;
        animator.ApplyPose(sitPose);
        Vector3 shinSit = figure.Bone(HumanoidBones.ShinLeft).position;
        float sitDist = Vector3.Distance(shinRest, shinSit);
        Say("sit pose: shin dist=" + sitDist.ToString("0.000") + " shinSit=" + shinSit);
        Check(sitDist > 0.20f, "sit shin displacement > 0.20 m (got " + sitDist.ToString("0.000") + ")");
        // Force GPU skinning evaluation in edit mode and measure a real shin vertex.
        {
            var baked = new Mesh();
            figure.Renderer.BakeMesh(baked);
            Vector3[] bindVerts = figure.BindVertices;
            int vi = -1; float best = float.MaxValue;
            Vector3 shinRestLocal = figure.Renderer.transform.InverseTransformPoint(shinRest);
            for (int i = 0; i < bindVerts.Length; i++)
            {
                float d = Vector3.Distance(bindVerts[i], shinRestLocal);
                if (d < best) { best = d; vi = i; }
            }
            Vector3 bakedPos = baked.vertices[vi];
            Say("bake sit: shin vertex " + vi + " bind=" + bindVerts[vi] + " baked(local)=" + bakedPos +
                " bakedBoundsSize=" + baked.bounds.size);
            Check(baked.bounds.size.z > 1.0f, "baked sit mesh extends forward (bounds z=" + baked.bounds.size.z.ToString("0.000") + ")");
            UnityEngine.Object.DestroyImmediate(baked);
        }
        ShotBaked(figure, cam, "05_sit_side.png", new Vector3(3.4f, 1.0f, 0f), new Vector3(0f, 0.9f, 0f));

        // Face: existing HumanoidFaceDriver (jaw/eye bones) + blend shapes.
        animator.ApplyPose(HumanoidPoses.Rest());
        var faceGo = new GameObject("FaceHost");
        faceGo.transform.SetParent(testRoot.transform, false);
        var faceDriver = faceGo.AddComponent<HumanoidFaceDriver>();
        try
        {
            faceDriver.Configure(figure, HumanoidFaceClip.Profile.QFace());
            Say("HumanoidFaceDriver.Configure OK, IsBound=" + faceDriver.IsBound);
        }
        catch (Exception e)
        {
            Failures.Add("HumanoidFaceDriver.Configure failed: " + e.Message);
            Say("HumanoidFaceDriver.Configure FAILED: " + e.Message);
        }
        Check(faceDriver.IsBound, "HumanoidFaceDriver bound after Configure");
        var importedFaceGo = new GameObject("ImportedFaceHost");
        importedFaceGo.transform.SetParent(testRoot.transform, false);
        var importedFace = importedFaceGo.AddComponent<ImportedFaceDriver>();
        importedFace.Configure(figure);
        int iBlinkL = figure.Mesh.GetBlendShapeIndex("Blink_L");
        int iMouth = figure.Mesh.GetBlendShapeIndex("Mouth_Open");
        Say("blendshape indices Blink_L=" + iBlinkL + " Mouth_Open=" + iMouth);
        Check(iBlinkL >= 0 && iMouth >= 0, "Blink_L/Mouth_Open blend shape indices resolve");
        figure.Renderer.SetBlendShapeWeight(iMouth, 85f);
        Shot(camera: cam, file: "06_face_mouth.png", pos: new Vector3(0f, 1.62f, 0.9f), target: new Vector3(0f, 1.58f, 0f), fov: 38f);
        figure.Renderer.SetBlendShapeWeight(iMouth, 0f);
        if (iBlinkL >= 0)
        {
            figure.Renderer.SetBlendShapeWeight(iBlinkL, 100f);
            int iBlinkR = figure.Mesh.GetBlendShapeIndex("Blink_R");
            if (iBlinkR >= 0) figure.Renderer.SetBlendShapeWeight(iBlinkR, 100f);
        }
        ShotBaked(figure, cam, "07_face_blink.png", new Vector3(0f, 1.62f, 0.9f), new Vector3(0f, 1.58f, 0f), fov: 38f);
        {
            var baked = new Mesh();
            figure.Renderer.BakeMesh(baked);
            var eyeLocal = figure.Renderer.transform.InverseTransformPoint(figure.Bone(HumanoidBones.EyeLeft).position);
            int vi = -1; float best = float.MaxValue;
            Vector3[] bv = figure.BindVertices;
            for (int i = 0; i < bv.Length; i++)
            {
                float d = Vector3.Distance(bv[i], eyeLocal);
                if (d < best) { best = d; vi = i; }
            }
            Say("bake blink: eye vertex " + vi + " bind=" + bv[vi] + " baked=" + baked.vertices[vi] +
                " delta=" + (baked.vertices[vi] - bv[vi]));
            UnityEngine.Object.DestroyImmediate(baked);
        }

        // Lifecycle: second create + destroy cycle must not throw.
        try
        {
            SkinnedFigure second = ImportedCharacterFactory.CreateFromImported(prefab, "Q2", testRoot.transform, new Vector3(2f, 0f, 0f), 90f);
            AnimatorHostFix(second);
            Say("second figure created OK bones=" + second.Skeleton.BoneCount);
            UnityEngine.Object.DestroyImmediate(second.Root);
            second.DisposeMesh();
            Say("second figure destroyed + disposed OK");
        }
        catch (Exception e)
        {
            Failures.Add("second create/destroy lifecycle failed: " + e.Message);
            Say("lifecycle FAILED: " + e);
        }

        EditorSceneManager.SaveScene(scene, "Assets/_QTest/QTestScene.unity");
        Say("scene saved Assets/_QTest/QTestScene.unity");
        Finish(0);
    }

    private static void AnimatorHostFix(SkinnedFigure figure)
    {
        // Touch a few bone transforms to prove the hierarchy is live.
        _ = figure.Bone(HumanoidBones.Head).position;
        _ = figure.Bone(HumanoidBones.HandRight).position;
    }

    /// <summary>Bakes the current skinned pose (forces evaluation in edit mode) and renders that.</summary>
    private static void ShotBaked(SkinnedFigure figure, Camera camera, string file, Vector3 pos, Vector3 target, float fov = 40f)
    {
        var baked = new Mesh();
        figure.Renderer.BakeMesh(baked, true);
        var go = new GameObject("BakedShot");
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

    private static void Shot(Camera camera, string file, Vector3 pos, Vector3 target, float fov = 40f)
    {
        camera.transform.position = pos;
        camera.transform.LookAt(target);
        camera.fieldOfView = fov;
        var rt = new RenderTexture(800, 1000, 24);
        var prev = RenderTexture.active;
        camera.targetTexture = rt;
        camera.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(800, 1000, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 800, 1000), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        camera.targetTexture = null;
        try
        {
            string outPath = Path.Combine(OutDir, file);
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            Check(File.Exists(outPath) && new FileInfo(outPath).Length > 0, "screenshot written: " + file);
        }
        catch (Exception e)
        {
            Failures.Add("screenshot write failed: " + file + ": " + e.Message);
            Say("shot FAILED " + file + ": " + e.Message);
        }
        UnityEngine.Object.DestroyImmediate(rt);
        UnityEngine.Object.DestroyImmediate(tex);
        Say("shot " + file);
    }

    /// <summary>Play-mode entry: builds the same rig, attaches QPlayTestRunner, enters play mode.
    /// Batchmode then quits when the runner stops play mode (-quit).</summary>
    public static void RunPlay()
    {
        Directory.CreateDirectory(OutDir);
        AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (prefab == null) { Failures.Add("prefab not found at " + FbxPath); Say("FAIL prefab not found at " + FbxPath); Finish(1); return; }
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var testRoot = new GameObject("QTestRoot");
        // Figure is created inside play mode by QPlayTestRunner.Start (see there).
        var lightGo = new GameObject("Sun");
        lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        var sun = lightGo.AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 2.5f;
        var camGo = new GameObject("TestCamera");
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.85f, 0.83f, 0.78f);
        cam.fieldOfView = 40f;
        var animatorGo = new GameObject("AnimatorHost");
        animatorGo.transform.SetParent(testRoot.transform, false);
        var animator = animatorGo.AddComponent<HumanoidAnimator>();
        var runner = animatorGo.AddComponent<QPlayTestRunner>();
        runner.Prefab = prefab;
        runner.Animator = animator;
        runner.Cam = cam;
        Say("playmode setup done, entering play mode");
        EditorApplication.isPlaying = true;
    }

    private static void Finish(int code)
    {
        bool failed = code != 0 || Failures.Count > 0;
        if (failed)
        {
            foreach (string failure in Failures)
            {
                Log.Add("TEST FAILURE: " + failure);
                Debug.LogError("[QTEST] TEST FAILURE: " + failure);
            }
            Log.Add("QTEST_FAILED count=" + Failures.Count);
            File.WriteAllLines(Path.Combine(OutDir, "unity_test_log.txt"), Log.ToArray());
            Debug.LogError("[QTEST] QTEST_FAILED count=" + Failures.Count);
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(1);
            }
            throw new Exception("QImportTest failed: " + string.Join("; ", Failures.ToArray()));
        }
        Log.Add("PASS: q_imported (edit-mode)");
        Log.Add("QTEST_DONE");
        File.WriteAllLines(Path.Combine(OutDir, "unity_test_log.txt"), Log.ToArray());
        Debug.Log("[QTEST] DONE code=0");
    }
}
