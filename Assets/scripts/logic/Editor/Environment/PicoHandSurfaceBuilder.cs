using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace NarutoVR.Editor
{
    // Builds the display-only forearm from the closed cuff of the Unity HandVisualizer mesh.
    // The original FBX, skeleton indices, UV and finger topology are preserved.
    public static class PicoHandSurfaceBuilder
    {
        const string Directory = "Assets/Resources/PicoHandDisplay";
        const float ForearmExtension = .132f;
        const float CuffBlendStart = -.009f;
        const float CuffBlendEnd = .012f;

        [MenuItem("Tools/NarutoVR/PICO/Rebuild Unity hand forearm surfaces")]
        public static void Build()
        {
            foreach (string side in new [] { "Left", "Right" }) Generate(side);
            AssetDatabase.SaveAssets();
        }

        static void Generate(string side)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Directory}/{side}Hand.fbx");
            var instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var skin = instance.GetComponentInChildren<SkinnedMeshRenderer>(true);
                string prefix = side == "Left" ? "L_" : "R_";
                var bones = instance.GetComponentsInChildren<Transform>(true);
                var wrist = bones.Single(bone => bone.name == prefix + "Wrist");
                var index = bones.Single(bone => bone.name == prefix + "IndexProximal").position - wrist.position;
                var little = bones.Single(bone => bone.name == prefix + "LittleProximal").position - wrist.position;
                var forward = (index + little).normalized;
                int wristIndex = Array.IndexOf(skin.bones, wrist);
                if (wristIndex < 0 || skin.sharedMesh.subMeshCount != 1)
                    throw new InvalidOperationException("Unexpected Unity hand wrist binding.");

                var surface = UnityEngine.Object.Instantiate(skin.sharedMesh);
                surface.name = side + " Unity hand with forearm";
                var vertices = surface.vertices;
                var normals = surface.normals;
                var weights = surface.boneWeights;
                if (weights.Length != vertices.Length) throw new InvalidOperationException("Missing vertex weights.");
                // Only the wrist side of the palm is rebuilt. Never rebake thumb or fingertip positions.
                for (int i = 0; i < vertices.Length; i++)
                {
                    var worldPoint = skin.transform.TransformPoint(vertices[i]);
                    float z = Vector3.Dot(worldPoint - wrist.position, forward);
                    float forearm = Mathf.InverseLerp(CuffBlendStart, CuffBlendEnd, z);
                    if (forearm < 1)
                    {
                        float extension = ForearmExtension * (1 - forearm * forearm * (3 - 2 * forearm));
                        vertices[i] = skin.transform.InverseTransformPoint(worldPoint - forward * extension);
                        // Transform the original smooth normals with the axial deformation Jacobian.
                        var worldNormal = skin.transform.TransformDirection(normals[i]);
                        float dz = 1 + 6 * ForearmExtension * forearm * (1 - forearm) / (CuffBlendEnd - CuffBlendStart);
                        float axial = Vector3.Dot(worldNormal, forward);
                        normals[i] = skin.transform.InverseTransformDirection((worldNormal + forward * (axial / dz - axial)).normalized);
                    }
                    float stabilise = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.010f, .048f, z));
                    if (stabilise > 0) weights[i] = AddWristWeight(weights[i], wristIndex, stabilise);
                }
                surface.vertices = vertices;
                surface.normals = normals;
                surface.boneWeights = weights;
                surface.RecalculateBounds();
                surface.RecalculateTangents();

                string path = $"{Directory}/{side}HandForearm.asset";
                var previous = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (previous)
                {
                    EditorUtility.CopySerialized(surface, previous);
                    UnityEngine.Object.DestroyImmediate(surface);
                }
                else AssetDatabase.CreateAsset(surface, path);
                Debug.Log($"PICO_HAND_FOREARM_COOKED {side} vertices={vertices.Length} extended={ForearmExtension:F3}m");
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        static BoneWeight AddWristWeight(BoneWeight original, int wrist, float amount)
        {
            var values = new (int bone, float weight)[]
            {
                (original.boneIndex0, original.weight0*(1-amount)), (original.boneIndex1, original.weight1*(1-amount)),
                (original.boneIndex2, original.weight2*(1-amount)), (original.boneIndex3, original.weight3*(1-amount)),
                (wrist, amount)
            };
            var sorted = values.GroupBy(value => value.bone)
                .Select(group => (bone:group.Key, weight:group.Sum(value => value.weight)))
                .Where(value => value.weight > 0)
                .OrderByDescending(value => value.weight).Take(4).ToArray();
            float total = sorted.Sum(value => value.weight);
            var result = new BoneWeight { boneIndex0 = sorted[0].bone, weight0 = sorted[0].weight/total };
            if (sorted.Length > 1) { result.boneIndex1 = sorted[1].bone; result.weight1 = sorted[1].weight/total; }
            if (sorted.Length > 2) { result.boneIndex2 = sorted[2].bone; result.weight2 = sorted[2].weight/total; }
            if (sorted.Length > 3) { result.boneIndex3 = sorted[3].bone; result.weight3 = sorted[3].weight/total; }
            return result;
        }
    }
}
