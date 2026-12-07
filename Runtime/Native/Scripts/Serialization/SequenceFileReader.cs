// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using Meta.XR.Movement.Playback;
using Meta.XR.Movement.Retargeting;
using System;
using System.IO;
using Unity.Collections;
using UnityEngine;
using static Meta.XR.Movement.MSDKUtility;

namespace Meta.XR.Movement.Recording
{
    /// <summary>
    /// Reads retargeter data from file to apply to a character.
    /// </summary>
    public class SequenceFileReader : IPlaybackBehaviour
    {
        /// <inheritdoc cref="IPlaybackBehaviour.SnapshotIndex"/>
        public int SnapshotIndex => _playbackManager.SnapshotIndex;

        /// <inheritdoc cref="IPlaybackBehaviour.NumSnapshots"/>
        public int NumSnapshots => _playbackManager.NumSnapshots;

        /// <inheritdoc cref="IPlaybackBehaviour.HasOpenedFileForPlayback"/>
        public bool HasOpenedFileForPlayback => _playbackManager.HasActivePlaybackFile;

        /// <inheritdoc cref="IRecordingBehaviour.BandwidthKbps"/>
        public float BandwidthKbps => _playbackManager.BandwidthKbps;

        /// <inheritdoc cref="IPlaybackBehaviour.UserActivelyScrubbing"/>
        public bool UserActivelyScrubbing
        {
            get => _playbackManager.IsActivelyScrubbing;
            set => _playbackManager.IsActivelyScrubbing = value;
        }

        /// <summary>
        /// Gets the current body pose data from the tracker.
        /// </summary>
        public NativeArray<NativeTransform> BodyPose => _deserSourcePose;

        /// <summary>
        /// Gets whether the playback is currently active and not paused.
        /// </summary>
        public bool IsPlaying => _playbackManager.HasActivePlaybackFile && !_playbackManager.IsPaused;

        /// <summary>
        /// Gets the current playback time in seconds relative to the start time.
        /// </summary>
        public float PlaybackTime => _playbackManager.NetworkTime - (float)_playbackManager.StartNetworkTime;

        private UInt64 _playbackHandle;

        private SequencePlaybackManager _playbackManager = new SequencePlaybackManager();

        private NativeArray<NativeTransform> _deserSourcePose;
        private SerializationCompressionType _receivedCompressionType;

        private int _numSourceJoints;
        private int[] _sourceParentIndices;

        ~SequenceFileReader()
        {
            CleanUp();
        }

        /// <summary>
        /// Initializes the sequence file reader with the specified retargeting handle.
        /// </summary>
        /// <param name="handle">The retargeting handle to use for playback.</param>
        public void Init(UInt64 handle)
        {
            _playbackHandle = handle;
            GetSkeletonInfo(_playbackHandle, SkeletonType.SourceSkeleton, out var sourceSkeletonInfo);
            _numSourceJoints = sourceSkeletonInfo.JointCount;

            var nativeSourceParentIndices = new NativeArray<int>(_numSourceJoints,
                Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            GetParentJointIndexesByRef(_playbackHandle, SkeletonType.SourceSkeleton, ref nativeSourceParentIndices);
            _sourceParentIndices = nativeSourceParentIndices.ToArray();

            // Set up playback manager delegates
            _playbackManager.DeserializeDelegate = DeserializeData;
            _playbackManager.LerpDelegate = LerpReceivedData;
            _playbackManager.ProcessDelegate = ProcessReceivedData;
        }

        /// <inheritdoc cref="IPlaybackBehaviour.Seek(int)"/>
        public bool Seek(int snapshotIndex)
        {
            return _playbackManager.Seek(
                _playbackHandle,
                snapshotIndex);
        }

        /// <inheritdoc cref="IPlaybackBehaviour.PlaybackRecording"/>
        public bool PlayBackRecording(string playbackAssetPath)
        {
            _playbackManager.ClosePlaybackFileIfOpen();
            var finalPath = Path.Combine(Application.dataPath, playbackAssetPath);
            _playbackManager.OpenFileForPlayback(_playbackHandle, finalPath);
            if (_playbackManager.HasActivePlaybackFile)
            {
                MSDKUtility.ResetInterpolators(_playbackHandle);
                _playbackManager.ResetTimestampsToStart();
                _playbackManager.IsPaused = false;
            }
            return _playbackManager.HasActivePlaybackFile;
        }

        /// <inheritdoc cref="IPlaybackBehaviour.SetPauseState(bool)"/>
        public void SetPauseState(bool pauseState)
        {
            _playbackManager.IsPaused = pauseState;
        }

        /// <inheritdoc cref="IPlaybackBehaviour.ClosePlaybackFile"/>
        public void ClosePlaybackFile()
        {
            _playbackManager.ClosePlaybackFileIfOpen();
        }

        /// <summary>
        /// Plays the next frame from the sequence file, updating the pose data.
        /// This method handles time progression, looping, and interpolation.
        /// </summary>
        public void PlayNextFrame()
        {
            _playbackManager.AdvanceFrame(
                _playbackHandle,
                Time.deltaTime,
                out byte[] snapshotBytes);
        }

        private void LerpReceivedData()
        {
            GetInterpolatedSkeleton(
                _playbackHandle,
                SkeletonType.SourceSkeleton,
                ref _deserSourcePose,
                _playbackManager.NetworkTime);
        }

        private void ProcessReceivedData()
        {
            if (CompressionUsesJointLengths(_receivedCompressionType))
            {
                SkeletonUtilities.ConvertLocalPosesToAbsolute(_sourceParentIndices, _deserSourcePose);
            }
        }

        private bool DeserializeData(byte[] bytes)
        {
            AllocateDeserializationArrays();
            var nativeBytes =
                new NativeArray<byte>(bytes.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < bytes.Length; i++)
            {
                nativeBytes[i] = bytes[i];
            }

            var bindPose = new NativeArray<NativeTransform>(_numSourceJoints, Allocator.Temp);
            var deserializedSnapshotData = new DeserializedSnapshotData
            {
                DataVersion = _playbackManager.DataVersion,
                SourceSkeletonPose = _deserSourcePose,
                BindPose = bindPose
            };

            if (!DeserializeSkeletonAndFace(
                    _playbackHandle,
                    nativeBytes,
                    ref deserializedSnapshotData))
            {
                Debug.LogError("Data deserialized is invalid!");
                return false;
            }

            _receivedCompressionType = deserializedSnapshotData.CompressionType;
            return true;
        }

        private void AllocateDeserializationArrays()
        {
            if (!_deserSourcePose.IsCreated)
            {
                _deserSourcePose =
                    new NativeArray<NativeTransform>(_numSourceJoints, Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
            }
        }

        private void CleanUp()
        {
            if (_deserSourcePose.IsCreated)
            {
                _deserSourcePose.Dispose();
            }

            _playbackManager.ClosePlaybackFileIfOpen();
        }
    }
}
