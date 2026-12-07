// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using Meta.XR.Movement.Retargeting;
using Unity.Collections;
using UnityEngine;
using static Meta.XR.Movement.MSDKUtility;

namespace Meta.XR.Movement.AI
{
    /// <summary>
    /// AI Motion Synthesizer Engine - blends AI motion synthesizer with body tracking.
    /// Non-MonoBehaviour; instantiate and call Initialize(), Update(), GetBlendedPose() manually.
    /// </summary>
    public class AIMotionSynthesizer
    {
        /// <summary>
        /// Whether the engine is initialized and ready to process poses.
        /// </summary>
        public bool IsInitialized => _isInitialized;

        /// <summary>
        /// Current blend factor between body tracking (0) and AI motion synthesizer (1).
        /// </summary>
        public float CurrentBlendFactor => _currentBlendFactor;

        /// <summary>
        /// The pose the last <see cref="GetBlendedPose"/> result is relative to: a blended joint mapped through it lands
        /// in the space of the body tracking input, so world-space data such as tracked hands can follow the body.
        /// </summary>
        internal Pose BlendedPoseOrigin
        {
            get
            {
                if (_config.RootMotionMode == RootMotionMode.None || !_bodyPose.IsCreated ||
                    _aiMotionSynthesizerRootPose is not { } rootPose)
                {
                    return Pose.identity;
                }

                var root = new Pose(rootPose.Position, rootPose.Orientation);
                var hips = (int)SkeletonData.FullBodyTrackingBoneId.Hips;
                var trackedHips = _bodyPose[hips];
                if (_config.EnableSynthesizedStandingPose && _currentBlendFactor < 1f)
                {
                    // The native blending attaches the tracked upper body to the synthesized hips, turned by the rotation
                    // from the tracked hips to the synthesized ones. The hips come from the synthesizer, as the blended
                    // pose may already be disposed or changed by source processors; the blending puts its root right
                    // under them.
                    if (!MSDKAIMotionSynthesizer.GetPose(_aiMotionSynthesizerHandle, out var synthesized, out _,
                            _bodyPose.Length, MSDKAIMotionSynthesizer.RootMotionMode.LocalSpace))
                    {
                        return root;
                    }

                    var blendedHips = synthesized[hips];
                    synthesized.Dispose();
                    blendedHips.Position = new Vector3(0f, blendedHips.Position.y, 0f);
                    var rotation = trackedHips.Orientation * Quaternion.Inverse(blendedHips.Orientation);
                    return new Pose(trackedHips.Position - rotation * blendedHips.Position, rotation);
                }

                var bodyTrackingOnly = !_config.EnableSynthesizedStandingPose &&
                    _config.UpperBodySource == MSDKAIMotionSynthesizer.PoseSource.BodyTracking &&
                    _config.LowerBodySource == MSDKAIMotionSynthesizer.PoseSource.BodyTracking;
                if (_config.RootAlignmentDirection != MSDKAIMotionSynthesizer.RootAlignmentDirection.AIMotionSynthesizer ||
                    bodyTrackingOnly ||
                    !MSDKAIMotionSynthesizer.GetPose(_aiMotionSynthesizerHandle, out var pose, out var synthesizedRoot,
                        _bodyPose.Length, MSDKAIMotionSynthesizer.RootMotionMode.WorldSpace))
                {
                    return root;
                }

                pose.Dispose();
                // The native blending moves the tracked pose from the user's root, taken from the tracked hips, onto the
                // root of the synthesized pose.
                var forward = trackedHips.Orientation * Vector3.up;
                forward.y = 0f;
                var userRoot = new Pose(
                    new Vector3(trackedHips.Position.x, 0f, trackedHips.Position.z),
                    forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward.normalized, Vector3.up) : Quaternion.identity);
                var toUser = userRoot.rotation * Quaternion.Inverse(synthesizedRoot.Orientation);
                return new Pose(
                    userRoot.position + toUser * (root.position - synthesizedRoot.Position),
                    toUser * root.rotation);
            }
        }

        private readonly AIMotionSynthesizerConfig _config;
        private readonly Transform _rootTransform;

        internal bool _isInitialized;
        private IAIMotionSynthesizerInputProvider _runtimeInputProvider;
        internal ulong _aiMotionSynthesizerHandle = MSDKAIMotionSynthesizer.INVALID_HANDLE;
        private float _currentBlendFactor;
        private int[] _parentIndices;
        internal NativeArray<NativeTransform> _bodyPose;
        private NativeArray<NativeTransform> _blendedPose;
        // Null until the synthesizer produced a pose.
        internal NativeTransform? _aiMotionSynthesizerRootPose;

