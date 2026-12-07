// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using Unity.Collections;
using UnityEngine;
using static Meta.XR.Movement.MSDKUtility;

namespace Meta.XR.Movement.Editor.Tests
{
    internal static class SourceHandPose
    {
        private static readonly (string finger, string beforeDistal)[] _distals =
        {
            ("Thumb", "Proximal"),
            ("Index", "Intermediate"),
            ("Middle", "Intermediate"),
            ("Ring", "Intermediate"),
            ("LittlePinky", "Intermediate"),
        };

        /// <summary>
        /// Puts the source fingertips on the axes of their distal joints, where the distal joints' turn puts them:
        /// each distal bone lies along its parent's axis. The source T-poses carry a tracker bug, distal joints turned
        /// off their tips, which the MSDK source hand fixup corrects: retargeted fingertips follow the distal joints,
        /// not the raw tips.
        /// </summary>
        public static void PutFingertipsOnDistalAxes(NativeArray<NativeTransform> pose, string[] sourceNames)
        {
            foreach (var side in new[] { "Left", "Right" })
            {
                foreach (var (finger, beforeDistal) in _distals)
                {
                    var parent = pose[System.Array.IndexOf(sourceNames, $"{side}Hand{finger}{beforeDistal}")];
                    var distal = pose[System.Array.IndexOf(sourceNames, $"{side}Hand{finger}Distal")];
                    var tipIndex = System.Array.IndexOf(sourceNames, $"{side}Hand{finger}Tip");
                    var tip = pose[tipIndex];
                    var parentToDistal = distal.Orientation * Quaternion.Inverse(parent.Orientation);
                    var axis = (parentToDistal * (distal.Position - parent.Position)).normalized;
                    tip.Position = distal.Position + axis * Vector3.Distance(distal.Position, tip.Position);
                    pose[tipIndex] = tip;
                }
            }
        }
    }
}
