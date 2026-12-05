using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.Diagnostics
{
    /// <summary>仅实验开启时显示的轻量提示；不创建事件系统、射线或可交互按钮。</summary>
    public sealed class ExperimentCue : MonoBehaviour
    {
        Text label;
        Transform panel;
        Camera viewer;
        float nextText;
        void Start()
        {
            var root = new GameObject("实验计时提示（无交互）", typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(transform, false);
            panel = root.transform;
            var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
            var rect = root.GetComponent<RectTransform>(); rect.sizeDelta = new Vector2(640, 100);
            rect.localScale = Vector3.one * .00065f;
            var text = new GameObject("测试步骤", typeof(RectTransform), typeof(Text)); text.transform.SetParent(panel, false);
            label = text.GetComponent<Text>(); label.font = Resources.Load<Font>("Fonts/NotoSansCJKsc-Regular");
            if (!label.font) label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 24; label.alignment = TextAnchor.MiddleCenter; label.color = Color.white;
            label.raycastTarget = false;
            label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        }
        void LateUpdate()
        {
            var owner = ExperimentObserver.Active;
            if (!label || !owner) return;
            if (!viewer) viewer = Camera.main;
            if (viewer)
            {
                panel.position = viewer.transform.TransformPoint(new Vector3(0, -.19f, .85f));
                panel.rotation = viewer.transform.rotation;
            }
            if (Time.unscaledTime < nextText) return;
            nextText = Time.unscaledTime + .2f;
            label.text = owner.Prompt + "\n试次 " + owner.TrialNumber + " · " + owner.Status;
        }
    }
}
