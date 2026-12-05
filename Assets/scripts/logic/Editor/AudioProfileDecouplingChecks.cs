#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NarutoVR.Audio;
using NarutoVR.SealCombat.Items;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEngine;
using Obj = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>Round 5 音频 SO 化（交互音效、脚步音效、玩家受击音效）与防双播联动回归校验。</summary>
    public static class AudioProfileDecouplingChecks
    {
        const string ReportPath = "Logs/audio-profile-decoupling-checks.txt";

        sealed class ProbeAudioInteractable : InteractableBase
        {
            public bool Succeed = true;
            public override bool TryInteract(in InteractionContext context) => Succeed;
        }

        [MenuItem("NarutoVR/检查/音频SO解耦校验")]
        public static void RunBatch()
        {
            if (Application.isPlaying)
                throw new InvalidOperationException("请退出播放模式后运行音频 SO 解耦校验。");

            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, DateTimeOffset.Now.ToString("o") + "\n");

            int passed = 0;
            Check("FootstepAudioProfile 资产加载、三片段配置、步距音量与 SetGain 闪避压低", VerifyFootstepAudioProfile, ref passed);
            Check("RpgPlayerDefinition 受击/护盾音效配置与 PlayerObj.TryReceiveDamage 分流播放", VerifyPlayerHitAudioDefinition, ref passed);
            Check("InteractableBase + 默认木器交互音防双播与 LootContainerInteractable 优先级校验", VerifyInteractableAudioAndNoDoublePlay, ref passed);

            File.AppendAllText(ReportPath, $"PASS TOTAL={passed}\nPASS END\n");
            Debug.Log($"音频 SO 解耦校验通过：{passed} 项。报告：{ReportPath}");
        }

        static void Check(string name, Action body, ref int passed)
        {
            body();
            passed++;
            File.AppendAllText(ReportPath, "PASS " + name + "\n");
        }

        static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException("断言失败：" + message);
        }

        static void VerifyFootstepAudioProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<FootstepAudioProfile>("Assets/ScriptableObjects/脚步音频配置/默认脚步音.asset");
            Assert(profile != null && profile.HasClips, "默认脚步音.asset 必须存在且 HasClips 为真");
            Assert(profile.clip != null && profile.variations != null && profile.variations.Count(c => c != null) == 2,
                "默认脚步音.asset 应包含主音频与 2 个变奏（共 3 个 SoftSole 片段）");
            Assert(Mathf.Approximately(profile.volume, 0.22f) && Mathf.Approximately(profile.stepDistance, 0.55f),
                "默认脚步音默认音量应为 0.22、步距 0.55m");

            var runnerGo = new GameObject("TestFootstepPlayer");
            try
            {
                var steps = runnerGo.AddComponent<FootstepPlayer>();
                steps.profile = profile;
                Assert(steps.HasClips && Mathf.Approximately(steps.Volume, 0.22f) && Mathf.Approximately(steps.StepDistance, 0.55f),
                    "FootstepPlayer 只读属性应透传 SO 参数");

                steps.UseReportedTravel(true);
                steps.ReportTravel(0.6f, Vector3.zero, Vector3.right);
                Assert(steps.StepCount == 1, "推进 0.6m 后应触发一次脚步计数");

                steps.SetGain(0.4f);
                var source = runnerGo.GetComponentInChildren<AudioSource>(true);
                Assert(source != null && Mathf.Approximately(source.volume, 0.22f * 0.4f),
                    "SetGain(0.4f) 应按 Volume * gain 压低声源音量");
            }
            finally
            {
                Obj.DestroyImmediate(runnerGo);
            }
        }

        static void VerifyPlayerHitAudioDefinition()
        {
            var playerType = typeof(PlayerObj);
            Assert(playerType.GetField("hitClip", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) == null &&
                   playerType.GetField("shieldHitClip", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) == null &&
                   playerType.GetField("hitVolume", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) == null,
                "PlayerObj 不得残留旧版 hitClip/shieldHitClip/hitVolume 序列化字段");

            var defaultDef = AssetDatabase.LoadAssetAtPath<RpgPlayerDefinition>("Assets/ScriptableObjects/玩家定义配置/默认玩家.asset");
            var trainingDef = AssetDatabase.LoadAssetAtPath<RpgPlayerDefinition>("Assets/ScriptableObjects/玩家定义配置/训练玩家.asset");
            Assert(defaultDef != null && defaultDef.hitClip != null && defaultDef.shieldHitClip != null && defaultDef.hitVolume > 0f,
                "默认玩家.asset 必须配置完整 hitClip / shieldHitClip / hitVolume");
            Assert(trainingDef != null && trainingDef.hitClip != null && trainingDef.shieldHitClip != null && trainingDef.hitVolume > 0f,
                "训练玩家.asset 必须配置完整 hitClip / shieldHitClip / hitVolume");

            var playerGo = new GameObject("TestPlayerAudioObj");
            try
            {
                var playerObj = playerGo.AddComponent<PlayerObj>();
                playerObj.Initialize(defaultDef);
                Assert(playerObj.Definition == defaultDef, "Initialize 必须保存 PlayerObj.Definition");

                InvokeNonPublic(playerObj, "OnEnable");

                Assert(playerObj.TryReceiveDamage("hit.hp", 10f, 1.0, out var hpResult) && hpResult.HealthLost > 0f,
                    "无护盾受击应产生 HealthLost");
                Assert(playerObj.LastPlayedDamageClip == defaultDef.hitClip && playerObj.DamageSoundCount == 1,
                    "扣血受击必须播放 RpgPlayerDefinition.hitClip");

                playerObj.State.SetShield(50f, 10.0);
                Assert(playerObj.TryReceiveDamage("hit.shield", 15f, 2.0, out var shieldResult) &&
                       shieldResult.Absorbed > 0f && shieldResult.HealthLost <= 0f,
                    "有护盾受击应被护盾吸收且不扣血");
                Assert(playerObj.LastPlayedDamageClip == defaultDef.shieldHitClip && playerObj.DamageSoundCount == 2,
                    "护盾吸收受击必须播放 RpgPlayerDefinition.shieldHitClip");
            }
            finally
            {
                Obj.DestroyImmediate(playerGo);
            }
        }

        static void VerifyInteractableAudioAndNoDoublePlay()
        {
            var woodProfile = AssetDatabase.LoadAssetAtPath<InteractableAudioProfile>("Assets/ScriptableObjects/交互音频配置/默认木器交互音.asset");
            Assert(woodProfile != null && woodProfile.HasInteractClip, "默认木器交互音.asset 必须有效且包含成功交互音效");

            var playerRoot = CreateMockPlayerController(out _);
            var locoGo = new GameObject("MockLocomotion");
            var feedbackGo = new GameObject("MockFeedback");
            var probeGo = new GameObject("ProbeInteractable");
            var containerSoGo = new GameObject("ContainerWithSO");
            var containerLegacyGo = new GameObject("ContainerLegacyClip");
            var lidA = new GameObject("LidA");
            var lidB = new GameObject("LidB");
            var cfgWithSo = ScriptableObject.CreateInstance<ContainerConfigSO>();
            var cfgLegacyOnly = ScriptableObject.CreateInstance<ContainerConfigSO>();
            var legacyClip = AudioClip.Create("LegacyOpenClip", 64, 1, 22050, false);

            try
            {
                lidA.transform.SetParent(containerSoGo.transform, false);
                lidB.transform.SetParent(containerLegacyGo.transform, false);

                var rpg = playerRoot.GetComponent<LinearRpgController>();
                var loco = locoGo.AddComponent<RpgLocomotionController>();
                rpg.locomotion = loco;

                var feedback = feedbackGo.AddComponent<RpgInteractionFeedback>();
                feedback.controller = rpg;
                feedback.playSounds = true;
                feedback.volume = 0.5f;
                InvokeNonPublic(feedback, "OnEnable");

                // 1) InteractableBase + 默认木器交互音：播放 SO 音效，同时 RpgInteractionFeedback 跳过 2D 保底提示音
                var probe = probeGo.AddComponent<ProbeAudioInteractable>();
                probe.defaultPlayer = rpg;
                probe.audioProfile = woodProfile;

                Assert(probe.OnInteract(InteractionContext.Scripted(rpg)), "ProbeAudioInteractable OnInteract 应返回 true");
                Assert(probe.AudioPlayCount == 1 && probe.LastPlayedClip == woodProfile.interactClips[0],
                    "InteractableBase 应通过默认木器交互音播放交互音效");
                Assert(feedback.CueCount == 1 && feedback.SoundCount == 0,
                    "SO 已处理交互音效时 RpgInteractionFeedback 必须跳过 2D 保底音（SoundCount 保持为 0）");
                Assert(!rpg.LastInteractionAudioHandled, "PublishInteractionFeedback 返回后 LastInteractionAudioHandled 必须复位为 false");

                // 2) LootContainerInteractable 优先级：ContainerConfigSO.audioProfile 优先于 openSound
                cfgWithSo.openMode = ContainerOpenMode.Instant;
                cfgWithSo.openSound = legacyClip;
                cfgWithSo.audioProfile = woodProfile;

                var c1 = containerSoGo.AddComponent<LootContainerInteractable>();
                c1.defaultPlayer = rpg;
                c1.config = cfgWithSo;
                c1.movingPart = lidA.transform;

                Assert(c1.OnInteract(InteractionContext.Scripted(rpg)), "带 audioProfile 的容器首次开启应成功");
                Assert(c1.AudioPlayCount == 1 && c1.LastPlayedClip == woodProfile.interactClips[0],
                    "LootContainerInteractable 必须优先播放 ContainerConfigSO.audioProfile");

                // 3) audioProfile 为空时兼容回落到 ContainerConfigSO.openSound
                cfgLegacyOnly.openMode = ContainerOpenMode.Instant;
                cfgLegacyOnly.openSound = legacyClip;
                cfgLegacyOnly.audioProfile = null;

                var c2 = containerLegacyGo.AddComponent<LootContainerInteractable>();
                c2.defaultPlayer = rpg;
                c2.config = cfgLegacyOnly;
                c2.movingPart = lidB.transform;

                Assert(c2.OnInteract(InteractionContext.Scripted(rpg)), "仅配 openSound 的容器首次开启应成功");
                Assert(c2.AudioPlayCount == 1 && c2.LastPlayedClip == legacyClip,
                    "未配 audioProfile 时 LootContainerInteractable 应平滑回落到 openSound");
            }
            finally
            {
                Obj.DestroyImmediate(probeGo);
                Obj.DestroyImmediate(containerSoGo);
                Obj.DestroyImmediate(containerLegacyGo);
                Obj.DestroyImmediate(feedbackGo);
                Obj.DestroyImmediate(locoGo);
                Obj.DestroyImmediate(playerRoot);
                Obj.DestroyImmediate(cfgWithSo);
                Obj.DestroyImmediate(cfgLegacyOnly);
                Obj.DestroyImmediate(legacyClip);
            }
        }

        static void InvokeNonPublic(object target, string methodName)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(method != null, $"缺少方法 {target.GetType().Name}.{methodName}");
            method.Invoke(target, null);
        }

        static GameObject CreateMockPlayerController(out PlayerObj playerObj)
        {
            var root = new GameObject("MockAudioPlayer", typeof(LinearRpgController));
            playerObj = root.GetComponent<PlayerObj>();
            playerObj.Initialize(null);
            var rpg = root.GetComponent<LinearRpgController>();
            FieldInfo field = typeof(LinearRpgController).GetField("playerObject", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(field != null, "LinearRpgController.playerObject 字段缺失");
            field.SetValue(rpg, playerObj);
            return root;
        }
    }
}
#endif
