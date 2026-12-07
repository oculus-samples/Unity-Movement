// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

#if ISDK_DEFINED
using System.Linq;
using System.Reflection;
using Meta.XR.Movement.AI;
using NUnit.Framework;
using Oculus.Interaction.Locomotion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PropertyAttribute = NUnit.Framework.PropertyAttribute;

namespace Meta.XR.Movement.Editor.Tests
{
    // In the AI Motion Synthesizer sample the left stick drives two things: the Interaction SDK locomotor moves the
    // player, and the character root follows it, while the joystick input tells the synthesizer how fast to step.
    // When the two disagree, the character slides: a slight push used to move it with the legs standing still (T300273750).
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class AIMotionSynthesizerSampleInputTests
    {
        private const string ScenePath =
            "Packages/com.meta.xr.sdk.movement/Samples/AdvancedSamples/Scenes/MovementAIMotionSynthesizer.unity";

        [TestCase(0.1f)]
        [TestCase(0.25f)]
        [TestCase(0.5f)]
        [TestCase(1f)]
        public void SynthesizerSpeed_MatchesPlayerSpeed(float stick)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                var locomotor = roots.SelectMany(o => o.GetComponentsInChildren<FirstPersonLocomotor>(true)).Single();
                var input = roots.SelectMany(o => o.GetComponentsInChildren<AIMotionSynthesizerJoystickInput>(true))
                    .Single();

                // The locomotor adds Acceleration * SpeedFactor * stick * dt each frame and damps by
                // 1 / (1 + GroundDamping * dt), so it settles at this speed whatever the frame rate.
                var playerSpeed = stick * locomotor.Acceleration * locomotor.SpeedFactor / locomotor.GroundDamping;

                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var type = typeof(AIMotionSynthesizerJoystickInput);
                var move = (Vector3)type.GetMethod("ApplyDeadzone", flags)
                    .Invoke(input, new object[] { new Vector2(0f, stick) });
                var synthesizerSpeed = move.magnitude * (float)type.GetField("_speedFactor", flags).GetValue(input);

                Assert.AreEqual(playerSpeed, synthesizerSpeed, 0.01f * playerSpeed,
                    $"At stick {stick} the player moves at {playerSpeed:F2} m/s, but the synthesizer steps for " +
                    $"{synthesizerSpeed:F2} m/s");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
#endif
