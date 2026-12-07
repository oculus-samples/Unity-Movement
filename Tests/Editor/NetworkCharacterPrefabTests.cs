// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using System.Collections;
using Meta.XR.Movement.Networking;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using PropertyAttribute = NUnit.Framework.PropertyAttribute;

namespace Meta.XR.Movement.Editor.Tests
{
    /// <summary>
    /// A networked character only sends the joints listed in its body indices, and the receiving side
    /// keeps every other joint at rest. Explicit lists of every joint went stale when a config was regenerated
    /// with more joints (T300185001), so the samples leave the lists empty, which sends every joint and shape.
    /// </summary>
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class NetworkCharacterPrefabTests
    {
        private const string _prefabFolder =
            "Packages/com.meta.xr.sdk.movement/Samples/AdvancedSamples/Networking/Prefabs/";

        [TestCase("StylizedCharacterNetworkingHost")]
        [TestCase("StylizedCharacterNetworkingClient")]
        [TestCase("RealisticCharacterHost")]
        [TestCase("RealisticCharacterClient")]
        public void SamplePrefab_Indices_AreEmptyToSendEveryJointAndShape(string prefabName)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(_prefabFolder + prefabName + ".prefab");
            Assert.IsNotNull(prefab, prefabName);
            var retargeter = prefab.GetComponentInChildren<NetworkCharacterRetargeter>(true);
            Assert.IsNotNull(retargeter, $"{prefabName} has no {nameof(NetworkCharacterRetargeter)}");
            Assert.Greater(retargeter.NumberOfJoints, 0);

            var serializedObject = new SerializedObject(retargeter);
            foreach (var field in new[] { "_bodyIndicesToSync", "_bodyIndicesToSend", "_faceIndicesToSend" })
            {
                Assert.AreEqual(0, serializedObject.FindProperty(field).arraySize,
                    $"{prefabName} {field} lists indices; leave it empty to send every joint and shape");
            }
        }

        /// <summary>
        /// Selecting a Host prefab must not fill its empty lists, or saving the project writes every index back.
        /// </summary>
        [UnityTest]
        public IEnumerator HostPrefabInspector_EmptyIndices_StayEmpty(
            [Values("StylizedCharacterNetworkingHost", "RealisticCharacterHost")] string prefabName)
        {
            if (Application.isBatchMode)
            {
                Assert.Ignore("Drawing an inspector needs a display, which a batch mode Editor doesn't have.");
            }

            var root = PrefabUtility.LoadPrefabContents(_prefabFolder + prefabName + ".prefab");
            var retargeter = root.GetComponentInChildren<NetworkCharacterRetargeter>(true);
            var editor = UnityEditor.Editor.CreateEditor(retargeter);
            var window = ScriptableObject.CreateInstance<InspectorWindow>();
            window.Inspector = editor;
            try
            {
                window.Show();
                for (var frame = 0; frame < 100 && window.Draws < 2; frame++)
                {
                    window.Repaint();
                    yield return null;
                }

                Assert.Greater(window.Draws, 0, "The inspector was never drawn.");
                var serializedObject = new SerializedObject(retargeter);
                foreach (var field in new[] { "_bodyIndicesToSync", "_bodyIndicesToSend", "_faceIndicesToSend" })
                {
                    Assert.AreEqual(0, serializedObject.FindProperty(field).arraySize,
                        $"Drawing the {prefabName} inspector filled {field}");
                }
            }
            finally
            {
                window.Close();
                Object.DestroyImmediate(editor);
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private class InspectorWindow : EditorWindow
        {
            public UnityEditor.Editor Inspector;
            public int Draws;

            private void OnGUI()
            {
                Inspector.OnInspectorGUI();
                Draws++;
            }
        }
    }
}
