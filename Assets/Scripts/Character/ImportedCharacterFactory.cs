using System;
using System.Collections.Generic;
using UnityEngine;

namespace PostSchool.Character
{
    /// <summary>
    /// Adapter: an externally rigged FBX figure (Blender pipeline, see
    /// Production/q/BONE_MAPPING.md) presented to the existing procedural
    /// animation system as a <see cref="SkinnedFigure"/>.
    ///
    /// Why the wrapper pivots (the load-bearing detail):
    /// HumanoidPose.ApplyClean calls HumanoidRig.ResetToRest, which sets every
    /// bone's localRotation to identity. That is correct for the procedural
    /// rig (its rest rotation IS identity) and destructive for an imported
    /// rig (Blender bone rolls are baked into local rotations). So this
    /// factory inserts one wrapper Transform per canonical bone:
    ///   - wrapper world rotation = identity, world position = the imported
    ///     bone's joint position, local rotation = identity at rest;
    ///   - the imported bone is reparented under its wrapper with its world
    ///     transform preserved, so at rest the skinned mesh is unchanged;
    ///   - poses then rotate wrappers exactly as they rotate procedural
    ///     bones, and the imported subtree follows.
    /// Renderer.bones are the wrappers and mesh.bindposes are recomputed
    /// with ProceduralSkeleton.BindPoses, mirroring SkinnedCharacterBuilder.
    /// The imported bones are renamed with a "_src" suffix so name lookups
    /// (ProceduralSkeleton) can never hit them instead of the wrappers.
    ///
    /// Lid_L/Lid_R do not exist in the imported rig: empty dummy wrappers
    /// are created under Head so HumanoidFaceClip.Bind succeeds; visible
    /// eyelid motion comes from mesh blend shapes via ImportedFaceDriver.
    /// Bones with no canonical name (Toe_*, Spine_01/02, Root) stay in the
    /// hierarchy under their nearest mapped ancestor and their vertex
    /// weights fold onto that ancestor's wrapper.
    ///
    /// Resource note: the source mesh is copied once per Create (bindposes
    /// and weights are reordered on the copy). Call SkinnedFigure.DisposeMesh
    /// and destroy the root GameObject to release it.
    /// </summary>
    public static class ImportedCharacterFactory
    {
        /// <summary>Post School canonical bone -> imported FBX bone name.</summary>
        public static readonly Dictionary<string, string> BoneMap = new Dictionary<string, string>
        {
            { HumanoidBones.Hips,         "Pelvis" },
            { HumanoidBones.Spine,        "Spine" },
            { HumanoidBones.Chest,        "Chest" },
            { HumanoidBones.Neck,         "Neck" },
            { HumanoidBones.Head,         "Head" },
            { HumanoidBones.Jaw,          "Jaw" },
            { HumanoidBones.EyeLeft,      "Eye_L" },
            { HumanoidBones.EyeRight,     "Eye_R" },
            { HumanoidBones.ShoulderLeft, "Clavicle_L" },
            { HumanoidBones.UpperArmLeft, "UpperArm_L" },
            { HumanoidBones.ForearmLeft,  "Forearm_L" },
            { HumanoidBones.HandLeft,     "Hand_L" },
            { HumanoidBones.FingersLeft,  "Fingers_L" },
            { HumanoidBones.ShoulderRight,"Clavicle_R" },
            { HumanoidBones.UpperArmRight,"UpperArm_R" },
            { HumanoidBones.ForearmRight, "Forearm_R" },
            { HumanoidBones.HandRight,    "Hand_R" },
            { HumanoidBones.FingersRight, "Fingers_R" },
            { HumanoidBones.ThighLeft,    "Thigh_L" },
            { HumanoidBones.ShinLeft,     "Shin_L" },
            { HumanoidBones.FootLeft,     "Foot_L" },
            { HumanoidBones.ThighRight,   "Thigh_R" },
            { HumanoidBones.ShinRight,    "Shin_R" },
            { HumanoidBones.FootRight,    "Foot_R" },
        };

