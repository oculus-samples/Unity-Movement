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
    /// With source body proportions, the Realistic character's finger joints must land on the tracked finger
    /// joints. A Quest's body tracking skeleton places the finger metacarpal joints about 40% of the way from the
    /// wrist to the knuckles, the config's reference skeletons about 70%.
    /// </summary>
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class RealisticCharacterHandTests
    {
        private const string _prefabPath =
            "Packages/com.meta.xr.sdk.movement/Samples/BodyTrackingSamples/Body/Prefabs/RealisticCharacter.prefab";

        private static readonly string[] _fingers = { "Index", "Middle", "Ring", "LittlePinky" };

        [Test]
        public void Retarget_QuestHandSkeleton_FingerJointsLandOnTrackedJoints()
        {
            var character = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(_prefabPath));
            var tPose = default(NativeArray<NativeTransform>);
            try
            {
                var retargeter = character.GetComponentInChildren<CharacterRetargeter>();
                retargeter.Start();
                var skeleton = retargeter.SkeletonRetargeter;
                GetJointNames(skeleton.NativeHandle, SkeletonType.SourceSkeleton, out var sourceNames);
                int Source(string name) => System.Array.IndexOf(sourceNames, name);
                tPose = new NativeArray<NativeTransform>(skeleton.SourceMaxTPose, Allocator.Temp);
                var wrist = tPose[Source("RightHandWrist")].Position;
                foreach (var finger in _fingers)
                {
                    var metacarpal = Source($"RightHand{finger}Metacarpal");
                    var joint = tPose[metacarpal];
                    joint.Position = Vector3.Lerp(wrist, tPose[Source($"RightHand{finger}Proximal")].Position, 0.4f);
                    tPose[metacarpal] = joint;
                }

                SourceHandPose.PutFingertipsOnDistalAxes(tPose, sourceNames);
                retargeter.UpdateTPose(tPose);
                retargeter.CalculatePose(tPose);
                retargeter.UpdatePose();

                var bones = character.GetComponentsInChildren<Transform>().ToDictionary(b => b.name);
                var failures = "";
                foreach (var finger in _fingers.Append("Thumb"))
                {
                    var target = finger == "LittlePinky" ? "Pinky" : finger;
                    var segments = finger == "Thumb"
                        ? new[] { "Proximal", "Distal", "Tip" }
                        : new[] { "Proximal", "Intermediate", "Distal", "Tip" };
                    foreach (var segment in segments)
                    {
                        var source = $"RightHand{finger}{segment}";
                        var offset = Vector3.Distance(bones[$"RightHand{target}{segment}"].position,
                            tPose[Source(source)].Position);
                        if (offset > 0.002f)
                        {
                            failures += $"\n  RightHand{target}{segment} is {offset * 1000:F0} mm from {source}";
                        }
                    }
                }

                Assert.IsEmpty(failures, failures);
            }
            finally
            {
                if (tPose.IsCreated)
                {
                    tPose.Dispose();
                }

                Object.DestroyImmediate(character);
            }
        }
    }
}
