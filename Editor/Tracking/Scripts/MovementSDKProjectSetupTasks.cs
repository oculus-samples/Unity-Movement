// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using System.Linq;
using Meta.XR.Movement.FaceTracking;
using Meta.XR.Movement.FaceTracking.Samples;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Meta.XR.Movement
{
    /// <summary>
    /// Add project setup validation tasks for MovementSDK Samples.
    /// </summary>
    [InitializeOnLoad]
    internal static class MovementSDKProjectSetupTasks
    {
        /// <summary>
        /// The HiddenMesh layer is required for RecalculateNormals to function correctly.
        /// </summary>
        private static readonly string _hiddenMeshLayerName = "HiddenMesh";

        private const OVRProjectSetup.TaskGroup _group = OVRProjectSetup.TaskGroup.Features;

        private const string FourSkinWeightsDescription =
            "Skin Weights sets how many bone influences per vertex Unity applies when skinning every mesh in the " +
            "project. One or Two Bones ignore some influences, which can distort body-tracked characters, while " +
            "more than four adds performance cost. Set Skin Weights to Four Bones in Project Settings > Quality, " +
            "or click Apply.";

        private const string BodyTrackingFidelityHighDescription =
            "High fidelity enables Inside-Out Body Tracking (IOBT), which uses the headset's cameras to track " +
            "the upper body (elbows, wrists, torso) more accurately than Low fidelity's three-point tracking " +
            "from the headset and hands or controllers. IOBT is suggested but not required, and is only " +
            "available on supported headsets. Set Body Tracking Fidelity under OVRManager's Body Tracking " +
            "section, or click Apply.";

        private const string BodyTrackingJointSetFullBodyDescription =
            "The Full Body joint set adds leg joints using Generative Legs, which generates plausible leg " +
            "motion on all Quest devices; with Upper Body, characters only get a half-body skeleton. For " +
            "full-body characters, also set OVRBody's Provided Skeleton Type to Full Body. Set Body Tracking " +
            "Joint Set under OVRManager's Body Tracking section, or click Apply.";

        private const string AudioToExpressionDescription =
            "FaceDriver (from the Movement SDK's Audio to Expression samples) needs Audio To Expressions, which " +
            "estimates facial expressions from microphone audio on headsets without face-tracking cameras. " +
            "Without it, FaceDriver gets no face tracking data there and the face doesn't animate. Enable Face " +
            "Tracking Data Sources > Audio in OVRManager's Face Tracking settings, or click Apply.";

        private const string VisemesOutputDescription =
            "VisemeDriver animates mouth blendshapes from the 15 Oculus visemes (the mouth shapes for speech " +
            "sounds) that face tracking outputs; without visemes output enabled, the mouth doesn't move. " +
            "Movement SDK visemes replace the end-of-life Oculus Lipsync plugin. Turn on Enable visemes in " +
            "OVRManager's Face Tracking settings, or click Apply (which also turns on the Audio data source).";

        private const string HiddenMeshLayerDescription =
            "Recalculate Normals draws a duplicate of the mesh with corrected normals on a visible layer, and " +
            "moves the original mesh to the 'HiddenMesh' layer, which it removes from every camera's culling " +
            "mask so the original isn't drawn. Without that layer, the component fails its setup check. Click " +
            "Apply to name an unused layer 'HiddenMesh', or add it in Tags and Layers.";

        private static readonly string[] _affectedBiRPShaderNames =
        {
            "Movement/PBR (Metallic)",
            "Movement/PBR (Specular)",
            "Movement/Procedural Gradient Skybox",
            "Movement/Transparent Color Textured",
        };
        private static readonly string[] _affectedBiRPPrefabGuids =
        {
            // Floor
            "3f4ed02e98233244eb8b67eff35f6b77",
            // BodyTrackingCalibrationMenu
            "c723fc2e86185ec498c4ae6e14c45cd9",
            // BodyTrackingFidelityMenu
            "0737e3f63e17bac45b774695173860d1",
            // BodyTrackingJointMenu
            "1ae7b04c503f51c48ad2f60c89da8f0b",
            // SceneSelectMenu
            "d13bc4c12718d2a4f9222b0d93dd09f0",
        };

        static MovementSDKProjectSetupTasks()
        {
            RegisterBiRPShaderWarning();

            // Skin weights settings.
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Recommended,
                group: _group,
                platform: BuildTargetGroup.Unknown,
                isDone: group => QualitySettings.skinWeights == SkinWeights.FourBones,
#if META_XR_CORE_PST_EXTENDED_DESCRIPTIONS
                extendedDescription: FourSkinWeightsDescription,
#endif
                message: "Four skin weights should be used to avoid skinning problems.",
                fix: group =>
                {
                    QualitySettings.skinWeights = SkinWeights.FourBones;
                },
                fixMessage: "Set quality settings skin weights to four bones."
            );

            // Body tracking settings.
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Recommended,
                group: _group,
                platform: BuildTargetGroup.Unknown,
                isDone: group =>
                    OVRRuntimeSettings.Instance.BodyTrackingFidelity == OVRPlugin.BodyTrackingFidelity2.High,
#if META_XR_CORE_PST_EXTENDED_DESCRIPTIONS
                extendedDescription: BodyTrackingFidelityHighDescription,
#endif
                message: "Body Tracking Fidelity should be set to High.",
                fix: group =>
                {
                    OVRRuntimeSettings.Instance.BodyTrackingFidelity = OVRPlugin.BodyTrackingFidelity2.High;
                    OVRRuntimeSettings.CommitRuntimeSettings(OVRRuntimeSettings.Instance);
                },
                fixMessage: "Set OVRRuntimeSettings.BodyTrackingFidelity = High"
            );

            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Recommended,
                group: _group,
                platform: BuildTargetGroup.Unknown,
                isDone: group =>
                    OVRRuntimeSettings.GetRuntimeSettings().BodyTrackingJointSet == OVRPlugin.BodyJointSet.FullBody,
#if META_XR_CORE_PST_EXTENDED_DESCRIPTIONS
                extendedDescription: BodyTrackingJointSetFullBodyDescription,
#endif
                message: "Body Tracking Joint Set should be set to Full Body.",
                fix: group =>
                {
                    OVRRuntimeSettings.Instance.BodyTrackingJointSet = OVRPlugin.BodyJointSet.FullBody;
                    OVRRuntimeSettings.CommitRuntimeSettings(OVRRuntimeSettings.Instance);
                },
                fixMessage: "Set OVRRuntimeSettings.BodyTrackingJointSet = FullBody"
            );

            // Face tracking settings.
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Required,
                group: _group,
                platform: BuildTargetGroup.Unknown,
                isDone: group => FindComponentInScene<FaceDriver>() == null ||
                                 OVRRuntimeSettings.GetRuntimeSettings().RequestsAudioFaceTracking,
