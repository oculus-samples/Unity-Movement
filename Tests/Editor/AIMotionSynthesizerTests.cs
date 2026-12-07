// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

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
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class AIMotionSynthesizerTests
    {
        private const string DataPath = "Packages/com.meta.xr.sdk.movement/Runtime/Native/Data/";

        [TestCase(MSDKAIMotionSynthesizer.RootAlignmentDirection.BodyTracking, 0f, false)]
        [TestCase(MSDKAIMotionSynthesizer.RootAlignmentDirection.BodyTracking, 1f, false)]
        [TestCase(MSDKAIMotionSynthesizer.RootAlignmentDirection.AIMotionSynthesizer, 0f, false)]
        [TestCase(MSDKAIMotionSynthesizer.RootAlignmentDirection.AIMotionSynthesizer, 1f, false)]
        [TestCase(MSDKAIMotionSynthesizer.RootAlignmentDirection.BodyTracking, 0f, true)]
        [TestCase(MSDKAIMotionSynthesizer.RootAlignmentDirection.AIMotionSynthesizer, 0f, true)]
        public void GetBlendedPose_UserFacingAwayFromSynthesizedMotion_OriginMapsBlendedUpperBodyOntoTrackedOne(
            MSDKAIMotionSynthesizer.RootAlignmentDirection alignment, float blendFactor, bool synthesizedStandingPose)
        {
            var root = new GameObject("Root");
            var synthesizer = new AIMotionSynthesizer(new AIMotionSynthesizerConfig
            {
                Config = AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath + "AIMotionSynthesizerSkeletonData.json"),
                ModelAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath + "AIMotionSynthesizerModel.bytes"),
                GuidanceAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath + "AIMotionSynthesizerGuidance.bytes"),
                RootMotionMode = RootMotionMode.ApplyRootMotion,
                UpperBodySource = MSDKAIMotionSynthesizer.PoseSource.BodyTracking,
                LowerBodySource = MSDKAIMotionSynthesizer.PoseSource.AIMotionSynthesizer,
                RootAlignmentDirection = alignment,
                EnableSynthesizedStandingPose = synthesizedStandingPose,
                BlendMode = BlendMode.Manual,
                BlendFactor = blendFactor,
            }, root.transform);
            var tracked = default(NativeArray<NativeTransform>);
            try
            {
                LogAssert.ignoreFailingMessages = true;
                var initialized = synthesizer.Initialize();
                LogAssert.ignoreFailingMessages = false;
                if (!initialized)
                {
                    Assert.Ignore("The AI Motion Synthesizer plugin isn't available on this platform.");
                }

                for (var frame = 0; frame < 30; frame++)
                {
                    synthesizer.Update(1f / 72f);
                }

                // The user stands where the synthesized character stands, a meter aside and turned 90 degrees.
                var userRoot = new Pose(new Vector3(1f, 0f, 0.5f), Quaternion.Euler(0f, 90f, 0f));
                tracked = TrackedPose(synthesizer, userRoot);
                var blended = synthesizer.GetBlendedPose(tracked);
                var origin = synthesizer.BlendedPoseOrigin;

                foreach (var joint in new[]
                         {
                             SkeletonData.FullBodyTrackingBoneId.Chest,
                             SkeletonData.FullBodyTrackingBoneId.LeftHandWrist,
                             SkeletonData.FullBodyTrackingBoneId.RightHandWrist,
                             SkeletonData.FullBodyTrackingBoneId.RightHandIndexProximal,
                         })
                {
                    var expected = tracked[(int)joint];
                    var actual = new Pose(blended[(int)joint].Position, blended[(int)joint].Orientation)
                        .GetTransformedBy(origin);
                    var angle = Quaternion.Angle(expected.Orientation, actual.rotation);
                    var distance = Vector3.Distance(expected.Position, actual.position);
                    Assert.That(angle, Is.LessThan(0.5f), $"{joint} turned by {angle:F1} deg");
                    Assert.That(distance, Is.LessThan(1e-3f), $"{joint} moved by {distance:F4} m");
                }
            }
            finally
            {
                if (tracked.IsCreated)
                {
                    tracked.Dispose();
                }

                LogAssert.ignoreFailingMessages = false;
                synthesizer.Dispose();
                Object.DestroyImmediate(root);
            }
        }

        // A plausible body pose: the synthesized one, placed at the user's root.
        private static NativeArray<NativeTransform> TrackedPose(AIMotionSynthesizer synthesizer, Pose userRoot)
        {
            var handle = synthesizer._aiMotionSynthesizerHandle;
            Assert.That(MSDKAIMotionSynthesizer.GetSkeletonInfo(handle, SkeletonType.TargetSkeleton, out var info));
            var pose = new NativeArray<NativeTransform>(info.JointCount, Allocator.Persistent);
            Assert.That(MSDKAIMotionSynthesizer.GetPoseByRef(handle, ref pose, out _,
                MSDKAIMotionSynthesizer.RootMotionMode.WorldSpace));
            for (var i = 0; i < pose.Length; i++)
            {
                var joint = new Pose(pose[i].Position, pose[i].Orientation).GetTransformedBy(userRoot);
                pose[i] = new NativeTransform(joint.rotation, joint.position);
            }

            return pose;
        }
    }
}
