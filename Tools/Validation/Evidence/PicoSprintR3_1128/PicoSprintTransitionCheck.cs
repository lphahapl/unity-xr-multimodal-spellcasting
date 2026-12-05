#if UNITY_EDITOR
using System;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class PicoSprintTransitionCheck
{
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        try
        {
            Test();
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogError("[PICO Sprint Check] " + error);
            EditorApplication.Exit(1);
        }
    }

    static void Test()
    {
        using var fixture = new Fixture();
        fixture.Feed("fist", 12);
        Require(fixture.Distance < .001f, "原地握拳不启动快跑");
        fixture.Reset();
        fixture.Feed("point", 10);
        float walked = fixture.Distance;
        Require(walked > .15f, "食指确实通过移动入口走过地面");
        fixture.Feed("fist", 5);
        Require(fixture.Distance - walked > .20f, "迅速握拳进入加速");
        fixture.Reset();
        fixture.Feed("point", 10);
        walked = fixture.Distance;
        fixture.Feed("transition", 12);
        Require(Mathf.Abs(fixture.Distance - walked) < .001f, "240ms 收指过渡保持静止");
        fixture.Feed("fist", 5);
        Debug.Log($"[PICO Sprint Check] 240ms transition measured {fixture.Distance - walked:F4}m in 100ms. {fixture.Motion.Status}");
        Require(fixture.Distance - walked > .20f, "连续有腕证据的 240ms 收指后可快跑");
        fixture.Reset();
        fixture.Feed("point", 10);
        walked = fixture.Distance;
        fixture.Feed("pointNoRay", 1);
        fixture.Feed("transition", 6);
        fixture.Feed("fist", 5);
        Require(fixture.Distance - walked > .20f, "收指过渡时短暂无有效射线不会丢掉已建立的跑步资格");
        fixture.Reset();
        fixture.Feed("point", 10);
        walked = fixture.Distance;
        fixture.Feed("transition", 30);
        fixture.Feed("fist", 5);
        Require(Mathf.Abs(fixture.Distance - walked) < .001f, "过长的收指过渡不能迟到起跑");
        fixture.Reset();
        fixture.Feed("point", 10);
        walked = fixture.Distance;
        fixture.Feed("loss", 2);
        fixture.Feed("fist", 5);
        Require(Mathf.Abs(fixture.Distance - walked) < .001f, "整手失追恢复后拳头不能自行起跑");
        fixture.Reset();
        fixture.Feed("point", 10);
        walked = fixture.Distance;
        fixture.Feed("open", 2);
        fixture.Feed("fist", 5);
        Require(Mathf.Abs(fixture.Distance - walked) < .001f, "张手后需要重新走再握拳");
        fixture.Reset();
        fixture.Feed("point", 10);
        walked = fixture.Distance;
        fixture.Feed("lowered", 2);
        fixture.Feed("fist", 5);
        Require(Mathf.Abs(fixture.Distance - walked) < .001f, "放腕后需要重新走再握拳");
        fixture.Reset();
        fixture.Feed("point", 10);
        walked = fixture.Distance;
        fixture.Feed("fist", 5, blocked: true);
        fixture.Feed("fist", 5);
        Require(Mathf.Abs(fixture.Distance - walked) < .001f, "界面持有期间及其刚关闭时拳头不自行起跑");
        fixture.Reset();
        fixture.Feed("point", 10);
        walked = fixture.Distance;
        fixture.Feed("fist", 4, seal: true);
        Require(Mathf.Abs(fixture.Distance - walked) < .001f && fixture.Motion.SealProtectionActive, "双手结印保护盖过快跑");
        fixture.Reset();
        fixture.Feed("point", 10);
        walked = fixture.Distance;
        fixture.Feed("fist", 5, vertical: true);
        Require(fixture.Distance - walked > .20f, "腕高足够时竖拳沿已确定的行走方向");
        fixture.Reset();
        fixture.Feed("point", 10, pico: false);
        walked = fixture.Distance;
        fixture.Feed("transition", 12, pico: false);
        fixture.Feed("fist", 5, pico: false);
        Require(Mathf.Abs(fixture.Distance - walked) < .001f, "Quest 的原过渡时间保持有效");
        fixture.Reset();
        fixture.Feed("point", 10);
        fixture.Floor.SetActive(false);
        walked = fixture.Distance;
        fixture.Feed("fist", 5);
        Require(Mathf.Abs(fixture.Distance - walked) < .001f, "缺地面时有握拳也不产生位移");
        fixture.Reset();
        fixture.Feed("point", 10);
        walked = fixture.Distance;
        fixture.PlaceWall();
        fixture.Feed("fist", 5);
        Require(fixture.Distance - walked < .10f, "真实碰撞墙遮住跑线，已确认握拳也不能穿墙");
        Debug.Log("[PICO Sprint Check] PASS");
    }

    static void Require(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
        Debug.Log("[PICO Sprint Check] OK " + detail);
    }

    sealed class Fixture : IDisposable
    {
        const int Layer = 30;
        readonly GameObject root = new("Isolated PICO sprint check");
        readonly Transform rig;
        readonly Transform head;
        double now = 20;
        public GameObject Floor { get; }
        public RpgLocomotionController Motion { get; }
        public float Distance => rig.position.z;

        public Fixture()
        {
            Floor = new GameObject("Flat floor") { layer = Layer };
            Floor.transform.SetParent(root.transform);
            Floor.transform.position = new Vector3(0, -.1f, 0);
            Floor.AddComponent<BoxCollider>().size = new Vector3(20, .2f, 20);
            rig = new GameObject("Rig").transform;
            rig.SetParent(root.transform);
            head = new GameObject("Head").transform;
            head.SetParent(rig);
            head.localPosition = Vector3.up * 1.6f;
            Motion = rig.gameObject.AddComponent<RpgLocomotionController>();
            Motion.rigRoot = rig;
            Motion.head = head;
            Motion.floorLayers = 1 << Layer;
            Motion.obstacleLayers = 1 << Layer;
            Motion.encounterModesEnabled = true;
            Motion.exploreSpeed = 1.25f;
            Motion.sprintMultiplier = 1.8f;
            Motion.SetEncounterCombat(false);
            Physics.SyncTransforms();
        }

        public void Reset()
        {
            Floor.SetActive(true);
            rig.position = Vector3.zero;
            now += 1;
            Motion.ResetInput();
            Physics.SyncTransforms();
        }

        public void PlaceWall()
        {
            var wall = new GameObject("Wall near sprint start") { layer = Layer };
            wall.transform.SetParent(root.transform);
            wall.transform.position = rig.position + new Vector3(0, .7f, .30f);
            wall.AddComponent<BoxCollider>().size = new Vector3(2, 1.4f, .05f);
            Physics.SyncTransforms();
        }

        public void Feed(string pose, int count, bool pico = true, bool blocked = false, bool seal = false, bool vertical = false)
        {
            for (int sample = 0; sample < count; sample++)
            {
                now += .02;
                var wrist = head.position + new Vector3(-.25f, pose == "lowered" ? -.9f : -.4f, .30f);
                var frame = new NavigationHandInput
                {
                    leftObserved = now, rightObserved = now, leftValid = pose != "loss", rightValid = seal,
                    leftWrist = wrist, rightWrist = wrist + Vector3.right * .10f,
                    leftIndex = wrist + Vector3.forward * .08f, leftPointing = pose == "point" || pose == "pointNoRay",
                    leftNavigationPointing = pose == "point", leftRayValid = pose == "point",
                    leftRayDirection = Vector3.forward, leftRayOrigin = wrist,
                    leftPartialEvidence = pico, leftClosed = pose == "fist", leftOpen = pose == "open",
                    leftPoseUnconfirmed = pose == "transition",
                    leftFistDirection = vertical ? Vector3.up : Vector3.forward
                };
                Motion.ProcessInput(frame, false, blocked, now);
                Physics.SyncTransforms();
            }
        }

        public void Dispose() => Object.DestroyImmediate(root);
    }
}
#endif
