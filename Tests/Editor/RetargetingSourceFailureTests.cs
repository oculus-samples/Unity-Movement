// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using System.Reflection;
using Meta.XR.Movement.AI;
using Meta.XR.Movement.Retargeting;
using NUnit.Framework;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using static Meta.XR.Movement.MSDKUtility;
using PropertyAttribute = NUnit.Framework.PropertyAttribute;

namespace Meta.XR.Movement.Editor.Tests
{
    /// <summary>
    /// The character must keep its scale and placement while its source has nothing to give yet: body tracking
    /// has no skeleton (empty T-pose), or the AI Motion Synthesizer hasn't produced a pose.
    /// </summary>
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class RetargetingSourceFailureTests
    {
        private const string _prefabPath =
            "Packages/com.meta.xr.sdk.movement/Samples/BodyTrackingSamples/Body/Prefabs/RealisticCharacter.prefab";

        [Test]
        public void UpdateSourceReferencePose_EmptyTPose_KeepsRootScale()
        {
            var character = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(_prefabPath));
            var skeleton = new SkeletonRetargeter
            {
                RetargetingBehavior = RetargetingBehavior.RotationsAndPositions
            };
            var emptyTPose = new NativeArray<NativeTransform>(0, Allocator.Temp);
            try
            {
                skeleton.Setup(character.GetComponentInChildren<CharacterRetargeter>().Config);

                // The scale comes from a target pose buffer allocated uninitialized: make its garbage explicit.
                var targetReferencePose = (NativeArray<NativeTransform>)typeof(SkeletonRetargeter)
                    .GetField("_targetReferencePose", BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetValue(skeleton);
                for (var i = 0; i < targetReferencePose.Length; i++)
                {
                    targetReferencePose[i] = new NativeTransform(
                        new Quaternion(float.NaN, float.NaN, float.NaN, float.NaN),
                        Vector3.one * float.NaN, Vector3.one * float.NaN);
                }

                // The native plugin logs why it rejects the empty T-pose.
                LogAssert.ignoreFailingMessages = true;
                skeleton.UpdateSourceReferencePose(emptyTPose, null);
                Assert.IsTrue(skeleton.Update(skeleton.SourceMaxTPose, null));

                Assert.AreEqual(Vector3.one, skeleton.RootScale);
            }
            finally
            {
                skeleton.Dispose();
                emptyTPose.Dispose();
                Object.DestroyImmediate(character);
            }
        }

        [Test]
        public void ApplyRootMotion_BeforeFirstBlendedPose_KeepsRootRotation()
        {
            var root = new GameObject(nameof(ApplyRootMotion_BeforeFirstBlendedPose_KeepsRootRotation));
            try
            {
                var rotation = Quaternion.Euler(0, 90, 0);
                root.transform.SetLocalPositionAndRotation(Vector3.forward, rotation);
                var synthesizer = new AIMotionSynthesizer(
                    new AIMotionSynthesizerConfig { RootMotionMode = RootMotionMode.ApplyRootMotion }, root.transform);

                synthesizer.ApplyRootMotion();

                Assert.IsTrue(root.transform.localRotation == rotation, $"Root rotation {root.transform.localRotation}");
                Assert.AreEqual(Vector3.forward, root.transform.localPosition);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
