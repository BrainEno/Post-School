using System;
using System.IO;
using System.Security.Cryptography;
using PostSchool.Character;
using UnityEditor;
using UnityEngine;

namespace PostSchool.Editor
{
    /// <summary>
    /// Editor-side verification of the runtime figure assets.
    ///
    /// The offline Python gate proves the bytes were derived from the committed FBX. This menu adds
    /// the one comparison only Unity can make: load the same FBX through Unity's own importer,
    /// append the shared face ink, and compare the result with the runtime Resources asset. It also
    /// re-checks the stored FBX SHA-256, so a changed source file cannot be mistaken for a reviewed
    /// figure. This is verification, not the display path: the game uses
    /// <see cref="AuthoredFigureAsset"/> in Editor and Player builds alike.
    /// </summary>
    public static class AuthoredFigureAssetVerifier
    {
        private static readonly FigureRole[] AuthoredRoles =
        {
            FigureRole.Protagonist,
            FigureRole.ClassmateQ,
            FigureRole.TeacherN,
        };

        [MenuItem("Post School/Characters/Verify Runtime Figure Assets")]
        public static void VerifyAll()
        {
            int failures = 0;
            foreach (FigureRole role in AuthoredRoles)
            {
                string problem = VerifyRole(role, compareWithFbx: true);
                if (string.IsNullOrEmpty(problem))
                {
                    Debug.Log($"[Runtime Figures] {role}: OK");
                }
                else
                {
                    failures++;
                    Debug.LogError($"[Runtime Figures] {role}: {problem}");
                }
            }

            if (failures > 0)
            {
                Debug.LogError(
                    $"[Runtime Figures] {failures} of {AuthoredRoles.Length} roles failed verification. "
                    + "Run tools/character_pipeline/export_runtime_figures.py --write, then commit the .bytes files.");
            }
            else
            {
                Debug.Log("[Runtime Figures] All authored figures match their FBX sources and the runtime skeleton.");
            }
        }

        /// <summary>Verifies one role. Returns null on success, otherwise an actionable message.</summary>
        public static string VerifyRole(FigureRole role, bool compareWithFbx)
        {
            string resourcePath = AuthoredFigureAsset.ResourcePath(role);
            if (string.IsNullOrEmpty(resourcePath))
            {
                return "this role has no authored runtime asset.";
            }

            string assetPath = $"Assets/Resources/{resourcePath}.bytes";
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(assetPath);
            if (asset == null)
            {
                return $"missing {assetPath}. Run tools/character_pipeline/export_runtime_figures.py --write.";
            }

            if (!AuthoredFigureAsset.TryValidate(asset.bytes, role, out FigureAssetInfo info, out string error))
            {
                return error;
            }

            string folder = Path.GetFileNameWithoutExtension(assetPath);
            string fbxPath = $"Assets/Art/Characters/{folder}/Models/{folder}.fbx";
            if (!File.Exists(fbxPath))
            {
                return $"source FBX {fbxPath} is missing.";
            }

            string actualHash = Sha256Hex(fbxPath);
            if (!string.Equals(actualHash, info.SourceFbxSha256Hex, StringComparison.OrdinalIgnoreCase))
            {
                return $"{fbxPath} changed since the runtime asset was exported "
                    + $"(asset={info.SourceFbxSha256Hex}, fbx={actualHash}). Re-export the runtime asset.";
            }

            if (compareWithFbx)
            {
                string comparison = CompareWithFbx(role, info, asset.bytes);
                if (!string.IsNullOrEmpty(comparison))
                {
                    return comparison;
                }
            }

            return null;
        }