#if META_XR_CORE_PST_EXTENDED_DESCRIPTIONS
                extendedDescription: AudioToExpressionDescription,
#endif
                message: "The audio to expression feature should be enabled.",
                fix: group =>
                {
                    OVRRuntimeSettings.Instance.RequestsAudioFaceTracking = true;
                    OVRRuntimeSettings.CommitRuntimeSettings(OVRRuntimeSettings.Instance);
                },
                fixMessage: "Set OVRRuntimeSettings.RequestsAudioFaceTracking = true"
            );
#if META_XR_CORE_V78_MIN
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Required,
                group: _group,
                platform: BuildTargetGroup.Unknown,
                isDone: group => FindComponentInScene<VisemeDriver>() == null ||
                                 OVRRuntimeSettings.GetRuntimeSettings().EnableFaceTrackingVisemesOutput,
#if META_XR_CORE_PST_EXTENDED_DESCRIPTIONS
                extendedDescription: VisemesOutputDescription,
#endif
                message: "The visemes feature should be enabled.",
                fix: group =>
                {
                    OVRRuntimeSettings.Instance.RequestsAudioFaceTracking = true;
                    OVRRuntimeSettings.Instance.EnableFaceTrackingVisemesOutput = true;
                    OVRRuntimeSettings.CommitRuntimeSettings(OVRRuntimeSettings.Instance);
                },
                fixMessage: "Set OVRRuntimeSettings.EnableFaceTrackingVisemesOutput = true"
            );
#endif

            // Test layers.
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Recommended,
                group: _group,
                platform: BuildTargetGroup.Unknown,
                isDone: group => FindComponentInScene<RecalculateNormals>() == null ||
                                  LayerMask.NameToLayer(_hiddenMeshLayerName) != -1,
#if META_XR_CORE_PST_EXTENDED_DESCRIPTIONS
                extendedDescription: HiddenMeshLayerDescription,
#endif
                message:
                $"The layer '{_hiddenMeshLayerName}' needs to exist for Recalculate Normals to function properly.",
                fix: group =>
                {
                    int unusedLayer = -1;
                    for (int i = 0; i < 32; i++)
                    {
                        if (string.IsNullOrEmpty(LayerMask.LayerToName(i)))
                        {
                            unusedLayer = i;
                            break;
                        }
                    }

                    if (LayerMask.NameToLayer(_hiddenMeshLayerName) == -1)
                    {
                        if (unusedLayer == -1)
                        {
                            Debug.LogError("All Layers are Used!");
                        }
                        else
                        {
                            SetLayerName(unusedLayer, "HiddenMesh");
                        }
                    }
                },
                fixMessage: $"Set an unused layer to '{_hiddenMeshLayerName}'."
            );
        }

        private static void RegisterBiRPShaderWarning()
        {
            const string typeName = "Meta.XR.Editor.BiRPShaderWarning, Oculus.VR.Editor";
            var warningType = System.Type.GetType(typeName);
            var registerMethod = warningType?.GetMethod(
                "Register",
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Static);

            registerMethod?.Invoke(
                null,
                new object[] { _affectedBiRPShaderNames, _affectedBiRPPrefabGuids });
        }

        private static void SetLayerName(int layer, string name)
        {
            SerializedObject tagManager =
                new SerializedObject(AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/TagManager.asset"));

            SerializedProperty it = tagManager.GetIterator();
            while (it.NextVisible(true))
            {
                if (it.name == "layers")
                {
                    it.GetArrayElementAtIndex(layer).stringValue = name;
                    break;
                }
            }

            tagManager.ApplyModifiedProperties();
        }

        private static T FindComponentInScene<T>() where T : Component
        {
            var scene = SceneManager.GetActiveScene();
            var rootGameObjects = scene.GetRootGameObjects();
            return rootGameObjects.FirstOrDefault(go => go.GetComponentInChildren<T>())?.GetComponentInChildren<T>();
        }
    }
}
