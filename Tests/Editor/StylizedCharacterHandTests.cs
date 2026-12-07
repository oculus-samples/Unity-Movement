// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using System.Linq;
using Meta.XR.Movement.Retargeting;
using NUnit.Framework;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using static Meta.XR.Movement.MSDKUtility;
using PropertyAttribute = NUnit.Framework.PropertyAttribute;

namespace Meta.XR.Movement.Editor.Tests
{
    /// <summary>
    /// A headset sizes the tracked hand to the user's hand, while the body tracking T-pose keeps a generic
    /// hand. With source body proportions, the Stylized character's fingers must land on the tracked
    /// fingers, so its hand sits under the hand tracking overlay whatever the user's hand size.
    /// </summary>
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class StylizedCharacterHandTests
    {
        private const string _prefabPath =
            "Packages/com.meta.xr.sdk.movement/Shared/Prefabs/Character/StylizedCharacter.prefab";

        // Every mapped finger joint of the Stylized right hand and its tracked joint, from the knuckles to the tips.
        private static readonly (string source, string target)[] _fingerJoints =
        {
            ("RightHandThumbMetacarpal", "Right_ThumbProximal"),
            ("RightHandThumbProximal", "Right_ThumbIntermediate"),
            ("RightHandThumbDistal", "Right_ThumbDistal"),
            ("RightHandThumbTip", "Right_ThumbDistalEnd"),
            ("RightHandIndexProximal", "Right_IndexProximal"),
            ("RightHandIndexIntermediate", "Right_IndexIntermediate"),
            ("RightHandIndexDistal", "Right_IndexDistal"),
            ("RightHandIndexTip", "Right_IndexDistalEnd"),
            ("RightHandMiddleProximal", "Right_MiddleProximal"),
            ("RightHandMiddleIntermediate", "Right_MiddleIntermediate"),
            ("RightHandMiddleDistal", "Right_MiddleDistal"),
            ("RightHandMiddleTip", "Right_MiddleDistalEnd"),
            ("RightHandRingProximal", "Right_RingProximal"),
            ("RightHandRingIntermediate", "Right_RingIntermediate"),
            ("RightHandRingDistal", "Right_RingDistal"),
            ("RightHandRingTip", "Right_RingDistalEnd"),
            ("RightHandLittlePinkyProximal", "Right_PinkyProximal"),
            ("RightHandLittlePinkyIntermediate", "Right_PinkyIntermediate"),
            ("RightHandLittlePinkyDistal", "Right_PinkyDistal"),
            ("RightHandLittlePinkyTip", "Right_PinkyDistalEnd"),
        };

        private static readonly string[] _fingers = { "Index", "Middle", "Ring", "LittlePinky" };
        private static readonly string[] _segments = { "Proximal", "Intermediate", "Distal" };

        [TestCase(0.85f)]
        [TestCase(1.15f)]
        public void Retarget_TrackedHandOfAnotherSize_FingertipsLandOnTrackedFingertips(float handScale)
        {
            var character = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(_prefabPath));
            var tPose = default(NativeArray<NativeTransform>);
            var frame = default(NativeArray<NativeTransform>);
            try
            {
                var retargeter = character.GetComponentInChildren<CharacterRetargeter>();
                retargeter.Start();
                var skeleton = retargeter.SkeletonRetargeter;
                GetJointNames(skeleton.NativeHandle, SkeletonType.SourceSkeleton, out var sourceNames);
                int Source(string name) => SourceIndex(sourceNames, name);
                tPose = new NativeArray<NativeTransform>(skeleton.SourceMaxTPose, Allocator.Temp);
                frame = new NativeArray<NativeTransform>(tPose, Allocator.Temp);
                ScaleAboutJoint(frame, skeleton.SourceParentIndices, Source("RightHandWrist"), handScale);

                retargeter.UpdateTPose(tPose);
                retargeter.CalculatePose(frame);
                retargeter.UpdatePose();

                var bones = character.GetComponentsInChildren<Transform>().ToDictionary(b => b.name);
                var failures = "";
                foreach (var (source, target) in _fingerJoints.Where(j => j.source.EndsWith("Tip")))
                {
                    var offset = Vector3.Distance(bones[target].position, frame[Source(source)].Position);
                    if (offset > 0.01f)
                    {
                        failures += $"\n  {target} is {offset * 1000:F0} mm from {source}";
                    }
                }

                Assert.IsEmpty(failures, $"Tracked hand at {handScale}x:{failures}");
            }
            finally
            {
                Dispose(tPose, frame);
                Object.DestroyImmediate(character);
            }
        }

