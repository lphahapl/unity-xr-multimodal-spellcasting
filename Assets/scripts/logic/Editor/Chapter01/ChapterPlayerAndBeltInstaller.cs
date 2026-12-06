#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using NarutoVR.LoreBook;
using NarutoVR.SealCombat;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Items;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealLab;
using NeuGameMRTools.Runtime.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace NarutoVR.Editor
{
    public sealed class InstalledPlayerRig
    {
        public LinearRpgController Player;
        public ChapterToolBelt Belt;
        public ChapterRationSupply RationSupply;
        public ChapterPineInkSupply PineInkSupply;
        public ChapterStakeSupply StakeSupply;
        public NavigationNode SpawnNode;
    }

    public static class ChapterPlayerAndBeltInstaller
    {
        const string DonorScenePath = "Assets/Scene/Chapter01_Courtyard.unity";
        const string DefaultPlayerPath = "Assets/ScriptableObjects/玩家定义配置/默认玩家.asset";
        const string EnemyCatalogPath = "Assets/ScriptableObjects/敌人目录配置/本关怪物目录.asset";
        const string ToolBeltPrefabPath = "Assets/Art/Prefabs/Props/ShenShangToolBelt/ChapterToolBelt.prefab";
        const string ZhunwangPrefabPath = "Assets/Art/Prefabs/Props/Zhunwang/ButtonSplit/Zhunwang_ButtonSplit.prefab";
        const string RationPouchPrefabPath = "Assets/Art/Prefabs/Props/TravelRation/TravelRationPouch.prefab";
        const string PineInkPrefabPath = "Assets/Prefabs/Items/PineInkItem.prefab";
        const string PineInkRecoveryPath = "Assets/ScriptableObjects/物品效果配置/醒神松墨回度力.asset";
        const string StakePrefabPath = "Assets/Samples/ToolBeltItems/ChapterStakeGraybox.prefab";

        public static InstalledPlayerRig Install(
            Scene targetScene,
            Vector3 spawnFloorPos,
            string saveFileName,
            RpgStageDefinition stage,
            bool autoLoad = false,
            bool autoEnableBelt = true)
        {
            if (!targetScene.IsValid() || !targetScene.isLoaded)
                throw new InvalidOperationException("Target scene must be valid and loaded.");
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Cannot install player rig while in Play Mode.");
            if (!stage)
                throw new ArgumentNullException(nameof(stage));

            Scene existingDonor = SceneManager.GetSceneByPath(DonorScenePath);
            bool donorAlreadyOpen = existingDonor.IsValid() && existingDonor.isLoaded;
            if (donorAlreadyOpen && existingDonor == targetScene)
                throw new InvalidOperationException("Cannot install player into donor scene Chapter01_Courtyard itself.");

            Scene donor = donorAlreadyOpen
                ? existingDonor
                : EditorSceneManager.OpenScene(DonorScenePath, OpenSceneMode.Additive);

            try
            {
                LinearRpgController template = FindDonorPlayer(donor);
                if (!template)
                    throw new InvalidOperationException($"Missing LinearRpgController in donor scene {DonorScenePath}.");

                GameObject playerRoot = template.gameObject;
                if (playerRoot.transform.parent)
                    playerRoot.transform.SetParent(null, true);

                GameObject skillsRoot = template.skills ? template.skills.transform.root.gameObject : null;
                GameObject rigRootObj = template.locomotion && template.locomotion.rigRoot
                    ? template.locomotion.rigRoot.root.gameObject
                    : null;
                GameObject wristRoot = template.wristMenu ? template.wristMenu.transform.root.gameObject : null;
                GameObject wornDeviceRoot = template.wristMenu && template.wristMenu.wornDevice
                    ? template.wristMenu.wornDevice.transform.root.gameObject
                    : null;
                GameObject watchMountRoot = template.wristMenu && template.wristMenu.playerWatchMount
                    ? template.wristMenu.playerWatchMount.transform.root.gameObject
                    : null;

                MoveRootToScene(playerRoot, targetScene);
                MoveRootToScene(skillsRoot, targetScene);
                MoveRootToScene(rigRootObj, targetScene);
                MoveRootToScene(wristRoot, targetScene);
                MoveRootToScene(wornDeviceRoot, targetScene);
                MoveRootToScene(watchMountRoot, targetScene);
                SceneManager.SetActiveScene(targetScene);

                EnsureWornWristDevice(template, targetScene);

                CleanupDonorCheckpoints(template, playerRoot, targetScene);

                var spawnGo = new GameObject("出生点");
                spawnGo.transform.SetParent(playerRoot.transform, false);
                spawnGo.transform.position = spawnFloorPos;
                var spawnNode = spawnGo.AddComponent<NavigationNode>();
                spawnNode.nodeId = "pico.spawn";

                if (template.locomotion && template.locomotion.rigRoot)
                    template.locomotion.rigRoot.position = spawnFloorPos;

                if (template.locomotion && template.locomotion.head &&
                    template.locomotion.head.TryGetComponent<Camera>(out var headCam) && headCam)
                {
                    headCam.clearFlags = CameraClearFlags.Skybox;
                }

                SilenceDevViews(template, playerRoot, skillsRoot, rigRootObj);

                template.playerDefinition = AssetDatabase.LoadAssetAtPath<RpgPlayerDefinition>(DefaultPlayerPath);
                template.autoLoad = autoLoad;
                template.saveFileName = saveFileName;
                template.roomControlsEncounter = false;

                if (template.locomotion)
                {
                    template.locomotion.useRayNavigation = true;
                    template.locomotion.floorLayers = ~(1 << 2);
                    template.locomotion.obstacleLayers = ~(1 << 2);
                }

                GetOrAddComponent<RpgDamageReceiver>(playerRoot);

                var enemyManager = GetOrAddComponent<EnemyManager>(playerRoot);
                enemyManager.catalog = AssetDatabase.LoadAssetAtPath<EnemyCatalog>(EnemyCatalogPath);

                RemoveForeignChapterFlows(playerRoot);

                var flow = GetOrAddComponent<ObjectiveChapterFlow>(playerRoot);
                flow.rpg = template;
                flow.explorationFootsteps = true;
                flow.worldNavigationMarks = true;

                var signalObjective = GetOrAddComponent<SignalChapterObjective>(playerRoot);
                flow.stages = new[]
                {
                    new ChapterObjectiveStage
                    {
                        stage = stage,
                        objectives = new ChapterObjective[] { signalObjective }
                    }
                };
                flow.finalCheckpoint = spawnNode;

                template.chapter = flow;
                template.ConfigureRoute(new[] { stage }, new[] { spawnNode });

                ChapterToolBelt belt = InstantiateToolBelt(template, playerRoot, spawnFloorPos, autoEnableBelt, out Transform fallBoundary);
                ChapterRationSupply rationSupply = InstallRationSupply(template, playerRoot, belt);
                ChapterPineInkSupply pineInkSupply = InstallPineInkSupply(template, playerRoot, belt, fallBoundary);
                ChapterStakeSupply stakeSupply = InstallStakeSupply(playerRoot, belt, fallBoundary);

                EditorSceneManager.MarkSceneDirty(targetScene);

                return new InstalledPlayerRig
                {
                    Player = template,
                    Belt = belt,
                    RationSupply = rationSupply,
                    PineInkSupply = pineInkSupply,
                    StakeSupply = stakeSupply,
                    SpawnNode = spawnNode
                };
            }
            finally
            {
                if (!donorAlreadyOpen && donor.IsValid() && donor.isLoaded)
                    EditorSceneManager.CloseScene(donor, true);
                if (targetScene.IsValid() && targetScene.isLoaded)
                    SceneManager.SetActiveScene(targetScene);
            }
        }

        public static void BindInteractablesToPlayer(Scene scene, InstalledPlayerRig installed)
        {
            if (!scene.IsValid() || !scene.isLoaded || installed == null || !installed.Player)
                return;

            Physics.SyncTransforms();

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (!root) continue;

                foreach (var interactable in root.GetComponentsInChildren<InteractableBase>(true))
                {
                    if (!interactable) continue;
                    interactable.defaultPlayer = installed.Player;
                    if (!interactable.registerWithHandPickup) continue;
                    interactable.nearReach = Mathf.Max(interactable.nearReach,
                        interactable is PlumbPendulumInteractable ? 0.40f : 0.32f);
                    EnsureClearPickupAnchor(interactable);
                }

                foreach (var scale in root.GetComponentsInChildren<LeverScaleBalanceController>(true))
                {
                    if (!scale) continue;
                    scale.rpg = installed.Player;
                }

                foreach (var reward in root.GetComponentsInChildren<SupplyRewardContainerInteractable>(true))
                {
                    if (!reward) continue;
                    reward.rationSupply = installed.RationSupply;
                    reward.pineInkSupply = installed.PineInkSupply;
                }

                Transform head = installed.Player.locomotion ? installed.Player.locomotion.head : null;
                Transform rigRoot = installed.Player.locomotion ? installed.Player.locomotion.rigRoot : null;

                foreach (var bridge in root.GetComponentsInChildren<LoreBookHandInputBridge>(true))
                {
                    if (!bridge) continue;
                    bridge.rpgController = installed.Player;
                    bridge.sealLab = installed.Player.handTracking;
                    bridge.headTransform = head;
                }

                foreach (var session in root.GetComponentsInChildren<LoreBookReadingSession>(true))
                {
                    if (!session) continue;
                    session.playerRootOverride = rigRoot;
                    session.headTransformOverride = head;
                    session.lecternTiltPivot = session.transform.parent;
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
        }

        static LinearRpgController FindDonorPlayer(Scene donor)
        {
            var players = new List<LinearRpgController>();
            foreach (var root in donor.GetRootGameObjects())
            {
                if (!root) continue;
                players.AddRange(root.GetComponentsInChildren<LinearRpgController>(true));
            }
            return players.FirstOrDefault(p => p && p.isActiveAndEnabled) ?? players.FirstOrDefault(p => p);
        }

        static void MoveRootToScene(GameObject root, Scene targetScene)
        {
            if (root && root.scene != targetScene)
                SceneManager.MoveGameObjectToScene(root, targetScene);
        }

        static void EnsureWornWristDevice(LinearRpgController player, Scene targetScene)
        {
            if (!player || !player.wristMenu)
                throw new InvalidOperationException("Installed player is missing WristMenuController.");

            WristMenuController wrist = player.wristMenu;
            wrist.gameObject.SetActive(true);
            wrist.enabled = true;

            if (!wrist.wornDevice)
            {
                ZhunwangPressButton existing = FindComponentInScene<ZhunwangPressButton>(targetScene);
                if (!existing)
                {
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ZhunwangPrefabPath);
                    if (!prefab)
                        throw new InvalidOperationException($"Missing Zhunwang_ButtonSplit prefab at {ZhunwangPrefabPath}.");
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, targetScene);
                    existing = instance ? instance.GetComponentInChildren<ZhunwangPressButton>(true) : null;
                }
                if (!existing)
                    throw new InvalidOperationException("Failed to resolve ZhunwangPressButton for WristMenuController.wornDevice.");
                wrist.wornDevice = existing;
            }

            ZhunwangPressButton worn = wrist.wornDevice;
            MoveRootToScene(worn.transform.root.gameObject, targetScene);
            worn.gameObject.SetActive(true);
            worn.enabled = true;
            worn.handInput = wrist;
            worn.playerHandInput = player;
            if (worn.display)
            {
                worn.display.gameObject.SetActive(true);
                worn.display.enabled = true;
            }
            if (PrefabUtility.IsPartOfPrefabInstance(worn))
                PrefabUtility.RecordPrefabInstancePropertyModifications(worn);

            if (wrist.playerWatchMount)
            {
                MoveRootToScene(wrist.playerWatchMount.transform.root.gameObject, targetScene);
                wrist.playerWatchMount.gameObject.SetActive(true);
                if (wrist.playerWatchMount.gaze && player.locomotion && player.locomotion.head)
                    wrist.playerWatchMount.gaze.viewer = player.locomotion.head;
            }
        }

        static T FindComponentInScene<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (!root) continue;
                T found = root.GetComponentInChildren<T>(true);
                if (found) return found;
            }
            return null;
        }

        static void CleanupDonorCheckpoints(LinearRpgController template, GameObject playerRoot, Scene targetScene)
        {
            var toDestroy = new HashSet<GameObject>();

            foreach (var node in template.checkpointNodes)
            {
                if (node && node.gameObject != playerRoot && node.gameObject.scene == targetScene)
                    toDestroy.Add(node.gameObject);
            }

            foreach (var node in playerRoot.GetComponentsInChildren<NavigationNode>(true))
            {
                if (node && node.gameObject != playerRoot)
                    toDestroy.Add(node.gameObject);
            }

            foreach (var tf in playerRoot.GetComponentsInChildren<Transform>(true))
            {
                if (tf && tf.gameObject != playerRoot &&
                    (tf.name.StartsWith("导航点", StringComparison.Ordinal) || tf.name == "出生点"))
                {
                    toDestroy.Add(tf.gameObject);
                }
            }

            foreach (var go in toDestroy)
            {
                if (go) Object.DestroyImmediate(go);
            }
        }

        static void SilenceDevViews(LinearRpgController template, GameObject playerRoot, GameObject skillsRoot, GameObject rigRootObj)
        {
            var sk = template.skills;
            if (sk)
            {
                sk.showDesktopControls = false;
                if (sk.view) sk.view.enabled = false;
                if (sk.TryGetComponent<SealLabView>(out var skLabView) && skLabView)
                    skLabView.enabled = false;
            }

            var lab = template.handTracking ? template.handTracking : (sk ? sk.lab : null);
            if (lab)
                lab.recordOnStart = false;

            foreach (var root in new[] { playerRoot, skillsRoot, rigRootObj })
            {
                if (!root) continue;
                foreach (var labView in root.GetComponentsInChildren<SealLabView>(true))
                {
                    if (labView) labView.enabled = false;
                }
            }
        }

        static void RemoveForeignChapterFlows(GameObject playerRoot)
        {
            foreach (var existingFlow in playerRoot.GetComponents<RpgChapterFlow>())
            {
                if (existingFlow && !(existingFlow is ObjectiveChapterFlow))
                    Object.DestroyImmediate(existingFlow);
            }
        }

        static ChapterToolBelt InstantiateToolBelt(
            LinearRpgController player,
            GameObject playerRoot,
            Vector3 spawnFloorPos,
            bool autoEnableBelt,
            out Transform fallBoundary)
        {
            GameObject beltPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ToolBeltPrefabPath);
            if (!beltPrefab)
                throw new InvalidOperationException($"Missing ChapterToolBelt prefab at {ToolBeltPrefabPath}.");

            var existingBelt = playerRoot.GetComponentInChildren<ChapterToolBelt>(true);
            GameObject beltGo = existingBelt
                ? existingBelt.gameObject
                : (GameObject)PrefabUtility.InstantiatePrefab(beltPrefab, player.transform);

            var belt = beltGo ? beltGo.GetComponent<ChapterToolBelt>() : null;
            if (!belt || !belt.interaction)
                throw new InvalidOperationException("ChapterToolBelt prefab is missing ChapterToolBelt or ToolBeltInteraction.");

            belt.gameObject.SetActive(true);
            belt.enabled = true;
            if (belt.interaction.belt)
                belt.interaction.belt.gameObject.SetActive(true);
            belt.interaction.player = player;
            belt.interaction.reach = Mathf.Max(belt.interaction.reach, 0.16f);
            belt.interaction.placementReach = Mathf.Max(belt.interaction.placementReach, 0.085f);
            belt.interaction.discardReach = Mathf.Max(belt.interaction.discardReach, GameItemBase.DefaultDiscardReach);

            if (belt.interaction.slots != null)
            {
                foreach (var slot in belt.interaction.slots)
                {
                    if (!slot) continue;
                    slot.gameObject.SetActive(true);
                    if (slot is ToolBeltSlot pocket && pocket.opening)
                        pocket.opening.gameObject.SetActive(true);
                    foreach (var col in slot.GetComponentsInChildren<Collider>(true))
                    {
                        if (col) col.isTrigger = true;
                    }
                }
            }

            Transform existingFall = playerRoot.transform.Find("工具带防坠边界");
            GameObject fallGo = existingFall ? existingFall.gameObject : new GameObject("工具带防坠边界");
            if (!existingFall) fallGo.transform.SetParent(playerRoot.transform, false);
            fallGo.transform.position = spawnFloorPos + Vector3.down * 12f;
            fallBoundary = fallGo.transform;

            var glyph = GetOrAddComponent<GlyphPenController>(playerRoot);
            if (!belt.pen || belt.pen.Kind != GameItemKind.GlyphPen || !belt.pen.grip || !belt.pen.insertionTip || !belt.pen.home)
                throw new InvalidOperationException("ChapterToolBelt prefab is missing playable MoGuiPen, home slot, grip, or insertionTip.");

            glyph.penRoot = belt.pen.transform;
            glyph.nib = belt.pen.insertionTip;
            glyph.holster = belt.pen.home.transform;
            belt.pen.worldFallBoundary = fallBoundary;
            foreach (var col in belt.pen.GetComponentsInChildren<Collider>(true))
            {
                if (col) col.enabled = true;
            }
            if (belt.interaction.items == null || Array.IndexOf(belt.interaction.items, belt.pen) < 0)
            {
                var updated = belt.interaction.items != null ? belt.interaction.items.ToList() : new List<GameItemBase>();
                updated.Add(belt.pen);
                belt.interaction.items = updated.ToArray();
            }

            if (PrefabUtility.IsPartOfPrefabInstance(belt))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(belt);
                PrefabUtility.RecordPrefabInstancePropertyModifications(belt.interaction);
                PrefabUtility.RecordPrefabInstancePropertyModifications(belt.pen);
                PrefabUtility.RecordPrefabInstancePropertyModifications(belt.pen.gameObject);
            }

            var autoEnable = GetOrAddComponent<ChapterToolBeltAutoEnable>(playerRoot);
            autoEnable.player = player;
            autoEnable.belt = belt;
            autoEnable.glyph = glyph;
            autoEnable.unlockStorageOnStart = autoEnableBelt;
            autoEnable.unlockWritingOnStart = autoEnableBelt;

            return belt;
        }

        static ChapterRationSupply InstallRationSupply(LinearRpgController player, GameObject playerRoot, ChapterToolBelt belt)
        {
            if (!player.locomotion || !player.locomotion.head)
                throw new InvalidOperationException("Installed player is missing locomotion.head for MouthConsumeZone.");

            var grab = GetOrAddComponent<TravelRationInteraction>(playerRoot);
            Transform head = player.locomotion.head;
            Transform existingPoint = head.Find("干粮口部判定");
            GameObject point = existingPoint ? existingPoint.gameObject : new GameObject("干粮口部判定");
            if (!existingPoint) point.transform.SetParent(head, false);
            point.transform.localPosition = grab.mouthOffset;

            var snap = GetOrAddComponent<SnapZone>(point);
            var snapSo = new SerializedObject(snap);
            snapSo.FindProperty("_requireNameMatch").boolValue = false;
            snapSo.FindProperty("_followZoneDuringSnap").boolValue = true;
            snapSo.FindProperty("_snapDuration").floatValue = 0.18f;
            snapSo.ApplyModifiedPropertiesWithoutUndo();

            var mouth = GetOrAddComponent<MouthConsumeZone>(point);
            mouth.haptics = player.GetComponent<HapticFeedbackService>();

            var audio = GetOrAddComponent<AudioSource>(point);
            audio.playOnAwake = false;
            audio.spatialBlend = 1f;

            grab.player = player;
            grab.sharedBelt = belt.interaction;
            grab.mouth = mouth;
            grab.enabled = true;
            grab.bagReach = Mathf.Max(grab.bagReach, 0.16f);
            grab.biscuitReach = Mathf.Max(grab.biscuitReach, 0.09f);
            grab.discardReach = Mathf.Max(grab.discardReach, GameItemBase.DefaultDiscardReach);

            ToolBeltSlot softPouch = FindBeltSlot(belt.interaction, "SoftPouch");
            GameObject pouchGo = AssetDatabase.LoadAssetAtPath<GameObject>(RationPouchPrefabPath);
            TravelRationPouch pouchPrefab = pouchGo ? pouchGo.GetComponent<TravelRationPouch>() : null;
            if (!pouchPrefab)
                throw new InvalidOperationException($"Missing TravelRationPouch prefab at {RationPouchPrefabPath}.");

            var supply = GetOrAddComponent<ChapterRationSupply>(playerRoot);
            supply.interaction = grab;
            supply.centralPocket = softPouch;
            supply.pouchPrefab = pouchPrefab;
            return supply;
        }

        static ChapterPineInkSupply InstallPineInkSupply(
            LinearRpgController player,
            GameObject playerRoot,
            ChapterToolBelt belt,
            Transform fallBoundary)
        {
            var supply = GetOrAddComponent<ChapterPineInkSupply>(playerRoot);
            supply.player = player;
            supply.belt = belt.interaction;
            supply.pocket = FindBeltSlot(belt.interaction, "FlatSleeve");
            GameObject inkPrefabGo = AssetDatabase.LoadAssetAtPath<GameObject>(PineInkPrefabPath);
            supply.prefab = inkPrefabGo ? inkPrefabGo.GetComponent<PineInkItem>() : null;
            supply.fallbackRecovery = AssetDatabase.LoadAssetAtPath<RestoreDuLiItemEffectSO>(PineInkRecoveryPath);
            supply.worldFallBoundary = fallBoundary;
            return supply;
        }

        static ChapterStakeSupply InstallStakeSupply(GameObject playerRoot, ChapterToolBelt belt, Transform fallBoundary)
        {
            var supply = GetOrAddComponent<ChapterStakeSupply>(playerRoot);
            supply.belt = belt.interaction;
            supply.pocket = FindBeltSlot(belt.interaction, "TallSleeve");

            GameObject stakePrefabGo = AssetDatabase.LoadAssetAtPath<GameObject>(StakePrefabPath);
            supply.prefab = stakePrefabGo ? stakePrefabGo.GetComponent<CooldownStake>() : null;
            supply.worldFallBoundary = fallBoundary;
            return supply;
        }

        static ToolBeltSlot FindBeltSlot(ToolBeltInteraction belt, string openingName)
        {
            var slot = belt && belt.slots != null
                ? belt.slots.OfType<ToolBeltSlot>().SingleOrDefault(s => s && s.opening && s.opening.name == openingName)
                : null;
            if (!slot)
                throw new InvalidOperationException($"ToolBeltInteraction is missing expected ToolBeltSlot opening '{openingName}'.");
            return slot;
        }

        static void EnsureClearPickupAnchor(InteractableBase interactable)
        {
            if (interactable is PlumbPendulumInteractable plumb && plumb.bobPoint)
            {
                plumb.interactionAnchor = plumb.bobPoint;
                return;
            }

            if (interactable is LeverScaleWeightInteractable weight)
            {
                Bounds weightBounds = ComputeCombinedBounds(weight.transform);
                if (weightBounds.size != Vector3.zero)
                {
                    Vector3 gripWorld = new Vector3(
                        weightBounds.center.x,
                        weightBounds.center.y + Mathf.Min(0.03f, weightBounds.extents.y * 0.35f),
                        weightBounds.center.z);
                    weight.interactionAnchor = EnsureHandleAnchor(weight.transform, gripWorld);
                    return;
                }
            }

            if (interactable is LeverScaleHangerInteractable hanger)
            {
                Bounds hangerBounds = ComputeCombinedBounds(hanger.transform);
                if (hangerBounds.size != Vector3.zero)
                {
                    hanger.interactionAnchor = EnsureHandleAnchor(hanger.transform, hangerBounds.center);
                    return;
                }
            }

            if (interactable is LootContainerInteractable container)
            {
                Transform host = container.movingPart ? container.movingPart : container.transform;
                Bounds bounds = ComputeCombinedBounds(host);
                Vector3 targetWorldPos = bounds.size != Vector3.zero
                    ? new Vector3(bounds.center.x, bounds.max.y + 0.08f, bounds.center.z)
                    : host.TransformPoint(new Vector3(0f, 0.08f, 0f));

                Transform handle = EnsureHandleAnchor(host, targetWorldPos);
                container.interactionAnchor = handle;
                return;
            }

            Transform currentAnchor = interactable.interactionAnchor ? interactable.interactionAnchor : interactable.transform;
            if (!IsAnchorOccluded(currentAnchor, interactable.transform))
                return;

            Bounds itemBounds = ComputeCombinedBounds(interactable.transform);
            Vector3 clearWorldPos = itemBounds.size != Vector3.zero
                ? new Vector3(itemBounds.center.x, itemBounds.max.y + 0.06f, itemBounds.center.z)
                : currentAnchor.position + Vector3.up * 0.08f;

            Transform handleAnchor = EnsureHandleAnchor(currentAnchor, clearWorldPos);
            interactable.interactionAnchor = handleAnchor;
        }

        static bool IsAnchorOccluded(Transform anchor, Transform fallbackHost)
        {
            if (!anchor) return false;
            Vector3 pos = anchor.position;
            Transform searchRoot = fallbackHost ? fallbackHost.root : anchor.root;
            foreach (var col in searchRoot.GetComponentsInChildren<Collider>(true))
            {
                if (!col || !col.enabled || col.isTrigger || col.transform.IsChildOf(anchor))
                    continue;
                if (!col.bounds.Contains(pos))
                    continue;
                if (Vector3.SqrMagnitude(col.ClosestPoint(pos) - pos) <= 0.0001f)
                    return true;
            }
            return false;
        }

        static Transform EnsureHandleAnchor(Transform parent, Vector3 worldPos)
        {
            Transform existing = parent.Find("PickupHandleAnchor");
            GameObject go = existing ? existing.gameObject : new GameObject("PickupHandleAnchor");
            if (!existing) go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            return go.transform;
        }

        static Bounds ComputeCombinedBounds(Transform target)
        {
            var bounds = new Bounds();
            bool hasBounds = false;

            foreach (var col in target.GetComponentsInChildren<Collider>(true))
            {
                if (!col || !col.enabled || col.isTrigger) continue;
                if (!hasBounds) { bounds = col.bounds; hasBounds = true; }
                else bounds.Encapsulate(col.bounds);
            }

            if (hasBounds) return bounds;

            foreach (var r in target.GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                if (!hasBounds) { bounds = r.bounds; hasBounds = true; }
                else bounds.Encapsulate(r.bounds);
            }

            return bounds;
        }

        static T GetOrAddComponent<T>(GameObject go) where T : Component =>
            go && go.TryGetComponent<T>(out var existing) && existing ? existing : go.AddComponent<T>();
    }
}
#endif
