#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;

namespace NarutoVR.SealCombat.Editor
{
    public static class WristMenuChecks
    {
        public static int Run()
        {
            int checks = 0;
            void Check(bool ok,string message) { if (!ok) throw new Exception("腕饰检查："+message); checks++; }
            var s = new WristMenuSettings { activation=WristMenuActivation.RaiseFist }; // Legacy comparison path.
            PlayerHandObservation f = Sample(0);
            var state = new WristMenuState();
            for (int i=0;i<5;i++) state.Tick(f,false,false,i*.025,s);
            Check(!state.LauncherOpen,"重复快照不能累计开启时间");
            state.Reset(false);
            for (int i=1;i<=8;i++) { f=Sample(i*.05); state.Tick(f,false,false,i*.05,s); }
            Check(state.LauncherOpen && state.OwnsInput,"稳定握拳抬腕应召出且获取输入");
            f=Sample(.45); f.leftClosed=false; state.Tick(f,false,false,.45,s);
            Check(state.LauncherOpen,"打开后不要求持续握拳");
            f=Sample(.5); f.leftValid=false; state.Tick(f,false,false,.5,s);
            Check(state.LauncherOpen && !state.LeftLow,"丢追踪不能当作放腕，入口保留短暂宽限");
            state.Tick(f,false,false,.9,s);
            Check(!state.LauncherOpen && state.OwnsInput,"超时隐藏入口，等待中立再交回战斗");
            for (int i=0;i<10;i++) { f=Sample(1+i*.05); state.Tick(f,false,false,1+i*.05,s); }
            Check(!state.LauncherOpen,"重获追踪但仍旧握拳不能自动弹出");
            for (int i=0;i<8;i++) { f=Sample(1.6+i*.05); f.leftClosed=false; state.Tick(f,false,false,1.6+i*.05,s); }
            Check(!state.OwnsInput,"双方有效中立后应归还输入");
            for (int i=0;i<9;i++) { f=Sample(2.1+i*.05); state.Tick(f,true,false,2.1+i*.05,s); }
            Check(!state.LauncherOpen,"已有持球或其他动作时不得唤起");
            for (int i=0;i<9;i++) { f=Sample(2.7+i*.05); state.Tick(f,false,false,2.7+i*.05,s); }
            Check(!state.LauncherOpen,"被拒绝的握拳不排队补弹");
            state.Reset(false);
            for (int i=0;i<9;i++) { f=Sample(4+i*.05); state.Tick(f,false,false,4+i*.05,s); }
            for(int i=0;i<4;i++) { double t=4.5+i*.05; f=Sample(t); f.leftWrist.y=.9f; state.Tick(f,false,false,t,s); }
            Check(!state.LauncherOpen && state.LeftLow,"有效放腕收入口");
            state.Tick(f,false,false,3,s);
            Check(!state.LauncherOpen && state.OwnsInput,"时钟回滚丢弃旧点击并重新建立中立");

            var pointer = new WristPointerState();
            Check(pointer.Step("next",false,0,true,false,0,.18f)==null && !pointer.Pressed,"捏住进入目标不得起按");
            pointer.Step("next",false,0,false,true,.05,.18f);
            pointer.Step("next",false,0,true,false,.1,.18f);
            Check(pointer.Step("next",false,0,false,true,.15,.18f)=="next","射线捏合后同目标松开确认");
            Check(pointer.Step("next",false,0,false,true,.15,.18f)==null,"重复观测不得重复确认");
            pointer.Step("next",false,0,true,false,.2,.18f);
            Check(pointer.Step("close",false,0,false,true,.25,.18f)==null,"按下移出原按钮不得确认新按钮");
            pointer.Step("close",false,0,true,false,.3,.18f);
            Check(pointer.Step("close",false,0,false,true,.8,.18f)==null,"观测中断使旧按下作废");
            pointer.Reset(); pointer.Step("seal",true,-.04f,false,true,1,.18f);
            Check(pointer.Step("seal",true,-.002f,false,true,1.05,.18f)=="seal","食指从正面靠近再穿过按压面可确认");
            Check(pointer.Step("seal",true,0,false,true,1.1,.18f)==null,"保持按压不连点");

            var root = new GameObject("腕饰编辑检查") { hideFlags=HideFlags.HideAndDontSave };
            root.SetActive(false);
            try
            {
                var view = root.AddComponent<WristMenuView>(); var menu = root.AddComponent<WristMenuController>(); menu.view=view; menu.showUndiscoveredEntries=true;
                menu.settings.activation=WristMenuActivation.RaiseFist;
                var rpg = root.AddComponent<LinearRpgController>();
                rpg.chapter = root.AddComponent<TrainingChapterFlow>();
                ((TrainingChapterFlow)rpg.chapter).rpg = rpg;
                rpg.playerDefinition = UnityEditor.AssetDatabase.LoadAssetAtPath<RpgPlayerDefinition>(LinearRpgSceneSetup.TrainingPlayerPath); var locomotion=root.AddComponent<RpgLocomotionController>();
                rpg.locomotion=locomotion; locomotion.rigRoot=root.transform;
                var head=new GameObject("头部"); head.transform.SetParent(root.transform); head.transform.position=new Vector3(0,1.7f,0); locomotion.head=head.transform;
                CheckPlayerInputBoundary(rpg, menu, Check);
                root.SetActive(true); view.EnsureBuilt(); view.audioFeedback=false;
                view.EnsureBuilt();
                Check(HasExpectedTargets(view),"重复构建后各入口和面板按钮均应只存在一个");
                var staleFallback = menu.BuildPage();
                Check(staleFallback.Contains("左手结衡印") && !staleFallback.Contains("双手结规印") &&
                      !staleFallback.Contains("双手低位") && !staleFallback.Contains("指向落点"),
                    "腕匣兜底文案应保留左手衡印且不得残留过时手印或移动说明");
                var caseDevice = new GameObject("准望匣测试") { hideFlags=HideFlags.HideAndDontSave };
                try
                {
                    var zhunwang = caseDevice.AddComponent<ZhunwangPressButton>();
                    menu.wornDevice = zhunwang;
                    view.ReleaseVisuals(true);
                    view.EnsureBuilt();
                    view.SetLauncherVitals(85f, 60f, 100f, 100f);
                    var vitalsText = view.OwnedRoot.transform.Find("术式启动器/气血与度力 · 大字读数")?.GetComponent<UnityEngine.UI.Text>()?.text;
                    Check(vitalsText == "气血 85/100   ·   度力 60/100", "启动器大字读数应显示当前与上限：" + vitalsText);
                }
                finally
                {
                    menu.wornDevice = null;
                    UnityEngine.Object.DestroyImmediate(caseDevice);
                    view.ReleaseVisuals(true);
                    view.EnsureBuilt();
                    view.audioFeedback = false;
                }
                for (int i=0;i<10;i++) menu.Tick(Sample(10+i*.05),rpg,false,10+i*.05);
                Check(menu.State.LauncherOpen,"完整控制器可通过输入DTO开启入口");
                RectTransform seal=view.Targets.Single(t=>t.id=="seal").rect;
                f=Sample(10.5); f.rightTip=seal.position-seal.forward*.04f; menu.Tick(f,rpg,false,10.5);
                f=Sample(10.55); f.rightTip=seal.position-seal.forward*.001f; menu.Tick(f,rpg,false,10.55);
                Check(menu.PanelOpen && menu.PanelKind==WristPanelKind.Seal,"真实矩形近按应打开结印卡");
                var panel=view.Targets.Single(t=>t.id=="next").rect;
                Vector3 panelBefore=panel.position;
                for(int i=0;i<4;i++) { double t=10.6+i*.05; f=Sample(t); f.leftWrist.y=.9f; menu.Tick(f,rpg,false,t); }
                Check(menu.PanelOpen && !menu.State.LauncherOpen && panel.gameObject.activeInHierarchy,"放腕只关闭入口，默认结印卡继续可见");
                Check(panel.position==panelBefore,"子面板不得随左手移动");
                for(int i=0;i<6;i++) { double t=10.8+i*.025; f=Sample(t); f.leftWrist.y=.9f; f.leftClosed=false; menu.Tick(f,rpg,false,t); }
                Check(!menu.OwnsInput && menu.PanelOpen,"速查卡闲置不能一直封锁战斗");
                for(int i=0;i<3;i++)
                {
                    double t=11+i*.05; f=Sample(t); f.leftWrist.y=.9f;
                    f.rightPointing=f.rayValid=true; f.rayOrigin=panel.position-panel.forward*.5f; f.rayDirection=panel.forward;
                    f.pinchDistance=i==1?.015f:.06f; menu.Tick(f,rpg,false,t);
                    if(i==0)Check(!menu.OwnsInput && menu.OwnershipReason.Contains("悬停"),"保留教学卡上射线高亮不独占输入");
                    if(i==1)Check(menu.OwnsInput && menu.OwnershipReason.Contains("捏合"),"对稳定按钮实际捏合时才独占输入");
                }
                Check(menu.Page==1 && menu.PanelOpen,"保留面板可射线捏合翻页");
                int beforeLostPinch=menu.ClickCount;
                for(int i=0;i<4;i++)
                {
                    double t=11.12+i*.01; f=Sample(t); f.leftWrist.y=.9f; f.rightPointing=f.rayValid=true;
                    f.rayOrigin=panel.position-panel.forward*.5f; f.rayDirection=panel.forward;
                    f.pinchDistance=i==1?.015f:.06f; f.pinchValid=i!=2; menu.Tick(f,rpg,false,t);
                }
                Check(menu.ClickCount==beforeLostPinch,"捏合关节短暂失效后恢复松开不得补确认");
                var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);
                blocker.hideFlags=HideFlags.HideAndDontSave;
                try
                {
                    blocker.transform.SetPositionAndRotation(panel.position-panel.forward*.25f,panel.rotation);
                    blocker.transform.localScale=new Vector3(.2f,.2f,.02f); Physics.SyncTransforms();
                    for(int i=0;i<3;i++)
                    {
                        double t=11.16+i*.01; f=Sample(t); f.leftWrist.y=.9f; f.rightPointing=f.rayValid=true;
                        f.rayOrigin=panel.position-panel.forward*.5f; f.rayDirection=panel.forward;
                        f.pinchDistance=i==1?.015f:.06f; menu.Tick(f,rpg,false,t);
                    }
                    Check(menu.ClickCount==beforeLostPinch,"世界物体遮挡时不能穿墙点按面板");
                }
                finally { UnityEngine.Object.DestroyImmediate(blocker); Physics.SyncTransforms(); }
                menu.sealPolicy.allowRay=false; int clicks=menu.ClickCount;
                for(int i=0;i<3;i++)
                { double t=11.2+i*.05; f=Sample(t); f.leftWrist.y=.9f; f.rightPointing=f.rayValid=true; f.rayOrigin=panel.position-panel.forward*.5f; f.rayDirection=panel.forward; f.pinchDistance=i==1?.015f:.06f; menu.Tick(f,rpg,false,t); }
                Check(menu.ClickCount==clicks,"面板可独立禁止射线交互");
                menu.sealPolicy.closeWithWrist=true; f=Sample(11.4); f.leftWrist.y=.9f; menu.Tick(f,rpg,false,11.4);
                Check(!menu.PanelOpen,"同一子面板切换为随腕策略后应放腕关闭");
                Check(WristMenuController.TryRay(seal,seal.position-seal.forward*.4f,seal.forward,1,out _,out float distance) && Mathf.Abs(distance-.4f)<.001f,"射线正面命中距离准确");
                Check(!WristMenuController.TryRay(seal,seal.position+seal.forward*.4f,-seal.forward,1,out _,out _),"背面射线不能穿透点击");
                f=Sample(11.45); f.raySource="检查光线"; f.pinchDistance=.049f;
                menu.Tick(f,rpg,false,11.45);
                string detail=menu.PointerStatus;
                Check(detail.Contains("射线来源=检查光线") && detail.Contains("轻捏=49毫米"),"按需诊断保留当前射线来源及真实指距");
                f=Sample(11.5); f.systemPinch=true; f.systemPressed=true;
                menu.Tick(f,rpg,true,11.5,"右手已占用");
                detail=menu.PointerStatus;
                Check(detail.Contains("轻捏=系统按下") && detail.Contains("外部门控=右手已占用"),"切换输入及门控后立即显示新诊断");
                menu.ResetForWorldChange();
                Check(!menu.PanelOpen && !menu.State.LauncherOpen,"世界坐标改变关闭旧界面并清空点击历史");
                Check(!menu.PointerVisible && menu.PointerStatus=="等待输入","空间重置后清除旧射线读数");
                var materialCount=Resources.FindObjectsOfTypeAll<Material>().Count(m=>m.name.StartsWith("腕饰 ·"));
                Check(materialCount>=3,"程序化腕饰材质已建立");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            return checks + CheckNativeMicrophoneRecovery();
        }

