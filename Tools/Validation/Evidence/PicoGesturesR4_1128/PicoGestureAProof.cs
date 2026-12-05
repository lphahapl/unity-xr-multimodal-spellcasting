using System;
using NarutoVR.SealCombat;
using NarutoVR.SealLab;
using NarutoVR.SealCombat.Rpg;
using Oculus.Interaction.Input;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class PicoGestureAProof
{
    const string PlayRequest = "PicoGestureAProof.PlayRequested";
    static PicoGestureAProof() => EditorApplication.update += VerifyPlay;

    public static void Run()
        => EditorApplication.Exit(RunCases() == 0 ? 0 : 1);

    public static void RunRegression()
    {
        int failures = RunCases();
        var saved = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorSceneManager.SaveScene(saved, "Assets/IsolatedPicoARegression.unity");
        Case("旧配方、输入时钟和竞争项", () => Debug.Log("[PICO A] Core " + NarutoVR.SealCombat.Editor.SkillCoreChecks.Run()), ref failures);
        Case("Quest/通用导航和闪避", () => Debug.Log("[PICO A] Locomotion " + NarutoVR.SealCombat.Editor.RpgLocomotionChecks.Run()), ref failures);
        Case("默认基本手形", () => Debug.Log("[PICO A] Basic pose " + NarutoVR.SealCombat.Editor.RpgHandPoseChecks.Run()), ref failures);
        if (failures != 0) { EditorApplication.Exit(1); return; }
        SessionState.SetBool(PlayRequest, true);
        EditorApplication.EnterPlaymode();
    }

    static void VerifyPlay()
    {
        if (!Application.isPlaying || !SessionState.GetBool(PlayRequest, false)) return;
        SessionState.SetBool(PlayRequest, false);
        int failures = 0;
        Case("隔离场没有活动 XR", () => {
            var devices = new System.Collections.Generic.List<UnityEngine.XR.XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(devices);
            Require(devices.TrueForAll(device => !device.running), "不能启动桌面 XR");
        }, ref failures);
        Case("剑指根对切换帧不扫伤或发波", SwordPairChange, ref failures);
        Case("火球原轨迹组", () => Debug.Log("[PICO A] Throw " + NarutoVR.SealCombat.Editor.HandThrowChecks.Run()), ref failures);
        Case("火球原辅助评分组", () => Debug.Log("[PICO A] Assisted " + NarutoVR.SealCombat.Editor.ScoredThrowChecks.Run()), ref failures);
        Case("正式飞炎、龙火入口与伤害", NarutoVR.SealCombat.Editor.BreathSkillChecks.Run, ref failures);
        Case("武器共享槽位、护盾和配置", () => Debug.Log("[PICO A] Effects " + NarutoVR.SealCombat.Editor.SkillEffectConfigurationChecks.Run()), ref failures);
        EditorApplication.Exit(failures == 0 ? 0 : 1);
    }

    static int RunCases()
    {
        int failures = 0;
        Case("短失追保住已确认律印", () => Sequence(true, .1, false, false, 1), ref failures);
        Case("Quest 保留原方案", () => Sequence(false, .1, false, false, 0), ref failures);
        Case("长失追须重新起印", () => Sequence(true, .24, false, false, 0), ref failures);
        Case("输入独占取消前缀", () => Sequence(true, .1, true, false, 0), ref failures);
        Case("同一观测不能累计规印", () => Sequence(true, .1, false, true, 0), ref failures);
        Case("有效拇食在无关指缺失后仍可释放", ThrowChannels, ref failures);
        Case("掌向不能依赖小指根单点", PalmChannels, ref failures);
        Case("食指射线、捏合和握拳互斥", PointingChannels, ref failures);
        Case("火球辅助动作不借用另一握持通道", AssistedGripProof, ref failures);
        Case("刀轴由实测掌和另一指根对保持", SwordAxes, ref failures);
        Case("龙火已认印后短失追不误取消", () => DragonApproach(true, .10, false, 1), ref failures);
        Case("龙火明确分开双腕及时解除", () => DragonApproach(true, .10, true, 0), ref failures);
        Case("龙火 Quest 原确认条件", () => DragonApproach(false, .10, false, 0), ref failures);
        Case("龙火长失追不能从旧手势喷出", () => DragonApproach(true, .20, false, 0), ref failures);
        Debug.Log($"[PICO A] failures={failures}");
        return failures;
    }

    static void Case(string label, Action check, ref int failures)
    {
        try { check(); Debug.Log("[PICO A] PASS " + label); }
        catch (Exception e) { failures++; Debug.LogError($"[PICO A] FAIL {label}: {e.GetBaseException().Message}"); }
    }

    static void Require(bool pass, string message)
    {
        if (!pass) throw new InvalidOperationException(message);
    }

    static void Sequence(bool pico, double gap, bool blocked, bool repeatEnd, int expected)
    {
        var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/ScriptableObjects/技能定义配置/飞炎术.asset");
        var first = AssetDatabase.LoadAssetAtPath<SealProfile>("Assets/ScriptableObjects/手印识别配置/律印.asset");
        var second = AssetDatabase.LoadAssetAtPath<SealProfile>("Assets/ScriptableObjects/手印识别配置/规印.asset");
        var engine = new SkillMatchEngine(new[] { skill });
        int activations = 0, version = 0;
        engine.TryActivate = _ => { activations++; return true; };
        engine.Tick(10);
        engine.Voice(skill.phrase, 10, 10);
        void Emit(double now, int shape, bool tracked = true, bool suppress = false, double? observed = null)
        {
            version++;
            HandSnapshot Hand(bool valid) => new HandSnapshot { connected = true, tracked = valid, fresh = valid,
                observedAt = observed ?? now, highConfidence = !pico, version = version };
            SealScore Score(SealProfile profile, float value) => new SealScore { profile = profile, score = value,
                coverage = 1, picoApplied = pico, picoMinimumCoverage = .6f };
            engine.Tick(now);
            engine.Observe(new SealFrame { time = now, left = Hand(true), right = Hand(tracked) },
                new[] { Score(first, shape == 0 ? .96f : .1f), Score(second, shape == 1 ? .96f : .1f) }, suppress);
        }
        for (int i = 1; i <= 6; ++i) Emit(10 + i * .02, 0);
        Require(engine.NextSeal(skill.skillId) == "规印", "律印未完成前置校验");
        for (int i = 1; i < Math.Round(gap / .02); ++i) Emit(10.12 + i * .02, 1, false, blocked);
        Require(activations == 0, "缺测间不允许发射");
        double endStart = 10.12 + gap;
        for (int i = 0; i < 6; ++i) Emit(endStart + i * .02, 1, observed: repeatEnd ? endStart : (double?)null);
        int completed = activations;
        Require(completed == expected, $"实际发射 {completed}，期望 {expected}；下一印 {engine.NextSeal(skill.skillId)}");
        for (int i = 6; i < 16; ++i) Emit(endStart + i * .02, 1);
        Require(activations == (repeatEnd && pico ? 1 : completed), "续持或重复帧不能再发射");
    }

    static void ThrowChannels()
    {
        var hand = new HandSnapshot { connected = true, tracked = true, fresh = true, observedAt = 10 };
        void Joint(Oculus.Interaction.Input.HandJointId id, Vector3 value)
        {
            hand.jointValid[(int)id] = true;
            hand.joints[(int)id] = new Pose(value, Quaternion.identity);
        }
        Joint(Oculus.Interaction.Input.HandJointId.HandWristRoot, Vector3.zero);
        Joint(Oculus.Interaction.Input.HandJointId.HandThumbTip, new Vector3(.05f, 0, .1f));
        Joint(Oculus.Interaction.Input.HandJointId.HandIndexTip, new Vector3(-.05f, 0, .1f));
        var method = typeof(ThrowGripSample).GetMethod("Read", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        var args = new object[] { hand, null, default(OfficialHandPoseDetector.Result), new HandThrowSettings(), 10d, .15d, 0d };
        ThrowGripSample Read(bool local)
        {
            var selected = method.GetParameters().Length == args.Length ? args : new object[] { args[0], args[1], args[2], args[3], args[4], args[5], args[6], local };
            return (ThrowGripSample)method.Invoke(null, selected);
        }
        Require(!Read(false).pinchValid, "保留 Quest 整手规则");
        Require(Read(true).pinchValid && Read(true).pinchOpen, "真实拇食分离应可识别");
        hand.jointValid[(int)Oculus.Interaction.Input.HandJointId.HandThumbTip] = false;
        Require(!Read(true).pinchValid && !Read(true).pinchOpen, "未知不能视作松手");
    }

    static void PalmChannels()
    {
        var hand = new HandSnapshot();
        void Joint(Oculus.Interaction.Input.HandJointId id, Vector3 value)
        {
            hand.jointValid[(int)id] = true;
            hand.joints[(int)id] = new Pose(value, Quaternion.identity);
        }
        Joint(Oculus.Interaction.Input.HandJointId.HandWristRoot, Vector3.zero);
        Joint(Oculus.Interaction.Input.HandJointId.HandIndex1, new Vector3(-.024f, 0, .07f));
        Joint(Oculus.Interaction.Input.HandJointId.HandRing1, new Vector3(.018f, 0, .07f));
        Require(!SealFeatureExtractor.PalmNormal(hand, false, out _), "R3 原掌向需要小指根");
        var method = typeof(SealFeatureExtractor).GetMethod("TryPicoPalmAxes", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        var args = new object[] { hand, Vector3.zero, Vector3.zero, 0 };
        Require(method != null && (bool)method.Invoke(null, args) && ((Vector3)args[2]).sqrMagnitude > .9f,
            "腕 + 食指根 + 无名指根应构成同一手掌的有效掌面");
        hand.jointValid[(int)Oculus.Interaction.Input.HandJointId.HandRing1] = false;
        Require(!(bool)method.Invoke(null, args), "单指根不能推造掌面");
    }

    static void PointingChannels()
    {
        var shape = new OfficialHandPoseDetector.Result(false, false, "", valid: true, navigationPointing: true);
        var input = new PlayerHandObservation { rightIndexRayValid = true };
        Require(PlayerInputController.PicoIndexPointing(shape, input), "实测食指和折指证据足以指向");
        input.pinchValid = true; input.pinchDistance = .019f;
        Require(!PlayerInputController.PicoIndexPointing(shape, input), "捏合时不选点");
        input.pinchDistance = .04f;
        var contradictory = new OfficialHandPoseDetector.Result(false, false, "", closed: true, valid: true, navigationPointing: true);
        Require(!PlayerInputController.PicoIndexPointing(contradictory, input), "握拳不能同时选点");
        input.rightIndexRayValid = false;
        Require(!PlayerInputController.PicoIndexPointing(shape, input), "缺方向不可选点");
    }

    static void AssistedGripProof()
    {
        var settings = new HandThrowSettings();
        settings.assisted.enabled = true;
        var intent = new HandThrowIntentState(settings);
        for (int i = 0; i < 15; ++i)
        {
            double t = 10 + i * .02;
            intent.Process(Vector3.forward * .35f, Vector3.zero, Vector3.forward,
                new ThrowGripSample { observed = t, localEvidence = true, pinchClosed = true, pinchValid = true }, t);
        }
        Require(intent.Armed, "连续捏合先完成准备");
        var result = intent.Process(Vector3.forward * .40f, Vector3.zero, Vector3.forward,
            new ThrowGripSample { observed = 10.30, localEvidence = true, fistValid = true, fistOpen = true }, 10.30);
        Require(!intent.Armed && result.kind == AssistedThrowKind.None, "缺失原捏合时张掌的独立通道不能成为辅助发射证据");
    }

    static void SwordAxes()
    {
        var root = new GameObject("Sword axes fixture");
        try
        {
            var lab = root.AddComponent<NarutoVR.SealLab.SealLab>();
            lab.recordingOrigin = root.transform;
            var controller = root.AddComponent<SkillController>();
            controller.lab = lab;
            controller.HandInputClock = () => 10;
            var frame = new SealFrame();
            var hand = frame.right;
            hand.tracked = hand.connected = hand.fresh = true;
            hand.observedAt = 10;
            typeof(NarutoVR.SealLab.SealLab).GetProperty("Frame").SetValue(lab, frame);
            void Add(HandJointId id, float x, float z)
            {
                int slot = (int)id;
                hand.jointValid[slot] = true;
                hand.joints[slot] = new Pose(new Vector3(x, 0, z), Quaternion.identity);
            }
            Add(HandJointId.HandWristRoot, 0, 0);
            Add(HandJointId.HandPalm, 0, .045f);
            Add(HandJointId.HandIndex1, -.025f, .075f);
            Add(HandJointId.HandRing1, .012f, .070f);
            Add(HandJointId.HandPinky1, .025f, .075f);
            Require(controller.TryGetSwordGrip(true, out var full, out _, out _, out _, out _, out int fullPair), "标准持剑");
            hand.jointValid[(int)HandJointId.HandPinky1] = false;
            Require(controller.TryGetSwordGrip(true, out var partial, out _, out _, out _, out _, out int partialPair),
                "真实掌和替代指根对允许持剑");
            Require(fullPair != partialPair && Vector3.Distance(full.position, partial.position) < .001f &&
                Quaternion.Angle(full.rotation, partial.rotation) < 12, "换指根不翻轴或重设握点");
            hand.jointValid[(int)HandJointId.HandRing1] = false;
            Require(!controller.TryGetSwordGrip(true, out _, out _, out _, out _, out bool wristOK, out _) && wristOK,
                "腕和单指根只能停留于已有预测，不能形成新挥击");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    static void SwordPairChange()
    {
        var root = new GameObject("Sword pair switch fixture");
        var controller = root.AddComponent<SkillController>();
        try
        {
            var lab = root.AddComponent<NarutoVR.SealLab.SealLab>();
            lab.recordingOrigin = root.transform;
            controller.lab = lab;
            controller.playerRoot = root.transform;
            controller.head = new GameObject("fixture head").transform;
            controller.head.SetParent(root.transform);
            controller.head.localPosition = new Vector3(0, 1.7f, 0);
            double time = 40;
            controller.GameClock = () => time;
            controller.HandInputClock = () => time;
            var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/ScriptableObjects/雷光剑配置/雷光剑.asset");
            controller.BindDefinitions(new[] { skill });
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var update = typeof(SkillController).GetMethod("LateUpdate", flags);
            void Frame(float x, bool little, bool alternate, bool advance = true)
            {
                if (advance) time += .02;
                var frame = new SealFrame();
                var hand = frame.right;
                hand.tracked = hand.fresh = hand.connected = true;
                hand.observedAt = time;
                void Joint(HandJointId id, float dx, float z)
                {
                    int i = (int)id;
                    hand.jointValid[i] = true;
                    hand.joints[i] = new Pose(new Vector3(x + dx, 1.3f, z), Quaternion.identity);
                }
                Joint(HandJointId.HandWristRoot, 0, .45f);
                Joint(HandJointId.HandPalm, 0, .49f);
                Joint(HandJointId.HandIndex1, -.03f, .53f);
                if (little) Joint(HandJointId.HandPinky1, .03f, .53f);
                if (alternate) Joint(HandJointId.HandRing1, .018f, .525f);
                typeof(NarutoVR.SealLab.SealLab).GetProperty("Frame").SetValue(lab, frame);
                update.Invoke(controller, null);
            }
            Frame(0, true, true);
            Require(controller.TryCast(skill), "正式武器资产正确创建");
            for (int i = 0; i < 18; i++) Frame(0, true, true);
            var cast = typeof(SkillController).GetField("rightHandEffect", flags).GetValue(controller);
            var type = cast.GetType();
            int Swings() => (int)type.GetField("swingNumber", flags).GetValue(cast);
            Frame(.12f, false, true);
            Frame(.20f, true, true, advance: false);
            Require(Swings() == 0 && type.GetField("strike", flags).GetValue(cast) == null, "一次切换和重复样本不能发出伤害");
            Frame(.12f, true, true);
            Require(Swings() == 0, "恢复原指根时不反向补扫");
        }
        finally
        {
            controller.ClearAll();
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    static void DragonApproach(bool pico, double dropout, bool separate, int expected)
    {
        var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>("Assets/ScriptableObjects/技能定义配置/龙火之术.asset");
        var seal = AssetDatabase.LoadAssetAtPath<SealProfile>("Assets/ScriptableObjects/手印识别配置/律印.asset");
        Require(skill.castCondition == SkillCastCondition.SealNearMouth && skill.sealReleaseWristDistance > .1f, "正式龙火接线需先已认印再靠嘴");
        bool atMouth = false;
        int casts = 0, version = 0;
        var engine = new SkillMatchEngine(new[] { skill }) {
            TryActivate = _ => { casts++; return true; },
            IsCastConditionMet = _ => atMouth,
        };
        engine.Tick(20);
        engine.Voice(skill.phrase, 20, 20);
        void Emit(double t, bool fresh, float rightWrist)
        {
            int wrist = (int)HandJointId.HandWristRoot;
            ++version;
            HandSnapshot Hand(bool valid, float x)
            {
                var hand = new HandSnapshot { connected = true, tracked = valid, fresh = valid, highConfidence = !pico, observedAt = t, version = version };
                hand.jointValid[wrist] = valid;
                hand.joints[wrist] = new Pose(Vector3.right * x, Quaternion.identity);
                return hand;
            }
            engine.Tick(t);
            engine.Observe(new SealFrame { time = t, left = Hand(true, 0), right = Hand(fresh, rightWrist) },
                new[] { new SealScore { profile = seal, score = .96f, coverage = 1, picoApplied = pico, picoMinimumCoverage = .6f } });
        }
        for (int i = 1; i <= 6; ++i) Emit(20 + i * .02, true, .06f);
        Require(engine.PendingSkillId == skill.skillId && casts == 0, "龙火进入靠嘴等待");
        atMouth = true;
        for (int i = 1; i < Math.Round(dropout / .02); ++i) Emit(20.12 + i * .02, false, .06f);
        Require(casts == 0, "失追期间没有喷发");
        Emit(20.12 + dropout, true, separate ? skill.sealReleaseWristDistance + .03f : .06f);
        Require(casts == expected, $"实际喷发 {casts}，期望 {expected}");
    }
}
