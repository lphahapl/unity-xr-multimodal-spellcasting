using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace NarutoVR.LoreBook
{
    /// <summary>
    /// 无头显连接时的桌面联调视角辅助器；若检测到 XR 设备运行则自动停用，不干扰 Quest/PICO 真机姿态。
    /// </summary>
    public sealed class LoreBookLabDesktopRig : MonoBehaviour
    {
        public Transform cameraOffset;
        public Transform headCamera;
        public float desktopEyeHeight = 1.58f;
        public float lookSensitivity = 0.18f;

        private float yawDeg;
        private float pitchDeg = 30f;
        private bool initialized;

        private void Start()
        {
            if (XRSettings.isDeviceActive)
            {
                enabled = false;
                return;
            }
            ApplyDesktopPose();
            initialized = true;
        }

        private void Update()
        {
            if (XRSettings.isDeviceActive)
            {
                enabled = false;
                return;
            }
            if (!initialized)
            {
                ApplyDesktopPose();
                initialized = true;
            }

            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                yawDeg += delta.x * lookSensitivity;
                pitchDeg = Mathf.Clamp(pitchDeg - delta.y * lookSensitivity, -60f, 60f);
                if (headCamera)
                {
                    headCamera.localRotation = Quaternion.Euler(pitchDeg, yawDeg, 0f);
                }
            }
        }

        private void ApplyDesktopPose()
        {
            if (cameraOffset && cameraOffset.localPosition.y < 0.2f)
            {
                cameraOffset.localPosition = new Vector3(0f, desktopEyeHeight, 0f);
            }
            if (headCamera)
            {
                headCamera.localPosition = Vector3.zero;
                headCamera.localRotation = Quaternion.Euler(pitchDeg, yawDeg, 0f);
            }
        }
    }
}