        static void CheckPlayerInputBoundary(LinearRpgController rpg, WristMenuController menu, Action<bool,string> check)
        {
            var input = new GameObject("腕饰装配边界采样");
            input.SetActive(false);
            var previousSkills = rpg.skills;
            var previousMenu = rpg.wristMenu;
            var previousTracking = rpg.handTracking;
            float previousMaxAge = rpg.handSampleMaxAge;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var boundary = typeof(PlayerInputController).GetField("inputReadyAt", flags);
            double previousBoundary = (double)boundary.GetValue(rpg.Input);
            try
            {
                var lab = input.AddComponent<NarutoVR.SealLab.SealLab>();
                rpg.skills = input.AddComponent<SkillInputController>();
                rpg.skills.lab = rpg.handTracking = lab;
                rpg.wristMenu = menu;
                var frame = new NarutoVR.SealLab.SealFrame();
                int wrist = (int)Oculus.Interaction.Input.HandJointId.HandWristRoot;
                foreach (var hand in new[] {frame.left, frame.right})
                {
                    hand.connected = hand.tracked = hand.fresh = hand.jointValid[wrist] = true;
                    hand.joints[wrist] = Pose.identity;
                }
                typeof(NarutoVR.SealLab.SealLab).GetProperty(nameof(lab.Frame)).SetValue(lab, frame);
                // 所有样本都在当前时间之前，单独检验装配边界，机器负载不会使新帧因样本过期而误报。
                rpg.handSampleMaxAge = float.MaxValue;
                rpg.wristMenu = null;
                double cutoff = Time.realtimeSinceStartupAsDouble - 1;
                boundary.SetValue(rpg.Input, cutoff);
                PlayerHandObservation Read(double left, double right)
                {
                    frame.left.observedAt = left;
                    frame.right.observedAt = right;
                    var navigation = new NavigationHandInput {leftObserved = left, rightObserved = right};
                    return rpg.Input.ReadWristMenuFrame(navigation);
                }
                var old = Read(cutoff - .01, cutoff);
                check(!old.leftValid && !old.rightValid, "装配之前和边界同刻的腕部观测均被丢弃");
                var rightOnly = Read(cutoff, cutoff + .01);
                check(!rightOnly.leftValid && rightOnly.rightValid, "仅新右腕恢复，旧左腕保持无效");
                var leftOnly = Read(cutoff + .01, cutoff);
                check(leftOnly.leftValid && !leftOnly.rightValid, "仅新左腕恢复，旧右腕保持无效");
                var fresh = Read(cutoff + .01, cutoff + .01);
                check(fresh.leftValid && fresh.rightValid, "装配边界之后的新双腕恢复输入");
            }
            finally
            {
                boundary.SetValue(rpg.Input, previousBoundary);
                rpg.handSampleMaxAge = previousMaxAge;
                rpg.handTracking = previousTracking;
                rpg.skills = previousSkills;
                rpg.wristMenu = previousMenu;
                UnityEngine.Object.DestroyImmediate(input);
            }
        }