        /// <summary>Imported bones with no canonical name, folded to a canonical ancestor.</summary>
        private static readonly Dictionary<string, string> FoldToCanonical = new Dictionary<string, string>
        {
            { "Toe_L", HumanoidBones.FootLeft }, { "Toe_R", HumanoidBones.FootRight },
            { "Spine_01", HumanoidBones.Spine }, { "Spine_02", HumanoidBones.Chest },
            { "Root", HumanoidBones.Hips },
        };

        public static SkinnedFigure CreateFromImported(
            GameObject importedPrefab, string objectName, Transform parent,
            Vector3 localPosition, float yawDegrees)
        {
            if (importedPrefab == null) throw new ArgumentNullException(nameof(importedPrefab));

            GameObject root = new GameObject("Imported " + objectName);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;
            root.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);

            GameObject instance = UnityEngine.Object.Instantiate(importedPrefab);
            instance.transform.SetParent(root.transform, false);

            SkinnedMeshRenderer source = instance.GetComponentInChildren<SkinnedMeshRenderer>();
            if (source == null || source.sharedMesh == null)
                throw new InvalidOperationException("Imported prefab has no SkinnedMeshRenderer.");

            // Capture imported bones by their original names before any rename.
            var importedByName = new Dictionary<string, Transform>();
            CollectNamed(instance.transform, importedByName);
            Transform[] importedBones = source.bones;
            var importedNameByBone = new Dictionary<Transform, string>();
            if (importedBones != null)
                foreach (Transform b in importedBones)
                    if (b != null) importedNameByBone[b] = b.name;

            // Create canonical wrappers in canonical order.
            var wrapperByCanonical = new Dictionary<string, Transform>();
            var presentCanonical = new List<string>();
            foreach (string canonical in HumanoidBones.All)
            {
                Transform imported = null;
                if (BoneMap.TryGetValue(canonical, out string importedName))
                    importedByName.TryGetValue(importedName, out imported);

                bool isLid = canonical == HumanoidBones.LidLeft || canonical == HumanoidBones.LidRight;
                if (imported == null && !isLid) continue;

                var wrapper = new GameObject(canonical);
                string parentCanonical = HumanoidBones.ParentOf(canonical);
                Transform parentTransform = instance.transform;
                if (parentCanonical != null &&
                    wrapperByCanonical.TryGetValue(parentCanonical, out Transform parentWrapper))
                    parentTransform = parentWrapper;
                wrapper.transform.SetParent(parentTransform, false);

                if (imported != null)
                {
                    wrapper.transform.position = imported.position;
                    wrapper.transform.rotation = Quaternion.identity;
                }
                else // lid dummy: sit just above the matching eye wrapper
                {
                    string eye = canonical == HumanoidBones.LidLeft ? HumanoidBones.EyeLeft : HumanoidBones.EyeRight;
                    if (wrapperByCanonical.TryGetValue(eye, out Transform eyeWrapper))
                    {
                        wrapper.transform.position = eyeWrapper.position + Vector3.up * 0.012f;
                        wrapper.transform.rotation = Quaternion.identity;
                    }
                }
                wrapperByCanonical[canonical] = wrapper.transform;
                presentCanonical.Add(canonical);
            }

            // Reparent imported bones under wrappers, preserving world transforms;
            // rename them so ProceduralSkeleton name lookups find only wrappers.
            foreach (KeyValuePair<string, string> pair in BoneMap)
            {
                if (!importedByName.TryGetValue(pair.Value, out Transform importedBone)) continue;
                if (!wrapperByCanonical.TryGetValue(pair.Key, out Transform wrapper)) continue;
                importedBone.SetParent(wrapper, true);
                importedBone.name = pair.Value + "_src";
            }

            var skeleton = new ProceduralSkeleton(presentCanonical, instance.transform);

