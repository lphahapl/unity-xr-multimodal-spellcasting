#if PROVIDER_SNAPSHOT_FIXTURE
using System;
using System.Reflection;
using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace NarutoVR.SealLab
{
    // These two game entry points are deliberately unreachable in the state-only fixture.
    public static class SealLab
    {
        public static HandSnapshot CaptureHand(IHand hand, Transform origin, double observedAt, double now, double stale) =>
            throw new NotSupportedException();
        public static bool FinitePose(Pose pose) => throw new NotSupportedException();
    }

    public static class ProviderSnapshotFixture
    {
        static int checks;
        static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception(label);
            Console.WriteLine("PASS " + ++checks + " " + label);
        }
        public static int Main()
        {
            var stateType = typeof(SealXRHandsSource).GetNestedType("State", BindingFlags.NonPublic);
            var state = Activator.CreateInstance(stateType, true);
            void Call(string method, params object[] args) => stateType.GetMethod(method).Invoke(state, args);
            int Version() => (int)stateType.GetField("version").GetValue(state);
            double Time() => (double)stateType.GetField("observed").GetValue(state);
            HandSnapshot Snapshot(bool connected, bool fresh)
            {
                var s = new HandSnapshot { version = Version(), observedAt = Time() };
                Call("CopyProviderObservation", s, connected, fresh);
                return s;
            }
            Check(SealXRHandsSource.MetaJointIndex(XRHandJointID.Wrist)==1 &&
                  SealXRHandsSource.MetaJointIndex(XRHandJointID.Palm)==0 &&
                  SealXRHandsSource.MetaJointIndex(XRHandJointID.IndexTip)==10, "provider to recorded slot mapping");
            Call("Clear", false);
            var none = Snapshot(false, false);
            Check(none.xrProviderSampleState==0 && none.xrJointTrackingState.Length==0,"initial/unbound is unobserved");

            Call("BeginObservation", 1d);
            Call("SetJoint", 0, XRHandJointTrackingState.None, false, true, true);
            Call("SetJoint", 1, XRHandJointTrackingState.HighFidelityPose | XRHandJointTrackingState.Pose, true, true, true);
            Call("SetJoint", 2, XRHandJointTrackingState.WillNeverBeValid, false, true, false);
            Call("SetJoint", 3, XRHandJointTrackingState.Pose, false, false, false);
            var fresh = Snapshot(true, true);
            Check(fresh.xrProviderSampleState==1 && fresh.xrJointTrackingState.Length==26 && fresh.observedAt==1d,"fresh observation");
            Check(fresh.xrJointTrackingState[0]==0 && (fresh.xrJointInLayoutMask & 1)!=0,"supported joint explicitly reports None");
            Check(fresh.xrJointTrackingState[1]==34 && fresh.xrJointPoseValidMask==2,"raw pose and high-fidelity flags");
            Check(fresh.xrJointTrackingState[2]==16 && fresh.xrJointLayoutKnownMask==7 && fresh.xrJointInLayoutMask==3,"unsupported layout recorded independently");
            Check(fresh.xrJointTrackingState[3]==2 && (fresh.xrJointLayoutKnownMask & 8)==0 && (fresh.xrJointPoseValidMask & 8)==0,"unknown layout and failed finite-pose check retain reported flags");
            var stale = Snapshot(true, false);
            Check(stale.xrProviderSampleState==2 && stale.version==fresh.version && stale.observedAt==fresh.observedAt && stale.xrJointTrackingState[1]==34,"retained stale observation has original version and time");
            var disconnected = Snapshot(false,false);
            Check(disconnected.xrProviderSampleState==3 && disconnected.xrJointTrackingState.Length==0 && disconnected.xrJointPoseValidMask==0,"disconnected before rebind hides previous observation");
            Call("BeginObservation", 2d);
            Call("SetJoint", 1, XRHandJointTrackingState.Radius, false, true, true);
            var next = Snapshot(true, true);
            Check(next.version==fresh.version+1 && next.observedAt==2d && next.xrJointTrackingState[1]==1 && next.xrJointTrackingState[2]==0 && next.xrJointPoseValidMask==0 && next.xrJointInLayoutMask==2,"next callback fully replaces data and masks");
            Check(fresh.xrJointTrackingState[1]==34 && stale.xrJointTrackingState[1]==34,"later callbacks cannot mutate earlier snapshots");
            Call("Clear", true);
            var lost=Snapshot(true,false);
            Check(lost.xrProviderSampleState==3 && lost.xrJointTrackingState.Length==0 && lost.xrJointLayoutKnownMask==0,"trackingLost has no joint payload");
            Call("BeginObservation", 3d);
            Check(Snapshot(true,true).xrProviderSampleState==1 && Time()==3d,"reacquisition replaces loss state");
            return 0;
        }
    }
}
#endif
