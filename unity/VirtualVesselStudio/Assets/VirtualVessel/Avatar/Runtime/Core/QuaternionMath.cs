using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>Rotations read from files and tracking, made safe to compose.</summary>
    public static class QuaternionMath
    {
        /// <summary>A unit quaternion from one that may not be (read as text, or blended), identity for a zero one. Pure.</summary>
        public static Quaternion Normalized(Quaternion q)
        {
            float length = Mathf.Sqrt((q.x * q.x) + (q.y * q.y) + (q.z * q.z) + (q.w * q.w));
            return length > 1e-6f ? new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length) : Quaternion.identity;
        }
    }
}
