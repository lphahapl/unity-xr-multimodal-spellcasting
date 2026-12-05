using System;
using System.Collections;
using System.IO;
using NarutoVR.LoreBook;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NarutoVR.Editor
{
    [InitializeOnLoad]
    public static class LoreBookChecks
    {
        private const string SessionKey = "NarutoVR.LoreBookChecks";
        private const string ExitKey = "NarutoVR.LoreBookChecks.Exit";
        private const string ReportPath = "Logs/lorebook-checks.txt";
        private const string PreviewDir = "Logs/LoreBookLabPreviews";

        private static readonly string[] ForbiddenLoreTerms =
        {
            "电路", "通电", "断电", "漏电", "电缆", "神识", "意识寄存", "魂灵"
        };

        private static IEnumerator steps;
        private static double deadline;
        private static int lastFrame;

        static LoreBookChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(SessionKey, false)) return;

                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    deadline = EditorApplication.timeSinceStartup + 60.0;
                    steps = RunPlayChecks();
                    EditorApplication.update += Tick;
                }
                else if (state == PlayModeStateChange.EnteredEditMode)
                {
                    int code = SessionState.GetInt(ExitKey, 1);
                    SessionState.EraseBool(SessionKey);
                    SessionState.EraseInt(ExitKey);
                    if (Application.isBatchMode)
                    {
                        EditorApplication.Exit(code);
                    }
                }
            };
        }

        [MenuItem("Tools/NarutoVR/LoreBook/Run LoreBook Checks")]
        public static void RunMenu()
        {
            StartChecks();
        }

        public static void RunBatch()
        {
            LoreBookLabBuilder.BuildAll();
            StartChecks();
        }

        private static void StartChecks()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException("请先退出 Play 模式再执行 LoreBookChecks。");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            Directory.CreateDirectory(PreviewDir);

            EditorSceneManager.OpenScene(LoreBookLabBuilder.ScenePath);
            SessionState.SetBool(SessionKey, true);
            SessionState.SetInt(ExitKey, 1);
            File.WriteAllText(ReportPath, DateTimeOffset.Now.ToString("o") + "\n");
            EditorApplication.EnterPlaymode();
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;

            try
            {
                if (EditorApplication.timeSinceStartup > deadline)
                {
                    throw new TimeoutException("LoreBookChecks 超过 60s 时限。");
                }
                if (steps != null && steps.MoveNext()) return;

                File.AppendAllText(ReportPath, "PASS END\n");
                SessionState.SetInt(ExitKey, 0);
            }
            catch (Exception ex)
            {
                File.AppendAllText(ReportPath, "FAIL " + ex + "\n");
                Debug.LogException(ex);
                SessionState.SetInt(ExitKey, 1);
            }

            EditorApplication.update -= Tick;
            EditorApplication.ExitPlaymode();
        }

        private static void Check(bool cond, string message)
        {
            if (!cond) throw new InvalidOperationException("断言失败：" + message);
            File.AppendAllText(ReportPath, "PASS " + message + "\n");
        }

        private static IEnumerator RunPlayChecks()
        {
            yield return null;
            yield return null;

            var session = Object.FindFirstObjectByType<LoreBookReadingSession>();
            var book = Object.FindFirstObjectByType<LoreBookController>();
            var bridge = Object.FindFirstObjectByType<LoreBookHandInputBridge>();
            var recorder = Object.FindFirstObjectByType<LoreBookGestureRecorder>();
            var cam = Camera.main;

            Check(session && book && bridge && recorder && cam, "独立场景 LoreBookLab 核心组件与主相机均就绪");
            Check(book.bookData != null && book.bookData.pages.Count == 16 && book.TotalSheetCount == 8,
                "书文本 SO 含 16 逻辑页（8 张物理纸页）");
            Check(book.LeftSheetCount == 1 && book.RightSheetCount == 7 && Mathf.Approximately(book.PageThickness, 0.003f),
                "初始左 1 张 / 右 7 张，单张厚度 0.003m");

            // 1. 世界观词汇校验
            bool cleanLore = true;
            foreach (var p in book.bookData.pages)
            {
                string combined = (p.chapterTag ?? "") + (p.pageTitle ?? "") + (p.bodyText ?? "") + (p.footnote ?? "");
                foreach (var bad in ForbiddenLoreTerms)
                {
                    if (combined.Contains(bad, StringComparison.Ordinal))
                    {
                        cleanLore = false;
                        throw new InvalidOperationException($"世界观违禁词 '{bad}' 出现在：{p.pageTitle}");
                    }
                }
            }
            Check(cleanLore, "典籍文本严格遵循 V2.0 秦汉墨工重工业设定，零违禁词");

            // 2. 验证左右叠实际几何厚度差与页纹理真实文字栅格化
            Check(book.RightStackTopY > book.LeftStackTopY + 5 * book.PageThickness * 0.9f,
                "右半部分物理书叠明显厚于左半部分");
            VerifyDistinctPagesRendered(book, "初始对开页（第 2 / 第 3 页）");

            Transform head = session.headTransformOverride ? session.headTransformOverride : cam.transform;
            Transform bt = book.transform;
            LoreBookGestureConfigSO cfg = book.ActiveConfig;
            float r = book.PageWidth * 0.75f;

            void InjectHandRay(Vector3 localTarget, bool pressed, float pinchDist = 0.015f)
            {
                Vector3 worldTarget = bt.TransformPoint(localTarget);
                Vector3 rayOrigin = worldTarget - head.forward * 0.35f + head.up * 0.14f;
                Vector3 rayDir = (worldTarget - rayOrigin).normalized;
                var obs = new PlayerHandObservation
                {
                    rightValid = true,
                    rayValid = true,
                    rayOrigin = rayOrigin,
                    rayDirection = rayDir,
                    raySource = "测试模拟手射线",
                    pinchValid = true,
                    pinchDistance = pressed ? pinchDist : 0.065f,
                    pinchSource = "测试拇食指距",
                    tipUnavailable = true,
                    headPosition = head.position,
                    headForward = head.forward
                };
                bridge.SetTestOverride(default, obs);
            }

            // 2B. 验证无需点击“拿近看”，在经案原地即可直接抓页翻书与随目倾角
            float lecternHorizDist = Vector3.Distance(
                new Vector3(head.position.x, 0f, head.position.z),
                new Vector3(bt.position.x, 0f, bt.position.z));
            Check(lecternHorizDist <= 0.70f, $"经案水平距离已拉近（实测 {lecternHorizDist:F3} m <= 0.70 m）");

            head.rotation = Quaternion.Euler(4f, 0f, 0f);
            for (int i = 0; i < 35; i++) session.StepSession(0.03f);
            float levelTilt = session.CurrentBookPitchTiltDeg;
            head.rotation = Quaternion.Euler(52f, 0f, 0f);
            for (int i = 0; i < 35; i++) session.StepSession(0.03f);
            float steepTilt = session.CurrentBookPitchTiltDeg;
            Check(levelTilt > steepTilt + 5f && steepTilt >= cfg.minBookPitchTiltDeg - 0.1f && levelTilt <= cfg.maxBookPitchTiltDeg + 0.1f,
                $"经案直读随目光角度变化并受限于 [{cfg.minBookPitchTiltDeg:F0}°, {cfg.maxBookPitchTiltDeg:F0}°]（平视 {levelTilt:F1}° -> 俯视 {steepTilt:F1}°）");

            head.LookAt(bt.position + Vector3.up * 0.02f);
            for (int i = 0; i < 10; i++) session.StepSession(0.03f);
            float lecternY = book.RightStackTopY + 0.01f;
            InjectHandRay(new Vector3(r, lecternY, 0f), false);
            for (int i = 0; i < 4; i++) session.StepSession(0.02f);
            InjectHandRay(new Vector3(r, lecternY, 0f), true);
            for (int i = 0; i < 5; i++) session.StepSession(0.02f);
            for (int i = 0; i < 24; i++)
            {
                float targetX = Mathf.Lerp(r, -r * 0.50f, (i + 1) / 24f);
                InjectHandRay(new Vector3(targetX, lecternY, 0f), true);
                session.StepSession(0.02f);
                book.StepPhysics(0.02f);
            }
            InjectHandRay(new Vector3(-r * 0.50f, lecternY, 0f), false);
            for (int i = 0; i < 55 && book.IsTurning; i++)
            {
                session.StepSession(0.02f);
                book.StepPhysics(0.02f);
            }
            Check(!book.IsTurning && book.LeftSheetCount == 2 && book.RightSheetCount == 6 &&
                  session.State != LoreBookReadingState.ReadingAttached &&
                  (!session.playerRootOverride || !bt.IsChildOf(session.playerRootOverride)),
                "玩家不拿起书本（未调用拿近看）也可在经案原地直接翻页（左 2 / 右 6）");

            // 原地向左回翻恢复至左 1 / 右 7
            float lecternLeftY = book.LeftStackTopY + 0.01f;
            InjectHandRay(new Vector3(-r, lecternLeftY, 0f), false);
            for (int i = 0; i < 4; i++) session.StepSession(0.02f);
            InjectHandRay(new Vector3(-r, lecternLeftY, 0f), true);
            for (int i = 0; i < 5; i++) session.StepSession(0.02f);
            for (int i = 0; i < 24; i++)
            {
                float targetX = Mathf.Lerp(-r, r * 0.50f, (i + 1) / 24f);
                InjectHandRay(new Vector3(targetX, lecternLeftY, 0f), true);
                session.StepSession(0.02f);
                book.StepPhysics(0.02f);
            }
            InjectHandRay(new Vector3(r * 0.50f, lecternLeftY, 0f), false);
            for (int i = 0; i < 55 && book.IsTurning; i++)
            {
                session.StepSession(0.02f);
                book.StepPhysics(0.02f);
            }
            Check(!book.IsTurning && book.LeftSheetCount == 1 && book.RightSheetCount == 7,
                "经案原地反向回翻恢复左 1 / 右 7");
            bridge.ClearTestOverride();

            // 3. 验证凝视超时弹出可选“拿近看”按键（< N 秒不弹，>= N 秒自动弹出）
            head.LookAt(head.position + Vector3.left * 2f);
            session.ForceSetGazeSeconds(0f);
            for (int i = 0; i < 10; i++) session.StepSession(0.05f);
            Check(session.State == LoreBookReadingState.OnLectern, "视线偏离时不触发拿近看按钮");

            head.LookAt(bt.position + Vector3.up * 0.02f);
            for (int i = 0; i < 12; i++) session.StepSession(0.05f); // 0.60s < 1.5s
            Check(session.State == LoreBookReadingState.OnLectern, "凝视未满 N 秒（0.6s < 1.5s）时不提前弹出拿近看");

            for (int i = 0; i < 24; i++) session.StepSession(0.05f); // +1.2s -> 1.8s >= 1.5s
            Check(session.State == LoreBookReadingState.GazePromptVisible, "凝视超过 N 秒（>= 1.5s）后自动弹出可选「拿近看」按钮");

            yield return new WaitForEndOfFrame();
            CaptureShot(cam, "01_lectern_gaze_popup.png");

            // 4. 可选点击“拿近看”：拉近距离并将书挂载为玩家子物体，且验证最大/最小随目角度限位
            session.EnterReadingMode();
            for (int i = 0; i < 35; i++) session.StepSession(0.02f);
            Check(session.State == LoreBookReadingState.ReadingAttached, "完成拉近过渡并进入 ReadingAttached 状态");
            Check(session.playerRootOverride && bt.IsChildOf(session.playerRootOverride),
                "可选拿起后，书本已挂载为玩家（PlayerRig）的子物体");
            float horizReadDist = Vector3.Distance(
                new Vector3(head.position.x, 0f, head.position.z),
                new Vector3(bt.position.x, 0f, bt.position.z));
            float readDist = Vector3.Distance(head.position, bt.position);
            Check(horizReadDist >= 0.32f && horizReadDist <= 0.48f && readDist >= 0.34f && readDist <= 0.54f,
                $"手持阅读水平距与视距更近且舒适（水平={horizReadDist:F3} m，三维={readDist:F3} m）");

            // 随目角度边界测试：抬头（夹紧至 max） -> 平缓俯视（中间角） -> 大幅俯视（夹紧至 min）
            head.rotation = Quaternion.Euler(-20f, 0f, 0f);
            for (int i = 0; i < 45; i++) session.StepSession(0.03f);
            Check(Mathf.Abs(session.CurrentBookPitchTiltDeg - cfg.maxBookPitchTiltDeg) < 1.5f,
                $"抬头目光使书本立起并受限于最大角 {cfg.maxBookPitchTiltDeg:F1}°（实测 {session.CurrentBookPitchTiltDeg:F1}°）");

            head.rotation = Quaternion.Euler(35f, 0f, 0f);
            for (int i = 0; i < 45; i++) session.StepSession(0.03f);
            Check(session.CurrentBookPitchTiltDeg > cfg.minBookPitchTiltDeg + 5f &&
                  session.CurrentBookPitchTiltDeg < cfg.maxBookPitchTiltDeg - 5f,
                $"正常俯视目光呈现居中舒适倾角（实测 {session.CurrentBookPitchTiltDeg:F1}°）");

            head.rotation = Quaternion.Euler(80f, 0f, 0f);
            for (int i = 0; i < 45; i++) session.StepSession(0.03f);
            Check(Mathf.Abs(session.CurrentBookPitchTiltDeg - cfg.minBookPitchTiltDeg) < 1.5f,
                $"大幅低头目光使书本放平并受限于最小角 {cfg.minBookPitchTiltDeg:F1}°（实测 {session.CurrentBookPitchTiltDeg:F1}°）");

            // 恢复自然阅读视角再截图与进行翻页物理检查
            head.rotation = Quaternion.Euler(22f, 0f, 0f);
            for (int i = 0; i < 45; i++) session.StepSession(0.03f);

            // 开启采样以验证后续手势采集链路
            recorder.StartRecording(book.ActiveConfig);
            Check(recorder.IsRecording, "已开启翻页手势采样记录");

            yield return new WaitForEndOfFrame();
            CaptureShot(cam, "02_player_attached_open.png");

            // 5. 检查左右独立抓取器与第一张吸附位
            Check(book.LeftGrabber != null && book.RightGrabber != null &&
                  book.LeftGrabber.firstSheetSnapAnchor != null && book.RightGrabber.firstSheetSnapAnchor != null,
                "左右半区均挂有独立抓页器与首张吸附位");

            // 6. 物理规则测试 A：从右往左抓页至 ~62°（<= 90°），检验页片弯曲 + 未激活吸附 + 突然松手自然回落
            float y = book.RightStackTopY + 0.01f;

            // 先开放捏合定位到右侧书页
            InjectHandRay(new Vector3(r, y, 0f), false);
            for (int i = 0; i < 4; i++) session.StepSession(0.02f);

            // 捏合起手（需要 >= pinchEngageConfirmFrames）
            InjectHandRay(new Vector3(r, y, 0f), true);
            for (int i = 0; i < 5; i++) session.StepSession(0.02f);
            Check(session.IsGrabbingPage && book.IsTurning && book.ActiveTurnSide == LoreBookSide.Right,
                "右手远射线在右半区成功抓起右侧顶页");

            // 拖至 ~62°（acos(0.47) ≈ 62° <= 90°）
            for (int i = 0; i < 16; i++)
            {
                float targetX = Mathf.Lerp(r, r * 0.47f, (i + 1) / 16f);
                InjectHandRay(new Vector3(targetX, y, 0f), true);
                session.StepSession(0.02f);
                book.StepPhysics(0.02f);
            }

            Check(book.CurrentTurnAngleDeg > 40f && book.CurrentTurnAngleDeg <= 90f,
                $"页片处于未过半区圆心角（实测 {book.CurrentTurnAngleDeg:F1}° <= 90°）");
            Check(!book.IsSnapArmed, "圆心角 <= 90° 时绝不提前激活对侧吸附");
            Check(book.TurningSheetMesh.MaxLocalY > book.RightStackTopY + 0.03f,
                $"翻动页呈物理拱起弯曲（MaxLocalY={book.TurningSheetMesh.MaxLocalY:F3}）");

            yield return new WaitForEndOfFrame();
            CaptureShot(cam, "03_mid_turn_65deg_bend.png");

            // 突然松手！检验自然回落
            InjectHandRay(new Vector3(r * 0.47f, y, 0f), false);
            for (int i = 0; i < 12; i++)
            {
                session.StepSession(0.02f);
                book.StepPhysics(0.02f);
            }
            Check(book.TurnPhase == LoreBookTurnPhase.SettlingBack || book.TurnPhase == LoreBookTurnPhase.Idle,
                "未过 90° 突然松手触发自然回落，而非向前吸附");

            for (int i = 0; i < 50 && book.IsTurning; i++)
            {
                session.StepSession(0.02f);
                book.StepPhysics(0.02f);
            }
            Check(!book.IsTurning && book.LeftSheetCount == 1 && book.RightSheetCount == 7,
                "自然回落完成后页数与书叠厚度保持不变（左 1 / 右 7）");

            // 7. 物理规则测试 B：再抓起右页拖过 90°（~120°），激活吸附，松手后自然吸附完成翻页
            float rightThicknessBefore = book.RightStackTopY;
            float leftThicknessBefore = book.LeftStackTopY;

            InjectHandRay(new Vector3(r, y, 0f), false);
            for (int i = 0; i < 4; i++) session.StepSession(0.02f);
            InjectHandRay(new Vector3(r, y, 0f), true);
            for (int i = 0; i < 5; i++) session.StepSession(0.02f);

            // 扫过中脊到左侧 -r * 0.50f -> acos(-0.5) = 120°
            for (int i = 0; i < 24; i++)
            {
                float targetX = Mathf.Lerp(r, -r * 0.50f, (i + 1) / 24f);
                InjectHandRay(new Vector3(targetX, y, 0f), true);
                session.StepSession(0.02f);
                book.StepPhysics(0.02f);
            }

            Check(book.CurrentTurnAngleDeg > 90f && book.IsSnapArmed,
                $"圆心角越过 90°（实测 {book.CurrentTurnAngleDeg:F1}°）后成功激活对侧首张吸附");

            yield return new WaitForEndOfFrame();
            CaptureShot(cam, "04_past_90_120deg_snap_armed.png");

            // 松手完成吸附落页
            InjectHandRay(new Vector3(-r * 0.50f, y, 0f), false);
            for (int i = 0; i < 55 && book.IsTurning; i++)
            {
                session.StepSession(0.02f);
                book.StepPhysics(0.02f);
            }
            Check(!book.IsTurning && book.LeftSheetCount == 2 && book.RightSheetCount == 6,
                "过 90° 松手后完成吸附翻页：左叠增至 2 张、右叠减至 6 张");
            Check(Mathf.Abs((book.LeftStackTopY - leftThicknessBefore) - book.PageThickness) < 0.0005f &&
                  Mathf.Abs((rightThicknessBefore - book.RightStackTopY) - book.PageThickness) < 0.0005f,
                "左半厚度精确增加 1 张、右半厚度精确减少 1 张");

            // 8. 物理规则测试 C：左半部分抓取器往右回翻（> 90°）
            float leftY = book.LeftStackTopY + 0.01f;
            InjectHandRay(new Vector3(-r, leftY, 0f), false);
            for (int i = 0; i < 4; i++) session.StepSession(0.02f);
            InjectHandRay(new Vector3(-r, leftY, 0f), true);
            for (int i = 0; i < 5; i++) session.StepSession(0.02f);
            Check(session.IsGrabbingPage && book.ActiveTurnSide == LoreBookSide.Left,
                "左半部分远取抓页器成功抓起左侧顶页");

            for (int i = 0; i < 24; i++)
            {
                float targetX = Mathf.Lerp(-r, r * 0.45f, (i + 1) / 24f);
                InjectHandRay(new Vector3(targetX, leftY, 0f), true);
                session.StepSession(0.02f);
                book.StepPhysics(0.02f);
            }
            Check(book.IsSnapArmed, "左往右回翻越过 90° 激活右侧首张吸附");

            InjectHandRay(new Vector3(r * 0.45f, leftY, 0f), false);
            for (int i = 0; i < 55 && book.IsTurning; i++)
            {
                session.StepSession(0.02f);
                book.StepPhysics(0.02f);
            }
            Check(!book.IsTurning && book.LeftSheetCount == 1 && book.RightSheetCount == 7,
                "左往右回翻完成后恢复左 1 / 右 7");
            VerifyDistinctPagesRendered(book, "翻页往返后对开页");

            // 9. 点击翻页默认关闭、切换开启后可用
            bridge.ClearTestOverride();
            Check(!book.TryTapTurn(LoreBookSide.Right), "默认配置下点击翻页回退保持关闭，确保优先验证真实物理翻页");
            cfg.enableTapToTurnFallback = true;
            Check(book.TryTapTurn(LoreBookSide.Right), "开启回退开关后可触发点击翻页");
            for (int i = 0; i < 55 && book.IsTurning; i++) book.StepPhysics(0.02f);
            Check(!book.IsTurning && book.LeftSheetCount == 2 && book.RightSheetCount == 6,
                "点击翻页回退顺滑走完弯曲落页流程（左 2 / 右 6）");
            cfg.enableTapToTurnFallback = false;

            // 10. 停止并检查手势采样 JSON 输出 + 放回经案
            string telemetryPath = recorder.StopAndSave();
            Check(!string.IsNullOrEmpty(telemetryPath) && File.Exists(telemetryPath) && recorder.SampleCount > 0,
                $"手势采样 JSON 已落盘（{recorder.SampleCount} 帧）：{telemetryPath}");

            session.ReturnToLectern();
            for (int i = 0; i < 35; i++) session.StepSession(0.02f);
            Check(session.State == LoreBookReadingState.OnLectern && !book.transform.IsChildOf(session.playerRootOverride),
                "放回经案后脱离玩家父节点并还原经案位姿");
        }

        private static void VerifyDistinctPagesRendered(LoreBookController book, string stageLabel)
        {
            var leftTex = book.LeftPageTexture as Texture2D;
            var rightTex = book.RightPageTexture as Texture2D;
            Check(leftTex != null && rightTex != null && leftTex != rightTex,
                $"{stageLabel}：左右页拥有独立 Texture2D 实例");

            Color32[] lp = leftTex.GetPixels32();
            Color32[] rp = rightTex.GetPixels32();
            Check(lp.Length == rp.Length && lp.Length > 0, $"{stageLabel}：页面纹理像素尺寸完整");

            int leftInk = 0, leftPaper = 0, rightInk = 0, rightPaper = 0, diffPixels = 0;
            for (int i = 0; i < lp.Length; i += 4)
            {
                float ll = (lp[i].r + lp[i].g + lp[i].b) / (3f * 255f);
                float rl = (rp[i].r + rp[i].g + rp[i].b) / (3f * 255f);
                if (ll < 0.35f) leftInk++;
                if (ll > 0.65f) leftPaper++;
                if (rl < 0.35f) rightInk++;
                if (rl > 0.65f) rightPaper++;
                if (Mathf.Abs(lp[i].r - rp[i].r) + Mathf.Abs(lp[i].g - rp[i].g) + Mathf.Abs(lp[i].b - rp[i].b) > 24)
                {
                    diffPixels++;
                }
            }

            float diffRatio = (float)diffPixels / (lp.Length / 4);
            Check(leftPaper > 100 && rightPaper > 100 && leftInk > 50 && rightInk > 50,
                $"{stageLabel}：左右页均真实栅格化暖纸与墨字像素（左墨={leftInk}，右墨={rightInk}）");
            Check(diffRatio > 0.008f,
                $"{stageLabel}：左右两页图像内容互不相同（差异像素占比 {diffRatio:P2}）");
        }

        private static void CaptureShot(Camera cam, string fileName)
        {
            if (!cam) return;
            const int w = 1280;
            const int h = 720;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            RenderTexture prevCamRt = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;

            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                byte[] png = tex.EncodeToPNG();
                File.WriteAllBytes(Path.Combine(PreviewDir, fileName), png);
            }
            finally
            {
                cam.targetTexture = prevCamRt;
                RenderTexture.active = prevActive;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }
        }
    }
}
