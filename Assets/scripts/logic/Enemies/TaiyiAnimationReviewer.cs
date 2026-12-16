using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>
    /// 【太仪·负衡偶】交互式动画工作台（支持 13 组动画片段逐个审阅、2 组连贯状态链演示、
    /// 多机位切换、逐帧步进、0.25x/0.5x/1.0x 变速、烘焙吊架与双盘角度读数与逐项通过/返修签核存档）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TaiyiAnimationReviewer : MonoBehaviour
    {
        public enum ReviewVerdict { Pending = 0, Approved = 1, NeedsRevision = 2 }

        [Serializable]
        public sealed class ReviewEntry
        {
            public string stateName;
            public string label;
            [Min(1f)] public float minDisplaySeconds = 3.2f;
            public AnimationClip clip;
            [HideInInspector] public float beamTiltDegrees;
            public bool loop;
        }

        [Serializable]
        sealed class ReviewRecordItem
        {
            public string stateName;
            public string verdict;
            public string updatedUtc;
        }

        [Serializable]
        sealed class ReviewRecordFile
        {
            public int totalCount;
            public int approvedCount;
            public List<ReviewRecordItem> items = new();
        }

        enum ChainMode { None = 0, BreakStunSequence = 1, ParalyzeSealSequence = 2 }

        static readonly Rect PanelRect = new(16, 16, 540, 420);

        [Header("状态列表（对应太一负衡偶.controller Base Layer 13 个状态）")]
        public ReviewEntry[] entries = Array.Empty<ReviewEntry>();

        [Header("V4 烘焙机构（只读）")]
        public TaiyiBalanceMechanismRig mechanismRig;
        public Transform balanceBeam;
        public Transform scalePanLeft;
        public Transform scalePanRight;

        [Header("工作台控制")]
        public bool autoCycle = false;
        [Range(0.25f, 2f)] public float playbackSpeed = 1f;
        [Range(0.05f, 0.5f)] public float blendSeconds = 0.14f;

        [Header("审阅相机")]
        public Camera reviewCamera;
        public float orbitYaw = 0f;
        public float orbitPitch = 10f;
        public float orbitDistance = 6.6f;
        public float targetHeight = 2.25f;

        Animator animator;
        int[] stateHashes = Array.Empty<int>();
        int currentIndex;
        float clipTimer;
        bool paused;
        bool missingController;

        ChainMode activeChain = ChainMode.None;
        float chainClock;
        int chainStage;

        readonly Dictionary<string, ReviewVerdict> verdicts = new(StringComparer.Ordinal);
        string reviewSavePath;
        int camPresetIndex = 0;

        static readonly (string label, float yaw, float pitch, float dist, float targetY)[] CameraPresets =
        {
            ("1: 正面近景", 0f, 9f, 6.4f, 2.25f),
            ("2: 侧前45°近景", 38f, 12f, 6.6f, 2.20f),
            ("3: 侧面足部接地", 86f, 6f, 5.8f, 1.45f),
            ("4: 背面天平机构", 172f, 18f, 6.2f, 2.55f),
        };

        void Start()
        {
            if (!reviewCamera) reviewCamera = Camera.main;
            animator = GetComponent<Animator>();
            if (!mechanismRig) mechanismRig = GetComponent<TaiyiBalanceMechanismRig>();
            mechanismRig?.EnsureInitialized();

            reviewSavePath = Path.Combine(Path.GetFullPath("Logs"), "taiyi_anim_workbench_v4_review.json");
            LoadVerdicts();

            if (!animator || !animator.runtimeAnimatorController)
            {
                missingController = true;
                Debug.LogWarning("[TaiyiAnimationReviewer] 缺少 Animator 或 RuntimeAnimatorController，请先执行：NarutoVR/首领审阅/重建太仪负衡偶动画审阅场景", this);
                return;
            }

            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            stateHashes = new int[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                string name = entries[i]?.stateName ?? string.Empty;
                stateHashes[i] = string.IsNullOrEmpty(name) ? 0 : Animator.StringToHash("Base Layer." + name);
            }

            ApplyCameraPreset(1); // 默认使用清晰侧前45°近景
            if (entries.Length > 0) PlayIndex(0, immediate: true);
        }

        void Update()
        {
            HandleKeyboardAndCamera();
            if (missingController || !animator || entries == null || entries.Length == 0) return;

            if (IsSamplingClip)
            {
                if (!paused) SampleClip(Time.deltaTime * playbackSpeed);
                return;
            }

            animator.speed = paused ? 0f : playbackSpeed;
            if (paused) return;

            float dt = Time.deltaTime * playbackSpeed;
            clipTimer += dt;

            if (activeChain != ChainMode.None)
            {
                TickChainSequence(dt);
                return;
            }

            var cur = entries[currentIndex];
            var info = animator.GetCurrentAnimatorStateInfo(0);
            float clipLen = Mathf.Max(0.4f, info.length);
            float holdDuration = Mathf.Max(clipLen, cur != null ? cur.minDisplaySeconds : 3.2f);

            // 兼容未绑定原片的旧场景。即使控制器自动退出到 Idle，也重播选中的片段。
            if (!autoCycle && cur != null && !cur.loop && !IsTerminal(cur) && clipTimer >= holdDuration + 0.85f)
                PlayIndex(currentIndex, immediate: true);

            if (autoCycle && clipTimer >= holdDuration)
                PlayIndex((currentIndex + 1) % entries.Length, immediate: false);
        }

        bool IsSamplingClip => activeChain == ChainMode.None && entries[currentIndex].clip;
        static bool IsTerminal(ReviewEntry entry) => entry.stateName == "Death" || entry.stateName == "DeathFromParalyzed";

        // 单段模式按源片直接采样，避免控制器的自动退场吞掉收尾关键帧。
        // 连贯演示仍使用正式 AnimatorController，单独验收状态切换。
        void SampleClip(float dt)
        {
            var entry = entries[currentIndex];
            float length = Mathf.Max(0.001f, entry.clip.length);
            clipTimer += dt;
            if (autoCycle && clipTimer >= Mathf.Max(length, entry.minDisplaySeconds))
            {
                PlayIndex(currentIndex + 1, immediate: true);
                return;
            }

            if (!entry.loop && !IsTerminal(entry) && !autoCycle && clipTimer >= length + 0.85f)
                clipTimer = 0f;
            float time = entry.loop ? Mathf.Repeat(clipTimer, length) : Mathf.Min(clipTimer, length);
            entry.clip.SampleAnimation(animator.gameObject, time);
        }

        public void PlayIndex(int index, bool immediate)
        {
            if (missingController || !animator || entries == null || entries.Length == 0) return;
            activeChain = ChainMode.None;
            index = ((index % entries.Length) + entries.Length) % entries.Length;
            currentIndex = index;
            clipTimer = 0f;

            if (IsSamplingClip)
            {
                animator.enabled = false;
                SampleClip(0f);
                return;
            }

            animator.enabled = true;
            string stateName = entries[index].stateName;
            int hash = stateHashes[currentIndex];
            if (hash == 0 || !animator.HasState(0, hash)) return;

            ResetParameters();
            if (stateName == "StunEnter" || stateName == "StunHold")
                animator.SetBool("Stunned", true);
            else if (stateName == "ParalyzeEnter" || stateName == "ParalyzeHold")
                animator.SetBool("Paralyzed", true);
            else if (stateName == "Death" || stateName == "DeathFromParalyzed")
                animator.SetBool("Dead", true);

            if (immediate || blendSeconds <= 0.001f)
                animator.Play(hash, 0, 0f);
            else
                animator.CrossFadeInFixedTime(hash, blendSeconds, 0, 0f);
        }

        public void StartBreakStunChain()
        {
            if (missingController || !animator) return;
            activeChain = ChainMode.BreakStunSequence;
            chainClock = 0f;
            chainStage = 0;
            animator.enabled = true;
            animator.speed = playbackSpeed;
            ResetParameters();
            animator.Play(Animator.StringToHash("Base Layer.Idle"), 0, 0f);
            paused = false;
        }

        public void StartParalyzeSealChain()
        {
            if (missingController || !animator) return;
            activeChain = ChainMode.ParalyzeSealSequence;
            chainClock = 0f;
            chainStage = 0;
            animator.enabled = true;
            animator.speed = playbackSpeed;
            ResetParameters();
            animator.Play(Animator.StringToHash("Base Layer.Idle"), 0, 0f);
            paused = false;
        }

        void TickChainSequence(float dt)
        {
            chainClock += dt;
            if (activeChain == ChainMode.BreakStunSequence)
            {
                if (chainStage == 0 && chainClock >= 0.45f)
                {
                    chainStage = 1;
                    animator.SetBool("Stunned", true);
                    animator.SetTrigger("EnterStun");
                }
                else if (chainStage == 1 && chainClock >= 4.25f)
                {
                    chainStage = 2;
                    animator.SetBool("Stunned", false);
                }
                else if (chainStage == 2 && chainClock >= 6.40f)
                {
                    StartBreakStunChain(); // Loop sequence for continuous inspection
                }
            }
            else if (activeChain == ChainMode.ParalyzeSealSequence)
            {
                if (chainStage == 0 && chainClock >= 0.45f)
                {
                    chainStage = 1;
                    animator.SetBool("Paralyzed", true);
                    animator.SetTrigger("EnterParalyze");
                }
                else if (chainStage == 1 && chainClock >= 3.85f)
                {
                    chainStage = 2;
                    animator.SetBool("Paralyzed", false);
                    animator.SetBool("Dead", true);
                    animator.SetTrigger("DieParalyzed");
                }
                else if (chainStage == 2 && chainClock >= 7.60f)
                {
                    StartParalyzeSealChain();
                }
            }
        }

        void ResetParameters()
        {
            animator.ResetTrigger("Attack1");
            animator.ResetTrigger("Attack2");
            animator.ResetTrigger("Attack3");
            animator.ResetTrigger("Attack4");
            animator.ResetTrigger("Hit");
            animator.ResetTrigger("EnterStun");
            animator.ResetTrigger("EnterParalyze");
            animator.ResetTrigger("DieStanding");
            animator.ResetTrigger("DieParalyzed");
            animator.SetBool("Stunned", false);
            animator.SetBool("Paralyzed", false);
            animator.SetBool("Dead", false);
        }

        void StepSingleFrame(int dir)
        {
            if (missingController || !animator || entries.Length == 0 || dir <= 0) return;
            paused = true;
            if (IsSamplingClip)
            {
                SampleClip(1f / Mathf.Max(1f, entries[currentIndex].clip.frameRate));
                return;
            }

            const float stepDt = 1f / 30f;
            if (activeChain != ChainMode.None)
            {
                TickChainSequence(stepDt);
                paused = true;
            }
            else clipTimer += stepDt;
            animator.speed = 1f;
            animator.Update(stepDt);
            animator.speed = 0f;
        }

        void ApplyCameraPreset(int idx)
        {
            camPresetIndex = Mathf.Clamp(idx, 0, CameraPresets.Length - 1);
            var p = CameraPresets[camPresetIndex];
            orbitYaw = p.yaw;
            orbitPitch = p.pitch;
            orbitDistance = p.dist;
            targetHeight = p.targetY;
        }

        void HandleKeyboardAndCamera()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.spaceKey.wasPressedThisFrame) paused = !paused;
                if (kb.aKey.wasPressedThisFrame) autoCycle = !autoCycle;
                if (kb.rightArrowKey.wasPressedThisFrame) PlayIndex(currentIndex + 1, immediate: false);
                if (kb.leftArrowKey.wasPressedThisFrame) PlayIndex(currentIndex - 1, immediate: false);
                if (kb.rightBracketKey.wasPressedThisFrame) StepSingleFrame(1);
                if (kb.pKey.wasPressedThisFrame && entries.Length > 0) SetVerdict(entries[currentIndex].stateName, ReviewVerdict.Approved);
                if (kb.rKey.wasPressedThisFrame && entries.Length > 0) SetVerdict(entries[currentIndex].stateName, ReviewVerdict.NeedsRevision);

                if (kb.digit1Key.wasPressedThisFrame) ApplyCameraPreset(0);
                if (kb.digit2Key.wasPressedThisFrame) ApplyCameraPreset(1);
                if (kb.digit3Key.wasPressedThisFrame) ApplyCameraPreset(2);
                if (kb.digit4Key.wasPressedThisFrame) ApplyCameraPreset(3);
            }

            if (reviewCamera)
            {
                var mouse = Mouse.current;
                if (mouse != null)
                {
                    Vector2 pos = mouse.position.ReadValue();
                    Vector2 guiPos = new(pos.x, Screen.height - pos.y);
                    bool overPanel = PanelRect.Contains(guiPos);

                    if (!overPanel && (mouse.rightButton.isPressed || mouse.leftButton.isPressed))
                    {
                        Vector2 delta = mouse.delta.ReadValue();
                        orbitYaw += delta.x * 0.25f;
                        orbitPitch = Mathf.Clamp(orbitPitch - delta.y * 0.2f, -4f, 55f);
                    }

                    float scrollY = mouse.scroll.ReadValue().y;
                    if (!overPanel && Mathf.Abs(scrollY) > 0.01f)
                        orbitDistance = Mathf.Clamp(orbitDistance - scrollY * 0.008f, 3.0f, 14f);
                }

                Vector3 pivot = transform.position + Vector3.up * targetHeight;
                Quaternion rot = Quaternion.Euler(orbitPitch, orbitYaw, 0f);
                reviewCamera.transform.position = pivot + rot * (Vector3.back * orbitDistance);
                reviewCamera.transform.LookAt(pivot);
            }
        }

        void SetVerdict(string stateName, ReviewVerdict verdict)
        {
            if (activeChain != ChainMode.None || string.IsNullOrEmpty(stateName)) return;
            verdicts[stateName] = verdict;
            SaveVerdicts();
        }

        ReviewVerdict GetVerdict(string stateName) =>
            !string.IsNullOrEmpty(stateName) && verdicts.TryGetValue(stateName, out var v) ? v : ReviewVerdict.Pending;

        void LoadVerdicts()
        {
            verdicts.Clear();
            if (string.IsNullOrEmpty(reviewSavePath) || !File.Exists(reviewSavePath)) return;
            try
            {
                var data = JsonUtility.FromJson<ReviewRecordFile>(File.ReadAllText(reviewSavePath));
                if (data?.items == null) return;
                foreach (var it in data.items)
                {
                    if (!string.IsNullOrEmpty(it?.stateName) && Enum.TryParse(it.verdict, out ReviewVerdict v))
                        verdicts[it.stateName] = v;
                }
            }
            catch { }
        }

        void SaveVerdicts()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(reviewSavePath));
                var file = new ReviewRecordFile { totalCount = entries.Length };
                for (int i = 0; i < entries.Length; i++)
                {
                    string s = entries[i].stateName;
                    var v = GetVerdict(s);
                    if (v == ReviewVerdict.Approved) file.approvedCount++;
                    file.items.Add(new ReviewRecordItem { stateName = s, verdict = v.ToString(), updatedUtc = DateTime.UtcNow.ToString("o") });
                }
                File.WriteAllText(reviewSavePath, JsonUtility.ToJson(file, prettyPrint: true));
            }
            catch { }
        }

        void OnGUI()
        {
            if (entries == null || entries.Length == 0) return;
            GUI.Box(PanelRect, "");
            var titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
            var subStyle = new GUIStyle(GUI.skin.label) { fontSize = 12 };

            int approved = 0;
            for (int i = 0; i < entries.Length; i++)
                if (GetVerdict(entries[i].stateName) == ReviewVerdict.Approved) approved++;

            GUI.Label(new Rect(28, 22, 510, 26), $"【太仪·负衡偶】战斗动画逐项审阅工作台   已通过 {approved}/{entries.Length}", titleStyle);
            if (missingController)
            {
                GUI.Label(new Rect(28, 56, 510, 48), "未绑定 AnimatorController！请执行：NarutoVR/首领审阅/重建太仪负衡偶动画审阅场景", subStyle);
                return;
            }

            var cur = entries[currentIndex];
            string curVerdictStr = GetVerdict(cur.stateName) switch
            {
                ReviewVerdict.Approved => "[通过]",
                ReviewVerdict.NeedsRevision => "[需返修]",
                _ => "[未审]"
            };
            string modeStr = activeChain switch
            {
                ChainMode.BreakStunSequence => $"连贯链1: 破衡入->维持->起身 ({chainClock:0.00}s)",
                ChainMode.ParalyzeSealSequence => $"连贯链2: 大衡跪地->封印瘫倒 ({chainClock:0.00}s)",
                _ => $"单段: {cur.label} {curVerdictStr}"
            };
            GUI.Label(new Rect(28, 50, 515, 22), $"当前：{modeStr}", subStyle);

            float beamR = mechanismRig ? mechanismRig.CurrentBeamRollDeg : 0f;
            float beamY = mechanismRig ? mechanismRig.CurrentBeamYawDeg : 0f;
            float panL = mechanismRig ? mechanismRig.LeftPanPitchDeg : 0f;
            float panR = mechanismRig ? mechanismRig.RightPanPitchDeg : 0f;
            GUI.Label(new Rect(28, 72, 515, 20), $"倍速:{playbackSpeed:0.##}x | 横梁滚转:{beamR:+0.0;-0.0}° 偏航:{beamY:+0.0;-0.0}° | 左右秤盘前摆:{panL:+0.0;-0.0}°/{panR:+0.0;-0.0}°", subStyle);

            // Playback controls
            if (GUI.Button(new Rect(28, 98, 76, 24), "上一个")) PlayIndex(currentIndex - 1, false);
            if (GUI.Button(new Rect(108, 98, 76, 24), paused ? "播放" : "暂停")) paused = !paused;
            if (GUI.Button(new Rect(188, 98, 76, 24), "单帧 [ ]")) StepSingleFrame(1);
            if (GUI.Button(new Rect(268, 98, 76, 24), "下一个")) PlayIndex(currentIndex + 1, false);
            if (activeChain == ChainMode.None)
            {
                if (GUI.Button(new Rect(348, 98, 92, 24), "通过 [P]")) SetVerdict(cur.stateName, ReviewVerdict.Approved);
                if (GUI.Button(new Rect(444, 98, 98, 24), "返修 [R]")) SetVerdict(cur.stateName, ReviewVerdict.NeedsRevision);
            }

            // Speed & camera presets
            if (GUI.Button(new Rect(28, 128, 58, 22), "0.25x")) playbackSpeed = 0.25f;
            if (GUI.Button(new Rect(90, 128, 58, 22), "0.5x")) playbackSpeed = 0.5f;
            if (GUI.Button(new Rect(152, 128, 58, 22), "1.0x")) playbackSpeed = 1.0f;
            for (int c = 0; c < CameraPresets.Length; c++)
            {
                if (GUI.Button(new Rect(218 + c * 82, 128, 80, 22), CameraPresets[c].label.Substring(3)))
                    ApplyCameraPreset(c);
            }

            // Linked full state-machine chain buttons
            if (GUI.Button(new Rect(28, 156, 250, 24), "演示连贯链1：破衡入 -> 维持 -> 起身")) StartBreakStunChain();
            if (GUI.Button(new Rect(286, 156, 256, 24), "演示连贯链2：大衡跪地 -> 封印瘫倒")) StartParalyzeSealChain();

            // Per-clip grid (13 clips)
            for (int i = 0; i < entries.Length; i++)
            {
                int col = i % 3;
                int row = i / 3;
                string mark = GetVerdict(entries[i].stateName) switch
                {
                    ReviewVerdict.Approved => "√",
                    ReviewVerdict.NeedsRevision => "!",
                    _ => "·"
                };
                string btnText = $"{mark} {entries[i].stateName}";
                if (GUI.Button(new Rect(28 + col * 172, 190 + row * 28, 166, 24), btnText))
                    PlayIndex(i, false);
            }

            GUI.Label(new Rect(28, 340, 515, 40), "操作：鼠标左/右键拖拽环绕，滚轮缩放，[1-4] 切换审阅机位，[Space] 暂停，[ ] ] 逐帧步进，[P/R] 签核结果\n签核记录已保存至：Logs/taiyi_anim_workbench_v4_review.json", subStyle);
        }
    }
}
