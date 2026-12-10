#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PostSchool.Character
{
    /// <summary>
    /// Loads a figure's authored <c>.fbx</c> (built by <c>tools/character_pipeline/build_*.py</c>)
    /// in place of the procedural mesh, and draws the face ink on top of it.
    ///
    /// Three contracts ride on this class, and each one is why the loading is not a one-liner:
    ///
    /// <list type="number">
    /// <item>The mesh must arrive with the runtime's skeleton, not the importer's: bone weights are
    /// remapped by bone <em>name</em> onto <see cref="ProceduralSkeleton"/>'s 26 bones, because the
    /// figure rebinds to the skeleton <see cref="HumanoidRig"/> builds at runtime and the FBX's own
    /// bind poses are discarded.</item>
    ///
    /// <item>The drawn face is drawn <em>here</em>, not baked into the FBX: house style is flat ink
    /// quads over the skin, the EditMode test finds them by their exact two-triangle pattern, and an
    /// importer that welds or reorders vertices would eat that pattern before the test ever runs.
    /// Each quad is placed against the imported skin triangles by the same rule the test judges it
    /// with — front-most skin across the whole footprint, one shared z, a paper-thickness clear —
    /// so the mark passes by construction rather than by tolerance.</item>
    ///
    /// <item>Only the clone is mutated. <c>Object.Instantiate</c> of the imported mesh keeps the
    /// asset on disk pristine, so EditMode tests can <c>DestroyImmediate</c> the figure as often as
    /// they like without the next run importing a mesh that already has ink on it.</item>
    /// </list>
    ///
    /// Player builds never see this file's body: <c>#if UNITY_EDITOR</c> means a built game falls
    /// back to the procedural figure (documented in docs/CHARACTER_PIPELINE.md), because asset
    /// database access does not exist there.
    /// </summary>
    public static class AuthoredFigureMesh
    {
        private const string AssetRoot = "Assets/Art/Characters";

        /// <summary>True when the role's authored FBX is present in the project.</summary>
        public static bool IsAvailable(FigureRole role)
        {
            string path = AssetPath(role);
            return path != null && AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
        }

        private static string AssetPath(FigureRole role)
        {
            switch (role)
            {
                case FigureRole.Protagonist: return AssetRoot + "/Protagonist/Models/Protagonist.fbx";
                case FigureRole.ClassmateQ: return AssetRoot + "/Q/Models/Q.fbx";
                case FigureRole.TeacherN: return AssetRoot + "/N/Models/N.fbx";
                default: return null; // TeacherB is imagined, never authored.
            }
        }

        /// <summary>
        /// Clone the authored mesh, rebind its weights to the runtime skeleton, append the face ink.
        /// Returns null when the role has no authored file; throws with an actionable message when a
        /// file exists but cannot be used, so a broken export fails the editor loudly instead of
        /// quietly serving the old procedural body.
        /// </summary>
        public static Mesh TryLoad(FigureRole role, HumanoidProportions proportions,
            ProceduralSkeleton skeleton)
        {
            string path = AssetPath(role);
            if (path == null) return null;

            GameObject imported = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (imported == null)
            {
                throw new InvalidOperationException(
                    $"{role}: the authored figure at {path} is missing. Run " +
                    $"tools/character_pipeline/build_{RoleSlug(role)}.py and commit the FBX.");
            }

            SkinnedMeshRenderer source = null;
            GameObject temp = UnityEngine.Object.Instantiate(imported);
            try
            {
                source = temp.GetComponentInChildren<SkinnedMeshRenderer>();
                if (source == null || source.sharedMesh == null)
                {
                    throw new InvalidOperationException(
                        $"{role}: {path} imported without a SkinnedMeshRenderer — the FBX must be " +
                        "an armature plus one skinned mesh, as build_*.py exports it.");
                }

                Mesh mesh = UnityEngine.Object.Instantiate(source.sharedMesh);
                mesh.name = source.sharedMesh.name;

                RemapWeights(mesh, source, skeleton);
                CanonicaliseSubmeshes(mesh, source);
                ConvertToUnitySpace(mesh);
                AppendFaceInk(mesh, role, proportions, skeleton);
                mesh.RecalculateBounds();
                return mesh;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(temp);
        }
        }

        /// <summary>
        /// For every bindpose slot, the imported bone whose bind matrix it equals — i.e. the bone
        /// that slot's weights really address. Returns one entry per bindpose; -1 means no bone
        /// matched (only fatal when a non-zero weight actually uses that slot).
        /// </summary>
        private static int[] PairBindposesToBones(Mesh mesh, Transform[] importedBones,
            SkinnedMeshRenderer source)
        {
            Matrix4x4[] bindposes = mesh.bindposes;
            if (bindposes == null || bindposes.Length == 0)
            {
                throw new InvalidOperationException($"{mesh.name}: the imported mesh has no bindposes.");
            }

            // The convention both sides live in: bindpose = bone.worldToLocal * renderer.localToWorld
            // (at rest, bone.localToWorld * bindpose maps a mesh-local vertex back onto itself).
            Matrix4x4 rendererWorld = source.transform.localToWorldMatrix;
            var candidates = new Matrix4x4[importedBones.Length];
            for (int k = 0; k < importedBones.Length; k++)
            {
                candidates[k] = importedBones[k].worldToLocalMatrix * rendererWorld;
            }

            var owner = new int[bindposes.Length];
            var taken = new bool[importedBones.Length];
            for (int j = 0; j < bindposes.Length; j++)
            {
                owner[j] = -1;
                float best = 1e-3f; // max abs element delta; a wrong pair differs by whole limbs
                for (int k = 0; k < importedBones.Length; k++)
                {
                    if (taken[k]) continue;
                    float delta = MaxAbsDelta(bindposes[j], candidates[k]);
                    if (delta < best)
                    {
                        best = delta;
                        owner[j] = k;
                    }
                }

                if (owner[j] >= 0) taken[owner[j]] = true;
            }

            return owner;
        }

        /// <summary>
        /// Editor-only snapshot of the pre-remap import state, read by the EditMode contract tests
        /// when a weight mapping fails: the bones array as Unity ordered it, and where the vertex
        /// nearest the right wrist (in FBX space) pointed before any of our remapping ran.
        /// </summary>
        public static string[] LastImportedBones;
        public static int LastBindposeCount;
        public static int LastWristSlot = -1;
        public static string LastWristSlotOwner;
        public static string LastWristSlotPositionName;
        public static string LastProbeSummary = "";

        private static void CaptureImportDiagnostics(Mesh mesh, Transform[] importedBones, int[] owner)
        {
            LastImportedBones = new string[importedBones.Length];
            for (int i = 0; i < importedBones.Length; i++)
            {
                LastImportedBones[i] = importedBones[i] != null ? importedBones[i].name : "<null>";
            }

            LastBindposeCount = mesh.bindposes.Length;

            // The right wrist in the imported mesh's space (file (0.203, 0, 0.840) with the
            // importer's x reflection).
            Vector3 probe = new Vector3(-0.19f, 0.01f, 0.85f);
            Vector3[] vertices = mesh.vertices;
            int nearest = -1;
            float best = float.MaxValue;
            for (int i = 0; i < vertices.Length; i++)
            {
                float d = (vertices[i] - probe).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    nearest = i;
                }
            }

            if (nearest < 0) return;
            BoneWeight w = mesh.boneWeights[nearest];
            LastWristSlot = w.boneIndex0;
            LastWristSlotPositionName =
                LastWristSlot >= 0 && LastWristSlot < LastImportedBones.Length
                    ? LastImportedBones[LastWristSlot]
                    : "<out of range>";
            LastWristSlotOwner = LastWristSlot >= 0 && LastWristSlot < owner.Length && owner[LastWristSlot] >= 0
                ? LastImportedBones[owner[LastWristSlot]]
                : "<unpaired>";

            // Several landmarks, in the imported mesh's own space (file fbx with x reflected:
            // unity-imported = (-x_f, y_f, z_f)): the dominant slot Unity gave each one exposes
            // the whole mapping at once.
            (string, Vector3)[] probes =
            {
                ("RW", new Vector3(-0.203f, 0f, 0.840f)),
                ("LW", new Vector3(0.203f, 0f, 0.840f)),
                ("RF", new Vector3(-0.086f, 0f, 0.070f)),
                ("LF", new Vector3(0.086f, 0f, 0.070f)),
                ("RT", new Vector3(-0.09f, 0f, 0.70f)),
                ("LT", new Vector3(0.09f, 0f, 0.70f)),
                ("HD", new Vector3(0f, 0f, 1.67f)),
            };
            var parts = new List<string>();
            foreach ((string tag, Vector3 point) in probes)
            {
                int idx = -1;
                float bestSqr = float.MaxValue;
                for (int i = 0; i < vertices.Length; i++)
                {
                    float d = (vertices[i] - point).sqrMagnitude;
                    if (d < bestSqr)
                    {
                        bestSqr = d;
                        idx = i;
                    }
                }

                if (idx < 0) continue;
                BoneWeight bw = mesh.boneWeights[idx];
                int slot = bw.boneIndex0;
                float top = bw.weight0;
                if (bw.weight1 > top) { slot = bw.boneIndex1; top = bw.weight1; }
                if (bw.weight2 > top) { slot = bw.boneIndex2; top = bw.weight2; }
                if (bw.weight3 > top) { slot = bw.boneIndex3; top = bw.weight3; }
                string pos = slot >= 0 && slot < LastImportedBones.Length
                    ? LastImportedBones[slot]
                    : "?";
                parts.Add($"{tag}:{slot}={pos}");
            }

            // The bag strap's unique {Chest~0.6, Shoulder_R~0.4} blend lives at file
            // (0.042, -0.014, 1.456), i.e. (-0.042, ...) in the imported mesh's reflected x.
            (string, Vector3)[] strap =
            {
                ("SP+", new Vector3(-0.042f, -0.014f, 1.456f)),
                ("SP-", new Vector3(0.042f, -0.014f, 1.456f)),
            };
            foreach ((string tag, Vector3 point) in strap)
            {
                int idx = -1;
                float bestSqr = float.MaxValue;
                for (int i = 0; i < vertices.Length; i++)
                {
                    float d = (vertices[i] - point).sqrMagnitude;
                    if (d < bestSqr)
                    {
                        bestSqr = d;
                        idx = i;
                    }
                }

                if (idx < 0) continue;
                BoneWeight bw = mesh.boneWeights[idx];
                (float, int)[] top = { (bw.weight0, bw.boneIndex0), (bw.weight1, bw.boneIndex1),
                                       (bw.weight2, bw.boneIndex2), (bw.weight3, bw.boneIndex3) };
                Array.Sort(top, (a, b) => b.Item1.CompareTo(a.Item1));
                string Name(int s) => s >= 0 && s < LastImportedBones.Length ? LastImportedBones[s] : "?";
                parts.Add($"{tag}:{Name(top[0].Item2)}/{Name(top[1].Item2)}");
            }

            LastProbeSummary = string.Join(" ", parts);
        }

        private static float MaxAbsDelta(Matrix4x4 a, Matrix4x4 b)
        {
            float worst = 0f;
            for (int i = 0; i < 16; i++)
            {
                worst = Mathf.Max(worst, Mathf.Abs(a[i] - b[i]));
            }

            return worst;
        }

        private static string RoleSlug(FigureRole role)
        {
            switch (role)
            {
                case FigureRole.Protagonist: return "protagonist";
                case FigureRole.ClassmateQ: return "q";
                case FigureRole.TeacherN: return "n";
                default: return role.ToString().ToLowerInvariant();
            }
        }

        /// <summary>
        /// Rewrite the submeshes into <c>CharacterSurface</c> order, keyed off the source
        /// materials' names. The FBX importer builds submeshes in the file's own material order
        /// (first-use in the polygon stream for these exports), which is not the runtime's
        /// Skin/Hair/Coat/Shirt/Bag slot order that <c>CharacterSkin.ToMaterials</c> and every
        /// surface-indexed test read by index — an unnormalised mesh renders the coat with the
        /// shirt's dye and hands the Coat check the Shirt triangles.
        /// </summary>
        private static void CanonicaliseSubmeshes(Mesh mesh, SkinnedMeshRenderer source)
        {
            Material[] materials = source.sharedMaterials;
            if (materials == null || materials.Length != mesh.subMeshCount)
            {
                throw new InvalidOperationException(
                    $"{mesh.name}: {mesh.subMeshCount} submeshes but " +
                    $"{(materials == null ? 0 : materials.Length)} materials — the authored FBX " +
                    "must carry exactly one material per surface.");
            }

            // Capture every submesh first: the writes below land in canonical positions that
            // other submeshes' captured arrays are still reading from.
            var triangles = new int[mesh.subMeshCount][];
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                triangles[i] = mesh.GetTriangles(i);
            }

            var claimed = new bool[mesh.subMeshCount];
            int written = 0;
            CharacterSurface[] order =
            {
                CharacterSurface.Skin, CharacterSurface.Hair, CharacterSurface.Coat,
                CharacterSurface.Shirt, CharacterSurface.Bag,
            };

            foreach (CharacterSurface surface in order)
            {
                string token = surface.ToString();
                int found = -1;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (claimed[i]) continue;
                    string name = materials[i] != null ? materials[i].name : string.Empty;
                    if (name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        found = i;
                        break;
                    }
                }

                if (found < 0) continue; // Q and N carry no Bag; that surface is simply absent.
                claimed[found] = true;
                mesh.SetTriangles(triangles[found], written, false);
                written++;
            }

            if (written != mesh.subMeshCount)
            {
                throw new InvalidOperationException(
                    $"{mesh.name}: material names mapped {written} of {mesh.subMeshCount} submeshes " +
                    "onto CharacterSurface — every material must be named after its surface " +
                    "(Skin, Hair, Coat, Shirt, Bag).");
            }
        }

        /// <summary>
        /// Rotate the imported vertices from the export's Blender space into Unity figure space.
        /// The build authors in Unity space and emits <c>(x, y, z) → (x, -z, y)</c> (z up, y back);
        /// Unity imports the file's vertex data verbatim, so the mesh arrives lying on its side —
        /// bounds, the face-ink placement and the tests' bind-pose landmarks all assume +Y up.
        /// This inverts the emission: <c>(x, y, z) → (x, z, -y)</c> — a proper rotation, so the
        /// winding the importer set up stays valid. UVs are per-corner data, not positions: the
        /// emission never touched them, so neither does this.
        /// </summary>
        /// <summary>
        /// Map the imported mesh into the authored skeleton's space: (x, y, z) -> (-x, z, -y).
        ///
        /// The z-up -> y-up half (z, -y) is the usual axis conversion. The x negation undoes a
        /// handedness reflection Unity's FBX import applies to vertex positions only — proven by
        /// the bag strap: in the file it sits at x=+0.042 with a {Chest, Shoulder_R} blend, and
        /// the imported mesh carries that exact blend at x=-0.042 while y/z stay untouched.
        /// Bones and bindposes are not reflected, so without this flip the mirrored geometry is
        /// skinned against unmirrored bind poses: the right wrist lands on Hand_L and animation
        /// stretches limbs across the body. Weights themselves are correct and are not touched.
        /// </summary>
        private static void ConvertToUnitySpace(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i];
                vertices[i] = new Vector3(-p.x, p.z, -p.y);
            }

            mesh.vertices = vertices;

            Vector3[] normals = mesh.normals;
            if (normals != null && normals.Length == vertices.Length)
            {
                for (int i = 0; i < normals.Length; i++)
                {
                    Vector3 n = normals[i];
                    normals[i] = new Vector3(-n.x, n.z, -n.y);
                }

                mesh.normals = normals;
            }

            Vector4[] tangents = mesh.tangents;
            if (tangents != null && tangents.Length == vertices.Length)
            {
                for (int i = 0; i < tangents.Length; i++)
                {
                    Vector4 t = tangents[i];
                    tangents[i] = new Vector4(-t.x, t.z, -t.y, t.w);
                }

                mesh.tangents = tangents;
            }
        }

        /// <summary>
        /// Re-index bone weights from the importer's bones onto the runtime skeleton.
        ///
        /// The mesh's <c>boneWeight</c> indices address <c>mesh.bindposes</c>; pairing those with
        /// <c>renderer.bones</c> by array position is the documented contract, but an FBX import
        /// does not always honour it — the observed failure bound the right wrist to Hand_L while
        /// every name looked valid. So each bindpose slot is paired with the imported bone whose
        /// bind matrix equals it, and only that bone's name is trusted: matrices cannot lie about
        /// which bone they came from. Must run before Create replaces the bindposes with the
        /// skeleton's own (that overwrite is what makes the pairing meaningless afterwards).
        /// </summary>
        private static void RemapWeights(Mesh mesh, SkinnedMeshRenderer source, ProceduralSkeleton skeleton)
        {
            Transform[] importedBones = source.bones;
            if (importedBones == null || importedBones.Length == 0)
            {
                throw new InvalidOperationException(
                    $"{mesh.name}: the imported renderer has no bones array — the FBX must be an " +
                    "armature plus one skinned mesh, as build_*.py exports it.");
            }

            int[] owner = PairBindposesToBones(mesh, importedBones, source);
            CaptureImportDiagnostics(mesh, importedBones, owner);

            var runtimeIndex = new Dictionary<string, int>(skeleton.BoneCount);
            for (int i = 0; i < skeleton.BoneCount; i++)
            {
                runtimeIndex[skeleton.Bones[i].name] = i;
            }

            BoneWeight[] weights = mesh.boneWeights;
            var remapped = new BoneWeight[weights.Length];
            for (int v = 0; v < weights.Length; v++)
            {
                BoneWeight w = weights[v];
                remapped[v] = new BoneWeight
                {
                    boneIndex0 = Map(w.boneIndex0, w.weight0),
                    boneIndex1 = Map(w.boneIndex1, w.weight1),
                    boneIndex2 = Map(w.boneIndex2, w.weight2),
                    boneIndex3 = Map(w.boneIndex3, w.weight3),
                    weight0 = w.weight0,
                    weight1 = w.weight1,
                    weight2 = w.weight2,
                    weight3 = w.weight3,
                };

                int Map(int index, float weight)
                {
                    if (weight <= 0f) return 0;
                    if (index < 0 || index >= owner.Length || owner[index] < 0)
                    {
                        throw new InvalidOperationException(
                            $"weight references bindpose slot {index}, which pairs with no imported bone");
                    }

                    string name = importedBones[owner[index]].name;
                    if (!runtimeIndex.TryGetValue(name, out int runtime))
                    {
                        throw new InvalidOperationException(
                            $"authored figure weights bone '{name}', which HumanoidRig does not build");
                    }

                    return runtime;
                }
            }

            mesh.boneWeights = remapped;
        }

        /// <summary>
        /// The drawn face: flat quads on the imported skin, placed like
        /// <c>SkinnedFigureFactory.AddFaceMark</c> but measured against the real triangles, because
        /// the EditMode guard (<c>EveryDrawnFaceMarkSitsInFrontOfTheSkinItIsDrawnOn</c>) interpolates
        /// the mesh and would catch a mark levelled at the ellipsoid the sculpt deviates from.
        /// </summary>
        private static void AppendFaceInk(Mesh mesh, FigureRole role, HumanoidProportions proportions,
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
#endif
