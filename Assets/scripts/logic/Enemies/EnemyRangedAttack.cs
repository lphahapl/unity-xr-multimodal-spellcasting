using UnityEngine;
using UnityEngine.SceneManagement;

namespace NarutoVR.SealCombat.Enemies
{
    [DisallowMultipleComponent, RequireComponent(typeof(EnemyController))]
    public sealed class EnemyRangedAttack : MonoBehaviour
    {
        public Transform upperArm, forearm, muzzle;
        public EnemyFireCore projectile;
        public LineRenderer warningRing;
        [Min(.01f)] public float speed = 6f;
        [Range(0, 1)] public float lockProgress = .55f;
        [SerializeField, InspectorName("战斗走位")] FireThrowerPositioning positioning = new();
        internal FireThrowerPositioning Positioning => positioning;

        public bool IsConfigured => upperArm && forearm && muzzle && projectile && warningRing
            && forearm.IsChildOf(upperArm) && muzzle.IsChildOf(forearm) && float.IsFinite(speed) && speed > 0;
        EnemyController controller;
        string attackId;
        int attackIndex;
        AttackData attack;
        Transform target;
        Vector3 aimPoint;
        float progress;
        bool locked, pending, fired;
        Transform spine, head, braceArm;
        Quaternion spineBase, headBase, braceBase, upperBase, forearmBase;
        bool posed;

        internal void Prepare(string id, int index, AttackData data)
        {
            Cancel();
            controller = GetComponent<EnemyController>();
            target = controller.target;
            if (!IsConfigured || !isActiveAndEnabled || !target) return;
            attackId = id;
            attackIndex = index;
            attack = data;
            var animator = controller.animator;
            bool humanoid = animator && animator.isInitialized && animator.isHuman;
            spine = humanoid ? animator.GetBoneTransform(HumanBodyBones.Spine) : null;
            head = humanoid ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            braceArm = humanoid ? animator.GetBoneTransform(HumanBodyBones.LeftUpperArm) : null;
            warningRing.transform.localScale = new Vector3(data.radius, 1, data.radius);
            TrackTarget();
            warningRing.enabled = true;
        }

        void TrackTarget()
        {
            var floor = CombatDamageReceiver.GetNavigationPosition(target);
            aimPoint = floor + Vector3.up * .06f;
            warningRing.transform.position = floor + Vector3.up * .02f;
        }

        // Keep the last telegraphed point; sampling the target again here would follow the dodge itself.
        internal void LockAim()
        {
            if (attackId != null) locked = true;
        }

        internal void SetProgress(float value, bool release)
        {
            if (attackId == null) return;
            progress = value;
            if (!locked && target)
            {
                TrackTarget();
                locked = release || progress >= lockProgress;
            }
            pending |= release;
        }

        // 上一帧的表现偏移不参与下一次 Animator 采样。暂停时保留画面，取消或回池直接还原。
        void Update()
        {
            if (posed && Time.deltaTime > 0f) RestorePose();
        }

        void LateUpdate()
        {
            if (attackId == null || Time.deltaTime <= 0) return;
            if (!target || !controller.CanReceiveHit || controller.target != target)
            { Cancel(); return; }
            if (!locked) TrackTarget();
            PoseAndAim();
            if (!pending || fired) return;
            pending = false;
            fired = true;
            warningRing.enabled = false;
            var core = Instantiate(projectile, muzzle.position, muzzle.rotation);
            SceneManager.MoveGameObjectToScene(core.gameObject, gameObject.scene);
            core.Launch(controller, attackId, attackIndex, attack.damage, speed,
                Vector3.Distance(aimPoint, muzzle.position), attack.radius);
        }

        static float Pulse(float t, float start, float peak, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, peak, t)) *
            (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(peak, end, t)));

        void PoseAndAim()
        {
            RestorePose();
            if (spine) spineBase = spine.localRotation;
            if (head) headBase = head.localRotation;
            if (braceArm) braceBase = braceArm.localRotation;
            upperBase = upperArm.localRotation;
            forearmBase = forearm.localRotation;
            posed = true;

            // 独眼先看落点，副臂外撑，躯干压稳。起手偏移在发射帧归零，保留原动画的炮口位置。
            float prep = Mathf.InverseLerp(0, attack.activeStart, progress);
            float follow = fired ? Mathf.InverseLerp(attack.activeStart, 1, progress) : 0;
            float load = Pulse(prep, .14f, .70f, 1);
            float kick = Pulse(follow, 0, .13f, .48f);
            float rock = Pulse(follow, .04f, .26f, .65f);
            float settle = Pulse(follow, .43f, .66f, .92f);
            Vector3 right = transform.right;
            if (spine)
                spine.rotation = Quaternion.AngleAxis(7f * load - 8f * rock + 2f * settle, right)
                    * Quaternion.AngleAxis(-5f * load + 6f * rock, transform.up) * spine.rotation;
            if (head)
            {
                Vector3 d = transform.InverseTransformDirection(aimPoint - head.position);
                float pitch = Mathf.Clamp(Mathf.Atan2(-d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, -14, 18);
                float yaw = Mathf.Clamp(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -15, 15);
                float sight = Pulse(prep, 0, .30f, 1);
                head.rotation = Quaternion.AngleAxis(yaw * sight + 5f * load, transform.up)
                    * Quaternion.AngleAxis(pitch * sight - 4f * load + 5f * rock, right) * head.rotation;
            }
            if (braceArm)
                braceArm.rotation = Quaternion.AngleAxis(-13f * Pulse(prep, .22f, .77f, 1) - 9f * rock,
                    transform.forward) * braceArm.rotation;

            // The hand is part of the skinned barrel. Correct its physical axis after Animator poses the arm.
            float weight = Mathf.SmoothStep(0, 1, Mathf.Clamp01(progress / .3f));
            if (fired) weight *= 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(attack.activeEnd, 1, progress));
            AimJoint(upperArm, weight * .70f);
            AimJoint(forearm, weight);
            // A rotating offset barrel moves its own origin. Re-evaluate from the posed muzzle.
            AimJoint(forearm, weight);
            // 火核已离膛才允许炮臂回弹，先抬肩、再由胸背吸收，最后小幅反向回正。
            if (fired)
                upperArm.rotation = Quaternion.AngleAxis(-10f * kick + 2f * settle, right) * upperArm.rotation;
        }

        void RestorePose()
        {
            if (!posed) return;
            if (spine) spine.localRotation = spineBase;
            if (head) head.localRotation = headBase;
            if (braceArm) braceArm.localRotation = braceBase;
            if (upperArm) upperArm.localRotation = upperBase;
            if (forearm) forearm.localRotation = forearmBase;
            posed = false;
        }

        void AimJoint(Transform joint, float weight)
        {
            Vector3 direction = aimPoint - muzzle.position;
            if (direction.sqrMagnitude < .0001f || weight <= 0) return;
            var correction = Quaternion.FromToRotation(muzzle.forward, direction);
            joint.rotation = Quaternion.Slerp(Quaternion.identity, correction, weight) * joint.rotation;
        }

        internal void Cancel()
        {
            RestorePose();
            attackId = null;
            target = null;
            attack = null;
            progress = 0;
            pending = locked = fired = false;
            if (warningRing) warningRing.enabled = false;
        }

        void OnDisable() => Cancel();

        void OnDrawGizmosSelected()
        {
            if (!muzzle) return;
            Gizmos.color = Color.red;
            Gizmos.DrawRay(muzzle.position, muzzle.forward * 2);
        }
    }
}

