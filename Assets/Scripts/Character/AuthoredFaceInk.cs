using System;
using System.Collections.Generic;
using UnityEngine;

namespace PostSchool.Character
{
    /// <summary>
    /// The drawn face ink shared by the Editor's FBX loader and the Player's runtime figure loader.
    ///
    /// This file deliberately has no <c>UNITY_EDITOR</c> guard and no AssetDatabase call: a built game
    /// must draw the same eyes, brows and mouths over the same sculpted skin as the Editor. The marks
    /// are appended to whichever mesh is actually displayed, so the placement rule and the EditMode
    /// guard measure the same triangles.
    /// </summary>
    public static class AuthoredFaceInk
    {
        /// <summary>
        /// The drawn face: flat quads on the imported skin, placed like
        /// <c>SkinnedFigureFactory.AddFaceMark</c> but measured against the real triangles, because
        /// the EditMode guard (<c>EveryDrawnFaceMarkSitsInFrontOfTheSkinItIsDrawnOn</c>) interpolates
        /// the mesh and would catch a mark levelled at the ellipsoid the sculpt deviates from.
        /// </summary>
        public static void Append(Mesh mesh, FigureRole role, HumanoidProportions proportions,
            ProceduralSkeleton skeleton)
        {
            if (role == FigureRole.TeacherB) return; // imagined: the procedural face only
            FigureMarks[] marks = MarksFor(role, proportions);
            if (marks.Length == 0) return;

            int[] skinTriangles = mesh.GetTriangles((int)CharacterSurface.Skin);
            Vector3[] skinVertices = mesh.vertices;
            Vector3[] inkSurface = (Vector3[])skinVertices.Clone(); // marks read the pre-ink skin

            float skullCentreY = proportions.RestPosition(HumanoidBones.Head).y
                                 + proportions.headLength * 0.52f;
            float band = proportions.headLength * 0.55f;

            var vertices = new List<Vector3>(skinVertices);
            int oldCount = skinVertices.Length;
            bool hasNormals = mesh.normals != null && mesh.normals.Length == oldCount;
            var normals = hasNormals ? new List<Vector3>(mesh.normals) : null;
            if (mesh.uv == null || mesh.uv.Length != oldCount)
            {
                throw new InvalidOperationException("authored mesh arrived without per-vertex UVs");
            }

            var uvs = new List<Vector2>(mesh.uv);
            var weights = new List<BoneWeight>(mesh.boneWeights);
            bool hasTangents = mesh.tangents != null && mesh.tangents.Length == oldCount;
            var tangents = hasTangents ? new List<Vector4>(mesh.tangents) : null;
            bool hasColors = mesh.colors != null && mesh.colors.Length == oldCount;
            var colors = hasColors ? new List<Color>(mesh.colors) : null;

            Rect ink = UvAtlas.SampleRect(CharacterUvRegions.FaceMarks);
            // Growing the vertex buffer can invalidate index buffers; keep every submesh's
            // triangles and write them all back after the ink is in.
            var submeshTriangles = new int[mesh.subMeshCount][];
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                submeshTriangles[i] = mesh.GetTriangles(i);
            }

            int shirt = (int)CharacterSurface.Shirt;
            var shirtTriangles = new List<int>(submeshTriangles[shirt]);

            foreach (FigureMarks mark in marks)
            {
                float y = skullCentreY + mark.dy;
                float z = FrontZAcross(inkSurface, skinTriangles, mark.x, y, mark.halfWidth,
                    mark.halfHeight, skullCentreY, band);
                if (float.IsNegativeInfinity(z)) continue; // off the face: nothing to draw on

                z += 0.0004f; // the paper thickness AddFaceMark lifts by
                int n = vertices.Count;

                // Corner order and triangle pattern are the test's discovery contract:
                // four consecutive vertices, then (n, n+2, n+1) and (n, n+3, n+2), one shared z.
                vertices.Add(new Vector3(mark.x - mark.halfWidth, y - mark.halfHeight, z));
                vertices.Add(new Vector3(mark.x + mark.halfWidth, y - mark.halfHeight, z));
                vertices.Add(new Vector3(mark.x + mark.halfWidth, y + mark.halfHeight, z));
                vertices.Add(new Vector3(mark.x - mark.halfWidth, y + mark.halfHeight, z));
                if (normals != null)
                {
                    for (int c = 0; c < 4; c++)
                    {
                        // AddQuad's normal is Cross(up, right) = -Z; the shader reads both sides.
                        normals.Add(new Vector3(0f, 0f, -1f));
                    }
                }
                uvs.Add(new Vector2(ink.xMin, ink.yMin));
                uvs.Add(new Vector2(ink.xMax, ink.yMin));
                uvs.Add(new Vector2(ink.xMax, ink.yMax));
                uvs.Add(new Vector2(ink.xMin, ink.yMax));

                int boneIndex = skeleton.IndexOf(mark.bone);
                if (boneIndex < 0)
                {
                    throw new InvalidOperationException($"face mark rides unknown bone {mark.bone}");
                }

                var inkWeight = new BoneWeight
                {
                    boneIndex0 = boneIndex, weight0 = 1f,
                    boneIndex1 = 0, boneIndex2 = 0, boneIndex3 = 0,
                };
                for (int c = 0; c < 4; c++) weights.Add(inkWeight);

                if (tangents != null)
                {
                    for (int c = 0; c < 4; c++) tangents.Add(new Vector4(1f, 0f, 0f, 1f));
                }

                if (colors != null)
                {
                    for (int c = 0; c < 4; c++) colors.Add(Color.white);
                }

                shirtTriangles.Add(n);
                shirtTriangles.Add(n + 2);
                shirtTriangles.Add(n + 1);
                shirtTriangles.Add(n);
                shirtTriangles.Add(n + 3);
                shirtTriangles.Add(n + 2);
            }

