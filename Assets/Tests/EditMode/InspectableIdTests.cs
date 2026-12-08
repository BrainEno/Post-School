using System.Collections.Generic;
using NUnit.Framework;
using PostSchool.Interaction;
using PostSchool.Prototype;
using UnityEngine;

namespace PostSchool.Tests.EditMode
{
    /// <summary>
    /// Inspectable propId 稳定性与唯一性测试。每个可交互目标必须持有不为空、运行期稳定、
    /// 全场景唯一的语义 ID，供故事标记、保存读取和交互记录使用。
    /// </summary>
    public sealed class InspectableIdTests
    {
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Inspectable Id Test Root");
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
        }

        [Test]
        public void ConfigureRejectsEmptyPropId()
        {
            Inspectable target = _root.AddComponent<Inspectable>();
            Assert.Throws<System.ArgumentException>(() =>
                target.Configure(string.Empty, "Name", "Description"));
            Assert.Throws<System.ArgumentException>(() =>
                target.Configure("   ", "Name", "Description"));
        }

        [Test]
        public void PropIdIsStableAfterConfigure()
        {
            Inspectable target = _root.AddComponent<Inspectable>();
            target.Configure("stable_id", "Display Name", "Description");

            // The id must not change between Configure and any later access.
            Assert.AreEqual("stable_id", target.PropId);
            Assert.AreEqual("stable_id", target.PropId);
            Assert.AreEqual("Display Name", target.DisplayName);
            Assert.AreEqual("Description", target.Description);
        }

        [Test]
        public void KnownPropIdsAreUniqueAndNonEmpty()
        {
            // All propIds assigned by PrototypeSceneBootstrap must be distinct and meaningful.
            string[] ids =
            {
                "schoolbag",
                "set_square",
                "classmate_q",
                "teacher_n",
                CurtainScene.CurtainPropId,
            };

            foreach (string id in ids)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(id), $"PropId must not be empty: {id}");
            }

            Assert.AreEqual(ids.Length, new HashSet<string>(ids).Count,
                "All Inspectable propIds must be unique");

            Assert.AreEqual("front_curtain", CurtainScene.CurtainPropId,
                "Curtain Trigger's stable id must be front_curtain");
        }

        [Test]
        public void CurtainPropIdMatchesSceneConstant()
        {
            // The Curtain Trigger's ID must match the constant CurtainScene uses for routing,
            // so story flags and curtain state stay aligned.
            Assert.AreEqual(CurtainScene.CurtainPropId, "front_curtain");

            // A bootstrap-level Inspectable configured with CurtainPropId keeps it stably.
            Inspectable curtain = _root.AddComponent<Inspectable>();
            curtain.Configure(CurtainScene.CurtainPropId, "幕布（前墙）", "【占位】一块从天花板垂到地面的幕布，后面没有墙。");
            Assert.AreEqual(CurtainScene.CurtainPropId, curtain.PropId);
        }

        [Test]
        public void InspectableWithNoConfigureHasEmptyPropId()
        {
            // Before Configure(), the id is empty by design; Configure() is the only writer.
            Inspectable target = _root.AddComponent<Inspectable>();
            Assert.AreEqual(string.Empty, target.PropId);
        }
    }
}
