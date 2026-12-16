#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealCombat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Video;
using Obj = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>
    /// 训练房操作教学提示组件（TrainingTutorialPrompt + TrainingTutorialPanel）安装与自动化验证脚本。
    /// </summary>
    public static class TrainingTutorialChecks
    {
        const string Chapter01ScenePath = "Assets/Scene/Chapter01_ThreeJinWhitebox.unity";
        const string ReportPath = "Logs/training-tutorial-checks.txt";

        [MenuItem("Tools/NarutoVR/第一章/挂载训练房操作教学提示组件")]
        public static void InstallPromptIntoChapter01Interactive()
        {
            InstallPromptIntoChapter01Core();
            Debug.Log("[TrainingTutorialChecks] 已将 TrainingTutorialPrompt 挂载并接线至 Chapter01_ThreeJinWhitebox.unity");
        }

        public static void InstallAndRunBatch()
        {
            try
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                InstallPromptIntoChapter01Core();
                RunAllChecksCore();
                Debug.Log("[TrainingTutorialChecks] ALL CHECKS PASSED.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("[TrainingTutorialChecks] FAILED: " + ex);
                Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
                File.AppendAllText(ReportPath, "FAIL: " + ex + "\n", Encoding.UTF8);
                EditorApplication.Exit(1);
            }
        }

        public static void InstallPromptIntoChapter01Core()
        {
            var scene = EditorSceneManager.OpenScene(Chapter01ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
                throw new InvalidOperationException($"无法打开场景：{Chapter01ScenePath}");

            var rpg = Obj.FindFirstObjectByType<LinearRpgController>(FindObjectsInactive.Include);
            if (!rpg)
                throw new InvalidOperationException($"场景 {Chapter01ScenePath} 缺少 LinearRpgController");

            var wake = Obj.FindFirstObjectByType<ThreeJinWakeUpPrelude>(FindObjectsInactive.Include);
            var trial = Obj.FindFirstObjectByType<ThreeJinZone0TrialController>(FindObjectsInactive.Include);
            var scheduler = Obj.FindFirstObjectByType<NarrationScheduler>(FindObjectsInactive.Include);

            var prompt = rpg.GetComponent<TrainingTutorialPrompt>();
            if (!prompt)
                prompt = Obj.FindFirstObjectByType<TrainingTutorialPrompt>(FindObjectsInactive.Include);
            if (!prompt)
                prompt = rpg.gameObject.AddComponent<TrainingTutorialPrompt>();

            prompt.rpg = rpg;
            prompt.wakePrelude = wake;
            prompt.trialController = trial;
            prompt.narrationScheduler = scheduler;
            prompt.autoOpenInTrainingRoom = true;
            prompt.restrictAutoOpenToChapter01TrainingRoom = true;
            prompt.waitForWakeUpPrelude = true;
            prompt.autoOpenDelaySeconds = 0.25f;
            prompt.trainingRoomMaxZ = wake ? wake.zone0ExitZ : 33.7f;
            prompt.defaultTopicId = "move";
            prompt.followHeadByDefault = true;
            prompt.followDistance = 1.08f;
            prompt.followLowerMeters = 0.08f;
            prompt.followDeadzoneDegrees = 10f;
            prompt.followLerpSpeed = 6.5f;
            prompt.playZhunwangHintOnAutoOpen = true;
            prompt.zhunwangHintAudioFile = TrainingTutorialPrompt.DefaultZhunwangVoiceFile;
            prompt.zhunwangHintSpeaker = "申屠师兄";
            prompt.zhunwangHintSubtitle = TrainingTutorialPrompt.DefaultZhunwangVoiceSubtitle;
            prompt.topics = TrainingTutorialPrompt.CreateDefaultTopics();

            // 绑定 VideoClip 直引，确保 Inspector 可见且打包必定打入
            var moveClip = AssetDatabase.LoadAssetAtPath<VideoClip>("Assets/Resources/Videos/Tutorial/Tutorial_MoveDemo.mp4");
            var sealClip = AssetDatabase.LoadAssetAtPath<VideoClip>("Assets/Resources/Videos/Tutorial/Tutorial_SealDemo.mp4");
            if (prompt.topics.Count >= 2)
            {
                prompt.topics[0].videoClip = moveClip;
                prompt.topics[1].videoClip = sealClip;
            }

            EditorUtility.SetDirty(prompt);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new IOException($"无法保存场景：{Chapter01ScenePath}");
        }

        public static void RunAllChecksCore()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            var sb = new StringBuilder();
            sb.AppendLine($"TrainingTutorialChecks @ {DateTimeOffset.Now:o}");

            void Assert(bool cond, string message)
            {
                if (!cond)
                {
                    sb.AppendLine("FAIL: " + message);
                    File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
                    throw new Exception(message);
                }
                sb.AppendLine("PASS: " + message);
            }

            // 1) 资源导入核验
            var moveClip = Resources.Load<VideoClip>(TrainingTutorialPrompt.DefaultMoveVideoResource);
            var sealClip = Resources.Load<VideoClip>(TrainingTutorialPrompt.DefaultSealVideoResource);
            var voiceClip = Resources.Load<AudioClip>("Narration/" + TrainingTutorialPrompt.DefaultZhunwangVoiceFile);

            Assert(moveClip != null && moveClip.length > 5.0,
                $"Tutorial_MoveDemo imported as VideoClip (len={moveClip?.length:F2}s, {moveClip?.width}x{moveClip?.height})");
            Assert(sealClip != null && sealClip.length > 5.0,
                $"Tutorial_SealDemo imported as VideoClip (len={sealClip?.length:F2}s, {sealClip?.width}x{sealClip?.height})");
            Assert(voiceClip != null && voiceClip.channels == 1 && voiceClip.frequency == 48000 && voiceClip.length > 4.0f,
                $"TUT_ZHUNWANG_HINT imported as 48kHz mono AudioClip (len={voiceClip?.length:F2}s, {voiceClip?.frequency}Hz, ch={voiceClip?.channels})");

            // 2) 第一章场景显式组件接线核验
            var scene = EditorSceneManager.OpenScene(Chapter01ScenePath, OpenSceneMode.Single);
            Assert(scene.IsValid(), "Chapter01_ThreeJinWhitebox opens cleanly");
            var scenePrompt = Obj.FindFirstObjectByType<TrainingTutorialPrompt>(FindObjectsInactive.Include);
            Assert(scenePrompt != null, "Chapter01 scene has serialized TrainingTutorialPrompt");
            Assert(scenePrompt.rpg != null && scenePrompt.wakePrelude != null && scenePrompt.trialController != null && scenePrompt.narrationScheduler != null,
                "Scene TrainingTutorialPrompt wired to rpg, wakePrelude, trialController, narrationScheduler");
            Assert(scenePrompt.topics != null && scenePrompt.topics.Count >= 2 &&
                   scenePrompt.topics[0].topicId == "move" && scenePrompt.topics[1].topicId == "seal",
                "Scene TrainingTutorialPrompt has default move + seal topics");

            // 3) UIBase 面板与组件交互行为核验（隔离临时节点，不污染场景）
            var testRoot = new GameObject("[QA_TrainingTutorial_Temp]");
            try
            {
                var headGo = new GameObject("MockHead");
                headGo.transform.SetParent(testRoot.transform, false);
                headGo.transform.position = new Vector3(0f, 1.65f, 0f);
                headGo.transform.rotation = Quaternion.identity;

                var mgrGo = new GameObject("MockUIManager");
                mgrGo.transform.SetParent(testRoot.transform, false);
                var mgr = mgrGo.AddComponent<UIManager>();

                var pauseGo = new GameObject("MockPause");
                pauseGo.transform.SetParent(mgrGo.transform, false);
                var pausePanel = pauseGo.AddComponent<PauseMenuPanel>();
                pausePanel.EnsureBuilt();
                Assert(pausePanel.IsTargetInteractable("tutorial") || HasTarget(pausePanel, "tutorial"),
                    "PauseMenuPanel exposes symmetric top-left 'tutorial' reopen target");

                var panelGo = new GameObject("MockTutorialPanel");
                panelGo.transform.SetParent(mgrGo.transform, false);
                var panel = panelGo.AddComponent<TrainingTutorialPanel>();
                panel.SetHeadTransformOverride(headGo.transform);

                var promptGo = new GameObject("MockPrompt");
                promptGo.transform.SetParent(testRoot.transform, false);
                var prompt = promptGo.AddComponent<TrainingTutorialPrompt>();
                prompt.autoOpenInTrainingRoom = false;
                prompt.EnsureDefaultTopics();

                mgr.BindForEditModeTest();

                Assert(panel.Layer == UILayer.SystemMenu && !panel.PausesWorld && panel.BlocksLowerLayers && panel.AllowBackDismiss,
                    "TrainingTutorialPanel contract: SystemMenu, PausesWorld=false, BlocksLowerLayers=true, AllowBackDismiss=true");

                bool openedFired = false, closedFired = false, voiceFired = false;
                string lastTopic = null;
                bool? lastFollow = null;
                prompt.onTutorialOpened.AddListener(() => openedFired = true);
                prompt.onTutorialClosed.AddListener(() => closedFired = true);
                prompt.onVoiceHintTriggered.AddListener(() => voiceFired = true);
                prompt.onTopicChanged.AddListener(t => lastTopic = t);
                prompt.onFollowHeadChanged.AddListener(f => lastFollow = f);

                var opened = prompt.OpenTutorial("move", triggerVoiceHint: true);
                Assert(opened == panel && panel.IsOpen && mgr.HasBlockingMenuOpen && openedFired,
                    "OpenTutorial opens TrainingTutorialPanel on UIManager stack");
                Assert(panel.CurrentTopic != null && panel.CurrentTopic.topicId == "move" && panel.ActiveVideoClip == moveClip,
                    "Default topic is 'move' bound to Tutorial_MoveDemo");
                Assert(voiceFired && prompt.HasTriggeredVoiceHint && prompt.ResolveZhunwangVoiceClip() == voiceClip,
                    "Zhunwang hint voice triggered on open and resolves TUT_ZHUNWANG_HINT");

                // 3a) 视角跟随开启：转头 +45° 后面板应向新视角移动
                Assert(panel.FollowHead && prompt.FollowHead, "FollowHead starts ON by default");
                Vector3 posBeforeTurn = panel.PanelRoot.position;
                headGo.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
                for (int i = 0; i < 15; i++) panel.StepFollowForTest(0.1f);
                Vector3 posAfterTurn = panel.PanelRoot.position;
                float movedMeters = Vector3.Distance(posBeforeTurn, posAfterTurn);
                Assert(movedMeters > 0.35f, $"FollowHead=ON tracks head +45deg rotation (moved {movedMeters:F3}m)");

                // 3b) 点击切换按钮关闭跟随：再转头 -50° 面板应保持固定不动
                panel.NotifyActivate("toggle-follow");
                Assert(!panel.FollowHead && !prompt.FollowHead && lastFollow == false,
                    "Activating 'toggle-follow' turns FollowHead OFF and syncs prompt");
                Vector3 pinnedPos = panel.PanelRoot.position;
                Quaternion pinnedRot = panel.PanelRoot.rotation;
                headGo.transform.rotation = Quaternion.Euler(0f, -20f, 0f);
                for (int i = 0; i < 15; i++) panel.StepFollowForTest(0.1f);
                float driftPos = Vector3.Distance(pinnedPos, panel.PanelRoot.position);
                float driftRot = Quaternion.Angle(pinnedRot, panel.PanelRoot.rotation);
                Assert(driftPos < 0.001f && driftRot < 0.1f,
                    $"FollowHead=OFF stays world-pinned during head rotation (drift={driftPos:F4}m, {driftRot:F2}deg)");

                // 3c) 点击「② 结印施法」页签切换视频与文案
                panel.NotifyActivate("topic-1");
                Assert(panel.CurrentTopic != null && panel.CurrentTopic.topicId == "seal" &&
                       panel.ActiveVideoClip == sealClip && lastTopic == "seal",
                    "Switching to topic-1 updates topic to 'seal' and binds Tutorial_SealDemo");

                // 3d) 点击确认关闭按钮关闭面板并释放菜单阻塞
                panel.NotifyActivate("confirm-close");
                Assert(!panel.IsOpen && !mgr.HasBlockingMenuOpen && closedFired,
                    "Activating 'confirm-close' dismisses panel and clears UIManager blocking state");

                // 3e) 重新打开后通过顶栏「关闭」按钮关闭
                prompt.OpenTutorial("seal", triggerVoiceHint: false);
                Assert(panel.IsOpen && panel.CurrentTopic.topicId == "seal", "Can reopen directly on 'seal' topic");
                panel.NotifyActivate("close");
                Assert(!panel.IsOpen && !mgr.HasBlockingMenuOpen, "Activating top-right 'close' dismisses panel");

                mgr.ReleaseForEditModeTest();
            }
            finally
            {
                Obj.DestroyImmediate(testRoot);
            }

            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
        }

        static bool HasTarget(UIBase panel, string id)
        {
            if (!panel || panel.Targets == null) return false;
            for (int i = 0; i < panel.Targets.Count; i++)
                if (panel.Targets[i] != null && panel.Targets[i].id == id)
                    return true;
            return false;
        }
    }
}
#endif
