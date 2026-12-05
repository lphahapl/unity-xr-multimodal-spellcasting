using System;
using System.Reflection;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    internal static class PicoGestureConsumerChecks
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        static void Verify(bool ok, string label, Action<string> pass)
        {
            if (!ok) throw new InvalidOperationException(label);
            pass(label);
        }

        internal static void Run(LinearRpgController player, Action<string> pass)
        {
            CheckDrag(pass);
            CheckPassage(pass);
            CheckTenon(player, pass);
            CheckLever(player, pass);
        }

        static void CheckDrag(Action<string> pass)
        {
            var fixture = new GameObject("Wrist drag loss replay");
            try
            {
                var wrist = fixture.AddComponent<WristMenuController>();
                var type = typeof(WristMenuController);
                void Set(string name, object value) => type.GetField(name, Hidden).SetValue(wrist, value);
                bool Dragging() => (bool)type.GetField("dragging", Hidden).GetValue(wrist);
                void Step(PlayerHandObservation sample, double now, bool tracked)
                {
                    sample.rightObserved = now;
                    type.GetMethod("UpdateDrag", Hidden).Invoke(wrist, new object[] { sample, tracked, false, now });
                }
                void Start()
                {
                    Set("dragging", true);
                    Set("dragLastGood", 1d);
                    Set("dragLastPinch", 1d);
                    Set("dragPinchSource", "bones");
                    Set("dragRaySource", "index");
                    Set("dragDistance", .5f);
                    Set("panelPose", new Pose(Vector3.forward * .7f, Quaternion.identity));
                }
                var alternate = new PlayerHandObservation { rayValid = true, raySource = "index", rayDirection = Vector3.forward };
                WristHandChannels.ApplyExtPinch(ref alternate, .12f);
                Start();
                Step(default, 1.02, false);
                Step(alternate, 1.04, true);
                Verify(Dragging() && !wrist.LastAction.Contains("明确松手"), "drag does not place the card on first open after occlusion or from a different channel", pass);
                WristHandChannels.ApplyExtPinch(ref alternate, .92f);
                Step(alternate, 1.06, true);
                WristHandChannels.ApplyExtPinch(ref alternate, .12f);
                alternate.rayValid = false;
                Step(alternate, 1.08, true);
                Verify(!Dragging() && wrist.LastAction.Contains("明确松手"), "confirmed same-channel open releases drag with the unrelated ray missing", pass);
                Start();
                Step(default, 1.42, false);
                Verify(!Dragging() && wrist.DragStatus.Contains("追踪中断"), "long tracking loss cancels drag without a placement action", pass);
            }
            finally { Object.Destroy(fixture); }
        }

        static void CheckPassage(Action<string> pass)
        {
            var pen = new GameObject("Passage replay tool");
            var effect = ScriptableObject.CreateInstance<PassageGlyphEffect>();
            PassageGlyphAnchor MakeAnchor(Vector3 position)
            {
                var obj = new GameObject("Passage replay bank", typeof(BoxCollider));
                obj.transform.position = position;
                obj.GetComponent<BoxCollider>().size = Vector3.one * .25f;
                var anchor = obj.AddComponent<PassageGlyphAnchor>();
                anchor.bank = anchor.landing = obj.transform;
                return anchor;
            }
            var origin = new Vector3(10, 200, 0);
            var first = MakeAnchor(origin + new Vector3(-1, 0, 2));
            var second = MakeAnchor(origin + new Vector3(1, 0, 3));
            var c = new GlyphEffectContext { tracked = true, rightPointing = true,
                indexRayValid = true, hand = origin, wrist = origin, gripRotation = Quaternion.identity, pen = pen.transform };
            var placing = effect.Begin(c);
            try
            {
                Physics.SyncTransforms();
                void Aim(PassageGlyphAnchor anchor)
                {
                    c.indexRay = new Ray(origin, anchor.transform.position - origin);
                    placing.Tick(c, .016f);
                }
                Aim(first);
                Aim(second);
                Verify(placing.Status.Contains("两岸已选"), "Passage validates two real physics-marker rays", pass);
                var unavailable = c;
                unavailable.tracked = false;
                placing.Tick(unavailable, .016f);
                var neutral = c;
                neutral.rightPointing = neutral.indexRayValid = false;
                neutral.rightOpen = true;
                placing.Tick(neutral, .016f);
                neutral.rightOpen = false;
                neutral.rightFist = true;
                placing.Tick(neutral, .016f);
                Verify(!first.HasRoad && !placing.IsComplete, "after loss an open-hand/fist with no new second-ray target cannot commit a road", pass);
                Aim(second);
                placing.Tick(neutral, .016f);
                placing.Tick(neutral, .016f);
                Verify(first.RoadTo(second) && placing.IsComplete, "re-aim then valid fist commits the selected road once", pass);
                if (first.RoadTo(second)) Object.Destroy(first.RoadTo(second).gameObject);
            }
            finally
            {
                placing.End(); Object.Destroy(first.gameObject); Object.Destroy(second.gameObject);
                Object.Destroy(pen); Object.Destroy(effect);
            }
        }

        internal static void RunLeaf(LinearRpgController player, Action<string> pass)
        {
            var puzzle = Object.FindFirstObjectByType<OpeningLeafPuzzle>(FindObjectsInactive.Include);
            Verify(puzzle && puzzle.rpg == player && puzzle.isActiveAndEnabled, "awakening uses the authored copper-leaf and disc mechanism", pass);
            var currentHand = typeof(PlayerInputController).GetProperty(nameof(PlayerInputController.LatestHand));
            var step = typeof(OpeningLeafPuzzle).GetMethod("LateUpdate", Hidden);
            var drop = typeof(OpeningLeafPuzzle).GetMethod("DropTracking", Hidden);
            var grip = typeof(OpeningLeafPuzzle).GetField("grip", Hidden);
            void Apply(PlayerHandObservation sample)
            {
                sample.rightObserved = Time.realtimeSinceStartupAsDouble;
                currentHand.SetValue(player.Input, sample);
                step.Invoke(puzzle, null);
            }
            string Held() => grip.GetValue(puzzle).ToString();
            puzzle.EnablePuzzle();
            try
            {
                var handle = puzzle.outerHandle.position;
                var open = new PlayerHandObservation { rightTip = handle, rightValid = true,
                    pinchValid = true, pinchDistance = .065f, pinchSource = "bones" };
                var ext = open;
                Apply(open);
                WristHandChannels.ApplyExtPinch(ref ext, .9f);
                Apply(ext);
                Verify(Held() == "None", "copper disc does not turn when the pinch provider switches directly to closed", pass);
                WristHandChannels.ApplyExtPinch(ref ext, .1f);
                Apply(ext);
                WristHandChannels.ApplyExtPinch(ref ext, .9f);
                Apply(ext);
                Verify(Held() == "Outer", "same-source deliberate pinch grips the actual outer disc", pass);

                var startRotation = puzzle.outerDisc.localRotation;
                var centre = puzzle.outerDisc.position;
                var away = centre + Quaternion.AngleAxis(30, puzzle.outerDisc.parent.up) * (handle - centre);
                var occluded = ext;
                occluded.rightTip = away;
                occluded.pinchValid = false;
                Apply(occluded);
                Verify(Held() == "Outer" && Quaternion.Angle(startRotation, puzzle.outerDisc.localRotation) < .01f,
                    "thumb occlusion with a moving index freezes disc rather than turning it", pass);
                ext.rightTip = away;
                Apply(ext);
                Verify(Quaternion.Angle(startRotation, puzzle.outerDisc.localRotation) < .01f, "pinch reconfirmation rebases at new contact without a jump", pass);
                ext.rightTip = handle;
                Apply(ext);
                Verify(Quaternion.Angle(startRotation, puzzle.outerDisc.localRotation) > 1, "fresh continued motion turns the re-confirmed disc", pass);
            }
            finally { drop.Invoke(puzzle, null); }
        }

        internal static int WristEdit()
        {
            return WristTapChecks.Run() + WristMenuChecks.Run();
        }

        static void CheckLever(LinearRpgController player, Action<string> pass)
        {
            var lever = Object.FindFirstObjectByType<Chapter02BasketBControl>(FindObjectsInactive.Include);
            Verify(lever && lever.player == player && !lever.arrival.IsRunning, "authored B lever belongs to chapter player", pass);
            var state = typeof(Chapter02BasketMotion).GetField("state", Hidden);
            var seated = typeof(WorkshopTenonObjective).GetProperty(nameof(WorkshopTenonObjective.IsSeated));
            var reset = typeof(Chapter02BasketBControl).GetMethod("ResetControl", Hidden);
            var originalState = state.GetValue(lever.motion);
            lever.arrival.Begin(player);
            try
            {
                state.SetValue(lever.motion, Enum.Parse(state.FieldType, "Middle"));
                seated.SetValue(lever.tenon, true);
                var grip = lever.GripPosition;
                var open = new PlayerHandObservation { rightValid = true, pinchValid = true,
                    pinchDistance = .065f, pinchSource = "bones", rightTip = grip };
                var ext = open;
                WristHandChannels.ApplyExtPinch(ref ext, .87f);
                void Feed(PlayerHandObservation sample, double now)
                {
                    sample.rightObserved = now;
                    lever.Step(sample, now);
                }
                Feed(open, 21);
                Feed(ext, 21.02);
                Verify(!player.Input.InteractionOwnsHand && !lever.DepartureArmed, "lever cannot acquire on cross-source first close", pass);
                WristHandChannels.ApplyExtPinch(ref ext, .12f);
                Feed(ext, 21.04);
                WristHandChannels.ApplyExtPinch(ref ext, .87f);
                Feed(ext, 21.06);
                Verify(player.Input.InteractionOwnsHand && !lever.DepartureArmed, "same-source open and close acquires the real lever without departing", pass);
                var rotate = typeof(Chapter02BasketBControl).GetMethod("Rotated", BindingFlags.NonPublic | BindingFlags.Static);
                var end = (Vector3)rotate.Invoke(null, new object[] { lever.leverGrip.localPosition, 1f });
                ext.rightTip = Vector3.Lerp(grip, lever.leverMesh.transform.TransformPoint(end), .35f);
                Feed(ext, 21.08);
                Verify(lever.PullFraction > .25f && lever.PullFraction < .5f, "held lever moves a partial physical stroke", pass);
                Feed(default, 21.10);
                Verify(!player.Input.InteractionOwnsHand && !lever.DepartureArmed && lever.PullFraction < .01f,
                    "lost hand resets the lever without departure", pass);
            }
            finally
            {
                reset.Invoke(lever, null);
                seated.SetValue(lever.tenon, false);
                state.SetValue(lever.motion, originalState);
                lever.arrival.End();
            }
        }

        static void CheckTenon(LinearRpgController player, Action<string> pass)
        {
            var stage = Object.FindFirstObjectByType<WorkshopTenonObjective>(FindObjectsInactive.Include);
            Verify(stage && stage.isActiveAndEnabled && !stage.IsRunning, "new chapter has an authored tenon objective before activation", pass);
            stage.Begin(player);
            try
            {
                var type = typeof(WorkshopTenonObjective);
                type.GetMethod("SetLatch", Hidden).Invoke(stage, new object[] { true });
                float t = Time.unscaledTime + 1;
                var pinched = new PlayerHandObservation {
                    rightValid = true, gripPoseValid = true, gripPosition = stage.tenon.GripPosition,
                    gripRotation = stage.tenon.transform.rotation, rightTip = stage.tenon.GripPosition,
                    rightObserved = t, pinchValid = true, pinchDistance = .02f, pinchSource = "bones"
                };
                var update = type.GetMethod("UpdateHold", Hidden);
                void Feed(PlayerHandObservation sample, double at)
                {
                    sample.rightObserved = at;
                    update.Invoke(stage, new object[] { sample, at });
                }
                Verify(stage.TryPickup(stage.tenon.transform, false, pinched), "authored tenon held by existing interaction owner", pass);
                Feed(default, t+.02);
                var open = pinched;
                WristHandChannels.ApplyExtPinch(ref open, .1f);
                Feed(open, t+.12);
                Verify(stage.tenon.IsHeld && !stage.IsSeated, "first open from a different channel cannot seat or drop a held tenon", pass);
                Feed(open, t+.49);
                Verify(!stage.tenon.IsHeld && !stage.IsSeated && !stage.socket.SnappedObject,
                    "unconfirmed resume times out without socket insertion", pass);
            }
            finally { stage.End(); }
        }
    }
}
