// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using System.Reflection;
using System.Text.RegularExpressions;
using Meta.XR.Movement.FaceTracking.Samples;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using PropertyAttribute = NUnit.Framework.PropertyAttribute;

namespace Meta.XR.Movement.Editor.Tests
{
    /// <summary>
    /// The A2E face prefabs ship without a weights provider, which only the sample scenes assign. Placed in any
    /// other scene, the face retargeter must say what's missing once, then stay invalid instead of throwing.
    /// </summary>
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class FaceRetargeterComponentTests
    {
        [TestCase("Packages/com.meta.xr.sdk.movement/Samples/FaceTrackingSamples/Face/Prefabs/LinaA2E.prefab")]
        [TestCase("Packages/com.meta.xr.sdk.movement/Samples/FaceTrackingSamples/Face/Prefabs/BlendshapeMappingExampleARKIT_A2E.prefab")]
        [TestCase("Packages/com.meta.xr.sdk.movement/Samples/BodyTrackingSamples/Body/Prefabs/RealisticCharacterMirrored.prefab")]
        public void Awake_PrefabWithoutWeightsProvider_LogsErrorAndStaysInvalid(string prefabPath)
        {
            var character = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath));
            try
            {
                var retargeter = character.GetComponentInChildren<FaceRetargeterComponent>();
                Assert.IsNull(retargeter.WeightsProvider, "The prefab is expected to ship without a provider.");

                LogAssert.Expect(LogType.Error, new Regex("has no Weights Provider"));
                // Awake doesn't run in Edit Mode.
                typeof(FaceRetargeterComponent).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(retargeter, null);

                // What FaceDriver does with it: weight names in Start, and weights only while valid.
                Assert.IsEmpty(retargeter.GetWeightNames());
                Assert.IsFalse(retargeter.IsValid);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.DestroyImmediate(character);
            }
        }
    }
}