        static int CheckNativeMicrophoneRecovery()
        {
            // Keep all gameplay/capture components inactive: this is a UI state check,
            // never a microphone or native-engine test.
            var root = new GameObject("腕匣麦克风恢复检查") { hideFlags=HideFlags.HideAndDontSave };
            root.SetActive(false);
            var skill = ScriptableObject.CreateInstance<SkillDefinition>();
            var catalog = ScriptableObject.CreateInstance<SkillCatalog>();
            int checks = 0;
            void Check(bool ok,string message) { if (!ok) throw new Exception("腕匣麦克风检查："+message); checks++; }
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            void Field(object target,string name,object value) => target.GetType().GetField(name,flags).SetValue(target,value);
            try
            {
                var view = root.AddComponent<WristMenuView>(); view.audioFeedback=false;
                var menu = root.AddComponent<WristMenuController>(); menu.view=view; menu.showUndiscoveredEntries=true;
                var rpg = root.AddComponent<LinearRpgController>(); rpg.wristMenu=menu;
                rpg.locomotion=root.AddComponent<RpgLocomotionController>();
                rpg.skills=root.AddComponent<SkillInputController>();
                var receiver=root.AddComponent<SkillVoiceReceiver>(); rpg.skills.voice=receiver;
                var capture=root.AddComponent<NativeSkillVoiceSource>();
                Field(receiver,"nativeSource",capture); Field(menu,"owner",rpg);
                skill.skillId="retry.check"; skill.displayName="恢复检查"; skill.phrase="测试口令";
                skill.triggerMode=SkillTriggerMode.VoiceOnly; rpg.skills.catalog=catalog; catalog.skills.Add(skill);
                var execute=typeof(WristMenuController).GetMethod("Execute",flags);
                var refresh=typeof(WristMenuController).GetMethod("RefreshPanel",flags);
                void Open(string command) => execute.Invoke(menu,new object[]{command});
                void Refresh() => refresh.Invoke(menu,new object[]{false});
                view.EnsureBuilt(); view.OwnedRoot.SetActive(true);
                var retry=view.Targets.Single(t=>t.id=="retry-microphone").rect;
                Check(!retry.gameObject.activeInHierarchy,"默认不显示恢复按钮");
                Field(capture,"needsRetry",true);
                receiver.useNativeInEditor=false; Open("voice");
                Check(!receiver.NativeNeedsRetry && !retry.gameObject.activeInHierarchy,"PC服务不显示原生麦克风按钮");
                receiver.useNativeInEditor=true; Refresh();
                Check(receiver.NativeNeedsRetry && retry.gameObject.activeInHierarchy,"缓存中的咒语卡也能显示新故障");
                Check(retry.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t=>t.text=="重试麦克风"),"显示中文重试入口");
                Field(capture,"needsRetry",false); Refresh();
                Check(!retry.gameObject.activeInHierarchy,"恢复后无需翻页即隐藏按钮");
                Field(capture,"needsRetry",true); Refresh(); Open("seal");
                Check(!retry.gameObject.activeInHierarchy,"结印卡不显示麦克风恢复");
                Open("glyph"); Check(!retry.gameObject.activeInHierarchy,"画符卡不显示麦克风恢复");
                Open("voice"); Check(retry.gameObject.activeInHierarchy,"返回咒语卡保留待重试状态");
                menu.ClosePanel(); Check(!retry.gameObject.activeInHierarchy,"关闭面板后恢复目标不可交互");
                Check(!root.activeInHierarchy,"检查未启用麦克风及玩法组件");
                view.ReleaseVisuals(true);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(skill); UnityEngine.Object.DestroyImmediate(catalog); }
            return checks;
        }
        internal static bool HasExpectedTargets(WristMenuView view)
        {
            string[] ids = { "seal", "glyph", "voice", "status", "settings", "pause",
                "follow", "drag", "retry-microphone",
                "previous", "next", "relocate", "close", "right-status", "seal-hints" };
            return view.Targets.Count == ids.Length && ids.All(id => view.Targets.Count(target => target.id == id) == 1);
        }

        public static PlayerHandObservation Sample(double time) => new()
        {
            leftValid=true,rightValid=true,leftClosed=true,wristFacing=true,leftObserved=time,rightObserved=time,
            leftWrist=new Vector3(-.12f,1.48f,.38f),leftRotation=Quaternion.identity,
            rightTip=new Vector3(.4f,1.2f,.3f),headPosition=new Vector3(0,1.7f,0),headForward=Vector3.forward,
            pinchValid=true,pinchDistance=.06f,source="synthetic-wrist-regression"
        };
    }
}
#endif
