#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.SealCombat.Editor
{
    public static class Chapter02GlyphTeachingChecks
    {
        const string ScenePath = "Assets/Scene/Chapter02_SuspendedPath_V3Whitebox.unity";
        const string ReportPath = "Logs/ch02-glyph-teaching-checks.txt";

        public static void RebuildAndRunAllBatch()
        {
            if (!Application.isBatchMode)
                throw new InvalidOperationException("请在 Unity 批处理模式下运行。");

            try
            {
                NarutoVR.Editor.Chapter02V3WhiteboxBuilder.RebuildChapterFlow();
                GlyphTemplateChecks.Run();
                GlyphBoardChecks.Run();
                int wristCount = WristMenuChecks.Run();
                Debug.Log($"[Chapter02GlyphTeachingChecks] WristMenuChecks PASS ({wristCount})");
                Chapter02Layer1ExploreChecks.RunBatch();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Chapter02MohistPuzzleChecks.RunBatch();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                NarutoVR.Editor.Chapter02ValleyNarrationChecks.RunBatch();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Run();
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("Tools/NarutoVR/第二章V3白盒/校验祭坛摹本与准望匣画符教学")]
        public static void Run()
        {
            Directory.CreateDirectory("Logs");
            var lines = new List<string>
            {
                $"=== Chapter02GlyphTeachingChecks ({DateTimeOffset.Now:yyyy-MM-ddTHH:mm:sszzz}) ==="
            };

            void Assert(bool cond, string label)
            {
                if (!cond)
                {
                    lines.Add("FAIL " + label);
                    File.WriteAllLines(ReportPath, lines);
                    throw new InvalidOperationException("[GlyphTeaching] FAIL: " + label);
                }
                lines.Add("PASS " + label);
            }

            try
            {
                // 1. Validate GlyphTemplate teaching data on all 3 Chapter 2 glyphs
                var passage = AssetDatabase.LoadAssetAtPath<GlyphTemplate>("Assets/Art/Glyphs/通渡符.asset");
                var qianjun = AssetDatabase.LoadAssetAtPath<GlyphTemplate>("Assets/Art/Glyphs/千钧符.asset");
                var seal = AssetDatabase.LoadAssetAtPath<GlyphTemplate>("Assets/Art/Glyphs/封印符.asset");
                Assert(passage && qianjun && seal, "all three Chapter 2 glyph assets exist");
                Assert(qianjun.storyStrokeHints != null && qianjun.storyStrokeHints.Length == 3,
                    $"千钧符 has 3 storyStrokeHints (actual={qianjun.storyStrokeHints?.Length ?? 0})");
                Assert(!string.IsNullOrWhiteSpace(qianjun.teachingSource) && !string.IsNullOrWhiteSpace(qianjun.teachingUsageHint),
                    "千钧符 has teachingSource and teachingUsageHint");
                Assert(!string.IsNullOrWhiteSpace(passage.teachingSource) && !string.IsNullOrWhiteSpace(passage.teachingUsageHint),
                    "通渡符 has teachingSource and teachingUsageHint");
                Assert(passage.Title == "通渡符", $"通渡符 displayName unified to 通渡符 (actual={passage.Title})");
                var drawStage = AssetDatabase.LoadAssetAtPath<RpgStageDefinition>("Assets/ScriptableObjects/Chapter02Workshop/CH02_BRIDGE_DRAW.asset");
                var reachStage = AssetDatabase.LoadAssetAtPath<RpgStageDefinition>("Assets/ScriptableObjects/Chapter02Workshop/CH02_REACH_HUB.asset");
                Assert(drawStage && drawStage.displayName.Contains("通渡符") && !drawStage.displayName.Contains("通路符") &&
                    drawStage.instructions.Contains("通渡符") && !drawStage.instructions.Contains("通路符"),
                    "CH02_BRIDGE_DRAW unified to 通渡符");
                Assert(reachStage && reachStage.instructions.Contains("朱砂祭坛") && reachStage.instructions.Contains("千钧符摹本"),
                    "CH02_REACH_HUB instructions include 朱砂祭坛 & 千钧符摹本");
                Assert(seal.storyStrokeHints != null && seal.storyStrokeHints.Length == 4 &&
                    !string.IsNullOrWhiteSpace(seal.teachingSource) && !string.IsNullOrWhiteSpace(seal.teachingUsageHint),
                    "封印符 has 4 storyStrokeHints, teachingSource, and teachingUsageHint");

                // 2. Validate V3Whitebox scene wiring for 朱砂祭坛, rubbing, main-line objective, gold trail & North Cave stele
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                Assert(scene.IsValid(), "opened V3Whitebox scene");

                T One<T>() where T : Component => scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<T>(true)).Single();

                var altarTf = scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                    .FirstOrDefault(t => t && t.name == "朱砂祭坛");
                Assert(altarTf != null, "朱砂祭坛 exists");
                var whiteboxRenderer = altarTf.GetComponent<MeshRenderer>();
                Assert(whiteboxRenderer && !whiteboxRenderer.enabled, "朱砂祭坛 old whitebox MeshRenderer disabled");
                var visualRoot = altarTf.Find("朱砂祭坛_高模视觉");
                Assert(visualRoot != null && visualRoot.GetComponentsInChildren<MeshRenderer>(true).Length >= 8,
                    "朱砂祭坛 formal visual assembly built");
                foreach (var mr in visualRoot.GetComponentsInChildren<MeshRenderer>(true))
                {
                    foreach (var mat in mr.sharedMaterials)
                    {
                        Assert(mat && mat.shader && mat.shader.name != "Hidden/InternalErrorShader",
                            $"altar visual material valid on {mr.name}");
                    }
                }

                var rubbing = One<GlyphRubbingInteractable>();
                Assert(rubbing.transform.parent == altarTf, "千钧符摹本 placed under 朱砂祭坛");
                Assert(rubbing.glyphTemplate == qianjun, "rubbing.glyphTemplate == 千钧符");
                Assert(rubbing.completionFlowNode && rubbing.completionFlowNode.EffectiveId == "ch02.altar.qianjun_rubbing_taken",
                    "rubbing.completionFlowNode wired to ch02.altar.qianjun_rubbing_taken");
                Assert(rubbing.rubbingVisualRoot && rubbing.glowingAuraRoot && rubbing.interactionAnchor,
                    "rubbing visual root, aura root, and interactionAnchor wired");
                Assert(rubbing.openWristTeachingOnTake && rubbing.armFirstDrawGuide && rubbing.blockDuringCombat,
                    "rubbing configured for wrist teaching popup, first-draw guide, and combat guard");

                var altarCol = altarTf.GetComponent<BoxCollider>();
                Physics.SyncTransforms();
                Assert(altarCol && rubbing.interactionAnchor.position.y > altarCol.bounds.max.y + 0.08f,
                    $"rubbing interactionAnchor clearly above altar BoxCollider top ({rubbing.interactionAnchor.position.y:F2} > {altarCol.bounds.max.y:F2})");

                var flow = One<ObjectiveChapterFlow>();
                var reachHub = flow.stages.Single(s => s.stage && s.stage.stageId == "CH02_REACH_HUB");
                Assert(reachHub.objectives.OfType<CompletedFlowChapterObjective>()
                    .Any(o => o.condition?.requiredFlows?.Contains(rubbing.completionFlowNode) == true),
                    "CH02_REACH_HUB requires altar rubbing completionFlowNode");
                Assert(!flow.optionalFlows.Any(o => o && o.condition?.requiredFlows?.Contains(rubbing.completionFlowNode) == true),
                    "altar rubbing is mandatory main-line, not optional");

                var trail = One<Chapter02GoldTrail>();
                int rubbingLeg = (int)Chapter02GoldTrail.Leg.AltarToRubbing;
                Assert(trail.altarRubbing == rubbing && trail.legs != null && trail.legs.Length > rubbingLeg &&
                    trail.legs[rubbingLeg]?.route != null && trail.legs[rubbingLeg].destination != null,
                    "Chapter02GoldTrail wired with AltarToRubbing leg");

                var motion = One<Chapter02BasketMotion>();
                var bridge = One<Chapter02BridgeEquipment>();
                var pen = trail.player.GetComponent<GlyphPenController>();
                Assert(motion.requiredUpperRubbing == rubbing, "Chapter02BasketMotion.requiredUpperRubbing wired");
                Assert(bridge.altarRubbing == rubbing, "Chapter02BridgeEquipment.altarRubbing wired");
                Assert(pen && pen.qianjunRubbingFlowNode == rubbing.completionFlowNode, "GlyphPenController.qianjunRubbingFlowNode wired");

                var sealStele = One<SealGlyphSteleInteractable>();
                Assert(sealStele.sealTemplate == seal && sealStele.openWristTeachingOnLearn,
                    "North Cave SealGlyphSteleInteractable wired with 封印符 & openWristTeachingOnLearn");
                Assert(sealStele.practicePanel != null && sealStele.practicePanel.board != null &&
                    sealStele.practicePanel.template == seal && !sealStele.practicePanel.IsWaiting,
                    "North Cave optional practice GlyphStoryPanel wired and initially closed");

                var narration = One<Chapter02Narration>();
                Assert(narration.Script != null && narration.Script.Length == Chapter02V2NarrationInstaller.ExpectedLineCount,
                    $"Chapter02Narration wired with {Chapter02V2NarrationInstaller.ExpectedLineCount} lines (actual={narration.Script?.Length ?? 0})");
                foreach (var newId in new[] { "AL03", "AL04", "HT_AL", "VB02" })
                {
                    Assert(narration.Script.Any(l => l != null && l.lineId == newId && !string.IsNullOrWhiteSpace(l.text)),
                        $"Chapter02Narration includes new line {newId}");
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Resources/Narration/Chapter02V2/{newId}.wav");
                    Assert(clip != null && clip.length > 1f, $"Chapter02V2/{newId}.wav imported with valid duration ({clip?.length ?? 0f:F2}s)");
                }

                // 3. Behavioral simulation: WristMenu glyph visibility + altar rubbing popup + North Cave stele popup
                RunBehavioralSimulation(passage, qianjun, seal, rubbing.completionFlowNode, sealStele.completionFlowNode, Assert);

                int passCount = lines.Count(l => l.StartsWith("PASS ", StringComparison.Ordinal));
                lines.Add($"PASS TOTAL={passCount}");
                lines.Add("PASS END");
                File.WriteAllLines(ReportPath, lines);
                Debug.Log($"[Chapter02GlyphTeachingChecks] PASS TOTAL={passCount}");
            }
            catch (Exception ex)
            {
                lines.Add("FAIL EXCEPTION: " + ex);
                File.WriteAllLines(ReportPath, lines);
                throw;
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        static void RunBehavioralSimulation(
            GlyphTemplate passage,
            GlyphTemplate qianjun,
            GlyphTemplate seal,
            FlowNodeSO altarNode,
            FlowNodeSO sealNode,
            Action<bool, string> assert)
        {
            var root = Chapter02MohistPuzzleChecks.CreateReadyMockPlayer(out var player, out var stage, out string tempDir);
            GameObject altarGo = null;
            GameObject steleGo = null;
            try
            {
                if (!player.locomotion) player.locomotion = root.AddComponent<RpgLocomotionController>();
                player.locomotion.rigRoot = root.transform;
                var head = new GameObject("SimHead").transform;
                head.SetParent(root.transform, false);
                head.position = new Vector3(0f, 1.7f, 0f);
                player.locomotion.head = head;

                var view = root.AddComponent<WristMenuView>();
                view.audioFeedback = false;
                var menu = root.AddComponent<WristMenuController>();
                menu.view = view;
                player.wristMenu = menu;

                var pen = root.AddComponent<GlyphPenController>();
                pen.activeTemplates = new[] { passage, qianjun, seal };
                pen.qianjunRubbingFlowNode = altarNode;
                player.GlyphPen = pen;

                steleGo = new GameObject("SimSealStele");
                var stele = steleGo.AddComponent<SealGlyphSteleInteractable>();
                stele.defaultPlayer = player;
                stele.completionFlowNode = sealNode;
                stele.sealTemplate = seal;
                stele.openWristTeachingOnLearn = true;
                var practiceGo = new GameObject("SimPracticeBoard");
                practiceGo.transform.SetParent(steleGo.transform, false);
                var practiceBoard = practiceGo.AddComponent<GlyphBoard>();
                var practicePanel = practiceGo.AddComponent<GlyphStoryPanel>();
                practicePanel.board = practiceBoard;
                practicePanel.template = seal;
                stele.practicePanel = practicePanel;
                pen.sealStele = stele;

                altarGo = new GameObject("SimAltarRubbing");
                var visual = new GameObject("Visual");
                visual.transform.SetParent(altarGo.transform, false);
                var aura = new GameObject("Aura");
                aura.transform.SetParent(altarGo.transform, false);
                var rubbing = altarGo.AddComponent<GlyphRubbingInteractable>();
                rubbing.defaultPlayer = player;
                rubbing.glyphTemplate = qianjun;
                rubbing.completionFlowNode = altarNode;
                rubbing.rubbingVisualRoot = visual;
                rubbing.glowingAuraRoot = aura;
                rubbing.openWristTeachingOnTake = true;
                rubbing.armFirstDrawGuide = true;
                rubbing.saveCheckpointOnTake = false;

                view.EnsureBuilt();
                assert(WristMenuChecks.HasExpectedTargets(view), "WristMenuView keeps exact 15 interactive targets");

                // Before learning 封印符: 千钧符 & 通渡符 visible, 封印符 hidden
                var entries = new List<GlyphPenController.GlyphTeachingEntry>();
                pen.CollectGlyphTeachingEntries(player, includeUndiscovered: false, entries);
                assert(entries.Count == 2 && entries.Any(e => e.Template == qianjun && e.Unlocked) &&
                    entries.Any(e => e.Template == passage && e.Unlocked) &&
                    !entries.Any(e => e.Template == seal),
                    "before stele: 千钧符 & 通渡符 unlocked/visible in Zhunwang Box, 封印符 hidden");

                var ctx = new InteractionContext(player, false, default, Vector3.zero, false);
                assert(rubbing.CanInteract(ctx, out _), "altar rubbing interactable outside combat");

                // Taking altar rubbing: marks flow, hides visual/aura, arms first-draw guide, pops up Zhunwang Box on 千钧符
                assert(rubbing.OnInteract(ctx), "altar rubbing OnInteract succeeds");
                assert(rubbing.IsTaken && player.IsFlowDone(altarNode), "altar rubbing marks completionFlowNode done");
                assert(!visual.activeSelf && !aura.activeSelf, "altar rubbing hides scroll visual & aura after taking");
                assert(pen.GuidedTemplate == qianjun, "altar rubbing arms first-draw trace guide for 千钧符");
                assert(menu.PanelOpen && menu.PanelKind == WristPanelKind.Glyph,
                    "altar rubbing opens Zhunwang Box on Glyph panel");
                var titleText = view.OwnedRoot.transform.Find("独立术式面板/标题")?.GetComponent<Text>()?.text;
                var glyphGraphic = view.OwnedRoot.transform.Find("独立术式面板/画符教学卡/符纸展示面/符形矢量范本")?.GetComponent<GlyphStrokeGraphic>();
                var strokesText = view.OwnedRoot.transform.Find("独立术式面板/画符教学卡/逐笔拆解")?.GetComponent<Text>()?.text;
                assert(titleText == qianjun.Title, $"Zhunwang Box displays 千钧符 title (actual={titleText})");
                assert(glyphGraphic != null && glyphGraphic.lines != null && glyphGraphic.lines.Count == 3,
                    $"Zhunwang Box renders 3 vector strokes for 千钧符 (actual={glyphGraphic?.lines?.Count ?? -1})");
                assert(!string.IsNullOrEmpty(strokesText) && strokesText.Contains("顶横") && strokesText.Contains("重砣梯框"),
                    "Zhunwang Box shows 3-stroke breakdown for 千钧符");
                assert(!rubbing.OnInteract(ctx), "altar rubbing rejects duplicate take");

                // Learning 封印符 at North Cave stele: marks flow, pops up Zhunwang Box on 封印符, opens safe practice board
                assert(stele.OnInteract(ctx), "North Cave SealGlyphStele OnInteract succeeds");
                assert(stele.IsLearned && player.IsFlowDone(sealNode), "North Cave stele marks Flow_Glyph_SealBoss_Learned done");
                assert(menu.PanelOpen && menu.PanelKind == WristPanelKind.Glyph, "stele opens Zhunwang Box on Glyph panel");
                titleText = view.OwnedRoot.transform.Find("独立术式面板/标题")?.GetComponent<Text>()?.text;
                assert(titleText == seal.Title, $"Zhunwang Box displays 封印符 title (actual={titleText})");
                assert(glyphGraphic != null && glyphGraphic.lines != null && glyphGraphic.lines.Count == 4,
                    $"Zhunwang Box renders 4 vector strokes for 封印符 (actual={glyphGraphic?.lines?.Count ?? -1})");
                assert(practicePanel.IsWaiting, "North Cave safe practice GlyphStoryPanel unfolds after learning");

                // After learning 封印符: all 3 glyphs visible in Zhunwang Box
                pen.CollectGlyphTeachingEntries(player, includeUndiscovered: false, entries);
                assert(entries.Count == 3 && entries.Any(e => e.Template == seal && e.Unlocked),
                    "after stele: all 3 glyphs visible & unlocked in Zhunwang Box");

                view.ReleaseVisuals(true);
            }
            finally
            {
                if (altarGo) UnityEngine.Object.DestroyImmediate(altarGo);
                if (steleGo) UnityEngine.Object.DestroyImmediate(steleGo);
                if (root) UnityEngine.Object.DestroyImmediate(root);
                if (stage) UnityEngine.Object.DestroyImmediate(stage);
                Chapter02MohistPuzzleChecks.CleanupTempDir(tempDir);
            }
        }
    }
}
#endif
