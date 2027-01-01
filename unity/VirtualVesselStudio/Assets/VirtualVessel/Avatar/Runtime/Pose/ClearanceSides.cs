namespace VirtualVessel.Avatar
{
    // Nested in ArmClearance, in a file of its own: other code names it ArmClearance.ClearanceSides.
    public static partial class ArmClearance
    {
        /// <summary>
        /// The side, in depth, each limb was last turned to when kept out of the body: 1 front, -1 back, 0 none
        /// yet. Kept by the caller from frame to frame (<see cref="Apply(AvatarBodyShape, BodyTarget, UnityEngine.Quaternion, UnityEngine.Quaternion, ClearanceSides, bool, BodyTarget, FaceHold, float)"/>).
        /// </summary>
        public readonly struct ClearanceSides
        {
            public ClearanceSides(int leftUpper, int leftFore, int rightUpper, int rightFore, int crossing = 0, int leftHips = 0, int rightHips = 0, bool leftRaised = false, bool rightRaised = false)
            {
                LeftRaised = leftRaised;
                RightRaised = rightRaised;
                LeftHips = leftHips;
                RightHips = rightHips;
                LeftUpper = leftUpper;
                LeftFore = leftFore;
                RightUpper = rightUpper;
                RightFore = rightFore;
                Crossing = crossing;
            }

            public int LeftUpper { get; }

            public int LeftFore { get; }

            public int RightUpper { get; }

            public int RightFore { get; }

            /// <summary>Which forearm passes in front where the arms cross: 1 left, -1 right, 0 they do not meet.</summary>
            public int Crossing { get; }

            /// <summary>The way each arm was moved out of the hips: 1 forward, -1 back, 2 sideways, 0 not at all.</summary>
            public int LeftHips { get; }

            public int RightHips { get; }

            /// <summary>
            /// Whether each arm was raised beside the head: kept out of the head without the hair that sways,
            /// going out sideways first.
            /// </summary>
            public bool LeftRaised { get; }

            public bool RightRaised { get; }
        }
    }
}