        private static string CompareWithFbx(FigureRole role, FigureAssetInfo info, byte[] runtimeBytes)
        {
            HumanoidProportions proportions = ProportionsFor(role);
            GameObject temporary = new GameObject("Runtime Figure Verification");
            Mesh fbxMesh = null;
            Mesh runtimeMesh = null;
            try
            {
                ProceduralSkeleton skeleton = HumanoidRig.Create(temporary.transform, proportions, out _);
                fbxMesh = AuthoredFigureMesh.TryLoad(role, proportions, skeleton);
                if (fbxMesh == null)
                {
                    return "the FBX could not be loaded through Unity's AssetDatabase importer.";
                }

                if (!AuthoredFigureAsset.TryLoad(runtimeBytes, role, proportions, skeleton, out runtimeMesh, out string error))
                {
                    return $"the runtime asset could not be built: {error}";
                }

                if (fbxMesh.vertexCount != runtimeMesh.vertexCount)
                {
                    return $"FBX has {fbxMesh.vertexCount} vertices after face ink, runtime asset has {runtimeMesh.vertexCount}.";
                }

                if (fbxMesh.subMeshCount != runtimeMesh.subMeshCount)
                {
                    return $"FBX has {fbxMesh.subMeshCount} submeshes, runtime asset has {runtimeMesh.subMeshCount}.";
                }

                for (int surface = 0; surface < fbxMesh.subMeshCount; surface++)
                {
                    int[] fbxTriangles = fbxMesh.GetTriangles(surface);
                    int[] runtimeTriangles = runtimeMesh.GetTriangles(surface);
                    if (fbxTriangles.Length != runtimeTriangles.Length)
                    {
                        return $"surface {surface}: FBX has {fbxTriangles.Length} indices, runtime asset has {runtimeTriangles.Length}.";
                    }
                }

                if (Vector3.Distance(fbxMesh.bounds.center, runtimeMesh.bounds.center) > 0.002f
                    || Vector3.Distance(fbxMesh.bounds.size, runtimeMesh.bounds.size) > 0.002f)
                {
                    return $"bounds differ: FBX {fbxMesh.bounds}, runtime {runtimeMesh.bounds}.";
                }

                if (info.VertexCount >= runtimeMesh.vertexCount)
                {
                    return $"the runtime asset added no face ink ({info.VertexCount} stored vertices, {runtimeMesh.vertexCount} displayed).";
                }

                return null;
            }
            catch (Exception exception)
            {
                return $"FBX comparison threw {exception.GetType().Name}: {exception.Message}";
            }
            finally
            {
                if (fbxMesh != null) UnityEngine.Object.DestroyImmediate(fbxMesh);
                if (runtimeMesh != null) UnityEngine.Object.DestroyImmediate(runtimeMesh);
                UnityEngine.Object.DestroyImmediate(temporary);
            }
        }

        private static HumanoidProportions ProportionsFor(FigureRole role)
        {
            switch (role)
            {
                case FigureRole.Protagonist: return HumanoidProportions.Protagonist();
                case FigureRole.ClassmateQ: return HumanoidProportions.Classmate();
                case FigureRole.TeacherN: return HumanoidProportions.TeacherN();
                default: throw new ArgumentOutOfRangeException(nameof(role), role, "No authored proportion preset.");
            }
        }

        private static string Sha256Hex(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }
    }

    /// <summary>
    /// Fails loudly in the Editor when a character FBX is re-imported without regenerating its
    /// runtime asset. The build itself still refuses stale assets, but this gives the artist the
    /// reason at import time instead of at scene load.
    /// </summary>
    public sealed class RuntimeFigureAssetPostprocessor : AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
            string[] movedAssets, string[] movedFromAssetPaths)
        {
            foreach (string path in importedAssets)
            {
                if (!path.StartsWith("Assets/Art/Characters/", StringComparison.Ordinal)
                    || !path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string folder = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path)));
                FigureRole role;
                switch (folder)
                {
                    case "Protagonist": role = FigureRole.Protagonist; break;
                    case "Q": role = FigureRole.ClassmateQ; break;
                    case "N": role = FigureRole.TeacherN; break;
                    default: continue;
                }

                string problem = AuthoredFigureAssetVerifier.VerifyRole(role, compareWithFbx: false);
                if (!string.IsNullOrEmpty(problem))
                {
                    Debug.LogError(
                        $"[Runtime Figures] {path} changed but its runtime asset was not refreshed: {problem} "
                        + "Run tools/character_pipeline/export_runtime_figures.py --write and commit the result.");
                }
            }
        }
    }
}
