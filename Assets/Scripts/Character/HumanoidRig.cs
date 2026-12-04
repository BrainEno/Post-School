using System;
using System.Collections.Generic;
using UnityEngine;

namespace PostSchool.Character
{
    /// <summary>The bone names every procedural humanoid uses. Keep this list frozen: poses, clips and tests index by name.</summary>
    public static class HumanoidBones
    {
        public const string Hips = "Hips";
        public const string Spine = "Spine";
        public const string Chest = "Chest";
        public const string Neck = "Neck";
        public const string Head = "Head";
        public const string ShoulderLeft = "Shoulder_L";
        public const string UpperArmLeft = "UpperArm_L";
        public const string ForearmLeft = "Forearm_L";
        public const string HandLeft = "Hand_L";
        public const string ShoulderRight = "Shoulder_R";
        public const string UpperArmRight = "UpperArm_R";
        public const string ForearmRight = "Forearm_R";
        public const string HandRight = "Hand_R";
        public const string ThighLeft = "Thigh_L";
        public const string ShinLeft = "Shin_L";
        public const string FootLeft = "Foot_L";
        public const string ThighRight = "Thigh_R";
        public const string ShinRight = "Shin_R";
        public const string FootRight = "Foot_R";

        // The face and the hands. These exist for one reason: the dialogue scene holds a figure's face at
        // 300+ px on screen, and a face whose every feature is a painted mark cannot act. A brow that does
        // not move, eyes that do not aim and a jaw that never opens is a corpse with good texture work --
        // which is the exact failure the reference game in this project's brief avoids by animating a very
        // small number of shapes very precisely. Seven bones is that number: two eyes, two lids, a jaw,
        // and one lobe of fingers per hand.
        public const string Jaw = "Jaw";
        public const string EyeLeft = "Eye_L";
        public const string EyeRight = "Eye_R";
        public const string LidLeft = "Lid_L";
        public const string LidRight = "Lid_R";
        public const string FingersLeft = "Fingers_L";
        public const string FingersRight = "Fingers_R";

        /// <summary>Bones a pose may leave alone: the face and hands, which only some clips animate.</summary>
        public static readonly string[] Facial = { Jaw, EyeLeft, EyeRight, LidLeft, LidRight };

        /// <summary>Root-to-leaf order. A skeleton is built in exactly this order.</summary>
        public static readonly string[] All =
        {
            Hips,
            Spine,
            Chest,
            Neck,
            Head,
            Jaw, EyeLeft, EyeRight, LidLeft, LidRight,
            ShoulderLeft, UpperArmLeft, ForearmLeft, HandLeft, FingersLeft,
            ShoulderRight, UpperArmRight, ForearmRight, HandRight, FingersRight,
            ThighLeft, ShinLeft, FootLeft,
            ThighRight, ShinRight, FootRight,
        };

        /// <summary>Parent of each bone, by name; null means the skeleton root.</summary>
        public static string ParentOf(string bone)
        {
            switch (bone)
            {
                case Hips: return null;
                case Spine: return Hips;
                case Chest: return Spine;
                case Neck: return Chest;
                case Head: return Neck;
                case ShoulderLeft:
                case ShoulderRight: return Chest;
                case UpperArmLeft:
                case UpperArmRight: return bone == UpperArmLeft ? ShoulderLeft : ShoulderRight;
                case ForearmLeft: return UpperArmLeft;
                case ForearmRight: return UpperArmRight;
                case HandLeft: return ForearmLeft;
                case HandRight: return ForearmRight;
                case ThighLeft:
                case ThighRight: return Hips;
                case ShinLeft: return ThighLeft;
                case ShinRight: return ThighRight;
                case FootLeft: return ShinLeft;
                case FootRight: return ShinRight;
                case Jaw:
                case EyeLeft:
                case EyeRight:
                case LidLeft:
                case LidRight: return Head;
                case FingersLeft: return HandLeft;
                case FingersRight: return HandRight;
                default: throw new ArgumentOutOfRangeException(nameof(bone), bone, "Unknown humanoid bone.");
            }
        }