            // Remap weights: importer bone order -> canonical wrapper index.
            var canonicalIndex = new Dictionary<string, int>();
            for (int i = 0; i < presentCanonical.Count; i++) canonicalIndex[presentCanonical[i]] = i;

            Mesh mesh = UnityEngine.Object.Instantiate(source.sharedMesh);
            BoneWeight[] srcWeights = source.sharedMesh.boneWeights;
            var weights = new BoneWeight4[srcWeights.Length];
            for (int v = 0; v < srcWeights.Length; v++)
            {
                var acc = new Dictionary<int, float>();
                for (int slot = 0; slot < 4; slot++)
                {
                    int bi = BoneIndex(srcWeights[v], slot);
                    float w = BoneWeightOf(srcWeights[v], slot);
                    if (w <= 0f || importedBones == null || bi < 0 || bi >= importedBones.Length) continue;
                    Transform boneTransform = importedBones[bi];
                    if (boneTransform == null || !importedNameByBone.TryGetValue(boneTransform, out string originalName)) continue;
                    string canonical = ResolveCanonical(originalName);
                    if (canonical == null || !canonicalIndex.TryGetValue(canonical, out int ni)) continue;
                    acc[ni] = acc.TryGetValue(ni, out float old) ? old + w : w;
                }
                weights[v] = ToBoneWeight4(acc);
            }

            mesh.boneWeights = ToUnityWeights(weights);
            source.sharedMesh = mesh;
            source.bones = ToArray(skeleton.Bones);
            source.rootBone = instance.transform;
            source.updateWhenOffscreen = true;

            skeleton.CaptureBindPose(source.transform);
            // Unity's Mesh.bindposes are the INVERSE of the bone matrices relative
            // to the mesh object (vertex' = bone * bindpose * vertex). FBX import
            // produces them that way; ProceduralSkeleton.BindPoses returns the
            // non-inverted poses, so invert each here.
            Matrix4x4[] poses = skeleton.BindPoses(source.transform);
            for (int i = 0; i < poses.Length; i++) poses[i] = poses[i].inverse;
            mesh.bindposes = poses;
            return new SkinnedFigure(root.transform, instance.transform, skeleton, source, mesh, weights, mesh.vertices);
        }

        private static string ResolveCanonical(string importedName)
        {
            foreach (KeyValuePair<string, string> pair in BoneMap)
                if (pair.Value == importedName) return pair.Key;
            return FoldToCanonical.TryGetValue(importedName, out string folded) ? folded : null;
        }

        private static void CollectNamed(Transform root, Dictionary<string, Transform> into)
        {
            if (!into.ContainsKey(root.name)) into[root.name] = root;
            foreach (Transform child in root) CollectNamed(child, into);
        }

        private static Transform[] ToArray(IReadOnlyList<Transform> bones)
        {
            var array = new Transform[bones.Count];
            for (int i = 0; i < bones.Count; i++) array[i] = bones[i];
            return array;
        }

        private static int BoneIndex(BoneWeight w, int slot) =>
            slot == 0 ? w.boneIndex0 : slot == 1 ? w.boneIndex1 : slot == 2 ? w.boneIndex2 : w.boneIndex3;

        private static float BoneWeightOf(BoneWeight w, int slot) =>
            slot == 0 ? w.weight0 : slot == 1 ? w.weight1 : slot == 2 ? w.weight2 : w.weight3;

        private static BoneWeight4 ToBoneWeight4(Dictionary<int, float> acc)
        {
            if (acc.Count == 0) return BoneWeight4.Single(0);
            var sorted = new List<KeyValuePair<int, float>>(acc);
            sorted.Sort((a, b) => b.Value.CompareTo(a.Value));
            var result = new BoneWeight4();
            for (int i = 0; i < Math.Min(4, sorted.Count); i++)
            {
                switch (i)
                {
                    case 0: result.bone0 = sorted[i].Key; result.weight0 = sorted[i].Value; break;
                    case 1: result.bone1 = sorted[i].Key; result.weight1 = sorted[i].Value; break;
                    case 2: result.bone2 = sorted[i].Key; result.weight2 = sorted[i].Value; break;
                    default: result.bone3 = sorted[i].Key; result.weight3 = sorted[i].Value; break;
                }
            }
            return result.Normalized();
        }

