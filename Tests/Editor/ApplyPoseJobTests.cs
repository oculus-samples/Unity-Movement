// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using Meta.XR.Movement.Retargeting;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using static Meta.XR.Movement.MSDKUtility;
using PropertyAttribute = NUnit.Framework.PropertyAttribute;

namespace Meta.XR.Movement.Editor.Tests
{
    /// <summary>
    /// Verifies that finger joints keep their own bone lengths when the retargeting config leaves
    /// a finger joint unmapped, like the ARKit face character's thumb tips (T296264784).
    /// </summary>
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class ApplyPoseJobTests
    {
        [Test]
        public void ApplyPose_AfterUnmappedFingerJoint_FingersStayRotationOnly()
        {
            // Root, hips, a thumb tip the config leaves unmapped, then an index finger joint.
            var transforms = new Transform[4];
            for (var i = 0; i < transforms.Length; i++)
            {
                transforms[i] = new GameObject($"Joint{i}").transform;
                transforms[i].SetParent(i > 0 ? transforms[i - 1] : null, false);
                transforms[i].localPosition = new Vector3(0, 0.1f, 0);
            }

            var rotation = Quaternion.Euler(0, 0, 30);
            var bodyPose = new NativeArray<NativeTransform>(transforms.Length, Allocator.Temp);
            for (var i = 0; i < bodyPose.Length; i++)
            {
                bodyPose[i] = new NativeTransform(rotation, new Vector3(0, 0.2f, 0));
            }

            var fingerIndices = new NativeArray<int>(new[] { 2, 3 }, Allocator.Temp);
            var mappedJointMask = new NativeArray<byte>(new byte[] { 1, 1, 0, 1 }, Allocator.Temp);
            var applyPose = new SkeletonJobs.ApplyPoseJob
            {
                BodyPose = bodyPose,
                RotationOnlyIndices = fingerIndices,
                MappedJointMask = mappedJointMask,
                RootJointIndex = 0,
                HipsJointIndex = 1,
                CurrentRotationIndex = 0,
            };
            for (var i = 0; i < transforms.Length; i++)
            {
                applyPose.Execute(i, transforms[i]);
            }

            var index = transforms[3];
            var position = index.localPosition;
            var applied = index.localRotation;
            Object.DestroyImmediate(transforms[0].gameObject);
            bodyPose.Dispose();
            fingerIndices.Dispose();
            mappedJointMask.Dispose();

            Assert.That(Vector3.Distance(position, new Vector3(0, 0.1f, 0)), Is.LessThan(1e-5f),
                $"The finger joint took the retargeted position {position}");
            Assert.That(Quaternion.Angle(applied, rotation), Is.LessThan(0.01f));
        }
    }
}