        public static bool IsLeft(string bone)
        {
            return bone.EndsWith("_L", StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A humanoid skeleton described as data: a joint per bone, relative to its parent, in metres,
    /// with the figure standing at the origin and its feet on y = 0.
    ///
    /// The proportions are the character. Two presets that differ only in numbers are what make the
    /// protagonist read as an adult-young hybrid and Q read as something that was never a person:
    /// the skeleton is shared, so the same animation always fits both.
    /// </summary>
    [Serializable]
    public sealed class HumanoidProportions
    {
        /// <summary>Total standing height, crown to floor.</summary>
        public float height = 1.72f;

        /// <summary>Height of the ankle: the Foot bones sit here and the sole is this far below.</summary>
        public float ankleHeight = 0.07f;

        /// <summary>
        /// The pelvis. Every other bone is the joint at the start of its own segment, so the thigh
        /// bone hangs a short way below this (the hip joint proper), not at the knee.
        /// </summary>
        public Vector3 hips = new Vector3(0f, 0.94f, 0f);
        public Vector3 spine = new Vector3(0f, 0.16f, 0f);
        public Vector3 chest = new Vector3(0f, 0.17f, 0f);
        public Vector3 neck = new Vector3(0f, 0.15f, 0f);
        public Vector3 head = new Vector3(0f, 0.06f, 0f);

        public Vector3 shoulder = new Vector3(0.058f, 0.1f, 0f);
        public Vector3 upperArm = new Vector3(0.145f, 0f, 0f);
        public Vector3 forearm = new Vector3(0f, -0.28f, 0f);
        public Vector3 hand = new Vector3(0f, -0.25f, 0f);

        public Vector3 thigh = new Vector3(0.086f, -0.07f, 0f);
        public Vector3 shin = new Vector3(0f, -0.41f, 0f);

        /// <summary>Knee to ankle. The foot bone is the ankle joint; the sole hangs ankleHeight below it.</summary>
        public Vector3 foot = new Vector3(0f, -0.39f, 0f);

        /// <summary>
        /// Hip joint to ankle with the leg straight: the two segment offsets that hang below the thigh
        /// bone. A gait's stride, its step length and the pelvis dip that keeps the planted foot on the
        /// floor are all derived from this, so a figure with shorter legs takes shorter steps at the same
        /// authored angles instead of floating or sliding.
        /// </summary>
        public float LegLength => Mathf.Abs(shin.y) + Mathf.Abs(foot.y);

        /// <summary>Shoulder to wrist. The arm swing a gait authors is measured in pixels with this.</summary>
        public float ArmLength => Mathf.Abs(forearm.y) + Mathf.Abs(hand.y);

        /// <summary>Chin-to-crown length. This is the unit a "7 heads tall" figure is measured in.</summary>
        public float headLength = 0.245f;

        /// <summary>Half-width of the skull, front to back and side to side.</summary>
        public float headRadius = 0.088f;

        /// <summary>Depth of the ribcage, used by the mesh and by the silhouette checks.</summary>
        public float chestDepth = 0.115f;

        /// <summary>
        /// The protagonist: 7 heads tall, which is deliberately between a child (about 6) and an adult
        /// (about 7.5). Narrow shoulders (0.116 m between shoulder joints) on an adult ribcage, long
        /// adult forearms, and a head that is slightly too large for the shoulders it sits on.
        /// </summary>
        public static HumanoidProportions Protagonist()
        {
            return new HumanoidProportions
            {
                height = 1.72f,
                ankleHeight = 0.07f,
                hips = new Vector3(0f, 0.94f, 0f),
                spine = new Vector3(0f, 0.16f, 0f),
                chest = new Vector3(0f, 0.17f, 0f),
                neck = new Vector3(0f, 0.15f, 0f),
                head = new Vector3(0f, 0.06f, 0f),
                shoulder = new Vector3(0.058f, 0.10f, 0f),
                upperArm = new Vector3(0.145f, 0f, 0f),
                forearm = new Vector3(0f, -0.28f, 0f),
                hand = new Vector3(0f, -0.25f, 0f),
                thigh = new Vector3(0.086f, -0.07f, 0f),
                shin = new Vector3(0f, -0.41f, 0f),
                foot = new Vector3(0f, -0.39f, 0f),
                headLength = 0.245f,
                headRadius = 0.088f,
                chestDepth = 0.115f,
            };
        }

        /// <summary>
        /// Q, the classmate: 6.8 heads, a longer neck, thinner forearms and a smaller skull. The
        /// differences from the protagonist are small on purpose. Q should read as a person who is
        /// almost correctly proportioned, because the wrongness should be in the face and the stillness,
        /// not in a cartoon silhouette.
        /// </summary>
        public static HumanoidProportions Classmate()
        {
            return new HumanoidProportions
            {
                height = 1.615f,
                ankleHeight = 0.065f,
                hips = new Vector3(0f, 0.86f, 0f),
                spine = new Vector3(0f, 0.15f, 0f),
                chest = new Vector3(0f, 0.16f, 0f),
                neck = new Vector3(0f, 0.15f, 0f),
                head = new Vector3(0f, 0.06f, 0f),
                shoulder = new Vector3(0.052f, 0.09f, 0f),
                upperArm = new Vector3(0.128f, 0f, 0f),
                forearm = new Vector3(0f, -0.255f, 0f),
                hand = new Vector3(0f, -0.225f, 0f),
                thigh = new Vector3(0.078f, -0.06f, 0f),
                shin = new Vector3(0f, -0.375f, 0f),
                foot = new Vector3(0f, -0.36f, 0f),
                headLength = 0.235f,
                headRadius = 0.081f,
                chestDepth = 0.105f,
            };
        }

        /// <summary>
        /// N, the biology substitute teacher. The only adult in the room, and the only figure built
        /// from the outside in: an adult 7.4 heads tall (the protagonist is 7.0, Q 6.8), shoulders
        /// 0.32 m apart against the protagonist's 0.41 m, so the head reads small on a body that is
        /// still narrow. The pear shape is deliberate and it lives in the numbers, not in a scaled
        /// copy of another figure:
        ///
        ///   - shoulders in (0.040 + 0.120 per side = 0.320 m), chest 0.106 m deep;
        ///   - a waist that does not exist yet: spine, chest and hips are all wider than the chest
        ///     of the figure below her, and the knit cardigan adds the flare in the mesh;
        ///   - arms fractionally long for her frame: forearm 0.265 m and hand 0.235 m against the
        ///     protagonist's 0.280 / 0.250, on a body that is only 0.959 of his height. Her reach is
        ///     the adult part of her, and it is why the wrist can land on a podium top 0.44 m away
        ///     without her leaning over it like a child;
        ///   - a smaller foot and ankle than the protagonist, because she is not wearing boots.
        /// </summary>
        public static HumanoidProportions TeacherN()
        {
            return new HumanoidProportions
            {
                height = 1.65f,
                ankleHeight = 0.062f,
                hips = new Vector3(0f, 0.885f, 0f),
                spine = new Vector3(0f, 0.155f, 0f),
                chest = new Vector3(0f, 0.166f, 0f),
                neck = new Vector3(0f, 0.165f, 0f),
                head = new Vector3(0f, 0.055f, 0f),
                shoulder = new Vector3(0.040f, 0.085f, 0f),
                upperArm = new Vector3(0.120f, 0f, 0f),
                forearm = new Vector3(0f, -0.265f, 0f),
                hand = new Vector3(0f, -0.235f, 0f),
                thigh = new Vector3(0.082f, -0.065f, 0f),
                shin = new Vector3(0f, -0.395f, 0f),
                foot = new Vector3(0f, -0.363f, 0f),
                headLength = 0.224f,
                headRadius = 0.079f,
                chestDepth = 0.106f,
            };
        }

        /// <summary>
        /// B, the biology teacher. She exists in two places and the proportions have to serve both:
        /// the woman Q describes, and the figure the protagonist's imagination builds out of that
        /// description. So the numbers are the description, held exactly:
        ///
        ///   - 1.64 m tall, the shortest adult in the cast (protagonist 1.72, N 1.65, Q 1.615);
        ///   - slightly stooped: the spine and chest both sit forward, which is a posture the rest pose
        ///     can carry because no clip is authored for her yet --- when one is, it has to preserve
        ///     this lean rather than straighten her;
        ///   - shoulders held high and near the ears (0.030 m out, 0.098 up, against N's 0.040/0.085),
        ///     which is the hunch; a hunched figure reads as hunched from the shoulder line, not from
        ///     a bent spine alone;
        ///   - a long neck carried forward, so the head sits ahead of the shoulders. This is what makes
        ///     the silhouette bird-like, and it is the one measurement a viewer will notice if it is
        ///     removed;
        ///   - a smaller skull than N's (0.076 against 0.079) on a body of similar height, because a
        ///     small head at her height reads as a small person rather than a shrunken one. Her head is
        ///     7.4 head-lengths, the same figure as N, so the size is in the radius, not the ratio.
        ///
        /// The hook nose, the spectacles, the white coiled hair and the bird skull are in the mesh
        /// (BuildHeadFace and BuildHeadHair), not here: this table only places joints.
        /// </summary>
        public static HumanoidProportions TeacherB()
        {
            return new HumanoidProportions
            {
                height = 1.64f,
                ankleHeight = 0.060f,
                hips = new Vector3(0f, 0.875f, 0f),
                spine = new Vector3(0f, 0.150f, 0.012f),      // the stoop starts here
                chest = new Vector3(0f, 0.160f, 0.016f),      // and continues through the ribcage
                neck = new Vector3(0f, 0.168f, 0.026f),       // the long neck, carried forward
                head = new Vector3(0f, 0.062f, 0.014f),       // head ahead of the shoulders
                shoulder = new Vector3(0.030f, 0.098f, 0f),   // high and close: the hunch
                upperArm = new Vector3(0.108f, 0f, 0f),
                forearm = new Vector3(0f, -0.252f, 0f),
                hand = new Vector3(0f, -0.222f, 0f),
                thigh = new Vector3(0.078f, -0.062f, 0f),
                shin = new Vector3(0f, -0.392f, 0f),
                foot = new Vector3(0f, -0.362f, 0f),
                headLength = 0.222f,
                headRadius = 0.076f,
                chestDepth = 0.100f,
            };
        }

        /// <summary>How many head-lengths the figure is, crown to floor.</summary>
        public float HeadsTall => height / headLength;

        /// <summary>
        /// Local position, relative to the parent bone, for one bone. The skeleton is built from this
        /// table and nothing else, so changing a proportion moves the mesh and the bones together.
        /// </summary>
        public Vector3 LocalPosition(string bone)
        {
            switch (bone)
            {
                case HumanoidBones.Hips: return hips;
                case HumanoidBones.Spine: return spine;
                case HumanoidBones.Chest: return chest;
                case HumanoidBones.Neck: return neck;
                case HumanoidBones.Head: return head;
                case HumanoidBones.ShoulderLeft: return new Vector3(-shoulder.x, shoulder.y, shoulder.z);
                case HumanoidBones.ShoulderRight: return shoulder;
                case HumanoidBones.UpperArmLeft: return new Vector3(-upperArm.x, upperArm.y, upperArm.z);
                case HumanoidBones.UpperArmRight: return upperArm;
                case HumanoidBones.ForearmLeft:
                case HumanoidBones.ForearmRight: return forearm;
                case HumanoidBones.HandLeft:
                case HumanoidBones.HandRight: return hand;
                case HumanoidBones.ThighLeft: return new Vector3(-thigh.x, thigh.y, thigh.z);
                case HumanoidBones.ThighRight: return thigh;
                case HumanoidBones.ShinLeft:
                case HumanoidBones.ShinRight: return shin;
                case HumanoidBones.FootLeft:
                case HumanoidBones.FootRight: return foot;

                // Derived, never authored: see the note on these cases. `headRadius` and `headLength` are
                // the two numbers a figure's skull already carries, so a jaw that sits right on N sits
                // right on B's smaller skull without anyone re-typing a constant.
                case HumanoidBones.Jaw: return new Vector3(0f, -headLength * 0.30f, headRadius * 0.16f);
                case HumanoidBones.EyeLeft: return new Vector3(-headRadius * 0.36f, -headLength * 0.02f, headRadius * 0.70f);
                case HumanoidBones.EyeRight: return new Vector3(headRadius * 0.36f, -headLength * 0.02f, headRadius * 0.70f);
                case HumanoidBones.LidLeft: return new Vector3(-headRadius * 0.36f, headLength * 0.055f, headRadius * 0.74f);
                case HumanoidBones.LidRight: return new Vector3(headRadius * 0.36f, headLength * 0.055f, headRadius * 0.74f);
                // The fingers hang off the wrist by a fraction of the hand they belong to, for the same
                // reason the eyes do: Q's hands are smaller than the protagonist's, and a knuckle placed 62
                // mm below a wrist in metres is a knuckle that floats 4 mm off one figure's palm and buries
                // itself in another's. hand.y is the palm's own length, and 0.42 of it is where a finger
                // row starts. The x is zero on both sides because the spread of the fan is the mesh's
                // business -- three planes at 13 degrees each -- and a bone that also splayed would make the
                // two rotations impossible to reason about separately.
                case HumanoidBones.FingersLeft:
                case HumanoidBones.FingersRight:
                    return new Vector3(0f, -Mathf.Abs(hand.y) * 0.42f, Mathf.Abs(hand.y) * 0.10f);
                default: throw new ArgumentOutOfRangeException(nameof(bone), bone, "Unknown humanoid bone.");
            }
        }

        /// <summary>Absolute position of a bone in the rest pose, walking up the chain. Used by mesh building.</summary>
        public Vector3 RestPosition(string bone)
        {
            Vector3 position = Vector3.zero;
            string current = bone;
            int guard = 0;
            while (current != null)
            {
                position += LocalPosition(current);
                current = HumanoidBones.ParentOf(current);
                if (++guard > 32) throw new InvalidOperationException("Bone hierarchy has a cycle.");
            }

            return position;
        }

        /// <summary>
        /// Checks the proportion table is physically sane before anything builds from it: feet on the
        /// floor, a crown at the declared height, shoulders above hips, limbs hanging downward.
        /// </summary>
        public bool Validate(out string error)
        {
            if (height < 1.2f || height > 2.2f)
            {
                error = $"Figure height {height} m is outside the 1.2-2.2 m range this rig supports.";
                return false;
            }

            float ankle = RestPosition(HumanoidBones.FootLeft).y;
            if (Mathf.Abs(ankle - ankleHeight) > 0.02f)
            {
                error = $"Ankle sits at y = {ankle:0.000} m but ankleHeight is {ankleHeight:0.000} m.";
                return false;
            }

            float crown = RestPosition(HumanoidBones.Head).y + headLength;
            if (Mathf.Abs(crown - height) > 0.05f)
            {
                error = $"Head top is at {crown:0.000} m but the declared height is {height:0.000} m.";
                return false;
            }

            float shoulderY = RestPosition(HumanoidBones.UpperArmLeft).y;
            float hipY = RestPosition(HumanoidBones.ThighLeft).y;
            if (shoulderY <= hipY)
            {
                error = "Shoulders must sit above the hips.";
                return false;
            }

            if (forearm.y >= 0f || shin.y >= 0f || hand.y >= 0f)
            {
                error = "Arm and leg bones must hang downward (negative y offsets) in the rest pose.";
                return false;
            }

            float hipJoint = RestPosition(HumanoidBones.ThighLeft).y;
            float knee = RestPosition(HumanoidBones.ShinLeft).y;
            if (!(ankle < knee && knee < hipJoint))
            {
                error = $"Leg joints out of order: ankle {ankle:0.000} / knee {knee:0.000} / hip {hipJoint:0.000}.";
                return false;
            }

            if (foot.y >= 0f)
            {
                error = "The foot bone must hang downward from the knee (the foot bone is the ankle joint).";
                return false;
            }

            if (headLength <= 0f || headRadius <= 0f || chestDepth <= 0f)
            {
                error = "Head and chest dimensions must be positive.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        /// <summary>
        /// Shoulder span, deltoid to deltoid: the two shoulder joints plus the offset each upper arm
        /// hangs out from them (0.406 m for the protagonist, 0.320 m for N). The distance between the
        /// shoulder joints alone is <c>shoulder.x * 2f</c> — a different number answering a different
        /// question, and the proportion notes in this file and in docs/CLASSROOM_ART.md quote the span.
        /// </summary>
        public float ShoulderWidth => shoulder.x * 2f + upperArm.x * 2f;
    }

    /// <summary>Instantiates the bone transforms for a proportion table and hands back the skeleton.</summary>
    public static class HumanoidRig
    {
        public const string RootName = "Skeleton";

        /// <summary>
        /// Builds the bone hierarchy under a new "Skeleton" object. Bones start at identity rotation;
        /// the bind pose is therefore the rest pose, which is what the mesh is authored in.
        /// </summary>
        public static ProceduralSkeleton Create(Transform parent, HumanoidProportions proportions, out Transform skeletonRoot)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (proportions == null) throw new ArgumentNullException(nameof(proportions));
            if (!proportions.Validate(out string error))
            {
                throw new ArgumentException("Invalid proportions: " + error, nameof(proportions));
            }

            skeletonRoot = new GameObject(RootName).transform;
            skeletonRoot.SetParent(parent, false);
            skeletonRoot.localPosition = Vector3.zero;
            skeletonRoot.localRotation = Quaternion.identity;

            Dictionary<string, Transform> bones = new Dictionary<string, Transform>(HumanoidBones.All.Length);
            foreach (string boneName in HumanoidBones.All)
            {
                Transform bone = new GameObject(boneName).transform;
                string parentName = HumanoidBones.ParentOf(boneName);
                bone.SetParent(parentName == null ? skeletonRoot : bones[parentName], false);
                bone.localPosition = proportions.LocalPosition(boneName);
                bone.localRotation = Quaternion.identity;
                bone.localScale = Vector3.one;
                bones[boneName] = bone;
            }

            return new ProceduralSkeleton(HumanoidBones.All, skeletonRoot);
        }

        /// <summary>Puts every bone back to the rest rotation, so a pose can be applied from a known state.</summary>
        public static void ResetToRest(ProceduralSkeleton skeleton)
        {
            if (skeleton == null) throw new ArgumentNullException(nameof(skeleton));
            for (int i = 0; i < skeleton.BoneCount; i++)
            {
                skeleton.Bone(i).localRotation = Quaternion.identity;
            }
        }
    }
}