        private static BoneWeight[] ToUnityWeights(BoneWeight4[] weights)
        {
            var unity = new BoneWeight[weights.Length];
            for (int i = 0; i < weights.Length; i++)
            {
                BoneWeight4 w = weights[i];
                unity[i] = new BoneWeight
                {
                    boneIndex0 = w.bone0, boneIndex1 = w.bone1, boneIndex2 = w.bone2, boneIndex3 = w.bone3,
                    weight0 = w.weight0, weight1 = w.weight1, weight2 = w.weight2, weight3 = w.weight3,
                };
            }
            return unity;
        }
    }

    /// <summary>
    /// Face driver for imported rigs: eyelids/brows/mouth are blend shapes on
    /// the FBX mesh, so HumanoidFaceClip's lid BONES cannot move visible
    /// geometry (they are dummies in this rig). This component writes
    /// SkinnedMeshRenderer blend-shape weights in LateUpdate with the same
    /// Configure/NotifyLine surface. Jaw/eye bones still go through the
    /// existing HumanoidFaceDriver unchanged.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ImportedFaceDriver : MonoBehaviour
    {
        [SerializeField] private string _blinkLeft = "Blink_L";
        [SerializeField] private string _blinkRight = "Blink_R";
        [SerializeField] private string _mouthOpen = "Mouth_Open";
        [SerializeField] private string _browRaise = "Brow_Raise";

        private SkinnedMeshRenderer _renderer;
        private int _iBlinkL = -1, _iBlinkR = -1, _iMouth = -1, _iBrow = -1;
        private float _nextBlinkAt;
        private float _talkUntil;
        private float _blinkPhase = -1f;

        public void Configure(SkinnedFigure figure)
        {
            _renderer = figure != null ? figure.Renderer : null;
            if (_renderer == null || _renderer.sharedMesh == null) return;
            Mesh mesh = _renderer.sharedMesh;
            _iBlinkL = mesh.GetBlendShapeIndex(_blinkLeft);
            _iBlinkR = mesh.GetBlendShapeIndex(_blinkRight);
            _iMouth = mesh.GetBlendShapeIndex(_mouthOpen);
            _iBrow = mesh.GetBlendShapeIndex(_browRaise);
        }

        public void NotifyLine(string speaker, int characterCount)
        {
            _talkUntil = Time.unscaledTime + Mathf.Clamp(characterCount * 0.09f, 0.6f, 6f);
        }

        private void LateUpdate()
        {
            if (_renderer == null) return;
            float now = Time.unscaledTime;
            if (_blinkPhase < 0f && now >= _nextBlinkAt) _blinkPhase = 0f;
            if (_blinkPhase >= 0f)
            {
                _blinkPhase += Time.unscaledDeltaTime / 0.22f;
                float v = _blinkPhase >= 1f ? 0f : Mathf.Sin(Mathf.PI * Mathf.Min(1f, _blinkPhase)) * 100f;
                Set(_iBlinkL, v); Set(_iBlinkR, v);
                if (_blinkPhase >= 1f) { _blinkPhase = -1f; _nextBlinkAt = now + UnityEngine.Random.Range(2.2f, 5.5f); }
            }
            bool talking = now < _talkUntil;
            float mouth = talking ? (0.35f + 0.65f * Mathf.Abs(Mathf.Sin(now * 11f))) * 70f : 0f;
            Set(_iMouth, mouth);
            if (_iBrow >= 0) Set(_iBrow, talking ? 25f : 0f);
        }

        private void Set(int index, float weight01to100)
        {
            if (index >= 0) _renderer.SetBlendShapeWeight(index, weight01to100);
        }
    }
}
