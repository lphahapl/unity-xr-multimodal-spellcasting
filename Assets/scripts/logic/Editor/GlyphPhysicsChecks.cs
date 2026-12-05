using System;
using NarutoVR.SealCombat.Rpg;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    public static class GlyphPhysicsChecks
    {
        public static void Run()
        {
            bool stepDynamics = Application.isPlaying;
            var scene = stepDynamics
                ? SceneManager.CreateScene("千钧符独立物理回归_" + Guid.NewGuid().ToString("N"),
                    new CreateSceneParameters(LocalPhysicsMode.Physics3D))
                : EditorSceneManager.NewPreviewScene();
            var settings = ScriptableObject.CreateInstance<QianjunEffectDefinition>();
            GlyphEffectInstance effect = null;
            int checks = 0;
            const float dt = .02f;
            void Check(bool value, string label)
            {
                if (!value) throw new InvalidOperationException("千钧符物理：" + label);
                ++checks;
            }
            GameObject Item(string name, Vector3 position)
            {
                var item = new GameObject(name);
                SceneManager.MoveGameObjectToScene(item, scene);
                item.transform.position = position;
                return item;
            }
            try
            {
                CheckWalkingTether(scene, settings, Check, stepDynamics);
                Vector3 origin = new Vector3(23, 7, 18);
                var player = Item("试验持笔人", origin);
                var context = new GlyphEffectContext {
                    owner = player.transform, hand = origin, tip = origin, body = origin,
                    forward = Vector3.forward, tracked = true, observed = 3
                };
                var rock = Item("试验石块", origin + Vector3.forward * 2);
                rock.AddComponent<BoxCollider>();
                var heavy = rock.AddComponent<GlyphHeavyBody>();
                var body = heavy.Body;
                body.mass = 4;
                var wall = Item("不受符力的遮挡", origin + Vector3.forward);
                wall.AddComponent<BoxCollider>().size = new Vector3(1, 1, .1f);
                Physics.SyncTransforms();
                effect = settings.Begin(context);
                effect.Tick(context, dt);
                Check(!player.GetComponentInChildren<LineRenderer>(), "实墙阻挡锁定");

                wall.transform.SetParent(player.transform, true);
                Physics.SyncTransforms();
                context.observed += dt;
                effect.Tick(context, dt);
                var line = player.GetComponentInChildren<LineRenderer>();
                Check(line && line.enabled, "忽略玩家自身碰撞体并创建一条线");
                Vector3 localHit = rock.transform.InverseTransformPoint(line.GetPosition(1));
                Check((localHit - new Vector3(0, 0, -.5f)).magnitude < .002f, "线端在笔尖命中的表面");

                Vector3 Step(Vector3 handTravel, Vector3 bodyTravel)
                {
                    Vector3 before = body.GetAccumulatedForce(dt);
                    context.hand += handTravel;
                    context.body += bodyTravel;
                    context.observed += dt;
                    effect.Tick(context, dt);
                    effect.FixedTick(dt);
                    return body.GetAccumulatedForce(dt) - before;
                }
                Check(Step(Vector3.forward * .015f, Vector3.zero).z > 0, "手前推向自由刚体施加正向力");
                Check(Step(Vector3.back * .015f, Vector3.zero).z < 0, "手回拉向自由刚体施加反向力");
                Check(Step(Vector3.zero, Vector3.zero).sqrMagnitude < .0001f, "持笔手静止无持续施力");
                Check(Step(Vector3.forward * .012f, Vector3.forward * .012f).sqrMagnitude < .0001f, "身体和手一起靠近时绳松、不推石块");
                Check(Step(Vector3.right * .008f, Vector3.zero).sqrMagnitude < .0001f, "手沿切向轻晃不推石块");
                Step(Vector3.left * .008f, Vector3.zero);
                heavy.localAxis = Vector3.right;
                Check(Step(Vector3.forward * .015f, Vector3.zero).sqrMagnitude < .0001f, "垂直于导轨的牵引被投影掉");
                heavy.localAxis = new Vector3(1, 0, 1);
                Vector3 diagonal = Step(Vector3.forward * .015f, Vector3.zero);
                Check(diagonal.z > 0 && Mathf.Abs(diagonal.x - diagonal.z) < .001f, "沿指定的局部斜轴施力");

                heavy.localAxis = Vector3.zero;
                body.linearVelocity = Vector3.zero;
                Vector3 rightDrag = Vector3.zero;
                for (int i = 0; i < 4; ++i) rightDrag = Step(Vector3.right * .01f, Vector3.zero);
                Check(rightDrag.x > 20f && Mathf.Abs(rightDrag.z) < rightDrag.x * .1f, "持续右移持笔手产生明显向右水平拉动");
                Vector3 leftDrag = Vector3.zero;
                for (int i = 0; i < 4; ++i) leftDrag = Step(Vector3.left * .01f, Vector3.zero);
                Check(leftDrag.x < -20f && Mathf.Abs(leftDrag.z) < Mathf.Abs(leftDrag.x) * .1f, "持续左移持笔手产生明显向左水平拉动");
                heavy.localAxis = Vector3.forward;
                Vector3 blockedLateral = Vector3.zero;
                for (int i = 0; i < 4; ++i) blockedLateral = Step(Vector3.right * .01f, Vector3.zero);
                Check(Mathf.Abs(blockedLateral.x) < .0001f && Mathf.Abs(blockedLateral.y) < .0001f, "存在前向导轨约束时横向分量仍被投影掉");
                heavy.localAxis = Vector3.zero;

                context.forward = Vector3.left;
                rock.transform.SetPositionAndRotation(rock.transform.position + Vector3.right, Quaternion.Euler(0, 37, 0));
                Step(Vector3.zero, Vector3.zero);
                Check((line.GetPosition(1) - rock.transform.TransformPoint(localHit)).sqrMagnitude < .000001f, "移开笔尖后线端跟随表面旋转和平移");
                Check(line.GetPosition(0) == context.hand, "线起点是持笔手");
                var beforeLoss = body.GetAccumulatedForce(dt);
                context.hand += Vector3.forward * .02f;
                context.observed += dt;
                effect.Tick(context, dt);
                context.tracked = false;
                effect.Tick(context, dt);
                effect.FixedTick(dt);
                Check(line.enabled && body.GetAccumulatedForce(dt) == beforeLoss, "整帧失追时保留锁点与连线、立即丢弃未执行的力");
                context.tracked = true;
                Check(Step(Vector3.back * .09f, Vector3.zero).sqrMagnitude < .0001f, "重新追踪以新基线恢复");

                var velocity = body.linearVelocity;
                effect.End();
                effect.End();
                Check(effect.IsComplete && (!line || !line.enabled), "可重复断线并移除连线");
                Check(!body.isKinematic && body.useGravity && body.linearVelocity == velocity, "断线保留重力、刚体速度");
                CheckBallastDockingAndSafetyBridge(scene, Check);
                CheckQianjunAssetReachAndBasketDistance(scene, Check);
                if (stepDynamics)
                {
                    CheckSimulatedMotion(scene, settings, Check);
                    CheckLateralMotionAndBraking(scene, settings, Check);
                    CheckLongHaul(scene, settings, Check);
                }
                Debug.Log($"GlyphPhysicsChecks PASS {checks}");
            }
            finally
            {
                effect?.End();
                Object.DestroyImmediate(settings);
                if (stepDynamics) SceneManager.UnloadSceneAsync(scene);
                else EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        static void CheckWalkingTether(Scene scene, QianjunEffectDefinition settings, Action<bool, string> check, bool simulate)
        {
            const float dt = .02f;
            var owner = new GameObject("走动牵绳试验_玩家");
            var stone = new GameObject("走动牵绳试验_重物");
            SceneManager.MoveGameObjectToScene(owner, scene);
            SceneManager.MoveGameObjectToScene(stone, scene);
            Vector3 start = new Vector3(2, 4, -12);
            owner.transform.position = start;
            stone.transform.position = start + Vector3.forward * 2;
            stone.AddComponent<BoxCollider>();
            var heavy = stone.AddComponent<GlyphHeavyBody>();
            var body = heavy.Body;
            body.mass = 4;
            body.useGravity = false;
            Physics.SyncTransforms();
            var context = new GlyphEffectContext {
                owner = owner.transform, body = start, hand = start, tip = start, observed = 1,
                forward = Vector3.forward, tracked = true, bodyTracked = true
            };
            var effect = settings.Begin(context);
            Vector3 Advance(float bodyZ, float handZ)
            {
                context.body += Vector3.forward * bodyZ;
                context.hand += Vector3.forward * handZ;
                context.observed += dt;
                effect.Tick(context, dt);
                var before = body.GetAccumulatedForce(dt);
                effect.FixedTick(dt);
                return body.GetAccumulatedForce(dt) - before;
            }
            try
            {
                effect.Tick(context, dt);
                var line = owner.GetComponentInChildren<LineRenderer>();
                check(line && line.enabled, "走动试验锁住初始表面锚点");
                context.forward = Vector3.back;
                stone.transform.position += Vector3.up * .45f;
                context.hand.y += .04f;
                context.body.y += .04f;
                check(Advance(0,0).sqrMagnitude < .0001f, "上下台阶时头手一起升降，不沿倾斜绳路产生额外手势力");
                context.body.y += .02f;
                check(Advance(0,0).sqrMagnitude < .0001f, "持笔手未动时单独抬头不产生手势力");
                stone.transform.position -= Vector3.up * .45f;
                context.hand = context.body = start;
                context.rebaseHand = true;
                Advance(0,0);
                context.rebaseHand = false;
                var pull = Vector3.zero;
                for (int i = 0; i < 10; ++i) pull = Advance(-.02f, -.02f);
                check(pull.z < -1f && pull.magnitude <= settings.maxForce + .01f, "背离重物行走拉紧绳索并施加有限张力");
                check(effect.IsTethered && !effect.IsComplete, "转身后仍是同一段锁绳");
                check(Advance(0, 0).z < -1f, "停下时仍绷紧的绳继续拉向玩家");
                heavy.localAxis = Vector3.right;
                check(Advance(0, 0).sqrMagnitude < .0001f, "走动的绳力也服从石块指定的导轨");
                heavy.localAxis = Vector3.zero;
                Vector3 combined = Advance(-.02f, -.08f);
                check(combined.z < pull.z && combined.magnitude <= settings.maxForce + .01f,
                    "手再回拉会增加牵引，两者合力仍受同一个最大力约束");
                context.tracked = false;
                var lastHand = line.GetPosition(0);
                var before = Advance(-.04f, 0);
                check(before.z < -1 && Vector3.Distance(line.GetPosition(0), lastHand + Vector3.back * .04f) < .0001f,
                    "手失追后仅通过可靠的身体位移继续牵引，线起点随身体移动");
                float estimatedHandY = line.GetPosition(0).y;
                context.body.y += .06f;
                Advance(0, 0);
                check(Mathf.Abs(line.GetPosition(0).y - estimatedHandY) < .0001f,
                    "遮手时上下动头不会改变估算握点高度");
                context.bodyTracked = false;
                check(Advance(-.03f, 0).sqrMagnitude < .0001f && effect.IsTethered, "双重失追停止力并保留原锁点");
                context.tracked = context.bodyTracked = true;
                check(Advance(0, -.18f).sqrMagnitude < .0001f && effect.IsTethered, "全失追后首帧重建绳长且不补力");
                check(Advance(0, 0).sqrMagnitude < .0001f, "恢复后静止没有旧拉力");
                check(Advance(.1f,.1f).sqrMagnitude < .0001f, "人和手一起走近产生松绳，不会把石块顶走");
                context.hand += Vector3.back * .015f;
                context.observed += dt;
                effect.Tick(context, dt);
                var beforeSwap = body.GetAccumulatedForce(dt);
                context.rebaseHand = true;
                context.hand += Vector3.forward * .09f;
                effect.Tick(context, dt);
                effect.FixedTick(dt);
                check(body.GetAccumulatedForce(dt) == beforeSwap, "同一观测切换握点会丢弃旧冲量，不把位置差算成手势力");
                context.rebaseHand = false;
                check(Advance(0, -.01f).z < 0, "切换握点后新的真实手势仍然拉动重物");
                check(Advance(-2.5f,-2.5f).sqrMagnitude < .0001f && Advance(0,0).sqrMagnitude < .0001f,
                    "玩家传送后绳长重设，随后无迟发冲量");
                if (simulate)
                {
                    // 上述检查读取物理引擎内的待加力。清空后单独验证走路和手遮挡的真实位移。
                    var world = scene.GetPhysicsScene();
                    world.Simulate(dt);
                    body.linearVelocity = Vector3.zero;
                    float initialZ = body.position.z;
                    context.tracked = false;
                    for (int i = 0; i < 28; ++i) { Advance(-.018f, 0); world.Simulate(dt); }
                    check(body.position.z < initialZ - .06f && body.linearVelocity.z < -.1f,
                        "持笔手暂时不可见时向后走，物理步进实际拖动重物");
                    context.tracked = true;
                    context.rebaseHand = true;
                    float speedBefore = body.linearVelocity.magnitude;
                    Advance(0, -.49f);
                    world.Simulate(dt);
                    check(body.linearVelocity.magnitude <= speedBefore + settings.maxForce * dt / body.mass + .001f,
                        "重新看见手时不会把遮挡期间的位移作为额外冲量");
                    context.rebaseHand = false;
                    var obstacle = new GameObject("牵引碰撞试验墙");
                    SceneManager.MoveGameObjectToScene(obstacle, scene);
                    try
                    {
                        obstacle.transform.position = body.position + Vector3.back * .78f;
                        obstacle.AddComponent<BoxCollider>().size = new Vector3(3, 3, .1f);
                        Physics.SyncTransforms();
                        float contactZ = obstacle.transform.position.z + .05f + .5f;
                        for (int i = 0; i < 70; ++i) { Advance(-.02f, -.02f); world.Simulate(dt); }
                        check(body.position.z >= contactZ - .025f && body.position.z < contactZ + .05f,
                            "持续后退时石块被实体墙挡住");
                    }
                    finally { Object.DestroyImmediate(obstacle); }
                }
                for (int i = 0; i < 12; ++i) effect.FixedTick(dt);
                var stale = body.GetAccumulatedForce(dt);
                effect.Tick(context, dt);
                effect.FixedTick(dt);
                check(body.GetAccumulatedForce(dt) == stale, "重复过期的旧观测不会继续施力");
                effect.End();
                check(!effect.IsTethered, "主动释放后清除锁绳状态");
            }
            finally { effect.End(); Object.DestroyImmediate(owner); Object.DestroyImmediate(stone); }
        }

        static void CheckLongHaul(Scene scene, QianjunEffectDefinition settings, Action<bool, string> check)
        {
            const float dt = .02f;
            var physics = scene.GetPhysicsScene();
            var floor = new GameObject("长距离牵引试验地面");
            var owner = new GameObject("长距离牵引试验持笔人");
            var stone = new GameObject("长距离牵引试验石块");
            foreach (var obj in new[] { floor, owner, stone }) SceneManager.MoveGameObjectToScene(obj, scene);
            Vector3 origin = new Vector3(40, .50f, 0);
            floor.transform.position = origin + Vector3.down * .60f;
            var floorCollider = floor.AddComponent<BoxCollider>();
            floorCollider.size = new Vector3(5, .2f, 32);
            owner.transform.position = origin;
            stone.transform.position = origin + Vector3.forward * 2f;
            var stoneCollider = stone.AddComponent<BoxCollider>();
            var body = stone.AddComponent<GlyphHeavyBody>().Body;
            body.mass = 4.5f;
            var context = new GlyphEffectContext {
                owner = owner.transform, body = origin, hand = origin, tip = origin,
                tracked = true, bodyTracked = true, observed = 1, forward = Vector3.forward
            };
            var effect = settings.Begin(context);
            try
            {
                Physics.SyncTransforms();
                effect.Tick(context, dt);
                check(effect.IsTethered, "地面重物长距离试验取得锁点");
                var line = owner.GetComponentInChildren<LineRenderer>();
                float initialDistance = Vector3.Distance(line.GetPosition(0), line.GetPosition(1));
                context.forward = Vector3.left;
                void WalkTo(float destination)
                {
                    while (Mathf.Abs(context.body.z - destination) > .0001f)
                    {
                        float nextZ = Mathf.MoveTowards(context.body.z, destination, dt);
                        context.body.z = context.hand.z = nextZ;
                        context.observed += dt;
                        effect.Tick(context, dt);
                        effect.FixedTick(dt);
                        physics.Simulate(dt);
                    }
                }
                float CurrentDistance() => Vector3.Distance(line.GetPosition(0), line.GetPosition(1));
                WalkTo(-8f);
                float outward = CurrentDistance();
                check(body.position.z < -5f && outward < initialDistance + .55f,
                    $"拖过初始工作区仍保持绳长，手Z={context.hand.z:F2}，石块Z={body.position.z:F2}，线长={outward:F2}");
                WalkTo(7f);
                float returning = CurrentDistance();
                check(body.position.z > 4f && returning < initialDistance + .55f,
                    "玩家反向越过最初锁点后，原石块仍会被拖至另一侧");
                WalkTo(-4f);
                float groundGap = stoneCollider.bounds.min.y - floorCollider.bounds.max.y;
                check(effect.IsTethered && body.position.z < -1f && CurrentDistance() < initialDistance + .55f &&
                    Mathf.Abs(groundGap) < .04f,
                    $"再次转向后跨回起点，锁定={effect.IsTethered}，石块Z={body.position.z:F3}，离地={groundGap:F3}，线长={CurrentDistance():F3}");
                Debug.Log($"GlyphPhysicsLongHaul rest={initialDistance:F3}m, -8m={outward:F3}m, +7m={returning:F3}m, -4m={CurrentDistance():F3}m, groundGap={groundGap:F4}m");
            }
            finally
            {
                effect.End();
                Object.DestroyImmediate(owner); Object.DestroyImmediate(stone); Object.DestroyImmediate(floor);
            }
        }

        static void CheckSimulatedMotion(Scene scene, QianjunEffectDefinition settings, Action<bool, string> check)
        {
            const float dt = .02f;
            var physics = scene.GetPhysicsScene();
            check(physics.IsValid() && physics != Physics.defaultPhysicsScene, "物理步进只运行在隔离场景");

            for (int fixture = 0; fixture < 2; ++fixture)
            {
                bool constrained = fixture == 1;
                Vector3 origin = new Vector3(-12 + 5 * fixture, 5, 6);
                var owner = new GameObject("推拉运动试验_手");
                var stone = new GameObject(constrained ? "斜向导轨运动试验" : "自由推拉运动试验");
                SceneManager.MoveGameObjectToScene(owner, scene);
                SceneManager.MoveGameObjectToScene(stone, scene);
                owner.transform.position = origin;
                stone.transform.position = origin + Vector3.forward * 2;
                stone.AddComponent<BoxCollider>();
                var heavy = stone.AddComponent<GlyphHeavyBody>();
                if (constrained)
                {
                    heavy.localAxis = Vector3.forward;
                    stone.transform.rotation = Quaternion.Euler(0, 45, 0);
                }
                var body = heavy.Body;
                body.mass = 4;
                body.linearDamping = 0;
                Physics.SyncTransforms();
                var context = new GlyphEffectContext {
                    owner = owner.transform, tracked = true, hand = origin, tip = origin,
                    body = origin, forward = Vector3.forward, observed = 5
                };
                var effect = settings.Begin(context);
                try
                {
                    effect.Tick(context, dt);
                    check(owner.GetComponentInChildren<LineRenderer>(), "步进前锁定重物表面");
                    void Advance(float travel)
                    {
                        context.hand += Vector3.forward * travel;
                        context.observed += dt;
                        effect.Tick(context, dt);
                        effect.FixedTick(dt);
                        physics.Simulate(dt);
                    }
                    var start = body.position;
                    for (int i = 0; i < 4; i++) Advance(.01f);
                    var displacement = body.position - start;
                    check(displacement.z > .01f && body.linearVelocity.z > .1f, "真实物理步进产生前向位移与速度");
                    check(displacement.y < -.002f && body.linearVelocity.y < 0, "牵引时仍受重力下落");
                    if (constrained)
                        check(displacement.x > .01f && Mathf.Abs(displacement.x - displacement.z) < .001f,
                            "刚体沿旋转后的局部斜轴移动");
                    else
                        check(Mathf.Abs(displacement.x) < .001f, "自由石块沿手至命中点的方向移动");

                    for (int i = 0; i < 7; i++) Advance(-.014f);
                    float beforeFinalPull = body.position.z;
                    Advance(-.014f);
                    check(body.linearVelocity.z < -.1f && body.position.z < beforeFinalPull,
                        "真实回拉使刚体反向并向玩家靠近");
                    effect.End();
                    var released = body.linearVelocity;
                    float releaseHeight = body.position.y;
                    physics.Simulate(dt);
                    check(body.position.y < releaseHeight && body.linearVelocity.y < released.y
                        && Mathf.Abs(body.linearVelocity.z - released.z) < .001f, "断开后重力继续加速并保留水平惯性");
                    Debug.Log($"GlyphPhysicsMotion {(constrained ? "斜轨" : "自由")} push={displacement.ToString("F4")} pullVz={released.z:F4} releaseVy={released.y:F4}->{body.linearVelocity.y:F4}");
                }
                finally { effect.End(); }
            }
        }

        static void CheckBallastDockingAndSafetyBridge(Scene scene, Action<bool, string> check)
        {
            const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var basketGo = new GameObject("试验配重篮");
            SceneManager.MoveGameObjectToScene(basketGo, scene);
            basketGo.transform.position = new Vector3(120, 0, 120);
            var passenger = basketGo.AddComponent<BoxCollider>();
            passenger.isTrigger = true;
            passenger.size = new Vector3(3.2f, 2.5f, 3f);
            passenger.center = new Vector3(1.6f, 1.25f, 0f);
            var pitHost = new GameObject("A 配重槽");
            pitHost.transform.SetParent(basketGo.transform, false);
            pitHost.transform.localPosition = new Vector3(1f, 0f, 0f);
            var slotAnchor = new GameObject("中继");
            slotAnchor.transform.SetParent(pitHost.transform, false);
            var slot = new GameObject("镇石锁定中心");
            slot.transform.SetParent(slotAnchor.transform, false);
            slot.transform.localPosition = new Vector3(0f, .245f, 0f);

            var stoneGo = new GameObject("试验镇石");
            SceneManager.MoveGameObjectToScene(stoneGo, scene);
            stoneGo.transform.position = basketGo.transform.position + new Vector3(4f, .25f, 0f);
            var stoneHull = stoneGo.AddComponent<BoxCollider>();
            var stoneBody = stoneGo.AddComponent<GlyphHeavyBody>();
            stoneBody.Body.isKinematic = true;
            var stone = stoneGo.AddComponent<NarutoVR.SealCombat.Enemies.BallastStone>();

            var player = new GameObject("试验乘员");
            SceneManager.MoveGameObjectToScene(player, scene);
            player.transform.position = basketGo.transform.position + new Vector3(4f, 0f, 0f);

            var basket = basketGo.AddComponent<NarutoVR.SealCombat.Enemies.BallastBasket>();
            basket.passengerVolume = passenger;
            basket.slot = slot.transform;
            int docked = 0;
            basket.onDocked.AddListener(() => docked++);

            typeof(NarutoVR.SealCombat.Enemies.BallastStone).GetMethod("Awake", Flags).Invoke(stone, null);
            typeof(NarutoVR.SealCombat.Enemies.BallastStone).GetMethod("Drop", Flags).Invoke(stone, null);
            typeof(NarutoVR.SealCombat.Enemies.BallastBasket).GetMethod("TryBind", Flags)
                .Invoke(basket, new object[] { null, stone, player.transform, null });
            Physics.SyncTransforms();

            var fixedUpdate = typeof(NarutoVR.SealCombat.Enemies.BallastBasket).GetMethod("FixedUpdate", Flags);
            fixedUpdate.Invoke(basket, null);
            check(stoneBody.CanManipulate && !basket.Boarded, "未踏入吊篮前落地镇石也应允许千钧符锁定");

            var bridgeTf = pitHost.transform.Find("配重槽防陷踏板");
            var bridge = bridgeTf ? bridgeTf.GetComponent<BoxCollider>() : null;
            check(bridge != null && bridge.enabled && !bridge.isTrigger && Physics.GetIgnoreCollision(bridge, stoneHull),
                "配重槽防陷踏板应在平齐高度接住玩家脚底同时放行镇石");
            check(bridge.size.x <= 1.25f && bridge.size.z <= 1.25f, "防陷踏板尺寸严格不侵入周围甲板碰撞体");

            // Simulate manual push/drag to slot without MovedByGlyph == true, using widened capture tolerance.
            stoneGo.transform.position = slot.transform.position + new Vector3(.85f, .05f, -.15f);
            Physics.SyncTransforms();
            fixedUpdate.Invoke(basket, null);
            check(stone.State == NarutoVR.SealCombat.Enemies.BallastStone.Phase.Docked && docked == 1,
                "手动推入槽口的镇石在放宽承接范围内应自动吸附入槽并触发下一步");

            // Also verify interior deck docking + centered-rider clearance when rear slot is at x=2.2 (Chapter 2 geometry).
            var basket2Go = new GameObject("试验配重篮_二章几何");
            SceneManager.MoveGameObjectToScene(basket2Go, scene);
            basket2Go.transform.position = new Vector3(140, 0, 120);
            var passenger2 = basket2Go.AddComponent<BoxCollider>();
            passenger2.isTrigger = true;
            passenger2.size = new Vector3(3.2f, 2.5f, 3f);
            passenger2.center = new Vector3(1.6f, 1.25f, 0f);
            var pit2 = new GameObject("A 配重槽");
            pit2.transform.SetParent(basket2Go.transform, false);
            pit2.transform.localPosition = new Vector3(2.2f, 0f, 0f);
            var mid2 = new GameObject("中继");
            mid2.transform.SetParent(pit2.transform, false);
            var slot2 = new GameObject("镇石锁定中心");
            slot2.transform.SetParent(mid2.transform, false);
            slot2.transform.localPosition = new Vector3(0f, .245f, 0f);
            var stone2Go = new GameObject("试验镇石_二章几何");
            SceneManager.MoveGameObjectToScene(stone2Go, scene);
            stone2Go.transform.position = basket2Go.transform.position + new Vector3(1.0f, .25f, .15f);
            stone2Go.AddComponent<BoxCollider>();
            var stone2Body = stone2Go.AddComponent<GlyphHeavyBody>();
            stone2Body.Body.isKinematic = true;
            var stone2 = stone2Go.AddComponent<NarutoVR.SealCombat.Enemies.BallastStone>();
            var rig = new GameObject("试验乘员Rig");
            SceneManager.MoveGameObjectToScene(rig, scene);
            rig.transform.position = slot2.transform.position;
            var head = new GameObject("Head");
            head.transform.SetParent(rig.transform, false);
            head.transform.localPosition = Vector3.up * 1.6f;
            var loc = rig.AddComponent<RpgLocomotionController>();
            loc.rigRoot = rig.transform;
            loc.head = head.transform;
            var basket2 = basket2Go.AddComponent<NarutoVR.SealCombat.Enemies.BallastBasket>();
            basket2.passengerVolume = passenger2;
            basket2.slot = slot2.transform;
            int docked2 = 0;
            basket2.onDocked.AddListener(() => docked2++);
            typeof(NarutoVR.SealCombat.Enemies.BallastStone).GetMethod("Awake", Flags).Invoke(stone2, null);
            typeof(NarutoVR.SealCombat.Enemies.BallastStone).GetMethod("Drop", Flags).Invoke(stone2, null);
            typeof(NarutoVR.SealCombat.Enemies.BallastBasket).GetMethod("TryBind", Flags)
                .Invoke(basket2, new object[] { null, stone2, head.transform, null });
            var tryClear = typeof(NarutoVR.SealCombat.Enemies.BallastBasket).GetMethod("TryClearRiderFromSlot", Flags);
            Physics.SyncTransforms();
            bool cleared = (bool)tryClear.Invoke(basket2, new object[] { stone2.GetComponent<BoxCollider>(), loc, slot2.transform.position, loc.bodyRadius });
            check(cleared && rig.transform.position.x < slot2.transform.position.x - .5f,
                "玩家站立在后槽正中时，让位逻辑应把玩家轻移到前方空甲板而不卡死入槽");
            fixedUpdate.Invoke(basket2, null);
            check(stone2.State == NarutoVR.SealCombat.Enemies.BallastStone.Phase.Docked && docked2 == 1,
                "进入吊篮前端甲板内圈的镇石应直接承接入槽");
        }

        static void CheckLateralMotionAndBraking(Scene scene, QianjunEffectDefinition settings, Action<bool, string> check)
        {
            const float dt = .02f;
            var physics = scene.GetPhysicsScene();
            Vector3 origin = new Vector3(-24, 5, 6);
            var owner = new GameObject("左右控制物理试验_手");
            var stone = new GameObject("左右控制物理试验_石");
            SceneManager.MoveGameObjectToScene(owner, scene);
            SceneManager.MoveGameObjectToScene(stone, scene);
            owner.transform.position = origin;
            stone.transform.position = origin + Vector3.forward * 4f;
            stone.AddComponent<BoxCollider>();
            var heavy = stone.AddComponent<GlyphHeavyBody>();
            var body = heavy.Body;
            body.mass = 5f;
            body.useGravity = false;
            body.linearDamping = 0f;
            Physics.SyncTransforms();
            var context = new GlyphEffectContext {
                owner = owner.transform, tracked = true, hand = origin, tip = origin,
                body = origin, forward = Vector3.forward, observed = 8
            };
            var effect = settings.Begin(context);
            try
            {
                effect.Tick(context, dt);
                check(effect.IsTethered, "左右控制物理试验先锁住石块");
                var start = body.position;
                for (int i = 0; i < 8; ++i)
                {
                    context.hand += Vector3.right * .025f;
                    context.observed += dt;
                    effect.Tick(context, dt);
                    effect.FixedTick(dt);
                    physics.Simulate(dt);
                }
                check(body.position.x - start.x > .05f && body.linearVelocity.x > .2f,
                    $"持笔手右移应真实带动石块向右横移，实际 dx={body.position.x - start.x:F4} vx={body.linearVelocity.x:F4}");

                float speedBeforeBrake = body.linearVelocity.magnitude;
                for (int i = 0; i < 12; ++i)
                {
                    context.observed += dt;
                    effect.Tick(context, dt);
                    effect.FixedTick(dt);
                    physics.Simulate(dt);
                }
                float speedAfterBrake = body.linearVelocity.magnitude;
                check(speedAfterBrake < speedBeforeBrake * .7f && body.linearVelocity.x >= 0f,
                    $"手停稳后牵引阻尼应柔和制动而不反转方向：{speedBeforeBrake:F3} -> {speedAfterBrake:F3}");
            }
            finally
            {
                effect.End();
                Object.DestroyImmediate(owner);
                Object.DestroyImmediate(stone);
            }
        }

        static void CheckQianjunAssetReachAndBasketDistance(Scene scene, Action<bool, string> check)
        {
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<QianjunEffectDefinition>("Assets/Art/Glyphs/QianjunTether.asset");
            check(asset != null && asset.reach >= 22f && asset.lateralForceGain >= 150f &&
                asset.forceGain <= 150f && asset.tetherHorizontalDamping >= 10f,
                "QianjunTether.asset 应覆盖22m射程并配置平衡前后与左右横移及阻尼");
            if (!asset) return;

            Vector3 origin = new Vector3(-9.12f, 81.2f, 20.0f);
            var player = new GameObject("二章远距测试持笔人");
            var pen = new GameObject("二章远距测试墨规笔");
            var stone = new GameObject("二章远距测试镇石");
            foreach (var go in new[] { player, pen, stone }) SceneManager.MoveGameObjectToScene(go, scene);
            player.transform.position = origin;
            pen.transform.position = origin;
            stone.transform.position = new Vector3(-9.12f, 80.525f, 36.0f);
            stone.AddComponent<BoxCollider>().size = new Vector3(1.05f, 1.05f, 1.05f);
            var heavy = stone.AddComponent<GlyphHeavyBody>();
            heavy.Body.mass = 5f;
            heavy.Body.useGravity = false;
            Physics.SyncTransforms();

            Vector3 aim = (stone.transform.position - origin).normalized;
            var context = new GlyphEffectContext {
                owner = player.transform, pen = pen.transform, hand = origin, tip = origin,
                body = origin, forward = aim, tracked = true, bodyTracked = true, observed = 10
            };
            var effect = asset.Begin(context);
            try
            {
                effect.Tick(context, .02f);
                check(effect.IsTethered, "站在 A 篮内 (16m+) 应直接锁定祭坛镇石");
                var preview = pen.transform.Find("千钧符·预瞄射线");
                check(!preview || !preview.GetComponent<LineRenderer>().enabled, "锁定后预瞄射线隐藏");
            }
            finally
            {
                effect.End();
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(pen);
                Object.DestroyImmediate(stone);
            }
        }
    }
}
