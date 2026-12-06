#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealLab;
using Oculus.Interaction.Input;
using UnityEditor;
using UnityEngine;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>PICO-tuned locomotion pose & state-transition checks, plus LiveCompare0117 real-data replay.</summary>
    public static class PicoLocomotionChecks
    {
        [MenuItem("Tools/NarutoVR/线性RPG/运行PICO移动手势检查")]
        public static void Menu() => Debug.Log("[PICO移动检查] 全部通过：" + Run() + " 项。");

        public static void RunBatch()
        {
            int count = Run();
            Debug.Log("[PICO移动检查] Batch PASS: " + count + " 项。");
        }

        public static int Run()
        {
            if (Application.isPlaying) throw new InvalidOperationException("请在编辑模式运行 PICO 移动手势检查。");
            int passed = 0;
            CheckSettingsValidation(); passed++;
            CheckPicoFistEntryAndHysteresis(); passed++;
            CheckPicoSealNoFalseFist(); passed++;
            CheckPicoPalmDownFlexionFistAndPointing(); passed++;
            CheckPicoPointingJitterAndOcclusion(); passed++;
            CheckLocomotionStateTransitions(); passed++;
            CheckStairRampAndSeamTraversal(); passed++;
            CheckPicoSealProtectionUnblock(); passed++;
            CheckCombatPointWalkAndWaistHeight(); passed++;
            CheckWristAnchoredRaysAndPinchLock(); passed++;
            CheckTeleportAcrossDaisSteps(); passed++;
            CheckPicoCaptureTuningRegressions(); passed++;
            CheckLiveCompare0117Replay(); passed++;
            CheckPicoCaptureSessionReplay(); passed++;
            CheckThreeWearersFullCorpusReplay(); passed++;
            return passed;
        }

        static void CheckSettingsValidation()
        {
            var settings = OfficialHandPoseSetup.EnsureProfile();
            Require(settings.Validate() == null, "默认官方基础手形配置必须通过校验");
            Require(settings.picoFistEntryCurl >= 215f && settings.picoFistHoldCurl >= 200f &&
                settings.picoFistHoldCurl <= settings.picoFistEntryCurl &&
                settings.picoPointEntrySeconds >= 0f && settings.picoPointEntrySeconds <= .25f, "PICO握拳与指向入态参数默认值范围正确");
            var clone = UnityEngine.Object.Instantiate(settings);
            try
            {
                clone.picoFistHoldCurl = clone.picoFistEntryCurl + 5f;
                Require(clone.Validate() != null, "保持角高于进入角应被校验拒绝");
            }
            finally { UnityEngine.Object.DestroyImmediate(clone); }
        }

        static void CheckPicoFistEntryAndHysteresis()
        {
            var settings = OfficialHandPoseSetup.EnsureProfile();
            var pico = new OfficialHandPoseDetector(settings);
            var quest = new OfficialHandPoseDetector(settings);

            // Real PICO fist: Index/Middle >= 245, Ring 247, Pinky 242 (below Meta's 245 Closed edge).
            double t = 10.0;
            for (int i = 0; i < 4; i++, t += 0.025)
            {
                var (frame, feats) = SyntheticCurls(t, 252f, 253f, 247f, 242f);
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true, rightPartialEvidence: true);
                quest.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: false, rightPartialEvidence: false);
            }
            Require(pico.Left.valid && pico.Left.closed && !pico.Left.open && !pico.Left.navigationPointing,
                "PICO左手实机握拳(小指242度)应确认closed，实际：" + pico.Left.detail);
            Require(!quest.Left.closed, "Non-PICO/Quest路径应保持严格四指245度Closed，不得被PICO调校影响");
            Require(!pico.Right.closed, "右手投掷/非导航手不得应用左手PICO宽松握拳");

            // Hysteresis: brief dip to 230 deg on ring and 215 deg on pinky while holding fist must keep closed.
            for (int i = 0; i < 4; i++, t += 0.025)
            {
                var (frame, feats) = SyntheticCurls(t, 232f, 234f, 230f, 215f);
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
                Require(pico.Left.closed, "握拳保持滞回区(食中无>=228度,小指>=210度)不应闪断");
            }

            // Opening hand must immediately release closed and report open/releaseOpen.
            for (int i = 0; i < 4; i++, t += 0.025)
            {
                var (frame, feats) = SyntheticCurls(t, 180f, 180f, 179f, 181f);
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
            }
            Require(!pico.Left.closed && pico.Left.open && pico.Left.releaseOpen, "张手后必须立即退出握拳并确认张掌");
        }

        static void CheckPicoSealNoFalseFist()
        {
            var settings = OfficialHandPoseSetup.EnsureProfile();
            var pico = new OfficialHandPoseDetector(settings);
            // Tightest seal curl observed in LiveCompare0117 / ThreeWearers (矩印 ~220-230 deg).
            double t = 20.0;
            for (int i = 0; i < 8; i++, t += 0.025)
            {
                var (frame, feats) = SyntheticCurls(t, 226f, 230f, 226f, 222f);
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
                Require(!pico.Left.closed, "矩印弯曲角(222-230度)不得误判为握拳");
            }
        }

        static void CheckPicoPalmDownFlexionFistAndPointing()
        {
            var settings = OfficialHandPoseSetup.EnsureProfile();
            var pico = new OfficialHandPoseDetector(settings);
            var quest = new OfficialHandPoseDetector(settings);

            // 1) Palm-down pointing where fingertip occlusion shifts Index Curl to 204 deg (Neutral) while Index Flexion stays straight (~188 deg).
            double t = 25.0;
            for (int i = 0; i < 4; i++, t += 0.025)
            {
                var (frame, feats) = SyntheticCurlsAndFlexion(t,
                    new[] { 204f, 220f, 225f, 225f },
                    new[] { 188f, 236f, 240f, 240f });
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
                quest.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: false);
            }
            Require(pico.Left.navigationPointing && !pico.Left.closed,
                "PICO掌心朝下指向(Curl半弯但食指Flexion伸直)应维持navigationPointing，实际=" + pico.Left.detail);
            Require(!quest.Left.navigationPointing, "Quest严格路径不得因PICO背侧Flexion改变判定");

            // 2) Transition palm-down into fist where fingertips stay occluded (Curl 214-224 deg, missing Pinky),
            //    while dorsal knuckle Flexion reaches real fist range (>=242 deg Middle/Ring).
            for (int i = 0; i < 3; i++, t += 0.025)
            {
                var (frame, feats) = SyntheticCurlsAndFlexion(t,
                    new[] { 218f, 222f, 214f, float.NaN },
                    new[] { 239f, 250f, 260f, 248f });
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
            }
            Require(pico.Left.closed && !pico.Left.open && !pico.Left.navigationPointing,
                "PICO掌心朝下指尖遮挡握拳(靠Flexion握拳区)应立即进入closed，实际=" + pico.Left.detail);

            // 3) Empirical 矩印 max Flexion (238.8 / 235.4 / 231.7) must NEVER trigger dorsal fist.
            var sealCheck = new OfficialHandPoseDetector(settings);
            for (int i = 0; i < 6; i++, t += 0.025)
            {
                var (frame, feats) = SyntheticCurlsAndFlexion(t,
                    new[] { 216f, 222f, 218f, 215f },
                    new[] { 238f, 235f, 231f, 225f });
                sealCheck.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
                Require(!sealCheck.Left.closed, "矩印实机最大Flexion不得误触发背侧握拳");
            }
        }

        static void CheckPicoPointingJitterAndOcclusion()
        {
            var settings = OfficialHandPoseSetup.EnsureProfile();
            var pico = new OfficialHandPoseDetector(settings);
            double t = 30.0;

            // Enter natural index pointing.
            for (int i = 0; i < 4; i++, t += 0.025)
            {
                var (frame, feats) = SyntheticCurls(t, 178f, 212f, 240f, 246f);
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
            }
            Require(pico.Left.navigationPointing && !pico.Left.closed, "自然指向应进入navigationPointing");

            // Brief middle-finger jitter to Open (180 deg) for 75ms (< picoPointSustainSeconds 120ms) while ring+pinky stay curled.
            for (int i = 0; i < 3; i++, t += 0.025)
            {
                var (frame, feats) = SyntheticCurls(t, 178f, 180f, 240f, 246f);
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
                Require(pico.Left.navigationPointing, "指向中短暂中指抖动(<=120ms)不应误停");
            }

            // Middle finger occluded/untracked while index straight and ring+pinky bent.
            for (int i = 0; i < 3; i++, t += 0.025)
            {
                var (frame, feats) = SyntheticCurls(t, 178f, float.NaN, 240f, 246f);
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
                Require(pico.Left.valid && pico.Left.navigationPointing, "中指特征暂缺但无名指与小指弯曲时应维持指向");
            }

            // Deliberate 3-finger release (Index/Middle/Pinky Open, Ring Neutral) must NOT sustain pointing.
            for (int i = 0; i < 4; i++, t += 0.025)
            {
                var (frame, feats) = SyntheticCurls(t, 178f, 180f, 205f, 180f);
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
            }
            Require(!pico.Left.navigationPointing && pico.Left.releaseOpen, "三指伸直张手必须立即退出指向");
        }

        static void CheckLocomotionStateTransitions()
        {
            var root = new GameObject("PICO移动状态检查");
            try
            {
                root.transform.position = new Vector3(400f, 0f, 400f);
                var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ground.transform.SetParent(root.transform, false);
                ground.transform.localPosition = new Vector3(0f, -0.1f, 0f);
                ground.transform.localScale = new Vector3(20f, 0.2f, 20f);
                var rig = new GameObject("Rig");
                rig.transform.SetParent(root.transform, false);
                var head = new GameObject("Head");
                head.transform.SetParent(rig.transform, false);
                head.transform.localPosition = Vector3.up * 1.6f;
                var move = rig.AddComponent<RpgLocomotionController>();
                move.rigRoot = rig.transform;
                move.head = head.transform;
                move.encounterModesEnabled = true;
                move.useRayNavigation = true;
                move.SetEncounterCombat(false);
                Physics.SyncTransforms();

                double t = 1.0;
                void Feed(bool point, bool closed, bool open, bool pico, bool closeHands = false)
                {
                    t += 0.02;
                    var hp = head.transform.position;
                    var lw = hp + new Vector3(-0.25f, -0.25f, 0.25f);
                    var rw = closeHands ? lw + new Vector3(0.10f, 0f, 0f) : hp + new Vector3(0.25f, -0.25f, 0.25f);
                    move.ProcessInput(new NavigationHandInput
                    {
                        leftValid = true, rightValid = true,
                        leftObserved = t, rightObserved = t,
                        leftWrist = lw, leftIndex = lw + Vector3.forward * 0.08f,
                        rightWrist = rw,
                        leftNavigationPointing = point,
                        leftClosed = closed,
                        leftOpen = open,
                        leftPartialEvidence = pico,
                        leftRayValid = point,
                        leftRayOrigin = lw + Vector3.forward * 0.08f,
                        leftRayDirection = Vector3.forward,
                        leftFistDirection = closed ? Vector3.forward : Vector3.zero,
                    }, false, false, t);
                }

                // 1) Idle fist must never start sprint.
                Vector3 start = rig.transform.position;
                Feed(false, true, false, pico: true);
                Require(!move.NavigationActive && rig.transform.position == start, "静止时直接握拳不得起跑");

                // 2) Point -> 80ms intermediate neutral (no stutter) -> Fist sprint.
                for (int i = 0; i < 6; i++) Feed(true, false, false, pico: true);
                float walkZ = rig.transform.position.z - start.z;
                Require(move.NavigationActive && walkZ > 0.05f, "左食指指向应正常行走");
                for (int i = 0; i < 4; i++)
                {
                    Feed(false, false, false, pico: true);
                    Require(move.NavigationActive, "PICO指向转握拳短暂中间帧(<=120ms)不应断步抖动");
                }
                Vector3 beforeSprint = rig.transform.position;
                for (int i = 0; i < 5; i++) Feed(false, true, false, pico: true);
                float sprintZ = rig.transform.position.z - beforeSprint.z;
                Require(move.NavigationActive && move.Status == "握拳快跑" && sprintZ > move.exploreSpeed * 0.08f * 1.4f,
                    $"指向经中间态转握拳应顺滑进入快跑，实际状态={move.Status} 位移={sprintZ:F4}");

                // 3) Open hand stops immediately and clears sprint eligibility.
                Feed(false, false, true, pico: true);
                Vector3 stopped = rig.transform.position;
                Require(!move.NavigationActive, "张手应立即停止快跑");
                Feed(false, true, false, pico: true);
                Require(!move.NavigationActive && rig.transform.position == stopped, "张手停下后直接握拳不得重新起跑");

                // 4) Seal protection stops walking cleanly when hands come together.
                for (int i = 0; i < 4; i++) Feed(true, false, false, pico: true);
                Require(move.NavigationActive, "再次指向应恢复行走");
                Feed(true, false, false, pico: true, closeHands: true);
                Require(move.SealProtectionActive && !move.NavigationActive, "双手靠近结印保护必须立即停止移动");

                // 5) Non-PICO/Quest path has zero graceWalk (stops on intermediate neutral frame).
                move.ResetInput();
                for (int i = 0; i < 4; i++) Feed(true, false, false, pico: false);
                Require(move.NavigationActive, "Quest路径正常指向行走");
                Feed(false, false, false, pico: false);
                Require(!move.NavigationActive, "Non-PICO路径不得启用PICO抖动延续");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void CheckStairRampAndSeamTraversal()
        {
            var root = new GameObject("PICO台阶接缝坡道检查");
            try
            {
                root.transform.position = new Vector3(450f, 0f, 450f);

                // Start slab covering Z=-2.0..1.00, leaving an actual 4cm seam crack at Z=1.00..1.04.
                var startSlab = GameObject.CreatePrimitive(PrimitiveType.Cube);
                startSlab.transform.SetParent(root.transform, false);
                startSlab.transform.localPosition = new Vector3(0f, -0.10f, -0.50f);
                startSlab.transform.localScale = new Vector3(6f, 0.20f, 3.00f);

                // Base courtyard slab extending under the ramp and stairs from Z=1.04..10.04 (overlapping slab case).
                var baseFloor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                baseFloor.transform.SetParent(root.transform, false);
                baseFloor.transform.localPosition = new Vector3(0f, -0.10f, 5.54f);
                baseFloor.transform.localScale = new Vector3(6f, 0.20f, 9.00f);

                // Raised 1cm slab lip at Z=1.04..2.96.
                var slabB = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slabB.transform.SetParent(root.transform, false);
                slabB.transform.localPosition = new Vector3(0f, -0.09f, 2.00f);
                slabB.transform.localScale = new Vector3(4f, 0.20f, 1.92f);

                // 12-degree ramp sitting on top of baseFloor (y = 0 -> 0.85m over 4m run).
                var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ramp.transform.SetParent(root.transform, false);
                ramp.transform.localPosition = new Vector3(0f, 0.30f, 5.0f);
                ramp.transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
                ramp.transform.localScale = new Vector3(3f, 0.20f, 4.2f);

                // Two 0.16m stair steps at X=+2.0 (separate lane).
                var step1 = GameObject.CreatePrimitive(PrimitiveType.Cube);
                step1.transform.SetParent(root.transform, false);
                step1.transform.localPosition = new Vector3(2.0f, 0.08f, 1.5f);
                step1.transform.localScale = new Vector3(1.5f, 0.16f, 0.6f);

                var rig = new GameObject("Rig");
                rig.transform.SetParent(root.transform, false);
                var head = new GameObject("Head");
                head.transform.SetParent(rig.transform, false);
                head.transform.localPosition = Vector3.up * 1.6f;

                var move = rig.AddComponent<RpgLocomotionController>();
                move.rigRoot = rig.transform;
                move.head = head.transform;
                move.encounterModesEnabled = true;
                move.useRayNavigation = true;
                move.exploreSpeed = 1.25f;
                move.SetEncounterCombat(false);
                Physics.SyncTransforms();

                double t = 1.0;
                for (int i = 0; i < 160; i++)
                {
                    t += 0.03;
                    Vector3 hp = head.transform.position;
                    Vector3 lw = hp + new Vector3(-0.25f, -0.25f, 0.25f);
                    move.ProcessInput(new NavigationHandInput
                    {
                        leftValid = true, rightValid = true,
                        leftObserved = t, rightObserved = t,
                        leftWrist = lw, leftIndex = lw + Vector3.forward * 0.08f,
                        rightWrist = hp + new Vector3(0.25f, -0.25f, 0.25f),
                        leftNavigationPointing = true,
                        leftPartialEvidence = true,
                        leftRayValid = true,
                        leftRayOrigin = lw + Vector3.forward * 0.08f,
                        leftRayDirection = Vector3.forward,
                    }, false, false, t);
                }

                float localZ = rig.transform.localPosition.z;
                float localY = rig.transform.localPosition.y;
                Require(localZ > 4.5f && localY > 0.35f,
                    $"沿地砖接缝踏上叠加斜坡应顺畅爬升不卡住，实际 localPos=({rig.transform.localPosition.x:F2}, {localY:F2}, {localZ:F2}), status={move.Status}");

                // Also verify stepping directly onto a 0.16m stair tread.
                move.ResetInput();
                rig.transform.localPosition = new Vector3(2.0f, 0f, 0.95f);
                Physics.SyncTransforms();
                for (int i = 0; i < 20; i++)
                {
                    t += 0.03;
                    Vector3 hp = head.transform.position;
                    Vector3 lw = hp + new Vector3(-0.25f, -0.25f, 0.25f);
                    move.ProcessInput(new NavigationHandInput
                    {
                        leftValid = true, rightValid = true,
                        leftObserved = t, rightObserved = t,
                        leftWrist = lw, leftIndex = lw + Vector3.forward * 0.08f,
                        rightWrist = hp + new Vector3(0.25f, -0.25f, 0.25f),
                        leftNavigationPointing = true,
                        leftPartialEvidence = true,
                        leftRayValid = true,
                        leftRayOrigin = lw + Vector3.forward * 0.08f,
                        leftRayDirection = Vector3.forward,
                    }, false, false, t);
                }
                Require(rig.transform.localPosition.z > 1.30f && rig.transform.localPosition.y >= 0.14f,
                    $"0.16m 台阶应跨步登顶，实际 localPos=({rig.transform.localPosition.x:F2}, {rig.transform.localPosition.y:F2}, {rig.transform.localPosition.z:F2})");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void CheckPicoSealProtectionUnblock()
        {
            // A) PICO: separating hands while still moving (>3.5cm/frame) must clear SealProtection after sealReleaseSeconds.
            var picoState = new RpgGestureState();
            var questState = new RpgGestureState();
            double t = 1.0;
            NavigationHandInput Pair(double now, float sep, float offsetX, bool pico, bool leftValid = true, bool rightValid = true) => new NavigationHandInput
            {
                leftValid = leftValid, rightValid = rightValid,
                leftObserved = now, rightObserved = now,
                leftWrist = new Vector3(offsetX - sep * 0.5f, 1.2f, 0.4f),
                leftIndex = new Vector3(offsetX - sep * 0.5f, 1.2f, 0.48f),
                rightWrist = new Vector3(offsetX + sep * 0.5f, 1.2f, 0.4f),
                leftPartialEvidence = pico,
            };
            picoState.Process(Pair(t, 0.16f, 0f, true), Vector3.forward, false, false, t);
            questState.Process(Pair(t, 0.16f, 0f, false), Vector3.forward, false, false, t);
            Require(picoState.SealProtectionActive && questState.SealProtectionActive, "双腕靠近应进入结印保护");
            for (int i = 1; i <= 8; i++)
            {
                t += 0.04;
                picoState.Process(Pair(t, 0.45f, i * 0.05f, true), Vector3.forward, false, false, t);
                questState.Process(Pair(t, 0.45f, i * 0.05f, false), Vector3.forward, false, false, t);
            }
            Require(!picoState.SealProtectionActive, "PICO双手分开>=0.34m且移动时应在0.18s后解除结印保护");
            Require(questState.SealProtectionActive, "Non-PICO/Quest移动分手仍保持严格静止解除规则");

            // B) PICO: right hand dropping out of FOV after a seal must clear SealProtection after >=0.35s so left-hand walk/sprint unblocks.
            t += 0.04;
            picoState.Process(Pair(t, 0.16f, 0f, true), Vector3.forward, false, false, t);
            Require(picoState.SealProtectionActive, "重新靠近应再次进入结印保护");
            for (int i = 1; i <= 10; i++)
            {
                t += 0.04;
                picoState.Process(Pair(t, 0.45f, 0f, true, leftValid: true, rightValid: false), Vector3.forward, false, false, t);
            }
            Require(!picoState.SealProtectionActive, "PICO右手离视野>=0.35s后必须解除结印保护，避免死锁左手行走/快跑");

            // C) PICO: left hand dropping out of FOV must NOT clear SealProtection (keeps right dodge protected).
            t += 0.04;
            picoState.Process(Pair(t, 0.16f, 0f, true), Vector3.forward, false, false, t);
            for (int i = 1; i <= 10; i++)
            {
                t += 0.04;
                picoState.Process(Pair(t, 0.45f, 0f, true, leftValid: false, rightValid: true), Vector3.forward, false, false, t);
            }
            Require(picoState.SealProtectionActive, "左手离视野不得解除结印保护");
        }

        static void CheckCombatPointWalkAndWaistHeight()
        {
            var root = new GameObject("PICO战斗步行与腰部腕高检查");
            try
            {
                root.transform.position = new Vector3(440f, 0f, 440f);
                var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ground.transform.SetParent(root.transform, false);
                ground.transform.localPosition = new Vector3(0f, -0.1f, 0f);
                ground.transform.localScale = new Vector3(20f, 0.2f, 20f);
                var rig = new GameObject("Rig");
                rig.transform.SetParent(root.transform, false);
                var head = new GameObject("Head");
                head.transform.SetParent(rig.transform, false);
                head.transform.localPosition = Vector3.up * 1.6f;
                var move = rig.AddComponent<RpgLocomotionController>();
                move.rigRoot = rig.transform;
                move.head = head.transform;
                move.encounterModesEnabled = true;
                move.useRayNavigation = true;
                move.SetEncounterCombat(false);
                Physics.SyncTransforms();

                double t = 1.0;
                void Feed(bool point, bool closed, float dropBelowHead, bool pico)
                {
                    t += 0.02;
                    var hp = head.transform.position;
                    var lw = hp + new Vector3(-0.25f, -dropBelowHead, 0.25f);
                    var rw = hp + new Vector3(0.25f, -0.35f, 0.25f);
                    move.ProcessInput(new NavigationHandInput
                    {
                        leftValid = true, rightValid = true,
                        leftObserved = t, rightObserved = t,
                        leftWrist = lw, leftIndex = lw + Vector3.forward * 0.08f,
                        rightWrist = rw,
                        leftNavigationPointing = point,
                        leftClosed = closed,
                        leftPartialEvidence = pico,
                        leftRayValid = point,
                        leftRayOrigin = lw + Vector3.forward * 0.08f,
                        leftRayDirection = Vector3.forward,
                        leftFistDirection = closed ? Vector3.forward : Vector3.zero,
                    }, false, false, t);
                }

                // 1) Walk at natural waist height (-0.72m) on PICO, enter combat seamlessly without needNeutral freeze, then fist sprint!
                Vector3 start = rig.transform.position;
                for (int i = 0; i < 5; i++) Feed(true, false, 0.72f, pico: true);
                Require(move.NavigationActive && rig.transform.position.z > start.z + 0.04f,
                    "PICO腰部腕高(-0.72m)应可正常行走，实际状态=" + move.Status);
                move.SetEncounterCombat(true);
                Vector3 atCombat = rig.transform.position;
                for (int i = 0; i < 5; i++) Feed(true, false, 0.72f, pico: true);
                Require(move.EncounterCombat && move.NavigationActive && rig.transform.position.z > atCombat.z + 0.04f,
                    "PICO同为PointWalk进入战斗应可继续行走，不应卡在等待有效收指，实际状态=" + move.Status);
                Vector3 beforeSprint = rig.transform.position;
                for (int i = 0; i < 5; i++) Feed(false, true, 0.72f, pico: true);
                Require(move.NavigationActive && move.Status == "握拳快跑" && rig.transform.position.z - beforeSprint.z > move.exploreSpeed * 0.08f * 1.4f,
                    "PICO战斗中指向转握拳应可快跑，实际状态=" + move.Status);

                // Seamless sprint retention across exploration <-> combat mode switch.
                move.SetEncounterCombat(false);
                Feed(false, true, 0.72f, pico: true);
                Require(move.NavigationActive && move.Status == "握拳快跑",
                    "快跑中切换探索模式下一帧应无缝维持快跑，实际状态=" + move.Status);
                move.SetEncounterCombat(true);
                Feed(false, true, 0.72f, pico: true);
                Require(move.NavigationActive && move.Status == "握拳快跑",
                    "快跑中切换战斗模式下一帧应无缝维持快跑，实际状态=" + move.Status);

                // 2) Non-PICO/Quest path keeps 0.65m wrist height cutoff.
                move.ResetInput();
                for (int i = 0; i < 4; i++) Feed(true, false, 0.72f, pico: false);
                Require(!move.NavigationActive, "Non-PICO路径应维持原有0.65m腕高下限");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void CheckLiveCompare0117Replay()
        {
            string root = Path.GetFullPath("Library/SealCalibration1128/LiveCompare0117/CompareSessions");
            if (!Directory.Exists(root))
            {
                Debug.LogWarning("[PICO移动检查] 跳过 LiveCompare0117 回放（未找到目录：" + root + "）");
                return;
            }
            var settings = OfficialHandPoseSetup.EnsureProfile();
            int fistTrials = 0, openTrials = 0, fistHoldTotal = 0, fistHoldClosed = 0, openHoldTotal = 0, openHoldOpen = 0;
            foreach (string sessDir in Directory.GetDirectories(root, "compare-*").OrderBy(p => p, StringComparer.Ordinal))
            {
                string eventsPath = Path.Combine(sessDir, "events.jsonl");
                if (!File.Exists(eventsPath)) continue;
                foreach (string line in File.ReadLines(eventsPath))
                {
                    if (!line.Contains("\"trial-complete\"")) continue;
                    var ev = JsonUtility.FromJson<EventRow>(line);
                    if (ev == null || (ev.target != "fist" && ev.target != "natural-open")) continue;
                    string jpath = Path.Combine(sessDir, ev.file);
                    string fpath = Path.Combine(sessDir, ev.featureFile);
                    if (!File.Exists(jpath) || !File.Exists(fpath)) continue;

                    var detector = new OfficialHandPoseDetector(settings);
                    var jlines = File.ReadAllLines(jpath);
                    var flines = File.ReadAllLines(fpath);
                    int n = Math.Min(jlines.Length, flines.Length);
                    double leftOpenExit = double.NaN, firstEnterClosed = double.NaN;
                    int holdFrames = 0, holdClosed = 0, holdOpen = 0, holdNav = 0;

                    for (int i = 0; i < n; i++)
                    {
                        var frame = JsonUtility.FromJson<SealFrame>(jlines[i]);
                        var frow = JsonUtility.FromJson<FeatureRow>(flines[i]);
                        if (frame == null || frow == null) continue;
                        detector.Update(frame, frow.features, frame.time, 0.15, 0.18, leftPartialEvidence: true);
                        var res = detector.Left;
                        string lbl = frame.label ?? "";
                        if (ev.target == "fist" && lbl == "entry/fist")
                        {
                            if (double.IsNaN(leftOpenExit) && !res.open && !res.releaseOpen && res.valid) leftOpenExit = frame.time;
                            if (double.IsNaN(firstEnterClosed) && res.closed) firstEnterClosed = frame.time;
                        }
                        if (lbl == ev.target || lbl == "none/" + ev.target)
                        {
                            holdFrames++;
                            if (res.closed) holdClosed++;
                            if (res.open || res.releaseOpen) holdOpen++;
                            if (res.navigationPointing) holdNav++;
                        }
                    }

                    if (ev.target == "fist")
                    {
                        fistTrials++; fistHoldTotal += holdFrames; fistHoldClosed += holdClosed;
                        Require(holdFrames > 0 && holdClosed == holdFrames && holdOpen == 0 && holdNav == 0,
                            $"LiveCompare0117 fist Hold 必须100%识别为closed：{ev.file} closed={holdClosed}/{holdFrames} open={holdOpen} nav={holdNav}");
                        if (ev.file.Contains("171002-7273ddc8"))
                        {
                            double dt = firstEnterClosed - leftOpenExit;
                            Require(double.IsFinite(dt) && dt <= 0.30,
                                $"S1T7(实机小指243度)从离张手到进入closed耗时应<=0.30s，实际={dt:F3}s");
                        }
                    }
                    else
                    {
                        openTrials++; openHoldTotal += holdFrames; openHoldOpen += holdOpen;
                        Require(holdFrames > 0 && holdOpen == holdFrames && holdClosed == 0 && holdNav == 0,
                            $"LiveCompare0117 natural-open Hold 必须100%识别为open且0误触发：{ev.file} open={holdOpen}/{holdFrames} closed={holdClosed} nav={holdNav}");
                    }
                }
            }
            Require(fistTrials == 4 && openTrials == 4, $"应回放全部4组fist与4组natural-open，实际 fist={fistTrials} open={openTrials}");
            Debug.Log($"[PICO移动检查] LiveCompare0117 回放通过：fist Hold {fistHoldClosed}/{fistHoldTotal} closed，natural-open Hold {openHoldOpen}/{openHoldTotal} open。");
        }

        static void CheckPicoCaptureTuningRegressions()
        {
            var settings = OfficialHandPoseSetup.EnsureProfile();
            var pico = new OfficialHandPoseDetector(settings);
            var quest = new OfficialHandPoseDetector(settings);
            double t = 40.0;

            // 1) Relaxed hanging hand (Curl ~198-204 across all fingers) must NEVER trigger pointing.
            for (int i = 0; i < 6; i++, t += 0.02)
            {
                var (frame, feats) = SyntheticCurlsAndFlexion(t,
                    new[] { 198f, 203f, 204f, 198f },
                    new[] { 200f, 208f, 212f, 220f });
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
                Require(!pico.Left.navigationPointing && !pico.Left.closed, "自然下垂微弯手型不得误触发指向或握拳");
            }

            // 2) Brief 33ms open->fist transition flicker (Curl [194,222,219,212], Flex [207,233,240,244]) must NEVER enter walk.
            for (int i = 0; i < 3; i++, t += 0.011)
            {
                var (frame, feats) = SyntheticCurlsAndFlexion(t,
                    new[] { 194f, 222f, 219f, 212f },
                    new[] { 207f, 233f, 240f, 244f });
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
                Require(!pico.Left.navigationPointing, "抓握过渡期短暂中指抢跑不得误入步行");
            }

            // 3) Real palm-up natural fist (middle 241 < 245, pinky 219, Flex [220,227,236,235]) enters closed on PICO only.
            t += 0.25;
            pico.Reset();
            quest.Reset();
            for (int i = 0; i < 4; i++, t += 0.025)
            {
                var (frame, feats) = SyntheticCurlsAndFlexion(t,
                    new[] { 249f, 241f, 236f, 219f },
                    new[] { 220f, 227f, 236f, 235f });
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
                quest.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: false);
            }
            Require(pico.Left.closed && !pico.Left.navigationPointing, "掌心朝上自然握拳(中指241/小指219)在PICO路径应确认closed");
            Require(!quest.Left.closed, "Non-PICO/Quest路径不得放宽自然握拳门槛");

            // 4) Tight semi-curled negative (Curl [238,248,241,229], Flex [210,229,236,243]) must be rejected.
            t += 0.25;
            pico.Reset();
            for (int i = 0; i < 5; i++, t += 0.025)
            {
                var (frame, feats) = SyntheticCurlsAndFlexion(t,
                    new[] { 238f, 248f, 241f, 229f },
                    new[] { 210f, 229f, 236f, 243f });
                pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
                Require(!pico.Left.closed && !pico.Left.navigationPointing, "较紧半握负样本不得误触发握拳或指向");
            }

            // 5) PICO brief tracking dropout (0.27s) during point->fist stops cleanly while lost, then resumes sprint on fist recovery.
            var root = new GameObject("PICO短时丢追踪恢复快跑检查");
            try
            {
                root.transform.position = new Vector3(480f, 0f, 480f);
                var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ground.transform.SetParent(root.transform, false);
                ground.transform.localPosition = new Vector3(0f, -0.1f, 0f);
                ground.transform.localScale = new Vector3(20f, 0.2f, 20f);
                var rig = new GameObject("Rig");
                rig.transform.SetParent(root.transform, false);
                var head = new GameObject("Head");
                head.transform.SetParent(rig.transform, false);
                head.transform.localPosition = Vector3.up * 1.6f;
                var move = rig.AddComponent<RpgLocomotionController>();
                move.rigRoot = rig.transform;
                move.head = head.transform;
                move.encounterModesEnabled = true;
                move.useRayNavigation = true;
                move.SetEncounterCombat(false);
                Physics.SyncTransforms();

                double mt = 5.0;
                void FeedCtrl(bool point, bool closed, bool fresh, bool picoMode)
                {
                    mt += 0.03;
                    var hp = head.transform.position;
                    var lw = hp + new Vector3(-0.22f, -0.25f, 0.25f);
                    var rw = hp + new Vector3(0.25f, -0.25f, 0.25f);
                    move.ProcessInput(new NavigationHandInput
                    {
                        leftValid = fresh, rightValid = true,
                        leftObserved = fresh ? mt : mt - 0.25, rightObserved = mt,
                        leftWrist = lw, leftIndex = lw + Vector3.forward * 0.08f,
                        rightWrist = rw,
                        leftNavigationPointing = point,
                        leftClosed = closed,
                        leftPartialEvidence = picoMode,
                        leftRayValid = point,
                        leftRayOrigin = lw + Vector3.forward * 0.08f,
                        leftRayDirection = Vector3.forward,
                        leftFistDirection = closed ? Vector3.forward : Vector3.zero,
                    }, false, false, mt);
                }

                for (int i = 0; i < 4; i++) FeedCtrl(true, false, true, true);
                Require(move.NavigationActive, "指向行走应先激活");
                Vector3 atDrop = rig.transform.position;
                for (int i = 0; i < 9; i++) FeedCtrl(false, false, false, true); // 0.27s tracking blip
                Require(!move.NavigationActive && rig.transform.position == atDrop, "PICO丢追踪期间必须立即停步");
                for (int i = 0; i < 3; i++) FeedCtrl(false, true, true, true);
                Require(move.NavigationActive && move.Status == "握拳快跑",
                    "PICO握拳0.27s短暂遮挡恢复后应在窗口内无缝接回快跑，实际=" + move.Status);

                // Non-PICO must still clear lastPointAt across tracking loss.
                move.ResetInput();
                for (int i = 0; i < 4; i++) FeedCtrl(true, false, true, false);
                FeedCtrl(false, false, false, false);
                FeedCtrl(false, true, true, false);
                Require(!move.NavigationActive, "Non-PICO路径丢追踪后原地握拳不得重新起跑");

                // 6) R7: Relaxed-tip straight-knuckle pointing (Flex 180 <= 184, Curl 210 <= 214) + clench bridge.
                pico.Reset();
                t = 50.0;
                for (int i = 0; i < 4; i++, t += 0.025)
                {
                    var (frame, feats) = SyntheticCurlsAndFlexion(t,
                        new[] { 210f, 244f, 236f, 224f },
                        new[] { 180f, 226f, 236f, 245f });
                    pico.Update(frame, feats, t, 0.15, 0.18, leftPartialEvidence: true);
                }
                Require(pico.Left.navigationPointing, "掌背关节伸直(Flex 180)仅指尖微弯(Curl 210)仍应维持前指行走");

                // 0.30s clench transition between pointing and fist must stay moving via clench bridge (<= 0.38s).
                move.ResetInput();
                for (int i = 0; i < 6; i++) FeedCtrl(true, false, true, true);
                for (int i = 0; i < 9; i++)
                {
                    mt += 0.03;
                    var hp = head.transform.position;
                    var lw = hp + new Vector3(-0.22f, -0.25f, 0.25f);
                    var rw = hp + new Vector3(0.25f, -0.25f, 0.25f);
                    move.ProcessInput(new NavigationHandInput
                    {
                        leftValid = true, rightValid = true,
                        leftObserved = mt, rightObserved = mt,
                        leftWrist = lw, leftIndex = lw + Vector3.forward * 0.08f,
                        rightWrist = rw,
                        leftPartialEvidence = true, leftClenching = true
                    }, false, false, mt);
                    Require(move.NavigationActive, "指向转握拳 0.27s 主动卷指桥接期内不应卡停");
                }
                FeedCtrl(false, true, true, true);
                Require(move.NavigationActive && move.Status == "握拳快跑",
                    "卷指桥接结束后合拳应直接进入快跑，实际=" + move.Status);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void CheckPicoCaptureSessionReplay()
        {
            string[] baseFiles =
            {
                Path.GetFullPath("Logs/LocomotionCapture/session_20261201_214435.jsonl"),
                Path.GetFullPath("Logs/LocomotionCapture/session_20261201_215204.jsonl")
            };
            string thirdFile = Path.GetFullPath("Logs/LocomotionCapture/session_20261202_042634.jsonl");
            if (baseFiles.Any(f => !File.Exists(f)))
            {
                Debug.LogWarning("[PICO移动检查] 跳过 LocomotionCapture 实机回放（缺少采集文件）");
                return;
            }
            var files = new List<string>(baseFiles);
            if (File.Exists(thirdFile)) files.Add(thirdFile);
            var settings = OfficialHandPoseSetup.EnsureProfile();
            var eval = new NarutoVR.SealCombat.Diagnostics.LocomotionCaptureEvaluator(settings);
            int idleTotal = 0, idleFalse = 0, stopOpenTotal = 0, stopOpenFalseWalk = 0, stopOpenFalseSprint = 0;
            int walkTotal = 0, walkHit = 0, sprintTotal = 0, sprintHit = 0;
            int thirdSprintHit = 0;
            int sprintWalkHit = 0, fistNoEntry = 0, midStutters = 0;
            foreach (string file in files)
            {
                bool isThird = string.Equals(Path.GetFullPath(file), thirdFile, StringComparison.OrdinalIgnoreCase);
                int prevTrial = -1;
                var sprintTrialStates = new Dictionary<string, List<string>>();
                foreach (string line in File.ReadLines(file))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var row = JsonUtility.FromJson<NarutoVR.SealCombat.Diagnostics.LocomotionCaptureRecord>(line);
                    if (row == null || row.left == null) continue;
                    if (row.trialIndex != prevTrial) { eval.Reset(); prevTrial = row.trialIndex; }
                    var feats = new List<SealFeature>(8);
                    for (int i = 0; i < 4; i++)
                    {
                        string finger = ((HandFinger)(i + 1)).ToString();
                        bool cv = row.left.curlValid != null && row.left.curlValid.Length > i && row.left.curlValid[i];
                        bool fv = row.left.flexionValid != null && row.left.flexionValid.Length > i && row.left.flexionValid[i];
                        float cval = row.left.curl != null && row.left.curl.Length > i ? row.left.curl[i] : 0f;
                        float fval = row.left.flexion != null && row.left.flexion.Length > i ? row.left.flexion[i] : 0f;
                        feats.Add(new SealFeature("L." + finger + ".Curl", "deg", cval, cv, cv));
                        feats.Add(new SealFeature("L." + finger + ".Flexion", "deg", fval, fv, fv));
                    }
                    var frame = new SealFrame { time = row.timestamp, source = "OpenXR / XR Hands / PICO" };
                    if (row.left.tracked)
                    {
                        var h = frame.left;
                        h.connected = h.tracked = h.fresh = h.highConfidence = h.wristPosesValid = true;
                        h.observedAt = row.timestamp; h.version = (int)(row.timestamp * 1000.0);
                        for (int j = 0; j < h.jointValid.Length; j++) h.jointValid[j] = true;
                        for (int j = 0; j < 5; j++) h.fingerConfidence[j] = true;
                        Vector3 wrist = new(-0.2f, 1.65f - row.left.wristBelowHead, 0.25f);
                        h.joints[(int)HandJointId.HandWristRoot] = new Pose(wrist, Quaternion.identity);
                        Vector3 pn = row.left.palmValid && row.left.palmNormalWorld != null && row.left.palmNormalWorld.Length == 3
                            ? new Vector3(row.left.palmNormalWorld[0], row.left.palmNormalWorld[1], row.left.palmNormalWorld[2])
                            : Vector3.down;
                        Vector3 u = Vector3.forward;
                        Vector3 v = Vector3.right;
                        if (pn.sqrMagnitude > 0.01f)
                        {
                            pn.Normalize();
                            u = (Mathf.Abs(pn.z) < 0.9f ? Vector3.ProjectOnPlane(Vector3.forward, pn) : Vector3.ProjectOnPlane(Vector3.right, pn)).normalized;
                            v = Vector3.Cross(pn, u).normalized;
                        }
                        Vector3 idx1 = wrist + u * 0.06f - v * 0.03f;
                        h.joints[(int)HandJointId.HandIndex1] = new Pose(idx1, Quaternion.identity);
                        h.joints[(int)HandJointId.HandPinky1] = new Pose(wrist + u * 0.06f + v * 0.03f, Quaternion.identity);
                        h.joints[(int)HandJointId.HandMiddle1] = new Pose(wrist + u * 0.06f - v * 0.01f, Quaternion.identity);
                        Vector3 aimDir = TryHorizontalDir(u);
                        h.joints[(int)HandJointId.HandIndex2] = new Pose(idx1 + aimDir * 0.03f, Quaternion.identity);
                        h.joints[(int)HandJointId.HandIndex3] = new Pose(idx1 + aimDir * 0.06f, Quaternion.identity);
                        h.joints[(int)HandJointId.HandIndexTip] = new Pose(idx1 + aimDir * 0.09f, Quaternion.identity);
                    }
                    var outRec = eval.Evaluate(frame, feats, null, new Vector3(0f, 1.65f, 0f), Vector3.forward, 0f, 0f, picoMode: true, now: row.timestamp);
                    if (row.trialPhase != "record" || row.locomotionState == "seal_protection") continue;
                    string st = outRec.locomotionState;
                    if (row.label == "idle_chest" || row.label == "idle_waist" || row.label == "idle_semi_curled")
                    {
                        idleTotal++;
                        if (st == "walk" || st == "sprint") idleFalse++;
                    }
                    else if (row.label == "stop_open_hand")
                    {
                        if (!isThird)
                        {
                            idleTotal++;
                            if (st == "walk" || st == "sprint") idleFalse++;
                        }
                        else
                        {
                            // In session 042634 stop_open_hand, the user also performed explicit point->open->fist sequences.
                            stopOpenTotal++;
                            if (st == "walk") stopOpenFalseWalk++;
                            if (st == "sprint") stopOpenFalseSprint++;
                        }
                    }
                    else if (row.label == "walk_palm_up" || row.label == "walk_palm_down")
                    {
                        walkTotal++;
                        if (st == "walk") walkHit++;
                    }
                    else if (row.label == "sprint_point_to_fist_up" || row.label == "sprint_point_to_fist_down")
                    {
                        sprintTotal++;
                        if (st == "sprint") { sprintHit++; if (isThird) thirdSprintHit++; }
                        else if (st == "walk") sprintWalkHit++;
                        else if (st == "fist_no_entry") fistNoEntry++;
                        if (!sprintTrialStates.TryGetValue(row.label, out var seq))
                            sprintTrialStates[row.label] = seq = new List<string>();
                        if (seq.Count == 0 || seq[seq.Count - 1] != st) seq.Add(st);
                    }
                }
                foreach (var seq in sprintTrialStates.Values)
                    for (int i = 1; i < seq.Count - 1; i++)
                        if (seq[i] == "idle" && (seq[i - 1] == "walk" || seq[i - 1] == "sprint") && (seq[i + 1] == "walk" || seq[i + 1] == "sprint"))
                            midStutters++;
            }
            Require(idleFalse == 0 && stopOpenFalseSprint == 0, $"实机闲置/停步样本必须0误触发，实际 idleFalse={idleFalse}/{idleTotal} stopSprint={stopOpenFalseSprint}/{stopOpenTotal}");
            Require(walkHit >= (int)(walkTotal * 0.90f), $"实机步行(掌心朝上/下)召回过低：{walkHit}/{walkTotal}");
            Require(sprintHit >= (int)(sprintTotal * 0.40f), $"实机指转握拳冲刺过低：{sprintHit}/{sprintTotal}");
            if (File.Exists(thirdFile)) Require(thirdSprintHit >= 1000, $"第3次采集掌背宽松握拳冲刺召回过低：{thirdSprintHit}/1800");
            Require(fistNoEntry == 0, $"实机指转握拳不得漏触成 fist_no_entry，实际={fistNoEntry}");
            Require(midStutters == 0, $"实机走跑衔接中不得出现间歇卡停(midStutters)，实际={midStutters}");
            Debug.Log($"[PICO移动检查] 实机 {files.Count} 次采集回放通过：闲置误触 {idleFalse}/{idleTotal}（042634停步快跑误触={stopOpenFalseSprint}/{stopOpenTotal}, walk段落={stopOpenFalseWalk}），步行 {walkHit}/{walkTotal}，快跑={sprintHit}(第3次={thirdSprintHit}) / 衔接步行={sprintWalkHit} (总={sprintTotal})，fist_no_entry={fistNoEntry}，中段卡停={midStutters}。");
        }

        static Vector3 TryHorizontalDir(Vector3 v)
        {
            Vector3 h = new(v.x, 0f, v.z);
            return h.sqrMagnitude > 0.01f ? h.normalized : Vector3.forward;
        }

        static void CheckThreeWearersFullCorpusReplay()
        {
            string root = Path.GetFullPath("Library/SealCalibration1128/ThreeWearers/Five");
            if (!Directory.Exists(root))
            {
                Debug.LogWarning("[PICO移动检查] 跳过 ThreeWearers 全量负样本回放（未找到目录：" + root + "）");
                return;
            }
            var settings = OfficialHandPoseSetup.EnsureProfile();
            var eval = new NarutoVR.SealCombat.Diagnostics.LocomotionCaptureEvaluator(settings);
            int holdTotal = 0, holdFalseWalk = 0, holdFalseSprint = 0;
            int fullTotal = 0, fullFalseWalk = 0, fullFalseSprint = 0;
            int fistHoldTotal = 0, fistHoldClosed = 0, trials = 0;

            foreach (string sessDir in Directory.GetDirectories(root, "native-*").OrderBy(p => p, StringComparer.Ordinal))
            {
                string eventsPath = Path.Combine(sessDir, "events.jsonl");
                if (!File.Exists(eventsPath)) continue;
                foreach (string line in File.ReadLines(eventsPath))
                {
                    if (!line.Contains("\"trial-complete\"")) continue;
                    var ev = JsonUtility.FromJson<EventRow>(line);
                    if (ev == null || string.IsNullOrEmpty(ev.file) || string.IsNullOrEmpty(ev.featureFile)) continue;
                    string jpath = Path.Combine(sessDir, ev.file);
                    string fpath = Path.Combine(sessDir, ev.featureFile);
                    if (!File.Exists(jpath) || !File.Exists(fpath)) continue;

                    trials++;
                    eval.Reset();
                    var jlines = File.ReadAllLines(jpath);
                    var flines = File.ReadAllLines(fpath);
                    int n = Math.Min(jlines.Length, flines.Length);
                    for (int i = 0; i < n; i++)
                    {
                        var frame = JsonUtility.FromJson<SealFrame>(jlines[i]);
                        var frow = JsonUtility.FromJson<FeatureRow>(flines[i]);
                        if (frame == null || frow == null) continue;
                        if (frame.left == null || !frame.left.connected || !frame.left.tracked || !frame.left.fresh || !frame.left.wristPosesValid)
                            continue;
                        Vector3 wrist = frame.left.joints[(int)HandJointId.HandWristRoot].position;
                        Vector3 headPos = wrist + Vector3.up * 0.30f;
                        var outRec = eval.Evaluate(frame, frow.features, null, headPos, Vector3.forward, 0f, 0f, picoMode: true, now: frame.time);
                        string st = outRec.locomotionState;
                        string lbl = frame.label ?? "";
                        bool isHold = lbl == ev.target || lbl == "none/" + ev.target;

                        fullTotal++;
                        if (st == "walk") fullFalseWalk++;
                        else if (st == "sprint") fullFalseSprint++;

                        if (isHold)
                        {
                            holdTotal++;
                            if (st == "walk") holdFalseWalk++;
                            else if (st == "sprint") holdFalseSprint++;
                            if (ev.target == "fist")
                            {
                                fistHoldTotal++;
                                if (outRec.fistPose) fistHoldClosed++;
                            }
                        }
                    }
                }
            }
            Require(trials >= 130, $"应回放 ThreeWearers 全部 134 试次，实际={trials}");
            Require(holdFalseWalk == 0 && holdFalseSprint == 0, $"ThreeWearers 静态握/印 Hold 不得误触发走跑：walk={holdFalseWalk}, sprint={holdFalseSprint}");
            Require(fullFalseSprint == 0, $"ThreeWearers 全程不得误触发快跑：sprint={fullFalseSprint}/{fullTotal}");
            Require(fullFalseWalk * 1000 <= fullTotal, $"ThreeWearers 全程误触步行率应 <=0.10%，实际={fullFalseWalk}/{fullTotal}");
            Debug.Log($"[PICO移动检查] ThreeWearers 全量 {trials} 试次回放通过：Hold 误触 walk={holdFalseWalk}/{holdTotal} sprint={holdFalseSprint}/{holdTotal}，全程误触 walk={fullFalseWalk}/{fullTotal} ({100f * fullFalseWalk / fullTotal:F3}%) sprint={fullFalseSprint}/{fullTotal}，fistHold={fistHoldClosed}/{fistHoldTotal}。");
        }

        static void CheckWristAnchoredRaysAndPinchLock()
        {
            var root = new GameObject("腕部射线与捏合防抖检查") { hideFlags = HideFlags.HideAndDontSave };
            root.SetActive(false);
            try
            {
                var head = new GameObject("Head");
                head.transform.SetParent(root.transform, false);
                head.transform.position = new Vector3(0f, 1.65f, 0f);
                var lab = root.AddComponent<NarutoVR.SealLab.SealLab>();
                var skills = root.AddComponent<SkillInputController>();
                skills.lab = lab;
                var move = root.AddComponent<RpgLocomotionController>();
                move.rigRoot = root.transform;
                move.head = head.transform;
                move.encounterModesEnabled = true;
                move.SetExplorationMode(ExplorationMovement.Teleport);
                var rpg = root.AddComponent<LinearRpgController>();
                rpg.chapter = root.AddComponent<TrainingChapterFlow>();
                ((TrainingChapterFlow)rpg.chapter).rpg = rpg;
                rpg.playerDefinition = AssetDatabase.LoadAssetAtPath<RpgPlayerDefinition>(LinearRpgSceneSetup.TrainingPlayerPath);
                rpg.skills = skills;
                rpg.handTracking = lab;
                rpg.locomotion = move;
                rpg.handPoseSettings = OfficialHandPoseSetup.EnsureProfile();
                rpg.handSampleMaxAge = 1f;

                var frameProp = typeof(NarutoVR.SealLab.SealLab).GetProperty(nameof(lab.Frame));
                double t = Time.realtimeSinceStartupAsDouble - 0.50;
                Vector3 leftWrist = new(-0.22f, 1.32f, 0.24f);
                Vector3 rightWrist = new(0.22f, 1.32f, 0.24f);

                SealFrame MakeFrame(double stamp, Vector3 indexCurlOffset, float pinchDist)
                {
                    var (fr, feats) = SyntheticCurls(stamp, 180f, 250f, 252f, 255f);
                    lab.Features.Clear();
                    lab.Features.AddRange(feats);
                    void Populate(HandSnapshot h, Vector3 wrist, Vector3 idxOffset, float thumbGap)
                    {
                        h.joints[(int)HandJointId.HandWristRoot] = new Pose(wrist, Quaternion.identity);
                        Vector3 idx1 = wrist + new Vector3(-0.02f, 0f, 0.08f) + idxOffset * 0.25f;
                        Vector3 mid1 = wrist + new Vector3(0f, 0f, 0.085f);
                        Vector3 ring1 = wrist + new Vector3(0.02f, 0f, 0.08f);
                        Vector3 pinky1 = wrist + new Vector3(0.04f, 0f, 0.075f);
                        Vector3 idx2 = idx1 + Vector3.forward * 0.035f + idxOffset * 0.5f;
                        Vector3 idxTip = idx2 + Vector3.forward * 0.035f + idxOffset;
                        h.joints[(int)HandJointId.HandIndex1] = new Pose(idx1, Quaternion.identity);
                        h.joints[(int)HandJointId.HandMiddle1] = new Pose(mid1, Quaternion.identity);
                        h.joints[(int)HandJointId.HandRing1] = new Pose(ring1, Quaternion.identity);
                        h.joints[(int)HandJointId.HandPinky1] = new Pose(pinky1, Quaternion.identity);
                        h.joints[(int)HandJointId.HandIndex2] = new Pose(idx2, Quaternion.identity);
                        h.joints[(int)HandJointId.HandIndexTip] = new Pose(idxTip, Quaternion.identity);
                        h.joints[(int)HandJointId.HandThumbTip] = new Pose(idxTip + Vector3.left * thumbGap, Quaternion.identity);
                    }
                    Populate(fr.left, leftWrist, Vector3.zero, 0.07f);
                    Populate(fr.right, rightWrist, indexCurlOffset, pinchDist);
                    return fr;
                }

                // 1) Left teleport/navigation ray originates at leftWrist, NOT leftIndex tip.
                NavigationHandInput nav = default;
                for (int i = 0; i < 6; i++)
                {
                    t += 0.02;
                    frameProp.SetValue(lab, MakeFrame(t, Vector3.zero, 0.07f));
                    nav = rpg.Input.ReadNavigationFrame(t);
                }
                Require(nav.leftRayValid, "左手指向应产出有效导航射线");
                Require(Vector3.Distance(nav.leftRayOrigin, leftWrist) < 0.001f &&
                        Vector3.Distance(nav.leftRayOrigin, nav.leftIndex) > 0.05f,
                    $"左手传送/导航射线起点必须在手腕而非食指尖：origin={nav.leftRayOrigin}, wrist={leftWrist}, tip={nav.leftIndex}");

                // 2) NavigationInputSmoother must preserve wrist origin instead of snapping to leftIndex.
                var smoother = new NavigationInputSmoother();
                var smoothSettings = new NavigationSmoothingSettings { enabled = true };
                var smoothed = smoother.Process(nav, smoothSettings, move.gestures, t);
                Require(smoothed.leftRayValid && Vector3.Distance(smoothed.leftRayOrigin, leftWrist) < 0.001f,
                    "开启导航平滑后，左射线起点仍须保持在手腕而非食指尖");

                // 3) Right interaction ray originates at rightWrist and stays locked during index-curl pinch.
                t += 0.02;
                frameProp.SetValue(lab, MakeFrame(t, Vector3.zero, 0.07f));
                var openNav = rpg.Input.ReadNavigationFrame(t);
                var openRight = rpg.Input.ReadWristMenuFrame(openNav);
                Require(openRight.rayValid && Vector3.Distance(openRight.rayOrigin, rightWrist) < 0.001f &&
                        Vector3.Distance(openRight.rayOrigin, openRight.rightTip) > 0.05f,
                    $"右手交互射线起点必须在手腕而非食指尖：origin={openRight.rayOrigin}, wrist={rightWrist}, tip={openRight.rightTip}");

                // Curl index downward/sideways while pinching (0.048m transition -> 0.018m pinch confirm)
                t += 0.02;
                frameProp.SetValue(lab, MakeFrame(t, new Vector3(-0.02f, -0.04f, -0.02f), 0.046f));
                var midRight = rpg.Input.ReadWristMenuFrame(rpg.Input.ReadNavigationFrame(t));
                t += 0.02;
                frameProp.SetValue(lab, MakeFrame(t, new Vector3(-0.03f, -0.06f, -0.03f), 0.018f));
                var pinchedRight = rpg.Input.ReadWristMenuFrame(rpg.Input.ReadNavigationFrame(t));
                float deflectionDeg = Vector3.Angle(openRight.rayDirection, pinchedRight.rayDirection);
                Require(pinchedRight.rayValid && Vector3.Distance(pinchedRight.rayOrigin, rightWrist) < 0.001f &&
                        deflectionDeg < 1.5f,
                    $"食指弯折捏合时腕部射线不得偏移失锁：deflection={deflectionDeg:F2}°, originDelta={Vector3.Distance(pinchedRight.rayOrigin, rightWrist):F4}");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void CheckTeleportAcrossDaisSteps()
        {
            var root = new GameObject("选点传送跨阶高台检查") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                root.transform.position = new Vector3(520f, 0f, 520f);
                // Tier 1 deck at Y=0, Tier 2 dais at Y=+0.54m (matches GB11_TianyiDoubleTierDais step height)
                var tier1 = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tier1.transform.SetParent(root.transform, false);
                tier1.transform.localPosition = new Vector3(0f, -0.10f, 0f);
                tier1.transform.localScale = new Vector3(8f, 0.20f, 8f);

                var tier2 = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tier2.transform.SetParent(root.transform, false);
                tier2.transform.localPosition = new Vector3(0f, 0.27f, 4.0f);
                tier2.transform.localScale = new Vector3(8f, 0.54f, 4f);

                // Solid 1.6m wall blocking teleport to the west side
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.SetParent(root.transform, false);
                wall.transform.localPosition = new Vector3(-1.5f, 0.80f, 0f);
                wall.transform.localScale = new Vector3(0.2f, 1.60f, 4f);

                var rig = new GameObject("Rig");
                rig.transform.SetParent(root.transform, false);
                var head = new GameObject("Head");
                head.transform.SetParent(rig.transform, false);
                head.transform.localPosition = Vector3.up * 1.65f;

                var move = rig.AddComponent<RpgLocomotionController>();
                move.rigRoot = rig.transform;
                move.head = head.transform;
                move.encounterModesEnabled = true;
                move.useRayNavigation = true;
                move.SetEncounterCombat(false);
                move.SetExplorationMode(ExplorationMovement.Teleport);
                Physics.SyncTransforms();

                double t = 1.0;
                int warps = 0;
                move.MovementCommitted += m => { if (m.Kind == PlayerMovementKind.Navigation) warps++; };

                void FeedAim(Vector3 targetPoint, bool pointing)
                {
                    t += 0.025;
                    Vector3 lw = head.transform.position + new Vector3(-0.22f, -0.32f, 0.24f);
                    move.ProcessInput(new NavigationHandInput
                    {
                        leftValid = true, rightValid = true,
                        leftObserved = t, rightObserved = t,
                        leftWrist = lw, leftIndex = lw + Vector3.forward * 0.08f,
                        rightWrist = head.transform.position + new Vector3(0.24f, -0.32f, 0.24f),
                        leftNavigationPointing = pointing,
                        leftPointing = pointing,
                        leftOpen = !pointing,
                        leftPartialEvidence = true,
                        leftRayValid = pointing,
                        leftRayOrigin = lw,
                        leftRayDirection = (targetPoint - lw).normalized
                    }, false, false, t);
                }

                // 1) Release neutral then aim wrist ray onto Tier 2 (Y = +0.54m)
                FeedAim(root.transform.position + new Vector3(0f, 0.54f, 3.2f), false);
                bool sawPreview = false;
                for (int i = 0; i < 25; i++)
                {
                    FeedAim(root.transform.position + new Vector3(0f, 0.54f, 3.2f), true);
                    sawPreview |= move.TryGetTeleportPreview(out _, out _);
                }
                Require(sawPreview, "选点传送指向天仪二层台面(+0.54m)时必须展示有效落点预览");
                Require(warps == 1 && Mathf.Abs(rig.transform.localPosition.y - 0.54f) < 0.03f,
                    $"选点传送应顺利登上二层高台(+0.54m)，实际 warps={warps}, y={rig.transform.localPosition.y:F3}");

                // 2) Teleport back down to Tier 1 (Y = 0)
                for (int i = 0; i < 8; i++) FeedAim(root.transform.position, false);
                for (int i = 0; i < 25; i++) FeedAim(root.transform.position, true);
                Require(warps == 2 && Mathf.Abs(rig.transform.localPosition.y) < 0.03f,
                    $"选点传送应支持从高台返回一层地面，实际 warps={warps}, y={rig.transform.localPosition.y:F3}");

                // 3) Wall-blocked landing must still be rejected
                for (int i = 0; i < 8; i++) FeedAim(root.transform.position + new Vector3(-3.0f, 0f, 0f), false);
                for (int i = 0; i < 25; i++) FeedAim(root.transform.position + new Vector3(-3.0f, 0f, 0f), true);
                Require(warps == 2 && rig.transform.localPosition.x > -1.0f,
                    "选点传送仍须严格拦截穿墙落点");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static (SealFrame frame, List<SealFeature> features) SyntheticCurls(double t, float index, float middle, float ring, float pinky)
        {
            var frame = new SealFrame { time = t, source = "OpenXR / XR Hands / PICO" };
            void Fill(HandSnapshot h)
            {
                h.connected = h.tracked = h.fresh = h.highConfidence = h.wristPosesValid = true;
                h.observedAt = t; h.version = (int)(t * 1000);
                for (int i = 0; i < h.jointValid.Length; i++) h.jointValid[i] = true;
                for (int i = 0; i < 5; i++) h.fingerConfidence[i] = true;
            }
            Fill(frame.left); Fill(frame.right);
            var feats = new List<SealFeature>(8);
            float[] vals = { index, middle, ring, pinky };
            for (int i = 0; i < 4; i++)
            {
                bool ok = float.IsFinite(vals[i]);
                string finger = ((HandFinger)(i + 1)).ToString();
                feats.Add(new SealFeature("L." + finger + ".Curl", "deg", ok ? vals[i] : 0f, ok, ok));
                feats.Add(new SealFeature("R." + finger + ".Curl", "deg", ok ? vals[i] : 0f, ok, ok));
            }
            return (frame, feats);
        }

        static (SealFrame frame, List<SealFeature> features) SyntheticCurlsAndFlexion(double t, float[] curls, float[] flexions)
        {
            var (frame, feats) = SyntheticCurls(t, curls[0], curls[1], curls[2], curls[3]);
            for (int i = 0; i < 4; i++)
            {
                bool ok = float.IsFinite(flexions[i]);
                string finger = ((HandFinger)(i + 1)).ToString();
                feats.Add(new SealFeature("L." + finger + ".Flexion", "deg", ok ? flexions[i] : 0f, ok, ok));
            }
            return (frame, feats);
        }

        [Serializable] sealed class EventRow { public string action, target, file, featureFile; }
        [Serializable] sealed class FeatureRow { public List<SealFeature> features = new(); }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("[PICO移动检查] " + message);
        }
    }
}
#endif
