// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

#if ISDK_DEFINED
using System.Text.RegularExpressions;
using Meta.XR.Movement.BodyTrackingForFitness;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using PropertyAttribute = NUnit.Framework.PropertyAttribute;
using UnityEngine.TestTools;

namespace Meta.XR.Movement.Editor.Tests
{
    /// <summary>
    /// Verifies that switching a prefab instance skeleton to Flat Hierarchy in edit mode
    /// doesn't log an error per bone (T298892815).
    /// </summary>
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class BodyPoseBoneTransformsTests
    {
        private const string _prefabPath = "Assets/BodyPoseBoneTransformsTests_Skeleton.prefab";
        private GameObject _instance;

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_instance);
            AssetDatabase.DeleteAsset(_prefabPath);
        }

        [Test]
        public void FlatHierarchy_OnPrefabInstance_LogsOneWarningInsteadOfErrors()
        {
            var skeleton = InstantiateSkeletonPrefab(BodyPoseBoneTransforms.TransformHierarchy.TreeHierarchy);
            Transform bones = skeleton.BoneContainer;
            Assert.AreEqual(1, bones.childCount, "Tree Hierarchy should have one root bone");

            LogAssert.Expect(LogType.Warning, new Regex("can't re-parent"));
            skeleton.ParentHierarchy = BodyPoseBoneTransforms.TransformHierarchy.FlatHierarchy;

            LogAssert.NoUnexpectedReceived();
            Assert.AreEqual(1, bones.childCount, "Prefab instance bones should stay where they are");
        }

        [Test]
        public void FlatHierarchy_OnAlreadyFlatPrefabInstance_LogsNothing()
        {
            var skeleton = InstantiateSkeletonPrefab(BodyPoseBoneTransforms.TransformHierarchy.FlatHierarchy);
            Assert.AreEqual(FullBodySkeletonTPose.TPose.ExpectedBoneCount, skeleton.BoneContainer.childCount,
                "Flat Hierarchy should have every bone under the container");

            int logs = 0;
            Application.LogCallback countLogs = (message, stackTrace, type) => logs++;
            Application.logMessageReceived += countLogs;
            try
            {
                skeleton.RefreshHierarchy();
            }
            finally
            {
                Application.logMessageReceived -= countLogs;
            }

            Assert.AreEqual(0, logs, "Bones that are already flat need no re-parenting, so nothing to warn about");
        }

        private BodyPoseBoneTransforms InstantiateSkeletonPrefab(
            BodyPoseBoneTransforms.TransformHierarchy hierarchy)
        {
            var source = new GameObject("Skeleton");
            var skeleton = source.AddComponent<BodyPoseBoneTransforms>();
            skeleton.BodyPose = new FullBodySkeletonTPose();
            skeleton.RefreshHierarchy();
            skeleton.ParentHierarchy = hierarchy;
            PrefabUtility.SaveAsPrefabAsset(source, _prefabPath);
            Object.DestroyImmediate(source);

            _instance = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(_prefabPath));
            return _instance.GetComponent<BodyPoseBoneTransforms>();
        }
    }
}
#endif
