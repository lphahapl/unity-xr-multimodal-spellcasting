#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Events;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealCombat.TimeScale;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>
    /// 第二章首领【太仪·负衡偶】考场机制战全流程实景录制器：
    /// 只读打开 Assets/Scene/Chapter02_SuspendedPath_V3Whitebox.unity（绝不保存或篡改关卡），
    /// 驱动真实现场 Boss、V4 的 13 态骨骼动画、SweepWave/MechanismOrb 真实射弹、举盾格挡与弹反、
    /// 三枚高悬砝码断链坠落/隔空微缩/配重台归位、30% 大衡瘫痪、0.1x 时停与【封印符】一击封印，
    /// 输出 1280x720 PNG 帧序列与逐帧遥测 JSONL 供 FFmpeg 合成 MP4 演示录像。
    /// </summary>
    public static class TaiyiBossShowcaseRecorder
    {
        const string TargetScenePath = "Assets/Scene/Chapter02_SuspendedPath_V3Whitebox.unity";
        const string ReviewScenePath = "Assets/Scene/TaiyiFuhengOu_AnimationReview.unity";
        static string ArtifactScratchDir => Path.Combine(Path.GetDirectoryName(Application.dataPath), "Library", "TaiyiV4Showcase");

        static string NewCaptureDirectory(string name)
        {
            string id = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string folder = Path.Combine(ArtifactScratchDir, $"{name}-{id}-{Guid.NewGuid().ToString("N").Substring(0, 8)}");
            Directory.CreateDirectory(folder);
            return folder;
        }

        const int Width = 1280;
        const int Height = 720;
        const float Fps = 30f;
        const int MaxFrames = 4000;

        sealed class ShowcasePlayerProxy : CombatDamageReceiver
        {
            public bool parryActive;
            public int damageCount;
            public int parryCount;
            public float totalDamage;

            public override Vector3 HitPosition => transform.position + Vector3.up * 1.45f;
            public override bool CanReceiveDamage => true;
            public override bool HasFireCoreParry => parryActive;
            public override void PresentFireCoreParry() => parryCount++;
            public override bool TryReceiveDamage(EnemyAttackHit hit)
            {
                damageCount++;
                totalDamage += hit.Damage;
                return true;
            }
            public void RegisterInEditMode() => OnEnable();
            public void UnregisterInEditMode() => OnDestroy();
        }

        sealed class EditModeSkinnedRenderGuard : IDisposable
        {
            readonly SkinnedMeshRenderer _skin;
            readonly bool _prevForceRecalc;
            readonly bool _prevUpdateWhenOffscreen;

            public EditModeSkinnedRenderGuard(SkinnedMeshRenderer skin)
            {
                _skin = skin;
                if (!_skin) return;
                _prevForceRecalc = _skin.forceMatrixRecalculationPerRender;
                _prevUpdateWhenOffscreen = _skin.updateWhenOffscreen;
                _skin.forceMatrixRecalculationPerRender = true;
                _skin.updateWhenOffscreen = true;
            }

            public void Dispose()
            {
                if (!_skin) return;
                _skin.forceMatrixRecalculationPerRender = _prevForceRecalc;
                _skin.updateWhenOffscreen = _prevUpdateWhenOffscreen;
            }
        }

        [MenuItem("Tools/NarutoVR/Boss/录制太仪负衡偶实战演示帧")]
        public static void RecordInteractive() => RecordCore();

        public static void RecordOldBaselineBatch()
        {
            try
            {
                RecordOldBaselineCore();
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[TaiyiBossShowcaseRecorder] RecordOldBaselineBatch FAILED: " + ex);
                EditorApplication.Exit(1);
            }
        }

        static void RecordOldBaselineCore()
        {
            string oldDir = NewCaptureDirectory("old_baseline_frames");

            Scene scene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) throw new InvalidOperationException("Cannot open " + TargetScenePath);

            var arena = UnityEngine.Object.FindFirstObjectByType<TaiyiBossArenaController>();
            if (!arena || !arena.boss) throw new InvalidOperationException("Missing boss in " + TargetScenePath);
            TaiyiBossController boss = arena.boss;
            Transform arenaRoot = GameObject.Find("漏斗上口_考场坐标轴")?.transform ?? arena.transform;

            foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (c) c.gameObject.SetActive(false);

            arena.BindReferences();
            arena.ResetArena();
            var anim = boss.animator;
            var mechRig = boss.mechanismRig;
            anim.enabled = true;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.speed = 1f;
            anim.Rebind();
            anim.Update(0f);
            var skin = boss.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
            using var skinGuard = new EditModeSkinnedRenderGuard(skin);

            var camGo = new GameObject("TempOldBaselineCam");
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = 46f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 450f;
            var rt = new RenderTexture(960, 720, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(960, 720, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            QualitySettings.lodBias = 12f;

            cam.transform.position = arenaRoot.TransformPoint(new Vector3(-3.6f, 3.0f, -5.2f));
            cam.transform.LookAt(arenaRoot.TransformPoint(new Vector3(-10.5f, 2.35f, 0f)), Vector3.up);

            const float dt = 1f / 30f;
            var rows = new List<string>(640);
            int idx = 0;

            void StepAndSave(string actLabel, float seconds)
            {
                int n = Mathf.RoundToInt(seconds * 30f);
                for (int i = 0; i < n; i++)
                {
                    anim.Update(dt);
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 960, 720), 0, 0);
                    tex.Apply();
                    File.WriteAllBytes(Path.Combine(oldDir, $"old_{idx:D4}.png"), tex.EncodeToPNG());
                    RenderTexture.active = null;
                    rows.Add($"{{\"frame\":{idx},\"act\":\"{EscapeJson(actLabel)}\"}}");
                    idx++;
                }
            }

            // Clip A: Idle (2.0s)
            StepAndSave("待机 (Idle)", 2.0f);

            // Clip B: SlamAttack (2.6s)
            anim.SetTrigger("Attack1");
            StepAndSave("重砸攻击 (SlamAttack)", 2.6f);

            // Clip C: SweepAttack (2.7s)
            anim.SetTrigger("Attack2");
            StepAndSave("横扫攻击 (SweepAttack)", 2.7f);

            // Clip D: Charge (1.5s) -> Shoot (2.5s)
            anim.SetTrigger("Attack3");
            StepAndSave("蓄力充能 (Charge)", 1.5f);
            anim.SetTrigger("Attack4");
            StepAndSave("机巧发射 (Shoot)", 2.5f);

            // Clip E: Stunned 4.0s (reproduces old loop-snap stand-up bug)
            anim.SetBool("Stunned", true);
            StepAndSave("破衡失衡 (Stunned · 4.0s)", 4.0f);
            anim.SetBool("Stunned", false);
            StepAndSave("失衡恢复 -> Idle", 0.8f);

            // Clip F: KneelParalyzed (2.2s) -> Death (2.6s)
            anim.SetBool("Paralyzed", true);
            StepAndSave("大衡跪地瘫痪 (Paralyzed)", 2.2f);
            anim.SetBool("Dead", true);
            StepAndSave("封印倒地 (Death)", 2.6f);

            File.WriteAllLines(Path.Combine(oldDir, "old_telemetry.jsonl"), rows, new UTF8Encoding(false));
            Debug.Log($"[TaiyiBossShowcaseRecorder] OLD BASELINE captured {idx} frames -> {oldDir}");
            rt.Release();
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        [MenuItem("Tools/NarutoVR/Boss/录制重构后全部4套30fps验收帧")]
        public static void RecordAllNewShowcaseBatch()
        {
            try
            {
                RecordFrontReviewClipsCore();
                RecordSide45NewCore();
                RecordCore();
                Debug.Log("[TaiyiBossShowcaseRecorder] ALL NEW SHOWCASE PASSES COMPLETE (Front + Side45 + PlayerBattle30fps)");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[TaiyiBossShowcaseRecorder] RecordAllNewShowcaseBatch FAILED: " + ex);
                EditorApplication.Exit(1);
            }
        }

        static void RecordFrontReviewClipsCore()
        {
            string outDir = NewCaptureDirectory("new_front_frames");

            Scene scene = EditorSceneManager.OpenScene(ReviewScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) throw new InvalidOperationException("Cannot open " + ReviewScenePath);

            var reviewer = UnityEngine.Object.FindFirstObjectByType<TaiyiAnimationReviewer>();
            if (!reviewer) throw new InvalidOperationException("Missing TaiyiAnimationReviewer in " + ReviewScenePath);

            var anim = reviewer.GetComponent<Animator>();
            var mechRig = reviewer.GetComponent<TaiyiBalanceMechanismRig>();
            if (!anim) throw new InvalidOperationException("Missing Animator in review scene");

            foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (c) c.gameObject.SetActive(false);

            anim.enabled = true;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.speed = 1f;
            anim.Rebind();
            anim.Update(0f);
            var skin = reviewer.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
            using var skinGuard = new EditModeSkinnedRenderGuard(skin);

            var camGo = new GameObject("TempFrontShowcaseCam");
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.13f, 0.15f, 0.18f);
            cam.fieldOfView = 45f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            QualitySettings.lodBias = 12f;

            cam.transform.position = new Vector3(0f, 2.40f, -6.45f);
            cam.transform.LookAt(new Vector3(0f, 2.18f, 0f), Vector3.up);

            const float dt = 1f / 30f;
            var rows = new List<string>(2400);
            int idx = 0;

            void StepFrames(string label, float seconds, Action<int> perFrameHook = null)
            {
                int n = Mathf.RoundToInt(seconds * 30f);
                for (int i = 0; i < n; i++)
                {
                    perFrameHook?.Invoke(i);
                    anim.Update(dt);
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                    tex.Apply();
                    File.WriteAllBytes(Path.Combine(outDir, $"front_{idx:D4}.png"), tex.EncodeToPNG());
                    RenderTexture.active = null;

                    float bRoll = mechRig ? mechRig.CurrentBeamRollDeg : 0f;
                    float bYaw = mechRig ? mechRig.CurrentBeamYawDeg : 0f;
                    float pL = mechRig ? mechRig.LeftPanRollDeg : 0f;
                    float pR = mechRig ? mechRig.RightPanRollDeg : 0f;
                    int stHash = anim.GetCurrentAnimatorStateInfo(0).shortNameHash;
                    rows.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{{\"frame\":{0},\"t\":{1:F3},\"label\":\"{2}\",\"stateHash\":{3},\"beamRoll\":{4:F2},\"beamYaw\":{5:F2},\"panL\":{6:F2},\"panR\":{7:F2} }}",
                        idx, idx * dt, EscapeJson(label), stHash, bRoll, bYaw, pL, pR));
                    idx++;
                }
            }

            // 1. Showcase every one of the 13 clips individually from clean Idle or chained stance
            (string state, string title, float sec, TaiyiBossPhase phase, int impulseFrame, float rKick, float yKick, float pKick)[] soloClips =
            {
                ("Idle",               "01 待机 (Idle · 沉重呼吸蓄势)",               3.2f, TaiyiBossPhase.NormalBreathe,      -1,   0f,   0f,   0f),
                ("SlamAttack",         "02 常态技1 · 蓄势高举重砸 (SlamAttack)",      2.7f, TaiyiBossPhase.NormalSlam,         37, -36f,   0f, -45f),
                ("SweepAttack",        "03 常态技2 · 拧腰链式横扫 (SweepAttack)",     2.8f, TaiyiBossPhase.NormalSweep,        34,  28f, -52f,  36f),
                ("Charge",             "04 机制1 · 敞胸蓄力充能 (Charge)",            2.4f, TaiyiBossPhase.MechanicCharge,     -1,   0f,   0f,   0f),
                ("Shoot",              "05 机制2 · 发射与后坐缓冲 (Shoot)",           2.6f, TaiyiBossPhase.MechanicProjectile, 22, -26f,  24f, -40f),
                ("HitReact",           "06 常态受击 · 局部震动卸力 (HitReact)",       1.1f, TaiyiBossPhase.NormalBreathe,       3,  38f,  24f,  32f),
                ("StunEnter",          "07a 破衡进入 · 踉跄单膝砸地 (StunEnter)",     1.2f, TaiyiBossPhase.BreakStunned,       16,  35f,  20f,  42f),
                ("StunHold",           "07b 破衡维持 · 单膝跪挣扎循环 (StunHold)",    2.4f, TaiyiBossPhase.BreakStunned,       -1,   0f,   0f,   0f),
                ("StunRecover",        "07c 破衡起身 · 撑地沉稳恢复 (StunRecover)",   1.4f, TaiyiBossPhase.NormalBreathe,      -1,   0f,   0f,   0f),
                ("ParalyzeEnter",      "08a 大衡进入 · 双膝失力跪倒 (ParalyzeEnter)", 1.8f, TaiyiBossPhase.SuppressedParalyzed,18, -40f, -20f, -38f),
                ("ParalyzeHold",       "08b 大衡维持 · 垂首露核瘫痪 (ParalyzeHold)",  2.4f, TaiyiBossPhase.SuppressedParalyzed,-1,   0f,   0f,   0f),
                ("DeathFromParalyzed", "09b 跪姿封印 · 失能瘫倒静止 (DeathFromParalyzed)", 3.0f, TaiyiBossPhase.Sealed,       12,  25f,  10f,  30f),
                ("Death",              "09a 站姿击杀 · 断电重摔倒地 (Death)",         3.2f, TaiyiBossPhase.Defeated,           18,  32f, -18f,  38f),
            };

            for (int c = 0; c < soloClips.Length; c++)
            {
                var item = soloClips[c];
                if (item.state == "Death")
                {
                    anim.SetBool("Stunned", false);
                    anim.SetBool("Paralyzed", false);
                    anim.SetBool("Dead", false);
                    anim.CrossFadeInFixedTime("Idle", 0.08f, 0, 0f);
                    StepFrames("回归待机预备 (Idle)", 0.4f);
                }
                anim.SetBool("Stunned", item.state == "StunEnter" || item.state == "StunHold");
                anim.SetBool("Paralyzed", item.state == "ParalyzeEnter" || item.state == "ParalyzeHold");
                anim.SetBool("Dead", item.state == "Death" || item.state == "DeathFromParalyzed");
                anim.CrossFadeInFixedTime(item.state, 0.10f, 0, 0f);
                StepFrames(item.title, item.sec, f =>
                {
                });
            }

            // 2. Live Animator State-Machine Chains (parameter-driven, NO forced CrossFade!)
            anim.Rebind();
            anim.Update(0f);
            StepFrames("【状态机连贯演示1】Idle -> 破衡硬直 (StunEnter -> StunHold -> StunRecover -> Idle)", 0.8f);

            anim.SetBool("Stunned", true);
            anim.SetTrigger("EnterStun");
            StepFrames("【状态机连贯演示1】StunEnter -> StunHold (3.8s 无闪烁抽搐)", 3.8f);

            anim.SetBool("Stunned", false);
            StepFrames("【状态机连贯演示1】StunRecover -> Idle 沉稳起身", 2.0f);

            anim.SetBool("Paralyzed", true);
            anim.SetTrigger("EnterParalyze");
            StepFrames("【状态机连贯演示2】ParalyzeEnter -> ParalyzeHold (3砝码大衡瘫痪)", 3.2f);

            anim.SetBool("Dead", true);
            anim.SetTrigger("DieParalyzed");
            StepFrames("【状态机连贯演示2】DeathFromParalyzed 封印断电瘫倒 + 静止保持", 4.0f);

            File.WriteAllLines(Path.Combine(outDir, "front_telemetry.jsonl"), rows, new UTF8Encoding(false));
            Debug.Log($"[TaiyiBossShowcaseRecorder] FRONT REVIEW captured {idx} frames -> {outDir}");
            RenderTexture.active = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        static void RecordSide45NewCore()
        {
            string outDir = NewCaptureDirectory("new_side45_frames");

            Scene scene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) throw new InvalidOperationException("Cannot open " + TargetScenePath);

            var arena = UnityEngine.Object.FindFirstObjectByType<TaiyiBossArenaController>();
            if (!arena || !arena.boss) throw new InvalidOperationException("Missing boss in " + TargetScenePath);
            TaiyiBossController boss = arena.boss;
            Transform arenaRoot = GameObject.Find("漏斗上口_考场坐标轴")?.transform ?? arena.transform;

            foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (c) c.gameObject.SetActive(false);

            arena.BindReferences();
            arena.ResetArena();
            var anim = boss.animator;
            var mechRig = boss.mechanismRig;
            anim.enabled = true;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.speed = 1f;
            anim.Rebind();
            anim.Update(0f);
            var skin = boss.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
            using var skinGuard = new EditModeSkinnedRenderGuard(skin);

            var camGo = new GameObject("TempNewSide45Cam");
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = 46f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 450f;
            var rt = new RenderTexture(960, 720, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(960, 720, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            QualitySettings.lodBias = 12f;

            // Exact same camera pose & FOV as RecordOldBaselineCore for 1:1 Old-vs-New comparison
            cam.transform.position = arenaRoot.TransformPoint(new Vector3(-3.6f, 3.0f, -5.2f));
            cam.transform.LookAt(arenaRoot.TransformPoint(new Vector3(-10.5f, 2.35f, 0f)), Vector3.up);

            const float dt = 1f / 30f;
            var rows = new List<string>(640);
            int idx = 0;

            void StepAndSave(string actLabel, float seconds, Action<int> perFrameHook = null)
            {
                int n = Mathf.RoundToInt(seconds * 30f);
                for (int i = 0; i < n; i++)
                {
                    perFrameHook?.Invoke(i);
                    anim.Update(dt);
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 960, 720), 0, 0);
                    tex.Apply();
                    File.WriteAllBytes(Path.Combine(outDir, $"new_{idx:D4}.png"), tex.EncodeToPNG());
                    RenderTexture.active = null;

                    float bRoll = mechRig ? mechRig.CurrentBeamRollDeg : 0f;
                    float bYaw = mechRig ? mechRig.CurrentBeamYawDeg : 0f;
                    float pLRoll = mechRig ? mechRig.LeftPanRollDeg : 0f;
                    float pLPitch = mechRig ? mechRig.LeftPanPitchDeg : 0f;
                    float pRRoll = mechRig ? mechRig.RightPanRollDeg : 0f;
                    float pRPitch = mechRig ? mechRig.RightPanPitchDeg : 0f;
                    rows.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{{\"frame\":{0},\"t\":{1:F3},\"act\":\"{2}\",\"beamRoll\":{3:F2},\"beamYaw\":{4:F2},\"panLRoll\":{5:F2},\"panLPitch\":{6:F2},\"panRRoll\":{7:F2},\"panRPitch\":{8:F2} }}",
                        idx, idx * dt, EscapeJson(actLabel), bRoll, bYaw, pLRoll, pLPitch, pRRoll, pRPitch));
                    idx++;
                }
            }

            // Clip A: Idle (2.0s = 60f)
            StepAndSave("待机 (Idle · 低频重心微调)", 2.0f);

            // Clip B: SlamAttack (2.6s = 78f)
            anim.SetTrigger("Attack1");
            StepAndSave("重砸攻击 (Slam · 蓄势->下砸->回弹)", 2.6f, f =>
            {
            });

            // Clip C: SweepAttack (2.7s = 81f)
            anim.SetTrigger("Attack2");
            StepAndSave("横扫攻击 (Sweep · 拧腰->传力->制动)", 2.7f, f =>
            {
            });

            // Clip D: Charge (1.5s = 45f) -> Shoot (2.5s = 75f)
            anim.SetTrigger("Attack3");
            StepAndSave("蓄力充能 (Charge · 敞胸露核)", 1.5f);
            anim.SetTrigger("Attack4");
            StepAndSave("机巧发射 (Shoot · 后坐回弹)", 2.5f, f =>
            {
            });

            // Clip E: BreakStunned 4.0s (120f) -> Recover 0.8s (24f)
            anim.SetBool("Stunned", true);
            anim.SetTrigger("EnterStun");
            StepAndSave("破衡失衡 (StunEnter -> StunHold · 零重置)", 4.0f);
            anim.SetBool("Stunned", false);
            StepAndSave("破衡恢复 (StunRecover -> Idle)", 0.8f);

            // Clip F: ParalyzeEnter->ParalyzeHold (2.2s = 66f) -> DeathFromParalyzed (2.6s = 78f)
            anim.SetBool("Paralyzed", true);
            anim.SetTrigger("EnterParalyze");
            StepAndSave("大衡跪地瘫痪 (ParalyzeEnter -> Hold)", 2.2f);
            anim.SetBool("Dead", true);
            anim.SetTrigger("DieParalyzed");
            StepAndSave("封印倒地静止 (DeathFromParalyzed)", 2.6f);

            File.WriteAllLines(Path.Combine(outDir, "side45_telemetry.jsonl"), rows, new UTF8Encoding(false));
            Debug.Log($"[TaiyiBossShowcaseRecorder] NEW SIDE45 captured {idx} frames -> {outDir}");
            RenderTexture.active = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        public static void RecordBatch() => RecordBattleBatch(preview: false);

        public static void RecordPreviewBatch() => RecordBattleBatch(preview: true);

        static void RecordBattleBatch(bool preview)
        {
            try
            {
                RecordCore(preview);
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[TaiyiBossShowcaseRecorder] FAILED: " + ex);
                EditorApplication.Exit(1);
            }
        }

        static void RecordCore(bool preview = false)
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("太仪录制只在 EditMode 手动步进。");
            if (Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("请在无未保存场景时运行太仪录制。");

            string output = NewCaptureDirectory(preview ? "preview" : "battle");
            int width = preview ? 960 : Width;
            int height = preview ? 540 : Height;
            string prevScene = SceneManager.GetActiveScene().path;
            var cleanup = new List<GameObject>();
            var disabledObjects = new List<(GameObject go, bool prevActive)>();
            var disabledReceivers = new List<(CombatDamageReceiver receiver, bool prevEnabled)>();
            ShowcasePlayerProxy proxy = null;
            RenderTexture rt = null;
            Texture2D tex = null;
            TaiyiBossController registeredBoss = null;
            SealBossGlyphEffectDefinition sealDef = null;
            var materials = new List<Material>();
            float savedLodBias = QualitySettings.lodBias;
            bool sceneOpened = false;
            EditModeSkinnedRenderGuard skinGuard = null;

            try
            {
                Scene scene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
                if (!scene.IsValid() || !scene.isLoaded)
                    throw new InvalidOperationException("无法打开场景: " + TargetScenePath);
                sceneOpened = true;

                // Ensure any existing CombatDamageReceiver (e.g., player at bridge start) does not intercept Boss targeting
                foreach (var existing in UnityEngine.Object.FindObjectsByType<CombatDamageReceiver>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!existing) continue;
                    disabledReceivers.Add((existing, existing.enabled));
                    existing.enabled = false;
                }

                // Temporarily disable other cameras so only our showcase camera owns screen rendering
                foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!c) continue;
                    disabledObjects.Add((c.gameObject, c.gameObject.activeSelf));
                    c.gameObject.SetActive(false);
                }

                var arena = UnityEngine.Object.FindFirstObjectByType<TaiyiBossArenaController>();
                if (!arena || !arena.boss)
                    throw new InvalidOperationException("场景中缺少已装配的 TaiyiBossArenaController / BOSS_太仪负衡偶");

                TaiyiBossController boss = arena.boss;
                Transform arenaRoot = GameObject.Find("漏斗上口_考场坐标轴")?.transform ?? arena.transform;
                if (arena.weights == null || arena.weights.Length < 3 || arena.pedestals == null || arena.pedestals.Length < 3)
                    throw new InvalidOperationException("考场砝码或配重台引用不完整");

                arena.BindReferences();
                arena.ResetArena();

                if (!boss.animator || boss.animator.isHuman || (boss.mechanismRig && boss.mechanismRig.enabled))
                    throw new InvalidOperationException("演示需要 V4 Generic Animator 独占天平。");
                boss.EnsureInitialized();
                boss.animator.enabled = true;
                boss.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                boss.animator.speed = 1f;
                boss.animator.Rebind();
                boss.animator.Update(0f);
                boss.RegisterToTimeManager();
                registeredBoss = boss;

                // Build temporary showcase visuals (unlit URP materials, cleanly destroyed in finally)
                Material cyanShieldMat = MakeUnlitTransparentMat(new Color(0.18f, 0.88f, 1.0f, 0.42f));
                Material playerBodyMat = MakeUnlitOpaqueMat(new Color(0.20f, 0.36f, 0.42f, 1f));
                Material spellBoltMat = MakeUnlitOpaqueMat(new Color(1.0f, 0.54f, 0.16f, 1f));
                Material goldSealMat = MakeUnlitTransparentMat(new Color(1.0f, 0.82f, 0.28f, 0.65f));
                materials.AddRange(new[] { cyanShieldMat, playerBodyMat, spellBoltMat, goldSealMat });

                Vector3 ArenaPos(float lx, float ly, float lz) => arenaRoot.TransformPoint(new Vector3(lx, ly, lz));
                Vector3 playerBasePos = ArenaPos(-2.0f, 0.04f, -0.35f);
                Vector3 bossFaceDir = (boss.transform.position - playerBasePos);
                bossFaceDir.y = 0f;

                var playerGo = new GameObject("TempShowcase_Player");
                playerGo.transform.position = playerBasePos;
                playerGo.transform.rotation = bossFaceDir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(bossFaceDir.normalized, Vector3.up) : Quaternion.identity;
                cleanup.Add(playerGo);

                proxy = playerGo.AddComponent<ShowcasePlayerProxy>();
                proxy.RegisterInEditMode();

                // Sleek Mohist practitioner silhouette (hidden in first-person VR POV so no capsule occludes foreground)
                var bodyCyl = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                bodyCyl.name = "PlayerSilhouette";
                UnityEngine.Object.DestroyImmediate(bodyCyl.GetComponent<Collider>());
                bodyCyl.transform.SetParent(playerGo.transform, false);
                bodyCyl.transform.localPosition = new Vector3(0f, 0.90f, 0f);
                bodyCyl.transform.localScale = new Vector3(0.50f, 0.85f, 0.50f);
                bodyCyl.GetComponent<MeshRenderer>().sharedMaterial = playerBodyMat;
                bodyCyl.SetActive(false);

                var handAnchorGo = new GameObject("HandAnchor");
                handAnchorGo.transform.SetParent(playerGo.transform, false);
                handAnchorGo.transform.localPosition = new Vector3(0.32f, 1.25f, 0.72f);

                // Cyan Mohist ward shield visual (toggled on during parry / block windows)
                var shieldDisc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                shieldDisc.name = "MohistWardShield";
                UnityEngine.Object.DestroyImmediate(shieldDisc.GetComponent<Collider>());
                shieldDisc.transform.SetParent(playerGo.transform, false);
                shieldDisc.transform.localPosition = new Vector3(0f, 1.35f, 1.15f);
                shieldDisc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                shieldDisc.transform.localScale = new Vector3(1.85f, 0.04f, 1.85f);
                shieldDisc.GetComponent<MeshRenderer>().sharedMaterial = cyanShieldMat;
                shieldDisc.SetActive(false);

                // Spell projectile VFX + Final Seal Glyph pillar/rings VFX
                var spellOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                spellOrb.name = "TempPlayerSpellOrb";
                UnityEngine.Object.DestroyImmediate(spellOrb.GetComponent<Collider>());
                spellOrb.transform.localScale = Vector3.one * 0.36f;
                spellOrb.GetComponent<MeshRenderer>().sharedMaterial = spellBoltMat;
                spellOrb.SetActive(false);
                cleanup.Add(spellOrb);

                var sealBeam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                sealBeam.name = "TempSealGlyphBeam";
                UnityEngine.Object.DestroyImmediate(sealBeam.GetComponent<Collider>());
                sealBeam.GetComponent<MeshRenderer>().sharedMaterial = goldSealMat;
                sealBeam.SetActive(false);
                cleanup.Add(sealBeam);

                var camGo = new GameObject("RenderCam_TaiyiBossShowcase");
                cleanup.Add(camGo);
                var cam = camGo.AddComponent<Camera>();
                cam.enabled = false;
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.fieldOfView = 54f;
                cam.nearClipPlane = 0.2f;
                cam.farClipPlane = 450f;

                rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                cam.targetTexture = rt;
                QualitySettings.lodBias = 12f;

                boss.target = playerGo.transform;
                sealDef = ScriptableObject.CreateInstance<SealBossGlyphEffectDefinition>();

                var telemetryRows = new List<string>(640);
                int frameIndex = 0;
                float simClock = 0f;
                string activeToast = "开战：太仪·负衡偶苏醒";
                string breakReason = string.Empty;
                boss.BalanceBroken += (_, r) => breakReason = r;

                Vector3 smoothedCamPos = playerBasePos + Vector3.up * 1.66f;
                Vector3 smoothedLookPos = boss.transform.position + Vector3.up * 2.15f;
                Vector3? focusWorldOverride = null;
                var skin = boss.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
                var rightPan = skin.bones.Single(bone => bone.name == "Taiyi_ScalePan_R");
                var leftPan = skin.bones.Single(bone => bone.name == "Taiyi_ScalePan_L");
                float rigHeight = skin.bounds.size.y;
                skinGuard = new EditModeSkinnedRenderGuard(skin);
                Vector3 overviewFocus = boss.transform.position + Vector3.up * (rigHeight * 0.51f);
                Vector3 overviewCamera = boss.transform.position + boss.transform.forward * (rigHeight * 1.85f)
                    + boss.transform.right * (rigHeight * 0.72f) + Vector3.up * (rigHeight * 0.67f);

                void CaptureStep(float dt, bool shieldOn)
                {
                    if (frameIndex >= MaxFrames)
                        throw new InvalidOperationException($"录像帧数超出上限 {MaxFrames}。");
                    shieldDisc.SetActive(shieldOn);
                    proxy.parryActive = shieldOn;

                    TaiyiBossChecks.StepAnimatedBoss(boss, dt);
                    boss.vfxController?.TickVfx(dt, cam);

                    var projectiles = UnityEngine.Object.FindObjectsByType<TaiyiBossProjectile>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                    for (int i = 0; i < projectiles.Length; i++)
                    {
                        var p = projectiles[i];
                        if (p && !p.IsFinished)
                            p.Advance(dt * p.TimeFix);
                    }

                    for (int i = 0; i < arena.weights.Length; i++)
                    {
                        if (arena.weights[i])
                            arena.weights[i].TickWeight(dt * arena.weights[i].TimeFix);
                    }

                    Vector3 bossFocus = boss.transform.position + Vector3.up * 2.15f;
                    Vector3 desiredLook = focusWorldOverride.HasValue
                        ? Vector3.Lerp(bossFocus, focusWorldOverride.Value, 0.55f)
                        : bossFocus;
                    if (preview) desiredLook = overviewFocus;
                    Vector3 desiredCam = preview ? overviewCamera : playerGo.transform.position + Vector3.up * 1.66f;
                    cam.fieldOfView = preview ? 44f : 56f;

                    smoothedCamPos = frameIndex == 0 ? desiredCam : Vector3.Lerp(smoothedCamPos, desiredCam, 0.22f);
                    smoothedLookPos = frameIndex == 0 ? desiredLook : Vector3.Lerp(smoothedLookPos, desiredLook, 0.22f);
                    cam.transform.position = smoothedCamPos;
                    cam.transform.LookAt(smoothedLookPos, Vector3.up);
                    boss.vfxController?.hudView?.UpdateBillboardPose(cam);
                    Canvas.ForceUpdateCanvases();

                    cam.Render();
                    RenderTexture previous = RenderTexture.active;
                    try
                    {
                        RenderTexture.active = rt;
                        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                        tex.Apply();
                        File.WriteAllBytes(Path.Combine(output, $"frame_{frameIndex:D4}.png"), tex.EncodeToPNG());
                    }
                    finally
                    {
                        RenderTexture.active = previous;
                    }

                    float hp = boss.Entity?.Combat != null ? boss.Entity.Combat.Health : 0f;
                    float maxHp = boss.Entity?.Combat != null ? boss.Entity.Combat.MaxHealth : 1200f;
                    var state = boss.animator.GetCurrentAnimatorStateInfo(0);
                    telemetryRows.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{{\"frame\":{0},\"t\":{1:F3},\"phase\":\"{2}\",\"hp\":{3:F1},\"maxHp\":{4:F1},\"seated\":{5},\"mitigation\":{6:F2},\"timeFix\":{7:F2},\"toast\":\"{8}\",\"animatorState\":{9},\"normalizedTime\":{10:F4},\"leftPanY\":{11:F3},\"rightPanY\":{12:F3},\"shield\":{13}}}",
                        frameIndex, simClock + dt, boss.Phase, hp, maxHp, arena.SeatedCount, boss.CurrentDamageReduction,
                        boss.TimeFix, EscapeJson(activeToast), state.shortNameHash, state.normalizedTime,
                        leftPan.position.y, rightPan.position.y, shieldOn ? "true" : "false"));

                    frameIndex++;
                    simClock += dt;
                }

                void RunFrames(int count, bool shieldOn = false)
                {
                    float dt = 1f / Fps;
                    for (int i = 0; i < count; i++)
                        CaptureStep(dt, shieldOn);
                }

                void RunUntilPhase(TaiyiBossPhase targetPhase, float maxSec, bool shieldOn = false)
                {
                    float stepDt = 1f / Fps; // Strictly 1.0x real-time, ZERO fast-forward
                    int maxSteps = Mathf.CeilToInt(maxSec / stepDt);
                    for (int i = 0; i < maxSteps && boss.Phase != targetPhase; i++)
                        CaptureStep(stepDt, shieldOn);
                    if (boss.Phase != targetPhase)
                        throw new InvalidOperationException($"演示阶段未达到 {targetPhase}：{boss.Phase}");
                }

                void FinishCapture()
                {
                    File.WriteAllLines(Path.Combine(output, "battle_telemetry.jsonl"), telemetryRows, new UTF8Encoding(false));
                    Debug.Log($"[TaiyiBossShowcaseRecorder] COMPLETE output={output} fps={Fps} frames={frameIndex} " +
                        $"duration={simClock:F2}s phase={boss.Phase} seated={arena.SeatedCount}/3 " +
                        $"parries={proxy.parryCount} damageHits={proxy.damageCount} breakReason={breakReason}");
                }

                void ParryMechanismOrb()
                {
                    RunUntilPhase(TaiyiBossPhase.MechanicProjectile, 8f);
                    int orbParriesBefore = proxy.parryCount;
                    for (int i = 0; i < 240 && boss.Phase != TaiyiBossPhase.BreakStunned; i++)
                        CaptureStep(1f / Fps, boss.ActiveMechanismProjectile || proxy.parryCount > orbParriesBefore);
                    if (boss.Phase != TaiyiBossPhase.BreakStunned || breakReason != "parry_return")
                        throw new InvalidOperationException("巨弹未实际弹回并触发破衡。");
                }

                void MovePlayerAndSeatWeight(int weightIdx, int pedestalIdx)
                {
                    var w = arena.weights[weightIdx];
                    var ped = arena.pedestals[pedestalIdx];

                    // Wait until falling weight lands in safe drop zone
                    activeToast = $"第{weightIdx + 1}枚青铜砝码断链坠落！";
                    int guard = 0;
                    while (w.State == TaiyiWeightState.Falling && guard++ < 90)
                    {
                        focusWorldOverride = w.transform.position;
                        CaptureStep(1f / Fps, false);
                    }

                    // Move player toward dropped weight & grab -> HeldMiniature
                    Vector3 dropPos = w.transform.position;
                    Vector3 moveGoal = new(dropPos.x + 0.8f, playerBasePos.y, dropPos.z);
                    Vector3 startPos = playerGo.transform.position;
                    for (int i = 1; i <= 20; i++)
                    {
                        float k = i / 20f;
                        playerGo.transform.position = Vector3.Lerp(startPos, moveGoal, k);
                        focusWorldOverride = w.transform.position;
                        CaptureStep(1f / Fps, false);
                    }

                    activeToast = $"隔空抓取砝码#{weightIdx + 1} -> 掌中微缩！";
                    if (!w.TryGrabToHand(null, handAnchorGo.transform))
                        throw new InvalidOperationException($"砝码 {weightIdx + 1} 未能抓取：{w.State}");
                    RunFrames(14);

                    // Walk toward target pedestal until auto-snap triggers
                    activeToast = $"携微缩砝码靠近配重台 -> 自动吸附归位！";
                    Vector3 pedGoal = new(ped.SeatWorldPosition.x, playerBasePos.y, ped.SeatWorldPosition.z);
                    Vector3 carryStart = playerGo.transform.position;
                    for (int i = 1; i <= 28; i++)
                    {
                        float k = i / 28f;
                        playerGo.transform.position = Vector3.Lerp(carryStart, pedGoal, k);
                        focusWorldOverride = ped.SeatWorldPosition;
                        CaptureStep(1f / Fps, false);
                        if (w.State == TaiyiWeightState.Seated) break;
                    }
                    if (w.State != TaiyiWeightState.Seated)
                        throw new InvalidOperationException($"砝码 {weightIdx + 1} 未实际自动归位：{w.State}");

                    // Return player toward arena center combat position
                    focusWorldOverride = null;
                    Vector3 retStart = playerGo.transform.position;
                    for (int i = 1; i <= 18; i++)
                    {
                        playerGo.transform.position = Vector3.Lerp(retStart, playerBasePos, i / 18f);
                        CaptureStep(1f / Fps, false);
                    }
                }

                void FirePlayerWeakPointSpell(string hitId, float rawDmg)
                {
                    spellOrb.SetActive(true);
                    Vector3 s0 = handAnchorGo.transform.position;
                    Vector3 s1 = boss.WeakPointWorldPosition;
                    for (int i = 0; i < 8; i++)
                    {
                        spellOrb.transform.position = Vector3.Lerp(s0, s1, (i + 1) / 8f);
                        CaptureStep(1f / Fps, false);
                    }
                    spellOrb.SetActive(false);
                    boss.Entity.ReceiveHit(hitId, rawDmg, 30f, boss.chestWeakPointZone, playerGo.transform);
                }

                // === ACT 1: Engage + NormalSlam ===
                activeToast = "【第一幕】开战入阵 · 常态技1「单侧秤盘重砸」地面预警";
                boss.StartEncounter(playerGo.transform);
                RunUntilPhase(TaiyiBossPhase.NormalSlam, 2.5f);
                RunUntilPhase(TaiyiBossPhase.NormalBreathe, 3.0f);

                // === ACT 2: NormalSweep + Mohist Ward Shield Block ===
                activeToast = "【第二幕】常态技2「低速平扫波」-> 举【规印护盾】无伤格挡";
                RunUntilPhase(TaiyiBossPhase.NormalSweep, 5.0f);
                int parryBeforeSweep = proxy.parryCount;
                for (int i = 0; i < 130; i++)
                {
                    bool raiseShield = i >= 24;
                    CaptureStep(1f / Fps, raiseShield);
                    if (proxy.parryCount > parryBeforeSweep && i > 48) break;
                }

                if (proxy.parryCount <= parryBeforeSweep)
                    throw new InvalidOperationException("平扫波未被演示盾判定实际格挡。");

                if (preview)
                {
                    activeToast = "右盘发射与返弹 · 实际战斗破衡";
                    RunUntilPhase(TaiyiBossPhase.MechanicCharge, 8f);
                    ParryMechanismOrb();
                    activeToast = "破衡三段 · 倒下、保持、起身";
                    RunUntilPhase(TaiyiBossPhase.NormalBreathe, boss.profile.breakStunSeconds + 2f);
                    RunFrames(42);
                    FinishCapture();
                    return;
                }

                // === ACT 3: MechanicCharge WeakPoint Interrupt -> Weight #0 + FULL StunEnter->Hold->Recover->Idle ===
                activeToast = "【第三幕】机制蓄力 · 胸口朱砂弱点敞开 -> 施法打断破衡！";
                RunUntilPhase(TaiyiBossPhase.MechanicCharge, 6.0f);
                RunFrames(18);
                FirePlayerWeakPointSpell("showcase:break1", 30f);
                if (boss.Phase != TaiyiBossPhase.BreakStunned)
                    throw new InvalidOperationException("第三幕弱点打断未触发 BreakStunned");
                MovePlayerAndSeatWeight(0, 0);
                activeToast = "【第三幕】破衡挣扎保持 -> 撑地起身完整恢复！";
                RunUntilPhase(TaiyiBossPhase.NormalBreathe, 8.0f);
                RunFrames(15);

                // === ACT 4: Advance to MechanicProjectile (1.0x real-time) -> MechanismOrb Parry Return -> Weight #1 ===
                activeToast = "【第四幕】1.0x 原速周转 -> 蓄力发射「青铜朱砂巨弹」，举盾弹反！";
                RunUntilPhase(TaiyiBossPhase.MechanicCharge, 18.0f);
                RunUntilPhase(TaiyiBossPhase.MechanicProjectile, 5.0f);
                ParryMechanismOrb();
                RunFrames(12);
                MovePlayerAndSeatWeight(1, 1);

                // === ACT 5: 3rd Break & Weight #2 Seat -> 30% HP Great Balance Suppression (ParalyzeEnter->Hold) ===
                activeToast = "【第五幕】1.0x 原速周转 -> 再破蓄力弱点，击落第三枚砝码！";
                RunUntilPhase(TaiyiBossPhase.MechanicCharge, 18.0f);
                activeToast = "【第五幕】第三枚砝码归位 -> 触发「考场大衡压制」（双膝跪地瘫痪）";
                RunFrames(16);
                FirePlayerWeakPointSpell("showcase:break3", 30f);
                MovePlayerAndSeatWeight(2, 2);
                if (boss.Phase != TaiyiBossPhase.SuppressedParalyzed)
                    throw new InvalidOperationException($"三枚砝码归位后 Boss 未进入 SuppressedParalyzed，实为 {boss.Phase}");
                RunFrames(60); // Let V4 reach ParalyzeHold before the finisher

                // === ACT 6: Brief 0.1x TimeScale Pulse + 【封印符】 DeathFromParalyzed + Motionless Hold ===
                activeToast = "【第六幕】心境时停 0.1x 观势 -> 绘成【封印符】一击终结！";
                var tm = TimeManager.Instance;
                object slowSrc = new object();
                tm.PushRequest(scene, slowSrc, TimeScaleTargetMask.AllExceptPlayer, TimeScaleCategory.GlyphFocus, 0.1f);
                try
                {
                    if (!Mathf.Approximately(boss.animator.speed, 0.1f))
                        throw new InvalidOperationException("录制未实际进入 0.1x Animator 速度。");
                    RunFrames(24);
                }
                finally
                {
                    tm.CancelRequest(slowSrc);
                }

                // Real runtime Seal Finisher VFX is owned by boss.vfxController
                var sealInst = sealDef.Begin(new GlyphEffectContext
                {
                    body = playerGo.transform.position,
                    hand = handAnchorGo.transform.position,
                    owner = playerGo.transform
                });
                if (!sealInst.IsComplete || boss.Phase != TaiyiBossPhase.Sealed)
                    throw new InvalidOperationException($"封印符终结失败：phase={boss.Phase}, status={sealInst.Status}");

                activeToast = "【胜负已分】太仪·负衡偶 失能瘫倒并永久静止（不得重新站起）";
                for (int i = 0; i < 115; i++) // 3.83s: covers 2.37s collapse + 1.46s motionless hold
                    CaptureStep(1f / Fps, false);

                FinishCapture();
            }
            finally
            {
                skinGuard?.Dispose();
                QualitySettings.lodBias = savedLodBias;
                if (proxy) proxy.UnregisterInEditMode();
                if (registeredBoss) registeredBoss.UnregisterFromTimeManager();
                foreach (var p in UnityEngine.Object.FindObjectsByType<TaiyiBossProjectile>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (p) UnityEngine.Object.DestroyImmediate(p.gameObject);
                foreach (var go in cleanup)
                    if (go) UnityEngine.Object.DestroyImmediate(go);
                foreach (var (go, prev) in disabledObjects)
                    if (go) go.SetActive(prev);
                foreach (var (r, prev) in disabledReceivers)
                    if (r) r.enabled = prev;

                if (rt)
                {
                    if (RenderTexture.active == rt) RenderTexture.active = null;
                    rt.Release();
                    UnityEngine.Object.DestroyImmediate(rt);
                }
                if (tex) UnityEngine.Object.DestroyImmediate(tex);
                if (sealDef) UnityEngine.Object.DestroyImmediate(sealDef);
                foreach (var material in materials)
                    if (material) UnityEngine.Object.DestroyImmediate(material);

                if (sceneOpened)
                {
                    if (!string.IsNullOrEmpty(prevScene) && File.Exists(prevScene))
                        EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);
                    else
                        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                }
            }
        }

        static Material MakeUnlitOpaqueMat(Color color)
        {
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var m = new Material(sh);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            return m;
        }

        static Material MakeUnlitTransparentMat(Color color)
        {
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var m = new Material(sh);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            return m;
        }

        static string EscapeJson(string s) =>
            string.IsNullOrEmpty(s) ? string.Empty : s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
#endif
