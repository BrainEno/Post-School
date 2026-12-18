using System.Collections;
using NUnit.Framework;
using PostSchool.Character;
using PostSchool.Prototype;
using PostSchool.Ui.Menu;
using PostSchool.Ui;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PostSchool.Tests.PlayMode
{
    /// <summary>
    /// PlayMode verification of character sheet allocation: all seven points can be spent, the cap
    /// is enforced at 5, reset returns to base, and confirm requires a complete build. These tests
    /// drive CharacterSheetView through its public API in the prototype scene.
    ///
    /// </summary>
    [TestFixture]
    public sealed class CharacterSheetAllocationTests
    {
        private const string PrototypeScene = "PostSchool_Prototype";

        /// <summary>
        /// A fresh CharacterBuild starts with all five attributes at base value 1 and seven free
        /// points. Total is 5 * 1 = 5, not the starting total (which includes the unspent points).
        /// </summary>
        [Test]
        public void Fresh_build_has_base_values_and_seven_free_points()
        {
            var build = new CharacterBuild();

            Assert.AreEqual(CharacterBuild.AttributeCount, 5, "five core attributes");
            foreach (var attr in System.Enum.GetValues(typeof(CoreAttribute)))
            {
                Assert.AreEqual(CharacterBuild.BaseValue, build.GetValue((CoreAttribute)attr),
                    $"{(CoreAttribute)attr} starts at base value {CharacterBuild.BaseValue}");
            }

            Assert.AreEqual(CharacterBuild.FreePoints, build.RemainingPoints,
                "seven unspent creation points");
            Assert.AreEqual(CharacterBuild.AttributeCount * CharacterBuild.BaseValue, build.Total,
                "total is the five base values, not including unspent points");
            Assert.IsFalse(build.IsComplete, "build is not complete until points are spent");
        }

        /// <summary>
        /// All seven points can be spent across attributes without exceeding the cap. After spending,
        /// RemainingPoints is 0 and IsComplete is true.
        /// </summary>
        [Test]
        public void All_seven_points_can_be_spent()
        {
            var build = new CharacterBuild();

            int spent = 0;
            foreach (var attr in new[]
                     {
                         CoreAttribute.Physique, CoreAttribute.Psyche,
                         CoreAttribute.Intellect, CoreAttribute.Perception,
                         CoreAttribute.Imagination
                     })
            {
                while (build.RemainingPoints > 0 && build.GetValue(attr) < CharacterBuild.AttributeCap)
                {
                    Assert.IsTrue(build.TryAdjust(attr, 1), $"could not allocate to {attr}");
                    spent++;
                }
            }

            Assert.AreEqual(CharacterBuild.FreePoints, spent, "all seven points were spent");
            Assert.AreEqual(0, build.RemainingPoints, "no points remain");
            Assert.IsTrue(build.IsComplete, "build is complete");
        }

        /// <summary>
        /// The cap is enforced: no attribute can exceed 5. TryAdjust returns false when at cap.
        /// </summary>
        [Test]
        public void Attribute_cap_is_enforced()
        {
            var build = new CharacterBuild();

            // Raise Physique to the cap.
            while (build.TryAdjust(CoreAttribute.Physique, 1)) { }

            Assert.AreEqual(CharacterBuild.AttributeCap, build.GetValue(CoreAttribute.Physique),
                "Physique reaches the cap of 5");
            Assert.IsFalse(build.TryAdjust(CoreAttribute.Physique, 1),
                "cannot raise Physique above the cap");
            Assert.AreEqual(CharacterBuild.AttributeCap, build.GetValue(CoreAttribute.Physique),
                "Physique stays at the cap after a refused adjustment");
        }

        /// <summary>
        /// Reset returns all attributes to base value and clears earned points. After reset,
        /// RemainingPoints is back to 7 and IsComplete is false.
        /// </summary>
        [Test]
        public void Reset_returns_to_base_build()
        {
            var build = new CharacterBuild();

            // Spend all points.
            while (build.RemainingPoints > 0)
            {
                build.TryAdjust(CoreAttribute.Physique, 1);
                if (build.GetValue(CoreAttribute.Physique) >= CharacterBuild.AttributeCap)
                    break;
            }
            foreach (var attr in new[] { CoreAttribute.Psyche, CoreAttribute.Intellect })
            {
                while (build.RemainingPoints > 0 && build.GetValue(attr) < CharacterBuild.AttributeCap)
                    build.TryAdjust(attr, 1);
            }

            Assert.IsTrue(build.IsComplete, "build was complete before reset");

            build.Reset();

            foreach (var attr in System.Enum.GetValues(typeof(CoreAttribute)))
            {
                Assert.AreEqual(CharacterBuild.BaseValue, build.GetValue((CoreAttribute)attr),
                    $"{(CoreAttribute)attr} returns to base after reset");
            }
            Assert.AreEqual(CharacterBuild.FreePoints, build.RemainingPoints,
                "seven points are available again after reset");
            Assert.IsFalse(build.IsComplete, "build is not complete after reset");
        }

        /// <summary>
        /// Confirm requires IsComplete and IsValid. A build with unspent points cannot be confirmed.
        /// </summary>
        [Test]
        public void Confirm_requires_complete_and_valid_build()
        {
            var build = new CharacterBuild();

            // Not complete: 7 points unspent.
            Assert.IsFalse(build.IsComplete, "incomplete build is not confirmable");

            // Spend all points on one attribute (capped at 5, so only 4 can go to Physique).
            while (build.TryAdjust(CoreAttribute.Physique, 1)) { }
            // Still 3 points left, cannot complete with one attribute.
            Assert.IsFalse(build.IsComplete, "cannot complete by overfilling one attribute");

            // Spend remaining across other attributes to complete.
            foreach (var attr in new[] { CoreAttribute.Psyche, CoreAttribute.Intellect, CoreAttribute.Perception, CoreAttribute.Imagination })
            {
                while (build.RemainingPoints > 0 && build.GetValue(attr) < CharacterBuild.AttributeCap)
                    build.TryAdjust(attr, 1);
            }

            Assert.IsTrue(build.IsComplete, "build is complete after spending all points");
            Assert.IsTrue(build.IsValid(out string error), $"valid build: {error}");
        }

        /// <summary>
        /// Earned points (TryRaiseEarned) are tracked separately from creation points. They do not
        /// consume RemainingPoints and can raise an attribute past what creation alone allows only
        /// up to the cap.
        /// </summary>
        [Test]
        public void Earned_points_are_separate_from_creation_budget()
        {
            var build = new CharacterBuild();

            // Spend all creation points.
            while (build.RemainingPoints > 0)
            {
                build.TryAdjust(CoreAttribute.Physique, 1);
                if (build.GetValue(CoreAttribute.Physique) >= CharacterBuild.AttributeCap)
                    break;
            }
            foreach (var attr in new[] { CoreAttribute.Psyche, CoreAttribute.Intellect })
            {
                while (build.RemainingPoints > 0 && build.GetValue(attr) < CharacterBuild.AttributeCap)
                    build.TryAdjust(attr, 1);
            }

            Assert.AreEqual(0, build.RemainingPoints, "creation budget exhausted");
            Assert.AreEqual(0, build.EarnedPoints, "no earned points yet");

            // Earned points can raise an attribute that's below cap.
            Assert.IsTrue(build.TryRaiseEarned(CoreAttribute.Perception),
                "can earn a point in an attribute below cap");
            Assert.AreEqual(1, build.EarnedPoints, "one earned point recorded");
            // RemainingPoints is unchanged by earned growth.
            Assert.AreEqual(0, build.RemainingPoints, "creation budget still exhausted after earning");

            // Cannot earn past cap.
            while (build.TryRaiseEarned(CoreAttribute.Perception)) { }
            Assert.AreEqual(CharacterBuild.AttributeCap, build.GetValue(CoreAttribute.Perception),
                "earned growth stops at cap");
        }

        /// <summary>
        /// In the prototype scene, the character sheet is the first screen while the build is
        /// incomplete and closes when the build is complete. This is the Q→attributes gate.
        /// </summary>
        [UnityTest]
        public IEnumerator Sheet_closes_when_build_is_complete()
        {
            // The classroom is reached through a real start request now, never as a first screen.
            GameLaunchRequest.BeginNewGame(1);
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap);

            // Build starts incomplete.
            Assert.IsFalse(bootstrap.BuildComplete, "build starts incomplete");

            // The allocation sheet is the first screen: visible as soon as the scene loads, before
            // the classroom opening has started.
            var sheet = Object.FindObjectOfType<CharacterSheetView>();
            Assert.IsNotNull(sheet);
            Assert.IsTrue(sheet.IsVisible, "sheet is visible when build is incomplete");

            // Complete the build.
            var build = bootstrap.Build;
            Assert.IsNotNull(build);

            foreach (var attr in new[] { CoreAttribute.Physique, CoreAttribute.Psyche, CoreAttribute.Intellect, CoreAttribute.Perception, CoreAttribute.Imagination })
            {
                while (build.RemainingPoints > 0 && build.GetValue(attr) < CharacterBuild.AttributeCap)
                    build.TryAdjust(attr, 1);
            }

            Assert.IsTrue(build.IsComplete, "all seven points spent");
            Assert.IsFalse(bootstrap.BuildComplete, "spending points alone does not bypass confirmation");
            sheet.Confirm();
            Assert.IsTrue(bootstrap.BuildComplete, "the real confirmation action completes the build");
            Assert.IsFalse(sheet.IsVisible, "confirmation closes the sheet");
        }

        /// <summary>
        /// The creation panel exposes unit decrement controls, returns the point to the shared budget,
        /// and disables the control again at the base value.
        /// </summary>
        [UnityTest]
        public IEnumerator Sheet_can_reallocate_a_single_point()
        {
            // The classroom is reached through a real start request now, never as a first screen.
            GameLaunchRequest.BeginNewGame(1);
            yield return SceneManager.LoadSceneAsync(PrototypeScene);
            yield return null;

            var bootstrap = Object.FindObjectOfType<PrototypeSceneBootstrap>();
            Assert.IsNotNull(bootstrap);
            CharacterSheetView sheet = Object.FindObjectOfType<CharacterSheetView>();
            Assert.IsNotNull(sheet);
            Assert.IsTrue(sheet.IsVisible);

            Button allocate = GameObject.Find("Allocate Physique").GetComponent<Button>();
            Button deallocate = GameObject.Find("Deallocate Physique").GetComponent<Button>();
            Assert.IsNotNull(allocate);
            Assert.IsNotNull(deallocate);
            Assert.IsFalse(deallocate.interactable, "a base-value attribute cannot be reduced");

            allocate.onClick.Invoke();
            Assert.AreEqual(2, bootstrap.Build.GetValue(CoreAttribute.Physique));
            Assert.AreEqual(CharacterBuild.FreePoints - 1, bootstrap.Build.RemainingPoints);
            Assert.IsTrue(deallocate.interactable, "the new point can be returned");

            deallocate.onClick.Invoke();
            Assert.AreEqual(CharacterBuild.BaseValue, bootstrap.Build.GetValue(CoreAttribute.Physique));
            Assert.AreEqual(CharacterBuild.FreePoints, bootstrap.Build.RemainingPoints);
            Assert.IsFalse(deallocate.interactable, "the decrement disables again at the base value");
            Assert.IsTrue(sheet.IsVisible, "reallocation does not start the game or close the sheet");
        }

        /// <summary>
        /// Allocate with delta other than +1 or -1 is refused: TryAdjust only accepts unit steps.
        /// </summary>
        [Test]
        public void TryAdjust_only_accepts_unit_steps()
        {
            var build = new CharacterBuild();

            Assert.IsFalse(build.TryAdjust(CoreAttribute.Physique, 0), "delta 0 is refused");
            Assert.IsFalse(build.TryAdjust(CoreAttribute.Physique, 2), "delta 2 is refused");
            Assert.IsFalse(build.TryAdjust(CoreAttribute.Physique, -2), "delta -2 is refused");
            Assert.AreEqual(CharacterBuild.BaseValue, build.GetValue(CoreAttribute.Physique),
                "Physique unchanged after refused adjustments");
        }

        /// <summary>
        /// Decrementing below base value is refused: TryAdjust with -1 at base returns false.
        /// </summary>
        [Test]
        public void Cannot_decrement_below_base_value()
        {
            var build = new CharacterBuild();

            Assert.IsFalse(build.TryAdjust(CoreAttribute.Physique, -1),
                "cannot decrement below base value 1");
            Assert.AreEqual(CharacterBuild.BaseValue, build.GetValue(CoreAttribute.Physique),
                "Physique stays at base value");
        }

        /// <summary>
        /// CopyValues returns a snapshot; restoring through TryRestoreValues replaces the build.
        /// </summary>
        [Test]
        public void CopyValues_and_restore_preserve_build()
        {
            var build = new CharacterBuild();

            // Spend some points.
            build.TryAdjust(CoreAttribute.Physique, 1);
            build.TryAdjust(CoreAttribute.Psyche, 1);
            build.TryAdjust(CoreAttribute.Intellect, 1);

            var snapshot = build.CopyValues();

            // Spend more.
            build.TryAdjust(CoreAttribute.Perception, 1);
            build.TryAdjust(CoreAttribute.Imagination, 1);

            // Restore the snapshot.
            Assert.IsTrue(build.TryRestoreValues(snapshot, out string error),
                $"restore succeeded: {error}");

            foreach (var attr in System.Enum.GetValues(typeof(CoreAttribute)))
            {
                Assert.AreEqual(snapshot[(int)attr], build.GetValue((CoreAttribute)attr),
                    $"{(CoreAttribute)attr} restored to snapshot value");
            }
        }
    }
}