        /// <summary>
        /// Creates a new AI Motion Synthesizer engine instance.
        /// </summary>
        /// <param name="config">Configuration settings for AI motion synthesizer behavior.</param>
        /// <param name="rootTransform">Transform to apply root motion to.</param>
        public AIMotionSynthesizer(AIMotionSynthesizerConfig config, Transform rootTransform)
        {
            _config = config;
            _rootTransform = rootTransform;
        }

        /// <summary>
        /// Initializes the AI motion synthesizer system. Must be called before Update() or GetBlendedPose().
        /// </summary>
        /// <returns>True if initialization succeeded.</returns>
        public bool Initialize()
        {
            if (_isInitialized)
            {
                Debug.LogWarning("[AIMotionSynthesizerIntegration] Already initialized");
                return true;
            }

            CastInputProvider();

            if (!_config.Config || !_config.ModelAsset ||
                !MSDKAIMotionSynthesizer.CreateOrUpdateHandle(_config.Config.text, out _aiMotionSynthesizerHandle))
            {
                Debug.LogError("[AIMotionSynthesizerIntegration] Failed to create AIMotionSynthesizer handle");
                return false;
            }

            if (!MSDKAIMotionSynthesizer.Initialize(_aiMotionSynthesizerHandle, _config.ModelAsset.bytes,
                    _config.GuidanceAsset?.bytes))
            {
                Debug.LogError("[AIMotionSynthesizerIntegration] Failed to initialize AIMotionSynthesizer");
                MSDKAIMotionSynthesizer.DestroyHandle(_aiMotionSynthesizerHandle);
                _aiMotionSynthesizerHandle = MSDKAIMotionSynthesizer.INVALID_HANDLE;
                return false;
            }

            if (!MSDKAIMotionSynthesizer.GetSkeletonInfo(_aiMotionSynthesizerHandle, SkeletonType.TargetSkeleton,
                    out var skeletonInfo))
            {
                Debug.LogError(
                    "[AIMotionSynthesizerIntegration] Failed to get skeleton info from AIMotionSynthesizer handle");
                MSDKAIMotionSynthesizer.DestroyHandle(_aiMotionSynthesizerHandle);
                _aiMotionSynthesizerHandle = MSDKAIMotionSynthesizer.INVALID_HANDLE;
                return false;
            }

            _bodyPose = new NativeArray<NativeTransform>(skeletonInfo.JointCount, Allocator.Persistent);
            _isInitialized = true;
            return true;
        }

        /// <summary>
        /// Processes AI motion synthesizer for the current frame. Call each frame in LateUpdate.
        /// </summary>
        /// <param name="deltaTime">Time since last frame.</param>
        public void Update(float deltaTime)
        {
            if (!_isInitialized || _aiMotionSynthesizerHandle == MSDKAIMotionSynthesizer.INVALID_HANDLE)
            {
                return;
            }

            var velocity = Vector3.zero;
            var direction = Vector3.forward;
            bool isInputActive = false;

            if (_config.BlendMode == BlendMode.Manual)
            {
                velocity = _config.ManualVelocity;
                direction = _config.ManualDirection;
            }
            else if (_runtimeInputProvider != null)
            {
                velocity = _runtimeInputProvider.GetVelocity();
                direction = _runtimeInputProvider.GetDirection();
                isInputActive = _runtimeInputProvider.IsInputActive();
            }

            UpdateBlendFactor(isInputActive, deltaTime);

            if (!MSDKAIMotionSynthesizer.Process(_aiMotionSynthesizerHandle, deltaTime, direction, velocity))
            {
                Debug.LogWarning("[AIMotionSynthesizerIntegration] AIMotionSynthesizer processing failed");
                return;
            }

            MSDKAIMotionSynthesizer.Predict(_aiMotionSynthesizerHandle, deltaTime);
        }

