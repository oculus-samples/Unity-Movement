// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using System.Collections;
using System.IO;
using Meta.XR.Movement.Retargeting;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using PropertyAttribute = NUnit.Framework.PropertyAttribute;

namespace Meta.XR.Movement.Editor.Tests
{
    /// <summary>
    /// Verifies that the "Open Retargeting Configuration Editor" hierarchy menu opens the editor
    /// on the first invocation for a character without a retargeter (T290638850).
    /// </summary>
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class MSDKUtilityEditorOpenConfigEditorTests
    {
        private const string _folder = "Assets/MSDKOpenConfigEditorTests_Temp";
        private const string _sourceModelPath = "Packages/com.meta.xr.sdk.movement/Shared/ThirdParty/Unity/Armature.fbx";
        private const string _modelPath = _folder + "/Armature.fbx";

        private GameObject _sceneInstance;

        [SetUp]
        public void SetUp()
        {
            if (AssetDatabase.IsValidFolder(_folder))
            {
                AssetDatabase.DeleteAsset(_folder);
            }
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(_folder));
            AssetDatabase.CopyAsset(_sourceModelPath, _modelPath);

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(_modelPath);
            _sceneInstance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            Selection.activeGameObject = _sceneInstance;
        }

        [TearDown]
        public void TearDown()
        {
            StageUtility.GoToMainStage();
            foreach (var window in Resources.FindObjectsOfTypeAll<MSDKUtilityEditorWindow>())
            {
                window.Close();
            }
            Selection.activeGameObject = null;
            if (_sceneInstance != null)
            {
                Object.DestroyImmediate(_sceneInstance);
            }
            AssetDatabase.DeleteAsset(_folder);
        }

        [UnityTest]
        public IEnumerator OpenRetargetingConfigurationEditor_NoRetargeter_OpensEditorOnFirstInvocation()
        {
            if (Application.isBatchMode)
            {
                Assert.Ignore("Opening the Retargeting Editor window needs a display, which a batch mode Editor doesn't have.");
            }

            MSDKUtilityEditor.CreateAlignmentSceneFromHierarchy();
            yield return null;

            Assert.IsNotNull(_sceneInstance.GetComponent<CharacterRetargeter>(),
                "The character retargeter should be added on the first invocation.");
            Assert.IsInstanceOf<MSDKUtilityEditorStage>(StageUtility.GetCurrentStage(),
                "The retargeting configuration stage should open on the first invocation.");
            Assert.IsTrue(EditorWindow.HasOpenInstances<MSDKUtilityEditorWindow>(),
                "The Retargeting Editor window should open on the first invocation.");
        }
    }
}
