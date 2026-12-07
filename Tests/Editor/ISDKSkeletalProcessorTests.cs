// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

#if ISDK_DEFINED
using System;
using Meta.XR.Movement.AI;
using Meta.XR.Movement.Retargeting;
using NUnit.Framework;
using Oculus.Interaction.Input;
using Unity.Collections;
using UnityEngine;
using static Meta.XR.Movement.MSDKUtility;
using Object = UnityEngine.Object;
using PropertyAttribute = NUnit.Framework.PropertyAttribute;

namespace Meta.XR.Movement.Editor.Tests
{
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class ISDKSkeletalProcessorTests
    {
        private class FakeHand : MonoBehaviour, IHand
        {
            public Handedness Side;
            public Pose World = Pose.identity;

            // A distinct pose per joint, relative to the hand, then placed in the world.
            public bool GetJointPose(HandJointId handJointId, out Pose pose)
            {
                var i = (int)handJointId;
                var local = new Pose(new Vector3(0.01f * i, 0.003f * i, 0.02f), Quaternion.Euler(7f * i, 13f * i, 5f * i));
                pose = local.GetTransformedBy(World);
                return true;
            }

            public Handedness Handedness => Side;
            public bool IsConnected => true;
            public bool IsHighConfidence => true;
            public bool IsDominantHand => Side == Handedness.Right;
            public float Scale => 1f;
            public bool IsTrackedDataValid => true;
            public int CurrentDataVersion => 0;
            public bool IsPointerPoseValid => false;
            public event Action WhenHandUpdated { add { } remove { } }
            public bool GetFingerIsPinching(HandFinger finger) => false;
            public bool GetIndexFingerIsPinching() => false;
            public bool GetPointerPose(out Pose pose) => Fail(out pose);
            public bool GetJointPoseLocal(HandJointId handJointId, out Pose pose) => Fail(out pose);
            public bool GetJointPosesLocal(out ReadOnlyHandJointPoses localJointPoses) => Fail(out localJointPoses);
            public bool GetJointPoseFromWrist(HandJointId handJointId, out Pose pose) => Fail(out pose);
            public bool GetJointPosesFromWrist(out ReadOnlyHandJointPoses jointPosesFromWrist) => Fail(out jointPosesFromWrist);
            public bool GetPalmPoseLocal(out Pose pose) => Fail(out pose);
            public bool GetFingerIsHighConfidence(HandFinger finger) => true;
            public float GetFingerPinchStrength(HandFinger finger) => 0f;
            public bool GetRootPose(out Pose pose) => GetJointPose(HandJointId.HandWristRoot, out pose);

            private static bool Fail<T>(out T value)
            {
                value = default;
                return false;
            }
        }

        [Test]
        public void ProcessSkeleton_UserTurnedAwayFromBodyOrigin_HandsLandOnTheBodyAsWhenFacingIt()
        {
            // The user's root a meter to the side and turned 90 degrees; the body joints are relative to it.
            var turnedRoot = new Pose(new Vector3(1f, 0f, 0.5f), Quaternion.Euler(0f, 90f, 0f));
            var facing = RunProcessor(Pose.identity);
            var turned = RunProcessor(turnedRoot);
            try
            {
                for (var joint = 0; joint < facing.Length; joint++)
                {
                    var angle = Quaternion.Angle(facing[joint].Orientation, turned[joint].Orientation);
                    var distance = Vector3.Distance(facing[joint].Position, turned[joint].Position);
                    Assert.That(angle, Is.LessThan(0.1f), $"{(SkeletonData.FullBodyTrackingBoneId)joint} turned by {angle:F1} deg");
                    Assert.That(distance, Is.LessThan(1e-4f), $"{(SkeletonData.FullBodyTrackingBoneId)joint} moved by {distance:F4} m");
                }
            }
            finally
            {
                facing.Dispose();
                turned.Dispose();
            }
        }

        private static NativeArray<NativeTransform> RunProcessor(Pose userRoot)
        {
            var character = new GameObject("Character");
            var leftHand = new GameObject("LeftHand");
            var rightHand = new GameObject("RightHand");
            var synthesizer = new AIMotionSynthesizer(
                new AIMotionSynthesizerConfig { RootMotionMode = RootMotionMode.ApplyRootMotion }, character.transform);
            try
            {
                // A synthesizer that gave its pose relative to the user's root, as with local root motion.
                synthesizer._isInitialized = true;
                synthesizer._bodyPose =
                    new NativeArray<NativeTransform>((int)SkeletonData.FullBodyTrackingBoneId.End, Allocator.Persistent);
                synthesizer._aiMotionSynthesizerRootPose = new NativeTransform(userRoot.rotation, userRoot.position);
                var provider = character.AddComponent<MetaSourceDataProvider>();
                provider.EnableAIMotionSynthesizer = true;
                provider._aiMotionSynthesizer = synthesizer;
                provider._isValid = true;
                var retargeter = character.AddComponent<CharacterRetargeter>();
                AddHand(leftHand, Handedness.Left, new Vector3(-0.3f, 1.1f, 0.3f), userRoot);
                AddHand(rightHand, Handedness.Right, new Vector3(0.3f, 1.1f, 0.3f), userRoot);
                var processor = new ISDKSkeletalProcessor { LeftHand = leftHand, RightHand = rightHand };
                processor.Initialize(retargeter);

                // Root-relative body with its wrists 2 cm from the tracked wrists, within the allowed displacement.
                var body = new NativeArray<NativeTransform>((int)SkeletonData.FullBodyTrackingBoneId.End, Allocator.Persistent);
                for (var i = 0; i < body.Length; i++)
                {
                    body[i] = NativeTransform.Identity();
                }

                body[(int)SkeletonData.FullBodyTrackingBoneId.LeftHandWrist] =
                    new NativeTransform(Quaternion.identity, new Vector3(-0.32f, 1.1f, 0.3f));
                body[(int)SkeletonData.FullBodyTrackingBoneId.RightHandWrist] =
                    new NativeTransform(Quaternion.identity, new Vector3(0.32f, 1.1f, 0.3f));
                processor.ProcessSkeleton(body);
                return body;
            }
            finally
            {
                synthesizer.Dispose();
                Object.DestroyImmediate(character);
                Object.DestroyImmediate(leftHand);
                Object.DestroyImmediate(rightHand);
            }
        }

        private static void AddHand(GameObject handObject, Handedness side, Vector3 rootRelativeWrist, Pose userRoot)
        {
            var hand = handObject.AddComponent<FakeHand>();
            hand.Side = side;
            hand.World = new Pose(rootRelativeWrist, Quaternion.Euler(10f, 20f, 30f)).GetTransformedBy(userRoot);
        }
    }
}
#endif
