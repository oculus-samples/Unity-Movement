// Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

using System.Reflection;
using Meta.XR.Movement.FaceTracking;
using Meta.XR.Movement.Retargeting;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using PropertyAttribute = NUnit.Framework.PropertyAttribute;

namespace Meta.XR.Movement.Editor.Tests
{
    /// <summary>
    /// Verifies that the debug skeleton is drawn for upper body tracking too, not only for
    /// full body tracking (T297510599).
    /// </summary>
    [Property("meta.xr.oncall", "movement_sdk_samples")]
    internal class MeshDrawTests
    {
        private class FakeBodyDataProvider : OVRSkeleton.IOVRSkeletonDataProvider
        {
            public OVRSkeleton.SkeletonType SkeletonType;
            public OVRSkeleton.SkeletonPoseData PoseData;
            public bool enabled => true;
            public OVRSkeleton.SkeletonType GetSkeletonType() => SkeletonType;
            public OVRSkeleton.SkeletonPoseData GetSkeletonPoseData() => PoseData;
        }

        [TestCase(OVRSkeleton.SkeletonType.Body, (int)SkeletonData.BodyTrackingBoneId.End)]
        [TestCase(OVRSkeleton.SkeletonType.FullBody, (int)SkeletonData.FullBodyTrackingBoneId.End)]
        public void DrawOVRSkeleton_DrawsSkeleton(OVRSkeleton.SkeletonType skeletonType, int jointCount)
        {
            // Tracking space for the tracker poses.
            var cameraRig = new GameObject("CameraRig", typeof(OVRCameraRig));

            // Each joint 1 cm above the previous one, so every bone is a vertical segment.
            var rotations = new OVRPlugin.Quatf[jointCount];
            var translations = new OVRPlugin.Vector3f[jointCount];
            for (var i = 0; i < jointCount; i++)
            {
                rotations[i] = OVRPlugin.Quatf.identity;
                translations[i] = new OVRPlugin.Vector3f { x = 0, y = 0.01f * i, z = 0 };
            }
            var provider = new FakeBodyDataProvider
            {
                SkeletonType = skeletonType,
                PoseData = new OVRSkeleton.SkeletonPoseData
                {
                    BoneRotations = rotations,
                    BoneTranslations = translations,
                    IsDataValid = true,
                    IsDataHighConfidence = true,
                },
            };

            var renderTexture = new RenderTexture(128, 128, 24);
            var previousActive = RenderTexture.active;
            RenderTexture.active = renderTexture;
            GL.Clear(true, true, Color.black);
            GL.PushMatrix();
            GL.LoadProjectionMatrix(Matrix4x4.Ortho(-0.5f, 0.5f, 0f, 1f, -10f, 10f));
            GL.modelview = Matrix4x4.identity;
            MeshDraw.DrawOVRSkeleton(provider, Color.white);
            GL.PopMatrix();

            var texture = new Texture2D(renderTexture.width, renderTexture.height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, renderTexture.width, renderTexture.height), 0, 0);
            RenderTexture.active = previousActive;
            var drawnPixels = 0;
            foreach (var pixel in texture.GetPixels32())
            {
                if (pixel.r > 0 || pixel.g > 0 || pixel.b > 0)
                {
                    drawnPixels++;
                }
            }

            Object.DestroyImmediate(texture);
            Object.DestroyImmediate(renderTexture);
            Object.DestroyImmediate(cameraRig);
            Assert.Greater(drawnPixels, 0, $"Nothing drawn for a {jointCount} joint skeleton");
        }

        [Test]
        public void RecalculateNormals_HidesLayerOnlyFromSceneCameras()
        {
            int hiddenMeshMask = LayerMask.GetMask("HiddenMesh");
            Assume.That(hiddenMeshMask, Is.Not.Zero, "The project has no HiddenMesh layer");

            string prefabPath = AssetDatabase.GenerateUniqueAssetPath("Assets/RecalculateNormalsTestCamera.prefab");
            GameObject sceneCameraObject = null;
            GameObject recalculateNormalsObject = null;
            int visibleLayers = Tools.visibleLayers;

            try
            {
                sceneCameraObject = new GameObject("SceneCamera", typeof(Camera));
                var sceneCamera = sceneCameraObject.GetComponent<Camera>();
                var prefabCamera = PrefabUtility.SaveAsPrefabAsset(sceneCameraObject, prefabPath).GetComponent<Camera>();
                recalculateNormalsObject = new GameObject("RecalculateNormals");
                var recalculateNormals = recalculateNormalsObject.AddComponent<RecalculateNormals>();

                var applyLayerMask = typeof(RecalculateNormals)
                    .GetMethod("ApplyLayerMask", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.That(applyLayerMask, Is.Not.Null, "RecalculateNormals.ApplyLayerMask was not found");
                applyLayerMask.Invoke(recalculateNormals, null);

                Assert.AreEqual(0, sceneCamera.cullingMask & hiddenMeshMask);
                Assert.AreEqual(-1, prefabCamera.cullingMask);
            }
            finally
            {
                Object.DestroyImmediate(recalculateNormalsObject);
                Object.DestroyImmediate(sceneCameraObject);
                AssetDatabase.DeleteAsset(prefabPath);
                Tools.visibleLayers = visibleLayers;
            }
        }
    }
}
