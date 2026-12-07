// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using System;
using System.Linq;
using Meta.XR.Movement.Retargeting;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static Meta.XR.Movement.MSDKUtility;
using PropertyAttribute = NUnit.Framework.PropertyAttribute;

namespace Meta.XR.Movement.Editor.Tests
{
    /// <summary>
    /// The target processors of the sample characters store joints as indices into the config's
    /// target skeleton. Regenerating a config with a different joint list must not make a processor
    /// silently drive other joints (e.g. "Anim on" in the Body sample waving a finger instead of the arm).
    /// </summary>
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class SampleProcessorJointsTests
    {
        private const string _root = "Packages/com.meta.xr.sdk.movement/Samples/";
        private const string _bodyScene = _root + "BodyTrackingSamples/Scenes/MovementBody.unity";
        private const string _hipPinning = _root + "AdvancedSamples/HipPinning/Prefabs/StylizedCharacterHipPinning.prefab";
        private const string _hipPinningScene = _root + "AdvancedSamples/Scenes/MovementHipPinning.unity";
        private const string _hipPinningCharacter = "StylizedCharacterHipPinning";
        private const string _locomotion = _root + "AdvancedSamples/ISDKLocomotion/Prefabs/StylizedCharacterLocomotion.prefab";
        private const string _containers = "_targetProcessorContainers.Array.data";

        [TestCase(_bodyScene, "StylizedCharacter", _containers + "[0]._animationProcessor._animBlendIndices",
            "Right_UpperArm,Right_LowerArm,Right_Hand")]
        [TestCase(_bodyScene, "RealisticCharacter", _containers + "[0]._animationProcessor._animBlendIndices",
            "RightArmUpper,RightArmLower,RightHandWrist")]
        [TestCase(_hipPinning, null, _containers + "[0]._hipPinningProcessor._leftData.LegIndexes",
            "Left_Foot,Left_LowerLeg,Left_UpperLeg")]
        [TestCase(_hipPinning, null, _containers + "[0]._hipPinningProcessor._rightData.LegIndexes",
            "Right_Foot,Right_LowerLeg,Right_UpperLeg")]
        [TestCase(_hipPinning, null, _containers + "[0]._hipPinningProcessor._rightData.MidLegIndex",
            "Right_LowerLeg")]
        [TestCase(_hipPinning, null, _containers + "[1]._ccdProcessor._ccdData.Array.data[0].IKChain",
            "Left_UpperArm,Left_LowerArm,Left_Hand")]
        [TestCase(_hipPinning, null, _containers + "[2]._ccdProcessor._ccdData.Array.data[0].IKChain",
            "Right_UpperArm,Right_LowerArm,Right_Hand")]
        [TestCase(_hipPinningScene, _hipPinningCharacter, _containers + "[0]._hipPinningProcessor._rightData.LegIndexes",
            "Right_Foot,Right_LowerLeg,Right_UpperLeg")]
        [TestCase(_hipPinningScene, _hipPinningCharacter, _containers + "[0]._hipPinningProcessor._rightData.MidLegIndex",
            "Right_LowerLeg")]
        [TestCase(_hipPinningScene, _hipPinningCharacter, _containers + "[1]._ccdProcessor._ccdData.Array.data[0].IKChain",
            "Left_UpperArm,Left_LowerArm,Left_Hand")]
        [TestCase(_hipPinningScene, _hipPinningCharacter, _containers + "[2]._ccdProcessor._ccdData.Array.data[0].IKChain",
            "Right_UpperArm,Right_LowerArm,Right_Hand")]
        [TestCase(_locomotion, null, _containers + "[0]._animationProcessor._animBlendIndices",
            "Hips,Left_UpperLeg,Left_LowerLeg,Left_Foot,Left_Toes,Right_UpperLeg,Right_LowerLeg,Right_Foot,Right_Toes")]
        public void SampleCharacter_ProcessorJoints_MatchConfig(
            string assetPath, string sceneObject, string propertyPath, string expectedJoints)
        {
            WithRetargeter(assetPath, sceneObject, retargeter =>
                Assert.AreEqual(expectedJoints, GetJoints(retargeter, propertyPath),
                    $"{assetPath} {sceneObject} {propertyPath}"));
        }

        /// <summary>
        /// The indices the samples had for the Stylized config before it was regenerated with 28 more joints
        /// (D131493291), which made each of them drive another joint. With the joint names saved next to them,
        /// they find their joints again.
        /// </summary>
        [TestCase(_bodyScene, "StylizedCharacter", _containers + "[0]._animationProcessor._animBlendIndices",
            "35,36,37", "Right_UpperArm,Right_LowerArm,Right_Hand")]
        [TestCase(_hipPinning, null, _containers + "[0]._hipPinningProcessor._rightData.LegIndexes",
            "8,7,6", "Right_Foot,Right_LowerLeg,Right_UpperLeg")]
        [TestCase(_hipPinning, null, _containers + "[0]._hipPinningProcessor._rightData.MidLegIndex",
            "7", "Right_LowerLeg")]
        [TestCase(_hipPinning, null, _containers + "[1]._ccdProcessor._ccdData.Array.data[0].IKChain",
            "14,15,16", "Left_UpperArm,Left_LowerArm,Left_Hand")]
        [TestCase(_hipPinning, null, _containers + "[2]._ccdProcessor._ccdData.Array.data[0].IKChain",
            "35,36,37", "Right_UpperArm,Right_LowerArm,Right_Hand")]
        [TestCase(_locomotion, null, _containers + "[0]._animationProcessor._animBlendIndices",
            "1,2,3,4,5,6,7,8,9",
            "Hips,Left_UpperLeg,Left_LowerLeg,Left_Foot,Left_Toes,Right_UpperLeg,Right_LowerLeg,Right_Foot,Right_Toes")]
        public void SampleCharacter_IndicesFromBeforeConfigRegeneration_ResolveToTheirJoints(
            string assetPath, string sceneObject, string propertyPath, string staleIndices, string expectedJoints)
        {
            WithRetargeter(assetPath, sceneObject, retargeter =>
            {
                var serializedObject = new SerializedObject(retargeter);
                var stale = staleIndices.Split(',').Select(int.Parse).ToArray();
                var indices = GetIndexProperties(serializedObject.FindProperty(propertyPath));
                Assert.AreEqual(stale.Length, indices.Length, propertyPath);
                for (var i = 0; i < stale.Length; i++)
                {
                    indices[i].intValue = stale[i];
                }

                serializedObject.ApplyModifiedPropertiesWithoutUndo();
                Assert.AreNotEqual(expectedJoints, GetJoints(retargeter, propertyPath), "the old indices aren't stale");

                Assert.IsTrue(CreateOrUpdateHandle(retargeter.Config, out var handle));
                try
                {
                    Assert.IsTrue(retargeter.ResolveTargetJointIndices(handle));
                }
                finally
                {
                    DestroyHandle(handle);
                }

                Assert.AreEqual(expectedJoints, GetJoints(retargeter, propertyPath),
                    $"{assetPath} {sceneObject} {propertyPath}");
            });
        }

        private static void WithRetargeter(string assetPath, string sceneObject, Action<CharacterRetargeter> test)
        {
            if (sceneObject == null)
            {
                // A plain copy, not a prefab instance: changing an instance of the HipPinning prefab also applies
                // its outdated overrides, which logs errors.
                var root = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(assetPath));
                try
                {
                    test(root.GetComponentInChildren<CharacterRetargeter>(true));
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }

                return;
            }

            var scene = EditorSceneManager.OpenScene(assetPath, OpenSceneMode.Additive);
            try
            {
                test(scene.GetRootGameObjects()
                    .SelectMany(o => o.GetComponentsInChildren<CharacterRetargeter>(true))
                    .First(r => r.name == sceneObject));
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static SerializedProperty[] GetIndexProperties(SerializedProperty property)
        {
            Assert.IsNotNull(property);
            return property.isArray
                ? Enumerable.Range(0, property.arraySize)
                    .Select(i => property.GetArrayElementAtIndex(i).FindPropertyRelative(nameof(TargetJointIndex.Index))).ToArray()
                : new[] { property.FindPropertyRelative(nameof(TargetJointIndex.Index)) };
        }

        private static string GetJoints(CharacterRetargeter retargeter, string propertyPath)
        {
            Assert.IsTrue(CreateOrUpdateHandle(retargeter.Config, out var handle));
            GetJointNames(handle, SkeletonType.TargetSkeleton, out var jointNames);
            DestroyHandle(handle);

            var indices = GetIndexProperties(new SerializedObject(retargeter).FindProperty(propertyPath))
                .Select(p => p.intValue);
            return string.Join(",", indices.Select(i => i >= 0 && i < jointNames.Length ? jointNames[i] : $"<{i}>"));
        }
    }
}
