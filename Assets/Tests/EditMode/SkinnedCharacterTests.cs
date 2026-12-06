using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PostSchool.Character;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// Proves the skinning actually deforms: build a figure, bend one joint, and assert the vertices
    /// moved the way a skinned surface must (near the joint more than far from it, nothing moving on
    /// the other side).
    /// </summary>
    public sealed class SkinnedCharacterTests
    {
        private GameObject _root;

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            _root = null;
        }

        private SkinnedFigure Build(HumanoidProportions proportions, FigureRole role, out HumanoidProportions used)
        {
            _root = new GameObject("Skinned Test Root");
            used = proportions;
            Material material = new Material(Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit"));
            CharacterSkin skin = new CharacterSkin(material, material, material, material, material);
            return SkinnedCharacterBuilder.Create("Test", _root.transform, Vector3.zero, 0f, proportions, role, skin);
        }

        [Test]
        public void FigureBuildsWithMeshWeightsAndNineteenBones()
        {
            SkinnedFigure figure = Build(HumanoidProportions.Protagonist(), FigureRole.Protagonist, out _);

            Assert.IsNotNull(figure.Mesh);
            Assert.Greater(figure.Mesh.vertexCount, 500, "a skinned body should be more than a handful of primitives");
            Assert.AreEqual(figure.Mesh.vertexCount, figure.Weights.Length);
            Assert.AreEqual(26, figure.Renderer.bones.Length);
            Assert.AreEqual(figure.Mesh.vertexCount, figure.Renderer.sharedMesh.boneWeights.Length);
        }

        [Test]
        public void WeightsSumToOneForEveryVertex()
        {
            SkinnedFigure figure = Build(HumanoidProportions.Protagonist(), FigureRole.Protagonist, out _);
            Assert.IsTrue(ProceduralSkeleton.WeightsAreValid(figure.Weights, figure.Skeleton.BoneCount, out string error), error);
        }

        [Test]
        public void MeshHasOneSubmeshPerSurfaceAndEnoughTrianglesPerPart()
        {
            SkinnedFigure figure = Build(HumanoidProportions.Protagonist(), FigureRole.Protagonist, out _);
            int submeshes = Mathf.Max(1, figure.Mesh.subMeshCount);

            Assert.GreaterOrEqual(submeshes, 2, "skin/hair/coat/shirt should not collapse into one surface");

            int triangles = 0;
            for (int i = 0; i < submeshes; i++) triangles += figure.Mesh.GetTriangles(i).Length;
            Assert.Greater(triangles / 3, 800);
        }

        [Test]
        public void BendingTheForearmMovesTheWristSideAndNotTheOtherArm()
        {
            SkinnedFigure figure = Build(HumanoidProportions.Protagonist(), FigureRole.Protagonist, out _);

            ProceduralSkeleton skeleton = figure.Skeleton;
            skeleton.CaptureBindPose(figure.Renderer.transform);
            Vector3[] bind = figure.BindVertices;

            // Rest-space landmarks must be read before anything rotates.
            Vector3 rightHandBind = figure.Bone(HumanoidBones.HandRight).position;
            Vector3 leftHandBind = figure.Bone(HumanoidBones.HandLeft).position;

            figure.Bone(HumanoidBones.ForearmRight).localRotation = Quaternion.Euler(0f, 0f, -90f);
            Vector3[] posed = skeleton.Skin(bind, figure.Weights, figure.Renderer.transform);

            // The right hand is weighted to the right forearm/hand, so it must move a lot.
            float rightDisplacement = MaxDisplacementNear(bind, posed, rightHandBind, 0.09f);
            Assert.Greater(rightDisplacement, 0.05f, "bending the elbow must move the right hand");

            // The left hand is on the other chain and must stay put.
            float leftDisplacement = MaxDisplacementNear(bind, posed, leftHandBind, 0.09f);
            Assert.Less(leftDisplacement, 0.002f, "the left arm must not be affected by the right elbow");

            Object.DestroyImmediate(figure.Mesh);
        }

        [Test]
        public void BendingTheKneeKeepsTheSoleOnTheThighSideOfTheJoint()
        {
            SkinnedFigure figure = Build(HumanoidProportions.Protagonist(), FigureRole.Protagonist, out _);
            ProceduralSkeleton skeleton = figure.Skeleton;
            skeleton.CaptureBindPose(figure.Renderer.transform);

            Vector3[] bind = figure.BindVertices;
            Vector3 kneePoint = figure.Bone(HumanoidBones.ShinRight).position;
            Vector3 anklePoint = figure.Bone(HumanoidBones.FootRight).position;

            figure.Bone(HumanoidBones.ShinRight).localRotation = Quaternion.Euler(-70f, 0f, 0f);
            Vector3[] posed = skeleton.Skin(bind, figure.Weights, figure.Renderer.transform);

            float atKnee = MaxDisplacementNear(bind, posed, kneePoint, 0.06f);
            float atAnkle = MaxDisplacementNear(bind, posed, anklePoint, 0.08f);

            Assert.Greater(atAnkle, atKnee, "a bent knee must displace the ankle more than the knee");
            Object.DestroyImmediate(figure.Mesh);
        }

        [Test]
        public void OneClipFitsBothFiguresOnTheSharedSkeleton()
        {
            HumanoidClip clip = HumanoidClips.StandingIdle();

            SkinnedFigure protagonist = Build(HumanoidProportions.Protagonist(), FigureRole.Protagonist, out _);
            Assert.IsTrue(clip.Validate(protagonist.Skeleton, out string error), error);
            Object.DestroyImmediate(protagonist.Mesh);
            Object.DestroyImmediate(_root);
            _root = null;

            SkinnedFigure q = Build(HumanoidProportions.Classmate(), FigureRole.ClassmateQ, out _);
            Assert.IsTrue(clip.Validate(q.Skeleton, out string qError), qError, "one clip must fit both figures");

            // The same pose, applied to both skeletons, must produce different absolute positions:
            // that difference is the characterisation, and it has to come from proportions only.
            HumanoidPose pose = clip.Sample(1.6f);
            pose.ApplyClean(q.Skeleton);
            float qHead = q.Skeleton.Bone(q.Skeleton.IndexOf(HumanoidBones.Head)).position.y;
            Object.DestroyImmediate(q.Mesh);

            Assert.Greater(qHead, 1.2f);
            Assert.Less(qHead, 1.45f, "Q is shorter than the protagonist under an identical pose");
        }

        [Test]
        public void TheTeacherIsNotACloneOfTheClassmate()
        {
            // Three figures, three silhouettes. If N were built by copying Q and repainting her, these
            // two meshes would have the same vertex count and the same shoulder width. They must not:
            // the point of a fourth build path is that the shape is hers.
            SkinnedFigure q = Build(HumanoidProportions.Classmate(), FigureRole.ClassmateQ, out _);
            int qVertices = q.Mesh.vertexCount;
            float qShoulder = HumanoidProportions.Classmate().ShoulderWidth;

            // Read everything off Q's mesh BEFORE it is destroyed. These meshes are created at runtime,
            // so the test owns them and destroys them by hand -- and a destroyed UnityEngine.Mesh still
            // throws MissingReferenceException at whoever touches it. The height below used to be read
            // after the DestroyImmediate, which is the exception this test died on.
            float qHeight = q.Mesh.bounds.size.y;
            Object.DestroyImmediate(q.Mesh);
            Object.DestroyImmediate(_root);
            _root = null;

            SkinnedFigure n = Build(HumanoidProportions.TeacherN(), FigureRole.TeacherN, out _);
            int nVertices = n.Mesh.vertexCount;

            Assert.IsTrue(n.Skeleton.BoneCount == 26);
            Assert.AreNotEqual(qVertices, nVertices, "N's cardigan hem, cuffs and bob are extra geometry");
            Assert.Less(HumanoidProportions.TeacherN().ShoulderWidth, qShoulder);
            Assert.Greater(n.Mesh.bounds.size.y, qHeight, "she is taller than Q");

            // Her mesh still has to be a sane body: not empty, and not a pile of stray triangles.
            Assert.Greater(nVertices, 500);
            Assert.That(n.Mesh.bounds.size.x, Is.InRange(0.30f, 0.90f), "a single figure is under a metre wide");

            Object.DestroyImmediate(n.Mesh);
        }

        [Test]
        public void TheTeachersCardiganHangsBelowHerHipsAndStopsAboveHerKnee()
        {
            SkinnedFigure n = Build(HumanoidProportions.TeacherN(), FigureRole.TeacherN, out _);

            // The hem is the lowest edge of the coat panel on her body, and the knee is the Shin bone.
            // A cardigan ends between them — a coat reaches further, a shirt not at all. This pins that
            // decision. It cannot be read off the Coat submesh as a whole, because one submesh carries
            // every piece of her cloth: her trousers run in the same surface down to her ankles, and
            // grading all of it measured her boot cuff (7 cm) and called it a cardigan. What separates
            // the panel from the legs is the skinning, so that is what the test reads: a vertex belongs
            // to the body of the garment when its strongest influence is her hips or her spine.
            Mesh mesh = n.Mesh;
            int coatSurface = (int)CharacterSurface.Coat;
            int hipsBone = n.Skeleton.IndexOf(HumanoidBones.Hips);
            int spineBone = n.Skeleton.IndexOf(HumanoidBones.Spine);
            Assert.GreaterOrEqual(hipsBone, 0, "the rig needs a hips bone for this to mean anything");
            Assert.GreaterOrEqual(spineBone, 0, "the rig needs a spine bone for this to mean anything");

            HumanoidProportions p = HumanoidProportions.TeacherN();
            float hips = p.RestPosition(HumanoidBones.Hips).y;
            float knee = p.RestPosition(HumanoidBones.ShinLeft).y;

            int hemVertices = 0;
            float hem = float.MaxValue;
            foreach (int index in mesh.GetTriangles(coatSurface))
            {
                if (!HeldByTorso(n.Weights[index], hipsBone, spineBone)) continue;
                hemVertices++;
                hem = Mathf.Min(hem, n.BindVertices[index].y);
            }

            Assert.Greater(hemVertices, 0, "the cardigan's hem has to be skinned to her torso");
            Assert.Greater(hips - hem, 0.08f, "the cardigan must hang below the hips, and by enough to read as a hem");
            Assert.Greater(hem, knee - 0.02f, "and it must not reach the knee");

            Object.DestroyImmediate(mesh);
        }

        /// <summary>
        /// True when the vertex's strongest influence is one of the two torso bones. The garment's body
        /// and its sleeves and legs are only distinguishable by what they are skinned to; the surface
        /// index is shared on purpose, so the material stays one colour.
        /// </summary>
        private static bool HeldByTorso(BoneWeight4 weight, int hipsBone, int spineBone)
        {
            int dominant = weight.bone0;
            float strongest = weight.weight0;
            for (int slot = 1; slot < 4; slot++)
            {
                if (weight.Weight(slot) > strongest)
                {
                    strongest = weight.Weight(slot);
                    dominant = weight.Bone(slot);
                }
            }

            return dominant == hipsBone || dominant == spineBone;
        }

        [Test]
        public void EveryDrawnFaceMarkSitsInFrontOfTheSkinItIsDrawnOn()
        {
            // The faces are drawn, not sculpted: flat quads laid over an ellipsoid skull and jaw. The
            // head bulges toward the camera, so a mark that is levelled at one fixed z -- or lifted clear
            // only at its own centre -- ends up *inside* the chin, the mouth or the inner edge of an eye,
            // and nothing errors: the quad is culled by the skin in front of it and the face reads as a
            // blank with two eyes. This is the guard.
            //
            // It used to compare each mark vertex against the nearest skin VERTEX inside a window 1.5 mm
            // tall. The skin is tessellated in rings 20-30 mm apart, so how much of the face got compared
            // at all was an accident of where two unrelated lattices happened to line up: the protagonist
            // offered three samples, Q offered none, N offered forty-seven. The test therefore failed for
            // whichever figure came first in the list and proved nothing for the others, whatever the
            // geometry was doing. Marks are now found by how they are built (see FindDrawnMarkVertices)
            // and every one of their four corners is compared with the skin surface directly behind it,
            // interpolated inside the skin triangle that covers it: no lattice, no window, no skipping.
            foreach (FigureRole role in new[] { FigureRole.Protagonist, FigureRole.ClassmateQ, FigureRole.TeacherN, FigureRole.TeacherB })
            {
                HumanoidProportions proportions = role == FigureRole.Protagonist
                    ? HumanoidProportions.Protagonist()
                    : role == FigureRole.ClassmateQ
                        ? HumanoidProportions.Classmate()
                        : role == FigureRole.TeacherN
                            ? HumanoidProportions.TeacherN()
                            : HumanoidProportions.TeacherB();

                SkinnedFigure figure = Build(proportions, role, out _);
                Mesh mesh = figure.Mesh;
                Vector3[] bind = figure.BindVertices;

                float headY = proportions.RestPosition(HumanoidBones.Head).y;
                float skullCentreY = headY + proportions.headLength * 0.52f;
                float band = proportions.headLength * 0.55f;

                int[] ink = FindDrawnMarkVertices(mesh.GetTriangles((int)CharacterSurface.Shirt), bind, skullCentreY, band);
                Assert.Greater(ink.Length / 4, 2,
                    $"{role}: fewer than three drawn marks were found in the shirt slot, so this test has nothing to measure");

                int[] skin = mesh.GetTriangles((int)CharacterSurface.Skin);
                int corners = 0;
                int uncovered = 0;
                for (int start = 0; start < ink.Length; start += 4)
                {
                    for (int corner = 0; corner < 4; corner++)
                    {
                        Vector3 mark = bind[ink[start + corner]];

                        // A mark's corner can reach past the edge of both shells in plan; there is no
                        // skin to hide behind there, so the mark is not buried either. Anything else
                        // counts, and the tally below keeps this from quietly becoming a skip-everything.
                        if (!TryFrontSkinZ(skin, bind, mark.x, mark.y, skullCentreY, band, out float surfaceZ))
                        {
                            uncovered++;
                            continue;
                        }

                        corners++;

                        // 0.3 mm absorbs the difference between the tessellated surface and the smooth shell
                        // the mark was measured against. The burials this guard exists for were 1 to 11 mm
                        // (a mark levelled on a plane) and up to 5.2 mm (a mark cleared only at its own
                        // column, which is how the eye slits vanished) -- two orders of magnitude above the
                        // 0.3 mm it tolerates, so that number is not a judgement call.
                        Assert.Greater(mark.z, surfaceZ - 0.0003f,
                            $"{role}: a drawn mark at ({mark.x:0.000}, {mark.y:0.000}) is {(surfaceZ - mark.z) * 1000f:0.0} mm behind the skin at z={surfaceZ:0.000} and would be hidden");
                    }
                }

                Assert.LessOrEqual(uncovered, ink.Length / 4,
                    $"{role}: {uncovered} of {ink.Length} mark corners found no skin behind them at all, which is too many to be the edge of a face");
                Assert.GreaterOrEqual(corners, ink.Length / 2,
                    $"{role}: only {corners} mark corners were compared against the skin, which proves nothing");

                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(_root);
                _root = null;
            }
        }

        /// <summary>
        /// The vertices of every drawn mark in a material slot.
        ///
        /// A mark is a flat quad, and SkinnedMeshBuilder.AddQuad is the writer that leaves four
        /// consecutive corners behind as the two triangles (n, n+2, n+1) then (n, n+3, n+2). Boxes and
        /// ellipsoids never fan that way; a tube's end cap does, so the four corners also have to share
        /// one z. The distinction is the point: the eye hollow and N's lenses are volumes that share the
        /// shirt slot with the ink for colour reasons, and the hollow is deliberately sunk INTO the face
        /// to read as a socket, so judging it by a mark's rule would be judging the wrong thing.
        /// </summary>
        private static int[] FindDrawnMarkVertices(int[] triangles, Vector3[] vertices, float skullCentreY, float band)
        {
            List<int> found = new List<int>();
            for (int t = 0; t + 5 < triangles.Length; t += 3)
            {
                int first = triangles[t];
                if (triangles[t + 1] != first + 2 || triangles[t + 2] != first + 1) continue;
                if (triangles[t + 3] != first || triangles[t + 4] != first + 3 || triangles[t + 5] != first + 2) continue;

                // The collar is built the same way and sits on the chest, far below the head.
                if (Mathf.Abs(vertices[first].y - skullCentreY) > band) continue;

                // A mark is FLAT: AddQuad writes four corners in one plane facing the camera, so they
                // share a z exactly. A tube's end cap is fanned the same way and would otherwise pass for
                // a mark -- its rim is not level, and no cap belongs on a face anyway.
                float low = vertices[first].z, high = low;
                for (int corner = 1; corner < 4; corner++)
                {
                    low = Mathf.Min(low, vertices[first + corner].z);
                    high = Mathf.Max(high, vertices[first + corner].z);
                }
                if (high - low > 1e-6f) continue;

                found.Add(first);
                found.Add(first + 1);
                found.Add(first + 2);
                found.Add(first + 3);
            }

            return found.ToArray();
        }

        /// <summary>
        /// The front-most skin at a point in plan: the largest z among the skin triangles whose plan view
        /// covers it, interpolated where they cover it. Both halves of a shell project onto the same
        /// patch, so the maximum is what picks the surface a mark has to clear rather than the back of the
        /// skull. Triangles count only when all three of their corners are on the head.
        /// </summary>
        private static bool TryFrontSkinZ(int[] triangles, Vector3[] vertices, float x, float y, float skullCentreY, float band, out float frontZ)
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

                // A triangle flattened in plan view is a pole ring, not a surface to compare against.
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

        /// <summary>Largest movement of any vertex within a radius of a bind-pose point.</summary>
        private static float MaxDisplacementNear(Vector3[] bind, Vector3[] posed, Vector3 point, float radius)
        {
            float best = 0f;
            for (int i = 0; i < bind.Length; i++)
            {
                if ((bind[i] - point).sqrMagnitude > radius * radius) continue;
                best = Mathf.Max(best, (posed[i] - bind[i]).magnitude);
            }

            return best;
        }
    }
}
