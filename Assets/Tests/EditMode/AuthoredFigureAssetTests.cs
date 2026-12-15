using System;
using NUnit.Framework;
using PostSchool.Character;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// The runtime figure path has to work in the Editor too: the game no longer uses two different
    /// loaders depending on UNITY_EDITOR. These tests pin the asset contract, the canonical skeleton
    /// binding, the drawn face ink and the refusal paths for corrupt data.
    /// </summary>
    public class AuthoredFigureAssetTests
    {
        private static readonly FigureRole[] AuthoredRoles =
        {
            FigureRole.Protagonist,
            FigureRole.ClassmateQ,
            FigureRole.TeacherN,
        };

        private GameObject _root;

        [TearDown]
        public void TearDown()
        {
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
            _root = null;
        }

        private static HumanoidProportions ProportionsFor(FigureRole role)
        {
            switch (role)
            {
                case FigureRole.Protagonist: return HumanoidProportions.Protagonist();
                case FigureRole.ClassmateQ: return HumanoidProportions.Classmate();
                case FigureRole.TeacherN: return HumanoidProportions.TeacherN();
                case FigureRole.TeacherB: return HumanoidProportions.TeacherB();
                default: throw new ArgumentOutOfRangeException(nameof(role));
            }
        }

        private ProceduralSkeleton CreateSkeleton(FigureRole role, out HumanoidProportions proportions)
        {
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
            _root = new GameObject("Runtime Figure Asset Test Root");
            proportions = ProportionsFor(role);
            return HumanoidRig.Create(_root.transform, proportions, out _);
        }

        private static byte[] AssetBytes(FigureRole role)
        {
            string path = AuthoredFigureAsset.ResourcePath(role);
            Assert.IsNotNull(path, $"{role} should have a runtime asset path.");
            TextAsset asset = Resources.Load<TextAsset>(path);
            Assert.IsNotNull(asset, $"Missing Assets/Resources/{path}.bytes — run export_runtime_figures.py --write.");
            return asset.bytes;
        }

        [Test]
        public void EveryAuthoredRoleHasAValidRuntimeAsset()
        {
            foreach (FigureRole role in AuthoredRoles)
            {
                byte[] bytes = AssetBytes(role);
                Assert.IsTrue(AuthoredFigureAsset.TryValidate(bytes, role, out FigureAssetInfo info, out string error), error);
                Assert.AreEqual(1, info.Version);
                Assert.AreEqual(26, info.BoneCount, $"{role} bone count");
                Assert.Greater(info.VertexCount, 1500, $"{role} should be denser than the procedural fallback");
                Assert.Greater(info.IndexCount / 3, 800, $"{role} triangle count");
                Assert.AreEqual(role == FigureRole.Protagonist ? 5 : 4, info.SurfaceCount);
                Assert.AreEqual(32, info.SourceFbxSha256.Length);
                Assert.AreEqual(32, info.GeometryDigest.Length);
            }
        }

        [Test]
        public void RuntimeAssetNamesTheCanonicalSkeletonInOrder()
        {
            foreach (FigureRole role in AuthoredRoles)
            {
                Assert.IsTrue(AuthoredFigureAsset.TryValidate(AssetBytes(role), role, out FigureAssetInfo info, out string error), error);
                Assert.AreEqual(HumanoidBones.All.Length, info.BoneNames.Length);
                for (int i = 0; i < HumanoidBones.All.Length; i++)
                {
                    Assert.AreEqual(HumanoidBones.All[i], info.BoneNames[i], $"{role} bone {i}");
                }
            }
        }

        [Test]
        public void RuntimeAssetStandsOnTheFloorAtTheAuthoredHeight()
        {
            foreach (FigureRole role in AuthoredRoles)
            {
                Assert.IsTrue(AuthoredFigureAsset.TryValidate(AssetBytes(role), role, out FigureAssetInfo info, out string error), error);
                HumanoidProportions proportions = ProportionsFor(role);
                Assert.GreaterOrEqual(info.Bounds.min.y, -0.03f, $"{role} sinks through the floor");
                Assert.That(info.Bounds.max.y, Is.InRange(proportions.height - 0.02f, proportions.height + 0.10f),
                    $"{role} height does not match its proportion table");
            }
        }

        [Test]
        public void TheBuilderUsesTheRuntimeAssetInEditMode()
        {
            HumanoidProportions proportions = ProportionsFor(FigureRole.Protagonist);
            Material material = new Material(Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit"));
            CharacterSkin skin = new CharacterSkin(material, material, material, material, material);
            _root = new GameObject("Builder Runtime Asset Root");

            SkinnedFigure figure = SkinnedCharacterBuilder.Create(
                "Runtime Asset Test", _root.transform, Vector3.zero, 0f, proportions,
                FigureRole.Protagonist, skin);

            StringAssert.Contains("runtime", figure.Mesh.name, "the builder must not fall back to the procedural body");
            Assert.Greater(figure.Mesh.vertexCount, 1500);
            Assert.AreEqual(5, figure.Mesh.subMeshCount);
            Assert.AreEqual(figure.Mesh.vertexCount, figure.Weights.Length);
            Assert.AreEqual(figure.Mesh.vertexCount, figure.Mesh.boneWeights.Length);

            UnityEngine.Object.DestroyImmediate(figure.Mesh);
            UnityEngine.Object.DestroyImmediate(material);
        }

        [Test]
        public void TheRuntimeLoaderAppendsTheSharedFaceInk()
        {
            FigureRole role = FigureRole.ClassmateQ;
            Assert.IsTrue(AuthoredFigureAsset.TryValidate(AssetBytes(role), role, out FigureAssetInfo info, out string validateError), validateError);
            ProceduralSkeleton skeleton = CreateSkeleton(role, out HumanoidProportions proportions);
            Assert.IsTrue(AuthoredFigureAsset.TryLoad(AssetBytes(role), role, proportions, skeleton,
                out Mesh mesh, out string error), error);
            try
            {
                Assert.Greater(mesh.vertexCount, info.VertexCount, "drawn face ink adds vertices");
                Assert.AreEqual(4, mesh.subMeshCount);
                Assert.Greater(mesh.GetTriangles((int)CharacterSurface.Shirt).Length, 0);
                Assert.AreEqual(mesh.vertexCount, mesh.boneWeights.Length);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void CorruptAssetBytesAreRejectedWithoutThrowing()
        {
            byte[] bytes = (byte[])AssetBytes(FigureRole.ClassmateQ).Clone();
            bytes[AuthoredFigureAsset.HeaderSize + 80] ^= 0x01;
            Assert.IsFalse(AuthoredFigureAsset.TryValidate(bytes, FigureRole.ClassmateQ, out _, out string validateError));
            StringAssert.Contains("CRC32", validateError);

            ProceduralSkeleton skeleton = CreateSkeleton(FigureRole.ClassmateQ, out HumanoidProportions proportions);
            Assert.IsFalse(AuthoredFigureAsset.TryLoad(bytes, FigureRole.ClassmateQ, proportions, skeleton,
                out Mesh mesh, out string loadError));
            Assert.IsNull(mesh);
            Assert.IsNotEmpty(loadError);
        }

        [Test]
        public void AnAssetForTheWrongRoleIsRejected()
        {
            Assert.IsFalse(AuthoredFigureAsset.TryValidate(AssetBytes(FigureRole.ClassmateQ), FigureRole.TeacherN,
                out _, out string error));
            StringAssert.Contains("role code", error);
        }

        [Test]
        public void NullBytesAreRejectedWithAnActionableError()
        {
            Assert.IsFalse(AuthoredFigureAsset.TryValidate(null, FigureRole.Protagonist, out _, out string error));
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void TheImaginedTeacherStillHasNoAuthoredAsset()
        {
            Assert.IsFalse(AuthoredFigureAsset.HasAuthoredAsset(FigureRole.TeacherB));
            Assert.IsFalse(AuthoredFigureAsset.IsAvailable(FigureRole.TeacherB));
            ProceduralSkeleton skeleton = CreateSkeleton(FigureRole.TeacherB, out HumanoidProportions proportions);
            Assert.IsFalse(AuthoredFigureAsset.TryLoad(FigureRole.TeacherB, proportions, skeleton,
                out Mesh mesh, out string error));
            Assert.IsNull(mesh);
            Assert.IsNotEmpty(error);
        }
    }
}
