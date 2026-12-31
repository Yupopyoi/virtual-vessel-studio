namespace VirtualVessel.Tracking.Processing
{
    /// <summary>
    /// The body without its arms (<see cref="BodyRange.FaceAndTorso"/>, tracking detailed design 6.5): the elbows and
    /// wrists count as not seen, so the avatar rests its arms as it does for arms out of the camera's view. Applied
    /// after the corrections and before smoothing; recordings keep what was observed.
    /// </summary>
    public static class ArmHiding
    {
        /// <summary>Writes the caller's copy of the observation, which is reused every frame (CLAUDE.md 15.1, 23).</summary>
        public static void Hide(BodyPose body)
        {
            body.JointConfidence[(int)BodyJoint.LeftElbow] = 0f;
            body.JointConfidence[(int)BodyJoint.RightElbow] = 0f;
            body.JointConfidence[(int)BodyJoint.LeftWrist] = 0f;
            body.JointConfidence[(int)BodyJoint.RightWrist] = 0f;
        }
    }
}
