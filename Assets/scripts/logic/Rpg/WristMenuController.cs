using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.XR;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>Local UI orchestrator. The RPG calls Tick before locomotion/effects/matching.</summary>
    [DisallowMultipleComponent]
    public sealed class WristMenuController : MonoBehaviour
    {
        /// <summary>可选教学内容目录，只影响配方分组和显示文案。</summary>
        public TeachingCatalog teachingCatalog;
        /// <summary>训练界面可展示尚未了解的条目；仅改变可见性，不授予任何施法许可。</summary>
        public bool showUndiscoveredEntries;
        [Header("一、界面与输入配置")]
        [InspectorName("腕饰与面板表现")] public WristMenuView view;
        [InspectorName("输入阈值")] public WristMenuSettings settings = new();
        [Header("二、每类面板的关闭方式")]
        [InspectorName("结印教学卡")] public WristPanelPolicy sealPolicy = new();
        [InspectorName("画符教学卡")] public WristPanelPolicy glyphPolicy = new();
        [InspectorName("咒语速查卡")] public WristPanelPolicy voicePolicy = new();
        [InspectorName("术法状态卡")] public WristPanelPolicy skillStatusPolicy = new();
        [Header("三、世界空间布局")]
        [InspectorName("入口相对手腕偏移（米）")] public Vector3 launcherOffset = new(.08f,.07f,.05f);
        [InspectorName("教学卡距头部（米）"), Range(.4f,1.2f)] public float panelDistance = .65f;
        [InspectorName("教学卡低于头部（米）"), Range(0,.4f)] public float panelLower = .12f;

        [Header("准望匣佩戴与读数")]
        [InspectorName("左腕准望匣")] public ZhunwangPressButton wornDevice;
        [Tooltip("玩家手模安装器绑定的左腕挂点。留空时沿用原佩戴定位。")]
        public WatchMount playerWatchMount;
        Vector3 deviceWorldScale;
        bool WatchAwake => !playerWatchMount || !playerWatchMount.gaze ||
            !playerWatchMount.gaze.isActiveAndEnabled || playerWatchMount.gaze.AwakeForInteraction;
        [InspectorName("腕骨至匣原点（米）")] public Vector3 deviceOffset = new(-.003f,-.020f,-.052f);
        [InspectorName("匣体佩戴角度")] public Vector3 deviceEuler;
        bool deviceToggle, waitForWithdrawal, recoveryFailed;
        GameObject defeatBanner;
        UnityEngine.UI.Text defeatBody;
        AudioSource defeatSpeaker;
        AudioClip defeatClip;
        bool wasDeadBannerShown;
        bool TogglePressed => wornDevice ? deviceToggle : tap.Toggle;
        public WristMenuState State { get; } = new();
        public event Action<bool> WristTapConfirmed;
        public bool OwnsInput => isActiveAndEnabled && view && State.OwnsInput;
        public bool PanelOpen { get; private set; }
        public WristPanelKind PanelKind { get; private set; }
        public int Page { get; private set; }
        public bool FollowPlayer { get; private set; }
        const string RightHandStatusKey = "NarutoVR.SkillStatus.RightHandEnabled";
        public bool RightHandStatusEnabled { get; private set; } = true;
        public bool RightHandStatusVisible => view && view.RightHandStatusVisible;
        double readPoseSince = -1, lastReadSample = -1, nextGlanceRefresh;
        bool dragging, dragPaused, dragPinchLost;
        double dragLastGood, dragLastPinch;
        string dragRaySource,dragPinchSource,lastRayCommand;
        public string DragStatus {get;private set;}="未拖动";
        Vector3 dragOffset;
        float dragDistance;
        Pose localPanelPose;
        public int ClickCount { get; private set; }
        public string LastAction { get; private set; } = "等待腕部入口";
        public bool PointerVisible { get; private set; }
        string pointerHit, pointerGate;
        bool pointerRightFresh;
        // 正式首章隐藏调试面板；只有诊断界面读取时才格式化手帧和捏合距离。
        public string PointerStatus => pointerGate == null ? "等待输入" :
            $"射线来源={input.raySource??"无"}；捏合来源={input.pinchSource??"无"}；锁定目标={ray.Target??"无"}；上次确认={lastRayCommand??"无"}；拖动={DragStatus}\n" +
            $"射线显示={PointerVisible}，右手新鲜={pointerRightFresh}，外部门控={pointerGate}，UI可交互={State.CanInteract}，点按已确认={TogglePressed}\n" +
            $"范围={settings.rayDistance:0.0}米，命中={pointerHit??"无"}；轻捏={PinchStatus(input)}";
        public string OwnershipReason { get; private set; } = "未操作腕部界面";
        public string DebugDetails => $"腕部入口={State.LauncherOpen}，UI占用={OwnsInput}（{OwnershipReason}），唤起={State.OpenProgress:P0}\n" +
            $"子面板={(PanelOpen ? Title(PanelKind) : "无")}，页码={Page+1}，指针={pointer.Hover ?? ray.Target ?? "无"}，确认次数={ClickCount}\n" +
            $"{WristContactDebug()}；轻捏={PinchStatus(input)}\n{ray.Status}\n{PointerStatus}\n{State.Status}；{LastAction}";
        readonly WristPointerState pointer = new();
        readonly WristTapSwitch tap = new();
        readonly WristRayPinchState ray = new();
        bool confirmedRayPress;
        double preparedAt = -1;
        double lastWornPoseAt = double.NegativeInfinity;
        PlayerHandObservation input;
        /// <summary>Value copy of the latest consumed input. Reading never advances or mutates interaction.</summary>
        public PlayerHandObservation LatestInput => input;
        Pose panelPose;
        LinearRpgController owner;
        string source;
        bool shown, pinched, frameEstablished;
        Vector3 rigPosition;
        Quaternion rigRotation;
        double nextContent;
        string lastBody, lastFooter;
        readonly WristTeachingLibrary teaching = new();
        WristTeachingLesson shownLesson;
        int shownStep, shownRevision;
        readonly List<GlyphPenController.GlyphTeachingEntry> glyphEntries = new();
        GlyphTemplate forcedGlyphTemplate;
        GlyphTemplate shownGlyph;
        bool shownGlyphUnlocked;
        string shownGlyphStatus;
        int launcherRevision = -1;
        LinearRpgController launcherOwner;
        string launcherProgress;
        readonly List<XRInputSubsystem> originSources = new();
        readonly List<XRInputSubsystem> foundSources = new();
        readonly RaycastHit[] occlusionHits = new RaycastHit[32];
        double nextOriginScan;

        public WristPanelPolicy Policy(WristPanelKind kind) => kind switch
        {
            WristPanelKind.Seal => sealPolicy,
            WristPanelKind.Glyph => glyphPolicy,
            WristPanelKind.SkillStatus => skillStatusPolicy,
            _ => voicePolicy
        };

        void OnEnable() => RightHandStatusEnabled = PlayerPrefs.GetInt(RightHandStatusKey, 1) != 0;

        string WristContactDebug()
        {
            if (!wornDevice) return $"点腕={tap.Status} 距离={tap.Distance*100:0.0}厘米";
            if (!wornDevice.gameObject.activeInHierarchy) return "准望匣未定位";
            if (!input.rightValid || input.tipUnavailable) return "朱砂扣等待右食指追踪";
            float distance = Vector3.Distance(input.rightTip, wornDevice.RestSurface);
            return $"朱砂扣={(waitForWithdrawal ? "等待退指" : "待按")}，指尖距扣面中心 {distance*1000:0} 毫米";
        }

        string PinchStatus(PlayerHandObservation f)
        {
            if(!f.pinchValid)return "无数据";
            if(f.systemPinch)return f.pinchTransition?"中间态":f.systemPressed?"系统按下":"系统松开";
            return $"{f.pinchDistance*1000:0}毫米";
        }

        Vector3 DecorationCenter(PlayerHandObservation f) => f.leftWrist+f.leftRotation*settings.decorationOffset;
        // Observe approach even during navigation/proximity protection. Only a confirmed tap
        // may override those guards; raising or pointing toward the wrist owns no gameplay input.
        public bool PrepareWristTap(PlayerHandObservation sample,bool hardBlocked,double now)
        {
            preparedAt=now;
            deviceToggle=false;
            if (wornDevice)
            {
                bool tracked = sample.mountValid && PlayerHandObservation.Fresh(sample.leftValid,sample.leftObserved,now,settings.maxAge);
                if (playerWatchMount)
                {
                    var mount = playerWatchMount.transform;
                    var device = wornDevice.transform;
                    if (deviceWorldScale == Vector3.zero) deviceWorldScale = device.lossyScale;
                    if (device.parent != mount)
                    {
                        device.SetParent(mount, false);
                        device.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    }
                    var scale = mount.lossyScale;
                    if (scale.x > .0001f && scale.y > .0001f && scale.z > .0001f)
                        device.localScale = new Vector3(deviceWorldScale.x / scale.x, deviceWorldScale.y / scale.y, deviceWorldScale.z / scale.z);
                    var gaze = playerWatchMount.gaze;
                    if (gaze && gaze.isActiveAndEnabled)
                    {
                        gaze.externallySampled = true;
                        if (wornDevice.display && wornDevice.display.vitalsAnchor)
                        {
                            gaze.face = wornDevice.display.vitalsAnchor;
                            gaze.localFaceNormal = Vector3.back; // World-space UI front
                        }
                        gaze.Sample(gaze.viewer, tracked, now);
                    }
                }
                else if (tracked)
                    wornDevice.transform.SetPositionAndRotation(sample.leftWrist + sample.mountRotation * deviceOffset,
                        sample.mountRotation * Quaternion.Euler(deviceEuler));
                if (tracked) lastWornPoseAt = sample.leftObserved;
                // Brief hand overlap must not disable the child snap zone mid-insertion.
                // The physical button below still requires a current tracked sample.
                bool visible = PlayerHandObservation.Fresh(true, lastWornPoseAt, now, settings.maxAge);
                if (wornDevice.gameObject.activeSelf != visible) wornDevice.gameObject.SetActive(visible);
                bool right = !sample.tipUnavailable && PlayerHandObservation.Finite(sample.rightTip) &&
                    PlayerHandObservation.Fresh(sample.rightValid,sample.rightObserved,now,settings.maxAge) &&
                    Math.Abs(sample.leftObserved-sample.rightObserved)<=.08;
                if (!tracked || !WatchAwake || !right || hardBlocked || dragging || sample.leftWrist.y < sample.headPosition.y-settings.raiseBelowHead)
                {
                    wornDevice.ResetContact();
                    return false;
                }
                if (waitForWithdrawal)
                {
                    if (Vector3.Distance(wornDevice.RestSurface, sample.rightTip) < wornDevice.touchRadius+.012f)
                    {
                        if (wornDevice.IsPressed) wornDevice.Sample(sample.rightTip);
                        return false;
                    }
                    wornDevice.ResetContact();
                    waitForWithdrawal=false;
                }
                bool before=wornDevice.IsPressed;
                wornDevice.Sample(sample.rightTip);
                deviceToggle=!before && wornDevice.IsPressed;
                if (deviceToggle) waitForWithdrawal=true;
                return deviceToggle;
            }
            if(dragging || settings.activation!=WristMenuActivation.TapWrist) { tap.Reset(); return false; }
            tap.Step(sample,DecorationCenter(sample),hardBlocked,now,settings);
            return tap.Toggle;
        }

        public void Tick(PlayerHandObservation sample, LinearRpgController controller, bool busy, double now,string gameplayBlockReason=null)
        {
            if (!isActiveAndEnabled || !view || controller == null) return;
            // A visible wrist joint alone cannot place the device if its finger-base joints are lost.
            if (wornDevice && !sample.mountValid) sample.leftValid=false;
            owner = controller; input = sample;
            if (PanelOpen && PanelKind == WristPanelKind.SkillStatus && !controller.CanAct)
                ClosePanel();
            if (now >= nextOriginScan)
            {
                nextOriginScan = now+1;
                foundSources.Clear(); SubsystemManager.GetSubsystems(foundSources);
                foreach (var subsystem in foundSources)
                    if (!originSources.Contains(subsystem)) { subsystem.trackingOriginUpdated += OnOriginChanged; originSources.Add(subsystem); }
            }
            var rig = controller.locomotion.rigRoot;
            if ((source != null && sample.source != null && source != sample.source) || (frameEstablished && rig &&
                (Vector3.Distance(rigPosition,rig.position) > .15f || Quaternion.Angle(rigRotation,rig.rotation) > 15))) ResetForWorldChange();
            if(sample.source!=null)source=sample.source;
            if (rig) { rigPosition = rig.position; rigRotation = rig.rotation; frameEstablished = true; }
            view.EnsureBuilt();
            bool left = PlayerHandObservation.Fresh(sample.leftValid,sample.leftObserved,now,settings.maxAge);
            bool right = PlayerHandObservation.Fresh(sample.rightValid,sample.rightObserved,now,settings.maxAge);
            view.SetDecoration(new Pose(DecorationCenter(sample),sample.leftRotation),left && !wornDevice);
            if(preparedAt!=now) PrepareWristTap(sample,busy,now);
            preparedAt=-1;
            if (PanelOpen && PanelKind == WristPanelKind.SkillStatus && !controller.CanAct)
                ClosePanel();
            var currentPlayer = controller.PlayerView;
            UpdateDefeatBanner(currentPlayer, sample);
            if (wornDevice)
            {
                var player=currentPlayer;
                if (player!=null && player.Alive) recoveryFailed=false;
                if (wornDevice.display) wornDevice.display.Present(player,left && sample.mountValid && WatchAwake,recoveryFailed);
                if (player!=null && !player.Alive)
                {
                    HideGlance();
                    if (State.LauncherOpen || PanelOpen) ResetForWorldChange();
                    PointerVisible=false; pointerGate=null;
                    view.SetPointer(default,default,false,false);
                    if (!busy && deviceToggle)
                    {
                        recoveryFailed=!controller.RestoreCheckpoint();
                        LastAction=controller.Status;
                        waitForWithdrawal=true;
                    }
                    return;
                }
            }
            if(right && sample.PinchDown(settings.pinchClose))pinched=true;
            else if(right && sample.PinchUp(settings.pinchOpen) || !dragging && (!right || !sample.pinchValid))pinched=false;

            string hit = null; bool near = false; float depth = 0; Vector3 point = default;
            // Never click launcher through a tracking loss, or on the frame the wrist is lowered.
            bool lowered = left && sample.leftWrist.y < sample.headPosition.y-settings.lowerBelowHead;
            bool launcherClickable = left && !lowered && State.LauncherOpen && WatchAwake;
            bool hasMount = !wornDevice || left;
            bool hasUi = hasMount || PanelOpen;
            if (right && (launcherClickable || PanelOpen) && !busy && !dragging)
                FindTarget(sample,launcherClickable,lowered,out hit,out near,out depth,out point);
            if(PanelOpen && FollowPlayer && rig && !dragging)
                panelPose=Facing(rig.TransformPoint(localPanelPose.position),sample.headPosition);
            bool hadDrag=dragging;
            if(dragging) UpdateDrag(sample,right,busy,now);
            string rayCommand=null;
            if(busy || !hasUi || tap.Approaching || near || hadDrag) ray.Reset();
            else rayCommand=ray.Step(hit,point,sample,now,settings);
            if(rayCommand!=null && !RayTargetAvailable(rayCommand,sample,launcherClickable,lowered,ray.Point))
            { rayCommand=null; ray.ClearTarget(); }
            if(!ray.Pressed) confirmedRayPress=false;
            if(rayCommand!=null) confirmedRayPress=true;
            // Evaluate the near press before ownership, so a command claims its actual press
            // frame without claiming the preceding hover. Execute commands only after arbitration.
            string pokeCommand=null;
            bool pressingWrist = tap.Approaching && (!launcherClickable || tap.Distance <= settings.tapRadius);
            if(hadDrag || !right || busy || pressingWrist || !near || hit==null) pointer.Reset();
            else pokeCommand=pointer.Step(hit,true,depth,pinched,sample.PinchUp(settings.pinchOpen),sample.rightObserved,settings.maxGap);
            bool pointerOwns=pointer.Captured || confirmedRayPress || dragging;
            bool wasOpen = State.LauncherOpen;
            State.Tick(sample,busy,pointerOwns,now,settings,TogglePressed);
            if (TogglePressed && left && State.CanInteract && !State.LeftLow && wasOpen != State.LauncherOpen && WristTapConfirmed != null)
                foreach (Action<bool> listener in WristTapConfirmed.GetInvocationList())
                    try { listener(State.LauncherOpen); } catch (Exception e) { Debug.LogWarning("点腕反馈监听失败：" + e.Message, this); }
            if (State.LauncherOpen && hasMount)
            {
                Vector3 f = Horizontal(sample.headForward);
                Vector3 position = wornDevice && wornDevice.display && wornDevice.display.menuAnchor
                    ? wornDevice.display.menuAnchor.position + Vector3.up * .038f
                    : sample.leftWrist + Quaternion.LookRotation(f)*launcherOffset;
                view.ShowLauncher(Facing(position,sample.headPosition));
                RefreshLauncherReadout();
                if(!shown) { shown = true; }
            }
            if ((!State.LauncherOpen || !hasMount) && shown) { view.HideLauncher(); shown = false; if (!State.LauncherOpen) view.PlayCue(false); }
            if (PanelOpen && State.LeftLow && Policy(PanelKind).closeWithWrist) ClosePanel();
            // 抬腕开启提示仅在电脑调试界面展示，普通手部动作不弹出世界提示。
            view.SetWristActivationHint(Pose.identity,"",0,false);
            if(State.CanInteract && pokeCommand!=null && pokeCommand!="drag")Execute(pokeCommand);
            if(State.CanInteract && !tap.Approaching && rayCommand!=null && !dragging){lastRayCommand=rayCommand;Execute(rayCommand);}
            OwnershipReason = State.OwnsInput
                ? dragging ? "教学卡拖动中" : confirmedRayPress ? "教学卡捏合已确认" : pokeCommand!=null ? "界面按钮按压已确认" :
                  State.LauncherOpen ? "腕部主入口已打开" : "已确认的界面操作结束，正在交回输入"
                : tap.Approaching ? "靠近腕饰，尚未确认（不占输入）" : hit!=null || ray.Target!=null ? "仅悬停高亮（不占输入）" :
                  PanelOpen ? "教学卡闲置（不占输入）" : "未操作腕部界面";
            if(PanelOpen) view.SetPanelPose(panelPose);
            bool capturedHover=ray.Target!=null && sample.pinchValid && !sample.PinchUp(settings.pinchOpen) && !dragging;
            view.SetHover(near ? pointer.Hover : capturedHover?ray.Target:hit ?? ray.Target, (near ? pointer.Pressed : ray.Pressed) ? 1 : .35f);
            bool uiAvailable=State.LauncherOpen || PanelOpen;
            PointerVisible=right && hasUi && sample.rayValid && State.CanInteract && !tap.Approaching && uiAvailable && !sample.rightClosed;
            Vector3 pointerOrigin=PlayerHandObservation.Finite(sample.rayOrigin) ? sample.rayOrigin : sample.rightWrist;
            Vector3 displayPoint=dragging && !dragPaused ? pointerOrigin+sample.rayDirection.normalized*dragDistance : capturedHover ? ray.Point : hit!=null ? point : ray.Target!=null ? ray.Point : pointerOrigin+sample.rayDirection*settings.rayDistance;
            // Visible search ray is feedback only and always originates from the wrist (never index tip).
            view.SetPointer(near ? point : pointerOrigin,displayPoint,PointerVisible || (near && State.CanInteract),pointer.Pressed || ray.Pressed);
            pointerHit=hit;
            pointerRightFresh=right;
            pointerGate=gameplayBlockReason??(busy?"其他操作占用":"无");
            if (wasOpen && !State.LauncherOpen) pointer.Reset();
            if (PanelOpen && now >= nextContent)
            {
                nextContent = now + .15;
                if (!FollowPlayer && !dragging && PlayerHandObservation.Finite(sample.headPosition))
                {
                    Vector3 delta = panelPose.position - sample.headPosition;
                    delta.y = 0f;
                    if (delta.sqrMagnitude > 6.25f) ClosePanel(); // Auto-dismiss if player walks >2.5m away.
                }
                if (PanelOpen) RefreshPanel(false);
            }
            UpdateGlance(sample, right, busy, now);
        }

        void UpdateGlance(PlayerHandObservation hand, bool rightFresh, bool busy, double now)
        {
            // A held spell may prevent clicking the wrist case. The read-only glance uses no click.
            bool holdsSpell = owner.skills && owner.skills.effects && owner.skills.effects.HasOccupiedHand;
            if (!RightHandStatusEnabled || State.LauncherOpen || PanelOpen || OwnsInput || !owner.CanAct ||
                !rightFresh || !hand.rightPalmValid || owner.Input.InteractionOwnsHand ||
                (busy && !holdsSpell) || owner.locomotion.NavigationActive || owner.locomotion.EncounterSlideActive ||
                owner.locomotion.SealProtectionActive || SealHandsTogether(hand, now) || !InReadingPose(hand))
            {
                HideGlance();
                return;
            }

            if (lastReadSample < 0 || hand.rightObserved < lastReadSample ||
                hand.rightObserved - lastReadSample > settings.maxGap)
            {
                HideGlance();
                readPoseSince = hand.rightObserved;
            }
            lastReadSample = hand.rightObserved;
            if (lastReadSample - readPoseSince < .18) return;

            Vector3 toEye = (hand.headPosition - hand.rightWrist).sqrMagnitude > .0001f
                ? (hand.headPosition - hand.rightWrist).normalized : -Vector3.forward;
            Vector3 palmOut = Vector3.Dot(hand.rightPalmNormal, toEye) > .15f ? hand.rightPalmNormal.normalized : toEye;
            float tipLift = !hand.tipUnavailable && PlayerHandObservation.Finite(hand.rightTip)
                ? Mathf.Clamp(hand.rightTip.y - hand.rightWrist.y, 0f, .16f) : .10f;
            Vector3 position = hand.rightWrist + Vector3.up * Mathf.Max(.135f, tipLift * .65f + .065f) + palmOut * .095f;
            bool refresh = now >= nextGlanceRefresh;
            if (refresh) nextGlanceRefresh = now + .10;
            view.ShowRightHandStatus(Facing(position, hand.headPosition), owner, refresh);
        }

        bool SealHandsTogether(PlayerHandObservation hand, double now) =>
            PlayerHandObservation.Fresh(hand.leftValid, hand.leftObserved, now, settings.maxAge) &&
            Vector3.Distance(hand.leftWrist, hand.rightWrist) < owner.locomotion.gestures.sealEnterDistance;

        bool InReadingPose(PlayerHandObservation hand)
        {
            Vector3 toHand = hand.rightWrist - hand.headPosition;
            if (!PlayerHandObservation.Finite(toHand) || !PlayerHandObservation.Finite(hand.rightPalmNormal) ||
                !PlayerHandObservation.Finite(hand.headForward) || hand.headForward.sqrMagnitude < .5f ||
                toHand.y < -.32f || toHand.y > .16f || toHand.sqrMagnitude < .04f || toHand.sqrMagnitude > .49f)
                return false;
            Vector3 direction = toHand.normalized;
            // Slightly wider release angles keep the readout steady while the eyes scan across its rows.
            bool open = RightHandStatusVisible;
            return Vector3.Dot(hand.headForward.normalized, direction) >= (open ? .77f : .848f) &&
                   Vector3.Dot(hand.rightPalmNormal, -direction) >= (open ? .47f : .60f);
        }

        void HideGlance()
        {
            readPoseSince = lastReadSample = -1;
            nextGlanceRefresh = 0;
            if (view) view.HideRightHandStatus();
        }

        static bool IsLauncherTarget(string id) => id is "seal" or "glyph" or "voice" or "status" or "settings" or "pause";

        bool RayTargetAvailable(string id,PlayerHandObservation f,bool launcherClickable,bool lowered,Vector3 point)
        {
            foreach(var target in view.Targets)
            {
                if(target.id!=id || !target.rect || !target.rect.gameObject.activeInHierarchy) continue;
                bool launcher = IsLauncherTarget(id);
                var policy=Policy(PanelKind);
                if(launcher ? !launcherClickable : (!PanelOpen || !policy.allowRay || (lowered && policy.closeWithWrist))) return false;
                Vector3 delta=point-f.rayOrigin;
                if(!TryRay(target.rect,f.rayOrigin,delta.normalized,settings.rayDistance,out _,out float distance)) return false;
                return !Occluded(f.rayOrigin,delta.normalized,distance);
            }
            return false;
        }
        bool Occluded(Vector3 origin,Vector3 direction,float distance)
        {
            int count=Physics.RaycastNonAlloc(origin,direction,occlusionHits,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(count>=occlusionHits.Length) return true;
            for(int i=0;i<count;i++) if(!owner.locomotion.rigRoot || !occlusionHits[i].transform.IsChildOf(owner.locomotion.rigRoot)) return true;
            return false;
        }

        void FindTarget(PlayerHandObservation f, bool launcherClickable, bool lowered, out string id, out bool near, out float depth, out Vector3 point)
        {
            id = null; near = false; depth = 0; point = default;
            float nearest = float.PositiveInfinity;
            var targets = view.Targets;
            for (int targetIndex = 0; targetIndex < targets.Count; targetIndex++)
            {
                var target = targets[targetIndex];
                if (target?.rect == null || !target.rect.gameObject.activeInHierarchy) continue;
                bool launcher = IsLauncherTarget(target.id);
                var policy = Policy(PanelKind);
                if (launcher ? !launcherClickable : (!PanelOpen || (lowered && policy.closeWithWrist))) continue;
                // Child panels always use ray + pinch, including when the fingertip is close to the handle.
                if (launcher && !f.tipUnavailable && TryPoke(target.rect,f.rightTip,out float z) && Mathf.Abs(z) < nearest)
                { nearest = Mathf.Abs(z); id = target.id; near = true; depth = z; point = f.rightTip; }
            }
            if (near || !f.rayValid || (!f.rightPointing && !pinched && !pointer.Captured && !PanelOpen && !State.LauncherOpen)) return;
            nearest = settings.rayDistance;
            for (int targetIndex = 0; targetIndex < targets.Count; targetIndex++)
            {
                var target = targets[targetIndex];
                if (target?.rect == null || !target.rect.gameObject.activeInHierarchy) continue;
                bool launcher = IsLauncherTarget(target.id);
                var policy = Policy(PanelKind);
                if (launcher ? !launcherClickable : (!PanelOpen || !policy.allowRay || (lowered && policy.closeWithWrist))) continue;
                if (!TryRay(target.rect,f.rayOrigin,f.rayDirection,nearest,out var p,out float distance)) continue;
                // Environment occlusion matters; UI itself has no colliders.
                int obstacles = Physics.RaycastNonAlloc(f.rayOrigin,f.rayDirection,occlusionHits,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                bool blocked = obstacles >= occlusionHits.Length;
                for (int i=0;i<obstacles && !blocked;i++)
                    blocked = !owner.locomotion.rigRoot || !occlusionHits[i].transform.IsChildOf(owner.locomotion.rigRoot);
                if (blocked) continue;
                nearest = distance; id = target.id; point = p;
            }
        }

        public static bool TryPoke(RectTransform rect, Vector3 tip, out float depth)
        {
            Vector3 local = rect.InverseTransformPoint(tip);
            depth = Vector3.Dot(tip-rect.position,rect.forward);
            return PlayerHandObservation.Finite(tip) && rect.rect.Contains(new Vector2(local.x,local.y)) && depth >= -.065f && depth <= .018f;
        }
        public static bool TryRay(RectTransform rect, Vector3 origin, Vector3 direction, float maximum, out Vector3 point, out float distance)
        {
            point = default; distance = 0;
            if (!PlayerHandObservation.Finite(origin) || !PlayerHandObservation.Finite(direction) || direction.sqrMagnitude < .9f) return false;
            direction.Normalize(); float denominator = Vector3.Dot(direction,rect.forward);
            if (denominator < .1f) return false; // Front face only, not through the back.
            distance = Vector3.Dot(rect.position-origin,rect.forward)/denominator;
            if (distance <= .015f || distance > maximum) return false;
            point = origin+direction*distance;
            Vector3 local = rect.InverseTransformPoint(point);
            return rect.rect.Contains(new Vector2(local.x,local.y));
        }

        void Execute(string command)
        {
            ClickCount++; LastAction = "已确认：" + command; view.PlayCue(true);
            switch (command)
            {
                case "seal":
                    OpenPanel(WristPanelKind.Seal);
                    if (owner && owner.chapter) owner.chapter.ReplayGuidance();
                    break;
                case "settings":
                    CloseLauncherForSystemMenu();
                    NarutoVR.SealCombat.UI.UIManager.Instance?.OpenSettingsFromGameplay();
                    break;
                case "pause":
                    CloseLauncherForSystemMenu();
                    NarutoVR.SealCombat.UI.UIManager.Instance?.OpenPauseMenu();
                    break;
                case "glyph": OpenPanel(WristPanelKind.Glyph); break;
                case "voice": OpenPanel(WristPanelKind.Voice); break;
                case "status": OpenPanel(WristPanelKind.SkillStatus); break;
                case "seal-hints":
                    if (PanelOpen && PanelKind == WristPanelKind.SkillStatus && owner && owner.skills)
                        owner.skills.SetSealHintsEnabled(!owner.skills.SealHintsEnabled);
                    RefreshPanel(true);
                    break;
                case "right-status":
                    RightHandStatusEnabled = !RightHandStatusEnabled;
                    PlayerPrefs.SetInt(RightHandStatusKey, RightHandStatusEnabled ? 1 : 0);
                    PlayerPrefs.Save();
                    RefreshPanel(true);
                    break;
                case "retry-microphone":
                    var voice = owner && owner.skills ? owner.skills.voice : null;
                    if (PanelOpen && PanelKind == WristPanelKind.Voice && voice && voice.NativeNeedsRetry)
                    {
                        voice.RetryNativeMicrophone();
                        RefreshPanel(true);
                    }
                    break;
                case "previous": forcedGlyphTemplate = null; Page = (Page+PageCount()-1)%PageCount(); RefreshPanel(true); break;
                case "next": forcedGlyphTemplate = null; Page = (Page+1)%PageCount(); RefreshPanel(true); break;
                case "close": ClosePanel(); break;
                case "relocate": panelPose = NewPanelPose(); CachePanelLocal(); RefreshPanel(true); break;
                case "follow": FollowPlayer=!FollowPlayer; CachePanelLocal(); RefreshPanel(true); break;
                case "drag":
                    dragging=true;dragPaused=dragPinchLost=false;dragLastGood=dragLastPinch=input.rightObserved;
                    dragRaySource=input.raySource;dragPinchSource=input.pinchSource;DragStatus="已抓住拖动条";
                    dragDistance=Mathf.Clamp(Vector3.Dot(ray.Point-input.rayOrigin,input.rayDirection.normalized),.05f,settings.rayDistance);
                    dragOffset=panelPose.position-(input.rayOrigin+input.rayDirection.normalized*dragDistance);
                    break;
            }
            pointer.Reset(); ray.ClearTarget(); // Keep the pinch latch: a held pinch cannot click the new page.
        }
        internal bool OpenTeachingFromLauncher()
        {
            if (!isActiveAndEnabled || !State.LauncherOpen) return false;
            OpenPanel(WristPanelKind.Seal);
            return PanelOpen && PanelKind == WristPanelKind.Seal;
        }

        /// <summary>在教学阶段直接展开或翻页到指定术式/手印的教学图（不占用玩家施法与移动输入）。</summary>
        internal bool ShowTeachingForSkill(string skillIdOrSealName)
        {
            if (!isActiveAndEnabled || !owner) return false;
            if (owner.skills) teaching.Sync(owner);
            int total = Mathf.Max(1, PageCountFor(WristPanelKind.Seal));
            int targetPage = 0;
            if (!string.IsNullOrWhiteSpace(skillIdOrSealName) && owner.skills)
            {
                for (int i = 0; i < total; i++)
                {
                    var lesson = teaching.PageAt(i, false, out int step);
                    if (lesson == null) continue;
                    bool matchId = lesson.Reference &&
                        string.Equals(lesson.Reference.skillId, skillIdOrSealName, StringComparison.OrdinalIgnoreCase);
                    bool matchName = string.Equals(lesson.Name, skillIdOrSealName, StringComparison.OrdinalIgnoreCase);
                    bool matchSeal = lesson.Seals != null && step >= 0 && step < lesson.Seals.Count &&
                        string.Equals(lesson.Seals[step], skillIdOrSealName, StringComparison.OrdinalIgnoreCase);
                    if (matchId || matchName || matchSeal)
                    {
                        targetPage = i;
                        break;
                    }
                }
            }

            PanelKind = WristPanelKind.Seal;
            Page = targetPage;
            PanelOpen = true;
            panelPose = NewPanelPose();
            CachePanelLocal();
            RefreshPanel(true);
            return PanelOpen;
        }

        /// <summary>在拾取摹本或查碑后直接展开准望匣画符教学卡并定位到对应符形（不占用玩家移动与画符输入）。</summary>
        public bool ShowGlyphTeaching(GlyphTemplate template, LinearRpgController explicitOwner = null)
        {
            if (explicitOwner && !owner) owner = explicitOwner;
            if (!isActiveAndEnabled || !view || (!owner && !template)) return false;

            forcedGlyphTemplate = null;
            SyncGlyphEntries();
            int targetPage = 0;
            bool matched = false;
            if (template)
            {
                for (int i = 0; i < glyphEntries.Count; i++)
                {
                    var candidate = glyphEntries[i].Template;
                    if (candidate == template || (candidate && string.Equals(candidate.SymbolKey, template.SymbolKey, StringComparison.Ordinal)))
                    {
                        targetPage = i;
                        matched = true;
                        break;
                    }
                }
                if (!matched)
                {
                    forcedGlyphTemplate = template;
                    SyncGlyphEntries();
                    targetPage = Mathf.Max(0, glyphEntries.Count - 1);
                }
            }

            PanelKind = WristPanelKind.Glyph;
            Page = targetPage;
            PanelOpen = true;
            panelPose = NewPanelPose();
            CachePanelLocal();
            RefreshPanel(true);
            if (Application.isPlaying) view.PlayCue(true);
            LastAction = template ? $"已展开准望匣画符教学：{template.Title}" : "已展开准望匣画符教学";
            return PanelOpen;
        }

        public bool ShowGlyphTeaching(string symbolIdOrTitle, LinearRpgController explicitOwner = null)
        {
            if (explicitOwner && !owner) owner = explicitOwner;
            if (!isActiveAndEnabled || !view || !owner) return false;
            SyncGlyphEntries();
            for (int i = 0; i < glyphEntries.Count; i++)
            {
                var t = glyphEntries[i].Template;
                if (!t) continue;
                if (string.Equals(t.SymbolKey, symbolIdOrTitle, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(t.Title, symbolIdOrTitle, StringComparison.OrdinalIgnoreCase))
                    return ShowGlyphTeaching(t, owner);
            }
            return ShowGlyphTeaching((GlyphTemplate)null, owner);
        }

        GlyphPenController ResolveGlyphPen()
        {
            if (!owner) return null;
            return owner.GlyphPen ? owner.GlyphPen : owner.GetComponent<GlyphPenController>();
        }

        void SyncGlyphEntries()
        {
            glyphEntries.Clear();
            var pen = ResolveGlyphPen();
            if (pen)
                pen.CollectGlyphTeachingEntries(owner, showUndiscoveredEntries, glyphEntries);
            if (forcedGlyphTemplate)
            {
                bool exists = false;
                for (int i = 0; i < glyphEntries.Count; i++)
                {
                    var t = glyphEntries[i].Template;
                    if (t == forcedGlyphTemplate || (t && string.Equals(t.SymbolKey, forcedGlyphTemplate.SymbolKey, StringComparison.Ordinal)))
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists)
                {
                    var entry = pen
                        ? pen.BuildTeachingEntry(forcedGlyphTemplate, owner)
                        : new GlyphPenController.GlyphTeachingEntry(
                            forcedGlyphTemplate,
                            true,
                            "已掌握",
                            forcedGlyphTemplate.teachingSource,
                            forcedGlyphTemplate.teachingUsageHint);
                    glyphEntries.Add(entry);
                }
            }
        }

        int PageCountFor(WristPanelKind kind)
        {
            if (kind == WristPanelKind.Seal && owner && owner.skills)
                return Mathf.Max(1, teaching.PageCount(false));
            if (kind == WristPanelKind.Glyph)
            {
                SyncGlyphEntries();
                if (glyphEntries.Count > 0) return glyphEntries.Count;
            }
            return PageCount();
        }

        void OpenPanel(WristPanelKind kind)
        {
            bool same = PanelOpen && PanelKind == kind;
            if (!same) { Page = 0; PanelKind = kind; forcedGlyphTemplate = null; }
            PanelOpen = true; panelPose = NewPanelPose(); CachePanelLocal(); RefreshPanel(true);
        }
        void UpdateDrag(PlayerHandObservation f,bool right,bool busy,double now)
        {
            if(busy){EndDrag("其他操作占用");return;}
            if(now-dragLastGood>settings.dragLossGrace){EndDrag("追踪中断，已停在当前位置");return;}
            bool validPinch=right && f.pinchValid;
            if(!validPinch || f.pinchSource!=dragPinchSource || f.rightObserved<dragLastPinch ||
               f.rightObserved-dragLastPinch>settings.maxGap) dragPinchLost=true;
            if(validPinch) dragLastPinch=f.rightObserved;
            if(!dragPinchLost && f.PinchUp(settings.pinchOpen)){ReleaseDraggedPanel("明确松手");return;}
            bool valid=validPinch && f.rayValid && PlayerHandObservation.Finite(f.rayOrigin)
                && PlayerHandObservation.Finite(f.rayDirection) && f.rayDirection.sqrMagnitude>=.5f;
            if(!valid){dragPaused=true;DragStatus="遮挡，保持原位";return;}
            var anchor=f.rayOrigin+f.rayDirection.normalized*dragDistance;
            if(dragPaused || dragPinchLost || f.raySource!=dragRaySource || f.pinchSource!=dragPinchSource || f.rightObserved-dragLastGood>settings.maxGap){
                if(!f.PinchDown(settings.pinchClose)){dragPaused=true;DragStatus="等待重新确认捏住";return;}
                dragOffset=panelPose.position-anchor;
                dragRaySource=f.raySource;dragPinchSource=f.pinchSource;dragPaused=dragPinchLost=false;
            }
            dragLastGood=f.rightObserved;
            panelPose=Facing(anchor+dragOffset,f.headPosition);
            CachePanelLocal();
            DragStatus="拖动中";
        }
        void EndDrag(string reason){dragging=dragPaused=dragPinchLost=false;DragStatus=reason;}
        void ReleaseDraggedPanel(string reason)
        {
            EndDrag(reason);
            CachePanelLocal();
            LastAction = "教学卡已放置，点关闭收起 · " + reason;
        }
        public void ClosePanel() { if(dragging)EndDrag("面板关闭"); PanelOpen = false; forcedGlyphTemplate = null; shownGlyph = null; pointer.Reset(); ray.ClearTarget(); if (view) view.HidePanel(); LastAction = "教学卡已关闭，技能效果保持"; }
        public void ResetForWorldChange()
        {
            HideGlance();
            State.Reset(State.OwnsInput); pointer.Reset(); confirmedRayPress = pinched = shown = false; frameEstablished = false;
            PointerVisible=false; pointerGate=null;
            tap.Reset(); ray.Reset(); preparedAt=-1; deviceToggle=false;
            lastWornPoseAt = double.NegativeInfinity;
            if (wornDevice) wornDevice.ResetContact();
            OwnershipReason=State.OwnsInput?"追踪变化，正在交回已占用的输入":"未操作腕部界面";
            if (view) { view.HideLauncher(); view.SetPointer(default,default,false,false); }
            if (view) view.SetWristActivationHint(Pose.identity,"",0,false);
            ClosePanel(); LastAction = "追踪来源或空间改变，旧点击已作废，请重新抬腕";
        }
        void CachePanelLocal() {
            var rig=owner ? owner.locomotion.rigRoot : null;
            if(rig) localPanelPose=new Pose(rig.InverseTransformPoint(panelPose.position),Quaternion.Inverse(rig.rotation)*panelPose.rotation);
        }
        Pose NewPanelPose()
        {
            Vector3 eye = input.headPosition;
            Vector3 forward = input.headForward;
            if (forward.sqrMagnitude < .01f && owner && owner.locomotion && owner.locomotion.head)
            {
                eye = owner.locomotion.head.position;
                forward = owner.locomotion.head.forward;
            }
            return Facing(eye + Horizontal(forward) * panelDistance - Vector3.up * panelLower, eye);
        }
        static Pose Facing(Vector3 position,Vector3 eye) => new(position,Quaternion.LookRotation((position-eye).normalized,Vector3.up));
        static Vector3 Horizontal(Vector3 value) { value.y = 0; return value.sqrMagnitude > .001f ? value.normalized : Vector3.forward; }
        static string Title(WristPanelKind kind) => kind switch
        {
            WristPanelKind.Seal => "术式教学", WristPanelKind.Glyph => "画符教学",
            WristPanelKind.SkillStatus => "术法状态", _ => "咒语速查"
        };
        public void SetRightHandStatusEnabled(bool enabled)
        {
            RightHandStatusEnabled = enabled;
            PlayerPrefs.SetInt(RightHandStatusKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            if (!enabled) HideGlance();
            if (PanelOpen && PanelKind == WristPanelKind.SkillStatus) RefreshPanel(true);
        }

        void CloseLauncherForSystemMenu()
        {
            State.Reset(false);
            pointer.Reset();
            ray.Reset();
            confirmedRayPress = pinched = shown = false;
            PointerVisible = false;
            if (view)
            {
                view.HideLauncher();
                view.SetPointer(default, default, false, false);
            }
            HideGlance();
        }

        void RefreshLauncherReadout()
        {
            if (owner && wornDevice && owner.PlayerView!=null)
                view.SetLauncherVitals(owner.PlayerView.Health,owner.PlayerView.Mana,owner.PlayerView.MaxHealth,owner.PlayerView.MaxMana);
            if (!owner || owner.PlayerView==null) { view.SetLauncherProgress(null); return; }
            if (launcherOwner!=owner || launcherRevision!=owner.ProgressRevision)
            {
                teaching.Sync(owner);
                launcherProgress=$"教学 {teaching.EntryCount} 项 · 已解锁 {owner.PlayerView.UnlockedSkillCount} 项" +
                    (owner.CheckpointSavePending ? " · 待存档" : "");
                launcherOwner=owner;launcherRevision=owner.ProgressRevision;
            }
            view.SetLauncherProgress(launcherProgress);
        }
        int PageCount()
        {
            if (PanelKind == WristPanelKind.Glyph)
            {
                SyncGlyphEntries();
                if (glyphEntries.Count > 0) return glyphEntries.Count;
                return owner && owner.chapter ? Mathf.Max(1, owner.chapter.GlyphPreviewPages) : 2;
            }
            if (owner == null || !owner.skills) return 2;
            teaching.Sync(owner);
            return Mathf.Max(1, teaching.PageCount(PanelKind == WristPanelKind.Voice));
        }
        void RefreshPanel(bool force)
        {
            if (!PanelOpen || !view) return;
            if (PanelKind == WristPanelKind.SkillStatus)
            {
                shownLesson = null;
                shownGlyph = null;
                view.ShowSkillStatus(panelPose, owner, RightHandStatusEnabled, FollowPlayer);
                return;
            }
            var receiver = owner && owner.skills ? owner.skills.voice : null;
            bool retryMicrophone = PanelKind == WristPanelKind.Voice && receiver && receiver.NativeNeedsRetry;
            int count = PageCount();
            Page = Mathf.Clamp(Page,0,count-1);
            if (PanelKind == WristPanelKind.Glyph)
            {
                shownLesson = null;
                if (glyphEntries.Count > 0)
                {
                    var entry = glyphEntries[Page];
                    if (!force && shownGlyph == entry.Template && shownGlyphUnlocked == entry.Unlocked &&
                        shownGlyphStatus == entry.StatusText && shownRevision == (owner ? owner.ProgressRevision : 0))
                    {
                        view.SetMicrophoneRetry(false);
                        return;
                    }
                    string glyphFooter = $"{Title(PanelKind)}　{Page + 1} / {count}　　　　　　{(FollowPlayer ? "跟随玩家" : "固定位置")} · 点关闭收起，随时抬腕重看";
                    view.ShowGlyphLesson(panelPose, entry.Template, entry.Unlocked, entry.StatusText, entry.SourceText, entry.UsageText, glyphFooter);
                    view.SetMicrophoneRetry(false);
                    shownGlyph = entry.Template;
                    shownGlyphUnlocked = entry.Unlocked;
                    shownGlyphStatus = entry.StatusText;
                    shownRevision = owner ? owner.ProgressRevision : 0;
                    return;
                }
            }
            shownGlyph = null;
            if (PanelKind!=WristPanelKind.Glyph && owner && owner.skills)
            {
                bool voice = PanelKind==WristPanelKind.Voice;
                var lesson = teaching.PageAt(Page,voice,out int step);
                if (lesson!=null)
                {
                    if (!force && shownLesson==lesson && shownStep==step && shownRevision==owner.ProgressRevision)
                    {
                        view.SetMicrophoneRetry(retryMicrophone);
                        return;
                    }
                    var primary = voice && lesson.Voice ? lesson.Voice : lesson.Reference;
                    string id = primary.skillId;
                    bool available = owner.IsSkillAvailable(id);
                    bool permanent = owner.IsSkillUnlocked(id);
                    string lessonFooter = $"{Title(PanelKind)}　{Page+1} / {count}　　　　　　{(FollowPlayer?"跟随玩家":"固定位置")} · 远指后轻捏";
                    view.ShowLesson(panelPose,lesson,step,voice,owner.IsSkillDiscovered(id),available,permanent,owner.CheckpointSavePending,lessonFooter);
                    view.SetMicrophoneRetry(retryMicrophone);
                    shownLesson=lesson; shownStep=step; shownRevision=owner.ProgressRevision;return;
                }
            }
            shownLesson=null;
            string body = BuildPage();
            var policy = Policy(PanelKind);
            string footer = $"{Page+1} / {count}　{(policy.closeWithWrist ? "放腕收起" : "放腕保留")}" +
                (policy.allowRay ? " · 高亮后轻捏确认" : "") + "\n"+(FollowPlayer?"跟随玩家坐标":"固定世界位置")+
                " · 顶部捏住拖动，松手放置；点关闭收起";
            if (force || body != lastBody || footer != lastFooter) { view.ShowPanel(panelPose,Title(PanelKind),body,footer); lastBody = body; lastFooter = footer; }
            view.SetMicrophoneRetry(retryMicrophone);
        }
        public string BuildPage()
        {
            if (PanelKind == WristPanelKind.SkillStatus) return "当前术法状态";
            if (PanelKind == WristPanelKind.Glyph)
            {
                SyncGlyphEntries();
                if (glyphEntries.Count > 0)
                {
                    var entry = glyphEntries[Mathf.Clamp(Page, 0, glyphEntries.Count - 1)];
                    var sb = new StringBuilder(entry.Template ? entry.Template.Title : "画符教学");
                    sb.Append("\n").Append(entry.StatusText);
                    if (!string.IsNullOrWhiteSpace(entry.UsageText)) sb.Append("\n").Append(entry.UsageText);
                    return sb.ToString();
                }
                return Page == 0 ? "当前章节暂无已收录画符。\n请到「术式教学」查看已习得的术式。" : "收起预览，返回腕匣后可选择「术式教学」或「咒语」。";
            }
            if (owner && owner.skills)
            {
                teaching.Sync(owner);
                var course=teaching.PageAt(Page,PanelKind==WristPanelKind.Voice,out int index);
                if (course==null) return "当前没有已习得的对应术式";
                var content=new StringBuilder(course.Name);
                if (course.Seals.Count>0) content.Append("\n").Append(string.Join(" → ",course.Seals));
                if (course.Voice) content.Append("\n").Append(course.Voice.phrase);
                return content.ToString();
            }
            if (Page == 0)
                return PanelKind == WristPanelKind.Seal ? "结印与施法\n按下方「下一页」查看当前技能配方。\n按各课手图结印，左手结衡印开盾，规印用于发射飞炎。参考卡保留时可正常施法。\n可随时念「取消施法」取消待施放术式。\n移动：左食指指向行走，握拳快跑并转动拳头转向，张手即停。\n投掷：握住火球，向前甩手并松开。" :
                    "中文咒语\n按下一页查看当前目录中的完整口令。\n组合技允许先结印或先念咒。\n取消口令：" + (owner && owner.skills ? owner.skills.CancelPhrase : "取消施法") +
                    "\n当前没有示范语音播放；不会自动念出技能。\n本页是实战速查，不是无伤害练习模式。";
            return "当前目录没有对应配方";
        }
        void UpdateDefeatBanner(IPlayerReadModel player, PlayerHandObservation sample)
        {
            if (!Application.isPlaying) return;
            bool dead = player != null && !player.Alive;
            if (!dead)
            {
                wasDeadBannerShown = false;
                if (defeatBanner && defeatBanner.activeSelf) defeatBanner.SetActive(false);
                return;
            }
            EnsureDefeatBanner();
            if (!defeatBanner) return;
            Vector3 forward = Horizontal(sample.headForward);
            if (forward.sqrMagnitude < .01f) forward = Vector3.forward;
            Vector3 targetPos = sample.headPosition + forward * 1.25f - Vector3.up * .08f;
            Quaternion targetRot = Quaternion.LookRotation(targetPos - sample.headPosition, Vector3.up);
            if (!defeatBanner.activeSelf)
            {
                defeatBanner.transform.SetPositionAndRotation(targetPos, targetRot);
                defeatBanner.SetActive(true);
            }
            else
            {
                float blend = 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime);
                defeatBanner.transform.SetPositionAndRotation(
                    Vector3.Lerp(defeatBanner.transform.position, targetPos, blend),
                    Quaternion.Slerp(defeatBanner.transform.rotation, targetRot, blend));
            }
            if (defeatBody)
            {
                defeatBody.text = wornDevice
                    ? (recoveryFailed
                        ? "恢复检查点失败\n请再次抬起左手轻点腕匣「朱砂扣」重试"
                        : "请抬起左手，轻点腕匣「朱砂扣」恢复检查点")
                    : "请打开腕部菜单点击「恢复检查点」重新挑战";
            }
            if (!wasDeadBannerShown)
            {
                wasDeadBannerShown = true;
                if (defeatSpeaker && defeatClip) defeatSpeaker.PlayOneShot(defeatClip, .28f);
            }
        }

        void EnsureDefeatBanner()
        {
            if (defeatBanner) return;
            defeatBanner = new GameObject("气血归零提示_运行时", typeof(RectTransform), typeof(Canvas));
            var rect = (RectTransform)defeatBanner.transform;
            rect.sizeDelta = new Vector2(760f, 230f);
            rect.localScale = Vector3.one * .00125f;
            var canvas = defeatBanner.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 60;

            var bg = new GameObject("底板", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Outline));
            var bgRect = (RectTransform)bg.transform;
            bgRect.SetParent(rect, false);
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            var bgImage = bg.GetComponent<UnityEngine.UI.Image>();
            bgImage.color = new Color(.11f, .035f, .035f, .92f);
            bgImage.raycastTarget = false;
            var outline = bg.GetComponent<UnityEngine.UI.Outline>();
            outline.effectColor = new Color(.86f, .64f, .28f, .95f);
            outline.effectDistance = new Vector2(3f, -3f);

            var font = Resources.Load<Font>("Fonts/NotoSansCJKsc-Regular");
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var titleGo = new GameObject("标题", typeof(RectTransform), typeof(UnityEngine.UI.Text), typeof(UnityEngine.UI.Shadow));
            var titleRect = (RectTransform)titleGo.transform;
            titleRect.SetParent(bgRect, false);
            titleRect.anchorMin = new Vector2(.05f, .52f);
            titleRect.anchorMax = new Vector2(.95f, .92f);
            titleRect.offsetMin = Vector2.zero;
            titleRect.offsetMax = Vector2.zero;
            var titleText = titleGo.GetComponent<UnityEngine.UI.Text>();
            titleText.font = font;
            titleText.fontSize = 54;
            titleText.fontStyle = FontStyle.Bold;
            titleText.alignment = TextAnchor.MiddleCenter;
            titleText.color = new Color(1f, .38f, .28f, 1f);
            titleText.text = "气血归零 · 已倒下";
            titleText.raycastTarget = false;
            var titleShadow = titleGo.GetComponent<UnityEngine.UI.Shadow>();
            titleShadow.effectColor = new Color(0f, 0f, 0f, .85f);
            titleShadow.effectDistance = new Vector2(2f, -2f);

            var bodyGo = new GameObject("恢复指引", typeof(RectTransform), typeof(UnityEngine.UI.Text), typeof(UnityEngine.UI.Shadow));
            var bodyRect = (RectTransform)bodyGo.transform;
            bodyRect.SetParent(bgRect, false);
            bodyRect.anchorMin = new Vector2(.05f, .08f);
            bodyRect.anchorMax = new Vector2(.95f, .52f);
            bodyRect.offsetMin = Vector2.zero;
            bodyRect.offsetMax = Vector2.zero;
            defeatBody = bodyGo.GetComponent<UnityEngine.UI.Text>();
            defeatBody.font = font;
            defeatBody.fontSize = 32;
            defeatBody.alignment = TextAnchor.MiddleCenter;
            defeatBody.color = new Color(.98f, .90f, .70f, 1f);
            defeatBody.raycastTarget = false;
            var bodyShadow = bodyGo.GetComponent<UnityEngine.UI.Shadow>();
            bodyShadow.effectColor = new Color(0f, 0f, 0f, .85f);
            bodyShadow.effectDistance = new Vector2(1.5f, -1.5f);

            defeatSpeaker = defeatBanner.AddComponent<AudioSource>();
            defeatSpeaker.playOnAwake = false;
            defeatSpeaker.spatialBlend = 0f;
            defeatSpeaker.loop = false;
            defeatClip = CreateDefeatTone();
            defeatBanner.SetActive(false);
        }

        static AudioClip CreateDefeatTone()
        {
            const int rate = 22050;
            const float duration = .42f;
            var samples = new float[Mathf.CeilToInt(duration * rate)];
            double phase = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)samples.Length;
                float hz = Mathf.Lerp(330f, 130f, t);
                phase += hz / rate * Math.PI * 2;
                samples[i] = (float)Math.Sin(phase) * Mathf.Sin(Mathf.PI * t) * .45f;
            }
            var clip = AudioClip.Create("玩家倒下提示音", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        void OnOriginChanged(XRInputSubsystem subsystem) => ResetForWorldChange();
        void OnDisable()
        {
            wasDeadBannerShown = false;
            if (defeatBanner) defeatBanner.SetActive(false);
            if (playerWatchMount && playerWatchMount.gaze) playerWatchMount.gaze.ResetGaze();
            foreach (var subsystem in originSources) subsystem.trackingOriginUpdated -= OnOriginChanged;
            originSources.Clear(); nextOriginScan = 0;
            ResetForWorldChange();
            if (wornDevice) { wornDevice.ResetContact(); wornDevice.gameObject.SetActive(false); }
            if (view) view.SetDecoration(Pose.identity,false);
        }
        void OnDestroy()
        {
            if (defeatBanner) Destroy(defeatBanner);
            if (defeatClip) Destroy(defeatClip);
        }
    }
}
