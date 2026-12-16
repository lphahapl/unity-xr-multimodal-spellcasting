using System;
using NarutoVR.SealCombat.Items;
using NarutoVR.SealCombat.Rpg;
using NeuGameMRTools.Runtime.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    public static class WorkshopTenonChecks
    {
        [MenuItem("Tools/考工律度/二章/验证主榫宽松插接")]
        public static void Run()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            int checks = 0;
            void Check(bool ok, string label)
            {
                if (!ok) throw new InvalidOperationException("工坊主榫检查失败：" + label);
                checks++;
            }

            var root = new GameObject("主榫测试根");
            SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                var mouth = new GameObject("槽口").transform;
                var align = new GameObject("对齐位").transform;
                var bottom = new GameObject("坐实位").transform;
                foreach (var t in new[] { mouth, align, bottom }) t.SetParent(root.transform, false);
                mouth.position = new Vector3(10, 1, 10);
                align.position = mouth.position + Vector3.up * .03f;
                bottom.position = mouth.position - Vector3.up * .10f;

                var socketGo = new GameObject("主榫座");
                socketGo.transform.SetParent(root.transform, false);
                var socket = socketGo.AddComponent<WorkshopTenonSocket>();
                socket.mouth = mouth;
                socket.align = align;
                socket.bottom = bottom;

                var tenonGo = new GameObject("测试主榫");
                SceneManager.MoveGameObjectToScene(tenonGo, scene);
                tenonGo.AddComponent<BoxCollider>().size = new Vector3(.11f, .35f, .11f);
                tenonGo.AddComponent<SnapItem>();
                var body = tenonGo.AddComponent<Rigidbody>();
                body.isKinematic = true;
                var item = tenonGo.AddComponent<GameItemBase>();

                // Relaxed XZ/Y/tilt checks
                tenonGo.transform.SetPositionAndRotation(
                    mouth.position + new Vector3(.12f, -.16f, -.10f),
                    Quaternion.Euler(35f, 12f, 20f));
                Check(socket.IsWithinInsertionZone(item), "放宽后的 XZ (±16cm)、低位 (-22cm) 与倾斜 (<=55°) 应允许插入");

                tenonGo.transform.SetPositionAndRotation(
                    mouth.position + new Vector3(.05f, .24f, .05f),
                    Quaternion.Euler(0f, 85f, 35f));
                Check(socket.IsWithinInsertionZone(item), "高位 (+24cm) 与接近 90° 索引旋转仍应允许插入");

                tenonGo.transform.SetPositionAndRotation(
                    mouth.position + new Vector3(.35f, .05f, 0f),
                    Quaternion.identity);
                Check(!socket.IsWithinInsertionZone(item), "超出水平容差 (35cm) 不得误吸");

                tenonGo.transform.SetPositionAndRotation(
                    mouth.position + Vector3.up * .05f,
                    Quaternion.Euler(75f, 0f, 0f));
                Check(!socket.IsWithinInsertionZone(item), "倾角过大 (75°) 不得误吸");

                // I01: handheld scale override & held owner checks
                item.heldScaleOverride = 0.72f;
                var ownerTransform = root.transform;
                Check(item.Take(), "I01 主榫应可被 Take 抓取");
                item.SetHeldOwner(ownerTransform);
                Check(item.IsHeld && item.HeldOwner == ownerTransform && Mathf.Abs(item.transform.localScale.x - 0.72f) < 0.01f,
                    $"I01 手持应缩放至 0.72 倍并记录 HeldOwner (scale={item.transform.localScale.x:F2})");
                item.Drop();
                item.SetStowedSize();
                Check(!item.IsHeld && item.HeldOwner == null && Mathf.Abs(item.transform.localScale.x - 1.0f) < 0.01f,
                    "I01 放手/归座后应恢复 1.0 倍尺寸并清除 HeldOwner");

                Debug.Log($"WorkshopTenonChecks PASS ({checks} assertions)");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