        /// <summary>
        /// Computes a blended pose from body tracking and AI motion synthesizer.
        /// </summary>
        /// <param name="bodyTrackingPose">Input pose from body tracking.</param>
        /// <returns>Blended pose array, or original pose if blending unavailable.</returns>
        public NativeArray<NativeTransform> GetBlendedPose(NativeArray<NativeTransform> bodyTrackingPose)
        {
            if (!_isInitialized || _aiMotionSynthesizerHandle == MSDKAIMotionSynthesizer.INVALID_HANDLE)
            {
                return bodyTrackingPose;
            }

            _bodyPose.CopyFrom(bodyTrackingPose);

            // Root Motion Mode determines how skeleton joints are positioned relative to root:
            // - None: Use native None mode - root joint zeroed, hips retain position, no root motion extraction.
            //   The root transform is NOT modified. Skeleton stays at origin without any root motion.
            // - ApplyRootMotion: Use LocalSpace - skeleton joints relative to extracted root.
            //   The root pose (XZ translation + yaw) is applied to the transform.
            // - ApplyFromReference: Use LocalSpace - skeleton joints relative to extracted root.
            //   The root transform follows the reference transform. Hips are local to character space.
            var nativeRootMotionMode = _config.RootMotionMode switch
            {
                RootMotionMode.None => MSDKAIMotionSynthesizer.RootMotionMode.None,
                RootMotionMode.ApplyRootMotion => MSDKAIMotionSynthesizer.RootMotionMode.LocalSpace,
                RootMotionMode.ApplyFromReference => MSDKAIMotionSynthesizer.RootMotionMode.LocalSpace,
                _ => MSDKAIMotionSynthesizer.RootMotionMode.LocalSpace
            };

            bool success;
            NativeTransform rootPose;
            if (_config.EnableSynthesizedStandingPose)
            {
                success = MSDKAIMotionSynthesizer.GetSynthesizedPoseByRef(
                    _aiMotionSynthesizerHandle,
                    bodyTrackingPose,
                    _currentBlendFactor,
                    _config.RootAlignmentDirection,
                    nativeRootMotionMode,
                    ref _blendedPose,
                    out rootPose);

                if (!success)
                {
                    Debug.LogWarning("[AIMotionSynthesizerIntegration] GetSynthesizedAIMotionSynthesizerPose failed");
                    return bodyTrackingPose;
                }
            }
            else
            {
                success = MSDKAIMotionSynthesizer.GetBlendedPoseByRef(
                    _aiMotionSynthesizerHandle,
                    bodyTrackingPose,
                    _config.UpperBodySource,
                    _config.LowerBodySource,
                    _config.RootAlignmentDirection,
                    _currentBlendFactor,
                    nativeRootMotionMode,
                    ref _blendedPose,
                    out rootPose);

                if (!success)
                {
                    Debug.LogWarning("[AIMotionSynthesizerIntegration] GetBlendedAIMotionSynthesizerPose failed");
                    return bodyTrackingPose;
                }
            }

            _aiMotionSynthesizerRootPose = rootPose;
            return _blendedPose;
        }

        /// <summary>
        /// Applies root motion to the root transform based on <see cref="AIMotionSynthesizerConfig.RootMotionMode"/>.
        /// Call this in LateUpdate after GetBlendedPose.
        /// </summary>
        /// <remarks>
        /// - <see cref="RootMotionMode.None"/>: Does nothing. Root transform is not modified.
        ///   Hips are positioned in world space (relative to origin).
        /// - <see cref="RootMotionMode.ApplyRootMotion"/>: Applies the AI Motion Synthesizer root pose
        ///   (XZ translation + yaw rotation) to the root transform. Hips are local to character space.
        /// - <see cref="RootMotionMode.ApplyFromReference"/>: Copies the reference transform's local position
        ///   and rotation to root. Hips are local to character space.
        /// </remarks>
        public void ApplyRootMotion()
        {
            switch (_config.RootMotionMode)
            {
                case RootMotionMode.None:
                    // Root transform remains untouched - do nothing
                    break;
                case RootMotionMode.ApplyRootMotion:
                    // Apply the AI Motion Synthesizer root pose to the transform, once there is one
                    if (_aiMotionSynthesizerRootPose is { } rootPose)
                    {
                        _rootTransform.SetLocalPositionAndRotation(rootPose.Position, rootPose.Orientation);
                    }
                    break;
                case RootMotionMode.ApplyFromReference:
                    // Copy the reference transform's position and rotation to root
                    _rootTransform.SetLocalPositionAndRotation(
                        _config.ReferenceTransform.localPosition,
                        _config.ReferenceTransform.localRotation);
                    break;
            }
        }

