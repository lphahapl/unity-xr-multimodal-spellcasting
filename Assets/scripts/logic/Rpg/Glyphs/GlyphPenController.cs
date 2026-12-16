using System;
using NarutoVR.SealCombat.Items;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.TimeScale;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>从工具带取笔、占用玩家输入并驱动两种画板。效果的可变状态只属于本次匹配。</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(LinearRpgController))]
    public sealed class GlyphPenController : MonoBehaviour, IHandPickupSource
    {
        [SerializeField, InspectorName("千钧食指控制试用")] bool qianjunIndexTest;
        [InspectorName("主动面板模板")] public GlyphTemplate[] activeTemplates = Array.Empty<GlyphTemplate>();
        [InspectorName("封印符 · 本章首领")] public TaiyiBossController sealBoss;
        [InspectorName("封印符 · 习得石碑")] public SealGlyphSteleInteractable sealStele;
        [InspectorName("千钧符 · 祭坛摹本流程节点（可选）")] public FlowNodeSO qianjunRubbingFlowNode;
        bool drawingSeal;
        GlyphTemplate firstDrawGuideTemplate;

        public readonly struct GlyphTeachingEntry
        {
            public readonly GlyphTemplate Template;
            public readonly bool Unlocked;
            public readonly string StatusText;
            public readonly string SourceText;
            public readonly string UsageText;

            public GlyphTeachingEntry(GlyphTemplate template, bool unlocked, string statusText, string sourceText, string usageText)
            {
                Template = template;
                Unlocked = unlocked;
                StatusText = statusText;
                SourceText = sourceText;
                UsageText = usageText;
            }
        }

        public GlyphTemplate GuidedTemplate => firstDrawGuideTemplate;

        /// <summary>在获得摹本后，为指定符形开启一次主动符板逐笔示范，首次画成后自动收起。</summary>
        public void ArmFirstDrawGuide(GlyphTemplate template)
        {
            if (template) firstDrawGuideTemplate = template;
        }

        public bool IsTemplateUnlocked(GlyphTemplate template, LinearRpgController explicitPlayer = null)
        {
            if (!template) return false;
            var owner = explicitPlayer ? explicitPlayer : player;
            if (template.effect is SealBossGlyphEffectDefinition)
            {
                if (!sealStele) return false;
                if (sealStele.IsLearned) return true;
                return owner && owner.IsReady && sealStele.completionFlowNode && owner.IsFlowDone(sealStele.completionFlowNode);
            }
            return true;
        }

        public GlyphTeachingEntry BuildTeachingEntry(GlyphTemplate template, LinearRpgController explicitPlayer = null)
        {
            var owner = explicitPlayer ? explicitPlayer : player;
            bool unlocked = IsTemplateUnlocked(template, owner);
            string status;
            string source = template ? template.teachingSource : null;
            string usage = template ? template.teachingUsageHint : null;

            if (template && template.effect is SealBossGlyphEffectDefinition)
            {
                status = unlocked ? "已习得" : "尚未寻得";
                if (string.IsNullOrWhiteSpace(source)) source = "谷底北洞石碑习得";
                if (string.IsNullOrWhiteSpace(usage))
                    usage = "须按「方框→中竖→上横→下横」四笔顺序画成；待太仪瘫痪 20 秒窗内成符，一击封印。";
            }
            else if (template && template.effect is QianjunEffectDefinition)
            {
                bool reviewed = qianjunRubbingFlowNode && owner && owner.IsReady && owner.IsFlowDone(qianjunRubbingFlowNode);
                status = reviewed ? "已掌握\n已温习" : "开局掌握";
                if (string.IsNullOrWhiteSpace(source)) source = "开局掌握 · 祭坛摹本温习";
                if (string.IsNullOrWhiteSpace(usage))
                    usage = "腰右取墨规笔凌空画出千钧符，停笔约一秒成符；持笔将笔尖对准压舱石或压匣镇石牵拉推移。";
            }
            else if (template && template.effect is PassageGlyphEffect)
            {
                status = "已掌握";
                if (string.IsNullOrWhiteSpace(source)) source = "断桥画符石案习得";
                if (string.IsNullOrWhiteSpace(usage))
                    usage = "先画门框、抬离两厘米补内横成符；松笔后右食指点选两岸铜榫，握拳架桥。";
            }
            else
            {
                status = unlocked ? "已掌握" : "尚未习得";
                if (string.IsNullOrWhiteSpace(source)) source = "墨规笔凌空成符";
                if (string.IsNullOrWhiteSpace(usage)) usage = "腰右取墨规笔，凌空写出符形，停笔约一秒自动成符。";
            }

            return new GlyphTeachingEntry(template, unlocked, status, source, usage);
        }

        public void CollectGlyphTeachingEntries(LinearRpgController explicitPlayer, bool includeUndiscovered, System.Collections.Generic.List<GlyphTeachingEntry> results)
        {
            if (results == null) return;
            results.Clear();
            if (activeTemplates == null || activeTemplates.Length == 0) return;

            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < activeTemplates.Length; i++)
            {
                var template = activeTemplates[i];
                if (!template || !seen.Add(template.SymbolKey)) continue;
                var entry = BuildTeachingEntry(template, explicitPlayer);
                if (!entry.Unlocked && !includeUndiscovered) continue;
                results.Add(entry);
            }
        }

        internal GlyphTemplate AvailableSeal()
        {
            if (!sealBoss || !sealBoss.isActiveAndEnabled || sealBoss.IsConcluded ||
                sealBoss.Phase == TaiyiBossPhase.Dormant || !sealStele || !player ||
                !player.IsFlowDone(sealStele.completionFlowNode) || activeTemplates == null)
                return null;
            foreach (var t in activeTemplates)
                if (t && t.effect is SealBossGlyphEffectDefinition) return t;
            return null;
        }

        [InspectorName("主动面板，可留空使用灰盒")] public GlyphBoard activeBoard;
        [InspectorName("笔杆根节点")] public Transform penRoot;
        [InspectorName("笔尖采样点，本地 +Z 朝前")] public Transform nib;
        [InspectorName("上腹笔套抓取点，可绑定角色骨骼")] public Transform holster;
        [InspectorName("笔套相对眼位（右、上、前）")] public Vector3 beltOffset = new(.13f, -.39f, .10f);
        [InspectorName("取笔距离（米）"), Min(.01f)] public float pickupRadius = .15f;
        [InspectorName("放下持笔手：低于头部（米）"), Min(.15f)] public float lowerBelowHead = .68f;
        [InspectorName("失追退出间隔（秒）"), Min(.15f)] public float trackingTimeout = 1.8f;
        [InspectorName("已牵引：收笔低于头部（米）"), Min(.15f)] public float tetherReleaseBelowHead = .78f;
        [InspectorName("已牵引：低手收笔保持（秒）"), Min(.05f)] public float tetherReleaseHold = .45f;
        [InspectorName("已牵引：完全丢手后收笔（秒）"), Min(.15f)] public float tetherTrackingTimeout = 6f;
        [InspectorName("主动板相对眼位（右、上、前）")] public Vector3 boardOffset = new(0, -.18f, .42f);
        [InspectorName("主动板停笔提交间隔（秒）"), Min(.1f)] public float idleSeconds = .9f;
        [Header("时间缩放 · 神意心境")]
        [InspectorName("画符时启用神意慢放")] public bool enableGlyphFocusTimeScale = true;
        [InspectorName("神意心境时间倍率"), Range(0.05f, 1f)] public float glyphFocusTimeScale = 0.1f;

        public bool IsHeld => claim != 0 || beltSession;
        public bool BlocksCombat => IsHeld || releasedFrame == Time.frameCount;
        internal bool CanYieldDrawingToDodge => player.locomotion.UsesEncounterModes && drawing && drawing.HasUnsubmittedInk &&
            effect == null && OwnsPen;
        public string Status { get; private set; } = "轻捏上腹右侧的墨规笔";
        LinearRpgController player;
        GlyphBoard drawing;
        GlyphBoard contactBoard;
        Vector3 previousRawTip;
        bool hasPreviousTip, readyFromFront, touchingSurface;
        GlyphStoryPanel story;
        GlyphTemplate matchedTemplate;
        bool AllowsEmptyHand => matchedTemplate && matchedTemplate.effect && matchedTemplate.effect.AllowsEmptyHand;
        GlyphEffectInstance effect;
        QianjunEffectDefinition.IndexControl indexControl;
        PlayerHandObservation indexObservation;
        string reportedIndexState;
        GlyphEffectContext context;
        Transform sleeve, actorRoot;
        Transform observedNib;
        GlyphNibDragVisual nibDrag;
        Material previewMaterial;
        long claim;
        ToolBeltInteraction carriedBelt;
        GameItemBase carriedPen;
        bool beltSession, heldInLeftHand, pendingPickup, waitingForLift;
        bool OwnsPen => claim != 0 ? player.Input.OwnsInteraction(this, claim) :
            beltSession && carriedBelt && carriedBelt.OwnsHeldItem(carriedPen);

        internal void BindBeltPen(ToolBeltInteraction belt, GameItemBase item)
        {
            if (!belt || !item || item.Kind != GameItemKind.GlyphPen || !item.grip || !item.insertionTip)
                throw new ArgumentException("工具带墨规笔须有有效握点与笔尖");
            Finish();
            if (carriedBelt && carriedBelt != belt) carriedBelt.DrivenByGlyph = false;
            carriedBelt = belt;
            carriedPen = item;
            penRoot = item.transform;
            nib = item.insertionTip;
            if (sleeve) sleeve.gameObject.SetActive(false);
            carriedBelt.DrivenByGlyph = isActiveAndEnabled;
        }
        bool pinchArmed;
        string pinchSource;
        double lastPinchAt = double.NegativeInfinity;
        int releasedFrame = -1;
        double lastTracked;
        double lowSince = double.NaN;
        Vector3 gripFromWrist;
        bool usingWrist;
        Quaternion bodyYaw = Quaternion.identity;
        bool glyphFocusTimeActive;

        void SyncGlyphFocusTimeScale()
        {
            bool shouldSlow = isActiveAndEnabled && enableGlyphFocusTimeScale && IsHeld &&
                drawing != null && drawing.IsOpen && !drawing.IsShowingSuccess && effect == null;
            if (shouldSlow == glyphFocusTimeActive)
                return;

            if (shouldSlow)
            {
                if (TimeManager.Instance is { } tm)
                {
                    tm.PushRequest(gameObject.scene, this, TimeScaleTargetMask.AllExceptPlayer,
                        TimeScaleCategory.GlyphFocus, glyphFocusTimeScale);
                    glyphFocusTimeActive = true;
                }
            }
            else
            {
                if (TimeManager.HasInstance)
                    TimeManager.Instance.CancelRequest(this);
                glyphFocusTimeActive = false;
            }
        }

        void OnEnable()
        {
            player = GetComponent<LinearRpgController>();
            player.GlyphPen = this;
            HandPickupQuery.Register(this);
            if (carriedBelt) carriedBelt.DrivenByGlyph = true;
            if (player.locomotion) player.locomotion.MovementStarting += OnMovementStarting;
        }

        bool CanTakeStandalone => isActiveAndEnabled && !carriedBelt && !IsHeld && player && player.CanAct &&
            penRoot && penRoot.gameObject.activeInHierarchy && !player.skills.effects.HasOccupiedHand &&
            (!player.locomotion.EncounterCombat || AvailableSeal()) && !player.locomotion.NavigationActive && !player.locomotion.EncounterSlideActive;

        public void CollectPickups(HandPickupQuery query)
        {
            if (query.Player == player && CanTakeStandalone)
                query.Offer(this, penRoot, penRoot.position, pickupRadius);
        }

        public bool TryPickup(Transform target, bool left, PlayerHandObservation hand)
        {
            if (target != penRoot || !CanTakeStandalone || !hand.gripPoseValid ||
                !player.Input.TryAcquireInteraction(this, out claim)) return false;
            heldInLeftHand = left;
            pendingPickup = true;
            lastTracked = hand.rightObserved;
            waitingForLift = hand.headPosition.y - hand.rightWrist.y >= lowerBelowHead;
            player.skills.InvalidateEarlierVoice();
            player.skills.effects.ResetPushInput();
            Status = "已取出墨规笔";
            return true;
        }

        void OnMovementStarting()
        {
            if (!AllowsEmptyHand && effect?.SurvivesLocomotion != true) Finish();
        }

        void EnsureTools()
        {
            if (actorRoot) return;
            actorRoot = new GameObject("墨规笔工具").transform;
            actorRoot.SetParent(transform, false);
            if (!penRoot)
            {
                penRoot = new GameObject("墨规笔").transform;
                penRoot.SetParent(actorRoot, false);
            }
            if (!nib)
            {
                Stick(penRoot, "玄铜笔杆", .009f, .115f, .025f, new Color(.39f,.23f,.1f));
                Stick(penRoot, "朱砂笔锋", .005f, .026f, .095f, new Color(.86f,.15f,.07f));
                nib = new GameObject("笔尖采样点").transform;
                nib.SetParent(penRoot, false);
                nib.localPosition = Vector3.forward * .108f;
            }
            if (!holster && !carriedBelt)
            {
                sleeve = new GameObject("上腹右侧笔套").transform;
                sleeve.SetParent(actorRoot, false);
                Stick(sleeve, "护锋套", .016f, .09f, .052f, new Color(.10f,.16f,.19f));
            }
        }

        void Stick(Transform parent, string label, float radius, float length, float center, Color color)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            obj.name = label;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = Vector3.forward * center;
            obj.transform.localRotation = Quaternion.Euler(90,0,0);
            obj.transform.localScale = new Vector3(radius * 2, length / 2, radius * 2);
            var col = obj.GetComponent<Collider>();
            col.enabled = false;
            Destroy(col);
            var renderer = obj.GetComponent<Renderer>();
            if (!previewMaterial)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                if (shader) previewMaterial = new Material(shader);
            }
            if (previewMaterial) renderer.sharedMaterial = previewMaterial;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor",color);
            block.SetColor("_Color",color);
            renderer.SetPropertyBlock(block);
        }

        // Called before wrist and locomotion arbitration; matching runs after movement.
        internal void Observe(PlayerHandObservation hand, double now)
        {
            indexObservation = hand;
            if (carriedBelt) carriedBelt.StepFromGlyph(hand, now);
            if (carriedBelt && carriedBelt.OwnsHeldItem(carriedPen))
                heldInLeftHand = carriedBelt.HeldInLeftHand;
            if (heldInLeftHand) hand = player.Input.LeftPickupHand;
            bool inCombat = player.locomotion.EncounterCombat;
            var seal = AvailableSeal();
            if (drawingSeal && !seal) { Finish(); return; }
            // An exploration stroke already in progress must still yield to the first combat dodge.
            if (seal && (!drawing || drawingSeal) && effect == null) inCombat = false;
            if (!isActiveAndEnabled || !player.CanAct || inCombat && !CanYieldDrawingToDodge)
            {
                Finish();
                return;
            }
            EnsureTools();
            Vector3 heading = Vector3.ProjectOnPlane(hand.headForward, Vector3.up);
            bool bodyTracked = PlayerHandObservation.Finite(hand.headPosition) &&
                PlayerHandObservation.Finite(hand.headForward) && hand.headForward.sqrMagnitude > .01f;
            if (bodyTracked && heading.sqrMagnitude > .01f) bodyYaw = Quaternion.LookRotation(heading);
            if (sleeve && bodyTracked)
                sleeve.SetPositionAndRotation(hand.headPosition + bodyYaw * beltOffset, bodyYaw * Quaternion.Euler(52,-12,0));
            var rest = holster ? holster : sleeve;
            bool startedBeltHold = false;
            if (carriedBelt && claim == 0)
            {
                if (!carriedBelt.OwnsHeldItem(carriedPen))
                {
                    if (!beltSession || !AllowsEmptyHand || carriedBelt.Held ||
                        !player.Input.TryAcquireInteraction(this, out claim)) { Finish(); return; }
                    beltSession = false;
                    // The chapter teaches the right index after the writing hand returns the pen.
                    heldInLeftHand = false;
                    hand = indexObservation;
                }
                else if (!beltSession)
                {
                    beltSession = startedBeltHold = true;
                    lastTracked = hand.rightObserved;
                    player.skills.effects.ResetPushInput();
                    Status = "已取出墨规笔";
                }
            }
            else if (!IsHeld) penRoot.SetPositionAndRotation(rest.position, rest.rotation);
            if (IsHeld && !OwnsPen) { Finish(); return; }
            bool tethered = effect?.IsTethered == true;
            bool wristTracked = PlayerHandObservation.Fresh(hand.rightValid,hand.rightObserved,now,player.handSampleMaxAge) &&
                PlayerHandObservation.Finite(hand.rightWrist);
            bool wristOnly = (tethered || (AllowsEmptyHand && effect != null)) && wristTracked && !hand.gripPoseValid;
            bool beltPoseTracked = !beltSession || !carriedBelt || !carriedBelt.HeldPosePaused;
            bool tracked = wristTracked && (hand.gripPoseValid || wristOnly) && beltPoseTracked;
            if (IsHeld && !AllowsEmptyHand && (tethered || !tracked) && now - lastTracked >= (tethered ? tetherTrackingTimeout : trackingTimeout))
            {
                Finish();
                return;
            }
            if (!tracked)
            {
                contactBoard = null;
                touchingSurface = false;
                pinchArmed = false;
                lowSince = double.NaN;
                if (tethered && bodyTracked && context.bodyTracked)
                {
                    // 手暂时被遮住，笔模型与牵引线起点一起跟随脚步平移。
                    context.hand += Vector3.ProjectOnPlane(hand.headPosition - context.body, Vector3.up);
                    if (!carriedBelt) penRoot.position = context.hand;
                }
                context.tracked = false;
                context.bodyTracked = bodyTracked;
                context.body = hand.headPosition;
                context.observed = now;
                context.rebaseHand = false;
                return;
            }
            if (!hand.pinchValid || hand.pinchSource != pinchSource || hand.rightObserved < lastPinchAt ||
                hand.rightObserved - lastPinchAt > player.handSampleMaxAge)
                pinchArmed = false;
            pinchSource = hand.pinchSource;
            lastPinchAt = hand.rightObserved;
            if (hand.PinchUp(.052f)) pinchArmed = true;
            bool pressed = pinchArmed && hand.PinchDown(.038f);
            if (pressed) pinchArmed = false;
            if (!IsHeld)
            {
                player.Input.Pickups.EvaluateDirectRight(hand, now);
                if (!IsHeld) return;
            }
            bool startedPickup = pendingPickup;
            pendingPickup = false;
            if (bodyTracked && hand.headPosition.y - hand.rightWrist.y < lowerBelowHead) waitingForLift = false;
            if (!waitingForLift && !carriedBelt && !AllowsEmptyHand && bodyTracked &&
                ShouldLowerPen(hand.headPosition.y - hand.rightWrist.y, hand.rightObserved, tethered))
            {
                Finish();
                return;
            }
            if (!bodyTracked) lowSince = double.NaN;
            lastTracked = hand.rightObserved;
            if (!wristOnly) gripFromWrist = hand.gripPosition - hand.rightWrist;
            Vector3 grip = wristOnly ? hand.rightWrist + gripFromWrist : hand.gripPosition;
            if (!carriedBelt) penRoot.SetPositionAndRotation(grip, wristOnly ? penRoot.rotation : hand.gripRotation);
            bool hasWristRay = hand.rayValid && PlayerHandObservation.Finite(hand.rayOrigin) &&
                PlayerHandObservation.Finite(hand.rayDirection) && hand.rayDirection.sqrMagnitude > .0001f;
            Vector3 glyphRayOrigin = hasWristRay
                ? hand.rayOrigin
                : (PlayerHandObservation.Finite(hand.rightWrist) ? hand.rightWrist : hand.rightTip);
            Vector3 glyphRayDir = hasWristRay ? hand.rayDirection.normalized : hand.rightIndexDirection;
            context = new GlyphEffectContext {
                owner = player.locomotion.rigRoot, pen = penRoot, holdingBeltPen = beltSession, tracked = true, hand = grip, tip = nib.position,
                bodyTracked = bodyTracked, rebaseHand = wristOnly != usingWrist,
                wrist = hand.rightWrist, gripRotation = wristOnly ? penRoot.rotation : hand.gripRotation,
                rightPointing = hand.rightPointing, rightOpen = hand.rightOpen, rightFist = hand.rightClosed,
                indexRayValid = hand.rightIndexRayValid || (hasWristRay && hand.rightPointing),
                indexRay = new Ray(glyphRayOrigin, glyphRayDir),
                // The tracked head translates with the player even inside a stationary XR origin.
                forward = nib.forward, body = hand.headPosition, observed = hand.rightObserved
            };
            usingWrist = wristOnly;

            if (effect != null) return;
            if (inCombat)
            {
                // Keep the draft while the right wrist is being evaluated for a combat push.
                contactBoard = null;
                touchingSurface = false;
                return;
            }
            SelectBoard(hand, startedPickup || pressed || startedBeltHold, seal);
            if (drawing)
            {
                ConstrainToBoard(nib.position);
                context.tip = nib.position;
            }
            else contactBoard = null;
            SyncGlyphFocusTimeScale();
        }

        bool ShouldLowerPen(float depth, double observed, bool tethered)
        {
            if (!tethered) return depth >= lowerBelowHead;
            if (depth < tetherReleaseBelowHead)
            {
                lowSince = double.NaN;
                return false;
            }
            if (double.IsNaN(lowSince) || observed < lastTracked || observed - lastTracked > player.handSampleMaxAge)
                lowSince = observed;
            return observed - lowSince >= tetherReleaseHold;
        }

        void SelectBoard(PlayerHandObservation hand, bool pressed, GlyphTemplate seal)
        {
            if ((story && !story.IsWaiting) || (drawing && !drawing.IsOpen))
            {
                drawing = null;
                story = null;
                matchedTemplate = null;
            }
            if (drawing && (drawing != activeBoard || drawing.PointCount > 0)) return;
            var nearby = seal ? null : GlyphStoryPanel.FindNear(nib.position, 1.1f);
            // After pressing a story board's button, the held nib starts back at the belt.
            if (!nearby) nearby = GlyphStoryPanel.FindNear(hand.headPosition, 1.5f);
            if (drawing && !nearby) return;
            if (drawing) drawing.Close();
            contactBoard = null; // 同一个板对象重新展开也需要新的一次正面接近。
            story = nearby;
            if (story)
            {
                drawing = story.board;
                Status = "照剧情画板给出的图样绘制";
            }
            else if (pressed && activeTemplates != null && activeTemplates.Length > 0)
            {
                if (!activeBoard)
                {
                    var panel = new GameObject("主动符板");
                    panel.transform.SetParent(actorRoot,false);
                    activeBoard = panel.AddComponent<GlyphBoard>();
                }
                activeBoard.transform.SetPositionAndRotation(hand.headPosition + bodyYaw * boardOffset,bodyYaw);
                activeBoard.idleSeconds = idleSeconds;
                drawingSeal = seal != null;
                var allowed = drawingSeal ? new[] { seal } :
                    Array.FindAll(activeTemplates, t => t && !(t.effect is SealBossGlyphEffectDefinition));
                if (allowed.Length == 0) { drawingSeal = false; return; }
                bool showGuide = drawingSeal;
                if (!drawingSeal && firstDrawGuideTemplate)
                {
                    int guideIdx = Array.FindIndex(allowed, t => t == firstDrawGuideTemplate ||
                        (t && string.Equals(t.SymbolKey, firstDrawGuideTemplate.SymbolKey, StringComparison.Ordinal)));
                    if (guideIdx >= 0)
                    {
                        if (guideIdx > 0)
                        {
                            var reordered = (GlyphTemplate[])allowed.Clone();
                            (reordered[0], reordered[guideIdx]) = (reordered[guideIdx], reordered[0]);
                            allowed = reordered;
                        }
                        showGuide = true;
                    }
                }
                activeBoard.Open(allowed, false, showGuide);
                drawing = activeBoard;
                Status = showGuide && !drawingSeal ? "已展开初次示范，照亮线画符，停笔后匹配" : "笔尖接触板面绘制，停笔后匹配";
            }
        }

        // 板面局部 -Z 面向书写者。用原始笔尖的轨迹确认它从正面进入矩形，
        // 接触后只修正笔模型的位置，原始手追握点和朝向始终保留。
        void ConstrainToBoard(Vector3 rawWorldTip)
        {
            if (drawing != contactBoard)
            {
                contactBoard = drawing;
                hasPreviousTip = readyFromFront = touchingSurface = false;
            }
            Vector3 local = drawing.transform.InverseTransformPoint(rawWorldTip);
            float contact = drawing.contactDistance;
            bool inside = drawing.ContainsSurface(local);
            if (!inside || local.z < -Mathf.Max(contact, drawing.releaseDistance))
                touchingSurface = false;

            if (!touchingSurface && inside && readyFromFront && hasPreviousTip)
            {
                // 低帧率下手部一帧跨过板面时，检测线段真正穿过平面的位置。
                float entryZ = local.z >= 0 ? 0 : -contact;
                if (previousRawTip.z < entryZ && local.z >= entryZ)
                {
                    float t = (entryZ - previousRawTip.z) / (local.z - previousRawTip.z);
                    touchingSurface = drawing.ContainsSurface(Vector3.Lerp(previousRawTip, local, t));
                }
                else if (previousRawTip.z < 0 && local.z >= -contact && local.z > previousRawTip.z &&
                         drawing.ContainsSurface(previousRawTip))
                    touchingSurface = true; // 初次观测已在正面容差内，继续向前轻触即可落笔。
            }
            if (!touchingSurface)
            {
                if (local.z < -contact || (!hasPreviousTip && inside && local.z < 0)) readyFromFront = true;
                else if (!inside || local.z >= 0) readyFromFront = false;
            }
#if UNITY_EDITOR
            drawing.contactLog.Observe(local.z, inside, touchingSurface, Time.realtimeSinceStartupAsDouble);
#endif
            if (touchingSurface)
            {
                var onPlane = drawing.transform.TransformPoint(new Vector3(local.x, local.y, 0));
                penRoot.position += onPlane - rawWorldTip;
            }
            previousRawTip = local;
            hasPreviousTip = true;
        }

        internal void Advance(double now)
        {
            try { AdvanceCore(now); }
            finally { SyncGlyphFocusTimeScale(); }
        }

        void AdvanceCore(double now)
        {
            AdvanceIndexControl(now);
            if (!IsHeld) return;
            if (!OwnsPen || !player.CanAct) { Finish(); return; }
            ObserveNibVisual(now);
            if (effect != null)
            {
                effect.Tick(context,Time.unscaledDeltaTime);
                Status = effect.Status;
                if (effect.IsComplete) Finish();
                return;
            }
            if (!drawing) return;
            if (drawingSeal && !AvailableSeal()) { Finish(); return; }
            if (!drawingSeal && player.locomotion.EncounterCombat && drawing.HasUnsubmittedInk)
            {
                // Suspend both ink and the idle-submit clock until exploration resumes.
                drawing.Sample(default, false, now);
                return;
            }
            if (story && story.IsResolving)
            {
                if (drawing.AdvanceStorySuccess(now))
                {
                    var resolved = story;
                    drawing = null;
                    story = null;
                    if (matchedTemplate) BeginEffect(matchedTemplate.effect, now);
                    resolved.Complete();
                }
                return;
            }
            drawing.Sample(context.tip,context.tracked,now,touchingSurface);
            if (!context.tracked || !drawing.TrySubmit(now,out var match)) return;
            if (!match) { Status = drawing.Status; return; }

            if (match.effect is SealBossGlyphEffectDefinition && (!drawingSeal || match != AvailableSeal()))
            {
                Finish();
                return;
            }
            matchedTemplate = match;
            if (firstDrawGuideTemplate && (match == firstDrawGuideTemplate ||
                string.Equals(match.SymbolKey, firstDrawGuideTemplate.SymbolKey, StringComparison.Ordinal)))
                firstDrawGuideTemplate = null;
            Status = "已识别：" + match.Title;
            if (story)
            {
                drawing.BeginStorySuccess(now, match);
                return;
            }
            var completedBoard = drawing;
            completedBoard.Close();
            drawing = null;
            BeginEffect(match.effect, now);
            match.RaiseCompleted(completedBoard);
        }

        void BeginEffect(GlyphEffectDefinition definition, double now)
        {
            if (qianjunIndexTest && definition is QianjunEffectDefinition qianjun)
            {
                CancelIndexControl();
                indexControl = qianjun.BeginIndexControl(context.owner, penRoot, now);
                Status = indexControl.Status(now);
                player.skills.TraceCast("qianjun_begin", Status, "glyph.qianjun", now);
                return;
            }
            if (definition is SealBossGlyphEffectDefinition seal)
                effect = seal.BeginForBoss(context, sealBoss);
            else if (definition) effect = definition.Begin(context);
        }

        void AdvanceIndexControl(double now)
        {
            if (indexControl == null) return;
            if (!player || !player.IsReady || player.Player == null || !player.Player.Alive || indexControl.Complete(now))
            {
                CancelIndexControl();
                if (!IsHeld) Status = "千钧符牵引结束";
                return;
            }
            bool hasRightHand = IsHeld ? heldInLeftHand : !player.Input.InteractionOwnsHand;
            bool allowed = hasRightHand && player.CanAct && !player.UiInputOwned && !player.Input.PassengerTransitActive &&
                !player.skills.effects.HasOccupiedHand && effect == null;
            indexControl.Observe(indexObservation, allowed, player.handSampleMaxAge, now);
            if (reportedIndexState != indexControl.AimState)
            {
                reportedIndexState = indexControl.AimState;
                player.skills.TraceCast("qianjun_ray", reportedIndexState + "；目标=" + indexControl.TargetName,
                    "glyph.qianjun", indexObservation.rightObserved);
            }
            if (!drawing && effect == null) Status = indexControl.Status(now);
        }

        internal void CancelIndexControl()
        {
            if (indexControl == null) return;
            indexControl.End();
            indexControl = null;
            reportedIndexState = null;
            if (player && player.skills) player.skills.TraceCast("qianjun_end", "镇石射线已结束", "glyph.qianjun");
        }

        void ObserveNibVisual(double now)
        {
            if (observedNib != nib)
            {
                if (nibDrag) nibDrag.ResetDrag();
                observedNib = nib;
                nibDrag = observedNib ? observedNib.GetComponentInParent<GlyphNibDragVisual>() : null;
            }
            if (!nibDrag) return;
            bool writing = touchingSurface && drawing && drawing.IsOpen && !drawing.IsShowingSuccess &&
                effect == null && (drawingSeal || !player.locomotion.EncounterCombat);
            nibDrag.Observe(drawing ? drawing.transform : null, context.tip, context.tracked, writing, now);
        }

        void FixedUpdate()
        {
            if (!player || !player.CanAct) return;
            indexControl?.FixedTick(Time.realtimeSinceStartupAsDouble, Time.fixedDeltaTime);
            if (IsHeld && OwnsPen) effect?.FixedTick(Time.fixedDeltaTime);
        }

        public void Finish()
        {
            SyncGlyphFocusTimeScale();
            if (!IsHeld) return;
            if (nibDrag) nibDrag.ResetDrag();
            var held = claim;
            claim = 0;
            beltSession = false;
            drawingSeal = false;
            heldInLeftHand = pendingPickup = waitingForLift = false;
            releasedFrame = Time.frameCount;
            pinchArmed = false;
            lowSince = double.NaN;
            usingWrist = false;
            context = default;
            contactBoard = null;
            touchingSurface = false;
            var oldEffect = effect;
            effect = null;
            try
            {
                oldEffect?.End();
                if (story && story.IsWaiting) story.ResetDrawing();
                else if (drawing) drawing.Close();
            }
            finally
            {
                story = null;
                matchedTemplate = null;
                drawing = null;
                SyncGlyphFocusTimeScale();
                if (player)
                {
                    player.Input.ReleaseInteraction(this, held);
                    if (player.skills)
                    {
                        player.skills.InvalidateEarlierVoice();
                        if (player.skills.effects) player.skills.effects.ResetPushInput();
                    }
                }
                var rest = holster ? holster : sleeve;
                if (!carriedBelt && penRoot && rest) penRoot.SetPositionAndRotation(rest.position, rest.rotation);
                Status = "轻捏上腹右侧的墨规笔";
            }
        }

        void OnApplicationFocus(bool focused) { if (!focused) { pinchArmed = false; Finish(); } }
        void OnDisable()
        {
            HandPickupQuery.Unregister(this);
            CancelIndexControl();
            Finish();
            SyncGlyphFocusTimeScale();
            pinchArmed = false;
            if (carriedBelt) carriedBelt.DrivenByGlyph = false;
            if (player && player.locomotion) player.locomotion.MovementStarting -= OnMovementStarting;
            if (player && player.GlyphPen == this) player.GlyphPen = null;
        }
        void OnDestroy()
        {
            if (actorRoot) Destroy(actorRoot.gameObject);
            if (previewMaterial) Destroy(previewMaterial);
        }
    }
}
