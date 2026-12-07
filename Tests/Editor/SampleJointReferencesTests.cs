// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Meta.XR.Movement.Retargeting;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static Meta.XR.Movement.MSDKUtility;
using PropertyAttribute = NUnit.Framework.PropertyAttribute;

namespace Meta.XR.Movement.Editor.Tests
{
    // Regenerating a config can move joints to other indices, which made the samples silently drive other joints
    // (D131493291). Every sample joint reference must name its config joint and find it again after a reorder.
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class SampleJointReferencesTests
    {
        private static readonly string[] _folders =
        {
            "Packages/com.meta.xr.sdk.movement/Samples",
            "Packages/com.meta.xr.sdk.movement/Shared"
        };

        private static readonly Dictionary<TargetProcessor.ProcessorType, string> _processorFields = new()
        {
            { TargetProcessor.ProcessorType.Twist, "_twistProcessor" },
            { TargetProcessor.ProcessorType.Animation, "_animationProcessor" },
            { TargetProcessor.ProcessorType.Locomotion, "_locomotionProcessor" },
            { TargetProcessor.ProcessorType.CCDIK, "_ccdProcessor" },
            { TargetProcessor.ProcessorType.HandIK, "_handProcessor" },
            { TargetProcessor.ProcessorType.HipPinning, "_hipPinningProcessor" },
            { TargetProcessor.ProcessorType.Custom, "_customProcessor" },
        };

        private static IEnumerable<string> SampleAssets() => AssetDatabase.FindAssets("t:Prefab t:Scene", _folders)
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(path =>
            {
                // Variants and scenes only list the fields they override.
                var text = File.ReadAllText(path);
                return text.Contains("_jointPairs") || text.Contains("_targetProcessorContainers");
            })
            .OrderBy(path => path);

        private struct SavedJoint
        {
            public string Field;
            public SerializedProperty Index;
            public SerializedProperty Name;
        }

        [TestCaseSource(nameof(SampleAssets))]
        public void SampleAsset_ActiveProcessorJoints_NameTheirConfigJoint(string assetPath)
        {
            var errors = new List<string>();
            ForEachRetargeter(assetPath, retargeter =>
            {
                var jointNames = ConfigJointNames(retargeter.Config);
                foreach (var joint in GetActiveProcessorJoints(new SerializedObject(retargeter)))
                {
                    var index = joint.Index.intValue;
                    var configName = index >= 0 && index < jointNames.Length ? jointNames[index] : "<none>";
                    if (joint.Name.stringValue != configName)
                    {
                        errors.Add($"{retargeter.name} {joint.Field}: index {index} is {configName}, " +
                                   $"name is '{joint.Name.stringValue}'");
                    }
                }
            });
            Assert.IsEmpty(errors, $"{assetPath}:\n{string.Join("\n", errors)}");
        }

        [TestCaseSource(nameof(SampleAssets))]
        public void SampleAsset_JointPairs_MatchConfigJoints(string assetPath)
        {
            var errors = new List<string>();
            ForEachRetargeter(assetPath, retargeter =>
            {
                Assert.IsTrue(CreateOrUpdateHandle(retargeter.Config, out var handle));
                GetJointNames(handle, SkeletonType.TargetSkeleton, out var jointNames);
                GetJointIndexByKnownJointType(handle, SkeletonType.TargetSkeleton, KnownJointType.Root,
                    out var rootIndex);
                DestroyHandle(handle);

                var pairs = retargeter.JointPairs;
                if (pairs.Length != jointNames.Length)
                {
                    errors.Add($"{retargeter.name}: {pairs.Length} joint pairs for {jointNames.Length} config joints");
                    return;
                }

                // The root is the character's root object, whatever its name.
                for (var i = 0; i < pairs.Length; i++)
                {
                    var joint = pairs[i].Joint ? pairs[i].Joint.name : "none";
                    if (i != rootIndex && joint != jointNames[i])
                    {
                        errors.Add($"{retargeter.name} joint pair {i}: {joint}, config joint {jointNames[i]}");
                    }
                }
            });
            Assert.IsEmpty(errors, $"{assetPath}:\n{string.Join("\n", errors)}");
        }

        /// <summary>
        /// Regenerates each sample's config the way D131493291 did: the joints keep their relative order, but
        /// other joints come before them (here: every leaf joint moves to the end of the list).
        /// </summary>
        [TestCaseSource(nameof(SampleAssets))]
        public void SampleAsset_ActiveProcessorJoints_FollowTheirJointsWhenTheConfigIsReordered(string assetPath)
        {
            var errors = new List<string>();
            var joints = 0;
            var moved = 0;
            ForEachRetargeter(assetPath, retargeter =>
            {
                var serializedObject = new SerializedObject(retargeter);
                var jointNames = ConfigJointNames(retargeter.Config);
                var before = GetActiveProcessorJoints(serializedObject).Select(j => j.Index.intValue).ToArray();
                if (before.Length == 0)
                {
                    return;
                }

                var reordered = MoveLeafJointsToEnd(retargeter.Config);
                retargeter.ConfigAsset = new TextAsset(reordered);
                var reorderedNames = ConfigJointNames(reordered);
                Assert.IsTrue(CreateOrUpdateHandle(reordered, out var handle));
                try
                {
                    retargeter.ResolveTargetJointIndices(handle);
                }
                finally
                {
                    DestroyHandle(handle);
                }

                serializedObject.Update();
                var after = GetActiveProcessorJoints(serializedObject);
                for (var i = 0; i < after.Length; i++)
                {
                    var joint = jointNames[before[i]];
                    var index = after[i].Index.intValue;
                    var now = index >= 0 && index < reorderedNames.Length ? reorderedNames[index] : "<none>";
                    joints++;
                    moved += Array.IndexOf(reorderedNames, joint) != before[i] ? 1 : 0;
                    if (now != joint)
                    {
                        errors.Add($"{retargeter.name} {after[i].Field}: was {joint}, now {now}");
                    }
                }
            });
            Assert.IsEmpty(errors, $"{assetPath}:\n{string.Join("\n", errors)}");
            Assert.IsFalse(joints > 0 && moved == 0, "The reorder moved none of the processor joints, so it tests nothing.");
        }

        /// <summary>
        /// Only the running processor of a container has joint names, so the joints saved for the other processor
        /// types, for containers or fields that no longer exist, or for objects that no longer exist go stale with
        /// every config change. Samples must not override them.
        /// </summary>
        [TestCaseSource(nameof(SampleAssets))]
        public void SampleAsset_TargetProcessorOverrides_OnlyOfRunningProcessors(string assetPath)
        {
            var errors = new List<string>();
            ForEachRetargeter(assetPath, retargeter =>
            {
                if (!PrefabUtility.IsPartOfPrefabInstance(retargeter))
                {
                    return;
                }

                var source = PrefabUtility.GetCorrespondingObjectFromSource(retargeter);
                var containers = new SerializedObject(retargeter).FindProperty("_targetProcessorContainers");
                foreach (var modification in PrefabUtility.GetPropertyModifications(
                             PrefabUtility.GetOutermostPrefabInstanceRoot(retargeter)))
                {
                    var match = System.Text.RegularExpressions.Regex.Match(modification.propertyPath,
                        @"^_targetProcessorContainers\.Array\.data\[(\d+)\]\.(\w+)");
                    if (!match.Success || (modification.target != null && modification.target != source))
                    {
                        continue;
                    }

                    var index = int.Parse(match.Groups[1].Value);
                    var field = match.Groups[2].Value;
                    var running = index < containers.arraySize && _processorFields.TryGetValue(
                        (TargetProcessor.ProcessorType)containers.GetArrayElementAtIndex(index)
                            .FindPropertyRelative("_currentProcessorType").intValue, out var f) ? f : null;
                    if (modification.target == null || index >= containers.arraySize ||
                        (field.EndsWith("Processor") && field != running))
                    {
                        errors.Add($"{retargeter.name}: {modification.propertyPath}");
                    }
                }
            });
            Assert.IsEmpty(errors, $"{assetPath} overrides joints that don't run:\n{string.Join("\n", errors)}");
        }

        private static string[] ConfigJointNames(string config)
        {
            Assert.IsTrue(CreateOrUpdateHandle(config, out var handle));
            GetJointNames(handle, SkeletonType.TargetSkeleton, out var jointNames);
            DestroyHandle(handle);
            return jointNames;
        }

        // The joint list is the only part of the config that depends on joint order; the rest refers to joints by name.
        private static string MoveLeafJointsToEnd(string config)
        {
            var jointNames = ConfigJointNames(config);
            Assert.IsTrue(CreateOrUpdateHandle(config, out var handle));
            GetParentJointIndexes(handle, SkeletonType.TargetSkeleton, out var parents);
            DestroyHandle(handle);

            var isParent = new bool[jointNames.Length];
            foreach (var parent in parents.Where(p => p >= 0))
            {
                isParent[parent] = true;
            }

            var order = Enumerable.Range(0, jointNames.Length).OrderBy(i => isParent[i] || i == 0 ? 0 : 1).ToArray();
            var oldList = "\"joints\":[" + string.Join(",", jointNames.Select(n => $"\"{n}\"")) + "]";
            var newList = "\"joints\":[" + string.Join(",", order.Select(i => $"\"{jointNames[i]}\"")) + "]";
            var compact = System.Text.RegularExpressions.Regex.Replace(config, "\"joints\"\\s*:\\s*\\[[^\\]]*\\]",
                m => System.Text.RegularExpressions.Regex.Replace(m.Value, "\\s", "") == oldList ? newList : m.Value);
            Assert.AreNotEqual(config, compact, "the config's target joint list wasn't found");
            CollectionAssert.AreEqual(order.Select(i => jointNames[i]), ConfigJointNames(compact));
            return compact;
        }

        // Read from the serialized data, independently of TargetProcessorContainer.ResolveJoints.
        private static SavedJoint[] GetActiveProcessorJoints(SerializedObject serializedObject)
        {
            var joints = new List<SavedJoint>();
            var containers = serializedObject.FindProperty("_targetProcessorContainers");
            for (var c = 0; c < containers.arraySize; c++)
            {
                var container = containers.GetArrayElementAtIndex(c);
                var type = (TargetProcessor.ProcessorType)container.FindPropertyRelative("_currentProcessorType").intValue;
                if (!_processorFields.TryGetValue(type, out var field))
                {
                    continue;
                }

                var processor = container.FindPropertyRelative(field);
                if (type == TargetProcessor.ProcessorType.Twist)
                {
                    joints.Add(new SavedJoint
                    {
                        Field = processor.propertyPath + "._sourceIndex",
                        Index = processor.FindPropertyRelative("_sourceIndex"),
                        Name = processor.FindPropertyRelative(nameof(TwistSkeletalProcessor._sourceName)),
                    });
                }

                var property = processor.Copy();
                var end = processor.GetEndProperty();
                var enterChildren = true;
                while (property.Next(enterChildren) && !SerializedProperty.EqualContents(property, end))
                {
                    var isJoint = property.type == nameof(TargetJointIndex) && !property.isArray;
                    if (isJoint)
                    {
                        joints.Add(new SavedJoint
                        {
                            Field = property.propertyPath,
                            Index = property.FindPropertyRelative(nameof(TargetJointIndex.Index)),
                            Name = property.FindPropertyRelative(nameof(TargetJointIndex.Name)),
                        });
                    }

                    enterChildren = !isJoint && property.hasChildren && property.propertyType != SerializedPropertyType.String;
                }
            }

            return joints.ToArray();
        }

        private static void ForEachRetargeter(string assetPath, Action<CharacterRetargeter> test)
        {
            if (assetPath.EndsWith(".prefab"))
            {
                var root = PrefabUtility.LoadPrefabContents(assetPath);
                try
                {
                    foreach (var retargeter in root.GetComponentsInChildren<CharacterRetargeter>(true))
                    {
                        test(retargeter);
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }

                return;
            }

            var scene = EditorSceneManager.OpenScene(assetPath, OpenSceneMode.Additive);
            try
            {
                foreach (var retargeter in scene.GetRootGameObjects()
                             .SelectMany(o => o.GetComponentsInChildren<CharacterRetargeter>(true)))
                {
                    test(retargeter);
                }
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
