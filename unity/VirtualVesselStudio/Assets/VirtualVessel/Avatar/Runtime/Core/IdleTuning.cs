using System;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The user's amount of each movement of standing still (avatar detailed design 7.9), each 0 to
    /// <see cref="IdlePose.MaxAmount"/>, 1 by default; 0 stops that movement. Kept in the avatar's
    /// profile as "idle"; a field a profile leaves out keeps its default.
    /// </summary>
    public sealed class IdleTuning : IEquatable<IdleTuning>
    {
        /// <summary>The chest and shoulders rising with each breath.</summary>
        public float Breathing { get; set; } = IdlePose.DefaultAmount;

        /// <summary>The weight moving from foot to foot, which moves and tilts the hips.</summary>
        public float Shift { get; set; } = IdlePose.DefaultAmount;

        /// <summary>The hips following part of the torso's turn.</summary>
        public float Follow { get; set; } = IdlePose.DefaultAmount;

        /// <summary>A copy with every amount within range; the default for null. Pure.</summary>
        public static IdleTuning Normalized(IdleTuning tuning)
        {
            return tuning == null
                ? new IdleTuning()
                : new IdleTuning { Breathing = IdlePose.Clamp(tuning.Breathing), Shift = IdlePose.Clamp(tuning.Shift), Follow = IdlePose.Clamp(tuning.Follow) };
        }

        public bool Equals(IdleTuning other)
        {
            return other != null && Breathing == other.Breathing && Shift == other.Shift && Follow == other.Follow;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as IdleTuning);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Breathing, Shift, Follow);
        }
    }
}
