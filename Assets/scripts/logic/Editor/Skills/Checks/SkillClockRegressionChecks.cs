#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;
using Lab = NarutoVR.SealLab.SealLab;

namespace NarutoVR.SealCombat.Editor
{
    /// <summary>使用持续推进的输入时钟，验证控制器的真实语音队列与 LateUpdate 时序。</summary>
    public static class SkillClockRegressionChecks
    {
        static void Require(bool value, string detail)
        { if (!value) throw new InvalidOperationException("口令时钟回归：" + detail); }

        public static int Run()
        {
            if (Application.isPlaying) throw new InvalidOperationException("口令时钟检查需要编辑模式");
            int passed = 0;
            using (var f = new Fixture())
            {
                long epoch = f.Engine.Epoch;
                f.Controller.ReceiveVoice("火球术", 100.05);
                f.Tick();
                Require(f.Controller.VoiceEventCount == 1, "应经过真实控制器队列消费一次口令");
                Require(f.Engine.Epoch == epoch && f.Engine.PendingSkillId == "clock.fire",
                    $"延迟口令处理不能被同帧旧时间清空；epoch={f.Engine.Epoch}，状态={f.Engine.Status}");
                passed++;
            }
            using (var f = new Fixture())
            {
                long epoch = f.Engine.Epoch;
                f.Controller.ReceiveVoice("未知口令", 100.02);
                f.Controller.ReceiveVoice("火球术", 100.05);
                f.Tick();
                Require(f.Controller.VoiceEventCount == 2 && f.Engine.Epoch == epoch && f.Engine.PendingSkillId == "clock.fire",
                    "一帧消费多个口令仍须保持时间单调和最后的合法候选");
                passed++;
            }
            using (var f = new Fixture())
            {
                f.Engine.Voice("火球术", 100.02, 100.03);
                long epoch = f.Engine.Epoch; int cancelled = 0;
                f.Controller.CancelOverride = () => cancelled++;
                f.Controller.ReceiveVoice("取消施法", 100.05);
                f.Tick();
                Require(cancelled == 1 && f.Engine.Epoch == epoch + 1 && string.IsNullOrEmpty(f.Engine.PendingSkillId) &&
                    !f.Engine.Status.Contains("时钟回退"), "合法延迟取消只能清理一次，不能再被旧Tick触发额外重置");
                passed++;
            }
            using (var f = new Fixture())
            {
                long epoch = f.Engine.Epoch;
                f.Controller.DeferVoiceUntilLateUpdate = false;
                f.Controller.ReceiveVoice("火球术", 100.05);
                f.Tick();
                Require(f.Engine.Epoch == epoch && f.Engine.PendingSkillId == "clock.fire", "旧场景的即时口令路径仍可等待结印");
                passed++;
            }
            using (var f = new Fixture())
            {
                f.Engine.Voice("火球术", 100.02, 100.03);
                long epoch = f.Engine.Epoch;
                f.Engine.Tick(99);
                Require(f.Engine.Epoch == epoch + 1 && string.IsNullOrEmpty(f.Engine.PendingSkillId) &&
                    f.Engine.Status.Contains("时钟回退"), "真实时钟倒退必须继续清空输入，不能放宽匹配器保护");
                passed++;
            }
            using (var f = new Fixture())
            {
                int cancelled = 0; f.Controller.CancelOverride = () => cancelled++;
                f.Controller.ReceiveVoice("火球术",100.05);
                f.Controller.ExclusiveInputBlocked = () => true;
                f.Tick();
                Require(f.Controller.LastVoiceBlock.Contains("腕部菜单独占输入") && f.Controller.VoiceEventCount==0 && cancelled==0 && string.IsNullOrEmpty(f.Engine.PendingSkillId),
                    "UI获得输入后，先前排队的施法口令应被拦截"); passed++;
                f.Controller.ReceiveVoice("取消施法",100.06); f.Tick();
                Require(f.Controller.VoiceEventCount==1 && cancelled==1 && string.IsNullOrEmpty(f.Engine.PendingSkillId),
                    "UI占用时新鲜取消口令应只释放一次，施法候选仍为空"); passed++;
            }
            using (var f = new Fixture())
            {
                f.Controller.InvalidateEarlierVoice();
                f.Controller.ReceiveVoice("火球术",100.05); f.Tick();
                Require(f.Controller.LastVoiceBlock.Contains("屏障") && f.Controller.VoiceEventCount==0 && string.IsNullOrEmpty(f.Engine.PendingSkillId),"UI退出后迟到旧口令必须丢弃"); passed++;
                f.Controller.ReceiveVoice("火球术",100.102); f.Tick();
                Require(f.Controller.VoiceEventCount==1 && f.Engine.PendingSkillId=="clock.fire","交接后新口令仍能进入匹配"); passed++;
            }
            // Synthetic timing regression through the real controller's deferred queue.
            // Real DLL/WAV fixtures separately demonstrate that two words can share EndedAt.
            using (var f = new Fixture())
            {
                long epoch = f.Engine.Epoch; int cancelled = 0;
                f.Controller.CancelOverride = () => cancelled++;
                f.Controller.ReceiveVoice("火球术", 100.05);
                f.Controller.ReceiveVoice("取消施法", 100.05);
                f.Tick();
                Require(f.Controller.VoiceEventCount == 2 && cancelled == 1 && f.Engine.Epoch == epoch + 1 &&
                    string.IsNullOrEmpty(f.Engine.PendingSkillId) && f.Engine.LastVoiceRejection == null,
                    "不同合法口令共享词尾估计时，真实队列中的火球→取消必须仅取消一次");
                passed++;
                f.Controller.ReceiveVoice("取消施法", 100.05);
                f.Controller.ReceiveVoice("火球术", 100.05);
                f.Tick();
                Require(f.Controller.VoiceEventCount == 4 && cancelled == 1 && f.Engine.Epoch == epoch + 1 &&
                    string.IsNullOrEmpty(f.Engine.PendingSkillId) && f.Engine.LastVoiceRejection.Contains("取消或重置之前"),
                    "取消后的同词尾旧取消和旧技能仍须被时间屏障拒绝");
                passed++;
            }
            using (var f = new Fixture())
            {
                long epoch = f.Engine.Epoch;
                f.Controller.ReceiveVoice("火球术", 100.05);
                f.Controller.ReceiveVoice("火 球术！", 100.05);
                f.Tick();
                Require(f.Controller.VoiceEventCount == 2 && f.Engine.Epoch == epoch && f.Engine.PendingSkillId == "clock.fire" &&
                    f.Engine.LastVoiceRejection.Contains("重复"), "相同归一化口令与词尾的重放仍必须拒收");
                passed++;
            }
            using (var f = new Fixture())
            {
                long epoch = f.Engine.Epoch; int cancelled = 0;
                f.Controller.CancelOverride = () => cancelled++;
                f.Controller.ReceiveVoice("火球术", 100.05);
                f.Controller.ReceiveVoice("取消施法", 100.04);
                f.Tick();
                Require(cancelled == 0 && f.Engine.Epoch == epoch && f.Engine.PendingSkillId == "clock.fire" &&
                    f.Engine.LastVoiceRejection.Contains("早于"), "真正更早的口令仍须拒收，不能借不同口令绕过时序");
                passed++;
            }
            using (var f = new Fixture())
            {
                f.Controller.ReceiveVoice("未知口令", 100.06);
                f.Controller.ReceiveVoice("火球术", 100.05);
                f.Tick();
                Require(f.Controller.VoiceEventCount == 2 && f.Engine.PendingSkillId == "clock.fire" && f.Engine.LastVoiceRejection == null,
                    "非法口令不能推进合法词尾去重状态");
                passed++;
            }
            using (var f = new Fixture())
            {
                f.Engine.Voice("火球术", 100.05, 100.06);
                f.Engine.Reset(100.01);
                f.Engine.Voice("火球术", 100.05, 100.07);
                Require(f.Engine.PendingSkillId == "clock.fire" && f.Engine.LastVoiceRejection == null,
                    "显式时钟重置须清空词尾口令集合，并保持新屏障之前输入不可用");
                passed++;
            }
            return passed;
        }

