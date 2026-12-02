using System;
using UnityEngine;

namespace PostSchool.Character
{
    /// <summary>
    /// How one character walks: the amplitudes a walk cycle is built from, and the ground speed they are
    /// authored to carry (docs/VISUAL_FIDELITY_PLAN.md stage 3).
    ///
    /// A gait is data, not a pose by hand, for the same reason the room is data: three people in this
    /// slice have to walk differently, and if each walk were four more hand-tuned poses the only thing
    /// keeping them apart would be someone remembering to keep them apart. Here the difference is numbers
    /// with names, and <c>tools/gait_check.py</c> reads them: it rejects a gait whose stride does not carry
    /// the speed it claims (that is foot-slide, the single most visible thing a walk can get wrong), and it
    /// rejects a cast whose arms all swing the same.
    ///
    /// Two things are deliberately NOT fields here, because deriving them is what makes the numbers honest:
    ///
    ///   * <b>the root dip</b> — computed from the lead leg's angle and the figure's own leg length, so the
    ///     planted foot is on the floor at contact instead of floating a centimetre above it;
    ///   * <b>the ground speed</b> — a walk's tempo is stride over cadence, so <see cref="AuthoredSpeed"/>
    ///     is checked against <see cref="StepMetres"/> and <see cref="CycleSeconds"/> rather than trusted.
    /// </summary>
    [Serializable]
    public sealed class HumanoidGait
    {
        /// <summary>Shortest note worth having; the same rule the room's shots follow.</summary>
        public const int MinNoteCharacters = 40;

        /// <summary>The leg a planted foot is measured against, when no figure is supplied.</summary>
        public const float ReferenceLegMetres = 0.80f;

        public string id;

        /// <summary>One full cycle: left contact, right contact. Two steps.</summary>
        public float cycleSeconds = 0.92f;

        /// <summary>
        /// The speed this walk is authored to carry. Not a wish: the gate recomputes it from the stride and
        /// the cadence and refuses a gait that disagrees, because the difference between the two is the
        /// distance the feet slide.
        /// </summary>
        public float speedMetresPerSecond = 1.25f;

        /// <summary>How far the lead thigh reaches forward at contact, degrees.</summary>
        public float strideDegrees = 24f;

        /// <summary>How far the trailing thigh still reaches back at that same contact, degrees.</summary>
        public float trailingLegDegrees = 14f;

        /// <summary>Knee bend at the passing position. A shuffle keeps this small.</summary>
        public float kneeBendAtPassDegrees = 40f;

        /// <summary>How hard the toe lifts at pass, degrees. Under about six reads as dragging.</summary>
        public float footLiftDegrees = 14f;

        /// <summary>Upper-arm swing, degrees. This is the number the protagonist is characterised by.</summary>
        public float armSwingDegrees = 14f;

        /// <summary>Forearm bend held through the cycle, degrees.</summary>
        public float elbowBendDegrees = 12f;

        /// <summary>How far the elbows stand off the body, degrees of roll.</summary>
        public float armOutDegrees = 4f;

        /// <summary>
        /// A forward bias held on both arms through the whole cycle, degrees. This is where "carrying
        /// oneself tight" lives: on an upper arm a forward limb is a negative pitch, so a raised number
        /// puts the hands in front of the pockets and takes them out of the swing. At armSwingDegrees 5 and
        /// this at 12 the arm never once comes behind the body, which is the whole gesture.
        /// </summary>
        public float armForwardHoldDegrees = 0f;

        /// <summary>Spine flex forward, degrees.</summary>
        public float hunchDegrees = 3f;

        /// <summary>Neck flex: how far the chin is off the chest, degrees.</summary>
        public float headDuckDegrees = 1f;

        /// <summary>Chest counter-rotation against the pelvis, degrees. A stiff walk has little.</summary>
        public float hipTwistDegrees = 5f;

        /// <summary>
        /// 0 to 1: how much the left arm under-swings compared with the right. A person carrying something
        /// in one hand — a school bag on one shoulder, a register under one arm — is not symmetric, and a
        /// walk that is perfectly symmetric is the one that reads as a rig.
        /// </summary>
        public float asymmetry = 0f;

        /// <summary>Why this walk belongs to this character. Required, and the gate insists on it.</summary>
        public string note;

        /// <summary>The gait's own name for its clip, so the log and the preview agree.</summary>
        public string ClipName => "Walk " + id;

        /// <summary>One step: the distance between a left footfall and the right one that follows.</summary>
        public float StepMetres(float legLengthMetres)
        {
            // Both legs hang from the same pelvis, so the ankles are apart by L·sin(forward) + L·sin(back)
            // at contact. That gap is exactly what one step has to close.
            return legLengthMetres * (Mathf.Sin(strideDegrees * Mathf.Deg2Rad)
                + Mathf.Sin(trailingLegDegrees * Mathf.Deg2Rad));
        }

