// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using UnityEditor;
using UnityEngine;

namespace Meta.XR.Movement.Retargeting.Editor
{
    /// <summary>
    /// Custom editor for character retargeter.
    /// </summary>
    [CustomEditor(typeof(CharacterRetargeter), editorForChildClasses: true)]
    [CanEditMultipleObjects]
    public class CharacterRetargeterEditor : CharacterRetargeterConfigEditor
    {
        private SerializedProperty _debugDrawSourceSkeleton;
        private SerializedProperty _debugDrawSourceSkeletonColor;
        private SerializedProperty _debugDrawTargetSkeleton;
        private SerializedProperty _debugDrawTargetSkeletonColor;
        private SerializedProperty _skeletonRetargeter;

        private SerializedProperty _sourceProcessorContainers;
        private SerializedProperty _targetProcessorContainers;

        /// <inheritdoc />
        public override void OnEnable()
        {
            base.OnEnable();
            _debugDrawSourceSkeleton = serializedObject.FindProperty("_debugDrawSourceSkeleton");
            _debugDrawSourceSkeletonColor = serializedObject.FindProperty("_debugDrawSourceSkeletonColor");
            _debugDrawTargetSkeleton = serializedObject.FindProperty("_debugDrawTargetSkeleton");
            _debugDrawTargetSkeletonColor = serializedObject.FindProperty("_debugDrawTargetSkeletonColor");
            _skeletonRetargeter = serializedObject.FindProperty("_skeletonRetargeter");
            _sourceProcessorContainers = serializedObject.FindProperty("_sourceProcessorContainers");
            _targetProcessorContainers = serializedObject.FindProperty("_targetProcessorContainers");
            ResolveTargetJointIndices();
        }

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            EditorGUI.BeginChangeCheck();
            RenderConfig();
            RenderRetargeting();
            EditorGUI.EndChangeCheck();

            // Trigger validation on GUI changes
            var retargeter = target as CharacterRetargeter;
            if (retargeter != null && GUI.changed)
            {
                retargeter.ValidateConfiguration();
                EditorUtility.SetDirty(retargeter);
            }

            serializedObject.ApplyModifiedProperties();
            if (GUI.changed)
            {
                ResolveTargetJointIndices();
            }

            serializedObject.Update();
        }

        [MenuItem("Movement SDK/Record Processor Joint Names")]
        private static void RecordProcessorJointNamesOfSelection()
        {
            var count = 0;
            foreach (var gameObject in Selection.gameObjects)
            {
                foreach (var retargeter in gameObject.GetComponentsInChildren<CharacterRetargeter>(true))
                {
                    count += RecordProcessorJointNames(retargeter) ? 1 : 0;
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"Recorded processor joint names in {count} character retargeter(s).");
        }

        // Only for indices known to be right: a stale index would be recorded as intended.
        private static bool RecordProcessorJointNames(CharacterRetargeter retargeter)
        {
            if (retargeter.TargetProcessorContainers == null || string.IsNullOrEmpty(retargeter.Config) ||
                !MSDKUtility.CreateOrUpdateHandle(retargeter.Config, out var handle))
            {
                return false;
            }

            MSDKUtility.GetJointNames(handle, MSDKUtility.SkeletonType.TargetSkeleton, out var jointNames);
            MSDKUtility.DestroyHandle(handle);
            Undo.RecordObject(retargeter, "Record Processor Joint Names");
            var changed = false;
            foreach (var container in retargeter.TargetProcessorContainers)
            {
                changed |= container?.ResolveJoints(jointNames, true, retargeter) ?? false;
            }

            if (changed)
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(retargeter);
                EditorUtility.SetDirty(retargeter);
            }

            return changed;
        }

        // Saves the resolved indices too, for older package versions, which only read the indices.
        private void ResolveTargetJointIndices()
        {
            if (Application.isPlaying)
            {
                return;
            }

            foreach (var t in targets)
            {
                if (t is not CharacterRetargeter retargeter || string.IsNullOrEmpty(retargeter.Config) ||
                    !MSDKUtility.CreateOrUpdateHandle(retargeter.Config, out var handle))
                {
                    continue;
                }

                try
                {
                    Undo.RecordObject(retargeter, "Update Target Joint Indices");
                    if (retargeter.ResolveTargetJointIndices(handle))
                    {
                        PrefabUtility.RecordPrefabInstancePropertyModifications(retargeter);
                        EditorUtility.SetDirty(retargeter);
                    }
                }
                finally
                {
                    MSDKUtility.DestroyHandle(handle);
                }
            }

            serializedObject.Update();
        }

        /// <summary>
        /// Renders the retargeting section of the inspector GUI, including debugging options and retargeting settings.
        /// </summary>
        protected void RenderRetargeting()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Debugging", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(_debugDrawSourceSkeleton);
            if (_debugDrawSourceSkeleton.boolValue)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(_debugDrawSourceSkeletonColor);
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.PropertyField(_debugDrawTargetSkeleton);
            if (_debugDrawTargetSkeleton.boolValue)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(_debugDrawTargetSkeletonColor);
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Retargeting", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(_skeletonRetargeter);
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(_sourceProcessorContainers);
            EditorGUILayout.PropertyField(_targetProcessorContainers);

            if (target is CharacterRetargeter retargeter)
            {
                RenderSourceDataProviderFix(retargeter);
            }
        }

        private static void RenderSourceDataProviderFix(CharacterRetargeter retargeter)
        {
            var ovrBodies = retargeter.GetComponentsInChildren<OVRBody>();
            if (ovrBodies is not { Length: > 0 })
            {
                return;
            }

            var needsProvider = retargeter.GetComponent<ISourceDataProvider>() == null;
            var hasPlainBody = false;
            foreach (var ovrBody in ovrBodies)
            {
                if (ovrBody is not ISourceDataProvider)
                {
                    hasPlainBody = true;
                    break;
                }
            }

            if (!needsProvider && !hasPlainBody)
            {
                return;
            }

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(
                "Character Retargeter reads body tracking data from a Meta Source Data Provider. " +
                "Plain OVR Body components on this character or its children conflict with it. " +
                "Fix removes them and adds a Meta Source Data Provider if one is missing.",
                MessageType.Warning);
            if (GUILayout.Button("Fix"))
            {
                FixSourceDataProvider(retargeter, ovrBodies);
            }
        }

        private static void FixSourceDataProvider(CharacterRetargeter retargeter, OVRBody[] ovrBodies)
        {
            Undo.IncrementCurrentGroup();
            var undoGroup = Undo.GetCurrentGroup();

            foreach (var ovrBody in ovrBodies)
            {
                if (ovrBody is ISourceDataProvider)
                {
                    continue;
                }

                Debug.LogWarning(
                    $"Removed OVRBody from '{ovrBody.name}': CharacterRetargeter uses a " +
                    $"{nameof(MetaSourceDataProvider)} as its body tracking source instead.",
                    retargeter);
                Undo.DestroyObjectImmediate(ovrBody);
            }

            // CharacterRetargeter only reads the provider from its own GameObject, so one on a child does not count.
            if (retargeter.GetComponent<ISourceDataProvider>() == null)
            {
                Undo.AddComponent<MetaSourceDataProvider>(retargeter.gameObject);
            }

            Undo.SetCurrentGroupName("Replace OVRBody with Meta Source Data Provider");
            Undo.CollapseUndoOperations(undoGroup);
        }
    }
}
