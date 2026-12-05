using System;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    public sealed class OpeningDefenseDrill : MonoBehaviour
    {
        public LinearRpgController rpg;
        public Transform muzzle, bolt, dangerBand;
        [Min(.1f)] public float flightSeconds = 1;
        [Min(.01f)] public float damage = 5;
        [Min(.1f)] public float escapeDistance = .35f;
        Action passed;
        bool shield, flying, retreat;
        float elapsed;
        Vector3 origin, aim, floor, forward;
        int shot;
        readonly string session = Guid.NewGuid().ToString("N");

        // 重听同一句时只替换成功回调，保留当前飞行中的训练弹与闪避起点。
        public bool ReplaceCompletion(Action success)
        {
            if (passed == null) return false;
            passed = success;
            return true;
        }

        public void BeginShield(Action success)
        {
            StopDrill(); passed = success; shield = true;
        }
        public void BeginRetreat(Action success)
        {
            StopDrill(); passed = success; retreat = true;
            AnchorDangerBand();
            if (dangerBand) dangerBand.gameObject.SetActive(true);
            rpg.locomotion.Dodged += OnDodged;
        }
        Vector3 HorizontalForward()
        {
            if (!rpg || !rpg.locomotion || !rpg.locomotion.head) return Vector3.forward;
            Transform head = rpg.locomotion.head;
            Vector3 projected = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (projected.sqrMagnitude < .001f)
                projected = Vector3.ProjectOnPlane(-head.up, Vector3.up);
            return projected.sqrMagnitude >= .001f ? projected.normalized : Vector3.forward;
        }
        void AnchorDangerBand()
        {
            floor = rpg && rpg.locomotion ? rpg.locomotion.PlayerFloorPosition : transform.position;
            forward = HorizontalForward();
            if (dangerBand) dangerBand.SetPositionAndRotation(floor + Vector3.up * .018f, Quaternion.LookRotation(forward));
        }
        internal void TickRetreatReanchor()
        {
            if (passed == null || !retreat || !rpg || !rpg.locomotion || rpg.locomotion.EncounterSlideActive) return;
            Vector3 deltaFromAnchor = Vector3.ProjectOnPlane(rpg.locomotion.PlayerFloorPosition - floor, Vector3.up);
            if (deltaFromAnchor.sqrMagnitude > .55f * .55f) AnchorDangerBand();
        }
        void OnDodged(Vector3 delta)
        {
            if (passed == null || !retreat) return;
            Vector3 flatDelta = Vector3.ProjectOnPlane(delta, Vector3.up);
            if (flatDelta.magnitude < escapeDistance) return;
            bool accepted = (rpg && rpg.locomotion && rpg.locomotion.UsesEncounterModes) ||
                (forward.sqrMagnitude > .001f && Vector3.Dot(flatDelta, forward) <= -escapeDistance * .5f) ||
                Vector3.Dot(flatDelta, HorizontalForward()) <= -escapeDistance * .5f;
            if (accepted) Succeed();
        }
        void Update()
        {
            if (passed == null || !rpg || !rpg.CanAct) return;
            TickRetreatReanchor();
            if (!shield) return;
            if (rpg.PlayerView.ShieldPoints < damage) { flying = false; bolt.gameObject.SetActive(false); return; }
            if (!flying)
            {
                origin = muzzle.position;
                aim = rpg.locomotion.head.position - Vector3.up * .26f;
                elapsed = 0; flying = true;
                bolt.gameObject.SetActive(true);
            }
            elapsed += Time.deltaTime;
            bolt.position = Vector3.Lerp(origin, aim, elapsed / flightSeconds);
            if (elapsed < flightSeconds) return;
            flying = false;
            bolt.gameObject.SetActive(false);
            if (Vector3.Distance(aim, rpg.locomotion.head.position - Vector3.up * .26f) > .38f) return;
            if (rpg.ReceiveDamage("opening.drill." + session + "." + (++shot), damage, out var hit) && hit.Absorbed > 0)
                Succeed();
        }
        void Succeed() { var callback = passed; StopDrill(); callback?.Invoke(); }
        public void StopDrill()
        {
            passed = null; flying = shield = retreat = false;
            if (bolt) bolt.gameObject.SetActive(false);
            if (dangerBand) dangerBand.gameObject.SetActive(false);
            if (rpg && rpg.locomotion) rpg.locomotion.Dodged -= OnDodged;
        }
        void OnDisable() => StopDrill();
    }
}
