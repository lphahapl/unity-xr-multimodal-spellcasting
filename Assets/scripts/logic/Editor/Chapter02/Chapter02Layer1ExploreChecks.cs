using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace NarutoVR.SealCombat.Editor
{
    public static class Chapter02Layer1ExploreChecks
    {
        const string ScenePath = "Assets/Scene/Chapter02_SuspendedPath_V3Whitebox.unity";
        const string BallastPrefabPath = "Assets/Art/Prefabs/怪物/残机偶/压舱石.prefab";
        const string ReportPath = "Logs/ch02-layer1-explore-checks.txt";

        static readonly string[] FormalMaterialPaths =
        {
            "Assets/Materials/Chapter02V3Whitebox/V3_Layer1_StoneDeck.mat",
            "Assets/Materials/Chapter02V3Whitebox/V3_Layer1_WalkwayStone.mat",
            "Assets/Materials/Chapter02V3Whitebox/V3_Layer1_DaisStone.mat",
            "Assets/Materials/Chapter02V3Whitebox/V3_Layer1_CliffSupport.mat",
        };

        public static void RebuildAndCheckBatch()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("请在 Unity 批处理模式下运行。");
            try
            {
                NarutoVR.Editor.Chapter02V3WhiteboxBuilder.RebuildChapterFlow();
                RunBatch();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Chapter02MohistPuzzleChecks.RunBatch();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunBatch()
        {
            Directory.CreateDirectory("Logs");
            var lines = new List<string>
            {
                $"=== Chapter02Layer1ExploreChecks ({DateTimeOffset.Now:yyyy-MM-ddTHH:mm:sszzz}) ==="
            };

            void Assert(bool cond, string label)
            {
                if (!cond)
                {
                    lines.Add("FAIL " + label);
                    File.WriteAllLines(ReportPath, lines);
                    throw new InvalidOperationException("Check failed: " + label);
                }
                lines.Add("PASS " + label);
            }

            try
            {
                // 1. Validate formal PBR materials & tiling
                foreach (string matPath in FormalMaterialPaths)
                {
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    Assert(mat != null, $"material exists: {matPath}");
                    Assert(mat.shader && mat.shader.name == "Universal Render Pipeline/Lit", $"shader is URP Lit: {matPath}");
                    Assert(mat.GetTexture("_BaseMap") != null, $"_BaseMap assigned: {matPath}");
                    Assert(mat.GetTexture("_BumpMap") != null, $"_BumpMap assigned: {matPath}");
                    Vector2 scale = mat.GetTextureScale("_BaseMap");
                    Assert(scale.x > 1f && scale.y >= 1f, $"tiling > 1 ({scale}): {matPath}");
                }

                // 2. Open target whitebox scene and inspect unified GlyphHeavyBody + chest + stele
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                Assert(scene.IsValid(), "opened V3 whitebox scene cleanly");

                var triggerBodies = scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<GlyphHeavyBody>(true))
                    .Where(h => h && h.clearedFlowNode != null)
                    .ToArray();
                Assert(triggerBodies.Length == 1, $"single GlyphHeavyBody with clearedFlowNode found (count={triggerBodies.Length})");
                var heavy = triggerBodies[0];
                Assert(heavy.GetComponent<BallastStone>() == null, "native pinning stone stripped A-basket BallastStone component");
                Assert(heavy.player != null, "GlyphHeavyBody.player wired");
                Assert(heavy.CanManipulate, "GlyphHeavyBody.CanManipulate is true");
                Assert(heavy.Body && !heavy.Body.isKinematic, "GlyphHeavyBody Rigidbody is non-kinematic");
                var stoneCol = heavy.GetComponent<BoxCollider>();
                Assert(stoneCol != null && stoneCol.enabled, "GlyphHeavyBody BoxCollider present and enabled");
                Assert(heavy.clearedFlowNode != null, "GlyphHeavyBody.clearedFlowNode wired");
                Assert(heavy.statusRingRenderer != null && heavy.lockedRingMaterial != null && heavy.unlockedRingMaterial != null,
                    "status ring renderer & locked/unlocked materials wired");

                // 2b. Verify exact physics & visual parity with native 压舱石.prefab + BallastStone.Drop()
                var ballastPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BallastPrefabPath);
                Assert(ballastPrefab != null, $"native prefab exists: {BallastPrefabPath}");
                var prefabRb = ballastPrefab.GetComponent<Rigidbody>();
                var prefabCol = ballastPrefab.GetComponent<BoxCollider>();
                Assert(prefabRb != null && prefabCol != null, "native prefab has Rigidbody & BoxCollider");
                Assert(Mathf.Approximately(heavy.Body.mass, prefabRb.mass),
                    $"Rigidbody.mass matches prefab ({heavy.Body.mass} == {prefabRb.mass})");
                Assert(Mathf.Approximately(heavy.Body.linearDamping, prefabRb.linearDamping),
                    $"Rigidbody.linearDamping matches prefab ({heavy.Body.linearDamping} == {prefabRb.linearDamping})");
                Assert(Mathf.Approximately(heavy.Body.angularDamping, prefabRb.angularDamping),
                    $"Rigidbody.angularDamping matches prefab ({heavy.Body.angularDamping} == {prefabRb.angularDamping})");
                Assert(heavy.Body.collisionDetectionMode == prefabRb.collisionDetectionMode,
                    $"Rigidbody.collisionDetectionMode matches prefab ({heavy.Body.collisionDetectionMode} == {prefabRb.collisionDetectionMode})");
                var expectedConstraints = prefabRb.constraints & ~RigidbodyConstraints.FreezeRotation;
                Assert(heavy.Body.constraints == expectedConstraints,
                    $"Rigidbody.constraints matches BallastStone.Drop() ({heavy.Body.constraints} == {expectedConstraints})");
                Assert(stoneCol.size == prefabCol.size && stoneCol.center == prefabCol.center,
                    $"BoxCollider dimensions match prefab (size={stoneCol.size}, center={stoneCol.center})");
                Assert(stoneCol.sharedMaterial == prefabCol.sharedMaterial,
                    "BoxCollider sharedMaterial matches prefab");
                Assert(heavy.transform.Find("千钧刻度引槽") == null,
                    "no artificial yellow bar attached to native pinning stone");

                var chests = scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<SupplyRewardContainerInteractable>(true))
                    .Where(c => c.name == "千钧锁匣_考工补给箱")
                    .ToArray();
                Assert(chests.Length == 1, $"SupplyRewardContainerInteractable '千钧锁匣_考工补给箱' found (count={chests.Length})");
                var chest = chests[0];
                Assert(chest.config != null, "chest ContainerConfigSO wired");
                Assert(chest.movingPart != null, "chest movingPart (lid hinge) wired");
                Assert(chest.spawnAnchor != null, "chest spawnAnchor wired");
                Assert(chest.pineInkSupply != null, "chest pineInkSupply wired");
                Assert(chest.rewardKind == SupplyRewardKind.ChapterPineInk, "chest rewardKind is ChapterPineInk");
                Assert(chest.completionFlowNode != null, "chest completionFlowNode wired");
                Assert(chest.flowCondition != null && chest.flowCondition.requiredFlows != null &&
                    chest.flowCondition.requiredFlows.Contains(heavy.clearedFlowNode),
                    "chest flowCondition requires heavy.clearedFlowNode");

                Physics.SyncTransforms();
                Assert(Mathf.Abs(stoneCol.bounds.min.y - 80.22f) <= 0.03f,
                    $"pinning stone grounded flush on dais (minY={stoneCol.bounds.min.y:F3})");
                foreach (var c in chest.GetComponentsInChildren<Collider>(true))
                {
                    if (!c || c.isTrigger || !c.enabled) continue;
                    Assert(!stoneCol.bounds.Intersects(c.bounds),
                        $"pinning stone does not intersect chest collider '{c.name}' on spawn");
                }

                // M01: 校验上层探索口护栏碰撞盒已切分：开口中央与南北两端胶囊双向无阻挡，开口外南北护栏仍完整防坠
                bool CanPassLayer1Opening(float z)
                {
                    Vector3 a0 = new Vector3(0.2f, 80.35f, z);
                    Vector3 a1 = new Vector3(0.2f, 81.45f, z);
                    if (Physics.CapsuleCast(a0, a1, 0.28f, Vector3.right, 3.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        return false;
                    Vector3 b0 = new Vector3(3.8f, 80.35f, z);
                    Vector3 b1 = new Vector3(3.8f, 81.45f, z);
                    if (Physics.CapsuleCast(b0, b1, 0.28f, Vector3.left, 3.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        return false;
                    return true;
                }
                foreach (float openZ in new[] { 30.0f, 32.8f, 35.6f })
                    Assert(CanPassLayer1Opening(openZ), $"M01 upper exploration opening Z={openZ:F1} allows bidirectional player capsule");
                foreach (float guardZ in new[] { 25.0f, 40.5f })
                    Assert(!CanPassLayer1Opening(guardZ), $"M01 outside guardrail Z={guardZ:F1} retains anti-fall collider");

                var steles = scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<SurveySteleInteractable>(true))
                    .ToArray();
                Assert(steles.Length == 1, $"SurveySteleInteractable found (count={steles.Length})");
                var stele = steles[0];
                Assert(stele.inscriptionLines != null && stele.inscriptionLines.Length >= 3, "stele has >= 3 inscription paragraphs");
                Assert(stele.completionFlowNode != null, "stele completionFlowNode wired");

                var sources = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ChapterFlowObject>(true)).ToArray();
                var flow = (ObjectiveChapterFlow)heavy.player.chapter;
                Assert(flow && flow.rpg == heavy.player && sources.All(o => o.defaultPlayer == heavy.player),
                    $"all {sources.Length} ChapterFlowObjects reference the same player");
                var puzzle = sources.OfType<GouguTenonPuzzleInteractable>().Single();
                var leaf = sources.OfType<CopperLeafPickupInteractable>().Single(l => l.leafId == "leaf.gougu");
                Assert(puzzle.rpg == heavy.player && leaf.rpg == heavy.player && leaf.unlockTriggerSource == puzzle &&
                    leaf.unlockCondition.requiredFlows.Contains(puzzle.solvedFlowNode) && leaf.autoCommitInventoryAndSeat,
                    "Gougu puzzle -> unlocked leaf -> automatic collection and seating wired");
                var nodes = new[] { heavy.clearedFlowNode, chest.completionFlowNode, stele.completionFlowNode,
                    puzzle.solvedFlowNode, leaf.collectedFlowNode, leaf.seatedFlowNode };
                Assert(nodes.All(n => n) && nodes.Distinct().Count() == 6 && flow.optionalFlows.Length == 6 &&
                    nodes.All(n => flow.optionalFlows.Count(o => o.condition.requiredFlows.Single() == n) == 1),
                    "six distinct optional objectives match the actual producers");
                string[] route = { "CH02_BRIDGE_APPROACH", "CH02_BRIDGE_DRAW", "CH02_REACH_HUB", "CH02_WORKSHOP_TENON", "CH02_B_DESCENT" };
                var rubbing = sources.OfType<GlyphRubbingInteractable>().SingleOrDefault();
                Assert(rubbing && rubbing.completionFlowNode, "altar main-line GlyphRubbingInteractable & completionFlowNode wired");
                Assert(flow.stages.Select(s => s.stage.stageId).SequenceEqual(route) &&
                    heavy.player.stages.Select(s => s.stageId).SequenceEqual(route) &&
                    flow.stages.All(s => s.stage.stageId == "CH02_REACH_HUB"
                        ? (s.objectives.Length == 2 && s.objectives[0] && !(s.objectives[0] is CompletedFlowChapterObjective) &&
                           s.objectives[1] is CompletedFlowChapterObjective cf &&
                           cf.condition?.requiredFlows?.Length == 1 && cf.condition.requiredFlows[0] == rubbing.completionFlowNode)
                        : (s.objectives.Length == 1 && s.objectives[0] && !(s.objectives[0] is CompletedFlowChapterObjective))),
                    "five mandatory stages preserved with altar rubbing main-line objective on CH02_REACH_HUB");
                VerifyOptionalProgress(flow, route, Assert);

                // 3. Deterministic behavior checks (locked -> Qianjun move unlock -> chest open -> stele read)
                var completedFlows = new HashSet<string>();
                Assert(!heavy.IsDisplacementUnlocked, "initial displacement trigger state is locked");
                bool initiallyAllowed = chest.flowCondition.IsSatisfied(id => completedFlows.Contains(id), out string blockReason);
                Assert(!initiallyAllowed && !string.IsNullOrEmpty(blockReason) && blockReason.Contains("千钧符"),
                    $"chest blocked before moving stone ({blockReason})");

                // Evaluate before impulse/move stays locked; after ApplyGlyphImpulse + displacement unlocks
                Assert(!heavy.EvaluateDisplacementTrigger(), "evaluating before movement remains locked");
                heavy.ApplyGlyphImpulse(new Vector3(14f, 0f, -5f));
                heavy.transform.position += new Vector3(1.25f, 0f, -0.35f);
                Assert(heavy.EvaluateDisplacementTrigger() && heavy.IsDisplacementUnlocked && heavy.MovedByGlyph,
                    $"Qianjun impulse + displacement unlocked trigger (disp={heavy.HorizontalDisplacement:F2}m)");
                Assert(heavy.statusRingRenderer.sharedMaterial == heavy.unlockedRingMaterial,
                    "status ring switched to unlocked material");

                completedFlows.Add(heavy.clearedFlowNode.EffectiveId);
                bool unlockedAllowed = chest.flowCondition.IsSatisfied(id => completedFlows.Contains(id), out string postUnlockReason);
                Assert(unlockedAllowed && string.IsNullOrEmpty(postUnlockReason), "chest flowCondition satisfied after stone cleared");

                Quaternion closedRot = chest.movingPart.localRotation;
                Assert(chest.TryInteract(default), "chest.TryInteract succeeds");
                chest.TickContainer(0.6f);
                Assert(chest.State == ContainerState.Opened, "chest reaches ContainerState.Opened after TickContainer(0.6f)");
                float openAngle = Quaternion.Angle(closedRot, chest.movingPart.localRotation);
                Assert(openAngle > 60f, $"chest lid hinged open ({openAngle:F1} deg)");

                for (int i = 0; i < 3; i++)
                {
                    Assert(stele.TryInteract(default), $"stele TryInteract #{i + 1} succeeds");
                    Assert(stele.CurrentLineIndex == i && !string.IsNullOrWhiteSpace(stele.CurrentLineText),
                        $"stele paragraph #{i + 1} non-empty: {stele.CurrentLineText}");
                }
                Assert(stele.ReadCount == 3, "stele ReadCount == 3");

                int passCount = lines.Count(l => l.StartsWith("PASS ", StringComparison.Ordinal));
                lines.Add($"PASS TOTAL={passCount}");
                lines.Add("PASS END");
                File.WriteAllLines(ReportPath, lines);
                Debug.Log($"[Chapter02Layer1ExploreChecks] PASS TOTAL={passCount}");
            }
            catch (Exception ex)
            {
                lines.Add("FAIL EXCEPTION: " + ex);
                File.WriteAllLines(ReportPath, lines);
                throw;
            }
        }

        // 复用真节点和阶段 ID，在内存中以信号替代每段的物理玩法，验证章节目标仲裁。
        static void VerifyOptionalProgress(ObjectiveChapterFlow source, string[] route, Action<bool, string> check)
        {
            var root = Chapter02MohistPuzzleChecks.CreateReadyMockPlayer(out var owner, out var stage, out string tempDir);
            try
            {
                var chapter = root.AddComponent<ObjectiveChapterFlow>();
                owner.chapter = chapter;
                chapter.rpg = owner;
                owner.route = source.rpg.route;
                owner.skills.catalog = source.rpg.skills.catalog;
                owner.Model.Chapter.Configure(route);
                chapter.optionalFlows = source.optionalFlows;
                chapter.stages = source.stages.Select(row => new ChapterObjectiveStage
                {
                    stage = row.stage,
                    objectives = new ChapterObjective[] { root.AddComponent<SignalChapterObjective>() }
                }).ToArray();
                chapter.ValidateChapter(owner);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var tick = typeof(ObjectiveChapterFlow).GetMethod("Update", flags);
                var restore = typeof(ObjectiveChapterFlow).GetMethod("Restore", flags);
                var fresh = owner.Model.ForkGrowth();
                foreach (var row in chapter.stages)
                {
                    tick.Invoke(chapter, null);
                    check(!chapter.ObjectiveMet && chapter.optionalFlows.All(o => o.IsRunning && !o.IsComplete),
                        row.stage.stageId + " starts pending with empty optional progress");
                    ((SignalChapterObjective)row.objectives[0]).Complete();
                    check(chapter.ObjectiveMet, row.stage.stageId + " accepts main signal alone");
                    check(owner.Model.ClaimStage(row.stage.stageId, 0, Array.Empty<string>()), row.stage.stageId + " claimed in mock model");
                }

                check(owner.CampaignComplete, "all five stages claimed without optional objectives");
                owner.Model.AdoptGrowth(fresh);
                tick.Invoke(chapter, null);
                foreach (var optional in chapter.optionalFlows)
                {
                    var node = optional.condition.requiredFlows.Single();
                    owner.MarkFlowCompleted(node);
                    check(optional.IsComplete && !chapter.ObjectiveMet, "optional progress independent: " + node.EffectiveId);
                }
                owner.Model.ClaimStage(route[0], 0, Array.Empty<string>());
                tick.Invoke(chapter, null);
                check(chapter.optionalFlows.All(o => o.IsComplete), "all six survive a stage change");
                var saved = owner.Model.ForkGrowth();
                owner.Model.AdoptGrowth(fresh);
                restore.Invoke(chapter, null);
                check(chapter.optionalFlows.All(o => !o.IsRunning), "checkpoint restore releases optional observers");
                owner.Model.AdoptGrowth(saved);
                tick.Invoke(chapter, null);
                check(chapter.optionalFlows.All(o => o.IsComplete), "checkpoint rebind reads persisted node state");
            }
            finally
            {
                var chapter = root.GetComponent<ObjectiveChapterFlow>();
                if (chapter) typeof(ObjectiveChapterFlow).GetMethod("Restore", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(chapter, null);
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(stage);
                Chapter02MohistPuzzleChecks.CleanupTempDir(tempDir);
            }
        }
    }
}
