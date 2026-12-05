using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace NarutoVR.SealCombat.Diagnostics
{
    /// <summary>
    /// Big, crisp World-Space Chinese HUD (~1.8m head-following) for PICO locomotion data collection.
    /// Includes direct right-hand index-ray + pinch button controls (skip / retry / pause / restart)
    /// and a live left-hand aiming ray visualizer without requiring EventSystem/InputModule bloat.
    /// </summary>
    public sealed class LocomotionCaptureHud : MonoBehaviour
    {
        [Header("引用")]
        public LocomotionCaptureSession session;
        public Transform headTransform;
        public Material lineMaterial;

        [Header("显示布局")]
        [Range(1.0f, 3.0f)] public float panelDistance = 1.8f;
        public float panelVerticalOffset = -0.06f;
        public float followSpeed = 5.5f;

        sealed class HudButton
        {
            public RectTransform rect;
            public Image background;
            public Text label;
            public Action onClick;
            public Color normalColor;
            public Color hoverColor;
        }

        RectTransform canvasRect;
        Image phaseBanner;
        Text phaseText;
        Text titleText;
        Text instructionText;
        Text telemetryText;
        Text fileText;
        HudButton[] buttons;
        HudButton hoveredButton;

        LineRenderer leftRayLine;
        LineRenderer rightUiRayLine;
        Transform cursorDot;
        MeshRenderer cursorRenderer;

        bool panelPlaced;
        bool wasRightPinched;
        bool wasControllerSkip;
        bool wasControllerRetry;
        float nextTextUpdate;
        int lastHoveredIndex = -1;

        static readonly Color BgColor = new(0.05f, 0.07f, 0.11f, 0.90f);
        static readonly Color PrepColor = new(0.75f, 0.48f, 0.08f, 0.95f);
        static readonly Color RecordColor = new(0.12f, 0.56f, 0.28f, 0.95f);
        static readonly Color PauseColor = new(0.28f, 0.36f, 0.52f, 0.95f);
        static readonly Color DoneColor = new(0.10f, 0.48f, 0.62f, 0.95f);

        void Start()
        {
            if (!session) session = GetComponent<LocomotionCaptureSession>();
            if (!headTransform && Camera.main) headTransform = Camera.main.transform;
            BuildHud();
            BuildRays();
            SnapToHead();
        }

        void BuildHud()
        {
            Font font = Resources.Load<Font>("Fonts/NotoSansCJKsc-Regular");
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var root = new GameObject("LocomotionCaptureHUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(transform, false);
            canvasRect = root.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(1140f, 780f);
            canvasRect.localScale = Vector3.one * 0.00115f;

            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            var bg = CreatePanel(canvasRect, "Backdrop", new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero, BgColor);

            phaseBanner = CreatePanel(bg.rectTransform, "PhaseBanner", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(18f, -86f), new Vector2(-18f, -16f), PrepColor);
            phaseText = CreateText(phaseBanner.rectTransform, "PhaseText", font, 32, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white,
                Vector2.zero, Vector2.one, new Vector2(12f, 4f), new Vector2(-12f, -4f));

            titleText = CreateText(bg.rectTransform, "TitleText", font, 30, FontStyle.Bold, TextAnchor.MiddleCenter,
                new Color(0.95f, 0.97f, 1f, 1f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -150f), new Vector2(-24f, -92f));

            var instBg = CreatePanel(bg.rectTransform, "InstructionBg", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(22f, -290f), new Vector2(-22f, -156f), new Color(0.10f, 0.14f, 0.22f, 0.92f));
            instructionText = CreateText(instBg.rectTransform, "InstructionText", font, 28, FontStyle.Normal, TextAnchor.MiddleCenter,
                new Color(1f, 0.95f, 0.72f, 1f),
                Vector2.zero, Vector2.one, new Vector2(18f, 10f), new Vector2(-18f, -10f));

            var teleBg = CreatePanel(bg.rectTransform, "TelemetryBg", new Vector2(0f, 0f), new Vector2(1f, 1f),
                new Vector2(22f, 152f), new Vector2(-22f, -298f), new Color(0.03f, 0.05f, 0.08f, 0.92f));
            telemetryText = CreateText(teleBg.rectTransform, "TelemetryText", font, 22, FontStyle.Normal, TextAnchor.UpperLeft,
                new Color(0.84f, 0.94f, 1f, 1f),
                Vector2.zero, Vector2.one, new Vector2(20f, 12f), new Vector2(-20f, -12f));

            fileText = CreateText(bg.rectTransform, "FileText", font, 20, FontStyle.Normal, TextAnchor.MiddleLeft,
                new Color(0.68f, 0.88f, 0.75f, 1f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 96f), new Vector2(-24f, 144f));

            buttons = new[]
            {
                CreateButton(bg.rectTransform, "BtnRetry", font, "重录本试次", 0, 4,
                    new Color(0.24f, 0.30f, 0.42f, 0.95f), new Color(0.36f, 0.48f, 0.68f, 1f),
                    () => session?.RetryCurrentTrial()),
                CreateButton(bg.rectTransform, "BtnSkip", font, "跳过本试次", 1, 4,
                    new Color(0.24f, 0.30f, 0.42f, 0.95f), new Color(0.36f, 0.48f, 0.68f, 1f),
                    () => session?.SkipCurrentTrial()),
                CreateButton(bg.rectTransform, "BtnPause", font, "暂停 / 继续", 2, 4,
                    new Color(0.28f, 0.28f, 0.36f, 0.95f), new Color(0.46f, 0.46f, 0.62f, 1f),
                    () => session?.TogglePause()),
                CreateButton(bg.rectTransform, "BtnRestart", font, "全部重录", 3, 4,
                    new Color(0.38f, 0.22f, 0.22f, 0.95f), new Color(0.62f, 0.32f, 0.32f, 1f),
                    () => session?.RestartAllTrials()),
            };
        }

        void BuildRays()
        {
            Material mat = lineMaterial ? lineMaterial : new Material(Shader.Find("Sprites/Default"));

            leftRayLine = CreateLine("LeftIndexRay", mat, 0.006f, new Color(0.2f, 0.95f, 0.7f, 0.85f));
            rightUiRayLine = CreateLine("RightHudRay", mat, 0.0045f, new Color(0.35f, 0.82f, 1f, 0.85f));

            var dotGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dotGo.name = "HudRayCursor";
            dotGo.transform.SetParent(transform, false);
            dotGo.transform.localScale = Vector3.one * 0.022f;
            Destroy(dotGo.GetComponent<Collider>());
            cursorRenderer = dotGo.GetComponent<MeshRenderer>();
            if (cursorRenderer && lineMaterial) cursorRenderer.sharedMaterial = lineMaterial;
            cursorDot = dotGo.transform;
            cursorDot.gameObject.SetActive(false);
        }

        LineRenderer CreateLine(string name, Material mat, float width, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = width;
            lr.endWidth = width * 0.45f;
            lr.sharedMaterial = mat;
            lr.startColor = color;
            lr.endColor = new Color(color.r, color.g, color.b, 0.2f);
            lr.enabled = false;
            return lr;
        }

        void LateUpdate()
        {
            if (!headTransform && Camera.main) headTransform = Camera.main.transform;
            UpdatePanelPose();
            UpdatePointerAndButtons();
            UpdateRays();
            UpdateText();
        }

        void SnapToHead()
        {
            if (!headTransform || !canvasRect) return;
            Vector3 flatFwd = Vector3.ProjectOnPlane(headTransform.forward, Vector3.up);
            if (flatFwd.sqrMagnitude < 0.01f) flatFwd = Vector3.forward;
            flatFwd.Normalize();
            Vector3 targetPos = headTransform.position + flatFwd * panelDistance + Vector3.up * panelVerticalOffset;
            canvasRect.position = targetPos;
            canvasRect.rotation = Quaternion.LookRotation(targetPos - headTransform.position, Vector3.up);
            panelPlaced = true;
        }

        void UpdatePanelPose()
        {
            if (!headTransform || !canvasRect) return;
            if (!panelPlaced) { SnapToHead(); return; }

            Vector3 flatFwd = Vector3.ProjectOnPlane(headTransform.forward, Vector3.up);
            if (flatFwd.sqrMagnitude < 0.01f) return;
            flatFwd.Normalize();

            Vector3 targetPos = headTransform.position + flatFwd * panelDistance + Vector3.up * panelVerticalOffset;
            Quaternion targetRot = Quaternion.LookRotation(targetPos - headTransform.position, Vector3.up);
            float t = 1f - Mathf.Exp(-followSpeed * Time.unscaledDeltaTime);
            canvasRect.position = Vector3.Lerp(canvasRect.position, targetPos, t);
            canvasRect.rotation = Quaternion.Slerp(canvasRect.rotation, targetRot, t);
        }

        void UpdatePointerAndButtons()
        {
            if (!session || !canvasRect || buttons == null) return;

            var rec = session.LatestRecord;
            bool hasRightRay = session.RightRayValid;
            bool rightPinched = rec != null && rec.right.tracked && rec.right.pinchStrength >= 0.72f;
            bool rightPinchReleaseEdge = rec != null && rec.right.tracked && rec.right.pinchStrength <= 0.45f;
            bool pinchClicked = hasRightRay && rightPinched && !wasRightPinched;
            if (rightPinched) wasRightPinched = true;
            else if (rightPinchReleaseEdge || !hasRightRay) wasRightPinched = false;

            hoveredButton = null;
            int hoveredIdx = -1;
            Vector3 hitWorld = Vector3.zero;
            bool hitsCanvas = false;

            if (hasRightRay)
            {
                var ray = new Ray(session.RightRayOrigin, session.RightRayDirection);
                var plane = new Plane(-canvasRect.forward, canvasRect.position);
                if (plane.Raycast(ray, out float enter) && enter > 0.05f && enter < 5.0f)
                {
                    hitWorld = ray.GetPoint(enter);
                    Vector3 local = canvasRect.InverseTransformPoint(hitWorld);
                    if (canvasRect.rect.Contains(new Vector2(local.x, local.y)))
                    {
                        hitsCanvas = true;
                        for (int i = 0; i < buttons.Length; i++)
                        {
                            Vector2 btnLocal = buttons[i].rect.InverseTransformPoint(hitWorld);
                            if (buttons[i].rect.rect.Contains(btnLocal))
                            {
                                hoveredButton = buttons[i];
                                hoveredIdx = i;
                                break;
                            }
                        }
                    }
                }
            }

            if (hoveredIdx != lastHoveredIndex)
            {
                lastHoveredIndex = hoveredIdx;
                for (int i = 0; i < buttons.Length; i++)
                    buttons[i].background.color = i == hoveredIdx ? buttons[i].hoverColor : buttons[i].normalColor;
            }

            if (rightUiRayLine)
            {
                rightUiRayLine.enabled = hasRightRay && hitsCanvas;
                if (rightUiRayLine.enabled)
                {
                    rightUiRayLine.SetPosition(0, session.RightRayOrigin);
                    rightUiRayLine.SetPosition(1, hitWorld);
                }
            }
            if (cursorDot)
            {
                cursorDot.gameObject.SetActive(hasRightRay && hitsCanvas);
                if (hitsCanvas)
                {
                    cursorDot.position = hitWorld - canvasRect.forward * 0.006f;
                    if (cursorRenderer && cursorRenderer.material)
                        cursorRenderer.material.color = hoveredButton != null ? Color.yellow : Color.cyan;
                }
            }

            if (pinchClicked && hoveredButton != null)
            {
                hoveredButton.background.color = Color.white;
                hoveredButton.onClick?.Invoke();
            }

            // Optional XR controller button fallback (A/B on right controller)
            var rightDev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (rightDev.isValid)
            {
                bool skipBtn = rightDev.TryGetFeatureValue(CommonUsages.primaryButton, out bool p) && p;
                if (skipBtn && !wasControllerSkip) session.SkipCurrentTrial();
                wasControllerSkip = skipBtn;

                bool retryBtn = rightDev.TryGetFeatureValue(CommonUsages.secondaryButton, out bool s) && s;
                if (retryBtn && !wasControllerRetry) session.RetryCurrentTrial();
                wasControllerRetry = retryBtn;
            }
        }

        void UpdateRays()
        {
            if (!leftRayLine || !session) return;
            var rec = session.LatestRecord;
            bool showLeft = session.LeftRayValid && rec != null && rec.left.tracked;
            leftRayLine.enabled = showLeft;
            if (!showLeft) return;

            Color c = rec.navigationActive ? new Color(0.15f, 1f, 0.45f, 0.9f) :
                      rec.navigationReady ? new Color(0.25f, 0.85f, 1f, 0.85f) :
                      new Color(0.65f, 0.70f, 0.78f, 0.5f);
            leftRayLine.startColor = c;
            leftRayLine.endColor = new Color(c.r, c.g, c.b, 0.1f);
            leftRayLine.SetPosition(0, session.LeftRayOrigin);
            leftRayLine.SetPosition(1, session.LeftRayOrigin + session.LeftRayDirection * 1.15f);
        }

        void UpdateText()
        {
            if (!session || Time.unscaledTime < nextTextUpdate) return;
            nextTextUpdate = Time.unscaledTime + 0.08f;

            var trial = session.CurrentTrial;
            var phase = session.Phase;

            if (session.IsPaused)
            {
                phaseBanner.color = PauseColor;
                phaseText.text = $"【已暂停】 剩余 {session.RemainingSeconds:F1}s  （右手指点按钮或按 P 继续）";
            }
            else if (phase == LocomotionCapturePhase.Prep)
            {
                phaseBanner.color = PrepColor;
                phaseText.text = $"【准备倒计时】 {session.RemainingSeconds:F1}s 后开始记录（第 {session.CurrentAttempt} 次）";
            }
            else if (phase == LocomotionCapturePhase.Record)
            {
                phaseBanner.color = RecordColor;
                phaseText.text = $"【● 采集中】 剩余 {session.RemainingSeconds:F1}s  （第 {session.CurrentAttempt} 次）";
            }
            else if (phase == LocomotionCapturePhase.Completed)
            {
                phaseBanner.color = DoneColor;
                phaseText.text = "【采集完成】 全部 8 个试次已保存（可点击「全部重录」重新开始）";
            }
            else
            {
                phaseBanner.color = PauseColor;
                phaseText.text = "【等待启动】";
            }

            if (phase == LocomotionCapturePhase.Completed)
            {
                titleText.text = $"已完成 {session.TotalTrials} / {session.TotalTrials} 试次";
                instructionText.text = "请摘下头显，在电脑上运行 analyze_locomotion_capture.py 拉取并分析阈值。";
            }
            else if (trial != null)
            {
                titleText.text = $"试次 {trial.index} / {session.TotalTrials} · {trial.label} · {trial.title}";
                instructionText.text = trial.instruction;
            }

            var rec = session.LatestRecord;
            if (rec != null)
            {
                var l = rec.left;
                var r = rec.right;
                telemetryText.text =
                    $"移动状态: {rec.locomotionState}   navReady={B(rec.navigationReady)}   navActive={B(rec.navigationActive)}   fist={B(rec.fistPose)}   openStop={B(rec.openStop)}\n" +
                    $"左手: 追踪={B(l.tracked)}  aim={B(l.aimValid)}  指向={B(l.detectorNavPointing || l.detectorPointing)}  握拳={B(l.detectorClosed)}  张手={B(l.detectorOpen || l.detectorReleaseOpen)}  腕低于头={l.wristBelowHead:F2}m\n" +
                    $"左掌法线点积: dotUp={l.palmDotUp:+0.00;-0.00;0.00}   dotFwd={l.palmDotHeadForward:+0.00;-0.00;0.00}   捏合={l.pinchStrength:F2}   [{l.detectorDetail}]\n" +
                    $"左 Curl [食/中/无/小]: {Fmt4(l.curl, l.curlValid)}\n" +
                    $"左 Flex [食/中/无/小]: {Fmt4(l.flexion, l.flexionValid)}\n" +
                    $"右手: 追踪={B(r.tracked)}  张手={B(r.detectorOpen)}  握拳={B(r.detectorClosed)}  dotUp={r.palmDotUp:+0.00;-0.00;0.00}  捏合={r.pinchStrength:F2}  Curl: {Fmt4(r.curl, r.curlValid)}";
            }
            else
            {
                telemetryText.text = "等待 XR Hands 数据…";
            }

            string err = string.IsNullOrEmpty(session.LoggerError) ? "" : $"  [写入错误: {session.LoggerError}]";
            fileText.text = $"已记录帧数: {session.RecordedFrames} 帧 ({session.MeasuredHz:F1} Hz)  |  保存路径: {session.SavedRelativePath}{err}";
        }

        static string B(bool v) => v ? "是" : "否";

        static string Fmt4(float[] vals, bool[] valid)
        {
            if (vals == null || valid == null || vals.Length < 4 || valid.Length < 4) return "- / - / - / -";
            return $"{F(vals[0], valid[0])} / {F(vals[1], valid[1])} / {F(vals[2], valid[2])} / {F(vals[3], valid[3])}";
        }

        static string F(float v, bool ok) => ok ? $"{v:F0}°" : "--";

        static Image CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        static Text CreateText(Transform parent, string name, Font font, int size, FontStyle style, TextAnchor align,
            Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            var t = go.GetComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.fontStyle = style;
            t.alignment = align;
            t.color = color;
            t.raycastTarget = false;
            return t;
        }

        static HudButton CreateButton(Transform parent, string name, Font font, string title, int slot, int total,
            Color normalColor, Color hoverColor, Action onClick)
        {
            float pad = 22f;
            float span = 1f / total;
            var img = CreatePanel(parent, name,
                new Vector2(slot * span, 0f), new Vector2((slot + 1) * span, 0f),
                new Vector2(slot == 0 ? pad : 8f, 18f),
                new Vector2(slot == total - 1 ? -pad : -8f, 84f),
                normalColor);
            var txt = CreateText(img.rectTransform, "Label", font, 24, FontStyle.Bold, TextAnchor.MiddleCenter,
                Color.white, Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-8f, -4f));
            txt.text = title;
            return new HudButton
            {
                rect = img.rectTransform,
                background = img,
                label = txt,
                onClick = onClick,
                normalColor = normalColor,
                hoverColor = hoverColor
            };
        }
    }
}
