// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using System;
using System.Collections.Generic;
using Meta.XR.Movement.Retargeting;
using NUnit.Framework;

namespace Meta.XR.Movement.Editor.Tests
{
    // A saved joint keeps its name, but collections still find it by its index alone, as before names were saved.
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class TargetJointIndexTests
    {
        [Test]
        public void TargetJointIndex_NamedJoint_EqualsUnnamedJointWithSameIndex()
        {
            var saved = new TargetJointIndex(52, "Right_UpperArm");
            var unnamed = new TargetJointIndex(52);

            Assert.IsTrue(((object)saved).Equals(unnamed));
            Assert.AreEqual(unnamed.GetHashCode(), saved.GetHashCode());
            Assert.AreEqual(1, Array.IndexOf(new[] { new TargetJointIndex(35, "Left_RingIntermediate"), saved }, unnamed));
            Assert.IsTrue(new List<TargetJointIndex> { saved }.Contains(unnamed));
            Assert.IsTrue(new HashSet<TargetJointIndex> { saved }.Contains(unnamed));
        }
    }
}