            mesh.vertices = vertices.ToArray();
            if (normals != null) mesh.normals = normals.ToArray();
            else mesh.RecalculateNormals();
            mesh.uv = uvs.ToArray();
            mesh.boneWeights = weights.ToArray();
            if (tangents != null) mesh.tangents = tangents.ToArray();
            if (colors != null) mesh.colors = colors.ToArray();
            for (int i = 0; i < submeshTriangles.Length; i++)
            {
                mesh.SetTriangles(i == shirt ? shirtTriangles.ToArray() : submeshTriangles[i], i);
            }
        }

        /// <summary>
        /// Largest interpolated skin z over the mark's whole footprint (centre plus four corners),
        /// from head-band triangles only — the test's <c>TryFrontSkinZ</c>, ported so the placement
        /// and the judgement are the same measurement.
        /// </summary>
        private static float FrontZAcross(Vector3[] vertices, int[] triangles, float x, float y,
            float halfWidth, float halfHeight, float skullCentreY, float band)
        {
            float best = float.NegativeInfinity;
            float[,] points =
            {
                { x, y },
                { x - halfWidth, y - halfHeight },
                { x + halfWidth, y - halfHeight },
                { x + halfWidth, y + halfHeight },
                { x - halfWidth, y + halfHeight },
            };
            for (int p = 0; p < points.GetLength(0); p++)
            {
                if (TryFrontSkinZ(triangles, vertices, (float)points[p, 0], (float)points[p, 1],
                        skullCentreY, band, out float z) && z > best)
                {
                    best = z;
                }
            }

            return best;
        }

        /// <summary>The front-most skin at a point in plan: max z over head-band triangles covering it.</summary>
        private static bool TryFrontSkinZ(int[] triangles, Vector3[] vertices, float x, float y,
            float skullCentreY, float band, out float frontZ)
        {
            float best = 0f;
            bool found = false;
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                Vector3 a = vertices[triangles[t]];
                Vector3 b = vertices[triangles[t + 1]];
                Vector3 c = vertices[triangles[t + 2]];
                if (Mathf.Abs(a.y - skullCentreY) > band) continue;
                if (Mathf.Abs(b.y - skullCentreY) > band) continue;
                if (Mathf.Abs(c.y - skullCentreY) > band) continue;

                float v0x = c.x - a.x;
                float v0y = c.y - a.y;
                float v1x = b.x - a.x;
                float v1y = b.y - a.y;
                float v2x = x - a.x;
                float v2y = y - a.y;
                float d00 = v0x * v0x + v0y * v0y;
                float d01 = v0x * v1x + v0y * v1y;
                float d02 = v0x * v2x + v0y * v2y;
                float d11 = v1x * v1x + v1y * v1y;
                float d12 = v1x * v2x + v1y * v2y;
                float denominator = d00 * d11 - d01 * d01;
                if (Mathf.Abs(denominator) < 1e-12f) continue;

                float wc = (d11 * d02 - d01 * d12) / denominator;
                float wb = (d00 * d12 - d01 * d02) / denominator;
                float wa = 1f - wb - wc;
                if (wa < -1e-6f || wb < -1e-6f || wc < -1e-6f) continue;

                float z = wa * a.z + wb * b.z + wc * c.z;
                if (!found || z > best)
                {
                    best = z;
                    found = true;
                }
            }

