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
    /// Verifies that the locomotion processor keeps the character on the player after the camera rig
    /// moves and turns: the body pose arrives in world space, and the processor also moves the
    /// character to the rig, so the rig must not be applied twice (T300358668).
    /// </summary>
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class LocomotionSkeletalProcessorTests
    {
        [Test]
        public void UpdatePose_AfterRigMovedAndTurned_CharacterStaysOnTrackedBody()
        {
            var cameraRig = new GameObject("CameraRig").transform;
            var character = new GameObject("Character").AddComponent<CharacterRetargeter>();
            try
            {
                cameraRig.SetPositionAndRotation(new Vector3(2.0f, 3.0f, 5.0f), Quaternion.Euler(0, 90, 0));
                var processor = new LocomotionSkeletalProcessor { CameraRig = cameraRig };
                processor.Initialize(character);

                // Root on the floor under the player, hips and head above it, in world space.
                var trackedWorld = new[]
                {
                    new NativeTransform(cameraRig.rotation, cameraRig.position),
                    new NativeTransform(cameraRig.rotation * Quaternion.Euler(0, 20, 0),
                        cameraRig.TransformPoint(new Vector3(0.1f, 0.95f, -0.1f))),
                    new NativeTransform(cameraRig.rotation * Quaternion.Euler(10, 30, 0),
                        cameraRig.TransformPoint(new Vector3(0.1f, 1.6f, 0))),
                };
                var pose = new NativeArray<NativeTransform>(trackedWorld, Allocator.Temp);

                processor.UpdatePose(ref pose);

                for (var i = 0; i < pose.Length; i++)
                {
                    var worldPosition = character.transform.TransformPoint(pose[i].Position);
                    var worldOrientation = character.transform.rotation * pose[i].Orientation;
                    Assert.That(Vector3.Distance(worldPosition, trackedWorld[i].Position), Is.LessThan(1e-4f),
                        $"Joint {i} at {worldPosition}, tracked at {trackedWorld[i].Position}");
                    Assert.That(Quaternion.Angle(worldOrientation, trackedWorld[i].Orientation), Is.LessThan(0.01f),
                        $"Joint {i} turned away from the tracked orientation");
                }

                pose.Dispose();
            }
            finally
            {
                Object.DestroyImmediate(character.gameObject);
                Object.DestroyImmediate(cameraRig.gameObject);
            }
        }
    }
}