        /// <summary>A cycle is two steps, so this is the ground the body covers in <see cref="cycleSeconds"/>.</summary>
        public float CycleMetres(float legLengthMetres)
        {
            return 2f * StepMetres(legLengthMetres);
        }

        /// <summary>The speed this stride and cadence actually produce, in metres per second.</summary>
        public float GroundSpeed(float legLengthMetres)
        {
            return CycleMetres(legLengthMetres) / Mathf.Max(0.01f, cycleSeconds);
        }

        /// <summary>
        /// How far the pelvis drops at contact, so the lead foot is on the floor rather than hovering.
        /// Straight leg at <see cref="strideDegrees"/> reaches <c>L·(1 − cos θ)</c> less far down than the
        /// same leg hanging vertical; the trailing knee bends, so the pelvis does not drop the full amount
        /// twice over — hence one term, not two.
        /// </summary>
        public float DipMetres(float legLengthMetres)
        {
            return legLengthMetres * (1f - Mathf.Cos(strideDegrees * Mathf.Deg2Rad));
        }

        /// <summary>
        /// The swing the under-swinging side gets: the left arm, the side that is carrying something. With
        /// asymmetry at zero both arms match, which is how a walk starts to read as a rig.
        /// </summary>
        public float UnderSwungArmDegrees => armSwingDegrees * (1f - Mathf.Clamp01(asymmetry));

        public bool Validate(out string error)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                error = "a gait has no id, and its clip, its log line and the gate's table all name it by that.";
                return false;
            }

            if (!(cycleSeconds >= 0.55f && cycleSeconds <= 1.40f))
            {
                error = $"gait '{id}' cycles in {cycleSeconds:0.00} s; a walk is between 0.55 and 1.40 s, "
                    + "and outside that band it is a run or a crawl, which is not what this slice's room is for.";
                return false;
            }

            if (!(strideDegrees > 0f && strideDegrees <= 32f) || !(trailingLegDegrees >= 0f && trailingLegDegrees <= 26f))
            {
                error = $"gait '{id}' swings its legs {strideDegrees:0.#}/{trailingLegDegrees:0.#} deg; the "
                    + "legs stay inside 0-32 forward and 0-26 back, or the sole leaves the floor entirely.";
                return false;
            }

            if (kneeBendAtPassDegrees < 6f || kneeBendAtPassDegrees > 70f)
            {
                error = $"gait '{id}' bends the passing knee {kneeBendAtPassDegrees:0.#} deg; 6-70 is the range a walk can be.";
                return false;
            }

            if (footLiftDegrees < 2f || footLiftDegrees > 34f)
            {
                error = $"gait '{id}' lifts its toe {footLiftDegrees:0.#} deg at pass; 2-34 deg, or the foot is either dragged or kicked.";
                return false;
            }

            if (armSwingDegrees < 0f || armSwingDegrees > 30f)
            {
                error = $"gait '{id}' swings its arms {armSwingDegrees:0.#} deg; 0-30, and 0 is reserved for a figure with no arms to swing.";
                return false;
            }

            if (elbowBendDegrees < 0f || elbowBendDegrees > 60f || armOutDegrees < 0f || armOutDegrees > 14f
                || armForwardHoldDegrees < 0f || armForwardHoldDegrees > 25f)
            {
                error = $"gait '{id}' holds its arms outside the authored band (elbow 0-60, out 0-14, forward hold 0-25).";
                return false;
            }

            if (hunchDegrees < 0f || hunchDegrees > 16f || headDuckDegrees < 0f || headDuckDegrees > 12f
                || hipTwistDegrees < 0f || hipTwistDegrees > 10f)
            {
                error = $"gait '{id}' leans or twists past what a person does walking indoors (hunch 0-16, duck 0-12, twist 0-10).";
                return false;
            }

            if (asymmetry < 0f || asymmetry > 0.8f)
            {
                error = $"gait '{id}' is {asymmetry:0.##} asymmetric; 0-0.8, and above that the walk is an injury, not a character.";
                return false;
            }

            if (!(speedMetresPerSecond > 0.4f && speedMetresPerSecond <= 2.6f))
            {
                error = $"gait '{id}' claims {speedMetresPerSecond:0.00} m/s; a walk this project renders is 0.4-2.6 m/s.";
                return false;
            }

            string reason = note == null ? string.Empty : note.Trim();
            if (reason.Length < MinNoteCharacters)
            {
                error = $"gait '{id}' explains itself in {reason.Length} characters; a walk needs at least "
                    + $"{MinNoteCharacters}, because the person who retunes it needs to know what it is for.";
                return false;
            }

