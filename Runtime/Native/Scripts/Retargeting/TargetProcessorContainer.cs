// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using System;
using UnityEngine;

namespace Meta.XR.Movement.Retargeting
{
    /// <summary>
    /// Contains all possible target processors, including the current one being used.
    /// </summary>
    [Serializable]
    public class TargetProcessorContainer
    {
        /// <summary>
        /// The current processor type.
        /// </summary>
        public TargetProcessor.ProcessorType CurrentProcessorType => _currentProcessorType;

        /// <summary>
        /// The currently selected processor type to be used for target skeleton processing.
        /// </summary>
        [SerializeField]
        protected TargetProcessor.ProcessorType _currentProcessorType;

        /// <summary>
        /// Reference to the twist skeletal processor implementation that handles joint twist calculations.
        /// </summary>
        [SerializeField]
        protected TwistSkeletalProcessor _twistProcessor;

        /// <summary>
        /// Reference to the animation skeletal processor implementation that handles animation blending.
        /// </summary>
        [SerializeField]
        protected AnimationSkeletalProcessor _animationProcessor;

        /// <summary>
        /// Reference to the locomotion skeletal processor implementation that handles movement and foot placement.
        /// </summary>
        [SerializeField]
        protected LocomotionSkeletalProcessor _locomotionProcessor;

        /// <summary>
        /// Reference to the CCD (Cyclic Coordinate Descent) skeletal processor implementation that handles inverse kinematics.
        /// </summary>
        [SerializeField]
        protected CCDSkeletalProcessor _ccdProcessor;

        /// <summary>
        /// Reference to the hand skeletal processor implementation that handles custom hands.
        /// </summary>
        [SerializeField]
        protected HandSkeletalProcessor _handProcessor;

        /// <summary>
        /// Reference to the hip pinning skeletal processor implementation that handles hip position constraints.
        /// </summary>
        [SerializeField]
        protected HipPinningSkeletalProcessor _hipPinningProcessor;

        /// <summary>
        /// A user-defined, custom processor.
        /// </summary>
        [SerializeField]
        protected CustomProcessor _customProcessor;

        /// <summary>
        /// Returns the current <see cref="TargetProcessor"/> based on the current type
        /// saved.
        /// </summary>
        /// <returns>The derived <see cref="TargetProcessor"/> type.</returns>
        public TargetProcessor GetCurrentProcessor()
        {
            switch (_currentProcessorType)
            {
                case TargetProcessor.ProcessorType.Twist:
                    return _twistProcessor;
                case TargetProcessor.ProcessorType.Animation:
                    return _animationProcessor;
                case TargetProcessor.ProcessorType.Locomotion:
                    return _locomotionProcessor;
                case TargetProcessor.ProcessorType.CCDIK:
                    return _ccdProcessor;
                case TargetProcessor.ProcessorType.HandIK:
                    return _handProcessor;
                case TargetProcessor.ProcessorType.HipPinning:
                    return _hipPinningProcessor;
                case TargetProcessor.ProcessorType.Custom:
                    return _customProcessor;
                default:
                    return null;
            }
        }

        // Points the joints saved by the current processor back at their names in jointNames, so that they survive
        // a change of the config's joint list. With recordNames, saves the names of the joints at the saved indices
        // instead. Returns true if any joint changed.
        internal bool ResolveJoints(string[] jointNames, bool recordNames, UnityEngine.Object context)
        {
            var changed = false;
            switch (_currentProcessorType)
            {
                case TargetProcessor.ProcessorType.Animation:
                    var blendIndices = _animationProcessor._animBlendIndices;
                    for (var i = 0; i < blendIndices.Length; i++)
                    {
                        Resolve(ref blendIndices[i], nameof(AnimationSkeletalProcessor._animBlendIndices) + "[{0}]", i);
                    }

                    // The blend job walks the indices in ascending order
                    Array.Sort(blendIndices, static (a, b) => a.Index.CompareTo(b.Index));
                    break;
                case TargetProcessor.ProcessorType.CCDIK:
                    var ccdData = _ccdProcessor._ccdData;
                    for (var i = 0; i < ccdData.Length; i++)
                    {
                        var chain = ccdData[i].IKChain;
                        for (var j = 0; j < chain.Length; j++)
                        {
                            Resolve(ref chain[j], nameof(CCDSkeletalProcessor._ccdData) + "[{0}]." +
                                nameof(CCDSkeletalProcessor.CCDSkeletalData.IKChain) + "[{1}]", i, j);
                        }
                    }

                    break;
                case TargetProcessor.ProcessorType.HipPinning:
                    ResolveLeg(ref _hipPinningProcessor._leftData, nameof(HipPinningSkeletalProcessor._leftData));
                    ResolveLeg(ref _hipPinningProcessor._rightData, nameof(HipPinningSkeletalProcessor._rightData));
                    break;
                case TargetProcessor.ProcessorType.Twist:
                    // Saved as two fields, as an int can't be upgraded to a TargetJointIndex in place.
                    var source = new TargetJointIndex(_twistProcessor._sourceIndex, _twistProcessor._sourceName);
                    Resolve(ref source, nameof(TwistSkeletalProcessor._sourceIndex));
                    _twistProcessor._sourceIndex = source.Index;
                    _twistProcessor._sourceName = source.Name;
                    var targetData = _twistProcessor._targetData;
                    for (var i = 0; i < targetData.Length; i++)
                    {
                        Resolve(ref targetData[i].Index, nameof(TwistSkeletalProcessor._targetData) + "[{0}]", i);
                    }

                    break;
            }

            return changed;

            void ResolveLeg(ref HipPinningSkeletalProcessor.HipPinningData leg, string legField)
            {
                for (var i = 0; i < leg.LegIndexes.Length; i++)
                {
                    Resolve(ref leg.LegIndexes[i], "{2}." + nameof(leg.LegIndexes) + "[{0}]", i, legField: legField);
                }

                Resolve(ref leg.MidLegIndex, "{2}." + nameof(leg.MidLegIndex), legField: legField);
            }

            // field is a format of the joint's field path, with {0} and {1} for i and j and {2} for legField
            void Resolve(ref TargetJointIndex joint, string field, int i = 0, int j = 0, string legField = null)
            {
                var isJoint = joint.Index >= 0 && joint.Index < jointNames.Length;
                if (recordNames)
                {
                    if (!isJoint)
                    {
                        Debug.LogError($"{FieldPath()}: index {joint.Index} isn't a joint of the config.", context);
                        return;
                    }

                    changed |= joint.Name != jointNames[joint.Index];
                    joint.Name = jointNames[joint.Index];
                    return;
                }

                if (string.IsNullOrEmpty(joint.Name) || (isJoint && jointNames[joint.Index] == joint.Name))
                {
                    return;
                }

                var index = Array.IndexOf(jointNames, joint.Name);
                if (index < 0)
                {
                    Debug.LogError($"{FieldPath()}: the config has no joint '{joint.Name}', keeping index {joint.Index}. " +
                        $"If index {joint.Index} is right, select the character and run " +
                        "Movement SDK > Record Processor Joint Names.", context);
                    return;
                }

                joint.Index = index;
                changed = true;

                string FieldPath() => $"{_currentProcessorType}." + string.Format(field, i, j, legField);
            }
        }
    }
}