        /// <summary>
        /// A Quest's body tracking skeleton places the finger metacarpal joints about 40% of the way from the
        /// wrist to the knuckles, the config's reference skeletons about 70%. The finger joints must still land on
        /// the tracked joints, knuckles included, and each finger piece must point at the next joint.
        /// </summary>
        [TestCase(0.85f)]
        [TestCase(1f)]
        [TestCase(1.15f)]
        public void Retarget_QuestHandSkeleton_FingerJointsLandOnTrackedJoints(float handScale)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(_prefabPath);
            var restBones = prefab.GetComponentsInChildren<Transform>(true).ToDictionary(b => b.name);
            var character = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var tPose = default(NativeArray<NativeTransform>);
            var frame = default(NativeArray<NativeTransform>);
            try
            {
                var retargeter = character.GetComponentInChildren<CharacterRetargeter>();
                retargeter.Start();
                var skeleton = retargeter.SkeletonRetargeter;
                var parents = skeleton.SourceParentIndices;
                GetJointNames(skeleton.NativeHandle, SkeletonType.SourceSkeleton, out var sourceNames);
                int Source(string name) => SourceIndex(sourceNames, name);
                tPose = new NativeArray<NativeTransform>(skeleton.SourceMaxTPose, Allocator.Temp);

                // Place the finger metacarpal joints as a Quest does.
                var wrist = Source("RightHandWrist");
                foreach (var finger in _fingers)
                {
                    var metacarpal = Source($"RightHand{finger}Metacarpal");
                    var knuckle = tPose[Source($"RightHand{finger}Proximal")].Position;
                    var joint = tPose[metacarpal];
                    joint.Position = Vector3.Lerp(tPose[wrist].Position, knuckle, 0.4f);
                    tPose[metacarpal] = joint;
                }

                // A runtime skeleton's finger joint axes need not sit on its bones as the reference skeletons' do.
                var across = (tPose[Source("RightHandIndexProximal")].Position -
                              tPose[Source("RightHandLittlePinkyProximal")].Position).normalized;
                foreach (var finger in _fingers)
                {
                    foreach (var segment in _segments)
                    {
                        var index = Source($"RightHand{finger}{segment}");
                        var joint = tPose[index];
                        joint.Orientation = Quaternion.AngleAxis(10f, across) * joint.Orientation;
                        tPose[index] = joint;
                    }
                }

                SourceHandPose.PutFingertipsOnDistalAxes(tPose, sourceNames);
                frame = new NativeArray<NativeTransform>(tPose, Allocator.Temp);
                ScaleAboutJoint(frame, parents, wrist, handScale);

                // Curl the fingers 30 degrees at each joint, as a relaxed hand does.
                var curl = Quaternion.AngleAxis(30f, across);
                foreach (var finger in _fingers)
                {
                    foreach (var segment in _segments)
                    {
                        var pivotIndex = Source($"RightHand{finger}{segment}");
                        var pivot = frame[pivotIndex].Position;
                        for (var j = 0; j < frame.Length; j++)
                        {
                            if (j == pivotIndex || IsBelow(parents, j, pivotIndex))
                            {
                                var joint = frame[j];
                                joint.Position = pivot + curl * (joint.Position - pivot);
                                joint.Orientation = curl * joint.Orientation;
                                frame[j] = joint;
                            }
                        }
                    }
                }

                retargeter.UpdateTPose(tPose);
                retargeter.CalculatePose(frame);
                retargeter.UpdatePose();

                var bones = character.GetComponentsInChildren<Transform>().ToDictionary(b => b.name);
                var failures = "";
                foreach (var (source, target) in _fingerJoints)
                {
                    var bone = bones[target];
                    var offset = Vector3.Distance(bone.position, frame[Source(source)].Position);
                    if (offset > 0.002f)
                    {
                        failures += $"\n  {target} is {offset * 1000:F0} mm from {source}";
                    }

                    if (bone.childCount > 0)
                    {
                        var child = bone.GetChild(0);
                        var restDirection = bone.rotation * restBones[child.name].localPosition;
                        var angle = Vector3.Angle(restDirection, child.position - bone.position);
                        if (angle > 1f)
                        {
                            failures += $"\n  {target} points {angle:F0} degrees away from {child.name}";
                        }
                    }
                }

                Assert.IsEmpty(failures, $"Tracked hand at {handScale}x:{failures}");
            }
            finally
            {
                Dispose(tPose, frame);
                Object.DestroyImmediate(character);
            }
        }

        private static int SourceIndex(string[] sourceNames, string name)
        {
            var index = System.Array.IndexOf(sourceNames, name);
            Assert.GreaterOrEqual(index, 0, $"source joint {name}");
            return index;
        }

        private static bool IsBelow(NativeArray<int> parentIndices, int joint, int ancestor)
        {
            for (var parent = parentIndices[joint]; parent >= 0; parent = parentIndices[parent])
            {
                if (parent == ancestor)
                {
                    return true;
                }
            }

            return false;
        }

        private static void ScaleAboutJoint(
            NativeArray<NativeTransform> pose, NativeArray<int> parentIndices, int pivotIndex, float scale)
        {
            var pivot = pose[pivotIndex].Position;
            for (var j = 0; j < pose.Length; j++)
            {
                if (IsBelow(parentIndices, j, pivotIndex))
                {
                    var joint = pose[j];
                    joint.Position = pivot + (joint.Position - pivot) * scale;
                    pose[j] = joint;
                }
            }
        }

        private static void Dispose(params NativeArray<NativeTransform>[] arrays)
        {
            foreach (var array in arrays.Where(a => a.IsCreated))
            {
                array.Dispose();
            }
        }
    }
}
