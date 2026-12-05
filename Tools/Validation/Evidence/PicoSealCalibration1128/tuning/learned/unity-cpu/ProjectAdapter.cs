using NarutoVR.SealLab;
using NarutoVR.LearnedCandidate;

namespace NarutoVR.LearnedExample
{
    // Compile on the caller side with the project's existing HandSnapshot definition.
    public static class ProjectAdapter
    {
        public static SealResult Step(SealStream stream, double captureTime, double attemptStart,
                                      HandSnapshot left, HandSnapshot right)
        {
            return stream.Step(captureTime - attemptStart, Wrap(left, attemptStart), Wrap(right, attemptStart));
        }

        static HandObservation Wrap(HandSnapshot hand, double origin)
        {
            return new HandObservation {
                Connected = hand.connected, Tracked = hand.tracked, Fresh = hand.fresh,
                Version = hand.version, ObservedAt = hand.observedAt - origin,
                Joints = hand.joints, JointValid = hand.jointValid
            };
        }
    }
}