            frontZ = best;
            return found;
        }

        /// <summary>One drawn mark: x and dy (below skull centre) in metres, half extents, bone.</summary>
        private readonly struct FigureMarks
        {
            public FigureMarks(float x, float dy, float halfWidth, float halfHeight, string bone)
            {
                this.x = x;
                this.dy = dy;
                this.halfWidth = halfWidth;
                this.halfHeight = halfHeight;
                this.bone = bone;
            }

            public readonly float x;
            public readonly float dy;
            public readonly float halfWidth;
            public readonly float halfHeight;
            public readonly string bone;
        }

        /// <summary>
        /// The ink lists, transcribed from <c>SkinnedFigureFactory.BuildHeadFace</c> /
        /// <c>BuildTeacherFace</c> — same numbers, same bones. They live here because the loader
        /// draws against triangles while the procedural builder draws against ellipsoids; keeping one
        /// copy per writer is what lets each writer be judged by its own surface.
        /// </summary>
        private static FigureMarks[] MarksFor(FigureRole role, HumanoidProportions p)
        {
            float headLength = p.headLength;
            float headRadius = p.headRadius;

            // Bone names are HumanoidBones constants, whose values for the sided
            // features are the frozen _L/_R strings the skeleton builds under —
            // a literal "EyeLeft" would never resolve against "Eye_L".
            if (role == FigureRole.Protagonist)
            {
                float eyeY = headLength * 0.06f;
                return new[]
                {
                    new FigureMarks(0.004f, -headLength * 0.02f, 0.0035f, headLength * 0.33f, HumanoidBones.Head),
                    new FigureMarks(0.021f, -headLength * 0.17f, 0.0028f, headLength * 0.13f, HumanoidBones.Head),
                    new FigureMarks(0.002f, -headLength * 0.24f, 0.019f, 0.003f, HumanoidBones.Jaw),
                    new FigureMarks(-0.032f, eyeY, 0.022f, 0.004f, HumanoidBones.EyeLeft),
                    new FigureMarks(-0.032f, eyeY + headLength * 0.031f, 0.025f, 0.0022f, HumanoidBones.LidLeft),
                    new FigureMarks(0.034f, eyeY + headLength * 0.031f, 0.025f, 0.0022f, HumanoidBones.LidRight),
                };
            }

            if (role == FigureRole.ClassmateQ)
            {
                float eyeY = headLength * 0.06f;
                return new[]
                {
                    new FigureMarks(-0.03f, eyeY, 0.018f, 0.003f, HumanoidBones.EyeLeft),
                    new FigureMarks(0.03f, eyeY, 0.018f, 0.003f, HumanoidBones.EyeRight),
                    new FigureMarks(0f, -headLength * 0.2f, 0.017f, 0.0025f, HumanoidBones.Jaw),
                    new FigureMarks(-0.03f, eyeY + headLength * 0.030f, 0.022f, 0.0022f, HumanoidBones.LidLeft),
                    new FigureMarks(0.03f, eyeY + headLength * 0.030f, 0.022f, 0.0022f, HumanoidBones.LidRight),
                };
            }

            // TeacherN: BuildTeacherFace, measured against the model standard's bands.
            float browY = headLength * 0.145f;
            float eyeX = headRadius * 0.365f;
            float eyeHalfWidth = headRadius * 0.20f;
            float nEyeY = headLength * 0.02f;
            return new[]
            {
                new FigureMarks(-eyeX, browY, eyeHalfWidth * 0.95f, 0.0026f, HumanoidBones.Head),
                new FigureMarks(eyeX - 0.0015f, browY + 0.001f, eyeHalfWidth * 0.9f, 0.0026f, HumanoidBones.Head),
                new FigureMarks(-eyeX, nEyeY - headLength * 0.031f, eyeHalfWidth * 0.92f, 0.0014f, HumanoidBones.Head),
                new FigureMarks(eyeX, nEyeY - headLength * 0.031f, eyeHalfWidth * 0.92f, 0.0014f, HumanoidBones.Head),
                new FigureMarks(0.002f, -headLength * 0.185f, headRadius * 0.115f, 0.0022f, HumanoidBones.Head),
                new FigureMarks(0f, -headLength * 0.26f, headRadius * 0.20f, 0.0028f, HumanoidBones.Head),
                new FigureMarks(headRadius * 0.20f, -headLength * 0.268f, 0.0022f, 0.0045f, HumanoidBones.Head),
                new FigureMarks(-headRadius * 0.22f, -headLength * 0.225f, 0.0012f,
                    headLength * 0.055f, HumanoidBones.Head),
                new FigureMarks(headRadius * 0.22f, -headLength * 0.225f, 0.0012f,
                    headLength * 0.055f, HumanoidBones.Head),
            };
        }

        private static class UvAtlas
        {
            public static Rect SampleRect(string regionName)
            {
                if (CharacterUvAtlas.TryGet(regionName, out CharacterUvRegion region))
                {
                    return region.SampleRect;
                }

                throw new InvalidOperationException($"region {regionName} missing from CharacterUvAtlas");
            }
        }
    }
}