        /// <summary>
        /// Draws debug visualization of the AI motion synthesizer skeleton.
        /// Only draws if <see cref="AIMotionSynthesizerConfig.DebugDrawAIMotionSynthesizer"/> is enabled.
        /// </summary>
        public void DrawVisualization(NativeArray<NativeTransform> bodyTrackingPose,
            NativeArray<NativeTransform> blendedPose, Pose rootTransform = default)
        {
            if (!_config.DebugDrawAIMotionSynthesizer)
            {
                return;
            }

            var jointCount = (int)SkeletonData.FullBodyTrackingBoneId.End;
            if (_parentIndices == null)
            {
                _parentIndices = new int[jointCount];
                for (int i = 0; i < jointCount; i++)
                {
                    _parentIndices[i] = (int)SkeletonData.ParentBoneId[i];
                }
            }

            // Draw AIMotionSynthesizer pose only
            MSDKAIMotionSynthesizer.GetBlendedPose(
                _aiMotionSynthesizerHandle,
                _bodyPose,
                MSDKAIMotionSynthesizer.PoseSource.AIMotionSynthesizer,
                MSDKAIMotionSynthesizer.PoseSource.AIMotionSynthesizer,
                _config.RootAlignmentDirection,
                1.0f,
                MSDKAIMotionSynthesizer.RootMotionMode.WorldSpace,
                out var aiMotionSynthesizerPose,
                out var rootPose);
            MeshDraw.DrawSkeleton(aiMotionSynthesizerPose, _parentIndices, _config.DebugAIMotionSynthesizerColor);
        }

        /// <summary>
        /// Re-validates and caches the input provider. Call when the input provider reference changes.
        /// </summary>
        public void ValidateInputProvider()
        {
            CastInputProvider();
        }

        /// <summary>
        /// Releases all native resources. Call when disposing of the engine.
        /// </summary>
        public void Dispose()
        {
            if (_bodyPose.IsCreated)
            {
                _bodyPose.Dispose();
            }

            if (_blendedPose.IsCreated)
            {
                _blendedPose.Dispose();
            }

            if (_aiMotionSynthesizerHandle != MSDKAIMotionSynthesizer.INVALID_HANDLE)
            {
                MSDKAIMotionSynthesizer.DestroyHandle(_aiMotionSynthesizerHandle);
                _aiMotionSynthesizerHandle = MSDKAIMotionSynthesizer.INVALID_HANDLE;
            }

            _isInitialized = false;
        }

        /// <summary>
        /// Updates the source reference T-pose for the AI Motion Synthesizer retargeting.
        /// This should be called when the target skeleton proportions change to ensure
        /// proper scaling of AI Motion Synthesizer poses.
        /// </summary>
        /// <param name="targetTPose">Target skeleton T-pose to compare against and scale to.</param>
        /// <returns>True if the update was successful, false otherwise.</returns>
        public bool UpdateTPose(NativeArray<NativeTransform> targetTPose)
        {
            if (!_isInitialized || _aiMotionSynthesizerHandle == MSDKAIMotionSynthesizer.INVALID_HANDLE)
            {
                return false;
            }

            return MSDKAIMotionSynthesizer.UpdateTPose(_aiMotionSynthesizerHandle, targetTPose);
        }

        private void UpdateBlendFactor(bool isInputActive, float deltaTime)
        {
            if (_config.BlendMode == BlendMode.Input)
            {
                if (_runtimeInputProvider != null)
                {
                    float targetBlendFactor = isInputActive ? 1f : 0f;
                    float blendTime = isInputActive ? _config.BlendInTime : _config.BlendOutTime;

                    if (blendTime > 0f)
                    {
                        _currentBlendFactor =
                            Mathf.MoveTowards(_currentBlendFactor, targetBlendFactor, deltaTime / blendTime);
                    }
                    else
                    {
                        _currentBlendFactor = targetBlendFactor;
                    }
                }
                else
                {
                    _currentBlendFactor = 0f;
                }
            }
            else
            {
                _currentBlendFactor = _config.BlendFactor;
            }
        }

        private void CastInputProvider()
        {
            if (_config.InputProvider != null)
            {
                _runtimeInputProvider = _config.InputProvider as IAIMotionSynthesizerInputProvider;
                if (_runtimeInputProvider == null)
                {
                    Debug.LogError(
                        $"[AIMotionSynthesizerIntegration] MonoBehaviour {_config.InputProvider.name} does not implement IAIMotionSynthesizerInputProvider");
                }
            }
            else
            {
                _runtimeInputProvider = null;
                if (_config.BlendMode == BlendMode.Input)
                {
                    Debug.LogWarning(
                        "[AIMotionSynthesizerIntegration] BlendMode is set to Input but no InputProvider is assigned");
                }
            }
        }
    }
}
