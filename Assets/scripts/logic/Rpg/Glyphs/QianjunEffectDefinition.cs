using System;
using NarutoVR.SealCombat.Enemies;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace NarutoVR.SealCombat.Rpg
{
    [CreateAssetMenu(menuName = "考工律度/画符/千钧符效果")]
    public sealed class QianjunEffectDefinition : GlyphEffectDefinition
    {
        [InspectorName("指物距离（米）"), Min(.1f)] public float reach = 22f;
        [InspectorName("射线检测层")] public LayerMask aimMask = Physics.DefaultRaycastLayers;
        [InspectorName("推拉力增益"), Min(0)] public float forceGain = 180f;
        [InspectorName("最大力（牛顿）"), Min(0)] public float maxForce = 140f;
        [InspectorName("手速死区（米/秒）"), Min(0)] public float deadSpeed = .045f;
        [InspectorName("左右横移增益"), Min(0)] public float lateralForceGain = 190f;
        [InspectorName("左右死区（米/秒）"), Min(0)] public float lateralDeadSpeed = .04f;
        [InspectorName("左右起步位移（米）"), Min(0)] public float lateralActivationTravel = .015f;
        [InspectorName("牵引水平阻尼（牛顿秒/米）"), Min(0)] public float tetherHorizontalDamping = 16f;
        [InspectorName("牵引水平限速（米/秒）"), Min(.5f)] public float maxTetherSpeed = 3.2f;
        [InspectorName("走动牵绳余量（米）"), Min(0)] public float ropeSlack = .035f;
        [InspectorName("牵绳刚度（牛顿/米）"), Min(0)] public float ropeStiffness = 240f;
        [InspectorName("牵绳阻尼（牛顿秒/米）"), Min(0)] public float ropeDamping = 22f;
        [InspectorName("连线材质")] public Material tetherMaterial;
        [InspectorName("朱砂线颜色")] public Color tetherColor = new Color(1f, .18f, .04f);
        [InspectorName("线宽（米）"), Min(.001f)] public float tetherWidth = .008f;

        public override GlyphEffectInstance Begin(GlyphEffectContext context) => new Tether(this);

        internal IndexControl BeginIndexControl(Transform owner, Transform pen, double now) =>
            new IndexControl(this, owner, pen, now + 30d);

        RaycastHit FirstHit(PhysicsScene scene, Ray ray, float distance, Transform owner, Transform pen,
            ref RaycastHit[] hits)
        {
            int count;
            while ((count = scene.Raycast(ray.origin, ray.direction, hits, distance, aimMask,
                       QueryTriggerInteraction.Ignore)) == hits.Length)
                Array.Resize(ref hits, hits.Length * 2);
            RaycastHit first = default;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; ++i)
            {
                RaycastHit hit = hits[i];
                var tr = hit.collider.transform;
                if (hit.distance >= nearest || (owner && tr.IsChildOf(owner)) || (pen && tr.IsChildOf(pen))) continue;
                first = hit;
                nearest = hit.distance;
            }
            return first;
        }

        LineRenderer CreateLine(Transform owner, out Material ownMaterial)
        {
            var go = new GameObject("千钧符·磁墨牵引线");
            if (owner) go.transform.SetParent(owner, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.startWidth = line.endWidth = tetherWidth;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            ownMaterial = null;
            if (tetherMaterial) line.sharedMaterial = tetherMaterial;
            else
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                if (shader) line.sharedMaterial = ownMaterial = new Material(shader);
            }
            line.startColor = line.endColor = tetherColor;
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", tetherColor);
            properties.SetColor("_Color", tetherColor);
            line.SetPropertyBlock(properties);
            return line;
        }

        static void Dispose(Object value)
        {
            if (Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }

        internal sealed class IndexControl
        {
            readonly QianjunEffectDefinition settings;
            readonly Transform owner, pen;
            readonly double expiresAt;
            readonly PhysicsScene scene;
            RaycastHit[] hits = new RaycastHit[12];
            GlyphHeavyBody target;
            BallastStone ballast;
            LineRenderer line;
            Material ownMaterial;
            Vector3 localHit, offset, destination;
            float planeHeight, initialRayDistance;
            double observedUntil, lastAimAt = double.NaN;
            bool locked, hasCommand, aimArmed;
            internal string AimState { get; private set; } = "等待右食指";
            internal string TargetName => target ? target.name : "无";

            internal IndexControl(QianjunEffectDefinition settings, Transform owner, Transform pen, double expiresAt)
            {
                this.settings = settings;
                this.owner = owner;
                this.pen = pen;
                this.expiresAt = expiresAt;
                scene = owner ? owner.gameObject.scene.GetPhysicsScene() : Physics.defaultPhysicsScene;
            }

            internal bool Complete(double now) => now >= expiresAt || locked && !target ||
                ballast && ballast.State == BallastStone.Phase.Docked;

            internal string Status(double now) => $"千钧符 · {Mathf.CeilToInt((float)Math.Max(0, expiresAt - now))}秒 · " +
                (locked ? "右食指指哪，镇石移向哪" : "收笔后用右食指指向镇石");

            internal void Observe(PlayerHandObservation hand, bool allowed, double maxAge, double now)
            {
                hasCommand = false;
                if (line) line.enabled = false;
                bool hasWristRay = hand.rayValid && PlayerHandObservation.Finite(hand.rayOrigin) &&
                    PlayerHandObservation.Finite(hand.rayDirection) && hand.rayDirection.sqrMagnitude >= .01f;
                bool hasIndexFallback = hand.rightIndexRayValid && PlayerHandObservation.Finite(hand.rightIndexDirection) &&
                    hand.rightIndexDirection.sqrMagnitude >= .01f;
                Vector3 rayOrigin = hasWristRay
                    ? hand.rayOrigin
                    : (PlayerHandObservation.Finite(hand.rightWrist) ? hand.rightWrist : hand.rightTip);
                Vector3 rayDir = hasWristRay
                    ? hand.rayDirection.normalized
                    : (hasIndexFallback ? hand.rightIndexDirection.normalized : default);
                if (!allowed || Complete(now) || !hand.rightPointing || (!hasWristRay && !hasIndexFallback) ||
                    !PlayerHandObservation.Fresh(hand.rightValid, hand.rightObserved, now, maxAge) ||
                    !PlayerHandObservation.Finite(rayOrigin) || !PlayerHandObservation.Finite(rayDir) ||
                    rayDir.sqrMagnitude < .01f)
                {
                    Pause(allowed ? "腕部指向射线无效" : "右手输入暂占用");
                    return;
                }

                var ray = new Ray(rayOrigin, rayDir);
                if (!line) line = settings.CreateLine(owner, out ownMaterial);
                line.enabled = true;
                line.SetPosition(0, ray.origin);
                if (!locked)
                {
                    var direct = settings.FirstHit(scene, ray, settings.reach, owner, pen, ref hits);
                    if (!FindStone(ray, direct, out var heavy, out var hit))
                    {
                        line.SetPosition(1, direct.collider ? direct.point : ray.GetPoint(settings.reach));
                        Pause(direct.collider ? "射线碰到遮挡或未解锁物体" : "射线未碰到镇石");
                        return;
                    }
                    target = heavy;
                    ballast = heavy.GetComponent<BallastStone>();
                    initialRayDistance = hit.distance;
                    localHit = heavy.transform.InverseTransformPoint(hit.point);
                    planeHeight = hit.point.y;
                    offset = heavy.Body.worldCenterOfMass - hit.point;
                    line.SetPosition(1, hit.point);
                    lastAimAt = hand.rightObserved;
                    locked = true;
                    AimState = direct.rigidbody == heavy.Body ? "射线正中锁石" : "石边容差锁石";
                    return;
                }

                Vector3 contact = target.transform.TransformPoint(localHit);
                Vector3 toStone = contact - ray.origin;
                float distance = toStone.magnitude;
                if (distance > settings.reach || distance < .01f)
                {
                    line.enabled = false;
                    Pause("镇石不在射程");
                    return;
                }
                var obstacle = settings.FirstHit(scene, new Ray(ray.origin, toStone / distance), distance + .02f,
                    owner, pen, ref hits);
                if (obstacle.collider && obstacle.rigidbody != target.Body)
                {
                    line.SetPosition(1, obstacle.point);
                    Pause("镇石被实体遮挡");
                    return;
                }

                line.SetPosition(1, contact);
                if (!target.CanManipulate)
                {
                    Pause("镇石暂时停在槽边");
                    return;
                }
                double stamp = hand.rightObserved;
                if (double.IsNaN(lastAimAt) || stamp < lastAimAt || stamp - lastAimAt > maxAge)
                {
                    lastAimAt = stamp;
                    aimArmed = false;
                    AimState = "追踪恢复，重新采样";
                    return;
                }
                aimArmed |= stamp > lastAimAt;
                lastAimAt = stamp;
                if (!aimArmed) return;
                AimState = "镇石已锁定";
                // 改变指向点驱动水平移动；重力、地面和篮槽继续由刚体处理。
                float length = ray.direction.y < -.015f && ray.origin.y > planeHeight + .04f
                    ? Mathf.Clamp((planeHeight - ray.origin.y) / ray.direction.y, 0, settings.reach)
                    : initialRayDistance;
                destination = ray.GetPoint(length) + offset;
                observedUntil = hand.rightObserved + maxAge;
                hasCommand = true;
            }

            bool FindStone(Ray ray, RaycastHit direct, out GlyphHeavyBody heavy, out RaycastHit hit)
            {
                hit = direct;
                if (Manipulable(hit, out heavy)) return true;

                // 小角度扫石边。每条偏轴射线仍以第一处实体命中为准。
                Vector3 up = Mathf.Abs(ray.direction.y) < .97f ? Vector3.up : Vector3.forward;
                Vector3 lateral = Vector3.Cross(up, ray.direction).normalized;
                Vector3 vertical = Vector3.Cross(ray.direction, lateral);
                foreach (float tolerance in new[] { .045f, .085f })
                    for (int i = 0; i < 8; i++)
                    {
                        float angle = i * Mathf.PI * .25f;
                        var direction = (ray.direction + tolerance * (lateral * Mathf.Cos(angle) + vertical * Mathf.Sin(angle))).normalized;
                        hit = settings.FirstHit(scene, new Ray(ray.origin, direction), settings.reach, owner, pen, ref hits);
                        if (Manipulable(hit, out heavy)) return true;
                    }
                return false;
            }

            static bool Manipulable(RaycastHit hit, out GlyphHeavyBody heavy)
            {
                heavy = null;
                return hit.rigidbody && hit.rigidbody.TryGetComponent(out heavy) && heavy.CanManipulate;
            }

            void Pause(string reason)
            {
                lastAimAt = double.NaN;
                aimArmed = false;
                AimState = reason;
            }

            internal void FixedTick(double now, float step)
            {
                if (!hasCommand || now > observedUntil || Complete(now)) return;
                Vector3 error = Vector3.ProjectOnPlane(destination - target.Body.worldCenterOfMass, Vector3.up);
                Vector3 velocity = Vector3.ProjectOnPlane(target.Body.linearVelocity, Vector3.up);
                Vector3 force = error * settings.forceGain - velocity * settings.ropeDamping;
                target.ApplyGlyphImpulse(Vector3.ClampMagnitude(force, settings.maxForce) * step);
            }

            internal void End()
            {
                hasCommand = false;
                if (line) { line.enabled = false; Dispose(line.gameObject); }
                if (ownMaterial) Dispose(ownMaterial);
            }
        }

        sealed class Tether : GlyphEffectInstance
        {
            readonly QianjunEffectDefinition settings;
            const float MaxSampleGap = .15f;
            const float MaxSampleTravel = .30f;
            RaycastHit[] hits = new RaycastHit[12];
            GlyphHeavyBody target;
            Vector3 localHit, lastHand, lastBody, initialHand, initialBody, pendingImpulse;
            float restLength, freshSeconds, lateralAccumulator;
            double previousTime = double.NaN;
            LineRenderer line, previewLine;
            Material ownMaterial, ownPreviewMaterial;
            bool locked, ended, baseline, hadHand, carryingRope;

            public override bool IsComplete => ended;
            public override bool IsTethered => locked && !ended;
            public override bool SurvivesLocomotion => !ended;
            public override string Status => ended ? "牵引结束" : locked ? "持笔手可前后推拉、左右横移牵引，走动可拖绳，持续放低持笔手收笔" : "笔尖指向可推拉的重物";
            internal Tether(QianjunEffectDefinition settings) { this.settings = settings; }

            public override void Tick(GlyphEffectContext context, float deltaTime)
            {
                if (ended) return;
                if (locked && (!target || !target.CanManipulate)) { End(); return; }
                bool handTracked = context.tracked && Finite(context.hand);
                if (!locked)
                {
                    bool canAim = handTracked && Finite(context.tip) && Finite(context.forward) &&
                        Finite(context.body) && double.IsFinite(context.observed);
                    if (!canAim)
                    {
                        if (previewLine) previewLine.enabled = false;
                        return;
                    }
                    if (!TryLock(context))
                    {
                        ShowPreview(context);
                        return;
                    }
                    HidePreview();
                }
                Vector3 hit = target.transform.TransformPoint(localHit);
                line.SetPosition(1, hit);
                if ((!handTracked && !context.bodyTracked) || !Finite(context.body) || !double.IsFinite(context.observed))
                {
                    pendingImpulse = Vector3.zero;
                    lateralAccumulator = 0f;
                    previousTime = double.NaN;
                    baseline = hadHand = false;
                    return;
                }

                // 遮手时按持笔模型的水平步移估计握点，朝向与射线仅用于初次锁定。
                Vector3 bodyTravel = context.body - lastBody;
                Vector3 horizontalTravel = Vector3.ProjectOnPlane(bodyTravel, Vector3.up);
                Vector3 hand = handTracked ? context.hand : lastHand + horizontalTravel;
                Vector3 handTravel = hand - lastHand;
                float elapsed = (float)(context.observed - previousTime);
                bool handReset = context.rebaseHand || handTracked != hadHand;
                if (!handTracked || handReset)
                {
                    pendingImpulse = Vector3.zero;
                    lateralAccumulator = 0f;
                }
                if (elapsed == 0 && !handReset) return;
                if (!baseline || elapsed > MaxSampleGap || (elapsed < 0 && (!handReset || elapsed < -MaxSampleGap)) ||
                    bodyTravel.sqrMagnitude > MaxSampleTravel * MaxSampleTravel ||
                    (!handReset && handTravel.sqrMagnitude > MaxSampleTravel * MaxSampleTravel))
                {
                    initialBody = context.body;
                    initialHand = hand;
                    restLength = Vector3.Distance(hand, hit);
                    carryingRope = false;
                    pendingImpulse = Vector3.zero;
                    lateralAccumulator = 0f;
                }
                else if (handTracked && !handReset && elapsed > 0)
                {
                    if (handTravel.sqrMagnitude > 0)
                    {
                        Vector3 relativeTravel = handTravel - bodyTravel;
                        Vector3 direction = (hit - hand).normalized;
                        float reachChange = Vector3.Dot(relativeTravel, direction);
                        float speed = reachChange / elapsed;
                        float force = Mathf.Clamp((Mathf.Abs(speed) - settings.deadSpeed) * settings.forceGain, 0, settings.maxForce);
                        Vector3 stepImpulse = direction * (Mathf.Sign(speed) * force * elapsed);

                        Vector3 horizDir = Vector3.ProjectOnPlane(hit - hand, Vector3.up);
                        if (horizDir.sqrMagnitude > .0001f && settings.lateralForceGain > 0f)
                        {
                            horizDir.Normalize();
                            Vector3 horizRight = Vector3.Cross(Vector3.up, horizDir).normalized;
                            float lateralStep = Vector3.Dot(relativeTravel, horizRight);
                            if (Mathf.Abs(lateralStep) <= settings.lateralDeadSpeed * elapsed)
                            {
                                lateralAccumulator = Mathf.MoveTowards(lateralAccumulator, 0f,
                                    Mathf.Max(.005f, settings.lateralActivationTravel) * 2f * elapsed);
                            }
                            else
                            {
                                if (lateralAccumulator != 0f && Mathf.Sign(lateralStep) != Mathf.Sign(lateralAccumulator))
                                    lateralAccumulator = 0f;
                                lateralAccumulator += lateralStep;
                            }
                            if (Mathf.Abs(lateralAccumulator) > settings.lateralActivationTravel)
                            {
                                float lateralSpeed = lateralStep / elapsed;
                                float lateralForce = Mathf.Clamp((Mathf.Abs(lateralSpeed) - settings.lateralDeadSpeed) * settings.lateralForceGain, 0f, settings.maxForce);
                                if (lateralForce > 0f)
                                    stepImpulse += horizRight * (Mathf.Sign(lateralSpeed) * lateralForce * elapsed);
                            }
                        }

                        pendingImpulse += stepImpulse;
                        if (carryingRope && speed > settings.deadSpeed && horizontalTravel.magnitude <= settings.deadSpeed * elapsed)
                        {
                            // 已经牵过石块时，站定主动前推允许放绳；行走时的摆臂不会逐步放长绳子。
                            float distance = Vector3.Distance(WalkingHand(context.body), hit);
                            restLength = Mathf.Max(restLength, distance + reachChange);
                        }
                    }
                    else
                    {
                        lateralAccumulator = Mathf.MoveTowards(lateralAccumulator, 0f,
                            Mathf.Max(.005f, settings.lateralActivationTravel) * 2f * elapsed);
                    }
                }
                lastHand = hand;
                lastBody = context.body;
                hadHand = handTracked;
                baseline = true;
                if (context.observed != previousTime) freshSeconds = MaxSampleGap;
                previousTime = context.observed;
                line.SetPosition(0, hand);
            }

            public override void FixedTick(float deltaTime)
            {
                if (ended || !locked || !float.IsFinite(deltaTime) || deltaTime <= 0) return;
                if (!target || !target.CanManipulate) { End(); return; }
                if (!baseline) return;
                float step = Mathf.Min(deltaTime, freshSeconds);
                if (step > 0)
                {
                    Vector3 drive = pendingImpulse + WalkingForce() * step;
                    Vector3 totalImpulse = drive;
                    Vector3 horizVel = Vector3.ProjectOnPlane(target.Body.linearVelocity, Vector3.up);
                    if (settings.tetherHorizontalDamping > 0f && horizVel.sqrMagnitude > .0001f)
                    {
                        float mass = Mathf.Max(.1f, target.Body.mass);
                        float dampGain = Mathf.Min(mass, settings.tetherHorizontalDamping * step);
                        Vector3 horizDrive = Vector3.ProjectOnPlane(drive, Vector3.up);
                        if (drive.sqrMagnitude < .000001f)
                        {
                            totalImpulse += -horizVel * dampGain;
                        }
                        else if (horizDrive.sqrMagnitude > .000001f)
                        {
                            Vector3 driveDir = horizDrive.normalized;
                            float alongSpeed = Vector3.Dot(horizVel, driveDir);
                            Vector3 crossVel = horizVel - driveDir * alongSpeed;
                            if (crossVel.sqrMagnitude > .0001f)
                                totalImpulse += -crossVel * dampGain;
                            if (alongSpeed > settings.maxTetherSpeed)
                            {
                                float excess = alongSpeed - settings.maxTetherSpeed;
                                totalImpulse += -driveDir * Mathf.Min(excess * mass, excess * settings.tetherHorizontalDamping * step);
                            }
                        }
                    }
                    target.ApplyGlyphImpulse(Vector3.ClampMagnitude(totalImpulse, settings.maxForce * step));
                }
                pendingImpulse = Vector3.zero;
                freshSeconds -= step;
                if (freshSeconds <= 0) baseline = false;
            }

            Vector3 WalkingHand(Vector3 body) => initialHand + Vector3.ProjectOnPlane(body - initialBody, Vector3.up);

            Vector3 WalkingForce()
            {
                Vector3 hit = target.transform.TransformPoint(localHit);
                Vector3 handle = WalkingHand(lastBody);
                if (!carryingRope)
                {
                    float startDistance = Mathf.Max(.005f, settings.ropeSlack);
                    if ((handle - initialHand).sqrMagnitude < startDistance * startDistance) return Vector3.zero;
                    // 第一次携绳走动时接纳之前原地推开的距离；此后锁长和随身握点一起跨越场景。
                    restLength = Mathf.Max(restLength, Vector3.Distance(initialHand, hit));
                    carryingRope = true;
                }
                float extension = Vector3.Distance(handle, hit) - restLength - settings.ropeSlack;
                if (extension <= 0) return Vector3.zero;
                Vector3 towardHand = (lastHand - hit).normalized;
                float closingSpeed = Vector3.Dot(target.Body.GetPointVelocity(hit), towardHand);
                float tension = Mathf.Clamp(extension * settings.ropeStiffness - closingSpeed * settings.ropeDamping, 0, settings.maxForce);
                return towardHand * tension;
            }

            void ShowPreview(GlyphEffectContext context)
            {
                if (!context.pen || context.forward.sqrMagnitude < .0001f) { if (previewLine) previewLine.enabled = false; return; }
                if (!previewLine)
                {
                    previewLine = settings.CreateLine(context.pen, out ownPreviewMaterial);
                    previewLine.name = "千钧符·预瞄射线";
                    previewLine.startWidth = previewLine.endWidth = settings.tetherWidth * .6f;
                }
                var scene = context.owner ? context.owner.gameObject.scene.GetPhysicsScene() : Physics.defaultPhysicsScene;
                Vector3 aim = context.forward.normalized;
                var first = settings.FirstHit(scene, new Ray(context.tip, aim), settings.reach, context.owner, context.pen, ref hits);
                previewLine.enabled = true;
                previewLine.SetPosition(0, context.tip);
                previewLine.SetPosition(1, first.collider ? first.point : context.tip + aim * settings.reach);
            }

            void HidePreview()
            {
                if (previewLine) { previewLine.enabled = false; Dispose(previewLine.gameObject); previewLine = null; }
                if (ownPreviewMaterial) { Dispose(ownPreviewMaterial); ownPreviewMaterial = null; }
            }

            bool TryLock(GlyphEffectContext context)
            {
                if (context.forward.sqrMagnitude < .0001f) return false;
                var scene = context.owner ? context.owner.gameObject.scene.GetPhysicsScene() : Physics.defaultPhysicsScene;
                Vector3 aim = context.forward.normalized;
                var first = settings.FirstHit(scene, new Ray(context.tip, aim), settings.reach, context.owner, context.pen, ref hits);
                GlyphHeavyBody heavy = null;
                bool hitOk = first.rigidbody && first.rigidbody.TryGetComponent(out heavy) && heavy.CanManipulate;
                if (!hitOk && !first.collider)
                {
                    Vector3 up = Mathf.Abs(aim.y) < .97f ? Vector3.up : Vector3.forward;
                    Vector3 lateral = Vector3.Cross(up, aim).normalized;
                    Vector3 vertical = Vector3.Cross(aim, lateral);
                    foreach (float tolerance in new[] { .045f, .085f })
                    {
                        for (int i = 0; i < 8; i++)
                        {
                            float angle = i * Mathf.PI * .25f;
                            var dir = (aim + tolerance * (lateral * Mathf.Cos(angle) + vertical * Mathf.Sin(angle))).normalized;
                            var probe = settings.FirstHit(scene, new Ray(context.tip, dir), settings.reach, context.owner, context.pen, ref hits);
                            if (probe.rigidbody && probe.rigidbody.TryGetComponent(out heavy) && heavy.CanManipulate)
                            { first = probe; hitOk = true; break; }
                        }
                        if (hitOk) break;
                    }
                }
                if (!hitOk || !heavy) return false;
                target = heavy;
                localHit = heavy.transform.InverseTransformPoint(first.point);
                locked = true;
                line = settings.CreateLine(context.owner, out ownMaterial);
                return true;
            }

            public override void End()
            {
                if (ended) return;
                ended = true;
                pendingImpulse = Vector3.zero;
                lateralAccumulator = 0f;
                HidePreview();
                if (line) { line.enabled = false; Dispose(line.gameObject); }
                if (ownMaterial) Dispose(ownMaterial);
                target = null;
            }

            static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
        }
    }
}