            error = null;
            return true;
        }
    }

    /// <summary>
    /// The slice's three walks. One per character, and each one is the character's most legible acting
    /// choice at the distances this room is played at: at the follow camera a whole body is 166 px, and
    /// the one thing that survives that size is how the arms move.
    /// </summary>
    public static class HumanoidGaits
    {
        public const string ProtagonistId = "protagonist";
        public const string ClassmateId = "classmate_q";
        public const string TeacherId = "teacher_n";

        /// <summary>
        /// The protagonist walks like someone who does not want to be seen walking: the arms barely move,
        /// the elbows stay pinned to the body, the shoulders are hauled up and the chin is down. The stride
        /// is normal — a person crossing a classroom takes normal steps — and the constraint is carried by
        /// everything above the hips, which is what the camera is actually looking at.
        /// </summary>
        public static HumanoidGait Protagonist()
        {
            return new HumanoidGait
            {
                id = ProtagonistId,
                cycleSeconds = 0.865f,
                speedMetresPerSecond = 1.20f,
                strideDegrees = 24f,
                trailingLegDegrees = 14f,
                kneeBendAtPassDegrees = 24f,
                footLiftDegrees = 5f,
                armSwingDegrees = 5f,
                elbowBendDegrees = 20f,
                armOutDegrees = 1.2f,
                armForwardHoldDegrees = 12f,
                hunchDegrees = 8f,
                headDuckDegrees = 6f,
                hipTwistDegrees = 2f,
                asymmetry = 0.45f,
                note = "拘束: the arms barely swing (5 deg against Q's 16) and the left less than the right, "
                    + "because that is the shoulder the bag hangs from; the stride is a normal one, so what "
                    + "reads at 9 m is a body that has decided not to be noticed.",
            };
        }

        /// <summary>
        /// Q is the loosest walker in the room, and the only one whose arms do the work: a long slow cycle,
        /// a head that stays level, a waist that turns. Against the protagonist this is the loudest
        /// contrast in the slice, which is why it lives in the arms and not in the legs.
        /// </summary>
        public static HumanoidGait Classmate()
        {
            return new HumanoidGait
            {
                id = ClassmateId,
                cycleSeconds = 1.10f,
                speedMetresPerSecond = 1.00f,
                strideDegrees = 26f,
                trailingLegDegrees = 18f,
                kneeBendAtPassDegrees = 44f,
                footLiftDegrees = 17f,
                armSwingDegrees = 16f,
                elbowBendDegrees = 8f,
                armOutDegrees = 5f,
                armForwardHoldDegrees = 2f,
                hunchDegrees = 2f,
                headDuckDegrees = 0f,
                hipTwistDegrees = 6f,
                asymmetry = 0.1f,
                note = "Loose and unhurried: 1.10 s per cycle, arms out 5 deg off the body and swinging 16, "
                    + "waist turning with the stride. Q is the only one in the room who walks like nobody "
                    + "is watching, so the arms carry it and the head stays level.",
            };
        }

        /// <summary>
        /// N walks like someone late with a stack of papers: the shortest cycle in the cast, a brisk cadence,
        /// and one arm doing almost nothing because it is holding the register. She is the only figure whose
        /// asymmetry is larger than the protagonist's, and for a different reason — his is tension, hers is
        /// a task.
        /// </summary>
        public static HumanoidGait Teacher()
        {
            return new HumanoidGait
            {
                id = TeacherId,
                cycleSeconds = 0.80f,
                speedMetresPerSecond = 1.32f,
                strideDegrees = 25f,
                trailingLegDegrees = 16f,
                kneeBendAtPassDegrees = 40f,
                footLiftDegrees = 20f,
                armSwingDegrees = 12f,
                elbowBendDegrees = 7f,
                armOutDegrees = 3f,
                armForwardHoldDegrees = 4f,
                hunchDegrees = 4f,
                headDuckDegrees = 2f,
                hipTwistDegrees = 4f,
                asymmetry = 0.55f,
                note = "Late, not relaxed: 0.80 s per cycle with the toe picked up high, one arm held in for "
                    + "the register and the other swinging 12. The asymmetry is bigger than the "
                    + "protagonist's on purpose, and for the opposite reason: his is a body closing up, "
                    + "hers is a hand that is busy.",
            };
        }

        public static HumanoidGait ById(string gaitId)
        {
            if (gaitId == ClassmateId) return Classmate();
            if (gaitId == TeacherId) return Teacher();
            return Protagonist();
        }

        public static HumanoidGait[] All()
        {
            return new[] { Protagonist(), Classmate(), Teacher() };
        }
    }
}
