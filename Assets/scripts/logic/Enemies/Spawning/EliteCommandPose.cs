using UnityEngine;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>只叠加在指挥期间的上身姿态。下肢、根节点和战斗动画状态仍由原控制器处理。</summary>
    internal sealed class EliteCommandPose
    {
        readonly Animator animator;
        readonly Transform root, spine, head, leftArm, leftForearm, rightArm, rightForearm;
        public readonly Transform LeftHand, RightHand;
        readonly Transform[] joints;
        readonly Quaternion[] original;
        bool posing;

        public EliteCommandPose(Animator source, Transform anchor)
        {
            root = anchor;
            animator = source;
            if (!source || !source.isHuman || !source.isInitialized) return;
            spine = source.GetBoneTransform(HumanBodyBones.Spine);
            head = source.GetBoneTransform(HumanBodyBones.Head);
            leftArm = source.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftForearm = source.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            LeftHand = source.GetBoneTransform(HumanBodyBones.LeftHand);
            rightArm = source.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightForearm = source.GetBoneTransform(HumanBodyBones.RightLowerArm);
            RightHand = source.GetBoneTransform(HumanBodyBones.RightHand);
            joints = new[] { spine, head, leftArm, leftForearm, rightArm, rightForearm };
            original = new Quaternion[joints.Length];
        }

        // Update 中先撤掉上一帧偏移，避免暂停、Animator 剔除或低帧率时重复累乘。
        public void Restore()
        {
            if (!posing) return;
            for (int i = 0; i < joints.Length; i++)
                if (joints[i]) joints[i].localRotation = original[i];
            posing = false;
        }

        public void Apply(float t, float strength = 1f)
        {
            Restore();
            if (joints == null || !animator || !animator.isActiveAndEnabled || strength <= 0 || t <= 0 || t >= 1) return;
            if (!spine || !head || !leftArm || !leftForearm || !rightArm || !rightForearm || !LeftHand || !RightHand) return;
            for (int i = 0; i < joints.Length; i++) original[i] = joints[i].localRotation;
            posing = true;
            // 两秒指挥以同一战斗进度采样。目光先扫阵，左钳先托住，量尺随肩上提。
            float weight = strength * Ease(.02f, .18f, t) * (1 - Ease(.84f, .98f, t));
            float left = strength * Ease(.03f, .16f, t) * (1 - Ease(.81f, .98f, t));
            float right = strength * Ease(.05f, .20f, t) * (1 - Ease(.87f, 1, t));
            float raise = Ease(.15f, .50f, t);
            float cast = Ease(.64f, .79f, t);
            float brake = Ease(.79f, .87f, t);
            float pitch = Mathf.Lerp(Mathf.Lerp(16, -8, raise), 23, cast) - 5 * brake;
            float turn = Mathf.Lerp(Mathf.Lerp(-9, 17, raise), -15, cast) + 4 * brake;
            spine.rotation = Quaternion.AngleAxis(turn * weight, root.up) *
                Quaternion.AngleAxis(pitch * weight, root.right) * spine.rotation;
            float glance = -12 * Ease(0, .09f, t) * (1 - Ease(.12f, .33f, t));
            float nod = 7 * Ease(.59f, .70f, t) * (1 - Ease(.74f, .88f, t));
            head.rotation = Quaternion.AngleAxis(glance * strength - turn * weight * .78f, root.up) *
                Quaternion.AngleAxis(nod * strength - pitch * weight * .65f, root.right) * head.rotation;

            // 先转身、再落肘，前臂延后甩下。尺尖越过落点后轻抬制动，副臂提前卸力。
            Aim(leftArm, leftForearm, Stage(new Vector3(-.34f,-.9f,.17f), new Vector3(-.82f,-.38f,.46f),
                new Vector3(-.55f,-.60f,.6f), Ease(.10f,.41f,t), Ease(.63f,.79f,t)), left);
            Aim(leftForearm, LeftHand, Stage(new Vector3(.55f,.47f,.76f), new Vector3(.18f,.53f,.85f),
                new Vector3(.33f,-.18f,.83f), Ease(.14f,.45f,t), Ease(.67f,.81f,t)), left);
            Aim(rightArm, rightForearm, Stage(new Vector3(.60f,-.76f,.25f), new Vector3(.96f,.27f,.12f),
                new Vector3(.54f,-.18f,.78f), Ease(.18f,.53f,t), Ease(.66f,.80f,t)), right);
            Aim(rightForearm, RightHand, Stage(new Vector3(.05f,.38f,.80f), new Vector3(.36f,.91f,.29f),
                new Vector3(.03f, -.65f + .18f * Ease(.82f,.90f,t), .84f), Ease(.23f,.59f,t), Ease(.70f,.83f,t)), right);
        }

        static float Ease(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a,b,t));
        static Vector3 Stage(Vector3 a, Vector3 b, Vector3 c, float raise, float cast) =>
            Vector3.Slerp(Vector3.Slerp(a,b,raise),c,cast);
        void Aim(Transform joint, Transform end, Vector3 direction, float weight)
        {
            var correction = Quaternion.FromToRotation(end.position - joint.position, root.TransformDirection(direction));
            joint.rotation = Quaternion.Slerp(Quaternion.identity, correction, weight) * joint.rotation;
        }
    }
}