        sealed class Fixture : IDisposable
        {
            readonly GameObject root;
            readonly SkillDefinition skill;
            readonly NarutoVR.SealLab.SealProfile sealProfile;
            double now = 100.1;
            public readonly SkillInputController Controller;
            public readonly SkillMatchEngine Engine;
            public Fixture()
            {
                root = new GameObject("口令时钟回归_临时实体") { hideFlags = HideFlags.HideAndDontSave };
                var lab = root.AddComponent<Lab>();
                Controller = root.AddComponent<SkillInputController>();
                Controller.lab = lab; Controller.logFeatureFailures = false;
                Controller.DeferVoiceUntilLateUpdate = true;
                Controller.InputClock = () => { double value = now; now += .001; return value; };
                sealProfile = ScriptableObject.CreateInstance<NarutoVR.SealLab.SealProfile>();
                sealProfile.sealName = "律印";
                skill = ScriptableObject.CreateInstance<SkillDefinition>();
                skill.effectDefinition = ScriptableObject.CreateInstance<ProjectileEffectDefinition>();
                skill.skillId = "clock.fire"; skill.displayName = "火球术";
                skill.triggerMode = SkillTriggerMode.VoiceAndGesture; skill.phrase = "火球术"; skill.sealSequence = new[] { sealProfile };
                Engine = new SkillMatchEngine(new[] { skill }); Engine.Tick(100);
                Require(Engine.ActiveRecipes.Count == 1, "检查配方必须有效");
                typeof(SkillInputController).GetProperty(nameof(SkillInputController.Engine)).GetSetMethod(true).Invoke(Controller, new object[] { Engine });
            }
            public void Tick()
            {
                try { typeof(SkillInputController).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(Controller, null); }
                catch (TargetInvocationException e) { throw e.InnerException ?? e; }
            }
            public void Dispose()
            {
                if (root) Object.DestroyImmediate(root);
                if (sealProfile) Object.DestroyImmediate(sealProfile);
                if (skill) { Object.DestroyImmediate(skill.effectDefinition); Object.DestroyImmediate(skill); }
            }
        }
    }
}
#endif
