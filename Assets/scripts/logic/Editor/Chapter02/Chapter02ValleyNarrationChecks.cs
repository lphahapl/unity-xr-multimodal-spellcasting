using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NarutoVR.SealCombat;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace NarutoVR.Editor
{
    // EditMode only. Inspect the saved V3 bindings, then inject state in memory and discard the scene.
    public static class Chapter02ValleyNarrationChecks
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        static void Set(object owner, string field, object value) =>
            owner.GetType().GetField(field, Hidden).SetValue(owner, value);

        public static void RunBatch()
        {
            if (!Application.isBatchMode || Application.isPlaying)
                throw new InvalidOperationException("请用独立 Unity batchmode 运行本项编辑态检查。");
            const string path = "Assets/Scene/Chapter02_SuspendedPath_V3Whitebox.unity";
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            T One<T>() where T : Component => scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();
            var narration = One<Chapter02Narration>();
            var arena = One<TaiyiBossArenaController>();
            var boss = arena.boss;
            var shrine = One<SealGlyphSteleInteractable>();
            var route = One<Chapter02GoldTrail>();
            var baskets = route.baskets;
            int count = 0;
            void Check(bool pass, string label)
            {
                if (!pass) throw new InvalidOperationException("[ValleyVoice] " + label);
                count++;
            }
            object Call(string method, params object[] args) =>
                typeof(Chapter02Narration).GetMethod(method, Hidden).Invoke(narration, args);
            string Cue(Vector3 feet) => (string)Call("ValleyCue", feet);
            string Ride() => (string)Call("PriorityCue");
            bool Stops(string active, string next) => (bool)Call("EndCue", active, next);
            void Station(string name)
            {
                var state = typeof(Chapter02BasketMotion).GetField("state", Hidden);
                state.SetValue(baskets, Enum.Parse(state.FieldType, name));
            }
            void Phase(TaiyiBossPhase next)
            {
                var old = boss.Phase;
                Set(boss, "<Phase>k__BackingField", next);
                Call("OnBossPhase", old, next);
            }

            try
            {
                foreach (var id in new[] { "AD01", "BDN03", "BDN04", "BDN05", "VB01",
                                            "TY01", "TY02", "TY03", "TY04", "TY05", "TY06" })
                {
                    var line = narration.Script.Single(x => x.lineId == id);
                    string file = "Chapter02V2/" + id + ".wav";
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/Narration/" + file);
                    Check(line.audioFileName == file && clip && clip.length > 0f &&
                        !string.IsNullOrWhiteSpace(line.text) && !line.text.Contains("合帘") &&
                        !line.text.Contains("定目帘"), "台词与录音 " + id);
                }
                Check(arena.weights.Length == 3 && arena.pedestals.Length == 3 && boss && boss.profile, "考场引用");
                Call("BindValley");
                Set(baskets, "departureCountdownActive", true);
                Check(Ride() == "AD01", "压舱石倒数");
                Set(baskets, "departureCountdownActive", false);
                Check(Ride() == null && Stops("AD01", null), "离开 A 取消");
                Station("MovingA");
                Check(Ride() == null && !Stops("AD01", null), "A 移动不重复");
                Station("Middle");
                Set(baskets, "departureCountdownActive", true);
                Check(Ride() == null, "B 倒数不播 A");
                Set(baskets, "departureCountdownActive", false);
                Check(Stops("BDN03", null), "分控杆失效停止提示");
                Station("MovingB");
                Set(narration, "basketBStarted", true);
                Check(Ride() == "BDN04" && Stops("BDN03", "BDN04"), "B 下行打断上篮引导");
                Station("Bottom");
                Check(Ride() == null, "仅恢复到底层不播到站");
                Call("OnBasketBArrived");
                Check(Ride() == "BDN05" && Stops("BDN04", "BDN05"), "到站打断下行");
                var spoken = (HashSet<string>)typeof(Chapter02Narration).GetField("spoken", Hidden).GetValue(narration);
                spoken.Add("BDN05");
                Check(Ride() != "BDN05", "到站只播一次");

                var floor = boss.transform.position;
                floor.y = arena.arenaFloorY;
                Check(Cue(floor + Vector3.up * 80f) == null, "跨层不触发");
                Check(Cue(shrine.transform.position) == "VB01", "未学靠近可交互石碑");
                Set(shrine, "learned", true);
                Check(Cue(shrine.transform.position) == null, "已学不再提示");
                Check(Cue(floor) == "TY01", "进考场");
                Phase(TaiyiBossPhase.NormalBreathe);
                Check(Cue(floor) == null, "开战不提前预告平扫");
                Phase(TaiyiBossPhase.NormalSlam);
                Check(Stops("TY01", null), "重砸打断入口");
                Phase(TaiyiBossPhase.NormalBreathe);
                Check(Cue(floor) == "TY02", "首次平扫前空档");
                Phase(TaiyiBossPhase.NormalSweep);
                Phase(TaiyiBossPhase.NormalSlam);
                Phase(TaiyiBossPhase.NormalBreathe);
                Check(Cue(floor) == null, "后续循环不重复");
                var weight = arena.weights[0];
                Set(weight, "<State>k__BackingField", TaiyiWeightState.Falling);
                Check(Cue(floor) == null, "半空不催拾取");
                Set(weight, "<State>k__BackingField", TaiyiWeightState.Dropped);
                Check(Cue(floor) == "TY03", "落地空台可拾取");
                Set(weight, "<State>k__BackingField", TaiyiWeightState.HeldMiniature);
                Check(Cue(floor) == null, "已拿起停止");
                Phase(TaiyiBossPhase.SuppressedParalyzed);
                Check(Cue(floor) == null, "配重不足");
                Set(arena, "<SeatedCount>k__BackingField", boss.profile.totalRequiredWeights);
                var pen = route.player.GetComponent<GlyphPenController>();
                Check(pen, "实际笔绑定");
                // 开局由章节装备系统启用。编辑态按获得墨规笔后模拟，场景不保存。
                pen.enabled = true;
                route.player.GlyphPen = pen;
                var template = pen.activeTemplates.Single(x => x && x.effect is SealBossGlyphEffectDefinition);
                Check(pen.sealBoss == boss && pen.sealStele == shrine && shrine.completionFlowNode &&
                      shrine.defaultPlayer == route.player, "本场太仪、北洞石碑和玩家接线");
                var seal = (SealBossGlyphEffectDefinition)template.effect;
                Check(seal.fallbackBurstDamage == 90f && template.orderedStrokes &&
                    template.Preview().Length == 4, "封印符四笔与基础伤害");
                Check(Cue(floor) == "TY04", "实际封印符并已习");
                var shape = template.Preview();
                Check(template.Score(shape) >= template.threshold, "方框中竖上横下横");
                Check(template.Score(shape.Take(3).ToArray()) < template.threshold, "缺下横");
                Check(template.Score(new[] {shape[0], shape[1], shape[3], shape[2]}) < template.threshold, "上下横颠倒");
                Check(template.Score(new[] {shape[1], shape[0], shape[2], shape[3]}) < template.threshold, "中竖抢先");
                Check(template.Score(shape.Concat(new[]{shape[3]}).ToArray()) < template.threshold, "多画一笔");
                Check(template.Score(shape.Select(line => line.Select(p => p * .093f + new Vector2(.01f, -.02f)).ToArray()).ToArray())
                     >= template.threshold, "平移与缩放");
                Set(shrine, "learned", false);
                Check(Cue(floor) == "TY05", "未习强攻");
                Phase(TaiyiBossPhase.NormalBreathe);
                Check(Cue(floor) == null && Stops("TY05", null), "窗口过期");
                Phase(TaiyiBossPhase.Defeated);
                Check(Cue(floor) == "TY06", "击破结算");
                Set(narration, "finishPending", false);
                Check(Cue(floor) == null, "恢复既有终态不补播");
                Phase(TaiyiBossPhase.SuppressedParalyzed);
                Phase(TaiyiBossPhase.Sealed);
                Check(Cue(floor) == "TY06" && Stops("TY04", "TY06"), "封印结算");
                var actor = route.player.GetComponent<PlayerObj>();
                if (!actor) actor = route.player.gameObject.AddComponent<PlayerObj>();
                actor.Initialize(route.player.playerDefinition);
                Set(route.player, "playerObject", actor);
                Set(pen, "player", route.player);
                boss.ResetEncounter();
                boss.StartEncounter();
                Check(!pen.AvailableSeal(), "未读碑不能召出封印符");
                Check(actor.Model.CompleteFlow(shrine.completionFlowNode.EffectiveId) &&
                    pen.AvailableSeal() == template, "读取已习得流程标志");
                var board = new GameObject("封印试写").AddComponent<GlyphBoard>();
                board.Open(new[] { template }, false, true);
                double clock = 1;
                foreach (var stroke in shape)
                {
                    for (int i = 1; i < stroke.Length; i++)
                        for (int j = 0; j <= 25; j++)
                            board.Sample(Vector2.Lerp(stroke[i - 1], stroke[i], j / 25f) * .11f, true, clock += .015);
                    board.Sample(new Vector3(0f, 0f, -.08f), true, clock += .1);
                }
                Check(board.TrySubmit(clock + 1.1, out var drawn) && drawn == template, "四次抬笔采样成符");
                Check(!board.TrySubmit(clock + 2.1, out _), "同一笔迹不能重复提交");
                var cast = new GlyphEffectContext { bodyTracked = true, owner = actor.transform,
                    body = boss.transform.position + Vector3.right * (seal.maxSealRange + 1f) };
                float before = boss.Entity.Combat.Health;
                seal.BeginForBoss(cast, boss);
                Check(boss.Entity.Combat.Health == before, "范围外不扣血");
                cast.body = boss.transform.position + Vector3.right * 5f;
                seal.BeginForBoss(cast, boss);
                float loss = before - boss.Entity.Combat.Health;
                Check(loss > 0 && loss <= seal.fallbackBurstDamage && !boss.IsConcluded, "常态基础伤害受平衡减免");
                Debug.Log($"[ValleyVoice] seal base={seal.fallbackBurstDamage} actual={loss}");
                boss.TriggerGreatBalanceSuppression();
                int endings = 0;
                boss.BossConcluded += (_, bySeal) => { if (bySeal) endings++; };
                seal.BeginForBoss(cast, boss);
                seal.BeginForBoss(cast, boss);
                Check(boss.Phase == TaiyiBossPhase.Sealed && endings == 1 && !pen.AvailableSeal(), "压制一击封印、仅结算一次");
                Debug.Log($"[ValleyVoice] PASS {count} edit-mode checks (V3 assets + injected state)");
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
