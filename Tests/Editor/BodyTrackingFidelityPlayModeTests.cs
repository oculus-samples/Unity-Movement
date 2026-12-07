// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.TestTools;
using static OVRPlugin;

namespace Meta.XR.Movement.Editor.Tests
{
    /// <summary>
    /// Verifies that changing body tracking fidelity in Play mode doesn't change the project's
    /// runtime settings once Play mode ends (T296556389).
    /// </summary>
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class BodyTrackingFidelityPlayModeTests
    {
        private const string _originalFidelityKey = "Meta.XR.Movement.Editor.Tests.OriginalFidelity";

        [UnityTest]
        public IEnumerator FidelityChangedInPlayMode_IsRestoredAfterPlayMode()
        {
            // Local variables don't survive the domain reload on entering Play mode.
            SessionState.SetInt(_originalFidelityKey, (int)OVRRuntimeSettings.GetRuntimeSettings().BodyTrackingFidelity);
            OVRRuntimeSettings.GetRuntimeSettings().BodyTrackingFidelity = BodyTrackingFidelity2.High;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);

            yield return new EnterPlayMode();
            OVRBody.Fidelity = BodyTrackingFidelity2.Low;
            yield return new ExitPlayMode();

            var fidelityAfterPlayMode = OVRRuntimeSettings.GetRuntimeSettings().BodyTrackingFidelity;
            OVRRuntimeSettings.GetRuntimeSettings().BodyTrackingFidelity =
                (BodyTrackingFidelity2)SessionState.GetInt(_originalFidelityKey, (int)BodyTrackingFidelity2.High);
            SessionState.EraseInt(_originalFidelityKey);
            Assert.AreEqual(BodyTrackingFidelity2.High, fidelityAfterPlayMode);
        }
    }
}
